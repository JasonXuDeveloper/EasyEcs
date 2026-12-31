using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

/// <summary>
/// The records of a vector's passing rows written side by side, in row order: a vector per lane of the record (its
/// fields, those of nested structs included), each compacted by the rows' mask, then interleaved into whole records. No
/// branch and no loop depends on the mask, so a mask of mixed bits mispredicts nothing; the price is that a write
/// covers a whole vector of records and one more (<see cref="Slack"/>), of which the caller keeps the first
/// <c>PopCount</c>. The lanes are ints or longs: the bits of whatever 4- or 8-byte type a field has. Generated code
/// reads the rows' own ids as lanes here (<see cref="Ids{TVector}(in EntitySpan, nint, out TVector, out TVector)"/>).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RecordLanes
{
    /// <summary>The most lanes a record has here: <see cref="Interleaved"/> interleaves up to four.</summary>
    internal const int MaxFields = 4;

    /// <summary>The records a write may cover beyond a vector's: three lanes at 128 bits store a fourth past the last record.</summary>
    internal const int Slack = 1;

    /// <summary>
    /// The ids of the rows <paramref name="row"/> on as two vectors of 4-byte lanes, in <see cref="EntityId"/>'s memory order.
    /// Rows past the run's end read as 0. O(1).
    /// </summary>
    /// <typeparam name="TVector"><c>Vector512&lt;int&gt;</c> or <c>Vector&lt;int&gt;</c>.</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Ids<TVector>(in EntitySpan entities, nint row, out TVector version, out TVector index)
    {
        if (typeof(TVector) == typeof(Vector512<int>) || typeof(TVector) == typeof(Vector<int>) && Vector<int>.Count == 16)
        {
            Interleaved.Load2(ref Ints(ref RandomLanes.Ids(entities, row, 16, out var copy)), 0, out Vector512<int> a, out Vector512<int> b);
            (version, index) = (Unsafe.BitCast<Vector512<int>, TVector>(a), Unsafe.BitCast<Vector512<int>, TVector>(b));
        }
        else if (typeof(TVector) == typeof(Vector<int>) && Vector<int>.Count == 8)
        {
            Interleaved.Load2(ref Ints(ref RandomLanes.Ids(entities, row, 8, out var copy)), 0, out Vector<int> a, out Vector<int> b);
            (version, index) = (Unsafe.BitCast<Vector<int>, TVector>(a), Unsafe.BitCast<Vector<int>, TVector>(b));
        }
        else if (typeof(TVector) == typeof(Vector<int>))
        {
            ref int ids = ref Ints(ref RandomLanes.Ids(entities, row, 4, out var copy));
            var (low, high) = (Vector128.LoadUnsafe(ref ids), Vector128.LoadUnsafe(ref ids, 4));
            Vector128<int> a, b;
            if (Sse2.IsSupported)
            {
                a = Sse.Shuffle(low.AsSingle(), high.AsSingle(), 0b10_00_10_00).AsInt32();
                b = Sse.Shuffle(low.AsSingle(), high.AsSingle(), 0b11_01_11_01).AsInt32();
            }
            else if (AdvSimd.Arm64.IsSupported) (a, b) = (AdvSimd.Arm64.UnzipEven(low, high), AdvSimd.Arm64.UnzipOdd(low, high));
            else (a, b) = (Vector128.Create(low[0], low[2], high[0], high[2]), Vector128.Create(low[1], low[3], high[1], high[3]));
            (version, index) = (Unsafe.BitCast<Vector128<int>, TVector>(a), Unsafe.BitCast<Vector128<int>, TVector>(b));
        }
        else throw new NotSupportedException();
    }

    /// <summary>The ids of the rows <paramref name="row"/> on as 8-byte lanes. Rows past the run's end read as 0. O(1).</summary>
    /// <typeparam name="TVector"><c>Vector512&lt;long&gt;</c> or <c>Vector&lt;long&gt;</c>.</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TVector Ids<TVector>(in EntitySpan entities, nint row)
    {
        if (typeof(TVector) == typeof(Vector512<long>))
            return Unsafe.BitCast<Vector512<ulong>, TVector>(Vector512.LoadUnsafe(ref RandomLanes.Ids(entities, row, 8, out var copy)));
        if (typeof(TVector) == typeof(Vector<long>))
            return Unsafe.BitCast<Vector<ulong>, TVector>(Vector.LoadUnsafe(ref RandomLanes.Ids(entities, row, Vector<long>.Count, out var copy)));
        throw new NotSupportedException();
    }

    private static ref int Ints(ref ulong lanes) => ref Unsafe.As<ulong, int>(ref lanes);

    /// <summary>Write the records of <paramref name="rows"/>'s set lanes to <paramref name="into"/>; returns how many.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Write<TLane>(int fields, Vector512<TLane> f0, Vector512<TLane> f1, Vector512<TLane> f2, Vector512<TLane> f3,
        Vector512<TLane> rows, ref TLane into) where TLane : unmanaged
    {
        f0 = Front(f0, rows);
        if (fields > 1) f1 = Front(f1, rows);
        if (fields > 2) f2 = Front(f2, rows);
        if (fields > 3) f3 = Front(f3, rows);
        switch (fields)
        {
            case 1: f0.StoreUnsafe(ref into); break;
            case 2: Interleaved.Store2(f0, f1, ref into, 0); break;
            case 3: Interleaved.Store3(f0, f1, f2, ref into, 0); break;
            default: Interleaved.Store4(f0, f1, f2, f3, ref into, 0); break;
        }
        return BitOperations.PopCount(rows.ExtractMostSignificantBits());
    }

    /// <inheritdoc cref="Write{TLane}(int, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, ref TLane)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Write<TLane>(int fields, Vector<TLane> f0, Vector<TLane> f1, Vector<TLane> f2, Vector<TLane> f3,
        Vector<TLane> rows, ref TLane into) where TLane : unmanaged
    {
        if (Vector<byte>.Count == 64)
            return Write(fields, f0.AsVector512(), f1.AsVector512(), f2.AsVector512(), f3.AsVector512(), rows.AsVector512(), ref into);
        if (Vector<byte>.Count == 32 && Avx2.IsSupported)
            return Write(fields, f0.AsVector256(), f1.AsVector256(), f2.AsVector256(), f3.AsVector256(), rows.AsVector256(), ref into);
        if (Unsafe.SizeOf<TLane>() == 4 && Lanes.Shuffles)
            return Write(fields, f0.AsVector128().AsInt32(), f1.AsVector128().AsInt32(), f2.AsVector128().AsInt32(), f3.AsVector128().AsInt32(),
                rows.AsVector128().AsInt32(), ref Unsafe.As<TLane, int>(ref into));
        if (Vector<TLane>.Count == 2)
        {
            // Two rows: the first record, and the second behind it or, when only the second passes, over it.
            uint mask = rows.AsVector128().ExtractMostSignificantBits();
            Record(fields, f0, f1, f2, f3, 0, ref into);
            Record(fields, f0, f1, f2, f3, 1, ref Unsafe.Add(ref into, (nint)(mask & 1) * fields));
            return BitOperations.PopCount(mask);
        }
        return Each(fields, f0, f1, f2, f3, rows, ref into);
    }

    // Row j's record.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Record<TLane>(int fields, Vector<TLane> f0, Vector<TLane> f1, Vector<TLane> f2, Vector<TLane> f3, int j, ref TLane into) where TLane : unmanaged
    {
        into = f0[j];
        if (fields > 1) Unsafe.Add(ref into, 1) = f1[j];
        if (fields > 2) Unsafe.Add(ref into, 2) = f2[j];
        if (fields > 3) Unsafe.Add(ref into, 3) = f3[j];
    }

    // AVX2: one permutation of 32-bit lanes chosen by the mask, for every field.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Write<TLane>(int fields, Vector256<TLane> f0, Vector256<TLane> f1, Vector256<TLane> f2, Vector256<TLane> f3,
        Vector256<TLane> rows, ref TLane into) where TLane : unmanaged
    {
        uint mask = rows.ExtractMostSignificantBits();
        var order = Lanes.FrontOrder(Unsafe.SizeOf<TLane>() == 8, mask);
        f0 = Front(f0, order);
        if (fields > 1) f1 = Front(f1, order);
        if (fields > 2) f2 = Front(f2, order);
        if (fields > 3) f3 = Front(f3, order);
        switch (fields)
        {
            case 1: f0.StoreUnsafe(ref into); break;
            case 2: Interleaved.Store2(f0, f1, ref into, 0); break;
            case 3: Interleaved.Store3(f0, f1, f2, ref into, 0); break;
            default: Interleaved.Store4(f0, f1, f2, f3, ref into, 0); break;
        }
        return BitOperations.PopCount(mask);
    }

    // 128 bits, lanes of 4 bytes: one byte shuffle chosen by the mask, for every field; ARM64 interleaves in the store
    // (ST2 - ST4), x64 by unpacks: each record of three lanes a vector whose fourth lane the next record overwrites.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Write(int fields, Vector128<int> f0, Vector128<int> f1, Vector128<int> f2, Vector128<int> f3,
        Vector128<int> rows, ref int into)
    {
        uint mask = rows.ExtractMostSignificantBits();
        var order = Lanes.FrontOrder(mask);
        f0 = Lanes.Shuffle(f0.AsByte(), order).AsInt32();
        if (fields > 1) f1 = Lanes.Shuffle(f1.AsByte(), order).AsInt32();
        if (fields > 2) f2 = Lanes.Shuffle(f2.AsByte(), order).AsInt32();
        if (fields > 3) f3 = Lanes.Shuffle(f3.AsByte(), order).AsInt32();
        if (fields == 1) f0.StoreUnsafe(ref into);
        else if (AdvSimd.Arm64.IsSupported)
        {
            // a list's array, which the GC may move: through the forms that pin it
            if (fields == 2) Interleaved.StoreMoving2(f0.AsVector(), f1.AsVector(), ref into, 0);
            else if (fields == 3) Interleaved.StoreMoving3(f0.AsVector(), f1.AsVector(), f2.AsVector(), ref into, 0);
            else Interleaved.StoreMoving4(f0.AsVector(), f1.AsVector(), f2.AsVector(), f3.AsVector(), ref into, 0);
        }
        else
        {
            var (low, high) = (Sse2.UnpackLow(f0, f1), Sse2.UnpackHigh(f0, f1));
            if (fields == 2)
            {
                low.StoreUnsafe(ref into);
                high.StoreUnsafe(ref into, 4);
            }
            else
            {
                if (fields == 3) f3 = f2;
                var (low2, high2) = (Sse2.UnpackLow(f2, f3).AsInt64(), Sse2.UnpackHigh(f2, f3).AsInt64());
                Sse2.UnpackLow(low.AsInt64(), low2).AsInt32().StoreUnsafe(ref into);
                Sse2.UnpackHigh(low.AsInt64(), low2).AsInt32().StoreUnsafe(ref into, (nuint)fields);
                Sse2.UnpackLow(high.AsInt64(), high2).AsInt32().StoreUnsafe(ref into, (nuint)(2 * fields));
                Sse2.UnpackHigh(high.AsInt64(), high2).AsInt32().StoreUnsafe(ref into, (nuint)(3 * fields));
            }
        }
        return BitOperations.PopCount(mask);
    }

    // Vectors with no shuffle to compact them (a machine without SSSE3): each record at the next
    // free place, which advances by its row's bit.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Each<TLane>(int fields, Vector<TLane> f0, Vector<TLane> f1, Vector<TLane> f2, Vector<TLane> f3, Vector<TLane> rows, ref TLane into)
        where TLane : unmanaged
    {
        int n = 0;
        for (int j = 0; j < Vector<TLane>.Count; j++)
        {
            Record(fields, f0, f1, f2, f3, j, ref Unsafe.Add(ref into, n * fields));
            if (!rows[j].Equals(default(TLane))) n++;
        }
        return n;
    }

    // The selected lanes first, in order (VPCOMPRESSD / Q between registers: its store form is microcoded on Zen 4).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<TLane> Front<TLane>(Vector512<TLane> lanes, Vector512<TLane> rows) where TLane : unmanaged =>
        Unsafe.SizeOf<TLane>() == 8
            ? Avx512F.Compress(Vector512<long>.Zero, rows.AsInt64(), lanes.AsInt64()).As<long, TLane>()
            : Avx512F.Compress(Vector512<int>.Zero, rows.AsInt32(), lanes.AsInt32()).As<int, TLane>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<TLane> Front<TLane>(Vector256<TLane> lanes, Vector256<int> order) where TLane : unmanaged =>
        Avx2.PermuteVar8x32(lanes.AsInt32(), order).As<int, TLane>();
}
