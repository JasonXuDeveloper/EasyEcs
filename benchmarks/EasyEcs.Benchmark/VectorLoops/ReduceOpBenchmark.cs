using System;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace EasyEcs.Benchmark;

/// <summary>
/// The operations a vector loop reduces into the caller's variable by <c>ref</c> (the generator's Kernel/ReduceOp.cs), one
/// row of the table each, against the same method with SimdMode.Off: a sum, products (an int's, a long's, which has no
/// instruction of its own below AVX-512, a float's under FloatMode.Fast), the bits any row sets, a maximum, a count, a
/// search that finds nothing (<c>Any</c>, over ints and over bytes) or finds its row early (<c>AnyShort</c>: the row form
/// tests no value after it), and a struct of four of them. Over 10 rows and 1,000, and with a tenth of the rows gone
/// (<c>Holes</c>: masked words). <c>Targets</c> reads another entity's Score, where the variable may lie: row by row
/// through the ref itself (D191).
/// </summary>
[MemoryDiagnoser, GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory), CategoriesColumn]
public partial class ReduceOpBenchmark
{
    public record struct Score(int V) : IComponent;
    public record struct Wealth(long V) : IComponent;
    public record struct Weight(float V) : IComponent;
    public record struct Flag(byte V) : IComponent;
    public record struct Aim(EntityId At) : IComponent;
    public struct Tally { public int Over, Bits; public long Sum; public bool Hit; }

    [Params(10, 1_000)] public int Entities;
    [Params(false, true)] public bool Holes;

    private World _world, _aiming;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _aiming = new World(new WorldOptions { InitialEntityCapacity = Entities });
        var before = _aiming.CreateEntity(new Score(1));
        var random = new Random(3);
        for (int i = 0; i < Entities; i++)
        {
            int v = random.Next(1000);
            var entity = _world.CreateEntity(new Score(i == Entities / 20 ? 7 : v | 1), new Wealth(v | 1), new Weight(1 + v / 1e6f), new Flag((byte)(v & 127)));
            if (Holes && i % 10 == 3) { entity.Remove<Score>(); entity.Remove<Wealth>(); entity.Remove<Weight>(); entity.Remove<Flag>(); }
            before = _aiming.CreateEntity(new Score(v), new Aim(before));
            if (Holes && i % 10 == 3) before.Remove<Aim>();
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world.Dispose();
        _aiming.Dispose();
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Sum")] public long SumByRow() { var t = 0L; Passes.SumRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Sum")] public long Sum() { var t = 0L; Passes.Sum(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("Product")] public int ProductByRow() { var t = 1; Passes.ProductRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Product")] public int Product() { var t = 1; Passes.Product(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("ProductLong")] public long ProductLongByRow() { var t = 1L; Passes.ProductLongRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("ProductLong")] public long ProductLong() { var t = 1L; Passes.ProductLong(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("ProductFast")] public float ProductFastByRow() { var t = 1f; Passes.ProductFastRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("ProductFast")] public float ProductFast() { var t = 1f; Passes.ProductFast(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("Or")] public int OrByRow() { var t = 0; Passes.OrRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Or")] public int Or() { var t = 0; Passes.Or(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("Max")] public int MaxByRow() { var t = 0; Passes.MaxRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Max")] public int Max() { var t = 0; Passes.Max(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("MaxFloat")] public float MaxFloatByRow() { var t = 0f; Passes.MaxFloatRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("MaxFloat")] public float MaxFloat() { var t = 0f; Passes.MaxFloat(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("Count")] public int CountByRow() { var t = 0; Passes.CountRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Count")] public int Count() { var t = 0; Passes.Count(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("Any")] public bool AnyByRow() { var t = false; Passes.AnyRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Any")] public bool Any() { var t = false; Passes.Any(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("AnyShort")] public bool AnyShortByRow() { var t = false; Passes.AnyShortRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("AnyShort")] public bool AnyShort() { var t = false; Passes.AnyShort(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("AnyOfBytes")] public bool AnyOfBytesByRow() { var t = false; Passes.AnyOfBytesRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("AnyOfBytes")] public bool AnyOfBytes() { var t = false; Passes.AnyOfBytes(_world, ref t); return t; }

    [Benchmark(Baseline = true), BenchmarkCategory("Report")] public Tally ReportByRow() { var t = default(Tally); Passes.ReportRows(_world, ref t); return t; }
    [Benchmark, BenchmarkCategory("Report")] public Tally Report() { var t = default(Tally); Passes.Report(_world, ref t); return t; }

    [Benchmark, BenchmarkCategory("Targets")] public int Targets() { var t = 0; Passes.Targets(_aiming, ref t); return t; }

    public static partial class Passes
    {
        [ForEach] public static void Sum(in Score c, ref long t) { t += c.V; }
        [ForEach(SimdMode = SimdMode.Off)] public static void SumRows(in Score c, ref long t) { t += c.V; }
        [ForEach] public static void Product(in Score c, ref int t) { t *= c.V; }
        [ForEach(SimdMode = SimdMode.Off)] public static void ProductRows(in Score c, ref int t) { t *= c.V; }

        [ForEach] public static void ProductLong(in Wealth c, ref long t) { t *= c.V; }
        [ForEach(SimdMode = SimdMode.Off)] public static void ProductLongRows(in Wealth c, ref long t) { t *= c.V; }

        [ForEach(FloatMode = FloatMode.Fast)] public static void ProductFast(in Weight c, ref float t) { t *= c.V; }
        [ForEach(SimdMode = SimdMode.Off, FloatMode = FloatMode.Fast)] public static void ProductFastRows(in Weight c, ref float t) { t *= c.V; }

        [ForEach] public static void Or(in Score c, ref int t) { t |= c.V; }
        [ForEach(SimdMode = SimdMode.Off)] public static void OrRows(in Score c, ref int t) { t |= c.V; }

        [ForEach] public static void Max(in Score c, ref int t) { t = Math.Max(t, c.V); }
        [ForEach(SimdMode = SimdMode.Off)] public static void MaxRows(in Score c, ref int t) { t = Math.Max(t, c.V); }

        [ForEach] public static void MaxFloat(in Weight c, ref float t) { t = Math.Max(t, c.V); }
        [ForEach(SimdMode = SimdMode.Off)] public static void MaxFloatRows(in Weight c, ref float t) { t = Math.Max(t, c.V); }

        [ForEach] public static void Count(in Score c, ref int t) { if (c.V > 500) t++; }
        [ForEach(SimdMode = SimdMode.Off)] public static void CountRows(in Score c, ref int t) { if (c.V > 500) t++; }

        [ForEach] public static void Any(in Score c, ref bool t) { if (c.V == -1) t = true; }
        [ForEach(SimdMode = SimdMode.Off)] public static void AnyRows(in Score c, ref bool t) { if (c.V == -1) t = true; }

        [ForEach] public static void AnyShort(in Score c, ref bool t) { t = t || c.V == 7; }
        [ForEach(SimdMode = SimdMode.Off)] public static void AnyShortRows(in Score c, ref bool t) { t = t || c.V == 7; }

        [ForEach] public static void AnyOfBytes(in Flag c, ref bool t) { if (c.V == 255) t = true; }
        [ForEach(SimdMode = SimdMode.Off)] public static void AnyOfBytesRows(in Flag c, ref bool t) { if (c.V == 255) t = true; }

        [ForEach] public static void Report(in Score c, ref Tally t) { if (c.V > 500) { t.Over++; t.Bits |= c.V; t.Sum += c.V; t.Hit = true; } }
        [ForEach(SimdMode = SimdMode.Off)] public static void ReportRows(in Score c, ref Tally t) { if (c.V > 500) { t.Over++; t.Bits |= c.V; t.Sum += c.V; t.Hit = true; } }

        [ForEach] public static void Targets(in Aim aim, Lookup<Score> scores, ref int t) { t += scores[aim.At].Value.V; }
    }
}
