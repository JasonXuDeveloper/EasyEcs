using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct Breath(int Value) : IComponent;
public struct Caste : IComponent;
public partial record struct Bond([LookupKey] EntityId To) : IComponent;
public record struct Oath(EntityId Target) : IRelation;
public record struct Remnant(int Slot) : ICleanupComponent;
public record struct Perished(EntityId Who, int Value);

/// <summary>What <see cref="DyingPasses"/> count: every row seen, the ones that died, their values.</summary>
[Sum]
public partial record struct Toll(int Seen, int Killed, int Lost) : ISingletonComponent;

/// <summary>Totals of every kind a loop folds: a counter of a field wider than its lanes, lanes of integers, a lowest value, and a sum of floats.</summary>
public partial record struct DeathToll : ISingletonComponent
{
    [Sum] public long Killed;
    [Sum] public int Lost;
    [Min] public int Lowest;
    [Sum] public float Weight;
}

/// <summary>The totals of <see cref="DeathToll"/> a loop starts again beside its rare calls: no float.</summary>
public partial record struct DeathCount : ISingletonComponent
{
    [Sum] public long Killed;
    [Sum] public int Lost;
    [Min] public int Lowest;
}

/// <summary>The same as a running total of the world.</summary>
public record struct Graves(int Seen, int Killed) : ISingletonComponent;

/// <summary>A round of deaths as a system: the pass and its schedule line.</summary>
[EcsSystem]
public ref struct DyingRule
{
    [ForEach]
    static void Die(Entity unit, in Breath breath, ref Reduce<Toll> toll)
    {
        if (breath.Value > 0) return;
        toll.Value.Killed++;
        unit.Destroy();
    }
}

/// <summary>Methods that destroy their entity and count or emit, as vector loops; each has a twin row by row (<c>...Rows</c>).</summary>
public static class DyingPasses
{
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Die(Entity unit, in Breath breath, ref Reduce<Toll> toll, Emit<Perished> perished)
    {
        toll.Value.Seen++;
        if (breath.Value > 0) return;
        toll.Value.Killed++;
        unit.Destroy();
        toll.Value.Lost += breath.Value; // after the destroy: the row is still read
        perished.Add(new Perished(unit.Id, breath.Value));
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void DieRows(Entity unit, in Breath breath, ref Reduce<Toll> toll, Emit<Perished> perished)
    {
        toll.Value.Seen++;
        if (breath.Value > 0) return;
        toll.Value.Killed++;
        unit.Destroy();
        toll.Value.Lost += breath.Value;
        perished.Add(new Perished(unit.Id, breath.Value));
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Bury(Entity unit, in Breath breath, ref Graves graves)
    {
        graves.Seen++;
        if (breath.Value > 0) return;
        graves.Killed++;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void BuryRows(Entity unit, in Breath breath, ref Graves graves)
    {
        graves.Seen++;
        if (breath.Value > 0) return;
        graves.Killed++;
        unit.Destroy();
    }

    // A query that names the link component: an entity whose Bond a destroy removes leaves the first and joins the second.
    [ForEach(SimdMode = SimdMode.Require), With<Bond>]
    public static void DieBonded(Entity unit, in Breath breath)
    {
        if (breath.Value <= 0) unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off), With<Bond>]
    public static void DieBondedRows(Entity unit, in Breath breath)
    {
        if (breath.Value <= 0) unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Require), Without<Bond>]
    public static void DieFree(Entity unit, in Breath breath, ref Reduce<Toll> toll)
    {
        toll.Value.Seen++;
        if (breath.Value > 0) return;
        toll.Value.Killed++;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Bond>]
    public static void DieFreeRows(Entity unit, in Breath breath, ref Reduce<Toll> toll)
    {
        toll.Value.Seen++;
        if (breath.Value > 0) return;
        toll.Value.Killed++;
        unit.Destroy();
    }

    // Writes, counts, emits and destroys: the loop's rare calls (the list grows, a row is marked) come after its stores, its
    // totals of integers folded and started again beside them (DeathCount), those with a float kept (DeathToll).
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Tally(Entity unit, ref Breath breath, ref Reduce<DeathCount> deaths, Emit<Perished> perished)
    {
        breath.Value -= 3;
        if (breath.Value > 0) return;
        deaths.Value.Killed++;
        deaths.Value.Lost += breath.Value;
        if (breath.Value < deaths.Value.Lowest) deaths.Value.Lowest = breath.Value;
        perished.Add(new Perished(unit.Id, breath.Value));
        breath.Value = -100;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void TallyRows(Entity unit, ref Breath breath, ref Reduce<DeathCount> deaths, Emit<Perished> perished)
    {
        breath.Value -= 3;
        if (breath.Value > 0) return;
        deaths.Value.Killed++;
        deaths.Value.Lost += breath.Value;
        if (breath.Value < deaths.Value.Lowest) deaths.Value.Lowest = breath.Value;
        perished.Add(new Perished(unit.Id, breath.Value));
        breath.Value = -100;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
    public static void Weigh(Entity unit, ref Breath breath, ref Reduce<DeathToll> deaths, Emit<Perished> perished)
    {
        breath.Value -= 3;
        if (breath.Value > 0) return;
        deaths.Value.Killed++;
        deaths.Value.Lost += breath.Value;
        if (breath.Value < deaths.Value.Lowest) deaths.Value.Lowest = breath.Value;
        deaths.Value.Weight += breath.Value * 0.1f;
        perished.Add(new Perished(unit.Id, breath.Value));
        breath.Value = -100;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void WeighRows(Entity unit, ref Breath breath, ref Reduce<DeathToll> deaths, Emit<Perished> perished)
    {
        breath.Value -= 3;
        if (breath.Value > 0) return;
        deaths.Value.Killed++;
        deaths.Value.Lost += breath.Value;
        if (breath.Value < deaths.Value.Lowest) deaths.Value.Lowest = breath.Value;
        deaths.Value.Weight += breath.Value * 0.1f;
        perished.Add(new Perished(unit.Id, breath.Value));
        breath.Value = -100;
        unit.Destroy();
    }

    // Writes a cleanup component, which a retired row keeps: a row retired by a destroy before its turn is not written.
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Wither(Entity unit, in Breath breath, ref Remnant remnant)
    {
        remnant.Slot += 1000;
        if (breath.Value <= 0) unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void WitherRows(Entity unit, in Breath breath, ref Remnant remnant)
    {
        remnant.Slot += 1000;
        if (breath.Value <= 0) unit.Destroy();
    }
}

/// <summary>
/// A method that destroys its entity and reduces or emits, as a vector loop: the rows it marks go after the pass, which
/// is the method's result while no destroy takes another row of the pass with it. The pass asks the world
/// (<c>World.DestroysAlone</c>) and runs the method itself where one may. Each vector world is compared with one that
/// runs the method row by row.
/// </summary>
public class DestroyLoopTests
{
    private static readonly WorldOptions Logged = new() { DestroyLogCapacity = 1 << 16 };

    /// <summary>How the entities of a world link to each other.</summary>
    public enum Links
    {
        None,           // no rule in the world
        Children,       // ChildOf between the rows of the pass
        Gear,           // ChildOf the rows of the pass, on entities it does not visit
        NoChildren,     // rows with ChildOf once: the rule is there, no link is left
        BondKept,       // Bond between the rows, its policy Keep
        BondRemoved,    // Bond between the rows: removed with its target
        BondDestroyed,  // Bond between the rows: they die with their target
        OathRemoved,    // a relation between the rows: its links dropped
        OathDestroyed,  // a relation between the rows: they die with their target
    }

    private static World Make(Links links, int count, int seed, bool cleanup, List<Entity> units)
    {
        var world = new World(Logged);
        world.AddSingleton<Graves>();
        if (links is Links.BondKept) world.BondIndex.WhenTargetDestroyed(TargetPolicy.Keep);
        if (links is Links.BondRemoved) world.BondIndex.WhenTargetDestroyed(TargetPolicy.Remove);
        if (links is Links.BondDestroyed) world.BondIndex.WhenTargetDestroyed(TargetPolicy.Destroy);
        if (links is Links.OathRemoved) world.Relations<Oath>().WhenTargetDestroyed(TargetPolicy.Remove);
        if (links is Links.OathDestroyed) world.Relations<Oath>().WhenTargetDestroyed(TargetPolicy.Destroy);
        Spawn(world, links, count, new Random(seed), cleanup, units);
        return world;
    }

    /// <summary>
    /// <paramref name="count"/> units in two tables, about one in five to die, half of them linked to another one by a
    /// random rank without cycles: a target sits before or after its source, in its table or the other one.
    /// </summary>
    private static void Spawn(World world, Links links, int count, Random random, bool cleanup, List<Entity> units)
    {
        int first = units.Count;
        var ranks = new int[count];
        for (int i = 0; i < count; i++) ranks[i] = i;
        random.Shuffle(ranks);
        world.Reserve<Breath>(count);
        for (int i = 0; i < count; i++)
        {
            var unit = world.CreateEntity(new Breath(random.Next(-20, 80)));
            if (random.Next(3) == 0) unit.Set(new Caste());
            if (cleanup && random.Next(3) == 0) unit.Set(new Remnant(i));
            units.Add(unit);
        }

        for (int i = 0; i < count; i++)
        {
            int other = random.Next(count);
            var (unit, to) = (units[first + i], units[first + other].Id);
            if (ranks[other] >= ranks[i] || random.Next(2) == 0) continue;
            switch (links)
            {
                case Links.Children: unit.Set(new ChildOf(to)); break;
                case Links.Gear: world.CreateEntity(new Caste(), new ChildOf(to)); break;
                case Links.NoChildren: unit.Set(new ChildOf(to)); break;
                case Links.BondKept or Links.BondRemoved or Links.BondDestroyed: unit.Set(new Bond(to)); break;
                case Links.OathRemoved or Links.OathDestroyed: unit.Link(new Oath(to)); break;
            }
        }

        if (links is Links.NoChildren) world.RemoveAll<ChildOf>();
    }

    private delegate void Pass(World world);

    /// <summary>
    /// <paramref name="vector"/> and <paramref name="rows"/> over two equal worlds, a few rounds with new units: the same
    /// entities alive with the same components, the same totals, records and destroyed ids in the same order.
    /// </summary>
    private static void AssertAlike(Links links, int count, int seed, bool cleanup, Pass vector, Pass rows)
    {
        var (a, b) = (new List<Entity>(), new List<Entity>());
        using var world = Make(links, count, seed, cleanup, a);
        using var twin = Make(links, count, seed, cleanup, b);
        for (int round = 0; round < 4; round++)
        {
            vector(world);
            rows(twin);
            string at = $"{links}, {count} units, round {round}";
            Assert.That(world.GetOrAddSingleton<Toll>(), Is.EqualTo(twin.GetOrAddSingleton<Toll>()), at);
            Assert.That(world.GetOrAddSingleton<DeathCount>(), Is.EqualTo(twin.GetOrAddSingleton<DeathCount>()), at);
            Assert.That(world.GetOrAddSingleton<DeathToll>() with { Weight = 0 }, Is.EqualTo(twin.GetOrAddSingleton<DeathToll>() with { Weight = 0 }), at);
            Assert.That(world.GetSingleton<DeathToll>().Weight, Is.EqualTo(twin.GetSingleton<DeathToll>().Weight).Within(1e-3).Percent, at);
            Assert.That(world.GetSingleton<Graves>(), Is.EqualTo(twin.GetSingleton<Graves>()), at);
            Assert.That(Records(world), Is.EqualTo(Records(twin)), at);
            Assert.That(Destroyed(world), Is.EqualTo(Destroyed(twin)), at);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(a[i].Id, Is.EqualTo(b[i].Id), at);
                Assert.That(a[i].IsAlive, Is.EqualTo(b[i].IsAlive), at);
                if (!a[i].IsAlive) continue;
                Assert.That(a[i].Has<Breath>(), Is.EqualTo(b[i].Has<Breath>()), at);
                Assert.That(a[i].Has<Retired>(), Is.EqualTo(b[i].Has<Retired>()), at);
                Assert.That(a[i].Has<Bond>(), Is.EqualTo(b[i].Has<Bond>()), at);
                Assert.That(a[i].Has<Remnant>() ? a[i].Read<Remnant>().Slot : -1, Is.EqualTo(b[i].Has<Remnant>() ? b[i].Read<Remnant>().Slot : -1), at);
            }

            // New units take the freed ids, in the order they were freed, and join tables whose rows moved.
            Spawn(world, links, count / 2, new Random(seed + round), cleanup, a);
            Spawn(twin, links, count / 2, new Random(seed + round), cleanup, b);
        }
    }

    [Test]
    public void DeathsAreCountedAsTheMethodCountsThem([Values] Links links, [Values(1, 7, 64, 1000 + 13)] int count, [Values] bool cleanup) =>
        AssertAlike(links, count, 5 + count, cleanup, static w => DyingPasses.Die(w), static w => DyingPasses.DieRows(w));

    [Test]
    public void TotalsFoldedBesideARareCallAreTheMethods([Values(Links.None, Links.Gear)] Links links, [Values(1, 7, 64, 1000 + 13)] int count)
    {
        AssertAlike(links, count, 29 + count, false, static w => DyingPasses.Tally(w), static w => DyingPasses.TallyRows(w));
        AssertAlike(links, count, 31 + count, false, static w => DyingPasses.Weigh(w), static w => DyingPasses.WeighRows(w));
    }

    [Test]
    public void ARunningTotalIsTheMethods([Values] Links links, [Values(7, 1000 + 13)] int count) =>
        AssertAlike(links, count, 11 + count, false, static w => DyingPasses.Bury(w), static w => DyingPasses.BuryRows(w));

    [Test]
    public void AQueryNamingTheLinkSeesItGo([Values] Links links, [Values(7, 1000 + 13)] int count, [Values] bool cleanup)
    {
        AssertAlike(links, count, 17 + count, cleanup, static w => DyingPasses.DieBonded(w), static w => DyingPasses.DieBondedRows(w));
        AssertAlike(links, count, 19 + count, cleanup, static w => DyingPasses.DieFree(w), static w => DyingPasses.DieFreeRows(w));
    }

    [Test]
    public void ARetiredRowKeepsWhatTheMethodWrote([Values] Links links, [Values(7, 1000 + 13)] int count) =>
        AssertAlike(links, count, 23 + count, true, static w => DyingPasses.Wither(w), static w => DyingPasses.WitherRows(w));

    /// <summary>A child is destroyed with its parent: before its turn it is not counted, after it it is, in one table or two.</summary>
    [TestCase(false, false, 1)]
    [TestCase(false, true, 1)]
    [TestCase(true, false, 2)]
    [TestCase(true, true, 2)]
    public void AChildIsCountedOnlyWhenThePassReachesItFirst(bool childFirst, bool otherTable, int killed)
    {
        using var world = new World();
        var units = new Entity[40];
        for (int i = 0; i < units.Length; i++) units[i] = world.CreateEntity(new Breath(5));
        // Every unit below holds ChildOf or none does in its table: the pass visits the tables in the order they were made.
        var (parent, child) = childFirst ? (units[30], units[3]) : (units[3], units[30]);
        if (otherTable)
        {
            child = world.CreateEntity(new Breath(0));
            parent = world.CreateEntity(new Breath(0));
            if (childFirst)
            {
                child.Set(new ChildOf(EntityId.Null)); // its table is made first
                parent.Set(new Caste());
            }
            else
            {
                parent.Set(new Caste());
                child.Set(new ChildOf(EntityId.Null));
            }
        }
        else foreach (var unit in units) unit.Set(new ChildOf(EntityId.Null));
        parent.Set(new Breath(0));
        child.Set(new Breath(0));
        child.Set(new ChildOf(parent));

        DyingPasses.Die(world);
        Assert.That(world.Toll.Killed, Is.EqualTo(killed));
        Assert.That(world.GetSingleton<Emitted<Perished>>().Items.Count, Is.EqualTo(killed));
        Assert.That(parent.IsAlive || child.IsAlive, Is.False);
    }

    /// <summary>What the pass asks before it: only a rule that can take one of its rows away sends it row by row.</summary>
    [TestCase(Links.None, true)]
    [TestCase(Links.Children, false)]
    [TestCase(Links.Gear, true)]
    [TestCase(Links.NoChildren, true)]
    [TestCase(Links.BondKept, true)]
    [TestCase(Links.BondRemoved, true)] // the rows stay in the pass without their Bond
    [TestCase(Links.BondDestroyed, false)]
    [TestCase(Links.OathRemoved, true)]
    [TestCase(Links.OathDestroyed, false)]
    public void OnlyARuleThatReachesThePassStopsTheLoop(Links links, bool alone)
    {
        using var world = Make(links, 100, 3, false, []);
        world.CreateEntity().Destroy(); // the first destroy settles the rules
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.EqualTo(alone));
        Assert.That(world.DestroysAlone<Breath, AnyPass>(false), Is.True, "a pass that counts nothing does not tell");
        Assert.That(world.DestroysAlone<Breath, AnyPass>(false, QueryFilter.Create().With<Bond>()), Is.EqualTo(links != Links.BondRemoved), "it names the link");
        Assert.That(world.DestroysAlone<Breath, AnyPass>(false, QueryFilter.Create().Without<Bond>()), Is.EqualTo(links != Links.BondRemoved), "it names the link");
    }

    /// <summary>A job of any query (no <c>OneQuery</c>), to ask for a pass over it.</summary>
    private struct AnyPass : IForEachBatch<Breath>
    {
        public readonly void Execute(EntitySpan entities, Span<Breath> breath) { }
    }

    /// <summary>What reaches a pass is kept with its query: a policy set later, or a new table, is seen by the next pass.</summary>
    [Test]
    public void APolicyOrATableOfLaterIsSeen()
    {
        using var world = Make(Links.BondDestroyed, 100, 3, false, []);
        var bonded = QueryFilter.Create().With<Bond>();
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.False);
        world.BondIndex.WhenTargetDestroyed(TargetPolicy.Remove);
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.True);
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true, bonded), Is.False);
        world.BondIndex.WhenTargetDestroyed(TargetPolicy.Keep);
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true, bonded), Is.True);

        var parent = world.CreateEntity(new Breath(1));
        var child = world.CreateEntity(new Breath(1), new ChildOf(parent)); // the first table with ChildOf
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.False);
        world.ChildOfIndex.WhenTargetDestroyed(TargetPolicy.Remove);
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.True);
        child.Set(new Remnant(1)); // a retired child ends when its last component goes
        Assert.That(world.DestroysAlone<Breath, AnyPass>(false), Is.False);
    }

    /// <summary>
    /// A generated pass keeps what it found (<c>World.DestroysAlone&lt;TJob&gt;</c>): gear links to its units, which it does
    /// not visit; then a policy set by hand, then units that are children, each seen by its next pass.
    /// </summary>
    [Test]
    public void APassSeesALinkOfLaterAmongItsRows([Values(false, true)] bool bonds)
    {
        using var world = Make(Links.Gear, 200, 3, false, []);
        using var twin = Make(Links.Gear, 200, 3, false, []);
        for (int pass = 0; pass < 2; pass++) // the second one reads what the first one kept
        {
            DyingPasses.Die(world);
            DyingPasses.DieRows(twin);
        }

        foreach (var w in new[] { world, twin })
        {
            var parent = w.CreateEntity(new Breath(0));
            if (bonds)
            {
                w.CreateEntity(new Breath(0), new Bond(parent.Id));
                DyingPasses.DieRows(w); // both worlds alike: the table with Bond is there, without a rule
                parent = w.CreateEntity(new Breath(0));
                w.BondIndex.WhenTargetDestroyed(TargetPolicy.Destroy);
                w.CreateEntity(new Breath(0), new Bond(parent.Id));
            }
            else w.CreateEntity(new Breath(0), new ChildOf(parent));
        }

        DyingPasses.Die(world);
        DyingPasses.DieRows(twin);
        Assert.That(twin.Toll.Killed, Is.EqualTo(1), "the linked unit goes with its target, uncounted");
        Assert.That(world.Toll, Is.EqualTo(twin.Toll));
        Assert.That(Records(world), Is.EqualTo(Records(twin)));
        Assert.That(Destroyed(world), Is.EqualTo(Destroyed(twin)));
    }

    [Test]
    public void ARuleNoDestroyAppliedYetCountsWhereThePassHoldsItsComponent()
    {
        using var world = Make(Links.Gear, 100, 3, false, []);
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.True);
        var child = world.CreateEntity(new Breath(1), new ChildOf(EntityId.Null));
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.False, "whether it links is not known: its index is not built");
        world.CreateEntity().Destroy();
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.False, "gear links to units, and a unit may be a child");
        child.Destroy();
        Assert.That(world.DestroysAlone<Breath, AnyPass>(true), Is.True, "its table is empty");
    }

    [Test]
    public void TheScheduleSaysWhenItRunsRowByRow()
    {
        using var world = new World();
        world.AddSystem<DyingRule>();
        string loop = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops[0];
        Assert.That(loop, Does.Contain("Destroy after the pass, on the rows it marks (row by row where a destroy may take another row of the pass with it)"));
    }

    [Test]
    public void PassesAllocateNothing([Values(Links.None, Links.Gear, Links.Children, Links.OathRemoved)] Links links)
    {
        const int count = 2048 + 5;
        var units = new List<Entity>();
        using var world = Make(links, count, 7, false, units);
        var spawned = new Entity[count];
        void Round()
        {
            for (int i = 0; i < count; i++)
            {
                spawned[i] = world.CreateEntity(new Breath(i % 5));
                if (links == Links.Gear && i % 16 == 0) world.CreateEntity(new Caste(), new ChildOf(spawned[i]));
                if (links == Links.Children && i % 16 == 1) spawned[i].Set(new ChildOf(spawned[i - 1]));
            }
            DyingPasses.Die(world);
            world.GetSingleton<Emitted<Perished>>().Items.Clear();
            world.DestroyAll<Breath>();
        }
        Assert.That(Allocations.Steady(Round, 40, 8), Is.Zero);
    }

    private static List<Perished> Records(World world)
    {
        var records = new List<Perished>();
        if (!world.HasSingleton<Emitted<Perished>>()) return records;
        ref var items = ref world.GetSingleton<Emitted<Perished>>().Items;
        foreach (ref readonly var record in items.AsReadOnlySpan()) records.Add(record);
        items.Clear();
        return records;
    }

    private static EntityId[] Destroyed(World world)
    {
        var ids = new EntityId[1 << 16];
        world.DestroyedSince(0, ids, out int count);
        return ids.AsSpan(0, count).ToArray();
    }
}
