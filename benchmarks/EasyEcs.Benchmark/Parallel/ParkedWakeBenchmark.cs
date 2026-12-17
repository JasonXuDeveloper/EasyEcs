using System.Diagnostics;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// A parallel pass whose helper threads have parked: a game tick at 60 Hz leaves them idle far longer than their spin
/// (100 µs), so each tick's first parallel pass wakes them from their event. <see cref="Parked"/> waits 300 µs on the
/// calling thread, then runs the pass; <see cref="Gap"/> is the wait alone, so the pass's cost once woken is the
/// difference; <see cref="Awake"/> runs the pass back to back (the helpers still spinning). 4 threads, 16,384 rows of a
/// light step in chunks of 1,024. Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser]
public class ParkedWakeBenchmark
{
    private const int Rows = 16_384;
    private static readonly long GapTicks = Stopwatch.Frequency * 300 / 1_000_000;

    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { MaxDegreeOfParallelism = 4, InitialEntityCapacity = Rows });
        _world.CreateEntities(new Entity[Rows], new Spin(1, 0));
        _world.AddSystem<Turn>();
        for (int i = 0; i < 20; i++) _world.Update();
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark]
    public void Gap() => Wait();

    [Benchmark]
    public void Parked()
    {
        Wait();
        _world.Update();
    }

    [Benchmark]
    public void Awake() => _world.Update();

    // Busy, not asleep: the caller's own wake-up is not what is measured.
    private static void Wait()
    {
        long end = Stopwatch.GetTimestamp() + GapTicks;
        while (Stopwatch.GetTimestamp() < end) { }
    }

    public record struct Spin(float Speed, float Angle) : IComponent;

    [EcsSystem]
    public ref struct Turn
    {
        [ForEach(Parallel = true, ChunkSize = 1024)]
        static void Step(ref Spin spin) => spin.Angle += spin.Speed;
    }
}
