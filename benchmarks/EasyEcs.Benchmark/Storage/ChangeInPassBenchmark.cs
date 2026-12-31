using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// States that come and go, changed by the pass that finds them: one unit in twenty is hit and gets <c>Reeling</c>, then
/// every reeling unit recovers. Row by row, as a method runs whose body keeps it from being a vector loop: each change is
/// one of the visited entity's own components, and the loop goes on where it was.
/// </summary>
[MemoryDiagnoser]
public class ChangeInPassBenchmark
{
    public record struct Vitals(int Value) : IComponent;
    public record struct Reeling(int Ticks) : IComponent;
    public record struct Dazed(int Ticks) : IComponent;

    [Params(100_000)] public int Units;

    private World _world;

    public struct Foreach : ISystemGroup;
    public struct Loops : ISystemGroup;
    public struct Two : ISystemGroup;

    [EcsSystem, UpdateInGroup<Foreach>]
    public ref struct HitOrRecover
    {
        [ForEach(SimdMode = SimdMode.Off), Without<Reeling>]
        private static void Hit(Entity unit, in Vitals vitals)
        {
            if (vitals.Value < 5) unit.SetReeling(3);
        }

        [ForEach(SimdMode = SimdMode.Off)]
        private static void Recover(Entity unit, in Reeling reeling)
        {
            if (reeling.Ticks == 3) unit.RemoveReeling();
        }
    }

    /// <summary>Two changes of one entity in one visit.</summary>
    [EcsSystem, UpdateInGroup<Two>]
    public ref struct HitThenDaze
    {
        [ForEach(SimdMode = SimdMode.Off), Without<Reeling>]
        private static void Hit(Entity unit, in Vitals vitals)
        {
            if (vitals.Value >= 5) return;
            unit.SetReeling(3);
            unit.SetDazed(1);
        }

        [ForEach(SimdMode = SimdMode.Off)]
        private static void Recover(Entity unit, in Reeling reeling)
        {
            if (reeling.Ticks != 3) return;
            unit.RemoveReeling();
            unit.RemoveDazed();
        }
    }

    /// <summary>The same methods as vector loops: the rows marked, their components changed together at the end.</summary>
    [EcsSystem, UpdateInGroup<Loops>]
    public ref struct HitOrRecoverTogether
    {
        [ForEach, Without<Reeling>]
        private static void Hit(Entity unit, in Vitals vitals)
        {
            if (vitals.Value < 5) unit.SetReeling(3);
        }

        [ForEach]
        private static void Recover(Entity unit, in Reeling reeling)
        {
            if (reeling.Ticks == 3) unit.RemoveReeling();
        }
    }

    [GlobalSetup]
    public void Setup()
    {
        _world = new World();
        _world.AddSystem<HitOrRecover>();
        _world.AddSystem<HitOrRecoverTogether>();
        _world.AddSystem<HitThenDaze>();
        _world.Reserve<Vitals>(Units);
        for (int i = 0; i < Units; i++) _world.CreateEntity(new Vitals((int)((uint)i * 2654435769u >> 16) % 100));
    }

    [Benchmark(Baseline = true)] public void ForEachMethod() => _world.Update<Foreach>();

    [Benchmark] public void TwoChanges() => _world.Update<Two>();

    [Benchmark] public void VectorLoop() => _world.Update<Loops>();

    [Benchmark]
    public void Query()
    {
        foreach (var unit in _world.Query<Vitals>(QueryFilter.Create().Without<Reeling>()))
            if (unit.Vitals.Value < 5) unit.Entity.SetReeling(3);
        foreach (var unit in _world.Query<Reeling>())
            if (unit.Reeling.Ticks == 3) unit.Entity.RemoveReeling();
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();
}
