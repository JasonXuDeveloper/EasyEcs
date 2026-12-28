using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// The address of row 0 of the unmanaged columns of a world's tables, by table id and component bit, one flat native
/// array: a handle's access (<see cref="Entity.Find{T}"/>) goes from its entity record to the row with one load and one
/// test, where the table's column entry (<see cref="Archetype.Lookup"/>) takes the entries' array, its length, the address
/// and the presence bits. It is 0 where the table has no such column, so a miss costs no more, and <see cref="Entry"/>
/// where the entry decides: presence bits (<see cref="Archetype.Present"/>), a managed column, a bit past
/// <see cref="Bits"/>. Only this class writes addresses: a table says that a column moved or got presence bits
/// (<see cref="Publish(Archetype, int)"/>), the world that a table is new (<see cref="Add"/>). Inside the structural
/// gate; the array a growth replaces is retired as any block of the world's, so a pass in flight may still read it.
/// </summary>
internal sealed unsafe class DirectRows(NativeColumns native)
{
    /// <summary>log2 of <see cref="Bits"/>: a constant stride, so an address is one shift and one add from the record's table id.</summary>
    private const int Shift = 7;

    /// <summary>The component bits an address is kept for (1 KiB per table).</summary>
    public const int Bits = 1 << Shift;

    /// <summary>No address (a column starts on a cache line): the column's entry decides.</summary>
    public const nint Entry = 1;

    /// <summary>The table ids a new world has room for: none, the empty table and two more (4 KiB).</summary>
    private const int First = 4;

    /// <summary>The world's owner of native blocks: this array's, and the tables' columns'.</summary>
    public readonly NativeColumns Native = native;

    private NativeArray<nint> _rows;

    // The lowest address of an unmanaged column's row 0 and the highest end of one, of every component, since the world began
    // (Publish widens them; a column that went leaves them as they are).
    private nint _low = nint.MaxValue, _high;

    /// <summary>
    /// Whether <paramref name="address"/> may lie in an unmanaged column: false for a local, a field of an object, a static
    /// or an array's element without a look at any table, as the blocks of the columns come from an allocator of their own.
    /// </summary>
    public bool MayHold(nint address) => address >= _low && address < _high;

    /// <summary>The table ids there is room for.</summary>
    public int Tables => _rows.Length >> Shift;

    /// <summary>
    /// The address of row 0 of component <paramref name="bit"/> in table <paramref name="table"/> among
    /// <paramref name="rows"/> (<see cref="Add"/>), 0 without the column, or <see cref="Entry"/>.
    /// <paramref name="bit"/> is a JIT-time constant: its test goes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint At(nint* rows, int table, uint bit) => bit < Bits ? rows[((nint)(uint)table << Shift) + (nint)bit] : Entry;

    /// <summary>
    /// The addresses of <paramref name="table"/>, which has its id from now on; returns the array holding every table's.
    /// It grows by half at least, so a world pays for about the tables it has.
    /// </summary>
    public nint* Add(Archetype table)
    {
        if (table.Id >= Tables) _rows = _rows.Resized(Native, Math.Max(table.Id + 1, Math.Max(First, Tables + Tables / 2)) << Shift);
        Publish(table);
        Volatile.WriteBarrier(); // a parallel stage's reader that sees the array the caller publishes sees its addresses
        return _rows.Data;
    }

    /// <summary>The columns of <paramref name="table"/> moved, or went with it.</summary>
    public void Publish(Archetype table)
    {
        for (int c = 0; c < table.Components.Length; c++) Publish(table, c);
    }

    /// <summary>Column <paramref name="column"/> of <paramref name="table"/> moved, or its presence bits did.</summary>
    public void Publish(Archetype table, int column)
    {
        int bit = table.Components[column];
        if (table.ByBit[bit] is { Rows: not 0 } moved)
        {
            _low = Math.Min(_low, moved.Rows);
            _high = Math.Max(_high, moved.Rows + Unsafe.As<ColumnBlock>(moved.Column).Bytes);
        }
        if (bit >= Bits || table.Id == 0) return; // a table without an id yet: Add publishes it
        ref var entry = ref table.ByBit[bit];
        _rows.Data[((nint)table.Id << Shift) + bit] = entry.Bits != 0 || entry.Rows == 0 && entry.Column != null ? Entry : entry.Rows;
    }
}
