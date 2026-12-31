using System;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct Trail(float X, float Y, float Z) : IComponent { public float X = X, Y = Y, Z = Z; }
public record struct Veer(float X, float Y, float Z) : IComponent { public float X = X, Y = Y, Z = Z; }
public record struct Dial(float Angle, float Reach) : IComponent { public float Angle = Angle, Reach = Reach; }
public record struct Tint(float R, float G, float B, float A) : IComponent { public float R = R, G = G, B = B, A = A; }
public record struct FarSpot(double X, double Y, double Z) : IComponent { public double X = X, Y = Y, Z = Z; }
public record struct Tally3(int A, int B, int C) : IComponent { public int A = A, B = B, C = C; }
public record struct Lull(int Ticks) : IComponent { public int Ticks = Ticks; }
public record struct Verve(int Points) : IComponent { public int Points = Points; }
public record struct Vault(long Coins) : IComponent { public long Coins = Coins; }
[InlineArray(16)] public struct Marks { private Dial _first; }
public struct Buoys : ISingletonComponent { public Marks At; }

/// <summary>The rules both worlds run: as vector loops (<see cref="FieldLanes"/>) and row by row (<see cref="FieldRows"/>).</summary>
public static class FieldRules
{
    /// <summary>Statements of one field between statements of all three.</summary>
    public static void Fall(ref Trail p, ref Veer v)
    {
        v.Y -= 0.16f;
        p.X += v.X;
        p.Y += v.Y;
        p.Z += v.Z;
        if (p.Y < 0)
        {
            p.Y = 0;
            v.Y = 0;
        }
    }

    /// <summary>One of two fields written, the other left alone.</summary>
    public static void Turn(ref Dial d) => d.Angle += 0.25f;

    public static void Wrap(ref Dial d)
    {
        d.Angle += 0.25f;
        if (d.Angle > 6.25f) d.Angle -= 6.25f;
    }

    /// <summary>Three of four fields, the fourth any bits.</summary>
    public static void Fade(ref Tint t)
    {
        t.R *= 0.5f;
        t.G *= 0.5f;
        t.B *= 0.5f;
    }

    /// <summary>Sets of two fields and of one, in doubles.</summary>
    public static void Settle(ref FarSpot p)
    {
        p.X *= 0.5;
        p.Y -= 1.5;
        p.Z *= 0.5;
        if (p.Y < 0) p.Y = 0;
    }

    public static void Count(ref Tally3 t)
    {
        t.A += 1;
        t.B += 1;
        t.C += 1;
        if (t.C > 3) t.C = 0;
    }

    /// <summary>One less under a condition, and under its opposite with another.</summary>
    public static void Hurt(ref Lull g, ref Verve v)
    {
        if (g.Ticks > 0) g.Ticks -= 1;
        else if (v.Points > 0) v.Points -= 1;
    }

    /// <summary>Two conditions at once; a zero and a one more under a mask.</summary>
    public static void Hit(ref Lull g, ref Verve v)
    {
        if (g.Ticks > 0 && v.Points > 0)
        {
            v.Points += 1;
            g.Ticks = 0;
        }
        else if (v.Points == -1) v.Points++;
    }

    public static void Spend(ref Vault v, in Dial d)
    {
        if (v.Coins > 0) v.Coins--;
        else if (v.Coins < -1) v.Coins = 0;
    }

    /// <summary>The nearest of sixteen, its elements read in every step.</summary>
    public static void Seek(ref Dial d, in Buoys buoys)
    {
        float best = float.MaxValue, x = 0, y = 0;
        for (int i = 0; i < 16; i++)
        {
            float dx = buoys.At[i].Angle - d.Angle, dy = buoys.At[i].Reach - d.Reach, far = dx * dx + dy * dy;
            if (far < best)
            {
                best = far;
                x = buoys.At[i].Angle;
                y = buoys.At[i].Reach;
            }
        }
        d.Angle += (x - d.Angle) * 0.25f;
        d.Reach += (y - d.Reach) * 0.25f;
    }

    /// <summary>A sum and differences with products on either side.</summary>
    public static void Mix(ref Trail p, in Veer v)
    {
        p.X = v.X * v.Y - p.X;
        p.Y = p.Y - v.X * v.Z;
        p.Z += v.Z * 0.5f;
    }
}

public static partial class FieldLanes
{
    [ForEach(SimdMode = SimdMode.Require)] internal static void Fall(ref Trail p, ref Veer v) => FieldRules.Fall(ref p, ref v);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Turn(ref Dial d) => FieldRules.Turn(ref d);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Wrap(ref Dial d) => FieldRules.Wrap(ref d);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Fade(ref Tint t) => FieldRules.Fade(ref t);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Settle(ref FarSpot p) => FieldRules.Settle(ref p);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Count(ref Tally3 t) => FieldRules.Count(ref t);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Hurt(ref Lull g, ref Verve v) => FieldRules.Hurt(ref g, ref v);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Hit(ref Lull g, ref Verve v) => FieldRules.Hit(ref g, ref v);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Spend(ref Vault v, in Dial d) => FieldRules.Spend(ref v, in d);
    [ForEach(SimdMode = SimdMode.Require)] internal static void Seek(ref Dial d, in Buoys buoys) => FieldRules.Seek(ref d, in buoys);
    [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)] internal static void Mix(ref Trail p, in Veer v) => FieldRules.Mix(ref p, in v);
}

public static partial class FieldRows
{
    [ForEach(SimdMode = SimdMode.Off)] internal static void Fall(ref Trail p, ref Veer v) => FieldRules.Fall(ref p, ref v);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Turn(ref Dial d) => FieldRules.Turn(ref d);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Wrap(ref Dial d) => FieldRules.Wrap(ref d);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Fade(ref Tint t) => FieldRules.Fade(ref t);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Settle(ref FarSpot p) => FieldRules.Settle(ref p);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Count(ref Tally3 t) => FieldRules.Count(ref t);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Hurt(ref Lull g, ref Verve v) => FieldRules.Hurt(ref g, ref v);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Hit(ref Lull g, ref Verve v) => FieldRules.Hit(ref g, ref v);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Spend(ref Vault v, in Dial d) => FieldRules.Spend(ref v, in d);
    [ForEach(SimdMode = SimdMode.Off)] internal static void Seek(ref Dial d, in Buoys buoys) => FieldRules.Seek(ref d, in buoys);
}

/// <summary>
/// Methods that treat a component's fields differently run in place over its lanes (D197), an integer step under a condition
/// as its mask (D197), a multiply-add under FloatMode.Fast (D198): against the methods row by row, bit for bit.
/// </summary>
public class FieldLaneTests
{
    /// <summary>Floats of every kind: NaNs whose bits a sum would change (signalling, with payloads), both zeros, infinities.</summary>
    private static float Any(Random random) => random.Next(12) switch
    {
        0 => BitConverter.Int32BitsToSingle(0x7f800001 + random.Next(1 << 20)),
        1 => BitConverter.Int32BitsToSingle(unchecked((int)0xffc00000) + random.Next(1 << 20)),
        2 => -0f,
        3 => float.PositiveInfinity,
        4 => float.NegativeInfinity,
        _ => random.NextSingle() * 20 - 10,
    };

    private static (World World, Entity[] Rows) Create(int count, bool holes, bool finite = false)
    {
        var world = new World();
        var random = new Random(count);
        float F() => finite ? random.NextSingle() * 20 - 10 : Any(random);
        world.AddSingleton<Buoys>();
        for (int k = 0; k < 16; k++) world.GetSingleton<Buoys>().At[k] = new Dial(k * 3 % 17 - 8, k * 5 % 13 - 6);
        var entities = new Entity[count];
        world.Reserve<Trail, Veer, Dial, Tint, FarSpot, Tally3, Lull, Verve, Vault>(count);
        for (int i = 0; i < count; i++)
        {
            var e = entities[i] = world.CreateEntity(new Trail(F(), F(), F()), new Veer(F(), F(), F()), new Dial(F(), F()), new Tint(F(), F(), F(), F()),
                new FarSpot(F(), F(), F()), new Tally3(random.Next(5), random.Next(5), random.Next(5)), new Lull(random.Next(-3, 4)), new Verve(random.Next(-3, 4)),
                new Vault(random.Next(4) == 0 ? long.MinValue : random.Next(-3, 4)));
            if (!holes || random.Next(3) != 0) continue;
            e.Remove<Veer>();
            e.Remove<Verve>();
        }
        return (world, entities);
    }

    private static byte[] Bits<T>(Entity[] entities) where T : struct, IComponent =>
        entities.Where(e => e.Has<T>()).SelectMany(e => MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in e.Get<T>())).ToArray()).ToArray();

    [Test]
    public void AMethodOfSomeFieldsMatchesTheMethodRowByRow([Values(1, 3, 5, 8, 11, 16, 17, 23, 48, 64, 65, 100, 333, 1_003)] int count, [Values] bool holes)
    {
        var (lanes, a) = Create(count, holes);
        var (rows, b) = Create(count, holes);
        for (int tick = 0; tick < 3; tick++)
        {
            FieldLanes.Fall(lanes); FieldRows.Fall(rows);
            FieldLanes.Turn(lanes); FieldRows.Turn(rows);
            FieldLanes.Wrap(lanes); FieldRows.Wrap(rows);
            FieldLanes.Fade(lanes); FieldRows.Fade(rows);
            FieldLanes.Settle(lanes); FieldRows.Settle(rows);
            FieldLanes.Count(lanes); FieldRows.Count(rows);
            FieldLanes.Hurt(lanes); FieldRows.Hurt(rows);
            FieldLanes.Hit(lanes); FieldRows.Hit(rows);
            FieldLanes.Spend(lanes); FieldRows.Spend(rows);
            FieldLanes.Seek(lanes); FieldRows.Seek(rows);
        }

        Assert.That(Bits<Trail>(a), Is.EqualTo(Bits<Trail>(b)));
        Assert.That(Bits<Veer>(a), Is.EqualTo(Bits<Veer>(b)));
        Assert.That(Bits<Dial>(a), Is.EqualTo(Bits<Dial>(b)));
        Assert.That(Bits<Tint>(a), Is.EqualTo(Bits<Tint>(b)));
        Assert.That(Bits<FarSpot>(a), Is.EqualTo(Bits<FarSpot>(b)));
        Assert.That(Bits<Tally3>(a), Is.EqualTo(Bits<Tally3>(b)));
        Assert.That(Bits<Lull>(a), Is.EqualTo(Bits<Lull>(b)));
        Assert.That(Bits<Verve>(a), Is.EqualTo(Bits<Verve>(b)));
        Assert.That(Bits<Vault>(a), Is.EqualTo(Bits<Vault>(b)));
        lanes.Dispose();
        rows.Dispose();
    }

    /// <summary>A multiply-add rounds once where the hardware fuses it: within one rounding of the product from the method's.</summary>
    [Test]
    public void AFastProductAndSumIsWithinTheProductsRounding([Values(5, 100, 1_003)] int count, [Values] bool holes)
    {
        var (lanes, a) = Create(count, holes, finite: true);
        FieldLanes.Mix(lanes);
        var (rows, b) = Create(count, holes, finite: true);
        for (int i = 0; i < count; i++)
        {
            ref var want = ref b[i].Get<Trail>();
            if (b[i].Has<Veer>()) FieldRules.Mix(ref want, in b[i].Get<Veer>());
            var got = a[i].Get<Trail>();
            Assert.That(got.X, Is.EqualTo(want.X).Within(2e-5));
            Assert.That(got.Y, Is.EqualTo(want.Y).Within(2e-5));
            Assert.That(got.Z, Is.EqualTo(want.Z).Within(2e-5));
        }
        lanes.Dispose();
        rows.Dispose();
    }

    [Test]
    public void AFieldsLanesAreThoseOfItsPlace([Range(2, 4)] int fields)
    {
        for (int set = 0; set < 1 << fields; set++)
            for (int place = 0; place < (fields == 3 ? 3 : 1); place++)
            {
                var ints = Interleaved.Fields32(set, fields, place);
                var longs = Interleaved.Fields64(set, fields, place);
                var ints512 = Interleaved.Fields32In512(set, fields, place);
                var longs512 = Interleaved.Fields64In512(set, fields, place);
                int Lane(int count, int j) => (set >> (place * count + j) % fields & 1) != 0 ? -1 : 0;
                for (int j = 0; j < Vector<int>.Count; j++) Assert.That(ints[j], Is.EqualTo(Lane(Vector<int>.Count, j)));
                for (int j = 0; j < Vector<long>.Count; j++) Assert.That(longs[j], Is.EqualTo(Lane(Vector<long>.Count, j)));
                for (int j = 0; j < 16; j++) Assert.That(ints512[j], Is.EqualTo(Lane(16, j)));
                for (int j = 0; j < 8; j++) Assert.That(longs512[j], Is.EqualTo(Lane(8, j)));
            }
    }

    private const string Shapes = """
        public record struct P(float X, float Y, float Z) : IComponent { public float X = X, Y = Y, Z = Z; }
        public record struct T(int N) : IComponent { public int N = N; }
        public record struct L(int N) : IComponent { public int N = N; }
        """;

    // the masks of a rule's fields, one per vector of a chunk; a mask as the number it is, below Vector512
    [TestCase("[ForEach] static void A(ref P p) { p.X += 1; p.Y += 1; p.Z += 1; if (p.Y < 0) p.Y = 0; }", "var __f2_2 = __Interleaved.Fields32In512(2, 3, 2);", true)]
    [TestCase("[ForEach] static void A(ref P p) { p.X += 1; p.Y += p.X; p.Z += 1; }", ".Fields32", false)] // a field from another
    [TestCase("[ForEach] static void A(ref T t) { if (t.N > 0) t.N -= 1; }", "LI.DecrementWhereGreaterThan(", true)]
    [TestCase("[ForEach] static void A(ref T t) { if (t.N == 0) t.N += 1; }", "LI.IncrementWhereEqual(", true)]
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(ref P p) { p.X = p.Y * p.Z + p.X; }", ".MultiplyAddEstimate(", true)]
    [TestCase("[ForEach] static void A(ref P p) { p.X = p.Y * p.Z + p.X; }", ".MultiplyAddEstimate(", false)]
    public void TheLoopIsWrittenAs(string method, string text, bool written)
    {
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile("using EasyEcs;\n" + Shapes, $"using EasyEcs; [EcsSystem] public ref struct S {{ {method} }}"),
            out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Concat(output.SyntaxTrees.Where(GeneratorTests.IsCode).Select(t => t.ToString()));
        Assert.That(generated.Contains(text), Is.EqualTo(written), generated);
    }
}
