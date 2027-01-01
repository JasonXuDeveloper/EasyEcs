using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Components given and taken in place by the pass that visits the rows: a pass goes on in its loop when only the visited
/// entity changed (World.OnlyItself) and reads the table again after any other change. Random changes against a model that
/// walks the rows one by one.
/// </summary>
public partial class ChangeInPassTests
{
    public record struct Unit(int Number) : IComponent;
    public record struct Reeling(int Ticks) : IComponent;
    public record struct Marked(int By) : IComponent;
    public record struct Shield(int Left) : IComponent, ITracked;

    private const int Units = 200; // over three words of rows

    private enum Kind { SetReeling, RemoveReeling, SetMarked, RemoveMarked, SetShield, RemoveShield, Destroy }

    private readonly record struct Change(Kind Kind, int Target);

    /// <summary>What visiting a unit does: up to three changes, mostly of the unit itself.</summary>
    private static Change[][] Script(Random random, bool destroy)
    {
        var script = new Change[Units][];
        for (int unit = 0; unit < Units; unit++)
        {
            script[unit] = new Change[random.Next(4) switch { 0 => 0, 1 => 1, 2 => 1, _ => 1 + random.Next(3) }];
            for (int c = 0; c < script[unit].Length; c++)
            {
                int target = random.Next(4) != 0 ? unit : random.Next(3) == 0 ? random.Next(Units) : Math.Min(Units - 1, unit + random.Next(1, 70));
                script[unit][c] = new Change(destroy && random.Next(12) == 0 ? Kind.Destroy : (Kind)random.Next(6), target);
            }
        }

        return script;
    }

    private static void Apply(Entity[] units, Change[] changes)
    {
        foreach (var (kind, target) in changes)
        {
            var unit = units[target];
            if (!unit.IsAlive) continue;
            switch (kind)
            {
                case Kind.SetReeling: unit.Set(new Reeling(target)); break;
                case Kind.RemoveReeling: unit.Remove<Reeling>(); break;
                case Kind.SetMarked: unit.Set(new Marked(target)); break;
                case Kind.RemoveMarked: unit.Remove<Marked>(); break;
                case Kind.SetShield: unit.Set(new Shield(target)); break;
                case Kind.RemoveShield: unit.Remove<Shield>(); break;
                case Kind.Destroy: unit.Destroy(); break;
            }
        }
    }

    private struct Visit(Entity[] units, Change[][] script, List<int> seen) : IForEachEntity<Unit>
    {
        public static int WriteMask => 0;

        public void Execute(Entity entity, ref Unit unit)
        {
            seen.Add(unit.Number);
            Apply(units, script[unit.Number]);
        }
    }

    private struct VisitReeling(Entity[] units, Change[][] script, List<int> seen) : IForEachEntity<Unit, Reeling>
    {
        public static int WriteMask => 0;

        public void Execute(Entity entity, ref Unit unit, ref Reeling reeling)
        {
            seen.Add(unit.Number);
            Assert.That(reeling.Ticks, Is.EqualTo(unit.Number), "the row's own value");
            Apply(units, script[unit.Number]);
        }
    }

    /// <summary>One table with every column, then each unit left with some of the components.</summary>
    private static Entity[] Fill(World world, Random random, int percent)
    {
        var units = new Entity[Units];
        for (int i = 0; i < Units; i++) units[i] = world.CreateEntity(new Unit(i), new Reeling(i), new Marked(i), new Shield(i));
        foreach (var unit in units)
        {
            if (random.Next(100) >= percent) unit.Remove<Reeling>();
            if (random.Next(100) >= percent) unit.Remove<Marked>();
            if (random.Next(100) >= percent) unit.Remove<Shield>();
        }

        return units;
    }

    /// <summary>The rule, row by row: a unit runs when it is alive and passes at its turn.</summary>
    private static List<int> Expected(int seed, int percent, bool destroy, Func<Entity, bool> passes, out string after)
    {
        using var world = new World();
        var random = new Random(seed);
        var units = Fill(world, random, percent);
        var script = Script(random, destroy);
        var seen = new List<int>();
        for (int i = 0; i < Units; i++)
        {
            if (!units[i].IsAlive || !passes(units[i])) continue;
            seen.Add(i);
            Apply(units, script[i]);
        }

        after = State(units);
        return seen;
    }

    private static string State(Entity[] units) => string.Join(' ', Array.ConvertAll(units, u =>
        !u.IsAlive ? "-" : $"{(u.Has<Reeling>() ? 'R' : '.')}{(u.Has<Marked>() ? 'M' : '.')}{(u.Has<Shield>() ? 'S' : '.')}"));

    private static void Check(int seed, int percent, bool destroy, Func<Entity, bool> passes, Action<World, Entity[], Change[][], List<int>> pass, string form)
    {
        var expected = Expected(seed, percent, destroy, passes, out string after);
        using var world = new World();
        var random = new Random(seed);
        var units = Fill(world, random, percent);
        var script = Script(random, destroy);
        var seen = new List<int>();
        pass(world, units, script, seen);
        Assert.That(seen, Is.EqualTo(expected), $"{form}, seed {seed}, {percent} %: the units visited");
        Assert.That(State(units), Is.EqualTo(after), $"{form}, seed {seed}, {percent} %: the components after it");
    }

    [Test]
    public void APassSeesEveryChangeOfTheRowsAhead([Values(0, 5, 50, 95, 100)] int percent, [Values] bool destroy)
    {
        for (int seed = 0; seed < 40; seed++)
        {
            Check(seed, percent, destroy, _ => true, static (world, units, script, seen) =>
            {
                var job = new Visit(units, script, seen);
                world.ForEachEntity<Unit, Visit>(ref job);
            }, "every unit");
            Check(seed, percent, destroy, u => !u.Has<Reeling>(), static (world, units, script, seen) =>
            {
                var job = new Visit(units, script, seen);
                world.ForEachEntity<Unit, Visit>(ref job, QueryFilter.Create().Without<Reeling>());
            }, "without a state");
            Check(seed, percent, destroy, u => u.Has<Reeling>(), static (world, units, script, seen) =>
            {
                var job = new VisitReeling(units, script, seen);
                world.ForEachEntity<Unit, Reeling, VisitReeling>(ref job);
            }, "with a state");
            Check(seed, percent, destroy, u => u.Has<Shield>() && !u.Has<Marked>(), static (world, units, script, seen) =>
            {
                foreach (var unit in world.Query<Unit>(QueryFilter.Create().With<Shield>().Without<Marked>()))
                {
                    int number = unit.Component1.Number;
                    seen.Add(number);
                    Apply(units, script[number]);
                }
            }, "a query");
            Check(seed, percent, destroy, _ => true, static (world, units, script, seen) =>
            {
                foreach (var unit in world.Read<Unit>())
                {
                    int number = unit.Component1.Number;
                    seen.Add(number);
                    Apply(units, script[number]);
                }
            }, "a read of every unit");
        }
    }

    [Test]
    public void AChangeOfTheVisitedUnitInANestedPassKeepsTheOuterOne()
    {
        using var world = new World();
        var units = Fill(world, new Random(1), 100);
        int visits = 0;
        foreach (var unit in world.Query<Unit>(QueryFilter.Create().With<Reeling>()))
        {
            visits++;
            int number = unit.Component1.Number;
            // The nested pass changes the visited unit last, another one before it: the outer pass must see both.
            foreach (var other in world.Query<Unit>(QueryFilter.Create().With<Reeling>()))
                if (other.Component1.Number == number + 1) other.Entity.Remove<Reeling>();
            units[number].Remove<Reeling>();
        }

        Assert.That(visits, Is.EqualTo(Units / 2));
    }

    /// <summary>Wears shields down and takes them off: a written optional component beside structural changes.</summary>
    [EcsSystem]
    public ref struct Wearing
    {
        [ForEach(SimdMode = SimdMode.Off)]
        static void Wear(ref Unit unit, Maybe<Shield> shield, Entity entity)
        {
            bool has = shield.HasValue;
            unit.Number += has ? 1000 : 0;
            if (has && --shield.Value.Left == 0) entity.Remove<Shield>();
            else if (!has && unit.Number % 2 == 0) entity.Set(new Marked(unit.Number));
        }
    }

    [Test]
    public void AnOptionalComponentIsWrittenByAPassThatChangesStructure()
    {
        using var world = new World();
        world.AddSystem<Wearing>();
        var units = new Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = world.CreateEntity(new Unit(i));
            if (i % 3 != 0) units[i].Set(new Shield(i % 3)); // 1 or 2 left
        }

        for (int update = 1; update <= 3; update++)
        {
            ulong before = world.ChangeTick;
            world.Update();
            for (int i = 0; i < Units; i++)
            {
                int had = i % 3;
                Assert.That(units[i].TryGet<Shield>(out var shield) ? shield.Left : 0, Is.EqualTo(Math.Max(0, had - update)), $"shield {i}, update {update}");
                Assert.That(units[i].Read<Unit>().Number, Is.EqualTo(i + 1000 * Math.Min(had, update)), $"unit {i}, update {update}");
                Assert.That(units[i].Has<Marked>(), Is.EqualTo(update > had && i % 2 == 0), $"mark {i}, update {update}");
            }

            // Every shield left was written, so stamped.
            Assert.That(world.Count<Shield>(QueryFilter.Create().Changed<Shield>(before)), Is.EqualTo(units.Count(u => u.Has<Shield>())));
        }
    }
}
