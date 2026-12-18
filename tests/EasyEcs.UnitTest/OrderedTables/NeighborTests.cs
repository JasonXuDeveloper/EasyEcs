using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// The pair methods store a neighbor's index as the tie-break the reference walks compare within one pass, not as a
// reference to the entity (EECS130).
#pragma warning disable EECS130

public partial record struct PairSpot(float X, float Y) : IComponent;
public partial record struct PairDrift(float X, float Y) : IComponent;
public partial record struct PairShove(float X, float Y) : IComponent;
public partial record struct PairSight(float Range) : IComponent;
public partial record struct PairPrey(int Index, float Distance) : IComponent;
public partial record struct PairHunter : IComponent;
public partial record struct PairQuarry : IComponent;
public partial record struct PairSeeking : IComponent;
public partial record struct PairSpot3(System.Numerics.Vector3 At) : IComponent;
public partial record struct Clock3(float Step) : ISingletonComponent;
public partial record struct PairCount(int Value) : IComponent;
public partial record struct PairReach(float Value) : ISingletonComponent;
public partial record struct PairTarget(EntityId Id, float Distance, bool Held) : IComponent;
public partial record struct PairLoot(bool Taken, int By, int Order) : IComponent, ITracked;
public partial record struct PairBag(int Count) : IComponent;
public partial record struct PairHeat(int Value) : IComponent, ITracked;
public partial record struct PairItem(int Loot);
public partial record struct PairZone(int Id) : IComponent, IGroup { public readonly int Group => Id; }

/// <summary>
/// The pairs a pass met, in its order: their count, the sum of their keys, the first and the last (associative, not
/// commutative: the chunks' results must be combined in order).
/// </summary>
public struct PairTally : ISingletonComponent, IReduction<PairTally>
{
    public int Count;
    public long Sum, First, Last;

    public static PairTally Identity => default;

    public static PairTally Combine(PairTally a, PairTally b) =>
        a.Count == 0 ? b : b.Count == 0 ? a : new PairTally { Count = a.Count + b.Count, Sum = a.Sum + b.Sum, First = a.First, Last = b.Last };

    public void Add(long key)
    {
        if (Count++ == 0) First = key;
        Last = key;
        Sum += key;
    }
}

/// <summary>The squared distances of the pairs within range: a float sum, rounded per chunk.</summary>
[Sum]
public partial struct PairSpread : ISingletonComponent
{
    public float Distance;
}

/// <summary>The pairs met over every pass: a total.</summary>
[Accumulate, Sum]
public partial struct PairTotal : ISingletonComponent
{
    public long Pairs;
}

/// <summary>
/// A partial pair method whose cutoff is a singleton: its test names the implementing part's parameters, which the
/// generator looked up among the declaring part's and threw on (KeyNotFoundException: CS8785, every file dropped).
/// </summary>
[EcsSystem]
public ref partial struct PartialPairCountSystem
{
    [ForEach]
    static partial void Count(in PairSpot p, ref PairCount near, [Neighbor] in PairSpot q, in PairReach reach);

    static partial void Count(in PairSpot p, ref PairCount near, in PairSpot q, in PairReach reach)
    {
        float dx = q.X - p.X;
        float dy = q.Y - p.Y;
        if (dx * dx + dy * dy < reach.Value * reach.Value) near.Value++;
    }
}

/// <summary>Pair methods ([Neighbor]): what the tests run against the pairs a loop over both sides would visit.</summary>
public static class Neighbors
{
    public const float Range = 1f;
    public const float Drag = 0.5f;

    /// <summary>The crowd's separation: a vector loop of a cluster of rows against each neighbor.</summary>
    [ForEach]
    public static void Separate(in PairSpot p, in PairDrift v, ref PairShove push, [Neighbor] in PairSpot q, [Neighbor] in PairDrift u)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= Range * Range || d2 == 0) return;
        float w = Range * Range - d2;
        push.X += w * (dx + Drag * (u.X - v.X));
        push.Y += w * (dy + Drag * (u.Y - v.Y));
    }

    /// <summary>The same, one pair at a time (it takes the neighbor's entity): bit for bit the vector loop's.</summary>
    [ForEach]
    public static void SeparateRows(in PairSpot p, in PairDrift v, ref PairShove push, [Neighbor] in PairSpot q, [Neighbor] in PairDrift u, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= Range * Range || d2 == 0 || other.Id.Index < 0) return;
        float w = Range * Range - d2;
        push.X += w * (dx + Drag * (u.X - v.X));
        push.Y += w * (dy + Drag * (u.Y - v.Y));
    }

    /// <summary>The same with no cutoff test the generator reads: every pair runs (the test is a call).</summary>
#pragma warning disable EECS106 // the point: every pair runs
    [ForEach]
    public static void SeparateAll(in PairSpot p, in PairDrift v, ref PairShove push, [Neighbor] in PairSpot q, [Neighbor] in PairDrift u)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (Far(d2) || d2 == 0) return;
        float w = Range * Range - d2;
        push.X += w * (dx + Drag * (u.X - v.X));
        push.Y += w * (dy + Drag * (u.Y - v.Y));
    }

#pragma warning restore EECS106

    private static bool Far(float d2) => d2 >= Range * Range;

    /// <summary>The test as the condition of the rest of the body, the cutoff a singleton.</summary>
    [ForEach]
    public static void Count(in PairSpot p, ref PairCount near, [Neighbor] in PairSpot q, in PairReach reach)
    {
        float dx = q.X - p.X;
        float dy = q.Y - p.Y;
        if (dx * dx + dy * dy < reach.Value * reach.Value) near.Value++;
    }

    /// <summary>A hunter's nearest quarry within its own sight (a cutoff per row), ties to the lower entity index.</summary>
    [ForEach]
    [With<PairHunter>]
    public static void Hunt(in PairSpot p, in PairSight sight, ref PairPrey prey, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= sight.Range * sight.Range || d2 > prey.Distance || d2 == prey.Distance && other.Id.Index >= prey.Index) return;
        prey = new PairPrey(other.Id.Index, d2);
    }

    /// <summary>Three axes through Vector3.DistanceSquared.</summary>
    [ForEach]
    public static void Near3(in PairSpot3 p, ref PairCount near, [Neighbor] in PairSpot3 q)
    {
        if (System.Numerics.Vector3.DistanceSquared(p.At, q.At) >= 4f) return;
        near.Value++;
    }

    /// <summary><see cref="Near3"/> writing both sides: each unordered pair once, a count on each row.</summary>
    [ForEach]
    public static void Near3Both(in PairSpot3 p, ref PairCount near, [Neighbor] in PairSpot3 q, [Neighbor] ref PairCount back)
    {
        if (System.Numerics.Vector3.DistanceSquared(p.At, q.At) >= 4f || p.At == q.At) return;
        near.Value++;
        back.Value++;
    }

    /// <summary>Three axes moving: every row a step of the clock along a direction of its own.</summary>
    [ForEach]
    public static void Drift3(ref PairSpot3 p, in PairDrift d, in Clock3 clock) =>
        p = new PairSpot3(p.At + new System.Numerics.Vector3(d.X, d.Y, d.X - d.Y) * clock.Step);

    [ForEach]
    public static void Reset3(ref PairCount near) => near = default;

    /// <summary>
    /// Keep the current target while it lives within sight: a pass before the pair method reads it through a lookup and
    /// leaves the hint in the target component (a distance below any pair's), so the pair method keeps it; otherwise
    /// the target is dropped and the pair method picks the nearest.
    /// </summary>
    [ForEach]
    public static void Keep(in PairSpot p, in PairSight sight, ref PairTarget target, Lookup<PairSpot> spots, Lookup<PairQuarry> quarries)
    {
        if (target.Held && quarries.Has(target.Id))
        {
            ref readonly var q = ref spots.Read(target.Id);
            float dx = p.X - q.X, dy = p.Y - q.Y;
            if (dx * dx + dy * dy < sight.Range * sight.Range)
            {
                target.Distance = -1;
                return;
            }
        }

        target = new PairTarget(default, float.PositiveInfinity, false);
    }

    /// <summary>The nearest quarry within sight unless the hint keeps the current one; ties to the lower entity index.</summary>
    [ForEach]
    [With<PairHunter>]
    public static void Acquire(in PairSpot p, in PairSight sight, ref PairTarget target, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= sight.Range * sight.Range || d2 > target.Distance || d2 == target.Distance && other.Id.Index >= target.Id.Index) return;
        target = new PairTarget(other.Id, d2, true);
    }

    /// <summary>
    /// A pickup: each collector takes the loot within range nobody took before it, a write of the neighbor
    /// (<c>[Neighbor] ref</c>), so the pairs run one at a time in the order of the tables' rows.
    /// </summary>
    [ForEach]
    [With<PairHunter>]
    public static void Pick(Entity self, in PairSpot p, ref PairBag bag, [Neighbor] in PairSpot q, [Neighbor] ref PairLoot loot)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= Range * Range || loot.Taken) return;
        loot = new PairLoot(true, self.Id.Index, bag.Count);
        bag.Count++;
    }

    /// <summary><see cref="Separate"/> on several threads (the vector loop over each chunk's clusters).</summary>
    [ForEach(Parallel = true)]
    public static void SeparateParallel(in PairSpot p, in PairDrift v, ref PairShove push, [Neighbor] in PairSpot q, [Neighbor] in PairDrift u)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= Range * Range || d2 == 0) return;
        float w = Range * Range - d2;
        push.X += w * (dx + Drag * (u.X - v.X));
        push.Y += w * (dy + Drag * (u.Y - v.Y));
    }

    /// <summary><see cref="SeparateRows"/> on several threads (one pair at a time).</summary>
    [ForEach(Parallel = true)]
    public static void SeparateRowsParallel(in PairSpot p, in PairDrift v, ref PairShove push, [Neighbor] in PairSpot q, [Neighbor] in PairDrift u, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= Range * Range || d2 == 0 || other.Id.Index < 0) return;
        float w = Range * Range - d2;
        push.X += w * (dx + Drag * (u.X - v.X));
        push.Y += w * (dy + Drag * (u.Y - v.Y));
    }

    /// <summary><see cref="Hunt"/> on several threads: a cutoff per row, the neighbor's entity.</summary>
    [ForEach(Parallel = true)]
    [With<PairHunter>]
    public static void HuntParallel(in PairSpot p, in PairSight sight, ref PairPrey prey, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= sight.Range * sight.Range || d2 > prey.Distance || d2 == prey.Distance && other.Id.Index >= prey.Index) return;
        prey = new PairPrey(other.Id.Index, d2);
    }

    /// <summary><see cref="Count"/> on several threads: the cutoff from a singleton.</summary>
    [ForEach(Parallel = true)]
    public static void CountParallel(in PairSpot p, ref PairCount near, [Neighbor] in PairSpot q, in PairReach reach)
    {
        float dx = q.X - p.X;
        float dy = q.Y - p.Y;
        if (dx * dx + dy * dy < reach.Value * reach.Value) near.Value++;
    }

    /// <summary>A tracked component of the row written on several threads: every row the pass runs for is stamped.</summary>
#pragma warning disable EECS053 // the point: a ref parameter stamps every row the pass runs for
    [ForEach(Parallel = true)]
    public static void Heat(in PairSpot p, ref PairHeat heat, [Neighbor] in PairSpot q)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y;
        if (dx * dx + dy * dy >= Range * Range) return;
        heat.Value++;
    }
#pragma warning restore EECS053

    /// <summary>The pairs within range, as a result of the pass (<c>Reduce&lt;T&gt;</c>): one pair at a time.</summary>
    [ForEach]
    public static void Tally(Entity self, in PairSpot p, [Neighbor] in PairSpot q, [Neighbor] Entity other, ref Reduce<PairTally> tally)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y;
        if (dx * dx + dy * dy >= Range * Range) return;
        tally.Value.Add((long)self.Id.Index << 32 | (uint)other.Id.Index);
    }

    /// <summary><see cref="Tally"/> on several threads: each chunk's result, combined in chunk order.</summary>
    [ForEach(Parallel = true)]
    public static void TallyParallel(Entity self, in PairSpot p, [Neighbor] in PairSpot q, [Neighbor] Entity other, ref Reduce<PairTally> tally)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y;
        if (dx * dx + dy * dy >= Range * Range) return;
        tally.Value.Add((long)self.Id.Index << 32 | (uint)other.Id.Index);
    }

    /// <summary>The squared distances of the pairs within range, a float result of the pass on several threads.</summary>
    [ForEach(Parallel = true)]
    public static void Spread(in PairSpot p, [Neighbor] in PairSpot q, ref Reduce<PairSpread> spread)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d = dx * dx + dy * dy;
        if (d < Range * Range) spread.Value.Distance += d;
    }

    /// <summary>The pairs within range added to a total ([Accumulate]) on several threads.</summary>
    [ForEach(Parallel = true)]
    public static void Total(in PairSpot p, [Neighbor] in PairSpot q, ref Reduce<PairTotal> total)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y;
        if (dx * dx + dy * dy < Range * Range) total.Value.Pairs++;
    }

    /// <summary>
    /// <see cref="Pick"/> into a buffer of the collector through <c>Mut&lt;T&gt;</c>: only the collectors that take
    /// loot are stamped.
    /// </summary>
    [ForEach]
    [With<PairHunter>]
    public static void PickInto(Entity self, in PairSpot p, Mut<DynamicBuffer<PairItem>> items, [Neighbor] in PairSpot q, [Neighbor] Entity other, [Neighbor] ref PairLoot loot)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= Range * Range || loot.Taken) return;
        loot = new PairLoot(true, self.Id.Index, items.Value.Count);
        items.Write().Add(new PairItem(other.Id.Index));
    }

    [ForEach]
    public static void ResetItems(ref DynamicBuffer<PairItem> items) => items.Clear();

#pragma warning disable EECS055 // a component with a bool among its fields, written whole: the layout this test uses
    [ForEach]
    public static void ResetLoot(ref PairLoot loot) => loot = default;
#pragma warning restore EECS055

    [ForEach]
    public static void ResetBag(ref PairBag bag) => bag = default;

    [ForEach]
    public static void Reset(ref PairShove push) => push = default;

    [ForEach]
    public static void ResetCount(ref PairCount near) => near = default;

    [ForEach]
    public static void ResetPrey(ref PairPrey prey) => prey = new PairPrey(-1, float.PositiveInfinity);

    /// <summary><see cref="Hunt"/> for the hunters that seek only (a presence bit): a filter that passes few rows.</summary>
    [ForEach]
    [With<PairHunter>, With<PairSeeking>]
    public static void Seek(in PairSpot p, in PairSight sight, ref PairPrey prey, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= sight.Range * sight.Range || d2 > prey.Distance || d2 == prey.Distance && other.Id.Index >= prey.Index) return;
        prey = new PairPrey(other.Id.Index, d2);
    }

    /// <summary>
    /// The pull of the quarries within each seeking hunter's sight, summed in the quarries' row order: a float sum whose
    /// bits follow the order of the pairs, over a filter that passes few rows (a vector loop of a cluster's lanes).
    /// </summary>
    [ForEach]
    [With<PairHunter>, With<PairSeeking>]
    public static void Sense(in PairSpot p, in PairSight sight, ref PairShove pull, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _)
    {
        float dx = q.X - p.X, dy = q.Y - p.Y, d2 = dx * dx + dy * dy, r2 = sight.Range * sight.Range;
        if (d2 >= r2) return;
        float w = r2 - d2;
        pull.X += w * dx;
        pull.Y += w * dy;
    }

    /// <summary><see cref="Sense"/> on several threads.</summary>
    [ForEach(Parallel = true)]
    [With<PairHunter>, With<PairSeeking>]
    public static void SenseParallel(in PairSpot p, in PairSight sight, ref PairShove pull, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _)
    {
        float dx = q.X - p.X, dy = q.Y - p.Y, d2 = dx * dx + dy * dy, r2 = sight.Range * sight.Range;
        if (d2 >= r2) return;
        float w = r2 - d2;
        pull.X += w * dx;
        pull.Y += w * dy;
    }

    /// <summary><see cref="Seek"/> on several threads.</summary>
    [ForEach(Parallel = true)]
    [With<PairHunter>, With<PairSeeking>]
    public static void SeekParallel(in PairSpot p, in PairSight sight, ref PairPrey prey, [Neighbor] in PairSpot q, [Neighbor] in PairQuarry _, [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
        if (d2 >= sight.Range * sight.Range || d2 > prey.Distance || d2 == prey.Distance && other.Id.Index >= prey.Index) return;
        prey = new PairPrey(other.Id.Index, d2);
    }
}

/// <summary>
/// Pair methods ([Neighbor] parameters): the sums of the pass equal a loop over every pair of rows bit for bit (the
/// pairs outside the cutoff add nothing), the vector loop equals the method per pair, the cutoff per row, a cutoff
/// from a singleton, three axes, entities moving between passes (boxes left, lists drawn again), several tables,
/// presence bits and tombstones, NaN positions, no allocation once warm.
/// </summary>
public class NeighborTests
{
    private static World Crowd(int count, float extent, int seed, bool tables = false, int threads = 0)
    {
        var world = threads > 0 ? new World(new WorldOptions { MaxDegreeOfParallelism = threads }) : new World();
        var random = new Random(seed);
        world.Reserve<PairSpot, PairDrift, PairShove>(count);
        for (int i = 0; i < count; i++)
        {
            var e = world.CreateEntity(new PairSpot((float)random.NextDouble() * extent, (float)random.NextDouble() * extent),
                new PairDrift((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f), new PairShove());
            if (tables && i % 3 == 0) e.Set(new PairCount(i)); // a second table
        }

        return world;
    }

    /// <summary>The method's sums over every pair, rows in the order the pass keeps them (its tables after the sort).</summary>
    private static Dictionary<EntityId, PairShove> Reference(World world)
    {
        var rows = new List<(EntityId Id, PairSpot P, PairDrift V)>();
        foreach (var item in world.Query<PairSpot, PairDrift>()) rows.Add((item.Entity.Id, item.Component1, item.Component2));
        var result = new Dictionary<EntityId, PairShove>();
        foreach (var (id, p, v) in rows)
        {
            var push = new PairShove();
            foreach (var (_, q, u) in rows) Neighbors.Separate(in p, in v, ref push, in q, in u);
            result[id] = push;
        }

        return result;
    }

    private static List<Entity> Entities<T>(World world) where T : struct, IComponent
    {
        var list = new List<Entity>();
        foreach (var item in world.Query<T>()) list.Add(item.Entity);
        return list;
    }

    private static Dictionary<EntityId, PairShove> Pushes(World world)
    {
        var result = new Dictionary<EntityId, PairShove>();
        foreach (var item in world.Query<PairShove>()) result[item.Entity.Id] = item.Component1;
        return result;
    }

    [TestCase(1, 4f)]
    [TestCase(7, 4f)]
    [TestCase(200, 10f)]
    [TestCase(2000, 40f)]
    [TestCase(2000, 2f)]
    public void SumsEqualEveryPairBitForBit(int count, float extent)
    {
        using var world = Crowd(count, extent, count);
        Neighbors.Separate(world); // sorts the rows: the reference walks them in that order
        Neighbors.Reset(world);
        Neighbors.Separate(world);
        var expected = Reference(world);
        var got = Pushes(world);
        Assert.That(got.Count, Is.EqualTo(count));
        foreach (var (id, push) in expected) Assert.That(got[id], Is.EqualTo(push), $"entity {id}");
    }

    [Test]
    public void VectorLoopEqualsPairsOneAtATimeAndEveryPair()
    {
        using var world = Crowd(3000, 30f, 3, tables: true);
        Neighbors.Separate(world);
        Neighbors.Reset(world);
        Neighbors.Separate(world);
        var vector = Pushes(world);
        Neighbors.Reset(world);
        Neighbors.SeparateRows(world);
        Assert.That(Pushes(world), Is.EqualTo(vector));
        Neighbors.Reset(world);
        Neighbors.SeparateAll(world);
        Assert.That(Pushes(world), Is.EqualTo(vector));
    }

    [Test]
    public void SeveralTablesTombstonesAndAbsentRowsAreRight()
    {
        using var world = Crowd(1500, 12f, 5, tables: true);
        var all = Entities<PairSpot>(world);
        for (int i = 0; i < all.Count; i += 7) all[i].Destroy();
        for (int i = 3; i < all.Count; i += 11)
            if (all[i].IsAlive) all[i].Disable<PairDrift>(); // fails both filters: no row of it runs, no neighbor reads it
        for (int pass = 0; pass < 3; pass++)
        {
            Neighbors.Reset(world);
            Neighbors.Separate(world);
            var got = Pushes(world);
            var expected = Reference(world);
            foreach (var (id, push) in expected) Assert.That(got[id], Is.EqualTo(push), $"entity {id}");
            Neighbors.Reset(world);
            Neighbors.SeparateRows(world);
            Assert.That(Pushes(world), Is.EqualTo(got), "the vector loop equals the pairs one at a time");
        }
    }

    [Test]
    public void ThePairStateKeepsOnlyTheTablesTheWorldKeeps()
    {
        // Rows regrouped through 100 zones: each zone is a new table, emptied when the rows move on and dropped by
        // TrimExcess. The pair state dropped its clusters with them (it kept one record per table ever met, and the
        // dropped tables with their columns, before), and every pass still equals every pair.
        using var world = Crowd(300, 10f, 3);
        world.GroupBy<PairZone>();
        for (int zone = 0; zone < 100; zone++)
        {
            world.SetAll(new PairZone(zone));
            Neighbors.Reset(world);
            Neighbors.Separate(world);
            world.TrimExcess();
            Assert.That(world.PairTableCount(), Is.EqualTo(1), $"zone {zone}");
        }

        var got = Pushes(world);
        foreach (var (id, push) in Reference(world)) Assert.That(got[id], Is.EqualTo(push), $"entity {id}");
    }

    /// <summary>Replace <paramref name="churn"/> random rows of <paramref name="live"/> by rows at random places.</summary>
    private static void Churn(World world, List<Entity> live, int churn, float extent, Random random)
    {
        world.Reserve<PairSpot, PairDrift, PairShove>(churn);
        for (int i = 0; i < churn; i++)
        {
            int at = random.Next(live.Count);
            live[at].Destroy();
            live[at] = world.CreateEntity(new PairSpot((float)random.NextDouble() * extent, (float)random.NextDouble() * extent),
                new PairDrift((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f), new PairShove());
        }
    }

    [TestCase(1)]
    [TestCase(4)]
    public void RowsThatComeAndGoKeepEveryPairAndSortTheirTableSooner(int threads)
    {
        // Rows replaced every tick: the new ones wait past the sorted rows, then move into removed ones' places, each
        // widening its cluster's box across the map. The passes pay for them until their table is sorted again: sooner
        // than the cadence (every 10 updates) once they cost what a sort would. Every pass equals every pair.
        using var world = Crowd(1500, 20f, 11, threads: threads);
        var live = Entities<PairSpot>(world);
        var random = new Random(2);
        Neighbors.Separate(world); // the first pass sorts
        int first = world.SortsOf<PairSpot>();
        for (int tick = 0; tick < 40; tick++)
        {
            Churn(world, live, 30, 20f, random);
            world.Update(); // the cadence's sorts, and those the disturbed rows cost more than
            Neighbors.Reset(world);
            if (threads > 1) Neighbors.SeparateParallel(world);
            else Neighbors.Separate(world);
            var got = Pushes(world);
            Neighbors.Reset(world);
            Neighbors.SeparateAll(world);
            Assert.That(got, Is.EqualTo(Pushes(world)), $"tick {tick}");
        }

        Assert.That(world.SortsOf<PairSpot>() - first, Is.GreaterThan(40 / 10 * 2), "a table whose rows come and go is sorted sooner than its cadence");
    }

    [Test]
    public void RowsThatStayAreSortedOnTheCadenceOnly()
    {
        // Rows that move, some far, but neither come nor go: the cluster boxes of the jumps grow, which the next sort
        // mends; no row is out of its place in the order, so no sort comes early.
        using var world = Crowd(3000, 30f, 12);
        var random = new Random(3);
        Neighbors.Separate(world);
        int first = world.SortsOf<PairSpot>();
        for (int tick = 0; tick < 60; tick++)
        {
            foreach (var item in world.Query<PairSpot>())
            {
                ref var p = ref item.Component1;
                p = random.Next(100) == 0 ? new PairSpot((float)random.NextDouble() * 30, (float)random.NextDouble() * 30) : new PairSpot(p.X + 0.01f, p.Y);
            }

            world.Update();
            Neighbors.Reset(world);
            Neighbors.Separate(world);
        }

        Assert.That(world.SortsOf<PairSpot>() - first, Is.EqualTo(60 / 10));
    }

    [Test]
    public void APassOverRowsThatComeAndGoAllocatesNothingOnceWarm()
    {
        using var world = Crowd(5000, 50f, 13);
        var live = Entities<PairSpot>(world);
        var random = new Random(4);
        void Step()
        {
            Churn(world, live, 100, 50f, random);
            world.Update();
            Neighbors.Reset(world);
            Neighbors.Separate(world);
        }

        Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero); // through the sorts the passes ask for
    }

    [Test]
    public void MovingRowsKeepEveryPairWithinTheCutoff()
    {
        using var world = Crowd(1200, 20f, 9);
        var random = new Random(1);
        for (int tick = 0; tick < 40; tick++)
        {
            // Some rows jump far (their clusters' boxes are left), the others drift: every pass equals every pair.
            foreach (var item in world.Query<PairSpot>())
            {
                ref var p = ref item.Component1;
                if (random.Next(50) == 0) p = new PairSpot((float)random.NextDouble() * 20, (float)random.NextDouble() * 20);
                else p = new PairSpot(p.X + 0.05f * ((float)random.NextDouble() - 0.5f), p.Y + 0.05f);
            }
            world.Update(); // the order's cadence sorts every 10 updates
            Neighbors.Reset(world);
            Neighbors.Separate(world);
            var got = Pushes(world);
            Neighbors.Reset(world);
            Neighbors.SeparateAll(world);
            Assert.That(got, Is.EqualTo(Pushes(world)), $"tick {tick}");
        }
    }

    [Test]
    public void CutoffFromASingletonAndTheTestAsTheBodysCondition()
    {
        using var world = Crowd(800, 10f, 11);
        foreach (var e in Entities<PairSpot>(world)) e.Set(new PairCount());
        world.GetOrAddSingleton<PairReach>() = new PairReach(0.75f);
        Neighbors.Count(world);
        var spots = Entities<PairSpot>(world).Select(e => e.Get<PairSpot>()).ToList();
        foreach (var item in world.Query<PairSpot, PairCount>())
        {
            var p = item.Component1;
            int expected = spots.Count(s => (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y) < 0.75f * 0.75f);
            Assert.That(item.Component2.Value, Is.EqualTo(expected));
        }

        // A partial method: the same counts (its pass reads the cutoff from the singleton too).
        var counts = new Dictionary<EntityId, int>();
        foreach (var item in world.Query<PairCount>()) counts[item.Entity.Id] = item.Component1.Value;
        foreach (var e in Entities<PairSpot>(world)) e.Set(new PairCount());
        world.AddSystem<PartialPairCountSystem>();
        world.Update();
        foreach (var item in world.Query<PairCount>()) Assert.That(item.Component1.Value, Is.EqualTo(counts[item.Entity.Id]));
    }

    [Test]
    public void NearestWithinEachRowsSightAcrossTwoKindsOfEntity()
    {
        using var world = new World();
        var random = new Random(4);
        var quarries = new List<Entity>();
        for (int i = 0; i < 600; i++)
            quarries.Add(world.CreateEntity(new PairSpot((float)random.NextDouble() * 30, (float)random.NextDouble() * 30), new PairQuarry()));
        // Two quarries at one point: the lower index wins the tie, whatever the order.
        quarries.Add(world.CreateEntity(quarries[5].Get<PairSpot>(), new PairQuarry()));
        var hunters = new List<Entity>();
        for (int i = 0; i < 300; i++)
            hunters.Add(world.CreateEntity(new PairSpot((float)random.NextDouble() * 30, (float)random.NextDouble() * 30),
                new PairSight(0.5f + (float)random.NextDouble() * (i % 10 == 0 ? 20 : 2)), new PairPrey(), new PairHunter()));
        hunters.Add(world.CreateEntity(quarries[5].Get<PairSpot>(), new PairSight(1), new PairPrey(), new PairHunter()));
        for (int pass = 0; pass < 2; pass++)
        {
            Neighbors.ResetPrey(world);
            Neighbors.Hunt(world);
            foreach (var hunter in hunters)
            {
                var p = hunter.Get<PairSpot>();
                float sight = hunter.Get<PairSight>().Range;
                int best = -1;
                float bestD = float.PositiveInfinity;
                foreach (var quarry in quarries)
                {
                    var q = quarry.Get<PairSpot>();
                    float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
                    if (d2 >= sight * sight || d2 > bestD || d2 == bestD && quarry.Id.Index >= best) continue;
                    (best, bestD) = (quarry.Id.Index, d2);
                }
                Assert.That(hunter.Get<PairPrey>().Index, Is.EqualTo(best));
            }
        }
        Assert.That(hunters[^1].Get<PairPrey>().Index, Is.EqualTo(Math.Min(quarries[5].Id.Index, quarries[^1].Id.Index)));
    }

    /// <summary>
    /// Hunters seeking (a presence bit, few of them: the lists draw only the clusters holding a seeker) find the nearest
    /// quarry as a walk over every quarry does, tick after tick while the seekers change (clusters outside the drawn
    /// ones gaining a seeker), the rows move and jump, hunters come and go (tombstones, a count that changes), and on
    /// ticks where most hunters seek (every cluster drawn); the parallel pass bit for bit with the serial one. A strip
    /// (every row on one line) draws through the sweep, a map through the grid.
    /// </summary>
    [TestCase(1, false)]
    [TestCase(4, false)]
    [TestCase(1, true)]
    [TestCase(4, true)]
    public void AFilterPassingFewRowsMeetsEveryPairAsItsRowsChange(int threads, bool strip)
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
        var random = new Random(21);
        const float extent = 60;
        PairSpot Place() => new((float)random.NextDouble() * extent, strip ? 1 : (float)random.NextDouble() * extent);
        var quarries = new List<Entity>();
        for (int i = 0; i < 2500; i++) quarries.Add(world.CreateEntity(Place(), new PairQuarry()));
        var hunters = new List<Entity>();
        Entity Hunter()
        {
            var e = world.CreateEntity(Place(), new PairSight(0.5f + (float)random.NextDouble() * 4), new PairPrey(), new PairHunter(), new PairSeeking());
            e.Remove<PairSeeking>();
            return e;
        }

        for (int i = 0; i < 4000; i++) hunters.Add(Hunter());
        long full = 0;
        for (int tick = 0; tick < 40; tick++)
        {
            foreach (var item in world.Query<PairSpot>())
            {
                ref var p = ref item.Component1;
                p = random.Next(200) == 0 ? Place() : new PairSpot(p.X + 0.05f * ((float)random.NextDouble() - 0.5f), p.Y);
            }

            if (tick % 13 == 5)
                for (int i = 0; i < 30; i++)
                {
                    int at = random.Next(hunters.Count);
                    hunters[at].Destroy();
                    hunters[at] = random.Next(3) == 0 ? hunters[^1] : Hunter();
                }

            foreach (var hunter in hunters)
                if (hunter.IsAlive && hunter.Has<PairSeeking>()) hunter.Remove<PairSeeking>();
            int seekers = tick % 10 == 9 ? 3000 : 3 + tick % 7 * 5;
            for (int i = 0; i < seekers; i++)
                if (hunters[random.Next(hunters.Count)] is { IsAlive: true } h) h.Set(new PairSeeking());
            world.Update();

            Neighbors.ResetPrey(world);
            Neighbors.Seek(world);
            var serial = new Dictionary<EntityId, PairPrey>();
            foreach (var item in world.Query<PairPrey>()) serial[item.Entity.Id] = item.Component1;
            foreach (var item in world.Query<PairSpot, PairSight, PairPrey, PairSeeking>())
            {
                var p = item.Component1;
                float sight = item.Component2.Range, bestD = float.PositiveInfinity;
                int best = -1;
                foreach (var quarry in quarries)
                {
                    var q = quarry.Get<PairSpot>();
                    float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
                    if (d2 >= sight * sight || d2 > bestD || d2 == bestD && quarry.Id.Index >= best) continue;
                    (best, bestD) = (quarry.Id.Index, d2);
                }

                Assert.That(item.Component3.Index, Is.EqualTo(best), $"tick {tick}, hunter {item.Entity.Id}");
            }

            foreach (var hunter in hunters)
                if (hunter.IsAlive && !hunter.Has<PairSeeking>())
                    Assert.That(serial[hunter.Id].Index, Is.EqualTo(-1), $"tick {tick}: a hunter that does not seek ran");
            Neighbors.ResetPrey(world);
            Neighbors.SeekParallel(world);
            foreach (var item in world.Query<PairPrey>())
                Assert.That(item.Component1, Is.EqualTo(serial[item.Entity.Id]), $"tick {tick}, the parallel pass");
            if (tick % 10 == 9) full = world.PairDraws().All - world.PairDraws().Partial;
        }

        long partial = world.PairDraws().Partial;
        Assert.That(partial, Is.GreaterThan(30), "the few seekers' clusters drawn alone");
        Assert.That(full, Is.GreaterThan(0), "every cluster drawn when most hunters seek");
    }

    /// <summary>
    /// A filter passing few rows over quarries that stay put: the seekers' clusters are drawn alone, and a pass whose
    /// seekers changed adds their clusters to the list (and draws again those whose rows left their boxes or whose sight
    /// grew) instead of drawing it again. The pulls equal a walk over every quarry in row order bit for bit, serial and
    /// parallel, with lists of each row's neighbors on, off and picked, while hunters move, jump, widen their sight and
    /// come and go, and quarries jump now and then (every list drawn again).
    /// </summary>
    [TestCase(0)] // PairState.ListMode: Auto, Off, On
    [TestCase(1)]
    [TestCase(2)]
    public void ClustersGainingSeekersAreAddedToTheListBitForBit(int mode)
    {
        var lists = (PairState.ListMode)mode;
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var random = new Random(5);
        const float extent = 80;
        PairSpot Place() => new((float)random.NextDouble() * extent, (float)random.NextDouble() * extent);
        for (int i = 0; i < 3000; i++) world.CreateEntity(Place(), new PairQuarry());
        var hunters = new List<Entity>();
        Entity Hunter()
        {
            var e = world.CreateEntity(Place(), new PairSight(0.5f + (float)random.NextDouble() * 3), new PairShove(), new PairPrey(),
                new PairHunter(), new PairSeeking());
            e.Remove<PairSeeking>();
            return e;
        }

        for (int i = 0; i < 5000; i++) hunters.Add(Hunter());
        var quarries = new List<(int Index, PairSpot At)>();
        var extended = world.PairDraws().Extended;
        for (int tick = 0; tick < 60; tick++)
        {
            foreach (var item in world.Query<PairSpot, PairHunter>())
            {
                ref var p = ref item.Component1;
                p = random.Next(500) == 0 ? Place() : new PairSpot(p.X + 0.02f * ((float)random.NextDouble() - 0.5f), p.Y);
            }
            if (tick % 7 == 3) // quarries jump now and then: their table's boxes kept again, the lists drawn again
                foreach (var item in world.Query<PairSpot, PairQuarry>())
                    if (random.Next(300) == 0) item.Component1 = Place();

            if (tick % 17 == 8) // a sight grows past the reach its cluster was drawn with
                for (int i = 0; i < 20; i++)
                    if (hunters[random.Next(hunters.Count)] is { IsAlive: true } h) h.Set(new PairSight(h.Get<PairSight>().Range * 2));
            if (tick % 23 == 11) // hunters come and go: the table changes, every box is kept again
                for (int i = 0; i < 10; i++)
                {
                    int at = random.Next(hunters.Count);
                    hunters[at].Destroy();
                    hunters[at] = Hunter();
                }

            foreach (var hunter in hunters)
                if (hunter.IsAlive && hunter.Has<PairSeeking>() && random.Next(3) != 0) hunter.Remove<PairSeeking>();
            for (int i = 0, seekers = 2 + tick % 5 * 4; i < seekers; i++)
                if (hunters[random.Next(hunters.Count)] is { IsAlive: true } h) h.Set(new PairSeeking());
            world.Update();

            var serial = WithLists(lists, () =>
            {
                Neighbors.Reset(world);
                Neighbors.Sense(world);
                Neighbors.ResetPrey(world);
                Neighbors.Seek(world);
                var pulls = new Dictionary<EntityId, (PairShove, PairPrey)>();
                foreach (var item in world.Query<PairShove, PairPrey>()) pulls[item.Entity.Id] = (item.Component1, item.Component2);
                return pulls;
            });
            // The quarries in their table's order, after the pass (its first sorts the table).
            quarries.Clear();
            foreach (var item in world.Query<PairSpot, PairQuarry>()) quarries.Add((item.Entity.Id.Index, item.Component1));
            int seeking = 0;
            foreach (var item in world.Query<PairSpot, PairSight, PairSeeking>())
            {
                var p = item.Component1;
                float r2 = item.Component2.Range * item.Component2.Range, x = 0, y = 0, bestD = float.PositiveInfinity;
                int best = -1;
                foreach (var (index, q) in quarries)
                {
                    float dx = q.X - p.X, dy = q.Y - p.Y, d2 = dx * dx + dy * dy;
                    if (d2 >= r2) continue;
                    float w = r2 - d2;
                    x += w * dx;
                    y += w * dy;
                    float ex = p.X - q.X, ey = p.Y - q.Y, e2 = ex * ex + ey * ey;
                    if (e2 > bestD || e2 == bestD && index >= best) continue;
                    (best, bestD) = (index, e2);
                }

                var (pull, prey) = serial[item.Entity.Id];
                Assert.That(pull, Is.EqualTo(new PairShove(x, y)), $"tick {tick}, hunter {item.Entity.Id}");
                Assert.That(prey.Index, Is.EqualTo(best), $"tick {tick}, hunter {item.Entity.Id}: the nearest");
                seeking++;
            }

            Assert.That(seeking, Is.GreaterThan(0));
            var parallel = WithLists(lists, () =>
            {
                Neighbors.Reset(world);
                Neighbors.SenseParallel(world);
                var pulls = new Dictionary<EntityId, PairShove>();
                foreach (var item in world.Query<PairShove>()) pulls[item.Entity.Id] = item.Component1;
                return pulls;
            });
            foreach (var (id, (pull, _)) in serial) Assert.That(parallel[id], Is.EqualTo(pull), $"tick {tick}, the parallel pass");
        }

        Assert.That(world.PairDraws().Extended - extended, Is.GreaterThan(30), "clusters added to the lists without a draw");
    }

    [Test]
    public void APassOverAFilterPassingFewRowsAllocatesNothingOnceWarm()
    {
        using var world = new World();
        var random = new Random(3);
        world.Reserve<PairSpot, PairQuarry>(2000);
        world.Reserve<PairSpot, PairSight, PairPrey, PairHunter, PairSeeking>(4000);
        for (int i = 0; i < 2000; i++)
            world.CreateEntity(new PairSpot((float)random.NextDouble() * 60, (float)random.NextDouble() * 60), new PairQuarry());
        var hunters = new Entity[4000];
        for (int i = 0; i < hunters.Length; i++)
        {
            hunters[i] = world.CreateEntity(new PairSpot((float)random.NextDouble() * 60, (float)random.NextDouble() * 60),
                new PairSight(0.5f + (float)random.NextDouble() * 4), new PairPrey(), new PairHunter(), new PairSeeking());
            hunters[i].Remove<PairSeeking>();
        }

        int tick = 0;
        void Step()
        {
            // Other hunters seek every tick: clusters outside the drawn ones gain a seeker.
            for (int i = 0; i < 12; i++) hunters[(tick * 12 + i) * 337 % hunters.Length].Remove<PairSeeking>();
            tick++;
            for (int i = 0; i < 12; i++) hunters[(tick * 12 + i) * 337 % hunters.Length].Set(new PairSeeking());
            foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + (tick % 2 == 0 ? 0.05f : -0.05f), item.Component1.Y);
            world.Update();
            Neighbors.ResetPrey(world);
            Neighbors.Seek(world);
        }

        Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero);
    }

    [Test]
    public void TheCurrentTargetIsKeptWhileInSightThroughAHint()
    {
        using var world = new World();
        var random = new Random(9);
        var quarries = new List<Entity>();
        for (int i = 0; i < 400; i++)
            quarries.Add(world.CreateEntity(new PairSpot((float)random.NextDouble() * 20, (float)random.NextDouble() * 20), new PairQuarry()));
        var hunters = new List<Entity>();
        for (int i = 0; i < 200; i++)
            hunters.Add(world.CreateEntity(new PairSpot((float)random.NextDouble() * 20, (float)random.NextDouble() * 20),
                new PairSight(1.5f), new PairTarget(default, float.PositiveInfinity, false), new PairHunter()));
        var held = new Dictionary<EntityId, EntityId>();
        for (int pass = 0; pass < 6; pass++)
        {
            Neighbors.Keep(world);
            Neighbors.Acquire(world);
            foreach (var hunter in hunters)
            {
                var p = hunter.Get<PairSpot>();
                var target = hunter.Get<PairTarget>();
                float r2 = 1.5f * 1.5f;
                // Kept: the target of the last pass when it still lives within sight, whatever is nearer now.
                if (held.TryGetValue(hunter.Id, out var before) && world.IsAlive(before) && Within(world.GetEntity(before)))
                {
                    Assert.That(target.Id, Is.EqualTo(before));
                    continue;
                }

                EntityId best = default;
                float bestD = float.PositiveInfinity;
                bool any = false;
                foreach (var quarry in quarries)
                {
                    if (!quarry.IsAlive) continue;
                    var q = quarry.Get<PairSpot>();
                    float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;
                    if (d2 >= r2 || d2 > bestD || d2 == bestD && quarry.Id.Index >= best.Index) continue;
                    (best, bestD, any) = (quarry.Id, d2, true);
                }
                Assert.That(target.Held, Is.EqualTo(any));
                if (any) Assert.That(target.Id, Is.EqualTo(best));

                bool Within(Entity quarry)
                {
                    var q = quarry.Get<PairSpot>();
                    float dx = p.X - q.X, dy = p.Y - q.Y;
                    return dx * dx + dy * dy < r2;
                }
            }

            held.Clear();
            foreach (var hunter in hunters)
                if (hunter.Get<PairTarget>() is { Held: true } t) held[hunter.Id] = t.Id;
            // The world moves on: quarries step, a few die, so targets leave sight and nearer ones appear.
            foreach (var quarry in quarries)
                if (quarry.IsAlive) quarry.Get<PairSpot>() = new PairSpot(quarry.Get<PairSpot>().X + (float)random.NextDouble() - 0.5f, quarry.Get<PairSpot>().Y + (float)random.NextDouble() - 0.5f);
            for (int i = pass; i < quarries.Count; i += 37)
                if (quarries[i].IsAlive) quarries[i].Destroy();
        }
    }

    /// <summary>
    /// Rows that stand still while one of them jumps across the map each tick (a respawn, a teleport): the box it left
    /// is kept again, the margin stays as it was set (it grew to the reach for every lone jump, VoxelServer's zombie
    /// search a margin of 19-34 blocks where 3.5 was set); rows that all move carry it up still.
    /// </summary>
    [Test]
    public void ALoneJumpDoesNotWidenTheMarginRowsThatMoveDo()
    {
        using var world = Crowd(2000, 40f, 4);
        var all = Entities<PairSpot>(world);
        var random = new Random(2);
        Neighbors.Separate(world);
        float set = world.PairMargin();
        Assert.That(set, Is.EqualTo(0.1f * Neighbors.Range).Within(1e-3f), "a tenth of the cutoff at first");
        for (int tick = 0; tick < 60; tick++)
        {
            all[random.Next(all.Count)].Get<PairSpot>() = new PairSpot((float)random.NextDouble() * 40, (float)random.NextDouble() * 40);
            world.Update();
            Neighbors.Reset(world);
            Neighbors.Separate(world);
        }

        Assert.That(world.PairMargin(), Is.LessThanOrEqualTo(set), "the jumps left the margin where it was");
        var got = Pushes(world);
        foreach (var (id, push) in Reference(world)) Assert.That(got[id], Is.EqualTo(push), $"entity {id}");

        for (int tick = 0; tick < 20; tick++)
        {
            foreach (var item in world.Query<PairSpot>()) item.Component1 = item.Component1 with { X = item.Component1.X + 0.06f };
            world.Update();
            Neighbors.Reset(world);
            Neighbors.Separate(world);
        }

        Assert.That(world.PairMargin(), Is.GreaterThan(set), "a crowd walking out of its boxes in two passes widens it");
    }

    /// <summary>
    /// A crowd on a strip, along either axis: the draw sweeps the boxes along the strip (swept across it, every box
    /// overlapped every other, O(clusters²) per draw), and the pairs are every pair's, bit for bit.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void ACrowdOnAStripMeetsEveryPair(bool alongX)
    {
        using var world = new World();
        var random = new Random(alongX ? 5 : 6);
        for (int i = 0; i < 3000; i++)
        {
            float along = (float)random.NextDouble() * 300, across = (float)random.NextDouble() * 4;
            world.CreateEntity(alongX ? new PairSpot(along, across) : new PairSpot(across, along),
                new PairDrift((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f), new PairShove());
        }

        Neighbors.Separate(world);
        Neighbors.Reset(world);
        Neighbors.Separate(world);
        var got = Pushes(world);
        foreach (var (id, push) in Reference(world)) Assert.That(got[id], Is.EqualTo(push), $"entity {id}");
    }

    [Test]
    public void ThreeAxesThroughDistanceSquared()
    {
        using var world = new World();
        var random = new Random(8);
        for (int i = 0; i < 1000; i++)
            world.CreateEntity(new PairSpot3(new System.Numerics.Vector3((float)random.NextDouble() * 12, (float)random.NextDouble() * 12, (float)random.NextDouble() * 12)), new PairCount());
        Neighbors.Near3(world);
        var all = Entities<PairSpot3>(world).Select(e => e.Get<PairSpot3>().At).ToList();
        foreach (var e in Entities<PairSpot3>(world))
        {
            var at = e.Get<PairSpot3>().At;
            Assert.That(e.Get<PairCount>().Value, Is.EqualTo(all.Count(q => System.Numerics.Vector3.DistanceSquared(at, q) < 4f)));
        }
    }

    [Test]
    public void ThreeAxesMovingAcrossSortsMeetEveryPair([Values] bool both)
    {
        // A crowd of three axes on the Hilbert order, moving, sorted by the cadence: each row's count of neighbors
        // within the cutoff (one direction, or each unordered pair once on both rows) equals every pair's.
        using var world = new World();
        world.AddSingleton<Clock3>() = new Clock3(0.05f);
        var random = new Random(9);
        for (int i = 0; i < 3000; i++)
            world.CreateEntity(new PairSpot3(new System.Numerics.Vector3(random.NextSingle() * 16, random.NextSingle() * 16, random.NextSingle() * 16)),
                new PairDrift(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1), new PairCount());
        for (int tick = 0; tick < 25; tick++)
        {
            Neighbors.Drift3(world);
            world.Update();
            Neighbors.Reset3(world);
            if (both) Neighbors.Near3Both(world);
            else Neighbors.Near3(world);
            if (tick % 8 != 0) continue;
            var all = Entities<PairSpot3>(world).Select(e => e.Get<PairSpot3>().At).ToList();
            foreach (var e in Entities<PairSpot3>(world))
            {
                var at = e.Get<PairSpot3>().At;
                int expected = all.Count(q => System.Numerics.Vector3.DistanceSquared(at, q) < 4f && (!both || q != at));
                Assert.That(e.Get<PairCount>().Value, Is.EqualTo(expected), $"tick {tick}");
            }
        }
    }

    [Test]
    public void NaNPositionsMeetEveryRow()
    {
        using var world = Crowd(300, 5f, 2);
        Entities<PairSpot>(world)[0].Set(new PairSpot(float.NaN, 1));
        Neighbors.Separate(world);
        var got = Pushes(world);
        Neighbors.Reset(world);
        Neighbors.SeparateAll(world);
        Assert.That(got, Is.EqualTo(Pushes(world)));
    }

    [Test]
    public void EmptyWorldsAndWorldsWithoutNeighborsRunNothing()
    {
        using var world = new World();
        Neighbors.Separate(world);
        world.CreateEntity(new PairSpot(1, 1), new PairShove()); // no PairDrift: neither side
        Neighbors.Separate(world);
        Assert.That(Entities<PairShove>(world)[0].Get<PairShove>(), Is.EqualTo(new PairShove()));
    }

    [Test]
    public void APassAllocatesNothingOnceWarm()
    {
        using var world = Crowd(5000, 50f, 6, tables: true);
        void Step()
        {
            Neighbors.Reset(world);
            Neighbors.Separate(world);
            world.Update();
        }

        Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero); // through re-sorts of the order's cadence (10 updates)
    }

    // Equal entry by entry: the first difference named (a large dictionary's mismatch message takes minutes).
    private static void Same(Dictionary<EntityId, PairShove> got, Dictionary<EntityId, PairShove> expected, string what)
    {
        Assert.That(got.Count, Is.EqualTo(expected.Count), what);
        int wrong = 0;
        string first = "";
        foreach (var (id, push) in expected)
            if (!got.TryGetValue(id, out var other) || other != push)
            {
                if (wrong++ == 0) first = $"{id}: {other} instead of {push}";
            }
        Assert.That(wrong, Is.Zero, $"{what}: {wrong} rows differ, first {first}");
    }

    [TestCase(1, 30000, 60f)]
    [TestCase(4, 30000, 60f)]
    [TestCase(4, 20000, 6f)]   // dense: heavy clusters
    [TestCase(4, 900, 10f)]    // one chunk
    public void ParallelPassesEqualTheSerialOnesBitForBit(int threads, int count, float extent)
    {
        using var world = Crowd(count, extent, count, tables: true, threads: threads);
        for (int pass = 0; pass < 3; pass++)
        {
            Neighbors.Reset(world);
            Neighbors.Separate(world);
            var serial = Pushes(world);
            Neighbors.Reset(world);
            Neighbors.SeparateParallel(world);
            Same(Pushes(world), serial, "the vector loop");
            Neighbors.Reset(world);
            Neighbors.SeparateRowsParallel(world);
            Same(Pushes(world), serial, "one pair at a time");
            foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + 0.2f, item.Component1.Y);
            world.Update();
        }
    }

    [Test]
    public void ParallelCutoffsPerRowAndFromASingleton()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var random = new Random(12);
        world.Reserve<PairSpot, PairQuarry>(20000);
        world.Reserve<PairSpot, PairSight, PairPrey, PairHunter, PairCount>(12000);
        for (int i = 0; i < 20000; i++)
            world.CreateEntity(new PairSpot((float)random.NextDouble() * 80, (float)random.NextDouble() * 80), new PairQuarry());
        for (int i = 0; i < 12000; i++)
            world.CreateEntity(new PairSpot((float)random.NextDouble() * 80, (float)random.NextDouble() * 80),
                new PairSight(0.5f + (float)random.NextDouble() * 3), new PairPrey(), new PairHunter(), new PairCount());
        world.GetOrAddSingleton<PairReach>() = new PairReach(0.75f);
        Neighbors.ResetPrey(world);
        Neighbors.Hunt(world);
        Neighbors.Count(world);
        var serial = new Dictionary<EntityId, (PairPrey, PairCount)>();
        foreach (var item in world.Query<PairPrey, PairCount>()) serial[item.Entity.Id] = (item.Component1, item.Component2);
        Neighbors.ResetPrey(world);
        Neighbors.ResetCount(world);
        Neighbors.HuntParallel(world);
        Neighbors.CountParallel(world);
        foreach (var item in world.Query<PairPrey, PairCount>())
            Assert.That((item.Component1, item.Component2), Is.EqualTo(serial[item.Entity.Id]));
    }

    [Test]
    public void AParallelPassStampsEveryRowItRunsFor()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var random = new Random(13);
        world.Reserve<PairSpot, PairHeat>(30000);
        var all = new List<Entity>();
        for (int i = 0; i < 30000; i++)
            all.Add(world.CreateEntity(new PairSpot((float)random.NextDouble() * 60, (float)random.NextDouble() * 60), new PairHeat()));
        Neighbors.Heat(world); // sorts
        for (int i = 0; i < all.Count; i += 5) all[i].Disable<PairHeat>(); // absent rows: not run for, not stamped
        world.Update();
        ulong mark = world.ChangeTick;
        var since = QueryFilter.Create().Changed<PairHeat>(mark);
        Assert.That(world.Count<PairHeat>(since), Is.Zero);
        Neighbors.Heat(world);
        Assert.That(world.Count<PairHeat>(since), Is.EqualTo(world.Count<PairHeat>()));
    }

    [Test]
    public void AParallelPassAllocatesNothingOnceWarm()
    {
        using var world = Crowd(30000, 60f, 6, tables: true, threads: 4);
        void Step()
        {
            Neighbors.Reset(world);
            Neighbors.SeparateParallel(world);
            world.Update();
        }

        Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero); // through re-sorts
    }

    private static World Pickup(int collectors, int loot, float extent, int seed, bool tables)
    {
        var world = new World();
        var random = new Random(seed);
        world.Reserve<PairSpot, PairBag, PairHunter>(collectors);
        world.Reserve<PairSpot, PairLoot>(loot);
        for (int i = 0; i < collectors; i++)
            world.CreateEntity(new PairSpot((float)random.NextDouble() * extent, (float)random.NextDouble() * extent), new PairBag(), new PairHunter());
        for (int i = 0; i < loot; i++)
        {
            var e = world.CreateEntity(new PairSpot((float)random.NextDouble() * extent, (float)random.NextDouble() * extent), new PairLoot());
            if (tables && i % 3 == 0) e.Set(new PairCount(i)); // a second table of loot
        }

        return world;
    }

    private static void ResetPickup(World world)
    {
        Neighbors.ResetLoot(world);
        Neighbors.ResetBag(world);
    }

    [TestCase(1, 1, 1f)]
    [TestCase(300, 900, 20f)]
    [TestCase(500, 500, 4f)]
    public void WritesOfTheNeighborRunInTheOrderOfALoopOverBothTables(int collectors, int loot, float extent)
    {
        using var world = Pickup(collectors, loot, extent, collectors + loot, false);
        Neighbors.Pick(world); // sorts the rows: the reference walks them in that order
        ResetPickup(world);

        var rows = new List<(Entity E, PairSpot P)>();
        foreach (var item in world.Query<PairSpot, PairBag>()) rows.Add((item.Entity, item.Component1));
        var items = new List<(Entity E, PairSpot P)>();
        foreach (var item in world.Read<PairSpot, PairLoot>()) items.Add((item.Entity, item.Component1));
        var expected = new Dictionary<EntityId, PairLoot>();
        foreach (var (e, _) in items) expected[e.Id] = default;
        var bags = new Dictionary<EntityId, PairBag>();
        foreach (var (e, p) in rows)
        {
            var bag = new PairBag();
            foreach (var (o, q) in items)
            {
                var l = expected[o.Id];
                Neighbors.Pick(e, in p, ref bag, in q, ref l);
                expected[o.Id] = l;
            }
            bags[e.Id] = bag;
        }

        world.Update();
        ulong mark = world.ChangeTick;
        var since = QueryFilter.Create().Changed<PairLoot>(mark);
        Assert.That(world.Count<PairLoot>(since), Is.Zero);
        Neighbors.Pick(world);
        foreach (var (e, _) in items) Assert.That(e.Read<PairLoot>(), Is.EqualTo(expected[e.Id]), $"loot {e.Id}");
        foreach (var (e, _) in rows) Assert.That(e.Get<PairBag>(), Is.EqualTo(bags[e.Id]), $"collector {e.Id}");
        // The loot written is stamped: a reader of the changes sees every taken one.
        var changed = new HashSet<EntityId>();
        foreach (var item in world.Read<PairLoot>(since)) changed.Add(item.Entity.Id);
        foreach (var (e, _) in items)
            if (e.Read<PairLoot>().Taken) Assert.That(changed, Does.Contain(e.Id));
    }

    [Test]
    public void WritesOfTheNeighborAcrossTablesTakeEachLootOnce()
    {
        using var world = Pickup(400, 1200, 25f, 3, true);
        for (int pass = 0; pass < 3; pass++)
        {
            ResetPickup(world);
            Neighbors.Pick(world);
            var collectors = new List<(Entity E, PairSpot P)>();
            foreach (var item in world.Query<PairSpot, PairBag>()) collectors.Add((item.Entity, item.Component1));
            int taken = 0;
            var orders = new HashSet<(int, int)>();
            foreach (var item in world.Read<PairSpot, PairLoot>())
            {
                var (q, l) = (item.Component1, item.Component2);
                bool near = collectors.Any(c => (c.P.X - q.X) * (c.P.X - q.X) + (c.P.Y - q.Y) * (c.P.Y - q.Y) < Neighbors.Range * Neighbors.Range);
                Assert.That(l.Taken, Is.EqualTo(near), "loot within a collector's range is taken, other loot is not");
                if (!l.Taken) continue;
                taken++;
                var by = collectors.Single(c => c.E.Id.Index == l.By);
                Assert.That((by.P.X - q.X) * (by.P.X - q.X) + (by.P.Y - q.Y) * (by.P.Y - q.Y), Is.LessThan(Neighbors.Range * Neighbors.Range));
                Assert.That(orders.Add((l.By, l.Order)), Is.True, "each collector numbers its loot once");
            }
            Assert.That(collectors.Sum(c => c.E.Get<PairBag>().Count), Is.EqualTo(taken));
            // The world moves on.
            foreach (var item in world.Query<PairSpot>())
                item.Component1 = new PairSpot(item.Component1.X + 0.3f, item.Component1.Y - 0.2f);
            world.Update();
        }
    }

    // The lists of each row's neighbors (PairState.Lists: On builds them wherever they hold, Off never) visit the same
    // pairs in the same order as the clusters' ranges: every pass equal bit for bit.
    private static T WithLists<T>(PairState.ListMode mode, Func<T> pass)
    {
        var before = PairState.Lists;
        PairState.Lists = mode;
        try
        {
            return pass();
        }
        finally
        {
            PairState.Lists = before;
        }
    }

    private static Dictionary<EntityId, PairShove> Separated(World world, PairState.ListMode mode, bool parallel = false, bool rows = false) =>
        WithLists(mode, () =>
        {
            Neighbors.Reset(world);
            if (parallel && rows) Neighbors.SeparateRowsParallel(world);
            else if (parallel) Neighbors.SeparateParallel(world);
            else if (rows) Neighbors.SeparateRows(world);
            else Neighbors.Separate(world);
            return Pushes(world);
        });

    [TestCase(2000, 40f, false)]
    [TestCase(2000, 40f, true)]
    [TestCase(3000, 8f, false)]  // dense
    [TestCase(5, 4f, false)]     // one cluster
    public void ListsOfNeighborsEqualTheRangesBitForBitAsRowsMove(int count, float extent, bool tables)
    {
        using var world = Crowd(count, extent, count, tables);
        var random = new Random(3);
        for (int tick = 0; tick < 30; tick++)
        {
            // Most rows drift less than the skin (the lists hold), a few jump (they are built again), some ticks none move.
            if (tick % 4 != 3)
                foreach (var item in world.Query<PairSpot>())
                {
                    ref var p = ref item.Component1;
                    if (tick % 7 == 5 && random.Next(200) == 0) p = new PairSpot((float)random.NextDouble() * extent, (float)random.NextDouble() * extent);
                    else p = new PairSpot(p.X + 0.01f * ((float)random.NextDouble() - 0.5f), p.Y + 0.004f);
                }
            if (tick % 3 == 0) world.Update(); // the order's cadence: a sort every 10 updates
            var off = Separated(world, PairState.ListMode.Off);
            Same(Separated(world, PairState.ListMode.On), off, $"tick {tick}: the lists");
            Same(Separated(world, PairState.ListMode.On, rows: true), off, $"tick {tick}: the lists one pair at a time");
            Same(Separated(world, PairState.ListMode.Auto), off, $"tick {tick}: the density's pick");
        }
    }

    [Test]
    public void ListsOfNeighborsFollowChurnNaNAndAbsentRows()
    {
        using var world = Crowd(1500, 20f, 17, tables: true);
        var all = Entities<PairSpot>(world);
        var random = new Random(5);
        for (int pass = 0; pass < 12; pass++)
        {
            switch (pass % 4)
            {
                case 0: // destroyed rows leave tombstones, new rows grow the table
                    for (int i = pass; i < all.Count; i += 13)
                        if (all[i].IsAlive) all[i].Destroy();
                    for (int i = 0; i < 40; i++)
                        all.Add(world.CreateEntity(new PairSpot((float)random.NextDouble() * 20, (float)random.NextDouble() * 20), new PairDrift(), new PairShove()));
                    break;
                case 1: // a NaN point meets every row
                    if (all[pass].IsAlive) all[pass].Get<PairSpot>() = new PairSpot(float.NaN, 3);
                    break;
                case 2: // absent rows fail both filters
                    for (int i = pass; i < all.Count; i += 17)
                        if (all[i].IsAlive && all[i].Has<PairDrift>()) all[i].Disable<PairDrift>();
                    break;
                default:
                    foreach (var item in world.Query<PairSpot>())
                        if (float.IsNaN(item.Component1.X)) item.Component1 = new PairSpot(1, 1);
                    break;
            }

            var off = Separated(world, PairState.ListMode.Off);
            Same(Separated(world, PairState.ListMode.On), off, $"pass {pass}");
            Same(Separated(world, PairState.ListMode.On), off, $"pass {pass}, the list kept");
            world.Update();
        }
    }

    [Test]
    public void ListsOfNeighborsWithACutoffPerRowAndWritesOfTheNeighbor()
    {
        using var hunt = new World();
        var random = new Random(21);
        for (int i = 0; i < 1500; i++)
            hunt.CreateEntity(new PairSpot((float)random.NextDouble() * 40, (float)random.NextDouble() * 40), new PairQuarry());
        for (int i = 0; i < 800; i++)
            hunt.CreateEntity(new PairSpot((float)random.NextDouble() * 40, (float)random.NextDouble() * 40),
                new PairSight(0.5f + (float)random.NextDouble() * (i % 10 == 0 ? 6 : 1.5f)), new PairPrey(), new PairHunter());
        for (int pass = 0; pass < 6; pass++)
        {
            var preys = new Dictionary<PairState.ListMode, Dictionary<EntityId, PairPrey>>();
            foreach (var mode in new[] { PairState.ListMode.Off, PairState.ListMode.On })
                preys[mode] = WithLists(mode, () =>
                {
                    Neighbors.ResetPrey(hunt);
                    Neighbors.Hunt(hunt);
                    var result = new Dictionary<EntityId, PairPrey>();
                    foreach (var item in hunt.Query<PairPrey>()) result[item.Entity.Id] = item.Component1;
                    return result;
                });
            Assert.That(preys[PairState.ListMode.On], Is.EqualTo(preys[PairState.ListMode.Off]), $"pass {pass}");
            foreach (var item in hunt.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + 0.02f, item.Component1.Y);
            hunt.Update();
        }

        using var pickup = Pickup(400, 1200, 25f, 3, true);
        for (int pass = 0; pass < 4; pass++)
        {
            var taken = new Dictionary<PairState.ListMode, List<(PairLoot, PairBag)>>();
            foreach (var mode in new[] { PairState.ListMode.Off, PairState.ListMode.On })
                taken[mode] = WithLists(mode, () =>
                {
                    ResetPickup(pickup);
                    Neighbors.Pick(pickup);
                    var result = new List<(PairLoot, PairBag)>();
                    foreach (var item in pickup.Read<PairLoot>()) result.Add((item.Component1, default));
                    foreach (var item in pickup.Read<PairBag>()) result.Add((default, item.Component1));
                    return result;
                });
            Assert.That(taken[PairState.ListMode.On], Is.EqualTo(taken[PairState.ListMode.Off]), $"pass {pass}");
            pickup.Update();
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ParallelPassesOverListsEqualTheSerialRanges(bool rows)
    {
        using var world = Crowd(30000, 120f, 4, tables: true, threads: 4);
        for (int pass = 0; pass < 4; pass++)
        {
            var off = Separated(world, PairState.ListMode.Off);
            Same(Separated(world, PairState.ListMode.On, parallel: true, rows: rows), off, $"pass {pass}");
            foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + 0.01f, item.Component1.Y);
            world.Update();
        }
    }

    [Test]
    public void APassOverListsAllocatesNothingOnceWarm()
    {
        using var world = Crowd(5000, 100f, 6, tables: true);
        WithLists(PairState.ListMode.On, () =>
        {
            int i = 0;
            void Step()
            {
                Neighbors.Reset(world);
                Neighbors.Separate(world);
                foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + (i % 20 < 10 ? 0.01f : -0.01f), item.Component1.Y);
                world.Update();
                i++;
            }

            // Lists built, kept and built again through re-sorts, the margin settled. After 200 fixed runs and a lambda
            // of its own, the window once held 7 compiles on this thread (the lambda, then the on-stack replacements of
            // the lists' rare paths: Build, Moved, Save, the job's rows), 2 of which allocated 168 B each.
            Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero);
            return 0;
        });
    }

    // Every pair within range of the crowd, keyed as the tally keys them: the reference of the pass's results.
    private static (int Count, long Sum) EveryPair(World world)
    {
        var rows = new List<(EntityId Id, PairSpot P)>();
        foreach (var item in world.Query<PairSpot>()) rows.Add((item.Entity.Id, item.Component1));
        int count = 0;
        long sum = 0;
        foreach (var (a, p) in rows)
            foreach (var (b, q) in rows)
            {
                float dx = p.X - q.X, dy = p.Y - q.Y;
                if (dx * dx + dy * dy >= Neighbors.Range * Neighbors.Range) continue;
                count++;
                sum += (long)a.Index << 32 | (uint)b.Index;
            }

        return (count, sum);
    }

    [TestCase(1, 3000, 30f, false)]
    [TestCase(4, 20000, 60f, true)]
    [TestCase(4, 900, 10f, false)] // one chunk
    public void AResultOfThePassEqualsEveryPairAndTheChunksCombineInOrder(int threads, int count, float extent, bool tables)
    {
        using var world = Crowd(count, extent, count, tables, threads);
        for (int pass = 0; pass < 3; pass++)
        {
            Neighbors.Tally(world);
            var serial = world.GetSingleton<PairTally>();
            var (pairs, sum) = EveryPair(world);
            Assert.That((serial.Count, serial.Sum), Is.EqualTo((pairs, sum)), "the serial pass against every pair");
            world.GetSingleton<PairTally>() = default;
            Neighbors.TallyParallel(world);
            Assert.That(world.GetSingleton<PairTally>(), Is.EqualTo(serial), "the chunks combined in order: the first and the last pair too");
            foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + 0.2f, item.Component1.Y);
            world.Update();
        }
    }

    /// <summary>
    /// A float result of a parallel pair pass is the same bits at 1, 2 and 8 threads, pass after pass as the rows move:
    /// its chunks follow the rows and the neighbors a row meets (World.MergedChunkRows), never the threads. A crowd small
    /// enough for the chunk floor to decide, and one cut by the row count.
    /// </summary>
    [TestCase(3000, 30f)]
    [TestCase(40000, 90f)]
    public void AFloatResultOfAPairPassDoesNotDependOnTheThreads(int count, float extent)
    {
        uint[] expected = null;
        foreach (int threads in new[] { 1, 2, 8 })
        {
            using var world = Crowd(count, extent, count, tables: true, threads: threads);
            var bits = new uint[4];
            for (int pass = 0; pass < bits.Length; pass++)
            {
                Neighbors.Spread(world); // replaces the singleton: no [Accumulate]
                bits[pass] = BitConverter.SingleToUInt32Bits(world.GetSingleton<PairSpread>().Distance);
                foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X + 0.2f, item.Component1.Y);
                world.Update();
            }

            Assert.That(bits[0], Is.Not.Zero, "pairs within range");
            expected ??= bits;
            Assert.That(bits, Is.EqualTo(expected), $"{threads} threads");
        }
    }

    [Test]
    public void ATotalAddsEveryPassesPairs()
    {
        using var world = Crowd(20000, 60f, 9, tables: true, threads: 4);
        long expected = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            expected += EveryPair(world).Count;
            Neighbors.Total(world);
            Assert.That(world.GetSingleton<PairTotal>().Pairs, Is.EqualTo(expected));
            foreach (var item in world.Query<PairSpot>()) item.Component1 = new PairSpot(item.Component1.X - 0.3f, item.Component1.Y);
            world.Update();
        }
    }

    private static List<Entity> WithItems(World world)
    {
        var collectors = Entities<PairBag>(world);
        foreach (var e in collectors) e.GetOrAdd<DynamicBuffer<PairItem>>();
        return collectors;
    }

    [TestCase(300, 900, 20f, false)]
    [TestCase(400, 1200, 25f, true)]
    public void AMutOfTheRowStampsOnlyTheRowsItWrites(int collectors, int loot, float extent, bool tables)
    {
        using var world = Pickup(collectors, loot, extent, collectors + loot, tables);
        var all = WithItems(world);
        Neighbors.Pick(world); // sorts the rows; Pick and PickInto take the loot alike
        ResetPickup(world);
        Neighbors.Pick(world);
        var expected = new Dictionary<EntityId, PairLoot>();
        var loots = new Dictionary<int, Entity>();
        foreach (var item in world.Read<PairLoot>())
        {
            expected[item.Entity.Id] = item.Component1;
            loots[item.Entity.Id.Index] = item.Entity;
        }
        var bags = new Dictionary<EntityId, int>();
        foreach (var item in world.Query<PairBag>()) bags[item.Entity.Id] = item.Component1.Count;

        ResetPickup(world);
        Neighbors.ResetItems(world);
        world.Update();
        ulong mark = world.ChangeTick;
        var since = QueryFilter.Create().Changed<DynamicBuffer<PairItem>>(mark);
        Assert.That(world.Count<DynamicBuffer<PairItem>>(since), Is.Zero);
        Neighbors.PickInto(world);
        foreach (var (_, e) in loots) Assert.That(e.Read<PairLoot>(), Is.EqualTo(expected[e.Id]), $"loot {e.Id}");
        var changed = new HashSet<EntityId>();
        foreach (var item in world.Read<DynamicBuffer<PairItem>>(since)) changed.Add(item.Entity.Id);
        foreach (var e in all)
        {
            var items = e.Read<DynamicBuffer<PairItem>>().AsReadOnlySpan();
            Assert.That(items.Length, Is.EqualTo(bags[e.Id]), $"collector {e.Id}");
            for (int i = 0; i < items.Length; i++)
                Assert.That(expected[loots[items[i].Loot].Id].By, Is.EqualTo(e.Id.Index), "each item is loot the collector took");
            Assert.That(changed.Contains(e.Id), Is.EqualTo(items.Length > 0), "stamped where written, and only there");
        }
    }

    [Test]
    public void AParallelPassWithResultsIsCutByCountWhateverItsRunsCost()
    {
        // A pass that merges per chunk keeps a copy of its job per chunk. Cut by the measured cost, a run slowed down by a
        // loaded machine cut it into more chunks than any before, and the copies grew long after the warm-up (8,216 B in
        // PassesWithResultsAndMutsAllocateNothingOnceWarm), at chunk boundaries no earlier run had.
        using var world = Crowd(30000, 60f, 6, tables: true, threads: 4);
        world.AddSingleton<PairTally>();
        void Step()
        {
            world.GetSingleton<PairTally>() = default;
            Neighbors.TallyParallel(world);
        }

        Allocations.WarmUp(Step, 20);
        var expected = world.GetSingleton<PairTally>();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var works = (World.ParallelWork[])typeof(World).GetField("_parallelWork", Private)!.GetValue(world)!;
        var chunks = System.Array.Find(works, w => w != null && w.GetType().Name.StartsWith("PairChunks"));
        var size = chunks!.GetType().GetField("_clusters", Private)!;
        int cut = (int)size.GetValue(chunks)!;
        foreach (long ticks in new[] { long.MaxValue / 4, 1L }) // runs ever slower, then ever faster (each moves the average by 1/8 at most)
        {
            for (int i = 0; i < 300; i++) chunks.Cost(ticks);
            Assert.That(Allocations.Of(Step), Is.Zero);
            Assert.That(((int)size.GetValue(chunks)!, world.GetSingleton<PairTally>()), Is.EqualTo((cut, expected)), "the same chunks, the same result");
        }
    }

    [Test]
    public void PassesWithResultsAndMutsAllocateNothingOnceWarm()
    {
        using var world = Crowd(30000, 60f, 6, tables: true, threads: 4);
        using var pickup = Pickup(1000, 3000, 40f, 6, true);
        WithItems(pickup);
        // Until the JIT settles, not a fixed count (tests/AGENTS.md); every buffer of both worlds' pair passes reaches its
        // size in their first pass, the same in every run (traced at each growth site), so nothing of theirs grows here.
        void Step() => Passes(world, pickup);
        Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero);
        // Nothing rented from ArrayPool.Shared either (the re-sorts' scratch is the world's): on a loaded machine the pool
        // drops its arrays at every gen2 collection, and a rent then allocates (8216 B in a loaded suite run).
        Assert.That(Allocations.PoolRents(() =>
        {
            for (int i = 0; i < 20; i++) Step();
        }), Is.Zero);

        static void Passes(World world, World pickup)
        {
            Neighbors.Tally(world);
            Neighbors.TallyParallel(world);
            Neighbors.Total(world);
            world.Update();
            ResetPickup(pickup);
            Neighbors.ResetItems(pickup);
            Neighbors.PickInto(pickup);
            pickup.Update();
        }
    }

    [Test]
    public void AWritingPassAllocatesNothingOnceWarm()
    {
        using var world = Pickup(1000, 3000, 40f, 6, true);
        void Step()
        {
            ResetPickup(world);
            Neighbors.Pick(world);
            world.Update();
        }

        Assert.That(Allocations.Steady(Step, 200, 20), Is.Zero); // through re-sorts
    }
}
