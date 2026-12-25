# The docs pass, page by page

Inventory and work list for backlog Finish 3 (#141, ledger L56), made at ca776afa. Internal, not published. It does
not rewrite anything. To-dos are cited by the line of their `## ` heading in `docs/plans/docs-todos.md`.

How it was checked: pages were read by script (headings, callouts, sections) and searched for old names; nothing was
built or run, so DocCheck, ApiDocs, the site build and sample outputs are unverified. A page marked `check` had no
problem found beyond what its column says; it was not read line by line. Line numbers are the English file's unless
said otherwise.

## Settled before writing (2026-12-23, by the project's rules; the owner may change any)

1. **Page anatomy**: "Best practices" is part of it (the owner's list in `audit-docs`); `docs/WRITING.md` gains it in
   the pass's first commit, and `*` in the table counts as missing.
2. **New pages**: a topic with its own attribute or parameter family and its own costs gets a page: interop
   (`guide/production`), pair methods, vector loops (out of `guide/basics/systems`), `[GaussSeidel]` and the other
   settling steps (out of grids). The rest (fusion, views, prefab declarations, lambda passes, memory) are sections of
   the page that owns the concept, and move out only if that page grows past what one sitting reads.
3. **D numbers**: the reserved drafts keep theirs, since the source cites them; new records start at D143, the ARM64
   table-lookup draft included (D136 is taken).
4. **D123 and huge pages**: one record, saying what ships now and that the first attempt was dropped and why.
5. **`llms-full.txt`**: carry less (the generated reference and the history pages are linked, not inlined); the cap stays.
6. **`samples/Interop`** is written before its page (`newest-forms.md` order, step 2).

Two limits of this inventory: a `check` row is still read line by line when its package is written, and the rows of
pages that include samples or benchmark worlds are read again after `newest-forms.md` changed those files. Packages
start after it.

## The order of the site (owner, L58: from simple to hard)

Files keep their URL unless the table says new; only the order of `meta.json` / `meta.zh.json` changes.

| Section | Pages, in order |
|---|---|
| Start | index, what-is-ecs, getting-started, demo, features |
| Learn | ecs-principles, **choose** (new: what to use when, by task), cheat-sheet |
| Guide 1, Basics | entities-and-components, queries, systems, singletons, prefabs, project-structure |
| Guide 2, Changes | structural-changes, change-tracking, bulk, cleanup-and-disable, refs-and-await |
| Guide 3, Data | dynamic-buffers, hierarchy, indexes-and-relations, groups |
| Guide 4, Saves | saves, snapshots, migration-and-unload |
| Guide 5, Production | testing, diagnostics, hosting, **interop** (new) |
| Guide 6, Performance (advanced) | high-performance (measure first, then which page to read), **vector-loops** (new, out of systems), threading, **pairs** (new, with ordered tables), grids, **settling-steps** (new, out of grids: ping-pong, `[GaussSeidel]`) |
| Guide 7, Help | common-mistakes, troubleshooting, analyzer |
| Samples | index, hello-world, save-load, game-loop, hot-reload, multi-world, actors, godot, **interop** (new), ../example, voxel-server |
| Compare | as today |
| Reference | api, reference, glossary, performance, why-fast, architecture, faq, ai, decisions, changelog, migration, roadmap |

Inside a page the same order holds: `systems` starts with one `[ForEach]` method and leaves vector loops, fusion and
parallel passes to their pages; `queries` starts with a filter and ends with runs over raw columns.

**Coverage on 2026-12-24** (a script over the public, not hidden types, English prose only): 135 types, 27 named in no
page, 23 in no guide page, 5 in no complexity table. Owners of the ones users write or receive:

| Page | Names it has to explain |
|---|---|
| systems, singletons | `[MinBy]`, `[MaxBy]`, `[View]`, `FusionMode`, `IDrain` / `[Drain]` |
| queries | `ComponentRun`, `IForEachRun`, `World.ForEachRuns`, `RowClusters` |
| hierarchy, indexes-and-relations | `DescendantWalk`, `Subtree`, `Sources`, `Matches`, `RelationIndex`, `ValueIndex`, the index extensions |
| pairs | `[Neighbor]`, `[OrderBy]`, `IOrderKey`, `OrderedTables`, `ClusterPair` |
| vector-loops | `LaneMath`, `Lanes`; `ILane`, `Lane128` / `256` / `512`, `LaneKernel` are for generated code: say so, once |
| grids, settling-steps | `Ground`, `ILayer`, `ITileLayers`, `Column`, `TileColumns`, `TileCursor`, `TileRow(s)`, `TileIds`, `[GaussSeidel]` |
| interop | `[ExportWorld]`, `[ExportComponent]`, `[Export]`, `NativeAbi` |

`VisitStamp` and any other name no user should write: hide it (`EditorBrowsable`) instead of documenting it, if the
generated code still compiles.

## 1. Pages

79 rows (an en/zh pair is one; `reference/` is generated and left out): 17 rewrite, 36 edit, 26 check.

Anatomy: applies to feature pages (guide); "generator tabs" = no "You write / The generator writes" tabs where the sweep asks for them.

| Page | docs-todos sections (line) | Lacks | Stale names or behavior | Size |
|---|---|---|---|---|
| `index` | 5 Sweep 2026-11-07: read; 3681 feat-net11 | generator tabs | seoTitle says .NET 10 (todo at 3681); feature list predates 4.8 | edit |
| `what-is-ecs` | 3681 feat-net11 | - | "What does EasyEcs add?" predates 4.8; .NET wording (3681) | edit |
| `features` | 5 Sweep 2026-11-07: read; 669 feat-inline; 3681 feat-net11; 4823 exemplar-finish | - | 751 (zh 632) "EECS002 to EECS089"; no 4.8 feature (sweep, line 131); 636 ForEachParallel prose to re-check | rewrite |
| `changelog` | 5 Sweep 2026-11-07: read; 536 Final pass; 624 Merged feat-analyzer; 640 feat-sched; 647 feat-cow-buffers; 661 feat-structural-simd; 669 feat-inline; 677 feat-views; 684 feat-fusion; 693 fix-parallel-alloc; 700 feat-loop-shape; 708 audit-analyzer-tests; 716 feat-lookupkey-chunkrows; 734 feat-eecs103; 750 feat-lookup-gather; 903 feat-call-inliner; 929 feat-locality-core; 1348 feat-prefetch-all; 1424 feat-generator-gaps; 1534 Vocabulary renames; 1560 Owner answers 2026-10-27; 1573 fix-ci; 1666 feat-fewer-copies; 1696 feat-emit-segments; 1732 feat-symmetric-pairs; 1834 feat-streaming-stores; 1871 feat-tiles-pingpong; 1999 feat-switch-masks; 2037 feat-foreign-bodies; 2110 feat-deferred-consume; 2164 feat-small-next; 2345 feat-later-small; 2390 feat-roslyn-guidance; 2456 feat-owner-calls; 2792 feat-inner-loops; 3076 feat-aot-tables; 3183 feat-generated-members; 3221 fix-core-lane1; 3253 feat-inner-loops; 3412 feat-lane4-generator; 3537 feat-analyzer-lane2; 3583 feat-lane5-renames; 3617 feat-lane4-rest; 3681 feat-net11; 3730 feat-ground-layer; 3754 feat-lane1-core; 3774 feat-interleaved-256; 3812 feat-lane-kernel; 3840 feat-lane-shapes; 3989 fix-allocation-tests-warmup; 4048 chunk-floor-by-bytes; 4088 perf-c0ab; 4103 perf-c0cd; 4122 perf-c0e-c11; 4146 perf-c0f; 4160 research-pair-churn; 4183 research-pair-filtered-rows; 4201 research-pair-draw-few; 4219 perf-c16; 4235 perf-c19; 4332 N1; 4472 N3; 4655 N5; 4753 research-pair-wide-clusters; 4778 Reserve and the; 4802 research-pair-hilbert-3d; 4823 exemplar-finish | - | 4.8 section: ChunkRows x4 lines, IndexKey x2, IDirectIndexed, 109 `Pad`; no mention of OrderBy, Accumulate, Drain, MaxRows, ITileLayers, Ground, CopyEntities, GaussSeidel, EasyEcs.Native, mimalloc | rewrite |
| `migration` | 5 Sweep 2026-11-07: read; 536 Final pass; 613 Owner review decided; 640 feat-sched; 661 feat-structural-simd; 684 feat-fusion; 750 feat-lookup-gather; 1185 feat-locality-pairs; 1247 feat-pairs-2; 1424 feat-generator-gaps; 1534 Vocabulary renames; 1560 Owner answers 2026-10-27; 1666 feat-fewer-copies; 1871 feat-tiles-pingpong; 2086 feat-tiles-rest; 3583 feat-lane5-renames | - | no World.ParallelChunkRows -> MaxChunkSize entry (719, zh 640 name the old one as 4.x history); 289 IDirectIndexed, 291 PaddedTile, 292 TileReads in the 4.8 new-types list | edit |
| `getting-started` | 5 Sweep 2026-11-07: read; 3347 fix-tooling-lane3; 3681 feat-net11 | generator tabs | seoTitle .NET 10 (3681); countdown lesson (sweep) | edit |
| `demo` | 5 Sweep 2026-11-07: read; 734 feat-eecs103; 3370 feat-inner-loops-rest; 3812 feat-lane-kernel; 4823 exemplar-finish | - | already on the plain MovementSystem/DragSystem (lines 57-69); docs/public/demo rebuild belongs to the pass (not verified stale here) | check |
| `ecs-principles` | 4311 A2: EECS086, EECS109 | - | 203 and 317 countdown/absolute-deadline lesson; 1 new rule link may be needed | check |
| `example` | 5 Sweep 2026-11-07: read; 536 Final pass; 661 feat-structural-simd; 677 feat-views; 1185 feat-locality-pairs; 1424 feat-generator-gaps; 3183 feat-generated-members; 3338 The battle server's; 3412 feat-lane4-generator; 3617 feat-lane4-rest; 3812 feat-lane-kernel | - | walkthrough predates BattleServer.cs changes (Steer parallel, Thaw SimdMode, Accumulate/Reduce<T>, FireReplica bool); views, prefab, Drain, pair method, lambda pass not placed | rewrite |
| `cheat-sheet` | 5 Sweep 2026-11-07: read; 586 Declaration surface; 669 feat-inline; 677 feat-views | generator tabs | 55 `class S<T> : EcsSystem` (removed form); no Accumulate, Drain, OrderBy, Neighbor, GaussSeidel, MaxRows, FusionMode, Cell, ITileLayers, c.Columns, CopyEntities, ReserveBuffers | rewrite |
| `samples/index` | 5 Sweep 2026-11-07: read; 1720 feat-ghost-rows | generator tabs | sample descriptions vs the rewritten samples | check |
| `samples/hello-world` | - | generator tabs | - | check |
| `samples/game-loop` | - | generator tabs | sample code committed after the page (code 2026-11-16): regions, prose and output to re-check | edit |
| `samples/save-load` | - | generator tabs | sample code committed after the page (code 2026-11-16): regions, prose and output to re-check | edit |
| `samples/multi-world` | 1720 feat-ghost-rows; 2456 feat-owner-calls | generator tabs | - | check |
| `samples/hot-reload` | 2037 feat-foreign-bodies | generator tabs | sample code committed after the page (code 2026-11-16): regions, prose and output to re-check | edit |
| `samples/actors` | - | generator tabs | - | check |
| `samples/godot` | - | generator tabs | sample code committed after the page (code 2026-11-16): regions, prose and output to re-check | edit |
| `samples/voxel-server` | 5 Sweep 2026-11-07: read; 1185 feat-locality-pairs; 1584 feat-zombie-field; 1871 feat-tiles-pingpong; 2086 feat-tiles-rest; 2110 feat-deferred-consume; 2210 feat-field-gaps; 2792 feat-inner-loops; 3183 feat-generated-members; 3253 feat-inner-loops; 3347 fix-tooling-lane3; 4823 exemplar-finish | generator tabs | sample code changed after the page (page aced169b 2026-11-18, sample d66fbe1d 2026-12-23) | rewrite |
| `guide/basics/project-structure` | 5 Sweep 2026-11-07: read; 3537 feat-analyzer-lane2 | Best practices*, generator tabs | countdown lesson; the template Spawner (sweep, 3537) | edit |
| `guide/basics/entities-and-components` | - | Best practices* | - | edit |
| `guide/basics/prefabs` | 5 Sweep 2026-11-07: read; 647 feat-cow-buffers; 4746 Parallel passes and; 4778 Reserve and the | Best practices*, generator tabs | 91-108 `Countdown` spawner example (countdown lesson); reserve table (4746, 4778) | edit |
| `guide/basics/queries` | 2147 feat-generator-cost; 2164 feat-small-next; 3792 feat-generated-text-2; 4560 N4 | Best practices* | "The generator writes" text of [EntityMethod] (2147, 2164, 3792); no ForEachRuns (4560) | edit |
| `guide/basics/systems` | 661 feat-structural-simd; 700 feat-loop-shape; 741 feat-gather-always; 750 feat-lookup-gather; 760 Locality phase 0; 772 Calls in vector; 814 feat-arm-parity; 838 feat-prefetch-gate; 903 feat-call-inliner; 1424 feat-generator-gaps; 1573 fix-ci; 1999 feat-switch-masks; 2037 feat-foreign-bodies; 2110 feat-deferred-consume; 2164 feat-small-next; 2345 feat-later-small; 2792 feat-inner-loops; 3253 feat-inner-loops; 3370 feat-inner-loops-rest; 3412 feat-lane4-generator; 3490 feat-later-halos; 3617 feat-lane4-rest; 3792 feat-generated-text-2; 3812 feat-lane-kernel; 3840 feat-lane-shapes; 4035 feat-lane-walk; 4311 A2: EECS086, EECS109; 4737 Measuring systems in | Best practices* | vector-loop section predates lane kernel, inlined calls, switches, foreign bodies, wide forms; no MaxRows, lambda passes as their own topic, fusion | rewrite |
| `guide/basics/singletons` | 5 Sweep 2026-11-07: read; 3412 feat-lane4-generator | Best practices*, generator tabs | - | edit |
| `guide/changes/structural-changes` | 5 Sweep 2026-11-07: read; 2110 feat-deferred-consume; 3370 feat-inner-loops-rest; 3412 feat-lane4-generator; 4778 Reserve and the | Best practices* | 59 `weapon.Cooldown-- > 0` countdown example; D122 order and narrow-lane sentences (3370, 3412) | edit |
| `guide/changes/bulk` | 5 Sweep 2026-11-07: read | Best practices*, generator tabs | - | edit |
| `guide/changes/cleanup-and-disable` | 5 Sweep 2026-11-07: read | Best practices*, generator tabs | - | edit |
| `guide/changes/refs-and-await` | 929 feat-locality-core | Best practices* | sort as a structural change (929) | edit |
| `guide/changes/change-tracking` | 5 Sweep 2026-11-07: read; 3338 The battle server's; 3754 feat-lane1-core; 4311 A2: EECS086, EECS109 | Best practices*, generator tabs | - | edit |
| `guide/data/dynamic-buffers` | 647 feat-cow-buffers; 1424 feat-generator-gaps; 2086 feat-tiles-rest; 2792 feat-inner-loops; 4311 A2: EECS086, EECS109 | Best practices* | no copy-on-write text (647), no ReserveBuffers (1424) | edit |
| `guide/data/indexes-and-relations` | 760 Locality phase 0; 838 feat-prefetch-gate; 1348 feat-prefetch-all; 3183 feat-generated-members; 3537 feat-analyzer-lane2; 3754 feat-lane1-core | Best practices* | no SlotsPerAxis, tuple-key cost, EECS132 case (3183, 3537, 3754) | edit |
| `guide/data/hierarchy` | 5 Sweep 2026-11-07: read | Best practices*, generator tabs | - | check |
| `guide/data/groups` | - | Best practices* | - | check |
| `guide/saves/snapshots` | 5 Sweep 2026-11-07: read; 647 feat-cow-buffers; 929 feat-locality-core; 1573 fix-ci; 1666 feat-fewer-copies; 2245 feat-borrowed-rest; 3221 fix-core-lane1 | Best practices*, generator tabs | 293 "Buffers are copied" (copy-on-write since D124 draft) | edit |
| `guide/saves/saves` | 5 Sweep 2026-11-07: read; 929 feat-locality-core; 2110 feat-deferred-consume; 2245 feat-borrowed-rest; 4311 A2: EECS086, EECS109 | Best practices*, generator tabs | row order kept (929); LoadEntities/SaveEntities notes (2110) | edit |
| `guide/saves/migration-and-unload` | 2456 feat-owner-calls; 3221 fix-core-lane1 | Best practices* | no CopyEntities<TTag> (2456); pair/ordered-table plugin note (3221) | edit |
| `guide/performance/threading` | 5 Sweep 2026-11-07: read; 640 feat-sched; 716 feat-lookupkey-chunkrows; 722 fix-zh-reference; 1424 feat-generator-gaps; 1489 feat-microarch; 1720 feat-ghost-rows; 1732 feat-symmetric-pairs; 1974 feat-stage-catch; 2079 feat-renames; 2164 feat-small-next; 2792 feat-inner-loops; 3143 feat-later-accumulate; 3183 feat-generated-members; 3412 feat-lane4-generator; 3537 feat-analyzer-lane2; 3617 feat-lane4-rest; 3792 feat-generated-text-2; 3989 fix-allocation-tests-warmup; 4048 chunk-floor-by-bytes; 4088 perf-c0ab; 4103 perf-c0cd; 4122 perf-c0e-c11; 4146 perf-c0f; 4235 perf-c19; 4311 A2: EECS086, EECS109; 4746 Parallel passes and; 4753 research-pair-wide-clusters | Best practices*, Before you start | 809 GetSingleton<Emitted<Hit>> (throws before first emit); no Accumulate/Drain/pair/chunk-floor text | rewrite |
| `guide/performance/high-performance` | 5 Sweep 2026-11-07: read; 536 Final pass; 624 Merged feat-analyzer; 741 feat-gather-always; 750 feat-lookup-gather; 929 feat-locality-core; 3412 feat-lane4-generator; 3617 feat-lane4-rest; 4077 perf-align-prefetch | Best practices*, Full example, What it costs, Before you start | lookup "no vector form" line (750); no ordered tables | rewrite |
| `guide/performance/grids` | 5 Sweep 2026-11-07: read; 536 Final pass; 603 Owner request 2026-10-24; 1560 Owner answers 2026-10-27; 1573 fix-ci; 1584 feat-zombie-field; 1871 feat-tiles-pingpong; 2072 feat-tile-reads; 2086 feat-tiles-rest; 2210 feat-field-gaps; 2456 feat-owner-calls; 2792 feat-inner-loops; 3183 feat-generated-members; 3370 feat-inner-loops-rest; 3490 feat-later-halos; 3712 feat-ground-cells; 3730 feat-ground-layer; 3792 feat-generated-text-2; 4048 chunk-floor-by-bytes; 4311 A2: EECS086, EECS109 | Best practices*, Before you start | predates Cell<,>, ground cells, layers, GaussSeidel, ExchangeHalo steps; hand Load128 first | rewrite |
| `guide/production/hosting` | 3076 feat-aot-tables | Best practices* | Native AOT paragraph (3076, 4235) | edit |
| `guide/production/testing` | 693 fix-parallel-alloc | Best practices* | 0 B measuring advice (693) | check |
| `guide/production/diagnostics` | 693 fix-parallel-alloc | Best practices* | LastAllocated note (693) | edit |
| `guide/help/analyzer` | 5 Sweep 2026-11-07: read; 603 Owner request 2026-10-24; 624 Merged feat-analyzer; 669 feat-inline; 677 feat-views; 684 feat-fusion; 700 feat-loop-shape; 708 audit-analyzer-tests; 716 feat-lookupkey-chunkrows; 730 audit-analyzer-tests; 734 feat-eecs103; 750 feat-lookup-gather; 760 Locality phase 0; 903 feat-call-inliner; 929 feat-locality-core; 1247 feat-pairs-2; 1424 feat-generator-gaps; 1573 fix-ci; 1653 fix-kernel-foreign; 1732 feat-symmetric-pairs; 1871 feat-tiles-pingpong; 1974 feat-stage-catch; 1999 feat-switch-masks; 2037 feat-foreign-bodies; 2086 feat-tiles-rest; 2110 feat-deferred-consume; 2164 feat-small-next; 2210 feat-field-gaps; 2345 feat-later-small; 2390 feat-roslyn-guidance; 2456 feat-owner-calls; 2792 feat-inner-loops; 3183 feat-generated-members; 3253 feat-inner-loops; 3370 feat-inner-loops-rest; 3412 feat-lane4-generator; 3490 feat-later-halos; 3537 feat-analyzer-lane2; 3617 feat-lane4-rest; 3712 feat-ground-cells; 3730 feat-ground-layer; 3840 feat-lane-shapes; 4048 chunk-floor-by-bytes; 4311 A2: EECS086, EECS109; 4332 N1; 4402 N2; 4560 N4 | (reference page) | 3-4 seoTitle/description "EECS002-EECS089"; no section for EECS090-EECS138 ids (src has up to EECS138); 2915 GetSingleton<Emitted<T>> | rewrite |
| `guide/help/common-mistakes` | 5 Sweep 2026-11-07: read; 624 Merged feat-analyzer; 3537 feat-analyzer-lane2; 4311 A2: EECS086, EECS109 | (reference page) | 1059 GetSingleton<Emitted<Hit>>; 1174 EECS range; no EECS128/129 anchors (3537) | edit |
| `guide/help/troubleshooting` | 5 Sweep 2026-11-07: read; 624 Merged feat-analyzer; 3412 feat-lane4-generator; 3617 feat-lane4-rest | (reference page) | 478 EECS range | edit |
| `api` | 5 Sweep 2026-11-07: read; 647 feat-cow-buffers; 684 feat-fusion; 700 feat-loop-shape; 722 fix-zh-reference; 750 feat-lookup-gather; 795 feat-amac; 1185 feat-locality-pairs; 1247 feat-pairs-2; 1424 feat-generator-gaps; 1696 feat-emit-segments; 1732 feat-symmetric-pairs; 1834 feat-streaming-stores; 1871 feat-tiles-pingpong; 2086 feat-tiles-rest; 2110 feat-deferred-consume; 2210 feat-field-gaps; 2456 feat-owner-calls; 2549 feat-later-memory; 2792 feat-inner-loops; 3183 feat-generated-members; 3221 fix-core-lane1; 3253 feat-inner-loops; 3490 feat-later-halos; 3730 feat-ground-layer; 3840 feat-lane-shapes; 4332 N1; 4402 N2; 4472 N3; 4560 N4; 4655 N5; 4753 research-pair-wide-clusters; 4802 research-pair-hilbert-3d | - | 66 (zh 63) RowClusters text: Pairs cutoff (sweep); rows missing (sweep); no EasyEcs.Native section | rewrite |
| `architecture` | 5 Sweep 2026-11-07: read; 838 feat-prefetch-gate; 929 feat-locality-core; 2037 feat-foreign-bodies; 2147 feat-generator-cost; 2164 feat-small-next; 2245 feat-borrowed-rest; 2390 feat-roslyn-guidance; 2549 feat-later-memory; 2690 feat-page-faults; 3076 feat-aot-tables; 4122 perf-c0e-c11 | - | 281 (zh 237) "EECS002–EECS103"; memory/huge pages/mimalloc, generator stages | edit |
| `glossary` | 5 Sweep 2026-11-07: read; 624 Merged feat-analyzer; 669 feat-inline; 677 feat-views; 684 feat-fusion; 929 feat-locality-core; 1534 Vocabulary renames; 1549 Terminology audit; 1696 feat-emit-segments; 1720 feat-ghost-rows; 1871 feat-tiles-pingpong; 2110 feat-deferred-consume; 2210 feat-field-gaps; 2456 feat-owner-calls; 2792 feat-inner-loops; 3183 feat-generated-members; 3730 feat-ground-layer; 4332 N1; 4472 N3; 4560 N4; 4655 N5 | - | missing terms (sweep S5 and later sections) | rewrite |
| `performance` | 814 feat-arm-parity; 838 feat-prefetch-gate; 903 feat-call-inliner; 1348 feat-prefetch-all; 1489 feat-microarch; 1999 feat-switch-masks; 2164 feat-small-next; 2210 feat-field-gaps; 2245 feat-borrowed-rest; 2456 feat-owner-calls; 2549 feat-later-memory; 2690 feat-page-faults; 2792 feat-inner-loops; 3583 feat-lane5-renames; 3681 feat-net11 | - | no CI-runner source sentence, no .NET 11 sentence (3681); new benchmark classes | edit |
| `why-fast` | 640 feat-sched; 814 feat-arm-parity; 838 feat-prefetch-gate; 903 feat-call-inliner; 1348 feat-prefetch-all; 1489 feat-microarch; 2164 feat-small-next; 2792 feat-inner-loops; 3681 feat-net11; 4122 perf-c0e-c11 | - | 325 "There is no spinning" (workers spin, 640/D125); 344 ".NET 10 only" | edit |
| `comparison` | 5 Sweep 2026-11-07: read; 536 Final pass; 3681 feat-net11; 3840 feat-lane-shapes | - | 73 EECS002-EECS089; 444 "net10.0 only"; 435 ForEachParallel prose | edit |
| `vs-friflo` | 5 Sweep 2026-11-07: read; 3681 feat-net11 | - | 40 EECS range; .NET wording (3681) | edit |
| `vs-arch` | 3681 feat-net11 | - | .NET wording (3681), claims against 4.8 | check |
| `vs-defaultecs` | 3681 feat-net11 | - | .NET wording (3681), claims against 4.8 | check |
| `vs-unity-entities` | 3681 feat-net11 | - | "net10.0 only"/.NET wording (3681) | check |
| `migrate-from-friflo` | 3681 feat-net11 | - | "net10.0 only"/.NET wording (3681) | check |
| `migrate-from-arch` | 722 fix-zh-reference; 3681 feat-net11 | - | "net10.0 only"/.NET wording (3681) | check |
| `migrate-from-defaultecs` | 3681 feat-net11 | - | "net10.0 only"/.NET wording (3681) | check |
| `faq` | 5 Sweep 2026-11-07: read; 838 feat-prefetch-gate; 1348 feat-prefetch-all; 2549 feat-later-memory; 2690 feat-page-faults; 2792 feat-inner-loops; 3076 feat-aot-tables; 3681 feat-net11 | - | 36 EECS002 to EECS089; .NET wording; no huge pages / GC settings / mimalloc answers | edit |
| `ai` | - | - | follows the public skill | check |
| `decisions` | 5 Sweep 2026-11-07: read; 586 Declaration surface; 613 Owner review decided; 722 fix-zh-reference; 781 Owner decisions on; 1573 fix-ci; 1645 VoxelServer plan: decisions; 2079 feat-renames; 2086 feat-tiles-rest; 3583 feat-lane5-renames | - | stale D15, D22, D77, D90, D129, hook-attribute examples; no index row for D136; records below | rewrite |
| `roadmap` | 5 Sweep 2026-11-07: read; 624 Merged feat-analyzer; 669 feat-inline; 677 feat-views; 708 audit-analyzer-tests; 734 feat-eecs103; 1732 feat-symmetric-pairs; 1834 feat-streaming-stores; 2110 feat-deferred-consume; 2792 feat-inner-loops; 3165 feat-later-research; 3370 feat-inner-loops-rest; 3490 feat-later-halos; 3681 feat-net11; 4332 N1; 4402 N2; 4472 N3; 4560 N4; 4655 N5; 4753 research-pair-wide-clusters; 4802 research-pair-hilbert-3d | - | 43 Tile.Pad; #pair-form "Next: the generated pair form"; push halos to Dropped (3490); #vector-loops-left | rewrite |
| `README.md` | 1720 feat-ghost-rows | (GitHub index) | new pages to list (interop, pairs, fusion, views, lambda passes) | edit |
| `README.md` | 5 Sweep 2026-11-07: read; 536 Final pass; 603 Owner request 2026-10-24; 640 feat-sched; 661 feat-structural-simd; 669 feat-inline; 677 feat-views; 700 feat-loop-shape; 716 feat-lookupkey-chunkrows; 750 feat-lookup-gather; 903 feat-call-inliner; 929 feat-locality-core; 1185 feat-locality-pairs; 1348 feat-prefetch-all; 1424 feat-generator-gaps; 1534 Vocabulary renames; 1666 feat-fewer-copies; 1732 feat-symmetric-pairs; 1834 feat-streaming-stores; 2079 feat-renames; 2110 feat-deferred-consume; 2792 feat-inner-loops; 3253 feat-inner-loops; 3583 feat-lane5-renames; 3730 feat-ground-layer; 4332 N1; 4472 N3; 4655 N5 | <details> generator blocks | 21-23 links demo/.../MovementBatchSystem.cs (file does not exist) and says Span+SIMD; 73, 111 EECS002-EECS089; 335 ChunkRows; 340 IDirectIndexed; numbers (536) | rewrite |
| `skills/easyecs/SKILL.md` | 5 Sweep 2026-11-07: read; 573 Merge notes; 595 Renumbering at merge; 624 Merged feat-analyzer; 669 feat-inline; 677 feat-views; 734 feat-eecs103; 814 feat-arm-parity; 838 feat-prefetch-gate; 903 feat-call-inliner; 929 feat-locality-core; 1185 feat-locality-pairs; 1247 feat-pairs-2; 1348 feat-prefetch-all; 1999 feat-switch-masks; 2110 feat-deferred-consume; 2210 feat-field-gaps; 2345 feat-later-small; 2456 feat-owner-calls; 3183 feat-generated-members; 3681 feat-net11; 3730 feat-ground-layer; 3792 feat-generated-text-2; 4332 N1; 4402 N2 | - | 138 GetSingleton<Emitted<T>>; lacks Drain, Accumulate, Cell, pair methods, fusion, MaxRows, ExportWorld | rewrite |
| `samples/HelloWorld/README.md` | - | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/GameLoop/README.md` | - | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/SaveLoad/README.md` | - | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/MultiWorld/README.md` | - | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/HotReload/README.md` | 2037 feat-foreign-bodies | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/Actors/README.md` | - | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/Godot/README.md` | - | - | file names listed all exist (script); output is checked by CI; prose to re-read | check |
| `samples/VoxelServer/README.md` | 2086 feat-tiles-rest; 3183 feat-generated-members; 3347 fix-tooling-lane3 | - | file names listed all exist (script); code newer than README (2026-12-23 vs 11-18): output and file map to re-check | edit |
| `samples/README.md` | 1720 feat-ghost-rows | - | - | check |
| `templates/README.md` | - | - | - | check |
| `docs/app/routes/home.tsx` | - | - | 276-302 heroCode and stepCode use `class MovementSystem : EcsSystem` (removed in 4.8: does not compile); analyzer count is computed; .NET 10 wording | rewrite |
| `docs/src/lib/feature-comparison.ts` | - | - | no stale name found by grep; rows for new features (interop, pairs) not checked | check |
| `docs/src/components/demo` | 5 Sweep 2026-11-07: read | - | index.tsx 45-47, 64-66 labels "[ForEach] over Span + SIMD" / "the Span version": the demo now compares a generated vector loop with SimdMode.Off | edit |

## 2. Missing pages, splits, moves (proposals)

| Proposal | Why | Sections |
|---|---|---|
| `docs/content/guide/production/interop (+zh)` | N1-N5 to-dos; EasyEcs.Native has no page at all | 4332 N1; 4402 N2; 4472 N3; 4560 N4; 4655 N5 |
| `samples/Interop (+ docs/content/samples/interop, README)` | backlog N6, ledger I1-I5: planned, not written (code, so outside the docs pass proper) | 4655 N5 |
| `docs/content/guide/performance/pairs (+zh)` | pair methods are named only in api.mdx and reference/; ordered tables as a section of it or its own page | 929 feat-locality-core; 1185 feat-locality-pairs; 1247 feat-pairs-2; 1549 Terminology audit; 1732 feat-symmetric-pairs; 1974 feat-stage-catch; 3989 fix-allocation-tests-warmup; 4160 research-pair-churn; 4183 research-pair-filtered-rows; 4201 research-pair-draw-few; 4753 research-pair-wide-clusters; 4802 research-pair-hilbert-3d |
| `guide fusion page (+zh), proposed guide/performance/fusion` | 684 asks for it | 684 feat-fusion; 3370 feat-inner-loops-rest; 3812 feat-lane-kernel |
| `guide views and prefab declarations page (+zh), proposed guide/basics/views` | 677 asks for it | 677 feat-views; 3617 feat-lane4-rest |
| `guide lambda-passes page (+zh), proposed guide/basics/lambda-passes` | 669, 3370 ask for it | 669 feat-inline; 3253 feat-inner-loops; 3370 feat-inner-loops-rest |
| `guide memory section/page (+zh), proposed guide/performance/memory` | 4219, 4235, 4727 name it; it does not exist | 4219 perf-c16; 4235 perf-c19; 4727 ReserveBuffers and a |

- Split `guide/basics/systems` (1,359 lines): move "vector loops" into its own page under `guide/performance/`
  (many to-dos already call it "the vector-loop guide page"), with `_redirects`, search expectations and every
  `#vector-loops` link. Serves 661, 700, 814, 903, 1999, 2037, 3253, 3412, 3792, 3812, 3840, 4035.
- Split `guide/performance/grids` (793 lines) into tiles/cell methods and `[GaussSeidel]` if the rewrite passes the
  size of its neighbors. Serves 1871, 2210, 2456, 2792, 3490, 3712, 3730.
- `guide/help/analyzer` stays one page (F1 links land on `#eecsNNN`).

## 3. Decision records

"Draft" is a line of docs-todos.md unless said otherwise. No unnumbered record can collide: it takes D143 or later.

| Number | Record | Draft | Sections |
|---|---|---|---|
| D115-D117 (reserved) | hooks by name + EECS090; WithAny 2-9; [GroupBy] on member; EntityRandom.Tick by Update | no draft: commits 3157a68, b6c7c0b, 0052f49, 45d6170 (line 91) | 5 Sweep 2026-11-07: read; 586 Declaration surface; 595 Renumbering at merge; 1573 fix-ci |
| D121 (reserved) | pass fusion | 344 | 595 Renumbering at merge; 684 feat-fusion |
| D123 (reserved) | explicit huge pages dropped | agent report only (629): not in git, unverified; largely superseded by R-hugepages | 595 Renumbering at merge; 629 feat-hugepages |
| D124 (reserved) | copy-on-write DynamicBuffer lists | 387 | 595 Renumbering at merge; 647 feat-cow-buffers; 1573 fix-ci |
| D132 (reserved) | element loops share the vector-loop core | 2821 (en), 2836 (zh) | 2792 feat-inner-loops |
| D133 (reserved) | Cell<TCell,TTile> is the stencil form; cell step, inputs, results, layers bound | 3307 (en), 3318 (zh); additions 2792-3075 | 2792 feat-inner-loops; 3253 feat-inner-loops; 3730 feat-ground-layer |
| D137 (reserved; cited by src and roadmap) | ordered rows with cluster boxes | 958-1036 (en), 1108-1148 (zh, NUMBERS to translate) | 929 feat-locality-core; 960 D137; 1110 D137 |
| D138 (reserved) | compaction instructions per machine; Lanes.Selection | 1037-1107 (en), 1149-1183 (zh) | 929 feat-locality-core; 1039 D138; 1151 D138 |
| D139 (reserved) | the pair form (+ pairs-2 sub-records) | 1229; 1313-1337 | 1185 feat-locality-pairs; 1247 feat-pairs-2 |
| D140 (reserved) | pair ties and the nearest form | 1243 | 1185 feat-locality-pairs |
| D77 rewrite in place | stencils one cell at a time | 3324 (supersedes the draft near 2897) | 2792 feat-inner-loops; 3253 feat-inner-loops |
| D15 rewrite in place | net10.0 only, runs on .NET 10 and later | 3687 | 3681 feat-net11 |
| D129 amendment | no code fix for never-shipped names | docs-todos S3, 3600 | 5 Sweep 2026-11-07: read; 3583 feat-lane5-renames |
| amendments: D22, D28, D80, D90, D122, D125, D127, D130, D131, D135 | rewrites of existing records | 640, 903, 2792, 3370, 3412, 3490, 4048, 4122 | 624 Merged feat-analyzer; 640 feat-sched; 708 audit-analyzer-tests; 3370 feat-inner-loops-rest; 3412 feat-lane4-generator; 4048 chunk-floor-by-bytes |
| next free (D143+) | Declarations not added | 613 | 613 Owner review decided |
| next free (D143+) | wide components on ARM64 (TBL form) | 814 (draft in a branch hand-off: not in git, unverified); its "D136 or next" is taken | 814 feat-arm-parity |
| next free (D143+) | prefetching behind cache gates (one record per gate family; status S7) | 838, 1348; S7 | 5 Sweep 2026-11-07: read; 838 feat-prefetch-gate; 1348 feat-prefetch-all |
| next free (D143+) | vector loops inline the user's calls | 903 | 903 feat-call-inliner |
| next free (D143+) | reference-design renames 2026-10-27 and naming choices kept (MaxRows, ForEachCollected, {Owner}ForEach, CopyEntities, ColdStart, Ground, TileColumns) | sweep (line 171-181), 1534, 3583 | 5 Sweep 2026-11-07: read; 1534 Vocabulary renames; 1560 Owner answers 2026-10-27; 3583 feat-lane5-renames |
| next free (D143+) | not added: timer wheel; NUMA/hybrid; batch probes | 781, 795 | 781 Owner decisions on; 795 feat-amac; 2245 feat-borrowed-rest |
| next free (D143+) | two reduction chains; dropped skips | 1489 | 1489 feat-microarch |
| next free (D143+) | VoxelServer plan: declined generator gaps, bundle of lookups, red-black note | 1523, 1584, 1645 | 1424 feat-generator-gaps; 1523 Decided by the; 1584 feat-zombie-field; 1645 VoxelServer plan: decisions |
| next free (D143+) | components of another assembly read as in source (kernel-foreign, then 8g) | 1653, 2037 (agent report: not in git) | 1653 fix-kernel-foreign; 2037 feat-foreign-bodies |
| next free (D143+) | fewer copies; incremental snapshots | 1666 (agent report file: unverified) | 1666 feat-fewer-copies |
| next free (D143+) | Emitted<T> keeps chunk lists as segments | 1696 | 1696 feat-emit-segments |
| next free (D143+) | symmetric pairs once; dropped per-chunk buffers | 1732 | 1732 feat-symmetric-pairs |
| next free (D143+) | streaming stores past the LLC (particles and snapshots) | 408, 2258; roofline 2245-2343 | 1834 feat-streaming-stores; 2245 feat-borrowed-rest |
| next free (D143+) | 0 B tests warm up / Allocations.Steady | 1846, 3989 | 1846 fix-flaky-alloc; 3989 fix-allocation-tests-warmup |
| next free (D143+) | tiles: unpadded cells, ping-pong, GaussSeidel, sleeping, tile reads, pools, LoadPlane | 1871, 1963, 2072, 2086 | 1871 feat-tiles-pingpong; 1963 feat-tiles-pingpong; 2072 feat-tile-reads; 2086 feat-tiles-rest |
| next free (D143+) | every body stage catches its exceptions | 1974 | 1974 feat-stage-catch |
| next free (D143+) | switches and patterns are lane masks | 1999 (8j report: not in git) | 1999 feat-switch-masks |
| next free (D143+) | MaxRows / deferred consume | 2110 (item-9 report: not in git) | 2110 feat-deferred-consume |
| next free (D143+) | declaration models apart from body facts | 2147 (G1 report: not in git) | 2147 feat-generator-cost |
| next free (D143+) | EECS033 matches by component | 2164 | 2164 feat-small-next |
| next free (D143+) | a GaussSeidel step can start from nothing; sweeps | 2210 (agent report: not in git) | 2210 feat-field-gaps |
| next free (D143+) | generated entry points; sorts keep scratch; ForEachCollected past 64 ids | 2345 | 2345 feat-later-small |
| next free (D143+) | costly rules in their own analyzer; stages bind implementation-only | 2404 | 2390 feat-roslyn-guidance |
| next free (D143+) | c.Columns, EECS116 fix scope, CopyEntities kept; Enter/lane shift/Rows not built | 2492-2547; 205-260 (drafts 1-3) | 2456 feat-owner-calls |
| next free (D143+) | large tables on 2 MiB pages; permute tables as literals; 128-bit masks literals | 2555, 2606, 3082 | 2549 feat-later-memory; 3076 feat-aot-tables |
| next free (D143+) | a reservation faults its pages in; page-fault attempts not kept | 2697, 261 | 2690 feat-page-faults |
| next free (D143+) | settled "not built": Accumulate sharing a stage; generated ping-pong form; row mask parameter | 294, 317, 3143 | 3143 feat-later-accumulate |
| next free (D143+) | parallel short paths; dropped ideas of #159 remainder | 3143, 3165 | 3143 feat-later-accumulate; 3165 feat-later-research |
| next free (D143+) | [Tile], SlotsPerAxis, [MinBy]/[MaxBy], Beside | 3183 (names only: draft text not in the file) | 3183 feat-generated-members |
| next free (D143+) | inline-array elements as lanes; ParallelFor takes a lambda (WP4) | 3253 | 3253 feat-inner-loops |
| next free (D143+) | push halos built and dropped | 3490 | 3490 feat-later-halos |
| next free (D143+) | analyzer lane 2 candidates | 3537 (text in owner-review.md) | 3537 feat-analyzer-lane2 |
| next free (D143+) | math called once per lane; fused systems run the jobs | 3617 | 3617 feat-lane4-rest |
| next free (D143+) | query stamps visited rows; integer tuple keys; C13 dropped | 3754 | 3754 feat-lane1-core |
| next free (D143+) | two-source permutes in two 256-bit halves | 3774 | 3774 feat-interleaved-256 |
| next free (D143+) | generated text shortened | 3792 | 3792 feat-generated-text-2 |
| next free (D143+) | the lane kernel: one step, walks per width, shapes | 3812, 3840, 4035; docs/plans/designs/lane-kernel.md | 3812 feat-lane-kernel; 3840 feat-lane-shapes; 4035 feat-lane-walk |
| next free (D143+) | merging passes chunked by bytes | 4048, 4103 | 4048 chunk-floor-by-bytes; 4103 perf-c0cd |
| next free (D143+) | masked words from cache lines; one call site; helpers kept; alone runs | 4077, 4088, 4122, 4146 | 4077 perf-align-prefetch; 4088 perf-c0ab; 4122 perf-c0e-c11; 4146 perf-c0f |
| next free (D143+) | pair-pass churn, filtered rows, draw-few, 2D/3D curves, colored phases | 4160-4218, 4753, 4802 | 4160 research-pair-churn; 4183 research-pair-filtered-rows; 4201 research-pair-draw-few; 4753 research-pair-wide-clusters; 4802 research-pair-hilbert-3d |
| next free (D143+) | resize uninitialized; mimalloc blocks and its six companion records; AOT and Wasm builds | 4219, 4235 | 4219 perf-c16; 4235 perf-c19 |
| next free (D143+) | one tombstone list per table | 4778 | 4778 Reserve and the |
| next free (D143+) | EasyEcs.Native: I1-I5 and N1-N5 records | 4367, 4436, 4514, 4607, 4686; interop.md | 4332 N1; 4402 N2; 4472 N3; 4560 N4; 4655 N5 |
| next free (D143+) | guide folders (ledger L10-L11) | no draft: D142 covers source folders; backlog Finish 1 | - |

Owner ledger rows still "due" (`docs/plans/owner-decisions.md`) map as follows: A1 R-D129; A2 R-D115; A3 R-D139;
A4, A5, A10-A18 R-renames (A11, A12 superseded by A14, A15; A13 R-inlineArray and R-amend D80); A6, C8, C9, H7
R-prefetch; A7, L3 glossary; G1 R-declined; G4 R-D137; G6, G8, G9, G11-G14 R-voxel and the voxel-server page; G7
R-voxel or R-amend (severities as the code has them); G10, G15 R-symmetric; G16 R-foreign; G17 R-ownercalls; G18,
C16 R-owner-rev; G19-G21, G23 R-members; G22, L8 the countdown lesson (project-structure, getting-started,
structural-changes); G24 done on demo.mdx (labels left: demo-ui); I1-I5 R-interop; C1 done except records listed; C4,
C5, C6 R-scheduling; C7, H3 R-D139; C10, C11 R-copies; C12 R-hugepages; C13, C14 R-mimalloc; C15 R-pagefaults; T1
R-D77; T3, T4, T8, T9 R-tiles / R-ownercalls / voxel-server page; T5, T7, T19 R-tiles and R-owner-rev; T10-T13
R-ownercalls; T14, T15 R-D133; T16-T18 R-ownercalls; H1 R-kernelTBL; H2 R-prefetch; H4 R-streaming; H5 R-hugepages;
L2 grids; L10, L11 R-guidefolders; L14, L16, L17, L21, L25-L27 R-D15 (L16, L21 superseded by L26); L15 R-text;
L19, L34 R-D133; L20, L24 R-mimalloc; L28, L29, L33, L35 R-kernel; L31, L32 R-chunks. P10, P11 and L7 are working
rules (AGENTS.md / docs/AGENTS.md), not pages; AGENTS.md already carries P10 and P11, `docs/AGENTS.md` carries L7.
L54 (ledger, "applied") also asks for a record of the lane kernel's one slower row: R-kernel. L56 is this plan.

## 4. Traceability

`grep -c "^## " docs/plans/docs-todos.md` = 131; rows below: 131; unassigned: 0. 9 need no page or record (done or not a docs item), 122 go to pages or records. Four of the 131 are record drafts written as headings (960, 1039, 1110, 1151).

| Line | Section | Taken by | Note |
|---|---|---|---|
| 5 | Sweep 2026-11-07: read this first (corrections, merged ... | `README.md`, `comparison`, `faq`, `features`, `help/analyzer`, `help/common-mistakes`, `help/troubleshooting`, `vs-friflo`, `architecture`, `glossary`, `skills/easyecs/SKILL.md`, `changelog`, `migration`, `api`, `roadmap`, `decisions`, `cheat-sheet`, `example`, `index`, `getting-started`, `samples/index`, `samples/voxel-server`, `changes/bulk`, `changes/change-tracking`, `changes/cleanup-and-disable`, `data/hierarchy`, `basics/prefabs`, `saves/saves`, `basics/singletons`, `saves/snapshots`, `performance/threading`, `performance/high-performance`, `performance/grids`, `demo`, `docs/src/components/demo`, `changes/structural-changes`, `basics/project-structure`, R-D115, R-renames, R-prefetch, R-D129 | S1 superseded for the range by 3183, 3537, 4332, 4402 (src max EECS138); S4 done (c24847b); search-expectations already queries MaxChunkSize (line 14 of the json) |
| 516 | Code (running) | - | done already: both items [x] (merges 290b3d4, c642c0a are commits in the repository) |
| 524 | Performance checks | - | done already: all four items [x] (lines 525-534); no docs page work |
| 536 | Final pass (after everything above) | `README.md`, `example`, `changelog`, `migration`, `comparison`, `performance/grids`, `performance/high-performance` |  |
| 549 | Also in 4.8 (owner, 2026-10-23) | - | done already: three items [x]; src/EasyEcs.Generator/Analyzer/EasyEcsAnalyzer.Parallel.cs and Kernel.Pairs.cs exist |
| 556 | Done this round (for the record) | - | done already: a record of code merged, no docs item (lines 556-565) |
| 567 | #138 merge gate (2026-10-24) | - | done already: a benchmark merge gate, no docs item (567-572); its requested rerun is not verifiable here |
| 573 | Merge notes (agents started before e7a47e6) | `skills/easyecs/SKILL.md` |  |
| 578 | Folder restructure (after every agent branch is merged, ... | - | done already: folders exist as AGENTS.md Layout lists them; record D142 is in decisions.mdx; backlog Finish 1 [x] |
| 586 | Declaration surface (declarations.md) — mine at merge, no ... | `cheat-sheet`, `decisions`, R-D115 | P1-P6 superseded: decided (ledger A2); P7 superseded by 595 |
| 595 | Renumbering at merge (naming audit, sent to agents) | `skills/easyecs/SKILL.md`, R-D115, R-D121, R-D123, R-D124 | numbering plan; EECS range superseded by sweep S1 |
| 603 | Owner request 2026-10-24 (after restart) | `performance/grids`, `README.md`, `help/analyzer` | cell kernels superseded by 2792/3307 (Cell<,>); wide rows by 3412/3490 |
| 613 | Owner review decided (2026-10-24), removed from ... | R-declined, `migration`, `decisions` |  |
| 624 | Merged feat-analyzer (16989bb, 2026-10-24): EECS055 ... | `skills/easyecs/SKILL.md`, `help/analyzer`, `help/common-mistakes`, `help/troubleshooting`, `performance/high-performance`, `changelog`, `glossary`, `roadmap`, R-amend |  |
| 629 | feat-hugepages (WP1) DROPPED (2026-10-24): gain 0-12% at 1M ... | R-D123 | superseded in part by 2549 (huge pages built, ledger C12) |
| 635 | #161 add-on (from the constant-fold question) | - | done already: decisions.mdx D127 lists Pow by 2, 3, 4, -1, -2 and 0.5 (FloatMode.Fast) and "Pow by other exponents" as not lowered |
| 640 | feat-sched merged (b3ce794) — docs to-dos | `performance/threading`, `README.md`, `changelog`, `migration`, `why-fast`, R-amend |  |
| 647 | feat-cow-buffers merged — docs to-dos (D124) | `data/dynamic-buffers`, `basics/prefabs`, `saves/snapshots`, `api`, `changelog`, R-D124 |  |
| 661 | feat-structural-simd merged (cb9e156) — docs to-dos (D122 ... | `example`, `basics/systems`, `README.md`, `changelog`, `migration` | BattleServer.cs comment is code, not a page |
| 669 | feat-inline merged — docs to-dos (D112-D114 written by the ... | N-lambda, `help/analyzer`, `cheat-sheet`, `features`, `glossary`, `changelog`, `README.md`, `roadmap`, `skills/easyecs/SKILL.md` |  |
| 677 | feat-views merged — docs to-dos (D109-D111 written) | N-views, `help/analyzer`, `cheat-sheet`, `glossary`, `roadmap`, `changelog`, `README.md`, `skills/easyecs/SKILL.md`, `example` |  |
| 684 | feat-fusion merged — docs to-dos (D121 text in the agent's ... | N-fusion, R-D121, `help/analyzer`, `glossary`, `api`, `changelog`, `migration` |  |
| 691 | Scheduling (owner, 2026-10-25): up to 3 code agents at once ... | - | done already: an agent-scheduling rule, not a docs item (691-692) |
| 693 | fix-parallel-alloc (D128, merged) | `production/diagnostics`, `production/testing`, `changelog` |  |
| 700 | feat-loop-shape (D126, D127, merged) | `basics/systems`, `help/analyzer`, `api`, `changelog`, `README.md` |  |
| 708 | audit-analyzer-tests step 1 (merged) | `help/analyzer`, `roadmap`, `changelog`, R-amend |  |
| 716 | feat-lookupkey-chunkrows (D129, D130, merged) | `performance/threading`, `help/analyzer`, `changelog`, `README.md` | decisions D129/D130 written |
| 722 | fix-zh-reference (merged af585ed; done, its src XML items ... | `migrate-from-arch`, `decisions`, `api`, `performance/threading` | zh-only fixes; "done" for its src XML items |
| 730 | audit-analyzer-tests step 2 (merged) | `help/analyzer` |  |
| 734 | feat-eecs103 (D134, merged) | `help/analyzer`, `changelog`, `roadmap`, `skills/easyecs/SKILL.md`, `demo` | demo part done: demo.mdx includes MovementSystem.cs, no MovementBatchSystem in demo/EasyEcs.Demo/Systems |
| 741 | feat-gather-always (D131 measured again, gathers stay on ... | `performance/high-performance`, `basics/systems` |  |
| 750 | feat-lookup-gather (D131, merged) | `performance/high-performance`, `basics/systems`, `help/analyzer`, `changelog`, `README.md`, `migration`, `api` |  |
| 760 | Locality phase 0 merged (0e206d8): pitfalls users hit (docs ... | `data/indexes-and-relations`, `basics/systems`, `help/analyzer` |  |
| 772 | Calls in vector loops (owner question 2026-10-26) | `basics/systems` | superseded in part by 903 (helpers are inlined) |
| 781 | Owner decisions on owner-review (2026-10-26): decision ... | R-scheduling, `decisions` |  |
| 795 | feat-amac (borrowed-ideas.md item 1, locality.md 6.3; ... | R-scheduling, `api` | prefetch text superseded by 838 and 1348 |
| 814 | feat-arm-parity: wide components on ARM64, the arm64 job's ... | `basics/systems`, `performance`, `why-fast`, `skills/easyecs/SKILL.md`, R-kernelTBL |  |
| 838 | feat-prefetch-gate: the 16-word locals fix, lookup chases ... | `data/indexes-and-relations`, `basics/systems`, `architecture`, `performance`, `why-fast`, `faq`, `skills/easyecs/SKILL.md`, R-prefetch |  |
| 903 | feat-call-inliner: vector loops inline the user's own calls | `basics/systems`, `help/analyzer`, `performance`, `why-fast`, `changelog`, `README.md`, `skills/easyecs/SKILL.md`, R-inline |  |
| 929 | feat-locality-core (L1 + L3 of locality.md: D137, D138; ... | N-pairs, `performance/high-performance`, `changes/refs-and-await`, `saves/saves`, `saves/snapshots`, `help/analyzer`, `architecture`, `glossary`, `changelog`, `README.md`, `skills/easyecs/SKILL.md`, R-D137, R-D138 |  |
| 960 | D137. Tables keep their rows in the order of a key, with a ... | R-D137 | a record draft inside the 929 block |
| 1039 | D138. Compaction picks its instructions at run time on ... | R-D138 | a record draft inside the 929 block |
| 1110 | D137. 表按键的顺序保存行，每簇一个包围盒 [#d137-ordered-rows] | R-D137 | a record draft inside the 929 block |
| 1151 | D138. 压缩在每台机器上运行时选择指令；`Lanes.Selection` 是唯一的行列表辅助 ... | R-D138 | a record draft inside the 929 block |
| 1185 | feat-locality-pairs (L2: the generated pair form) | N-pairs, `api`, `example`, `README.md`, `migration`, `skills/easyecs/SKILL.md`, `samples/voxel-server`, R-D139, R-D140 |  |
| 1247 | feat-pairs-2 (L2 leftovers: backlog item 1) | N-pairs, `help/analyzer`, `api`, `migration`, `skills/easyecs/SKILL.md`, R-D139 | RowBlocks/reach renames never shipped to users: check against v4.7 before writing a migration entry (sweep S3 rule) |
| 1348 | feat-prefetch-all: every chase the generated code can ... | `data/indexes-and-relations`, `performance`, `why-fast`, `faq`, `skills/easyecs/SKILL.md`, `changelog`, `README.md`, R-prefetch |  |
| 1424 | feat-generator-gaps (G0, G4, G5, G6; G7 not built) | `performance/threading`, `basics/systems`, `data/dynamic-buffers`, `help/analyzer`, `api`, `migration`, `changelog`, `README.md`, `example`, R-voxel | api.mdx rows done on the branch |
| 1489 | feat-microarch (M0-M3, `docs/plans/designs/microarch.md` ... | `performance`, `why-fast`, `performance/threading`, R-microarch |  |
| 1523 | Decided by the owner (2026-10-27): decision records for the ... | R-voxel |  |
| 1534 | Vocabulary renames (owner-approved naming popups, ... | `migration`, `changelog`, `README.md`, R-renames, `glossary` |  |
| 1549 | Terminology audit (2026-10-27, read-only agent): docs-pass ... | `glossary`, N-pairs |  |
| 1560 | Owner answers 2026-10-27 (terminology popup) | `performance/grids`, `migration`, `changelog`, R-renames | ChunkRows fix deletion per sweep S2/S3 |
| 1573 | fix-ci merged (ae9d525): docs-pass leftovers from its report | `decisions`, `changelog`, `saves/snapshots`, `help/analyzer`, `performance/grids`, `basics/systems`, R-D115, R-D124 | EECS103 link note superseded once the analyzer section exists |
| 1584 | feat-zombie-field (backlog item 8: VoxelServer zombies ... | `samples/voxel-server`, `performance/grids`, R-voxel |  |
| 1645 | VoxelServer plan: decisions for the docs pass (owner, ... | R-voxel, `decisions` |  |
| 1653 | fix-kernel-foreign (8b, 8d) | `help/analyzer`, R-foreign | superseded in part by 2037 |
| 1666 | feat-fewer-copies (12c, 12d, 8c FillPool; merged 837c956) | `migration`, `changelog`, `README.md`, `saves/snapshots`, R-copies |  |
| 1696 | feat-emit-segments (12e, merged 4925b09) | `api`, `changelog`, `glossary`, R-segments |  |
| 1720 | feat-ghost-rows (MultiWorld, merged) | `samples/index`, `samples/multi-world`, `samples/README.md`, `README.md`, `glossary`, `performance/threading` | CopyEntities question superseded by 2456 (built) |
| 1732 | feat-symmetric-pairs (8e, voxel-rewrite.md GA4) | N-pairs, `help/analyzer`, `api`, `roadmap`, `changelog`, `README.md`, `performance/threading`, R-symmetric |  |
| 1834 | feat-streaming-stores (merged 1b1aa12) | R-streaming, `api`, `changelog`, `README.md`, `roadmap` |  |
| 1846 | fix-flaky-alloc (decision draft, a record after D135) | R-flaky | tests/AGENTS.md part marked done in the section; superseded in part by 3989 |
| 1871 | feat-tiles-pingpong (items 11, 12a, 12b, GA10, GA3, GA12, ... | `performance/grids`, `help/analyzer`, `api`, `migration`, `changelog`, `glossary`, `samples/voxel-server`, R-tiles | Restart/Columns names superseded by sweep naming (ColdStart, Ground) |
| 1963 | feat-tiles-pingpong merged (2026-10-29): what the final ... | R-tiles |  |
| 1974 | feat-stage-catch (8f) | `help/analyzer`, N-pairs, `performance/threading`, R-stagecatch |  |
| 1999 | feat-switch-masks (8j) | `basics/systems`, `help/analyzer`, `performance`, `changelog`, `skills/easyecs/SKILL.md`, R-switch |  |
| 2037 | feat-foreign-bodies (8g) | `basics/systems`, `help/analyzer`, `samples/hot-reload`, `samples/HotReload/README.md`, `architecture`, `changelog`, R-foreign |  |
| 2072 | feat-tile-reads: tile loads checked once per loop (nothing ... | `performance/grids`, R-tiles |  |
| 2079 | feat-renames | `README.md`, `decisions`, `performance/threading` | [Drain] rename done (23b2b1e) |
| 2086 | feat-tiles-rest (items 11, 12a, 12b leftovers: tile pools ... | `data/dynamic-buffers`, `performance/grids`, `help/analyzer`, `decisions`, `migration`, `api`, `samples/voxel-server`, `samples/VoxelServer/README.md`, R-tiles |  |
| 2110 | feat-deferred-consume (backlog item 9, G10 / GA9): ... | `basics/systems`, `changes/structural-changes`, `saves/saves`, `help/analyzer`, `api`, `samples/voxel-server`, `skills/easyecs/SKILL.md`, `glossary`, `roadmap`, `changelog`, `README.md`, R-deferred |  |
| 2147 | feat-generator-cost (G1): declaration models apart from ... | `architecture`, `basics/queries`, R-gencost |  |
| 2164 | feat-small-next (rename leftovers, EECS033 across ... | `why-fast`, `performance`, `performance/threading`, `basics/systems`, `basics/queries`, `architecture`, `help/analyzer`, `changelog`, R-eecs033 |  |
| 2210 | feat-field-gaps (backlog item 8c): `tile.Restart(value)` ... | `performance/grids`, `glossary`, `api`, `help/analyzer`, `samples/voxel-server`, `performance`, `skills/easyecs/SKILL.md`, R-fieldgaps | Restart superseded by ColdStart (sweep naming) |
| 2245 | feat-borrowed-rest (backlog item 7: streaming copies, ... | `performance`, `saves/snapshots`, `saves/saves`, `architecture`, R-streaming, R-scheduling |  |
| 2345 | feat-later-small (backlog: alias entry points, EECS031 ... | `help/analyzer`, `basics/systems`, `skills/easyecs/SKILL.md`, `changelog`, R-small |  |
| 2390 | feat-roslyn-guidance (backlog Later item: analyzer and ... | `help/analyzer`, `architecture`, `changelog`, R-roslyn |  |
| 2456 | feat-owner-calls (the owner's calls (a)-(f) of 2026-10-30 ... | `performance/grids`, `help/analyzer`, `saves/migration-and-unload`, `samples/multi-world`, `api`, `performance`, `skills/easyecs/SKILL.md`, `changelog`, `glossary`, R-ownercalls | TileColumnWalk superseded by TileColumns |
| 2549 | feat-later-memory (#164 huge pages; the Native AOT ... | `performance`, `architecture`, `faq`, `api`, R-hugepages |  |
| 2690 | feat-page-faults (backlog Later: fewer page faults on top ... | `architecture`, `performance`, `faq`, R-pagefaults |  |
| 2792 | feat-inner-loops (element loops, WP0 + WP2 + WP3) — docs ... | `basics/systems`, `data/dynamic-buffers`, `help/analyzer`, `api`, `performance`, `changelog`, `roadmap`, `performance/grids`, `glossary`, `README.md`, `samples/voxel-server`, `why-fast`, `faq`, `performance/threading`, R-D132, R-D133, R-D77 | D77 draft here superseded by 3307-3327 |
| 3076 | feat-aot-tables (backlog Later: Native AOT, no ... | `faq`, `production/hosting`, `architecture`, `changelog`, R-hugepages |  |
| 3143 | feat-later-accumulate (backlog Later: `[Accumulate]` users ... | `performance/threading`, R-later, R-owner-rev |  |
| 3165 | feat-later-research (#159 remainder: HPC, vLLM, database, ... | `roadmap`, R-later |  |
| 3183 | feat-generated-members (`[Tile]`, ... | `performance/grids`, `data/indexes-and-relations`, `performance/threading`, `help/analyzer`, `api`, `example`, `samples/voxel-server`, `samples/VoxelServer/README.md`, `changelog`, `glossary`, `skills/easyecs/SKILL.md`, R-members |  |
| 3221 | fix-core-lane1 (backlog Lane 1, C1-C10: correctness fixes ... | `changelog`, `api`, `saves/migration-and-unload`, `saves/snapshots` |  |
| 3253 | feat-inner-loops (merged 2026-11-08): WP1 lanes, counted ... | `basics/systems`, `help/analyzer`, `api`, `changelog`, `README.md`, `samples/voxel-server`, N-lambda, R-inlineArray, R-D133, R-D77 |  |
| 3338 | The battle server's FireReplica (2026-11-08, at the ... | `example`, `changes/change-tracking` | FireReplica: example.mdx names neither old type |
| 3347 | fix-tooling-lane3 (backlog Lane 3: T1-T14, T19) | `samples/VoxelServer/README.md`, `samples/voxel-server`, `getting-started` | SDK note superseded by global.json 11.0.100 (L14); CI items done on the branch per the section (not re-run) |
| 3370 | feat-inner-loops-rest (what feat-inner-loops left open) | `demo`, N-lambda, N-fusion, `basics/systems`, `changes/structural-changes`, `help/analyzer`, `roadmap`, `performance/grids`, R-amend | demo comparison done (demo.mdx 55-69); labels in demo-ui still old; DocCheck counts superseded by 4048/4311 |
| 3412 | feat-lane4-generator (backlog Lane 4: the vector-loop ... | `changes/structural-changes`, `performance/high-performance`, `help/troubleshooting`, `basics/systems`, `basics/singletons`, `help/analyzer`, `example`, `performance/threading`, `changelog`, R-amend |  |
| 3490 | feat-later-halos (D73's push halos; #160 wide rows on AVX2) | `performance/grids`, `basics/systems`, `help/analyzer`, `roadmap`, `api`, R-halos |  |
| 3537 | feat-analyzer-lane2 (backlog Lane 2: A1, A3-A15) | `help/analyzer`, `data/indexes-and-relations`, `help/common-mistakes`, `performance/threading`, `basics/project-structure`, `changelog`, R-lane2 | "guide/generated-members" page does not exist: goes to systems |
| 3583 | feat-lane5-renames (backlog Lane 5: R1-R6, owner-approved ... | `migration`, `changelog`, `README.md`, `decisions`, `performance`, R-renames, R-D129 |  |
| 3617 | feat-lane4-rest (backlog Lane 4: G5, G7, G8, G15, G17, G18, ... | `performance/high-performance`, `help/troubleshooting`, `help/analyzer`, `basics/systems`, `example`, `performance/threading`, N-views, `changelog`, R-math |  |
| 3671 | The site build's lint:seo (found 2026-11-08 by ... | - | not a page: docs/scripts/lint-seo.ts:353 still caps llms-full.txt at 3_000_000; decision for the pass (listed under judgment) |
| 3681 | feat-net11 and feat-net10-only (ledger L14, L16, L17, L21, ... | `why-fast`, `migrate-from-friflo`, `migrate-from-arch`, `migrate-from-defaultecs`, `vs-defaultecs`, `vs-friflo`, `vs-arch`, `vs-unity-entities`, `faq`, `what-is-ecs`, `roadmap`, `comparison`, `features`, `index`, `getting-started`, `skills/easyecs/SKILL.md`, `performance`, `changelog`, R-D15 |  |
| 3712 | feat-ground-cells (inner-loops leftover (a): a cell method ... | `performance/grids`, `help/analyzer` |  |
| 3730 | feat-ground-layer (owner L34: a ground cell reading one ... | `performance/grids`, `help/analyzer`, `api`, `glossary`, `skills/easyecs/SKILL.md`, `changelog`, `README.md`, R-D133 |  |
| 3754 | feat-lane1-core (backlog Lane 1: C11-C19, the rerun) | `changelog`, `changes/change-tracking`, `data/indexes-and-relations`, R-lane1 |  |
| 3774 | feat-interleaved-256 (from feat-net11's B1: two-source ... | `changelog`, R-il256 |  |
| 3792 | feat-generated-text-2 (ledger L15: the generated text ... | `basics/systems`, `performance/threading`, `performance/grids`, `basics/queries`, `skills/easyecs/SKILL.md`, R-text |  |
| 3812 | feat-lane-kernel (ledger L33: the lane kernel rolled out ... | `basics/systems`, N-fusion, `changelog`, `example`, R-kernel, `demo` | "the vector-loop guide page" is the systems section (sweep target list) |
| 3840 | feat-lane-shapes (owner L33: the lane kernel's shapes after ... | `basics/systems`, `help/analyzer`, `api`, `changelog`, `comparison`, R-kernel |  |
| 3989 | fix-allocation-tests-warmup (0 B tests failing under load; ... | `changelog`, N-pairs, `performance/threading`, R-flaky |  |
| 4035 | feat-lane-walk (package F, form 1: uniforms in the lane ... | `basics/systems`, R-kernel |  |
| 4048 | chunk-floor-by-bytes (owner, L31, L32: a merging pass's ... | `performance/threading`, `changelog`, `help/analyzer`, `performance/grids`, R-chunks, R-amend |  |
| 4077 | perf-align-prefetch (owner, 2026-11-16: alignment and ... | `performance/high-performance`, R-runner |  |
| 4088 | perf-c0ab (backlog C0a, C0b) | `performance/threading`, `changelog`, R-runner |  |
| 4103 | perf-c0cd (backlog C0c, C0d) | `performance/threading`, `changelog`, R-chunks |  |
| 4122 | perf-c0e-c11 (backlog C0e, C11) | `performance/threading`, `architecture`, `why-fast`, `changelog`, R-runner |  |
| 4146 | perf-c0f (backlog C0f) | `performance/threading`, `changelog`, R-runner |  |
| 4160 | research-pair-churn (backlog research-pair-churn: rows that ... | N-pairs, `changelog`, R-pairperf |  |
| 4183 | research-pair-filtered-rows (backlog ... | N-pairs, `changelog`, R-pairperf |  |
| 4201 | research-pair-draw-few (backlog research-pair-draw-few: a ... | N-pairs, `changelog`, R-pairperf |  |
| 4219 | perf-c16 (backlog C16: a table's resize allocates ... | N-memory, `changelog`, R-mimalloc |  |
| 4235 | perf-c19 (backlog C19: a world's unmanaged memory on ... | N-memory, `performance/threading`, `changelog`, R-mimalloc |  |
| 4311 | A2: EECS086, EECS109 and EECS055's bool reason as Warnings ... | `basics/systems`, `performance/threading`, `help/analyzer`, `changes/change-tracking`, `help/common-mistakes`, `data/dynamic-buffers`, `ecs-principles`, `performance/grids`, `saves/saves` | 28 DocCheck baseline problems: not verified (no builds allowed) |
| 4332 | N1: the fixed world ABI (feat-n1-abi; interop.md WP1, ... | N-interop, `help/analyzer`, `api`, `README.md`, `changelog`, `glossary`, `skills/easyecs/SKILL.md`, `roadmap`, R-interop |  |
| 4402 | N2: per-component exports (feat-n2-exports; interop.md WP2, ... | N-interop, `help/analyzer`, `api`, `skills/easyecs/SKILL.md`, `roadmap`, R-interop |  |
| 4472 | N3: the header and the bindings (feat-n3-bindings; ... | N-interop, `api`, `README.md`, `changelog`, `glossary`, `roadmap`, R-interop |  |
| 4560 | N4: host systems (feat-n4-host-systems; interop.md WP4, ... | N-interop, `basics/queries`, `api`, `help/analyzer`, `glossary`, `roadmap`, R-interop |  |
| 4655 | N5: packaging (feat-n5-packaging; interop.md, backlog Lane ... | N-interop, N-interop-sample, `api`, `README.md`, `changelog`, `glossary`, `roadmap`, R-interop |  |
| 4727 | ReserveBuffers and a snapshot (research-water-steady-2000, ... | N-memory | superseded in part by 4778 (same reserve table) |
| 4737 | Measuring systems in a short run ... | `basics/systems` |  |
| 4746 | Parallel passes and the reserve (research-parts-peak, ... | `basics/prefabs`, `performance/threading` |  |
| 4753 | research-pair-wide-clusters (backlog ... | N-pairs, `api`, `roadmap`, `performance/threading`, `changelog`, R-pairperf | curve text superseded in part by 4802 (Hilbert 3D) |
| 4778 | Reserve and the late peaks (research-voxel-late-allocs, ... | `basics/prefabs`, `changes/structural-changes`, `changelog`, R-tombstones |  |
| 4802 | research-pair-hilbert-3d (backlog research-pair-hilbert-3d: ... | N-pairs, `api`, `roadmap`, `changelog`, R-pairperf |  |
| 4823 | exemplar-finish (backlog Finish 2.a, 2.d) | `samples/voxel-server`, `changelog`, `features`, `demo` |  |

## 5. Work packages

In this order; packages touch disjoint files, and a package holds both languages of its pages. W1-W7 can run side by side; W8-W13 come after them, in order (shared pages last).

| Package | Files | To-dos (sections) | Skill | Note |
|---|---|---|---|---|
| W0 settle first (no page) | - | - | audit-docs, audit-naming | the judgment list: anatomy (Best practices), new page set and paths, D numbering. Name check of every new API before pages teach it. |
| W1 analyzer | `guide/help/analyzer.mdx/.zh` | 5, 603, 624, 669, 677, 684, 700, 708, 716, 730, 734, 750, 760, 903, 929, 1247, 1424, 1573, 1653, 1732, 1871, 1974, 1999, 2037, 2086, 2110, 2164, 2210, 2345, 2390, 2456, 2792, 3183, 3253, 3370, 3412, 3490, 3537, 3617, 3712, 3730, 3840, 4048, 4311, 4332, 4402, 4560 | audit-docs, audit-analyzer | with the guard test (every id anchored, severities equal to the descriptors); largest single file, alone |
| W2 new pages | `docs/content/guide/performance/pairs (+zh)`, `guide fusion page (+zh), proposed guide/performance/fusion`, `guide views and prefab declarations page (+zh), proposed guide/basics/views`, `guide lambda-passes page (+zh), proposed guide/basics/lambda-passes`, `docs/content/guide/production/interop (+zh)`, `guide memory section/page (+zh), proposed guide/performance/memory` | 669, 677, 684, 929, 1185, 1247, 1549, 1732, 1974, 3253, 3370, 3617, 3812, 3989, 4160, 4183, 4201, 4219, 4235, 4332, 4402, 4472, 4560, 4655, 4727, 4753, 4802 | audit-docs, feature | owns the new files and meta.json of guide folders, so W3-W5 do not touch meta.json |
| W3 vector loops and grids | `guide/basics/systems.mdx/.zh`, `guide/performance/grids.mdx/.zh`, `guide/performance/high-performance.mdx/.zh` | 5, 536, 603, 624, 661, 700, 741, 750, 760, 772, 814, 838, 903, 929, 1424, 1560, 1573, 1584, 1871, 1999, 2037, 2072, 2086, 2110, 2164, 2210, 2345, 2456, 2792, 3183, 3253, 3370, 3412, 3490, 3617, 3712, 3730, 3792, 3812, 3840, 4035, 4048, 4077, 4311, 4737 | audit-docs, audit-vector-loops |  |
| W4 threading and structure | `guide/performance/threading.mdx/.zh`, `guide/changes/structural-changes.mdx/.zh`, `guide/changes/bulk.mdx/.zh`, `guide/changes/cleanup-and-disable.mdx/.zh`, `guide/changes/refs-and-await.mdx/.zh`, `guide/changes/change-tracking.mdx/.zh`, `guide/basics/singletons.mdx/.zh`, `guide/basics/queries.mdx/.zh` | 5, 640, 716, 722, 929, 1424, 1489, 1720, 1732, 1974, 2079, 2110, 2147, 2164, 2792, 3143, 3183, 3338, 3370, 3412, 3537, 3617, 3754, 3792, 3989, 4048, 4088, 4103, 4122, 4146, 4235, 4311, 4560, 4746, 4753, 4778 | audit-docs |  |
| W5 data, saves, production, other basics | `guide/data/dynamic-buffers.mdx/.zh`, `guide/data/indexes-and-relations.mdx/.zh`, `guide/data/hierarchy.mdx/.zh`, `guide/data/groups.mdx/.zh`, `guide/saves/snapshots.mdx/.zh`, `guide/saves/saves.mdx/.zh`, `guide/saves/migration-and-unload.mdx/.zh`, `guide/production/hosting.mdx/.zh`, `guide/production/testing.mdx/.zh`, `guide/production/diagnostics.mdx/.zh`, `guide/basics/prefabs.mdx/.zh`, `guide/basics/entities-and-components.mdx/.zh`, `guide/basics/project-structure.mdx/.zh` | 5, 647, 693, 760, 838, 929, 1348, 1424, 1573, 1666, 2086, 2110, 2245, 2456, 2792, 3076, 3183, 3221, 3537, 3754, 4311, 4746, 4778 | audit-docs |  |
| W6 samples | `samples/index.mdx/.zh`, `samples/hello-world.mdx/.zh`, `samples/game-loop.mdx/.zh`, `samples/save-load.mdx/.zh`, `samples/multi-world.mdx/.zh`, `samples/hot-reload.mdx/.zh`, `samples/actors.mdx/.zh`, `samples/godot.mdx/.zh`, `samples/voxel-server.mdx/.zh`, `samples/HelloWorld/README.md`, `samples/GameLoop/README.md`, `samples/SaveLoad/README.md`, `samples/MultiWorld/README.md`, `samples/HotReload/README.md`, `samples/Actors/README.md`, `samples/Godot/README.md`, `samples/VoxelServer/README.md`, `samples/README.md`, `templates/README.md` | 5, 1185, 1584, 1720, 1871, 2037, 2086, 2110, 2210, 2456, 2792, 3183, 3253, 3347, 4823 | audit-docs, verify (check-sample.sh, templates/smoke.sh) | done 2026-12-24 (branch docs-samples) |
| W7 learn and example | `index.mdx/.zh`, `what-is-ecs.mdx/.zh`, `getting-started.mdx/.zh`, `ecs-principles.mdx/.zh`, `example.mdx/.zh`, `demo.mdx/.zh`, `docs/src/components/demo` | 5, 536, 661, 677, 734, 1185, 1424, 3183, 3338, 3347, 3370, 3412, 3617, 3681, 3812, 4311, 4823 | audit-docs | done 2026-12-25 (branch docs-learn); left: the demo rebuild (`bun run demo:build`) |
| W8 help pages (after guides) | `guide/help/common-mistakes.mdx/.zh`, `guide/help/troubleshooting.mdx/.zh` | 5, 624, 3412, 3537, 3617, 4311 | audit-docs |  |
| W9 compare and facts | `comparison.mdx/.zh`, `vs-friflo.mdx/.zh`, `vs-arch.mdx/.zh`, `vs-defaultecs.mdx/.zh`, `vs-unity-entities.mdx/.zh`, `migrate-from-friflo.mdx/.zh`, `migrate-from-arch.mdx/.zh`, `migrate-from-defaultecs.mdx/.zh`, `faq.mdx/.zh`, `performance.mdx/.zh`, `why-fast.mdx/.zh`, `architecture.mdx/.zh`, `ai.mdx/.zh`, `docs/src/lib/feature-comparison.ts` | 5, 536, 640, 722, 814, 838, 903, 929, 1348, 1489, 1999, 2037, 2147, 2164, 2210, 2245, 2390, 2456, 2549, 2690, 2792, 3076, 3583, 3681, 3840, 4122 | audit-docs | performance page numbers need the CI benchmark sync first |
| W10 shared reference pages | `cheat-sheet.mdx/.zh`, `glossary.mdx/.zh`, `api.mdx/.zh` | 5, 586, 624, 647, 669, 677, 684, 700, 722, 750, 795, 929, 1185, 1247, 1424, 1534, 1549, 1696, 1720, 1732, 1834, 1871, 2086, 2110, 2210, 2456, 2549, 2792, 3183, 3221, 3253, 3490, 3730, 3840, 4332, 4402, 4472, 4560, 4655, 4753, 4802 | audit-docs, audit-naming | glossary with tools/docs/ApiDocs/zh/README.md; api with a tools/docs/ApiDocs run and docs/content/reference |
| W11 history pages | `changelog.mdx/.zh`, `migration.mdx/.zh` | 5, 536, 613, 624, 640, 647, 661, 669, 677, 684, 693, 700, 708, 716, 734, 750, 903, 929, 1185, 1247, 1348, 1424, 1534, 1560, 1573, 1666, 1696, 1732, 1834, 1871, 1999, 2037, 2086, 2110, 2164, 2345, 2390, 2456, 2792, 3076, 3183, 3221, 3253, 3412, 3537, 3583, 3617, 3681, 3730, 3754, 3774, 3812, 3840, 3989, 4048, 4088, 4103, 4122, 4146, 4160, 4183, 4201, 4219, 4235, 4332, 4472, 4655, 4753, 4778, 4802, 4823 | audit-docs |  |
| W12 records | `decisions.mdx/.zh`, `roadmap.mdx/.zh` | 5, 586, 613, 624, 669, 677, 708, 722, 734, 781, 1573, 1645, 1732, 1834, 2079, 2086, 2110, 2792, 3165, 3370, 3490, 3583, 3681, 4332, 4402, 4472, 4560, 4655, 4753, 4802 | audit-docs | update ledger "due" -> D numbers in docs/plans/owner-decisions.md; decisions.mdx line 142 (unused numbers) |
| W13 landing, index, skill | `features.mdx/.zh`, `README.md`, `docs/content/README.md`, `skills/easyecs/SKILL.md`, `docs/app/routes/home.tsx` | 5, 536, 573, 595, 603, 624, 640, 661, 669, 677, 700, 716, 734, 750, 814, 838, 903, 929, 1185, 1247, 1348, 1424, 1534, 1666, 1720, 1732, 1834, 1999, 2079, 2110, 2210, 2345, 2456, 2792, 3183, 3253, 3583, 3681, 3730, 3792, 4332, 4402, 4472, 4655, 4823 | audit-docs | last: they summarise everything; docs/scripts/search-expectations.json and the lint-seo cap, then verify |

Not in a package: `samples/Interop` (code, backlog N6). Code comments and tools the to-dos also name (BattleServer.cs comments, `tools/docs/ApiDocs/zh/*.xml`, XML doc examples, AGENTS.md lines) go with the package whose pages they serve, or with backlog 2f.
