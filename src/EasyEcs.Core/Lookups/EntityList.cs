using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// A list of entities that is walked more than once (the targets of a spell, the members of a room): it keeps each one's
/// row, so a walk does not look the entity up again. <c>targets.ForEach(static (ref Health h) => h.Value -= 1)</c>, or
/// <c>foreach (var target in targets) target.Health.Value -= 1;</c>
/// </summary>
/// <remarks>
/// While no entity of the tables the list's entities are in is destroyed or moves to another table, a walk uses the rows it
/// kept; after that it first finds which of its entities moved, and looks up only those. Neither shows: an access finds what the
/// entity's own (<see cref="Entity.Get{T}"/>) would, also after the loop's body moved or destroyed entities, the current one
/// included. A list walked once between two such changes gains nothing over a loop over an array of handles: use
/// <c>world.Prefetch</c> there.
/// <para>
/// A destroyed entity stays in the list until it is removed: a walk hands it out, <see cref="ListedEntity.IsAlive"/> is false and an
/// access that needs the component throws; a <c>ForEach</c> skips it. The list may not change while it is walked: a <c>foreach</c>
/// throws at its next step, as over a <c>List&lt;T&gt;</c>, and in the body of a <c>ForEach</c> the change itself throws.
/// </para>
/// <para>
/// Threads: the world's owner thread adds, removes and walks. Systems of a parallel stage may walk one list at once, as nothing
/// changes the structure there, but none of them may change the list. It holds 16 bytes per entity and allocates only when it grows;
/// a world whose lists are walked again after such changes also logs the entities that move, at most 4 bytes and a bit for each of
/// its entities.
/// </para>
/// </remarks>
/// <seealso cref="World.Prefetch{T1}"/>
public sealed partial class EntityList
{
    /// <summary>The entities whose rows are checked together: one version (<see cref="_checked"/>) for each such block.</summary>
    internal const int Block = 64;

    private const int Shift = 6; // log2 of Block

    /// <summary>The table of a block whose entities are in more than one (<see cref="_tables"/>).</summary>
    private const int Several = int.MinValue;

    /// <summary>How many blocks are checked together when a few of their entities moved.</summary>
    private const int Together = 16;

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

    // Per block: the id of the table all of its entities were in when it was checked; ~id when those that are alive were and others
    // are not (~0: none is); Several; 0 when a place changed at its last check.
    private int[] _tables = [];

    // How often the list changed, times Change, plus the entities it holds: written once by an Add or a removal, whose stores are what
    // a tick that destroys and lists many entities waits for. A walk ends at the first change (one of 2^32 in a walk is not seen).
    private long _changes;
    private const long Change = 1L << 32;

    private object _open; // the list's world; Closed while a pass (ForEach) runs over the list, which may not change then
    private static readonly object Closed = new(); // no entity's world: Add's one check of an entity's world refuses all of them

    /// <summary>An empty list of entities of <paramref name="world"/>, with room for <paramref name="capacity"/>.</summary>
    public EntityList(World world, int capacity = 0)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _open = _world = world;
        world.VacatedRows ??= new VacatedRows(world);
        if (capacity > 0) Grow(capacity);
    }

    /// <summary>The entities in the list, destroyed ones included. O(1).</summary>
    public int Count => (int)_changes;

    /// <summary>The world whose entities the list holds.</summary>
    public World World => _world;

    /// <summary>The entity at <paramref name="index"/>. O(1).</summary>
    public Entity this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count) ThrowIndex(index);
            return new Entity(_world, _ids[index]);
        }
    }

    /// <summary>Add <paramref name="entity"/> at the end. O(1) amortized.</summary>
    /// <exception cref="ArgumentException"><paramref name="entity"/> is of another world, or a default handle.</exception>
    public void Add(Entity entity)
    {
        if (!ReferenceEquals(entity.World, _open)) ThrowRefused();
        long changes = _changes;
        int at = (int)changes;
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
            _changes = changes + Change + 1;
        }
        else AddGrown(entity);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGrown(Entity entity)
    {
        Grow(Count + 1);
        Add(entity);
    }

    /// <summary>
    /// Remove the entity at <paramref name="index"/>: the last one takes its place, so the others keep their rows. O(1).
    /// </summary>
    public void RemoveAtSwapBack(int index)
    {
        if (Passing) ThrowPassing();
        long changes = _changes;
        if ((uint)index >= (uint)changes) ThrowIndex(index);
        int last = (int)changes - 1;
        _changes = changes + Change - 1; // before KeepChecked, whose call is then the method's last act: no register is saved for it
        if (index != last)
        {
            // index and last are below the count, which no array is shorter than (Grow): no bounds checks.
            ref var ids = ref MemoryMarshal.GetArrayDataReference(_ids);
            Unsafe.Add(ref ids, (nint)(uint)index) = Unsafe.Add(ref ids, (nint)(uint)last);
            ref long places = ref MemoryMarshal.GetArrayDataReference(_places);
            Unsafe.Add(ref places, (nint)(uint)index) = Unsafe.Add(ref places, (nint)(uint)last);
            // Where the last block was not checked since an entity was put into it there is nothing to keep.
            ref long seen = ref MemoryMarshal.GetArrayDataReference(_checked);
            if (Unsafe.Add(ref seen, (nint)((uint)last >> Shift)) == 0) Unsafe.Add(ref seen, (nint)((uint)index >> Shift)) = 0;
            else KeepChecked(index >> Shift, last >> Shift);
        }
    }

    /// <summary>
    /// An entity of block <paramref name="from"/> was put into <paramref name="block"/> with its place: what is known of the block is now
    /// what was known of both, as of the older of their checks. A walk after a tick's removals then needs only the entities that moved
    /// since; a block said to be unchecked is compared with its table whole.
    /// </summary>
    // Not inlined: the registers it needs were saved and restored by every removal, which cost a list that is changed and not walked 7 %.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void KeepChecked(int block, int from)
    {
        if (_checked[from] < _checked[block]) _checked[block] = _checked[from];
        if (_tables[from] != _tables[block]) _tables[block] = 0;
    }

    /// <summary>Remove every entity; the list keeps its room. O(1).</summary>
    // Not inlined: with its check in the caller, a method that fills the list again took 5 to 10 % more.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Clear()
    {
        if (Passing) ThrowPassing();
        Empty();
    }

    /// <summary>
    /// Make the list hold <paramref name="entities"/>, in order. An entity that was at the same index keeps its row: a list
    /// filled again every tick with mostly the same entities walks as one that was kept. O(entities).
    /// </summary>
    /// <exception cref="ArgumentException">One of them is of another world, or a default handle; the list is empty then.</exception>
    public void Assign(ReadOnlySpan<Entity> entities)
    {
        if (Passing) ThrowPassing();
        int before = Count;
        Empty();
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

        _changes += entities.Length;
    }

    private void Empty() => _changes = _changes - Count + Change;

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
        int count = Count;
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

        Placed(from, to, changed);
    }

    /// <summary>
    /// The places of a block are right. Where one changed, the block's table is asked at the next check that finds every place right: a
    /// list walked once, or whose entities move each tick, never pays for it. After the places: another walk of a parallel
    /// stage that reads the table finds them written.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Placed(int from, int to, bool changed)
    {
        ref int only = ref _tables[from >> Shift];
        if (changed) Volatile.Write(ref only, 0);
        else if (only == 0) Volatile.Write(ref only, TableOf(ref _places[from], to - from));
    }

    /// <summary>What <see cref="_tables"/> says of <paramref name="count"/> places from <paramref name="places"/>.</summary>
    private static int TableOf(ref long places, int count)
    {
        int table = 0;
        bool alive = true;
        for (nint i = 0; i < count; i++)
        {
            int its = (int)(Unsafe.Add(ref places, i) >> 32);
            if (its == 0) alive = false;
            else if (table == 0) table = its;
            else if (its != table) return Several;
        }

        return alive ? table : ~table;
    }

    /// <summary>
    /// Whether every place of a block checked at <paramref name="before"/> is right without a look at it: the one table that holds its
    /// entities (<paramref name="table"/>, <see cref="_tables"/>) lost none since, nor did they lose their rows. One that is not
    /// alive has no table that could say so: only what rewrites whole tables (a restored snapshot) brings it back, which the
    /// world's log does not name entities for.
    /// </summary>
    private bool Vouched(int table, long before)
    {
        if (table < 0)
        {
            if (table == Several || before < _world.Unlogged) return false;
            table = ~table;
            if (table == 0) return true;
        }

        return table != 0 && _world.Tables[table] is { } only && only.LastVacated <= before;
    }

    /// <summary>
    /// Bring the places of the block [<paramref name="from"/>, <paramref name="to"/>), checked at <paramref name="before"/>, up to date at
    /// <paramref name="seen"/>: nothing to do where its table vouches for them, else its ids are tested against the entities that left
    /// their rows since (<see cref="VacatedRows"/>), else each place is compared with its table (<see cref="Check{TRows}"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Refresh<TRows>(int from, int to, long before, long seen) where TRows : struct, IRows
    {
        // One table holds them all and no row of it lost its entity: nor did theirs. A block changed since says 0, before any count.
        if (!Vouched(Volatile.Read(ref _tables[from >> Shift]), before))
        {
            if (_world.VacatedRows.Between(before, seen, Count - from, out int mask) is { } vacated)
            {
                FindVacated(vacated, mask, from, before, seen);
                return;
            }

            // The gate of a loop over handles (EntityWalk), read here: a field of the walk would cost the loop a register.
            if (typeof(TRows) != typeof(NoRows) && Count > 2 * EntityWalk.Distance && LookupLanes.Prefetches(_world, TRows.Size, CacheSizes.L2OrLastLevel))
                Check<TRows>(from, to, before == 0);
            else Check<NoRows>(from, to, before == 0);
        }

        Volatile.Write(ref _checked[from >> Shift], seen); // after the places
    }

    /// <summary>
    /// Look up the entities of the block from <paramref name="from"/> that are in <paramref name="vacated"/>: the others are where they
    /// were, or not alive as they were. With it the blocks after it (<see cref="Together"/>) that were checked at the same count, so the misses
    /// of their few lookups overlap; not in a walk whose body moves rows, which would check them again at each block.
    /// </summary>
    private void FindVacated(ulong[] vacated, int mask, int from, long before, long seen)
    {
        ref var ids = ref MemoryMarshal.GetArrayDataReference(_ids);
        ref long places = ref MemoryMarshal.GetArrayDataReference(_places);
        ref ulong bits = ref MemoryMarshal.GetArrayDataReference(vacated); // mask + 1 of them at least
        Span<ulong> found = stackalloc ulong[Together]; // per block: its entities that are in the set
        int first = from >> Shift, end = first + 1, last = (Count + Block - 1) >> Shift;
        if (first == 0 || Volatile.Read(ref _checked[first - 1]) == seen) last = Math.Min(last, first + Together);
        else last = end;
        for (int block = first; block < last; block++)
        {
            if (block != first && Volatile.Read(ref _checked[block]) != before) break;
            end = block + 1;
            int start = block << Shift;
            ulong left = InSet(ref bits, mask, ref Unsafe.Add(ref ids, start), Math.Min(Block, Count - start));
            found[block - first] = left;
            for (; left != 0; left &= left - 1) LookupLanes.PrefetchRecord(_world, Unsafe.Add(ref ids, start + BitOperations.TrailingZeroCount(left)).Index);
        }

        for (int block = first; block < end; block++)
        {
            int start = block << Shift;
            bool changed = false; // not by an entity that is in the set for nothing
            for (ulong left = found[block - first]; left != 0; left &= left - 1)
            {
                int i = start + BitOperations.TrailingZeroCount(left);
                ref long place = ref Unsafe.Add(ref places, i);
                long now = Find(_world, Unsafe.Add(ref ids, i));
                changed |= now != place;
                place = now;
            }

            Placed(start, Math.Min(start + Block, Count), changed);
            Volatile.Write(ref _checked[block], seen); // after the places
        }
    }

    /// <summary>Which of the <paramref name="count"/> entities from <paramref name="ids"/>, 64 at most, are in the set: a bit each.</summary>
    private static ulong InSet(ref ulong bits, int mask, ref EntityId ids, int count)
    {
        // From the last to the first: a step is a doubling and an addition, where a bit put at its entity's place takes a shift more.
        ulong left = 0;
        ref var id = ref Unsafe.Add(ref ids, count);
        for (; count >= 8; count -= 8)
        {
            id = ref Unsafe.Subtract(ref id, 8);
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 7));
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 6));
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 5));
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 4));
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 3));
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 2));
            left = left * 2 + Bit(ref bits, mask, Unsafe.Add(ref id, 1));
            left = left * 2 + Bit(ref bits, mask, id);
        }

        for (; count > 0; count--)
        {
            id = ref Unsafe.Subtract(ref id, 1);
            left = left * 2 + Bit(ref bits, mask, id);
        }

        return left;
    }

    /// <summary>1 when entity <paramref name="id"/> is in the set, else 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Bit(ref ulong bits, int mask, in EntityId id)
    {
        uint bit = (uint)(id.Index & mask);
        return Unsafe.Add(ref bits, (nint)(bit >> 6)) >> (int)bit & 1;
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
        if (next >= Count) return 0;
        int end = Math.Min(next + Block, Count); // next is a block's first
        long before = Volatile.Read(ref _checked[next >> Shift]); // read before the places (another walk may have written them)
        if (before != seen) Refresh<TRows>(next, end, before, seen);
        return end - next;
    }

    /// <summary>The entity whose place is <paramref name="place"/>, for an element of a walk that began at <paramref name="changes"/>.</summary>
    internal Entity At(ref long place, long changes)
    {
        if (changes != _changes) ThrowChanged(); // also: the places may be another array by now
        return new Entity(_world, _ids[IndexOf(ref place)]);
    }

    // ---------------- passes: ForEach (ArityGenerator's, for 1 to 9 components) ----------------

    /// <summary>The kinds of a pass's filter, as type arguments: a pass without one tests nothing.</summary>
    private readonly struct Unfiltered
    {
        public static readonly QueryFilter Filter = default;
    }

    private readonly struct Filtered;

    /// <summary>
    /// A pass begins; true when this call has to end it (<see cref="_open"/>), false inside another pass over the list. Of two systems of
    /// a parallel stage that pass over the list at once one may end it for both: nothing may change the list there anyway.
    /// </summary>
    private bool BeginPass()
    {
        if (Passing) return false;
        _open = Closed;
        return true;
    }

    private void EndPass() => _open = _world;

    private bool Passing => !ReferenceEquals(_open, _world);

    /// <summary>
    /// The places from <paramref name="from"/>, a block's first, are right up to the index returned: one block, and those after it that
    /// need no check and are in the same table. <paramref name="table"/> is what <see cref="_tables"/> says of each.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Settle<TRows>(int from, out int table) where TRows : struct, IRows
    {
        long seen = _world.Vacated;
        int block = from >> Shift, end = Math.Min(from + Block, Count);
        long before = Volatile.Read(ref _checked[block]);
        if (before != seen) Refresh<TRows>(from, end, before, seen);
        table = Volatile.Read(ref _tables[block]);
        if (table == 0) Volatile.Write(ref _tables[block], table = TableOf(ref _places[from], end - from));
        while (end < Count && Volatile.Read(ref _checked[++block]) == seen && Volatile.Read(ref _tables[block]) == table) end = Math.Min(end + Block, Count);
        return end;
    }

    /// <summary>Whether <see cref="Column{T}"/> has the rows of every entity in <paramref name="table"/>: it has the column, and no row lacks the component.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe bool HasRows<T>(int table) where T : struct, IComponent
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<T>() && ComponentType<T>.Bit < DirectRows.Bits)
            return DirectRows.At(_world.Hot.Direct, table, ComponentType<T>.Bit) > DirectRows.Entry;
        ref var entry = ref _world.ByBitOf(table)[ComponentType<T>.Bit];
        return entry.Column != null && entry.Bits == 0;
    }

    /// <summary>Row 0 of <typeparamref name="T"/> in <paramref name="table"/> (<see cref="HasRows{T}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref T Column<T>(int table) where T : struct, IComponent => ref Entity.Row<T>(ref _world.ByBitOf(table)[ComponentType<T>.Bit], 0);

    private static void ThrowPassing() => throw ChangedInPass();

    private static InvalidOperationException ChangedInPass() => new("The list was changed by the body of its own ForEach");

    private int IndexOf(ref long place) =>
        (int)(Unsafe.ByteOffset(ref MemoryMarshal.GetArrayDataReference(_places), ref place) / sizeof(long));

    private static void ThrowIndex(int index) => throw new ArgumentOutOfRangeException(nameof(index), index, "Not an index of the list.");

    // A throw and nothing else: with a branch here the JIT takes it to return, and every Add saves registers around the call.
    private void ThrowRefused() => throw Refused();

    private Exception Refused() => Passing ? ChangedInPass() : Foreign();

    private static void ThrowForeign() => throw Foreign();

    private static ArgumentException Foreign() => new("The entity is of another world than the list, or a default handle.");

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
