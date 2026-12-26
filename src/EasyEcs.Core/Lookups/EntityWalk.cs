using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyEcs;

/// <summary>
/// The walk over a list of handles every <c>world.Prefetch&lt;T1..Tn&gt;(entities)</c> loop shares: its place, and the
/// two stages of a chase (D147) for the handles ahead: the record of the one <see cref="Distance"/> * 2 ahead here, then
/// the rows of the one <see cref="Distance"/> ahead, whose components the generated wrapper knows
/// (<see cref="NextAhead"/>). In the cache it is the plain walk of the list.
/// </summary>
internal unsafe ref struct EntityWalk
{
    /// <summary>How many handles ahead the rows are prefetched; the records, which lead to them, twice as many.</summary>
    internal const int Distance = 8;

    // References instead of indexes: a step is one comparison and one addition, as a loop over the list compiles to.
    private readonly ref readonly Entity _end;
    private readonly ref readonly Entity _plainEnd; // the end of the handles walked without prefetching: _end, or the first
    private ref readonly Entity _next;
    private ref readonly Entity _current; // null before the first move: Current throws then
    private readonly World _ahead;        // the world to prefetch from; null: the walk prefetches nothing

    /// <param name="world">The world of the handles.</param>
    /// <param name="entities">The handles.</param>
    /// <param name="rowSize">The bytes of the components the loop reads of each entity.</param>
    internal EntityWalk(World world, ReadOnlySpan<Entity> entities, int rowSize)
    {
        _next = ref MemoryMarshal.GetReference(entities);
        _end = ref Unsafe.Add(ref MemoryMarshal.GetReference(entities), entities.Length);
        _plainEnd = ref _end;
        // The gate of the row form's chases, read once per loop; a list too short for the distance is not worth it.
        if (entities.Length <= 2 * Distance || !LookupLanes.Prefetches(world, rowSize, CacheSizes.L2OrLastLevel)) return;
        _ahead = world;
        _plainEnd = ref _next;
        foreach (ref readonly var entity in entities[..(2 * Distance)]) LookupLanes.PrefetchRecord(world, entity.Id.Index);
    }

    /// <summary>The world to prefetch from, or null when the walk prefetches nothing.</summary>
    internal readonly World Ahead => _ahead;

    internal readonly Entity Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current;
    }

    /// <summary>
    /// Moves on in a walk that prefetches nothing. False after the last, and always in a walk that prefetches
    /// (<see cref="NextAhead"/> moves on there).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool NextPlain()
    {
        if (!Unsafe.IsAddressLessThan(in _next, in _plainEnd)) return false;
        Move();
        return true;
    }

    /// <summary>
    /// Moves on when <see cref="NextPlain"/> did not; false after the last. <paramref name="reached"/> is the index of the
    /// entity <see cref="Distance"/> ahead, whose rows the caller prefetches (its record is in the cache by now), or -1
    /// for none.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool NextAhead(out int reached)
    {
        reached = -1;
        if (!Unsafe.IsAddressLessThan(in _next, in _end)) return false;
        // _end minus a distance stays inside the list: a walk that prefetches is longer than both.
        if (Unsafe.IsAddressLessThan(in _next, in Unsafe.Subtract(ref Unsafe.AsRef(in _end), 2 * Distance)))
            LookupLanes.PrefetchRecord(_ahead, Unsafe.Add(ref Unsafe.AsRef(in _next), 2 * Distance).Id.Index);
        if (Unsafe.IsAddressLessThan(in _next, in Unsafe.Subtract(ref Unsafe.AsRef(in _end), Distance)))
            reached = Unsafe.Add(ref Unsafe.AsRef(in _next), Distance).Id.Index;
        Move();
        return true;
    }

    /// <summary>The record of entity <paramref name="index"/>, or a null reference past the records.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ref readonly EntityMeta RecordAt(int index)
    {
        var meta = _ahead.Meta;
        if ((uint)index >= (uint)meta.Length) return ref Unsafe.NullRef<EntityMeta>();
        return ref Unsafe.Add(ref meta.Ref0, index);
    }

    /// <summary>
    /// The row of component <paramref name="bit"/> (<paramref name="size"/> bytes a row) of the entity of
    /// <paramref name="record"/> into the cache, its address found as the loop's access finds it
    /// (<see cref="Entity.Find{T}"/>), so several components read one record. The chases of a pass keep
    /// <see cref="LookupLanes.PrefetchRow"/>: through this path their vector loop was 6 % slower in the cache (D188).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly void PrefetchRow(in EntityMeta record, uint bit, int size)
    {
        nint rows = DirectRows.At(_ahead.Hot.Direct, record.Table, bit); // by the record's table id, without loading the table
        if (rows == DirectRows.Entry) rows = EntryRows(_ahead, record, bit);
        if (rows != 0) Prefetching.Line((void*)(rows + (nint)record.Slot * size)); // a record's slot is a row of its table
    }

    /// <summary>The address of row 0 in a column whose entry decides (<see cref="DirectRows.Entry"/>); 0 for a managed column.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static nint EntryRows(World world, in EntityMeta record, uint bit)
    {
        var map = world.ByBitOf(record);
        return map == null || bit >= (uint)map.Length ? 0 : map[bit].Rows;
    }

    /// <summary>The callers compared <c>_next</c> with the end.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Move()
    {
        _current = ref _next;
        _next = ref Unsafe.Add(ref Unsafe.AsRef(in _next), 1);
    }
}
