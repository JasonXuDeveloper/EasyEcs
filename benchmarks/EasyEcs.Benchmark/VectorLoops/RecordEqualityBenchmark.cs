using System;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// A method that compares two values of a record struct with the equality the compiler wrote for it, row by row (Scalar:
/// SimdMode.Off) and as the generator's vector loop (Generated). <c>Track</c>: the cell an entity stands in against the
/// one last seen, two ints; a row that differs counts. <c>Turned</c>: a record of two floats, where two NaN
/// are equal. One row in ten differs, or one in two.
/// </summary>
[MemoryDiagnoser]
public class RecordEqualityBenchmark
{
    public readonly record struct Cell(int X, int Z);
    public readonly record struct Heading(float X, float Y);
    public record struct Stands(Cell Cell) : IComponent;
    public record struct Seen(Cell Cell) : IComponent;
    public record struct Facing(Heading Heading) : IComponent;
    public record struct Sent(Heading Heading) : IComponent;
    public record struct Moves(int Count) : IComponent { public int Count = Count; }

    [Params(10, 1_000, 100_000)] public int Entities;
    [Params(10, 50)] public int Percent; // of the rows that differ

    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _world.Reserve<Stands, Seen, Facing, Sent, Moves>(Entities);
        var random = new Random(3);
        for (int n = 0; n < Entities; n++)
        {
            int moved = random.Next(100) < Percent ? 1 : 0;
            _world.CreateEntity(new Stands(new(n, n)), new Seen(new(n, n + moved)), new Facing(new(n, n)), new Sent(new(n + moved, n)), new Moves(0));
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    // The passes only count, so every pass meets the same rows.
    [Benchmark(Baseline = true)] public void TrackScalar() => RecordEqualityPasses.TrackScalar(_world);
    [Benchmark] public void TrackGenerated() => RecordEqualityPasses.TrackGenerated(_world);
    [Benchmark] public void TurnedScalar() => RecordEqualityPasses.TurnedScalar(_world);
    [Benchmark] public void TurnedGenerated() => RecordEqualityPasses.TurnedGenerated(_world);
}

/// <summary>The passes of <see cref="RecordEqualityBenchmark"/>: each method twice, row by row and as the vector loop.</summary>
public static class RecordEqualityPasses
{
    [ForEach(SimdMode = SimdMode.Off)]
    internal static void TrackScalar(in RecordEqualityBenchmark.Stands at, in RecordEqualityBenchmark.Seen seen, ref RecordEqualityBenchmark.Moves moves) { if (at.Cell != seen.Cell) moves.Count++; }

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void TrackGenerated(in RecordEqualityBenchmark.Stands at, in RecordEqualityBenchmark.Seen seen, ref RecordEqualityBenchmark.Moves moves) { if (at.Cell != seen.Cell) moves.Count++; }

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void TurnedScalar(in RecordEqualityBenchmark.Facing facing, in RecordEqualityBenchmark.Sent sent, ref RecordEqualityBenchmark.Moves moves) { if (facing.Heading != sent.Heading) moves.Count++; }

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void TurnedGenerated(in RecordEqualityBenchmark.Facing facing, in RecordEqualityBenchmark.Sent sent, ref RecordEqualityBenchmark.Moves moves) { if (facing.Heading != sent.Heading) moves.Count++; }
}
