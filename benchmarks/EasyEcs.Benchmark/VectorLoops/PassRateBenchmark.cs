using System;
using System.Numerics;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Methods whose every write is under their last <c>if</c>, over rows of which <see cref="Passing"/> in a thousand pass it
/// at random: what a vector loop's test for a vector that writes nothing gains and costs by the pass rate
/// (lane-kernel.md, "Shape 34"; 10 to 100 in a thousand are the middling rates, a vector as likely to pass as not).
/// <c>Cure</c> is the lane kernel's step (one field per component, one comparison), <c>Guard</c> the emitted loops' (a
/// component of two fields under two comparisons), <c>Take</c> the same writing a <c>Vector4</c> (four lanes a row, where
/// the vector left out is more work), <c>Differ</c> a <c>Vector4</c>'s inequality, <c>Follow</c> the same writing four lanes; the <c>*Holes</c> over a world where every
/// third row lacks the spot and the sent value (masked words). The condition reads what no method writes, so every pass
/// meets the same rows; 100,000 rows are past what a branch predictor learns. Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser, IsaColumn]
public class PassRateBenchmark
{
    [Params(10_000, 100_000)] public int Rows;

    [Params(1, 10, 100, 500)] public int Passing;

    private World _world, _holes;

    [GlobalSetup]
    public void Setup()
    {
        _world = Populate(false);
        _holes = Populate(true);
        for (int i = 0; i < 10; i++)
        {
            Cure();
            Guard();
            GuardHoles();
            Take();
            TakeHoles();
            Differ();
            DifferHoles();
            Follow();
        }
    }

    private World Populate(bool holes)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = Rows });
        world.Reserve<Vigor, Dose, Spot, Hits, Aim, AimSent, Stale, Held>(Rows);
        var random = new Random(34);
        for (int i = 0; i < Rows; i++)
        {
            bool passes = random.Next(1000) < Passing;
            var aim = new Vector4(random.Next(4), 1, 2, 3);
            var entity = world.CreateEntity(new Vigor { Value = 100 }, new Dose { Value = passes ? random.Next(1, 5) : -random.Next(5) },
                new Spot { X = passes ? 901 : random.Next(900), Y = random.Next(901, 1000) }, new Hits(), new Aim { Value = aim },
                new AimSent { Value = passes ? aim + Vector4.One : aim }, new Stale(), new Held());
            if (!holes || i % 3 != 0) continue;
            entity.Remove<Spot>();
            entity.Remove<AimSent>();
        }

        return world;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world.Dispose();
        _holes.Dispose();
    }

    [Benchmark] public void Cure() => PassRates.Cure(_world);
    [Benchmark] public void Guard() => PassRates.Guard(_world);
    [Benchmark] public void GuardHoles() => PassRates.Guard(_holes);
    [Benchmark] public void Take() => PassRates.Take(_world);
    [Benchmark] public void TakeHoles() => PassRates.Take(_holes);
    [Benchmark] public void Differ() => PassRates.Differ(_world);
    [Benchmark] public void DifferHoles() => PassRates.Differ(_holes);
    [Benchmark] public void Follow() => PassRates.Follow(_world);

    public struct Vigor : IComponent { public int Value; }
    public struct Dose : IComponent { public int Value; }
    public struct Spot : IComponent { public float X, Y; }
    public struct Hits : IComponent { public int Value; }
    public struct Aim : IComponent { public Vector4 Value; }
    public struct AimSent : IComponent { public Vector4 Value; }
    public struct Stale : IComponent { public int Value; }
    public struct Held : IComponent { public Vector4 Value; }
}

public static class PassRates
{
    [ForEach]
    public static void Cure(ref PassRateBenchmark.Vigor vigor, in PassRateBenchmark.Dose dose)
    {
        if (dose.Value > 0) vigor.Value += dose.Value;
    }

    [ForEach]
    public static void Guard(ref PassRateBenchmark.Hits hits, in PassRateBenchmark.Spot spot)
    {
        if (spot.X > 900 && spot.Y > 900) hits.Value++;
    }

    [ForEach]
    public static void Take(ref PassRateBenchmark.Held held, in PassRateBenchmark.Aim aim, in PassRateBenchmark.Spot spot)
    {
        if (spot.X > 900 && spot.Y > 900) held.Value = aim.Value;
    }

    [ForEach]
    public static void Differ(ref PassRateBenchmark.Stale stale, in PassRateBenchmark.Aim aim, in PassRateBenchmark.AimSent sent)
    {
        if (aim.Value != sent.Value) stale.Value++;
    }

    [ForEach]
    public static void Follow(ref PassRateBenchmark.Held held, in PassRateBenchmark.Aim aim, in PassRateBenchmark.AimSent sent)
    {
        if (aim.Value != sent.Value) held.Value = aim.Value;
    }
}
