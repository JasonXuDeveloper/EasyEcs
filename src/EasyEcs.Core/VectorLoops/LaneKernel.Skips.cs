using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

// The lane kernel's skip (docs/plans/designs/lane-kernel.md, "Shape 34"): a walk whose every write is under one
// comparison (the method's last statement an if without an else, Kernel.Code.Skip) writes nothing in a vector no lane of
// which passes it. Leaving such a vector is a branch on data: a win where rows rarely pass, a misprediction every other
// vector where they pass at random, and the pass rate is not in the code. So a long run tunes itself: it tests vectors
// until one passes, runs the walk on a block of vectors untested, and tests again; blocks grow while the tests between
// them skip little, so a run that passes often makes a handful of tests in all. Generated code only.

/// <summary>
/// A generated job's walk (<see cref="ILaneWalk4"/>) that writes nothing in a vector no lane of which passes its
/// comparison: <see cref="Passing{LF, LI, LL}"/> finds the next vector that writes.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ILaneSkips4 : ILaneWalk4
{
    /// <summary>
    /// The first lane of the first vector from <paramref name="i"/> (in steps of <c>LF.Count</c>) with a lane that passes
    /// the comparison every write of the walk is under; <paramref name="end"/> when none does. It loads the comparison's
    /// operands alone.
    /// </summary>
    nint Passing<LF, LI, LL>(nint i, nint end)
        where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where LL : struct, ILane<LL, long>;
}

/// <summary>
/// The skip of a job's masked words, tuned as <see cref="LaneKernel.NextBlock"/> tunes a whole run's: a word holds 4 to 16
/// vectors, too few to tune within, so the job carries the state from word to word and a block is words. A copy of the
/// job (a parallel pass's chunk) goes on from its own.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct LaneSkips
{
    private const int Pays = 8, First = 128, Most = 1 << 20; // words: a whole run's 64 and 1,024 vectors at 256 bits

    private int _untested; // the words left to run untested, this one included
    private int _block;    // the last block's words
    private int _skipped;  // the words tested since it
    private bool _passed;  // the last word tested had a row that passes

    /// <summary>
    /// Whether the vectors of this word are tested for rows that pass: read from the job at each vector, whose address the
    /// walk holds anyway (a local took a register, and a column's address went to the frame: 5-15 % with AVX2).
    /// </summary>
    public readonly bool Testing
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] get => _untested == 0;
    }

    /// <summary>
    /// The next word: after one that had a row that passes, a block of words runs untested. No call anywhere: one in the
    /// walk over words keeps its vectors and counters in the frame.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Word()
    {
        if (_passed)
        {
            _untested = _block = _skipped > Pays ? Pays : _block == 0 ? First : _block < Most ? _block * 4 : _block;
            _skipped = 0;
            _passed = false;
            return;
        }

        if (_untested > 0 && --_untested > 0) return;
        _skipped++;
    }

    /// <summary>A tested vector had a row that passes: one store, in the vector loop.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Passed() => _passed = true;
}

public static partial class LaneKernel
{
    /// <summary>A block's vectors, run untested from one that passed, once the tests before it skipped enough (<see cref="SkipPays"/>).</summary>
    private const int SkipBlock = 64;

    /// <summary>
    /// The skipped vectors that pay for a test phase: its branches (into a block, out of it) are mispredicted, about 60
    /// cycles, against a cycle or so saved a vector. Tests that skipped fewer grow the next block (<see cref="SkipGrowth"/>).
    /// </summary>
    private const int SkipPays = 64;

    /// <summary>What a block grows by where the tests before it skipped little.</summary>
    private const int SkipGrowth = 4;

    /// <summary>
    /// The block a run starts from as if it had just run: rows that pass within the run's first tests run a block of
    /// <see cref="SkipFrom"/> vectors, so a run that passes often tests once or twice in all.
    /// </summary>
    public const int SkipStart = SkipFrom / SkipGrowth;

    /// <summary>A run of fewer vectors than this takes the walk alone: a test phase would be more than 1-2 % of it.</summary>
    private const int SkipFrom = 1024;

    /// <summary>
    /// Whether a run of <paramref name="lanes"/> 4-byte lanes is long enough to test for vectors that write nothing
    /// (<see cref="RunSkipping{TJob}"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Skips(nint lanes) =>
        lanes >= SkipFrom * (Vector512.IsHardwareAccelerated ? 16 : Vector256.IsHardwareAccelerated ? 8 : 4);

    /// <summary>
    /// <see cref="RunFlat{TJob}"/> of a long run (<see cref="Skips"/>) of a job most of whose vectors may write nothing: at
    /// the widest width, vectors are tested until one passes, then a block runs untested (<see cref="NextBlock"/>); the
    /// vectors the widest width leaves run as they do there. A call per run, so that the runner's inlined walk of the
    /// shorter runs stays as it is.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunSkipping<TJob>(ref TJob job, nint lanes, int fields) where TJob : struct, ILaneSkips4, allows ref struct
    {
        nint e128 = Ends(lanes, fields, out nint e512, out nint e256);
        WalkSkipping(job, e512, e256, e128);
        return e128;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WalkSkipping<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneSkips4, allows ref struct
    {
        if (Vector512.IsHardwareAccelerated)
        {
            Blocks<TJob, Lane512<float>, Lane512<int>, Lane512<long>>(ref copy, e512);
            copy.Walk<Lane256<float>, Lane256<int>, Lane256<long>, EveryRow>(e512, e256, 0);
            copy.Walk<Lane128<float>, Lane128<int>, Lane128<long>, EveryRow>(e256, e128, 0);
        }
        else if (Vector256.IsHardwareAccelerated)
        {
            Blocks<TJob, Lane256<float>, Lane256<int>, Lane256<long>>(ref copy, e256);
            copy.Walk<Lane128<float>, Lane128<int>, Lane128<long>, EveryRow>(e256, e128, 0);
        }
        else if (Vector128.IsHardwareAccelerated) Blocks<TJob, Lane128<float>, Lane128<int>, Lane128<long>>(ref copy, e128);
    }

    // The second loop around the walk: the walk's own loop, unchanged, over each block.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Blocks<TJob, LF, LI, LL>(ref TJob copy, nint end) where TJob : struct, ILaneSkips4, allows ref struct
        where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where LL : struct, ILane<LL, long>
    {
        nint i = 0, block = SkipStart;
        while (true)
        {
            nint tested = i;
            i = copy.Passing<LF, LI, LL>(i, end);
            if (i >= end) return;
            block = NextBlock(block, (i - tested) / LF.Count);
            nint stop = end - i > block * LF.Count ? i + block * LF.Count : end;
            copy.Walk<LF, LI, LL, EveryRow>(i, stop, 0);
            i = stop;
        }
    }

    /// <summary>
    /// The vectors to run untested from one that passed, after a block of <paramref name="block"/> vectors and
    /// <paramref name="skipped"/> vectors the tests since then left out (the emitted loops' too, SystemGenerator.VectorLoops).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint NextBlock(nint block, nint skipped) => skipped >= SkipPays ? SkipBlock : block * SkipGrowth;
}

public partial interface ILane<TSelf, T>
{
    /// <summary>Whether a lane of <paramref name="x"/> is greater than its lane of <paramref name="y"/> (the vector operation <c>GreaterThanAny</c>).</summary>
    static abstract bool AnyGreaterThan(TSelf x, TSelf y);

    /// <summary>Whether a lane of <paramref name="x"/> is greater than or equal to its lane of <paramref name="y"/> (<c>GreaterThanOrEqualAny</c>).</summary>
    static abstract bool AnyGreaterThanOrEqual(TSelf x, TSelf y);

    /// <summary>Whether a lane of <paramref name="x"/> equals its lane of <paramref name="y"/> (<c>EqualsAny</c>).</summary>
    static abstract bool AnyEqual(TSelf x, TSelf y);

    /// <summary>Whether every lane of <paramref name="x"/> is greater than its lane of <paramref name="y"/> (<c>GreaterThanAll</c>).</summary>
    static abstract bool AllGreaterThan(TSelf x, TSelf y);

    /// <summary>Whether every lane of <paramref name="x"/> is greater than or equal to its lane of <paramref name="y"/> (<c>GreaterThanOrEqualAll</c>).</summary>
    static abstract bool AllGreaterThanOrEqual(TSelf x, TSelf y);

    /// <summary>Whether every lane of <paramref name="x"/> equals its lane of <paramref name="y"/> (<c>EqualsAll</c>).</summary>
    static abstract bool AllEqual(TSelf x, TSelf y);
}

public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyGreaterThan(Lane512<T> x, Lane512<T> y) => Vector512.GreaterThanAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyGreaterThanOrEqual(Lane512<T> x, Lane512<T> y) => Vector512.GreaterThanOrEqualAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyEqual(Lane512<T> x, Lane512<T> y) => Vector512.EqualsAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllGreaterThan(Lane512<T> x, Lane512<T> y) => Vector512.GreaterThanAll(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllGreaterThanOrEqual(Lane512<T> x, Lane512<T> y) => Vector512.GreaterThanOrEqualAll(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllEqual(Lane512<T> x, Lane512<T> y) => Vector512.EqualsAll(x.V, y.V);
#pragma warning restore CS1591
}

public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyGreaterThan(Lane256<T> x, Lane256<T> y) => Vector256.GreaterThanAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyGreaterThanOrEqual(Lane256<T> x, Lane256<T> y) => Vector256.GreaterThanOrEqualAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyEqual(Lane256<T> x, Lane256<T> y) => Vector256.EqualsAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllGreaterThan(Lane256<T> x, Lane256<T> y) => Vector256.GreaterThanAll(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllGreaterThanOrEqual(Lane256<T> x, Lane256<T> y) => Vector256.GreaterThanOrEqualAll(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllEqual(Lane256<T> x, Lane256<T> y) => Vector256.EqualsAll(x.V, y.V);
#pragma warning restore CS1591
}

public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyGreaterThan(Lane128<T> x, Lane128<T> y) => Vector128.GreaterThanAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyGreaterThanOrEqual(Lane128<T> x, Lane128<T> y) => Vector128.GreaterThanOrEqualAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AnyEqual(Lane128<T> x, Lane128<T> y) => Vector128.EqualsAny(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllGreaterThan(Lane128<T> x, Lane128<T> y) => Vector128.GreaterThanAll(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllGreaterThanOrEqual(Lane128<T> x, Lane128<T> y) => Vector128.GreaterThanOrEqualAll(x.V, y.V);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool AllEqual(Lane128<T> x, Lane128<T> y) => Vector128.EqualsAll(x.V, y.V);
#pragma warning restore CS1591
}
