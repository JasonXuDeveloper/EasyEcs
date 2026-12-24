using System;
using System.Runtime.InteropServices;
using NUnit.Framework;

#pragma warning disable EECS092 // cleared in RecordLoopTests.Records<T>, of any T

namespace EasyEcs.UnitTest;

public record struct EmitGrit(int Value) : IComponent;
public record struct EmitAim(EntityId Target, float Weight) : IComponent;
public record struct EmitPurse(long Coins, double Rate) : IComponent;

public record struct Score1(int Value);
public record struct Who1(EntityId Id);
public record struct Pair2(int Value, float Half);
public record struct Blow3(EntityId Target, int Amount);
public record struct Self3(int Amount, EntityId Id);
public record struct Link4(EntityId From, EntityId To);
public record struct Nested4(Pair2 First, Pair2 Second);
public record struct Coins1(long Value);
public record struct Who8(EntityId Id);
public record struct Coins2(long Value, double Rate);
public record struct Coins3(long Value, double Rate, ulong Twice);
public record struct Coins4(Coins2 First, Coins2 Second);

/// <summary>The rows <see cref="RecordRules"/> emits for: those with a value below it.</summary>
public record struct Below(int Value) : ISingletonComponent;

/// <summary>
/// Methods that emit a record per row a condition passes, one per record layout a vector loop writes: one to four lanes of
/// 4 or 8 bytes, the entity's id, nested structs. Each has a twin in <see cref="RecordRows"/> that runs one row at a time.
/// </summary>
public static class RecordRules
{
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Score(in EmitGrit v, in Below below, Emit<Score1> emit) { if (v.Value < below.Value) emit.Add(new Score1(v.Value)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Who(Entity e, in EmitGrit v, in Below below, Emit<Who1> emit) { if (v.Value < below.Value) emit.Add(new Who1(e.Id)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Pair(in EmitGrit v, in Below below, Emit<Pair2> emit) { if (v.Value < below.Value) emit.Add(new Pair2 { Half = v.Value * 0.5f, Value = v.Value }); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Blow(in EmitGrit v, in EmitAim mark, in Below below, Emit<Blow3> emit) { if (v.Value < below.Value) emit.Add(new Blow3(mark.Target, v.Value)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Self(Entity e, in EmitGrit v, in Below below, Emit<Self3> emit) { if (v.Value < below.Value) emit.Add(new Self3(v.Value * 3, e)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Link(Entity e, in EmitGrit v, in EmitAim mark, in Below below, Emit<Link4> emit) { if (v.Value < below.Value) emit.Add(new Link4(e.Id, mark.Target)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Nested(in EmitGrit v, in EmitAim mark, in Below below, Emit<Nested4> emit)
    {
        if (v.Value < below.Value) emit.Add(new Nested4(new Pair2(v.Value, mark.Weight), new Pair2(-v.Value, 1f)));
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Coins(in EmitPurse p, in Below below, Emit<Coins1> emit) { if (p.Coins < below.Value) emit.Add(new Coins1(p.Coins)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Rich(Entity e, in EmitPurse p, in Below below, Emit<Who8> emit) { if (p.Coins < below.Value) emit.Add(new Who8(e.Id)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Two(in EmitPurse p, in Below below, Emit<Coins2> emit) { if (p.Coins < below.Value) emit.Add(new Coins2(p.Coins, p.Rate)); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Three(in EmitPurse p, in Below below, Emit<Coins3> emit) { if (p.Coins < below.Value) emit.Add(new Coins3(p.Coins, p.Rate, (ulong)(p.Coins * 2))); }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Four(in EmitPurse p, in Below below, Emit<Coins4> emit)
    {
        if (p.Coins < below.Value) emit.Add(new Coins4(new Coins2(p.Coins, p.Rate), new Coins2(1, p.Rate * 2)));
    }

    [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
    public static void BlowParallel(in EmitGrit v, in EmitAim mark, in Below below, Emit<Blow3> emit) { if (v.Value < below.Value) emit.Add(new Blow3(mark.Target, v.Value)); }

    [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
    public static void SelfParallel(Entity e, in EmitGrit v, in Below below, Emit<Self3> emit) { if (v.Value < below.Value) emit.Add(new Self3(v.Value * 3, e)); }
}

/// <summary>The methods of <see cref="RecordRules"/>, one row at a time.</summary>
public static class RecordRows
{
    [ForEach(SimdMode = SimdMode.Off)]
    public static void Score(in EmitGrit v, in Below below, Emit<Score1> emit) { if (v.Value < below.Value) emit.Add(new Score1(v.Value)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Who(Entity e, in EmitGrit v, in Below below, Emit<Who1> emit) { if (v.Value < below.Value) emit.Add(new Who1(e.Id)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Pair(in EmitGrit v, in Below below, Emit<Pair2> emit) { if (v.Value < below.Value) emit.Add(new Pair2 { Half = v.Value * 0.5f, Value = v.Value }); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Blow(in EmitGrit v, in EmitAim mark, in Below below, Emit<Blow3> emit) { if (v.Value < below.Value) emit.Add(new Blow3(mark.Target, v.Value)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Self(Entity e, in EmitGrit v, in Below below, Emit<Self3> emit) { if (v.Value < below.Value) emit.Add(new Self3(v.Value * 3, e)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Link(Entity e, in EmitGrit v, in EmitAim mark, in Below below, Emit<Link4> emit) { if (v.Value < below.Value) emit.Add(new Link4(e.Id, mark.Target)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Nested(in EmitGrit v, in EmitAim mark, in Below below, Emit<Nested4> emit)
    {
        if (v.Value < below.Value) emit.Add(new Nested4(new Pair2(v.Value, mark.Weight), new Pair2(-v.Value, 1f)));
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Coins(in EmitPurse p, in Below below, Emit<Coins1> emit) { if (p.Coins < below.Value) emit.Add(new Coins1(p.Coins)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Rich(Entity e, in EmitPurse p, in Below below, Emit<Who8> emit) { if (p.Coins < below.Value) emit.Add(new Who8(e.Id)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Two(in EmitPurse p, in Below below, Emit<Coins2> emit) { if (p.Coins < below.Value) emit.Add(new Coins2(p.Coins, p.Rate)); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Three(in EmitPurse p, in Below below, Emit<Coins3> emit) { if (p.Coins < below.Value) emit.Add(new Coins3(p.Coins, p.Rate, (ulong)(p.Coins * 2))); }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void Four(in EmitPurse p, in Below below, Emit<Coins4> emit)
    {
        if (p.Coins < below.Value) emit.Add(new Coins4(new Coins2(p.Coins, p.Rate), new Coins2(1, p.Rate * 2)));
    }
}

[TestFixture]
public class RecordLoopTests
{
    private static World Worlds(int rows, bool holes)
    {
        var world = new World();
        world.AddSingleton<Below>();
        var random = new Random(rows);
        world.Reserve<EmitGrit, EmitAim, EmitPurse>(rows);
        for (int i = 0; i < rows; i++)
        {
            var e = world.CreateEntity(new EmitGrit(random.Next(100)), new EmitAim(new EntityId(i, i * 7 + 1), i * 0.25f), new EmitPurse(random.Next(100), i * 0.5));
            if (holes && i % 7 == 3) e.Disable<EmitGrit>(); // presence bits: the walk takes masked words
            if (holes && i % 5 == 1) e.Disable<EmitPurse>();
        }
        return world;
    }

    private static byte[] Records<T>(World world) where T : unmanaged
    {
        ref var items = ref world.GetSingleton<Emitted<T>>().Items;
        var bytes = MemoryMarshal.AsBytes(items.AsReadOnlySpan()).ToArray();
        items.Clear();
        return bytes;
    }

    private static void Same<T>(World world, Action<World> vector, Action<World> rows) where T : unmanaged
    {
        rows(world);
        var expected = Records<T>(world);
        vector(world);
        Assert.That(Records<T>(world), Is.EqualTo(expected), typeof(T).Name);
        // Again behind records already there, so the first vector does not write at the list's start.
        rows(world);
        rows(world);
        expected = Records<T>(world);
        rows(world);
        vector(world);
        Assert.That(Records<T>(world), Is.EqualTo(expected), typeof(T).Name + " appended");
    }

    /// <summary>
    /// Every layout, over run lengths around every vector width and pass rates from none to all: the same records in the
    /// same order as one row at a time, from lists that grow in the middle of a vector.
    /// </summary>
    [Test]
    public void EmitsWhatTheRowsEmit([Values(1, 3, 7, 8, 15, 16, 17, 31, 33, 63, 64, 65, 100, 700)] int rows, [Values(0, 1, 10, 50, 100)] int below, [Values] bool holes)
    {
        using var world = Worlds(rows, holes);
        world.GetSingleton<Below>().Value = below;
        Same<Score1>(world, RecordRules.Score, RecordRows.Score);
        Same<Who1>(world, RecordRules.Who, RecordRows.Who);
        Same<Pair2>(world, RecordRules.Pair, RecordRows.Pair);
        Same<Blow3>(world, RecordRules.Blow, RecordRows.Blow);
        Same<Self3>(world, RecordRules.Self, RecordRows.Self);
        Same<Link4>(world, RecordRules.Link, RecordRows.Link);
        Same<Nested4>(world, RecordRules.Nested, RecordRows.Nested);
        Same<Coins1>(world, RecordRules.Coins, RecordRows.Coins);
        Same<Who8>(world, RecordRules.Rich, RecordRows.Rich);
        Same<Coins2>(world, RecordRules.Two, RecordRows.Two);
        Same<Coins3>(world, RecordRules.Three, RecordRows.Three);
        Same<Coins4>(world, RecordRules.Four, RecordRows.Four);
    }

    /// <summary>A parallel pass: each chunk's records in row order, the chunks in chunk order.</summary>
    [Test]
    public void EmitsInParallelWhatTheRowsEmit([Values(100, 5_000, 50_000)] int rows, [Values(1, 50, 100)] int below, [Values] bool holes)
    {
        using var world = Worlds(rows, holes);
        world.GetSingleton<Below>().Value = below;
        Same<Blow3>(world, RecordRules.BlowParallel, RecordRows.Blow);
        Same<Self3>(world, RecordRules.SelfParallel, RecordRows.Self);
    }

    [Test]
    public void AllocatesNothingOnceTheListHasItsLength()
    {
        using var world = Worlds(2_000, false);
        world.GetSingleton<Below>().Value = 50;
        void Pass()
        {
            RecordRules.Blow(world);
            RecordRules.Link(world);
            RecordRules.Three(world);
            world.GetSingleton<Emitted<Blow3>>().Items.Clear();
            world.GetSingleton<Emitted<Link4>>().Items.Clear();
            world.GetSingleton<Emitted<Coins3>>().Items.Clear();
        }
        for (int i = 0; i < 50; i++) Pass();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) Pass();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}
