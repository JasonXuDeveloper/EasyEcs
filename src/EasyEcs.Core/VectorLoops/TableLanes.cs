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
/// A table of up to 16 values read at a lane index in generated vector loops: a uniform <c>[InlineArray]</c> (a
/// singleton's, a value's) indexed by a value of the row, <c>waypoints.Points[goal.Waypoint]</c>. Each field of the
/// elements is one column, loaded once per run into the vectors it fills (<see cref="Load{TVector}"/>); a vector of
/// indexes picks its lanes from them with one permute per vector of the column (<see cref="Pick{TVector}"/>: AVX-512
/// VPERMD over 16, AVX2 VPERMD over 8, a byte shuffle over 4: PSHUFB, NEON TBL). The generator calls them with the vector
/// type of 4-byte int lanes it loops over as <c>TVector</c>, and sends the rows whose index is outside the table to the
/// method (which throws there); a [ForEach] method never calls them.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class TableLanes
{
    /// <summary>The most elements a table read at a lane index holds: one 512-bit vector, two 256-bit, four 128-bit.</summary>
    public const int MaxLength = 16;

    /// <summary>A column of a table: its values in the vectors of 4-byte lanes they fill, the rest zero.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Column<TVector> where TVector : struct
    {
        /// <summary>The vectors of the column, lowest elements first; those past its length are zero.</summary>
        public TVector C0, C1, C2, C3;
    }

    /// <summary>
    /// The column of <paramref name="length"/> values (4-byte bits) at <paramref name="offset"/>, <paramref name="offset"/>
    /// + <paramref name="stride"/>, ... of <paramref name="table"/>: one field of each element of a table of structs. The
    /// generator writes the last three as constants and passes a ref to the first of <paramref name="length"/> x
    /// <paramref name="stride"/> values (an [InlineArray]'s, or those of an array whose length the job has tested), so
    /// nothing is checked here. Every run pays for this, one of a few rows too: what is inlined into the job is a
    /// load or a call per vector, as the JIT leaves a pass that takes in more with calls in its loop.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Column<TVector> Load<TVector>(ref int table, int offset, int stride, int length) where TVector : struct
    {
        int lanes = Unsafe.SizeOf<TVector>() / sizeof(int);
        var column = default(Column<TVector>);
        column.C0 = stride == 1 && length >= lanes ? Unsafe.ReadUnaligned<TVector>(ref Unsafe.As<int, byte>(ref table)) : One<TVector>(ref table, offset, stride, length);
        if (length > lanes) column.C1 = One<TVector>(ref Unsafe.Add(ref table, lanes * stride), offset, stride, length - lanes);
        if (length > 2 * lanes) column.C2 = One<TVector>(ref Unsafe.Add(ref table, 2 * lanes * stride), offset, stride, length - 2 * lanes);
        if (length > 3 * lanes) column.C3 = One<TVector>(ref Unsafe.Add(ref table, 3 * lanes * stride), offset, stride, length - 3 * lanes);
        return column;
    }

    /// <summary>One vector of a column: the next <paramref name="left"/> values, zero past them.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TVector One<TVector>(ref int first, int offset, int stride, int left) where TVector : struct
    {
        int lanes = Unsafe.SizeOf<TVector>() / sizeof(int);
        if (stride <= 2 && left >= lanes) return Whole<TVector>(ref first, offset, stride);
        if (stride <= 2 && left == 8 && lanes == 16) return Unsafe.BitCast<Vector512<int>, TVector>(Whole<Vector256<int>>(ref first, offset, stride).ToVector512());
        if (stride <= 2 && left == 4 && lanes == 8) return Unsafe.BitCast<Vector256<int>, TVector>(Whole<Vector128<int>>(ref first, offset, stride).ToVector256());
        return Gather<TVector>(ref first, offset, stride, left);
    }

    /// <summary>A vector the table fills: the elements themselves, or one half of each pair (a field of two).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TVector Whole<TVector>(ref int first, int offset, int stride) where TVector : struct
    {
        if (stride == 1) return Unsafe.ReadUnaligned<TVector>(ref Unsafe.As<int, byte>(ref first));
        int bits = 32 * offset;
        ref long pairs = ref Unsafe.As<int, long>(ref first);
        if (Unsafe.SizeOf<TVector>() == 64) return Unsafe.BitCast<Vector512<int>, TVector>(Vector512.Narrow(Vector512.LoadUnsafe(ref pairs) >>> bits, Vector512.LoadUnsafe(ref pairs, 8) >>> bits));
        if (Unsafe.SizeOf<TVector>() == 32) return Unsafe.BitCast<Vector256<int>, TVector>(Vector256.Narrow(Vector256.LoadUnsafe(ref pairs) >>> bits, Vector256.LoadUnsafe(ref pairs, 4) >>> bits));
        return Unsafe.BitCast<Vector128<int>, TVector>(Vector128.Narrow(Vector128.LoadUnsafe(ref pairs) >>> bits, Vector128.LoadUnsafe(ref pairs, 2) >>> bits));
    }

    /// <summary>
    /// <see cref="One{TVector}"/> of a field among more than two, or of a table that ends inside the vector: value by value
    /// into registers, as a vector read back from values just stored would wait for those stores.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TVector Gather<TVector>(ref int first, int offset, int stride, int left) where TVector : struct
    {
        first = ref Unsafe.Add(ref first, offset);
        if (Unsafe.SizeOf<TVector>() == 64) return Unsafe.BitCast<Vector512<int>, TVector>(Vector512.Create(Eight(ref first, stride, left), left > 8 ? Eight(ref Unsafe.Add(ref first, 8 * stride), stride, left - 8) : default));
        if (Unsafe.SizeOf<TVector>() == 32) return Unsafe.BitCast<Vector256<int>, TVector>(Eight(ref first, stride, left));
        return Unsafe.BitCast<Vector128<int>, TVector>(Four(ref first, stride, left));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Eight(ref int first, int stride, int left) =>
        Vector256.Create(Four(ref first, stride, left), left > 4 ? Four(ref Unsafe.Add(ref first, 4 * stride), stride, left - 4) : default);

    /// <summary>The next one to four values, zero past them.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Four(ref int first, int stride, int left) => left >= 4
        ? Vector128.Create(first, Unsafe.Add(ref first, stride), Unsafe.Add(ref first, 2 * stride), Unsafe.Add(ref first, 3 * stride))
        : Vector128.Create(first, left > 1 ? Unsafe.Add(ref first, stride) : 0, left > 2 ? Unsafe.Add(ref first, 2 * stride) : 0, 0);

    /// <summary>
    /// The values of <paramref name="column"/> at each lane's <paramref name="index"/> (in [0, <paramref name="length"/>):
    /// the caller sends the other rows to the method). <paramref name="length"/> is the generator's constant, so the
    /// permutes of vectors the table does not reach fold away.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TVector Pick<TVector>(in Column<TVector> column, TVector index, int length) where TVector : struct
    {
        if (typeof(TVector) == typeof(Vector512<int>) || typeof(TVector) == typeof(Vector<int>) && Vector<int>.Count == 16)
            return Unsafe.BitCast<Vector512<int>, TVector>(Pick512(Unsafe.BitCast<TVector, Vector512<int>>(column.C0), Unsafe.BitCast<TVector, Vector512<int>>(index)));
        if (typeof(TVector) == typeof(Vector256<int>) || typeof(TVector) == typeof(Vector<int>) && Vector<int>.Count == 8)
            return Unsafe.BitCast<Vector256<int>, TVector>(Pick256(ref Unsafe.As<Column<TVector>, Column<Vector256<int>>>(ref Unsafe.AsRef(in column)), Unsafe.BitCast<TVector, Vector256<int>>(index), length));
        if (typeof(TVector) == typeof(Vector128<int>) || typeof(TVector) == typeof(Vector<int>) && Vector<int>.Count == 4)
            return Unsafe.BitCast<Vector128<int>, TVector>(Pick128(ref Unsafe.As<Column<TVector>, Column<Vector128<int>>>(ref Unsafe.AsRef(in column)), Unsafe.BitCast<TVector, Vector128<int>>(index), length));
        throw new NotSupportedException();
    }

    /// <summary>16 values in one vector: VPERMD reads the index's low 4 bits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<int> Pick512(Vector512<int> column, Vector512<int> index) =>
        Avx512F.IsSupported ? Avx512F.PermuteVar16x32(column, index) : Vector512.Shuffle(column, index & Vector512.Create(15));

    /// <summary>
    /// Up to 16 values in two vectors: VPERMD reads the index's low 3 bits, so each vector's pick is kept where the index's
    /// fourth bit names that vector.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Pick256(ref Column<Vector256<int>> column, Vector256<int> index, int length)
    {
        if (!Avx2.IsSupported)
        {
            // Shuffle gives 0 for an index outside its vector, so each vector's pick holds only its own elements
            var any = Vector256.Shuffle(column.C0, index);
            return length > 8 ? any | Vector256.Shuffle(column.C1, index - Vector256.Create(8)) : any;
        }
        var low = Avx2.PermuteVar8x32(column.C0, index);
        if (length <= 8) return low;
        var high = Avx2.PermuteVar8x32(column.C1, index);
        return Vector256.ConditionalSelect(Vector256.GreaterThan(index, Vector256.Create(7)), high, low);
    }

    /// <summary>Up to 16 values in four vectors of 4: a shuffle per vector the table reaches, each 0 outside its own elements; on ARM64 one lookup over all of them.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Pick128(ref Column<Vector128<int>> column, Vector128<int> index, int length)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            // TBL reads a table of one to four registers at the bytes of each lane's element: 4 * index, + 1, + 2, + 3
            var at = (index * 0x04040404 + Vector128.Create(0x03020100)).AsByte();
            var (c0, c1) = (column.C0.AsByte(), column.C1.AsByte());
            return (length <= 4 ? AdvSimd.Arm64.VectorTableLookup(c0, at)
                : length <= 8 ? AdvSimd.Arm64.VectorTableLookup((c0, c1), at)
                : length <= 12 ? AdvSimd.Arm64.VectorTableLookup((c0, c1, column.C2.AsByte()), at)
                : AdvSimd.Arm64.VectorTableLookup((c0, c1, column.C2.AsByte(), column.C3.AsByte()), at)).AsInt32();
        }
        var picked = Vector128.Shuffle(column.C0, index);
        if (length > 4) picked |= Vector128.Shuffle(column.C1, index - Vector128.Create(4));
        if (length > 8) picked |= Vector128.Shuffle(column.C2, index - Vector128.Create(8));
        if (length > 12) picked |= Vector128.Shuffle(column.C3, index - Vector128.Create(12));
        return picked;
    }
}
