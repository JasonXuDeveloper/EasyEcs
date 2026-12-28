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
/// against the entity its table holds there, 64 at a time, and looks up only the entities that moved. Neither shows: an access
/// finds what the entity's own (<see cref="Entity.Get{T}"/>) would, also after the loop's body moved or destroyed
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

    /// <summary>How many entities ahead a prefetching check asks for the ids their tables hold.</summary>
    private const int Ahead = 24;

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
        int at = _count;
        var ids = _ids;
        if ((uint)at < (uint)ids.Length)
        {
            // The entity it had here, for a list filled again: its row is kept.
            ref var id = ref ids[at];
            if (id.Index != entity.Index || id.Version != entity.Version)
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
                if (Bits(ref Unsafe.Add(ref id, i)) == Bits(ref Unsafe.AsRef(in entity.Id))) continue;
                Unsafe.Add(ref id, i) = entity.Id;
                Unsafe.Add(ref place, i) = 0;
                same = false;
            }

            if (!same) _checked[from >> Shift] = 0;
        }

        _count = entities.Length;
    }

    /// <summary>The walk: <c>foreach (var target in targets)</c>. O(1).</summary>
    public Walk GetEnumerator() => new(this);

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
    /// gives it (<see cref="Find"/>). No read depends on the entity before, so the misses of a block overlap. With
    /// <typeparamref name="TRows"/> other than <see cref="NoRows"/> the ids (or records) of the entities <see cref="Ahead"/> and the rows
    /// the loop will use are prefetched: the check leaves too few instructions in flight to overlap all the misses it could.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void Check<TRows>(int from, int to) where TRows : struct, IRows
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
            if (table == null || (uint)kept >= (uint)table.Slots.Length || Bits(ref table.Slots.Data[(uint)kept]) != Bits(ref Unsafe.Add(ref ids, i)))
                Unsafe.Add(ref places, i) = Find(_world, Unsafe.Add(ref ids, i));
            // Not for an entity that is not alive: every one of a disposed world, whose column addresses are freed.
            if (typeof(TRows) != typeof(NoRows) && Unsafe.Add(ref places, i) != 0) TRows.Prefetch(_world, Unsafe.Add(ref places, i));
        }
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
    /// An id as one word: compared by value, the JIT copied its two halves to the stack and read them back as one, a store
    /// that is not forwarded (15 cycles an entity).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Bits(ref EntityId id) => Unsafe.As<EntityId, long>(ref id);

    /// <summary>
    /// Where a walk goes on once a block is behind it or the list changed: how many entities after the one whose place is
    /// <paramref name="at"/> it may step through (0: the walk is over), their places as of the returned
    /// <paramref name="storage"/>. A structural change the body makes later in the block does not come here: the elements then
    /// look their entities up, to the block's end.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Advance<TRows>(ref long at, long changes, out long storage) where TRows : struct, IRows
    {
        if (changes != _changes) ThrowChanged();
        storage = _world.StorageVersion;
        int next = IndexOf(ref at) + 1;
        if (next >= _count) return 0;
        int block = next >> Shift, end = Math.Min(next + Block, _count); // next is a block's first
        if (Volatile.Read(ref _checked[block]) == storage) return end - next; // read before the places (another walk may have written them)
        // The gate of a loop over handles (EntityWalk), read here: a field of the walk would cost the loop a register.
        if (typeof(TRows) != typeof(NoRows) && _count > 2 * EntityWalk.Distance && LookupLanes.Prefetches(_world, TRows.Size, CacheSizes.L2OrLastLevel))
            Check<TRows>(next, end);
        else Check<NoRows>(next, end);
        Volatile.Write(ref _checked[block], storage); // after the places
        return end - next;
    }

    /// <summary>The entity whose place is <paramref name="place"/>, for an element of a walk that began at <paramref name="changes"/>.</summary>
    private Entity At(ref long place, long changes)
    {
        if (changes != _changes) ThrowChanged(); // also: the places may be another array by now
        return new Entity(_world, _ids[IndexOf(ref place)]);
    }

    private int IndexOf(ref long place) =>
        (int)(Unsafe.ByteOffset(ref MemoryMarshal.GetArrayDataReference(_places), ref place) / sizeof(long));

    private static void ThrowIndex(int index) => throw new ArgumentOutOfRangeException(nameof(index), index, "Not an index of the list.");

    private static void ThrowForeign() => throw new ArgumentException("The entity is of another world than the list, or a default handle.");

    private static void ThrowChanged() => throw new InvalidOperationException("The list was changed while it was walked");

    /// <summary>A walk over an <see cref="EntityList"/> (its <c>foreach</c>).</summary>
    public ref struct Walk
    {
        private readonly EntityList _list;
        private readonly long _changes; // the list's when the walk began: a change ends it, as the places may be another array
        private long _storage; // the world's StorageVersion the places up to _last were checked at
        private ref long _at, _last; // the current entity's place, the last one checked: few locals, so a loop keeps them in registers
        private long _place; // the current one's value: the list may change under the walk. 0 before the first and after the last

        internal Walk(EntityList list)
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
            get => new(_list, ref _at, _place, _storage, _changes);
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
            int count = _list.Advance<TRows>(ref _at, _changes, out long storage); // a local: no field of the walk has its address taken
            _storage = storage;
            _place = 0;
            if (count == 0) return false;
            _last = ref Unsafe.Add(ref _at, count);
            _at = ref Unsafe.Add(ref _at, 1);
            _place = _at;
            return true;
        }
    }

    /// <summary>
    /// An entity a walk over an <see cref="EntityList"/> is at: its components by reference, found through the row the list
    /// kept, or as the entity's own access finds them once the structure changed.
    /// </summary>
    public readonly ref struct ListedEntity
    {
        private readonly EntityList _list;
        private readonly ref long _at; // where the list keeps the place: which entity this is
        private readonly long _place; // 0: not alive when it was checked
        private readonly long _storage, _changes;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ListedEntity(EntityList list, ref long at, long place, long storage, long changes)
        {
            _list = list;
            _at = ref at;
            _place = place;
            _storage = storage;
            _changes = changes;
        }

        /// <summary>The entity's handle, for everything but reading and writing its components.</summary>
        /// <exception cref="InvalidOperationException">The list was changed since the walk reached the entity.</exception>
        public Entity Entity => _list.At(ref _at, _changes);

        /// <summary>Whether the entity's place in <paramref name="world"/> is known: it is alive and nothing moved since it was checked.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool Placed(out World world)
        {
            world = _list._world; // read at each access: a field more would not stay in a register (a loop has five that survive calls)
            return world.StorageVersion == _storage && _place != 0;
        }

        /// <summary><see cref="Entity.Get{T}"/> of the entity. O(1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref T Get<T>() where T : struct, IComponent
        {
            if (!Placed(out var world)) return ref Lost<T>(_list, ref _at, _changes);
            ref T value = ref Entity.At<T>(world, (int)(_place >> 32), (int)_place, true);
            if (default(T) is ITracked) Entity.StampAt<T>(world, (int)(_place >> 32), (int)_place);
            return ref value;
        }

        /// <summary><see cref="Entity.Read{T}"/> of the entity. O(1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly T Read<T>() where T : struct, IComponent
        {
            if (!Placed(out var world)) return ref LostRead<T>(_list, ref _at, _changes);
            return ref Entity.At<T>(world, (int)(_place >> 32), (int)_place, true);
        }

        /// <summary><see cref="Entity.TryGetRef{T}"/> of the entity. O(1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref T TryGetRef<T>(out bool found) where T : struct, IComponent
        {
            if (!Placed(out var world)) return ref LostTry<T>(_list, ref _at, _changes, out found);
            ref T value = ref Entity.At<T>(world, (int)(_place >> 32), (int)_place, false);
            found = !Unsafe.IsNullRef(ref value);
            if (default(T) is ITracked && found) Entity.StampAt<T>(world, (int)(_place >> 32), (int)_place);
            return ref value;
        }

        // The entity's own access: it is not alive (its throw), or the structure changed since its row was checked.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ref T Lost<T>(EntityList list, ref long at, long changes) where T : struct, IComponent =>
            ref list.At(ref at, changes).Get<T>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ref readonly T LostRead<T>(EntityList list, ref long at, long changes) where T : struct, IComponent =>
            ref list.At(ref at, changes).Read<T>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ref T LostTry<T>(EntityList list, ref long at, long changes, out bool found) where T : struct, IComponent =>
            ref list.At(ref at, changes).TryGetRef<T>(out found);
    }
}
