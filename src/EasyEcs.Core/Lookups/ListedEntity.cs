using System;
using System.Runtime.CompilerServices;

namespace EasyEcs;

/// <summary>
/// An entity a walk over an <see cref="EntityList"/> is at: its components by reference, found through the row the list
/// kept, or as the entity's own access finds them once the structure changed. The generated members read through it too
/// (<c>target.Health</c>, <c>target.HasArmor</c>); what changes the entity goes through its <see cref="Entity"/>
/// (<c>target.Entity.Destroy()</c>).
/// </summary>
public readonly ref struct ListedEntity
{
    private readonly EntityList _list;
    private readonly ref long _at; // where the list keeps the place: which entity this is
    private readonly long _place; // 0: not alive when it was checked
    private readonly long _seen, _changes;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ListedEntity(EntityList list, ref long at, long place, long seen, long changes)
    {
        _list = list;
        _at = ref at;
        _place = place;
        _seen = seen;
        _changes = changes;
    }

    /// <summary>The entity's handle, for everything but reading and writing its components. O(1).</summary>
    /// <exception cref="InvalidOperationException">The list was changed since the walk reached the entity.</exception>
    public Entity Entity => _list.At(ref _at, _changes);

    /// <summary>Whether the entity is alive (<see cref="Entity.IsAlive"/>): a list keeps the destroyed ones until they are removed. O(1).</summary>
    public bool IsAlive
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Placed(out _) || _list.At(ref _at, _changes).IsAlive;
    }

    /// <summary>Whether the entity's place in <paramref name="world"/> is known: it is alive and nothing moved since it was checked.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Placed(out World world)
    {
        world = _list._world; // read at each access: a field more would not stay in a register (a loop has five that survive calls)
        return world.Vacated == _seen && _place != 0;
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

    /// <summary><see cref="Entity.Has{T}"/> of the entity: false when it is not alive. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Has<T>() where T : struct, IComponent => !Unsafe.IsNullRef(in Find<T>());

    /// <summary><see cref="Entity.TryGet{T}"/> of the entity: a copy, not a write. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet<T>(out T value) where T : struct, IComponent
    {
        ref readonly T row = ref Find<T>();
        bool found = !Unsafe.IsNullRef(in row);
        value = found ? row : default;
        return found;
    }

    /// <summary>The entity's row of <typeparamref name="T"/>, unstamped, or a null ref: without the component or not alive.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref readonly T Find<T>() where T : struct, IComponent
    {
        if (!Placed(out var world)) return ref LostFind<T>(_list, ref _at, _changes);
        return ref Entity.At<T>(world, (int)(_place >> 32), (int)_place, false);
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

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ref readonly T LostFind<T>(EntityList list, ref long at, long changes) where T : struct, IComponent =>
        ref list.At(ref at, changes).RefOrNull<T>();
}
