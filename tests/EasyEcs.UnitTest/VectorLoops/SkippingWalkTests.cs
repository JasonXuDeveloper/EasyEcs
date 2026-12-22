using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>What decides whether a row passes (each method's condition reads one of its fields' components).</summary>
public struct SkipKey : IComponent { public int Value; }
public struct SkipWeight : IComponent { public float Value; }
public struct SkipLevel : IComponent { public int Value; }

public struct SkipCount : IComponent { public int Value; }
public struct SkipSeen : IComponent, ITracked { public int Value; }
public struct SkipSpin : IComponent { public Vector4 Value; }
public struct SkipGoal : IComponent { public Vector4 Value; }
public struct SkipHeard : IComponent { public int Value; }
public struct SkipSpot : IComponent { public float X, Y; }
public struct SkipHits : IComponent { public int Value; }
public struct SkipHeld : IComponent { public Vector4 Value; }
public struct SkipSent : IComponent { public Vector4 Value; }
public struct SkipStale : IComponent { public int Value; }

/// <summary>
/// Writes under one comparison, whose long runs tune themselves (LaneKernel.RunSkipping, lane-kernel.md "Shape 34"): an
/// int &gt; against a literal, an int &lt; into a tracked component, a float != of a row's value (a NaN passes), an int
/// ==, a row's weight over the four lanes of its value, a parallel pass; two comparisons of a component of two fields, on
/// the emitted loops, and the same writing four lanes, whose masked words test every vector;
/// a Vector4 != another, whose long runs below AVX-512 compare the rows as they lie (Code.RowTest).
/// </summary>
[EcsSystem]
public ref struct SkippingSystem
{
    [ForEach] static void More(ref SkipCount count, in SkipKey key) { if (key.Value > 0) count.Value += key.Value; }
#pragma warning disable EECS053 // the stamp of every row visited, whether or not it passes, is what the test compares
    [ForEach] static void Less(ref SkipSeen seen, in SkipLevel level) { if (level.Value < 0) seen.Value = level.Value; }
#pragma warning restore EECS053
    [ForEach] static void Differs(ref SkipHeard heard, in SkipKey key) { if (heard.Value != key.Value) heard.Value = key.Value; }
    [ForEach] static void Same(ref SkipCount count, in SkipLevel level) { if (level.Value == -1) count.Value -= 7; }
    [ForEach] static void Turn(ref SkipSpin spin, in SkipGoal goal, in SkipWeight weight) { if (weight.Value > 0.5f) spin.Value = goal.Value; }
    [ForEach(Parallel = true)] static void Rise(ref SkipCount count, in SkipKey key) { if (key.Value >= 1) count.Value++; }
    [ForEach] static void Guard(ref SkipHits hits, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) hits.Value++; }
    [ForEach] static void Differ(ref SkipStale stale, in SkipGoal goal, in SkipSent sent) { if (goal.Value != sent.Value) stale.Value++; }
    [ForEach] static void Take(ref SkipHeld held, in SkipGoal goal, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) held.Value = held.Value + goal.Value; }
    [ForEach(Parallel = true)] static void TakeParallel(ref SkipHeld held, in SkipGoal goal, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) held.Value = held.Value - goal.Value * 3; }
    [ForEach(Parallel = true)] static void GuardParallel(ref SkipHits hits, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) hits.Value += 3; }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct SkippingRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void More(ref SkipCount count, in SkipKey key) { if (key.Value > 0) count.Value += key.Value; }
#pragma warning disable EECS053
    [ForEach(SimdMode = SimdMode.Off)] static void Less(ref SkipSeen seen, in SkipLevel level) { if (level.Value < 0) seen.Value = level.Value; }
#pragma warning restore EECS053
    [ForEach(SimdMode = SimdMode.Off)] static void Differs(ref SkipHeard heard, in SkipKey key) { if (heard.Value != key.Value) heard.Value = key.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Same(ref SkipCount count, in SkipLevel level) { if (level.Value == -1) count.Value -= 7; }
    [ForEach(SimdMode = SimdMode.Off)] static void Turn(ref SkipSpin spin, in SkipGoal goal, in SkipWeight weight) { if (weight.Value > 0.5f) spin.Value = goal.Value; }
    [ForEach(Parallel = true, SimdMode = SimdMode.Off)] static void Rise(ref SkipCount count, in SkipKey key) { if (key.Value >= 1) count.Value++; }
    [ForEach(SimdMode = SimdMode.Off)] static void Guard(ref SkipHits hits, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) hits.Value++; }
    [ForEach(SimdMode = SimdMode.Off)] static void Differ(ref SkipStale stale, in SkipGoal goal, in SkipSent sent) { if (goal.Value != sent.Value) stale.Value++; }
    [ForEach(SimdMode = SimdMode.Off)] static void Take(ref SkipHeld held, in SkipGoal goal, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) held.Value = held.Value + goal.Value; }
    [ForEach(Parallel = true, SimdMode = SimdMode.Off)] static void TakeParallel(ref SkipHeld held, in SkipGoal goal, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) held.Value = held.Value - goal.Value * 3; }
    [ForEach(Parallel = true, SimdMode = SimdMode.Off)] static void GuardParallel(ref SkipHits hits, in SkipSpot spot) { if (spot.X > 1 && spot.Y > 2) hits.Value += 3; }
}

/// <summary>Rows whose tracked component changed since the last update, counted: the stamps either system left.</summary>
[EcsSystem]
public ref struct SkippingStamps
{
    [ForEach, Changed<SkipSeen>] static void Count(in SkipSeen seen, ref SkipHeard heard) => heard.Value += seen.Value + 1;
}

[TestFixture]
public class SkippingWalkTests
{
    // Runs on both sides of where a run starts to test (1,024 vectors of 4, 8 or 16 rows; of a value of four lanes, a
    // quarter of the rows), with tails of every width.
    private static readonly int[] Counts = [1_000, 4_095, 4_100, 8_207, 16_383, 16_384, 40_013];

    /// <summary>Whether row <c>i</c> of <c>n</c> passes, by pattern.</summary>
    private static readonly (string Name, Func<Random, int, int, bool> Passes)[] Patterns =
    [
        ("none", (_, _, _) => false),
        ("all", (_, _, _) => true),
        ("half at random", (r, _, _) => r.Next(2) == 0),
        ("one in 30 at random", (r, _, _) => r.Next(30) == 0),
        ("one in 1,000 at random", (r, _, _) => r.Next(1000) == 0),
        ("the first alone", (_, i, _) => i == 0),
        ("the last alone", (_, i, n) => i == n - 1),
        // around the ends of blocks of 64 to 1,024 vectors of 1 (a value of four lanes) to 16 rows
        ("bursts across blocks", (_, i, _) => (i + 5) % 1024 < 10),
        ("long bursts", (_, i, _) => i / 3000 % 2 == 1),
    ];

    private static IEnumerable<TestCaseData> Cases() =>
        from pattern in Patterns from count in Counts select new TestCaseData(pattern.Name, count);

    private static World Make(string pattern, int count, int threads, bool holes)
    {
        var passes = Patterns.Single(p => p.Name == pattern).Passes;
        var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
        var random = new Random(count);
        world.Reserve<SkipKey, SkipWeight, SkipLevel, SkipCount, SkipSeen, SkipSpin, SkipGoal, SkipHeard>(count);
        for (int i = 0; i < count; i++)
        {
            bool pass = passes(random, i, count);
            int key = pass ? random.Next(1, 9) : -random.Next(9);
            var e = world.CreateEntity(new SkipKey { Value = key }, new SkipWeight { Value = pass ? 0.75f : random.Next(4) == 0 ? float.NaN : 0.5f },
                new SkipLevel { Value = pass ? -random.Next(1, 3) : random.Next(9) }, new SkipCount(), new SkipSeen(),
                new SkipSpin { Value = new Vector4(i, 1, 2, 3) }, new SkipGoal { Value = new Vector4(-i, 4, 5, 6) },
                new SkipHeard { Value = pass ? key + 1 : key }, new SkipHits());
            // with holes, every word of the rows with a spot is masked
            if (!holes || i % 3 != 0) e.Set(new SkipSpot { X = pass || i % 2 == 0 ? 5 : 1, Y = pass || i % 2 != 0 ? 5 : float.NaN });
            e.Set(new SkipHeld { Value = new Vector4(i, -i, 1, 0) });
            e.Set(new SkipSent { Value = new Vector4(-i, 4, 5, pass ? 7 : 6) });
            if (!holes || i % 3 != 1) e.Set(new SkipStale());
            if (holes && i % 700 == 3) e.Remove<SkipKey>();
        }

        return world;
    }

    private static List<(int, int, Vector4, int, int, Vector4, int)> Rows(World world)
    {
        var rows = new List<(int, int, Vector4, int, int, Vector4, int)>();
        foreach (var e in world.Entities) rows.Add((e.Read<SkipCount>().Value, e.Read<SkipSeen>().Value, e.Read<SkipSpin>().Value, e.Read<SkipHeard>().Value, e.Read<SkipHits>().Value, e.Read<SkipHeld>().Value, e.Has<SkipStale>() ? e.Read<SkipStale>().Value : -1));
        return rows;
    }

    [Test]
    public void EveryMethodTakesAVectorLoop()
    {
        using var world = new World();
        world.AddSystem<SkippingSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(11));
        Assert.That(loops[..6], Has.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128"));
        Assert.That(loops[6..], Has.All.Contain("vector").And.None.Contain("lane kernel"));
    }

    [TestCaseSource(nameof(Cases))]
    public void ALongRunWritesWhatTheMethodWrites(string pattern, int count)
    {
        foreach (int threads in new[] { 1, 4 })
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(pattern, count, threads, holes), scalar = Make(pattern, count, threads, holes);
            vector.AddSystem<SkippingSystem>();
            scalar.AddSystem<SkippingRows>();
            vector.AddSystem<SkippingStamps>(); // the change ticks each left, read by the next system
            scalar.AddSystem<SkippingStamps>();
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Rows(vector).SequenceEqual(Rows(scalar)), $"{pattern}, {count} rows, {threads} threads, holes {holes}, round {round}");
            }
        }
    }

    [Test]
    public void ALongRunAllocatesNothing([Values("half at random", "one in 1,000 at random")] string pattern, [Values(1, 4)] int threads, [Values] bool holes)
    {
        using var world = Make(pattern, 40_013, threads, holes);
        world.AddSystem<SkippingSystem>();
        Assert.That(Allocations.Steady(world.Update, 50, 10), Is.Zero);
    }

    // A block after enough skipped vectors starts small; blocks grow while the tests between them skip little, so a run
    // that passes often tests a few times in all.
    [Test]
    public void BlocksGrowWhileTheTestsSkipLittle()
    {
        nint block = LaneKernel.NextBlock(256, 0);
        Assert.That((int)block, Is.EqualTo(1024));
        Assert.That((int)LaneKernel.NextBlock(block, 63), Is.EqualTo(4096));
        Assert.That((int)LaneKernel.NextBlock(4096, 64), Is.EqualTo(64));
        Assert.That((int)LaneKernel.NextBlock(64, 1), Is.EqualTo(256));
    }
}
