# Backlog: what is left before 4.8 (internal, not published)

The single list of open work, kept in the repository so a new session finds it (AGENTS.md, "Plans that span sessions
are committed"). Update it when an item starts, merges or is dropped. Designs live next to it (`inner-loops.md`,
`generated-text.md`, `native-columns.md`, `voxel-rewrite.md`, `finish-scan.md`); docs to-dos collected while code
still changes live in `docs-todos.md`; the owner's hardware runs in `owner-m4.md`. Every decision of the owner, with
where it is applied and its record, is in `owner-decisions.md` (the ledger): read it before asking the owner again.

Rewritten on 2026-11-07 from the audit sweep of f9faa23 (reports: plans, core, generator, analyzer, code, naming,
perf, docs; kept in the session scratchpad, cited below as `core.md §1`, `perf.md P1`, ...). Every open item of the
eight reports appears once below; the history of finished items is in git (this file before 2026-11-07) and their
records in `docs-todos.md`.

## Owner actions (dashboard and repository settings; agents cannot do these)

- [x] Cloudflare Pages: `docs/plans/*` and `docs/owner-review.md` excluded from the build watch paths (done by the
      owner, 2026-11-07).
- [x] The finished remote branches deleted (the owner, 2027-01-02): `master`, `release/3.x` and the development branch are left.
- [x] The hardware runs of `owner-m4.md` (the owner, 2027-01-02).
- [x] The first release with EasyEcs.Native: 4.8.0, 2027-01-02 (the owner). NuGet, crates.io, npm and Go installed from the
      registries and tested (template, its tests, the smoke world from C, Rust, Node and Go). npm's Trusted Publisher is looked at
      again before the next release (the verify skill's "Releases").

## Order (set by the owner)

Every code change before any docs (2026-10-26: "先把代码全改完"); every open item done, nothing left over; each item
runs through the skill that owns its work, and its agent's prompt names it:

| Item | Skills |
|---|---|
| any change before it merges | `feature` (definition of done), `audit-naming` on every new name |
| vector loops, generated forms, generated text | `feature`, `audit-vector-loops`, `audit-generator`; `audit-analyzer` for a rule or code fix |
| analyzer rules, code fixes | `audit-analyzer` |
| core fixes and performance | `audit-core`, `audit-perf` (two rounds, 0 B, nothing slower) |
| tools, CI, tests, samples, exemplar pass, directory move | `audit-code` |
| merging an agent's branch | `audit` (triage and merge checks) |
| docs pass | `audit-docs` |
| bench sync, master | `verify` |

At most 3 code agents at once; benchmarks serialize on `/tmp/bench.lock`. Lanes below are cut by the files they
touch, so three can run side by side; within a lane, top-down. A lane marked "after X" starts when X has merged.
Every SIMD path covers ARM64 (`audit-vector-loops`, "Every vector form runs on ARM64 too").

## Running (worktrees under `.claude/worktrees/`; merge with the `audit` triage checks)

- [x] **Docs framework refresh** (master, L91–L92): migrated MDX and Mermaid, cached compiled pages, parallelized indexing and shared sidebar data. Measured cold and repeat builds. Set Node and Bun for both Pages environments.
- [x] **Public copy** (master, L86–L90): pushed through 326d072a. GitHub's live social preview matches `.github/social-preview.png`. Registry copy ships with the next release.
- [x] **`feat-lane4-rest`** merged 2026-11-09 (691ae22): the inlining fix (`MaskedRuns` out of line), G5, G7, G8, G15,
      G17, G18, G11 9c measured; G7's NaN sign is the JIT's choice (evidence in the test's comment).
- [x] **`feat-lane-kernel`** merged: D 0a2c9810, E 8876122e, F 309c9e81, the size rule 6034016d. The shapes F left
      (select under one comparison, Min/Max against constants, 8-byte lanes, reductions such as Tally, the masked walk's
      passing-bits constant) are `feat-lane-shapes` below. (owner, L29; `designs/lane-kernel.md`), three packages, merged in order D -> E -> F:
      **D** (`feat-lane-kernel` eebe0b46: flat jobs through `LaneKernel`, one NoInlining walk per run). Final A/B
      2026-11-16 (scratchpad kernelD2/cmp2/D.txt; head2 started under load 13.5): 56 level, 3 faster (Pow -10 %,
      FragmentsMove2 1,000 -6 %, EditMethodBodyIde -23 %), 4 slower: FragmentsIntegrateScalar 100k +10.6 %, VectorForms
      MarkNarrow +9.7 %, MaskedParallel +9.7 %, MaybeNarrow +5 %; LaneKernelBenchmark has no base side. Those rows are
      re-run in three interleaved rounds (scratchpad rerunDF/D.txt): all four level (every round within the base's own
      spread), all 0 B. **Merged 2026-11-17 (0a2c9810), gated.**
      **E** (`feat-sse-path` e184943d, rebased onto main 06c8f7a9 without D's Lane128 hunk): every slower SSE row has its
      cause (lane-kernel.md package E): the blend's XMM0 mask made a store/reload chain where one select sits in a loop
      (the wins), while xor-and-xor pushed loops of several selects past the JIT's constant hoisting (Gate) or lengthened
      nested chains (Grade, Clamp, Step's masked loop). The select form is now written only for loops with one select;
      Count, Energy, Move4, Survey and WorldSimulation differ by layout only. **Merged 2026-11-17 (8876122e)**, gated; the A/B is in
      the entry below. Open risk: MaybeParallel keeps the xor form.
      **F** (`feat-lane-walk` 99293792, on D; owner L36: the loop lives in each job's generated Walk): HolesHaul's cause
      was D's call per masked word (now inlined into `MaskedRuns`); Tally's was the JIT blending the conditional sum
      (`ILane.AddWhereEqual`). A/B 2026-11-16 (kernelF2/cmp): default 55 level, 3 faster, 5 slower (StepKernel 100k
      +21 % noisy, TallyTyped 1,000 +20 %, StepWalk 37 +14 %, HolesHaulGenerated 100k +7.8 %, BattleServer Tick +4.3 %);
      SSE 49 level, 8 faster, 3 slower (StepWalk 100k +15 %, HaulGenerated 1,000 +13 %, HolesHaulGenerated 1,000 +4 %).
      TallyTyped / TallyGenerated at 100k did not move (1.10-1.23 base, 1.21-1.29 head): the reduction is not level yet.
      Re-run, three interleaved rounds (rerunDF/F_default.txt, F_sse.txt): every row level except **HaulGenerated
      SSE4.1 1,000, slower in all three (+10.5 / +5.9 / +12.1 %, base spread 1.8 %)**; HolesHaulGenerated AVX-512 100k
      +3.2 / +2.1 / +3.2 % sits inside its spread (4.4 %) but leans the same way. Tally's ratio still 1.15-1.18 at 100k.
      **Haul's cause** (2026-11-17, lane-kernel.md "Constants"): the walk's constant was CSE'd into a register in the
      emitted loop but left in memory in the walk (`mulps xmm, [RWD16]`, a fourth load a vector under SSE4.1); fixed by
      declaring each constant of a step before the walk's loop (`__kN`, Generator 8f2ec2d3). A/B, three rounds
      (`$S/haulF/ab.txt`): every row level at 0 B under both settings, HaulGenerated SSE 1,000 +5.2 / +1.9 / +4.7 %
      (was +10.5 / +5.9 / +12.1), IntegrateGenerated SSE 7-27 % faster. The rest is the call per run with a 28-byte job
      passed in memory; inlining the walk into the runner recovers it (130.8 ns against the emitted 131) but exhausts
      the stress world's inlining budget, so it needs a size rule: next form. Gate green (net10.0 / net11.0 full
      suite, the vector classes under the width settings, inlining.sh). Not merged. Left for F: select under one comparison, Min/Max against
      constants, 8-byte lanes, reductions, the masked walk's passing-bits constant.
      **The size rule** (2026-11-17, branch `feat-lane-walk-inline` on bff64f4c; lane-kernel.md "The call per run"):
      `LaneKernel.RunInlined` / `RunFlatInlined` inline a whole run's walk of at most 16 lane operations over at most 6
      components (`SystemGenerator.InlinesWalk`); larger walks keep the call. Edge from a sweep of 1-9 components at
      Tier1 / FullOpts and three widths (`$S/walkI/out/g1-*.sum`): the runner's three call sites x three widths reach
      the JIT's 512 locals, first lane call at 21 operations for 5-6 components, 17 for 7-9 (whose scalar tail leaves
      from 9); under the rule every Tier1 runner holds base's calls less the walk's (`g2-*.sum`); FullOpts leaves one
      site's scalar tail a call (profitability falls with the root's locals). A/B three rounds (`$S/walkI/ab/ab.txt`):
      SSE 58 level, HaulGenerated 1,000 -2.7 / -4.1 / -1.6 % (131 ns, the emitted loop's); default 60 level, BattleServer
      +4.1-4.8 % rerun alone in six rounds level (-4.1 / +8.7 / -4.3 / -1.9 / +3.1 / +27.8 %, spread 23 %; only
      Move's runner changed, its walk calls gone). inlining.sh now reports lane operations left as calls. Not merged.
- [x] **`fix-no-simd-structural`** merged 2026-11-16 (41c6aa3b): a lambda calling a generated writer (`e.SetDaze`) was
      marked free of structural changes, so its row-by-row job (no SIMD) froze the gate; `Symbols.UnboundEntityWriter`
      reads such calls by name.
- [x] **`fix-no-simd-lambda-end`** closed 2026-11-17, no code change: already fixed by fix-no-simd-structural
      (41c6aa3b). Every failing log (hwcheck, kernelD2, kernelE2, kernelF2) ran on 06c8f7a9 or a package branch forked
      from it, before that merge: the throw was its frozen-gate `InvalidOperationException` (the `Rows` job carrying
      `INoStructuralChanges`), so the pass stopped at the first change and ended short of the method; the schedule
      failure was the test's old expectation, before the fix made it expect "; rows on this hardware". At 0a2c9810 the
      lambda's `LambdaJob0Rows` has no `INoStructuralChanges`, and under `DOTNET_EnableHWIntrinsic=0` the vector-loop
      classes (EntityRandomTests added) pass on net10.0 and net11.0 (1472 + 18 skipped each), the full suite on both
      (4484 + 1 skipped). Gate: scratchpad `nosimd-end/gate.sh`. A package branch forked before 41c6aa3b still fails
      these three until it merges the work branch.
- [x] **`fix-view-alloc-under-load`** (branch `fix-view-alloc-under-load`): `ViewTests.APassThroughAViewAllocatesNothing`
      allocated 98,352 B in its 10 updates in feat-ground-layer's gate (scratchpad gate.log, layer-test.log: 4 of 4
      runs, both runtimes). Not load and not the parallel pass (the test's world is serial): those runs were the Debug
      build (`dotnet test`'s default; CI tests Release), and the bytes are the runtime's cast cache. Cause, proven: the
      runtime drops its cast cache whenever a collectible assembly's loader allocator is collected
      (`loaderallocator.cpp`, `CastCache::FlushCurrentCache`), and the next cast that misses, on any thread,
      allocates the table again at its old size, `int[(size + 1) * 6]` (`castcache.cpp`): 98,352 B at 4,096 entries,
      49,200 B at 2,048. The generator / analyzer tests leave collectible assemblies, which `Allocations`' settling
      collection collects; in a Debug build `ForEach`'s `typeof(INoStructuralChanges).IsAssignableFrom(typeof(TJob))`
      (a JIT-time constant once optimized) is a real cast, so the first update in the window paid another test's
      unload. Evidence: the full Debug suite reproduced it every run with the old form (Int32[] of 49,200 B in the GC's
      allocation tick; a probe inside `World.Run` put all of it in Poisoning's `ForEach`), only with the Roslyn tests
      and an EasyEcs class before it (bisected); a RunAndCollect assembly collected before a cast gives exactly 98,352 B
      in Release too; nothing of it in Release runs or under `yes` / niced load (9 full suites, 0 B). Fix (tests only;
      optimized Core does not cast there): `Allocations.Settle` ends with a cast through the cache
      (`Allocations.RebuildCastCache`), so the table is rebuilt before the window; regression test
      `AllocationTests.AMeasurementDoesNotPayTheCastCacheAnUnloadedAssemblyDropped` (98,352 B without the cast, 0 with
      it, both runtimes); the old form of the view test passes in the full Debug suite with it; tests/AGENTS.md
      records the rule. The Steady form passed only because a cast before the window (the warm-up's, a finalizer's)
      happened to rebuild the table first.
- [x] **`research-voxel-pairs`** (branch research-voxel-pairs): causes in voxel-rewrite.md section 11. Core fixed (a
      copied buffer list gets the room of an append; the pair margin is not grown by a lone jump; the sweep runs along
      the widest axis; a neighbor list is sized once), A/B level at 0 B (PairsBenchmark Both / Parallel, PairListsBenchmark,
      PairGroups, PairHalves, BufferSharing / Snapshot), the old sample's tick level. Step 4 not kept: the form searches
      every zombie every tick (99.4 % keep their target) and the item pairs pay for the churned item table.
- [x] **`research-pair-churn`** closed 2026-11-19 (branch `research-pair-churn`, not merged; commits: Benchmarks
      PairChurnBenchmark, Core grid draw, Core early sort, Tests). Two causes, both fixed in core, pairs bit for bit.
      (1) Rows out of place: rows that join wait past `SortedRows`, a row moved into a removed one's place widens its
      cluster's box across the map, so until the cadence's sort (every 10 updates) the pairs grew 10-90x (PairChurn
      base: 5.7 ms a tick at 0.1 % of 10,000 rows, 84 ms at 10 %, 249 ms at 0.1 % of 100,000, 2.0 s at 1 %). Fix: each
      pair pass counts the row pairs its list pays past the least since its tables' sort, per row out of place; an update
      sorts a table early once what was paid plus what the next update's passes would pay reaches the sort's cost
      (`RowOrder.SortCost` = 100 row pairs a row, ski rental; `RowOrder.Disturbed`). Rows that only move never ask.
      Screened 30 / 100 / 300 / 1,000 and a sort every update (dev): 100 best or level everywhere; at 100,000 rows with
      0.1 % churn a sort every update is the cheapest rule measured (c100 23.7 ms, every 24.9, c300 31.2, c1000 36.4):
      the "100,000-row sort every tick" costs 5 ms where the spread clusters cost 225, so it is right there, and the
      model stops it wherever it does not pay. Dropped (dev, still with the sweep): the probe (one cluster in 32 disturbed: 123 ms at 100k / 0.1 %
      against 98 for the first cost model, 84 for a sort every update); feedback only after the pass (the first cost model:
      a sort every other tick at high churn, 24.6 ms at 10k / 10 % against 3.4 for a sort every update); sorting only the disturbed rows into
      the holes (any permutation within the holes moves a row n/sqrt(k) places of the order on average: the clusters
      stay wide) and an order-keeping repair (moves O(n) rows as a sort does). (2) The draw: churn redraws a list every
      pass, and the sweep along one axis met every box of its strip across the map, O(boxes^1.5): 27.8 ms a draw at
      100,000 rows (a phase probe outside BenchmarkDotNet, for attribution only: 0.70 ms of a static 10,000-row crowd's
      1.42 ms pass, 3.1 of 3.9 ms churned and sorted every tick). Fix: a grid over the two axes the boxes
      spread the most along (cells about a box wide; boxes wider than four cells walk the other side's grid; one-axis
      boxes keep the sweep), the lists by two counting sorts (the per-cluster sort was 6 ms of a draw): draw 12 ms at
      100k (grid 9, lists 3), 0.24 ms for the static 10k crowd (the same probe). Wide threshold 1 / 2 / 3 / 4 cells: 160 / 14 / 9 / 9 ms.
      A/B (default job, two rounds, base a9c6e9e9 + the benchmark, grid 2fe1476a, head): head / base per round: PairChurn (ms a tick, base -> head, round 1 / 2)
      Generated 10k 0.1 % 5.72 / 5.64 -> 2.08 / 2.12, 1 % 23.6 / 22.4 -> 2.31 / 2.17, 10 % 84.1 / 81.7 -> 2.38 / 2.39,
      100k 0.1 % 249 / 256 -> 23.4 / 23.5, 1 % 2,035 / 2,072 -> 26.3 / 23.8; Both 10k 7.19 / 7.40 -> 4.19 / 4.06,
      22 -> 3.9, 77-79 -> 3.7-3.8, 100k 243 / 242 -> 43.6 / 41.1, 1,796 / 1,804 -> 41.8 / 40.6 (the grid alone: 0.42-0.71
      of base); PairLists 0.52-0.98 of base in both rounds (100k Crowd Auto 0.61 / 0.62, Sparse Auto 0.52 / 0.54); PairHalves,
      PairsBenchmark Generated* / PairGroups (static passes: no draw after the first), RowOrder (the sort, unchanged) and
      VoxelServer TickBenchmark (no ordered table) level: no row above max(3 %, base spread) in both rounds; the rows above
      3 % in both (PairHalves Full 10k Sparse 4t 1.147 / 1.145, Pairs GeneratedParallelResult 1k Crowd 1.124 / 1.138,
      GeneratedRows 10k Sparse, Generated 100k Sparse, RowOrder Sorted 100k Narrow 1.093 / 1.068) were run again in two
      more interleaved rounds: none was above in all four (1.088 / 0.759, 1.103 / 0.973, 1.014 / 0.973, 1.007 / 1.031,
      1.009 / 1.015), level with the control CoreClusters (unchanged code: 0.85-1.05). Their code differs from base by an
      O(1) count per pass (static passes draw once). 0 B everywhere but one run of seven of PairHalves Full 100k Sparse 1
      thread on head (8 B a 20-tick op, rounds 1-3 and the other trees 0); base showed the same kind once (TickBenchmark
      2,000 players, round 2: 624 B on unchanged code), as `research-tile-bdn-1b` describes; the unit tests' Steady
      checks of the parallel and churned passes are 0 B.
      Open: the 354 of 12,500 boxes wider than four cells at 100,000 rows (Morton jumps: a cluster across a quadrant
      boundary) carry most of the grid's 9 ms and of their pairs (`research-pair-wide-clusters`); VoxelServer's sample
      has no pair method (step 4 not kept), so its Pickup / merge as pairs is for `research-pair-filtered-rows`'s re-try.
- [x] **`research-pair-wide-clusters`** closed 2026-12-17 (branch `research-pair-wide-clusters`, not merged; commits:
      Core RowKeys.Hilbert, Generator Hilbert key, Tests x2, Core KeyCell, Generator docs, Core phase runs, Tests, Plans).
      Cause: the Morton key. Consecutive keys jump at every quadrant boundary, so after a sort 277 of 12,500 clusters
      of a 100,000-row crowd span more than four grid cells (up to the map), and its many short jumps (under four
      cells) leave the other clusters L-shaped: those cost more pairs than the wide ones. A model of the cluster pairs
      (Python, the crowd's positions, 355 wide boxes as the backlog counted; 100,000 rows, crowd / sparse): Morton
      343.6k / 148.3k; Morton with each wide cluster as two boxes for the draw 314.5k / 128.9k; Morton with clusters
      cut where the key jumps (variable clusters) 310.9k / 128.7k; a Hilbert key 251.1k / 87.9k; Hilbert by half the
      cutoff 226.0k / 87.6k; halves or cuts on top of Hilbert under 0.5 % (owner-review.md). Fix: a pair method over
      two axes orders by the Hilbert key (`RowKeys.Hilbert`: the curve's index by a prefix scan over the bits, 32 bits
      a side, checked against the walk of the levels), quantized by half the cutoff (`PairState.KeyCell`: several rows
      of a crowd share a cutoff-sized cell, in no order inside it); one or three axes keep Morton
      (`research-pair-hilbert-3d`). In the core (probe of the lists' row-pair candidates, 100,000 rows): crowd 21.96M
      -> 14.49M, sparse 9.52M -> 5.58M, wide boxes 277 -> 13 (where the curve leaves the map). Found on the way: the
      parallel pass writing both sides on 4 threads ran a sparse crowd of 100,000 rows at its serial time with the
      Hilbert order (1.30-1.79x of base in five rounds): the runner's choice of helpers is timed per work, and one
      work held every color's phase (Hilbert colors the chunks in 6 phases of 106 to 6 chunks where Morton took 24):
      its probe alone on the small phase beat the helpers' average on the large ones (probe: alone 23k ticks
      against 65k with helpers, alone chosen). Fix: each phase index its own work (`PairHalves.Runs`). A/B (default
      job, base e27719f1, head 018a639d, two interleaved rounds, head / base): PairsBenchmark Generated 0.54-0.77,
      GeneratedParallel 0.66-0.79, GeneratedBoth / Rows / ParallelResult level (0.84-1.25, none above max(3 %, base
      spread) in both rounds); PairChurn Generated 0.69-0.84, Both 0.74-0.93; PairLists Generated 0.59-0.81,
      GeneratedRows 0.65-0.96; PairHalves Full 0.58-0.72, Parallel 0.75-1.11, Serial 0.84-1.10; PairGroups 0.61-0.72;
      PairFilter 0.76-0.96 at 30 and 1,000 per mille, level at 3 (1.22 / 0.98 at 4,000 hunters, 1.01 / 0.89 at
      40,000). Two rows above max(3 %, base spread) in both rounds: CoreClusters 100k Crowd 1.15 / 1.09 (the control,
      code unchanged) and PairHalves Parallel 100k Crowd 1 thread 1.11 / 1.03 (no helpers there; 1.02 / 0.99 / 1.10 /
      0.87 / 1.06 in the five earlier rounds of the same key): the rounds' drift, as the control shows. 0 B everywhere
      (one launch of seven of PairLists GeneratedRows 100k Sparse Auto: 672 B over 20 ops, the runtime's pool trims after BDN's
      forced collection, `research-tile-bdn-1b`; 0 B in every other run). Earlier rounds of the cell: Hilbert by the cutoff 0.62-0.77 where by half 0.64-0.72
      on Generated, half ahead on crowd and churn, level on sparse.
- [x] **`research-pair-hilbert-3d`** closed 2026-12-18 (branch `research-pair-hilbert-3d`, not merged; commits:
      Benchmarks Pairs3DBenchmark 3911c63c, Core 3D Hilbert key fbd542fd, Generator dd05f8a5, Tests 3053d1a9, Core three
      levels a step 60363f6d, Plans). Cause: a pair method over three axes kept the Morton key, whose jumps (at every
      octant boundary) leave clusters spanning up to the map and many more L-shaped. A model of the core's clusters
      (C#, scratch: rows in key order, clusters of 8, boxes widened by the margin 0.1, cluster pairs within the
      cutoff; a uniform cube, 24 / 2 neighbors, cells of half the cutoff): row-pair candidates 100,000 crowd 64.96M ->
      38.99M (0.60), sparse 32.50M -> 17.11M (0.53); 10,000 crowd 5.59M -> 3.44M, sparse 2.70M -> 1.55M; clusters
      wider than four cutoffs 153 -> 29 (crowd), 2,368 -> 1,027 (sparse). Fix: `RowKeys.Hilbert(point, axes, cell)`
      (2 or 3 axes; the generator writes it for two or three, one axis keeps the coordinate). Three axes: Skilling's
      curve has 24 orientations; each level's octant (the axes' Morton bits) read in the orientation the levels above
      left gives three index bits and the orientation below, a table of 24 x 8 found from Skilling's transform (an
      orientation is the order it walks a cell's octants) and widened to three levels a step (`Hilbert3.Steps`, 24 x
      512 ushorts, 24 KB built once: seven loads a key, no branch). Equal to Skilling's AxestoTranspose (every cell of a
      16^3 corner and 10,000 random ones), an aligned block in key order steps cell to cell. Key cost (scratch
      BenchmarkDotNet, 100,000 keys of a 120^3 box): Morton 4.7 ns, one level a step 30.3, two 15.8, three 11.3 ns.
      A/B (default job, base 3911c63c = 49af6c4c + the benchmark, head 3053d1a9 (two levels a step), two interleaved
      rounds, head / base): Pairs3DBenchmark (20 ticks an op: a step, an update whose cadence sorts every 10, the pass)
      Generated 10k crowd 0.657 / 0.705, sparse 0.631 / 0.629, 100k crowd 0.764 / 0.718, sparse 0.698 / 0.660;
      GeneratedRows 0.742 / 0.780, 0.661 / 0.646, 0.792 / 0.755, 0.649 / 0.652; GeneratedBoth 0.740 / 0.790, 0.761 /
      0.703, 0.840 / 0.786, 0.743 / 0.691; Keys (a sort of a sorted table: the keys and the check alone) 1.687 / 1.607,
      1.628 / 1.604, 1.557 / 1.643, 1.545 / 1.693 (the key's cost, paid once a sort: 100k 2.45-2.62 -> 4.02-4.08 ms).
      Three levels a step against two (head3 / head, two rounds): Keys 0.821 / 0.872, 0.819 / 0.827, 0.874 / 0.876,
      0.861 / 0.868 (100k 3.33 ms: 1.27-1.36x Morton's), every pass row level (none above max(3 %, base spread) in
      both rounds; the widest Generated 10k crowd 1.003 / 1.083, GeneratedRows 100k crowd 1.067 / 0.975). Neighbor:
      PairChurnBenchmark (two axes through the new `Hilbert(point, 2, cell)`, sorts every update or 10), level: no row
      above max(3 %, base spread) in both rounds (Both 10k 0.1 % 0.959 / 1.109, Generated 10k 10 % 0.950 / 1.081,
      Generated 100k 1 % 1.002 / 1.030). 0 B everywhere. Tests: unit tests on net10.0 and net11.0 (6,124 / 6,123
      passed), Release build 0 warnings.
      VoxelServer's zombie search: not a candidate here. It is no pair method (step 4 not kept three times,
      `voxel-rewrite.md` section 11), and what held it back is not the key: the pass's own work per pass whatever the
      seekers (the players' boxes left and kept again on 86 % of the passes, their grid placed and the list drawn
      again), Pickup / merge under churn, and the search's slices. As a pair method its test would be three axes
      (`Position` is a Vector3, Pick's `LengthSquared`), but the map is a strip 32 blocks high against a cutoff of 35
      (cells of 17.5: two layers of Y), so its key orders two axes in effect; the Hilbert key now covers it either way.
      Not rewritten. Open: none.
- [x] **`research-pair-filtered-rows`** closed 2026-11-21 (branch `research-pair-filtered-rows`, not merged; commits:
      Benchmarks PairFilterBenchmark, Core partial lists, Tests, Core draw costs, Plans). Cause (a probe of the pass,
      outside BenchmarkDotNet, attribution only): every pass drew its lists for every cluster, because a cluster gaining
      a passing row raises its reach from 0, which keeps the table's boxes again (`Reaches` -> `Keep`): the draw was
      0.21 of a 0.39 ms pass at 4,000 hunters with 12 seeking (12 of 500 clusters), 2.0 of 2.4 ms at 40,000. Fix: while
      fewer than one cluster in four (`PairState.PartialShare`) holds a passing row, a list is drawn for those clusters
      only (`PairList.Partial` / `Covered`; the job skips the others), drawn again when a cluster outside them gains
      one (`Covers`); the clusters holding a passing row are found only for a draw or that check (`Active`); the
      estimate of the lists' entries samples the clusters drawn, and between samples counts only the candidates (it
      still tested the first cluster, `w % int.MaxValue == 0`, for nothing); a partial list does not feed the early
      sort (its pairs follow the filter, not the rows out of place); a wide box of the other table tests a partial
      list's few boxes, not every cluster. Pairs bit for bit (NeighborTests: serial and parallel against every pair on
      a map and a strip while seekers change, rows jump and come and go; SymmetricPairTests: the half walk of the rows
      passing; 0 B). A/B (default job, base d8d58fe9 = ba6c38a1 + the benchmark, head, rounds interleaved): PairFilter
      (us a tick, two rounds) (4,000, 3 per mille) 247 / 235 -> 73 / 69 (0.30), (4,000, 30) 334 / 334 -> 244 / 228,
      (4,000, every hunter) 2,727 / 2,760 -> 2,651 / 2,613, (40,000, 3) 2,711 / 2,803 -> 751 / 827 (0.28-0.30);
      PairChurn 0.89-1.02 of base (the estimate between samples: a churned list is estimated at every draw); PairLists
      0.91-1.08, PairHalves, PairsBenchmark / PairGroups, RowOrder (unchanged code: the control) and VoxelServer
      TickBenchmark (the sample runs no pair method: off the path) with no row above max(3 %, base spread) in both
      rounds but three: PairHalves Parallel 100k Sparse 1 thread 1.091 / 1.113, RowOrder Churn1 10k Narrow 1.043 /
      1.135 (unchanged code) and TickBenchmark 50 players 1.071 / 1.142 (off the path); in two more rounds 0.983 /
      0.915, 0.906 / 1.015 and 0.943 / 0.965, and PairHalves Parallel in rounds 11 / 12 0.930 / 1.026 (none above in
      all four). The final commit's full-list fallback for wide boxes (a half list's loop ending at the box's own
      cluster, as base) runs in none of these benchmarks (a probe of PairHalves' 100k Sparse pass: 0 fallbacks in 40
      draws); its PairHalves Parallel rows in rounds 11 / 12 went as head's (10k Crowd 4 threads 1.150 / 1.090, head
      1.126 / 1.050 in the same rounds and 0.916 / 0.879 in rounds 9 / 10: base's own spread there 0.20). 0 B everywhere but one run of TickBenchmark
      2,000 players (624 B, head round 7; the `research-tile-bdn-1b` kind, on a sample that runs no pair code).
      VoxelServer step 4 tried again on the fix: not kept (voxel-rewrite.md section 11: TickBenchmark 2,000 players
      1.59-2.01 for the whole step, 1.12 / 1.19 for the zombie search alone; the pass's own cost, O(both tables) per
      pass and per draw, against Pick's 0.12 ms; Pickup on a table whose count changes every tick). Seen on the way: the
      sample's steady-state check at 2,000 players failed twice of nine runs (49,488 B in WaterFlowSystem's replay, the
      core tree and the step 4 tree; base, core and head 0 B in six runs after), on code no pair method touches.
      Open: `research-pair-draw-few` (below); the steady-state flake at 2,000 players (`research-water-steady-2000`).
- [x] **`research-pair-draw-few`** closed 2026-12-16 (branch `research-pair-draw-few`, not merged; commits: Core few
      clusters 43d31a70, Tests d62e57db, Core wide boxes and estimate 29f03cf3, Docs file maps 866c3460, Core lone
      jumps 062c2987 reverted by f74d2e36, Tests 428c91d8 / 9f97a7e8, Plans). Kept, pairs bit for bit:
      (1) a pass over a filter passing few rows (fewer clusters holding one than one in four) of a table unchanged
      since its keep checks only those clusters' boxes and reads only their rows' cutoffs (`PairState.Few`; the
      generated cutoffs start at the run's first cluster), keeping a cluster that left its box or whose reach grew
      again alone (`Clusters.KeepOne`, logged in `Rekeys`); not for a table that is also a neighbors' table of the pass.
      (2) Such a list is drawn through the other table's grid kept while its boxes are (`NeighborGrid`, `GridOf`), and
      gains the clusters it lacks without a draw (`Extend`, `AddRanges`: the new seekers' clusters and those kept again
      alone); a list's ranges are a (start, end) per cluster, so clusters append in any order. (3) A cluster added tests
      the other table's wide boxes by their sides kept side by side (68 of 2,500 at 40,000 hunters had cost each added
      cluster a read of both tables' boxes). (4) A list extended since its draw keeps the ranges in Auto without the
      estimate of its lists (O(the clusters it covers) every pass, 41 of 354 us a tick at 40,000 hunters; no list was
      ever built there). Causes found with a probe of the pass (outside BenchmarkDotNet, attribution only):
      PairFilter (40,000, 3 per mille) pair pass 574 -> 325 us a tick: own table 25 (was the whole table's boxes and
      cutoffs), the quarries' refresh 35 (O(their rows), every pass), list 163 (draws 52 on 24 % of the passes, the
      quarries' boxes kept again by their motion and the sort, the grid placed again 14; extensions 110: 116 clusters
      added a tick at about 1 us each, 37 cells and 26 boxes met), listed 12, the job 86 (the candidates).
      A/B (default job, base 00d24850, head = 866c3460's code, rounds interleaved, order reversed in round 2):
      PairFilter (us a tick, round 1 / 2) (4,000, 3) 85.8 / 73.0 -> 55.7 / 53.4 (0.65 / 0.73), (4,000, 30) 281 / 270 ->
      264 / 243 (0.94 / 0.90), (4,000, every hunter) 3,103 / 3,027 -> 3,130 / 2,763 (1.01 / 0.91), (40,000, 3) 961 / 879
      -> 623 / 603 (0.65 / 0.69); PairChurn 0.89-1.06, PairLists 0.88-1.15, PairsBenchmark Generated* / CoreClusters
      (unchanged code: the control) / PairGroups 0.85-1.32: no row above max(3 %, base's spread) in both rounds;
      PairHalves: Full 100k Crowd 4 threads above in rounds 1 / 2 (1.095 / 1.258, base spread 0.09 then), run in two
      more interleaved rounds: 0.705 / 0.950 (none of its 24 rows above max(3 %, base spread) in all four; its code
      differs from base by the list's layout and an O(1) check per pass). 0 B everywhere.
      Dropped after measuring: keeping a lone jump's boxes one by one on any table (062c2987: the other table's grid
      stays placed, a list adds what a moved box meets): VoxelServer's zombie search 0.1231 ms a tick against
      0.1226-0.1234 without it (the list draws it saved, about 18 us a tick, went into extensions testing the moved
      boxes), and PairFilter, where it never fires (0.01 a tick), 1.03-1.05 of the tree without it in both rounds.
      VoxelServer step 4 (the zombie search of voxel-rewrite.md section 11 on this core): not worth trying again yet.
      `ZombieTargetSystem` (MeasureSystems, 2,000 players, 3,600 ticks, two runs): Pick 0.095 / 0.085 ms, the search on
      base 0.160 / 0.158, on head 0.123 / 0.123 (outputs equal to base's: bit for bit on the sample); TickBenchmark
      (2,000 players, six rounds, its spread 0.4-0.5 on this VM) head / base core of the search 0.93-1.15, head / the
      old sample 0.82-1.09. What is left of the search's pass (probe, whole run): the players' boxes refreshed 23 us
      (O(their rows) every pass), and kept again on 86 % of the passes (the bots walk out of a box at almost every
      pass), so the grid is placed and the list drawn again (32 us), the job 27, the zombies' few 10; Lose / Found 25.
      What would change the verdict: a neighbors' table whose boxes hold across passes (a margin per table, or a
      refresh of only the boxes near the covered clusters), a pair method sliced as Pick was (a share of the seekers
      a tick), and Pickup / merge's churned item table (`research-pair-wide-clusters`).
- [x] **`research-water-steady-2000`** closed 2026-12-16 (branch `research-alloc-cause`, not merged; commits: Samples
      0b93174d, Tests 1651eea6, Plans). Cause: the check's own snapshot. `Steady.Check` captures the world, and the
      snapshot keeps the buffers' lists as they were while the rows written since take copies (a Jacobi chunk whose
      water list the snapshot shares gives its buffer the list it stepped into and takes a new second buffer): up to
      as many lists as the world held, past the server's `ReserveBuffers` (2 per chunk). Past its reserve a pool is not
      exact: each thread keeps up to 64 lists of its own (`BufferStore<T>`: a refill or spill 32 at a time), so whether
      the helper stepping a chunk finds a list depends on how the threads spread them, which no rehearsal settles. The
      failing figures are lists of a chunk's water: 8,248 B a list (a `BufferStore<Fluid>` of 32 B and `Fluid[8192]`
      of 8,216 B, taken new by `TileSteps.Enter`'s `Rent`), 16,496 = 2 and 49,488 = 6. Evidence (a probe of
      `BufferStore<Fluid>`: lists created, free, taken new; scratch `alloccause/`): 1,972 lists made (858 x 2 reserved +
      4 threads x 64), the least free in a round 78 to 85, none taken new in 5 runs; with the reserve cut by 50 chunks,
      7 of 8 runs failed (24,744-65,984 B, each `fluidMisses` x 8,248 B, all in WaterFlowSystem on the helpers, the
      main thread 0) and every round took new lists although the rehearsals had made more. Fix (sample): the check
      reserves the buffers again after its capture, so the pools hold the server's reserve besides every list in use;
      the least free in a round became about 1,800, 0 B and no list taken new in 20 runs and in 8 runs with the reserve
      cut. Test: `ASnapshotsListsFitWhenTheBuffersAreReservedAgainAfterTheCapture` (4,096 Jacobi tiles, 1 thread: the
      pool after the capture holds fewer free lists than tiles; 4,363,200 B without the second reserve, 0 B with it,
      restored replays too). Not `_parts` (`research-parts-peak`, fixed since: its 4,088 B grew before the check; WaterFlowSystem allocated 0 B in every round of the 5 probed runs, the failing ones aside). A server
      holding a snapshot while it runs (a rollback) has the same limit: the docs to-do (docs-todos.md, "ReserveBuffers
      and a snapshot") says so on `ReserveBuffers` / `FillPool`; making `Capture` reserve its lists was weighed and not
      done (it would allocate a list per captured buffer at every capture of a reserved type, for rows that may never
      be written).
- [x] **`research-voxel-pingpong`** closed 2026-11-18 (branch `research-voxel-pingpong`, not merged): steps 5 and 6
      kept (`voxel-rewrite.md` section 12). Causes: a Jacobi pass that does not sleep took every stepped tile as changed
      (swapped and stamped all: 101,949 block updates), fixed in core (only tiles that changed are stamped); a tile
      step's state per entity index, then row sets taken in the pass at new peaks of the grid (16,496 B, then 39,672 B
      after warm-up), fixed (the peak of the tiles; a row set for every row the tables have room for). The scent's
      `[GaussSeidel]` step is level with the red-black systems in TickBenchmark; its higher time in the sample's
      `MeasureSystems` is Tier0 code early in a short run (level with tiering off).
- [x] **`research-tile-step-tiering`** closed 2026-12-18 (branch `research-tile-step-tiering`, nothing shipped; owner-review
      "A tile step optimized at once"). Cause: not the method, and not the accessor. A short run promotes nothing until
      the runtime's call-counting delay passes (`TC_CallCountingDelayMs`, 100 ms, restarted while Tier0 code is still
      being compiled): the sample compiles about 3,560 methods at Tier0 after its world is built, its first quiet 100 ms
      end at about 1.0 s, and the promoted methods then queue on one background compiler, Tier0 -> Instrumented Tier0
      -> Tier1. Tiering events (an EventListener over the run, MethodFlags): the scent's `Step` Tier0 at tick 4,
      Instrumented Tier0 at tick 972-1,193 (1.4-1.7 s), Tier1 past tick 1,200 (within a run of 4,000 ticks, "Tier1
      with Synthesized PGO"); the water's `Flow` and Core's part of the pass (the job's Execute, TileSteps' Enter /
      NextSweep / Leave, ForEachEntityRows) the same. The accessor (`NoInlining | NoOptimization`, MinOpts) does not
      count: the target is counted at its own entry. The hand-written form's `stackalloc` kept it from OSR, so the JIT
      compiled it with full opts at once, without PGO. Probe (the sample's first 1,200 ticks, scent ms a tick, 3 runs):
      as is 0.235-0.273 over the first 300 / 0.39-0.46 over 1,200 (ticks 101-300: 0.16-0.18); `TieredCompilation=0`
      0.25-0.30 / 0.11-0.13 (101-300: 0.018: its first 100 ticks pay the optimized JIT); the step with
      `AggressiveOptimization` (the only per-method hint; the generator could only reach it by copying the user's body,
      since an accessor's attributes do not reach its target) 0.207-0.212 / 0.19-0.22 (101-300: 0.10, the rest Core's
      Tier0 code: `TC_QuickJitForLoops=0` takes those too, 0.19-0.24 / 0.11-0.14); `CallCountingDelayMs=0` (env or
      runtimeconfig `System.Runtime.TieredCompilation.CallCountingDelayMs`) 0.33-0.37 / 0.20-0.22 (Step Instrumented at
      tick ~123-145, Tier1 at ~500-600: the background compiler competes with the first ticks). Steady state, AO against
      the Tier1 PGO code: TileColdStart's four `[GaussSeidel]` methods, BenchmarkDotNet default job, two interleaved
      rounds, 32 rows: none over the rule in both rounds, but the 1-thread rows +4 to +24 % in both (ColdStart 1 / 256 /
      1 +8.4 / +12.5 %, Turn 1 / 256 / 8 +20 / +14 %, Linger 1 / 256 / 8 +14 / +6 %), 0 B; the sample's step after
      3,000 ticks 0.037-0.045 ms against 0.031-0.039. Verdict: no generator change gets the method optimized sooner and
      keeps its PGO (Tier1 needs the instrumented runs first, and when they start is the process's setting); AO buys
      the first seconds at the steady state's cost and leaves half of the early cost in Core. Docs to-do: measuring
      systems in a short run.
- [x] **`research-tile-bdn-1b`** closed 2026-12-18 (branch `research-tile-bdn-1b`, not merged; commit: Plans). Not
      EasyEcs: the runtime's array pools trimmed on the finalizer thread after BenchmarkDotNet's forced collection.
      The rows' 1 B was 672 B in the `// GC:` line of BDN's one GC-stats run (0.45-1.3 B an op), about 1 launch in 100
      (reproduction round 2, 2026-12-18: 3 of 216 launches of the ColdStart sets; all three at 4 threads, against 0 of
      108 at 1 thread: Fisher p = 0.12, no evidence of a link). Evidence (scratch `tile1b-o`, probe edits not kept):
      (1) A probe inside BDN (TileColdStart ColdStart, 4 threads, 4 sets, two launches): `GetAllocatedBytesForCurrentThread`
      around every op on the measuring thread and around every step of each helper's loop (`Workers.Loop`: setup, take,
      item, spin, park), and `GetTotalAllocatedBytes(true)` around every op and between ops. In 142 of 160 workload
      iterations the first op saw 672 B (384 B twice) in the total, and the measuring thread and the helpers 0 B in
      every op after the setup: another thread.
      (2) An EventPipe trace of the same run (GC, JIT and every allocation with its stack): after every forced gen2
      collection the finalizer thread allocates exactly 2 x (288 + 48) B, 60-200 us after the collection ends:
      `Gen2GcCallback.Finalize` -> `SharedArrayPool<byte>.Trim` and `SharedArrayPool<char>.Trim` (BDN's host pipe and
      text use both pools), each a `GCMemoryInfoData` (288 B, `GC.GetGCMemoryInfo` in `Utilities.GetMemoryPressure`)
      and a `ConditionalWeakTable` enumerator (48 B, the walk of the per-thread buckets). .NET 10.0.16 registers the
      callback unconditionally (no trim switch; `DOTNET_SYSTEM_BUFFERS_ARRAYPOOL_TRIMSHARED=false` changes nothing).
      (3) Why rarely in the stats run: BDN 0.15.2's `GetExtraStats` calls `ForceGcCollect` (`Collect`,
      `WaitForPendingFinalizers`, `Collect`): the second collection's trims run beside the main thread, which then
      JIT-compiles `FinalizerBlocker.MaybeStart` (0.46 ms) and `MeasureWithGc` (1.06 ms, AggressiveOptimization) before
      `ReadInitial` suspends the runtime to read the total (trace: trims at +0.14 ms, the read at +1.77 ms). The bytes
      are counted only when the finalizer thread is kept off a core for that long (a 4-core machine shared with other
      agents' builds and tests). (4) A harness of that sequence alone (no EasyEcs, a spin loop as the workload): 672 B in
      100 of 100 reads when the read follows the collection at once, 0 in 100 with `WaitForPendingFinalizers` after the
      second collection, 0 in 100 when neither pool was used; 336 B (one pool) and 384 B (partial) seen under four busy
      threads. The harness of the earlier rounds read nothing because it ran no forced collection. The earlier 672 B one-off
      (PairLists GeneratedRows, `research-pair-wide-clusters`) has the same signature. A workaround through BDN's
      internal finalizer blocker is not taken (owner-review.md); audit-perf records the signature.

- [x] **`research-scratch-flake`** (from mg66; Opus; branch `research-scratch-flake`, ready to merge): `ScratchTests.AParallelPassWithScratchDoesNotAllocateAfterWarmUp`
      failed once on net11 in the merge gate of N4 (120 B in 200 updates after the warm-up, 7 helper threads, no method
      compiled on the test thread). Cause: the helpers parked on a `ManualResetEventSlim`, and from .NET 11 its lock is
      a `System.Threading.Lock` (net10: an `object` under the native Monitor). A post (`Workers.Release`) whose `Set`
      found the helper still inside its `Wait` blocked on that lock, and the `Lock` made its wait event on the posting
      thread, the test's: `new AutoResetEvent(false)` is exactly 120 B on net11 (280 B on net10), once per event,
      whenever a helper is first preempted there, so on a loaded machine and late (a 400k-row Reduce at 8 threads
      grows the helpers to 7: more events still ahead of their first contention). Not the scratch list (the measuring
      thread makes it first), not another thread's bytes (the measurement is this thread's), no runner growth.
      Evidence: a harness of 7 parked threads woken 50,000 times each beside six busy threads: the `Set` allocated
      120 B twice in 1.05 M wakes on net11, never on net10; with an `AutoResetEvent` 0 B in 2.8 M wakes on both, its
      waits 0 B too. Deterministic: holding every `Lock` inside the helpers' events on another thread while
      `Workers.WakeAll` runs gave 120 B on every net11 run with the old event (new test
      `WorkersTests.WakingParkedHelpersAllocatesNothingWhileTheirEventsAreBusy`), 0 B with the fix. Fixed in core
      (`Workers`: an `AutoResetEvent` per helper, one `Set` per park, no `Reset`). The ParallelEmits* tests post the
      same way (one cause on net11); their 56 B of 2026-10 was D128's `Lock` (the queue's lock then, fixed by the spin
      gate). The isolated sequence (Reduce 400k, the scratch test, ParallelEmits, 30 times per runtime under load) and
      a loaded full suite per runtime did not hit it before the fix: it is that rare. A/B (BenchmarkDotNet, base
      cad35286 against the fix, interleaved): ParallelPassBenchmark and ParallelSystemsBenchmark 6 rounds,
      ParallelRunnerBenchmark and SystemDispatchBenchmark.ParallelStage 2, level within the machine's noise (the serial
      rows of the same classes moved as much), 0 B; the wake itself (new ParkedWakeBenchmark: 300 µs idle, then a
      pass) .NET 10 305.1 against 307.4 µs (medians of 6 rounds, about 2 µs a wake of parked helpers), .NET 11 306.2
      against 306.2 (4 rounds). Keeping the slim event on .NET 10 alone: owner-review.md. Docs pass: D128 gains this
      case (docs-todos).
- [x] **`research-parts-peak`** closed 2026-12-17 (branch `research-parts-peak`): cause: a parallel pass's chunk
      slots (ArityGenerator's ForEach*Chunks: tables, filters, bounds and, for a job that merges, a box per chunk holding
      its copy) grew to twice the chunks of the cut that outgrew them, so a pass cut into more chunks than ever (more
      rows: the loaded chunks' new peak) allocated after its warm-up although the world had reserved that peak. Fix:
      `World.ChunkRoom`, the most chunks a cut can give while the tables keep their room (ceil(capacity / the smallest
      chunk size) per table; cut by count, also at most its 64 chunks, or rows over MaxChunkSize, plus four per table),
      taken whenever the slots grow, in a NoInlining `Grow` out of the cut's loop; Release clears the last cut's copies
      only. A pass cut by cost without ChunkSize keeps `ChunkCapacity`. Test:
      `AllocationTests.AParallelReductionReachingAReservedPeakDoesNotAllocate` (fixed chunks 20 then 400: 54,240 B
      before, 0 B after; cut by count 3 then 25: 2,928 B before, 0 B after; .NET 10 and 11). Voxel server at 2,000
      players, after the warm-up: WaterFlowSystem 4,088 -> 0 B, FloatSystem 2,296 -> 0 B, SendEntitiesSystem 343,864 ->
      342,720 B (its boxes; the rest is `research-voxel-late-allocs`), the output identical. A/B (BenchmarkDotNet, base
      80de6e97, interleaved): ParallelPassBenchmark, ReduceBenchmark's parallel rows and EmitBenchmark's parallel and
      serial rows, 4 rounds with the growth in the loop, then ReduceBenchmark's Sum rows and EmitBenchmark's
      EmitParallel / EmitSerial 3 rounds of base, that form and the final one rotated: no row slower in every round past
      max(3%, the base's spread), 0 B. The 100,000-row light reductions (5 µs, 13 chunks) swung 0.83-1.58x either way
      on both forms, as the unchanged serial rows did. Left: the pair passes' copies (`Pairs.cs`' PairChunks and
      `PairHalves`, a `TJob[]` grown to the chunks of a run) grow the same way, bounded by about 64 chunks per run
      of a pair of tables (cut by count), not sized from the room.
- [x] **`research-voxel-late-allocs`** closed 2026-12-18 (branch `research-voxel-late-allocs`; commits: Core 36ce4805,
      f57dad5e, 9b5b86c1, 71c4cd60, Tests ea454e46, f41989ce, Plans). The voxel server at 2,000 players after its
      warm-up: 801,960 B (818,208 in about one run in four: 16,344 more in FireSystem) -> 567,904 (551,560 in some runs
      and with `TieredCompilation=0`), the output identical, `Steady` 0 B. Method: EventPipe traces of
      `GCSampledObjectAllocationHigh` with stacks (TraceEvent over the late ticks, marked by an EventSource), a probe of
      each growth site (this thread's bytes around it, the system from the stack) and each system's bytes per tick. Per
      system, cause and verdict: SendEntitiesSystem 342,720 -> 342,720: its `Emit<EntityUpdate>` chunk lists; the
      night's zombies raise the pass's chunks from 3 to 9 (ticks 301-501), each new chunk's list doubling 16 -> 1,024
      records (57,120 B). A new peak no reserve covers (a list's records are the method's): owner-review "Emit lists
      reserved for a pass's peak of chunks". FireSystem 80,008 -> 14,448 (30,792 in some runs): `WorkOf` copied the
      works array twice as long for every new job type, also into a free slot (65,560 B: the third doubling), fixed
      (Core 36ce4805); left: the pass's first parallel run (work 424, chunk slots 8,544), its marks growing 16 -> 128
      words (5,056: the pass's first marking, new `MarkedRows` of the pool; sizing every marks from the reserved tables'
      words was tried and cost 11 KB more, the night renting new marks), a masked tail's per-thread setup (200) and, as
      tiering decides, a thread's thread-static storage growing with it (16,344, in ZombieChase with `TieredPGO=0`,
      never with `TieredCompilation=0`). ZombieChaseSystem 41,752 -> 8,960 and ZombieTargetSystem 25,368 -> 8,960: the
      same doubling (32,792 and 16,408), fixed; left: their first parallel run. ZombieDeathSystem 66,328 -> 616 and
      AoiDespawnSystem 66,672 -> 960: the zombie table's tombstones (the dawn's burning zombies retired in a pass) and
      the retired table's (their release in a pass) grew 16 -> 8,192 (65,712 / 65,624 B): fixed in core (9b5b86c1): a
      table lists one tombstone per 64 rows of its room, sized with its rows, and past that FillHoles closes them by a
      vectorized scan of the rows (the sign bits of 64 rows at a time, 71c4cd60; at most 64 rows read per tombstone); a
      list sized by `Reserve` for every reserved row was tried first (4 bytes a row: PageFaultBenchmark.Reserve +8 %
      bytes, rows 0.74-1.51x across 3 rounds, BattleServer Tick 1.07-1.18x) and replaced; left: a masked tail's setup
      (616) and the native blocks' list (904). DigSystem 43,976 -> 39,856: the `Dropped` ordered index, sorted after the
      reserve, grew its sorted keys 16 -> 512 (4,120), now covered (Core f57dad5e); left, with GridSystem 29,432,
      NightSpawnSystem 24,752, AoiViewSystem 7,080, FootprintSystem 4,392, ItemExpirySystem 3,672, PickupSystem 1,504
      and PlayerRespawnSystem 328 (about 110 KB): index keys holding more entities than ever (a chunk's horde, a tick's
      drops: arrays of 8 to 256 ids and the spares' lists by length), which a reserve of a key per entity cannot cover:
      owner-review "A value index's lists reserved by length" (a longer spare when none of the length is free: -11 %
      only, reverted). ChunkSaveSystem 41,608 and ChunkReadSystem 22,120: the first save of a zombie (Nino's layout
      initializers of its components, about 23 KB at tick 656) and groups larger than before in the save's staging world
      (its tables' blocks); first paths: owner-review "A parallel pass's state made when its system is added".
      SendPacketsSystem 152: the Emit pool's array of lists growing with the chunks. Tests:
      `AllocationTests.APassDestroyingEveryReservedRowDoesNotGrowItsTombstones` (131,248 B before),
      `TombstonesPastTheListAreClosedByAScan`, `AnOrderedIndexBuiltAfterAReserveHasRoomForTheReservedKeys` (16,424 B
      before), `ANewParallelPassTakesItsSlotWithoutCopyingTheOthers` (the array copied 4 times before). A/B
      (BenchmarkDotNet default job, base b9a0a311, 3 rounds rotated, h/b): the final form, PageFaultBenchmark Reserve
      and Create (1M and 16M rows, both page sizes and prefault modes) 0.74-1.42x and 0.81-1.23x, no row over in every
      round (+1/16 byte a row: 49.60 -> 49.66 MB), BattleServer Tick 0.88-1.05, Census 0.97-1.04, Cleanup, Consume,
      DestroyLog 0.86-1.08, OrderedIndex Ordered 0.66-1.44 (its base spread 40 %), ParallelPass 0.84-1.17, Hierarchy
      Cascade 0.92-1.06, RemoveLinks 1.09 / 1.00 / 1.10 (its base spread 6.8 %), all 0 B.
- [x] **`docs-grids-red-black`** (docs pass; from research-voxel-pingpong): `guide/performance/grids.mdx` (+ zh)
      still teaches red-black ordering by hand (`Red` / `Black` tags, two systems) and says plain Gauss-Seidel is not
      parallel; `[GaussSeidel]` does it (colors from the keys, sweeps in place, sleeping tiles): done, the page links
      settling-steps.mdx, which teaches it.
- [x] **`fix-generated-dead-lines`** (exemplar 2c; branch `fix-generated-dead-lines`, ready to merge): `IPairJob.Stamp` and
      `CutoffsSquared` are `static virtual` members with empty defaults (a ref struct job implements every instance member,
      CS9245), written only when the pass reads them (a ref component of the row; a cutoff per row); an element loop's
      span names a plain collection without parentheses. The battle server has its `Sightings` pair pass and `LootValue`
      entity method back (page en + zh); GeneratedTextTests: empty methods 1 (an interceptor of LambdaPassTests), both
      parentheses kinds 0. A/B (PairLists, PairHalves, BattleServer Tick, two rounds; PairLists' Generated three more): no row slower
      in every round, 0 B; ForPairs and Reaches of the PairLists jobs compile to the same machine code as base (FullOpts).
- [x] **`feat-lane-shapes`** (closed with shape 35, 2026-12-23: nothing left in reach here, L52) (owner, L33: shape by shape until each is level): the lane kernel for the shapes package F
      left, one shape per hand-back, each kept only as a win or level at 0 B with nothing slower (lane-kernel.md,
      "feat-lane-shapes": the census of the jobs left and why).
      **Shape 1, `++` / `--`** (branch `feat-lane-shapes-step`, 1727452e + tests a5cb98bc, c20fc5b6; not merged): the
      ones of `Vector<T>.One` as a constant `__kN` of the step, 72 jobs of the benchmark project (SystemDispatch 64,
      Access 5, Sparse 2, Count). A/B three rounds, default and `DOTNET_EnableAVX2=0` (`$S/shapes1/ab/ab.txt`): 74 of 78
      rows level at 0 B; the four past the bar rerun alone with their listings, three rounds (`ab2.txt`): level (SSE
      WithTag / WithFilter bimodal per process on both sides, base's machine code). Gate green (full suite net10.0 /
      net11.0, the vector classes under the three width settings, inlining.sh, agents.sh, build 0 warnings).
      **Shape 2, a parameter's value through its setup local** (branch `feat-lane-shapes-uniform`, dd4c4794 + tests
      9b696791, 8e6428a8; not merged): `var __p2 = x2;` read as a uniform's alias, the 7 jobs of the census (Healing,
      ArrayPasses, VectorLambda, LambdaFusion's four). A/B three rounds, default and `DOTNET_EnableAVX2=0`
      (`$S/shapes2/ab/ab.txt`): 86 rows level at 0 B but two whose code did not change; reruns alone (`ab2.txt`,
      `ab3.txt`) level. SSE VectorLambda 1,000 leans +3-6 % without passing the bar: the lane struct keeps the load out
      of `vpmulld` (a Core form, lane-kernel.md "Shape 2"). Gate green (full suite net10.0 / net11.0, the vector
      classes under the three width settings, inlining.sh, agents.sh, build 0 warnings).
      **Shape 3, integer reductions** (branch `feat-lane-shapes-reduce`, Core 9fa89997, Generator 078ef611, tests
      cdecab22, study 53bfe8ca; not merged): the study's Tally was slower only for its constants written in the loop
      (embedded broadcasts, two loads more a vector; hoisted it is the emitted loop, 0.95x). A whole run's reduction into
      int or widened long accumulators walks (identity and accumulators before the loop, fold after it by reference into
      the run's `Reduce<T>` or the singleton; `AddWhereEqual`; `Walk<LF, LI, LL, M>`): 14 walks (Tally, Wealth, Access's
      four Sums, Reduce's three, Accumulate's three). A/B three rounds, default and `DOTNET_EnableAVX2=0`
      (`$S/shapes3/ab/ab.txt`): 82 rows level at 0 B, none slower, two faster (SumParallelReduce 100k a moved job);
      the rows leaning slower rerun alone (`ab2.txt`) level; Tally's walk inlined instead of called tried and dropped
      (SSE 100k +4-6 %, `ab3.txt`). Under SSE4.1 alone Tally runs 1.6-1.8x faster (the walk's blend against the emitted
      loop's xor select). Gate green (full suite net10.0 / net11.0, the vector classes under the three width
      settings, inlining.sh, agents.sh, build 0 warnings). Left of the 25, with their causes (lane-kernel.md
      "Shape 3"): 8 interleaved, float reductions (paired chains; a Fast sum's association needs the emitted widths),
      Survey / Cycle / Lowest (comparisons, selects, a kept row: the next shape).
      **Shape 4, selects under one comparison and Min / Max** (branch `feat-lane-shapes-select`, Core 5b25e248,
      Generator e60049e0, tests ddca7ca0; not merged): the cause of Step's first 1.06-1.10x at 1,000 rows was its Min /
      Max constants, a load in the loop when written in the call and the IEEE sequence (`vrangeps`, `vfixupimmps`)
      through a broadcast local: `ILane.MinConstant` / `MaxConstant` (x86's `minps` with the constant's broadcast
      first) gives the emitted loop's sixteen instructions. Selects under one comparison as the fused members, a mask
      local written into each use (an operand written before its last use copied), the masked add
      (`AddWhereGreaterThan`), Min / Max, `Sqrt`, a comparison's count: 15 walks (Step, StepHelpers, Wave, Expire, Cool,
      Survey, Cycle, ClampVector, TickCooldowns, Settle, Drain, Timers' Wake and CountDown, ReplicateAll, RespawnRef).
      A/B three rounds, default and `DOTNET_EnableAVX2=0` (`$S/shapes4/ab/ab.txt`): 108 rows level at 0 B, none
      slower; faster Cycle (-37..-48 % default), Expire 1,000 (-46..-51 %), Halves, and under SSE Holes, Halves, Cool,
      Expire, Cycle, Countdown, ChangeTracking's two. The rows leaning slower rerun alone, six rounds (`ab2.txt`): Step
      and StepHelpers level, **TimerWheel's Countdown +5.6..+15.3 % in every round at AVX-512** (level in the A/B,
      -6..-9 % under SSE), cause not found: its walk's loop is shorter than the emitted one (13 against 15 instructions,
      the mask in a register), a variant with base's vector mask runs as head; the lead (an L2-bound loop issuing its
      loads and stores in another order, 4K aliasing) needs counters this VM lacks; owner (L47): merged, Countdown is checked on a machine with counters with the owner-m4 runs. Gate green (full suite net10.0 / net11.0, the vector classes
      under the three width settings, inlining.sh, agents.sh, build 0 warnings). Left, with causes (lane-kernel.md
      "Shape 4"): masks combined (Grade, Gate, Scenario's Move), `Maybe<T>`'s masks (4), Lowest's kept row.
      **Shape 5, float reductions** (branch `feat-lane-shapes-float`, Core 9e68abb6 + 4ea88e7e, Generator cb42a2b2,
      tests 2b62ce74; not merged): the walk keeps the emitted loops' order bit for bit, the pairing (`PairedText`, two
      vectors an iteration into two sets where the emitted loops pair), the widths (`LaneKernel.RunVectorT`: 512 bits,
      then `Vector<T>`'s alone, the rest the method's; `Run`'s 128-bit width after 256 would add rows the emitted loops
      leave to the method) and the fold (`LF.Sum`); a float Min / Max is the same bits in any order and runs `Run`.
      Moved: Spread and Energy. The first A/B's one slower row (SSE IntegrateGenerated, unchanged text, +6..+23 %) was
      Core's first form: a `bool` parameter of `Ends` moved every flat runner's prologue registers and Integrate's loop
      across a 32-byte boundary; `VectorTEnds` apart (4ea88e7e) gives base's runner. A/B three rounds, default and
      `DOTNET_EnableAVX2=0` (`$S/shapes5/ab/ab3.txt`): 38 rows level at 0 B but SSE Tally 1,000 (unchanged code);
      the rows leaning slower rerun alone six rounds (`ab4.txt`): level. Gate green (full suite net10.0 / net11.0, the
      vector classes under the three width settings, inlining.sh: every job inlined, under SSE but BrakeForced's forced
      wide loop as on base; agents.sh, build 0 warnings). Left, with causes (lane-kernel.md "Shape 5"): Bounds
      (interleaved), FindNearest (a kept row), the masked words of Spread and Energy, a float sum into a double (lanes
      of two sizes).
      **Shape 6, masks combined and a `Maybe<T>`'s presence** (branch `feat-lane-shapes-masks`, Core 1acb68ae, Generator
      0b1e390a, tests 5f1fe23c; not merged): masks combined through lane structs are vectors (`vpmovm2d` per
      comparison, `vpord`, `vpternlogd`: Move 16 instructions against 13, Gate 34 against 28), so a select under a
      formula is a tree of selects under one comparison each at 512 bits (`SelectTrees`, each comparison in a mask
      register), and the kernel's masks as vectors at the other widths (`WithVectors`: without mask registers a tree's
      blend is up to three instructions, Grade 1.3x under `DOTNET_EnableAVX2=0` as trees), the two forms
      `ILaneForms4`'s methods picked by `LaneKernel.Forms` (one body holding both: "inline exceeds budget");
      `Lane256` / `Lane128.Select` of floats a `BLENDVPS` with AVX (through a lane struct the JIT wrote and, andn, or).
      A `Maybe<T>`'s presence: `SelectPassing` / `AddWherePassing`. A masked word's `mask & __pass` the tree kept by the
      passing lanes; a masked step never costs the whole run its inlined walk (Cool: 17 operations with its Keep, a
      call per run). Moved: Grade, Move, Optional, WithMaybe, MaybeParallel, MaybeParameter, and masked words of those
      Maybe jobs and Wake, CountDown, ReplicateAll, RespawnRef. A/B three rounds, default and `DOTNET_EnableAVX2=0`
      (`$S/shapes6/ab/ab.txt`): 102 rows at 0 B, faster Optional 100,000 (-13..-21 %) and SSE MaybeParameter (-16 %),
      the one row slower in every round (SSE ChangeTracking QueryTick) runs no job of the change; the rows leaning
      slower rerun alone six rounds (`ab2.txt`): all level (Grade 1,000 at default leaning +2..+7 %: its walk is a call
      per run, past `InlinedWalkOperations`; 100,000 rows -2..-18 %). Gate green (full suite net10.0 / net11.0, the
      vector classes under the three width settings, inlining.sh, agents.sh, build 0 warnings). Left, with causes
      (lane-kernel.md "Shape 6"): Gate (a comparison at two leaves of its trees: a blend more than the emitted loop's
      combined mask, 1.2x), a reduction under masks combined (no job; its vector form unwritten), a float `<=` / `>=`
      under a select, a presence used twice.
      **Shape 7, components of several fields used apart** (branch `feat-lane-shapes-interleaved`, Core 579f284d +
      00627963, Generator d0ec92b2 + 67a2775d, tests 1ad5550f + 6f04290e; not merged): Interleaved's loads and stores
      as `ILane.Load2`-`4` / `Store2`-`4`, their permutes' index vectors arguments the walk reads before its loop
      (`LaneShuffle`: read inside the members, each was a load a vector, Regenerate 21 instructions against 16), on the
      widths Interleaved has a form for (`LaneKernel.RunInterleaved*`: 512, 256 with AVX2, 128 on ARM64 only; x64 has no
      128-bit deinterleave), the walk built behind the widths' intrinsics written in place (where no width runs, a
      `Reduce<T>` taken by reference into the walk's struct kept the rows' result in memory: Bounds 1.1-1.5x under
      `DOTNET_EnableAVX2=0`; behind a property it stayed exposed), the 256-bit width of an inlined walk a call where
      512 runs (two systems' fused runner, Ordering's Trade then Spend, past 512 locals at FullOpts), a system's fused
      group sharing one walk's budget (`WithSharedWalks`: Vitals). Moved: 28 whole runs (Seek, SeekParallel, Ordering's
      eight, ParallelSystems' Regenerate x2, Fusion's Decay x2 and VitalsApart's Regenerate, Slices' Think x4, Mix,
      Bounds x2, Showcase's Mana, Send, SendGoal, SumHealth, SumMana, the battle server's lambda pass) and their
      masked words. Kept, with causes (lane-kernel.md "Shape 7"): masks combined (the trees' blends on the permutes'
      port: MoveBodies llvm-mca 25.1 against 21.2 cycles a vector; Bounce, Movement, LambdaFusion, Strikes), a field of
      another type than its column (ParallelFor's), conversions (HuntWalk, Aoi), a kept row (FindNearest), Vitals'
      Regenerate (its fused group's budget), flat jobs' masked words. A/B three rounds, default and
      `DOTNET_EnableAVX2=0` (`$S/shapes7/ab/bdn3.txt`): 162 rows at 0 B; faster SeekGenerated 1,000 (-15..-21 %),
      SeekParallelGenerated 100,000 (-8..-17 %), ParallelSystems parallel (-17..-22 %); SSE Ordering Ordered past the bar
      (+6..+17 %) rerun alone six rounds (`rr.txt`): level (-7..+18 %, spread 17), every rerun row level. Gate green (full suite net10.0 / net11.0, the vector
      classes under the three width settings, inlining.sh: every job inlined but base's BrakeForced under SSE, agents.sh,
      build 0 warnings). For shapes 8 and 9 (owner L48): the members are generic over T and their index vectors named by
      operation and field count; Interleaved's Tables64 holds the same set for 8-byte lanes.
      **Shape 8, every primitive lane size a vector holds** (branch `feat-lane-shapes-sizes`; not merged): a walk per
      size (`ILaneWalk1<LB, LSB, M>`, `ILaneWalk2<LUS, LS, M>`, `ILaneWalk8<LD, LL, M>`, their `ILaneForms`, runners
      `Run1` / `RunInlined1` / `RunMasked1` and 2, 8: new types, not a parameter more on the 4-byte ones, shape 5's
      prologue cost), `ILane.Rows` (a word's rows as lanes of any size), Kernel.Narrow's operations as lane members
      (saturating sums, shifts), `SubtractWhereEqual` / `SubtractWhereGreaterThan` (a difference under a comparison as
      its fused member: through a select it was `vpsubb; vpblendmb` against base's masked `vpsubb`, Brighten +8-10 %;
      below 512 bits `acc - (value & mask)`, a `vpblendvb` less, BrightenHoles under SSE +3..+14 % before),
      `Unkept` skipping a type argument's commas over other sizes (Bend's masked words), a narrow literal uniform as a
      constant of the walk (read from the job, `x != 0` was no test: Wake +11..+24 %), a whole masked word walked
      alone at 512 bits (`RunMasked*`; the ends of three widths each word were MaskedNarrow's +4..+8 %). Moved: Flags' Paint; VectorForms'
      MaskedNarrow; Brighten (and its masked words); Accrue's whole runs (a long column in a 4-byte walk). Kept, with
      causes (lane-kernel.md "Shape 8"): Wake and Rage (a negated mask: no and-not or ternary logic through the lane
      structs' temporaries, 1.1-1.2x), Grade's masked words (SSE spills, 1.14-1.18x), MaybeNarrow (`SelectPassing` over
      4-byte presence), MarkNarrow and Sleep (marked rows), Accrue's masked words (a widened pass), Travel (8-byte fields
      interleaved: Tables64 read in the loop), reductions
      and flat loops of other sizes and a float sum into a double (no job). A/B (`$S/shapes8/ab/fin2.txt`, `rr3.txt`): every row
      at 0 B; faster Paint (-8..-14 %, SSE -17..-18 %), BrightenHoles (-24..-35 %), Brighten under SSE (-9..-26 %); no row
      slower. Gate green (build 0 warnings, full suite net10.0 / net11.0, the vector classes under the three width
      settings, inlining.sh: base's BrakeForced under SSE only, agents.sh).
      **Shape 9, values of 16, 32 and 64 bytes** (branch `feat-lane-shapes-structs`; not merged): components of 8-byte
      fields used apart over the lane kernel (`Shuffle` returns `Interleaved.Tables64`'s index vectors for 8-byte lanes,
      `Load2-4` / `Store2-4` at 512 bits an 8-byte branch, runners `RunInterleaved8` / `RunInterleavedInlined8` /
      `RunInterleavedMasked8`), `ILane.FusedMultiplyAdd`, `MinConstant` / `MaxConstant` over double; side item: a
      difference under a comparison as `SubtractWhere*` over 4-byte lanes too (Cycle, Vitals' Decay). Moved: Travel
      (whole runs and masked words), Cycle's whole runs, Decay. Kept, with causes (lane-kernel.md "Shape 9"): Kernel.Wide's
      six gathers (index vectors per width, no one walk body; the AVX2 form gated to heavy math while the kernel adds the
      narrower widths; the emitted text is already the permute tree). Whole values copied, selected or compared (a
      Vector3 / Vector4 `==`, a struct of 5-16 fields copied) are scalar in Kernel before the lane kernel is asked: a new
      form (one row a lane), the owner's call (hand-back). A/B (`$S/shapes9/ab/bdn.txt`, `rr.txt`): every row at 0 B;
      faster TravelGenerated (-12..-36 %), CycleGenerated 1,000 (-9..-13 %), Cycle under SSE (-17..-21 %); no row slower.
      Gate green (build 0 warnings, full suite net10.0 / net11.0, the vector classes under the three width settings,
      inlining.sh: base's BrakeForced under SSE only, agents.sh).
      **Shape 10, integer quotients and conversions** (branch `feat-lane-shapes-convert`; not merged): `ILane`
      gains `ConvertToInt32<TTo>(a, fixup, limit, max)` (the saturation constants as arguments, the walk's `__kN`:
      read inside the member the JIT kept them as `{1to16}` memory operands and Quantize ran 4-13 % slower; with
      AVX-512 the JIT's own sequence, else `LaneConvert.ToInt32`), `ConvertToSingle<TTo>` and `Quotient`; the
      generator rewrites the conversions, `LaneMath.Quotient`, the shifts over 4-byte lanes and `__s` fields
      (another type than the column) read by Interleaved's loads. Moved: Ratio, Quantize, Aoi, ParallelFor's Light
      and Heavy lambda jobs. Kept: HuntWalk's Steer, fused with Aim's chase: in the chase twin's runner at 256 bits
      (`DOTNET_EnableAVX512=0`) its inlined walk passed the JIT's 512 locals and left `LF.Count` a call in its loop, so
      `WithSharedWalks` gives a group with a chase twin no budget for an interleaved walk (lane-kernel.md "Shape 10").
      A/B (`$S/shapes10/ab/bdn.txt`, `bdn2.txt`, `bdn3.txt`, `rr.txt`): every row at 0 B; under `DOTNET_EnableAVX2=0`
      Ratio -82..-84 % (5.5-6.3x: Lane128's quotient through a Vector256 of doubles) and Quantize -13..-15 %; Quantize
      -9..-18 % at the AVX2 width (1,000 rows); level at default widths; no row slower. Gate green (build 0 warnings, full suite net10.0 /
      net11.0, the vector classes under `DOTNET_EnableAVX512=0` / `EnableAVX2=0` / `EnableHWIntrinsic=0`, inlining.sh at
      the three widths: base's BrakeForced under SSE only, agents.sh). The width setting
      `DOTNET_EnableAVX512F=0` of the earlier shapes' gates is ignored by .NET 10 / 11 (the AVX-512 knob is
      `DOTNET_EnableAVX512`): shape 10's gate ran the real one, which covers shapes 1-9 too.
      **Shape 11, negated masks** (branch `feat-lane-shapes-negated`; not merged): `ILane.AndNot(a, b)` (a new
      member); the generator rewrites `m & ~n` and `~n & m` of a step as `L.AndNot(m, n)` (`~n & m` first, so
      `~a & ~b & m` is two and-nots; `&`-only groups in parentheses flattened), and shape 8's refusal of a `~` over
      lanes of another size than 4 holds only for a not no and takes. The runners of 1, 2 and 8-byte lanes walk each
      width on a local copy of the job: where Widths was not inlined, the job came by reference and the loop reloaded
      its column refs per vector (Wake 17.8 % slower with AVX2 before the fix). Moved: Wake, Rage (FlagLanesBenchmark)
      and the tests' Wake, Rage and new LaneSizes jobs; Grade's 4-byte text writes AndNot too. Kept: the tests' Calm
      (`~a & ~b` alone under a select; the fix is swapping the select's arms over `a | b`). A/B (`$S/shapes11/ab/cmp3.txt`,
      `rr.txt`): every row at 0 B, no row slower; GradeGenerated 1,000 -4.5..-9.6 % at the AVX2 width (lane-kernel.md
      "Shape 11"). Gate green (build 0 warnings, full suite net10.0 / net11.0, the vector classes under the three
      settings, inlining.sh at default and `DOTNET_EnableAVX512=0`, agents.sh).
      **Shape 12, whole values of 16 to 64 bytes** (branch `feat-lane-shapes-whole`; not merged; owner L48 / L49): the
      benchmark first (`WholeValueBenchmark`: Recompute, Grow, Snapshot, Respawn, Show, Turn, Sync); a whole value of 5
      to 16 lanes of one 4- or 8-byte type is a flat loop of n lanes a row, tried first (the method translated again
      without it on any failure), a one-field component beside it the row's value spread over its lanes
      (`ILane.LoadRows` / `Spread`, one VPERMD / VPERMQ by a constant). Moved: Recompute, Grow (lane kernel). Kept
      scalar with their reasons, measured: a whole value written under a condition (Respawn, Show: the select stores
      every row where the method copies the passing ones, 1.2-2.3x slower), one only copied (Snapshot: already vector
      moves, 1.26x under SSE4.1), a Vector4's `==` (Sync: the method skips the unchanged rows). A/B (`$S/shapes12/ab/`
      `bdn2.txt`, `rr.txt`): every row at 0 B, no row slower; GrowGenerated / RecomputeGenerated 1,000 -65..-72 % at
      512 and 256 bits, -44..-50 % under SSE4.1 (lane-kernel.md "Shape 12"). Gate green (Release build, full suite
      net10.0 / net11.0, the vector classes under the three settings, inlining.sh at default and
      `DOTNET_EnableAVX512=0`, agents.sh).
      **Shape 13, selects under nots alone** (branch `feat-lane-shapes-calm`; not merged): a select whose mask is nots
      alone swaps its arms over the mask without them (`~c ? x : y` as `c ? y : x`, `~a & ~b` as `a | b`, `~a | ~b` as
      `a & b`; the vectors' form rewrites a mask local of nots that only selects read). Moved: FlagLanesBenchmark's Calm
      (new: generated, scalar, by hand) and the tests' Calm, Pick and new LaneSizes jobs (Quiet, Flare, Rest, Lapse);
      4-byte jobs already on the kernel (Grade, Tick, Clamp) lose a not, Grade's Tier1 loops unchanged. A/B
      (`$S/shapes13/ab/cmp3.txt`, `rr.txt`): every row at 0 B, no row slower (Calm was a vector loop already: level;
      GradeHoles 100,000 at default widths past its spread in three rounds, level in a four-round rerun, its 512-bit
      text unchanged). Gate green (`$S/shapes13/gate.sh`: Release build 0 warnings, full suite net10.0 5,452 / net11.0 5,451 passed,
      the vector classes under the three settings and `DOTNET_EnableHWIntrinsic=0` on both runtimes, inlining.sh at
      default and `DOTNET_EnableAVX512=0`, agents.sh) (lane-kernel.md "Shape 13").
      **Shape 14, selects against a zero arm** (branch `feat-lane-shapes-zero`, 7b0084bd + tests 6533017a; not merged):
      in the vectors' form a select whose arm is proven +0 bits (a zero literal, the lanes' `Zero`, a uniform of one) is
      `mask & x` / `AndNot(x, mask)`; the trees' fused members keep the select with a zero uniform as a constant (an
      and of a 512-bit comparison would cost `vpmovm2d`); `-0f` keeps its select; the emitted loops stay (their zeros
      are constants the JIT folds). Changed: FlagLanesBenchmark's Calm (the uniform `(byte)0` gone; 256 / 128-bit loop
      15 -> 13 instructions, 3.1 -> 2.8 cycles a vector on icelake-server, zmm unchanged), the tests' Calm, Clamp,
      ClampParallel, Tint. A/B (`$S/shapes14/ab/cmp3.txt`): every row at 0 B, no row slower, Calm level (memory-bound at
      100,000 rows). Gate green (`$S/shapes14/gate.sh`: Release build 0 warnings, full suite net10.0 5,453 / net11.0
      5,452 passed, the vector classes under the three settings and `DOTNET_EnableHWIntrinsic=0` on both runtimes,
      inlining.sh at default and `DOTNET_EnableAVX512=0`, agents.sh) (lane-kernel.md "Shape 14").
      **Shape 15, kept rows** (branch `feat-lane-shapes-kept`; Core 54c8e053, Generator f767f228 + 84a157f0 + 301e385a,
      tests f542bce9 + e3d73239 + e9c8f122, benchmarks 46e4a730 + e6227431; not merged). A `[MinBy]` / `[MaxBy]` kept
      row walks the lane kernel: the best key and its row per lane (`LI.Create((int)i) + LI.Indices`, new
      `ILane.Indices`), the holder's row in an Execute local the walk holds by ref, written after the run. Two sets of
      accumulators run over the run's two halves and are combined with the step's own selects before one fold, so ties
      keep the lower row. Alternating vectors with a second fold made LowestVector 1,000 slower and was replaced.
      FindNearest's interleaved walk keeps one set (`InlinedLocals`). Masked words keep their emitted loops. Changed:
      ReduceBenchmark's Lowest, Showcase's FindNearest, the tests' kept rows. A/B (`$S/shapes15/ab/cmp3.txt`): every
      row at 0 B, no row slower. LowestVector is faster in every round at every width (10,000 and 1,000,000 past the
      spread at all three). FindNearest is faster at 512 bits and level at 256 / 128. Gate green (`$S/shapes15/gate.sh`:
      Release build 0 warnings; full suite net10.0 / net11.0 5,528 passed each; the vector classes and ReduceTests
      under the three settings and `DOTNET_EnableHWIntrinsic=0` on both runtimes; inlining.sh at default and
      `DOTNET_EnableAVX512=0`; agents.sh) (lane-kernel.md "Shape 15").
      **Shape 16, narrow literal uniforms in every spelling** (branch `feat-lane-shapes-narrowzero`; Generator
      89f7f26a, tests fa8921b2, benchmarks 6fb61872; not merged): a uniform of narrow lanes whose value is a literal
      of no sign is a constant of the walk whether Kernel.Narrow wrote `unchecked((byte)(0))` or a constant's cast
      wrote `(byte)2` (`NarrowUniformLiteral` over `Peeled`, the one reading of a literal's spellings it shares with
      `IsZeroLiteral`), written `(byte)0` as the narrow zero is, so one value is one constant. Changed: FlagLanes'
      Rage, the tests' Rage, Tint, Quiet, Rest, Pick (uniforms gone); Wake's two zeros one constant, which brought its
      masked words under the budget onto the walk (`RunMasked1`); spelling only elsewhere. Rage's Tier1 loop is the
      same 13 instructions (the JIT had hoisted the uniforms): only the prologue changes. A/B
      (`$S/shapes16/ab/cmp3.txt`, new FlagLanes rows over presence holes): every row level at 0 B at the three
      widths. Gate green (`$S/shapes16/gate.sh`: Release build 0 warnings; full suite net10.0 5,529 / net11.0 5,528
      passed; the vector classes under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0` and
      `DOTNET_EnableHWIntrinsic=0` on both runtimes; inlining.sh at default and `DOTNET_EnableAVX512=0`; agents.sh)
      (lane-kernel.md "Shape 16").
      **Shape 17, masked words of narrow lanes** (branch `feat-lane-shapes-maskedwords`; Core ab75972d, tests
      880ad3dd; not merged): the cause was the lane mask of 1- and 2-byte lanes, 43 of a masked word's 68
      instructions at 512 bits (eight multiplies and eight inserts per vector). `Interleaved.Lanes8` / `Lanes16` and
      their 512 / 256 / 128-bit forms now broadcast the word and shuffle each lane's byte into it with one in-lane
      `vpshufb` (NEON `tbl`), five instructions a vector; `ILane.Rows` of narrow lanes calls them at every width
      (`LaneRows` gone), so the emitted loops, `Maybe<T>` presence, marked rows' tails and the lane kernel share it.
      Generated text unchanged. Wake's masked word 68 -> 29 instructions (21.1 -> 8.1 cycles), Rage's 64 -> 25,
      MaskedNarrow's 61 -> 20. A/B (`$S/shapes17/ab/cmp234.txt`, rounds 2-4 after a container restart): every row at 0
      B, none slower; BoolHoles -17..-24 %, EnumHoles -17 %, MaybeNarrow -46 %, MaskedNarrow / MarkNarrow -20 % at
      default widths, smaller under AVX2 and SSE. Gate green (`$S/shapes17/gate.sh`: Release build 0 warnings; full
      suite net10.0 5,529 / net11.0 5,530 passed; the vector classes and TileTests under the three settings and
      `DOTNET_EnableHWIntrinsic=0` on both runtimes; inlining.sh at default and `DOTNET_EnableAVX512=0`; agents.sh)
      (lane-kernel.md "Shape 17").
      **Shape 18, a masked word's work outside its vectors** (branch `feat-lane-shapes-maskedruns`; Core 3b35bfd9,
      a3c46519, 3706bfe4, Generator c35b80d4, 13e7f56e, tests 806ad6a7; not merged): the cause was `MaskedRuns`
      reading each word's passing rows through the filter's lists (65 of Wake's 174 instructions a masked word, the
      plan reloaded after every job call). `RowWords` reads the one deciding presence column (one load a word, runs
      of whole or empty words 4 per compare, `RowFilter.FirstExcept`), `AnyRow` tests a vector's rows on the shifted
      word before any mask; 174 -> 122 instructions, the walk's vector 8.1 -> 6.8 cycles. The first head kept the
      table in `RowWords`, a spill per row in RigHoles' scalar row loop (5-12 % slower under AVX2 and SSE, three
      rounds); `RowWords` holds two scalars and `MaskedRuns` neither the count of words nor `first` now, and the row
      loop is spill-free. Generated text: `MaskedRuns` alone. A/B (`$S/shapes18/ab/cmp-bdn2.txt`): no row slower, 0 B;
      BoolHoles / EnumHoles -18..-31 %, MaskedNarrow / MarkNarrow -15..-37 %, Kernel's holes rows faster or level,
      controls level. Gate green (`$S/shapes18/gate.sh`: Release build 0 warnings; full suite net10.0 / net11.0 5,529
      passed; the vector classes under the three settings and `DOTNET_EnableHWIntrinsic=0` on both runtimes;
      inlining.sh at default and `DOTNET_EnableAVX512=0`; agents.sh) (lane-kernel.md "Shape 18").
      **Shape 19, negative narrow literals** (branch `feat-lane-shapes-neglit`; Generator 568d6c8b, 2772fb15, tests
      bded227e, fc7a2dc2, benchmarks 1ae94ce1, 138d9c47; not merged): the cause was `Peeled` peeling no sign, so
      `NarrowUniformLiteral` left every negative spelling (Kernel.Narrow's `unchecked((byte)(-3))`, `(sbyte)(-128)`,
      `-(sbyte)3`) a uniform read in Execute. `Peeled` with the uniform's type peels its casts and unary minuses,
      `NarrowValue` wraps the value once, and the constant is written `(sbyte)(-3)`. All bits set (-1, `(byte)255`)
      stays a uniform: as a constant the JIT rematerialized it in the loop under AVX2 and SSE (`vpcmpeqd` a vector),
      SignedVector 3.5-6.2 % slower under `DOTNET_EnableAVX512=0` in the first A/B; `Unused` drops such a uniform no
      form names (Brighten's 255). Generated text: Steady, Settle, NegativeNarrow, the tests' Sway, NegativeLiteral
      and Tint (255 a uniform again). A/B (`$S/shapes19/ab/cmp-v2.txt`): every row level at the three settings, 0 B.
      Gate green (`$S/shapes19/gate.sh`: Release build 0 warnings; full suite net10.0 5,673 / net11.0 5,674 passed;
      the vector classes under the three settings and `DOTNET_EnableHWIntrinsic=0` on both runtimes; inlining.sh at
      default and `DOTNET_EnableAVX512=0`; agents.sh) (lane-kernel.md "Shape 19").
      **Shape 20, a masked word's 512-bit Keep by a mask register** (branch `feat-lane-shapes-kmask`; Core 76d3b3b4,
      Generator 44957881, tests ac644410, benchmarks b15d65f5; not merged): the cause was the walk's lane mask held in
      a local (`pass`): x64's JIT keeps an AVX-512 compare in a k register only inside the expression that uses it, so
      Keep's select was `vpmovm2b` + `vpternlogd`. `ILane.Keep<M>(pass, word, i, value, old)`; `Lane512.Keep` builds
      the mask in its own select from `Interleaved.LanesIn512<T>` (a bare vector by T's size, which `Lane512.Rows`
      wraps): `vpcmpeqb k1; vpblendmb {k1}`. Every 512-bit PassingRows walk listed 2-4 instructions shorter (Wake,
      Steady, MaskedNarrow, NegativeNarrow, Brighten, Step), the 256 / 128-bit walks unchanged. A/B
      (`$S/shapes20/ab/cmp-v1.txt`, three rounds at the three settings): every row level, 0 B. Gate green
      (`$S/shapes20/gate.sh`: Release build 0 warnings; full suite net10.0 / net11.0 5,675 passed each; the vector
      classes under the four settings on both runtimes; inlining.sh of FlagLanes, VectorForms and Kernel at default and
      `DOTNET_EnableAVX512=0`; agents.sh) (lane-kernel.md "Shape 20").
      **Shape 21, a bool column written from masks combined, its bytes at 512 bits** (branch
      `feat-lane-shapes-kmask-combine`; Generator 0c213704, tests 2fd2d310; not merged): the cause was the kernel holding
      a bool column as a mask (load a compare, store its negation): its read, Keep's old value and the store were
      vectors, so Wake's three compares left their k registers (`vpmovm2b` x3, `vpandnd`, `vpord`, `vpsubb`); the k
      combination alone (`kandq` / `korq` through bare vectors) saved one instruction in the probe. In the 512-bit
      `Trees` step such a column is its bytes (`SystemGenerator.BoolBytes`): the masks `Select(m, 1, 0)`, which
      `SelectTrees` writes as fused blends under one k register each, kept against the loaded bytes. Wake's 512-bit
      masked walk 29 to 22 instructions, no `vpmovm2b` (llvm-mca 6.4 to 5.1 cycles); the 256 / 128-bit walks keep the
      masks (Wake's 256-bit loop the same). A/B (`$S/shapes21/ab/cmp.txt`, three rounds at the three settings): every
      row level, 0 B (Wake's whole run -4.9 / -18.0 / -5.5 at default widths, inside its spread). Gate green
      (`$S/shapes21/gate.sh`: Release build 0 warnings; full suite net10.0 5,820 / net11.0 5,819 passed; the vector
      classes under the four settings on both runtimes; inlining.sh of FlagLanes, VectorForms and Kernel at default and
      `DOTNET_EnableAVX512=0`; agents.sh)
      (lane-kernel.md "Shape 21").
      **Shape 22, a masked word's work outside its vectors, round two** (branch `feat-lane-shapes-wordwalk`; Core
      390fbc01, fd69367a, Generator b8a0164a, tests f3898ddf; not merged): the cause was too many values live across the
      walk's cold calls for the five registers a call keeps (System V): the `RowFilter` by value held two of them for
      the whole walk and was copied to the frame twice a word for the fallback's call, and the JIT kept `w << 6` as a
      second value; the word, the run's bounds, `at` and `bits` went through the frame. `RowWords` takes the filter by
      `in`, `MaskedRuns` loops over each word's first row and asks for the tick skip only after a word without a passing
      row (`RowWords.NextPassing` over `RowFilter.NextWord` where no column decides; `RowWords.NextWord` gone), and the
      masked runners copy the job for the other widths after the whole word's path. Wake's masked word at 512 bits 117
      -> 101 instructions (33 -> 19 frame accesses; outside its vector 95 -> 78), at 256 bits 109 -> 95 outside its two
      vectors; RigHoles' scalar row loop spill-free at both widths. A/B (`$S/shapes22/ab/cmp.txt`, three rounds at the
      three settings): no row slower, 9 of 78 faster in every round (FlagLanes' hole patterns, MaskedParallel /
      NegativeNarrow / MarkNarrow), the rest level, 0 B. Gate green (`$S/shapes22/gate.sh`: Release build 0 warnings;
      full suite net10.0 5,967 / net11.0 5,966 passed; the vector classes under the four settings on both runtimes;
      inlining.sh of FlagLanes, VectorForms and Kernel at default and `DOTNET_EnableAVX512=0`; agents.sh)
      (lane-kernel.md "Shape 22").
      **Shape 23, a kept row's fold** (branch `feat-lane-shapes-fold`; Core e493d0f2, Generator 516212bd, tests e1a53829,
      benchmarks ecae5b88, docs c143854f; not merged): shape 15's follow-ups. `LaneKernel.KeptRow` folds a kept row's
      lanes by a tree of halves (ties to the lower row) in the walks and the emitted loops, where the fold read each lane
      at a variable index and stored the vector to the stack once a lane. The walk's row is a running vector
      (`__row += __rowStep`, no broadcast of `i` a vector). The paired loop's second half assigns the first half's
      locals: Roslyn slots every local of disjoint scopes apart, so a count per scope would undercount, and the second
      half's own declarations had pushed FindNearest past `InlinedLocals`; it now takes two sets (31 by the count,
      IL 26). BattleServer's FindWeakest drops `SimdMode.Off` and the stale comment (`TheWeakestPlayerIsTheMethodsRowByRow`
      against a row-by-row twin); BattleServerBenchmark gains its Census row. FindNearest's 512-bit gain over the emitted
      loop was its chain: `vpmovm2d`, latency 3 on Ice Lake and 1 in llvm-mca's model. A/B (`$S/shapes23/ab/cmp.txt`,
      three rounds at the three settings): Census faster at 512 and 256 bits, FindNearest's Generated at 512 and 256,
      LowestVector faster in every round at 1,000 rows at every width; no row slower (Scan under SSE, the same Tier1
      code on both sides, past the bar in three rounds and level in four more), 0 B. Gate green (`$S/shapes23/gate.sh`:
      Release build 0 warnings; full suite net10.0 / net11.0 5,969 passed each; the vector classes, ReduceTests and
      BattleServerTests under the four settings on both runtimes; inlining.sh of Reduce, NearestPlayer and BattleServer
      at default and `DOTNET_EnableAVX512=0`; agents.sh; docs check) (lane-kernel.md "Shape 23").
      **Shape 24, shape 23's follow-ups** (branch `feat-lane-shapes-reduce`; benchmarks 3a27df10, Core 3e69b6f7 +
      07a3e9d5, Generator 9288df44 + 06fe2a78 + 9772ee76, tests 15510673 + f89f0ab5, plans: this entry; not merged):
      Min / Max folds of plain reductions by a tree of halves (`LaneKernel.MinAcross` / `MaxAcross`, one body per
      width), no stack store left in the Bounds walks (base 18 at 512 bits, 9 at 256); the emitted masked kept loop's
      512-bit selects under `kandw` with the compare and the word's lanes written inline (23 -> 20 instructions, no
      `vpmovm2d` / `vpternlogd`); the paired kept walk takes its odd vector first and has no loop after the pairs, so
      the SSE4.1 walk's running row stays in a register (34 -> 32 instructions, no stack access); the tail's compare
      twice stays (the JIT does not CSE a block that cold; a mask local is a vector). Two regressions found and fixed:
      TileTally's Cell under SSE4.1 (+9-14 %: the folds' inlinees took the job to the JIT's 512 locals, its loop's
      `Vector128.Count` left a call; the fold written out in one body) and KernelBenchmark's Spread taking the inlined
      walk past the runner's locals (a fold counts four lane operations). A/B (`$S/shapes24/ab/cmp*.txt`, three rounds
      at the three settings): Spread / Tally / BoundsParallel at 1,000 rows 33-57 % faster at default widths, Bounds
      at 10,000 15-19 %, TileTally's Cell under SSE 7-11 %, MaskedKept's vector form 12-16 % (level by spread); no row
      slower, 0 B. Gate green (Release build 0 warnings; full suite net10.0 / net11.0 5,970
      passed each; the vector classes, TileTests, ReduceTests, BattleServerTests, LocalityTests under the four settings on
      both runtimes; inlining.sh of six classes at default and `DOTNET_EnableAVX512=0`; agents.sh; docs check) (lane-kernel.md "Shape 24").
      **Shape 25, shape 22's follow-ups** (branch `feat-lane-shapes-words`; benchmarks 422ce50d, Generator f61d2da7 +
      3937a2ee + 55748dcc + 2c6bd855, Core 715c6d33 + a570b79e, tests 5b2c4740 + f91f3513 + 63e1a018, plans: this entry;
      not merged): the 4 stores before the whole-word test were the inline tail's call per row (refs, row count, pass
      live across it), now `__Rest` out of line (4-byte lanes only where 256-bit vectors run: under SSE the call on
      nearly every word cost 9-23 %, HolesGenerated; narrow lane kernels at every width: inline, a byte walk's index got
      a frame home in some processes, SignedHolesVector 8-14 %); the table's spill was `StampWord`'s null check and
      tick load for untracked types (the type tested at the call) and the by-value table of `RowWords` / `MaskedRun`
      (by `in`): Wake's masked word 101 -> 91 instructions, frame accesses 19 -> 10 at 512 bits, 23 -> 13 at 256;
      Bulk reads no filter word for a table whose rows all pass, RowWords otherwise. Pairs through RowWords level at
      every setting, not shipped (words read once per table and pass). A/B (`$S/shapes25/ab/cmp*.txt`, three rounds,
      the three settings): Bulk 8-28 % faster, FlagLanes Bool / EnumHolesVector 4-16 %, MaskedNarrow under AVX2
      9-13 %, PairFilter 40,000 / 3 under AVX2 11-13 %; no row slower in the form shipped, 0 B. Gate green (Release
      build 0 warnings; full suite net10.0 / net11.0 5,972 passed each; the vector, Masked, Bulk, Pair classes under the
      four settings on both runtimes; inlining.sh of five classes at default and `DOTNET_EnableAVX512=0`; agents.sh)
      (lane-kernel.md "Shape 25").
      **Shape 26, shape 21's follow-ups** (branch `feat-lane-shapes-bytes`; Generator 1b537873 + 4145601b + 62e73992 +
      c7eea12e + 93cc0322, Core 666f9413 + 0aaf3705 + 402688e7 + 0388c80b + 591886a1, tests 1cebd5a0 + 3fd73070 +
      0230e158, benchmarks c2a55839, docs 7c21ec75 + fb6e573b, plans: this entry; not merged): K9 (masks combined in k
      registers, the bool as bytes) not built: port 5 binds it and the tree alike at 6.0 cycles on Icelake, a win on Zen
      4 only; a bool read after its write is the written bytes' comparison (Echo on the kernel, `w256` 5-9 % faster);
      unsigned narrow compares under AVX512VL walk the trees at 256 and 128 bits (`UnsignedForms1` / `2`, `MostlyUnsigned`;
      signed and equality steps keep the vectors: Steady 8.5-13.5 % slower with the trees) and Lane256 / Lane128's
      SubtractWhere* select under the k mask: `vpmovm2*` at `w256` Calm 44 -> 0, Wake 72 -> 0, Brighten 28 -> 0; mask
      locals kept in their lanes (`MasksInTheirLanes`), but Rage's masked words keep their loops (`CastOperations`: on
      the kernel 7-13 % faster at 512 bits, 6-13 % slower at 256, the runner's work per word); kept selects under
      `LaneKernel.Passing` (SignedHolesVector under AVX2 7-9 % faster); the walk's column refs read once
      (`ColumnLocals`). A/B (`$S/shapes26/ab/cmp6.txt`, three rounds, the four settings): Calm, Brighten, Cycle at
      `w256` 8-17 % faster; no row slower in the form shipped, 0 B. Gate green (Release build 0 warnings; full suite net10.0 / net11.0 5,973 passed each; the vector
      classes under the five settings on both runtimes; inlining.sh of three classes at three settings; agents.sh) (lane-kernel.md "Shape 26").
      **Shape 27, the constants and masks the walks rebuild** (branch `feat-lane-shapes-consts`; Generator d3cf3278,
      tests 368c80e9, docs 6682d8b2, plans: this entry; not merged): a structural change's mask written into its ballot
      and a masked word's passing lanes anded as bits after it (`MarkBits`: MarkNarrow's `vpmovm2*` 29 -> 18, its masked
      512-bit loop 29 -> 25 instructions, 7.5 -> 5.4 cycles; 3-6 % faster at the default widths); a narrow `++`'s one
      spelled as a literal's (Echo's two constants of 01h one). Not built, causes recorded: the same bits in two lane types
      and 4-byte all-ones constants (no benchmark walk carries one); NegativeNarrow's rebroadcasts and `LanesOf`'s table
      (the masked runner's word loop, where the JIT hoists nothing; uniforms measured level in shape 19). A/B
      (`$S/shapes27/ab/cmp.txt`, three rounds, the four settings): no row slower, 0 B. Gate green (Release build 0
      warnings; full suite net10.0 / net11.0 5,980 passed each; the vector classes under the five settings on both
      runtimes; inlining.sh of three classes at three settings; agents.sh) (lane-kernel.md "Shape 27").
      **Shape 28, the masked runner's work per word** (branch `feat-lane-shapes-runner`; Core d8de55cc, a42c9212,
      Generator dc7abb55, db85a5f0, tests 11802607, docs 62abbaef, plans: this entry; not merged): a whole masked word
      walked at the widest width alone (`WholeWord1` / `2` / `8`, the 4-byte `RunMasked`): at 256 bits the word loop
      83 -> 70 instructions, Rage's masked words on the kernel (`CastOperations` deleted) -4.4 to -7.4 % against base's
      emitted loops at `w256`, Rage -7.5 to -9.8 % at the default widths; a mark's masked skip tests the word's bits
      (`SkipByBits`: MarkNarrow 5-20 % faster at every setting). Not built, causes recorded: constants across the word
      loop (the JIT's LICM declines the inlinee's defs, `JitConstCSE=3` changes nothing); the decider and flip (one
      flip load per word left, off the chain); the byte-lane index spill under SSE (dynamic PGO's per-process block
      weights steer LSRA: five processes, five listings; with `TieredPGO=0` five identical). A/B (`$S/shapes28/ab/cmp.txt`,
      three rounds, the four settings): no row slower, 0 B. Gate: lane-kernel.md "Shape 28".
      **Shape 29, the follow-ups on compares, selects and folds** (branch `feat-lane-shapes-selects`; Core 58851363,
      Generator 6b9089f9, 1333ab8b, tests abc9f896, 2e38b876, tools 6f154c3e, 0677a674, 4704daa3, docs 66cf4422, plans:
      this entry; Core 77bc1cfd + 044d4d0f built and dropped by 329e6424; not merged): a select tree's `|` of two
      equalities is one `SelectEqualEither` (`korw` and one blend at 512 bits: Grade, level); a widened field's Min / Max
      folds both halves in one tree (TileTally's cell job under SSE no longer at the JIT's 512 locals, level);
      `loopbound.py` takes the JIT's `vpcmpgtub` / `vpcmpfalseub` spellings and skips listings torn by two threads. Not
      built, causes recorded: the odd vector's compare twice (dynamic PGO's rare block, CSE declines it); the masked kept
      row's `kandw` twice (lowered per select after CSE; an int-typed blend changed nothing); the 256-bit selects as
      variable blends under AVX2 (measured: Cycle 5-9 % faster, LowestVector 5-15 % slower: this machine is a Granite
      Rapids, whose `vpblendvb` is 3 uops of latency 3); Rage's 256-bit round trip (not the loop's bound, today's form the
      fastest of three by llvm-mca; `min != a` folds back into a k compare). A/B (`$S/shapes29/ab*/cmp.txt`): the head
      shipped level at def, avx2 and sse, 0 B. Gate: lane-kernel.md "Shape 29".
      **Shape 30, a whole value's masked words** (branch `feat-lane-shapes-30`; Core 9286be8a, Generator dedded95 +
      340925ff, tests 2c6190aa + 4a194336 + 80019c4b, docs 98366415, plans: this entry; not merged): the census of the
      "Next:" list (523 jobs, `$S/shapes30/census-base.tsv`) put G4 first: the masked words of a whole value
      (`Code.FlatOnly`) ran the method row by row. They take the flat loop now where a row is a power of two of lanes
      (`SystemGenerator.MaskedFlat`): a vector of one row or part of one skips on its row's bit and stores as computed, a
      vector of two rows (Vector512, 8 int lanes a row) skips on their bits and keeps its stores under
      `Interleaved.RowLanes32In512` built in the select (`vpminsd {k1}`; as a mask local it was a vector, `vpmovm2d` and
      `vptestmd`). Found on the way: masked-word tests that disable components never reach a word of passing and failing
      rows (the row moves to its `Disabled<T>` table): WholeValueTests passed a throwing masked loop; its holes and
      LaneKernelTests' are removals now (tests/AGENTS.md, audit-vector-loops). A/B (`$S/shapes30/ab/cmp.txt`, three
      rounds, the four settings): RecomputeHolesGenerated 1,000 35-62 % faster at every setting, 100,000 under SSE4.1
      4-24 %; no row slower, 0 B. Gate green (Release build 0 warnings; full suite net10.0 / net11.0 6,127 passed each;
      the vector classes under the five settings on both runtimes; inlining.sh of three classes at four settings;
      agents.sh) (lane-kernel.md "Shape 30").
      **Shape 31, masked words' reductions folded once per table** (branch `feat-lane-shapes-31`; benchmarks 81c07758,
      Core 1a891980 + 33287e8d, Generator 7d383372, 98bf8830, ee9c6610, 0c208107, 801b5b7d, 007664b5, 62f58b35, tests
      f9b2dc16, 89a54a0e, d15cd5cd, 0961165d, aad057d7, b9dbab53, 56812676, e0a5f3f9, docs 19c06a8d, 7c7c3f27, 62a6ad05,
      c334c75d, 0fc49454, plans: this entry; not merged): `IForEachMasked.FoldWords`, called by `MaskedRuns` before a
      table's or chunk's first word and after its last; a masked word's reductions of several accumulators or a Min /
      Max (not a kept row: a whole run between words would win a tie; not one sum: its fold costs what carrying does)
      start each word at the identity and combine into the lanes of `__Carried`, the thread's object of the job's type,
      with one operation of the fold's, folded once per table (a fused walk folds its members'). Tried and dropped on the
      way, each with its cause: the lanes in the job's fields (the pass's `new` zeroed 512 bytes: a 37-row pass 2-5 ns
      slower), in `[ThreadStatic]` statics (boxed, a helper call per word), taken on the first word (the call spilled
      the word loop's index), carried through the loop (a float Min / Max chained the table: SpreadHoles 15 % slower
      at 256 bits). A/B (`$S/shapes31/ab/cmp.txt`, three rounds, the four settings): SpreadHoles 7-58 % faster at every
      setting, TallyHoles 4-18 % at the default widths and without AVX-512, no row slower in the head's text, 0 B.
      Gate green (Release build 0 warnings; full suite net10.0 / net11.0; the vector classes under the five settings
      on both runtimes; inlining.sh of five classes at four settings, base's report; agents.sh) (lane-kernel.md
      "Shape 31").
      **Shape 32, a vector type's equality, skipped stores, masked stores, a spread beside 2-4 fields** (branch
      `feat-lane-shapes-32`; Generator 34135790, e56b27f5, a07ded3a, 20909a31, 33ac1dab, 16f42c76, 950f0743, Core
      37e64efa + 25b077f6, benchmarks e1cca627, tests 8147915c, dc1555f5, 7e0e03ea, db981b7c, 02f51de9, 631a2d53,
      ee33b618, plans: this entry; not merged): a Vector2 / 3 / 4's `==` / `!=` is the and / or of its fields' compares
      (Sync and Same vector loops; whole runs at 512 bits alone, `Code.Whole512`, and below AVX-512 a pass of its own
      runs the method's own job); a method whose every write is under its last `if` skips a vector of rows none passes
      before its stores (`Code.Skip`, the emitted loops); a whole value written under a condition, several rows a
      Vector512 (Respawn), is stored under its select's mask by `Interleaved.StoreSelected` (a new public member, AVX-512
      alone); a row's value is spread beside 2 or 4 fields (Turn's whole runs, one `vpermd` a vector), its masked words on
      the interleaved step (`__MaskedLanes`). A/B (`$S/shapes32/ab/cmp.txt`, three rounds, the four settings):
      TurnGenerated 1,000 47-53 % faster at the 512 and 256-bit settings, 100,000 under SSE4.1 52-73 %; SyncHoles 1,000
      70 % and RespawnGenerated 100,000 17-30 % faster at the default widths; no row slower, 0 B (TurnHoles 1,000 under
      SSE4.1 +4 to +16 %, within base's spread of a loaded round: the masked runner's block order, the walk base's).
      Gate green (Release build 0 warnings; full suite net10.0 / net11.0 6,283 passed each; the vector classes under the
      five settings on both runtimes; inlining.sh of four classes at four settings, base's report; agents.sh)
      (lane-kernel.md "Shape 32").
      **Shape 33, the spread constant hoisted, the step's skip measured, a vector type's != compared as the rows lie**
      (branch `feat-lane-shapes-33`; Core 82fc1ce8, Generator 6d1b56b0, 7adbd312, benchmarks 99abe94a, tests b14a18d4,
      df9364ed, plans: this entry; not merged): the emitted flat loop reads its spread constant before the loop
      (`Interleaved.Rows` / `RowsIn512` take it; base reloaded it every vector), level; the lane kernel's skip built and
      reverted (ChangeTracking's sparse writes 15-30 % faster, Turn's random rows 23-397 % slower: a mispredicted branch
      a vector; owner-review.md, the pass-rate hint); a Vector2 / Vector4 `!=` of two whole columns (Sync) compared as
      the rows lie below AVX-512 (`Code.RowTest`: EqualsAll over 32 bytes, a block of rows untested from a vector that
      differs, 256 doubling, in the job's NoInlining `__Block`): SyncGenerated 1,000 19-29 % and SyncHoles 1,000 52-57 %
      faster with AVX2 and at 256 bits, Mirror (rows that always change, a new benchmark) level; TurnHoles under SSE4.1
      the masked runner's block order (a JIT layout). Gate green (Release build 0 warnings; full suite net10.0 / net11.0
      6,287 passed each; the vector classes under the five settings on both runtimes; inlining.sh of WholeValue at four
      settings, base's report; agents.sh) (lane-kernel.md "Shape 33").
      **Shape 34, the skip that tunes itself, and what a skipped vector does not load** (branch `feat-lane-shapes-34`,
      from d2c655b2; its commits, WIP ones included, are listed by `git log`; merged da24867e, gate mg77 green; ledger L53, no hint): a lane
      kernel step whose every write is under one comparison tests vectors until one passes, then runs a block untested
      (`LaneKernel.RunSkipping`, `ILaneSkips4.Passing`, from 1,024 vectors): ChangeTracking's sparse writes 19-35 %
      faster at the default widths, with AVX2 and at 256 bits, level under SSE4.1, Turn level; an emitted loop writing
      several lanes a row tests every vector before it loads the columns the mask does not read: PassRateBenchmark's Take
      71-88 % faster where 0.1 or 1 % of 100,000 rows pass; one writing one lane takes the blocks in whole runs and no
      test in masked words: Guard and GuardHoles 57-81 % faster where a tenth of 100,000 rows pass, with AVX2 and at 256
      bits. **One row slower**, accepted by the owner (L54): Guard, 10,000 rows of which 1 % pass, about
      6 % at the default widths and 12 % at 256 bits (base's test a vector on branches the predictor learns). Gate
      green (Release build 0 warnings; full suite net10.0 / net11.0; the vector classes under the four settings on both
      runtimes; inlining.sh, one deliberate call; agents.sh)
      (lane-kernel.md "Shape 34").
      **Shape 35, the row test's blocks of mixed rows on the vector loop** (branch `feat-lane-shapes-35`, from 0b524517;
      merged 8310ef02, gate mg78 green): below AVX-512 a vector type's `!=` of two whole columns
      samples its blocks of rows (`RowBlocks`) and runs the emitted loop where they mix: PassRateBenchmark's Differ and
      Follow (new: four lanes written) 59-85 % faster where half the rows differ, with AVX2 and at 256 bits; Sync 1,000
      23-44 % faster, Mirror level, no row slower. Fixes generated code that did not compile (such a `!=` in a method that
      also takes a `Maybe<T>`). Release build 0 warnings; full suite net10.0 / net11.0; the vector classes under the four
      settings on both runtimes; inlining.sh; agents.sh (lane-kernel.md "Shape 35").
      **Left** (lane-kernel.md "Shape 35", "Not built here", a cause each): nothing in reach that a benchmark here would
      show, but Guard 10,000 / 10 through state kept per query, not tried and accepted by the owner as it is (L54); the rest
      is JIT layout or lowering, other hardware (Skylake / Ice Lake, Zen, ARM64's `tbl`: owner-m4), or a fused group no
      benchmark has.
- [x] **`feat-lane1-core`** done: the rerun settled every item (C12-C18 below: C12 7df979e + 2877f4f, C16 fc0155e,
      C18 8e386d6 shipped; C13, C14, C15, C17 recorded in owner-review.md; C19 merged 6aac6012). The first run (from 3315196) was **lost with its container on 2026-11-09** before any
      push; only its interim reports survive. Rule since then: a lane hands back per item, each item is gated,
      merged and pushed before the next. What the lost run found (to rebuild or to record, not to re-research):
      - C11 dropped: both variants lose (Runner 1000 10.3 -> 16.4 us, ChunkSize Light 100k 18.1 -> 22.2 us,
        SumParallelReduce 6.0 -> 8.1 us): noise in "summed thread time x the last probe's ratio" sends passes to runs
        alone, and costs taken from runs alone cut light passes into fewer, longer chunks. One variant (base chunk
        sizing, probes alone decide) was never measured.
      - C12 keep: QueryTick 0.46-0.52x of base; untracked queries equal base's generated code. Rebuilt (C12 below).
      - C13 dropped: the Tier1 listing shows the walk state round-tripping through the stack per row in base and
        head; the id load is not on that chain, and the mode test lengthens the loop (QueryWrite 1.21x).
      - C14 keep: LateHoles Move2 0.79-0.84x, Move3 0.82-0.92x, Step 100k 0.86-0.89x, 0 B. Rebuilt: its masked half was
        already in base, the batch half a wash (C14 below).
      - C15 dropped: CleanupBenchmark 105.6 -> 133.5 us; the release pass tests all 10k rows' bits and every freed
        entity leaves a hole the pass end fills from the tail (destroy 53 -> 29 us, release 32 -> 76 us).
      - C16 unconfirmed: store step fine (FullCopy Grow 0.95-0.97x), ColdCreate PerEntity 1.14-1.33x on a noisy
        round; needs a quiet round and, if real, the cause (the explicit tail clear touching pages).
      - C17 not built: the cost is per visited row (21-37 ns), which a log still pays; the summary scan it would
        replace costs about 28 ns.
      - C18: Fibonacci top-half hashing under the dictionary's prime modulus put 600 lattice keys into 266 of 631
        buckets (LookupUnique 2.07x); folding the product's halves gives about 380. The fold was never measured.
      - C19: built (NativeColumns + NativeBlocks, `tools/native/mimalloc.sh` pinned to v2.1.7 / 8c532c32, CI on
        runner labels already in use: the package carries linux-x64's library, other runtimes keep the pinned heap);
        prototype 0.14-0.70x of pinned for allocate-fill-free; `GC.AddMemoryPressure` dropped (it starts gen2
        collections). Built on every runtime and measured: see the C19 item below.
- [x] **`feat-net11`** merged (70ec9ce9) (owner, 2026-11-14, ledger L14): `net11.0` beside `net10.0` in the package, tests, benchmarks,
      CI and docs; .NET 11's performance features tried one by one, each kept only as a measured win.
      Running on branch `feat-net11` (from e83188c). Package A (compatibility) handed back: both targets build at 0
      warnings and pass every test; two generator fixes .NET 11 needed (Kernel.Tables' `[..]`, DegreesToRadians as the
      runtime's vector form). Next: package B, the research list `docs/plans/designs/net11.md` (runtime-alone numbers,
      then B1 Unzip/Zip). Docs for the docs pass: docs-todos `feat-net11`. After the merges: rebuild the live demo
      (its hash covers Core's csproj).
      **Package S (owner, L16)**: the site shows both runtimes. `bench.json` gains a runtime dimension
      (`sync-benchmarks.ts` merges a report into its runtime's numbers and refuses only a mismatch within one
      runtime), the tables and charts show .NET 10 and .NET 11 side by side, `bench.sh --site` takes the runtime;
      CI's per-runtime jobs become a matrix (parallel), and a `workflow_dispatch` benchmark workflow runs
      `bench.sh --site` once per runtime as a matrix and uploads the reports for the sync. Package S handed back on branch
      `feat-net11`: done as described; open: the .NET 11 numbers themselves and where published numbers come from
      (docs-todos `feat-net11`). Package S2 (L17, L21, L22) and package B handed back: the site's numbers from the
      Benchmarks workflow (`tools/perf/sync-ci.sh`), .NET 11 as the headline runtime with .NET 10 as fallback,
      BenchmarkDotNet 0.15 made to run on .NET 11; net11.0 equals net10.0 within error on the headline worlds; no .NET
      11 API ships code (net11.md section 3). Open: the first CI `--site` run and its sync; D21's .NET 11 part.
- [x] **`feat-generated-text-2`** merged (packages A and B, 1d83f422; C-F through feat-lane-kernel) (owner, 2026-11-14, ledger L15): running on branch `feat-generated-text-2` (from
      b95fb459 + feat-ground-cells). **Package A handed back** (a-h and what a read of the output added): `Tidy` (the
      last pass of `Code.Aliased`) aliases every type a file names twice or more and drops the parentheses precedence
      does not need (the benchmark assembly's 16,999 method bodies IL-identical); Kernel / Loops: no temp before a
      store, `__passF` once per vector (not where it would split the job), single-use setup locals read in place, the
      first loop from 0, the schedule line's repeated hardware term, `AllBitsSet & m`, `var __m = __has1`, a write-only
      lane declared by its first write, `SetAll(default(T))` with no `v0` line, no `jN = new Job()` in fused jobs,
      `this.` only where a column ref shares the name. Benchmark project's generated files 5,048,414 -> 4,509,703 bytes,
      73,843 -> 77,236 lines (alias lines), 39,358 -> 18,687 `global::`; GeneratedTextTests corpus 12,310,172 ->
      11,532,883 bytes, `global::` 85,849 -> 17,810, parentheses 333 -> 0, identity copies 108 -> 40. FullOpts listings
      of 7 benchmark classes: 16 runners differ (instruction order, spills, the dropped `v0` store), BenchmarkDotNet
      decides (docs-todos `feat-generated-text-2`). A/B (two rounds, net10.0): runtime classes within noise; KernelBenchmark
      Share 10 % slower at 1,000 rows without `AllBitsSet` in the bail test, so that text is back (6 counted in
      GeneratedTextTests). GeneratorBenchmark Cold: the masked jobs translated twice more for the pass masks (+60 MB),
      fixed (PassMasks over the loops written once); then the alias passes made cheap (no regex, one buffer, collections
      per thread, one read per line): Cold 0.91-0.99x of base at 336 MB against 416 MB, the Edit rows level (0.85-1.11x
      across two rounds, both directions), Compile level at lower allocation. Merged claude/relaxed-ramanujan-j4j9k4 (e36302e4).
      **Package B handed back**: item i as the merge of an if / else's two writes of one lane (x = Select(m, a, b), a
      masked word selecting by __pass once; KernelBenchmark Step / StepHelpers / Holes / Halves 0.75-1.01x, two rounds,
      5 runners shorter in FullOpts, none longer); item p, aliases of one simple name qualified by the outer names that
      tell them apart (AliasTests), and no alias taking a __ name the user's code declares (Code.Reserved: a user type
      __Vec or __Heat broke the generated code before).
      **Package C (study) handed back**: docs/plans/designs/lane-kernel.md, the prototype in Core
      (VectorLoops/LaneKernel.cs) and LaneKernelBenchmark: one body per job over ILane<TSelf, T> (Lane512/256/128<T>),
      the 512 -> 256 -> 128 -> row chain in Core, bit for bit on every width setting; each width's walk a method of
      its own (the inliner's budget); flat jobs level, conditions and reductions not yet (the JIT's import-time forms
      and mask registers lost through a lane struct); 64-70 % less text. The owner decides the rollout.
      **Owner, L33**: roll the kernel out for flat jobs first (package D), keep researching the walk form and the
      reduction until each shape is level, then shape by shape (package F); fix today's 128-bit (SSE) path apart
      (package E).
      **Package D handed back on branch `feat-lane-kernel`** (from 06c8f7a9 + this branch): Core's LaneKernel
      (the typed form: ILane, Lane512/256/128, ILaneStep4, Run / RunFlat / RunMasked, hidden; the width and walk
      forms moved to benchmarks/.../LaneKernelStudy.cs); SystemGenerator.LaneStepOf decides the flat shape from
      Kernel.Code (src/EasyEcs.Generator/AGENTS.md, "The lane kernel's shape"; audit-vector-loops) and EmitLanes
      writes a __Lanes struct with one Step and Execute's LaneKernel call; every other shape keeps its loops. 24 of
      the benchmark project's 260 vector jobs take it; Integrate's job 4,304 -> 2,372 bytes, the project's generated
      files 4,522,249 -> 4,502,057, the GeneratedTextTests corpus 11,532,139 -> 11,524,667. Bit for bit under the
      four width settings (LaneKernelTests and the vector-loop test classes), full suite on both runtimes, AOT,
      inlining.sh 0. A/B (two rounds, base 06c8f7a9, scratchpad/kernelD/ab.sh): FragmentsIntegrate 1.10-1.25x (a
      NoInlining walk call per width on 5-20-row tables); fixed by one walk per run with the job by value (70d1651e,
      FragmentStudy level to 0.89x); the fix's A/B scratchpad/kernelD2/ab/ab.sh: the merge waits for it
      (only level or a win at 0 B with nothing slower ships). Details: lane-kernel.md "Package D", docs-todos
      `feat-lane-kernel`.
      Package E (open): today's generator's 128-bit path from what the kernel's SSE code shows.
      **Package F, form 1 handed back on branch `feat-lane-walk`** (rebased onto feat-lane-kernel eebe0b46, the walk
      once per run): uniforms. The step form's broadcast stayed in the loop because RyuJIT's hoisting declines a cheap
      tree once the loop's count of vector locals (lane-struct temporaries included) reaches the registers it assumes;
      every lane job is now its own walk (ILaneWalk4.Walk, its loop in the job, uniforms broadcast before it, read in
      Execute), inlined per width into D's one walk per run. 29 lane jobs in the benchmark project against 24. Its first
      A/B found HolesHaul 1.21-1.31x: a NoInlining call per masked word (spills, stack arguments, prologue around ~5
      vectors); masked words now inline their walks into the runner. The owner's reduction item (2026-11-16): the
      study's Tally 1.3-1.45x at 100,000 rows was the conditional sum blended instead of a masked add (the sum reached
      SelectEqual as an argument temporary); ILane.AddWhereEqual gives the emitted loop's instructions. Gate
      scratchpad/kernelF2/gate.sh; A/B scratchpad/kernelF2/ab.sh (base 70d1651e): ships only as level or a win at 0 B.
      Details: lane-kernel.md "Package F".
      Package F (open after form 1): a select under one comparison, Min / Max against constants, 8-byte lanes
      (ILaneWalk8), reductions, the masked walk's passing bits hoisted; each rolled out once level at 0 B.
      The original item: read the generated files of the GeneratedTextTests corpora, the samples and the
      benchmark worlds for redundancy (one value assigned to several locals, identity copies, unread locals and
      masks, repeated setup, `this.v0`, dead narrow temps: G17's rest in owner-review, now to do), remove each in the
      generator, add its count to GeneratedTextTests with a budget of 0; IL-changing ones proven level by Tier1 or
      BenchmarkDotNet.
      Read by hand on 2026-11-14 (the benchmark project's 836 generated files, 4,961,043 bytes, 72,648 lines):
      a. user types spelled in full: 20,708 `global::EasyEcs.Benchmark...` names = 1,006,406 bytes, a fifth of the
         text; a per-file alias per component / singleton type (`using __T1 = global::...Heat;`) as G14 did for
         the BCL names;
      b. attributes outside the alias block: 442 `[global::System.ComponentModel.EditorBrowsable(...Never)]`, the
         `UnsafeAccessor` lines, the explicit `IForEachBatch<...>.WriteMask` / `OneQuery` members;
      c. a temp then a copy: 149 `__c1_0 = __t0;` after `var __t0 = (...)`, then the store: store the expression;
      d. outer parentheses: 1,520 lines `= (expr);` and nested `((a + b) - c)` where precedence needs none;
      e. `As<int, float>(__pass)` spelled at every write of a masked loop (351 lines): one `__passF` per iteration;
      f. `ref readonly Pull __p3 = ref s3;` used once as `__p3.Value`: read `s3.Value`;
      g. `rows - i >=` / `lanes - i` in the first width's check, where `i` is the literal 0 above it;
      h. the `__loops` text's condition repeats `__Vec.IsHardwareAccelerated` in two of its three terms;
      i. not text only, measure: a masked loop selects by `__pass` at every write of a field
         (`__c1_0 = Select(m6 & pass, u7, c1); __c1_0 = Select(~m6 & pass, c1 + c2 * u8, c1);`): compute the
         writes unmasked (`Select(m6, u7, c1 + c2 * u8)`) and select by `__pass` once at the store, one select
         and no `& __pass` per extra write; KernelBenchmark's masked cases and StructuralLoop decide;
      j. the 512-bit and `Vector<T>` bodies are the same text with another prefix (the largest duplication, about
         half of every vector job): #172's "one body per width" needs a width-generic helper the JIT specializes;
         try it on one job, Tier1 equal or it stays.
      k. (owner, L28) one fallback scheme, 512 -> 256 -> 128 -> the method per row, for every vector loop: the
         width chosen on a machine by explicit widths (`Vector512`, else `Vector256`, else `Vector128`; ARM64 is the
         128-bit step) instead of a 512-bit body plus a `Vector<T>` body, and the rows a wider loop leaves run at
         the next width before the scalar tail (today up to 15 rows of a 16-lane loop run the method). Built on
         item j's one body per job (three instantiations of one text, not three texts); `Interleaved`'s loads and
         stores per width follow (feat-interleaved-256 is the 256-bit step's de-interleave). Measure: short
         tables (tails dominate: 1-63 rows), the headline worlds, Skylake-SP's case with
         `DOTNET_PreferredVectorBitWidth=256`, SSE-only with `DOTNET_EnableAVX=0`; the inliner budget (inlining.sh)
         and the generated bytes decide how many steps a job gets.
      m. read again by hand after package A (2026-11-15; benchmark project: 4,508,847 bytes, 77,226 lines): the
         alias header is now the longest part of a small file (22 `using` lines over a 100-line file; 6,740 `using`
         lines, 9 % of all lines). The BCL and EasyEcs aliases are the same in every file: write them once per
         project as `global using __V512 = ...;` in one generated file, keep per file only the aliases of its own
         component types. Check: no clash with a user's own `global using`, the IDE's cost of one more file,
         GeneratorBenchmark Edit rows level.
      n. `__c1_0 = __c1_0 + __c2_0;` then `StoreUnsafe(__c1_0, ...)` (305 lines `x = x op y;`): store the
         expression when the lane is not read again; a masked write likewise selects straight into the store.
      o. the flat and the masked `Execute` repeat the same preamble (column refs, `rows`, the element refs) and
         the per-row tail; with item l's kernel both go away, without it they could share one local function.
      p. (owner's question, 2026-11-15: "如果用了A.Position和B.Position会怎样") two types of one simple name in one
         file. Tidy.AliasOf today: the first met takes `__Position`, the second `__B_Position` (its outer name), a
         third or a closed generic over them a number (`__Span_Position2`): correct, but the reader cannot tell
         which is which. Make it symmetric: when a file names two types with one simple name, every one of them
         is qualified by as many outer names as tell them apart (`__A_Position`, `__B_Position`,
         `__Span_A_Position`), no numbers unless the full names differ only by arity. Tests: a system over
         `A.Position` and `B.Position` (both as parameters, in a filter, in a `Span<>` alias), nested types of one
         name in two outer types, a user type named like a BCL alias (`Vector`, `Unsafe`, `Span`), a type whose
         name starts with `__`; each compiles and the aliases read apart.
      q. left by package B's `Code.Reserved`: a public type named `__X` in a referenced assembly, and the fixed
         aliases a file always writes (`__ForEach`), can still be shadowed by a user's `__` type; read the
         referenced assemblies' `__` names once per compilation (cheap: the metadata names, cached per reference),
         and give `__ForEach` the same reservation; tests for both.
      k2. (owner, 2026-11-15) the platforms item k and the kernel of item l cover: x64, x86 (32-bit: the same SSE / AVX
         intrinsics, fewer registers; `nint` is 4 bytes), arm64 (AdvSimd, 128 bits; SVE not used: no hardware to
         measure) and arm32. On arm32 RyuJIT accelerates no vector type (`Vector128.IsHardwareAccelerated` is
         false), so the chain ends at the method per row there: the study confirms it on the runtime's own
         statement and the tests run the scalar path (`DOTNET_EnableHWIntrinsic=0` reproduces it on x64). CI tests
         x64 and arm64 today; whether x86 and arm32 get a CI job (Windows x86 on the standard runner, arm32 under
         emulation) is the owner's question once the kernel exists.
      k3. (owner, 2026-11-15) the 512-bit step is taken only where the runtime says it pays: `Vector512.IsHardwareAccelerated`
         is false on the CPUs that lower their clock for 512-bit work (Skylake-SP/X, Cascade Lake, Cooper Lake) and
         when `DOTNET_PreferredVectorBitWidth=256`; the kernel asks that, never `Avx512F.IsSupported`, so those
         machines start at 256 (feat-interleaved-256's two-source permutes serve them). The study states it in the
         design and tests both start widths.
      l2. (owner, 2026-11-15) the form the owner expects for item l: the width as a struct type argument
         (`where TLane : struct, ILane<TLane, T>` with static abstract operators and `Load` / `Store` / `Select` /
         `Count`), the job as a struct type argument too (`allows ref struct`), so each width is its own
         instantiation (value types are never shared-canonical), every call is direct (no interface or virtual
         dispatch) and inlinable (`AggressiveInlining`). The prototype proves exactly these three in the Tier1 listing
         of each width, plus the inliner budget of the runner that calls the kernel.
      l. (owner, L29) research: a generic, shared kernel instead of per-job loop text. Today every job carries its
         own drivers (the flat loop per width, the masked loop per width, the pass-mask loop, the tails), about 100
         lines around a body of a few lines. Design `docs/plans/designs/lane-kernel.md`:
         - Core holds the driver once: `LaneKernel.Run<TJob, ...>(ref job, columns, rows)` and its masked form choose
           the width (item k's chain), walk whole vectors, hand the rest to the next width, then call the method per
           row; a job implements one generic step, `Step<TLane>(...) where TLane : ILane<TLane>`, its body written
           once over a width-generic vector type whose operators forward to static abstract members (Core's own
           `Lane512<T>` / `Lane256<T>` / `Lane128<T>` wrappers over `Vector512/256/128<T>`), so the generated text is
           the body alone and reads like the method.
         - Questions the prototype answers: does the JIT specialize `Step<Lane512<float>>` to today's Tier1 code
           (struct type arguments get their own instantiation; static abstract calls on them inline) within the
           inliner's budget of the runner; are loads/stores of interleaved fields (`Interleaved.Load2..4`) expressible
           per width behind the same interface; do hoisted broadcasts (`__u1 = Create(0.5f)`) stay hoisted when they
           live in the job's step; does a structural mark, a reduction's accumulator and a `[Changed]` stamp fit
           the step's signature; NativeAOT (the AOT check) and generic virtual dispatch never appear.
         - Prototype on three jobs (a flat float job, a masked job with a condition, a reduction), Tier1 listings
           against today's, BenchmarkDotNet on their classes, generated bytes before and after. Rollout only where
           Tier1 is equal or better; a job shape that loses keeps its emitted loop, and the design says which.
      **Package E merged** (`feat-sse-path`): under `DOTNET_EnableAVX=0` SSE4.1's blend pins its mask to XMM0 and
         the register allocator spilled a value the loop carries around it in every iteration (a store-to-load
         chain; TallyGenerated 1.7x). A Vector<T> / Vector128 loop with one select selects through
         Interleaved.Select (three bitwise operations there, ConditionalSelect elsewhere); loops with several keep
         the blend (the xor form cost Gate, Grade, Clamp and the masked Step 8-24 %). A/B, two interleaved rounds
         (scratchpad/kernelE2): SSE4.1 25 rows faster (Tally, Cool, Brighten 40-60 %), 95 level, Move4Generated
         100k slower +8/+28 % (no select, its text is unchanged: noise at a memory-bound size, the same row at 1k
         is faster); default (AVX-512) 3 faster, 118 level; all 0 B. Details: lane-kernel.md "Package E".
- [x] **`feat-net10-only`** merged (c3976ef1) (owner, L25, L26): undo feat-net11's second target. Core, tests, AOT check, benchmarks,
      plugin, tools, samples and the template target `net10.0` only; `global.json` back to the .NET 10 SDK; CI and
      release install .NET 10 only (the per-runtime matrices go, the Benchmarks workflow runs one runtime);
      `bench.json` and the site back to one runtime, `sync-benchmarks --replace` and `tools/perf/sync-ci.sh` kept for
      L17; BenchmarkConfig's .NET 11 toolchain workaround and `--frameworks` go. Kept: Kernel.Tables' `table[..]` and
      the runtime's `DegreesToRadians` vector form (a .NET 11 project compiles and matches bit for bit), `net11.md` as
      the record of what was measured, a decision record in docs-todos. Docs and instructions say ".NET 10 and later".
      **Amended by L27**: the unit-test project keeps `net10.0;net11.0` (it references the net10.0 library from
      both), global.json stays on the SDK that builds both, and CI's test job is a matrix over the two runtimes;
      nothing else targets or installs .NET 11 (benchmarks, AOT, samples, tools, template, release).
      Handed back on branch `feat-net10-only`: done as described, with L27 (global.json on SDK 11.0.100; the unit
      tests on both runtimes, CI's x64 test job a matrix over them); the site's numbers still come from CI (L17).
- [x] **`feat-interleaved-256`** merged (313cc807) (found by feat-net11's B1): a two-source permute (`vpermt2ps`,
      `Avx512F.VL.PermuteVar8x32x2`) in `Interleaved`'s 256-bit loads and stores, behind `Avx512F.VL`: the path x64
      AVX-512 machines run by default (`Vector<T>` stays 256 bits there), 4 shuffles a pair of fields today. Both
      runtimes. Proof: KernelBenchmark's interleaved cases, the headline worlds, Tier1; DOTNET_EnableAVX512=0 unchanged.
      Handed back on branch `feat-interleaved-256`: Load2 / Store2 and the 4-byte Load4 / Store4 take the permutes;
      the path runs only where Vector512 is not accelerated (Skylake-SP / X, Cascade Lake, Cooper Lake by default, or
      DOTNET_PreferredVectorBitWidth=256), so x64 machines from Ice Lake on keep their Vector512 loops. Load3 and the
      8-byte Load4 keep their forms (llvm-mca: no better). Numbers and listings in docs-todos.
- [x] **`fix-allocation-tests-warmup`** merged (66c77787) handed back on its branch (causes, fix and proof in docs-todos): JIT compiles in
      the window (`Allocations.Steady`), a Scratch list made late, a test frame that leaked links, and a core fix (a
      merging parallel pair pass cut by count). The item as it was: 0 B tests that fail once in many full-suite runs on a loaded machine and
      never alone: `AllocationTests.ParallelReductionsScratchAndLookupsDoNotAllocate` (net11.0, AVX-512 off, gate of
      70ec9ce9) and `NeighborTests.APassOverListsAllocatesNothingOnceWarm` (net10.0, 336 B, lane 1's gate). Suspected:
      a fixed warm-up count loses the race with tier-up (OSR / Tier1 of a job compiling inside the measured window)
      when other processes hold the cores. Find the allocation's source first (an EventListener on the JIT and GC
      allocation ticks in the failing window, or `DOTNET_TieredCompilation` settings to reproduce: `TC_BackgroundWorkerTimeoutMs`,
      a busy machine), then fix the cause: warm up until N consecutive updates allocate nothing and the JIT has
      compiled nothing new, in one helper (`Allocations.WarmUp`) every 0 B test uses. Also: `HugePagesTests` goes
      Inconclusive without a free 2 MiB page (the count of tests then differs by one): expected, say so in tests/AGENTS.md.
- [x] **`chunk-floor-by-bytes`** merged (f9bbd674) (owner, L31, L32): `MergedChunkRows` = max(floor, NextPowerOfTwo(rows) / 64), the floor
      from bytes: at least `MinChunkBytes` (a constant, measured: try 16 KB, 32 KB, 64 KB) of the columns the pass
      reads and writes, as rows = NextPowerOfTwo(MinChunkBytes / bytesPerRow), at least 64; a pair pass's bytes per
      row times its cluster's neighbour count (data, not machine). Needs the pass's bytes per row in the runner
      (the generated job knows its columns: a static `RowBytes`). Proof: the merging `[ForEach]` rows of
      ReduceBenchmark / EmitBenchmark and PairsBenchmark.GeneratedParallelResult level with the per-kind floors at
      every size, 0 B, results bit-identical across thread counts (a test at 1, 2 and 8 threads).
      **Running** on branch `chunk-floor-by-bytes` (built: core 437a00d1, generator 816b9f98, tests eef12a88;
      `MinChunkBytes` = 32 KB until the A/B picks; a hand-written job's `RowBytes` defaults to its type arguments' sizes,
      a hand-written pair job's to 0, one word). Full suite green on net10.0 and net11.0 but the new pair test's first
      build (fixed in eef12a88). The A/B (base a1977453 against 16 / 32 / 64 KB, two rounds, each side from its own root)
      and GeneratorBenchmark Cold / Edit* (base against head) run from the scratchpad scripts `floorbytes/run.sh`,
      `genbench.sh`, compared by `compare.py`; first round: 16 KB slower at 100,000 rows (chunks of 2,048 rows of an
      8-byte Spot: 49 chunks against 16), faster at 10,000.
      **A/B result:** 3-repeat interleaved --dev screens at 32 KB (49 chunks at 100,000 Spots) against base a1977453: level (not slower beyond both error bars in 2 of 3 repeats; EmitParallel 10,000 11.2-11.9 us against 13.7-14.9, 100,000 48.9-68.5 us against 49.0-65.2, LowestVector 1,000 to 1,000,000 rows level, 0 B everywhere), so `MinChunkBytes` stays 32 KB and `MergedChunks` 64; 32 KB with `MergedChunks` = 16 and 64 KB were also level.
- [x] **`fix-no-simd-structural`** (from f9bbd674; merged 2026-11-16, 41c6aa3b): under `DOTNET_EnableHWIntrinsic=0` a lambda pass changing
      structure through a generated writer (`e.SetDaze(round)`) threw from the frozen gate: `LambdaPass.IsStable` saw
      only bound calls, the generator cannot bind another generator's writers, so the `Rows` job hardware without
      vectors runs carried `INoStructuralChanges`. Fix: `Symbols.UnboundEntityWriter` (the name rule of
      `GeneratedRead`) in `LambdaPass.IsStable`; test `ALambdaPassChangingStructureRowByRowRunsUnfrozen` (scalar on any
      hardware, failed before the fix). `TheScheduleNamesEachMethodsLoop` expects "; rows on this hardware" where the
      machine has neither width. Gate from the scratchpad `nosimd/gate.sh`; branch not merged.
- [x] **`perf-align-prefetch`** (owner asked 2026-11-16: "simd 有没有考虑内存对齐和 prefetch"), closed 2026-11-19 on
      branch `perf-align-prefetch` (from 1a91ea47; not merged). Results, numbers and causes: microarch.md,
      "perf-align-prefetch". What held already: unmanaged columns start row 0 on a line (`Archetype.Aligned`), runs and
      chunks on 64-row words, so whole runs load whole lines (Tier1 listings, 12 and 24-byte rows included); sequential
      reads are the hardware prefetcher's. **Shipped (c)** (041e40b2, tests b1590ed7): a masked word's spans start on
      the cache line of its first passing row, not on the row (every 512-bit load of the word was split across two
      lines): default job, four rounds against base, Halves 100k 0.82-0.88, 1k 0.90-1.02; Move2Gaps 1k 0.88-0.93;
      LateHoles Move2 / Move3 100k 0.88-0.98; LateHoles Move2 1k 1.04 / 1.06 then 0.98 / 1.01 (not slower in every
      round); Move2Gaps 100k slower in two of six rounds (base StdDev to 8 %). `IForEachMasked.Execute` no longer says
      bit 0 is set (reference regenerated, 5a9f84f1). **Dropped (a)**, prefetching the next small table's columns: in
      the L2 every form slower (1.06-1.65; loads without the prefetch as slow: the next table's metadata chase costs),
      gated past the L2 slower both rounds (TablePrefetch 16,384 Integrate 1.147 / 1.083, Move2 1.112 / 1.079);
      `TablePrefetchBenchmark` (29e10bb6) kept as the evidence. **Dropped (b)**, prefetching the next page's first line
      per column: level to slower at 4M and 16M rows (0.98-1.11 but one 0.76). Gate: tests net10.0 and net11.0 4577
      passed each (2 skipped); ApiDocs: no new problem (World.ReserveBuffers' stale zh entry is from before). Docs:
      docs-todos "perf-align-prefetch".
- [x] **`feat-ground-layer`** (owner, L19; L34) merged (f2546f3b) (branch head 9d4500a2 + this Plans commit, from
      d398864f): `Layer<TCell, TTile, TLayer>` (TLayer : ILayer, a static Index) beside a `Cell<TCell, Ground<TTile>>`,
      its layer exchanged alone (`Tile.ExchangeLayer`) and read as one more stream of the row's vector loop; EECS115 for a
      layer it cannot read (another tile, past its layers, no ground cell); EECS073 for two layers of the same cells (the
      thread's one texture of them; its message now names the cells, not a Tile<> of the Layer's arguments). Code fix:
      not built (owner-review.md). TileGroundLayerBenchmark (32 x 32 chunks of 16 x 16 x 8, stone in the top layer slowing
      the warmth; us, 0 B everywhere; Hand (Tile by value, ExchangeHalo(7, 7), Load128) / Cell / Off): 1 thread 1,199 /
      772 / 1,295; 4 threads 442 / 307 / 413: the cell at 0.64x / 0.70x of the walk by hand. Gate: 0 warnings; tests
      net10.0 + net11.0 4410 (2 skipped) with the new EECS073 case after its fix (ViewTests.APassThroughAViewAllocatesNothing
      failed once in the full run, a compile in its window; it passes alone, the branch touches no view code); tiles,
      layers and their analyzer and generator tests under AVX=0 and HWIntrinsic=0 (163 each, both runtimes); ApiDocs 0
      problems (the reference left for the docs pass); agents 0 problems. Docs: docs-todos "feat-ground-layer".
- [x] **`feat-ground-cells`** merged 2026-11-14. (inner-loops leftover (a), from fc26ea4): the first run was lost the same way before
      reporting; `Cell<TCell, Ground<TTile>>` already ran through the cell pass (no core or
      generator change was needed: the shape is any ITileShape); proved by TileTests.Cells.cs (2a12b41: a cross stepping
      the ground in place, bit for bit against the whole ground, SimdMode.Off and the column walk by hand, also with
      AVX-512 and AVX off; a box blur; 0 B). EECS103 v2 extended (d77b4f2, tests de0a617): a `ref Tile` stepped by a walk of
      `Columns(lanes)` and `col.Store` as the cell step (`out TCell`), only when its value is +0 on blank cells; a
      `Ground<TTile>`'s literal width read from TTile. TileGroundBenchmark (1daf18e; Ground<Chunk> of 16 x 16 x 8 chunks
      stepped in place, us, 0 B everywhere; Cell / Hand512 (Columns(16), Load512) / Hand (Columns(4), Load128) / Off):
      Cross 1 thread 32: 421 / 442 / 1,218 / 623; 512: 198 / 214 / 402 / 239 ms; 4 threads 32: 247 / 262 / 611 / 335;
      512: 78.7 / 81.2 / 156 / 94.3 ms. Box 1 thread 32: 401 / 491 / 505 / 742; 512: 221 / 240 / 274 / 276 ms; 4 threads
      32: 271 / 301 / 302 / 381; 512: 84.2 / 96.8 / 90.9 / 96.6 ms. The cell is at or below every hand-written walk in all
      eight (Cross against Hand512 within the error, about 10 % on this shared machine). Head against base is the same code:
      the branch changes no generator or core path the pass runs (only the analyzer). VoxelServer has no
      `Ground<TTile>` (its Ground is a [Tile] of its own) and its scent step is a Gauss-Seidel scan, not a stencil the
      form covers: nothing rewritten. Not built (owner-review.md): a ground cell sampling a layer of its 3D tile (a
      public form for the owner). Docs: docs-todos "feat-ground-cells".
- [x] **`feat-lane5-renames`** merged 2026-11-08: R1-R6 (tests 4237 + 1 skipped: R4 deleted 17, R3 added 3; DocCheck 28 at
      base and head). Left: the internal `World.ChunkRows(...)` and `PairHalves.ChunkRows` follow `MaxChunkSize` as
      `ChunkSize`, after feat-lane1-core merges (it edits World.Parallel.cs).
- [x] **`feat-restructure`** merged 2026-11-08 (Finish 1b, D142): the four projects in concern folders, `tools/perf/`,
      `tools/docs/`, `docs/plans/designs/` and `owner/`; tests 4251 passed, 1 skipped, as the base.
- [x] **`feat-lane4-generator`** merged 2026-11-08 (2025276): G1-G4, G6, G9, G10, G12-G14, G16, G19, wide masked words,
      EECS133.
- [x] **`feat-inner-loops`** merged 2026-11-08 (head fda40ab: WP1, WP4, WP5b (b), WP6b, WP6c, WP7 FireDamage and the
      Sunlit / InWater split, WP8 (e), (f), (h), (d) committed, `Vector2/3/4.Clamp` as a vector loop: ClampVector
      4.1-5.6x, 0 B; gate: 0 warnings, tests in three modes, DocCheck, ApiDocs, agents, VoxelServer; ViewBenchmark Lambda
      90.6 -> 24.5 us at 100k, the other rows equal). What is left runs on **`feat-inner-loops-rest`** (from fda40ab):
      (d)'s measurement, lambda fusion, (b), (g) without Clamp, WP8's rest (Dig, Gone, Play), the demo's batch Move,
      then (a). **feat-inner-loops-rest merged 2026-11-08**: (d) the blank fill kept (TileLayers 1 thread 701 vs
      764 µs, 4 threads 292 vs 351); lambda fusion (LambdaFusion Fused / Apart 0.51 at 1M, 0.48 at 1M parallel, 0.58 at
      8M parallel, equal at 10k); (g) masked words in parallel chunks, Maybe<T> in parallel and of byte / short lanes,
      masked words of narrow lanes, narrow structural marks, Pow under FloatMode.Fast (VectorForms, head against base,
      µs: MaskedParallel 16.5 vs 85, MaybeParallel 14.6 vs 107, MaskedNarrow 18.8 vs 106, MaybeNarrow 9.4 vs 188,
      MarkNarrow 19.0 vs 204, Pow 265 vs 673); the demo's batch Move. Dropped with causes in owner-review.md: (b) masked
      AVX-512 tails (the helper's call), Atan2 / Asin (D127), wide rows' masked words (halos files); Dig / Gone
      inherent. Left: (a) a `Columns<TTile>` cell after the halos merge; the demo bundle rebuild. The original item follows. (`inner-loops.md`; Kernel*.cs, SystemGenerator.Loops/Elements/Cells/Lambdas.cs,
      LambdaPass.cs, HandSimd.cs, the analyzer's Lambdas / Views / Forms areas). 25 commits past f9faa23: WP1 lanes and
      unrolling, EECS099 for two parameters, counted sums as popcount, lambda + structural, lambda + view, WP4's
      `ParallelFor` lambda over a buffer (aef32bb, LightLambda / HeavyLambda). Left on it: WP4's rest (then the
      `audit-vector-loops` line "a ParallelFor job's Execute is compiled only in lambda form"), WP6b (EECS103 v2: tile
      `Load128` -> cell form) and WP6c (v3: `VectorN.Create(span.Slice(i, n))` -> plain loop), each with its code fix;
      WP8 (fixable-reason audit: scalar methods without a Warning in samples, benchmarks, templates, demo, fences;
      `generator.md` "WP8" lists the candidates: `--x`, a singleton field written, narrow integer division by a
      constant, lane sizes that differ); lambda passes fused (Fusion.cs, SystemGenerator.Fusion.cs); and the extra
      items:
      a. a cell method over a `Ground<TTile>` tile (was "a `Columns<TTile>` cell", inner-loops.md WP5): `feat-ground-cells`;
      b. masked AVX-512 tails for element loops (inner-loops.md section 6: try where runs are mostly tail);
      c. WP7: HeightMap done; FireDamage per row (drop the `#pragma EECS103`, Zombies.cs:193), TileBenchmark cell
         cases, and the demo: the owner chose (2026-11-07) to rewrite `MovementBatchSystem.Move` (and
         `DragBatchSystem`) in the plain form; the page then compares the generated loop with `SimdMode.Off`
         (docs-todos "Sweep 2026-11-07"); D132 / D133 drafts and D77's rewrite are in docs-todos;
      d. the ranged blank fill (one fill per gap run, not `SpanHelpers.Fill` per gap) with WP5b (5): VoxelServer's
         `Flow.cs` as cells, shipped only when not slower than as written (1.62-1.77 against 1.41-1.46 ms before);
      e. EECS055's "a bool among N fields" reason fixable with the split fix (`analyzer.md` 1d, Kernel.cs:704-705;
         a method using only the other fields gets the used-fields split);
      f. one shared wide permute table (Kernel.Wide.cs `Table` memoized: `generated-text.md` 5's duplicate tables,
         `copy-asm.md` 7's table CSE, Move3 18 against 12 table loads per vector);
      g. the roadmap's vector-loop forms (D90): masked words in parallel methods (a `ForEachMaskedParallel` runner),
         `Maybe<T>` in parallel methods and with narrow lanes, masked words of narrow lanes and of wide rows,
         Atan2 / Asin / Pow lowerings, `Vector2.Clamp` (`generator.md` 8); each ships only where it measures faster;
      h. `Interleaved.LoadTail`'s `Tail<T>.Rows` created in ThreadSetup, not lazily (docs-todos "fix-parallel-alloc").
      At its merge: `Kernel.Unrolled.cs` (deleted at f9faa23) must not come back (`generator.md` 11).
- [x] **`feat-generated-members`** (Finish 1a; `finish-scan.md` Report 1, names approved 2026-11-07; PartGenerator.cs,
      Parts.cs, Declarations.cs, Tile.cs, EasyEcsAnalyzer.Parts / Tiles.cs, the code fixes): `[Tile]` writing
      `ITile<TKey>`, the shape and `Beside`, `Beside` inferred from an `int` key or `X` / `Z` (/ `Y`) members, an Error
      for a 2D key named `(X, Y)`; `[UniqueKey(SlotsPerAxis = N)]` writing `Slots` / `SlotOf` (its doc comment says the
      slots wrap); `[MinBy]` / `[MaxBy]` in the scalar form (doc comments and EECS064's message contrast them with
      `[Min]` / `[Max]`); their rules (Info + fix for a hand-written `Beside` / shape, EECS068 extended to `[Tile]`,
      Info + fix for hand `Slots` / `SlotOf`, an Error for a non-power-of-two, EECS064 / EECS065's fix for MinBy);
      the EECS086 `GeneratedFor` fix (resets matched by type, not by name: `analyzer.md` 5); caching assertions and
      GeneratorBenchmark.
      Merged (6528999): `[Tile]` and the inferred `Beside` (EECS124-125),
      `[UniqueKey(SlotsPerAxis = N)]` (EECS126-127), `[MinBy]` / `[MaxBy]` with the scalar loop (EECS064 / EECS065 /
      EECS068 extended, EECS055's reason exact), EECS086's resets matched by GeneratedFor, BattleServer's `Battle` an
      `[Accumulate]` total and `Weakest` a `[MinBy]`; its docs are the "feat-generated-members" section of `docs-todos.md`.
      Numbers (a shared, busy machine): BattleServerBenchmark Tick 100k base 3.963 / 3.827 ms, head 3.860 / 3.952 ms
      (a wash, 0 B); ReduceBenchmark Lowest generated against hand-written swaps the lead between two runs (1k: 537 vs
      864 ns, then 845 vs 650 ns; 1M: 301 vs 314 us, then 253 vs 311 us; 100k: generated behind both times, 32.6 vs
      27.9 and 32.2 vs 24.6 us, errors 5-7 us), 0 B. Researched: the two forms are the same code. The generated
      Identity / Combine are the hand-written text, the two structs have the same fields in the same order, and the
      jobs the generator writes differ only in their names (diffed with the names normalized). `tools/perf/inlining.sh
      ReduceBenchmark`: every job inlined. The optimized listings (DOTNET_JitDisasm under tools/perf/Inlining, FullOpts) of
      the benchmark method, `ForEachBatchParallel` and `ForEachBatchRuns` for each job: 0 lines differ once names and
      addresses are normalized (227, 1191 and 710 bytes each). A run under the exclusive lock with `--launchCount 3`:
      1k 631 vs 717 ns, 10k 6.12 vs 5.45 us, 100k 35.3 +- 5.7 vs 32.6 +- 6.6 us, 1M 282 vs 346 us, every pair within
      its error, the lead swapping. What was left was the 4-thread pass's spread on a machine whose other cores ran
      other agents' work (the lock orders only the processes that take it).
      - [x] **MinBy vector form** (done in feat-lane4-generator, Lane 4 G9; the kept row's pre-check is gone, 064ebf8; `finish-scan.md` 5): per lane a compare and a select
        of every carried field, the lanes folded left to right so a tie keeps the earlier row (bit for bit on any
        thread count), then BattleServer's `FindWeakest` drops `SimdMode.Off`. Until then `Parts.KeptRowReason` gives
        EECS055 its reason before `Kernel.Vectorize` runs (SystemGenerator.ForEachModel.VectorLoop and
        EasyEcsAnalyzer.Performance.AnalyzeVectorLoop): replace that pre-check with the vector form. Also: lambda passes
        (SystemGenerator.Lambdas.cs) do not get the pre-check, so a lambda reducing into a `[MinBy]` type reports
        Kernel's own reason; and for a record's positional key Kernel.Reduced reports a property reason before the
        kept row. The proof: `ReduceBenchmark.LowestGenerated` against `LowestHandWritten` (same class).
- [x] **`feat-later-halos`** merged 2026-11-08 (head 4287251): push halos built and measured, the rings dropped (pull
      was faster: a kept ring holds the bytes the exchange copies, and finding what changed costs a scan per pass); what
      ships keeps each tile's neighbor ids per method and world (TileNeighborCache: TileExchange 0.62-0.78, TileActive
      0.61-0.85, TileStencil 0.85-0.93, TileLayers 1 thread 0.91-0.98, 4 threads within noise, 0 B). #160: 8-byte wide
      rows on AVX-512 and an AVX2 form, both for heavy math only (KernelBenchmark Dive 0.85 under AVX512=0, 0.48-0.64 on
      AVX-512; Ledger keeps its rows). Docs to-dos: docs-todos "feat-later-halos". Open: none.

## Lanes (not started)

### Lane 1: core (src/EasyEcs.Core runtime; the query enumerator templates of ArityGenerator.cs) — 20 items

Starts now; items touching `TileSteps.cs` or `Pairs.cs` wait for feat-later-halos. C12 / C13 / C14 edit
ArityGenerator.cs: not beside lane 4's generated-text steps.

- [x] **C0. Re-measure the stale bench.json rows before any A/B** (`perf.md` §0 and §2): SparseBenchmark
      PassOverTheFew (fixed by fa2770f the same day), TileStencil Blur9 / Laplacian, ParallelFor Light, Reduce
      Sum / Mass, Emit 10k, ParallelQueryComparison (then `tools/perf/inlining.sh` and jitdisasm of `Waypoints.Steer`'s
      job if still behind Arch / Friflo), OperationBenchmark EntityBatch (batch form slower than its own per-row form:
      count runs per pass, read the batch job), SingleEntityBenchmark Structural + Filtered (`--launchCount 6`).
      Proof: the numbers; a case still losing becomes its own item here.
      **Done 2026-11-16** (scratchpad c0, a clean copy: BDN refuses duplicate csproj files under `.claude/worktrees`).
      The machine read ~0.8x of bench.json across the board, so ratios inside a class count. Fixed since bench.json:
      Sparse PassOverTheFew (23x, now 1.08x QueryTheFew), TileStencil Blur9_Tile (0.89x Hand), Reduce Sum (0.16-0.38x),
      Emit 10k (0.79x serial, was 1.23x), ParallelQueryComparison (first, ahead of Friflo / Arch), EntityBatch (1.48x
      faster than per-row, level with Friflo), SingleEntity Structural (0.92-1.09, inside RatioSD 0.10-0.21). Still
      losing, each an item below: C0a-C0d.
- [x] **C0a. ParallelFor LightParallelFor at 10k is 1.36x serial** (5.6 vs 4.1 us), and its lambda form LightLambda
      is 1.64 us: find why the struct form costs 3.4x the lambda form at 10k (and 1.8x at 100k). Opus.
      **Done (perf-c0ab, 0c031d9a).** Re-measured on 940dd466: 5.69 / 4.18 us (1.36x), LightLambda 2.01 us. Two causes.
      (1) Dynamic PGO devirtualized `ParallelWork.Run` at the runner's call sites and inlined the job there; inlined into
      `RunChunks`' one-chunk branch (inside its try / finally) the job's loop reloaded its two constants from memory at
      every element (9 instructions against 7, three loads against one): 1.35x its serial loop, in a process whose
      first calls were one chunk (a probe alternating chunk sizes in one process: 5.6 us against 3.95 serial; 4.0-4.3
      once a two-chunk call had come first). `RunItem` (NoInlining, no handler) is now the runner's one call of an
      item: PGO devirtualizes `Run` there and calls `Execute`, compiled as alone. A/B (default job, two interleaved
      rounds, base / head): LightParallelFor 10k 4.84 / 4.03, 5.79 / 3.82 us, 100k 31.9 / 25.3, 32.3 / 25.8; LightLambda
      10k 1.89 / 1.65, 1.97 / 1.74; ChunkSize, ParallelPass, ParallelRunner, ParallelSystems, BattleServer and TileStencil
      (two extra rounds for Blur9_Hand at 4 threads, 0.97 / 0.96) no row slower, 0 B. (2) What is left between the two
      forms is the job: LightJob's `Light` is a scalar loop (0.42 ns per element) and the lambda's job the vector loop
      (0.19 ns); at 10k both run on the caller alone (the runner finds helpers never pay: a run with them 13-17 us).
      EECS133 rewrites such a job as the lambda pass, but not this one: its Execute calls a helper holding the loop
      (a possible extension of EECS133, not done). Seen on the way: a measured cost near the 5 us floor flips the pass
      between one chunk and two (9,792 + 208 rows) run alone; with `RunItem` both cost the serial loop.
- [x] **C0b. Laplacian_Tile at Side 32 is 1.10x Hand (1 thread) and 1.16x (4 threads)**; Laplacian_Cell beats Hand
      (371 / 252 us). Find the Tile form's extra cost against Blur9_Tile, which beats Hand; or teach EECS116 to
      point the tile method to its cell form. Opus.
      **Done (perf-c0ab).** Re-measured on 940dd466: 546 / 475 us (1.15x) at 1 thread, 311 / 271 (1.15x) at 4. Cause
      (Tier1 listing of WaveSystem.Step): each intercepted load computed `(uint)(dx + r)`, dx a temp of `x + k` (the
      interceptor used dx in both branches, so the inliner spilled it): a 32-bit add and a zero extension per load
      (`lea eax,[rdi+k]; add eax,2`), 26 instructions per column of the Laplacian's 13 loads, while the hand form folds
      each offset into the load's displacement. Fix (TileLoads): a loop from 0 or later takes its column back out of dx
      once (`int x = dx - k`), and `Column` adds x zero-extended plus `k + r` in 64 bits: every load of a column is
      `[base + 4*x + disp]` off one index (Blur9_Tile's 9 loads share one register too). A first form (two nested
      `Unsafe.Add`, and the local kept for k = 0) grew the interceptors past the stencil method's inline budget:
      `TileRows.MoveNext` and `MemoryMarshal.GetReference` stayed calls, Laplacian_Tile 1.18 / 1.02 (1 thread) and 1.10
      / 1.24 (4 threads) slower, dropped; the shipped form writes k = 0 without the local and checks a loop with a
      numeric bound through `Fits` over the first and last column the generator works out (less code than `Covers`),
      and every call of the method is inlined again (116 inlinees). A/B head (Core change only) / head + TileLoads, six
      interleaved default-job rounds: Laplacian_Tile 1 thread 0.894, 0.993, 0.885, 0.950, 0.960, 0.990, 4 threads
      0.918, 0.947, 0.941, 0.954, 1.080, 1.003; no row slower in every round, 0 B; the controls of unchanged code moved
      as much (Laplacian_Hand 0.86-1.10). What is left against Hand (about 1.05x at 1 thread): the exchange of the halo
      per tile and the store's row index read back from the stack each column. The cell form is the answer and needs no
      new rule: EECS103 v2 (HandStencil) already reports such a tile method with its cell rewrite (Laplacian_Cell 350-410
      us, 0.8x Hand); EECS116 stays about the second buffer.
- [x] **C0c. MassParallelReduce at 1k / 10k is 1.12x / 1.06x MassSerialRef**: the parallel pass should fall back to
      the serial form below its break-even, as Sum does; and Mass has no serial Reduce row to compare. Sonnet for the
      row, Opus for the threshold.
      **Done (perf-c0cd: 983754c8 the MassSerialReduce row, 5e3a41f4 Core, ee65351f Tests).** Re-measured on 92848d60
      (default job, two interleaved rounds): MassParallelReduce 1k 619 / 552 ns against MassSerialRef 539 / 511. Sum
      did not fall back either: its serial Reduce is the vector loop (SumSerialReduce 63 ns at 1k, SumSerialRef 288),
      and SumParallelReduce was 84 / 93 ns, 1.35x its serial form; the comparison with the ref rows hid it. Cause: a
      pass that merges (Reduce<T>, Emit<T>) is cut by count, at least MinChunkBytes (32 KB) of its columns a chunk,
      so 1,000 rows (8 KB of Spot, 4 KB of Score) are one chunk, yet the pass made the whole cut: WorkOf, Cut's chunk
      arrays, RunChunks, a virtual Run on a copy of the job, MergeInto, Release (about 60 ns of a 540 ns float sum,
      20 ns of a 64 ns vector sum). Fix: SmallPass takes the chunk size; a merging pass works out its count cut first
      (MergedChunkRows over the tables, handed to Cut so it is computed once) and rows inside one block of it run as
      that chunk on the calling thread, the same partial from Identity (the same bits; the ≤ 64-row case did this
      already). A/B head / head + Core: MassParallelReduce 1k 589 / 521, 540 / 513 (MassSerialReduce 505, 498);
      SumParallelReduce 1k 85 / 69, 86 / 66 (SumSerialReduce 65, 64); SumParallelGenerated 0.78, 0.77; Accumulate
      Parallel 1k 107 / 84, 106 / 84; Lowest* 1k 0.82-0.96; Bounds 1k 0.94-0.97; passes of several chunks,
      ChunkSize, ParallelPass, ParallelRunner, Emit, Accumulate and BattleServer no row slower in both rounds beyond
      the class's noise, 0 B. SumSerialReduce 1M (serial, code unchanged) read 1.34 / 1.34, bimodal per process
      (111-160 against 166-238 us): six launches a side, twice, read it 0.77 / 0.87. At 10k (Mass: 3 chunks of 4,096
      rows, the runner settled alone) the pass is 1.00-1.07x its serial form; Sum (2 chunks) still 1.33x: C0f.
- [x] **C0d. Possible regressions to settle in a quiet round**: EmitSerial +25% at 10k and 100k (small StdDev),
      ComponentThenScan 100k +15%, the DotNetParallelFor baselines +8-27% (machine). A/B against the commit of
      bench.json's rows first; a real one becomes its own item.
      **Done (perf-c0cd).** bench.json's rows of these classes come from 2ef8d8fd ("benchmark numbers of the full run",
      code of fa2770f7, 2026-10-23); A/B of that commit (renamed rows mapped: ForParallelBenchmark ->
      ParallelForBenchmark, *ParallelFor -> *DotNetParallelFor) against 92848d60, default job, interleaved rounds,
      base / head ratios. EmitSerial 10k 1.05, 1.03, 1.03, 0.92, 0.81, 0.98; 100k 1.00, 1.16, 1.02, 0.99, 1.07, 1.24:
      no regression. The DotNetParallelFor baselines (the same BCL code on both sides) 0.78-1.53 in both directions
      across rows and rounds: the machine, as noted. ComponentThenScan 10k is faster (0.53-0.73); 100k 1.09, 1.02,
      1.13, 0.89, 1.32, 1.27: split into its two passes (PendingOnly / CollectOnly added to both copies), the parallel
      pass is level (0.95, 1.11, 0.97) and the serial scan 1.00, 1.17, 1.09, while the parts sum to about 124 us
      against 200-270 us whole: the case is dominated by the scan pulling the rows the parallel pass's helpers just
      wrote from their cores, which moves with where the chunks ran: C0g. Seen on the way (not in this item):
      contended per-row jobs on the runner are 4-13x slower at 1k-10k than at bench.json's commit: C0e.
- [x] **C0e. A parallel pass of contended rows stays wide**: MassParallelInterlocked 1k 8.3x / 10.4x of 2ef8d8fd,
      BoundsParallelLock 1k 13.4x / 8.4x, EmitBenchmark.ConcurrentQueue 10k 3.2x / 6.0x, InterlockedCursor 100k 1.6x /
      1.9x (these are users' hand-written forms, but the runner makes them worse than one thread). Cause (a probe of
      MassParallelInterlocked reading the work's fields): at 10k the rows' measured cost is 233-285 ns contended
      against 9.3 ns alone, so the cost cut (e3021f2e) makes 79 chunks, and `ParallelWork.Beats` keeps the helpers because
      a wide run (about 600 us) beats the items' summed thread time of that same run (about 2,400 us), which the
      contention inflates; a run alone (about 95 us) is never measured again. At 1k the probe settled alone (2 chunks,
      9.8 us), BenchmarkDotNet's processes did not. Fix to try: compare a wide run with the last measured run alone
      (and probe alone now and then while wide), and take the rows' cost from runs alone only. Proof: ReduceBenchmark
      and EmitBenchmark's contended rows, ParallelRunner, ChunkSize, ParallelPass, BattleServer. Opus.
      **Done (perf-c0e-c11, with C11).** The cause as found: `Beats` compared a wide run only with the items' summed
      thread time of that run, which contention inflates as much as it slows the run, and nothing measured a run alone
      while wide. Fix (`ParallelWork.Wide` / `Took` / `Pays`): while wide, one run in a period runs alone (the first
      after four runs with helpers, the first run uncounted as cold; then 16 to 1,024 runs apart, doubling while helpers
      keep winning), and helpers stay only while they beat D22's rule and are not a quarter slower than that run alone.
      A work a run alone moved alone keeps that test at its probes with helpers; a work D22's rule moved alone comes
      back by D22's rule alone. A/B (default job, base bf5c8460 / head; rounds 5-6 alternated order, 7-8 six launches):
      MassParallelInterlocked 1k 129.4 / 9.7, 123.1 / 10.6 us; 10k 1,198 / 99, 1,597 / 101 us; 1M 153 / 9.5, 127 / 9.6 ms;
      BoundsParallelLock 1k 204 / 17.1, 243 / 18.1 us, 100k 16.2 / 1.68, 17.4 / 1.78 ms; SumParallelInterlocked 10k 292 /
      49.6, 333 / 49.1 us; EmitBenchmark.ConcurrentQueue 10k 2,495 / 110, 2,221 / 113 us, 100k 21.2 / 1.16, 16.5 / 1.08
      ms; InterlockedCursor 10k 714 / 36.3, 517 / 36.4 us, 100k 5.53 / 0.40, 6.16 / 0.39 ms (0.04x to 0.21x in every
      round, 0 B): each now costs what its job costs on one thread. No other row of the proof classes slower than
      max(3 %, its spread over the eight base runs) in every round (scratchpad bar.py): the machine (a shared VM) moves
      parallel rows of 100,000 rows 20-40 % between processes, base against base, and untouched rows (the DotNet
      Parallel.For baselines, serial passes) read 1.1-1.4x slower in whole rounds; the three rows past the bar after
      rounds 5-6 (Emit ThenRead 100k, Bounds HandWritten / Reduce 100k) read 0.96-1.05 at six launches. Two variants
      measured and dropped on the way, with their causes from counters in the work (scratchpad probes): (v2) the
      alone test in both directions without a margin: ChunkSize Light 100k 1.39-1.41x, the work settled alone at its
      early probe and its probes with helpers right after runs alone (20-22 us against 15 steady: the rows move back
      out of the caller's cache) never won; (v3) a quarter's margin both ways: ChunkSize Heavy 1k-10k 1.03-1.34x, a
      work D22's rule moved alone (as base does, 0-25 times a process) stayed alone up to a tenth of its runs, its
      probes paying more than the quarter for the move. Cost of the probes: a run alone right after wide runs takes
      2-4x a steady run alone (ParallelSystems 220-370 against 147 us), one per 1,024 runs, about 0.3 % of a wide work.
- [x] **C0f. A merging pass of a few chunks still costs its cut**: SumParallelReduce 10k 702 ns against
      SumSerialReduce 505 (2 chunks of 8,192 rows, the runner settled alone): Cut, the runner's claim and two clock
      reads, a job copy and the vector loop's prologue and folds per chunk. Tried in perf-c0cd: running the chunks of a
      work settled alone in RunChunks without the runner (FreezeAlone, no ParallelPasses count, no claim): Sum 10k 0.96 /
      0.96, Mass 10k 0.91 / 1.02, but HeavyParallelFor 10k 1.19 / 1.17 and PairsBenchmark.GeneratedParallel 10k Sparse
      1.13 / 1.20 slower in both rounds, a work that runs wide; dropped before its cause was found (read RunChunks'
      and the runner's Tier1 listings in both builds: the extra branch and call in RunChunks may have changed what PGO
      inlines there, C0a's lesson): `ParallelWork.StaysAlone` consumed Wide's choice in RunChunks and left a probe for the
      runner's Wide. Opus.
      **Done (perf-c0f: 88fb2e90 Core, 9418fb71 Generator, cc9a3fdf Tests).** perf-c0cd's slowdowns were not the branch:
      rebuilt on 1db4c20f (v1: the alone path out of line in RunChunks), PairsBenchmark.GeneratedParallel 10k Sparse
      read 1.53 at one launch, then 1.22 and 1.01 at six; HeavyParallelFor 10k 0.79 and 0.89. A probe counting the
      runner's choices showed those works wide (1,998 of 2,000 runs; 2 probes alone), so they never took the new path,
      and their time per tick moves 95-160 us between processes in both builds alike. The Tier1 RunChunks of both
      builds inlines the whole runner (TryRunChunks, TryRun, Run: about 1,200 lines), with the same calls and inlinees;
      only the spin-wait's block layout differs, and its size varies 1.5-3.5 KB per process in base alone. Two causes
      found on the way. (1) Going around the runner only saved 5 % (Sum 10k 0.94 / 0.95): the run alone's two clock
      reads are a P/Invoke each, about 50 ns. (2) The alone path written inline in the generated ForEach*Parallel
      method made BoundsParallelGenerated 1k (a one-chunk pass, its path untouched) 1.20 / 1.18: the method grew (4,168
      to 10,609 bytes in one process); out of line it is level (1.00 / 1.01). Fix: the pass decides before it cuts
      (`work.Alone && work.RanAlone(...)`, NoInlining; `ParallelWork.StaysAlone` leaves a probe in `Pending` for the
      runner's Wide), and Cut with `alone` walks the same chunks running each as it is cut on a copy of the job merged
      as it ends (same chunks, same order: the same bits); RunChunks unchanged. Wide times a settled run alone one in 8
      after the first 8. A/B (default job; rows past the screen at six launches, order alternated): SumParallelReduce
      10k 685 / 600, 704 / 623 ns (0.87, 0.88; serial 505), SumParallelGenerated 10k 0.88, 0.83, 0.85, 0.90;
      LowestVector 10k 0.90 / 0.81, BoundsParallelGenerated 10k 0.89 / 0.94, SystemDispatch ParallelStage 0.81 / 0.84;
      0 B. No row of the 13 proof classes (C0e's) slower in every round: the full run's flags were the untouched
      controls (the DotNet Parallel.For rows, Serial, MassSerialRef, ParallelSystems False,False: head runs in a slower
      stretch of the machine) and rows level at six launches (ChunkSize Light / Heavy 100k 1.11 / 0.87, 1.21 / 0.83;
      Emit rows, BoundsParallelGenerated 1M 0.87 / 1.11, HeavyLambda 10k bimodal 11 or 15 us on both sides).
      SumParallelGenerated 100k read 1.17-1.33 in five rounds, then level in eight alternated six-launch runs (pairs
      0.98, 1.22, 1.02, 0.89) and with counters in BDN (4,977 / 5,233 against 5,259 / 5,150): a wide work (more than
      99 % of runs) whose wide and alone costs (4.5, 5.7 us) are close. What is left of Sum 10k past its serial pass
      (about 100 ns): Match, SmallPass's walk, Cut's per-table filters and two chunk walks.
- [x] **C0g. ComponentThenScan 100k and its serial scan**: the parallel pass writes PendingHit on the helpers' cores
      and the serial scan then reads every line from them (parts 36 + 88 us, whole 200-270 us); CollectOnly alone
      1.00 / 1.17 / 1.09 of 2ef8d8fd. Settle CollectOnly in more rounds (a real slowdown of the serial row walk becomes
      the item), and measure what the scan pays for lines another core wrote (a chunk order kept per core across passes
      would leave them where the next pass reads them). Sonnet for the rounds.
      **Done (perf-c0g): no slowdown, no code change; the cause is not who wrote the lines.** PendingOnly / CollectOnly
      are now rows of EmitBenchmark. (1) CollectOnly, 2ef8d8fd / head 6aac6012 (C19 in), default job, four rounds in
      alternated order: 100k 0.99, 0.98, 0.96, 0.96; 10k 1.02, 0.98, 1.01, 1.07: the serial row walk did not slow down.
      ComponentThenScan 100k 0.87, 0.94, 0.95, 0.81 and 10k 0.69-0.86, PendingOnly 100k 0.63-0.69: head is faster.
      (2) A probe of the case (scratch driver, the counters inside the runner, medians past 4 s of tier-up) splits the
      whole tick at head: pass 55-60 us (17-23 us alone), scan 101-108 us (45 us alone). The scan pays the same 105-112
      us when the caller runs the pass itself serially: its 1.2 MB of PendingHit rows plus the 600 KB list outgrow the
      caller's 2 MiB L2 once any pass has touched the 1.6 MB of Attack and Aim, and it reads them at one core's
      bandwidth from outside its L2, whether the L3 or another core holds them. No chunk order changes that: the
      reader is one core. The pass pays 30-35 us of its excess for the scan's length: the helpers spin 100 us
      (Workers.SpinTicks, D125), the scan takes 105 us, so every tick wakes parked helpers; with a 1 ms spin the pass
      drops to 32-35 us in the whole tick (D125 measured that trade: longer spins cost CPU per tick and the battle
      server a few percent). (3) The chunk order kept per core (one cursor per participant, a helper thread's number
      fixing its share, then stealing the others' in turn; TBB's affinity partitioner, D125's "Considered") cut chunk
      moves from 10.6 to 4.3 of 16 per run (1.9 with the long spin) but left the whole tick level (pass 57 / 56 us).
      A/B head / affinity, default job, two rounds alternated: wins where a light pass's share fits a core's L2 and
      the pass runs again (PendingOnly 100k 0.79, 0.82; ChunkSize Light 100k 0.82, 0.81; Light 1k 0.94, 0.90), losses
      in both rounds past max(3 %, spread) where rows are heavy or uneven (ChunkSize Heavy 1k 1.13, 1.10; Uneven 1k
      1.08, 1.05; Uneven 1M 1.07, 1.04; PendingOnly 10k 1.05, 1.04; ParallelPass Tick 1.27, 1.05), ComponentThenScan
      100k 1.14 / 0.81: D125's verdict again, not shipped. A variant keeping shares only for passes moving at least 4
      bytes per ns of a row's measured time whose rows outgrow half an L2 and fit one per thread was built (scratchpad
      homes-gated.patch, not committed) and its rounds were cut off before a result: it is the one open idea, worth a
      round on a quiet machine before anyone retries this; the rest of the gap is the hardware (one core's bandwidth)
      and D125's spin trade.

- [x] **C1. `RemoveTypes` roots the removed types** (`core.md` §1): `_orderRequests`, `_tileSteps`, `PairState`'s
      clusters and lists, `_columnSpares` survive `ForgetTypes`; `Mentions` ignores `_orderRequests`, so a reused bit
      can get another type's `RowOrder`. Files: World.Order.cs, World.Types.cs, TileSteps.cs (after halos), Pairs.cs,
      Archetype.cs. Proof: `UnloadTests` with an ordered component, a pair method and a tile method (the
      `WeakReference` dies), a reused bit gets its own order. **Done: fix-core-lane1 did all but `_tileSteps`; fix-c1-tile-steps made ForgetTypes drop the `_tileSteps` entries of the doomed types and added a tile method to `UnloadTests.OrdersAndPairStatesOfAPluginLetItUnload`.**
- [x] **C2. `PairState` keeps a record per table forever, found by a linear scan** (`core.md` §5): drop entries of
      tables no longer matched, on `TrimExcess` / `RemoveTypes` (shared with C1); a slot per table instead of the scan.
      Files: Pairs.cs. Proof: a `NeighborTests` case cycling 100 `GroupBy` values; NeighborBenchmark with 64 groups.
- [x] **C3. Bulk walks bump `StorageVersion` when nothing moved** (`core.md` §2): `WalkDown` (World.Bulk.cs:171)
      bumps only when a word op flipped presence. Proof: a `SnapshotTests` case (the second `Capture(into)` after a
      `SetAll` stays incremental); a `SetAll` + `Capture(into)` per tick benchmark, 0 B.
- [x] **C4. The free-id list not sized to the initial capacity** (`core.md` §3): `_freeIds = new int[Meta.Length]`,
      `Math.Max(free, Meta.Length)` in `Restore`. Files: World.cs, World.Snapshots.cs. Proof: a 0 B test destroying
      1,000 of a reserved default world, and after a `Restore`.
- [x] **C5. Key reservations for a missing index add up without bound** (`core.md` §4): keep the largest, reset in
      `RemoveTypes` and `TrimExcess`. Files: World.Indexes.cs. Proof: `Allocations.Of` around the first index after
      100 `Reserve(prefab, 1000)`.
- [x] **C6. `Reserve(prefab, count)` takes a negative count and overflows** (`core.md` §6): throw like
      `ReserveBuffers`, compute in `long`. Files: World.cs. Proof: `Assert.Throws`; changelog Fixes line (docs pass).
- [x] **C7. `World.Entities` yields dead handles after the records grow** (`core.md` §7): read `_world.Meta` in
      `MoveNext`. Files: World.cs. Proof: a test creating past capacity in the loop, then destroying ahead.
      The first fix cost a range check per id (Introspection.Entities 18.6 -> 19.6 and 18.9 -> 20.4 us); 7177680 walks
      the records unchecked (they only grow): base 19.94 / 19.35 us, head 18.96 / 18.76 us, 0 B.
- [x] **C8. `Dispose` does not return buffer lists to their pools** (`core.md` §8): `ReleaseBuffers` per table.
      Files: World.Systems.cs, World.Archetypes.cs. Proof: 0 B first writes in the next world.
- [x] **C9. ThreadSetup's step list never shrinks** (`core.md` §9): compact in `Forget`. Files: Workers.cs. Proof:
      `WorkersTests`, 50 load / unload cycles bounded.
- [x] **C10. `EmitPool` allocates under its spin gate** (`core.md` §10): allocate after leaving it. Files: Emit.cs.
      Proof: the Emit 0 B tests.
- [x] **C11. P1: helpers chosen on inflated work** (`perf.md` P1): a probe run alone every period while wide,
      `perItem` learned from alone runs; P1b: a merge pass under the floor runs its 16 chunks on the caller. Files:
      World.Parallel.cs. Proof: ParallelFor, Reduce, ChunkRows, Emit, ParallelPass, ParallelRunner, ParallelSystems,
      SystemDispatch, PairsBenchmark GeneratedParallel, TileActive Sparse 4 threads, BattleServer, WorldSimulation,
      MultiWorld (`--launchCount 6` for the parallel classes); a decision record extending D22 / D130.
      **Done (perf-c0e-c11, one change with C0e; numbers there).** The probe alone while wide shipped. `perItem` learned
      from runs alone only was not shipped, for a cause found: the only runs alone of a work that stays wide are its
      probes, which run right after wide runs and pay for pulling the rows into the caller's cache (2-4x a steady run
      alone, above), so they would inflate the cost cut the other way, and the lost run's numbers of that variant
      (light passes cut into fewer, longer chunks) stand; a work that moves alone learns its cost from its runs alone
      already (`Took` feeds `Cost` from them), so the contended rows' inflated cut (79 chunks at 10k) decays once alone.
      P1b is covered: a merging pass whose rows fit one chunk of its count cut runs uncut on the caller (perf-c0cd's
      `SmallPass`); one of a few chunks under the floor goes to the runner, which settles it alone after its first runs
      (RunAlone: the chunks in order on the caller), and what that still costs is the cut itself: C0f.
- [x] **C12. P3: a query over tracked components stamps without a call per row** (`perf.md` P3). Files:
      ArityGenerator.cs (enumerator template), Query.cs. Proof: ChangeTrackingBenchmark QueryTick / Tick,
      MicroBenchmarks QueryIterate / QueryWrite (controls), tests of `[Changed<T>]` after a loop (full, break,
      structural change). **Done** (feat-lane1-core rerun, 7df979e + 2877f4f): stamping ahead was refused (a loop that
      breaks would report rows nobody touched); the exact form keeps a ref to each tracked component's ticks and stores
      the visited row's tick inline, a call only per word for the summaries, so the rows stamped are the rows visited,
      each before the body sees it. Against 0ac2281, default job, two rounds, net10.0, 0 B: QueryTick 100k Written 10
      base 353 / 415 us, head 220 / 206 us; Written 1,000 475 / 452 against 257 / 278 us; the Changed = true cases and
      Tick level (891 / 884 against 846 / 915 ns; 67.3 / 71.5 against 70.0 / 67.6 us); controls level: ToggleComponent
      112 / 122 against 109 / 123 us, QueryIterate 24.4 / 26.1 against 25.5 / 26.2 us, QueryIterate3 5.41 / 5.36
      against 5.19 / 5.00 us, QueryWrite 13.7 / 12.5 against 13.8 / 13.8 us (untracked: the Tier1 loop the same, the
      listings apart only in the cold path's registers, 886 / 890 bytes; a `--dev` pair read base 13.96, head 11.42).
- [x] **C13. P4: the query enumerator skips the id load and tombstone test on tables without holes** (`perf.md` P4),
      one branch with C12. Proof: MicroBenchmarks Query*, ToggleComponent, SparseBenchmark QueryTheFew; Tier1 listing.
      **Dropped** (owner-review.md, the lost run's cause: the walk's state round-trips through the stack per row).
- [x] **C14. The frame split of `World.Masked` / `Batches`** (#157's last row: the per-table preamble apart from the
      loop; ceiling about 5 ns of a 20 ns system): jitdisasm of `Masked` on Plain first. Files: ArityGenerator.cs
      templates. Proof: SystemDispatchBenchmark, the #157 classes; keep or record. **Not shipped** (feat-lane1-core
      rerun, 69b493b, owner-review.md): the masked half is 42b8e9d, already in base (the lost run measured from before it);
      the batch half (`TestedRuns` out of line) a wash at 0 B (CycleHolesScalar 1,000 base 5,533 / 5,973 ns, head
      5,660 / 5,978 ns; OptionalScalar 100,000 152 / 146 against 139 / 141 us); LateHoles' Tier1 code the same on both
      sides (`Masked` 2,126 bytes each), its head reading slower only under load 5-13.
- [x] **C15. P5: a retired entity flips bits in place** (`perf.md` P5): rows of a cleanup mask created in the table
      with the `Retired` column. Files: World.cs, World.Archetypes.cs, World.Indexes.cs; D57 updated. Proof:
      CleanupBenchmark (106 -> ~60 us), DestroyLogBenchmark, a `Without<Retired>` reader case, the headline worlds equal.
      **Dropped** (owner-review.md: 105.6 -> 133.5 us, the release pass tests every row and fills every hole).
- [x] **C16. P6: unsized resizes uninitialized** (`perf.md` P6), after `[PageFaultDiagnoser]` and Tier1 of `Resize`
      show the clear costs. Files: ComponentInfo.cs, Archetype.cs. Proof: ColdCreateComparison PerEntity,
      MicroBenchmarks CreateAddDestroy, PageFaultBenchmark Grow, FullCopyBenchmark Grow.
      **Done** (perf-c16, fc0155e + 0368469). Measured first: Grow 1M allocates 104 MB and faults 14 MB a op (the
      rest is memory the GC hands out again and zeroes inside `GC.AllocateNewArray`, not in the Tier1 listing, which
      shows the allocation and a `MEMCPY`: 335 bytes); ColdCreate PerEntity faults 3.3-4 MB of 8-10 MB. Cause of the lost
      run's ColdCreate 1.14-1.33x: the GC zeroes only reused memory and leaves fresh pages untouched, so a plain clear of
      the whole tail (the first form, rebuilt here) writes pages a zeroed allocation never touches: round a, no row
      faster, ColdCreate PerEntity 2/3 and Reserved 2/3 1.08-1.23 in both rounds (an attribution round then moved base
      itself 26 %). Fix: `HugePages.Clear` zeroes the tail's resident 4 KiB pages and drops the untouched ones
      (`mincore`, `MADV_DONTNEED`; a plain clear under 64 KiB); entity rows, presence bits and summaries too. A/B of that
      form (four rounds alternated, launch count 2, flagged rows again at 6): FullCopy Grow 100k 0.78-0.99 in 6 of 6
      rounds (faults 737-781 against 843-967), 4M 0.74-1.04; PageFault Grow 16M 0.88-1.00 in 8 of 8; Grow 1M, ColdCreate
      PerEntity and CreateAddDestroy level (CreateAddDestroy at launch count 6, four rounds: 0.96-1.00). No row slower
      than max(3 %, base spread) in every round, 0 B; no row beyond the bar in every round either: kept on the
      consistent direction (L37's rule; no PMU on the VM, so the instruction count is by construction: the copied
      rows' zeroing skipped, against a `mincore` per 2 MiB of tail). ResizeTests prove nothing past the rows is read
      uninitialized (three of four fail without the clear, the saves among them).
- [x] **C17. P7: `Removed<T>` from a log of removals** (`perf.md` P7, low). Files: Archetype.cs, a log file, Query.cs.
      Proof: RemovalComparison, removal writers' cost. **Not built** (owner-review.md: the cost is per visited row,
      which a log still pays).
- [x] **C18. P8: integer tuple keys hashed by bytes** (`perf.md` P8, low). Files: ValueIndex.cs. Proof:
      IndexBenchmark LookupUnique, ValueQueryComparison, IndexComparison.
      **Done** (feat-lane1-core rerun, 8e386d6 + f146726): `ValueIndex` keys integer tuples by a wrapper,
      `BytesKey<TKey>` (the dictionary's own key, so its default comparer calls the byte hash and compare directly),
      read element by element. Three forms lost first, each with its cause: a comparer handed to the dictionary (an
      interface call per hash and per compare: LookupUnique 82.9 / 67.2 -> 204.7 / 225.4 us); the wrapper reading the key
      as bytes or through `Unsafe.BitCast` (one 8-byte load over the two 4-byte stores that wrote an `(int, int)`: a
      store-forwarding stall per probe, seen in the BenchmarkDotNet process's Tier1 listing of the workload,
      `mov dword [rbp-0x30]; mov dword [rbp-0x2C]; mov rax, qword [rbp-0x30]`; 160.6 / 154.2 against 89.2 / 69.0 us; a
      plain loop whose keys came from memory whole did not show it). Shipped form against c8032d5, default job, two
      rounds, net10.0, 0 B: LookupUnique base 102.5 / 74.3 us, head 53.0 / 49.9 us; LookupGrid 29.0 / 28.5 against
      23.7 / 25.2 us; LookupDirect (no hash on its path) level over four rounds (base 16.8 / 19.5 / 22.3 / 19.7, head
      20.7 / 20.1 / 17.8 / 22.2 us); RekeyAndLookup, RekeyAndLookupUnique, CreateUnique, TradeAndCount level.
- [x] **C19. The core's unmanaged columns on mimalloc** (owner, 2026-11-07: option (b); `native-columns.md`), last in
      the lane and after Finish 1b's move: columns off `Array`, Dispose and a finalizer, `GC.AddMemoryPressure`, the
      NuGet `runtimes/` binaries and the pinned-heap fallback. Proof: `native-columns.md` section 4 (nothing slower,
      gen2 collections during creation counted); the M4 part is "owner, after code".
      Built on branch `perf-c19` (5614374b..HEAD, not merged; the owner holds the merge until the slower rows are
      found and fixed, L43): every unmanaged buffer a world owns on mimalloc v2.1.7 blocks (columns, presence bits,
      change summaries, entity records, marked rows, cluster scratch, Verlet near lists, save selection), on all six
      runtimes (L39), statically linked under Native AOT (L42) and compiled into a WebAssembly app's native build from
      the packed sources (L41); value index lists and the pair warm-up scratch stay on the GC heap (index lists on blocks
      measured slower). Entity records name their table by id (L40): `World.HotFields` puts Meta's address and length,
      the table and bit-lookup arrays and the last table touched on one 64-byte line. Retired blocks free when no pass
      runs; a trim frees nothing inside the call (L44): what it lets go waits for the next update or trim.
      Causes found by bisecting the commits on each slower row (trees 5614374b, de82d21f, 22262f15, 5739081f, eff1f09c,
      head; launch count 3) and diffing the jobs' Tier1 listings, each fixed and screened:
      - RowOrder Churn1 / Reverse: 941659bc (records on a block) made them 1.5-2.0x; eff1f09c's pointer readers brought
        them back (head 0.84-1.07x of base, level with eb067467 in a three-way screen).
      - TrimExcess 1.28-1.73x: the trim freed its large blocks inside the call; deferred (L44): 0.71-0.87x.
      - PageFault Create, WorldCreate 1M / 4M, FullCopyBenchmark.Grow 4M (1.07-1.47x): mimalloc's 10 ms purge delay gave
        a disposed or trimmed world's pages back to the OS before the next world took them (2,817 minor faults a round
        against the pinned heap's 954). `NativeBlocks.PurgeDelayMs` = 1,000 ms (unless MIMALLOC_PURGE_DELAY is set):
        Create 0.59-0.69x, WorldCreate 1M 0.77-0.85x, Grow 4M 0.46x. Never purging (0.44-0.89x) and MADV_FREE
        (0.68-0.87x) measured and not taken.
      - PairsBenchmark.GeneratedRows 1.14-1.21x, from de82d21f (entity rows on a block): `NativeArray`'s indexer threw
        through a NoInlining helper the JIT took to return, a call inside the pair loop that clobbered the caller-saved
        registers (184-byte frame against 88, the column refs spilled). [DoesNotReturn] without NoInlining: frame 88,
        364 instructions against 389, GeneratedRows 0.92-1.04x.
      Final A/B (head against base a33ef351, default job, net10.0, two rounds alternating order, bar max(3 %, base
      spread)), 0 B everywhere the base had 0 B: wins ColdCreate PerEntity 0.32-0.41x, Bulk 0.46-0.72x, SaveLoad
      0.67-0.71x; WorldCreate 100k 0.36-0.37x (managed bytes per world 6.8 -> 1.6 MB, gen2 per 1000 creations 948 ->
      497); Snapshot Capture 0.67x, Load 0.65-0.74x, FullCopy Grow 0.30-0.46x, RollbackSpawning 0.70x; every PageFault
      row 0.32-0.95x; TrackedHandleWrite 0.87x, ChurnBatch 0.84-0.89x; LookupChase Prefetched / Parallel 0.72-0.93x.
      Still slower in both rounds of this A/B and of the one before it (eb067467, same code on these paths; a three-way
      screen shows head level with eb067467, so they are not from the fixes above):
      - Voxel TickBenchmark.HundredTicks 50, 1.20-1.27x: the cost is per process, not per tick (a launch runs all its
        iterations near 18 ms or all near 28 ms; head's launches land in the slow mode 6-9 times in 24 against base's
        2-3), from eff1f09c; with Dynamic PGO off (DOTNET_TieredPGO=0) head is 0.85-1.08x of base, so the slow mode is
        a PGO outcome; Hot.Last removed takes it to 5 in 24 (1.04x of base). Not fixed.
      - AccessBenchmark.HasInLoop 1.07-1.28x, MaybeParameterRow 1.11-1.20x, WithFilterQuery 1.10-1.16x, EntityReadPerRow
        1.02-1.18x, SetTogether 1.03-1.12x; SingleEntityBenchmark.Run with a filter 1.05-1.17x; ChangeTrackingBenchmark
        Tick 100k/1000/tracked 1.08-1.13x; NearestZombie RingsSortPerTick 50 1.04-1.14x. HasInLoop's Tier1 loop has the
        same dependent loads as base's (record, then the table's column entries through `ByBits[id]` instead of the
        table object; one load fewer on the chain) and ComponentParameter's runner is smaller than base's; staggered
        block starts (a per-block offset of 64 to 4,032 bytes) made them no faster (1.04-1.23x), so neither the code
        nor 4K aliasing explains them. The VM exposes no hardware counters (no `cpu` PMU in
        /sys/bus/event_source/devices), so cache and TLB misses cannot be counted here: out of reach on this machine.

Not to build here: a generated countdown timer (`[Expires]`): the owner kept timers hand-written (2026-11-07,
owner-review "Countdown timers"); its lesson is a docs to-do.

### Lane 2: analyzer (EasyEcsAnalyzer*.cs, Symbols.cs checks, src/EasyEcs.CodeFixes, AnalyzerTests / CodeFixTests, GeneratorCorpus's filter) — 15 items

Starts now; Forms / Views / Lambdas areas wait for feat-inner-loops, Parts / Tiles for feat-generated-members.

- [x] **A1. A test runs the analyzer over the samples, templates and demo** (`analyzer.md` 1a, `code.md` 3.2):
      `SamplesAreClean` (sources + generated output, Info included, a negative control); GeneratorCorpus's filter
      narrowed from all EECS055 / EECS086 to the inherent EECS055 reasons (the EECS086 exception goes with Finish 2c).
      Files: tests/GeneratorTests.cs, benchmarks/GeneratorCorpus.cs. The gate for every severity raise.
      Done (feat-analyzer-lane2): `GeneratorTests.SamplesAreClean` over every sample but Godot, the template and
      the demo (Nino referenced), with a negative control and four tracked exceptions that fail once fixed (A2:
      Actors EECS109, VoxelServer EECS109 / EECS086 / EECS107); the template's `Spawner` is `[NotSaved]`;
      GameLoop's EECS086 was a false positive (a method that changes structure: fixed in EECS086). GeneratorCorpus
      filters only Info EECS055.
- [x] **A2. Finish 2b: EECS086's non-reducing total, EECS109 and EECS055's bool reason become Warnings** (owner,
      2026-10-27; `analyzer.md` 1b-1d), after the exemplar pass removed their blockers (BattleServer `Battle` ->
      `[Accumulate]`, VoxelServer's `SendPackets` -> `[Drain]` and its bools split, Actors' `Storage.Save`): EECS086
      always Warning, the `[Accumulate]` fix extended to a plain numeric struct (a positional record warns without a
      fix); EECS109 Warning only when the walk could be a static `[Drain]` method (Info with its reason otherwise,
      `samples/Actors/Host/Storage.cs`), the indexed `for` and the non-ref `foreach` detected too; EECS055's bool
      reason (code in feat-inner-loops item e). Proof: `analyzer.md` 1b-1d tests, A1 green.
      Done (branch feat-a2-warnings): EECS086 is always a Warning; its fix (`Declare=AccumulateSum`, `Ops`) now also
      takes a plain numeric struct of one source declaration (partial, `[Accumulate, Sum]`, the other operations on
      their fields); a positional record warns without a fix. EECS109 is a Warning when the walk's body uses only the
      record, singleton `ref` locals and the World (`DrainProblem`), else an Info naming the reason
      (`HandWrittenDrainApart`); it also reads the indexed `for` over `Count` (every use of the counter `list[i]`) and a
      foreach over the `Emitted<T>` expression itself (no non-ref local copy: a DynamicBuffer copy shares its list,
      EECS012). EECS055's bool reason is `Unsupported(..., true)`: always a Warning. Flagged and fixed: EmitTests'
      `ApplyHits` as `[Drain]`; benchmarks and tests that keep a ref-singleton counter on purpose carry a pragma with
      the reason (samples had none). Docs fences: nine counters as `Reduce<T>` of `[Accumulate, Sum]` structs (a
      positional record's properties stay scalar: "holds Total in a property"), three Emitted walks as `[Drain]`.
- [x] **A3. Rule: `Reduce<T>.Value` read as the total** (`analyzer.md` 3a; common-mistakes #reduce-value), Warning,
      the accumulation reader shared with Kernel / `Accumulations`. Proof: positives and negatives listed there.
      Done: EECS128 (provisional id). A read flowing back into the same field or the value holding it, a kept
      row's condition and Combine are not reads; `HistogramBenchmark`, BattleServer's `FindWeakest` and the Reduce
      / Fusion / Kernel tests stay clean.
- [x] **A4. Rule: `AddSingleton<T>` on a world that has T** (`analyzer.md` 3b; D58), Error in one block, Warning in
      a hook or `[ForEach]` body, fix to `SetX` / `GetOrAddSingleton`. Proof: tests and a code-fix test.
      Done: EECS129 (provisional id), fix to the generated `GetOrAddX()` (the generic call where none binds).
- [x] **A5. Rule: a raw entity index stored in a component** (`analyzer.md` 3c), Warning, EECS017's sibling.
      Done: EECS130 (provisional id), no fix. WorldSimulation's `Projectile.OwnerId` keeps the int (its ports
      store ints; pragma with the reason), NeighborTests / KernelTests store indexes on purpose (pragmas).
- [x] **A6. Rule: a `Scratch<T>` added to and never cleared** (`finish-scan.md` item 7; threading.mdx:1068 says
      "Code review" today), Warning + a fix inserting `Clear()`; the rule recorded in `audit-analyzer`.
      Done: EECS131 (provisional id) + the fix inserting `Clear()`; recorded in `audit-analyzer`.
- [x] **A7. Locality pitfalls** (docs-todos "Locality phase 0"): `Lookup.Find` from a helper ("not prepared") as a
      rule; EECS036 / CS0315's message for a `[LookupKey]` member named `Key`; a qualified `[ForEach]` call inside its
      type. Build or record each.
      Done: EECS132 (provisional id) for a key probe in another type's method; helpers of the method's own type
      are now followed by the generator (`Symbols.FindsByKey`, three calls deep), so they no longer throw; a
      `[LookupKey]` member named `Key` is no longer EECS036 (it got no index, hence CS0315); the bare call of an
      entry point gets a fix (CS7036 / CS1501 / CS1503 / CS1620).
- [x] **A8. Views follow-ups** (docs-todos "feat-views"): EECS053 through views in lambdas (verify first), EECS025 for
      a never-written view ref field, EECS049 for view locals; EECS049 for a `[WithAny<Q, T>]` whose every type is in
      `[Without<>]`. Build or record each. After feat-inner-loops.
      Done: EECS025 for a never-written view ref field, EECS049 for view locals and for an all-excluded
      `[WithAny]` were already built and tested; EECS053 through a lambda pass's view pinned in ViewTests.
- [x] **A9. EECS021 false positive on a partial static runner** (`analyzer.md` 4): skip the method itself unless its
      entry point is reachable. Files: Symbols.cs. Proof: the snippet, private and public.
      Done: a private method no longer collides with its own entry point; public / internal still EECS021.
- [x] **A10. Build cost: syntax rejection before `GetDeclaredSymbol`** (`analyzer.md` 6) in `AnalyzeVectorLoop` /
      `AnalyzeParallel`; the Tiles, Views, Records, Pairs, Forms and Fusion areas behind `Core.Create`; the two
      `ToDisplayString() ==` comparisons (Performance.cs:308, Tiles.cs:315; `generator.md` "In areas owned") by
      `Symbols.Named`. Proof: GeneratorBenchmark CompileAndAnalyze minus Compile, diagnostics diffed.
      Done: Views / Pairs / Forms / Fusion / Tiles / Records behind `Core.Create`, syntax rejection before
      `GetDeclaredSymbol`, `Symbols.Named` for both display-string compares; numbers in the hand-back.
- [x] **A11. Messages and fixes** (`analyzer.md` 7): EECS118's reasons end with what to write; the drop-the-argument
      fix for EECS035 / EECS118; EECS024's move-to-a-static-method fix. Proof: CodeFixTests per fix.
      Done: EECS118 / EECS035 messages end with "drop X or Y" and get the remove fix; EECS024 gets the move fix
      (also fixed: Captures counted `p.V` and the attribute's name as captures).
- [x] **A12. Thin tests and the suppressor** (`analyzer.md` 8): EECS004, 068, 104, 058, 108, 118, 099 / 100, 057 /
      063 / 070; `UnusedSuppressor` cases for `[Drain]`, hooks, IDE0052, and its justification text.
      Done: the thin rules at their edges (AnalyzerTests.Declarations / .Parts, PartTests, MaxRowsTests),
      `UnusedSuppressor` for `[Drain]`, hooks, IDE0052 and the justification text.
- [x] **A13. Overlap pins** (`analyzer.md` 9) in `AnalyzerTests.OneMistakeIsReportedOnce`: EECS086 / 055, EECS103 /
      055, EECS109 / 092; IDE0060 suppressed on `[ForEach]` / `[EntityMethod]` parameters (EECS026 owns them).
      Done: `AnalyzerTests.OverlappingRulesReportOnce` (EECS086 / 055 twice, EECS109 / 092); EECS103 / 055 was
      pinned in HandWrittenVectorLoopReports; IDE0060 suppressed (EECSS03) and tested in UnusedTests.
- [x] **A14. Smaller candidates** (`analyzer.md` 3, end): "removing a component to pause it", "a flag where a tag
      would do" (overlaps A2's bool split): weigh, then build or record in decisions / owner-review.
      Recorded in `docs/owner-review.md` with the causes (no signal tells a pause from an end; the bool split of
      EECS055 already gives that code its fix, and how often a flag flips is not in the code).
- [x] **A15. Stale instructions** (`analyzer.md` 10, docs-todos S1): `audit-analyzer` SKILL's file list (`.Members`,
      `.Layout`, `.Lambdas`, `.Views`, `.Records`, `.Pairs`, `.Tiles`, `.Fusion`), its range (EECS002-EECS123) and the
      overlap test's name; `src/EasyEcs.Generator/AGENTS.md` 135-136 and root `AGENTS.md`'s range; the
      `GeneratorCorpus.cs` comment; the code comment `EasyEcsAnalyzer.Performance.cs:17` ("the generated member is a
      suggestion"); an `IForSpan` Execute that is one element loop -> "write it as a lambda pass" (inner-loops.md
      section 6): build after WP4 merges or record.
      Done: the skill's file list, range and test names, both AGENTS.md ranges and file-map lines, the
      Performance.cs summary, GeneratorCorpus's comment. The IForSpan rule is recorded in `docs/owner-review.md`
      (its check needs a rewritten-call form of `LambdaPass`, which the vector-loop lane owns).

### Lane 3: tooling and CI (tools/, .github/, docs/scripts, test and benchmark harness, sample hosts) — 19 items

Starts now. T1 comes before Finish 1b (the move).

- [x] **T1. `tools/agents.sh` recursive, and maps for tests and benchmarks** (`code.md` 2.2, 2.3, 3.8):
      `glob("**/*.cs", recursive=True)` before the directory move (otherwise it passes vacuously); `tests/` and
      `benchmarks/` in the maps (a file's base name or its stem without Tests / Benchmark); the missing files listed
      (tests: CopyEntitiesTests, KernelTests, ScratchTests, UnusedTests, WorkersTests; benchmarks: ChunkRowsBenchmark,
      KernelBenchmark, ParallelRunnerBenchmark, ScratchBenchmark, Program.cs, the Comparison project's files); the two
      file maps one line per file. Proof: `tools/agents.sh --check` fails on a missing file, passes after.
      Built (fix-tooling-lane3): the maps of tests/ and benchmarks/ one line per file, every project under them
      checked by its path (`Locality/Chase.cs`), recursive over git's file list; 190 problems on the old maps, 0
      after.
- [x] **T2. GameLoop prints "SystemHandle" for every system** (`code.md` 1.1): `system.Name` in
      `samples/GameLoop/Host/Report.cs:32`; CI checks GameLoop's names and counts (`code.md` 2.5: timing lines
      strippable by `check-sample.sh`). Proof: CI step fails before the fix.
      Built: `system.Name`; CI runs GameLoop through `check-sample.sh` with `SAMPLE_MASK` (numbers masked: names,
      lines and checks compared, README and pages).
- [x] **T3. Raw allocation baselines and fixed warm-ups in tests** (`code.md` 1.2): ConcurrencyTests:178,
      LaneMathTests:488 through `Allocations.Baseline` / `Of` / `WarmUp`; the fixed warm-ups of KernelTests,
      KernelLookupTests, HelperLoopTests, AllocationTests to `Allocations.WarmUp` (KernelTests after
      feat-inner-loops), and the sentence in `tests/AGENTS.md` goes.
      Built but KernelTests (feat-inner-loops edits it; tests/AGENTS.md names it): ConcurrencyTests' baseline
      after the holder waits, LaneMath through WarmUp / Of, AllocationTests' fixed warm-ups through WarmUp;
      KernelLookupTests and HelperLoopTests already used WarmUp.
- [x] **T4. One generator list for tests, DocCheck and GeneratorCorpus** (`code.md` 3.1): DocCheck lacks View and
      Prefab generators and the interceptors feature, GeneratorCorpus lacks Prefab; one shared list, parse options and
      references. Before the docs pass (fences with views and lambda passes). Proof: a DocCheck fence with `[View]`
      and a lambda pass compiles.
      Built: tools/Shared/GeneratorHost.cs (the six generators, parse options with the interceptors feature,
      references) linked into the tests, DocCheck and GeneratorCorpus.
- [x] **T5. CI runs `bun run check`** (`code.md` 2.1): a `docs` job on `docs/**` (setup-bun 1.4.2).
      Built: `.github/workflows/docs.yml` (setup-bun, bun 1.4.2, `bun run check` on docs/**).
- [x] **T6. CI checks the public skills list** (`code.md` 2.4): `npx -y skills add . --list` lists only `easyecs`.
      Built: a `doc-snippets` step (skills@1.7.6, only `easyecs`).
- [x] **T7. VoxelServer's TickBenchmark built by CI** (`code.md` 2.6): in the slnx or the build job; its job from
      `BenchmarkConfig`; a README line.
      Built: in the slnx, on BenchmarkConfig's job (linked, `[InvocationCount(1)]`), a README line.
- [x] **T8. The committed live demo checked for staleness** (`code.md` 2.7): a source hash beside the bundle.
      Built: `docs/scripts/demo-source.sh` (blob ids of Core, the generator, the demo, Directory.Build.props),
      `docs/public/demo/source.sha256` written by build-demo.sh (set to 8082b4c's tree, which built the bundle),
      checked in `doc-snippets`: stale until the next `bun run demo:build`.
- [x] **T9. Tool scripts: one build helper** (`code.md` 3.4): errors printed, `TargetPath` read, `trap rm` in
      `loopbound.sh`; `inlining.sh --no-build` in CI (`code.md` 2.8).
      Built: `tools/build.sh` (errors, exit 2, TargetPath, --no-build) for inlining.sh / jitdisasm.sh /
      loopbound.sh, `trap rm` of the listing, CI `tools/perf/inlining.sh --no-build`.
- [x] **T10. One reflective BenchmarkDotNet runner for tools/perf/Inlining and tools/perf/LoopBound** (`code.md` 3.3): short
      or full class names, every `[Params]` / `[ParamsSource]` type.
      Built: tools/Shared/BenchmarkRunner.cs (Find: X, XBenchmark or the full name; [Params] / [ParamsSource] of
      any type; Create / Cleanup).
- [x] **T11. `tools/perf/bench.sh` resolves a class's project by listing** (`code.md` 3.6), and fails on "No benchmarks
      to choose from" instead of marking it done.
      Built: each project lists its benchmarks once; a class runs where it is declared, a name neither declares
      fails, "No benchmarks to choose from" is a failure.
- [x] **T12. `check-sample.sh`'s two copies of the block extraction** (`code.md` 3.7): one function; the README
      heading convention unified with the page's in the docs pass.
      Built: one `block` function (the heading regex through the environment); the heading convention is in docs-todos.
- [x] **T13. Stale comments and maps** (`code.md` 3.5, 5): `tools/perf/inlining.sh:4`'s class names; `docs/AGENTS.md`'s
      scripts line (`lint-terms.ts`, `chromium.ts`, `after-build.ts`, `first-commit-dates.mjs`,
      `search-expectations.json`); `lint-terms.ts`'s empty `pending` (delete or say why); `benchmarks/AGENTS.md`: a
      benchmark nests its components, only the headline worlds declare at namespace level.
      Built: inlining.sh's names, docs/AGENTS.md's scripts line, lint-terms' empty `pending` deleted,
      benchmarks/AGENTS.md's nesting rule.
- [x] **T14. The `Locality/` prototypes** (docs-todos "Locality phase 0", `locality.md` status; borrowed-ideas keeps
      them for the owner's reruns): delete the shipped prototypes and their link into the unit tests, keep the plain
      baselines the owner's runs need, or record why each stays.
      Decided: every file stays, with its reason in locality.md's status (worlds of shipped-form tests and
      benchmarks, baselines, ARM64 evidence); Timers.cs goes with the timer wheel's record (docs-todos).
- [x] **T15. Benchmark rows**: the EECS096 delegate fallback in LambdaPassBenchmark (docs-todos "feat-inline").
      Done: row `VectorLambdaDelegate` (0 B, EECS096 verified to fire without the pragma); the bench.json merge was refused (other machine than the site's numbers), so the site data is unchanged.
- [x] **T16. The arm64 job's first run**: green on 3dc23883 (run 52857671449).
- [x] **T17. The owner's working rules in `AGENTS.md`** (ledger P10, P11; owner 2026-10-27 / 2026-10-30: "用中文对话";
      2026-10-28: "需要我选的给我弹窗，需要我做的给我命令"): a bullet in Workflows: talk to the owner in Chinese (code,
      comments, commits and docs stay English); a choice for the owner is asked as a popup, an action only the owner can take
      is given as the exact command. Proof: `tools/agents.sh --check`.
- [x] **T18. `docs/AGENTS.md`'s Cloudflare table** (ledger L7): the build watch paths include `docs/*` and exclude
      `docs/plans/*` and `docs/owner-review.md` (set by the owner in the dashboard, 2026-11-07).
- [x] **T19. SDK 10.0.403** (NU1903: GHSA-p3jp-9v83-76w9 in `Microsoft.DotNet.ILCompiler` 10.0.13 of SDK 10.0.402
      fails `tests/EasyEcs.Aot`'s restore): every workflow's `setup-dotnet` asks `10.0.x`, which installs the
      channel's latest SDK (10.0.403 since its release); `global.json` now asks for 10.0.403 with `latestFeature`, so an
      older SDK fails at once instead of at the AOT restore. Proof: the restore fails on 10.0.402, passes on 10.0.403.

### Lane 4: vector-loop generator (after feat-inner-loops merges; Kernel*.cs, SystemGenerator*.cs, Recorder.cs, LaneMath.cs, ArityGenerator.cs text) — 18 items

- [x] **G1. `++` / `--` as a value** (`generator.md` 1): `Expr` lowers it, masked by `_active`; Struct and Pairs paths
      too. Proof: StructuralLoop / Kernel tests (prefix, postfix, `&&` / `||`, early return, narrow lanes), a
      KernelBenchmark Expire case, BattleServer and WorldSimulation (their Burn / Thaw / Expire / Fight / Recover).
      Done (feat-lane4-generator 7101f0d, tests 9a933ed, benchmarks 8e8e51c + 5a40981): KernelBenchmark Expire 668 -> 160 ns at 1k rows, 73.5 -> 19.7 us at 100k; Cool (a step beside a square root) 4.0x its scalar method; 0 B.
- [x] **G2. A structural change of the method's own component, nothing reading it after** (`generator.md` 2):
      allowed; the `audit-vector-loops` rule narrowed. Proof: Remove / Disable / Set against the scalar twin, D122's
      order, the two headline worlds.
      Done (7101f0d, 9a933ed): UsedAfter; BattleServer `Burn` gets its loop, `Thaw` is `SimdMode.Off` (three changes). Worlds, head / base: WorldSimulation 10k 108.6 / 113.7 us, 100k 1,195 / 1,338 us; BattleServer 3.85 / 4.22 ms; 0 B.
- [x] **G3. A tag as a parameter** (`generator.md` 3): `in Tag` is a filter with no lanes, `Maybe<Tag>.HasValue` the
      presence mask. Proof: KernelTests, AccessBenchmark's two cases.
      Done (7101f0d, 9a933ed, 8e8e51c): AccessBenchmark TagParameterRow 39.0 -> 10.5 us (= WithTagAttribute 10.1), MaybeParameterRow 83.3 -> 10.3 us at 100k; 0 B.
- [x] **G4. A `ref` singleton written only as a running sum, count, Min or Max** (`generator.md` 4): the element
      loops' reduction core, folded into the singleton's field. Proof: KernelTests (non-zero start, bail), a
      KernelBenchmark sum case.
      Done (7101f0d, 9a933ed, 8e8e51c): KernelBenchmark Survey 5,512 -> 258 ns at 1k, 712 -> 11.6 us at 100k; 0 B.
- [x] **G5. `EntityRandom` draws as lanes** (`generator.md` 5): `Bits` / `Float` / `Chance` / `Range(float)` as 8-byte
      lanes, gated per width; the reason text fixed now and the `audit-vector-loops` line corrected. Proof:
      EntityRandomTests bit for bit, EntityRandomBenchmark at three widths; ARM64 "owner, after code".
      Done in feat-lane4-rest (427767e, tests 1acd152, the width gate e0646bb / 1887b05): RandomLanes, Kernel.Random.cs. EntityRandomBenchmark PassEntityRandom at 100k, head / base (42b8e9d): AVX-512 93.3 / 234.2 us, AVX2 195.0 / 244.1 us, 0 B. Under SSE alone the lanes were 393.3 / 315.2 us (two 8-byte lanes of emulated multiplies), so a loop with draws needs vectors of 256 bits (RandomLanes.IsAccelerated; ARM64's 128 bits run the rows, "owner, after code" confirms on the M4): with the gate (e0646bb) against 42b8e9d, SSE alone 275.5 / 271.8 against 275.8 / 350.0 us (the rows, as the base), AVX2 177.9 / 239.5 us, 0 B; AVX-512 after the gate (f133c34 against 42b8e9d, two rounds, fix-lane4-followups) 84.5 / 113.8 against 265.1 / 246.0 us, PassRandomShared 136.1 / 166.2 against 148.8 / 174.8 us, the reference passes (SplitMix, Philox7 / 10, RandomShared / Seeded, which no generated draw touches) within 1-6 %, 0 B. On AVX-512 the Vector<T> loop of a masked word calls RandomLanes.Float / Range once (the root's inline budget), at most one vector per masked run; the whole-word loops inline every draw.
- [x] **G6. Reason texts** (`generator.md` 6): an `Entity` receiver call, `DynamicBuffer<T>` parameters, narrow
      division by a constant (build the power-of-two form), a `Tile<,>` parameter ("write it as a cell method"), the
      tile cursor's indexer read at the loop's counter (Settle's loops, `generator.md` "In areas owned"; after
      feat-later-halos: the reason now, then the element-loop form for tile cursors built or recorded). Proof: reason
      pins, ElementLoopTests for the cursor form.
      Done (7101f0d reasons; 43132be + 87160d0 the tile loop): a loop reading a tile's cells at its index names the cell method and the whole-vector loads. The element-loop form for tile cursors is not built: docs/owner-review.md "An element-loop form for a tile cursor's indexer" (cell methods and EECS103 v2 cover it).
- [x] **G7. Math with no vector form called per lane inside the loop** (`generator.md` 7): `LaneMath.PerLane.*`,
      gated by operations against calls; D127's Considered. Coordinate with feat-inner-loops' item g (Atan2 / Asin /
      Pow lowerings). Proof: KernelBenchmark Atan2 / Sin bodies, a light body that must not gate on.
      Done in feat-lane4-rest (429a262, tests 1acd152, KernelBenchmark pairs d6983b1): LaneMath.PerLane (the scalar function per lane), Kernel.PerLane.cs with the gate PerLaneWork = 8 vector operations per call (SimdMode.Require opens it). KernelBenchmark at 100k, generated / scalar: Bearing (Atan2 in a heavy body) 4,163 / 5,305 us, Sway (Sin, no FloatMode.Fast) 1,340 / 1,639 us; Aim (Atan2 alone, below the gate) stays scalar: forced 3,701 / scalar 3,235 us, which is why the gate exists; 0 B. Under DOTNET_EnableAVX512=0 the Vector256 loop keeps the other of two NaNs of different signs in DoubleAngles at an infinite input (operand order), so that test compares NaN as NaN (1887b05).
- [x] **G8. P2: a uniform table read at a lane index** (`perf.md` P2): a permute (`vpermps`, AVX2 `PermuteVar8x32`,
      NEON TBL) for N <= 16, a gather past it; BattleServer's Steer back to `SimdMode.Auto`. Proof: KernelBenchmark
      SteerTable pair, BattleServerBenchmark, tools/perf/loopbound.sh; ARM64 "owner, after code".
      Done in feat-lane4-rest (4b066b2, tests 1acd152, benchmarks d6983b1): TableLanes (VPERMD over 16 / 8 values, Vector128.Shuffle per 4), Kernel.Tables.cs; BattleServer's Steer back to Auto, Afflict SimdMode.Off. KernelBenchmark SteerTable generated / scalar: 74.4 / 331 us at 100k, 1.30 / 3.48 us at 1k; BattleServerBenchmark Tick 3.334 / 3.784 ms (base 42b8e9d); 0 B. loopbound.sh not run on this branch. ARM64 "owner, after code".
- [x] **G9. `[MinBy]` / `[MaxBy]`'s vector form** (`finish-scan.md` item 5), after feat-generated-members: proved with
      ReduceBenchmark (FindWeakest), ties keep the earlier row.
      Done (7101f0d, ReduceTests 9a933ed, ReduceBenchmark 8e8e51c): LowestVector 507 -> 282 ns at 1k, 5.87 -> 2.87 us at 10k, 38.3 -> 8.3 us at 100k, 353 -> 59.5 us at 1M; 0 B. Parts.KeptRowReason deleted (064ebf8).
- [x] **G10. The ARM gate's rejected `Brake` shape: a benchmark pair forced open** (backlog history, ARM64 parity),
      then "owner, after code" (`owner-m4.md`, step `loops`). Files: KernelBenchmark.cs, Kernel.Wide.cs's gate.
      Done (43132be: SimdMode.Require opens every wide form; 87160d0; 8d4a9d3: BrakeScalar / BrakeGenerated / BrakeForced). On x64 BrakeForced = BrakeGenerated (AVX-512 opens it anyway); the ARM64 run is owner-m4.md 4, "owner, after code".
- [x] **G11. Incremental rules** (`generator.md` 9): Recorder's SemanticModel per member (9a, use the transform's
      model), `Symbols.ModelOf` cached (9b), `ClosedSystems` measured before any change (9c). Proof: GeneratorBenchmark
      EditMethodBody / Ide.
      9a and 9b done (7101f0d: Recorder and Symbols reuse the transform's SemanticModel); 9c (feat-lane4-rest): measured, kept as it is. GeneratorBenchmark with the stage against the stage off (its predicate returning false; the corpus names no closed generic system, so both produce the same output), BenchmarkDotNet, three runs each, OneNamespace = false / true: EditMethodBody 506-626 / 520-589 ms against 475-595 / 492-580 ms, EditMethodBodyIde 90-136 / 79-85 against 86-95 / 83-107 ms, EditUnrelatedFile 543-637 / 451-585 against 470-539 / 466-524 ms, the two variants and the runs disagreeing on the sign; allocated the same to 0.15 MB (EditMethodBody 92.90-93.04 against 92.89-92.94 MB). The stage's cost is below the benchmark's noise and allocates nothing measurable: its predicate is a type test per node of the edited tree, and its transform binds only a generic name inside a system API's type arguments.
- [x] **G12. Dead code** (`generator.md` 11): `PairForm.WritesNeighbor`.
      Done (7101f0d).
- [x] **G13. Generated text cleanup, step 1: the `GeneratedTextTests` guard and output bytes in GeneratorBenchmark**
      (`generated-text.md` 8; `generator.md` 10).
      Done (GeneratedTextTests 9a933ed, the bytes column 8e8e51c).
- [x] **G14. Step 2: the file-level alias block** (38,597 `global::`; IL identical).
      Done (7101f0d; budgets in GeneratedTextTests).
- [x] **G15. Step 3: fusion files reference the systems' jobs** (-76 % fusion text) — after feat-inner-loops' lambda
      fusion.
      Done in feat-lane4-rest (c695e1e, tests 1acd152): a non-generic system's jobs live in `__{System}_Jobs` (aliased `__ForEach`), fusion files reference them. Generated text of the GeneratedTextTests corpora 12,875,070 -> 12,310,502 bytes (with G17 and G18); FusionBenchmark / LambdaFusionBenchmark level over two rounds against 42b8e9d, 0 B.
- [x] **G16. Step 4: printer fixes** (404 `((0))`, names, Arity indentation; IL identical) **and empty hooks as
      `ISystemCode` defaults** (about 400 `{ }`; SystemCode.cs).
      Done (7101f0d: literals parenthesized only when negative, ISystemCode Create / Destroy as static virtual defaults).
- [x] **G17. Step 5: one Tier1-gated round of IL-changing cleanups** (`__d0 = Zero` marks, hoisted scalar setup,
      `this.v0`, pair broadcasts, struct-local aliases, dead narrow temps, unused masks, `ids, 0`, discards for unused
      fields, 50 identity copies) with #172's rest (one body per width where Tier1 is equal) and the WP0b follow-ups
      (GeneratorBenchmark A/B, a locals check over the samples, `.Zero` / `.One` text); the D126 `__s -> __c` copy
      stays, commented. Proof: Tier1 of the six runners, PGO off, else BenchmarkDotNet.
      Done in feat-lane4-rest (361fbeb): the structural change's mark is declared once (`var __d0 = ...` instead of Zero and one `|=`; marks zeroed then OR-ed 1,308 -> 0 in GeneratedTextTests). StructuralLoopBenchmark level or better against 42b8e9d (Vector 100k at 1 % 9.06 / 11.17 us, Lambda 100k at 50 % 33.6 / 37.5 us), 0 B. The rest of the list: docs/owner-review.md "The rest of the generated-text cleanups (G17)".
- [x] **G18. Generated members' text** (`generated-text.md`, small): ComponentGenerator's AggressiveInlining text,
      doc comments per arity (`inheritdoc`), the view's `TryGetX` double lookup.
      Done in feat-lane4-rest (019e739): ComponentGenerator's members inside the alias block (global:: 101,440 -> 85,849 over the corpora with G15), the view's TryGetX one lookup through Entity.RefOrNull<T> (hidden). ViewBenchmark level against 42b8e9d over two rounds (Refs 24.5 / 26.5 against 27.2 / 27.4 us), 0 B. Doc comments per arity as inheritdoc: docs/owner-review.md.
- [x] **G19. A bare `[StructLayout(LayoutKind.Sequential)]` keeps the vector loop** (`interop.md` 1, finding): today
      any `[StructLayout]` makes a component's method scalar ("sets its layout"); `Sequential` with no `Pack` and no
      `Size` is the default layout of a C# struct, so treat it as none. Proof: a GeneratorTests case and the
      vector-loop test for it; `Explicit`, `Pack` and `Size` keep the current reason.
      Done (7101f0d, 9a933ed).
- [x] **L4-M. A masked pass's row order** (found by feat-lane4-generator): a run of whole words reached the job
      after the masked word that followed it (MaskedRuns), so Emit<T> records and marked rows left table order. Fixed
      in 64f61ff, the run out of line in f3e8118 (LateHolesBenchmark Step level with base, KernelBenchmark Holes /
      Halves level or faster); StructuralLoopTests.AMaskedWordAfterARunKeepsTheRowOrder fails without it.
- [x] **L4-I. inlining.sh red in CI: `ParallelHeavyJob11::__MaskedLoop` "inline exceeds budget"** (found 2026-11-08,
      fixed in feat-lane4-rest 42b8e9d): a parallel masked pass inlined MaskedRuns into its chunk's Run, and the JIT
      sizes the budget from the root's IL; MaskedRuns is now NoInlining (one call per table or chunk). inlining.sh
      exits 0; KernelBenchmark.RigHolesGenerated head / base (2025276), two rounds: 932 / 968 against 978 / 963 ns at
      1k, 141.9 / 147.9 against 153.7 / 152.6 us at 100k; HalvesGenerated and VectorFormsBenchmark level; 0 B.
- [x] **L4-W. Masked words of wide rows** (owner-review, unblocked 2026-11-08 by feat-later-halos): c86d827, tests
      767317a, benchmark 6327459. KernelBenchmark.RigHoles (every third row without Mass), four rounds, head / base: 0.61 / 0.54 / 0.69 /
      0.63 at 1k rows, 0.93 / 0.92 / 0.84 / 0.90 at 100k; 0 B. Steer, Glide, Dive, Brake (no holes) within noise
      (0.94-1.09 both ways): their whole-word Execute is the same IL (the diff of the generated file only adds the
      masked loops and their calls). WorldSimulation 1.06 / 0.97 / 0.95 / 0.96 (10k, 100k, two rounds); BattleServer
      1.03 / 1.08 with its generated code and the core identical on both sides (the second side's drift).
- [x] **L4-A15. EECS133: an IForSpan job that is one element loop** (owner-review, backlog A15, unblocked
      2026-11-08): LambdaPass.FromJob (the rewrite checked in a copy of the compilation), the Warning and its fix,
      083f368; tests 767317a. Docs: docs-todos "feat-lane4-generator".

### Lane 5: renames (after feat-later-halos and feat-generated-members merge; owner, 2026-11-07) — 6 items

- [x] **R1. `tile.Restart(value)` -> `tile.ColdStart(value)`** (`naming.md` B2; `tile.Sweep` stays): Tile.cs,
      EECS115, the generator, VoxelServer, tests, benchmarks (TileRestartBenchmark -> TileColdStartBenchmark, site keys
      with it), ApiDocs zh `tile.xml`.
- [x] **R2. The shape `Columns<TTile>` -> `Ground<TTile>`, the column walk `TileColumnWalk<…>` -> `TileColumns<…>`**
      (`c.Columns(step)` stays; `naming.md` B2): Tile.cs, the generator's tile-load interceptor, tests, samples,
      ApiDocs zh.
- [x] **R3. `World.MaxChunkRows` -> `World.MaxChunkSize`** (`naming.md` B3, A1), with a code fix on CS0117 from
      the released `World.ParallelChunkRows` (the first released rename: the renamed-member mechanism stays for it).
- [x] **R4. Delete the code fixes for names that never shipped** (`naming.md` B4): `RenamedAttributes`
      (`[IndexKey]` -> `[LookupKey]`) and `RenamedArguments` (`ChunkRows` -> `ChunkSize`) in
      EasyEcsCodeFixes.Declarations.cs and their CodeFixTests; owner (2026-11-07): also the other migrations from
      forms that never shipped (the hook attributes, `[GroupBy]` on the struct, EntityRandom's tick written by hand),
      keeping only the fixes from released forms (`WithAny<T>`, the class systems, `ParallelChunkRows`); AGENTS.md's
      CodeFixes line follows; D129 amended in the docs pass (docs-todos S3).
- [x] **R5. Internal and hidden names** (`naming.md` A3-A5, approved as "clearly right"): `BadRecordPass` /
      `HandWrittenRecordPass` / `AnalyzeRecordPass` / `AnalyzeHandWrittenRecordPass` -> `BadDrain` /
      `HandWrittenDrain` / `AnalyzeDrain` / `AnalyzeHandWrittenDrain`; tracking names `RecordMethods` / `RecordBodies` /
      `RecordCode` -> `Drain*` (GeneratorTests' list and the generator's AGENTS.md); the fix `RecordMethod` ->
      `DrainMethod`; the `DrainTests` / `EmitTests` names; `Emitted<T>.Consume` -> `Drain`; `TileSteps.Sweep(Entity)` ->
      `NextSweep`; `TileRows.First` / `Last` -> `FirstLayer` / `LastLayer`; `CellRow` -> `PlaneLoads`; `TilePlane.Own` ->
      `RowBeside`; `TileCells.Pool` -> `SizePool`; `CellRows.cs` -> `TilePlane.cs`; `ChunkRowsBenchmark` ->
      `ChunkSizeBenchmark` and `GhostCopyBenchmark` -> `CopyEntitiesBenchmark` (site keys and bench.json mapping
      kept). Run the `StartsWith` / `EndsWith` grep of `naming.md` first.
- [x] **R6. `audit-naming` step 4 amended**: "a `ForEach*` name is a pass over rows, except `ForEachCollected`, the
      collected form of a `[ForEach]` method" (`naming.md` B1). Not approved and kept: `{Owner}ForEach` (not
      `{Owner}Passes`) and `CopyEntities<TTag>` (not `CopyEntitiesWith`); their reasons go into the naming record
      (docs-todos).

### Lane 6: interop, `EasyEcs.Native` (owner, 2026-11-07, ledger I1-I5; `interop.md`) — 6 items

After Lane 1's C19 (mimalloc columns: pointer lifetime and retired blocks) and Lane 4's G19 (a bare
`[StructLayout(Sequential)]` keeps the vector loop). New projects only (`src/EasyEcs.Native`, its tests, a sample), so it
runs beside any lane once those two merged.

- [x] **N1. Fixed world ABI** (`interop.md` WP1; branch `feat-n1-abi`): `easyecs_abi_version`, world create/destroy, update, update group,
      count, destroy, is-alive, `easyecs_last_error`; generated into the user's root assembly; every export catches.
      Done: `src/EasyEcs.Native` (`[ExportWorld]`, NativeAbi 1.0, handles, statuses, the per-thread last error,
      NativeExports), the generator's `Native/NativeGenerator.cs` (ten `easyecs_` exports, no unsafe code), groups by
      name (`easyecs_world_group`, Core's internal `World.GroupIndex` / `UpdateGroup`), EECS134-135 (+ EECS134's fix).
      Proof: `NativeExportTests` call the exports through unmanaged function pointers (every function, stale handles,
      exceptions, the last error per thread, 0 B steady); `NativeGeneratorTests` (caching of both stages, aliases,
      no unsafe); `AnalyzerTests.Native`, `CodeFixTests`; CI's native-aot job publishes `tests/EasyEcs.Native.Aot`
      as a shared library, checks its ten symbols and runs `smoke.c` compiled with cc. Docs to-dos: docs-todos.md "N1".
- [x] **N2. Per-component exports** (`interop.md` WP2; branch `feat-n2-exports`): spawn from arrays, get/set by id,
      singletons, runs of rows for declared queries, bulk copy in and out; analyzer rules for components that cannot be
      exported. Done: `[assembly: ExportComponent<T>]` and `[assembly: ExportQuery<T1..T9>]` (ArityGenerator, now also
      for EasyEcs.Native), NativeAbi 1.1: `easyecs_size_of`, per component `_get` / `_set` / `_remove` / `_get_many` /
      `_set_many`, per singleton `_get` / `_set`, per query `_spawn` (from one array per component, `Reserve` then
      `CreateEntity` per row) and `_runs` (zero copy: `{ count, entities, a pointer per column }`, split where rows lack a
      component, tracked columns stamped, the total returned past the capacity); one body each in `NativeExports`, the
      generated export one line; the generator's `Native/Exports.cs` (shared with EECS136-138: a type the functions cannot
      carry, two exports of one C name, exports without an `[ExportWorld]`; managed types are the attributes' `unmanaged`
      constraint, CS8377). Core: `Archetype.StampRange` internal. Proof: `NativeComponentExportTests` through function
      pointers (sizes, spawn with and without arrays, stale and reused ids, null pointers, negative counts, runs past the
      capacity, presence-split runs, a tracked column stamped, a spawn failing mid-pass with its ids zeroed, a unique key
      taken, 0 B steady); `NativeGeneratorTests` (each function once, snake-case names, `ExportDeclarations` / `Exports`
      cached) and `TrackedStages`; `AnalyzerTests.Native` (EECS136's reasons each skipped by the generator, CS8377,
      EECS137, EECS138); `smoke.c` extended (1.1: sizes, spawn, get / set, arrays, a run written in place, the singleton,
      a stale id; CI counts 25 symbols), run locally against the AOT library. `InteropBenchmark` (default job, under the
      exclusive lock, 4-core Xeon 2.10 GHz AVX-512, .NET 10.0.16; through function pointers to the exports, a reverse
      P/Invoke transition per call as from C):

      | Case | 1,000 movers | 100,000 movers |
      |---|---|---|
      | `World.Update` (baseline, the vector loop) | 97.6 ns | 24.6 us |
      | `easyecs_world_update` | 111.6 ns (1.15x) | 25.5 us (1.04x) |
      | `_runs` alone (one table) | 21.5 ns | 21.0 ns |
      | `_runs` + the host's scalar Move over the pointers | 854 ns | 89.9 us |
      | `_get` per entity (`Count` calls) | 11.8 us (11.8 ns a call) | 1,066 us (10.7 ns) |
      | `_set` per entity | 12.9 us (12.9 ns) | 1,221 us (12.2 ns) |
      | `_get_many` (one call) | 3.13 us (3.1 ns an id) | 359 us (3.6 ns) |
      | `_set_many` (one call) | 4.87 us (4.9 ns an id) | 510 us (5.1 ns) |
      | `_spawn` from arrays (+ `DestroyEntities`) | 24.5 us | 2.62 ms |
      | the same in C# (`Reserve` + `CreateEntity` per row) | 23.3 us | 2.80 ms |

      All 0 B. A call costs ~14 ns over its work (the update's difference at 1,000); per-entity calls are the trap the
      research named (a `_get` costs 3x an id of `_get_many`); the bulk copies are a lookup per id (meta, table,
      column); the runs hand out a whole table for ~21 ns, and the host's Move over them is its own compiler's loop (here
      RyuJIT's scalar loop, 3.7x the generated vector loop). Spawn through the export matches C#. Docs to-dos:
      docs-todos.md "N2".
- [x] **N3. Header and bindings writer** (WP3; branch `feat-n3-bindings`): the generator writes the bindings' model
      into the user's assembly (`EasyEcs.Generated.WorldBindings.Model`, `Native/Bindings.cs`: every C function from the
      one list `WorldExports` is now written from, each exported type's fields by C type, in a stage of its own so a field's
      edit leaves the exports cached); `src/EasyEcs.Native.Bindings`, a tool `build/EasyEcs.Native.targets` runs after a
      build (copied beside the library on publish), reads it, measures each struct as the runtime lays it out and writes
      `c/easyecs.g.h` (`_Static_assert` of sizes and offsets), `rust/easyecs-sys` + `rust/easyecs` (World `Send`, not
      `Sync`; runs as slices borrowed with `&mut`), `node/` (koffi, `index.mjs` + `index.d.ts`), `go/` (cgo, a mutex per
      world, errors copied in the same cgo call). Proof: `NativeGeneratorTests` (the model, its cache), `BindingsWriterTests`
      (measures, padding, a packed layout refused, the model's functions the exports one for one, each language's files);
      `tests/EasyEcs.Native.Aot/smoke.sh` publishes the library and builds and runs C (`-Wall -Wextra -Werror`, the header
      as C++ too), Rust (clippy `-D warnings`), Node (`tsc --strict` over the `.d.ts`), Go (gofmt, vet, goroutines sharing a
      world), all passing locally (cc 13.3, rustc 1.97, node 22.23 + koffi 3.5.0, go 1.24.7); unit tests 6,110 passed on
      net10.0 and net11.0, Release build 0 warnings; CI's native-aot job runs it
      (30 symbols). Docs to-dos and decision drafts: docs-todos.md "N3". Left for N5: packing the tool in the package's
      `tools/` (the target's default path), publishing.
- [x] **N4. Host systems** (WP4; branch `feat-n4-host-systems`): core `World.ForEachRuns(ComponentSet components,
      ComponentSet writes, ref TJob)` (`IForEachRun`, `ComponentRun`: entities, `Read<T>` / `Write<T>` spans; the written
      tracked columns stamped per run; the structure frozen, a structural change from the job throwing out of it; the walk
      `World.VisitRuns` shared with `_runs`), schedule entries of no type (`SystemCode.Entry.Runtime`, internal
      `World.AddSystem(Entry)`; `SystemHandle.Type` null, `Name` the host's). EasyEcs.Native 1.2: `easyecs_{query}_add_system`
      (name, group id, one system to run after and one before by name, the written columns as `EASYECS_{QUERY}_WRITES_*`
      flags, the callback `easyecs_{query}_system_fn(user, runs, count)` called once per update with every run, on the
      updating thread, alone in its stage, the gate frozen: a structural call returns `EASYECS_FAILED`, an update or destroy
      of the world from inside is refused; a negative return fails the system, the update's message naming it and the call
      that failed) and `easyecs_world_remove_system`; the bindings from the same table (format 2: `callback` records): Rust
      `add_{query}_system` with a `Send` closure (`catch_unwind`), Node `add{Query}System` over `koffi.register` (a throw the
      update's `cause`), Go `Add{Query}System` through an exported function in `systems.go` and a `cgo.Handle` (an error or
      panic the update's `Cause`). Proof: `RunsTests` (tables, presence splits, stamps, the gate's throw, the sets, 0 B),
      `NativeHostSystemTests` (before / after / groups, every run at once, stamps, a structural call inside the callback as
      a status and the update failing with the gate's message, an update from inside refused, arguments, removal, a
      destroyed world, 0 B), `NativeGeneratorTests` / `BindingsWriterTests` / EECS137's new clash; smoke.c / .rs / .mjs / .go
      each adding, failing and removing a host system, all four passing locally (cc 13.3, rustc 1.97 + clippy, node 22 +
      koffi 3.5 + tsc --strict, go 1.24 + gofmt + vet); unit tests 6,124 passed on net10.0 and net11.0; Release build 0
      warnings; CI counts 32 symbols. No core hot path changed (the update loop untouched; `AddSystem<T>` shares a cold
      core with `AddSystem(Entry)`), so no A/B. `HostSystemBenchmark` (default job, under the exclusive lock, 4-core Xeon
      2.10 GHz AVX-512, .NET 10.0.16; 64 tables of movers, six tags apart):

      | Case | 64 x 16 rows | 64 x 1,000 rows |
      |---|---|---|
      | in-process Move ([ForEach], vector loop; baseline) | 807 ns | 13.1 us |
      | host system, empty callback (update, walk, run array, one call) | 983 ns (1.23x) | 977 ns |
      | host system moving through the runs' pointers (scalar) | 1.97 us (2.46x) | 54.9 us (4.24x) |
      | `World.ForEachRuns`, the same move as its job (spans) | 1.88 us (2.36x) | 66.0 us (5.10x) |

      All 0 B. A host system costs about 15 ns per run with its update and one call (the empty callback over 64 runs,
      flat in the rows); past that its cost is the host's loop (here RyuJIT's scalar loop, 4.2x the vector loop at 1,000
      rows a table, as InteropBenchmark's runs found); ForEachRuns pays the same per run, its job's span loop slower than
      the pointer loop at 1,000 rows. Docs to-dos and decision drafts: docs-todos.md "N4".
- [x] **N5. Packaging** (branch `feat-n5-packaging`): the NuGet package `EasyEcs.Native` (its assembly,
      `build/EasyEcs.Native.targets`, the bindings writer under `tools/net10.0/` built at pack time, a dependency on
      `EasyEcs` of its version with every asset, so it is the one package a user adds; `tools/native/check-package.sh`
      checks each part). What the registries publish (I3) is the fixed ABI, since the bindings are per project:
      `bindings/` holds the crates `easyecs-sys` (the twelve fixed functions, declared, not linked) and `easyecs`
      (`WorldCore`, errors, checks, host systems' plumbing), the npm package `easyecs-native` (npm's `easyecs` is
      another project's; the owner kept `easyecs-native`, L50) and the Go module `.../bindings/go/easyecs/v4` (the fixed functions
      through a table the generated package binds at init); the writer now writes only a project's exports, as
      `easyecs-world` in every language, depending on exactly the packages' version (`Writer.Fixed`,
      `Writer.PackageVersion`; 1,616 generated lines for the smoke world, was 2,175), and deletes an earlier version's
      files. `tools/native/bindings.sh` stages them with Directory.Build.props' version (sources at 0.0.0; Go's major in
      its module path, checked) and `--check` runs each registry's checks; the Release workflow (owner's dispatch only)
      bumps Go's major, tags `bindings/go/easyecs/vX.Y.Z`, publishes the crates and npm before NuGet (Trusted Publishing
      only; the owner publishes a package's first version by hand, L51: the verify skill's release section) and NuGet packs EasyEcs.Native. Proof:
      `BindingsWriterTests` (the generated files declare no fixed function and pin the version; the published packages
      declare every fixed function, Go's table in order, the ABI version, statuses and module path); smoke.sh's four
      languages over the staged packages (cc 13.3, rustc 1.97 + clippy, node 22 + koffi 3.5 + tsc, go 1.24 + vet);
      `bindings.sh --check` (rustfmt, clippy, `cargo publish --workspace --dry-run`, `npm pack --dry-run`, gofmt, vet,
      build); `tests/EasyEcs.Native.Package/package.sh` (packed into a folder feed, a fresh project referencing
      EasyEcs.Native alone published with PublishAot + NativeLib=Shared, the four smoke programs over its library and
      the packed writer's bindings), all passing locally; CI runs the last two in native-aot. Unit tests 6,126 passed (1 skipped) on net10.0 and net11.0; Release build
      0 warnings. Docs to-dos and decision drafts: docs-todos.md "N5".
- [x] **N6. Docs to-dos** (WP6, for the docs pass): `guide/interop.mdx` + zh, `samples/Interop` (the cleaned-up
      prototype), README, the public skill, decision records I1-I5 and the `interop.md` records list.

## Finish (strictly in order; nothing of a later step starts before the earlier one is done)

Starts when every lane above has merged (owner, 2026-10-27: the refactor before docs and benchmarks, so docs and
numbers are written once about the final code).

- [x] **1. Directory restructure** (owner, 2026-11-08, L5, L6, L9-L12; D142; branch `feat-restructure`): the four
      projects in folders by concern (Core, Generator, the unit tests, the benchmarks; namespaces unchanged, a
      `.DotSettings` each), `tools/perf/` and `tools/docs/`, `docs/plans/designs/` and `docs/plans/owner/`, the guide
      in folders, `tools/agents.sh` reading every depth and failing on a map line naming a missing file,
      `docs/vite.config.ts` recursive. Left for the owner: `docs/scripts/build-demo.sh` (the bundle's
      `source.sha256` hashes the sources' paths, so it changed with the move and was stale before it) and the
      Cloudflare build-watch exclude of `docs/plans/*`.
- [x] **2. The exemplar pass** (every item below done; checked against the code 2026-12-28) (#169, `audit-code`; owner, 2026-10-27): every piece of code users read or copy in the
      most fitting form, new features included. Proof: outputs and README / page output blocks match, 0 B steady
      state, tests three ways, A/B no slower.
      a. **VoxelServer** (steps 1-3 and finish-scan 3 merged 2026-11-17 from exemplar-voxel; step 4 tried
         again on research-pair-filtered-rows, not kept; research-pair-draw-few (closed) made the zombie search 0.77 of
         its cost there, still 1.3-1.45x Pick: research-pair-wide-clusters and research-pair-hilbert-3d closed (the Hilbert key over two and three axes; the search is not held back by the key, research-pair-hilbert-3d), waits on a slice of the seekers; steps 5 and 6 done on research-voxel-pingpong; the leftovers
         on exemplar-finish, 2026-12-23, `voxel-rewrite.md` section 13: Terrain a plain loop the generator vectorizes, the
         water's cell form already tried and slower, the scent's not expressible (a generator gap, Q6). The region
         worlds (Q7) built on voxel-regions, owner L55: `voxel-rewrite.md` section 14; the pools
         that kept growing under worlds on several threads are fixed with it: `EmitPool<T>` is the world's, its lists
         all as long as the longest chunk needed, and `ReserveBuffers` reserves for its world beside the others'. Found
         on the way and fixed 2026-12-28: a plugin that makes a `Prefab` of its own components never unloaded, as the
         prefab's world kept their bits in use) (`voxel-rewrite.md` steps 1-6, 8, 9, owner answers in its section 9): bool splits
         (`Body.OnGround`, `Exposure.Sunlit`, Input, Visible), Viewers long, SetAbsent, FireDamage per row; `[Accumulate,
         Sum] Stats`, `SendPackets` -> `[Drain]`, `ReserveBuffers`; AOI without the World; pairs (Keep + Acquire,
         ChunkRing deleted, Pickup with `[Neighbor] ref`, item merging through symmetric pairs); water in the ping-pong
         form (Commit and NextFluid deleted, the cell form if feat-inner-loops item d shipped it); the scent as one
         `[GaussSeidel]` step with `ColdStart` / `Sweep` (Ground / Red / Black / NextScent / Settle deleted); Footing
         and Terrain as element / cell methods; two region worlds with `MoveEntities` at the border (ghost rows); the
         34 `UpdateInGroup<Simulation>` -> the default group (`finish-scan.md` 3); line count and `--schedule` before /
         after; README, the voxel-server page's output and `check-sample.sh`.
      b. **The other samples, templates and demo**: the three `Checks` copies read the same; ScoringPlugin
         `GetOrAddBonus`; HotReload `Status` as `[ForEach]` + a reduction; Actors' `Storage.Save` -> a `[Drain]` method
         (`code.md` 4); MultiWorld `Border.cs` comment (why `CopyEntities` is not used there); GameLoop's counters
         (comment or `[Accumulate]` like BattleServer); one `Option(args, ...)` shape for the hosts' parsers and
         FakeClients alike (`code.md` 5); the template's `SpawnSystem` through `Instantiate(prefab, stackalloc
         Entity[n])`; the demo's Bounce / Fade `SimdMode.Off` (plain `[ForEach]` now that conditional structural
         changes vectorize, or a comment naming the reason) and `Groups.cs`' comment.
      c. **Benchmark worlds** (branch exemplar-worlds, 2026-11-17): BattleServer's `Battle` `[Accumulate]` (EECS086 exception
         already gone from GeneratorCorpus), `Weakest` `[MinBy]` and the kill feed were done before; now `KillFeedSystem`
         a `[Drain]` method, `Grunt` a `[Prefab]` type (Brute its variant, Hero a builder: a declaration holds no buffer),
         `CombatSystem` takes a `Fighter` `[View]`, `NearestPlayer` a runner over a `[MinBy] Nearest`, `NewRound`'s
         heal a lambda pass; regions kept, `kinds` added; `Reports.See` (`[Neighbor]`) behind `Sightings` and `LootValue` as an
         `[EntityMethod]` came back with fix-generated-dead-lines. Not done: `PlanningSystem.Plan` stays a `Mut<Goal>` with
         `SetIfChanged` (a `ref Goal` stamps every goal and replicates all of them; the page teaches Mut there, and the
         unrolled argmin needs a plain ref); WorldSimulation unchanged (no analyzer finding at any EECS id; its `Rng` and
         totals are the rules the Comparison ports share). A/B in the branch's report.
         - [x] **`generated-member-var-loops`**: EECS055 reports the loop with the type to declare
           (`Kernel.UntypedForTheGenerator`, decided in `ElementLoops`, so the analyzer and the generator agree). Teaching the
           generator the members instead means binding each such method a second time with the generated calls rewritten to
           their generic forms; a declared type costs the user one word. Proof:
           `GeneratorTests.ASpanTypedByAGeneratedMemberIsReported`.
      d. **Unit tests that show usage** (exemplar-finish, 2026-12-23): done. The tests of features written as systems
         (Systems/, Parameters/, Relations/, Lookups/, BattleServerTests) read and write through the generated members;
         the tests of the generic API (Components/, Entities/, Queries/, Indexes/, Storage/, Saves/, ...) keep it, as do
         hand-written twins and `IReduction` structs, on purpose.
      f. **Found missing from a-e on 2026-12-23** (owner, L56: nothing left out; L57: all of it in the newest forms, the
         benchmarks at full speed; findings and order in `docs/plans/designs/newest-forms.md`), before the docs pass:
         - [x] the small samples (HelloWorld, GameLoop, SaveLoad, MultiWorld, HotReload, Actors, Godot), the templates and
           the demo read again against every form merged after 2026-11-16, their last pass; HelloWorld was in no item of b (results of f per file: newest-forms.md);
         - [x] the two headline worlds (`newest-headline`), with several structural changes per vector loop (D183):
           newest-forms.md has each method and the rounds. WorldSimulation 9-24 % faster, BattleServer 6-8 %, the same results;
         - [x] the feature classes of `benchmarks/EasyEcs.Benchmark` (c covers its worlds only) and
           `benchmarks/EasyEcs.Comparison`: generic calls where a generated member exists, `SimdMode.Off` and suppressed
           EECS ids each with its reason; a class that measures the generic call or the scalar form keeps it and says so;
         - [x] the `<code>` examples in the XML docs of `src` (they are the API reference's, en + zh);
         - [x] code in the site itself: `docs/app/routes/home.tsx`, `docs/src/components/demo`, `docs/src/lib`;
         - [x] `samples/Interop`: merged 2026-12-25; C, Rust, Node and Go hosts print the same lines, CI runs each.
      g. **What is still slow** (owner, L60, 2026-12-24), before the bench sync:
         - [x] **records of several fields in vector loops** (`emit-records`, D182): one to four numbers of the lanes'
           size, several 8-byte ones at 512 bits only. The row loop's `Add` stays: its cost is the mispredicted branch,
           not `Count` in memory. A row emitted from a vector loop takes about half the time. `EmitSerial` against 984ae23b: docs-todos.md has the launches; it differs only under
           dynamic PGO, by less than launches of one binary differ.
         - [x] **VoxelServer's two zones** (measured 2026-12-24 by phase, 100 ticks from tick 900, 60-90 iterations a
           process, scratchpad `vz/`): one zone is not slower than the sample before the zones (50 players 10.6-13.7 against
           10.0-12.0 ms over six pairs, one reversed; 500 players 21.6-24.3 against 23.9-25.6): TickBenchmark's 22-29 ms at 50
           players is most likely a process not yet at its last tier (not tested on its own). Two zones against one at 2,000 players 71-86 against
           65-68 ms: about 15 ms wait for the fuller zone (713 / 1,287 players), about 10 the exchange, of which 6 are
           `ShowPlayers` walking the ghosts one by one (an index lookup and a `SetPositionIfChanged` each). Three threads a
           zone are level, two no better, one slower at 2,000; one zone after the other is slower. The crowd spread evenly takes the
           wait away and not the gap (five pairs: 57-60 against 61-66). Done: the ghosts' positions packed by client and
           unpacked in two passes, 5.3 to 2.0 ms, the exchange 9.0 to 5.7, two zones 65-68 to 61-63 ms over four pairs, the
           same crossings, packets and ghosts. The 5 ms left are about the exchange itself. TickBenchmark now warms up 100 iterations (120 recorded in two processes a
           case: 50 players 24 to 9-11 ms, settled after 80-100; 500 players 43 to 22, after 30), so L45's voxel row at 50
           players was measured before it settled; settled, it is level with a33ef351 (9.1-9.7 against 8.4-11.6 ms);
         - [x] **the rows merged as slower exceptions** (L45, L47, L54): none is slower on today's code (2026-12-25). Seven
           alternating launches against the code before each: Guard 10,000 rows 0.85-0.95x at 512 bits and 0.80-0.98x at 256
           (1 % passing: 0.95 / 0.98), Countdown 1.01x with the ranges overlapping (13.6-15.5 against 13.3-15.6 us); L45's
           access rows were fixed in the code and the voxel row was a process not yet settled (below). They were: against the commit
           before mimalloc, access 1.02-1.28x, a single entity with a filter 1.05-1.17x, change-tracking ticks 1.08-1.13x and
           the voxel server at 50 players 1.20-1.27x (level with TieredPGO off); TimerWheel's Countdown 1.06-1.15x; one lane
           written over 10,000 rows of which 1 % pass 1.06x (1.12x at 256 bits).
         - [x] **`Math.Clamp` beside a deferred change**: bounds that are the same for every row (constants, singletons, the
           caller's values) are tested once before the pass (`Kernel.Code.InOrder`); out of order, the method's own job runs
           and throws at the row that would. Bounds that differ per row still keep such a method scalar;
         - [x] **a method that destroys its entity and also reduces or emits** has its vector loop (D186): the pass asks
           `World.DestroysAlone` whether a target rule can take another of its rows away and runs the method's own job
           where one can. `samples/Interop` and `samples/VoxelServer` count and destroy in one method;
         - [x] **`SendFire` and `SendFireOut` of the battle server**: scalar because they count `bool` rows into an `int`, not
           for `Battle`'s `long`. Totals of any integer size now count rows from the mask (D185: 10-25x at 100,000 rows);
         - [x] **whether mimalloc earns its place** (owner, L61): it stays. Today's code with its blocks from mimalloc / the
           pinned heap / the C runtime, against a33ef351 (one round): WorldCreate 100k 0.28 / 0.63 / 0.32, Grow 100k 0.44 /
           1.15 / 0.70, Grow 4M 0.45 / 0.64 / 1.28, SetTogether 1.17 / 1.18 / 1.19. The rows of L45 were slow on all three:
           they are the code's, and are fixed there. The voxel server, warmed up, one zone, ms per 100 ticks before /
           mimalloc / pinned: 50 players 8.4-11.6 / 9.1-9.7 / 9.6; 500 23.9-26.0 / 23.4-24.5 / 23.4-24.8; 2,000 96.5-101.1 /
           88.4-96.8 / 83.0-89.1, so its 1.20-1.27x was a process not yet settled. **A container restart deletes
           `artifacts/native`: run `tools/native/mimalloc.sh` before measuring**, or worlds silently use the pinned heap;
         - [x] **a reduction written as a positional record** (`[Sum] partial record struct Stats(long Kills)`): folds into the
           record's properties like fields, its `Combine` and `Combine(new Stats(...))` read through the constructor; so
           does a singleton taken by `ref` as a running total. A property whose accessor computes (`get => field * 2`) is
           no longer taken for the field behind it: a component of an assembly built without the generator's records was
           read wrong;
         - [x] **bulk creation without handles** (merged 2066286e): `Instantiate(prefab, count)`, `Instantiate<T..>(prefab,
           count, values)` and `CreateEntities<T..>(count, values)` share one core with the span forms; 1,000 entities
           6.4-6.7 us against 8.0-8.5 with a span (10.5-11.2 before); EECS031 rewrites a creation-only loop whose handles
           nobody reads into them. Left for 2f: the measured benchmarks that still fill an array of handles nobody reads
           (`BulkComparisons`, the volley, `StructureComparisons`, `HierarchyBenchmark`, `ConsumeBenchmark`)
      e. Every code example of the docs (fences en + zh, the guides' full examples, the public skill, README),
         DocCheck at 0; L4 of `locality.md` (ZombieTarget, NearestPlayer, AOI).
- [x] **2b.** merged 2026-11-16 (exemplar-samples): the nine items of 2.b, MultiWorld's ghosts through
      `CopyEntities<Ghost>`, the template's wave in a pooled array (an Entity cannot be stackalloc'd), EECS092 counting
      a `[Drain]` as the clear; the demo bundle is stale until the docs pass rebuilds it. A2 still waits on 2a / 2c.
- [x] **3. Docs pass** (#141, `audit-docs`; owner, L56: a large restructure, by `docs/WRITING.md` and `docs/AGENTS.md`,
      with the skills `audit-docs`, `audit-naming` and then `verify`; planned per page in
      `docs/plans/designs/docs-pass.md` first): everything in `docs-todos.md` ("Sweep 2026-11-07" first), with the
      analyzer page's guard test (docs-todos: every id anchored, severities equal to the descriptors') committed with
      the page; DocCheck and ApiDocs at 0.
      - [x] The structure: the order from simple to hard, `guide/performance/vector-loops`, `bun run lint:coverage`
            (merged c34f6fc1, 2026-12-24). It names 69 of 276 public names in no guide page: the pages below bring it to 0,
            then it joins `bun run check`.
      - [x] **W5** (data, saves, production, entities-and-components, prefabs, project-structure) merged 2026-12-24.
            Its notes for later pages: `api.mdx` still says a copy "gets its own list" (shared until written), so does the
            `Entity.Clone` XML doc; `queries` teaches `Lookup<T>`; `systems` teaches `MaxRows` and `[View]`; once
            `voxel-regions` is in, `prefabs#reserve-buffers` and `dynamic-buffers#pool` say that each world's
            `ReserveBuffers` comes beside the other worlds'.
      - [x] **W1** (the analyzer page: every id, with its guard test) and **W4** (queries, singletons, changes/, threading)
            merged 2026-12-24; `lint:coverage` names 29. Found on the way and fixed: EECS116's fix was not in the
            provider's list (no IDE offered it); a source file with a `#` in its name ended the whole generator; DocCheck
            hid a generator's exception. Notes for later pages: `api.mdx` writes `Pairs(reach, into)` (it is `cutoff`)
            and the old chunk rule; `features.mdx`, D125 and the record at `decisions.mdx` "keeps 16 chunks" say 16
            chunks for a merging pass (about 64 of at least 32 KB); D22's title says thread pool (the library's own
            helpers); `cheat-sheet`, `glossary`, `features` lack lookups, lambda passes, run and masked forms,
            `[Accumulate]`, `[Drain]`, stage / pass / chunk. DocCheck on all pages: 20 EECS055 warnings left
            (ecs-principles, grids, migrate-from-arch / -friflo, vs-arch / -friflo).
      - [x] **W2** (pairs, interop, choose) merged 2026-12-24; `lint:coverage` names 10, all of W3's pages. Interop's
            program ran as printed from project references; `dotnet add package EasyEcs.Native` and the registries' packages
            wait for the first release: check them before the page goes live. Later: `api`, `glossary` (pair method, ordered
            table, cluster, cutoff, host system), `cheat-sheet`, `features`, README, changelog, roadmap and the public skill
            name pair methods, `[OrderBy]` and interop; `getting-started` links `choose`; records for ordering and interop.
      - [x] **W3** (systems, high-performance, vector-loops, grids, settling-steps) merged 2026-12-24, `choose` split
            into a cell method and a step; `lint:coverage` names none and is part of `bun run check`. Later:
            `samples/voxel-server#simd` is stale; a
            record for the halo exchange having no interior / ring overlap.
      - [x] After `voxel-regions` (merged 2026-12-24): the API reference regenerated, `ApiDocs` at 0 problems;
            `prefabs#reserve-buffers`, `dynamic-buffers#pool`, `diagnostics#trim` and the generated `Emit<T>` job in
            `threading` say that emit lists and a buffer reserve belong to the world.
      - [x] **W12** (the decision records; `designs/docs-records.md`): D115-D181 and the amendments, the roadmap. The
            records the notes above name are in: D125 (64 chunks of 32 KB), D22's title, D137 (ordering), D174-D176
            (interop), D167 (no interior / ring overlap). Later pages still link them.
      - [x] **W6** (the sample pages and READMEs, branch docs-samples): the learning order of the sidebar in the index and
            the READMEs, the voxel server page rewritten to the code. Left for W13: `docs/content/README.md`'s
            MultiWorld row and the `lint:seo` cap on `llms-full.txt` (over it already at bb125cd9).
      - [x] W7 (branch docs-learn): the learn pages, the battle server's walkthrough, the demo page.
            Left: the demo bundle's rebuild (`bun run demo:build`; `source.sha256` differs from the sources).
      - [x] **W8, W9** (help and comparison pages, docs-compare), **W10** (docs-shared), **W11** (docs-history), **W13**
            (docs-landing), merged 2026-12-25; then docs-rest: 113 of the 127 checkbox items of `docs-todos.md` settled, the
            API reference covers EasyEcs.Native, and the site search finds the page of all 114 expected queries.
      - [x] The 705 plain bullets of `docs-todos.md`, one by one (branches docs-bullets-a: lines 1-2456, docs-bullets-b: the
            rest): 700 checked (5 were inside a code fence); 92 added to the pages, 2 wrong statements put right.
      - [x] The demo bundle (rebuilt after every merge that changes its sources) and the owner's two calls (L68, L69: not built).
      - [x] The numbers and the final audit, 2026-12-31 and 2027-01-01: every sentence beside a benchmark checked against the run
            in 6, in both languages (`verify` and the release stay in 6).
- [x] **4.** The `arm64` CI job's first run (owner's dispatch, `owner-m4.md`, "Not on the M4"): a wrong runner label fails at once
      and is fixed then.
- [x] **5.** "Owner, after code": the M4 runs (`owner-m4.md`; two on 2027-01-02). Every open gate confirmed; two slower rows found, fixed
      and measured again (`Brake`, `Pick`); D199 stays; a Mac with Apple silicon keeps the pinned heap (D170), which took columns past
      2 GB for that (`PinnedLine`). The x86 prefetch run is not made (owner 2026-11-07; the gates' decision record says so).
- [x] **5a. Home page, README, comparison** (owner, L63), before 6:
      - [x] **Comparison cases** (merged 2026-12-25): Arch 2.1.0 -> 3.2.0 (the others are at their latest stable
            release); new cases: arithmetic under a condition with a total (with a hand-written Friflo SIMD loop), and
            neighbor search; saves with Arch.Persistence; every other library in its fastest measured form (Friflo's
            direct changes in the tick and the toggle, Arch's structural queries and chunk spans). Every number measured
            again in 6.
      - [x] **Home page and README** (home-readme, merged 2026-12-25): the method beside the loop the generator writes; cards
            for pairs, grids and other languages; `bun run sync:readme` writes the README's numbers from `bench.json`
            (`bench.sh --sync` runs it, `bun run check` checks it). After 6: the headline "The fastest ECS" with the new
            counts, kept (L83): of 42 comparisons 37 ahead, 2 within the error, 3 slower (run 53069329876).
      - [x] **The home page's code** (owner, L64, L65; the numbers come with 6): the most impressive loop the generator writes in place of the movement loop,
            real emitted code; the biggest lead ("44x", measured 2026-10-23 against Arch 2.1.0) measured again.
- [x] **5b. Benchmark coverage before the rerun** (owner, L71), merged 2026-12-25 (bench-pages, bench-cases): numbers for the
      vector loops, pair methods, interop, `[Consume]`, `[EntityMethod]`, `MaxRows`, fusion, lambda passes and cold starts;
      random access by handle and many small tables against the other libraries; the Index, Relation, Bulk and Conditional
      cases corrected (they favored EasyEcs or measured nothing).
- [x] **5c. What 5b found** (L60; branch bench-cases): random access by handle behind DefaultEcs, `RelationComparison`'s rows
      that vary by launch, Friflo's 512-bit row, DefaultEcs' row at 1,000 kills.
      - [x] **Relation's slow launches** (closed 2026-12-31: the last three full CI runs show none; about 40 us where the others take 21, in every library). Shown on 2026-12-26: the
            machine has phases, up to about a second long, in which reads past the L2 slow down. A probe timed four copies
            of the row's world, a random walk over 64 MB and plain arithmetic, side by side, for 26 processes and 1,423
            samples: in both slow samples all four worlds slowed at once (24 to 40-43 and 33-36 us) and the walk with them
            (147 to 202 and 195 ns), the arithmetic did not (1.05 ns), no CPU time was stolen, and the same process on the
            same pages was fast again in the next sample. A BenchmarkDotNet launch of that day shows such a phase: warmups
            at 22 us, iterations at 43, 50, 36, 24 and 23. So for these it is neither the compiled code nor page placement;
            what slows the memory is outside the process and not visible from the VM. Ruled out as well: huge pages
            (`AnonHugePages` 0 kB in slow and fast samples alike), the process's footprint (Friflo padded to ours shows
            it too). **Open:** launches slow from the first warmup to the last iteration (41 us, a4 round 3), which the
            probe did not catch; a longer phase would look like that, but none was seen.
      - [x] **Memory of the links** (2026-12-26, merged e7c2d6e5): a link is 16 bytes instead of 20 (its source was never
            read), building them up 2 % faster; growing by half instead of doubling dropped (docs/owner-review.md).
- [x] **5d. The CI run of 2026-12-25** (owner's dispatch, 940c9b72): 11 of 13 jobs green; the AOT job's check and the ARM64
      test's list of exceptions fixed after it. Both jobs stopped there, so their later steps are proven by the next dispatch.
      The second dispatch (331e6018): 13 of 14 jobs green, all 6,893 tests on ARM64. The ARM64 job's last step,
      `tools/perf/inlining.sh`, found three jobs over wide components left as calls: the 256-bit loop, dead there, was
      imported and inlined, for its guard asked a property and no intrinsic. Its guard names the instruction set now
      (branch arm-inline; reproduced with DOTNET_EnableAVX=0). Proven on ARM64 by the third dispatch
      (51877477238, 6d2f6efb): 13 of 14 jobs green, `arm64` and `native-aot` to their last step. The one left, doc-snippets,
      found the live demo not rebuilt after the generator change: rebuilt with 5c's core change, proven by the next dispatch.
      The fourth dispatch (51942904024, 1a46ce6f, 2026-12-26): all 14 jobs green. Known: without AVX
      on x64, `Share`'s interleaved loop is dead and inlined the same way (`Interleaved.IsAccelerated`); no CI job runs that.
- [x] **5e. Slower and level rows** (owner, L72; before 6): a CI run of every comparison class (the workflow's temporary
      push trigger; screening only, not synced) gives the rows where the lead over the fastest other library is below
      1.25. Each is studied (`audit-perf`: the cause from the machine code or a profile, a fix measured by A/B at 0 B with
      nothing slower) until it is a clear win or its cause is shown to be out of reach, and that cause is written here.
      The screening run (51867975357, 2026-12-26, 1ed2cbe9; 41 rows): 29 lead by more than 1.25. The other 12, the lead over
      the fastest other library, and where each stands:
      - [x] `RandomAccessComparison` 0.32 (DefaultEcs), closed 2026-12-27, still behind: direct row addresses merged (3a115733,
            D187), 14-16 % faster. The cause of the rest is the storage: an access reads the entity's 16-byte record (version,
            table, row) and then the row, where DefaultEcs reads a 4-byte map and its pool and does not check that the entity is
            alive. Records of 8 bytes were tried (D187). `world.Prefetch` (D188) helps past one core's L2, which one component
            of 100,000 entities does not reach on the VM. The comparison page says both.
      - [x] **Random access, one more try** (owner asked again what is slower), closed 2026-12-28, nothing shipped: an index by
            entity id for one component (version and row, 8 bytes an entity) does not get level. Laid out by hand, without the
            cost of row moves, it takes 41.8 us through a handle at 100,000 entities where today's path takes 63.1 and
            DefaultEcs 21.0; held by the loop over 8-byte ids 29.4. The cause: at 10,000 entities, all in the L2, about a third
            of the gap is there already (27 instructions and 11 loads a hit against 14 and 6); the rest comes
            as the 16-byte records outgrow it (inferred from the sizes; no cache counters were read). Without the version check a 4-byte map is level, so the check, the
            entry's size and the handle's world are the distance. Two instructions fewer on today's path: level. Numbers in
            D187's "Considered"; the verdict and what would change it in `docs/owner-review.md`.
      - [x] **A list of handles that keeps its rows** (owner, L77 and L79): `EntityList`, D195 (its numbers, where it loses, what was
            tried).
      - [x] **A pass over an `EntityList`, and a cheaper check after rows moved** (owner, L80): `targets.ForEach(lambda)`, ahead of
            DefaultEcs at every size while no row moved, and moved entities found through the world's ring of them; D195. Merged 2026-12-30 (1e20c5f7): a tick that
            replaces 1 % of a list's entities is level when the list is not walked and 6-17 % faster past 10,000 when it is. Left: the CI
            numbers of `EntityListBenchmark` and `RandomAccessComparison`, with the site's rerun.
      - [x] **Many rows chasing few entities** (found in the CI run 52473752493, `LookupBenchmark.Chase*` at 100,000 slower than in
            October): the pass prefetched targets that never left the cache. A run's ids are sampled now (D147): 430 to 250 us, in
            parallel 127 to 66. Scattered targets and a fused walk at 262,144 entities level.
      - [x] **The same for a vector loop's chases** (gate: the last-level cache): one `ChaseGate` for both forms (D147). A hot world past
            the last level was not measured: the VM has 260 MB of it.
      - [x] **`EntityId ==` on ids in registers** wrote two halves to the stack and read them back as one word (a store that is not
            forwarded). The operators take their operands by `in` and compare one word: "every neighbor but myself" 6.6 to 0.56 ns
            an id, 6.6 to 0.50 ns a handle. Two lists compared element by element are level: over ten launches each, before and
            after, a launch lands on about 860 or 1,200 ns per 1,000 (likely the branch layout the JIT picks from its profile; not proven).
      - [x] **Samples, demo and docs against the public API** (owner, L78; repeated 2026-12-31 on cafec04d, nothing older or missing found), checked 2026-12-28 on 3c699cfe: of the 373 public
            names of `reference/`, every one a user calls is in `api.mdx` and the guides, in both languages, except
            `ComponentSet.ContainsSingleton` (guide) and the generated members of `ChildOf` and `EntityRandom` (`api.mdx` lists the pattern
            `SetX`, not each); no sample, template or demo file uses an older form. VoxelServer's water stays hand-written
            (cells tried three times and slower, D133), its scent cannot be written as cells. Each loop without a vector form
            in the samples and the demo listed again with the merged generator (EECS055 as a warning): 14, each for a reason
            of its work (a key probe, a list per row, a write into the host's buffer, a flag beside an 8-byte tick). Two came from
            the generator and are fixed (branch `record-equality`): a record struct's `==` is compared field by field (0.05-0.85 of the
            row loop's time, `RecordEqualityBenchmark`), and a refused condition names its key probe, not "from bool to bool". The
            entries named above were added since (checked 2026-12-30). Left: the same check repeated on the final code (docs item 3).
      - [x] `RemovalComparison` 0.98 at 10 and 1.22 at 1,000 (Friflo), closed 2026-12-26: a tick split into its three parts
            (a timing probe on the VM, two runs, level with each other). Per entity at 1,000, EasyEcs against Friflo: giving
            the component back 10.6 ns / 17.4, removing 22 / 36 (Friflo's holds its callback and the visit), the
            `[Removed<Buff>]` pass 14. The pass is what 10 removals show: about 60 ns to run the system plus 14 per word with
            a removal, against a list Friflo filled in its callback. The word's rows come from an exact mask already
            (`WordTicks.Rows`), so what is left is reading the word's summary and the row. A log of removals would visit the
            same rows (owner-review.md, C17), so there is nothing to build.
      - [x] `RelationComparison` 1.01 (Friflo): done, D190. A dropped link is found by its place in the buffer: 20.8 -> 18.4 us
            (Friflo 19.1-19.9), `FollowAndCount` 18.1 -> 14.1. Links in runs of an array were as fast to drop, but up to 1.7
            times slower to add and up to 3 times the memory: not built.
      - [x] `OperationBenchmark` Entity 0.95, EntityBatch 1.01, Singleton 1.00 (Friflo): done (D189), cold branches hold the
            entity, a singleton the condition reads and a batch loop's index. On the VM Entity and EntityBatch lead Friflo
            by 6.5 and 4.9 times. Singleton is level: its condition flips each pass, so every row takes
            the branch and no vector form can win. Trying one 512-bit vector per pass cost it 8-10 % until ColdRows kept
            what rows did from pass to pass (0.99-1.05 of the scalar loop alone).
      - [x] **Cold branches slower than row by row** (D189, `ColdBranchBenchmark`, three rounds): a batch loop whose rows take the
            branch 0.91-1.03 (was 1.10-1.13), over rows with holes 0.98-1.05 (was 1.03-1.10), `Fallen` with holes at one row in
            ten 0.86-0.93 (was 1.08-1.14). A loop with nothing for its vector form runs the method itself (`Asked`) or uncut
            (`Pieces`); a masked word's rows go from one set bit to the next (`PassingRows`). Left: `Fallen` without holes at one in
            ten is level with row by row (1.01-1.03; it was 0.92-0.97), its row loop the same instructions at another address.
      - [x] `ParallelQueryComparison` 1.06 (DefaultEcs): done, D192 (branch `parallel-query`). It was scalar: the nearest of 16
            points of two private `static readonly float[]`. Vector loops now read arrays of such fields (`Kernel.Arrays.cs`:
            at constants, at an unrolled loop's counter, as a table), their length tested once per run, and a caller's `ref`
            into any static field the method reads runs row by row (`Shared/BodyMemory.cs`). On the VM 437-727 us -> 118-173
            (six interleaved rounds; DefaultEcs 494-908). CI's number is still to be taken.
      - [x] **A deconstruction of a table's element in a helper's loop** (`var (x, y) = waypoints[i]`): done, D193 (branch
            `deconstruct`), with a type's own indexers inlined, private fields of structs read and written, and an inline array's
            elements broadcast where they are used, so 16 steps of pairs fit the 32 locals the JIT inlines. `ParallelPassBenchmark`,
            `ChunkSizeBenchmark` and `ParallelRunnerBenchmark` measure threading over a slow body: their route now has a length
            known at run time, which keeps the method row by row. Left out: `foreach (var (x, y) in points)` and a struct with a
            tuple field, both with their reason in EECS055.
      - [x] `DisableComparison` 1.10 at 100 (Friflo): 45 us, of which the pass over 100,000 awake rows is to be told apart
            from the 200 tag changes (5c) by a profile. On the VM 29.5 us: the pass 26.7, the tag changes 2.2 (11 ns each),
            choosing the units 0.3; there 0.91 of Friflo's time, CI's 1.10 not reproduced.
            Cause (2026-12-26): the pass is scalar. A sum into the caller's own variable
            (`[ForEach] static void Sum(in Vigor vigor, ref long total) => total += vigor.Value;`) runs row by row, while the
            same sum into a singleton (`Kernel.RunningTotals`), a `Reduce<T>` or an element loop's variable is a vector loop.
            Built with "One table of reduction operations", next: 41 us to 11 at 100 switched (three
            interleaved rounds, 0.27-0.32), 0.92-0.94 at 10,000, where the tag changes are the cost. CI's number is still to be
            taken.
      - [x] **One table of reduction operations** (L76; D191, branch `reductions`): `Kernel/ReduceOp.cs` holds `+ * & | ^`, Min and
            Max, each with its identity, step, fold and written forms, and every place that reduces reads it, the analyzer's
            EECS065 / EECS086 too. New destinations: a caller's `ref` number, bool or struct of them. A `ref` that lies in a row
            the pass reads is found once per run (`LaneKernel.Holds`) and that run goes to the method; the row form had the same
            wrong result. `ReduceOpTests` (every operation, lane type and destination, holes), `ReduceOpBenchmark`. Memory
            without an address before the rows run (`Lookup<T>`, World, Entity.Get, a tile's cells, a buffer's or an array's
            elements) that holds the variable's type keeps the method row by row, on the variable itself (EECS055,
            `Symbols.Unlocated`, `ReduceAliasTests`); so does a loop that marks rows or emits records for a `ref` of a type its
            components hold.
      - [x] **A sum through `Lookup<T>` into a caller's `ref` of a type T holds was slower than before D191** (D191, branch
            `lookup-sum`): the variable is looked for once per pass (`Lookup<T>.MayHold`, two comparisons with the address range of
            the world's columns; `Holds`, a search of the tables only once the pass has run 32 rows for each), and the rows
            run on the copy where it lies in none. Against the form on the variable, three interleaved rounds: 10 rows 0.82-0.88
            (38-40 -> 32-34 ns), 1,000 rows level. The chain through memory named here before was not the cost at 1,000
            rows: with it gone the time stays. Against the untested copy of 3fa4271d, 1.02-1.06 at 10 rows (the test) and
            1.04-1.08 at 1,000, narrowed down but not explained (branch `deconstruct`, three interleaved rounds each of
            `ReduceOpBenchmark.Targets`): it is the test's code in the runner. 1bae130c with that test replaced by `false`, and
            all else as it is (`MayHold` before the pass, the job's field), takes 0.99-1.00 of 3fa4271d's time; 1bae130c's Core under
            3fa4271d's generator 0.98-0.99; 1bae130c whole 1.06. So not Core, the tables' or columns' addresses, the prefetch gate,
            the pass before its runs or the job's size. The test does change the loop the JIT writes: its condition stays at the
            top, with a jump back per row, where the untested loop has it at the end; written as a `do` loop it has it at the
            end again, the instructions of 3fa4271d's, and still takes 1.06 (one round), so that was not kept. Left are the
            registers and where the loop lies: it starts at 0x7E of the method in both fast builds and at 0x85 and 0x87 in the
            slow ones, but the instructions timed alone at 16 offsets took 1,620-1,735 ns at each, and the JIT's alignment
            settings change nothing in a release runtime. To try, if the 5 % ever matters: choose between a job with the test and
            one without before the pass, by `MayHold`. Found with it: a component read through an `Entity` a component holds, or one an
            index found, was summed into a stale copy (`BodyMemory.ReadsThrough`).
      - [x] **EECS055 said a gather loop is "up to 1.1 times as slow"** (branch `deconstruct`): it was up to 1.8 at 10 rows and 1.17 at
            1,000, light body or heavy, and faster over 100,000 wherever the targets live. A run of fewer than 16 rows is the
            method's now (0.63-0.92 of the time at 10 rows where the gathers lost most, level from 16 up), and the text names the
            sizes (D131). Left: the row loop of such a job takes 1.12-1.39 of the plain row job's time at 10 rows; why is not
            looked into.
      - [x] **A gather that reduces kept a call per run** ("too many locals"): `ForEachBatchRuns` called the job at three places, each an
            inlined copy of its loops. The runs between gaps are a method of their own (D194), level everywhere, and
            `inlining.sh` runs LookupSumBenchmark by default. The walks' inlining budget (`InlinedWalkOperations`, 16) was swept
            with three copies and could be swept again.
      - [x] `OperationBenchmark` Iterate3 1.03 and Iterate2Simd 1.04 (Friflo), `FragmentationComparison` 1.20 at 16 archetypes
            (Friflo's hand-written vectors): vector loops already. Measured by size on the VM (2026-12-26, two rounds):
            Iterate3 leads Friflo by 2.6 at 1,000 entities (0.18 us against 0.47), 2.1 at 10,000 and 1.2-1.3 at 100,000:
            memory bounds it there. Iterate2Simd runs one hand-written loop in every library (`SimdMove.Run`), so only the
            walk to it differs: 1.16-1.19 at 1,000, 1.11-1.19 at 10,000, 1.12-1.18 at 100,000. Fragmentation at 16
            archetypes: 1.07-1.09 at 100,000 units, level (1.00-1.04) at 10,000.
      - [x] The walk from one table to the next (2026-12-26): nothing to build. The hand-written AVX-512 loop run over our own
            column memory against `world.Update()`, per table: 390 rows 25.4 / 27.3 ns, 1,562 rows 99.3 / 101.6, 6,250 rows
            396 / 399, one table of 100,000 rows 6,323 / 6,350: a table costs 2 to 3 ns. The 13 ns seen at 10,000 units in
            16 archetypes are misses in the L1: columns of 4 KiB and more all start at the same offset of a page, so
            16 tables of 625 rows want 16 lines of a set of 12 ways. Starts moved apart (`docs/owner-review.md`) took that
            size from 42 to 29 ns a table, and were not kept.
      - [x] Prefetching (owner, L74), on D147's gates, no second mechanism; each measured inside the L2, just past it and past
            the last-level cache: (1) Core's calls over a span of handles (their records, then their rows), no API change;
            (2) the walk of a relation's followers; (3) a loop over handles in user code, which no pass sees: a prototype and
            its numbers, and the owner decides when it needs a public API. In a vector loop's straight walk the hardware
            prefetches already, and D147 found nothing to gain: not tried again without a new reason.
            Results (2026-12-26): (1) `SaveEntities` prefetches its ids' records, 1.2 times faster past the L2 (merged
            e7c2d6e5, D147); the row stage, Move and Copy gain nothing; (2) slower or level, dropped; (3) on 10,000 handles
            58-60 -> 43-45 us in a world of 100,000 and 341-352 -> 240-252 us at 16M, level inside the L2 with the gate (the
            5-11 % seen first came from single launches). Without the gate 1.44-1.48 times slower there, so user code
            cannot do it well alone. The owner wanted the API (L75):
            shipped as `world.Prefetch<T1..T9>(entities)` (D188).
      - [x] **Whole launches 1.3-3.4 times slower** (the final CI run 52817746829, `EasyEcs_Direct` 14 or 49 us by launch): the
            loop's vectors kept in the frame over the rare call that marks rows or grows the list of records, the frame's place
            drawn per process. Done, D196 (`CallsLast`): stores first, integer totals folded beside the call.
      - [x] **The other rows whose launches fall into two groups**, screened on the CI's Zen 4 with `tools/perf/launches.sh`
            (run 52873131697, 10 processes each, before D196's commit): `SlicesBenchmark` Form=Entity is D196 (62 or 108 us,
            changing with every 16 bytes the stack moves; its mark was written before its stores, now after). `EntityMethod`
            8.5-10.1, no groups. `MicroBenchmarks.Churn` 245-356 by process, the stack making no difference; the 602 of the full
            run did not come back in 20 processes, cause not known. `SingleEntityBenchmark` with one component 10 or 15-20,
            in the hand-written form in the full run too, varying with the stack without a period: not proven, the suspect
            is the 32-byte unaligned store that zeroes the frame of the benchmark's method, which holds all 12 cases.
            `RemovalComparison.EasyEcs_Removed` at 1,000 was not screened: read it in the next full run.
      - [x] `OperationBenchmark` Toggle 1.23 (DefaultEcs), closed 2026-12-31 (D200): a pass left its row loop and read its table again
            after every change, its own entity's included (about 20 ns each). It goes on now: 461 -> 254 us on the VM, DefaultEcs
            748. `ChangeInPassBenchmark` 382 -> 186 (method), 408 -> 286 (`Query`), single `Set` / `Remove` level.
      - [x] `OperationBenchmark` Singleton 0.97-1.05, closed 2026-12-31: the case was wrong. A changed cell flipped what the next
            fighter compared with, so 99,999 of 100,000 changed cell at every pass although none moved: a chain no library can
            run faster. The grid's origin drifts now, one fighter in fifty changes cell, and `--check` compares the counts:
            39 us against Friflo's 232.
      - [x] The full run of 2026-12-31 (52955538165, Intel 8370C, 512 bits, code before D200): no vector loop slower than its method. Three
            components 1.03 (Friflo): 3.2 MB of columns against 1.25 MB of L2, every library waits for memory (1.4-2.2 on the
            two EPYCs). Removals at 10: 0.90, the misses of the ten entities, as closed above. Handles in shuffled order 0.52.
      - [x] **D200 made passes that change nothing slower**, found by the full run on 5863a9e0 (53007573318, EPYC 7763, 256 bits):
            `MicroBenchmarks.ForEachIterate` 11.5 -> 37.8 us, `ForEachWrite` 9.5 -> 11.9. The test after a change is a call in the
            row loop, which kept a job's floats in the frame at every row. Fixed in a61f7332: the loop that goes on is a form of
            its own (`Changing`), taken from the first change on. Against the code before D200, both sides with mimalloc:
            `ForEachIterate` 1.00, `ForEachWrite` 0.99, `CreateAddDestroy` 0.99, `ChangeInPassBenchmark` 0.52 (method), 0.64 (two
            changes), 0.83 (`Query`); Toggle 0.56. That run's numbers are not published; the site's come from the next one.
      - [x] **The published run** (53069329876 on 95683b53, 2026-12-31, Xeon 8573C, AVX-512; 74 classes): level: 1,000 removals 0.99 and
            16 archetypes 0.97; slower: 256 archetypes 0.96 (DefaultEcs), 10 removals 0.82 (Friflo), handles in shuffled order 0.42
            (DefaultEcs), each with its cause above. No row points to a regression against the two runs before it.
            Found while checking the text: `EntityList.Prefetch` gains nothing that repeats over the plain `foreach` in three
            CI runs (past 10,000 entities 8 % less to 9 % more time, within 3 % in the last run)
            (taken out, L82); a reduction holding a nested struct runs row by row (docs/owner-review.md).
      How (owner, L73): SIMD and unconventional forms are tried; one general mechanism per concern, no special case for a
      benchmark.
- [x] **5f. The owner's list for the vector loops** (built: D197 (1, 2, 3), D199 (4), D198 (7b); `FRAME=1 tools/perf/loopbound.sh` (5); (6) runs on Linux, and links on macOS (the M4's `checks`); 7a and 7c not built, docs/owner-review.md; (1) and (4) are for ARM64: correct by CI's ARM64 job, measured on the M4, D199; L81; before 6, whose full run waits for it). Measured by the owner on an
      M4 (ns a row, best of several rounds, results checked against the generated loops):
      - [x] (1) ARM64: the 128-bit `Interleaved.Load2/3/4` and `Store2/3/4` pin their column at every call, six frame stores per four
            rows: pin once before the loop. `Fall` 0.513 -> 0.366 at 1,024 rows, 0.498 -> 0.368 at 10,048. Not `AsPointer` as
            it stands: a tail's copy may lie in an array that is not pinned.
      - [x] (2) Fields that take the same operation stay interleaved: a constant of one field is a vector with a neutral value at the
            others (`+0f` for a subtraction, `-0f` for an addition), a condition of one field a mask at its places. `Fall` 0.232 and
            0.408; `p += v` of three fields takes `Load3` today. x64 so far only estimated (llvm-mca, against LLVM's code): measure.
      - [x] (3) Integers under a mask `m`: `x -= 1` is `x + m`, `x += 1` is `x - m`, `x = 0` is `AndNot(x, m)`; `a > 0 && b > 0` is
            `Min(a, b) > 0`. `Hurt` 0.179 -> 0.129.
      - [x] (4) Constants of a loop of a constant number of steps are made before the loop over rows. `Seek` 2.79 -> 2.41. Also
            `Create(0)` / `Create(1)` in a reduction's loop without a mask.
      - [x] (5) A check that a hot loop stores nothing to the frame and makes no constant in it.
      - [x] (6) macOS: `tools/native/bindings.sh` uses GNU `sed -i`; the Rust bindings fail to link (`+verbatim`).
      - [x] (7) Its optional items (the owner, 2026-12-31: all of it is done, by a simpler or better way where there is one):
            `Seek` keeps the index of the nearest and looks the target up once at the end (4-5 % in Rust); a product and a sum fused
            under `FloatMode.Fast` (10 % in Rust; the last bits change, so never by default); a column per field (fastest, but it
            changes the storage and what `ref` means: first against D90's measurement).
      - Measured by the owner without a gain, not to be tried again: `Cool` and `Hurt` at 8 or 16 rows a step, `Seek` with `Min` for
        its compare and select, or at 8 or 16 rows.
      - How (1) and (2) are built: (1) table columns never move (native blocks, pinned arrays), so only what else reaches these loads
        needs care: the tail's copy becomes a pinned array, the other callers are checked one by one, and no call pins. (2) not a
        second loop but the flat one (`Kernel.Flat`), a statement carrying the fields it applies to as a mask.
- [x] **5g. A generated member of the wrong component** (found by gate 102, 2026-12-31: a new test component `Ward` took `SetWard` from
      `ChangedTests`' nested `Ward`, silently). EECS140 warns where a generated member's component is not the struct its name means there.
- [x] **5h. Integer division in vector loops** (found 2026-12-31 by the full CI run 52906579350, whose machine has no AVX-512): the quotient
      of 256-bit lanes converted through longs, emulated on AVX2, 1.39 times the method's time there. Converted directly, and by a
      constant as a multiply (D127). In that run it was the only vector loop slower than its method.
- [x] **5i.** `MaxRowsBenchmark` generated 1.10-1.25 of the hand-written step: about 6 ns a request, the same on the VM. The generated step
      destroys each request after its method, so the next run finds it gone; the hand-written one copies the keys and destroys them all in
      one call first (`DestroyLogBenchmark` has the same gap between the two). Kept: destroying them together at the end would let a
      method that queries the world see requests already served.
- [x] **6.** The numbers are in (run 53069329876, synced; the temporary trigger removed from benchmarks.yml); CI green on
      the final head (run 53139493785), the full gate green; the session links left the commit messages (L59,
      2027-01-01: 2,791 commits rewritten once, signed again, the same tree, cited hashes followed); then master, the
      bindings, the release and the finished branches (the owner, 2027-01-02).

## Done this round (for the record)

Merged before 2026-11-07, details in git and in docs-todos: the pair form and symmetric pairs (L2, 8e), ARM64 parity,
the call inliner, G1, microarch M0-M3, the prefetch gates, borrowed ideas, the distance field, the generator's stage
catches and reason texts (8b, 8d, 8f), foreign bodies (8g), MoveEntities' `ArriveRows` (8i), switch masks (8j),
`[ForEach(MaxRows = N)]` (G10), streaming stores, ping-pong steps and fewer copies (11, 12a-e), the generator gaps
(G0, G4-G6), the inliner's limit checked, the owner's calls (a)-(f), huge pages and page faults, #153 / #157 / #159,
the flaky allocation tests, the Native AOT tables on x64, WP0 / WP0b / WP2 / WP3 / WP5 / WP5b (1)-(4) / WP1 step 1.
Settled by the owner on 2026-11-07 (records in docs-todos "Sweep 2026-11-07"): the Enter out-tile, the lane-shift
helper, `Rows()` turning, the page-fault attempts not kept, `[Accumulate]` sharing a stage, the ping-pong read entry
(the fix shipped), the countdown timers (owner-review); mimalloc chosen for native columns (C19).
