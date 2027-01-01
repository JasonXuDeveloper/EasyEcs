# Tests: file map

> Read when: adding or changing a test, or finding where a feature is tested.

NUnit unit tests and the Native AOT check. Every bug fix adds a regression test (`feature`).
The unit tests target `net10.0;net11.0` (owner, L27): they reference the net10.0 library from both, as a .NET 11
project does, so `dotnet test` runs every test on both runtimes (CI: a matrix job per runtime). The AOT check and
its library are net10.0.

When you add, rename or delete a file here, update its line
(`tools/agents.sh --check`, run by CI and `verify`, fails on a file missing from it).

The unit tests sit in folders named as Core's (`Grids/`, `OrderedTables/`, ...) plus `Generator/` (the generators' tests),
`Analyzer/` (the rules and code fixes) and `Native/` (EasyEcs.Native); a scenario test (BattleServerTests, VoxelServerTests, VoxelZonesTests) and the shared harness
(Fixtures.cs) stay at the root. Every file keeps the namespace `EasyEcs.UnitTest` (`EasyEcs.UnitTest.csproj.DotSettings`
turns Rider's folder-vs-namespace hint off).

An allocation check measures through `Allocations.Of(...)` or starts from `Allocations.Baseline()` (Fixtures.cs), never
from a raw `GC.GetAllocatedBytesForCurrentThread()`: a background collection ending in the window adds the unused
rest of the thread's allocation context to the count although nothing was allocated (D128). It counts this thread,
never the process (`GC.GetTotalAllocatedBytes`): the test host's own threads allocate now and then (168 B at 1
thread with every method of the walk compiled, ATileThatChangesLateDoesNotAllocate); a parallel pass's helpers are
covered because the calling thread steps chunks too (that test failed on this thread's bytes alone, 696-1016 B,
before its fix). A 0 B check of code run
again and again measures through `Allocations.Steady(step, least, runs)`: `Allocations.WarmUp` of that same delegate
(at least `least` runs, then until no method compiled in the process and nothing allocated on this thread for a stretch
of runs that follows the longest gap between this thread's compiles), then `runs` runs of it. Never warm up one piece of
code and measure a lambda written around it, never a fixed warm-up: a compile on the measuring thread allocates (an
on-stack replacement of a Tier0 loop, 168 B: a string and a `TypeName`), and in a loaded full suite the lambda itself
and the replacements of a pass's rare paths compiled inside the window (NeighborTests' lists, 336 B;
fix-allocation-tests-warmup). A failure writes how many methods this thread compiled in the window to the test's output.
A parallel pass hands its chunks to any thread, so per-thread state made on a thread's first row (a `Scratch<T>`'s
list) is made by the measuring thread first (`ScratchTests.MakeThisThreadsList`). A 0 B check of a path that could rent from `ArrayPool` also asserts
`Allocations.PoolRents(run)` is 0: on a quiet machine a rent reuses the pool's array, but under high memory load the
pool empties at every gen2 collection (which `Allocations.Of` starts with), so the rent allocates (OrderTests,
NeighborTests; audit-core). The settling collection also collects the collectible assemblies other tests left (the
generator and unload tests), and the runtime drops its cast cache with each: the next cast through it, on any thread,
allocates the table again at its old size (98,352 B at 4,096 entries). Unoptimized code casts on hot paths (a Debug
build's `typeof(INoStructuralChanges).IsAssignableFrom(typeof(TJob))`, a JIT-time constant once optimized), so the
settling ends with a cast of its own (`Allocations.RebuildCastCache`): ViewTests.APassThroughAViewAllocatesNothing paid
another test's unload in the Debug full suite (`dotnet test`'s default, the gate's) before it did
(fix-view-alloc-under-load; `AllocationTests.AMeasurementDoesNotPayTheCastCacheAnUnloadedAssemblyDropped`).

A vector loop's masked words (a word of passing and failing rows) come from a component removed in place
(`Remove<T>()`, a presence bit), never from `Disable<T>()`: a disable moves the row to the table of its `Disabled<T>`
tag, where no row passes, so the masked loop is never reached (shape 30: a throwing masked loop passed
WholeValueTests with disabled holes; LaneKernelTests' holes are removals since). Check a new masked form is reached by a mutation that throws
in it.

`HugePagesTests` goes Inconclusive when the kernel has no free 2 MiB page, so the suite's total of passed tests can
differ by one between runs: expected.

`tests/EasyEcs.UnitTest/` NUnit, one file per feature

## Root

```
AllocationTests.cs    the 0 B budget of steady-state ticks, structural changes, saves and loads; a measurement
                      not paying the cast cache an unloaded assembly dropped
BattleServerTests.cs  the world of docs/content/example.mdx as a whole (BattleServer.cs linked from
                      EasyEcs.Benchmark)
Fixtures.cs           the shared test components; VectorLoopChecks.AssertAll; Allocations (Of, Baseline, Steady,
                      WarmUp, PoolRents)
LocalityTests.cs      the phase 0 prototypes of docs/plans/designs/locality.md and borrowed-ideas.md
                      (benchmarks/EasyEcs.Benchmark/Locality linked): each against its plain form, 0 B per
                      tick
VoxelServerTests.cs   the sample's zombies: around a wall and a pit by the scent, stuck walking the straight
                      line; the field's values
VoxelZonesTests.cs    the sample's map as two zones: the water and the scent as in one world, nothing lost or in two
                      zones, a player back and forth, a zombie and an item over the border, a restart, late threads
```

## Analyzer/

```
Analyzer/AnalyzerTests.cs               the rules' harness: Diagnose / Costs / All, Extra, AssertReports / AssertClean / Count;
                                        one file per analyzer file below: what each rule reports, the edges it branches on and
                                        the code it leaves alone
Analyzer/AnalyzerTests.Declarations.cs  declaration rules
Analyzer/AnalyzerTests.Docs.cs          the docs' analyzer page (en, zh): a section and an index row per declared id, none
                                        for another, and the severity it states is the descriptor's
Analyzer/AnalyzerTests.Forms.cs         form rules, and EECS103's idioms and guards
Analyzer/AnalyzerTests.Native.cs        EECS134's reasons and the clean forms (each against what NativeGenerator writes), EECS135;
                                        EECS136's reasons (each skipped by the generator), a managed type as the compiler's
                                        CS8377, EECS137's clashes, EECS138, clean exports
Analyzer/AnalyzerTests.Pairs.cs         EECS105-107
Analyzer/AnalyzerTests.Parallel.cs      parallel rules
Analyzer/AnalyzerTests.Parts.cs         generated parts' rules
Analyzer/AnalyzerTests.Performance.cs   costs, lambda passes, view fields
Analyzer/AnalyzerTests.Systems.cs       system rules
Analyzer/AnalyzerTests.Tiles.cs         EECS115-117, EECS120's reasons, cell methods' EECS055 / EECS056 / EECS059 / EECS073,
                                        EECS123 and the layers' parameter left out of EECS026, a cell step's EECS115 reasons and
                                        EECS116 advice, lanes of 1 and 4 bytes, EECS115 for cells of two tiles and for a Layer
                                        it cannot read (past the tile's layers, another tile, no ground cell, no cell), EECS073 for
                                        two layers of the same cells, a Layer under a ground cell clean, EECS073 for a Layer of
                                        the ground's buffer, EECS002 for a result per tile outside a cell method
Analyzer/AnalyzerTests.Usage.cs         usage rules
Analyzer/CodeFixTests.cs                each fix compiles, adds no diagnostic and is not offered again
Analyzer/FormTests.cs                   EECS080 / EECS084
Analyzer/HandSimdRewriteTests.cs        EECS103's method for one row against the loop it replaces, one vector operation at a
                                        time, run over every pair of values where they could differ
Analyzer/HotColdTests.cs                EECS091
Analyzer/UnusedTests.cs                 methods called through UnsafeAccessor are not reported unused (the analyzer's
                                        suppression, [MeansImplicitUse])
```

## Components/

```
Components/CleanupTests.cs        cleanup components
Components/ComponentTests.cs      components
Components/DisableTests.cs        disabled entities
Components/DynamicBufferTests.cs  DynamicBuffer<T>
Components/PresenceTests.cs       presence bits: batch and no-structural-change iteration while rows flip their bits
Components/SingletonTests.cs      singletons
```

## Diagnostics/

```
Diagnostics/IntrospectionTests.cs  introspection, and Trim, DescribeSchedule
```

## Entities/

```
Entities/EntityTests.cs       entities
Entities/InstantiateTests.cs  Instantiate
```

## Generator/

```
Generator/AliasTests.cs              a generated file's aliases where type names meet: two types of one simple name (each
                                     qualified by the outer names that tell it apart), nested types of one name, user types
                                     named like the BCL aliases, names starting with __ the user's code declares; each compiles
Generator/BlankProofTests.cs         the proof that a cell method's blank rows need no walk: each body compiled as a cell method
                                     and as a plain method, run over blank rows, equal and proved exactly where it says
Generator/CompiledAssembly.cs        source compiled with the generators and loaded, for tests that run a table of bodies
Generator/GeneratedTextTests.cs      the generated text's dead lines counted per kind over the corpora of every vector form
                                     (global:: outside the alias block, needless parentheses, identity copies, unread locals,
                                     marks zeroed then OR-ed once, empty methods, constants made in a method), each against a
                                     budget that may only fall (audit-generator, "The generated text")
Generator/GeneratorTests.cs          generated code, the vector loops and EECS055 / EECS056's reasons, the masked runner's
                                     walk over words (ArityGenerator), caching;
                                     GeneratorBenchmark's corpus clean (GeneratorCorpus.cs, linked); the samples, the
                                     template and the demo clean (SamplesAreClean, with its tracked exceptions); the harness: Compile,
                                     Driver, Analyze, Components (over tools/Shared/GeneratorHost.cs, linked)
Generator/NativeGeneratorTests.cs    the C exports of an [ExportWorld] method: each function once, the direct and the
                                     UnsafeAccessor call, none without the attribute, no unsafe code, both stages cached;
                                     the exports of components, singletons and queries (each function once, their lines,
                                     snake-case names), ExportDeclarations and Exports cached; the bindings' model
                                     (each function, each field by C type, held structs before their holders and numbered
                                     names), a field's edit writing the model and not the exports
Generator/PartTests.cs               generated parts, EECS062-069
Generator/PrefabDeclarationTests.cs  [Prefab], EECS102
Generator/ViewTests.cs               [View] parameters, Mut fields, AsX, EECS053 through views, EECS098-101
```

## Grids/

```
Grids/TileReadTests.cs    reading a tile by hand: the rows a mask names for cells of 1 to 16 bytes, a copy made before the
                          exchange, the neighbor of one face, sweeps exchanging other layers than the first
Grids/TileTests.cs        tiles: column loads checked once per loop against the indexer, and past the row still
                          throwing
Grids/TileTests.Steps.cs  Jacobi and [GaussSeidel] steps against the whole grid, sleeping tiles (woken by a tile the
                          method passes over leaving or moving, too), ColdStart and
                          turning sweeps (tile.Sweep), 0 B
Grids/TileTests.Cells.cs  cell methods (Cell<TCell, TTile>) against the whole grid and the tile methods they
                          replace: a blur per boundary, a halo of 2, Life in bytes (and every neighborhood of 0 to
                          2 against the rule as written), a 3D seven-point stencil, two cells (one sampled) and two
                          out cells, blank rows of the driver proved and skipped (and what is not proved: a float
                          times a sample, a sampled choice), a result per tile (ref Reduce<T> of the tile's
                          component: sums, Mins and Maxes, proved and skipped too), X in byte lanes and a result of
                          two-byte fields (a row past 255 cells running cell by cell), rows of 16 bytes at
                          Vector128 (division, LaneMath), X / Y / Z and values, the skipped rows' fill, a cell
                          stepping its own tile (out of its type: no next buffer, no commit, blank rows zero or
                          written), a pass bounded to the layers of an ITileLayers component against the whole
                          pass (empty, clamped, 1 and 4 threads, 0 B), SimdMode.Off, an offset past the halo, the
                          schedule, 1 and 4 threads, 0 B; the halo read in place by cross stencils bit for bit
                          against the copy (box stencils copying it), the loads of PlaneLoads at every i and dx of each
                          width; cells of a ground (Cell<TCell, Ground<TTile>>): a cross stepping in place against the
                          whole ground, the method as written and the column walk by hand, bit for bit, a box blur, 0 B
Grids/TileTests.Layers.cs a ground cell reading a layer of its chunk (Layer<TCell, TTile, TLayer>): GroundHeatSystem as
                          the cell method bit for bit against the walk by hand and SimdMode.Off (byte rocks: the method
                          per cell), a layer of ints as a vector loop against its walk by hand, 1 and 4 threads, a
                          solid cell placed later, quiet chunks, cells in layers never read; the exchange copying that
                          layer alone (ExchangeLayer); 0 B
Grids/TileTests.Halos.cs  kept neighbors (TileNeighborCache) of a by-value Life on a torus of quiet plates against
                          the whole torus, on 1 and 4 threads, through cells written from outside, removed and
                          given back, a plate destroyed and made again, every plate's kept neighbors read, 0 B
```

## Indexes/

```
Indexes/IndexTests.cs         value indexes, and unique keys
Indexes/OrderedIndexTests.cs  ordered indexes
```

## Lookups/

```
Lookups/EntityListTests.cs  ListedWorld, the fixtures' world; an EntityList against the entities' own accesses: random
                          structural changes between walks and in their bodies, the list changed in its walk, dead and
                          foreign handles, trims and table ids used again, sorts, restores and loads, a disposed world, stamps, a version that wraps, threads, 0 B;
                          the entities found from the log of vacated rows by long, seldom and short lists; native and pinned
                          columns, prefetches off and on
Lookups/EntityListPassTests.cs  list.ForEach(lambda): the list's order, entities skipped, filters, values and every parameter form,
                          stamps, bodies that change the world (random) or the list, a stage's passes over one list, 0 B
Lookups/LookupTests.cs    Lookup<T>: reads of any entity's component, scheduled as a read, indexes built before
                          the pass
Lookups/PrefetchTests.cs  chases prefetched past the last-level cache: entity chases, index probes of every
                          representation, buffer chases, parallel twins, fused walks and pairs, lambda passes, the
                          ids of a save, world.Prefetch over a list of handles, bit for bit with the gate on and off, 0 B, the gates, the generated text, the OS readers
```

## Native/

```
Native/NativeExportTests.cs  EasyEcs.Native's C ABI, the generated exports of this assembly's [ExportWorld] method called
                             through unmanaged function pointers: version, create / update / destroy, groups by name,
                             entity count / is-alive / destroy, stale and reused world handles, an exception as a status
                             and its message, the last error per thread and grown, 0 B in steady state
Native/BindingsWriterTests.cs  the bindings writer (src/EasyEcs.Native.Bindings) over this assembly's exports: each type
                             measured as the runtime lays it out (a record struct's backing field), a run's count and
                             pointers, the model's functions the generated exports one for one, padding before bytes C
                             aligns lower and up to .NET's size, a packed layout refused, each language's file stating every
                             function and layout
Native/NativeHostSystemTests.cs  host systems (1.2) through function pointers: easyecs_movers_add_system before / after a
                             system and in another group, every run at once, writes stamped and reads not, a structural call
                             inside the callback failing as a status and the update with it, an update from inside refused,
                             arguments, removal of host systems only, a destroyed world's systems, 0 B
Native/NativeComponentExportTests.cs  the per-component exports (1.1) of this assembly's ExportComponent / ExportQuery
                             attributes, through function pointers: easyecs_size_of, spawn from arrays (defaults, no ids),
                             get / set / remove by id and stale ids, arrays of ids, a singleton, runs written in place,
                             rows lacking a component skipped, runs past the capacity counted, a tracked column stamped,
                             a spawn failing mid-pass (ids zeroed) and a unique key taken as statuses, 0 B in steady state
```

## OrderedTables/

```
OrderedTables/NeighborTests.cs               pair methods: sums bit for bit against every pair (rows that come and go every tick
                                             included: their table sorted sooner than its cadence, rows that only move never; 0 B),
                                             the vector loop against the method
                                             per pair, a cutoff per row and from a singleton, two kinds of entity, the current target
                                             kept through a hint, writes of the neighbor ([Neighbor] ref: a pickup against the loop
                                             over both tables, its stamps), parallel passes bit for bit against the serial ones
                                             (vector, per pair, cutoffs per row and from a singleton, stamps, 0 B), a filter passing
                                             few rows whose seekers change (clusters added to the list without a draw, sums in
                                             row order bit for bit, lists on, off and picked), results of the
                                             pass (Reduce<T> against every pair, the chunks combined in order, an [Accumulate]
                                             total), a Mut<T> of the row stamping only the rows it writes, lists of each row's
                                             neighbors against the ranges, moving rows, tables, tombstones, NaN, 0 B
OrderedTables/OrderTests.cs                  ordered tables: [OrderBy] and OrderRows, the sort, clusters, pairs, churn, saves,
                                             parallel passes
OrderedTables/SymmetricPairParallelTests.cs  the parallel pass writing both sides: one result on 1 and 4 threads, sums near the
                                             serial pass's and integer sums equal to the half walk's, moving rows, tombstones, absent
                                             rows, NaN, small tables on the serial pass, a Reduce<T> counting each pair once, stamps
                                             of both sides, item stacks merged alike, 0 B
OrderedTables/SymmetricPairTests.cs          pair methods writing both sides: each unordered pair once against the walk of the half
                                             pairs in the tables' order, bit for bit under SimdMode Auto and Off, moving rows,
                                             tombstones, disabled rows, two tables, NaN, lists on and off, a cutoff per row, counts of
                                             both sides, a Reduce<T> of the pairs, item stacks merged into the lower entity, stamps of
                                             both sides, 0 B
```

## Parallel/

```
Parallel/ConcurrencyTests.cs  structural changes from other threads throw; the gate a contended thread waits on
Parallel/ParallelForTests.cs  ParallelFor (and its lambda form over a list's elements, EECS095/097)
Parallel/ParallelTests.cs     parallel systems (WorldOptions.ParallelSystems)
Parallel/RunnerTests.cs       [ForEach] methods outside systems: their entry points
Parallel/WorkersTests.cs      the helper threads of parallel work: a fixed set per process, the core's per-thread
                              state set up on all of them at once, parked ones woken without allocating while their
                              events are busy
```

## Parameters/

```
Parameters/DrainTests.cs         [Drain] passes over Emitted<T> against the hand-written walk, EECS108-109
Parameters/EmitTests.cs          Emit<T>, and EECS092
Parameters/EntityRandomTests.cs  EntityRandom
Parameters/ReduceTests.cs        Reduce<T>: partial results per chunk combined in chunk order, replacing the singleton or
                                 added to it for an [Accumulate] total
Parameters/ScratchTests.cs       Scratch<T>: one value per method and thread, created on the thread's first row and kept,
                                 never reset, never shared by two threads at once
```

## Queries/

```
Queries/ArityTests.cs    the members ArityGenerator writes for 1 to 9 components, one template per concern expanded per arity: creates,
                         Set/Remove, prefabs, queries, passes (serial, parallel, over handles), set filters
Queries/ChangeInPassTests.cs  components given and taken by the pass that visits them, random against a row-by-row model
Queries/ChangedTests.cs  [Changed<T>], Mut<T>, ChangedAny
Queries/QueryTests.cs    queries
Queries/RemovedTests.cs  [Removed<T>], and the destroy log
Queries/RunTests.cs      entity.Run
Queries/RunsTests.cs     World.ForEachRuns: runs across tables and split where rows lack a component, written tracked columns
                         stamped and others not, a structural change in the job throwing and the world thawed, the sets
                         checked, 0 B
```

## Relations/

```
Relations/HierarchyTests.cs     hierarchies
Relations/RelationTests.cs      relations
Relations/TargetPolicyTests.cs  [WhenTargetDestroyed] policies
```

## Saves/

```
Saves/CopyEntitiesTests.cs   World.CopyEntities<TTag>: rows copied from another world under a tag (a ghost of a
                             neighbor's border), tracked tags stamped, gathered columns of any size
Saves/MoveTests.cs           moving entities between worlds
Saves/SerializationTests.cs  saves and loads, damaged and changed ones refused, and restart saves
Saves/SnapshotTests.cs       snapshots
Saves/UnloadTests.cs         game logic as a plugin assembly, compiled with the generators and unloaded
```

## Storage/

```
Storage/BulkTests.cs       bulk changes, and those of a pass's marked rows
Storage/DirectRowsTests.cs the row addresses a handle's access reads agree with the tables' column entries after growth,
                           trims, presence bits, many tables, a table id used again, sorts, restores and removed types;
                           a disposed world's handles stale
Storage/GroupTests.cs      [GroupBy] groups
Storage/HugePagesTests.cs  arrays zeroed over memory used before, on and off, prefaulted or not, small and large,
                           head and tail; populated arrays resident and keeping their values; a reservation's
                           columns, entity rows and records resident; reserved worlds alike with and without
                           prefault; the kernel backing a large array with huge pages; worlds, lookups and
                           snapshots alike with and without, grown by doubling, reserved and trimmed too; Clear
                           (a resize's tail) zeroing dirty memory and leaving pages never touched unfaulted
Storage/NativeColumnsTests.cs  a world's unmanaged memory on mimalloc: the library loads where it is beside the
                           tests, aligned blocks native or pinned (the switch), Dispose and the finalizer of a world
                           never disposed freeing them, a dropped snapshot's copies freed by its finalizer, relation
                           links on blocks, a resize during a pass keeping the old block until the pass ends, one
                           outside passes freed by the next update, TrimExcess freeing the large blocks it lets go (the small ones at the next update), worlds on
                           blocks and on the pinned heap saving alike, gen2 collections while worlds are created
Storage/ResizeTests.cs     a table grown and trimmed over memory dirtied before (Archetype.Resize allocates
                           uninitialized), on native blocks and on the pinned heap: every byte past the rows zero
                           (columns' slack and rows, entity rows, presence bits, change-tick summaries, managed
                           columns), a component added unwritten reads its default, saves and snapshots of worlds
                           grown over other dirt alike
```

## Systems/

```
Systems/ConsumeTests.cs        [Consume]
Systems/EntityMethodTests.cs   [EntityMethod]
Systems/ForEachSystemTests.cs  [ForEach] systems, and Slices
Systems/FusionTests.cs         fused walks against FusionMode.Off twins, the exclusions
Systems/FusionTests.Words.cs   two systems in one walk over words of which some rows lack a component; apart from FusionTests.cs,
                               whose generated text GeneratedTextTests counts
Systems/GenericTests.cs        generic components and systems
Systems/LambdaPassTests.cs     lambda passes, EECS095-097
Systems/MaxRowsTests.cs        [ForEach(MaxRows = N)]: the budget, the plain form against the OnUpdate by hand, rows
                               destroyed or changed by an earlier row, write-back, a runner past the stack, 0 B; the
                               generated text, EECS118, EECS119, EECS041's hint
Systems/SystemTests.cs         systems, and their stats
```

## VectorLoops/

```
VectorLoops/ColdBranchTests.cs      cold branches (the entity, a singleton the condition reads, the statements after a return, a
                                    batch method's loop) against their twins row by row, at rates from no row to every row, in
                                    parallel and over holes; ColdRows' steps, what it keeps from pass to pass (by region) and
                                    how soon rows that stop taking the branch are back in the vector loop
VectorLoops/CountLoopTests.cs       totals of another size than the loop's lanes (an int count over bool, byte and double
                                    rows, a long left alone beside them), counted from the mask, against their twins
VectorLoops/DeconstructionTests.cs  deconstructions in vector loops (a private table behind an indexer, records, a Deconstruct,
                                    nested, swaps, mixed targets, narrow lanes, holes) against their twins row by row, 0 B
VectorLoops/DestroyLoopTests.cs     methods that destroy their entity and reduce or emit, against their twins row by row in
                                    worlds with every kind of link between the rows; what DestroysAlone answers; 0 B
VectorLoops/ElementLoopTests.cs     loops over a row's spans and buffers inside methods run row by row, with their vector
                                    forms, against the same bodies under SimdMode.Off: for and foreach, struct elements, two
                                    spans, empty and short buffers, a target shorter than the bound throwing where the loop
                                    does; sums, Mins, Maxes and counts into variables (int, a long sum of ints, float sums
                                    under FloatMode.Fast); the index as a value (floats, longs); a batch method's loop; a
                                    lambda pass's loop; private helpers and fields reached through accessors; the schedule's
                                    loop lines; EECS055's reasons at loops
VectorLoops/ExtremumLoopTests.cs    maxima and minima kept by a comparison (if (x > r.Value.F) r.Value.F = x), integers of
                                    1, 2 and 4 bytes and a total twice as wide, against their twins
VectorLoops/ForeignBodyTests.cs     constructors and helpers of EasyEcs.Aot.Library, inlined from what its generator
                                    recorded, against their twins row by row, 0 B
VectorLoops/HelperLoopTests.cs      methods calling their own helpers, inlined into vector loops, against their twins row by
                                    row
VectorLoops/InlineArrayTests.cs     a component holding an [InlineArray] beside a plain field: its rows against the method
                                    row by row; loops over inline arrays unrolled into the vector loop against the method
                                    row by row bit for bit: 4, 8 and 16 elements (flat), elements used apart (interleaved),
                                    foreach by ref and by value over a component that is an inline array, an argmin carried
                                    from step to step over a value's array, parallel at 1 and 4 threads, the schedule's
                                    lines, 0 B (EECS055's reasons in GeneratorTests)
VectorLoops/KernelLookupTests.cs    vector loops reading other entities through Lookup<T> against their twins row by row
VectorLoops/KernelTests.cs          methods written for one row run as vector loops (Kernel.cs) against their twins:
                                    positional record structs, components of several fields (Interleaved)
VectorLoops/LaneKernelTests.cs      flat jobs over the lane kernel (one field, int lanes, flat loops of 2 and 3 fields, masked
                                    words; a value of the run as the uniform, through entry points and lambda passes; integer
                                    reductions: a Reduce<T>, a long sum of ints, a singleton's running totals; selects
                                    under one comparison, a mask used twice, Min / Max against literals and of two
                                    vectors, a square root, a count of a comparison and a sum under one; float
                                    reductions: a Min and a Max with paired chains; kept rows,
                                    [MinBy] / [MaxBy] of int and float keys, ties, NaN and the zeros) against
                                    the methods row by row, bit for bit at every length to 70, 255, 1,000 and
                                    1,021 rows (run under each width setting: lane-kernel.md); their schedule lines;
                                    ILane.AddWhereEqual / AddWhereGreaterThan against the select of the sum at each width;
                                    a float sum (FloatMode.Fast) against the emitted loops' order written out (EmittedSum);
                                    ILane.Load2-4 / Store2-4 over int and long lanes against the rows' fields; quotients
                                    by 7 and 8, float / int conversions (NaN, infinities, saturation), int fields into
                                    float ones, a float field of an int column and a count of changed cells against
                                    the methods (masked words too); ILane.ConvertToInt32 / ConvertToSingle / Quotient
                                    against the scalar operations at each width; an interleaved job fused with a chase
                                    keeping its emitted loops; reductions over masked words of two tables, serial and
                                    parallel on 1 and 4 threads (ints, a long, a count, float Min / Max: their lanes
                                    carried across words, folded once per table or chunk)
VectorLoops/LaneParityTests.cs      a table of bodies, each as a vector loop and as the plain method, over every pair of values
                                    where the two could differ (ints in byte lanes, patterns, tuples, Vector3's methods)
VectorLoops/LaneSizesTests.cs       jobs of lanes of 1, 2 and 8 bytes and of long lanes beside int ones over the lane
                                    kernel (a saturating add, shifts, selects under one comparison and under masks
                                    combined, byte / sbyte / ushort / short / double / long columns, an int column widened
                                    into longs, components of 8-byte fields used apart with a fused multiply-add and Min /
                                    Max of a double, negated masks as and-nots of byte, ushort and long lanes, selects
                                    under nots alone with their arms swapped, negative literals in every spelling at
                                    their boundaries: -1, -3, -128, -32768; bool columns written from masks
                                    combined, their bytes at 512 bits; a Changed filter's masked words, writes
                                    sparse across words and blocks) against the
                                    methods row by row, bit for bit at every length to 140, 255, 1,000, 1,021, masked words
                                    too; their schedule lines; ILane.Rows against the word's bits at each width and lane
                                    size from any row, Interleaved.Lanes8 / Lanes16 alike; ILane.Keep writing the lanes of
                                    the word's rows at each width and lane size; ILane.AndNot against a & ~b at
                                    each width and lane type
VectorLoops/FieldLaneTests.cs       a statement of one field in the interleaved lanes of several (2 to 4 fields, 4 and 8 bytes), integer steps under
                                    a mask, constants of a constant number of steps, fused products under FloatMode.Fast: against
                                    the method on the rows, with holes, odd counts, NaN and both zeros
VectorLoops/LaneMathTests.cs        the math a vector loop lowers: integer division, a float divided by a power of two,
                                    Pow, the throwing Abs / CopySign / Sign, FloatMode.Fast's forms; the Vector128 forms
                                    against the scalar operations; every 32-bit input under the explicit category
                                    Exhaustive
VectorLoops/LanesTests.cs           Lanes.Compact and Lanes.Selection against a plain walk, every mask shape and length
VectorLoops/RecordEqualityTests.cs  the == and != the compiler writes for a record struct as lanes (floats, enums, nested records, a
                                    singleton's, doubles) against their twins row by row; an Equals written by hand stays the method's
VectorLoops/ReduceAliasTests.cs     a caller's ref that lies in what a pass reads through each kind of parameter (Lookup, World,
                                    Entity, buffer, array, span, tile, in values): the method's result on the rows; which types
                                    keep the vector loop or the run's copy
VectorLoops/ReduceOpTests.cs        every operation of the reductions' table (Kernel/ReduceOp.cs) by lane type and destination (a
                                    caller's number, bool or struct, a singleton, Reduce<T>, a lambda, an element loop's
                                    variable), with holes, against the method on the rows; a caller's ref in a row it reads
VectorLoops/SkippingWalkTests.cs    writes under one condition whose long runs skip vectors no row of which passes, tuned by the
                                    run (lane-kernel.md, "Shape 34" and "Shape 35", RowBlocks' blocks): the lane kernel's and the emitted loops', whole runs and
                                    masked words, sequential and parallel, against their scalar twins for rows that pass never,
                                    always, at random and in bursts, stamps included; the block policy, 0 B
VectorLoops/StaticArrayTests.cs     arrays of static readonly fields in vector loops (constant and counter indexes, foreach, a
                                    table, a helper's private ones) against the method on the rows: changed elements, null and
                                    short arrays, a caller's ref in static memory, when a static constructor runs
VectorLoops/StreamingStoreTests.cs  write-only columns streamed past the last-level cache: the generated text, the schedule
                                    line, the gate, every form bit for bit against the method with the gate on and off,
                                    parallel chunks after a head of rows, Head and Store at any address, 0 B; large copies:
                                    Copy against memmove at every length and offset, Capture / Restore with the gate forced
                                    on
VectorLoops/RecordLoopTests.cs      Emit<T> records of 1 to 4 lanes of 4 or 8 bytes in vector loops against their scalar twins: every
                                    layout, run lengths around each width, pass rates 0 to 100 %, holes, growing lists,
                                    parallel, 0 B
VectorLoops/SeveralChangesTests.cs  several structural changes of a row in one method (one condition, several, a
                                    value per row) against their scalar twins: values, table row order, bounds that throw, 0 B
VectorLoops/StructuralLoopTests.cs  structural changes in vector loops against their scalar twins
VectorLoops/SwitchLoopTests.cs      switch expressions, switch statements and patterns as lane masks against their twins row
                                    by row: NaN, first match, guards, a default section first, narrow lanes, structs,
                                    helpers, a switch that is not exhaustive, parallel, 0 B
VectorLoops/WholeValueTests.cs      whole values of 16, 32 and 64 bytes as one lane per field (lane-kernel.md, "Shape 12"):
                                    flat loops of 8 and 16 lanes per row over int, float and double fields, a row's
                                    component of one field spread over its lanes (LoadRows), the copies and the writes
                                    under a condition that stay scalar (and their reasons), a Vector2's and a Vector4's !=
                                    (the rows compared as they lie below AVX-512), against the methods row by row
                                    bit for bit at every length to 70, 255, 1,000 and 1,021 rows, masked words too;
                                    ILane.LoadRows against each row's value at every n, width and lane type
```

```
tests/EasyEcs.Aot/               published with Native AOT, warnings as errors, and run by CI: no AOT warning and the
                                 native binary passes its checks
  Program.cs                     the battle server (BattleServer.cs), an ordered table, a pair method (and a parallel one
                                 into a Reduce<T>, and one writing both sides, serial and parallel), the prefetching
                                 twins (probes, buffer chases, a parallel probe; the gate forced on against off) and the
                                 generated forms of an [Accumulate] total, a [Drain] pass, a [ForEach(MaxRows = N)]
                                 budget (consumed, and a write following its row) and enum / bool lanes
tests/EasyEcs.Native.Aot/        a world published as a C shared library (Native AOT, NativeLib=Shared, warnings as errors)
                                 and the host programs that drive it through the bindings its build wrote (the bindings
                                 writer, imported from src/EasyEcs.Native/build/EasyEcs.Native.targets); CI publishes it,
                                 checks its 32 easyecs_ symbols and runs smoke.sh
  SmokeWorld.cs                  the world: Move ([ForEach]), Spawn, Tick (the Clock singleton), the Reap and Fail groups,
                                 [ExportWorld] private in a static class (an UnsafeAccessor under Native AOT); the movers
                                 query, the Clock and Unit exported (Unit: a byte enum, a bool, a struct held, an entity, an
                                 [InlineArray])
  smoke.sh                       publishes (unless --no-publish) and builds and runs each host program below in
                                 artifacts/native-abi/smoke-<language>: C (and the header as C++), Rust (clippy clean),
                                 Node (its index.d.ts checked by tsc), Go (gofmt, vet); the published packages the
                                 generated files depend on (bindings/) staged by tools/native/bindings.sh and patched in
                                 for crates.io, npm and the Go proxy; --out / --library run it against another publish
  smoke.rs                       the safe crate: groups, an error's status and message, spawn from slices, get / set as
                                 arrays, runs written in place, the singleton, the mixed layout, a host system (a closure
                                 after Move; its Err and its panic failing the update; removed), a world moved to a thread
  smoke.mjs                      the koffi module: the same, typed arrays for arrays and runs, a host system (its throw the
                                 update's cause), a destroyed world refused
  smoke.go                       the cgo package: the same, a host system (its error and its panic the update's Cause),
                                 goroutines sharing one world
  smoke.c                        every function of the ABI from C, over easyecs.g.h: create, update, groups by name, count, is-alive and
                                 destroy by id, a system's exception as a status and its message, stale world handles;
                                 1.1: sizes, spawn from arrays, get / set by id and as arrays, a run written in place
                                 and the update after it, the singleton, a stale id; 1.2: a host system after Move, its
                                 arguments, a structural call inside its callback and an update from inside it as statuses,
                                 its removal
tests/EasyEcs.Native.Package/    the EasyEcs.Native package as a user gets it (CI)
  package.sh                     packs EasyEcs and EasyEcs.Native into a folder feed, checks the package
                                 (tools/native/check-package.sh), publishes a fresh project referencing EasyEcs.Native
                                 alone (SmokeWorld.cs, PublishAot, NativeLib=Shared) with its own package cache, and runs
                                 smoke.sh's four languages against it and the bindings the packed writer wrote
tests/EasyEcs.Aot.Library/       a library whose [ForEach] callers live in other assemblies (ForeignBodyTests, EasyEcs.Aot)
  Foreign.cs                     components and helpers whose constructors and bodies its generator records
  Regen.cs                       a generic system of the library over an interface the using assembly implements
```
