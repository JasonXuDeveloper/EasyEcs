using System;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using EasyEcs.Generated;
using EasyEcs.Native;

namespace EasyEcs.Benchmark;

/// <summary>
/// A host system's cost per run of rows (EasyEcs.Native 1.2, docs/plans/designs/interop.md WP4) on a fragmented world:
/// <see cref="Tables"/> tables of <see cref="RowsPerTable"/> movers each (position and velocity, and a different set of
/// six tags per table), made by <see cref="InteropBenchmark"/>'s exported world, whose in-process Move ([ForEach], the
/// generated vector loop) is the baseline. Against it, each update through <c>easyecs_world_update</c> with Move off and a
/// host system over the movers query in its place (<c>easyecs_movers_add_system</c>, a callback through an unmanaged
/// function pointer as from C): its callback doing nothing (the walk, the run array and the call: the cost a host system
/// adds per update and per run), and doing the move over the runs' pointers (a scalar loop, as a host's compiler might
/// leave it); and the same move through <c>World.ForEachRuns</c> in C# (a job per run over the spans). 0 B.
/// </summary>
[MemoryDiagnoser]
public unsafe class HostSystemBenchmark
{
    public struct F0 : IComponent;
    public struct F1 : IComponent;
    public struct F2 : IComponent;
    public struct F3 : IComponent;
    public struct F4 : IComponent;
    public struct F5 : IComponent;

    /// <summary>A run of the movers query as C declares it.</summary>
#pragma warning disable CS0649
    private struct Run
    {
        public nint Count;
        public EntityId* Entities;
        public InteropBenchmark.Position* Position;
        public InteropBenchmark.Velocity* Velocity;
    }
#pragma warning restore CS0649

    /// <summary>The move as a ForEachRuns job: a run's spans.</summary>
    private struct MoveRuns : IForEachRun
    {
        public void Execute(in ComponentRun run)
        {
            var positions = run.Write<InteropBenchmark.Position>();
            var velocities = run.Read<InteropBenchmark.Velocity>();
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i].X += velocities[i].X;
                positions[i].Y += velocities[i].Y;
            }
        }
    }

    [Params(64)] public int Tables;
    [Params(16, 1_000)] public int RowsPerTable;

    private ulong _inProcess, _empty, _moving;
    private World _inProcessWorld, _forEachRunsWorld;
    private ulong _forEachRuns;

    private static readonly ComponentSet Movers = ComponentSet.Create().With<InteropBenchmark.Position>().With<InteropBenchmark.Velocity>();
    private static readonly ComponentSet Positions = ComponentSet.Create().With<InteropBenchmark.Position>();

    [UnmanagedCallersOnly]
    private static int Nothing(nint user, nint runs, int count) => 0;

    [UnmanagedCallersOnly]
    private static int Move(nint user, nint runs, int count)
    {
        var all = (Run*)runs;
        for (int r = 0; r < count; r++)
        {
            var run = all[r];
            for (nint i = 0; i < run.Count; i++)
            {
                run.Position[i].X += run.Velocity[i].X;
                run.Position[i].Y += run.Velocity[i].Y;
            }
        }

        return 0;
    }

    /// <summary>A world of the exported method, filled with the fragmented movers; with a host system, Move off.</summary>
    private ulong Make(nint callback, out World made)
    {
        ulong world;
        if (((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)((nint)(&world)) != NativeAbi.Ok) throw new InvalidOperationException("create");
        made = InteropBenchmark.Made;
        made.Reserve<InteropBenchmark.Position, InteropBenchmark.Velocity>(Tables * RowsPerTable);
        for (int t = 0; t < Tables; t++)
        for (int i = 0; i < RowsPerTable; i++)
        {
            var e = made.CreateEntity(new InteropBenchmark.Position { X = i }, new InteropBenchmark.Velocity { X = 1, Y = 0.5f });
            if ((t & 1) != 0) e.Set(new F0());
            if ((t & 2) != 0) e.Set(new F1());
            if ((t & 4) != 0) e.Set(new F2());
            if ((t & 8) != 0) e.Set(new F3());
            if ((t & 16) != 0) e.Set(new F4());
            if ((t & 32) != 0) e.Set(new F5());
        }

        if (callback == 0) return world;
        made.System<InteropBenchmark.Move>().Enabled = false;
        byte[] name = "HostMove\0"u8.ToArray();
        ulong system;
        fixed (byte* n = name)
            if (((delegate* unmanaged<ulong, nint, int, nint, nint, uint, nint, nint, nint, int>)&WorldExports.MoversAddSystem)(
                    world, (nint)n, 0, 0, 0, 1, callback, 0, (nint)(&system)) != NativeAbi.Ok)
                throw new InvalidOperationException("add system");
        return world;
    }

    [GlobalSetup]
    public void Setup()
    {
        _inProcess = Make(0, out _inProcessWorld);
        _empty = Make((nint)(delegate* unmanaged<nint, nint, int, int>)&Nothing, out _);
        _moving = Make((nint)(delegate* unmanaged<nint, nint, int, int>)&Move, out _);
        _forEachRuns = Make(0, out _forEachRunsWorld);
        _forEachRunsWorld.System<InteropBenchmark.Move>().Enabled = false;
        if (_inProcessWorld.DescribeTables().Length < Tables) throw new InvalidOperationException("fragmented");
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var world in new[] { _inProcess, _empty, _moving, _forEachRuns }) ((delegate* unmanaged<ulong, int>)&WorldExports.WorldDestroy)(world);
    }

    /// <summary>The in-process Move ([ForEach], the generated vector loop) over every table.</summary>
    [Benchmark(Baseline = true)]
    public void InProcessForEach() => _inProcessWorld.Update();

    /// <summary>A host system whose callback does nothing: the update, the walk, the run array and one call.</summary>
    [Benchmark]
    public int HostSystemEmpty() => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldUpdate)(_empty);

    /// <summary>A host system moving every row of the runs (a scalar loop over their pointers).</summary>
    [Benchmark]
    public int HostSystemMove() => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldUpdate)(_moving);

    /// <summary>World.ForEachRuns with the move as its job, after an update with nothing to run (the C# form of a host system).</summary>
    [Benchmark]
    public void ForEachRunsMove()
    {
        _forEachRunsWorld.Update();
        var job = new MoveRuns();
        _forEachRunsWorld.ForEachRuns(Movers, Positions, ref job);
    }
}
