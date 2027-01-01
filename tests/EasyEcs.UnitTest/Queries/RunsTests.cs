using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// World.ForEachRuns: a job over the runs of rows of a set of components made at run time (ComponentSet), with an access
// mask (the writes): runs across tables and split where rows lack a component, the columns as spans, written tracked
// columns stamped, the structure frozen while the job runs, the sets checked, 0 B.
public class RunsTests
{
    private static readonly ComponentSet Moving = ComponentSet.Create().With(typeof(Position)).With(typeof(Velocity));
    private static readonly ComponentSet Positions = ComponentSet.Create().With<Position>();

    /// <summary>Adds each row's velocity to its position, and counts the runs and rows it saw.</summary>
    private struct Move : IForEachRun
    {
        public int Runs, Rows, Mismatched;
        public List<EntityId> Seen;

        public void Execute(in ComponentRun run)
        {
            Runs++;
            Rows += run.Count;
            var positions = run.Write<Position>();
            var velocities = run.Read<Velocity>();
            if (positions.Length != run.Count || velocities.Length != run.Count || run.Entities.Length != run.Count) Mismatched++;
            for (int i = 0; i < run.Count; i++) positions[i] = new Position(positions[i].X + velocities[i].X, positions[i].Y + velocities[i].Y);
            if (Seen != null)
                foreach (var id in run.Entities) Seen.Add(id);
        }
    }

    /// <summary>Reaches into the world from its job: a structural change, which the frozen structure refuses.</summary>
    private struct Create(World world) : IForEachRun
    {
        public int Calls;

        public void Execute(in ComponentRun run)
        {
            Calls++;
            world.CreateEntity(new Position(1, 1));
        }
    }

    /// <summary>Asks for what the sets do not hold.</summary>
    private struct Misuse(int which) : IForEachRun
    {
        public void Execute(in ComponentRun run)
        {
            if (which == 0) run.Write<Velocity>();
            else run.Read<Health>();
        }
    }

    private struct Stamp : IForEachRun
    {
        public void Execute(in ComponentRun run)
        {
            if (run.Count > 0) run.Write<Armor>()[0] = new Armor(9);
        }
    }

    [Test]
    public void RunsSpanTablesAndEveryRowHoldsTheSet()
    {
        using var world = new World();
        var ids = new List<EntityId>();
        for (int i = 0; i < 100; i++)
        {
            var e = world.CreateEntity(new Position(i, 0), new Velocity(1, 2));
            if (i % 3 == 0) e.Set(new C1(i)); // another table
            if (i % 5 == 0) e.Set(new C2(i)); // and more
            ids.Add(e.Id);
        }

        world.CreateEntity(new Position(-1, -1)); // no velocity: not walked
        var job = new Move { Seen = [] };
        world.ForEachRuns(Moving, ComponentSet.Create().With<Position>(), ref job);
        Assert.That(job.Rows, Is.EqualTo(100));
        Assert.That(job.Mismatched, Is.Zero, "every span as long as the run");
        Assert.That(job.Runs, Is.EqualTo(4), "four tables: {}, C1, C2, C1 + C2");
        Assert.That(job.Seen, Is.EquivalentTo(ids));
        for (int i = 0; i < 100; i++) Assert.That(world.GetEntity(ids[i]).Read<Position>(), Is.EqualTo(new Position(i + 1, 2)));
    }

    [Test]
    public void RowsLackingAComponentSplitRuns()
    {
        using var world = new World();
        var ids = new EntityId[10];
        for (int i = 0; i < 10; i++) ids[i] = world.CreateEntity(new Position(i, 0), new Velocity(1, 0)).Id;
        // A removed component leaves its row in the table without it (presence bits).
        world.GetEntity(ids[3]).Remove<Velocity>();
        world.GetEntity(ids[7]).Remove<Velocity>();
        var job = new Move();
        world.ForEachRuns(Moving, Positions, ref job);
        Assert.That(job.Rows, Is.EqualTo(8));
        Assert.That(job.Runs, Is.EqualTo(3), "rows 0-2, 4-6, 8-9");
        Assert.That(world.GetEntity(ids[3]).Read<Position>().X, Is.EqualTo(3), "lacks a velocity: not walked");
        Assert.That(world.GetEntity(ids[4]).Read<Position>().X, Is.EqualTo(5));
    }

    [Test]
    public void WrittenTrackedColumnsAreStampedAndOthersNot()
    {
        using var world = new World();
        for (int i = 0; i < 5; i++) world.CreateEntity(new Armor(i), new Health(i));
        ulong since = world.ChangeTick + 1;
        world.Update(); // the tick moves on
        var armored = ComponentSet.Create().With<Armor>().With<Health>();
        var none = new Stamp();
        Assert.That(() => world.ForEachRuns(armored, default, ref none), Throws.ArgumentException, "Armor is not written");
        Assert.That(world.Count<Armor>(QueryFilter.Create().Changed<Armor>(since)), Is.Zero, "a walk that writes no Armor stamps none");
        var stamp = new Stamp();
        world.ForEachRuns(armored, ComponentSet.Create().With<Armor>(), ref stamp);
        Assert.That(world.Count<Armor>(QueryFilter.Create().Changed<Armor>(since)), Is.EqualTo(5), "the whole run is stamped");
    }

    [Test]
    public void AStructuralChangeInsideTheJobThrowsAndLeavesTheWorldUsable()
    {
        using var world = new World();
        for (int i = 0; i < 3; i++) world.CreateEntity(new Position(i, 0));
        var job = new Create(world);
        Assert.That(() => world.ForEachRuns(Positions, default, ref job), Throws.InvalidOperationException.With.Message.Contains("frozen"));
        Assert.That(job.Calls, Is.EqualTo(1), "the walk left at the throw");
        Assert.That(world.EntityCount, Is.EqualTo(3));
        world.CreateEntity(new Position(9, 9)); // thawed
        var again = new Create(world);
        Assert.That(() => world.ForEachRuns(Positions, default, ref again), Throws.InvalidOperationException);
        Assert.That(world.EntityCount, Is.EqualTo(4));
    }

    [Test]
    public void TheSetsAreChecked()
    {
        using var world = new World();
        world.CreateEntity(new Position(1, 1), new Velocity(1, 1), new Name("n"));
        var job = new Move();
        Assert.That(() => world.ForEachRuns(default, default, ref job), Throws.ArgumentException.With.Message.Contains("no component"));
        Assert.That(() => world.ForEachRuns(Positions.WithSingleton<Clock>(), default, ref job), Throws.ArgumentException.With.Message.Contains("singleton"));
        Assert.That(() => world.ForEachRuns(Positions, Moving, ref job), Throws.ArgumentException.With.Message.Contains("writes"));
        Assert.That(() => world.ForEachRuns(Positions.With<Name>(), default, ref job), Throws.ArgumentException.With.Message.Contains("Name"));
        var write = new Misuse(0);
        Assert.That(() => world.ForEachRuns(Moving, Positions, ref write), Throws.ArgumentException.With.Message.Contains("Velocity"));
        var read = new Misuse(1);
        Assert.That(() => world.ForEachRuns(Moving, Positions, ref read), Throws.ArgumentException.With.Message.Contains("Health"));
        world.CreateEntity(new Position(2, 2)); // thawed after each throw
    }

    [Test]
    public void AWalkAllocatesNothing()
    {
        using var world = new World();
        for (int i = 0; i < 1000; i++)
        {
            var e = world.CreateEntity(new Position(i, 0), new Velocity(1, 0));
            if (i % 2 == 0) e.Set(new C3(i));
        }

        var writes = Positions;
        Assert.That(Allocations.Steady(() =>
        {
            var job = new Move();
            world.ForEachRuns(Moving, writes, ref job);
        }, 100, 1000), Is.Zero);
    }

    /// <summary>Destroys every third entity; at the last one, walks the runs of the rows left.</summary>
    private struct DestroyThenWalk(ComponentSet set) : IForEachEntity<Position>
    {
        public Move Walk;

        public void Execute(Entity entity, ref Position position)
        {
            if (entity.Id.Index % 3 == 0) entity.Destroy();
            if (entity.Id.Index == 299) entity.World.ForEachRuns(set, Positions, ref Walk);
        }
    }

    [TestCase(false)]
    [TestCase(true, TestName = "RunsInsideAPassLeaveOutItsTombstones(some rows lack a component)")]
    public void RunsInsideAPassLeaveOutItsTombstones(bool mixed)
    {
        using var world = new World();
        var all = new Entity[300];
        world.CreateEntities(all, new Position(0, 0), new Velocity(1, 0));
        var expected = new List<EntityId>();
        for (int i = 0; i < all.Length; i++)
        {
            bool still = mixed && i % 10 == 1;
            if (still) all[i].Remove<Velocity>();
            if (i % 3 != 0 && !still) expected.Add(all[i].Id);
        }

        var job = new DestroyThenWalk(Moving) { Walk = new Move { Seen = [] } };
        world.ForEachEntity<Position, DestroyThenWalk>(ref job);
        Assert.That(job.Walk.Seen, Is.EqualTo(expected));
        foreach (var id in expected) Assert.That(world.GetEntity(id).Read<Position>().X, Is.EqualTo(1));
    }

    private struct CountRows : IForEachRun
    {
        public int Rows;
        public void Execute(in ComponentRun run) => Rows += run.Count;
    }

    [Test]
    public void ASetOfMoreThan64ComponentsIsWalked()
    {
        using var world = new World();
        Wide.AddAll(world.CreateEntity());
        world.CreateEntity(new Position(1, 1));
        Type[] digits = [typeof(Wide.D0), typeof(Wide.D1), typeof(Wide.D2), typeof(Wide.D3), typeof(Wide.D4), typeof(Wide.D5), typeof(Wide.D6)];
        var set = ComponentSet.Create();
        foreach (var tens in digits)
            foreach (var ones in digits)
                foreach (var hundreds in digits[..3])
                    set = set.With(typeof(Wide.Bit<,,>).MakeGenericType(hundreds, tens, ones));
        var job = new CountRows();
        world.ForEachRuns(set, default, ref job);
        Assert.That(job.Rows, Is.EqualTo(1));
        world.ForEachRuns(set.With<Position>(), default, ref job);
        Assert.That(job.Rows, Is.EqualTo(1), "no row holds them all and a position");
    }
}
