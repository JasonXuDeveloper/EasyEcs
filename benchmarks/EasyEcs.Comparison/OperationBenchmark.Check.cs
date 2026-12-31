using System;

namespace EcsComparison.Operations;

// --check: every library runs the same operations from the same setup and must leave the same world: positions,
// velocities and health summed over every entity, the entity count, the cell changes counted and no status left. The operations that only read change nothing.
public partial class OperationBenchmark
{
    private readonly record struct State(int Entities, double Positions, double Velocities, long Health, int Stunned, long Changes);

    /// <summary>Runs every library's operations and compares the worlds they leave with EasyEcs' (throws if not).</summary>
    public void CheckAll()
    {
        Entities = 10_000;
        SetupEasyEcs();
        _pass = 0;
        for (int i = 0; i < 3; i++)
        {
            EasyEcs_Iterate1();
            EasyEcs_Iterate2();
            EasyEcs_Iterate2Simd();
            EasyEcs_Iterate3();
            EasyEcs_With();
            EasyEcs_Singleton();
            EasyEcs_Toggle();
            EasyEcs_CreateDestroy();
            EasyEcs_Instantiate();
        }

        var expected = EasyEcsState();
        Cleanup();

        SetupFriflo();
        (_pass, _changes) = (0, 0);
        for (int i = 0; i < 3; i++)
        {
            Friflo_Iterate1();
            Friflo_Iterate2();
            Friflo_Iterate2Simd();
            Friflo_Iterate3();
            Friflo_With();
            Friflo_Singleton();
            Friflo_Toggle();
            Friflo_CreateDestroy();
            Friflo_Instantiate();
        }

        Compare("Friflo", expected, FrifloState());
        if (_fIds.Count == 0) throw new InvalidOperationException("Friflo: the toggle stunned nobody");

        SetupArch();
        (_pass, _changes) = (0, 0);
        for (int i = 0; i < 3; i++)
        {
            Arch_Iterate1();
            Arch_Iterate2();
            Arch_Iterate2Simd();
            Arch_Iterate3();
            Arch_With();
            Arch_Singleton();
            Arch_Toggle();
            Arch_CreateDestroy();
            Arch_Instantiate();
        }

        Compare("Arch", expected, ArchState());
        Arch.Core.World.Destroy(_arch);

        SetupDefaultEcs();
        (_pass, _changes) = (0, 0);
        for (int i = 0; i < 3; i++)
        {
            DefaultEcs_Iterate1();
            DefaultEcs_Iterate2();
            DefaultEcs_Iterate2(); // no SIMD form: the same movement again
            DefaultEcs_Iterate3();
            DefaultEcs_With();
            DefaultEcs_Singleton();
            DefaultEcs_Toggle();
            DefaultEcs_CreateDestroy();
            DefaultEcs_Instantiate();
        }

        Compare("DefaultEcs", expected, DefaultEcsState());
        _default.Dispose();
    }

    private static void Compare(string library, State expected, State actual)
    {
        if (actual != expected) throw new InvalidOperationException($"{library} left {actual}, EasyEcs {expected}");
    }

    private State EasyEcsState()
    {
        double positions = 0, velocities = 0;
        long health = 0;
        foreach (var item in _world.Query<EasyEcs.Benchmark.Scenario.Position>()) positions += item.Component1.X + item.Component1.Y;
        foreach (var item in _world.Query<EasyEcs.Benchmark.Scenario.Velocity>()) velocities += item.Component1.X + item.Component1.Y;
        foreach (var item in _world.Query<EasyEcs.Benchmark.Scenario.Health>()) health += item.Component1.Value + item.Component1.Max;
        int stunned = _world.Count<EasyEcs.Benchmark.Scenario.Stunned>();
        return new State(_world.EntityCount, positions, velocities, health, stunned, _world.Grid.Changes);
    }

    // Friflo keeps the template it clones as an entity of the store: it is taken out of the sums
    private State FrifloState()
    {
        double positions = 0, velocities = 0;
        long health = 0;
        foreach (var (p, _) in _store.Query<FrifloPort.Position>().Chunks)
            foreach (ref var c in p.Span) positions += c.X + c.Y;
        foreach (var (v, _) in _store.Query<FrifloPort.Velocity>().Chunks)
            foreach (ref var c in v.Span) velocities += c.X + c.Y;
        foreach (var (h, _) in _store.Query<FrifloPort.Health>().Chunks)
            foreach (ref var c in h.Span) health += c.Value + c.Max;
        var npc = _fNpc.GetComponent<FrifloPort.Health>();
        var at = _fNpc.GetComponent<FrifloPort.Position>();
        return new State(_store.Count - 1, positions - at.X - at.Y, velocities, health - npc.Value - npc.Max, _stunned.Count, _changes - 1); // it entered its cell too
    }

    private State ArchState()
    {
        double positions = 0, velocities = 0;
        long health = 0;
        var p = new Arch.Core.QueryDescription().WithAll<ArchPort.Position>();
        var v = new Arch.Core.QueryDescription().WithAll<ArchPort.Velocity>();
        var h = new Arch.Core.QueryDescription().WithAll<ArchPort.Health>();
        foreach (ref var chunk in _arch.Query(in p).GetChunkIterator())
            foreach (var c in chunk.GetSpan<ArchPort.Position>()[..chunk.Count]) positions += c.X + c.Y;
        foreach (ref var chunk in _arch.Query(in v).GetChunkIterator())
            foreach (var c in chunk.GetSpan<ArchPort.Velocity>()[..chunk.Count]) velocities += c.X + c.Y;
        foreach (ref var chunk in _arch.Query(in h).GetChunkIterator())
            foreach (var c in chunk.GetSpan<ArchPort.Health>()[..chunk.Count]) health += c.Value + c.Max;
        return new State(_arch.Size, positions, velocities, health, _arch.CountEntities(in ArchStunned), _changes);
    }

    private State DefaultEcsState()
    {
        double positions = 0, velocities = 0;
        long health = 0;
        int entities = 0;
        foreach (var e in _default)
        {
            entities++;
            if (e.Has<DefaultEcsPort.Position>()) positions += e.Get<DefaultEcsPort.Position>().X + e.Get<DefaultEcsPort.Position>().Y;
            if (e.Has<DefaultEcsPort.Velocity>()) velocities += e.Get<DefaultEcsPort.Velocity>().X + e.Get<DefaultEcsPort.Velocity>().Y;
            if (e.Has<DefaultEcsPort.Health>()) health += e.Get<DefaultEcsPort.Health>().Value + e.Get<DefaultEcsPort.Health>().Max;
        }

        return new State(entities, positions, velocities, health, _dStunned.Count, _changes);
    }
}
