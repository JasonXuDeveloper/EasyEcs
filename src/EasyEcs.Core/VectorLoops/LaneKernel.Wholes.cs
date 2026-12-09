using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

// The lane kernel's whole values (docs/plans/designs/lane-kernel.md, "Shape 12"): a component holding one struct of 5
// to 16 lanes (a matrix, eight stats) walked as a flat loop of n lanes per row, beside components of one field per row
// whose value each of the row's n lanes reads: a row's value spread over its lanes. New members beside the others, whose
// signatures stay (shape 5's lesson). Generated code only.

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// The lanes from lane <paramref name="lane"/> of a flat loop of <paramref name="n"/> lanes per row (a power of two),
    /// each the value of its row in a column of one value per row: lane j is <c>at[(lane + j) / n]</c>. Where a vector
    /// holds several rows, their values are loaded once and spread by <paramref name="spread"/>
    /// (<see cref="Spread"/>, a constant the walk reads before its loop: read inside the member, the loop would load it
    /// from memory every vector); where it holds one row or a part of one, the row's value is broadcast.
    /// <paramref name="lane"/> is a multiple of <see cref="Count"/>, and <paramref name="n"/> a constant of the step.
    /// </summary>
    static abstract TSelf LoadRows(ref T at, nint lane, int n, TSelf spread);

    /// <summary>The index vector of <see cref="LoadRows"/> for <paramref name="n"/> lanes per row (lane j: j / n), its bits as lanes of <typeparamref name="T"/>.</summary>
    static abstract TSelf Spread(int n);
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane512<T> LoadRows(ref T at, nint lane, int n, Lane512<T> spread)
    {
        ref T row = ref Unsafe.Add(ref at, (nint)((nuint)lane / (uint)n));
        if (n == 1) return new(Vector512.LoadUnsafe(ref row)); // a lane per row: the rows themselves
        if (n >= Vector512<T>.Count) return new(Vector512.Create(row));
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.IsSupported) // 2, 4 or 8 rows: VPERMD of the rows loaded into the low lanes
        {
            ref int rows = ref Unsafe.As<T, int>(ref row);
            Vector512<int> low = n == 8 ? Vector128.CreateScalar(Unsafe.ReadUnaligned<long>(ref Unsafe.As<int, byte>(ref rows))).AsInt32().ToVector256Unsafe().ToVector512Unsafe()
                : n == 4 ? Vector128.LoadUnsafe(ref rows).ToVector256Unsafe().ToVector512Unsafe()
                : Vector256.ToVector512Unsafe(Vector256.LoadUnsafe(ref rows));
            return new(Avx512F.PermuteVar16x32(low, spread.V.AsInt32()).As<int, T>());
        }
        if (Unsafe.SizeOf<T>() == 8 && Avx512F.IsSupported) // 2 or 4 rows: VPERMQ
        {
            ref long rows = ref Unsafe.As<T, long>(ref row);
            Vector512<long> low = n == 4 ? Vector128.LoadUnsafe(ref rows).ToVector256Unsafe().ToVector512Unsafe() : Vector256.ToVector512Unsafe(Vector256.LoadUnsafe(ref rows));
            return new(Avx512F.PermuteVar8x64(low, spread.V.AsInt64()).As<long, T>());
        }
        return new(Spreads.Gather(ref row, n, Vector512<T>.Zero));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane512<T> Spread(int n) => new(Unsafe.SizeOf<T>() == 8
        ? Vector512.ShiftRightLogical(Vector512<long>.Indices, BitOperations.Log2((uint)n)).As<long, T>()
        : Vector512.ShiftRightLogical(Vector512<int>.Indices, BitOperations.Log2((uint)n)).As<int, T>());
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane256<T> LoadRows(ref T at, nint lane, int n, Lane256<T> spread)
    {
        ref T row = ref Unsafe.Add(ref at, (nint)((nuint)lane / (uint)n));
        if (n == 1) return new(Vector256.LoadUnsafe(ref row)); // a lane per row: the rows themselves
        if (n >= Vector256<T>.Count) return new(Vector256.Create(row));
        if (Unsafe.SizeOf<T>() == 4 && Avx2.IsSupported) // 2 or 4 rows: VPERMD
        {
            ref int rows = ref Unsafe.As<T, int>(ref row);
            var low = n == 4 ? Vector128.CreateScalar(Unsafe.ReadUnaligned<long>(ref Unsafe.As<int, byte>(ref rows))).AsInt32().ToVector256Unsafe()
                : Vector128.LoadUnsafe(ref rows).ToVector256Unsafe();
            return new(Avx2.PermuteVar8x32(low, spread.V.AsInt32()).As<int, T>());
        }
        if (Unsafe.SizeOf<T>() == 8 && Avx2.IsSupported) // 2 rows: VPERMQ by a constant
            return new(Avx2.Permute4x64(Vector128.LoadUnsafe(ref Unsafe.As<T, long>(ref row)).ToVector256Unsafe(), 0b01_01_00_00).As<long, T>());
        return new(Spreads.Gather(ref row, n, Vector256<T>.Zero));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane256<T> Spread(int n) => new(Unsafe.SizeOf<T>() == 8
        ? Vector256.ShiftRightLogical(Vector256<long>.Indices, BitOperations.Log2((uint)n)).As<long, T>()
        : Vector256.ShiftRightLogical(Vector256<int>.Indices, BitOperations.Log2((uint)n)).As<int, T>());
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane128<T> LoadRows(ref T at, nint lane, int n, Lane128<T> spread)
    {
        ref T row = ref Unsafe.Add(ref at, (nint)((nuint)lane / (uint)n));
        if (n == 1) return new(Vector128.LoadUnsafe(ref row)); // a lane per row: the rows themselves
        if (n >= Vector128<T>.Count) return new(Vector128.Create(row));
        if (Unsafe.SizeOf<T>() == 4) // 2 rows (n is 2): PSHUFD / ZIP1 of the two values loaded as one 8-byte lane
        {
            var low = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<long>(ref Unsafe.As<T, byte>(ref row))).AsInt32();
            return new(Vector128.Shuffle(low, Vector128.Create(0, 0, 1, 1)).As<int, T>());
        }
        return new(Spreads.Gather(ref row, n, Vector128<T>.Zero));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane128<T> Spread(int n) => default; // its two forms take no index vector
#pragma warning restore CS1591
}

/// <summary>The lanes of rows spread element by element, where no permute of the width serves the lane size.</summary>
internal static class Spreads
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Vector512<T> Gather<T>(ref T row, int n, Vector512<T> into)
    {
        for (int j = 0; j < Vector512<T>.Count; j++) into = into.WithElement(j, Unsafe.Add(ref row, j / n));
        return into;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Vector256<T> Gather<T>(ref T row, int n, Vector256<T> into)
    {
        for (int j = 0; j < Vector256<T>.Count; j++) into = into.WithElement(j, Unsafe.Add(ref row, j / n));
        return into;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Vector128<T> Gather<T>(ref T row, int n, Vector128<T> into)
    {
        for (int j = 0; j < Vector128<T>.Count; j++) into = into.WithElement(j, Unsafe.Add(ref row, j / n));
        return into;
    }
}

public static partial class Interleaved
{
    /// <summary>
    /// The lanes from lane <paramref name="lane"/> of a flat loop of <paramref name="n"/> lanes per row, each its row's
    /// value in a column of one value per row (<see cref="ILane{TSelf,T}.LoadRows"/>): the emitted Vector&lt;T&gt; loop's.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<T> Rows<T>(ref T at, nint lane, int n) where T : unmanaged =>
        Vector<T>.Count == Vector512<T>.Count ? RowsIn512(ref at, lane, n).AsVector()
        : Vector<T>.Count == Vector256<T>.Count ? Lane256<T>.LoadRows(ref at, lane, n, Lane256<T>.Spread(n)).V.AsVector()
        : Lane128<T>.LoadRows(ref at, lane, n, default).V.AsVector();

    /// <summary><see cref="Rows{T}"/> of the emitted Vector512 loop.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> RowsIn512<T>(ref T at, nint lane, int n) where T : unmanaged =>
        Lane512<T>.LoadRows(ref at, lane, n, Lane512<T>.Spread(n)).V;
}
