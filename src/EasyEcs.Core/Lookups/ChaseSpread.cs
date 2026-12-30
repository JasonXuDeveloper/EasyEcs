using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EasyEcs;

/// <summary>
/// How far apart the entities lie that a run of rows chases, from a sample of the ids its rows hold: the gate of a pass
/// (<see cref="Lookup{T}.PrefetchesPastL2"/>, <see cref="Lookup{T}.PrefetchesPastLastLevel"/>) knows only how much memory a chase could land on. Many rows often chase few
/// entities (a horde and its players), created together: those stay in the cache in a world of any size, where a prefetch
/// has no miss to hide and costs as much as the chase. <see cref="ChaseGate"/> says when a
/// generated job samples.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct ChaseSpread
{
    /// <summary>The rows a run needs for the sample to cost a few hundredths of its chases; a shorter one goes by the last sample.</summary>
    public const int FewestRows = 256;

    /// <summary>The rows of later runs a sample answers for: a walk in blocks of <see cref="FewestRows"/> rows samples one in 17.</summary>
    public const int KeptRows = 4096;

    /// <summary>The rows sampled of a run, spread evenly over it.</summary>
    public const int Sampled = 16;

    private int _low, _high; // the least and the greatest index seen, both stored complemented: 0, a default, is none yet

    /// <summary>Counts <paramref name="id"/> in; a default id (a row chasing nothing) says nothing.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(EntityId id)
    {
        if (id.Version != 0) AddIndex(id.Index);
    }

    /// <summary>Counts an entity's <paramref name="index"/> in; 0 is left out, as the lane of a default id holds it too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddIndex(int index)
    {
        if (index == 0) return;
        index = ~index;
        if (_low == 0) _low = _high = index;
        else (_low, _high) = (Math.Max(_low, index), Math.Min(_high, index));
    }

    /// <summary>
    /// Whether the records between the ids seen, and as many rows of <typeparamref name="T"/>, are past the cache the row
    /// form's chases prefetch from (one core's L2). A sample that misses a far target only leaves that chase its cache miss.
    /// </summary>
    public readonly bool PastL2<T>() where T : struct, IComponent => Past<T>(CacheSizes.L2OrLastLevel);

    /// <summary><see cref="PastL2{T}"/> for a vector loop's chases, which prefetch past the last-level cache.</summary>
    internal readonly bool PastLastLevel<T>() where T : struct, IComponent => Past<T>(CacheSizes.LastLevel);

    private readonly bool Past<T>(long cache) where T : struct, IComponent =>
        LookupLanes.PastCache((long)(_low - _high) * (Unsafe.SizeOf<EntityMeta>() + Unsafe.SizeOf<T>()), cache);
}
