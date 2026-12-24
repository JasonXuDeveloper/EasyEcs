using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using EasyEcs;
using EasyEcs.Benchmark;
using Nino.Core;
using VoxelServer;

// The job of the library's benchmarks (BenchmarkConfig.cs, linked; --dev while developing).
var config = BenchmarkConfig.Create(ref args);
BenchmarkSwitcher.FromAssembly(typeof(TickBenchmark).Assembly).Run(args, config);

/// <summary>
/// A hundred ticks of the server (five seconds of game time) from tick 900 of a run, its second night: zombies
/// hunting, water spread by a day and a half of digging, chunks loaded and unloaded as the bots walk. Every iteration
/// starts from the same state (the world loaded from a save of tick 900, the region files copied back), so each runs
/// the same ticks; the world is built as Program.cs builds it (Startup), without MeasureSystems. A hundred ticks hold
/// every cadence of the simulation: twenty water steps, one spawn, the slices of the systems that look at a share of
/// their rows per tick. Run: <c>dotnet run -c Release --project samples/VoxelServer/Benchmark -- --filter '*'</c>
/// One call per iteration: each starts from the rewound state. Zones: the map as one world, or as the two of the sample
/// (Zones/), ticking at the same time with the exchange between two ticks.
/// <para>
/// A hundred warm-ups: a system that runs once in many ticks reaches optimized code late. At 50 players the ticks fell from
/// about 24 ms to 10 over the first 80 to 100 iterations, at 500 from 43 to 22 over the first 30; the job's six measured
/// the way down.
/// </para>
/// </summary>
[MemoryDiagnoser]
[InvocationCount(1), WarmupCount(100), IterationCount(30)]
public class TickBenchmark
{
    const int From = 900, Ticks = 100;

    [Params(50, 500, 2000)]
    public int Players;

    [Params(1, 2)]
    public int Zones;

    Map _map = null!;
    RegionFiles[] _start = null!;
    NinoArrayBufferWriter[] _saves = null!;
    ComponentSet _startup;

    [GlobalSetup]
    public void Setup()
    {
        var capacity = Rules.CapacityFor(Players);
        _map = new Map(Zones, capacity);
        _map.AddPlayers(Players);
        for (int i = 0; i < From; i++) _map.Tick();
        _startup = ComponentSet.Create().WithSingleton<Prefabs>().WithSingleton<Regions>();
        _start = new RegionFiles[Zones];
        _saves = new NinoArrayBufferWriter[Zones];
        for (int z = 0; z < Zones; z++)
        {
            _map.Zones[z].SaveWithout(_saves[z] = new NinoArrayBufferWriter(), in _startup);
            _map.Files[z].CopyTo(_start[z] = new RegionFiles(capacity.Chunks * 4));
        }
    }

    [IterationSetup]
    public void Rewind()
    {
        for (int z = 0; z < Zones; z++)
        {
            _start[z].CopyTo(_map.Files[z]);
            _map.Zones[z].LoadKeeping(_saves[z].WrittenSpan, in _startup, markWritten: false);
        }
    }

    [Benchmark]
    public void HundredTicks()
    {
        for (int i = 0; i < Ticks; i++) _map.Tick();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _map.Dispose();
        foreach (var files in _start) files.Dispose();
    }
}
