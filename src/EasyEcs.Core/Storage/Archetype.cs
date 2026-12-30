using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
namespace EasyEcs;

/// <summary>
/// The entities with one component configuration and their data: a table with one column per component
/// type, row = slot (structure of arrays). Iteration walks every column front to back; a structural change copies the
/// entity's row into the table of its new archetype (<see cref="Transition"/>).
/// <br/>
/// Outside passes a row that loses its entity is filled by the last row at once (tables stay dense). While a pass
/// iterates, it becomes a tombstone (a negative id, the complement of the entity's) instead, so the pass never sees rows shift under it; the world closes those
/// tombstones (<see cref="FillHoles"/>) when the last pass ends. The slot of each entity is tracked by the owning
/// <see cref="World"/> (entity id -> slot).
/// <br/>
/// Removing a component keeps the entity in its table: the row only clears the component's presence bit
/// (<see cref="Present"/>), so a state that comes and goes (stunned, burning, dead) never moves rows. Only adding a
/// component the table has no column for moves the entity.
/// </summary>
internal sealed class Archetype
{
    public readonly BitMask ComponentMask;

    /// <summary>The table's id in its world (<see cref="World.Tables"/>), which entity records name it by.</summary>
    public int Id;

    /// <summary>Component bits of this archetype, ascending.</summary>
    public readonly ushort[] Components;

    /// <summary>
    /// Component columns, parallel to <see cref="Components"/>; each has <see cref="Slots"/>.Length rows: a <c>T[]</c>
    /// for a component holding references, a <see cref="ColumnBlock"/> for an unmanaged one (<see cref="Row0{T}"/>).
    /// </summary>
    public readonly object[] Columns;

    /// <summary>
    /// The table's world. Its row addresses by table and component, told whenever a column moves or gets presence bits, and its
    /// owner of native blocks are reached through it: a second reference here moves every count and flag a query's loop reads.
    /// </summary>
    private readonly World _world;

    private DirectRows Direct => _world.Direct;

    /// <summary>The world's owner of native blocks, which the unmanaged columns come from (<see cref="NativeColumns"/>).</summary>
    private NativeColumns Native => Direct.Native;

    /// <summary>Column descriptions, parallel to <see cref="Components"/>.</summary>
    private readonly ComponentInfo[] _infos;

    /// <summary>Component bit -> index into <see cref="Columns"/>, -1 when absent (covers bits up to the largest one).</summary>
    private readonly short[] _columnOf;

    /// <summary>
    /// Component bit -> its column and presence bits (null column when absent; covers bits up to the largest one). One
    /// 16-byte entry per bit, so a handle lookup (<see cref="Entity.Get{T}"/>) reads both from one cache line. Kept in
    /// sync with <see cref="Columns"/> and <see cref="Present"/>.
    /// </summary>
    public readonly Lookup[] ByBit;

    /// <summary>Whether any column holds managed references (cleared when a row dies, so they can be collected).</summary>
    private readonly bool _hasManaged;

    /// <summary>Whether any column is a <see cref="DynamicBuffer{T}"/> (its lists go back to their pool when a row dies).</summary>
    private readonly bool _hasBuffers;

    /// <summary>A save of entities' mark (World._saveStamp when it holds some of them) and its index among the save's tables.</summary>
    internal int SaveMark, SaveIndex;

    /// <summary>
    /// The signature of this table's components as the components a load puts on entities of another world
    /// (<see cref="World.LoadEntitiesInto"/>): it keys their tables' add edges like a Set of those types. -1 until then.
    /// </summary>
    internal int LoadSignature = -1;

    /// <summary>
    /// Per column: one bit per row, set while the entity has the component (64 rows per word, so queries test 64 rows
    /// with one load). Allocated when a row of the column first loses its component; null means every row has it.
    /// Bits of tombstones and of rows at or above <see cref="Count"/> are meaningless (a new row sets its own).
    /// </summary>
    public readonly NativeArray<ulong>[] Present;

    /// <summary>Per column: alive rows without the component (their <see cref="Present"/> bit is clear).</summary>
    public readonly int[] Absent;

    /// <summary>
    /// Per change-tick column (null for others): the summary of each 64-row word (<see cref="WordTicks"/>), one entry
    /// per word so that a <c>Changed</c> filter or a write reads one cache line for it, not one per summary. The column's
    /// own summary lies before word 0 (<see cref="ColumnTicks"/>).
    /// </summary>
    public readonly NativeArray<WordTicks>[] Words;

    /// <summary>
    /// Per change-tick column (null for others): the summary of the <see cref="WordTicks.Write"/> ticks of each block of
    /// 64 words (4,096 rows). A <c>Changed</c> filter skips a block older than the pass's tick, and finds the next
    /// written word of the others with one bit scan (<see cref="BlockTicks"/>).
    /// </summary>
    public readonly NativeArray<BlockTicks>[] Blocks;

    /// <summary>
    /// Per change-tick column: <see cref="Blocks"/> for the <see cref="WordTicks.Removed"/> ticks, which a
    /// <c>Removed</c> filter skips words by: writes of the component do not make it visit their words.
    /// </summary>
    public readonly NativeArray<BlockTicks>[] Removals;

    private readonly bool _tracked; // has change-tick columns

    /// <summary>Whether the table has change-tick columns (an <see cref="ITracked"/> component).</summary>
    public bool Tracked => _tracked;

    /// <summary>Whether the table has a <see cref="Disabled{T}"/> column (rows may keep a disabled component).</summary>
    public readonly bool HasDisabled;

    /// <summary>Whether the table has an <see cref="ICleanupComponent"/> column (destroying a row may keep it).</summary>
    public readonly bool HasCleanup;

    /// <summary>Whether a column is a unique component (<see cref="IUniqueIndexed{TKey}"/>): copies of its rows claim their keys.</summary>
    public readonly bool Unique;

    /// <summary>
    /// The group of each <see cref="IGroup"/> column (by column; 0 for other columns), or null when the table has none
    /// set: every row's grouped component is in this group (<see cref="World.GroupBy{T}"/>).
    /// </summary>
    public readonly int[] Groups;

    // Tables of the same components in another group, by (column, group): the moves of World.Regroup. Created on use.
    private System.Collections.Generic.Dictionary<long, Transition> _regroupEdges;

    /// <summary>Columns with <see cref="Present"/> bits (indices into <see cref="Columns"/>), copy-on-write.</summary>
    private short[] _bitColumns = [];

    public NativeArray<EntityId> Slots; // the entity of each row (id and version: handles without a meta lookup), a block of the world's
    public int Count; // rows in use, tombstones included
    public int AliveCount; // living entities only

    /// <summary>
    /// The world's count (<see cref="World.Vacated"/>) when a row of this table last lost its entity, or the table was made: a list
    /// that kept rows here since (<see cref="EntityList"/>) has them right.
    /// </summary>
    public long LastVacated;

    /// <summary>Has tombstones that the world closes when the last pass ends (registered once, see World.Remove).</summary>
    public bool Dirty;

    /// <summary>
    /// The order the rows are kept in and their clusters (<see cref="RowOrder"/>), for a table holding a component declared
    /// with <see cref="OrderByAttribute">[OrderBy]</see>; null for every other table, which pays one null check where a
    /// row moves (<see cref="MoveRow"/>) or the rows shrink.
    /// </summary>
    public RowOrder Order;

    // The rows made tombstones since the table was last dense, so FillHoles visits only them instead of scanning every
    // row for holes: up to one per word of the table's rows (HoleRoom), sized with the rows (Resize), so a burst grows
    // nothing after a reserve. Past it _unlisted: FillHoles finds the tombstones by a scan of the rows instead, at most
    // 64 rows read per tombstone it closes (the voxel server's dawn burned 4,000 zombies in one pass: the list grew
    // from 16 to 8,192 entries, 65 KB, after its warm-up).
    private int[] _holes = [];
    private int _holeCount;
    private bool _unlisted;

    /// <summary>The tombstones a table of <paramref name="capacity"/> rows lists before FillHoles scans for them.</summary>
    private static int HoleRoom(int capacity) => Math.Max(16, capacity >> 6);

    // Transition cache: component bit -> transition reached by adding that component (removing never moves rows).
    // Avoids hashing a 256-bit BitMask on every single-component structural change.
    private Transition[] _addEdges = [];

    // Same for multi-component adds (Set(a, b), CreateEntity(a, b, ...)), indexed by the dense index of the generic
    // signature (TypeIndex<ComponentSignature, (T1, ..., Tn)>): no mask cloning or hashing per call.
    private Transition[] _addSetEdges = [];

    private const int Tombstone = -1;

    /// <summary>Rows of a new table, and the fewest a trimmed one keeps (<see cref="Trim"/>).</summary>
    public const int InitialCapacity = 64;

    public Archetype(World world, in BitMask componentMask, int[] groups = null, int initialCapacity = InitialCapacity)
    {
        _world = world;
        LastVacated = world.Vacated; // it may take the id of a table that went: no row kept there before is this one's
        ComponentMask = componentMask;
        Groups = groups;
        Components = componentMask.ToBitArray();
        Slots = NativeArray<EntityId>.Allocate(Native, initialCapacity, true);

        Columns = new object[Components.Length];
        Present = new NativeArray<ulong>[Components.Length];
        Absent = new int[Components.Length];
        Words = new NativeArray<WordTicks>[Components.Length];
        Blocks = new NativeArray<BlockTicks>[Components.Length];
        Removals = new NativeArray<BlockTicks>[Components.Length];
        _infos = new ComponentInfo[Components.Length];
        _columnOf = new short[Components.Length == 0 ? 0 : Components[^1] + 1];
        _columnOf.AsSpan().Fill(-1);
        ByBit = new Lookup[_columnOf.Length];
        for (int i = 0; i < Components.Length; i++)
        {
            var info = ComponentInfo.Of(Components[i]);
            _infos[i] = info;
            _hasManaged |= info.Managed;
            _hasBuffers |= info.IsBuffer;
            Columns[i] = NewColumn(info, initialCapacity, true);
            if (info.Owner >= 0)
            {
                Words[i] = NativeArray<WordTicks>.AllocateAfter(Native, ColumnTicks.Size, (initialCapacity + 63) >> 6);
                Blocks[i] = NativeArray<BlockTicks>.Allocate(Native, (initialCapacity + 4095) >> 12);
                PointAtBlocks(i);
                Removals[i] = NativeArray<BlockTicks>.Allocate(Native, (initialCapacity + 4095) >> 12);
            }

            _tracked |= info.Owner >= 0;
            HasDisabled |= info.DisabledOf >= 0;
            HasCleanup |= info.Cleanup;
            Unique |= info.Unique;
            _columnOf[Components[i]] = (short)i;
            ByBit[Components[i]].Set(Columns[i], info.Managed);
            if (info.Owner >= 0) unsafe { ByBit[Components[i]].Words = (nint)Words[i].Data; }
        }
    }

    /// <summary>
    /// A column, its presence bits and the address of its row 0 (<see cref="ByBit"/>). 32 bytes: an entry never
    /// straddles a cache line.
    /// </summary>
    public struct Lookup
    {
        public object Column;

        /// <summary>Word 0 of the column's presence bits (<see cref="Present"/>), 0 when every row has the component.</summary>
        public nint Bits;

        /// <summary>
        /// Row 0 of an unmanaged column (<see cref="ColumnBlock.Rows"/>): the address stays valid while the block is the
        /// column (a block a resize replaced is freed only once no pass runs, <see cref="NativeColumns"/>). A handle's
        /// access then reads no block. 0 for a managed column.
        /// </summary>
        public nint Rows;

        /// <summary>
        /// For a change-tick column: word 0 of its summaries (<see cref="Archetype.Words"/>), so a handle's stamp finds
        /// its word from the entry alone and loads the table only when the word's tick moves. 0 for other columns.
        /// </summary>
        public nint Words;

        /// <summary>Point the entry at <paramref name="column"/> (inside the structural gate).</summary>
        public void Set(object column, bool managed)
        {
            Column = column;
            Rows = managed ? 0 : Unsafe.As<ColumnBlock>(column).Rows;
        }
    }

    /// <summary>Presence bits of column <paramref name="column"/> (a valid index), or null when every row has it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public NativeArray<ulong> Bits(int column) => Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Present), column);

    /// <summary>
    /// The address of <see cref="Bits"/>' words, null when every row has the component: the one field a per-row or
    /// per-word test reads (the array's other parts, its block and length, stay unread).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe ulong* BitsAt(int column) => Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Present), column).Data;

    /// <summary>The presence bits of column <paramref name="column"/>, allocated (every row present) when it has none.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe NativeArray<ulong> BitsOrAllocate(int column)
    {
        if (Bits(column).IsNull) AllocateBits(column);
        return Bits(column);
    }

    /// <summary>
    /// Presence word <paramref name="word"/> of column <paramref name="column"/>, its bits allocated (every row present)
    /// when it has none: one address, no array of bits returned by value through the stack.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ref ulong PresentWord(int column, int word)
    {
        ulong* bits = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Present), column).Data;
        if (bits == null) bits = AllocateBits(column);
        return ref bits[word];
    }

    /// <summary>
    /// The presence word of row <paramref name="slot"/> in <paramref name="bits"/> (a column's presence bits). No bounds
    /// check: presence bits cover the table's capacity (allocated for Slots.Length rows, resized with it in Resize),
    /// and a slot is a row of the table.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref ulong Word(NativeArray<ulong> bits, int slot) => ref Unsafe.Add(ref bits.Ref0, slot >> 6);

    /// <summary>Alive rows of column <paramref name="column"/> (a valid index: Absent has one entry per column) without it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref int AbsentOf(int column) => ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Absent), column);

    /// <summary>Whether any column has rows without its component.</summary>
    public bool HasAbsent
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _bitColumns.Length != 0;
    }

    /// <summary>Whether row <paramref name="slot"/> has the component of column <paramref name="column"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe bool Has(int column, int slot) => BitsAt(column) is var bits && (bits == null || (bits[slot >> 6] & (1UL << slot)) != 0); // shift is mod 64

    /// <summary>The group of grouped component <paramref name="bit"/> in this table (0 when it has no such column or no groups).</summary>
    public int GroupOf(int bit) => Groups != null && ColumnIndex(bit) is var column and >= 0 ? Groups[column] : 0;

    /// <summary>The cached move to this table's sibling with group <paramref name="group"/> in column <paramref name="column"/>.</summary>
    public Transition GetRegroupEdge(int column, int group) =>
        _regroupEdges != null && _regroupEdges.TryGetValue((long)column << 32 | (uint)group, out var edge) ? edge : null;

    public void SetRegroupEdge(int column, int group, Transition edge) =>
        (_regroupEdges ??= new())[(long)column << 32 | (uint)group] = edge;

    /// <summary>Whether row <paramref name="slot"/> has a cleanup component (<see cref="ICleanupComponent"/>).</summary>
    public bool HoldsCleanup(int slot)
    {
        for (int c = 0; c < _infos.Length; c++)
            if (_infos[c].Cleanup && Has(c, slot))
                return true;
        return false;
    }

    /// <summary>
    /// Rows [<paramref name="to"/>, +<paramref name="count"/>) lose their cleanup components as if they never had them:
    /// absent (managed values discarded) and never written, so no removal is reported (cleanup components cannot be
    /// disabled: no tag goes with them). A moved entity's cleanup components stay behind (<see cref="World.MoveEntities"/>),
    /// so its copy in the target world does not release the resource a second time. Inside the structural gate.
    /// </summary>
    public void DropCleanup(int to, int count)
    {
        for (int c = 0; c < _infos.Length; c++)
        {
            var info = _infos[c];
            if (!info.Cleanup) continue;
            for (int row = to; row < to + count; row++) MarkAbsent(c, row);
            if (Tracked && info.Companion is var ticks and >= 0) ClearTicks(ColumnIndex(ticks), to, count);
        }
    }

    /// <summary>
    /// Give row <paramref name="slot"/> the component of column <paramref name="column"/> back (its column exists).
    /// Returns true when the row lacked it. Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe bool MarkPresent(int column, int slot)
    {
        ulong* bits = BitsAt(column);
        if (bits == null) return false; // every row has it
        ref ulong word = ref bits[slot >> 6];
        ulong bit = 1UL << slot;
        if ((word & bit) != 0) return false;
        word |= bit;
        AbsentOf(column)--;
        return true;
    }

    /// <summary>
    /// Mark row <paramref name="slot"/> as lacking the component of column <paramref name="column"/>: clear its presence bit
    /// (and a managed value, so the GC can collect what it referenced, unless <paramref name="keep"/>: a disabled
    /// component keeps its value). Returns true when the row had it. Inside the structural gate.
    /// </summary>
    public bool MarkAbsent(int column, int slot, bool keep = false)
    {
        ref ulong word = ref PresentWord(column, slot >> 6);
        ulong bit = 1UL << slot;
        if ((word & bit) == 0) return false;
        word &= ~bit;
        Lost(column, slot, keep);
        return true;
    }

    /// <summary>
    /// <see cref="MarkAbsent"/> through the column's entry <paramref name="entry"/>, inline when the column has presence
    /// bits; the first row to lack the component allocates them. Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal unsafe bool Lose(ref Lookup entry, int column, int slot)
    {
        nint bits = entry.Bits;
        if (bits == 0) return MarkAbsent(column, slot);
        ref ulong word = ref Unsafe.Add(ref Unsafe.AsRef<ulong>((void*)bits), (uint)slot >> 6);
        ulong had = 1UL << slot;
        if ((word & had) == 0) return false;
        word &= ~had;
        Lost(column, slot);
        return true;
    }

    /// <summary>Whether the table has component <paramref name="bit"/> and row <paramref name="slot"/> has it: one entry read.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe bool HasBit(int bit, int slot)
    {
        var map = ByBit;
        if ((uint)bit >= (uint)map.Length) return false;
        ref var entry = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(map), bit);
        if (entry.Column == null) return false;
        nint bits = entry.Bits;
        return bits == 0 || (((ulong*)bits)[(uint)slot >> 6] & (1UL << slot)) != 0;
    }

    /// <summary>
    /// Row <paramref name="slot"/>'s presence bit of column <paramref name="column"/> was cleared by the caller (through
    /// its column entry, <see cref="Lookup.Bits"/>): count the row as lacking it and discard a managed value (as
    /// <see cref="MarkAbsent"/>). Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Lost(int column, int slot, bool keep = false)
    {
        AbsentOf(column)++;
        if (!keep && _hasManaged && Info(column) is { Managed: true } info) info.Discard(Columns[column], slot, 1);
    }

    /// <summary>A row got back the component of column <paramref name="column"/> (its presence bit set by the caller through its column entry).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Regained(int column) => AbsentOf(column)--;

    /// <summary>
    /// <see cref="MarkAbsent"/> for the rows of presence word <paramref name="word"/> set in <paramref name="rows"/>
    /// (rows of the table): a bulk change's 64 rows at once. Returns the rows that had the component. Inside the
    /// structural gate.
    /// </summary>
    public ulong MarkAbsentWord(int column, int word, ulong rows, bool keep = false)
    {
        ref ulong present = ref PresentWord(column, word);
        rows &= present;
        present &= ~rows;
        AbsentOf(column) += BitOperations.PopCount(rows);
        if (!keep && _hasManaged && Info(column) is { Managed: true } info)
            for (ulong r = rows; r != 0; r &= r - 1) info.Discard(Columns[column], (word << 6) + BitOperations.TrailingZeroCount(r), 1);
        return rows;
    }

    /// <summary>
    /// <see cref="MarkPresent"/> for the rows of presence word <paramref name="word"/> set in <paramref name="rows"/>;
    /// whether one of them lacked the component. Inside the structural gate.
    /// </summary>
    public unsafe bool MarkPresentWord(int column, int word, ulong rows)
    {
        ulong* bits = BitsAt(column);
        if (bits == null) return false; // every row has it
        ref ulong present = ref bits[word];
        ulong flipped = rows & ~present;
        AbsentOf(column) -= BitOperations.PopCount(flipped);
        present |= rows;
        return flipped != 0;
    }

    /// <summary>A row dies (destroyed or moved away): it no longer counts as lacking components.</summary>
    private void ForgetAbsent(int slot)
    {
        foreach (short c in _bitColumns)
            if ((Word(Bits(c), slot) & (1UL << slot)) == 0)
                AbsentOf(c)--;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe ulong* AllocateBits(int column)
    {
        var bits = NativeArray<ulong>.Allocate(Native, (Slots.Length + 63) >> 6);
        bits.AsSpan().Fill(ulong.MaxValue);
        var columns = new short[_bitColumns.Length + 1];
        _bitColumns.CopyTo(columns, 0);
        columns[^1] = (short)column;
        _bitColumns = columns;
        // Inside the structural gate: no pass reads the table meanwhile (parallel ones run frozen), so plain stores do.
        Present[column] = bits;
        ByBit[Components[column]].Bits = (nint)bits.Data;
        Direct.Publish(this, column);
        return bits.Data;
    }

    /// <summary>Copy the presence bits of row <paramref name="from"/> to row <paramref name="to"/>.</summary>
    private unsafe void CopyBits(int from, int to)
    {
        foreach (short c in _bitColumns)
        {
            ulong* bits = BitsAt(c); // presence bits cover the capacity: rows from and to are below it
            ulong bit = 1UL << to;
            bits[to >> 6] = (bits[from >> 6] & (1UL << from)) != 0 ? bits[to >> 6] | bit : bits[to >> 6] & ~bit;
        }
    }

    /// <summary>Set every presence bit of row <paramref name="slot"/> (a new row has all its components).</summary>
    private unsafe void SetBits(int slot)
    {
        foreach (short c in _bitColumns) BitsAt(c)[slot >> 6] |= 1UL << slot;
    }

    /// <summary>The change-tick column of tracked component <typeparamref name="T"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int TicksColumn<T>() where T : struct, IComponent => ColumnIndex(ComponentType<T>.TicksBit);

    /// <summary>Index of the column of component <paramref name="bit"/>, or -1 when the archetype does not have it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ColumnIndex(int bit)
    {
        var map = _columnOf;
        // bit < map.Length: no bounds check.
        return (uint)bit < (uint)map.Length ? Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(map), bit) : -1;
    }

    /// <summary><see cref="ColumnIndex"/> of a component the table is known to have (<see cref="World.HasColumn"/> on <see cref="ByBit"/>, as long as the map).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int HeldColumn(int bit) => Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_columnOf), bit);

    /// <summary>Bytes per cache line: unmanaged columns start their rows on one (<see cref="Aligned"/>).</summary>
    public const int CacheLine = 64;

    /// <summary>Row 0 of an unmanaged column (a <see cref="ColumnBlock"/>), on a 64-byte boundary.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe ref byte Aligned(object column) => ref *(byte*)Unsafe.As<ColumnBlock>(column).Rows;

    /// <summary>Row 0 of column <paramref name="index"/> (from <see cref="ColumnIndex"/>; must be valid).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T Data<T>(int index) where T : struct, IComponent =>
        ref Row0<T>(Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Columns), index));

    /// <summary>Row 0 of a column of <typeparamref name="T"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe ref T Row0<T>(object column) where T : struct, IComponent
    {
        // A JIT-time constant: each instantiation keeps one branch.
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
            return ref MemoryMarshal.GetArrayDataReference(Unsafe.As<T[]>(column));
        return ref Unsafe.AsRef<T>((void*)Unsafe.As<ColumnBlock>(column).Rows);
    }

    /// <summary>
    /// A new column of <paramref name="capacity"/> rows of <paramref name="info"/>'s type, zeroed: a <c>T[]</c>, or a
    /// block of the world's (<see cref="NativeColumns.Allocate"/>; <paramref name="sized"/> as there).
    /// </summary>
    private object NewColumn(ComponentInfo info, int capacity, bool sized) =>
        info.Managed ? info.Create(capacity) : Native.Allocate((nint)capacity * info.Size, sized);

    /// <summary>
    /// Every native block of the table (its unmanaged columns, entity rows, presence bits and change-tick summaries) goes
    /// to the world's retired ones, and the table holds no rows (a dropped table, a disposed world): nothing reads a
    /// column that is no table's any more. Inside the structural gate.
    /// </summary>
    public void RetireColumns()
    {
        Vacate();
        Slots.Retire();
        Slots = default; // no row: a place kept in this table (EntityList) is out of its range, never read from the freed block
        for (int i = 0; i < Columns.Length; i++)
        {
            Present[i].Retire();
            Words[i].Retire();
            Blocks[i].Retire();
            Removals[i].Retire();
        }

        for (int i = 0; i < Columns.Length; i++)
        {
            ByBit[Components[i]].Bits = 0;
            if (_infos[i].Managed) continue;
            Unsafe.As<ColumnBlock>(Columns[i]).Retire();
            ByBit[Components[i]] = default; // a handle's read finds no column
        }

        Direct.Publish(this);
        Count = AliveCount = 0;
    }

    /// <summary>
    /// Row 0 of the column of <paramref name="bit"/>, which the archetype must have (iteration base): from its entry, one
    /// load past the entries' array, where the column's index, its block and the block's address are three more.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe ref T Base<T>(int bit) where T : struct, IComponent
    {
        // The table has the column, so bit < ByBit.Length: no bounds check.
        ref var entry = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ByBit), bit);
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>()) return ref Row0<T>(entry.Column); // a JIT-time constant
        return ref Unsafe.AsRef<T>((void*)entry.Rows);
    }

    /// <summary>
    /// Ref to component <paramref name="bit"/> (which the archetype must have) in <paramref name="slot"/>; slots are
    /// below the column length (columns have as many rows as <see cref="Slots"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T Ref<T>(int bit, int slot) where T : struct, IComponent => ref Unsafe.Add(ref Base<T>(bit), slot);

    /// <summary>
    /// Record a write of <typeparamref name="T"/> in row <paramref name="slot"/> at <paramref name="tick"/> when
    /// <typeparamref name="T"/> tracks changes (a JIT-time constant: nothing for other components).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Stamp<T>(int slot, ulong tick) where T : struct, IComponent
    {
        if (default(T) is ITracked) Ticks<T>(tick, slot, 1UL << slot).Value = tick; // shift is mod 64
    }

    /// <summary>
    /// <see cref="Stamp{T}"/> for a pass that writes row after row (a query, a per-entity job): the row's word loses
    /// its exact rows, which such a pass would rebuild bit by bit, so readers compare the word's ticks (stores only).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StampVisited<T>(int slot, ulong tick) where T : struct, IComponent
    {
        if (default(T) is ITracked)
        {
            int column = TicksColumn<T>();
            NoteVisited(column, slot, tick);
            Unsafe.Add(ref Data<RowTick>(column), slot).Value = tick;
        }
    }

    /// <summary>
    /// <see cref="StampVisited{T}"/> with the change-tick column of a component looked up once
    /// (<see cref="Visiting{T}"/>): a pass that may change structure stamps row after row through it, and ends at the
    /// first structural change (a reallocation bumps StorageVersion), so its refs stay valid while it is used.
    /// </summary>
    public ref struct VisitStamp
    {
        internal Archetype Table;
        internal ref RowTick Ticks;
        internal ref WordTicks Words;
        internal int Column;

        /// <summary>Stamps row <paramref name="slot"/> at <paramref name="tick"/> (nothing when <typeparamref name="T"/> tracks no changes).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Visit<T>(int slot, ulong tick) where T : struct, IComponent
        {
            if (default(T) is not ITracked) return; // a JIT-time constant: the stamp is default then
            ref var word = ref Unsafe.Add(ref Words, slot >> 6);
            if (word.Rest != tick) Table.NoteVisitedWord(Column, slot, tick, ref word);
            Unsafe.Add(ref Ticks, slot).Value = tick;
        }
    }

    /// <summary>The <see cref="VisitStamp"/> of <typeparamref name="T"/> (default when it tracks no changes).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VisitStamp Visiting<T>() where T : struct, IComponent
    {
        if (default(T) is not ITracked) return default;
        int column = TicksColumn<T>();
        return new VisitStamp
        {
            Table = this,
            Ticks = ref Data<RowTick>(column),
            Words = ref Summary(Words, column, 0),
            Column = column,
        };
    }

    /// <summary>
    /// The change-tick column of <typeparamref name="T"/> for <see cref="MutColumn"/>: its index (-1 when the table has
    /// none), its word summaries and its ticks. The ticks are an unmanaged column (a block that never moves), so their address holds as long as the
    /// table's storage is not reallocated: for the run of a pass that changes no structure.
    /// </summary>
    internal unsafe int TicksOf<T>(out NativeArray<WordTicks> words, out RowTick* ticks) where T : struct, IComponent
    {
        int column = TicksColumn<T>();
        words = column < 0 ? default : Words[column];
        ticks = column < 0 ? null : (RowTick*)Unsafe.AsPointer(ref Data<RowTick>(column));
        return column;
    }

    /// <summary>
    /// The summaries of <see cref="StampVisited{T}"/> alone: they then cover any row of the word stamped at
    /// <paramref name="tick"/> with <see cref="StampRowTick{T}"/> (a pass notes each word once).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void NoteVisited<T>(int slot, ulong tick) where T : struct, IComponent
    {
        if (default(T) is ITracked) NoteVisited(TicksColumn<T>(), slot, tick);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NoteVisited(int column, int slot, ulong tick)
    {
        // A pass stamps row after row: the word's first row at this tick notes the summaries, the others find Rest
        // at the tick (it is never above Write, nor Write above the world's tick) with one load.
        ref var word = ref Summary(Words, column, slot >> 6);
        if (word.Rest != tick) NoteVisitedWord(column, slot, tick, ref word);
    }

    internal unsafe void NoteVisitedWord(int column, int slot, ulong tick, ref WordTicks word)
    {
        // Rest == Write: Rows is not read until a later tick notes the word again (NoteWord).
        word.Rest = tick;
        word.Write = tick;
        NoteBlock(column, slot >> 12, 1UL << (slot >> 6), tick);
        ColumnTicks.Of(WordsOf(column)).Raise(tick);
    }

    /// <summary>
    /// Entry <paramref name="index"/> of the summaries of change-tick column <paramref name="column"/>, without bounds
    /// checks. Invariant: the column comes from <see cref="ColumnIndex"/> of a change-tick bit the table has (so its
    /// summaries exist), and the index is of a row below the capacity (summaries are resized with the rows, <c>Resize</c>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe ref TSummary Summary<TSummary>(NativeArray<TSummary>[] summaries, int column, int index) where TSummary : unmanaged =>
        ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(summaries), column).Data[index];

    /// <summary>
    /// The first row of the change ticks of <typeparamref name="T"/>, a tracked component the table has: query
    /// enumerators store a visited row's tick through it after noting the row's word (<see cref="NoteVisited{T}"/>).
    /// Valid until the next structural change.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref RowTick TickBase<T>() where T : struct, IComponent => ref Base<RowTick>(ComponentType<T>.TicksBit);

    /// <summary>The row's change tick alone; its word must have been noted at <paramref name="tick"/> (<see cref="NoteVisited{T}"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StampRowTick<T>(int slot, ulong tick) where T : struct, IComponent
    {
        if (default(T) is ITracked)
            Unsafe.Add(ref TickBase<T>(), slot).Value = tick;
    }

    /// <summary>
    /// Row <paramref name="slot"/> of the change ticks of <typeparamref name="T"/>, noting a write at
    /// <paramref name="tick"/> of rows <paramref name="rows"/> of the row's word.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ref RowTick Ticks<T>(ulong tick, int slot, ulong rows) where T : struct, IComponent
    {
        // The ticks and their word summaries from one entry (one line); the table has the column, so no bounds check.
        ref var entry = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ByBit), ComponentType<T>.TicksBit);
        // Summaries only grow (the column's latest >= the block's Latest >= Write) and no row holds a later tick than the world's: a
        // word already at this tick has its block and column at it too, so only its rows change.
        ref var word = ref ((WordTicks*)entry.Words)[slot >> 6];
        if (word.Write == tick) word.Rows |= rows;
        else RaiseWord((WordTicks*)entry.Words, slot, rows, tick);
        return ref ((RowTick*)entry.Rows)[slot];
    }

    /// <summary>
    /// Rows <paramref name="rows"/> of the word of <paramref name="slot"/> get tick <paramref name="tick"/>, the world's
    /// current one (no row of the column holds a later tick). Keeps the word's summary exact (<see cref="WordTicks"/>).
    /// </summary>
    internal unsafe void NoteWord(int column, int slot, ulong rows, ulong tick)
    {
        var words = WordsOf(column);
        ref var word = ref words[slot >> 6];
        if (word.Write == tick) word.Rows |= rows; // its block and the column are at this tick too
        else RaiseWord(words, slot, rows, tick);
    }

    /// <summary>
    /// <see cref="NoteWord"/> for a word found at an earlier tick, in the column whose word 0 is at
    /// <paramref name="words"/>: its summary, its block's and the column's move to <paramref name="tick"/>. The block and
    /// the column are found from <paramref name="words"/> (<see cref="ColumnTicks"/>), not through the table: from an
    /// entity's record the table is three more loads, each waiting for the one before, on the path of every handle write
    /// whose word is new to the tick (ChangeTrackingBenchmark.Tick).
    /// </summary>
    internal static unsafe void RaiseWord(WordTicks* words, int slot, ulong rows, ulong tick)
    {
        ref var word = ref words[slot >> 6];
        word.Rest = word.Write; // every row of the word held at most the previous latest tick
        word.Write = tick;
        word.Rows = rows;
        ref var column = ref ColumnTicks.Of(words);
        column.Blocks[slot >> 12].Raise(1UL << (slot >> 6), tick); // shift is mod 64
        column.Raise(tick);
    }

    /// <summary>Word 0 of the summaries of change-tick column <paramref name="column"/> (which has them, see <see cref="Summary"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe WordTicks* WordsOf(int column) => Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Words), column).Data;

    /// <summary>
    /// The latest change tick stamped into change-tick column <paramref name="column"/> (an upper bound: rows that move in
    /// raise it to their source table's). A <c>Changed</c> filter skips the table when it is older than the pass's tick.
    /// </summary>
    internal unsafe ulong LastWrite(int column) => ColumnTicks.Of(Words[column].Data).Latest;

    /// <summary>The column's summary finds its blocks (a new or resized column).</summary>
    private unsafe void PointAtBlocks(int column) => ColumnTicks.Of(Words[column].Data).Blocks = Blocks[column].Data;

    /// <summary>
    /// Raise the change-tick summaries (word, block, column) of row <paramref name="to"/> of <paramref name="target"/> to
    /// those of row <paramref name="from"/> of <paramref name="source"/> (a row copy).
    /// </summary>
    internal static void RaiseWords(Archetype source, int from, Archetype target, int to)
    {
        for (int c = 0; c < source.Words.Length; c++)
        {
            if (source.Words[c].IsNull) continue;
            int t = target.ColumnIndex(source.Components[c]);
            if (t < 0) continue;
            // The copied tick (the row was copied first); it may be older than the target word's latest.
            target.NoteTick(t, to, Unsafe.Add(ref Unsafe.As<RowTick, ulong>(ref target.Data<RowTick>(t)), to));
        }
    }

    /// <summary>
    /// Set row <paramref name="slot"/> of change-tick column <paramref name="column"/> to <paramref name="tick"/>, which
    /// may be older than its word's latest (a copied or cleared row), keeping the summaries exact.
    /// </summary>
    public void SetTick(int column, int slot, ulong tick)
    {
        Unsafe.Add(ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(column)), slot) = tick;
        NoteTick(column, slot, tick);
    }

    /// <summary>The summaries of change-tick column <paramref name="column"/> after row <paramref name="slot"/> got <paramref name="tick"/>.</summary>
    private unsafe void NoteTick(int column, int slot, ulong tick)
    {
        int w = slot >> 6;
        ulong bit = 1UL << slot; // shift is mod 64
        ref var word = ref Summary(Words, column, w); // the summaries cover the capacity
        if (tick > word.Write)
        {
            word.Rest = word.Write;
            word.Write = tick;
            word.Rows = bit;
            NoteBlock(column, slot >> 12, 1UL << w, tick);
        }
        else if (tick == word.Write) word.Rows |= bit;
        else
        {
            word.Rows &= ~bit;
            word.Rest = Math.Max(word.Rest, tick);
        }

        NoteRemoved(column, slot, tick); // the row may lack the component (a bound: rows that have it only cost a visit)

        ref var latest = ref ColumnTicks.Of(WordsOf(column)).Latest;
        latest = Math.Max(latest, tick);
    }

    /// <summary><see cref="Stamp{T}"/> for rows [<paramref name="start"/>, <paramref name="start"/> + <paramref name="count"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StampRows<T>(int start, int count, ulong tick) where T : struct, IComponent
    {
        if (default(T) is ITracked && count > 0) StampRange(TicksColumn<T>(), start, count, tick);
    }

    /// <summary>
    /// Rows [<paramref name="start"/>, <paramref name="start"/> + <paramref name="count"/>) (at least one) of change-tick
    /// column <paramref name="column"/> get <paramref name="tick"/>, the world's current one (no row holds a later tick).
    /// </summary>
    internal void StampRange(int column, int start, int count, ulong tick)
    {
        int end = start + count;
        MemoryMarshal.CreateSpan(ref Unsafe.Add(ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(column)), start), count).Fill(tick);
        ulong rows = RunMask(start, end, start >> 6);
        ref var head = ref Summary(Words, column, start >> 6);
        if (head.Write == tick) head.Rows |= rows;
        else NoteWord(column, start, rows, tick);
        int first = (start >> 6) + 1, last = (end - 1) >> 6;
        if (last >= first)
        {
            // Whole words between the first and the last: every row gets the tick, so the rest bound may be any
            // tick up to it (the previous latest is one); the last word may be partial.
            foreach (ref var word in Words[column].AsSpan(first, last - first))
                word = new WordTicks { Write = tick, Rest = word.Write, Rows = ulong.MaxValue };
            for (int w = first; w < last; w = (w | 63) + 1) // per block, its words of [first, last)
                NoteBlock(column, w >> 6, RunMask(w, Math.Min(last, (w | 63) + 1), w >> 6), tick);
            NoteWord(column, last << 6, RunMask(start, end, last), tick);
        }
    }

    /// <summary>
    /// Words <paramref name="words"/> (bits) of block <paramref name="block"/> of change-tick column
    /// <paramref name="column"/> got <see cref="WordTicks.Write"/> <paramref name="tick"/> (raised, never lowered).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NoteBlock(int column, int block, ulong words, ulong tick) => Summary(Blocks, column, block).Raise(words, tick);

    /// <summary>
    /// Row <paramref name="slot"/> of change-tick column <paramref name="column"/> got <paramref name="tick"/> while it
    /// may lack the component (a removal, a copied row, a restore): its word's <see cref="WordTicks.Removed"/> bound and
    /// the block's <see cref="Removals"/> are raised to it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void NoteRemoved(int column, int slot, ulong tick)
    {
        ref var word = ref Summary(Words, column, slot >> 6);
        if (tick <= word.Removed) return;
        word.Removed = tick;
        Summary(Removals, column, slot >> 12).Raise(1UL << (slot >> 6), tick); // shift is mod 64
    }

    /// <summary>
    /// <see cref="Stamp{T}"/> of a removal of <typeparamref name="T"/> from row <paramref name="slot"/>: the row's tick
    /// is the world's <paramref name="tick"/>, and <c>Removed</c> filters find its word.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StampRemoved<T>(int slot, ulong tick) where T : struct, IComponent
    {
        if (default(T) is not ITracked) return;
        Stamp<T>(slot, tick);
        NoteRemoved(TicksColumn<T>(), slot, tick);
    }

    /// <summary>
    /// Rows [<paramref name="start"/>, <paramref name="start"/> + <paramref name="count"/>) of change-tick column
    /// <paramref name="column"/> were never written (tick 0): new rows whose component is absent, not removed.
    /// </summary>
    private void ClearTicks(int column, int start, int count)
    {
        int end = start + count;
        MemoryMarshal.CreateSpan(ref Unsafe.Add(ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(column)), start), count).Clear();
        for (int w = start >> 6; w <= (end - 1) >> 6; w++) Words[column][w].Rows &= ~RunMask(start, end, w); // rest bounds stay
    }

    /// <summary>The rows of [<paramref name="start"/>, <paramref name="end"/>) in word <paramref name="word"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong RunMask(int start, int end, int word)
    {
        int first = Math.Max(start - (word << 6), 0), last = Math.Min(end - (word << 6), 64); // rows [first, last)
        ulong upTo = last == 64 ? ulong.MaxValue : (1UL << last) - 1;
        return upTo & (ulong.MaxValue << first);
    }

    /// <summary>
    /// Clear every row of every change-tick column (after a load that leaves the ticks alone): no row counts as written
    /// or removed, at any tick. Cold path.
    /// </summary>
    public void ClearTracked()
    {
        if (Count == 0) return;
        for (int c = 0; c < Components.Length; c++)
            if (_infos[c].Owner >= 0) ClearTicks(c, 0, Count);
    }

    /// <summary>Stamp every row of every change-tick column at <paramref name="tick"/> (after a restore). Cold path.</summary>
    public unsafe void StampTracked(ulong tick)
    {
        if (Count == 0) return;
        for (int c = 0; c < Components.Length; c++)
            if (_infos[c].Owner >= 0)
            {
                MemoryMarshal.CreateSpan(ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(c)), Count).Fill(tick);
                for (int w = 0; w <= (Count - 1) >> 6; w++)
                {
                    NoteWord(c, w << 6, RunMask(0, Count, w), tick);
                    NoteRemoved(c, w << 6, tick); // rows lacking the component count as removed, like the others as written
                }
                ColumnTicks.Of(Words[c].Data).Raise(tick);
            }
    }

    /// <summary>
    /// Open the change-tick blocks of <typeparamref name="T"/> holding rows [<paramref name="start"/>,
    /// <paramref name="end"/>) at <paramref name="tick"/> (<see cref="BlockTicks.Open"/>), before a parallel pass whose
    /// chunks split blocks stamps them. Nothing for an untracked component (a JIT-time constant).
    /// </summary>
    public void OpenBlocks<T>(int start, int end, ulong tick) where T : struct, IComponent
    {
        int column;
        if (default(T) is not ITracked || start >= end || (column = TicksColumn<T>()) < 0) return; // a Maybe<T> the table lacks
        var blocks = Blocks[column];
        for (int b = start >> 12; b <= (end - 1) >> 12; b++) blocks[b].Open(tick);
    }

    /// <summary>
    /// <see cref="OpenBlocks{T}"/> for every tracked component of <paramref name="components"/> the table has: those a
    /// parallel job writes through a <c>Maybe&lt;T&gt;</c> (its <c>OptionalWrites</c>). Cold path: once per table and pass.
    /// </summary>
    public void OpenBlocks(in ComponentSet components, int start, int end, ulong tick)
    {
        if (start >= end) return;
        for (int c = 0; c < Components.Length; c++)
        {
            int owner = _infos[c].Owner; // a change-tick column: the component it tracks
            if (owner < 0 || !components.Contains(owner)) continue;
            var blocks = Blocks[c];
            for (int b = start >> 12; b <= (end - 1) >> 12; b++) blocks[b].Open(tick);
        }
    }

    /// <summary><see cref="Stamp{T}"/> for the rows of word <paramref name="word"/> whose bit is set in <paramref name="rows"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StampWord<T>(int word, ulong rows, ulong tick) where T : struct, IComponent
    {
        if (default(T) is not ITracked || rows == 0) return;
        ref var ticks = ref Ticks<T>(tick, word << 6, rows);
        for (; rows != 0; rows &= rows - 1) Unsafe.Add(ref ticks, BitOperations.TrailingZeroCount(rows)).Value = tick;
    }

    /// <summary>
    /// Copy row <paramref name="from"/> of <paramref name="source"/>, a table with the same components or a subset of
    /// them (of this world or a prefab's), into the <paramref name="count"/> (at least one) new rows from
    /// <paramref name="to"/>: values (each dynamic buffer gets a list of its own), the components the row lacks, and
    /// change ticks: a component the row has counts as written at <paramref name="tick"/>, one it lacks was never removed
    /// here. Columns <paramref name="source"/> does not have (and their change ticks) are left for the caller to write
    /// (Instantiate with values). Unmanaged values are copied into the first row, then into the others by doubling
    /// copies. Inside the structural gate.
    /// </summary>
    public void CloneRows(Archetype source, int from, int to, int count, ulong tick)
    {
        // Same column count: the same components, so the same columns (both sorted by bit); else map by bit.
        bool same = source.Columns.Length == Columns.Length;
        for (int c = 0; c < Columns.Length; c++)
        {
            int s = same ? c : source.ColumnIndex(Components[c]);
            if (s < 0) continue; // a component the caller gives
            var info = Info(c);
            if (info.Owner >= 0)
            {
                if (source.Has(same ? ColumnIndex(info.Owner) : source.ColumnIndex(info.Owner), from)) StampRange(c, to, count, tick);
                else ClearTicks(c, to, count);
                continue;
            }

            bool present = source.Has(s, from);
            if (!present && !(source.HasDisabled && source.Keeps(s, from)))
            {
                for (int row = to; row < to + count; row++) MarkAbsent(c, row);
                continue;
            }

            if (info.Managed)
                for (int row = to; row < to + count; row++) info.CloneManaged(source.Columns[s], from, Columns[c], row);
            else
            {
                ref byte first = ref Unsafe.Add(ref Aligned(Columns[c]), (nint)to * info.Size);
                CopyBytes(ref Unsafe.Add(ref Aligned(source.Columns[s]), (nint)from * info.Size), ref first, info.Size);
                // Rows [to, to + done) hold the value: copy them after themselves until every row does
                for (nint done = info.Size, total = (nint)count * info.Size; done < total; done *= 2)
                    Unsafe.CopyBlockUnaligned(ref Unsafe.Add(ref first, done), ref first, (uint)Math.Min(done, total - done));
            }

            if (!present) // disabled: the copies keep the value too
                for (int row = to; row < to + count; row++) MarkAbsent(c, row, keep: true);
        }
    }

    /// <summary>
    /// Copy rows [<paramref name="from"/>, +<paramref name="count"/>) of <paramref name="source"/> (of any world: bits are
    /// global), or the <paramref name="count"/> rows <paramref name="rows"/> lists (a gather: rows of one table that do
    /// not follow each other), into the new rows from <paramref name="to"/>: as <see cref="CloneRows"/> does for one row,
    /// with one block copy per unmanaged column of a run. The table has the same components as <paramref name="source"/>
    /// (its columns line up), or a subset of them plus components the source lacks (a copy of some components with a
    /// tag, <see cref="World.CopyEntities{TTag}"/>): those hold their default value, present and written at
    /// <paramref name="tick"/>. With <paramref name="take"/> the source's buffer lists move instead of being copied, and
    /// its rows are left without them (a load's private world, whose rows serve nothing else). Inside the structural gate.
    /// </summary>
    public void CopyRun(Archetype source, int from, int to, int count, ulong tick, bool take = false, ReadOnlySpan<int> rows = default)
    {
        bool gather = !rows.IsEmpty;
        // The same components: the same columns (both sorted by bit); else each column found by its bit.
        bool same = source.Columns.Length == Columns.Length && source.ComponentMask.Equals(in ComponentMask);
        for (int c = 0; c < Columns.Length; c++)
        {
            var info = Info(c);
            if (info.Owner >= 0)
            {
                int owner = same ? ColumnIndex(info.Owner) : source.ColumnIndex(info.Owner);
                if (owner < 0 || source.Bits(owner).IsNull) StampRange(c, to, count, tick);
                else
                    for (int r = 0; r < count; r++)
                        if (source.Has(owner, gather ? rows[r] : from + r)) StampRange(c, to + r, 1, tick);
                        else ClearTicks(c, to + r, 1);
                continue;
            }

            int s = same ? c : source.ColumnIndex(Components[c]);
            if (s < 0) // a component the source lacks (new rows are present in every column): its default value
            {
                if (info.Managed) info.Clear(Columns[c], to, count);
                else Unsafe.InitBlockUnaligned(ref Unsafe.Add(ref Aligned(Columns[c]), (nint)to * info.Size), 0, (uint)(count * info.Size));
                continue;
            }

            bool all = source.Bits(s).IsNull; // every source row has the component
            if (info.Managed)
                for (int r = 0; r < count; r++)
                {
                    int row = gather ? rows[r] : from + r;
                    if (!all && !source.Has(s, row) && !(source.HasDisabled && source.Keeps(s, row))) continue;
                    if (!take || !info.IsBuffer) info.CloneManaged(source.Columns[s], row, Columns[c], to + r);
                    else
                    {
                        info.CopyManaged(source.Columns[s], row, Columns[c], to + r);
                        info.Clear(source.Columns[s], row, 1); // the list moved: the next load takes another
                    }
                }
            else if (!gather)
                Unsafe.CopyBlockUnaligned(ref Unsafe.Add(ref Aligned(Columns[c]), (nint)to * info.Size),
                    ref Unsafe.Add(ref Aligned(source.Columns[s]), (nint)from * info.Size), (uint)(count * info.Size));
            else Gather(ref Aligned(source.Columns[s]), rows[..count], ref Unsafe.Add(ref Aligned(Columns[c]), (nint)to * info.Size), info.Size);

            if (all) continue;
            for (int r = 0; r < count; r++)
            {
                int row = gather ? rows[r] : from + r;
                if (!source.Has(s, row)) MarkAbsent(c, to + r, keep: source.HasDisabled && source.Keeps(s, row));
            }
        }
    }

    /// <summary>
    /// Copy the values of <paramref name="rows"/> of a column starting at <paramref name="source"/> one after another
    /// into <paramref name="target"/>: one load and store per row for the common sizes, a block copy for the others.
    /// </summary>
    private static void Gather(ref byte source, ReadOnlySpan<int> rows, ref byte target, int size)
    {
        switch (size)
        {
            case 4:
                for (int r = 0; r < rows.Length; r++)
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref target, (nint)r * 4), Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref source, (nint)rows[r] * 4)));
                return;
            case 8:
                for (int r = 0; r < rows.Length; r++)
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref target, (nint)r * 8), Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref source, (nint)rows[r] * 8)));
                return;
            case 16:
                for (int r = 0; r < rows.Length; r++)
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref target, (nint)r * 16), Unsafe.ReadUnaligned<Vector128<byte>>(ref Unsafe.Add(ref source, (nint)rows[r] * 16)));
                return;
            default:
                for (int r = 0; r < rows.Length; r++)
                    Unsafe.CopyBlockUnaligned(ref Unsafe.Add(ref target, (nint)r * size), ref Unsafe.Add(ref source, (nint)rows[r] * size), (uint)size);
                return;
        }
    }

    /// <summary>Whether row <paramref name="slot"/> keeps the component of <paramref name="column"/> disabled (its <see cref="Disabled{T}"/> tag is present).</summary>
    public bool Keeps(int column, int slot) => DisablerColumn(column) is var tag and >= 0 && Has(tag, slot);

    /// <summary>The column of the <see cref="Disabled{T}"/> tag of the component of <paramref name="column"/>, or -1 when this table has none.</summary>
    public int DisablerColumn(int column) => Info(column).Disabler is var tag and >= 0 ? ColumnIndex(tag) : -1;

    /// <summary>
    /// Empty the table at once (every row is destroyed; no pass is in progress and it has no tombstones): the rows'
    /// entities must be freed by the caller first. Managed values are cleared for the GC. Inside the structural gate.
    /// </summary>
    public void Clear()
    {
        Vacate();
        if (_hasManaged) ReleaseRows(0, Count);
        foreach (ref var row in Slots.AsSpan(0, Count)) row = new EntityId(Tombstone, row.Version); // versions stay, as Remove leaves them
        Count = 0;
        AliveCount = 0;
        if (HasAbsent) Absent.AsSpan().Clear();
        Order?.Shrink(0);
    }

    /// <summary>Append an entity and return its row (a pass that started earlier does not visit it).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Add(int entityId, int version)
    {
        if (Count >= Slots.Length) Resize(Slots.Length * 2, false, false);
        int slot = Count++;
        // slot < Slots.Length (grown above): no bounds check.
        ref var row = ref Unsafe.Add(ref Slots.Ref0, slot);
        row = new EntityId(entityId, version);
        AliveCount++;
        if (HasAbsent) SetBits(slot); // a transition then clears what the entity lacks
        return slot;
    }

    /// <summary>
    /// Next run of alive rows at or after <paramref name="start"/> among the first <paramref name="count"/> rows:
    /// returns false when there is none, else sets <paramref name="start"/> and <paramref name="length"/>. Both scans
    /// are vectorized (range searches for negative rows in <see cref="Rows64"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool NextRun(ref int start, int count, out int length)
    {
        var rows = Rows64(count);
        int skip = rows.Slice(start).IndexOfAnyExceptInRange(long.MinValue, -1);
        if (skip < 0)
        {
            length = 0;
            return false;
        }

        start += skip;
        length = rows.Slice(start).IndexOfAnyInRange(long.MinValue, -1);
        if (length < 0) length = count - start;
        return true;
    }

    /// <summary>
    /// The first <paramref name="count"/> rows (at most the capacity) as <c>long</c>s: negative exactly for the
    /// tombstones (the id is the high half, see <see cref="EntityId"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<long> Rows64(int count) => MemoryMarshal.Cast<EntityId, long>(Slots.AsSpan(0, count));

    /// <summary>
    /// Make room for <paramref name="rows"/> rows in one growth (bulk creation, pre-sizing): to <paramref name="rows"/>
    /// rounded up to whole presence words (64 rows), or to twice the capacity when that is more, so tables that grow by
    /// many reservations still double. Not to the next power of two: the 100,000 rows of a start-up are 100,032 rows,
    /// not 131,072 (the entity rows and managed columns are large-object allocations, which count toward the full
    /// collections a process pays for; see decision D28, docs/content/decisions.mdx). <paramref name="prefault"/> when
    /// the rows are written later (a user's reservation): their pages are faulted in now (<see cref="HugePages.Populate{T}(T[])"/>);
    /// a call writing them at once (a creation, a load, a restore) leaves them to the first touch.
    /// </summary>
    public void Reserve(int rows, bool prefault)
    {
        if (rows <= Slots.Length) return;
        int asked = (rows + 63) & ~63;
        Resize(Math.Max(asked, Slots.Length * 2), asked >= Slots.Length * 2, prefault);
    }

    /// <summary>
    /// Give up the capacity a peak left: shrink the entity rows, the columns, presence bits and change-tick summaries
    /// to <see cref="Count"/> rows rounded up to a power of two (at least <see cref="InitialCapacity"/>), when that is
    /// less than the capacity, and the tombstone list. Returns whether the rows shrank. Rows past the count hold nothing
    /// a reader uses (presence bits and summaries past it are meaningless, a new row sets its own), so they go. Inside the
    /// structural gate, outside passes (the table is dense). Cold path.
    /// </summary>
    public bool Trim()
    {
        if (_holeCount == 0 && !_unlisted) _holes = [];
        Order?.Trim();
        long capacity = Math.Max(InitialCapacity, (long)BitOperations.RoundUpToPowerOf2((ulong)Count));
        if (capacity >= Slots.Length) return false;
        Resize((int)capacity, false, false);
        return true;
    }

    /// <summary>
    /// Resize the entity rows (<see cref="Slots"/>) and every column to <paramref name="capacity"/> rows, at least
    /// <see cref="Count"/> (cold path: growth, <see cref="Trim"/>). <paramref name="sized"/> when the capacity is the
    /// one a reservation asked for, not a doubling step or a trim: only those columns go onto huge pages, as the entity
    /// records (World.AllocateMeta), so a table grown row by row allocates what it did without them.
    /// <paramref name="prefault"/>: the entity rows and unmanaged columns faulted in (<see cref="Reserve"/>). The arrays
    /// of unmanaged elements are allocated uninitialized and only what the copy leaves is zeroed (<see cref="Resized{T}"/>,
    /// <see cref="NativeColumns.Resize"/>, which retires the old block): the GC zeroes memory it hands out again whole,
    /// the copied rows included.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Resize(int capacity, bool sized, bool prefault)
    {
        Slots = Slots.Resized(Native, capacity, sized); // the old block retired, as the columns' below
        if (_holes.Length < HoleRoom(capacity)) Array.Resize(ref _holes, HoleRoom(capacity)); // the list keeps its tombstones
        if (prefault) unsafe { HugePages.Populate((byte*)Slots.Data, (nint)Slots.Length * sizeof(EntityId)); } // the rows a reservation made room for, written without a fault per page
        for (int i = 0; i < Columns.Length; i++)
        {
            var info = _infos[i];
            if (info.Managed)
            {
                ByBit[Components[i]].Set(Columns[i] = info.Resize(Unsafe.As<Array>(Columns[i]), capacity), true);
                continue;
            }

            // The old block is retired, not freed: a pass in flight may still read it (NativeColumns).
            var block = Native.Resize(Unsafe.As<ColumnBlock>(Columns[i]), (nint)capacity * info.Size, sized);
            ByBit[Components[i]].Set(Columns[i] = block, false);
            if (prefault) unsafe { HugePages.Populate((byte*)block.Rows, block.Bytes); }
        }
        foreach (short c in _bitColumns)
        {
            Present[c] = Present[c].Resized(Native, (capacity + 63) >> 6);
            unsafe { ByBit[Components[c]].Bits = (nint)Present[c].Data; }
        }

        for (int c = 0; c < Words.Length; c++)
            if (!Words[c].IsNull)
            {
                Words[c] = Words[c].Resized(Native, (capacity + 63) >> 6);
                unsafe { ByBit[Components[c]].Words = (nint)Words[c].Data; }
                Blocks[c] = Blocks[c].Resized(Native, (capacity + 4095) >> 12);
                PointAtBlocks(c);
                Removals[c] = Removals[c].Resized(Native, (capacity + 4095) >> 12);
            }

        Direct.Publish(this);
    }

    /// <summary>
    /// <paramref name="array"/> copied into a new array of <paramref name="length"/> elements, grown or shrunk: as
    /// <see cref="Array.Resize{T}"/>, but allocated uninitialized and only the elements past the copy zeroed (the pages a
    /// fresh allocation never touched left so, <see cref="HugePages.Clear"/>), where the GC would zero the copied ones too.
    /// </summary>
    private static unsafe T[] Resized<T>(T[] array, int length) where T : unmanaged
    {
        var resized = GC.AllocateUninitializedArray<T>(length);
        int kept = Math.Min(array.Length, length);
        array.AsSpan(0, kept).CopyTo(resized);
        fixed (T* rows = resized) HugePages.Clear((byte*)(rows + kept), (nint)(length - kept) * sizeof(T));
        return resized;
    }

    /// <summary>
    /// Remove entity <paramref name="index"/>, in row <paramref name="slot"/> (its data was copied away or is dead). Outside passes the last
    /// row moves into the slot (one row copy, tables stay dense); during a pass, or when the table already has
    /// tombstones, the row becomes a tombstone. Returns true when the table has just become <see cref="Dirty"/>.
    /// </summary>
    public bool Remove(int slot, int index, NativeArray<EntityMeta> meta, bool inPass)
    {
        AliveCount--;
        if (HasAbsent) ForgetAbsent(slot);
        // slot < Count <= Slots.Length: no bounds checks.
        ref var rows = ref Slots.Ref0;
        if (inPass || Count != AliveCount + 1)
        {
            Vacate(index, index);
            // ~id: the pass that removed it reads the id back (its loops keep no id across the job); the version stays:
            // a pass compares it.
            ref var row = ref Unsafe.Add(ref rows, slot);
            row = new EntityId(~row.Index, row.Version);
            // A tombstone stays one until FillHoles (new rows go to the end).
            if ((uint)_holeCount < (uint)_holes.Length) _holes[_holeCount++] = slot;
            else ListHole(slot);
            if (Dirty) return false;
            Dirty = true;
            return true;
        }

        int last = --Count;
        if (slot != last)
        {
            MoveRow(last, slot, meta);
            // The moved id from its new row: read before the move, or returned by it, a removal costs 5 % more.
            Vacate(index, Unsafe.Add(ref rows, slot).Index);
        }
        else Vacate(index, index);

        Unsafe.Add(ref rows, last) = new EntityId(Tombstone, Unsafe.Add(ref rows, last).Version);
        if (_hasManaged) ReleaseRows(last, 1);
        if (Order != null) Order.Shrink(last);
        return false;
    }

    /// <summary>Every row of the table may have lost its entity: it is emptied, sorted, rewritten or dropped.</summary>
    private void Vacate() => LastVacated = _world.Unlogged = ++_world.Vacated;

    /// <summary>
    /// Entity <paramref name="index"/> left its row (destroyed, or moved to another row or table), and with it
    /// <paramref name="other"/>, the one that takes its row (else itself again). Every structural change does this, also in a
    /// world without a list, so it is one count and at most one store for both.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Vacate(int index, int other)
    {
        var world = _world;
        long count = LastVacated = ++world.Vacated;
        var log = world.VacatedLog;
        if (log == null) return;
        // Its length is a power of two: no bounds check.
        Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(log), (nint)((uint)count & (uint)(log.Length - 1))) = (uint)index | (long)other << 32;
    }

    /// <summary>A tombstone past the list: a table that has none yet takes its room; a full one leaves the rest to FillHoles' scan.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ListHole(int slot)
    {
        if (_unlisted) return;
        if (_holes.Length < HoleRoom(Slots.Length)) // the first tombstone of a table never resized (or trimmed)
        {
            Array.Resize(ref _holes, HoleRoom(Slots.Length));
            _holes[_holeCount++] = slot;
        }
        else _unlisted = true;
    }

    /// <summary>
    /// Move the entity of row <paramref name="from"/> (data, id, version, presence bits, meta slot) into row <paramref name="to"/>. The
    /// caller vacates <paramref name="from"/> (<see cref="Vacate(int, int)"/>), with the row it fills where it can.
    /// </summary>
    private void MoveRow(int from, int to, NativeArray<EntityMeta> meta)
    {
        var columns = Columns;
        var infos = _infos.AsSpan(0, columns.Length); // parallel arrays of equal length: no bounds checks below
        for (int c = 0; c < infos.Length; c++)
            CopyElement(infos[c], columns[c], from, columns[c], to);
        if (HasAbsent) CopyBits(from, to);
        if (_tracked) RaiseWords(this, from, this, to);
        // Rows below Count are within Slots, and ids of rows are valid meta indices.
        ref var rows = ref Slots.Ref0;
        var entity = Unsafe.Add(ref rows, from);
        Unsafe.Add(ref rows, to) = entity;
        Unsafe.Add(ref meta.Ref0, entity.Index).Slot = to;
        if (Order != null) Order.Moved(this, to); // a row from elsewhere in the table joins the cluster of its new row
    }

    /// <summary>
    /// The entities of rows [<paramref name="start"/>, +<paramref name="count"/>) die: their buffers' lists go back to
    /// their pool (see <see cref="ComponentInfo.Discard"/>). Before the rows are removed. Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReleaseBuffers(int start, int count)
    {
        if (_hasBuffers) ReleaseBufferColumns(start, count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReleaseBufferColumns(int start, int count)
    {
        for (int i = 0; i < _infos.Length; i++)
            if (_infos[i].IsBuffer)
                _infos[i].Discard(Columns[i], start, count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReleaseRows(int start, int count)
    {
        for (int i = 0; i < _infos.Length; i++)
            if (_infos[i].Managed)
                _infos[i].Clear(Columns[i], start, count);
    }

    /// <summary>
    /// The rows of a table at one moment (<see cref="Capture"/>): entities, columns (unmanaged ones as plain bytes),
    /// presence bits. The arrays may be longer than <see cref="Count"/> rows: a capture into an older copy reuses them.
    /// Change-tick columns are not copied: a restore stamps or clears every row's ticks itself.
    /// </summary>
    internal sealed class TableCopy(Archetype table, NativeColumns owner)
    {
        /// <summary>The table the copy is of: a copy is reused for no other (tables shift when RemoveTypes drops some).</summary>
        public readonly Archetype Table = table;

        /// <summary>The snapshot's owner of native blocks: the entity rows and unmanaged columns copied are blocks of its.</summary>
        public readonly NativeColumns Owner = owner;

        public int Count;
        public NativeArray<EntityId> Slots;

        /// <summary>Per column: a <c>T[]</c> for a managed one, a <see cref="ColumnBlock"/> of <see cref="Owner"/>'s for an unmanaged one.</summary>
        public readonly object[] Columns = new object[table.Columns.Length];
        public readonly NativeArray<ulong>[] Present = new NativeArray<ulong>[table.Columns.Length];
        public readonly int[] Absent = new int[table.Columns.Length];
        private readonly NativeArray<ulong>[] _spare = new NativeArray<ulong>[table.Columns.Length]; // presence bits dropped, kept for reuse

        /// <summary>
        /// The change tick the copy and its table were last made equal at (a capture into it, a restore from it), 0 when
        /// they never were or no longer can be compared (a load's copy). While the table holds the same rows
        /// (<see cref="SameRows"/>), a row of a tracked column whose change tick is below it still holds the copy's value:
        /// every write since stamped its row at this tick or later. Untracked columns carry no ticks and are copied whole.
        /// </summary>
        public ulong Synced;

        /// <summary>The world's <see cref="World.Rewrites"/> at <see cref="Synced"/>: a load since rewrote rows without stamping them.</summary>
        public int Rewrites;

        /// <summary>Column <paramref name="c"/> has every row present again; its bits are kept for <see cref="TakeBits"/>.</summary>
        public void DropBits(int c)
        {
            if (Present[c] is { IsNull: false } bits)
            {
                _spare[c].Retire(); // one spare per column
                _spare[c] = bits;
            }

            Present[c] = default;
        }

        /// <summary>Zeroed presence bits for column <paramref name="c"/>, at least <paramref name="words"/> long: the dropped ones when they fit.</summary>
        public NativeArray<ulong> TakeBits(int c, int words)
        {
            var bits = _spare[c];
            _spare[c] = default;
            if (bits.IsNull || bits.Length < words)
            {
                bits.Retire();
                return NativeArray<ulong>.Allocate(Owner, words);
            }

            bits.AsSpan().Clear();
            return bits;
        }

        /// <summary>
        /// Whether the table holds the rows the copy does: the same entities in the same rows, the same presence bits and
        /// absent counts. Then only the values differ, and only where written since <see cref="Synced"/>. O(rows / 8)
        /// vector compares; the check of a world that made a structural change since (else the answer is yes).
        /// </summary>
        public bool SameRows()
        {
            var table = Table;
            int count = Count;
            if (table.Count != count) return false;
            if (!MemoryMarshal.Cast<EntityId, long>(table.Slots.AsSpan(0, count)).SequenceEqual(MemoryMarshal.Cast<EntityId, long>(Slots.AsSpan(0, count))))
                return false;
            int words = (count + 63) >> 6;
            for (int c = 0; c < Columns.Length; c++)
            {
                if (table.Absent[c] != Absent[c]) return false;
                var bits = table.Present[c];
                var saved = Present[c];
                // A column that gained bits since but has every row present again compares as different: the full copy
                // that follows makes both sides hold bits, and the next check finds them equal.
                if (bits.IsNull != saved.IsNull) return false;
                if (!bits.IsNull && !bits.AsSpan(0, words).SequenceEqual(saved.AsSpan(0, words))) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Copy the rows (a dense table: outside passes) into <paramref name="into"/> (an earlier copy, its arrays reused
    /// when large enough, if it is of this table) or a new copy, made equal to the table at change tick
    /// <paramref name="tick"/> (<see cref="TableCopy.Synced"/>). When the copy was made equal to the table before and
    /// the table holds the same rows (<paramref name="same"/>: no structural change in the world since, else
    /// <see cref="TableCopy.SameRows"/>), only the words of tracked columns written since are copied, and untracked
    /// columns whole: O(rows written × columns + rows × untracked columns). Else O(rows × columns). Inside the
    /// structural gate.
    /// </summary>
    public TableCopy Capture(TableCopy into, NativeColumns owner, ulong tick, int rewrites, bool same)
    {
        int count = Count;
        if (into?.Table != this) into = null;
        if (into != null && InSync(into, rewrites, same))
        {
            CopyWritten(into, 0);
            into.Synced = tick;
            return into;
        }

        var rows = into ?? new TableCopy(this, owner);
        bool kept = into != null && Kept(into, rewrites); // its rows' lists may still match: see CopyChangedLists
        bool stream = StreamingStores.CopyPays(UnmanagedBytes(count));
        for (int c = 0; c < Columns.Length; c++)
        {
            var info = _infos[c];
            ref var column = ref rows.Columns[c];
            if (info.Owner >= 0) continue; // change ticks: a restore stamps or clears them
            if (info.Size < 0)
            {
                int old = into?.Count ?? 0;
                // The copy's lists it no longer holds lose a holder (a buffer's list is shared with the row it copied).
                if (column == null || Unsafe.As<Array>(column).Length < count)
                {
                    if (column != null) info.Discard(column, 0, old);
                    column = info.Create(count);
                    old = 0;
                }
                else if (old > count) info.Discard(column, count, old - count); // no stale references kept alive
                if (kept && info.IsBuffer) CopyChangedLists(c, rows, count, Math.Min(old, count), into.Synced, toCopy: true);
                else info.CopyRows(Columns[c], column, count);
            }
            else
            {
                int bytes = count * info.Size;
                if (column is not ColumnBlock { } block || block.Bytes < bytes)
                {
                    (column as ColumnBlock)?.Retire();
                    column = rows.Owner.Allocate(bytes, false);
                }

                CopyBlock(ref Aligned(column), ref Aligned(Columns[c]), bytes, stream);
            }

            int words = (count + 63) >> 6;
            if (Present[c] is { IsNull: false } bits)
            {
                ref var saved = ref rows.Present[c];
                if (saved.IsNull || saved.Length < words)
                {
                    saved.Retire();
                    saved = rows.TakeBits(c, words);
                }

                bits.AsSpan(0, words).CopyTo(saved.AsSpan());
            }
            else rows.DropBits(c);
        }

        if (rows.Slots.Length < count)
        {
            rows.Slots.Retire();
            rows.Slots = NativeArray<EntityId>.Allocate(rows.Owner, count);
        }

        Slots.AsSpan(0, count).CopyTo(rows.Slots.AsSpan()); // after the columns: CopyChangedLists compares the old slots
        Absent.CopyTo(rows.Absent, 0);
        rows.Count = count;
        rows.Synced = tick;
        rows.Rewrites = rewrites;
        return rows;
    }

    /// <summary>
    /// Whether <paramref name="rows"/> was made equal to this table and no load rewrote rows since, so a row holding the
    /// entity the copy holds in that row, its tracked column not written since <see cref="TableCopy.Synced"/>, holds
    /// the copy's value, though other rows changed (<see cref="CopyChangedLists"/>).
    /// </summary>
    private static bool Kept(TableCopy rows, int rewrites) => rows.Synced != 0 && rows.Rewrites == rewrites;

    /// <summary>
    /// Copy the lists of buffer column <paramref name="c"/>, rows [0, <paramref name="count"/>), between the table and
    /// <paramref name="rows"/> (a copy <see cref="Kept"/>, of other rows than the table's now: the full path), into the
    /// copy (<paramref name="toCopy"/>) or back: a row below <paramref name="kept"/> (rows both sides held before) that
    /// holds the same entity on both sides and was not written since <paramref name="since"/> (the copy's
    /// <see cref="TableCopy.Synced"/>) holds equal elements on both sides and is skipped; every other row gets copies in
    /// a list of the target's own (<see cref="BufferStore.AssignOwn"/>). Before either side's slots are overwritten.
    /// O(rows + elements copied).
    /// </summary>
    private void CopyChangedLists(int c, TableCopy rows, int count, int kept, ulong since, bool toCopy)
    {
        var info = _infos[c];
        int ticks = ColumnIndex(info.Companion);
        ref ulong tick = ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(ticks));
        ref long mine = ref Unsafe.As<EntityId, long>(ref Slots.Ref0);
        ref long theirs = ref Unsafe.As<EntityId, long>(ref rows.Slots.Ref0);
        for (int first = 0; first < count; first += 64)
        {
            int end = Math.Min(64, count - first);
            ulong copy = 0;
            for (int i = 0; i < end; i++)
            {
                int row = first + i;
                // Below kept: rows of both sides' slots and of the ticks column (the table's capacity covers them).
                if (row >= kept || Unsafe.Add(ref mine, row) != Unsafe.Add(ref theirs, row) || Unsafe.Add(ref tick, row) >= since)
                    copy |= 1UL << i;
            }

            if (copy == 0) continue;
            if (toCopy) info.CopyWritten(Columns[c], rows.Columns[c], first, copy);
            else info.CopyWritten(rows.Columns[c], Columns[c], first, copy);
        }
    }

    /// <summary>
    /// Whether <paramref name="rows"/> (a copy of this table) differs from it only in rows written since its
    /// <see cref="TableCopy.Synced"/>: it was made equal to the table, no load rewrote rows since, and the table holds
    /// the same rows (<paramref name="same"/>, else compared).
    /// </summary>
    private static bool InSync(TableCopy rows, int rewrites, bool same) =>
        rows.Synced != 0 && rows.Rewrites == rewrites && (same || rows.SameRows());

    /// <summary>
    /// Copy the rows written since <paramref name="rows"/>' <see cref="TableCopy.Synced"/> between the table and the
    /// copy, which hold the same rows: into the copy (<paramref name="stamp"/> 0), else back into the table, the rows
    /// copied back stamped at change tick <paramref name="stamp"/> (a restore counts as a write of the rows it changes).
    /// Per tracked column, the 64-row words its change ticks say were written (the column's latest tick and the
    /// 4,096-row blocks skip the rest): an unmanaged word whole (its other rows hold the same bytes on both sides), a
    /// buffer's rows each into a list of the target's own (<see cref="BufferStore.AssignOwn"/>: no list is shared
    /// afterwards, so the next write of either side is in place); untracked columns whole, as they carry no ticks.
    /// Slots, presence bits and absent counts are equal already.
    /// </summary>
    private void CopyWritten(TableCopy rows, ulong stamp)
    {
        int count = Count;
        int words = (count + 63) >> 6;
        ulong since = rows.Synced;
        bool toCopy = stamp == 0;
        bool stream = StreamingStores.CopyPays(UnmanagedBytes(count));
        for (int c = 0; c < Columns.Length; c++)
        {
            var info = _infos[c];
            if (info.Owner >= 0) continue; // change ticks: never kept by a copy
            var copy = rows.Columns[c];
            int ticks = info.Companion >= 0 ? ColumnIndex(info.Companion) : -1;
            if (ticks < 0)
            {
                // Untracked: the table's rows may have been written through refs without a trace.
                if (info.Size >= 0) CopyBytes(c, copy, 0, count, toCopy, stream);
                else if (toCopy) info.CopyRows(Columns[c], copy, count); // never a buffer: buffers are tracked
                else info.CopyRows(copy, Columns[c], count);
                continue;
            }

            if (LastWrite(ticks) < since) continue; // no row written since
            // Stamping a word raises its summaries to a tick at or above since: the walk, forward, still finds the next.
            for (int w = NextWritten(ticks, since, 0, words); w >= 0; w = NextWritten(ticks, since, w + 1, words))
            {
                int first = w << 6, rowCount = Math.Min(64, count - first);
                ulong written = WrittenRows(ticks, w, since) & (rowCount == 64 ? ulong.MaxValue : (1UL << rowCount) - 1);
                if (info.Size >= 0)
                {
                    // A few rows one by one (scattered writes: a row each), else the whole word in one copy, its rows
                    // not written since holding the same bytes on both sides.
                    if (BitOperations.PopCount(written) > SparseRows) CopyBytes(c, copy, first, rowCount, toCopy);
                    else
                        for (ulong left = written; left != 0; left &= left - 1)
                            CopyBytes(c, copy, first + BitOperations.TrailingZeroCount(left), 1, toCopy);
                }
                else if (toCopy) info.CopyWritten(Columns[c], copy, first, written);
                else info.CopyWritten(copy, Columns[c], first, written);
                if (!toCopy && written != 0) StampWritten(ticks, first, written, stamp);
            }
        }
    }

    /// <summary>
    /// The most written rows of a 64-row word an incremental capture or restore copies one by one; more, and it copies the
    /// word whole. A row's copy is a few instructions, the word's a memmove of 64 rows.
    /// </summary>
    private const int SparseRows = 8;

    /// <summary>
    /// Rows <paramref name="rows"/> (bit i: row <paramref name="first"/> + i, one 64-row word) of change-tick column
    /// <paramref name="column"/> get <paramref name="tick"/>, the world's current one.
    /// </summary>
    private void StampWritten(int column, int first, ulong rows, ulong tick)
    {
        ref ulong ticks = ref Unsafe.Add(ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(column)), first);
        for (ulong left = rows; left != 0; left &= left - 1) Unsafe.Add(ref ticks, BitOperations.TrailingZeroCount(left)) = tick;
        NoteWord(column, first, rows, tick);
    }

    /// <summary>
    /// Rows [<paramref name="first"/>, <paramref name="first"/> + <paramref name="count"/>) of unmanaged column
    /// <paramref name="c"/> copied into <paramref name="copy"/> (a copy's bytes of it), or back from it.
    /// </summary>
    private void CopyBytes(int c, object copy, int first, int count, bool toCopy, bool stream = false)
    {
        int size = _infos[c].Size;
        ref byte table = ref Unsafe.Add(ref Aligned(Columns[c]), (nint)first * size);
        ref byte saved = ref Unsafe.Add(ref Aligned(copy), (nint)first * size);
        if (count == 1 && size != 0) // one row without a memmove call (CopyBytes: two arrays, no overlap)
        {
            if (toCopy) CopyBytes(ref table, ref saved, size);
            else CopyBytes(ref saved, ref table, size);
        }
        else if (toCopy) CopyBlock(ref saved, ref table, count * size, stream);
        else CopyBlock(ref table, ref saved, count * size, stream);
    }

    /// <summary>
    /// The bytes of this table's unmanaged columns over <paramref name="rows"/> rows: what a capture or restore of them
    /// copies in all, the measure <see cref="StreamingStores.CopyPays"/> compares with the last-level cache.
    /// O(columns).
    /// </summary>
    private long UnmanagedBytes(int rows)
    {
        long bytes = 0;
        for (int c = 0; c < _infos.Length; c++)
            if (_infos[c].Size > 0) bytes += (long)_infos[c].Size * rows;
        return bytes;
    }

    /// <summary>
    /// <paramref name="bytes"/> bytes from <paramref name="from"/> to <paramref name="to"/> (no overlap): around the
    /// caches when the operation's copies are past the last-level cache (<paramref name="stream"/>, from
    /// <see cref="StreamingStores.CopyPays"/>), else memmove.
    /// </summary>
    internal static void CopyBlock(ref byte to, ref byte from, long bytes, bool stream)
    {
        if (stream) StreamingStores.Copy(ref to, ref from, (nuint)bytes);
        else Unsafe.CopyBlockUnaligned(ref to, ref from, (uint)bytes);
    }

    /// <summary>
    /// The first word at or after <paramref name="word"/> (below <paramref name="words"/>) of change-tick column
    /// <paramref name="column"/> with a row written at <paramref name="since"/> or later, or -1: blocks older than it
    /// are skipped whole, and in a block whose other words are older (<see cref="BlockTicks.Rest"/>) only its latest
    /// words are looked at (one bit scan).
    /// </summary>
    private unsafe int NextWritten(int column, ulong since, int word, int words)
    {
        // The summaries cover the column's capacity (words < it, a block per 64 of them): plain pointers held in
        // locals, no range check and no reload of a block's address per word.
        BlockTicks* blocks = Blocks[column].Data;
        WordTicks* summaries = Words[column].Data;
        while (word < words)
        {
            int b = word >> 6;
            ref readonly var block = ref blocks[b];
            if (block.Latest >= since)
            {
                ulong candidates = (block.Rest >= since ? ulong.MaxValue : block.Words) & ulong.MaxValue << word; // shift is mod 64
                for (; candidates != 0; candidates &= candidates - 1)
                {
                    int w = (b << 6) + BitOperations.TrailingZeroCount(candidates);
                    if (w >= words) return -1;
                    if (summaries[w].Write >= since) return w;
                }
            }

            word = (b + 1) << 6;
        }

        return -1;
    }

    /// <summary>
    /// The rows of word <paramref name="word"/> of change-tick column <paramref name="column"/> written at
    /// <paramref name="since"/> or later (one bit each): the word's latest rows when every other row is older, else
    /// read from the rows' ticks.
    /// </summary>
    private unsafe ulong WrittenRows(int column, int word, ulong since)
    {
        ref readonly var summary = ref Words[column].Data[word]; // the summaries cover the capacity
        if (summary.Write < since) return 0;
        if (summary.Rest < since) return summary.Rows;
        ref ulong ticks = ref Unsafe.Add(ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(column)), word << 6);
        int end = Math.Min(64, Slots.Length - (word << 6)); // the ticks column has the table's capacity
        return RowsAtOrAfter(ref ticks, end, since);
    }

    /// <summary>
    /// The ticks of <paramref name="ticks"/>[0, <paramref name="count"/>) (at most 64) at <paramref name="since"/> or
    /// later, one bit each: a vector compare per 4 (256-bit) or 2 (128-bit) ticks and its sign bits, then the rest one
    /// by one. Ticks never reach 2^63, so a signed compare orders them.
    /// </summary>
    private static ulong RowsAtOrAfter(ref ulong ticks, int count, ulong since)
    {
        ulong rows = 0;
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var bound = Vector256.Create((long)since - 1);
            for (; i + 4 <= count; i += 4)
            {
                var v = Vector256.LoadUnsafe(ref Unsafe.As<ulong, long>(ref Unsafe.Add(ref ticks, i)));
                rows |= (ulong)Vector256.GreaterThan(v, bound).ExtractMostSignificantBits() << i;
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            var bound = Vector128.Create((long)since - 1);
            for (; i + 2 <= count; i += 2)
            {
                var v = Vector128.LoadUnsafe(ref Unsafe.As<ulong, long>(ref Unsafe.Add(ref ticks, i)));
                rows |= (ulong)Vector128.GreaterThan(v, bound).ExtractMostSignificantBits() << i;
            }
        }

        for (; i < count; i++)
            if (Unsafe.Add(ref ticks, i) >= since) rows |= 1UL << i;
        return rows;
    }

    /// <summary>
    /// Put the rows of <paramref name="rows"/> back (null: empty the table). The entity records are restored by the
    /// world. When the copy is in sync with the table (<see cref="Capture"/>'s <paramref name="same"/>), only the rows
    /// written since its <see cref="TableCopy.Synced"/> are copied back, stamped at <paramref name="tick"/> (and
    /// untracked columns whole): true, nothing moved. Else every row is copied (O(rows × columns)), with
    /// <paramref name="swap"/> the lists of buffer columns changing sides, else a row written since the capture taking
    /// copies of the snapshot's elements (see <see cref="ComponentInfo.CopyRows"/>), and the change ticks are the
    /// caller's to stamp or clear: false. Inside the structural gate, outside passes, on a dense table (no tombstones:
    /// World.Restore fills the holes first).
    /// </summary>
    public bool Restore(TableCopy rows, int rewrites, bool same, ulong tick, bool swap = false)
    {
        if (!swap && rows != null && InSync(rows, rewrites, same))
        {
            CopyWritten(rows, tick);
            Order?.Reset(); // values came back: the blocks are drawn again by the next update
            return true;
        }

        bool kept = !swap && rows != null && Kept(rows, rewrites); // its rows' lists may still match: see CopyChangedLists
        ulong since = rows?.Synced ?? 0;
        Vacate();
        if (rows != null) rows.Synced = 0; // the caller syncs it again once the table holds its rows (not a load's)
        int count = rows?.Count ?? 0;
        int before = Math.Min(Count, count); // rows both sides held
        if (_hasManaged && Count > count)
        {
            // The rows past the restored ones are gone: their buffers' lists go back to their pool. Dense, so each list
            // belongs to its row only (a tombstone may still name the list of the row it moved to).
            ReleaseBuffers(count, Count - count);
            ReleaseRows(count, Count - count);
        }

        Reserve(count, false); // the copy writes every row next
        if (rows != null)
        {
            bool stream = StreamingStores.CopyPays(UnmanagedBytes(count));
            for (int c = 0; c < Columns.Length; c++)
            {
                if (_infos[c].Owner >= 0) continue; // change ticks: stamped or cleared by the caller
                if (kept && _infos[c].IsBuffer) CopyChangedLists(c, rows, count, before, since, toCopy: false);
                else if (_infos[c].Size < 0) _infos[c].CopyRows(rows.Columns[c], Columns[c], count, swap, own: !swap);
                else
                    CopyBlock(ref Aligned(Columns[c]), ref Aligned(rows.Columns[c]),
                        count * _infos[c].Size, stream);
            }

            rows.Slots.AsSpan(0, count).CopyTo(Slots.AsSpan()); // after the columns: CopyChangedLists compares the old slots
        }

        foreach (ref var row in Slots.AsSpan(count, Math.Max(Count - count, 0))) row = new EntityId(Tombstone, row.Version);
        for (int c = 0; c < Columns.Length; c++)
        {
            // A column that gained presence bits after the capture keeps them, every row present.
            var saved = rows != null ? rows.Present[c] : default;
            if (!saved.IsNull) saved.AsSpan(0, (count + 63) >> 6).CopyTo(BitsOrAllocate(c).AsSpan());
            else if (Bits(c) is { IsNull: false } bits) bits.AsSpan().Fill(ulong.MaxValue);
            Absent[c] = rows?.Absent[c] ?? 0;
        }

        Count = AliveCount = count;
        _holeCount = 0;
        _unlisted = false;
        Dirty = false;
        Order?.Reset(); // the rows come back in the order they were saved in; the clusters are drawn again by the next update
        return false;
    }

    /// <summary>
    /// Close the tombstones by moving the last alive rows into them (O(tombstones x columns); row order does not
    /// matter for a table), rewriting the moved entities' slots. Never while a pass iterates.
    /// </summary>
    public void FillHoles(NativeArray<EntityMeta> meta)
    {
        // Holes below AliveCount are exactly as many as alive rows at or above it: each takes the last of those, found
        // from the end (a vectorized range search for a non-negative row in Rows64). Holes at or above AliveCount fall
        // off with the end. The recorded holes are every tombstone below Count, each once.
        var rows = Rows64(Count);
        int alive = AliveCount;
        int end = rows.Length; // alive rows still to move live in [alive, end)
        if (_unlisted)
        {
            // More tombstones than the list holds: those below AliveCount found a word of 64 rows at a time (their sign
            // bits), in row order; past the list's room there is at least one per 64 rows. A move fills a hole of the
            // word from a row at or above AliveCount, so the word's other bits stay true.
            for (int first = 0; first < alive; first += 64)
            {
                ulong holes = Negatives(rows.Slice(first, Math.Min(64, alive - first)));
                for (; holes != 0; holes &= holes - 1)
                {
                    int hole = first + BitOperations.TrailingZeroCount(holes);
                    end = alive + rows.Slice(alive, end - alive).LastIndexOfAnyExceptInRange(long.MinValue, -1);
                    Fill(hole, end, meta);
                }
            }
        }
        else
        {
            var holes = _holes.AsSpan(0, _holeCount);
            for (int i = 0; i < holes.Length; i++)
            {
                int hole = holes[i];
                if (hole >= alive) continue;
                end = alive + rows.Slice(alive, end - alive).LastIndexOfAnyExceptInRange(long.MinValue, -1);
                Fill(hole, end, meta);
            }
        }

        if (_hasManaged && rows.Length > alive) ReleaseRows(alive, rows.Length - alive);
        Count = alive;
        _holeCount = 0;
        _unlisted = false;
        Dirty = false;
        Order?.Shrink(alive);
    }

    /// <summary>The entity of row <paramref name="end"/> goes to the tombstone in row <paramref name="hole"/> and leaves one.</summary>
    private void Fill(int hole, int end, NativeArray<EntityMeta> meta)
    {
        MoveRow(end, hole, meta);
        int moved = Slots[hole].Index;
        Vacate(moved, moved);
        ref var row = ref Slots[end];
        row = new EntityId(Tombstone, row.Version);
    }

    /// <summary>Bit i set for each negative element i of <paramref name="rows"/> (at most 64): the tombstones of a word of rows.</summary>
    private static ulong Negatives(ReadOnlySpan<long> rows)
    {
        ulong bits = 0;
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
            for (; i + Vector256<long>.Count <= rows.Length; i += Vector256<long>.Count)
                bits |= (ulong)Vector256.ExtractMostSignificantBits(Vector256.Create(rows.Slice(i))) << i;
        for (; i < rows.Length; i++)
            if (rows[i] < 0) bits |= 1UL << i;
        return bits;
    }

    /// <summary>
    /// Move every row to its place in a new order: row <c>i</c> takes the entity that was in row
    /// <paramref name="order"/>[i] (a permutation of [0, <see cref="Count"/>)), with its values in every column, its
    /// presence bits, its change ticks (the word and block summaries rebuilt exactly from them) and its id, and the
    /// moved entities' slots rewritten. The re-sort of an ordered table (<see cref="RowOrder"/>); the other sanctioned
    /// way, beside <see cref="FillHoles"/>, to rewrite rows and slots. Absent counts and <see cref="LastWrite"/> stay
    /// (a permutation changes neither). Each column and the slots are gathered into a spare of their shape from
    /// <paramref name="spares"/> and swapped in, the old ones becoming the spares (no copy back); the caller bumps the
    /// world's StorageVersion, since columns change. Inside the structural gate, outside passes, on a dense table.
    /// O(rows × columns), allocation-free in steady state (one spare per shape, made by the first sort).
    /// </summary>
    public void Permute(ReadOnlySpan<int> order, NativeArray<EntityMeta> meta, ColumnSpares spares)
    {
        int n = Count;
        if (order.Length != n || AliveCount != n) throw new InvalidOperationException("A permutation covers every row of a dense table");
        Vacate();
        for (int c = 0; c < Columns.Length; c++)
        {
            var info = _infos[c];
            if (info.Size == 0) continue; // a tag: no values to move
            var old = Columns[c];
            var into = spares.Take(old) ?? NewColumn(info, Slots.Length, false);
            if (info.Managed) info.Permute(old, into, order);
            else
            {
                GatherBytes(ref Aligned(old), ref Aligned(into), info.Size, order);
                // Change ticks past the rows stay: the summaries cover the table's capacity. Other columns' rows past
                // Count hold nothing a reader uses (a new row writes its values).
                if (info.Owner >= 0)
                    Unsafe.CopyBlockUnaligned(ref Unsafe.Add(ref Aligned(into), (nint)n * info.Size), ref Unsafe.Add(ref Aligned(old), (nint)n * info.Size),
                        (uint)((Slots.Length - n) * info.Size));
            }

            Columns[c] = into;
            ByBit[Components[c]].Set(into, info.Managed);
            Direct.Publish(this, c);
            spares.Give(old);
        }

        foreach (short c in _bitColumns) PermuteBits(Present[c], order, spares);
        if (_tracked)
            for (int c = 0; c < Words.Length; c++)
                if (!Words[c].IsNull) RebuildTicks(c, order, spares);

        // The slots too, the versions of the rows past Count with them (a tombstone keeps its version).
        var slots = spares.Take(Slots.Block) is ColumnBlock spare ? NativeArray<EntityId>.Of(spare) : NativeArray<EntityId>.Allocate(Native, Slots.Length);
        Gather(ref Unsafe.As<EntityId, long>(ref Slots.Ref0), ref Unsafe.As<EntityId, long>(ref slots.Ref0), order);
        Slots.AsSpan(n).CopyTo(slots.AsSpan(n));
        spares.Give(Slots.Block);
        Slots = slots;
        // Rows of a dense table hold live entities, whose ids are valid meta indices.
        ref var records = ref meta.Ref0;
        // The rows' ids through a ref taken once: a store to a record would otherwise reload Slots' address and length
        // from the table and check the index on every row.
        ref var ids = ref slots.Ref0;
        for (int i = 0; i < n; i++) Unsafe.Add(ref records, Unsafe.Add(ref ids, i).Index).Slot = i;
    }

    /// <summary>Rows [0, order.Length) of an unmanaged column of <paramref name="size"/>-byte rows gathered into <paramref name="into"/> in the new order.</summary>
    private static void GatherBytes(ref byte rows, ref byte into, int size, ReadOnlySpan<int> order)
    {
        switch (size) // one loop per common size: a load and a store per row, no copy call
        {
            case 0: break;
            case 1: Gather(ref rows, ref into, order); break;
            case 2: Gather(ref Unsafe.As<byte, short>(ref rows), ref Unsafe.As<byte, short>(ref into), order); break;
            case 4: Gather(ref Unsafe.As<byte, int>(ref rows), ref Unsafe.As<byte, int>(ref into), order); break;
            case 8: Gather(ref Unsafe.As<byte, long>(ref rows), ref Unsafe.As<byte, long>(ref into), order); break;
            case 16: Gather(ref Unsafe.As<byte, Vector128<byte>>(ref rows), ref Unsafe.As<byte, Vector128<byte>>(ref into), order); break;
            default:
                for (int i = 0; i < order.Length; i++)
                    CopyBytes(ref Unsafe.Add(ref rows, (nint)order[i] * size), ref Unsafe.Add(ref into, (nint)i * size), size);
                break;
        }
    }

    /// <summary>
    /// into[i] = from[order[i]]. No bounds checks: <paramref name="order"/> holds rows of the source (a permutation of
    /// [0, order.Length)), and <paramref name="into"/> has order.Length elements.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Gather<TRow>(ref TRow from, ref TRow into, ReadOnlySpan<int> order) where TRow : unmanaged
    {
        ref int at = ref MemoryMarshal.GetReference(order);
        for (int i = 0; i < order.Length; i++) Unsafe.Add(ref into, i) = Unsafe.Add(ref from, Unsafe.Add(ref at, i));
    }

    /// <summary>The presence bits of rows [0, order.Length) in the new order; the bits past them stay.</summary>
    private static unsafe void PermuteBits(NativeArray<ulong> present, ReadOnlySpan<int> order, ColumnSpares spares)
    {
        // The words through their addresses (the bits cover the table's capacity, the scratch at least words): no range
        // check per row.
        int words = (order.Length + 63) >> 6;
        ulong* bits = present.Data;
        ulong* scratch = spares.Scratch<ulong>(ColumnSpares.Words, words).Data;
        for (int w = 0; w < words; w++)
        {
            int first = w << 6, end = Math.Min(first + 64, order.Length);
            ulong word = w == words - 1 && end - first < 64 ? bits[w] & ~((1UL << (end - first)) - 1) : 0; // rows past the count keep theirs
            for (int i = first; i < end; i++)
            {
                int from = order[i];
                word |= (bits[from >> 6] >> from & 1) << i; // shift is mod 64
            }

            scratch[w] = word;
        }

        new ReadOnlySpan<ulong>(scratch, words).CopyTo(new Span<ulong>(bits, words));
    }

    /// <summary>
    /// The change-tick summaries of change-tick column <paramref name="column"/> after its rows (already gathered)
    /// moved by <paramref name="order"/>: each word's <see cref="WordTicks.Write"/>, <see cref="WordTicks.Rows"/> and
    /// <see cref="WordTicks.Rest"/> exactly from its rows' ticks (every row of the word below the capacity, as the
    /// summaries cover them), its <see cref="WordTicks.Removed"/> the largest bound of the words its rows came from, and
    /// the blocks (writes and removals) from the words. A pass after the sort finds every row written or removed since
    /// its tick, in its new place.
    /// </summary>
    private unsafe void RebuildTicks(int column, ReadOnlySpan<int> order, ColumnSpares spares)
    {
        // The summaries cover the capacity and the scratch at least count words: their addresses, no range check per row.
        var summaries = Words[column];
        WordTicks* words = summaries.Data;
        int count = (order.Length + 63) >> 6;
        ulong* removed = spares.Scratch<ulong>(ColumnSpares.Words, count).Data;
        for (int w = 0; w < count; w++)
        {
            ulong bound = 0;
            for (int i = w << 6, end = Math.Min(i + 64, order.Length); i < end; i++) bound = Math.Max(bound, words[order[i] >> 6].Removed);
            if (w == count - 1 && (order.Length & 63) != 0) bound = Math.Max(bound, words[w].Removed); // rows past the count stay
            removed[w] = bound;
        }

        ref ulong ticks = ref Unsafe.As<RowTick, ulong>(ref Data<RowTick>(column));
        int capacity = Slots.Length;
        for (int w = 0; w < count; w++)
        {
            ulong write = 0, rest = 0, rows = 0;
            for (int i = w << 6, end = Math.Min(i + 64, capacity), bit = 0; i < end; i++, bit++)
            {
                ulong tick = Unsafe.Add(ref ticks, i);
                if (tick > write)
                {
                    rest = Math.Max(rest, write);
                    write = tick;
                    rows = 1UL << bit;
                }
                else if (tick == write) rows |= 1UL << bit;
                else rest = Math.Max(rest, tick);
            }

            words[w] = new WordTicks { Write = write, Rest = rest, Rows = rows, Removed = removed[w] };
        }

        RebuildBlocks(Blocks[column], summaries, count, static (in WordTicks word) => word.Write);
        RebuildBlocks(Removals[column], summaries, count, static (in WordTicks word) => word.Removed);
    }

    private delegate ulong WordTick(in WordTicks word);

    /// <summary>The blocks over words [0, <paramref name="count"/>) from each word's tick (<paramref name="tick"/>); the blocks past them stay.</summary>
    private static void RebuildBlocks(NativeArray<BlockTicks> blocks, NativeArray<WordTicks> words, int count, WordTick tick)
    {
        for (int b = 0; b <= (count - 1) >> 6; b++)
        {
            ulong latest = 0, rest = 0, set = 0;
            for (int w = b << 6, end = Math.Min(w + 64, words.Length), bit = 0; w < end; w++, bit++)
            {
                ulong t = tick(in words[w]);
                if (t > latest)
                {
                    rest = Math.Max(rest, latest);
                    latest = t;
                    set = 1UL << bit;
                }
                else if (t == latest) set |= 1UL << bit;
                else rest = Math.Max(rest, t);
            }

            ref var block = ref blocks[b];
            block.Latest = latest;
            block.Words = set;
            block.Rest = rest;
        }
    }

    /// <summary>
    /// Copy one element between two columns of the same component type. Unmanaged elements move as bytes with
    /// fixed-width loads for the common sizes (no memmove call); managed ones through their typed copy.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CopyElement(ComponentInfo info, object source, int sourceSlot, object target, int targetSlot)
    {
        int size = info.Size;
        if (size < 0)
        {
            info.CopyManaged(source, sourceSlot, target, targetSlot);
            return;
        }

        CopyBytes(ref Unsafe.Add(ref Aligned(source), (nint)sourceSlot * size),
            ref Unsafe.Add(ref Aligned(target), (nint)targetSlot * size), size);
    }

    /// <summary>
    /// One unmanaged component of <paramref name="size"/> (at least 1) bytes, without calls: two overlapping loads and
    /// stores cover any size up to 16, larger ones copy 16-byte blocks and finish with an overlapping last block. No call
    /// keeps the loops that copy many components (CopyRow) free of spills around a memcpy. The ranges never overlap
    /// (different tables, or different rows of one column), so every load may come before its store.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CopyBytes(ref byte from, ref byte to, int size)
    {
        nint last = size;
        if (size > 16)
        {
            for (nint at = 0; at < last - 16; at += 16)
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, at), Unsafe.ReadUnaligned<Vector128<byte>>(ref Unsafe.Add(ref from, at)));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, last - 16), Unsafe.ReadUnaligned<Vector128<byte>>(ref Unsafe.Add(ref from, last - 16)));
        }
        else if (size >= 8)
        {
            long head = Unsafe.ReadUnaligned<long>(ref from), tail = Unsafe.ReadUnaligned<long>(ref Unsafe.Add(ref from, last - 8));
            Unsafe.WriteUnaligned(ref to, head);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, last - 8), tail);
        }
        else if (size >= 4)
        {
            int head = Unsafe.ReadUnaligned<int>(ref from), tail = Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref from, last - 4));
            Unsafe.WriteUnaligned(ref to, head);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, last - 4), tail);
        }
        else if (size >= 2)
        {
            short head = Unsafe.ReadUnaligned<short>(ref from), tail = Unsafe.ReadUnaligned<short>(ref Unsafe.Add(ref from, last - 2));
            Unsafe.WriteUnaligned(ref to, head);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, last - 2), tail);
        }
        else
        {
            to = from;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Transition GetAddEdge(int bit) => bit < _addEdges.Length ? _addEdges[bit] : null;

    /// <summary>Forget every cached transition (a table they lead to was dropped: World.RemoveTypes). Inside the gate.</summary>
    public void ClearEdges()
    {
        _addEdges = [];
        _addSetEdges = [];
        _regroupEdges = null;
    }

    /// <summary>
    /// Forget the cached transitions that lead to a table of <paramref name="dropped"/> (World.TrimExcess): the next
    /// change resolves them again, to a new table. Inside the gate.
    /// </summary>
    public void ForgetEdges(System.Collections.Generic.HashSet<Archetype> dropped)
    {
        Forget(_addEdges, dropped);
        Forget(_addSetEdges, dropped);
        if (_regroupEdges == null) return;
        foreach (var pair in new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<long, Transition>>(_regroupEdges))
            if (dropped.Contains(pair.Value.Target))
                _regroupEdges.Remove(pair.Key);

        static void Forget(Transition[] edges, System.Collections.Generic.HashSet<Archetype> dropped)
        {
            for (int i = 0; i < edges.Length; i++)
                if (edges[i] != null && dropped.Contains(edges[i].Target))
                    edges[i] = null;
        }
    }

    public void SetAddEdge(int bit, Transition target) => SetEdge(ref _addEdges, bit, target);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Transition GetAddSetEdge(int signature) => signature < _addSetEdges.Length ? _addSetEdges[signature] : null;

    public void SetAddSetEdge(int signature, Transition target) => SetEdge(ref _addSetEdges, signature, target);

    private static void SetEdge(ref Transition[] edges, int index, Transition target)
    {
        if (index >= edges.Length)
            Array.Resize(ref edges, Math.Max(index + 1, edges.Length * 2));
        edges[index] = target;
    }

    /// <summary>Description of column <paramref name="index"/> (a valid index: one description per column, no bounds check).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ComponentInfo Info(int index) => Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_infos), index);
}


/// <summary>
/// The change-tick summary of one 64-row word of a change-tick column, 32 bytes so a word's summaries share a cache
/// line (a Changed filter or a write reads one line, not three). <see cref="Rows"/> hold <see cref="Write"/>, the other
/// rows at most <see cref="Rest"/>; while <see cref="Rest"/> is below a pass's tick, <see cref="Rows"/> answer it
/// without reading the ticks.
/// </summary>
internal struct WordTicks
{
    /// <summary>The latest tick of the word's rows (exact for the rows below the table's capacity).</summary>
    public ulong Write;

    /// <summary>An upper bound of the ticks of the rows not in <see cref="Rows"/>.</summary>
    public ulong Rest;

    /// <summary>The rows whose tick is <see cref="Write"/> (all of them while <see cref="Rest"/> is below it).</summary>
    public ulong Rows;

    /// <summary>
    /// An upper bound of the ticks of the rows lacking the component: their removal ticks (or ticks copied with them).
    /// Writes of rows that have the component leave it, so a <c>Removed</c> filter skips words that were only written.
    /// </summary>
    public ulong Removed;
}

/// <summary>
/// The summary of a whole change-tick column, on a cache line of its own right before word 0 of its
/// <see cref="Archetype.Words"/>: a write that knows the words reaches the block and the column without the table.
/// </summary>
internal unsafe struct ColumnTicks
{
    /// <summary>The bytes before word 0: a cache line, so the words stay on whole lines.</summary>
    public const int Size = Archetype.CacheLine;

    /// <summary>Block 0 of the column's <see cref="Archetype.Blocks"/>.</summary>
    public BlockTicks* Blocks;

    /// <summary>The latest tick stamped into the column (<see cref="Archetype.LastWrite"/>).</summary>
    public ulong Latest;

    /// <summary>The summary of the column whose word 0 is at <paramref name="words"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref ColumnTicks Of(WordTicks* words) => ref *(ColumnTicks*)((byte*)words - Size);

    /// <summary>
    /// The column got <paramref name="tick"/>, the world's current one. Stored once per tick: the chunks of a parallel pass
    /// all raise it, and read <see cref="Blocks"/> on the same line.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Raise(ulong tick)
    {
        if (Latest != tick) Latest = tick;
    }
}

/// <summary>
/// The summary of one tick of each word of a block of 64 words (<see cref="Archetype.Blocks"/>,
/// <see cref="Archetype.Removals"/>): <see cref="Words"/> are exactly the words at <see cref="Latest"/>, the others at
/// most <see cref="Rest"/>. While <see cref="Rest"/> is below a pass's tick, the block's words newer than it are
/// <see cref="Words"/>: one bit scan finds the next.
/// </summary>
internal struct BlockTicks
{
    /// <summary>The latest tick of the block's words.</summary>
    public ulong Latest;

    /// <summary>The words whose tick is <see cref="Latest"/>, one bit each.</summary>
    public ulong Words;

    /// <summary>An upper bound of the ticks of the words not in <see cref="Words"/>.</summary>
    public ulong Rest;

    /// <summary>
    /// The tick of the last parallel pass that opened the block (<see cref="Open"/>): while it is the tick being
    /// stamped, threads may share the block, so <see cref="Raise"/> ORs atomically; at any other tick one thread owns it.
    /// </summary>
    public ulong Shared;

    /// <summary>Words <paramref name="words"/> (bits) got tick <paramref name="tick"/>, each raised to it, never lowered.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Raise(ulong words, ulong tick)
    {
        if (tick == Latest)
        {
            // Chunks of a parallel pass smaller than a block share it, opened at the pass's tick (Open), so they only
            // ever take this branch: atomic for them, a plain OR for the owner thread's stamps of any other tick.
            if (tick == Shared) Interlocked.Or(ref Words, words);
            else Words |= words;
        }
        else if (tick > Latest)
        {
            Rest = Latest; // every word of the block held at most the previous latest
            Latest = tick;
            Words = words;
        }
        // Older than the latest (a copied row): the words were older still, so none is in Words.
        else Rest = Math.Max(Rest, tick);
    }

    /// <summary>
    /// Raise the block to <paramref name="tick"/> with no word at it yet, so that the threads of a pass at that tick
    /// share it through the atomic branch of <see cref="Raise"/>. The words at the previous latest join the rest: a
    /// reader since then visits all the block's words instead of those (the price of a block the pass leaves alone).
    /// </summary>
    public void Open(ulong tick)
    {
        Shared = tick; // before the early return: a block already at the tick is shared too
        if (tick <= Latest) return;
        Rest = Latest;
        Latest = tick;
        Words = 0;
    }
}

/// <summary>
/// A cached move from one archetype to another: the target and the copy plan of the components both have (pairs of
/// column indices), computed once per edge so a structural change copies the row without searching columns.
/// </summary>
internal sealed class Transition
{
    public readonly Archetype Source;
    public readonly Archetype Target;

    // One step per shared component (source column, target column, its description), and the same steps split by
    // kind: the unmanaged ones copy bytes in a loop without calls, the managed ones call their typed copy.
    private readonly Step[] _plan;
    private readonly Bytes[] _unmanaged;
    private readonly Step[] _managed;

    // Whether the tables share change-tick columns: a moved row raises the target's summaries to the source's.
    private readonly bool _ticks;

    private readonly struct Step(int from, int to, ComponentInfo info)
    {
        public readonly int From = from;
        public readonly int To = to;
        public readonly ComponentInfo Info = info;
    }

    // An unmanaged step: 12 bytes, five to a cache line, nothing the byte copy does not use.
    private readonly struct Bytes(int from, int to, int size)
    {
        public readonly int From = from;
        public readonly int To = to;
        public readonly int Size = size;
    }

    public Transition(Archetype source, Archetype target)
    {
        Source = source;
        Target = target;
        var plan = new System.Collections.Generic.List<Step>();
        for (int i = 0; i < source.Components.Length; i++)
        {
            int to = target.ColumnIndex(source.Components[i]);
            if (to >= 0) plan.Add(new Step(i, to, source.Info(i)));
        }

        _plan = plan.ToArray();
        var unmanaged = new System.Collections.Generic.List<Bytes>();
        var managed = new System.Collections.Generic.List<Step>();
        foreach (var step in plan)
            if (step.Info.Size >= 0) unmanaged.Add(new Bytes(step.From, step.To, step.Info.Size));
            else managed.Add(step);
        _unmanaged = unmanaged.ToArray();
        _managed = managed.ToArray();
        foreach (var step in _plan) _ticks |= step.Info.Owner >= 0;
    }

    /// <summary>
    /// Copy the shared components of row <paramref name="slot"/> into row <paramref name="targetSlot"/> of the target,
    /// and which of them the row lacks (cleared presence bits).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyRow(int slot, int targetSlot)
    {
        // Step columns are valid indices of both archetypes' Columns (built from them above): no bounds checks.
        ref object from = ref MemoryMarshal.GetArrayDataReference(Source.Columns);
        ref object to = ref MemoryMarshal.GetArrayDataReference(Target.Columns);
        foreach (ref readonly var step in _unmanaged.AsSpan())
        {
            int size = step.Size;
            Archetype.CopyBytes(ref Unsafe.Add(ref Archetype.Aligned(Unsafe.Add(ref from, step.From)), (nint)slot * size),
                ref Unsafe.Add(ref Archetype.Aligned(Unsafe.Add(ref to, step.To)), (nint)targetSlot * size), size);
        }

        foreach (ref readonly var step in _managed.AsSpan())
            step.Info.CopyManaged(Unsafe.Add(ref from, step.From), slot, Unsafe.Add(ref to, step.To), targetSlot);
        if (Source.HasAbsent) CopyAbsent(slot, targetSlot);
        if (_ticks) Archetype.RaiseWords(Source, slot, Target, targetSlot);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CopyAbsent(int slot, int targetSlot)
    {
        foreach (ref readonly var step in _plan.AsSpan())
            if (!Source.Has(step.From, slot))
                Target.MarkAbsent(step.To, targetSlot, keep: true); // a removed managed value was cleared already; a disabled one stays
    }
}

/// <summary>
/// The spare columns of a world's re-sorts (<see cref="Archetype.Permute"/>): a sort gathers each column into a spare of
/// its shape (array type and length) and swaps it in, and the old column becomes the spare, so the rows move once and
/// nothing is copied back. One spare per shape (unmanaged columns are blocks, so tables of one capacity and row size
/// share one; a native block let go is retired, <see cref="ColumnBlock.Retire"/>), managed ones cleared (they keep nothing alive): the memory of one column per shape of the
/// ordered tables, given back by <see cref="World.TrimExcess"/>. Also the sort's scratch (<see cref="Scratch{T}"/>): its
/// keys and rows, the words of a column's presence bits and tick bounds. Owner thread, inside the structural gate.
/// </summary>
internal sealed class ColumnSpares(NativeColumns native)
{
    private object[] _spares = [];
    private int _count;

    /// <summary>The roles of <see cref="Scratch{T}"/>: the radix sort's two buffers of keys of each width and of rows, and one of words.</summary>
    public const int Keys32 = 0, OtherKeys32 = 1, Keys64 = 2, OtherKeys64 = 3, Rows = 4, OtherRows = 5, Words = 6;

    private readonly ColumnBlock[] _scratch = new ColumnBlock[Words + 1]; // blocks of the world's (NativeColumns)
    private bool _scratched; // a block in _scratch

    /// <summary>
    /// The world's scratch for <paramref name="role"/>, at least <paramref name="length"/> long (contents meaningless),
    /// kept from one sort to the next. Not <c>ArrayPool.Shared</c>: under high memory load the pool drops its arrays at
    /// every gen2 collection, and each sort after one rented them anew (0 B tests measured 8 KB to 590 KB in loaded runs).
    /// Grown to a power of two, the table's rows rounded up, by the first sort of the largest table.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe NativeArray<T> Scratch<T>(int role, int length) where T : unmanaged =>
        _scratch[role] is { } kept && kept.Bytes >= (nint)length * sizeof(T) ? NativeArray<T>.Of(kept) : Grow<T>(role, length);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private NativeArray<T> Grow<T>(int role, int length) where T : unmanaged
    {
        _scratch[role]?.Retire();
        var grown = NativeArray<T>.Allocate(native, (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(length, 64)));
        _scratch[role] = grown.Block;
        _scratched = true;
        return grown;
    }

    /// <summary>
    /// The spare of <paramref name="like"/>'s shape (an array's type and length, a block's bytes), taken out (its
    /// contents meaningless, null references for a managed one); null when none.
    /// </summary>
    public object Take(object like)
    {
        for (int i = 0; i < _count; i++)
        {
            var spare = _spares[i];
            if (!SameShape(spare, like)) continue;
            _spares[i] = _spares[--_count];
            _spares[_count] = null;
            return spare;
        }

        return null;
    }

    /// <summary>
    /// Keep <paramref name="column"/> (a column or slots a sort replaced; a managed one cleared by the caller) as the
    /// spare of its shape, unless one is kept already (then it goes: to the GC, or a native block to its world's retired
    /// ones: one spare per shape).
    /// </summary>
    public void Give(object column)
    {
        for (int i = 0; i < _count; i++)
            if (SameShape(_spares[i], column))
            {
                (column as ColumnBlock)?.Retire();
                return;
            }

        if (_count == _spares.Length) Array.Resize(ref _spares, Math.Max(4, _count * 2));
        _spares[_count++] = column;
    }

    private static bool SameShape(object spare, object like) =>
        spare.GetType() == like.GetType() && (spare is ColumnBlock block
            ? block.Bytes == Unsafe.As<ColumnBlock>(like).Bytes
            : Unsafe.As<Array>(spare).Length == Unsafe.As<Array>(like).Length);

    /// <summary>Let every spare and scratch go (<see cref="World.TrimExcess"/>).</summary>
    public void Clear()
    {
        for (int i = 0; i < _count; i++) (_spares[i] as ColumnBlock)?.Retire();
        _spares = [];
        _count = 0;
        if (!_scratched) return; // no sort since the last trim: no scratch to let go
        foreach (var block in _scratch) block?.Retire();
        Array.Clear(_scratch);
        _scratched = false;
    }
}
