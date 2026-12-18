using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// A component whose tables keep their rows in the order of <see cref="OrderKey"/>, with a box per cluster of rows (8, or 4
/// on ARM64) over <see cref="BoxPoint"/> (<see cref="RowClusters"/>). Declared with
/// <see cref="OrderByAttribute">[OrderBy]</see> on the key member, which makes the generator write both members
/// explicitly and register the order for every world: the interface alone orders nothing.
/// </summary>
/// <typeparam name="TKey">
/// The key: an integer type, <c>char</c>, <c>bool</c>, <c>float</c>, <c>double</c> or an enum (a radix sort orders its
/// bits). A spatial order is a Morton or Hilbert code of a quantized position, computed by the component.
/// </typeparam>
public interface IOrderKey<TKey> : IComponent where TKey : unmanaged
{
    /// <summary>The key rows are ordered by, ascending (rows with equal keys keep their order).</summary>
    TKey OrderKey { get; }

    /// <summary>The point the box of a cluster covers: up to three axes (the declaration's), the others 0.</summary>
    Vector3 BoxPoint { get; }
}

/// <summary>
/// How an order reads a row of <typeparamref name="T"/>: its key (rows ascending by it) and the point the boxes of
/// clusters cover. Written by the generator: for a pair method's distance test (the Hilbert code of the position over
/// two or three axes, <see cref="RowKeys.Hilbert"/>, its coordinate over one, <see cref="RowKeys.Morton"/>, quantized by
/// half the cutoff) and for <see cref="OrderByAttribute">[OrderBy]</see>; the
/// world asks for the order with <see cref="World.OrderRows{T, TOrder}"/>. Static members, so the sort calls them
/// without a delegate.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IRowOrder<T> where T : struct, IComponent
{
    /// <summary>The low bytes of <see cref="Key"/> that can differ (1 to 8): the sort's passes.</summary>
    static abstract int KeyBytes { get; }

    /// <summary>The row's key as an unsigned integer that orders like it (<see cref="RowKeys"/>), given the order's cell.</summary>
    static abstract ulong Key(in T row, float cell);

    /// <summary>The point the box of the row's cluster covers (up to three axes, the others 0).</summary>
    static abstract Vector3 Point(in T row);
}

/// <summary>Keys of generated orders (<see cref="IRowOrder{T}"/>).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RowKeys
{
    /// <summary>
    /// The Morton code (Z-order) of <paramref name="point"/>'s first <paramref name="axes"/> axes (1 to 3), each
    /// quantized to cells of <paramref name="cell"/>: rows near each other in space get near keys, so a sorted table's
    /// clusters of 8 rows are compact boxes. 63, 32 or 21 bits per axis (clamped past them; NaN is cell 0). O(1).
    /// </summary>
    public static ulong Morton(Vector3 point, int axes, float cell)
    {
        float scale = 1 / cell;
        switch (axes)
        {
            case 1: return Quantize(point.X * scale, 63);
            case 2: return Spread2(Quantize(point.X * scale, 32)) | Spread2(Quantize(point.Y * scale, 32)) << 1;
            default:
                return Spread3(Quantize(point.X * scale, 21)) | Spread3(Quantize(point.Y * scale, 21)) << 1
                    | Spread3(Quantize(point.Z * scale, 21)) << 2;
        }
    }

    /// <summary>
    /// The Hilbert code of <paramref name="point"/>'s first <paramref name="axes"/> axes (2 or 3), each quantized to cells
    /// of <paramref name="cell"/> (32 bits per axis over two, 21 over three; clamped past them; NaN is cell 0):
    /// consecutive keys are neighboring cells, so a sorted table's clusters are compact boxes without the jumps of
    /// <see cref="Morton"/>'s order (a cluster across a jump spans up to the map), and fewer of them meet. O(1): over
    /// two axes a prefix scan over the bits, over three a table of the curve's 24 orientations walked three levels a step.
    /// </summary>
    public static ulong Hilbert(Vector3 point, int axes, float cell)
    {
        float scale = 1 / cell;
        return axes == 2
            ? HilbertIndex((uint)Quantize(point.X * scale, 32), (uint)Quantize(point.Y * scale, 32))
            : HilbertIndex((uint)Quantize(point.X * scale, 21), (uint)Quantize(point.Y * scale, 21), (uint)Quantize(point.Z * scale, 21));
    }

    /// <summary>
    /// The index of cell (<paramref name="x"/>, <paramref name="y"/>) along the Hilbert curve over 2^32 x 2^32 cells:
    /// the orientation of every level found by a parallel prefix scan over the bits (rawrunprotected's
    /// hilbert_curves, widened to 32 bits a side: one more round), then the index bits interleaved. Equal to the
    /// classic level-by-level walk (xy2d), checked in the tests.
    /// </summary>
    internal static ulong HilbertIndex(uint x, uint y)
    {
        const uint all = uint.MaxValue;
        // The first round of the scan from the bits themselves: per level, the transform (a swap, a flip) it applies.
        uint a = x ^ y, b = all ^ a, c = all ^ (x | y), d = x & (y ^ all);
        uint pa = a | (b >> 1), pb = (a >> 1) ^ a;
        uint pc = ((c >> 1) ^ (b & (d >> 1))) ^ c, pd = ((a & (c >> 1)) ^ (d >> 1)) ^ d;
        Round(ref pa, ref pb, ref pc, ref pd, 2);
        Round(ref pa, ref pb, ref pc, ref pd, 4);
        Round(ref pa, ref pb, ref pc, ref pd, 8);
        // The last round needs only the transforms of the levels, not their compositions.
        uint lc = pc ^ (pa & (pc >> 16)) ^ (pb & (pd >> 16));
        uint ld = pd ^ (pb & (pc >> 16)) ^ ((pa ^ pb) & (pd >> 16));
        a = lc ^ (lc >> 1);
        b = ld ^ (ld >> 1);
        uint i0 = x ^ y, i1 = b | (all ^ (i0 | a));
        return Spread2(i1) << 1 | Spread2(i0);
    }

    /// <summary>
    /// The index of cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) along the Hilbert curve over
    /// 2^21 cells a side (Skilling's curve, "Programming the Hilbert curve", 2004): each level's octant, the three axes'
    /// bits of that level (their Morton code), read in the orientation the levels above left, gives three bits of the
    /// index and the orientation below. The curve has 24 orientations (<see cref="Hilbert3.Octants"/>); the walk takes
    /// three levels a step through a table of each orientation's 512 triples of octants (<see cref="Hilbert3.Steps"/>,
    /// 24 KB), seven steps: no branch, a load per step. Equal to Skilling's transform, checked in the tests.
    /// </summary>
    internal static ulong HilbertIndex(uint x, uint y, uint z)
    {
        ulong octants = Spread3(x) << 2 | Spread3(y) << 1 | Spread3(z);
        // From the first orientation, three levels a step: each entry is its levels' nine index bits (low 9) and, above
        // them, the orientation below them, so the entry less its low 9 bits is that orientation's row of the table.
        ulong index = 0;
        uint row = 0;
        ref ushort steps = ref MemoryMarshal.GetArrayDataReference(Hilbert3.Steps);
        for (int shift = 54; shift >= 0; shift -= 9)
        {
            // In range: row is at most 23 * 512 and the octants of three levels at most 511, of a table of 24 * 512.
            uint step = Unsafe.Add(ref steps, (nint)(row + (uint)(octants >> shift & 511)));
            index = index << 9 | (step & 511);
            row = step & ~511u;
        }

        return index;
    }

    // One round of the prefix scan: each level's transform composed with the one `shift` levels above it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Round(ref uint pa, ref uint pb, ref uint pc, ref uint pd, int shift)
    {
        uint a = pa, b = pb, c = pc, d = pd;
        pa = (a & (a >> shift)) ^ (b & (b >> shift));
        pb = (a & (b >> shift)) ^ (b & ((a ^ b) >> shift));
        pc = c ^ (a & (c >> shift)) ^ (b & (d >> shift));
        pd = d ^ (b & (c >> shift)) ^ ((a ^ b) & (d >> shift));
    }

    /// <summary>The bits of any supported key (<see cref="OrderByAttribute">[OrderBy]</see>) as an unsigned integer that orders like it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Of<TKey>(TKey key) where TKey : unmanaged => OrderBits<TKey>.Of(key);

    // floor(v) as a signed integer of `bits` bits (at most 63; clamped in integers, as a double cannot hold 2^62 - 1),
    // offset to unsigned: cells order as their coordinates.
    private static ulong Quantize(float v, int bits)
    {
        long half = 1L << (bits - 1);
        double f = Math.Floor((double)v);
        long q = double.IsNaN(f) ? 0 : f <= -half ? -half : f >= half ? half - 1 : (long)f;
        return (ulong)(q + half);
    }

    // The low 32 bits spread to the even bits.
    private static ulong Spread2(ulong v)
    {
        v &= 0xFFFF_FFFF;
        v = (v | v << 16) & 0x0000_FFFF_0000_FFFF;
        v = (v | v << 8) & 0x00FF_00FF_00FF_00FF;
        v = (v | v << 4) & 0x0F0F_0F0F_0F0F_0F0F;
        v = (v | v << 2) & 0x3333_3333_3333_3333;
        return (v | v << 1) & 0x5555_5555_5555_5555;
    }

    // The low 21 bits spread to every third bit.
    private static ulong Spread3(ulong v)
    {
        v &= 0x1F_FFFF;
        v = (v | v << 32) & 0x1F_0000_0000_FFFF;
        v = (v | v << 16) & 0x1F_0000_FF00_00FF;
        v = (v | v << 8) & 0x100F_00F0_0F00_F00F;
        v = (v | v << 4) & 0x10C3_0C30_C30C_30C3;
        return (v | v << 2) & 0x1249_2492_4924_9249;
    }
}

/// <summary>The tables of the Hilbert curve over three axes (<see cref="RowKeys.HilbertIndex(uint, uint, uint)"/>).</summary>
internal static class Hilbert3
{
    /// <summary>
    /// Per orientation (24, the first at the top level) and octant (the axes' bits x, y, z, x highest): the octant's
    /// place along the curve (the low 3 bits) and the orientation inside it (times 8). Found from Skilling's transform:
    /// an orientation is the order in which it walks the octants of a cell, which no two share.
    /// </summary>
    public static ReadOnlySpan<byte> Octants =>
    [
        8, 17, 27, 2, 39, 46, 52, 5,
        56, 71, 73, 86, 91, 20, 10, 13,
        48, 1, 103, 110, 115, 18, 12, 21,
        126, 129, 29, 26, 79, 80, 140, 3,
        148, 43, 37, 34, 127, 128, 78, 81,
        156, 45, 35, 42, 31, 6, 160, 105,
        72, 87, 139, 4, 57, 70, 50, 53,
        0, 171, 111, 76, 49, 58, 102, 61,
        180, 143, 83, 184, 69, 54, 66, 97,
        16, 123, 9, 74, 47, 60, 38, 77,
        132, 95, 85, 14, 67, 144, 82, 33,
        142, 55, 185, 96, 93, 116, 90, 11,
        188, 107, 175, 176, 101, 98, 62, 65,
        164, 109, 119, 22, 99, 106, 152, 41,
        174, 177, 63, 64, 117, 114, 92, 19,
        30, 125, 161, 122, 7, 172, 104, 75,
        130, 25, 133, 166, 179, 136, 84, 191,
        94, 15, 141, 28, 145, 32, 138, 51,
        146, 155, 149, 36, 137, 24, 190, 167,
        154, 157, 147, 44, 169, 182, 120, 135,
        162, 165, 121, 134, 187, 108, 168, 183,
        118, 173, 23, 124, 153, 170, 40, 59,
        178, 113, 131, 88, 181, 158, 68, 151,
        186, 163, 89, 112, 189, 100, 150, 159,
    ];

    /// <summary>
    /// Per orientation and three levels' octants (the upper level's in the high 3 bits): the nine index bits of the three
    /// levels (the low 9) and the orientation below them (above them: the entry less its low 9 bits is its row here, the
    /// orientation times 512). Built from <see cref="Octants"/> once per process (24 KB: two levels a step, 3 KB, cost
    /// 1.15-1.22x its keys in Pairs3DBenchmark.Keys).
    /// </summary>
    public static readonly ushort[] Steps = Build();

    private static ushort[] Build()
    {
        var octants = Octants;
        var steps = new ushort[24 * 512];
        for (int orientation = 0; orientation < 24; orientation++)
            for (int three = 0; three < 512; three++)
            {
                int first = octants[orientation * 8 + (three >> 6)], second = octants[(first >> 3) * 8 + (three >> 3 & 7)];
                int third = octants[(second >> 3) * 8 + (three & 7)];
                steps[orientation * 512 + three] = (ushort)((first & 7) << 6 | (second & 7) << 3 | (third & 7) | (third >> 3) << 9);
            }

        return steps;
    }
}

/// <summary>[OrderBy]'s order: the key and point the generator wrote into the component (<see cref="IOrderKey{TKey}"/>).</summary>
internal readonly struct DeclaredOrder<T, TKey> : IRowOrder<T> where T : struct, IOrderKey<TKey> where TKey : unmanaged
{
    public static int KeyBytes => Unsafe.SizeOf<TKey>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Key(in T row, float cell) => OrderBits<TKey>.Of(row.OrderKey);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Point(in T row) => row.BoxPoint;
}

/// <summary>
/// The order of one table's rows and the boxes of its clusters (Archetype.Order): created with a table that holds a
/// component its world orders (<see cref="World.OrderRows{T, TOrder}"/>, which a generated pair method's setup calls,
/// or <see cref="OrderByAttribute">[OrderBy]</see> for every world), re-sorted by its world on the cadence (<see cref="World.SortRows{T}"/>
/// for one now). Between sorts the rows drift: a row that moves into a cluster's row (a swap-remove, closed tombstones)
/// widens that cluster's box to hold it, rows that join the table wait past <see cref="SortedRows"/>, and a row's own
/// point may move up to the margin before its cluster's box stops covering it. Rows that come and go every tick leave
/// clusters spanning the map, which pair passes pay for until the next sort: the update sorts sooner once they paid
/// what a sort costs (<see cref="Disturbed"/>).
/// <br/>
/// Owner thread only, under the structural gate: sorts, widenings and shrinks happen where rows move, never during a
/// parallel pass, so readers (<see cref="RowClusters"/>) on a pass's threads see boxes that do not change under them.
/// Memory: the boxes, 2 floats per axis per cluster, kept with the table and trimmed with it
/// (<see cref="World.TrimExcess"/>); the sort's keys and gathers are buffers of the shared array pools.
/// </summary>
internal abstract class RowOrder
{
    /// <summary>
    /// Rows per cluster unless an order asks for another size: a vector of floats, so a kernel holds a cluster's
    /// coordinates in one register per axis: 8 where 256-bit vectors are hardware (8 x 8 pairs of clusters), else 4
    /// (ARM64's NEON: 4 x 4). Decision D137 has the measurement against 16.
    /// </summary>
    public static int DefaultClusterSize => Vector256.IsHardwareAccelerated ? 8 : 4;

    /// <summary>Rows per cluster of this order: a power of two from 1 to 64.</summary>
    public readonly int ClusterSize;

    private static int _instances;

    /// <summary>The ordered component's bit.</summary>
    public readonly ushort Bit;

    /// <summary>Axes of <see cref="IOrderKey{TKey}.BoxPoint"/> the boxes cover (0 to 3).</summary>
    public readonly int Axes;

    /// <summary>Updates between sorts (<see cref="World.Update()"/> calls).</summary>
    public readonly int Interval;

    /// <summary>What each box is widened by on every side: how far a row may move between sorts and stay covered.</summary>
    public readonly float Margin;

    /// <summary>The cell the key is quantized by (a generated order's cutoff), passed to <see cref="IRowOrder{T}.Key"/>.</summary>
    public readonly float Cell;

    private readonly int _id = Interlocked.Increment(ref _instances);
    private int _changes;

    /// <summary>Rows in clusters: [0, SortedRows), at most the table's count. The rows past them joined since the sort.</summary>
    public int SortedRows;

    /// <summary>The update of the last sort (<see cref="World.DefaultUpdateCount"/>).</summary>
    public long SortedAt;

    /// <summary>Sort at the next update whatever the cadence: a new table, or rows restored from a snapshot or a save.</summary>
    public bool Stale = true;

    /// <summary>The boxes: the minimum of axis a in [a * BoxCapacity, +clusters), its maximum in [(Axes + a) * BoxCapacity, +clusters).</summary>
    public float[] Boxes = [];

    public int BoxCapacity;

    protected RowOrder(ushort bit, int axes, float cell, int interval, float margin, int clusterSize)
    {
        ClusterSize = clusterSize == 0 ? DefaultClusterSize : clusterSize;
        Bit = bit;
        Axes = axes;
        Cell = cell;
        Interval = interval;
        Margin = margin;
    }

    /// <summary>Throws for an order no table can keep (cold: a request or a registration).</summary>
    public static void Check(int axes, float cell, int interval, float margin, int clusterSize)
    {
        if (clusterSize != 0 && (clusterSize > 64 || !BitOperations.IsPow2(clusterSize)))
            throw new ArgumentOutOfRangeException(nameof(clusterSize), clusterSize, "A cluster holds a power of two of rows up to 64, or 0 for the machine's");
        if ((uint)axes > 3) throw new ArgumentOutOfRangeException(nameof(axes), axes, "A box covers up to 3 axes");
        if (!(cell > 0) || float.IsInfinity(cell)) throw new ArgumentOutOfRangeException(nameof(cell), cell, "A cell is a finite size above 0");
        if (interval < 1) throw new ArgumentOutOfRangeException(nameof(interval), interval, "Rows are sorted every 1 update or more");
        if (!(margin >= 0) || float.IsInfinity(margin)) throw new ArgumentOutOfRangeException(nameof(margin), margin, "A margin is a finite distance, 0 or more");
    }

    /// <summary>Clusters over the sorted rows (the last one may hold fewer than <see cref="ClusterSize"/>).</summary>
    public int ClusterCount => (SortedRows + ClusterSize - 1) / ClusterSize;

    /// <summary>Changes whenever the clusters do (a sort, a widened box, fewer sorted rows), unique across tables.</summary>
    public long Version => (long)_id << 32 | (uint)_changes;

    /// <summary>
    /// Restore the order: the keys of every row (rows lacking the component last), sorted by an LSD radix sort of
    /// (key, row), the rows moved once to their places (<see cref="Archetype.Permute"/>) unless they already were in
    /// order, then the boxes drawn. Returns whether rows moved. Inside the structural gate, outside passes, on a dense
    /// table. O(rows × (key bytes + columns)).
    /// </summary>
    public abstract bool Sort(Archetype table, NativeArray<EntityMeta> meta, ColumnSpares spares);

    /// <summary>Widen the box of the cluster of row <paramref name="row"/> (in the table's column) to hold the row.</summary>
    protected abstract void Widen(Archetype table, int row);

    /// <summary>A row of the table moved into row <paramref name="row"/>: its cluster's box grows to hold it.</summary>
    public void Moved(Archetype table, int row)
    {
        if (row >= SortedRows) return;
        Widen(table, row);
        _moved++;
        _changes++;
    }

    /// <summary>The table has <paramref name="count"/> rows now: the clusters end there.</summary>
    public void Shrink(int count)
    {
        if (count >= SortedRows) return;
        SortedRows = count;
        _changes++;
    }

    /// <summary>The rows were replaced (a restore, a load): no cluster until the next update sorts them.</summary>
    public void Reset()
    {
        SortedRows = 0;
        Stale = true;
        _changes++;
    }

    /// <summary>Give back the box room past the current clusters (<see cref="World.TrimExcess"/>).</summary>
    public void Trim()
    {
        int clusters = ClusterCount;
        if (clusters >= BoxCapacity) return;
        var boxes = clusters == 0 ? [] : new float[2 * Axes * clusters];
        for (int a = 0; a < 2 * Axes; a++) Array.Copy(Boxes, a * BoxCapacity, boxes, a * clusters, clusters);
        Boxes = boxes;
        BoxCapacity = clusters;
    }

    /// <summary>The minima (<paramref name="max"/> false) or maxima of axis <paramref name="axis"/>, one per cluster.</summary>
    public Span<float> Side(int axis, bool max) => Boxes.AsSpan((max ? Axes + axis : axis) * BoxCapacity, ClusterCount);

    /// <summary>Room for <paramref name="clusters"/> boxes (cold: only when the table grew past the last sort's clusters).</summary>
    protected void Reserve(int clusters)
    {
        if (clusters <= BoxCapacity) return;
        int capacity = Math.Max(clusters, BoxCapacity * 2);
        Boxes = new float[2 * Axes * capacity];
        BoxCapacity = capacity;
    }

    /// <summary>Sorts so far: a pair pass counts its cost from the last one (PairState.Disturbed).</summary>
    public int Sorts;

    // Rows moved into the sorted rows since the sort; the pairs pair passes paid for the rows that came and went since
    // (past the least each paid since the sort); what the passes of the last update paid per such row (summed over the
    // passes: two methods over the table pay twice), and the same of the passes since.
    private int _moved;
    private double _excess, _perRow, _perRowNow;

    /// <summary>
    /// What a sort costs per row, in row pairs of a pair pass: the keys, their radix sort and one permutation of every
    /// column against the pass's tests (33 ns a row of a crowd's table of 10,000 rows, 55 ns of 100,000, against
    /// 0.35 ns a pair: PairChurnBenchmark).
    /// </summary>
    public const double SortCost = 100;

    /// <summary>
    /// The rows of <paramref name="table"/> out of their place since the sort: moved into a removed row's place, or
    /// joined past the sorted rows. O(1).
    /// </summary>
    public int Disturbance(Archetype table) => _moved + table.Count - SortedRows;

    /// <summary>A pair pass paid <paramref name="excess"/> pairs for this table's disturbed rows, <paramref name="perRow"/> per row.</summary>
    public void Paid(double excess, double perRow)
    {
        _excess += excess;
        _perRowNow += perRow;
    }

    /// <summary>
    /// Whether sorting <paramref name="table"/> now, as an update starts, costs less than its disturbed rows: what pair
    /// passes paid for them since the sort and what the passes of an update would pay for those there now, at what the
    /// last update's passes paid per row (ski rental: never more than twice the better of sorting at once and never
    /// sorting until the cadence's sort). A table no pair pass pays for is never sorted early. O(1).
    /// </summary>
    public bool Disturbed(Archetype table)
    {
        if (_perRowNow > 0) _perRow = _perRowNow; // an update without a pass over the table keeps the last one's
        _perRowNow = 0;
        return _perRow > 0 && _excess + _perRow * Disturbance(table) >= SortCost * table.Count;
    }

    protected void Sorted(int rows)
    {
        _moved = 0;
        _excess = 0;
        Sorts++;
        SortedRows = rows;
        Stale = false;
        _changes++;
    }
}

/// <summary>The order of a table by <typeparamref name="T"/>, its key and point read by <typeparamref name="TOrder"/>.</summary>
internal sealed class RowOrder<T, TOrder>(int axes, float cell, int interval, float margin, int clusterSize)
    : RowOrder(ComponentType<T>.Bit, axes, cell, interval, margin, clusterSize) where T : struct, IComponent where TOrder : struct, IRowOrder<T>
{
    public override bool Sort(Archetype table, NativeArray<EntityMeta> meta, ColumnSpares spares)
    {
        int column = table.ColumnIndex(Bit);
        bool moved = TOrder.KeyBytes <= 4 ? Order<uint>(table, column, meta, spares) : Order<ulong>(table, column, meta, spares);
        Draw(table, column);
        Sorted(table.Count);
        return moved;
    }

    /// <summary>
    /// The keys as <typeparamref name="TBits"/> (an unsigned integer as wide as the key or wider), their byte histograms
    /// in the same pass, then one stable scatter per key byte whose values differ (a byte every row shares is skipped:
    /// a spatial key of a small map sorts in its low bytes only), ping-ponging between two buffers of the world's scratch
    /// (<see cref="ColumnSpares.Scratch{T}"/>).
    /// </summary>
    private unsafe bool Order<TBits>(Archetype table, int column, NativeArray<EntityMeta> meta, ColumnSpares spares)
        where TBits : unmanaged, IBinaryInteger<TBits>, IUnsignedNumber<TBits>
    {
        int n = table.Count, bytes = Math.Clamp(TOrder.KeyBytes, 1, Unsafe.SizeOf<TBits>());
        float cell = Cell;
        if (n < 2) return false;
        int role = Unsafe.SizeOf<TBits>() == 4 ? ColumnSpares.Keys32 : ColumnSpares.Keys64; // then its other buffer
        // The scratch is at least n long (ColumnSpares.Scratch) and the presence bits cover the table's rows: the loops
        // index plain pointers held in locals, no range check and no reload of a block's address per row.
        TBits* keys = spares.Scratch<TBits>(role, n).Data;
        int* rows = spares.Scratch<int>(ColumnSpares.Rows, n).Data;
        Span<int> counts = stackalloc int[bytes * 256];
        counts.Clear();
        ref T row0 = ref table.Data<T>(column);
        ulong* present = table.Bits(column).Data; // null: every row has it
        TBits previous = TBits.Zero;
        bool sorted = true;
        for (int i = 0; i < n; i++)
        {
            // A row lacking the component (removed or disabled since it joined) sorts last: no box holds it.
            TBits key = present == null || (present[i >> 6] >> i & 1) != 0 // shift is mod 64
                ? TBits.CreateTruncating(TOrder.Key(in Unsafe.Add(ref row0, i), cell))
                : TBits.AllBitsSet;
            keys[i] = key;
            rows[i] = i;
            sorted &= key >= previous;
            previous = key;
            for (int b = 0; b < bytes; b++) counts[(b << 8) + (int.CreateTruncating(key >> (b << 3)) & 0xFF)]++;
        }

        if (sorted) return false;
        TBits* fromKeys = keys, toKeys = spares.Scratch<TBits>(role + 1, n).Data;
        int* fromRows = rows, toRows = spares.Scratch<int>(ColumnSpares.OtherRows, n).Data;
        for (int b = 0; b < bytes; b++)
        {
            var count = counts.Slice(b << 8, 256);
            int shift = b << 3;
            if (count[int.CreateTruncating(fromKeys[0] >> shift) & 0xFF] == n) continue; // every row has this byte
            for (int v = 0, sum = 0; v < 256; v++)
            {
                int c = count[v];
                count[v] = sum;
                sum += c;
            }

            for (int i = 0; i < n; i++)
            {
                TBits key = fromKeys[i];
                int at = count[int.CreateTruncating(key >> shift) & 0xFF]++;
                toKeys[at] = key;
                toRows[at] = fromRows[i];
            }

            TBits* keysWritten = toKeys;
            toKeys = fromKeys;
            fromKeys = keysWritten;
            int* rowsWritten = toRows;
            toRows = fromRows;
            fromRows = rowsWritten;
        }

        table.Permute(new ReadOnlySpan<int>(fromRows, n), meta, spares);
        return true;
    }

    /// <summary>The box of every cluster over the points of its rows that have the component, widened by the margin.</summary>
    private unsafe void Draw(Archetype table, int column)
    {
        int n = table.Count, clusters = (n + ClusterSize - 1) / ClusterSize;
        Reserve(clusters);
        if (Axes == 0) return;
        ref T row0 = ref table.Data<T>(column);
        ulong* present = table.Bits(column).Data; // null: every row has it (a pointer in a local: no reload per row)
        int capacity = BoxCapacity;
        ref float boxes = ref MemoryMarshal.GetArrayDataReference(Boxes);
        for (int b = 0; b < clusters; b++)
        {
            var low = new Vector3(float.PositiveInfinity);
            var high = new Vector3(float.NegativeInfinity);
            for (int row = b * ClusterSize, end = Math.Min(row + ClusterSize, n); row < end; row++)
            {
                if (present != null && (present[row >> 6] >> row & 1) == 0) continue;
                var point = TOrder.Point(in Unsafe.Add(ref row0, row));
                low = Vector3.Min(low, point);
                high = Vector3.Max(high, point);
            }

            // An empty cluster (every row lacks the component) keeps an inverted box, which no search overlaps.
            var margin = new Vector3(Margin);
            low -= margin;
            high += margin;
            for (int a = 0; a < Axes; a++)
            {
                Unsafe.Add(ref boxes, a * capacity + b) = low[a];
                Unsafe.Add(ref boxes, (Axes + a) * capacity + b) = high[a];
            }
        }
    }

    protected override void Widen(Archetype table, int row)
    {
        int column = table.ColumnIndex(Bit);
        if (Axes == 0 || !table.Has(column, row)) return;
        var p = TOrder.Point(in Unsafe.Add(ref table.Data<T>(column), row));
        int cluster = row / ClusterSize;
        for (int a = 0; a < Axes; a++)
        {
            ref float low = ref Boxes[a * BoxCapacity + cluster];
            ref float high = ref Boxes[(Axes + a) * BoxCapacity + cluster];
            low = MathF.Min(low, p[a] - Margin);
            high = MathF.Max(high, p[a] + Margin);
        }
    }
}

/// <summary>
/// A key's bits as an unsigned integer that orders like the key: unsigned types as they are, signed ones with the sign
/// bit flipped, floats with the sign bit flipped (positive) or every bit flipped (negative), enums as their underlying
/// type. The type code is a static readonly field, so Tier1 code keeps one branch per key type.
/// </summary>
internal static class OrderBits<TKey> where TKey : unmanaged
{
    private static readonly TypeCode Code = Type.GetTypeCode(typeof(TKey));

    /// <summary>Whether the key type can order rows (an integer, char, bool, float, double or an enum of them).</summary>
    public static readonly bool Supported = Code is >= TypeCode.Boolean and <= TypeCode.Double && Unsafe.SizeOf<TKey>() <= 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Of(TKey key)
    {
        switch (Code)
        {
            case TypeCode.Boolean or TypeCode.Byte: return Unsafe.As<TKey, byte>(ref key);
            case TypeCode.SByte: return (byte)(Unsafe.As<TKey, byte>(ref key) ^ 0x80);
            case TypeCode.Char or TypeCode.UInt16: return Unsafe.As<TKey, ushort>(ref key);
            case TypeCode.Int16: return (ushort)(Unsafe.As<TKey, ushort>(ref key) ^ 0x8000);
            case TypeCode.UInt32: return Unsafe.As<TKey, uint>(ref key);
            case TypeCode.Int32: return Unsafe.As<TKey, uint>(ref key) ^ 0x8000_0000u;
            case TypeCode.UInt64: return Unsafe.As<TKey, ulong>(ref key);
            case TypeCode.Int64: return Unsafe.As<TKey, ulong>(ref key) ^ 0x8000_0000_0000_0000UL;
            case TypeCode.Single:
            {
                uint bits = Unsafe.As<TKey, uint>(ref key);
                return (bits & 0x8000_0000u) != 0 ? ~bits : bits | 0x8000_0000u;
            }
            default: // Double
            {
                ulong bits = Unsafe.As<TKey, ulong>(ref key);
                return (bits & 0x8000_0000_0000_0000UL) != 0 ? ~bits : bits | 0x8000_0000_0000_0000UL;
            }
        }
    }
}
