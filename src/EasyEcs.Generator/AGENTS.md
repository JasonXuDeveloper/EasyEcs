# EasyEcs.Generator: file map

> Read when: reading or changing the generators (`Arity/`, `Declarations/`, `Systems/`, `Native/`), the vector loops (`Kernel/`) or the analyzer (`Analyzer/`).

Roslyn generators + analyzer (netstandard2.0, loaded by every Roslyn host). `audit-generator`, `audit-vector-loops`
and `audit-analyzer` audit this directory; code fixes live in `src/EasyEcs.CodeFixes` (root AGENTS.md).

When you add, rename or delete a file here, update its line (`verify` checks every file is listed).

The files sit in folders by concern: `Arity/`, `Declarations/`, `Systems/` and `Native/` (the generators and the models
they share with the analyzer), `Kernel/` (the vector loops), `Analyzer/` (the rules and their shared detection), `Shared/` (symbols
read once for both). Every file keeps the namespace `EasyEcs.Generator` (`EasyEcs.Generator.csproj.DotSettings` turns
Rider's folder-vs-namespace hint off).

## Analyzer/

```
Analyzer/PairRewrite.cs                  EECS107's fix, read once for the analyzer and its code fix: a search over candidate ids
                                         read through Lookup<T> or a walk of world.Read / Query rewritten as the pair method ([Neighbor] parameters, the cutoff
                                         test returning; a walk of the candidates after the row writing both sides as the method
                                         writing both sides), only when mechanical (the search is the whole body, the pair reads
                                         nothing of it, the generator reads its test)
Analyzer/EasyEcsAnalyzer.cs              EECS002-006, EECS009-024, EECS035-036, EECS054, EECS056, EECS070, EECS072-073 and EECS118 (the
                                         declaration and [ForEach] rules of the range EECS002-EECS140 that are not performance rules;
                                         generators never report diagnostics): DeclarationAnalyzer. Every EasyEcsAnalyzer*.cs
                                         file ends with its area's analyzer (DeclarationAnalyzer, SystemAnalyzer, ...: a
                                         DiagnosticAnalyzer deriving from EasyEcsAnalyzer.Area with the rules it reports), since
                                         Roslyn skips an analyzer only when all its rules are suppressed; Parameters.cs and
                                         Layout.cs feed PerformanceAnalyzer. EasyEcsAnalyzer (static, partial over the files)
                                         holds the descriptors, the checks and All, every area's analyzer (tests, DocCheck)
Analyzer/EasyEcsAnalyzer.Systems.cs      EECS007-008, EECS074-077 and EECS090: systems as declarations (state in a static field, a
                                         reach into another system; an [EcsSystem] that is no ref struct, an instance member, a hook
                                         no signature fits, a system API given a type that is no [EcsSystem], a method named almost
                                         like a hook)
Analyzer/UnusedSuppressor.cs             suppresses IDE0051 / IDE0052 on [ForEach], [EntityMethod], [Drain] and hook methods (called
                                         through UnsafeAccessor; Rider reads their [MeansImplicitUse]) and IDE0060 on the parameters
                                         of a [ForEach] / [EntityMethod] method EECS026 checks (one mistake, one diagnostic)
Analyzer/EasyEcsAnalyzer.Performance.cs  EECS025-028, EECS030-032, EECS034, EECS039, EECS046, EECS052, EECS053, EECS055 (with the
                                         check of EECS056), EECS123 (a cell method's ITileLayers that cannot bound its pass: the
                                         rows outside are not proved blank), EECS131 (a Scratch<T> collection added to and never
                                         cleared; fix: its Clear() before the first add) and EECS132 (a Lookup<T> key probe in a
                                         method of another type: the pass prepares the index only for its own body and its type's
                                         helpers, Symbols.FindsByKey):
                                         code that works but costs (write access that
                                         only reads, unused or per-row lookups in [ForEach] methods and jobs, allocations per
                                         update, per-entity structural changes and counting over queries, creation loops,
                                         Update in a system, a Mut<T> of an untracked component, a Query loop
                                         that only reads, a Set right after a creation, a tracked ref written on some rows only
                                         (through a view's 'ref' field and in view members too), a
                                         method left without a vector loop; EECS025 and EECS053 for the parameters of lambda passes
                                         too); each computes its fix as
                                         diagnostic properties for EasyEcs.CodeFixes
Analyzer/EasyEcsAnalyzer.Native.cs       EECS134-135: an [ExportWorld] method the C exports cannot call (Native/ExportWorlds.cs'
                                         Problem) and two in one assembly (at the compilation's end), only where EasyEcs.Native
                                         is referenced (NativeAnalyzer); EECS136-138 at the compilation's end, over the assembly's
                                         export attributes read and planned by Native/Exports.cs: a type the C functions cannot
                                         carry (Exports.Read's problem), two exports of one C name (Plan's clashes), exports
                                         without an [ExportWorld] method (Warning)
Analyzer/EasyEcsAnalyzer.Members.cs      EECS033 (the generated member a call or a guarded Set says shorter) in an analyzer of its
                                         own (MemberAnalyzer): the rule a project most often turns off is the costliest to run, and
                                         Roslyn skips an analyzer only when every rule it reports is suppressed
Analyzer/EasyEcsAnalyzer.Usage.cs        EECS037-038, EECS040-045, EECS047-051, EECS122, EECS129-130 and EECS139-140: calls and declarations that compile but do not
                                         do what they say (a job's WriteMask, a dropped copy, SetIfChanged that cannot compare, calls
                                         a pass refuses, an index added to while walked, a record key that prints itself, a sliced
                                         filter where every row is needed, the world's own tags written by hand, a ref used after
                                         a structural change, Disable of a component that cannot be disabled, filters no entity
                                         passes, a second group in one filter, an update during a pass; EECS122: a call of a generated entry
                                         point that binds to the method itself because the entry point's namespace is not in scope;
                                         EECS129: a singleton added twice, AddSingleton throwing the second time, fix GetOrAddX();
                                         EECS130: an EntityId's Index stored in a component or singleton; EECS139: a Prefetch as
                                         a statement, which no loop walks; EECS140: a generated member of another component than the
                                         one its name means there)
Analyzer/EasyEcsAnalyzer.Parallel.cs     EECS060-061: code on several threads (a parallel [ForEach] method, the Execute of a job
                                         run by ForEachParallel or ParallelFor) that writes memory every thread shares, a parallel
                                         job's field read after the call; EECS071: System.Random in a [ForEach] method (fix:
                                         EntityRandom); EECS088: two EntityRandom draws of one stream for one entity in pass code
                                         (fix: the next free stream), or a draw in a loop that does not vary its stream
Analyzer/EasyEcsAnalyzer.Parts.cs        EECS062-069, EECS102 (a [Prefab] the generator cannot write), EECS104 (an [OrderBy] it
                                         cannot keep: a key no radix sort orders, box members, interval, margin) and EECS124-127 (a tile
                                         the generator cannot complete, a tile's shape or Beside written by hand, a window it cannot
                                         write, a window written by hand): generated parts (not partial, hand-written members, fields no attribute
                                         combines), hand-written reductions (a kept row: [MinBy] / [MaxBy]), keys and groups the attributes could declare, a wrong
                                         Identity, a setup attribute on a type it does not fit, a managed type without a Nino
                                         formatter (Warning when the code saves what holds it: entity saves write no singletons)
Analyzer/EasyEcsAnalyzer.Forms.cs        EECS080-085, EECS103, EECS108-109 and EECS119 (rows collected and looped over by hand in an OnUpdate:
                                         [ForEach(MaxRows = N)], its fix computed as properties): what the generator declares for code written by hand (a one-entity
                                         job [EntityMethod] writes, a [ForEach] method that destroys every entity it visits: [Consume],
                                         a batch method's vector loop written by hand that the method for one row gets generated,
                                         the walk and Clear of Emitted<T> a [Drain] method gets generated: a foreach or an indexed for, a Warning when the
                                         body could be that method, else an Info with the reason)
                                         and those attributes (and [UpdateInterval]) where they cannot apply (EECS082 is retired)
Analyzer/HandSimd.cs                     EECS103's detection, read once for the analyzer and its code fix: a batch [ForEach]
                                         method whose body is a hand-written vector loop (prelude of streams and broadcasts, one
                                         loop by 1 or by Count, lane-wise operations, a scalar tail) rewritten as the method for one
                                         row (PerRow), which must bind in a copy of the compilation and get Kernel.Vectorize's loop;
                                         v3, a vector loop written by hand over a span inside a method (Loops: the segment and the
                                         plain loop replacing it, kept when Kernel.ElementLoops gives that loop its vector form);
                                         Rewritten: the copy-of-the-compilation check every form shares
Analyzer/HandStencil.cs                  EECS103 v2: a Tile [ForEach] method's stencil of cursor loads (halo, Cast of the out buffer,
                                         a Rows loop of x += lanes, loads at x + dx, CopyTo into the row) as the cell method
                                         (Cell<TCell, TTile>, out TOut: a neighbor per load), kept when Kernel.CellFormOf gives it a
                                         row loop in a copy of the compilation; a ref tile stepped by a walk of Columns(lanes)
                                         and col.Store as the cell step (out TCell), when its value is +0 on blank cells; a
                                         Ground<TTile>'s literal width read from TTile; the fix is v1's PerRow
Analyzer/EasyEcsAnalyzer.Parameters.cs   EECS086, EECS087, EECS089, EECS128: a [ForEach] method doing by hand what a parameter does per
                                         chunk (a singleton reset by system code and accumulated row by row: Reduce<T>, reported
                                         at the end of the compilation; other entities read through the World: Lookup<T>; records
                                         appended to a singleton's list: Emit<T>); a total kept across passes and added to row by row: Reduce<T> of an
                                         [Accumulate] singleton (a Warning; the fix for a singleton that reduces or a plain struct of numbers, none for
                                         a positional record);
                                         no fix for a reset total (the reset, the readers move too); EECS128: a Reduce<T>'s Value
                                         read as the total (a chunk's partial result), read by PartialReads
Analyzer/EasyEcsAnalyzer.Layout.cs       EECS091 (compilation end): a component of 32 bytes or more whose fields no frequent
                                         [ForEach] pass touches are half of it (ColdFieldPasses: the fields each pass names,
                                         collected from AnalyzeBody; components EECS055 already advises to split are left to it)
Analyzer/EasyEcsAnalyzer.Lambdas.cs      EECS095-097 and EECS133: a lambda pass the generator cannot compile (Error, it would throw; the fix
                                         passes captured values before a static lambda), one run through its delegate (the fix
                                         makes the private member internal), one left without a vector loop (Info, Kernel's reason); EECS049 for a
                                         lambda pass whose own filters no entity passes; EECS133: an IForSpan job that is one element loop, whose
                                         lambda pass gets a vector loop (LambdaPass.FromJob; fix: the lambda pass, the job's
                                         declaration deleted)
Analyzer/EasyEcsAnalyzer.Views.cs        EECS098-101: an invalid [View], a component reached twice through views, a view member
                                         that reaches beyond its entity, a view built by hand (fixes: the view as the parameter,
                                         entity.AsX()); EECS053's check in view members; EECS025 (compilation end) for a view's
                                         'ref' field no code writes through (fix: 'ref readonly')
Analyzer/EasyEcsAnalyzer.Records.cs      EECS092 (compilation end): an Emit<T> whose Emitted<T> no code of the compilation clears
                                         (a public record type of a library is left to the assemblies using it)
Analyzer/EasyEcsAnalyzer.Pairs.cs        EECS105-107: a pair method that cannot run per pair (Error), one whose cutoff test the
                                         generator cannot read (every pair runs), a neighbor search written by hand (a Warning
                                         with PairRewrite's fix when mechanical, else Info: the grid's upkeep goes with it)
Analyzer/EasyEcsAnalyzer.Tiles.cs        EECS115-117, EECS120-121: a tile step the generator cannot write (Symbols.StepProblem, with
                                         Symbols.LayerProblem: a Layer of another tile than the ground's, past its layers, or
                                         without a ground cell; Write on a tile
                                         taken by value, Sweep read on one, ColdStart outside a [GaussSeidel] step's ref tile: Error), a second buffer and its plain commit written by hand where the
                                         tile could step itself (compilation end, Warning; StepRewrite: the step method's rewrite
                                         to a ref tile writing Write(row), the fix's properties), a Min / Max relaxation stepped by Jacobi
                                         that [GaussSeidel] would settle (Info, fix: [GaussSeidel] when the key colors the tiles),
                                         a tile load the generator cannot check once (Info: TileLoad.Read's reason), a buffer no method
                                         writes copied over a tile's cells (compilation end, Warning: what a commit leaves once its
                                         step is by ref; sizing it with SetCount as a statement, Clear or EnsureCapacity is no write)
Analyzer/EasyEcsAnalyzer.Fusion.cs       EECS093-094: two passes over the same rows that almost share one walk (the reason
                                         Fusion.Problem gives), a FusionMode.Require method left apart (Error)
Analyzer/Uses.cs                         whether a use of a value may write it (EECS025's conservative read/write test)
Analyzer/Threads.cs                      EECS014's check: does a structural call in a delegate handed to another thread race;
                                         the writes of code on several threads that reach shared memory (EECS060, EECS061)
Analyzer/BodyFacts.cs                    the analyzer's per-compilation cache of what a [ForEach] method's body allows (IsStable,
                                         OnlyIdentifies, ParallelProblem), read by several rules per method
```

## Arity/

```
Arity/ArityGenerator.cs  T1..T9 families of EasyEcs.Core (and EasyEcs.Native's ExportQuery<T1..T9> attributes; Entity.Set/Remove, World.CreateEntity/CreateEntities/
                         DestroyAll, Instantiate with components, IForEach/IForEachEntity/IForEachBatch/
                         IForEachMasked (FoldWords: what a job's masked words carried, folded by MaskedRuns once per
                         table or chunk, which calls it before the first word too), ForEach/ForEachEntity/ForEachBatch/ForEachMasked/ForEachParallel/
                         ForEachEntityParallel/ForEachBatchParallel with their row loops, CollectIds,
                         ForEachCollected (MaxRows: ids collected, the job run on copies outside any pass, Entity.RunCollected),
                         Query/Count/Any, QueryItem/QueryEnumerator, Filters.g.cs: QueryFilter.WithAny /
                         ChangedAny / RemovedAny and their attributes), one template each; World.Lambdas.g.cs:
                         World.ForEach / ForEachParallel(values..., Delegate), the calls lambda passes intercept;
                         PrefetchedEntities.g.cs: World.Prefetch<T1..Tn>(entities) and the loops it returns;
                         EntityListWalks.g.cs: the same over an EntityList (list.Prefetch<T1..Tn>()) and
                         its PrefetchedEntityList<T1..Tn>; EntityListPasses.g.cs: EntityList.ForEach(values..., Delegate),
                         the call list passes intercept, and the runners that take their job (hidden from IntelliSense)
```

## Declarations/

```
Declarations/Views.cs               what a [View] is, read once for the generators and the analyzer: Fields ('ref', 'ref
                                    readonly' and Mut<T> fields of components), Problem (EECS098's reason), Overlap (EECS099:
                                    a component reached twice through views and parameters)
Declarations/ViewGenerator.cs       [View] -> entity.AsX() / TryGetX(out x) (a view parameter is SystemGenerator's: the job
                                    builds the view over the row, a Mut<T> field over the run's change-tick column)
Declarations/Prefabs.cs             what a [Prefab] declaration is (Fields, Problem: EECS102's reason), read once for the
                                    generator and the analyzer
Declarations/PrefabGenerator.cs     [Prefab] -> a part of the struct: static readonly Prefab Prefab built once from the field
                                    initializers (one Set per nine components) and the constructor they need
Declarations/ComponentGenerator.cs  C# 14 extension members per component / singleton: entity.X (ref T; ref readonly for
                                    tracked or indexed), HasX, TryGetX, GetOrAddX, SetX(ctor args), SetXIfChanged, RemoveX,
                                    tags IsX,
                                    world.XIndex, singletons world.X / HasX / GetOrAddX / SetX / RemoveX, query items
                                    an EntityList walk's element target.X / HasX / IsX / TryGetX / WriteX (ListedEntity),
                                    item.X per Query<T1..Tn> shape the code calls, TypeRegistry registration (OrderBy<T, K>
                                    for [OrderBy]); classes carry [GeneratedCode("EasyEcs.Generator")], so Symbols.IsGenerated
                                    lets the analyzer and SystemGenerator treat SetX / GetOrAddX / RemoveX as structural
Declarations/PartGenerator.cs       [Sum]..[Any], [MinBy]/[MaxBy], [LookupKey]/[UniqueKey] (SlotsPerAxis: IDirectMapped<K>.Slots /
                                    SlotOf), [Group], [OrderBy], [Tile] -> a part of the partial struct (IReduction<T>, IIndexed<K>.Key,
                                    IGroup.Group, IOrderKey<K>.OrderKey / BoxPoint, ITile<K> with the shape and the inferred Beside); a
                                    struct declaring ITile<K> without those attributes and without Beside gets Beside alone (stage
                                    TileParts); Declarations/Parts.cs: the models and Problems read once for the generator and the analyzer
                                    (other generators read keys, tiles and groups through Symbols)
Declarations/TileParts.cs           a tile's key and a window's key read once for the generator and the analyzer: BesideAxes /
                                    Beside (an int key, members X / Z / Y; a 2D (X, Y) key refused: EECS124), WindowAxes / SlotOf
                                    (each coordinate masked, row-major; EECS126), and the recognizers of hand-written ones
                                    (ShapeValue, SameBeside, HandWindow: EECS125, EECS127)
```

## Kernel/

```
Kernel/Kernel.cs    a per-entity [ForEach] method as a Vector<T> loop (enums as their integer's lanes, a bool
                    component of one field as 1-byte lanes read as a mask, a tag as a filter with no lanes;
                    ++ / -- as a value (Step); a ref singleton or a caller's ref value (a number, a bool, a
                    struct of them) written only as reductions, folded once per run (RunningTotals, Summed); a [MinBy] / [MaxBy] kept row as the best key and
                    its row per lane (KeptReduction, KeptRowWrite); Kernel.Vectorize: the loop, or the
                    reason EECS055 / EECS056 report, as a ScalarReason: fixable or inherent; a lambda pass's
                    body through the same Translate, with its Lane);
                    Kernel/ReduceOp.cs: the table of the reductions' operations (sum, product, and, or, xor, Min, Max:
                    identity, step, fold, how code writes each), read by every place that reduces, the analyzer's too;
                    Kernel/Kernel.Unrolled.cs: loops of a constant trip count of at most 16 steps (a for from a
                    constant by 1 to a constant or a static array's declared length, a foreach over an inline
                    array or such an array), a helper's too, translated step after step,
                    the counter a constant per step, each step's names those of the first; an [InlineArray]
                    field as one lane per element (Paths), read at a constant or the counter; a component of
                    more than 4 lanes holding one takes only the flat loop (Code.FlatOnly: its masked words the
                    flat loop's masked form where a row is a power of two of 4- or 8-byte lanes, else the method;
                    SystemGenerator.MaskedFlat); the reasons a loop stays scalar and the 32 locals the JIT inlines (FitUnrolled);
                    Kernel/Kernel.Narrow.cs: byte / sbyte / short / ushort lanes (int values followed as low bits and an interval, saturating idioms, the wrapping or saturated chain nothing reads dropped: Body.Prune; a cell's X exact while the row fits the lanes: Code.IndexTop, which the pass checks); Kernel/Kernel.Struct.cs:
                    struct values (Vector2/3/4 fields, new T(...), with) as one vector per lane, a vector type's == / !=
                    the and of its fields' equalities / the or of their inequalities (VectorEquality, shape 32);
                    Kernel/Kernel.Wide.cs: components of up to 16 words, two forms each emitted where it pays (its
                    own gate): AVX-512 (fields gathered by a pruned permute tree) and ARM64's 128 bits (4 rows
                    per vector, one NEON TBL per field over up to 4 registers, a TBX per written vector:
                    Interleaved.Pick / PickInto); lines marked per width, kept or dropped by SystemGenerator;
                    masked words too (lane writes keep the rows that do not pass, each vector of rows stored
                    whole; MaskedFits counts the locals per width); SimdMode.Require opens every form;
                    Kernel/Kernel.Pairs.cs: lanes of two sizes (int rows summed into a long, float into a double) as
                    pairs of vectors (WidenLower / WidenUpper), every lane bit-exact; four times as wide stays scalar;
                    Kernel/Kernel.Views.cs: a method taking views desugared before translation (view fields as
                    parameters, view members inlined by Kernel.Inlining's Inliner) as a static local function
                    bound in a speculative model of the body, or the reason it stays scalar;
                    Kernel/Kernel.Inlining.cs: the user's own calls inlined before translation (static and extension
                    methods, C# 14 extension members, struct methods, properties and indexers, local functions, whose
                    source is in the compilation or whose assembly recorded the body (Kernel/Recorded.cs, bound in a
                    speculative model of the calling method, its placeholders declared at the method's end):
                    Callees reads each callee once per compilation, syntax
                    refusals first; Inliner / Rewriter: parameters bound to the caller's variables or locals,
                    early returns as a flag, a value as one expression or a local assigned before the
                    statement), bound in a speculative model of the method body; a call left gets its reason
                    (ReasonForCall: virtual, an interface's, a delegate, another assembly, recursive, what its body
                    holds) for EECS055 / EECS056;
                    Kernel/Kernel.Lookups.cs: reads of other entities through Lookup<T> (lookup[id], Read, Has, at an
                    EntityId of the lanes) gathered per vector from the one table they live in, the vector's
                    rows sent to the method when they live in several, with a backoff; only for SimdMode.Require (D131);
                    the chases of the rows ahead prefetched behind the job's gate (Code.Prefetched);
                    Kernel/Kernel.Neighbors.cs: a pair method's pair mode (a [Neighbor] component as uniform values
                    broadcast per neighbor, the body masked by the cluster's passing lanes; a write of the
                    neighbor, a method writing both sides included, keeps the pairs one at a time) and the
                    cutoff's text (ScalarOf);
                    Kernel/Kernel.Structural.cs: a structural change of the row's entity under a condition (marked
                    rows, applied in bulk after the pass: Code.StructuralChanges; several under one condition row by
                    row, several conditions or a row's value by running the method again on the marked rows,
                    "Replay", with SimdMode.Require; a destroy asks World.DestroysAlone before the pass,
                    Code.CountsRows) and Emit<T> records of one
                    to four lanes, the entity's id among them (Record, RecordPaths; Code.VectorTail: every row takes the vector form);
                    Kernel/Kernel.Streams.cs: the columns a loop writes without reading (WriteOnly, read off the
                    loop's text: Code.Streamed, FlatCode.Streamed) and the streaming loop's text (Streaming:
                    their loads dropped (Unloaded, which element loops and cells use in the cache too), their
                    stores StreamingStores.Store);
                    Kernel/Kernel.Cells.cs: a cell method's body as an element loop over a row (CellFormOf: each
                    constant offset of each input (its cells, then its layers: Symbols.CellInputs) a stream, each out cell a written stream, X the index's
                    lanes, Y / Z and the other parameters values; or the reason EECS055 / EECS056 report);
                    Kernel/Kernel.Blank.cs: the proof that lets a cell pass skip a row (ConstantOnBlank: a constant
                    evaluator over the bound, inlined body, the driving cells 0 and the rest unknown; the out
                    cells the same whatever the rest holds and each result field kept by its operation's
                    identity, or the proof fails and every row runs);
                    Kernel/Kernel.Loops.cs: element loops, the for / foreach loops over spans and buffers inside a
                    method or a lambda pass (ElementLoops: each loop's vector code or its ScalarReason; a
                    for-loop indexing its spans at its counter or a constant from it (s[i - 1]: a stream
                    per offset; a span written and read at another offset stays scalar), the counter also
                    read as a value (lanes of
                    the indexes, WideIndex for 8-byte integers), a bound the loop does not write; variables of
                    the method written only as reductions (ReduceOp.Of: Lane.Sums, Kernel.Summed's
                    reductions folded into the variable; Shared: a ref one tested against what the loop reads); the body desugared into a static local function
                    whose ref parameters are the elements (Lane.Streams), bound in the loop's place, its
                    calls inlined, and translated by Kernel; break, return, nested loops and other writes of
                    the method's variables stay scalar, the last (and the index inside another index)
                    unless only a cold branch holds them; WalksElements: the loops EECS055 reports, not a vector
                    loop written by hand, not one holding another loop);
                    Kernel/Kernel.Switches.cs: patterns and switches as lane masks (relational, constant, and / or /
                    not, property, positional, tuple, type and var patterns; a switch expression first match
                    wins from its arms' masks, the lanes no arm matches sent to the method; a switch statement's
                    sections under the lanes their first matching label takes, the default section's wherever
                    it stands), their reasons (a subject no lane holds, a list pattern, a switch over a call on
                    a struct: the split), and the inliner's lowering of a switch statement that returns;
                    Kernel/Kernel.Random.cs: EntityRandom draws of the row's entity (Bits, Float, Chance, Range; the
                    instance form and the static one over a uniform seed and tick, a uniform stream) as RandomLanes calls
                    of the loop's width, an int Range's lanes with max < min sent to the method;
                    Kernel/Kernel.Tables.cs: a uniform [InlineArray] (or static array) of at most 16 elements of 4-byte lanes read at an
                    int of the row (a column per field loaded once per run, TableLanes.Pick per read, an index outside
                    sent to the method);
                    Kernel/Kernel.Arrays.cs: static readonly fields and the arrays in them (D192): an element at a
                    constant broadcast once per run, at a loop's counter broadcast in place from a ref to the first
                    element, at an int of the row a table; the length each array needs, tested once per run
                    (Code.Arrays, else the method row by row); a type's static constructor kept to the time the first
                    row runs it;
                    Kernel/Kernel.PerLane.cs: math with no vector form (or none bit-exact) as LaneMath.PerLane calls,
                    behind the gate of PerLaneWork vector operations per call (SimdMode.Require opens it);
                    Kernel/Kernel.Deconstruction.cs: a deconstruction (D193): the value read once as a pattern's subject,
                    each part (a tuple's element, the member a Deconstruct sets) to its target, all read before any
                    is written; Deconstructs, which a positional pattern reads too
Kernel/Recorder.cs  what this assembly records for the generators of assemblies referencing it (source output,
                    one file per source file): [assembly: ConstructorFields] per public constructor
                    of a public struct (the member each parameter sets, or the reason), [assembly: InlineBody]
                    per small public helper taking and returning values (static method, struct member,
                    accessor with a body: the body with names qualified, this as @this, hidden fields as
                    placeholders __EasyEcsAccessor{i}, hidden static helpers as local functions
                    __EasyEcsHelper{j}; or the reason)
Kernel/Recorded.cs  those facts read back per referenced assembly (cached on its symbol): Constructor, BodyOf,
                    Parse (placeholders annotated with their field), AccessOf / FieldOf (a placeholder's field,
                    which Kernel reads as a lane or, uniform, through an [UnsafeAccessor] extern of the job);
                    Assignments: what a constructor of this compilation sets, read once for Kernel.Struct and
                    the recorder
```

## Native/

```
Native/ExportWorlds.cs     what an [ExportWorld] method (EasyEcs.Native) is, read once for the generator and the analyzer:
                           IsExportWorld, Problem (EECS134's reason), Reachable (a direct call, else an UnsafeAccessor
                           naming its class)
Native/Exports.cs          what [assembly: ExportComponent<T>] / [assembly: ExportQuery<T1..Tn>] (EasyEcs.Native) declare,
                           read once for the generator and the analyzer: Read (an attribute as an equatable Export: kind,
                           C name, types, EECS136's problem; indexes and groups through Symbols.IndexedKey / IsGrouped,
                           as a generated part adds them), Snake (a type's C name), Plan (the functions written: each
                           query, each component once under its own or its type's name, clashing keys left out: EECS137),
                           Key (a component's name, a query's {name}_run; its host systems' callback {name}_system_fn
                           a key too)
Native/Bindings.cs         what the bindings writer (src/EasyEcs.Native.Bindings) needs, read once for the generator and the
                           writer: Functions (every C function, fixed and each export's, with its C parameters and the body
                           its generated method calls: the one list WorldExports and the model are written from), Column
                           (a query's column: name and struct), Shapes (an exported type's fields by C type: scalars, an
                           enum's underlying type, an EntityId's uint64_t, fixed buffers and [InlineArray]s, structs it
                           spells out, bytes for the rest), Model (the text the generator writes as
                           EasyEcs.Generated.WorldBindings.Model, format 2: functions, exports, each query's host
                           systems' callback type, structs before their holders)
Native/NativeGenerator.cs  [ExportWorld] -> EasyEcs.Generated.WorldExports: one [UnmanagedCallersOnly(EntryPoint =
                           "easyecs_...")] method per function of the ABI, each a line calling EasyEcs.Native.NativeExports,
                           the method as a type argument (a private struct implementing IWorldFactory); no unsafe code.
                           Beside them the exports' functions (a component's get / set / remove / get_many / set_many, a
                           singleton's get / set, a query's spawn / runs / add_system), one line each with the C name last; a
                           query's columns, CreateEntity per row and Reserve in a private struct implementing INativeQuery;
                           easyecs_size_of's table in Layout (INativeLayout). Stages ExportWorlds (per method),
                           ExportWorld (the compilation's one valid method, else nothing), ExportDeclarations (each
                           [assembly: ...] list's exports and their types' Shapes, bound alone), Exports (the plan) and
                           BindingsModel (the plan with the shapes: EasyEcs.Generated.WorldBindings, its own source
                           output, so an edit of a field writes the model and not the exports)
```

## Shared/

```
Shared/Symbols.cs         symbol checks shared by generator and analyzer
Shared/BodyMemory.cs      what a method's body (and its helpers) reads, beside its parameters, that a caller's ref may lie in:
                          static fields, tested once per run by address, and components read through any Entity, for which
                          the method runs through the ref (Unlocated)
Shared/Code.cs            tiny string helpers for the generators' templates (List, Lines, TypeParams); Aliased: a generated
                          file's BCL names through its alias block, then Tidy's passes
Shared/Tidy.cs            the last passes over a generated file's text, IL unchanged: the other types it names twice or more
                          through aliases (Types: where a name's position proves it a type), and the parentheses precedence
                          does not need (Parentheses, outermost pair first), in collections kept per thread (Scratch); Chars:
                          the thread's one buffer a file's text is written into (Code.Aliased)
Shared/EquatableArray.cs  array with value equality (generator models cache between edits)
Shared/Polyfills.cs       IsExternalInit (records) and System.Index (list patterns) for netstandard2.0; do not delete
```

## Systems/

```
Systems/SystemGenerator.cs            [ForEach] -> struct jobs (per entity or per run of rows; EmitInPlace: a run whose rows hold
                                      the caller's ref value, LaneKernel.Holds, runs the method through it; Direct: no copy, as no run can tell
                                      (Symbols.Unlocated); INoStructuralChanges when
                                      the method cannot change structure; Parallel -> chunked jobs; [Changed<T>] /
                                      [Removed<T>] -> Since(LastRunTick + 1) and a read of T; Mut<T> -> a write stamped per
                                      write; Slices -> the slice of the run; ChunkSize -> the chunkSize argument; Lookup reads at an id of an in component, key probes (TryFind / Find / Count at an in component's key) and reads at the ids of an in buffer's elements (Chases), no vector loop -> a twin job (Job{i}Chases) over runs of rows prefetching each chase's stages k rows apart (records 2k and rows k ahead; probes by the index's representation), which the pass runs past the last-level cache (EmitChases, EmitPass; parallel: the twin is a batch job per chunk, ForEachBatchParallel); [Consume] -> DestroyAll of
                                      the filter after a pass without structural changes, a destroy per row otherwise; MaxRows -> world.ForEachCollected
                                      over the method's IForEachEntity job (no vector loop, chase twin or fusion);
                                      [EntityMethod] -> the IForEachEntity job and an entry point Owner.Method(entity, values)
                                      over entity.Run; [Drain] -> an IDrain<T> job run by
                                      Emitted<T>.Drain (stage DrainMethods, joined to the methods of the updates); a ref Tile -> a stepping pass (the method's colors struct, TileSteps.Of per pass, Enter / the sweeps / Leave per tile, a walk per color until Next: the tiles that woke when the pass sleeps and the method has no filter of its own, through the job's ITileStep.Step, else the query; the wakes of what else it reads; a write of its cells); a closed Tile of any kind -> TileCells.Pool in a module
                                      initializer of the type's file (__TilePools: the pool of the cells' buffers sized from the shape); [EcsSystem] -> the code struct __X_SystemCode (hooks, then the
                                      methods in declaration order; [UpdateInterval] -> its Interval / Phase), and per
                                      assembly the set __EasyEcsSystems: one Add per system and per closed generic system any
                                      API names (AddSystem<G<P>>, [UpdateAfter<G<P>>], ...), a switch per hook; no system
                                      needs partial, its methods are reached through UnsafeAccessor);
                                      Systems/SystemGenerator.Fusion.cs: pass fusion, consecutive [ForEach] methods of a system as one
                                      walk (one fused job per group: per row, per block of FusedBlock rows, per word of a
                                      masked walk) and pairs of systems declared or ordered one after the other as one job
                                      (__A__B_Fusion, run by the set's RunFused switch when both are adjacent, enabled and due); a walk with a chasing
                                      method gets a twin walk (..._FusedNChases) of its methods' twins, picked past the cache;
                                      WithSharedWalks: a group's inlined lane walks share one runner's InlinedWalkOperations;
                                      the type models (systems, other types' [ForEach] / [Drain], [EntityMethod]) are built from
                                      declarations alone by the transform of the node holding the type's first attribute (no
                                      Collect); entry points are source output calling a partial pass whose body the
                                      implementation output writes;
                                      Systems/SystemGenerator.Kernels.cs: what a method's body decides (vector loop, stable, parallel,
                                      identities, a Lookup's key, chases, pair job, out of line, fusion side: BodyModel) in
                                      stages only implementation output reads (ForEachBodies, DrainBodies, EntityMethodBodies,
                                      put back into each type's model by SystemCode / ForEachCode / DrainCode / EntityMethodCode),
                                      so an IDE typing never binds a body and a body's edit changes no source output;
                                      Systems/SystemGenerator.Loops.cs: the loops of a job's Execute Kernel translated (each width's
                                      vector loop, the flat loops, the vector tail), in Execute while it declares at most 32 IL
                                      locals (Locals counts them), else each in an AggressiveInlining method of the job (D135);
                                      MarkBits: a structural change's mask written into its ballot (a mask or bool local read
                                      only there), a masked word's passing lanes anded as bits after it (`pass >> i`), so
                                      the mask stays a k register with AVX-512; SkipByBits: a masked loop whose passing lanes
                                      only its skip reads tests the word's bits of the vector's rows (`(pass >> i) & lanes`);
                                      MaskedFlat / FlatLoops' masked form: a whole value's masked words over its flat loop
                                      (shape 30: a vector of several rows skipped on their bits of the word and its stores
                                      kept under Interleaved.RowLanes32In512 built in the select, a vector of one row or part
                                      of one skipped on its bit and stored as computed); a flat loop's Selected512 form
                                      (shape 32: a whole value written under a condition, several rows a Vector512, each
                                      written column stored under its select by Interleaved.StoreSelected, AVX-512 alone);
                                      Code.Skip: a vector whose rows none passes skips its stores (shape 34): a method writing
                                      several lanes a row (SkipsWide) tests every vector, whole runs and masked words,
                                      before the loads the mask does not read (TestFirst); one writing one lane finds
                                      the next vector that passes in a loop of its own in whole runs (SkipTest), then
                                      runs a block of vectors untested (LaneKernel.NextBlock), and tests no masked word;
                                      the lane kernel's: PassingText, Core's RunSkipping;
                                      Code.Whole512 (a vector type's equality): whole runs take the Vector512 loop alone,
                                      masked words every width, the method's rows stepped by ref (SystemGenerator.cs'
                                      SteppedRows), and a pass of its own runs the method's own job (Job{i}Rows) where
                                      its Vectorizes (Vector512, Interleaved's 512-bit form) is false (EmitPass);
                                      Code.RowTest (a != of two whole columns of floats, the skip's condition alone,
                                      shape 33): Vectorizes holds with Vector256 too, and below the Vector512 loop a
                                      whole run compares the columns as they lie (RowTest: two or four rows a Vector256,
                                      EqualsAll), skips a vector of equal rows and runs the method on a block of rows
                                      untested from any other (Core's RowBlocks walks the blocks), in the job's NoInlining
                                      __Block (RowBlock: the method's rows stepped by ref) or, where a sample of the block's
                                      rows says they mix, __Mixed (MixedRows: the Vector<T> loop, no vector tested; shape 35);
                                      BlockMethod writes both, passing the names of Execute they use;
                                      Carried / CarriedWords / FoldWordsText: a masked word's reductions (not a kept row,
                                      nor one sum, whose fold costs what carrying it does) go after each word's loop into
                                      the thread's object of the job's type with one operation of the fold's (__Carried, a
                                      [ThreadStatic] made once: __carried.__w1_0In512 += __a1_0; the job's first word
                                      copied: its flag __words), folded once per table or chunk by __FoldWords through
                                      IForEachMasked.FoldWords, which MaskedRuns also calls before the first word (taking
                                      the thread's object), a fused walk calling its members' (FoldsWords; shape 31);
                                      StreamLoop: a NoInlining method of the job (__Stream) streaming the write-only columns,
                                      called once per run past the last-level cache (StreamingStores.Pays);
                                      Systems/SystemGenerator.Lanes.cs: a flat job's lane kernel (owner L33): LaneStepOf decides
                                      the shape from Kernel.Code alone (below, "The lane kernel's shape"; a fused group's
                                      share of the runner's inlined walks: SystemGenerator.Fusion.cs, WithSharedWalks), StepText writes the
                                      step over LF / LI (loads, stores, constants as __kN, uniforms by name, a masked word's
                                      writes as Keep<M>; Compared: selects under one comparison as the fused members, Min /
                                      Max, square roots, a comparison's count; SelectTrees: masks combined as trees of those
                                      selects, the 512-bit form, WithVectors the other widths' form, the masks as vectors;
                                      BoolBytes: a bool column written once from masks combined is its bytes in the 512-bit
                                      form, the masks a select of 1 and 0 the trees take, a read after the write the written
                                      bytes' comparison; MasksInTheirLanes: a mask local only casts back to its lanes read
                                      kept in those lanes, the casts dropped; KeptSelects: a kept select of the vectors' form
                                      under LaneKernel.Passing; MostlyUnsigned: the steps walking UnsignedForms; a
                                      Maybe<T>'s presence as SelectPassing / AddWherePassing, its lanes and column fields of
                                      __Lanes), PassingText the search of ILaneSkips4 (a step whose every write is under one
                                      comparison, 4-byte lanes, not interleaved), WalkText the walk around it (the uniforms and
                                      constants broadcast before its loop, the column refs ref locals: ColumnLocals),
                                      EmitLanes the job's __Lanes struct (the column refs, the uniforms' scalars read in
                                      Execute, one ILaneWalk4.Walk) and Execute's call of LaneKernel.Run / RunFlat /
                                      RunMasked / RunVectorT (a float sum's widths; RunInlined / RunFlatInlined /
                                      RunVectorTInlined for a walk the runner can inline:
                                      InlinesWalk, below), the rows after it the method's;
                                      every other shape keeps EmitLoops' loops per width;
                                      Systems/SystemGenerator.Cells.cs: a cell method's pass (Cell<TCell, TTile> inputs of one tile, the
                                      first driving the walk, the others sampled; Layer<TCell, TTile, TLayer> inputs after them, the
                                      tall tile's layer under a ground's row: its row at (TLayer.Index, z), its exchange that layer
                                      alone, ExchangeLayer; out cells and ref Reduce<T> results per tile;
                                      an out of the driving cell's own type steps its tile: ref Tile, each row written through
                                      Write(row), the second buffer swapped in, no Mut and no commit: Symbols.IsCellStep);
                                      the job handing it a Tile per input and a Mut per out buffer and result) in place of its accessor: the halo (a NoInlining {Name}_{index}__Exchange{k} per input, so the inliner's budget is left for the rows; a cross stencil of one 2D cell type whose rows are whole vectors reads it in place instead, behind TilePlane.Fits: Tile.Plane, rows through Row / RowBeside, shifted loads through PlaneLoads), the shape's constants and offsets read once, the walk as plain loops over the words of rows (TileRows.RowsOf), bounded with the exchange to the layers of an 'in T' ITileLayers component where the pass may skip rows (Symbols.TileLayers; else EECS123), a stepped tile's buffer checked once (JacobiNext),
                                      the out buffer sized and filled with what the method computes on Cell.Blank (the rows the
                                      walk skips; once per system, in the static readonly fields of {Name}_{index}__Blank, when
                                      the method takes nothing besides its cells and out cells), the rows its offsets read (every row when it reads X, Y or Z, or takes
                                      several cells), each row's vector loop inline (ElementLoops at 512 / Vector<T> / 128
                                      bits, parameters __arg{n} so no name of the method's meets the loop's; a result per tile's
                                      accumulators started before the walk and folded after it, per width: Hoisted), then the method itself (an UnsafeAccessor,
                                      {Name}_{index}__Cell) on the cells left; the schedule line;
                                      Systems/SystemGenerator.Elements.cs: a method left scalar (a batch method's loops over its rows
                                      too) whose loops over spans have vector forms (Kernel/Kernel.Loops.cs) copied into the generated
                                      file (BodyCopy, #line to the user's file) in place of its UnsafeAccessor, its type's
                                      private static helpers and fields reached through UnsafeAccessor externs of its own
                                      (BodyCopy.Accessors), each such loop preceded by a call of its NoInlining local function
                                      (__Elements{k}: whole vectors from the index given, a sum's lanes folded into its
                                      variable, the index it stopped at returned to the loop as written; a form with cold
                                      branches is entered again after the elements the loop as written ran, ColdRows.Stop, and a span too short for it or
                                      whose rows rest runs the loop as written uncut: Pieces; asked before the method where its one loop walks a
                                      whole span parameter, Asked: {Name}_{index} then calls {Name}_{index}__Vectors, the copy, or
                                      {Name}_{index}__Method, the method itself), a for-loop's under its
                                      bounds and alias guard (__Apart), each stream from its element at the index plus its
                                      offset; a lambda pass's body the same way (WithElementLoops); a line per loop in the
                                      schedule
Systems/SystemGenerator.Pairs.cs      a pair method ([Neighbor] parameters, PairModel): the pass (world.ForPairs), the order
                                      struct (the Hilbert key of the compared component over the two or three axes the test names, its coordinate over one), the job
                                      (the cutoff from the test, per row or one; Width; Rows: the method per pair, over the row's
                                      list of neighbors when the run carries one, a Mut<T> over the run's change-tick column;
                                      Vectors: a cluster's lanes against each neighbor through Kernel's pair mode, under its
                                      gate; Reduce<T> results after the pass, a parallel job's Merges / Merge of its chunks; a
                                      method writing both sides, IsSymmetric: each unordered pair once, the half of a table
                                      against itself, IPairJob.Symmetric)
Systems/PairForm.cs                   what a pair method is, read once for the generator and the analyzer: Problem (EECS105's
                                      reason; IsSymmetric / BothSides: a component by 'ref' of the row and of the neighbor, the
                                      method writing both sides of each unordered pair, and what that form refuses), ReadCutoff (the distance test: dx * dx sums, DistanceSquared, LengthSquared, and the
                                      cutoff: values, singletons, the row's in components, as C# the pass computes once; EECS106's reason, a failure included), HandWritten
                                      (EECS107: a loop over other entities, read through a Lookup<T> of the row's component or walked as a query of the World,
                                      testing their squared distance)
Systems/Fusion.cs                     the fusion rule read once for the generator and the analyzer (FusionSide: what a method
                                      reads, writes, filters and blocks it; Fusion.Problem: why two passes cannot share a walk)
Systems/SystemGenerator.Lambdas.cs    lambda passes: world.ForEach / ForEachParallel(values..., static (ref P p, ...) => ...)
                                      -> an interceptor per call ([InterceptsLocation], one file per source file in the namespace
                                      EasyEcs.Generated) running the job a [ForEach] method with the lambda's parameters and body
                                      gets, list.ForEach(...) over an EntityList too (ForEachModel.Listed: the scalar job, no
                                      vector loop, prefetch or fusion) (body copied with names qualified and constants inlined; the static delegate per
                                      row where it cannot be: EECS096); its calls and the tile loads are bound after their syntax
                                      provider (SystemGenerator.BoundLater), so an IDE that skips their output never binds them;
                                      world.ParallelFor(ref items, values..., static (ref T item, ...) => ...) -> an IForSpan<T>
                                      job (EmitBufferJob) whose chunk loop is the vector loop of the element as one column
                                      (Kernel.VectorizeElements)
Systems/SystemGenerator.TileLoads.cs  tile loads checked once per loop: c.Load128 / Load256 / Load512 / LoadVector(x + k, dy, dz) in a
                                      proven column loop -> an interceptor per loop and offset (one file per source file in
                                      EasyEcs.Generated, implementation output): Covers, the loop's first and last column against
                                      the padded row in constants the JIT folds, then a load at one zero-extended index off the
                                      row's first halo cell (the cursor's indexer checks dy, dz); else the cursor's checked load
Systems/TileLoads.cs                  what a tile load the generator checks once is (TileLoad.Read: the loop declaring the
                                      column's variable, an int from a constant, its bound (a constant or the cursor's shape),
                                      a positive step, the variable written nowhere else, no function between loop and call;
                                      else the reason it is not, EECS120's)
Systems/LambdaPass.cs                 what a lambda pass call is, read once for the generator and the analyzer: Read (the call,
                                      its values, lambda, filters; a change filter's tick first; Listed: over an EntityList), Problem (EECS095's reason and
                                      the captured values), Unreachable (EECS096's reason, through BodyCopy), IsStable, Discards
                                      (an expression lambda's dropped value); ParallelFor's element (Call.Element) and its
                                      rules (BufferProblem); FromJob (EECS133): ParallelFor(ref items, ref job) of an IForSpan<T>
                                      job that is one loop over its chunk as the lambda pass, checked in a copy of the
                                      compilation (Read, Problem, Unreachable, Kernel.VectorizeElements)
Systems/BodyCopy.cs                   user code copied into a generated file (a lambda pass's body, a method with element loops):
                                      Copy (names of types, namespaces and static members qualified, constants as their values,
                                      statements a caller replaces), Usings (the directives extension calls need), Unreachable /
                                      Blocking (a name another file cannot reach), Accessors (a method's private static helpers
                                      and fields of its own type through UnsafeAccessor externs), Constant
Systems/Chases.cs                     a [ForEach] method's or lambda pass's chases, read once for the row form's prefetches
                                      (SystemGenerator.EmitChases): reads of other entities at an id of an in component
                                      (lookup[x.F], Read, Has), key probes (TryFind / Find / Count) and reads at the ids of an in
                                      buffer's elements (foreach, the indexer), with the stages each one prefetches
```

## The lane kernel's shape

A [ForEach] job's vector loop is Core's lane kernel (`LaneKernel`, one `Walk` written over the lane types, the widths
512 -> 256 -> 128 Core's) exactly when `SystemGenerator.LaneStepOf` returns a step; it reads only the `Kernel.Code` the
method's body produced, so no symbol is bound again. A job is flat when:

- its lanes are 4 bytes, float or int (`Size` 4, every loaded, stored or broadcast lane `float` or `int`, and `long`
  where an int column widens into a long one, Accrue's two loads at `i` and `i + LL.Count`, a whole run only: a masked
  word's widened pass `__pw` keeps its loops), or of one other size (shape 8, `LaneStep.Size`): byte and sbyte lanes
  (`ILaneWalk1`, `LB` / `LSB`, masks sbyte), ushort and short (`ILaneWalk2`, `LUS` / `LS`), double and long
  (`ILaneWalk8`, `LD` / `LL`), Core's `Run1` / `Run2` / `Run8` and their Inlined / Masked forms, the walk's loop in steps
  of the lane type the size drives (`LB.Count`), a masked word's passing lanes `LaneKernel.LanesOf` cast to each lane
  type the step names (`passB`); Kernel.Narrow's operations as lane members (`AddSaturate`, `SubtractSaturate`,
  `ShiftLeft`, `ShiftRightLogical`, `ShiftRightArithmetic`), comparisons of any lane type the size holds (an untyped
  `V.GreaterThan(x, y)` typed by its operand), a difference under a comparison (`old - v` inline or a local read there
  alone) as its fused member `SubtractWhereEqual` / `SubtractWhereGreaterThan` (through a select it was a blend more
  than the emitted loop's masked subtract; over 4-byte lanes too since shape 9: Cycle, Vitals' Decay), a uniform whose value is a narrow integer
  literal, Kernel.Narrow's `unchecked((byte)(0))` or a constant's cast `(byte)0` (shape 16), a negative one too
  (`unchecked((byte)(-3))`, `(sbyte)-3`, `-(sbyte)3`; shape 19), a constant `__kN` of its value in the lanes' range,
  spelled `(byte)0` as the narrow zero's is and `(sbyte)(-3)` with its sign in parentheses, and a narrow `++`'s one
  `(byte)1` as a literal's (shape 27: Echo's 01h was two constants), so one value is one constant
  (all bits set, -1 or `(byte)255`, stays a uniform: the JIT rematerializes an all-ones constant in the loop at 256 and
  128 bits, a `vpcmpeqd` a vector, where it holds a uniform in a register; `NarrowUniformLiteral`, over `Peeled`, the
  one reading of a literal's spellings it shares with `IsZeroLiteral`: read
  from the job's field, the JIT could not
  fold `x != 0` into a test). A mask anded with a negated one (`m & ~n`, `~n & m`; shape 11) is the lane member
  `AndNot(m, n)` (`AndNots`: the JIT forms no and-not across the lane structs' temporaries, SSE's `pcmpeqd; pxor; pand`
  where the emitted loop has one `pandn`), an and of nots and a mask (`~a & ~b & m`) two of them, an and in parentheses
  joining the and around it. A select under nots alone (shape 13) swaps its arms over the mask without them (`~c ? x : y`
  as `c ? y : x`, `~a & ~b` as `a | b`, `~a | ~b` as `a & b`: `Unnegated`; in the vectors' form a mask local of nots
  that only selects read is rewritten so, `FlippedMasks`), so the tests' Calm takes the kernel and a 4-byte step loses
  its not; a select against an arm of +0 bits (shape 14: a zero literal of its lanes, their `Zero`, or a uniform whose
  value is one, `IsZeroLiteral`) is `mask & x` / `AndNot(x, mask)` in the vectors' form and its zero a constant `__kN`
  in the trees' fused members, the uniform dropped (`Unused`): the JIT folds a zero only where it sees one; `-0f`
  keeps its select; a step of another size than 4 that still keeps a `~` (a not no and and no select takes, a value's) keeps its
  loops. Wake and Rage take the kernel (Wake's `a | AndNot(b, c)` at 512 bits is a
  `vpandnd` and a `vpord` where the emitted loop folds them into one `vpternlogd`: level). Lanes of another size than 4 take no reduction and no flat loop. An
  interleaved component of 8-byte fields (shape 9: Travel) is an `ILaneWalk8` over `RunInterleaved8` /
  `RunInterleavedInlined8` / `RunInterleavedMasked8` (8 rows at 512 bits, 4 with AVX2, 2 on ARM64), its permutes' index
  vectors `Interleaved.Tables64`'s as constants `__kN` (`LD.Shuffle(...)`); `Math.FusedMultiplyAdd` of float or double
  is `L*.FusedMultiplyAdd`, and Min / Max of a double literal `LD.MinConstant` / `MaxConstant` like a float's;
- it is the row loop of components of one field each (not `FlatOnly`), or a flat loop over several fields alike
  (`Code.Flat`: the kernel walks `rows * fields` lanes, `RunFlat`; a whole value of 5 to 16 lanes of one 4- or 8-byte
  type, up to 64 bytes, is such a flat loop (shape 12, `Kernel.Lanes` with `Wholes`: tried first, the method translated
  again without it on any failure, so the gathering forms stay; a whole value written under a condition, a select of
  every row's value where the method copies the passing rows, or only copied, which the method's struct copy already
  does in vector moves, stays scalar with its reason; written under a condition at 32 bytes or less a row it is the
  emitted Vector512 loop's masked stores, `FlatCode.Selected512`, never the kernel's, shape 32), and beside a
  component of several lanes (a flat-only one, or 2 or 4 fields since shape 32: Wholes' Turn) a component of one
  field of the lane size is each row's value read by its lanes, `LF.LoadRows(ref e, i, n, __kN)` with the constant
  `LF.Spread(n)`, for a power of two of lanes, never written), or the row loop of components of several fields
  used apart (`Interleaves`, shape 7: Interleaved's loads and stores as `LF.Load2`-`4` / `Store2`-`4` of the column's
  lanes, their permutes' index vectors constants `__kN` of the walk, `LF.Shuffle(LaneShuffle.Load2A)`, as the JIT left
  them a load each in the loop when the members read them; `LaneKernel.RunInterleaved*`: 512 bits, 256 with AVX2, 128
  on ARM64 alone, the emitted loops' widths, since x64 has no 128-bit deinterleave; Execute builds the walk behind
  those widths' intrinsics written in place (`InterleavedWidths`: constants the importer folds, so where no width runs
  the branch is never imported and a reduction's result is not taken by reference, which kept it in memory for the
  method's rows; behind a property, a call inlined later, it was); a field of another type than its column is loaded
  as the column's lanes (`out V<int> __s1_1`) and reinterpreted (`var __c1_1 = LI.As<LF, float>(__s1_1)`), as the
  emitted loops do (shape 10: ParallelFor's two jobs over `Hit`); selects under masks combined (the trees' blends run on the permutes' port: MoveBodies 25.1 against
  21.2 cycles a vector by llvm-mca) and a float sum keep the loops, and so does a job of a system's fused group whose
  walk would take the group's inlined walks past `InlinedWalkOperations` (`WithSharedWalks`, `Code.LoopsKept`: the
  runner inlines every method of the group; FusionBenchmark's Vitals reached the JIT's 512 locals), or whose group
  has a chase twin (`FusedChases`: the twin's runner holds the prefetches; HuntWalk's Steer inlined there at 256 bits
  left `LF.Count` a call in its loop);
- its statements are straight-line lane arithmetic: loads at `i`, stores at `i`, `+ - * / & | ^ ~`, unary `-`,
  locals, literals, constants of its setup and the ones a `++` / `--` adds (`Vector<T>.One`, a constant `__kN` like a
  literal's), and the comparisons `Compared` writes over the lane types: a select under one comparison as the fused
  member (`SelectGreaterThan(x, y, a, b)`, `SelectEqual`; an int `<`, `<=`, `>=` and `!=` by swapping operands or
  values, a float `<` by swapping operands; a sum where it holds, `old + v`, as `AddWhereGreaterThan` /
  `AddWhereEqual`, the masked add), a mask local of one comparison written into each use (its operand locals written
  before the mask's last use copied at its line: `var __m0o0 = __c1_0;`), Min / Max (against a float literal neither
  NaN nor zero: `MinConstant(x, __kN)`, x86's `minps` with the constant first, which the JIT gives only where it sees
  the constant: a broadcast local through a lane struct is the IEEE sequence, `vrangeps` and two `vfixupimmps`, and the
  constant written in the call stays a load in the loop), a float square root, and a comparison left as a value (a
  count's `acc - mask`); masks combined with `& | ~` (comparisons, mask locals written into it, a masked word's
  `__pass`) and selected under: at 512 bits a tree of those selects (`SelectTrees`: `Select(f & g, x, y)` is
  `Select(f, Select(g, x, y), y)`, `|` and `~` alike, a value named twice computed once first, `var __s0 = ...;`; an
  `|` of two equalities of the select's lanes one select under either, `SelectEqualEither`: `korw` and one blend, shape
  29), each
  comparison in a mask register where a mask combined through a lane struct is a vector (`vpmovm2d`, `vpord`,
  `vpternlogd`); a bool column the step writes once from masks combined and reads only in them (Wake's `alert = fear >
  nerve || alert && nerve != 0`) is its bytes in that form (`BoolBytes`: loaded and stored as they are, the masks
  `Select(m, 1, 0)` for the trees, its own read a comparison of its load, the write kept against the loaded bytes; as
  a mask its old value and its negated store kept a vector, each comparison `vpmovm2b`, shape 21; a read after the
  write, before the store, a comparison of the written bytes, shape 26: Echo); a mask local cast to another lane type
  only to be cast back (`MasksInTheirLanes`) stays in its lanes, the casts dropped, and in the vectors' form a kept select of
  narrow lanes, `Keep(pass, Select(m, a, old), old)`, is `Select(LaneKernel.Passing(pass, m), a, old)` (`KeptSelects`:
  one and where Keep blended again; Steady's and Echo's masked words, shape 26); a 1- or 2-byte step comparing
  unsigned lanes in order more often than otherwise (`MostlyUnsigned`, each comparison once) walks
  `LaneKernel.UnsignedForms1` / `2`, the trees at 256 and 128 bits too under AVX512VL (those compares have no VEX form
  and land in a k register, a vector only through `vpmovm2b`: Calm, Echo, Wake); the others keep `Forms1` / `2` (signed
  and equality compares are VEX's into vectors, under the trees a `vpblendvb` a leaf: Steady 1.09-1.14x, Rage
  1.05-1.08x), and 4- and 8-byte lanes keep the vectors; at the other widths
  the kernel's masks as vectors, mask locals kept (`WithVectors`, `LaneStep.Vectors`:
  a tree's blend is up to three instructions without mask registers where a mask combined is one per operator, Grade
  1.3x under `DOTNET_EnableAVX2=0`), `LF.Select` blending float lanes by their sign bits (`vblendvps`, as the emitted
  select under a comparison); the walk's two forms are `ILaneForms4.Trees` / `Vectors` of
  `__Lanes`, its `Walk` Core's `LaneKernel.Forms`, which picks one by `typeof(LF) == typeof(Lane512<float>)` (folded
  while the JIT imports it: one body holding both forms left Grade's walk a call, "inline exceeds budget"); only when no
  comparison stands at two leaves of a tree (a blend more than the emitted loop's mask combined once: Gate, 1.2x) and
  the step reduces nothing; a `Maybe<T>`'s presence (`var __has2 = Lanes32(m2.Present(i), 0)`, used once) as
  `SelectPassing(m2.Present(i), a, b)` / `AddWherePassing`, the mask computed in the member, its lanes (`__r2`, `__z2`)
  and its column (`m2`) fields of the walk's struct; conversions between float and int lanes (`V.ConvertToInt32(f)` as
  `LF.ConvertToInt32<LI>(f, __kN...)`, its constants (NaN's fixup table, 2^31, int.MaxValue) arguments the walk
  broadcasts before its loop: inside the member the JIT kept them three loads a vector where the emitted loop's CSE
  hoisted them, Quantize 1.04-1.13x; `V.ConvertToSingle(n)` as `LI.ConvertToSingle<LF>(n)`; Quantize, Aoi; the
  operand's type read from the local where the token names one, so a field of another type is typed by its `As`),
  and Kernel's integer division as it writes it (shape 10: Ratio): a power of two
  as the shifts, `LI.ShiftRightArithmetic` / `ShiftRightLogical` over 4-byte lanes too, any other constant
  `LaneMath.QuotientBy` as `LI.QuotientBy` (times its reciprocal in doubles), a divisor per row `LaneMath.Quotient` as
  `LI.Quotient` (through doubles); any other call or token (a float `<=` / `>=` under a select, `Interleaved`, another
  `LaneMath` function) keeps the loops;
- its setup holds constants and uniform scalars of float or int lanes (a singleton's value, a parameter's:
  `var __uN = V.Create<T>(value)`, through one local of the setup at most: a singleton's `ref readonly` alias or a
  parameter's value, `var __p2 = x2;`, which the step itself may not name), each uniform read in
  Execute into the walk's struct and broadcast before the walk's loop: a broadcast written in the loop stays there
  once the loop holds many vector locals (RyuJIT's hoisting declines cheap trees under its register-pressure estimate,
  and a lane struct's inlined temporaries count; lane-kernel.md, package F); each constant vector of the step
  (`LF.Create(0.5f)`) is a local `__kN` of the walk, broadcast before its loop too: written in place it stays in a
  register only where the JIT's CSE takes it, and where it does not each vector reloads it from memory (Haul's walk
  under SSE4.1: a fourth load per vector, 1.06-1.12x the emitted loop at 1,000 rows);
- a reduction (`Code.Fold`) only of a whole run's rows into int, float or long accumulators (int lanes widened:
  `LI.WidenLower<LL>`, the walk's `LL` the long lanes of its width), written as sums, Min / Max into an accumulator
  and a sum under one equality (`var __m0 = Equals(x, y)` used once by `ConditionalSelect(__m0, a + v, a)`:
  `LI.AddWhereEqual`, the masked add; through a mask local or `SelectEqual` the add is blended); its identity and
  accumulators (`Reduction`) are declared before the walk's loop, its fold (lanes summed, Min / Max by `LF.MinAcross`
  / `MaxAcross`, a tree of halves: shape 24) follows it, into the run's `Reduce<T>` (`l1`) a singleton's running total (`s1`) or the run's copy of a caller's value, which the walk's struct holds
  by reference; a width folds only when its loop ran (`if (i >= end) return;`, the emitted loops' guard). Integer sums
  wrap and Min / Max (of ints, and of floats: IEEE's, NaN and the zeros included) take any order, so the third width
  changes no result. A float reduction's accumulators (`Code.Chains`, a chain of 3-4 cycles a vector) are paired
  exactly where the emitted loops pair them (`PairedText`): a loop of two vectors into two sets before the loop of
  one (`PairedLoop`, its step and combines counted in `LaneOperations`); a float sum (FloatMode.Fast,
  `LaneStep.SumsFloats`) runs on the emitted loops' widths, 512 bits then `Vector<T>`'s alone
  (`LaneKernel.RunVectorT`), so its lanes add the rows in their order: a 128-bit width after 256 would add rows the
  method adds one by one there. A kept row (`[MinBy]` / `[MaxBy]`, shape 15: Kernel's best key and
  its row per lane, the row a running vector `__row` started at `LI.Create((int)i) + __kN` with `__kN` the walk's
  `LI.Indices` and stepped by `__rowStep`, the lanes' count, after each vector: shape 23, a broadcast of `i` a vector
  less) folds by key, then the lowest row (`LaneKernel.KeptRow`'s tree of halves, the emitted loops' fold too; read lane
  by lane at a variable index, each lane stored the vector to the stack), into the partial result, replacing it only on a strictly better key (so the widths' split changes nothing, ties
  included), and writes its row into `wN`, a local of Execute the walk's struct holds by reference (`-1` for none),
  whose holder Execute reads from the run's entities once the vectors are done (`LaneStep.Kept`, `HolderWrite`);
  its key and row, one chain of a comparison and its blend (6 cycles a vector by llvm-mca at 512 bits), take two sets
  in the paired loop (`Chains` `name|kept`): the second set walks the run's odd vector, if any, then its first half,
  the first set its second half, with no loop after the pairs (shape 24: that loop's selects, each with its own
  compare in a block so cold, were `pblendvb` under SSE4.1, whose XMM0 held the paired loop's running row, stored and
  reloaded each pair), and the fold is `KeptRow` of both sets (`FoldText`, `TwoSets`: the sets combined lane by lane
  by the tree's own step, the lower row winning a tie, then the one tree; a second fold of the lanes cost more than the
  chain saved on runs of 1,000 rows); the second half assigns the first half's locals rather than
  declaring its own (Roslyn gives every local of disjoint scopes a slot of its own, so FindNearest's interleaved walk
  declared past `InlinedLocals` and kept one set before shape 23); a walk the second set still takes past
  `InlinedLocals` keeps one;
  counters and a masked word's reduction keep the loops (their lanes carried across the masked runner's words in the
  thread's object of the job's type, folded once per table: SystemGenerator.Loops.cs, `FoldsWords`, shape 31);
- nothing else of `Code`: no bail, structural change, record or vector tail, gather, draw, prefetch, streamed column,
  wide component, statics, pair mode, narrow index or cold branch;
- the walk reads its column refs once, into ref locals before its loop (`ref var e1 = ref this.e1;`, `ColumnLocals`,
  while it stays within `InlinedLocals`): read through the walk's struct, which the runner passes by reference, each
  was a load a vector after every store (shape 26: Rage's masked words at 256 bits);
- the walk declares at most `InlinedLocals` IL locals (it inlines once per width: into `LaneKernel.Walk` for a whole run,
  into the runner's walk over words for a masked word).

A whole run's walk is inlined into the runner itself (`LaneKernel.RunInlined` / `RunFlatInlined` / `RunVectorTInlined`, no call per run)
when `InlinesWalk` holds: at most `InlinedWalkOperations` (16) lane operations (`LaneOperations`: each `LF.` / `LI.`
member of the step, each operator, each constant and uniform broadcast; a Min / Max fold, `LF.MinAcross`, four: its
inlinees at each width) over at most `InlinedWalkComponents` (6)
components. The runner calls Execute at one site for every kind of run and takes three widths of the walk there, and every inlined lane
operation brings temporaries: past the edge the runner reaches the JIT's 512 locals and leaves lane operations, the walk
or the scalar tail as calls (the sweep in lane-kernel.md, package F, "The call per run"). A larger walk keeps the
`NoInlining` `LaneKernel.Walk`, one call per run.

Masked words take the same step when their text (`MaskedBody`) is the whole run's with each write as
`Keep<M>(pass, word, i, value, old)` (`Unkept`, which over lanes of another size than 4 splits `Keep`'s arguments outside type
argument lists, `LUS.As<LS, short>(x)`; over 4-byte lanes a kept cast keeps the masked loops: Grade's masked walk
spilled under SSE, 1.14-1.18x) and its `Keep` operations do not move the whole run's walk past
`InlinedWalkOperations` (the whole run walks the masked step: Cool's, 17 operations against 16, cost the inlined walk a
call per run; Rage's masked words take the kernel since a whole word walks the widest width alone, shape 28); otherwise, and for a
flat loop of several fields (whose masked words
deinterleave), they keep their loops. The rule of what becomes a vector loop at all is audit-vector-loops'.
