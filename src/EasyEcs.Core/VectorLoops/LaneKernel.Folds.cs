using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

// A reduction's lanes folded once its loop is done (docs/plans/designs/lane-kernel.md, "Shape 23" and "Shape 24"): a
// [MinBy] / [MaxBy] reduction's best key and its row, and a Min / Max reduction's lowest or highest lane, each by a tree
// of halves (512 -> 256 -> 128 bits, then the lanes moved down within 128 bits) instead of lane by lane. A lane read at a
// variable index stored the whole vector to the stack for each lane (two or three 64-byte stores a lane at 512 bits).
// A product and the bitwise operations take the same tree over their step (ILaneFold), a bool any or all rows set one
// test of its mask lanes (AnyAcross, AllAcross). Which operation folds how is the generator's table (Kernel/ReduceOp.cs).
// Generated code only.

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// The kept row of a reduction's lanes (<see cref="LaneKernel.KeptRow{T}(Vector128{T}, Vector128{int}, bool, out T)"/>):
    /// <paramref name="rows"/> are the int rows' bits in these lanes.
    /// </summary>
    static abstract int KeptRow(TSelf keys, TSelf rows, bool lowest, out T key);

    /// <summary>
    /// The kept row of two sets of a reduction's lanes (a walk's paired loop), the sets combined lane by lane first
    /// (<see cref="LaneKernel.KeptRow{T}(Vector128{T}, Vector128{int}, Vector128{T}, Vector128{int}, bool, out T)"/>).
    /// </summary>
    static abstract int KeptRow(TSelf keys, TSelf rows, TSelf keys2, TSelf rows2, bool lowest, out T key);

    /// <summary>The lowest of the lanes, as <c>Min</c> folds them (<see cref="LaneKernel.MinAcross{T}(Vector128{T})"/>).</summary>
    static abstract T MinAcross(TSelf a);

    /// <summary>The highest of the lanes, as <c>Max</c> folds them (<see cref="LaneKernel.MaxAcross{T}(Vector128{T})"/>).</summary>
    static abstract T MaxAcross(TSelf a);

    /// <summary>The lanes folded by <typeparamref name="F"/> (<see cref="LaneKernel.Across{T, F}(Vector128{T})"/>).</summary>
    static abstract T Across<F>(TSelf a) where F : struct, ILaneFold;

    /// <summary>Whether some lane of a mask is set (<see cref="LaneKernel.AnyAcross{T}(Vector128{T})"/>).</summary>
    static abstract bool AnyAcross(TSelf mask);

    /// <summary>Whether every lane of a mask is set (<see cref="LaneKernel.AllAcross{T}(Vector128{T})"/>).</summary>
    static abstract bool AllAcross(TSelf mask);
}

/// <summary>
/// An operation that folds two lanes into one, whatever their order: the step of <see cref="LaneKernel.Across{T, F}(Vector512{T})"/>'s
/// tree. An operation of the generator's table without a member of its own is one struct here.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneFold
{
#pragma warning disable CS1591 // the operation, lane by lane
    static abstract Vector256<T> Of<T>(Vector256<T> a, Vector256<T> b);
    static abstract Vector128<T> Of<T>(Vector128<T> a, Vector128<T> b);
#pragma warning restore CS1591
}

/// <summary>A product (integers wrap).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct ProductFold : ILaneFold
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector256<T> Of<T>(Vector256<T> a, Vector256<T> b) => a * b;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector128<T> Of<T>(Vector128<T> a, Vector128<T> b) => a * b;
#pragma warning restore CS1591
}

/// <summary>The bits every lane sets.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct AndFold : ILaneFold
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector256<T> Of<T>(Vector256<T> a, Vector256<T> b) => a & b;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector128<T> Of<T>(Vector128<T> a, Vector128<T> b) => a & b;
#pragma warning restore CS1591
}

/// <summary>The bits some lane sets.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct OrFold : ILaneFold
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector256<T> Of<T>(Vector256<T> a, Vector256<T> b) => a | b;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector128<T> Of<T>(Vector128<T> a, Vector128<T> b) => a | b;
#pragma warning restore CS1591
}

/// <summary>The bits an odd number of lanes sets.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct XorFold : ILaneFold
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector256<T> Of<T>(Vector256<T> a, Vector256<T> b) => a ^ b;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector128<T> Of<T>(Vector128<T> a, Vector128<T> b) => a ^ b;
#pragma warning restore CS1591
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane512<T> keys, Lane512<T> rows, bool lowest, out T key) => LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), lowest, out key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane512<T> keys, Lane512<T> rows, Lane512<T> keys2, Lane512<T> rows2, bool lowest, out T key) =>
        LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), keys2.V, rows2.V.As<T, int>(), lowest, out key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T MinAcross(Lane512<T> a) => LaneKernel.MinAcross(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T MaxAcross(Lane512<T> a) => LaneKernel.MaxAcross(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Across<F>(Lane512<T> a) where F : struct, ILaneFold => LaneKernel.Across<T, F>(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyAcross(Lane512<T> mask) => LaneKernel.AnyAcross(mask.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllAcross(Lane512<T> mask) => LaneKernel.AllAcross(mask.V);
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane256<T> keys, Lane256<T> rows, bool lowest, out T key) => LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), lowest, out key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane256<T> keys, Lane256<T> rows, Lane256<T> keys2, Lane256<T> rows2, bool lowest, out T key) =>
        LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), keys2.V, rows2.V.As<T, int>(), lowest, out key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T MinAcross(Lane256<T> a) => LaneKernel.MinAcross(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T MaxAcross(Lane256<T> a) => LaneKernel.MaxAcross(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Across<F>(Lane256<T> a) where F : struct, ILaneFold => LaneKernel.Across<T, F>(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyAcross(Lane256<T> mask) => LaneKernel.AnyAcross(mask.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllAcross(Lane256<T> mask) => LaneKernel.AllAcross(mask.V);
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane128<T> keys, Lane128<T> rows, bool lowest, out T key) => LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), lowest, out key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow(Lane128<T> keys, Lane128<T> rows, Lane128<T> keys2, Lane128<T> rows2, bool lowest, out T key) =>
        LaneKernel.KeptRow(keys.V, rows.V.As<T, int>(), keys2.V, rows2.V.As<T, int>(), lowest, out key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T MinAcross(Lane128<T> a) => LaneKernel.MinAcross(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T MaxAcross(Lane128<T> a) => LaneKernel.MaxAcross(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Across<F>(Lane128<T> a) where F : struct, ILaneFold => LaneKernel.Across<T, F>(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyAcross(Lane128<T> mask) => LaneKernel.AnyAcross(mask.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllAcross(Lane128<T> mask) => LaneKernel.AllAcross(mask.V);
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
    /// 128 -> two moves within 128 bits), which picks the lane the scalar fold over the lanes picks (best key, then
    /// lowest row): no key is NaN (a NaN never compares better), and +0 / -0 tie, the lower row's bits kept.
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
        // lanes 2, 3 against 0, 1, then 1 against 0 (4-byte lanes: a pshufd, then a psrlq)
        var (k, r) = Kept(keys, rows, Down(keys, 8), Down(rows, 8), lowest);
        (k, r) = Kept(k, r, Down(k, 4), Down(r, 4), lowest);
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

    /// <summary>
    /// The kept row of two sets of a kept row's lanes (a walk's paired loop: each set walked its own rows), the sets
    /// combined lane by lane by the same step as the halves, then folded (<see cref="KeptRow{T}(Vector512{T}, Vector512{int}, bool, out T)"/>):
    /// the better key, a tie to the lower row, whichever set holds it. The step's own selects took the earlier set's lane
    /// on a tie; the row decides the same, and as the tree's step the sets' combine takes no blend of its own (under
    /// SSE4.1 a blend's mask is XMM0, which the walk's loop then kept free by storing a running row to the stack).
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector512<T> keys, Vector512<int> rows, Vector512<T> keys2, Vector512<int> rows2, bool lowest, out T key)
    {
        var (kl, rl) = Kept(keys.GetLower(), rows.GetLower(), keys2.GetLower(), rows2.GetLower(), lowest);
        var (ku, ru) = Kept(keys.GetUpper(), rows.GetUpper(), keys2.GetUpper(), rows2.GetUpper(), lowest);
        return KeptRow(kl, rl, ku, ru, lowest, out key);
    }

    /// <inheritdoc cref="KeptRow{T}(Vector512{T}, Vector512{int}, Vector512{T}, Vector512{int}, bool, out T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector256<T> keys, Vector256<int> rows, Vector256<T> keys2, Vector256<int> rows2, bool lowest, out T key)
    {
        var (k, r) = Kept(keys, rows, keys2, rows2, lowest);
        return KeptRow(k, r, lowest, out key);
    }

    /// <inheritdoc cref="KeptRow{T}(Vector512{T}, Vector512{int}, Vector512{T}, Vector512{int}, bool, out T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int KeptRow<T>(Vector128<T> keys, Vector128<int> rows, Vector128<T> keys2, Vector128<int> rows2, bool lowest, out T key)
    {
        var (k, r) = Kept(keys, rows, keys2, rows2, lowest);
        return KeptRow(k, r, lowest, out key);
    }

    /// <summary>
    /// The lowest lane, as <c>Min</c> folds lanes (Vector128.Min: of floats IEEE 754's minimum, NaN and -0 kept as
    /// Math.Min keeps them, so any order gives the lane-by-lane fold's value), by a tree of halves.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MinAcross<T>(Vector512<T> a) => MinAcross(Vector256.Min(a.GetLower(), a.GetUpper()));

    /// <inheritdoc cref="MinAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MinAcross<T>(Vector256<T> a) => MinAcross(Vector128.Min(a.GetLower(), a.GetUpper()));

    // Within 128 bits each step is written out rather than through Down and a select of Min or Max: every inlined
    // helper takes JIT locals for its arguments and result, and a job of many folds (a cell pass's result per tile and
    // width) reached the JIT's 512 locals with them, leaving its loop's own calls (Vector128.Count) not inlined
    // (lane-kernel.md, "Shape 24"). The halves are swapped (a pshufd), then each 8-byte lane shifted (a psrlq), as many
    // times as the lanes' size leaves (constants the JIT folds by T); lane 0 holds the result.
    /// <inheritdoc cref="MinAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MinAcross<T>(Vector128<T> a)
    {
        a = Vector128.Min(a, Vector128.Shuffle(a.AsInt64(), Vector128.Create(1L, 0L)).As<long, T>());
        if (Unsafe.SizeOf<T>() <= 4) a = Vector128.Min(a, Vector128.ShiftRightLogical(a.AsUInt64(), 32).As<ulong, T>());
        if (Unsafe.SizeOf<T>() <= 2) a = Vector128.Min(a, Vector128.ShiftRightLogical(a.AsUInt64(), 16).As<ulong, T>());
        if (Unsafe.SizeOf<T>() == 1) a = Vector128.Min(a, Vector128.ShiftRightLogical(a.AsUInt64(), 8).As<ulong, T>());
        return a.ToScalar();
    }

    /// <inheritdoc cref="MinAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MinAcross<T>(Vector<T> a) =>
        Vector<byte>.Count == 64 ? MinAcross(a.AsVector512()) : Vector<byte>.Count == 32 ? MinAcross(a.AsVector256()) : MinAcross(a.AsVector128());

    /// <summary>The highest lane, as <c>Max</c> folds lanes (<see cref="MinAcross{T}(Vector512{T})"/>'s counterpart).</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MaxAcross<T>(Vector512<T> a) => MaxAcross(Vector256.Max(a.GetLower(), a.GetUpper()));

    /// <inheritdoc cref="MaxAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MaxAcross<T>(Vector256<T> a) => MaxAcross(Vector128.Max(a.GetLower(), a.GetUpper()));

    /// <inheritdoc cref="MaxAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MaxAcross<T>(Vector128<T> a)
    {
        a = Vector128.Max(a, Vector128.Shuffle(a.AsInt64(), Vector128.Create(1L, 0L)).As<long, T>());
        if (Unsafe.SizeOf<T>() <= 4) a = Vector128.Max(a, Vector128.ShiftRightLogical(a.AsUInt64(), 32).As<ulong, T>());
        if (Unsafe.SizeOf<T>() <= 2) a = Vector128.Max(a, Vector128.ShiftRightLogical(a.AsUInt64(), 16).As<ulong, T>());
        if (Unsafe.SizeOf<T>() == 1) a = Vector128.Max(a, Vector128.ShiftRightLogical(a.AsUInt64(), 8).As<ulong, T>());
        return a.ToScalar();
    }

    /// <inheritdoc cref="MaxAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T MaxAcross<T>(Vector<T> a) =>
        Vector<byte>.Count == 64 ? MaxAcross(a.AsVector512()) : Vector<byte>.Count == 32 ? MaxAcross(a.AsVector256()) : MaxAcross(a.AsVector128());

    /// <summary>
    /// The lanes folded by <typeparamref name="F"/> (a product, a bitwise operation), by <see cref="MinAcross{T}(Vector512{T})"/>'s
    /// tree of halves: any order gives the fold lane by lane (an integer product wraps; one of floats is FloatMode.Fast's).
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Across<T, F>(Vector512<T> a) where F : struct, ILaneFold =>
        typeof(F) == typeof(ProductFold) && Unsafe.SizeOf<T>() == 8 && !IsFloat<T>() ? Times(Across<T, F>(a.GetLower()), Across<T, F>(a.GetUpper()))
        : Across<T, F>(F.Of(a.GetLower(), a.GetUpper()));

    /// <inheritdoc cref="Across{T, F}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Across<T, F>(Vector256<T> a) where F : struct, ILaneFold =>
        typeof(F) == typeof(ProductFold) && Unsafe.SizeOf<T>() == 8 && !IsFloat<T>() ? Times(Across<T, F>(a.GetLower()), Across<T, F>(a.GetUpper()))
        : Across<T, F>(F.Of(a.GetLower(), a.GetUpper()));

    /// <inheritdoc cref="Across{T, F}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Across<T, F>(Vector128<T> a) where F : struct, ILaneFold
    {
        // a vector's product of integers takes 10 cycles (15 of 8-byte ones), a register's 3: the tree's last steps cost a
        // table of ten rows more than its rows one by one
        if (typeof(F) == typeof(ProductFold) && Unsafe.SizeOf<T>() >= 4 && !IsFloat<T>())
        {
            ulong low = a.AsUInt64().ToScalar(), high = a.AsUInt64().GetElement(1);
            if (Unsafe.SizeOf<T>() == 8) return Unsafe.BitCast<ulong, T>(low * high);
            return Unsafe.BitCast<uint, T>((uint)low * (uint)high * ((uint)(low >> 32) * (uint)(high >> 32)));
        }
        a = F.Of(a, Vector128.Shuffle(a.AsInt64(), Vector128.Create(1L, 0L)).As<long, T>());
        if (Unsafe.SizeOf<T>() <= 4) a = F.Of(a, Vector128.ShiftRightLogical(a.AsUInt64(), 32).As<ulong, T>());
        if (Unsafe.SizeOf<T>() <= 2) a = F.Of(a, Vector128.ShiftRightLogical(a.AsUInt64(), 16).As<ulong, T>());
        if (Unsafe.SizeOf<T>() == 1) a = F.Of(a, Vector128.ShiftRightLogical(a.AsUInt64(), 8).As<ulong, T>());
        return a.ToScalar();
    }

    /// <inheritdoc cref="Across{T, F}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Across<T, F>(Vector<T> a) where F : struct, ILaneFold =>
        Vector<byte>.Count == 64 ? Across<T, F>(a.AsVector512()) : Vector<byte>.Count == 32 ? Across<T, F>(a.AsVector256()) : Across<T, F>(a.AsVector128());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFloat<T>() => typeof(T) == typeof(float) || typeof(T) == typeof(double);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T Times<T>(T a, T b) => Unsafe.BitCast<ulong, T>(Unsafe.BitCast<T, ulong>(a) * Unsafe.BitCast<T, ulong>(b));

    /// <summary>Whether some lane of <paramref name="mask"/> is set (each lane all ones or zero).</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AnyAcross<T>(Vector512<T> mask) => mask != Vector512<T>.Zero;

    /// <inheritdoc cref="AnyAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AnyAcross<T>(Vector256<T> mask) => mask != Vector256<T>.Zero;

    /// <inheritdoc cref="AnyAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AnyAcross<T>(Vector128<T> mask) => mask != Vector128<T>.Zero;

    /// <inheritdoc cref="AnyAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AnyAcross<T>(Vector<T> mask) => mask != Vector<T>.Zero;

    /// <summary>Whether every lane of <paramref name="mask"/> is set (each lane all ones or zero).</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AllAcross<T>(Vector512<T> mask) => mask == Vector512<T>.AllBitsSet;

    /// <inheritdoc cref="AllAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AllAcross<T>(Vector256<T> mask) => mask == Vector256<T>.AllBitsSet;

    /// <inheritdoc cref="AllAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AllAcross<T>(Vector128<T> mask) => mask == Vector128<T>.AllBitsSet;

    /// <inheritdoc cref="AllAcross{T}(Vector512{T})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AllAcross<T>(Vector<T> mask) => mask == Vector<T>.AllBitsSet;

    /// <summary>
    /// Whether <paramref name="value"/>, a caller's by <c>ref</c>, lies in the <paramref name="rows"/> rows from
    /// <paramref name="column"/>: a run then runs row by row through the ref itself, as each row may read what the one
    /// before wrote.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Holds<TColumn, T>(ref readonly TColumn column, nint rows, ref readonly T value) =>
        (nuint)Unsafe.ByteOffset(in Unsafe.As<TColumn, byte>(ref Unsafe.AsRef(in column)), in Unsafe.As<T, byte>(ref Unsafe.AsRef(in value))) < (nuint)(rows * Unsafe.SizeOf<TColumn>());

    /// <inheritdoc cref="Holds{TColumn, T}(ref readonly TColumn, nint, ref readonly T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Holds<TItem, T>(ReadOnlySpan<TItem> items, ref readonly T value) => Holds(in MemoryMarshal.GetReference(items), items.Length, in value);

    /// <inheritdoc cref="Holds{TColumn, T}(ref readonly TColumn, nint, ref readonly T)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Holds<TItem, T>(Span<TItem> items, ref readonly T value) => Holds((ReadOnlySpan<TItem>)items, in value);

    // the lanes of a moved down by `bytes` (8: the halves swapped, a pshufd; less: each 8-byte lane shifted, a psrlq):
    // lane 0 then holds what lane bytes / size held, the only lane a fold reads at its end
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<T> Down<T>(Vector128<T> a, int bytes) => bytes == 8
        ? Vector128.Shuffle(a.As<T, long>(), Vector128.Create(1L, 0L)).As<long, T>()
        : Vector128.ShiftRightLogical(a.As<T, ulong>(), bytes * 8).As<ulong, T>();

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
