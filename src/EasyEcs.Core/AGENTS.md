# EasyEcs.Core: file map

> Read when: reading or changing anything in `src/EasyEcs.Core` (entities, tables, queries, systems, the parallel runner, indexes, saves).

net10.0 library, namespace `EasyEcs`: the hand-written shared core (arity families are generated, see
`src/EasyEcs.Generator/AGENTS.md`). The rules of the root AGENTS.md apply; `audit-core` audits this directory.

When you add, rename or delete a file here, update its line (`verify` checks every file is listed).

The files sit in folders by concern, named as the guide pages name them (`Grids/`, `Lookups/`, `OrderedTables/`, ...);
every file keeps the namespace `EasyEcs` (`EasyEcs.Core.csproj.DotSettings` turns Rider's folder-vs-namespace hint off).
A file another project reaches by path would stay at the root; none here does.

## Root

```
World.cs             entity lifecycle (create/destroy, id recycling, lookup, enumeration, Instantiate of a
                     Prefab, with given components too, and Entity.Clone: one row copy, CloneRow; Reserve and
                     ReserveBuffers of a prefab: its tables, and the pools of the buffer lists its instances take);
                     TakeCollected / ReturnCollected: ForEachCollected's id arrays past 64, one per nesting level
WorldOptions.cs      configuration (ParallelSystems, MaxDegreeOfParallelism, MeasureSystems, DestroyLogCapacity,
                     capacities)
build/EasyEcs.props  packed as build/EasyEcs.props: adds EasyEcs.Generated to InterceptorsNamespaces (lambda
                     passes, tile loads); the repository's Directory.Build.props imports it
build/EasyEcs.targets packed as build/EasyEcs.targets: a Native AOT publish links mimalloc statically (DirectPInvoke,
                     the runtime's library under build/native/<rid>/; EasyEcsStaticMimalloc=false keeps the shared
                     one beside the executable); a WebAssembly app's native build (Mono AOT, WasmBuildNative) compiles
                     mimalloc's sources (build/native/mimalloc/ of the package) through build/mimalloc.c
                     (NativeFileReference; EasyEcsWasmMimalloc=false keeps the pinned heap); the repository's
                     Directory.Build.targets imports it with artifacts/native/
build/mimalloc.c     packed as build/mimalloc.c: the file emcc compiles mimalloc's sources through (#include "static.c");
                     its name is the module the "mimalloc" LibraryImports resolve to
```

## Components/

```
Components/Contracts.cs         IComponent, ITracked, ISingletonComponent, INoStructuralChanges and the other markers
Components/Declarations.cs      attributes whose code the generators write: [Sum]/[Product]/[Min]/[Max]/[All]/[Any]
                                (a reduction; on the struct, for its fields without one), [MinBy]/[MaxBy] (a reduction keeping
                                the row with the lowest / highest key, MINLOC), [Accumulate] (a total: each pass
                                combined into the world's value), [LookupKey]/[UniqueKey]/[Group] (an index key, a group;
                                UniqueKey.SlotsPerAxis: a direct-mapped window), [Tile] (a tile's shape, ITile and its
                                inferred Beside), and world setup:
                                [GroupBy] (on the member: a group every world splits by), [OrderBy] (the order of the
                                tables, overriding an inferred one), [WhenTargetDestroyed], [NotSaved]
Components/World.Defaults.cs    TypeDefaults: the setup a type declares ([GroupBy], [WhenTargetDestroyed]), applied by
                                every world from its first table holding the type (rules pending until a destroy or
                                the index needs them); what a world set up itself is never overridden
Components/World.Singletons.cs  per-world singletons (ref returns)
Components/Cleanup.cs           ICleanupComponent + Retired tag (entities kept alive until their cleanup components go)
Components/Disabled.cs          Disabled<T> tag (the value kept, the component hidden from queries); its bit is a
                                non-generic DisabledTag per component (ComponentInfo.DisablerOf)
Components/DynamicBuffer.cs     DynamicBuffer<T> (a list per entity as a tracked component; writes are ref-this extensions)
                                and its BufferStore: shared by prefab instances, clones and snapshots until written
                                (copy-on-write, Shares; a prefab's uncounted; an Emitted<T>'s in segments: Segmented,
                                joined by Settle before a read as one span or a write)
Components/TypeIndex.cs         dense per-type index families (ComponentType bit, SingletonType slot, SystemGroup
                                index, ComponentSignature of multi-component calls) + SingletonBox; a tracked
                                component's TicksBit: its hidden RowTick column (Queries/Query.cs), non-generic so Native
                                AOT sees no generic recursion (IL3054)
Components/ComponentInfo.cs     per-type column operations (size, managed, create/grow/copy/clone/clear) indexed by bit;
                                Pair links a tracked component with its change-tick column
```

## Diagnostics/

```
Diagnostics/EntityDebugView.cs      what a debugger shows for an entity (Entity.Describe)
Diagnostics/SystemStats.cs          per-system run counts, times, allocated bytes and visited entities
                                    (WorldOptions.MeasureSystems)
Diagnostics/ScheduleInfo.cs         what World.DescribeSchedule returns (groups, stages, systems, waits, registration-only
                                    pairs) and its ToString / ToMermaid
Diagnostics/World.Introspection.cs  world.DescribeTables() (tables, columns, sizes), Entity.Describe() for tools and debuggers,
                                    world.DescribeSchedule()
```

## Entities/

```
Entities/Entity.cs            the entity handle (id, version, world): Has/Get/Read/TryGet/GetOrAdd/SetIfChanged/
                              Disable/Enable/Clone/Destroy; Record (the one liveness check) and Find (the one access)
Entities/EntityId.cs          index + incarnation (8 bytes, unmanaged): how data refers to an entity
Entities/EntityMeta.cs        16-byte per-entity record (table id, version, slot), plain data on a native block
Entities/World.DestroyLog.cs  WorldOptions.DestroyLogCapacity: the ring of (EntityId, tick) records of freed ids,
                              DestroyedSince / DestroyLogOldestTick
Entities/Prefab.cs            a recipe of component values outside any world (one row of a private world)
```

## Grids/

```
Grids/Tile.cs               grid tiles: ITileShape / ITile<TKey> (a shape, halo, neighborhood, boundary and a key),
                            Ground<TTile> (a 2D tile of a 3D grid's key), Tile<TCell, TTile> (a [ForEach] parameter:
                            up to 26 neighbors found by generated code, TileNeighbors; TileCells.SizePool: the pool of a
                            tile's cell buffers sized from its shape when the assembly loads), ExchangeHalo (ExchangeLayer: one
                            layer and its ring, no layers around it, for a Layer's pass) into the thread's
                            TileFrame (a texture padded with the halo, a row mask per layer, the state of the tile it
                            steps), Rows (TZCNT walk; FirstLayer / LastLayer / LayerOf / RowsOf: the same walk as plain loops for generated code), At / the indexer, Write (a stepped tile's row; JacobiNext: its checks once per tile for generated code), Sweep / ColdStart (a [GaussSeidel]
                            step's sweep count, its cells started from a value: TileFrame.ColdStart), TileCursor.Load128 / 256 / 512,
                            TileCursor.Columns (TileColumns and its Cursor: a row's columns, loads at constant
                            offsets of the column and Store into the row the step writes, checked once for the walk),
                            ChangedEdges / Facing (sleeping tiles written by hand); Plane (a 2D cell pass's halo read
                            in place, out of line as the exchange) and TileLayout.Any (its row masks without a copy)
Grids/TilePlane.cs          TilePlane<TCell, TTile> (the tile's buffer and its eight neighbors' for a cell pass reading
                            its halo in place: Row along z, RowBeside along x, Mask; Fits, the shapes it takes) and
                            PlaneLoads (a row's vector at i + dx: one load inside the row, else a shift in registers
                            against the neighbor's edge vector: PALIGNR / EXT, VPERM2I128 + VPALIGNR, VALIGND, a pair
                            through memory elsewhere); generated code only
Grids/Cell.cs               Cell<TCell, TTile>: one cell of a tile with its neighbors at constant offsets, the
                            parameter of a [ForEach] method computing one cell into its out parameter (the shader
                            form, written by the generator: SystemGenerator.Cells.cs); Offset / Width / Blank (a cell
                            of a texture of zeros: what a skipped row gets) for generated code; ITileLayers (From / To:
                            a component a cell method takes to bound its pass to those layers)
Grids/Layer.cs              Layer<TCell, TTile, TLayer> (the cell of layer TLayer.Index of a tall tile under a ground
                            cell: Value, the indexer at dx / dz within the halo; Offset / Check / Index / Blank for
                            generated code) and ILayer (a layer named by a type, static Index); its pass exchanges that
                            layer alone (Tile.ExchangeLayer)
Grids/TileSteps.cs          a stepping tile's pass (ref Tile, TileSteps<TCell, TTile, TGrid, TKey, TColors>, one per
                            world and method): the second buffer of a Jacobi step swapped in after the pass, the rows
                            it skipped zeroed; [GaussSeidel]'s sweeps in place, color by color (ITileColors,
                            TileColoring); sleeping tiles, woken by the edges that changed, by others' writes of the
                            cells (and of what else the method reads), by tiles that left the grid (stepped here or only read), queued by color so
                            a sleeping pass walks only them (StepWoken over the generated job's ITileStep.Step)
Grids/TileNeighborCache.cs  the neighbors a pass taking a tile by value found for each tile (TileNeighborCache<TTile,
                            TGrid, TKey, TJob>, one per world and method), kept until a tile joins, leaves or moves
                            (the index's Membership): no search per pass; the halo is still pulled every pass (D73);
                            World.TileState (the tests' view of it)
```

## Indexes/

```
Indexes/IndexPrefetch.cs  ValueIndex's probe prefetches (generated [ForEach] jobs finding by a key a row holds:
                          LookupExtensions.Probes / PrefetchKey): the stages by representation (a direct slot; a
                          relation's slot, then its ids; a hashed key's bucket, entry, then its ids), the gate (the
                          index's memory past the last-level cache, in parallel too); HashSlots: a
                          Dictionary's buckets and entries (UnsafeAccessor, reflection once per resize)
Indexes/World.Indexes.cs  world.Index<T, TKey>() (one ValueIndex per indexed component type) and its hooks
Indexes/ValueIndex.cs     IIndexed<TKey> + ValueIndex: key -> one id array per key (IndexHead), built by the first
                          lookup, kept by Set / CreateEntities / GetOrAdd / Remove / Destroy
Indexes/UniqueIndex.cs    IUniqueIndexed<TKey> (one entity per key, an eager index that every write claims keys in
                          before it changes anything) and index.Get / TryGet
Indexes/OrderedIndex.cs   sorted walks and ranges of a value index with a comparable key
Indexes/TupleKeys.cs      a value index's lists by key (HeadMap): a tuple of integers of one size keyed by its bytes
                          (BytesKey: the product's halves folded, compared as bytes, the dictionary's own key), any
                          other key as it is
```

## Lookups/

```
Lookups/Lookup.cs       Lookup<T> + LookupExtensions: read-only lookups of any entity (and index keys) from a
                        [ForEach] method, parallel ones included; the system reads T, so no writer shares its stage;
                        MayHold / Holds: whether a caller's ref lies in a T (by the columns' address range, then a
                        search of the tables the pass's rows pay for)
Lookups/LookupLanes.cs  the reads of other entities in generated vector loops (D131): Lookup<T>.Resolve gathers the
                        lanes' records (AVX2) into a presence mask and the one table their entities live in (false:
                        the vector's rows run the method), Gather the fields from that table's column;
                        PrefetchRecord / PrefetchRow (Lookup<T>.Prefetch / PrefetchRow: the two stages of a
                        prefetched chase; borrowed-ideas.md item 1), PrefetchAhead (a vector loop's
                        prefetches of the rows ahead), Prefetches (the gate a generated pass or vector loop reads once per pass:
                        the records and rows past its form's cache, CacheSizes), PrefetchesIds (the gate of the core's
                        loops over lists of ids: DestroyEntities, SaveEntities)
Lookups/ChaseSpread.cs  how far apart the entities a run of rows chases lie, from 16 of its ids: a chase prefetches only when
                        they span more than its form's cache (many rows chasing few entities do not)
Lookups/ChaseGate.cs    a generated job's field: when a run samples (ChaseSpread), and the answer kept for the next 4,096 rows
Lookups/EntityWalk.cs   the walk over a list of handles behind world.Prefetch<T1..Tn> (D188; the wrappers are ArityGenerator's
                        PrefetchedEntities.g.cs): the gate, one comparison a handle without
                        prefetching, else the record 16 ahead and the entity 8 ahead whose rows the wrapper prefetches
Lookups/EntityList.cs   EntityList, a list of entities that keeps each one's table and row (D195): per 64 entities the world's count
                        of vacated rows (World.Vacated) they were checked at, and the one table that holds them all, if one does
                        (Archetype.LastVacated then says whether a row of it went); else the block's entities are tested
                        against those that left a row since (FindVacated, 16 blocks at once), or, when the log does not
                        tell, each place against the ids its table holds (Check); Enumerator, its foreach; BeginPass / Settle,
                        what a pass over it starts with (the prefetching walks and the passes per arity are ArityGenerator's
                        EntityListWalks.g.cs and EntityListPasses.g.cs)
Lookups/VacatedRows.cs  the entities that left their row since a count, for the lists of a world: the log (World.VacatedLog, from the
                        first walk of a list that finds rows vacated since the one before: World.LogVacated writes it, a change of a
                        whole table sets World.Unlogged) and
                        the bit per entity id built from it once enough places ask (Between; one thread builds, others check in full)
Lookups/ListedEntity.cs an EntityList walk's element: Get / Read / TryGetRef / Has / TryGet go to the kept row or, once a row of the
                        world moved, through the entity (its generated members are ComponentGenerator's)
Lookups/Prefetching.cs  the one software prefetch (Line): x86 PREFETCHT0, ARM64 with SVE a PRFB of one element
                        (the experimental SVE API, SYSLIB5003 suppressed at that call), nothing elsewhere (IsSupported)
Lookups/CacheSizes.cs   the last-level cache and one core's L2, read once per process from the OS as the GC does
                        (Windows GetLogicalProcessorInformationEx, Linux sysfs then sysconf, macOS sysctl), where a
                        prefetch exists (Prefetching.IsSupported); 0 is unknown, which never prefetches. A gate per
                        form: index probes and vector loops' chases past the last level; the row form's chases
                        (parallel, fused walks and buffers too) and DestroyEntities' id list past the L2
                        (L2OrLastLevel); the last level also where a non-temporal store exists (StreamingStores)
```

## OrderedTables/

```
OrderedTables/RowOrder.cs     ordered tables: IRowOrder<T> (a key and a box point, static members; written by the
                              generator), RowKeys (Hilbert codes of two or three axes and Morton codes by a cell, key bits), Hilbert3 (the tables of the 3D curve), IOrderKey<TKey> + DeclaredOrder
                              ([OrderBy]'s part), RowOrder (Archetype.Order: the LSD radix sort of (key, row), the boxes
                              per cluster (8 rows with 256-bit vectors, 4 on ARM64, or the size a request asks), widened
                              where a row moves in, reset by a restore; Disturbed: a sort sooner than the cadence once
                              the rows out of place cost the pair passes more than it, SortCost)
OrderedTables/RowClusters.cs  RowClusters: the read path of one ordered table (clusters, boxes per axis, columns, ids,
                              Pairs: the cluster pairs within a cutoff, a sweep over scratch kept per thread) and ClusterPair
OrderedTables/Pairs.cs        [Neighbor] (a pair method's other entity) and the pass of a pair method: IPairJob (the
                              generated job: the cutoff, per row or one, and its run over a table against another),
                              PairRun (one table against one: clusters of Vector<float>.Count rows, their lane masks,
                              the CSR row ranges of the neighbors' clusters, a range of them per chunk), World.ForPairs
                              and ForPairsParallel (chunks of whole words of clusters on the chunk runner, the lists
                              drawn first on the calling thread; a job that Merges keeps each chunk's copy, combined in
                              chunk order; PairState.Next walks the pairs of tables) (the order requested once,
                              then PairState: cluster boxes drawn every pass and checked against the kept ones widened
                              by an adaptive margin (grown when a share of the boxes left at once, not for a lone
                              jump), the boxes that meet found again when one left: a grid over the two axes the boxes
                              spread the most along (Grid: each side's boxes by cell, CellBoxes; boxes wider than four
                              cells apart), a sweep along one (Sweep, SweepAxis); the lists of clusters by two counting
                              sorts; a filter passing few rows draws only the clusters holding one (PairList.Partial):
                              its table's other boxes are not checked nor its other rows' cutoffs read (Few; a cluster
                              that left its box or whose reach grew kept again alone, Clusters.KeepOne / Rekeys), the
                              other table's grid kept while its boxes are (NeighborGrid, GridOf), a cluster that gains a
                              passing row added to the list without a draw (Extend, AddRanges; a list's ranges a (start,
                              end) per cluster), drawn again when another gains one where it cannot (Covers); what a pass pays past its least since the sort for the rows that came and went
                              (Disturbed), which the next update weighs against a sort (RowOrder.Disturbed);
                              lists of each row's neighbors, Verlet's, where they cost less than the ranges for the
                              method's width: PairRun.Listed / Near, kept while the rows moved less than the margin;
                              a job writing both sides, IPairJob.Symmetric: each pair of tables once, a table against
                              itself by half, PairList.Half; one pair at a time, in parallel through OrderedTables/PairHalves.cs)
OrderedTables/PairHalves.cs   the parallel pass of a job writing both sides (World.ForPairHalves): each table's clusters
                              cut into chunks of PairHalves.ChunkRows rows (never by the threads: one result on any
                              number of threads), colored greedily at distance two over the clusters they write, the
                              colors run one after another with a barrier, a color's chunks in parallel (PairHalves<TJob>);
                              PairSchedule keeps the colors per draw of the list; each phase index runs as a work of
                              its own (Runs, PhaseRuns: the runner's choice of helpers timed per phase, phases differing in
                              size); fewer than Least chunks: the serial pass
OrderedTables/World.Order.cs  OrderRows<T, TOrder> (the request generated setup makes), the cadence (SortDue from
                              World.Run), SortRows<T>, Clusters<T> (OrderedTables)
```

## Parallel/

```
Parallel/SpinGate.cs        SpinGate + SpinScope: the CAS lock (spin, then yield, never block) of the few instructions
                            several threads of parallel work enter at once (the helpers' queue, EmitPool, the buffer
                            pool, the shared structural gate); a Lock allocates its wait event when first waited on (D128)
Parallel/World.Parallel.cs  allocation-free runner (the caller + the helper threads of Parallel/Workers.cs, adaptive waking)
                            for system stages and the row chunks of parallel [ForEach]; Parallel/World.For.cs: ParallelFor
                            (IForRange over a range, IForSpan<T> over a buffer's elements) on the same runner
Parallel/Workers.cs         the fixed helper threads of every world's parallel work (one set per process, FIFO queue,
                            spin then park; ThreadSetup warms per-thread state once per thread: no allocation in steady state)
```

## Parameters/

```
Parameters/Maybe.cs         Maybe<T>: an optional component parameter of a [ForEach] method
Parameters/Mut.cs           Mut<T>: a [ForEach] parameter stamped only on the rows it writes (Write, SetIfChanged);
                            Values.Same, the boxing-free equality of SetIfChanged
Parameters/Reduce.cs        IReduction<T> + Reduce<T> (taken by ref): a [ForEach] method's partial result per chunk,
                            combined in chunk order into a singleton when the pass ends (OpenMP reduction)
Parameters/Scratch.cs       Scratch<T>: per-thread working memory of a [ForEach] method, never shared, never reset
Parameters/Emit.cs          Emit<T>: records a [ForEach] pass appends to a pooled list per chunk (EmitPool: one per world, a
                            pass state, every list as long as the longest chunk needed), handed in
                            chunk order to singleton Emitted<T> (a DynamicBuffer<T>; passes append, readers clear) as
                            segments, not copied: EmitStore (BufferStore.Segmented) joins them only when read as one
                            span or written; Count, Clear, [Drain] and ParallelFor take them in place (Run);
                            AddLanes: a vector loop's records of the passing rows, whole vectors at the list's end (RecordLanes), false without room: the loop then calls AddLast (D196);
                            Emitted<T>.Drain + IDrain<T>: a [Drain] pass (the records walked, then cleared)
Parameters/EntityRandom.cs  EntityRandom: deterministic random numbers, a pure function of (seed, entity, tick, stream)
                            (four SplitMix64 finalizer rounds); a singleton (Seed, and a Tick the world adds one to
                            at the start of every update: World.Run) and static members
```

## Queries/

```
Queries/EntitySpan.cs      the entities of a batch job's run of rows (lazy handles over the run's EntitySlots; its
                           table and first row, through which a Mut<T> of the run stamps its row)
Queries/Query.cs           QueryFilter (With/Without/WithAny/Changed/Removed, the ChangedAny / RemovedAny sets,
                           Since, the slice fields; partial: Filters.g.cs, generated by ArityGenerator, holds
                           ChangedAny<T1..Tn> / RemovedAny<T1..Tn>), QueryKey, QueryMatch, RowPlan
                           (cached per query and table), RowFilter (skip / all rows / test presence bits and change
                           ticks, skipping unwritten blocks and words), RowWords (a table's passing rows for a walk
                           over its words, MaskedRuns: the one deciding presence column read per word, runs of words
                           that all pass or none found 4 per compare), Tombstones / NoTombstones / Changing (the
                           compiled forms of a structural loop), QueryWalk (the cold state of a walk, pooled per thread)
Queries/QuerySlice.cs      QueryFilter.Slice: the rows of a table one slice visits (64-row words, rotated per table)
Queries/FilterOverflow.cs  interned filter bits past 255, and FilterAnySets: the ChangedAny / RemovedAny sets
                           interned whole (a QueryFilter holds ids, no object reference)
Queries/World.Runs.cs      World.ForEachRuns: an IForEachRun job per run of rows of a ComponentSet made at run time,
                           with an access mask (the writes: tracked ones stamped per run; ComponentRun's Read<T> /
                           Write<T> spans), the structure frozen while it walks; VisitRuns (IRunVisitor) and StampRun,
                           the walk EasyEcs.Native's runs and host systems share
```

## Relations/

```
Relations/Entity.Relations.cs  entity.Link / Unlink / Links (IRelation buffers + their index)
Relations/Relations.cs         IRelation buffers + RelationIndex<T> (entities linking to a target)
Relations/Hierarchy.cs         ChildOf (the hierarchy relation); Relations/World.Hierarchy.cs: Children, destroy cascades,
                               TargetPolicyExtensions (what happens to links when their target is destroyed), RulesSpare
                               (whether a pass that destroys its rows can lose another of them to a rule: DestroysAlone)
```

## Saves/

```
Saves/World.Snapshots.cs      Capture / Restore, incremental while in sync (Saves/WorldSnapshot.cs holds the copies)
Saves/World.Serialization.cs  Save / Load of a whole world (SaveWithout(output, exclude) / LoadKeeping(input, keep) for a restart);
                              Saves/TypeRegistry.cs: the types a save may name (generated)
Saves/ComponentSet.cs         a set of component bits and singleton slots: what SaveEntities writes, what Save leaves
                              out, which singletons Load keeps
Saves/World.Migration.cs      SaveEntities / LoadEntities / MoveEntities: a group of entities to another world or process
Saves/World.Types.cs          RemoveTypes(assembly): unload a plugin's types from a world; Saves/Collectible.cs: forgetting
                              the types of an unloaded AssemblyLoadContext process-wide
```

## Storage/

```
Storage/DirectRows.cs        the address of row 0 by table id and component bit, one flat native array per world: what
                             Entity.Find reads after the record (0: no column; Entry: the column's entry decides:
                             presence bits, managed, bit >= 128); the only writer: Add (a new table), Publish (a column
                             moved, got presence bits or went), called by World.AssignId and Archetype; MayHold: the
                             range of addresses the unmanaged columns lie in
Storage/HugePages.cs         the large pinned arrays of the tables on 2 MiB pages (Linux transparent huge pages):
                             AllocatePinned (Prepare for a native block), for the unmanaged columns and entity records a
                             reservation, the initial capacity or a copy sized (not doubling steps): allocated
                             uninitialized, the 2 MiB-aligned
                             interior advised MADV_HUGEPAGE, each untouched 2 MiB dropped (MADV_DONTNEED), each resident
                             one (mincore) zeroed in place; not collapsed (MADV_COLLAPSE costs kernel time); Enabled
                             where THP is not "never", off after a failed call; Populate: the arrays of a user's
                             reservation (Reserve, EnsureEntityCapacity, the initial capacity: columns, entity rows,
                             records, free-id list) faulted in (MADV_POPULATE_WRITE, Linux 5.14+, on 4 KiB pages too,
                             the 2 MiB windows mincore shows resident skipped), so the rows it made room for are
                             written without a fault; arrays a call writes whole at once (load, restore, snapshot,
                             CreateEntities) are left to the first touch; Prefault off after a failed call;
                             Clear: the part of a resized array the copy left (Archetype.Resize allocates
                             uninitialized), zeroed on resident 4 KiB pages, the untouched ones dropped (mincore),
                             plainly under 64 KiB
Storage/NativeBlocks.cs      mimalloc for a world's unmanaged memory: two LibraryImports (mi_malloc_aligned, mi_free)
                             resolved once (the package's runtimes/<rid>/native for six runtimes, built by
                             tools/native/mimalloc.sh; beside a Native AOT executable), the hidden AppContext switch
                             EasyEcs.NativeColumns, Allocate (64-byte aligned, uninitialized) / Free; Enabled false where
                             it does not load: the pinned heap for the whole process
Storage/NativeArray.cs       NativeArray<T>: a T[]'s surface (indexer, Length, spans, Ref0) over a block of a
                             NativeColumns: entity records and rows, free ids, presence bits, change-tick summaries,
                             relation links, marked rows' words, save selections, sort and cluster scratch, neighbor
                             lists, snapshot copies (a value index's id lists stay arrays: NativeColumns says why);
                             Allocate / Resized (the old block retired) / Retire
Storage/NativeColumns.cs     ColumnBlock (a block: native, or a pinned array as the fallback; Rows, Bytes, Retire) and
                             NativeColumns, one per world (World.Native), per snapshot and per thread searching
                             clusters: the live and retired
                             native blocks, Allocate / Resize (uninitialized, what the copy leaves zeroed through
                             HugePages.Clear / Prepare), Retire, FreeRetired (World.ReleaseRetired: when the last pass
                             ends, at an update, a type removal; what a trim lets go waits for the next update or trim), Dispose and the finalizer (a world never disposed)
Storage/MarkedRows.cs        the rows a vector loop marked for one structural change (words of 64 rows per table,
                             pooled per world), applied when the pass ends: SetAll / RemoveAll / DisableAll /
                             EnableAll / DestroyAll (Storage/World.Bulk.cs: SetMarked ... DestroyMarked, WalkMarks), or
                             ForEach with the generated job's IMarkedRow (EachMarked): several changes of each row
Storage/World.Components.cs  AddBit/AddBits/RemoveBit/RemoveBits (shared core of every Set/GetOrAdd/Remove/Disable;
                             SetRow / EnableRow for one component), passes (BeginPass/EndPass, tombstones closed by
                             the last pass), CarryOver
Storage/World.Bulk.cs        SetAll / RemoveAll / DisableAll / EnableAll (IRowOp structs, whole words of rows at once);
                             the same ops over MarkedRows, in the order the pass marked them (a row that moves leaves a
                             tombstone inside a pass of their own, so tables keep the method's row order; what a
                             marked destroy takes with it goes right after it)
Storage/World.Archetypes.cs  archetype registry (Tables: the tables by the id entity records name, TableOf; ByBits /
                             ByBitOf: their column entries by the same id; HotFields: the records' address and length,
                             ByBits, Tables and the DirectRows on one cache line of the world; ids of
                             dropped tables reused), transition edges, copy-on-write query cache, CompactArchetypes,
                             the structural gate (Structural())
Storage/StructuralGate.cs    owner flag (plain check-and-set, throws when reentered or while frozen: Freeze/Thaw around
                             parallel regions, batch jobs and INoStructuralChanges passes) +
                             shared CAS gate for the cold paths parallel stages reach; StructuralScope / SharedScope
Storage/World.Groups.cs      GroupBy: tables split by the value of an IGroup component
Storage/World.Trim.cs        TrimExcess: drop empty tables, shrink the others, release side buffers, renumber live
                             snapshots (tracked weakly)
Storage/Archetype.cs         a table: mask, EntitySlot rows (version + id), one column per component (a T[] for a
                             managed one, a ColumnBlock of the world's for an unmanaged one: 64-byte aligned; Row0 /
                             Aligned read its Rows; RetireColumns), presence bits + absent counts per column,
                             per-bit and per-signature add transitions (copy plans); swap-remove / tombstones,
                             FillHoles, Permute (a re-sort: every column, presence bit, change tick and slot,
                             gathered into a spare and swapped in: ColumnSpares, one per array type and length, which also
                             holds the sort's scratch: keys, rows, words, never ArrayPool.Shared);
                             change-tick summaries (ColumnTicks before word 0 of each column's, WordTicks per 64 rows, BlockTicks
                             per 4,096 rows for writes and for removals), Stamp/StampRows/StampWord/SetTick,
                             MarkPresent/MarkAbsent, CloneRow; Resize (growth and Trim, which shrinks a table to a
                             power of two); TableCopy: the copy of a table's rows a snapshot or load holds, naming its
                             table (reused for no other), and the tick it was in sync at: Capture / Restore copy only
                             the columns, words and rows written since (CopyWritten), else the whole table
Storage/BitMask.cs           256-bit SIMD bitset with overflow (component masks, query sets)
```

## Systems/

```
Systems/EcsSystem.cs          [EcsSystem] (a system: a ref struct of static members, never instantiated), the hooks
                              (static methods named OnCreate / OnUpdate / OnDestroy, taking the World, the SystemHandle,
                              both or neither), [UpdateInterval(n, Phase = p)] (the cadence, read from the generated code);
                              Systems/SystemHandle.cs: what world.AddSystem<T>() / System<T>() / TryGetSystem<T>() / Systems
                              hand out (Enabled, Error, RunCount: completed runs, the slice of a sliced method;
                              LastRunTick, Stats, Type, World), a (world, slot, version) that throws once its system
                              is removed; Systems/SystemCode.cs: ISystemCode (a system's generated Update / Create / Destroy,
                              access and cadence) and ISystemSet (one generated __EasyEcsSystems per assembly: the
                              switch over its systems' codes, registered by a module initializer, weakly held for
                              collectible assemblies), the registry World.AddSystem<T> resolves a type through;
                              Entry.Runtime / SetOf: a system made at run time, of no type, only a name (EasyEcs.Native's
                              host systems, added by the internal World.AddSystem(Entry))
Systems/ForEachAttributes.cs  [ForEach] (Parallel, Slices, ChunkSize, SimdMode, MaxRows: a budget of rows per run, collected first and
                              run outside the walk: World.ForEachCollected, generated with CollectIds), [With<T>], [Without<T>], [Changed<T>],
                              [Removed<T>] ([WithAny<..>] / [ChangedAny<..>] / [RemovedAny<..>] are generated: Filters.g.cs),
                              [Consume] (the visited rows destroyed after the pass), [EntityMethod] (a static method run
                              on one entity through a generated entry point), [Drain] (a static method run on
                              each record of Emitted<T> in order, then the records cleared)
Systems/SystemGroups.cs       ISystemGroup, [UpdateInGroup<T>] (World.Update<T>() runs a group)
Systems/SystemOrder.cs        [UpdateBefore<T>] / [UpdateAfter<T>]
Systems/SystemAccess.cs       a system's read/write sets (generated from [ForEach] parameters) and the conflict rule
Systems/World.Systems.cs      system groups, ordering, parallel stages (consecutive non-conflicting systems),
                              synchronous Update / Update<TGroup>, Dispose
Systems/World.PassStates.cs   what passes keep in a world between runs, a slot per kind (tile steps, kept neighbors,
                              EmitPool); IPassPool: what TrimExcess lets go
Systems/Annotations.cs        MeansImplicitUse (internal): Rider / ReSharper see systems and [ForEach] methods as used
```

## VectorLoops/

```
VectorLoops/Recorded.cs         [assembly: ConstructorFields] / [assembly: InlineBody] (hidden): what the generator records in
                                a component's assembly for the generators of referencing ones (the member each constructor
                                parameter sets, a small public helper's body), which metadata and reference assemblies
                                would not tell them
VectorLoops/ColdRows.cs         the rows a generated vector loop sends to the method at a vector with a lane in a cold branch:
                                that vector's, and from the third in a row on 4, 16, up to 1,024 vectors' at once; a step
                                back where the loop ran vectors in between; kept from pass to pass in a static per job, by
                                where the rows lie (Rests: the method runs the whole run, no vector made; 64 passes for rows
                                that all take it; one compare while no rows of the job rest: Holding, a bit per entry); Stop: the same for a
                                loop over elements of at least Least vectors
VectorLoops/StreamingStores.cs  the non-temporal stores of generated vector loops (a column the method writes without
                                reading, past the last-level cache): Pays (the gate, once per run: MinRows, the table's rows
                                of the method's columns past CacheSizes.LastLevel), Head (the rows to the first aligned
                                one), Store (AVX-512 / AVX / SSE2 VMOVNTPS where aligned, ARM64 STNP, plain otherwise), Fence;
                                the core's large copies: CopyPays (a table's unmanaged columns past the last-level cache,
                                AVX) and Copy (four pages at a time around the caches), taken by Capture / Restore through
                                Archetype.CopyBlock (a resize keeps memmove: its allocation outweighs the copy)
VectorLoops/Interleaved.cs      the deinterleaving loads / interleaving stores of generated vector loops over components
                                of 2 to 4 fields of one lane type (Load / Store take an address that does not move, a
                                column or a pinned array, and pin nothing; LoadMoving / StoreMoving pin, for spans and tile
                                cells, D197), Fields: the lanes of some fields among interleaved ones, as a mask (D197), and
                                the lane masks of the passing rows of a word
                                (LanesIn512: the 512-bit one by T's size, a bare vector so that a select taking it keeps
                                the compare in a mask register, lane-kernel.md "Shape 20");
                                Select: the select of a generated Vector<T> / Vector128 loop with one select (three
                                bitwise operations on x64 without AVX, where SSE4.1's blend pins its mask to XMM0; else
                                ConditionalSelect);
                                LoadTail / StoreTail: the last rows of a run copied into a vector's worth (a loop that
                                marks rows runs them masked); VectorLoops/Interleaved.Wide.cs: Pick / PickInto, the NEON table
                                lookups (TBL / TBX over 1 to 4 registers) of a wide component's 128-bit form, and
                                IsWideAccelerated (ARM64 with 128-bit Vector<T>); Permute256 / Merge256, its AVX2 form's
                                permutes (VPERMD, VPBLENDD), and IsWide256 (x64 with 256-bit Vector<T> and AVX2)
VectorLoops/StepConstants.cs    the constants of a loop of a constant number of steps (a helper's points) as vectors made once
                                before the loop over rows and read from the frame: ARM64 only, D199
VectorLoops/LaneMath.cs         lane functions of generated vector loops .NET has no vector form of: the quotient of
                                int / uint lanes through doubles (exact), FloatMode.Fast's Log10 / Sinh / Cosh / Tanh / Pow of floats;
                                each at Vector<T>, Vector512 and Vector128, the quotients at Vector256 too, and by a constant QuotientBy, times its
                                reciprocal (4 int lanes convert to one Vector256 of doubles directly; AVX2 emulates long to double)
VectorLoops/LaneMath.PerLane.cs LaneMath.PerLane: math with no vector form (or none bit-exact) called once per lane inside a
                                vector loop, each lane the scalar function's bits (Of<TFunction, TVector>, one struct per function)
VectorLoops/RandomLanes.cs      EntityRandom's draws in generated vector loops: the run's ids read as 8-byte lanes in
                                place (Ids; a partial vector's copied), EntityRandom's hash in 64-bit lanes, Bits / Float /
                                Range at Vector512, Vector256 and Vector128 (TVector picks), bit for bit with the scalar draw
VectorLoops/RecordLanes.cs      the records a vector's passing rows emit (Emit.AddLanes): a vector per lane of the record compacted
                                by the mask, interleaved, stored whole (Write: 1 to 4 lanes; VPCOMPRESS / AVX2 permute / byte
                                shuffle tables of Lanes), and the rows' ids as lanes (Ids)
VectorLoops/TableLanes.cs       a uniform table of up to 16 values read at a lane index: Load (a column of the elements' field
                                into the vectors it fills, once per run: a load, or a call per vector), Pick (VPERMD over 16 or 8, a shuffle per vector of 4)
VectorLoops/LaneKernel.cs       the lane kernel of generated flat jobs (docs/plans/designs/lane-kernel.md, hidden): ILane<TSelf, T>
                                and Lane512 / Lane256 / Lane128<T> (a vector of T as a struct type argument the JIT specializes per
                                width; operators, the fused members: SelectEqual / SelectGreaterThan keep a mask register,
                                AddWhereEqual / AddWhereGreaterThan a sum under a condition as a masked add, SelectPassing /
                                AddWherePassing the same under a Maybe<T>'s presence bits; Select of float lanes a
                                blend by sign bits at 256 and 128 bits (BLENDVPS with AVX), MinConstant /
                                MaxConstant x86's minps / maxps with a constant's broadcast first; WidenLower / WidenUpper: int
                                lanes into long ones; Keep<M>: a masked word's write, at 512 bits by its lane mask built in the call; Indices: each lane's index, a kept row's
                                rows),
                                ILaneWalk4 (a job's walk over one width of its float and int lanes, and the long lanes a reduction
                                widens into, written once: its uniforms, constants and accumulators before its loop, the JIT not
                                hoisting them, a reduction folded after it by reference), ILaneForms4 (a walk's two forms:
                                Trees, selects under masks combined as trees at 512 bits, Vectors the masks as vectors at
                                the others; LaneKernel.Forms picks one by a typeof the JIT folds), LaneKernel (Run / RunFlat / RunMasked: the width chain 512 -> 256 -> 128, its ends
                                computed inline (Ends); RunVectorT: 512 then Vector<T>'s width alone, the emitted loops'
                                widths, for a float sum's order; a whole run's walks in one NoInlining method per run, the job passed by value,
                                or inlined into the runner for a small walk (RunInlined / RunFlatInlined: the generator's size rule;
                                RunFlatFolding / RunVectorTFolding hand back the caller's totals the walk holds);
                                a masked word's walks inlined into the runner's walk over words, a call per word costing as
                                much as its vectors, a whole word, 64 rows, the widest width's walk alone (shape 28); each returns the row the method takes from; Lanes: a masked word's
                                passing lanes, a vector with none skipped by a scalar test of the word first, AnyRow)
VectorLoops/LaneKernel.Interleaved.cs  the lane kernel's components of several fields (lane-kernel.md, "Shape 7"):
                                ILane's Load2-4 / Store2-4 (Interleaved's 4-byte permutes per width, their index vectors
                                arguments: LaneShuffle, ILane.Shuffle, read by a walk before its loop, as the JIT does not
                                hoist them out of it), and LaneKernel.RunInterleaved / RunInterleavedInlined /
                                RunInterleavedMasked: the widths Interleaved has a form for (512, 256 with AVX2, 128 on
                                ARM64 only), the emitted loops' widths; RunInterleavedInlined inlines the 512-bit walk and
                                calls the 256-bit one for a run's last vector (two systems' fused runner past 512 locals)
VectorLoops/LaneKernel.Convert.cs  the lane kernel's integer quotients and conversions (lane-kernel.md, "Shape 10"):
                                ILane's ConvertToInt32<TTo> (the saturating conversion, its constants arguments a walk
                                broadcasts before its loop: with AVX-512 the JIT's own sequence, else LaneConvert's),
                                ConvertToSingle<TTo> and Quotient / QuotientBy (LaneMath's at the width: by lanes, by a
                                constant's reciprocal)
VectorLoops/LaneKernel.Sizes.cs the lane kernel's other lane sizes (lane-kernel.md, "Shape 8"): ILaneWalk1 / ILaneWalk2 /
                                ILaneWalk8 (a walk over byte and sbyte, ushort and short, double and long lanes) and their
                                ILaneForms1 / 2 / 8, LaneKernel.Run1 / RunInlined1 / RunMasked1 (and 2, 8: each width's ends at
                                its vector's rows of that size; a whole masked word walked alone at the widest width,
                                WholeWord1 / 2 / 8, shape 28; the others' ends by WordEnds), Forms1 / 2 / 8, UnsignedForms1 / 2 (a step comparing unsigned lanes in order mostly:
                                the Trees form at every width under AVX512VL, shape 26), Passing (a masked word's mask
                                anded with its passing lanes), LanesOf (a
                                masked word's passing lanes of any size); ILane's Rows (a word's rows as lanes of T's size),
                                AddSaturate / SubtractSaturate and the shifts (Kernel.Narrow's operations), SubtractWhere*
                                (a masked subtract under AVX512VL at 256 and 128 bits); new members and
                                runners beside the 4-byte ones, whose signatures stay (shape 5's lesson); each width walks a
                                copy of its own, so no column store makes the loop load the column refs again (shape 11)
VectorLoops/LaneKernel.Folds.cs a reduction's lanes folded by a tree of halves (lane-kernel.md, "Shape 23", "Shape 24"; a
                                lane read at a variable index stored the vector to the stack once per lane): ILane's
                                KeptRow and LaneKernel.KeptRow at Vector512 / 256 / 128 / Vector<T> (a [MinBy] / [MaxBy]
                                reduction's best key and its row, ties to the lower row; of two sets too, a walk's paired
                                loop), MinAcross / MaxAcross (a Min / Max reduction's lowest or highest lane), Across (a product or a
                                bitwise operation, ILaneFold), AnyAcross / AllAcross (a bool's mask), Holds (a caller's ref
                                in the run's rows), for the
                                walks and the emitted loops alike
VectorLoops/LaneKernel.Logic.cs the lane kernel's negated masks (lane-kernel.md, "Shape 11"): ILane's AndNot (a & ~b, one
                                pandn / vpandn: through the lane structs the JIT forms no and-not across `~` and `&`); and
                                SelectEqualEither (a select under either of two equalities: korw and one blend at 512 bits,
                                where a select tree blended twice; shape 29)
VectorLoops/LaneKernel.Wholes.cs the lane kernel's whole values (lane-kernel.md, "Shape 12"): ILane's LoadRows (a column of
                                one field read as each row's value spread over the n lanes of that row in a flat walk of
                                n lanes per row: the vector's rows loaded at lane / n, then one VPERMD / VPERMQ by the index
                                vector Spread(n), a walk's constant; n of a vector or more a broadcast) and Spread;
                                Interleaved.Rows / RowsIn512 (the same for the emitted flat loops); RowLanes32In512 /
                                RowBits32In512: a masked word's rows as the lane mask of a flat loop of 2, 4 or 8 lanes a
                                row in a Vector512 of 4-byte lanes (shape 30); StoreSelected: AVX-512's masked store over a
                                ref (a whole value written under a condition, several rows a Vector512: shape 32)
VectorLoops/LaneKernel.Skips.cs the skip of vectors no row of which passes, tuned by the run itself (lane-kernel.md,
                                "Shape 34"): ILaneSkips4 (a walk whose every write is under one comparison: Passing finds
                                the next vector that writes), RunSkipping (a long run, Skips: vectors tested until one
                                passes, then the walk over a block of vectors untested), NextBlock (the blocks: small after
                                a long skip, growing while the tests skip little; the emitted loops' too,
                                where they write one lane a row), ILane's AnyGreaterThan / AllEqual / ...
VectorLoops/RowBlocks.cs         RowBlocks: the row test's walk over a run below AVX-512 (a vector type's != of two whole
                                columns; lane-kernel.md, "Shape 33" and "Shape 35"), for generated code: equal rows left
                                out a Vector256 at a time, the others in blocks of 256 to 4,096 rows, each sampled to say
                                whether its rows mix (the vector loop) or not (the method)
VectorLoops/Lanes.cs            Lanes.Compact: stream compaction of the elements a lane mask selects (AVX-512 compress,
                                AVX2 permutation table, 128-bit byte shuffle: NEON TBL / PSHUFB, picked at run time), for
                                batch methods, Emit and CollectIds; Lanes.Selection: a mask to row numbers over it (the one
                                helper generated loops call); Lanes.Ballot: a vector loop's lane mask as bits (CUDA's ballot)
```
