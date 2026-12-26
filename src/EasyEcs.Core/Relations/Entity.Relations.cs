using System;
using System.Runtime.CompilerServices;

namespace EasyEcs;

public readonly partial struct Entity
{
    /// <summary>
    /// Link the entity to <paramref name="relation"/>'s target: append it to the entity's
    /// <see cref="DynamicBuffer{T}"/> (added first if missing) and to the relation index. Returns the entity. O(1)
    /// amortized; structural only when the buffer is added. Throws if the entity is not alive.
    /// </summary>
    public Entity Link<T>(in T relation) where T : struct, IRelation
    {
        if (_world == null) ThrowStale();
        GetOrAdd<DynamicBuffer<T>>().Add(relation);
        _world!.LiveRelations<T>()?.Add(Index, Version, relation.Target);
        return this;
    }

    /// <summary>
    /// Drop the entity's links of kind <typeparamref name="T"/> to <paramref name="target"/> (every element with that
    /// target). Returns how many went; the buffer counts as written only when one did. O(links of the entity). Throws if the entity is
    /// not alive.
    /// </summary>
    public int Unlink<T>(EntityId target) where T : struct, IRelation
    {
        if (_world == null) ThrowStale();
        ref var links = ref Find<DynamicBuffer<T>>(false); // one lookup, no stamp: a removal stamps below
        if (Unsafe.IsNullRef(ref links)) return 0;
        var index = _world!.LiveRelations<T>();
        int removed = 0;
        for (int i = links.Count - 1; i >= 0; i--)
        {
            if (links[i].Target != target) continue;
            links.RemoveAtSwapBack(i);
            index?.RemoveAt(Index, i, links.Count + 1, target);
            removed++;
        }

        if (removed == 0) return 0; // nothing written: [Changed<DynamicBuffer<T>>] does not see the entity
        Stamp<DynamicBuffer<T>>(_world, Index);
        return removed;
    }

    /// <summary>Whether the entity links to <paramref name="target"/> with a <typeparamref name="T"/>. O(links of the entity).</summary>
    public bool Links<T>(EntityId target) where T : struct, IRelation
    {
        ref var links = ref Find<DynamicBuffer<T>>(false);
        if (Unsafe.IsNullRef(ref links)) return false;
        foreach (ref readonly var relation in links)
            if (relation.Target == target) return true;
        return false;
    }
}
