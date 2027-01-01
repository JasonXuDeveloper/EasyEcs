using System;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public class BulkTests
{
    [Test]
    public void SetAllAddsOrReplacesOnEveryEntityTheFilterSelects()
    {
        using var world = new World();
        var stunned = world.CreateEntity(new Health(1), new Stun(5));
        var healthy = world.CreateEntity(new Health(2));
        var frozen = world.CreateEntity(new Health(3), new Frozen());
        var bystander = world.CreateEntity(new Position(0, 0));
        Assert.That(world.SetAll(new Stun(9), QueryFilter.Create().With<Health>().Without<Frozen>()), Is.EqualTo(2));
        Assert.That((stunned.Get<Stun>(), healthy.Get<Stun>()), Is.EqualTo((new Stun(9), new Stun(9)))); // replaced, added
        Assert.That((frozen.Has<Stun>(), bystander.Has<Stun>()), Is.EqualTo((false, false)));
        Assert.That(world.SetAll(new Marked()), Is.EqualTo(4));                                       // no filter: everyone
    }

    [Test]
    public void SetAllCountsAsAWriteAndIndexesAndGroupsFollow()
    {
        using var world = new World();
        world.GroupBy<Zone>();
        var leader = world.CreateEntity(new Health(0));
        var units = new Entity[200];
        for (int i = 0; i < units.Length; i++) units[i] = world.CreateEntity(new Health(i), new Zone(i % 2), new Armor(1));
        world.Update();
        ulong since = world.ChangeTick;

        world.SetAll(new Follows(leader.Id), QueryFilter.Create().With<Zone>());
        world.SetAll(new Zone(7), QueryFilter.Create().InGroup<Zone>(1));                  // half of them move to zone 7
        world.SetAll(new Armor(2), QueryFilter.Create().InGroup<Zone>(7));
        Assert.That(world.Index<Follows, EntityId>().Count(leader), Is.EqualTo(200));
        var deputy = world.CreateEntity(new Health(0));
        world.SetAll(new Follows(deputy.Id), QueryFilter.Create().With<Follows>()); // in place now: the index still follows
        Assert.That((world.Index<Follows, EntityId>().Count(leader), world.Index<Follows, EntityId>().Count(deputy)), Is.EqualTo((0, 200)));
        Assert.That((world.Count<Health>(QueryFilter.Create().InGroup<Zone>(7)), world.Count<Health>(QueryFilter.Create().InGroup<Zone>(1))),
            Is.EqualTo((100, 0)));
        Assert.That(world.Count<Health>(QueryFilter.Create().Changed<Armor>(since)), Is.EqualTo(100));
        for (int i = 0; i < units.Length; i++)
            Assert.That((units[i].Read<Zone>().Id, units[i].Read<Armor>().Value, units[i].Read<Health>().Value), Is.EqualTo((i % 2 == 1 ? (7, 2, i) : (0, 1, i))));
    }

    [Test]
    public void RemoveAllTakesTheComponentFromTheSelectedEntitiesOnly()
    {
        using var world = new World();
        var entities = new Entity[300];
        for (int i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity(new Armor(i), new Seen(), new Stun(i));
        world.Update();
        ulong since = world.ChangeTick;
        for (int i = 0; i < entities.Length; i += 3) entities[i].Set(new Frozen());
        Assert.That(world.RemoveAll<Armor>(QueryFilter.Create().With<Frozen>()), Is.EqualTo(100));
        Assert.That(world.RemoveAll<Armor>(QueryFilter.Create().With<Frozen>()), Is.Zero);             // nothing left to remove
        for (int i = 0; i < entities.Length; i++)
            Assert.That((entities[i].Has<Armor>(), entities[i].Has<Stun>()), Is.EqualTo((i % 3 != 0, true)));
        Assert.That(world.Count<Seen>(QueryFilter.Create().Removed<Armor>(since)), Is.EqualTo(100)); // Removed<T> sees each
    }

    [Test]
    public void RemoveAllOfTheLastCleanupComponentFreesRetiredEntities()
    {
        using var world = new World();
        var retired = world.CreateEntity(new Lease(1), new Health(1));
        var parent = world.CreateEntity(new Lease(2));
        var child = world.CreateEntity(new ChildOf(parent));
        var kept = world.CreateEntity(new Lease(3));
        retired.Destroy();
        parent.Destroy();                                         // retired too: the child waits for it
        Assert.That(world.RemoveAll<Lease>(QueryFilter.Create().With<Retired>()), Is.EqualTo(2));
        Assert.That((retired.IsAlive, parent.IsAlive, child.IsAlive, kept.Has<Lease>()), Is.EqualTo((false, false, false, true)));
    }

    [Test]
    public void DisableAllKeepsTheValuesThatEnableAllGivesBack()
    {
        using var world = new World();
        var entities = new Entity[130];
        for (int i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity(new Stun(i), new Health(i));
        Assert.That(world.DisableAll<Stun>(QueryFilter.Create().With<Health>()), Is.EqualTo(130));
        Assert.That((world.Count<Stun>(), world.Count<Disabled<Stun>>()), Is.EqualTo((0, 130)));
        Assert.That(world.EnableAll<Stun>(), Is.EqualTo(130));
        for (int i = 0; i < entities.Length; i++) Assert.That(entities[i].Get<Stun>().Ticks, Is.EqualTo(i));
#pragma warning disable EECS048 // the refused call itself
        Assert.Throws<InvalidOperationException>(() => world.DisableAll<ChildOf>());
#pragma warning restore EECS048
    }

    [Test]
    public void EnableAllOfATrackedComponentCountsAsAWriteOfEachRow()
    {
        using var world = new World();
        var entities = new Entity[200];
        for (int i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity(new Armor(i), new Health(i));
        world.DisableAll<Armor>();
        world.EnableAll<Armor>();
        world.DisableAll<Armor>(QueryFilter.Create().With<Health>());    // in place now: words of rows at once
        world.Update();
        ulong since = world.ChangeTick;
        Assert.That(world.Count<Armor>(QueryFilter.Create().Changed<Armor>(since)), Is.Zero);
        Assert.That(world.EnableAll<Armor>(), Is.EqualTo(200));
        Assert.That(world.Count<Health>(QueryFilter.Create().Changed<Armor>(since)), Is.EqualTo(200));
        for (int i = 0; i < entities.Length; i++) Assert.That(entities[i].Read<Armor>().Value, Is.EqualTo(i));
    }

    // Marks the rows with at most `most` health, as the vector loop of `if (hp.Value <= most) unit.SetX();` does.
    private ref struct MarkWeak(MarkedRows marks, int most) : IForEachBatch<Health>, INoStructuralChanges
    {
        public static int WriteMask => 0;

        public readonly void Execute(EntitySpan entities, Span<Health> health)
        {
            for (int i = 0; i < health.Length; i++) marks.Mark(in entities, i, health[i].Value <= most ? 1UL : 0);
        }
    }

    private static MarkedRows Weak(World world, int most)
    {
        var marks = MarkedRows.Rent(world);
        var job = new MarkWeak(marks, most);
        world.ForEachBatch<Health, MarkWeak>(ref job);
        return marks;
    }

    [Test]
    public void MarkedRowsClaimTheirUniqueKeysBeforeOneChanges()
    {
        using var world = new World();
        var accounts = world.Index<Login, int>();
        var units = new Entity[3];
        for (int i = 0; i < units.Length; i++) units[i] = world.CreateEntity(new Health(i), new Login(i));

        Weak(world, 0).SetAll(new Login(7));
        Assert.That((accounts.Get(7), accounts.Count(0)), Is.EqualTo((units[0], 0)));
        Assert.Throws<InvalidOperationException>(() => Weak(world, 1).SetAll(new Login(8)), "two rows, one key");
        Assert.Throws<InvalidOperationException>(() => Weak(world, 0).SetAll(new Login(2)), "another entity's key");
        Assert.That((units[0].Read<Login>().Id, units[1].Read<Login>().Id, accounts.Count(8)), Is.EqualTo((7, 1, 0)));

        // A disabled component gives its key free; enabled, it takes the kept one back.
        Weak(world, 1).DisableAll<Login>();
        Assert.That((accounts.Count(7), accounts.Count(1), accounts.Count(2)), Is.EqualTo((0, 0, 1)));
        Weak(world, 1).EnableAll<Login>();
        Assert.That((accounts.Get(7), accounts.Get(1)), Is.EqualTo((units[0], units[1])));
        Weak(world, 1).DisableAll<Login>();
        units[2].Set(new Login(1));
        Assert.Throws<InvalidOperationException>(() => Weak(world, 1).EnableAll<Login>(), "the kept key was taken meanwhile");
        Assert.That(units[0].IsDisabled<Login>() && units[1].IsDisabled<Login>(), Is.True, "none is enabled");
        Assert.That((accounts.Count(7), accounts.Get(1)), Is.EqualTo((0, units[2])));

        // A refused change ends its pass: rows removed from here on leave no tombstones, and a trim is taken.
        units[2].Destroy();
        world.TrimExcess();
        Weak(world, 1).EnableAll<Login>();
        Assert.That((accounts.Get(7), accounts.Get(1)), Is.EqualTo((units[0], units[1])));
    }

    [Test]
    public void MarksOfRowsThatMovedAreRefusedOnce()
    {
        using var world = new World();
        var units = new Entity[100];
        for (int i = 0; i < units.Length; i++) units[i] = world.CreateEntity(new Health(i));
        var marks = Weak(world, 9);
        units[3].Destroy(); // the last row fills its place
        Assert.That(() => marks.SetAll(new Stun(1)), Throws.InvalidOperationException.With.Message.Contains("moved"));
        Assert.That(world.Count<Stun>(), Is.Zero);
        Weak(world, 9).SetAll(new Stun(1)); // the next pass's marks start empty
        Assert.That(world.Count<Stun>(), Is.EqualTo(9));
    }

    [Test]
    public void EnableAllOfAGroupedComponentMovesEachRowToItsGroup()
    {
        using var world = new World();
        world.GroupBy<Zone>();
        var units = new Entity[100];
        for (int i = 0; i < units.Length; i++) units[i] = world.CreateEntity(new Zone(i % 3), new Health(i));
        Assert.That(world.DisableAll<Zone>(), Is.EqualTo(100));
        Assert.That(world.EnableAll<Zone>(QueryFilter.Create().With<Health>()), Is.EqualTo(100));
        for (int zone = 0; zone < 3; zone++)
            foreach (var row in world.Read<Zone, Health>(QueryFilter.Create().InGroup<Zone>(zone)))
                Assert.That((row.Component1.Id, row.Component2.Value % 3), Is.EqualTo((zone, zone)));
        Assert.That(world.Count<Zone>(QueryFilter.Create().InGroup<Zone>(0)), Is.EqualTo(34));
    }

    [Test]
    public void RemoveAllOfAManagedComponentLetsItsValuesGo()
    {
        using var world = new World();
        var weak = Spawn(world);
        Assert.That(world.RemoveAll<Name>(QueryFilter.Create().Without<Frozen>()), Is.EqualTo(150));
        GC.Collect();
        GC.WaitForPendingFinalizers();
        for (int i = 0; i < weak.Length; i++) Assert.That(weak[i].IsAlive, Is.EqualTo(i % 4 == 0), $"row {i}");
        foreach (var row in world.Read<Name, Health>()) Assert.That(row.Component1.Value, Is.EqualTo($"name {row.Component2.Value}"));

        static WeakReference[] Spawn(World world)
        {
            var weak = new WeakReference[200];
            for (int i = 0; i < weak.Length; i++)
            {
                string name = $"name {i}";
                weak[i] = new WeakReference(name);
                var e = world.CreateEntity(new Health(i), new Name(name), new Frozen());
                if (i % 4 != 0) e.Remove<Frozen>(); // in place: both kinds of rows in each word of the table
            }

            return weak;
        }
    }
}
