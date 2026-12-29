using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// A list of entities that is walked more than once (the targets of a spell, the members of a room): it keeps each one's
/// row, so a walk does not look the entity up again. <c>foreach (var target in targets) target.Health.Value -= 1;</c>
/// </summary>
/// <remarks>
/// While no entity of the tables the list's entities are in is destroyed or moves to another table, a walk uses the rows it
/// kept; after that it first checks each row, and looks up only the entities that moved. Neither shows: an access finds what the
/// entity's own (<see cref="Entity.Get{T}"/>) would, also after the loop's body moved or destroyed entities, the current one
/// included. A list walked once between two such changes gains nothing over a loop over an array of handles: use
/// <c>world.Prefetch</c> there.
/// <para>
/// A destroyed entity stays in the list until it is removed: a walk hands it out, <see cref="ListedEntity.IsAlive"/> is false and an
/// access that needs the component throws. The list may not change while it is walked: the walk throws at its next step, as over
/// a <c>List&lt;T&gt;</c>.
/// </para>
/// <para>
/// Threads: the world's owner thread adds, removes and walks. Systems of a parallel stage may walk one list at once, as nothing
/// changes the structure there, but none of them may change the list. It holds 16 bytes per entity and allocates only when it grows.
/// </para>
/// </remarks>
/// <seealso cref="World.Prefetch{T1}"/>
public sealed partial class EntityList
{
    /// <summary>The entities whose rows are checked together: one version (<see cref="_checked"/>) for each such block.</summary>
    internal const int Block = 64;

    private const int Shift = 6; // log2 of Block

    /// <summary>How many entities ahead a prefetching check asks for the ids their tables hold.</summary>
    private const int Ahead = 24;

    internal readonly World _world;
    private EntityId[] _ids = [];

    // Per entity: the id of its table (high half) and its row (low half), 0 when unknown (table ids start at 1). Written
    // whole: a parallel stage's walks may write the same place at once. A place the entity once had until its block is checked.
    private long[] _places = [];

    // Per block: the world's count of vacated rows its places were checked at. Equal to the world's now: each place is right, or 0
    // for an entity that is not alive. 0, which is no version, once an entity was put into the block.
    private long[] _checked = [];

    // Per block: the id of the table all of its entities were in when it was checked, -1 when they were in several, 0 when a
    // place changed at its last check.
    private int[] _tables = [];
    private int _count;
    private long _changes; // of the list: a walk ends at the first

    /// <summary>An empty list of entities of <paramref name="world"/>, with room for <paramref name="capacity"/>.</summary>
    public EntityList(World world, int capacity = 0)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _world = world;
        if (world.MovedLog.Length == 0) { world.MovedLog = new int[16_384]; world.Unlogged = world.Vacated; }
        if (capacity > 0) Grow(capacity);
    }

    /// <summary>The entities in the list, destroyed ones included. O(1).</summary>
    public int Count => _count;

    /// <summary>The world whose entities the list holds.</summary>
    public World World => _world;

    /// <summary>The entity at <paramref name="index"/>. O(1).</summary>
    public Entity this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count) ThrowIndex(index);
            return new Entity(_world, _ids[index]);
        }
    }

    /// <summary>Add <paramref name="entity"/> at the end. O(1) amortized.</summary>
    /// <exception cref="ArgumentException"><paramref name="entity"/> is of another world, or a default handle.</exception>
    public void Add(Entity entity)
    {
        if (!ReferenceEquals(entity.World, _world)) ThrowForeign();
        int at = _count;
        var ids = _ids;
        if ((uint)at < (uint)ids.Length)
        {
            // The entity it had here, for a list filled again: its row is kept.
            ref var id = ref ids[at];
            if (id != entity.Id)
            {
                id = entity.Id;
                _places[at] = 0;
            }

            _checked[at >> Shift] = 0;
            _count = at + 1;
            _changes++;
        }
        else AddGrown(entity);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGrown(Entity entity)
    {
        Grow(_count + 1);
        Add(entity);
    }

    /// <summary>
    /// Remove the entity at <paramref name="index"/>: the last one takes its place, so the others keep their rows. O(1).
    /// </summary>
    public void RemoveAtSwapBack(int index)
    {
        if ((uint)index >= (uint)_count) ThrowIndex(index);
        int last = --_count;
        if (index != last)
        {
            _ids[index] = _ids[last];
            _places[index] = _places[last]; // it may be stale, where its block was not walked since: this block is checked again
            _checked[index >> Shift] = 0;
        }

        _changes++;
    }

    /// <summary>Remove every entity; the list keeps its room. O(1).</summary>
    public void Clear()
    {
        _count = 0;
        _changes++;
    }

    /// <summary>
    /// Make the list hold <paramref name="entities"/>, in order. An entity that was at the same index keeps its row: a list
    /// filled again every tick with mostly the same entities walks as one that was kept. O(entities).
    /// </summary>
    /// <exception cref="ArgumentException">One of them is of another world, or a default handle; the list is empty then.</exception>
    public void Assign(ReadOnlySpan<Entity> entities)
    {
        int before = _count;
        _count = 0;
        _changes++;
        if (_ids.Length < entities.Length) Grow(entities.Length);
        var world = _world;
        ref var id = ref MemoryMarshal.GetArrayDataReference(_ids); // at least as long as the entities: no bounds check
        ref long place = ref MemoryMarshal.GetArrayDataReference(_places);
        for (int from = 0; from < entities.Length; from += Block)
        {
            int to = Math.Min(from + Block, entities.Length);
            bool same = to <= before; // a block whose entities all stay needs no check
            for (int i = from; i < to; i++)
            {
                ref readonly var entity = ref entities[i];
                if (!ReferenceEquals(entity.World, world)) ThrowForeign();
                if (Unsafe.Add(ref id, i) == entity.Id) continue;
                Unsafe.Add(ref id, i) = entity.Id;
                Unsafe.Add(ref place, i) = 0;
                same = false;
            }

            if (!same) _checked[from >> Shift] = 0;
        }

        _count = entities.Length;
    }

    /// <summary>The walk: <c>foreach (var target in targets)</c>. O(1) to start; allocates nothing.</summary>
    public Enumerator GetEnumerator() => new(this);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int capacity)
    {
        int blocks = (Math.Max(capacity, _ids.Length * 2) + Block - 1) >> Shift; // whole blocks
        Array.Resize(ref _ids, blocks << Shift);
        Array.Resize(ref _places, blocks << Shift);
        Array.Resize(ref _checked, blocks);
        Array.Resize(ref _tables, blocks);
    }

    /// <summary>
    /// Bring the places of the entities [<paramref name="from"/>, <paramref name="to"/>), a block, up to date: a kept one stays when its
    /// table holds the entity in that row (the id and version there also say that it is alive), else the entity's record
    /// gives it (<see cref="Find"/>). No read depends on the entity before, so the misses of a block overlap. With
    /// <typeparamref name="TRows"/> other than <see cref="NoRows"/> the ids (or records) of the entities <see cref="Ahead"/> and the rows
    /// the loop will use are prefetched: the check leaves too few instructions in flight to overlap all the misses it could.
    /// <paramref name="changed"/>: the list put entities into the block since its last check.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void Check<TRows>(int from, int to, bool changed) where TRows : struct, IRows
    {
        // Every id a table ever had is an index of the array, which only grows (World.AssignId); 0, for an unknown place,
        // is that of no table.
        ref var tables = ref MemoryMarshal.GetArrayDataReference(_world.Tables);
        ref var ids = ref MemoryMarshal.GetArrayDataReference(_ids);
        ref long places = ref MemoryMarshal.GetArrayDataReference(_places);
        var records = _world.Hot.MetaData;
        int count = _count;
        for (nint i = from; i < to; i++)
        {
            if (typeof(TRows) != typeof(NoRows) && i + Ahead < count)
            {
                ulong next = (ulong)Unsafe.Add(ref places, i + Ahead);
                if (Unsafe.Add(ref tables, (nint)(next >> 32)) is { } its) Prefetching.Line(its.Slots.Data + (uint)next);
                else Prefetching.Line(records + (nint)(uint)Unsafe.Add(ref ids, i + Ahead).Index); // not placed yet: looked up
            }

            ulong kept = (ulong)Unsafe.Add(ref places, i);
            // The table is read anew for each entity: keeping the last one costs a branch that random tables mispredict. No
            // row past a table's block is read: a table that went is null here, or a new one with its id; one that shrank or
            // was retired has fewer rows (Archetype.Trim, RetireColumns).
            var table = Unsafe.Add(ref tables, (nint)(kept >> 32));
            if (table == null || (uint)kept >= (uint)table.Slots.Length || table.Slots.Data[(uint)kept] != Unsafe.Add(ref ids, i))
            {
                Unsafe.Add(ref places, i) = Find(_world, Unsafe.Add(ref ids, i));
                changed = true;
            }

            // Not for an entity that is not alive: every one of a disposed world, whose column addresses are freed.
            if (typeof(TRows) != typeof(NoRows) && Unsafe.Add(ref places, i) != 0) TRows.Prefetch(_world, Unsafe.Add(ref places, i));
        }

        // Where a place changed, the block's table is asked at the next check that finds every place right: a list walked once, or
        // whose entities move each tick, never pays for it. After the places: another walk of a parallel stage that reads the
        // table finds them written.
        ref int only = ref _tables[from >> Shift];
        if (changed) Volatile.Write(ref only, 0);
        else if (only == 0) Volatile.Write(ref only, TableOf(ref Unsafe.Add(ref places, from), to - from));
    }

    /// <summary>The id of the table all of <paramref name="count"/> places from <paramref name="places"/> are in, -1 when they are in several.</summary>
    private static int TableOf(ref long places, int count)
    {
        int table = (int)(places >> 32);
        for (nint i = 1; i < count; i++)
            if ((int)(Unsafe.Add(ref places, i) >> 32) != table) return -1;
        return table;
    }

    /// <summary>The rows of an entity a loop over the list uses, by its components (ArityGenerator's, for 1 to 9 of them).</summary>
    internal interface IRows
    {
        /// <summary>The bytes of the components together.</summary>
        static abstract int Size { get; }

        /// <summary>Prefetch them at <paramref name="place"/>.</summary>
        static abstract void Prefetch(World world, long place);
    }

    /// <summary>A walk that names no components, or a check in a world that fits the cache: nothing is prefetched.</summary>
    internal readonly struct NoRows : IRows
    {
        public static int Size => 0;

        public static void Prefetch(World world, long place) { }
    }

    /// <summary>
    /// Prefetch the row of <typeparamref name="T"/> at <paramref name="place"/>, a known one. A table without an address for the
    /// column gives one that is not mapped, which a prefetch ignores.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void PrefetchRow<T>(World world, long place) where T : struct, IComponent
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<T>())
            Prefetching.Line((void*)(DirectRows.At(world.Hot.Direct, (int)(place >> 32), ComponentType<T>.Bit) + (nint)(uint)place * Unsafe.SizeOf<T>()));
    }

    /// <summary>The place entity <paramref name="id"/>'s record gives, 0 when it is not alive.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Find(World world, EntityId id)
    {
        if ((uint)id.Index >= (uint)world.Hot.MetaLength) return 0;
        ref var record = ref world.MetaRef(id.Index);
        return record.Version == id.Version && record.Table != 0 ? (long)record.Table << 32 | (uint)record.Slot : 0;
    }

    /// <summary>
    /// Where a walk goes on once a block is behind it or the list changed: how many entities after the one whose place is
    /// <paramref name="at"/> it may step through (0: the walk is over), their places as of the returned
    /// <paramref name="seen"/>. A structural change the body makes later in the block does not come here: the elements then
    /// look their entities up, to the block's end.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Advance<TRows>(ref long at, long changes, out long seen) where TRows : struct, IRows
    {
        if (changes != _changes) ThrowChanged();
        seen = _world.Vacated;
        int next = IndexOf(ref at) + 1;
        if (next >= _count) return 0;
        int block = next >> Shift, end = Math.Min(next + Block, _count); // next is a block's first
        long before = Volatile.Read(ref _checked[block]);
        if (before == seen) return end - next; // read before the places (another walk may have written them)
        // One table holds them all and no row of it lost its entity: nor did theirs. A block changed since says 0, before any count.
        int table = Volatile.Read(ref _tables[block]);
        if (table > 0 && _world.Tables[table] is { } only && only.LastVacated <= before)
        {
            Volatile.Write(ref _checked[block], seen);
            return end - next;
        }

        if (_count >= 256 && seen - before <= _count >> 2 && _world.MovedSince(before, seen) is { } moved)
        {
            CheckMoved(moved, next, end);
            Volatile.Write(ref _checked[block], seen);
            return end - next;
        }

        // The gate of a loop over handles (EntityWalk), read here: a field of the walk would cost the loop a register.
        if (typeof(TRows) != typeof(NoRows) && _count > 2 * EntityWalk.Distance && LookupLanes.Prefetches(_world, TRows.Size, CacheSizes.L2OrLastLevel))
            Check<TRows>(next, end, before == 0);
        else Check<NoRows>(next, end, before == 0);
        Volatile.Write(ref _checked[block], seen); // after the places
        return end - next;
    }

    /// <summary>The entity whose place is <paramref name="place"/>, for an element of a walk that began at <paramref name="changes"/>.</summary>
    internal Entity At(ref long place, long changes)
    {
        if (changes != _changes) ThrowChanged(); // also: the places may be another array by now
        return new Entity(_world, _ids[IndexOf(ref place)]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckMoved(ulong[] moved, int from, int to)
    {
        ref var id = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_ids), from);
        ref ulong bits = ref MemoryMarshal.GetArrayDataReference(moved);
        ulong hits = 0;
        for (nint i = 0; i < to - from; i++)
        {
            int index = Unsafe.Add(ref id, i).Index;
            hits |= (Unsafe.Add(ref bits, (nint)(uint)index >> 6) >> index & 1) << (int)i;
        }

        ref int only = ref _tables[from >> Shift];
        if (hits == 0) { if (only == 0) only = TableOf(ref _places[from], to - from); return; }
        for (; hits != 0; hits &= hits - 1)
        {
            int i = System.Numerics.BitOperations.TrailingZeroCount(hits);
            _places[from + i] = Find(_world, Unsafe.Add(ref id, i));
        }

        only = 0;
    }

    internal interface IRow<T> { void Execute(ref T value); }

    /// Prototype: a job over the list, one component; guard: compare the world's count after each row.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal unsafe void Run<T, TJob>(ref TJob job, bool guard) where T : unmanaged, IComponent where TJob : struct, IRow<T>
    {
        var world = _world;
        for (int from = 0; from < _count; from += Block)
        {
            int block = from >> Shift, to = Math.Min(from + Block, _count);
            long before = _checked[block], seen = world.Vacated;
            if (before != seen)
            {
                int known = _tables[block];
                if (known > 0 && world.Tables[known] is { } only && only.LastVacated <= before) { }
                else if (_count >= 256 && seen - before <= _count >> 2 && world.MovedSince(before, seen) is { } moved) CheckMoved(moved, from, to);
                else Check<NoRows>(from, to, before == 0);
                _checked[block] = seen;
            }

            ref long place = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_places), from);
            ref long end = ref Unsafe.Add(ref place, to - from);
            int table = _tables[block];
            if (table == 0) _tables[block] = table = TableOf(ref place, to - from);
            if (table > 0)
            {
                T* rows = (T*)DirectRows.At(world.Hot.Direct, table, ComponentType<T>.Bit);
                if (guard) RunGuarded(ref job, world, rows, ref place, ref end, seen);
                else RunRows(ref job, rows, ref place, ref end);
            }
            else
                for (; Unsafe.IsAddressLessThan(ref place, ref end); place = ref Unsafe.Add(ref place, 1))
                {
                    long at = place;
                    if (at == 0) continue;
                    job.Execute(ref ((T*)DirectRows.At(world.Hot.Direct, (int)(at >> 32), ComponentType<T>.Bit))[(uint)at]);
                }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static unsafe void RunRows<T, TJob>(ref TJob job, T* rows, ref long place, ref long end) where T : unmanaged, IComponent where TJob : struct, IRow<T>
    {
        for (; Unsafe.IsAddressLessThan(ref place, ref end); place = ref Unsafe.Add(ref place, 1)) job.Execute(ref rows[(uint)place]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static unsafe void RunGuarded<T, TJob>(ref TJob job, World world, T* rows, ref long place, ref long end, long seen) where T : unmanaged, IComponent where TJob : struct, IRow<T>
    {
        for (; Unsafe.IsAddressLessThan(ref place, ref end); place = ref Unsafe.Add(ref place, 1))
        {
            job.Execute(ref rows[(uint)place]);
            if (world.Vacated != seen) return;
        }
    }

    private int IndexOf(ref long place) =>
        (int)(Unsafe.ByteOffset(ref MemoryMarshal.GetArrayDataReference(_places), ref place) / sizeof(long));

    private static void ThrowIndex(int index) => throw new ArgumentOutOfRangeException(nameof(index), index, "Not an index of the list.");

    private static void ThrowForeign() => throw new ArgumentException("The entity is of another world than the list, or a default handle.");

    private static void ThrowChanged() => throw new InvalidOperationException("The list was changed while it was walked");

    /// <summary>A walk over an <see cref="EntityList"/> (its <c>foreach</c>).</summary>
    public ref struct Enumerator
    {
        private readonly EntityList _list;
        private readonly long _changes; // the list's when the walk began: a change ends it, as the places may be another array
        private long _seen; // the world's count of vacated rows the places up to _last were checked at
        private ref long _at, _last; // the current entity's place, the last one checked: few locals, so a loop keeps them in registers
        private long _place; // the current one's value: the list may change under the walk. 0 before the first and after the last

        internal Enumerator(EntityList list)
        {
            _list = list;
            _changes = list._changes;
            _at = ref Unsafe.Subtract(ref MemoryMarshal.GetArrayDataReference(list._places), 1); // still in the array: its length
            _last = ref _at;
        }

        /// <summary>The entity the walk is at.</summary>
        public readonly ListedEntity Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => new(_list, ref _at, _place, _seen, _changes);
        }

        /// <summary>Moves on to the next entity; false after the last. O(1), or a check of the next entities' rows.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext() => Step() || Turn<NoRows>();

        /// <summary>Moves on among the entities checked: false at their end, and once the list changed.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Step()
        {
            if (!Unsafe.IsAddressLessThan(ref _at, ref _last) || _list._changes != _changes) return false;
            _at = ref Unsafe.Add(ref _at, 1);
            _place = _at;
            return true;
        }

        /// <summary>Moves on when <see cref="Step"/> did not; false after the last.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Turn<TRows>() where TRows : struct, IRows
        {
            int count = _list.Advance<TRows>(ref _at, _changes, out long seen); // a local: no field of the walk has its address taken
            _seen = seen;
            _place = 0;
            if (count == 0) return false;
            _last = ref Unsafe.Add(ref _at, count);
            _at = ref Unsafe.Add(ref _at, 1);
            _place = _at;
            return true;
        }
    }
}
