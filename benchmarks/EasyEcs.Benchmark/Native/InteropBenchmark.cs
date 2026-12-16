using System;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using EasyEcs.Benchmark;
using EasyEcs.Generated;
using EasyEcs.Native;

[assembly: ExportQuery<InteropBenchmark.Position, InteropBenchmark.Velocity>(Name = "movers")]

namespace EasyEcs.Benchmark;

/// <summary>
/// EasyEcs.Native's C ABI (docs/plans/designs/interop.md, WP2) as a host calls it, through unmanaged function pointers to
/// the generated <c>[UnmanagedCallersOnly]</c> exports (each call a reverse P/Invoke transition, as from C): a world of
/// <see cref="Count"/> movers (two floats of position and velocity). Against the in-process update (<c>World.Update</c>,
/// the generated vector loop): the same update through <c>easyecs_world_update</c>; one call per entity
/// (<c>easyecs_position_get</c> / <c>_set</c>); the bulk copies by ids (<c>_get_many</c> / <c>_set_many</c>);
/// <c>easyecs_movers_runs</c> alone (per run) and with the host's own scalar Move over the run's pointers (a host
/// system); spawning from arrays (<c>easyecs_movers_spawn</c>) against <c>CreateEntity</c> per row in C#, each followed by
/// <c>DestroyEntities</c> of their ids. 0 B in every call but the spawns' table growth.
/// </summary>
[MemoryDiagnoser]
public unsafe class InteropBenchmark
{
    public struct Position : IComponent
    {
        public float X, Y;
    }

    public struct Velocity : IComponent
    {
        public float X, Y;
    }

    [EcsSystem]
    public ref struct Move
    {
        [ForEach]
        private static void Step(ref Position position, in Velocity velocity)
        {
            position.X += velocity.X;
            position.Y += velocity.Y;
        }
    }

    /// <summary>A run of <c>easyecs_movers_runs</c> as C declares it (written by the export).</summary>
#pragma warning disable CS0649
    private struct Run
    {
        public nint Count;
        public EntityId* Entities;
        public Position* Position;
        public Velocity* Velocity;
    }
#pragma warning restore CS0649

    private static World _made;

    /// <summary>The world the last <c>easyecs_world_create</c> made (the [ExportWorld] method: Move in its default group).</summary>
    internal static World Made => _made;

    [ExportWorld]
    private static World Create()
    {
        var world = new World();
        world.AddSystem<Move>();
        return _made = world;
    }

    [Params(1_000, 100_000)] public int Count;

    private ulong _world;
    private EntityId[] _ids;
    private Position[] _positions;
    private Velocity[] _velocities;
    private Run[] _runs;
    private EntityId[] _spawned;

    [GlobalSetup]
    public void Setup()
    {
        ulong world;
        if (((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)((nint)(&world)) != NativeAbi.Ok) throw new InvalidOperationException("create");
        _world = world;
        _ids = new EntityId[Count];
        _positions = new Position[Count];
        _velocities = new Velocity[Count];
        for (int i = 0; i < Count; i++)
        {
            _positions[i] = new Position { X = i, Y = -i };
            _velocities[i] = new Velocity { X = 1, Y = 0.5f };
        }

        _runs = new Run[4];
        _spawned = new EntityId[Count];
        fixed (Position* p = _positions)
        fixed (Velocity* v = _velocities)
        fixed (EntityId* e = _ids)
            if (((delegate* unmanaged<ulong, int, nint, nint, nint, int>)&WorldExports.MoversSpawn)(_world, Count, (nint)p, (nint)v, (nint)e) != Count)
                throw new InvalidOperationException("spawn");
        if (MoveThroughRuns() != Count) throw new InvalidOperationException("one run of every row");
    }

    [GlobalCleanup]
    public void Cleanup() => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldDestroy)(_world);

    [Benchmark(Baseline = true)]
    public void UpdateInProcess() => _made.Update();

    [Benchmark]
    public int UpdateThroughExport() => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldUpdate)(_world);

    /// <summary>The host's own Move over the runs' pointers (scalar, as a host's compiler might leave it).</summary>
    [Benchmark]
    public int MoveThroughRuns()
    {
        var runs = (Run*)Unsafe.AsPointer(ref _runs[0]);
        int count = ((delegate* unmanaged<ulong, nint, int, int>)&WorldExports.MoversRuns)(_world, (nint)runs, _runs.Length), rows = 0;
        for (int r = 0; r < count; r++)
        {
            var run = runs[r];
            for (nint i = 0; i < run.Count; i++)
            {
                run.Position[i].X += run.Velocity[i].X;
                run.Position[i].Y += run.Velocity[i].Y;
            }

            rows += (int)run.Count;
        }

        return rows;
    }

    /// <summary><c>easyecs_movers_runs</c> alone: the runs' pointers handed out.</summary>
    [Benchmark]
    public int Runs() => ((delegate* unmanaged<ulong, nint, int, int>)&WorldExports.MoversRuns)(_world, (nint)Unsafe.AsPointer(ref _runs[0]), _runs.Length);

    [Benchmark]
    public float GetEach()
    {
        var get = (delegate* unmanaged<ulong, ulong, nint, int>)&WorldExports.PositionGet;
        Position value;
        float sum = 0;
        for (int i = 0; i < _ids.Length; i++)
        {
            get(_world, Unsafe.BitCast<EntityId, ulong>(_ids[i]), (nint)(&value));
            sum += value.X;
        }

        return sum;
    }

    [Benchmark]
    public void SetEach()
    {
        var set = (delegate* unmanaged<ulong, ulong, nint, int>)&WorldExports.PositionSet;
        fixed (Position* p = _positions)
            for (int i = 0; i < _ids.Length; i++)
                set(_world, Unsafe.BitCast<EntityId, ulong>(_ids[i]), (nint)(p + i));
    }

    [Benchmark]
    public int GetMany()
    {
        fixed (EntityId* e = _ids)
        fixed (Position* p = _positions)
            return ((delegate* unmanaged<ulong, nint, int, nint, int>)&WorldExports.PositionGetMany)(_world, (nint)e, _ids.Length, (nint)p);
    }

    [Benchmark]
    public int SetMany()
    {
        fixed (EntityId* e = _ids)
        fixed (Position* p = _positions)
            return ((delegate* unmanaged<ulong, nint, int, nint, int>)&WorldExports.PositionSetMany)(_world, (nint)e, _ids.Length, (nint)p);
    }

    /// <summary><see cref="Count"/> more movers from the arrays, then destroyed: the world's rows stay as they were.</summary>
    [Benchmark]
    public int SpawnThroughExport()
    {
        int made;
        fixed (Position* p = _positions)
        fixed (Velocity* v = _velocities)
        fixed (EntityId* e = _spawned)
            made = ((delegate* unmanaged<ulong, int, nint, nint, nint, int>)&WorldExports.MoversSpawn)(_world, Count, (nint)p, (nint)v, (nint)e);
        return made + _made.DestroyEntities(_spawned);
    }

    /// <summary>The same spawn in C#: room reserved, then one CreateEntity per row (what the export does).</summary>
    [Benchmark]
    public int SpawnInProcess()
    {
        _made.Reserve<Position, Velocity>(Count);
        for (int i = 0; i < Count; i++) _spawned[i] = _made.CreateEntity(_positions[i], _velocities[i]).Id;
        return Count + _made.DestroyEntities(_spawned);
    }
}
