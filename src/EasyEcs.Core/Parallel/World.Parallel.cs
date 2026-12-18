using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs;

// Parallel work: the systems of one stage (ParallelSystems; non-conflicting SystemAccess) and the row chunks of a
// parallel [ForEach] (ForEachParallel). Allocation-free, unlike Parallel.For (closure + state per call): the calling
// thread works through the items together with up to MaxDegreeOfParallelism - 1 reusable helpers, run by the process's
// helper threads (Workers: a fixed set, not the thread pool, so steady state starts no thread).
public sealed partial class World
{
    private Runner _systemRunner;
    private Runner _chunkRunner;

    /// <summary>
    /// Bytes the helper threads of this thread's parallel [ForEach] passes allocated, summed (only with
    /// <see cref="WorldOptions.MeasureSystems"/>): a measured run adds what grew during it to its system's
    /// <see cref="SystemStats.LastAllocated"/>. Per thread: two systems of a stage may run passes at once.
    /// </summary>
    [ThreadStatic] internal static long HelperAllocated;

    // Chunked jobs, one cached instance per job type (TypeIndex<ParallelWork, TWork>): allocated on first use only.
    private ParallelWork[] _parallelWork = [];
    private readonly Lock _parallelWorkLock = new();

    /// <summary>
    /// The most rows per chunk of a parallel [ForEach] that does not set its own (<c>chunkSize</c>) before its rows' cost
    /// is measured. Chunks hold about a quarter of each thread's share of the matching rows (at least 1,024): equal
    /// chunks finish together, and four per thread even out uneven rows. Once a run has measured the rows' cost, chunks
    /// follow it instead: four per thread, unless that makes them longer than about 25 µs (heavy rows: more, smaller
    /// chunks) or shorter than 5 µs (a short pass: fewer chunks).
    /// </summary>
    public const int MaxChunkSize = 16384;

    /// <summary>
    /// Rows per chunk for <paramref name="work"/>'s pass over <paramref name="tables"/> (over one of
    /// <paramref name="slices"/> slices of each, <see cref="QueryFilter.Slice"/>): <paramref name="chunkSize"/> rounded up
    /// to 64 when given (the caller knows better, OpenMP's <c>schedule(dynamic, n)</c>); else what the rows' measured cost
    /// gives (<see cref="ParallelWork.Rows"/>), or before any run about four chunks per thread, between 1,024 and
    /// <see cref="MaxChunkSize"/>. Always a multiple of 64: presence-bit words and change-tick words never straddle
    /// chunks. A pass that <paramref name="stamps"/> a tracked component gets a multiple of 4,096 rows unless its chunks
    /// are smaller: each block of 4,096 rows shares one change-tick summary per column (<see cref="Archetype.Blocks"/>),
    /// which chunks splitting a block share through <see cref="Archetype.OpenBlocks{T}"/>. A pass that merges partial
    /// results per chunk is cut by count instead (<see cref="MergedChunkRows(Archetype[], bool, int, int, int)"/>),
    /// whatever the threads and the cost, so its result does not depend on them.
    /// </summary>
    internal int ChunkRows(ParallelWork work, Archetype[] tables, bool stamps, int slices = 0, int chunkSize = 0)
    {
        if (chunkSize > 0) return ChunkRows(work, 0, chunkSize);
        long rows = VisitedRows(tables, slices);
        int size = ChunkRows(work, rows, 0);
        if (!stamps) return size;
        if (work.Measured) return size >= 4096 ? (size + 4095) & ~4095 : size; // small chunks of heavy rows open their blocks
        long quarter = rows / ((Helpers + 1) * 4L);
        return (int)Math.Clamp((quarter + 4095) & ~4095L, 4096, MaxChunkSize);
    }

    /// <summary>
    /// The chunk count a pass that merges per chunk (a <see cref="Reduce{T}"/>, an <see cref="Emit{T}"/>) aims at when it
    /// does not set <c>ChunkSize</c>: a constant, so its chunk boundaries depend on neither the core count nor the measured
    /// cost of a run, and a floating-point result combines the same partial results in the same order: the same bits on
    /// every machine, at every thread count and on every run (the threads only share the chunks out). Owner, L31.
    /// </summary>
    private const int MergedChunks = 64;

    /// <summary>
    /// The bytes of the columns a merging pass reads and writes that one of its chunks holds at least (owner, L32): below
    /// it a chunk's partial result, its claim and its merge cost more than its rows (a pass of cheap rows cut into 64
    /// chunks of one word ran 4 to 11 times slower). Bytes, not rows, so light rows get long chunks and heavy rows (a pair
    /// pass's rows each meet a cluster's neighbors) short ones; from the data alone, never the machine. Measured at 16, 32
    /// and 64 KB against the per-kind floors (ReduceBenchmark, EmitBenchmark, PairsBenchmark.GeneratedParallelResult).
    /// </summary>
    internal const int MinChunkBytes = 32 * 1024;

    /// <summary>
    /// Rows per chunk of a pass of <paramref name="rows"/> rows that merges per chunk, <paramref name="rowBytes"/> bytes of
    /// its columns a row: <c>max(floor, NextPowerOfTwo(rows) / <see cref="MergedChunks"/>)</c>, the floor
    /// <c>NextPowerOfTwo(<see cref="MinChunkBytes"/> / rowBytes)</c> and never below 64 (one presence word). Cut by count,
    /// never by cost (nothing for <paramref name="work"/> to learn), so its result and its chunk count, which sizes the
    /// copies it keeps, never follow how long a run took or how many threads share it. The powers of two keep the
    /// boundaries still while the rows grow a little. A pass that <paramref name="stamps"/> change ticks gets whole
    /// 4,096-row blocks. At most <see cref="MaxChunkSize"/>. A pair pass passes its rows (clusters times the cluster's size)
    /// and the bytes a row reads of its neighbors.
    /// </summary>
    internal static int MergedChunkRows(ParallelWork work, long rows, bool stamps, long rowBytes)
    {
        work.Items = 0;
        return MergedChunkRows(rows, stamps, rowBytes);
    }

    /// <summary>
    /// Rows per chunk of a pass over <paramref name="tables"/> that merges per chunk, as its cut takes them:
    /// <paramref name="chunkSize"/> rounded up to 64 when given, else <see cref="MergedChunkRows(long, bool, long)"/> of
    /// the rows it visits. Known before the cut, so a pass whose rows fit one chunk runs it without cutting
    /// (<see cref="SmallPass"/>).
    /// </summary>
    internal static int MergedChunkRows(Archetype[] tables, bool stamps, int rowBytes, int slices, int chunkSize) =>
        chunkSize > 0
            ? (int)Math.Min((chunkSize + 63L) & ~63L, int.MaxValue & ~63)
            : MergedChunkRows(VisitedRows(tables, slices), stamps, rowBytes);

    /// <summary>
    /// The chunk slots a pass over <paramref name="tables"/> takes on its first call, or when a cut outgrows them: the
    /// most chunks its cut can give while the tables keep their room (their capacity, reserved or reached), so a world
    /// that reserved its peak takes rows up to it without a pass growing the slots (a pass that merges keeps a copy of
    /// its job per slot). 0 for a pass cut by cost (<see cref="ChunkCapacity"/> bounds it). Chunks end on multiples of
    /// their size, so a table of r rows of room holds at most ceil(r / size) of them, sliced or not; the smallest size
    /// is the given <paramref name="chunkSize"/>, or for a pass that merges the floor of
    /// <see cref="MergedChunkRows(long, bool, long)"/>. Cut by count, a pass also gives at most
    /// <see cref="MergedChunks"/> (or its rows over <see cref="MaxChunkSize"/>) plus 4 per table: a slice's rows in a
    /// table are rounded to whole words (one more chunk), and each table starts and ends a chunk of its own (two
    /// more), which bounds the slots of tables of much room cut into large chunks.
    /// </summary>
    internal static int ChunkRoom(Archetype[] tables, bool merges, bool stamps, int rowBytes, int chunkSize)
    {
        if (!merges && chunkSize <= 0) return 0;
        int least = chunkSize > 0
            ? (int)Math.Min((chunkSize + 63L) & ~63L, int.MaxValue & ~63)
            : MergedChunkRows(0, stamps, rowBytes);
        long room = 0, rows = 0;
        for (int i = 0; i < tables.Length; i++)
        {
            int slots = tables[i].Slots.Length;
            rows += slots;
            room += (slots + (long)least - 1) / least;
        }

        if (chunkSize <= 0) room = Math.Min(room, Math.Max(MergedChunks, rows / MaxChunkSize + 1) + 4L * tables.Length + 1);
        return (int)Math.Min(room, Array.MaxLength);
    }

    /// <summary>The rows of <paramref name="tables"/>, about 1 / <paramref name="slices"/> of them for a sliced pass.</summary>
    private static long VisitedRows(Archetype[] tables, int slices)
    {
        long rows = 0;
        for (int i = 0; i < tables.Length; i++) rows += tables[i].Count;
        return slices > 1 ? rows / slices : rows;
    }

    private static int MergedChunkRows(long rows, bool stamps, long rowBytes)
    {
        long floor = rowBytes > 0 ? MinChunkBytes / rowBytes : 0; // 0: unknown (a hand-written pair job), one word
        floor = floor <= 64 ? 64 : (long)BitOperations.RoundUpToPowerOf2((ulong)floor);
        long size = Math.Max(floor, (long)(BitOperations.RoundUpToPowerOf2((ulong)Math.Max(rows, 1L)) / MergedChunks));
        return stamps
            ? (int)Math.Clamp((size + 4095) & ~4095L, 4096, MaxChunkSize)
            : (int)Math.Min(size, MaxChunkSize);
    }

    /// <summary>
    /// Items per chunk for <paramref name="items"/> items of <paramref name="work"/> (rows of a pass, elements of
    /// <see cref="ParallelFor{TJob}(int, ref TJob, int)"/>): <paramref name="chunkSize"/> rounded up to 64 when given, else by the items'
    /// measured cost (<see cref="ParallelWork.Rows"/>), else about four chunks per thread, a multiple of 64 between
    /// 1,024 and <see cref="MaxChunkSize"/>.
    /// </summary>
    private int ChunkRows(ParallelWork work, long items, int chunkSize)
    {
        work.Items = chunkSize > 0 ? 0 : items;
        if (chunkSize > 0) return (int)Math.Min((chunkSize + 63L) & ~63L, int.MaxValue & ~63);
        int threads = Helpers + 1;
        if (work.Rows(items, threads) is var size and > 0) return size;
        long share = items / (threads * 4L);
        return (int)Math.Clamp((share + 63) & ~63L, 1024, MaxChunkSize);
    }

    /// <summary>
    /// The chunks a pass of heavy rows is cut into at most, per thread (<see cref="ParallelWork.Rows"/>): enough to even
    /// out uneven rows, and a bound on the chunk arrays of a pass, which <see cref="ChunkCapacity"/> sizes on the first
    /// call so that a measured cost never grows them later (no allocation after the first call).
    /// </summary>
    internal const int MostChunksPerThread = 64;

    /// <summary>The chunk slots a pass that does not merge reserves on its first call: one table's chunks at most, and a few tables more.</summary>
    internal int ChunkCapacity => (Helpers + 1) * MostChunksPerThread + 8;

    /// <summary>Helpers a runner keeps (each run by one of the process's <see cref="Workers"/>): the calling thread is the other one.</summary>
    private int Helpers => Math.Max(1, _options.MaxDegreeOfParallelism) - 1;

    /// <summary>The threads parallel work runs on at most: the helpers and the calling thread.</summary>
    internal int ChunkThreads => Helpers + 1;

    private unsafe void RunStage(SystemStage stage, long update)
    {
        var systems = stage.Systems;
        stage.World = this;
        stage.Update = update;
        // Each system of the stage measures its own allocations (RunMeasured, on the thread that runs it).
        var runner = _systemRunner ??= new Runner(Helpers, false);
        // The indexes the stage's key lookups read, built here: an index builds (or is created) on first use, and the
        // stage's threads may only read it. Gathered once per schedule: the stage's systems are known when it is cut.
        var prepares = stage.Prepares;
        for (int i = 0; i < prepares.Length; i++) prepares[i](this);
        Gate.FreezeParallel(); // the stage's systems never change structure (they do not run alone): a change throws
        try
        {
            if (runner.TryRun(stage, systems.Length, out _)) return;
            foreach (var segment in stage.Segments) // an update from inside a running stage: one system after the other
                segment.Set.Run(this, systems.AsSpan(segment.Start, segment.Count), update, default, default);
        }
        finally
        {
            Gate.ThawParallel();
        }
    }

    /// <summary>
    /// Whether a parallel pass over <paramref name="match"/> is one chunk whatever its rows cost: 1 when the rows it
    /// visits lie in one table and in one block of <paramref name="size"/> rows (chunks end on multiples of the chunk
    /// size, and each table starts its own), with that table and its rows; 0 when it visits no row; -1 otherwise (the
    /// pass is cut). The pass then runs that chunk on the calling thread without cutting (<c>ChunkRows</c>, the work's
    /// chunk arrays, the runner, their release), as one chunk would run. A pass cut by its rows' cost passes 64 (one
    /// presence word: too few rows for their cost to say anything a cut would use); a pass that merges per chunk, cut by
    /// count, passes its chunk size (<see cref="MergedChunkRows(Archetype[], bool, int, int, int)"/>): one chunk of it
    /// is its serial form, the same partial result from Identity (cut and run, a light pass of fewer rows than
    /// <see cref="MinChunkBytes"/> takes cost 1.1x its serial pass as a float sum of 1,000 rows, 1.35x as an integer
    /// sum's vector loop).
    /// </summary>
    internal static int SmallPass(QueryMatch match, in QueryFilter filter, int size, out Archetype table, out RowFilter rows, out int first, out int end)
    {
        table = null;
        rows = default;
        first = end = 0;
        var archetypes = match.Archetypes;
        for (int a = 0; a < archetypes.Length; a++)
        {
            var archetype = archetypes[a];
            var filtered = new RowFilter(match.Filters[a], filter.Tick);
            if (archetype.AliveCount == 0 || filtered.Mode(archetype) == RowFilter.None) continue;
            var (start, stop) = filter.Rows(a, archetype.Count);
            if (start >= stop) continue;
            if (table != null || start / size != (stop - 1) / size) return -1;
            table = archetype;
            rows = filtered;
            first = start;
            end = stop;
        }

        return table == null ? 0 : 1;
    }

    /// <summary>
    /// Run the chunks 0 .. <paramref name="chunks"/> - 1 of <paramref name="work"/> (a parallel pass, a
    /// <see cref="ParallelFor{TJob}(int, ref TJob, int)"/>), structural changes refused meanwhile: on the chunk runner, or on this thread
    /// when there are fewer than two or the runner cannot take them (<see cref="TryRunChunks"/>).
    /// </summary>
    internal void RunChunks(ParallelWork work, int chunks)
    {
        if (chunks < 2)
        {
            // One chunk runs on this thread, as a serial pass does: the owner's plain freeze when nothing holds the gate
            // (D105), no parallel region (four locked instructions otherwise); a held gate refuses changes anyway.
            bool froze = Gate.FreezeAlone();
            try
            {
                if (chunks == 1 && work.Samples())
                {
                    long start = Stopwatch.GetTimestamp();
                    RunItem(work, 0);
                    work.Cost(Stopwatch.GetTimestamp() - start); // a pass cut into one chunk keeps learning its cost
                }
                else if (chunks == 1)
                {
                    RunItem(work, 0);
                }
            }
            finally
            {
                if (froze) Gate.ThawAlone();
            }

            return;
        }

        Gate.FreezeParallel(); // the chunks may run on several threads: a structural change throws
        Interlocked.Increment(ref BufferStore.ParallelPasses); // chunks sharing a buffer's list count it down atomically
        try
        {
            if (!TryRunChunks(work, chunks))
                for (int i = 0; i < chunks; i++) RunItem(work, i);
        }
        finally
        {
            Interlocked.Decrement(ref BufferStore.ParallelPasses);
            Gate.ThawParallel();
        }
    }

    /// <summary>
    /// Run <paramref name="work"/> items 0 .. <paramref name="count"/> - 1 on the chunk runner. False when it is busy (a
    /// parallel pass inside another one's item, or two systems of a stage at once) or the world allows one thread
    /// only: the caller then runs the items itself.
    /// </summary>
    private bool TryRunChunks(ParallelWork work, int count)
    {
        int helpers = Helpers;
        if (helpers == 0) return false;
        var runner = _chunkRunner;
        if (runner == null)
        {
            // Measuring, the helpers count what they allocate for the system running the pass (HelperAllocated).
            Interlocked.CompareExchange(ref _chunkRunner, new Runner(helpers, _options.MeasureSystems), null);
            runner = _chunkRunner;
        }

        if (!runner.TryRun(work, count, out long allocated)) return false;
        if (allocated != 0) HelperAllocated += allocated;
        return true;
    }

    /// <summary>
    /// Run item <paramref name="index"/> of <paramref name="work"/>: every call of a chunk or a stage's system from the
    /// runner goes through here. Out of line on purpose: dynamic PGO devirtualizes a call site that sees one work type
    /// and inlines the job there, and inlined into the runner's try / finally (or try / catch) the job's loop kept its
    /// invariants in memory, a constant reloaded at every element (a light ParallelFor ran 1.36x its serial loop); in a
    /// method of its own, with no handler, the job's loop compiles as it does alone.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunItem(ParallelWork work, int index) => work.Run(index);

    /// <summary>The cached instance of <typeparamref name="TWork"/> for this world.</summary>
    internal TWork WorkOf<TWork>() where TWork : ParallelWork, new()
    {
        int index = TypeIndex<ParallelWork, TWork>.Value;
        var all = Volatile.Read(ref _parallelWork);
        if (index < all.Length && all[index] is TWork work) return work;
        return CreateWork<TWork>(index);
    }

    private TWork CreateWork<TWork>(int index) where TWork : ParallelWork, new()
    {
        lock (_parallelWorkLock)
        {
            var all = _parallelWork;
            if (index < all.Length && all[index] is TWork existing) return existing;
            var work = new TWork();
            if (index < all.Length)
            {
                // Its slot is free: published in place (a reader finds the work or null, then takes this lock). A copy
                // twice as long for every new job type doubled the array at each pass's first parallel run, however
                // late (VoxelServer at 2,000 players: 16, 32 and 64 KB at the first night).
                Volatile.Write(ref all[index], work);
                return work;
            }

            var grown = new ParallelWork[Math.Max(index + 1, all.Length * 2)];
            Array.Copy(all, grown, all.Length);
            grown[index] = work;
            Volatile.Write(ref _parallelWork, grown);
            return work;
        }
    }

    /// <summary>
    /// Items that can run on any thread, in any order, and how long a run takes on the caller alone and with helpers
    /// (see <see cref="Wide"/>).
    /// </summary>
    internal abstract class ParallelWork
    {
        public abstract void Run(int index);

        /// <summary>The items (rows) of the run being cut, when its chunks follow their cost; 0 otherwise (nothing learned).</summary>
        internal long Items;

        // The items' cost: a moving average of thread time (timestamp ticks) per item, from the runs that counted.
        private double _perItem;

        /// <summary>Whether a run has measured the items' cost (<see cref="Rows"/> cuts by it).</summary>
        internal bool Measured => _perItem > 0;

        /// <summary>
        /// Chunk time: at most about 1 % of a chunk goes to claiming it, timing it and copying the job (well under a
        /// microsecond together), so a chunk of heavy items lasts about this long; more chunks than four per thread then
        /// even out what uneven items and helpers that start late leave unbalanced (OpenMP's <c>guided</c> and TBB's
        /// auto partitioner go the same way from the other end: they split while threads are idle).
        /// </summary>
        private static readonly double TargetTicks = Stopwatch.Frequency / 40_000.0; // 25 µs

        /// <summary>The shortest chunk: below it, a pass of light items makes fewer chunks (one runs on the caller alone).</summary>
        private static readonly double FloorTicks = Stopwatch.Frequency / 200_000.0; // 5 µs

        /// <summary>
        /// Items per chunk for <paramref name="items"/> items on <paramref name="threads"/> threads from their measured
        /// cost, a multiple of 64; 0 before a run measured it. Four chunks per thread, unless that makes chunks longer
        /// than <see cref="TargetTicks"/> (heavy items: chunks of that time, at most <see cref="MostChunksPerThread"/> per thread) or shorter than <see cref="FloorTicks"/>
        /// (light items, a small pass: chunks of that time, one when the whole pass is shorter, run on the caller).
        /// Only the chunk boundaries follow the cost, never a result: a pass that merges per chunk is cut by count.
        /// </summary>
        internal int Rows(long items, int threads)
        {
            double perItem = _perItem;
            if (perItem <= 0 || items <= 0) return 0;
            double total = items * perItem;
            if (total < FloorTicks) return (int)Math.Min((items + 63) & ~63L, int.MaxValue & ~63); // one chunk, on the caller
            double chunks = threads * 4.0;
            if (total > chunks * TargetTicks) chunks = Math.Min(total / TargetTicks, threads * (double)MostChunksPerThread);
            else if (total < chunks * FloorTicks) chunks = Math.Max(1, total / FloorTicks);
            double size = Math.Ceiling(items / chunks);
            return (int)Math.Min(((long)size + 63) & ~63L, int.MaxValue & ~63);
        }

        // Runs on the caller alone since the last one timed (Samples).
        private int _untimed;

        /// <summary>
        /// Whether to time this run on the caller alone: until the cost is measured, then one run in 16. A short pass
        /// (a few hundred light rows, a fraction of a microsecond) would otherwise pay two clock reads every time.
        /// </summary>
        internal bool Samples()
        {
            if (Items <= 0) return false;
            if (_perItem > 0 && ++_untimed < 16) return false;
            _untimed = 0;
            return true;
        }

        // Whether a run has been timed and dropped: the first one runs cold (JIT tiers, cache misses, helpers starting).
        private bool _warm;

        /// <summary>
        /// Record the thread time <paramref name="ticks"/> the run's <see cref="Items"/> took (at most 1.5 times the
        /// average counts). The first run is dropped: cold, it would cut a light pass into chunks it does not need (and
        /// wake helpers for the first time after the first call, which allocates).
        /// </summary>
        internal void Cost(long ticks)
        {
            long items = Items;
            if (items <= 0 || ticks <= 0) return;
            if (!_warm)
            {
                _warm = true;
                return;
            }

            double perItem = (double)ticks / items, average = _perItem;
            _perItem = average == 0 ? perItem : (average * 3 + Math.Min(perItem, average * 1.5)) / 4;
        }

        // Moving averages (timestamp ticks) of a run with helpers, of its items' summed thread time, and of a run alone
        // (0 until one is measured).
        private long _wide, _work, _alone;
        private long _settled;           // the average alone a few runs after the choice (0 until then)
        private int _run;                // runs since the last probe (or into the probe), alone or with helpers
        private int _period = Burst;     // runs between probes: the first alone comes after a few runs with helpers
        private bool _single;            // the choice: run alone
        private bool _outran;            // a run alone measured while wide beat the runs with helpers (Pays)

        private const int Burst = 4, Settle = 8, MinPeriod = 16, MaxPeriod = 1024;

        /// <summary>
        /// A settled run alone is timed one run in this many (each of the first <see cref="Settle"/> runs after the choice
        /// is): a pair of clock reads costs about 50 ns (a P/Invoke each), a quarter of what a merging pass of two
        /// chunks spent past its serial form, and the averages a run alone feeds (<see cref="Took"/>) only need to see the
        /// work grow within a period.
        /// </summary>
        private const int Timed = 8;

        /// <summary>
        /// Whether the next run wakes helpers, and whether its time counts (<see cref="Took"/>). Helpers pay only when
        /// the work outlasts their start: a parked helper thread takes from a few to a few hundred microseconds to
        /// start (bare metal vs. a small VM) and burns about as much CPU on the way, so a small pass between server
        /// ticks is as fast on the caller alone, while back-to-back passes find the threads awake. Measured time
        /// decides (<see cref="Pays(bool)"/>): a run with helpers yields both its time and its items' summed thread
        /// time, and helpers are kept while they make a run at least a fifth faster than its work and not a quarter
        /// slower than a run alone. While wide, one run in a period runs alone to measure that (the first after four
        /// runs with helpers, the first of which, cold, does not count; then 16 to 1,024 runs apart, doubling while
        /// helpers keep winning): the summed thread time alone is no stand-in for a run alone, since items contending
        /// for a shared line (an interlocked total, a lock) take many times longer each on several threads than on one
        /// (25 times at 4 threads), and helpers then beat the summed time while losing to one thread by six times. Once
        /// alone, the caller probes again after a period: four runs with helpers (the first only wakes them, and does
        /// not count: back-to-back runs find them awake). A probe that confirms the choice doubles the period (16 to
        /// 1,024 runs), and runs alone turning half as slow again as they settled at (the work grew) probe at once: the
        /// choice follows the work and the machine as they change, and a settled one costs little: its runs alone are
        /// timed one in <see cref="Timed"/> once the first <see cref="Settle"/> have set their average.
        /// </summary>
        public bool Wide(out bool sample)
        {
            if (Pending != 0)
            {
                sample = Pending == 1;
                Pending = 0;
                return true;
            }

            sample = true;
            int run = ++_run;
            if (!_single)
            {
                if (run < _period)
                {
                    if (run == 1 && _wide == 0) sample = false; // the first run: helpers and code still cold
                    return true;
                }

                _run = 0;
                return false; // a probe alone: Took weighs it against the runs with helpers
            }

            if (run < _period)
            {
                if (run == Settle) _settled = _alone;
                if (run <= Settle || _alone * 2 <= _settled * 3)
                {
                    sample = run <= Settle || run % Timed == 0; // settled: a clock read pair one run in Timed
                    return false;
                }

                run = _run = _period; // the work grew: probe now
            }

            if (run == _period) sample = false; // wakes the helpers
            else if (run == _period + Burst)
            {
                _run = 0;
                if (Pays(_outran)) Choose(false);
                else _period = Math.Min(_period * 2, MaxPeriod);
                return !_single;
            }

            return true;
        }

        /// <summary>
        /// A probe with helpers <see cref="StaysAlone"/> decided and left for the runner's <see cref="Wide"/> of the same
        /// run: 1 sampled, 2 not (the run that wakes the helpers); 0 none. A runner busy with another run leaves it for
        /// the next one it takes.
        /// </summary>
        internal int Pending;

        /// <summary>
        /// Whether this run of a work that chose to run alone (<see cref="Alone"/>) stays alone, as <see cref="Wide"/>
        /// decides it; a probe with helpers is left in <see cref="Pending"/> for the runner's <see cref="Wide"/>, which
        /// then does not decide again (nor does a second call of this one before it).
        /// </summary>
        internal bool StaysAlone(out bool sample)
        {
            sample = false;
            if (Pending != 0) return false;
            if (!Wide(out sample)) return true;
            Pending = sample ? 1 : 2;
            return false;
        }

        /// <summary>Whether the work has chosen to run alone (its runs wake no helper until the next probe).</summary>
        internal bool Alone => _single;

        /// <summary>Helpers make a run at least a fifth faster than its items' summed thread time.</summary>
        private static bool Beats(long wide, long work) => wide < work - work / 5;

        /// <summary>
        /// Whether helpers pay: a run with them is a fifth faster than its items' summed thread time (D22's rule) and,
        /// while wide or once a run alone has outrun them (<paramref name="measured"/>), not a quarter slower than the
        /// last measured run alone (items contending for a shared line run several times slower with helpers). The
        /// quarter is the probes' margin: each runs right after runs of the other kind and pays for moving the rows from
        /// where those left them, from the helpers' caches into the caller's or back (a light pass of 100,000 rows: 21
        /// µs with helpers right after runs alone, 15 µs once they keep running, 18 µs alone). A work that chose to run
        /// alone by D22's rule alone comes back by it alone: its probes with helpers right after runs alone paid more
        /// than the quarter for the move (a heavy pass of 1,000 rows: 11 µs with helpers, 13 µs alone), and they kept
        /// it alone up to a tenth of its runs.
        /// </summary>
        private bool Pays(bool measured) => Beats(_wide, _work) && (!measured || _alone == 0 || _wide < _alone + _alone / 4);

        /// <summary>Switch to running alone or with helpers, the next probe a short period away.</summary>
        private void Choose(bool single)
        {
            _single = single;
            _run = 0;
            _period = MinPeriod;
        }

        /// <summary>
        /// Record a run: its time and, with helpers, its items' summed thread time. The first sample of a probe restarts
        /// the averages; a later one counts at most 1.5 times the average (a preempted run says little). Helpers that no
        /// longer beat their items' summed thread time, or a run alone measured while wide (a probe), switch to running
        /// alone.
        /// </summary>
        public void Took(bool wide, long ticks, long work)
        {
            Cost(wide ? work : ticks);
            if (!wide)
            {
                if (_single)
                {
                    _alone = Blend(_alone, ticks);
                    return;
                }

                _alone = ticks;
                if (Pays(true)) _period = Math.Clamp(_period * 2, MinPeriod, MaxPeriod);
                else
                {
                    Choose(true);
                    _outran = true;
                }

                return;
            }

            bool first = _single && _run == _period + 1;
            _wide = first ? ticks : Blend(_wide, ticks);
            _work = first ? work : Blend(_work, work);
            if (!_single && !Beats(_wide, _work))
            {
                Choose(true);
                _outran = false;
                _alone = _alone == 0 ? _work : Math.Min(_alone, _work);
            }
        }

        private static long Blend(long average, long ticks) =>
            average == 0 ? ticks : (average * 3 + Math.Min(ticks, average * 3 / 2)) / 4;
    }

    /// <summary>
    /// One stage of a schedule: systems that run at once (a schedule rebuilds its stages when it changes), cut into
    /// segments of one set for a run on one thread. In parallel, each system is an item, run by its set with a span of one.
    /// </summary>
    internal sealed unsafe class SystemStage(SystemSlot[] systems, Segment[] segments, Action<World>[] prepares) : ParallelWork
    {
        public readonly SystemSlot[] Systems = systems;
        public readonly Segment[] Segments = segments;

        /// <summary>What builds the indexes its systems' key lookups read (<see cref="SystemAccess"/>), each once.</summary>
        public readonly Action<World>[] Prepares = prepares;
        public World World;
        public long Update;

        public override void Run(int index)
        {
            var slot = Systems[index];
            ref var row = ref World.SystemRows[slot.Index];
            if (row.Version == slot.Version && row.Code is { } code) code.Set.Run(World, Systems.AsSpan(index, 1), Update, default, default);
        }
    }

    /// <summary>
    /// Runs one piece of work at a time; items are claimed through <c>Claims.Cursor</c>: the run's epoch in the high
    /// 32 bits, the next item index in the low 32. A helper that starts late (after its run finished) sees another
    /// epoch and leaves without touching the next run's state. The caller always takes part, so a run completes even
    /// when the helper threads are busy and no helper starts.
    /// </summary>
    private sealed class Runner
    {
        private readonly Helper[] _helpers;
        private readonly bool _measure; // helpers sum what they allocate running items (Claims.Allocated)
        private int _busy;

        // Written by the caller before the epoch is published, read by participants after claiming in that epoch: a
        // read-mostly line, apart from the cursor every claim writes and the sums each participant adds to as it leaves.
        private ParallelWork _work;
        private int _count;
        private Exception _error;
        private Claims _claims;

        /// <summary>The cursor alone on its line (a compare-exchange per item), the sums on the next.</summary>
        [StructLayout(LayoutKind.Explicit, Size = 3 * Archetype.CacheLine)]
        private struct Claims
        {
            [FieldOffset(Archetype.CacheLine)] public long Cursor;
            [FieldOffset(2 * Archetype.CacheLine)] public int Remaining;
            [FieldOffset(2 * Archetype.CacheLine + 8)] public long Spent; // the items' summed thread time
            [FieldOffset(2 * Archetype.CacheLine + 16)] public long Allocated; // bytes helpers allocated running items (_measure)
        }

        public Runner(int helpers, bool measure)
        {
            _measure = measure;
            Workers.Ensure(helpers);
            _helpers = new Helper[helpers];
            for (int i = 0; i < helpers; i++) _helpers[i] = new Helper(this);
        }

        /// <summary>
        /// Run items 0 .. <paramref name="count"/> - 1 of <paramref name="work"/>; false when the runner is busy.
        /// <paramref name="allocated"/>: the bytes helper threads allocated running items (a measuring runner only: the
        /// caller's own items allocate on its thread, which its system measures).
        /// </summary>
        public bool TryRun(ParallelWork work, int count, out long allocated)
        {
            allocated = 0;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return false;
            ThreadSetup.CatchUp(); // the caller's per-thread state too, before it runs an item
            try
            {
                allocated = Run(work, count);
            }
            finally
            {
                _work = null;
                Volatile.Write(ref _busy, 0);
            }

            return true;
        }

        /// <summary>Run the items; returns the bytes helpers allocated (read while the runner is still this run's).</summary>
        private long Run(ParallelWork work, int count)
        {
            bool wide = work.Wide(out bool sample);
            if (!wide) return RunAlone(work, count, sample);

            // Close the last run's claims first: a late participant of it that read its cursor before this can no longer
            // claim (its compare-exchange fails), and one reading after it finds no item. Without this, one that read
            // the cursor at its end and then the larger _count of this run would claim an item of this run under the
            // old epoch: that item would run twice and Remaining never reach zero.
            ref var claims = ref _claims;
            Interlocked.Exchange(ref claims.Cursor, (claims.Cursor & ~0xFFFFFFFFL) | int.MaxValue);
            _work = work;
            _count = count;
            _error = null;
            claims.Remaining = count;
            claims.Spent = 0;
            claims.Allocated = 0;
            int epoch = (int)(claims.Cursor >> 32) + 1;
            // Publishes the fields above: a participant reads them only after a successful claim in this epoch.
            Interlocked.Exchange(ref claims.Cursor, (long)epoch << 32);

            long start = Stopwatch.GetTimestamp();
            int wanted = Math.Min(_helpers.Length, count - 1), queued = 0;
            Helper first = null, last = null;
            for (int i = 0; i < _helpers.Length && queued < wanted; i++)
            {
                // A helper still queued from an earlier run is skipped (it will exit on its stale epoch).
                var helper = _helpers[i];
                if (Interlocked.CompareExchange(ref helper.Queued, 1, 0) != 0) continue;
                helper.Epoch = epoch;
                if (last == null) first = helper;
                else last.Next = helper;
                last = helper;
                queued++;
            }

            if (queued != 0) Workers.Post(first, last, queued);

            Work(epoch, false);
            // Every item is claimed: at most one item per helper is still running. Spin and yield (never sleep, never
            // block): a blocking event allocates its lock the first time it waits.
            var spinner = new SpinWait();
            while (Volatile.Read(ref claims.Remaining) != 0) spinner.SpinOnce(sleep1Threshold: -1);
            if (sample) work.Took(true, Stopwatch.GetTimestamp() - start, Volatile.Read(ref claims.Spent));
            if (_error != null) ExceptionDispatchInfo.Throw(_error);
            return claims.Allocated;
        }

        /// <summary>
        /// A run the work chose to make alone (<see cref="ParallelWork.Wide"/>): every item on the caller, in order, with
        /// no claim, no per-item timestamp and no epoch. The last run's claims are closed already (each participant
        /// claimed until its count), and its count stays, so a helper queued by it that starts now still finds no
        /// item; the next run with helpers closes them again before it publishes anything. An item that throws does
        /// not stop the others; the first exception is rethrown once all have run, as with helpers. Timed only when
        /// <paramref name="sample"/> (<see cref="ParallelWork.Wide"/>: a settled run one in <c>Timed</c>).
        /// </summary>
        private static long RunAlone(ParallelWork work, int count, bool sample)
        {
            Exception error = null;
            long start = sample ? Stopwatch.GetTimestamp() : 0;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    RunItem(work, i);
                }
                catch (Exception e)
                {
                    error ??= e;
                }
            }

            if (sample) work.Took(false, Stopwatch.GetTimestamp() - start, 0);
            if (error != null) ExceptionDispatchInfo.Throw(error);
            return 0;
        }

        private void Work(int epoch, bool helper)
        {
            bool measure = helper && _measure;
            ref var claims = ref _claims;
            // Summed here and added once on leaving, after the participant's last item: the caller sees Remaining at 0
            // only when every participant has left, so it reads complete sums.
            int done = 0;
            long spent = 0, allocated = measure ? GC.GetAllocatedBytesForCurrentThread() : 0;
            while (true)
            {
                long cursor = Volatile.Read(ref claims.Cursor);
                int index = (int)cursor;
                if ((int)(cursor >> 32) != epoch || index >= _count) break;
                if (Interlocked.CompareExchange(ref claims.Cursor, cursor + 1, cursor) != cursor) continue;

                long start = Stopwatch.GetTimestamp();
                try
                {
                    RunItem(_work, index);
                }
                catch (Exception e)
                {
                    Interlocked.CompareExchange(ref _error, e, null);
                }

                spent += Stopwatch.GetTimestamp() - start;
                done++;
            }

            if (done == 0) return; // a late helper: it touches nothing of the run
            Interlocked.Add(ref claims.Spent, spent);
            if (measure) Interlocked.Add(ref claims.Allocated, GC.GetAllocatedBytesForCurrentThread() - allocated);
            Interlocked.Add(ref claims.Remaining, -done);
        }

        private sealed class Helper(Runner runner) : Workers.Item
        {
            public int Queued;
            public int Epoch;

            public override void Execute()
            {
                int epoch = Epoch;
                Volatile.Write(ref Queued, 0);
                runner.Work(epoch, true);
            }
        }
    }
}
