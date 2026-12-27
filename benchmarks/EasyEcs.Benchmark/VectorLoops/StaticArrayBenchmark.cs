using System;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Methods that read arrays of static readonly fields (D192), row by row (Scalar: SimdMode.Off) and as the generator's
/// vector loop (Generated). <c>Steer</c>: a helper finds the nearest of sixteen points a class keeps to itself and steps
/// towards it (each element broadcast where it is used). <c>Blend</c>: three elements at constant indexes (broadcast once
/// per run). <c>Pick</c>: the element at an index of the row, a table of eight (a shuffle where the hardware has one);
/// <c>PickPoint</c>: two fields of a struct there, a column each.
/// </summary>
[MemoryDiagnoser]
public class StaticArrayBenchmark
{
    public record struct Body(float X, float Y) : IComponent { public float X = X, Y = Y; }
    public record struct Heat(float Value) : IComponent { public float Value = Value; }
    public record struct Rank(int Value) : IComponent;

    [Params(10, 1_000, 100_000)] public int Entities;
    [Params(false, true)] public bool Holes; // one row in ten without its components

    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _world.Reserve<Body, Heat, Rank>(Entities);
        var random = new Random(3);
        for (int n = 0; n < Entities; n++)
        {
            var entity = _world.CreateEntity(new Body(random.Next(-5_000, 5_000), random.Next(-5_000, 5_000)), new Heat(random.NextSingle()), new Rank(random.Next(8)));
            if (Holes && n % 10 == 3) { entity.Remove<Body>(); entity.Remove<Heat>(); entity.Remove<Rank>(); }
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark(Baseline = true)] public void SteerScalar() => StaticArrayPasses.SteerScalar(_world);
    [Benchmark] public void SteerGenerated() => StaticArrayPasses.SteerGenerated(_world);
    [Benchmark] public void BlendScalar() => StaticArrayPasses.BlendScalar(_world);
    [Benchmark] public void BlendGenerated() => StaticArrayPasses.BlendGenerated(_world);
    [Benchmark] public void PickScalar() => StaticArrayPasses.PickScalar(_world);
    [Benchmark] public void PickGenerated() => StaticArrayPasses.PickGenerated(_world);
    [Benchmark] public void PickPointScalar() => StaticArrayPasses.PickPointScalar(_world);
    [Benchmark] public void PickPointGenerated() => StaticArrayPasses.PickPointGenerated(_world);
}

/// <summary>The points of <see cref="StaticArrayBenchmark"/>'s Steer.</summary>
public static class Beacons
{
    private static readonly float[] Xs = new float[16], Ys = new float[16];

    static Beacons()
    {
        for (int i = 0; i < 16; i++) (Xs[i], Ys[i]) = (MathF.Cos(i) * 5_000, MathF.Sin(i) * 5_000);
    }

    /// <summary>A step towards the nearest point.</summary>
    public static void Steer(ref float x, ref float y)
    {
        float best = float.MaxValue, tx = 0, ty = 0;
        for (int i = 0; i < 16; i++)
        {
            float dx = Xs[i] - x, dy = Ys[i] - y, d = dx * dx + dy * dy;
            if (d < best) (best, tx, ty) = (d, Xs[i], Ys[i]);
        }

        float length = MathF.Sqrt(best) + 1e-3f;
        x += (tx - x) / length;
        y += (ty - y) / length;
    }
}

/// <summary>The passes of <see cref="StaticArrayBenchmark"/>: each method twice, row by row and as the vector loop.</summary>
public static class StaticArrayPasses
{
    private static readonly float[] s_weights = [0.25f, 0.5f, 0.125f];
    private static readonly float[] s_gains = [0.5f, 0.9f, 0.1f, 0.7f, 0.3f, 0.6f, 0.2f, 0.8f];
    private static readonly StaticArrayBenchmark.Body[] s_points = [new(1, 2), new(3, 4), new(5, 6), new(7, 8), new(9, 10), new(11, 12), new(13, 14), new(15, 16)];

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void SteerScalar(ref StaticArrayBenchmark.Body b) => Beacons.Steer(ref b.X, ref b.Y);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void SteerGenerated(ref StaticArrayBenchmark.Body b) => Beacons.Steer(ref b.X, ref b.Y);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void BlendScalar(ref StaticArrayBenchmark.Heat h, in StaticArrayBenchmark.Body b) => h.Value = h.Value * s_weights[0] + b.X * s_weights[1] + b.Y * s_weights[2];

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void BlendGenerated(ref StaticArrayBenchmark.Heat h, in StaticArrayBenchmark.Body b) => h.Value = h.Value * s_weights[0] + b.X * s_weights[1] + b.Y * s_weights[2];

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void PickScalar(ref StaticArrayBenchmark.Heat h, in StaticArrayBenchmark.Rank r) => h.Value = h.Value * s_gains[r.Value] + 1;

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void PickGenerated(ref StaticArrayBenchmark.Heat h, in StaticArrayBenchmark.Rank r) => h.Value = h.Value * s_gains[r.Value] + 1;

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void PickPointScalar(ref StaticArrayBenchmark.Body b, in StaticArrayBenchmark.Rank r) { b.X = b.X * 0.5f + s_points[r.Value].X; b.Y = b.Y * 0.5f + s_points[r.Value].Y; }

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void PickPointGenerated(ref StaticArrayBenchmark.Body b, in StaticArrayBenchmark.Rank r) { b.X = b.X * 0.5f + s_points[r.Value].X; b.Y = b.Y * 0.5f + s_points[r.Value].Y; }
}
