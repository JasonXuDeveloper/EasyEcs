using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace EasyEcs.Native;

/// <summary>
/// An exported query (<c>[assembly: ExportQuery&lt;T1, ...&gt;]</c>) as a type argument of
/// <see cref="NativeExports.QuerySpawn{TQuery}"/> and <see cref="NativeExports.QueryRuns{TQuery}"/>: the generator writes
/// one private struct per query implementing it (generated code only).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface INativeQuery
{
    /// <summary>Adds the query's components to <paramref name="columns"/>, in the order of the attribute's type arguments.</summary>
    static abstract void Columns(ref NativeQueryColumns columns);

    /// <summary>
    /// Creates one entity with the query's components, row <paramref name="row"/> of each array of
    /// <paramref name="values"/> (one per component, in order; 0: the default value), through
    /// <c>World.CreateEntity</c>: groups, unique keys, indexes and change ticks as there.
    /// </summary>
    static abstract EntityId Create(World world, ReadOnlySpan<nint> values, int row);
}

/// <summary>The components of an <see cref="INativeQuery"/>, in order, as its <c>Columns</c> adds them (generated code only).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public struct NativeQueryColumns
{
    internal List<ushort> Bits;
    internal List<int> Ticks; // the component's change-tick bit when it is tracked, else -1

    /// <summary>Adds component <typeparamref name="T"/> as the query's next column.</summary>
    public void Add<T>() where T : unmanaged, IComponent
    {
        (Bits ??= []).Add(ComponentType<T>.Bit);
        (Ticks ??= []).Add(default(T) is ITracked ? ComponentType<T>.TicksBit : -1);
    }
}

/// <summary>
/// What a query's calls read, made once per query type from its <see cref="INativeQuery.Columns"/>: the components'
/// bits in order and their change-tick bits; its match is kept per world as a job type's (<c>World.KeptMatch</c>).
/// </summary>
internal static class NativeQuery<TQuery> where TQuery : INativeQuery
{
    public static readonly ushort[] Bits;
    public static readonly int[] Ticks;

    /// <summary>The query's key among kept matches (a job type's index: <c>TypeIndex&lt;KeptQuery, TQuery&gt;</c>).</summary>
    public static readonly int Kept = TypeIndex<KeptQuery, TQuery>.Value;

    static NativeQuery()
    {
        var columns = new NativeQueryColumns();
        TQuery.Columns(ref columns);
        Bits = columns.Bits.ToArray();
        Ticks = columns.Ticks.ToArray();
    }
}
