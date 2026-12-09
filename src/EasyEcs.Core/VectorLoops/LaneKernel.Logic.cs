using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

// The lane kernel's negated masks (docs/plans/designs/lane-kernel.md, "Shape 11"): a mask and the negation of another
// as one member. Through the lane structs, `m & ~n` is an operator taking the result of another as a temporary, and the
// JIT forms and-not only within one tree: the negation is a compare of all ones and a xor, then the and (SSE), where
// the emitted loop has one pandn. New members beside the others, whose signatures stay (shape 5's lesson). Generated
// code only.

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// <paramref name="a"/> &amp; ~<paramref name="b"/> (the vector operation <c>AndNot</c>): one <c>pandn</c> /
    /// <c>vpandn</c> where the operator <c>~</c> and then <c>&amp;</c> are a not and an and.
    /// </summary>
    static abstract TSelf AndNot(TSelf a, TSelf b);
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> AndNot(Lane512<T> a, Lane512<T> b) => new(Vector512.AndNot(a.V, b.V));
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> AndNot(Lane256<T> a, Lane256<T> b) => new(Vector256.AndNot(a.V, b.V));
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> AndNot(Lane128<T> a, Lane128<T> b) => new(Vector128.AndNot(a.V, b.V));
#pragma warning restore CS1591
}
