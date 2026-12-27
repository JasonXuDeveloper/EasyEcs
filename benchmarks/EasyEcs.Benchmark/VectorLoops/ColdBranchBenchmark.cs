using System;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Methods with statements under a condition that no vector loop translates (cold branches), over rows of which
/// <see cref="Taking"/> in a thousand take them at random: what the vector loop gains where the branch is rare and costs
/// where it is not, against the same method row by row (<c>*ByRow</c>, SimdMode.Off). A vector with such a row is
/// computed for nothing and its rows run the method; where such vectors are frequent, more rows go to it untried (ColdRows).
/// <c>Fallen</c> reads the entity, <c>Enter</c> writes the singleton its condition reads after an early return,
/// <c>Batch</c> is a batch method's loop over elements that reads the entity. The condition reads what no method writes,
/// so every pass meets the same rows; 1,000,000 are past what a branch predictor learns (it learned part of 100,000, more of
/// them in the shorter loop). Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser, IsaColumn]
public class ColdBranchBenchmark
{
    [Params(1_000_000)] public int Rows;

    [Params(0, 1, 10, 100, 500)] public int Taking;

    /// <summary>One row in ten, at random, without the component: the loops run words of rows of which some pass, a batch method short runs.</summary>
    [Params(false, true)] public bool Holes;

    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Rows });
        _world.Reserve<Vigor>(Rows);
        _world.GetOrAddSingleton<Losses>();
        var random = new Random(34);
        for (int i = 0; i < Rows; i++)
        {
            var entity = _world.CreateEntity(new Vigor { Value = random.Next(1000) < Taking ? 0 : random.Next(2, 100) });
            if (random.Next(10) == 0 && Holes) entity.Remove<Vigor>();
        }

        for (int i = 0; i < 10; i++)
        {
            Fallen();
            FallenByRow();
            Enter();
            EnterByRow();
            Batch();
            BatchByRow();
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark] public void Fallen() => ColdBranches.Fallen(_world);
    [Benchmark] public void FallenByRow() => ColdBranches.FallenByRow(_world);
    [Benchmark] public void Enter() => ColdBranches.Enter(_world);
    [Benchmark] public void EnterByRow() => ColdBranches.EnterByRow(_world);
    [Benchmark] public void Batch() => ColdBranches.Batch(_world);
    [Benchmark] public void BatchByRow() => ColdBranches.BatchByRow(_world);

    public struct Vigor : IComponent { public int Value; }
    public struct Losses : ISingletonComponent { public long Value; }

    public static class ColdBranches
    {
#pragma warning disable EECS086 // the write of a singleton under the rare condition is what is measured
        [ForEach]
        internal static void Fallen(Entity entity, in Vigor vigor, ref Losses losses)
        {
            if (vigor.Value <= 0) losses.Value += entity.Id.Index;
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void FallenByRow(Entity entity, in Vigor vigor, ref Losses losses) => Fallen(entity, in vigor, ref losses);

        [ForEach]
        internal static void Enter(in Vigor vigor, ref Losses losses)
        {
            if (vigor.Value > (int)(losses.Value & 1)) return;
            losses.Value += 2;
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void EnterByRow(in Vigor vigor, ref Losses losses) => Enter(in vigor, ref losses);

        [ForEach]
        internal static void Batch(EntitySpan entities, ReadOnlySpan<Vigor> vigor, ref Losses losses)
        {
            for (int i = 0; i < vigor.Length; i++)
                if (vigor[i].Value <= 0) losses.Value += entities[i].Id.Index;
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void BatchByRow(EntitySpan entities, ReadOnlySpan<Vigor> vigor, ref Losses losses) => Batch(entities, vigor, ref losses);
#pragma warning restore EECS086
    }
}
