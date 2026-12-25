using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct ChillTimer(int Ticks) : IComponent;
public record struct ChillPace(int Value) : IComponent;
public struct ChillNumb : IComponent;
public partial record struct ChillZone([GroupBy] int Id) : IComponent;
public record struct ChillSeen(EntityId Id);
public record struct ChillRound(int Value) : ISingletonComponent;
public record struct ChillWatched(int Value) : IComponent, ITracked;

/// <summary>Several structural changes in vector loops: the rows marked, and after the pass each given its changes, or the method run on them.</summary>
public static class ChillRules
{
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Move(Entity e, in Stamina v, in ChillZone zone, in ChillRound round)
    {
        int id = Math.Clamp((v.Value + round.Value) >> 5, 0, 3);
        if (zone.Id != id) e.SetChillZone(id); // a value per row, which moves the row to its group's table
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Roll(Entity e, in Stamina v, in ChillRound round)
    {
        int roll = (v.Value * 7 + round.Value) & 31;
        if (roll < 3) e.SetAegis(roll);
        else if (roll < 6)
        {
            e.Remove<Aegis>();
            e.SetChillNumb();
        }
    }

    [ForEach(SimdMode = SimdMode.Require), Without<ChillTimer>]
    public static void Freeze(Entity e, in Stamina v, in ChillRound round)
    {
        if (((v.Value + round.Value) & 7) != 3) return;
        e.SetChillTimer((round.Value & 1) + 1);
        e.DisableChillPace();
        e.SetChillNumb();
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Thaw(Entity e, ref ChillTimer timer, Emit<ChillSeen> thawed)
    {
        if (--timer.Ticks > 0) return;
        e.RemoveChillTimer();
        e.EnableChillPace();
        thawed.Add(new ChillSeen(e.Id));
        e.Remove<ChillNumb>();
    }

    [ForEach(SimdMode = SimdMode.Off), With<Stamina>]
    public static void Visit(Entity e, Emit<ChillSeen> seen) => seen.Add(new ChillSeen(e.Id));

    [ForEach(SimdMode = SimdMode.Require), Without<Shoved>]
    public static void Hold(Entity e, ref Stamina v, in Limits limits, int margin)
    {
        if (v.Value >= limits.Low && v.Value <= limits.High) return;
        v.Value = Math.Clamp(v.Value, limits.Low + margin, limits.High - margin); // bounds of the pass: tested once, before it
        e.SetShoved();
        e.DisableChillPace();
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Shield(Entity e, in Stamina v, in Limits limits, int margin)
    {
        if (v.Value > limits.High) e.SetAegis(Math.Clamp(v.Value, limits.Low + margin, limits.High - margin)); // tested by the row that sets it
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Watch(Entity e, in ChillWatched watched)
    {
        if (watched.Value > 40) e.SetAegis(watched.Value); // runs again on the marked rows, which it only reads
    }
}

/// <summary>The methods of <see cref="ChillRules"/>, one row at a time.</summary>
public static class ChillRows
{
    [ForEach(SimdMode = SimdMode.Off)]
    public static void Move(Entity e, in Stamina v, in ChillZone zone, in ChillRound round)
    {
        int id = Math.Clamp((v.Value + round.Value) >> 5, 0, 3);
        if (zone.Id != id) e.SetChillZone(id); // a value per row, which moves the row to its group's table
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Roll(Entity e, in Stamina v, in ChillRound round)
    {
        int roll = (v.Value * 7 + round.Value) & 31;
        if (roll < 3) e.SetAegis(roll);
        else if (roll < 6)
        {
            e.Remove<Aegis>();
            e.SetChillNumb();
        }
    }

    [ForEach(SimdMode = SimdMode.Off), Without<ChillTimer>]
    public static void Freeze(Entity e, in Stamina v, in ChillRound round)
    {
        if (((v.Value + round.Value) & 7) != 3) return;
        e.SetChillTimer((round.Value & 1) + 1);
        e.DisableChillPace();
        e.SetChillNumb();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Thaw(Entity e, ref ChillTimer timer, Emit<ChillSeen> thawed)
    {
        if (--timer.Ticks > 0) return;
        e.RemoveChillTimer();
        e.EnableChillPace();
        thawed.Add(new ChillSeen(e.Id));
        e.Remove<ChillNumb>();
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Shoved>]
    public static void Hold(Entity e, ref Stamina v, in Limits limits, int margin)
    {
        if (v.Value >= limits.Low && v.Value <= limits.High) return;
        v.Value = Math.Clamp(v.Value, limits.Low + margin, limits.High - margin); // bounds of the pass: tested once, before it
        e.SetShoved();
        e.DisableChillPace();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Shield(Entity e, in Stamina v, in Limits limits, int margin)
    {
        if (v.Value > limits.High) e.SetAegis(Math.Clamp(v.Value, limits.Low + margin, limits.High - margin)); // tested by the row that sets it
    }
}

[TestFixture]
public class SeveralChangesTests
{
    private static (World World, Entity[] Entities) Rows(int count)
    {
        var world = new World();
        world.AddSingleton<ChillRound>();
        var random = new Random(count);
        var entities = new Entity[count];
        for (int i = 0; i < count; i++)
        {
            entities[i] = random.Next(3) == 0 ? world.CreateEntity(new Stamina(random.Next(100))) : world.CreateEntity(new Stamina(random.Next(100)), new ChillPace(i));
            entities[i].Set(new ChillZone(random.Next(4)));
            if (random.Next(5) == 0) entities[i].Set(new Aegis(i));
        }
        return (world, entities);
    }

    private static List<EntityId> Drain(World world)
    {
        ref var items = ref world.GetOrAddSingleton<Emitted<ChillSeen>>().Items;
        var ids = new List<EntityId>();
        foreach (ref readonly var seen in items.AsReadOnlySpan()) ids.Add(seen.Id);
        items.Clear();
        return ids;
    }

    /// <summary>The same components, values, records and row order as the method row by row, over many rounds of moves.</summary>
    [Test]
    public void EndsAsTheRowsDo([Values(0, 1, 15, 16, 17, 64, 65, 200, 3_000)] int count)
    {
        var (vector, a) = Rows(count);
        var (scalar, b) = Rows(count);
        using var _ = vector;
        using var __ = scalar;
        for (int round = 0; round < 12; round++)
        {
            vector.GetSingleton<ChillRound>().Value = scalar.GetSingleton<ChillRound>().Value = round;
            ChillRules.Freeze(vector);
            ChillRows.Freeze(scalar);
            ChillRules.Thaw(vector);
            ChillRows.Thaw(scalar);
            ChillRules.Move(vector);
            ChillRows.Move(scalar);
            ChillRules.Roll(vector);
            ChillRows.Roll(scalar);
            Assert.That(Drain(vector), Is.EqualTo(Drain(scalar)), $"records, round {round}");
            ChillRules.Visit(vector);
            ChillRules.Visit(scalar);
            Assert.That(Drain(vector), Is.EqualTo(Drain(scalar)), $"row order, round {round}");
            for (int i = 0; i < count; i++)
            {
                Assert.That((a[i].Has<ChillPace>(), a[i].Has<ChillNumb>(), a[i].Has<Aegis>()), Is.EqualTo((b[i].Has<ChillPace>(), b[i].Has<ChillNumb>(), b[i].Has<Aegis>())));
                Assert.That(a[i].Read<ChillZone>(), Is.EqualTo(b[i].Read<ChillZone>()));
                if (a[i].Has<Aegis>()) Assert.That(a[i].Get<Aegis>(), Is.EqualTo(b[i].Get<Aegis>()));
                bool frozen = a[i].TryGet<ChillTimer>(out var x);
                Assert.That(frozen, Is.EqualTo(b[i].TryGet<ChillTimer>(out var y)));
                if (frozen) Assert.That(x, Is.EqualTo(y));
            }
        }
    }

    /// <summary>Bounds out of order throw at the first row that reaches the clamp: the rows before it changed, those after not.</summary>
    [TestCase(20, 80, false)]
    [TestCase(80, 20, true)]
    [TestCase(-1000, 1000, false)]
    [TestCase(40, 44, true)] // in order without the margin
    public void AClampToBoundsOfThePassEndsAsTheRowsDo(int low, int high, bool throws)
    {
        var (vector, a) = Rows(1_013);
        var (scalar, b) = Rows(1_013);
        using var _ = vector;
        using var __ = scalar;
        vector.SetLimits(low, high);
        scalar.SetLimits(low, high);
        void Both(Action vectorPass, Action scalarPass)
        {
            if (throws)
            {
                Assert.Throws<ArgumentException>(() => vectorPass());
                Assert.Throws<ArgumentException>(() => scalarPass());
            }
            else
            {
                vectorPass();
                scalarPass();
            }
        }
        Both(() => ChillRules.Shield(vector, 3), () => ChillRows.Shield(scalar, 3));
        Both(() => ChillRules.Hold(vector, 3), () => ChillRows.Hold(scalar, 3));
        for (int i = 0; i < a.Length; i++)
        {
            Assert.That((a[i].Read<Stamina>(), a[i].Has<Shoved>(), a[i].Has<ChillPace>(), a[i].Has<Aegis>()),
                Is.EqualTo((b[i].Read<Stamina>(), b[i].Has<Shoved>(), b[i].Has<ChillPace>(), b[i].Has<Aegis>())), $"entity {i}");
            if (a[i].Has<Aegis>()) Assert.That(a[i].Read<Aegis>(), Is.EqualTo(b[i].Read<Aegis>()), $"entity {i}");
        }
    }

    /// <summary>The method runs again on the rows it marked: a tracked component it takes by <c>in</c> stays unwritten.</summary>
    [Test]
    public void RunningAgainOnAMarkedRowWritesNothingItReads()
    {
        using var world = new World();
        for (int i = 0; i < 200; i++) world.CreateEntity(new ChillWatched(i % 50));
        world.Update(); // the next tick: the rows as created are older
        ulong since = world.ChangeTick;
        ChillRules.Watch(world);
        Assert.That(world.Count<Aegis>(), Is.EqualTo(4 * 9));
        Assert.That(world.Count<ChillWatched>(QueryFilter.Create().Changed<ChillWatched>(since)), Is.Zero);
    }

    [Test]
    public void AllocatesNothingOnceWarm()
    {
        var (world, _) = Rows(2_000);
        using var __ = world;
        void Round(int round)
        {
            world.GetSingleton<ChillRound>().Value = round;
            ChillRules.Freeze(world);
            ChillRules.Thaw(world);
            ChillRules.Move(world);
            ChillRules.Roll(world);
            world.GetSingleton<Emitted<ChillSeen>>().Items.Clear();
        }
        for (int i = 0; i < 96; i++) Round(i % 24);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 48; i++) Round(i % 24);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}
