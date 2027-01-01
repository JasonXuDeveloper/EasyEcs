using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NUnit.Framework;

#pragma warning disable EECS031 // the tables grow entity by entity on purpose: each step moves the rows

namespace EasyEcs.UnitTest;

public record struct ListedBox(long[] Sums) : ISingletonComponent;
public record struct ListedBoxToo(long[] Sums) : ISingletonComponent;

public partial struct ListedTotal : ISingletonComponent
{
    [Sum] public long Taken;
    [Sum] public int Count;
}

/// <summary>Two systems of one stage, each a pass over the list of a singleton.</summary>
[EcsSystem]
public ref struct PassesOverListed
{
    [ForEach]
    static void Sum(ref ListedSum sum, in ListedTargets targets, ref ListedBox box)
    {
        box.Sums[0] = 0;
        targets.List.ForEach(box.Sums, static (in ListedWound wound, long[] sums) => sums[0] += wound.Taken);
        sum.Value = box.Sums[0];
    }
}

[EcsSystem]
public ref struct PassesOverListedToo
{
    [ForEach]
    static void Sum(ref ListedSecondSum sum, in ListedTargets targets, ref ListedBoxToo box)
    {
        box.Sums[0] = 0;
        targets.List.ForEach(box.Sums, static (in ListedWound wound, long[] sums) => sums[0] += wound.Taken);
        sum.Value = box.Sums[0];
    }
}

/// <summary>
/// <c>list.ForEach(static (ref P p) =&gt; …)</c> runs its lambda as a loop over the handles that skips those without the
/// components would, whatever happened to the world since the list kept its rows, or happens in the body.
/// </summary>
[TestFixture(true, 0), TestFixture(true, 1), TestFixture(false, 0), TestFixture(false, 1)]
public class EntityListPassTests(bool native, long cache)
{
    private bool _was;
    private long _lastLevel, _l2;
    private World _world;

    [SetUp]
    public void SetUp()
    {
        (_was, _lastLevel, _l2) = (NativeBlocks.Enabled, CacheSizes.LastLevel, CacheSizes.L2);
        if (native && !NativeBlocks.Loaded) Assert.Ignore("mimalloc is not loaded here (tools/native/mimalloc.sh)");
        NativeBlocks.Enabled = native;
        CacheSizes.LastLevel = CacheSizes.L2 = cache;
        _world = new World();
    }

    [TearDown]
    public void TearDown()
    {
        _world?.Dispose();
        (NativeBlocks.Enabled, CacheSizes.LastLevel, CacheSizes.L2) = (_was, _lastLevel, _l2);
    }

    private Entity[] Wounded(int count, int seed = 1)
    {
        var entities = new Entity[count];
        for (int i = 0; i < count; i++) entities[i] = _world.CreateEntity(new ListedWound(i));
        new Random(seed).Shuffle(entities);
        return entities;
    }

    private EntityList Listed(params Entity[] entities)
    {
        var list = new EntityList(_world);
        list.Assign(entities);
        return list;
    }

    private static List<int> Taken(EntityList list)
    {
        var seen = new List<int>();
        list.ForEach(seen, static (in ListedWound wound, List<int> seen) => seen.Add(wound.Taken));
        return seen;
    }

    private static IEnumerable<int> Expected(IEnumerable<Entity> entities) =>
        entities.Where(e => e.Has<ListedWound>()).Select(e => e.Read<ListedWound>().Taken);

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(EntityList.Block - 1)]
    [TestCase(EntityList.Block)]
    [TestCase(EntityList.Block + 1)]
    [TestCase(1_000)]
    public void ItRunsOnEveryEntityInTheListsOrder(int count)
    {
        var entities = Wounded(count);
        var list = Listed(entities);
        for (int pass = 0; pass < 3; pass++) Assert.That(Taken(list), Is.EqualTo(Expected(entities)));
        list.ForEach(static (ref ListedWound wound) => wound.Taken += 1_000_000);
        foreach (var entity in entities) Assert.That(entity.Read<ListedWound>().Taken, Is.GreaterThanOrEqualTo(1_000_000));
    }

    [Test]
    public void EntitiesNotAliveOrWithoutAComponentAreSkipped()
    {
        var entities = Wounded(500);
        for (int i = 0; i < entities.Length; i++)
            switch (i % 7)
            {
                case 1: entities[i].Destroy(); break;
                case 2: entities[i].Remove<ListedWound>(); break; // a presence bit
                case 3: entities[i].Disable<ListedWound>(); break;
                case 4: entities[i].Set(new ListedName("n" + i)); break; // another table, a managed column
                case 5: entities[i].Set(new ListedArmor(i)); break;
            }

        var bare = _world.CreateEntity(new ListedArmor(-1)); // a table without the column
        var all = entities.Append(bare).ToArray();
        var list = Listed(all);
        for (int pass = 0; pass < 2; pass++) Assert.That(Taken(list), Is.EqualTo(Expected(all)));

        var names = new List<string>();
        list.ForEach(names, static (in ListedName name, in ListedWound _, List<string> names) => names.Add(name.Value));
        Assert.That(names, Is.EqualTo(all.Where(e => e.Has<ListedName>()).Select(e => e.Read<ListedName>().Value)));
        long armor = 0;
        foreach (var entity in all) if (entity.Has<ListedArmor, ListedWound>()) armor += entity.Read<ListedArmor>().Value;
        var sums = new long[1];
        list.ForEach(sums, static (in ListedWound _, in ListedArmor armor, long[] sums) => sums[0] += armor.Value);
        Assert.That(sums[0], Is.EqualTo(armor));
    }

    /// <summary>Whole blocks of one table with a managed column, a tag and several components: the columns found once.</summary>
    [Test]
    public void AManagedColumnATagAndTheEntityAreTheRowsOwn()
    {
        var entities = new Entity[200];
        for (int i = 0; i < entities.Length; i++) entities[i] = _world.CreateEntity(new ListedName("n" + i), new ListedTag(), new ListedWound(i));
        new Random(3).Shuffle(entities);
        var list = Listed(entities);
        for (int pass = 0; pass < 2; pass++)
        {
            var seen = new List<(Entity, string, int)>();
            list.ForEach(seen, static (Entity e, in ListedName name, in ListedTag _, in ListedWound wound, List<(Entity, string, int)> seen) => seen.Add((e, name.Value, wound.Taken)));
            Assert.That(seen, Is.EqualTo(entities.Select(e => (e, e.Read<ListedName>().Value, e.Read<ListedWound>().Taken))));
        }

        list.ForEach([With<ListedTag>] static (Entity e, in ListedName name) => e.Get<ListedWound>().Taken = name.Value.Length);
        foreach (var entity in entities) Assert.That(entity.Read<ListedWound>().Taken, Is.EqualTo(entity.Read<ListedName>().Value.Length));

        for (int i = 0; i < entities.Length; i += 3) entities[i].Remove<ListedName>(); // in place: the table has the column, the row no value
        var names = new List<string>();
        list.ForEach(names, static (in ListedName name, List<string> names) => names.Add(name.Value));
        Assert.That(names, Is.EqualTo(entities.Where((_, i) => i % 3 != 0).Select(e => e.Read<ListedName>().Value)));
    }

    /// <summary>One after the other: the second sees what the first wrote, also next to each other in one table.</summary>
    [Test]
    public void AnEntityAddedTwiceRunsTwice()
    {
        var entities = Wounded(100);
        var twice = new EntityList(_world);
        foreach (var entity in entities) for (int i = 0; i < 3; i++) twice.Add(entity);
        foreach (var entity in entities) entity.Get<ListedWound>().Taken = 1;
        for (int pass = 0; pass < 2; pass++) twice.ForEach(static (ref ListedWound wound) => wound.Taken *= 2);
        foreach (var entity in entities) Assert.That(entity.Read<ListedWound>().Taken, Is.EqualTo(64));
    }

    /// <summary>What a pass over the world does with changes: <c>ref</c> stamps each row it runs on, <c>in</c> none, a Mut the ones written.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void WritesAreStamped(bool mixed)
    {
        var entities = new Entity[200];
        for (int i = 0; i < entities.Length; i++)
        {
            entities[i] = _world.CreateEntity(new ListedMark(i));
            if (mixed && i % 2 == 0) entities[i].Set(new ListedArmor(i));
        }

        var list = Listed(entities[..150]);
        int Changed(ulong since)
        {
            return _world.Count<ListedMark>(default(QueryFilter).Changed<ListedMark>(since));
        }

        _world.Update();
        ulong tick = _world.ChangeTick;
        list.ForEach(static (in ListedMark mark) => { });
        Assert.That(Changed(tick), Is.Zero);
        list.ForEach(static (Mut<ListedMark> mark) => { if (mark.Value.Value < 40) mark.Write().Value++; });
        Assert.That(Changed(tick), Is.EqualTo(40));
        _world.Update();
        tick = _world.ChangeTick;
        list.ForEach(static (ref ListedMark mark) => mark.Value++);
        Assert.That(Changed(tick), Is.EqualTo(150));
    }

    [Test]
    public void FiltersValuesSingletonsLookupsAndReductions()
    {
        var entities = Wounded(300);
        for (int i = 0; i < 300; i++)
        {
            if (i % 3 == 0) entities[i].Set(new ListedArmor(i));
            if (i % 5 == 0) entities[i].Set(new ListedTag());
            entities[i].Set(new ListedMark(i));
        }

        var list = Listed(entities[..200]);
        var others = Wounded(50); // not in the list: never counted
        _world.ForEach(static (ref ListedWound wound) => wound.Taken = 1);
        list.ForEach([Without<ListedTag>] static (in ListedWound wound, ref Reduce<ListedTotal> total) => { total.Value.Taken += wound.Taken; total.Value.Count++; });
        Assert.That((_world.ListedTotal.Taken, _world.ListedTotal.Count), Is.EqualTo((160L, 160)));
        list.ForEach([WithAny<ListedTag, ListedArmor>] static (in ListedWound wound, ref Reduce<ListedTotal> total) => total.Value.Count++);
        Assert.That(_world.ListedTotal.Count, Is.EqualTo(Enumerable.Range(0, 200).Count(i => i % 3 == 0 || i % 5 == 0)));

        _world.Update();
        ulong since = _world.ChangeTick;
        for (int i = 0; i < 300; i += 10) entities[i].Get<ListedMark>().Value = -1;
        list.ForEach(since, 7, [Changed<ListedMark>] static (ref ListedWound wound, in ListedTotal total, int by) => wound.Taken = by * total.Count);
        int count = _world.ListedTotal.Count;
        for (int i = 0; i < 300; i++) Assert.That(entities[i].Read<ListedWound>().Taken, Is.EqualTo(i < 200 && i % 10 == 0 ? 7 * count : 1), $"{i}");

        var target = entities[1];
        target.Get<ListedWound>().Taken = 500;
        list.ForEach(target.Id, static (ref ListedArmor armor, Lookup<ListedWound> wounds, EntityId of) => armor.Value = wounds.Read(of).Taken);
        for (int i = 0; i < 300; i += 3) Assert.That(entities[i].Read<ListedArmor>().Value, Is.EqualTo(i < 200 ? 500 : i));
        Assert.That(others.All(e => e.Read<ListedWound>().Taken == 1));
    }

    // ---- the body ----

    internal sealed class Walk(Entity[] entities, Action<Entity, int> change)
    {
        public int At = -1;

        /// <summary>The pass is at <paramref name="entity"/>: it is alive and has the component, and those it went past have not.</summary>
        public void Visit(Entity entity, ref ListedWound wound)
        {
            while (entities[++At] != entity)
                if (entities[At].Has<ListedWound>()) Assert.Fail($"{At} was skipped");
            if (!Unsafe.AreSame(ref wound, ref entity.Get<ListedWound>())) Assert.Fail($"{At}: another row");
            change(entity, At);
        }

        public void End()
        {
            while (++At < entities.Length)
                if (entities[At].Has<ListedWound>()) Assert.Fail($"{At} was skipped");
        }
    }

    /// <summary>
    /// Random structural changes between passes and in their bodies, on the current entity, earlier and later ones: each entity
    /// with the component is visited once at its place, and no other one.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void WhateverMovesTheRowsThePassIsTheLoop(int seed)
    {
        var random = new Random(seed);
        var entities = Wounded(700, seed);
        var list = Listed(entities);
        var snapshot = _world.Capture();

        void Change(Entity entity)
        {
            switch (random.Next(11))
            {
                case 0: entity.Destroy(); break;
                case 1 when entity.IsAlive: entity.Set(new ListedArmor(random.Next())); break;
                case 2 when entity.IsAlive: entity.Remove<ListedArmor>(); break;
                case 3 when entity.IsAlive: entity.Remove<ListedWound>(); break;
                case 4 when entity.IsAlive: entity.Set(new ListedWound(random.Next())); break;
                case 5 when entity.IsAlive: entity.Set(new ListedName("n" + random.Next())); break;
                case 6 when entity.IsAlive: entity.Remove<ListedName>(); break;
                case 7 when entity.IsAlive: entity.Disable<ListedWound>(); break;
                case 8 when entity.IsAlive: entity.Enable<ListedWound>(); break;
                case 9: for (int i = 0; i < 40; i++) _world.CreateEntity(new ListedWound(-1)); break;
                case 10 when entity.IsAlive: entity.Set(new ListedKind<long>(1)); break;
            }
        }

        for (int round = 0; round < 60; round++)
        {
            for (int n = random.Next(30); n > 0; n--) Change(entities[random.Next(entities.Length)]);
            if (round % 10 == 5) _world.Restore(snapshot);
            if (round % 10 == 9) _world.Capture(snapshot);
            Assert.That(Taken(list), Is.EqualTo(Expected(entities)));
            int every = random.Next(1, 90);
            var walk = new Walk(entities, (_, at) =>
            {
                if (random.Next(every) != 0) return;
                Change(entities[random.Next(3) switch { 0 => at, 1 => random.Next(at + 1), _ => random.Next(at, entities.Length) }]);
            });
            // It takes the World: it may change the structure.
            list.ForEach(walk, static (Entity e, World _, ref ListedWound wound, Walk walk) => walk.Visit(e, ref wound));
            walk.End();
            Assert.That(Taken(list), Is.EqualTo(Expected(entities)));
        }
    }

    /// <summary>What the body writes after it moved its entity is the entity's, as in a pass over the world.</summary>
    [Test]
    public void AWriteAfterTheBodyMovedItsEntityGoesWithIt()
    {
        var entities = Wounded(200);
        var list = Listed(entities);
        list.ForEach(static (Entity e, ref ListedWound wound) =>
        {
            if (wound.Taken % 2 == 0) e.Set(new ListedArmor(1));
            wound.Taken += 1_000;
        });
        foreach (var entity in entities)
            Assert.That(entity.Has<ListedArmor>(), Is.EqualTo(entity.Read<ListedWound>().Taken % 2 == 0));
        Assert.That(entities.Select(e => e.Read<ListedWound>().Taken).Order(), Is.EqualTo(Enumerable.Range(1_000, 200)));
        list.ForEach(static (Entity e, in ListedWound wound) => { if (wound.Taken < 1_100) e.Destroy(); });
        Assert.That(entities.Count(e => e.IsAlive), Is.EqualTo(100));
        Assert.That(Taken(list), Has.Count.EqualTo(100));
    }

    [Test]
    public void ABodyThatChangesTheListThrows()
    {
        var entities = Wounded(100);
        var list = Listed(entities);
        Assert.Throws<InvalidOperationException>(() => list.ForEach(list, static (Entity e, in ListedWound _, EntityList list) => list.Add(e)));
        Assert.Throws<InvalidOperationException>(() => list.ForEach(list, static (in ListedWound _, EntityList list) => list.RemoveAtSwapBack(0)));
        Assert.Throws<InvalidOperationException>(() => list.ForEach(list, static (in ListedWound _, EntityList list) => list.Clear()));
        Assert.Throws<InvalidOperationException>(() => list.ForEach(list, static (in ListedWound _, EntityList list) => list.Assign([])));
        // A pass inside the pass, or a loop, changes nothing; the outer one still runs after them.
        var other = Listed(entities[..3]);
        Assert.Throws<InvalidOperationException>(() => list.ForEach(list, static (in ListedWound _, EntityList list) =>
        {
            list.ForEach(static (ref ListedWound w) => w.Taken++);
            foreach (var target in list) target.Get<ListedWound>().Taken--;
            list.Clear();
        }));
        Assert.That(Taken(list), Is.EqualTo(Expected(entities)));
        list.ForEach(other, static (Entity e, in ListedWound _, EntityList other) => other.Add(e)); // another list may
        Assert.That(other.Count, Is.EqualTo(103));

        // Over: the list and the world change again, also after the body threw.
        list.RemoveAtSwapBack(0);
        list.Add(entities[0]);
        entities[5].Set(new ListedArmor(1));
        entities[6].Destroy();
        list.Assign(entities);
        Assert.That(Taken(list), Is.EqualTo(Expected(entities)));
    }

    /// <summary>A body that calls no structural member runs with the structure frozen: a change it makes through a helper throws.</summary>
    [Test]
    public void AHiddenStructuralChangeThrowsAndTheWorldIsFreeAgain()
    {
        var entities = Wounded(100);
        var list = Listed(entities);
        Assert.Throws<InvalidOperationException>(() => list.ForEach(entities, static (in ListedWound _, Entity[] entities) => Arm(entities[7])));
        Arm(entities[7]);
        Assert.That(entities[7].Has<ListedArmor>());

        // A pass that may change the structure, inside one of a frozen world: its change throws, and the list is free again after it.
        Assert.Throws<InvalidOperationException>(() => _world.ForEach(list, static (in ListedWound _, EntityList list) => Destroy(list)));
        list.Add(entities[0]);
        Assert.That(list.Count, Is.EqualTo(101));
    }

    internal static void Arm(Entity entity) => entity.Set(new ListedArmor(1));
    internal static void Destroy(EntityList list) => list.ForEach(static (Entity e, in ListedWound _) => e.Destroy());

    // ---- threads and allocations ----

    [Test]
    public void SystemsOfAParallelStageMayPassOverOneList()
    {
        _world.Dispose();
        _world = new World(new WorldOptions { ParallelSystems = true, MaxDegreeOfParallelism = 4 });
        var entities = Wounded(4_000);
        var list = Listed(entities);
        _world.SetListedTargets(list);
        _world.SetListedBox(new long[1]);
        _world.SetListedBoxToo(new long[1]);
        var one = _world.CreateEntity(new ListedSum());
        var two = _world.CreateEntity(new ListedSecondSum());
        _world.AddSystem<PassesOverListed>();
        _world.AddSystem<PassesOverListedToo>();
        Assert.That(_world.DescribeSchedule().Groups[0].Stages, Has.Length.EqualTo(1), "one stage");
        long expected = entities.Sum(e => (long)e.ListedWound.Taken);
        for (int round = 0; round < 300; round++)
        {
            for (int i = round % 50; i < entities.Length; i += round % 4 == 0 ? 50 : 997) // many rows, or few: the check of either kind
            {
                expected += round - entities[i].ListedWound.Taken;
                entities[i].Destroy();
                entities[i] = _world.CreateEntity(new ListedWound(round));
                if (i % 3 == 0) entities[i].Set(new ListedArmor(1));
            }

            if (round % 5 != 0) list.Assign(entities);
            else
            {
                list.Clear();
                foreach (var entity in entities) list.Add(entity);
            }

            _world.Update();
            if (one.ListedSum.Value != expected || two.ListedSecondSum.Value != expected)
                Assert.Fail($"round {round}: {one.ListedSum.Value} and {two.ListedSecondSum.Value}, not {expected}");
            list.Add(entities[0]); // the stage's passes are over
            list.RemoveAtSwapBack(list.Count - 1);
        }
    }

    [Test]
    public void SteadyPassesAllocateNothing()
    {
        var entities = Wounded(1_000);
        var list = Listed(entities);
        int tick = 0;
        void Tick()
        {
            var moved = entities[tick++ % 1_000];
            if (moved.Has<ListedArmor>()) moved.Remove<ListedArmor>();
            else moved.Set(new ListedArmor(1));
            list.ForEach(static (ref ListedWound wound) => wound.Taken++);
            list.ForEach(tick, static (Entity e, in ListedWound wound, int tick) => { if (wound.Taken == tick * 1_000) e.Remove<ListedArmor>(); });
            list.ForEach([Without<ListedArmor>] static (in ListedWound wound, ref Reduce<ListedTotal> total) => total.Value.Count++);
        }

        Assert.That(Allocations.Steady(Tick, 2_500, 10), Is.Zero);
    }
}
