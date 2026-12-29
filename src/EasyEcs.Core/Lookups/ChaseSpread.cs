using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EasyEcs;

/// <summary>
/// How far apart the entities lie that a run of rows chases, from a sample of the ids its rows hold: the gate of a pass
/// (<see cref="Lookup{T}.PrefetchesPastL2"/>) knows only how much memory a chase could land on. Many rows often chase few
/// entities (a horde and its players), created together: those stay in the cache in a world of any size, where a prefetch
/// has no miss to hide and costs as much as the chase. Generated code samples a run of <see cref="FewestRows"/> rows or more,
/// and keeps the answer for the runs of the next <see cref="KeptRows"/> rows.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct ChaseSpread
{
    /// <summary>The rows a run needs for the sample to cost a few hundredths of its chases; a shorter one prefetches unasked.</summary>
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
        if (id.Version == 0) return;
        int index = ~id.Index;
        if (_low == 0) _low = _high = index;
        else (_low, _high) = (Math.Max(_low, index), Math.Min(_high, index));
    }

    /// <summary>
    /// Whether the records between the ids seen, and as many rows of <typeparamref name="T"/>, are past the cache the row
    /// form's chases prefetch from (one core's L2). A sample that misses a far target only leaves that chase its cache miss.
    /// </summary>
    public readonly bool PastL2<T>() where T : struct, IComponent =>
        LookupLanes.PastCache((long)(_low - _high) * (Unsafe.SizeOf<EntityMeta>() + Unsafe.SizeOf<T>()), CacheSizes.L2OrLastLevel);
}
