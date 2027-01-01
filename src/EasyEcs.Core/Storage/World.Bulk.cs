using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs;

// Bulk changes: one component set, removed, disabled or enabled on every entity a filter selects, in one pass through
// the structural gate (a round reset, a status lifted from everyone, a zone frozen).
public sealed partial class World
{
    /// <summary>
    /// Give every alive entity matching <paramref name="filter"/> component <typeparamref name="T"/> =
    /// <paramref name="value"/> (added, or replaced), as <c>Set</c> would one by one: tracked components count as
    /// written, indexes and groups follow. A retired entity, kept alive for its cleanup components (tagged
    /// <see cref="Retired"/>), is left out unless <paramref name="filter"/> names <see cref="Retired"/>
    /// (<c>With&lt;Retired&gt;()</c>): a bulk write does not bring it back. Returns how many entities. O(matching
    /// tables + rows); an entity that lacks <typeparamref name="T"/> moves once. Owner thread only.
    /// </summary>
    public int SetAll<T>(in T value, in QueryFilter filter = default) where T : struct, IComponent
    {
        filter.Whole(); // a bulk call changes every matching row
        var living = filter.Living(RetiredBit);
        var match = Volatile.Read(ref GetQueryEntry([], in living).Match);
        int count = match.CountAlive(filter.Tick); // a moved row can be visited again in its new table: count first
        var op = new SetOp<T> { Value = value, Bit = ComponentType<T>.Bit };
        using (Structural())
        {
            if (ComponentType<T>.Unique) ClaimBulk(match, filter.Tick, in value, kept: false);
            WalkDown(match, filter.Tick, ref op);
        }

        return count;
    }

    /// <summary>
    /// Remove component <typeparamref name="T"/> from every alive entity having it and matching
    /// <paramref name="filter"/>, as <c>Remove</c> would one by one (rows stay, presence bits clear): an entity whose
    /// <typeparamref name="T"/> is disabled loses the kept value and its <see cref="Disabled{T}"/> tag too. Retired
    /// entities, kept alive for their cleanup components, are reached too: removing those components is how they are released
    /// (they have no other components). Returns how many. O(matching tables + rows). Owner thread only.
    /// </summary>
    public int RemoveAll<T>(in QueryFilter filter = default) where T : struct, IComponent
    {
        var op = new RemoveOp { Bit = ComponentType<T>.Bit };
        using (Structural())
        {
            WalkDown(Bulk<T>(in filter), filter.Tick, ref op);
            // The disabled ones, as Remove drops them: only once some entity disabled T (no tag bit is made for it).
            if (ComponentInfo.Of(op.Bit).Disabler >= 0)
            {
                var dropped = new DropDisabledOp { Bit = op.Bit };
                WalkDown(Bulk<Disabled<T>>(in filter), filter.Tick, ref dropped);
                op.Count += dropped.Count;
            }

            if (_targetCount != 0) FollowLinks(); // a retired entity freed by losing its last cleanup component
        }

        return op.Count;
    }

    /// <summary>
    /// <see cref="Entity.Disable{T}"/> on every alive entity having <typeparamref name="T"/> and matching
    /// <paramref name="filter"/>: each keeps its value and gets <see cref="Disabled{T}"/>. Returns how many.
    /// O(matching tables + rows); a table's rows move once, to the table with the tag. Owner thread only.
    /// </summary>
    public int DisableAll<T>(in QueryFilter filter = default) where T : struct, IComponent
    {
        Entity.ThrowIfNotDisableable<T>();
        var op = new DisableOp { Bit = ComponentType<T>.Bit, Tag = DisabledType<T>.Bit };
        using (Structural()) WalkDown(Bulk<T>(in filter), filter.Tick, ref op);
        return op.Count;
    }

    /// <summary>
    /// <see cref="Entity.Enable{T}"/> on every alive entity with <typeparamref name="T"/> disabled and matching
    /// <paramref name="filter"/>: each gets its kept value back (a write of a tracked component; indexes follow).
    /// Returns how many. O(matching tables + rows). Owner thread only.
    /// </summary>
    public int EnableAll<T>(in QueryFilter filter = default) where T : struct, IComponent
    {
        var op = new EnableOp<T> { Bit = ComponentType<T>.Bit, Tag = DisabledType<T>.Bit };
        using (Structural())
        {
            var match = Bulk<Disabled<T>>(in filter);
            if (ComponentType<T>.Unique) ClaimBulk(match, filter.Tick, default(T), kept: true);
            WalkDown(match, filter.Tick, ref op);
        }

        return op.Count;
    }

    /// <summary>
    /// Before a bulk write of unique <typeparamref name="T"/>: every row of <paramref name="match"/> passing the filter
    /// claims the key it is about to hold (<paramref name="value"/>, or with <paramref name="kept"/> the value its
    /// disabled <typeparamref name="T"/> kept), each key once, so a taken or repeated key throws before any row changes.
    /// Cold: unique components only. Inside the structural gate.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ClaimBulk<T>(QueryMatch match, ulong since, in T value, bool kept) where T : struct, IComponent
    {
        var index = UniqueIndex(ComponentType<T>.Bit);
        index.BeginBatch();
        var op = new ClaimOp<T> { Index = Unsafe.As<IUniqueOf<T>>(index), Value = value, Bit = ComponentType<T>.Bit, Kept = kept };
        WalkDown(match, since, ref op);
    }

    // The tables of a bulk change of T. Retired entities hold cleanup components and Retired only, and cleanup
    // components cannot be disabled: DisableAll and EnableAll never reach them, and RemoveAll is meant to (a release).
    private QueryMatch Bulk<T>(in QueryFilter filter) where T : struct, IComponent
    {
        filter.Whole(); // a bulk call changes every matching row
        return GetMatchingArchetypes(TypeIndex<ComponentSignature, T>.Value, [ComponentType<T>.Bit], in filter);
    }

    /// <summary>
    /// A change a bulk walk makes (<see cref="WalkDown"/>), to one row or, where a table allows it, to the rows of one
    /// presence word at once; a struct, so the walk is specialized for it.
    /// </summary>
    private interface IRowOp
    {
        /// <summary>Whether <see cref="ApplyWord"/> may change the rows of <paramref name="table"/> (no row moves).</summary>
        bool Words(World world, Archetype table);

        /// <summary>
        /// Change the rows of presence word <paramref name="word"/> set in <paramref name="rows"/>; whether a presence
        /// bit flipped (the walk then bumps <see cref="StorageVersion"/> once: passes re-read presence bits, snapshots
        /// compare rows). Values written in place change neither.
        /// </summary>
        bool ApplyWord(World world, Archetype table, int word, ulong rows);

        /// <summary>Change one row; whatever moves it or flips a presence bit bumps <see cref="StorageVersion"/> itself.</summary>
        void Apply(World world, Archetype table, int slot, EntityId entity);
    }

    /// <summary>
    /// Apply <paramref name="op"/> to every alive row of <paramref name="match"/> passing its filter. A table without
    /// tombstones whose rows the op changes in place goes a presence word (64 rows) at a time; the others row by row,
    /// from the last row down: a row that moves away is filled by the table's last row, already visited, so the passing
    /// rows of each word (read once per word) stay valid for the rows below it. Inside the structural gate.
    /// </summary>
    private void WalkDown<TOp>(QueryMatch match, ulong since, ref TOp op) where TOp : struct, IRowOp
    {
        var tables = match.Archetypes;
        bool flipped = false;
        for (int t = 0; t < tables.Length; t++)
        {
            var table = tables[t];
            var rows = new RowFilter(match.Filters[t], since);
            int mode = rows.Mode(table);
            if (table.AliveCount == 0 || mode == RowFilter.None) continue;
            int count = table.Count;
            if (count == table.AliveCount && op.Words(this, table))
            {
                int words = ((count - 1) >> 6) + 1;
                if (mode == RowFilter.All)
                {
                    // every row passes: no word of the filter read
                    for (int w = 0; w < words; w++) flipped |= op.ApplyWord(this, table, w, RowFilter.RowMask(w, count));
                    continue;
                }

                var passes = new RowWords(in rows, table); // the filter's columns read once, not per word
                for (int w = 0; w < words; w++)
                {
                    ulong passing = passes.Word(in rows, in table, w) & RowFilter.RowMask(w, count);
                    if (passing != 0) flipped |= op.ApplyWord(this, table, w, passing);
                    if (passing == 0 || passes.Sparse) w = passes.NextPassing(in rows, in table, w + 1, words) - 1; // words without a passing row
                }

                continue;
            }

            for (int w = (count - 1) >> 6; w >= 0; w--)
            {
                ulong bits = rows.Word(table, w) & RowFilter.RowMask(w, count);
                // Words without a passing row: the walk changes no row below the one it visits, so the bits below hold.
                if (bits == 0) w = rows.PrevPassing(table, w - 1) + 1;
                for (; bits != 0; bits &= ~(1UL << 63 >> BitOperations.LeadingZeroCount(bits)))
                {
                    int slot = (w << 6) + 63 - BitOperations.LeadingZeroCount(bits);
                    if (slot >= table.Count) continue; // the rows above moved away (a regroup emptied the end)
                    var entity = table.Slots[slot];
                    if (entity.Index >= 0) op.Apply(this, table, slot, entity);
                }
            }
        }

        if (flipped) StorageVersion++; // passes re-read presence bits; a walk that only wrote values moved nothing
    }

    // ---------------- marked rows (MarkedRows): the bulk change after a pass ----------------

    // The world's pool of marks: a stack, owner thread only.
    internal MarkedRows _freeMarks;

    internal void SetMarked<T>(MarkedRows marks, in T value) where T : struct, IComponent
    {
        var op = new SetOp<T> { Value = value, Bit = ComponentType<T>.Bit };
        bool pass = false;
        try
        {
            using (Structural())
            {
                marks.CheckUnmoved();
                if (ComponentType<T>.Unique)
                {
                    var index = UniqueIndex(op.Bit);
                    index.BeginBatch();
                    var claim = new ClaimOp<T> { Index = Unsafe.As<IUniqueOf<T>>(index), Value = value, Bit = op.Bit };
                    WalkMarks(marks, ref claim, ref pass);
                }

                WalkMarks(marks, ref op, ref pass);
            }
        }
        finally
        {
            EndMarks(marks, pass);
        }
    }

    internal void RemoveMarked<T>(MarkedRows marks) where T : struct, IComponent
    {
        var op = new RemoveMarkedOp { Remove = new RemoveOp { Bit = ComponentType<T>.Bit } };
        bool pass = false;
        try
        {
            using (Structural())
            {
                marks.CheckUnmoved();
                WalkMarks(marks, ref op, ref pass);
                if (_targetCount != 0) FollowLinks(); // a retired entity freed by losing its last cleanup component
            }
        }
        finally
        {
            EndMarks(marks, pass);
        }
    }

    internal void DisableMarked<T>(MarkedRows marks) where T : struct, IComponent
    {
        Entity.ThrowIfNotDisableable<T>();
        var op = new DisableOp { Bit = ComponentType<T>.Bit, Tag = DisabledType<T>.Bit };
        bool pass = false;
        try
        {
            using (Structural())
            {
                marks.CheckUnmoved();
                WalkMarks(marks, ref op, ref pass);
            }
        }
        finally
        {
            EndMarks(marks, pass);
        }
    }

    internal void EnableMarked<T>(MarkedRows marks) where T : struct, IComponent
    {
        var op = new EnableOp<T> { Bit = ComponentType<T>.Bit, Tag = DisabledType<T>.Bit };
        bool pass = false;
        try
        {
            using (Structural())
            {
                marks.CheckUnmoved();
                if (ComponentType<T>.Unique)
                {
                    var index = UniqueIndex(op.Bit);
                    index.BeginBatch();
                    var claim = new ClaimKeptOp<T> { Index = Unsafe.As<IUniqueOf<T>>(index), Bit = op.Bit, Tag = op.Tag };
                    WalkMarks(marks, ref claim, ref pass);
                }

                WalkMarks(marks, ref op, ref pass);
            }
        }
        finally
        {
            EndMarks(marks, pass);
        }
    }

    internal void DestroyMarked(MarkedRows marks)
    {
        PrepareCascade();
        bool pass = false;
        try
        {
            using (Structural())
            {
                marks.CheckUnmoved();
                // A table whose every row is marked is freed at once (no row moves, one clear), as DestroyAll frees one, its
                // ids in row order; the others row by row. Tables in the order the pass marked them: the method's order. Where
                // entities link to others by a rule, every table goes row by row and what follows a row goes right after it, as
                // it does in the method: the ids are freed, and logged, in its order.
                bool links = HasRuleLinks();
                var op = new DestroyMarkedOp();
                for (int start = 0, end; start < marks.Count; start = end)
                {
                    var table = marks.Table(start);
                    int marked = BitOperations.PopCount(marks.Bits(start));
                    for (end = start + 1; end < marks.Count && ReferenceEquals(marks.Table(end), table); end++) marked += BitOperations.PopCount(marks.Bits(end));
                    if (!links && marked == table.Count && table.Count == table.AliveCount && !table.HasCleanup && Volatile.Read(ref PassDepth) == (pass ? 1 : 0))
                        FreeTable(table, ascending: true); // no other pass runs (the walk's own leaves this table's rows alone)
                    else WalkTable(marks, start, end, ref op, ref pass);
                }

                StorageVersion++;
            }
        }
        finally
        {
            EndMarks(marks, pass);
        }
    }

    /// <summary>Whether any entity links to another by a rule that a destroy applies (the rules prepared).</summary>
    private bool HasRuleLinks()
    {
        if (_childRule is { Policy: not TargetPolicy.Keep, HasLinks: true }) return true;
        for (int i = 0; i < _ruleCount; i++)
            if (_rules[i].HasLinks) return true;
        return false;
    }

    /// <summary><see cref="DestroyOp"/> for marked rows: the links to a row follow it before the next row goes.</summary>
    private struct DestroyMarkedOp : IRowOp
    {
        public readonly bool Words(World world, Archetype table) => false;

        public readonly bool ApplyWord(World world, Archetype table, int word, ulong rows) => false;

        public readonly void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            world.Destroy(ref world.MetaRef(entity.Index), entity);
            if (world._targetCount != 0) world.FollowLinks();
        }
    }

    /// <summary>
    /// Apply <paramref name="op"/> to the marked rows of <paramref name="marks"/>, inside the structural gate, in the
    /// order the pass marked them (its tables in query order, rows ascending): the order the method itself would have
    /// changed them in. A table without tombstones whose rows the op changes in place goes a word (64 rows) at a time.
    /// The others go row by row inside a pass (<paramref name="pass"/>, opened once, ended by <see cref="EndMarks"/>), so
    /// a row that moves away leaves a tombstone, as it would during the method's own pass: the rows land in their new
    /// tables in the method's order, and the tombstones close as that pass's would, which keeps every table's row order
    /// (the order later passes visit and emit in) the method's.
    /// </summary>
    private void WalkMarks<TOp>(MarkedRows marks, ref TOp op, ref bool pass) where TOp : struct, IRowOp
    {
        bool flipped = false;
        for (int start = 0, end; start < marks.Count; start = end)
        {
            var table = marks.Table(start);
            for (end = start + 1; end < marks.Count && ReferenceEquals(marks.Table(end), table); end++) { }
            flipped |= WalkTable(marks, start, end, ref op, ref pass);
        }

        if (flipped) StorageVersion++; // passes re-read presence bits; a walk that only wrote values moved nothing
    }

    /// <summary>
    /// The records <paramref name="start"/> to <paramref name="end"/> of <see cref="WalkMarks"/>: those of one table;
    /// whether a word op flipped a presence bit (<see cref="IRowOp.ApplyWord"/>).
    /// </summary>
    private bool WalkTable<TOp>(MarkedRows marks, int start, int end, ref TOp op, ref bool pass) where TOp : struct, IRowOp
    {
        var table = marks.Table(start);
        if (table.AliveCount == 0) return false;
        if (table.Count == table.AliveCount && op.Words(this, table))
        {
            bool flipped = false;
            for (int r = start; r < end; r++)
                if ((marks.Bits(r) & RowFilter.RowMask(marks.Word(r), table.Count)) is var rows and not 0)
                    flipped |= op.ApplyWord(this, table, marks.Word(r), rows);
            return flipped;
        }

        if (!pass)
        {
            Interlocked.Increment(ref PassDepth); // the gate is held: no pass starts or ends meanwhile
            pass = true;
        }

        for (int r = start; r < end; r++)
        {
            int w = marks.Word(r);
            for (ulong bits = marks.Bits(r); bits != 0; bits &= bits - 1)
            {
                int slot = (w << 6) + BitOperations.TrailingZeroCount(bits);
                if (slot >= table.Count) break; // past the rows of the table (bits ascend)
                var entity = Unsafe.Add(ref table.Slots.Ref0, slot); // slot < Count <= the rows' length (a row's op may move the slots: read again)
                if (entity.Index >= 0) op.Apply(this, table, slot, entity); // a tombstone: a row destroyed by a cascade
            }
        }

        return false; // each row's change bumped StorageVersion where it had to
    }

    /// <summary>
    /// <paramref name="job"/>'s changes to each marked row's entity, through the entity's own calls (each takes the gate),
    /// inside a pass: no row moves under the walk.
    /// </summary>
    internal void EachMarked<TJob>(MarkedRows marks, ref TJob job) where TJob : struct, IMarkedRow, allows ref struct
    {
        BeginPass();
        try
        {
            marks.CheckUnmoved();
            for (int r = 0; r < marks.Count; r++)
            {
                var table = marks.Table(r);
                for (ulong bits = marks.Bits(r); bits != 0; bits &= bits - 1)
                {
                    int slot = (marks.Word(r) << 6) + BitOperations.TrailingZeroCount(bits);
                    if (slot >= table.Count) break; // past the rows of the table (bits ascend)
                    var entity = Unsafe.Add(ref table.Slots.Ref0, slot); // slot < Count <= the rows' length (a change may move the slots: read again)
                    if (entity.Index >= 0) job.Execute(new Entity(this, entity));
                }
            }
        }
        finally
        {
            EndPass();
            marks.Return();
        }
    }

    /// <summary>
    /// After a walk, one a refused change ended too (a unique key taken, rows that moved): the pass it opened ended (its
    /// tombstones closed, outside the gate), the marks returned.
    /// </summary>
    private void EndMarks(MarkedRows marks, bool pass)
    {
        if (pass) EndPass();
        marks.Return();
    }

    // RemoveOp over marked rows: a row may hold T disabled (Remove drops it too), which only the row path handles.
    private struct RemoveMarkedOp : IRowOp
    {
        public RemoveOp Remove;

        public readonly bool Words(World world, Archetype table) => Remove.Words(world, table) && !table.HasDisabled;

        public bool ApplyWord(World world, Archetype table, int word, ulong rows) => Remove.ApplyWord(world, table, word, rows);

        public void Apply(World world, Archetype table, int slot, EntityId entity) => Remove.Apply(world, table, slot, entity);
    }

    // The claims of an enable of unique T over marked rows: the kept values of the rows that hold T disabled.
    private struct ClaimKeptOp<T> : IRowOp where T : struct, IComponent
    {
        public IUniqueOf<T> Index;
        public ushort Bit, Tag;

        public readonly bool Words(World world, Archetype table) => false;

        public readonly bool ApplyWord(World world, Archetype table, int word, ulong rows) => false;

        public readonly void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (table.ColumnIndex(Tag) is var tag and >= 0 && table.Has(tag, slot)) Index.ClaimBatch(entity.Index, in table.Ref<T>(Bit, slot));
        }
    }

    /// <summary>The tick column of the tracked component of <paramref name="column"/> in <paramref name="table"/>, or -1.</summary>
    private static int TicksOf(Archetype table, int column) =>
        table.Tracked && table.Info(column).Companion is var ticks and >= 0 ? table.ColumnIndex(ticks) : -1;

    private struct SetOp<T> : IRowOp where T : struct, IComponent
    {
        public T Value;
        public ushort Bit;

        // In place: the table has the column, no group moves the rows, no Disabled<T> tag goes with a new value.
        public readonly bool Words(World world, Archetype table) =>
            table.ColumnIndex(Bit) is var column and >= 0 && (!ComponentType<T>.Grouped || world.GroupTablesOf(Bit) == null) &&
            (!table.HasDisabled || table.DisablerColumn(column) < 0);

        public bool ApplyWord(World world, Archetype table, int word, ulong rows)
        {
            bool flipped = table.MarkPresentWord(table.ColumnIndex(Bit), word, rows);
            ref T row0 = ref table.Ref<T>(Bit, 0);
            if (rows == ulong.MaxValue && !ComponentType<T>.Watched)
                MemoryMarshal.CreateSpan(ref Unsafe.Add(ref row0, word << 6), 64).Fill(Value); // a whole word: one fill
            else
                for (ulong r = rows; r != 0; r &= r - 1)
                {
                    int slot = (word << 6) + BitOperations.TrailingZeroCount(r);
                    Unsafe.Add(ref row0, slot) = Value;
                    if (ComponentType<T>.Watched) world.Written(table.Slots[slot].Index, table.Slots[slot].Version, in Value);
                }

            table.StampWord<T>(word, rows, world.ChangeTick); // the word's summary once, not per row
            return flipped;
        }

        public void Apply(World world, Archetype table, int slot, EntityId entity) =>
            world.SetRow(ref world.MetaRef(entity.Index), entity.Index, entity.Version, in Value);
    }

    private struct RemoveOp : IRowOp
    {
        public ushort Bit;
        public int Count;

        // A retiring entity may be freed by losing a cleanup component: row by row.
        public readonly bool Words(World world, Archetype table) => !table.HasCleanup;

        public bool ApplyWord(World world, Archetype table, int word, ulong rows)
        {
            int column = table.ColumnIndex(Bit);
            rows = table.MarkAbsentWord(column, word, rows);
            Count += BitOperations.PopCount(rows);
            world.GoneWord(table, column, word, rows, Bit);
            return rows != 0;
        }

        public void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (!world.TakeBit(table, slot, Bit)) return;
            world.StorageVersion++; // passes re-read presence bits
            Count++;
            if (table.HasCleanup) world.Released(ref world.MetaRef(entity.Index));
        }
    }

    private struct DropDisabledOp : IRowOp
    {
        public ushort Bit;
        public int Count;

        public readonly bool Words(World world, Archetype table) => false;

        public readonly bool ApplyWord(World world, Archetype table, int word, ulong rows) => false;

        public void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (!world.TakeBit(table, slot, Bit)) return;
            world.StorageVersion++; // the kept value and the tag go: passes re-read presence bits
            Count++;
        }
    }

    private struct DisableOp : IRowOp
    {
        public ushort Bit, Tag;
        public int Count;

        // In place once the table has the tag's column (after the first disable, which moves the rows).
        public readonly bool Words(World world, Archetype table) => table.ColumnIndex(Tag) >= 0;

        public bool ApplyWord(World world, Archetype table, int word, ulong rows)
        {
            int column = table.ColumnIndex(Bit);
            rows = table.MarkAbsentWord(column, word, rows, keep: true);
            table.MarkPresentWord(table.ColumnIndex(Tag), word, rows);
            Count += BitOperations.PopCount(rows);
            world.GoneWord(table, column, word, rows, Bit);
            return rows != 0;
        }

        public void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (world.DisableBit(ref world.MetaRef(entity.Index), entity.Index, Bit, Tag)) Count++;
        }
    }

    private struct EnableOp<T> : IRowOp where T : struct, IComponent
    {
        public ushort Bit, Tag;
        public int Count;

        public readonly bool Words(World world, Archetype table) => !ComponentType<T>.Grouped || world.GroupTablesOf(Bit) == null;

        public bool ApplyWord(World world, Archetype table, int word, ulong rows)
        {
            rows = table.MarkAbsentWord(table.ColumnIndex(Tag), word, rows);
            table.MarkPresentWord(table.ColumnIndex(Bit), word, rows);
            Count += BitOperations.PopCount(rows);
            table.StampWord<T>(word, rows, world.ChangeTick); // the word's summary once, not per row
            if (!ComponentType<T>.Watched) return rows != 0;
            for (ulong r = rows; r != 0; r &= r - 1)
            {
                int slot = (word << 6) + BitOperations.TrailingZeroCount(r);
                world.Written(table.Slots[slot].Index, table.Slots[slot].Version, in table.Ref<T>(Bit, slot));
            }

            return rows != 0;
        }

        public void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (world.EnableRow<T>(ref world.MetaRef(entity.Index), entity.Index, entity.Version)) Count++;
        }
    }

    /// <summary>The claims of a bulk write (<see cref="ClaimBulk{T}"/>): changes no row.</summary>
    private struct ClaimOp<T> : IRowOp where T : struct, IComponent
    {
        public IUniqueOf<T> Index;
        public T Value;
        public ushort Bit;
        public bool Kept;

        public readonly bool Words(World world, Archetype table) => true;

        public readonly bool ApplyWord(World world, Archetype table, int word, ulong rows)
        {
            for (ulong r = rows; r != 0; r &= r - 1)
            {
                int slot = (word << 6) + BitOperations.TrailingZeroCount(r);
                Apply(world, table, slot, table.Slots[slot]);
            }

            return false; // claims only
        }

        public readonly void Apply(World world, Archetype table, int slot, EntityId entity)
        {
            if (Kept) Index.ClaimBatch(entity.Index, in table.Ref<T>(Bit, slot));
            else Index.ClaimBatch(entity.Index, in Value);
        }
    }

    /// <summary><see cref="Gone"/> for the rows of presence word <paramref name="word"/> set in <paramref name="rows"/>.</summary>
    private void GoneWord(Archetype table, int column, int word, ulong rows, ushort bit)
    {
        int ticks = TicksOf(table, column);
        if (ticks < 0 && IndexOf(bit) == null) return;
        for (ulong r = rows; r != 0; r &= r - 1) Gone(table, column, (word << 6) + BitOperations.TrailingZeroCount(r), bit);
    }
}
