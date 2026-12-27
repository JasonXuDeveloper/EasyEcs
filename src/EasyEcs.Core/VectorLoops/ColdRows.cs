using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace EasyEcs;

/// <summary>
/// The rows a generated vector loop sends to the method at a vector with a lane that takes a cold branch: that vector's,
/// and from the third bail in a row on, 4, 16, up to 1,024 vectors', the others untried. A vector tried costs its lanes and
/// the mispredicted ways out of the loop and back, which a branch most rows take would pay for nothing; the most is four
/// times the rows that took it before, so rows that stop taking it lose little. A bail after vectors the loop ran itself
/// takes one step back, so a branch one row in ten takes stays near the most, and one in a hundred near none (there an
/// untried vector is a loss: most hold no such row). Where the next bail is tells the two apart: the loop's own vectors
/// keep no count.
/// <para>
/// One is static per job (and per loop over elements), so what rows did is kept from pass to pass: of 1,024 vectors, the rows the
/// method has still to run when a run ends are the next pass's first (where they are the whole run, before its loop makes a vector), and rows that bailed
/// <see cref="Settled"/> times in a row run the method for <see cref="Passes"/> passes. (One vector of 512 bits a pass
/// had the scalar pass after it take 8 to 10 % longer: D189.) It is kept by where the rows lie, not one for
/// the job: a table whose rows all take the branch says nothing of the next table's, or of another world's.
/// </para>
/// <para>
/// Threads and worlds read and write it without a lock. Both forms of a loop give the same result, and
/// <see cref="End{T}"/> reads each value once, so a stale or mixed entry only has rows run in the slower form. An entry
/// is written at a bail and while its rows rest, never by a loop whose vectors all run, and has a cache line's length.
/// </para>
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct ColdRows
{
    /// <summary>
    /// The vectors a loop over elements must hold for its cold branches' vector form: fewer cost less as written. With 4, a table
    /// with holes (runs of about ten rows) had the few runs past it pay a mispredicted branch and a call each: 1.04 times the
    /// loop alone where one row in ten takes the branch (D189).
    /// </summary>
    public const int Least = 8;

    /// <summary>The passes over rows that all take the branch between two that try a vector.</summary>
    internal const int Passes = 64;

    /// <summary>The bails in a row after which rows rest for <see cref="Passes"/>: 1,024 vectors tried and lost nine times, which one row in thirty almost never does.</summary>
    internal const int Settled = 16;

    private const int Most = 7; // the step of 1,024 vectors
    private const int RegionBits = 16; // rows within 64 KB share an entry: the words of a table with holes, small tables

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct Entry
    {
        [FieldOffset(0)] internal nuint Region; // the address of the run's first row, >> RegionBits: only compared
        [FieldOffset(8)] internal nint Left; // the rows the method runs before the next vector is tried
        [FieldOffset(16)] internal nint End; // of the rows the method ran last: -1 when it ran its run's last ones
        [FieldOffset(24)] internal int Step; // the bails in a row, one less for each that was not
    }

    [InlineArray(16)]
    private struct Entries
    {
        private Entry _entry;
    }

    /// <summary>Which entries hold rows still to run by the method, a bit each: alone in a cache line's length, as every word of a table with holes reads it.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct Holding
    {
        [FieldOffset(32)] internal int Bits;
    }

    private Entries _entries;
    private Holding _holding;

    /// <summary>
    /// Whether the method runs all <paramref name="rows"/> of the run starting at <paramref name="first"/>, which it then does without
    /// asking <see cref="End{T}"/>. One compare where no rows rest: a word of 64 rows is four vectors, and finding its entry
    /// took 5 to 11 % of their time.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Rests<T>(ref T first, nint rows)
    {
        if (_holding.Bits == 0) return false;
        nuint region = Region(ref first);
        ref var entry = ref Of(region);
        nint left = entry.Left;
        if (left < rows || entry.Region != region) return false;
        Ran(region, ref entry, left - rows, -1);
        return true;
    }

    /// <summary>
    /// The end of the rows the method runs from row <paramref name="i"/>, whose vector of <paramref name="count"/> rows
    /// has a lane in a cold branch of a run of <paramref name="rows"/> starting at <paramref name="first"/>. Inlined into the method that runs the rows, itself a
    /// call out of the vector loop.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public nint End<T>(ref T first, nint i, nint count, nint rows)
    {
        nuint region = Region(ref first);
        ref var entry = ref Of(region);
        if (entry.Region != region) entry = new Entry { Region = region }; // no bail in a row: End is 0, a run's first row -1
        nint left = entry.Left;
        if (left <= 0)
        {
            int step = entry.Step;
            step = entry.End == (i == 0 ? -1 : i) ? Math.Min(step + 1, Settled) : Math.Max(Math.Min(step, Most) - 1, 0);
            entry.Step = step;
            // 4, 16, 64, 256, 1,024 vectors, of which only the last go on in the next run: where one row in a hundred takes the
            // branch three or four bails in a row are chance, and in words of 64 rows their skips would cost untried words
            if (step < Most) left = Math.Min(step < 3 ? count : count << 2 * (step - 2), rows - i);
            else if (step < Settled) left = Math.Min(count << 2 * (Most - 2), Passes * rows);
            else left = rows - i + (Passes - 1) * rows; // to the end of a pass: a remainder would have the next one try a vector
        }

        nint end = Math.Min(i + left, rows);
        Ran(region, ref entry, left - (end - i), end == rows ? -1 : end);
        return end;
    }

    /// <summary>The method runs rows up to <paramref name="end"/>, <paramref name="left"/> more to go. The entry's bit is written only as it changes; one lost to another thread's is put right by the entry's next rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Ran(nuint region, ref Entry entry, nint left, nint end)
    {
        entry.Left = left;
        entry.End = end;
        int bit = 1 << Index(region);
        if ((_holding.Bits & bit) != 0 != left > 0) _holding.Bits ^= bit;
    }

    /// <summary>
    /// <see cref="End{T}"/> for a loop over elements whose vector form, over lanes of <typeparamref name="TLane"/>, stopped at
    /// element <paramref name="i"/> of <paramref name="end"/>: where the loop as written hands back to it. Fewer elements
    /// than <see cref="Least"/> vectors are the last ones: all of them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Stop<TLane, T>(ref T first, int i, int end) => end - i < Least * Vector<TLane>.Count ? end
        : (int)End(ref first, i, Vector512.IsHardwareAccelerated ? Vector512<TLane>.Count : Vector<TLane>.Count, end);

    private static unsafe nuint Region<T>(ref T first) => (nuint)Unsafe.AsPointer(ref first) >> RegionBits;

    [UnscopedRef]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref Entry Of(nuint region) => // in range: 4 bits
        ref Unsafe.Add(ref Unsafe.As<Entries, Entry>(ref _entries), Index(region));

    private static int Index(nuint region) => (int)((region ^ region >> 4 ^ region >> 8) & 15);
}
