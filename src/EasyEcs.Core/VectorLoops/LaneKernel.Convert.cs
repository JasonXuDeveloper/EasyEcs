using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

// The lane kernel's integer quotients and conversions between lane types (docs/plans/designs/lane-kernel.md,
// "Shape 10"): each the result of the vector operation the emitted loops call at that width, so a walk's lanes are their
// bits. New members beside the others, whose signatures stay (shape 5's lesson). Generated code only.

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// Float lanes converted to int lanes of the same width (<typeparamref name="TTo"/>), as the vector operation
    /// <c>ConvertToInt32</c> does (a C# <c>(int)</c> of each lane: toward zero, saturating, NaN to 0). Its constants are
    /// arguments, which a walk broadcasts before its loop: <paramref name="fixup"/> the table that maps NaN to +0 (136),
    /// <paramref name="limit"/> 2^31 (2147483648f), <paramref name="max"/> int.MaxValue. Written in the member, the JIT
    /// kept them as memory operands of the loop (three loads a vector: Quantize 1.04-1.09x its emitted loop, whose CSE
    /// across the masked loop hoisted them).
    /// </summary>
    static abstract TTo ConvertToInt32<TTo>(TSelf a, TTo fixup, TSelf limit, TTo max) where TTo : struct, ILane<TTo, int>;

    /// <summary>Int lanes converted to float lanes of the same width (<typeparamref name="TTo"/>): <c>ConvertToSingle</c>, a C# <c>(float)</c> of each lane.</summary>
    static abstract TTo ConvertToSingle<TTo>(TSelf a) where TTo : struct, ILane<TTo, float>;

    /// <summary>
    /// <paramref name="x"/> / <paramref name="y"/> of int lanes, truncated toward zero: <c>LaneMath.Quotient</c> at this
    /// width (through doubles, exact). No lane of <paramref name="y"/> is 0, none is -1 where <paramref name="x"/> is
    /// int.MinValue (the generator's divisor is a constant, or its vector's rows went to the method).
    /// </summary>
    static abstract TSelf Quotient(TSelf x, TSelf y);

    /// <summary><paramref name="x"/> / d of int lanes for a constant d, by its reciprocal: <c>LaneMath.QuotientBy</c> at this width.</summary>
    static abstract TSelf QuotientBy(TSelf x, double reciprocal);
}

/// <summary>
/// The saturating float-to-int conversion without AVX-512 on x86 (and on other hardware, where the plain conversion
/// already saturates): NaN to +0 by its ordered mask, the truncation (0x80000000 out of range, int.MinValue's bits),
/// and that flipped to int.MaxValue where the value is 2^31 or more.
/// </summary>
internal static class LaneConvert
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<int> ToInt32(Vector256<float> f, Vector256<float> limit)
    {
        if (!X86Base.IsSupported) return Vector256.ConvertToInt32(f);
        var x = f & Vector256.Equals(f, f);
        return Vector256.ConvertToInt32Native(x) ^ Vector256.GreaterThanOrEqual(x, limit).AsInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> ToInt32(Vector128<float> f, Vector128<float> limit)
    {
        if (!X86Base.IsSupported) return Vector128.ConvertToInt32(f);
        var x = f & Vector128.Equals(f, f);
        return Vector128.ConvertToInt32Native(x) ^ Vector128.GreaterThanOrEqual(x, limit).AsInt32();
    }
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    // AVX-512: the JIT's own sequence for ConvertToInt32 (vfixupimmps NaN to +0, vcvttps2dq, int.MaxValue blended in at
    // 2^31 and over), its constants the walk's
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TTo ConvertToInt32<TTo>(Lane512<T> a, TTo fixup, Lane512<T> limit, TTo max) where TTo : struct, ILane<TTo, int>
    {
        var f = a.V.As<T, float>();
        if (!Avx512F.IsSupported) return Unsafe.BitCast<Vector512<int>, TTo>(Vector512.ConvertToInt32(f));
        var x = Avx512F.Fixup(f, f, Unsafe.BitCast<TTo, Vector512<int>>(fixup), 0);
        var over = Vector512.GreaterThanOrEqual(x, limit.V.As<T, float>()).AsInt32();
        return Unsafe.BitCast<Vector512<int>, TTo>(Vector512.ConditionalSelect(over, Unsafe.BitCast<TTo, Vector512<int>>(max),
            Avx512F.ConvertToVector512Int32WithTruncation(x)));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TTo ConvertToSingle<TTo>(Lane512<T> a) where TTo : struct, ILane<TTo, float> =>
        Unsafe.BitCast<Vector512<float>, TTo>(Vector512.ConvertToSingle(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Quotient(Lane512<T> x, Lane512<T> y) =>
        new(LaneMath.Quotient(x.V.As<T, int>(), y.V.As<T, int>()).As<int, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> QuotientBy(Lane512<T> x, double reciprocal) =>
        new(LaneMath.QuotientBy(x.V.As<T, int>(), reciprocal).As<int, T>());
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    // AVX-512VL: the JIT's sequence as at 512 bits; otherwise LaneConvert's (the limit alone)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TTo ConvertToInt32<TTo>(Lane256<T> a, TTo fixup, Lane256<T> limit, TTo max) where TTo : struct, ILane<TTo, int>
    {
        var f = a.V.As<T, float>();
        if (!Avx512F.VL.IsSupported) return Unsafe.BitCast<Vector256<int>, TTo>(LaneConvert.ToInt32(f, limit.V.As<T, float>()));
        var x = Avx512F.VL.Fixup(f, f, Unsafe.BitCast<TTo, Vector256<int>>(fixup), 0);
        var over = Vector256.GreaterThanOrEqual(x, limit.V.As<T, float>()).AsInt32();
        return Unsafe.BitCast<Vector256<int>, TTo>(Vector256.ConditionalSelect(over, Unsafe.BitCast<TTo, Vector256<int>>(max),
            Avx.ConvertToVector256Int32WithTruncation(x)));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TTo ConvertToSingle<TTo>(Lane256<T> a) where TTo : struct, ILane<TTo, float> =>
        Unsafe.BitCast<Vector256<float>, TTo>(Vector256.ConvertToSingle(a.V.As<T, int>()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Quotient(Lane256<T> x, Lane256<T> y) =>
        new(LaneMath.Quotient(x.V.As<T, int>(), y.V.As<T, int>()).As<int, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> QuotientBy(Lane256<T> x, double reciprocal) =>
        new(LaneMath.QuotientBy(x.V.As<T, int>(), reciprocal).As<int, T>());
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TTo ConvertToInt32<TTo>(Lane128<T> a, TTo fixup, Lane128<T> limit, TTo max) where TTo : struct, ILane<TTo, int>
    {
        var f = a.V.As<T, float>();
        if (!Avx512F.VL.IsSupported) return Unsafe.BitCast<Vector128<int>, TTo>(LaneConvert.ToInt32(f, limit.V.As<T, float>()));
        var x = Avx512F.VL.Fixup(f, f, Unsafe.BitCast<TTo, Vector128<int>>(fixup), 0);
        var over = Vector128.GreaterThanOrEqual(x, limit.V.As<T, float>()).AsInt32();
        return Unsafe.BitCast<Vector128<int>, TTo>(Vector128.ConditionalSelect(over, Unsafe.BitCast<TTo, Vector128<int>>(max),
            Sse2.ConvertToVector128Int32WithTruncation(x)));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TTo ConvertToSingle<TTo>(Lane128<T> a) where TTo : struct, ILane<TTo, float> =>
        Unsafe.BitCast<Vector128<float>, TTo>(Vector128.ConvertToSingle(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Quotient(Lane128<T> x, Lane128<T> y) =>
        new(LaneMath.Quotient(x.V.As<T, int>(), y.V.As<T, int>()).As<int, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> QuotientBy(Lane128<T> x, double reciprocal) =>
        new(LaneMath.QuotientBy(x.V.As<T, int>(), reciprocal).As<int, T>());
#pragma warning restore CS1591
}
