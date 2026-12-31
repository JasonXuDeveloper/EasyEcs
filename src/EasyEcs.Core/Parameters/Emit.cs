using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using Nino.Core;

namespace EasyEcs;

/// <summary>
/// Records a <c>[ForEach]</c> pass appends to (Unity's <c>NativeStream</c>, a GPU's stream compaction), taken by value:
/// <c>static void Strike(in Attack attack, in Target target, Emit&lt;Hit&gt; hits) =&gt; hits.Add(new Hit(target.Id,
/// attack.Power));</c>. Each chunk of a parallel pass (or the whole pass on one thread) appends to its own list, with no
/// lock and no atomic per record; when the pass ends, the lists are appended to the world's
/// <see cref="Emitted{T}"/> singleton (added when missing) in chunk order, which is row order: the records come out in
/// the same order on every run and for any thread count, the order of the same method with <c>Parallel = false</c>.
/// <para>
/// A pass appends, it does not replace: several systems may emit <typeparamref name="T"/> in one update (melee and
/// spells both emit damage), each in its turn, and the system that applies the records clears them
/// (<c>world.GetSingleton&lt;Emitted&lt;Hit&gt;&gt;().Items.Clear()</c>), so nothing is applied twice. A method that
/// emits must not also take <see cref="Emitted{T}"/> (EECS070): a parallel pass's records reach it only when the pass
/// ends.
/// </para>
/// The system writes <see cref="Emitted{T}"/> (once per pass, as a <see cref="Reduce{T}"/> writes its singleton). The
/// chunks' lists come from the world's own pool, all of them as long as the longest a chunk needed, so steady passes
/// allocate nothing. Valid for the call it is passed to (a ref struct).
/// </summary>
/// <typeparam name="T">The record: plain data, such as the target and amount of a hit.</typeparam>
public readonly ref struct Emit<T> where T : struct
{
    private readonly ref DynamicBuffer<T> _items;
    private readonly bool _chunk; // a constant of the job, which the JIT folds once the method is inlined

    /// <summary>
    /// Appends to <paramref name="items"/>: a chunk's list (<paramref name="chunk"/>), which starts as the world's pool
    /// (<see cref="Emitted{T}.Chunks"/>), or the singleton's on one thread (<see cref="Emitted{T}.List"/>). Neither job
    /// holds a field for the difference: a third ref puts a job of one thread on the stack, its refs reloaded on every
    /// row. Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never), MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Emit(ref DynamicBuffer<T> items, bool chunk)
    {
        _items = ref items;
        _chunk = chunk;
    }

    /// <summary>Append <paramref name="record"/>. O(1) amortized; allocates only when this chunk's list grows past its largest size so far.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(in T record)
    {
        // The cold calls take what they need by value (the list or its ref, the record): neither this nor the record has its
        // address taken, so the row loop builds no copy of either on the stack.
        var store = _chunk ? _items.Store : _items.Store ?? Start(ref _items);
        int count = store.Count;
        var items = store.Items;
        if ((uint)count < (uint)items.Length)
        {
            items[count] = record;
            store.Count = count + 1;
        }
        else if (_chunk) Grow(ref _items, record);
        else Grow(store, record);
    }

    /// <summary>Append <paramref name="records"/>. O(records).</summary>
    public void AddRange(params ReadOnlySpan<T> records)
    {
        if (records.IsEmpty) return;
        var store = _items.Store ?? Start(ref _items);
        if (store.Count + records.Length > store.Items.Length) store = Room(ref _items, records.Length);
        records.CopyTo(store.Items.AsSpan(store.Count));
        store.Count += records.Length;
    }

    /// <summary>
    /// Append to <paramref name="list"/> the records of the lanes set in <paramref name="rows"/>, in lane order: the vector loop of a method that emits
    /// a record of <paramref name="fields"/> lanes (its fields, those of nested structs included, in memory order), a
    /// vector per lane, all of ints or all of longs (a field's bits). The caller tests that a lane is set. O(1).
    /// Returns false, nothing appended, when the list has no room for a vector of records: the caller appends them with
    /// <c>AddLast</c>, a call it writes where none of its vectors is needed after it (the JIT stores a vector that lives
    /// over a call to the frame every time it is computed, called or not). Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never), MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AddLanes<TLane>(ref DynamicBuffer<T> list, int fields, Vector512<TLane> f0, Vector512<TLane> f1, Vector512<TLane> f2, Vector512<TLane> f3,
        Vector512<TLane> rows) where TLane : unmanaged
    {
        if (!Fits<TLane>(fields) || list.Store is not { } store || store.Count + Vector512<TLane>.Count + RecordLanes.Slack > store.Items.Length) return false;
        int count = store.Count;
        store.Count = count + RecordLanes.Write(fields, f0, f1, f2, f3, rows, ref Lane<TLane>(ref MemoryMarshal.GetArrayDataReference(store.Items), count));
        return true;
    }

    /// <inheritdoc cref="AddLanes{TLane}(ref DynamicBuffer{T}, int, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, Vector512{TLane})"/>
    [EditorBrowsable(EditorBrowsableState.Never), MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AddLanes<TLane>(ref DynamicBuffer<T> list, int fields, Vector<TLane> f0, Vector<TLane> f1, Vector<TLane> f2, Vector<TLane> f3,
        Vector<TLane> rows) where TLane : unmanaged
    {
        if (!Fits<TLane>(fields) || list.Store is not { } store || store.Count + Vector<TLane>.Count + RecordLanes.Slack > store.Items.Length) return false;
        int count = store.Count;
        store.Count = count + RecordLanes.Write(fields, f0, f1, f2, f3, rows, ref Lane<TLane>(ref MemoryMarshal.GetArrayDataReference(store.Items), count));
        return true;
    }

    /// <summary>
    /// <c>AddLanes</c> for a list without room for a whole vector of records: they are written beside it and the selected
    /// ones appended, so it grows only when those do not fit. O(selected lanes). Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never), MethodImpl(MethodImplOptions.NoInlining)]
    public static void AddLast<TLane>(ref DynamicBuffer<T> list, int fields, Vector512<TLane> f0, Vector512<TLane> f1, Vector512<TLane> f2, Vector512<TLane> f3, Vector512<TLane> rows)
        where TLane : unmanaged
    {
        if (!Fits<TLane>(fields)) ThrowLayout();
        var records = default(Records);
        int count = RecordLanes.Write(fields, f0, f1, f2, f3, rows, ref Lane<TLane>(ref records[0], 0));
        new Emit<T>(ref list, false).AddRange(records[..count]);
    }

    /// <inheritdoc cref="AddLast{TLane}(ref DynamicBuffer{T}, int, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, Vector512{TLane}, Vector512{TLane})"/>
    [EditorBrowsable(EditorBrowsableState.Never), MethodImpl(MethodImplOptions.NoInlining)]
    public static void AddLast<TLane>(ref DynamicBuffer<T> list, int fields, Vector<TLane> f0, Vector<TLane> f1, Vector<TLane> f2, Vector<TLane> f3, Vector<TLane> rows)
        where TLane : unmanaged
    {
        if (!Fits<TLane>(fields)) ThrowLayout();
        var records = default(Records);
        int count = RecordLanes.Write(fields, f0, f1, f2, f3, rows, ref Lane<TLane>(ref records[0], 0));
        new Emit<T>(ref list, false).AddRange(records[..count]);
    }

    /// <summary>Record <paramref name="index"/> as its first lane.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref TLane Lane<TLane>(ref T records, int index) => ref Unsafe.As<T, TLane>(ref Unsafe.Add(ref records, index));

    /// <summary>Whether T is <paramref name="fields"/> lanes side by side: a constant once compiled.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Fits<TLane>(int fields) where TLane : unmanaged => Unsafe.SizeOf<T>() == fields * Unsafe.SizeOf<TLane>();

    // A vector's records: 16 lanes of 4 bytes, and RecordLanes.Slack.
    [InlineArray(16 + RecordLanes.Slack)]
    private struct Records
    {
        private T _record;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowLayout() => throw new ArgumentException($"{typeof(T).Name} is not laid out as the lanes it is emitted from");

    // On one thread the list is there from the start (Emitted<T>.List), unless the method itself took it away.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static BufferStore<T> Start(ref DynamicBuffer<T> items) => items.Store = BufferStore<T>.Rent();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Grow(ref DynamicBuffer<T> items, T record)
    {
        var store = Room(ref items, 1);
        store.Items[store.Count++] = record;
    }

    // The list of items with room for `more` records: a chunk's first record takes its list from the world's pool, which
    // stood in for it until then (no room: every first record comes here).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static BufferStore<T> Room(ref DynamicBuffer<T> items, int more)
    {
        var store = items.Store;
        if (store is EmitPool<T> pool) items.Store = store = pool.Take();
        if (store.Count + more > store.Items.Length) store.Grow(store.Count + more);
        return store;
    }

    // On one thread: the list by value, not the emitter's ref to it: with the ref the JIT orders the row loop's blocks another way, and
    // about a third of the processes ran it 1.5x slower (EmitBenchmark.EmitSerial at 100,000 rows, 20 processes twice: 1.06-1.08x on average).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Grow(BufferStore<T> store, T record)
    {
        store.Grow(store.Count + 1);
        store.Items[store.Count++] = record;
    }

    /// <summary>
    /// Hand the records of a chunk's list <paramref name="chunk"/> to <paramref name="into"/>, after those it holds:
    /// the list itself, not a copy of its records (a segment the singleton's list joins only when it is read as one span
    /// or written, <see cref="EmitStore{T}"/>). Called in chunk order when the pass ends, on the thread that started it.
    /// O(1). Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Join(SingletonRef<Emitted<T>> into, ref DynamicBuffer<T> chunk)
    {
        if (chunk.Store is not EmitStore<T> part) return; // the pool still: the chunk emitted nothing
        var pool = part.Pool;
        chunk.Store = pool; // the pass runs its next chunk on this copy of the job when it runs alone
        pool.Seen(part.Count);
        ref var items = ref into.Value.Items;
        if (items.Store == null) items.Store = part; // the singleton's first records: the chunk's list becomes its list
        else EmitStore<T>.Of(ref items, pool).Append(part);
    }
}

/// <summary>
/// The records the passes with an <see cref="Emit{T}"/> parameter appended, in row order of each pass and in the order
/// the passes ran: a singleton, added by the first pass that emits. The system that applies the records reads
/// <see cref="Items"/> (<c>foreach</c>, <c>AsReadOnlySpan</c>, <see cref="World.ParallelFor{T, TJob}(ref DynamicBuffer{T}, ref TJob, int)"/>) and clears it.
/// A parallel pass hands over its chunks' lists, not copies of their records: <c>Count</c>, <c>Clear</c>, a
/// <see cref="DrainAttribute"/> pass and <see cref="World.ParallelFor{T, TJob}(ref DynamicBuffer{T}, ref TJob, int)"/> take the records where they
/// are, and the first read as one span (<c>foreach</c>, <c>AsReadOnlySpan</c>, the indexer) or write joins them into one
/// list, O(records) once. Snapshots and saves copy the records like a buffer component's.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
public struct Emitted<T> : ISingletonComponent, IBuffer where T : struct
{
    // The only field, and DynamicBuffer<T>'s only field is its store: singleton boxes read the value as a BufferStore,
    // so snapshots and saves copy the elements, not the list (EECS012's concern).
#pragma warning disable EECS012
    /// <summary>The records: read them, then <c>Clear()</c> them (a <see cref="DynamicBuffer{T}"/>'s members).</summary>
    public DynamicBuffer<T> Items;
#pragma warning restore EECS012

    /// <summary>
    /// <paramref name="world"/>'s <see cref="Emitted{T}"/>, added when missing: the target a parallel pass's chunks are
    /// joined into. Owner thread (or before the parallel stage). Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static SingletonRef<Emitted<T>> Joined(World world)
    {
        world.GetOrAddSingleton<Emitted<T>>();
        return world.SingletonRef<Emitted<T>>();
    }

    /// <summary>
    /// What a parallel pass's chunks start from: <paramref name="world"/>'s pool of lists standing in for the chunk's own,
    /// which its first record takes from it (a chunk that emits nothing takes none). Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
#pragma warning disable EECS012 // not a buffer's list: what a chunk's own buffer starts from
    public static DynamicBuffer<T> Chunks(World world) => new() { Store = EmitPool<T>.Of(world) };
#pragma warning restore EECS012

    /// <summary>
    /// The list a pass on one thread appends to: the singleton's own, one of the world's pool when it holds none. Owner
    /// thread (or before the parallel stage). Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static ref DynamicBuffer<T> List(World world)
    {
        ref var items = ref Joined(world).Value.Items;
        items.Store ??= EmitPool<T>.Of(world).Take();
        return ref items;
    }

    /// <summary>
    /// Runs <paramref name="job"/> on each record of <paramref name="world"/>'s <see cref="Emitted{T}"/> (none when it has
    /// no such singleton), in the order they were emitted, then clears them: a <see cref="DrainAttribute"/>
    /// method's pass. The records walked are those present when it starts: one the job adds is cleared unhandled. A job
    /// that throws leaves every record in place. O(records), no allocation. Owner thread. Generated code calls this.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Drain<TJob>(World world, ref TJob job) where TJob : IDrain<T>, allows ref struct
    {
        if (!world.HasSingleton<Emitted<T>>()) return;
        ref var items = ref world.GetSingleton<Emitted<T>>().Items; // a box of its own: the ref outlives other singletons' adds
        if (items.Store is not { } store) return;
        // A local copy: the JIT keeps its refs in registers instead of reloading them through 'job' for every record.
        var local = job;
        // The records side by side in runs: the list's own, then those of the chunks' lists parallel passes handed it,
        // walked where they are. Each run is found again from the records walked, so a job that makes the list join its
        // runs or grow (a write of Emitted<T>) leaves the walk on the same records: a list that grows is a new array.
        int total = store.Count;
        for (int done = 0; done < total;)
        {
            var records = store.Run(done, total);
            if (records.IsEmpty) break; // the job removed records
            for (int i = 0; i < records.Length; i++) local.Execute(in records[i]);
            done += records.Length;
        }

        job = local; // what the job keeps (the records of its Emit<T> parameters) goes back to the pass
        items.Clear();
    }

    private static readonly IBuffer Buffer = default(DynamicBuffer<T>);

    readonly bool IBuffer.Relational => false;

    readonly int IBuffer.RowSize => Buffer.RowSize;

    readonly int IBuffer.Layout => Buffer.Layout;

    readonly void IBuffer.Write(ref Writer writer, BufferStore store) => Buffer.Write(ref writer, store);

    readonly BufferStore IBuffer.Read(ref Reader reader, BufferStore reuse) => Buffer.Read(ref reader, reuse);

    readonly int IBuffer.ReservePool(int buffers, int reserved) => Buffer.ReservePool(buffers, reserved);

    readonly void IBuffer.ReleaseReserve(int lists) => Buffer.ReleaseReserve(lists);

    readonly void IBuffer.Remap(ref BufferStore store, IdMap map) => Buffer.Remap(ref store, map);
}

/// <summary>
/// The job of a <see cref="DrainAttribute"/> method, which the generator writes: the method called on one
/// record with the values its pass resolved (singletons, lookups). Run by <see cref="Emitted{T}.Drain{TJob}"/>.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
public interface IDrain<T> where T : struct
{
    /// <summary>Handle <paramref name="record"/>.</summary>
    void Execute(in T record);
}

/// <summary>
/// The list of an <see cref="Emitted{T}"/> singleton, or of a chunk of a pass emitting <typeparamref name="T"/>
/// (<see cref="EmitPool{T}"/>), which becomes the singleton's when it holds none. A parallel pass hands it each chunk's
/// list in chunk order (<see cref="Append"/>) instead of copying their records in (MPI's gather without the copy, a
/// rope's segments): its records are then its own (<c>Items[0, head)</c>) followed by those of its segments in order,
/// <see cref="BufferStore{T}.Count"/> counts them all, and <see cref="BufferStore.Shares"/> reads
/// <see cref="BufferStore.Segmented"/>. Count, Clear (the segments back to the pool), a [Drain] pass and
/// <see cref="World.ParallelFor{T, TJob}(ref DynamicBuffer{T}, ref TJob, int)"/> take the records where they are (<see cref="BufferStore{T}.Run"/>); a read
/// as one span, a write, a pass resolving the singleton (<see cref="World.SingletonRef{T}"/>, which an emitting pass on
/// one thread does too), a capture and a save join them first (<see cref="Settle"/>), once: O(records), the copy the
/// pass no longer makes. The list keeps the largest size the joined records needed; the segments, those their chunks needed.
/// </summary>
internal sealed class EmitStore<T>(int capacity, EmitPool<T> pool) : BufferStore<T>(capacity)
{
    /// <summary>
    /// The pool the list goes back to: the one of the world whose pass made it, wherever the list is then (a singleton's
    /// value set in another world).
    /// </summary>
    public readonly EmitPool<T> Pool = pool;

    // Past this many segments an append joins them first: a list nobody reads or clears holds a bounded number of
    // segments (its records grow as a list's would), and a read walks at most this many.
    private const int MaxSegments = 64;

    private EmitStore<T>[] _segments = [];
    private int _segmentCount;
    private int _head;     // the records in Items while Segmented; Count counts the segments' too
    private SpinGate _gate; // a join reached from several threads at once (a hand-written parallel job reading the records)

    /// <summary>
    /// The list of <paramref name="items"/> (an <see cref="Emitted{T}"/>'s, which has one), as one that takes segments:
    /// a list the singleton got elsewhere (a write, a load, a restore) trades its array for one of
    /// <paramref name="pool"/>'s (no copy), once. Owner thread.
    /// </summary>
    public static EmitStore<T> Of(ref DynamicBuffer<T> items, EmitPool<T> pool)
    {
        if (items.Store is EmitStore<T> store) return store;
        return Adopt(ref items, pool);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static EmitStore<T> Adopt(ref DynamicBuffer<T> items, EmitPool<T> pool)
    {
        var plain = items.Store;
        if (plain.Shares != 0) plain = plain.Unshare(); // a singleton's list is its own; never wrong to make sure
        var store = pool.Take();
        (store.Items, plain.Items) = (plain.Items, store.Items);
        (store.Count, plain.Count) = (plain.Count, 0);
        items.Store = store;
        plain.Recycle();
        return store;
    }

    /// <summary>
    /// Hold the records of <paramref name="segment"/> (a chunk's list) after the ones held: the list itself, given
    /// back to the pool when the records are joined or cleared. O(1) (an empty one goes straight back). Owner thread.
    /// </summary>
    public void Append(EmitStore<T> segment)
    {
        if (segment.Count == 0)
        {
            segment.Recycle();
            return;
        }

        if (Shares != Segmented)
        {
            _head = Count;
            Shares = Segmented;
        }

        if (_segmentCount == _segments.Length) Room();

        _segments[_segmentCount++] = segment;
        Count += segment.Count;
    }

    // No room for a segment: a larger array (warm-up), or past MaxSegments the records joined first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Room()
    {
        if (_segments.Length < MaxSegments)
        {
            Array.Resize(ref _segments, Math.Max(16, _segments.Length * 2));
            return;
        }

        Settle();
        _head = Count;
        Shares = Segmented;
    }

    /// <summary>The records from <paramref name="start"/> on that lie side by side in one segment, up to <paramref name="end"/>.</summary>
    public Span<T> SegmentRun(int start, int end)
    {
        int first = _head; // the index of the segment's first record
        if (start < first) return Items.AsSpan(start, Math.Min(first, end) - start);
        for (int i = 0; i < _segmentCount; i++)
        {
            var segment = _segments[i];
            int next = first + segment.Count;
            if (start < next) return segment.Items.AsSpan(start - first, Math.Min(next, end) - start);
            first = next;
        }

        return default;
    }

    /// <summary>
    /// Copy the segments' records after the list's own and give the segments back to the pool: the records side by side
    /// in <c>Items</c>, the list no longer <see cref="BufferStore.Segmented"/>. O(records); allocates only when the list
    /// grows past its largest size. Under a gate: two threads reading the records at once join them once.
    /// </summary>
    public override void Settle()
    {
        using (new SpinScope(ref _gate))
        {
            if (Shares != Segmented) return;
            int count = Count;
            if (Items.Length < count)
            {
                var grown = new T[Math.Max(count, Items.Length * 2)];
                Array.Copy(Items, grown, _head);
                Items = grown;
            }

            int at = _head;
            for (int i = 0; i < _segmentCount; i++)
            {
                var segment = _segments[i];
                _segments[i] = null;
                segment.Items.AsSpan(0, segment.Count).CopyTo(Items.AsSpan(at));
                at += segment.Count;
                segment.Recycle();
            }

            _segmentCount = 0;
            Volatile.Write(ref Shares, 0); // after the records: a thread that sees 0 reads them in place
        }
    }

    /// <summary>Remove the records: the segments back to the pool, uncopied; the list keeps its capacity.</summary>
    public override void Empty()
    {
        if (Shares == Segmented)
        {
            for (int i = 0; i < _segmentCount; i++)
            {
                _segments[i].Recycle();
                _segments[i] = null;
            }

            _segmentCount = 0;
            Count = _head;
            Shares = 0;
        }

        base.Empty();
    }

    public override void Recycle()
    {
        Empty();
        if (Shares != 0) Release(); // shared by a row that copied it by hand (EECS012): the other holder keeps it
        else Pool.Return(this);
    }

    public override bool CopyFrom(BufferStore source)
    {
        if (Shares == Segmented) Empty(); // the records it copies replace these
        return base.CopyFrom(source);
    }

    public override BufferStore Share()
    {
        Settle();
        return base.Share();
    }

    public override BufferStore Copy()
    {
        Settle();
        return base.Copy();
    }
}

/// <summary>
/// One world's lists for the chunks of passes emitting <typeparamref name="T"/>: taken by a chunk's first record (on any
/// thread), given back when the records it holds as a segment of an <see cref="Emitted{T}"/> are joined or cleared (on
/// the owner thread). Until that first record the pool itself is the store of the chunk's buffer: a list with no room, so
/// the emitter's row loop has one test for both.
/// <para>
/// Which list a chunk gets is up to the threads, so every list is kept as long as the longest chunk so far needed
/// (<see cref="Seen"/>): otherwise a long chunk now and then meets a list that never served one, and grows it. And the
/// lists are a world's own: passes of worlds on several threads overlap differently on every tick, so a pool they share
/// learns how many lists they hold at once only by chance. A world's own needs settle with its busiest tick. Bounded: as many lists as
/// the world held at once, each of the longest chunk's length; it goes with the world. One lock per list taken or given
/// back, once per chunk of at least 1,024 rows.
/// </para>
/// </summary>
internal sealed class EmitPool<T>() : BufferStore<T>(0), IPassPool
{
    /// <summary>The room of a list before any chunk filled one.</summary>
    public const int Least = 16;

    private SpinGate _gate; // chunks on several threads rent and return at once (D128)
    private EmitStore<T>[] _free = [];
    private int _count;
    private int _length = Least; // the room of every list: the longest chunk's records, rounded up to a power of two

    /// <summary><paramref name="world"/>'s pool, made by the first pass that emits <typeparamref name="T"/> there.</summary>
    public static EmitPool<T> Of(World world) =>
        world.PassState(PassStates<EmitPool<T>>.Id) as EmitPool<T> ?? world.KeepPassState(PassStates<EmitPool<T>>.Id, new EmitPool<T>());

    // Nothing is allocated while the gate is held by a chunk: a collection that allocation set off would keep every other
    // chunk of the pass spinning on the gate. A cold pool's list and a full pool's larger array are made outside it.
    public EmitStore<T> Take()
    {
        using (new SpinScope(ref _gate))
        {
            if (_count != 0)
            {
                var store = _free[--_count];
                _free[_count] = null;
                return store;
            }
        }

        return new EmitStore<T>(_length, this); // warm-up only: the pool holds as many lists as were held at once
    }

    /// <summary>
    /// A chunk emitted <paramref name="records"/>: when none did as many before, every free list gets that room now, and those
    /// in use when they come back. The thread that started the pass, once its chunks ended.
    /// </summary>
    public void Seen(int records)
    {
        if (records > _length) Lengthen(records);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Lengthen(int records)
    {
        using (new SpinScope(ref _gate)) // no chunk of a pass waits: this one's are done
        {
            _length = (int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)records), (uint)Array.MaxLength);
            for (int i = 0; i < _count; i++) Fit(_free[i]);
        }
    }

    private void Fit(EmitStore<T> store)
    {
        if (store.Items.Length < _length) store.Items = new T[_length]; // an empty list: nothing to copy
    }

    /// <summary>Let the free lists go, and their length (<see cref="World.TrimExcess"/>): the next passes make them again.</summary>
    public void Trim()
    {
        using (new SpinScope(ref _gate))
        {
            _free = [];
            _count = 0;
            _length = Least;
        }
    }

    /// <summary>Take back <paramref name="store"/>, emptied (<see cref="EmitStore{T}.Recycle"/>).</summary>
    public void Return(EmitStore<T> store)
    {
        Fit(store);
        EmitStore<T>[] larger = null;
        while (true)
        {
            using (new SpinScope(ref _gate))
            {
                if (larger != null && larger.Length > _free.Length) // another thread may have grown it meanwhile
                {
                    Array.Copy(_free, larger, _count);
                    _free = larger;
                }

                if (_count < _free.Length)
                {
                    _free[_count++] = store;
                    return;
                }

                larger = null;
            }

            larger = new EmitStore<T>[Math.Max(8, _free.Length * 2)]; // warm-up only, outside the gate
        }
    }
}
