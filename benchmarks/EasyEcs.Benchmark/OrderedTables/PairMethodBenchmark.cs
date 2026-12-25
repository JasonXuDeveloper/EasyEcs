using System;
using BenchmarkDotNet.Attributes;
using EasyEcs.Benchmark.Locality;

namespace EasyEcs.Benchmark;

/// <summary>
/// Agents that push their neighbours apart (<see cref="Crowd"/>, 24 neighbours each), per tick: the uniform grid a user
/// writes by hand, with ids per cell and each neighbour read through a lookup (<c>GridOfIds</c>), or with the positions
/// and velocities copied into the cells, the faster form by hand (<c>GridOfCopies</c>); against the pair method (<see cref="CrowdPairs"/>): the method a user writes for one
/// pair, the generator ordering the rows and finding the pairs; writing both sides of each pair once
/// (<c>PairMethodBothSides</c>); and on every thread the world allows (<c>PairMethodParallel</c>). Each invocation runs
/// 20 ticks, so work done every few ticks is shared out. Setup checks every form against a double-precision reference.
/// </summary>
[MemoryDiagnoser]
public class PairMethodBenchmark
{
    private const int Ticks = 20;

    [Params(10_000, 100_000)] public int Agents;

    private World _grid, _pairs;

    [GlobalSetup]
    public void Setup()
    {
        _grid = Crowd.Create(Agents, Density.Crowd);
        Check(_grid, Crowd.Reference(_grid), nameof(GridOfIds), Crowd.GridTick);
        Check(_grid, Crowd.Reference(_grid), nameof(GridOfCopies), Crowd.CopiedGridTick);

        _pairs = Crowd.Create(Agents, Density.Crowd);
        CrowdPairs.Tick(_pairs); // the first pass orders the rows: the reference after it
        var expected = Crowd.Reference(_pairs);
        Check(_pairs, expected, nameof(PairMethod), CrowdPairs.Tick);
        Check(_pairs, expected, nameof(PairMethodBothSides), CrowdPairs.TickBoth);
        Check(_pairs, expected, nameof(PairMethodParallel), CrowdPairs.TickParallel);
    }

    private static void Check(World world, (double, double, double)[] expected, string name, Action<World> tick)
    {
        tick(world);
        tick(world); // the second run sees warm, grown arrays
        int at = Crowd.FirstMismatch(Crowd.Pushes(world), expected);
        if (at >= 0) throw new InvalidOperationException($"{name} differs from the reference at row {at}");
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _grid.Dispose();
        _pairs.Dispose();
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Ticks)]
    public void GridOfIds()
    {
        for (int t = 0; t < Ticks; t++) Crowd.GridTick(_grid);
    }

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void GridOfCopies()
    {
        for (int t = 0; t < Ticks; t++) Crowd.CopiedGridTick(_grid);
    }

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void PairMethod()
    {
        for (int t = 0; t < Ticks; t++) CrowdPairs.Tick(_pairs);
    }

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void PairMethodBothSides()
    {
        for (int t = 0; t < Ticks; t++) CrowdPairs.TickBoth(_pairs);
    }

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void PairMethodParallel()
    {
        for (int t = 0; t < Ticks; t++) CrowdPairs.TickParallel(_pairs);
    }
}
