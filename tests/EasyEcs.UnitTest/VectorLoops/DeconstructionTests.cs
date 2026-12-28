using System;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Methods that deconstruct values (Kernel.Deconstruction.cs) and read a table through its type's own indexer and private
/// fields (Kernel.Inlining.cs), each required to get a vector loop: the pass gives what the method called row by row gives,
/// bit for bit.
/// </summary>
public static class Deconstructions
{
    public record struct Walker(float X, float Y, float Vx, float Vy) : IComponent { public float X = X, Y = Y, Vx = Vx, Vy = Vy; }
    public record struct Tally(int A, int B) : IComponent { public int A = A, B = B; }
    public record struct Small(byte V) : IComponent { public byte V = V; }
    public record struct Smaller(byte V) : IComponent { public byte V = V; }
    public record struct Corners : IComponent { public Pair Of; }
    public record struct Gauge : IComponent, ITracked
    {
        private float _level;
        public Gauge(float level) => _level = level;
        public readonly float Level => _level;
        public void Fill(float by) { if (by > 0) _level += by; }
        public float this[int scale] { readonly get => _level * scale; set => _level = value / scale; }
    }

    public struct Stake
    {
        public float X, Y;
        public readonly void Deconstruct(out float x, out float y) { x = X; y = Y; }
    }

    public readonly record struct Mark(float X, float Y, int Weight);
    public record struct Leg(Stake From, Stake To);

    [InlineArray(16)] public struct Stakeout { private (float X, float Y) _first; }
    [InlineArray(8)] public struct Stakes { private Stake _first; }
    [InlineArray(4)] public struct Marks { private Mark _first; }
    [InlineArray(3)] public struct Legs { private Leg _first; }
    [InlineArray(2)] public struct Pair { private Stake _first; }

    /// <summary>A table that keeps its storage to itself, behind its indexer.</summary>
    public struct Map : ISingletonComponent
    {
        public const int Count = 16;
        private Stakeout _points;
        private Stakes _spots;
        private Vault _vault;
        private float Scale { get; set; }
        public Marks Marks;
        public Legs Legs;

        public (float X, float Y) this[int i] { readonly get => _points[i]; set => _points[i] = value; }
        public readonly Stake Stand(int i) => _spots[i];
        public readonly float Weighed(float x) => x * Scale + _vault.Held;

        public static Map Drawn(Random random)
        {
            var map = new Map { Scale = 0.75f, _vault = new Vault(3) };
            for (int i = 0; i < Count; i++) map[i] = (random.Next(-40, 40) * 0.5f, random.Next(-40, 40) * 0.5f);
            map[9] = map[2]; // a tie
            for (int i = 0; i < 8; i++) map._spots[i] = new Stake { X = random.NextSingle() * 20 - 10, Y = i == 5 ? float.NaN : random.NextSingle() };
            for (int i = 0; i < 4; i++) map.Marks[i] = new Mark(random.NextSingle(), -i, i * 3 - 4);
            for (int i = 0; i < 3; i++) map.Legs[i] = new Leg(new Stake { X = i + 0.5f, Y = -i }, new Stake { X = random.NextSingle(), Y = i });
            return map;
        }
    }

    public struct Vault(float held) { internal float Held { get; private set; } = held; }

    /// <summary>The nearest of the map's points, deconstructed in the loop of a helper.</summary>
    private static void Steer(ref Walker w, in Map map)
    {
        float best = float.MaxValue, tx = 0, ty = 0;
        for (int i = 0; i < Map.Count; i++)
        {
            var (x, y) = map[i];
            float d = (x - w.X) * (x - w.X) + (y - w.Y) * (y - w.Y);
            if (d < best) (best, tx, ty) = (d, x, y);
        }
        float length = MathF.Sqrt(best) + 1e-3f;
        (w.Vx, w.Vy) = ((tx - w.X) / length, (ty - w.Y) / length);
        w.X += w.Vx;
        w.Y += w.Vy;
    }

    private static (float X, float Y) Turned(float x, float y) => (-y, x);

    private static (float Low, float High) Ordered(float a, float b)
    {
        if (a > b) return (b, a);
        return (a, b);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfAnIndexer(ref Walker w, in Map map) => Steer(ref w, in map);

    [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
    public static void OfAnIndexerParallel(ref Walker w, in Map map) => Steer(ref w, in map);

    [ForEach(SimdMode = SimdMode.Require), Changed<Gauge>]
    public static void OfAnIndexerChanged(ref Walker w, in Map map) => Steer(ref w, in map);

    [ForEach(SimdMode = SimdMode.Require)]
    public static void ByField(ref Walker w, in Map map) { for (int i = 0; i < 16; i++) if (map[i].X > w.X) w.Y += map[i].Y; }

    // the type's own Deconstruct, of a method's value and of a foreach's element
    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfOwnDeconstruct(ref Walker w, in Map map)
    {
        for (int i = 0; i < 8; i++)
        {
            var (x, y) = map.Stand(i);
            if (x > w.X) (w.X, w.Y) = (x, w.X + y);
        }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfARecord(ref Walker w, ref Tally t, in Map map)
    {
        foreach (var mark in map.Marks)
        {
            var (x, _, weight) = mark;
            w.X += x;
            t.A += weight;
        }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Nested(ref Walker w, in Map map)
    {
        for (int i = 0; i < 3; i++)
        {
            var ((fromX, fromY), (toX, _)) = map.Legs[i];
            w.Vx += fromX * toX - fromY;
        }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void MixedTargets(ref Walker w)
    {
        float kept = w.Vx;
        (w.X, var old, float next) = (w.Y, w.X, w.X + 1);
        (kept, _) = (kept + old, next);
        (w.Vx, w.Vy) = (kept, next);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Swaps(ref Walker w, ref Tally t)
    {
        (w.X, w.Y, w.Vx, w.Vy) = (w.Y, w.Vx, w.Vy, w.X);
        if (t.A > t.B) (t.A, t.B) = (t.B, t.A);
        (int a, int b) = (t.A, t.B);
        (a, b) = (b, a + b);
        (t.A, t.B) = (a, b - 3);
        (w.Vy, _) = (t.A, w.X); // a literal's part converted to its target's type
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfTuples(ref Walker w)
    {
        (w.X, w.Y) = Turned(w.X, w.Y);
        var (low, high) = Ordered(w.Vx, w.Vy);
        var whole = (low, Wide: high + 1);
        (float A, float B) other = (2f, low);
        (whole, other) = (other, whole);
        (w.Vx, w.Vy) = (whole.Item1 + other.B, whole.Wide - other.A);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfALane(ref Corners c, ref Tally t)
    {
        for (int i = 0; i < 2; i++)
        {
            var (x, y) = c.Of[i];
            t.A += x < y ? 1 : 0;
        }
        foreach (var corner in c.Of) if (corner.X > 0) t.B++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfNarrow(ref Small s, ref Smaller t)
    {
        var (a, b) = (s.V + 200, t.V - 7);
        (s.V, t.V) = (t.V, (byte)(a + s.V));
        (a, b) = (b, a);
        if (a > 40) t.V = (byte)(a - b);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfNarrowSteps(ref Small s, in Smaller t)
    {
        int sum = 0, last = 1;
        for (int i = 0; i < 4; i++) (sum, last) = (sum + t.V * i, sum);
        s.V = (byte)(sum - last);
    }

    // a setter and an indexer of a component over a field it keeps to itself, and a method that writes it
    [ForEach(SimdMode = SimdMode.Require)]
    public static void OwnField(ref Gauge g, in Walker w, in Map map)
    {
        g.Fill(map.Weighed(w.X));
        g[4] = g[2] + w.Y;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfOwnField(ref Walker w, in Gauge g) => (w.X, w.Y) = (g.Level, g[3]);
}

[TestFixture]
public class DeconstructionTests
{
    private static World Filled(int rows, out Entity[] entities)
    {
        var world = new World();
        var random = new Random(rows);
        world.Reserve<Deconstructions.Walker, Deconstructions.Tally, Deconstructions.Gauge>(rows);
        world.GetOrAddSingleton(Deconstructions.Map.Drawn(random));
        float[] odd = [float.NaN, 0f, -0f, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue];
        float Value(int i) => i % 11 == 4 ? odd[i / 11 % odd.Length] : random.NextSingle() * 40 - 20;
        entities = new Entity[rows];
        for (int i = 0; i < rows; i++)
        {
            entities[i] = world.CreateEntity(new Deconstructions.Walker(Value(i), Value(i + 3), Value(i + 5), Value(i + 6)),
                new Deconstructions.Tally(random.Next(-9, 9), random.Next()), new Deconstructions.Gauge(Value(i + 7)));
            var corners = new Deconstructions.Corners();
            for (int k = 0; k < 2; k++) corners.Of[k] = new Deconstructions.Stake { X = Value(i + k), Y = Value(i) };
            entities[i].Set(corners);
            entities[i].Set(new Deconstructions.Small((byte)random.Next(256)));
            entities[i].Set(new Deconstructions.Smaller((byte)random.Next(256)));
        }
        return world;
    }

    private static int Bits(float value) => float.IsNaN(value) ? int.MinValue : BitConverter.SingleToInt32Bits(value);

    private static int[] Bits(Entity[] entities) =>
    [
        .. entities.SelectMany(e =>
        {
            var w = e.Read<Deconstructions.Walker>();
            var (t, g) = (e.Read<Deconstructions.Tally>(), e.Read<Deconstructions.Gauge>());
            return new[] { Bits(w.X), Bits(w.Y), Bits(w.Vx), Bits(w.Vy), t.A, t.B, e.Read<Deconstructions.Small>().V, e.Read<Deconstructions.Smaller>().V, Bits(g.Level) };
        }),
    ];

    private delegate void Row(Entity e, in Deconstructions.Map map);

    private static void Same(Action<World> pass, Row row)
    {
        foreach (int count in new[] { 1, 3, 8, 17, 64, 100, 333 })
        {
            using var world = Filled(count, out var entities);
            using var twin = Filled(count, out var twins);
            for (int round = 0; round < 3; round++)
            {
                pass(world);
                foreach (var e in twins) row(e, in twin.GetSingleton<Deconstructions.Map>());
                Assert.That(Bits(entities), Is.EqualTo(Bits(twins)), $"{count} rows, round {round}");
            }
        }
    }

    private static ref Deconstructions.Walker Walker(Entity e) => ref e.Get<Deconstructions.Walker>();
    private static ref Deconstructions.Tally Tally(Entity e) => ref e.Get<Deconstructions.Tally>();

    [Test]
    public void AnElementOfATableThroughItsIndexer()
    {
        static void Row(Entity e, in Deconstructions.Map map) => Deconstructions.OfAnIndexer(ref Walker(e), in map);
        Same(Deconstructions.OfAnIndexer, Row);
        Same(Deconstructions.OfAnIndexerParallel, Row);
        Same(Deconstructions.ByField, static (Entity e, in Deconstructions.Map map) => Deconstructions.ByField(ref Walker(e), in map));
    }

    [Test]
    public void AMaskedPassToo()
    {
        using var world = Filled(150, out var entities);
        using var twin = Filled(150, out var twins);
        world.Update();
        ulong since = world.ChangeTick;
        world.Update();
        for (int i = 0; i < 150; i += 1 + i % 5) entities[i].Set(new Deconstructions.Gauge(i));
        Deconstructions.OfAnIndexerChanged(world, since);
        for (int i = 0; i < 150; i += 1 + i % 5)
        {
            twins[i].Set(new Deconstructions.Gauge(i));
            Deconstructions.OfAnIndexer(ref Walker(twins[i]), in twin.GetSingleton<Deconstructions.Map>());
        }
        Assert.That(Bits(entities), Is.EqualTo(Bits(twins)));
    }

    [Test]
    public void ByTheTypesOwnDeconstruct()
    {
        Same(Deconstructions.OfOwnDeconstruct, static (Entity e, in Deconstructions.Map map) => Deconstructions.OfOwnDeconstruct(ref Walker(e), in map));
        Same(Deconstructions.OfARecord, static (Entity e, in Deconstructions.Map map) => Deconstructions.OfARecord(ref Walker(e), ref Tally(e), in map));
        Same(Deconstructions.Nested, static (Entity e, in Deconstructions.Map map) => Deconstructions.Nested(ref Walker(e), in map));
    }

    [Test]
    public void IntoLocalsLanesAndDiscards()
    {
        Same(Deconstructions.MixedTargets, static (Entity e, in Deconstructions.Map _) => Deconstructions.MixedTargets(ref Walker(e)));
        Same(Deconstructions.Swaps, static (Entity e, in Deconstructions.Map _) => Deconstructions.Swaps(ref Walker(e), ref Tally(e)));
        Same(Deconstructions.OfTuples, static (Entity e, in Deconstructions.Map _) => Deconstructions.OfTuples(ref Walker(e)));
        Same(Deconstructions.OfALane, static (Entity e, in Deconstructions.Map _) => Deconstructions.OfALane(ref e.Get<Deconstructions.Corners>(), ref Tally(e)));
        Same(Deconstructions.OfNarrow, static (Entity e, in Deconstructions.Map _) => Deconstructions.OfNarrow(ref e.Get<Deconstructions.Small>(), ref e.Get<Deconstructions.Smaller>()));
        Same(Deconstructions.OfNarrowSteps, static (Entity e, in Deconstructions.Map _) => Deconstructions.OfNarrowSteps(ref e.Get<Deconstructions.Small>(), e.Read<Deconstructions.Smaller>()));
    }

    [Test]
    public void AFieldAStructKeepsToItself()
    {
        Same(Deconstructions.OwnField, static (Entity e, in Deconstructions.Map map) => Deconstructions.OwnField(ref e.Get<Deconstructions.Gauge>(), Walker(e), in map));
        Same(Deconstructions.OfOwnField, static (Entity e, in Deconstructions.Map _) => Deconstructions.OfOwnField(ref Walker(e), e.Read<Deconstructions.Gauge>()));
    }

    [Test]
    public void AllocatesNothing()
    {
        using var world = Filled(200, out _);
        Assert.That(Allocations.Steady(() => { Deconstructions.OfAnIndexer(world); Deconstructions.OwnField(world); }, 10, 1), Is.Zero);
    }
}
