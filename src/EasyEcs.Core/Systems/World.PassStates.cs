using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace EasyEcs;

/// <summary>A dense id per <typeparamref name="TKey"/>, the type that names a kind of pass state: its slot in each world (<see cref="World.PassState"/>).</summary>
internal static class PassStates<TKey>
{
    public static readonly int Id = Interlocked.Increment(ref PassStates.Count) - 1;
}

/// <summary>The count of <see cref="PassStates{TKey}"/>.</summary>
internal static class PassStates
{
    public static int Count;
}

/// <summary>A pass state that keeps memory for later passes, which <see cref="World.TrimExcess"/> lets go.</summary>
internal interface IPassPool
{
    void Trim();
}

// What passes keep in a world from one run to the next: the tile steps and kept neighbors of a method, the lists the
// chunks of a pass emit into (EmitPool). A slot per kind, of the world: it goes with the world, and with the types of an
// unloaded plugin (ForgetTypes).
public sealed partial class World
{
    private object[] _passStates = [];

    /// <summary>The state in slot <paramref name="id"/> (<see cref="PassStates{TKey}.Id"/>), or null. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object PassState(int id)
    {
        var states = Volatile.Read(ref _passStates);
        return (uint)id < (uint)states.Length ? states[id] : null;
    }

    /// <summary>
    /// Keep <paramref name="state"/> in slot <paramref name="id"/>, unless another thread kept one of its type first; returns
    /// the one kept. Cold: a pass's first run in this world, and systems of one parallel stage may start theirs at once.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal T KeepPassState<T>(int id, T state) where T : class
    {
        using (Shared())
        {
            var states = _passStates;
            if ((uint)id < (uint)states.Length && states[id] is T kept) return kept;
            if (id >= states.Length) Array.Resize(ref states, Math.Max(id + 1, states.Length * 2));
            Volatile.Write(ref states[id], state);
            Volatile.Write(ref _passStates, states);
            return state;
        }
    }
}
