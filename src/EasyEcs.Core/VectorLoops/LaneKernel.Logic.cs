using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

// The lane kernel's negated masks (docs/plans/designs/lane-kernel.md, "Shape 11"): a mask and the negation of another
// as one member. Through the lane structs, `m & ~n` is an operator taking the result of another as a temporary, and the
// JIT forms and-not only within one tree: the negation is a compare of all ones and a xor, then the and (SSE), where
// the emitted loop has one pandn. New members beside the others, whose signatures stay (shape 5's lesson). Generated
// code only. A select under either of two equalities (shape 29) is one member too: the trees' form wrote it as two selects.

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// <paramref name="a"/> &amp; ~<paramref name="b"/> (the vector operation <c>AndNot</c>): one <c>pandn</c> /
    /// <c>vpandn</c> where the operator <c>~</c> and then <c>&amp;</c> are a not and an and.
    /// </summary>
    static abstract TSelf AndNot(TSelf a, TSelf b);

    /// <summary>
    /// <paramref name="a"/> where <paramref name="x1"/> == <paramref name="y1"/> or <paramref name="x2"/> ==
    /// <paramref name="y2"/>, else <paramref name="b"/>: at 512 bits the two compares or'ed in mask registers
    /// (<c>korw</c>) and one blend, where the trees' form (<c>Select(f | g, x, y)</c> as <c>Select(f, x, Select(g, x,
    /// y))</c>) blended twice (a switch's <c>case 1 or 2</c>: Grade; lane-kernel.md, "Shape 29").
    /// </summary>
    static abstract TSelf SelectEqualEither(TSelf x1, TSelf y1, TSelf x2, TSelf y2, TSelf a, TSelf b);
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> AndNot(Lane512<T> a, Lane512<T> b) => new(Vector512.AndNot(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SelectEqualEither(Lane512<T> x1, Lane512<T> y1, Lane512<T> x2, Lane512<T> y2, Lane512<T> a, Lane512<T> b) =>
        new(Vector512.ConditionalSelect(Vector512.Equals(x1.V, y1.V) | Vector512.Equals(x2.V, y2.V), a.V, b.V));
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> AndNot(Lane256<T> a, Lane256<T> b) => new(Vector256.AndNot(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SelectEqualEither(Lane256<T> x1, Lane256<T> y1, Lane256<T> x2, Lane256<T> y2, Lane256<T> a, Lane256<T> b) =>
        LaneKernel.Blends() ? new(Blend(Vector256.Equals(x1.V, y1.V) | Vector256.Equals(x2.V, y2.V), a.V, b.V))
        : new(Vector256.ConditionalSelect(Vector256.Equals(x1.V, y1.V) | Vector256.Equals(x2.V, y2.V), a.V, b.V));
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> AndNot(Lane128<T> a, Lane128<T> b) => new(Vector128.AndNot(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SelectEqualEither(Lane128<T> x1, Lane128<T> y1, Lane128<T> x2, Lane128<T> y2, Lane128<T> a, Lane128<T> b) =>
        LaneKernel.Blends() ? new(Blend(Vector128.Equals(x1.V, y1.V) | Vector128.Equals(x2.V, y2.V), a.V, b.V))
        : new(Vector128.ConditionalSelect(Vector128.Equals(x1.V, y1.V) | Vector128.Equals(x2.V, y2.V), a.V, b.V));
#pragma warning restore CS1591
}
