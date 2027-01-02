# Docs to-dos collected while the code changes (for the docs pass, #141)

Order agreed with the owner: code first, docs checked and updated in full once at the end.

## Sweep 2026-11-07: read this first (corrections, merged items, missing items, drafts)

The audit sweep of 2026-11-07 (reports: plans, core, generator, analyzer, code, naming, perf, docs) checked this file
against the code at f9faa23. What changed in the file itself:

- **Targets fixed in place** (pages that do not exist): `guide/analyzers` -> `guide/help/analyzer`; `guide/emit` ->
  `guide/performance/threading#emit`; `guide/reductions` -> `guide/performance/threading#reductions`; `guide/worlds` ->
  `guide/saves/migration-and-unload#move-entities` and `samples/multi-world`; `guide/vector-loops` and
  `guide/vectorization` -> `guide/performance/vector-loops`; `guide/parallel` -> `guide/performance/threading#parallel-foreach-methods`;
  `guide/neighbors` -> `guide/pairs` (a new page, see feat-locality-pairs); `guide/prefetch` -> `guide/performance/threading#lookups`;
  `guide/pairs.mdx` marked a new page; `tiles.mdx` -> `guide/performance/grids`. A page not in `docs/content/guide` today is
  written only where a to-do says "new page" (`guide/pairs`, the fusion page, the views page, the lambda-pass page).
- **Facts fixed in place:** `QueryOptions.ParallelChunkRows` is `World.ParallelChunkRows`; the analyzer range is
  EECS002-EECS123 (S1); `[IndexKey]`, `[ForEach(ChunkRows)]` and `[Archetype]` never shipped, so they get no migration
  entry (S2, S3); EECS109 became a Warning with backlog A2 (an Info with the reason when the walk cannot be a [Drain] method).
- **Duplicates merged:** the clusters below (S1-S6) are one item each; the scattered lines point here. The two
  sections each of feat-prefetch-gate, WP5 and WP5b are now one section each (the later one moved under the earlier).
- **Checked off:** the stale ApiDocs zh entries (c24847b), fix-zh-reference, D129's record, the `[Drain]` rename in
  api / glossary / README / cheat sheet (23b2b1e), and six boxes of "Performance checks" / "Also in 4.8" done by
  earlier branches.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 4 internal)

### Merged items

- [x] (W14: docs: the pages say EECS002-138; only .claude/skills/audit-analyzer/SKILL.md still says EECS133) **S1. The analyzer's range is EECS002-EECS123** (was 86, 114, 168, 176, 187, 225). Pages that still say
      EECS002-089: `README.md` (73, 111), `comparison.mdx` (73), `faq.mdx` (36), `features.mdx` (751),
      `guide/help/analyzer.mdx` (seoTitle, description: 3-4), `guide/help/common-mistakes.mdx` (1175),
      `guide/help/troubleshooting.mdx` (478), `vs-friflo.mdx` (40), and each zh twin; `architecture.mdx` (281) says
      EECS002-EECS103. The instruction files (root `AGENTS.md` "analyzer lists EECS002-089",
      `src/EasyEcs.Generator/AGENTS.md` 135-136 "EECS002-103", `.claude/skills/audit-analyzer/SKILL.md`) are the
      analyzer lane's (backlog). The analyzer page also says which ids are unused: EECS018, EECS029 and EECS082
      retired, EECS110-EECS114 never given.
- [x] (W14: docs: README, changelog, migration use ChunkSize) **S2. `ChunkRows` -> `ChunkSize`, `World.ParallelChunkRows` -> `World.MaxChunkSize`** (was 206, 207, 1025,
      1048-1049, 1567; owner, 2026-11-07: `MaxChunkRows` becomes `MaxChunkSize`, backlog renames lane). The changelog
      4.8 (en + zh) says `ChunkRows` four times and `chunkRows:` twice, `README.md:335` too: write `ChunkSize` /
      `chunkSize:` (never released, no migration). `World.ParallelChunkRows` shipped in 4.7: a migration section
      (`#v4-8-...`, "`World.ParallelChunkRows` is `World.MaxChunkSize`", the CS0117 code fix the renames lane adds), a
      "Changes that need code changes" changelog line, a README What's new line. `docs/scripts/search-expectations.json`:
      the en query `ChunkRows` -> `ChunkSize`. The threading guide's chunk section (207) stays its own item. (changelog, migration: done)
- [x] (W14: docs: D129; no page uses the old name) **S3. `[IndexKey]` -> `[LookupKey]`** (was 107, 206, 1059). Never released: no migration entry, no alias, no code
      fix (the renames lane deletes `RenamedAttributes`, owner 2026-11-07). The changelog (197, 216, en + zh) names
      `[LookupKey]` only. **Amend D129** (en + zh): its "a code fix renames it" becomes "`[IndexKey]` never shipped, so
      no code fix, alias or migration entry (D141's rule)". The same holds for `RenamedArguments`
      (`ChunkRows` -> `ChunkSize`), which D130 or the reference-design record must not promise either.
      Owner, 2026-11-07: the other migration fixes from forms that never shipped are deleted too (hook attributes,
      `[GroupBy]` on the struct, EntityRandom's tick by hand; backlog R4): no page or record may still promise them
      (decisions, migration, analyzer.mdx, AGENTS.md's CodeFixes line, en + zh). (changelog, migration: done)
- [x] (W12: D147) **S7. The prefetch gates' decision record** (en + zh): proven only on this VM's 260 MiB LLC; a run on an x86 box
      with a 32 MiB LLC (`owner-m4.md`, "Not on the M4") is what would move a gate. Owner, 2026-11-07: that run is not made.
- [x] **S4. Stale ApiDocs zh entries** (was 133, 170): done in c24847b.
- [x] (done: W10) **S5. Glossary (glossary.mdx + zh, and tools/docs/ApiDocs/zh/README.md for zh terms), one pass** (was 430 ordered
      table / cluster / box / margin / cadence, 1037-1041 source fields, 1209 ghost row / halo exchange, 1360 Jacobi /
      Gauss-Seidel / red-black / multicolor (glossary.mdx entries, not only the ApiDocs glossary), 1975 column walk,
      the tile layers line of WP5b). Add: shader (grids, high-performance, samples/voxel-server), Dirichlet (grids),
      prefetch (architecture, why-fast, what-is-ecs), gather (analyzer, systems, threading, roadmap,
      samples/voxel-server), stream compaction (high-performance, threading, api), entity method, cell method, sweep,
      `[Accumulate]`, `MaxRows` (budget). zh rows the pages already use (naming sweep A2): cell 格子, layer 层, step 推进
      (never 步进: rewrite `guide/performance/grids.zh.mdx` 342, 419, 452-453, 479, 677, 687), sweep 扫描, settle 收敛, texture 纹理,
      budget 预算, accumulate 累计 (adding per row stays 累加), `[MinBy]` / `[MaxBy]` 取最小者 / 取最大者 (MPI's
      MINLOC). Move the paragraph "A sample's domain words ..." (tools/docs/ApiDocs/zh/README.md 63-64) below the table:
      every row after it no longer renders as a table. A terrain chunk is 地形, never 区块: `tools/docs/ApiDocs/zh/columns.xml`
      5-6 (是区块的地面 -> 是一片地形的地面; 和区块方块的 -> 和这片地形方块的), `foreachattribute.xml` 82
      (要加载或保存的区块 -> 要加载或保存的地形), `itilelayers.xml` 7 (一个区块的水能到的层 -> 一片地形里水能到的层);
      regenerate the reference (lint:terms rejects 区块). After the renames lane: `Columns<TTile>` is `Ground<TTile>`
      (地面) and the column walk `TileColumns` (列遍历), so 列 means a table's column and a tile's x position only.
- [x] (W13: one pair-method bullet in the skill) **S6. The public skill: a neighbor search is a pair method** (was the two lines under feat-locality-pairs and
      feat-pairs-2): the form, writes of the neighbor (`[Neighbor] ref`), results and `Mut<T>` in it, one paragraph.

### Missing from this file until the sweep (docs report A-F, analyzer report 2, naming report A-B)

Breaking changes since v4.7.0 (highest priority):
- [x] (W14: docs: analyzer page, changelog) **Eight rules went from Info to Warning, and EECS055 warns for fixable reasons** (a41a2e3: EECS033, 039, 065,
      067, 080, 084, 086, 089; ff8440f: EECS055). A build treating warnings as errors breaks: changelog
      #v4-8-0-breaking (it lists only 027/030/060/061/071), migration #v4-8-analyzer (covers 027/030/053/060/061/071;
      `migration.mdx:18` "Two analyzer rules report more code, and three warnings are new" is wrong), README. Pages:
      `guide/help/analyzer.mdx` table rows (EECS033, 039, 055, 065, 067, 080, 084, 086, 089 say Info; EECS055 and EECS086
      report Warning or Info by case) and the intro (11-25: "a suggestion (Info) means the same cost written shorter
      (EECS033, EECS039)", EECS055 "a suggestion"), zh too; `skills/easyecs/SKILL.md` 169 ("EECS055 (a suggestion)") and
      204 ("The suggestions, EECS033 and EECS039"). Write the severities the code has after Finish 2b. (changelog, migration: done)
- [x] (W14: docs: changelog, README) **`[WithAny<T>]` (one type, stacked) and `QueryFilter.WithAny<T>()` were removed** (b6c7c0b; v4.7.0
      `ForEachAttributes.cs:66`): a migration section "WithAny takes the set" with the CS0305 code fix
      (`EasyEcsCodeFixes.Declarations.cs`), a changelog breaking line, a README What's new line; `migration.mdx:18`
      "Everything else written for 4.7 compiles unchanged" is false. (changelog, migration: done)
- [x] (W14: docs: analyzer#migration-fix) **The compiler-error migration fixes** on the analyzer page (#migration-fix covers class systems on CS0246 only)
      and in migration: CS0305 (`WithAny` merged). Only forms released in 4.7 get one: the other fixes of
      `EasyEcsCodeFixes.Declarations.cs` (the hook attributes, `[GroupBy]` on a struct, `EntityRandom`'s tick) are for
      forms that never shipped either; whether they go like `RenamedAttributes` is an open question for the owner. (migration: done)
- [x] (W12: D115-D117) **D115-D117 have no draft anywhere** (87 only reserved the numbers): write them from the commits: hooks found by
      name and EECS090 (3157a68), `WithAny` takes 2 to 9 types (b6c7c0b), `[GroupBy]` on the grouped member (0052f49),
      the world advancing `EntityRandom.Tick` on every Update (45d6170). Four choices in three numbers: the pass merges
      two or takes the next free number. `decisions.mdx:141` (the list of numbers never used) changes with them.

`guide/help/analyzer.mdx` + zh:
- [x] Sections, table rows and fix lines for **EECS090-EECS109 and EECS115-EECS123** (29 ids; F1 in the IDE lands on a
      missing `#eecsNNN` anchor for each). No entry anywhere in this file yet: **EECS099, EECS100, EECS101, EECS102**;
      one line only: EECS094, EECS098, EECS119, EECS123. The "Fix" column of EECS055 (the split,
      `EasyEcsCodeFixes.Split.cs`) and EECS086 (to `Reduce<T>` / `[Accumulate]`) is empty though both have fixes.
- [x] (W14: the guard test exists: tests/EasyEcs.UnitTest/Analyzer/AnalyzerTests.Docs.cs) The guard test (backlog, docs-pass lane): every descriptor id has an `[#eecsNNN]` anchor on both pages and the
      table's severity equals the descriptor's (Warning / Info for EECS055, 069, 086, 106, 107).
- [x] (W13: named beside EECS122) `skills/easyecs/SKILL.md` never names EECS021 (an entry point colliding with a member).

`api.mdx` + zh and the reference:
- [x] (done: W10) Run `tools/docs/ApiDocs` first and read its problem list: 384 reference members show no "Complexity" line though
      `api.mdx` has rows for many (Emit Add / AddRange 228, Lookup Has / Read 244, EntityRandom 236, DynamicBuffer
      FillPool 168, RowClusters 66 / 332, EntitySpan Clusters 335, World Query / Read 191-192): the reference is older
      than the rows, or the rows do not match ApiDocs' lookup.
- [x] (done: W10) Complexity rows missing: `[ForEach].FusionMode` and `.MaxRows` as properties, `GaussSeidelAttribute.MaxSweeps`,
      `Tile<,>.Write` / `ColdStart` (was `Restart`; `Sweep` is at its own to-do), `SystemInfo.FusedWith` / `Loops`,
      `OrderByAttribute.Box` / `Interval` / `Margin`, `SystemStats`' members, `WorldSnapshot.EntityCount`.
- [x] (done: W10) `api.mdx:66` (zh 63) shows `RowClusters.Pairs(reach, into)`: the code is `Pairs(float cutoff, ...)`.

Every guide page (en + zh):
- [x] (W14: docs: WRITING.md has the anatomy; threading#best-practices written) **"Best practices": settle the page anatomy first.** The audit-docs skill (part 3: "best practices: what the
      battle server and samples do and why") requires the part; `docs/WRITING.md` "Page anatomy" lists eight parts
      without it, and none of the 27 guide pages (nor the zh twins) has one. One to-do for both files, before any page
      is written: add "Best practices" to WRITING.md's anatomy (recommended: after "How to use it fast", the habits the
      battle server and the samples follow, each with its reason and a link to the code) and keep the skill's part as
      it is; or fold the part into "How to use it fast" in both files. Then every guide page follows the one rule.
- [x] (W14: docs: grids, high-performance, pairs, threading have it) **"Before you start"** on the advanced pages: `guide/performance/high-performance` (lanes, masks, gathers, stream
      compaction), `guide/performance/threading` (reductions after OpenMP, chunks), the new fusion and pairs pages (grids has its
      to-do at "Owner request 2026-10-24").
- [x] (W14: docs: tabs added on change-tracking and cleanup-and-disable; singletons, saves and the other listed guide pages have them or (bulk, snapshots) generate nothing to show; samples without tabs include their real files and link to the guide page that shows the generated form) **"You write / The generator writes" tabs** on `index.mdx`, `getting-started.mdx`, `cheat-sheet.mdx`, every
      `samples/*.mdx`, and the guide pages bulk, change-tracking, cleanup-and-disable, hierarchy
      (`ChildOfEcsExtensions`), prefabs (`[Prefab]` -> `X.Prefab`), saves (`TypeRegistry`, `[NotSaved]`), singletons
      (`world.X`), snapshots; README: a `<details>` "What the generator writes" under each headline example. (cheat-sheet: done)

Features missing from where they belong:
- [x] (W13: an entry or a named member for each) **`features.mdx` + zh** has none of the 4.8 features: `[View]`, `[Prefab]` declarations, pass fusion, pair
      methods (`[Neighbor]`), ordered tables (`[OrderBy]`, `world.Clusters<T>`), `[Accumulate]`, `[Drain]`,
      `[ForEach(MaxRows)]`, `CopyEntities<TTag>`, `ReserveBuffers`, cell methods (`Cell<,>`), `[GaussSeidel]` /
      `ColdStart` / `Sweep`, `ITileLayers`, `c.Columns`, `ExchangeHalo` (lambda passes at "feat-inline"). After
      Finish 1a also `[Tile]`, `[UniqueKey(SlotsPerAxis)]`, `[MinBy]` / `[MaxBy]`.
- [x] (done: W10) **`cheat-sheet.mdx` + zh**: `[Accumulate]`, `[Drain]`, `[OrderBy]`, `[Neighbor]`, `[GaussSeidel]`, `MaxRows`,
      `FusionMode`, `Cell<,>`, `ITileLayers`, `c.Columns`, `CopyEntities`, `ReserveBuffers`, `ExchangeHalo` (views and
      lambdas have their to-dos).
- [x] (W13: added, checked against today's forms) **The public skill**: `[Drain]`, `[Accumulate]`, cell methods `Cell<,>`, `ITileLayers`, `ReserveBuffers`, pass
      fusion / `FusionMode`.
- [x] (W14: docs: BattleServer.cs and example.mdx use them) **`BattleServer.cs` and the `example.mdx` walkthrough** use none of `[View]`, `[Prefab]`, `[Drain]`,
      `[Neighbor]`, lambda passes (views and `[Accumulate]` have to-dos): give each a place with the exemplar pass
      (backlog Finish 2c), then the walkthrough.
- [x] (W13: added; `lint:search` 114 of 114) **`docs/scripts/search-expectations.json`**: queries (en + zh) for views, prefab declarations, lambda passes,
      fusion, pair methods, ordered tables, `[Accumulate]`, `[Drain]`, cell methods, `[GaussSeidel]`, `MaxRows`,
      `CopyEntities` (with EntityMethod, Consume, entity.Run of "Final pass").
- [x] (W14: obsolete: the roadmap has no such text now) **`roadmap.mdx` + zh**: "Push halos" (#push-halo) names `Tile<TCell, TTile>.Pad` (now `ExchangeHalo`) and
      describes as planned the edge wake-up sleeping tiles already do: rewrite it when feat-later-halos merges (shipped,
      or what is left); #pair-form "Next: the generated pair form itself" (`[Neighbor]` shipped); "Vector loops: the
      forms left for later" after feat-inner-loops' item (g) merges (what shipped leaves, Pow is partly done); the
      Dropped line of D77 is contradicted by `Cell<,>` (D77's rewrite at WP5).
- [x] (W12: D90) **D90** ("Left for later": masked words of parallel methods, `Maybe<T>` in parallel and narrow lanes, masked
      words of narrow lanes and wide rows, Atan2 / Asin / Pow, `Vector2.Clamp`): rewrite after item (g) merges.

Stale names and examples on non-history pages:
- [x] (W14: docs: snapshots says copy-on-write) `guide/saves/snapshots.mdx:293` ("Buffers are copied") and its zh twin contradict copy-on-write buffers (`:81` is at
      fix-ci's item).
- [x] (W14: docs: only the rename table of decisions names it) `README.md:340` `IDirectIndexed<TKey>` -> `IDirectMapped<TKey>`, and the changelog 4.8 (en + zh). (changelog: done)
- [x] (W11: the tiles entry was rewritten) Changelog 4.8: "`Pad` copies the tile ..." -> `ExchangeHalo`.
- [x] (W14: docs: only the warning on the singletons page reads it that way) Three pages read `GetSingleton<Emitted<T>>()`, which throws before the first pass emitted anything
      (finish-scan.md item 9): `guide/performance/threading.mdx` (619, 810), `guide/help/common-mistakes.mdx` (1059, 1076),
      `guide/help/analyzer.mdx` (2360), zh too: write `GetOrAddSingleton`, as the samples do.

Decisions and records the reports found missing:
- [x] (W12: D135) **The inliner's limit, checked** (backlog Later, done in code): with D135, `MAX_INL_LCLS = 32` is RyuJIT's constant
      for every target (x64, ARM64, ReadyToRun, Native AOT) and counts IL locals, which no vector width changes; Mono
      (the WebAssembly demo) has no locals limit, an IL size limit of 20 bytes (30 LLVM AOT, 100 LLVM JIT) that
      `AggressiveInlining` lifts, an inline depth of 10, no inlining of methods with exception clauses: every helper a
      loop inlines keeps `AggressiveInlining`. CI runs `tools/perf/inlining.sh` on x64 and arm64 (turned off split: 22 failed
      inlines, exit 1).
- [x] (W12: D144) **The reference-design renames of 2026-10-27** (naming sweep A1): one record like D141 naming each old -> new and
      its source term: `ChunkSize` (OpenMP's chunk size), `MaxChunkSize` (was `ParallelChunkRows`, then
      `MaxChunkRows`), `IDirectMapped` (a direct-mapped cache), `Lanes.Selection` (a selection vector, was
      `RowNumbers`), `Lanes.Ballot` (CUDA's ballot), `TileStencil` (was `TileReads`), `TileBoundary.Border` (a
      Dirichlet boundary). The reasons live only in dc9cfe4 and 24bb649 today.
- [x] (W12: D144) **`MaxRows` / `World.ForEachCollected`** (naming sweep B1): a record of why the one `ForEach*` name that runs
      outside a pass keeps the prefix (the collected form of a `[ForEach]` method; chosen by the owner 2026-10-30), and
      the names the owner kept on 2026-11-07 against the naming sweep: the entry-point class `{Owner}ForEach` (not
      `{Owner}Passes`) and `CopyEntities<TTag>` (not `CopyEntitiesWith`), each with its reason.
- [x] (W7) **The countdown timers' lesson** (owner-review "Countdown timers", owner 2026-11-07): where a timer is shown
      (`guide/changes/structural-changes`, `getting-started`, `project-structure`), say that an absolute deadline read every
      tick and written once (`clock.Tick < cooldown.Until`, VoxelServer's Zombies) writes no row per tick, and when a
      countdown is still the right form (the entity does more than go when it runs out).
- [x] (W14: the demo rebuilt with every merge that changes Core or the demo) **The live demo's comparison** (owner, 2026-11-07): `MovementBatchSystem.Move` (and `DragBatchSystem`) become the
      plain form, so `demo.mdx` + zh compare the generated vector loop with the per-entity loop (`SimdMode.Off`), not
      hand SIMD with generated SIMD; `demo/EasyEcs.Demo/Groups.cs` (6-11) and the host's labels follow; the page
      includes the new files; `bun run demo:build` and commit `docs/public/demo`.

Owner's naming decisions of 2026-11-07 (backlog renames lane): every page, fence and reference entry uses
`tile.ColdStart(value)` (not `Restart`), `Ground<TTile>` (not `Columns<TTile>`), `TileColumns<…>` (not
`TileColumnWalk<…>`), `World.MaxChunkSize`; every existing to-do of this file that names the old ones means the new.

### owner-review settled 2026-11-07: decision drafts (en + zh)

The owner settled six entries of `docs/owner-review.md` as "not built" (or done) and removed them from it. Each
becomes a decision record (decisions.mdx + .zh.mdx, the next free numbers at the pass, or a "Considered" paragraph of
the record named) and a line of the roadmap's Dropped list (roadmap.mdx + zh, linking the record):

- [x] (W14: docs: roadmap, Dropped) Roadmap Dropped (en + zh), one line each: the tile handed out by `Enter`; a lane-shift helper for tiles;
      `Rows()` turning odd `[GaussSeidel]` sweeps by itself; prefaulting copies, a pool of disposed worlds' columns and
      prefault against huge-page refaults; `[Accumulate]` users sharing a stage; the hand-written step + commit as the
      recommended tile form (replaced by the generated ping-pong step).
- [x] (W12: D162-D164, D156) The six records below (en + zh).

**1. The tile handed out by `Enter` (feat-owner-calls (e), 2026-10-31; fold into the tile steps' record).**

en: *Not built: `Enter` handing the tile out.* `TileSteps.Enter(tile, out Tile stepped)` read the thread's frame once
and handed it to the method's tile, `Sweep` and `Leave` (80fbdcb, reverted). Tier1 of TileActive's PingPong pass,
base against head: `Enter` 709 -> 802 B (173 -> 196 instructions, 8 -> 15 stack operands), `Leave` 541 -> 469 B, the
job 1187 -> 1173 B, the walk over awake tiles 2509 -> 2436 B; thread-static base reads per tile 3 -> 2. It saves one
helper call of a few nanoseconds against a step of microseconds, and adds an out tile zeroed, built on the stack and
copied through memory (an out parameter is a pointer, never a register). TileActive PingPong and TileWoken Woken
flipped sign between two interleaved rounds: a wash. What would change it: a pass whose tiles step in well under a
microsecond (a 4x4 tile of a cheap rule); the generator would then pass the frame as a field of the job read once per
chunk, without an out tile.

zh: *不做：由 `Enter` 交出瓦片。* `TileSteps.Enter(tile, out Tile stepped)` 每块瓦片只读一次线程的帧，再交给方法的
瓦片、`Sweep` 和 `Leave`（80fbdcb，已撤回）。TileActive 的 PingPong 遍历的 Tier1 代码，前后对比：`Enter` 709 -> 802
字节（173 -> 196 条指令，栈操作数 8 -> 15），`Leave` 541 -> 469 字节，作业 1187 -> 1173 字节，遍历醒着的瓦片 2509 ->
2436 字节；每块瓦片读线程静态基址 3 次 -> 2 次。它省下一次几纳秒的辅助调用（一步要几微秒），却多出一块先清零、在栈上
构造、再经内存复制出去的 out 瓦片（out 参数是指针，进不了寄存器）。两轮交替测量中 TileActive PingPong 和 TileWoken
Woken 的正负号互换：持平。什么会改变结论：瓦片一步远低于一微秒的遍历（规则便宜的 4x4 瓦片）；那时生成器把帧作为作业
的字段、每块只读一次传进去，不用 out 瓦片。

**2. A lane-shift helper for tiles (feat-field-gaps, 8c, 2026-10-30).**

en: *Not built: `FromEast(v, n)` / `FromWest(v, n)`.* The scent's in-row scan shifts a vector the method computed, not
cells the tile holds (those are `Load128(x ± n)` already), so the helper would be a general SIMD helper, one
`Vector128.Shuffle(v, Vector128<byte>.Indices ± n)` (PSHUFB, NEON TBL), not tile or ECS code; it saved the sample two
one-line helpers. What would change it: a second sample or a docs example writing the same shifts.

zh: *不做：`FromEast(v, n)` / `FromWest(v, n)`。* 气味在行内的扫描移动的是方法算出来的向量，不是瓦片里的格子（格子
已经可以 `Load128(x ± n)`），所以这个辅助是通用的 SIMD 辅助：一次 `Vector128.Shuffle(v, Vector128<byte>.Indices ± n)`
（PSHUFB，NEON TBL），不属于瓦片或 ECS；它只给示例省下两个一行的辅助方法。什么会改变结论：第二个示例或文档例子写了同样
的移位。

**3. `Rows()` turning odd `[GaussSeidel]` sweeps by itself (feat-owner-calls (f), e58fb0b, reverted).**

en: *Not built: `Rows()` walking odd sweeps from the last row.* `TileTurnBenchmark` settled a glow written with
`Rows()` while its springs move, forwards against turned, plus a control set up as the turned one but walking
forwards. 4 springs visit 9 % (hop 1) and 18 % (hop 8) fewer rows turned (sweeps 281 -> 262, 1,116 -> 922); 256
springs visit the same rows in the same sweeps both ways. Three rounds, us, 1 thread, forwards / turned (/ control):
4 springs hop 1: 262 / 271, 260 / 263, 273 / 270 / 277; hop 8: 1,016 / 958, 994 / 952, 1,026 / 955 / 1,013; 256
springs hop 1: 976 / 1,028, 951 / 1,082, 982 / 1,037 / 1,015; hop 8: 2,225 / 2,303, 2,226 / 2,396, 2,203 / 2,462 /
2,175. Turned wins 4-7 % where it saves rows and loses 3-14 % where it saves none; the control measures as forwards,
so the loss is the turned walk (the Tier1 walk differs by one predicted branch and an `lzcnt` for a `tzcnt`; what is
left is the descending addresses against the hardware prefetcher, which this VM's missing counters cannot show). A
method that pays for turning turns with `tile.Sweep` (the scent). What would change it: a field written with `Rows()`
whose sweeps fall by far more than 18 % when turned, or counters showing the loss is not the access order.

zh: *不做：`Rows()` 自己把奇数次扫描从最后一行倒着走。* `TileTurnBenchmark` 让一片用 `Rows()` 写的光晕在光源移动时
收敛，正向对比反向，另有一个按反向准备、却正向遍历的对照进程。4 个光源时反向少走 9 %（跳 1）和 18 %（跳 8）的行（扫描
次数 281 -> 262，1,116 -> 922）；256 个光源时两种方向走的行和扫描次数相同。三轮，微秒，单线程，正向 / 反向（/ 对照）：
4 个光源跳 1：262 / 271，260 / 263，273 / 270 / 277；跳 8：1,016 / 958，994 / 952，1,026 / 955 / 1,013；256 个光源跳
1：976 / 1,028，951 / 1,082，982 / 1,037 / 1,015；跳 8：2,225 / 2,303，2,226 / 2,396，2,203 / 2,462 / 2,175。反向在
省行时快 4-7 %，不省行时慢 3-14 %；对照与正向一致，所以慢在反向遍历本身（Tier1 只差一个可预测的分支，以及 `lzcnt`
换 `tzcnt`；剩下的是地址递减对硬件预取的影响，这台虚拟机没有硬件计数器可以证明）。需要换方向的方法用 `tile.Sweep`
自己换（气味就是这样）。什么会改变结论：一片用 `Rows()` 写的场，反向后扫描次数减少远超 18 %；或硬件计数器表明慢的
原因不是访问顺序。

**4. Page faults: what was tried and not kept (feat-page-faults, 2026-10-31; the "Considered" part of its record,
"feat-page-faults" below).**

en: *Kept: a user's reservation faulted in (`MADV_POPULATE_WRITE`). Not kept:* (a) **prefault to cut the cost of
huge-page faults**: one call costs what the first touch costs with 2 MiB pages (128 MiB freed 4 s earlier: 536 ms
touched against 572 ms populated, spread 41-50 ms); the time is the host's: the reference VM (Firecracker, free page
reporting at order 9) hands free 2 MiB blocks back and faults them back 4 KiB at a time (stime 187 of the 536 ms); with
4 KiB pages the touch takes 67 ms and populating saves the trap per page (53 ms, 1.27x). (b) **Prefaulting every sized
array** (a load's, a restore's, a snapshot's tables, `CreateEntities`' rows): a load at 1M entities with huge pages
1.04-1.06x slower in two rounds (populating zeroes the whole array before the copy writes it, out of the cache by
then); the resident-window walk was the other cost, skipped through `mincore`. (c) **Keeping a disposed world's columns
for the next world** (a process-wide spare list, 1 GiB at most): allocations halved (Create 16M 732 -> 366 MB) but
faults did not move (31,252 against 31,257 per op), Create 16M 1.06x and InstantiateEach 16M 1.08x slower: the GC
already hands a freed large array's memory back resident. (d) **The GC's settings** are the host's: at 16M
`GCRetainVM` and `GCgen0size` changed no count; `GCConserveMemory=5` added 20-65 % faults and made Grow, Load, Capture
and InstantiateEach 1.2-1.6x slower; the segments GC tripled the faults of a load and an InstantiateEach and made
Capture 1.5x and InstantiateEach 1.2x slower. What would change it: (a) a host that does not report free pages (bare
metal, most cloud VMs), where nothing is left to cut; (c) a workload that disposes and recreates worlds of one shape
faster than the GC collects (now the native-columns work item, `docs/plans/designs/native-columns.md`).

zh: *保留：用户预留的数组在预留时预先缺页（`MADV_POPULATE_WRITE`）。不保留：*（a）**用预先缺页减少大页缺页的开销**：
用 2 MiB 页时一次调用的开销等于第一次触碰（4 秒前释放的 128 MiB：触碰 536 ms，预先缺页 572 ms，波动 41-50 ms）；时间
花在宿主机上：参考虚拟机（Firecracker，order 9 的空闲页上报）把空闲的 2 MiB 块交还宿主机，宿主机再按 4 KiB 一页缺页
补回（536 ms 中 stime 187 ms）；用 4 KiB 页时触碰只要 67 ms，预先缺页省下每页一次陷入（53 ms，1.27 倍）。（b）**所有按
大小分配的数组都预先缺页**（加载、恢复、快照的表，`CreateEntities` 的行）：用大页加载 1M 实体，两轮都慢 1.04-1.06 倍
（预先缺页在复制写入前把整个数组清零，到复制时已不在缓存里）；另一项开销是遍历常驻窗口，用 `mincore` 跳过。（c）**把
释放的世界的列留给下一个世界**（进程级备用列表，最多 1 GiB）：分配减半（Create 16M 732 -> 366 MB），缺页不变（每次
31,252 对 31,257），Create 16M 慢 1.06 倍，InstantiateEach 16M 慢 1.08 倍：GC 本来就把释放的大数组内存常驻地交回。
（d）**GC 的设置**由宿主程序决定：16M 时 `GCRetainVM` 和 `GCgen0size` 不改变计数；`GCConserveMemory=5` 多出 20-65 %
缺页，Grow、Load、Capture、InstantiateEach 慢 1.2-1.6 倍；分段 GC 让加载和 InstantiateEach 的缺页变成三倍，Capture 慢
1.5 倍，InstantiateEach 慢 1.2 倍。什么会改变结论：（a）不上报空闲页的宿主（裸机、多数云虚拟机），那里已无可省；（c）
比 GC 回收更快地释放、重建同样形状世界的工作负载（现在是原生列的工作项，`docs/plans/designs/native-columns.md`）。

**5. `[Accumulate]` users sharing a stage (voxel-rewrite.md GA2, feat-later-accumulate, 2026-11-02).**

en: *Not built: no stage is lost to an `[Accumulate]` singleton.* The proposal: systems that only add into one
`[Accumulate]` singleton do not conflict, share a stage, and their pass results are combined into the singleton in
registration order when the stage ends. The VoxelServer's schedule (784260d, `--schedule`): 45 systems in 42 stages,
29 systems run alone (an `Entity` or `World` parameter, an `OnUpdate`, a `[Consume]` or `MaxRows` method, no
`[ForEach]`), and every one of them that writes `Stats` runs alone for those reasons; the three that add to a total
without running alone (WaterCommit, Float, SendChunks) sit between systems that run alone or conflict on components.
After the rewrite (totals folded into `[Accumulate] Stats`, WaterCommit deleted) the same holds, and BattleServer's
`Battle` is written by one system that does not run alone. So a shared-total rule would merge no stage. What would
change it: a world where two consecutive systems that do not run alone conflict only on one `[Accumulate]` singleton
(the schedule's "Registration order only" line names just that singleton); the design then stays as GA2 states it
(each pass's result per system, combined in registration order at the stage end, the bits of the serial run).

zh: *不做：没有阶段因 `[Accumulate]` 单例而丢失。* 提议是：只往同一个 `[Accumulate]` 单例累加的系统互不冲突，可以同处
一个阶段，阶段结束时按注册顺序把各次遍历的结果合进单例。VoxelServer 的调度（784260d，`--schedule`）：45 个系统分在 42
个阶段，29 个系统单独运行（有 `Entity` 或 `World` 参数、有 `OnUpdate`、是 `[Consume]` 或 `MaxRows` 方法、没有
`[ForEach]`），其中写 `Stats` 的都是因为这些原因单独运行；三个不单独运行却累加总数的系统（WaterCommit、Float、
SendChunks）夹在单独运行或在组件上冲突的系统之间。重写之后（总数并进 `[Accumulate] Stats`，WaterCommit 删除）依然如此，
BattleServer 的 `Battle` 也只由一个不单独运行的系统写入。所以共享总数的规则一个阶段也合并不了。什么会改变结论：某个
世界里两个相邻、都不单独运行的系统只在一个 `[Accumulate]` 单例上冲突（调度的“Registration order only”一行只列出这个
单例）；设计仍按 GA2：每个系统的遍历结果分开保存，阶段结束时按注册顺序合并，与串行运行逐位相同。

**6. The generated ping-pong step against step + commit by hand (feat-tiles-pingpong, merged 2026-10-29; fold into the
ping-pong step's record, "feat-tiles-pingpong" below).**

en: *Settled: the generated step is the form; the read fix shipped.* After the Tier1 review the `ref Tile` step beat
the hand-written step + commit past the last-level cache (Blur9 512x512: 198 against 255-260 ms at 1 thread, 72
against 88-92 ms at 4) and in sparse fields (about 2x at every share of awake tiles), and lost in cache (Blur9 32x32
529 against 473-505 us, Laplacian 580 against 436-476 us at 1 thread) to the Tile API's checked column loads, which the
by-value form paid too. The fix shipped: tile loads checked once per column loop (feat-tile-reads: Laplacian column
loop 61 -> 47 instructions, Blur 42 -> 36; Laplacian ping-pong 0.92-0.99x, Blur9 0.94-1.01x in cache) and
`c.Columns(step)` with `col.Store` (feat-owner-calls (c): 52 -> 34 instructions against 33 by hand, 1.01-1.07x of hand
at side 32, 0.75-0.90x past it). VoxelServer TickBenchmark base against head: within noise, 0 B. What would change
it: nothing left to decide; a new in-cache gap to hand-written code is a generator gap (the owner's rule).

zh: *已定：生成的步进就是推荐写法；读取的修复已发布。* 审过 Tier1 之后，`ref Tile` 步进在超出末级缓存时胜过手写的
步进 + 提交（Blur9 512x512：单线程 198 对 255-260 ms，4 线程 72 对 88-92 ms），在稀疏的场里也快（醒着的瓦片占任何比例时
都约 2 倍）；在缓存内输给手写（Blur9 32x32 529 对 473-505 微秒，Laplacian 580 对 436-476 微秒，单线程），原因是 Tile API
带检查的列读取，按值的写法同样付这笔开销。修复已发布：每个列循环只检查一次瓦片读取（feat-tile-reads：Laplacian 列循环
61 -> 47 条指令，Blur 42 -> 36；缓存内 Laplacian 乒乓 0.92-0.99 倍，Blur9 0.94-1.01 倍），以及带 `col.Store` 的
`c.Columns(step)`（feat-owner-calls (c)：52 -> 34 条指令，手写 33 条；边长 32 时是手写的 1.01-1.07 倍，更大时 0.75-0.90
倍）。VoxelServer TickBenchmark 前后对比：在噪声内，0 字节。什么会改变结论：无可再定；缓存内再出现与手写代码的差距，
按所有者的规则就是生成器的缺口。

### Decision drafts whose text lived outside git until 2026-11-07

- [x] (W14: docs: decision records; skills/easyecs/SKILL.md carries the rules) (W12: the records are D121, D124, D155; the public skill is left) D121, D124 and the streaming-stores record below into decisions.mdx + .zh.mdx (with their index rows), and the
      analyzer rules into the public skill.

**D121. Pass fusion (feat-fusion, merged 42a9d59; reconstructed from its commits 57dd33c, 7c7c123, cda162c, 940f624,
9250991, b4e8258, 83faba2, since the agent's final report is gone).**

en: *Consecutive passes over the same rows run as one walk.* Decision: consecutive `[ForEach]` methods of a system with
the same filter (a `[WithAny<A, B>]` set is one condition: the sets must be equal, not their types), no structural
change, no `Lookup<T>` of what another writes, no per-pass result read by a later one, no change filter on what an
earlier one writes, and the same `Parallel`, `ChunkSize` and `Slices` run as one generated job: per row for scalar
methods, per block of 256 rows for batch and vector methods, per word for masked walks; a parallel walk merges every
method's reductions and records. Two systems ordered one after the other (`[UpdateAfter]` / `[UpdateBefore]`, or
declared next to each other in one file) get one fused job too (`SystemDeclarations.Fuse`, `ISystemSet.RunFused`):
the serial plan uses the pair only when both are adjacent in one run of the set, enabled and due, and no system is
measured; the second system's writes carry its own stage's tick, an exception disables the system that threw
(`SystemCode.Blame`), each counts its run. A view's fields are its method's components for the rule (a change filter
on a view's write keeps the next pass apart). Blocks only above the cache: a block-fused walk runs from
`SystemCode.FusedRows` (131,072 rows) up; below it each pass runs its own whole-table loop, where the rows stay in L2
between passes, and `RunFused` returns false so each system runs its own code. Three exceptions fuse at any size:
per-row walks, parallel walks, and two passes writing the same component (the second store of each row hits L1:
FusionBenchmark Vitals 0.60-0.68 at 10,000 rows). `FusionMode` (`Auto` / `Require` / `Off`, mirroring `SimdMode`):
EECS093 (Info) names a near miss, EECS094 (Error) a `Require` left apart; `DescribeSchedule` says "one walk",
`SystemInfo.FusedWith` names the partner. A run without fusions takes no fusion span (SystemDispatch Plain +9 % ->
+4 %, within the error). Why: above L2 the fused walk loads each row once instead of twice (FusionBenchmark, Rows 10k /
100k / 1M / 8M, cases Movement, MovementParallel, Vitals, Systems: the numbers come from the bench sync, Finish 5).
Considered: fusing at every size (blocks slower in cache, where the rows stay in L2 anyway), fusing across a
structural change or a change filter (the second pass would see rows the first moved or a tick it set), fusing lambda
passes (not built yet: feat-inner-loops' fusion item; the record follows what it ships).

zh: *相邻的、遍历同样行的遍历合成一次遍历。* 决定：一个系统里相邻的 `[ForEach]` 方法，若过滤相同（`[WithAny<A, B>]`
集合是一个条件：集合要相同，而不只是类型相同）、没有结构变化、不通过 `Lookup<T>` 读别的方法写的组件、后面的方法不读
前面某次遍历的结果、不对前面写的组件用变化过滤，且 `Parallel`、`ChunkSize`、`Slices` 相同，就作为一个生成的作业运行：
标量方法逐行合并，批量和向量方法每 256 行一块，掩码遍历按字合并；并行遍历合并每个方法的归约和记录。前后紧接的两个系统
（`[UpdateAfter]` / `[UpdateBefore]`，或在同一文件里相邻声明）也合成一个作业（`SystemDeclarations.Fuse`、
`ISystemSet.RunFused`）：串行计划只在两者在集合的一次运行中相邻、都启用且到期、且没有系统在测量时才用；第二个系统的写入
带自己阶段的 tick，抛异常的系统被禁用（`SystemCode.Blame`），各自计一次运行。视图的字段算作其方法的组件（对视图写入的
变化过滤让下一次遍历分开）。只在超出缓存时分块：分块合并的遍历从 `SystemCode.FusedRows`（131,072 行）起才运行；更少时
每次遍历跑自己的整表循环，行在两次遍历之间留在 L2，`RunFused` 返回 false，各系统运行自己的代码。三种情况任何大小都
合并：逐行遍历、并行遍历、写同一组件的两次遍历（每行第二次写命中 L1：FusionBenchmark Vitals 在 10,000 行时 0.60-0.68）。
`FusionMode`（`Auto` / `Require` / `Off`，与 `SimdMode` 对应）：EECS093（Info）指出差一点就能合并的情况，EECS094
（Error）指出 `Require` 却没合并；`DescribeSchedule` 写“one walk”，`SystemInfo.FusedWith` 给出合并的对象。没有合并的
运行不取合并的 span（SystemDispatch Plain +9 % -> +4 %，误差以内）。原因：超出 L2 时合并的遍历每行只载入一次而不是两次
（FusionBenchmark，10k / 100k / 1M / 8M 行，Movement、MovementParallel、Vitals、Systems；数字来自基准同步，Finish 5）。
考虑过：任何大小都合并（缓存内分块更慢，行本来就留在 L2）、跨结构变化或变化过滤合并（第二次遍历会看到第一次移动的行
或设置的 tick）、合并 lambda 遍历（尚未做：feat-inner-loops 的合并项，记录随它的结果更新）。

**D124. Copy-on-write `DynamicBuffer` lists (feat-cow-buffers; the numbers are also under "feat-cow-buffers merged").**

en: *A buffer list is shared until written.* Decision: an instantiated or cloned entity shares its prefab's or source's
buffer lists (vLLM's shared blocks); the first write takes one copy, `Clear` drops the share without a copy. The share
count lives on the list: plain on the owner thread, atomic in parallel passes (`RunChunks` counts the passes that may
write). A prefab's lists are not counted (shared across worlds and threads, never pooled); counted lists are copied
when moved across worlds; a singleton's (`Emitted<T>`) lists own their copies. Why (10k entities x 16 elements, 0 B):
Instantiate unwritten 0.47-0.54x, Clone unwritten 0.56-0.66x; written Instantiate 0.97-1.02x (after the Unshare fix:
one thread-local lookup per pooled store, a span copy), written Clone 1.00-1.08x; Capture reused 0.17x, Restore
0.41-0.44x, rollback 0.50x; churn within noise. Considered: paged blocks (`AsSpan` must stay contiguous), an atomic
count everywhere (2.23x slower written clones), copying at instantiate across threads, shared component values
(declined in D14).

zh: *缓冲列表在写入前共享。* 决定：实例化或克隆出的实体共享预制体或源实体的缓冲列表（vLLM 的共享块）；第一次写入时
复制一次，`Clear` 直接放弃共享、不复制。共享计数放在列表上：所有者线程上是普通计数，并行遍历中是原子计数（`RunChunks`
统计可能写入的遍历）。预制体的列表不计数（跨世界、跨线程共享，从不入池）；计数的列表移到别的世界时复制；单例
（`Emitted<T>`）的列表各有自己的副本。原因（10k 实体 x 16 个元素，0 字节）：未写入时 Instantiate 0.47-0.54 倍、Clone
0.56-0.66 倍；写入时 Instantiate 0.97-1.02 倍（修复 Unshare 之后：每个入池的存储只查一次线程本地、用 span 复制），
Clone 1.00-1.08 倍；复用的 Capture 0.17 倍，Restore 0.41-0.44 倍，回滚 0.50 倍；频繁增删在噪声内。考虑过：分页的块
（`AsSpan` 必须连续）、处处用原子计数（写入的克隆慢 2.23 倍）、跨线程实例化时复制、共享组件值（D14 已否决）。

**Streaming stores past the last-level cache (feat-streaming-stores, merged 1b1aa12, and feat-borrowed-rest's
snapshot copies; reconstructed from microarch.md M3, the commits 38cc0a4, ace3517, 54870ee, 6750449, b2f5d0f and the
backlog's numbers, since `feat-streaming-stores/decision.md` is lost).**

en: *A vector loop streams the columns it writes without reading, past the last-level cache.* Decision: a `[ForEach]`
method's vector loop writes a column it never reads (each vector assigned before any read, no blocks) with
non-temporal stores when the run's table is past `CacheSizes.LastLevel` (the gate counts every column the pass moves,
not only the written one) and the run is long enough (`StreamingStores.MinRows`, 1,024 rows): a `NoInlining`
`__Stream` method per width runs the head rows through the method up to the first aligned row, then the loop with
`StreamingStores.Store` (VMOVNTPS on AVX-512 / AVX / SSE2 when aligned, STNP on ARM64, plain otherwise) and a fence.
Not for bails, gathers, wide components, marked rows, records, reductions, `Maybe<T>`, columns of several fields
outside the flat loop, nor masked words; a `+=` or a conditional write keeps plain stores. The schedule says
"write-only columns streamed past the last-level cache". Snapshots stream their full copies the same way past the
cache; resizes stay `memmove`. Why: the line is written around the caches instead of read first and evicting what
they hold. Prototype (microarch.md M3): 1.47x past the cache (64M floats: 49.3 -> 33.4 ms), a tie inside (271 / 260
us). In a real world with the next pass reading the column counted in (StreamingStoreGateBenchmark, x86): Predict
0.86-0.94x, Mix 0.90-0.92x past the cache, the gate off inside; the owner's M4 (2026-10-29, one round, 0 B): Auto the
fastest of Auto / Off / On in all 8 cases, 0.80-0.87x of Off at 1M and 0.75-0.87x at 16M, so STNP is gated the same
way on ARM64. Snapshots at 4M rows of 80 bytes: Capture 1.20-1.26x, Restore 1.11-1.20x faster; resizes a wash.
Considered: streaming every write (a read-modify-write loads the line anyway, the stream then only evicts it),
streaming inside the cache (a tie, and the next reader misses), streaming resizes (a wash: bound by allocation and
first touch).

zh: *超出末级缓存时，向量循环用流式存储写只写不读的列。* 决定：`[ForEach]` 方法的向量循环中，只写不读的列（每个向量
先赋值再读，没有分块）在本次运行的表超出 `CacheSizes.LastLevel` 时（门槛按遍历移动的所有列计算，不只是写的那一列）、且
运行足够长（`StreamingStores.MinRows`，1,024 行）时，用非临时存储写入：每个宽度一个 `NoInlining` 的 `__Stream` 方法，
先让方法逐行处理到第一个对齐的行，再用 `StreamingStores.Store`（对齐时 AVX-512 / AVX / SSE2 的 VMOVNTPS，ARM64 的 STNP，
否则普通存储）循环，最后一道屏障。不用于中途退出、聚集读取、宽组件、标记行、记录、归约、`Maybe<T>`、平铺循环以外的
多字段列，也不用于掩码字；`+=` 或带条件的写入保持普通存储。调度写“write-only columns streamed past the last-level
cache”。快照的整表复制超出缓存时同样流式写入；扩容仍用 `memmove`。原因：缓存行绕过缓存写入，不必先读进来、也不挤掉
缓存里的数据。原型（microarch.md M3）：超出缓存快 1.47 倍（64M 个 float：49.3 -> 33.4 ms），缓存内持平（271 / 260
微秒）。在真实世界中把下一次读这列的遍历算进去（StreamingStoreGateBenchmark，x86）：超出缓存时 Predict 0.86-0.94 倍、
Mix 0.90-0.92 倍，缓存内门槛关闭；所有者的 M4（2026-10-29，一轮，0 字节）：8 个情况中 Auto 在 Auto / Off / On 里都最快，
1M 时为 Off 的 0.80-0.87 倍，16M 时 0.75-0.87 倍，所以 ARM64 上 STNP 用同样的门槛。快照 4M 行、每行 80 字节：Capture 快
1.20-1.26 倍，Restore 快 1.11-1.20 倍；扩容持平。考虑过：所有写入都流式（读改写本来就要载入缓存行，流式只会把它挤出）、
缓存内也流式（持平，下一个读者还会缺失）、扩容流式（持平：瓶颈在分配和第一次触碰）。

**The analyzer rules for the public skill (feat-analyzer, D118-D120; the diff lived in the session scratchpad as
`docs-todo-analyzer-rules.diff`).** It was written against `docs/public/easyecs-rules.md`, now
`skills/easyecs/SKILL.md`: port it there, write `[EntityMethod]` for `[ForEntity]` (D141), a `[Drain]` method for the
event handler (D141), `GetOrAddSingleton` for `GetSingleton` (it throws before the first emit), and the severities the
code has after Finish 2b (EECS055 warns for a fixable reason, EECS033 / EECS039 are Warnings since a41a2e3, so "The
suggestions, EECS033 and EECS039" goes).

```diff
@@ (Emit<T> paragraph)
-  later system reads `world.GetSingleton<Emitted<T>>().Items` and clears it; the emitting method never takes `Emitted<T>` and emits
-  one kind of record through one parameter (EECS070).
+  later system reads `world.GetSingleton<Emitted<T>>().Items` and clears it once applied (records nothing clears pile up
+  and are applied again: EECS092); the emitting method never takes `Emitted<T>` and emits one kind of record through one
+  parameter (EECS070).
@@ (vector loops paragraph)
-  same across vector widths): keep `Exact` where results must match on every machine. EECS055 (a suggestion) names
-  why a method stayed scalar (a narrow value out of range, a component too wide for the work, a `Maybe<T>` in a
-  parallel method, a call outside a condition); put `[ForEach(SimdMode = SimdMode.Require)]` on a hot method so losing the loop fails the
+  same across vector widths): keep `Exact` where results must match on every machine. EECS055 names why a method
+  stayed scalar: a warning when the method can be rewritten and the message says how (split the few fields it uses
+  out of a wide component, name the fields instead of a `ref` local, give a local its value where it is declared), a
+  suggestion when what the method computes stops the loop (a call outside a condition, integer division, a narrow
+  value out of range, a `Maybe<T>` in a parallel method); put `[ForEach(SimdMode = SimdMode.Require)]` on a hot method so losing the loop fails the
   build (EECS056), `SimdMode.Off` on one that should stay scalar.
@@ ## Performance
-- An `EECS` warning means the code costs (EECS025 to EECS032, EECS052, EECS087, and EECS017, EECS020), loses a write
+- An `EECS` warning means the code costs (EECS025 to EECS032, EECS052, EECS055, EECS087, EECS091, and EECS017, EECS020),
+  piles up records (EECS092), loses a write
@@ (after "Removing a component keeps the row")
+- A pass reads whole rows of each component it takes, so fields that the passes running every update never touch
+  (spawn data, configuration, statistics read now and then) belong in a component of their own: EECS091 names them
+  when they are at least half of a component of 32 bytes or more.
@@ (new section before "Project layout and debugging")
+## Migrating object-oriented code
+
+No code fix turns a class into components and systems: the class's callers, its references and its virtual methods
+change too, so migrate by hand, feature by feature, with these mappings.
+
+- **A class becomes components.** Split its fields by what changes together and who reads them: `Position`,
+  `Velocity`, `Health`, each a `record struct` implementing `IComponent`. A field read every update by one method and
+  rarely elsewhere goes with the method's other fields; a field only a rare method reads goes into a component of
+  its own (EECS091). A `bool` that marks a state becomes a tag (`Dead`, `Stunned`) when it changes rarely, a field
+  when it flips every update. A constant the class shares with every instance is a singleton (`Rules`), never a
+  field repeated per entity. Collections a class owns become a `DynamicBuffer<T>`.
+- **An instance becomes an entity.** `new Enemy(...)` becomes `world.Instantiate(enemyPrefab, new Position(x, y))` or
+  `world.CreateEntity(...)`; the list the game loop kept (`List<Enemy>`) goes, the world's tables are the list.
+  Removing it from the list is `entity.Destroy()`.
+- **A method becomes a system.** `void Update(float dt)` called per object becomes an `[EcsSystem] ref struct` with a
+  static `[ForEach]` method taking the components it reads (`in`) and writes (`ref`); `dt` comes from a singleton the
+  host sets (`in Clock clock`). A method that does two things becomes two systems; the order the loop called them in
+  becomes registration order or `[UpdateBefore<T>]` / `[UpdateAfter<T>]`. A method called on some objects only becomes
+  a filter (`[With<Boss>]`, `[Without<Dead>]`), not an `if` on a type or a flag. A request for one entity
+  (`player.Heal(10)`) becomes a `[ForEntity]` method.
+- **Inheritance becomes composition.** `class Boss : Enemy` is an entity with the enemy's components plus a `Boss`
+  tag or component; a virtual method overridden per subclass becomes one system per variant, each filtered by its
+  tag. An interface implemented by unrelated classes (`IDamageable`) becomes the component they all hold (`Health`).
+- **A reference becomes an `EntityId`.** A field holding another object (`Enemy target`) becomes
+  `EntityId Target` in a component, read through a `Lookup<T>` parameter (`lookup[target.Target]`), never an `Entity`
+  handle in data (EECS017). A parent and its children are `ChildOf` (`world.Children(parent)`); many-to-one links are
+  an `IRelation` buffer or a component indexed by the `EntityId` (`IIndexed<EntityId>`), so "who targets me" is an
+  index lookup, not a list kept in sync by hand.
+- **An event becomes data.** `event Action<Hit> OnHit` and its handlers become records: the method that raised it
+  takes an `Emit<Hit>` parameter (`hits.Add(new Hit(target, damage))`), and each handler becomes a system after it
+  that reads `world.GetSingleton<Emitted<Hit>>().Items` and clears it (EECS092). A state change others react to is a
+  tag added (`Spawned`) or a tracked write (`ITracked` + `[Changed<T>]`), never a callback.
+- **A singleton object or static state becomes a singleton component.** `GameManager.Instance.Score` becomes
+  `world.Score` (an `ISingletonComponent`); static mutable fields on systems are errors (EECS007).
+- **Services stay outside.** A socket, a file or a database client is not a component: the host keeps it, and a
+  `[NotSaved]` singleton or an `ICleanupComponent` holds the handle the systems need.
```

## Code (running)

- [x] #151 (merged 290b3d4) BattleServer.cs (Reduce, EntityRandom, Emit, Scratch, a SimdMode.Require method; MovementSystem.Move as a
      generated vector loop, A/B vs hand-written; WorldSimulation AoiSystem stats.CellChanges -> Reduce if not slower)
      and the samples / templates / demo / Godot (Vector2) in 4.8 forms. Agent in a worktree; it reports docs to-dos.
- [x] #142 / #137 (merged c642c0a) VoxelServer refactor per voxel-refactor.md, zero steady-state allocation. Agent in a worktree; it
      reports what the TODO(water overlap) / TODO(mapping) markers and the voxel-server page must say.

## Performance checks

- [x] ab7 (two rounds; the last nofree round cut by the 2 h limit): Group.Index -4 %, EntityBatch +1 % (the full run's
      -46 % / -43 % were noise), ColdCreate -7..-15 % time but +0.38 MB per reserved world (the free id list, by design:
      say so in docs); dc2785c reverted (36abe0b: without it Reserved 2.22 vs 2.32/2.35 ms, PerEntity 4.70 vs 5.30/5.65).
      Iterate1 -51 %, Iterate2 -75 %, Iterate3 -28 %, With -53 %, BattleServer -10 %.
- [x] (done: backlog feat-later-small, no regression) Recheck on a quiet machine (final run): GroupBenchmark.Scan (+12 %, round 2 bimodal), OperationBenchmark Toggle (+7 %).
- [x] (done: the rechecks found none) Real regressions: root cause, fix, BDN proof.
- [x] (done: feat-later-small, the default job stays, `--dev` added) #153 job tuning A/B (Warmup 6 -> 3, IterationTime 250 -> 150 ms) on WorldSimulation, BattleServer, one micro;
      GeneratorBenchmark gets a lighter job of its own (its GlobalSetup generates and analyzes everything per launch,
      each op is ~0.5 s).

## Final pass (after everything above)

- [x] (W14: done: the final audit, 2026-12-31 and 2027-01-01) Full docs audit (audit-docs): every page en/zh against the final code; the agents' docs to-do lists; BenchTables
      for Consume / EntityMethod / SystemDispatch; search-expectations.json (EntityMethod, Consume, entity.Run);
      high-performance "What it costs" section; grids "generator writes" tabs against real output; VoxelServer TODOs;
      example.mdx walkthrough vs BattleServer.cs regions; changelog / README What's new / migration complete.
- [x] (W14: done: run 53069329876, synced; a class no page shows has no row) `tools/perf/bench.sh --site --sync` on the final code (classes missing from bench.json: Consume, EntityMethod,
      SystemDispatch, Access, Kernel, ChangeTrackingWrite, DestroyLog, Slices, Trim); check the moved list.
- [x] (W14: done: the README's numbers are written from bench.json; the GitHub description is the owner's) README numbers: headline (1.72 ms -> about 1.5 ms), the 4-row table, the comparison table; tell the owner to
      update the GitHub description.
- [x] (W14: done) verify skill; `git fetch origin master && git merge-base --is-ancestor origin/master HEAD`; push master.
- [x] (W14: done: 4.8.0, 2027-01-02) Owner cuts 4.8.0 (Actions -> Release on master). Never triggered by us.

## Also in 4.8 (owner, 2026-10-23)

- [x] (done: #157, feat-later-accumulate) #138 research (SpanAction-style span runs, stencil SIMD gaps, tick time): agent; report in
      scratchpad/research138.md, builds only proven wins.
- [x] (done: Kernel.Pairs.cs, int into long, float into double) Vector loops over mixed lane widths (int rows into a long total, widen/narrow): agent, with EECS061 below.
- [x] (done: EasyEcsAnalyzer.Parallel.cs) EECS061: an explicit `Merges => false` is reported (constant value read).

## Done this round (for the record)

Systems as [EcsSystem] ref structs (sets, switch dispatch, SystemHandle, EECS074-077, code fixes, suppressor,
generic systems across assemblies for AOT), OneQuery (dispatch -34%), owner-thread gate, runner padding, Lock/CAS,
filter-less passes, Mut column, EntityMethod filter, tile neighbors, attribute reductions vectorize, column loads,
EECS089 / EECS060-061, BlockTicks atomic OR only when shared (QueryTick -18%), RS1030, IlcInstructionSet native,
UnsafeAccessor + PGO checked (inlined with guarded devirtualization; the C4 wrapper reverted).
Generator A/B: EditMethodBody 421 -> 227 ms, 39 -> 28 MB; EECS086-089 no measurable cost.
ab5 tip vs master: ParallelSystems -61..-75 %, ChangeTracking.Tick -45..-69 %, Sparse.PassOverTheRest -66 %,
WorldSimulation -14 %, MultiWorld -6 %, BattleServer level, all 0 B.

## #138 merge gate (2026-10-24)
- ab8 + ab9 (t138tip e221fee vs c642c0a; loaded machine, #156 agent outside the lock): BattleServer -3 %, MultiWorld -1 %,
  ParallelSystems(Parallel) -12 %, dispatch Plain -11..-22 %, WorldSim level. ParallelForEach Parallel=true +17..+26 %
  on best runs (705 vs 821 us): the runner's wide path is unchanged, so suspect noise. Rerun ParallelForEach +
  ParallelSystems alone once #156 finishes, before merging e221fee.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 1 internal)

## Merge notes (agents started before e7a47e6)
- The rules file's source is now skills/easyecs/SKILL.md. An agent branch that edits docs/public/easyecs-rules.md
  (the analyzer agent: AI migration guide) -> port its edit into SKILL.md, then `bun run sync:rules`.
- Agents' new rules/features -> add to SKILL.md in the docs pass.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 2 internal)

## Folder restructure (after every agent branch is merged, before the docs pass)
Core (71 flat files) -> Entities/ Storage/ Queries/ Systems/ Parallel/ Indexes/ Relations/ Persistence/ (namespace stays EasyEcs).
Generator (28) -> Generators/ Kernel/ Analyzer/ Shared/. git mv only, one commit, no code change; update the
nested CLAUDE.md maps into sections per folder, tools/filemaps.sh to recurse, csproj globs unchanged.
Agents' CLAUDE.md layout edits: port into src/*/CLAUDE.md maps (the root no longer lists files).
- Agents' branches edit CLAUDE.md (now the one line @AGENTS.md): on merge take ours for CLAUDE.md files and port their
  edits into AGENTS.md / the directory AGENTS.md file maps; run tools/filemaps.sh.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 1 internal)

## Declaration surface (declarations.md) — mine at merge, no approval needed
- P7: renumber EECS090+ across feat-analyzer / feat-inline / feat-views in merge order.
- P10: [EditorBrowsable(Never)] on non-generic IIndexed / IUniqueIndexed.
- P11: cheat sheet `class S<T> : EcsSystem` (stale since D102); D12 Considered text vs D101.
- Placeholders LAMBDA_NUMBERS / NUMBERS_D109 must be real numbers before merge.
- P8 (inline lambda passes refuse [Changed<T>]) + one cheat-sheet rule for the four ways to write a pass outside a system. (cheat-sheet: done)
- P9 ChunkSize inference: only after feat-sched autotuner tries < 1024 rows, with benchmarks.
- Owner decisions pending: P1 WithAny<A,B>, P2 hooks by name, P3 ReadOnlyMaybe param, P4 [GroupBy] on member, P6 [Archetype] name/Prefab, EntityRandom.Tick advanced by Update.

(checked line by line 2026-12-25: 0 written, 0 added, 1 obsolete, 6 internal)

## Renumbering at merge (naming audit, sent to agents)
Merge order: declarations, analyzer, hugepages, cow-buffers, sched, structural-simd, fusion, inline, views.
EECS: declarations 090; analyzer 091-092; fusion 093-094; inline 095-097; views 098-102. The range is now EECS002-EECS123 (merged: "Sweep 2026-11-07", item S1).
D: views 109-111; inline 112-114; declarations 115-117; analyzer 118-120; fusion 121; structural-simd 122; hugepages 123; cow-buffers 124; sched 125.
ScalarReason(Text, IsFixable, SplitComponent) owned by feat-analyzer; structural-simd adopts it at merge.
feat-analyzer rules text -> skills/easyecs/SKILL.md (docs to-do).
Kept names (decided): AsX/TryGetX (D109), FusionMode (mirrors SimdMode).

## Owner request 2026-10-24 (after restart)
- Fewer concurrent subagents (3 at a time). Resumed: declarations, analyzer, hugepages. Next wave: cow-buffers, sched, structural-simd; then fusion, inline, views.
- Wide rows, mixed types, one field written (int,int,long,long,long; write a long): Kernel.Wide does it today for 4-byte lanes on AVX-512 only (D90).
  Gaps: 8-byte (and 2/1-byte) lanes in wide rows; AVX2 path (vpermpd/vpermps single-source + blend, not two-source); rows > 64 bytes.
  Prototype: scratchpad/widelanes (Scalar / RowPerVector (the literal idea: 1 useful lane) / Avx2Transpose / Avx2Gather / Avx512Permute / Split). Build after structural-simd merges (Kernel owner), gated by Gate's cost model.
- Cell kernels (shader form for Tile<,>): user writes a per-cell method (reads neighbors by offset, writes its cell); the generator writes Pad, the Rows walk and the vector loop over the row's cells (neighbor reads = unaligned loads at offsets). Replaces hand-written Load128 in grids.mdx examples. Design + build after Kernel branches merge; docs: grids page You write / The generator writes tab.
- Docs to-dos: grids.mdx (+zh) "Before you start": tile, halo, ghost cells, shader, lanes, masks with mermaid; every hand-written SIMD example rewritten to the plain form where the generator vectorizes it; README <details> "What the generator writes" under each headline example (rule exists in audit-docs; README lacks it today).
- Scheduling (owner, again): at most 2 agents writing code at once; benchmarks serialize on the lock. Now: declarations, analyzer (+ hugepages finishing its benchmark run). Queue in merge order: cow-buffers, sched, structural-simd, fusion, inline, views; then wide rows (#160) and cell kernels, then docs pass (#141).
- Removed 9 merged worktrees (+ local branches) and scratch abmaster/genbase; kept fullrun (213 BDN results).

(checked line by line 2026-12-25: 2 written, 0 added, 0 obsolete, 4 internal)

## Owner review decided (2026-10-24), removed from docs/owner-review.md
- Declined -> one decision record in the docs pass (decisions.mdx + zh, "Declarations not added" with each reason):
  infer ITracked; infer Mut<T>; infer [Consume]; [With<A,B>]/[Without<A,B>] arity; auto Phase; ISystemGroupWithAny;
  Scan<T>; Element<T> for buffers. (Texts were in owner-review.md at d56a82d.)
- Do: infer ChunkSize after feat-sched merges, if BDN shows inferred >= hand-set (task).
- [x] Done: [IndexKey] -> [LookupKey] (one key, many entities; D129); [UniqueKey] stays. Corrected 2026-11-07: `[IndexKey]` never shipped (not in v4.7.0), so no migration entry, alias or code fix; the code fix `RenamedAttributes` is deleted (owner, 2026-11-07; backlog renames lane) and D129 is amended in the pass (merged: "Sweep 2026-11-07", item S3).
- Do: retry vectorized reads of other entities: sort lookups by target table first, and AVX-512 (measure; D90 numbers 0.8-1.18 AVX2).
- widelanes round 2 confirms round 1 (ratio to scalar, 1024 light/heavy, 100k light/heavy): Split 0.17/0.19/0.15/0.21;
  Avx512Permute 0.62/0.34/0.99/0.57; Avx2Transpose 1.13/0.60/1.00/0.76; RowPerVector 1.20/1.28/1.16/1.18;
  Avx2Gather 1.51/2.19/0.99/2.17. Numbers for D118 (split first) and #160's AVX2 gate (heavy math only).

(checked line by line 2026-12-25: 2 written, 0 added, 0 obsolete, 2 internal)

## Merged feat-analyzer (16989bb, 2026-10-24): EECS055 Warning/Info split, EECS091 cold fields + split code fix, EECS092 uncleared Emitted records, ScalarReason; D118-120. No Core change, so no runtime A/B; tests 2015/2015.
Docs to-dos: skills/easyecs/SKILL.md text in docs-todo-analyzer-rules.diff (renumbered; incl. "Migrating object-oriented code" section D119 cites); analyzer.mdx en/zh (EECS091/092, EECS055 severity, split fix; range: EECS002-EECS123 (merged: "Sweep 2026-11-07", item S1)); high-performance "split first, the fix writes it"; common-mistakes "Leaving Emitted<T> full" now EECS092; troubleshooting, changelog, roadmap; HotColdBenchmark into bench.json; rerun ReduceBenchmark Bounds*; zh glossary 热字段/冷字段, 遍历; 36 EECS033 hits in docs fences (base).
Watch: ParallelEmitsDoNotAllocateAfterWarmUp flaked once (56 B) under load.
GeneratorBenchmark analyzer cost: one round only (within error) -> rerun in #153.

## feat-hugepages (WP1) DROPPED (2026-10-24): gain 0-12% at 1M (bar 20%), noise +-10%. Code kept on feat-hugepages-dropped (7e8906c, 184a39b). feat-hugepages = 630baac: LookupChaseBenchmark only -> merge after declarations (WP4 prefetch's acceptance benchmark).
Docs to-dos: D123 dropped record (text in agent report: idea, prototype 0.73/0.56, measured 0.92/0.92/1.00 TryGetEntity, 0.93/1.00/0.89 serial, 1.02/0.96/0.98 parallel, outward rounding 0.88-1.02; why not; would change: >=16M entities or WP3 2 MiB native blocks); roadmap Dropped; high-performance note (random lookups in millions are latency-bound, THP always is the user's system choice); hosting page THP madvise/always + defrag; LookupChaseBenchmark + LookupBenchmark into bench.json when shown.
WP3 (NativeMemory columns): its huge-page motive is weak now; only build if it pays on its own (bounds/stale-ref safety gated) -> research first, low priority.
Note: orphan MSBuild node (nodeReuse) held /tmp/bench.lock; agents must keep MSBUILDDISABLENODEREUSE=1.
- TODO when the machine is quiet: build benchmarks/EasyEcs.Benchmark on the work tip (LookupChaseBenchmark merged unbuilt at 9ad7be1; reviewed: no changed APIs).

(checked line by line 2026-12-25: 1 written, 0 added, 0 obsolete, 0 internal)

## #161 add-on (from the constant-fold question)
- Kernel: lower Math/MathF.Pow(x, c) with a constant small integer c (2, 3, 4; 0.5 -> Sqrt; -1 -> 1/x) to multiplies
  instead of keeping the method scalar (EECS055 "Pow has no vector form"). Same family as the uniform hoisting in
  Scalar(); tests: each exponent, non-constant exponent stays scalar with its reason; BDN against the scalar loop.

(checked line by line 2026-12-25: 0 written, 1 added [vector-loops], 0 obsolete, 0 internal)

## feat-sched merged (b3ce794) — docs to-dos
- D22 "No spinning, no dedicated threads" is stale (Workers spin 100 µs): rewrite.
- Changelog / README What's new / migration: float Reduce<T> without ChunkSize on a world whose MaxDegreeOfParallelism != 4 now gets different (thread-independent) bits.
- guide threading/reductions: determinism without ChunkSize (16 chunks for merging passes).
- [x] (done: reference regenerated in c24847b, no hook-attribute or `WithAny<T>` page left) ApiDocs: 38 problems from the declarations merge (oncreate/ondestroy/onupdate attrs, QueryFilter.WithAny<T> entries to delete); rerun tools/docs/ApiDocs and regenerate docs/content/reference.
- [x] (done: research-scratch-flake, backlog) Flaky allocation tests (ScratchTests.AParallelPassWithScratchDoesNotAllocateAfterWarmUp, ParallelEmits*): no measurement race; on .NET 11 a `ManualResetEventSlim`'s lock is a `Lock`, and a wake blocked on it made the lock's wait event (120 B) on the posting thread. The helpers park on an `AutoResetEvent` now. D128 (+ zh) gains a bullet: "From .NET 11 a ManualResetEventSlim waits on a Lock too": the helpers' wake event, 120 B on the posting thread once per helper when a wake finds it inside its wait; an AutoResetEvent's Set and wait allocate nothing (harness: 2 of 1.05 M wakes allocated with the slim event on net11, 0 of 2.8 M with the AutoResetEvent on net10 and net11); the BenchmarkDotNet rows of the fix's A/B (backlog item).

(checked line by line 2026-12-25: 2 written, 0 added, 1 obsolete, 0 internal)

## feat-cow-buffers merged — docs to-dos (D124)
- D124 copy-on-write DynamicBuffer lists (vLLM shared blocks): text in the agent's first report (later.md has it via this note):
  share count on the list (plain on owner thread, atomic in parallel passes; RunChunks counts passes), prefab lists
  uncounted (shared across worlds/threads, never pooled), counted lists copied when moved across worlds, singleton
  (Emitted<T>) lists own copies. Numbers 10k x 16: Instantiate unwritten 0.47-0.54x, Clone unwritten 0.56-0.66x;
  written Instantiate 0.97-1.02x after the Unshare fix (one thread-local lookup per pooled store, span copy), written
  Clone 1.00-1.08x; Capture reused 0.17x, Restore 0.41-0.44x, rollback 0.50x; churn within noise, 0 B.
  Rejected: paged blocks (AsSpan contiguous), atomic count everywhere (2.23x written clones), copy at instantiate
  across threads, shared component values (D14).
- guide/data/dynamic-buffers (shared until written, first write one copy, Clear drops without copy), guide/basics/prefabs
  (SetBuffer list shared by every instance, later prefab changes don't affect instances), guide/saves/snapshots, api.mdx
  complexity (Instantiate/Clone O(components); Capture/Restore buffers O(1)/row; first write O(count)), changelog line.
- bench.json: BufferSharingBenchmark, BufferSnapshotBenchmark new classes to sync.

(checked line by line 2026-12-25: 2 written, 0 added, 0 obsolete, 1 internal)

## feat-structural-simd merged (cb9e156) — docs to-dos (D122 already written by the agent)
- Guide page (vector loops / structural changes): "You write / The generator writes" tabs for BattleServer's Die.
- README example + What's new + migration note: entity-taking methods now vectorize; EECS055/056 reason texts changed.
- Analyzer follow-up: EECS055 LooksEligible still excludes methods with Entity or Emit params (Info not shown) -> fix in #163.
- BattleServer.cs Die comment "a plain scan" -> mention the vector loop.
- Numbers: Vector 0.02-0.09x of Scalar (10k/100k, 1-50% pass), BattleServer Tick 100k 4.08/4.21 -> 3.88/3.77 ms.
- changelog (coming version): Nino 4.0.0-rc.7 (save/load level, crafted data rejected with Nino's exceptions).

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 3 internal)

## feat-inline merged — docs to-dos (D112-D114 written by the agent)
- Guide page "lambda passes" (world.ForEach(values..., static (ref P p, ...) => ...), ForEachParallel, change filters with a tick first); You write / The generator writes tabs.
- analyzer.mdx + zh: EECS095 (Error, cannot compile), EECS096 (Warning, runs through its delegate), EECS097 (Info, scalar); fix the stated EECS range.
- cheat-sheet, features, glossary (lambda pass / lambda 遍历), changelog, README What's new, roadmap, public skill. (cheat-sheet, glossary: done)
- Regenerate docs/content/reference (40 stale zh entries from other merges).
- Follow-ups: lambda bodies with structural changes stay scalar (stable-only gate) -> enable Kernel.Structural for lambdas; benchmark row for the EECS096 delegate fallback.
- Numbers: lambda = method within error (vector 1k ~70 ns, 100k ~11.5 us; hand-written scalar job 6-11x slower); GeneratorBenchmark EditMethodBody within error, CompileAndAnalyze +2% alloc.

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 3 internal)

## feat-views merged — docs to-dos (D109-D111 written)
- Guide page views + prefab declarations ([View] partial ref struct; entity.AsX()/TryGetX(); [Prefab] partial struct -> X.Prefab; world.Instantiate(X.Prefab)); You write / The generator writes.
- analyzer.mdx: EECS098-102 (with fusion 093-094, lambdas 095-097); the range (merged: "Sweep 2026-11-07", item S1).
- roadmap, changelog, migration (nothing for `[Archetype]`: checked 2026-11-07, it never shipped in v4.7.0), README What's new, public skill, cheat sheet, glossary (view / prefab declaration), example.mdx/BattleServer. (cheat-sheet, glossary: done)
- [x] (done: c24847b) ApiDocs: one base fix commit for ~40 stale zh entries (OnUpdate/WithAny/hooks pages, DynamicBuffer + Prefab.SetBuffer copy-on-write text) before the gate passes.
- Follow-ups: lambda + view stays scalar; EECS053 through views in lambdas; EECS025 for never-written view ref fields; EECS049 for view locals.

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 1 internal)

## feat-fusion merged — docs to-dos (D121 text in the agent's final report: FusedRows 131,072 threshold, exceptions per-row/parallel/same-written-component)
- Guide "Pass fusion" (what fuses, FusedRows + 3 exceptions, FusionMode Auto/Require/Off, DescribeSchedule "one walk", SystemInfo.FusedWith, views, error semantics of a fused pair).
- D121 into decisions.mdx/.zh.mdx (agent did NOT write it).
- analyzer.mdx: EECS093 (Info), EECS094 (Error); the range (merged: "Sweep 2026-11-07", item S1).
- glossary "pass fusion"; api.mdx FusionMode, SystemCode.FusedRows, SystemInfo.FusedWith, RunFused bool, EntitySpan.Slice; ApiDocs zh entries; changelog; migration (ISystemSet.RunFused returns bool, generated only); README; public skill; bench.json FusionBenchmark. (glossary, api FusionMode and FusedWith: done)
- Follow-up: lambda passes don't fuse.

(checked line by line 2026-12-25: 4 written, 0 added, 1 obsolete, 0 internal)

## Scheduling (owner, 2026-10-25): up to 3 code agents at once (was 2).

## fix-parallel-alloc (D128, merged)
- guide/production/diagnostics (+zh): SystemStats.LastAllocated can include the unused rest of a thread's allocation context voided by a background GC; settle (blocking full GC) before measuring 0 B yourself; pointer to D128.
- Testing guidance (if a page shows asserting 0 B): take the starting count after a blocking full collection.
- Changelog Fixes: parallel passes no longer allocate the first time a helper waits on the queue.
- audit-core candidate: Interleaved.LoadTail lazily creates Tail<T>.Rows outside ThreadSetup.
- AGENTS.md layout: docs/content guide 'analyzer lists EECS002-089' -> the current range (merged: "Sweep 2026-11-07", item S1).

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 2 internal)

## feat-loop-shape (D126, D127, merged)
- guide/basics/systems vector-loop section: flat lanes, integer division and math lowerings, FloatMode.Fast forms, new reason texts.
- guide/help/analyzer: EECS055/056 reasons (Fast-mode suggestions, % of floats, long % by non-power-of-two, no vector form in .NET 10).
- api.mdx: decide on LaneMath rows (EditorBrowsable(Never)) — likely not listed, say so in D127.
- Note: scalar integer-division lambda body is now (int)((long)r.Value / split).
- Changelog + README What's new: flat lanes, masked-word speedup, integer division and math in vector loops.
- owner-review.md: masked tail only for bodies the runner still inlines (needs inliner budget in the generator).

(checked line by line 2026-12-25: 1 written, 3 added [vector-loops, analyzer, changelog], 0 obsolete, 2 internal)

## audit-analyzer-tests step 1 (merged)
- analyzer.mdx + zh: new fix outputs (EECS027 drops the Entity/World parameter that only fed lookups; EECS025 reads e.T; EECS038 keeps the ref via e.X / e.WriteX(); EECS080 writes [With<T>] for unnamed components).
- Changelog Fixes: code fixes leave no follow-up diagnostic; applying a fix twice no longer crashes.
- Follow-up (analyzer): EECS049 could also report a [WithAny<Q,T>] whose every type is in [Without<>] (matches nothing). New detection; do with the analyzer follow-ups.
- analyzer.mdx + zh: EECS025/053 cover lambda passes; EECS025 unwritten view ref fields (compilation end, 'ref readonly' fix, public library views excluded); EECS049 new cases (WithAny all excluded, lambdas, AsX/TryGetX on visited entity), new message; EECS049 on a lambda suppresses EECS095-097. Changelog.
- Decision record (small): EECS025 for view fields is compilation-wide, reported on the field (a per-method report would break methods that write it).
- roadmap.mdx + zh: one Planned item for docs/plans/designs/inner-loops.md's goal (plain loops over buffers / inline arrays / ParallelFor lambdas become vector loops; Cell<TCell,TTile> shaders; EECS103), linking D77/D90. Rewrite the stale "Vector loops: the forms left for later" item (Pow and kin partly done by D127; masked tail D126).

(checked line by line 2026-12-25: 4 written, 1 added [decisions], 1 obsolete, 0 internal)

## feat-lookupkey-chunkrows (D129, D130, merged)
- Changelog / README What's new: `[LookupKey]` under its final name only (never released as `[IndexKey]`, no migration (merged: "Sweep 2026-11-07", item S3)), measured chunk sizes (ChunkSize only overrides).
- threading guide #chunk-rows + line 24 (stop telling users to set ChunkSize for heavy rows); analyzer guide EECS054 "when to set it"; api.mdx complexity; performance / why-fast chunking; public skill ChunkSize line; roadmap.
- bun run lint:terms on D130 zh.
- DocCheck had 296 pre-existing problems: 108 fences use removed [OnUpdate]/[OnCreate]/[OnDestroy]; new EECS025/EECS067 hits; EECS068/GroupBy errors in analyzer.mdx. ApiDocs 46 pre-existing problems. All for the docs pass (verify gate).

(checked line by line 2026-12-25: 1 written, 1 added [api], 0 obsolete, 2 internal)

## fix-zh-reference (merged af585ed; done, its src XML items checked 2026-11-07)
- `migrate-from-arch.zh.mdx:58`: English "`entity.IsDead` for a tag" -> Chinese.
- `lint:terms` fails on decisions.zh.mdx: lines ~2305, 2337, 2578 跟踪 -> 追踪 (D118); ~2570 结构门 -> 结构闸门 (D128).
- `api.zh.mdx` complexity rows keep English words (e.g. "O(count × c)"): Chinese names per tools/docs/ApiDocs/zh/README.md.
- src XML docs: World `ForEachParallel(Delegate)` example shows `world.ForEach(since, ...)` (should it be ForEachParallel?);
  ForEachAttributes.cs / SystemGroups.cs write `<c>[WithAny<T1, T2>]</c>` where a `<see cref="WithAnyAttribute{T1,T2}"/>`
  would link again (then refresh the zh entries).

(checked line by line 2026-12-25: 1 written, 1 added [api.zh], 0 obsolete, 2 internal)

## audit-analyzer-tests step 2 (merged)
- analyzer guide (en/zh) EECS025: the unwritten view-field case is reported at compilation end (after a full analysis
  or build, not while typing); the other EECS025 cases stay live.

(checked line by line 2026-12-25: 1 written, 0 added, 0 obsolete, 0 internal)

## feat-eecs103 (D134, merged)
- analyzer.mdx + zh: EECS103 section, table row, code-fix line ("Write the method for one row"); EECS range in the
  guide (EECS002-089 today) and root AGENTS.md to EECS002-EECS123 (merged: "Sweep 2026-11-07", item S1).
- changelog, roadmap, public skill (do not hand-write the vector loop of a batch method; write the method for one row).
- demo.mdx includes MovementBatchSystem.cs with a #pragma now; the exemplar pass (WP7) rewrites demo Move and
  VoxelServer FireDamageSystem.Hurt as one-row methods and drops both pragmas; rebuild docs/public/demo after.

(checked line by line 2026-12-25: 2 written, 0 added, 0 obsolete, 1 internal)

## feat-gather-always (D131 measured again, gathers stay on request)
- Lookup<T> guide page and SimdMode docs (en/zh): when `SimdMode.Require` pays, from D131's widened table (one
  table or runs into a few: 0.41-0.99; spread over 64 / 1,000 tables, dead targets, presence bits: up to 1.21), and
  the layout advice: a lookup is cheapest when the entities it reads share components and group value (`[Group]`,
  `GroupBy`), so a vector's targets share a table.
- guide/performance/high-performance.mdx (+zh): the same advice next to the gather line.
- benchmark pages that show LookupGather numbers: resync bench.json after a `tools/perf/bench.sh LookupGatherBenchmark --sync`
  run (the benchmark gained 1,000 tables, dead and removed targets and three bodies).

(checked line by line 2026-12-25: 0 written, 2 added [queries, high-performance], 0 obsolete, 1 internal)

## feat-lookup-gather (D131, merged)
- guide/performance/high-performance.mdx:59 (+zh): a lookup "has no vector form" is stale: it gathers on `SimdMode.Require`.
- Lookup<T> guide page and SimdMode docs (en/zh): Require opts into gathers, the backoff (3/15/63 vectors after a
  miss), when it pays (targets sharing a table; spread over many tables it does not).
- analyzer guide EECS055: Info reason for Lookup methods under Auto; new reasons for methods taking Entity / Emit<T>.
- changelog, README What's new, migration: methods taking Entity or Emit<T> can now get EECS055 Warnings (split the
  method or mark it SimdMode.Off); Lookup gathers on Require.
- api.mdx: Lookup.Resolve only if listed (EditorBrowsable Never).
- rebuild docs/public/demo (BounceSystem / FadeSystem got SimdMode.Off).

(checked line by line 2026-12-25: 2 written, 1 added [queries], 1 obsolete, 2 internal)

## Locality phase 0 merged (0e206d8): pitfalls users hit (docs or analyzer)

- `Lookup.Find` on a `[LookupKey]` index is prepared only when called in the `[ForEach]` body itself; called from a
  helper it throws "index not prepared" at run time. Document it on the indexes page, and check whether the analyzer
  can report the call from a helper (`audit-analyzer`).
- Calling a `[ForEach]` method from inside its declaring type needs the qualified name (`Crowd.Separate(world)`): the
  bare name binds to the user's method (CS7036). Say so where the generated entry points are documented.
- A `[LookupKey]` member named `Key` gives EECS036 / CS0315 (the generated explicit `Key` collides): the message or
  the docs should name the fix.
- The files under `benchmarks/EasyEcs.Benchmark/Locality/` stay, each for the reason locality.md's status gives (backlog
  T14); only `Timers.cs` and TimerWheelBenchmark go, once the timer wheel's "Not added" record is written.

(checked line by line 2026-12-25: 2 written, 1 added [systems], 0 obsolete, 1 internal)

## Calls in vector loops (owner question 2026-10-26)

- systems.mdx "Vector loop" conditions: say which calls the loop takes (Math / MathF with vector forms, the generated
  members, Emit.Add, Lookup reads on Require, view members inlined from source) and that any other call (a helper of
  your own, an extension method, a property with a body, a call into another assembly) keeps the method scalar today,
  with EECS055's "it calls X.Y"; update when the inliner item of the backlog ships. The list there is also stale: it
  still says no `Entity`, `Lookup<T>`, `Emit<T>` parameter (structural changes of the row's entity, Emit records and
  Lookup gathers are vector forms now).

(checked line by line 2026-12-25: 0 written, 1 added [vector-loops, systems], 0 obsolete, 0 internal)

## Owner decisions on owner-review (2026-10-26): decision records to write in the docs pass

(Written then, not now: three running branches also edit decisions.mdx.)
- **Timer wheel: dropped** ("Not added" record, en + zh). TimerWheelBenchmark, 100k waiting, 1 % waking, two rounds:
  the wheel 1.18-1.26x slower than the generated vector scan (21 us per tick, 0.2 ns a row against about 25 ns per
  woken entity), with a tag 3.6-3.9x slower; it beats only the scan row by row (3x). Would change it: waits the
  vector loop cannot take, or far fewer wakes per waiting entity (1M waiting, 0.1 %), against the vector scan.
- **NUMA placement and hybrid cores: dropped** ("Not added" record). First-touch columns, a world per node, helpers
  kept on their node (OpenMP proc_bind, HyPer morsels), P / E and SMT checks: node placement needs dedicated threads,
  which D22 declined for the thread pool, and D130's measured chunks already give slower threads fewer chunks. Would
  change it: a two-socket or hybrid-core machine showing a loss in ParallelForEach / BattleServer that placement
  removes.
- Batch probes and nearest on a spread map are not decided yet: they moved to the backlog (re-measure later).

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 3 internal)

## feat-amac (borrowed-ideas.md item 1, locality.md 6.3; nothing user-visible)

Decision records for the docs pass (en + zh, "Not added" unless the owner's re-measure with a size gate builds it):
- **Prefetching lookup chases (group prefetching, Chen et al. 2004; AMAC, Kocberber et al. VLDB 2015): not built.**
  The generated job would prefetch the record of row i + 2k and the T row of row i + k (two stages: a row's address is
  known only once its record is in cache), k = 8 rows (the vector loop the 8 rows 2k and k past its vector).
  LookupChaseBenchmark, random targets, two rounds, 0 B: against the generated jobs 1.29-1.35x (rows) and 1.31-1.36x
  (gathers) at 16M entities, 1.04-1.22x at 1M (inside this machine's 260 MiB last-level cache), and 1.9x (rows) /
  2.3x (gathers) slower at 1k, where there is no miss to hide. Bar 1.3x at 1M and 16M, nothing slower at 1k: not met.
  Considered: records only (stage 1: about half the gain), distances 2-64 rows (8-32 best), the vector loop's gathers
  prefetched like rows. ARM64: .NET 10 has no prefetch but SVE's (not used), so the form does nothing there. Would
  change it: a size gate (records past the last-level cache) and numbers from a machine with a common-size LLC.
- **Batch probes of an index (Polychroniou's vertical probes, with and without refill): not added**, re-measured at
  16M keys: 1.25-1.63x slower than one key at a time (a gather waits for its slowest lane). Scalar group prefetching
  is the form that pays there (1.33x at 16M keys, 1.3-1.6x slower when the table is in cache), and an index has no
  batch probe to put it in (keys known ahead exist only in generated code). Numbers: locality.md 6.3.
- `api.mdx`: nothing (the helpers are hidden, for generated code only).

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 3 internal)


## feat-arm-parity: wide components on ARM64, the arm64 job's loop lines

- guide page of vector loops (systems.mdx "Vector loop" / the wide-component section): a wide component (up to 16
  words a row) now has two forms, AVX-512 permutes and ARM64's 128-bit NEON table lookups (one TBL per field over the
  up to 4 registers holding its 4 rows' words, one TBX per written vector); each is emitted only where its own cost
  gate pays, and EECS055 reports the reason only when neither does. Say what this means for the user: a wide
  component can be vector on one ISA and rows on the other; DescribeSchedule's line says which
  ("vector (Vector512 or Vector<float> of 128 bits)", "(Vector512 only)", "(Vector<float> of 128 bits only)") and
  adds "; rows on this hardware" when the running machine has none of the emitted widths.
- introspection page (DescribeSchedule / `__loops`): the new parts "wide component (permutes, table lookups)",
  "gathers (Lookup<T>)" and the runtime suffix "; rows on this hardware" (en + zh).
- performance page: the ARM64 numbers of `KernelBenchmark.Steer*` / `Glide*` (owner's M4, 2026-10-26: Steer 2.07x /
  1.55x, Glide 1.87x / 1.63x faster than rows at 1k / 100k, 0 B) once the site can show them
  (bench.json through `tools/perf/bench.sh KernelBenchmark --sync` on that machine is a separate machine: keep it out of the
  reference numbers unless the site gains an ARM64 column).
- performance / why-fast pages: compress on ARM64 (owner's M4 CompressBenchmark, `locality.md` 6.3: the NEON TBL
  table 1.7-12x over branchy) once L3's core helper is measured there; the same separate-machine caveat.
- decisions.mdx + .zh.mdx: the decision record of the TBL form (draft in the branch's hand-off: D136 or the next free
  number at merge), and update D131's ARM64 note if it lists wide components among the rows-only forms.
- the public skill (skills/easyecs/SKILL.md): "a wide component vectorizes on AVX-512 and ARM64 where the gate pays;
  check DescribeSchedule on the target machine" in the SIMD section.
- tests/AGENTS.md's Kernel line could name the wide forms' bit-for-bit test and the ARM64 loop-line test (file map,
  not docs/content: do it with the next tests change).

(checked line by line 2026-12-25: 1 written, 3 added [vector-loops, diagnostics, skill], 0 obsolete, 3 internal)

## feat-prefetch-gate: the 16-word locals fix, lookup chases prefetched past the last-level cache

Decision record drafts (en + zh, next free numbers at merge):
- **Prefetching lookup chases, behind a last-level cache gate** (rewrites the feat-amac "not built" record above).
  A `[ForEach]` method reading another entity at an id of a component it takes by `in` (`lookup[x.F]`, `Read`, `Has`)
  prefetches the targets of later rows in two stages (group prefetching, Chen et al. 2004; AMAC, Kocberber et al. VLDB
  2015): the record of row i + 2k, then the row of T of row i + k, whose address is known once its record is in cache.
  Row form: k = 8 rows, in a twin job (`Job{i}Chases`) the pass's call site picks; vector loop: the 8 rows 32 and 16
  past each vector, behind a flag its job reads once per pass. Only when the live entities' records and rows of T are
  past the last-level cache, read once per process as the GC reads it (Windows `GetLogicalProcessorInformationEx`,
  Linux sysfs then `sysconf`, macOS `sysctl hw.l3cachesize` / `hw.perflevel0.l2cachesize`), x86 only (.NET 10 has no
  prefetch on ARM64 but SVE's); unknown means off. Why: 1.36-1.43x (rows) and 1.27-1.34x (gathers) at 16M entities,
  while in the cache a prefetch costs 1.4-1.9x with nothing to hide (1k); the gate keeps today's code there (measured
  equal). Considered: prefetching always (slower in cache), a fixed record count (machine-dependent), the GC's
  `GCGen0MaxBudget` (configurable, not a contract), a run job for every pass (3x slower parallel heavy rows at 1k, a
  few percent on serial rows: hence the twin per pass), parallel row methods (keep the per-row form: not built),
  distances 2-64 (8 rows / 16 for vectors best). Numbers: borrowed-ideas.md section 5, item 1.
- **D135 addendum: wide components count their loop's locals** (`Kernel.FitLocals`): a 16-word row gathering 3 fields
  wrote a `__Loop512` of 34 IL locals; the extract reuses the field's name, merges of merges reuse their input's local,
  the packed stores share one temp (32 now), and a loop past 32 drops its AVX-512 form (the 128-bit form stays) or, with
  none, reports "gathering the N fields it uses declares M locals per 16 rows, past the 32 a job's loop may declare to
  be inlined" (EECS055, fixable when a split helps).

Docs to-dos (docs pass):
- guide page of `Lookup<T>` (and lookups in vector loops, D131): "reads of other entities past the last-level cache are
  prefetched rows ahead; nothing to write; x86 only; in the cache nothing changes"; which forms qualify (an `in`
  component's id; not keyed lookups, parallel row methods, lambda passes or fused walks) and the cost model in one
  sentence; en + zh.
- introspection page: DescribeSchedule's new part "lookups prefetched past the last-level cache" (scalar and vector
  lines); en + zh.
- performance / why-fast pages: the 16M chase numbers through bench.json (`tools/perf/bench.sh LookupChaseGateBenchmark
  --sync`, a BenchTable: Off / Auto / On), and the owner's runs on other machines if the site shows them.
- vector loops guide (EECS055 reasons list): the new wide-component reason "declares M locals per 16 rows, past the 32
  a job's loop may declare to be inlined".
- architecture page (generated code): the twin job beside a method's own job (as `Job{i}Rows` for vector tails).
- public skill (skills/easyecs/SKILL.md): "a chase through `Lookup<T>` at an `in` component's id is prefetched when the
  world outgrows the cache: keep ids in `in` components".
- `api.mdx`: nothing (`Lookup<T>.PrefetchesPastLastLevel` / `PrefetchAhead`, `LookupLanes.Prefetches` are hidden, for generated code).

(checked line by line 2026-12-25: 3 written, 1 added [queries], 0 obsolete, 5 internal)

### A gate per form (merged here from its own section, 2026-11-07)

Decision record draft (decisions.mdx + .zh.mdx, next to the prefetch gate's record): **A prefetch gate per form.**
Decision: each prefetching form reads the cache it pays past. The row form's chases of other entities (one thread,
parallel, fused walks, a buffer's elements, lambda passes) and `World.DestroyEntities`' id list prefetch once their
memory leaves one core's L2; index probes (on one thread and in parallel) and the vector loops' chases only past the
last-level cache. The L2 is read like the last-level cache (Linux sysfs level-2 index then sysconf, Windows
`GetLogicalProcessorInformationEx` level 2, macOS `hw.perflevel0.l2cachesize` / `hw.l2cachesize`), only where a prefetch
exists; an unknown L2 uses the last-level gate. Why: between the L2 and the LLC (262,144 and 1M entities on a 2 MiB L2
/ 260 MiB L3 x86) the row chases run 1.20-1.36x faster, the fused walk 1.44-2.0x, DestroyEntities 1.22-1.35x, the
buffer chase 1.04-1.26x; inside the L2 the gate keeps today's code (forced on costs 1.12-1.6x). Considered: one gate on
the L2 for every form (probes 1.13-1.6x slower forced on at 262,144, the vector loop 1.04-2.1x); parallel probes on the
L2 (the owner's first list: a wash at 262,144, 1.16x slower at 524,288, faster only at 1M: kept on the last level); a
multiple of the L2 (no form needed one: each that pays, pays from the first size past it). Numbers:
`borrowed-ideas.md` item 1, "A gate per form".

Docs to-dos (docs pass, en + zh):
- guide page of `Lookup<T>` (the prefetch section written for feat-prefetch-all): "past the L2 for chases of other
  entities, past the last-level cache for keyed lookups and vector loops"; the "What it costs" line of each.
- performance / why-fast: the per-form BenchTable gains the 262,144 size (`tools/perf/bench.sh ProbePrefetchBenchmark
  ChaseFormsPrefetchBenchmark IdListPrefetchBenchmark LookupChaseGateBenchmark --sync`; the classes' default sizes are
  now 1k / 262,144 / 1M / 16M).
- introspection page: DescribeSchedule's scalar line reads "lookups prefetched past the cache" (the form decides which).
- faq (ARM64 / other machines): the gate reads the L2 too; unknown L2 = the last-level gate.
- `api.mdx`: nothing (the new `Lookup<T>.PrefetchesPastL2` is hidden for generated code, a name for the owner to see).

(checked line by line 2026-12-25: 0 written, 2 added [queries, diagnostics], 0 obsolete, 3 internal)

## feat-call-inliner: vector loops inline the user's own calls

- systems.mdx and the guide's "what vectorizes" list: helpers are inlined. Say "write helpers freely", then list the
  callees that are inlined (static, extension and C# 14 extension members, struct and component instance members
  including ones writing `this`, local functions, up to 8 deep, ref/out arguments, early returns, a structural change
  through a generated member) and the limits (virtual, interface or delegate targets, another assembly, recursion,
  deeper than 8, a body with a loop / lambda / try / switch / fixed / stackalloc, a writing helper inside a larger
  expression, a body naming a private or file-local member: make it internal). Lambda passes do not inline.
- guide/help/analyzer.mdx: EECS055's new reasons and their Warning (fixable: "call it in a statement of its own", "make it
  internal") / Info split; EECS055 applies only to [ForEach] methods.
- Views page: views are inlined through the same path; drop any mention of a compilation copy.
- performance / why-fast: KernelBenchmark.StepHelpers (equal to StepGenerated) and the Slices' Think (4.5-4.8x
  faster) through bench.json (`tools/perf/bench.sh KernelBenchmark Slices --sync`); the generator's IDE keystroke about
  half (GeneratorBenchmark EditMethodBodyIde 417 → 214 ms, 57 → 28 MB; build-mode keystroke +18%).
- changelog + README "What's new": helpers inlined into vector loops; IDE keystroke cost halved.
- the public skill: helpers are fine in [ForEach] methods; keep the members they name internal, not private; no
  virtual, interface or delegate calls in pass code.
- decisions.mdx + .zh.mdx, next free D: "Vector loops inline the user's own calls". Decision: Kernel inlines calls
  whose source is in the compilation before translation; each callee read once per compilation, refused on syntax
  first, bound in a speculative model of the method body; system loops computed only for implementation output;
  views desugared as a static local function in the same speculative body. Why: users should not avoid their own
  helpers (StepHelpers = StepGenerated; Slices 4.5-4.8x). Considered: a compilation copy per method (+80 ms, +19 MB
  per keystroke for 40 view methods); inlining in the declaration transform (reruns per keystroke); a code fix for
  "call it in a statement of its own" (not semantics-preserving: `x = a.V + Take(ref a)`). Limits: depth 8; no
  recursion, virtual, interface, delegate or cross-assembly callees; private members stay calls.

(checked line by line 2026-12-25: 1 written, 3 added [vector-loops, analyzer, skill], 0 obsolete, 3 internal)

## feat-locality-core (L1 + L3 of locality.md: D137, D138; D135 went to WP0b, D136 may go to feat-arm-parity)
- New guide page (or a section of high-performance.mdx + zh): ordered tables. That the order is inferred for pair
  methods (no attribute), `[OrderBy]` as the override (non-spatial keys), `Interval` / `Margin` (GROMACS's nstlist and
  buffer), `SortRows<T>`, what a sort costs (RowOrderBenchmark: BenchTable), `world.Clusters<T>()` / `entities.Clusters` /
  `RowClusters.Pairs` for hand-written searches until the pair form ships, refs and handles ending at a sort (like any
  structural change), saves keeping the row order and redrawing the boxes at the next update.
- refs-and-await.mdx + zh: a sort is a structural change at the start of an update (re-acquire refs after it).
- saves.mdx + zh, snapshots.mdx + zh: the row order is kept, boxes redrawn (D137).
- analyzer.mdx + zh: EECS104 (section, table row; EECS range) and EECS041's list (SortRows, OrderRows).
- high-performance.mdx + zh: Lookup targets ordered by their target read near rows (LookupOrderBenchmark: Chase 2x,
  64-table gathers 4.6x at 1M); `Lanes.Selection` for a row list from a mask; Compact on every ISA (NEON, SSSE3).
- architecture.mdx + zh: RowOrder in the table diagram (Archetype.Order, Permute), the cluster side array.
- (merged: "Sweep 2026-11-07", item S5) glossary + zh: ordered table (有序表), cluster (簇, the unit of an ordered table; 块 is the parallel chunk), box (包围盒), margin (余量), cadence (节奏);
  tools/docs/ApiDocs/zh/README.md glossary gets the same rows.
- changelog / README What's new: ordered tables (the read path), Lanes.Selection, Compact on ARM64.
- Benchmarks into bench.json: RowOrder, LookupOrder, Pairs (Core*), Compress (CoreCompact) after the reference run.
- skills/easyecs/SKILL.md (public skill): ordered tables (the order is inferred; `[OrderBy]` only for orders no pair
  method implies; refs end at a sort), `Clusters` / `Pairs` for hand-written neighbor searches, `Lanes.Selection`.
- The Native AOT listing of `Lanes.Compact`'s loops on the owner's AOT check (the tables are RVA data now; no class-init
  check expected) and the M4 rerun of `CompressBenchmark` (the 128-bit TBL form against the prototypes' ShuffleTable).

(checked line by line 2026-12-25: 6 written, 2 added [high-performance, changelog], 0 obsolete, 3 internal)

### Decision record drafts (D137, D138)

The records for decisions.mdx / .zh.mdx, written in the docs pass (index rows after the last record; renumber if
D137 / D138 are taken by then, and fix the numbers in `Declarations.cs`, `RowOrder.cs`, `tools/docs/ApiDocs/zh/orderbyattribute.xml`,
roadmap). The zh drafts carry the decision and what was considered; their **数据** sections are still to translate
from the English. Raw reports: BenchmarkDotNet's markdown, quoted below; the snapshots were frozen copies of the
branch (A = 0e206d8 + the NEON prototypes, B/F = this branch).

<details><summary>D137 (en)</summary>

## D137. Tables keep their rows in the order of a key, with a box per cluster of rows [#d137-ordered-rows]

**Decision.** A table can keep its rows sorted by a key and draw an axis-aligned box over each cluster of rows: the
layout a pair kernel reads (a cluster of rows against a cluster, the pairs of clusters found from the boxes), and a side
effect for every pass that reads other entities: readers sorted by their targets read near records and rows.

- **Who asks.** The order is normally inferred: the setup of a generated method that compares positions within a
  cutoff calls `World.OrderRows<T, TOrder>(axes, cell, interval, margin)` for the component it reads positions from.
  `TOrder` is a struct implementing `IRowOrder<T>` with static `Key` and `Point` (no delegate, one sort per key type
  compiled for it); the key is `RowKeys.Morton` of the position quantized by the cutoff (63, 32 or 21 bits per axis,
  clamped in integers). The request covers the tables there now and those to come; the first request for a component
  stands. `[OrderBy]` on a member (its generated `IOrderKey<TKey>`) overrides it for every world: a non-spatial key, or
  another cell. A table nobody asked an order for pays one null check where a row moves or the rows shrink.
- **The sort.** An LSD radix sort of (key, row) pairs over pooled buffers, 32-bit keys when they fit, the bytes every
  key shares skipped, nothing moved when the rows are already in order; then one permutation (`Archetype.Permute`)
  of every column, presence bit, change tick (the word and block summaries rebuilt from the ticks) and slot, under
  the structural gate, bumping `StorageVersion`. Rows lacking the component sort last. It runs at the start of the
  default group's update every `interval` updates (GROMACS's `nstlist`), or at once with `SortRows<T>()`; both throw
  during a pass (EECS041 lists them). Refs, handles' cached rows and marked rows end at a sort as at any row move.
- **Clusters.** 8 rows where `Vector256` is hardware, 4 otherwise (ARM64's NEON is 128 bits wide), or the power of two
  up to 64 a request asks for, so a kernel's cluster is one register of floats per axis. The sort draws each cluster's box
  over `axes` axes of `Point`, widened by the margin; a row that moves into a cluster between sorts widens that cluster's
  box; rows created after the sort wait past `SortedRows` until the next one. The boxes live in a side array of the
  order (bounded by the table's clusters, released by `TrimExcess`), never in a hot struct. `world.Clusters<T>()` and
  `EntitySpan.Clusters` hand out `RowClusters`: the boxes, a cluster's rows, read-only columns, ids, presence, and
  `Pairs(cutoff, into)` / `Pairs(other, cutoff, into)`, the cluster pairs whose boxes come within the cutoff (a sweep over the
  boxes sorted by their low side on the first axis, the other sides gathered into that order).
- **Saves.** A restore or a load keeps the physical row order it finds (a save writes rows in table order) and drops
  the boxes; the next update sorts (rows already in order cost the keys and the boxes) and draws them. Writing the
  boxes into a save would tie the format to the cadence for nothing the first update does not rebuild.
- **EECS104** reports an `[OrderBy]` the generated part cannot keep: a key that is not a plain value (a struct, a
  string), box members that are not floats or one `Vector2` / `Vector3`, a bad interval or margin, two keys, a
  singleton, or `OrderKey` / `BoxPoint` written by hand as well.

**Numbers.** Xeon 2.10 GHz VM (4 cores, AVX-512), .NET 10, BenchmarkDotNet's default job, two rounds over frozen
snapshots; other agents shared the machine (load average 1.1 to 11 at the start of a class), so differences under
about 10 % between A and B are noise. Every row allocates 0 B.

- **The sort** (`RowOrderBenchmark`, one call, round 1 / round 2). Narrow table (the ordered component alone), all
  rows reversed: 1k 13.8 / 15.9 µs, 10k 178 / 195 µs, 100k 2.33 / 2.38 ms, 1M 32.7 / 38.1 ms. Wide table (six more components, one tracked, one
  managed): 23.7 / 25.0 µs, 351 / 312 µs, 3.51 / 3.78 ms, 71.8 / 81.1 ms. A churn of 1 % of the keys costs as much as a reversal (every row between
  a moved key's old and new place shifts). Rows already in order: 0.66 / 0.67 ms at 100k, 6.5 / 7.0 ms at 1M (the keys and the
  boxes, about 6.5 ns per row).
- **The pair kernel on the core's layout** (`PairsBenchmark`, per tick, round 1 / round 2): the cluster kernel reading
  the table's own columns in their sorted order against the phase-0 prototype reading sorted side arrays
  (`Clusters`): crowd 1k 60.4 / 60.5 against 52.6 / 53.9 µs, 10k 747 / 697 against 597 / 647 µs, 100k 7.59 / 7.41
  against 6.70 / 6.91 ms; sparse 1k 30.0 / 29.5 against 28.2 / 28.0 µs, 10k 452 / 324 against 328 / 323 µs, 100k
  3.50 / 3.61 against 3.40 / 3.50 ms: within 0-15 % of the copies, without the per-tick copies a live world would need
  (the prototype's `ClustersWithCopies10`). With the core's sort and the pair lists rebuilt every 10 ticks
  (`CoreClustersSort10`), against phase 0's grid read through lookups (its baseline, section 6.1 of the plan): crowd 10k 0.82 / 0.81 ms against 9.95 ms, 100k 9.9 / 10.3 ms against 153 ms (12-15 times); sparse 10k 0.43 / 0.42 ms against 2.15 ms, 100k 5.1 / 5.1 ms against 34.7 ms (5-7 times).
  The cluster-pair search was the largest part of a rebuild: gathering the other sides into the sorted order once (instead of copying a table's sides per candidate) took the 100k rebuild from 11.0 / 11.3 to 9.9 / 10.3 ms in a crowd and from 5.77 / 5.75 to 5.08 / 5.14 ms sparse.
- **Clusters of 16** (`CoreClusters16`, two 8-row clusters per 512-bit kernel step): within 5 % of 8 at 1k and 10k in a
  crowd, 22-25 % slower at 1k sparse and at 100k. 8 (4 on ARM64) stays the size; a request can ask for another.
- **Readers ordered by their targets** (`LookupOrderBenchmark`, round 1 / round 2, measured before the merge of the reworked LookupChase / LookupGather (the same passes, `Steer` then), one table of readers sorted once by
  the target's id): `Lookup` chases across 1M entities 15.7 / 17.8 ms → 7.60 / 7.34 ms; across 100k 890 / 819 →
  421 / 384 µs. D131's gathers with targets in 64 tables at 1M 11.5 / 13.3 ms → 2.48 / 2.58 ms, and the method row by
  row 11.6 / 11.1 → 3.09 / 3.05 ms: once ordered, the gathers beat the method row by row in the case they lost.
- **A table without an order** (A/B against the snapshot before this change): `WorldSimulation` at 100k 1.18 → 1.16 ms in
  round 1, 1.27 → 1.33 ms in round 2 (10k 98 → 97 µs, 101 → 109 µs); `BattleServer` 3.45 → 3.82 ms in round 1 (B started at load 7.4), 3.88 → 3.87 ms in round 2; `OperationBenchmark` (EasyEcs rows) within -10 % / +1 %; `StructuralLoopBenchmark`
  within ±5 %; `BulkBenchmark` within -5 % / +9 % (StunAndLift 22.9 → 25.0 µs in round 1, 24.5 → 25.3 µs in round 2; DisableAndEnable 20.8 → 23.0, 23.4 → 22.2 µs).

**Considered.**
- **A user-facing attribute as the main entry point**: users would name the key and the cell for every component a
  pair method reads; the generator sees the distance test and the cutoff already. `[OrderBy]` stays for orders no
  method implies.
- **Hilbert keys**: taken later for two axes (research-pair-wide-clusters): Morton's jumps left a crowd's clusters
  spanning up to the map and many L-shaped, and the pairs they cost outweigh the key's few more instructions per sort.
- **Sorting on every write, or a tree of rows**: GROMACS re-sorts on a cadence; the margin keeps the boxes valid
  between sorts, and a sort of rows already in order costs the keys and the boxes only.
- **Clusters of 16 rows**: see the numbers.
- **Moving only the rows out of order**: a random 1 % churn already moves most rows, so the sort moves every row once.
- **A box tree for the cluster pairs** (the prototype's): one walk per cluster; the sweep over sorted low sides is
  simpler, needs no tree to keep, and is parallel-safe (it reads the boxes only).
- **Saving the order and the boxes**: see Saves.

</details>

<details><summary>D138 (en)</summary>

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 17 internal)

## D138. Compaction picks its instructions at run time on every machine; `Lanes.Selection` is the one row-list helper [#d138-compaction-everywhere]

**Decision.** `Lanes.Compact` (the stream compaction behind `Emit.AddIds` / `AddLanes`, `CollectIds` and batch
methods) walks a word of 64 selected bits in the first form that fits:

1. **4 selected or fewer**: one write per bit (TZCNT), on every machine.
2. **AVX-512**: `CompressStore`, 16 lanes of 4 bytes or 8 of 8 bytes per instruction.
3. **12 selected or fewer**: one write per bit again (below that, the narrower vector steps cost more than the bits).
4. **AVX2**: a permutation table (`PermuteVar8x32`, one entry per byte of the mask for 8 lanes of 4 bytes, one per
   nibble for 4 lanes of 8 bytes; Polychroniou, Raghavan and Ross's selective store).
5. **128-bit, 4-byte lanes**: a byte shuffle per nibble (16 entries of 16 bytes) through
   `AdvSimd.Arm64.VectorTableLookup` (NEON `TBL`) on ARM64 and `Ssse3.Shuffle` (`PSHUFB`) on x86.
6. **Otherwise** (8-byte lanes without AVX2, other sizes): the scalar walk.

The vector steps (4 and 5) are branch-free: each stores a whole vector and advances by its count while the
destination has room for a whole vector; the last selected elements (fewer than a vector) are then written one per
set bit. So every form reads nothing past the end of the source and writes only the selected count, with no partial
store. Every intrinsic sits behind its `IsSupported`, so one build runs everywhere and the JIT drops the branches a
machine cannot take. The tables are literal data in the assembly (`ReadOnlySpan<byte>` over constants): nothing to
initialize, so under Native AOT a loop reading one checks no class initialization; the AVX2 permutations are a byte
per lane widened by the load (`VPMOVZXBD`), 2 KiB. `Lanes.Selection(mask, first, destination)` writes the row numbers a
mask selects (`Compact` over 0..63, then `first` added a vector at a time): the one call a generated loop or the core
makes for a row list, so generated text never names an instruction set.

**Where compaction is not used.** The TZCNT walks of generated loops (`ArityGenerator`'s masked walks,
`SystemGenerator.Fusion`) call the method once per row or per run of rows; a row list first would add a pass without
removing a call. `MarkedRows` keeps bit words (applying them is a structural change per row, which dominates), and
`World.Bulk`'s walks likewise. `Kernel.Structural`'s emitted `Emit.AddIds` / `AddLanes` already go through
`Compact`.

**Numbers.** Xeon 2.10 GHz VM (AVX-512), .NET 10, BenchmarkDotNet's default job, two rounds, base (A) against this
change, the instruction sets turned off with `DOTNET_EnableAVX512=0` / `DOTNET_EnableAVX2=0` (the ISA column of each
report confirms the knob; `DOTNET_EnableAVX512F` is ignored by .NET 10). `CompressBenchmark.CoreCompact` (4-byte row
numbers from a float condition, 10 / 50 / 90 % selected), round 1 / round 2:

| ISA | Rows | 10 % | 50 % | 90 % |
|---|---|---|---|---|
| AVX-512 | 4,096 | 1.07 / 0.98 → 0.87 / 0.93 µs | 1.08 / 1.15 → 1.03 / 1.02 µs | 1.15 / 1.11 → 1.06 / 1.04 µs |
| AVX-512 | 262,144 | 88 / 80 → 87 / 88 µs | 82 / 83 → 89 / 85 µs | 89 / 91 → 92 / 90 µs |
| AVX2 | 4,096 | 0.93 / 0.90 → 0.89 / 0.83 µs | 4.17 / 3.76 → 1.52 / 1.54 µs | 3.82 / 3.81 → 1.60 / 1.51 µs |
| AVX2 | 262,144 | 125 / 108 → 130 / 111 µs | 268 / 269 → 168 / 156 µs | 233 / 237 → 145 / 149 µs |
| SSE4.1 (128-bit) | 4,096 | 1.54 / 1.63 → 1.44 / 1.45 µs | 4.65 / 4.71 → 3.02 / 3.06 µs | 4.33 / 4.32 → 3.25 / 3.22 µs |
| SSE4.1 (128-bit) | 262,144 | 136 / 144 → 153 / 144 µs | 321 / 312 → 251 / 228 µs | 302 / 285 → 212 / 213 µs |

AVX-512 is unchanged (its form was already there); 10 % is within the rounds' spread everywhere (the worst pair,
SSE4.1 at 262,144, is 136 → 153 in one round and 144 → 144 in the other). `CompactBenchmark` (1M rows, 8-byte ids)
without AVX-512: `Compact` 1.08 ms → 0.78 ms and `CollectIds` 0.87 → 0.64 ms at 50 %; without AVX2 equal (8-byte
lanes keep the scalar walk). All 0 B. ARM64 (NEON `TBL`) runs the 128-bit form; the owner's M4 measures it.

**Considered.**
- **A public compaction API per instruction set**: users would write the dispatch the core already does;
  `Lanes.Compact` and `Lanes.Selection` stay the only entry points.
- **A partial store per step at the destination's end** (a masked store with AVX2, a copy of a variable length on
  128-bit vectors): every step after the first few selected ones paid for it at low density; a whole-vector loop and
  the last elements one per bit cut the 128-bit form at 50 % from 1.67 to 1.36 µs (4,096 rows, screening).
- **The base's branch-free scalar walk for 5 to 12 selected** instead of a write per bit: 2.7 µs against 0.85 at
  4,096 rows and 10 % without AVX-512 (screening); dropped.
- **No sparse rule** (the vector steps from 5 selected): 10 % lost (0.90 against 0.81 µs, 122 against 104 µs).
- **A 128-bit form for 8-byte lanes** (two lanes per step, a 4-entry table per 2 bits): 32 steps a word lost to the
  scalar walk, `CompactBenchmark` without AVX2 at 1M ids and 50 % selected 1.19 ms against 1.00 ms; dropped.
- **Steps that skip an empty part of the mask**: a branch per step mispredicts on mixed masks; the 128-bit path with
  those branches ran 3 times slower than the scalar walk at 50 % selected.
- **Static readonly tables built by code**: Native AOT checks the class's initialization on every read in a loop
  (`audit-vector-loops`, "Read the loop the JIT wrote"); literal data costs nothing to initialize.
- **A table per 16 bits** (AVX-512's width without `VPCOMPRESS`): 2 MB against the 2 KiB and 256 B tables that stay
  in L1 next to the loop that reads them.

</details>

<details><summary>D137 (zh)</summary>

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 8 internal)

## D137. 表按键的顺序保存行，每簇一个包围盒 [#d137-ordered-rows]

**决定。** 一张表可以让它的行按某个键排好，并在每簇上画一个轴对齐包围盒：这是成对内核读取的布局（一簇行对一簇行，
簇对由包围盒找出），也让每个读取其他实体的遍历顺带受益：按目标排好的读取方读到的记录和行彼此相近。

- **谁来要求。** 顺序通常是推断出来的：生成的方法若在一个截断距离内比较位置，它的初始化就为读取位置的组件调用
  `World.OrderRows<T, TOrder>(axes, cell, interval, margin)`。`TOrder` 是实现 `IRowOrder<T>` 的结构体，带静态的
  `Key` 和 `Point`（没有委托，每种键类型编译出一份排序）；键是按截断距离量化后位置的 `RowKeys.Morton`（每轴 63、32 或
  21 位，用整数钳位）。这个要求覆盖现在和以后的表；一个组件以第一次要求为准。成员上的 `[OrderBy]`（生成它的
  `IOrderKey<TKey>`）对所有世界覆盖推断：非空间的键，或另一个格子大小。没人要求顺序的表，只在行移动或行数收缩处多一次判空。
- **排序。** 对 (键, 行) 对做 LSD 基数排序，缓冲区来自池，键放得下时用 32 位，所有键共有的字节跳过，行已经有序时什么也不搬；
  然后在结构门下对每一列、存在位、变更 tick（字和簇的摘要由 tick 重建）和槽做一次置换（`Archetype.Permute`），并增加
  `StorageVersion`。没有这个组件的行排在最后。它每隔 `interval` 次更新在默认组更新开始时运行（GROMACS 的 `nstlist`），
  或用 `SortRows<T>()` 立即运行；两者在遍历中都会抛出（EECS041 列出它们）。ref、句柄缓存的行和标记的行在排序时失效，和任何行移动一样。
- **簇。** `Vector256` 有硬件支持时 8 行，否则 4 行（ARM64 的 NEON 宽 128 位），或要求指定的不超过 64 的 2 的幂，
  这样内核的一簇正好是每个轴一个浮点寄存器。排序在 `Point` 的 `axes` 个轴上画出每簇的包围盒，再加上余量；两次排序之间
  移进某簇的行会扩大那簇的包围盒；排序之后新建的行排在 `SortedRows` 之后，等下一次排序。包围盒放在顺序的旁路数组里
  （以表的簇数为界，`TrimExcess` 释放），从不进热结构。`world.Clusters<T>()` 和 `EntitySpan.Clusters` 给出 `RowClusters`：
  包围盒、一簇的行、只读列、id、存在位，以及 `Pairs(reach, into)` / `Pairs(other, reach, into)`：包围盒相距在 reach
  之内的簇对（按第一轴低边排序后扫描，其他边按这个顺序收集）。
- **存档。** 恢复或读档保留它读到的物理行序（存档按表内顺序写行），丢掉包围盒；下一次更新会排序（已经有序的行只花键和包围盒的开销）
  并重画它们。把包围盒写进存档会把格式和节奏绑在一起，而第一次更新本来就会重建它们。
- **EECS104** 报告生成的部分无法维护的 `[OrderBy]`：键不是普通值（结构体、字符串）、包围盒成员不是 float 或一个
  `Vector2` / `Vector3`、interval 或 margin 不合法、两个键、单例，或者同时手写了 `OrderKey` / `BoxPoint`。

**数据。** NUMBERS

**考虑过的方案。**
- **以面向用户的特性为主入口**：用户要为邻居对方法读取的每个组件写出键和格子；而生成器已经看到距离判断和截断距离。
  `[OrderBy]` 留给没有方法暗示的顺序。
- **Hilbert 键**：后来在两个轴上采用（research-pair-wide-clusters）：Morton 的跳跃让人群的簇横跨到整张地图、很多簇呈 L 形，它们多出的邻居对比每次排序时键多出的几条指令贵。
- **每次写入都排序，或行的树**：GROMACS 按节奏重排；余量让包围盒在两次排序之间保持有效，已经有序的行排序只花键和包围盒的开销。
- **16 行的簇**：见数据。
- **只搬不在位置上的行**：随机 1 % 的变动已经搬动大多数行，所以排序把每行搬一次。
- **簇对用包围盒树**（原型的做法）：每簇走一遍树；按低边排序后扫描更简单，没有树要维护，也可以并行（只读包围盒）。
- **把顺序和包围盒存进存档**：见存档。

</details>

<details><summary>D138 (zh)</summary>

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 12 internal)

## D138. 压缩在每台机器上运行时选择指令；`Lanes.Selection` 是唯一的行列表辅助 [#d138-compaction-everywhere]

**决定。** `Lanes.Compact`（`Emit.AddIds` / `AddLanes`、`CollectIds` 和批处理方法背后的流压缩）对 64 位选择字使用
第一个适用的形式：

1. **选中不超过 4 个**：每位写一次（TZCNT），所有机器都一样。
2. **AVX-512**：`CompressStore`，每条指令 16 个 4 字节通道或 8 个 8 字节通道。
3. **选中不超过 12 个**：再次每位写一次（低于这个数，更窄的向量步骤比逐位更慢）。
4. **AVX2**：置换表（`PermuteVar8x32`，8 个 4 字节通道时掩码每个字节一项，4 个 8 字节通道时每 4 位一项；Polychroniou、
   Raghavan 和 Ross 的选择性存储），每一步整体写出、游标按这一步的个数前进，所以没有一步按它的位做分支。
5. **128 位、4 字节通道**：每 4 位一次字节重排（16 项，每项 16 字节），ARM64 上走 `AdvSimd.Arm64.VectorTableLookup`
   （NEON `TBL`），x86 上走 `Ssse3.Shuffle`（`PSHUFB`），同样没有分支。
6. **其他情况**（没有 AVX2 时的 8 字节通道、其他大小）：标量遍历。

每个 intrinsic 都在它的 `IsSupported` 之后，所以一份构建到处能跑，JIT 会去掉这台机器走不到的分支。每种形式都不读源末尾之后的内容，
只写选中的个数（向量步骤留出一整步的空间，或在边上退回标量遍历）。`Lanes.Selection(mask, first, destination)` 写出掩码选中的行号
（对 0..63 做 `Compact`，再按向量加上 `first`）：生成的循环或核心要行列表时只调这一个，所以生成的代码从不写出指令集的名字。

**不用压缩的地方。** 生成循环里的 TZCNT 遍历（`ArityGenerator` 的掩码遍历、`SystemGenerator.Fusion`）每行或每段行调一次方法；
先做行列表只多一遍，不少一次调用。`MarkedRows` 保留位字（应用它们是每行一次结构变更，那才是大头），`World.Bulk` 的遍历也一样。
`Kernel.Structural` 生成的 `Emit.AddIds` / `AddLanes` 已经走 `Compact`。

**数据。** NUMBERS

**考虑过的方案。**
- **每个指令集一个公开的压缩 API**：用户要自己写核心已经做好的分派；`Lanes.Compact` 和 `Lanes.Selection` 仍是仅有的入口。
- **8 字节通道的 128 位形式**（每步两个通道，每 2 位一项的 4 项表）：每个字 32 步，输给标量遍历，没有 AVX2 时
  `CompactBenchmark` 在 1M 个 id、选中 50 % 时 1.19 ms 对 1.00 ms；放弃。
- **跳过掩码空的部分的步骤**：每步一个分支，在混合掩码上预测失败；带这些分支的 128 位路径在选中 50 % 时比标量遍历慢 3 倍。
- **每 16 位一张表**（没有 `VPCOMPRESS` 时 AVX-512 的宽度）：2 MB，而 8 KB 和 256 B 的表和读它的循环一起留在 L1。
- **没有 AVX-512 时用标量遍历**：核心以前的做法；NUMBERS_SCALAR。

</details>

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 5 internal)

## feat-locality-pairs (L2: the generated pair form)

What shipped (code): `[Neighbor]` parameters (`src/EasyEcs.Core/OrderedTables/Pairs.cs`), the pair pass (`World.ForPairs`, hidden;
`IPairJob` / `PairRun`, hidden), the generated order, job and vector loop (`SystemGenerator.Pairs.cs`, `PairForm.cs`,
`Kernel.Neighbors.cs`), EECS105-107 (`EasyEcsAnalyzer.Pairs.cs`). Numbers: the final report of the branch (PairsBenchmark
`Generated` / `GeneratedRows` against `GridLookups` and `CoreClusters`).

Docs pass:
- **New guide page `guide/pairs.mdx` + `.zh.mdx`** (or a section of the locality page if one exists by then): when to
  use a pair method (sums over neighbors within a cutoff, the nearest within a range, counts), the form (row
  components, `[Neighbor] in` components, the test first: `if (d2 >= r2) return;` or the rest under `if (d2 < r2)`),
  the distance forms the generator reads (sums of `dx * dx`, `Vector2/3.DistanceSquared`, `(a - b).LengthSquared()`),
  cutoffs (constants, statics, singletons, values, the row's `in` components: a cutoff per row), two kinds of entity
  (`[Neighbor] in Quarry _` as the neighbors' filter, `[With<Hunter>]` on the rows), self included (exclude with
  `d2 == 0` or the entity), ties broken by the entity (lower index wins), the vector loop and when it stays one pair at
  a time (the neighbor's `Entity`, lookups, reductions, structural changes: Kernel's reasons), costs (O(n) boxes per
  pass, a sweep of the clusters when one left its box, the pairs within reach), pitfalls (no Parallel / Slices / change
  filters / [Consume]; the row's write must not be a component the neighbor reads), the "keep the current target"
  pattern (a [ForEach] with a Lookup before the pair method leaves a hint in the target component).
- **Analyzer list**: EECS105 (Error), EECS106 (Warning), EECS107 (Info, no code fix and why) on the analyzer page,
  en + zh.
- **api.mdx complexity rows**: `[Neighbor]` (a pass: O(rows + neighbors) to draw boxes, O(w log w) sweep when a
  cluster left its box, O(pairs within reach + cluster pairs) per pass). `IPairJob`, `PairRun`, `World.ForPairs` are
  EditorBrowsable(Never), so ApiDocs skips them (generated code calls them).
- **example.mdx / BattleServer** (L4, finish phase): the battle server gains a pair method where it searches
  neighbors (the AOI or separation); keep its regions.
- **Migration / README "What's new"**: a new attribute, no breaking change; README "What's new" entry.
- (merged: "Sweep 2026-11-07", item S6) **The public skill** (`skills/easyecs/SKILL.md`): "a neighbor search is a pair method, not a grid": the form and the
  test-first rule.

L4 (moved to the finish phase by the owner, 2026-10-26): what it needs from L2.
- **VoxelServer `ZombieTargetSystem`** (`samples/VoxelServer`, Zombies.cs:51-80, Terrain.cs:371-385 with `ChunkRing`):
  a `Keep` [ForEach] with `Lookup<Position>` / `Lookup<Player>` (the current target kept while within Vision: the
  hint `Distance = -1`), then a pair method over zombies x players, the cutoff `z.Vision * z.Vision` (per row), ties to
  the lower `EntityId.Index` (NeighborTests.TheCurrentTargetIsKeptWhileInSightThroughAHint is that system). The chunk
  ring goes, so does `ChunkRing`'s upkeep where nothing else reads it.
- **VoxelServer `Pickup`** (Items.cs:43-69): a pair with a write to j (the item picked up). Not built: needs
  `[Neighbor] ref` and a pass that runs the pairs of one neighbor in one place (the owner of j). The API fits:
  `PairRun.Others<T>()` returns a ref; EECS105 refuses `[Neighbor] ref` today with its reason. Until then Pickup stays
  as it is, or the pickup is an Emit<T> record (row, item) resolved by a second pass.
- **NearestPlayer** (the samples' nearest): the pair method with a cutoff and a `Nearest` component reset before the
  pass; a query without a range (nearest of everything) is not a pair method (no cutoff: EECS106).
- **Templates / demo**: a pair method in the demo's boids (the separation) if the demo gains one.

Decision record drafts (numbered at merge, after the feat-prefetch-all drafts):
- **D139 The pair form.** Decision: a `[ForEach]` method with `[Neighbor] in` parameters runs per pair within the
  cutoff its first test names; the generator reads the test (distance forms above, cutoff values) and writes the
  order (Morton keys over the axes the test names, cell = the largest reach), the pair lists (clusters of
  `Vector<float>.Count` rows, boxes drawn every pass against the kept boxes widened by an adaptive margin, a sweep of
  the A boxes widened by their clusters' reach against raw B boxes when one left) and the vector loop (a cluster's rows
  in lanes, each neighbor broadcast, the body masked: GROMACS's cluster pair with i in lanes). Why: users write what
  one pair does, as the owner's rule (locality.md 3.4) asks; every pair order per lane is the scalar order (B tables
  in query order, rows in order), so the vector loop and the method per pair are bit for bit equal and the pruning is
  invisible. Considered: lists per entity (Verlet lists; the 4 B per neighbor per entity, and no vector form), the
  8 x 8 kernel over L1's clusters (CoreClusters: needs the clusters sorted every pass and lists cached by the caller; the
  clusters here are the table's own rows in order and need no sort to stay right), a grid of cells (the baseline), a
  code fix from hand-written grids (EECS107 is Info without a fix: the grid's upkeep and its readers go with it, which
  a fix cannot see). Numbers: PairsBenchmark Generated / GeneratedRows vs GridLookups / CoreClusters (final report).
- **D140 Ties and the nearest form.** The pair order is the tables' rows (not entities); a nearest search breaks ties
  by `EntityId.Index` so its result does not depend on the order; "keep the current target" is a hint in the
  component written by a pass before the pair method, never state in the system.

(checked line by line 2026-12-25: 6 written, 0 added, 0 obsolete, 6 internal)

## feat-pairs-2 (L2 leftovers: backlog item 1)

What shipped (code), each with its tests and the analyzer's messages:
- **Writes of the neighbor** (`[Neighbor] ref T`, 1cdc80f): the pairs run one at a time in the order of the tables'
  rows (a pickup), the written neighbor rows stamped (`PairRun.StampOther`); EECS105 reports a neighbor component the
  row reads or writes and one taken twice; EECS025 a `[Neighbor] ref` only read (fix: `in`).
- **Parallel pair passes** (`[ForEach(Parallel = true)]` on a pair method that writes no neighbor, d105c5e):
  `World.ForPairsParallel`, chunks of whole words of clusters, bit for bit the serial pass; `IPairJob.Stamp` stamps
  the rows after the chunks. PairsBenchmark `GeneratedParallel` 1.7-2.6x the serial pass, 0 B (92e71e9).
- **EECS107's fix** (356aa40, ef5f588): a mechanical neighbor search (candidate ids through `Lookup<T>`, or a walk of
  `world.Read` / `Query` of other entities) rewritten as the pair method; Warning with the fix when mechanical, Info
  otherwise.
- **Lists of each row's neighbors** (Verlet lists, 0cad100, b355f64): a run may carry each row's list instead of its
  cluster's ranges, picked by the estimated cost (`PairState.Lists`, internal, Auto by default); bit for bit the
  ranges.
- **`Reduce<T>` and `Mut<T>` in pair methods** (VoxelServer GA1, 93264a3): `ref Reduce<T>` (so `[Accumulate]`
  totals) serial and parallel, each chunk's copy of the job combined in chunk order (`IPairJob.Merges` / `Merge`);
  a component of the row as `Mut<T>` (`Mut<DynamicBuffer<T>>` included) next to `[Neighbor] ref` writes, stamping
  only the rows it writes (`PairRun.MutRows`); a parallel pair method with a `Mut<T>` is EECS105 (take it by `ref`, or
  drop Parallel). Both keep the pairs one at a time (EECS055 names the parameter).
- **Renames** (owner-approved): the ordered table's block is a cluster (`RowClusters`, `ClusterPair`, `world.Clusters<T>()`,
  `EntitySpan.Clusters`, `RowOrder.DefaultClusterSize`); the pair run's window is a cluster and
  its reach the cutoff (`PairRun.ClusterSize`, `CutoffPerRow`, `CutoffSquared`, `CutoffsSquared`, `Cutoff`).

Measured and not shipped (numbers in `locality.md` 6.6):
- Lookup gathers under `SimdMode.Auto` (backlog item 1, the owner's 2026-10-26 call): still slower in several cases
  with L1's order; they stay on request (D131 stands).
- The hoist of the run's end into a local in the generated pair loops: a wash in two rounds; the 5-8 % serial
  regression on sparse maps seen once is within the job's noise in four later runs.
- The prefetch of the neighbors' clusters `PairRun.PrefetchDistance` (4) ahead behind a `CacheSizes` gate: slower
  in every case of two rounds, the table past the 260 MiB last-level cache (16M rows, 512 MB) included; built in a
  scratch worktree only, never on the branch.
- The nearest search through a flat grid of clusters in rings (the prototype of 6.2): 1.4-1.5x the box tree on the
  spread map, 1.1-1.2x slower packed; the tree stays, and the nearest form is the pair method anyway.

Migration (the docs pass; pre-1.0 renames, no `[Obsolete]` aliases): `RowBlocks` -> `RowClusters`,
`BlockPair` -> `ClusterPair`, `world.Blocks<T>()` -> `world.Clusters<T>()`, `EntitySpan.Blocks` ->
`EntitySpan.Clusters`, `RowBlocks.Pairs(reach, ...)` -> `RowClusters.Pairs(cutoff, ...)`, `RowOrder.DefaultBlockRows`
-> `DefaultClusterSize` (and the internal `OrderRows(..., blockRows)` -> `clusterSize`); the hidden `PairRun` members the generator calls (window -> cluster,
reach -> cutoff) need no user change. The migration guide's section of the coming version, en + zh, and a changelog
"needs code changes" entry linking it. `[GaussSeidel]` (formerly proposed as `[RedBlack]`) is the name to use in
these notes and in any later page; nothing ships under it yet.

Docs pass (guide/pairs.mdx + zh, a new page, the section listed under feat-locality-pairs, extended):
- Writes of the neighbor: `[Neighbor] ref` for a pickup, the order (tables' rows), what EECS105 refuses and why, the
  stamps of the written neighbors; no Parallel with it.
- Parallel pair methods: when they pay (the parallel pass 1.7-2.6x), bit for bit the serial pass, no `[Neighbor]
  ref`, no `Mut<T>`.
- Results of a pair pass: `ref Reduce<T>` and `[Accumulate]` totals in a pair method; parallel results are combined in
  chunk order, so an associative reduction gives the serial result; a float sum in parallel depends on the chunking
  (as in other passes: FloatMode / ChunkRows, D125).
- `Mut<T>` of the row in a pair method: only the rows written are stamped (against `ref`, which stamps every row the
  pass runs for); not in parallel.
- The vector loop stays one pair at a time with a `[Neighbor] ref`, the neighbor's `Entity`, `Reduce<T>` or `Mut<T>`
  (EECS055's reasons).
- Lists of neighbors: none to write; what the pass picks and why (ranges for the vector loop, lists where one pair at
  a time runs on sparse maps), no setting.
- analyzer.mdx + zh: EECS105's new cases (neighbor read and written, taken twice, Parallel with `[Neighbor] ref` or
  `Mut<T>`), EECS107 Warning with its fix (the two searches it rewrites) or Info, EECS025 on a `[Neighbor] ref` only
  read.
- api.mdx: no new public user-facing name (the new members are on EditorBrowsable(Never) types the generator calls;
  ApiDocs skips them).
- (merged: "Sweep 2026-11-07", item S6) The public skill: a neighbor search is a pair method; writes of the neighbor, results and `Mut<T>` in it.
- VoxelServer `Pickup` (L4, finish phase): now buildable as a pair method writing `[Neighbor] ref` the item, the
  inventory as `Mut<DynamicBuffer<ItemStack>>` (NeighborTests.AMutOfTheRowStampsOnlyTheRowsItWrites is that shape).

Decision record drafts (numbered at merge, after D139 / D140):
- **Pair methods write their neighbor one pair at a time.** Decision: `[Neighbor] ref T` runs the pairs in the order
  of the tables' rows, never in lanes or chunks, and EECS105 refuses what would make a row's view depend on that
  order. Why: a pickup has to decide who takes an item; the rows' order is the only order both forms share.
  Considered: an Emit<T> record resolved by a second pass (more code for users, a frame of latency), lanes with
  conflict detection (CUDA atomics: no ordering, nothing bit for bit).
- **Parallel pair passes split the rows, not the pairs.** Decision: chunks of whole 64-row words of clusters, every
  chunk reading all neighbors, each row written by its own chunk only; stamps after the chunks. Why: bit for bit the
  serial pass with no atomics, no write conflicts. Considered: Newton's third law (half the pairs, a write to j:
  conflicts and a different summation order), a chunk per pair of tables (too few chunks). Numbers: 92e71e9.
- **Lists of neighbors are picked by their cost per pass.** Decision: ranges by default where the vector loop runs;
  each row's list (Verlet) where one pair at a time runs and the list's entries cost less than the ranges'
  candidates, estimated on 64 sampled clusters every 16th draw. Why: the 8-lane loop tests a cluster's neighbors in
  one step, so lists (which hold rows, not clusters) never pay there; one pair at a time tests every candidate, so
  lists pay on sparse maps. Numbers: `locality.md` 6.6. Considered: lists always (3-5x slower than the 8-lane loop),
  every cluster counted at every draw (27 % of the pass at 100k), a setting for users (the pass knows its costs).
- **Results of a parallel pair pass are combined in chunk order.** Decision: each chunk runs a copy of the job made
  when the pass began and the copies are combined in chunk order after each pair of tables. Why: the same rule as
  other passes' reductions (D125): the result depends on the code and the layout, never on the thread count.
- **The pair pass does not prefetch the neighbors' clusters.** Decision: no prefetch of the clusters ahead, on any
  gate. Why: the neighbors' clusters of a row cluster are the clusters next to it in the sorted table, which the
  hardware prefetchers already stream; software prefetches only add instructions. Numbers (PairPrefetchBenchmark, ms,
  rounds 1 / 2, Off against On): 1M crowd 105 / 96.5 against 125 / 122, 4M crowd 406 / 393 against 480 / 490, 16M
  crowd (past the last-level cache) 1,620 against 1,947 (round 2), sparse alike. Considered: the L2 gate, the last-level
  gate, another distance (each case slower at the distance tried; the gap does not shrink with size).
- **Lookup gathers stay on request under `SimdMode.Auto`** (D131 measured again, with L1's ordered rows). Numbers
  (LookupGatherBenchmark, one round, the vector loop's time over the rows', 1k / 100k / 1M rows, three bodies): one
  table 0.48-0.85, four tables 0.48-0.88, 64 tables 0.93-1.53 (1.19-1.53 at 1M), 1,000 tables 0.90-1.43 (1.31-1.43 at
  1M), dead targets 0.61-1.24 (slower at 1k), presence bits 0.89-1.32 (1.26-1.32 at 1M); LookupOrder's unordered 1M
  gather 1.49x slower than per row, the ordered one 1.9x faster. A case slower, so the owner's condition (no case slower) is not met.

Names for the owner (new public members, all on EditorBrowsable(Never) types the generator calls): `PairRun.First`,
`End`, `StampOther`, `Listed`, `Near`, `MutRows`; `IPairJob.Stamp`, `Width`, `Merges`, `Merge<TSelf>`;
`World.ForPairsParallel`; EECS107's fix title "Make it a pair method".

(checked line by line 2026-12-25: 11 written, 2 added [pairs, analyzer], 1 obsolete, 12 internal)

## feat-prefetch-all: every chase the generated code can prefetch, SVE's prefetch on ARM64, the core's id lists

Numbers: `borrowed-ideas.md` 5, item 1, "feat-prefetch-all" (BenchmarkDotNet default job, base 63771f4 against the
branch as frozen snapshots, two rounds; this machine's last-level cache is 260 MiB, so only the 16M worlds are past
it; all 0 B).

Decision record drafts (en + zh, the next free D numbers at merge: D139 onward if D137 / D138 keep theirs):
- **Every chase is prefetched past the last-level cache** (extends the feat-prefetch-gate record). The twin job of a
  method's row form now also covers: index probes at a key of an `in` component (`lookup.TryFind(x.F, ...)`,
  `Find`, `Count`; the index's slot, or the hash's bucket 16 rows ahead and its entry 8 ahead, a relation key's slot
  then its list), reads at the ids of an `in` buffer's elements (`foreach (var link in links) lookup[link.Target]`,
  the indexer: each element's record 16 ahead, its row 8 ahead), parallel row methods (the twin is a batch job per
  chunk through `ForEachBatchParallel`, which cuts the same chunks as `ForEachParallel`; methods with `Maybe` /
  `Mut` keep the per-row form, unprefetched), walks two methods share (fusion within a system and the pair of two
  systems: a twin walk of the members' twins, picked before the size check) and lambda passes (the interceptor picks
  the twin as a method's pass does). The gate of a probe is the index's own memory (slots, buckets, entries, lists)
  past the cache (`LookupExtensions.Probes`), read once per pass with the dictionary's arrays. Numbers at 16M (base
  / head): probes FindLogin 979 / 700 and 1020 / 688 ms (1.40x, 1.48x), the lambda 960 / 705 and 988 / 719 ms (1.36x, 1.37x), the parallel probe 287 / 206 and 287 / 215 ms (1.39x, 1.33x), a shared key's
  Count 592 / 570 and 665 / 561 ms (1.04x, 1.19x); buffer chases 2090 / 1460 ms and 2095 / 1443 ms (1.43x, 1.45x); a fused walk 1071 / 606 and
  1041 / 594 ms (1.77x, 1.75x); a parallel chase 285 / 174 and 260 / 174 ms (1.64x, 1.49x). In the cache (1k, 1M:
  gate off) equal within the run-to-run spread (head Auto against head Off at 1M: within 1-7 %, the same code).
  Considered: a third probe stage for a key many entities share (its list of ids: finding its head is a second
  lookup per row, 2.4x slower at 16M, dropped); the parallel per-row form prefetching (ForEachParallel hands one row
  per call: no rows ahead to read); a twin per fused method run inside today's walk (a walk interleaves methods per
  row or per block of 256: the twin walk is one job, so prefetches stay a fixed distance ahead).
- **ARM64: SVE's prefetch** (`Prefetching.Line`): `Sve.Prefetch8Bit` with a one-element predicate
  (`CreateTrueMaskByte(VectorCount1)`) where `Sve.IsSupported` (Graviton 3/4, Azure Cobalt 100, Neoverse V1/N2/V2;
  GitHub's ubuntu-24.04-arm runners). The API is `[Experimental("SYSLIB5003")]` in .NET 10: one call, behind the
  JIT-time `IsSupported`, the diagnostic suppressed there only; x86 keeps `PREFETCHT0`, other ARM64 (Apple silicon:
  SVE in streaming mode only) issues nothing and never reads the cache size. Linux ARM64 reads sysfs (the largest
  `index*/size`; glibc's sysconf has no L3 there). Tests: the CI arm64 job (PrefetchTests on SVE
  hardware, its `ThePrefetchIsTheMachines` line). NOT YET PROVEN: under qemu here the SVE run (neoverse-n2) crashed
  with SIGSEGV in the first PrefetchTests test, and the non-SVE runs could not finish (a stack overflow with SVE off on
  n2, no libssl in the aarch64 sysroot on n1, which passed the first three tests), so the arm64 job is the first real
  test of the PRFB path; record its result before this ships. Considered: a native PRFM stub (a binary per RID, a call
  per prefetch), waiting for a PRFM intrinsic (none in .NET 10).
- **ARM64 without SVE: loads issued ahead, dropped** (LookupChaseLoadAheadBenchmark, Locality/Chase.cs
  `LoadAhead`): the record of row i + k loaded (Has) into a ring, the row of row i + k / 2 touched through it, both
  consumed by row i. On this x86 machine 1.70-1.75x slower than the plain rows at 16M (1600-1643 ms against 930-984;
  prefetching 667-777) and 4-5x at 1k: a load that misses holds retirement, and the public API makes each stage a
  whole lookup. The owner's M4 (2026-10-27) settles it: slower at every size, 1.7-1.9x at 16M (783-966 ms against
  451-504), 2.3-3.0x at 1M (31-36 against 12.6-16.5 ms), 4.4-7.2x at 1k (8.9-13.6 against 1.9-2.2 us). Decision record
  in the docs pass.
- **macOS**: Apple silicon has no prefetch .NET issues, so its gates are off without a read; were one gated there,
  `hw.perflevel0.l2cachesize` (the performance cluster's L2, 16 MB on an M4) understates the cache the cores share
  (the system level cache is not exposed): a gate would open early, never late. Intel Macs read `hw.l3cachesize`.
- **The core's id lists are prefetched past the cache**: `World.DestroyEntities(ReadOnlySpan<Entity>)` prefetches the
  record 16 ids ahead when the world's records and a row line each are past the cache (the L2 since a gate per form)
  (`LookupLanes.PrefetchesIds`). DestroyAndCreate (a sixteenth of the world) at 16M 211 / 157 and 208 / 162 ms (1.34x,
  1.28x), at 1M (gate off) 3.80 / 3.86 and 3.95 / 4.04 ms; forced on at 1M 3.02 against 3.96: past the L2 since
  ("feat-prefetch-gate: a gate per form").
- **Fix: a lambda pass finding a non-unique indexed component by key threw** ("This Lookup<T> holds no index"): the
  generator looked for the key calls in a method's body only, so a lambda's `Lookup<T>` got no index built before
  the pass. `Symbols.LookupKey` now reads the lambda's body too (LambdaPassTests.ALambdaFindsByAKeyOfANonUniqueIndex).

Docs to-dos (docs pass):
- guide page of `Lookup<T>` and the index page: "past the last-level cache, a pass prefetches the targets of the
  rows ahead: ids in an `in` component or an `in` buffer's elements, keys of an `in` component (TryFind / Find /
  Count), parallel or not, fused or not, lambda passes too; nothing to write; x86 and ARM64 with SVE"; replace the
  feat-prefetch-gate to-do's list of forms that do not qualify (keyed lookups, parallel row methods, lambda passes,
  fused walks all qualify now; methods with `Maybe` / `Mut` in parallel and vector loops' probes do not); en + zh.
- relations page: links' targets read in a pass are prefetched past the cache (the buffer form); en + zh.
- parallel page and fusion page: one sentence each (the parallel twin keeps the chunks; a fused walk's twin);
  en + zh.
- introspection page: DescribeSchedule's "lookups prefetched past the last-level cache" now appears on probing,
  buffer-chasing, parallel and fused methods; en + zh.
- performance / why-fast pages: the 16M numbers through bench.json (`tools/perf/bench.sh ProbePrefetchBenchmark
  ChaseFormsPrefetchBenchmark LookupChaseGateBenchmark --sync`), a BenchTable of Auto / Off / On per form.
- ARM64 notes (performance, faq): SVE machines prefetch, Apple silicon does not (loads ahead pending the M4).
- public skill: "keys and ids a pass reads other entities by belong in `in` components or `in` buffers: they are
  prefetched when the world outgrows the cache".
- changelog + README "What's new": Performance (prefetched probes, buffer chases, parallel, fused, lambda; SVE);
  Fixes (the lambda key lookup).
- `api.mdx`: nothing; the new members are hidden for generated code (`LookupExtensions.Probes`,
  `LookupExtensions.PrefetchKey`: names for the owner to approve).

(checked line by line 2026-12-25: 5 written, 1 added [changelog], 0 obsolete, 9 internal)

## feat-generator-gaps (G0, G4, G5, G6; G7 not built)

Pages to write in the docs pass (en + zh each; zh terms: 块 = a parallel chunk only, never 区块):

- **guide/performance/threading#reductions (Reduce<T>)**: a section "A total across passes: `[Accumulate]`". When: a singleton every pass adds
  to (kills this round, bytes sent). Form: `[Accumulate, Sum] public partial struct Stats : ISingletonComponent { long
  Kills; long Hits; [Max] int Longest; }` and `ref Reduce<Stats>`; the struct-level `[Sum]` for the fields without an
  attribute. Order: the world's value first, then the pass (a non-commutative `Combine` keeps run order). Costs:
  AccumulateBenchmark (100k rows: hand-written `ref Singleton` scalar 232.6 us, `[Accumulate]` 8.3 us, parallel 6.6 us,
  0 B). Pitfall: without `[Accumulate]` the pass replaces the value. EECS086's total case (Info until the singleton
  reduces, then a Warning whose fix takes it as `Reduce<T>` and declares `[Accumulate]`).
- **guide/performance/threading#emit (Emit<T>)**: a section "Handling the records: `[Drain]`". Form: `[Drain] static void
  Send(in EntityUpdate u, ref Stats s, Lookup<Viewers> v, World w)`; runs in declaration order inside the system,
  an entry point `Owner.Method(world, values...)` outside; records in emitted order, then cleared; a pass that throws
  clears nothing; an `Emit<T>` of the same record type is refused (EECS108). Costs: DrainBenchmark (both tally into
  a singleton: 100k records 284.1 us by hand, 278.9 us generated; 1k 2.44 / 2.52 us; 0 B). EECS109 (Info) and its fix
  (a system's OnUpdate that is only the walk becomes the method).
- **guide/performance/vector-loops**: enums are lanes (their integer's: compare, convert, set to a constant), and a bool
  component of one field (one byte per row, read as a mask, written as 0 or 1); a bool among several fields keeps the
  method scalar with the reason "is a bool among N fields: a vector loop takes a bool in a component of its own".
  Costs: FlagLanesBenchmark, 100k rows, SimdMode.Off twin against the loop: enum 120.6 -> 3.07 us, bool written
  110.2 -> 3.08 us, bool read 80.6 -> 2.93 us.
- **guide/data/dynamic-buffers**: `world.ReserveBuffers(prefab, count)` next to `FillPool`: a list per instance and member
  holding the buffer; lists of `MaxPooledLength` elements (set it first), process-wide, not cumulative across prefabs
  sharing a type; when not to (a buffer that stays short: count x MaxPooledLength of memory).
- **guide/help/analyzer**: EECS108 (Error) and EECS109 (Info, fix) entries; EECS086's total case; EECS055's new bool reason.
- **api.mdx**: done on the branch (rows for `[Accumulate]`, `[Drain]`, `ReserveBuffers`, the record pass).
- **migration / changelog / README "What's new"**: New: `[Accumulate]`, struct-level `[Sum]`..`[Any]`,
  `[Drain]`, `World.ReserveBuffers`, enum and bool lanes. No breaking change (EECS055's message for a component
  with a bool among several fields changed).

- [x] (W7: page) **BattleServer.cs (example.mdx)**: EECS086's total case reports Shoot, SendFire and SendFireOut (they add to the
  `Battle` singleton row by row). Move `Battle`'s counters to `[Accumulate, Sum]` taken as `ref Reduce<Battle>` (Tick
  stays assigned by its own system), update the page's walkthrough, then drop the EECS086 exception in
  GeneratorBenchmark.Analyzed. Not done on this branch (BattleServer.cs was out of its scope).

What each form replaces in the samples (VoxelServer rewrite, `voxel-rewrite.md` section 3; samples were not edited here):

- G5: the four systems that reset nothing and add to a singleton row by row (`ref Totals t` then `t.X += ...`): each
  becomes `ref Reduce<Totals>` plus `[Accumulate]` on the singleton (gets a vector loop, may run parallel).
- G6: the three get / loop / clear blocks over `Emitted<T>` (VoxelServer SendPackets and two more): each becomes one
  `[Drain]` method holding the loop's body (about 4 lines each).
- G0: methods scalar only for an enum or a single-bool component now vectorize; Play (Body.OnGround), Expose and Out
  (Exposure.Sunlit) stay scalar until those bools get components of their own (the new reason says so).
- G4: Program.cs `DynamicBuffer<Block / Fluid / Surface / ItemStack>.FillPool(...)` become
  `world.ReserveBuffers(prefabs.Chunk, capacity.Chunks)` and `world.ReserveBuffers(prefabs.Player, capacity.Players)`;
  NextFluid keeps its own FillPool (Flowing, fewer than chunks), and the MaxPooledLength lines stay (process-wide).

Decision-record drafts (for decisions.mdx + .zh.mdx):

- **[Accumulate]: a total is a reduction combined into the world's value.** Why: the hand-written total is a
  `ref Singleton` every row writes, so the pass is scalar and on one thread; as a reduction it gets a vector loop and
  chunks, and one Combine more per pass. Considered: a new parameter type (`Total<T>`), a second interface; rejected:
  the reduction already is the right form, only its end differs. Numbers: AccumulateBenchmark above.
- **[Drain]: the records' walk is generated, one thread, the job copied to a local.** Why: get / loop / clear is
  written once per record type; the job's refs reloaded per record cost 2x (first measurement: 286 vs 124 us when the
  job was walked through its ref), a local copy keeps them in registers (equal). Considered: a parallel record pass
  (order matters to most consumers: dropped), records as entities (structural cost per record: dropped).
- **Enum and bool lanes.** An enum is its integer (enumeration conversions are the integer's); a bool component of one
  field is a byte column read as a mask (`GreaterThan(bytes, 0)`) and written as `-mask` (0 or 1), which is what C#
  stores. A bool among several fields would need a shuffle of 1-byte lanes, which the narrow loops do not have.
- **ReserveBuffers is a call of its own, not part of Reserve(prefab).** Filling lists of MaxPooledLength elements for
  every instance can cost count x 4 KB per buffer type by default; Reserve stays cheap and the caller opts in.
- **G7 not built** (owner-review): a keyed read needs both lookups anyway.

(checked line by line 2026-12-25: 4 written, 4 added [vector-loops, changelog, decisions], 0 obsolete, 8 internal)

## feat-microarch (M0-M3, `docs/plans/designs/microarch.md` section 5)

What shipped (code): two accumulator sets for floating-point reductions in the loop over whole vectors
(`SystemGenerator.Paired`, `Kernel.Code.Chains`); the loops'
tables initialized by a module initializer (`Interleaved.InitializeTables`, internal) so a runner compiled at Tier1
before its table had holes reads them as constants. Tools: `tools/perf/loopbound.sh` (llvm-mca over the Tier1 loops). No new public name.

Decision drafts (numbers in microarch.md, "Numbers"):
- **Floating-point reductions run two vectors per iteration into two sets of accumulators.** Why: a float `+`, `Min`
  or `Max` is a 3-4 cycle chain per vector, the only chain M0 found in the generated loops; two sets halve it
  (llvm-mca, BDN). Considered: four sets (no better than two by the model: the loop becomes port bound), integer
  reductions (a 1-cycle chain under a port bound of 1.5+: nothing to win), unrolling every loop (under 10 % by the
  model, the body twice against the 32 locals). Exactness: Min / Max exact in any order; a float sum only under
  FloatMode.Fast, whose order is the code's shape, never the thread count (D68, D125).
- **The tables of the vector loops are initialized when EasyEcs loads.** Why: Tier1 code is compiled once; a runner
  whose first calls ran no masked word was compiled before its tables' class was initialized and called the
  class-initialization helper per vector forever after (LateHoles numbers). Considered: vectors of literals (the AOT
  attempt reverted for the M4's numbers, backlog), reading the table into a local before the loop (more locals,
  still one helper call per run). Native AOT unchanged (its own item).
- **Dropped:** the masked skip on the word's bits (fewer uops by llvm-mca, BattleServer 1.09-1.10x slower),
  unrolling loops without a chain, hoisting the broadcast reloads, branchless scalar rows (the JIT keeps
  a branch where PGO sees it biased; the generator does not rewrite users' statements), streaming stores and the
  prefetcher-stream split (see microarch.md for the evidence of each).

Docs pass:
- performance / why-fast pages: "a floating-point reduction keeps two chains in flight" next to the reductions'
  lanes; the LateHoles and Spread / Energy numbers through bench.json (`tools/perf/bench.sh KernelBenchmark
  LateHolesBenchmark --sync`).
- reductions guide page (`Reduce<T>`): FloatMode.Fast's sum order now also depends on whether a run has two whole
  vectors (still fixed by the code and the table's layout, never the thread count); Min / Max unchanged and exact;
  en + zh.
- `audit-vector-loops` skill: `tools/perf/loopbound.sh` as the way to read a loop's bound
  (the coordinator edits skills).

(checked line by line 2026-12-25: 1 written, 0 added, 0 obsolete, 5 internal)

## Decided by the owner (2026-10-27): decision records for the docs pass

- Declined generator gaps of the VoxelServer plan (owner agreed): G3 (`[Prefab]` with buffer and absent fields: adds
  lines in VoxelServer), G7 (a keyed read of the found entity: the index and the value live on two components, two
  lookups either way, no line saved), G11 (a helper for the steady-state allocation check: one sample's test
  plumbing). The rule they were judged by: a gap is built when it saves users lines or thought (`audit-generator`).
- G10 and gated streaming stores are code items (backlog "Next" 9, 10); EECS086 / EECS109 / EECS055's bool reason
  become Warnings with the VoxelServer rewrite. Corrected 2026-11-07: today EECS086's reducing case is already a
  Warning, its non-reducing total case is Info, EECS109 is Info and the bool reason inherent; all three move with
  backlog Finish 2b (analyzer lane), and the pages describe the severities the code has then.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 2 internal)

## Vocabulary renames (owner-approved naming popups, 2026-10-27; code applied)

Each needs a migration entry (old -> new), a changelog line, a README "What's new" line and a decision record that
names the field each term comes from (audit-naming, "The reference design's vocabulary"):
- `World.ParallelChunkRows` (released in 4.7) -> `World.MaxChunkSize` (renamed `MaxChunkRows` first; owner, 2026-11-07: `MaxChunkSize`; migration entry and a code fix on CS0117 required (merged: "Sweep 2026-11-07", item S2)), and the
  `chunkRows` parameter of `world.ParallelFor` -> `chunkSize` (OpenMP's `schedule(static, chunk_size)`).
- `TileReads` -> `TileStencil` (the cells a tile method reads: a stencil, as in stencil codes).
- `TileBoundary.Fill` -> `TileBoundary.Border`, and `Pad(from, to, fill, mask)` -> `Pad(from, to, border, mask)`
  (a Dirichlet boundary; Clamp and Mirror unchanged).
- `Lanes.Bits` -> `Lanes.Ballot` (CUDA's `__ballot_sync`: the lane mask as bits).
- Hidden, no migration: `Lookup<T>.Prefetches` -> `PrefetchesPastLastLevel` (beside `PrefetchesPastL2`).
- zh: Slice is 分帧 everywhere (was 分片, which reads as sharding); glossary row in `tools/docs/ApiDocs/zh/README.md`.
- Still to come: block -> cluster and `Pairs(reach)` -> `Pairs(cutoff)` (feat-pairs-2), `[RedBlack]` ->
  `[GaussSeidel]` (feat-zombie-field), `Pad()` -> `ExchangeHalo()` with backlog item 12a.

(checked line by line 2026-12-25: 2 written, 0 added, 3 obsolete, 2 internal)

## Terminology audit (2026-10-27, read-only agent): docs-pass items
- (merged: "Sweep 2026-11-07", item S5) Glossary: add each term's source field (vector loop: Burst/ISPC; struct job: Unity IJob*; batch method: IJobChunk;
  `Mut<T>`/`SetIfChanged`: Bevy `Mut`/`set_if_neq`; change tick: Bevy; tracked: Unity change versions; optional:
  Bevy `Option<&T>`/Flecs `?`; tombstone: databases/LSM, and say compaction once; stage: Bevy sync points; access set:
  Bevy `Access`; prefab: Unity/Flecs; dynamic buffer/cleanup/disabled: Unity; relation/ChildOf: Flecs; group: Flecs
  `group_by`; slice: time slicing). New entries: stencil, lanes/ballot, fusion, pair search (cutoff, neighbor list),
  ordered tables and clusters (Morton, bounding box, margin), `[Accumulate]`, `IDirectMapped`.
- zh pages: 截断距离 -> 截断半径 (7 uses) after feat-pairs-2 merges (the glossary row says 截断半径).
- EECS093 title/message: "...that are not fused into one walk" (the setting is `FusionMode`).
- `OrderBy.Margin` doc comment: "half of LAMMPS's skin" (both boxes widen by it); keep the name.

(checked line by line 2026-12-25: 2 written, 1 added [cheat-sheet, reference, api], 0 obsolete, 1 internal)

## Owner answers 2026-10-27 (terminology popup)
- `[ForEach(ChunkRows)]` / `chunkRows:` -> `ChunkSize` / `chunkSize` (applied). Corrected 2026-11-07: never released
  (v4.7.0 had no `ChunkRows` on `[ForEach]`), so no migration entry; the code fix `RenamedArguments` is deleted (owner,
  2026-11-07); changelog and README name `ChunkSize` only; decision record (OpenMP's chunk size) with the
  reference-design renames, alongside `MaxChunkSize` (merged: "Sweep 2026-11-07", item S2).
- `IDirectIndexed<TKey>` -> `IDirectMapped<TKey>` (a direct-mapped cache: collisions fall back to the hash).
- `FloatMode.Exact` stays; its doc comment says "Burst's Strict + Deterministic".
- `Lanes.RowNumbers` -> `Lanes.Selection`, documented as the selection vector of DuckDB / Vectorwise.
- grids page: the shader/texture analogy stays in prose, names (headings, seoTitle, `Tile.Texels()`) take the HPC
  terms (stencil, tile, halo).
- fix-ci merged with Restore 66.6 -> 84.4 us, Rollback 141 -> 177 us (correctness: 0 B steady state); the owner
  wants that cost won back later: backlog item.

(checked line by line 2026-12-25: 3 written, 0 added, 1 obsolete, 2 internal)

## fix-ci merged (ae9d525): docs-pass leftovers from its report
- decisions.mdx still shows the hook attributes; changelog still says `[IndexKey]`; some prose keeps the old WithAny
  and GroupBy forms; EECS090 has no docs entry; copy-on-write snapshots have no decision record; snapshots.mdx still
  says Capture copies buffer elements.
- EECS055 gives circular "fixable" advice for a 2-field Emit record and a conditional Remove of an `in` component
  (Info rather than Warning? owner); EECS033 suggests members a fence compiled alone does not get.
- grids: headings and seoTitle now say stencil / ghost cells (owner: the shader analogy stays in prose). The internal
  `TileMemory.Texels()` and its `texels` locals become the halo-padded buffer's name with backlog item 12a, which
  rewrites that code (`Pad()` -> `ExchangeHalo()`); renaming them now would only conflict with 12a and the zombie field.
- systems.mdx/.zh link EECS103 to D134 until the analyzer page has its EECS103 entry (then link #eecs103 again).

(checked line by line 2026-12-25: 1 written, 1 added [systems], 0 obsolete, 2 internal)

## feat-zombie-field (backlog item 8: VoxelServer zombies follow a distance field)

What shipped: `samples/VoxelServer` Components/Scent.cs (Ground, Footing, Scent, Trail, Hunt, ScentStep, Spreading,
Red / Black, Footprint) and Systems/Scent/ (FootingSystem, ScentWakeSystem + FootprintSystem, HuntSystem,
ScentStepSystem<TColor>, ScentSettleSystem<TColor>); ZombieChaseSystem reads one Trail byte;
tests/EasyEcs.UnitTest/VoxelServerTests.cs. No src/ change.

- [x] (W6) **CI: docs/content/samples/voxel-server.mdx and .zh.mdx `## Output [#output]` blocks** must take the README's new
  expected output (check-sample.sh compares them; it fails on this branch until the docs pass, since docs pages were
  out of this branch's scope).
- [x] (W6) voxel-server.mdx + zh, "Zombies and death" (or a new section "The scent [#scent]" after Water): the distance field
  as a tile shader beside the water's, what it teaches that the water does not:
  - a 2D tile on the entity of a 3D one: `Ground` (16 x 16 x 1, the same key as `Chunk`, `IDirectIndexed`) because a
    tile's buffer holds Width * Depth * Height cells, so a height map cannot be a tile of the 3D chunk;
  - a field that is only read settled: the step settles its own tile in place (Gauss-Seidel rows, the row scanned east
    and west in doublings of 1, 2, 4, 8 columns gated by the walkable runs) until a sweep changes nothing, then sleeps
    through ChangedEdges like the water;
  - red / black chunks (checkerboard by parity, a presence bit each, all chunks in one table): a generic system per
    color (`ScentStepSystem<Red>`, `<Black>`), the color as an `in TColor` parameter because an attribute cannot name a
    type parameter (CS8968); the black half steps from the red half's new edges, the front crosses two chunks an update;
  - step + commit (NextScent, copied by the settle) like the water. The in-place form (no NextScent, the step writes
    Scent behind an EECS059 suppression: the checkerboard keeps every read off the rows the pass writes) gave the
    same output and the same time, but allocated in 2 of 4 rounds at 2,000 players (312 B, 672 B per 100 ticks), so
    it was dropped until `[ForEach, GaussSeidel]` ships it (numbers below);
  - cold start: the chunk's own columns from nothing each step, not its last field (a stale peak counts to infinity:
    7.5 sweeps a step against 2.7, with a long tail to the cap);
  - seeds from an index (`Footprint`, `[LookupKey] ChunkPos`): the players of a chunk without walking InChunk;
  - Trail, a flow field: the step writes the side each column's zombie walks toward, so the chase reads one byte, not five
    columns and their footing (still a chunk lookup per zombie: the chase costs about twice the straight one);
  - sleeping by day (`Hunt`), waking on a footing change, a player crossing a column, or a neighbor's changed edge;
  - Minecraft framing: a mob path steps up one block, drops at most 3 (MaxDrop), never enters water; the field reaches
    as far as the zombies' Vision (35 steps, in walking steps: a diamond, not a circle);
  - the pools: the field's buffers sized on the owner thread at generation, FillPool twice the chunks (helpers park lists
    of their own; a snapshot restore shares every buffer until written, so the steady check's replay writes them all).
- grids.mdx + zh: three patterns the page lacks: (1) a field read only when settled, settled inside the tile per step
  (a loop over the padded texture, copied to a stackalloc buffer first since `PaddedTile` is read-only); (2) red-black
  tiles by hand today (generic system per color, tag parameter), pointing to `[ForEach, GaussSeidel]` once it ships;
  (3) a 2D tile beside a 3D one on the same entity (its own key component). Also: `Footing`-style precomputed masks
  (the rule once per step, not per sweep), and `ChangedEdges` before writing the buffer to skip unchanged writes.
- performance pages: none (the sample's TickBenchmark is not on the site).
- decisions.mdx + zh (sample-level, a short record or a line in the VoxelServer record): in-place red-black over
  Jacobi step + commit for a settled field (equal time, one buffer and one copy fewer); cold start over warm start;
  Trail over the gradient; ScentEvery 4 kept (8 measured no faster).

Numbers (TickBenchmark, 100 ticks from tick 900, the second night; Xeon VM shared with other agents' benchmarks,
load average 2.8 to 22 at a class's start, StdDev 10-40 %: only differences past about 15 % are real). Mean of the
rounds, ms per 100 ticks, every row 0 B unless said:

| Form | rounds | 50 players | 2,000 players |
|---|---|---|---|
| before (straight chase) | 5 | 44.4 (34.4-57.1) | 110.3 (105.4-116.0) |
| step + commit (shipped) | 4 | 58.7 (56.3-63.2) | 132.2 (119.9-142.8) |
| in place, red-black tiles | 3 | 55.6 (47.1-62.1) | 125.9 (116.6-136.3), 672 B in one round |
| in place, ScentEvery 8 | 2 | 58.7 (54.0-63.4) | 126.0 (120.4-131.5) |

The field costs about 0.13 ms a tick at 50 players and 0.2 ms at 2,000 (of the 50 ms budget). Part of it may be the game
changing rather than the field's systems: zombies hunt within 35 walking steps (a diamond) instead of 35 blocks (a
circle) and hit less (334 hits against 459 at 50 players), so the worlds compared differ. Systems measured in the sample
(MeasureSystems, 2,000 players): the two steps 0.6 ms on average; the chase 0.9 ms against 0.47 ms straight (a
chunk lookup per zombie).

(checked line by line 2026-12-25: 10 written, 0 added, 1 obsolete, 2 internal)

## VoxelServer plan: decisions for the docs pass (owner, 2026-10-27)

- decisions.mdx + .zh.mdx: "Not added: a bundle of lookups as one parameter" (GA5: saves about 5 lines in
  VoxelServer's `Nearby`, a fifth parameter form to learn) and "Not added: box (Chebyshev) cutoffs for pair methods"
  (GA6: the only user, an AOI of chunk squares, counts viewers per chunk in O(1) through an index; a pair method would
  visit every pair within the view). Both declined by the owner.
- [x] (W6) The VoxelServer page says why its AOI counts instead of searching, and why an inventory is a buffer, not relations.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 1 internal)

## fix-kernel-foreign (8b, 8d)

- guide/help/analyzer.mdx + zh: EECS055's new reasons: a constructor of another assembly (set the fields by name: `new
  Velocity { Value = ... }` or `with`), a key probe has no vector form, "the generator failed to translate it"
  (report as a bug).
- decisions.mdx + zh, next free D: "Components of another assembly are read as in source": Roslyn does not link a
  metadata field to its auto-property, so `Symbols.Associated` maps `<Name>k__BackingField` to its property and every
  field-to-property check goes through it. A constructor of another assembly has no body and no positional mark, so a
  method calling one stays scalar with a fixable EECS055; dropped: parameters named after properties taken as
  positional (a guess: a body may compute the field), reading IL (Roslyn exposes none). Any exception translating one
  method becomes its reason, since a throwing generator loses all its output. An inlined target-typed value carries
  the callee's return type (`new T(...)`, `default(T)`); a cast binds as a conversion Kernel does not take.

(checked line by line 2026-12-25: 0 written, 1 added [vector-loops], 0 obsolete, 1 internal)

## feat-fewer-copies (12c, 12d, 8c FillPool; merged 837c956)

- Behaviour changes (migration, changelog, README "What's new"):
  - an in-sync Restore marks as written or removed only the rows it copies back, not every row (`Changed<T>`,
    `Removed<T>` see fewer rows);
  - Capture and Restore advance `ChangeTick`;
  - after a sort, a `ref` taken before it reads the old column (it already was not the moved row; say it plainly);
  - a world that calls `FillPool` holds about 64 more lists per thread for that type.
- zh ApiDocs entries to refresh: Capture, Restore, `DynamicBuffer<T>.FillPool` (their English XML docs changed).
- Snapshots page and the rollback example: Capture(into) every tick is cheap when little is written; RollbackBenchmark
  and BufferSnapshotBenchmark.RollbackSpawning on the site (new classes, bench sync).
- [x] (W6) VoxelServer page: the capacity region no longer fills the field buffers twice; check the walkthrough's prose.
- Decision records (agent's text, en + zh, in the scratchpad report `tasks/a0d6c60ebd81b8ba4.output`, also copied here):
  - **Incremental snapshots.** Capture(into) and Restore copy only what was written since the copy was last in sync:
    columns by LastWrite, 4,096-row blocks and 64-row words by their ticks, single rows when a word has at most 8
    written rows. In sync = same StorageVersion, no load in between, same rows; otherwise the table is copied whole,
    except buffer rows that still hold the same entity and were not written. Buffers get their own lists on both
    sides, so writes after a restore stay in place. Why: rollback netcode restores often and writes little. Numbers:
    Rollback with 16 writes per tick 3.2 ms -> 36 us; BufferSnapshot Restore 78 -> 1.2 us. Rejected: per-row dirty
    lists (memory per entity), lists kept shared (the fix-ci cost).
    zh: 增量快照。Capture(into) 与 Restore 只复制自上次同步以来写过的部分：按 LastWrite 选列，按 tick 选 4,096 行的区段和 64 行的字，一个字内写过的行不超过 8 行时逐行复制。同步的条件是 StorageVersion 相同、其间没有 Load、行相同；否则整表复制，但仍持有同一实体且未写过的缓冲行除外。缓冲在两侧各有自己的列表，恢复之后的写入原地进行。原因：回滚网络同步恢复频繁、写入很少。考虑后放弃：按行记录脏列表（每实体占内存）、保持列表共享（fix-ci 的代价）。
  - **Sort spares.** A re-sort gathers each column into a spare of the same type and length and swaps it in; the old
    column becomes the spare; one spare per shape per world, managed spares cleared, TrimExcess releases them. Why:
    rows move once, not twice. Numbers: Reverse 1M wide rows 77-88 -> 71-81 ms; small tables unchanged; 0 B.
    zh: 排序备用列。重排时把每列聚集到同类型、同长度的备用列再换入，旧列成为备用列；每个世界每种形状一个，托管备用列会清空，TrimExcess 释放。原因：行只移动一次而不是两次。
  - **Exact buffer pool.** FillPool(n) fills to n plus 64 lists per thread with lists of its own, and a thread set up
    later adds its 64; a thread allocates only when more than n lists are held. Taking 1 or 8 lists per lock instead
    cost the parallel churn 5x or 1.5x its time.
    zh: 精确的缓冲池。FillPool(n) 填到 n，再为每个持有自有列表的线程加 64 个，之后建立的线程补上自己的 64 个；只有持有的列表超过 n 时线程才会分配。改为每次加锁取 1 个或 8 个列表，会让并行 churn 慢 5 倍或 1.5 倍。

(checked line by line 2026-12-25: 5 written, 0 added, 0 obsolete, 6 internal)

## feat-emit-segments (12e, merged 4925b09)

- Threading page (Emit), "What it costs" / "How to use it fast": a parallel pass no longer copies records; Count,
  Clear, `[Drain]` and ParallelFor take them where they are; a span read (`foreach`, `AsReadOnlySpan`, the
  indexer), a write or `SingletonRef<Emitted<T>>` joins once (O(records)); prefer `[Drain]` / ParallelFor.
- `IForSpan` docs: one `Execute` per segment inside a chunk over segmented records.
- `api.mdx` rows: Emit join O(1) per chunk; `Emitted.Items.Count` O(1); `Clear` O(segments); first span read or write
  after a parallel pass O(records); `SingletonRef<Emitted<T>>` O(records) once.
- Behaviour notes (changelog): `Items.Capacity` can be below `Count` until joined; a `[Drain]` job removing
  records of the same `Emitted<T>` stops at the new count; the world's EmitPool lends chunks' lists until joined or cleared (at most
  64 segments per `Emitted<T>`); `BufferStore<T>` unsealed (internal).
- Glossary: segment = 分段 (added to tools/docs/ApiDocs/zh/README.md). (api, glossary: done)
- Decision record (agent's text): **Emitted<T> keeps the chunks' lists as segments.** The singleton's list
  (`EmitStore<T>`) takes each chunk's list, in chunk order, as a segment at O(1); Count, Clear, `[Drain]` and
  `World.ParallelFor` use them in place; a span read, a write, `World.SingletonRef`, capture, save and load join first,
  once. Records stay in chunk order, bit-identical at any thread count; users and the generator unchanged. Considered:
  a `Count`/`Clear` beside `Items` (users change code), a joining ref property `Items` (joins for Count/Clear too), a
  segments field on every `BufferStore<T>` (8 bytes per entity buffer). Chosen: a subclass flagged by a negative
  `Shares`; writes already branch on it, span reads gain one compare; at most 64 segments before an append joins.
  Numbers (two rounds, 0 B): EmitParallel 10k 16.3 -> 11.1 / 12.3 us, 100k 98.1 -> 50.4, 81.4 -> 52.9 us; then a
  `[Drain]` pass 10k 29.1 -> 23.0 / 24.5, 100k 241.5 -> 192.4, 232.5 -> 203.8 us; WorldSimulation, BattleServer,
  ParallelForEach, ParallelFor, Record, DynamicBuffer, StructuralLoop within noise.
  zh: **Emitted<T> 把各块的列表留作分段。** 单例的列表（`EmitStore<T>`）按块的顺序直接接收每个块的列表作为一个分段，每块 O(1)；`Count`、`Clear`、`[Drain]` 遍历和 `World.ParallelFor` 就地使用；按一个 span 读、写入、`World.SingletonRef`、快照、存档和加载先合并一次。记录仍按块的顺序，任何线程数下逐位相同；用户代码和生成器不变。考虑过：在 `Items` 旁加 `Count`/`Clear`（用户要改代码）、访问时合并的 ref 属性 `Items`（`Count`/`Clear` 也会合并）、给每个 `BufferStore<T>` 加分段字段（每个实体缓冲多 8 字节）。选定：子类加负的 `Shares` 标记；写入本来就按它分支，span 读多一次比较；最多 64 个分段，再追加就先合并。

(checked line by line 2026-12-25: 3 written, 1 added [threading], 0 obsolete, 2 internal)

## feat-ghost-rows (MultiWorld, merged)

- Samples index (`samples/README.md`, `docs/content/samples/index.mdx` + `.zh.mdx`, `docs/content/README.md`): the
  MultiWorld row mentions ghost rows and `MoveEntities` at the borders.
- (merged: "Sweep 2026-11-07", item S5) Glossary (`glossary.mdx` + `.zh.mdx`): "ghost row" (幽灵行) and "halo exchange" (光环交换) beside "Tile and halo";
  `tools/docs/ApiDocs/zh/README.md` halo row gains ghost rows = 幽灵行.
- Threading guide: a world may pass between threads through a `Barrier` post-phase action (the sample's exchange);
  `MoveEntities`' "both worlds owned by the calling thread" says the same.
- Plans: `borrowed-ideas.md` item 4 notes the MultiWorld part is done and the verdict is in owner-review.
- Run `bun run lint:seo` on the sample's pages (en seoTitle 52 chars, description 144).
- Decision depends on the owner: the `CopyEntities<TTag>(target, ids, set)` proposal (owner-review.md).

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 3 internal)

## feat-symmetric-pairs (8e, voxel-rewrite.md GA4)

What shipped: a pair method that takes a component by `ref` of the row and by `[Neighbor] ref` (PairForm.IsSymmetric)
writes both sides of each unordered pair once (Newton's third law, MD codes' half neighbor lists). No new attribute:
the form is inferred from the parameters. The neighbors are the rows (the method's filter); a table against itself
runs its pairs (a, b > a), two tables each pair once (the draw keeps the neighbor's cluster at or after the row's, a
built list keeps j > i, the Rows loop starts after the row). Each side's writes are stamped by its own table (no
StampOther). One pair at a time; with `Parallel = true` the pass runs in chunks of 256 rows (PairHalves.ChunkRows,
never chosen by the thread count) colored greedily at distance two over the clusters each chunk writes, the colors one
after another with a barrier, a color's chunks in parallel (World.ForPairHalves; the colors cached per draw of the
list, PairSchedule); a table of fewer than 4 chunks runs the serial pass. The result is the same on any number of
threads; float sums differ from the serial pass's in the last bits (another order of the pairs), integer sums are equal.

- guide page of pair methods (the one documenting `[Neighbor]`; today only api.mdx and reference/ name it) + zh:
  a section "Writing both sides": when to choose it (forces, contacts, merges: half the pairs of the full pass), what
  it runs (each unordered pair once, one pair at a time; in parallel, colored chunks), what it refuses (EECS105 below), a full example
  (repulsion: `ref Force f, [Neighbor] ref Force g`, `f.X += dx; g.X -= dx;`) and item merging (the lower EntityId
  survives: `SymmetricPairTests.Merge` / the VoxelServer form). Costs from the A/B below: against the full vector pass
  (Generated) it wins on sparse worlds and small crowds, loses about 1.2-1.3x on dense crowds of 10k-100k; against
  the per-pair full pass (GeneratedRows) it always wins (2-2.8x).
  Parallel (PairHalvesBenchmark, AVX-512, 20 ticks per op, two rounds; serial = the same method on one thread):
  4 threads: 10k crowd 542 / 596 us against 1,039 / 1,037 serial (0.52-0.58), 100k crowd 5,115 / 5,244 against
  10,784 / 10,892 (0.48), 10k sparse 124 / 153 against 217 / 183, 100k sparse 1,604 / 1,494 against 2,724 / 2,674
  (0.56-0.59). On 1 thread the colored pass costs 0-15 % over the serial one (10k sparse 1.15, crowds 1.02-1.03): the
  price of one result on any thread count, so the guide says to keep Parallel off where the world runs one thread.
  Against the parallel full pass writing its row only (Full, vector loop over every ordered pair): Full is faster on
  dense crowds (10k 296 / 339 us, 100k 3,263 / 3,503 at 4 threads), the symmetric pass on sparse worlds (Full 143-177
  and 1,696-1,769): pick the symmetric form for contacts/merges and sparse worlds, the full vector pass for dense
  force sums. 0 B per pass after warm-up (every Parallel row "-").
- guide/help/analyzer.mdx + zh:
  - EECS105's symmetric reasons: the neighbors are not the rows (filters on the neighbor side), a component by `ref`
    of one side only ("to write both sides of each pair once, take it by 'ref' of the row too"), a Mut<T>. Parallel is
    no longer refused for this form (the EECS105 description says so: "on several threads (Parallel) when it writes
    no neighbor or writes both sides of each pair (its chunks colored apart, the same result on any number of
    threads)").
  - EECS106: the compared component written on both sides (the test would read moved positions).
  - EECS107's fix: a query walk with the half skip (`if (o.Entity.Id.Index <= self.Id.Index) continue;`) writing
    both sides becomes the symmetric pair method (skip and the unused `Entity self` dropped).
  - EECS056 under SimdMode.Require: "it writes both sides of its pairs ('g', [Neighbor] ref): each unordered pair
    runs once, one at a time". EECS053 is not reported for these refs (both are written).
- api.mdx + zh: `IPairJob.Symmetric` (static virtual, generated; complexity row: half the pairs of ForPairs), the
  PairRun.Same doc (a symmetric run of a table against itself starts after the row). Chinese entry for the new XML doc
  in tools/docs/ApiDocs/zh.
- decisions.mdx + zh, next free D: "A pair method writing both sides runs each unordered pair once".
  - Inferred, no attribute: `ref` of the row plus `[Neighbor] ref` of the same component already says it; a method
    that writes the neighbor's component it reads of its row was refused before, so no method changes meaning.
  - Half lists over a sorted cluster grid (pairs a < b; a cluster's neighbor clusters at or after it), as GROMACS /
    LAMMPS `newton on`.
  - Parallel by spatial coloring (LAMMPS / GROMACS): chunks of a fixed number of rows (256; never by the thread count,
    so one result on any number of threads), colored greedily at distance two over the clusters each chunk writes
    (its own and those its ranges reach), the colors run one after another with a barrier, a color's chunks in
    parallel; chunks past 64 colors run alone. The colors are worked out once per draw of the list (PairSchedule;
    without the cache 100-190 us per pass). A table of fewer than 4 chunks runs the serial pass.
  - Not bit for bit with the serial half pass: no parallel order of float additions into a row equals the serial
    order (a "levels" order that would keep it serializes, since neighboring Morton chunks always conflict). What
    holds: the same bits at 1 and 4 threads (fixed chunks, fixed color order, a color's chunks write disjoint rows),
    integer sums equal to the half walk's, float sums within rounding of it (tests: SymmetricPairParallelTests).
  - Dropped: the boundary split with per-chunk buffers (GROMACS nbnxm / LAMMPS USER-OMP reverse communication), built
    and measured against the colors in the same benchmark (decision text below).
  - Atomics excluded by the owner (float order not deterministic).
  - Dropped: the vector loop of the symmetric form, measured in two shapes (PairsBenchmark --dev screens, AVX-512,
    10k/100k crowd and sparse): the cluster's lanes summed into the neighbor in lane order (bit for bit) ran 1.4-2.3x
    slower than the pairs one at a time (10k crowd 1,499 us against 1,059; 100k sparse 5,662 against 2,500), and the
    FloatMode.Fast tree sum into the neighbor 1.1-2.3x slower (100k sparse 4,582 against 2,442; 10k crowd 1,173
    against 977). Why: a horizontal reduction per neighbor costs more than the halved j count saves, and the half
    list's diagonal cluster needs a masked prefix per j.
- Decision text for the dropped per-chunk buffers (decisions.mdx + zh, its own D or a section of the decision above):
  "A parallel pair method writing both sides colors its chunks; per-chunk buffers were dropped". Built: every chunk
  at once, rows of its own chunk written in place, rows of other chunks (only the clusters it reaches) written into a
  buffer owned by the chunk (not the thread), zeroed at its start, added into the rows after every chunk in chunk
  order (a generated Gather), the far clusters cached per draw. It needs a method whose writes of the neighbor only add
  (`g.F += / -=`, `++ / --` as a statement, on float, double, int or long fields), so merges and other bodies would
  still need the colors. Measured (PairHalvesBenchmark, two rounds, AVX-512, 0 B both): 1 thread 1.18-1.25x the serial
  pass on crowds (10k 1,195 / 1,252 us against 982 / 1,054; 100k 13,071 / 13,713 against 10,499 / 11,621), 1.00-1.16x
  sparse, where the colors cost 1.02-1.03x on crowds; 4 threads 0-9 % ahead of the colors on crowds (10k 500 / 526
  against 542 / 596; 100k 4,673 / 5,262 against 5,115 / 5,244), behind on sparse worlds (10k 142 / 163 against
  124 / 153; 100k 1,572 / 1,574 against 1,604 / 1,494). Why not: a second form for a subset of bodies, a 20 % loss on
  one thread, a generated reduction and per-chunk memory, for a gain within the noise at 4 threads. What would change
  it: many cores (16+) where the colors' barriers idle threads (more colors than chunks per thread), measured on
  PairHalvesBenchmark with Threads 16.
- roadmap.mdx + zh: GA4 done (symmetric pair methods, serial and parallel); dropped: their vector loop and the
  per-chunk buffers (the decisions).
- changelog + README "What's new": pair methods writing both sides of each unordered pair once.
- Existing forms against base (5b8f926), BDN two rounds each, AVX-512, after the parallel form (head 9cc3362):
  PairListsBenchmark 24 cases within -9..+8 % per round with no case slower in both rounds by more than 6 % (10k crowd
  GeneratedRows Auto +5.8 / +4.3 %, Generated On +4.4 / +5.1 %; most others change sign between rounds);
  PairsBenchmark Generated / GeneratedRows / GeneratedParallel within -16..+9 %, except GeneratedParallel at 1k crowd
  (a 30 us pass): +16 / +14 % in the two rounds and +3 / +11 % in a re-check (q1, q2), against a standard deviation of
  4-5 us (13-15 %); older rounds of the same case went -7 / +8 %. The only change on that path is one more field of
  PairRun and a predictable `half` branch in the sweep, so it reads as noise: rerun PairsBenchmark --filter
  '*GeneratedParallel*' on a quiet machine before merging (verify).
  **Rerun on the owner's M4 (2026-10-28, base 685bbc2^1 vs head c327e38, two interleaved rounds, 0 B):** means of the
  two rounds base -> head: 1k crowd 25.45 -> 26.38 us (+3.6 %; the base alone went 23.26 / 27.64 between rounds),
  1k sparse 17.26 -> 16.71 (-3 %), 10k crowd 222.0 -> 225.7 (+1.7 %), 10k sparse 100.4 -> 102.1 (+1.7 %), 100k crowd
  2108 -> 2181 (+3.5 %; head round 2 2092), 100k sparse 881.5 -> 869.6 (-1.4 %). No case slower past the noise:
  the 1k crowd row was noise.
- No migration entry: a method EECS105 refused now compiles (both sides, and both sides with Parallel); nothing that
  compiled changes.
- guide/performance/threading#parallel-foreach-methods (and the new guide/pairs page): `Parallel = true` on a method writing both sides is deterministic across thread
  counts but not bit for bit with the same method on one thread's serial pass; small tables (< 4 chunks of 256 rows)
  run the serial pass.

(checked line by line 2026-12-25: 6 written, 5 added [analyzer, decisions, changelog], 0 obsolete, 10 internal)

## feat-streaming-stores (merged 1b1aa12)

- Decision record (en + zh): text in the agent's final report, kept in the scratchpad
  (`feat-streaming-stores/decision.md`); gate counts every column the pass moves, not only the written one.
- `docs/plans/designs/microarch.md`: candidate 8 from "Dropped" to "Shipped" with the numbers; `owner-review.md`: nothing (no streaming entry was left there; microarch.md fixed 2026-11-07); roadmap item; changelog + README "What's new" (Performance).
- Guide page on vector loops (en + zh): what streams and when (write-only column, no blocks, past the LLC, >= 1,024
  rows), the schedule line "write-only columns streamed past the last-level cache", pitfall: `+=` or a conditional
  write keeps plain stores.
- Public skill: writing a column whole (`x = new X(...)`) instead of `+=` lets a pass past the cache stream it.
- No api.mdx row (`StreamingStores` is EditorBrowsable Never). Not measured on ARM64: ask the owner for an M4 run of
  StreamingStoreGateBenchmark.

(checked line by line 2026-12-25: 1 written, 2 added [changelog, vector-loops], 0 obsolete, 2 internal)

## fix-flaky-alloc (decision draft, a record after D135)
- **Decision draft.** The tests' 0 B checks of code run many times warm up with `Allocations.WarmUp(step, least)`:
  `least` runs, then until the JIT has settled (no method compiled in the process during the last 40 runs and the
  last 0.5 s, `JitInfo.GetCompiledMethodCount`), before `Allocations.Of` measures. No change to the core.
- **Why.** `PrefetchingProbesBuffersWalksAndLambdasAllocateNothing` failed in the full suite (6 of 10 instrumented runs
  with AVX2 off, 1 of 2 normal), never alone. Measured per probe job inside the window: each of the four jobs of
  `ProbeAll` allocated 168 B once, in the frame where `JitInfo.GetCompiledMethodCount(currentThread: true)` grew by
  one, frames 4 to 9 after the 50 warm-up frames, while 10 to 27 methods compiled elsewhere (the tiering backlog of
  the suite's earlier tests). A compile on the thread running an old method is an on-stack replacement: with
  `DOTNET_TC_OnStackReplacement=0` no compile happened on the measuring thread and the test passed 3 of 3. In a run
  where the four compiles came at warm-up frames 48 and 49, the test passed: the fixed warm-up raced the tiering.
  `ParallelReductionsScratchAndLookupsDoNotAllocate` had OSR compiles on its measuring thread inside its window too
  (updates 53, 62, 81 of 100, in 2 of 4 instrumented runs; 0 B those times; none with OSR off); its own failure did not
  reproduce in 15 runs before the fix. Ruled out for both: a background collection (settled, D128), helper threads
  (not counted), the measuring thread's `Scratch` list (made during the warm-up in every run), a filter past bit 255
  (it would allocate on every pass).
- **Numbers.** After the fix, full Release suite, 0 failures in every run: AVX2 off 5 of 5 in a row, normal 1, AVX
  off 1, AVX-512 off 1 (3,178-3,179 tests each; the suite took 4 m 23 s to 4 m 48 s, 4 m 36 s to 5 m 5 s before).
- **Considered.** A longer fixed warm-up (the feature skill's "200 passes past OSR"): how many runs the tiering needs
  depends on the backlog the earlier tests leave, so any fixed count races it. `TieredCompilation` or
  `TC_OnStackReplacement` off for the test project: the tests would run other code than users do (no Tier0, no PGO).
  Retrying a measurement: it loosens the check.
- Docs pass: tests/AGENTS.md says it (done); the feature skill's "warm up past OSR (200 passes)" becomes
  `Allocations.WarmUp` (skill owner).

(checked line by line 2026-12-25: 0 written, 1 added [decisions], 0 obsolete, 4 internal)

## feat-tiles-pingpong (items 11, 12a, 12b, GA10, GA3, GA12, 8c) — docs to-dos

Terms (zh): tile 瓦片, halo 光环, ghost cells 幽灵格子, stencil 模板, ping-pong 乒乓缓冲, slice 分帧; Jacobi 雅可比,
Gauss-Seidel 高斯-赛德尔, red-black 红黑, multicolor 多色 (add the last four to tools/docs/ApiDocs/zh/README.md's glossary
and lint-terms if they are not there). Each explained in one plain sentence where first used (WRITING.md).

- guide/performance/grids.mdx + zh (the tile page):
  - "Stepping a tile": take the tile by ref (`ref Tile<Heat, Plate> heat`), call `ExchangeHalo()`, read rows with
    `At(row)` and write them with `Write(row)`. Jacobi (default: each pass is one time step, every cell reads the step
    before): the pass keeps a second buffer per tile, swaps it with the cells after every tile stepped (O(1) per
    tile), writes the rows the step skipped as zero, stamps only the tiles that changed. No `NextHeat` buffer, no
    commit system: replace the page's `CommitHeatSystem` example with the ref form (EECS116 reports the old one).
  - `[ForEach, GaussSeidel]`: in place, one buffer; tiles step color by color (colors from the parity of the key's
    integer fields: 2 for a Faces neighborhood, else one per field: 4 in 2D, 8 in 3D), each tile sweeps until it
    settles (`MaxSweeps`, default the tile's cell count), deterministic for any thread count. When to pick which:
    Jacobi when another system reads the field after each pass as a step in time (heat, a wave, Life); Gauss-Seidel
    for a field read only when settled (distance, flood fill, scent). EECS117 suggests it for a Min / Max relaxation.
    A torus with an odd number of tiles per axis throws (two neighbors of one color).
  - Sleeping tiles (GA12): a stepped tile that wrote nothing sleeps; the pass wakes it when a neighbor's facing edge
    changed, another system wrote its cells (`Changed<DynamicBuffer<TCell>>`), a by-value tile of the same grid or a
    tracked component it reads changed, or a tile around it left the grid. Sleeping applies only when every other
    parameter is an Entity, a Scratch, such a tile or a tracked component (else every tile steps each pass). A Jacobi
    field that moves nearly everywhere (7 of 8 tiles changed in a pass that looked) steps every tile for the next 15
    passes without comparing or waking (same result: an unchanged tile's step writes the same cells; such passes stamp
    every tile they step, so a [Changed<DynamicBuffer<TCell>>] reader sees them all). Remove the
    page's hand-written `ChangedEdges` / `Facing` wake loops from the recommended form (keep them as the manual form).
  - GA10 / GA3: an empty cell buffer is sized from the tile's shape on the pass; `MaxPooledLength` is raised to a
    tile's cells, so no `SetCount` and no `MaxPooledLength` line in user code.
  - 8c: a 2D tile over a 3D grid's key: `Tile<Heat, Columns<Chunk>>` (no second tile component and index);
    `[GaussSeidel]` replaces the generic per-color systems (`[With<TColor>]`, CS8968); EECS059 is not reported for a
    lookup of the stepped tile's own grid under `[GaussSeidel]`.
  - Remove the TODO(water overlap) and the `PaddedTile` text; `Pad()` reads `ExchangeHalo()` everywhere.
  - Costs: Jacobi O(cells) per stepped tile plus O(1) swap; zeroed rows a few vector stores; Gauss-Seidel
    O(cells x sweeps) per tile per color pass, one walk per color even when a color is empty.
- api.mdx + zh: complexity rows for `Tile<TCell, TTile>.ExchangeHalo`, `Write(row)`, `GaussSeidelAttribute`,
  `Columns<TTile>`; remove `PaddedTile`, `Pad`. Then tools/docs/ApiDocs: zh entries for the new XML docs (GaussSeidelAttribute,
  MaxSweeps, ITileColors<TKey>, TileColoring, TileSteps<...> members, Tile.ExchangeHalo / Write / Rows / At / indexer,
  Columns<TTile>, TileNeighbors.Of / KeyAt / Facing) and regenerate docs/content/reference.
- guide/help/analyzer.mdx + zh: EECS115 (Error: a step the generator cannot write: [GaussSeidel] without a ref tile, two
  ref tiles, a ref tile with [EntityMethod] / Slices > 1 / [Consume], MaxSweeps < 0, a key without integer fields; Write
  on a tile taken by value), EECS116 (Warning, end of compilation: a [ForEach] method that only copies `in
  DynamicBuffer<TNext>` into the cells a step writes into TNext; no code fix, see docs/owner-review.md), EECS117 (Info:
  a Jacobi ref tile relaxing with Min / Max). EECS003's message now also accepts a Tile parameter alone. EECS072 says
  ExchangeHalo. EECS073 compares cells and grid.
- samples/voxel-server page: unchanged output; the rewrite (not this branch) ports Water's step + `WaterCommitSystem`
  to a ref tile and Scent to `[GaussSeidel]` (EECS116 leaves Water/Commit.cs alone: it also
  writes FluidCount and a Reduce<Filled>, so it is no plain copy).
- migration.mdx + zh (next version): `tile.Pad()` -> `tile.ExchangeHalo()` (returns nothing; read through the tile:
  `tile.At(row)`, `tile[x, y, z]`, `tile.Rows()`); `PaddedTile<TCell, TTile>` removed (use the Tile itself);
  `TileNeighbors.Of<TTile, TKey>(index, entity, out around)` -> `TileNeighbors.Of<TShape, TGrid, TKey>(...)` (generated
  code only); a hand-written NextX buffer + commit -> `ref Tile` + `Write(row)`. README "What's new": stepping tiles
  (Jacobi ping-pong, [GaussSeidel]), sleeping tiles, ExchangeHalo.
- changelog: New (stepping tiles, GaussSeidel, sleeping, Columns, EECS115-117), Changes that need code changes (Pad,
  PaddedTile), Performance (the swap instead of the commit copy: numbers below).
- decisions.mdx + zh (drafts):
  - "Tiles step by ref: the generator owns the second buffer": why (the commit copied every stepped tile per tick;
    MPI's u / v swap), what was considered (a swap of two user buffers under the gate: two buffer types left to
    users; copy-on-write), the zero rows (the step's skipped rows would hold the step before last after a swap),
    numbers below.
  - "Two update forms, declared": Jacobi vs [GaussSeidel]; colors from key parity, not from the stencil's offsets read
    by the generator (a key parity is known per tile without reading the body; 2 colors suffice for a Faces stencil,
    one bit per integer field covers All / Edges); empty colors still cost a walk.
  - "Sleeping tiles, owned by the pass": the rule for what a step may read and stay asleep (Entity, Scratch, same-grid
    tiles, tracked components), the edges found while stepping (12b: LeaveJacobi compares each written row with the
    cells it replaces, RowEdges, no second pass over the tile; the last row and layer first, stopping once every face
    changed), the wakes from the neighbor ids the step's exchange found (kept per tile, no index lookup: the lookups
    in the serial Next made the ping-pong blur 1.3x slower than step + commit at 1 thread, 1.6x at 4), stamps in Next
    (a stamp from the chunk's thread writes its 64-row word's summary, a line the chunks beside share: 4 threads lost
    ~25 %), the swap as a trade of the two lists' arrays (no buffer lookup; a shared list goes whole), and the awake
    passes (sleep bookkeeping costs more than it saves when the field moves everywhere: measured in the toggles, the
    bookkeeping off was 737 us against 1,003 us at 1 thread).
  - 12a padded storage: the verdict and numbers below.
  - Changed filters built once per type (ChangedSince<T>): a filter built per pass interns its bits past 255 and
    allocates (FilterOverflow.With), found by the 0 B test after ComponentTests registered 300 types.
- Numbers (BenchmarkDotNet on the shared VM, sd 10-40 %, so differences under ~15 % are not resolved; base 5ac9b37,
  head e016a59; rerun on the reference machine with `tools/perf/bench.sh TileStencilBenchmark TileActiveBenchmark
  TileHaloBenchmark --sync` before the pages quote any):
  - TileStencil (us, 1 / 4 threads): Blur9 by value 751 -> 781 / 397 -> 373, Laplacian by value 742 -> 762 / 397 ->
    400; the ping-pong step (new) Blur9 788 / 431, Laplacian 760 / 489 against step + commit by hand ~ the by-value
    numbers (a later dev run: 779 / 421 and 707 / 409). So the ping-pong form ties the hand-written commit at 1 thread
    and is not yet faster at 4: the pages say it saves the commit system and its copy, not that it is faster.
  - TileActive (us, 1 / 4 threads): AlwaysOn 435 -> 418 / 239 -> 231, Sparse (sleeping by hand) 12.7 -> 13.1 /
    13.8 -> 15.0, PingPong (sleeping owned by the pass, new) 22.3 / 15.7: a sparse field costs the generated form
    1.7x the hand-written one at 1 thread (see docs/owner-review.md).
  - VoxelServer TickBenchmark (ms, four rounds base -> head, 0 B everywhere): 50 players 56.6 -> 64.0, 49.2 -> 59.3,
    65.3 -> 69.8, 59.3 -> 51.8; 500 85.4 -> 83.0, 85.3 -> 84.6, 86.8 -> 83.2, 86.4 -> 84.8; 2000 127.0 -> 104.5,
    122.6 -> 124.4, 140.1 -> 146.1, 139.8 -> 132.0 (no difference past the noise; the sample uses by-value tiles only).
  - 12a TileHalo (us, 1 / 4 threads): Exchange 261 / 118, Padded 253 / 161: padded storage loses 1.36x at 4 threads
    (each tile's buffer 27 % larger for a 16 x 16 tile at r = 1, the ring copy scattered over the neighbors' lines),
    within noise at 1. Dropped; decision record: "Tiles keep their cells unpadded; the halo is exchanged per step".
    12b shipped inside the Jacobi step (LeaveJacobi), so ChangedEdges stays for hand-written steps only.

(checked line by line 2026-12-25: 14 written, 3 added [settling-steps, grids, api], 1 obsolete, 6 internal)

## feat-tiles-pingpong merged (2026-10-29): what the final round added

- Tier1 fixes and their numbers, the woken walk per color with `TileWalk.Share = 4`, parallel dense swaps over
  `TileWalk.Swaps = 256` tiles with serial stamps, LoadPlane, the plane Find, nint cursor offsets: the agent's final
  report (owner-review "The generated ping-pong step against step + commit by hand" has the verdict numbers).
- Decision drafts: LoadPlane against the table of barriers; the woken walk against every tile (`TileWalk.Share`);
  parallel swaps with serial stamps (64-row word summaries are shared); `Swaps` reasoned, not measured apart.
- zh ApiDocs entries for ITileStep / StepWoken / StepWokenParallel if they are public.
- The 4-round TileStencil / TileActive / TileSettle and the 2-round TileWoken final numbers were cut off by a worker
  restart; the bench sync runs them again.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 4 internal)

## feat-stage-catch (8f)

- guide/help/analyzer.mdx + zh, EECS055: a switch expression now names itself and its fix. Over a call on a struct
  (VoxelServer's Chase: `new Nearby(...).Trail(...) switch`): "it switches over a call on struct {T} ('...'), which
  runs row by row, and a vector loop has no switch: call {T}.{M} in a [ForEach] method of its own that stores the
  result in a component, and switch over that field here with conditional expressions ('v == A ? a : v == B ? b :
  c')"; otherwise "it has a switch expression ('...'), which a vector loop has no form of: write it as conditional
  expressions". Both fixable (Warning under SimdMode.Require).
- guide/help/analyzer.mdx + zh: the generator's own failures, each reported as a bug with the stage named ("the generator
  failed to {what} (Exception: message Please report this as an EasyEcs bug)"), and what the method keeps:
  - EECS055 (and EECS097 for a lambda pass): "failed to read its reads of other entities": the plain job, no
    prefetching twin;
  - EECS106: "failed to read its cutoff test": every pair runs; EECS106 now also reports a cutoff the pass cannot
    compute once ("its cutoff is not a value the pass can read once: ..."), which the analyzer missed before;
  - EECS093: "failed to read what M reads, writes and filters": the two passes keep their own walks.
- guide/pairs (the new page, feat-locality-pairs) + zh: a partial pair method works (the attributes on the defining part, the body on
  the implementing one); it used to drop the project's generated output.
- guide/performance/threading#lookups + zh: reads through a Lookup<T> or an index of a local function's own
  parameters are not the method's chases (they used to crash the generator); only the method's own in components and
  lookups are prefetched.
- decisions.mdx + zh, next free D: "Every body stage catches its exceptions": Kernel, Chases, PairForm.ReadCutoff and
  FusionSide each turn an exception into a reason (Kernel.FailedTo) and the plain form, since one throwing stage drops
  every file of the project (CS8785, then hundreds of errors in user code); the analyzer calls the same function, so
  what the generator skips it reports.

(checked line by line 2026-12-25: 4 written, 1 added [analyzer], 2 obsolete, 1 internal)

## feat-switch-masks (8j)

- guide/performance/vector-loops (what a [ForEach] method's vector loop takes) + zh: switches and patterns are lane
  masks now. A switch expression whose arms are patterns over lanes (numbers, enums, bools, structs of them, tuples of
  them) is first match wins: each arm's mask (a `when` guard and-ed in) selects its value over the arms after it; `_`
  or any arm that matches every lane ends it; a row no arm matches goes to the method, which throws
  SwitchExpressionException as written (no silent default). A switch statement runs each section under the lanes its
  first matching label takes (a `default` section wherever it stands takes the lanes no other label took); a section
  may return. Property (`p is { X: > 0, Y: < 5 }`), positional (`v is (> 0, > 0)`: a record's Deconstruct, a
  Deconstruct that only sets out parameters from fields, the System.Numerics vectors', a tuple's elements), type and
  `var` patterns over value types; a constant NaN pattern matches NaN (`float.NaN => ...`), as C# tests it. Helpers
  with a switch expression or a switch statement (returns in its sections) are inlined. Show one example with its
  generated loop (the "generator writes" tab).
- guide/help/analyzer.mdx + zh, EECS055: 8f's two switch texts go ("write it as conditional expressions"). The reasons now:
  - "it switches over '{x}', a {T}, which no vector lane holds: a vector loop matches numbers, enums and bools of
    {sizes} bytes, structs of them and tuples of them" (and "it tests '{x}', ..." for `is`); a number of another
    size: "it switches over '{x}', a byte, not a lane type of 4 or 8 bytes";
  - "it matches a list pattern ('{p}'), which tests the elements of a list: a vector loop tests lanes, not lists";
  - "pattern '{p}' declares '{v}' as a {T}, which no vector lane holds: name the value it tests, or a field of it,
    instead";
  - "it jumps from one switch section to another ('goto case ...'): a vector loop runs each section on its own lanes"
    and "it leaves a switch section before its end ('break;')" (cold branches in a method that does not change
    structure; the reason in one that does);
  - "its switch expression ('...') gives a value twice as wide as the lanes: assign it to a local of its own first"
    (lanes of two sizes);
  - over a call on a struct the loop cannot inline (VoxelServer's Chase): "it switches over a call on struct {T}
    ('...'), which runs row by row: call {T}.{M} in a [ForEach] method of its own that stores the result in a
    component, and switch over that field here" (fixable: Warning under SimdMode.Require); where the call gives a
    number of another lane size, "... stores the result in a component field of 4 or 8 bytes (not a byte) ..."
    (VoxelServer's Chase says this now; its other blockers are listed in the 8j report and backlog item 8j).
  - EECS055 inliner reasons: "which has a switch" is gone; "which jumps from one switch section to another (goto
    case)" is new.
- performance page / KernelBenchmark table + zh: the Grade rows (GradeScalar, GradeGenerated) once synced.
- decisions.mdx + zh, next free D: the record drafted in the 8j report ("Switches and patterns are lane masks").
- changelog (coming version, ### Performance or ### New) + zh: the line from the 8j report.
- skills/easyecs/SKILL.md (public skill): has no switch advice today; if the docs pass lists what vectorizes, add
  "switches and patterns over lanes vectorize; list patterns and switches over strings or classes do not".

(checked line by line 2026-12-25: 2 written, 2 added [vector-loops, skill], 0 obsolete, 9 internal)

## feat-foreign-bodies (8g)

- guide/performance/vector-loops + zh, "Calls": a helper of another assembly is inlined like one of the
  project's when that assembly was built with EasyEcs's generator (a contracts project referencing EasyEcs is): its
  public static methods, extension methods, struct methods and property accessors with a body, small and without a
  loop, throw, switch or lambda (the same syntax limits as a helper of the project). Fields and static helpers the
  assembly hides are reached anyway (private fields of a component are lanes like any other; a static readonly field
  of an internal type is read once per run through an `[UnsafeAccessor]` extern of the job). An assembly built
  without the generator (or with an older EasyEcs) keeps "which is defined in another assembly".
- guide/performance/vector-loops + zh, "Struct values": `new Position(x, y)` of a component of another assembly vectorizes when
  that assembly recorded the constructor: a positional record struct, or a constructor whose body only assigns its
  parameters to fields (`=> _x = x;` too, now also in the project itself). Reasons that remain, now named after the
  record: "its constructor does more than set fields from its parameters ('...')", "the parameter 'X' of T's
  constructor sets no positional property" (a positional property redeclared), "T's constructor also gives 'F' its
  initial value ('...')" (a field or property initializer: new in the project too, which used to ignore it and gave
  the initializer's field the default value in the vector loop).
- guide/help/analyzer.mdx + zh, EECS055: the reasons a recorded helper carries ("it calls Physics.Steps, which has a
  loop"; "it calls T.M, which other assemblies cannot reach" for an internal type it names; "whose recorded body does
  not bind in this assembly"), and that the fixable "declared in another assembly ... set them by name instead" is
  now only for assemblies built without the generator.
- [x] (W6) samples/HotReload README + page: Move writes `position = new Position(...)` again (restored after 5fa54c1), with a
  line saying the contracts assembly's generator records the constructor.
- architecture.mdx + zh (generator section): Recorder (declaring side, source output, one file per source file, read
  once per syntax tree: a syntax provider's transform reruns for every file on every keystroke otherwise) and
  Recorded (reading side, cached per referenced assembly symbol); only members taking and returning values are
  recorded; the attributes are `EditorBrowsable(Never)` API of EasyEcs.Core (`ConstructorFieldsAttribute`,
  `InlineBodyAttribute`), written only by the generator. EasyEcs.Core records nothing of its own API.
- guide/performance/vector-loops + zh, "Calls": a helper of another assembly taking or returning a class (string, World, an
  array) is not recorded; in an IDE, a record follows the edits of its own file (another file's change to what it
  names shows once that file is edited again; a build always reads every file).
- decisions.mdx + zh: the decision record of this branch (draft in the 8g report).
- changelog (coming version, New): "A [ForEach] method calling a constructor or a small helper of another assembly
  gets its vector loop when that assembly was built with EasyEcs: the generator records constructors' fields and
  helpers' bodies as hidden assembly attributes, and reaches the fields they hide through [UnsafeAccessor]."

(checked line by line 2026-12-25: 6 written, 1 added [vector-loops], 0 obsolete, 0 internal)

## feat-tile-reads: tile loads checked once per loop (nothing user-visible in the API)

- grids guide (en + zh): a column loop `for (int x = 0; x < TTile.Width; x += 4) ... c.Load128<T>(x + k)` gets one
  check per loop; say which loops qualify (an int from a constant, a constant or the shape's extent as the bound, a
  positive step, x written nowhere else, no lambda or local function around the load) and that other loads stay
  checked; the decision record (draft in the agent's report) next to D-tiles.

(checked line by line 2026-12-25: 0 written, 1 added [grids], 0 obsolete, 0 internal)

## feat-renames

- README line about `ChunkRows` says the old name (now `ChunkSize`) (merged: "Sweep 2026-11-07", item S2).
- [x] The `[Drain]` rename where `[ForEachRecord]` appeared in api, glossary, README and the cheat sheet (23b2b1e).
- decisions index table: no D136 row.
- The record pass's docs (guide/performance/threading#emit; listed under feat-generator-gaps) are still open, now as `[Drain]`.

(checked line by line 2026-12-25: 1 written, 0 added, 2 obsolete, 0 internal)

## feat-tiles-rest (items 11, 12a, 12b leftovers: tile pools at load, EECS117's fix)

- guide/data/dynamic-buffers.mdx + zh, "#pool": the cells of a tile need no `MaxPooledLength` line: for each
  `Tile<TCell, TTile>` a `[ForEach]` method takes (by value or by ref, closed types), the generator raises
  `DynamicBuffer<TCell>.MaxPooledLength` to the tile's cells when the assembly loads (never lowers it; a larger
  shape of the same cell wins), so `FillPool` at start-up fills lists of a whole tile. The example at line ~317
  (`DynamicBuffer<Block>.MaxPooledLength = ChunkBlocks`) and the tables at ~459 / ~503 say "unless the buffer is a
  tile's cells". A buffer only read as another buffer (`NextFluid`, a side buffer like `Trail`) still needs it.
- guide/performance/grids.mdx + zh: "Costs" / the pool line: the pool of a tile's cells is sized from its shape at load (GA3);
  remove any `MaxPooledLength` line from tile examples. Line ~504: remove the TODO(water overlap) comment and say
  in "What it costs" why there is no interior / ring overlap (below).
- guide/help/analyzer.mdx + zh, EECS117: a code fix adds `[GaussSeidel]` after `[ForEach]`, offered when the grid's key
  has integer fields to color the tiles by (a key with a string gets no fix, it would be EECS115).
- decisions.mdx + zh: the two drafts in the feat-tiles-rest report (tile pools at load; no interior / ring overlap).
- decisions.mdx + zh (prose, not fences): lines ~1965 (`returns a PaddedTile`) and ~2470 (`tile.Load()` →
  `tile.Pad()`) describe the API before the rename: say `ExchangeHalo()` fills the thread's texture and the tile
  reads it (`Rows`, `At`, the indexer); add the later rename `Pad()` → `ExchangeHalo()`, `PaddedTile` folded into
  `Tile` (both unreleased: no migration entry, v4.7.0 has no tile API).
- migration.mdx + zh, "#v4-8-new-types": drop `PaddedTile<TCell, TTile>` from the list of new types (it no longer
  exists); add nothing for `TileCells` (EditorBrowsable(Never), generated code only).
- api.mdx + zh: `TileCells.Pool` is generated-code API (hidden): no complexity row, like `TileNeighbors.Of`.
- [x] (W6) samples/voxel-server page + README: the options region lost the Block and Fluid `MaxPooledLength` lines (the page
  includes the file; check the walkthrough's sentence about the pools).

(checked line by line 2026-12-25: 5 written, 1 added [analyzer], 0 obsolete, 1 internal)

## feat-deferred-consume (backlog item 9, G10 / GA9): `[ForEach(MaxRows = N)]`

- guide/basics/systems (en + zh): a section "A budget per run: MaxRows" next to `[Consume]` (anatomy: what it is; when to
  use it: loads, saves, requests a server serves per tick, anything a pass refuses (EECS041) or that costs too much
  for every row at once; how: `You write` / `The generator writes` from real output (the job, `world.ForEachCollected`,
  the Visit count `Math.Min(Count, N)`); semantics: the first N rows in Query order collected when the pass starts,
  the method run on each outside the walk on copies of its components, `ref` ones written back (to the row the entity
  moved to, unless it lost them) and stamped, rows an earlier row's method destroyed or changed so they no longer
  match skipped, the rest wait; with `[Consume]` each row destroyed after its method (never a DestroyAll); singletons
  resolved once per pass as in any job; a throwing row keeps the rows after it; costs: CollectIds + one Entity lookup
  and a component copy per row, up to 64 ids on the stack, more from ArrayPool (MaxRowsBenchmark numbers through
  BenchTable); pitfalls: EECS118 (parallel, Slices, change filters, spans, Maybe, Mut, view, tile, Scratch,
  [Neighbor], SimdMode.Require, FusionMode.Require), no vector loop and no fusion (the schedule line says "at most N
  rows per run, collected first, then run one by one outside the walk"), the system runs alone when it takes the World
  or consumes.
- guide/basics/systems `[Consume]` section: a consuming method with MaxRows destroys per row; the "Skip it for" Callout can
  point to MaxRows for a backlog.
- guide/changes/structural-changes and guide/saves/saves (en + zh): LoadEntities / SaveEntities / MoveEntities from a [ForEach]
  method with a budget (no OnUpdate + CollectIds by hand any more); EECS041's message now says so.
- guide/help/analyzer (en + zh): EECS118 (Error, Invalid [ForEach(MaxRows = N)]) and EECS119 (Warning, rows collected
  and looped over by hand in an OnUpdate; fix: the [ForEach(MaxRows = N)] method, its filter field deleted when
  unused, guards dropped, declarations moved in, continue -> return, id -> e.Id; no fix for a for loop, a break or
  return out of the loop, a use of the count, or statements it cannot move, such as the copy-then-DestroyEntities
  shape). Ids provisional (taken at merge: 110-114 unused here, 115-117 taken by tiles). Rule list and range in
  src/EasyEcs.Generator/AGENTS.md and the public skill.
- api.mdx + zh: `World.ForEachCollected<T1..T9, TJob>(ref job, maxRows, in filter)` complexity row (O(matching
  archetypes + the rows read until maxRows are collected) + one lookup per row); `ForEachAttribute.MaxRows`.
- [x] (W6) samples/voxel-server.mdx + zh: the load / unload walkthrough (regions `load`, `unload` of Systems/Chunks.cs) now
  shows the plain methods: say the budget is `MaxRows = Rules.MaxRequests`, that the requests are consumed per row,
  and that Save returns to keep a chunk; the "(a pass may not load or create entities, EECS041)" wording in the page
  if it repeats the old comment. The README's file map line for Systems/Chunks.cs if it names OnUpdate.
- skills/easyecs/SKILL.md: "work a pass refuses, or a budget per tick: [ForEach(MaxRows = N)], not OnUpdate +
  CollectIds".
- decisions.mdx + zh: the decision record (draft in the item-9 report); roadmap: item 9 done; changelog (New) and
  README "What's new".
- glossary: "budget" (a cap of rows per run, game engines' time-sliced work) if the docs pass keeps the word. (glossary: done)

(checked line by line 2026-12-25: 8 written, 0 added, 0 obsolete, 0 internal)

## feat-generator-cost (G1): declaration models apart from body facts

- architecture.mdx + zh (generator section, the paragraph on the incremental rules): type models (runners, record
  passes, [EntityMethod] types, systems) are built from declarations only, one per type by the node holding its
  first attribute (no Collect regroup); body facts (stable, parallel, lookups, vector loop, pair, chases, fusion
  side) are a model per method merged only into implementation outputs, so a keystroke inside a body reruns no
  source output; one SemanticModel per syntax tree per compilation for the vector loops.
- architecture.mdx + zh (SystemGenerator row): a runner's and an [EntityMethod]'s entry points are a source output
  (`<Type>.ForEach.EntryPoints.g.cs`, `.EntityMethod.EntryPoints.g.cs`) that call a `static partial void` pass; the
  implementation output writes the pass and the job, so the IDE keeps the members while typing.
- guide/basics/queries.mdx + zh, "The generator writes" tab of `[EntityMethod]` (RequestsEntityMethods): now
  `public static partial class RequestsEntityMethods` whose `TakeHit` sets `bool ran = false;`, calls
  `RequestsEntityMethods.__TakeHit_0(unit, damage, ref ran)` and returns `ran`; the pass (`static partial void`,
  AggressiveInlining) does `if (unit.World is not { } world) return;` then builds the job and
  `ran = unit.Run<...>(ref job, in filter)`.
- decisions.mdx + zh: the decision record of this branch (draft in the G1 report).

(checked line by line 2026-12-25: 4 written, 0 added, 0 obsolete, 0 internal)

## feat-small-next (rename leftovers, EECS033 across assemblies, recorded bodies with switches)

Already moved on the branch (mechanical, so the site keeps building): `bench.json` keys and `benchmarks.ts`
(`ParallelPassBenchmark`; `DotNetParallelFor*` of `ParallelRunnerBenchmark`; `Sum/MassDotNetParallelFor*` of
`ReduceBenchmark`), the `<BenchChart>` / `<BenchTable>` names and prose of why-fast, performance, guide/performance/threading and
guide/basics/systems (en + zh), and the `[EntityMethod]` "The generator writes" tab of guide/basics/queries (en + zh:
`RequestsEntityMethods`). History pages (decisions) keep the old names.

- guide/performance/threading.mdx + zh (`ParallelRunnerBenchmark` and `ReduceBenchmark` sections): if the prose names a method of
  the table, it is `DotNetParallelFor` / `SumDotNetParallelFor` now (no page names them today; the tables show the new
  names after the next sync).
- architecture.mdx + zh (SystemGenerator row, if it names the class): the entry points of `[EntityMethod]` methods live
  in `{Owner}EntityMethods` (the hint name stays `<Type>.EntityMethod.EntryPoints.g.cs`).
- guide/help/analyzer.mdx + zh, EECS033: one sentence under the rule: the member it suggests is the component's own; where
  another component of the same name has its members in scope (a library's and the program's `Spot`), it suggests
  nothing, since `entity.Spot` there would read the other one. A troubleshooting line ("EECS033 is quiet for a
  library component") pointing to it, if the docs pass judges users meet it.
- changelog (Fixes) + zh: "EECS033 no longer suggests a generated member of another component of the same name (a
  library's component beside one of the program's), whose fix read the wrong component."
- guide/performance/vector-loops (the part on helpers of other assemblies, 8g's docs to-dos) + zh: helpers with switch expressions
  and switch statements whose sections return are recorded and inlined like any other body (patterns, enum members,
  an internal static readonly field in an arm); the full example may show one.
- decisions.mdx + zh: the record below.

Decision draft (en): **EECS033 matches the generated member by its component.** The rule built the member's name
from the type argument (`Read<Spot>()` -> `entity.Spot`) and accepted it when it bound to any generated member. A
component of the same name in another namespace or assembly has a generated class of the same name
(`SpotEcsExtensions`), and C# finds extension members of the innermost scope first: at the top of a file the
program's own `Spot` members win over the ones `using Lib` imports, so `Read<Lib.Spot>()` got `entity.Spot`, and the
fix read the program's component (found by 8g in the AOT check). The rule now checks that the bound member sits in
the type's own generated class: its flat name, its namespace (compared level by level, since each assembly has its
own namespace symbols) and its assembly (the type's or the one being compiled). Considered: comparing the member's
return type (works for `entity.X` and `TryGetX`, not for `HasX`, `RemoveX` or `IsX`, which name no type); suggesting
the qualified extension call (`Lib.SpotEcsExtensions...`), longer than the generic call it replaces. Cost: one name and
a few symbol comparisons per call that already bound, after the speculative binding.

Decision draft (zh): **EECS033 按组件本身匹配生成成员。** 该规则由类型参数拼出成员名（`Read<Spot>()` ->
`entity.Spot`），只要能绑定到某个生成成员就接受。另一个命名空间或程序集里同名的组件有同名的生成类
（`SpotEcsExtensions`），而 C# 先在最内层作用域查找扩展成员：在文件顶层，程序自己的 `Spot` 成员优先于
`using Lib` 引入的成员，于是 `Read<Lib.Spot>()` 得到 `entity.Spot`，代码修复读到了程序自己的组件（8g 在 AOT
检查中发现）。现在规则检查绑定到的成员是否位于该类型自己的生成类中：扁平名称、命名空间（逐级比较名称，因为
每个程序集有自己的命名空间符号）以及程序集（类型所在的程序集或当前编译的程序集）。考虑过：比较成员的返回类型
（适用于 `entity.X` 和 `TryGetX`，不适用于不带类型的 `HasX`、`RemoveX`、`IsX`）；建议写出限定的扩展调用
（`Lib.SpotEcsExtensions...`），比它要替换的泛型调用更长。开销：对已经绑定成功的调用，在推测绑定之后多一次名称
比较和几次符号比较。

(checked line by line 2026-12-25: 4 written, 0 added, 0 obsolete, 2 internal)

## feat-field-gaps (backlog item 8c): `tile.Restart(value)` and `tile.Sweep` in [GaussSeidel] steps

Names provisional (`docs/owner-review.md`, "Restart and Sweep"): rename everywhere below if the owner picks others.

- guide/performance/grids.mdx + zh, the [GaussSeidel] section the tiles-pingpong to-dos add:
  - **Fields whose sources come and go** (a scent, a distance field to moving players): relaxed in place from its last
    values, what a source that left keeps lingers and fades a step per sweep (distance-vector routing's "count to
    infinity"); `tile.Restart()` after `ExchangeHalo()` settles each stepped tile from nothing (`Restart(value)`: a
    minimum starts from its far value, `int.MaxValue`; give the halo the same value through
    `ExchangeHalo(from, to, border)`). The halo stays the neighbors'; a tile whose field comes out the same still
    sleeps. Pitfall: a restarted tile that runs out of `MaxSweeps` starts over in its next step (leave MaxSweeps at its
    default, or high enough to settle). Full example: the springs and scent of TileTests' `SmellSystem`.
  - **Sweeps in turns of direction** (`tile.Sweep`: 0 in the first sweep): `new TileRow<T>(0, (tile.Sweep & 1) == 0 ? k : Depth - 1 - k)`
    crosses the tile both ways in two sweeps (the fast sweeping method of distance fields); a walk one way climbs back
    a row per sweep. Also what a step does once per step (`if (tile.Sweep == 0)`: a mask of the ground into a
    `Scratch<T>`). A source term walks every row, not `Rows()` (the grids page already says so for `Rows`).
  - When to pick which: the table "Jacobi vs [GaussSeidel]" gets a row "sources that move or vanish: [GaussSeidel] +
    Restart".
  - Glossary (en + zh): "count to infinity" (计数到无穷), "fast sweeping" (快速扫描法), with sources (distance-vector
    routing; Zhao 2005); check `tools/docs/ApiDocs/zh/README.md` and lint-terms.
- api.mdx + zh: complexity rows `Tile<TCell, TTile>.Restart(TCell)` O(cells of the layers exchanged) in the first sweep,
  O(1) after; `Tile<TCell, TTile>.Sweep` O(1). Then regenerate the reference (the zh entries are in tools/docs/ApiDocs/zh/tile.xml). (api: done, as ColdStart)
- guide/help/analyzer.mdx + zh: EECS115's list gains "Restart on a tile no [GaussSeidel] sweep steps (taken by value, or a
  Jacobi step)" and "Sweep of a tile taken by value"; the message examples.
- [x] (W6) samples/voxel-server page (with the rewrite, voxel-rewrite.md step 6): the scent as one `[GaussSeidel]` step over
  `Tile<Scent, Columns<Chunk>>` with `Restart()` and turning sweeps; what it deletes (the list in the 8c item of the backlog).
- performance page: TileRestartBenchmark (Hand / Restart / Turn / Linger, Springs 4 / 256, Hop 1 / 8) once the bench sync
  ran it on the reference machine.
- decisions.mdx + zh (drafts in the feat-field-gaps report): "A [GaussSeidel] step can start from nothing and knows its
  sweep" (Restart, Sweep; numbers below) and "No lane-shift helper on tiles" (dropped).
- skills/easyecs/SKILL.md: "a field read once settled whose sources move: [GaussSeidel] + `tile.Restart()`; turn the
  row order with `tile.Sweep`".
- Numbers (shared VM, BenchmarkDotNet default job, two rounds of the final class; sd 5-15 %; us, Restart / Turn /
  Linger / Hand): see the 8c entry of backlog.md.

(checked line by line 2026-12-25: 6 written, 3 added [settling-steps, analyzer, skill], 0 obsolete, 2 internal)

## feat-borrowed-rest (backlog item 7: streaming copies, roofline; the item's dropped ideas)

Decision records for the docs pass (en + zh). Number them at the docs pass (D-ids after the last merged one).

- **Records the backlog lists for item 7** (written in the docs pass, not before; the drafts with their numbers are
  in this file already):
  - Timer wheel: dropped ("Not added", en + zh): "Owner decisions on owner-review (2026-10-26)" above.
  - NUMA placement and hybrid cores: dropped ("Not added", en + zh): the same section.
  - Vertical batch probes of an index (Polychroniou, with and without refill): not added after the 16M re-measure:
    "feat-amac" above (second bullet; numbers in locality.md 6.3).
  - Ghost rows between worlds: MultiWorld done (feat-ghost-rows section above); VoxelServer's map as
    two zones too (owner L55; `docs/plans/designs/voxel-rewrite.md` section 14: ghosts that stay and take what changed,
    against MultiWorld's made again each exchange).

- **Decision draft: snapshots stream their large copies past the last-level cache** (en):

  > **Decision.** A capture into a snapshot and a restore from it copy a table's unmanaged columns with non-temporal
  > stores when the table's columns together are past the last-level cache (`StreamingStores.CopyPays`, once per
  > table; AVX): four pages at a time, a line of each page in turn, the source prefetched four lines ahead, a fence
  > after (the shape of glibc's `large_memcpy_4x`). That covers whole tables and the untracked columns an in-sync
  > capture or restore still copies whole. Everywhere else, and on ARM64, a copy is memmove.
  >
  > **Why.** memmove already streams, but per call: glibc 2.39 past its `x86_non_temporal_threshold` (131 MiB on
  > the reference VM, half the 260 MiB L3). A snapshot makes one call per column, so a table of 4M rows with a
  > 256 MiB and a 64 MiB column streamed the first and read every line of the second before writing it, though the
  > whole copy is past the cache and none of those lines survives it. The gate counts the operation, not the call.
  >
  > **Numbers** (FullCopyBenchmark, 80-byte rows, base / head / head / base, default job, 0 B): Capture at 4M rows
  > 43.3 → 34.2 and 42.1 → 35.2 ms (1.26x, 1.20x), Restore 42.5 → 35.5 and 41.6 → 37.4 ms (1.20x, 1.11x); 100,000
  > rows (gate off) and the unchanged control (`KernelBenchmark.IntegrateGenerated`) within noise.
  > StreamingCopyBenchmark (one copy): with glibc's streaming switched off (`GLIBC_TUNABLES`) streaming is worth
  > 1.5-2x at 192-512 MiB; with it on, the four-page loop ties memmove (0.93-1.14x) and a plain loop of non-temporal
  > stores loses (1.17-1.46x slower).
  >
  > **Considered.** Streaming each copy by its own size (memmove does that already); a plain loop of non-temporal
  > stores (slower than glibc's); streaming column resizes (FullCopyBenchmark.Grow, growth then TrimExcess at 4M
  > rows: 337.5 / 335.0 and 337.7 / 335.5 ms, a wash: allocating and first touching the new arrays outweigh the
  > copy); a gate over the whole world (tables each under the cache would stream, untested); STNP on ARM64 (not
  > measured; the owner's M4 could).

  zh:

  > **决定。** 捕获进快照和从快照恢复时，如果一张表的非托管列加起来超过末级缓存（`StreamingStores.CopyPays`，每张表判断一次；
  > 需要 AVX），就用非临时存储复制这些列：一次四页，每页轮流复制一行缓存行，源数据提前四行预取，最后加一道屏障（glibc
  > `large_memcpy_4x` 的结构）。这覆盖整表复制，以及同步状态下的捕获和恢复仍然整列复制的未跟踪列。其他地方和 ARM64 上
  > 仍用 memmove。
  >
  > **原因。** memmove 本身就会流式写，但按单次调用判断：glibc 2.39 超过 `x86_non_temporal_threshold`（参考虚拟机上是
  > 131 MiB，260 MiB L3 的一半）才流式写。快照每列调用一次，所以一张 4M 行、一列 256 MiB 一列 64 MiB 的表，前一列流式写，
  > 后一列每行缓存行都先读再写，可是整个复制都超出缓存，这些缓存行一行也留不下来。门槛按整个操作计算，不按单次调用。
  >
  > **数字**（FullCopyBenchmark，每行 80 字节，基线 / 新版 / 新版 / 基线，默认作业，0 B）：4M 行的 Capture
  > 43.3 → 34.2 和 42.1 → 35.2 ms（1.26x、1.20x），Restore 42.5 → 35.5 和 41.6 → 37.4 ms（1.20x、1.11x）；10 万行
  > （门槛关闭）和代码没变的对照（`KernelBenchmark.IntegrateGenerated`）都在噪声内。StreamingCopyBenchmark（单次复制）：
  > 关掉 glibc 的流式写（`GLIBC_TUNABLES`）后，流式写在 192-512 MiB 值 1.5-2x；打开时四页循环和 memmove 打平
  > （0.93-1.14x），普通的非临时存储循环更慢（慢 1.17-1.46x）。
  >
  > **考虑过的方案。** 按每次复制自己的大小决定是否流式写（memmove 已经这样做）；普通的非临时存储循环（比 glibc 慢）；
  > 列扩容也流式写（FullCopyBenchmark.Grow，4M 行扩容再 TrimExcess：337.5 / 335.0 和 337.7 / 335.5 ms，打平：分配新数组
  > 和首次触碰的开销盖过了复制）；按整个世界判断门槛（每张表都在缓存内也会流式写，未测）；ARM64 的 STNP（未测，可以在
  > 所有者的 M4 上测）。

- **Decision draft: the roofline is a measuring method, not a feature** (en; zh below). Short record, or a line in the
  performance page's "How we measure" if the docs pass prefers:

  > **Decision.** Performance work places a pass on the machine's roofline before changing it (Williams, Waterman
  > and Patterson 2009): bytes and operations per row, their ratio against the measured roofs (RooflineBenchmark:
  > one thread's bandwidth from the L2 and from memory; RooflinePeakBenchmark: the peak of fused multiply-adds on
  > the widest vector and on `Vector<float>`). Nothing in the library or the generated code changes.
  >
  > **Why.** It says which change can pay: KernelBenchmark's Integrate and Count already run at the L2's bandwidth
  > (111-119 and 99-101 GB/s against a 117 GB/s roof), so only fewer bytes speed them up (fusion, narrower lanes);
  > Wave (Sin and Exp per row) runs at 6 % of the bandwidth and is bound by its math. Reference VM: L2 135 GB/s read,
  > 117 GB/s update; memory 11 GB/s read, 18 GB/s update; 166-172 Gflop/s at 512 bits, 102 at `Vector<float>`'s 256.
  >
  > **Considered.** Bytes and operations as columns of every benchmark (most cases are not one pass; the method in
  > `audit-perf` is applied where a pass is the question).

  zh:

  > **决定。** 性能工作在修改一个 pass 之前先把它放到本机的 roofline 上（Williams、Waterman、Patterson 2009）：每行的字节数和
  > 运算数，二者之比对照实测的上限（RooflineBenchmark：单线程从 L2 和从内存读写的带宽；RooflinePeakBenchmark：最宽向量和
  > `Vector<float>` 上融合乘加的峰值）。库和生成代码都不变。
  >
  > **原因。** 它说明哪种改动能有收益：KernelBenchmark 的 Integrate 和 Count 已经跑在 L2 带宽上（111-119 和 99-101 GB/s，
  > 上限 117 GB/s），只有减少字节（融合、更窄的通道）才能更快；Wave（每行 Sin 和 Exp）只用到带宽的 6 %，受限于计算。参考
  > 虚拟机：L2 读 135 GB/s、更新 117 GB/s；内存读 11 GB/s、更新 18 GB/s；512 位 166-172 Gflop/s，`Vector<float>` 的 256 位
  > 102 Gflop/s。
  >
  > **考虑过的方案。** 给每个基准测试加上字节数和运算数两列（大多数用例不是单个 pass；需要判断某个 pass 时再用
  > `audit-perf` 的方法）。

- Pages: performance.mdx + zh "What it costs" / snapshots: Capture / Restore past the last-level cache stream their
  copies (link the decision); guide page on snapshots (guide/saves/saves or wherever Capture is documented) + zh: one
  sentence under "What it costs": a table past the last-level cache copies around the cache. api.mdx: nothing
  (hidden helpers; complexities unchanged). Changelog (Performance): "Capture and Restore of tables past the
  last-level cache are faster (non-temporal copies)". Roadmap: item 5 and 6 of the borrowed ideas done; resizes left
  plain (Dropped list: "streaming column resizes, a wash").
- architecture.mdx + zh, the paragraph on cache gates (CacheSizes): the large copies of snapshots read the
  last-level gate too.

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 6 internal)

## feat-later-small (backlog: alias entry points, EECS031 nested, inlining.sh, #153, quiet rechecks, Linger's allocation)

EECS122's id is provisional (EECS120 and EECS121 went to feat-owner-calls): renumber everywhere below if a merge takes it.

- guide/help/analyzer.mdx + zh:
  - EECS031's section: nested counted loops are reported at the outermost loop that always runs the inner one with
    invariant bounds and destroys nothing, with `Reserve(outer * inner)` (three levels and more multiply); a constant
    product below the small count is not reported; a loop that destroys the rows its body made stops the climb. Its
    example gains the nested form (doccheck=expect-EECS031) and the code fix's result.
  - New section and table row EECS122 (Warning, "A generated entry point outside the namespaces in scope"): `Owner.Method(world, ...)`
    of a [ForEach], [Drain] or [EntityMethod] method binds to the method itself (CS7036 or a wrong overload) when the
    generated entry point's namespace (the owner's) is not imported, for example in a file that only aliases the owner
    (`using Alias = Game.Hunters;`). Fix: `using Game;` (the code fix adds it). A `using` alias binds like the name
    itself once the namespace is in scope.
- The page on generated entry points (guide/basics/systems.mdx or wherever `Owner.Method(world)` is introduced) + zh: one
  line: the entry points are C# 14 extension members in the owner's namespace; import it where you call them.
- skills/easyecs/SKILL.md: "call a [ForEach] method's entry point where the owner's namespace is imported (EECS122)".
- changelog (Analyzer): "EECS031 reports nested creation loops with the product to reserve"; "EECS122: a generated
  entry point called where its namespace is not in scope". (Fixed): "A [GaussSeidel] tile that changes for the first
  time long after it joined no longer allocates in the pass".
- decisions.mdx + zh: the three drafts of the feat-later-small report ("Generated entry points are found through the
  owner's namespace", "The default benchmark job keeps its warm-up", "GeneratorBenchmark runs one process"), after
  D141.
- decisions.mdx + zh: "Sorts and cluster searches keep their scratch" (after the drafts above): `ColumnSpares.Scratch`
  (the world's, by role) and `RowClusters.Find`'s per-thread arrays instead of `ArrayPool<T>.Shared`, which under high
  memory load drops its arrays at every gen2 collection (8 KB to 590 KB in 0 B tests of loaded runs); considered:
  a private `ArrayPool.Create()` per world (it does not trim, but it takes a lock per rent and return, where the owner
  thread needs only a field read). Numbers: RowOrderBenchmark, base and fix in two interleaved rounds at a load
  below 2, 24 cases: fix / base 0.89-1.08 on the means, 6 cases slower in both rounds (1-8 %: Churn1 1,000 Narrow,
  100,000 Narrow, 1,000,000 Wide; Reverse 1,000 Wide, 1,000,000 Wide; Sorted 100,000 Narrow), 2 faster in both
  (Reverse 10,000 Narrow, Sorted 1,000,000 Narrow), within one build's own spread between rounds (Reverse 1,000,000
  Narrow, base: 48.2 and 57.5 ms); 0 B both (on a quiet machine the pool reused its arrays, so the cost the change
  removes shows only under memory load, in the tests' pool rents). Rechecked with 6 processes per run: Churn1, Reverse
  and Sorted in two rounds each (0.908-1.059), then the two slower in both (Reverse 1,000,000 Wide, Sorted 1,000 Wide)
  in three rotating rounds against a build with the words back on the pool: 1.017 (t 0.89, 18 processes a side; the
  pool build 0.984, one build's processes 68-88 ms) and 0.992. Nothing slower.
- decisions.mdx + zh (same record or next to it): the generated `ForEachCollected` past 64 ids takes the world's
  array of its nesting level (`World.TakeCollected` / `ReturnCollected`, a job it runs may run another), not
  `ArrayPool.Shared`: the steady-state test rented once per step and a run inside a run 101 times, 0 after;
  MaxRowsBenchmark Generated budget 256: 1.020 / 0.952, budget 64: 1.009 / 0.978, 0 B.
- changelog (Fixes): "Re-sorts of ordered tables and `RowClusters.Pairs` no longer allocate after a garbage collection
  under high memory load"; "`[ForEach(MaxRows = N)]` past 64 rows no longer rents from the shared array pool each
  tick".
- performance page: nothing (TileRestartBenchmark's numbers come with the bench sync of feat-field-gaps).

(checked line by line 2026-12-25: 7 written, 2 added [changelog, decisions], 1 obsolete, 1 internal)

## feat-roslyn-guidance (backlog Later item: analyzer and incremental generators by the official .NET guidance)

Nothing user-visible in the API; no diagnostic changed (the unit tests' 109 diagnostics compared line by line before
and after, every analyzer and code fix test unchanged).

- guide/help/analyzer.mdx + zh, under EECS033 (one sentence): the rule has an analyzer of its own (`MemberAnalyzer`), so
  `<NoWarn>EECS033</NoWarn>` (or `severity = none`) removes its cost from builds and the IDE; with it on, it costs
  what it did.
- architecture.mdx + zh, the `EasyEcsAnalyzer` row: add "members (EECS033)" to the list of areas, and "tiles, pairs"
  (they are areas already and missing from the list).
- architecture.mdx + zh, the generators' paragraph on keystrokes: lambda passes and tile loads are bound in a step
  after their syntax provider, so an IDE typing never binds them (one clause).
- Changelog (Performance): "The analyzer runs half as long on projects that turn off EECS033"; "Typing costs the
  generators less: lambda passes and tile loads are no longer bound on every keystroke".
- **Decision draft: costly rules a project turns off run in an analyzer of their own; implementation-only stages bind
  after their syntax provider** (en):

  > **Decision.** EECS033 runs in `MemberAnalyzer`, an area of its own, and a message's display strings are built
  > only on the path that reports. In the generators, a stage only implementation output reads takes the node from
  > its syntax provider and binds it in a later step (`BoundLater`: the calls collected with the compilation, one
  > semantic model per file); facts many components ask of one type (`Shape.Of`) and the assemblies that give access
  > to internals are kept per compilation.
  >
  > **Why.** Roslyn skips an analyzer only when every rule it supports is suppressed, and EECS033 runs on every
  > invocation and property reference: inside `PerformanceAnalyzer` a project that turns it off (the unit tests
  > do) still paid for it. ReportAnalyzer on the unit tests: EasyEcs analyzers 20.3 → 10.1 s (16.1 → 9.6 s on the
  > second build), `PerformanceAnalyzer` 12.9 → 2.8 s, `MemberAnalyzer` under 1 ms. Roslyn builds every syntax
  > provider's table whenever any step asks for syntax, so the transforms of lambda passes and tile loads, which
  > bound the method around each call and ran Kernel on lambda bodies, ran on every IDE keystroke though the IDE
  > skips their output: the unit tests' keystroke (IDE driver, two interleaved rounds) 400 / 803 → 285 / 291 ms
  > median, 32.7 → 22.7 MB. GeneratorBenchmark (41 files, few lambda passes; base, head, base, head, OneNamespace
  > off / on): EditMethodBodyIde 85.6 / 85.5 and 80.0 / 84.1 ms → 78.9 / 82.0 and 71.8 / 77.4 ms, 16.08 / 15.88 →
  > 15.47 / 15.27 MB; Cold 895-927 → 869-906 ms, EditMethodBody and EditUnrelatedFile within the noise
  > (517-560 and 487-519 ms both ways).
  >
  > **Considered.** Skipping suppressed rules inside one analyzer through `GetEffectiveSeverity` (severity can differ
  > per tree through `.editorconfig`, and Roslyn already does it per analyzer); one analyzer per rule (no saving for
  > rules nobody turns off); Kernel's control-flow exceptions (391-451 per build of the unit tests, a few
  > milliseconds; the tracer inflates their time); moving compilation-end rules to symbol-end actions (EECS019,
  > EECS025 for views, EECS069, EECS080, EECS086, EECS091, EECS092, EECS116 each need every use in the compilation).
  > What a keystroke still costs is Roslyn building the new compilation's source members, which lands on the first
  > check that reads them.

  zh:

  > **决定。** EECS033 放到独立的 `MemberAnalyzer` 里运行，消息里的显示字符串只在确实要报告的路径上才生成。生成器里，只供
  > implementation output 读取的阶段从 syntax provider 只取节点，在后续步骤里绑定（`BoundLater`：收集调用后与 compilation
  > 组合，每个文件一个 semantic model）；许多组件向同一类型询问的事实（`Shape.Of`）和向本程序集开放 internal 的程序集，
  > 每个 compilation 只算一次。
  >
  > **原因。** 只有当一个分析器支持的所有规则都被关闭时，Roslyn 才会跳过它；而 EECS033 在每个调用和属性引用上都要运行：
  > 放在 `PerformanceAnalyzer` 里时，关闭了它的项目（单元测试就是）仍然要付出它的开销。单元测试上的 ReportAnalyzer：
  > EasyEcs 分析器 20.3 → 10.1 秒（第二次构建 16.1 → 9.6 秒），`PerformanceAnalyzer` 12.9 → 2.8 秒，`MemberAnalyzer` 不到
  > 1 毫秒。只要任何步骤请求语法，Roslyn 就会构建所有 syntax provider 的表，所以 lambda pass 和 tile load 的 transform
  > （绑定每个调用所在的方法，并对 lambda 体运行 Kernel）在 IDE 的每次按键时都会运行，尽管 IDE 跳过它们的输出：单元测试的
  > 按键（IDE driver，两轮交替）中位数 400 / 803 → 285 / 291 毫秒，32.7 → 22.7 MB。GeneratorBenchmark（41 个文件，lambda
  > pass 很少；base、head、base、head 交替，OneNamespace 关 / 开）：EditMethodBodyIde 85.6 / 85.5 和 80.0 / 84.1 毫秒 →
  > 78.9 / 82.0 和 71.8 / 77.4 毫秒，16.08 / 15.88 → 15.47 / 15.27 MB；Cold 895-927 → 869-906 毫秒，EditMethodBody 和
  > EditUnrelatedFile 在噪声之内（两边都是 517-560 和 487-519 毫秒）。
  >
  > **考虑过的方案。** 在同一个分析器里用 `GetEffectiveSeverity` 跳过被关闭的规则（严重级别可以通过 `.editorconfig`
  > 按文件不同，而 Roslyn 已经按分析器做了这件事）；每条规则一个分析器（没人关闭的规则省不下什么）；Kernel 用于控制流的
  > 异常（单元测试每次构建 391-451 个，几毫秒；跟踪器会夸大它们的耗时）；把 compilation-end 规则改成 symbol-end 动作
  > （EECS019、视图的 EECS025、EECS069、EECS080、EECS086、EECS091、EECS092、EECS116 都需要整个 compilation 里的所有使用）。
  > 按键时剩下的开销是 Roslyn 为新 compilation 构建源码成员，它落在第一个读取它们的检查上。

(checked line by line 2026-12-25: 5 written, 0 added, 0 obsolete, 0 internal)

## feat-owner-calls (the owner's calls (a)-(f) of 2026-10-30 and the answers of 2026-10-31)

Kept: `c.Columns(step)` (`TileColumnWalk<TCell, TTile>` and its `Cursor`, with `col.Store(vector, into)`), EECS120,
EECS116's fix deleting the commit, EECS121, `World.CopyEntities<TTag>`. Reverted with their cause in
`docs/owner-review.md`: (e) `Enter` handing the tile out, (f) `Rows()` turning odd sweeps.

- guide/performance/grids.mdx + zh, the stencil section: the column walk as the fast form of a stencil's row loop:
  `foreach (var col in c.Columns(4)) { ... col.Load128<float>(k, dy) ...; col.Store(v, into); }` with
  `var into = tile.Write(row)`; offsets are constants from the column, so the JIT checks loads by itself and a store
  costs one compare of the row's length; the step must be at least the vector's cells for a store (it throws past the
  row). When to pick it over the plain `for (x...) c.Load128(x + k)` loop (the generator proves that one too; the walk
  also folds every offset into the load). Pitfall: `col.Store` writes the row the step writes, never the cells being
  read (Jacobi: `tile.Write(row)`). Full example: the Laplacian of `TileStencilBenchmark` (ColumnWaveSystem).
- guide/help/analyzer.mdx + zh: EECS120 (Info: a `TileCursor` load checked on every call, with the reason the loop is
  not proven: the eight reasons of `TileLoad.Read`, and `c.Columns(step)` as the walk that needs no proof); EECS121
  (Warning: a buffer no method writes copied over a tile's cells; sizing is not a write; no fix, because deleting the
  copy changes what the pass does); EECS116's fix now also deletes the commit method, its system when the commit was
  all it held with the `AddSystem<T>()` statements naming it, and the buffer's element type when nothing else names it
  (the three titles of the fix; it leaves the commit when anything else names it, and EECS121 reports the copy then).
- guide/saves/migration-and-unload#move-entities and samples/multi-world + zh: `CopyEntities<TTag>(target, ids, set, copied)`: ghost rows, read
  replicas, an area of interest copied to a per-client world; the components named once in a `ComponentSet`; links
  into the set remapped, links out nulled; when it pays (several components, rows in runs) and when the plain
  `CreateEntity` loop is as fast (one narrow component, scattered rows: MultiWorld's `Border` stays the loop).
  Pitfall: copied ids are new each exchange.
- api.mdx + zh: complexity rows `TileCursor.Columns(step)` O(1) per column; `TileColumnWalk.Cursor` loads O(1),
  `Store` O(1); `World.CopyEntities<TTag>` O(ids × components of the set), a column copy per run of rows. Then
  regenerate the reference (zh entries: tilecolumnwalk.xml, tilecolumnwalk-cursor.xml, tilecursor.xml, world.xml,
  componentset.xml).
- performance page: TileStencil's Columns rows and TileRestart's RestartColumns, GhostCopyBenchmark, once the bench
  sync ran them on the reference machine.
- skills/easyecs/SKILL.md: "a stencil's row loop: `foreach (var col in c.Columns(step))`, loads at constant offsets,
  `col.Store(v, tile.Write(row))`"; "ghost rows into another world: `CopyEntities<TTag>` with a `ComponentSet`".
- changelog: New (`c.Columns`, `col.Store`, EECS120, EECS121, `CopyEntities<TTag>`), Changes (EECS116's fix deletes
  the commit). No migration entry: `TileColumns` / `TileColumn` never shipped.
- (merged: "Sweep 2026-11-07", item S5) glossary (en + zh): column walk (列遍历).

Decision drafts (ids provisional; numbers: shared 4-vCPU VM, BenchmarkDotNet default job, two rounds):

**A stencil's columns are walked by `c.Columns(step)`, and stored by `col.Store(v, into)`.**
Decision: the cursor hands a proven column loop its base column (`TileColumnWalk<TCell, TTile>`, `foreach (var col in
c.Columns(step))`), whose loads take constant offsets from the column and whose `Store` writes the row the step writes
at the column. Why: the interceptor of a plain column loop takes `x + k` as an argument it uses twice, so the JIT
spills it and each load computes its own address (Laplacian column loop 52 instructions; hand 33); the walk computes
the column's address once and folds every offset into the load (39), and `Store` replaces `CopyTo(into.Slice(col.X))`
(two slice checks) by one compare of the row's length (34). Considered: the cursor by value, a span per row, 64-bit
offsets (each measured longer in Tier1). Numbers, Columns with Store against Hand (round 1): Blur9 / Laplacian at
Side 32, 1 thread 1.01x / 1.07x; Side 512, 1 thread 0.83x / 0.85x; Side 32, 4 threads 0.80x / 0.84x; Side 512, 4
threads 0.75x / 0.90x; RestartColumns 0.88-0.97x of Restart (0.10-0.48x of the hand sweep). The 1-thread 32x32
Laplacian gap left is the ping-pong pass around the loop (PingPong is 1.07-1.19x of Hand there), not the loop.

**一行模板的各列由 `c.Columns(step)` 遍历，由 `col.Store(v, into)` 写回。**
决定：游标把已证明的列循环的基准列交给方法（`TileColumnWalk<TCell, TTile>`，`foreach (var col in c.Columns(step))`），
加载用相对这一列的常量偏移，`Store` 把向量写进步进写的那一行的这一列。原因：普通列循环的拦截器把 `x + k` 当作用到两次的参数，
JIT 先把它放进临时变量，每次加载各算一遍地址（Laplacian 列循环 52 条指令，手写 33 条）；遍历只算一次列地址，每个偏移折进加载指令
（39 条），`Store` 用一次行长比较代替 `CopyTo(into.Slice(col.X))` 的两次切片检查（34 条）。考虑过：按值传游标、每行一个 span、
64 位偏移（Tier1 里都更长）。数据见英文稿。1 线程 32x32 Laplacian 剩下的差距在循环外的 ping-pong 过程（PingPong 在那里是 Hand 的
1.07-1.19 倍），不在循环里。

**EECS121: a buffer no method writes, copied over a tile's cells, is reported; EECS116's fix deletes the commit.**
Decision: the owner's "both" (2026-10-31): the fix of the plain commit EECS116 matches rewrites the step by ref and
deletes the commit (and its system and `AddSystem<T>()` when that empties it) and the buffer type when nothing else
names it; every other commit form, and a commit the fix must keep, is reported by EECS121 at the end of the
compilation. Why: a step that writes `tile.Write(row)` leaves the old commit copying a buffer nobody fills over the
cells (a silent reset each tick). Considered: a fix for EECS121 (deleting the copy changes what a pass does), counting
`SetCount` / `Clear` / `EnsureCapacity` as writes (sizing is not a write; a used `SetCount` hands out a span and is).

**EECS121：表格格子被一个没有方法写入的缓冲区覆盖时报告；EECS116 的修复删除提交方法。**
决定：所有者 2026-10-31 的 "both"：EECS116 匹配的普通提交，修复把步进改为 ref 并删除提交方法（若系统因此为空，连同系统和
`AddSystem<T>()`）及无人再引用的缓冲区类型；其余提交形式以及修复必须保留的提交，由 EECS121 在编译结束时报告。原因：步进改写
`tile.Write(row)` 后，旧提交会把一个没人填的缓冲区复制到格子上（每帧悄悄清零）。考虑过：为 EECS121 提供修复（删掉复制会改变
过程的行为）；把 `SetCount` / `Clear` / `EnsureCapacity` 算作写入（设大小不是写入；返回值被使用的 `SetCount` 交出 span，算写入）。

**`World.CopyEntities<TTag>` copies rows into another world with a component set.**
Decision: kept (owner's call (a)). Copy / CreateEntity loop, two rounds (GhostCopyBenchmark, 500 / 1,000 / 5,000
border rows): 1 component scattered 0.93-1.14x (a wash), 1 component sorted 0.84-0.97x, 3 components 0.70-0.93x; 0 B.
Why: the ghost's components named once, a column copy per run of rows; the one-component scattered case gains
nothing because scattered reads and the extra collect pass cost what the block copy saves (audit-perf), so
MultiWorld's `Border` keeps its loop. Considered: `SaveEntitiesWith` + `LoadEntities` (1.4-4.3x of the loop).

**`World.CopyEntities<TTag>` 按组件集把行复制到另一个 World。**
决定：保留（所有者的 (a)）。复制 / CreateEntity 循环，两轮：1 个组件散布 0.93-1.14 倍（持平），1 个组件有序 0.84-0.97 倍，
3 个组件 0.70-0.93 倍；0 B。原因：幽灵行带的组件只写一次，每段连续行一次列复制；1 个组件散布时，散读和多出的收集遍历抵掉了块复制
省下的，所以 MultiWorld 的 `Border` 保留循环。考虑过：`SaveEntitiesWith` + `LoadEntities`（循环的 1.4-4.3 倍）。

**Dropped: `Enter` handing the stepped tile out; `Rows()` turning odd sweeps by itself** (owner-review has the
listings and numbers). (e): one thread-static read less per tile, paid back by an out tile built on the stack and
copied (Enter 709 to 802 bytes); two rounds a wash. (f): turning saves rows only where few rows are active (4 springs:
0.93-0.95x) and loses up to 14 % where all are (256 springs, identical work counted).

**放弃：`Enter` 交出步进的瓦片；`Rows()` 自己反向走奇数次扫描**（列表和数据见 owner-review）。(e)：每个瓦片少一次线程静态
读取，却换来栈上构造再复制出去的 out 瓦片（Enter 从 709 到 802 字节）；两轮持平。(f)：只有活跃行少时反向才省行（4 个泉：
0.93-0.95 倍），所有行都活跃时（256 个泉，计数的工作量相同）最多慢 14%。

(checked line by line 2026-12-25: 4 written, 3 added [grids, analyzer, changelog], 0 obsolete, 1 internal)

## feat-later-memory (#164 huge pages; the Native AOT class-init check, x64 part; the slower kernel cases)

Decision records for the docs pass (en + zh); number them at the docs pass (D-ids after the last merged one). Nothing
user-visible in the API: `HugePages` is internal, `ComponentInfo.Create` / `Resize` gained a `sized` flag (both hidden
helpers).

- **Decision draft: large tables on 2 MiB pages (Linux)** (en):

  > **Decision.** On Linux with transparent huge pages not set to `never`, the large pinned arrays of a table whose
  > size was decided up front (a reservation, the initial entity capacity, a copy of a table such as a snapshot's)
  > are put on 2 MiB pages: allocated uninitialized, their 2 MiB-aligned interior advised `MADV_HUGEPAGE` before
  > anything touches it, each 2 MiB the process never touched dropped (`MADV_DONTNEED`, found with `mincore`) so its
  > first touch faults one zeroed huge page, each 2 MiB the GC hands out again zeroed in place. The steps of a
  > doubling and a trim stay plain pinned arrays. They stay arrays the GC frees, so a `ref` kept across a resize
  > still reads live memory. Elsewhere (other systems, THP `never`, a libc without `madvise`) nothing changes.
  >
  > **Why.** A random lookup across a large world (a `Lookup<T>` chase, `TryGetEntity`) misses the TLB on nearly
  > every read once its arrays pass the second-level TLB's reach: 1,536-2,048 entries reach 6-8 MiB of 4 KiB pages,
  > 3-4 GiB of 2 MiB ones. 16M entity records alone are 256 MiB.
  >
  > **Numbers** (LookupChaseHugePagesBenchmark, default job, two rounds, 4 KiB / 2 MiB pages in one binary, 0 B):
  > at 16M entities ChaseGathered 929 → 575 ms (1.62x, 1.67x), ChaseSerial 972 → 596 ms (1.63x, 1.58x), ChaseWorld
  > 1.39 → 1.06 s (1.31x, 1.30x), ChaseRows 1.32 → 1.01 s (1.30x, 1.28x); at 1M the chases 1.12-1.40x; a walk in
  > row order (Drift) 1.07-1.16x at 16M; a world created at 16M 1.02x / 0.99x and grown to 16M 0.98x / 1.05x, at 1M
  > 1.00-1.08x.
  >
  > **Considered.** Native 2 MiB blocks (`NativeMemory.AlignedAlloc` + `madvise`): a `ref` kept across a resize would
  > read freed memory unless the free were deferred, and the GC's own accounting would miss the memory. Advising the
  > array after the GC zeroed it: the pages its zeroing touched stay small, a world created at 16M was 1.18-1.28x
  > slower. Collapsing (`MADV_COLLAPSE`): 13-19 ms of kernel time per huge page, a world grown to 1M 1.1-1.4x slower,
  > the chases gained no more. Dropping every 2 MiB, resident ones too: memory the GC hands out again is faulted back
  > from the kernel, a world grown to 16M 1.2-1.5x slower. Huge pages for every doubling step: a table grown row by
  > row discards them one after another, each paying the huge page's fault. Hugetlbfs: needs pages reserved by the
  > administrator.

  zh:

  > **决定。** 在 Linux 上、透明大页没有设为 `never` 时，大小事先确定的表的大型固定数组（预留、初始实体容量、表的复制，例如
  > 快照）放在 2 MiB 页上：先不初始化地分配，在任何访问之前把按 2 MiB 对齐的内部区域标记为 `MADV_HUGEPAGE`；进程从未访问过的
  > 每个 2 MiB（用 `mincore` 判断）直接丢弃（`MADV_DONTNEED`），首次访问时缺页得到一张清零的大页；GC 重新分出的、已经驻留的
  > 每个 2 MiB 原地清零。倍增扩容的中间数组和裁剪仍是普通固定数组。它们仍是 GC 释放的数组，所以跨扩容保留的 `ref` 读到的仍是
  > 有效内存。其他环境（其他系统、THP 为 `never`、没有 `madvise` 的 libc）不变。
  >
  > **原因。** 大世界里的随机查找（`Lookup<T>` 追踪、`TryGetEntity`）在数组超出二级 TLB 覆盖范围后几乎每次读都 TLB 未命中：
  > 1,536-2,048 个表项覆盖 6-8 MiB 的 4 KiB 页，或 3-4 GiB 的 2 MiB 页。仅 16M 个实体记录就有 256 MiB。
  >
  > **数字**（LookupChaseHugePagesBenchmark，默认作业，两轮，同一程序内 4 KiB / 2 MiB 页，0 B）：16M 实体时 ChaseGathered
  > 929 → 575 ms（1.62x、1.67x），ChaseSerial 972 → 596 ms（1.63x、1.58x），ChaseWorld 1.39 → 1.06 s（1.31x、1.30x），
  > ChaseRows 1.32 → 1.01 s（1.30x、1.28x）；1M 时各追踪 1.12-1.40x；按行顺序遍历（Drift）16M 时 1.07-1.16x；16M 时创建
  > 世界 1.02x / 0.99x，扩容到 16M 0.98x / 1.05x，1M 时 1.00-1.08x。
  >
  > **考虑过的方案。** 原生 2 MiB 内存块（`NativeMemory.AlignedAlloc` + `madvise`）：除非推迟释放，跨扩容保留的 `ref` 会读到
  > 已释放的内存，而且 GC 统计不到这部分内存。GC 清零之后再标记：清零时访问过的页仍是小页，16M 时创建世界慢 1.18-1.28x。
  > 合并（`MADV_COLLAPSE`）：每张大页 13-19 ms 内核时间，扩容到 1M 的世界慢 1.1-1.4x，追踪没有多得收益。连驻留的部分也全部
  > 丢弃：GC 重新分出的内存要从内核重新缺页，扩容到 16M 的世界慢 1.2-1.5x。倍增扩容的每一步都用大页：逐行增长的表会一个接
  > 一个地丢弃它们，每个都付一次大页缺页的代价。hugetlbfs：需要管理员预留页。

- **Decision draft: x64 permute tables and lane masks as vectors of literals** (en):

  > **Decision.** The vector loops' x64 constants (the AVX2 `Load3` / `Store3` permutes, the 512-bit deinterleave
  > tables, the 256- and 512-bit lane masks, the generator's AVX-512 permutes of wide components) are vectors of
  > literals written in place, not `static readonly` fields built by code. The 128-bit forms (ARM64's NEON, x64
  > without AVX) keep their static masks and TBL tables, initialized when the module loads.
  >
  > **Why.** Native AOT compiles every loop before any class is initialized, and its compiler preinitializes a static
  > readonly vector of literals but not one built by code, so Move2's masked 512-bit loop called the static-base
  > helper twice per vector and spilled a dozen zmm registers around the calls. Under the JIT the tables are
  > initialized before Tier1 compiles the loop and both forms read an RWD constant.
  >
  > **Numbers** (KernelBenchmark Generated, default job, two rounds base / head, AVX-512, 0 B): Native AOT
  > Move2Gaps 1.43x / 1.18x at 1,000 entities and 1.44x / 1.17x at 100,000, Move3Gaps 1.19x / 1.19x at 1,000,
  > Seek 1.22x / 1.22x and 1.13x / 1.24x; Move2 0.98x at 1,000 and 0.97x at 100,000 over the means of 12 launches, the launches' ranges overlapping (22.5-28.0 against 23.8-27.5 us), within the spread; the JIT within the cases' spread (see the next draft).
  >
  > **Considered.** `InitializeTables` at module load (already there; it cannot help Native AOT, which compiled the
  > loop earlier); the NEON tables as literals too (left until the owner's M4 measures them: qemu proves correctness,
  > never speed).

  zh:

  > **决定。** 向量循环在 x64 上的常量（AVX2 的 `Load3` / `Store3` 置换、512 位解交错表、256 位和 512 位通道掩码、生成器为
  > 宽组件写的 AVX-512 置换）都是就地写出的字面量向量，不再是由代码构造的 `static readonly` 字段。128 位形式（ARM64 的
  > NEON、没有 AVX 的 x64）仍用静态掩码和 TBL 表，在模块加载时初始化。
  >
  > **原因。** Native AOT 在任何类初始化之前就编译所有循环，它的编译器能预初始化字面量构成的静态只读向量，却不能预初始化由
  > 代码构造的向量，所以 Move2 的 512 位掩码循环每个向量调用两次静态基址辅助函数，并在调用前后溢出十几个 zmm 寄存器。JIT 下
  > 这些表在 Tier1 编译循环之前已经初始化，两种写法读的都是 RWD 常量。
  >
  > **数字**（KernelBenchmark 的 Generated 用例，默认作业，两轮基线 / 新版，AVX-512，0 B）：Native AOT 下 Move2Gaps 在
  > 1,000 实体时 1.43x / 1.18x，100,000 时 1.44x / 1.17x；Move3Gaps 1,000 时 1.19x / 1.19x；Seek 1.22x / 1.22x 和
  > 1.13x / 1.24x；Move2 在 12 次启动的均值上 1,000 时 0.98x、100,000 时 0.97x，各次启动的范围重叠（22.5-28.0 对 23.8-27.5 us），在波动范围内；JIT 在各用例自身的波动范围内（见下一条）。
  >
  > **考虑过的方案。** 模块加载时的 `InitializeTables`（已经有了；Native AOT 更早就编译了循环，帮不上）；NEON 的表也改成
  > 字面量（等所有者的 M4 测过再定：qemu 只证明正确，不证明速度）。

- **Measuring note (performance page "How we measure", or a short record): 100k kernel worlds vary with their
  physical pages.** KernelBenchmark at 100,000 entities (1.2-1.6 MB, most of a 2 MiB L2) varies 20-30 % between
  processes of one binary and between worlds made again in one process with the same compiled code (Step medians
  20.6-30.0 us, 1.45x apart; Move2 and Glide alike): L2 sets are physically indexed and a guest cannot see or choose
  host-physical pages (guest-physical colour overload against time: r = -0.09). With six launches in interleaved
  base / head rounds the "slower" cases of this branch were equal: JIT Step 100k 1.02x (a single 17.5 us base launch
  had made the earlier 0.75x), Move2 100k 1.06x, Seek 100k 1.02x, at 1,000 0.99-1.05x; Tier1 listings and tiers
  identical. Rule kept in `audit-perf`. zh: 100,000 实体的 KernelBenchmark 世界（1.2-1.6 MB，占 2 MiB L2 的大部分）在同一程序的
  不同进程之间、以及同一进程内用同样的编译代码重建世界之间相差 20-30 %：L2 组按物理地址索引，虚拟机看不到也选不了宿主机的
  物理页。比较这类用例要用 `--launchCount 6` 交替跑基线和新版。

- **Wording notes.** Say "2 MiB pages" or "huge pages (Linux transparent huge pages)", never "large pages" (Windows'
  term, not used). Say "advised", not "requested" or "enabled": the kernel may still back a range with 4 KiB pages
  (fragmented memory, memory the GC reused). Numbers of first touch with huge pages on the reference VM are a lower
  bound: it reports free 2 MiB blocks to the host (virtio-balloon free page reporting, order 9), so a huge page
  faulted from a block freed seconds earlier touches at 0.3 GiB/s against 6.6 GiB/s for one reused at once and
  2 GiB/s for 4 KiB pages (`audit-perf`). Do not promise a speed-up to walks in row order (the hardware prefetcher
  hides the page walks there) nor to Windows / macOS (macOS arm64 has 16 KiB pages and no user superpages).
- **Pages.** performance.mdx + zh ("What it costs" or the memory section): large worlds' random lookups on 2 MiB
  pages on Linux, link the decision, the 16M numbers from bench.json once LookupChaseHugePagesBenchmark is synced
  (add the class to `tools/perf/bench.sh --site`). architecture.mdx + zh, the memory section: which arrays are advised
  (reserved / copied, not doubling steps), arrays the GC frees. faq.mdx + zh: "Does EasyEcs use huge pages?" (Linux
  THP `madvise` or `always`; nothing to configure; `never` turns it off). guide page on reservations (`Reserve` /
  `InitialEntityCapacity`) + zh: one sentence that a reserved large world gets huge pages on Linux, a world grown row
  by row does not. Changelog (Performance): "random lookups across large worlds 1.1-1.7x faster on Linux (2 MiB
  pages)"; "Native AOT: vector loops over two- and three-float components up to 1.4x faster". Roadmap: #164 done.
  api.mdx: nothing (internal; complexities unchanged).
- **M4 run (owner): the vector-loop tables on ARM64 and the kernel cases of this branch.** On the M4:

  ```bash
  git worktree add ../ecs-base 99e7a2c
  git worktree add ../ecs-head feat-later-memory
  # in each worktree, JIT then Native AOT:
  dotnet run -c Release --project benchmarks/EasyEcs.Benchmark -- --filter \
    '*KernelBenchmark.Move2Generated' '*KernelBenchmark.Move3Generated' '*KernelBenchmark.Move4Generated' \
    '*KernelBenchmark.Move2GapsGenerated' '*KernelBenchmark.Move3GapsGenerated' '*KernelBenchmark.StepGenerated' \
    '*KernelBenchmark.IntegrateGenerated' '*KernelBenchmark.GlideGenerated' '*KernelBenchmark.SeekGenerated'
  dotnet run -c Release --project benchmarks/EasyEcs.Benchmark -- --runtimes nativeaot10.0 --filter <same filters>
  ```

  For Native AOT, export `CustomAfterMicrosoftCommonTargets` naming a targets file with
  `<PropertyGroup><IlcInstructionSet>native</IlcInstructionSet></PropertyGroup>` (BenchmarkDotNet 0.15 passes ILC an
  instruction set it refuses and its generated project ignores `Directory.Build.targets`). Run base and head
  alternately, twice; add `--launchCount 6` to the 100k cases if one differs (placement spread above). The NEON
  forms did not change on this branch: the run checks nothing regressed and gives the baseline for moving
  `Masks.Narrow` and the `__y` TBL tables to literals too.

(checked line by line 2026-12-25: 1 written, 1 added [prefabs], 0 obsolete, 4 internal)

## feat-page-faults (backlog Later: fewer page faults on top of huge pages)

Nothing user-visible in the API: `HugePages.Prefault` / `HugePages.Populate` are internal. What a user sees: a
reservation (`Reserve<T..>`, `Reserve(prefab, n)`, `EnsureEntityCapacity`, a large `InitialEntityCapacity`) now commits
its memory at once on Linux (RSS grows at the reservation, not as rows are written); loads, restores, snapshots and
`CreateEntities` are as before.

- **Decision draft: a reservation faults its pages in (Linux)** (en):

  > **Decision.** On Linux 5.14 and later, the arrays a user's reservation sizes (`Reserve<T..>`, `Reserve(prefab, n)`,
  > `EnsureEntityCapacity`, `InitialEntityCapacity`: the tables' columns and entity rows, the entity records, the free-id
  > list) are faulted in at the reservation, one `MADV_POPULATE_WRITE` call per run of 2 MiB windows not yet resident
  > (`mincore`), with 4 KiB and with 2 MiB pages. Arrays a call writes whole as it allocates them (a load, a restore, a
  > snapshot, `CreateEntities`, a move between worlds) are left to the first touch. Elsewhere (other systems, an older
  > kernel, a libc without `madvise`) nothing changes; the first failed call turns it off.
  >
  > **Why.** A reservation is there to pay before the tick that fills it, and with first-touch faults that tick paid
  > them: one trap per 4 KiB page, or one huge page zeroed per 2 MiB, in the middle of a wave of spawns. Faulted in at
  > the reservation, the tick only writes. One call also costs less than a trap per page with 4 KiB pages (128 MiB of
  > memory freed 4 s earlier: 67-68 ms touched, 53 ms populated, PrefaultTouchBenchmark).
  >
  > **Numbers** (PageFaultBenchmark, default job, two rounds, prefault off / on in one binary, 0 B; 4 KiB pages /
  > 2 MiB pages): the tick filling a reservation (Wave: 1M or 16M spawns into a world reserved on memory freed 4 s
  > earlier) at 1M 38.0 → 17.0 and 36.0 → 16.5 ms (2.2x) / 85.7 → 15.9 and 67.0 → 15.8 ms (4.2-5.4x); at 16M 857 → 219
  > and 965 → 218 ms (3.9-4.4x) / 2.52 s → 224 and 221 ms (11.3-11.4x). The reservation itself at 16M 269 → 209 and 275
  > → 209 ms (1.29-1.32x, the populate call against the traps) / 140 → 146 and 286 → 153 ms; at 1M 1.24-1.36x / equal.
  > A reserve-and-fill create at 16M 502 → 452 and 514 → 447 ms (1.11-1.15x) / 876 → 734 and 885 → 731 ms (spread
  > 0.4-0.6 s: the host refaults free blocks, below); at 1M within 5 % either way. Load, Capture and Restore, which do
  > not prefault, equal within their spread. Page faults per op at 16M with 4 KiB pages: Reserve 41.7-44.9k → 31.3k,
  > Wave (its reservation included) 87-91k → 65-68k.
  >
  > **Considered.** Prefaulting every sized array, copies included: a load at 1M with 2 MiB pages 1.04-1.06x slower
  > in two rounds (populating zeroes the whole array before the copy writes it, out of the cache by then; a first-touch
  > fault zeroes each page right before the copy writes it) and nothing to gain, since the same call writes every row.
  > Populating resident memory too: the GC hands most freed large memory back resident, and walking its pages again
  > made creating a reserved 1M-entity world 1.05x slower until resident 2 MiB windows were skipped. Prefault to make
  > huge-page faults cheaper: one call costs what the first touch costs with 2 MiB pages (536-592 ms touched against
  > 572-592 ms populated, 128 MiB freed 4 s earlier); on the reference VM the time is the host's (free page reporting
  > hands free 2 MiB blocks back, the host faults them back), which no guest call avoids. Keeping a disposed world's
  > columns for the next world: allocations halved, page faults unchanged (the GC already reuses that memory resident),
  > creating 1.06x and instantiating 1.08x slower. The GC's settings: the host's choice (`GCRetainVM`, `GCgen0size`
  > change nothing; `GCConserveMemory` and the segments GC fault more and are slower), written up for users.

  zh:

  > **决定。** 在 Linux 5.14 及以上，用户预留所确定大小的数组（`Reserve<T..>`、`Reserve(prefab, n)`、`EnsureEntityCapacity`、
  > `InitialEntityCapacity`：表的列和实体行、实体记录、空闲 id 列表）在预留时预先缺页：对尚未驻留（`mincore`）的连续 2 MiB
  > 窗口各调用一次 `MADV_POPULATE_WRITE`，4 KiB 页和 2 MiB 页都如此。分配后立即被整体写满的数组（加载、恢复、快照、
  > `CreateEntities`、在世界间移动）留给首次访问。其他环境（其他系统、更旧的内核、没有 `madvise` 的 libc）不变；第一次调用
  > 失败即关闭。
  >
  > **原因。** 预留就是为了在填充它的那一帧之前付出代价，而首次访问缺页时这笔代价落在了那一帧：每个 4 KiB 页一次陷入，或每
  > 2 MiB 清零一张大页，发生在一波生成的中途。在预留时预先缺页后，那一帧只剩写入。对 4 KiB 页，一次调用也比每页一次陷入更
  > 便宜（4 秒前释放的 128 MiB 内存：首次访问 67-68 ms，预先缺页 53 ms，PrefaultTouchBenchmark）。
  >
  > **数字**（PageFaultBenchmark，默认作业，两轮，同一程序内关闭 / 开启预先缺页，0 B；4 KiB 页 / 2 MiB 页）：填充预留的那一帧
  > （Wave：向一个在 4 秒前释放的内存上预留的世界生成 1M 或 16M 个实体）1M 时 38.0 → 17.0 和 36.0 → 16.5 ms（2.2x）/
  > 85.7 → 15.9 和 67.0 → 15.8 ms（4.2-5.4x）；16M 时 857 → 219 和 965 → 218 ms（3.9-4.4x）/ 2.52 s → 224 和 221 ms
  > （11.3-11.4x）。预留本身 16M 时 269 → 209 和 275 → 209 ms（1.29-1.32x，一次调用对比逐页陷入）/ 140 → 146 和 286 → 153 ms；
  > 1M 时 1.24-1.36x / 持平。先预留再填充的创建 16M 时 502 → 452 和 514 → 447 ms（1.11-1.15x）/ 876 → 734 和 885 → 731 ms
  > （波动 0.4-0.6 s：宿主重新缺页空闲块，见下）；1M 时上下 5 % 以内。不预先缺页的加载、快照和恢复在波动范围内持平。16M、
  > 4 KiB 页时每次操作的缺页数：Reserve 41.7-44.9k → 31.3k，Wave（含其预留）87-91k → 65-68k。
  >
  > **考虑过的方案。** 所有确定大小的数组都预先缺页，包括复制：2 MiB 页下 1M 的加载两轮都慢 1.04-1.06x（预先缺页在复制写入
  > 之前把整个数组清零，写入时已不在缓存中；首次访问缺页则在复制写入每一页之前才清零它），而且没有收益，因为同一个调用会
  > 写满每一行。连已驻留的内存也预先缺页：GC 交回的大块已释放内存大多仍驻留，再走一遍它的页让创建一个预留的 1M 实体世界慢
  > 1.05x，直到跳过已驻留的 2 MiB 窗口。用预先缺页降低大页缺页的代价：2 MiB 页下一次调用的代价与首次访问相同（4 秒前释放的
  > 128 MiB：首次访问 536-592 ms，预先缺页 572-592 ms）；在参考虚拟机上这段时间属于宿主（空闲页上报把空闲的 2 MiB 块交还宿主，
  > 宿主再把它们缺页回来），客户机的任何调用都无法避免。把已销毁世界的列留给下一个世界：分配减半，缺页不变（GC 已经以驻留
  > 状态复用这些内存），创建慢 1.06x，实例化慢 1.08x。GC 设置：由宿主决定（`GCRetainVM`、`GCgen0size` 没有影响；
  > `GCConserveMemory` 和 segments GC 缺页更多、更慢），写给用户的说明见下。

- **GC settings for large worlds (a users' to-do, performance page "What it costs" or the FAQ; en + zh).** The library
  sets none of them: they are the host's (`runtimeconfig.json` / `DOTNET_*` variables). Measured at 16M entities
  (PageFaultBenchmark, `--dev`, one launch each, the reference VM): the defaults (regions, workstation or server GC)
  are the right choice; `GCRetainVM` changes nothing for a world's arrays (the faults left are not memory the GC
  decommitted); `GCgen0size` nothing (the arrays live on the large and pinned heaps); `GCConserveMemory` (5) makes
  creating, growing, loading and snapshotting a large world 1.2-1.6x slower with 20-65 % more page faults (it compacts
  the large object heap); the segments GC (`GCName=libclrgc.so`) faults three times as much on a load and makes a
  capture 1.5x slower (it releases large segments at once). Say: keep the defaults; a server that creates and drops
  large worlds over and over gets no faults back from GC settings, and `Reserve` is where to pay them up front.
  zh：大型世界的 GC 设置（给用户的说明，性能页"开销"一节或 FAQ）。库不设置其中任何一项：它们由宿主决定
  （`runtimeconfig.json` / `DOTNET_*` 环境变量）。16M 实体实测（PageFaultBenchmark，`--dev`，各一次启动，参考虚拟机）：默认值
  （regions，工作站或服务器 GC）就是最好的选择；`GCRetainVM` 对世界的数组没有影响（剩下的缺页不是 GC 归还的内存）；
  `GCgen0size` 没有影响（数组在大对象堆和固定对象堆上）；`GCConserveMemory`（5）让创建、扩容、加载和快照大型世界慢 1.2-1.6x，
  缺页多 20-65 %（它压缩大对象堆）；segments GC（`GCName=libclrgc.so`）加载时缺页是三倍，快照慢 1.5x（它立即释放大段）。
  结论：保持默认；反复创建和丢弃大型世界的服务器无法靠 GC 设置减少缺页，要提前付出就用 `Reserve`。
- **Wording notes.** Say "faulted in" / "committed at once" (zh：预先缺页 / 立即提交), not "pre-allocated" (the arrays
  were allocated before too). Do not promise faster creation: with 2 MiB pages populating costs what the first touch
  costs; the gain is that the tick filling a reservation pays no fault, and with 4 KiB pages one call is cheaper than a
  fault per page. On the reference VM a huge page faulted from memory freed seconds earlier costs about 8x a 4 KiB
  one (the host's free page reporting, `feat-later-memory`): numbers of 16M creates and loads there are bimodal.
- **Pages.** architecture.mdx + zh, the memory section (with feat-later-memory's huge pages): sized arrays are
  advised (the steps of a doubling are not); a user's reservation's arrays are also faulted in at the reservation,
  skipping resident memory; arrays a load, restore, snapshot or `CreateEntities` writes at once are left to the first
  touch. Guide page on reservations (`Reserve` /
  `InitialEntityCapacity`) + zh: one sentence that a reservation commits its memory at once on Linux, so the tick that
  fills it pays no page fault (link the decision). faq.mdx + zh: "Which GC settings for large worlds?" (the
  bullet above). Changelog (Performance): "a reservation faults its pages in on Linux: spawning into it pays no page
  fault" (link the decision). api.mdx: `Reserve` / `EnsureEntityCapacity` complexity unchanged (O(capacity) for the
  faults, as the first touch was). Roadmap: the backlog item done.

(checked line by line 2026-12-25: 1 written, 1 added [prefabs], 0 obsolete, 2 internal)

## feat-inner-loops (element loops, WP0 + WP2 + WP3) — docs to-dos

- **systems.mdx + zh, vector loops section ("Loops inside a method"):** a [ForEach] method that runs row by row and
  loops over a span or a buffer gets the loop's vector form. What qualifies: `foreach (ref var x in span)` over a
  Span, ReadOnlySpan or DynamicBuffer, `for (int i = start; i < end; i++)` reading its spans only at `[i]`; a body
  that does not leave early, holds no loop and writes the method's variables only as sums, Mins or Maxes
  (`t += x`, `lo = Math.Min(lo, x)`; a float sum needs FloatMode.Fast); the index also read as a value
  (`s[i] = i * 0.5f`); neighbors at constant offsets (`s[i - 1] + s[i + 1]`, |k| <= 64, a span written must not be
  read at another offset); elements of plain values. Also: a batch method's loops over its rows, the body of a lambda
  pass, calls of the type's private static helpers (inlined into the loop, reached from the copy through accessors). Results bit for bit; the loop as written runs the elements left (tail, a vector a lane of which
  would throw). Show "You write / The generator writes" with the Decay method and the generated `__Elements0` call.
  The schedule's loop lines (`DescribeSchedule`: `loop File.cs(L,C): vector (...)` / `scalar (reason)`).
- **dynamic-buffers.mdx + zh:** one paragraph and a link to the section above: a loop over a buffer's span inside a
  [ForEach] method is vectorized; a `for` over two buffers needs the target at least as long as the bound, and a
  neighbor read at i + k needs the span to reach end + k (else the loop as written runs and throws where it would).
  A stencil over one buffer writes into a second one (Smooth: `dst[i] = src[i - 1] + 2 * src[i] + src[i + 1]`).
- **analyzer.mdx + zh, EECS055:** the second message, at the loop's keyword: "This loop of [ForEach] method 'A' runs
  one element at a time, without a vector loop: {reason}" (Info; SimdMode.Off silences it). Examples: a `break`, a
  float sum without FloatMode.Fast, a variable written other than as a sum, a span written and read at another
  offset ("it writes span 's' and reads it at another index ('s[i - 1]'): ... write into another span"), the index
  inside another expression of an index (`s[i * 2]`).
- **api.mdx + zh:** no public API change (no complexity row).
- **performance.mdx + zh:** ElementLoopBenchmark (Decay / Widen, 4 / 64 / 1,024 elements) once synced; add the class to
  `tools/perf/bench.sh --site`.
- **Changelog (New):** "Loops over spans and buffers inside [ForEach] methods run as vector loops"; link systems.mdx.
- **Roadmap:** element loops (inner-loops.md WP2, WP3) shipped: sums, the index, offsets, batch methods, lambda
  passes, private helpers; the Cell form (WP5) next.
- [x] (W6) **VoxelServer page (samples/voxel-server.mdx + zh):** the height map is now a plain loop the generator vectorizes
  (HeightMap.cs); its walkthrough names the form instead of the Vector128 code.
- **Decision D132 (draft, en):** *Element loops share the vector-loop core; the method is copied.* A loop over a
  span inside a method that runs row by row is desugared into a static local function whose ref parameters are the
  elements and translated by the same Kernel as a row loop (each element a lane). The generator copies the method
  into its generated file in place of the UnsafeAccessor (BodyCopy: names qualified, constants inlined, `#line` to the
  user's file so breakpoints and errors land there), with each loop preceded by a NoInlining local function (called when the span holds a whole vector)
  that runs whole vectors and returns the index it stopped at; the loop as written runs the rest. Considered: a copy
  of the compilation with the loop rewritten (costly per keystroke), intercepting the method (interceptors are only for
  lambda passes, D63), an `Element<T>` parameter (declined by the owner). A variable of the method summed in the loop
  is a reduction of the same core folded into the variable when the vectors stop (at a bail, after the vector's own
  lanes are set back); the index read as a value is a lane of indexes; a span read at i + k is a stream of its own
  from its element at index + k (no ref before a span's start, which would point outside its object), guarded per
  offset at run time; aliasing is checked at run time (`__Apart`) rather than proven from roots, so a Slice of one
  buffer written into another Slice of it runs as written. Private static helpers and fields of the method's type are
  reached from the copy through UnsafeAccessor externs. Numbers: ElementLoopBenchmark, HeightMapLoopBenchmark,
  BatchLoopBenchmark.
- **Decision D132 (draft, zh):** *元素循环共用向量循环核心；方法体被复制。* 按行运行的方法中遍历 span 的循环，被改写为静态局部函数
  （元素作为 ref 参数），由与行循环相同的 Kernel 翻译（每个元素一条 lane）。生成器把方法复制进生成文件，替代
  UnsafeAccessor（BodyCopy：名称全限定、常量内联、`#line` 指回用户文件，断点和错误落在用户代码上）；每个循环之前调用一个
  NoInlining 局部函数（span 至少容纳一个完整向量时才调用），按整向量运行并返回停下的位置，剩余元素由原循环处理。考虑过：改写循环后的编译副本（每次按键代价高）、
  拦截方法（拦截器只用于 lambda pass，D63）、`Element<T>` 参数（所有者已否决）。循环中累加的方法变量是同一核心的归约，向量结束时
  （在退出点先还原该向量自身的 lane）折叠进变量；作为值读取的下标是一条下标 lane；在 i + k 读取的 span 是一条独立的流，从
  index + k 处的元素传入（不在 span 起点之前取 ref，那会指向对象之外），每个偏移在运行时检查边界；别名在运行时检查（`__Apart`），
  不从根推导，所以同一 buffer 的一个 Slice 写入它的另一个 Slice 时按原循环运行。方法所在类型的私有静态辅助方法和字段通过
  UnsafeAccessor extern 从副本访问。数字：ElementLoopBenchmark、HeightMapLoopBenchmark、BatchLoopBenchmark。
- **Numbers for D132 (ElementLoopBenchmark, 10k entities, this machine, round 1 after the inlining fix, round 2 within 0.05; ratio to
  Scalar):** Decay 4 / 64 / 1,024 elements: Generated 1.07 / 0.42 / 0.27, HandWritten 1.05 / 0.37 / 0.29. Widen
  (int to long across two buffers): Generated 1.00 / 0.69 / 0.62 of WidenScalar, HandWritten 1.41 / 0.75 / 0.67.
  Before the fix the 4-element cases cost 1.19-1.23x: the copy was NoInlining while the method's small body inlines
  into its job through the accessor. The copy now takes the accessor's inlining, the vector form is a NoInlining root
  called only for a span of a whole vector. D132 says so (the rule: a copy of user code inlines as the code would).
- **Generator cost (GeneratorBenchmark, base c2beddf against this branch, two interleaved rounds):** level. Cold
  906 / 961 -> 913 / 971 ms (one namespace: 938 / 922 -> 938 / 938), EditMethodBody 574 / 555 -> 555 / 513 ms
  (516 / 561 -> 541 / 531), CompileAndAnalyze 5,738 / 5,562 -> 5,678 / 5,725 ms (7,607 / 7,326 -> 7,508 / 7,182);
  allocations within 0.4 %. Methods without loops pay one syntax walk for a loop keyword.
- **Numbers for D132, WP2 rest + WP3 (this branch at 9f89ff8, one round; ratio to the loop as written, SimdMode.Off):**
  10k entities, 4 / 64 / 1,024 elements: SumInts Generated 1.08 / 0.46 / 0.33 (HandWritten 1.22 / 0.55 / 0.43);
  SumFloats (FloatMode.Fast) 1.03 / 0.34 / 0.09 (HandWritten 0.91 / 0.33 / 0.11); Smooth (three neighbors, int to
  long) 1.05 / 0.64 / 0.74 (HandWritten 1.03 / 0.71 / 0.70; 1,024 is memory-bound: 120 MB per pass); Decay
  1.02 / 0.41 / 0.36; Widen 0.92 / 0.76 / 0.62. HeightMapLoopBenchmark (1,000 chunks): Generated 0.020 of the plain loop,
  HandWritten (the sample's old Vector128 loop) 0.029. BatchLoopBenchmark (100k rows): a batch method's loop
  Generated 0.21, the method for one row 0.21. 0 B everywhere. A first round before 9f89ff8 had SumInts at 64
  elements at 1.25x of the loop as written: the sum's lanes were folded lane by lane through the variable's ref
  (a variable-index extract of a Vector512 per lane); one horizontal Sum fixed it (0.46). The second round of the
  loop classes did not run: the bench lock was held by other agents' runs past the 2 h limit twice.
- **Generator cost after WP2 rest + WP3 (GeneratorBenchmark, base bad2017 two rounds, head one round):** level.
  Cold 913 / 876 -> 872 ms, CompileAndAnalyze 7,463 / 7,038 -> 6,958 ms, EditMethodBody 510 / 491 -> 519 ms,
  EditMethodBodyIde 91 / 70 -> 70 ms, EditUnrelatedFile 556 / 523 -> 473 ms; allocations within 0.4 %.

(checked line by line 2026-12-25: 2 written, 2 added [dynamic-buffers, vector-loops], 0 obsolete, 9 internal)

### WP5: cell methods (`Cell<TCell, TTile>`, the shader form) — docs to-dos

- **guide/performance/grids + zh, new section "One cell at a time" (before the hand-written `Load128` loops, which become the
  fallback for what a cell cannot say):** a `[ForEach]` method taking `Cell<TCell, TTile> w` and `out TOut next`
  computes one cell: `w.Value`, `w[dx, dy, dz]` with constant offsets within the shape's halo, `w.X` / `w.Y` / `w.Z`,
  other parameters (components of the tile's entity, singletons, values). The out cell is the entity's
  `DynamicBuffer<TOut>` at the same place (sized by the pass). The generator writes the pass: the halo exchanged, the
  rows the offsets read walked (the quiet rows get what the method computes from zeros, exact for any body; reading
  X, Y or Z walks every row), each row a vector loop (Vector512, Vector<T>, Vector128: a byte row of 16 is one
  Vector128), the method itself on cells the vector loop cannot take. Results bit for bit those of the method cell by
  cell. "You write / The generator writes" with the 9-point blur (TileBenchmark's CellBlurSystem) and Life in bytes;
  the schedule line (`loop Step: a tile per entity; cells of 'w': vector (...; offsets (-1,0,-1) ...)`). Pitfalls: an
  offset past the halo throws when the pass starts; `out` of the cell type the method reads is EECS059 (write a second
  buffer and commit, as the tile steps do, or step the tile by ref); a cell handed to a helper or read at a variable
  offset runs cell by cell (EECS055 says why).
- **analyzer.mdx + zh:** EECS055 / EECS056 on a cell method (the reasons: the cell used other than at constant offsets,
  a parameter by ref, what the body computes); EECS059 and EECS073 cover a cell parameter as a tile parameter.
- **api.mdx + zh, complexity rows:** `Cell<TCell, TTile>`: `Value`, the indexer, `X` / `Y` / `Z` O(1) (the pass: O(rows
  read x Width / lanes) per tile). The EditorBrowsable(Never) members (`Offset`, `Check`, `Width`, `Depth`, `Height`,
  `Count`, `Blank`, the constructor) are generated code's. (api: done)
- **performance.mdx + zh:** TileStencilBenchmark's Blur9_Cell / Laplacian_Cell against _Tile / _Hand / _Columns, and
  TileActiveBenchmark's Cell against AlwaysOn, once synced.
- **Changelog (New):** "A [ForEach] method can compute one cell of a tile (Cell<TCell, TTile>); the generator writes the
  stencil's vector loop"; link guide/performance/grids. **(Performance):** element loops no longer load what they only write; byte
  lanes compare saturated sums (Life's neighbor count) in byte lanes.
- **Roadmap:** the Cell form (inner-loops.md WP5) shipped; WP5b (per-tile results, several inputs and outputs, the
  voxel water as cells) next.
- **README "What's new":** cell methods, one line with the blur.
- **Decision D77 rewritten (draft, en):** *Stencils are written one cell at a time; the generator writes the loop.* A
  `[ForEach]` method taking `Cell<TCell, TTile>` and an out cell is read as an element loop over a tile's row (each
  constant offset a stream from the padded row, the out cell a written stream, X the index's lanes) and translated by
  the vector-loop core, so the hand-written `Load128` stencil is no longer the fast form. D77's three objections are
  answered: byte promotion by Kernel.Narrow's intervals (a count of eight byte neighbors is followed as its saturated
  lanes, exact against constants below 255); the row's width by emitting every width with constant guards (a byte row
  of 16 runs one Vector128 iteration); per-row summaries are WP5b's per-tile results. The quiet rows get what the
  method computes on a texture of zeros (`Cell.Blank`), exact for any body. The row's loop is inline in a NoInlining
  pass per method: as a local function it was not inlined (more than the 32 locals the JIT inlines) and cost a call
  per row. Considered: a `Cell` parameter per row (no gain over the element loop), an f(0) = 0 assumption for the
  skipped rows (wrong for a body with a constant term), a routine per width (still over 32 locals for Life). Numbers:
  TileStencilBenchmark, TileActiveBenchmark.
- **Decision D77 rewritten (draft, zh):** *模板按一个格子写，循环由生成器写。* 带 `Cell<TCell, TTile>` 和 out 格子参数的
  `[ForEach]` 方法被读作瓦片一行上的元素循环（每个常量偏移是从带光环的行开始的一条流，out 格子是一条写入的流，X 是下标的通道），
  由向量循环核心翻译，所以手写的 `Load128` 模板不再是快的写法。D77 的三条异议都有了答案：byte 提升由 Kernel.Narrow 的区间处理
  （八个 byte 邻居的计数按饱和通道跟踪，和 255 以下的常量比较时结果精确）；行宽由按常量条件生成每种宽度解决（16 个 byte 的一行
  只跑一次 Vector128）；每行汇总是 WP5b 的每瓦片结果。跳过的安静行得到方法在全零纹理（`Cell.Blank`）上算出的值，对任何方法体都精确。
  行的循环内联在每个方法一个的 NoInlining 遍历里：写成局部函数时 JIT 不内联它（局部变量超过 JIT 内联的上限 32 个），每行多一次调用。
  考虑过：每行一个 `Cell` 参数（比元素循环没有收益）、假设 f(0) = 0 跳过安静行（方法体有常数项时出错）、每种宽度一个函数（Life 仍超过
  32 个局部变量）。数字：TileStencilBenchmark、TileActiveBenchmark。
- **Numbers for WP5 (pending):** the run of TileStencilBenchmark (Blur9 / Laplacian: _Cell against _Tile, _Hand,
  _Columns), TileActiveBenchmark (Cell against AlwaysOn), ElementLoopBenchmark's second round and GeneratorBenchmark's
  head round waited 1 h 40 min on the bench lock (other agents' rounds) and was stopped at the 2 h limit before it
  started. Tier1 of the blur's pass (checked with DOTNET_JitDisasm): per row one zmm load and eight vaddps from memory,
  a vmulps and a store, no call; Life's row one Vector128 iteration, a vpaddusb chain and three vpcmpeqb.

(checked line by line 2026-12-25: 3 written, 2 added [grids, analyzer], 0 obsolete, 5 internal)

#### A cell method stepping its tile (merged here from its own section, 2026-11-07)

- **guide/performance/grids + zh ("One cell at a time"):** an `out` parameter of the driving cell's own type (`Cell<Heat, Plate> c,
  out Heat next`) steps the tile, Jacobi ping-pong: the pass writes each row into the tile's second buffer and swaps
  the two after the pass (O(1) per tile), so there is no `NextHeat` buffer and no commit system. Skipped rows come out
  zero from the swap; a method whose blank value is not zero writes them. "You write / The generator writes" shows
  the method and the schedule line ("steps the tile of 'c' (its second buffer swapped in)"). Not with [GaussSeidel],
  a second step out, another ref tile, Slices, [EntityMethod] or [Consume] (EECS115 says which).
- **guide/help/analyzer (EECS116) + zh:** EECS116 now also reports a commit after a cell method; its message says "write
  the cell's next value as 'out {cell} {name}'", and the code fix rewrites the out type and `new TNext(...)` to the
  cell's type, deleting the commit and TNext (offered when the cell type has a public constructor of the same
  parameter types, or the value is `default`).
- **guide/help/analyzer (EECS059) + zh:** an `out` of the driving cell's own type is the step form, no longer EECS059.
- **guide/help/analyzer (EECS055) + zh, guide/performance/vector-loops:** lanes four times as wide (byte cells beside float cells, a
  byte beside an int) stay scalar; the reason says "widen the byte to 2-byte lanes, or split the method so each takes
  lanes of one size".
- **decisions.mdx + zh:** the cell step (why `out TCell` of the driver's type, considered: an attribute, a ref cell);
  `TileLayout.Copy`'s runs under 16 bytes as one or two words, tried and reverted (no change to the exchange in
  TileExchangeBenchmark, two rounds, and Laplacian_Tile / Blur9_Cell slower in TileStencilBenchmark; cause in the
  WP5 hand-back). The exchange's lookups inlined, tried and rejected: `[AggressiveInlining]` on `Tile.Of` (h1), and
  on `Of` and `LoadPlane` (h2), against two base rounds: Halo2 at side 512 / 1 thread 106 and 104 ms on base, 96 (h1)
  and 107 ms (h2); Laplacian_Cell 290 and 311 ms on base, 308 and 320 ms; Laplacian_Columns 237 and 243 ms, 255 and
  254 ms; rows that allocated (1 to 672 B). No win inside base's own spread: the exchange's cost per tile (about
  185 ns in cache, 362 ns past it) is the neighbors' memory, not the calls. LoadFaces / LoadAny (too many locals) are
  off the 2D path these rows take, so splitting them to the inliner's budget would change none of them.
- **samples / benchmarks pages:** TileBenchmark's CellBlur / CellWave / CellLife are the step form (no NextWarmth, no
  commit); performance page rows for Cell move with them.
- **#157 Tile Load512 (api.mdx + zh, guide/performance/grids + zh, guide/help/analyzer EECS120 + zh):** `TileCursor.Load512<TLane>`,
  the column walk's `col.Load512` and `col.Store(Vector512<TLane>, into)` beside Load128 / Load256 / LoadVector (the
  type row at api.mdx:76 and the complexity row at :266 name them; one unaligned load, two 256-bit halves without
  Vector512); a column loop of Load512 is checked once like the others (EECS120's description lists it); the tiles
  page's walk by `Columns(16)` with Load512 for rows of 16 floats, behind `Vector512.IsHardwareAccelerated` with the
  128-bit walk otherwise (TileStencilBenchmark.Blur9_Columns512). Verdict and numbers: the backlog's #157 row.
- **decisions.mdx + zh (the halo read in place):** a 2D cell pass of a cross stencil (every shift along x on the cell's
  own row) reads its halo from the neighbors' buffers, shifting the vectors that cross a row's ends in registers; box
  stencils copy it into the texture. Why, considered and numbers: docs/plans/designs/inner-loops.md WP5 ("The halo read in
  place"). why-fast / guide/performance/grids pages: one sentence where the exchange is described; the schedule line says "its halo
  read in place where the shape allows".
- **performance page:** TileStencil's Laplacian_Cell moves with it (bench sync); Blur9_Columns512 joins the stencil
  table where the page lists the Columns forms.

(checked line by line 2026-12-25: 5 written, 2 added [decisions], 0 obsolete, 2 internal)

### LaneMath at 128 bits (Vector128 forms of the generated loops' math) — docs to-dos

- **api.mdx + zh:** no rows. LaneMath is `[EditorBrowsable(Never)]` (generated code calls it, a method never does), so
  ApiDocs leaves it out of the reference and api.mdx lists none of its members; the new `Vector128` overloads follow
  the same rule. Nothing to add unless the class becomes public API.
- **guide/performance/grids + zh ("One cell at a time"):** a cell row of 16 bytes (4 ints or floats, 16 bytes) now runs its Vector128
  loop also when the method divides integers (the quotient through doubles: AVX widens 4 lanes into one Vector256 of
  doubles, one vdivpd, vcvttpd2dq back) or, under FloatMode.Fast, calls Sinh / Cosh / Tanh / Log10 (4 lanes as one
  Vector256 of doubles, one Exp or Log). An out cell of a struct of several fields still has no Vector128 loop (its
  store goes through Interleaved, which has Vector<T> and Vector512 forms only): such a narrow row runs at Vector<T>
  width or cell by cell, which the schedule line says ("Vector512 or Vector<T> per row", no "Vector128").
- **Changelog (Performance):** "Cell rows of 16 bytes vectorize integer division and FloatMode.Fast's hyperbolic
  functions and Log10 at 128 bits."
- **Decision (draft, en), under D77 or the vector-loop math decision:** *LaneMath has Vector128 forms; with AVX they
  widen into one Vector256 of doubles.* The Vector128 copy of a cell row was dropped whenever the text called LaneMath,
  so a row of 4 ints that divides ran cell by cell on AVX2. The forms convert int lanes with vcvtdq2pd ymm and
  truncate with vcvttpd2dq (AVX2 has no long-to-double conversion: the path through longs, which the Vector<T> and
  Vector512 forms take, would be emulated there); unsigned lanes are biased by 2^31 into the signed range, and their
  quotient truncated (vroundpd) before the bias comes off. Without AVX (Arm64) they go through longs, which Arm64
  converts natively. Tier1 under DOTNET_EnableAVX512=0: the signed row is vcvtdq2pd, vdivpd, vcvttpd2dq, no call; the
  float functions call .NET's ExpDouble once per 4 lanes (the wider loops of the same pass inline theirs: the method's
  inline budget is spent by its third copy of Exp, a JIT limit), against four MathF calls cell by cell.
- **Decision (draft, zh):** *LaneMath 有 Vector128 形式；有 AVX 时扩成一个 Vector256 的 double。* 以前 cell 行的文本一调用
  LaneMath 就不生成 Vector128 副本，所以 AVX2 上 4 个 int 一行的除法逐格计算。新形式用 vcvtdq2pd ymm 转换 int 通道、vcvttpd2dq
  截断回去（AVX2 没有 long 到 double 的转换，Vector<T> 和 Vector512 形式走的 long 路径在那里是模拟的）；无符号通道先偏移 2^31
  进有符号范围，商先截断（vroundpd）再去掉偏移。没有 AVX 时（Arm64）走 long，Arm64 原生转换。DOTNET_EnableAVX512=0 下的 Tier1：
  有符号的一行是 vcvtdq2pd、vdivpd、vcvttpd2dq，没有调用；浮点函数每 4 个通道调用一次 .NET 的 ExpDouble（同一遍历里更宽的循环会
  内联它们的 Exp：方法的内联预算被第三份 Exp 用完，这是 JIT 的限制），逐格则是四次 MathF 调用。
- **Found, not done here:** a Vector128 form of Interleaved (the stores of an out struct of several fields) would give
  narrow rows writing such structs their 128-bit loop; Interleaved has 87 helpers, a package of its own.

(checked line by line 2026-12-25: 0 written, 2 added [decisions], 0 obsolete, 4 internal)

### WP5b (cell methods: several cells, results per tile, X in narrow lanes, the voxel water) — docs to-dos

- **guide/performance/grids + zh ("One cell at a time"):** a cell method takes several `Cell<,>` inputs of one tile type (the
  first drives the walk, the others are sampled: `ExchangeHalo(mask: false)`) and several out cells; cells of two tile
  types report EECS115. A row the walk skips is proved: the generator evaluates the method with the driving cells at
  0 and everything else unknown, and skips the row (filling what the method gives there) only when every out cell
  comes out a constant and every result field keeps its start; the schedule line says "rows of 'w': blank rows proved
  constant" or "every row: <reason>". What is not proved: a float multiplied by a sampled or unknown value (NaN times
  0), a choice that depends on a sampled cell with different arms.
- **guide/performance/grids + zh, results per tile:** `ref Reduce<T>` with `T` a component of the tile's entity (`[Sum]` / `[Min]` /
  `[Max]` fields): it starts at `T.Identity` per tile, the rows' lanes fold into it, the pass writes it once through
  `Mut<T>` (stamped). Outside a cell method a `Reduce<T>` of a component reports EECS002. Fields of a narrow row are 1
  or 2 bytes (a byte row sums into `ushort` fields: the voxel water's `FlowTally`); a Max kept by the proof needs the
  type's smallest value as its "nothing" (`short.MinValue`), not 0.
- **guide/performance/grids + zh, X in narrow lanes:** a byte or two-byte row reads `c.X` in its lanes (compared, added, cast to
  short) while the row's cells fit the lanes (Width up to 256 for bytes); a wider row runs cell by cell, checked by a
  constant the JIT folds.
- **api.mdx + zh:** `Reduce<T>`'s constraint is `IReduction<T>` (was the singleton marker too): the complexity row is
  unchanged; the reference page regenerates from the XML doc (zh/reduce.xml updated).
- **guide/help/analyzer (EECS002):** a `ref Reduce<T>` of a component outside a cell method.
- **samples/voxel-server.mdx + zh, README of the sample:** nothing: the port did not land (Numbers), Flow.cs stays
  the hand-written shader.
- **Changelog (New):** "Cell methods take several cells and out cells, a result per tile (`ref Reduce<T>` of the
  tile's component), and skip rows proved blank; X vectorizes in byte rows."
- **Numbers:** the port did not ship (docs/plans/designs/inner-loops.md WP5b (5) verdict): C after the per-field fold equals B
  (Flow as written exchanging every layer of every chunk), 2.6-3.6x A in the steady state. decisions.mdx + zh: a record
  "The voxel water stays hand-written" with that table and its cause (the sampled cells exchanged over every layer; the
  range from the user's summary is the open question for the owner); roadmap: the range under "Planned" if the owner
  takes it.
- **decisions.mdx + zh (a Reduce<T>'s fold, 9feb02e):** after a vector loop each field of the result folds on its
  own (a sum as the lanes' horizontal sum, a Min / Max lane by lane), since T.Combine is proven field by field;
  Combine per lane cost a call per lane with the accumulators spilled (the cell pass of the voxel water 26.1 -> 7.9 ms
  at full optimization). guide/performance/threading#reductions (and guide/performance/vector-loops, where Reduce<T>'s vector loop is described) + zh: one sentence.
- **performance or faq + zh (warm start):** a server's first seconds run code still tiering: the VoxelServer probe's
  water 46 ms over the 500 ticks after tick 900 (about 1 s in) against 1.4 ms after tick 9,000, about 10,000 methods
  going Tier0 -> Instrumented Tier0 -> Tier1 on one background compiler; what a user can set (ReadyToRun, TieredPGO,
  TieredCompilation) and what it costs; AggressiveOptimization on generated passes not adopted (the core code they
  call still tiers; the steady state loses PGO). Numbers from a BenchmarkDotNet run, not the probe.

(checked line by line 2026-12-25: 4 written, 3 added [grids, changelog, faq], 0 obsolete, 3 internal)

#### ITileLayers: a cell pass bounded to the layers a component gives (merged here from its own section, 2026-11-07)

The name was approved by the owner (2026-11-04, through the lead): `ITileLayers` with `From` / `To`, taken by a cell
method as `in T` of a component of the tile's entity.

- **guide/performance/grids.mdx + zh ("Tall tiles: layers" and "One cell at a time"):** a cell method takes `in TLayers` of a
  component implementing `ITileLayers` (From, To): its pass exchanges every cell input over those layers only (with
  their halo layers) and walks them; the rows outside get what the method computes on blank cells, as skipped rows do,
  so the layers must hold every row whose stencil reads a cell that is not zero (the tile's own, the neighbors' beside,
  the layers the stencil reaches up and down). Clamped to the tile; From above To exchanges nothing and fills every row.
  The example: TileLayersBenchmark's Band (the voxel water stays as written: inner-loops.md WP5b). The "Costs" table
  row "ExchangeHalo() of every layer" gains the cell form's answer. The schedule line says "layers of 'x'".
- (merged: "Sweep 2026-11-07", item S5) **glossary.mdx + zh:** "Tile layers (ITileLayers)": the layers a cell pass covers; zh 瓦片的层范围 (`ITileLayers`), the
  glossary of tools/docs/ApiDocs/zh/README.md gains it too.
- **decisions.mdx + zh:** a record "A cell pass bounded by a component's layers": why a component and not an attribute
  or a callback (the range is per tile and comes from the user's summary, often its neighbors' too: a system computes
  it with the tools it already has, Lookup and Beside; the pass reads two ints), why only where rows may be skipped
  (the rows outside are filled as skipped rows), the name (extends `ExchangeHalo(from, to)`; MPI's subarray and
  Halide's bounds name boxes, not layers; ITileRange vaguer, IActiveLayers clashes with the active rows), and the
  numbers: TileLayersBenchmark (Whole against Layers) and the voxel water (docs/plans/designs/inner-loops.md WP5b).
- **guide/help/analyzer.mdx + zh:** EECS123 (Warning): a cell method's ITileLayers that cannot bound its pass (it reads its
  place, takes several cells or has a result per tile, and what it computes on a blank row is not proved): every layer
  runs; the reasons as the message gives them. EECS026 does not report the layers' parameter (the pass reads it).
- **api.mdx + zh:** ITileLayers (From, To: O(1), read once per tile by the pass); the reference page regenerates
  (tools/docs/ApiDocs/zh/itilelayers.xml).
- **Changelog (New) + README "What's new":** "A cell method bounds its pass to the layers a component gives
  (`ITileLayers`): the halo and the walk cover those layers only." Link grids#layers.
- **performance page:** TileLayersBenchmark and TileTallyBenchmark join the tiles' table once synced.
- **guide/performance/grids.mdx + zh ("One cell at a time", results per tile):** a result per tile keeps its lanes across the
  tile's rows and folds once after the walk ("What it costs": a count is summed in lanes of the field's width; the
  hand-written popcount of a row's mask is still cheaper, TileTallyBenchmark Hand against Cell).
- **decisions.mdx + zh (with D133's cell record):** the fold per tile, not per row: why (a row of a voxel chunk is one
  vector; 18 accumulators started and folded per row cost more than the row), why exact (integer sums wrap, Min / Max
  in any order, float sums only under FloatMode.Fast), what it does not cover (bails, paired chains), the numbers
  (TileTallyBenchmark base / head, the water probe 2.71-3.07 -> 1.62-1.77 ms).

(checked line by line 2026-12-25: 5 written, 3 added [decisions, grids], 0 obsolete, 1 internal)

### WP1 step 1 (inline arrays not read as one lane) — docs to-dos

- **Changelog (Fixes) + zh:** "A [ForEach] method over a component holding an `[InlineArray]` beside other fields no
  longer runs a vector loop that read its rows at the wrong size; it runs row by row, and EECS055 (Info) says why."
  Link guide/performance/vector-loops. analyzer.mdx + zh: the reason in EECS055's list of inherent reasons.

(checked line by line 2026-12-25: 0 written, 0 added, 1 obsolete, 0 internal)

## feat-aot-tables (backlog Later: Native AOT, no class-initialization check per iteration for a loop's tables)

Nothing in the API changes. What a user sees: a Native AOT program published without `IlcInstructionSet` (ILC's
default x64 baseline, no AVX) runs masked vector loops and `Maybe<T>` loops faster; `native` / `x86-64-v3`
programs and the JIT are unchanged (their loops were already free of the check since feat-later-memory).

- **Decision draft: the x64 128-bit lane masks as vectors of literals; the masks stay literals in place, not a local
  before the loop** (en; extends the feat-later-memory draft "x64 permute tables and lane masks as vectors of
  literals", merge the two into one record):

  > **Decision.** On x64 every lane mask of the vector loops is a vector of literals, the 128-bit one included
  > (`Vector<T>` of 16 bytes: x64 without AVX, which is Native AOT's default x64 baseline). ARM64 keeps its static
  > readonly masks, TBL tables and `fixed` NEON loads and stores, so its loops are unchanged. The literal stays in
  > place: reading the mask into a local before the loop was measured and was not faster.
  >
  > **Why.** ILC compiles every loop before any class is initialized and cannot preinitialize a static readonly
  > vector built by code, so a loop reading one checks the class on every iteration and spills its vectors around
  > the helper call. Without `IlcInstructionSet`, ILC targets x64 without AVX: `Vector<T>` is 16 bytes there and the
  > generated loops run their 128-bit form, whose lane masks were still such a static. Step's masked loop was 85
  > instructions with 9 stack accesses per vector, 74 and 1 with the literal; Optional reads presence masks on every
  > vector, 75-77 instructions and 14-18 stack accesses before, 63-64 and 3 after. Under the JIT nothing changes:
  > Tier1 folds an initialized static readonly vector into a constant, and its listings are identical.
  >
  > **Numbers** (KernelBenchmark Generated, default job, two rounds, head / base, 0 B): Native AOT without AVX
  > (`x86-64-v2`) Optional 0.70 / 0.70 at 1,000 entities and 0.72 / 0.68 at 100,000, Holes 1.01 / 0.94 and
  > 0.97 / 0.88; the other cases within the runs' spread (a six-launch rerun of Share and Move2 at 100,000,
  > the two that read above 1.05 in one round: 1.00 and 0.98). Native AOT `native` and the JIT (AVX-512): identical loops,
  > within the spread.
  >
  > **Considered.** The mask read once into a local before the masked loop (the other fix for the check): one
  > constant load less per vector, but a register held for the loop, which at 128 bits (16 xmm registers) adds spills;
  > not faster than the literal over the two rounds (Holes 0.97 / 0.88 and 0.99 / 0.93 at 1,000 / 100,000 against the
  > literal's 1.01 / 0.97 and 0.94 / 0.88; Step 100,000 1.04 / 0.95 against 0.97 / 0.89). Tables passed in before the loop for the permutes: no change per
  > vector (D126, each two-source permute overwrites an operand). The NEON tables as literals: left until the owner's
  > M4 measures them (the M4 bisect of 2026-10-29).

  zh:

  > **决定。** x64 上向量循环的通道掩码全部是字面量向量，128 位的也一样（`Vector<T>` 为 16 字节：没有 AVX 的 x64，
  > 也就是 Native AOT 默认的 x64 基线）。ARM64 仍用静态只读掩码、TBL 表和带 `fixed` 的 NEON 加载与存储，它的循环不变。
  > 字面量就地使用：在循环前把掩码读进局部变量的写法测过，并不更快。
  >
  > **原因。** ILC 在任何类初始化之前编译所有循环，并且无法预初始化由代码构造的静态只读向量，所以读取这种向量的循环
  > 每次迭代都检查类是否已初始化，并在辅助函数调用前后溢出向量寄存器。不设 `IlcInstructionSet` 时，ILC 的目标是没有
  > AVX 的 x64：这时 `Vector<T>` 为 16 字节，生成的循环走 128 位形式，而它的通道掩码当时还是这种静态字段。Step 的掩码
  > 循环每个向量 85 条指令、9 次栈访问，改成字面量后是 74 条和 1 次；Optional 每个向量都读存在掩码，之前 75-77 条指令、
  > 14-18 次栈访问，之后 63-64 条和 3 次。JIT 下没有变化：Tier1 会把已初始化的静态只读向量折叠成常量，前后的反汇编相同。
  >
  > **数字**（KernelBenchmark 的 Generated 用例，默认作业，两轮，新版 / 基线，0 B）：没有 AVX 的 Native AOT
  > （`x86-64-v2`）下 Optional 在 1,000 实体时 0.70 / 0.70，100,000 时 0.72 / 0.68；Holes 1.01 / 0.94 和 0.97 / 0.88；
  > 其他用例在波动范围内（Share 和 Move2 在 100,000 时有一轮高于 1.05，各跑六次复测为 1.00 和 0.98）。Native AOT `native` 和 JIT（AVX-512）：循环相同，在波动范围内。
  >
  > **考虑过的方案。** 在掩码循环前把掩码读进局部变量一次（消除检查的另一种办法）：每个向量少一次常量加载，但整个
  > 循环要占一个寄存器，在 128 位（16 个 xmm 寄存器）下会增加溢出；两轮合起来没有比字面量快（Holes 在 1,000 / 100,000 时
  > 0.97 / 0.88 和 0.99 / 0.93，字面量是 1.01 / 0.97 和 0.94 / 0.88；Step 100,000 时 1.04 / 0.95，字面量是 0.97 / 0.89）。为置换在循环前传入表：每个向量没有变化
  > （D126，双源置换会覆盖一个操作数）。NEON 的表也改成字面量：等所有者的 M4 测过再定（2026-10-29 的 M4 二分）。

- **Pages.** faq.mdx + zh, "Native AOT" answer: publishing without `IlcInstructionSet` runs the 128-bit loops (no
  AVX); still recommend `native` or a level (`x86-64-v3`, `x86-64-v4`), and say the default baseline no longer pays a
  per-vector check. guide/production/hosting.mdx + zh, the Native AOT paragraph: the same sentence. Changelog (Performance):
  "Native AOT without AVX (the default x64 baseline): loops over optional components and masked rows up to 1.4x
  faster" (link the decision). Roadmap: the backlog item's x64 half done, ARM64 waits for the M4 run.
  architecture.mdx + zh (vector loops section, if it names the tables): x64 constants are literals, ARM64's are
  statics initialized at module load. api.mdx: nothing (internal; complexities unchanged).
- **M4 run (owner): no change expected on ARM64.** The command is under the backlog item; the NEON loops are the same
  code before and after.

(checked line by line 2026-12-25: 1 written, 0 added, 0 obsolete, 2 internal)

## feat-later-accumulate (backlog Later: `[Accumulate]` users that do not conflict; #157 the #138 recommendations)

- decisions.mdx + .zh: a record "A parallel pass over at most 64 rows of one table runs uncut" (527d840): one chunk
  whatever the rows cost (chunks are multiples of 64 rows from a word's first row, each table its own), run on a copy
  of the job and merged as the cut pass merges it, so results and bits are unchanged; SystemDispatchBenchmark
  ParallelPasses 0.40x, 0 B. Considered: a fallback below one chunk of the default size (1,024 rows) — refused,
  heavy rows would never be timed and never split (the cost is learned on one chunk).
- decisions.mdx + .zh: `RowFilter.Mode`'s short path for plans that only require components (7955c6a): Plain and
  WithOnUpdate about 5 % faster, ParallelPasses a further 11 %.
- decisions.mdx + .zh (dropped, with numbers): a stage run alone entered with plain stores (a wash: four uncontended
  locked adds against 650-850 ns a stage); per-participant timestamps in wide runs (slower: the claims' contention
  counted as work keeps the runner waking helpers for light stages, ParallelStage 0.72 -> 1.33-1.39 us). Roadmap
  "Dropped" names both.
- decisions.mdx + .zh: `[Accumulate]` users sharing a stage not built (owner-review.md entry): no stage of the
  VoxelServer or the battle server is lost to a total; the serial stages are systems that run alone.
- decisions.mdx + .zh (dropped, owner 2026-11-03): no row-mask parameter for a batch `[ForEach]` method (`ulong rows`
  or a `RowMask` struct). The method for one row is the form that gets masks (`IForEachMasked` in the generated vector
  loop) and EECS103 rewrites a hand-written vector loop into it. What would reopen it: a batch method whose hand loop
  the generator cannot vectorize, measured against its per-row twin under a sparse filter. Roadmap "Dropped" names it.
- guide/performance/threading#parallel-foreach-methods (where a parallel pass's cost is described) + zh: a parallel `[ForEach]` over a small table
  costs about a serial pass (no chunking below 64 rows in one table).

(checked line by line 2026-12-25: 1 written, 1 added [decisions], 0 obsolete, 4 internal)

## feat-later-research (#159 remainder: HPC, vLLM, database, low-latency and allocator ideas)

No user-visible change (the one core change was reverted), so no changelog, migration or guide entry. Records:

- decisions.mdx + .zh (dropped, with numbers; text in borrowed-ideas.md "#159 remainder"): padding the chunks'
  `Emit<T>` lists apart (false sharing): a wash, EmitParallel 100,000 0.96x / 1.11x across two rounds with the
  controls moving as much; the cause measured: the pooled lists are 56 bytes, so one pair in 16 shared a line.
- Superseded (owner, 2026-11-07, ledger C13): the core's unmanaged columns are not dropped; they move to mimalloc
  (backlog C19, `native-columns.md`). Its record is written when C19 ships, with this research (glibc's malloc 1.4x
  slower at 1M rows and 2.4x at 4M, 3-6x the page faults) as the reason `NativeMemory` alone was not chosen.
- D22 / D125 (or the record that describes the runner): name the ideas the runner already holds under their field
  names for readers who search them (busy-poll with a spin budget, padded claim cursor, morsels), and say that the
  helpers' queue counter sharing a line with its gate is under 1 % (owner-review.md).
- roadmap.mdx + .zh "Dropped": the two records above; value zone maps (no write hook: a `ref` write leaves a block's
  bounds stale) and dictionary encoding of keys (`IDirectMapped<TKey>` is the dense key) with their reasons.
- benchmarks page or performance page (if it lists prototypes): `NativeColumnsBenchmark` is an A/B-only class, not for
  the site.

(checked line by line 2026-12-25: 1 written, 1 added [decisions], 1 obsolete, 2 internal)

## feat-generated-members (`[Tile]`, `[UniqueKey(SlotsPerAxis)]`, `[MinBy]` / `[MaxBy]`; finish-scan.md 1, 4, 5)

New public API: `TileAttribute` (Width, Depth, Height, Faces, Halo, Neighborhood, Boundary), `UniqueKeyAttribute.SlotsPerAxis`,
`MinByAttribute`, `MaxByAttribute`. New rules EECS124 (Error: a tile the generator cannot complete, a 2D `(X, Y)` key
included), EECS125 (Info + fix: a tile's shape or `Beside` written by hand), EECS126 (Error: a window that is not a
power of two, too many slots, or a key without axes), EECS127 (Info + fix: a hand-written `Slots` / `SlotOf`). EECS064,
EECS065 and EECS068 extended. Nothing breaks: a hand-written tile, window or reduction still compiles; a type that
declares `ITile<TKey>` and writes no `Beside` now gets one inferred (it was CS0535).

- guide/performance/grids.mdx + .zh: every tile declaration (HeatPlate `:45`, GasCube `:271`, LifePlate `:352`, the others)
  as `[Tile(...)] public partial record struct X([LookupKey] Pos P) : IComponent;`; a section on the inferred `Beside`
  (int key: west/east; X/Z(/Y) members; why `(X, Y)` is refused: TileFaces makes z the depth) and on a periodic grid
  keeping its own `Beside` (D77); the shape's defaults as `[Tile]` names them.
- guide/indexes (or wherever `IDirectMapped<TKey>` is taught) + .zh: `[UniqueKey(SlotsPerAxis = N)]`, the slot formula
  (row-major, x then z then y, each coordinate masked: negative keys included), its cost (N^axes slots).
- guide/reductions (Reduce<T> / [Accumulate] page) + .zh and guide/performance/threading.mdx `:382-383` ("the busiest cell and its
  count" no longer needs a hand-written reduction): `[MinBy]` / `[MaxBy]`, the tie rule (earlier rows, any thread
  count), NaN never replacing, the scalar loop until the vector form ships (EECS055's reason).
- guide/help/analyzer.mdx + .zh: EECS124-127 entries; EECS064 (a `[MinBy]` key: one per type, no other reduction attribute,
  a numeric settable field), EECS065 (the `right.K < left.K ? right : left` shape and its fix), EECS068 (`[Tile]` on a
  type that is no component or has no key), EECS072 (also reads `[Tile]`'s arguments); `:2425`, `:2437`'s 1D int-key
  example now gets EECS125.
- api.mdx + .zh: the four attributes and `SlotsPerAxis` with their complexity (declarations: none at run time). (api: done)
- [x] (W7) example.mdx + .zh: the battle server's `Battle` is now `[Accumulate, Sum]` and its sends take `ref Reduce<Battle>`
  (regions Shoot, Send, SendFire, SendFireOut, SendGoal, SendBag); `Weakest` is `[MinBy]` (region kept); the walkthrough
  text about "written by hand because its fields combine together" goes.
- [x] (W6) samples/voxel-server.mdx + .zh and samples/VoxelServer/README.md: `Chunk` and `Ground` declared with `[Tile]` and
  `[UniqueKey(SlotsPerAxis = 64)]` (the hand-written `Slots` / `SlotOf` / `Beside` / shape gone); the included files change.
- changelog.mdx + .zh (coming version, `### New`): `[Tile]` and the inferred `Beside`, `SlotsPerAxis`, `[MinBy]` / `[MaxBy]`,
  EECS124-127. No migration entry (nothing breaks).
- glossary.mdx + .zh: MINLOC / MAXLOC (`[MinBy]` / `[MaxBy]`, 保留最小键的行), direct-mapped window (直接映射窗口). (glossary: done)
- decisions.mdx + .zh: `[Tile]` writes ITile from the key attribute (its key read by the other generators through
  Parts, since generators do not see each other's interfaces); the inferred `Beside` (axes by name, a 2D `(X, Y)` key
  refused rather than guessed); a kept row's tie rule (left = earlier rows) and why it ships scalar first.
- skills/easyecs/SKILL.md (public skill): declare tiles with `[Tile]`, windows with `SlotsPerAxis`, kept rows with
  `[MinBy]` / `[MaxBy]`.
- reference/ regenerated by tools/docs/ApiDocs (the zh entries are committed with the code).

(checked line by line 2026-12-25: 7 written, 1 added [analyzer], 0 obsolete, 2 internal)

## fix-core-lane1 (backlog Lane 1, C1-C10: correctness fixes in the core)

- [x] (W11: the released fixes are listed; the ordered-table, pair and `SetAll` ones are of unreleased code, so no entry) **Changelog, Fixes** (`changelog.mdx` + zh):
  - `RemoveTypes` lets a plugin unload when it ordered tables or ran a pair method: the world dropped its order
    requests (also those of a host component its pair method ordered), the orders of kept tables made by them, the
    pair states' records of the dropped tables and the sorts' spare columns; a type that takes a reclaimed bit gets its
    own order. (Tile methods: after the halos branch.)
  - A pair method's state no longer grows with every table it ever met: `TrimExcess` and `RemoveTypes` drop the
    records of the tables they drop, and tables and lists are found in O(1) (it was a scan per table and per pair of
    tables: a pass over many groups slowed down as groups came and went).
  - `SetAll` (and the other bulk calls) over rows that already hold the component no longer counts as a structural
    change: the next `Capture(into)` stays incremental instead of copying every table whole.
  - Destroying entities within `WorldOptions.InitialEntityCapacity` (or after a `Restore`) no longer grows the free-id
    list: it allocated five times on the way to 1,024 destroys of a default world.
  - Reservations (`Reserve(prefab, n)`) made before an index exists keep the largest, not the sum: the first lookup
    after many waves sized the index for all of them at once.
  - `Reserve(prefab, count)` throws `ArgumentOutOfRangeException` for a negative count or one past what a world holds,
    as `ReserveBuffers` does (it did nothing, or overflowed).
  - `World.Entities` skips entities destroyed during the walk also after the walk created enough entities to grow the
    records (it handed out their stale handles).
  - `Dispose` gives the rows' `DynamicBuffer` lists back to their pools, so the next world's first writes take them.
  - Reloading a plugin many times no longer grows the per-thread setup steps every helper thread walks.
- [x] (done: W10) **api.mdx + zh**: `Reserve(prefab, count)` row: the exception (negative, past the world's capacity).
  `World.Entities`: "destroyed entities are skipped, also after the records grew" (XML doc changed; its zh entry in
  `tools/docs/ApiDocs/zh` for `World.EntityEnumerator` and `World.Reserve(Prefab, int)`).
- [x] (W14: docs: guide/saves/migration-and-unload) **guide/saves/migration-and-unload (hot reload section) + zh**: a plugin with pair methods or ordered components
  unloads after `RemoveTypes` like any other (no caveat needed); mention that tables a plugin's order reached lose it.
- [x] (W14: docs: guide/saves/snapshots) **guide/saves/snapshots (incremental capture) + zh**: bulk writes of values (`SetAll` over rows holding the component)
  keep a capture incremental; adding or removing a component (presence) does not.
- [x] (W14: not shown: no page needs these rows; A/B only) **Benchmarks for the site** (bench.json, if the docs pass shows them): `BulkCaptureBenchmark`,
  `PairGroupsBenchmark`, `IntrospectionBenchmark.Entities` are new (A/B-only so far).

(checked line by line 2026-12-25: 4 written, 0 added, 0 obsolete, 5 internal)

## feat-inner-loops (merged 2026-11-08): WP1 lanes, counted sums, lambda forms, EECS103 v3, D133 / D77 / WP4 drafts

- **guide/basics/systems.mdx + zh (vector loops: what becomes a vector loop):** a component holding an `[InlineArray]` of
  4 / 8 / 16 elements (float, int, ...) is read as that many lanes, and a `for` over it with a constant trip count is
  unrolled into the row loop (lanes = rows, element by element): Spectrum / Mix / Nearest of InlineArrayBenchmark as
  the "You write / The generator writes" example. What stays scalar, with EECS055's reason: more than 16 elements, a
  bound that is not a constant, an element index that is not the loop's. A body whose masked loop would pass the
  JIT's 32 inlined locals runs its masked words through the method (the schedule says "masked words scalar"); the
  whole words keep the vector loop. Also in the "Costs" table: the unrolled body grows with the elements.
- **guide/basics/systems.mdx + zh (reductions):** `sum += cond ? 1 : 0`, `if (cond) sum++` / `sum += 1` (and `cond ? 0 : 1`)
  are counts: the lanes subtract the condition's mask (same width) or count it into an int (a field twice the
  width: `long` over 4-byte lanes), folded once. Numbers: KernelBenchmark CycleHoles / Cycle, TileTallyBenchmark Cell.
- **guide/help/analyzer.mdx + zh (EECS099):** also reported when two parameters of one method (or a view's two fields)
  take the same component: they would alias one row. The message names both.
- **guide/help/analyzer.mdx + zh (EECS055):** a component only the flat loop can take (an inline array read through an
  index the row loop does not unroll) names itself as the reason, whatever else the row loop tripped on.
- **guide/lambdas (or the lambda pass section of guide/basics/systems) + zh:** a lambda pass changing structure under a
  condition (`if (hp.V <= 0) e.Add<Dead>()`), and a lambda pass taking a `[View]`, get the vector loop the method
  gets (the view's members inlined; EECS097 says why when it stays scalar). Numbers: StructuralLoopBenchmark Lambda,
  ViewBenchmark Lambda. Remove "lambda + structural change" and "lambda + view" from any list of forms that stay
  scalar (roadmap "Vector loops: forms left for later", the lambda page's limits).
- **guide/parallel (ParallelFor) + zh, api.mdx + zh:** `world.ParallelFor(ref items, values..., static (ref T item, V
  v) => …)` (WP4): the lambda takes the element by ref or in, then the values before it; the generator compiles it
  into an IForSpan<T> job whose chunk loop is a vector loop where the body qualifies; complexity O(n / threads), 0 B
  after the first call per job. "You write / The generator writes" from ParallelForBenchmark's LightLambda. EECS095's
  ParallelFor reasons in analyzer.mdx; numbers: ParallelForBenchmark Light / Heavy Lambda against the hand-written
  jobs (inner-loops.md WP4). Changelog (New) + README "What's new": "ParallelFor takes a lambda over a list's
  elements, compiled into a vector loop". (api: done)
- **Changelog (New) + README "What's new":** "Inline array components and constant-trip loops over them run as
  vector loops"; "Counts (`sum += cond ? 1 : 0`) are mask arithmetic"; "Lambda passes that change structure or
  take a view get vector loops". Changelog (Analyzer): EECS099's new case.
- **decisions.mdx + zh:** a record "Inline array elements as lanes, constant loops unrolled" (why lanes = rows and
  not a wide form per element: Kernel.Wide's layout and LayoutCheck name members, an element would need an index
  step the wide form does not have; the numbers: InlineArrayBenchmark); a record "A count is the mask, subtracted"
  (why not CountWhereAllBitsSet / popcount on same-width lanes: Tier1 materializes the all-ones vector and a
  sign extension each iteration, 15 vs 16 instructions and slower at 1k; doubled fields keep the popcount into an
  int counter).
- [x] (W6) **samples/voxel-server.mdx + zh (WP7 and WP8 (e) of the inner-loops plan):** `FireDamageSystem.Hurt` is now the
  method for one row (`static void Hurt(ref Health health) => health.Value--;`), which the generator runs as a vector
  loop; the page's burn paragraph (en :370, "a batch method stamps the whole run it writes") and the SIMD list's third
  shape (en :392-395, "A [batch method] gets a run of rows as spans, and `Vector<int>` changes 8 of them...", the
  zh counterparts) describe the old hand-written batch form: say "the pass writing it stamps its rows" and "a method
  for one row; the generator writes the vector loop (8 per instruction with Vector<int>, 4 on Arm)", and drop "so the
  method does it". `Exposure(bool Sunlit, bool InWater)` is split into `Sunlit(bool Value)` and `InWater(bool Value)`,
  so SunlightSystem and ExtinguishSystem get vector loops (a bool among other fields keeps a method scalar); the page
  names neither, but its Sunlight tab text should say each flag is a byte column of its own.
- **guide/vector-loops + guide/analyzers (EECS055) + zh:** a bool among a component's fields is now a fixable reason
  when the method uses that bool alone: the message advises moving it into a component of its own and the split code
  fix offers it; two bools used together stay Info (Body in VoxelServer's FakeClients.Play).
- **guide/analyzers (EECS103) + zh (v3, WP6c):** EECS103 also reports a vector loop written by hand over a span inside
  a [ForEach] method (`MemoryMarshal.Cast` to `Vector<T>`, or `new Vector<T>(span.Slice(i))` stepping by Count, then
  `for (; i < s.Length; i++)` for the rest) when the plain loop `for (int i = 0; i < s.Length; i++) ...` gets the
  generator's element loop in a copy of the compilation; the code fix "Write the plain loop" replaces the segment
  (uniform locals the loop reads stay above it). Full example: AnalyzerTests.Forms HandWrittenElementLoops.
- **Decision D133 (draft, en; WP7):** *`Cell<TCell, TTile>` is the stencil form; the generator writes the row loop.*
  A `[ForEach]` method taking a cell of a tile and an out value (of a buffer, or of the cell's own type for a step in
  place) says what one cell becomes; the generator reads the body as an element loop over each row of the padded tile
  (every constant offset a stream, X / Y / Z the index's lanes) and translates it with the vector-loop core, inline
  in one NoInlining pass per method, every width behind constant guards, the skipped rows filled with what the method
  computes on `Cell.Blank`. Why: one form for every stencil (blur, wave, Life, flows), exact against the scalar method,
  reaching the hand-written `Load128` loop (TileStencilBenchmark Blur9_Cell, Laplacian_Cell; TileActive Cell against
  AlwaysOn). Considered: a `Cell` per row (no gain over the element loop), f(0) = 0 for skipped rows (wrong with a
  constant term), a routine per width (over the 32 locals the JIT inlines for Life), a double-buffered cell component
  (the step form, `out TCell`, swaps the tile's two buffers instead). EECS103 v2 reports a hand-written Tile stencil
  with this form. D77's record becomes the history-free statement below.
- **Decision D133 (draft, zh):** *`Cell<TCell, TTile>` 是模板的写法；行循环由生成器写。* 带瓦片格子和 out 值（写入缓冲区，或格子
  自身类型、原地步进）的 `[ForEach]` 方法说明一个格子变成什么；生成器把方法体读作带光环瓦片每一行上的元素循环（每个常量偏移一条流，
  X / Y / Z 是下标的通道），用向量循环核心翻译，内联在每个方法一个的 NoInlining 遍历里，每种宽度由常量条件选择，跳过的行填入方法在
  `Cell.Blank` 上算出的值。原因：一种写法覆盖所有模板（模糊、波动、生命游戏、流动），结果与标量方法逐位相同，速度达到手写的
  `Load128` 循环。考虑过：每行一个 `Cell`、跳过的行假设 f(0) = 0、每种宽度一个函数、双缓冲格子组件（步进写法 `out TCell` 交换瓦片的两块
  缓冲区代替它）。EECS103 v2 把手写的 Tile 模板报告为这种写法。D77 改写为下面的当前结论。
- **Decision D77 (rewrite, en+zh):** keep only what is true now: "Stencils are written one cell at a time (D133); a
  Tile method with `Load128` rows stays for what a cell cannot say (a range of rows `Pad(from, to)`, a summary per
  row before WP5b's per-tile results)". Drop the objections now answered (they move into D133's considered list) and
  the temporal blocking / separable kernels entries stay in "Dropped" with their reason.
- **Decision for WP4 (draft, en; next free number):** *A `ParallelFor` over a buffer takes a lambda.*
  `world.ParallelFor(ref buffer, values..., static (ref T item, V v) => ...)` is intercepted like the other lambda
  passes: an `IForSpan<T>` job whose chunk is an element loop (vector form when T is a lane struct, the scalar tail
  calling the lambda's copy), values passed before the lambda (no capture, EECS095), a structural change refused
  (its chunks run on several threads). Why: the hand-written `IForSpan` job was the only form, and it stays scalar.
  Numbers (ParallelForBenchmark, 0 B): Light 10k 7.8-8.3 us by hand against 1.96-2.03 with the lambda; Light 100k
  34-35 against 16.6-17.0; Heavy 10k 40-45 against 12.1-13.2; Heavy 100k 322-375 against 76-91. Considered: intercepting
  hand-written jobs (dropped: D63/D18 allow interceptors for lambda passes only), a `ParallelFor(count, ...)` over
  arrays (no use beyond buffers, D80).

(checked line by line 2026-12-25: 5 written, 2 added [vector-loops, analyzer], 0 obsolete, 6 internal, 1 wrong and fixed [api])

## The battle server's FireReplica (2026-11-08, at the feat-inner-loops merge)

- [x] (W7) `Replica(int Health, bool Burning, int Waypoint)` became `Replica(int Health, int Waypoint)` plus
  `FireReplica(bool Burning)` (the name change-tracking.mdx already uses): `SendFire` / `SendFireOut` read only the bool, which EECS055 now reports as a Warning
  (a bool among a component's fields, used alone). example.mdx + zh name neither type, but the replication walkthrough
  (en :165) should say the fire sends write a component of their own, and the regions it includes changed.
  BattleServerBenchmark Tick, head f43e5b7 against the same tree with the old `Replica`, two rounds: 3.49 / 3.68 ms
  against 3.90 / 3.77 ms, 0 B both (kept).

## fix-tooling-lane3 (backlog Lane 3: T1-T14, T19)

- [x] (W6) `samples/VoxelServer/README.md` lists `Benchmark/` (TickBenchmark, now on BenchmarkConfig's job, built by the
  solution): the voxel-server page's file list (en + zh) gains the line.
- The README heading of each sample's output ("## Expected output") and the page's ("## ... [#output]") are two
  conventions for one block; `check-sample.sh` reads both through one `block` function. Unify the README heading on
  the page's form if the docs pass touches the sample READMEs.
- [x] (W6) The GameLoop page's output block (en + zh) is now compared by CI with its numbers masked (`SAMPLE_MASK`): its system
  lines must keep LeaveSystem ... ReplicationSystem in that order. Say on the page that the times and message counts
  vary.
- The docs site's checks run in CI (`.github/workflows/docs.yml`: `bun run check` on `docs/**`); verify's list can say
  CI runs it too. The public skills list (`npx skills add . --list`) and the live demo's staleness
  (`docs/public/demo/source.sha256` against `docs/scripts/demo-source.sh`) are checked by the `doc-snippets` job:
  the next demo rebuild (`bun run demo:build`) writes the hash; until then CI reports the bundle stale (it was built
  at 8082b4c).
- DocCheck now runs every generator of the package (View and Prefab too) with the interceptors feature
  (tools/Shared/GeneratorHost.cs): fences with `[View]`, `[Prefab]` and lambda passes compile.
- `global.json` asks for SDK 10.0.403 (NU1903 on 10.0.402's ILCompiler): getting-started's requirements line can say
  ".NET 10 SDK" still; a contributor note belongs in the README's build section if it names a version.
- `bun run check` (now in CI) fails at the branch point on three Chinese reference entries that write 区块
  (`tools/docs/ApiDocs/zh/columns.xml`, `foreachattribute.xml`; lint-terms: 地形 or 区段); fix the zh entries and
  regenerate the reference in the docs pass. (lint-terms.ts' Biome format error from 5ac9b37 is fixed here.)

(checked line by line 2026-12-25: 0 written, 0 added, 1 obsolete, 4 internal)

## feat-inner-loops-rest (what feat-inner-loops left open)

- [x] (W7) **demo.mdx + zh "Batch methods and SIMD" (owner, 2026-11-07: the page compares the generated loop with
  `SimdMode.Off`)**: the batch systems are gone. `MovementSystem` / `DragSystem` are the plain methods in the
  `Vectorized` group (the generator writes their vector loop); `MovementPerEntitySystem` / `DragPerEntitySystem` run the
  same methods with `[ForEach(SimdMode = SimdMode.Off)]` in `PerEntity`. Rewrite the section (heading id may stay
  `#batch-simd` or become `#vector-loops` with a redirect of the anchor), the mermaid node `Update<Batched>()`, the
  Tabs list (drop MovementBatchSystem / DragBatchSystem, add the two PerEntity files), and the labels in
  `docs/src/components/demo/index.tsx` ("[ForEach] over Span + SIMD" -> the generated vector loop; "ref / in, one
  entity at a time" -> SimdMode.Off), en and zh. `runtime.ts` keeps `MotionMs(bool)` (its parameter is now
  `vectorized`). README line 23 links `demo/EasyEcs.Demo/Systems/MovementBatchSystem.cs` (deleted): link
  `MovementSystem.cs` and say the generator writes the loop. docs/AGENTS.md "Live demo" names the `Batched` group.
- **guide/lambda-passes.mdx + zh, guide/fusion.mdx + zh, decisions (the fusion record) + zh: lambda passes share a
  walk.** Two or more `world.ForEach` / `ForEachParallel` calls written as consecutive statements of one block, on the
  same World local or parameter, whose value arguments are names of the first call's values (locals or parameters
  held by value), run as one walk under the same rule as `[ForEach]` methods (`Fusion.Problem`: the same filter, no
  structural change, no change filter, no singleton written by two of them, all parallel or none). Below
  `SystemCode.FusedRows` rows each runs on its own. Not fused: a statement between, another World, a value the first
  call does not pass or that is not a name, a body run through its delegate. The interceptor of the first call runs
  them all; the others' interceptors are left with the comment "the walk of the lambda pass before it ran this one".
  LambdaFusionBenchmark numbers: see the backlog item.
- **guide/vector-loops (math) + zh, decisions D127 + zh: `Pow` of floats by any exponent** under `FloatMode.Fast`
  (`LaneMath.Pow`: `Exp(y * Log(x))` in doubles through .NET's vector Exp / Log, within 2 ulps; lanes with x <= 0, an
  infinite x or y, or NaN run the method). D127's "Not lowered" list loses "`Pow` by other exponents" (of floats);
  `Math.Pow` of doubles keeps its reason. Atan2 / Asin: owner-review.md.
- **decisions D90 + zh, roadmap + zh, guide/vector-loops + zh: masked words in parallel methods, `Maybe<T>` in
  parallel methods and of narrow lanes, masked words of narrow lanes.** D90's "Masked words of narrow lanes run the
  method" goes (Interleaved.Lanes8 / Lanes16: a word's bits spread into byte / short lanes), and so does EECS055's
  "optional columns have vector loops of 4- and 8-byte lanes". A parallel method's chunks walk masked words
  (`World.ForEachMaskedParallel`; the schedule line "in parallel chunks, masked words vector"), and a parallel method
  takes `Maybe<T>`. A structural change under a condition of byte or short lanes now marks rows in the vector loop
  (guide/changes/structural-changes: drop "narrow lanes keep the method scalar"; records of narrow lanes still do). Wide
  components' masked words still run the method (owner-review.md). Roadmap: drop the done forms of D90's item.
- **DocCheck: 16 problems already on fda40ab (feat-inner-loops' tip), unchanged on this branch.** guide/help/analyzer (en +
  zh, 4 each): `Replica(int Health, bool Burning)` makes `Out` / `Lit` / `Send` warn EECS055 (the bool among 2 fields);
  `Replica(bool Burning)` fixes it (`Health` is never read). guide/performance/grids (en + zh, 4 each): `Sleep` warns EECS055 on
  `LifeChange.Changed` / `Change.Changed` (move the bool into `Stepped(bool Changed)`, written by `Step`, read by
  `Sleep` and the full example's `Commit`, created with the plate); `Diffuse` and `Spread` warn EECS103 (the
  hand-written stencils the page shows before the cell method: mark the fences `doccheck=expect-EECS103` or show the
  cell method first). The bool splits were applied to both languages on this branch and reverted, to keep guide
  pages to the docs pass.

(checked line by line 2026-12-25: 2 written, 1 added [vector-loops], 0 obsolete, 1 internal)

## feat-lane4-generator (backlog Lane 4: the vector-loop generator)

- **decisions D122 + zh ("What stays scalar"), guide/structural-changes + zh: a change of the method's own
  component.** The first bullet ("The method takes the component it changes") now holds only when the method uses that
  parameter after the change: a later reference in the body, or any reference inside a loop holding the change
  (`Kernel.UsedAfter`). `if (--burning.Ticks == 0) unit.RemoveBurning();` (BattleServer `Burn`) and
  `if (f.V < 0) e.RemoveF();` get vector loops. A `Maybe<T>` of the changed component keeps the old reason. The reason
  text is now "it changes F, which it also takes as 'f', and uses 'f' after the change ('f.V'): ... change it last, or
  in a [ForEach] method of its own". guide/structural-changes.mdx:59 (`if (weapon.Cooldown-- > 0) return;`): check the
  fence's text and any `doccheck=expect-EECS055` still match (it may vectorize now).
- **guide/vector-loops material (the "what becomes a vector loop" lists in high-performance / troubleshooting / the
  analyzer's EECS055 section, en + zh): `++` / `--` used as a value.** `if (--t.Ticks <= 0)`, `x = y++`, `f.V++ > 3`
  under `&&` / `||` / `?:`, in byte lanes too: the write happens in the lanes that evaluate it. Still refused, with a
  fixable reason: inside a switch arm, `??` or `?.` ("write the change in a statement of its own"), and after a read of
  the same place in one statement (`f.V + f.V++`).
- **Same pages: a tag taken as a parameter.** `in Boss` (a filter, no column read) and `ReadOnlyMaybe<Boss>` (its
  presence as the lanes' mask) keep the vector loop; the old reason "component Boss has no fields" is gone. A method
  taking only tags stays scalar ("it takes only tags, which have no lanes"). EECS026 (prefer `[With<T>]`) is unchanged.
  AccessBenchmark's TagParameter / MaybeParameter rows: see the backlog item G3 for the numbers.
- **Same pages + guide/singletons + zh: running totals of a singleton taken by `ref`.** A singleton whose written
  fields are only sums (`+=`, `-=`, `++`, `--`), counts or `Math.Min` / `Math.Max` of itself is folded once per run
  from identity accumulators (single-threaded methods; a float sum needs `FloatMode.Fast`, else the reason "it adds to
  'c.Sum', a float sum ..."). Parallel methods still use `Reduce<T>`. EECS086 / EECS089 advice unchanged.
- **guide/analyzer (EECS055's reasons) + zh: reason texts.** `e.Read<T>()` / `e.Has<T>()` now give the Entity reason
  ("it uses the Entity in 'e.Read<H>()': ... read components as parameters") instead of "defined in another
  assembly"; a `DynamicBuffer<T>` parameter: "it takes a DynamicBuffer<Item> ('items'), a list per row, which no lane
  holds: the method runs row by row, and its loops over the buffer's elements get vector forms of their own"; a
  `Tile<,>` parameter: "... write the step as a cell method"; byte / short lanes divide by a power of two (a shift, a
  mask), other divisors: "'/' by 3 is not supported in 8-bit lanes ..." and "integer division ('b / c') by a value that
  differs per row is not supported in 8-bit lanes (it throws on 0)".
- **Same pages: `[StructLayout(LayoutKind.Sequential)]`** without Pack or Size keeps the vector loop (C#'s own
  layout); `Explicit`, `Pack` or `Size` keep "component X sets its layout ([StructLayout] with Explicit, Pack or Size)".
- **Generated text (no page; README/changelog if it lists generator output): the alias block.** Generated system,
  fusion and lambda files start with `using __V512_float = global::System.Runtime.Intrinsics.Vector512<float>;` and
  the like, and name those types by alias; int and long literals lose their parentheses unless negative; systems
  without OnCreate / OnDestroy no longer get empty hooks (`ISystemCode.Create` / `Destroy` are `static virtual` with
  empty defaults). api.mdx's ISystemCode line (if it lists members) follows.
- **guide/reductions + zh (MinBy / MaxBy), the vector-loop pages: a kept row in a vector loop.** A `[MinBy]` /
  `[MaxBy]` reduction of a 4-byte key and one `Entity` / `EntityId` field, written
  `if (key < r.Value.Key) r.Value = new T { Key = key, Holder = e.Id };` (or the positional constructor, `>` for
  MaxBy), gets a vector loop: per lane the best key and its row, folded after the run (a tie goes to the lower row, as
  the method's strict compare keeps the first). Any other form of the write gives the fixable reason "it keeps a row of
  T in a form a vector loop does not read: write 'if (key < r.Value.Key) r.Value = new T { Key = key, Holder =
  entity.Id };' with nothing else in the branch". ReduceBenchmark's LowestVector row: see backlog G9.
- **changelog (fix): vector passes over tables with presence holes kept the row order wrong.** A run of whole words
  followed by a word with some passing rows reached the vector job after that word (`MaskedRuns` in ArityGenerator), so
  `Emit<T>` records came out of row order and the rows a vector loop marked for a structural change closed their holes
  differently from the method's own moves (D122's row order). The run is now handed to the job first.
- **guide/help/analyzer + zh, guide's ParallelFor page (the IForSpan / lambda form) + zh: EECS133 (Warning) "An
  IForSpan job that is one loop over its elements".** `var j = new Scale { By = k }; world.ParallelFor(ref b, ref j);`
  where `Scale.Execute` is one `foreach (ref float x in items)` (or `for (int i = 0; i < items.Length; i++)` reading
  only `items[i]`): reported when the lambda pass `world.ParallelFor(ref b, k, static (ref float x, float by) => { x *=
  by; })` gets a vector loop (checked in a copy of the compilation, `LambdaPass.FromJob`). Not reported: Execute reads
  `start`, writes a field of the job, holds more than the loop, the job is used after the call or built apart from it,
  or the lambda would stay scalar. The fix writes the lambda pass (fields as values, their initializers at the call,
  `default(T)` for the others) and deletes the job's declaration; the job's type stays. Section, table row, fix line.
- **guide/basics/systems (vector loops: wide components) + zh: masked words of wide rows.** A wide component's vector
  loop (AVX-512 permutes, the AVX2 form, ARM64's 128 bits) now also runs the words of a table with holes (rows lacking
  a filtered component): the lanes of rows that do not pass keep their loaded words, so each vector of rows is stored
  whole. The schedule line reads "masked words vector" for them (still "masked words scalar" for a component of more
  than 4 lanes holding an inline array, FlatOnly, and where the masked loop would pass the JIT's 32 inlined locals).
  KernelBenchmark.RigHoles (every third row without Mass): see backlog L4-W for the numbers. decisions D90 + zh: the
  roadmap item "masked words for wide rows" is done.
- **decisions D131 + zh (SimdMode.Require): it now also opens every wide form** (512, 256, 128) without the cost
  gates, as it opens Lookup gathers; the 32-locals limit still applies. KernelBenchmark.BrakeForced against
  BrakeGenerated shows the gate's call on each machine.
- **guide/help/analyzer EECS055 + zh: a tile's cells read at the loop's index.** `c[x]` / `tile[x]` of a TileCursor /
  Tile in a [ForEach] method's loop gives "it reads a tile's cells at its index 'x' ('c[x]'), each a checked offset,
  not a span: write the step as a cell method (Cell<TCell, TTile>), whose rows get vector loops, or load whole vectors
  in the loop (c.Load256(x + dx, dy, dz))" instead of "it reads its index as a value".
- **No page: WorldSimulation's CheckDeath** is `[ForEach(SimdMode = SimdMode.Off)]` with a comment (EECS055's Entity
  reason now reaches `entity.HasNpc`; a `ReadOnlyMaybe<Npc>` parameter read the column on every row, 1.2-1.3x slower
  ticks, and left it scalar beside `SetDead`). If a page quotes the benchmark's CheckDeath, update the fence.

(checked line by line 2026-12-25: 6 written, 4 added [vector-loops, singletons], 0 obsolete, 3 internal, 1 wrong and fixed [vector-loops])

## feat-later-halos (D73's push halos; #160 wide rows on AVX2)

Kept neighbors, the halo still pulled (TileNeighborCache.cs; commits d98f0c4 + 3e86ecf, tests 43236c3 + cc8bbcc):

- decisions.mdx + .zh: a new record. Push halos were built (each tile's halo ring kept after its exchange, loaded back
  while no tile around it changed, the news pushed to the neighbors before the pass from the cell buffers' change
  ticks and the removed log, no ring kept in a pass where more than a quarter of the tiles changed) and measured
  against pull: dense stencils 1.09-1.31x slower (Laplacian_Tile 1 thread side 32 1.31), Sparse 4 threads side 32
  1.17. Cause, found with variants of the same build (--dev): a kept ring holds the same bytes the exchange copies from
  the neighbors' buffers, so loading it saves no copy and adds memory of its own; the scans of the changed and removed
  tiles before every pass cost 5 us at 1,024 tiles and 1 ms at 262k (without them: Sparse 0.43-0.88 of pull); and
  with rings off but the neighbor ids kept the same passes ran 0.63-1.02 of pull. The cost pull paid was the search
  of the grid's index for each neighbor, every pass. What ships: TileNeighborCache keeps each tile's neighbor ids per
  method and world until a tile joins, leaves or moves (the index's Membership; Begin O(1) otherwise), and the halo is
  pulled every pass as before. Numbers (default job, two interleaved rounds, head / base): TileExchange Halo1 / Halo2
  0.62-0.78; TileActive AlwaysOn 0.76-0.85, Sparse 0.61-0.78, Cell and PingPong (ref tiles, unchanged code)
  0.88-1.03; TileStencil Blur9_Tile 0.87-0.89, Laplacian_Tile 0.85-0.93; TileLayers (cell methods) 1 thread
  0.91-0.98, 4 threads within the noise of six rounds (medians: Layers 0.99, Whole 1.05; per-round ratios 0.84-1.28
  of Whole, no mechanism: the pass reads the same kept ids at any thread count); TileNeighborBenchmark Search 0.23 / 0.36 (1 / 4 threads), SearchDirect 0.40 / 0.56, Cached 0.94-0.98.
  All 0 B. D73's "superseded by the planned push-halo design" points to the new record; D77 (tiles) says a by-value
  pass (and a cell method) no longer searches the index every pass.
- roadmap.mdx + .zh: "Push halos for grid neighbors" moves to Dropped with the reason above (what was kept: the
  neighbor ids); a ref Tile step keeps its own search (TileSteps).
- guide/performance/grids (tiles) + zh, "What it costs": a by-value pass and a cell method find a tile's neighbors once per change
  of the grid (a tile joining, leaving or moving), then read them from what the pass kept; the halo is copied every
  pass. TileNeighborBenchmark.Search now measures the kept ids, not the search (its page text, if it says "search").
- Name to confirm with the owner (hidden, generated code only): TileNeighborCache<TTile, TGrid, TKey, TJob> with Of
  and Around. ApiDocs asks for no zh entry (0 problems).

Wide rows of 8-byte words and the AVX2 form (#160; commits c078128 + 042e8a5, tests 6411578 + 0a68d8e, benchmarks
848aee1 + 8d42b3a):

- guide/basics/systems (vector loops: wide components) + zh, guide/help/analyzer EECS055's wide reasons + zh: a wide component's
  used lanes may be all 8-byte words (doubles, longs) as well as all 4-byte ones; 8-byte words take AVX-512's permutes
  only with heavy math (a square root, a division, a transcendental), and EECS055 says so for light math ("takes 8-byte
  words without heavy math ..."); AVX2 has a form for heavy math behind Interleaved.IsWide256, the rows elsewhere on
  AVX2; the schedule line reads "Vector512 or Vector<T> of 256 bits" for it.
- decisions.mdx + .zh: D90's (or the wide-rows record's) AVX2 sentence ("a 256-bit two-source permute moves half the
  words for the same cost, so AVX2 runs the rows") replaced by the gate and its calibration, and the 8-byte gates.
  Numbers (KernelBenchmark, default job, two interleaved rounds, head / base): DOTNET_EnableAVX512=0: DiveGenerated
  0.85 at 1k and 100k rows; Steer, Glide and Ledger unchanged (rows, as before). AVX-512: DiveGenerated 0.48 at 1k,
  0.64 at 100k; Steer, Glide and Ledger generate the same code as before (checked: their jobs are identical but for
  local names), their ratios 0.99-1.18 are the run's drift (the unchanged scalar baselines moved 0.96-1.15 in the
  same runs). Ledger's 512 form, before the heavy-math gate: 1.01-1.14 of its rows, so light 8-byte math keeps
  its rows.
- api.mdx + .zh: Interleaved.IsWide256 / Permute256 / Merge256 if it lists Interleaved's generated-code helpers.

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 4 internal)

## feat-analyzer-lane2 (backlog Lane 2: A1, A3-A15)

- [x] **analyzer.mdx + zh: five new rules** (section, table row, fix line each; ids provisional until merge):
  - EECS128 (Warning) "A Reduce<T>'s partial result read as the total": a read of `r.Value` that flows anywhere but
    back into the same field or the value holding it (a condition guarding other writes, a call, another field, a
    component). Not reported: `+=`, `-=`, `++`, `--`, `*=`, `|=`, `&=`, `r.Value.F = Math.Max(r.Value.F, x)`,
    `r.Value = new T { N = r.Value.N + 1 }`, a kept row `if (x < r.Value.F) r.Value = new T(id, x);`, Combine. No fix:
    read T after the pass in a later system.
  - EECS129 (Error; Warning in OnUpdate or a [ForEach] method) "AddSingleton of a singleton the world has": a second
    `AddSingleton<T>()` after a statement of its block that always runs and leaves the world with T (`SetX`,
    `AddSingleton`, `GetOrAdd`), or one in an OnUpdate / [ForEach] body with no check or removal before it (it throws
    from the second run on). Fix: the generated `world.GetOrAddX()` (`GetOrAddSingleton<T>()` where none binds).
  - EECS130 (Warning) "A component stores an entity's index": `EntityId.Index` assigned to a component's or
    singleton's member, passed to its constructor or to a generated `SetX` / `GetOrAddX`. No fix (the field's type
    changes): store the `EntityId`.
  - EECS131 (Warning) "Scratch memory added to and never cleared": a `Scratch<T>` collection (or a local taken from it)
    that the method adds to and never clears or assigns anew. Fix: `x.Clear();` (`x?.Clear();` when it may be null)
    before the statement that holds the first add.
  - EECS132 (Error) "A Lookup<T> found by key in a method of another type": the pass prepares a value index for key
    probes in its own body and in helpers of its own type (followed three calls deep); a probe in another type's
    method throws "index not prepared". No fix.
- [x] **analyzer.mdx + zh, changed rules**: EECS024 gains a fix (move a local function that captures nothing into the
  type as a static method); EECS035 and EECS118 gain fixes (remove `Slices` / `MaxRows`), and their messages end with
  "drop X or Y"; EECS021 no longer reports a private runner method against its own entry point; EECS036 no longer
  reports a `[LookupKey]` / `[UniqueKey]` member that is itself named `Key` (a positional record's `Key`); EECS086 no
  longer reports a method that can change structure (it runs on one thread anyway: EECS055 says why); CS7036 / CS1501
  / CS1503 / CS1620 on a bare call of a generated entry point inside its type get a fix that qualifies it
  (`Crowd.Separate(w)`); IDE0060 is suppressed on the [ForEach] / [EntityMethod] parameters EECS026 checks (EECSS03).
- [x] (W14: docs: analyzer, indexes pages) **guide/indexes + zh**: a key probe through a helper of another type throws "index not prepared" (EECS132);
  helpers of the method's own type are followed (Symbols.FindsByKey, three calls deep).
- [x] (W14: docs: common-mistakes anchors) **guide/help/common-mistakes + zh**: `#reduce-value` (EECS128), `#add-singleton-reset` (EECS129) and `#raw-index`
  (EECS130) replace "No rule catches it" with the rule's link; a Scratch<T> list never cleared names EECS131.
- [x] (W14: docs: threading, pitfalls) **guide/performance/threading + zh** (the pitfalls table, around line 1064): "Reading `Reduce<T>.Value` as the total" ->
  EECS128; "A `Scratch<T>` list used without clearing it" -> EECS131; "A value index reached through a helper" ->
  EECS132.
- [x] (W14: docs: project-structure) **guide/basics/project-structure + zh** (the template's `Spawner`, line 332 / zh 315): the template now declares it
  `[NotSaved]` with the comment "Set up at startup (Program.cs), so a save leaves it out." (EECS069 found it).
- [x] (W14: docs: analyzer#eecs021) **guide/generated-members (entry points) + zh**: the bare call inside the type gets a code fix now.
- [x] (W11: the new rules are in the changelog's table, EECS024/035 fixes named; the EECS021/036/086 fixes are not listed: unreleased forms, or for EECS021 not shown against 4.7) **Changelog, New** (+ zh): EECS128-EECS132 with one line each; the code fixes for EECS024, EECS035, EECS118 and
  the bare entry-point call. **Fixes**: EECS021 on a private runner method, EECS036 on a key named `Key` (the type got
  no index and `Lookup.Find` failed with CS0315), EECS086 on methods that change structure; a key probe in a helper of
  the method's own type no longer throws (the generator now prepares the index for it).
- [x] (W14: recorded with the analyzer's rules not added; L68) **decisions.mdx + zh**: A14's two candidates and the IForSpan rule are in `docs/owner-review.md`; once the owner
  settles them, a record each.
- [x] (W14: nothing to add) **zh XML** (`tools/docs/ApiDocs/zh`): none (no public API changed).

(checked line by line 2026-12-25: 5 written, 0 added, 0 obsolete, 0 internal)

## feat-lane5-renames (backlog Lane 5: R1-R6, owner-approved 2026-11-07)

The code, the current pages (guide, api, cheat-sheet, glossary, samples, the public skill) and the zh XML use the new
names already; the history pages (changelog, migration, decisions) and the generated reference are the docs pass's.
The older to-dos of this file that write `Restart`, `Columns<TTile>`, `TileColumnWalk` or `MaxChunkRows` mean the new
names.

- [x] (W11: only `ParallelChunkRows` has an entry, the other names never shipped (D141)) **Migration** (en + zh, the section of the coming version), the entries the owner asked for: `tile.Restart(value)`
  is `tile.ColdStart(value)`; `Columns<TTile>` is `Ground<TTile>`; `TileColumnWalk<…>` is `TileColumns<…>`;
  `World.ParallelChunkRows` is `World.MaxChunkSize` (with the CS0117 code fix, `RenamedMembers` in
  `EasyEcsCodeFixes.Declarations.cs`); `Emitted<T>.Consume` is `Emitted<T>.Drain`. Checked against `v4.7.0`'s `src`
  (audit-naming, "Released or not"): only `World.ParallelChunkRows` shipped there; `Restart`, `Columns<TTile>`,
  `TileColumnWalk`, `MaxChunkRows` and `Consume` are new since 4.7, so by D141's rule their entries are needed only if
  a release between 4.7.0 and now carried them (`git tag` shows none after v4.7.0): the docs pass decides and records it.
- [x] (W14: docs: changelog, README) **Changelog and README "What's new"** (en + zh): "Changes that need code changes": `World.ParallelChunkRows` is
  `World.MaxChunkSize` (links the migration section); New: the tile names above as written in the coming version
  (`ColdStart`, `Ground`, `TileColumns`), no mention of the names that never shipped. (changelog: done)
- [x] (W12: D129) **D129's amendment** (decisions, en + zh; docs-todos S3 has the text): "a code fix renames it" becomes
  "`[IndexKey]` never shipped, so no code fix, alias or migration entry (D141's rule)". R4 deleted the fixes for the
  removed hook attributes, `[GroupBy]` on the struct, EntityRandom's tick by hand, `[IndexKey]` and `ChunkRows`: no page
  or record may still promise them (the analyzer page's "code fix" notes, migration, decisions).
- [x] (W12: D144) **Naming record** (decisions, en + zh), what was kept and why: `{Owner}ForEach` stays (not `{Owner}Passes`: it is
  a pass over rows, the form `[ForEach]` generates) and `CopyEntities<TTag>` stays (not `CopyEntitiesWith`: the tag
  names the rows copied, not a filter). The new names and their sources: `ColdStart` (a cold start: the cells begin from
  a value, the sweep count stays `Sweep`), `Ground<TTile>` (the ground of a chunk: a 2D tile under a 3D grid),
  `TileColumns` (the walk of `c.Columns(step)`), `MaxChunkSize` (OpenMP's chunk size, the most before the cost is
  measured), `Emitted<T>.Drain` (the `[Drain]` pass's entry point).
- [x] (W14: docs: reference/ground, tilecolumns) **Reference** (`docs/content/reference`): regenerated by `tools/docs/ApiDocs` (the pages `ground`,
  `tilecolumns`, `tilecolumns-cursor` replace `columns`, `tilecolumnwalk`, `tilecolumnwalk-cursor`; both languages).
- [x] (W14: nothing: bench.json has none of the renamed classes) **guide/performance + zh**: the benchmark classes `TileColdStartBenchmark`, `ChunkSizeBenchmark` and
  `CopyEntitiesBenchmark` were renamed; none of the three is in `src/data/bench.json` or the site's key mapping yet, so
  nothing was re-keyed. Pages that name them (decisions' `ChunkRowsBenchmark` at D-records is history) stay.
- [x] (W14: done in the skill) **audit-naming step 4** (done in the skill): "a `ForEach*` name is a pass over rows, except `ForEachCollected`".

## feat-lane4-rest (backlog Lane 4: G5, G7, G8, G15, G17, G18, G11 9c)

- [x] (W14: docs: guide/performance/vector-loops) **guide/vector-loops material (what becomes a vector loop: high-performance, troubleshooting, the analyzer's
  EECS055 section, guide/parameters' EntityRandom page; en + zh): EntityRandom draws.** `random.Bits` / `Float` /
  `Chance` / `Range` of the row's own entity (`entity.Id`) with a constant stream, and the static
  `EntityRandom.X(seed, entity.Id, tick, stream, ...)` with a seed and tick the same for every row, keep the vector
  loop, bit for bit with the scalar draw (`RandomLanes`). `Bits` takes 8-byte lanes, the others 4-byte ones (a method
  mixing a `bool` with `int` lanes still stays scalar: lanes of 4 bytes and 1 byte). A draw for another entity or with
  a stream that varies by row gets a fixable reason ("give each call site a constant stream"). The loop runs where
  vectors hold 256 bits or more (AVX2, AVX-512); at 128 bits (SSE alone, ARM64's NEON) the rows run the method, which
  is faster there (the schedule line says "EntityRandom draws (vectors of 256 bits and up)" and "rows on this
  hardware"). Remove any sentence that says EntityRandom keeps a method scalar.
- [x] (W14: docs: vector-loops, table of what a parameter may be) **Same pages: a table read at an index of the row.** A uniform `[InlineArray]` of at most 16 elements of 4-byte
  lanes (a singleton's or a value's: `waypoints.Points[goal.Waypoint]`, its elements a lane type or a struct of them)
  read at an `int` of the row keeps the vector loop: one permute per field and vector of the table; rows whose index is
  outside the table run the method (which throws, as written). More than 16 elements or 8-byte lanes keep the reason.
- [x] (W14: docs: vector-loops#float-mode says per-lane calls) (W12: D127 amended; the guide pages are left) **D127 + zh (math lowerings) and guide pages on FloatMode: math called once per lane.** `Atan2`, `Asin`, `Acos`,
  `Atan`, `Cbrt`, the hyperbolic functions of doubles, `Pow` by a value, and without `FloatMode.Fast` also `Sin`,
  `Cos`, `Tan`, `Exp`, `Log`, `Log2`, `Log10` and the hyperbolic functions of floats, run once per lane inside the
  vector loop (`LaneMath.PerLane`, the scalar function's bits) when the rest of the body does at least
  `Kernel.PerLaneWork` vector operations per call; a lighter body stays as written with the reason "MathF.Atan2 has no
  vector form in .NET 10, and the rest of the body is too light for a vector loop calling it once per lane to pay (N
  vector operations, 8 per call needed): set SimdMode = SimdMode.Require ..." (or "... bit for bit ...: set FloatMode =
  FloatMode.Fast ..."). D127's "Not lowered" bullet and its Considered entry change: the functions are still not
  polynomials of ours, they are the scalar calls per lane. A decision record for the gate (the number from
  KernelBenchmark's Aim / Bearing / Sway pairs: see the backlog item G7).
- [x] (W14: no page or analyzer text has the old reasons) **guide/analyzer (EECS055's reasons) + zh:** the old texts "MathF.Sin is not bit-exact in vector form: set
  FloatMode = FloatMode.Fast", "MathF.Atan2 has no vector form in .NET 10", "Math.Pow of doubles has no vector form in
  .NET 10 but by a constant ...", "MathF.Pow is not bit-exact in vector form except by 0 and 1: ..." are replaced by
  the gate's text above for a light body (a heavy body now gets its loop). "it reads 'x[i]' at an index that is not a
  constant" holds only for a table that is not uniform, longer than 16, or of 8-byte lanes.
- [x] (W12: D121) **decisions + zh: fused systems run the systems' jobs.** A non-generic system's jobs, accessors and filters are
  in an internal `__{System}_Jobs` class (EditorBrowsable never), named `__ForEach` in its file by an alias; a fusion
  of two systems references them instead of copying them (the generated text of a fusion file falls by its copies).
  Users see no API change; Rider / VS may list `__X_Jobs` in a debugger's call stack where they saw `__ForEach`.
- [x] (W14: not user-facing: no change of behavior) **guide/views + zh:** `entity.TryGetX(out x)` looks each component up once (no change of behavior). The
  generated members' files use the alias block (shorter text, no change).
- [x] (W11: vector loops and fusion are new in 4.8, so no entry) **Changelog, Performance (+ zh):** EntityRandom draws, tables read at a row's index and math with no vector form
  get vector loops; a fusion file no longer copies its systems' jobs. **Changelog, Fixes:** the masked walk of a
  parallel pass over a job with two widths of masked loops no longer runs past the inliner's budget (a call per word).
- [x] (W14: docs: vector-loops#same-results) **guide/vector-loops (determinism, FloatMode) + zh: which NaN a result is.** A vector loop's results are the
  method's bits, with one exception: where an operation meets two NaNs of different signs or payloads (an infinity
  minus an infinity beside a NaN through Abs), the result keeps one of them, and which one is the JIT's choice of
  operand order, not the C# text's. The method itself changes it between its tiers (DoubleAngles in LaneMathTests at
  an infinite input: Tier0 `vaddsd xmm0, xmm0, xmm1` with the Min first, Tier1 `vaddsd xmm9, xmm7, xmm9` with the
  Abs term first, the Vector256 loop `vaddpd ymm2, ymm2, ymm3` with the Min first). Results are NaN where the method's
  are; code that reads a NaN's sign or payload should not rely on it, vector loop or not.
- [x] (W14: nothing to add) **zh XML** (`tools/docs/ApiDocs/zh`): none (`RandomLanes`, `TableLanes`, `LaneMath.PerLane` and
  `Entity.RefOrNull` are EditorBrowsable never, which ApiDocs leaves out).

## The site build's lint:seo (found 2026-11-08 by move-guide-folders)

- `bun run build` fails in `lint:seo` on `llms-full.txt`: 3,187,322 characters against the script's 3,000,000 cap
  (`docs/scripts/lint-seo.ts:346`; 3,167,165 before the guide move). The cap or what the full file carries (the API
  reference pages are most of it) is the docs pass's call: decide, record it in the script's comment, and keep the
  build green. Cloudflare runs this build, so the next deploy fails until then.
- `/zh/docs/ai`'s description was 102 characters (40-90): shortened (the docs commit after a86f374).
- `lint:search`: the en "ChunkRows" query must find `guide/performance/threading` (the expectation was updated with the
  move; re-run once the build passes).

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 3 internal)

## feat-net11 and feat-net10-only (ledger L14, L16, L17, L21, L25, L26, L27: one target, net10.0)

feat-net11 added `net11.0` beside `net10.0` and measured .NET 11; no .NET 11 API made EasyEcs faster or shorter and the
runtime alone measured level, so the owner kept one target (L25) and one runtime on the site (L26); feat-net10-only
undid the second target. What stays for users: two generator fixes and ".NET 10 and later". For the docs pass:

- [x] (W12: D15) **Decision record** (rewrites D15 ".NET 10 only" in place, AGENTS.md "Nothing stale"): EasyEcs targets `net10.0`
      only and runs on .NET 10 and later. Why: .NET 11 was measured (docs/plans/designs/net11.md: every .NET 11 API
      weighed from its listing equal to or slower than what EasyEcs writes; the headline worlds net11.0 against
      net10.0 within error at 0 B, section 3 B0), so a second target would double CI and the site for nothing (L25,
      L26). How a newer runtime stays safe: the unit tests target net10.0 and net11.0, referencing the net10.0 package
      from both, and CI runs them on both runtimes (L27); building them for .NET 11 is how the two fixes below were found. D21 (".NET 10 features only where
      they measure") gets the .NET 11 items of net11.md section 3 as one paragraph with the B0 numbers quoted (a
      decision record may quote).
- [x] (W11: vector loops are new in 4.8, so no entry) **Changelog `### Fixes`** (the version it ships in): a `[ForEach]` method reading a uniform `[InlineArray]` table
      at a row's index (Kernel.Tables) no longer fails to compile in a project on .NET 11 (CS9164: .NET 11's
      `MemoryMarshal.Cast` overloads); `float` / `double` `DegreesToRadians` and `RadiansToDegrees` in a vector loop are
      the runtime's own vector form, so the lanes round as the scalar call does on every runtime (.NET 11 rounds them
      differently from .NET 10). No migration entry: nothing to change in user code.
- [x] (W14: docs: performance page) **The performance page** (en, zh), one sentence: the numbers are .NET 10's, and .NET 11 measured level with them
      on the headline worlds (link the decision record).
- [x] (W14: done: run 53069329876, synced; a class no page shows has no row) **The site's numbers from CI** (L17): the performance page says they come from the Benchmarks workflow on a
      GitHub-hosted runner (a shared machine; the source line names it) and links the workflow; the next sync is
      `tools/perf/sync-ci.sh <run id>` of a `--site` run, which replaces the reference VM's set.
- [x] (W14: docs: only the v4 migration history says .NET 10 only) **Pages that say ".NET 10 only" or "needs .NET 10"** become ".NET 10 and later" where they state the requirement
      (not history): `why-fast.mdx` (".NET 10 only", D15 link), `migrate-from-friflo.mdx`, `vs-defaultecs.mdx`,
      `vs-friflo.mdx`, `vs-arch.mdx`, `vs-unity-entities.mdx`, `faq.mdx` (13, 136), `what-is-ecs.mdx`, `roadmap.mdx`
      (Unity), `comparison.mdx`, `features.mdx`, the seoTitles of `index.mdx` and `getting-started.mdx`, each `.zh.mdx`,
      and the public skill (`skills/easyecs/SKILL.md`: ".NET 10, C# 14", "runtimes older than .NET 10"). Already said
      in package A's lines: README, getting-started, index, faq (38, 126), samples/godot.

## feat-ground-cells (inner-loops leftover (a): a cell method over a `Ground<TTile>` tile)

No new public API: `Cell<TCell, Ground<TTile>>` already ran through the cell pass (the shape is any `ITileShape`); this
branch proves it (TileTests.Cells.cs: a cross stepping the ground in place against the whole ground, SimdMode.Off and
the column walk by hand, bit for bit; a box blur; 0 B) and measures it (TileGroundBenchmark). EECS103 v2 (HandStencil)
now also reports a `ref Tile` stepped by a walk of `Columns(lanes)` with `col.Store` (fix: the cell step, `out TCell`)
when its value is +0 on blank cells, and reads a `Ground<TTile>`'s literal width from TTile.

- guide/performance/grids.mdx + .zh (wherever `Ground<TTile>` and cell methods are taught, with the cell pages of the
  feat-inner-loops section): a ground's field as cells, `Cell<Scent, Ground<Chunk>>` with `out Scent` stepping it; the
  offsets' dy is 0 (one layer); what it costs against the walk by hand: `<BenchTable>` of `TileGroundBenchmark`
  (Cross_Cell / Box_Cell against Cross_Hand512 / Box_Hand512 and SimdMode.Off) once the class is synced.
- guide/help/analyzer.mdx + .zh, EECS103: the stepped walk of columns as a third v2 shape (the code and the fix's
  result); why a value that is not +0 on blank cells keeps the hand-written form (the step leaves skipped rows zero,
  the cell step writes them with the method's blank value; -0 from a negative factor included).
- reference: regenerate after the descriptor's text change (EECS103's description names the stepped walk).
- Built since: a ground cell reading a layer of its tile (feat-ground-layer below).

(checked line by line 2026-12-25: 1 written, 1 added [analyzer], 0 obsolete, 2 internal)

## feat-ground-layer (owner L34: a ground cell reading one layer of its tile)

New public API: `ILayer` (a layer named by a type, `static int Index`) and `Layer<TCell, TTile, TLayer>` (a cell
method's parameter beside a `Cell<TCell, Ground<TTile>>`: the cell of layer `TLayer.Index` of the tall tile under the
ground's cell, `Value` and `[dx, 0, dz]` within the halo). The pass exchanges that layer alone (the hidden
`Tile.ExchangeLayer`, no layers around it) and reads it as one more stream of the row's vector loop. EECS115 names the
layer it cannot read (another tile than the ground's, past the tile's layers, no ground cell).

- guide/performance/grids.mdx + .zh (the ground section, after `Cell<Scent, Ground<Chunk>>`): reading a layer of the
  chunk under the ground (`GroundHeatSystem`: heat spreading except where the top layer is rock) as `You write` (the
  cell method with `Layer<Rock, RockChunk, Top>`, `struct Top : ILayer`) / `The generator writes` (the layer's
  exchange alone, its row at (Index, z), a stream per offset); dy is 0 (one layer; a stencil across layers is a cell of
  the tall tile); a layer of the ground's own buffer is EECS073, and so are two layers of the same cells (one texture per thread); pitfall: byte cells beside float cells keep the
  rows cell by cell (lanes four times as wide: EECS055 says to widen to 2-byte lanes); `<BenchTable>` of
  TileGroundLayerBenchmark (Layer_Cell / Layer_Hand / Layer_Off) once synced.
- guide/help/analyzer.mdx + .zh, EECS115: the three layer reasons with an example each.
- api.mdx + .zh: complexity rows for `Layer<TCell, TTile, TLayer>` (Value, the indexer: O(1)); glossary: no new term
  (layer, ground exist); reference regenerated (layer.zh, ilayer.zh entries exist in tools/docs/ApiDocs/zh). (api: done)
- skills/easyecs/SKILL.md: a ground cell reading its chunk's layer takes `Layer<,,>`, never a `Tile<,>` read at
  `[x, layer, z]` per cell.
- decisions.mdx + .zh: L34's record (the layer a type with a static Index, read like a cell; not chosen: `[Layer(3)]`
  on a `Cell<,>` parameter, a `.Layer(n)` call), with the exchange of one layer and the numbers.
- changelog (coming version, `### New`): ground cells read a layer of their tile; README "What's new".

(checked line by line 2026-12-25: 4 written, 2 added [analyzer, decisions], 0 obsolete, 0 internal)

## feat-lane1-core (backlog Lane 1: C11-C19, the rerun)

- decisions.mdx + .zh (dropped, with numbers; text in owner-review.md): C13 the enumerator's short path for tables
  without holes (the walk's state round-trips through the stack per row; QueryWrite 1.21x), C15 retired entities'
  bits flipped in place (CleanupBenchmark 105.6 -> 133.5 us), C17 `Removed<T>` from a log (the cost is per visited
  row), C14's batch half (a wash; the masked half is 42b8e9d's record if it has one, else one line there). Roadmap
  "Dropped" names them. C11 follows when package E has measured its last variant.
- changelog.mdx + .zh (coming version, `### Performance`): a query over tracked components (`world.Query<...>`) no
  longer calls out per row to stamp it (C12); link guide/changes/change-tracking (what a query stamps: every row it
  visits, before the loop's body sees it, unchanged). decisions.mdx + .zh: a record "a query stamps the rows it visits,
  not its words" (stamping a word ahead was the faster form on paper and was refused: a loop that breaks would report
  rows it never visited to `Changed<T>` passes; the exact form got the win: QueryTick about 0.5-0.6x, numbers in the
  backlog's C12).
- changelog.mdx + .zh (`### Performance`): lookups of a value index keyed by a tuple of integers (`(int, int)` grid
  cells) take about half the time (C18); link the indexes page. decisions.mdx + .zh: a record "integer tuple keys are
  the dictionary's own wrapper key, read element by element": a comparer handed to the dictionary is an interface call
  per hash and compare; a wider load over the narrower stores that wrote the key cannot be forwarded (the BytesKey
  read element by element); numbers in the backlog's C18. guide (indexes, "What it costs") + zh: an integer tuple key
  costs no more than an int key's lookup.

(checked line by line 2026-12-25: 3 written, 0 added, 0 obsolete, 0 internal)

## feat-interleaved-256 (from feat-net11's B1: two-source permutes in Interleaved's 256-bit forms)

- changelog.mdx + .zh, "Performance": on AVX-512 machines whose runtime keeps Vector512 unaccelerated (Intel
  Skylake-SP / X, Cascade Lake, Cooper Lake by default; .NET decides it per CPU:
  https://devblogs.microsoft.com/dotnet/dotnet-8-hardware-intrinsics/), the vector loops' reads and writes of components
  of two or four 4-byte fields take two-source permutes (vpermt2ps / vpermt2pd): fewer shuffles per row.
- decisions.mdx + .zh: a record. Listings (tools/perf/loopbound.sh, REG=ymm, DOTNET_PreferredVectorBitWidth=256):
  KernelBenchmark's Move2 masked loop 10.1 -> 8.1 cycles per vector on Ice Lake, 14.1 -> 8.1 on Skylake-SP; the flat
  loops of Push / Move4 1.8 -> 1.6. Not taken: three fields (6 two-source permutes, all on port 5, 6.0 cycles against
  3.0 for 3 permutes and 6 blends) and four 8-byte fields (8 shuffles either way, 8.0 cycles both, more
  instructions). Numbers (DOTNET_PreferredVectorBitWidth=256, base c3976ef1 against head, two interleaved rounds,
  0 B everywhere; .NET 11 in process: BenchmarkDotNet 0.15 cannot build for a .NET 11 host): Move2GapsGenerated
  0.86-1.00 at 1k rows, 0.92-0.98 at 100k; SlicesBenchmark (an Npc of four floats) 0.81-0.97 in most rows; the
  headline worlds level within the run's noise (control rows without interleaved code moved +-15 % on this VM).
  SlicesBenchmark's Update/1/Entity read 1.7x on .NET 11 in the two full rounds: only in the second in-process
  launch after other classes (launch 1 of the same run 72-89 us against base 80-104); alone in its process
  (--launchCount 3) 81.3 against 85.3 us. An artifact of in-process launches, not of the loop.

(checked line by line 2026-12-25: 0 written, 1 added [decisions], 0 obsolete, 1 internal)

## feat-generated-text-2 (ledger L15: the generated text shortened)

- [x] (W12: D169) **Decision record** (decisions.mdx + zh; extends D135's neighbor on generated text, or a new D): the generated
      text is written as a reader would write it, with the IL unchanged where only the text changes: every type a
      file names twice or more through a file-level alias (`Tidy.Types`: only where a name's position proves a type;
      a closed generic of qualified arguments gets one of its own), parentheses only where precedence or a reader
      needs them (`Tidy.Parentheses`: kept between operators of different kinds and around negative operands), no
      temporary before a store unless a later write of the statement changes what it reads, a pass mask named once
      per vector unless that local would split the job past 32 IL locals, a Set of the type's default with no field.
      Numbers: the benchmark project's generated files 5,048,414 -> 4,509,703 bytes and 39,358 -> 18,687 `global::`;
      the 16,999 method bodies of the benchmark assembly IL-identical for the aliases and parentheses; the
      BenchmarkDotNet A/B of the IL-changing part (backlog `feat-generated-text-2`).
- [x] (W14: docs: queries and threading excerpts refreshed; the part-declaration excerpts were current) **Pages that show generated text "with the `global::` prefixes dropped"** (guide/basics/systems.mdx 650, 749;
      guide/performance/threading.mdx 344, 635; guide/performance/grids.mdx 219; queries.mdx 295-301; each `.zh.mdx`):
      the generated file now names types through `__`-aliases (`__Health`, `__Vec`, `__ForEach`) and without the
      outer parentheses (`__c1_0 = __c1_0 + __c2_0;`, no `var __t = ...` before it). Refresh each excerpt from a build
      with `-p:EmitCompilerGeneratedFiles=true`, and say "trimmed" instead of "global:: dropped".
- [x] (W14: nothing to add) **audit-generator's "The generated text"** already says what `Tidy` does (this branch); the public skill needs
      nothing (users do not write generated text).

## feat-lane-kernel (ledger L33: the lane kernel rolled out for flat jobs, package D)

- [x] (W12: D149) **Decision record** (decisions.mdx + zh, a new D): a flat [ForEach] job's vector loop is one step written over
      Core's lane types (`ILane<TSelf, T>`, `Lane512/256/128<T>`) and Core's `LaneKernel` walks it at 512, 256, then
      128 bits (512 only where `Vector512.IsHardwareAccelerated`), the rows after it the method's; the shape (4-byte
      float / int lanes, straight-line arithmetic, constants as the only uniforms, no mask, reduction, structural
      change, wide or interleaved component) is `SystemGenerator.LaneStepOf`, read from `Kernel.Code`. Why: one body
      per job instead of one per width (Integrate's job 4,304 -> 2,372 bytes), the 128-bit step for the rows a wider
      vector leaves (up to 3 rows run the method, against 7 after a 256-bit loop today), measured level on the study (two rounds) and on this
      branch's A/B (the numbers of `scratchpad/kernelD/ab.sh`, to fill in). Considered: the width form
      (`Lane<W, T>`, one type parameter for every element type; the same machine code, kept in the benchmark
      project for package F), the step in the job itself (a parallel job is a struct and holds no ref fields), every
      shape at once (conditions, uniforms and reductions measured slower through a lane struct: lane-kernel.md).
- [x] (W14: docs: vector-loops shows the line; systems has no jitdisasm text now) **guide/basics/systems.mdx (+ zh)**: the schedule example's Move line now reads "vector (lane kernel: Vector512,
      Vector256, Vector128), flat, masked words vector" (changed on this branch); the paragraph after it says
      `tools/perf/jitdisasm.sh <project> 'EasyEcs.World:Masked'` shows the loop: a kernel job's loop is in
      `'EasyEcs.LaneKernel:Walk'` (one listing per width). Say so, and that the job's text is a `__Lanes` struct with
      one `Step`.
- [x] (W14: docs: vector-loops, 'what the loop does' and the schedule example) **The vector-loop guide page** (guide/performance, where the widths are explained): the widths a job runs at
      (a flat job: 512, 256, 128, then the method; other jobs: Vector512, then Vector<T>, then the method), and what
      makes a job flat (the shape above, in users' words: arithmetic of the row's fields and constants). The public
      skill (skills/easyecs) needs nothing: users write the same methods.
- [x] (W14: the demo rebuilt with every merge that changes Core or the demo) **The live demo**: Core changed, so `bun run demo:build` and commit `docs/public/demo` with its `source.sha256`
      (CI compares it) before the merge to master.
- [x] (W11: covered by the vector-loop entries, new in 4.8) **Changelog (Performance)**: the vector loop of a flat [ForEach] method (straight-line arithmetic of its
      components' fields) also runs its rows left after the widest vector at 256 and 128 bits; the generated file of
      such a method is about half as long. Only if the A/B is level or better.

## feat-lane-shapes (owner L33: the lane kernel's shapes after package F; one section per shape that ships)

- [x] (W14: docs: vector-loops body list; the rest is internal) **Shape 1, `++` / `--`** (branch feat-lane-shapes-step): the vector-loop guide page's "what makes a job flat"
      (feat-lane-kernel's item) gains "a counter's `++` or `--`"; the decision record of the lane kernel names it with
      the literals among the constants. No changelog line of its own: the same machine code as the emitted loops at
      512 and 256 bits, plus the 128-bit width for the rows a 256-bit vector leaves (feat-lane-kernel's Performance line
      covers it). A/B numbers: lane-kernel.md, "feat-lane-shapes".
- [x] (W14: docs: vector-loops, uniform values) **Shape 2, a parameter's value** (branch feat-lane-shapes-uniform): the same page's "what makes a job flat" says
      the uniforms are a singleton's value or a value the pass is given (an entry point's argument, a lambda pass's
      value), not a singleton's alone; KernelBenchmark's or LambdaPassBenchmark's "a lambda pass gets the method's vector
      loop" prose stays true. No changelog line of its own (feat-lane-kernel's Performance line covers it). A/B numbers:
      lane-kernel.md, "Shape 2".
- [x] (W14: docs: threading#reductions; widths are internal) **Shape 3, integer reductions** (branch feat-lane-shapes-reduce): the vector-loop guide page's "what makes a job
      flat" gains a reduction of a whole run into int sums, Min / Max and a sum under one equality (and a long sum of
      ints), its masked words and float reductions keeping the emitted loops; the reductions page (Reduce<T>) says
      such a pass runs the lane kernel's widths (a 128-bit vector for the rows a 256-bit one leaves). The decision
      record of the lane kernel names the cause of the study's slower Tally (constants written in the loop, folded as
      loads) and the walk holding its partial result by reference. No changelog line of its own (feat-lane-kernel's
      Performance line covers it). A/B numbers: lane-kernel.md, "Shape 3".
- [x] (W14: docs: vector-loops body list; the rest is internal) **Shape 4, selects under one comparison and Min / Max** (branch feat-lane-shapes-select): the vector-loop guide
      page's "what makes a job flat" gains a select under one comparison (a ternary or an `if` writing under one
      `<`, `>`, `==`, `!=`, int `<=` / `>=`; a mask used by several writes), Min / Max, `MathF.Sqrt` and a count of a
      comparison, and says masks combined with `&&` / `||` and float `<=` / `>=` under a select keep the emitted loops.
      The decision record of the lane kernel names the cause of Step's first slower run (Min / Max constants: a load in
      the loop, or the IEEE sequence through a lane struct) and `MinConstant`. The changelog's Performance line may name
      the selects (Cycle and Expire 1.8-2x at AVX-512, masked words 1.1-1.6x under SSE: KernelBenchmark's rows, the
      site's numbers once CI reruns them). A/B numbers: lane-kernel.md, "Shape 4".
- [x] (W14: internal: the results are unchanged) **Shape 5, float reductions** (branch feat-lane-shapes-float): the vector-loop guide page's "what makes a job
      flat" gains a float Min / Max and a FloatMode.Fast sum of one-field components, and says a float sum keeps the
      emitted loops' result bit for bit (the same pairing, 512 bits then `Vector<T>`'s width, the rest the method's,
      so the bits do not change when a job moves to the kernel). The decision record of the lane kernel names why a
      float sum's walk takes `RunVectorT`'s widths and not `Run`'s, and the cause of the first slower run (a parameter
      more in `Ends` moving a loop's alignment). No changelog line of its own (level, no speed to claim). A/B numbers:
      lane-kernel.md, "Shape 5".
- [x] (W14: docs: vector-loops body list; the rest is internal) **Shape 6, masks combined and a `Maybe<T>`'s presence** (branch feat-lane-shapes-masks): the vector-loop guide
      page's "what makes a job flat" gains selects under masks combined with `&&`, `||`, `!` (bool locals, a switch's
      arms and guards, a label of two values) and an optional component (`ReadOnlyMaybe<T>`, a tag's included), and
      says a comparison two conditions share (a bool local in both) keeps the emitted loops, as a float `<=` / `>=`
      does. The decision record of the lane kernel names why masks combined are trees of selects at 512 bits and
      vectors at the other widths (a mask register per comparison against `vpmovm2d` through a lane struct; a blend of
      up to three instructions without mask registers), why the two forms are two methods (`ILaneForms4`,
      `LaneKernel.Forms`: both in one body cost the runner's inlining budget), and why a masked step never costs the
      whole run its inlined walk (Cool). The changelog's Performance line may name Optional (a `Maybe<T>` at AVX-512)
      and MaybeParameter under SSE, from the site's numbers once CI reruns them. A/B numbers: lane-kernel.md, "Shape 6".
- [x] (W14: docs: vector-loops#several-fields; the rest is internal) **Shape 7, components of several fields used apart** (branch feat-lane-shapes-interleaved): the vector-loop
      guide page's "what makes a job flat" gains a component of several fields whose fields are used apart (not alike,
      which was already a flat loop), with what keeps the emitted loops there: selects under masks combined, a field of
      another type than its first, a float sum, and a method of a system's fused walk past the walk's share; and says
      such a job runs at 512 and 256 bits on x64 (AVX2 or AVX-512) and at 128 on ARM64, the rows after them the method's,
      as before. The decision record of the lane kernel names why the permutes' index vectors are arguments the walk
      reads before its loop (read inside the lane members, a load each a vector), why masks combined keep the loops over
      interleaved fields (the trees' blends on the permutes' port), and why a system's fused methods share one walk's
      budget (Vitals: the runner past the JIT's 512 locals). No changelog line of its own unless the A/B shows a win
      (lane-kernel.md, "Shape 7").
- [x] (W14: docs: vector-loops, lane sizes; the rest is internal) **Shape 8, every primitive lane size a vector holds** (branch feat-lane-shapes-sizes): the vector-loop guide
      page says a job over byte, sbyte, short, ushort, double or long columns (Kernel.Narrow's saturating sums, shifts
      and masks, a long column beside int ones) runs at 512 / 256 / 128 bits like a 4-byte one, and what keeps its
      emitted loops: a reduction or a flat loop of lanes other than 4 bytes, an optional of byte lanes, marked rows,
      a masked word of a widened column, 8-byte fields interleaved, a mask negated over lanes other than 4 bytes. The decision record of the lane kernel names why
      each size is its own walk interface and runner (one type parameter more moved every runner's prologue, shape 5)
      and why a difference under a comparison is one member (`SubtractWhere*`: the select of a separate difference
      was a blend more than the emitted loop's masked subtract). No changelog line of its own unless the A/B shows a
      win (lane-kernel.md, "Shape 8").
- [x] (W14: docs: vector-loops#several-fields) **Shape 9, 8-byte fields used apart** (branch feat-lane-shapes-structs): the vector-loop guide page says a
      component of several double or long fields used apart (`Travel`: three doubles) runs at 512 bits and at 256 with
      AVX2 (128 on ARM64), that `Math.FusedMultiplyAdd` and `Math.Min` / `Math.Max` of a double constant stay one
      instruction, and that Kernel.Wide's gathers keep their emitted loops (why: index vectors per width). The decision
      record names why a difference under a comparison is one member at every lane size (`SubtractWhere*`: Cycle
      -17..-21 % under SSE). Changelog: Travel-shaped jobs 12-36 % faster at default widths (lane-kernel.md, "Shape 9").
- [x] (W14: docs: vector-loops body list) **Shape 10, integer quotients and conversions** (branch feat-lane-shapes-convert): the vector-loop guide
      page says a job that converts between int and float (`(int)f`, `(float)n`), divides integers by a column
      (`LaneMath.Quotient`), shifts 4-byte lanes or reads a field of another type than its column (an int field read
      beside floats) runs on the lane kernel at 512 / 256 / 128 bits, and that `(int)f` keeps C#'s saturating result
      (NaN to 0, out of range to int.MinValue / int.MaxValue as the method gives) bit for bit. The decision record of
      the lane kernel names why a conversion's constants are arguments (read inside the member the JIT left them as
      memory operands in the loop: Quantize 4-13 % slower). Changelog: Ratio-shaped jobs 5.5-6.3x and Quantize-shaped
      jobs 13-15 % faster without AVX2 (lane-kernel.md, "Shape 10").
- [x] (W14: docs: vector-loops body list; the rest is internal) **Shape 11, negated masks** (branch feat-lane-shapes-negated): the vector-loop guide page says a job whose
      condition negates a mask over 1, 2 or 8-byte fields (`!flag`, `a != b` under `&&`, `!(x > y)`) runs on the lane
      kernel at 512 / 256 / 128 bits (a negation alone under a select, `!a && !b` choosing between two values, too
      since shape 13). The decision record of the lane kernel names why a negated mask is one member
      (`AndNot`: the JIT forms no and-not across the lane structs) and why each width walks a copy of the job (a job by
      reference reloaded its column refs per vector: Wake 18 % slower with AVX2). No changelog line: the A/B is level
      or faster, with no headline row (lane-kernel.md, "Shape 11").
- [x] (W14: docs: vector-loops#several-fields says which whole values get a loop) **Shape 12, whole values of 16 to 64 bytes** (branch feat-lane-shapes-whole): the vector-loop guide page says
      a component holding one struct of 5 to 16 fields of one 4- or 8-byte type (eight int stats, a 4x4 matrix, eight
      doubles) gets a vector loop when the method does the same to each field (stats recomputed, grown by a level), a
      component of one field beside it read as the row's value; and that a whole value only copied, or written under a
      condition, stays scalar on purpose, with EECS055's reasons quoted (the method's struct copy is already vector
      moves; a select would store every row where the method copies the passing rows). The analyzer page's EECS055
      gains the two reasons. The decision record of the lane kernel names the two refusals and their numbers. A
      changelog line (Performance): stats recomputed from a base, 3x faster at 1,000 rows (lane-kernel.md, "Shape 12"). (changelog: no line, vector loops are new in 4.8)
- [x] (W14: nothing user-facing) **Shape 13, selects under nots alone** (branch feat-lane-shapes-calm): no new guide line beyond shape 11's
      (a negated condition over 1, 2 or 8-byte fields runs on the lane kernel, now also `!a && !b` / `!a || !b`
      choosing between two values). The decision record of the lane kernel names the rewrite (a select's arms swapped
      over the mask without its nots, De Morgan for an and or an or of nots). No changelog line: the moved jobs were
      vector loops already and the A/B is level (lane-kernel.md, "Shape 13").
- [x] (W14: nothing user-facing) **Shape 14, selects against a zero arm** (branch feat-lane-shapes-zero): no new guide line (no job changes
      whether it is a vector loop). The decision record of the lane kernel names the rule: a select against a proven
      +0 arm is an and / and-not of its mask at 256 and 128 bits, the 512-bit fused members keep their select (a mask
      register made a vector costs more), `-0` keeps its select, and why the generator does it (the JIT folds only a
      zero it sees). No changelog line: level (lane-kernel.md, "Shape 14").
- [x] (W14: docs: api.mdx rows, reference/iforeachmasked) **Shape 31, masked words' reductions folded once per table** (branch feat-lane-shapes-31): a public member,
      `IForEachMasked<T...>.FoldWords<TSelf>(ref TSelf job)` (static virtual, default nothing; the masked runner calls it
      before a table's first word and after its last): its zh entry in `tools/docs/ApiDocs/zh/` and the reference
      regenerated, a complexity row in `api.mdx` + `.zh.mdx` (O(1) per table, the job's). The vector-loop guide page's
      masked words: a reduction of several accumulators or a Min / Max folds once per table, a kept row and one sum
      per word. Changelog (Performance): reductions over tables whose rows are tested (holes, change filters) faster
      (SpreadHoles 0.42-0.93 of the time, TallyHoles 0.82-0.96; lane-kernel.md, "Shape 31"). A decision record: the
      carrier per thread and job type, and the forms dropped (fields, thread statics of vector type, carried through
      the loop).
- [x] (W14: docs: vector-loops; the members are hidden from the reference) **Shape 32, a vector type's equality, skipped stores, masked stores, spread beside 2-4 fields** (branch
      feat-lane-shapes-32): a public member, `Interleaved.StoreSelected<T>(Vector512<T> mask, Vector512<T> value, ref T
      at, nuint lane)` (AVX-512's masked store over a ref; generated code only): its zh entry in `tools/docs/ApiDocs/zh/`
      and the reference regenerated, a complexity row in `api.mdx` + `.zh.mdx` (O(1), one store). The vector-loop guide
      page: a Vector2 / 3 / 4's `==` / `!=` is a vector loop (the and of its fields' equalities, NaN unequal, the zeros
      equal) at AVX-512 (whole runs at 512 bits alone; below it a pass of its own runs the method row by row, a fused
      walk the method's rows inside the masked job); a method whose every write is under its last `if` skips a vector of rows none passes before its stores
      (the emitted loops; the lane kernel's step keeps its stores); a whole value written under a condition of 32 bytes
      or less a row is stored under a mask at AVX-512 (no other width: the rows run the method there), a row of 64
      bytes stays scalar; a component of one field beside 2 or 4 fields of its type is its row's value spread over the
      row's lanes. Changelog (Performance): Sync-style passes (a Vector4 compared and copied) and Respawn-style resets of
      a 32-byte value under a condition now vector loops (numbers: lane-kernel.md, "Shape 32"). A decision record: the
      masked store only where a vector holds several rows, and why the skip is the emitted loops' alone.
- [x] (W14: nothing user-facing beyond the != operator in the body list) **Shape 33, the spread constant hoisted, a vector type's != compared as the rows lie** (branch
      feat-lane-shapes-33): no public API (`Interleaved.Rows` / `RowsIn512` gained a spread argument and
      `Interleaved.Spread` / `SpreadIn512` are new, all EditorBrowsable(Never), generated code only). The vector-loop
      guide page: a Vector2 / Vector4 `!=` of two whole components (Sync's `facing.Value != sent.Value`) is also a vector
      loop below AVX-512 (AVX2, 256 bits): the rows compared as they lie, a vector of equal rows skipped, the method on the
      rows after one that differs; its schedule line "whole runs Vector512 or rows compared in Vector256". Changelog
      (Performance): Sync-style passes over rows that rarely change faster without AVX-512 (numbers: lane-kernel.md,
      "Shape 33"). A decision record: the row test's blocks (why untested blocks, why 256 doubling: Mirror's numbers),
      and why the lane kernel's step has no skip (the pass rate is not in the code; owner-review.md).
- [x] (W14: docs: vector-loops, 'Few rows written') **Shape 34, the skip that tunes itself, and what a skipped vector does not load** (branch feat-lane-shapes-34): no
      user-facing API (`ILaneSkips4`, `LaneKernel.RunSkipping` / `Skips` / `NextBlock` / `SkipStart` and `ILane`'s Any /
      All comparisons are public for generated code only). The vector-loop guide page: a method whose every write is under
      its last `if` leaves out vectors none of whose rows pass, without a hint: long runs test, then run blocks untested
      while rows keep passing; a method writing several fields a row tests every vector and loads only what the condition
      reads first. Changelog (Performance): passes that write few of their rows (numbers: lane-kernel.md, "Shape 34"). A
      decision record: why the skip tunes itself instead of taking a hint (L53), the block sizes, why one written lane and
      several take different forms, and the row that lost; it replaces shape 33's "no skip in the step".
- [x] (W14: nothing user-facing beyond 'Few rows written') **Shape 35, the row test's blocks of mixed rows on the vector loop** (branch feat-lane-shapes-35): no user-facing API
      (`RowBlocks` is public, EditorBrowsable(Never), for generated code only). The vector-loop guide page: below AVX-512 a
      `!=` of two whole Vector2 / Vector4 components skips equal rows, runs the method where rows all change or rarely
      do, and the vector loop where they mix, decided by the run itself. Changelog (Performance): such passes over rows
      that change at random faster without AVX-512 (numbers: lane-kernel.md, "Shape 35"). Fixes: a method with such
      a `!=` that also takes a `Maybe<T>` did not compile. Extend shape 33's decision
      record: the sample, its two thresholds, why the blocks stay at 256 rows where rows differ now and then.

## fix-allocation-tests-warmup (0 B tests failing under load; a decision draft, and one changelog line)

- **Causes, traced in loaded runs** (4 copies of AllocationTests + NeighborTests at once, AVX-512 off; an
  EventListener on the JIT and GC events, GCSampledObjectAllocationHigh enabled from startup for the types):
  1. A JIT compile on the measuring thread allocates: an on-stack replacement, 168 B (a `string` and a
     `System.Reflection.Metadata.TypeName`, the runtime parsing a type name while compiling). NeighborTests' lists
     pass, 336 B: after 200 fixed runs the window held 7 compiles on this thread (the measured lambda, compiled
     only there, and the replacements of the lists' rare paths: `PairState.Build`, `Moved`, `Save`, the job's rows),
     2 of them 168 B each. Rare paths stay at Tier0 and compile late (runs 12, 59, 71, 90, 92 of one run).
  2. `ParallelReductionsScratchAndLookupsDoNotAllocate`: 120 B (`List<int>` and its `int[16]`) at update 2, 218
     or 1,386 with no compile: SumDigits' `Scratch<T>` list is made on a thread's first row, and the stage hands its
     chunks to any thread, so the measuring thread may run its first row late (the documented contract).
  3. `OrderedWalksRelationsCascadesAndCleanupDoNotAllocate`, 0.2 to 4.3 MB, no compile: the test's frame never
     removed a link (it unlinked a party 7 seats off), 1 link more a frame, buffers and the index's lists doubling;
     a longer warm-up put a doubling in the window.
  4. Core: `ForPairsParallel` cut a merging job (a `Reduce<T>` of pairs) by the measured cost: its chunk
     boundaries, where partial results combine, followed timing, and a run slower than any before grew the copies
     it keeps (marked "warm-up only"). Forced slower in a test the cut went from 32 clusters a chunk to 8.
     `PassesWithResultsAndMutsAllocateNothingOnceWarm` failed with 8,216 B under load (1 compile in the window);
     not attributed to this growth with certainty, and it did not recur after the fixes.
- **Decision draft.** Every 0 B check of code run again and again goes through `Allocations.Steady(step, least,
  runs)`: warm up that same delegate until no method compiled in the process and nothing was allocated on the
  measuring thread for a stretch following the longest gap between this thread's compiles (at least 40 runs and
  0.5 s, at most 30 s), then measure. No retry of a failed measurement; a failure prints the compiles on this
  thread in the window. Considered: tiering or OSR off for the tests (other code than users run); longer fixed
  warm-ups (they race the tiering backlog). A merging parallel pair pass is cut by count (`MergedChunkRows`, the
  rule merging [ForEach] passes already had).
- **Changelog (Fixes):** a parallel pair method with a `Reduce<T>` combines its chunks at boundaries that depend on
  the row count only, never on how long earlier runs took, and no longer allocates when a run is slower than any
  before. Links: guide/performance/threading or the pair page.
- **Proof.** The reproduction (4 copies at once of AllocationTests, NeighborTests and ScratchTests, net11.0, AVX-512
  off), which failed 3 of 32 runs before: 24 of 24 in a row after (and 24 of 24 before the links fix, the other
  causes fixed). Full suite 4,379 passed on net10.0 and net11.0; build 0 warnings; inlining.sh 0.
- **Measured (follow-up, PairsBenchmark.GeneratedParallelResult, new: a parallel pair method into a Reduce<T>;
  net10.0, AVX-512, 4 cores, default job, base = main with Pairs.cs and World.Parallel.cs of 6d4451c2, each side
  from its own root).** No benchmark ran a merging pair pass before. Round 1, base (cut by cost) against cut by count
  with the 1,024-row floor: Crowd 1,000 35.0 -> 98.4 us (2.8x: one chunk on the caller), Crowd 10,000 506 -> 544,
  Crowd 100,000 4,863 -> 5,067, Sparse 1,000 12.2 -> 12.3, Sparse 10,000 124 -> 136, Sparse 100,000 1,634 -> 1,557
  (all but the first within their error); the control GeneratedParallel (not merging) level (31.8 / 29.6,
  266 / 266, 2,758 / 2,830 us). Tuned by count (cc679f31): a pair pass's floor is 64 rows, one word, so it still
  makes 16 chunks at any thread count and cost. Its A/B, two rounds (base / head, us): Crowd 1,000 35.6 / 33.6 and
  31.0 / 32.7 (level again); Crowd 10,000 520 / 495 and 506 / 535; Crowd 100,000 5,154 / 5,278 and 4,668 / 5,199;
  Sparse 1,000 11.5 / 11.2 and 12.8 / 11.4; Sparse 10,000 123 / 121 and 131 / 126; Sparse 100,000 1,496 / 1,578
  and 1,671 / 1,583: every row within its error (+-7-10 %), the control GeneratedParallel moving as much
  (2,940 / 2,746, 2,572 / 2,781). 0 B on both sides.

(checked line by line 2026-12-25: 1 written, 0 added, 0 obsolete, 4 internal)

## feat-lane-walk (package F, form 1: uniforms in the lane kernel's walk; only if its A/B ships)

- [x] (W12: D149) **Decision record** (with feat-lane-kernel's, or its own D): a lane job is one walk per width (`ILaneWalk4`),
      its loop written in the job and Core calling it per width, so a uniform (a singleton's value) is broadcast before
      the loop: RyuJIT's loop hoisting declines a cheap tree such as a broadcast once the loop's count of vector locals
      reaches the registers it assumes, and a lane struct's inlined temporaries count (lane-kernel.md, package F).
      Considered: the step per vector (package D's form: the broadcast left in the loop), uniforms passed to the step
      as lane parameters (one parameter list per job). The A/B's numbers (`scratchpad/kernelF/ab.sh`) to fill in.
- [x] (W14: docs: systems has no such text now; vector-loops shows the schedule lines) **guide/basics/systems.mdx (+ zh)**: feat-lane-kernel's item says the job's text is a `__Lanes` struct with
      one `Step`: it is one `Walk` now (its loop, the uniforms broadcast before it).
- [x] (W14: docs: vector-loops, uniform values) **The vector-loop guide page**: what makes a job flat gains "a singleton's value or a parameter among the
      arithmetic".

## chunk-floor-by-bytes (owner, L31, L32: a merging pass's chunks from its rows and its bytes per row)

- [x] (W12: D125) **Decision record** (extends D125, `decisions.mdx` + `.zh.mdx`): a pass that merges per chunk (`Reduce<T>`,
      `Emit<T>`, a merging pair pass) cuts `max(floor, NextPowerOfTwo(rows) / 64)` rows a chunk, the floor
      `NextPowerOfTwo(MinChunkBytes / bytesPerRow)` and at least 64 (one presence word); whole 4,096-row blocks when it
      stamps; at most `MaxChunkSize`. Bytes per row: the generated job's hidden `RowBytes` (its query's components, its
      `Maybe<T>` ones, the entity's id when it takes the entity; a hand-written job's default is the sizes of its type
      arguments); a pair pass's is a neighbor's point and `[Neighbor]` components times the neighbors a row meets
      (`PairRun.NeighborsPerRow`: the run's lists, else its clusters' ranges). Never the core count or a measured cost:
      the same bits on every thread count and run. Considered: K = 64 with a 64-row floor (4-11x slower on small cheap
      merging passes, d1ca87c7), the per-kind floors (64 rows for pairs, 1,024 for `[ForEach]`, cc679f31). The numbers:
      the A/B of the branch (backlog entry). Note what the pair floor still depends on: the neighbors of a cluster's
      ranges grow with the cluster's size (`Vector<float>.Count`), so the floor of a pair pass without lists can differ
      between an AVX-512 and an ARM64 machine (never between thread counts or runs).
      The numbers: 3-repeat interleaved --dev screens at 32 KB (49 chunks at 100,000 Spots) against base a1977453: level (not slower beyond both error bars in 2 of 3 repeats; EmitParallel 10,000 11.2-11.9 us against 13.7-14.9, 100,000 48.9-68.5 us against 49.0-65.2, LowestVector 1,000 to 1,000,000 rows level, 0 B everywhere), so `MinChunkBytes` stays 32 KB and `MergedChunks` 64; 32 KB with `MergedChunks` = 16 and 64 KB were also level.
- [x] (W14: the XML docs no longer say 16 chunks) **Stale text** (public XML docs, with their zh entries in `tools/docs/ApiDocs/zh/`): `Reduce.cs` ("16 chunks of
      1,024 to 16,384 rows"), `ForEachAttributes.cs` (`ChunkSize`: "16 chunks"), the `ForEachParallel` family's summary in
      `ArityGenerator.cs` ("16 for a job that merges"); the pages `reference/reduce.mdx`, `reference/foreachattribute.mdx`
      (regenerated), `guide/performance/threading` where it says how a reducing pass is cut, D125's text.
- [x] (W11: `Reduce`/`Emit` are new in 4.8, so no entry) **Changelog (Performance or Fixes, by the numbers):** a parallel `Reduce<T>` / `Emit<T>` pass cuts its chunks
      from its rows and the bytes each row reads; a float result is still the same at any thread count.
- [x] (W14: DocCheck reports 0 problems) **DocCheck: 28 problems on 1a91ea47 (fix-generated-dead-lines merged), none on the pages that branch touched.**
      The 16 above (guide/help/analyzer, guide/performance/grids), plus 12 EECS055 warnings on pages whose fences use the
      entity in the method: ecs-principles (en + zh, `Tick`: two structural changes, `RemoveBurning` and `SetDead`: split
      the method), migrate-from-arch and vs-arch (en + zh, `Fight`: `entity.Id.Index`), migrate-from-arch, migrate-from-friflo
      and vs-friflo (en + zh, `CheckDeath`: `entity.HasNpc`; read the tag as `[With<Npc>]` or a `Maybe<Npc>`). For the docs
      pass: a migration or comparison page may keep the scalar form on purpose (mark the fence `doccheck=expect-EECS055`
      and say why), a principles page shows the form users should copy.

## perf-align-prefetch (owner, 2026-11-16: alignment and prefetch of the vector loops)

- [x] (W12: D126) **Decision record** (`decisions.mdx` + `.zh.mdx`): a masked word goes to its job from the cache line of its
      first passing row (`max(first, low & -line)`, `line` the rows of a line in every column), so the job's vectors
      load and store whole lines; not from the word's first row (scans rows that do not pass: HurtHot 1k 1.28 / 1.15).
      Considered and dropped, with their causes: prefetching the next small table's columns (the chase to its metadata
      costs more than the head lines save, in the L2 and past it) and prefetching the next page's first line per column
      (level to slower). Numbers: microarch.md, "perf-align-prefetch".
- [x] (W14: docs: architecture#memory-layout) **Guide** (`guide/performance`, where memory layout or alignment is described): columns start on a cache line and
      every vector of a walk loads whole lines, holes included; sequential reads are left to the hardware prefetcher.

## perf-c0ab (backlog C0a, C0b)

- [x] (W12: D177) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside D22 / D130): the runner calls every item through one
      NoInlining call (`RunItem`): dynamic PGO otherwise inlines a monomorphic job into the runner's try / finally, where
      its loop kept its constants in memory (a light ParallelFor 1.35x its serial loop). Numbers: backlog C0a.
- [x] (W12: D156) **Decision record** (or the tiles' record of the tile-load interceptors): a column loop from 0 or later loads at
      its column zero-extended plus a constant (one index per column, the offsets in the displacements); the first form
      overran the stencil method's inline budget and was dropped, the shipped one checks a numeric bound with `Fits`.
      Numbers: backlog C0b.
- [x] (W14: docs: threading, ParallelFor (EECS133)) **Guide** (`guide/performance/threading`, ParallelFor): a job whose Execute is one loop over its elements runs that
      loop scalar; the lambda form gets the vector loop (LightLambda 2.3x faster than LightParallelFor at 10k, 1.6x at 100k, once
      the runner's cost is gone). Already the advice of EECS133; say it also where `IForSpan<T>` is introduced.
- [x] (W14: no entry: ParallelFor is new in 4.8) **Changelog (Performance):** a parallel pass or ParallelFor whose job dynamic PGO inlined into the runner ran its
      loop slower than alone (up to 1.35x for light jobs); tile loads in a column loop share one index per column.

## perf-c0cd (backlog C0c, C0d)

- [x] (W12: D177) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside the records of MergedChunks / MinChunkBytes, owner L31 /
      L32): a parallel pass that merges (Reduce<T>, Emit<T>) and whose rows fit one chunk of its count cut runs that
      chunk on the calling thread without cutting: its serial form, the same bits. Why: the cut, the runner and the
      merge cost 1.1x a float sum of 1,000 rows and 1.35x an integer sum's vector loop. Considered: a cost threshold
      (the cut by count must not follow the machine), running a few chunks without the runner (dropped: C0f's numbers).
      Numbers: backlog C0c.
- [x] (W14: docs: threading best practices, 'Small work stays serial') **Guide** (`guide/performance/threading` or the Reduce<T> page, where its chunks are described): a parallel pass
      with Reduce<T> or Emit<T> over fewer rows than one chunk (32 KB of the columns it reads) costs what the serial
      method does, so `Parallel = true` costs nothing on small worlds; compare a parallel pass with the same method
      serial, not with a hand-written ref value (a sum's serial Reduce is a vector loop).
- [x] (W14: the XML docs no longer say 16 chunks) **Stale XML docs** (with their zh entries in `tools/docs/ApiDocs/zh`): `Reduce<T>` and `ForEachAttribute.ChunkSize`
      say a merging pass cuts 16 chunks of 1,024 to 16,384 rows, and the generated `ForEach*Parallel` summary says "16
      for a job that merges": it is MergedChunks (64) with the MinChunkBytes floor, and now one chunk runs uncut.
- [x] (W11: `Reduce`/`Emit` are new in 4.8, so no entry) **Changelog (Performance):** small parallel reductions and emits (fewer rows than one chunk) run as fast as the
      serial method (up to 1.3x faster than before at 1,000 rows).
- [x] (W14: roadmap: none) **Roadmap:** none.

## perf-c0e-c11 (backlog C0e, C11)

- [x] (W12: D22) **Decision record** (`decisions.mdx` + `.zh.mdx`): extend [D22](/en/docs/decisions#d22-parallel-runs-use-the-thread-pool-and-wake-helpers-only-when-they-pay)
      (or a new record beside it, cross-linked from D22 and D130): helpers are kept while a run with them is a fifth
      faster than its items' summed thread time and not a quarter slower than a run alone measured while wide (one run
      in a period, the first after four runs, then 16 to 1,024 runs apart); a work moved alone by a run alone keeps
      that test at its probes with helpers, one moved alone by the summed time comes back by it. Why: items contending
      for a shared line (an interlocked total, a lock, a ConcurrentQueue) took 25 times longer each with helpers, so
      the summed time stayed four times the wide run while one thread was six times faster; the contended rows went
      from 4-13x slower than one thread to their serial cost (0.04x-0.21x of before). Considered: the alone test in
      both directions without a margin (v2) and with a quarter both ways (v3), each stuck a light or heavy pass alone
      because a probe pays for moving the rows from the other kind's caches; costs learned from runs alone only (the
      probes are 2-4x a steady run alone); the probes' cost (about 0.3 % of a wide work at 1,024 runs). Numbers:
      backlog C0e. D22's text ("a fifth faster than its work ... a probe of four runs with helpers") and D130's "the
      runs it already times" stay true but must name the run alone.
- [x] (W14: docs: threading#best-practices and 'what it costs', architecture (waking)) **Guide** (`guide/performance/threading`, where waking helpers is described, and `architecture.mdx`,
      `why-fast.mdx` (its mermaid: "a fifth faster than the work")): helpers stay while they beat a run alone too, which
      the runner measures now and then while wide; a parallel pass whose rows contend (a shared total updated per row,
      a lock, a concurrent queue) now runs on one thread at its serial cost instead of several times slower, but
      Reduce<T> / Emit<T> remain the forms to write (they scale; the contended forms only stop losing).
- [x] (W11: changelog performance, the parallel passes line, no numbers) **Changelog (Performance):** parallel passes whose rows contend for shared state (Interlocked, a lock, a
      ConcurrentQueue) run at their serial cost (5x to 25x faster than before, link the threading page).
- [x] (W14: roadmap: none) **Roadmap:** none (a fix of an existing feature).

## perf-c0f (backlog C0f)

- [x] (W12: D22) **Decision record** (beside the C0e / C11 record of perf-c0e-c11, or in it; cross-linked from D22 and D130): a
      parallel pass whose work runs alone walks its chunks in place (no cut kept, no runner), each chunk merged as it
      ends, so its result keeps the bits of the cut; a settled run alone is timed one run in eight after the first eight
      (a pair of clock reads is about 50 ns). Why: SumParallelReduce at 10,000 rows cost 1.33x its serial pass; now
      1.18x (0.87x of before). Considered: going around the runner in RunChunks (5 %), the alone path inline in the
      generated pass (its one-chunk path 1.2x slower: the method grew). Numbers: backlog C0f.
- [x] (W14: docs: threading best practices) **Guide** (`guide/performance/threading`, where a pass running alone is described): such a pass costs about its
      serial form plus its cut; nothing to write differently.
- [x] (W11: `Reduce`/`Emit` are new in 4.8, so no entry) **Changelog (Performance):** a parallel pass with a `Reduce<T>` or `Emit<T>` that runs on one thread costs less
      (a short pass about 15 % less; link the threading page).
- [x] (W14: roadmap: none) **Roadmap:** none.

## research-pair-churn (backlog research-pair-churn: rows that come and go every tick)

- [x] (W12: D154) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside D137 and the pair records): a pair pass finds its cluster
      pairs through a grid over the two axes the boxes spread the most along (cells about a box wide; boxes wider than
      four cells walk the other side's grid), not a sweep along one axis: the sweep met every box of its strip across
      the map, O(boxes^1.5) (330 boxes walked per box at 100,000 rows); the lists by two counting sorts. Numbers: backlog
      research-pair-churn (draw 27.8 -> 12 ms per draw at 100,000 churned rows, 3.1 -> 1.1 ms at 10,000; PairLists 0.52-0.98 of base).
- [x] (W12: D137) **Decision record**: an ordered table is sorted sooner than its cadence when the pair passes paid, since its sort,
      for its rows out of place (joined past the sorted rows or moved into a removed one's place) what a sort costs, the
      next update's passes counted at the last update's cost per such row (ski rental, `RowOrder.SortCost` = 100 row
      pairs a row, screened against 30 / 300 / 1,000 and a sort every update); rows that only move never ask. What was
      considered: a sort once one cluster in 32 is disturbed (the probe), a sort every update, inserting new rows into
      their clusters or sorting only the disturbed part (any permutation within the holes moves a row n/sqrt(k) places
      on average; an order-keeping repair moves O(n) rows, as a sort does). Numbers: backlog research-pair-churn.
- [x] (W14: docs: pairs#row-order) **Guide** (`guide/pairs`, the order's cadence and its costs): rows that come and go (items, shots, spawns) leave
      clusters spanning the map until a sort; the world now sorts such a table as soon as its pairs cost more than a
      sort (a large table with churn every tick is sorted every update: cheaper there, measured), so nothing to set.
      Mention it where `Interval` / `OrderRows` is described, and in the pitfalls (a table no pair pass reads keeps its
      cadence).
- [x] (W11: pair methods are new in 4.8, so no entry) **Changelog (Performance):** pair passes over tables whose rows come and go every tick (2.7x at 0.1 % of 10,000
      rows a tick, up to 87x at 1 % of 100,000), and a moving crowd's redraws of its cluster pairs (the grid).
- [x] (W14: roadmap: none) **Roadmap:** none (a fix of an existing feature).

## research-pair-filtered-rows (backlog research-pair-filtered-rows: a filter that passes few rows)

- [x] (W12: D154) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside the pair records and research-pair-churn's): a pair
      pass whose row filter passes few rows draws its lists for the clusters holding a passing row only, while they
      are fewer than one in four of the table's (`PartialShare`), and draws again when a cluster outside them gains one;
      such a list does not feed the early sort. Why: a cluster gaining a passing row raises its reach, which kept the
      boxes again and drew every cluster's list every pass (the draw 0.21 of a 0.39 ms pass at 4,000 rows, 12 passing).
      Considered: keeping every cluster drawn (the cost), a share of 1/4 (the full draw is cheaper once most clusters
      pass and a partial list redraws on every new one). Numbers: backlog research-pair-filtered-rows (PairFilter 0.28-0.30
      of base at 3 per mille, 0.68-0.73 at 30, level when every row passes).
- [x] (W14: docs: pairs#what-it-costs) **Guide** (`guide/pairs`, filters and costs): a `With<T>` filter on a pair method that few rows pass (a presence
      bit: hunters that lost their target) now costs about its passing clusters, not the table: the search for the
      few is the form to write (no hand-kept list of seekers). Name what still scales with the tables (each pass
      reads both tables' boxes; research-pair-draw-few).
- [x] (W11: pair methods are new in 4.8, so no entry) **Changelog (Performance):** pair methods whose filter passes few rows (3.4x at 3 of 1,000 rows passing, 1.4x at
      30), and pair passes whose lists are drawn often (churned tables: up to 1.1x).
- [x] (W14: roadmap: none) **Roadmap:** none (a fix of an existing feature).

## research-pair-draw-few (backlog research-pair-draw-few: a pass over few rows costs its clusters)

- [x] (W12: D154) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside research-pair-filtered-rows' record, which it extends):
      a pair pass whose filter passes few rows checks only the boxes of the clusters holding one and reads only their
      rows' cutoffs (a cluster that left its box or whose reach grew kept again alone), its list is drawn through the
      other table's grid kept while that table's boxes are, and a cluster that gains a passing row is added to the
      list without a draw; a list extended since its draw keeps the ranges without the estimate of its neighbor
      lists. Why: the pass paid O(both tables) per pass and per draw (the probe: own table, a draw of every cluster's
      grid, the counting sorts). Considered and dropped: keeping a lone jump's boxes one by one on any table (level on
      VoxelServer's zombie search, 1.03-1.05 on PairFilter where it never fires). Numbers: backlog
      research-pair-draw-few (PairFilter 0.65-0.73 of base at 3 per mille, 0.90-0.94 at 30, level when every row passes).
- [x] (W14: docs: pairs#what-it-costs) **Guide** (`guide/pairs`, filters and costs): replace the research-pair-filtered-rows line "each pass reads both
      tables' boxes" with what is true now: a filter that few rows pass costs its passing clusters and the
      neighbors' table's boxes (still read every pass: a neighbors' table that moves fast draws the list again).
- [x] (W11: pair methods are new in 4.8, so no entry) **Changelog (Performance):** pair methods whose filter passes few rows (1.4-1.5x more at 3 of 1,000 rows passing,
      on top of research-pair-filtered-rows').
- [x] (W14: roadmap: none) **Roadmap:** none (a fix of an existing feature); VoxelServer step 4 stays open (backlog).

## perf-c16 (backlog C16: a table's resize allocates uninitialized)

- [x] (W12: D28) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside D28's growth and the huge-page records): a doubling step
      or a trim allocates its unmanaged arrays (columns, entity rows, presence bits, change-tick summaries)
      uninitialized and zeroes only the part past the copy, through `HugePages.Clear`: resident pages cleared, pages
      never touched dropped. Why: the GC zeroes memory it hands out again whole, the copied rows included, and leaves
      fresh memory untouched; a plain clear of the tail wrote fresh pages a zeroed allocation never touches (a tail a
      trim drops right after). Considered: the plain clear (ColdCreate 1.08-1.23 in both rounds), residency at 2 MiB
      granularity (doubling steps of 100k rows never reach it). Numbers: backlog C16.
- [x] (W14: nothing: no page states what a growth step copies) **Guide** (`guide/performance/memory` or wherever growth and `Reserve` are costed): a table grown without a
      reservation copies its rows at each doubling; what the copy writes is no longer zeroed first. Only if the page
      states what a growth step costs; otherwise nothing.
- [x] (W11: changelog performance) **Changelog (Performance):** tables grown or trimmed without a reservation (a grow and trim of 100k rows up to
      1.2x faster, fewer page faults).
- [x] (W14: roadmap: none) **Roadmap:** none.

## perf-c19 (backlog C19: a world's unmanaged memory on mimalloc; ledger L39-L44)

- [x] (W12: D170) **Decision record: mimalloc blocks for a world's unmanaged buffers** (`decisions.mdx` + `.zh.mdx`, beside the
      huge-page and growth records): entity records, entity rows, unmanaged columns, presence bits, change-tick
      summaries, free ids, relation links, marked rows' words, save selections, sort and cluster scratch, a pair pass's
      neighbor lists and snapshot copies live on 64-byte-aligned blocks of mimalloc v2.1.7 (`NativeColumns` per world,
      per snapshot, per searching thread; `NativeArray<T>` the array surface over a block). Managed columns and every
      array of references stay on the GC heap, which must see them. Why: the pinned heap's large arrays are gen2 objects
      whose allocation starts gen2 collections (8 worlds of 1M entities: 3 gen2 collections on the pinned heap, 2 with
      the columns moved, 1 with every buffer); mimalloc allocates, fills and frees a column in 0.22-0.71x of the pinned
      heap's time (NativeColumnsBenchmark, 100k to 4M rows); WorldCreate 0.38-0.86x, ColdCreateComparison 0.32-0.67x,
      Capture 0.51-0.67x, Load 0.85-0.87x. Considered: NativeMemory (the C runtime's allocator: about the pinned heap's
      time, NativeColumnsBenchmark.NativeMemory), GC.AddMemoryPressure (it starts the gen2 collections being removed),
      the columns alone (the first build). Numbers: backlog C19.
- [x] (W12: D170) **Decision record: what stays on the GC heap, measured** — a value index's id lists: a list's head lives in the
      dictionary of its keys, and a block's reference, address and length make it 40 bytes against an array's 24
      (IndexBenchmark LookupUnique 1.20x, RekeyAndLookup 1.42-1.63x, CreateUnique 1.16-1.28x the arrays'); a pair pass's
      warm-up scratch (PairState, PairList, Grid, Clusters, PairHalves, PairSchedule and PairRun's fixed arrays): sized
      by the first draws and never regrown in steady state, so neither gen2 churn nor large (coordinator's call); only
      the Verlet neighbor lists, which grow with the rows, moved.
- [x] (W12: D170) **Decision record: when a block is freed**: a block a resize, a trim or a dropped table replaces is retired, not
      freed, since a pass in flight may hold an address into it (a pinned array stayed alive for the GC); retired blocks
      go when no pass runs (the last pass's end, an update, a type removal). A trim frees nothing inside the call (owner,
      L44): what it lets go waits for the next update or trim, and a trim frees what was retired before it, so a world
      that trims without updating holds one trim's blocks at most. A free costs mimalloc a look at its page: freeing the
      large blocks inside the trim made TrimExcess 1.28-1.73x the pinned heap's, whose arrays the GC collects later;
      deferred, 0.71-0.79x. Dispose frees every block but the records' (handles still read them to find themselves
      stale), which the owner's finalizer frees with a world never disposed. Considered: freeing at once (unsafe for
      passes in flight), reference counts per block (a count per access).
- [x] (W12: D170) **Decision record: freed memory stays mapped for a second** (`NativeBlocks.PurgeDelayMs`): mimalloc's purge delay
      set to 1,000 ms (arenas 10 s) unless the process sets `MIMALLOC_PURGE_DELAY`. At the default 10 ms a disposed or
      trimmed world's pages went back to the OS before the next world took them and every page faulted in again
      (PageFaultBenchmark.Create 1M: 2,817 minor faults a round against the pinned heap's 954; Create 1.07-1.16x,
      WorldCreate 1M 1.16x, FullCopyBenchmark.Grow 4M 1.30-1.47x). At 1 s: 0.41-0.79x the pinned heap's. Considered:
      never purging (0.44-0.89x, but a trimmed world's memory would never go back), MADV_FREE instead of decommit
      (0.68-0.87x). The memory goes back to the OS a second after it is freed, on the allocator's next call.
- [x] (W12: D170) **Decision record: throw helpers on hot paths never carry NoInlining** (extend the existing rule's record, or add
      one beside it): `NativeArray`'s range check called a NoInlining `ThrowIndex`, a call the JIT took to return; inside
      a pair loop reading the neighbor's Entity it clobbered the caller-saved registers and the loop kept its column refs
      on the stack (184-byte frame against 88; PairsBenchmark.GeneratedRows 1.14-1.21x, then 0.92-1.04x with
      `[DoesNotReturn]` alone, as Entity.ThrowStale).
- [x] (W12: D170) **Decision record: the entity record names its table by id** (`EntityMeta.Table`; `World.Tables`, `World.ByBits`
      by the same id; `World.HotFields`): a record on a native block holds no reference. What keeps the extra load off
      the hot paths: a handle's read goes record -> `ByBits[id]` -> column entry, as many dependent loads as record ->
      table -> entries before (HandleAccess 0.93-0.95x, TryGetEntity 0.93-0.95x, TrackedHandleWrite 0.83-0.88x); the
      records' address and length, `ByBits` and `Tables` share one 64-byte line of the world (an explicit-layout struct:
      as fields CoreCLR put them hundreds of bytes apart); Set of a component the row has and Remove of one its table
      lacks find the row through the column entry (ToggleParts.SetExisting 0.71-0.79x); a structural change reaches its
      table through `Hot.Last`, the table the last one went through, tested by a predicted branch instead of loaded
      (MicroBenchmarks.RemoveMany 1.20x -> 1.02-1.09x). Where a path needs the table object itself on a read (`entity.Run`
      with a filter: `SingleEntityBenchmark.Run` 1.06-1.23x in the last screen), the load remains: see backlog C19.
- [x] (W12: D171) **Decision record: Native AOT links mimalloc statically** (L42): a Native AOT publish links the runtime's
      `libmimalloc.a` / `mimalloc-static.lib` (`build/EasyEcs.targets`: DirectPInvoke + NativeLibrary;
      `EasyEcsStaticMimalloc=false` keeps the shared library beside the executable). Measured: tests/EasyEcs.Aot passes
      with no library beside the binary (statically linked: `mi_malloc_aligned` in the binary's symbols), wall time of the
      AOT check 72.7 ms median against 71.0 ms with the shared library (25 runs each, alternated; quartiles overlap):
      level in time, one file fewer to ship.
- [x] (W12: D171) **Decision record: WebAssembly compiles mimalloc's sources** (L41): the package carries mimalloc's sources
      (`build/native/mimalloc/`) and `build/mimalloc.c`, which an app building its native module for browser-wasm (Mono
      AOT or WasmBuildNative) compiles through emcc (`NativeFileReference`: the file's name is the module the LibraryImports
      resolve to, and no prebuilt library has to match the app's emscripten); without a native build, or with
      `EasyEcsWasmMimalloc=false`, the pinned heap. Measured on the live demo in headless Chrome, three runs alternated:
      20,000 entities 0.571-0.604 against 0.594-0.633 ms a step, 100,000 level (2.87-2.96 ms both); the bundle 56 KB
      larger (9.26 against 9.21 MB).
- [x] (W14: docs: architecture#memory) **Guide** (`guide/performance/memory`): a world's unmanaged memory is mimalloc's, outside the GC heap: what
      `DescribeTables` counts, that disposing a world frees it at once and a world never disposed is freed by a
      finalizer, the hidden switch `EasyEcs.NativeColumns` (AppContext) and the pinned-heap fallback where the library
      does not load, Native AOT's static link and WebAssembly's native build. **Threading** (`guide/performance/threading`):
      a resize during a parallel pass keeps the old block until no pass runs; nothing to do for the user.
- [x] (W11: changelog performance) **Changelog (Performance):** a world's unmanaged memory on mimalloc: fewer gen2 collections, faster creation,
      capture and load; the package carries mimalloc for linux-x64/arm64, win-x64/arm64 and osx-x64/arm64, links it into
      Native AOT executables and compiles it into WebAssembly apps that build natively.
- [x] (W14: the demo rebuilt with every merge that changes Core or the demo) **Live demo:** rebuild the bundle in the docs pass (`bun run demo:build`, which now fetches mimalloc's sources
      first): Core and Directory.Build.targets changed, so CI's demo-source hash fails until then.
- [x] (W14: roadmap: none) **Roadmap:** none (C19 is a backlog item).

## A2: EECS086, EECS109 and EECS055's bool reason as Warnings (feat-a2-warnings)

- [x] (W14: docs: the listed pages use the new forms; no pragma left) **Prose behind the fences A2 changed** (en + zh): `guide/basics/systems.mdx` (the intro system now takes
      `ref Reduce<BurnTotals>`: the sentence "`ref` parameters are written" and the line that resolves the singleton once
      per pass; the [Consume] page keeps its hand-written `Takings` under a pragma because the "generator writes" tab
      shows a plain `ref` singleton job, to be rewritten with `Reduce<T>`'s generated job and the pragma dropped),
      `migrate-from-friflo` ("the counters are a `ref` singleton parameter"), `ecs-principles` (`Outbox`), `saves`
      (`Outbox`), `dynamic-buffers` (`Synced`), `threading` (`Alarms`; "Apply and clear" is now a `[Drain]` step, and
      the table row "no Clear after the records" under Code review), `common-mistakes` (#emitted-not-cleared: the fixed
      fence is a `[Drain]` method).
- [x] (W14: obsolete: auto-properties of a reduction fold now (Kernel.cs)) **A reduction needs fields, not a positional record's properties** (EECS055 "holds X in a property"): say so in
      `guide/performance/threading.mdx#reductions` and the `[Sum]` reference (the docs' singleton records are
      positional everywhere else); EECS086's fix offers no rewrite for a record for the same reason.
- [x] **analyzer.mdx / .zh.mdx**: EECS109 has no table row or section yet (part of the 29-id gap above); EECS086's
      section got its severity and fix lines, the "Reported" tab still shows only the reset case; write the total case
      (`[Accumulate, Sum]` struct, fix) as a tab. EECS055's table row still says Info.
- [x] (W14: DocCheck reports 0 problems) **DocCheck's 28 baseline problems** (EECS055 / EECS103 in `guide/help/analyzer`, `guide/performance/grids`,
      `migrate-from-*`, `vs-*`, `ecs-principles`; en + zh) were there before A2 and remain: the docs gate is not at 0
      yet. A2 added none (its fences were converted; `performance.mdx`'s flag tab expects EECS055, `change-tracking`'s
      status replica is `SimdMode.Off`).

## N1: the fixed world ABI (feat-n1-abi; interop.md WP1, backlog Lane 6)

New: `src/EasyEcs.Native` (not packed yet: N5), `[ExportWorld]`, the generator's `Native/NativeGenerator.cs`, EECS134-135
(EECS134's fix: static / internal), `tests/EasyEcs.Native.Aot` (+ `smoke.c`, run by CI). Nothing breaks: no migration entry.

- [x] (W14: docs: guide/production/interop) **Guide page `guide/production/interop.mdx` + `.zh.mdx`** (new; N6 writes the full page with `samples/Interop`): what
      the library is (a world written in C#, driven from C / Rust / Go / Node through a Native AOT shared library); when
      (a host in another language owns the loop; warn: components and fast systems stay C#, I2); how: `[ExportWorld]
      static World Create()` in the project published with `PublishAot` + `NativeLib=Shared` (`You write` / `The
      generator writes` tabs: the `WorldExports` class), the C declarations (NativeAbi's list), the call sequence of
      `smoke.c` (create, update, `easyecs_world_group` once then `easyecs_world_update_group`, count, is-alive, destroy,
      `easyecs_last_error`); the contract: a world handle is an opaque non-zero `uint64_t` (stale handles refused), an
      entity is its `EntityId`'s 8 bytes (version low, index high), statuses (0 or a count; -1 Failed, -2
      InvalidWorld, -3 InvalidArgument), the last error per thread, errno-like (a success leaves it; valid until the
      thread's next failure), calls into one world serialized by the host, different worlds on different threads,
      `easyecs_abi_version()` = major << 16 | minor and what a host checks; pitfalls: the method in a library that is not
      the published one exports nothing (only the root assembly's entry points reach the library), one library per
      process (interop.md), `EasyEcsStaticMimalloc` links mimalloc into the `.so`; EECS134 / EECS135; what it costs (a
      call: a lookup of the handle, no allocation; numbers from N2's `InteropBenchmark`). Related cards: Native AOT,
      threading. A query in `docs/scripts/search-expectations.json` (en + zh).
- [x] **analyzer.mdx / .zh.mdx**: EECS134 (Error; reasons; the fix makes the method static when it reads no instance
      state and nothing calls it, internal for a private method of a struct) and EECS135 (Error, at the compilation's
      end, each method reported); the range is now EECS002-EECS135 (with S1's pages, the instruction files' "EECS002-EECS133",
      `skills/easyecs/SKILL.md`).
- [x] (done: W10) **api.mdx / .zh.mdx**: a section for EasyEcs.Native: `[ExportWorld]`, `NativeAbi` (Version, the status
      constants) and each C function with its complexity (all O(1) but create: the method's; destroy: Dispose's;
      `easyecs_world_group`: O(groups), cold; `easyecs_entity_destroy`: Entity.Destroy's). `NativeExports` and
      `IWorldFactory` are `EditorBrowsable(Never)`, generated code only.
- [x] (W14: tools/docs/ApiDocs reads EasyEcs.Native; docs/content/reference has its pages, zh entries written) **ApiDocs**: `tools/docs/ApiDocs` reads EasyEcs.Core only: add EasyEcs.Native's XML docs (its public members have
      them) and their zh entries in `tools/docs/ApiDocs/zh/`, then regenerate the reference.
- [x] (W11, W13) **README "What's new" and the changelog (New)**: a world exported as a C shared library (`EasyEcs.Native`,
      `[ExportWorld]`), once N5 packs the package (the changelog states what users can install). (changelog: done)
- [x] (done: W10) **Glossary** (en + zh): C ABI, FFI, Native AOT shared library (`NativeLib=Shared`), export / entry point, handle.
- [x] (W13: "Called from another language") **Public skill** (`skills/easyecs/SKILL.md`): `[ExportWorld]` and its rules (one per assembly, static, no
      parameters, in the published project), EECS134-135.
- [x] (W12: D174) **Decision records** (with N6's I1-I5 records; drafts):
  - **The exports are generated into the user's assembly, each one line calling EasyEcs.Native.** Native AOT exports
    only the root assembly's `[UnmanagedCallersOnly]` methods by default; ILC's `UnmanagedEntryPointsAssembly` item could
    export EasyEcs.Native's own, but `easyecs_world_create` must call the user's method, so the generator writes the
    class anyway (it also keeps the library's symbols to the published project's). The bodies (handle lookup, catches)
    live once in `NativeExports`; the generated methods are one line each (`EasyEcs.Generated.WorldExports`).
  - **The generator is EasyEcs.Generator's (`NativeGenerator`)**, idle without `EasyEcs.Native.ExportWorldAttribute`
    in the compilation (one FAWMN stage), so the detection is shared with the analyzer (`ExportWorlds`) as every other
    generated form's; considered: a generator in the EasyEcs.Native package (a second generator assembly to ship).
  - **World handles are `uint64_t` `(version << 32) | (index + 1)`**, not pointers or `GCHandle`s: a destroyed world's
    handle is refused (InvalidWorld) instead of crashing or reaching another world (the slot's next world has the next
    version); never 0; an integer, so Go's GC never sees a bogus pointer in an `unsafe.Pointer` and Rust / Node hold a
    plain value. Lookups are lock-free (copy-on-write entries, immutable per slot); create / destroy take a lock (cold).
  - **An entity is its `EntityId`'s 8 bytes** (version low, index high): arrays of ids cross without a copy (WP2).
  - **The ABI version is `major << 16 | minor`** from `easyecs_abi_version()`: a major changes or removes functions (a
    host built for another major must not call), a minor only adds them (a host needs the same major and at least its
    minor). N1 is 1.0.
  - **Statuses are negative `int32_t`s, values non-negative** (counts, flags): one return per call, no out parameter for
    a count; `-1 Failed` (an exception: its type and message), `-2 InvalidWorld`, `-3 InvalidArgument`. **The last error
    is per thread and errno-like**: a success leaves it, the pointer stays valid until the thread's next failure (a
    pinned array of the thread's, freed with it), "" before any; each message starts with the export's name.
  - **Groups by name at run time** (`easyecs_world_group(world, "Physics", &id)` once, then
    `easyecs_world_update_group(world, id)`): the id is the group's process-wide index, the same in every world; the
    name is the group type's as `DescribeSchedule` shows it ("Default" is 0); a name two groups share is refused. Ids
    generated as constants would change when a group is added and need the header (N3) to be safe; a name per update
    would cost a lookup each tick. A group the world has no system of is a no-op, as `Update<TGroup>()`. Core exposes
    `World.GroupIndex` / `UpdateGroup` internally to EasyEcs.Native (InternalsVisibleTo), not as public API.
  - **The generated code needs no `unsafe`**: pointers are `nint`, the `[ExportWorld]` method goes as a type argument
    (`IWorldFactory`, a static abstract `Create`) instead of a function pointer, so a plain library project compiles it
    (the first draft failed with CS0227); audit-generator now says so.
  - **One `[ExportWorld]` per assembly, which may be private**: two would export each symbol twice (EECS135); a private
    method of a class is reached through an UnsafeAccessor naming the class (Native AOT keeps it: `smoke.c` runs one);
    a private method of a struct cannot be (UnsafeAccessorType takes a class), EECS134 with the fix "make it internal".
- [x] (W14: roadmap: shipped items are not listed) **Roadmap**: N1 shipped inside Lane 6's item (the roadmap names the interop goal once).

(checked line by line 2026-12-25: 0 written, 1 added [interop], 0 obsolete, 8 internal)

## N2: per-component exports (feat-n2-exports; interop.md WP2, backlog Lane 6)

New: `[assembly: ExportComponent<T>]`, `[assembly: ExportQuery<T1..T9>]` (generated by ArityGenerator into EasyEcs.Native)
and their base `ExportAttribute` (Name); NativeAbi 1.1 (`easyecs_size_of` and the functions named after each export);
`NativeExports`' bodies (ComponentGet / Set / Remove / GetMany / SetMany, SingletonGet / Set, QuerySpawn, QueryRuns,
SizeOf, Row), `INativeQuery`, `NativeQueryColumns`, `INativeLayout` (all `EditorBrowsable(Never)`, generated code only);
EECS136-138. Nothing breaks (a minor: 1.0 hosts run unchanged): no migration entry.

- [x] (W14: docs: guide/production/interop) **Guide page `guide/production/interop.mdx` + `.zh.mdx`** (N6's page, N1's to-do): a section "Components, singletons
      and queries" after the world's calls: the attributes (`You write` / `The generator writes` tabs: the `WorldExports`
      lines and a query's private struct), the C names (snake case of the type, `Name =`, a query's default name its
      components' joined, its run the C type `easyecs_{name}_run`, a query may share its one component's name), each
      function's contract (get: 1 / 0 and the value zeroed; set: add or replace as `Entity.Set`, 1 / 0; remove; get_many:
      how many had it, the rest zeroed; set_many: how many were alive; a singleton's get / set; spawn: count from arrays,
      NULL arrays default values, NULL ids not written, on a failure the made ones stay and the rest of the ids are 0;
      runs: how many, the first `capacity` written, call again with room); **the runs' pointer lifetime** (the world's
      own rows, valid until the next call into that world that may change its structure: any call but the getters,
      `_runs`, `easyecs_entity_count`, `easyecs_entity_is_alive`; under mimalloc a stale pointer reads a retired block,
      native-columns.md), writes through them are the world's as they are, tracked components stamped when handed out;
      `easyecs_size_of` for bindings that check layouts at load (koffi, Go); batch first (a call per entity costs more than
      its work: numbers below). Pitfalls with their rules: EECS136 (managed types are the compiler's CS8377; Explicit /
      Auto layout, generic, indexed or grouped components in a query, names), EECS137 (two of one name), EECS138 (no
      `[ExportWorld]`). Numbers through BenchTable from `InteropBenchmark` once it is in the site's set.
- [x] **analyzer.mdx / .zh.mdx**: EECS136 (Error, compilation end: the reasons above, the fix is the attribute's `Name`
      or another struct), EECS137 (Error, compilation end: each clashing export reported), EECS138 (Warning, compilation
      end); the range EECS002-EECS138 (instruction files, the public skill, audit-analyzer's "(EECS002-EECS133)").
- [x] (done: W10) **api.mdx / .zh.mdx**: `ExportComponentAttribute<T>`, `ExportQueryAttribute<T1..T9>`, `ExportAttribute.Name`, and each
      C function with its complexity: get / set / remove O(1) (set: `Entity.Set`'s, a move when it adds), get_many /
      set_many O(count), a singleton's O(1), spawn O(count) plus one growth (`Reserve`), runs O(tables + runs) plus
      O(rows / 64) for a table whose rows must be tested, `easyecs_size_of` O(exports) (a string switch, cold).
- [x] (W14: tools/docs/ApiDocs reads EasyEcs.Native; docs/content/reference has its pages, zh entries written) **ApiDocs zh entries** for the new public members of EasyEcs.Native (with N1's: ApiDocs does not read EasyEcs.Native yet).
- [x] (W13: same section) **Public skill**: export a component, singleton or query; batch first (spawn from arrays, `_get_many`, runs), never a
      call per entity per tick from Node or Go; no `[StructLayout(Explicit/Auto)]` on exported components; a query's
      components keep no index or group; EECS136-138.
- [x] (W12: D174) **Decision records** (drafts):
  - **Exports are declared by assembly attributes, not inferred.** `[assembly: ExportComponent<T>]` /
    `[assembly: ExportQuery<T1, ...>]` in the published project: the C surface is what the owner of the library chose
    (every component of a compilation would be an ABI no one asked for, a name per type the header carries forever),
    they name types of other assemblies (a contracts library), and the attributes' `unmanaged` constraint makes a
    managed type the compiler's error (CS8377), so no analyzer rule repeats it. A query's components are exported on their
    own too (one declaration, not two). Considered: an attribute on the struct (only the struct's own assembly could
    export it), every unmanaged component (surface and names nobody chose).
  - **`ExportQuery<T1..T9>` comes from ArityGenerator**, which now also runs for EasyEcs.Native (the T1..T9 rule: never
    hand-written arity variants); the generator reads every `[assembly: ...]` list through a syntax provider bound per
    list, so an edit elsewhere binds no attribute.
  - **One body per function in EasyEcs.Native, generic over the component (`ComponentGet<T>`) or over a generated query
    struct (`QueryRuns<TQuery>`, `INativeQuery`: its columns, `CreateEntity` of one row, `Reserve`)**; the generated
    export is one line passing its C name (an interned literal: the failure's message names the function, as N1's do).
    The query struct carries the arity, so EasyEcs.Native has no T1..Tn bodies; its bits, tick bits and sizes are read
    once per query (`NativeQuery<TQuery>`, beforefieldinit) and its match is a job type's kept match.
  - **Runs are zero-copy and split by presence**: each run is `{ intptr_t count; const uint64_t* entities; T1* ...; }`,
    all pointer-sized fields (one C struct per query, `sizeof` = (2 + n) pointers: N3 asserts it), every row of a run
    passes (rows lacking a component, as `Remove` leaves them, split runs, as a batch job's walk splits them), the host
    passes an array and gets the total back (snprintf's contract: a count alone with capacity 0). No callback (that is
    N4's host systems): a host walks the runs in its own loop. Tracked columns are stamped when handed out (a run's rows
    may be written: `World.Query`'s rule). Indexed and grouped components cannot be in a query (EECS136): a raw write
    would leave the index or the table stale; `_set` keeps them.
  - **Bulk copies are by ids** (`_get_many` / `_set_many`, the arrays spawn returns), not of a query's whole column:
    runs already hand out the columns without a copy, and a host syncing its own objects holds ids.
  - **Statuses**: get 1 / 0 (not alive or lacking it: the host learns which from `easyecs_entity_is_alive`), the value
    zeroed so a host never reads its stale buffer as data; set 1 / 0 (not alive), add or replace as `Entity.Set` (indexes,
    groups, ticks kept); a spawn's partial failure keeps the entities made (their ids written, the rest 0).
  - **Names**: snake case of the type (`HTTPServer` http_server), words of lower case letters and digits each starting
    with a letter (so the generated method names, PascalCase of them, are one to one); a query's default name its
    components' joined; its run is the C type `{name}_run`, so a query of one component keeps the component's name (their
    functions differ: `_get` against `_spawn`); `easyecs_size_of("position")` / `("movers_run")` for bindings checking
    layouts at load (the minor version says the function exists).
  - **ABI 1.1**: only functions added; 1.0 hosts run unchanged.
- [x] (W14: roadmap: shipped items are not listed) **Roadmap**: N2 inside Lane 6's item.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 8 internal)

## N3: the header and the bindings (feat-n3-bindings; interop.md WP3, backlog Lane 6)

New: `src/EasyEcs.Native.Bindings` (the bindings writer, a tool; packed into EasyEcs.Native's `tools/` by N5),
`src/EasyEcs.Native/build/EasyEcs.Native.targets` (properties `EasyEcsBindings`, `EasyEcsBindingsDir`, `EasyEcsLibraryDir`,
`EasyEcsBindingsTool`), the generated `EasyEcs.Generated.WorldBindings` (internal, the model). Generated per project:
`c/easyecs.g.h`, `rust/easyecs-sys`, `rust/easyecs`, `node/` (index.mjs, index.d.ts, package.json), `go/` (go.mod,
easyecs.go, easyecs.g.h). Behaviour change for N2 users: none at the ABI; the generated C# method of a query's spawn now
names its parameters after the components (C# only, no caller). The C struct of an export is `easyecs_{name}`
(NativeAbi's comment and smoke.c used `Position`): nothing shipped, no migration entry.

- [x] (W14: docs: guide/production/interop) **Guide page `guide/production/interop.mdx` + `.zh.mdx`** (N6's page): a section "Bindings" after "Components,
      singletons and queries": what a build writes and where (`bin/.../easyecs/`, copied to `<publish>/easyecs/`), the
      properties, then one short example per language over the same world (the `You write` tab: the C# exports; tabs C /
      Rust / Node / Go with the host program, from `tests/EasyEcs.Native.Aot/smoke.*` once N6's `samples/Interop` exists):
      - C: `#include "easyecs.g.h"`, link `-l:Name.so` (no `lib` prefix: `-l:` / `+verbatim`), `EASYECS_ABI_VERSION`;
        the header refuses to compile where a C compiler lays a struct out otherwise (`_Static_assert`), C++ too.
      - Rust: `easyecs = { path = ".../easyecs/rust/easyecs" }`, `EASYECS_LIB_DIR` at build, the loader's path at run time
        (rpath, `LD_LIBRARY_PATH`); `World::create()` checks the library (`check_library`: major, minor, each size);
        `get_x` / `set_x` / `remove_x` / `get_x_many` / `set_x_many`, `spawn_q`, `q_runs()` lending `&mut [T]` slices while
        the world is borrowed (the borrow checker enforces N2's pointer lifetime, getters included: stricter than C);
        `World` is `Send`, not `Sync`; dropped, it is destroyed; errors carry the status and the message.
      - Node: `npm install .../easyecs/node` (koffi ^3.5), `EASYECS_LIB` or the published file; entities and handles are
        BigInts; one entity's value an object (koffi's encode / decode; 64-bit fields decode as numbers while exact), arrays
        and runs as typed arrays over raw bytes (a homogeneous struct's column a `Float32Array` etc., else a `DataView`
        with `layouts`), runs zero-copy (`koffi.view`), valid until the next structural call; `open()` checks ABI, sizes and
        koffi's offsets against .NET's; `index.d.ts` types it all (checked by `tsc --strict` in the smoke test).
      - Go: `replace easyecs => .../easyecs/go`, cgo links the published library (`#cgo` lines; `CGO_LDFLAGS` adds a
        directory); structs are Go structs checked at compile time (a constant index out of range), methods hold the
        world's mutex (goroutines share it), each call's error is copied inside the same cgo call (the last error is per
        OS thread; a goroutine may move between calls), `XRuns()` slices over the world's memory.
      Pitfalls: a stale binding (`check_library` / `open()` / `CheckLibrary` refuse it), a packed struct (`Pack`: the
      writer refuses it, no C struct says it), bytes fields (generic structs, BCL structs with private fields: spelled as
      `uint8_t[n]`, padded to .NET's alignment), the bindings bake the publish directory (rebuild after moving it, or the
      environment variables), names a language reserves (C: a trailing `_`; Rust: `r#`; Go: cgo's `_` prefix; clashing
      Rust / Go type names: a `Value` suffix). The cost table: N2's InteropBenchmark plus the per-language call costs of
      the research (Rust ~ C, Node ~45 ns, Go ~75 ns a call: interop.md), as BenchTable rows once measured in CI.
- [x] (done: W10) **api.mdx / .zh.mdx**: the build target's properties (a table), what each generated file holds; no complexity rows
      (no runtime API); the model (`WorldBindings`) is internal.
- [x] (W11, W13) **README "What's new" and the changelog (New)**: bindings for C, Rust, Node and Go written by the build, with N5. (changelog: done)
- [x] (done: W10) **Glossary** (en + zh): binding, `-sys` crate, cgo, koffi, `_Static_assert`, rpath.
- [x] (W13: same section) **Public skill**: after publishing, use the generated bindings rather than declaring functions by hand; batch first
      (runs, arrays) from Node and Go; never keep a run's slice across a structural call.
- [x] (W12: D175) **Decision records** (drafts):
  - **The writer runs after the build, a tool reading a model the generator wrote into the assembly** (not an MSBuild
    task, not the generator, not a tool reading attributes): a Roslyn generator cannot write files; an in-process
    MSBuild task would load the user's assembly into MSBuild (file locks, node reuse, Visual Studio's .NET Framework
    MSBuild); a tool reading the attributes itself would be a second reading of the exports (Exports.Read / Plan already
    are the one). So the generator states everything it decides (the C functions from the same list as the exports,
    the C names, each field's C type) as a constant (`WorldBindings.Model`, internal, trimmed out of the Native AOT
    library), and the tool, in its own process (`dotnet <tool> <assembly> ...`), only measures and writes. Considered:
    the generator writing each language's text as constants with placeholders (the generator's work on every keystroke
    for files no IDE needs).
  - **Sizes and offsets are the runtime's, not computed**: the tool loads the built assembly in an AssemblyLoadContext of
    its own and measures each struct with IL `sizeof` and field addresses (a DynamicMethod skipping visibility: private
    fields, auto-properties' backing fields, private nested types). The generator could compute C's layout, but then the
    `_Static_assert`s would check the generator against the C compiler, not .NET against it: sequential layout has
    exceptions (auto-layout fields, 16-byte `Int128`, `Pack`). Measured on the build machine's architecture: every target
    the package ships is 64-bit, where x64 and arm64 lay these structs out alike.
  - **Padding is written where C would differ**: a field no binding spells out is `uint8_t[n]` (alignment 1), so the
    writer inserts `_padN` bytes up to the runtime's offset and size; a layout C places later than .NET (`Pack`) is
    refused with the field named, since no portable C struct says it.
  - **Field types**: numbers, bool, char (`uint16_t`), an enum's underlying type, pointers (`void*`), an `EntityId`
    (`uint64_t`, as the ABI passes entities), fixed buffers and `[InlineArray]`s as arrays, structs of the assembly or with
    only public fields as nested structs (named `easyecs_{snake}`, numbered when taken), anything else bytes (a reference
    assembly keeps a struct's private fields as placeholders, or none: `decimal`).
  - **C names**: every struct `easyecs_{name}` (no global `Position` a host's own may clash with), each run
    `easyecs_{query}_run`; a run's column (and the spawn's parameter) takes its component's name, `{name}_values` where
    `count`, `entities` or `world` would clash.
  - **One crate pair, one module, one package per library, all named `easyecs`**: the bindings are generated per
    project (the types differ), and a process loads one Native AOT library (interop.md), so a host has one; N5 decides
    what is published (a crate of the fixed ABI could be, the per-type part cannot).
  - **Rust**: `easyecs-sys` mirrors the header (bindgen's names, `#[repr(C)]`, compile-time asserts with `offset_of!`,
    Rust 1.77), its build script links with `+verbatim` (a Native AOT library has no `lib` prefix; Windows links the
    import library); the safe crate borrows the world mutably for every call that may change structure and for the runs,
    so the borrow checker holds N2's pointer lifetime (stricter: getters wait too, since a run's `&mut` slices may not
    alias a read); `Send` (calls from any thread, one at a time), not `Sync` (a `PhantomData<Cell<()>>`); method names
    prefixed (`get_` / `set_` / `remove_` / `spawn_`), so no component's name meets `update` or `group`.
  - **Node over koffi** (not N-API: no native build step for users; koffi 3's BigInt pointers make `koffi.view` runs
    zero-copy): every pointer parameter is `void *`, values cross as raw bytes (typed arrays) and one entity's value
    through koffi's encode / decode; `open()` checks koffi's layout against .NET's at load (koffi follows C's rules, so
    the padding fields keep them equal).
  - **Go**: a mutex per world (goroutines share pointers freely; interop.md), the error copied inside the same cgo call
    (`easyecs_last_error` is per OS thread and a goroutine can move between two calls), Go structs instead of cgo's types
    (cgo types are package-local), checked at compile time; runs as `unsafe.Slice` over the world's memory.
  - **gofmt / clippy / tsc clean output**: the smoke test checks each language's own tooling over the generated files,
    as the generated C# follows the formatter (audit-generator, "One list for every output it feeds").
- [x] (W14: roadmap: shipped items are not listed) **Roadmap**: N3 inside Lane 6's item.

(checked line by line 2026-12-25: 3 written, 2 added [interop], 0 obsolete, 9 internal)

## N4: host systems (feat-n4-host-systems; interop.md WP4, backlog Lane 6)

New: core `World.ForEachRuns<TJob>(ComponentSet components, ComponentSet writes, ref TJob job)`, `IForEachRun`, `ComponentRun`
(`Count`, `Entities`, `Read<T>`, `Write<T>`); internal: `World.VisitRuns` / `StampRun` (the walk `ForEachRuns`, `_runs` and
host systems share), schedule entries of no type (`SystemCode.Entry.Runtime`, `SetOf`, `World.AddSystem(Entry)`,
`RemoveSystem(SystemHandle)`, `GroupName`, `SystemTypeNamed`), `BitMask.CopyBits`. `SystemHandle.Type` is null for a host
system and `SystemHandle.Name` is its name. EasyEcs.Native 1.2: `easyecs_world_remove_system`, per query
`easyecs_{query}_add_system` and its callback type `easyecs_{query}_system_fn`, the write flags
`EASYECS_{QUERY}_WRITES_{COLUMN}`; `HostSystems` (internal); the bindings' model format 2 (`callback` records); the Rust,
Node and Go host systems. Nothing breaks (a minor: 1.0 / 1.1 hosts run unchanged; `SystemHandle.Type` is null only for a
system no C# code could add before): no migration entry. A component or singleton named `{query}_system_fn` is now
EECS137 (a C type both would declare).

- [x] (W14: docs: interop#host-systems) **Guide page `guide/production/interop.mdx` + `.zh.mdx`** (N6's page): a section "Host systems" after "Bindings":
      when (a system in the host's language over C#'s components: game logic a Rust or Go team owns, a scripting layer;
      warn: no vector loop, change filters, parallel chunks or analyzer for it, the numbers below), how: `_add_system`
      (name, group from `easyecs_world_group`, `after` / `before` one system's name as `DescribeSchedule` names it, the
      writes as `EASYECS_{QUERY}_WRITES_*` flags), the callback's contract (every run of the query at once, one call per
      update; the runs valid for the call only; on the updating thread, alone in its stage; the world's structure frozen:
      a structural call returns `EASYECS_FAILED`, and `easyecs_world_update` / `_update_group` / `_destroy` of that world
      are refused; 0 to go on, negative to fail the system as a C# exception does, the update's message naming it and the
      failed call), removal (`easyecs_world_remove_system`, the world's destroy takes them all); one example per language
      (`You write` tabs C / Rust / Node / Go from `smoke.*`: Rust `add_movers_system(name, Group(0), Some("Move"), None,
      MoversRun::POSITION, |runs| ...)` with `Result`, a panic caught; Node `addMoversSystem(name, fn, { after, writes:
      ['position'] })`, a throw the update's `cause`; Go `AddMoversSystem(name, 0, "Move", "", MoversWritesPosition,
      func([]MoversRun) error)`, its error or panic the update's `Cause`, the world's mutex held: the function must not
      call the world). Pitfalls: a callback calling into the world (refused or deadlocking in Go), keeping a run past the
      call, writing a column not in `writes` (not stamped: `[Changed<T>]` passes miss it), ordering a C# system after a host
      system (no type to name: host systems keep the order they were added in), Rust closures `Send + 'static`. What it
      costs: `HostSystemBenchmark` (BenchTable once in the site's set) and the per-language call cost of the research
      (one call per update, not per run).
- [x] (W14: docs: guide/basics/queries#runs) **A guide section on `World.ForEachRuns`** (guide/basics/queries or the interop page's "Before you start"): a job per
      run over a `ComponentSet` made at run time (`With(Type)`), `Read<T>` / `Write<T>` spans, the access mask stamping
      tracked writes, the frozen structure (a structural change throws), serial; when ([ForEach] is the form for code
      that knows its types: vector loops, parallel chunks, change filters; ForEachRuns is for code that learns them at
      run time). Full example from `RunsTests`.
- [x] (done: W10) **api.mdx / .zh.mdx**: `World.ForEachRuns` O(tables + runs) plus O(rows / 64) for a table whose rows must be tested
      and a lookup of the set's match per call (allocation-free up to 64 components); `ComponentRun.Read` / `Write` /
      `Entities` O(1); `IForEachRun`. EasyEcs.Native's rows: `_add_system` O(systems²) as `AddSystem` (cold),
      `easyecs_world_remove_system` as `RemoveSystem`, a host system's update O(tables + runs) plus the callback.
- [x] (W14: tools/docs/ApiDocs reads EasyEcs.Native; docs/content/reference has its pages, zh entries written) **ApiDocs zh entries** (`tools/docs/ApiDocs/zh/`: `componentrun.xml`, `iforeachrun.xml` new; `world.xml`'s
      ForEachRuns; `systemhandle.xml`'s Type and Name changed), then regenerate the reference (0 problems; the base
      already had EntityId's and ReserveBuffers' entries stale).
- [x] **analyzer.mdx / .zh.mdx**: EECS137's new clash (a component named like a query's `{query}_system_fn`).
- [x] (done: W10) **Glossary** (en + zh): host system (宿主系统), callback (回调), access mask (写入掩码: the columns a host system writes).
- [x] (W13: same section) **Public skill**: a host system over an exported query rather than `_runs` in the host's loop when it must run at its
      place among the world's systems; declare its writes; never call the world from its callback.
- [x] (W12: D176) **Decision records** (drafts):
  - **A host system is a callback over an exported query, not over component names given at run time.** The run struct,
    its header type, Rust's typed slices, Node's typed arrays and Go's slices already exist per query (N2, N3), and
    their layouts are checked at compile and load time; a generic form (`const char* const* components` and a run of
    `void**`) would hand every binding untyped pointers and a second, unchecked way to name columns. The run-time form is
    core's `World.ForEachRuns` over a `ComponentSet` (`With(Type)`), for C# code that learns its types at run time; the
    native layer builds its set once per system from the query's columns (`NativeQuery<TQuery>`: bits, sizes, ticks, its
    kept match).
  - **One callback per update with every run, not one per run.** A call from the host costs 7 ns from C or Rust, 45 from
    Node, 110 from Go (interop.md); a fragmented world has a run per table, so a call per run would make Node and Go pay
    their transition per table. The runs go into a pinned array of the system's (grown to the most an update had, then
    reused: 0 B), as `_runs` writes them. Numbers: HostSystemBenchmark (backlog N4).
  - **Placed by the host at run time, in the world's schedule**: core's schedule takes entries of no type
    (`SystemCode.Entry.Runtime`: a name, a group, before / after types, an access, a number in the set
    `HostSystems.Set`, whose switch finds the callback), internal (EasyEcs.Native through InternalsVisibleTo, as
    `GroupIndex` / `UpdateGroup`). The host names its group by id and one system to run after and one before, by the name
    `DescribeSchedule` shows; host systems keep the order they were added in among themselves, and a C# system cannot
    name one (no type). Considered: host systems declared in C# (`[assembly: ExportSystem<Q>]` slots the host fills),
    which would place them through attributes but need a C# change per host system, against "registered from C"; a public
    core API for systems made at run time (a scripting host's), left until a C# user needs one (its shape would follow
    `Entry.Runtime`).
  - **Serial, on the updating thread, the structure frozen**: its access runs alone (a stage of its own: the caller's
    thread runs it inline, never a helper, as Node takes no call from another thread); the gate is frozen around the
    callback (`FreezeAlone`), so a structural call through the library throws inside its export, which returns
    `EASYECS_FAILED` with the gate's message (no exception crosses); `easyecs_world_update`, `_update_group` and
    `_destroy` refuse a world whose gate is not free (an update or a destroy from inside would walk or free the runs the
    callback holds). `ForEachRuns` freezes the same way, a structural change from its job throwing out of it.
  - **A negative return fails the system as an exception does**: `HostSystemException`, under the world's
    `SystemErrorPolicy` (Throw: the update returns `EASYECS_FAILED`; Disable: switched off, its error kept), its message
    naming the system and, when a call into the library failed during the callback (`LastError.Failures` moved), that
    call's message. Bindings add their own error: Rust's `Err` status or a panic caught (`catch_unwind`: unwinding into C#
    is undefined), Node's throw kept as the update's `cause`, Go's error or panic (`recover`) as `Error.Cause`.
  - **The access mask is the query's columns the host writes** (`uint32_t writes`, bit i for column i, flags per column
    in each language): their tracked components are stamped each update and the schedule shows them; the other columns
    are reads. A host could write an undeclared column through its pointer (C cannot stop it; Rust's slices are all
    `&mut` for the same reason): only its stamps are lost.
  - **ABI 1.2**: `easyecs_world_remove_system` (fixed: `easyecs_system_remove` would be a component named `system`'s
    remove) and per query `_add_system`, whose system handle is a `uint64_t` `(version << 32) | (index + 1)` like a world's
    (stale after removal, refused for a C# system's record).
  - **Bindings**: Rust `add_{query}_system(name, group, after, before, writes, F)` with `F: FnMut(Runs) -> Result<()> +
    Send + 'static` boxed until removed or the world dropped (after its destroy), the runs the same iterator as
    `{query}_runs()`; Node `add{Query}System(name, fn, { group, after, before, writes: [column names] })` over
    `koffi.register` (unregistered on remove / destroy), the runs decoded as `_runs` decodes them; Go
    `Add{Query}System(name, group, after, before, writes, func([]Run) error)`, the callback an exported Go function in a
    file of its own (`systems.go`: a file exporting to C may not define C in its preamble), the closure found through a
    `cgo.Handle` held in C memory (no Go pointer in C), its runs' slice reused between updates.
- [x] (W14: roadmap: shipped items are not listed) **Roadmap**: N4 inside Lane 6's item.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 8 internal)

## N5: packaging (feat-n5-packaging; interop.md, backlog Lane 6)

New: the NuGet package `EasyEcs.Native` (its assembly, `build/EasyEcs.Native.targets`, the bindings writer under
`tools/net10.0/`, a dependency on `EasyEcs` of its version with every asset); the published packages of `bindings/`: the
crates `easyecs-sys` (the twelve fixed functions, declared, and the statuses) and `easyecs` (`Entity`, `Error`, `Group`,
`SystemId`, `check` / `check_abi` / `check_size` / `host_status`, `WorldCore`), the npm package `easyecs-native` (koffi,
`load`, `check`, `checkAbi`, `checkSizes`, `writesOf`, `WorldCore`), the Go module
`github.com/JasonXuDeveloper/EasyEcs/bindings/go/easyecs/v4` (`Bind`, `Check`, `CheckABI`, `CheckSize`, `World`,
`HostSystem`, `AddSystem`); `tools/native/bindings.sh`; `tests/EasyEcs.Native.Package/package.sh`. **Behaviour change
for N3 / N4 users (nothing released yet, so no migration entry):** the generated files are now one crate
`rust/easyecs-world` (was `rust/easyecs-sys` + `rust/easyecs`), the Node module and the Go module are named
`easyecs-world` (were `easyecs`; Go's package name stays `easyecs`), and each depends on the published package of
exactly its version: a Rust host writes `easyecs-world = { path = ".../easyecs/rust/easyecs-world" }` and
`use easyecs_world::...`, a Node host `npm install .../easyecs/node` and `from 'easyecs-world'`, a Go host
`require easyecs-world v0.0.0` + `replace easyecs-world => .../easyecs/go` and `go mod tidy` (which adds the module).

- [x] (W14: docs: guide/production/interop) **Guide page `guide/production/interop.mdx` + `.zh.mdx`** (N6's page): a section "Install" first: `dotnet add
      package EasyEcs.Native` (it brings EasyEcs), `PublishAot` + `NativeLib=Shared`, publish per RID (one build per
      platform: users build their own library, the packages hold no world); then per language what the host project
      writes (the lines above), and that the generated files fetch `easyecs` / `easyecs-sys` (crates.io),
      `easyecs-native` (npm) or the Go module at the same version as the NuGet package (a stale binding is refused by
      the version pin and `check_library`). The "Bindings" section's paths and names change to `easyecs-world`; what the
      published packages hold (the fixed ABI, `WorldCore`) and that `World` derefs / extends / embeds it. Pitfalls: an
      offline build needs the registry packages cached (Cargo's vendor, an npm cache, `GOFLAGS=-mod=mod` with a module
      cache), `go mod tidy` after the first build, one library per process (a process linking two worlds' crates fails).
- [x] (W11, W13) **README "What's new" and the changelog (New)**: EasyEcs.Native on NuGet (with N1-N4's features: `[ExportWorld]`,
      exports, bindings, host systems) and the crates / npm package / Go module, linking the guide page. (changelog: done)
- [x] (done: W10) **api.mdx / .zh.mdx**: the package's table (what each package holds; no runtime API of their own beyond the ABI's).
- [x] (done: W10) **Glossary** (en + zh): crate, npm package, Go module, Trusted Publishing (可信发布).
- [x] (W13: same section) **Public skill**: install `EasyEcs.Native`, never hand-copy the generated bindings into a registry package; the
      generated crate / module is the project's, its dependencies the published ones.
- [x] (W12: D175) **Decision records** (drafts):
  - **What the registries publish: the fixed ABI, not the bindings** (I3). The bindings depend on each project's types,
    so no registry can hold them; what every project shares is the twelve fixed functions, the statuses, the errors,
    the world's own calls and the host systems' plumbing. Those are published (crates.io `easyecs-sys` + `easyecs`, npm
    `easyecs-native`, a Go module), written by hand and held to `NativeAbi` by `BindingsWriterTests`; the generated
    files shrink to the project's exports (`easyecs-world` and the header: 1,616 lines for the smoke world against 2,175) and get docs
    (docs.rs, npm, pkg.go.dev) and one implementation of the core. Considered: publishing nothing (the generated files
    standing alone, as N3 shipped them): no name to install or document, every project carrying its own copy of the core;
    a crate holding the whole bindings with run-time layouts (a second, unchecked description of the types).
  - **Names**: crates `easyecs-sys` and `easyecs` (the Rust convention of a `-sys` crate and its safe crate, both free);
    npm `easyecs-native` (`easyecs` belongs to another project; the NuGet package's name); the Go module in the
    repository's `bindings/go/easyecs` (its path is its name, its tag `bindings/go/easyecs/vX.Y.Z` its release); a
    project's generated crate, module and package `easyecs-world` in every language (`private` / `publish = false`).
  - **Exactly one version**: every package carries Directory.Build.props' version, stamped at staging
    (`tools/native/bindings.sh`; the sources say 0.0.0, so the version stays in one file), and the generated files pin
    it exactly (`=4.7.0`, `"4.7.0"`, Go's minimal version): the fixed part and the writer come from one commit, so a
    mismatch can never compile. Go's path carries the major (`/v4`, import versioning): the one copy outside
    Directory.Build.props, bumped by the Release workflow and checked by `bindings.sh`.
  - **Declared, not linked**: the library is the user's (its file is named after their project), so the published
    packages cannot link it. Rust declares the fixed functions in `easyecs-sys` and the generated crate's build script
    links the library (one link for the whole program); Node's `easyecs-native` loads the file `open()` names and the
    generated module declares its functions on the same koffi library (koffi re-exported: a type registered by one copy
    of koffi is unknown to another); Go's module calls the fixed functions through a table of their addresses that the
    generated package hands it at init (`Bind`), because a cgo package referencing symbols another package links fails to
    link on some platforms (its own test link) and cgo types do not cross packages.
  - **`WorldCore` and the generated `World`**: Rust's generated `World` holds a `WorldCore` and derefs to it (no inherent
    methods on a foreign type), Node's extends it, Go's embeds it (methods promoted; its mutex reached through
    `Lock` / `Unlock`); host systems go through the core (`add_system` with the query's add function, `_addSystem`,
    `AddSystem` + `HostSystemOf`), so boxing, registration, the failure kept as the update's cause and release on removal
    or destroy have one implementation per language.
  - **The package**: `EasyEcs.Native` depends on `EasyEcs` with every asset (`PrivateAssets="none"`: its generator writes
    the exports, its build files link mimalloc), so it is the one package a user adds; its build target is `build/` only
    (only the published project's own assembly exports); the writer is packed under `tools/net10.0/` (its assemblies,
    deps.json, runtimeconfig.json; `RollForward Major`). No prebuilt native binaries: users publish their own library
    per RID (as mimalloc's runtimes are the main package's only native files).
  - **Publishing**: the Release workflow, the owner's dispatch only: crates and npm before NuGet (a project built against
    the new package finds its dependencies), Trusted Publishing (OIDC) as for NuGet, tokens only for the first release;
    CI checks every push as the registries would (`cargo publish --dry-run`, `npm pack --dry-run`, gofmt / vet / build) and
    runs the package test.
- [x] (W14: roadmap: shipped items are not listed) **Roadmap**: N5 inside Lane 6's item; the packages named.

(checked line by line 2026-12-25: 0 written, 0 added, 0 obsolete, 7 internal)

## ReserveBuffers and a snapshot (research-water-steady-2000, 2026-12-16)

- [x] (W14: docs: prefabs#reserve-buffers; XML doc of ReserveBuffers) **`ReserveBuffers` / `DynamicBuffer<T>.FillPool`** (XML docs + their zh entries in `tools/docs/ApiDocs/zh/`,
      `guide/performance/memory` or wherever reserves are taught): "the count is exact" holds while the buffers hold
      at most that many lists. A snapshot holds the lists it captured while the rows written since take copies, past
      the count: past it, a thread may find no list while others keep some of their own (up to 64 each). A world that
      keeps a snapshot while it runs reserves the buffers again after the capture (the pools then hold the count
      besides every list in use), as VoxelServer's `Host/Steady.cs` does.


## Measuring systems in a short run (research-tile-step-tiering, 2026-12-18)

- [x] (W14: docs: systems#measuring-systems) **`guide/basics/systems#measuring-systems`** (+ zh): times read in a process's first seconds are of Tier0 code.
      The runtime promotes no method until it has compiled no new Tier0 code for 100 ms, so a program that keeps
      meeting new code (a sample's run of a minute, a test) reads its systems mid tier-up: VoxelServer's scent step ran
      Tier0 for its first 1,200 ticks (0.40 ms a tick against 0.03-0.04 once at Tier1). Read the stats after a warm-up,
      or for a short-lived host set `System.Runtime.TieredCompilation.CallCountingDelayMs` to 0 (BenchmarkDotNet's job
      does). Not `AggressiveOptimization` on a step: it gives up PGO (backlog `research-tile-step-tiering`).

## Parallel passes and the reserve (research-parts-peak, 2026-12-17)

- [x] (W14: docs: prefabs, the reservation table) **`guide/basics/prefabs`** (+ zh), "How to use it fast", the row "Index keys, free ids and the retired table
      growing while the world climbs to its peak": a parallel pass's chunk slots (a `Reduce<T>` or `Emit<T>` pass's
      copy of its job per chunk) are sized from the tables' room too (`World.ChunkRoom`), so one reserve of the peak
      covers them; and `guide/performance/threading#reductions` where it says the copies are kept per chunk.

## research-pair-wide-clusters (backlog research-pair-wide-clusters: clusters across a jump of the key)

- [x] (W12: D137) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside D137 and the pair records): a pair method over two axes
      orders its tables by the Hilbert key of the position (`RowKeys.Hilbert`), quantized by half the cutoff; one or
      three axes keep Morton's. Why: Morton's order jumps at every quadrant boundary, so clusters span up to the map
      and many more are L-shaped; Hilbert's neighboring keys are neighboring cells (0.73 of the row-pair candidates of a
      100,000-row crowd, 0.59 of a sparse one), and a cell of half the cutoff orders the several rows of a crowd that
      share a cutoff-sized cell (0.90 more). Considered: two boxes per wide cluster for the draw, clusters cut where
      the key jumps (both dominated: owner-review.md), a quarter of the cutoff (0.98 of a half's, more key bits).
      Numbers: backlog research-pair-wide-clusters. The ordered-tables record's draft above says so in its
      "Considered" line (rewritten here; it said the boxes absorb Morton's jumps).
- [x] (W12: D154) **Decision record** (or the threading record): the parallel pass writing both sides runs each color's phase as
      a work of its own, so the runner's choice of helpers is timed per phase (one choice over phases of 106 and 6
      chunks ran a sparse crowd on one thread). Numbers: backlog research-pair-wide-clusters.
- [x] (done: W10) **`api.mdx` / `api.zh.mdx`**: the `IRowOrder<T>, RowKeys` row names the Morton code only (add `RowKeys.Hilbert`);
      the pair method's row ("Morton keys over the axes the test names") and the ordered tables' paragraph ("a Morton
      code of a position") say Hilbert over two axes, Morton over one or three.
- [x] (W14: obsolete: the roadmap does not name the curve) **`roadmap.mdx` / `.zh.mdx`**: the locality item ("a Morton curve with a box per block of 8 rows") names the
      Hilbert curve for two axes.
- [x] (W14: docs: pairs#row-order) **Guide** (`guide/pairs`, how the order works): the curve the generated order uses, and why a crowd's
      clusters are compact; nothing for users to set.
- [x] (W11: pair methods are new in 4.8, so no entry) **Changelog (Performance):** pair methods over two axes (1.3-1.9x on the crowd benchmarks: fewer cluster
      pairs), and the parallel pass writing both sides on a sparse table (it ran on one thread).
- [x] (W14: roadmap: none) **Roadmap:** none (a fix of an existing feature); `research-pair-hilbert-3d` stays in the backlog.

## Reserve and the late peaks (research-voxel-late-allocs, 2026-12-18)

- [x] (W14: docs: prefabs, the reservation table) **`guide/basics/prefabs`** (+ zh), the table "What a reservation covers": the left column gains "a pass that
      destroys or moves every reserved row (the table lists one tombstone per 64 rows of its room, sized with the rows,
      and finds the rest by a scan)", and the index row says the sorted keys of an ordered index built after the reserve
      are covered too. The right column gains what no reserve covers, each with its cause: an index key holding more
      than four entities (its list grows by length: owner-review "A value index's lists reserved by length"), the chunk
      lists of an `Emit<T>` pass cut into more chunks than before (owner-review "Emit lists reserved for a pass's peak of
      chunks"), and the first run of a path (a pass's first parallel run, a save of a new kind): a warm-up that runs each
      path covers them.
- [x] (W14: docs: prefabs, the reservation table) **`guide/performance`** (structural changes in passes, where tombstones are explained, if a page says the list
      grows): a table lists a tombstone per word of its rows; a burst past that is closed by a vectorized scan of the
      rows when the pass ends.
- [x] (W11: the tombstone list is listed; pass states and ordered-index reserve are of unreleased code) **Changelog (Fixes):** a parallel pass's first run copied the world's array of pass states at twice its length
      for every new pass (one copy per pass type, the array doubling each time: 64 KB at the third); a pass destroying
      many rows no longer grows its table's tombstone list; an ordered index built after a reserve sorts into its
      reserved keys.
- [x] (W12: D172) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside the tombstones' record): a table lists one tombstone per
      64 rows of its room, sized when its rows are, and past that FillHoles scans the rows (at most 64 read per tombstone
      closed). Why: a list grown by doubling allocated in the first burst of a reserved table (65 KB twice in the voxel
      server), and a list sized for every reserved row cost 4 bytes a row (+8 % of PageFaultBenchmark.Reserve's bytes,
      its rows 0.74-1.51x across three rounds; BattleServerBenchmark.Tick 1.07-1.18x). Considered: that reserve; a bit per row (the order FillHoles closes the holes in
      would change for every pass). Numbers: backlog research-voxel-late-allocs.

## research-pair-hilbert-3d (backlog research-pair-hilbert-3d: the Hilbert key over three axes)

- [x] (W12: D137) **Decision record** (the research-pair-wide-clusters record above, widened, `decisions.mdx` + `.zh.mdx`): a pair
      method over two or three axes orders its tables by the Hilbert key (`RowKeys.Hilbert(point, axes, cell)`); one
      axis by the coordinate. Three axes: Skilling's curve as a table of its 24 orientations x 512 triples of octants,
      walked three levels a step (a 24 KB table built once, seven loads a key, no branch). Why: Morton's jumps
      in 3D cost 0.60 (crowd) and 0.53 (sparse) more row-pair candidates (a model of the core's clusters: 100,000 rows
      64.96M -> 38.99M, 32.50M -> 17.11M); the key costs 1.27-1.36x Morton's in a sort of a sorted table (Keys:
      +7-9 ns a row), paid once per sort (every 10 updates). Considered: one level a step (21 loads, 6.5x Morton's
      key alone) and two (a 3 KB table, 11 loads, 3.4x; Keys 1.15-1.22x three's); Skilling's transform with masks
      (about 360 operations a key).
      Numbers: backlog research-pair-hilbert-3d.
- [x] (done: W10) **`api.mdx` / `api.zh.mdx`**: the `IRowOrder<T>, RowKeys` row: `RowKeys.Hilbert` takes the axes (2 or 3), O(1);
      the pair method's row and the ordered tables' paragraph: Hilbert over two or three axes, the coordinate over one
      (replaces research-pair-wide-clusters' line above, which says Morton over three).
- [x] (W14: obsolete: the roadmap does not name the curve) **`roadmap.mdx` / `.zh.mdx`**: the locality item names the Hilbert curve for two and three axes.
- [x] (W14: docs: pairs#row-order) **Guide** (`guide/pairs`, how the order works): the curve over two or three axes; nothing for users to set.
- [x] (W11: pair methods are new in 4.8, so no entry) **Changelog (Performance):** pair methods over three axes (Pairs3DBenchmark 0.63-0.84 of the time: fewer
      cluster pairs).
- [x] (W14: not shown: no page needs these rows; A/B only) **Performance page:** Pairs3DBenchmark (a 3D swarm, crowd and sparse) once CI has run and synced it.

## exemplar-finish (backlog Finish 2.a, 2.d)

- [x] (W6) **samples/voxel-server.mdx + zh** (`#simd`, and the features list above): the terrain is a fourth shape: a layer of a
      new chunk is a byte loop comparing its height with each column's top (`ChunkGenerateSystem`, region `load`), plain C#
      the generator vectorizes. The section still says the height map's and the fire's SIMD is written by hand ("one
      `ConditionalSelect` per layer", "the method does it"): both are plain methods now.
- [x] (W14: docs: vector-loops, lane sizes) **Guide, the vector loops' page + zh:** a loop over bytes or shorts may compare with a `byte` / `short` local, not
      only with a constant.
- [x] (W11: vector loops are new in 4.8, so no entry) **Changelog (Performance):** a vector loop over `byte`, `sbyte`, `short` or `ushort` elements compares them with a
      local or parameter of such a type; it stayed scalar before (EECS055 "compares ints that 8-bit lanes do not hold").
- [x] (W14: the demo rebuilt with every merge that changes Core or the demo) **Demo bundle:** `demo/EasyEcs.Demo/Components.cs` lost a stray comment line: `source.sha256` changes with the rebuild.

## Worlds on several threads and the pools (voxel-regions, 2026-12-23)

- [x] (W12: D173) **Decision record** (`decisions.mdx` + `.zh.mdx`, beside "Emitted<T> keeps the chunks' lists as segments"): the lists
      of an emitting pass's chunks belong to the world, and all of them are as long as the longest chunk needed. Why: which
      list a chunk gets, and how many lists worlds on several threads hold at once, are up to the threads, so a pool per
      process with lists of their own lengths kept growing at times nobody could warm up. A list goes back to the pool that
      made it wherever its records went. Costs: free lists as long as the longest chunk (bounded by the lists held at once),
      and a world made per match warms its lists again. Considered: only the length kept per process (the count still depends
      on how the passes meet); a pool per thread (records are joined on the owner thread, so the lists wander).
- [x] **`guide/basics/prefabs`** (+ zh), where `ReserveBuffers` is taught, and `guide/data/dynamic-buffers#pool`: a world's
      reserve is its own, beside what other worlds reserved, until it is disposed; `FillPool` stays the process's.
- [x] **`guide/production/diagnostics#trim`** (`TrimExcess`): it also lets the lists of emitting passes go.
- [x] (W11: `Emit` is new in 4.8, so no entry) **Changelog (Fixes):** worlds emitting the same record on several threads no longer grow each other's lists; a second
      world's `ReserveBuffers` no longer counts the first's lists as its own.
- [x] (W12: D173) In the same record, the numbers: against 984ae23b the parallel emit rows are 6-12 % faster or level at 0 B.
      `EmitSerial` at 100,000 rows read 8-10 % slower in three A/B rounds, although the row loop's Tier1 code is the
      base's line for line; with the parallel passes taken out of the benchmark's setup it is level (128.5 against
      128.3 us, 20 launches a side). Measured since (emit-records): the records and the columns lie at the same virtual
      addresses in both, so no 4K aliasing differs (physical pages were not compared). Launches of one binary spread from 91 to 140 us, and the
      difference is there only with dynamic PGO: 24 launches a side 111.8 against 105.2 us (p = 0.04), without PGO 16 a
      side 271.8 against 271.4. Which choice of the JIT's differs is not known. After emit-records it is 109.6 (p = 0.19)
      and not slower in every round; the method as a user writes it is a vector loop, at half the time.
- [x] (W14: recorded in D173; L69) **owner-review "Emit lists reserved for a pass's peak of chunks"**: a new chunk's list now comes at the length the
      world's longest chunk needed (one array, not the doubling chain); a peak of chunks still allocates.
- [x] **EECS086's message and page** (corrected: `Auto` vectorizes it too, the cost is one thread; its fix now takes
      positional records): both said the method runs "without a vector loop" and that a positional record's
      members cannot be folded; a singleton's totals added by hand vectorize with `SimdMode.Require`, positional
      records included (`KernelTests.SurveyPositional`). Check what `Auto` does, then correct the message
      (`EasyEcsAnalyzer.Parameters.cs`) and `guide/help/analyzer` (+ zh).
