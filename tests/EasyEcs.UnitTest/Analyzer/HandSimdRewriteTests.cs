using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// EECS103's rewrite of a hand-written vector loop (HandSimd.cs), one vector operation at a time: the method for one row it
/// names computes what the loop's lanes do, over the values where the two could differ (signs, wraps, shifts
/// past the width, NaN, infinities, -0).
/// </summary>
public class HandSimdRewriteTests
{
    private const string Usings = "using System; using System.Numerics; using System.Runtime.Intrinsics; using System.Runtime.InteropServices;\n";

    /// <summary>x is the row's lane, written; y another component's; V the vector class, VT its type of the lane, V.Root its square root.</summary>
    private static readonly (string Lane, string Value)[] Cases =
    [
        ("int", "V.Add(x, y) - V.Subtract(y, VT.One)"),
        ("int", "V.Multiply(x, y) + V.Negate(x)"),
        ("int", "V.BitwiseAnd(x, y) | V.Xor(x, VT.AllBitsSet)"),
        ("int", "V.BitwiseOr(x, V.AndNot(y, x)) ^ V.OnesComplement(y)"),
        ("int", "~x & -y | +x"),
        ("int", "V.ShiftLeft(x, 3) + V.ShiftRightArithmetic(y, 5) + V.ShiftRightLogical(x, 28)"),
        ("int", "(x << 33) + (y >> 31) + (x >>> 1)"),                                           // a count masked by the width
        ("int", "x - (y - x) - (x + y) * (x - y)"),                                             // the parentheses kept
        ("int", "V.ConditionalSelect(V.GreaterThan(x, y), x, y)"),
        ("int", "V.ConditionalSelect(V.GreaterThanOrEqual(x, VT.Zero), x, -x)"),
        ("int", "V.ConditionalSelect(V.LessThan(x, y) & V.LessThanOrEqual(y, VT.Zero), y, VT.One)"),
        ("int", "V.ConditionalSelect(V.BitwiseOr(V.Equals(x, y), V.LessThan(x, VT.Zero)), y, x + y)"),
        ("int", "V.ConditionalSelect(~V.BitwiseAnd(V.GreaterThan(x, y), V.GreaterThan(y, VT.Zero)), y, x)"),
        ("int", "V.ConditionalSelect(V.AndNot(V.GreaterThan(x, y), V.Equals(y, VT.Zero)), y, x)"),
        ("int", "V.ConditionalSelect(V.OnesComplement(V.Equals(x, y)) | V.Equals(x, VT.One), y, x)"),
        ("int", "V.Min(x, V.Max(y, V.Create(7)))"),
        ("uint", "V.ShiftRightLogical(x, 4) + (y >> 3) + VT.One + VT.Zero"),
        ("uint", "V.ConditionalSelect(V.LessThan(x, V.Create(1000u)), VT.AllBitsSet, x * y)"),
        ("long", "V.Add(x, VT.One) * V.Subtract(y, VT.Zero) ^ VT.AllBitsSet"),
        ("long", "(x << 65) + (y >> 63) + (x >>> 60)"),
        ("ulong", "(x >> 9) - VT.One + (y & VT.AllBitsSet) + VT.Zero"),
        ("float", "V.Divide(x, y) * V.Create(0.5f) - VT.One"),
        ("float", "V.Abs(x) + V.Floor(y) - V.Ceiling(x)"),
        ("float", "V.Root(x) + VT.Zero"),
        ("float", "V.FusedMultiplyAdd(x, y, x)"),
        ("float", "-x + V.Negate(y)"),
        ("float", "V.Min(x, y) - V.Max(y, x)"),
        ("float", "V.ConditionalSelect(V.LessThanOrEqual(x, y), x, y)"),                          // NaN compares false
        ("float", "V.ConditionalSelect(~V.LessThan(x, y), x, y)"),                                // ... and is negated as it is
        ("double", "V.Divide(x, y + VT.One) * V.Root(x) + VT.Zero"),
        ("double", "V.ConditionalSelect(V.Equals(x, y), V.Floor(x), V.Abs(y))"),
    ];

    private static readonly string[] Classes = ["Vector", "Vector128", "Vector256"];

    private AssemblyLoadContext _context = null!;
    private Assembly _assembly = null!;
    private string[] _rows = null!;

    private static string Values(string lane) => lane switch
    {
        "int" => "[0, 1, -1, 7, -8, 1000, int.MaxValue, int.MinValue]",
        "uint" => "[0, 1, 7, 999, 1000, 1u << 31, uint.MaxValue, 12345]",
        "long" => "[0, 1, -1, 7, -8, 1L << 40, long.MaxValue, long.MinValue]",
        "ulong" => "[0, 1, 7, 999, 1UL << 40, 1UL << 63, ulong.MaxValue, 12345]",
        _ => $"[0, -0{lane[0]}, 1.5{lane[0]}, -2.25{lane[0]}, 1e9{lane[0]}, {lane}.NaN, {lane}.PositiveInfinity, {lane}.NegativeInfinity]",
    };

    /// <summary>Every case in one assembly: its loop over all pairs of values, and the method for one row the rule names.</summary>
    [OneTimeSetUp]
    public async Task Compile()
    {
        string Loop(int i, int v)
        {
            var (lane, value) = Cases[i];
            string type = $"{Classes[v]}<{lane}>";
            value = value.Replace("VT.", type + ".").Replace("V.Root", v == 0 ? "V.SquareRoot" : "V.Sqrt").Replace("V.", Classes[v] + ".");
            return $$"""

                    [ForEach] internal static void M{{i}}_{{v}}(Span<X_{{lane}}> a, ReadOnlySpan<Y_{{lane}}> b)
                    {
                        var xs = MemoryMarshal.Cast<X_{{lane}}, {{type}}>(a);
                        var ys = MemoryMarshal.Cast<Y_{{lane}}, {{type}}>(b);
                        for (int i = 0; i < xs.Length; i++)
                        {
                            var x = xs[i];
                            var y = ys[i];
                            xs[i] = {{value}};
                        }
                    }
                """;
        }

        var all = Enumerable.Range(0, Cases.Length).SelectMany(i => Enumerable.Range(0, Classes.Length).Select(v => (i, v))).ToArray();
        string source = Usings + string.Concat(Cases.Select(c => c.Lane).Distinct().Select(l =>
                $"public record struct X_{l}({l} Value) : IComponent; public record struct Y_{l}({l} Value) : IComponent;\n"))
            + "[EcsSystem] public ref struct S\n{" + string.Concat(all.Select(c => Loop(c.i, c.v))) + "\n}\n";
        var found = (await GeneratorTests.Analyze([source])).Where(d => d.Id == "EECS103").Select(d => d.GetMessage()).ToArray();
        _rows = all.Select(c => found.SingleOrDefault(m => m.Contains($" M{c.i}_{c.v}("))).ToArray();

        string checks = string.Concat(all.Where((_, n) => _rows[n] != null).Select(c =>
        {
            string row = found.Single(m => m.Contains($" M{c.i}_{c.v}(")), lane = Cases[c.i].Lane;
            return $$"""

                public static class Row{{c.i}}_{{c.v}}
                {
                    static void {{row[(row.LastIndexOf($" M{c.i}_{c.v}(") + 1)..]}}

                    public static string Check()
                    {
                        {{lane}}[] values = {{Values(lane)}};
                        var a = new X_{{lane}}[64];
                        var b = new Y_{{lane}}[64];
                        for (int i = 0; i < 64; i++) (a[i], b[i]) = (new(values[i / 8]), new(values[i % 8]));
                        var loop = ({{"X_" + lane}}[])a.Clone();
                        S.M{{c.i}}_{{c.v}}(loop, b);
                        for (int i = 0; i < 64; i++)
                        {
                            var one = a[i];
                            M{{c.i}}_{{c.v}}(ref one, in b[i]);
                            // the shortest text that reads back as the value: -0 is not 0, and a NaN is a NaN
                            if (one.Value.ToString() != loop[i].Value.ToString()) return $"x {a[i].Value}, y {b[i].Value}: the row gives {one.Value}, the lanes {loop[i].Value}";
                        }
                        return null;
                    }
                }
                """;
        }));
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(source + checks), out var output, out _);
        using var image = new MemoryStream();
        Assert.That(output.Emit(image).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        image.Position = 0;
        _context = new AssemblyLoadContext("rewrites", isCollectible: true);
        _assembly = _context.LoadFromStream(image);
    }

    [OneTimeTearDown]
    public void Unload() => _context?.Unload();

    private static IEnumerable<TestCaseData> Loops => Cases.SelectMany((c, i) => Classes.Select((v, n) => new TestCaseData(i, n).SetArgDisplayNames(c.Lane, c.Value, v)));

    [TestCaseSource(nameof(Loops))]
    public void TheRowNamedIsWhatTheLanesCompute(int i, int v)
    {
        string row = _rows[i * Classes.Length + v];
        Assert.That(row, Is.Not.Null, "not reported");
        Assert.That(_assembly.GetType($"Row{i}_{v}")!.GetMethod("Check")!.Invoke(null, null), Is.Null, row);
    }
}
