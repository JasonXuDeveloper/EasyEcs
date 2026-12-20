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
    /// <paramref name="spread"/> is <see cref="Spread{T}"/> of <paramref name="n"/>, which the loop reads before it: read
    /// here, the JIT loaded the constant from memory every vector (lane-kernel.md, "Shape 33").
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<T> Rows<T>(ref T at, nint lane, int n, Vector<T> spread) where T : unmanaged =>
        Vector<T>.Count == Vector512<T>.Count ? RowsIn512(ref at, lane, n, spread.AsVector512()).AsVector()
        : Vector<T>.Count == Vector256<T>.Count ? Lane256<T>.LoadRows(ref at, lane, n, Unsafe.BitCast<Vector256<T>, Lane256<T>>(spread.AsVector256())).V.AsVector()
        : Lane128<T>.LoadRows(ref at, lane, n, default).V.AsVector();

    /// <summary>The index vector <see cref="Rows{T}"/> takes for <paramref name="n"/> lanes per row (lane j: j / n), at Vector&lt;T&gt;'s width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<T> Spread<T>(int n) where T : unmanaged =>
        Vector<T>.Count == Vector512<T>.Count ? Lane512<T>.Spread(n).V.AsVector()
        : Vector<T>.Count == Vector256<T>.Count ? Lane256<T>.Spread(n).V.AsVector()
        : default; // Lane128's forms take no index vector

    /// <summary><see cref="Rows{T}"/> of the emitted Vector512 loop, <paramref name="spread"/> <see cref="SpreadIn512{T}"/> of <paramref name="n"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> RowsIn512<T>(ref T at, nint lane, int n, Vector512<T> spread) where T : unmanaged =>
        Lane512<T>.LoadRows(ref at, lane, n, Unsafe.BitCast<Vector512<T>, Lane512<T>>(spread)).V;

    /// <summary>The index vector <see cref="RowsIn512{T}"/> takes for <paramref name="n"/> lanes per row (lane j: j / n).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> SpreadIn512<T>(int n) where T : unmanaged => Lane512<T>.Spread(n).V;

    /// <summary>
    /// The lane mask of a masked word's rows from lane <paramref name="lane"/> of a flat loop of <paramref name="n"/> lanes
    /// per row (2, 4 or 8: a Vector512 of 4-byte lanes holding several rows): all bits set in lane j when row
    /// <c>(lane + j) / n</c> passes, that is bit <c>(lane + j) / n</c> of <paramref name="rows"/>. The emitted loop over a
    /// masked word of whole values (lane-kernel.md, "Shape 30"); where a vector holds one row or a part of one, the
    /// loop tests the row's bit instead. <paramref name="bits"/> is <see cref="RowBits32In512"/> of <paramref name="n"/>,
    /// which the loop reads before it (read here, it was a load a vector: the loop's body runs under a skip, and the JIT
    /// hoists nothing out of such a block); <paramref name="lane"/> is a multiple of 16.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<int> RowLanes32In512(ulong rows, nint lane, int n, Vector512<int> bits) =>
        Vector512.Equals(Vector512.Create((int)(rows >> (int)((nuint)lane / (uint)n))) & bits, bits);

    /// <summary>
    /// Stores the lanes of <paramref name="value"/> whose lane of <paramref name="mask"/> has its sign bit set (all bits
    /// set, a comparison's) at <c>at[lane..]</c> and leaves the others in memory as they are: AVX-512's masked store
    /// (<c>vmovdqu32 {k}</c>), which reads nothing and writes no lane outside the mask. The emitted Vector512 loop of a
    /// whole value written under a condition where a vector holds several rows (lane-kernel.md, "Shape 32": Respawn's
    /// 32-byte stats): the select it replaces loaded every row's value and stored every row. A ref, so generated code
    /// needs no unsafe context. <paramref name="at"/> must not move: a column of the world's unmanaged components,
    /// which lives on native blocks or the pinned heap (the address is taken without pinning: a pinned local cost the
    /// loop two stores a vector, its set and its clear). Call it only where <c>Avx512F.IsSupported</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void StoreSelected<T>(Vector512<T> mask, Vector512<T> value, ref T at, nuint lane) where T : unmanaged
    {
        T* p = (T*)Unsafe.AsPointer(ref Unsafe.Add(ref at, lane));
        if (sizeof(T) == 8) Avx512F.MaskStore((long*)p, mask.AsInt64(), value.AsInt64());
        else Avx512F.MaskStore((int*)p, mask.AsInt32(), value.AsInt32());
    }

    /// <summary>The bits <see cref="RowLanes32In512"/> tests: lane j is <c>1 &lt;&lt; (j / n)</c>, for n of 2, 4 or 8.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<int> RowBits32In512(int n) => n switch
    {
        8 => Vector512.Create(1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2, 2, 2),
        4 => Vector512.Create(1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 8, 8, 8, 8),
        _ => Vector512.Create(1, 1, 2, 2, 4, 4, 8, 8, 16, 16, 32, 32, 64, 64, 128, 128),
    };
}
