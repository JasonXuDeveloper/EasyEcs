using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// The code <see cref="World.ForEachRuns{TJob}"/> runs on each run of rows: a struct, called once per run with its rows'
/// entities and columns (<see cref="ComponentRun"/>), the loop over the rows its own.
/// </summary>
public interface IForEachRun
{
    /// <summary>Runs on one run of rows: every row holds every component of the walk's set.</summary>
    void Execute(in ComponentRun run);
}

/// <summary>
/// A run of rows of one table that <see cref="World.ForEachRuns{TJob}"/> hands its job: <see cref="Count"/> rows, their
/// entities and the columns of the walk's components, the world's own memory (no copy). Valid during
/// <see cref="IForEachRun.Execute"/> only: the walk freezes the world's structure, so no row moves meanwhile.
/// </summary>
public readonly unsafe ref struct ComponentRun
{
    private readonly Archetype _table;
    private readonly int _first;
    private readonly ref readonly BitMask _components;
    private readonly ref readonly BitMask _writes;

    internal ComponentRun(Archetype table, int first, int count, ref readonly BitMask components, ref readonly BitMask writes)
    {
        _table = table;
        _first = first;
        Count = count;
        _components = ref components;
        _writes = ref writes;
    }

    /// <summary>How many rows the run holds (at least one).</summary>
    public int Count { get; }

    /// <summary>The entity of each row. O(1).</summary>
    public ReadOnlySpan<EntityId> Entities => new(_table.Slots.Data + _first, Count);

    /// <summary>
    /// The rows' values of component <typeparamref name="T"/>, read only. O(1).
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not one of the walk's components.</exception>
    public ReadOnlySpan<T> Read<T>() where T : unmanaged, IComponent
    {
        int bit = ComponentType<T>.Bit;
        if (!_components.HasBit(bit)) ThrowNotIn(typeof(T), "components");
        return new((T*)Column(bit, sizeof(T)), Count);
    }

    /// <summary>
    /// The rows' values of component <typeparamref name="T"/>, written in place; a tracked <typeparamref name="T"/> was
    /// stamped as written at the world's current tick when the run was handed out. O(1).
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not one of the walk's writes.</exception>
    public Span<T> Write<T>() where T : unmanaged, IComponent
    {
        int bit = ComponentType<T>.Bit;
        if (!_writes.HasBit(bit)) ThrowNotIn(typeof(T), "writes");
        return new((T*)Column(bit, sizeof(T)), Count);
    }

    /// <summary>The address of the run's first row in the column of component <paramref name="bit"/> (<paramref name="size"/> bytes a row).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal nint Column(int bit, int size) => _table.ByBit[bit].Rows + (nint)_first * size;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowNotIn(Type type, string set) =>
        throw new ArgumentException($"{type.Name} is not in the walk's {set} (World.ForEachRuns)");
}

/// <summary>
/// Visits the runs of rows of a match (<see cref="World.VisitRuns{TVisitor}"/>): the shared walk of
/// <see cref="World.ForEachRuns{TJob}"/> and EasyEcs.Native's runs and host systems.
/// </summary>
internal interface IRunVisitor
{
    /// <summary>Rows [<paramref name="first"/>, <paramref name="first"/> + <paramref name="count"/>) of <paramref name="table"/>, each passing the match.</summary>
    void Visit(Archetype table, int first, int count);
}

public sealed partial class World
{
    /// <summary>
    /// Runs <paramref name="job"/> on each run of rows holding every component of <paramref name="components"/>, a set
    /// made at run time (<see cref="ComponentSet.With(Type)"/>): a host that learns its types at registration (a
    /// scripting layer, a system of another language through EasyEcs.Native) walks the world's own columns, a call per
    /// run of rows rather than per row (<see cref="ComponentRun.Read{T}"/>, <see cref="ComponentRun.Write{T}"/>). A run is
    /// rows of one table that all hold the components (rows lacking one, as a <c>Remove</c> may leave them in their table,
    /// split runs). The tracked components of <paramref name="writes"/> (the access mask: the components the job writes,
    /// a subset of <paramref name="components"/>) are stamped as written at <see cref="ChangeTick"/> when each run is
    /// handed out, so <c>[Changed&lt;T&gt;]</c> passes see them. The world's structure is frozen while the walk runs: a
    /// structural change from the job throws <see cref="InvalidOperationException"/>, which leaves the walk (the runs
    /// handed out so far keep what the job wrote) and the world as it was. Serial, on the calling thread.
    /// O(tables + runs) plus O(rows / 64) for a table whose rows must be tested, and a lookup of the set's match per call;
    /// allocation-free for sets of up to 64 components.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="components"/> holds no component, a singleton or a managed
    /// component, or <paramref name="writes"/> holds what <paramref name="components"/> does not.</exception>
    public void ForEachRuns<TJob>(ComponentSet components, ComponentSet writes, ref TJob job) where TJob : struct, IForEachRun
    {
        if (_disposed) throw new ObjectDisposedException(nameof(World));
        var mask = components.Components;
        var written = writes.Components;
        Span<ushort> scratch = stackalloc ushort[64];
        int count = mask.CopyBits(scratch);
        var bits = count <= scratch.Length ? scratch[..count] : Bits(in mask, count);
        Span<int> ticks = count <= 64 ? stackalloc int[64] : new int[count];
        ticks = ticks[..count];
        if (count == 0 || components.HasSingletons || writes.HasSingletons || !mask.ContainsAll(in written))
            throw Refused(count, components.HasSingletons || writes.HasSingletons);
        if (RunTicks(bits, in written, ticks) is { } managed) throw Unmanaged(managed);
        var match = Volatile.Read(ref GetQueryEntry(bits, default).Match);
        var walk = new JobWalk<TJob>(ref job, in mask, in written, ticks, _changeTick);
        bool froze = Gate.FreezeAlone();
        try
        {
            VisitRuns(match, ref walk);
        }
        finally
        {
            if (froze) Gate.ThawAlone();
        }
    }

    /// <summary>The bits of a set of more than 64 components (rare: an array).</summary>
    private static ushort[] Bits(in BitMask mask, int count)
    {
        var bits = new ushort[count];
        mask.CopyBits(bits);
        return bits;
    }

    /// <summary>
    /// The change-tick column of each of <paramref name="bits"/> that <paramref name="writes"/> holds and that is tracked,
    /// else -1, into <paramref name="ticks"/>: what a run of them stamps. Null, or the first managed component's bit as
    /// the problem (its column has no address).
    /// </summary>
    private static int? RunTicks(ReadOnlySpan<ushort> bits, in BitMask writes, Span<int> ticks)
    {
        for (int i = 0; i < bits.Length; i++)
        {
            var info = ComponentInfo.Of(bits[i]);
            if (info.Managed) return bits[i];
            ticks[i] = writes.HasBit(bits[i]) ? info.Companion : -1;
        }

        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ArgumentException Refused(int count, bool singletons) => new(
        count == 0 ? "ForEachRuns: the set holds no component (it would walk every table)"
        : singletons ? "ForEachRuns: a singleton has no rows: the sets take components only"
        : "ForEachRuns: the writes hold a component the set does not");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ArgumentException Unmanaged(int bit) =>
        new($"ForEachRuns: {ComponentInfo.Of(bit).Type.Name} is managed, and a managed column has no address: the set takes unmanaged components only");

    /// <summary>
    /// Visits the runs of rows of <paramref name="match"/> in table order: a table whose rows all pass as one run, the
    /// others split where a row lacks a component or is a tombstone. O(tables + runs), plus O(rows / 64) for a table whose
    /// rows must be tested.
    /// </summary>
    internal static void VisitRuns<TVisitor>(QueryMatch match, ref TVisitor visitor) where TVisitor : struct, IRunVisitor, allows ref struct
    {
        var tables = match.Archetypes;
        for (int t = 0; t < tables.Length; t++)
        {
            var table = tables[t];
            if (table.AliveCount == 0) continue;
            var rows = new RowFilter(match.Filters[t], 0);
            int mode = rows.Mode(table), count = table.Count;
            if (mode == RowFilter.None) continue;
            if (mode == RowFilter.Test)
                for (int at = 0; rows.NextRun(table, ref at, count, out int length); at += length) visitor.Visit(table, at, length);
            else if (count == table.AliveCount) visitor.Visit(table, 0, count);
            else
                for (int at = 0; table.NextRun(ref at, count, out int length); at += length) visitor.Visit(table, at, length); // tombstones
        }
    }

    /// <summary>Stamps the run's rows of each change-tick column of <paramref name="ticks"/> (-1: none) at <paramref name="tick"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void StampRun(Archetype table, int first, int count, ReadOnlySpan<int> ticks, ulong tick)
    {
        for (int c = 0; c < ticks.Length; c++)
            if (ticks[c] >= 0) table.StampRange(table.ColumnIndex(ticks[c]), first, count, tick);
    }

    /// <summary>The walk of <see cref="ForEachRuns{TJob}"/>: each run stamped, then the job.</summary>
    private readonly ref struct JobWalk<TJob> : IRunVisitor where TJob : struct, IForEachRun
    {
        private readonly ref TJob _job;
        private readonly ref readonly BitMask _components;
        private readonly ref readonly BitMask _writes;
        private readonly ReadOnlySpan<int> _ticks;
        private readonly ulong _tick;

        public JobWalk(ref TJob job, ref readonly BitMask components, ref readonly BitMask writes, ReadOnlySpan<int> ticks, ulong tick)
        {
            _job = ref job;
            _components = ref components;
            _writes = ref writes;
            _ticks = ticks;
            _tick = tick;
        }

        public void Visit(Archetype table, int first, int count)
        {
            StampRun(table, first, count, _ticks, _tick);
            _job.Execute(new ComponentRun(table, first, count, in _components, in _writes));
        }
    }
}
