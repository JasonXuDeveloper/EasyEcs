using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// A list of entities that is walked more than once (the targets of a spell, the members of a room): it keeps each one's
/// row, so a walk does not look the entity up again. <c>foreach (var target in targets) target.Get&lt;Health&gt;().Value -= 1;</c>
/// </summary>
/// <remarks>
/// While no structural change happened in the world, a walk uses the rows it kept. After one, it first checks each row
/// against the entity its table holds there, a block of rows at a time, and looks up only the entities that moved. Neither shows: an
/// access finds what the entity's own (<see cref="Entity.Get{T}"/>) would, also after the loop's body moved or destroyed
/// entities, the current one included. A destroyed entity stays in the list until it is removed, and an access to it throws.
/// The list may not change while it is walked: the walk throws at its next step, as over a <c>List&lt;T&gt;</c>.
/// <br/>
/// Systems of a parallel stage may walk one list at once (the structure is frozen, so they keep the same rows); only the
/// owner thread changes it. It holds 16 bytes per entity and allocates only when it grows.
/// </remarks>
internal sealed class EntityList
{
    /// <summary>The entities whose rows are checked together: one version (<see cref="_checked"/>) for each such block.</summary>
    internal const int Block = 64;

    private const int Shift = 6; // log2 of Block

    private readonly World _world;
    private EntityId[] _ids = [];

    // Per entity: the id of its table (high half) and its row (low half), 0 when unknown (table ids start at 1). Written
    // whole: a parallel stage's walks may write the same place at once. A place the entity once had until its block is checked.
    private long[] _places = [];

    // Per block: the world's StorageVersion its places were checked at. Equal to the world's now: each place is right, or 0
    // for an entity that is not alive. 0, which is no version, once an entity was put into the block.
    private long[] _checked = [];
    private int _count;
    private long _changes; // of the list: a walk ends at the first

    /// <summary>An empty list of entities of <paramref name="world"/>, with room for <paramref name="capacity"/>.</summary>
    public EntityList(World world, int capacity = 0)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _world = world;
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
        if (_count == _ids.Length) Grow(_count + 1);
        Put(_count, entity.Id, _ids[_count] == entity.Id ? _places[_count] : 0); // a list filled again: the entity it had here
        _count++;
        _changes++;
    }

    /// <summary>
    /// Remove the entity at <paramref name="index"/>: the last one takes its place, so the others keep their rows. O(1).
    /// </summary>
    public void RemoveAtSwapBack(int index)
    {
        if ((uint)index >= (uint)_count) ThrowIndex(index);
        int last = --_count;
        if (index != last) Put(index, _ids[last], _places[last]);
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
        ref var id = ref MemoryMarshal.GetArrayDataReference(_ids); // as long as the entities: no bounds check
        for (int i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (!ReferenceEquals(entity.World, _world)) ThrowForeign();
            bool had = Unsafe.Add(ref id, i) == entity.Id;
            if (!had || i >= before) Put(i, entity.Id, had ? _places[i] : 0);
        }

        _count = entities.Length;
    }

    /// <summary>The walk: <c>foreach (var target in targets)</c>. O(1).</summary>
    public Walk GetEnumerator() => new(this);

    /// <summary>Entity <paramref name="id"/>, last known at <paramref name="place"/> (0: unknown), at <paramref name="index"/>, whose block is unchecked then.</summary>
    private void Put(int index, EntityId id, long place)
    {
        _ids[index] = id;
        _places[index] = place;
        _checked[index >> Shift] = 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int capacity)
    {
        int blocks = (Math.Max(capacity, _ids.Length * 2) + Block - 1) >> Shift; // whole blocks
        Array.Resize(ref _ids, blocks << Shift);
        Array.Resize(ref _places, blocks << Shift);
        Array.Resize(ref _checked, blocks);
    }

    /// <summary>
    /// Bring the places of the entities [<paramref name="from"/>, <paramref name="to"/>) up to date: a kept one stays when its table
    /// holds the entity in that row (the id and version there also say that it is alive), else the entity's record
    /// gives it, or 0 when it is not alive. No read depends on the entity before, so the misses of a block overlap.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void Check(int from, int to)
    {
        var world = _world;
        var tables = world.Tables;
        ref var ids = ref MemoryMarshal.GetArrayDataReference(_ids);
        ref long places = ref MemoryMarshal.GetArrayDataReference(_places);
        // The rows of the last table looked at. A table that went is null here, or a new one with its id; one that shrank or was
        // retired has fewer rows (Archetype.Trim, RetireColumns): no row past a table's block is read.
        int near = 0;
        EntityId* rows = null;
        uint length = 0;
        for (int i = from; i < to; i++)
        {
            var id = Unsafe.Add(ref ids, i);
            ref long place = ref Unsafe.Add(ref places, i);
            long kept = place;
            if (kept != 0)
            {
                int table = (int)(kept >> 32);
                if (table != near)
                {
                    near = table;
                    var slots = tables[table] is { } held ? held.Slots : default;
                    rows = slots.Data;
                    length = (uint)slots.Length;
                }

                if ((uint)kept < length && rows[(uint)kept] == id) continue;
            }

            long found = 0;
            if ((uint)id.Index < (uint)world.Hot.MetaLength)
            {
                ref var record = ref world.MetaRef(id.Index);
                if (record.Table != 0 && record.Version == id.Version) found = (long)record.Table << 32 | (uint)record.Slot;
            }

            place = found;
        }
    }

    /// <summary>
    /// Where a walk goes on once the entities it had checked are behind it, a structural change happened or the list
    /// changed: at <paramref name="next"/>, up to the returned index (0: the walk is over). In a block whose places are
    /// as of now, to its end at once; else the block is checked whole. After a change made by the body a single entity is
    /// checked, then twice as many each time nothing changed (<paramref name="run"/>), so a body that changes the
    /// structure at every step does not check a block at every step.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Advance(int next, long changes, ref long storage, ref int run)
    {
        if (changes != _changes) ThrowChanged();
        if (next >= _count) return 0;
        long now = _world.StorageVersion;
        run = storage == now || next == 0 ? Math.Min(run * 2, Block) : 1;
        storage = now;
        int block = next >> Shift, end = Math.Min((block + 1) << Shift, _count);
        if (Volatile.Read(ref _checked[block]) == now) return end; // read before the places (another walk may have written them)
        bool whole = (next & (Block - 1)) == 0 && run == Block;
        if (!whole) end = Math.Min(next + run, end);
        Check(next, end);
        if (whole) Volatile.Write(ref _checked[block], now); // after the places
        return end;
    }

    /// <summary>The id at <paramref name="index"/>, for an element of a walk that began at <paramref name="changes"/>.</summary>
    private EntityId IdAt(int index, long changes)
    {
        if (changes != _changes) ThrowChanged();
        return _ids[index];
    }

    /// <summary>Rows of component <paramref name="bit"/> (<paramref name="size"/> bytes each) of the entities [from, to), checked, into the cache.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void Prefetch(int from, int to, uint bit, int size)
    {
        var world = _world;
        for (int i = from; i < to; i++)
        {
            long place = _places[i];
            if (place == 0) continue;
            int table = (int)(place >> 32);
            nint rows = DirectRows.At(world.Hot.Direct, table, bit);
            if (rows == DirectRows.Entry)
            {
                var map = world.ByBitOf(table);
                rows = bit < (uint)map.Length ? map[bit].Rows : 0;
            }

            if (rows != 0) Prefetching.Line((void*)(rows + (nint)(uint)place * size));
        }
    }

    private static void ThrowIndex(int index) => throw new ArgumentOutOfRangeException(nameof(index), index, "Not an index of the list.");

    private static void ThrowForeign() => throw new ArgumentException("The entity is of another world than the list, or a default handle.");

    private static void ThrowChanged() => throw new InvalidOperationException("The list was changed while it was walked");

    /// <summary>A walk over an <see cref="EntityList"/> (its <c>foreach</c>).</summary>
    public ref struct Walk
    {
        private readonly EntityList _list;
        private readonly World _world;
        private readonly ref long _places; // of the list when the walk began: a list that grew ends the walk
        private readonly long _changes;
        private long _storage; // the world's StorageVersion the places up to _end were checked at
        private int _at, _end; // the current entity; the end of those checked
        private int _run;
        private long _place; // the current entity's, by value: the list may change under the walk. 0 before the first and after the last

        internal Walk(EntityList list)
        {
            _list = list;
            _world = list._world;
            _places = ref MemoryMarshal.GetArrayDataReference(list._places);
            _changes = list._changes;
            _at = -1;
            _run = Block;
        }

        /// <summary>The entity the walk is at.</summary>
        public readonly ListedEntity Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => new(_list, _world, _place, _storage, _changes, _at);
        }

        /// <summary>Moves on to the next entity; false after the last. O(1), or a check of the next entities' rows.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext() => Step() || Turn();

        /// <summary>Moves on among the entities checked: false at their end, and after a change of the structure or of the list.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Step()
        {
            int next = _at + 1;
            if (next >= _end || _world.StorageVersion != _storage || _list._changes != _changes) return false;
            _at = next;
            _place = Unsafe.Add(ref _places, (nint)(uint)next); // next < _end <= the count
            return true;
        }

        /// <summary>Moves on when <see cref="Step"/> did not; false after the last.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Turn()
        {
            // Copies: the walk's own fields never have their address taken, so they stay in registers.
            long storage = _storage;
            int run = _run;
            int end = _list.Advance(_at + 1, _changes, ref storage, ref run);
            _storage = storage;
            _run = run;
            _end = end;
            _place = 0;
            if (end == 0) return false;
            _place = Unsafe.Add(ref _places, (nint)(uint)++_at);
            return true;
        }

        /// <summary>Whether the walk prefetches the rows of components of <paramref name="rowSize"/> bytes together: the gate of a loop over handles (<see cref="EntityWalk"/>).</summary>
        internal readonly bool Prefetches(int rowSize) =>
            _list._count > 2 * EntityWalk.Distance && LookupLanes.Prefetches(_world, rowSize, CacheSizes.L2OrLastLevel);

        /// <summary>After <see cref="Turn"/>: the rows of the entities checked, from the current one on, into the cache.</summary>
        internal readonly void Prefetch(uint bit, int size) => _list.Prefetch(_at, _end, bit, size);
    }

    /// <summary>
    /// An entity a walk over an <see cref="EntityList"/> is at: its components by reference, found through the row the list
    /// kept, or as the entity's own access finds them once the structure changed.
    /// </summary>
    public readonly ref struct ListedEntity
    {
        private readonly EntityList _list;
        private readonly World _world;
        private readonly long _place; // 0: not alive when it was checked
        private readonly long _storage, _changes;
        private readonly int _index;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ListedEntity(EntityList list, World world, long place, long storage, long changes, int index)
        {
            _list = list;
            _world = world;
            _place = place;
            _storage = storage;
            _changes = changes;
            _index = index;
        }

        /// <summary>The entity's handle, for everything but reading and writing its components.</summary>
        /// <exception cref="InvalidOperationException">The list was changed since the walk reached the entity.</exception>
        public Entity Entity => new(_world, _list.IdAt(_index, _changes));

        /// <summary>Whether the entity's place is known: it is alive and nothing moved since it was checked.</summary>
        private bool Placed
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _world.StorageVersion == _storage && _place != 0;
        }

        /// <summary><see cref="Entity.Get{T}"/> of the entity. O(1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref T Get<T>() where T : struct, IComponent
        {
            if (!Placed) return ref Lost<T>(_list, _index, _changes);
            ref T value = ref Entity.At<T>(_world, (int)(_place >> 32), (int)_place, true);
            if (default(T) is ITracked) Entity.StampAt<T>(_world, (int)(_place >> 32), (int)_place);
            return ref value;
        }

        /// <summary><see cref="Entity.Read{T}"/> of the entity. O(1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly T Read<T>() where T : struct, IComponent
        {
            if (!Placed) return ref LostRead<T>(_list, _index, _changes);
            return ref Entity.At<T>(_world, (int)(_place >> 32), (int)_place, true);
        }

        /// <summary><see cref="Entity.TryGetRef{T}"/> of the entity. O(1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref T TryGetRef<T>(out bool found) where T : struct, IComponent
        {
            if (!Placed) return ref LostTry<T>(_list, _index, _changes, out found);
            ref T value = ref Entity.At<T>(_world, (int)(_place >> 32), (int)_place, false);
            found = !Unsafe.IsNullRef(ref value);
            if (default(T) is ITracked && found) Entity.StampAt<T>(_world, (int)(_place >> 32), (int)_place);
            return ref value;
        }

        // The entity's own access: it is not alive (its throw), or the structure changed since its row was checked.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ref T Lost<T>(EntityList list, int index, long changes) where T : struct, IComponent =>
            ref new Entity(list._world, list.IdAt(index, changes)).Get<T>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ref readonly T LostRead<T>(EntityList list, int index, long changes) where T : struct, IComponent =>
            ref new Entity(list._world, list.IdAt(index, changes)).Read<T>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ref T LostTry<T>(EntityList list, int index, long changes, out bool found) where T : struct, IComponent =>
            ref new Entity(list._world, list.IdAt(index, changes)).TryGetRef<T>(out found);
    }
}
