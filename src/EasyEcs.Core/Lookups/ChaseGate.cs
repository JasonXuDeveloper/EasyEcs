using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EasyEcs;

/// <summary>
/// Whether a pass past its cache prefetches the rows it runs next: a field of a generated job, asked per run of rows. A run of
/// <see cref="ChaseSpread.FewestRows"/> rows or more samples where its targets lie (<see cref="ChaseSpread"/>); the answer
/// holds for the runs of the next <see cref="ChaseSpread.KeptRows"/> rows (a fused walk runs its jobs per block of rows). A
/// parallel pass copies the job per chunk, so no two threads share one. A default gate is open.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct ChaseGate
{
    private nint _kept; // the rows the last sample still answers for
    private bool _near;

    /// <summary>The targets last sampled lie past the cache, or none were sampled yet.</summary>
    public readonly bool IsOpen => !_near;

    /// <summary>Counts a run of <paramref name="rows"/> rows: whether it must sample its targets and <see cref="Keep"/> the answer.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsStale(nint rows) => rows >= ChaseSpread.FewestRows && (_kept -= rows) < 0;

    /// <summary>Keeps a sample's answer, <paramref name="open"/>, and returns it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Keep(bool open)
    {
        _kept = ChaseSpread.KeptRows;
        _near = !open;
        return open;
    }

    /// <summary>
    /// The gate of a vector loop over <paramref name="rows"/> rows chasing entities with a <typeparamref name="T"/> at the ids whose
    /// Index is lane <paramref name="lane"/> of every <paramref name="stride"/> lanes from <paramref name="column"/>: past the last-level cache.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Samples<T, TLane>(ref TLane column, int stride, int lane, nint rows) where T : struct, IComponent where TLane : unmanaged =>
        IsStale(rows) ? Keep(IsFar<T>(ref Unsafe.Add(ref Unsafe.As<TLane, int>(ref column), lane), stride, rows)) : IsOpen;

    // Static: a call on the gate would take the address of the job it lies in, which then stays in memory for the whole loop.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsFar<T>(ref int index, int stride, nint rows) where T : struct, IComponent
    {
        var spread = default(ChaseSpread);
        for (nint row = 0, step = rows / ChaseSpread.Sampled; row < rows; row += step) spread.AddIndex(Unsafe.Add(ref index, row * stride));
        return spread.PastLastLevel<T>();
    }
}
