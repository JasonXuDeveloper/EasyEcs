using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;

namespace EasyEcs;

// Types of an assembly leaving the world: game logic loaded into a collectible AssemblyLoadContext and reloaded.
public sealed partial class World
{
    // Counts RemoveTypes calls: a snapshot taken before one names tables that no longer exist.
    internal int TypesRemoved;

    /// <summary>
    /// Remove from this world everything of the types of <paramref name="assembly"/>: its systems (OnDestroy runs),
    /// singletons, indexes and groupings, and its components from every entity (the entities stay, without them).
    /// Tables that had such a column are dropped, with every cache that names them, so the world holds no reference
    /// to the assembly any more: once every world removed it, its collectible context can unload, and when it does,
    /// EasyEcs reuses its component bits.
    /// <br/>
    /// To reload game logic and keep its data: <see cref="Save(System.Buffers.IBufferWriter{byte})"/>, remove the types, unload the old context, load the
    /// new version, then <see cref="Load(System.ReadOnlySpan{byte}, bool)"/> (types are saved by type id, so the new version's components take the
    /// values). Owner thread only, not during a pass or an update. O(entities with such components + tables + cached
    /// queries); allocates (cold).
    /// </summary>
    public void RemoveTypes(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        RemoveTypes(type => Collectible.Uses(type, a => a == assembly));
    }

    /// <summary>
    /// <see cref="RemoveTypes(Assembly)"/> for every assembly loaded into <paramref name="context"/> (a plugin and the
    /// libraries it brought).
    /// </summary>
    public void RemoveTypes(AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        RemoveTypes(type => Collectible.Uses(type, a => AssemblyLoadContext.GetLoadContext(a) == context));
    }

    private void RemoveTypes(Func<Type, bool> doomed)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(World));
        ThrowIfIterating(nameof(RemoveTypes));

        // Systems first: their OnDestroy may still use the types (remove a singleton, destroy entities).
        for (int i = 0; i < SystemRows.Length; i++)
            if (SystemRows[i].Code is { Type: { } type } && doomed(type))
                RemoveSystem(i);

        var bits = new List<ushort>();
        var mask = default(BitMask);
        for (int bit = 0; bit < ComponentInfo.Count; bit++)
            if (ComponentInfo.TryOf(bit) is { } info && doomed(info.Type))
            {
                bits.Add((ushort)bit);
                mask.SetBit(bit);
            }

        using (Structural())
        {
            var dropped = new HashSet<Archetype>();
            foreach (var table in _allArchetypes)
                if (table.ComponentMask.Intersects(in mask))
                    dropped.Add(table);
            foreach (var table in dropped) Strip(table, bits);

            Drop(dropped, bits, in mask);
            ForgetTypes(doomed, bits);
            TypesRemoved++;
            StorageVersion++;
            Native.FreeRetired(); // outside passes: the dropped tables' blocks
        }

        ComponentInfo.Reclaim(); // the bits of a context that unloaded already
    }

    /// <summary>Move every row of <paramref name="table"/> to the table without the columns of <paramref name="bits"/> (its groups kept). Inside the gate.</summary>
    private void Strip(Archetype table, List<ushort> bits)
    {
        if (table.Count == 0) return;
        var kept = table.ComponentMask.Clone();
        foreach (var bit in bits) kept.ClearBit(bit);
        var transition = new Transition(table, GetOrCreateArchetype(in kept, table));
        for (int slot = table.Count - 1; slot >= 0; slot--) // from the last row: a moved row is filled by none
        {
            int id = table.Slots[slot].Index;
            if (id >= 0) MoveTo(ref MetaRef(id), id, transition);
        }
    }

    /// <summary>
    /// Delete <paramref name="dropped"/> (emptied tables) and every cache that names them or <paramref name="bits"/>:
    /// the registry, transition edges, cached queries, the prefab tables. Inside the gate.
    /// </summary>
    private void Drop(HashSet<Archetype> dropped, List<ushort> bits, in BitMask mask)
    {
        Unregister(dropped);
        foreach (var table in _allArchetypes)
            table.ClearEdges(); // caches: rebuilt by the next change, never towards a dropped table

        foreach (var pair in _queryCache)
        {
            bool mentions = false;
            foreach (var bit in bits) mentions |= pair.Key.Mentions(bit);
            if (mentions) _queryCache.TryRemove(pair.Key, out _);
            else Volatile.Write(ref pair.Value.Match, pair.Value.Match.Without(dropped));
        }

        ResetQueryMemo(); // after the cache: refilled by the next queries
        ForgetPairs(dropped);

        if (_prefabTables != null)
            foreach (var pair in new List<KeyValuePair<PrefabKey, Archetype>>(_prefabTables))
                if (pair.Key.Source.ComponentMask.Intersects(in mask) || dropped.Contains(pair.Value))
                    _prefabTables.Remove(pair.Key);
    }

    /// <summary>
    /// The singletons, indexes, key reservations, groupings, orders, target rules, parallel work, pass states and sort
    /// spares of the types. Inside the gate.
    /// </summary>
    private void ForgetTypes(Func<Type, bool> doomed, List<ushort> bits)
    {
        for (int i = 0; i < _singletons.Length; i++)
            if (_singletons[i] != null && doomed(_singletons[i].GetType()))
                Volatile.Write(ref _singletons[i], null);

        for (int i = 0; i < _indexes.Length; i++)
            if (_indexes[i] != null && doomed(_indexes[i].GetType()))
                _indexes[i] = null;

        foreach (var bit in bits)
        {
            if (_indexByBit != null && bit < _indexByBit.Length) _indexByBit[bit] = null;
            if (_groupByBit != null && bit < _groupByBit.Length) _groupByBit[bit] = null;
            if (bit < _setUp.Length) _setUp[bit] = false;
            if (bit < _reservedLists.Length) ReleaseBufferReserve(bit);
            if (bit < _reservedKeys.Length) _reservedKeys[bit] = 0; // a type reusing the bit reserves its own
        }

        ForgetOrders(doomed, bits);
        _columnSpares.Clear(); // spare columns of the sorts, managed ones typed by the removed components too

        for (int i = _ruleCount - 1; i >= 0; i--)
            if (doomed(_rules[i].GetType()))
            {
                _rules.AsSpan(i + 1, _ruleCount - i - 1).CopyTo(_rules.AsSpan(i));
                _rules[--_ruleCount] = null;
            }

        lock (_parallelWorkLock)
        {
            var work = (ParallelWork[])_parallelWork.Clone();
            for (int i = 0; i < work.Length; i++)
                if (work[i] != null && doomed(work[i].GetType()))
                    work[i] = null;
            Volatile.Write(ref _parallelWork, work);
        }

        for (int i = 0; i < _passStates.Length; i++) // what a pass keeps (its types are the plugin's)
            if (_passStates[i] != null && doomed(_passStates[i].GetType()))
                _passStates[i] = null;

        // Copies of rows a later Load or MoveEntities would reuse: rebuilt on demand.
        _loadSnapshot = null;
        _arrivals?.Dispose();
        _arrivals = null;
    }

    /// <summary>
    /// Whether this world mentions component <paramref name="bit"/>: a table, a cached query, a grouping, an index or an
    /// order request (<see cref="OrderRows{T, TOrder}"/>), which a type reusing the bit would otherwise take for its own.
    /// Read from the thread of an unloading context; every structure read is a snapshot or a concurrent dictionary.
    /// </summary>
    internal bool Mentions(int bit)
    {
        foreach (var table in Volatile.Read(ref _allArchetypes))
            if (table.ComponentMask.HasBit(bit))
                return true;
        foreach (var key in _queryCache.Keys)
            if (key.Mentions(bit))
                return true;
        return GroupTablesOf(bit) != null || IndexOf(bit) != null || RequestedOrder(bit) != null;
    }
}
