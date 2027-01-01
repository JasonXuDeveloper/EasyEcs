using System;
using System.Linq;
using Nino.Core;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// <see cref="Emit{T}"/>: a [ForEach] pass appends records to a list per chunk (per pass on one thread), joined in chunk
/// order into the <see cref="Emitted{T}"/> singleton when the pass ends.
/// </summary>
public class EmitTests
{
    public record struct Attack(int Power) : IComponent;
    public record struct Aim(EntityId Target) : IComponent;
    public record struct Hp(int Value) : IComponent;

    /// <summary>A hit: who takes it and how much (the scenario of a parallel combat pass, applied after it).</summary>
    public record struct Hit(EntityId Target, int Amount);

    /// <summary>An area-of-interest packet: who sees whom.</summary>
    public record struct Seen(EntityId Viewer, EntityId Subject);

    [EcsSystem]
    public ref struct ParallelStrikes
    {
        [ForEach(Parallel = true, ChunkSize = 64, SimdMode = SimdMode.Off)]
        static void Strike(in Attack attack, in Aim aim, Emit<Hit> hits)
        {
            if (attack.Power % 3 != 0) hits.Add(new Hit(aim.Target, attack.Power)); // some rows emit nothing
            if (attack.Power % 5 == 0) hits.Add(new Hit(aim.Target, 1)); // some emit twice
        }
    }

    [EcsSystem]
    public ref struct SerialStrikes
    {
        [ForEach(SimdMode = SimdMode.Off)]
        static void Strike(in Attack attack, in Aim aim, Emit<Hit> hits)
        {
            if (attack.Power % 3 != 0) hits.Add(new Hit(aim.Target, attack.Power));
            if (attack.Power % 5 == 0) hits.Add(new Hit(aim.Target, 1));
        }
    }

    /// <summary>The serial system the records are data for: applies each hit, then clears them.</summary>
    [EcsSystem, UpdateAfter<ParallelStrikes>]
    public ref struct ApplyHits
    {
        [Drain]
        static void Apply(in Hit hit, World world)
        {
            if (world.TryGetEntity(hit.Target, out var target)) target.Hp.Value -= hit.Amount;
        }
    }

    [EcsSystem]
    public ref struct ReadsHits
    {
        [ForEach]
        static void Read(ref Hp hp, in Emitted<Hit> hits) => hp.Value = hits.Items.Count;
    }

    public static class Runners
    {
        [ForEach(Parallel = true, SimdMode = SimdMode.Off)]
        public static void Strike(in Attack attack, in Aim aim, Emit<Hit> hits) => hits.Add(new Hit(aim.Target, attack.Power));

        [ForEach(Parallel = true, ChunkSize = 64, SimdMode = SimdMode.Off)]
        public static void Look(Entity viewer, in Aim aim, Emit<Seen> seen, Emit<Hit> hits)
        {
            seen.Add(new Seen(viewer.Id, aim.Target));
            hits.AddRange(new Hit(aim.Target, 1), new Hit(aim.Target, 2));
        }
    }

    /// <summary>Attackers over two tables, aiming at <paramref name="targets"/> targets.</summary>
    private static (World World, Entity[] Targets) Fight(int attackers, int targets, int threads)
    {
        var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
        var aimed = new Entity[targets];
        world.CreateEntities(aimed, new Hp(1_000_000));
        var first = new Entity[attackers / 2];
        var second = new Entity[attackers - attackers / 2];
        world.CreateEntities(first, new Attack(0), new Aim(default));
        world.CreateEntities(second, new Attack(0), new Aim(default), new Hp(0));
        int n = 0;
        foreach (var e in first) e.Set(new Attack(n), new Aim(aimed[n++ % targets].Id));
        foreach (var e in second) e.Set(new Attack(n), new Aim(aimed[n++ % targets].Id));
        return (world, aimed);
    }

    private static Hit[] Expected(int attackers, Entity[] targets)
    {
        var hits = new System.Collections.Generic.List<Hit>();
        for (int n = 0; n < attackers; n++)
        {
            var target = targets[n % targets.Length].Id;
            if (n % 3 != 0) hits.Add(new Hit(target, n));
            if (n % 5 == 0) hits.Add(new Hit(target, 1));
        }

        return hits.ToArray();
    }

    [Test]
    public void AParallelPassEmitsInRowOrderForAnyThreadCount()
    {
        const int attackers = 20_000;
        foreach (int threads in new[] { 1, 2, 3, 4, 8 })
        {
            var (world, targets) = Fight(attackers, 37, threads);
            using (world)
            {
                var expected = Expected(attackers, targets);
                world.AddSystem<ParallelStrikes>();
                for (int run = 0; run < 30; run++)
                {
                    world.Update();
                    ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
                    Assert.That(hits.AsReadOnlySpan().SequenceEqual(expected), Is.True, $"{threads} threads, run {run}: {hits.Count} hits");
                    hits.Clear();
                }
            }
        }
    }

    [Test]
    public void ASerialPassEmitsWhatTheParallelOneDoes()
    {
        const int attackers = 5000;
        var (world, targets) = Fight(attackers, 10, 4);
        using (world)
        {
            world.AddSystem<SerialStrikes>();
            world.Update();
            Assert.That(world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(Expected(attackers, targets)), Is.True);
        }
    }

    [Test]
    public void PassesAppendUntilTheirReaderClears()
    {
        const int attackers = 3000;
        var (world, targets) = Fight(attackers, 10, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.Update();
            world.Update();
            var once = Expected(attackers, targets);
            ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
            Assert.That(hits.Count, Is.EqualTo(once.Length * 2));
            Assert.That(hits.AsReadOnlySpan()[once.Length..].SequenceEqual(once), Is.True);
        }
    }

    [Test]
    public void ASerialSystemAppliesTheRecords()
    {
        const int attackers = 10_000;
        var (world, targets) = Fight(attackers, 7, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.AddSystem<ApplyHits>();
            var expected = new int[targets.Length];
            foreach (var hit in Expected(attackers, targets))
                expected[Array.FindIndex(targets, t => t.Id == hit.Target)] += hit.Amount;
            for (int run = 1; run <= 3; run++)
            {
                world.Update();
                for (int i = 0; i < targets.Length; i++) Assert.That(targets[i].Hp.Value, Is.EqualTo(1_000_000 - run * expected[i]));
                Assert.That(world.GetSingleton<Emitted<Hit>>().Items.Count, Is.Zero);
            }
        }
    }

    [Test]
    public void APassWithNoRowsAddsAnEmptySingleton()
    {
        using var world = new World();
        world.AddSystem<ParallelStrikes>();
        world.Update();
        Assert.That(world.HasSingleton<Emitted<Hit>>(), Is.True);
        Assert.That(world.GetSingleton<Emitted<Hit>>().Items.Count, Is.Zero);
    }

    [Test]
    public void ARunnerEmitsSeveralKindsOfRecords()
    {
        var (world, targets) = Fight(World.MaxChunkSize, 5, 4);
        using (world)
        {
            Runners.Look(world);
            ref var seen = ref world.GetSingleton<Emitted<Seen>>().Items;
            ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
            Assert.That((seen.Count, hits.Count), Is.EqualTo((World.MaxChunkSize, World.MaxChunkSize * 2)));
            for (int i = 0; i < seen.Count; i++)
            {
                Assert.That(hits[2 * i].Target, Is.EqualTo(seen[i].Subject));
                Assert.That((hits[2 * i].Amount, hits[2 * i + 1].Amount), Is.EqualTo((1, 2)));
            }
            seen.Clear(); // the reader clears what it applied (EECS092)
            hits.Clear();
        }
    }

    [Test]
    public void TheEmitterWritesItsSingletonForTheScheduler()
    {
        using var world = new World(new WorldOptions { ParallelSystems = true });
        world.AddSystem<ParallelStrikes>();
        world.AddSystem<ReadsHits>();
        var stages = world.DescribeSchedule().Groups[0].Stages;
        Assert.That(stages.Length, Is.EqualTo(2), world.DescribeSchedule().ToString()); // the reader waits for the emitter
    }

    [Test]
    public void SnapshotsCopyTheRecords()
    {
        var (world, targets) = Fight(2000, 4, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.Update();
            var before = world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().ToArray();
            var snapshot = world.Capture();
            world.Update(); // appends into the live list only
            Assert.That(world.GetSingleton<Emitted<Hit>>().Items.Count, Is.EqualTo(before.Length * 2));
            world.Restore(snapshot);
            Assert.That(world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(before), Is.True);
        }
    }

    [Test]
    public void ReplaysFromASnapshotDoNotAllocate()
    {
        var (world, _) = Fight(World.MaxChunkSize * 4, 16, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.AddSystem<ApplyHits>();
            for (int i = 0; i < 30; i++) world.Update();
            var snapshot = world.Capture();                       // the records cleared: the copy holds none

            void Replay()
            {
                for (int i = 0; i < 10; i++)
                {
                    world.Update();
                    world.Restore(snapshot);                      // the singleton keeps its list, emptied
                }
            }

            Replay();
            Assert.That(Allocations.Of(Replay), Is.Zero);
        }
    }

    [Test]
    public void SavesWriteTheRecords()
    {
        var (world, _) = Fight(2000, 4, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.Update();
            var output = new NinoArrayBufferWriter();
            world.Save(output);
            using var loaded = new World();
            loaded.Load(output.WrittenSpan);
            Assert.That(loaded.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan()
                .SequenceEqual(world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan()), Is.True);
        }
    }

    [Test]
    public void ParallelEmitsDoNotAllocateAfterWarmUp()
    {
        var (world, _) = Fight(World.MaxChunkSize * 4, 16, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.AddSystem<ApplyHits>();
            Assert.That(Allocations.Steady(world.Update, 30, 100), Is.Zero);
        }
    }

    [Test]
    public void ParallelEmitsDoNotAllocateOnHelperThreads()
    {
        // MeasureSystems adds what helper threads allocate during a pass to its system's stats.
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4, MeasureSystems = true });
        var aimed = world.CreateEntity(new Hp(0));
        world.CreateEntities(new Entity[World.MaxChunkSize * 4], new Attack(1), new Aim(aimed.Id));
        var strikes = world.AddSystem<ParallelStrikes>();
        world.AddSystem<ApplyHits>();
        Assert.That(Allocations.Steady(world.Update, 30, 100, () => strikes.Stats.TotalAllocated), Is.Zero);
    }

    // Segments: a parallel pass hands its chunks' lists to Emitted<T> (BufferStore.Segmented), joined only when the
    // records are read as one span or written; Count, Clear, [Drain] passes and ParallelFor take them in place.

    /// <summary>A trap under every eleventh attacker: an emitter on one thread between two parallel ones.</summary>
    [EcsSystem, UpdateAfter<ParallelStrikes>]
    public ref struct SerialTraps
    {
        [ForEach(SimdMode = SimdMode.Off)]
        static void Trap(in Attack attack, in Aim aim, Emit<Hit> hits)
        {
            if (attack.Power % 11 == 0) hits.Add(new Hit(aim.Target, 11));
        }
    }

    /// <summary>Heals from every seventh attacker: a second parallel emitter of the same records.</summary>
    [EcsSystem, UpdateAfter<SerialTraps>]
    public ref struct ParallelHeals
    {
        [ForEach(Parallel = true, SimdMode = SimdMode.Off)]
        static void Heal(in Attack attack, in Aim aim, Emit<Hit> hits)
        {
            if (attack.Power % 7 == 0) hits.Add(new Hit(aim.Target, -attack.Power));
        }
    }

    /// <summary>Reads the records on several threads after a parallel emitter: the pass resolving Emitted joins them first.</summary>
    [EcsSystem, UpdateAfter<ParallelStrikes>]
    public ref struct ParallelLastHit
    {
        [ForEach(Parallel = true, SimdMode = SimdMode.Off)]
        static void Read(ref Hp hp, in Emitted<Hit> hits) => hp.Value = hits.Items[hits.Items.Count - 1].Amount + hits.Items.AsReadOnlySpan()[0].Amount;
    }

    public struct Tally : ISingletonComponent
    {
        public long Total;
        public long Order;
    }

    public static class Books
    {
        [Drain]
        public static void Book(in Hit hit, ref Tally tally)
        {
            tally.Total += hit.Amount;
            tally.Order = tally.Order * 31 + hit.Amount;
        }
    }

    private struct Number : IForSpan<Hit>
    {
        public void Execute(int start, Span<Hit> items)
        {
            for (int i = 0; i < items.Length; i++) items[i] = items[i] with { Amount = start + i };
        }
    }

    /// <summary>The records of a pass whose attacker n emits <paramref name="hit"/>(n, target) when it is not null.</summary>
    private static Hit[] Rows(int attackers, Entity[] targets, Func<int, EntityId, Hit?> hit)
    {
        var hits = new System.Collections.Generic.List<Hit>();
        for (int n = 0; n < attackers; n++)
            if (hit(n, targets[n % targets.Length].Id) is { } h)
                hits.Add(h);
        return hits.ToArray();
    }

    private static bool Segmented(ref DynamicBuffer<Hit> hits) => hits.Store is { Shares: BufferStore.Segmented };

    [Test]
    public void PassesOfOneUpdateKeepTheirOrderInSegments()
    {
        const int attackers = 20_000;
        foreach (int threads in new[] { 1, 4 })
        {
            var (world, targets) = Fight(attackers, 37, threads);
            using (world)
            {
                world.AddSystem<ParallelStrikes>(); // ChunkSize = 64: more chunks than segments a list holds
                world.AddSystem<SerialTraps>();     // joins the strikes' segments, then appends in place
                world.AddSystem<ParallelHeals>();   // its chunks' lists stay segments
                var expected = Expected(attackers, targets)
                    .Concat(Rows(attackers, targets, (n, t) => n % 11 == 0 ? new Hit(t, 11) : null))
                    .Concat(Rows(attackers, targets, (n, t) => n % 7 == 0 ? new Hit(t, -n) : null)).ToArray();
                for (int run = 0; run < 5; run++)
                {
                    world.Update();
                    ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
                    Assert.That(Segmented(ref hits), Is.True, $"{threads} threads");
                    Assert.That(hits.Count, Is.EqualTo(expected.Length));
                    Assert.That(hits[expected.Length - 1], Is.EqualTo(expected[^1]));
                    Assert.That(Segmented(ref hits), Is.False); // the indexer joined them
                    Assert.That(hits.AsReadOnlySpan().SequenceEqual(expected), Is.True, $"{threads} threads, run {run}");
                    hits.Clear();
                }
            }
        }
    }

    [Test]
    public void CountAndClearLeaveTheSegmentsUncopied()
    {
        const int attackers = 20_000;
        var (world, targets) = Fight(attackers, 37, 4);
        using (world)
        {
            int expected = Rows(attackers, targets, (n, t) => n % 7 == 0 ? new Hit(t, -n) : null).Length;
            world.AddSystem<ParallelHeals>();
            void Ticks()
            {
                for (int i = 0; i < 20; i++)
                {
                    world.Update();
                    ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
                    if (!Segmented(ref hits) || hits.Count != expected) throw new AssertionException($"{hits.Count} hits");
                    hits.Clear();
                }
            }

            Ticks();
            Assert.That(Allocations.Of(Ticks), Is.Zero);
            Assert.That(world.GetSingleton<Emitted<Hit>>().Items.Capacity, Is.LessThan(expected)); // never joined
        }
    }

    [Test]
    public void ADrainWalksTheSegmentsInOrder()
    {
        const int attackers = 20_000;
        Tally? first = null;
        foreach (int threads in new[] { 1, 4 })
        {
            var (world, targets) = Fight(attackers, 37, threads);
            using (world)
            {
                world.GetOrAddSingleton<Tally>();
                world.AddSystem<ParallelStrikes>();
                world.AddSystem<ParallelHeals>();
                var expected = new Tally();
                foreach (var hit in Expected(attackers, targets).Concat(Rows(attackers, targets, (n, t) => n % 7 == 0 ? new Hit(t, -n) : null)))
                    Books.Book(in hit, ref expected);
                world.Update();
                ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
                Assert.That(Segmented(ref hits), Is.True);
                int capacity = hits.Capacity;
                Books.Book(world);
                Assert.That(world.GetSingleton<Tally>(), Is.EqualTo(expected));
                Assert.That((hits.Count, hits.Capacity), Is.EqualTo((0, capacity))); // walked in place, then cleared
                first ??= world.GetSingleton<Tally>();
                Assert.That(world.GetSingleton<Tally>(), Is.EqualTo(first)); // bit-identical at 1 and 4 threads
            }
        }
    }

    [Test]
    public void ADrainOverSegmentsDoesNotAllocate()
    {
        var (world, _) = Fight(20_000, 37, 4);
        using (world)
        {
            world.GetOrAddSingleton<Tally>();
            world.AddSystem<ParallelHeals>();
            void Ticks()
            {
                for (int i = 0; i < 10; i++)
                {
                    world.Update();
                    Books.Book(world);
                }
            }

            for (int i = 0; i < 3; i++) Ticks();
            Assert.That(Segmented(ref world.GetSingleton<Emitted<Hit>>().Items), Is.False); // cleared by the pass
            Assert.That(Allocations.Of(Ticks), Is.Zero);
        }
    }

    [Test]
    public void ParallelForRunsTheSegmentsInPlace()
    {
        const int attackers = 20_000;
        var (world, _) = Fight(attackers, 37, 4);
        using (world)
        {
            world.AddSystem<ParallelHeals>();
            world.Update();
            ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
            Assert.That(Segmented(ref hits), Is.True);
            int count = hits.Count;
            var job = new Number();
            world.ParallelFor(ref hits, ref job, chunkSize: 64); // chunks that span two segments: one call per segment
            Assert.That(Segmented(ref hits), Is.True);
            var numbered = hits.AsReadOnlySpan();
            Assert.That(numbered.Length, Is.EqualTo(count));
            for (int i = 0; i < numbered.Length; i++) Assert.That(numbered[i].Amount, Is.EqualTo(i));
        }
    }

    [Test]
    public void APassReadingTheRecordsOnSeveralThreadsFindsThemJoined()
    {
        const int attackers = 20_000;
        var (world, targets) = Fight(attackers, 37, 4);
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            world.AddSystem<ParallelLastHit>();
            var expected = Expected(attackers, targets);
            world.Update();
            foreach (var target in targets) Assert.That(target.Hp.Value, Is.EqualTo(expected[^1].Amount + expected[0].Amount));
            Assert.That(Segmented(ref world.GetSingleton<Emitted<Hit>>().Items), Is.False);
        }
    }

    [Test]
    public void SnapshotsAndSavesCopyTheSegments()
    {
        const int attackers = 20_000;
        var (world, targets) = Fight(attackers, 37, 4);
        using (world)
        {
            world.AddSystem<ParallelHeals>();
            var once = Rows(attackers, targets, (n, t) => n % 7 == 0 ? new Hit(t, -n) : null);
            world.Update();
            Assert.That(Segmented(ref world.GetSingleton<Emitted<Hit>>().Items), Is.True);
            var snapshot = world.Capture();
            var output = new NinoArrayBufferWriter();
            world.Update();
            Assert.That(Segmented(ref world.GetSingleton<Emitted<Hit>>().Items), Is.True);
            world.Save(output);
            using var loaded = new World();
            loaded.Load(output.WrittenSpan);
            Assert.That(loaded.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(once.Concat(once).ToArray()), Is.True);
            world.Update(); // segments again, which the restore drops
            world.Restore(snapshot);
            Assert.That(world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(once), Is.True);
            world.Load(output.WrittenSpan);
            Assert.That(world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(once.Concat(once).ToArray()), Is.True);
        }
    }

    [Test]
    public void WritesJoinTheSegmentsFirst()
    {
        const int attackers = 20_000;
        var (world, targets) = Fight(attackers, 37, 4);
        using (world)
        {
            world.AddSystem<ParallelHeals>();
            var once = Rows(attackers, targets, (n, t) => n % 7 == 0 ? new Hit(t, -n) : null);
            world.Update();
            ref var hits = ref world.GetSingleton<Emitted<Hit>>().Items;
            hits.Add(new Hit(default, 5));
            Assert.That(hits.AsReadOnlySpan().SequenceEqual(once.Append(new Hit(default, 5)).ToArray()), Is.True);
            world.Update();
            Assert.That(Segmented(ref hits), Is.True);
            hits.AsSpan()[0] = new Hit(default, 6); // a write: joined first
            Assert.That(hits[0], Is.EqualTo(new Hit(default, 6)));
            Assert.That(hits[once.Length], Is.EqualTo(new Hit(default, 5)));
            Assert.That(hits.AsReadOnlySpan()[(once.Length + 1)..].SequenceEqual(once), Is.True);
            hits.SetCount(1);
            hits.TrimExcess();
            Assert.That(hits.AsReadOnlySpan().ToArray(), Is.EqualTo(new[] { new Hit(default, 6) }));
        }
    }

    /// <summary>A row that emits <see cref="Sparks"/> records, into the pools of two worlds (each test has a record of its own).</summary>
    public record struct Forge(int Sparks) : IComponent;

    public record struct Spark(int Forge, int Heat);

    [EcsSystem]
    public ref struct ParallelForges
    {
        [ForEach(Parallel = true, ChunkSize = 64, SimdMode = SimdMode.Off)]
        static void Strike(in Forge forge, Emit<Spark> sparks)
        {
            for (int i = 0; i < forge.Sparks; i++) sparks.Add(new Spark(forge.Sparks, i));
        }
    }

    public record struct Lamp(int Glints) : IComponent;

    public record struct Glint(long Lamp);

    [EcsSystem]
    public ref struct ParallelLamps
    {
        [ForEach(Parallel = true, ChunkSize = 64, SimdMode = SimdMode.Off)]
        static void Shine(in Lamp lamp, Emit<Glint> glints)
        {
            for (int i = 0; i < lamp.Glints; i++) glints.Add(new Glint(i));
        }
    }

    [Test]
    public void WorldsEmittingOnTwoThreadsDoNotAllocateHoweverTheirPassesOverlap()
    {
        // Two worlds, each on a thread of its own: the small one's chunks emit little, the large one's much. The warm-up
        // runs them one after the other, so no two passes ever hold lists at the same time; the measured ticks hold
        // both worlds' records at once, and either world takes its lists first. One pool for the process met more lists held than
        // ever before, and short ones for the long chunks; which tick that is, is the threads' choice in a server and this test's here.
        using var small = Smithy(64 * 12, 1);
        using var large = Smithy(64 * 7, 9);
        using var turn = new System.Threading.SemaphoreSlim(0);
        using var done = new System.Threading.SemaphoreSlim(0);
        World ticked = null;
        bool clear = false;
        long bytes = 0;
        var thread = new System.Threading.Thread(() =>
        {
            while (true)
            {
                turn.Wait();
                if (ticked == null) return;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Tick(ticked, clear);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                done.Release();
            }
        });
        thread.Start();

        void Large(bool clears)
        {
            (ticked, clear) = (large, clears);
            turn.Release();
            done.Wait();
        }

        void Apart()
        {
            Tick(small, false);
            Tick(small, true);
            Large(false);
            Large(true);
        }

        void Together()
        {
            Tick(small, false);
            Large(false);
            Tick(small, true);
            Large(true);
            Large(false);
            Tick(small, false);
            Large(true);
            Tick(small, true);
        }

        long All() => GC.GetAllocatedBytesForCurrentThread() + bytes + Helpers(small) + Helpers(large);
        try
        {
            Allocations.WarmUp(Apart, 30);
            Assert.That(Allocations.Of(Together, All), Is.Zero);
        }
        finally
        {
            ticked = null;
            turn.Release();
            thread.Join();
        }

        // `clears`: the records of the tick before, else the tick's own pass, whose records stay.
        static void Tick(World world, bool clears)
        {
            if (clears) world.GetSingleton<Emitted<Spark>>().Items.Clear();
            else world.Update();
        }

        static long Helpers(World world)
        {
            long total = 0;
            foreach (var system in world.Systems) total += system.Stats.TotalAllocated;
            return total;
        }

        static World Smithy(int forges, int sparks)
        {
            var world = new World(new WorldOptions { MaxDegreeOfParallelism = 2, MeasureSystems = true });
            world.CreateEntities(new Entity[forges], new Forge(sparks));
            world.AddSystem<ParallelForges>();
            return world;
        }
    }

    [Test]
    public void ALongChunkFindsALongListWhicheverItGets()
    {
        // Eight chunks, one of them long. The warm-up has the first one long, each measured tick the next one: a pool whose
        // lists keep the length of the chunks they served grows the list the long chunk gets. On one thread, so that the
        // lists go round in a fixed order.
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 1 });
        var lamps = new Entity[64 * 8];
        world.CreateEntities(lamps, new Lamp(1));
        world.AddSystem<ParallelLamps>();
        int lit = 0;
        void Tick()
        {
            world.Update();
            world.GetSingleton<Emitted<Glint>>().Items.Clear();
        }

        void Next()
        {
            lamps[lit * 64].Lamp.Glints = 1;
            lit = (lit + 1) % 8;
            lamps[lit * 64].Lamp.Glints = 5_000;
            Tick();
        }

        lamps[0].Lamp.Glints = 5_000;
        Tick();
        Tick();
        Assert.That(Allocations.Of(() => { for (int i = 0; i < 16; i++) Next(); }), Is.Zero);
    }

    [Test]
    public void AWorldsListsGoWithItAndWithTrimExcess()
    {
        var (world, _) = Fight(64 * 16, 4, 1);
        WeakReference list;
        using (world)
        {
            world.AddSystem<ParallelStrikes>();
            list = Pooled(world);
            Assert.That(Collected(list), Is.False, "kept for the next pass");
            world.TrimExcess();
            Assert.That(Collected(list), Is.True, "a trim lets the free lists go");
            list = Pooled(world);
        }

        Assert.That(Collected(list), Is.True, "a disposed world holds none, nor does the process");
        GC.KeepAlive(world);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Pooled(World world)
        {
            world.Update();
            world.GetSingleton<Emitted<Hit>>().Items.Clear();
            var pool = EmitPool<Hit>.Of(world);
            var taken = pool.Take();
            pool.Return(taken);
            return new WeakReference(taken);
        }

        static bool Collected(WeakReference reference)
        {
            for (int i = 0; i < 10 && reference.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            return !reference.IsAlive;
        }
    }

    // EECS092: records nothing clears. The test compilation is a library, so the record types are internal: a public
    // one could be cleared by another assembly.
    private const string Strikes = """
        internal record struct Shot(EntityId Target, int Amount);
        public record struct Gun(int Power) : IComponent;
        public record struct Target(EntityId Id) : IComponent;
        [EcsSystem] public ref struct Fire { [ForEach] static void Pull(in Gun gun, in Target target, Emit<Shot> shots) => shots.Add(new Shot(target.Id, gun.Power)); }
        """;

    private static string[] Uncleared(string reader) =>
        GeneratorTests.Analyze([Strikes, reader]).Result.Where(d => d.Id == "EECS092").Select(d => d.GetMessage()).ToArray();

    [Test]
    public void RecordsNoCodeClearsAreReported()
    {
        var found = Uncleared("""
            public static class Host
            {
                public static void Apply(World world)
                {
                    foreach (var shot in world.GetSingleton<Emitted<Shot>>().Items)
                        if (world.TryGetEntity(shot.Target, out var target)) target.Destroy();
                }
            }
            [EcsSystem] public ref struct Fire2 { [ForEach] static void Again(in Gun gun, in Target target, Emit<Shot> shots) => shots.Add(new Shot(target.Id, 1)); }
            """);
        Assert.That(found, Is.EqualTo(new[] { "[ForEach] method 'Pull' emits Shot records, but no code clears Emitted<Shot>: each update adds its "
            + "records to all the earlier ones, so a reader applies them again and the list grows; handle "
            + "them in a [Drain] method (in Shot first), which clears them, or, in a system that reads them as one span, "
            + "clear world.GetOrAddSingleton<Emitted<Shot>>().Items once applied" })); // once per record type
    }

    [TestCase("ref var shots = ref world.GetSingleton<Emitted<Shot>>().Items; shots.Clear();")]          // through a ref local
    [TestCase("world.GetSingleton<Emitted<Shot>>().Items.Clear();")]
    [TestCase("ref var shots = ref world.GetSingleton<Emitted<Shot>>().Items; while (shots.Count > 0) shots.RemoveAtSwapBack(0);")]
    [TestCase("world.RemoveSingleton<Emitted<Shot>>();")]
    [TestCase("world.GetSingleton<Emitted<Shot>>() = default;")]
    public void AClearAnywhereIsEnough(string clear)
    {
        Assert.That(Uncleared($"public static class Host {{ public static void Send(World world) {{ {clear} }} }}"), Is.Empty);
    }

    [Test]
    public void ADrainMethodClearsItsRecords()
    {
        // The pass of a [Drain] method clears Emitted<Shot> in generated code, which the analyzer cannot see
        Assert.That(Uncleared("public static class Host { [Drain] static void Apply(in Shot shot, World world) { } }"), Is.Empty);
    }

    [Test]
    public void APublicRecordOfALibraryIsLeftToItsUsers()
    {
        var found = GeneratorTests.Analyze([Strikes.Replace("internal record struct Shot", "public record struct Shot")]).Result.Where(d => d.Id == "EECS092");
        Assert.That(found, Is.Empty);
    }

    /// <summary>
    /// A parallel pass over one table of at most 64 rows runs as its one chunk on the calling thread, uncut: its records
    /// still reach Emitted&lt;T&gt; in row order, appended after the earlier passes' (and a table of 65 rows is cut).
    /// </summary>
    [Test]
    public void AParallelPassOverOneSmallTableEmitsInRowOrder()
    {
        foreach (int threads in new[] { 1, 4 })
        foreach (int attackers in new[] { 1, 40, 64, 65 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            var aimed = new Entity[7];
            world.CreateEntities(aimed, new Hp(1_000_000));
            var rows = new Entity[attackers];
            world.CreateEntities(rows, new Attack(0), new Aim(default));
            for (int n = 0; n < attackers; n++) rows[n].Set(new Attack(n), new Aim(aimed[n % aimed.Length].Id));
            world.AddSystem<ParallelStrikes>();
            var once = Expected(attackers, aimed);
            world.Update();
            world.Update(); // the second pass appends to the first one's records
            var hits = world.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan();
            Assert.That(hits.Length, Is.EqualTo(once.Length * 2), $"{attackers} attackers on {threads} threads");
            Assert.That(hits[..once.Length].SequenceEqual(once) && hits[once.Length..].SequenceEqual(once), Is.True,
                $"{attackers} attackers on {threads} threads");
        }
    }

    [Test]
    public void AWorldEmitsOnAfterARecordListItLoaded()
    {
        const int attackers = 20_000;
        var (world, targets) = Fight(attackers, 37, 4);
        using (world)
        {
            var nothing = new NinoArrayBufferWriter();
            world.Save(nothing);
            world.AddSystem<ParallelHeals>();
            var once = Rows(attackers, targets, (n, t) => n % 7 == 0 ? new Hit(t, -n) : null);
            world.Update();
            var output = new NinoArrayBufferWriter();
            world.Save(output);
            using var loaded = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
            loaded.Load(output.WrittenSpan);
            loaded.AddSystem<ParallelHeals>();
            loaded.Update(); // after the records loaded
            Assert.That(loaded.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(once.Concat(once).ToArray()), Is.True);

            loaded.Load(nothing.WrittenSpan); // a save from before the first record
            Assert.That(loaded.HasSingleton<Emitted<Hit>>() && loaded.GetSingleton<Emitted<Hit>>().Items.Count != 0, Is.False);
            loaded.Update();
            Assert.That(loaded.GetSingleton<Emitted<Hit>>().Items.AsReadOnlySpan().SequenceEqual(once), Is.True);
        }
    }

    public record struct Vent(int Number) : IComponent;
    public record struct Puff(int Vent);

    [EcsSystem]
    public ref struct ParallelVents
    {
        [ForEach(Parallel = true, ChunkSize = 64, SimdMode = SimdMode.Off)]
        static void Blow(in Vent vent, Emit<Puff> puffs)
        {
            if (vent.Number / 64 % 5 == 3) puffs.Add(new Puff(vent.Number)); // four chunks in five emit nothing
        }
    }

    [Test]
    public void ChunksThatEmitNothingLeaveTheOthersInOrder()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        for (int i = 0; i < 64 * 40; i++) world.CreateEntity(new Vent(i));
        world.AddSystem<ParallelVents>();
        var expected = Enumerable.Range(0, 64 * 40).Where(i => i / 64 % 5 == 3).Select(i => new Puff(i));
        for (int i = 0; i < 3; i++)
        {
            world.Update();
            ref var puffs = ref world.GetSingleton<Emitted<Puff>>().Items;
            Assert.That(puffs.AsReadOnlySpan().ToArray(), Is.EqualTo(expected));
            puffs.Clear();
        }
    }
}
