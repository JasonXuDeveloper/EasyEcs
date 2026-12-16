using System;
using System.Reflection;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// <see cref="Reduce{T}"/>: a [ForEach] pass accumulates into a partial result per chunk (per pass on one thread),
/// combined in chunk order into its singleton when the pass ends: replacing it, or added to it for an [Accumulate] total.
/// </summary>
public partial class ReduceTests
{
    public record struct Points(int Value) : IComponent;
    public record struct Spot(float X, float Y) : IComponent;
    public record struct Weight(float Value) : IComponent;

    /// <summary>A count and a sum: integers, exact whatever the chunks.</summary>
    public struct Scores : ISingletonComponent, IReduction<Scores>
    {
        public int Count;
        public long Sum;

        public static Scores Identity => default;
        public static Scores Combine(Scores left, Scores right) => new() { Count = left.Count + right.Count, Sum = left.Sum + right.Sum };
    }

    /// <summary>A bounding box: min and max per axis.</summary>
    public struct Bounds2 : ISingletonComponent, IReduction<Bounds2>
    {
        public float MinX, MinY, MaxX, MaxY;

        public static Bounds2 Identity => new() { MinX = float.MaxValue, MinY = float.MaxValue, MaxX = float.MinValue, MaxY = float.MinValue };

        public static Bounds2 Combine(Bounds2 left, Bounds2 right) => new()
        {
            MinX = MathF.Min(left.MinX, right.MinX), MinY = MathF.Min(left.MinY, right.MinY),
            MaxX = MathF.Max(left.MaxX, right.MaxX), MaxY = MathF.Max(left.MaxY, right.MaxY),
        };
    }

    /// <summary>A float sum: rounded per chunk.</summary>
    public struct WeightSum : ISingletonComponent, IReduction<WeightSum>
    {
        public float Total;

        public static WeightSum Identity => default;
        public static WeightSum Combine(WeightSum left, WeightSum right) => new() { Total = left.Total + right.Total };
    }

    /// <summary>The first and last value visited: not commutative, so it shows the order partial results combine in.</summary>
    public struct Ends2 : ISingletonComponent, IReduction<Ends2>
    {
        public int First, Last;
        public bool Any;

        public static Ends2 Identity => default;
        public static Ends2 Combine(Ends2 left, Ends2 right) =>
            !left.Any ? right : !right.Any ? left : new Ends2 { First = left.First, Last = right.Last, Any = true };
    }

    /// <summary>A reduction declared by its fields' attributes: the generator writes Identity and Combine.</summary>
    public partial struct Census : ISingletonComponent
    {
        [Sum] public int Count;
        [Sum] public long Total;
        [Min] public int Lowest;
        [Max] public float Highest;
        [Product] public double Odds;
        [All] public bool AllEven;
        [Any] public bool AnyTen;
    }

    [EcsSystem]
    public ref struct ParallelCensus
    {
        [ForEach(Parallel = true, ChunkSize = 256)]
        static void Count(in Points points, ref Reduce<Census> census)
        {
            ref var c = ref census.Value;
            c.Count++;
            c.Total += points.Value;
            c.Lowest = Math.Min(c.Lowest, points.Value);
            c.Highest = MathF.Max(c.Highest, points.Value);
            c.Odds *= points.Value % 100 == 0 ? 0.5 : 1;
            c.AllEven &= points.Value % 2 == 0;
            c.AnyTen |= points.Value == 10;
        }
    }

    [EcsSystem]
    public ref struct SerialScores
    {
        [ForEach]
        static void Add(in Points points, ref Reduce<Scores> tally)
        {
            tally.Value.Count++;
            tally.Value.Sum += points.Value;
        }
    }

    [EcsSystem]
    public ref struct ParallelScores
    {
        [ForEach(Parallel = true)]
        static void Add(in Points points, ref Reduce<Scores> tally) => tally.Combine(new Scores { Count = 1, Sum = points.Value });
    }

    [EcsSystem]
    public ref struct ParallelBounds
    {
        [ForEach(Parallel = true, ChunkSize = 1024)]
        static void Grow(in Spot spot, ref Reduce<Bounds2> box)
        {
            box.Value.MinX = MathF.Min(box.Value.MinX, spot.X);
            box.Value.MinY = MathF.Min(box.Value.MinY, spot.Y);
            box.Value.MaxX = MathF.Max(box.Value.MaxX, spot.X);
            box.Value.MaxY = MathF.Max(box.Value.MaxY, spot.Y);
        }
    }

    [EcsSystem]
    public ref struct FixedChunkMass
    {
        [ForEach(Parallel = true, ChunkSize = 4096)]
        static void Add(in Weight weight, ref Reduce<WeightSum> mass) => mass.Value.Total += weight.Value;
    }

    /// <summary>The same sum in chunks the runtime chooses: from the row count alone, never from the threads.</summary>
    [EcsSystem]
    public ref struct DefaultChunkMass
    {
        [ForEach(Parallel = true)]
        static void Add(in Weight weight, ref Reduce<WeightSum> mass) => mass.Value.Total += weight.Value;
    }

    /// <summary><see cref="DefaultChunkMass"/> on one thread: one partial result.</summary>
    [EcsSystem]
    public ref struct SerialMass
    {
        [ForEach]
        static void Add(in Weight weight, ref Reduce<WeightSum> mass) => mass.Value.Total += weight.Value;
    }

    [EcsSystem]
    public ref struct ParallelEnds
    {
        [ForEach(Parallel = true, ChunkSize = 64)]
        static void Visit(in Points points, ref Reduce<Ends2> ends) =>
            ends.Combine(new Ends2 { First = points.Value, Last = points.Value, Any = true });
    }

    [EcsSystem]
    public ref struct SerialEnds
    {
        [ForEach]
        static void Visit(in Points points, ref Reduce<Ends2> ends) =>
            ends.Combine(new Ends2 { First = points.Value, Last = points.Value, Any = true });
    }

    /// <summary>An optional component and a reduction: the serial job walks runs of rows, the partial result in a local.</summary>
    [EcsSystem]
    public ref struct ScoresWithBonus
    {
        [ForEach]
        static void Add(in Points points, ReadOnlyMaybe<Weight> bonus, ref Reduce<Scores> tally)
        {
            tally.Value.Count++;
            tally.Value.Sum += points.Value + (bonus.HasValue ? (long)bonus.Value.Value : 0);
        }
    }

    [EcsSystem]
    public ref struct ReadsScores
    {
        [ForEach]
        static void Read(ref Weight weight, in Scores scores) => weight.Value = scores.Count;
    }

    public static class Runners
    {
        [ForEach(Parallel = true)]
        public static void Score(in Points points, ref Reduce<Scores> tally)
        {
            tally.Value.Count++;
            tally.Value.Sum += points.Value;
        }
    }

    private static World Pointed(int count, int parallelism = 4)
    {
        var world = new World(new WorldOptions { MaxDegreeOfParallelism = parallelism });
        var entities = new Entity[count];
        world.CreateEntities(entities, new Points(0));
        for (int i = 0; i < count; i++) entities[i].Points = new Points(i);
        return world;
    }

    /// <summary>
    /// Histograms of 10,000 buckets (40 KB each): a job holding two of them is over 64 KB, too large to be the element of
    /// an array (a single value that large cannot be passed by value at all).
    /// </summary>
    public struct Buckets : ISingletonComponent, IReduction<Buckets>
    {
        public Counts Values;

        public static Buckets Identity => default;

        public static Buckets Combine(Buckets left, Buckets right)
        {
            for (int i = 0; i < Counts.Length; i++) left.Values[i] += right.Values[i];
            return left;
        }
    }

    public struct OddBuckets : ISingletonComponent, IReduction<OddBuckets>
    {
        public Counts Values;

        public static OddBuckets Identity => default;

        public static OddBuckets Combine(OddBuckets left, OddBuckets right)
        {
            for (int i = 0; i < Counts.Length; i++) left.Values[i] += right.Values[i];
            return left;
        }
    }

    [System.Runtime.CompilerServices.InlineArray(Length)]
    public struct Counts
    {
        public const int Length = 10_000;
        private int _first;
    }

    [EcsSystem]
    public ref struct ParallelBuckets
    {
        [ForEach(Parallel = true, ChunkSize = 1024)]
        static void Add(in Points points, ref Reduce<Buckets> all, ref Reduce<OddBuckets> odd)
        {
            all.Value.Values[points.Value % Counts.Length]++;
            if (points.Value % 2 != 0) odd.Value.Values[points.Value % Counts.Length]++;
        }
    }

    /// <summary>The armor of the rows written since the last run: rows picked by change ticks, a chunk's runs at a time.</summary>
    [EcsSystem]
    public ref struct ChangedArmor
    {
        [ForEach(Parallel = true, ChunkSize = 64), Changed<Armor>]
        static void Add(in Armor armor, ref Reduce<Scores> tally) => tally.Combine(new Scores { Count = 1, Sum = armor.Value });
    }

    [Test]
    public void AJobOfReductionsOver64KilobytesRunsInParallel()
    {
        using var world = Pointed(25_000);
        world.AddSystem<ParallelBuckets>();
        for (int run = 0; run < 2; run++)
        {
            world.Update();
            ref var all = ref world.GetSingleton<Buckets>();
            ref var odd = ref world.GetSingleton<OddBuckets>();
            for (int i = 0; i < Counts.Length; i++)
            {
                Assert.That(all.Values[i], Is.EqualTo(i < 5_000 ? 3 : 2), $"bucket {i}");
                Assert.That(odd.Values[i], Is.EqualTo(i % 2 == 0 ? 0 : i < 5_000 ? 3 : 2), $"odd bucket {i}");
            }
        }
    }

    [Test]
    public void AParallelReductionVisitsOnlyTheRowsItsFilterPasses()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var entities = new Entity[20_000];
        world.CreateEntities(entities, new Armor(0), new Points(0));
        world.AddSystem<ChangedArmor>();
        world.Update(); // every row is new
        Assert.That(world.Scores.Count, Is.EqualTo(entities.Length));
        for (int run = 1; run <= 50; run++)
        {
            long sum = 0;
            int count = 0;
            for (int i = run % 7; i < entities.Length; i += 7 + run % 5) // scattered rows, runs of one row
            {
                entities[i].Set(new Armor(i));
                sum += i;
                count++;
            }

            for (int i = 0; i < entities.Length; i += 997) entities[i].Disable<Points>(); // presence bits: rows tested
            world.Update();
            Assert.That((world.Scores.Count, world.Scores.Sum), Is.EqualTo((count, sum)), $"run {run}");
            for (int i = 0; i < entities.Length; i += 997) entities[i].Enable<Points>();
        }
    }

    [Test]
    public void AReductionDeclaredByAttributesCombinesEachFieldItsWay()
    {
        Assert.That(Census.Identity, Is.EqualTo(new Census { Lowest = int.MaxValue, Highest = float.NegativeInfinity, Odds = 1, AllEven = true }));
        using var world = Pointed(10_000);
        world.AddSystem<ParallelCensus>();
        world.Update();
        var census = world.Census;
        Assert.That((census.Count, census.Total, census.Lowest, census.Highest), Is.EqualTo((10_000, 9_999L * 10_000 / 2, 0, 9_999f)));
        Assert.That((census.Odds, census.AllEven, census.AnyTen), Is.EqualTo((Math.Pow(0.5, 100), false, true)));

        using var empty = new World(); // no rows: the identity
        empty.AddSystem<ParallelCensus>();
        empty.Update();
        Assert.That(empty.Census, Is.EqualTo(Census.Identity));
    }

    [Test]
    public void ASerialPassReplacesItsSingleton()
    {
        using var world = Pointed(1000);
        world.GetOrAddScores() = new Scores { Count = 7, Sum = 7 };
        world.AddSystem<SerialScores>();
        world.Update();
        Assert.That((world.Scores.Count, world.Scores.Sum), Is.EqualTo((1000, 999L * 1000 / 2)));
        world.Update(); // not accumulated across passes: each pass's result replaces the last
        Assert.That((world.Scores.Count, world.Scores.Sum), Is.EqualTo((1000, 999L * 1000 / 2)));
    }

    [Test]
    public void APassAddsAMissingSingletonAndAnEmptyPassWritesTheIdentity()
    {
        using var world = new World();
        world.AddSystem<ParallelBounds>();
        world.Update();
        Assert.That(world.HasBounds2, Is.True);
        Assert.That(world.Bounds2, Is.EqualTo(Bounds2.Identity));
    }

    [Test]
    public void ParallelIntegerReductionsAreExactOnEveryRun()
    {
        const int count = World.MaxChunkSize * 5 + 123;
        using var world = Pointed(count);
        world.AddSystem<ParallelScores>();
        for (int run = 0; run < 300; run++)
        {
            world.Update();
            if (world.Scores.Count != count || world.Scores.Sum != (long)(count - 1) * count / 2)
                Assert.Fail($"run {run}: {world.Scores.Count} rows, sum {world.Scores.Sum}");
        }
    }

    [Test]
    public void AParallelBoundingBoxMatchesASerialScan()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var random = new Random(5);
        var entities = new Entity[50_000];
        world.CreateEntities(entities, new Spot(0, 0));
        var expected = Bounds2.Identity;
        foreach (var e in entities)
        {
            var spot = new Spot(random.NextSingle() * 2000 - 1000, random.NextSingle() * 500 - 250);
            e.Spot = spot;
            expected = Bounds2.Combine(expected, new Bounds2 { MinX = spot.X, MaxX = spot.X, MinY = spot.Y, MaxY = spot.Y });
        }

        world.AddSystem<ParallelBounds>();
        for (int run = 0; run < 100; run++)
        {
            world.Update();
            Assert.That(world.Bounds2, Is.EqualTo(expected));
        }
    }

    [Test]
    public void PartialResultsCombineInRowOrder()
    {
        // Several tables: chunks of 64 rows each, run by any thread, combined as the rows come.
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var first = new Entity[20_000];
        var second = new Entity[30_000];
        world.CreateEntities(first, new Points(0));
        world.CreateEntities(second, new Points(0), new Spot(0, 0));
        int n = 0;
        foreach (var e in first) e.Points = new Points(n++);
        foreach (var e in second) e.Points = new Points(n++);
        world.AddSystem<SerialEnds>();
        world.Update();
        var serial = world.Ends2;
        world.RemoveSystem<SerialEnds>();
        world.AddSystem<ParallelEnds>();
        for (int run = 0; run < 200; run++)
        {
            world.Update();
            Assert.That(world.Ends2, Is.EqualTo(serial));
        }
    }

    [Test]
    public void AFloatReductionWithFixedChunksDoesNotDependOnTheThreads() => SameMassOnAnyThreads<FixedChunkMass>(100_000);

    /// <summary>
    /// Without ChunkSize too: a pass that merges cuts its chunks from the row count alone, so a float sum is the same
    /// bits at 1 to 8 threads, on every run, whether the runner wakes helpers or runs alone. Table sizes below the floor
    /// by bytes (World.MinChunkBytes of a 4-byte row: one chunk), past it, and past the cap of a chunk.
    /// </summary>
    [TestCase(5_000)]
    [TestCase(20_000)]
    [TestCase(100_000)]
    [TestCase(400_000)]
    public void AFloatReductionDoesNotDependOnTheThreads(int rows) => SameMassOnAnyThreads<DefaultChunkMass>(rows);

    private static void SameMassOnAnyThreads<TSystem>(int rows) where TSystem : struct, allows ref struct
    {
        float? expected = null;
        foreach (int threads in new[] { 1, 2, 3, 4, 8 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            var random = new Random(11);
            var entities = new Entity[rows];
            world.CreateEntities(entities, new Weight(0));
            foreach (var e in entities) e.Weight = new Weight(random.NextSingle() * 1000);
            world.AddSystem<TSystem>();
            for (int run = 0; run < 50; run++)
            {
                world.Update();
                expected ??= world.WeightSum.Total;
                Assert.That(world.WeightSum.Total, Is.EqualTo(expected.Value), $"{threads} threads, run {run}");
            }
        }
    }

    [Test]
    public void AReductionNextToAnOptionalComponentRunsOverRuns()
    {
        using var world = Pointed(5000);
        var bonus = new Entity[100];
        world.CreateEntities(bonus, new Points(1), new Weight(2));
        world.AddSystem<ScoresWithBonus>();
        world.Update();
        Assert.That((world.Scores.Count, world.Scores.Sum), Is.EqualTo((5100, 4999L * 5000 / 2 + 300)));
    }

    [Test]
    public void ARunnerReducesIntoItsSingleton()
    {
        using var world = Pointed(World.MaxChunkSize * 3);
        for (int run = 0; run < 20; run++)
        {
            Runners.Score(world);
            Assert.That(world.Scores.Sum, Is.EqualTo((long)(World.MaxChunkSize * 3 - 1) * World.MaxChunkSize * 3 / 2));
        }
    }

    [Test]
    public void AReductionWritesItsSingletonForTheScheduler()
    {
        using var world = new World(new WorldOptions { ParallelSystems = true });
        world.AddSystem<ParallelScores>();
        world.AddSystem<ReadsScores>();
        world.AddSystem<ParallelBounds>();
        var schedule = world.DescribeSchedule().ToString();
        // The reader of Scores waits for its reduction; the box shares the reduction's stage.
        Assert.That(world.DescribeSchedule().Groups[0].Stages.Length, Is.EqualTo(2), schedule);
    }

    [Test]
    public void AParallelReductionDoesNotAllocateAfterItsFirstPass()
    {
        using var world = Pointed(World.MaxChunkSize * 4);
        world.AddSystem<ParallelScores>();
        Assert.That(Allocations.Steady(world.Update, 10, 300), Is.Zero);
    }

    /// <summary>
    /// A total: [Accumulate] combines each pass's result into the world's value, and [Sum] on the struct sums every
    /// field without an attribute of its own.
    /// </summary>
    [Accumulate, Sum]
    public partial struct Grand : ISingletonComponent
    {
        public long Count;
        public long Sum;
        [Max] public int Highest;
    }

    /// <summary>The same total written by hand: one value every row adds to (what [Accumulate] replaces).</summary>
    public struct HandTotals : ISingletonComponent
    {
        public long Count;
        public long Sum;
        public int Highest;
    }

    /// <summary>A total that is not commutative: the world's value comes first, then the pass's.</summary>
    [Accumulate]
    public struct EndsTotal : ISingletonComponent, IReduction<EndsTotal>
    {
        public int First, Last;
        public bool Any;

        public static EndsTotal Identity => default;
        public static EndsTotal Combine(EndsTotal left, EndsTotal right) =>
            !left.Any ? right : !right.Any ? left : new EndsTotal { First = left.First, Last = right.Last, Any = true };
    }

    [EcsSystem]
    public ref struct SerialTotals
    {
        [ForEach]
        static void Add(in Points points, ref Reduce<Grand> totals)
        {
            totals.Value.Count++;
            totals.Value.Sum += points.Value;
            totals.Value.Highest = Math.Max(totals.Value.Highest, points.Value);
        }
    }

    [EcsSystem]
    public ref struct ParallelTotals
    {
        [ForEach(Parallel = true, ChunkSize = 64)]
        static void Add(in Points points, ref Reduce<Grand> totals)
        {
            totals.Value.Count++;
            totals.Value.Sum += points.Value;
            totals.Value.Highest = Math.Max(totals.Value.Highest, points.Value);
        }
    }

    [EcsSystem]
    public ref struct HandWrittenTotals
    {
#pragma warning disable EECS086 // the hand-written side of the comparison with Reduce<T>
        [ForEach]
        static void Add(in Points points, ref HandTotals totals)
        {
            totals.Count++;
            totals.Sum += points.Value;
            totals.Highest = Math.Max(totals.Highest, points.Value);
        }
#pragma warning restore EECS086
    }

    [EcsSystem]
    public ref struct ParallelEndsTotal
    {
        [ForEach(Parallel = true, ChunkSize = 64)]
        static void Visit(in Points points, ref Reduce<EndsTotal> ends) =>
            ends.Combine(new EndsTotal { First = points.Value, Last = points.Value, Any = true });
    }

    public static class TotalRunners
    {
        [ForEach(Parallel = true)]
        public static void Add(in Points points, ref Reduce<Grand> totals) => totals.Value.Sum += points.Value;
    }

    [Test]
    public void AStructAttributeCombinesTheFieldsWithoutTheirOwn()
    {
        Assert.That(Grand.Identity, Is.EqualTo(new Grand { Highest = int.MinValue }));
        Assert.That(Grand.Combine(new Grand { Count = 1, Sum = 2, Highest = 9 }, new Grand { Count = 3, Sum = 4, Highest = 5 }),
            Is.EqualTo(new Grand { Count = 4, Sum = 6, Highest = 9 }));
    }

    [TestCase(1, false)]
    [TestCase(4, false)]
    [TestCase(1, true)]
    [TestCase(4, true)]
    public void AnAccumulatedTotalIsTheHandWrittenOneBitForBit(int threads, bool parallel)
    {
        using var world = Pointed(World.MaxChunkSize * 2 + 77, threads);
        var more = new Entity[300];
        world.CreateEntities(more, new Points(0), new Spot(0, 0)); // a second table
        for (int i = 0; i < more.Length; i++) more[i].Points = new Points(-i * 3);
        world.GetOrAddSingleton<HandTotals>() = new HandTotals { Highest = int.MinValue };
        if (parallel) world.AddSystem<ParallelTotals>();
        else world.AddSystem<SerialTotals>();
        world.AddSystem<HandWrittenTotals>();
        Assert.That(world.HasGrand, Is.False);
        for (int run = 0; run < 20; run++)
        {
            world.Update();
            var hand = world.GetSingleton<HandTotals>();
            Assert.That(world.Grand, Is.EqualTo(new Grand { Count = hand.Count, Sum = hand.Sum, Highest = hand.Highest }), $"run {run}");
        }
    }

    [Test]
    public void AnAccumulatedTotalStartsFromTheWorldsValue()
    {
        using var world = Pointed(1000);
        world.GetOrAddGrand() = new Grand { Count = 7, Sum = 7, Highest = 5000 };
        world.AddSystem<SerialTotals>();
        world.Update();
        world.Update();
        Assert.That(world.Grand, Is.EqualTo(new Grand { Count = 2007, Sum = 7 + 999L * 1000, Highest = 5000 }));

        using var empty = new World(); // no rows: the identity, added to nothing
        empty.AddSystem<ParallelTotals>();
        empty.Update();
        Assert.That(empty.Grand, Is.EqualTo(Grand.Identity));
    }

    [Test]
    public void AnAccumulatedTotalCombinesTheWorldsValueFirst()
    {
        using var world = Pointed(10_000);
        world.GetOrAddSingleton<EndsTotal>() = new EndsTotal { First = -5, Last = -5, Any = true };
        world.AddSystem<ParallelEndsTotal>();
        for (int run = 0; run < 50; run++)
        {
            world.Update();
            Assert.That(world.GetSingleton<EndsTotal>(), Is.EqualTo(new EndsTotal { First = -5, Last = 9_999, Any = true }), $"run {run}");
        }
    }

    [Test]
    public void RunnersAndLambdaPassesAccumulateToo()
    {
        using var world = Pointed(World.MaxChunkSize * 3);
        long pass = (long)(World.MaxChunkSize * 3 - 1) * World.MaxChunkSize * 3 / 2;
        TotalRunners.Add(world);
        TotalRunners.Add(world);
        Assert.That(world.Grand.Sum, Is.EqualTo(2 * pass));
        world.ForEachParallel(static (in Points points, ref Reduce<Grand> totals) => totals.Value.Sum += points.Value);
        Assert.That(world.Grand.Sum, Is.EqualTo(3 * pass));
    }

    [Test]
    public void AnAccumulatedTotalDoesNotAllocateAfterItsFirstPass()
    {
        using var world = Pointed(World.MaxChunkSize * 4);
        world.AddSystem<ParallelTotals>();
        world.AddSystem<SerialTotals>();
        Assert.That(Allocations.Steady(world.Update, 10, 300), Is.Zero);
    }

    /// <summary>
    /// A parallel pass over one table of at most 64 rows is one chunk whatever its rows cost: it runs on the calling
    /// thread without being cut, and its result is still the serial one (the partial result combined into the identity,
    /// in row order) on any thread count, with nothing allocated.
    /// </summary>
    [Test]
    public void AParallelReductionOverOneSmallTableIsTheSerialOne()
    {
        foreach (int threads in new[] { 1, 4 })
        foreach (int rows in new[] { 1, 37, 64, 65, 200 })
        {
            using var world = Pointed(rows, threads);
            world.AddSystem<SerialEnds>();
            world.Update();
            var serial = world.Ends2;
            world.RemoveSystem<SerialEnds>();
            world.AddSystem<ParallelEnds>();
            for (int run = 0; run < 3; run++)
            {
                world.Update();
                Assert.That(world.Ends2, Is.EqualTo(serial), $"{rows} rows on {threads} threads, run {run}");
            }

            Runners.Score(world);
            Assert.That((world.Scores.Count, world.Scores.Sum), Is.EqualTo((rows, (long)(rows - 1) * rows / 2)), $"{rows} rows, an entry point");
        }

        using var small = Pointed(40);
        small.AddSystem<ParallelEnds>();
        Assert.That(Allocations.Steady(small.Update, 50, 100), Is.Zero);
    }

    /// <summary>
    /// A pass that merges is cut by count, so rows that fit one of its chunks (<see cref="World.MinChunkBytes"/> of the
    /// columns it reads: 8,192 rows of a 4-byte Weight) are its serial pass: run on the calling thread without being cut
    /// (no chunks: the pass's chunked work is never made), the same float bits as the method with Parallel = false, on
    /// 1 and 4 threads. One row more is cut into two chunks.
    /// </summary>
    [TestCase(1_000)]
    [TestCase(8_192)]
    [TestCase(8_193)]
    public void AParallelReductionWithinOneChunkIsItsSerialPass(int rows)
    {
        foreach (int threads in new[] { 1, 4 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            var random = new Random(5);
            var entities = new Entity[rows];
            world.CreateEntities(entities, new Weight(0));
            foreach (var e in entities) e.Weight = new Weight(random.NextSingle() * 1000);
            world.AddSystem<SerialMass>();
            world.Update();
            float serial = world.WeightSum.Total;
            world.RemoveSystem<SerialMass>();
            world.AddSystem<DefaultChunkMass>();
            for (int run = 0; run < 3; run++)
            {
                world.Update();
                Assert.That(world.WeightSum.Total, Is.EqualTo(serial), $"{rows} rows on {threads} threads, run {run}");
            }

            var works = (World.ParallelWork[])typeof(World).GetField("_parallelWork", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
            Assert.That(Array.Exists(works, w => w != null), Is.EqualTo(rows > 8_192), $"{rows} rows cut into chunks on {threads} threads");
        }
    }

    /// <summary>
    /// A merging pass whose work chose to run alone walks its chunks in place (no cut kept, no runner), each chunk's
    /// partial result merged as it ends: the same chunks combined in the same order, so the float sum keeps the bits of
    /// the cut on one thread, run after run, and allocates nothing. The choice is driven with fixed times, as the
    /// runner's tests do.
    /// </summary>
    [Test]
    public void AMergingPassRunAloneKeepsTheBitsOfItsCut()
    {
        const int rows = 20_000; // three chunks of 8,192 rows of a 4-byte Weight
        float cut = 0;
        foreach (int threads in new[] { 1, 4 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            var random = new Random(7);
            var entities = new Entity[rows];
            world.CreateEntities(entities, new Weight(0));
            foreach (var e in entities) e.Weight = new Weight(random.NextSingle() * 1000);
            world.AddSystem<DefaultChunkMass>();
            world.Update();
            if (threads == 1)
            {
                cut = world.WeightSum.Total; // the chunks one after the other on the caller (no runner on one thread)
                continue;
            }

            var works = (World.ParallelWork[])typeof(World).GetField("_parallelWork", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
            var work = Array.Find(works, w => w != null)!;
            while (!work.Alone)
            {
                // Helpers no faster than their items' summed time: the work moves alone (D22's rule).
                bool helpers = work.Wide(out bool sample);
                if (helpers && sample) work.Took(true, 1_000, 1_000);
                else if (!helpers) work.Took(false, 1_000, 0);
            }

            for (int run = 0; run < 8; run++) // within the period before its next probe with helpers
            {
                world.Update();
                Assert.That(world.WeightSum.Total, Is.EqualTo(cut), $"run {run}");
                Assert.That(work.Alone, Is.True);
            }

            Assert.That(Allocations.Steady(world.Update, 10, 300), Is.Zero); // alone, its probes and back
        }
    }

    /// <summary>The entity with the fewest points ([MinBy], MINLOC): the generator writes Identity and Combine.</summary>
    public partial record struct Least(EntityId Holder, [MinBy] int Score) : ISingletonComponent;

    /// <summary>The entity with the heaviest weight, a float key ([MaxBy]): a NaN never replaces another.</summary>
    public partial struct Heaviest : ISingletonComponent
    {
        public EntityId Holder;
        [MaxBy] public float Weight;
    }

    /// <summary>The fewest points of every pass so far ([Accumulate]): an earlier pass keeps a tie.</summary>
    [Accumulate]
    public partial record struct Fewest(EntityId Holder, [MinBy] int Score) : ISingletonComponent;

    [EcsSystem]
    public ref struct FindLeast
    {
        [ForEach(Parallel = true, ChunkSize = 256)]
        static void Find(Entity entity, in Points points, ref Reduce<Least> least)
        {
            if (points.Value < least.Value.Score) least.Value = new Least(entity.Id, points.Value);
        }
    }

    [EcsSystem]
    public ref struct FindHeaviest
    {
        [ForEach(Parallel = true, ChunkSize = 256)]
        static void Find(Entity entity, in Weight weight, ref Reduce<Heaviest> heaviest)
        {
            if (weight.Value > heaviest.Value.Weight) heaviest.Value = new Heaviest { Holder = entity.Id, Weight = weight.Value };
        }
    }

    [EcsSystem]
    public ref struct FindFewest
    {
        [ForEach(Parallel = true, ChunkSize = 256)]
        static void Find(Entity entity, in Points points, ref Reduce<Fewest> fewest)
        {
            if (points.Value < fewest.Value.Score) fewest.Value = new Fewest(entity.Id, points.Value);
        }
    }

    /// <summary>
    /// A kept row is the first of the lowest in row order, as one thread finds it: ties across chunks keep the earlier
    /// chunk's row, on 1 and 4 threads alike, and the pass allocates nothing after its first.
    /// </summary>
    [Test]
    public void AKeptRowIsTheFirstOfTheLowestOnAnyThreadCount()
    {
        int rows = World.MaxChunkSize * 4;
        foreach (int threads in new[] { 1, 4 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            var entities = new Entity[rows];
            world.CreateEntities(entities, new Points(0));
            for (int i = 0; i < rows; i++) entities[i].Points = new Points(3 + i % 97);
            foreach (int tie in new[] { 500, World.MaxChunkSize + 7, rows - 1 }) entities[tie].Points = new Points(1);
            world.AddSystem<FindLeast>();
            for (int run = 0; run < 3; run++)
            {
                world.Update();
                Assert.That(world.Least, Is.EqualTo(new Least(entities[500].Id, 1)), $"{threads} threads, run {run}");
            }

            entities[500].Points = new Points(2);                                  // the next tie, in a later chunk
            world.Update();
            Assert.That(world.Least, Is.EqualTo(new Least(entities[World.MaxChunkSize + 7].Id, 1)), $"{threads} threads");

            Assert.That(Allocations.Steady(world.Update, 20, 100), Is.Zero, $"{threads} threads");
        }
    }

    public static class KeptRows
    {
        // The vector loop (the key and the row per lane, Kernel.KeptRowWrite) against the method row by row.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Least(Entity entity, in Points points, ref Reduce<Least> least)
        {
            if (points.Value < least.Value.Score) least.Value = new Least(entity.Id, points.Value);
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void LeastRows(Entity entity, in Points points, ref Reduce<Least> least)
        {
            if (points.Value < least.Value.Score) least.Value = new Least(entity.Id, points.Value);
        }

        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Heaviest(Entity entity, in Weight weight, ref Reduce<Heaviest> heaviest)
        {
            if (heaviest.Value.Weight < weight.Value) heaviest.Value = new Heaviest { Weight = weight.Value, Holder = entity.Id };
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void HeaviestRows(Entity entity, in Weight weight, ref Reduce<Heaviest> heaviest)
        {
            if (heaviest.Value.Weight < weight.Value) heaviest.Value = new Heaviest { Weight = weight.Value, Holder = entity.Id };
        }
    }

    /// <summary>
    /// A kept row through the vector loop is the row the method keeps row by row: many ties (the earliest row wins,
    /// across lanes and vectors), NaN and -0 / +0 keys, rows in several tables, rows without the key's component,
    /// every length around the vector's width.
    /// </summary>
    [TestCase(1), TestCase(7), TestCase(16), TestCase(33), TestCase(100), TestCase(1000), TestCase(5000)]
    public void AKeptRowOfTheVectorLoopIsTheMethods(int rows)
    {
        using var a = new World();
        using var b = new World();
        var random = new Random(rows);
        var xs = new Entity[rows];
        var ys = new Entity[rows];
        for (int i = 0; i < rows; i++)
        {
            var (points, weight) = (new Points(random.Next(-5, 5)), new Weight(random.Next(6) switch { 0 => float.NaN, 1 => -0f, 2 => 0f, _ => random.Next(-3, 3) }));
            xs[i] = a.CreateEntity(points, weight);
            ys[i] = b.CreateEntity(points, weight);
            if (i % 5 == 2) // a second table
            {
                xs[i].Set(new Spot(1, 2));
                ys[i].Set(new Spot(1, 2));
            }
            if (i % 7 == 3) // a row without the key's component: in neither pass
            {
                xs[i].Remove<Points>();
                ys[i].Remove<Points>();
            }
        }
        for (int round = 0; round < 2; round++)
        {
            KeptRows.Least(a);
            KeptRows.LeastRows(b);
            KeptRows.Heaviest(a);
            KeptRows.HeaviestRows(b);
            int at = a.Least.Holder.Index, bt = b.Least.Holder.Index;
            Assert.That(a.Least.Score, Is.EqualTo(b.Least.Score), $"round {round}");
            Assert.That(a.Least.Holder, Is.EqualTo(b.Least.Holder), $"round {round}: row {at} instead of {bt}");
            Assert.That(a.Heaviest.Holder, Is.EqualTo(b.Heaviest.Holder), $"round {round}");
            Assert.That(BitConverter.SingleToInt32Bits(a.Heaviest.Weight), Is.EqualTo(BitConverter.SingleToInt32Bits(b.Heaviest.Weight)), $"round {round}");
            if (round == 0) // a later tie must not win; an earlier, lower one must
                for (int i = rows - 1; i >= 0; i -= 3)
                    if (xs[i].Has<Points>())
                    {
                        xs[i].Points = new Points(-5);
                        ys[i].Points = new Points(-5);
                    }
        }
    }

    [Test]
    public void AKeptRowSkipsNaNAndAnEmptyPassKeepsTheIdentity()
    {
        foreach (int threads in new[] { 1, 4 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            world.AddSystem<FindHeaviest>();
            world.Update();
            Assert.That(world.Heaviest, Is.EqualTo(new Heaviest { Weight = float.NegativeInfinity }), "no rows: the identity");

            var entities = new Entity[World.MaxChunkSize * 3];
            world.CreateEntities(entities, new Weight(0));
            for (int i = 0; i < entities.Length; i++) entities[i].Weight = new Weight(i % 3 == 0 ? float.NaN : i % 50);
            world.Update();
            Assert.That(world.Heaviest, Is.EqualTo(new Heaviest { Holder = entities[49].Id, Weight = 49 }), $"{threads} threads");
        }
    }

    [Test]
    public void AnAccumulatedKeptRowKeepsTheEarlierPassOnATie()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        var entities = new Entity[World.MaxChunkSize * 2];
        world.CreateEntities(entities, new Points(0));
        for (int i = 0; i < entities.Length; i++) entities[i].Points = new Points(10 + i % 13);
        world.AddSystem<FindFewest>();
        world.Update();
        Assert.That(world.Fewest, Is.EqualTo(new Fewest(entities[0].Id, 10)));

        entities[0].Points = new Points(50);                                         // tied at 10 by a later row: the record stays
        world.Update();
        Assert.That(world.Fewest, Is.EqualTo(new Fewest(entities[0].Id, 10)));

        entities[77].Points = new Points(4);                                         // a lower one replaces it
        world.Update();
        Assert.That(world.Fewest, Is.EqualTo(new Fewest(entities[77].Id, 4)));
    }
}
