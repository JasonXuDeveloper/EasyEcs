using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// The vector loop against the method it was written from, one body at a time: each body runs as a [ForEach] method (lanes)
/// and as the plain method per row, over every pair of values where the two could differ, and gives the same rows. A body
/// that stops being a vector loop fails too: the schedule names its reason.
/// </summary>
public class LaneParityTests
{
    private const string Fixture = """
        using System;
        using System.Linq;
        using System.Numerics;
        public enum Kind : byte { None, Low, High = 200 }
        public interface IValue<T, TSelf> { T V { get; } static abstract TSelf Of(T v); }
        public delegate void Row<TA, TB>(ref TA a, in TB b);
        public static class Game
        {
            // The first row that is not the plain method's, or the schedule where the loop is not a vector loop (null: none).
            public static string Check<T, U, TA, TB>(Action<World> system, Row<TA, TB> plain, T[] left, U[] right)
                where TA : struct, IComponent, IValue<T, TA> where TB : struct, IComponent, IValue<U, TB>
            {
                using var world = new World();
                var pairs = (from l in left from r in right select (l, r)).ToArray();
                var rows = pairs.Select(p => world.CreateEntity(TA.Of(p.l), TB.Of(p.r))).ToArray();
                system(world);
                world.Update();
                for (int i = 0; i < pairs.Length; i++)
                {
                    var a = TA.Of(pairs[i].l);
                    plain(ref a, TB.Of(pairs[i].r));
                    string lane = rows[i].Read<TA>().V.ToString(), row = a.V.ToString();   // the text tells -0 from 0
                    if (lane != row) return $"a {pairs[i].l}, b {pairs[i].r}: the lanes give {lane}, the row {row}";
                }
                string schedule = world.DescribeSchedule().ToString();
                return schedule.Contains("Step: vector (") ? null : schedule;
            }
        }
        """;

    private static readonly Dictionary<string, string> Values = new()
    {
        ["byte"] = "[0, 1, 2, 5, 9, 10, 50, 99, 100, 127, 128, 199, 200, 201, 254, 255]",
        ["ushort"] = "[0, 1, 255, 256, 25535, 25536, 32767, 32768, 40000, 65534, 65535]",
        ["Kind"] = "[Kind.None, Kind.Low, Kind.High, (Kind)7, (Kind)255]",
        ["int"] = "[0, 1, -1, 7, -8, 300, int.MaxValue, int.MinValue]",
        ["float"] = "[0f, -0f, 1f, -2.5f, 0.5f, 1e9f, float.NaN, float.PositiveInfinity, float.NegativeInfinity]",
        ["double"] = "[0d, -0d, 1d, 0.1, -1e-310, double.NaN, double.NegativeInfinity]",
        ["Vector3"] = "[default, new(1, -2, 3), new(-0f, 0.5f, 1e9f), new(float.NaN, 4, -4), new(2, 2, 2)]",
    };

    private static readonly (string A, string B, string Body)[] Cases =
    [
        // An int in byte lanes: kept as two halves of twice the width.
        ("byte", "byte", "int n = b.V; n++; a.V = (byte)(n + a.V);"),
        ("byte", "byte", "int n = a.V; int was = n--; a.V = (byte)(was * 2 - n);"),
        ("byte", "byte", "int n = a.V; int now = ++n; a.V = (byte)(now + n - b.V);"),
        ("byte", "byte", "int n = 3; if (b.V > 100) n++; if (b.V < 10) n += a.V; a.V = (byte)n;"),
        ("byte", "byte", "int n = a.V; if (b.V > 50) n--; else n = b.V; a.V = (byte)n;"),
        ("byte", "byte", "int n = +b.V; a.V = (byte)(n / 16 + n % 8 + (~n & 3));"),
        ("byte", "byte", "int n = a.V - b.V; a.V = (byte)(n < 0 ? -n : n);"),
        ("byte", "byte", "int n = a.V + b.V; a.V = (byte)(n <= 255 ? n : 255);"),
        ("byte", "byte", "a.V = (byte)Math.Min(Math.Max(a.V - b.V, 3), 200);"),
        ("byte", "byte", "(int x, int y) = (a.V, b.V); a.V = (byte)(x <= y ? y - x : x - y);"),
        ("byte", "byte", "int n = a.V; n <<= 2; n ^= b.V; a.V = (byte)n;"),
        // A sum or a difference against what the lanes do not hold: its carry decides.
        ("byte", "byte", "int n = a.V + b.V; a.V = (byte)(300 < n ? 1 : n >= 256 ? 2 : n != 255 ? 3 : 4);"),
        ("byte", "byte", "int n = a.V + b.V; a.V = (byte)(n > 255 ? n - 255 : n == 0 ? 7 : n);"),
        ("byte", "byte", "int n = a.V - b.V; a.V = (byte)(n < -200 ? 1 : n <= -129 ? 2 : n == -1 ? 3 : n > 254 ? 4 : n >= 200 ? 5 : 6);"),
        ("ushort", "ushort", "int n = a.V + b.V; a.V = (ushort)(n <= 65535 ? n : 65535);"),
        ("ushort", "ushort", "int n = a.V - b.V; a.V = (ushort)(n >= -40000 ? n : 1);"),
        ("byte", "byte", "int n = b.V switch { < 10 => 1, >= 200 => 2, 50 => 3, _ => 4 }; a.V = (byte)(a.V + n);"),
        ("byte", "byte", "int n = a.V + b.V; a.V = (byte)(n switch { 4 => 9, > 300 => 7, 100 or 101 => 1, _ => n });"),
        ("byte", "byte", "int n = a.V + b.V; if (n is > 5 and <= 90 or 200) a.V = 1;"),
        ("byte", "byte", "int n = a.V + b.V; switch (n) { case 4: a.V = 9; break; case 300: a.V = 7; break; default: a.V++; break; }"),
        ("byte", "byte", "switch (b.V) { case 1: a.V = 2; break; case > 100: a.V = 3; break; default: a.V++; break; }"),
        ("byte", "Kind", "a.V = (byte)((int)b.V + a.V);"),
        ("byte", "Kind", "a.V = b.V switch { Kind.Low => 1, Kind.High => a.V, _ => 0 };"),
        // Tuples, patterns and switches over a bool, in lanes of four bytes.
        ("int", "int", "(a.V, int kept) = (b.V, a.V); a.V ^= kept;"),
        ("int", "int", "var t = (X: a.V, Y: b.V); a.V = t switch { ( > 0, > 0) => t.X, (_, < 0) => t.Y, _ => 0 };"),
        ("int", "int", "var t = (a.V, b.V); a.V = t.Item1 > t.Item2 ? t.Item2 : t.Item1;"),
        ("int", "int", "switch (b.V > 0) { case true: a.V++; break; case false: a.V--; break; }"),
        ("int", "int", "a.V = (a.V > 0) switch { true => b.V, false => -b.V };"),
        ("int", "int", "if (b.V is not (0 or < -5)) a.V = b.V >>> 3; else a.V = b.V << 35;"),
        ("float", "float", "a.V = b.V is > 0 and < 1 ? +a.V : -a.V;"),
        ("float", "float", "float n = a.V; n++; n *= b.V; a.V = n--;"),
        ("float", "float", "a.V = MathF.Max(a.V, b.V) - MathF.Min(b.V, a.V);"),
        ("float", "float", "a.V = MathF.Abs(a.V) >= b.V ? MathF.Floor(a.V) : MathF.Ceiling(b.V);"),
        // Constants the generated code writes again: each reads back as the same bits.
        ("float", "float", "a.V = b.V > 0 ? -0f : b.V < 0 ? 1.17549435E-38f : 16777217f;"),
        ("float", "float", "a.V = b.V > 0 ? float.NaN : b.V < 0 ? float.PositiveInfinity : float.NegativeInfinity;"),
        ("double", "double", "a.V = b.V > 0 ? -0d : b.V < 0 ? 5E-324 : 0.84551240822557006;"),
        ("double", "double", "a.V = b.V > 0 ? double.NaN : b.V < 0 ? double.PositiveInfinity : double.MinValue;"),
        // Vector3's static methods, by name.
        ("Vector3", "Vector3", "a.V = Vector3.Add(a.V, Vector3.Multiply(b.V, b.V));"),
        ("Vector3", "Vector3", "a.V = Vector3.Divide(Vector3.Subtract(a.V, b.V), new Vector3(2, 4, 8));"),
        ("Vector3", "Vector3", "a.V = Vector3.Abs(Vector3.Negate(a.V)) - Vector3.SquareRoot(Vector3.Abs(b.V));"),
        ("Vector3", "Vector3", "a.V = Vector3.Min(a.V, b.V) * Vector3.Max(a.V, b.V);"),
    ];

    private CompiledAssembly _compiled;

    /// <summary>Every case in one assembly: system S{i}, and Run{i} with its plain method.</summary>
    [OneTimeSetUp]
    public void Compile() => _compiled = new(Fixture, "using System; using System.Numerics;\n" + string.Concat(Values.Keys.Select(type => $$"""
        public record struct A_{{type}}({{type}} V) : IComponent, IValue<{{type}}, A_{{type}}> { public static A_{{type}} Of({{type}} v) => new(v); }
        public record struct B_{{type}}({{type}} V) : IComponent, IValue<{{type}}, B_{{type}}> { public static B_{{type}} Of({{type}} v) => new(v); }

        """)) + string.Concat(Cases.Select((c, i) =>
    {
        string method = $"static void Step(ref A_{c.A} a, in B_{c.B} b) {{ {c.Body} }}";
        return $$"""
            [EcsSystem] public ref struct S{{i}} { [ForEach] {{method}} }
            public static class Run{{i}}
            {
                {{method}}
                public static string Check() => Game.Check<{{c.A}}, {{c.B}}, A_{{c.A}}, B_{{c.B}}>(world => world.AddSystem<S{{i}}>(), Step, {{Values[c.A]}}, {{Values[c.B]}});
            }

            """;
    })));

    [OneTimeTearDown]
    public void Unload() => _compiled?.Dispose();

    private static IEnumerable<TestCaseData> Bodies => Cases.Select((c, i) => new TestCaseData(i).SetArgDisplayNames($"{c.A}, {c.B}: {c.Body}"));

    [TestCaseSource(nameof(Bodies))]
    public void TheLanesGiveTheRowsOfTheMethod(int i) => Assert.That(_compiled.Call<string>($"Run{i}", "Check"), Is.Null);
}
