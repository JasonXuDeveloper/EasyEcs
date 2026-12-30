using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;

#pragma warning disable EECS031 // the tables grow entity by entity on purpose: each step moves the rows

namespace EasyEcs.UnitTest;

public record struct ListedWound(int Taken) : IComponent;
public record struct ListedArmor(long Value) : IComponent;
public record struct ListedName(string Value) : IComponent;
public record struct ListedMark(int Value) : IComponent, ITracked;
public record struct ListedKind<T>(int Value) : IComponent;
public record struct ListedTag : IComponent;
public record struct ListedItem(int Value);
public record struct ListedTargets(EntityList List) : ISingletonComponent;
public record struct ListedSum(long Value) : IComponent;
public record struct ListedSumAhead(long Value) : IComponent;
public partial record struct ListedRank([OrderBy(Interval = 1)] int Value) : IComponent;

[EcsSystem]
public ref struct SumsListed
{
    [ForEach]
    static void Sum(ref ListedSum sum, in ListedTargets targets)
    {
        sum.Value = 0;
        foreach (var target in targets.List) sum.Value += target.ListedWound.Taken;
    }
}

[EcsSystem]
public ref struct SumsListedAhead
{
    [ForEach]
    static void Sum(ref ListedSumAhead sum, in ListedTargets targets)
    {
        sum.Value = 0;
        foreach (var target in targets.List.Prefetch<ListedWound>()) sum.Value += target.ListedWound.Taken;
    }
}

/// <summary>
/// An <see cref="EntityList"/> gives what the entity's own access gives, whatever happened to the world since the list
/// kept its rows, or happens in the loop's body. With the unmanaged columns on mimalloc's blocks and on the pinned heap,
/// each without and with the prefetches.
/// </summary>
[TestFixture(true, 0), TestFixture(true, 1), TestFixture(false, 0), TestFixture(false, 1)]
public class EntityListTests(bool native, long cache)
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
        CacheSizes.LastLevel = CacheSizes.L2 = cache; // 0: unknown, no prefetch; 1: every world is past it
        _world = new World();
    }

    [TearDown]
    public void TearDown()
    {
        _world?.Dispose();
        (NativeBlocks.Enabled, CacheSizes.LastLevel, CacheSizes.L2) = (_was, _lastLevel, _l2);
    }

    /// <summary><paramref name="count"/> entities with a wound of their number, in random order.</summary>
    private Entity[] Wounded(int count, int seed = 1)
    {
        var entities = new Entity[count];
        for (int i = 0; i < count; i++) entities[i] = _world.CreateEntity(new ListedWound(i));
        new Random(seed).Shuffle(entities);
        return entities;
    }

    private EntityList Listed(ReadOnlySpan<Entity> entities)
    {
        var list = new EntityList(_world);
        foreach (var entity in entities) list.Add(entity);
        return list;
    }

    /// <summary>The element's component is the very ref the entity's own access gives, or both throw.</summary>
    private static void AssertSame<T>(ListedEntity at, Entity entity) where T : struct, IComponent
    {
        ref T own = ref entity.TryGetRef<T>(out bool has);
        ref T listed = ref at.TryGetRef<T>(out bool found);
        if (found != has || !System.Runtime.CompilerServices.Unsafe.AreSame(ref own, ref listed))
            Assert.Fail($"{entity}: found {found}, has {has}, {typeof(T).Name}");
        if (at.Has<T>() != has || at.TryGet(out T copy) != has || has && !EqualityComparer<T>.Default.Equals(copy, own))
            Assert.Fail($"{entity}: Has or TryGet, has {has}, {typeof(T).Name}");
        if (has)
        {
            if (!System.Runtime.CompilerServices.Unsafe.AreSame(ref own, ref at.Get<T>())) Assert.Fail($"{entity}: Get");
            if (!System.Runtime.CompilerServices.Unsafe.AreSame(ref own, in at.Read<T>())) Assert.Fail($"{entity}: Read");
            return;
        }

        bool get = false, read = false;
        try { at.Get<T>(); } catch (InvalidOperationException) { get = true; }
        try { at.Read<T>(); } catch (InvalidOperationException) { read = true; }
        if (!get || !read) Assert.Fail($"{entity}: read without {typeof(T).Name}");
    }

    private static void AssertSame(ListedEntity at, Entity entity)
    {
        if (at.Entity != entity) Assert.Fail($"{at.Entity} is not {entity}");
        if (at.IsAlive != entity.IsAlive) Assert.Fail($"{entity}: IsAlive {at.IsAlive}");
        AssertSame<ListedWound>(at, entity);
        AssertSame<ListedArmor>(at, entity);
        AssertSame<ListedName>(at, entity);
        AssertSame<ListedMark>(at, entity);
    }

    /// <summary>Two walks (the second takes the rows the first kept), and the prefetching ones.</summary>
    private static void AssertWalks(EntityList list, IReadOnlyList<Entity> expected)
    {
        for (int walk = 0; walk < 2; walk++)
        {
            int i = 0;
            foreach (var at in list) AssertSame(at, expected[i++]);
            Assert.That(i, Is.EqualTo(expected.Count));
        }

        var passed = new List<Entity>();
        list.ForEach(passed, static (Entity e, in ListedWound _, List<Entity> passed) => passed.Add(e));
        Assert.That(passed, Is.EqualTo(expected.Where(e => e.Has<ListedWound>())));

        int one = 0, three = 0;
        foreach (var at in list.Prefetch<ListedWound>()) AssertSame(at, expected[one++]);
        foreach (var at in list.Prefetch<ListedWound, ListedName, ListedArmor>()) AssertSame(at, expected[three++]);
        Assert.That((one, three), Is.EqualTo((expected.Count, expected.Count)));
    }

    /// <summary>
    /// Walks after which each block knows its table: the first places the entities, and the next one after a row of another
    /// table lost its entity finds every place right.
    /// </summary>
    private void AssertSettled(EntityList list, IReadOnlyList<Entity> expected)
    {
        AssertWalks(list, expected);
        var gone = _world.CreateEntity(new ListedTag());
        _world.CreateEntity(new ListedTag()); // the table stays
        gone.Destroy();
        AssertWalks(list, expected);
    }

    // ---- the list ----

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(EntityList.Block - 1)]
    [TestCase(EntityList.Block)]
    [TestCase(EntityList.Block + 1)]
    [TestCase(1_000)]
    public void AWalkIsTheLoopOverTheHandles(int count)
    {
        var entities = Wounded(count);
        var list = Listed(entities);
        Assert.That(list.Count, Is.EqualTo(count));
        AssertWalks(list, entities);
        foreach (var target in list) target.Get<ListedWound>().Taken += 1_000_000;
        foreach (var entity in entities) Assert.That(entity.Get<ListedWound>().Taken, Is.GreaterThanOrEqualTo(1_000_000));
    }

    [Test]
    public void AddRemoveClearAndAssignKeepTheRightRows()
    {
        var entities = Wounded(600);
        var random = new Random(5);
        var list = new EntityList(_world, 10);
        var model = new List<Entity>();
        for (int round = 0; round < 300; round++)
        {
            for (int n = random.Next(20); n > 0; n--)
            {
                model.Add(entities[random.Next(entities.Length)]);
                list.Add(model[^1]);
            }

            for (int n = random.Next(20); n > 0 && model.Count > 0; n--)
            {
                int at = random.Next(model.Count);
                model[at] = model[^1];
                model.RemoveAt(model.Count - 1);
                list.RemoveAtSwapBack(at);
            }

            if (round % 40 == 39)
            {
                model.Clear();
                list.Clear();
            }

            if (round % 7 == 6)
            {
                for (int i = 0; i < model.Count; i += 9) model[i] = entities[random.Next(entities.Length)];
                list.Assign(model.ToArray());
            }

            if (round % 3 == 0) entities[random.Next(entities.Length)].Set(new ListedArmor(round)); // moves a row between two walks
            AssertWalks(list, model);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => list.RemoveAtSwapBack(list.Count));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.RemoveAtSwapBack(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = list[list.Count]);
    }

    [Test]
    public void AHandleOfAnotherWorldOrADefaultOneIsRefused()
    {
        using var other = new World();
        var theirs = other.CreateEntity(new ListedWound(1));
        var entities = Wounded(3);
        var list = Listed(entities);
        Assert.Throws<ArgumentException>(() => list.Add(theirs));
        Assert.Throws<ArgumentException>(() => list.Add(default));
        AssertWalks(list, entities);
        Assert.Throws<ArgumentException>(() => list.Assign([entities[0], theirs]));
        Assert.That(list.Count, Is.Zero);
        AssertWalks(list, []);
    }

    /// <summary>Every way to change the list ends the walk at its next step; the element in hand still reads its own entity or throws.</summary>
    [Test]
    public void AListChangedInItsOwnWalkEndsIt()
    {
        var entities = Wounded(200);
        Action<EntityList>[] changes =
        [
            list => list.Add(entities[0]), list => { for (int i = 0; i < 500; i++) list.Add(entities[1]); },
            list => list.RemoveAtSwapBack(0), list => list.Clear(), list => list.Assign(entities.AsSpan(0, 10)),
        ];
        foreach (int when in new[] { 0, 5, 63, 64, 199 })
        foreach (var change in changes)
        {
            var list = Listed(entities);
            int i = 0;
            Assert.Throws<InvalidOperationException>(() =>
            {
                foreach (var at in list)
                {
                    if (i++ != when) continue;
                    int taken = at.Read<ListedWound>().Taken;
                    change(list);
                    // Its row was checked and nothing moved: still the entity's.
                    if (at.Read<ListedWound>().Taken != taken) Assert.Fail("another entity's row");
                    bool threw = false;
                    try { _ = at.Entity; } catch (InvalidOperationException) { threw = true; }
                    Assert.That(threw, "the list no longer says which entity this was");
                    _world.CreateEntity(new ListedArmor(1)).Destroy(); // a row went: the element's must be looked up, by an id the list lost
                    threw = false;
                    try { at.Get<ListedWound>(); } catch (InvalidOperationException) { threw = true; }
                    Assert.That(threw);
                }
            }, $"at {when}");
            Assert.That(i, Is.EqualTo(when + 1));
        }
    }

    /// <summary>The change alone ends the walk, with no structural change that would stop it anyway: no step runs on a list that is no longer the one it began.</summary>
    [Test]
    public void AChangedListEndsTheWalkAtTheNextStep()
    {
        var entities = Wounded(200);
        foreach (int when in new[] { 0, 5, 62, 63, 199 })
            for (int kind = 0; kind < 4; kind++)
            {
                var list = Listed(entities);
                int steps = 0;
                Assert.Throws<InvalidOperationException>(() =>
                {
                    foreach (var _ in list)
                    {
                        if (steps++ != when) continue;
                        if (kind == 0) list.Add(entities[0]);
                        else if (kind == 1) list.RemoveAtSwapBack(0);
                        else if (kind == 2) list.Clear();
                        else list.Assign(entities);
                    }
                });
                Assert.That(steps, Is.EqualTo(when + 1), $"kind {kind}");
            }
    }

    /// <summary>
    /// The last entity's row is stale (its block not walked since the row moved) and goes into a block that was checked:
    /// that block is checked again. The same for a list filled again after a clear.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void AStaleRowMovedIntoACheckedBlockIsChecked(bool filledAgain)
    {
        var entities = Wounded(200);
        var list = Listed(entities);
        AssertWalks(list, entities);
        var last = entities[199];
        last.Destroy();
        _world.CreateEntity(new ListedWound(-7)); // may take the row
        foreach (var target in list) // the first block only
            if (target.Entity == entities[63]) break;
        if (filledAgain)
        {
            list.Clear();
            foreach (var entity in entities) list.Add(entity);
            AssertWalks(list, entities);
            return;
        }

        list.RemoveAtSwapBack(0);
        entities[0] = last;
        AssertWalks(list, entities[..199]);
    }

    /// <summary>
    /// A list assigned longer again, or its last entity added again: the entity past its end was left out of the block's last
    /// check, so its row may be stale although the block is marked and every entity is the one it had there.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void AListThatGrowsAgainChecksTheBlock(bool added)
    {
        var entities = Wounded(40);
        var list = Listed(entities);
        AssertWalks(list, entities);
        list.RemoveAtSwapBack(39);
        entities[39].Destroy();
        for (int i = 0; i < 3; i++) _world.CreateEntity(new ListedWound(-7)); // may take the row
        AssertWalks(list, entities[..39]);
        if (added) list.Add(entities[39]);
        else list.Assign(entities);
        AssertWalks(list, entities);
        list.Assign(entities); // nothing changed
        AssertWalks(list, entities);
    }

    // ---- the world between two walks and inside one ----

    /// <summary>
    /// Random structural changes between walks and in their bodies, on the current entity, earlier and later ones: each
    /// element equals the entity's own access, before and after the change.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void WhateverMovesTheRowsAnElementIsItsEntity(int seed)
    {
        var random = new Random(seed);
        var entities = Wounded(700, seed);
        var list = Listed(entities);
        var saved = new ArrayBufferWriter<byte>();
        _world.Save(saved);
        var snapshot = _world.Capture();

        void Change(Entity entity)
        {
            switch (random.Next(13))
            {
                case 0: entity.Destroy(); break;
                case 1 when entity.IsAlive: entity.Set(new ListedArmor(random.Next())); break;
                case 2 when entity.IsAlive: entity.Remove<ListedArmor>(); break;
                case 3 when entity.IsAlive: entity.Remove<ListedWound>(); break; // a presence bit
                case 4 when entity.IsAlive: entity.Set(new ListedWound(random.Next())); break;
                case 5 when entity.IsAlive: entity.Set(new ListedName("n" + random.Next())); break;
                case 6 when entity.IsAlive: entity.Remove<ListedName>(); break;
                case 7 when entity.IsAlive: entity.Set(new ListedMark(random.Next())); break;
                case 8 when entity.IsAlive: entity.Disable<ListedWound>(); break;
                case 9 when entity.IsAlive: entity.Enable<ListedWound>(); break;
                case 10: for (int i = 0; i < 40; i++) _world.CreateEntity(new ListedWound(-1)); break; // takes freed ids and rows
                case 11 when entity.IsAlive: entity.Set(new ListedKind<long>(1)); break;
            }
        }

        for (int round = 0; round < 60; round++)
        {
            for (int n = random.Next(30); n > 0; n--) Change(entities[random.Next(entities.Length)]);
            switch (round % 10)
            {
                case 3: _world.TrimExcess(); break;
                case 5: _world.Restore(snapshot); break;
                case 7: _world.Load(saved.WrittenSpan); break;
                case 9: _world.Capture(snapshot); break;
            }

            AssertWalks(list, entities);
            int at = 0, every = random.Next(1, 90);
            foreach (var target in list)
            {
                if (random.Next(every) == 0)
                {
                    int other = random.Next(3) switch { 0 => at, 1 => random.Next(at + 1), _ => random.Next(at, entities.Length) };
                    Change(entities[other]);
                }

                AssertSame(target, entities[at++]);
            }

            Assert.That(at, Is.EqualTo(entities.Length));
        }
    }

    /// <summary>
    /// A long list walked each round, one walked now and then and many short ones, while few or many rows lose their entities
    /// (more than the world's log holds, too): each finds every entity, dead ones included, from the set of those that moved or on its own.
    /// </summary>
    [TestCase(1)]
    [TestCase(60)]
    [TestCase(900)]
    [TestCase(3_000)]
    public void EveryListFindsWhatMovedSinceItsOwnWalk(int moves)
    {
        var random = new Random(moves);
        var entities = Wounded(4_000);
        var all = Listed(entities);
        var seldom = Listed(entities);
        var shorts = entities.Chunk(50).Select(some => Listed(some)).ToArray();
        static void AssertWalk(EntityList list, ReadOnlySpan<Entity> expected)
        {
            int at = 0;
            foreach (var target in list) AssertSame<ListedWound>(target, expected[at++]);
            Assert.That(at, Is.EqualTo(expected.Length));
        }

        for (int round = 0; round < 40; round++)
        {
            for (int n = moves; n > 0; n--)
            {
                var entity = entities[random.Next(entities.Length)];
                if (!entity.IsAlive) continue;
                if (random.Next(40) == 0) entity.Destroy(); // the last row of its table fills the place
                else if (entity.Has<ListedKind<int>>()) entity.Remove<ListedKind<int>>(); // a presence bit after the first time
                else if (entity.Has<ListedName>()) entity.Set(new ListedKind<int>(n), new ListedArmor(n));
                else entity.Set(new ListedName("n"));
            }

            if (round % 4 == 3) _world.TrimExcess(); // tables compacted and dropped: rows move with no change of their entity
            if (round % 9 == 8) _world.CreateEntity(new ListedTag()).Destroy(); // of no list
            AssertWalk(shorts[round], entities.AsSpan(round * 50, 50)); // asks first, for the least
            if (round % 3 == 2) AssertWalk(seldom, entities);
            AssertWalk(all, entities);
            for (int i = 0; i < shorts.Length; i++) AssertWalk(shorts[i], entities.AsSpan(i * 50, Math.Min(50, entities.Length - i * 50)));
        }
    }

    /// <summary>A walk that ends early leaves the blocks behind it as they were checked before: each is brought up to date from its own check.</summary>
    [Test]
    public void ABlockNotReachedIsCheckedFromItsOwnLastWalk()
    {
        var entities = Wounded(4 * EntityList.Block);
        for (int i = EntityList.Block; i < entities.Length; i++) entities[i].Set(new ListedArmor(i)); // each block in one table
        var list = Listed(entities);
        AssertWalks(list, entities);
        entities[EntityList.Block + 3].Set(new ListedName("n"));
        foreach (var target in list) { Assert.That(target.IsAlive); break; } // the first block alone: no row of its table went
        entities[3].Set(new ListedName("n"));
        AssertWalks(list, entities);
    }

    /// <summary>
    /// The entity that takes a removed one's place comes with its own block's check: one of a block no walk reached since it moved is
    /// looked up in a block that was checked after the move.
    /// </summary>
    [Test]
    public void AnEntityThatTakesAPlaceBringsItsOldCheck()
    {
        var entities = Wounded(3 * EntityList.Block);
        var list = Listed(entities);
        AssertSettled(list, entities);
        entities[^1].Set(new ListedArmor(1));
        foreach (var target in list) { Assert.That(target.IsAlive); break; } // the first block alone
        list.RemoveAtSwapBack(5);
        entities[5] = entities[^1];
        AssertWalks(list, entities[..^1]);
        list.RemoveAtSwapBack(list.Count - 1); // the last: no other block hears of it
        AssertWalks(list, entities[..^2]);
    }

    /// <summary>Only a world whose lists are walked again after rows were vacated logs them.</summary>
    [Test]
    public void AListWalkedOnceDoesNotStartTheLog()
    {
        var entities = Wounded(200);
        var list = Listed(entities);
        for (int tick = 0; tick < 3; tick++)
        {
            entities[tick].Set(new ListedArmor(1));
            list.Clear();
            foreach (var entity in entities) list.Add(entity);
            foreach (var target in list) Assert.That(target.IsAlive);
            Assert.That(_world.VacatedLog, Is.Null);
        }

        entities[7].Set(new ListedArmor(1));
        foreach (var target in list) Assert.That(target.IsAlive);
        Assert.That(_world.VacatedLog, Is.Not.Null);
    }

    /// <summary>The log says nothing about the counts before it was there.</summary>
    [Test]
    public void TheSetOfMovedEntitiesReachesNoFurtherThanItsLog()
    {
        var entities = Wounded(200);
        long before = _world.Vacated;
        entities[7].Destroy();
        _ = new EntityList(_world);
        Assert.That(_world.VacatedRows.Between(before, _world.Vacated, 1_000, out _), Is.Null); // starts it
        long since = _world.Vacated;
        entities[9].Destroy();
        entities[11].Set(new ListedArmor(1));
        Assert.That(_world.VacatedRows.Between(before, _world.Vacated, 1_000, out _), Is.Null);
        var set = _world.VacatedRows.Between(since, _world.Vacated, 1_000, out int mask);
        foreach (int moved in new[] { 9, 11 }) Assert.That(set[(entities[moved].Id.Index & mask) >> 6] >> entities[moved].Id.Index & 1, Is.EqualTo(1));
        Assert.That(set.Sum(word => System.Numerics.BitOperations.PopCount(word)), Is.LessThanOrEqualTo(4)); // and the ones that filled their rows
    }

    /// <summary>
    /// Dead entities among the living of a block, and blocks of dead ones alone: found dead without a look at them, until a snapshot
    /// brings them back, alone or with the row that filled their place.
    /// </summary>
    [Test]
    public void DeadEntitiesAreAliveAgainAfterARestore()
    {
        var entities = Wounded(640);
        var list = Listed(entities);
        AssertSettled(list, entities);
        var snapshot = _world.Capture();
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < entities.Length; i++)
                if (i % 10 == round || i < 128) entities[i].Destroy();
            AssertSettled(list, entities);
            _world.CreateEntity(new ListedTag()).Destroy(); // a row of another table
            AssertWalks(list, entities);
            entities[500 + round * 10 + 9].Set(new ListedArmor(1)); // one of its own moves
            AssertWalks(list, entities);
            _world.Restore(snapshot);
            AssertWalks(list, entities);
            foreach (var target in list) Assert.That(target.IsAlive);
        }
    }

    /// <summary>A body that destroys what it is at, what is behind it and what is ahead of it.</summary>
    [TestCase(0)]
    [TestCase(-3)]
    [TestCase(3)]
    [TestCase(100)]
    public void ABodyMayDestroy(int ahead)
    {
        var entities = Wounded(500);
        var list = Listed(entities);
        for (int walk = 0; walk < 2; walk++)
        {
            int i = 0;
            foreach (var target in list)
            {
                if (i % 5 == 4 && (uint)(i + ahead) < (uint)entities.Length) entities[i + ahead].Destroy();
                AssertSame(target, entities[i++]);
            }
        }
    }

    /// <summary>The rows of destroyed entities go to new ones, also under the same table and row: the old handle never reads them.</summary>
    [Test]
    public void ADeadHandleNeverReadsWhatTookItsRow()
    {
        var entities = Wounded(300);
        var list = Listed(entities);
        AssertWalks(list, entities);
        foreach (var entity in entities) entity.Destroy();
        for (int i = 0; i < 300; i++) _world.CreateEntity(new ListedWound(-7));
        foreach (var target in list)
        {
            bool threw = false;
            try { target.Get<ListedWound>().Taken = 9; } catch (InvalidOperationException) { threw = true; }
            Assert.That(threw);
            target.TryGetRef<ListedWound>(out bool found);
            Assert.That(found, Is.False);
            Assert.That(target.Entity.IsAlive, Is.False);
        }

        _world.ForEach(static (in ListedWound wound) => Assert.That(wound.Taken, Is.EqualTo(-7)));
    }

    /// <summary>What the docs say of destroyed entities: the walk hands them out, they say so, and the others are read as ever.</summary>
    [Test]
    public void ADestroyedEntityIsHandedOutAndSaysSo()
    {
        var entities = Wounded(200);
        var list = Listed(entities);
        AssertWalks(list, entities);
        for (int i = 0; i < entities.Length; i += 10) entities[i].Destroy();
        for (int walk = 0; walk < 2; walk++)
        {
            int at = 0, dead = 0;
            foreach (var target in list)
            {
                Assert.That(target.Entity, Is.EqualTo(entities[at]));
                Assert.That(target.IsAlive, Is.EqualTo(at++ % 10 != 0));
                if (target.IsAlive) target.Get<ListedWound>().Taken = 7;
                else dead++;
                Assert.That(target.HasListedWound, Is.EqualTo(target.IsAlive));
            }

            Assert.That((at, dead, list.Count), Is.EqualTo((200, 20, 200)));
        }

        // The way to drop them: from the end, so the one that takes the place was looked at.
        for (int i = list.Count - 1; i >= 0; i--)
            if (!list[i].IsAlive) list.RemoveAtSwapBack(i);
        Assert.That(list.Count, Is.EqualTo(180));
        foreach (var target in list) Assert.That(target.ListedWound.Taken, Is.EqualTo(7));
    }

    /// <summary>The generated members of an element: the ones of its entity that read or write a component in place.</summary>
    [Test]
    public void AnElementHasTheGeneratedMembers()
    {
        var entity = _world.CreateEntity(new ListedWound(3), new ListedMark(4), new ListedTag(), new DynamicBuffer<ListedItem>());
        entity.WriteListedItem().Add(new ListedItem(5));
        var bare = _world.CreateEntity();
        var list = Listed([entity, bare]);
        _world.Update();
        ulong mark = _world.ChangeTick;
        for (int walk = 0; walk < 2; walk++)
        {
            int at = 0;
            foreach (var target in list)
            {
                bool has = at++ == 0;
                Assert.That((target.HasListedWound, target.IsListedTag, target.HasListedItem, target.TryGetListedMark(out var copy)), Is.EqualTo((has, has, has, has)));
                if (!has) continue;
                target.ListedWound.Taken++;
                Assert.That((copy.Value, target.ListedMark.Value, target.ListedItem[0].Value), Is.EqualTo((4, 4, 5)));
                Assert.That(Changed(), Is.Zero, "a tracked component's property reads");
            }
        }

        Assert.That(entity.ListedWound.Taken, Is.EqualTo(5));
        foreach (var target in list)
            if (target.HasListedMark) target.WriteListedMark().Value = 6;
        Assert.That((entity.ListedMark.Value, Changed()), Is.EqualTo((6, 1)));

        int Changed() => _world.Count<ListedMark>(default(QueryFilter).Changed<ListedMark>(mark));
    }

    /// <summary>A trim shrinks a table under kept rows; a table that went gives its id to another, smaller one.</summary>
    [Test]
    public void ATableTrimmedOrGoneAndItsIdUsedAgain()
    {
        var many = new Entity[5_000];
        for (int i = 0; i < many.Length; i++) many[i] = _world.CreateEntity(new ListedWound(i), new ListedArmor(i));
        var list = Listed(many);
        AssertWalks(list, many);
        for (int i = 3; i < many.Length; i++) many[i].Destroy();
        _world.TrimExcess(); // the table shrinks to three rows
        AssertWalks(list, many);

        for (int i = 0; i < 3; i++) many[i].Destroy();
        int tables = _world.Tables.Count(t => t != null);
        _world.TrimExcess(); // the table goes
        Assert.That(_world.Tables.Count(t => t != null), Is.LessThan(tables));
        AssertWalks(list, many);
        var next = _world.CreateEntity(new ListedKind<int>(1)); // its id to a table without the components
        AssertWalks(list, many);
        list.Add(next);
        foreach (var target in list)
            if (target.Entity == next) Assert.That(target.Read<ListedKind<int>>().Value, Is.EqualTo(1));
    }

    /// <summary>
    /// Rows destroyed in a pass stay empty until it ends, and the table's last rows fill them then: a list walked in between
    /// kept rows that were right until the pass ended.
    /// </summary>
    [Test]
    public void RowsFilledWhenAPassEndsAreNotTheOnesKept()
    {
        var entities = new Entity[500];
        for (int i = 0; i < entities.Length; i++) entities[i] = _world.CreateEntity(new ListedWound(i));
        var last = entities[^200..];
        var list = Listed(last);
        AssertWalks(list, last);
        int visited = 0;
        foreach (var _ in _world.Query<ListedWound>())
        {
            if (visited++ != 0) continue;
            for (int i = 0; i < 150; i++) entities[i].Destroy();
            AssertWalks(list, last);
        }

        AssertWalks(list, last);
        int wound = 300;
        foreach (var target in list) Assert.That(target.Read<ListedWound>().Taken, Is.EqualTo(wound++));
    }

    /// <summary>A table emptied at once (a destroy by query), and filled again by others, some with the ids of the destroyed.</summary>
    [Test]
    public void ATableEmptiedAtOnceIsNotTheOneKept()
    {
        var gone = Wounded(200);
        var stay = new Entity[50];
        for (int i = 0; i < stay.Length; i++) stay[i] = _world.CreateEntity(new ListedArmor(i));
        Entity[] all = [.. gone, .. stay];
        var list = Listed(all);
        AssertWalks(list, all);
        Assert.That(_world.DestroyAll<ListedWound>(), Is.EqualTo(gone.Length));
        AssertWalks(list, all);
        Wounded(200, 2);
        AssertWalks(list, all);
        int alive = 0;
        foreach (var target in list) alive += target.IsAlive ? 1 : 0;
        Assert.That(alive, Is.EqualTo(stay.Length));
    }

    /// <summary>
    /// The listed entities all left a table, which went, and a table with its id is there at the next walk: it lost no row, and
    /// must not vouch for the block.
    /// </summary>
    [Test]
    public void ANewTableWithTheIdOfTheOneKeptVouchesForNothing()
    {
        var entities = Wounded(50);
        var list = Listed(entities);
        AssertSettled(list, entities);
        int kept = _world.MetaRef(entities[0].Id.Index).Table;
        foreach (var entity in entities) entity.Destroy();
        _world.TrimExcess();
        var others = new Entity[50];
        for (int i = 0; i < others.Length; i++) others[i] = _world.CreateEntity(new ListedArmor(i));
        Assert.That(_world.MetaRef(others[0].Id.Index).Table, Is.EqualTo(kept), "the id was used again");
        AssertWalks(list, entities);
        foreach (var target in list) Assert.That(target.IsAlive, Is.False);
    }

    /// <summary>
    /// The last entity takes a removed one's place with a row that is right, in another table than the rest of the block: the
    /// block is in several tables from then on, and that entity's next move is seen.
    /// </summary>
    [Test]
    public void AnEntityOfAnotherTableMovedIntoABlockIsWatched()
    {
        var entities = Wounded(65); // a block and one more
        entities[64].Destroy();
        entities[64] = _world.CreateEntity(new ListedArmor(64));
        var other = _world.CreateEntity(new ListedArmor(65)); // fills the row the last one leaves
        var list = Listed(entities);
        AssertSettled(list, entities);
        list.RemoveAtSwapBack(0);
        Entity[] now = [entities[64], .. entities[1..64]];
        AssertWalks(list, now);
        entities[64].Destroy();
        AssertWalks(list, now);
        foreach (var target in list) Assert.That(target.IsAlive, Is.EqualTo(target.Entity != entities[64]));
        Assert.That(other.Read<ListedArmor>().Value, Is.EqualTo(65));
    }

    [Test]
    public void ASortBetweenWalksMovesTheRows()
    {
        var entities = new Entity[500];
        for (int i = 0; i < entities.Length; i++) entities[i] = _world.CreateEntity(new ListedRank((i * 7919) % 500), new ListedWound(i));
        var list = Listed(entities);
        AssertWalks(list, entities);
        for (int tick = 0; tick < 3; tick++)
        {
            long was = _world.Vacated;
            _world.Update();
            if (tick == 0) Assert.That(_world.Vacated, Is.Not.EqualTo(was), "the sort moved rows");
            AssertWalks(list, entities);
            int i = 0;
            foreach (var target in list) Assert.That(target.Read<ListedWound>().Taken, Is.EqualTo(i++));
            for (int n = 0; n < 50; n++) entities[n].Get<ListedRank>().Value = 499 - n;
        }
    }

    /// <summary>Presence bits, a component of no row of the table, a managed column.</summary>
    [Test]
    public void ARowWithoutTheComponentIsNotRead()
    {
        var entities = new Entity[200];
        for (int i = 0; i < entities.Length; i++) entities[i] = _world.CreateEntity(new ListedWound(i), new ListedName("n" + i));
        var list = Listed(entities);
        AssertWalks(list, entities);
        for (int i = 0; i < entities.Length; i += 3) entities[i].Remove<ListedWound>();
        for (int i = 0; i < entities.Length; i += 4) entities[i].Remove<ListedName>();
        AssertWalks(list, entities);
        int at = 0;
        foreach (var target in list)
        {
            target.TryGetRef<ListedWound>(out bool wound);
            target.TryGetRef<ListedName>(out bool name);
            target.TryGetRef<ListedArmor>(out bool armor);
            Assert.That((wound, name, armor), Is.EqualTo((at % 3 != 0, at % 4 != 0, false)));
            at++;
        }

        for (int i = 0; i < entities.Length; i += 3) entities[i].Set(new ListedWound(-i));
        AssertWalks(list, entities);
    }

    /// <summary>A snapshot restored or a save loaded between walks and by the body: destroyed entities live again, later ones are gone.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void AWorldRestoredOrLoaded(bool load)
    {
        var entities = Wounded(300);
        var saved = new ArrayBufferWriter<byte>();
        _world.Save(saved);
        var snapshot = _world.Capture();
        void Back()
        {
            if (load) _world.Load(saved.WrittenSpan);
            else _world.Restore(snapshot);
        }

        var later = _world.CreateEntity(new ListedWound(-1));
        var expected = entities.Append(later).ToArray();
        var list = Listed(expected);
        for (int i = 0; i < 300; i += 2) entities[i].Destroy();
        for (int i = 1; i < 300; i += 4) entities[i].Set(new ListedArmor(i));
        AssertWalks(list, expected);
        Back();
        Assert.That(later.IsAlive, Is.False);
        AssertWalks(list, expected);

        for (int i = 0; i < 300; i += 2) entities[i].Destroy();
        int at = 0;
        foreach (var target in list)
        {
            if (at == 70) Back();
            AssertSame(target, expected[at++]);
        }
    }

    /// <summary>A disposed world's rows are freed memory: every access of a list kept over it throws, in the walk that disposed it too.</summary>
    [Test]
    public void ADisposedWorldIsNeverRead()
    {
        var entities = Wounded(300);
        var list = Listed(entities);
        AssertWalks(list, entities);
        int refused = 0, walked = 0;
        foreach (var target in list)
        {
            if (walked++ == 10) _world.Dispose();
            if (walked <= 10) continue;
            // Not alive: the entity's own answer. "Has no component" would come from the disposed world's addresses, freed memory.
            try { target.Get<ListedWound>().Taken = 1; } catch (InvalidOperationException e) when (e.Message.Contains("not alive")) { refused++; }
            target.TryGetRef<ListedWound>(out bool found);
            Assert.That(found, Is.False);
        }

        foreach (var target in list.Prefetch<ListedWound>())
            try { target.Read<ListedWound>(); } catch (InvalidOperationException) { refused++; }
        Assert.That(refused, Is.EqualTo(290 + 300));
        _world = null;
    }

    // ---- what an access means ----

    /// <summary>A write access of a tracked component stamps its row as the entity's own does, a read does not; by the kept row and by the lookup.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void AWriteIsStampedAndAReadIsNot(bool lookedUp)
    {
        var entities = new Entity[200];
        for (int i = 0; i < entities.Length; i++) entities[i] = _world.CreateEntity(new ListedMark(i));
        var list = Listed(entities);
        _world.Update();
        ulong mark = _world.ChangeTick;
        int i2 = 0;
        foreach (var target in list)
        {
            if (lookedUp) _world.CreateEntity(new ListedArmor(1)).Destroy(); // the structure changed: the element looks its entity up
            _ = target.Read<ListedMark>().Value;
            if (i2 % 4 == 0) target.Get<ListedMark>().Value = -1;
            if (i2 % 4 == 1) target.TryGetRef<ListedMark>(out _).Value = -1;
            i2++;
        }

        var written = new List<int>();
        foreach (var row in _world.Read<ListedMark>(default(QueryFilter).Changed<ListedMark>(mark))) written.Add(Array.IndexOf(entities, row.Entity));
        written.Sort();
        Assert.That(written, Is.EqualTo(Enumerable.Range(0, 200).Where(n => n % 4 < 2)));
    }

    /// <summary>A block checked 2^32 changes ago is checked again: the version is kept whole, not its low half.</summary>
    [Test]
    public void AVersionThatWrapsIsNotTheOneSeen()
    {
        var entities = Wounded(100);
        var list = Listed(entities);
        AssertWalks(list, entities);
        long seen = _world.Vacated;
        foreach (var entity in entities) entity.Set(new ListedArmor(1)); // every row moves
        _world.Vacated = seen + (1L << 32); // the same low half
        AssertWalks(list, entities);
        foreach (var target in list) Assert.That(target.Read<ListedArmor>().Value, Is.EqualTo(1));
    }

    /// <summary>Threads of a parallel stage walk one list at once (the structure is frozen): each finds every entity's own row.</summary>
    [Test]
    public void ThreadsMayWalkOneListAtOnce()
    {
        var entities = Wounded(4_000);
        var list = Listed(entities);
        for (int round = 0; round < 20; round++)
        {
            for (int i = round; i < entities.Length; i += 20) entities[i].Set(new ListedArmor(round)); // every block stale
            long wrong = 0;
            Parallel.For(0, 4, thread =>
            {
                int i = 0, bad = 0;
                foreach (var target in list.Prefetch<ListedWound>())
                    if (target.Read<ListedWound>().Taken != entities[i++].Read<ListedWound>().Taken) bad++;
                if (bad > 0 || i != entities.Length) System.Threading.Interlocked.Increment(ref wrong);
            });
            Assert.That(wrong, Is.Zero);
        }
    }

    /// <summary>
    /// The same in a parallel stage of the schedule: two systems walk one list at once after the owner's changes, one plain, one
    /// prefetching, and the owner's next walk takes the rows they kept.
    /// </summary>
    [Test]
    public void SystemsOfAParallelStageMayWalkOneList()
    {
        _world.Dispose();
        _world = new World(new WorldOptions { ParallelSystems = true, MaxDegreeOfParallelism = 4 });
        var entities = Wounded(4_000);
        var list = Listed(entities);
        _world.SetListedTargets(list);
        var plain = _world.CreateEntity(new ListedSum());
        var ahead = _world.CreateEntity(new ListedSumAhead());
        _world.AddSystem<SumsListed>();
        _world.AddSystem<SumsListedAhead>();
        Assert.That(_world.DescribeSchedule().Groups[0].Stages, Has.Length.EqualTo(1), "one stage: both only read the wounds");
        long expected = entities.Sum(e => (long)e.ListedWound.Taken);
        for (int round = 0; round < 200; round++)
        {
            for (int i = round % 50; i < entities.Length; i += 50) // others take the rows, in every block
            {
                expected += round - entities[i].ListedWound.Taken;
                entities[i].Destroy();
                entities[i] = _world.CreateEntity(new ListedWound(round));
                if (i % 3 == 0) entities[i].Set(new ListedArmor(1)); // in another table
            }

            list.Assign(entities);
            _world.Update();
            if (plain.ListedSum.Value != expected || ahead.ListedSumAhead.Value != expected)
                Assert.Fail($"round {round}: {plain.ListedSum.Value} and {ahead.ListedSumAhead.Value}, not {expected}");
        }

        AssertWalks(list, entities);
    }

    /// <summary>Walks, with and without rows to check, and a list filled again within its room.</summary>
    [Test]
    public void SteadyWalksAllocateNothing()
    {
        var entities = Wounded(1_000);
        var list = Listed(entities);
        int tick = 0;
        void Tick()
        {
            var moved = entities[tick++ % 1_000];
            if (moved.Has<ListedArmor>()) moved.Remove<ListedArmor>();
            else moved.Set(new ListedArmor(1));
            foreach (var target in list) target.Get<ListedWound>().Taken++;
            foreach (var target in list.Prefetch<ListedWound, ListedArmor>()) target.Get<ListedWound>().Taken++;
            list.Assign(entities);
            list.RemoveAtSwapBack(3);
            list.Clear();
            foreach (var entity in entities) list.Add(entity);
            foreach (var target in list) target.Get<ListedWound>().Taken++;
        }

        Assert.That(Allocations.Steady(Tick, 2_500, 10), Is.Zero);
    }
}
