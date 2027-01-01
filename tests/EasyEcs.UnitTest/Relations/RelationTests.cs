using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct MemberOf(EntityId Target) : IRelation;   // an entity in many parties at once

public class RelationTests
{
    private static List<Entity> All(RelationIndex<MemberOf>.Sources sources)
    {
        var list = new List<Entity>();
        foreach (var e in sources) list.Add(e);
        return list;
    }

    [Test]
    public void AnEntityLinksToManyTargetsAndTargetsFindTheirSources()
    {
        using var world = new World();
        var red = world.CreateEntity();
        var blue = world.CreateEntity();
        var a = world.CreateEntity().Link(new MemberOf(red)).Link(new MemberOf(blue));
        var b = world.CreateEntity().Link(new MemberOf(red));
        var parties = world.Relations<MemberOf>();
        Assert.That(All(parties.Find(red)), Is.EquivalentTo(new[] { a, b }));
        Assert.That(All(parties.Find(blue)), Is.EqualTo(new[] { a }));
        Assert.That((parties.Find(red).Count, parties.Find(blue).Count, parties.TargetCount), Is.EqualTo((2, 1, 2)));
        Assert.That((a.Links<MemberOf>(blue), b.Links<MemberOf>(blue)), Is.EqualTo((true, false)));

        a.Link(new MemberOf(blue));                                       // links are counted, like buffer elements
        Assert.That(parties.Count(blue), Is.EqualTo(2));
        Assert.That(a.Unlink<MemberOf>(blue), Is.EqualTo(2));
        Assert.That((parties.Count(blue), a.MemberOf.Count, parties.TargetCount), Is.EqualTo((0, 1, 1)));

        b.Destroy();                                                      // a destroyed source leaves
        Assert.That(All(parties.Find(red)), Is.EqualTo(new[] { a }));
        a.RemoveMemberOf();                              // so does a removed buffer
        Assert.That((parties.Count(red), parties.TargetCount), Is.EqualTo((0, 0)));
    }

    [Test]
    public void TheFirstLookupIndexesExistingLinksAndSetReplacesThem()
    {
        using var world = new World();
        var t1 = world.CreateEntity();
        var t2 = world.CreateEntity();
        var e = world.CreateEntity().Link(new MemberOf(t1));              // before the index exists
        var parties = world.Relations<MemberOf>();
        Assert.That(All(parties.Find(t1)), Is.EqualTo(new[] { e }));

        var other = world.CreateEntity().Link(new MemberOf(t2));
        var copy = other.Clone();                                          // a clone links too
        Assert.That(parties.Count(t2), Is.EqualTo(2));
        e.Set(new DynamicBuffer<MemberOf>());                              // a whole new buffer: no links
        Assert.That((parties.Count(t1), copy.Links<MemberOf>(t2)), Is.EqualTo((0, true)));
    }

    [Test]
    public void ATargetsNextIncarnationHasItsOwnLinks()
    {
        using var world = new World();
        var parties = world.Relations<MemberOf>();
        var old = world.CreateEntity();
        var member = world.CreateEntity().Link(new MemberOf(old));
        old.Destroy();
        var next = world.CreateEntity();                                   // reuses the index
        Assert.That(next.Id.Index, Is.EqualTo(old.Id.Index));
        var joiner = world.CreateEntity().Link(new MemberOf(next));
        Assert.That((All(parties.Find(old))[0], All(parties.Find(next))[0]), Is.EqualTo((member, joiner)));
        member.Unlink<MemberOf>(old);
        Assert.That((parties.Count(old), parties.Count(next)), Is.EqualTo((0, 1)));
    }

    /// <summary>
    /// The index against the buffers under random links, unlinks (of doubles and of the null target too), clones,
    /// buffers replaced and removed, and destroys.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void TheIndexFollowsRandomLinks(int seed)
    {
        const int Count = 40;
        using var world = new World();
        var random = new Random(seed);
        var entities = new Entity[Count];
        for (int i = 0; i < Count; i++) entities[i] = world.CreateEntity();
        var index = world.Relations<MemberOf>();
        for (int step = 0; step < 6000; step++)
        {
            int i = random.Next(Count);
            // Few targets for some, so that one source holds a link twice; many links for others, then none.
            var target = random.Next(12) == 0 ? EntityId.Null : entities[random.Next(i % 2 == 0 ? 6 : Count)].Id;
            int kind = random.Next(100);
            if (kind < (step / 500 % 2 == 0 ? 60 : 30)) entities[i].Link(new MemberOf(target));
            else if (kind < 92) entities[i].Unlink<MemberOf>(target);
            else if (kind < 95)
            {
                int copied = random.Next(Count); // a whole buffer put into the index at once
                if (copied == i) continue;
                entities[i].Destroy();
                entities[i] = entities[copied].Clone();
            }
            else if (kind < 96) entities[i].Set(new DynamicBuffer<MemberOf>());
            else if (kind < 98) entities[i].Remove<DynamicBuffer<MemberOf>>();
            else
            {
                entities[i].Destroy();
                entities[i] = world.CreateEntity();
            }

            if (step % 50 == 0) Compare();
        }

        Compare();

        void Compare()
        {
            var expected = new Dictionary<EntityId, List<EntityId>>();
            foreach (var source in entities)
                if (source.Has<DynamicBuffer<MemberOf>>())
                    foreach (ref readonly var link in source.Read<DynamicBuffer<MemberOf>>())
                    {
                        if (link.Target.IsNull) continue;
                        if (!expected.TryGetValue(link.Target, out var sources)) expected[link.Target] = sources = [];
                        sources.Add(source);
                    }

            Assert.That(index.TargetCount, Is.EqualTo(expected.Count));
            foreach (var (target, sources) in expected)
            {
                Assert.That(index.Count(target), Is.EqualTo(sources.Count));
                Assert.That(All(index.Find(target)).ConvertAll(e => e.Id), Is.EquivalentTo(sources));
            }
        }
    }

    [Test]
    public void ABufferWrittenPastTheIndexStillUnlinks()
    {
        using var world = new World();
        var targets = new Entity[4];
        for (int i = 0; i < targets.Length; i++) targets[i] = world.CreateEntity();
        var source = world.CreateEntity();
        foreach (var target in targets) source.Link(new MemberOf(target));
        var index = world.Relations<MemberOf>();
        Assert.That(index.Count(targets[3]), Is.EqualTo(1));
#pragma warning disable EECS015 // on purpose: the index's links are no longer in the buffer's order
        source.Get<DynamicBuffer<MemberOf>>().AsSpan().Reverse();
#pragma warning restore EECS015
        Assert.That(source.Unlink<MemberOf>(targets[0]), Is.EqualTo(1));
        Assert.That(source.Unlink<MemberOf>(targets[2]), Is.EqualTo(1));
        Assert.That((index.Count(targets[0]), index.Count(targets[1]), index.Count(targets[2]), index.Count(targets[3])), Is.EqualTo((0, 1, 0, 1)));
    }

    [Test]
    public void LinksThatComeAndGoTakeNoMemory()
    {
        using var world = new World();
        var targets = new Entity[17];
        for (int i = 0; i < targets.Length; i++) targets[i] = world.CreateEntity();
        var source = world.CreateEntity();
        for (int i = 0; i < 16; i++) source.Link(new MemberOf(targets[i]));
        world.Relations<MemberOf>().Count(targets[0]);
        for (int i = 0; i < 4; i++) Churn();
        long native = world.Native.Bytes;
        long before = GC.GetAllocatedBytesForCurrentThread();
        Churn();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That((allocated, world.Native.Bytes), Is.EqualTo((0L, native)));

        void Churn()
        {
            source.Link(new MemberOf(targets[16]));
            source.Unlink<MemberOf>(targets[16]);
        }
    }

    [Test]
    public void RestoreReindexes()
    {
        using var world = new World();
        var parties = world.Relations<MemberOf>();
        var target = world.CreateEntity();
        var a = world.CreateEntity().Link(new MemberOf(target));
        var snapshot = world.Capture();
        a.Unlink<MemberOf>(target);
        world.Restore(snapshot);
        Assert.That(All(parties.Find(target)), Is.EqualTo(new[] { a }));
    }

    [Test]
    public void BuildingAnIndexIsNotAChange()
    {
        using var world = new World();
        world.CreateEntity(new Armor(1));
        var tracked = world.CreateEntity().Link(new MemberOf(world.CreateEntity()));
        ulong mark = world.ChangeTick + 1;
        world.Update();
        _ = world.Relations<MemberOf>().Count(default);
        Assert.That(world.Count<DynamicBuffer<MemberOf>>(QueryFilter.Create().Changed<DynamicBuffer<MemberOf>>(mark)), Is.Zero);
        Assert.That(tracked.IsAlive, Is.True);
    }

    [Test]
    public void RemovingNoLinkWritesNothing()
    {
        using var world = new World();
        var party = world.CreateEntity();
        var member = world.CreateEntity().Link(new MemberOf(party.Id));
        world.Update();
        var changed = QueryFilter.Create().Changed<DynamicBuffer<MemberOf>>(world.ChangeTick);
        Assert.That(member.Unlink<MemberOf>(member.Id), Is.Zero);
        Assert.That(world.Count<DynamicBuffer<MemberOf>>(changed), Is.Zero);    // no link went: not a write
        Assert.That(member.Links<MemberOf>(party.Id), Is.True);
        Assert.That(member.Unlink<MemberOf>(party.Id), Is.EqualTo(1));
        Assert.That(world.Count<DynamicBuffer<MemberOf>>(changed), Is.EqualTo(1));
    }

    [Test]
    public void ABulkSetOfAnEmptyListDropsEveryLink()
    {
        using var world = new World();
        var red = world.CreateEntity();
        var parties = world.Relations<MemberOf>();
        Assert.That(parties.Count(red), Is.Zero); // built: what follows keeps it current
        var members = new Entity[100];
        world.CreateEntities(members, new DynamicBuffer<MemberOf>());
        foreach (var member in members) member.Link(new MemberOf(red));
        members[0].Set(new Frozen()); // out of the filter's table
        Assert.That(parties.Count(red), Is.EqualTo(100));
        world.SetAll(new DynamicBuffer<MemberOf>(), QueryFilter.Create().With<DynamicBuffer<MemberOf>>().Without<Frozen>());
        Assert.That(All(parties.Find(red)), Is.EqualTo(new[] { members[0] }));
        members[1].Link(new MemberOf(red)); // a list of its own again
        Assert.That((parties.Count(red), members[2].MemberOf.Count), Is.EqualTo((2, 0)));
    }
}
