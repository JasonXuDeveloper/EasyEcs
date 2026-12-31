using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

// The lane kernel (docs/plans/designs/lane-kernel.md): the vector loop of a flat [ForEach] job written once over lane
// types the JIT specializes per width, with the width chain and the masked words held once here. Generated code only
// (SystemGenerator.Lanes.cs writes the steps).

/// <summary>How a step writes: every lane (a whole run) or only the passing lanes of a masked word.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IMode;

/// <summary>Every lane is written.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct EveryRow : IMode;

/// <summary>Only the lanes of the rows that pass are written (<see cref="ILane{TSelf,T}.Keep{M}"/>).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct PassingRows : IMode;

/// <summary>
/// A vector of <typeparamref name="T"/> lanes as a struct type argument (<see cref="Lane512{T}"/>, <see cref="Lane256{T}"/>,
/// <see cref="Lane128{T}"/>, each holding its width's own vector type): a step written over
/// <c>where LF : struct, ILane&lt;LF, float&gt;</c> is instantiated per width, and each operation is a constrained call of a
/// static abstract member: direct, inlined, one instruction on the exact vector type.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public partial interface ILane<TSelf, T> where TSelf : struct, ILane<TSelf, T> where T : unmanaged
{
#pragma warning disable CS1591 // each is the Vector512 / Vector256 / Vector128 operation of its name
    static abstract int Count { get; }
    static abstract TSelf Load(ref T at, nint i);
    static abstract void Store(TSelf value, ref T at, nint i);
    static abstract TSelf Create(T value);
    static abstract TSelf AllBitsSet { get; }
    static abstract TSelf One { get; }
    static abstract TSelf Indices { get; }
    static abstract TSelf operator +(TSelf a, TSelf b);
    static abstract TSelf operator -(TSelf a, TSelf b);
    static abstract TSelf operator *(TSelf a, TSelf b);
    static abstract TSelf operator /(TSelf a, TSelf b);
    static abstract TSelf operator &(TSelf a, TSelf b);
    static abstract TSelf operator |(TSelf a, TSelf b);
    static abstract TSelf operator ^(TSelf a, TSelf b);
    static abstract TSelf operator ~(TSelf a);
    static abstract TSelf operator -(TSelf a);
    static abstract TSelf Min(TSelf a, TSelf b);
    static abstract TSelf Max(TSelf a, TSelf b);
    static abstract TSelf Sqrt(TSelf a);
    static abstract TSelf GreaterThan(TSelf a, TSelf b);
    static abstract TSelf Equal(TSelf a, TSelf b);
    static abstract TSelf Select(TSelf mask, TSelf a, TSelf b);
    static abstract TSelf Min(TSelf a, T constant);
    static abstract TSelf Max(TSelf a, T constant);

    /// <summary>
    /// <c>Min(a, constant)</c> where <paramref name="constant"/> is a broadcast of a constant neither NaN nor zero (a
    /// walk's <c>__kN</c>, declared before its loop): x86's <c>minps constant, a</c>, which is IEEE's minimum for such a
    /// constant (a NaN lane of <paramref name="a"/> kept, equal lanes the same bits), the instruction the JIT gives
    /// <c>Min(a, Create(constant))</c> where it sees the constant. Through a lane struct's local it does not: it writes
    /// the IEEE sequence (<c>vrangeps</c> and two <c>vfixupimmps</c>), and a constant written in the call stays a load in
    /// the loop (lane-kernel.md, shape 4). Other lanes, and other hardware, take <c>Min</c> itself.
    /// </summary>
    static abstract TSelf MinConstant(TSelf a, TSelf constant);

    /// <summary><c>Max(a, constant)</c> for a broadcast of a constant neither NaN nor zero (<see cref="MinConstant"/>): <c>maxps constant, a</c>.</summary>
    static abstract TSelf MaxConstant(TSelf a, TSelf constant);
    static abstract TSelf SelectGreaterThan(TSelf x, TSelf y, TSelf a, TSelf b);
    static abstract TSelf SelectEqual(TSelf x, TSelf y, TSelf a, TSelf b);
    static abstract TSelf AddWhereEqual(TSelf acc, TSelf value, TSelf x, TSelf y);
    static abstract TSelf AddWhereGreaterThan(TSelf acc, TSelf value, TSelf x, TSelf y);
    /// <summary>
    /// <paramref name="acc"/> + <paramref name="one"/>, a broadcast 1, where the lanes are equal, else as it is (integer lanes).
    /// Where masks are vectors, -1 or 0 a lane, the comparison subtracted: one operation for the sum and its select (D197).
    /// </summary>
    static abstract TSelf IncrementWhereEqual(TSelf acc, TSelf one, TSelf x, TSelf y);
    static abstract TSelf IncrementWhereGreaterThan(TSelf acc, TSelf one, TSelf x, TSelf y);
    static abstract TSelf DecrementWhereEqual(TSelf acc, TSelf one, TSelf x, TSelf y);
    static abstract TSelf DecrementWhereGreaterThan(TSelf acc, TSelf one, TSelf x, TSelf y);

    /// <summary>
    /// <paramref name="a"/> in the lanes of the rows <paramref name="rows"/> sets (bit j for lane j: a <c>Maybe&lt;T&gt;</c>'s
    /// presence, <c>MaybeColumn.Present</c>), <paramref name="b"/> in the others: the lane mask computed in the call, so
    /// at AVX-512 it stays a mask register (a mask kept in a lane struct's local is a vector: lane-kernel.md, shape 6).
    /// </summary>
    static abstract TSelf SelectPassing(ulong rows, TSelf a, TSelf b);

    /// <summary><c>acc + value</c> in the lanes of the rows <paramref name="rows"/> sets, <paramref name="acc"/> in the others (<see cref="SelectPassing"/>): a masked add.</summary>
    static abstract TSelf AddWherePassing(TSelf acc, TSelf value, ulong rows);
    static abstract bool IsZero(TSelf a);
    static abstract T Sum(TSelf a);
    static abstract T Element(TSelf a, int index);
    static abstract TSelf Passing(ulong rows, int first);
    static abstract TTo As<TTo, U>(TSelf a) where TTo : struct, ILane<TTo, U> where U : unmanaged;
#pragma warning restore CS1591

    /// <summary>
    /// The lower half of int lanes widened to long lanes (<typeparamref name="TWide"/>, the long lanes of the same width):
    /// a reduction's sum of int fields into a long.
    /// </summary>
    static abstract TWide WidenLower<TWide>(TSelf a) where TWide : struct, ILane<TWide, long>;

    /// <summary>The upper half of int lanes widened to long lanes (<see cref="WidenLower{TWide}"/>).</summary>
    static abstract TWide WidenUpper<TWide>(TSelf a) where TWide : struct, ILane<TWide, long>;

    /// <summary>
    /// A write of <paramref name="value"/> over <paramref name="old"/>: every lane in a whole run (<see cref="EveryRow"/>),
    /// the lanes of the passing rows in a masked word (<see cref="PassingRows"/>), the rest kept as they were. The passing
    /// lanes come twice: <paramref name="pass"/>, the walk's vector of them (<see cref="LaneKernel.LanesOf{L, T, M}"/>),
    /// which 256 and 128 bits select by, and the rows of <paramref name="word"/> from row <paramref name="i"/>, from which
    /// 512 bits build them again in this call (<see cref="Interleaved.LanesIn512{T}"/>): x64's JIT keeps an AVX-512
    /// compare in a mask register only inside the expression that uses it, and a mask held in a local (the walk's
    /// <c>pass</c>) is a vector, moved out of the mask register and selected by bitwise logic (<c>vpmovm2b; vpternlogd</c>)
    /// where the select in the call is one blend by the mask (<c>vpblendmb</c>; lane-kernel.md, "Shape 20"). The width's
    /// unused form is dead code.
    /// </summary>
    static abstract TSelf Keep<M>(TSelf pass, ulong word, nint i, TSelf value, TSelf old) where M : struct, IMode;
}

/// <summary>Lanes of <c>Vector512</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public partial struct Lane512<T> : ILane<Lane512<T>, T> where T : unmanaged
{
#pragma warning disable CS1591
    public Vector512<T> V;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] private Lane512(Vector512<T> v) => V = v;
    public static int Count => Vector512<T>.Count;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Load(ref T at, nint i) => new(Vector512.LoadUnsafe(ref at, (nuint)i));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void Store(Lane512<T> value, ref T at, nint i) => Vector512.StoreUnsafe(value.V, ref at, (nuint)i);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Create(T value) => new(Vector512.Create(value));
    public static Lane512<T> AllBitsSet { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector512<T>.AllBitsSet); }
    public static Lane512<T> One { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector512<T>.One); }
    public static Lane512<T> Indices { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector512<T>.Indices); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator +(Lane512<T> a, Lane512<T> b) => new(a.V + b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator -(Lane512<T> a, Lane512<T> b) => new(a.V - b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator *(Lane512<T> a, Lane512<T> b) => new(a.V * b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator /(Lane512<T> a, Lane512<T> b) => new(a.V / b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator &(Lane512<T> a, Lane512<T> b) => new(a.V & b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator |(Lane512<T> a, Lane512<T> b) => new(a.V | b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator ^(Lane512<T> a, Lane512<T> b) => new(a.V ^ b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator ~(Lane512<T> a) => new(~a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> operator -(Lane512<T> a) => new(-a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Min(Lane512<T> a, Lane512<T> b) => new(Vector512.Min(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Max(Lane512<T> a, Lane512<T> b) => new(Vector512.Max(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Sqrt(Lane512<T> a) => new(Vector512.Sqrt(a.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> GreaterThan(Lane512<T> a, Lane512<T> b) => new(Vector512.GreaterThan(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Equal(Lane512<T> a, Lane512<T> b) => new(Vector512.Equals(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Select(Lane512<T> mask, Lane512<T> a, Lane512<T> b) => new(Vector512.ConditionalSelect(mask.V, a.V, b.V));
    // a constant operand imported as one (the JIT's cheap Min / Max where it cannot be NaN): the inliner passes a
    // constant argument through, where a vector of it in a lane struct reaches the call as a field
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Min(Lane512<T> a, T constant) => new(Vector512.Min(a.V, Vector512.Create(constant)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Max(Lane512<T> a, T constant) => new(Vector512.Max(a.V, Vector512.Create(constant)));
    // x86's minps / maxps with the constant first: NaN lanes of a kept, as IEEE's Min / Max for a constant neither NaN nor zero
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> MinConstant(Lane512<T> a, Lane512<T> constant) =>
        typeof(T) == typeof(float) && Avx512F.IsSupported ? new(Avx512F.Min(constant.V.AsSingle(), a.V.AsSingle()).As<float, T>())
        : typeof(T) == typeof(double) && Avx512F.IsSupported ? new(Avx512F.Min(constant.V.AsDouble(), a.V.AsDouble()).As<double, T>()) : new(Vector512.Min(a.V, constant.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> MaxConstant(Lane512<T> a, Lane512<T> constant) =>
        typeof(T) == typeof(float) && Avx512F.IsSupported ? new(Avx512F.Max(constant.V.AsSingle(), a.V.AsSingle()).As<float, T>())
        : typeof(T) == typeof(double) && Avx512F.IsSupported ? new(Avx512F.Max(constant.V.AsDouble(), a.V.AsDouble()).As<double, T>()) : new(Vector512.Max(a.V, constant.V));
    // the comparison and the select in one expression: the mask stays a mask register (AVX-512), not a vector
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SelectGreaterThan(Lane512<T> x, Lane512<T> y, Lane512<T> a, Lane512<T> b) =>
        new(Vector512.ConditionalSelect(Vector512.GreaterThan(x.V, y.V), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SelectEqual(Lane512<T> x, Lane512<T> y, Lane512<T> a, Lane512<T> b) =>
        new(Vector512.ConditionalSelect(Vector512.Equals(x.V, y.V), a.V, b.V));
    // a sum under a condition (acc + value where x == y) as one expression: the add masked by the comparison's mask
    // register (vpaddd {k}); through SelectEqual the sum reaches the select as an argument's temporary and is blended
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> IncrementWhereEqual(Lane512<T> acc, Lane512<T> one, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.Equals(x.V, y.V), acc.V + one.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> IncrementWhereGreaterThan(Lane512<T> acc, Lane512<T> one, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.GreaterThan(x.V, y.V), acc.V + one.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> DecrementWhereEqual(Lane512<T> acc, Lane512<T> one, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.Equals(x.V, y.V), acc.V - one.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> DecrementWhereGreaterThan(Lane512<T> acc, Lane512<T> one, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.GreaterThan(x.V, y.V), acc.V - one.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> AddWhereEqual(Lane512<T> acc, Lane512<T> value, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.Equals(x.V, y.V), acc.V + value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> AddWhereGreaterThan(Lane512<T> acc, Lane512<T> value, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.GreaterThan(x.V, y.V), acc.V + value.V, acc.V));
    // a Maybe<T>'s presence as the select's mask, in one expression: a mask register at AVX-512
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SelectPassing(ulong rows, Lane512<T> a, Lane512<T> b) =>
        new(Vector512.ConditionalSelect(Interleaved.Lanes32In512(rows, 0).As<int, T>(), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> AddWherePassing(Lane512<T> acc, Lane512<T> value, ulong rows) =>
        new(Vector512.ConditionalSelect(Interleaved.Lanes32In512(rows, 0).As<int, T>(), acc.V + value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsZero(Lane512<T> a) => a.V == Vector512<T>.Zero;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Sum(Lane512<T> a) => Vector512.Sum(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Element(Lane512<T> a, int index) => a.V[index];
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Passing(ulong rows, int first) => new(Interleaved.Lanes32In512(rows, first).As<int, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TTo As<TTo, U>(Lane512<T> a) where TTo : struct, ILane<TTo, U> where U : unmanaged => Unsafe.BitCast<Lane512<T>, TTo>(a);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TWide WidenLower<TWide>(Lane512<T> a) where TWide : struct, ILane<TWide, long> =>
        Unsafe.BitCast<Vector512<long>, TWide>(Vector512.WidenLower(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TWide WidenUpper<TWide>(Lane512<T> a) where TWide : struct, ILane<TWide, long> =>
        Unsafe.BitCast<Vector512<long>, TWide>(Vector512.WidenUpper(a.V.As<T, int>()));
    // the lane mask built in the select's expression, a bare vector (not Rows' lane struct): a mask register and one blend (ILane.Keep)
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> Keep<M>(Lane512<T> pass, ulong word, nint i, Lane512<T> value, Lane512<T> old) where M : struct, IMode =>
        typeof(M) == typeof(PassingRows) ? new(Vector512.ConditionalSelect(Interleaved.LanesIn512<T>(word, (int)i), value.V, old.V)) : value;
#pragma warning restore CS1591
}

/// <summary>Lanes of <c>Vector256</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public partial struct Lane256<T> : ILane<Lane256<T>, T> where T : unmanaged
{
#pragma warning disable CS1591
    public Vector256<T> V;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] private Lane256(Vector256<T> v) => V = v;
    public static int Count => Vector256<T>.Count;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Load(ref T at, nint i) => new(Vector256.LoadUnsafe(ref at, (nuint)i));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void Store(Lane256<T> value, ref T at, nint i) => Vector256.StoreUnsafe(value.V, ref at, (nuint)i);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Create(T value) => new(Vector256.Create(value));
    public static Lane256<T> AllBitsSet { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector256<T>.AllBitsSet); }
    public static Lane256<T> One { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector256<T>.One); }
    public static Lane256<T> Indices { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector256<T>.Indices); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator +(Lane256<T> a, Lane256<T> b) => new(a.V + b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator -(Lane256<T> a, Lane256<T> b) => new(a.V - b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator *(Lane256<T> a, Lane256<T> b) => new(a.V * b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator /(Lane256<T> a, Lane256<T> b) => new(a.V / b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator &(Lane256<T> a, Lane256<T> b) => new(a.V & b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator |(Lane256<T> a, Lane256<T> b) => new(a.V | b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator ^(Lane256<T> a, Lane256<T> b) => new(a.V ^ b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator ~(Lane256<T> a) => new(~a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> operator -(Lane256<T> a) => new(-a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Min(Lane256<T> a, Lane256<T> b) => new(Vector256.Min(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Max(Lane256<T> a, Lane256<T> b) => new(Vector256.Max(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Sqrt(Lane256<T> a) => new(Vector256.Sqrt(a.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> GreaterThan(Lane256<T> a, Lane256<T> b) => new(Vector256.GreaterThan(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Equal(Lane256<T> a, Lane256<T> b) => new(Vector256.Equals(a.V, b.V));
    // a mask of whole lanes (a comparison's, combined): float lanes blend by each lane's sign bit, as the emitted loop's
    // select under a comparison does; through a lane struct the JIT no longer knows the mask's lanes are whole and
    // writes and, andn, or (lane-kernel.md, shape 6)
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Select(Lane256<T> mask, Lane256<T> a, Lane256<T> b) =>
        typeof(T) == typeof(float) && Avx.IsSupported ? new(Avx.BlendVariable(b.V.AsSingle(), a.V.AsSingle(), mask.V.AsSingle()).As<float, T>()) : new(Vector256.ConditionalSelect(mask.V, a.V, b.V));
    // a constant operand imported as one (the JIT's cheap Min / Max where it cannot be NaN): the inliner passes a
    // constant argument through, where a vector of it in a lane struct reaches the call as a field
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Min(Lane256<T> a, T constant) => new(Vector256.Min(a.V, Vector256.Create(constant)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Max(Lane256<T> a, T constant) => new(Vector256.Max(a.V, Vector256.Create(constant)));
    // x86's minps / maxps with the constant first: NaN lanes of a kept, as IEEE's Min / Max for a constant neither NaN nor zero
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> MinConstant(Lane256<T> a, Lane256<T> constant) =>
        typeof(T) == typeof(float) && Avx.IsSupported ? new(Avx.Min(constant.V.AsSingle(), a.V.AsSingle()).As<float, T>())
        : typeof(T) == typeof(double) && Avx.IsSupported ? new(Avx.Min(constant.V.AsDouble(), a.V.AsDouble()).As<double, T>()) : new(Vector256.Min(a.V, constant.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> MaxConstant(Lane256<T> a, Lane256<T> constant) =>
        typeof(T) == typeof(float) && Avx.IsSupported ? new(Avx.Max(constant.V.AsSingle(), a.V.AsSingle()).As<float, T>())
        : typeof(T) == typeof(double) && Avx.IsSupported ? new(Avx.Max(constant.V.AsDouble(), a.V.AsDouble()).As<double, T>()) : new(Vector256.Max(a.V, constant.V));
    // the comparison and the select in one expression: the mask stays a mask register (AVX-512), not a vector
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SelectGreaterThan(Lane256<T> x, Lane256<T> y, Lane256<T> a, Lane256<T> b) =>
        new(Vector256.ConditionalSelect(Vector256.GreaterThan(x.V, y.V), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SelectEqual(Lane256<T> x, Lane256<T> y, Lane256<T> a, Lane256<T> b) =>
        new(Vector256.ConditionalSelect(Vector256.Equals(x.V, y.V), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> IncrementWhereEqual(Lane256<T> acc, Lane256<T> one, Lane256<T> x, Lane256<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector256.ConditionalSelect(Vector256.Equals(x.V, y.V), acc.V + one.V, acc.V)) : new(acc.V - Vector256.Equals(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> IncrementWhereGreaterThan(Lane256<T> acc, Lane256<T> one, Lane256<T> x, Lane256<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector256.ConditionalSelect(Vector256.GreaterThan(x.V, y.V), acc.V + one.V, acc.V)) : new(acc.V - Vector256.GreaterThan(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> DecrementWhereEqual(Lane256<T> acc, Lane256<T> one, Lane256<T> x, Lane256<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector256.ConditionalSelect(Vector256.Equals(x.V, y.V), acc.V - one.V, acc.V)) : new(acc.V + Vector256.Equals(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> DecrementWhereGreaterThan(Lane256<T> acc, Lane256<T> one, Lane256<T> x, Lane256<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector256.ConditionalSelect(Vector256.GreaterThan(x.V, y.V), acc.V - one.V, acc.V)) : new(acc.V + Vector256.GreaterThan(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> AddWhereEqual(Lane256<T> acc, Lane256<T> value, Lane256<T> x, Lane256<T> y) =>
        new(Vector256.ConditionalSelect(Vector256.Equals(x.V, y.V), acc.V + value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> AddWhereGreaterThan(Lane256<T> acc, Lane256<T> value, Lane256<T> x, Lane256<T> y) =>
        new(Vector256.ConditionalSelect(Vector256.GreaterThan(x.V, y.V), acc.V + value.V, acc.V));
    // a Maybe<T>'s presence as the select's mask, in one expression: a mask register at AVX-512
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SelectPassing(ulong rows, Lane256<T> a, Lane256<T> b) =>
        new(Vector256.ConditionalSelect(Vector256.Equals(Vector256.Create((int)rows) & Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128), Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128)).As<int, T>(), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> AddWherePassing(Lane256<T> acc, Lane256<T> value, ulong rows) =>
        new(Vector256.ConditionalSelect(Vector256.Equals(Vector256.Create((int)rows) & Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128), Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128)).As<int, T>(), acc.V + value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsZero(Lane256<T> a) => a.V == Vector256<T>.Zero;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Sum(Lane256<T> a) => Vector256.Sum(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Element(Lane256<T> a, int index) => a.V[index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane256<T> Passing(ulong rows, int first)
    {
        var bits = Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128);
        return new(Vector256.Equals(Vector256.Create((int)(rows >> first)) & bits, bits).As<int, T>());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TTo As<TTo, U>(Lane256<T> a) where TTo : struct, ILane<TTo, U> where U : unmanaged => Unsafe.BitCast<Lane256<T>, TTo>(a);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TWide WidenLower<TWide>(Lane256<T> a) where TWide : struct, ILane<TWide, long> =>
        Unsafe.BitCast<Vector256<long>, TWide>(Vector256.WidenLower(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TWide WidenUpper<TWide>(Lane256<T> a) where TWide : struct, ILane<TWide, long> =>
        Unsafe.BitCast<Vector256<long>, TWide>(Vector256.WidenUpper(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> Keep<M>(Lane256<T> pass, ulong word, nint i, Lane256<T> value, Lane256<T> old) where M : struct, IMode =>
        typeof(M) == typeof(PassingRows) ? new(Vector256.ConditionalSelect(pass.V, value.V, old.V)) : value;
#pragma warning restore CS1591
}

/// <summary>Lanes of <c>Vector128</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public partial struct Lane128<T> : ILane<Lane128<T>, T> where T : unmanaged
{
#pragma warning disable CS1591
    public Vector128<T> V;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] private Lane128(Vector128<T> v) => V = v;
    public static int Count => Vector128<T>.Count;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Load(ref T at, nint i) => new(Vector128.LoadUnsafe(ref at, (nuint)i));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void Store(Lane128<T> value, ref T at, nint i) => Vector128.StoreUnsafe(value.V, ref at, (nuint)i);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Create(T value) => new(Vector128.Create(value));
    public static Lane128<T> AllBitsSet { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector128<T>.AllBitsSet); }
    public static Lane128<T> One { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector128<T>.One); }
    public static Lane128<T> Indices { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => new(Vector128<T>.Indices); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator +(Lane128<T> a, Lane128<T> b) => new(a.V + b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator -(Lane128<T> a, Lane128<T> b) => new(a.V - b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator *(Lane128<T> a, Lane128<T> b) => new(a.V * b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator /(Lane128<T> a, Lane128<T> b) => new(a.V / b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator &(Lane128<T> a, Lane128<T> b) => new(a.V & b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator |(Lane128<T> a, Lane128<T> b) => new(a.V | b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator ^(Lane128<T> a, Lane128<T> b) => new(a.V ^ b.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator ~(Lane128<T> a) => new(~a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> operator -(Lane128<T> a) => new(-a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Min(Lane128<T> a, Lane128<T> b) => new(Vector128.Min(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Max(Lane128<T> a, Lane128<T> b) => new(Vector128.Max(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Sqrt(Lane128<T> a) => new(Vector128.Sqrt(a.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> GreaterThan(Lane128<T> a, Lane128<T> b) => new(Vector128.GreaterThan(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Equal(Lane128<T> a, Lane128<T> b) => new(Vector128.Equals(a.V, b.V));
    // a mask of whole lanes: float lanes blend by each lane's sign bit (Lane256's Select); with AVX only (VEX: any register;
    // SSE4.1's BLENDVPS pins its mask to XMM0, package E's spill)
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Select(Lane128<T> mask, Lane128<T> a, Lane128<T> b) =>
        typeof(T) == typeof(float) && Avx.IsSupported ? new(Sse41.BlendVariable(b.V.AsSingle(), a.V.AsSingle(), mask.V.AsSingle()).As<float, T>()) : new(Vector128.ConditionalSelect(mask.V, a.V, b.V));
    // a constant operand imported as one (the JIT's cheap Min / Max where it cannot be NaN): the inliner passes a
    // constant argument through, where a vector of it in a lane struct reaches the call as a field
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Min(Lane128<T> a, T constant) => new(Vector128.Min(a.V, Vector128.Create(constant)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Max(Lane128<T> a, T constant) => new(Vector128.Max(a.V, Vector128.Create(constant)));
    // x86's minps / maxps with the constant first: NaN lanes of a kept, as IEEE's Min / Max for a constant neither NaN nor zero
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> MinConstant(Lane128<T> a, Lane128<T> constant) =>
        typeof(T) == typeof(float) && Sse.IsSupported ? new(Sse.Min(constant.V.AsSingle(), a.V.AsSingle()).As<float, T>())
        : typeof(T) == typeof(double) && Sse2.IsSupported ? new(Sse2.Min(constant.V.AsDouble(), a.V.AsDouble()).As<double, T>()) : new(Vector128.Min(a.V, constant.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> MaxConstant(Lane128<T> a, Lane128<T> constant) =>
        typeof(T) == typeof(float) && Sse.IsSupported ? new(Sse.Max(constant.V.AsSingle(), a.V.AsSingle()).As<float, T>())
        : typeof(T) == typeof(double) && Sse2.IsSupported ? new(Sse2.Max(constant.V.AsDouble(), a.V.AsDouble()).As<double, T>()) : new(Vector128.Max(a.V, constant.V));
    // the comparison and the select in one expression: the mask stays a mask register (AVX-512), not a vector
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SelectGreaterThan(Lane128<T> x, Lane128<T> y, Lane128<T> a, Lane128<T> b) =>
        new(Vector128.ConditionalSelect(Vector128.GreaterThan(x.V, y.V), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SelectEqual(Lane128<T> x, Lane128<T> y, Lane128<T> a, Lane128<T> b) =>
        new(Vector128.ConditionalSelect(Vector128.Equals(x.V, y.V), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> IncrementWhereEqual(Lane128<T> acc, Lane128<T> one, Lane128<T> x, Lane128<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector128.ConditionalSelect(Vector128.Equals(x.V, y.V), acc.V + one.V, acc.V)) : new(acc.V - Vector128.Equals(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> IncrementWhereGreaterThan(Lane128<T> acc, Lane128<T> one, Lane128<T> x, Lane128<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector128.ConditionalSelect(Vector128.GreaterThan(x.V, y.V), acc.V + one.V, acc.V)) : new(acc.V - Vector128.GreaterThan(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> DecrementWhereEqual(Lane128<T> acc, Lane128<T> one, Lane128<T> x, Lane128<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector128.ConditionalSelect(Vector128.Equals(x.V, y.V), acc.V - one.V, acc.V)) : new(acc.V + Vector128.Equals(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> DecrementWhereGreaterThan(Lane128<T> acc, Lane128<T> one, Lane128<T> x, Lane128<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector128.ConditionalSelect(Vector128.GreaterThan(x.V, y.V), acc.V - one.V, acc.V)) : new(acc.V + Vector128.GreaterThan(x.V, y.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> AddWhereEqual(Lane128<T> acc, Lane128<T> value, Lane128<T> x, Lane128<T> y) =>
        new(Vector128.ConditionalSelect(Vector128.Equals(x.V, y.V), acc.V + value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> AddWhereGreaterThan(Lane128<T> acc, Lane128<T> value, Lane128<T> x, Lane128<T> y) =>
        new(Vector128.ConditionalSelect(Vector128.GreaterThan(x.V, y.V), acc.V + value.V, acc.V));
    // a Maybe<T>'s presence as the select's mask, in one expression: a mask register at AVX-512
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SelectPassing(ulong rows, Lane128<T> a, Lane128<T> b) =>
        new(Vector128.ConditionalSelect(Vector128.Equals(Vector128.Create((int)rows) & Vector128.Create(1, 2, 4, 8), Vector128.Create(1, 2, 4, 8)).As<int, T>(), a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> AddWherePassing(Lane128<T> acc, Lane128<T> value, ulong rows) =>
        new(Vector128.ConditionalSelect(Vector128.Equals(Vector128.Create((int)rows) & Vector128.Create(1, 2, 4, 8), Vector128.Create(1, 2, 4, 8)).As<int, T>(), acc.V + value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool IsZero(Lane128<T> a) => a.V == Vector128<T>.Zero;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Sum(Lane128<T> a) => Vector128.Sum(a.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static T Element(Lane128<T> a, int index) => a.V[index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane128<T> Passing(ulong rows, int first)
    {
        var bits = Vector128.Create(1, 2, 4, 8);
        return new(Vector128.Equals(Vector128.Create((int)(rows >> first)) & bits, bits).As<int, T>());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TTo As<TTo, U>(Lane128<T> a) where TTo : struct, ILane<TTo, U> where U : unmanaged => Unsafe.BitCast<Lane128<T>, TTo>(a);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TWide WidenLower<TWide>(Lane128<T> a) where TWide : struct, ILane<TWide, long> =>
        Unsafe.BitCast<Vector128<long>, TWide>(Vector128.WidenLower(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static TWide WidenUpper<TWide>(Lane128<T> a) where TWide : struct, ILane<TWide, long> =>
        Unsafe.BitCast<Vector128<long>, TWide>(Vector128.WidenUpper(a.V.As<T, int>()));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Keep<M>(Lane128<T> pass, ulong word, nint i, Lane128<T> value, Lane128<T> old) where M : struct, IMode =>
        typeof(M) == typeof(PassingRows) ? new(Vector128.ConditionalSelect(pass.V, value.V, old.V)) : value;
#pragma warning restore CS1591
}

/// <summary>
/// A generated job's vector loop over 4-byte lanes (<see cref="LaneKernel"/>): its body once, over the float and int lanes
/// of a width (and the long lanes a reduction widens int lanes into), each width its own instantiation.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneWalk4
{
    /// <summary>
    /// The vectors of rows (of lanes, for a flat job) from <paramref name="i"/> to <paramref name="end"/> (a whole number
    /// of vectors, none when <paramref name="end"/> is not past <paramref name="i"/>), in steps of <c>LF.Count</c>. A
    /// masked word writes only the lanes of the rows <paramref name="word"/> sets (<see cref="LaneKernel.Lanes{LI,M}"/>).
    /// The walk declares its uniforms' and constants' broadcasts before its loop: the JIT does not hoist a broadcast out
    /// of the loop once the loop holds as many vector locals as the registers it counts (a lane struct's inlined
    /// temporaries count too), and a constant written in the loop stays in a register only where its CSE takes it. A
    /// reduction's walk declares its accumulators before its loop too and folds them after it, into the partial result
    /// it holds by reference (a walk runs on a copy of the job: the call per run takes it by value).
    /// </summary>
    void Walk<LF, LI, LL, M>(nint i, nint end, ulong word)
        where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where LL : struct, ILane<LL, long> where M : struct, IMode;
}

/// <summary>
/// A generated job's walk in two forms (<see cref="LaneKernel.Forms{TJob, LF, LI, LL, M}"/>): its selects under masks
/// combined as trees of selects under one comparison each at 512 bits, where a comparison's mask is a mask register and a
/// blend under it one instruction, and as selects under the masks combined as vectors at the other widths, where a
/// blend without a mask register is up to three instructions and a mask combined one per operator (lane-kernel.md,
/// shape 6).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneForms4
{
    /// <summary>The 512-bit width's form of <see cref="ILaneWalk4.Walk{LF, LI, LL, M}"/>.</summary>
    void Trees<LF, LI, LL, M>(nint i, nint end, ulong word)
        where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where LL : struct, ILane<LL, long> where M : struct, IMode;

    /// <summary>The other widths' form of <see cref="ILaneWalk4.Walk{LF, LI, LL, M}"/>.</summary>
    void Vectors<LF, LI, LL, M>(nint i, nint end, ulong word)
        where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where LL : struct, ILane<LL, long> where M : struct, IMode;
}

/// <summary>
/// The width chain of generated vector loops: 512 bits where the runtime says it pays (<c>Vector512.IsHardwareAccelerated</c>,
/// never the instruction set alone: it is false on CPUs that lower their clock for 512-bit work and under
/// <c>DOTNET_PreferredVectorBitWidth=256</c>), then 256, then 128, each width taking the whole vectors the wider one
/// left. It returns where the vectors stopped; the job runs the rows after it through its method. Where the runtime
/// accelerates no width (arm32, <c>DOTNET_EnableHWIntrinsic=0</c>) it returns 0: every row runs the method.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static partial class LaneKernel
{
    /// <summary>The whole vectors of a run of <paramref name="rows"/> rows; returns the first row no vector took.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Run<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct => RunFlat(ref job, rows, 1);

    /// <summary>
    /// A flat job's run: <paramref name="lanes"/> lanes, <paramref name="fields"/> per row (each field alike), walked
    /// as whole vectors of whole rows; returns the first lane no vector took (a multiple of <paramref name="fields"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunFlat<TJob>(ref TJob job, nint lanes, int fields) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = Ends(lanes, fields, out nint e512, out nint e256);
        if (e128 != 0) Walk(job, e512, e256, e128); // a run too short for any vector makes no call
        return e128;
    }

    /// <summary>
    /// <see cref="Run{TJob}"/> on the widths of the emitted vector loops: 512 bits, then <c>Vector&lt;T&gt;</c>'s alone (256
    /// or 128 bits), the rows after it left to the method. A float sum's walk (FloatMode.Fast): its lanes add the rows of
    /// each width in that width's order, so these widths keep the emitted loops' result bit for bit, where a 128-bit width
    /// after 256 would add rows they leave to the method one by one.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunVectorT<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = VectorTEnds(rows, out nint e512, out nint e256);
        if (e128 != 0) Walk(job, e512, e256, e128); // a run too short for any vector makes no call
        return e128;
    }

    /// <summary>
    /// <see cref="Run{TJob}"/> with the walks inlined into the caller: for a walk small enough that the runner's
    /// inlining budget takes its three widths at each of its call sites (the generator decides, by the walk's lane
    /// operations), where the call per run cost more than a small walk's vectors (a job of more than 16 bytes goes
    /// on the stack).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInlined<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct => RunFlatInlined(ref job, rows, 1);

    /// <summary><see cref="RunFlat{TJob}"/> with the walks inlined into the caller (<see cref="RunInlined{TJob}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunFlatInlined<TJob>(ref TJob job, nint lanes, int fields) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = Ends(lanes, fields, out nint e512, out nint e256);
        if (e128 == 0) return 0; // a run too short for any vector broadcasts nothing
        var copy = job; // the column refs in registers: through a ref, every store to a column might write them
        Widths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    /// <summary><see cref="RunVectorT{TJob}"/> with the walks inlined into the caller (<see cref="RunInlined{TJob}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunVectorTInlined<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = VectorTEnds(rows, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        Widths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    /// <summary>
    /// <see cref="RunFlatInlined{TJob}"/> of a walk that folds into the caller's values, which <paramref name="job"/> holds
    /// themselves: the walk's copy is handed back. Through a reference to a local, the local stayed in memory, and the rows
    /// after the last vector waited for the fold's store (5 cycles, half of what a table of ten rows costs).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunFlatFolding<TJob>(ref TJob job, nint lanes, int fields) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = Ends(lanes, fields, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        Widths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        job = copy;
        return e128;
    }

    /// <summary><see cref="RunVectorTInlined{TJob}"/> of a walk that folds into the job's own values (<see cref="RunFlatFolding{TJob}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunVectorTFolding<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = VectorTEnds(rows, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        Widths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        job = copy;
        return e128;
    }

    // Each width ends at a multiple of its vectors of whole rows (fields is a constant once this is inlined, so the
    // remainders are shifts or multiplies); returns where the 128-bit vectors end.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint Ends(nint lanes, int fields, out nint e512, out nint e256)
    {
        e512 = Vector512.IsHardwareAccelerated && lanes >= 16 * fields ? lanes - lanes % (16 * fields) : 0;
        e256 = Vector256.IsHardwareAccelerated && lanes - e512 >= 8 * fields ? lanes - (lanes - e512) % (8 * fields) : e512;
        return Vector128.IsHardwareAccelerated && lanes - e256 >= 4 * fields ? lanes - (lanes - e256) % (4 * fields) : e256;
    }

    // Ends for RunVectorT: after 512 bits the width of Vector<T> alone (Vector<byte>.Count is a JIT constant), 256 or 128
    // bits, none when it is 512 itself. A method of its own, not a flag of Ends: a parameter more in the importer's
    // trees of every flat job moved the registers of their runners' prologues and, with them, a loop's alignment
    // (IntegrateGenerated under DOTNET_EnableAVX2=0, lane-kernel.md "Shape 5").
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint VectorTEnds(nint rows, out nint e512, out nint e256)
    {
        e512 = Vector512.IsHardwareAccelerated && rows >= 16 ? rows - rows % 16 : 0;
        e256 = Vector.IsHardwareAccelerated && Vector<byte>.Count == 32 && rows - e512 >= 8 ? rows - (rows - e512) % 8 : e512;
        return Vector.IsHardwareAccelerated && Vector<byte>.Count == 16 && rows - e256 >= 4 ? rows - (rows - e256) % 4 : e256;
    }

    /// <summary>
    /// The whole vectors of a word of <paramref name="rows"/> rows of which those <paramref name="pass"/> sets pass (a
    /// vector with none is skipped, the others write only their passing lanes); returns the first row no vector took.
    /// </summary>
    /// <remarks>
    /// The walks are inlined here, into the runner's walk over words (itself a root of its own, which holds nothing
    /// else of the job): a word is at most 64 rows, four 512-bit vectors, and a call per word cost as much as its
    /// vectors (the arguments spilled and reloaded around it, the job's copy on the stack, the walk's prologue and
    /// vzeroupper: HolesHaul 1.21x the emitted loops at 1,000 rows, 1.31x at 100,000; lane-kernel.md, package F).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunMasked<TJob>(ref TJob job, ulong pass, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        if (rows == 64 && Vector128.IsHardwareAccelerated)
        {
            // a whole word is whole vectors at every width: the widest's walk alone, no ends computed or checked
            // (lane-kernel.md, "Shape 28"; RunMasked1's form)
            var walk = job;
            if (Vector512.IsHardwareAccelerated) walk.Walk<Lane512<float>, Lane512<int>, Lane512<long>, PassingRows>(0, 64, pass);
            else if (Vector256.IsHardwareAccelerated) walk.Walk<Lane256<float>, Lane256<int>, Lane256<long>, PassingRows>(0, 64, pass);
            else walk.Walk<Lane128<float>, Lane128<int>, Lane128<long>, PassingRows>(0, 64, pass);
            return 64;
        }
        nint e512 = Vector512.IsHardwareAccelerated && rows >= 16 ? rows & ~(nint)15 : 0;
        nint e256 = Vector256.IsHardwareAccelerated && rows - e512 >= 8 ? rows - ((rows - e512) & 7) : e512;
        nint e128 = Vector128.IsHardwareAccelerated && rows - e256 >= 4 ? rows - ((rows - e256) & 3) : e256;
        var copy = job;
        Widths<TJob, PassingRows>(ref copy, e512, e256, e128, pass);
        return e128;
    }

    /// <summary>
    /// The walk of a job in two forms (<see cref="ILaneForms4"/>): <c>Trees</c> at 512 bits, <c>Vectors</c> at the others (with
    /// AVX512VL too: the JIT compares 4-byte lanes at 256 bits in vectors, VEX's own compares, so a tree's blend is a
    /// <c>vblendvps</c> where a mask combined is one <c>vpternlogd</c>; Grade 37 instructions against 39, slower by llvm-mca,
    /// lane-kernel.md "Shape 26"; a narrow step comparing unsigned lanes differs: <see cref="UnsignedForms1{TJob, LB, LSB, M}"/>). The
    /// width is a <c>typeof</c> the JIT folds while it imports this method, so the other form's call is never imported and
    /// costs the root's inlining budget nothing (both forms in one body did: "inline exceeds budget", a walk left as a call).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Forms<TJob, LF, LI, LL, M>(ref TJob job, nint i, nint end, ulong word) where TJob : struct, ILaneForms4, allows ref struct
        where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where LL : struct, ILane<LL, long> where M : struct, IMode
    {
        if (typeof(LF) == typeof(Lane512<float>)) job.Trees<LF, LI, LL, M>(i, end, word);
        else job.Vectors<LF, LI, LL, M>(i, end, word);
    }

    /// <summary>The lanes a vector of rows from <paramref name="i"/> writes: every lane, or those of the rows of <paramref name="pass"/>; false when none passes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Lanes<LI, M>(ulong pass, nint i, out LI lanes) where LI : struct, ILane<LI, int> where M : struct, IMode
    {
        lanes = default;
        if (typeof(M) != typeof(PassingRows)) return true;
        if (!AnyRow(pass, i, LI.Count)) return false;
        lanes = LI.Passing(pass, (int)i);
        return true;
    }

    /// <summary>
    /// Whether a row of <paramref name="pass"/> from <paramref name="i"/> to <paramref name="i"/> + <paramref name="count"/>
    /// - 1 passes: a scalar test of the word, before any lane mask is built (tested on the mask, it was a move of the
    /// compare's mask into a vector and a test of it, on the vector ports, ahead of the vector's loads).
    /// <paramref name="count"/> (a lane type's) is a JIT-time constant.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool AnyRow(ulong pass, nint i, int count) =>
        (pass >> (int)i & (count >= 64 ? ulong.MaxValue : (1UL << count) - 1)) != 0; // i < 64: a row of the word

    // One method per job, the three widths' loops of a whole run in it, called once per run: the JIT's inlining budget is
    // per root method, and a runner holding every width of both modes ran out of it (the lane operations of a step of six
    // statements left as calls), so a large walk is a root of its own (a small one is inlined: RunInlined). The job comes
    // by value, its column refs in argument
    // registers: a ref to the caller's job made the runner keep the job in memory around the call, and with a method per
    // width that cost 1.13-1.18x the emitted loops on tables of 5-20 rows (docs/plans/designs/lane-kernel.md,
    // "Package D"). The copy is also what keeps the refs in registers inside the walk, where through a ref every store
    // to a column might write them (a walk never writes its job).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Walk<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneWalk4, allows ref struct =>
        Widths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);

    /// <summary>Each width's loop: the job's walk, inlined, its uniforms and constants broadcast once per width before its loop.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Widths<TJob, M>(ref TJob copy, nint e512, nint e256, nint e128, ulong pass)
        where TJob : struct, ILaneWalk4, allows ref struct where M : struct, IMode
    {
        if (Vector512.IsHardwareAccelerated) copy.Walk<Lane512<float>, Lane512<int>, Lane512<long>, M>(0, e512, pass);
        if (Vector256.IsHardwareAccelerated) copy.Walk<Lane256<float>, Lane256<int>, Lane256<long>, M>(e512, e256, pass);
        if (Vector128.IsHardwareAccelerated) copy.Walk<Lane128<float>, Lane128<int>, Lane128<long>, M>(e256, e128, pass);
    }
}
