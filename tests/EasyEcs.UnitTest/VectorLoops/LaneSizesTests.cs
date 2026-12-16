using System;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct Hue(byte Value) : IComponent;
public record struct Dim(byte Value) : IComponent;
public record struct Tilt(sbyte Value) : IComponent;
public record struct Heap(ushort Value) : IComponent;
public record struct Haul(ushort Value) : IComponent;
public record struct Lean(short Value) : IComponent;
public record struct Fund(long Value) : IComponent;
public record struct Grain(int Value) : IComponent;
public record struct Tide(double Value) : IComponent;
public record struct Swell(double Value) : IComponent;
public record struct Wave(long Value) : IComponent;
public record struct Arc(double X, double Y, double Z) : IComponent;
public record struct Dual(double A, double B) : IComponent;
public record struct Tetra(long A, long B, long C, long D) : IComponent;
public record struct Slant(sbyte Value) : IComponent;
public record struct Keel(short Value) : IComponent;
public record struct Plumb(byte Value) : IComponent;
public record struct Shim(short Value) : IComponent;
public record struct Flag(bool Value) : IComponent;
public record struct Gleam(byte Value) : IComponent, ITracked;
public record struct Wick(byte Value) : IComponent;

/// <summary>
/// Jobs of every lane size a vector holds besides 4 bytes (lane-kernel.md, "Shape 8"): byte, sbyte, ushort and short
/// lanes (Kernel.Narrow's forms: a saturating add, a shift, comparisons, selects under masks combined), double and long
/// lanes, and long lanes beside int ones (an int column widened into a long one); components of several fields of 8
/// bytes used apart (shape 9: Interleaved's 8-byte loads and stores over Tables64, a fused multiply-add, Min / Max of a
/// double constant, selects of their fields); negated masks as and-nots (shape 11) and selects under nots alone, their
/// arms swapped (shape 13); selects against +0 bits as ands and and-nots of their masks, -0.0 still a select (shape 14).
/// </summary>
[EcsSystem]
public ref struct LaneSizeSystem
{
    [ForEach] static void Fade(ref Hue h, in Dim d) => h = new Hue((byte)Math.Min(h.Value + d.Value, 255));
    [ForEach] static void Shade(ref Hue h, in Dim d)
    {
        h.Value = (byte)Math.Min(h.Value + (d.Value >> 2), 255);
        if (h.Value > 250) h.Value = (byte)(h.Value - d.Value);
    }
    [ForEach] static void Rage(ref Hue h, in Dim d, in Tilt t)
    {
        if (d.Value > (byte)t.Value && h.Value < 2) h.Value = 2;
    }
    [ForEach] static void Sway(ref Tilt t, in Dim d) { if (t.Value < -3) t.Value = (sbyte)(t.Value + (sbyte)(d.Value & 7)); }
    [ForEach] static void Pile(ref Heap h, in Haul l)
    {
        h.Value = (ushort)(h.Value + l.Value * 3);
        if (h.Value > 60000) h.Value = l.Value;
    }
    [ForEach] static void Bend(ref Lean l, in Haul h) => l.Value = (short)(l.Value - (short)(h.Value >> 3));
    [ForEach] static void Accrue(ref Fund f, in Grain g) => f.Value += g.Value * 3L;
    [ForEach] static void Ebb(ref Tide t, in Swell s) => t.Value = t.Value * 0.5 + s.Value;
    [ForEach] static void Roll(ref Wave w, in Fund f) => w.Value = (w.Value * 3 + f.Value) ^ 7;
    [ForEach] static void Drift(ref Arc a)
    {
        a.X = Math.FusedMultiplyAdd(a.Y, 0.5, a.X);
        a.Y = Math.Max(a.Y - a.Z * 0.25, -100);
        a.Z = a.Z > 10 ? -a.Z : a.Z + 1;
    }
    [ForEach] static void Pair(ref Dual d, in Swell s)
    {
        if (s.Value > d.A) d.B = Math.Min(d.A, 2.5);
        d.A = d.A * 0.5 + s.Value;
    }
    [ForEach] static void Mix(ref Tetra q, in Fund f)
    {
        q.A += q.B * 3;
        q.C = q.D ^ q.A;
        q.D = q.D > f.Value ? q.B : q.D - f.Value;
    }
    // negated masks (shape 11): each != an and-not of its equality (ILane.AndNot), two of them and-nots of the third
    [ForEach] static void Glint(ref Hue h, in Dim d)
    {
        if (d.Value != 0 && h.Value > 3) h.Value = d.Value;
        if (d.Value != 1 && d.Value != 2 && h.Value < 9) h.Value = (byte)(h.Value + 1);
    }
    [ForEach] static void Stack(ref Heap h, in Haul l) { if (l.Value != 7 && h.Value < 100) h.Value = (ushort)(h.Value + l.Value); }
    [ForEach] static void Hold(ref Wave w, in Fund f) { if (f.Value != 0 && w.Value > 5) w.Value = f.Value; }
    // a select under nots alone (shape 13): its arms swapped over the mask without them, ~a & ~b as a | b, ~a | ~b as a & b
    [ForEach] static void Quiet(ref Hue h, in Dim d) { if (!(d.Value > 3) && !(h.Value > 200)) h.Value = 7; }
    [ForEach] static void Flare(ref Hue h, in Dim d) { if (!(d.Value > 100) || !(h.Value < 50)) h.Value = (byte)(h.Value ^ d.Value); }
    [ForEach] static void Rest(ref Heap h, in Haul l) { if (!(l.Value > 9) && !(h.Value > 500)) h.Value = 1; }
    [ForEach] static void Lapse(ref Wave w, in Fund f) { if (!(f.Value > 0) || !(w.Value < 5)) w.Value = 3; }
    // a select against +0 bits (shape 14): the mask's and with the value, or its and-not; -0.0 keeps its select
    [ForEach] static void Hush(ref Hue h, in Dim d) { if (!(d.Value > 3) && !(h.Value > 200)) h.Value = 0; }
    [ForEach] static void Snuff(ref Heap h, in Haul l) { if (l.Value > 900 || h.Value < 30) h.Value = 0; }
    [ForEach] static void Damp(ref Tide t, in Swell s) => t.Value = s.Value > 0.5 || t.Value < -2 ? t.Value : 0;
    [ForEach] static void Chill(ref Tide t, in Swell s) { if (s.Value > 0.25 || t.Value < -3) t.Value = -0.0; }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneSizeRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Fade(ref Hue h, in Dim d) => h = new Hue((byte)Math.Min(h.Value + d.Value, 255));
    [ForEach(SimdMode = SimdMode.Off)] static void Shade(ref Hue h, in Dim d)
    {
        h.Value = (byte)Math.Min(h.Value + (d.Value >> 2), 255);
        if (h.Value > 250) h.Value = (byte)(h.Value - d.Value);
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Rage(ref Hue h, in Dim d, in Tilt t)
    {
        if (d.Value > (byte)t.Value && h.Value < 2) h.Value = 2;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Sway(ref Tilt t, in Dim d) { if (t.Value < -3) t.Value = (sbyte)(t.Value + (sbyte)(d.Value & 7)); }
    [ForEach(SimdMode = SimdMode.Off)] static void Pile(ref Heap h, in Haul l)
    {
        h.Value = (ushort)(h.Value + l.Value * 3);
        if (h.Value > 60000) h.Value = l.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Bend(ref Lean l, in Haul h) => l.Value = (short)(l.Value - (short)(h.Value >> 3));
    [ForEach(SimdMode = SimdMode.Off)] static void Accrue(ref Fund f, in Grain g) => f.Value += g.Value * 3L;
    [ForEach(SimdMode = SimdMode.Off)] static void Ebb(ref Tide t, in Swell s) => t.Value = t.Value * 0.5 + s.Value;
    [ForEach(SimdMode = SimdMode.Off)] static void Roll(ref Wave w, in Fund f) => w.Value = (w.Value * 3 + f.Value) ^ 7;
    [ForEach(SimdMode = SimdMode.Off)] static void Drift(ref Arc a)
    {
        a.X = Math.FusedMultiplyAdd(a.Y, 0.5, a.X);
        a.Y = Math.Max(a.Y - a.Z * 0.25, -100);
        a.Z = a.Z > 10 ? -a.Z : a.Z + 1;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Pair(ref Dual d, in Swell s)
    {
        if (s.Value > d.A) d.B = Math.Min(d.A, 2.5);
        d.A = d.A * 0.5 + s.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Mix(ref Tetra q, in Fund f)
    {
        q.A += q.B * 3;
        q.C = q.D ^ q.A;
        q.D = q.D > f.Value ? q.B : q.D - f.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Glint(ref Hue h, in Dim d)
    {
        if (d.Value != 0 && h.Value > 3) h.Value = d.Value;
        if (d.Value != 1 && d.Value != 2 && h.Value < 9) h.Value = (byte)(h.Value + 1);
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Stack(ref Heap h, in Haul l) { if (l.Value != 7 && h.Value < 100) h.Value = (ushort)(h.Value + l.Value); }
    [ForEach(SimdMode = SimdMode.Off)] static void Hold(ref Wave w, in Fund f) { if (f.Value != 0 && w.Value > 5) w.Value = f.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Quiet(ref Hue h, in Dim d) { if (!(d.Value > 3) && !(h.Value > 200)) h.Value = 7; }
    [ForEach(SimdMode = SimdMode.Off)] static void Flare(ref Hue h, in Dim d) { if (!(d.Value > 100) || !(h.Value < 50)) h.Value = (byte)(h.Value ^ d.Value); }
    [ForEach(SimdMode = SimdMode.Off)] static void Rest(ref Heap h, in Haul l) { if (!(l.Value > 9) && !(h.Value > 500)) h.Value = 1; }
    [ForEach(SimdMode = SimdMode.Off)] static void Lapse(ref Wave w, in Fund f) { if (!(f.Value > 0) || !(w.Value < 5)) w.Value = 3; }
    [ForEach(SimdMode = SimdMode.Off)] static void Hush(ref Hue h, in Dim d) { if (!(d.Value > 3) && !(h.Value > 200)) h.Value = 0; }
    [ForEach(SimdMode = SimdMode.Off)] static void Snuff(ref Heap h, in Haul l) { if (l.Value > 900 || h.Value < 30) h.Value = 0; }
    [ForEach(SimdMode = SimdMode.Off)] static void Damp(ref Tide t, in Swell s) => t.Value = s.Value > 0.5 || t.Value < -2 ? t.Value : 0;
    [ForEach(SimdMode = SimdMode.Off)] static void Chill(ref Tide t, in Swell s) { if (s.Value > 0.25 || t.Value < -3) t.Value = -0.0; }
}

/// <summary>
/// Masked words whose rows pass where a component is absent: the excluded column alone decides (RowWords: its words
/// inverted, the runs of words that all pass or none found 4 words per compare).
/// </summary>
[EcsSystem]
public ref struct ExcludedLaneSystem
{
    [ForEach, Without<Dim>] static void Lift(ref Heap h, in Lean l) { if (l.Value > 0) h.Value = (ushort)(h.Value + 3); }
}

/// <summary>The same method row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct ExcludedLaneRows
{
    [ForEach(SimdMode = SimdMode.Off), Without<Dim>] static void Lift(ref Heap h, in Lean l) { if (l.Value > 0) h.Value = (ushort)(h.Value + 3); }
}

/// <summary>
/// Masked words of a Changed filter (lane-kernel.md, "Shape 22"): no presence column decides, so the walk reads each
/// word through RowFilter.Word and skips the words and blocks no write reached after a word without a passing row.
/// </summary>
[EcsSystem]
public ref struct ChangedLaneSystem
{
    [ForEach, Changed<Gleam>] static void Kindle(ref Wick w, in Gleam g) { if (g.Value > 9) w.Value = (byte)(w.Value + g.Value); }
}

/// <summary>The same method row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct ChangedLaneRows
{
    [ForEach(SimdMode = SimdMode.Off), Changed<Gleam>] static void Kindle(ref Wick w, in Gleam g) { if (g.Value > 9) w.Value = (byte)(w.Value + g.Value); }
}

/// <summary>
/// Negative narrow literals (lane-kernel.md, "Shape 19"): compares against and writes of -1, -3, -128 and -32768 in every
/// spelling (a literal converted, a cast of a negative literal, a minus over a cast, the sign in parentheses), each a
/// constant of the walk but -1, all bits set, which stays a uniform.
/// </summary>
[EcsSystem]
public ref struct NegativeLiteralSystem
{
    [ForEach] static void Floor(ref Slant s) { if (s.Value == -128) s.Value = -1; else if (s.Value < -3) s.Value = (sbyte)-3; }
    [ForEach] static void Flip(ref Slant s, in Plumb g) => s.Value = g.Value > 100 && s.Value != -1 ? (sbyte)-(sbyte)100 : s.Value;
    [ForEach] static void Sink(ref Keel s) { if (s.Value == -32768) s.Value = -1; else if (s.Value > (short)(-2)) s.Value = (short)(s.Value - 3); }
    [ForEach] static void Drop(ref Keel s, in Shim g) { if (g.Value < 9 || s.Value < -32000) s.Value = (short)-32768; }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct NegativeLiteralRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Floor(ref Slant s) { if (s.Value == -128) s.Value = -1; else if (s.Value < -3) s.Value = (sbyte)-3; }
    [ForEach(SimdMode = SimdMode.Off)] static void Flip(ref Slant s, in Plumb g) => s.Value = g.Value > 100 && s.Value != -1 ? (sbyte)-(sbyte)100 : s.Value;
    [ForEach(SimdMode = SimdMode.Off)] static void Sink(ref Keel s) { if (s.Value == -32768) s.Value = -1; else if (s.Value > (short)(-2)) s.Value = (short)(s.Value - 3); }
    [ForEach(SimdMode = SimdMode.Off)] static void Drop(ref Keel s, in Shim g) { if (g.Value < 9 || s.Value < -32000) s.Value = (short)-32768; }
}

/// <summary>
/// Bool columns written from masks combined (lane-kernel.md, "Shape 21"): at 512 bits a column the step writes once and
/// reads only in that write's masks is its bytes, the masks a tree of fused selects of 1 and 0 (Wake, Stir); a column
/// read after its write keeps the masks and the emitted loops (Echo). Each walks apart (FusionMode.Off).
/// </summary>
[EcsSystem]
public ref struct BoolLaneSystem
{
    [ForEach(FusionMode = FusionMode.Off)] static void Wake(ref Flag f, in Hue h, in Dim d) => f.Value = h.Value > d.Value || f.Value && d.Value != 0;
    [ForEach(FusionMode = FusionMode.Off)] static void Stir(ref Flag f, in Hue h, in Dim d) => f.Value = !f.Value && h.Value < 9 || d.Value == 4;
    [ForEach(FusionMode = FusionMode.Off)] static void Echo(ref Flag f, ref Hue h, in Dim d)
    {
        f.Value = d.Value > 3 && h.Value != 5;
        if (f.Value) h.Value = (byte)(h.Value + 1);
    }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct BoolLaneRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Wake(ref Flag f, in Hue h, in Dim d) => f.Value = h.Value > d.Value || f.Value && d.Value != 0;
    [ForEach(SimdMode = SimdMode.Off)] static void Stir(ref Flag f, in Hue h, in Dim d) => f.Value = !f.Value && h.Value < 9 || d.Value == 4;
    [ForEach(SimdMode = SimdMode.Off)] static void Echo(ref Flag f, ref Hue h, in Dim d)
    {
        f.Value = d.Value > 3 && h.Value != 5;
        if (f.Value) h.Value = (byte)(h.Value + 1);
    }
}

/// <summary>
/// Which rows of a test table a masked pass leaves out (their read components removed or disabled): every word masked (Dense), most
/// words whole between masked ones (Sparse), words with no passing row, one hole or none in turn (Words), or the table's
/// first and last rows alone (Ends).
/// </summary>
public enum HolePattern { None, Dense, Sparse, Words, Ends }

/// <summary>
/// The lane kernel's jobs of lanes of 1, 2 and 8 bytes against the methods row by row, bit for bit: every length to past a
/// 512-bit vector of bytes (64 rows) and its tails, long runs, and masked words (rows whose read component is removed or disabled:
/// a word's passing rows as lanes of each size, LaneKernel.LanesOf) in every pattern of <see cref="HolePattern"/>, read
/// through one deciding column (RowWords) or several (RowFilter.Word), required or excluded.
/// </summary>
public class LaneSizesTests
{
    private static readonly int[] Lengths = [.. Enumerable.Range(0, 140), 255, 1000, 1021];

    [Test]
    public void JobsOfEveryLaneSizeTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneSizeSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(23).And.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128"), string.Join("\n", loops));
    }

    [TestCaseSource(nameof(Lengths))]
    public void JobsOfEveryLaneSizeMatchTheMethodBitForBit(int count)
    {
        foreach (var holes in Enum.GetValues<HolePattern>())
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<LaneSizeSystem>();
            vector.AddSystem<ExcludedLaneSystem>();
            scalar.AddSystem<LaneSizeRows>();
            scalar.AddSystem<ExcludedLaneRows>();
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Columns(vector), Is.EqualTo(Columns(scalar)), $"{count} rows, holes {holes}, round {round}");
            }
        }
    }

    [Test]
    public void ChangedRowsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<ChangedLaneSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(1).And.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128"), string.Join("\n", loops));
    }

    // The rows written between updates: every row, rows of every third word, one row in 4,096 (a block of change ticks
    // with one written word), the table's last row, or none; a pass after the first sees only those (Changed<Gleam>).
    [TestCaseSource(nameof(ChangedLengths))]
    public void ChangedRowsMatchTheMethodBitForBit(int count)
    {
        var a = new Entity[count];
        var b = new Entity[count];
        using World vector = Make(a), scalar = Make(b);
        vector.AddSystem<ChangedLaneSystem>();
        scalar.AddSystem<ChangedLaneRows>();
        var random = new Random(count + 1);
        for (int round = 0; round < 6; round++)
        {
            vector.Update();
            scalar.Update();
            Assert.That(Text(vector), Is.EqualTo(Text(scalar)), $"{count} rows, round {round}");
            for (int i = 0; i < count; i++)
            {
                bool written = round switch
                {
                    0 => true,
                    1 => (i >> 6) % 3 == 1 && i % 5 != 0,
                    2 => i % 4096 == 4000 % Math.Max(1, count),
                    3 => i == count - 1,
                    _ => false,
                };
                if (!written) continue;
                var value = new Gleam((byte)random.Next(256));
                a[i].Set(value);
                b[i].Set(value);
            }
        }

        World Make(Entity[] entities)
        {
            var world = new World();
            var random = new Random(count);
            world.Reserve<Gleam, Wick>(count);
            for (int i = 0; i < count; i++) entities[i] = world.CreateEntity(new Gleam((byte)random.Next(256)), new Wick((byte)random.Next(256)));
            return world;
        }

        static string Text(World world)
        {
            var text = new System.Text.StringBuilder();
            foreach (var e in world.Entities) text.Append(e.Read<Wick>().Value).Append(';');
            return text.ToString();
        }
    }

    private static readonly int[] ChangedLengths = [.. Enumerable.Range(0, 140), 255, 1000, 1021, 4097, 9000];

    [Test]
    public void NegativeLiteralsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<NegativeLiteralSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(4).And.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128"), string.Join("\n", loops));
    }

    // Every row starts at a boundary or beside one (-128, -127, -4 to 1, 127; -32768, -32767, -32001, -3 to 1, 32767) or at
    // random, in every hole pattern (Plumb and Shim removed or disabled: Flip's and Drop's words masked).
    [TestCaseSource(nameof(Lengths))]
    public void NegativeLiteralsMatchTheMethodBitForBit(int count)
    {
        sbyte[] bytes = [-128, -127, -4, -3, -2, -1, 0, 1, 127];
        short[] shorts = [-32768, -32767, -32001, -32000, -3, -2, -1, 0, 1, 32767];
        foreach (var holes in Enum.GetValues<HolePattern>())
        {
            using World vector = Make(), scalar = Make();
            vector.AddSystem<NegativeLiteralSystem>();
            scalar.AddSystem<NegativeLiteralRows>();
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Text(vector), Is.EqualTo(Text(scalar)), $"{count} rows, holes {holes}, round {round}");
            }

            World Make()
            {
                var world = new World();
                var random = new Random(count);
                world.Reserve<Slant, Keel, Plumb, Shim>(count);
                for (int i = 0; i < count; i++)
                {
                    var e = world.CreateEntity(new Slant(i % 3 == 2 ? (sbyte)random.Next(-128, 128) : bytes[i % bytes.Length]),
                        new Keel(i % 3 == 2 ? (short)random.Next(-32768, 32768) : shorts[i % shorts.Length]), new Plumb((byte)random.Next(256)),
                        new Shim((short)random.Next(-40, 40)));
                    if (IsHole(holes, i, count))
                    {
                        if (i % 2 == 0)
                        {
                            e.Remove<Plumb>();
                            e.Remove<Shim>();
                        }
                        else
                        {
                            e.Disable<Plumb>();
                            e.Disable<Shim>();
                        }
                    }
                }
                return world;
            }
        }

        static string Text(World world)
        {
            var text = new System.Text.StringBuilder();
            foreach (var e in world.Entities) text.Append(e.Read<Slant>().Value).Append(',').Append(e.Read<Keel>().Value).Append(';');
            return text.ToString();
        }
    }

    [Test]
    public void RowsAreTheLanesOfTheRowsOfAWord()
    {
        Check<Lane512<byte>, byte>();
        Check<Lane256<byte>, byte>();
        Check<Lane128<byte>, byte>();
        Check<Lane512<short>, short>();
        Check<Lane256<short>, short>();
        Check<Lane128<short>, short>();
        Check<Lane512<int>, int>();
        Check<Lane256<int>, int>();
        Check<Lane128<int>, int>();
        Check<Lane512<long>, long>();
        Check<Lane256<long>, long>();
        Check<Lane128<long>, long>();

        static void Check<L, T>() where L : struct, ILane<L, T> where T : unmanaged, IEquatable<T>
        {
            var random = new Random(7);
            for (int round = 0; round < 64; round++)
            {
                ulong rows = round switch { 0 => 0, 1 => ulong.MaxValue, _ => (ulong)random.NextInt64() ^ ((ulong)random.NextInt64() << 1) };
                for (int first = 0; first + L.Count <= 64; first++) // any row of the word: a run starts anywhere in it
                {
                    var lanes = L.Rows(rows, first);
                    for (int j = 0; j < L.Count; j++)
                    {
                        bool set = ((rows >> (first + j)) & 1) != 0;
                        T expected = set ? AllOnes<T>() : default;
                        Assert.That(L.Element(lanes, j), Is.EqualTo(expected), $"{typeof(L).Name} row {first + j}");
                    }
                }
            }
        }

        static T AllOnes<T>() where T : unmanaged
        {
            T value = default;
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<T>(ref value)).Fill(0xFF);
            return value;
        }
    }

    /// <summary>
    /// ILane.Keep writes the value in the lanes of the word's rows from i and keeps the old one in the others, at every
    /// width and lane size: 512 bits build the lane mask from the word in the call (a mask register, lane-kernel.md
    /// "Shape 20"), 256 and 128 select by the walk's vector of it. A whole run's Keep is the value.
    /// </summary>
    [Test]
    public void KeepWritesTheLanesOfTheRowsOfAWord()
    {
        Check<Lane512<byte>, byte>(b => (byte)b);
        Check<Lane256<byte>, byte>(b => (byte)b);
        Check<Lane128<byte>, byte>(b => (byte)b);
        Check<Lane512<short>, short>(b => (short)(b * 257));
        Check<Lane256<short>, short>(b => (short)(b * 257));
        Check<Lane128<short>, short>(b => (short)(b * 257));
        Check<Lane512<int>, int>(b => b * 16843009);
        Check<Lane256<int>, int>(b => b * 16843009);
        Check<Lane128<int>, int>(b => b * 16843009);
        Check<Lane512<float>, float>(b => b - 0.5f);
        Check<Lane256<float>, float>(b => b - 0.5f);
        Check<Lane128<float>, float>(b => b - 0.5f);
        Check<Lane512<long>, long>(b => b * -72340172838076673L);
        Check<Lane256<long>, long>(b => b * -72340172838076673L);
        Check<Lane128<long>, long>(b => b * -72340172838076673L);

        static void Check<L, T>(Func<int, T> of) where L : struct, ILane<L, T> where T : unmanaged, IEquatable<T>
        {
            var random = new Random(13);
            var old = new T[L.Count];
            var value = new T[L.Count];
            for (int j = 0; j < L.Count; j++) (old[j], value[j]) = (of(j + 1), of(j + 101));
            var o = L.Load(ref old[0], 0);
            var v = L.Load(ref value[0], 0);
            for (int round = 0; round < 64; round++)
            {
                ulong word = round switch { 0 => 0, 1 => ulong.MaxValue, 2 => 0x8000_0000_0000_0001UL, _ => (ulong)random.NextInt64() ^ ((ulong)random.NextInt64() << 1) };
                for (nint i = 0; i + L.Count <= 64; i++) // a run starts anywhere in the word
                {
                    var kept = L.Keep<PassingRows>(L.Rows(word, (int)i), word, i, v, o);
                    var whole = L.Keep<EveryRow>(default, word, i, v, o);
                    for (int j = 0; j < L.Count; j++)
                    {
                        T expected = ((word >> (int)(i + j)) & 1) != 0 ? value[j] : old[j];
                        Assert.That(L.Element(kept, j), Is.EqualTo(expected), $"{typeof(L).Name} row {i + j}");
                        Assert.That(L.Element(whole, j), Is.EqualTo(value[j]), $"{typeof(L).Name} whole run");
                    }
                }
            }
        }
    }

    /// <summary>
    /// A difference under a comparison (SubtractWhereEqual / SubtractWhereGreaterThan) at every width and lane size:
    /// under AVX-512VL the 256- and 128-bit members subtract under the comparison's mask register (shape 26), otherwise
    /// they subtract the value anded with the mask, as 512 bits always do under its register.
    /// </summary>
    [Test]
    public void SubtractsUnderAComparisonAreTheMethods()
    {
        Check<Lane512<byte>, byte>(b => (byte)(b * 37), (x, y) => x > y, (a, v) => (byte)(a - v));
        Check<Lane256<byte>, byte>(b => (byte)(b * 37), (x, y) => x > y, (a, v) => (byte)(a - v));
        Check<Lane128<byte>, byte>(b => (byte)(b * 37), (x, y) => x > y, (a, v) => (byte)(a - v));
        Check<Lane512<sbyte>, sbyte>(b => (sbyte)(b * 37), (x, y) => x > y, (a, v) => (sbyte)(a - v));
        Check<Lane256<sbyte>, sbyte>(b => (sbyte)(b * 37), (x, y) => x > y, (a, v) => (sbyte)(a - v));
        Check<Lane128<sbyte>, sbyte>(b => (sbyte)(b * 37), (x, y) => x > y, (a, v) => (sbyte)(a - v));
        Check<Lane512<ushort>, ushort>(b => (ushort)(b * 9973), (x, y) => x > y, (a, v) => (ushort)(a - v));
        Check<Lane256<ushort>, ushort>(b => (ushort)(b * 9973), (x, y) => x > y, (a, v) => (ushort)(a - v));
        Check<Lane128<ushort>, ushort>(b => (ushort)(b * 9973), (x, y) => x > y, (a, v) => (ushort)(a - v));
        Check<Lane512<int>, int>(b => b * 16843009 - 7, (x, y) => x > y, (a, v) => a - v);
        Check<Lane256<int>, int>(b => b * 16843009 - 7, (x, y) => x > y, (a, v) => a - v);
        Check<Lane128<int>, int>(b => b * 16843009 - 7, (x, y) => x > y, (a, v) => a - v);
        Check<Lane512<float>, float>(b => b % 7 - 3.5f, (x, y) => x > y, (a, v) => a - v);
        Check<Lane256<float>, float>(b => b % 7 - 3.5f, (x, y) => x > y, (a, v) => a - v);
        Check<Lane128<float>, float>(b => b % 7 - 3.5f, (x, y) => x > y, (a, v) => a - v);

        static void Check<L, T>(Func<int, T> of, Func<T, T, bool> greater, Func<T, T, T> subtract)
            where L : struct, ILane<L, T> where T : unmanaged, IEquatable<T>
        {
            var random = new Random(29);
            var a = new T[L.Count];
            var v = new T[L.Count];
            var x = new T[L.Count];
            var y = new T[L.Count];
            for (int round = 0; round < 32; round++)
            {
                for (int j = 0; j < L.Count; j++)
                {
                    (a[j], v[j], x[j]) = (of(random.Next(256)), of(random.Next(256)), of(random.Next(256)));
                    y[j] = random.Next(3) == 0 ? x[j] : of(random.Next(256)); // equal lanes too
                }
                L la = L.Load(ref a[0], 0), lv = L.Load(ref v[0], 0), lx = L.Load(ref x[0], 0), ly = L.Load(ref y[0], 0);
                L equal = L.SubtractWhereEqual(la, lv, lx, ly), above = L.SubtractWhereGreaterThan(la, lv, lx, ly);
                for (int j = 0; j < L.Count; j++)
                {
                    Assert.That(L.Element(equal, j), Is.EqualTo(x[j].Equals(y[j]) ? subtract(a[j], v[j]) : a[j]), $"{typeof(L).Name} equal, lane {j}");
                    Assert.That(L.Element(above, j), Is.EqualTo(greater(x[j], y[j]) ? subtract(a[j], v[j]) : a[j]), $"{typeof(L).Name} greater, lane {j}");
                }
            }
        }
    }

    [Test]
    public void BoolsWrittenFromMasksTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<BoolLaneSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(3), string.Join("\n", loops));
        // Echo reads its bool after writing it: the written bytes' comparison (shape 26)
        Assert.That(loops, Has.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128"), string.Join("\n", loops));
    }

    // Small values beside each other (Hue against Dim, Dim at 0 and 4), every hole pattern (Dim removed or disabled: the
    // words masked), the flags as the rows leave them for three rounds.
    [TestCaseSource(nameof(Lengths))]
    public void BoolsWrittenFromMasksMatchTheMethodBitForBit(int count)
    {
        foreach (var holes in Enum.GetValues<HolePattern>())
        {
            using World vector = Make(), scalar = Make();
            vector.AddSystem<BoolLaneSystem>();
            scalar.AddSystem<BoolLaneRows>();
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Text(vector), Is.EqualTo(Text(scalar)), $"{count} rows, holes {holes}, round {round}");
            }

            World Make()
            {
                var world = new World();
                var random = new Random(count);
                world.Reserve<Flag, Hue, Dim>(count);
                for (int i = 0; i < count; i++)
                {
                    var e = world.CreateEntity(new Flag(random.Next(2) == 0), new Hue((byte)random.Next(12)), new Dim((byte)(random.Next(3) == 0 ? 0 : random.Next(12))));
                    if (IsHole(holes, i, count))
                    {
                        if (i % 2 == 0) e.Remove<Dim>();
                        else e.Disable<Dim>();
                    }
                }
                return world;
            }
        }

        static string Text(World world)
        {
            var text = new System.Text.StringBuilder();
            foreach (var e in world.Entities)
                text.Append(System.Runtime.CompilerServices.Unsafe.BitCast<bool, byte>(e.Read<Flag>().Value)).Append(',').Append(e.Read<Hue>().Value).Append(';');
            return text.ToString();
        }
    }

    /// <summary>
    /// The emitted loops' lane masks of narrow lanes (Interleaved.Lanes8 / Lanes16 at Vector&lt;T&gt;'s width, the word's
    /// bytes shuffled into the lanes: lane-kernel.md "Shape 17") hold each row's bit, from any row of the word.
    /// </summary>
    [Test]
    public void NarrowLaneMasksAreTheRowsOfAWord()
    {
        var random = new Random(11);
        for (int round = 0; round < 64; round++)
        {
            ulong rows = round switch { 0 => 0, 1 => ulong.MaxValue, 2 => 0x8000_0000_0000_0001UL, _ => (ulong)random.NextInt64() ^ ((ulong)random.NextInt64() << 1) };
            for (int first = 0; first + System.Numerics.Vector<sbyte>.Count <= 64; first++)
            {
                var lanes = Interleaved.Lanes8(rows, first);
                for (int j = 0; j < System.Numerics.Vector<sbyte>.Count; j++)
                    Assert.That(lanes[j], Is.EqualTo(((rows >> (first + j)) & 1) != 0 ? (sbyte)-1 : (sbyte)0), $"byte lanes, row {first + j}");
            }
            for (int first = 0; first + System.Numerics.Vector<short>.Count <= 64; first++)
            {
                var lanes = Interleaved.Lanes16(rows, first);
                for (int j = 0; j < System.Numerics.Vector<short>.Count; j++)
                    Assert.That(lanes[j], Is.EqualTo(((rows >> (first + j)) & 1) != 0 ? (short)-1 : (short)0), $"16-bit lanes, row {first + j}");
            }
        }
    }

    /// <summary>ILane.AndNot (shape 11) is a &amp; ~b bit for bit, at each width and lane type.</summary>
    [Test]
    public void AndNotIsTheAndOfTheNegation()
    {
        Check<Lane512<byte>, byte>();
        Check<Lane256<byte>, byte>();
        Check<Lane128<byte>, byte>();
        Check<Lane512<sbyte>, sbyte>();
        Check<Lane256<sbyte>, sbyte>();
        Check<Lane128<sbyte>, sbyte>();
        Check<Lane512<ushort>, ushort>();
        Check<Lane256<short>, short>();
        Check<Lane128<short>, short>();
        Check<Lane512<int>, int>();
        Check<Lane256<int>, int>();
        Check<Lane128<int>, int>();
        Check<Lane512<float>, float>();
        Check<Lane256<float>, float>();
        Check<Lane128<float>, float>();
        Check<Lane512<long>, long>();
        Check<Lane256<double>, double>();
        Check<Lane128<long>, long>();

        static void Check<L, T>() where L : struct, ILane<L, T> where T : unmanaged
        {
            var random = new Random(11);
            var a = new T[L.Count];
            var b = new T[L.Count];
            for (int round = 0; round < 64; round++)
            {
                random.NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()));
                random.NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(b.AsSpan()));
                var lanes = L.AndNot(L.Load(ref a[0], 0), L.Load(ref b[0], 0));
                for (int j = 0; j < L.Count; j++)
                {
                    T element = L.Element(lanes, j);
                    var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in element));
                    var x = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in a[j]));
                    var y = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in b[j]));
                    for (int k = 0; k < bytes.Length; k++)
                        Assert.That(bytes[k], Is.EqualTo((byte)(x[k] & ~y[k])), $"{typeof(L).Name} lane {j}");
                }
            }
        }
    }

    /// <summary>
    /// ILane.SelectEqualEither (shape 29) is a where x1 == y1 or x2 == y2, else b, at each width and lane type (lanes of
    /// four values, so both equalities, either and neither occur).
    /// </summary>
    [Test]
    public void SelectEqualEitherIsTheSelectUnderEitherEquality()
    {
        Check<Lane512<byte>, byte>(v => (byte)v);
        Check<Lane256<sbyte>, sbyte>(v => (sbyte)v);
        Check<Lane128<byte>, byte>(v => (byte)v);
        Check<Lane512<short>, short>(v => (short)v);
        Check<Lane256<ushort>, ushort>(v => (ushort)v);
        Check<Lane128<short>, short>(v => (short)v);
        Check<Lane512<int>, int>(v => v);
        Check<Lane256<int>, int>(v => v);
        Check<Lane128<int>, int>(v => v);
        Check<Lane512<float>, float>(v => v);
        Check<Lane256<float>, float>(v => v);
        Check<Lane128<float>, float>(v => v);
        Check<Lane512<long>, long>(v => v);
        Check<Lane256<double>, double>(v => v);
        Check<Lane128<long>, long>(v => v);

        static void Check<L, T>(Func<int, T> of) where L : struct, ILane<L, T> where T : unmanaged, IEquatable<T>
        {
            var random = new Random(29);
            var x1 = new T[L.Count];
            var y1 = new T[L.Count];
            var x2 = new T[L.Count];
            var y2 = new T[L.Count];
            var a = new T[L.Count];
            var b = new T[L.Count];
            for (int round = 0; round < 64; round++)
            {
                for (int j = 0; j < L.Count; j++)
                {
                    (x1[j], y1[j], x2[j], y2[j]) = (of(random.Next(4)), of(random.Next(4)), of(random.Next(4)), of(random.Next(4)));
                    (a[j], b[j]) = (of(random.Next(100)), of(100 + random.Next(100)));
                }
                var lanes = L.SelectEqualEither(L.Load(ref x1[0], 0), L.Load(ref y1[0], 0), L.Load(ref x2[0], 0), L.Load(ref y2[0], 0),
                    L.Load(ref a[0], 0), L.Load(ref b[0], 0));
                for (int j = 0; j < L.Count; j++)
                    Assert.That(L.Element(lanes, j), Is.EqualTo(x1[j].Equals(y1[j]) || x2[j].Equals(y2[j]) ? a[j] : b[j]), $"{typeof(L).Name} lane {j}");
            }
        }
    }

    private static World Make(int count, HolePattern holes)
    {
        var world = new World();
        var random = new Random(count);
        world.Reserve<Hue, Dim, Tilt, Heap, Haul, Lean, Fund, Grain>(count);
        for (int i = 0; i < count; i++)
        {
            var e = world.CreateEntity(new Hue((byte)random.Next(256)), new Dim((byte)random.Next(256)), new Tilt((sbyte)random.Next(-128, 128)),
                new Heap((ushort)random.Next(65536)), new Haul((ushort)random.Next(65536)), new Lean((short)random.Next(-32768, 32768)),
                new Fund(random.NextInt64(long.MinValue, long.MaxValue)), new Grain(random.Next(int.MinValue, int.MaxValue)));
            e.Set(new Tide(KernelTests.NextFloat(random, i) * 1e3), new Swell(KernelTests.NextFloat(random, i + 1)), new Wave(random.NextInt64()));
            e.Set(new Arc(KernelTests.NextFloat(random, i) * 40, KernelTests.NextFloat(random, i + 2) * 1e3, KernelTests.NextFloat(random, i + 3) * 30),
                new Dual(KernelTests.NextFloat(random, i + 4) * 8, KernelTests.NextFloat(random, i + 5)),
                new Tetra(random.NextInt64(), random.NextInt64(-1000, 1000), random.NextInt64(), random.NextInt64()));
            // a component the methods read, removed in place or disabled, leaves its row out: the table's words of rows
            // are masked (Tilt beside Dim: Rage and Sway read two columns with holes, so no one column decides). Removed
            // rows keep their place in the table whose rows pass where Dim is absent (Lift's excluded column decides).
            if (IsHole(holes, i, count))
            {
                if (i % 2 == 0) Remove(e);
                else Disable(e);
            }
        }
        return world;

        static void Remove(Entity e)
        {
            e.Remove<Dim>();
            e.Remove<Tilt>();
            e.Remove<Haul>();
            e.Remove<Grain>();
            e.Remove<Swell>();
        }

        static void Disable(Entity e)
        {
            e.Disable<Dim>();
            e.Disable<Tilt>();
            e.Disable<Haul>();
            e.Disable<Grain>();
            e.Disable<Swell>();
        }
    }

    private static bool IsHole(HolePattern holes, int row, int count) => holes switch
    {
        HolePattern.Dense => row % 3 == 1,
        HolePattern.Sparse => row % 97 == 5,
        HolePattern.Words => ((row >> 6) & 3) switch { 0 => true, 1 => (row & 63) == 17, _ => false },
        HolePattern.Ends => row == 0 || row == count - 1,
        _ => false,
    };

    // The bits of each double, every NaN as one (KernelTests.Same).
    private static long Bits(double value) => double.IsNaN(value) ? long.MinValue : BitConverter.DoubleToInt64Bits(value);

    // A hole's Tilt (removed or disabled) reads as 0: no method writes it.
    private static string Columns(World world)
    {
        var text = new System.Text.StringBuilder();
        foreach (var e in world.Entities)
            text.Append(e.Read<Hue>().Value).Append(',').Append(e.Has<Tilt>() ? e.Read<Tilt>().Value : 0).Append(',').Append(e.Read<Heap>().Value).Append(',')
                .Append(e.Read<Lean>().Value).Append(',').Append(e.Read<Fund>().Value).Append(',').Append(Bits(e.Read<Tide>().Value)).Append(',')
                .Append(e.Read<Wave>().Value).Append(',').Append(Bits(e.Read<Arc>().X)).Append(',').Append(Bits(e.Read<Arc>().Y)).Append(',')
                .Append(Bits(e.Read<Arc>().Z)).Append(',').Append(Bits(e.Read<Dual>().A)).Append(',').Append(Bits(e.Read<Dual>().B)).Append(',')
                .Append(e.Read<Tetra>().A).Append(',').Append(e.Read<Tetra>().B).Append(',').Append(e.Read<Tetra>().C).Append(',').Append(e.Read<Tetra>().D).Append(';');
        return text.ToString();
    }
}
