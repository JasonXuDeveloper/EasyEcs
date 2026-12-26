using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

/// <summary>
/// The rows a generated vector loop sends to the method at a vector with a lane that takes a cold branch: that vector's,
/// and from the third bail in a row on, 4, 16, up to 1,024 vectors', the others untried. A vector tried costs its lanes and
/// the mispredicted ways out of the loop and back, which a branch most rows take would pay for nothing (about 3 % over
/// 100,000 rows that all take it, with 64 at most); the most is four times the rows that took it before, so rows that
/// stop taking it lose little. A bail after vectors the loop ran itself
/// takes one step back, so a branch one row in ten takes stays near the most, and one in a hundred near none (there an
/// untried vector is a loss: most hold no such row). Where the next bail is tells the two apart: the loop's own vectors
/// keep no count.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct ColdRows
{
    /// <summary>The vectors a loop over elements must hold for its cold branches' vector form: fewer cost less as written.</summary>
    public const int Least = 4;

    private nint _end; // of the rows the method ran last: -1 when it ran its run's last ones, 0 before the first
    private int _step; // the bails in a row, one less for each that was not

    /// <summary>
    /// The end of the rows the method runs from row <paramref name="i"/>, whose vector of <paramref name="count"/> rows
    /// has a lane in a cold branch, of a run of <paramref name="rows"/>. The job keeps one for all its runs, so short ones
    /// (a table of few rows, a word of 64) go on from the last one's step. Inlined into the method that runs the
    /// rows, itself a call out of the vector loop.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint End(nint i, nint count, nint rows)
    {
        _step = _end == (i == 0 ? -1 : i) ? Math.Min(_step + 1, 7) : Math.Max(_step - 1, 0);
        nint vectors = _step < 3 ? 1 : (nint)1 << 2 * (_step - 2); // 4, 16, 64, 256, 1,024
        nint end = Math.Min(i + vectors * count, rows);
        _end = end == rows ? -1 : end;
        return end;
    }

    /// <summary>
    /// <see cref="End"/> for a loop over elements whose vector form, over lanes of <typeparamref name="T"/>, stopped at
    /// element <paramref name="i"/> of <paramref name="end"/>: where the loop as written hands back to it. Fewer elements
    /// than <see cref="Least"/> vectors are the last ones: all of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Stop<T>(int i, int end) => end - i < Least * Vector<T>.Count ? end
        : (int)End(i, Vector512.IsHardwareAccelerated ? Vector512<T>.Count : Vector<T>.Count, end);
}
