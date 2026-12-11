using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

// A kept row's fold (docs/plans/designs/lane-kernel.md, "Shape 23"): the best key of a [MinBy] / [MaxBy] reduction's
// lanes and its row, read from the vectors in a tree of halves instead of lane by lane. A lane read at a variable index
// stored the whole vector to the stack for each lane (two or three 64-byte stores a lane at 512 bits). Generated code only.

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// The kept row of a reduction's lanes (<see cref="LaneKernel.KeptRow{T}(Vector128{T}, Vector128{int}, bool, out T)"/>):
    /// <paramref name="rows"/> are the int rows' bits in these lanes.
    /// </summary>
    static abstract int KeptRow(TSelf keys, TSelf rows, bool lowest, out T key);
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane512<T> keys, Lane512<T> rows, bool lowest, out T key) => LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), lowest, out key);
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane256<T> keys, Lane256<T> rows, bool lowest, out T key) => LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), lowest, out key);
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane128<T> keys, Lane128<T> rows, bool lowest, out T key) => LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), lowest, out key);
#pragma warning restore CS1591
}

public static partial class LaneKernel
{
    /// <summary>
    /// The row of a kept row's lanes with the best key (the lowest when <paramref name="lowest"/>, else the highest), a tie
    /// to the lower row; -1 when no lane holds a row. <paramref name="key"/> is that lane's key, its bits as they are.
    /// Each lane holds the best key of its rows and that row, or the reduction's identity and -1: a lane takes a row only
    /// on a key strictly better than the identity, so a lane holding a row never ties one holding none, and the rows'
    /// signed order decides every tie that matters. The halves are compared pairwise down to one lane (512 -> 256 ->
    /// 128 -> two shuffles), which picks the lane the scalar fold over the lanes picks (best key, then lowest row): no
    /// key is NaN (a NaN never compares better), and +0 / -0 tie, the lower row's bits kept.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector512<T> keys, Vector512<int> rows, bool lowest, out T key)
    {
        var (k, r) = Kept(keys.GetLower(), rows.GetLower(), keys.GetUpper(), rows.GetUpper(), lowest);
        return KeptRow(k, r, lowest, out key);
    }

    /// <inheritdoc cref="KeptRow{T}(Vector512{T}, Vector512{int}, bool, out T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector256<T> keys, Vector256<int> rows, bool lowest, out T key)
    {
        var (k, r) = Kept(keys.GetLower(), rows.GetLower(), keys.GetUpper(), rows.GetUpper(), lowest);
        return KeptRow(k, r, lowest, out key);
    }

    /// <inheritdoc cref="KeptRow{T}(Vector512{T}, Vector512{int}, bool, out T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector128<T> keys, Vector128<int> rows, bool lowest, out T key)
    {
        // lanes 2, 3 against 0, 1, then 1 against 0 (a pshufd each, on 4-byte lanes)
        var (k, r) = Kept(keys, rows, Vector128.Shuffle(keys.As<T, int>(), Vector128.Create(2, 3, 0, 1)).As<int, T>(),
            Vector128.Shuffle(rows, Vector128.Create(2, 3, 0, 1)), lowest);
        (k, r) = Kept(k, r, Vector128.Shuffle(k.As<T, int>(), Vector128.Create(1, 0, 3, 2)).As<int, T>(), Vector128.Shuffle(r, Vector128.Create(1, 0, 3, 2)), lowest);
        key = k.ToScalar();
        return r.ToScalar();
    }

    /// <inheritdoc cref="KeptRow{T}(Vector512{T}, Vector512{int}, bool, out T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector<T> keys, Vector<int> rows, bool lowest, out T key) =>
        Vector<byte>.Count == 64 ? KeptRow(keys.AsVector512(), rows.AsVector512(), lowest, out key)
        : Vector<byte>.Count == 32 ? KeptRow(keys.AsVector256(), rows.AsVector256(), lowest, out key)
        : KeptRow(keys.AsVector128(), rows.AsVector128(), lowest, out key);

    // the better of two lanes, lane by lane: b's on a strictly better key, or an equal key and a lower row
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector256<T>, Vector256<int>) Kept<T>(Vector256<T> ka, Vector256<int> ra, Vector256<T> kb, Vector256<int> rb, bool lowest)
    {
        var take = (lowest ? Vector256.LessThan(kb, ka) : Vector256.GreaterThan(kb, ka)).As<T, int>()
            | Vector256.Equals(kb, ka).As<T, int>() & Vector256.LessThan(rb, ra);
        return (Vector256.ConditionalSelect(take.As<int, T>(), kb, ka), Vector256.ConditionalSelect(take, rb, ra));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<T>, Vector128<int>) Kept<T>(Vector128<T> ka, Vector128<int> ra, Vector128<T> kb, Vector128<int> rb, bool lowest)
    {
        var take = (lowest ? Vector128.LessThan(kb, ka) : Vector128.GreaterThan(kb, ka)).As<T, int>()
            | Vector128.Equals(kb, ka).As<T, int>() & Vector128.LessThan(rb, ra);
        return (Vector128.ConditionalSelect(take.As<int, T>(), kb, ka), Vector128.ConditionalSelect(take, rb, ra));
    }
}
