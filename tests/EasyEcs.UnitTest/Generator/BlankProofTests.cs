using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// The proof that a cell method's blank rows need no walk (Kernel.Blank.cs): each body is compiled as a cell method and as
/// a plain method, and run over blank rows beside held ones, whatever the sampled cells hold. Each cell and each tile's
/// result is the plain method's, proved or not, and the proof holds exactly where the case says.
/// </summary>
public class BlankProofTests
{
    private const string Fixture = """
        using System;
        using System.Linq;
        public record struct G(int Pos) : IComponent, ITile<int>
        {
            int IIndexed<int>.Key => Pos;
            static int ITileShape.Width => 8;
            static int ITileShape.Depth => 4;
            static int ITile<int>.Beside(int k, TileFaces f) => k + 1000;
        }
        public record struct Water(int N);
        public record struct Rock(int N);
        public record struct Next(int N);
        public partial struct Tally : IComponent { [Sum] public int Sum; [Min] public int Low; [Max] public short Top; }
        public struct Of<T> { public T Value; }
        public delegate int Plain(int w, int g, ref Of<Tally> t);
        public static class Game
        {
            // The first cell or result that is not the plain method's (null: none), and the schedule.
            public static (string, string) Run(Action<World> system, Plain plain)
            {
                int[] sampled = [0, 1, -1, 2, 7, 255, int.MaxValue, int.MinValue];
                using var world = new World();
                var tile = world.CreateEntity(new G(0), Tally.Identity);
                var water = tile.GetOrAdd<DynamicBuffer<Water>>().SetCount(32);
                var rock = tile.GetOrAdd<DynamicBuffer<Rock>>().SetCount(32);
                tile.GetOrAdd<DynamicBuffer<Next>>().SetCount(32).Fill(new Next(99));
                for (int i = 0; i < 32; i++)
                {
                    water[i] = new(i / 8 == 2 ? sampled[i * 3 % 8] : 0);   // one row held, the others blank
                    rock[i] = new(sampled[i % 8]);
                }
                system(world);
                world.Update();
                var expected = new Of<Tally> { Value = Tally.Identity };
                var next = tile.Read<DynamicBuffer<Next>>().AsReadOnlySpan();
                string wrong = null;
                for (int i = 0; i < 32; i++)
                    if (plain(water[i].N, rock[i].N, ref expected) is var n && next[i].N != n) wrong ??= $"cell {i} (w {water[i].N}, g {rock[i].N}) is {next[i].N}, not {n}";
                var t = tile.Read<Tally>();
                var e = expected.Value;
                if ((t.Sum, t.Low, t.Top) != (e.Sum, e.Low, e.Top)) wrong ??= $"the result is {(t.Sum, t.Low, t.Top)}, not {(e.Sum, e.Low, e.Top)}";
                return (wrong, world.DescribeSchedule().ToString());
            }
        }
        """;

    private static readonly (string Body, bool Proved)[] Cases =
    [
        // What is known on blank cells: w is 0, g is anything.
        ("next = 0;", true),
        ("next = g;", false),
        ("next = (w) * g;", true),
        ("next = g & w;", true),
        ("next = g | w;", false),
        ("next = (w ^ 5) + (~w) - (-(w + 3)) + (+w);", true),
        ("next = ((w + 7) % 4 << 3 >> 1) / 2;", true),
        ("next = (w + 1 << 33) + (int)((long)(w + 1) << 33 >> 32);", true),                            // a count masked by 31, by 63
        ("next = (int)((uint)(w - 1) >> 28) + (w - 1 >> 28);", true),                                  // logical, arithmetic
        ("next = (byte)(w - 1) + (sbyte)(w + 200) + (short)(w + 40000) + (ushort)(w - 2);", true),     // wrapped
        ("next = Math.Max(w, 3) + Math.Min(w, -4);", true),
        ("next = Math.Max(g, w);", false),
        ("next = w != 0 ? g : 4;", true),
        ("next = g > 3 ? w : 0;", true),                                                               // both arms agree
        ("next = g > 3 ? w : 1;", false),
        ("next = w > 0 && g > 0 ? 1 : 2;", true),
        ("next = w == 0 || g > 0 ? 1 : 2;", true),
        ("next = w == 0 && g > 0 ? 1 : 2;", false),
        ("next = g > 0 & w < 0 ? 1 : 2;", true),
        ("next = g > 0 | w <= 0 ? 1 : 2;", true),
        ("next = !(w >= 1) ^ (w != 0) ? 1 : 2;", true),
        ("float f = w * 0.5f - 1.5f; next = f < 0f ? (f >= -2f ? 3 : 4) : g;", true),
        ("float f = g * (float)w; next = f == 0f ? 1 : 2;", false),                                    // an unknown float times 0 may be -0 or NaN
        ("float f = g > 0 ? 0f : -0f; next = 1f / f > 0f ? 1 : 2;", false),                            // 0 and -0 are equal, not the same
        ("int n = g; n *= w; n++; next = n;", true),
        ("int n = 3; if (g > 0) n = w + 3; next = n;", true),                                          // the arm leaves it
        ("int n = 3; if (g > 0) n = 4; next = n;", false),
        ("int n = 3; if (g > 0) n--; else n -= 1; next = n;", true),
        ("if (w == 0) next = 5; else next = g;", true),                                                // the known arm alone
        ("if (w != 0) next = g; else next = 6;", true),
        ("next = 7; if (w != 0) next = g;", true),
        ("if (g > 0) next = 1; else next = 1;", true),
        ("if (g > 0) next = 1; else next = 2;", false),
        // A tile's result: kept only by its operation's identity.
        ("next = w; t.Value.Sum += w;", true),
        ("next = w; t.Value.Sum += w + 1;", false),
        ("next = w; t.Value.Sum += g;", false),
        ("next = w; t.Value.Low = Math.Min(t.Value.Low, w != 0 ? g : int.MaxValue);", true),
        ("next = w; t.Value.Low = Math.Min(w, t.Value.Low);", false),
        ("next = w; t.Value.Top = Math.Max(t.Value.Top, w != 0 ? (short)1 : short.MinValue);", true),
        ("next = w; t.Value.Top = Math.Max(t.Value.Top, (short)w);", false),
        ("next = w; if (w != 0) t.Value.Sum += g;", true),
        ("next = w; if (g > 0) t.Value.Sum += w;", true),                                              // read first in one arm
        ("next = w; if (g > 0) t.Value.Sum += w; else t.Value.Sum += w;", true),                       // ... and in the other
        ("next = w; if (g > 0) t.Value.Sum += 1; else t.Value.Sum += w;", false),
        ("next = w; if (g > 0) t.Value.Sum += w; else t.Value.Sum += 1;", false),
    ];

    private AssemblyLoadContext _context = null!;
    private Assembly _assembly = null!;

    /// <summary>Every case in one assembly: system S{i}, and Run{i} with its plain method.</summary>
    [OneTimeSetUp]
    public void Compile()
    {
        string systems = string.Concat(Cases.Select((c, i) => $$"""

            [EcsSystem]
            public ref struct S{{i}}
            {
                [ForEach]
                static void Step(Cell<Water, G> water, Cell<Rock, G> rock, out Next to{{(c.Body.Contains("t.Value") ? ", ref Reduce<Tally> t" : "")}})
                {
                    int w = water.Value.N, g = rock.Value.N, next = 0;
                    {{c.Body}}
                    to = new(next);
                }
            }

            public static class Run{{i}}
            {
                static int Plain(int w, int g, ref Of<Tally> t)
                {
                    int next = 0;
                    {{c.Body}}
                    return next;
                }

                public static (string, string) Check() => Game.Run(world => world.AddSystem<S{{i}}>(), Plain);
            }
            """));
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(Fixture, "using System;\n" + systems), out var output, out var problems);
        using var image = new MemoryStream();
        var emitted = output.Emit(image);
        Assert.That(problems.Concat(emitted.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS8785"), Is.Empty);
        image.Position = 0;
        _context = new AssemblyLoadContext("blank", isCollectible: true);
        _assembly = _context.LoadFromStream(image);
    }

    [OneTimeTearDown]
    public void Unload() => _context.Unload();

    private static IEnumerable<TestCaseData> Bodies => Cases.Select((c, i) => new TestCaseData(i, c.Proved).SetArgDisplayNames(c.Body, c.Proved ? "proved" : "not proved"));

    [TestCaseSource(nameof(Bodies))]
    public void BlankRowsAreSkippedOnlyWhereTheirResultIsConstant(int system, bool proved)
    {
        var (wrong, schedule) = ((string, string))_assembly.GetType($"Run{system}")!.GetMethod("Check")!.Invoke(null, null)!;
        Assert.That(wrong, Is.Null, schedule);
        Assert.That(schedule, Does.Contain(proved ? "blank rows proved constant" : "every row: several cells"));
    }
}
