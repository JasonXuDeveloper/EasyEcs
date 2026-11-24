using System;
using System.Runtime.CompilerServices;
using System.Runtime.ConstrainedExecution;
using System.Runtime.InteropServices;

namespace EasyEcs;

/// <summary>
/// An unmanaged column's rows: <see cref="Bytes"/> at <see cref="Rows"/>, a 64-byte aligned address that stays put for
/// the block's life. A native block from mimalloc (<see cref="NativeBlocks"/>) owned by its world's
/// <see cref="NativeColumns"/>, or, where mimalloc is not loaded, a pinned array with a line of slack (the pinned
/// object heap never moves it). Readers take <see cref="Rows"/> either way (<see cref="Archetype.Row0{T}"/>): one load,
/// no array header or alignment arithmetic.
/// </summary>
internal sealed unsafe class ColumnBlock
{
    /// <summary>Row 0, on a cache line.</summary>
    public readonly nint Rows;

    /// <summary>The bytes of the rows (capacity × row size); nothing past them is the column's.</summary>
    public readonly nint Bytes;

    /// <summary>The world's owner of native blocks; null for a pinned block.</summary>
    public readonly NativeColumns Owner;

    /// <summary>The pinned array holding the rows (kept alive here), null for a native block.</summary>
    private readonly byte[] _pinned;

    /// <summary>The block's index among its owner's live blocks; -1 once retired (native blocks only).</summary>
    internal int Index = -1;

    public ColumnBlock(NativeColumns owner, byte* rows, nint bytes)
    {
        Owner = owner;
        Rows = (nint)rows;
        Bytes = bytes;
    }

    public ColumnBlock(byte[] pinned, nint bytes)
    {
        _pinned = pinned;
        ref byte data = ref MemoryMarshal.GetArrayDataReference(pinned);
        Rows = (nint)Unsafe.AsPointer(ref Unsafe.Add(ref data, (nint)(-(nint)Unsafe.AsPointer(ref data) & (Archetype.CacheLine - 1))));
        Bytes = bytes;
    }

    /// <summary>Whether the rows are a native block (else a pinned array).</summary>
    public bool Native => _pinned == null;

    /// <summary>The pinned array of a pinned block (its slack around the rows), null for a native one: for tests.</summary>
    internal byte[] Pinned => _pinned;

    /// <summary>The block is no longer used (a resize copied it, its table was dropped, a spare was let go).</summary>
    public void Retire() => Owner?.Retire(this);
}

/// <summary>
/// The native blocks of one world (<see cref="ColumnBlock"/>), and the only code that frees them: its entity records,
/// its tables' unmanaged columns, entity rows, presence bits and change-tick summaries, its free ids, its relation
/// indexes' links, its marked rows' words, its saves' selection, its sorts' scratch and its pair passes' neighbor lists
/// (<see cref="NativeArray{T}"/>); or a snapshot's copies (<see cref="WorldSnapshot.Native"/>, one per snapshot); or a
/// thread's cluster-search scratch (RowClusters). Whatever holds a managed reference stays on the GC heap, which must
/// see it: managed columns, the dictionaries of index keys, the arrays of tables and other objects. So do the value
/// indexes' id lists: a list's head lives in the dictionary of its keys, and a block's reference and address make it
/// 40 bytes against an array's 24 (LookupUnique 1.20x, RekeyAndLookup 1.63x the arrays').
/// <para>
/// A block a resize replaced is not freed at once: a pass in flight may still hold a <c>ref</c> or an address into it
/// until it refreshes its refs (the world's StorageVersion), where a pinned array would stay alive for the GC. It waits
/// in the retired list until no pass runs (<see cref="World.ReleaseRetired"/>: when the last pass ends, at an update,
/// a type removal; a trim frees the large ones, <see cref="FreeLargeRetired"/>). <see cref="World.Dispose"/> frees every block; a world never disposed has them freed by
/// this object's finalizer, so the world itself has no finalizer and is never kept alive for one.
/// </para>
/// Owner thread, inside the structural gate (allocation, retirement), or the shared gate with no pass running
/// (<see cref="FreeRetired"/> from the thread that ended the last pass, while structural changes are frozen).
/// </summary>
internal sealed unsafe class NativeColumns : CriticalFinalizerObject
{
    private ColumnBlock[] _live = [];
    private int _liveCount;
    private ColumnBlock[] _retired = [];
    private int _retiredCount;
    private bool _freed;

    /// <summary>Whether retired blocks wait to be freed.</summary>
    public bool HasRetired
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _retiredCount != 0;
    }

    /// <summary>Native blocks held (live and retired), for tests.</summary>
    internal int Blocks => _liveCount + _retiredCount;

    /// <summary>Bytes of the native blocks held (live and retired), for tests.</summary>
    internal long Bytes { get; private set; }

    /// <summary>
    /// A zeroed column of <paramref name="bytes"/>. <paramref name="sized"/> when a reservation, the initial capacity or a
    /// copy decided the size (not a doubling step): only those go onto huge pages (<see cref="HugePages"/>).
    /// </summary>
    public ColumnBlock Allocate(nint bytes, bool sized)
    {
        if (!NativeBlocks.Enabled)
            return new ColumnBlock(sized ? HugePages.AllocatePinned<byte>((int)bytes + Archetype.CacheLine)
                : GC.AllocateArray<byte>((int)bytes + Archetype.CacheLine, pinned: true), bytes);
        var block = Add(NativeBlocks.Allocate(bytes), bytes);
        // mimalloc hands out memory it had (resident: zeroed in place) or fresh pages (untouched: left so, they read zero).
        if (sized) HugePages.Prepare((byte*)block.Rows, bytes);
        else HugePages.Clear((byte*)block.Rows, bytes);
        return block;
    }

    /// <summary>
    /// A copy of <paramref name="column"/> with <paramref name="bytes"/>: its rows that fit copied, every byte past them
    /// zero; <paramref name="column"/> retired. <paramref name="sized"/> as in <see cref="Allocate"/>.
    /// </summary>
    public ColumnBlock Resize(ColumnBlock column, nint bytes, bool sized)
    {
        nint copied = Math.Min(column.Bytes, bytes);
        ColumnBlock resized;
        if (!NativeBlocks.Enabled)
        {
            // A sized one comes zeroed (HugePages); a doubling step or a trim is allocated uninitialized and only what the
            // copy leaves zeroed (the slack before row 0 too), so it reads as one allocated zeroed would.
            if (sized) resized = Allocate(bytes, true);
            else
            {
                var pinned = GC.AllocateUninitializedArray<byte>((int)bytes + Archetype.CacheLine, pinned: true);
                resized = new ColumnBlock(pinned, bytes);
                pinned.AsSpan(0, (int)(resized.Rows - (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(pinned)))).Clear();
            }
        }
        else resized = Add(NativeBlocks.Allocate(bytes), bytes);

        Buffer.MemoryCopy((void*)column.Rows, (void*)resized.Rows, bytes, copied);
        // The pages past the copy that fresh memory never touched stay untouched (they read zero).
        if (resized.Native)
        {
            if (sized && HugePages.Enabled) HugePages.Prepare((byte*)resized.Rows + copied, bytes - copied);
            else HugePages.Clear((byte*)resized.Rows + copied, bytes - copied);
        }
        else if (!sized) // to the array's end: the slack after the rows too
            HugePages.Clear((byte*)resized.Rows + copied, resized.Pinned.Length - (resized.Rows - (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(resized.Pinned))) - copied);

        column.Retire();
        return resized;
    }

    private ColumnBlock Add(byte* rows, nint bytes) => Add(new ColumnBlock(this, rows, bytes));

    private ColumnBlock Add(ColumnBlock block)
    {
        Bytes += block.Bytes;
        if (_liveCount == _live.Length) Array.Resize(ref _live, Math.Max(16, _liveCount * 2));
        block.Index = _liveCount;
        _live[_liveCount++] = block;
        return block;
    }

    /// <summary>Move <paramref name="block"/> from the live blocks to the retired ones (freed by <see cref="FreeRetired"/>).</summary>
    public void Retire(ColumnBlock block)
    {
        int index = block.Index;
        if (index < 0) return; // retired already
        var last = _live[--_liveCount];
        _live[index] = last;
        last.Index = index;
        _live[_liveCount] = null;
        block.Index = -1;
        if (_retiredCount == _retired.Length) Array.Resize(ref _retired, Math.Max(16, _retiredCount * 2));
        _retired[_retiredCount++] = block;
        if (block.Bytes >= LargeBlock) _largeRetired++;
    }

    /// <summary>Free the retired blocks: no pass may hold an address into them any more.</summary>
    public void FreeRetired()
    {
        for (int i = 0; i < _retiredCount; i++)
        {
            Bytes -= _retired[i].Bytes;
            NativeBlocks.Free((byte*)_retired[i].Rows);
            _retired[i] = null;
        }

        _retiredCount = 0;
        _largeRetired = 0;
    }

    /// <summary>
    /// Free the retired blocks of <see cref="LargeBlock"/> bytes or more, the memory a trim exists to give back; the
    /// smaller ones stay retired until the next <see cref="FreeRetired()"/> (an update). A free costs mimalloc a look at
    /// its page (TrimBenchmark: 1,792 frees of 512 B to 4 KiB blocks at about 36 ns each made TrimExcess of 256 tables
    /// 1.25-1.57x the pinned heap's, whose arrays the GC collects later), and those blocks add up to little.
    /// </summary>
    public void FreeLargeRetired()
    {
        if (_largeRetired == 0) return; // the small ones stay: no walk over them
        _largeRetired = 0;
        int kept = 0;
        for (int i = 0; i < _retiredCount; i++)
        {
            var block = _retired[i];
            _retired[i] = null;
            if (block.Bytes < LargeBlock)
            {
                _retired[kept++] = block;
                continue;
            }

            Bytes -= block.Bytes;
            NativeBlocks.Free((byte*)block.Rows);
        }

        _retiredCount = kept;
    }

    /// <summary>The size from which <see cref="FreeLargeRetired"/> frees a block at once: 64 KiB.</summary>
    internal const nint LargeBlock = 64 * 1024;

    private int _largeRetired; // retired blocks of LargeBlock bytes or more

    /// <summary>
    /// Free every block, live and retired, but <paramref name="keep"/> (<see cref="World.Dispose"/>: the entity records,
    /// which handles still read to find themselves stale); the finalizer frees that one once nothing reaches the world.
    /// </summary>
    public void Dispose(ColumnBlock keep = null)
    {
        if (keep is not { Native: true, Index: >= 0 }) // nothing to keep, or a pinned array the GC keeps
        {
            FreeAll();
            GC.SuppressFinalize(this);
            return;
        }

        Retire(keep);
        _retired[--_retiredCount] = null; // out of the frees below, then back as the only live block
        FreeAll();
        _freed = false;
        Bytes = 0;
        Add(keep);
    }

    private void FreeAll()
    {
        if (_freed) return;
        _freed = true;
        FreeRetired();
        for (int i = 0; i < _liveCount; i++)
        {
            Bytes -= _live[i].Bytes;
            NativeBlocks.Free((byte*)_live[i].Rows);
            _live[i].Index = -1;
            _live[i] = null;
        }

        _liveCount = 0;
    }

    /// <summary>A world dropped without <c>Dispose</c>: its blocks go back to mimalloc. The blocks are plain objects, alive while this is.</summary>
    ~NativeColumns() => FreeAll();
}
