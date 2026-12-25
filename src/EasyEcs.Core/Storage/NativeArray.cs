using System;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace EasyEcs;

/// <summary>
/// An array of unmanaged <typeparamref name="T"/> on a block of a <see cref="NativeColumns"/> (mimalloc, or the pinned
/// heap where it does not load): the entity rows of a table, the free ids, a snapshot's copies. The surface of the
/// <c>T[]</c> it replaces (an indexer, <see cref="Length"/>, spans), the address and length held inline, so a read
/// costs what an array's does. Its memory follows the block's rules: a resize retires the old block, freed once no
/// pass runs; the owner's <c>Dispose</c> or finalizer frees the rest. Default: no array (<see cref="IsNull"/>).
/// </summary>
internal readonly unsafe struct NativeArray<T> where T : unmanaged
{
    /// <summary>The block holding the elements (kept alive here), null for no array.</summary>
    public readonly ColumnBlock Block;

    /// <summary>Element 0.</summary>
    public readonly T* Data;

    /// <summary>The elements the block holds.</summary>
    public readonly int Length;

    private NativeArray(ColumnBlock block, int length)
    {
        Block = block;
        Data = (T*)block.Rows;
        Length = length;
    }

    /// <summary>The array of <paramref name="length"/> elements at <paramref name="data"/>, the rows of <paramref name="block"/> (its parts kept apart, <see cref="World.HotFields"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal NativeArray(ColumnBlock block, T* data, int length)
    {
        Block = block;
        Data = data;
        Length = length;
    }

    /// <summary><paramref name="length"/> zeroed elements of <paramref name="owner"/>'s; <paramref name="sized"/> as in <see cref="NativeColumns.Allocate"/>.</summary>
    public static NativeArray<T> Allocate(NativeColumns owner, int length, bool sized = false) =>
        new(owner.Allocate((nint)length * sizeof(T), sized), length);

    /// <summary><see cref="Allocate"/> with <paramref name="lead"/> zeroed bytes before element 0, for what belongs to the whole array; a resize keeps them.</summary>
    public static NativeArray<T> AllocateAfter(NativeColumns owner, int lead, int length) =>
        After(owner.Allocate(lead + (nint)length * sizeof(T), false), lead, length);

    private static NativeArray<T> After(ColumnBlock block, nint lead, int length) => new(block, (T*)(block.Rows + lead), length);

    /// <summary>
    /// A copy with <paramref name="length"/> elements: those that fit copied, the rest zero; this array's block retired
    /// (<see cref="NativeColumns.Resize"/>). A null array gives a new one.
    /// </summary>
    public NativeArray<T> Resized(NativeColumns owner, int length, bool sized = false)
    {
        if (Block == null) return Allocate(owner, length, sized);
        nint lead = (nint)Data - Block.Rows; // 0 but for AllocateAfter
        return After(owner.Resize(Block, lead + (nint)length * sizeof(T), sized), lead, length);
    }

    /// <summary>The array of <paramref name="block"/> (a spare of this element type: its bytes are whole elements).</summary>
    public static NativeArray<T> Of(ColumnBlock block) => new(block, (int)(block.Bytes / sizeof(T)));

    /// <summary>Whether there is no array (the default value).</summary>
    public bool IsNull
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Block == null;
    }

    /// <summary>Element <paramref name="index"/>; throws past <see cref="Length"/>, as an array does.</summary>
    public ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if ((uint)index >= (uint)Length) ThrowIndex();
            return ref Data[index];
        }
    }

    /// <summary>Element 0 by reference (no check: callers index it within <see cref="Length"/>).</summary>
    public ref T Ref0
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ref *Data;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan() => new(Data, Length);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan(int start) => AsSpan().Slice(start);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan(int start, int length) => AsSpan().Slice(start, length);

    /// <summary>Fault its pages in now, keeping its values (a reservation: <see cref="HugePages.Populate(byte*, nint)"/>).</summary>
    public void Populate()
    {
        if (Block != null) HugePages.Populate((byte*)Data, (nint)Length * sizeof(T));
    }

    /// <summary>The block goes to its owner's retired ones (freed once no pass runs).</summary>
    public void Retire() => Block?.Retire();

    // Throw-only, without NoInlining (Entity.ThrowStale): the JIT then sees it never returns and keeps it out of the
    // caller's register allocation. With NoInlining it was a call the JIT took to return, inside the caller's loop:
    // the caller-saved registers were clobbered there, so a pair loop reading the neighbor's Entity per pair kept its
    // column refs on the stack (PairsBenchmark.GeneratedRows 1.14-1.21x the T[] it replaced).
    [DoesNotReturn]
    private static void ThrowIndex() => throw new IndexOutOfRangeException();
}
