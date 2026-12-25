# Owner decisions: the ledger (internal, not published)

Every decision the owner has made, in one place, so a later session finds it. A decision is a popup answer or a
message that sets a rule or chooses a design; status questions and "continue" are not. Rebuilt on 2026-11-07 from the
owner's messages and popup answers of 2026-10-27 to 2026-11-07 and from the plan files, commits and skills that
recorded the earlier ones (2026-10-23 to 2026-10-26).

**Keeping it current** (AGENTS.md, Workflows): every answer the owner gives is appended here in the same session,
with where it is applied. The docs pass (`audit-docs`) writes the records still due into `docs/content/decisions.mdx`
+ `.zh.mdx` and then replaces "due" with the D number. An answer that replaces an earlier one says so, and the
earlier row says "superseded by".

**Columns.** *Applied*: a commit on `claude/relaxed-ramanujan-j4j9k4`, a backlog item (`backlog.md`: C19, R4,
Finish 2, ...) or a plan file. *Record*, one of:
- **Dn**: the decision record in `decisions.mdx` that covers it.
- **due**: a record the docs pass writes (a draft or to-do in `docs-todos.md` is named where one exists; a provisional
  number such as "D139 draft" is not a published record yet).
- **rule: file**: a working rule, not a product decision; its text lives in the named instruction file or skill and
  gets no decision record.

## Waiting for the owner

| Date | Question | State |
|---|---|---|
| (none) | | |

## Open: not yet applied

| Id | Date | Decision | Lane |
|---|---|---|---|
| P10 | 2026-10-27, 2026-10-30 | Talk to the owner in Chinese | Lane 3 (instruction files), backlog T17 |
| P11 | 2026-10-28 | A choice for the owner goes to the owner as a popup; an action only the owner can take, as the exact command | Lane 3 (instruction files), backlog T17 |
| L7 | 2026-11-07 | The Cloudflare build watch excludes `docs/plans/*` and `docs/owner-review.md` (done by the owner) | Lane 3, backlog T18: `docs/AGENTS.md`'s Cloudflare table still says only "include `docs/*`" |

P10 and P11 are kept by the session that heard them, but no instruction file says them, so a new session would not
know. L7 is applied in the dashboard, but the file that documents the dashboard's settings does not show it.

## API and names

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| A1 | 2026-10-24 | `[IndexKey]` and `[UniqueKey]` read alike: rename? | `[IndexKey]` -> `[LookupKey]`; `[UniqueKey]` stays | 3edca9a (owner-review decided); feat-lookupkey-chunkrows | D129 |
| A2 | 2026-10-24 | The declaration surface (declarations.md P1-P6) | `WithAny` takes 2-9 types; hooks found by name (EECS090); `ReadOnlyMaybe<T>` is the read; `[GroupBy]` on the grouped member; `[Prefab]` (not `[Archetype]`); the world advances `EntityRandom.Tick` on every Update | b6c7c0b, 3157a68, aef682d, 0052f49, 45d6170; feat-views | D111, D115-D117 |
| A3 | 2026-10-27 | Names of the generator-gap forms | `[Neighbor]`, `[Accumulate]`, `[ForEachRecord]` (renamed by A8), `World.ReserveBuffers` | 695bb76 | D139 |
| A4 | 2026-10-27 | Terminology popup | `[ForEach(ChunkRows)]` -> `ChunkSize`; `IDirectIndexed<TKey>` -> `IDirectMapped<TKey>`; `FloatMode.Exact` stays ("Burst's Strict + Deterministic"); `Lanes.RowNumbers` -> `Lanes.Selection` | f7df2e4 (code applied) | D144 |
| A5 | 2026-10-27 | Vocabulary renames of the naming popups | `TileReads` -> `TileStencil`; `TileBoundary.Fill` -> `Border`; `Lanes.Bits` -> `Ballot`; hidden `Prefetches` -> `PrefetchesPastLastLevel`; block -> cluster, `Pairs(reach)` -> `Pairs(cutoff)`; `[RedBlack]` -> `[GaussSeidel]`; `Pad()` -> `ExchangeHalo()` | feat-pairs-2, 9c73602, 0010f67 | D144 |
| A6 | 2026-10-27 | The hidden prefetch helpers' names | `LookupExtensions.Probes` / `PrefetchKey` stay | 038cfec | D147 |
| A7 | 2026-10-27 | Chinese name of the user's pair method | 邻居对方法 (簇 / 簇对 stay the runtime's units) | docs-todos S5 (glossary) | due (glossary) |
| A8 | 2026-10-28 | `[ForEachRecord]` (walks `Emitted<T>`, clears it) renamed to? | `[Drain]` | 23664ee, dee6594 | D141 |
| A9 | 2026-10-28 | `[ForEntity]` and `world.ForParallel` renamed to? | `[EntityMethod]` (replaces the "keep `[ForEntity]`" answer of the same morning); `world.ParallelFor` | 3fc17a3, dee6594, 7f00105 | D141 |
| A10 | 2026-10-30 | Names of the row budget and its public runner | `[ForEach(MaxRows = N)]`; `World.ForEachCollected` | 6a901f4, bd6dd77 | D144, D158 |
| A11 | 2026-10-30 | Names of the `[GaussSeidel]` cold start and the sweep counter | `tile.Restart(value)` (superseded by A14); `tile.Sweep` | 2d2329d, 99b1b65 | D157 |
| A12 | 2026-10-31 | `TileColumns` / `TileColumn` too close to the shape `Columns<TTile>` | `TileColumnWalk` (superseded by A15) | 23a85f6 | D144 |
| A13 | 2026-11-07 | Name of the lambda over a buffer's elements | a `world.ParallelFor` overload | aef32bb on feat-inner-loops (not merged) | D80, D166 |
| A14 | 2026-11-07 | "Restart" already means a server restart in the docs | `tile.ColdStart(value)`; `tile.Sweep` stays | R1 | D144 |
| A15 | 2026-11-07 | "Columns" has three meanings | shape `Ground<TTile>`; the walk `TileColumns<…>`; `c.Columns(step)` stays | R2 | D144 |
| A16 | 2026-11-07 | `World.MaxChunkRows` -> `MaxChunkSize`? | yes; migration entry and a CS0117 code fix from the released `ParallelChunkRows` | R3, docs-todos S2 | D144 |
| A17 | 2026-11-07 | The naming sweep's other proposals: (a) delete the code fixes of never-shipped names; (b) `{Owner}ForEach` -> `{Owner}Passes`; (c) `CopyEntities<TTag>` -> `CopyEntitiesWith` | (a) only; (b) and (c) keep their names | R4, R6 | D129, D144 |
| A18 | 2026-11-07 | Delete the migration fixes of the other never-shipped forms (hook attributes, `[GroupBy]` on the struct, EntityRandom's tick by hand)? | delete; keep only the fixes from released forms (`WithAny<T>`, class systems, `ParallelChunkRows`) | R4, docs-todos S3 | D129 |

## Generated forms

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| G1 | 2026-10-24 | Declarations proposed in owner-review | declined: infer `ITracked`, infer `Mut<T>`, infer `[Consume]`, `[With<A,B>]` / `[Without<A,B>]` arity, auto Phase, `ISystemGroupWithAny`, `Scan<T>`, `Element<T>` for buffers | 3edca9a | D143 |
| G2 | 2026-10-24 | Infer `ChunkSize`? | yes, after feat-sched, if inferred is never slower than hand-set | feat-lookupkey-chunkrows | D130 |
| G3 | 2026-10-25 | Who tunes for the pipeline, caches and branch predictor? | the generated code; users write plain methods and never think about it | 0f2b89d (audit-generator "Tuned for the machine") | rule: audit-generator |
| G4 | 2026-10-26 | Do users learn cluster pairs and compress? | no: the order is inferred and the core picks the kernel from the plain code | 6297274 (locality.md 3.4) | D137 |
| G5 | 2026-10-27 | When is a generator gap built? | whenever it saves users lines, boilerplate or thought, without them noticing; declined only when it saves neither | 6bf18d0 (audit-generator) | rule: audit-generator |
| G6 | 2026-10-27 | VoxelServer's gaps G3, G7, G11, G10; streaming stores | G3 / G7 / G11 declined; G10 (deferred consume, became `MaxRows`) built; streaming stores built behind a gate | 6bf18d0, 6a901f4, 38cc0a4 | D155, D158, D161 |
| G7 | 2026-10-27 | EECS086's non-reducing total, EECS109 and EECS055's bool reason: Info or Warning? | Warnings, once the exemplar pass removes their blockers | A2 (lane 2), Finish 2b | D97 |
| G8 | 2026-10-27 | Slices on the pair target (zombies look at a tenth per tick) | every zombie every tick; GA8 not built | e3dbc12, voxel-rewrite.md 9 Q1 | due (VoxelServer page) |
| G9 | 2026-10-27 | Accept output changes from pairs, ordered rows and the scent | accepted; outputs rewritten once at the end | voxel-rewrite.md 9 Q2, Finish 2a | due (VoxelServer page) |
| G10 | 2026-10-27 | Item merging as the symmetric pair (needs GA4) | add it, build GA4 | e3dbc12, 685bbc2, Finish 2a | D154 |
| G11 | 2026-10-27 | Keep the `Target` component? | keep (the nearest pair with the keep hint is the lesson) | voxel-rewrite.md 9 Q4, Finish 2a | due (VoxelServer page) |
| G12 | 2026-10-27 | A bundle of lookups as one parameter (GA5); box cutoffs for pairs (GA6) | both declined | a32c6c2, voxel-rewrite.md 9 Q8 | D161 |
| G13 | 2026-10-27 | Prefetch never fires at VoxelServer's scale: a larger parameter? | no; the sample keeps its scale | voxel-rewrite.md 9 Q9 | due (VoxelServer page) |
| G14 | 2026-10-27 | Ghost rows' example | both: VoxelServer (two region worlds, `MoveEntities` at the border) and MultiWorld | 6c3c08e (MultiWorld), Finish 2a | due |
| G15 | 2026-10-28 | Symmetric pairs (each pair once, both sides written) run serial: how to parallelize? | build every known HPC solution (no float atomics) and let the benchmark choose | 685bbc2, 5f49ac9 (feature skill) | D154 |
| G16 | 2026-10-28 | Reach members of other assemblies (8g) | as proposed, through `UnsafeAccessor` | b05cabc, 020813b | D151 |
| G17 | 2026-10-28 | Ghost rows: `world.CopyEntities<TTag>(target, ids, set)`? | build a prototype and benchmark it (2026-10-30: again yes) | c327e38, 581d784, 2ef54cb; kept 0e57f2b | D162 |
| G18 | 2026-11-03 | A row-mask parameter for batch `[ForEach]` methods (`ulong rows` or `RowMask`) | not built: the per-row method plus EECS103 already gives the loop | 49c8d6f | D164 |
| G19 | 2026-11-04 | Tile declarations written by hand 10 times: an attribute? | build `[Tile(Width = .., Depth = ..)]` writing `ITile<TKey>`, the shape and `Beside` | feat-generated-members (running) | D165 |
| G20 | 2026-11-04 | Hand-written direct-mapped windows | generate `Slots` / `SlotOf` from `[UniqueKey(SlotsPerAxis = N)]` | feat-generated-members | D165 |
| G21 | 2026-11-04 | The lowest-key reduction (MPI MINLOC) | build `[MinBy]` / `[MaxBy]`, ties keep the earlier row; vector form proved with ReduceBenchmark | feat-generated-members, G9 (lane 4) | D165 |
| G22 | 2026-11-04 | Countdown timers as a generated form | not built; the absolute deadline (`Until`) is the lesson | owner-review.md entry, docs-todos "countdown timers' lesson" | D143 |
| G23 | 2026-11-07 | `Beside` inferred for a 2D key named `(X, Y)`? | infer only `X` / `Z` (`Y` as height); an Error explains it otherwise | feat-generated-members | D165 |
| G24 | 2026-11-07 | The live demo's `MovementBatchSystem` (hand SIMD under a pragma) | rewrite it (and `DragBatchSystem`) in the plain form; the page compares the generated loop with `SimdMode.Off` | feat-inner-loops item c, docs-todos "The live demo's comparison" | due (D134's demo note) |

## Interop (Node, Rust, Go)

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| I1 | 2026-11-07 | Can EasyEcs be used from Node, Rust or Go ("看看能不能导出给node用，或者rust和go，你研究一下可行性") | Research first; the report (`interop.md`) shows it works through a Native AOT C-ABI library | `interop.md` | D174 |
| I2 | 2026-11-07 | Scope: a C# world driven from other languages, or users who never write C# | A C# world driven from other languages (components and fast systems in C#; host systems as per-run callbacks); run-time components (the flecs model) not built | backlog Lane 6, `interop.md` | D174 |
| I3 | 2026-11-07 | Which host languages first | Rust, Node and Go (bindings published as crates.io `easyecs-sys` + safe crate, npm, Go module) | backlog Lane 6 | D175 |
| I4 | 2026-11-07 | A WebAssembly npm package | Not built (the native library is faster and multi-threaded for Node servers) | `interop.md` | D174 |
| I5 | 2026-11-07 | Package form and ABI prefix | A new package `EasyEcs.Native`; prefix `easyecs_`, `easyecs_abi_version()`, status codes plus `easyecs_last_error()`; no schema file (the C# struct is the schema) | backlog Lane 6 | D174 |

## Core and memory

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| C1 | 2026-10-23 | What else goes into 4.8 | #138 research, mixed lane widths in vector loops, EECS061 | docs-todos "Also in 4.8" (done) | D90 |
| C2 | 2026-10-24 | Retry vectorized reads of other entities (sorted by table, AVX-512) | yes, measured | feat-lookup-gather | D131 |
| C3 | 2026-10-26 | Lookup gathers under `SimdMode.Auto` | re-measure after L1 and WP0b; result: they stay on request | 648050c, feat-pairs-2 | D131 |
| C4 | 2026-10-26 | A timer wheel | dropped | 932913f | D145 |
| C5 | 2026-10-26 | NUMA placement and hybrid cores | dropped | 932913f | D145 |
| C6 | 2026-10-26 | Batch probes and the spread-map nearest | re-measure; result: vertical probes dropped at 16M keys, the spread map keeps the pair method | 932913f, locality.md 6.2 / 6.3 | D145 |
| C7 | 2026-10-26 | Cluster pairs on ARM64 while sparse maps are only 1.1-2.1x faster | ship them there too and optimize; a bar decides what to build, never ships a slower case | 533793f | D139 |
| C8 | 2026-10-27 | Look at every feature, prefetch included ("都研究一下，比如 prefetch") | prefetch gates built, then a gate per form | 7c186ca, 038cfec | D147 |
| C9 | 2026-10-27 | SVE's PRFB | stays; its proof is the arm64 CI job the owner dispatches | 038cfec, T16, Finish 4 | D147 |
| C10 | 2026-10-27 | fix-ci made Restore 66.6 -> 84.4 us, Rollback 141 -> 177 us | win the cost back later | f7df2e4; won back by incremental snapshots (5c5e99a) | D152 |
| C11 | 2026-10-27 | More ways to copy less memory (12a-e) | all approved ("这些都可以做") | 2728b73, 5c5e99a | D152 |
| C12 | 2026-10-31 | Huge pages to cut page faults | research and build | bf79c63, 685c1f5, 85e0394 | D123 |
| C13 | 2026-11-07 | The core's unmanaged columns on native memory (owner-review) | option (b): mimalloc as a native dependency | native-columns.md, C19 | D170 |
| C14 | 2026-11-07 | mimalloc's fallback switch and binaries | a hidden `AppContext` switch `EasyEcs.NativeColumns`; binaries per RID; automatic fallback to the pinned heap | native-columns.md 2-3, C19 | D170 |
| C15 | 2026-11-07 | Page-fault attempts not kept (prefaulting copies, a pool of disposed worlds' columns, prefault against huge-page refaults) | settled: not built | dcb8019 | D163 |
| C16 | 2026-11-07 | `[Accumulate]` users sharing a stage | settled: not built | dcb8019 | D164 |
| C17 | 2026-11-07 | The helpers' queue counter on its own line; thread pinning | stay in owner-review: need a quiet 8+ core machine; not in the M4 list | dcb8019, owner-m4.md header | owner-review.md (open entry) |

## Tiles and cells

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| T1 | 2026-10-27 | Two ways to update a grid | the plain step is Jacobi (ping-pong, generator owns the buffers); `[GaussSeidel]` relaxes in place | 4ae42d2, ed9f5e9, 307fb2d | D77 |
| T2 | 2026-10-27 | When does the VoxelServer rewrite run? | after the u/v swap is fixed ("你得等你的 uv 交换先修好"), so every tile system is written once in ping-pong form | c3fd180, Finish 2a | rule: voxel-rewrite.md |
| T3 | 2026-10-27 | The scent: if the plain `[GaussSeidel]` cell form is slower than the hand scan | a generator gap: fix the generator, keep no hand scan, accept no slower form | voxel-rewrite.md 9 Q6, 8c (2d2329d), Finish 2a | due |
| T4 | 2026-10-27 | Terrain generation | a cell method with `out Block` after WP5, only if not slower | voxel-rewrite.md 9 Q5, Finish 2a | due |
| T5 | 2026-10-28 | The ping-pong step is no faster than step + commit by hand: drop it (net-gain rule) or fix? | fix, then merge | f6ff45d, 49b7afe | D156 |
| T6 | 2026-10-28 | Generated code loses where the idea should win | the generated code is at fault: read its asm and choose the path from use | fb46e8f (audit-generator "An owned form picks its path by use") | rule: audit-generator |
| T7 | 2026-10-28 | After the fix: in-cache grids still lose on neighbor reads | merge first, then fix the reads | 307fb2d; reads: T9-T12 | due |
| T8 | 2026-10-29 | Zombie chase: cluster pair + the scent tile instead of the complex form | the rewrite uses the nearest pair and the `[GaussSeidel]` scent | Finish 2a (voxel-rewrite.md) | due (VoxelServer page) |
| T9 | 2026-10-30 | `c.Columns(...)` to close the 1.14x Laplacian gap | add it | 3ecde01 | D162 |
| T10 | 2026-10-30 | An Info rule when a `TileCursor` loop is not proven | add it now (EECS120) | a8b8b4a | D162 |
| T11 | 2026-10-30 | EECS116: a code fix limited to the step method? | build it | a8b8b4a | D162 |
| T12 | 2026-10-31 | The old commit still copies an unwritten buffer after EECS116's fix | both: the fix deletes the commit and EECS121 reports the rest | 140db6b, 60d6388 | D162 |
| T13 | 2026-10-31 | `col.Store(vector, into)` for the last 6 instructions | add it | 23a85f6 | D162 |
| T14 | 2026-11-04 | VoxelServer's water as cells: 3.61 against 1.40 ms; an API for the layers holding data? | build it this round | cc1cf2c; the water port did not ship (c5667bd); backlog feat-inner-loops item d | D133 |
| T15 | 2026-11-04 | Name of that API | `ITileLayers` (`From` / `To`) | cc1cf2c | D133 |
| T16 | 2026-11-07 | `Enter` handing the stepped tile out | settled: not built | dcb8019 | D162 |
| T17 | 2026-11-07 | A lane-shift helper for tiles | settled: not built | dcb8019 | D162 |
| T18 | 2026-11-07 | `Rows()` turning odd `[GaussSeidel]` sweeps by itself | settled: not built | dcb8019 | D162 |
| T19 | 2026-11-07 | The generated ping-pong step against step + commit by hand | settled: the generated step is the recommended form | dcb8019 | D156 |

## Process and rules

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| P1 | 2026-10-24 | Where do proposals not taken go? | `docs/owner-review.md`, decided by the owner | 9719a9b | rule: AGENTS.md ("Decide, then record") |
| P2 | 2026-10-24, 10-25 | How many code agents at once | at most 3 (2 on 2026-10-24, 3 from 2026-10-25); benchmarks one at a time under the lock | audit skill, backlog "Order" | rule: audit |
| P3 | 2026-10-26 | Order of the work | every code change before any docs ("先把代码全改完"); docs checked once at the end | 2515638, backlog "Order", docs-todos header | rule: backlog.md |
| P4 | 2026-10-26 | Vector forms on ARM64 | every vector form runs on ARM64 too, or records why not | 799aea6 | rule: audit-vector-loops |
| P5 | 2026-10-27 | Refactoring against docs and benchmarks | the refactor first, so docs and numbers are written once about the final code | backlog Finish | rule: backlog.md |
| P6 | 2026-10-27 | A plan's bar (1.2x, 1.5x, 20 %) | not a ship gate ("门槛不用严格卡，有收益就行"): faster in both rounds, 0 B, nothing slower ships (Energy's 1.43x shipped) | 6d074d4 | rule: audit-perf |
| P7 | 2026-10-27 | Names of borrowed features | the reference design's vocabulary (OpenMP, CUDA, MPI, Burst, MD) | edd495c | rule: audit-naming |
| P8 | 2026-10-27 | Where is the exemplar pass? | first step of Finish: every sample, the demo, benchmarks, tests that show usage and every docs example rewritten in the best form (restated 2026-10-30) | 912e412, ba6da74, Finish 2 | rule: backlog.md, audit-code |
| P9 | 2026-10-28 | `[ForEach]` and `[ForEachRecord]` look alike | two names that look alike must do the same kind of thing | audit-naming step 2 | rule: audit-naming |
| P10 | 2026-10-27, 10-30 | Language of the conversation | Chinese ("用中文对话") | not in any instruction file: Open, backlog T17 | rule: AGENTS.md |
| P11 | 2026-10-28 | How the owner is asked | a choice as a popup, an action as the command to run ("需要我选的给我弹窗，需要我做的给我命令") | not in any instruction file: Open, backlog T17 | rule: AGENTS.md |
| P12 | 2026-10-30 | Deferring, skipping problems | never defer: try it now; research the cause of a problem (read the asm) before deciding | d1135fd | rule: AGENTS.md ("Try it now") |
| P13 | 2026-11-01, clarified 2026-11-07 | "强推去掉"; "如果需要改commit message之类的才强推，不然不需要" | Force-push only when history must be rewritten (a commit message or author to fix); otherwise plain pushes | AGENTS.md, Rules (Commits) | rule: AGENTS.md |
| P14 | 2026-11-07 | Open items | none left behind ("不要有backlog"): every open item is done | backlog "Order" | rule: backlog.md |
| P15 | 2026-11-07 | Check the plans against the code | run every skill over the repository | the sweep of f9faa23, 78ffdd4, 3b0a5cc | none (one round) |
| P16 | 2026-11-07 | Finished branches | deleted at the very end of Finish, after master (`research-copy-asm` with them) | backlog "Owner actions", Finish 6 | rule: backlog.md |
| P17 | 2026-11-07 | Where are decisions kept? ("这些要做的决策得记下来，不然以后找不到了") | this ledger, appended in the same session | plans-ledger branch | rule: AGENTS.md (Workflows) |
| P18 | 2026-11-08 | Token cost: three Opus agents at once used half the weekly usage overnight; keep, drop to one, pause, or switch to Sonnet? | keep as is: three agents, Opus | this session | none |
| P19 | 2026-11-08 | Which model does each agent use? ("根据任务决定用什么，机械活用 sonnet，高难度的再用 opus") | Sonnet for mechanical work the prompt spells out, Opus for work needing judgment; every Agent call names its model | AGENTS.md (Workflows) | rule: AGENTS.md |

## Hardware runs

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| H1 | 2026-10-26 | Wide components on NEON (owner's M4) | ship: Steer 2.07x / 1.55x, Glide 1.87x / 1.63x faster than rows | b1ee249 | D146 |
| H2 | 2026-10-27 | Loads issued ahead on Apple silicon (owner's M4) | dropped: Auto equals Off | 567fa37 | D147 |
| H3 | 2026-10-28 | Neighbor lists against ranges on ARM64 (owner's M4, PairListsBenchmark) | Auto within the error of the best in all 24 cases; lists never win clearly | a43af2a | D139 |
| H4 | 2026-10-29 | Streaming stores on ARM64 (owner's M4) | Auto stays on ARM64 | 54870ee | D155 |
| H5 | 2026-10-29 | NEON tables as literals (owner's M4 bisect) | stay statics until the M4 measures a change | 518eeca, owner-m4.md 1 | D138 |
| H6 | 2026-11-07 | When are the hardware runs? | on the owner's M4, after every code change | owner-m4.md, Finish 5 | rule: owner-m4.md |
| H7 | 2026-11-07 | Prefetch gates on an x86 box with a 32 MiB LLC (the M4 has no .NET prefetch) | not run; the record states the status (proven on this VM's 260 MiB LLC only, and the run that would move a gate) | owner-m4.md 6, Finish 5, docs-todos S7 | D147 |

## Docs and site layout

| Id | Date | Question | Answer | Applied | Record |
|---|---|---|---|---|---|
| L1 | 2026-10-26 | Restructure the whole repository's directories ("调整整个项目的目录结构") | yes, after every code branch merges; tests and benchmarks too | c2e9e90, layout.md, Finish 1 | rule: Finish 1 (maps in AGENTS.md) |
| L2 | 2026-10-27 | Tiles' names: shader or HPC terms | HPC terms in names and headings (stencil, tile, halo); the shader analogy in prose only | grids page, docs-todos "Owner answers 2026-10-27" | due (grids page) |
| L3 | 2026-10-27 | Chinese for Slice | 分帧 (not 分片, which reads as sharding) | tools/docs/ApiDocs/zh/README.md glossary | due (glossary) |
| L4 | 2026-10-29 | Unify the tile exception texts with the current terms | yes ("Outside the tile and its halo") | ee5ef76 | none (applied) |
| L5 | 2026-11-07 | The folder layout (338 flat files) | all as recommended: Generator keeps `Kernel/`, pair methods in `OrderedTables/`, prefetch files in `Lookups/`, the either-way files as in finish-scan.md 2.2 | f9faa23, Finish 1 | D142 |
| L6 | 2026-11-07 | `tools/` subfolders | add `tools/perf/` for the performance scripts and projects | f9faa23, Finish 1 | D142 |
| L7 | 2026-11-07 | Where `docs/plans/` and `owner-review.md` live (Cloudflare rebuilds on `docs/*`) | stay; Cloudflare's build watch excludes `docs/plans/*` and `docs/owner-review.md` (done by the owner) | backlog "Owner actions" [x]; docs/AGENTS.md not yet (Open, T18) | rule: docs/AGENTS.md |
| L8 | 2026-11-07 | Countdown timers on the docs pages | teach the absolute deadline (`clock.Tick < cooldown.Until`) and when a countdown still fits | docs-todos "The countdown timers' lesson" | due |
| L9 | 2026-11-08 | When the folder restructure runs ("目录里面的东西太扁平了") | as soon as the three running branches (halos, analyzer lane 2, lane 4) merge; lanes 1, 5 and 6 start after it, on the new folders | backlog Finish 1 moved ahead | rule: Finish 1 |
| L10 | 2026-11-08 | What else gets folders besides the four projects and `tools/perf/` | also `docs/content/guide` pages (grouped, with `_redirects` and meta.json sections), `tools/` beyond perf, and `docs/plans/` | backlog Finish 1 | D142 |
| L11 | 2026-11-08 | How the guide pages are grouped | real folders with 301 redirects: basics/ (project-structure, entities-and-components, prefabs, queries, systems, singletons), changes/ (structural-changes, bulk, cleanup-and-disable, refs-and-await, change-tracking), data/ (dynamic-buffers, indexes-and-relations, hierarchy, groups), saves/ (snapshots, saves, migration-and-unload), performance/ (threading, high-performance, grids), production/ (hosting, testing, diagnostics), help/ (analyzer, common-mistakes, troubleshooting); links, zh pages, search expectations updated | backlog Finish 1 | D142 |
| L12 | 2026-11-08 | tools/ and docs/plans/ folders | tools/perf/ (bench.sh, jitdisasm.sh, loopbound.sh/.py, inlining.sh, Inlining/, LoopBound/), tools/docs/ (ApiDocs/, DocCheck/), tools/Shared/, agents.sh and build.sh at the root; docs/plans/ keeps backlog.md, docs-todos.md, owner-decisions.md at its root, design plans in designs/, owner-m4.md in owner/, layout.md deleted after the move | backlog Finish 1 | D142 |
| L13 | 2026-11-08 | `llms-full.txt` over lint:seo's 3,000,000 cap | the generated API reference moves into its own `llms-reference.txt` (+ `.zh`), capped apart (2,000,000); `llms-full.txt` keeps the written pages under 3,000,000; llms.txt and the AI page link both | generate-static.ts, lint-seo.ts, ai.mdx + zh | applied |
| L14 | 2026-11-14 | .NET 11 is released ("net11成正式版了，可以平台添加net11，然后兼容一下，把net11的新的性能优化用的特性也弄进来") | add `net11.0` beside `net10.0` (both stay supported), use .NET 11's performance features where they measure as wins (under `#if NET11_0_OR_GREATER`), update AGENTS.md, CI and the docs | backlog `feat-net11`; package A (delegated calls, recorded for the docs pass's record): libraries, tests, AOT check and benchmarks target `net10.0;net11.0`; samples, DocCheck and ApiDocs `net11.0` (the SDK's runtime); Godot and the demo `net10.0`; the template's `--framework` defaults to `net10.0` (the LTS, which either SDK builds), `-f net11.0` picks .NET 11; global.json 11.0.100 | D15 |
| L15 | 2026-11-14 | Generated code after G12-G18 ("生成的代码顺便看看能否进一步精简，例如重复赋值的相同变量之类的") | another round over the generated text: the same value assigned to several locals, identity copies, unread locals, repeated setup; the text gets shorter even where the JIT already removes the copy (this overrides owner-review's "the rest of G17 changes the text only") | backlog `feat-generated-text-2` | D169 |
| L16 | 2026-11-14 | Which runtime the site's benchmark numbers come from, with net11.0 beside net10.0 | both ("两个都放，然后ci用matrix并行跑，这样耗时一样，页面和同步脚本改一下"): every table shows .NET 10 and .NET 11; CI runs the two runtimes as a matrix in parallel (tests and checks, and a dispatched benchmark workflow, one job per runtime, whose reports the sync script merges); `sync-benchmarks.ts`, `bench.json` and the pages' tables carry a runtime dimension | backlog `feat-net11` package S | D181 |
| L17 | 2026-11-14 | Where the site's published numbers are measured (a fixed machine, CI, or a self-hosted runner) | CI ("用 CI 跑出来的数字"): the Benchmarks workflow's matrix run is the source of `bench.json` for both runtimes; the site names each runtime's machine; the reference-VM run is no longer the release step | Finish 6/7 (`verify`: dispatch Benchmarks, download, sync `--runtime` per set), docs/AGENTS.md | D181 |
| L18 | 2026-11-14 | How the owner's decisions are asked ("需要我决定的问题也全部弹窗问我") | every question that is the owner's goes out as a popup as soon as it is known (also the ones a lane parks in owner-review as "the owner's call"), not as a note in a report | AGENTS.md "Talking to the owner" | rule |
| L19 | 2026-11-14 | A ground cell that also reads a layer of its 3D tile (feat-ground-cells' open form) | build it; the form's shape is asked as a popup before it is implemented | backlog `feat-ground-layer` | D133 |
| L20 | 2026-11-14 | Which runtimes the package carries mimalloc for (C19) | all mainstream ones: linux-x64, linux-arm64, win-x64, osx-arm64, osx-x64, built by a matrix in the release workflow (Windows and macOS runners added) | backlog C19 (lane 1 package F) | D170 |
| L21 | 2026-11-14 | Which runtime the home page's headline numbers, the social cards and llms.txt quote | .NET 11 (one runtime there; the tables and charts keep both) | backlog `feat-net11` | D181 |
| L22 | 2026-11-14 | C# 15 extension indexers (`entity[...]`, `world[entity]`) | not added: the generated members are already the short form, a second syntax for the same access | owner-review, net11.md B10 | settled |
| L23 | 2026-11-14 | Runners for the release's mimalloc builds ("发版需要编译mimalloc的话可以matrix并行，选不收费的runner") | one matrix job per runtime in parallel, only on GitHub's standard hosted runners, which cost a public repository no Actions minutes (Linux x64 and arm64, Windows, macOS arm64 and Intel); no larger or paid runner; the same rule for the Benchmarks workflow and any new job | backlog C19, release.yml, verify | rule |
| L24 | 2026-11-14 | Windows on ARM ("windows不区分x86和arm？") | win-arm64 joins L20's list: six runtimes (linux-x64, linux-arm64, win-x64, win-arm64, osx-arm64, osx-x64); no 32-bit win-x86 | backlog C19 | D170 |
| L25 | 2026-11-14 | The package's target frameworks, after feat-net11 found no .NET 11 API that makes the code faster or shorter ("先看net11到底有没有能用的简化或优化我们代码的功能，没的话就只net10，写支持net10及以上"; "ci也不需要net11") | checked again by hand (net11.md: runtime-only items need no code; Unzip/Zip slower on AVX2 and an older instruction on AVX-512; C# 15 features cannot go into generated code, which compiles with the user's SDK; net8 is out: 44 `allows ref struct` need the .NET 9 runtime): the package targets `net10.0` only, the docs say ".NET 10 and later", CI installs and tests .NET 10 only; the two generator fixes .NET 11 projects need stay. Supersedes L14's second target | backlog `feat-net10-only` | D15 |
| L26 | 2026-11-14 | The site's runtimes, with one target | back to .NET 10 only: `bench.json`, the tables, charts, home page, social cards and llms.txt show one runtime; a sentence says .NET 11 measured level. The numbers still come from CI's Benchmarks workflow (L17) through `tools/perf/sync-ci.sh`. Supersedes L16 and L21 | backlog `feat-net10-only` | D15, D181 |
| L27 | 2026-11-14 | Tests on .NET 11 with a net10.0-only package ("那是不是还是需要net11的unit test") | yes: the package stays `net10.0` only, the unit-test project also runs on the .NET 11 runtime, and CI runs the tests as a parallel matrix over the two runtimes (the x64 job; standard runners); benchmarks, site, samples, template, AOT check stay net10.0. Amends L25's "CI needs no .NET 11" | backlog `feat-net10-only` | D15 |
| L28 | 2026-11-14 | Vector widths of the generated loops ("感觉可以统一做512->256->128的fallback") | one scheme for every vector loop: 512 bits, then 256, then 128, then the method per row; both as the choice of width on a machine (512 where accelerated, else 256, else 128, by explicit widths instead of a `Vector<T>` body) and as the rows left after the wider loop (the 512-bit loop's rest runs at 256, then 128, before the scalar tail); from one body per job (item j), kept where it measures as a win at 0 B within the inliner budget | backlog `feat-generated-text-2` package C | D149 |
| L29 | 2026-11-14 | Where the width fallback lives ("感觉可以留通用的dry的内核去复用，走统一调用，你研究下吧") | research first: one generic kernel in EasyEcs.Core that every generated job calls (the widths' choice, the next-width tails, masked words and pass masks written once), the job contributing only its body, written once over a width-generic vector; a design with a prototype on two or three jobs, Tier1 against today's code and the generated bytes, before any rollout | `docs/plans/designs/lane-kernel.md` (to write), backlog `feat-generated-text-2` package C | D149 |
| L30 | 2026-11-15 | Models of subagents ("你开的subagent不要全opus，根据实际情况开，不然用量不够用") | Sonnet by default: benchmark runs and collecting their numbers, gates, A/B scripts, merges without design choices, renames, docs and plan edits, test additions spelled out in the prompt; Opus only for a design, a new generated form, an analyzer rule, finding why something is slower, or triage of conflicting evidence, and at most one Opus agent at a time; a Sonnet agent that meets a judgment call hands it back. Work an Opus agent leaves waiting on runs (benchmarks, gates) is taken over by a Sonnet agent | AGENTS.md "Pick each agent's model by its task" | rule |
| L31 | 2026-11-15 | How a parallel pass that merges a result (`Reduce<T>`) is cut into chunks ("最小块的处理不合理，本身就应该是实际的数量最接近的2的次方然后除以某个值") | chunk rows = the rows rounded up to a power of two, divided by a fixed chunk count, at least one word (64 rows); never by the core count or a measured cost, so a float sum is bit-identical on every machine and every run; the same rule for merging `[ForEach]` and pair passes (`MergedChunkRows`) | branch `fix-allocation-tests-warmup` | D125 |
| L32 | 2026-11-15 | L31's floor, after K = 64 with a 64-row floor measured 4-11x slower on small merging `[ForEach]` passes (cheap rows) and level on pair passes (heavy rows) | the floor is by bytes: a chunk holds at least a fixed number of bytes of the columns the pass touches (rows = that size over the bytes per row, rounded to a power of two), a pair pass weighing its rows by the cluster's neighbours; still never the core count or a measured cost. Until it is built and measured, the per-kind floors measured level (64 rows for pair passes, 1,024 for `[ForEach]`, 764dcd7a) are what ships | backlog `chunk-floor-by-bytes` | D125 |
| L33 | 2026-11-15 | The shared lane kernel after its study (flat Integrate level; Step level only in its walk form; Tally 1.3-1.5x slower at 100k; on SSE alone the kernel's Tally 2-3x and Step's walk 15-34% faster than today's generated code; generated text 64-70 % shorter) | roll the kernel out for flat jobs (Integrate's shape) first; keep researching the walk form and the reduction until each shape is level, then roll it out shape by shape; fix today's generator's 128-bit (SSE) path separately, from what the kernel's faster SSE code shows | backlog `feat-generated-text-2` packages D (flat rollout), E (SSE path), F (walk and reduction) | D149 |
| L34 | 2026-11-16 | The public form of a ground cell reading a layer of its 3D tile (feat-ground-layer: `GroundHeatSystem` reads `rocks[x, 3, row.Z]`) | a parameter `Layer<TCell, TTile, TLayer>`, the layer a type (`TLayer : ILayer`, `static int Index`), read like a cell of that layer (`rock.Value`, `rock[dx, 0, dz]`); the generator exchanges only that layer's halo. Not chosen: `[Layer(3)]` on a `Cell<,>` parameter, a `.Layer(n)` call in the body, not building it | backlog `feat-ground-layer`, owner-review.md "A ground cell sampling its tile's layer" | D133 |
| L35 | 2026-11-16 | The reduction's slower kernel form (Tally 1.3-1.45x at 100,000 rows) ("归约也优化下，感觉是实现问题"; the loop abstracted by a struct job, devirtualized and inlined) | treat it as an implementation problem: find in the Tier1 listing why the kernel's reduction loop differs from the generated one (the extra column-ref reload, the rotated loop) and fix the kernel until it is level, keeping the form: the job a struct type argument implementing the lane interface, every call constrained and inlined, the loop written once in the kernel | backlog `feat-generated-text-2` package F (lane walk and reduction) | D149 |
| L36 | 2026-11-16 | Where the loop of a lane job lives (package F, feat-lane-walk): in the kernel once, or in each job's generated `Walk`, which the kernel inlines once per width so a uniform's broadcast sits before the loop (288 more bytes of generated text) | the walk form: the loop in each job's `Walk`, the kernel keeps the width fallback (512 → 256 → 128) and one call per run; it ships only if the A/B is level or faster at 0 B | moving the loop back into the kernel (the broadcast returns into the loop unless another hoist is found); deciding after the A/B | feat-lane-walk (F's ledger row L34 on that branch is dropped at the merge: L35 records it) |
| L37 | 2026-11-19 | C0b: the tile loads of a column loop sharing one index (offsets folded into the load; 26 fewer instructions per column of Laplacian_Tile), faster in 6 of 6 rounds at 1 thread and 5 of 6 at 4 but beyond the base spread in only 2 | keep it ("保留"): a consistent direction with strictly fewer instructions, 0 B and no row slower in every round counts as a net win | perf-c0ab 49fbb767, 2ce1e308 |
| L38 | 2026-11-22 | C16: a table's resize allocates uninitialized and zeroes only resident pages past its copy; FullCopy Grow 100k 0.78-0.99x and PageFault Grow 16M 0.88-1.00x in every round, nothing slower, 0 B, but no row beyond max(3 %, the base's spread) in every round, and the instruction count not measurable on the VM (no hardware counters) | keep it ("保留"): L37's consistent direction, 0 B and no row slower suffice when the instruction count cannot be measured; the decision record says it was not | perf-c16 93164c96, merge b8d0e755 |
| L39 | 2026-11-23 | C19's scope, after the first build moved only the unmanaged columns (gen2 over 8 worlds of 1M entities 3 -> 2) ("能换mimalloc的都换了呗……所有平台看看能不能都换mimalloc呗") | every unmanaged buffer the world owns goes onto mimalloc, not only the columns: entity records (`Meta`), entity rows (`Slots`), presence bits, change-tick summaries, index and lookup arrays of unmanaged data, scratch and sort buffers; managed columns (components holding references) stay GC arrays, since the GC must see their references. All six runtimes of L20/L24 carry the library, built by the CI and release matrix; Native AOT and WebAssembly are researched (static link, a wasm build) and fall back to the pinned heap only for a cause shown out of reach. Proof as C19's | backlog C19; perf-c19 67b83f1a, 3d9a7214, cc20d7f4 | applied on the branch (not merged) |
| L40 | 2026-11-23 | C19 and the entity records (`Meta`, 16 B a row, holding its table's reference, so moving it means a table index and one more dependent load per handle access and lookup) | move it inside C19 ("并进 C19 一起做"): `Meta` stores a table index and lives on a mimalloc block; C19 merges only after the whole change runs the A/B again and no row is slower | backlog C19; perf-c19 15beaee5, 63ceca96, a1a559b8, 80553a8a | applied on the branch (not merged) |
| L41 | 2026-11-23 | mimalloc on WebAssembly (a prebuilt browser-wasm `.a` must match the consumer's emscripten, which differs between net10 and net11) | research the source route ("研究 wasm 源码方案"): the package carries mimalloc's C sources, compiled by the app through `NativeFileReference`; measured on the live demo, kept only as a win, otherwise recorded with the cause. Native AOT keeps the `.so` published beside the executable | backlog C19; perf-c19 d52efad3, 3ac00bee | applied on the branch (not merged) |
| L42 | 2026-11-23 | mimalloc under Native AOT (today the `.so` published beside the executable) ("nativeaot 也研究一下") | research static linking too: a `.a` / `.lib` per runtime in the package with `DirectPInvoke` + `NativeLibrary` items so the executable needs no file beside it; measured (startup, WorldCreate, the AOT check), kept only as a win, otherwise recorded with the cause. Amends L41's "Native AOT keeps the `.so`" | backlog C19; perf-c19 08159767 | applied on the branch (not merged) |
| L43 | 2026-11-28 | C19 built (perf-c19 135e71a5): creation, saves and page faults much faster (ColdCreate 0.33-0.79, WorldCreate 100k 0.41, FullCopy Grow 100k 0.30), managed bytes per world about a quarter; but about a dozen families slower than the bar in both rounds (pair generated rows 1.08-1.26, RowOrder 1M 1.12-1.26, Voxel HundredTicks 50 1.20, Sparse 100k 1.10-1.14, WorldCreate 1M 1.16, TrimExcess 1.28-1.73), the pair, RowOrder, Sparse and Voxel causes not found | find the causes first ("先查清变慢原因再定"): research and fix each slower row, run the A/B again, merge only when no row is slower | backlog C19 (causes found and fixed: a6b5d9d3, ca38e59f, 05c466d2; the rows left and why) | superseded by L45 |
| L44 | 2026-11-28 | TrimExcess under C19 frees blocks of 64 KiB and up inside the call (1.28-1.73x the base, which dropped its arrays for a later GC) | defer large blocks to the next Update as small ones already are ("大块也延到下次 Update") | perf-c19 a6b5d9d3, 1a9abe5e | applied on the branch (not merged) |
| L45 | 2026-11-29 | C19 after the second round (perf-c19 6388ec3e): TrimExcess, large world creation and page faults (mimalloc's 10 ms purge delay), the pair generated rows (a NoInlining throw helper spilling the loop's refs) and RowOrder found and fixed; ColdCreate 0.32-0.72, WorldCreate 100k 0.36, FullCopy Grow 4M 0.46, gen2 halved; four families still slower in all four pairs of both A/Bs: Voxel HundredTicks 50 1.20-1.27 (a Dynamic PGO outcome, level with TieredPGO off), the Access family 1.02-1.28, SingleEntity with a filter 1.05-1.17, ChangeTracking Tick 1.08-1.13, their machine code no longer than the base's and the VM without hardware counters | merge, and leave the four families to a machine with counters ("合并，剩余四族留到有计数器的机器上查"): an exception to "no row slower", recorded in the decision record with the causes and numbers; the rows go into `owner/owner-m4.md` 5 | perf-c19, owner-m4.md 5 | applied |
| L46 | 2026-11-29 | mimalloc's purge delay under C19: freed memory, a trim's included, returns to the OS about 1 s later (arenas 10 s) instead of 10 ms, to keep a disposed world's pages for the next one | accept 1 s ("接受 1 秒"); `MIMALLOC_PURGE_DELAY` overrides it | perf-c19 ca38e59f | applied |
| L47 | 2026-11-30 | Lane shape 4 (selects under one comparison, Min / Max against constants, 15 walks): the A/B level at 0 B with large wins (Cycle, Expire, Halves, Holes, Cool), but TimerWheel's Countdown at AVX-512 rerun alone slower in all six rounds (+5.6..+15.3 %, spread 4.8), its walk's loop shorter, cause not found (lead: 4K aliasing, needs hardware counters) | merge, and check Countdown on a machine with counters ("合并，Countdown 留到有计数器的机器上查") | merge feat-lane-shapes-select; backlog owner-m4 runs | applied |
| L48 | 2026-12-01 | The lane kernel's shapes left after shape 7 named "8-byte lanes" | every lane size a vector holds, not only 8 bytes: 1, 2, 4, 8 bytes and whole values of 16, 32, 64 bytes, users' unmanaged structs included ("也不一定 8 字节吧，一直到最大的 vector 放得下的都可以吧，1 2 4 8 16 32 64 都行吧，还有用户的非托管结构体之类的") | feat-lane-shapes: shape 8 (every primitive lane size and jobs of two sizes), shape 9 (unmanaged structs of 16 / 32 / 64 bytes as whole lanes, and their fields, with Kernel.Struct and Kernel.Wide's forms); backlog | applied (shapes 8, 9 merged) |
| L49 | 2026-12-09 | Shape 9 found whole values of 16 / 32 / 64 bytes (users' structs) scalar in the emitted loops already: a new vectorized form (4 / 2 / 1 rows a vector, selects and equality on the whole value) and a benchmark first | after shape 10 (quotients, conversions) and shape 11 (negated masks) ("排在除法转换、取反之后") | feat-lane-shapes: shape 12 (branch feat-lane-shapes-whole; lane-kernel.md "Shape 12": arithmetic on whole values as flat loops, copies and selects of whole values and their equality measured and kept scalar); backlog | applied |
| L50 | 2026-12-17 | N5: npm's `easyecs` is another project's; the name of the fixed-ABI npm package | `easyecs-native` (recommended; no npm org) | backlog N5, `bindings/node/` | applied |
| L51 | 2026-12-18 | N5: crates.io and npm trust a workflow only for a package that exists, so the first version of `easyecs-sys`, `easyecs` and `easyecs-native` needs a credential | the owner publishes the first version by hand, logged in on their own machine; no repository secret at all ("我到时候本地去发布，用自己已经登录的状态。") | `release.yml` (the token fallbacks removed), verify skill "Releases", backlog owner actions | applied |
| L52 | 2026-12-20 | How far feat-lane-shapes goes after shape 32 before the finish chain (exemplar, docs, arm64 CI, M4 runs, bench sync, master) | keep building shapes until nothing in reach on this machine is left, then the finish chain ("Keep going"); JIT limits and other hardware recorded as parked with their causes | feat-lane-shapes: shape 33 onward; backlog | applied |
| L53 | 2026-12-21 | Shape 33 reverted the skip of a vector none of whose rows passes a method's last `if` (sparse writes 15-30 % faster, Turn 23-32 % slower, far more under SSE): a self-tuning walk, a public hint such as `[ForEach(RarelyPasses = true)]`, or neither | the self-tuning walk first, no new API; the hint is considered again only if the walk does not recover ChangeTracking's gain ("先做自适应（推荐）") | feat-lane-shapes: shape 34; `docs/owner-review.md`'s entry | applied |
| L54 | 2026-12-22 | Shape 34 (the self-tuning walk) recovers ChangeTracking's gain with Turn level, but one row is slower: Guard, one lane written, 10,000 rows of which 1 % pass, about 6 % at the default widths and 12 % at 256 bits (probably the predictor learning the benchmark's fixed rows; not tested on its own) | accept it and merge (recommended); the row is recorded, not hidden | the merge f88622ae; lane-kernel.md "Shape 34", "The row that lost"; a decision record in the docs pass | applied |
| L55 | 2026-12-23 | VoxelServer as two region worlds (G14), after the exemplar pass recommended dropping it: almost every system reads across a chunk's border, so it needs ghost chunks and special cases, and MultiWorld already teaches ghost rows in 255 lines | build it as G14 planned ("照原计划做") | Finish 2a: branch voxel-regions | applied |
| L56 | 2026-12-23 | (a message, not a question) Whether every other piece of example code was rewritten, and how the docs pass is done | nothing is left out ("不要有任何遗漏的东西"); the docs very likely need a large restructure, because much changed, done by the docs' own rules and with the skills that own the work ("按文档的规范来，然后调用合适的skill") | backlog Finish 2f and 3; `docs/plans/designs/docs-pass.md` | applying |
| L57 | 2026-12-23 | (a message) The examples counted as done were last changed weeks ago | they are all researched again and moved to the newest forms wherever possible ("应该都换成新写法"); the benchmarks too, in the newest forms that use the library's full performance ("用最新的写法去发挥全部的高性能部分") | `docs/plans/designs/newest-forms.md`; backlog Finish 2f | applying |
| L58 | 2026-12-24 | (a message) The docs' structure and completeness | tidy whatever is unreasonable; the order may change and goes from simple to hard uses, the advanced parts explained clearly ("从简单到难"); every part the skill asks for is written (use, cost, complexity), and everything exposed to users is explained: when to use what, and how ("只要是暴露给用户的东西，全给他讲明白") | `docs/WRITING.md`; `audit-docs`; `docs/plans/designs/docs-pass.md`, "The order of the site" | applying |
| L59 | 2026-12-24 | 719 commits carry a session link although `AGENTS.md` forbids it (since 2026-10-15; 4 are on master): keep the history, rewrite once before master, or rewrite now | rewrite the development branch once, when all work is done and before it is merged to master ("合并到 master 前统一清理"): the links removed, every commit signed again, the hashes cited in plans and records updated, then a force push; the 4 on master stay. New commits carry none | backlog Finish 6 | applying |
| L60 | 2026-12-24 | (a message) `EmitSerial` at 100,000 rows read 8-10 % slower after voxel-regions and was merged as a placement effect with the same machine code | what is slow is optimized further, not accepted ("慢的东西你得继续去优化优化") | backlog Finish 2g | applying |
| L61 | 2026-12-24 | (a message) mimalloc behind the rows merged as slower (L45), and the two open items of 2g | study whether mimalloc is still needed, its gains against its costs, and remove it if it does more harm than good ("看看到底是利大于弊，还是弊大于利"); slower rows are optimized; `Math.Clamp` with bounds of the pass and a bulk `Instantiate` without handles are built, with their docs ("那你把这两个给做了呗") | backlog Finish 2g; mimalloc stays (D170: three allocators against the code before it); Clamp 85a0bdaf; bulk creation by count 27ffdc36; the slow rows of L45 fixed in the code | applying: the last slow rows |
| L62 | 2026-12-25 | (a message, quoting the byte-column walk and EECS086) both were found and not yet finished | finish both, then the whole backlog ("这些问题你也修好，然后把backlog全做完") | backlog: Finish 2g, 2c, 2f, 3, then 4-6 | applying |
| L63 | 2026-12-25 | (a message) The home page, the README and the comparison's numbers and cases | review the home page and the README and change what needs it; improve the comparison's cases where they fall short, then measure again ("首页和readme也看看要不要改，性能对比的数字和测试例子看看也要不要改进后重跑") | backlog Finish 6a; branches comparison-cases, home-readme | applying |
| L64 | 2026-12-25 | (a message) The home page shows a plain movement loop, and its 44x is of October | the home page shows the most impressive code the generator writes; the biggest lead measured again, and every number in the docs and on the site replaced by the new measurement ("首页应该放出生成的最具有亮点的代码，然后就是现在真的只是快44倍吗，你再量量，反正所有文档和网页等的数字测量这些都得改改") | backlog: Finish 5a, 6 | applying |
| L65 | 2026-12-25 | (a message) The generated code on the pages uses `LI`, `LF`, `__c1_0` | users cannot read those names: generated code is shown as public .NET vector calls with readable names ("文档上生成的代码LI这种用户似乎看不懂吧") | home page, README, index, getting-started, hello-world, example; the rule in docs/WRITING.md "Code" | applied |
| L66 | 2026-12-25 | (a message) The performance images of the README and elsewhere | every image with numbers is redrawn with the new measurement ("readme等地方的性能对比的图也应该更新了，看看都更新了没"); the two committed ones were of October 19 | both sync scripts redraw them; redrawn at backlog Finish 6 | applying |
