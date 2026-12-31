using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

// The lane kernel's other lane sizes (docs/plans/designs/lane-kernel.md, "Shape 8"): walks over lanes of 1, 2 and 8
// bytes, each width's vectors holding 64 / 32 / 8 rows at 512 bits, and the members their steps need. New interfaces
// and runners beside the 4-byte ones, not parameters of them: a tree more in the 4-byte runners' import moved their
// prologues and a loop's alignment (shape 5's lesson). Generated code only.

/// <summary>
/// A generated job's vector loop over 1-byte lanes (<see cref="LaneKernel.Run1{TJob}"/>): its body once, over the byte
/// lanes of a width and the sbyte lanes of the same width (its signed values and its masks), each width its own
/// instantiation (<see cref="ILaneWalk4"/>'s contract).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneWalk1
{
    /// <summary>The vectors of rows from <paramref name="i"/> to <paramref name="end"/>, in steps of <c>LB.Count</c> (<see cref="ILaneWalk4.Walk{LF, LI, LL, M}"/>).</summary>
    void Walk<LB, LSB, M>(nint i, nint end, ulong word) where LB : struct, ILane<LB, byte> where LSB : struct, ILane<LSB, sbyte> where M : struct, IMode;
}

/// <summary>A generated job's vector loop over 2-byte lanes (<see cref="LaneKernel.Run2{TJob}"/>): ushort and short lanes of a width.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneWalk2
{
    /// <summary>The vectors of rows from <paramref name="i"/> to <paramref name="end"/>, in steps of <c>LUS.Count</c>.</summary>
    void Walk<LUS, LS, M>(nint i, nint end, ulong word) where LUS : struct, ILane<LUS, ushort> where LS : struct, ILane<LS, short> where M : struct, IMode;
}

/// <summary>A generated job's vector loop over 8-byte lanes (<see cref="LaneKernel.Run8{TJob}"/>): double and long lanes of a width.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneWalk8
{
    /// <summary>The vectors of rows from <paramref name="i"/> to <paramref name="end"/>, in steps of <c>LD.Count</c>.</summary>
    void Walk<LD, LL, M>(nint i, nint end, ulong word) where LD : struct, ILane<LD, double> where LL : struct, ILane<LL, long> where M : struct, IMode;
}

/// <summary>A walk of 1-byte lanes in two forms (<see cref="ILaneForms4"/>): trees at 512 bits, masks as vectors at the others.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneForms1
{
    /// <summary>The 512-bit width's form of <see cref="ILaneWalk1.Walk{LB, LSB, M}"/>.</summary>
    void Trees<LB, LSB, M>(nint i, nint end, ulong word) where LB : struct, ILane<LB, byte> where LSB : struct, ILane<LSB, sbyte> where M : struct, IMode;

    /// <summary>The other widths' form of <see cref="ILaneWalk1.Walk{LB, LSB, M}"/>.</summary>
    void Vectors<LB, LSB, M>(nint i, nint end, ulong word) where LB : struct, ILane<LB, byte> where LSB : struct, ILane<LSB, sbyte> where M : struct, IMode;
}

/// <summary>A walk of 2-byte lanes in two forms (<see cref="ILaneForms4"/>).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneForms2
{
    /// <summary>The 512-bit width's form of <see cref="ILaneWalk2.Walk{LUS, LS, M}"/>.</summary>
    void Trees<LUS, LS, M>(nint i, nint end, ulong word) where LUS : struct, ILane<LUS, ushort> where LS : struct, ILane<LS, short> where M : struct, IMode;

    /// <summary>The other widths' form of <see cref="ILaneWalk2.Walk{LUS, LS, M}"/>.</summary>
    void Vectors<LUS, LS, M>(nint i, nint end, ulong word) where LUS : struct, ILane<LUS, ushort> where LS : struct, ILane<LS, short> where M : struct, IMode;
}

/// <summary>A walk of 8-byte lanes in two forms (<see cref="ILaneForms4"/>).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneForms8
{
    /// <summary>The 512-bit width's form of <see cref="ILaneWalk8.Walk{LD, LL, M}"/>.</summary>
    void Trees<LD, LL, M>(nint i, nint end, ulong word) where LD : struct, ILane<LD, double> where LL : struct, ILane<LL, long> where M : struct, IMode;

    /// <summary>The other widths' form of <see cref="ILaneWalk8.Walk{LD, LL, M}"/>.</summary>
    void Vectors<LD, LL, M>(nint i, nint end, ulong word) where LD : struct, ILane<LD, double> where LL : struct, ILane<LL, long> where M : struct, IMode;
}

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// The lane mask of the <see cref="Count"/> rows from <paramref name="first"/> of a word whose passing rows are the
    /// bits of <paramref name="rows"/>, for lanes of <typeparamref name="T"/>'s size (1, 2, 4 or 8 bytes: Interleaved's
    /// <c>Lanes8</c> to <c>Lanes64</c> at this width).
    /// </summary>
    static abstract TSelf Rows(ulong rows, int first);

#pragma warning disable CS1591 // each is the Vector512 / Vector256 / Vector128 operation of its name
    static abstract TSelf AddSaturate(TSelf a, TSelf b);
    static abstract TSelf SubtractSaturate(TSelf a, TSelf b);
    static abstract TSelf ShiftLeft(TSelf a, int count);
    static abstract TSelf ShiftRightLogical(TSelf a, int count);
    static abstract TSelf ShiftRightArithmetic(TSelf a, int count);
#pragma warning restore CS1591

    /// <summary>
    /// <paramref name="acc"/> - <paramref name="value"/> where <paramref name="x"/> == <paramref name="y"/>, else
    /// <paramref name="acc"/> (<see cref="AddWhereEqual"/>'s subtraction: the subtract masked by the comparison's mask
    /// register, where through a select it reaches it as an argument's temporary and is blended).
    /// </summary>
    static abstract TSelf SubtractWhereEqual(TSelf acc, TSelf value, TSelf x, TSelf y);

    /// <summary><paramref name="acc"/> - <paramref name="value"/> where <paramref name="x"/> &gt; <paramref name="y"/>, else <paramref name="acc"/> (<see cref="SubtractWhereEqual"/>).</summary>
    static abstract TSelf SubtractWhereGreaterThan(TSelf acc, TSelf value, TSelf x, TSelf y);

    /// <summary>
    /// <paramref name="a"/> * <paramref name="b"/> + <paramref name="c"/> rounded once, lanes of float or double
    /// (<c>Math.FusedMultiplyAdd</c>, the vector operation of that name: shape 9's Travel).
    /// </summary>
    static abstract TSelf FusedMultiplyAdd(TSelf a, TSelf b, TSelf c);

    /// <summary>a * b + c, rounded once where the hardware fuses them, twice elsewhere (FloatMode.Fast, D198).</summary>
    static abstract TSelf MultiplyAddEstimate(TSelf a, TSelf b, TSelf c);
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane512<T> Rows(ulong rows, int first) => new(Interleaved.LanesIn512<T>(rows, first));

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> AddSaturate(Lane512<T> a, Lane512<T> b) => new(Vector512.AddSaturate(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SubtractSaturate(Lane512<T> a, Lane512<T> b) => new(Vector512.SubtractSaturate(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> ShiftLeft(Lane512<T> a, int count) => new(a.V << count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> ShiftRightLogical(Lane512<T> a, int count) => new(a.V >>> count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> ShiftRightArithmetic(Lane512<T> a, int count) => new(a.V >> count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SubtractWhereEqual(Lane512<T> acc, Lane512<T> value, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.Equals(x.V, y.V), acc.V - value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> SubtractWhereGreaterThan(Lane512<T> acc, Lane512<T> value, Lane512<T> x, Lane512<T> y) =>
        new(Vector512.ConditionalSelect(Vector512.GreaterThan(x.V, y.V), acc.V - value.V, acc.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> FusedMultiplyAdd(Lane512<T> a, Lane512<T> b, Lane512<T> c) =>
        typeof(T) == typeof(float) ? new(Vector512.FusedMultiplyAdd(a.V.AsSingle(), b.V.AsSingle(), c.V.AsSingle()).As<float, T>())
        : new(Vector512.FusedMultiplyAdd(a.V.AsDouble(), b.V.AsDouble(), c.V.AsDouble()).As<double, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane512<T> MultiplyAddEstimate(Lane512<T> a, Lane512<T> b, Lane512<T> c) =>
        typeof(T) == typeof(float) ? new(Vector512.MultiplyAddEstimate(a.V.AsSingle(), b.V.AsSingle(), c.V.AsSingle()).As<float, T>())
        : new(Vector512.MultiplyAddEstimate(a.V.AsDouble(), b.V.AsDouble(), c.V.AsDouble()).As<double, T>());
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane256<T> Rows(ulong rows, int first)
    {
        ulong x = rows >> first;
        switch (Unsafe.SizeOf<T>())
        {
            case 1: return new(Interleaved.Lanes8In256(rows, first).As<sbyte, T>());
            case 2: return new(Interleaved.Lanes16In256(rows, first).As<short, T>());
            case 4:
            {
                var bits = Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128);
                return new(Vector256.Equals(Vector256.Create((int)x) & bits, bits).As<int, T>());
            }
            default:
            {
                var bits = Vector256.Create(1L, 2, 4, 8);
                return new(Vector256.Equals(Vector256.Create((long)x) & bits, bits).As<long, T>());
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> AddSaturate(Lane256<T> a, Lane256<T> b) => new(Vector256.AddSaturate(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SubtractSaturate(Lane256<T> a, Lane256<T> b) => new(Vector256.SubtractSaturate(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> ShiftLeft(Lane256<T> a, int count) => new(a.V << count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> ShiftRightLogical(Lane256<T> a, int count) => new(a.V >>> count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> ShiftRightArithmetic(Lane256<T> a, int count) => new(a.V >> count);
    // below 512 bits a difference under a mask is the value masked and subtracted: a select was a vpblendvb more than the
    // emitted loop, whose mask joins the pass (BrightenHoles under SSE, 1.03-1.14x; lane-kernel.md "Shape 8")
    // with AVX-512's mask registers at this width (AVX512VL) the select of the difference, a masked subtract under the
    // comparison's mask register (lane-kernel.md, "Shape 26": masked and subtracted, the mask left its register, vpmovm2b)
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SubtractWhereEqual(Lane256<T> acc, Lane256<T> value, Lane256<T> x, Lane256<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector256.ConditionalSelect(Vector256.Equals(x.V, y.V), acc.V - value.V, acc.V))
        : new(acc.V - (value.V & Vector256.Equals(x.V, y.V)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> SubtractWhereGreaterThan(Lane256<T> acc, Lane256<T> value, Lane256<T> x, Lane256<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector256.ConditionalSelect(Vector256.GreaterThan(x.V, y.V), acc.V - value.V, acc.V))
        : new(acc.V - (value.V & Vector256.GreaterThan(x.V, y.V)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> FusedMultiplyAdd(Lane256<T> a, Lane256<T> b, Lane256<T> c) =>
        typeof(T) == typeof(float) ? new(Vector256.FusedMultiplyAdd(a.V.AsSingle(), b.V.AsSingle(), c.V.AsSingle()).As<float, T>())
        : new(Vector256.FusedMultiplyAdd(a.V.AsDouble(), b.V.AsDouble(), c.V.AsDouble()).As<double, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane256<T> MultiplyAddEstimate(Lane256<T> a, Lane256<T> b, Lane256<T> c) =>
        typeof(T) == typeof(float) ? new(Vector256.MultiplyAddEstimate(a.V.AsSingle(), b.V.AsSingle(), c.V.AsSingle()).As<float, T>())
        : new(Vector256.MultiplyAddEstimate(a.V.AsDouble(), b.V.AsDouble(), c.V.AsDouble()).As<double, T>());
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane128<T> Rows(ulong rows, int first)
    {
        ulong x = rows >> first;
        switch (Unsafe.SizeOf<T>())
        {
            case 1: return new(Interleaved.Lanes8In128(rows, first).As<sbyte, T>());
            case 2: return new(Interleaved.Lanes16In128(rows, first).As<short, T>());
            case 4:
            {
                var bits = Vector128.Create(1, 2, 4, 8);
                return new(Vector128.Equals(Vector128.Create((int)x) & bits, bits).As<int, T>());
            }
            default:
            {
                var bits = Vector128.Create(1L, 2);
                return new(Vector128.Equals(Vector128.Create((long)x) & bits, bits).As<long, T>());
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> AddSaturate(Lane128<T> a, Lane128<T> b) => new(Vector128.AddSaturate(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SubtractSaturate(Lane128<T> a, Lane128<T> b) => new(Vector128.SubtractSaturate(a.V, b.V));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> ShiftLeft(Lane128<T> a, int count) => new(a.V << count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> ShiftRightLogical(Lane128<T> a, int count) => new(a.V >>> count);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> ShiftRightArithmetic(Lane128<T> a, int count) => new(a.V >> count);
    // with AVX-512's mask registers at this width (AVX512VL) the select of the difference, a masked subtract under the
    // comparison's mask register (lane-kernel.md, "Shape 26": masked and subtracted, the mask left its register, vpmovm2b)
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SubtractWhereEqual(Lane128<T> acc, Lane128<T> value, Lane128<T> x, Lane128<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector128.ConditionalSelect(Vector128.Equals(x.V, y.V), acc.V - value.V, acc.V))
        : new(acc.V - (value.V & Vector128.Equals(x.V, y.V)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> SubtractWhereGreaterThan(Lane128<T> acc, Lane128<T> value, Lane128<T> x, Lane128<T> y) =>
        LaneKernel.MaskRegisters<T>() ? new(Vector128.ConditionalSelect(Vector128.GreaterThan(x.V, y.V), acc.V - value.V, acc.V))
        : new(acc.V - (value.V & Vector128.GreaterThan(x.V, y.V)));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> FusedMultiplyAdd(Lane128<T> a, Lane128<T> b, Lane128<T> c) =>
        typeof(T) == typeof(float) ? new(Vector128.FusedMultiplyAdd(a.V.AsSingle(), b.V.AsSingle(), c.V.AsSingle()).As<float, T>())
        : new(Vector128.FusedMultiplyAdd(a.V.AsDouble(), b.V.AsDouble(), c.V.AsDouble()).As<double, T>());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> MultiplyAddEstimate(Lane128<T> a, Lane128<T> b, Lane128<T> c) =>
        typeof(T) == typeof(float) ? new(Vector128.MultiplyAddEstimate(a.V.AsSingle(), b.V.AsSingle(), c.V.AsSingle()).As<float, T>())
        : new(Vector128.MultiplyAddEstimate(a.V.AsDouble(), b.V.AsDouble(), c.V.AsDouble()).As<double, T>());
#pragma warning restore CS1591
}

public static partial class LaneKernel
{
    /// <summary>The whole vectors of 1-byte lanes of a run of <paramref name="rows"/> rows (64, 32, 16 rows a vector); returns the first row no vector took.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Run1<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk1, allows ref struct
    {
        nint e128 = Ends(rows, 4, out nint e512, out nint e256); // a vector of bytes holds the rows of four of 4-byte lanes
        if (e128 != 0) Walk1(job, e512, e256, e128);
        return e128;
    }

    /// <summary><see cref="Run1{TJob}"/> with the walks inlined into the caller (<see cref="RunInlined{TJob}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInlined1<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk1, allows ref struct
    {
        nint e128 = Ends(rows, 4, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        Widths1<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    /// <summary>A masked word's whole vectors of 1-byte lanes (<see cref="RunMasked{TJob}"/>): at 512 bits one vector is the word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunMasked1<TJob>(ref TJob job, ulong pass, nint rows) where TJob : struct, ILaneWalk1, allows ref struct
    {
        // a whole word is whole vectors at every width: the widest's walk alone, no width's ends computed or checked
        // (WordEnds, WholeWord1); the other widths' copy is made after it, so its fields are not stored to the frame on
        // the whole word's path too
        if (rows == 64 && Vector128.IsHardwareAccelerated)
        {
            var walk = job;
            WholeWord1(ref walk, pass);
            return 64;
        }
        var copy = job;
        nint e128 = WordEnds(rows, 64, out nint e512, out nint e256);
        Widths1<TJob, PassingRows>(ref copy, e512, e256, e128, pass);
        return e128;
    }

    /// <summary>The whole vectors of 2-byte lanes of a run (32, 16, 8 rows a vector); returns the first row no vector took.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Run2<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk2, allows ref struct
    {
        nint e128 = Ends(rows, 2, out nint e512, out nint e256);
        if (e128 != 0) Walk2(job, e512, e256, e128);
        return e128;
    }

    /// <summary><see cref="Run2{TJob}"/> with the walks inlined into the caller.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInlined2<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk2, allows ref struct
    {
        nint e128 = Ends(rows, 2, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        Widths2<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    /// <summary>A masked word's whole vectors of 2-byte lanes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunMasked2<TJob>(ref TJob job, ulong pass, nint rows) where TJob : struct, ILaneWalk2, allows ref struct
    {
        if (rows == 64 && Vector128.IsHardwareAccelerated)
        {
            var walk = job;
            WholeWord2(ref walk, pass);
            return 64;
        }
        var copy = job;
        nint e128 = WordEnds(rows, 32, out nint e512, out nint e256);
        Widths2<TJob, PassingRows>(ref copy, e512, e256, e128, pass);
        return e128;
    }

    /// <summary>The whole vectors of 8-byte lanes of a run (8, 4, 2 rows a vector); returns the first row no vector took.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint Run8<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk8, allows ref struct
    {
        nint e128 = Ends8(rows, out nint e512, out nint e256);
        if (e128 != 0) Walk8(job, e512, e256, e128);
        return e128;
    }

    /// <summary><see cref="Run8{TJob}"/> with the walks inlined into the caller.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInlined8<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk8, allows ref struct
    {
        nint e128 = Ends8(rows, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        Widths8<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    /// <summary>A masked word's whole vectors of 8-byte lanes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunMasked8<TJob>(ref TJob job, ulong pass, nint rows) where TJob : struct, ILaneWalk8, allows ref struct
    {
        if (rows == 64 && Vector128.IsHardwareAccelerated)
        {
            var walk = job;
            WholeWord8(ref walk, pass);
            return 64;
        }
        var copy = job;
        nint e128 = WordEnds(rows, 8, out nint e512, out nint e256);
        Widths8<TJob, PassingRows>(ref copy, e512, e256, e128, pass);
        return e128;
    }

    /// <summary>
    /// A mask of a masked word's write kept by its passing lanes (<c>mask &amp; pass</c>), the mask itself for a whole run:
    /// a select under it writes only the rows that pass, one and where <see cref="ILane{TSelf,T}.Keep{M}"/> of the select
    /// blended again (the vectors' form of a narrow step, lane-kernel.md "Shape 26"; through Keep's select against a zero
    /// the JIT saw no zero and blended).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static L Passing<L, T, M>(L pass, L mask) where L : struct, ILane<L, T> where T : unmanaged where M : struct, IMode =>
        typeof(M) == typeof(PassingRows) ? mask & pass : mask;

    /// <summary>
    /// The lanes a vector of rows from <paramref name="i"/> writes, for lanes of any size (<see cref="ILane{TSelf,T}.Rows"/>):
    /// every lane, or those of the rows of <paramref name="pass"/>; false when none passes (<see cref="Lanes{LI, M}"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool LanesOf<L, T, M>(ulong pass, nint i, out L lanes) where L : struct, ILane<L, T> where T : unmanaged where M : struct, IMode
    {
        lanes = default;
        if (typeof(M) != typeof(PassingRows)) return true;
        if (!AnyRow(pass, i, L.Count)) return false;
        lanes = L.Rows(pass, (int)i);
        return true;
    }

    /// <summary>
    /// Whether AVX-512's mask registers serve every width of lanes of <typeparamref name="T"/>'s size (AVX512VL, and BW
    /// for 1- and 2-byte lanes): then a comparison's mask stays a register at 256 and 128 bits too, and the fused
    /// SubtractWhere* members subtract under it (lane-kernel.md, "Shape 26"). A JIT-time constant once inlined.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool MaskRegisters<T>() => Unsafe.SizeOf<T>() <= 2 ? Avx512BW.VL.IsSupported : Avx512F.VL.IsSupported;

    /// <summary>The walk of 1-byte lanes in its two forms, picked by width (<see cref="Forms{TJob, LF, LI, LL, M}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Forms1<TJob, LB, LSB, M>(ref TJob job, nint i, nint end, ulong word) where TJob : struct, ILaneForms1, allows ref struct
        where LB : struct, ILane<LB, byte> where LSB : struct, ILane<LSB, sbyte> where M : struct, IMode
    {
        var walk = job;
        if (typeof(LB) == typeof(Lane512<byte>)) walk.Trees<LB, LSB, M>(i, end, word);
        else walk.Vectors<LB, LSB, M>(i, end, word);
    }

    /// <summary>
    /// The walk of 1-byte lanes whose step compares unsigned lanes in order more often than otherwise: the <c>Trees</c>
    /// form at 512 bits and, under AVX512VL, at 256 and 128 bits too. x64 has no VEX compare of unsigned bytes or shorts,
    /// so with AVX512VL such a comparison is a mask register at every width, and the <c>Vectors</c> form made each a vector
    /// (<c>vpmovm2b</c>); signed and equality compares have VEX forms into vectors, under which a tree's blend is a
    /// <c>vpblendvb</c> (Steady 1.09-1.14x, Rage 1.05-1.08x at 256 bits), so those steps keep
    /// <see cref="Forms1{TJob, LB, LSB, M}"/> (lane-kernel.md, "Shape 26"). The test is the intrinsic itself, which the
    /// importer folds, so the form not taken is never imported.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UnsignedForms1<TJob, LB, LSB, M>(ref TJob job, nint i, nint end, ulong word) where TJob : struct, ILaneForms1, allows ref struct
        where LB : struct, ILane<LB, byte> where LSB : struct, ILane<LSB, sbyte> where M : struct, IMode
    {
        var walk = job;
        if (typeof(LB) == typeof(Lane512<byte>) || Avx512BW.VL.IsSupported) walk.Trees<LB, LSB, M>(i, end, word);
        else walk.Vectors<LB, LSB, M>(i, end, word);
    }

    /// <summary>The walk of 2-byte lanes in its two forms, picked by width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Forms2<TJob, LUS, LS, M>(ref TJob job, nint i, nint end, ulong word) where TJob : struct, ILaneForms2, allows ref struct
        where LUS : struct, ILane<LUS, ushort> where LS : struct, ILane<LS, short> where M : struct, IMode
    {
        var walk = job;
        if (typeof(LUS) == typeof(Lane512<ushort>)) walk.Trees<LUS, LS, M>(i, end, word);
        else walk.Vectors<LUS, LS, M>(i, end, word);
    }

    /// <summary>The walk of 2-byte lanes whose step compares unsigned lanes in order (<see cref="UnsignedForms1{TJob, LB, LSB, M}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UnsignedForms2<TJob, LUS, LS, M>(ref TJob job, nint i, nint end, ulong word) where TJob : struct, ILaneForms2, allows ref struct
        where LUS : struct, ILane<LUS, ushort> where LS : struct, ILane<LS, short> where M : struct, IMode
    {
        var walk = job;
        if (typeof(LUS) == typeof(Lane512<ushort>) || Avx512BW.VL.IsSupported) walk.Trees<LUS, LS, M>(i, end, word);
        else walk.Vectors<LUS, LS, M>(i, end, word);
    }

    /// <summary>The walk of 8-byte lanes in its two forms, picked by width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Forms8<TJob, LD, LL, M>(ref TJob job, nint i, nint end, ulong word) where TJob : struct, ILaneForms8, allows ref struct
        where LD : struct, ILane<LD, double> where LL : struct, ILane<LL, long> where M : struct, IMode
    {
        var walk = job;
        if (typeof(LD) == typeof(Lane512<double>)) walk.Trees<LD, LL, M>(i, end, word);
        else walk.Vectors<LD, LL, M>(i, end, word);
    }

    /// <summary>
    /// A whole masked word, 64 rows, of 1-byte lanes: whole vectors at every width, so the widest width's walk alone (one
    /// vector at 512 bits, two at 256, four at 128). Through <see cref="WordEnds"/> a word at 256 bits computed the three
    /// widths' ends, broadcast the 128-bit walk's constants and checked its loop and the rows after it, every word (Rage's
    /// masked words 1.06-1.13x the emitted loops at 256 bits; lane-kernel.md, "Shape 28").
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WholeWord1<TJob>(ref TJob walk, ulong pass) where TJob : struct, ILaneWalk1, allows ref struct
    {
        if (Vector512.IsHardwareAccelerated) walk.Walk<Lane512<byte>, Lane512<sbyte>, PassingRows>(0, 64, pass);
        else if (Vector256.IsHardwareAccelerated) walk.Walk<Lane256<byte>, Lane256<sbyte>, PassingRows>(0, 64, pass);
        else walk.Walk<Lane128<byte>, Lane128<sbyte>, PassingRows>(0, 64, pass);
    }

    /// <summary><see cref="WholeWord1{TJob}"/> of 2-byte lanes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WholeWord2<TJob>(ref TJob walk, ulong pass) where TJob : struct, ILaneWalk2, allows ref struct
    {
        if (Vector512.IsHardwareAccelerated) walk.Walk<Lane512<ushort>, Lane512<short>, PassingRows>(0, 64, pass);
        else if (Vector256.IsHardwareAccelerated) walk.Walk<Lane256<ushort>, Lane256<short>, PassingRows>(0, 64, pass);
        else walk.Walk<Lane128<ushort>, Lane128<short>, PassingRows>(0, 64, pass);
    }

    /// <summary><see cref="WholeWord1{TJob}"/> of 8-byte lanes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WholeWord8<TJob>(ref TJob walk, ulong pass) where TJob : struct, ILaneWalk8, allows ref struct
    {
        if (Vector512.IsHardwareAccelerated) walk.Walk<Lane512<double>, Lane512<long>, PassingRows>(0, 64, pass);
        else if (Vector256.IsHardwareAccelerated) walk.Walk<Lane256<double>, Lane256<long>, PassingRows>(0, 64, pass);
        else walk.Walk<Lane128<double>, Lane128<long>, PassingRows>(0, 64, pass);
    }

    /// <summary>
    /// A masked word's ends at each width, its 512-bit vector <paramref name="perVector"/> rows (a power of two). A whole
    /// word, 64 rows, never comes here: it is whole vectors at every width and lane size, and the RunMasked runners walk
    /// it alone (<see cref="WholeWord1{TJob}"/>). Computing the three widths' ends cost 17 instructions a word where the emitted loop's guard is 5, and the
    /// 256 and 128-bit checks after the walk 5 more (MaskedNarrow's masked words, a step of one saturating sum: 1.04-1.08x
    /// slower until both went, lane-kernel.md "Shape 8").
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint WordEnds(nint rows, int perVector, out nint e512, out nint e256)
    {
        e512 = Vector512.IsHardwareAccelerated && rows >= perVector ? rows & ~(nint)(perVector - 1) : 0;
        e256 = Vector256.IsHardwareAccelerated && rows - e512 >= perVector / 2 ? rows - ((rows - e512) & (perVector / 2 - 1)) : e512;
        return Vector128.IsHardwareAccelerated && rows - e256 >= perVector / 4 ? rows - ((rows - e256) & (perVector / 4 - 1)) : e256;
    }

    // Ends of 8-byte lanes: 8, 4 and 2 rows a vector.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint Ends8(nint rows, out nint e512, out nint e256)
    {
        e512 = Vector512.IsHardwareAccelerated && rows >= 8 ? rows & ~(nint)7 : 0;
        e256 = Vector256.IsHardwareAccelerated && rows - e512 >= 4 ? rows - ((rows - e512) & 3) : e512;
        return Vector128.IsHardwareAccelerated && rows - e256 >= 2 ? rows - ((rows - e256) & 1) : e256;
    }

    // a whole run's walks, one call per run (Walk's reasons)
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Walk1<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneWalk1, allows ref struct =>
        Widths1<TJob, EveryRow>(ref copy, e512, e256, e128, 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Walk2<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneWalk2, allows ref struct =>
        Widths2<TJob, EveryRow>(ref copy, e512, e256, e128, 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Walk8<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneWalk8, allows ref struct =>
        Widths8<TJob, EveryRow>(ref copy, e512, e256, e128, 0);

    // Each width walks a copy of its own (as Forms1 / 2 / 8 and the RunMasked runners' whole word): where the JIT does
    // not inline Widths into the runner (RunInlined1 of Wake, Paint), the job comes by reference, and every store of
    // the loop to a column might write the column refs the walk reads from it, so the loop loaded them again per
    // vector (three loads of 20 instructions: Wake 1.18x the emitted loop with AVX2, lane-kernel.md "Shape 11"); a
    // local copy no store reaches keeps them in registers
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Widths1<TJob, M>(ref TJob copy, nint e512, nint e256, nint e128, ulong pass)
        where TJob : struct, ILaneWalk1, allows ref struct where M : struct, IMode
    {
        if (Vector512.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane512<byte>, Lane512<sbyte>, M>(0, e512, pass); }
        if (Vector256.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane256<byte>, Lane256<sbyte>, M>(e512, e256, pass); }
        if (Vector128.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane128<byte>, Lane128<sbyte>, M>(e256, e128, pass); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Widths2<TJob, M>(ref TJob copy, nint e512, nint e256, nint e128, ulong pass)
        where TJob : struct, ILaneWalk2, allows ref struct where M : struct, IMode
    {
        if (Vector512.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane512<ushort>, Lane512<short>, M>(0, e512, pass); }
        if (Vector256.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane256<ushort>, Lane256<short>, M>(e512, e256, pass); }
        if (Vector128.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane128<ushort>, Lane128<short>, M>(e256, e128, pass); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Widths8<TJob, M>(ref TJob copy, nint e512, nint e256, nint e128, ulong pass)
        where TJob : struct, ILaneWalk8, allows ref struct where M : struct, IMode
    {
        if (Vector512.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane512<double>, Lane512<long>, M>(0, e512, pass); }
        if (Vector256.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane256<double>, Lane256<long>, M>(e512, e256, pass); }
        if (Vector128.IsHardwareAccelerated) { var walk = copy; walk.Walk<Lane128<double>, Lane128<long>, M>(e256, e128, pass); }
    }
}
