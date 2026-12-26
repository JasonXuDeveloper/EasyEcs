using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// An ECS world: entities, their components, singletons and the systems that update them. Worlds are fully
/// isolated; the recommended server layout is one world per thread, which needs no synchronization at all.
/// </summary>
public sealed partial class World : IDisposable
{
    /// <summary>
    /// The entity records. Never shrinks (handles index it without bounds checks); grows by doubling under the structural
    /// gate. Held in <see cref="Hot"/>, beside the tables' column entries a handle reads next.
    /// </summary>
    internal unsafe NativeArray<EntityMeta> Meta
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Hot.MetaBlock, Hot.MetaData, Hot.MetaLength);
        set
        {
            Hot.MetaBlock = value.Block;
            Hot.MetaData = value.Data;
            Hot.MetaLength = value.Length;
        }
    }

    /// <summary>What every handle access reads of the world, on one cache line (<see cref="HotFields"/>).</summary>
    internal HotFields Hot;

    // Next never-used id, and recycled ids (LIFO, so hot ids stay hot and arrays stay bounded by peak population).
    private int _nextId;
    private NativeArray<int> _freeIds; // a block of Native's, as long as Meta (all destroyed at once), so destroys grow nothing: Grow keeps it so
    private int _freeIdCount;
    private int _entityCount;

    // Change tick: stamped into the rows of tracked components (ITracked) on every write. Grows by one per system
    // stage, once after each update, once per capture and restore (writes after them are newer than the snapshot) and
    // once per index catch-up outside a pass that found written rows; 64 bits never wrap.
    private ulong _changeTick = 1;

    /// <summary>
    /// The current change tick, stamped into tracked components' rows on every write (<see cref="ITracked"/>).
    /// </summary>
    public ulong ChangeTick => _changeTick;

    private readonly WorldOptions _options;
    private bool _disposed;

    /// <summary>
    /// A new, empty world configured by <paramref name="options"/> (null: the defaults). O(<see cref="WorldOptions.InitialEntityCapacity"/>):
    /// allocates the entity array and the empty table.
    /// </summary>
    public World(WorldOptions options = null)
    {
        _options = options ?? new WorldOptions();
        Hot.Tables = new Archetype[16];
        Hot.ByBits = new Archetype.Lookup[16][];
        Direct = new DirectRows(Native);
        Meta = AllocateMeta(Math.Max(1, _options.InitialEntityCapacity), true);
        Meta.Populate(); // the initial capacity is a reservation: its records written without a fault per page
        _freeIds = NativeArray<int>.Allocate(Native, Meta.Length, true); // destroying what the initial capacity made room for grows nothing either
        _freeIds.Populate();
        _queryLookup = _queryCache.GetAlternateLookup<QueryLookup>();
        _columnSpares = new ColumnSpares(Native);
        _emptyArchetype = GetOrCreateArchetype(default);
        ArgumentOutOfRangeException.ThrowIfNegative(_options.DestroyLogCapacity, nameof(options));
        if (_options.DestroyLogCapacity > 0) _destroyLog = new DestroyRecord[_options.DestroyLogCapacity];
        Collectible.Track(this); // held weakly: a world nobody holds stops mentioning its bits
    }

    /// <summary>Number of alive entities. O(1).</summary>
    public int EntityCount => _entityCount;

    /// <summary>All alive entities in id order (diagnostics: O(capacity)).</summary>
    public EntityEnumerator Entities => new(this);

    /// <summary>Pre-size entity storage so creating up to <paramref name="capacity"/> entities, and destroying them, never grows it.</summary>
    public void EnsureEntityCapacity(int capacity)
    {
        using (Structural())
        {
            if (Meta.Length < capacity)
                Grow(capacity, true, true);
        }
    }

    /// <summary>
    /// Pre-size the table <paramref name="prefab"/>'s instances go to, and the entity storage, so the next
    /// <paramref name="count"/> <see cref="Instantiate(Prefab)"/> calls never grow them: a wave of spawns pays its
    /// growth before the tick. Instances whose groups put them in another table (<see cref="GroupBy{T}"/>) grow that
    /// one. For a prefab with members, every member's table. O(components) plus one growth. Owner thread only.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative, or its instances would pass the most entities a world holds.</exception>
    public void Reserve(Prefab prefab, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        // Every table's rows are at most the prefab's entities: once their total fits, no product below overflows.
        if ((long)prefab.Store.EntityCount * count > Array.MaxLength - _nextId)
            throw new ArgumentOutOfRangeException(nameof(count), count, "More entities than a world can hold.");
        using (Structural())
        {
            var tables = prefab.Store._allArchetypes;
            for (int i = 0; i < tables.Length; i++)
            {
                if (tables[i].Count == 0) continue;
                var target = TableFor(tables[i]);
                target.Reserve(target.Count + tables[i].Count * count, true);
                ReserveBeside(target, tables[i].Count * count);
            }

            ReserveIds(prefab.Store.EntityCount * count, true);
            StorageVersion++; // columns may have moved: a pass in progress refreshes its refs
        }
    }

    /// <summary>
    /// Fill the pools of the <see cref="DynamicBuffer{T}"/> lists <paramref name="prefab"/>'s instances hold, so the
    /// first writes to the buffers of the next <paramref name="count"/> instances take a list instead of allocating one:
    /// each type's pool is filled (<see cref="DynamicBuffer{T}.FillPool"/>) until it holds one list per instance and
    /// per member holding the buffer, two for the cells of a tile a Jacobi step steps (a <c>ref Tile</c> parameter or a
    /// cell method stepping its tile, without <c>[GaussSeidel]</c>: the step's second buffer is a list of the cells too). The lists have <see cref="DynamicBuffer{T}.MaxPooledLength"/> elements (set it first
    /// to the length the buffers reach), so a large count of a buffer that stays short costs memory for nothing.
    /// Not cumulative within a world: prefabs holding the same buffer type share its pool, which this fills up to the
    /// larger of their counts. The pools are the process's, but each world's reserve is its own: it comes beside what the
    /// other worlds reserved, until the world is disposed. A snapshot holds the lists it captured, and the rows written
    /// after the capture take copies, past the count: a world that keeps a snapshot reserves again after the capture.
    /// O(components + lists) allocations once. Owner thread only.
    /// </summary>
    public void ReserveBuffers(Prefab prefab, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var tables = prefab.Store._allArchetypes;
        for (int i = 0; i < tables.Length; i++)
        {
            var table = tables[i];
            for (int c = 0; c < table.Components.Length; c++)
            {
                var info = ComponentInfo.Of(table.Components[c]);
                if (!info.IsBuffer || table.Count == 0) continue;
                // The rows of every table of the prefab holding this buffer type (a member's tables too): one list each.
                int rows = 0;
                for (int t = 0; t < tables.Length; t++)
                {
                    int column = tables[t].ColumnIndex(table.Components[c]);
                    if (column < 0 || tables[t].Count == 0) continue; // the empty tables the prefab passed through
                    if (t < i) { rows = -1; break; } // counted with the first table holding it
                    for (int slot = 0; slot < tables[t].Count; slot++)
                        if (tables[t].Has(column, slot)) rows++;
                }
                if (rows <= 0) continue;
                int bit = table.Components[c];
                if (bit >= _reservedLists.Length) Array.Resize(ref _reservedLists, bit + 1);
                _reservedLists[bit] = info.ReservePool((int)Math.Min((long)rows * count, Array.MaxLength), _reservedLists[bit]);
            }
        }
    }

    // The lists ReserveBuffers reserved for this world, by the component bit of the buffer: its share of what the pools keep.
    private int[] _reservedLists = [];

    private void ReleaseBufferReserve(int bit)
    {
        if (_reservedLists[bit] != 0) ComponentInfo.Of(bit).ReleaseReserve(_reservedLists[bit]);
        _reservedLists[bit] = 0;
    }

    private void ReleaseBufferReserves()
    {
        for (int bit = 0; bit < _reservedLists.Length; bit++) ReleaseBufferReserve(bit);
    }

    /// <summary>Create an entity without components. O(1) amortized. Owner thread only (see docs/content/guide/performance/threading.md).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // structural change: keeps the loops that call it lean
    public Entity CreateEntity()
    {
        using (Structural())
        {
            int id = AllocateId();
            Place(id, _emptyArchetype);
            return new Entity(this, id, Meta[id].Version);
        }
    }

    // CreateEntity(in T1..Tn) is generated (World.Structural.g.cs): one archetype placement, no intermediate moves.

    /// <summary>
    /// Create an entity with a copy of every component of <paramref name="prefab"/>. Values are copied as they are: a
    /// <see cref="DynamicBuffer{T}"/> gets a list of its own, indexes learn the new entity, tracked components count as
    /// written now. O(components): one row copy, no table search after the first instance. A prefab with members
    /// creates them all and returns the entity of the one passed (O(members × components)). Owner thread only (see
    /// docs/content/guide/performance/threading.md).
    /// </summary>
    public Entity Instantiate(Prefab prefab) => prefab.IsGroup ? InstantiateGroup(prefab) : Copy(prefab.Row, false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Entity InstantiateGroup(Prefab prefab)
    {
        ArriveAll(prefab.Store);
        return Arrived(prefab.Id);
    }

    /// <summary>
    /// Mark the buffer lists of this world, a prefab's, uncounted (<see cref="BufferStore.Uncounted"/>): its instances
    /// share them in worlds on several threads at once. A prefab's world is small: O(rows × buffer columns).
    /// </summary>
    internal void MarkBuffersUncounted()
    {
        foreach (var table in _allArchetypes)
            for (int c = 0; c < table.Columns.Length; c++)
                if (table.Info(c).IsBuffer) BufferStore.MarkUncounted(Unsafe.As<Array>(table.Columns[c]), table.Count);
    }

    /// <summary>
    /// <see cref="Instantiate(Prefab)"/> for <c>entities.Length</c> copies of <paramref name="prefab"/>, whose handles
    /// are written to <paramref name="entities"/>: one pass through the structural gate and at most one table growth.
    /// O(count × components). Owner thread only.
    /// </summary>
    public void Instantiate(Prefab prefab, Span<Entity> entities) => InstantiateMany(prefab, new Handles(entities));

    /// <summary>
    /// <see cref="Instantiate(Prefab, Span{Entity})"/> for <paramref name="count"/> copies of
    /// <paramref name="prefab"/> whose handles nobody reads: no span to fill. One pass through the structural gate and at
    /// most one table growth. O(count × components), allocation-free once the table and the entity storage have room.
    /// Owner thread only.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative; nothing is changed.</exception>
    public void Instantiate(Prefab prefab, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        InstantiateMany(prefab, new NoHandles(count));
    }

    private void InstantiateMany<TNew>(Prefab prefab, TNew created) where TNew : struct, INewEntities, allows ref struct
    {
        if (prefab.IsGroup)
        {
            if (created.Count > 1) // before the first copy: a member's key, given twice
                using (Structural())
                    ClaimGroup(prefab.Store, created.Count);
            for (int i = 0; i < created.Count; i++) created.Set(i, InstantiateGroup(prefab));
            return;
        }

        using (Structural())
        {
            if (created.Count == 0) return;
            var (source, from) = Source(prefab.Row);
            ClaimRows(source, from, 1, created.Count);
            var target = TableFor(source);
            int first = PlaceRows(target, created);
            target.CloneRows(source, from, first, created.Count, _changeTick);
            IndexRows(target, first, created.Count);
            RegroupRows(target, first, created.Count); // the prefab's values, this world's groups
        }
    }

    // Instantiate(prefab, in T1..Tn), Instantiate(prefab, entities, in T1..Tn) and Instantiate(prefab, count, in T1..Tn)
    // are generated (World.Structural.g.cs):
    // the table of the prefab's and the given components, found once per (prefab table, signature), one row copy, no moves.

    /// <summary>
    /// This world's table for instances of <paramref name="prefab"/> (not a group) with <paramref name="bits"/> given
    /// (the components of <paramref name="signature"/>), and the prefab's <paramref name="source"/> table and row.
    /// Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Archetype PrefabTable(Prefab prefab, int signature, ReadOnlySpan<ushort> bits, out Archetype source, out int from)
    {
        (source, from) = Source(prefab.Row);
        return TableFor(source, signature, bits);
    }

    /// <summary>
    /// Before <paramref name="count"/> copies of prefab row <paramref name="from"/> of <paramref name="source"/> are placed
    /// with <paramref name="given"/> written over them: the prefab's unique keys other than the given ones must be free
    /// (the given values claim theirs, ClaimAll). Folded to one test for tables without unique components. Inside the
    /// structural gate.
    /// </summary>
    private void ClaimPrefab(Archetype source, int from, int count, ReadOnlySpan<ushort> given)
    {
        if (!source.Unique || count == 0) return;
        var components = source.Components;
        for (int c = 0; c < components.Length; c++)
            if (ComponentInfo.Of(components[c]).Unique && !given.Contains(components[c]))
                UniqueIndex(components[c]).ClaimRows(source, c, from, 1, count, -1);
    }

    /// <summary>
    /// Finish new rows [<paramref name="first"/>, +<paramref name="count"/>) of <paramref name="target"/>: a prefab's
    /// copy whose given components (<paramref name="bits"/>) were written over it. Those the prefab lacked or kept
    /// disabled are present now and lose their <see cref="Disabled{T}"/> tag (as Set does), then indexes learn the rows
    /// and the prefab's values find their groups. Inside the structural gate.
    /// </summary>
    private void Instantiated(Archetype target, int first, int count, ReadOnlySpan<ushort> bits)
    {
        if (target.HasAbsent) GiveBack(target, first, count, bits);
        IndexRows(target, first, count);
        RegroupRows(target, first, count); // the given values chose their groups already: only the prefab's move
    }

    /// <summary>
    /// A new entity of this world with a copy of <paramref name="original"/>'s components: an entity of this world
    /// (<paramref name="sameWorld"/>, <c>Entity.Clone</c> is the public call) or a prefab's row. Inside the structural
    /// gate it takes.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // structural change: keeps the loops that call it lean
    internal Entity Copy(Entity original, bool sameWorld)
    {
        using (Structural())
        {
            var (source, from) = Source(original);
            if (sameWorld && source.HasCleanup && IsRetiredRow(source, from)) ThrowCloneRetired();
            ClaimRows(source, from, 1, 1); // a clone's unique keys are its original's: taken (null keys aside)
            var target = sameWorld ? source : TableFor(source);
            int id = AllocateId(); // may grow Meta: the original's row was read first
            int slot = Place(id, target);
            target.CloneRows(source, from, slot, 1, _changeTick);
            int version = MetaRef(id).Version;
            IndexRows(target, slot, 1);
            if (!sameWorld) RegroupRows(target, slot, 1); // a clone has its original's groups
            return new Entity(this, id, version);
        }
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowCloneRetired() =>
        throw new InvalidOperationException(
            "The entity is retired: it is only kept alive (tagged Retired) until its cleanup components are removed, and cannot be cloned");

    /// <summary>
    /// The new entities of a bulk creation: how many, and where their handles go. A type argument, so the JIT compiles
    /// the loop of each form, without a branch per row.
    /// </summary>
    private interface INewEntities
    {
        int Count { get; }

        /// <summary>Entity <paramref name="index"/> of the <see cref="Count"/> is <paramref name="entity"/>.</summary>
        void Set(int index, Entity entity);
    }

    /// <summary>The handles are written to the caller's span, as many entities as it is long.</summary>
    private readonly ref struct Handles(Span<Entity> entities) : INewEntities
    {
        private readonly Span<Entity> _entities = entities;

        public int Count => _entities.Length;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Set(int index, Entity entity) => _entities[index] = entity;
    }

    /// <summary>Nobody wants the handles: only the count.</summary>
    private readonly struct NoHandles(int count) : INewEntities
    {
        public int Count => count;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Set(int index, Entity entity) { }
    }

    /// <summary>
    /// Place <c>created.Count</c> new entities in consecutive rows at the end of <paramref name="target"/> (one
    /// growth of ids and rows) and hand <paramref name="created"/> their handles; returns the first row. Their values
    /// are the caller's to write. Inside the structural gate.
    /// </summary>
    private int PlaceRows<TNew>(Archetype target, TNew created) where TNew : struct, INewEntities, allows ref struct
    {
        ReserveIds(created.Count, false); // written next
        target.Reserve(target.Count + created.Count, false);
        int first = target.Count; // new rows go to the end, one after another
        for (int e = 0; e < created.Count; e++)
        {
            int id = AllocateId();
            Place(id, target);
            created.Set(e, new Entity(this, id, MetaRef(id).Version));
        }

        return first;
    }

    /// <summary>The table and row of <paramref name="entity"/> (an alive entity of any world).</summary>
    internal static (Archetype Table, int Row) Source(Entity entity)
    {
        var world = entity.World;
        if (world == null) Entity.ThrowStale();
        ref var meta = ref world!.Live(entity);
        return (world.TableOf(meta), meta.Slot);
    }

    /// <summary>This world's table with the components of <paramref name="source"/>, a prefab's table (cached per table).</summary>
    private Archetype TableFor(Archetype source)
    {
        _prefabTables ??= new();
        if (!_prefabTables.TryGetValue(new PrefabKey(source, -1), out var target))
            _prefabTables[new PrefabKey(source, -1)] = target = GetOrCreateArchetype(source.ComponentMask.Clone(), source);
        return target;
    }

    /// <summary>
    /// This world's table with the components of <paramref name="source"/>, a prefab's table, and <paramref name="bits"/>
    /// (the components of <paramref name="signature"/>), cached per both: an instance with given components goes
    /// straight there, no table of the prefab's components alone is made.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Archetype TableFor(Archetype source, int signature, ReadOnlySpan<ushort> bits) =>
        _prefabTables != null && _prefabTables.TryGetValue(new PrefabKey(source, signature), out var target) ? target : NewTableFor(source, signature, bits);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Archetype NewTableFor(Archetype source, int signature, ReadOnlySpan<ushort> bits)
    {
        var mask = source.ComponentMask.Clone();
        for (int i = 0; i < bits.Length; i++) mask.SetBit(bits[i]);
        return (_prefabTables ??= new())[new PrefabKey(source, signature)] = GetOrCreateArchetype(in mask, source);
    }

    // (A prefab's table, a signature of given components or -1) -> this world's table with all of them, found once.
    private System.Collections.Generic.Dictionary<PrefabKey, Archetype> _prefabTables;

    /// <summary>A key of <see cref="_prefabTables"/>: compared by reference, hashed by table id (no ValueTuple comparer).</summary>
    internal readonly struct PrefabKey(Archetype source, int signature) : IEquatable<PrefabKey>
    {
        public readonly Archetype Source = source;
        public readonly int Signature = signature;

        public bool Equals(PrefabKey other) => ReferenceEquals(Source, other.Source) && Signature == other.Signature;
        public override bool Equals(object obj) => obj is PrefabKey other && Equals(other);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(Source) * 31 + Signature;
    }

    /// <summary>
    /// Destroy <paramref name="entity"/> (a handle of this world; <c>Entity.Destroy</c> is the public call); a stale
    /// handle is ignored. An entity holding <see cref="ICleanupComponent"/>s is retired instead (see <see cref="Retire"/>).
    /// O(components). Owner thread only (see docs/content/guide/performance/threading.md).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // structural change: keeps the loops that call it lean
    internal void DestroyEntity(Entity entity)
    {
        PrepareCascade();
        using (Structural())
        {
            ref var meta = ref MetaRef(entity.Index); // ids of this world's handles are always < Meta.Length
            if (meta.Table == 0 || meta.Version != entity.Version) return;
            Destroy(ref meta, entity.Id);
            if (_targetCount != 0) FollowLinks();
        }
    }

    /// <summary>
    /// Destroy the entities of <paramref name="entities"/> (stale ids and repeats are skipped; an entity holding cleanup
    /// components is retired, as <see cref="Entity.Destroy"/> does) and return how many. One pass through the structural
    /// gate and one cascade for the whole list: a list of ids goes as <c>CollectionsMarshal.AsSpan(list)</c>, no copy.
    /// Destroy by filter with <c>DestroyAll</c>. O(entities). Owner thread only.
    /// </summary>
    public int DestroyEntities(params ReadOnlySpan<EntityId> entities)
    {
        int destroyed = 0;
        PrepareCascade();
        using (Structural())
        {
            // Past the cache, the records of the ids ahead (a list in random order misses on each one).
            bool ahead = LookupLanes.PrefetchesIds(this, entities.Length);
            if (ahead)
                for (int i = 0; i < LookupLanes.IdsAhead; i++) LookupLanes.PrefetchRecord(this, entities[i].Index);
            for (int i = 0; i < entities.Length; i++)
            {
                if (ahead && i + LookupLanes.IdsAhead < entities.Length) LookupLanes.PrefetchRecord(this, entities[i + LookupLanes.IdsAhead].Index);
                var id = entities[i];
                if ((uint)id.Index >= (uint)Meta.Length) continue; // an id of a larger world: not one of these
                ref var meta = ref MetaRef(id.Index);
                if (meta.Table != 0 && meta.Version == id.Version && Destroy(ref meta, id)) destroyed++;
            }

            if (_targetCount != 0) FollowLinks();
        }

        return destroyed;
    }

    /// <summary>
    /// Destroy alive <paramref name="entity"/> (<paramref name="meta"/> is its record): retire it when it holds cleanup
    /// components (see <see cref="Retire"/>), else free it, then remember it as a parent whose children follow. False
    /// when it was retired already (its children went then). Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Destroy(ref EntityMeta meta, EntityId entity)
    {
        if (!OwnTableOf(meta).HasCleanup) Free(ref meta, entity.Index);
        else if (!Retire(ref meta, entity.Index)) return false;
        Orphaned(entity);
        return true;
    }

    /// <summary>
    /// Destroy an entity whose table has cleanup columns: when the row holds a cleanup component, take its other
    /// components away and tag it <see cref="Retired"/>, keeping it alive; else free it. Like a freed entity, a retired
    /// one reports no removal: its other components leave their indexes, and their change ticks are cleared (not
    /// stamped), so <c>Removed</c> filters do not visit it (the destroy log reports the despawn). Returns false when the
    /// entity was retired already. Inside the structural gate. Cold: tables with cleanup columns only.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool Retire(ref EntityMeta meta, int id)
    {
        if (!OwnTableOf(meta).HoldsCleanup(meta.Slot))
        {
            Free(ref meta, id);
            return true;
        }

        bool retired = IsRetiredRow(OwnTableOf(meta), meta.Slot);
        AddBit(ref meta, id, RetiredBit);
        var archetype = OwnTableOf(meta);
        int slot = meta.Slot;
        bool removed = false;
        for (int c = 0; c < archetype.Components.Length; c++)
        {
            // Change-tick columns follow their component; a Disabled<T> tag goes with the removal of its component.
            var info = archetype.Info(c);
            ushort bit = archetype.Components[c];
            if (info.Cleanup || info.Owner >= 0 || info.DisabledOf >= 0 || bit == RetiredBit) continue;
            if (archetype.MarkAbsent(c, slot))
            {
                removed = true;
                if (_indexByBit != null) Unindex(bit, id);
            }
            else removed |= archetype.HasDisabled && DropDisabled(archetype, c, slot);

            // Never written nor removed: a despawn, not a removal (a removal before it is forgotten too, as Free forgets it).
            if (archetype.Tracked && info.Companion is var ticks and >= 0) archetype.SetTick(archetype.ColumnIndex(ticks), slot, 0);
        }

        if (removed) StorageVersion++; // passes re-read presence bits
        return !retired;
    }

    /// <summary>
    /// Whether row <paramref name="slot"/> of <paramref name="table"/> is a retired entity: kept alive by <c>Destroy</c>
    /// for its cleanup components, tagged <see cref="Retired"/> until they go.
    /// </summary>
    internal static bool IsRetiredRow(Archetype table, int slot) =>
        table.ColumnIndex(RetiredBit) is var tag and >= 0 && table.Has(tag, slot);

    /// <summary>Bit of the <see cref="Retired"/> tag.</summary>
    private static readonly ushort RetiredBit = ComponentType<Retired>.Bit;

    /// <summary>Destroy alive entity <paramref name="id"/> (<paramref name="meta"/> is its record). Inside the structural gate.</summary>
    private void Free(ref EntityMeta meta, int id)
    {
        var archetype = OwnTableOf(meta);
        int slot = meta.Slot;
        if (_freeIdCount == _freeIds.Length) _freeIds = _freeIds.Resized(Native, _freeIds.Length * 2);
        ReleaseRecord(ref meta, id, archetype);
        archetype.ReleaseBuffers(slot, 1);
        RemoveRow(archetype, slot);
        StorageVersion++;
    }

    /// <summary>
    /// The bookkeeping of freeing alive entity <paramref name="id"/> (<paramref name="meta"/> is its record) of
    /// <paramref name="archetype"/>, shared by <see cref="Free"/> and <see cref="FreeTable"/>: it leaves its indexes, the
    /// destroy log records it, its handles go stale and its id is recycled. Its row is the caller's to remove, and room
    /// for the id in the free list the caller's to make. Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReleaseRecord(ref EntityMeta meta, int id, Archetype archetype)
    {
        if (_indexByBit != null) Unindex(archetype, id);
        if (_destroyLog is { } log) LogDestroy(log, new EntityId(id, meta.Version));
        meta.Version++; // invalidates every outstanding handle
        meta.Table = 0;
        _entityCount--;
        _freeIds[_freeIdCount++] = id;
    }

    /// <summary>Destroy every alive row of <paramref name="match"/> that passes its filter; returns how many.</summary>
    private int DestroyMatching(QueryMatch match, ulong since)
    {
        int destroyed = 0;
        PrepareCascade();
        using (Structural())
        {
            var archetypes = match.Archetypes;
            for (int a = 0; a < archetypes.Length; a++)
            {
                var archetype = archetypes[a];
                if (archetype.AliveCount != 0 && archetype.Count == archetype.AliveCount && !archetype.HasCleanup &&
                    Volatile.Read(ref PassDepth) == 0 && new RowFilter(match.Filters[a], since).Mode(archetype) == RowFilter.All)
                    destroyed += FreeTable(archetype); // every row goes: no row moves, one clear
            }

            var op = new DestroyOp(); // the other tables row by row (the freed ones have no rows left)
            WalkDown(match, since, ref op);
            destroyed += op.Count;
            if (_targetCount != 0) FollowLinks();
        }

        return destroyed;
    }

    private struct DestroyOp : IRowOp
    {
        public int Count;

        public readonly bool Words(World world, Archetype table) => false;

        public readonly bool ApplyWord(World world, Archetype table, int word, ulong rows) => false;

        public void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (world.Destroy(ref world.MetaRef(entity.Index), entity)) Count++;
        }
    }

    /// <summary>
    /// Destroy every entity of <paramref name="archetype"/>, which has no tombstones, while no pass runs: free them
    /// (as <see cref="Free"/> does), then empty the table at once. Returns how many. Inside the structural gate. The ids
    /// are freed from the last row down, the order <see cref="Free"/> pushes them in while no pass runs, or with
    /// <paramref name="ascending"/> from the first row up, the order a pass that destroys each row frees them in.
    /// </summary>
    private int FreeTable(Archetype archetype, bool ascending = false)
    {
        int count = archetype.Count;
        if (_freeIds.Length < _freeIdCount + count)
            _freeIds = _freeIds.Resized(Native, (int)BitOperations.RoundUpToPowerOf2((uint)(_freeIdCount + count)));
        var rows = archetype.Slots.AsSpan(0, count);
        for (int k = 0; k < count; k++)
        {
            int slot = ascending ? k : count - 1 - k;
            int id = rows[slot].Index;
            Orphaned(rows[slot]);
            ReleaseRecord(ref MetaRef(id), id, archetype);
        }

        archetype.ReleaseBuffers(0, count);
        archetype.Clear();
        StorageVersion++;
        return count;
    }

    /// <summary>
    /// Make room for <paramref name="count"/> more entities (one growth: to what they need, or to twice the capacity when
    /// that is more, as <see cref="Archetype.Reserve"/>; <paramref name="prefault"/> as there). Inside the structural gate.
    /// </summary>
    private void ReserveIds(int count, bool prefault)
    {
        int needed = _nextId + Math.Max(0, count - _freeIdCount);
        if (needed <= Meta.Length) return;
        int doubled = Meta.Length * 2;
        Grow(Math.Max(needed, doubled), needed >= doubled, prefault);
    }

    /// <summary>
    /// The handle of entity <paramref name="id"/> if that incarnation is alive; false for a destroyed entity (even when
    /// its index was reused) and for <see cref="EntityId.Null"/>. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetEntity(EntityId id, out Entity entity)
    {
        if ((uint)id.Index < (uint)Hot.MetaLength && MetaRef(id.Index) is { Table: not 0 } meta && meta.Version == id.Version)
        {
            entity = new Entity(this, id);
            return true;
        }

        entity = default;
        return false;
    }

    /// <summary>The handle of entity <paramref name="id"/>; throws if that incarnation is not alive. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity GetEntity(EntityId id)
    {
        if (!TryGetEntity(id, out var entity)) Entity.ThrowStale();
        return entity;
    }

    /// <summary>Whether entity <paramref name="id"/> (that incarnation) is alive. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsAlive(EntityId id) => TryGetEntity(id, out _);

    /// <summary>
    /// The ids <c>ForEachCollected</c> keeps on the stack (512 bytes); a larger budget takes an array of at least the
    /// matching rows' size from the world (<see cref="TakeCollected"/>), only when more rows than this match.
    /// </summary>
    internal const int CollectedOnStack = 64;

    // The id arrays of ForEachCollected past CollectedOnStack, one per nesting level (a job it runs may call it again),
    // kept for the next run at that level. Not ArrayPool.Shared: under high memory load the pool drops its arrays at
    // every gen2 collection, so a rent after one allocated in steady state. Owner thread only.
    private EntityId[][] _collected = new EntityId[2][];
    private int _collectedDepth;

    /// <summary>
    /// The id array of the next nesting level of <c>ForEachCollected</c>, at least <paramref name="length"/> long
    /// (grown to a power of two, kept for the next run at that level); given back by <see cref="ReturnCollected"/>.
    /// </summary>
    internal EntityId[] TakeCollected(int length)
    {
        if (_collectedDepth == _collected.Length) Array.Resize(ref _collected, _collectedDepth * 2);
        ref var kept = ref _collected[_collectedDepth++];
        if (kept == null || kept.Length < length) kept = new EntityId[(int)BitOperations.RoundUpToPowerOf2((uint)length)];
        return kept;
    }

    /// <summary>Give back the array of the innermost <c>ForEachCollected</c> (<see cref="TakeCollected"/>).</summary>
    internal void ReturnCollected() => _collectedDepth--;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe ref EntityMeta MetaRef(int id) => ref Unsafe.Add(ref *Hot.MetaData, (nint)(uint)id); // ids are never negative: zero-extended

    /// <summary>
    /// The meta record of <paramref name="entity"/>, which must be alive (throws otherwise). Must be called inside the
    /// structural gate; the ref stays valid for the rest of it (only entity creation reallocates <see cref="Meta"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref EntityMeta Live(in Entity entity)
    {
        if (!ReferenceEquals(entity.World, this)) Entity.ThrowStale();
        ref var meta = ref MetaRef(entity.Index); // ids of this world's handles are always < Meta.Length
        if (meta.Version != entity.Version || meta.Table == 0) Entity.ThrowStale();
        return ref meta;
    }

    /// <summary>Take a recycled id or a new one (growing storage). Must be called inside the structural gate.</summary>
    private int AllocateId()
    {
        _entityCount++;
        if (_freeIdCount > 0) return _freeIds[--_freeIdCount];
        int id = _nextId++;
        if (id == Meta.Length) Grow(Meta.Length * 2, false, false);
        MetaRef(id).Version = 1; // versions start at 1: EntityId.Null (version 0) never names an entity
        return id;
    }

    /// <summary>
    /// Grow entity metadata to <paramref name="capacity"/> (cold path): <paramref name="sized"/> when the capacity is
    /// the one asked for (a reservation, a restore), not a doubling step (see <see cref="AllocateMeta"/>);
    /// <paramref name="prefault"/> when the records are written later (a user's reservation): the records and the free-id
    /// list faulted in now (<see cref="HugePages.Populate{T}(T[])"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int capacity, bool sized, bool prefault)
    {
        var grown = AllocateMeta(capacity, sized);
        if (prefault) grown.Populate();
        Meta.AsSpan().CopyTo(grown.AsSpan());
        Meta.Retire(); // a pass may still hold a record: freed once none runs
        Meta = grown;
        // As many ids as the records may be free at once (all destroyed): the free list grows with the records, so
        // destroying what a reservation made room for grows nothing. 4 bytes per id beside the record's 16.
        if (_freeIds.Length < capacity)
        {
            _freeIds = _freeIds.Resized(Native, capacity);
            if (prefault) _freeIds.Populate();
        }
        var indexes = _indexes;
        for (int i = 0; i < indexes.Length; i++) indexes[i]?.Reserve(capacity);
        StorageVersion++;
    }

    /// <summary>
    /// Entity records for <paramref name="length"/> ids. A large array (85,000 bytes and up) sized by a reservation
    /// (<paramref name="sized"/>: <see cref="EnsureEntityCapacity"/>, <c>Reserve</c>, <c>CreateEntities</c>, the
    /// initial capacity, a restore) goes to the pinned object heap (the unmanaged columns are native blocks, or pinned
    /// arrays where mimalloc does not load: NativeColumns); the steps of a doubling
    /// stay on the large object heap, which can still be compacted when asked to, so the arrays a doubling discards leave
    /// no hole for good. Neither heap compacts by default, so pinning moves nothing that would have moved. Each heap sets
    /// off a full collection once its own allocations since the last one pass its budget (3 MiB after a collection of a
    /// small heap): with the records on the pinned heap, a start-up of 100,000 entities stays under both, the large
    /// object heap left to the entity rows and the caller's own arrays (the handle span of <c>CreateEntities</c>). See
    /// decision D28 (docs/content/decisions.mdx).
    /// </summary>
    private NativeArray<EntityMeta> AllocateMeta(int length, bool sized) => NativeArray<EntityMeta>.Allocate(Native, length, sized);

    private readonly Archetype _emptyArchetype;

    /// <summary>
    /// Enumerates alive entities in id order; ids beyond the capacity captured at start are not visited. Entities
    /// destroyed during the walk are skipped, also after the records grew (the current records are read).
    /// </summary>
    public struct EntityEnumerator
    {
        private readonly World _world;
        private readonly int _length;
        private int _index;

        internal EntityEnumerator(World world)
        {
            _world = world;
            _length = world.Meta.Length;
            _index = -1;
        }

        /// <summary>The current living entity.</summary>
        public readonly Entity Current => new(_world, _index, _world.Meta[_index].Version);

        /// <summary>The enumerator itself (<c>foreach</c> support, no allocation).</summary>
        public readonly EntityEnumerator GetEnumerator() => this;

        /// <summary>Move to the next living entity (ids in ascending order). O(1) amortized per id.</summary>
        public bool MoveNext()
        {
            // The records grow, never shrink (Meta is assigned only by the constructor and Grow, which always grows), so
            // the captured length stays inside the current records: no range check per id.
            ref var meta = ref _world.Meta.Ref0;
            while (++_index < _length)
                if (Unsafe.Add(ref meta, _index).Table != 0)
                    return true;
            return false;
        }
    }
}
