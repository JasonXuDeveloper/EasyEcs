using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// Marks a parameter of a <see cref="ForEachAttribute">[ForEach]</see> method as the other entity of a pair: the
/// method then runs for every pair of its entities and the entities holding the <c>[Neighbor]</c> components (the
/// row's own entity included when it holds them, as a loop over both would), and the generator writes the search that
/// skips the pairs the method's distance test turns away. A <c>[Neighbor]</c> parameter is a component taken by
/// <c>in</c>, one taken by <c>ref</c> to write it (a pickup marking its item taken; its pairs then run one at a time,
/// in the order a loop over both tables would visit them, and no component of the row's is one it writes), or the
/// neighbor's <see cref="Entity"/>.
/// <code>
/// [ForEach]
/// static void Separate(in Position p, ref Push push, [Neighbor] in Position other)
/// {
///     float dx = p.X - other.X, dy = p.Y - other.Y, d2 = dx * dx + dy * dy;
///     if (d2 &gt;= Range * Range || d2 == 0) return;          // the cutoff: farther pairs never run
///     push.X += (Range * Range - d2) * dx;
///     push.Y += (Range * Range - d2) * dy;
/// }
/// </code>
/// The cutoff may be a value of the row (<c>if (d2 &gt;= z.Vision * z.Vision) return;</c>), and the neighbors may be
/// other entities than the method's (the <c>[Neighbor]</c> components say which). The tables holding the compared
/// component keep their rows in space order (inferred from the test: <see cref="World.OrderRows{T, TOrder}"/>), and
/// the pass reads a cluster of rows against the rows within the cutoff only, a vector of rows per instruction where the
/// method qualifies. The pairs of a row run in the order of the tables' rows (not of the entities): a method that keeps
/// the nearest neighbor breaks ties by the entity (the lower <see cref="EntityId.Index"/>), so its result is the same
/// whatever the order.
/// <para>
/// A method that takes one component by <c>ref</c> of its row and of its neighbor (<c>ref Force f, [Neighbor] ref Force
/// g</c>) writes both sides of its pairs (Newton's third law: <c>f += push; g -= push;</c>, or two items merged into one):
/// it runs once for each unordered pair of its rows, never for a row with itself, in the order of the tables' rows (the
/// row is the earlier of the two; half the pairs of a loop over both sides, MD codes' half neighbor lists). Its
/// neighbors are then its rows: each <c>[Neighbor]</c> component is one the row takes too, and every component it
/// writes it writes of both sides. On several threads (<c>Parallel = true</c>) its rows run in chunks of a fixed size
/// colored so that chunks running at once write no row in common: the same result on any number of threads.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class NeighborAttribute : Attribute;

/// <summary>
/// The job of a pair method (<see cref="NeighborAttribute">[Neighbor]</see> parameters), written by the generator:
/// the cutoff its distance test compares against and the method over one table's rows against another's (or its own),
/// cluster by cluster. <see cref="World.ForPairs{T, TOrder, TJob}"/> runs it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IPairJob
{
    /// <summary>
    /// The method's cutoff depends on the row (its test compares against a value of the row's components): the pass
    /// reads <see cref="CutoffsSquared"/> instead of <see cref="CutoffSquared"/>.
    /// </summary>
    bool CutoffPerRow { get; }

    /// <summary>
    /// The square of the distance the method's test lets pairs through within, read once per pass: a pair of rows
    /// farther apart than its root on some axis never runs. NaN or positive infinity: every pair may run; 0 or
    /// negative: only pairs at one point do (and rows whose position is NaN, which every test lets through).
    /// </summary>
    double CutoffSquared { get; }

    /// <summary>
    /// The square of each row's cutoff (as <see cref="CutoffSquared"/>) of <paramref name="job"/> (the job itself, of
    /// type <typeparamref name="TSelf"/>) for the rows of <paramref name="table"/>'s table (<see cref="PairRun.Rows{T}"/>)
    /// from its first cluster's (<see cref="PairRun.First"/>) to <paramref name="into"/>'s length: row r into
    /// <paramref name="into"/>[r] (a pass over the few clusters holding a passing row reads them one cluster at a time).
    /// Read once per pass when <see cref="CutoffPerRow"/>,
    /// so only such a job implements it (static: a job that is a ref struct implements every instance member, and the
    /// others would write it empty).
    /// </summary>
    static virtual void CutoffsSquared<TSelf>(in TSelf job, in PairRun table, Span<double> into) where TSelf : allows ref struct { }

    /// <summary>
    /// The rows of the method's table one step of <see cref="Run"/> handles at once when it runs cluster by cluster:
    /// <c>Vector&lt;float&gt;.Count</c> where its vector loop runs, else 1. The pass weighs lists of each row's neighbors
    /// (<see cref="PairRun.Listed"/>) against it.
    /// </summary>
    int Width { get; }

    /// <summary>
    /// The rows of <see cref="PairRun"/>'s table against the rows of its other table, clusters
    /// <see cref="PairRun.First"/> to <see cref="PairRun.End"/> - 1 (all of them, or one chunk's of a parallel pass, which
    /// runs on several threads: each writes its clusters' rows only).
    /// </summary>
    void Run(in PairRun run);

    /// <summary>
    /// Stamp the rows of the method's table the run's clusters ran for in the tracked components the method writes of
    /// its row, after <see cref="Run"/> (after every chunk of a parallel pass, on the calling thread). Default: none, a
    /// method that writes no tracked component of its row by <c>ref</c>.
    /// </summary>
    static virtual void Stamp(in PairRun run) { }

    /// <summary>
    /// The job keeps partial results in its fields (<see cref="Reduce{T}"/>; default false): a parallel pass keeps each
    /// chunk's copy of the job, every one from the job as the pass began, and combines them into the caller's job in
    /// chunk order, the pairs of tables in order (<see cref="Merge{TSelf}"/>).
    /// </summary>
    static virtual bool Merges => false;

    /// <summary>
    /// The bytes of the neighbor's columns the job reads per pair (its point and its <c>[Neighbor]</c> components): a
    /// parallel pass that <see cref="Merges"/> cuts chunks of at least <see cref="World.MinChunkBytes"/> of them, times the
    /// neighbors a row meets. Generated jobs set it; default 0, unknown: chunks down to one word of rows.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    static virtual int RowBytes => 0;

    /// <summary>
    /// Combine the partial results <paramref name="chunk"/> holds into <paramref name="job"/> (both of the job's own
    /// type; <see cref="Merges"/>). Generated parallel jobs with <see cref="Reduce{T}"/> parameters implement it.
    /// </summary>
    static virtual void Merge<TSelf>(ref TSelf job, in TSelf chunk) where TSelf : struct { }

    /// <summary>
    /// The method writes both sides of its pairs (a component by <c>ref</c> of its row and of its neighbor; default false):
    /// the pass visits each unordered pair of its rows once, the row the earlier of the two in the tables' order. Its
    /// neighbors are its rows (the neighbors' filter is not read); the tables' pairs are each table against itself and
    /// against the tables after it, and against itself only the rows after the row: cluster w against clusters w and on,
    /// and in cluster w the rows after the row (<see cref="PairRun.Same"/> marks the run that needs that skip; each row's
    /// list, <see cref="PairRun.Near"/>, holds only rows after it). In parallel, chunks of a fixed number of rows, so the
    /// result is the same on any number of threads (<see cref="World.ForPairsParallel{T, TOrder, TJob}"/>).
    /// </summary>
    static virtual bool Symmetric => false;
}

/// <summary>
/// One table's rows (the method's own) against one table's rows (the neighbors': the same table or another) for a pair
/// job (<see cref="IPairJob.Run"/>): clusters of <see cref="ClusterSize"/> rows of the first, each with the rows of the
/// other to visit (<see cref="Ranges"/>), every other row farther than the cutoff from all of the cluster's.
/// Valid during the call it is passed to.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly ref struct PairRun
{
    private readonly World _world;
    private readonly Archetype _table, _other;
    private readonly ulong[] _rows, _neighbors;
    private readonly int[] _starts, _ranges, _nearStarts;
    private readonly NativeArray<int> _near;
    private readonly float[] _reach;
    private readonly int _first, _end, _size;

    // A symmetric job's: what its parallel pass works out once per draw of the list (its colors).
    private readonly PairSchedule _schedule;

    internal PairRun(World world, Archetype table, Archetype other, ulong[] rows, ulong[] neighbors, int[] starts,
        int[] ranges, float[] reach, int first, int end, int size, int[] nearStarts, NativeArray<int> near, PairSchedule schedule)
        : this(world, table, other, rows, neighbors, starts, ranges, reach, first, end, size, nearStarts, near) => _schedule = schedule;

    internal PairRun(World world, Archetype table, Archetype other, ulong[] rows, ulong[] neighbors, int[] starts,
        int[] ranges, float[] reach, int first, int end, int size, int[] nearStarts = null, NativeArray<int> near = default)
    {
        _nearStarts = nearStarts;
        _near = near;
        _reach = reach;
        _world = world;
        _table = table;
        _other = other;
        _rows = rows;
        _neighbors = neighbors;
        _starts = starts;
        _ranges = ranges;
        _first = first;
        _end = end;
        _size = size;
    }

    /// <summary>Rows per cluster: a vector of floats (8 where 256-bit vectors are hardware, 4 on ARM64).</summary>
    public int ClusterSize => _size;

    /// <summary>The first cluster of the method's table this run covers: row <c>w * ClusterSize</c> starts cluster w.</summary>
    public int First => _first;

    /// <summary>The cluster after the last this run covers (the table's cluster count, or a chunk's end).</summary>
    public int End => _end;

    /// <summary>The rows of the method's table (rows of the last cluster past it are none).</summary>
    public int Count => _table.Count;

    /// <summary>
    /// The neighbors' table is the method's own: a row meets itself in its own cluster (a symmetric job's,
    /// <see cref="IPairJob.Symmetric"/>: only the rows after it).
    /// </summary>
    public bool Same => ReferenceEquals(_table, _other);

    /// <summary>
    /// The rows of cluster <paramref name="cluster"/> the method runs for, one bit per row from its first (row
    /// <c>cluster * ClusterSize</c>): rows of the table that pass the method's filter. A whole cluster is
    /// <c>(1 &lt;&lt; ClusterSize) - 1</c>. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Lanes(int cluster)
    {
        int row = cluster * _size;
        // _rows holds a word per 64 rows of every cluster (ClusterSize divides 64): in bounds for every cluster.
        ulong word = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_rows), row >> 6);
        return (word >> (row & 63)) & (ulong.MaxValue >> (64 - _size));
    }

    /// <summary>
    /// The rows of the other table cluster <paramref name="cluster"/> meets, as (first, end) pairs in row order; every
    /// row outside them is farther than the cutoff from each of the cluster's. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<int> Ranges(int cluster)
    {
        // _starts holds the (start, end) of each cluster's ranges, within _ranges.
        int start = _starts[2 * cluster];
        return _ranges.AsSpan(start, _starts[2 * cluster + 1] - start);
    }

    /// <summary>
    /// The run carries a list of each row's neighbors (<see cref="Near"/>): the pass found them fewer than the rows of
    /// the clusters' ranges by enough that visiting them one row at a time costs less (the density pick). The rows of
    /// <see cref="Ranges"/> each row's list leaves out are farther than the cutoff from it.
    /// </summary>
    public bool Listed => _nearStarts != null;

    /// <summary>
    /// The rows of the other table near row <paramref name="row"/> of the method's table, ascending (only when
    /// <see cref="Listed"/>): a subset of its cluster's <see cref="Ranges"/> that holds every row within the cluster's
    /// <see cref="Cutoff"/> of it. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<int> Near(int row)
    {
        // _nearStarts holds Count + 1 starts of the method's table, rising within _near: in bounds for every row.
        ref int starts = ref MemoryMarshal.GetArrayDataReference(_nearStarts);
        int start = Unsafe.Add(ref starts, row);
        return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref _near.Ref0, start), Unsafe.Add(ref starts, row + 1) - start);
    }

    /// <summary>
    /// The cutoff of cluster <paramref name="cluster"/> this pass: the largest cutoff of its rows, a little over it (never
    /// below: a pair farther than it fails the method's test), infinity without a cutoff. The method per pair skips the
    /// neighbors past it without a call. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Cutoff(int cluster) => _reach[cluster];

    /// <summary>Some rows of the other table fail the neighbors' filter: <see cref="Skip"/> tells which.</summary>
    public bool Skips => _neighbors != null;

    /// <summary>Row <paramref name="row"/> of the other table fails the neighbors' filter (only when <see cref="Skips"/>). O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Skip(int row) =>
        // _neighbors holds a word per 64 rows of the other table and the ranges end at its count: in bounds.
        ((Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_neighbors), row >> 6) >> row) & 1) == 0; // shift is mod 64

    /// <summary>Row 0 of the method's table's column of <typeparamref name="T"/> (a component of its filter). O(1).</summary>
    public ref T Rows<T>() where T : struct, IComponent => ref _table.Data<T>(_table.ColumnIndex(ComponentType<T>.Bit));

    /// <summary>
    /// The change-tick column of <typeparamref name="T"/> in the method's table, through which a <see cref="Mut{T}"/>
    /// of row r (index r) stamps the row it writes (default for a component that does not track changes). Made once
    /// per run, on one thread (a pair pass with a Mut&lt;T&gt; does not run in parallel). O(1).
    /// </summary>
    public MutColumn MutRows<T>() where T : struct, IComponent => MutColumn.Of<T>(_table, _world);

    /// <summary>Row 0 of the other table's column of <typeparamref name="T"/> (a component of the neighbors' filter). O(1).</summary>
    public ref T Others<T>() where T : struct, IComponent => ref _other.Data<T>(_other.ColumnIndex(ComponentType<T>.Bit));

    /// <summary>
    /// The neighbors a row of the run meets, on average, rounded up: the rows of each row's list when the run carries
    /// them (<see cref="Listed"/>), else of its cluster's <see cref="Ranges"/>. From the data alone (the rows' points, the
    /// cutoff), so a merging pass's chunks cut by it hold on any number of threads. O(clusters + ranges).
    /// </summary>
    internal long NeighborsPerRow()
    {
        if (_nearStarts != null)
        {
            int rows = _table.Count;
            return rows == 0 ? 0 : (_nearStarts[rows] - _nearStarts[0] + rows - 1L) / rows;
        }
        long total = 0;
        for (int c = _first; c < _end; c++)
        {
            var ranges = Ranges(c);
            for (int k = 0; k + 1 < ranges.Length; k += 2) total += ranges[k + 1] - ranges[k];
        }
        int clusters = _end - _first;
        return clusters <= 0 ? 0 : (total + clusters - 1) / clusters;
    }

    /// <summary>A symmetric job's schedule of its list (the run of a pass, not of a chunk).</summary>
    internal PairSchedule Schedule => _schedule;

    /// <summary>What a chunk of a parallel pass rebuilds the run from (its own clusters).</summary>
    internal (World, Archetype, Archetype, ulong[], ulong[], int[], int[], float[], int[], NativeArray<int>) Parts() =>
        (_world, _table, _other, _rows, _neighbors, _starts, _ranges, _reach, _nearStarts, _near);

    /// <summary>The entity of row <paramref name="row"/> of the method's table. O(1).</summary>
    public Entity Entity(int row) => new(_world, _table.Slots[row]);

    /// <summary>The entity of row <paramref name="row"/> of the other table. O(1).</summary>
    public Entity Other(int row) => new(_world, _other.Slots[row]);

    /// <summary>
    /// Stamp the rows the method runs for in the run's clusters of the method's table as written now (a tracked
    /// <typeparamref name="T"/> it writes; nothing for another). O(rows / 64). Calling thread only.
    /// </summary>
    public void Stamp<T>() where T : struct, IComponent
    {
        if (default(T) is not ITracked) return;
        ulong tick = _world.ChangeTick;
        int from = _first * _size, to = Math.Min(_end * _size, _table.Count);
        for (int w = from >> 6, words = (to + 63) >> 6; w < words; w++)
        {
            ulong rows = _rows[w] & RowFilter.RowMask(w, to);
            if (w == from >> 6) rows &= ulong.MaxValue << (from & 63);
            if (rows != 0) _table.StampWord<T>(w, rows, tick);
        }
    }

    /// <summary>
    /// Stamp row <paramref name="row"/> of the other table as written now (a tracked <typeparamref name="T"/> the
    /// method writes of the neighbor, <c>[Neighbor] ref</c>; nothing for another). O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StampOther<T>(int row) where T : struct, IComponent
    {
        if (default(T) is ITracked) _other.Stamp<T>(row, _world.ChangeTick);
    }
}

public sealed partial class World
{
    // The state of each pair job type this world ran (PairJobs<TJob>.Id): its clusters' boxes and lists.
    private PairState[] _pairStates = [];

    /// <summary>
    /// Run a pair job (a generated <see cref="NeighborAttribute">[Neighbor]</see> method): the rows matching
    /// <paramref name="rows"/> against the rows matching <paramref name="neighbors"/>, both holding
    /// <typeparamref name="T"/>, whose point <typeparamref name="TOrder"/> reads (<paramref name="axes"/> axes). The
    /// tables of <typeparamref name="T"/> are ordered by <typeparamref name="TOrder"/>'s key the first time (sorted at
    /// once outside a parallel stage); clusters of rows get boxes over their points, checked every pass and widened by
    /// a margin, so the lists of clusters within the cutoff hold until a row leaves its box, a table changes or a
    /// row's cutoff grows. Owner thread (or the system's), outside other passes; allocation-free in steady state.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void ForPairs<T, TOrder, TJob>(ref TJob job, in QueryFilter rows, in QueryFilter neighbors, int axes)
        where T : struct, IComponent where TOrder : struct, IRowOrder<T> where TJob : struct, IPairJob, allows ref struct
    {
        var state = BeginPairs<T, TOrder, TJob>(ref job, in rows, in neighbors, axes, out float reach);
        bool froze = Gate.FreezeAlone();
        try
        {
            while (state.Next<T, TOrder, TJob>(this, ref job, axes, reach, out var run))
            {
                job.Run(in run);
                TJob.Stamp(in run);
            }
        }
        finally
        {
            if (froze) Gate.ThawAlone();
        }
    }

    /// <summary>
    /// <see cref="ForPairs{T, TOrder, TJob}"/> on several threads (a <c>[ForEach(Parallel = true)]</c> pair method that
    /// writes no neighbor; one writing both sides runs as <see cref="IPairJob.Symmetric"/> says): the boxes and lists are drawn on the calling thread as there, then each table's clusters are
    /// cut into chunks of whole 64-row words (about four per thread, or by the clusters' measured cost) that the chunk
    /// runner's threads claim, each running a copy of the job over its clusters' rows: a row is written by its own cluster
    /// only, so the result is the serial pass's bit for bit. Stamps follow on the calling thread. Owner thread, outside
    /// other passes; allocation-free after the first call per job type.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void ForPairsParallel<T, TOrder, TJob>(ref TJob job, in QueryFilter rows, in QueryFilter neighbors, int axes)
        where T : struct, IComponent where TOrder : struct, IRowOrder<T> where TJob : struct, IPairJob
    {
        if (TJob.Symmetric) // a write of both sides reaches rows of other chunks
        {
            ForPairHalves<T, TOrder, TJob>(ref job, in rows, in neighbors, axes);
            return;
        }

        var state = BeginPairs<T, TOrder, TJob>(ref job, in rows, in neighbors, axes, out float reach);
        var work = WorkOf<PairChunks<TJob>>();
        var start = job; // what each chunk's copy starts from: partial results at Identity
        bool froze = Gate.FreezeAlone();
        try
        {
            while (state.Next<T, TOrder, TJob>(this, ref job, axes, reach, out var run))
            {
                // Chunks of whole words of rows: a chunk's rows never share a presence or tick word with another's.
                // A job that merges is cut by count (MergedChunkRows): cut by cost, the boundaries its partial results are
                // combined at followed how long runs took, and a run slower than any before grew the copies it keeps. Its
                // bytes per row are a neighbor's columns times the neighbors a row meets (the data's, not the machine's).
                int perWord = 64 / run.ClusterSize, clusters = run.End;
                long items = (long)clusters * run.ClusterSize;
                int size = (TJob.Merges ? MergedChunkRows(work, items, false, TJob.RowBytes * run.NeighborsPerRow()) : ChunkRows(work, items, 0)) / run.ClusterSize;
                size = (size + perWord - 1) / perWord * perWord;
                int chunks = (clusters + size - 1) / size;
                work.Set(start, in run, size, chunks);
                try
                {
                    RunChunks(work, chunks); // one chunk runs here, timed now and then as any pass
                    if (TJob.Merges) work.MergeInto(ref job, chunks); // in chunk order, after the pairs of tables before
                }
                finally
                {
                    work.Release();
                }

                TJob.Stamp(in run);
            }
        }
        finally
        {
            if (froze) Gate.ThawAlone();
        }
    }

    /// <summary>The pair state of <typeparamref name="TJob"/>, its tables ordered (requested once), its pass begun.</summary>
    private PairState BeginPairs<T, TOrder, TJob>(ref TJob job, in QueryFilter rows, in QueryFilter neighbors, int axes, out float reach)
        where T : struct, IComponent where TOrder : struct, IRowOrder<T> where TJob : struct, IPairJob, allows ref struct
    {
        if (_disposed) throw new ObjectDisposedException(nameof(World));
        var state = PairStateOf(PairJobs<TJob>.Id);
        reach = job.CutoffPerRow ? float.NaN : PairState.Reach(job.CutoffSquared);
        // Every pair runs without a cutoff: no order helps.
        if (!state.Ordered) state.Ordered = reach == float.PositiveInfinity || OrderPairs<T, TOrder>(axes, reach);
        state.Begin(this, in rows, in neighbors, TJob.Symmetric);
        return state;
    }

    /// <summary>The chunks of a parallel pair pass over one table against one: chunk i is clusters [i × Size, (i + 1) × Size).</summary>
    private sealed class PairChunks<TJob> : ParallelWork where TJob : struct, IPairJob
    {
        private TJob _job;
        private World _world;
        private Archetype _table, _other;
        private ulong[] _rows, _neighbors;
        private int[] _starts, _ranges, _nearStarts;
        private NativeArray<int> _near;
        private float[] _reach;
        private int _end, _size, _clusters;
        private TJob[] _parts = []; // each chunk's copy of the job when it keeps partial results (Merges)

        public void Set(TJob job, in PairRun run, int clusters, int chunks)
        {
            if (TJob.Merges && _parts.Length < chunks) _parts = new TJob[Math.Max(chunks, _parts.Length * 2)]; // warm-up only
            _job = job;
            (_world, _table, _other, _rows, _neighbors, _starts, _ranges, _reach, _nearStarts, _near) = run.Parts();
            _end = run.End;
            _size = run.ClusterSize;
            _clusters = clusters;
        }

        public override void Run(int index)
        {
            var job = _job;
            int first = index * _clusters;
            job.Run(new PairRun(_world, _table, _other, _rows, _neighbors, _starts, _ranges, _reach, first, Math.Min(first + _clusters, _end), _size, _nearStarts, _near));
            if (TJob.Merges) _parts[index] = job; // one chunk per index: no two threads write one element
        }

        /// <summary>Combine the chunks' partial results into <paramref name="job"/> in chunk order (row order).</summary>
        public void MergeInto(ref TJob job, int chunks)
        {
            for (int i = 0; i < chunks; i++) TJob.Merge(ref job, in _parts[i]);
        }

        /// <summary>Drop the references of the last call until the next one.</summary>
        public void Release()
        {
            _job = default;
            _world = null;
            _table = _other = null;
            _rows = _neighbors = null;
            _starts = _ranges = _nearStarts = null;
            _near = default;
            _reach = null;
            if (TJob.Merges && RuntimeHelpers.IsReferenceOrContainsReferences<TJob>()) Array.Clear(_parts); // the copies hold the job's references
        }
    }

    /// <summary>
    /// Ask for the order of the tables of <typeparamref name="T"/> a pair method needs (the Morton code of the point
    /// quantized by the cutoff) and sort them now: false when another pass or a parallel stage is running, so the
    /// request waits for the next pass (the pairs are right either way, only slower).
    /// </summary>
    private bool OrderPairs<T, TOrder>(int axes, float reach) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        if (RequestedOrder(ComponentType<T>.Bit) != null || ComponentInfo.Of(ComponentType<T>.Bit).Defaults?.Order != null) return true;
        if (Volatile.Read(ref PassDepth) != 0 || !Gate.Free) return false;
        float cell = reach is > 0 and < float.PositiveInfinity ? reach : 1; // a cutoff per row: cells of 1
        OrderRows<T, TOrder>(axes, cell, PairState.Interval, cell * PairState.MarginShare, Vector<float>.Count);
        SortRows<T>();
        return true;
    }

    /// <summary>The pair states let go of <paramref name="dropped"/>, tables the world dropped (<see cref="PairState.Forget"/>). Inside the gate.</summary>
    private void ForgetPairs(HashSet<Archetype> dropped)
    {
        foreach (var state in _pairStates) state?.Forget(dropped);
    }

    /// <summary>The tables the pair states keep clusters of, over every pair job (tests).</summary>
    internal int PairTableCount()
    {
        int count = 0;
        foreach (var state in _pairStates) count += state?.TableCount ?? 0;
        return count;
    }

    /// <summary>The widest margin the pair states keep their boxes with, over every pair job (tests; NaN before a pass).</summary>
    internal float PairMargin()
    {
        float margin = float.NaN;
        foreach (var state in _pairStates)
            if (state != null && (float.IsNaN(margin) || state.Margin > margin)) margin = state.Margin;
        return margin;
    }

    /// <summary>
    /// The draws of the pair states' lists, over every pair job, those of a few clusters only, and the lists extended by
    /// clusters instead of drawn (tests; <see cref="PairState.Draws"/>).
    /// </summary>
    internal (long All, long Partial, long Extended) PairDraws()
    {
        long all = 0, partial = 0, extended = 0;
        foreach (var state in _pairStates)
        {
            if (state == null) continue;
            all += state.Draws;
            partial += state.PartialDraws;
            extended += state.Extends;
        }

        return (all, partial, extended);
    }

    private PairState PairStateOf(int id)
    {
        var states = _pairStates;
        if ((uint)id < (uint)states.Length && states[id] is { } state) return state;
        return NewPairState(id);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private PairState NewPairState(int id)
    {
        if (id >= _pairStates.Length) Array.Resize(ref _pairStates, Math.Max(id + 1, _pairStates.Length * 2));
        return _pairStates[id] = new PairState(Native);
    }
}

/// <summary>A dense id per pair job type: its slot in each world's pair states.</summary>
internal static class PairJobs<TJob> where TJob : allows ref struct
{
    public static readonly int Id = PairJobs.Next();
}

internal static class PairJobs
{
    private static int _next = -1;

    public static int Next() => Interlocked.Increment(ref _next);
}

/// <summary>
/// What one pair job keeps in one world between passes: per table, the boxes of its clusters of rows (each widened by
/// the margin when kept) and the reach of each cluster (the largest cutoff of its rows), and per pair of tables, the
/// clusters of the other that each cluster's box widened by its reach meets (as row ranges). A pass draws every cluster's
/// box again and compares it with the kept one: while every box stays inside and no reach grows, the lists hold (no
/// pair within the cutoff can be missing); a box that left, a table that grew, shrank or was sorted, or a reach that
/// grew draws them again. Owner thread only (the job's pass); memory bounded by the tables.
/// </summary>
internal sealed class PairState(NativeColumns native)
{
    /// <summary>The world's owner of the blocks of the neighbor lists (<see cref="PairList.Near"/>).</summary>
    private readonly NativeColumns _native = native;

    /// <summary>Updates between sorts of the ordered tables (GROMACS's nstlist).</summary>
    public const int Interval = 10;

    /// <summary>
    /// The margin grows only when one box in this many or more left at once (<see cref="Refresh{T, TOrder}"/>): motion
    /// carries out a share of the boxes, a jump one or two.
    /// </summary>
    private const int MovingShare = 32;

    /// <summary>
    /// A table keeps the boxes that left one by one (<see cref="Clusters.KeepOne"/>) while they are fewer than one in this
    /// many of its clusters since it kept them all; past it, it keeps them all again.
    /// </summary>
    internal const int RekeyShare = 8;

    /// <summary>The margin a box is widened by at first, as a share of the reach (GROMACS's buffer: rlist = 1.1 rc).</summary>
    public const float MarginShare = 0.1f;

    /// <summary>The tables of the component are ordered for this job (or by another request or [OrderBy]).</summary>
    public bool Ordered;

    // The clusters of each table met (found by the table: O(1) whatever the count), and the same by slot
    // (Clusters.Slot, a free slot is null): a table's lists are found by the other's slot. Kept until the world drops
    // the table (Forget: TrimExcess, RemoveTypes), as the world keeps the table itself.
    private readonly Dictionary<Archetype, Clusters> _byTable = new(ReferenceEqualityComparer.Instance);
    private Clusters[] _slots = new Clusters[4];
    private int _pass;

    // The margin boxes are kept with: a share of the largest finite reach, grown when boxes escape soon after they were
    // kept (the rows move fast), shrunk when a sort keeps them again before any escaped.
    private float _margin = float.NaN, _largest;

    // Scratch of one pass: the method's rows that pass (a word per 64 rows), the neighbors' that pass, the rows' cutoffs.
    private ulong[] _rows = new ulong[64], _neighbors = new ulong[64];
    private double[] _cutoffs = new double[64];

    // The clusters of the method's table holding a row that passes (a bit per cluster) and their count; -1 when every
    // row passes (every cluster holds one). Found only for a draw or a partial list's check (Active), after the
    // table's filter mode is noted: a pass that keeps its lists pays nothing for them.
    private ulong[] _active = new ulong[1];
    private int _activeCount, _ownMode;
    private bool _activeKnown;

    /// <summary>
    /// A list draws only the clusters holding a passing row while they are fewer than one in this many of the table's
    /// (<see cref="PairList.Partial"/>): a filter that passes few rows (hunters that lost their target) pays for its
    /// clusters, not the table's, and draws again when a cluster outside the ones drawn gains a passing row.
    /// </summary>
    private const int PartialShare = 4;

    // Scratch of the sweep that finds the clusters within reach.
    private float[] _keys = new float[64], _sides = new float[64 * 5];
    private int[] _ids = new int[64];
    private int[] _pairA = new int[64], _pairB = new int[64];

    // Scratch of a draw's lists: the pairs by cluster of the other table, and the count of each such cluster.
    private int[] _byA = new int[64], _byB = new int[64], _counts = new int[64];

    // Scratch of an extension of a list: the clusters it adds (a bit per cluster).
    private ulong[] _added = new ulong[1];

    /// <summary>
    /// The distance on one axis beyond which no pair passes a test of <paramref name="squared"/>, widened a little
    /// against the rounding of the method's float arithmetic (a pair whose distance on one axis is past the reach has a
    /// squared distance past the cutoff whatever the rounding): infinity for NaN or infinity, 0 for 0 or less.
    /// </summary>
    public static float Reach(double squared)
    {
        if (!(squared < double.PositiveInfinity)) return float.PositiveInfinity; // NaN, +inf
        if (squared <= 0) return 0;
        float reach = (float)(Math.Sqrt(squared) * (1 + 1e-4) + 1e-30);
        return float.IsFinite(reach) ? reach : float.PositiveInfinity;
    }

    // The pass's cursor: the tables of each side, the method's table being run (its clusters) and the next neighbors' one.
    private QueryMatch _mine, _theirs;
    private Clusters _own;
    private int _a, _b;

    // The job writes both sides of its pairs (IPairJob.Symmetric): each unordered pair once, its lists of one table
    // against itself halves (the clusters at or after a cluster, the rows after a row).
    private bool _half;

    /// <summary>
    /// A pass begins: its tables (a symmetric job's neighbors are its rows), the cursor before the first pair of tables
    /// (<see cref="Next"/>).
    /// </summary>
    public void Begin(World world, in QueryFilter rows, in QueryFilter neighbors, bool symmetric)
    {
        _pass++;
        _half = symmetric;
        _mine = world.GetQueryEntry(default, in rows).Match;
        _theirs = symmetric ? _mine : world.GetQueryEntry(default, in neighbors).Match;
        _own = null;
        _a = 0;
    }

    /// <summary>
    /// The next pair of tables of the pass (a table of rows, then each table of neighbors; of a symmetric job, the table
    /// itself, then each table after it), its clusters checked and its lists drawn: all its clusters into
    /// <paramref name="run"/>; false after the last.
    /// </summary>
    public bool Next<T, TOrder, TJob>(World world, scoped ref TJob job, int axes, float reach, out PairRun run)
        where T : struct, IComponent where TOrder : struct, IRowOrder<T> where TJob : struct, IPairJob, allows ref struct
    {
        int bit = ComponentType<T>.Bit;
        int size = Vector<float>.Count;
        while (true)
        {
            if (_own == null)
            {
                if (_a == _mine.Archetypes.Length)
                {
                    _mine = _theirs = null; // nothing held between passes
                    run = default;
                    return false;
                }

                var table = _mine.Archetypes[_a];
                var filter = new RowFilter(_mine.Filters[_a++], 0);
                int mode = filter.Mode(table);
                if (table.AliveCount == 0 || mode == RowFilter.None) continue;
                Passing(table, filter, mode, ref _rows);
                _ownMode = mode;
                _activeKnown = false;
                if (!Few<T, TOrder, TJob>(world, ref job, table, bit, axes, size, reach))
                {
                    _own = Refresh<T, TOrder>(table, bit, axes, size);
                    if (Reaches(world, ref job, _own, reach)) Keep(_own); // a cutoff grew past the one the lists were drawn for
                }
                _b = _half ? _a - 1 : 0; // each unordered pair of tables once: the table itself, then the ones after it
            }

            if (_b == _theirs.Archetypes.Length)
            {
                _own = null;
                continue;
            }

            var own = _own;
            var other = _theirs.Archetypes[_b];
            var otherFilter = new RowFilter(_theirs.Filters[_b++], 0);
            int otherMode = otherFilter.Mode(other);
            if (other.AliveCount == 0 || otherMode == RowFilter.None) continue;
            var their = ReferenceEquals(other, own.Table) ? own : Refresh<T, TOrder>(other, bit, axes, size);
            bool skips = otherMode == RowFilter.Test || other.Count != other.AliveCount;
            if (skips) Passing(other, otherFilter, otherMode, ref _neighbors);
            var list = ListOf(own, their);
            Disturbed(list);
            bool listed = Listed<T, TOrder>(list, bit, job.Width);
            PairSchedule schedule = null;
            if (_half) (schedule = list.Schedule ??= new PairSchedule()).Drawn(list.Draws); // warm-up: one per list
            run = new PairRun(world, own.Table, other, _rows, skips ? _neighbors : null, list.Starts, list.Ranges, own.Cutoff, 0,
                own.ClusterCount, size, listed ? list.NearStarts : null, listed ? list.Near : default, schedule);
            return true;
        }
    }

    /// <summary>
    /// The rows of <paramref name="table"/> that pass <paramref name="filter"/>, a word per 64 rows into
    /// <paramref name="into"/> (tombstones and rows past the table's count clear).
    /// </summary>
    private static void Passing(Archetype table, RowFilter filter, int mode, ref ulong[] into)
    {
        int count = table.Count, words = (count + 63) >> 6;
        if (into.Length < words) into = new ulong[Math.Max(words, into.Length * 2)]; // warm-up only
        bool tombstones = count != table.AliveCount;
        ref EntityId slots = ref table.Slots.Ref0;
        for (int w = 0; w < words; w++)
        {
            ulong bits = RowFilter.RowMask(w, count);
            if (mode == RowFilter.Test) bits &= filter.Word(table, w);
            if (tombstones && bits != 0) bits &= World.AliveRows(ref Unsafe.Add(ref slots, w << 6), Math.Min(64, count - (w << 6)));
            into[w] = bits;
        }
    }

    /// <summary>
    /// The clusters of the method's table (<see cref="_own"/>) holding a row that passes (after <see cref="Passing"/>),
    /// into <see cref="_active"/>, once per table of the pass: none counted when every row passes. O(rows / 64 + the
    /// clusters holding one): a word of rows without a passing one is skipped whole.
    /// </summary>
    private void Active()
    {
        if (_activeKnown) return;
        _activeKnown = true;
        var table = _own.Table;
        int count = table.Count, size = _own.Size;
        if (_ownMode != RowFilter.Test && count == table.AliveCount)
        {
            _activeCount = -1;
            return;
        }

        int n = (count + size - 1) / size, words = (n + 63) >> 6, active = 0;
        if (_active.Length < words) _active = new ulong[Math.Max(words, _active.Length * 2)]; // warm-up only
        Array.Clear(_active, 0, words);
        ulong lanes = ulong.MaxValue >> (64 - size);
        int perWord = 64 / size; // size divides 64: a cluster's rows lie in one word
        for (int r = 0, rowWords = (count + 63) >> 6; r < rowWords; r++)
        {
            ulong rows = _rows[r];
            for (int c = r * perWord; rows != 0; c++, rows >>= size) // size is under 64: a vector of floats
                if ((rows & lanes) != 0)
                {
                    _active[c >> 6] |= 1UL << c; // shift is mod 64
                    active++;
                }
        }

        _activeCount = active;
    }

    /// <summary>
    /// A pass over a filter passing few rows (fewer clusters holding one than one in <see cref="PartialShare"/>) of a
    /// table whose clusters were kept and that did not change since (no sort, no row came or went): only those clusters'
    /// boxes are drawn and their rows' cutoffs read, and a cluster whose rows left its kept box or whose reach grew is kept
    /// again alone (<see cref="Clusters.KeepOne"/>), which its lists draw again for that cluster
    /// (<see cref="Extend"/>). The other clusters' boxes are not checked: their rows do not pass, so no list reads them
    /// this pass, and a cluster that gains a passing row is checked then. Not for a table that is also a neighbors'
    /// table of the pass (its boxes are the other side of a list: every one counts). False, with nothing done but the
    /// clusters holding a passing row found, when it does not apply. O(the clusters' rows + rows / 64).
    /// </summary>
    private bool Few<T, TOrder, TJob>(World world, scoped ref TJob job, Archetype table, int bit, int axes, int size, float reach)
        where T : struct, IComponent where TOrder : struct, IRowOrder<T> where TJob : struct, IPairJob, allows ref struct
    {
        bool perRow = float.IsNaN(reach);
        if (_half || !perRow && !float.IsFinite(reach) || !_byTable.TryGetValue(table, out var clusters) || clusters.Pass == _pass ||
            !clusters.Kept) return false;
        int count = table.Count, n = (count + size - 1) / size, column = table.ColumnIndex(bit);
        long version = table.Order?.Version ?? 0;
        if (column < 0 || clusters.Count != count || clusters.Version != version || clusters.Size != size || clusters.Axes != axes ||
            clusters.ClusterCount != n) return false;
        _own = clusters;
        Active();
        if (_activeCount < 0 || _activeCount * PartialShare >= n) return false;
        var theirs = _theirs.Archetypes;
        for (int k = 0; k < theirs.Length; k++)
            if (ReferenceEquals(theirs[k], table)) return false;
        if (clusters.Rekeyed + _activeCount > n)
        {
            clusters.Kept = false; // the log is full: the full pass keeps every box (and empties it)
            return false;
        }

        clusters.Pass = _pass;
        clusters.Passes++;
        float margin = float.IsFinite(_margin) ? _margin : 0, largest = 0;
        ref T row0 = ref table.Data<T>(column);
        var present = table.Bits(column);
        ulong lanes = ulong.MaxValue >> (64 - size);
        var cutoff = clusters.Cutoff;
        var kept = clusters.KeptCutoff;
        if (perRow && _cutoffs.Length < count) _cutoffs = new double[Math.Max(count, _cutoffs.Length * 2)]; // warm-up only
        for (int k = 0, words = (n + 63) >> 6; k < words; k++)
            for (ulong bits = _active[k]; bits != 0; bits &= bits - 1)
            {
                int w = (k << 6) + BitOperations.TrailingZeroCount(bits), first = w * size;
                bool left = clusters.Box<T, TOrder>(ref row0, present, count, w, check: true);
                float most = reach;
                if (perRow)
                {
                    // The cutoffs of this cluster's rows only (the job's loop starts at the run's first cluster).
                    int end = Math.Min(first + size, count);
                    TJob.CutoffsSquared(in job, new PairRun(world, table, table, _rows, null, null, null, null, w, w + 1, size), _cutoffs.AsSpan(0, end));
                    most = 0;
                    for (ulong passing = (_rows[first >> 6] >> (first & 63)) & lanes; passing != 0; passing &= passing - 1)
                        most = Math.Max(most, Reach(_cutoffs[first + BitOperations.TrailingZeroCount(passing)]));
                }

                cutoff[w] = most;
                largest = Math.Max(largest, most);
                if (left || most > kept[w]) clusters.KeepOne(w, margin);
            }

        if (float.IsFinite(largest) && largest > _largest)
        {
            _largest = largest;
            if (float.IsNaN(_margin)) _margin = largest * MarginShare;
        }

        return true;
    }

    /// <summary>
    /// Each cluster's reach of <paramref name="clusters"/> (the largest of its passing rows' cutoffs; every row's
    /// <paramref name="reach"/> unless NaN: a cutoff per row), into <see cref="Clusters.Cutoff"/>; true when one grew past
    /// its kept reach. O(rows).
    /// </summary>
    private bool Reaches<TJob>(World world, ref TJob job, Clusters clusters, float reach) where TJob : struct, IPairJob, allows ref struct
    {
        var table = clusters.Table;
        int count = table.Count, size = clusters.Size, n = clusters.ClusterCount;
        var reaches = clusters.Cutoff;
        float largest = 0;
        if (!float.IsNaN(reach))
        {
            reaches.AsSpan(0, n).Fill(reach);
            largest = reach;
        }
        else
        {
            if (_cutoffs.Length < count) _cutoffs = new double[Math.Max(count, _cutoffs.Length * 2)]; // warm-up only
            TJob.CutoffsSquared(in job, new PairRun(world, table, table, _rows, null, null, null, null, 0, 0, size), _cutoffs.AsSpan(0, count));
            for (int w = 0; w < n; w++)
            {
                int first = w * size;
                ulong lanes = (_rows[first >> 6] >> (first & 63)) & (ulong.MaxValue >> (64 - size));
                float most = 0;
                for (; lanes != 0; lanes &= lanes - 1)
                    most = Math.Max(most, Reach(_cutoffs[first + BitOperations.TrailingZeroCount(lanes)]));
                reaches[w] = most;
                largest = Math.Max(largest, most);
            }
        }

        if (float.IsFinite(largest) && largest > _largest)
        {
            _largest = largest;
            if (float.IsNaN(_margin)) _margin = largest * MarginShare;
        }

        var kept = clusters.KeptCutoff;
        for (int w = 0; w < n; w++)
            if (reaches[w] > kept[w]) return true;
        return false;
    }

    /// <summary>
    /// The clusters of <paramref name="table"/>, their boxes checked against the rows' points now (once per pass): kept
    /// again (and the lists of the table drawn again with them) when the table was sorted, grew or shrank, or a share of
    /// the clusters' rows left their kept boxes; a few boxes that left alone are kept again one by one
    /// (<see cref="Clusters.KeepOne"/>), and the lists draw again what they meet.
    /// </summary>
    private Clusters Refresh<T, TOrder>(Archetype table, int bit, int axes, int size)
        where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        if (!_byTable.TryGetValue(table, out var clusters)) clusters = Add(table);
        if (clusters.Pass == _pass) return clusters;
        clusters.Pass = _pass;
        int count = table.Count, n = (count + size - 1) / size;
        long version = table.Order?.Version ?? 0;
        clusters.Reserve(n);
        bool changed = !clusters.Kept || clusters.Count != count || clusters.Version != version || clusters.Size != size;
        clusters.Size = size;
        clusters.ClusterCount = n;
        clusters.Axes = axes;
        bool escaped = clusters.Draw<T, TOrder>(table, bit, !changed);
        // Rows that move carry a share of the boxes out together; a box or two leaving alone had a row jump (a respawn,
        // a teleport, a row moved into a removed one's place), which no margin holds: those boxes are kept again, the
        // margin stays. Grown for every lone jump, a crowd's respawns kept it near the reach, every box that much wider
        // (VoxelServer's zombie search: a margin of 19-34 blocks where 3.5 was set, 3.8 times the cluster pairs).
        bool moved = escaped && clusters.Escaped * MovingShare >= clusters.ClusterCount;
        clusters.Passes++;
        if (float.IsFinite(_margin))
        {
            if (moved && clusters.Passes < Interval / 2) _margin = Math.Min(_margin * 1.5f, _largest); // the rows move fast
            else if (changed && clusters.Kept && !clusters.Escapes) _margin = Math.Max(_margin * 0.9f, _largest * 0.02f); // a sort came first
        }

        if (changed || escaped)
        {
            clusters.Passes = 0;
            clusters.Escapes = escaped;
            if (!changed && !moved && clusters.Rekeyed + clusters.Escaped <= clusters.ClusterCount / RekeyShare)
            {
                // Lone jumps: only the boxes that left are kept again, and the lists draw again only what they meet
                // (Extend), not every box of both tables (VoxelServer's players: a box or two left at almost every pass).
                float margin = float.IsFinite(_margin) ? _margin : 0;
                for (int k = 0; k < clusters.Escaped; k++) clusters.KeepOne(clusters.Left[k], margin);
                return clusters;
            }

            clusters.Count = count;
            clusters.Version = version;
            Keep(clusters);
        }

        return clusters;
    }

    /// <summary>
    /// Count what <paramref name="list"/>'s pass pays past the least it paid since its tables were sorted (rows that
    /// joined a table wait past its sorted rows, a row moved into a removed one's place widens its cluster's box across
    /// the map: a table whose rows come and go grows its pairs until the next sort) into the tables' orders, with what
    /// it paid per row so disturbed (<see cref="RowOrder.Paid"/>): the next update weighs them against a sort. O(1).
    /// </summary>
    private static void Disturbed(PairList list)
    {
        RowOrder a = list.Table.Table.Order, b = list.Other.Table.Order;
        // A list of a few clusters (Partial) pays for those, which come and go with the filter: its count says nothing of
        // the rows out of place, and its pairs are few against a sort.
        if (a == null || b == null || list.Partial) return;
        if (list.SortsA != a.Sorts || list.SortsB != b.Sorts)
        {
            list.SortsA = a.Sorts;
            list.SortsB = b.Sorts;
            list.Least = list.Drawn;
            return;
        }

        if (list.Drawn < list.Least) list.Least = list.Drawn;
        long excess = list.Drawn - list.Least;
        int da = a.Disturbance(list.Table.Table), db = ReferenceEquals(a, b) ? 0 : b.Disturbance(list.Other.Table);
        if (da + db == 0) return; // rows that moved, not rows that came and went: the cadence's
        double perRow = (double)excess / (da + db);
        a.Paid(excess * (double)da / (da + db), perRow);
        if (db > 0) b.Paid(excess * (double)db / (da + db), perRow);
    }

    /// <summary>The first pass to meet <paramref name="table"/>: its clusters, in the first free slot (cold).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Clusters Add(Archetype table)
    {
        int slot = Array.IndexOf(_slots, null);
        if (slot < 0)
        {
            slot = _slots.Length;
            Array.Resize(ref _slots, slot * 2);
        }

        var clusters = _slots[slot] = new Clusters(table, slot);
        _byTable.Add(table, clusters);
        return clusters;
    }

    /// <summary>The first pass to meet the pair (<paramref name="table"/>, <paramref name="other"/>): its list (cold).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private PairList AddList(Clusters table, Clusters other)
    {
        if (other.Slot >= table.Lists.Length) Array.Resize(ref table.Lists, Math.Max(other.Slot + 1, table.Lists.Length * 2));
        return table.Lists[other.Slot] = new PairList(table, other) { Half = _half && ReferenceEquals(table, other) };
    }

    /// <summary>
    /// The world dropped <paramref name="dropped"/> (<see cref="World.TrimExcess"/>, <see cref="World.RemoveTypes(System.Reflection.Assembly)"/>):
    /// their clusters and every list naming them go, so nothing here holds a table (or the types of its columns) the
    /// world let go; their slots are free for the tables met next. Owner thread, outside passes. O(tables met²).
    /// </summary>
    public void Forget(HashSet<Archetype> dropped)
    {
        _mine = _theirs = null; // a pass an exception ended left its matches
        _own = null;
        for (int i = 0; i < _slots.Length; i++)
            if (_slots[i] is { } clusters && dropped.Contains(clusters.Table))
            {
                _byTable.Remove(clusters.Table);
                _slots[i] = null;
            }

        foreach (var clusters in _slots)
        {
            if (clusters == null) continue;
            var lists = clusters.Lists;
            for (int j = 0; j < lists.Length; j++)
                if (lists[j] != null && !ReferenceEquals(_slots[j], lists[j].Other))
                    lists[j] = null;
        }
    }

    /// <summary>How many tables this job keeps clusters of (tests: bounded by the world's tables).</summary>
    internal int TableCount => _byTable.Count;

    /// <summary>The margin the boxes are kept with (tests).</summary>
    internal float Margin => _margin;

    /// <summary>
    /// The lists drawn, those drawn for the clusters holding a passing row only (<see cref="PairList.Partial"/>), and the
    /// lists extended by clusters instead (<see cref="Extend"/>; tests).
    /// </summary>
    internal long Draws, PartialDraws, Extends;

    private void Keep(Clusters clusters) => clusters.Keep(float.IsFinite(_margin) ? _margin : 0);

    /// <summary>The clusters of <paramref name="other"/> each cluster of <paramref name="table"/> meets, drawn again when either was kept again.</summary>
    private PairList ListOf(Clusters table, Clusters other)
    {
        var lists = table.Lists;
        int slot = other.Slot;
        var list = (uint)slot < (uint)lists.Length ? lists[slot] : null;
        list ??= AddList(table, other);
        if (list.Builds != table.Builds || list.OtherBuilds != other.Builds) Draw(list);
        else if ((list.Synced != table.Rekeyed || list.OtherSynced != other.Rekeyed || list.Partial && !Covers(list)) && !Extend(list)) Draw(list);
        return list;
    }

    /// <summary>Whether every cluster holding a passing row this pass is one <paramref name="list"/> drew. O(clusters / 64).</summary>
    private bool Covers(PairList list)
    {
        Active();
        if (_activeCount < 0) return false;
        var covered = list.Covered;
        for (int k = 0, words = (list.Table.ClusterCount + 63) >> 6; k < words; k++)
            if ((_active[k] & ~covered[k]) != 0)
                return false;
        return true;
    }

    /// <summary>
    /// The pairs (cluster of the table, cluster of the other) where the table's kept box widened by the cluster's kept
    /// reach meets the other's kept box on every axis (through a grid over the two axes the boxes spread the most along,
    /// <see cref="Grid"/>; a sweep along one axis, <see cref="Sweep"/>, when they spread along one), then per cluster of
    /// the table the other's clusters in row order, as row ranges (neighboring clusters merged). One table against itself
    /// tests each box widened against every box not widened, so a cluster meets itself and each direction of a pair is
    /// tested with its own reach; a half list (a symmetric job's, <see cref="PairList.Half"/>) keeps the clusters at or
    /// after each cluster, tested with its reach. O(clusters + pairs) through the grid.
    /// </summary>
    private void Draw(PairList list)
    {
        var a = list.Table;
        var b = list.Other;
        int na = a.ClusterCount, axes = a.Axes;
        // A filter passing few rows: only the clusters holding one (the job skips the others), the list drawn again when
        // another gains one (Covers), or extended by it (Extend).
        Active();
        bool partial = _activeCount >= 0 && _activeCount * PartialShare < na;
        bool few = partial && !list.Half && !ReferenceEquals(a, b) && axes >= 2 && GridOf(b) != null;
        if (few)
        {
            // Every cluster's ranges but the drawn ones' are empty: those of the last draw are emptied, or all of them
            // after a draw of every cluster.
            if (list.Incremental) Uncover(list);
            else Array.Clear(list.Starts);
        }

        list.Partial = partial;
        Draws++;
        if (list.Partial)
        {
            PartialDraws++;
            int words = (na + 63) >> 6;
            if (list.Covered.Length < words) list.Covered = new ulong[Math.Max(words, list.Covered.Length * 2)]; // warm-up only
            Array.Copy(_active, list.Covered, words);
        }

        list.Synced = a.Rekeyed;
        list.OtherSynced = b.Rekeyed;
        list.Extended = false;
        if (few)
        {
            DrawFew(list);
            return;
        }

        list.Incremental = false;

        int found = axes >= 2 && Spreads(a, b, axes, out int g0, out int g1) ? Grid(list, g0, g1) : Sweep(list);

        // Per cluster of a: its clusters of b in row order (two counting sorts: by cluster of b, then stably by cluster
        // of a; sorting each cluster's list instead cost 6 ms a draw of 281,000 pairs at 100,000 rows).
        int nb = b.ClusterCount;
        if (_counts.Length < nb + 1) _counts = new int[Math.Max(nb + 1, _counts.Length * 2)]; // warm-up only
        if (_byA.Length < found)
        {
            _byA = new int[_pairA.Length];
            _byB = new int[_pairA.Length];
        }

        var counts = _counts;
        Array.Clear(counts, 0, nb + 1);
        for (int k = 0; k < found; k++) counts[_pairB[k] + 1]++;
        for (int j = 0; j < nb; j++) counts[j + 1] += counts[j];
        for (int k = 0; k < found; k++)
        {
            int to = counts[_pairB[k]]++;
            _byA[to] = _pairA[k];
            _byB[to] = _pairB[k];
        }

        list.Reserve(na, found);
        var starts = list.Starts; // per cluster of a, the start and end of its clusters of b in order, then of its ranges
        Array.Clear(starts, 0, na + 2);
        for (int k = 0; k < found; k++) starts[_byA[k] + 2]++;
        for (int i = 0; i < na; i++) starts[i + 2] += starts[i + 1];
        var order = list.Order;
        for (int k = 0; k < found; k++) order[starts[_byA[k] + 1]++] = _byB[k];
        // starts[i + 1] is now the end of cluster i's clusters, starts[i] its start: moved to the pairs' slots from the
        // last (cluster i's slots 2i, 2i + 1 lie at or after i + 1, which a later cluster's no longer needs).
        for (int i = na - 1; i >= 0; i--)
        {
            starts[2 * i + 1] = starts[i + 1];
            starts[2 * i] = starts[i];
        }

        int size = b.Size, rows = b.Count, at = 0;
        var ranges = list.Ranges;
        long candidates = 0;
        for (int i = 0; i < na; i++)
        {
            int from = starts[2 * i], to = starts[2 * i + 1];
            starts[2 * i] = at;
            long span = 0;
            for (int k = from; k < to; k++)
            {
                int first = order[k] * size, end = Math.Min(first + size, rows);
                span += end - first;
                if (at > starts[2 * i] && ranges[at - 1] == first) ranges[at - 1] = end; // the cluster after the last: one range
                else
                {
                    ranges[at++] = first;
                    ranges[at++] = end;
                }
            }

            starts[2 * i + 1] = at;
            candidates += span * Math.Min(a.Size, a.Count - i * a.Size);
        }

        list.Drawn = candidates;
        list.Builds = a.Builds;
        list.OtherBuilds = b.Builds;
        list.Draws++;
    }

    /// <summary>
    /// The other table's grid kept for the lists drawn a few clusters at a time (<see cref="Clusters.Grid"/>): placed
    /// again only when the table's boxes were all kept again (the boxes kept one by one since are tested apart,
    /// <see cref="AddRanges"/>); null when its boxes spread along fewer than two axes. O(1), or O(boxes + cells) to
    /// place it.
    /// </summary>
    private NeighborGrid GridOf(Clusters b)
    {
        var grid = b.Grid ??= new NeighborGrid();
        if (grid.Builds != b.Builds)
        {
            grid.Builds = b.Builds;
            grid.Flat = !Spreads(b, b, b.Axes, out int g0, out int g1);
            if (!grid.Flat) Place(b, g0, g1, grid);
        }

        return grid.Flat ? null : grid;
    }

    /// <summary>
    /// Empty the ranges of the clusters <paramref name="list"/> drew a few at a time, and its bits of them: what a draw
    /// of other clusters starts from. O(clusters drawn + clusters / 64).
    /// </summary>
    private static void Uncover(PairList list)
    {
        var covered = list.Covered;
        var starts = list.Starts;
        for (int k = 0; k < covered.Length; k++)
        {
            for (ulong bits = covered[k]; bits != 0; bits &= bits - 1)
            {
                int i = (k << 6) + BitOperations.TrailingZeroCount(bits);
                starts[2 * i] = starts[2 * i + 1] = 0;
            }

            covered[k] = 0;
        }
    }

    /// <summary>
    /// <paramref name="list"/> drawn for the clusters holding a passing row only (<see cref="PairList.Covered"/>, the
    /// others' ranges empty), each through the other table's kept grid (<see cref="AddRanges"/>): the other table is
    /// placed only when its boxes were kept again, and the draw costs the clusters it covers, not both tables. Its
    /// ranges get room for four times what they hold, which the clusters it gains later fill (<see cref="Extend"/>).
    /// O(the clusters covered and their pairs).
    /// </summary>
    private void DrawFew(PairList list)
    {
        Clusters a = list.Table, b = list.Other;
        int na = a.ClusterCount;
        list.Reserve(na, 0);
        list.Used = 0;
        list.Drawn = 0;
        var covered = list.Covered;
        for (int k = 0, words = (na + 63) >> 6; k < words; k++)
            for (ulong bits = covered[k]; bits != 0; bits &= bits - 1)
                AddRanges(list, (k << 6) + BitOperations.TrailingZeroCount(bits));
        if (list.Ranges.Length < 4 * list.Used) list.Ranges = Grown(list.Ranges, 4 * list.Used, list.Used); // warm-up only

        list.Incremental = true;
        list.Builds = a.Builds;
        list.OtherBuilds = b.Builds;
        list.Draws++;
    }

    /// <summary>
    /// The clusters <paramref name="list"/> lacks added to it without drawing it again: those that gained a passing row
    /// since it was drawn and those its table kept again one by one since (<see cref="Clusters.KeepOne"/>), each drawn
    /// through the other table's kept grid, its ranges appended. False when the list was not drawn a few clusters at a
    /// time, the other table's grid was placed again, it would cover one cluster in <see cref="PartialShare"/> or more,
    /// or half its ranges' room went to clusters drawn before (the draw that follows starts them again). O(the clusters
    /// added and their pairs + clusters / 64).
    /// </summary>
    private bool Extend(PairList list)
    {
        Clusters a = list.Table, b = list.Other;
        if (!list.Incremental || b.Grid == null || b.Grid.Builds != b.Builds || list.Used * 2 > list.Ranges.Length)
            return false;
        Active();
        if (_activeCount < 0) return false;
        int na = a.ClusterCount, words = (na + 63) >> 6, held = 0;
        var covered = list.Covered;
        if (_added.Length < words) _added = new ulong[Math.Max(words, _added.Length * 2)]; // warm-up only
        var added = _added;
        for (int k = 0; k < words; k++)
        {
            added[k] = _active[k] & ~covered[k];
            held += BitOperations.PopCount(covered[k] | added[k]);
        }

        if (held * PartialShare >= na) return false;
        var rekeys = a.Rekeys;
        for (int e = list.Synced; e < a.Rekeyed; e++) // kept again: its ranges, if it has any or needs them, again
        {
            int w = rekeys[e];
            if ((((covered[w >> 6] | _active[w >> 6]) >> w) & 1) != 0) added[w >> 6] |= 1UL << w; // shift is mod 64
        }

        var moved = b.Rekeys;
        for (int e = list.OtherSynced; e < b.Rekeyed; e++) // the other's boxes kept again: the clusters they meet now, again
        {
            int j = moved[e];
            for (int k = 0; k < words; k++)
                for (ulong bits = covered[k] & ~added[k]; bits != 0; bits &= bits - 1)
                {
                    int i = (k << 6) + BitOperations.TrailingZeroCount(bits);
                    if (Meets(a, i, a.KeptCutoff[i], b, j, a.Axes)) added[k] |= 1UL << i; // shift is mod 64
                }
        }

        for (int k = 0; k < words; k++)
        {
            for (ulong bits = added[k]; bits != 0; bits &= bits - 1)
                AddRanges(list, (k << 6) + BitOperations.TrailingZeroCount(bits));
            covered[k] |= added[k];
        }

        list.Synced = a.Rekeyed;
        list.OtherSynced = b.Rekeyed;
        list.Draws++;
        list.Extended = true;
        Extends++;
        return true;
    }

    /// <summary>
    /// Cluster <paramref name="i"/>'s ranges of <paramref name="list"/>: the other table's clusters its kept box widened
    /// by its kept reach meets, found through the other table's kept grid (<see cref="NeighborGrid"/>: the cells it
    /// covers, then the wide boxes; every box when it is wide and covers more cells than there are boxes), the same
    /// pairs as <see cref="Grid"/>'s, in row order, appended to the list's ranges. O(the cells it covers + the wide
    /// boxes + its pairs log its pairs).
    /// </summary>
    private void AddRanges(PairList list, int i)
    {
        Clusters a = list.Table, b = list.Other;
        var other = b.Grid;
        var grid = other.Box;
        int g0 = other.First, g1 = other.Second, ca = a.Capacity, cb = b.Capacity, nb = b.ClusterCount, axes = a.Axes, found = 0;
        float lo0 = a.Low[g0 * ca + i], hi0 = a.High[g0 * ca + i], lo1 = a.Low[g1 * ca + i], hi1 = a.High[g1 * ca + i];
        if (lo0 <= hi0) // an inverted box holds no row
        {
            float r = a.KeptCutoff[i];
            float l0 = lo0 - r, h0 = hi0 + r, l1 = lo1 - r, h1 = hi1 + r;
            bool wide = !(hi0 - lo0 <= other.Wide0) || !(hi1 - lo1 <= other.Wide1) || !float.IsFinite(h0 - l0) || !float.IsFinite(h1 - l1);
            // A wide box walks the cells it covers while they are fewer than the boxes; the others walk theirs.
            if (!grid.Covers(l0 - other.Reach0, h0, l1 - other.Reach1, h1, wide ? nb : int.MaxValue, out var range) && wide)
            {
                for (int j = 0; j < nb; j++) // every box of the other table, the wide ones with them
                    if (b.Low[g0 * cb + j] <= b.High[g0 * cb + j] && Meets(a, i, r, b, j, axes)) Add(ref found, i, j);
            }
            else
            {
                Walk(a, i, r, other.Cells, false, false, range, grid.Count0, ref found);
                // The wide boxes by their sides on the grid's axes, read in order (Meets' own test of those axes: a few
                // compares each where Meets reads both tables' boxes at their clusters), then every axis for those met.
                var sides = other.WideSides;
                for (int w = 0, wides = other.WideCount; w < wides; w++)
                {
                    if (!(l0 <= sides[4 * w + 1]) | !(sides[4 * w] <= h0) | !(l1 <= sides[4 * w + 3]) | !(sides[4 * w + 2] <= h1)) continue;
                    int j = other.Wide[w];
                    if (Meets(a, i, r, b, j, axes)) Add(ref found, i, j);
                }
            }

            // The other's boxes kept again one by one since the grid was placed: the grid holds them where they were.
            for (int e = 0, moved = b.Rekeyed; e < moved; e++)
            {
                int j = b.Rekeys[e];
                if (Meets(a, i, r, b, j, axes)) Add(ref found, i, j);
            }
        }

        // The other's clusters in order (one found twice, through the grid and as kept again, once), neighboring ones
        // merged into one range.
        Array.Sort(_pairB, 0, found);
        int size = b.Size, rows = b.Count, at = list.Used, begin = at;
        if (list.Ranges.Length < at + 2 * found) list.Ranges = Grown(list.Ranges, Math.Max(at + 2 * found, list.Ranges.Length * 2), at); // warm-up only
        var ranges = list.Ranges;
        long span = 0;
        for (int k = 0; k < found; k++)
        {
            if (k > 0 && _pairB[k] == _pairB[k - 1]) continue;
            int first = _pairB[k] * size, end = Math.Min(first + size, rows);
            span += end - first;
            if (at > begin && ranges[at - 1] == first) ranges[at - 1] = end;
            else
            {
                ranges[at++] = first;
                ranges[at++] = end;
            }
        }

        list.Starts[2 * i] = begin;
        list.Starts[2 * i + 1] = at;
        list.Used = at;
        list.Drawn += span * Math.Min(a.Size, a.Count - i * a.Size);
    }

    /// <summary>A larger copy of <paramref name="array"/>, its first <paramref name="used"/> elements kept (cold).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int[] Grown(int[] array, int length, int used)
    {
        var grown = new int[length];
        Array.Copy(array, grown, used);
        return grown;
    }

    /// <summary>
    /// The pairs of boxes that meet, by a sweep over both sets sorted by their low side on the axis they spread the most
    /// along (<see cref="SweepAxis"/>), for boxes of one axis or spread along one. O(boxes log boxes + the boxes meeting
    /// on that axis), which on a map of two axes would be O(boxes^1.5) (<see cref="Grid"/>).
    /// </summary>
    private int Sweep(PairList list)
    {
        var a = list.Table;
        var b = list.Other;
        int na = a.ClusterCount, nb = b.ClusterCount, axes = a.Axes;
        int m = 0, n = na + nb;
        if (_keys.Length < n)
        {
            _keys = new float[n * 2]; // warm-up only
            _ids = new int[n * 2];
            _sides = new float[n * 2 * 5];
        }

        // The sweep's axis, then the two others (an axis past the boxes' reads as 0 on both sides: the test passes).
        int s0 = SweepAxis(a, b, axes), s1 = (s0 + 1) % 3, s2 = (s0 + 2) % 3, ca = a.Capacity, cb = b.Capacity;
        bool partial = list.Partial;
        var covered = list.Covered;
        for (int i = 0; i < na; i++)
            if (a.Low[s0 * ca + i] <= a.High[s0 * ca + i] && (!partial || ((covered[i >> 6] >> i) & 1) != 0)) // an inverted box holds no row
            {
                _keys[m] = a.Low[s0 * ca + i] - a.KeptCutoff[i];
                _ids[m++] = i;
            }

        for (int i = 0; i < nb; i++)
            if (b.Low[s0 * cb + i] <= b.High[s0 * cb + i])
            {
                _keys[m] = b.Low[s0 * cb + i];
                _ids[m++] = ~i;
            }

        Array.Sort(_keys, _ids, 0, m);
        var high0 = _sides.AsSpan(0, m);
        var low1 = _sides.AsSpan(m, m);
        var high1 = _sides.AsSpan(2 * m, m);
        var low2 = _sides.AsSpan(3 * m, m);
        var high2 = _sides.AsSpan(4 * m, m);
        for (int k = 0; k < m; k++)
        {
            int id = _ids[k];
            var w = id >= 0 ? a : b;
            int i = id >= 0 ? id : ~id, c = w.Capacity;
            float r = id >= 0 ? a.KeptCutoff[i] : 0;
            high0[k] = w.High[s0 * c + i] + r;
            low1[k] = s1 < axes ? w.Low[s1 * c + i] - r : 0;
            high1[k] = s1 < axes ? w.High[s1 * c + i] + r : 0;
            low2[k] = s2 < axes ? w.Low[s2 * c + i] - r : 0;
            high2[k] = s2 < axes ? w.High[s2 * c + i] + r : 0;
        }

        int found = 0;
        bool half = list.Half;
        for (int i = 0; i < m; i++)
        {
            int p = _ids[i];
            float high = high0[i], l1 = low1[i], h1 = high1[i], l2 = low2[i], h2 = high2[i];
            for (int j = i + 1; j < m && _keys[j] <= high; j++)
            {
                int q = _ids[j];
                if ((q >= 0) == (p >= 0)) continue; // two boxes of one side
                if (low1[j] > h1 || l1 > high1[j] || low2[j] > h2 || l2 > high2[j]) continue;
                if (p >= 0)
                {
                    if (!half || ~q >= p) Add(ref found, p, ~q);
                }
                else if (!half || ~p >= q) Add(ref found, q, ~p);
            }
        }

        return found;
    }

    // Scratch of a draw's grids: the table's boxes (widened by their reach) by cell; the other's, with its wide boxes.
    private readonly CellBoxes _gridA = new();
    private readonly NeighborGrid _gridB = new();

    /// <summary>
    /// The pairs of boxes that meet, found through a grid over the two axes the boxes spread the most along, its cells
    /// about the size of a box (about one box a cell). Each box goes into the cell of its low corner, the table's widened
    /// by its reach; a box finds the boxes that could meet it in the cells from its low side less the largest box of the
    /// other grid to its high side. A box wider than four cells (a cluster spread across the map: rows that joined since
    /// the sort, or moved into removed ones' places; a jump in the Morton order) stays out of the grids: one of the
    /// other table walks the table's grid, one of the table the other's grid and the other's wide boxes, and one
    /// covering more cells than there are boxes tests every box. The same pairs as <see cref="Sweep"/>, which a map of
    /// two axes made O(boxes^1.5): a box met every box of its strip across the map on the sweep's axis (100,000 rows:
    /// 12,500 clusters, 330 boxes each). O(boxes + pairs + the cells of wide boxes).
    /// </summary>
    private int Grid(PairList list, int g0, int g1)
    {
        Clusters a = list.Table, b = list.Other;
        int na = a.ClusterCount, nb = b.ClusterCount, axes = a.Axes, ca = a.Capacity, cb = b.Capacity;
        bool half = list.Half;
        var other = _gridB;
        Place(b, g0, g1, other);
        var grid = other.Box;
        float wide0 = other.Wide0, wide1 = other.Wide1, reachB0 = other.Reach0, reachB1 = other.Reach1;
        int wide = other.WideCount, cells = grid.Count0 * grid.Count1;
        int[] wides = other.Wide;
        CellBoxes gridA = _gridA, gridB = other.Cells;
        gridA.Reserve(na, cells);
        int[] cellsA = gridA.Cells;

        // The table's boxes widened by their reach into their cells, its wide ones apart (marked -2).
        float reachA0 = 0, reachA1 = 0;
        bool partial = list.Partial;
        var covered = list.Covered;
        for (int i = 0; i < na; i++)
        {
            float lo0 = a.Low[g0 * ca + i], hi0 = a.High[g0 * ca + i], lo1 = a.Low[g1 * ca + i], hi1 = a.High[g1 * ca + i];
            cellsA[i] = -1;
            if (!(lo0 <= hi0) || partial && ((covered[i >> 6] >> i) & 1) == 0) continue; // no row, or none passing in a partial list
            float r = a.KeptCutoff[i];
            float l0 = lo0 - r, h0 = hi0 + r, l1 = lo1 - r, h1 = hi1 + r;
            if (!(hi0 - lo0 <= wide0) || !(hi1 - lo1 <= wide1) || !float.IsFinite(h0 - l0) || !float.IsFinite(h1 - l1)) cellsA[i] = -2;
            else
            {
                reachA0 = Math.Max(reachA0, h0 - l0);
                reachA1 = Math.Max(reachA1, h1 - l1);
                cellsA[i] = grid.Cell(l0, l1);
            }
        }

        gridA.Bucket(a, na, cells, widen: true);

        int found = 0;
        for (int i = 0; i < na; i++) // each box of the table against the other's grid; a wide one against its wide boxes too
        {
            if (cellsA[i] == -1) continue;
            float r = a.KeptCutoff[i];
            float l0 = a.Low[g0 * ca + i] - r, h0 = a.High[g0 * ca + i] + r, l1 = a.Low[g1 * ca + i] - r, h1 = a.High[g1 * ca + i] + r;
            if (cellsA[i] == -2)
            {
                if (!grid.Covers(l0 - reachB0, h0, l1 - reachB1, h1, nb, out var range))
                {
                    for (int j = half ? i : 0; j < nb; j++) // every box of the other table, the wide ones with them
                        if (b.Low[g0 * cb + j] <= b.High[g0 * cb + j] && Meets(a, i, r, b, j, axes)) Add(ref found, i, j);
                    continue;
                }

                Walk(a, i, r, gridB, half, false, range, grid.Count0, ref found);
                for (int w = 0; w < wide; w++)
                {
                    int j = wides[w];
                    if ((!half || j >= i) && Meets(a, i, r, b, j, axes)) Add(ref found, i, j);
                }

                continue;
            }

            grid.Covers(l0 - reachB0, h0, l1 - reachB1, h1, int.MaxValue, out var cellsOf);
            Walk(a, i, r, gridB, half, false, cellsOf, grid.Count0, ref found);
        }

        // Each wide box of the other table against the table's grid, or against the table's boxes when its cells
        // outnumber them: a partial list's few boxes in the grid (walking the cells cost a draw of VoxelServer's zombie
        // search more than its five boxes), else every cluster up to the box's own for a half list.
        int placedA = gridA.Starts[cells];
        var boxesA = gridA.Boxes;
        for (int w = 0; w < wide; w++)
        {
            int j = wides[w];
            float l0 = b.Low[g0 * cb + j], h0 = b.High[g0 * cb + j], l1 = b.Low[g1 * cb + j], h1 = b.High[g1 * cb + j];
            if (!grid.Covers(l0 - reachA0, h0, l1 - reachA1, h1, partial ? placedA : na, out var range))
            {
                if (partial)
                    for (int k = 0; k < placedA; k++)
                    {
                        int i = boxesA[k];
                        if ((!half || i <= j) && Meets(a, i, a.KeptCutoff[i], b, j, axes)) Add(ref found, i, j);
                    }
                else
                    for (int i = 0, end = half ? Math.Min(j + 1, na) : na; i < end; i++)
                        if (cellsA[i] >= 0 && Meets(a, i, a.KeptCutoff[i], b, j, axes)) Add(ref found, i, j);
                continue;
            }

            Walk(b, j, 0, gridA, half, true, range, grid.Count0, ref found);
        }

        return found;
    }

    /// <summary>
    /// The other table's side of a draw's grid over axes <paramref name="g0"/> and <paramref name="g1"/>: the cells (the
    /// mean extent of its finite boxes, at least their spread over the square root of the boxes, at most that many cells a
    /// side), its boxes by cell, its wide ones (wider than four cells, NaN or infinite) apart, and the largest box placed
    /// per axis. O(boxes + cells).
    /// </summary>
    private static void Place(Clusters b, int g0, int g1, NeighborGrid into)
    {
        int nb = b.ClusterCount, cb = b.Capacity;
        float origin0 = float.PositiveInfinity, origin1 = float.PositiveInfinity, top0 = float.NegativeInfinity, top1 = float.NegativeInfinity;
        double extent0 = 0, extent1 = 0;
        int finite = 0;
        for (int j = 0; j < nb; j++)
        {
            float l0 = b.Low[g0 * cb + j], h0 = b.High[g0 * cb + j], l1 = b.Low[g1 * cb + j], h1 = b.High[g1 * cb + j];
            if (!(l0 <= h0) || !float.IsFinite(h0 - l0) || !float.IsFinite(h1 - l1)) continue;
            origin0 = Math.Min(origin0, l0);
            origin1 = Math.Min(origin1, l1);
            top0 = Math.Max(top0, l0);
            top1 = Math.Max(top1, l1);
            extent0 += h0 - l0;
            extent1 += h1 - l1;
            finite++;
        }

        var grid = new BoxGrid();
        if (finite > 0)
        {
            float side = MathF.Sqrt(finite);
            grid.Size0 = Math.Max(Math.Max((float)(extent0 / finite), (top0 - origin0) / side), 1e-30f);
            grid.Size1 = Math.Max(Math.Max((float)(extent1 / finite), (top1 - origin1) / side), 1e-30f);
            grid.Count0 = (int)Math.Min((top0 - origin0) / grid.Size0, side) + 1;
            grid.Count1 = (int)Math.Min((top1 - origin1) / grid.Size1, side) + 1;
        }
        else
        {
            grid.Size0 = grid.Size1 = 1;
            grid.Count0 = grid.Count1 = 1;
        }

        grid.Origin0 = finite > 0 ? origin0 : 0;
        grid.Origin1 = finite > 0 ? origin1 : 0;
        grid.Inverse0 = 1 / grid.Size0;
        grid.Inverse1 = 1 / grid.Size1;
        float wide0 = 4 * grid.Size0, wide1 = 4 * grid.Size1;
        int cells = grid.Count0 * grid.Count1;
        var boxes = into.Cells;
        boxes.Reserve(nb, cells);
        if (into.Wide.Length < nb)
        {
            into.Wide = new int[boxes.Cells.Length]; // warm-up only
            into.WideSides = new float[4 * boxes.Cells.Length];
        }

        int[] cellsB = boxes.Cells, wides = into.Wide;
        var sides = into.WideSides;

        // The boxes into their cells, the wide ones (and those with an infinite side) apart.
        int wide = 0;
        float reach0 = 0, reach1 = 0; // the largest box in the grid, per axis
        for (int j = 0; j < nb; j++)
        {
            float l0 = b.Low[g0 * cb + j], h0 = b.High[g0 * cb + j], l1 = b.Low[g1 * cb + j], h1 = b.High[g1 * cb + j];
            cellsB[j] = -1;
            if (!(l0 <= h0)) continue; // an inverted box holds no row
            if (!(h0 - l0 <= wide0) || !(h1 - l1 <= wide1)) // NaN, infinite or wide
            {
                sides[4 * wide] = l0;
                sides[4 * wide + 1] = h0;
                sides[4 * wide + 2] = l1;
                sides[4 * wide + 3] = h1;
                wides[wide++] = j;
            }
            else
            {
                reach0 = Math.Max(reach0, h0 - l0);
                reach1 = Math.Max(reach1, h1 - l1);
                cellsB[j] = grid.Cell(l0, l1);
            }
        }

        boxes.Bucket(b, nb, cells, widen: false);
        into.Box = grid;
        into.First = g0;
        into.Second = g1;
        into.Wide0 = wide0;
        into.Wide1 = wide1;
        into.Reach0 = reach0;
        into.Reach1 = reach1;
        into.WideCount = wide;
    }

    /// <summary>
    /// The other table's side of a draw's grid (<see cref="Place"/>): the cells, its boxes by cell, its wide boxes and the
    /// largest box placed per axis; kept on the table's clusters (<see cref="Clusters.Grid"/>) for the lists drawn a few
    /// clusters at a time, from the keep it was placed from (<see cref="Builds"/>, -1: none; a table whose boxes spread
    /// along fewer than two axes has none, <see cref="Flat"/>).
    /// </summary>
    private sealed class NeighborGrid
    {
        public BoxGrid Box;
        public readonly CellBoxes Cells = new();
        public int[] Wide = new int[64];

        /// <summary>The sides of each wide box on the grid's axes, side by side (low and high on the first, then the second).</summary>
        public float[] WideSides = new float[4 * 64];
        public int WideCount, First, Second, Builds = -1;
        public float Wide0, Wide1, Reach0, Reach1;
        public bool Flat;
    }

    /// <summary>
    /// The boxes of <paramref name="range"/>'s cells of <paramref name="grid"/> (<paramref name="count0"/> cells wide)
    /// that meet box <paramref name="at"/> of <paramref name="from"/> widened by <paramref name="r"/>: a box of the table
    /// against the other's grid, or (<paramref name="reverse"/>) a wide box of the other table against the table's grid
    /// of widened boxes; a half list keeps the pairs whose other cluster is at or after the table's. Each cell's boxes
    /// lie side by side: the walk reads them in order.
    /// </summary>
    private void Walk(Clusters from, int at, float r, CellBoxes grid, bool half, bool reverse, CellRange range, int count0, ref int found)
    {
        int c = from.Capacity, capacity = grid.Capacity;
        float l0 = from.Low[at] - r, h0 = from.High[at] + r;
        float l1 = from.Low[c + at] - r, h1 = from.High[c + at] + r;
        float l2 = from.Low[2 * c + at] - r, h2 = from.High[2 * c + at] + r;
        var starts = grid.Starts;
        var boxes = grid.Boxes;
        // Sides past the boxes' axes read 0 on both sides: the test passes.
        var low0 = grid.Low.AsSpan(0, capacity);
        var high0 = grid.High.AsSpan(0, capacity);
        var low1 = grid.Low.AsSpan(capacity, capacity);
        var high1 = grid.High.AsSpan(capacity, capacity);
        var low2 = grid.Low.AsSpan(2 * capacity, capacity);
        var high2 = grid.High.AsSpan(2 * capacity, capacity);
        for (int y = range.First1; y <= range.Last1; y++)
            for (int k = starts[y * count0 + range.First0], end = starts[y * count0 + range.Last0 + 1]; k < end; k++)
            {
                if (!(l0 <= high0[k]) | !(low0[k] <= h0) | !(l1 <= high1[k]) | !(low1[k] <= h1) | !(l2 <= high2[k]) | !(low2[k] <= h2)) continue;
                int other = boxes[k];
                if (reverse)
                {
                    if (!half || at >= other) Add(ref found, other, at);
                }
                else if (!half || other >= at) Add(ref found, at, other);
            }
    }

    /// <summary>
    /// One side's boxes of a draw's grid, by cell: each box's cell (-1 for none, -2 for a wide box of the table), the
    /// start of each cell in cell order, the boxes in cell order and their sides there (widened by their reach for the
    /// table), axis-major. Kept by the pair state; grown in warm-up only.
    /// </summary>
    private sealed class CellBoxes
    {
        public int[] Cells = new int[64], Boxes = new int[64], Starts = new int[64];
        public float[] Low = new float[3 * 64], High = new float[3 * 64];
        public int Capacity = 64;

        public void Reserve(int boxes, int cells)
        {
            if (Starts.Length < cells + 1) Starts = new int[Math.Max(cells + 1, Starts.Length * 2)];
            if (boxes <= Capacity) return;
            Capacity = Math.Max(boxes, Capacity * 2);
            Cells = new int[Capacity];
            Boxes = new int[Capacity];
            Low = new float[3 * Capacity];
            High = new float[3 * Capacity];
        }

        /// <summary>
        /// The boxes of <paramref name="clusters"/> with a cell (<see cref="Cells"/> at or above 0) in cell order, cell
        /// c's from <see cref="Starts"/>[c] to <see cref="Starts"/>[c + 1] (a counting sort, boxes of a cell in their
        /// order), and their sides (<paramref name="widen"/>: less and plus each cluster's kept reach); the axes past
        /// the boxes' 0. O(boxes + cells).
        /// </summary>
        public void Bucket(Clusters clusters, int count, int cells, bool widen)
        {
            var starts = Starts;
            Array.Clear(starts, 0, cells + 1);
            for (int k = 0; k < count; k++)
                if (Cells[k] >= 0)
                    starts[Cells[k] + 1]++;
            for (int cell = 0; cell < cells; cell++) starts[cell + 1] += starts[cell];
            for (int k = 0; k < count; k++)
                if (Cells[k] >= 0)
                    Boxes[starts[Cells[k]]++] = k;
            for (int cell = cells; cell > 0; cell--) starts[cell] = starts[cell - 1]; // starts[c] is the start of cell c again
            starts[0] = 0;
            int placed = starts[cells], c = clusters.Capacity, axes = clusters.Axes;
            for (int t = 0; t < 3; t++)
            {
                var low = Low.AsSpan(t * Capacity, placed);
                var high = High.AsSpan(t * Capacity, placed);
                if (t >= axes)
                {
                    low.Clear();
                    high.Clear();
                    continue;
                }

                for (int k = 0; k < placed; k++)
                {
                    int box = Boxes[k];
                    float r = widen ? clusters.KeptCutoff[box] : 0;
                    low[k] = clusters.Low[t * c + box] - r;
                    high[k] = clusters.High[t * c + box] + r;
                }
            }
        }
    }

    /// <summary>The cells of a draw's grids: an origin, a size and a count per axis.</summary>
    private struct BoxGrid
    {
        public float Origin0, Origin1, Size0, Size1, Inverse0, Inverse1;
        public int Count0, Count1;

        /// <summary>The cell of the point (<paramref name="x0"/>, <paramref name="x1"/>), clamped to the grid.</summary>
        public readonly int Cell(float x0, float x1) => Index(x1, Origin1, Inverse1, Count1) * Count0 + Index(x0, Origin0, Inverse0, Count0);

        /// <summary>
        /// The cells of the box [<paramref name="l0"/>, <paramref name="h0"/>] × [<paramref name="l1"/>,
        /// <paramref name="h1"/>], clamped to the grid; false when its sides are not finite or it covers more than
        /// <paramref name="most"/> cells (testing every box costs less).
        /// </summary>
        public readonly bool Covers(float l0, float h0, float l1, float h1, int most, out CellRange range)
        {
            range = default;
            if (!float.IsFinite(l0) || !float.IsFinite(h0) || !float.IsFinite(l1) || !float.IsFinite(h1)) return false;
            range = new CellRange(Index(l0, Origin0, Inverse0, Count0), Index(h0, Origin0, Inverse0, Count0),
                Index(l1, Origin1, Inverse1, Count1), Index(h1, Origin1, Inverse1, Count1));
            return (long)(range.Last0 - range.First0 + 1) * (range.Last1 - range.First1 + 1) <= most;
        }

        private static int Index(float x, float origin, float inverse, int count)
        {
            float c = (x - origin) * inverse;
            return c <= 0 ? 0 : c >= count - 1 ? count - 1 : (int)c;
        }
    }

    /// <summary>A rectangle of a grid's cells, both ends included.</summary>
    private readonly record struct CellRange(int First0, int Last0, int First1, int Last1);

    /// <summary>Whether box <paramref name="i"/> of <paramref name="a"/> widened by <paramref name="r"/> meets box <paramref name="j"/> of <paramref name="b"/> on every axis (an inverted box of b meets none).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Meets(Clusters a, int i, float r, Clusters b, int j, int axes)
    {
        int ca = a.Capacity, cb = b.Capacity;
        for (int k = 0; k < axes; k++)
            if (!(a.Low[k * ca + i] - r <= b.High[k * cb + j]) || !(b.Low[k * cb + j] <= a.High[k * ca + i] + r))
                return false;
        return true;
    }

    /// <summary>
    /// The two axes a draw's grid spans (the boxes spread the most along them, <see cref="SweepAxis"/>'s measure), first
    /// the wider; false when the second spreads nowhere (a crowd on a line: the sweep).
    /// </summary>
    private static bool Spreads(Clusters a, Clusters b, int axes, out int first, out int second)
    {
        first = second = -1;
        float widest = -1, next = -1;
        for (int k = 0; k < axes; k++)
        {
            float spread = Spread(a, b, k);
            if (spread > widest)
            {
                (second, next) = (first, widest);
                (first, widest) = (k, spread);
            }
            else if (spread > next) (second, next) = (k, spread);
        }

        return second >= 0 && next > 0;
    }

    /// <summary>
    /// The axis a draw's sweep sorts the boxes along: the one the lows of both tables' boxes spread the most along, so
    /// the fewest boxes overlap on it (each overlap a step of the sweep). A crowd on a strip, swept across it, overlaps
    /// everywhere: every box against every box of the other side, O(clusters²) per draw (VoxelServer's players start
    /// on a strip 48 blocks wide along x and 375 long along z: three times the steps of the sweep along z). O(clusters).
    /// </summary>
    private static int SweepAxis(Clusters a, Clusters b, int axes)
    {
        int best = 0;
        float widest = -1;
        for (int k = 0; k < axes; k++)
        {
            float spread = Spread(a, b, k);
            if (spread > widest) // no finite box: -infinity, never wider
            {
                widest = spread;
                best = k;
            }
        }

        return best;
    }

    /// <summary>How far apart the low sides of both tables' finite boxes lie on <paramref name="axis"/> (an inverted box holds no row): -infinity without one.</summary>
    private static float Spread(Clusters a, Clusters b, int axis)
    {
        float low = float.PositiveInfinity, high = float.NegativeInfinity;
        Lows(a, axis, ref low, ref high);
        Lows(b, axis, ref low, ref high);
        return high - low;

        static void Lows(Clusters clusters, int axis, ref float low, ref float high)
        {
            var lows = clusters.Low.AsSpan(axis * clusters.Capacity, clusters.ClusterCount);
            var highs = clusters.High.AsSpan(axis * clusters.Capacity, clusters.ClusterCount);
            for (int i = 0; i < lows.Length; i++)
                if (lows[i] <= highs[i] && float.IsFinite(lows[i]))
                {
                    low = Math.Min(low, lows[i]);
                    high = Math.Max(high, lows[i]);
                }
        }
    }

    /// <summary>How a pass picks the lists of each row's neighbors: by their cost (Auto), never, or whenever they hold (On: tests, benchmarks).</summary>
    internal enum ListMode { Auto, Off, On }

    /// <summary>The pick of every pair pass of the process (benchmarks and tests set it).</summary>
    internal static ListMode Lists = ListMode.Auto;

    /// <summary>
    /// What a list's entry costs, in steps of the clusters' ranges (a neighbor against a cluster): the entry's load, the
    /// neighbor's row out of stride, the distance test (calibrated with PairsBenchmark).
    /// </summary>
    internal const float ListCost = 2;

    /// <summary>A pick of the lists must save this share of the ranges' cost at least, against the error of its estimate.</summary>
    internal const float ListGain = 0.8f;

    /// <summary>About how many clusters of a table the estimate of a list's entries tests (<see cref="Estimate"/>).</summary>
    private const int Samples = 64;

    /// <summary>The draws of a list's ranges between two counts of the share of its candidates within its radius.</summary>
    private const int Resample = 16;

    /// <summary>
    /// Whether this pass of <paramref name="list"/>'s tables visits each row's list of neighbors (Verlet's list: the
    /// rows of the ranges within the reach plus the skin, the boxes' margin) instead of the clusters' ranges: the list
    /// built (O(candidates)) or kept (O(rows): it holds while the rows of both tables together moved less than the skin
    /// since it was built and the ranges were not drawn again). Auto builds one only where it costs less per pass than
    /// the ranges for a method of <paramref name="width"/> rows per step, its build spread over the passes the last
    /// one held: dense neighborhoods and wide vectors keep the ranges.
    /// </summary>
    private bool Listed<T, TOrder>(PairList list, int bit, int width) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        var mode = Lists;
        if (mode == ListMode.Off) return false;
        Clusters own = list.Table, their = list.Other;
        float skin = float.IsFinite(_margin) ? _margin : 0;
        if (list.Listed)
        {
            if (list.ListedDraw == list.Draws && list.SaveA == own.Saves && list.SaveB == their.Saves && list.Skin == skin &&
                Moved<T, TOrder>(own, bit) + Moved<T, TOrder>(their, bit) + list.Slack <= skin * 0.99f)
                return true;
            list.Listed = false;
            list.Life = Math.Max(1, _pass - list.BuiltPass);
        }

        if (mode == ListMode.Auto)
        {
            // A list extended since its draw keeps the ranges: its clusters follow the filter from pass to pass, so lists
            // built now would be built again at its next extension, and their estimate (O(the clusters it covers)) cost a
            // pass over a filter passing few rows more than its pairs (PairFilterBenchmark at 40,000 hunters: 41 us).
            if (list.Extended) return false;
            if (list.EstimatedDraw != list.Draws) Estimate<T, TOrder>(list, bit, skin);
            // Per pass: the ranges' steps against the list's entries, its build (a test per candidate) spread over the
            // passes the last one held, and the check of both tables' rows.
            float ranges = list.Candidates / width;
            float lists = list.Entries * ListCost + list.Candidates / list.Life + own.Table.Count + their.Table.Count;
            if (!(lists < ranges * ListGain)) return false;
        }

        return Build<T, TOrder>(list, bit, skin);
    }

    /// <summary>
    /// The candidates of <paramref name="list"/>'s ranges (each cluster's rows times the rows of its ranges, O(clusters))
    /// and its entries: the candidates times the share of them within the list's radius, counted on 64 clusters spread
    /// over the table (each one of a smaller table) at the first draw and every <see cref="Resample"/>th one after
    /// (O(the candidates of 64 clusters)). Counting on every eighth cluster at each draw cost a moving crowd of 100,000
    /// rows 27 % of its pass, and on 64 clusters at each draw 8 % of a sparse one of 10,000 (PairListsBenchmark).
    /// </summary>
    private void Estimate<T, TOrder>(PairList list, int bit, float skin) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        list.EstimatedDraw = list.Draws;
        bool sample = list.Estimates++ % Resample == 0;
        list.Candidates = list.Entries = 0;
        Clusters own = list.Table, their = list.Other;
        var table = own.Table;
        int a = table.ColumnIndex(bit), b = their.Table.ColumnIndex(bit);
        if (a < 0 || b < 0) return;
        ref T rows = ref table.Data<T>(a);
        ref T others = ref their.Table.Data<T>(b);
        // A partial list samples among the clusters it drew (the others have no ranges).
        int count = table.Count, size = own.Size, n = own.ClusterCount, drawn = n;
        bool partial = list.Partial;
        var covered = list.Covered;
        if (partial)
        {
            drawn = 0;
            for (int k = 0, words = (n + 63) >> 6; k < words; k++) drawn += BitOperations.PopCount(covered[k]);
        }

        int step = sample ? Math.Max(1, drawn / Samples) : int.MaxValue, index = 0;
        double candidates = 0, sampled = 0, entries = 0;
        for (int c = 0, words = (n + 63) >> 6; c < words; c++)
        for (ulong bits = partial ? covered[c] : RowFilter.RowMask(c, n); bits != 0; bits &= bits - 1) // a partial list's clusters only
        {
            int w = (c << 6) + BitOperations.TrailingZeroCount(bits);
            int first = w * size, end = Math.Min(first + size, count), at = list.Starts[2 * w], to = list.Starts[2 * w + 1];
            long span = 0;
            for (int k = at; k < to; k += 2) span += list.Ranges[k + 1] - list.Ranges[k];
            candidates += (double)span * (end - first);
            if (!sample || index++ % step != 0) continue; // between samples, the candidates only
            float reach = own.KeptCutoff[w];
            if (!float.IsFinite(reach)) // every pair of the cluster runs: no list
            {
                list.Share = float.NaN;
                return;
            }

            sampled += (double)span * (end - first);
            float r2 = Radius(reach, skin);
            for (int i = first; i < end; i++)
            {
                var point = TOrder.Point(in Unsafe.Add(ref rows, i));
                for (int k = at; k < to; k += 2)
                    for (int j = list.Ranges[k], stop = list.Ranges[k + 1]; j < stop; j++)
                        if (!(Vector3.DistanceSquared(point, TOrder.Point(in Unsafe.Add(ref others, j))) > r2)) entries++;
            }
        }

        if (sample) list.Share = sampled > 0 ? (float)(entries / sampled) : 0;
        list.Candidates = (float)candidates;
        list.Entries = list.Share * list.Candidates; // NaN until a sample: no list
    }

    /// <summary>The square of a list's radius: the cutoff plus the skin, widened against the rounding of the method's own test.</summary>
    private static float Radius(float reach, float skin)
    {
        float radius = reach + skin;
        return radius * radius * (1 + 1e-3f);
    }

    /// <summary>
    /// Each row's list of <paramref name="list"/>: the rows of its cluster's ranges within the cluster's kept cutoff plus
    /// <paramref name="skin"/> (a NaN distance too: the method's test lets it through; of a half list, the rows after
    /// the row only), ascending, after saving the
    /// points of a table whose rows moved past a quarter of the skin since its last save. False when a cluster has no
    /// finite cutoff or a table no point. O(candidates).
    /// </summary>
    private unsafe bool Build<T, TOrder>(PairList list, int bit, float skin) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        Clusters own = list.Table, their = list.Other;
        var table = own.Table;
        int a = table.ColumnIndex(bit), b = their.Table.ColumnIndex(bit);
        if (a < 0 || b < 0) return false;
        float movedA = Moved<T, TOrder>(own, bit);
        if (!(movedA <= skin * 0.25f)) movedA = Save<T, TOrder>(own, bit);
        float movedB = Moved<T, TOrder>(their, bit); // the save of one table against itself counts twice, as checked
        if (!(movedB <= skin * 0.25f)) movedB = Save<T, TOrder>(their, bit);
        ref T rows = ref table.Data<T>(a);
        ref T others = ref their.Table.Data<T>(b);
        int count = table.Count, size = own.Size, n = own.ClusterCount, found = 0;
        bool half = list.Half;
        if (list.NearStarts.Length < count + 1) list.NearStarts = new int[Math.Max(count + 1, list.NearStarts.Length * 2)];
        var starts = list.NearStarts;
        var near = list.Near;
        // A first list gets room for the entries the pick estimated and a quarter more, at once: grown by doubling from
        // nothing, a first list of 300,000 entries left 2 MB of smaller arrays behind (VoxelServer's zombie search).
        // Later lists grow only when their entries overflow: the estimate (Share * Candidates) jumps with the candidates
        // when a margin grows or boxes escape, and a list replaced for an estimate its entries never reach allocates
        // after warm-up (an allocation test failed once that way) or at every build (44 KB a tick, PairListsBenchmark).
        if (near.Length == 0 && list.Entries > 0) near = near.Resized(_native, (int)Math.Min(list.Entries * 1.25f, Array.MaxLength));
        // The block's address and length in locals, read again only when it grows: an entry is one store, no range check
        // against the array (found < capacity) and no reload of its address after the store.
        int* entries = near.Data;
        int capacity = near.Length;
        for (int w = 0; w < n; w++)
        {
            float reach = own.KeptCutoff[w];
            if (!float.IsFinite(reach)) return false;
            float r2 = Radius(reach, skin);
            int first = w * size, end = Math.Min(first + size, count), at = list.Starts[2 * w], to = list.Starts[2 * w + 1];
            for (int i = first; i < end; i++)
            {
                starts[i] = found;
                var point = TOrder.Point(in Unsafe.Add(ref rows, i));
                for (int k = at; k < to; k += 2)
                    for (int j = list.Ranges[k], stop = list.Ranges[k + 1]; j < stop; j++)
                        if (!(Vector3.DistanceSquared(point, TOrder.Point(in Unsafe.Add(ref others, j))) > r2))
                        {
                            if (found == capacity) // grows to the densest list
                            {
                                near = near.Resized(_native, Math.Max(64, found * 2));
                                entries = near.Data;
                                capacity = near.Length;
                            }

                            entries[found++] = j;
                        }
            }
        }

        starts[count] = found;
        if (half) Halve(starts, near, count);
        list.Near = near;
        list.Listed = true;
        list.ListedDraw = list.Draws;
        list.SaveA = own.Saves;
        list.SaveB = their.Saves;
        list.Slack = movedA + movedB;
        list.Skin = skin;
        list.BuiltPass = _pass;
        return true;
    }

    /// <summary>
    /// A half list (a table against itself, <see cref="PairList.Half"/>): each row's list of <paramref name="count"/>
    /// rows keeps the rows after it only (a prefix of the ascending list goes), in place. O(entries).
    /// Apart from the build's loop, so the full lists' loop stays as it is.
    /// </summary>
    private static unsafe void Halve(int[] starts, NativeArray<int> near, int count)
    {
        int* entries = near.Data; // starts[count] entries, below the block's length
        int kept = 0;
        for (int i = 0; i < count; i++)
        {
            int from = starts[i], to = starts[i + 1]; // starts[i + 1] is read before row i + 1 rewrites it
            starts[i] = kept;
            for (int k = from; k < to; k++)
                if (entries[k] > i) entries[kept++] = entries[k];
        }

        starts[count] = kept;
    }

    /// <summary>Save the points of <paramref name="clusters"/>' rows now, which later moves are measured from: 0, the move since. O(rows).</summary>
    private float Save<T, TOrder>(Clusters clusters, int bit) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        var table = clusters.Table;
        int count = table.Count;
        if (clusters.Saved.Length < count) clusters.Saved = new Vector3[Math.Max(count, clusters.Saved.Length * 2)];
        ref T rows = ref table.Data<T>(table.ColumnIndex(bit));
        var saved = clusters.Saved;
        for (int i = 0; i < count; i++) saved[i] = TOrder.Point(in Unsafe.Add(ref rows, i));
        clusters.SavedCount = count;
        clusters.Saves++;
        clusters.MovedPass = _pass;
        return clusters.Moved = 0;
    }

    /// <summary>
    /// The farthest any row of <paramref name="clusters"/>' table moved since its points were saved (a little over it),
    /// once per pass: infinity when the table's count changed, nothing was saved or a point is NaN. Absent and dead rows
    /// are measured too: a list covers every row, whichever passes. O(rows).
    /// </summary>
    private float Moved<T, TOrder>(Clusters clusters, int bit) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
    {
        if (clusters.MovedPass == _pass) return clusters.Moved;
        clusters.MovedPass = _pass;
        var table = clusters.Table;
        int count = table.Count, column = table.ColumnIndex(bit);
        if (clusters.SavedCount != count || column < 0) return clusters.Moved = float.PositiveInfinity;
        ref T rows = ref table.Data<T>(column);
        ref Vector3 saved = ref MemoryMarshal.GetArrayDataReference(clusters.Saved); // SavedCount points
        float most = 0;
        for (int i = 0; i < count; i++)
        {
            float d2 = Vector3.DistanceSquared(TOrder.Point(in Unsafe.Add(ref rows, i)), Unsafe.Add(ref saved, i));
            if (d2 > most) most = d2;
            else if (float.IsNaN(d2)) return clusters.Moved = float.PositiveInfinity;
        }

        return clusters.Moved = MathF.Sqrt(most) * (1 + 1e-4f);
    }

    private void Add(ref int found, int first, int second)
    {
        if (found == _pairA.Length)
        {
            Array.Resize(ref _pairA, found * 2); // warm-up only
            Array.Resize(ref _pairB, found * 2);
        }

        _pairA[found] = first;
        _pairB[found++] = second;
    }

    /// <summary>
    /// One table's clusters: the boxes kept (the margin added when kept) and the boxes of this pass, axis-major: axis k
    /// of cluster w at <c>k * Capacity + w</c>, and each cluster's reach (this pass's and the one kept). A cluster whose
    /// rows hold a NaN point gets a box over everything, so it meets every cluster (a NaN distance passes a test of the
    /// form <c>if (d2 &gt;= r2) return</c>).
    /// </summary>
    private sealed class Clusters(Archetype table, int slot)
    {
        public readonly Archetype Table = table;

        /// <summary>The slot in its pair state (<see cref="PairState._slots"/>); the index of the lists against it in <see cref="Lists"/>.</summary>
        public readonly int Slot = slot;

        /// <summary>This table's lists against each other table, by the other's <see cref="Slot"/> (null: not met).</summary>
        public PairList[] Lists = [];
        public bool Kept, Escapes;

        /// <summary>The boxes that left their kept ones in the last <see cref="Draw{T, TOrder}"/>, and which (the first <see cref="Escaped"/> of <see cref="Left"/>).</summary>
        public int Escaped;
        public int[] Left = [];
        public int Count, Size, ClusterCount, Builds, Passes, Pass, Axes, Capacity;
        public long Version;
        public float[] Low = [], High = [], Cutoff = [], KeptCutoff = [];

        /// <summary>
        /// The clusters kept one by one since the table's last <see cref="Keep"/> (<see cref="KeepOne"/>), in order, and
        /// their count: a list of the table, or against it, that read the first k of them draws again what the rest
        /// changed. Bounded by the clusters: past one in eight (a refresh, <see cref="PairState.RekeyShare"/>) or one per
        /// cluster (<see cref="PairState.Few{T, TOrder, TJob}"/>) every box is kept again, which empties it.
        /// </summary>
        public int[] Rekeys = [];
        public int Rekeyed;

        /// <summary>
        /// The grid of this table's boxes as the other table of a list drawn a few clusters at a time
        /// (<see cref="PairList.Partial"/>), kept while its boxes are (<see cref="NeighborGrid.Builds"/>): a list that
        /// gains a cluster walks it without placing the boxes again.
        /// </summary>
        public NeighborGrid Grid;

        // The points a list's moves are measured from (Saves counts the saves), and the farthest move this pass.
        public Vector3[] Saved = [];
        public int SavedCount = -1, Saves, MovedPass = -1;
        public float Moved;
        private float[] _low = [], _high = [];

        public void Reserve(int clusters)
        {
            if (clusters <= Capacity) return;
            int capacity = Math.Max(clusters, Capacity * 2);
            // Growing means the count changed: the clusters are kept again this pass, nothing to copy.
            Low = new float[3 * capacity];
            High = new float[3 * capacity];
            _low = new float[3 * capacity];
            _high = new float[3 * capacity];
            Cutoff = new float[capacity];
            KeptCutoff = new float[capacity];
            Rekeys = new int[capacity];
            Left = new int[capacity];
            Rekeyed = 0;
            Capacity = capacity;
            Kept = false;
        }

        /// <summary>
        /// The box of each cluster over the points of its rows that hold the component, into this pass's boxes; when
        /// <paramref name="check"/>, whether some cluster's box left the kept one (its rows moved past the margin), and how many
        /// did (<see cref="Escaped"/>).
        /// O(rows).
        /// </summary>
        public bool Draw<T, TOrder>(Archetype table, int bit, bool check)
            where T : struct, IComponent where TOrder : struct, IRowOrder<T>
        {
            int column = table.ColumnIndex(bit), count = table.Count, c = Capacity, size = Size, axes = Axes;
            if (column < 0) return Everywhere(clusters: ClusterCount); // no point: a method without a cutoff test, every pair runs
            ref T row0 = ref table.Data<T>(column);
            var present = table.Bits(column);
            int escaped = 0;
            var left = Left;
            for (int w = 0, clusters = ClusterCount; w < clusters; w++)
                if (Box<T, TOrder>(ref row0, present, count, w, check))
                    left[escaped++] = w;

            Escaped = escaped;
            return escaped != 0;
        }

        /// <summary>
        /// The box of cluster <paramref name="w"/> over the points of its rows that hold the component (row 0 of the
        /// column <paramref name="row0"/>, its presence bits <paramref name="present"/>), into this pass's boxes; when
        /// <paramref name="check"/>, whether it left the kept one. O(rows of a cluster).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Box<T, TOrder>(ref T row0, NativeArray<ulong> present, int count, int w, bool check)
            where T : struct, IComponent where TOrder : struct, IRowOrder<T>
        {
            int c = Capacity, size = Size, axes = Axes;
            var infinity = Vector128.Create(float.PositiveInfinity);
            var low = infinity;
            var high = -infinity;
            var nan = Vector128<float>.Zero;
            for (int row = w * size, end = Math.Min(row + size, count); row < end; row++)
            {
                if (!present.IsNull && ((present[row >> 6] >> row) & 1) == 0) continue; // shift is mod 64
                var point = TOrder.Point(in Unsafe.Add(ref row0, row)).AsVector128();
                low = Vector128.MinNative(low, point);
                high = Vector128.MaxNative(high, point);
                nan |= ~Vector128.Equals(point, point);
            }

            if (nan != Vector128<float>.Zero)
            {
                low = -infinity;
                high = infinity;
            }

            bool left = false;
            for (int k = 0; k < axes; k++)
            {
                float l = low[k], h = high[k];
                _low[k * c + w] = l;
                _high[k * c + w] = h;
                left |= check && l <= h && (l < Low[k * c + w] || h > High[k * c + w]);
            }

            return left;
        }

        /// <summary>Boxes over everything for every cluster (their rows have no point): never left.</summary>
        private bool Everywhere(int clusters)
        {
            for (int k = 0, c = Capacity; k < Axes; k++)
                for (int w = 0; w < clusters; w++)
                {
                    _low[k * c + w] = float.NegativeInfinity;
                    _high[k * c + w] = float.PositiveInfinity;
                }

            return false;
        }

        /// <summary>Keep this pass's boxes, widened by <paramref name="margin"/> on every side, and the reaches.</summary>
        public void Keep(float margin)
        {
            int c = Capacity, clusters = ClusterCount;
            for (int k = 0; k < Axes; k++)
                for (int w = 0; w < clusters; w++)
                {
                    Low[k * c + w] = _low[k * c + w] - margin;
                    High[k * c + w] = _high[k * c + w] + margin;
                }

            Array.Copy(Cutoff, KeptCutoff, clusters);
            Kept = true;
            Builds++;
            Rekeyed = 0;
        }

        /// <summary>
        /// Keep cluster <paramref name="w"/>'s box of this pass alone, widened by <paramref name="margin"/>, and its reach
        /// (a pass over the clusters holding a passing row, <see cref="PairState.Few{T, TOrder, TJob}"/>, or a box that left
        /// alone, a lone jump): logged in <see cref="Rekeys"/>, which each list of the table, or against it, reads to draw
        /// again what that cluster meets. O(1).
        /// </summary>
        public void KeepOne(int w, float margin)
        {
            int c = Capacity;
            for (int k = 0; k < Axes; k++)
            {
                Low[k * c + w] = _low[k * c + w] - margin;
                High[k * c + w] = _high[k * c + w] + margin;
            }

            KeptCutoff[w] = Cutoff[w];
            Rekeys[Rekeyed++] = w;
        }
    }

    /// <summary>Per cluster of a table, the row ranges of another table (or its own) to visit, and the keeps they were drawn from.</summary>
    private sealed class PairList(Clusters table, Clusters other)
    {
        public readonly Clusters Table = table, Other = other;

        /// <summary>A symmetric job's list of a table against itself: each cluster's ranges start at its own, each row's list after it.</summary>
        public bool Half;

        /// <summary>
        /// Drawn for the clusters holding a passing row only (<see cref="Covered"/>, a bit per cluster of the table; the
        /// others have no ranges): fewer than one in <see cref="PartialShare"/>.
        /// </summary>
        public bool Partial;
        public ulong[] Covered = [];

        /// <summary>
        /// Drawn a few clusters at a time (<see cref="PairState.DrawFew"/>): each covered cluster's ranges where
        /// <see cref="Starts"/> says, the others' empty, the first <see cref="Used"/> of <see cref="Ranges"/> taken; so
        /// clusters are added without a draw (<see cref="PairState.Extend"/>), which sets <see cref="Extended"/> until the next
        /// draw.
        /// </summary>
        public bool Incremental, Extended;
        public int Used;

        /// <summary>The clusters of the table, and of the other, kept one by one that this list read (<see cref="Clusters.Rekeyed"/>).</summary>
        public int Synced, OtherSynced;
        public int Builds = -1, OtherBuilds = -1, Draws;
        public int[] Starts = [], Ranges = [], Order = [];

        // What a pass over the ranges costs (row pairs: each cluster's rows times its ranges' rows, Drawn), the least
        // since either table was last sorted, and the sorts it was counted from (RowOrder.Sorts of each table).
        public long Drawn, Least;
        public int SortsA = -1, SortsB = -1;

        /// <summary>A symmetric job's: what its parallel pass works out once per draw (made by its first pass).</summary>
        public PairSchedule Schedule;

        // The list of each row's neighbors (Verlet's): its rows, the draw and saves it was built from, the moves it
        // allows, how long the last one held, and the estimate of its cost for the current draw.
        public int[] NearStarts = [];

        /// <summary>The rows' neighbor lists: a block of the world's (they grow with the pairs, the one large array of a pair pass).</summary>
        public NativeArray<int> Near;
        public bool Listed;
        public int ListedDraw = -1, SaveA, SaveB, BuiltPass, Life = PairState.Interval, EstimatedDraw = -1;
        public int Estimates;
        public float Slack, Skin, Candidates, Entries, Share = float.NaN;

        public void Reserve(int clusters, int pairs)
        {
            if (Starts.Length < 2 * clusters + 2) Starts = new int[Math.Max(2 * clusters + 2, Starts.Length * 2)];
            if (Order.Length < pairs) Order = new int[Math.Max(pairs, Order.Length * 2)];
            if (Ranges.Length < 2 * pairs) Ranges = new int[Math.Max(2 * pairs, Ranges.Length * 2)];
        }
    }
}
