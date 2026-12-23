using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

/// <summary>
/// The walk over a run's rows of a job whose every write is under a vector type's <c>!=</c> of two whole columns of 2 or 4
/// floats (a <c>Vector2</c>'s, a <c>Vector4</c>'s), below AVX-512: the rows compared as they lie, 32 bytes a vector, equal
/// ones left out, the others handed out in blocks that run untested (<see cref="Next"/>). For generated code only
/// (SystemGenerator.RowTest; lane-kernel.md, "Shape 33" and "Shape 35").
/// </summary>
/// <remarks>
/// A block runs the method, a compare and a branch a row, which nothing beats while the branch is predicted (rows that all
/// change), or, where rows that differ and rows that do not mix, the vector loop, which computes every row. The walk
/// samples the rows of a block to tell them apart, but only once blocks have grown: rows that rarely differ, and short
/// runs, take one block of the method and pay for no sample.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public ref struct RowBlocks
{
    /// <summary>
    /// The rows of the first block from a row that differs. Each block is a test, a call and a mispredicted exit: rows that
    /// change every pass, 1,000 of them, cost 12-24 % more in blocks of 16 and nothing measurable in blocks of 256. A row
    /// that changes among equal ones costs at most this many rows of the method.
    /// </summary>
    internal const int First = 256;

    /// <summary>The most rows of a block, reached by blocks four times the one before: what one sample decides.</summary>
    internal const int Last = 4096;

    /// <summary>The equal rows the tests before a block left out that make it a first one again.</summary>
    internal const int Stretch = 32;

    /// <summary>
    /// The blocks of <see cref="First"/> rows after a sample of rows that differ too rarely for the vector loop, which run
    /// without one: a sample costs about a twentieth of such a block. The blocks stay small there. In blocks of 4,096 the
    /// predictor, which can learn the branches of 10,000 rows of which a tenth differ, learned fewer of them (Follow, 6-20 %
    /// slower; lane-kernel.md, "Shape 35").
    /// </summary>
    internal const int Unsampled = 7;

    /// <summary>The rows a sample reads.</summary>
    internal const int Sampled = 64;

    /// <summary>
    /// The sampled rows of the rarer kind (differing or equal) from which the vector loop runs, for a method writing one
    /// lane a row: a misprediction costs about what that loop costs over the method in 20 rows. A method writing
    /// several lanes takes <see cref="MixingWide"/>: its loop loads, blends and stores each of them, of every row, and at
    /// one differing row in ten it ran 1.5-1.9x the method.
    /// </summary>
    internal const int Mixing = 4;

    /// <summary><see cref="Mixing"/> of a method writing several lanes a row.</summary>
    internal const int MixingWide = 16;

    private readonly ref float _left, _right;
    private readonly nint _rows;
    private readonly int _shift; // a row's lanes, as a power of two
    private readonly int _mixing;
    private int _unsampled; // blocks left without a sample
    private nint _tested, _block; // rows

    /// <summary>
    /// The rows from <paramref name="i"/> to <paramref name="rows"/> of the columns <paramref name="left"/> and
    /// <paramref name="right"/> (each at row 0), <paramref name="lanes"/> floats a row: 2 or 4; <paramref name="wide"/>:
    /// the method writes several lanes a row.
    /// </summary>
    public RowBlocks(ref float left, ref float right, int lanes, bool wide, nint i, nint rows)
    {
        _left = ref left;
        _right = ref right;
        _shift = lanes == 4 ? 2 : 1;
        _mixing = wide ? MixingWide : Mixing;
        _rows = rows;
        _tested = i;
    }

    /// <summary>
    /// The next block: <paramref name="i"/> moves past rows that are equal, to the vector holding the next one that differs, and
    /// the rows from there to <paramref name="stop"/> run untested, <paramref name="mixed"/> by the vector loop (then at
    /// least <see cref="Sampled"/> of them), else by the method. The caller sets <paramref name="i"/> after the rows it ran.
    /// </summary>
    /// <returns>False when no vector of rows is left that differs: <paramref name="i"/> is after the last whole vector.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool Next(scoped ref nint i, out nint stop, out bool mixed)
    {
        ref float left = ref _left, right = ref _right;
        nint lane = i << _shift, end = (_rows << _shift) - Vector256<float>.Count;
        while (lane <= end && Vector256.EqualsAll(Vector256.LoadUnsafe(ref left, (nuint)lane), Vector256.LoadUnsafe(ref right, (nuint)lane))) lane += Vector256<float>.Count;
        nint at = lane >> _shift;
        i = at;
        stop = at;
        mixed = false;
        if (lane > end) return false;

        nint block = First;
        if (at - _tested < Stretch && _block != 0 && --_unsampled < 0)
        {
            block = Math.Min(_block * 4, Last);
            if (_rows - at >= Sampled)
            {
                int differing = Differing(ref Unsafe.Add(ref left, lane), ref Unsafe.Add(ref right, lane));
                if (differing < _mixing) (block, _unsampled) = (First, Unsampled);
                else mixed = Sampled - differing >= _mixing;
            }
        }

        _block = block;
        stop = _tested = Math.Min(at + block, _rows);
        return true;
    }

    /// <summary>
    /// How many of the <see cref="Sampled"/> rows at <paramref name="left"/> and <paramref name="right"/> differ, read
    /// without a branch a row; all of them when the first 16 (32 of 2 lanes) do, so that rows that change every pass pay
    /// for a quarter of the sample: read whole, it was a tenth of a run of 1,000 such rows.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // its registers saved only by the blocks that sample
    private readonly int Differing(ref float left, ref float right)
    {
        int equal = 0;
        for (nuint at = 0; at < (nuint)(Sampled << _shift); at += 64)
        {
            ulong lanes = 0; // a bit a lane: 64 lanes, 8 vectors
            for (int k = 0; k < 64; k += Vector256<float>.Count)
                lanes |= (ulong)Vector256.Equals(Vector256.LoadUnsafe(ref left, at + (nuint)k), Vector256.LoadUnsafe(ref right, at + (nuint)k)).ExtractMostSignificantBits() << k;
            // a row is equal where all its lanes are: their and, in the row's first bit
            lanes &= lanes >> 1;
            if (_shift == 2) lanes &= lanes >> 2;
            equal += BitOperations.PopCount(lanes & (_shift == 2 ? 0x1111_1111_1111_1111ul : 0x5555_5555_5555_5555ul));
            if (equal == 0) return Sampled;
        }

        return Sampled - equal;
    }
}
