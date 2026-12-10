using System;
using BenchmarkDotNet.Attributes;
using EasyEcs.Benchmark.Locality;

namespace EasyEcs.Benchmark;

/// <summary>
/// docs/plans/designs/locality.md 4.2, phase 0: BattleServer's NearestPlayer (<see cref="PlayerSearch"/>) over its 100,000 units
/// (33,333 players), per query: the sample's scan of the players (the baseline) against the battle server's generated
/// pass (a [MinBy] kept row: its vector loop, and row by row) and a search of their sorted clusters, sorted once in
/// setup, and with the sort paid by 64 queries. Setup checks every query finds a player at the same distance, and the
/// generated passes the scan's player.
/// </summary>
[MemoryDiagnoser]
public class NearestPlayerBenchmark
{
    private const int Queries = 64;

    [Params(100_000)] public int Units;

    private World _world;
    private readonly PlayerSearch.Position[] _at = new PlayerSearch.Position[Queries];

    [GlobalSetup]
    public void Setup()
    {
        _world = PlayerSearch.Create(Units);
        var random = new Random(7);
        for (int q = 0; q < Queries; q++) _at[q] = new PlayerSearch.Position(random.Next(4096), random.Next(4096));
        PlayerSearch.Sort(_world);
        foreach (var at in _at)
        {
            float scan = PlayerSearch.DistanceTo(_world, PlayerSearch.Scan(_world, at).Id, at);
            float clusters = PlayerSearch.DistanceTo(_world, PlayerSearch.Search(_world, at), at);
            if (scan != clusters) throw new InvalidOperationException($"at {at}: the clusters find {clusters}, the scan {scan}");
            PlayerSearch.FindNearest(_world, at.X, at.Y);
            var generated = _world.GetSingleton<PlayerSearch.Nearest>();
            PlayerSearch.FindNearestRows(_world, at.X, at.Y);
            if (generated != _world.GetSingleton<PlayerSearch.Nearest>() || generated.Player != PlayerSearch.Scan(_world, at).Id)
                throw new InvalidOperationException($"at {at}: the generated pass finds {generated}, the scan {PlayerSearch.Scan(_world, at).Id}");
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark(Baseline = true, OperationsPerInvoke = Queries)]
    public int Scan()
    {
        int sum = 0;
        foreach (var at in _at) sum += PlayerSearch.Scan(_world, at).Id.Index;
        return sum;
    }

    /// <summary>The battle server's generated pass (BattleServer.FindNearest): a [MinBy] kept row, its vector loop.</summary>
    [Benchmark(OperationsPerInvoke = Queries)]
    public int Generated()
    {
        int sum = 0;
        foreach (var at in _at)
        {
            PlayerSearch.FindNearest(_world, at.X, at.Y);
            sum += _world.GetSingleton<PlayerSearch.Nearest>().Player.Index;
        }
        return sum;
    }

    /// <summary><see cref="Generated"/> row by row (SimdMode.Off).</summary>
    [Benchmark(OperationsPerInvoke = Queries)]
    public int GeneratedRows()
    {
        int sum = 0;
        foreach (var at in _at)
        {
            PlayerSearch.FindNearestRows(_world, at.X, at.Y);
            sum += _world.GetSingleton<PlayerSearch.Nearest>().Player.Index;
        }
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Queries)]
    public int Clusters()
    {
        int sum = 0;
        foreach (var at in _at) sum += PlayerSearch.Search(_world, at).Index;
        return sum;
    }

    [Benchmark(OperationsPerInvoke = Queries)]
    public int ClustersWithSort()
    {
        PlayerSearch.Sort(_world);
        return Clusters();
    }
}
