using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyEcs;

/// <summary>
/// Handle to an entity: id + version + world (16 bytes). Every access validates the version, so a handle to a
/// destroyed entity never touches the entity that reused its id: questions (<see cref="IsAlive"/>,
/// <see cref="Has{T}"/>, <see cref="TryGet{T}"/>, <see cref="TryGetRef{T}"/>) answer false, accesses and changes
/// (<see cref="Get{T}"/>, <see cref="Read{T}"/>, <see cref="GetOrAdd{T}()"/>, <c>Set</c>, <c>Remove</c>) throw, and
/// <see cref="Destroy"/> does nothing. Safe to store and to compare.
/// </summary>
/// <remarks>
/// Refs returned by <see cref="Get{T}"/>/<see cref="GetOrAdd{T}()"/> point into the row of the entity's archetype table: use
/// them immediately and never keep them across a structural change of that entity (it moves the row) or an
/// <c>await</c>.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[System.Diagnostics.DebuggerTypeProxy(typeof(EntityDebugView))]
public readonly partial struct Entity : IEquatable<Entity>
{
    private readonly World _world;

    /// <summary>
    /// The entity's identity (index and incarnation): what to store in a component or send elsewhere to refer to it
    /// (<see cref="World.TryGetEntity(EntityId, out Entity)"/> turns it back into a handle).
    /// </summary>
    public readonly EntityId Id;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Entity(World world, int index, int version)
    {
        _world = world;
        Id = new EntityId(index, version);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Entity(World world, EntityId id)
    {
        _world = world;
        Id = id;
    }

    /// <summary>Index of the entity (<see cref="EntityId.Index"/>).</summary>
    internal int Index
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Id.Index;
    }

    /// <summary>Incarnation of <see cref="Index"/> (<see cref="EntityId.Version"/>).</summary>
    internal int Version
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Id.Version;
    }

    /// <summary>The handle's <see cref="Id"/>: store ids, not handles, in components.</summary>
    public static implicit operator EntityId(Entity entity) => entity.Id;

    /// <summary>The world owning the entity (null for <c>default</c>).</summary>
    public World World => _world;

    /// <summary>Whether this incarnation is alive. O(1).</summary>
    public bool IsAlive => _world != null && _world.IsAlive(Id);

    /// <summary>
    /// Whether the entity has component <typeparamref name="T"/>; false for a destroyed or default handle. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Has<T>() where T : struct, IComponent => !Unsafe.IsNullRef(ref Find<T>(false));

    // Has<T1..Tn>() is generated (Entity.Structural.g.cs) on top of HasAll.

    /// <summary>Whether the entity has every component of <paramref name="bits"/>: one meta lookup for all of them.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasAll(ReadOnlySpan<ushort> bits)
    {
        var archetype = LocateArchetype(out int slot, false);
        if (archetype == null) return false;
        for (int i = 0; i < bits.Length; i++)
            if (Unsafe.IsNullRef(ref Column(archetype, bits[i], slot, false))) return false;
        return true;
    }

    /// <summary>
    /// Ref to component <typeparamref name="T"/>; throws if the entity does not have it or is not alive. Counts as a
    /// write of a tracked component (<see cref="ITracked"/>). O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T Get<T>() where T : struct, IComponent
    {
        ref T value = ref Find<T>(true);
        if (default(T) is ITracked) Stamp<T>(_world, Index);
        return ref value;
    }

    /// <summary>
    /// Read-only ref to component <typeparamref name="T"/>; throws if the entity does not have it or is not alive. Not
    /// a write: a tracked component (<see cref="ITracked"/>) is not stamped. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly T Read<T>() where T : struct, IComponent
    {
        return ref Find<T>(true);
    }

    /// <summary>
    /// Ref to component <typeparamref name="T"/> when the entity has it (<paramref name="found"/>), else a null ref:
    /// check <paramref name="found"/> before using it. False when the entity is not alive. Counts as a write of a
    /// tracked component when found. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T TryGetRef<T>(out bool found) where T : struct, IComponent
    {
        ref T value = ref Find<T>(false);
        found = !Unsafe.IsNullRef(ref value);
        if (default(T) is ITracked && found) Stamp<T>(_world, Index);
        return ref value;
    }

    /// <summary>
    /// Ref to component <typeparamref name="T"/>, or a null ref when the entity does not have it or is not alive. Not a
    /// write: nothing is stamped. O(1). Generated code calls it (a view's <c>TryGetX</c> finds each component once).
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never), MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T RefOrNull<T>() where T : struct, IComponent => ref Find<T>(false);

    /// <summary>
    /// Copy of component <typeparamref name="T"/> if the entity has it; false when it does not or is not alive. Not a
    /// write. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet<T>(out T value) where T : struct, IComponent
    {
        ref T found = ref Find<T>(false);
        bool has = !Unsafe.IsNullRef(ref found);
        value = has ? found : default;
        return has;
    }

    /// <summary>
    /// Ref to <typeparamref name="T"/> in the entity's row. When the entity does not have it (no column, or the row
    /// lost the component) or is not alive: a null ref, or with <paramref name="strict"/> (an inlined constant) a throw
    /// straight from the failing test, so an access has no null ref to test again. One meta line plus one of the
    /// addresses by table and component (<see cref="DirectRows"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe ref T Find<T>(bool strict) where T : struct, IComponent
    {
        ref var meta = ref Record(strict);
        if (!strict && Unsafe.IsNullRef(ref meta)) return ref Unsafe.NullRef<T>();
        return ref At<T>(_world, in meta.Table, meta.Slot, strict);
    }

    /// <summary>
    /// Ref to <typeparamref name="T"/> in row <paramref name="slot"/> of the table with id <paramref name="table"/>, an alive
    /// entity's place (from its record, or kept by an <see cref="EntityList"/>); as <see cref="Find{T}"/> when the row lacks it.
    /// </summary>
    // The table by reference: a copy of the record's was one more move in every handle access (HandlePrefetchBenchmark.ListOfTwo).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe ref T At<T>(World world, scoped in int table, int slot, bool strict) where T : struct, IComponent
    {
        // A JIT-time constant: a managed column has no address to take, its entry holds the array.
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            ref var lookup = ref Column(world.ByBitOf(table), ComponentType<T>.Bit, slot, strict, false, out _);
            if (!strict && Unsafe.IsNullRef(ref lookup)) return ref Unsafe.NullRef<T>();
            return ref Row<T>(ref lookup, slot);
        }

        // One load says where the column is when every row has the component, and that there is none.
        nint rows = DirectRows.At(world.Hot.Direct, table, ComponentType<T>.Bit);
        if (rows <= DirectRows.Entry
            && Unsafe.IsNullRef(ref rows == 0 ? ref Missing(ComponentType<T>.Bit, strict) : ref Column(world.ByBitOf(table), ComponentType<T>.Bit, slot, strict, true, out rows)))
            return ref Unsafe.NullRef<T>();
        return ref Unsafe.Add(ref Unsafe.AsRef<T>((void*)rows), slot);
    }

    /// <summary>Row <paramref name="slot"/> of component <typeparamref name="T"/> in <paramref name="archetype"/>, or a null ref when the row lacks it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ref T At<T>(Archetype archetype, int slot) where T : struct, IComponent
    {
        ref var lookup = ref Column(archetype, ComponentType<T>.Bit, slot, false);
        if (Unsafe.IsNullRef(ref lookup)) return ref Unsafe.NullRef<T>();
        return ref Row<T>(ref lookup, slot);
    }

    /// <summary><paramref name="value"/> into row <paramref name="slot"/> of <paramref name="archetype"/>, when the row has <typeparamref name="T"/> (<c>Run</c> after a move).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CarryTo<T>(Archetype archetype, int slot, in T value) where T : struct, IComponent
    {
        ref T row = ref At<T>(archetype, slot);
        if (!Unsafe.IsNullRef(ref row)) row = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe ref T Row<T>(ref Archetype.Lookup lookup, int slot) where T : struct, IComponent
    {
        // A JIT-time constant: an unmanaged column's row 0 is cached in the entry (a block that never moves, see Lookup.Rows).
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<T>())
            return ref Unsafe.Add(ref Unsafe.AsRef<T>((void*)lookup.Rows), slot);
        return ref Unsafe.Add(ref Archetype.Row0<T>(lookup.Column), slot);
    }

    /// <summary>
    /// The entity's record when the handle is alive, else a null ref (or with <paramref name="strict"/> a throw). Matching
    /// versions mean a live entity, which has a table: destroying an entity, restoring a snapshot and disposing the world
    /// all move the version of every record without one.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref EntityMeta Record(bool strict)
    {
        var world = _world;
        if (world != null)
        {
            ref var meta = ref world.MetaRef(Index); // ids of this world's handles are always < Meta.Length
            if (meta.Version == Version) return ref meta;
        }

        if (strict) ThrowStale();
        return ref Unsafe.NullRef<EntityMeta>();
    }

    /// <summary>
    /// The entity's table and row; when the handle is destroyed or default, null (or with <paramref name="strict"/>
    /// a throw).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Archetype LocateArchetype(out int slot, bool strict)
    {
        ref var meta = ref Record(strict);
        if (!strict && Unsafe.IsNullRef(ref meta))
        {
            slot = 0;
            return null;
        }

        slot = meta.Slot;
        return _world.TableOf(meta);
    }

    /// <summary>The column entry of <paramref name="bit"/> in <paramref name="archetype"/> when row <paramref name="slot"/> has it, else a null ref.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref Archetype.Lookup Column(Archetype archetype, uint bit, int slot, bool strict) =>
        ref Column(archetype.ByBit, bit, slot, strict, false, out _);

    /// <summary>
    /// The entry of <paramref name="bit"/> in a table's column entries <paramref name="map"/> when row
    /// <paramref name="slot"/> has it, else a null ref. With <paramref name="row"/> (an inlined constant: the component is
    /// unmanaged and the caller reads its row) <paramref name="rows"/> is its row 0, which also says whether the table
    /// has the column: one load for both. Without it the column says so, and <paramref name="rows"/> is 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe ref Archetype.Lookup Column(Archetype.Lookup[] map, uint bit, int slot, bool strict, bool row, out nint rows)
    {
        rows = 0;
        if (bit >= (uint)map.Length) return ref Missing(bit, strict);
        // bit < map.Length: no bounds check. Column and presence bits share the entry's cache line.
        ref var lookup = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(map), bit);
        if (row) rows = lookup.Rows;
        if (row ? rows == 0 : lookup.Column == null) return ref Missing(bit, strict);
        // Presence bits cover the table's capacity and the slot is below it: no bounds check.
        nint bits = lookup.Bits; // read once: the test and the word's address share it
        if (bits != 0 && (Unsafe.Add(ref Unsafe.AsRef<ulong>((void*)bits), (uint)slot >> 6) & (1UL << slot)) == 0)
            return ref Missing(bit, strict);
        return ref lookup;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref Archetype.Lookup Missing(uint bit, bool strict)
    {
        if (strict) ThrowMissing(bit);
        return ref Unsafe.NullRef<Archetype.Lookup>();
    }

    // Structural changes and cold paths take the handle by value: a loop calling them keeps its handle in registers
    // (a call through `this` would take its address and store it to memory on every row, even when the call is rare).
    [MethodImpl(MethodImplOptions.NoInlining)] // structural change: keeps the loops that call it lean
    private static ref T AddCore<T>(World world, int id, int version, scoped in T initial) where T : struct, IComponent
    {
        if (world == null) ThrowStale(); // a default handle
        using (world.Structural())
        {
            ref var meta = ref world.Live(new Entity(world, id, version));
            ushort bit = ComponentType<T>.Bit;
            // A disabled T is there, paused: it comes back with the value it kept (as Enable), not reset to default.
            if (world.OwnTableOf(meta).HasDisabled && world.EnableRow<T>(ref meta, id, version)) return ref world.Row<T>(ref meta, bit);
            if (ComponentType<T>.Unique) world.Claim(id, initial); // the initial value's key, before the row moves
            var table = world.AddBit(ref meta, id, bit); // the entity's table now
            ref T value = ref Unsafe.Add(ref table.Base<T>(bit), meta.Slot);
            value = initial;
            world.StampRow<T>(in meta);
            if (ComponentType<T>.Indexed) world.IndexAdded(id, version, in value); // the initial value's key
            return ref value;
        }
    }

    /// <summary>
    /// Ref to component <typeparamref name="T"/>, adding it (default) first if missing; a disabled
    /// <typeparamref name="T"/> is enabled with the value it kept (<see cref="Enable{T}"/>). Counts as a write of a tracked
    /// component. O(1); when missing, O(1) if the entity's table has a column for it (the row only gets its presence bit
    /// back), else O(c) amortized: the row moves to the table with the column (c components copied).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T GetOrAdd<T>() where T : struct, IComponent
    {
        ref T value = ref Find<T>(false);
        if (Unsafe.IsNullRef(ref value)) return ref AddCore<T>(_world, Index, Version, default); // throws for a handle that is not alive
        if (default(T) is ITracked) Stamp<T>(_world, Index);
        return ref value;
    }

    /// <summary>
    /// Ref to component <typeparamref name="T"/>, adding it with <paramref name="value"/> first if missing (its key
    /// indexed, its group joined, as <c>Set</c> would); an entity that has it keeps its own value, and a disabled
    /// <typeparamref name="T"/> is enabled with the value it kept (<see cref="Enable{T}"/>). Counts as a write of a
    /// tracked component. The generated <c>GetOrAddHealth(100)</c> calls it. Same cost as <see cref="GetOrAdd{T}()"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T GetOrAdd<T>(scoped in T value) where T : struct, IComponent
    {
        ref T current = ref Find<T>(false);
        if (Unsafe.IsNullRef(ref current)) return ref AddCore(_world, Index, Version, in value); // throws for a handle that is not alive
        if (default(T) is ITracked) Stamp<T>(_world, Index);
        return ref current;
    }

    /// <summary>Stamp entity <paramref name="id"/>'s row of tracked component <typeparamref name="T"/>, which it has (cold path).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Stamp<T>(World world, int id) where T : struct, IComponent
    {
        ref var meta = ref world.MetaRef(id);
        StampAt<T>(world, meta.Table, meta.Slot);
    }

    /// <summary>Stamp tracked component <typeparamref name="T"/> of row <paramref name="slot"/> of the table with id <paramref name="table"/>, which has it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void StampAt<T>(World world, int table, int slot) where T : struct, IComponent
    {
        // The change-tick column's entry holds the column and its word summaries: a word already at this tick takes the
        // row's bit and the row its tick, and a word new to it finds its block, all without loading the table.
        ref var ticks = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(world.ByBitOf(table)), ComponentType<T>.TicksBit);
        ulong tick = world.ChangeTick;
        // The row's tick first: its line is often cold, and after the word's branch (either way, by the data) its store waited
        // for the mispredictions (ChangeTrackingBenchmark.Tick, 1,000 writes: 4 % of a write).
        Unsafe.Add(ref Unsafe.AsRef<RowTick>((void*)ticks.Rows), slot).Value = tick;
        var words = (WordTicks*)ticks.Words;
        ref var word = ref words[slot >> 6];
        if (word.Write == tick) word.Rows |= 1UL << slot; // shift is mod 64
        else Archetype.RaiseWord(words, slot, 1UL << slot, tick); // the word's tick moves: its block and the column's latest tick too
    }

    /// <summary>
    /// Stamp tracked component <typeparamref name="T"/> of <paramref name="entity"/> where it is now (a write through a
    /// <see cref="Mut{T}"/>): nothing when the entity is gone or lacks the component. Rows of one table are stamped by
    /// one thread at a time (parallel chunks own whole blocks of rows, <see cref="World.ChunkRows(World.ParallelWork, Archetype[], bool, int, int)"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // per write, not per row: keeps the row loops lean
    internal static void Stamp<T>(Entity entity) where T : struct, IComponent
    {
        var archetype = entity.LocateArchetype(out int slot, false);
        if (archetype == null || Unsafe.IsNullRef(ref Column(archetype, ComponentType<T>.Bit, slot, false))) return;
        archetype.Stamp<T>(slot, entity._world.ChangeTick);
    }

    /// <summary>
    /// Set component <typeparamref name="T"/> to <paramref name="value"/> unless the entity already has that value: true
    /// when it set it (as <c>Set</c> does: added if missing, stamped, indexed), false when the value was equal (nothing
    /// written, nothing stamped, no index touched). Equality as <see cref="Mut{T}.SetIfChanged"/>. Throws if the entity is
    /// not alive. O(1) plus the comparison when equal, <c>Set</c>'s cost otherwise. Owner thread only.
    /// </summary>
    public bool SetIfChanged<T>(in T value) where T : struct, IComponent
    {
        ref T current = ref Find<T>(false);
        if (!Unsafe.IsNullRef(ref current) && Values.Same(in current, in value)) return false;
        Set(in value); // throws for a handle that is not alive
        return true;
    }

    // Set(in T1..Tn) and Remove<T1..Tn>() are generated (Entity.Structural.g.cs).

    /// <summary>
    /// Disable component <typeparamref name="T"/>: the entity keeps its value but lacks it (queries, <c>Has</c>,
    /// <c>Get</c>) until <see cref="Enable{T}"/>, and gets the tag <see cref="Disabled{T}"/>. Counts as a removal for
    /// <c>[Removed&lt;T&gt;]</c>; an indexed component leaves its index. Returns false when the entity lacks
    /// <typeparamref name="T"/> (or has it disabled already); throws if it is not alive. O(1); the first disable in a
    /// table moves the row once (to the table with the tag's column). Not for an <see cref="ICleanupComponent"/> (it must
    /// stay to be released) or <see cref="ChildOf"/> (a parent's destruction must find its children): those throw.
    /// Owner thread only.
    /// </summary>
    public bool Disable<T>() where T : struct, IComponent
    {
        ThrowIfNotDisableable<T>();
        if (_world == null) ThrowStale();
        using (_world!.Structural())
        {
            ref var meta = ref _world.Live(this);
            return _world.DisableBit(ref meta, Index, ComponentType<T>.Bit, DisabledType<T>.Bit);
        }
    }

    /// <summary>Throws for a component <c>Disable</c> refuses (a cleanup component, <see cref="ChildOf"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfNotDisableable<T>() where T : struct, IComponent
    {
        if (default(T) is ICleanupComponent || typeof(T) == typeof(ChildOf)) ThrowNotDisableable<T>(); // JIT-time constants
    }

    [DoesNotReturn, MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowNotDisableable<T>() =>
        throw new InvalidOperationException($"{typeof(T).Name} cannot be disabled: remove it instead");

    /// <summary>
    /// Give back a component disabled by <see cref="Disable{T}"/>, with the value it kept (<c>Set</c> would replace it).
    /// Counts as a write of a tracked component; an indexed one rejoins its index. Returns false when
    /// <typeparamref name="T"/> is not disabled; throws if the entity is not alive. O(1). Owner thread only.
    /// </summary>
    public bool Enable<T>() where T : struct, IComponent
    {
        if (_world == null) ThrowStale();
        using (_world!.Structural())
        {
            return _world.EnableRow<T>(ref _world.Live(this), Index, Version);
        }
    }

    /// <summary>Whether component <typeparamref name="T"/> is disabled (<see cref="Disable{T}"/>): the entity has <see cref="Disabled{T}"/>. O(1).</summary>
    public bool IsDisabled<T>() where T : struct, IComponent => Has<Disabled<T>>();

    /// <summary>
    /// A new entity of the same world with a copy of every component of this one (a <see cref="DynamicBuffer{T}"/> gets
    /// a list of its own, indexes learn the copy, tracked components count as written now); throws if this entity is
    /// not alive. To create entities from a template, use a <see cref="Prefab"/>. O(components). Owner thread only.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The entity is retired: kept alive only for its cleanup components (<see cref="Retired"/>).
    /// </exception>
    public Entity Clone()
    {
        if (_world == null) ThrowStale();
        return _world!.Copy(this, true);
    }

    /// <summary>
    /// Boxed copies of the entity's components, disabled ones marked; none when it is not alive. For diagnostics (the
    /// debugger shows the same): cold, allocates. O(components). Owner thread only.
    /// </summary>
    public ComponentValue[] Describe() => World.Describe(this);

    /// <summary>Destroy the entity; a destroyed handle is ignored. O(components).</summary>
    public void Destroy() => _world?.DestroyEntity(this);

    // Throw-only helpers without NoInlining: the JIT then sees they never return, keeps the throw out of the
    // caller's register allocation and never inlines them anyway.
    [DoesNotReturn]
    internal static void ThrowStale() => throw new InvalidOperationException("Entity is not alive (destroyed, or a default handle)");

    [DoesNotReturn]
    private static void ThrowMissing(uint bit) =>
        throw new InvalidOperationException($"Entity has no {ComponentInfo.Of((int)bit).Type.Name} component");

    /// <summary>Whether both handles name the same entity of the same world: id and version. O(1).</summary>
    public bool Equals(Entity other) => this == other;

    /// <inheritdoc cref="Equals(Entity)"/>
    public override bool Equals(object obj) => obj is Entity other && Equals(other);

    /// <summary>A hash of the id and version. O(1).</summary>
    public override int GetHashCode() => Id.GetHashCode(); // cheap: hashed per dictionary lookup (relation indexes)

    /// <summary><c>Entity 3v1</c>: the id's index and version.</summary>
    public override string ToString() => $"Entity {Id}";

    /// <inheritdoc cref="Equals(Entity)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in Entity left, in Entity right) => left.Id == right.Id && ReferenceEquals(left._world, right._world);

    /// <summary>Whether the handles name different entities (or worlds). O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in Entity left, in Entity right) => !(left == right);
}
