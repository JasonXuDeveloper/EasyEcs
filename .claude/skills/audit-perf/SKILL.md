---
name: audit-perf
description: "Look for the next performance win in EasyEcs - borrow from Burst, CUDA, stencil codes, OpenMP, MPI, OS schedulers, databases, HPC runtimes (Halide, Kokkos, TBB, Legion), LLM serving (vLLM) and newer .NET (10) features, find where the runtime or the generated code leaves speed on the table, and prove every change with BenchmarkDotNet. Use for a performance round, before a release, or when asked to \"optimize further\" or to research an idea. Triggers: \"faster\", \"optimize\", BenchmarkDotNet, A/B, regression, allocation, NativeMemory, mimalloc, roofline, memory-bound, compute-bound, bandwidth, arithmetic intensity, 性能, 优化, 更快, 基准, 研究一下, 带宽, 访存瓶颈, 计算瓶颈."
metadata:
  internal: true
---

# Performance research and audit

Performance is the first constraint (AGENTS.md); GC is part of it. This skill finds the next win and proves it. It owns
no files: a finding is built by the skill that owns its files (`audit-core`, `audit-generator`, `audit-vector-loops`) or in
its own worktree.

## Where wins come from

1. **The user's code, rewritten by the generator (Burst's idea).** The user writes the plain form; the generator
   emits the fast one. Look at what users write by hand that a generated form would run faster:
   - per-row scalar loops that `Kernel.Vectorize` could turn into `Vector<T>` loops (`audit-vector-loops` has what
     qualifies, side effects and the proof): count the EECS055 / EECS056
     reasons over `samples/`, `BattleServer.cs`, `WorldSimulation.cs` and the docs examples; the most frequent reason
     is the next form to support (mixed lane widths, struct fields, masks, wide rows are done: D68, D90);
   - work a parameter does per chunk (`Reduce<T>`, `Emit<T>`, `Scratch<T>`, `Lookup<T>`, `Tile<,>`, `EntityRandom`):
     the hand-written versions are what EECS086-089 report;
   - schedule choices the generator can make: `Parallel`, `ChunkRows`, `Slices`, `[UpdateInterval]`, `[Consume]`,
     one-entity jobs (`[EntityMethod]`), runs of one system set across stages.
2. **Ideas from other fields**, each checked against what EasyEcs already does (decisions D67-D90):
   - **GPU / CUDA**: structure of arrays, coalesced loads (column loads, interleaved fields), warp-style masks (lane
     masks of passing rows), shared-memory tiles (`Tile<,>` with a halo), reductions in a fixed order;
   - **stencil codes**: halos, ping-pong buffers, sleeping tiles (`ChangedEdges`), tiled loops that stay in L1/L2;
   - **OpenMP**: `schedule(dynamic, n)` (chunk claiming, `ChunkRows`), `threadprivate` (`Scratch<T>`), `reduction`
     (`Reduce<T>`), `depend` (stages instead of a task graph, D76);
   - **MPI**: one-sided reads (`Lookup<T>`), moving owned data between ranks (`MoveEntities`, `SaveEntities`);
   - **OS schedulers and runtimes**: spin-then-park, few spinning threads (Go's scheduler), LIFO wake (warm caches),
     work stealing, futex-style waits, per-core state, false sharing (padding to 64 bytes);
   - **databases**: column stores, zone maps (`WordTicks` / `BlockTicks`: skip unwritten words and blocks), bulk ops
     by whole words (`SetAll`); vectorized execution (MonetDB/X100, DuckDB: batches of rows per call), morsel-driven
     parallelism (HyPer: small chunks claimed by threads, NUMA-aware), compiled queries (HyPer: the generator's job),
     radix-partitioned joins (sort lookups by target table before chasing them);
   - **LLM serving (vLLM and friends)**: paged memory (PagedAttention: fixed-size blocks and a block table, so
     variable-length data per entity, `DynamicBuffer<T>`, grows without fragmentation and blocks are shared
     copy-on-write by clones and prefabs), prefix sharing (one copy of identical values: shared or flyweight
     components), continuous batching (schedule per iteration: work that arrives mid-tick joins the next pass instead
     of waiting for the next tick), CUDA graphs (record a schedule once, replay it: the system set's switch, a cached
     stage plan), preemption and swapping (cold entities saved out and loaded back: `SaveEntities` for idle regions),
     FlashAttention (tiling and fusing passes that touch the same data: fuse systems over one table into one walk);
   - **HPC runtimes and compilers**: Halide / TVM (the algorithm apart from its schedule; autotuning the schedule:
     `ChunkRows`, `Parallel`, `Slices` chosen from measurements), Triton (block-level programs with autotuned block
     sizes), Kokkos / RAJA (layout and execution policy as parameters: one method, several layouts), Legion / Regent
     (tasks declare privileges on regions and the runtime finds the parallelism: our read/write sets), Charm++
     (over-decomposition and migratable objects for load balance: entities moved between worlds), TBB (work stealing,
     the affinity partitioner: the same chunk to the same thread each tick for warm caches), polyhedral loop
     optimizers (fusion and tiling of nested loops), GotoBLAS (cache blocking per level), ISPC (SPMD over SIMD lanes:
     the vector loops' model), NUMA first-touch placement, software prefetch for index chasing (`Lookup<T>`);
   - **low-latency systems**: LMAX Disruptor (ring buffers, one writer per sequence, mechanical sympathy), Seastar
     (shard-per-core, share nothing: a world per core), DPDK / io_uring (batching, busy polling), RCU (readers never
     wait: the copy-on-write archetype lists), mimalloc / jemalloc arenas (per-thread pools).
3. **.NET 10**: `Vector128/256/512` and `Avx512*` (compress, permute), `TensorPrimitives`, `InlineArray`,
   `UnsafeAccessor` (keeps PGO: checked), `AlternateLookup`, `FrozenDictionary`, `System.Threading.Lock`, `ref struct`
   generics (`allows ref struct`), C# 14 extension members, Native AOT (`IlcInstructionSet`, D108), dynamic PGO and
   guarded devirtualization. Read the runtime's source before assuming a behavior (thread pool spin, GC modes).
4. **The runtime's own overhead**: what a system costs per update apart from its rows (`SystemDispatchBenchmark`),
   what a pass costs per table and per word (`SparseBenchmark`), per chunk (`ParallelPassBenchmark`), per stage
   (`ParallelSystemsBenchmark`), per structural change (`OperationBenchmark`), per world (`MultiWorldBenchmark`).

## Method

1. **Research first**: write what the idea is, where it comes from, what EasyEcs does today, what it would change and
   which benchmark shows it. Read the decisions and the roadmap's "Dropped" list: a dropped idea comes back only
   with a new, measured reason.
2. **Prototype in a worktree**; keep the public API unless the owner approves a change.
3. **Measure with BenchmarkDotNet only** (`feature`, part 6):
   - the machine's speed moves about 13 % between sessions: compare variants only within one BenchmarkDotNet round,
     interleaved, never a number against one from another session;
   - `DOTNET_JitStdOutFile` listings of concurrent processes interleave: one listing file per process; after deleting
     the generated-files folder an incremental build does not write it again (touch a source file);
   - two jobs (`BenchmarkConfig.cs`): `--dev` (1 process, 3 x 150 ms warmups, 5 iterations, about a fifth of the
     time) while trying ideas and screening, holding the lock for minutes instead of hours; the default job
     (2 processes, two rounds) for every keep / revert decision and every number recorded. Both keep tiering and
     dynamic PGO on and start call counting at once, so the warmups reach Tier1 code; never shorten past that with
     `ShortRun`, `--runOncePerIteration`, `InProcess` toolchains or `TieredCompilation=0`, which measure other code.
     Filter to the cases a change touches; a full class is for the decision run;
   - a probe outside BenchmarkDotNet (a sample's own loop with stats) measures its first seconds mid tier-up: the
     VoxelServer probe after 900 ticks (about 1 s in) ran its water at 46 ms against 1.4 ms after 9,000 ticks, while
     about 10,000 methods went Tier0 -> Instrumented Tier0 -> Tier1 on one background compiler (done at about 3 s;
     read it with `DOTNET_JitDisasmSummary=1` + `DOTNET_JitStdOutFile` and `JitInfo.GetCompiledMethodCount()` at the
     window's ends). Not stuck code: warm a probe past it, or compare at `TieredCompilation=0` only to attribute
     (WP5b); AggressiveOptimization on a generated pass did not fix it (the core it calls still tiers) and cost the
     steady state its PGO, nor did it on a `[GaussSeidel]` step (research-tile-step-tiering: TileColdStart's 1-thread
     rows +4-24 %). The cause is the runtime's call-counting delay: no method is promoted until 100 ms pass with no new
     Tier0 code, and a sample that keeps meeting new code is first quiet at about 1 s (read the tiers with an
     EventListener on the runtime's JIT keyword, `MethodLoadVerbose`'s MethodFlags >> 7 & 7: 3 Tier0, 6 Instrumented
     Tier0, 4 Tier1, 2 full opts, 1 MinOpts); a method with `stackalloc` takes no OSR and is compiled with full opts at
     once, which is why a hand-written form can look faster early. `System.Runtime.TieredCompilation.CallCountingDelayMs`
     = 0 (runtimeconfig) does what the default job's env var does. ISA knobs on .NET 10: `DOTNET_EnableAVX512=0` turns AVX-512 off, `DOTNET_EnableAVX=0`
     leaves 128-bit vectors; `DOTNET_EnableAVX512F=0` and `DOTNET_EnableSSSE3=0` change nothing (check
     `Vector512.IsHardwareAccelerated` in the run);
   - the default job's warm-up is not slack: the parallel classes keep speeding up for 2-4 s of each process
     (ParallelPassBenchmark's Tick: warmups 1.62-1.70 ms, measured iterations falling to 1.23 ms), so Warmup 3 /
     150 ms read them 9-28 % slower (#153, feat-later-small); and its two processes are not slack either: a class's
     processes can differ more than the noise within one (GeneratorBenchmark's Compile, 9 %). A class `[Config]` job
     does not replace the default one: BenchmarkDotNet applies the `AsDefault` job over it (its LaunchCount and
     WarmupCount win); change a class's job with a mutator (`Job.Default.WithLaunchCount(1).AsMutator()`) and check
     the job line of the log;
   - `--dev` screens of parallel benchmarks on this VM put cases 1.1-1.5x apart in both rounds on byte-identical code:
     before calling a parallel regression, read the screen against a class whose code did not change;
   - check `df` before a long run: a full disk crashes a publish or a round with IOException (exit 134);
   - never wrap a script that takes the bench lock itself (`tools/perf/bench.sh`) in another `flock`: it deadlocks against
     another agent's exclusive request;
   - A/B copies as git worktrees or `git archive` snapshots outside the repo tree (scratchpad), frozen while they run:
     BenchmarkDotNet rebuilds from source, so a tree someone edits changes under the run; two rounds, interleaved; a
     run past about 2 h is split into one background job per round; gated forms (a prefetch on and off, a switch
     forced) are compared inside one binary, since edits made while a head run builds enter its binaries;
   - give every copy the native allocator: `artifacts/native/` is not in git, so a fresh worktree falls back to managed
     memory and allocates in `new World()` what the base does not (D200: `CreateAddDestroy` 925 to 1,065 us and 8 to 55
     gen2 collections with three unused fields as the only change). `mkdir -p <copy>/artifacts && cp -r artifacts/native
     <copy>/artifacts/`, build, check that `libmimalloc` lies beside the benchmark's assembly, and compare the `// GC:` lines of the two logs before believing a slower row.
   - run each side from its own root (`cd` into the copy before `dotnet run --project`): BenchmarkDotNet's generated
     project references the benchmark csproj it finds from the working directory, not the one `--project` built, so a
     base copy run from the worktree measures the worktree's code on both sides (feat-lane4-generator: every base row
     equal to head; the kept child build, `--keepFiles`, names the csproj it referenced);
   - an estimate the runtime makes on every pass or draw (a cost model, a count) is measured itself: counting every
     cluster at every draw cost 27% of a pair pass, sampling 64 clusters every 16th draw removed it;
   - GeneratorBenchmark's corpus holds gameplay code (structural calls, generated writers, buffers), or the
     analyzer's slow paths never run in it;
   - every run under `flock /tmp/bench.lock`, nothing else running (agents' builds and samples included): parallel
     rows swing by 2x on a loaded machine; take the load average at the start and the end of each class;
   - a size meant to miss the cache is checked against this machine's last-level cache (`lscpu`: 260 MiB here, so
     1M rows sit in it; record the LLC with the numbers), and the queries rotate through a set larger than it (the
     same 4,096 keys every invoke stay in L2 after the first);
   - no `[IterationSetup]` on nanosecond benchmarks (one invocation per iteration: 12 ns read where the truth is
     1.5 ns); `[Arguments]` on a method leaves the Ratio column empty: separate methods when the ratio matters;
   - the A/B baseline is the generated job, not a hand-written copy of it (5-15 % apart in the chase study);
   - in `namespace EasyEcs.Benchmark` a top-level type (`Position`) wins over `using static` and aliases: qualify a
     nested benchmark type named like one, and check every form's result in setup;
   - worktree agents: commands with shell variables, `awk` or a quoted filter under `setsid` are refused; write a
     launcher script with literal paths and run `setsid nohup ./script.sh`;
   - data a branch predictor can learn flatters branchy baselines: include a size past what it learns (262k rows
     against 4,096 repeated);
   - a prototype of a sort or a space structure is checked for its structure (keys sorted, boxes small), not only for
     equal values: a sort that ended in its scratch arrays kept every value right and made the kernel 500x slower;
   - cases past the cache drift 10-15% between rounds on the shared VM: compare paired per-round ratios (base and
     head in the same round), not medians of medians, and keep a case whose code did not change as the control;
   - splitting a hot per-entity or per-tile method costs a call and, for a ref struct result, a hidden return
     buffer: measure the split before crediting the work it saves (tile reads: Enter + Begin cost more than the two
     thread-static reads they saved);
   - long runs are scripts that resume (a done marker per class) and run one class per process, started with
     `setsid nohup` (tool background calls die at 2 h); a cut-off BDN log is read from its per-case "Mean =" lines;
   - a runtime choice between two flavors (micro-adaptivity) never trusts the first timed run (Tier0 code): it times
     several runs of each flavor, keeps the minimum, and re-measures when the winner's cost halves or doubles; one
     exploratory run after a long stretch of the other flavor is biased against it;
   - one lock for the machine, `/tmp/bench.lock` (`tools/perf/bench.sh` takes it too), always with `flock -o` so no build
     server or test host it starts inherits the descriptor and holds the lock after the command ends. Benchmarks take it
     exclusively behind a gate they hold while waiting and running, `flock -o /tmp/bench.lock.gate flock -o -x
     /tmp/bench.lock <cmd>`; builds and tests pass the gate first, `flock -o /tmp/bench.lock.gate true && flock -o -s
     /tmp/bench.lock <cmd>`, so a stream of agents testing cannot starve a waiting benchmark. Builds also set
     `MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0` and `-p:UseSharedCompilation=false` (no server left
     running to load the machine; `dotnet build-server shutdown` stops one);
   - a flock queue is not fair: an A/B script chaining benchmark steps back to back holds the gate and starves the
     builds and tests waiting behind it; sleep about 20 s between steps, or run the tests before queuing the A/B
     (feat-emit-segments). The same holds for a detached script (`setsid nohup`) of several locked runs: a pause of at
     least 5 s before each one, written in before it starts. A script already running cannot be fixed by editing it
     (bash has parsed its loop): give each run a skip check (its log holding "Global total time"), write that marker
     into the logs of the runs not started, and queue them again from a script with the pause (feat-inner-loops: two
     agents' gate tests waited over an hour behind back-to-back runs);
   - rows that moved on code the change does not run (contended hand-written baselines such as InterlockedCursor,
     ConcurrentQueue; BattleServer swings about 10% between rounds) are re-run in extra interleaved rounds before they
     count as a regression or a win;
   - dev runs on the shared VM swing 10-40 %: nothing under about 15 % is decided there; use four or more interleaved
     rounds, or the reference machine (feat-tiles-pingpong);
   - a parallel pass's serial end step (Next) is where lookups hurt: index lookups there dominate a parallel tile
     pass, so keep the neighbor ids from the step instead; stamping change ticks from chunk threads shares the 64-row
     word summary's cache lines between chunks (about 25 % at 4 threads), so stamps stay in the serial step;
   - a new owned form (the pass owns what users wrote by hand) is measured against the hand-written form it replaces,
     sparse and dense, 1 and 4 threads: visiting every unit for a test the hand-written form skips (sleeping tiles) is
     the usual gap; keep a work set filled by the step that wakes it (feat-tiles-pingpong);
   - rows of unchanged code that trend one way across rounds are settled by a control build: base plus only the
     change's non-loop parts (feat-streaming-stores: base + Core), interleaved with base and head; identical code
     moved ±13 % there, so the trend was noise;
   - a form gated by a size (the cache, a row count) checks the gate's measure against the prototype's winning case:
     gating streaming stores on the written column alone would never have fired for the 1.47x case, whose column was
     under the last-level cache; the gate counts every column the pass moves;
   - check `df -h /` before queuing a batch and delete A/B snapshots once their numbers are read: the shared disk
     filled to a few KB during feat-streaming-stores;
   - to split time between methods, sample a scratch driver that loops one benchmark method with `dotnet-trace`
     (`--profile dotnet-sampled-thread-time --format Speedscope`), stripping the CPU_TIME pseudo-frame (the
     sampler's own `PollGCWorker` shows at 6-8 %); numbers still come from BDN only (feat-tiles-pingpong);
   - a bulk copy of rows given by id wins only when it reads them in order: grouping ids per source table beat one
     run per row (1.4-2.7x slower before), but with one narrow component the scattered reads cost what the copy saves
     (0.92-1.09x of a create loop over a query in order; feat-copy-entities);
   - the lock is shared by every agent, so a queue is planned, not filled: benchmarks run in small batches (a class or
     a few methods), never hours queued at once; a branch whose code is done and only waits for its final checks goes
     first (the coordinator pauses the other queues' scripts with SIGSTOP and kills only their flock waiters that have
     not started measuring, then tells their agents to requeue), so finished work is never stuck behind measurements;
   - at a size where a gate is off, base and head run the same code: compare the gated form against `Off` inside one
     head binary (Auto vs Off), because base against head across processes moves 5-10% with where the setup lands in
     memory; and run one column with the gate forced on at the size just under the last-level cache, which shows
     which forms would pay there (a per-form gate) and which would not; a per-form gate measures every form that
     prefetches, not only the ones a plan lists, with the gate forced on at two sizes just past the L2 (262,144 and
     524,288 entities on a 2 MiB L2) as well as near the last-level cache (a parallel probe won only at 1M, a row chase
     missing from the list won at every size), and checks "inside the L2" at a size inside that form's own estimate
     (`DestroyEntities` counts a 64-byte line per entity, so its in-L2 size is 8,192, not 32,768);
   - sizes that depend on one machine's caches come from an environment variable through a `ParamsSource`
     (`EASYECS_BENCH_ENTITIES`), so a run can sit between that machine's L2 and last-level cache without changing the
     class's defaults;
   - a multi-stage prefetch is measured one stage at a time: a stage whose address needs a second lookup (a shared
     key's list of ids) cost 2.4x at 16M keys;
   - a change to the row loops of `ArityGenerator` is A/B'd on the jobs that do NOT take the new path too, at the default
     widths and with `DOTNET_EnableAVX512=0`: `MicroBenchmarks.ForEach*`, `RunnerBenchmark`, `CallSiteBenchmark`,
     `LambdaPassBenchmark`. D200's first form was measured only on passes that change structure, and the full CI run found
     `ForEachIterate` 3 times slower: one rare call inside the loop put the job's float in the frame at every row
   - a gap of about 5 % can be the assembly's layout, not a code path: before blaming a change, diff the generated
     sources of the slower method and A/B a build whose code for it is identical to base (WorldSimulation at 100k
     moved 1.05-1.06x with identical generated sources, from other jobs' text in the same assembly);
   - up to 20 % can be where the JIT put a method: `EntityListFirstWalkBenchmark.AddAndWalk`, its loops the same instructions
     in two builds, took 62 us in both when it began on a 64-byte line, and mostly 65 to 75 us in one of them when it began 32
     bytes past it (a check before the loops had moved them), and BenchmarkDotNet lands on one place for a whole run. When the
     listings match, run many processes with `DOTNET_PerfMapEnabled=3` and group the times by the methods' addresses modulo 64,
     on both builds: the first method blamed here was innocent, which only the base's addresses showed;
   - a throw helper the JIT cannot see never returns (a branch or a call before the `throw`) gives its caller a frame: `Add` saved
     three registers and lost 7 %. Its body is one `throw` expression;
   - a rare path inlined into a hot method can cost it more than its branch: the registers it needs are saved on every call
     (`EntityList.RemoveAtSwapBack` lost 7 % that way). Give it a method of its own, not inlined, and make its call the last act, so it is a
     jump (`tail.jmp` in the listing) and nothing is saved for it;
   - in a loop that waits for cache misses (random removals), each extra store or load of a hot method shows: split a loss by
     dropping one part per build and running all builds in alternating rounds, and compare the medians per launch, not one mean;
   - bookkeeping for a later reader starts when a reader first needs it (`VacatedRows.StartLog`), so worlds without one pay a null check;
   - `--filter` takes several patterns after the flag; a background wait dies at its timeout (2 h at most), so each
     side of an A/B is its own resumable step; read `*-report.csv` (a harness guard refuses shell lines naming the
     `github.md` report);
   - a pruning step that cuts work per item (a pair window skipped by its box) can lose to the tighter loop it
     replaces: measure it, and when it loses, revert it with its numbers in the commit message;
   - a benchmark whose first tick reorders the data (a pair pass sorts the table) takes its reference result after
     that tick;
   - long benchmark queues go in a resumable per-item script (one log per item, skipping done items): background
     waits are killed after 2 h;
   - quote BenchmarkDotNet filters (`--filter '*Iterate*'`): an unquoted pattern expands into file names in the shell
     and the run measures nothing;
   - the feature's benchmark plus WorldSimulation, BattleServer, MultiWorld and the neighbors; 0 B in steady state;
   - a runtime change (threads, memory, intrinsics) also works on every platform (`audit-core`, Platforms): measure on
     x64, check arm64, AOT and the single-threaded WebAssembly demo still run;
   - new hot loops: Tier1 asm with `tools/perf/jitdisasm.sh` (no call in the loop body, no unexpected range check);
   - `tools/perf/bench.sh <classes> --sync` runs classes one process each (resumable, under the lock) and merges them into
     the site's numbers and the README's (`docs/scripts/sync-readme.ts`), listing rows that moved 15 % or allocate differently; `--site` runs every class the site
     shows, `--all` adds the A/B-only classes. A full run takes hours: run what the change touches.
   - a large copy is measured against the C runtime's memmove, which streams by itself past its own per-call
     threshold (glibc 2.39: `x86_non_temporal_threshold`, 131 MiB on this VM, `ld.so --list-tunables`); run the
     class once more with `GLIBC_TUNABLES=glibc.cpu.x86_non_temporal_threshold=0xffffffffffff` to see what
     streaming alone is worth (1.5-2x at 192-512 MiB here). A copy loop of our own wins only where that threshold
     misses: an operation of several copies each under it whose total is past the last-level cache (a snapshot of
     a table's columns: Capture 1.20-1.26x, Restore 1.11-1.20x), so its gate counts the operation's bytes; it must
     be shaped like the libc's large copy (four pages at a time, the source prefetched), since a plain loop of
     non-temporal stores was 1.25-1.46x slower than glibc's; and a copy into arrays just allocated (a resize) is
     bound by the allocation and first touch, where streaming was a wash (feat-borrowed-rest);
   - a random chase past the TLB's reach (4 KiB pages: 6-8 MiB) pays a page walk per read on top of its cache miss;
     check the pages before crediting a prefetch or a layout (`AnonHugePages` in `/proc/self/smaps_rollup`, printed by
     LookupChaseHugePagesBenchmark's setup). Huge pages (`HugePages`, Linux THP) made the 16M chases 1.3-1.7x faster
     and left a walk in row order alone; a prefetch that misses the TLB is worth less, so the prefetched forms gained
     the most (feat-later-memory). Compare pages off / on inside one binary (an internal switch set in setup), never
     base against head. How an array gets its huge pages decides what its allocation costs (HugePageTouchBenchmark,
     `HugePages.AllocatePinned`): advised before the first touch, never after the GC zeroed it (pages it touched stay
     small: Create 16M 1.2-1.3x slower); never collapsed (`MADV_COLLAPSE`: 13-19 ms of kernel time per page); untouched
     2 MiB dropped (`MADV_DONTNEED`), resident ones zeroed in place (dropping memory the GC hands out again and faulting
     it back made Grow 16M 1.2-1.5x slower); and only arrays a reservation sized, not the steps of a doubling. When an
     allocation path is slower, read the kernel's side before guessing (perf is not available on the shared VM):
     `stime` / `minflt` from `/proc/self/stat` and the `thp_*` / `compact_stall` counters of `/proc/vmstat` around N
     repetitions in a small console program, then time the fix with BenchmarkDotNet. On the reference VM those
     counters swing 3x between runs of one binary: it reports free 2 MiB blocks to the host (virtio-balloon free page
     reporting, `/sys/module/page_reporting/parameters/page_reporting_order` = 9), which discards them, so a huge
     page faulted from a block freed seconds earlier touches at 0.3 GiB/s against 6.6 GiB/s for one reused at once
     and 2 GiB/s for 4 KiB pages (feat-later-memory). Numbers of first touch with huge pages there are a lower bound;
   - page faults are counted, not guessed: `[PageFaultDiagnoser]` on a class adds minflt, majflt, stime and the THP
     counters per op (read by the host around an extra launch; the vmstat ones are machine-wide, so under the lock).
     PageFaultBenchmark counts the ops that allocate a large world's arrays at 1M and 16M (feat-page-faults). What it
     found: a back-to-back op faults about a sixth of what it allocates (the GC hands most freed large memory back
     resident; the rest is commits while the previous world is not yet collected), so `GCRetainVM` and a pool of
     disposed worlds' columns changed no count; on the reference VM an op whose sized arrays fault fresh huge pages
     (Create, Load at 16M) is bimodal, 0.5-1.4 s between iterations (host refaults of reported blocks): compare such
     cases over two rounds of the default job and read the faults columns, not one mean. `MADV_POPULATE_WRITE` costs
     what the first touch costs with 2 MiB pages and 1.27x less with 4 KiB pages (one call for the trap of every page,
     PrefaultTouchBenchmark); what it buys is where the faults land: a reservation that populates leaves the tick that
     fills it free of them (PageFaultBenchmark.Wave, a reservation made on memory freed 4 s before, IterationSetup
     with the pause). Populate only memory that is not resident and that is written later: walking resident pages
     again (the GC hands most freed memory back resident) made a reserved 1M-entity world 1.05x slower until
     `mincore` skipped resident 2 MiB windows, and populating an array the same call copies into whole (a load)
     zeroes it all ahead of the copy, where the first touch zeroes each page right before the copy writes it, still
     in the cache (Load 1M 1.04-1.06x slower, gone once loads stopped populating). A count inside a case with `[IterationSetup]` includes the setup (the extra launch reads around
     the whole actual stage): read the setup's share apart before crediting the measured method;
   - `GC.AllocateUninitializedArray` saves only what the GC would zero: memory it hands out again (it leaves fresh
     memory past a region's used mark untouched, knowing it is zero). Clearing the uncopied part by hand writes fresh
     pages a zeroed allocation never touches, so clear only resident pages and drop the untouched ones
     (`HugePages.Clear`: `mincore`, `MADV_DONTNEED`): a plain clear of a resize's tail made ColdCreate 1.08-1.23x
     slower, the residency form left it level and made FullCopy Grow faster (perf-c16, backlog C16). The test of such
     a change dirties the pinned heap first (arrays filled and freed) and checks the bytes, saves included;
   - a vector loop over a table that fills most of a core's L2 (100k entities of KernelBenchmark: 1.2-1.6 MB against
     2 MiB) varies 20-30 % between processes and between worlds made again in one process with the same compiled
     code (the physical pages the columns land on: L2 sets are physically indexed): before calling such a case slower,
     run it with `--launchCount 6` in interleaved base / head rounds and compare the spread of the launches, and check
     the Tier1 listings and tiers (`DOTNET_JitDisasmSummary=1`) are the same (feat-later-memory: Step 100k "0.75x"
     was one fast base launch);
   - the VM has phases of up to about a second in which everything past the L2 runs up to twice slower (Relation's
     slow launches, backlog 5c): a `--dev` launch, five iterations of 150 ms, can fall into one. Before looking for a
     cause in the code, read the launch's iterations in the log: a jump between two iterations of one process is the
     machine, and the row is judged by the median of interleaved rounds;
   - Native AOT is measured by BenchmarkDotNet with `--runtimes nativeaot10.0` (one publish per case, minutes each:
     filter to the methods the change touches); the JIT and AOT runs of one A/B go in one round, interleaved.
     BenchmarkDotNet 0.15 passes ILC 10 an instruction set it refuses ("Unrecognized instruction set sse") and its
     generated project ignores `Directory.Build.targets`: export `CustomAfterMicrosoftCommonTargets` naming a scratch
     targets file that sets `<IlcInstructionSet>native</IlcInstructionSet>` for the AOT runs. A change to the 128-bit
     form is measured under AOT with `x86-64-v2` in that file (ILC's default x64 baseline: `Vector<T>` of 16 bytes);
     the ISA column then still names the host's ISA (AVX-512), not ILC's target, so check the target from the
     numbers' scale or a listing (feat-aot-tables);
   - false sharing is measured before it is padded away: read where the objects actually sit (a probe that runs the
     pass, collects, and prints the addresses of the written fields of the pooled objects) and count the pairs on one
     line; objects of 56 bytes back to back share a line for one pair in eight, and only while both run at once
     (`Emit<T>`'s pooled lists: 1 pair of 16, padding them a wash; feat-later-research);
   - an allocator is compared by its faults, not its name: `[PageFaultDiagnoser]` on the A/B. glibc returns blocks past
     its `mmap` threshold (32 MiB at most) and a trimmed heap top to the kernel and faults them back (native columns
     1.4-2.4x slower than pinned arrays at 1M-4M rows, 3-6x the faults), while the GC keeps freed memory resident;
     with `GC.AddMemoryPressure` the same code turned bimodal (feat-later-research, `NativeColumnsBenchmark`);
   - before choosing what to change in a pass, place it on the roofline (below, "Roofline"): a memory-bound pass gains
     from fewer bytes only, a compute-bound one from the loop and the math;
   - read the launches apart: a row whose BenchmarkDotNet launches fall into two groups (all of one launch's iterations
     slow, the next launch fast) depends on where the process put something. Vectors kept in the frame over a rare call
     are the first suspect (`audit-vector-loops`, D196); compare base and new over many launches (`--launchCount`), by
     the median and the worst launch;
4. **Ship only a net win** (time and allocations, no regression elsewhere). A loss, a wash or an allocation is first
   explained, not reverted on sight (AGENTS.md, "Try it now; research a problem"): diff the Tier1 listings of base
   and head (`tools/perf/jitdisasm.sh`: spills, calls, range checks, a longer loop), read the generated source and the
   allocation trace, and build and measure the fix the cause points to. Only what still loses after that is
   reverted and gets a decision record (what was tried, the cause found, the numbers); the roadmap's "Dropped" list
   names it.
   A plan's bar (1.2x, 1.5x, 20 %) decides what to build and try first, not whether a measured change ships (owner,
   2026-10-27: "门槛不用严格卡，有收益就行"): faster beyond the job's noise in both rounds, 0 B, nothing slower ships
   even under its bar. A gain inside the noise is a wash, not a win.
5. An idea borrowed from another field keeps that field's name for it, in code, plans and docs (`audit-naming`,
   "The reference design's vocabulary").
6. A kept change gets: tests (behaviour, 0 B allocation test, bit-identical at 1 and 4 threads, vector equals scalar),
   a benchmark for what was not covered, a decision record, changelog, and the docs' "How to use it fast" / "What it
   costs" sections and `api.mdx` complexity rows when they change.

- **A sample whose game changes** (a new field, a new rule): its cost is the world changing, not systems added; compare
  the outputs too, and on a shared machine interleave base / A / B rounds (single rounds of the same code swung
  34-57 ms per 100 ticks, VoxelServer's distance field, 2026-10-27).
- **Relaxed fields** (distance, flow): a step starts from zero, not from the last field; starting from the last one
  counts down through stale values ("count to infinity": 7.5 sweeps with a long tail against 2.7).
- **BenchmarkDotNet's 40-90 B on millisecond cases** (`MemoryDiagnoser`) appear even on code a change cannot reach
  (a hand-written sort that never calls `Permute`, feat-fewer-copies): confirm a 0 B claim with an `Allocations.Of`
  test, never from one stray reading.
- **Exactly 672 B in BenchmarkDotNet's `// GC:` line, once in about 100 launches** (research-tile-bdn-1b; 1 B in the
  Allocated column at 500-1,500 ops) is not the benchmark: every forced full collection runs the runtime's
  `SharedArrayPool<byte>.Trim` and `SharedArrayPool<char>.Trim` on the finalizer thread (`Gen2GcCallback`; each a
  `GCMemoryInfoData` of 288 B from `GC.GetGCMemoryInfo` and a `ConditionalWeakTable` enumerator of 48 B; .NET 10 has
  no switch to turn it off). BenchmarkDotNet 0.15.2's GC-stats run calls `Collect`, `WaitForPendingFinalizers`,
  `Collect`, so the second pair of trims runs beside the main thread, which first JIT-compiles `MaybeStart` and
  `MeasureWithGc` (about 1.5 ms) before it reads the total: the trims (about 0.1 ms after the collection) land before
  the read unless the finalizer thread is kept off a core that long. Check a reading's per-thread split before
  chasing one (a probe of `GetAllocatedBytesForCurrentThread` on the measuring thread and the helpers, and
  `GetTotalAllocatedBytes(true)` around each op); a value that is not 672 B (or 336 B, one pool) is something else.
- **An allocation trace with stacks** (research-voxel-late-allocs): run the process with EventPipe at startup
  (`DOTNET_EnableEventPipe=1`, `DOTNET_EventPipeOutputPath`, `DOTNET_EventPipeConfig=Microsoft-Windows-DotNETRuntime:0x200019:5`:
  GC, Loader, Jit and GCSampledObjectAllocationHigh) and read the `.nettrace` with TraceEvent (`TraceLog`, each
  `GCSampledObjectAllocationTraceData`'s `CallStack()`, type names from `GCBulkTypeTraceData`); an `EventSource` of
  the probe's own marks the ticks. The events are sampled per type (a common type such as `object[]` keeps few;
  `TotalSizeForTypeSample` sums the skipped ones into the next), so they name the sites, not exact bytes: for those,
  wrap each suspected growth site in `GC.GetAllocatedBytesForCurrentThread()` before and after (pass a site's number
  as a `long`: a boxed or concatenated label allocates before the second read) and print the system from
  `new StackTrace()`. A trace slows the process and can hide a timing-dependent allocation (a thread's static storage
  growing as tiering moves code): compare the untraced numbers, and `DOTNET_TieredCompilation=0` / `TieredPGO=0` runs.
- **A per-pass schedule** (colors of chunks, far clusters, a pair list's halves) is cached per draw of what it is
  computed from: recomputing the colors cost 100-190 us a pass (symmetric pairs).
- **A thread-cached pool made exact**: count each thread's largest cache into the fill; shrinking the batch moves the
  cost into contention (1 list per lock cost the parallel churn 5x, 8 per lock 1.5x; `DynamicBuffer.Fill`).
- **Check the inlining before crediting a rewrite.** When rewriting a method speeds up a caller it barely touches,
  compare the caller's Tier1 size and inlinee count between the builds, and A/B base + `NoInlining` alone against the
  rewrite. MoveEntities' 0.82x came from the JIT no longer inlining `ArriveRows` + `CopyRun` into its two call sites
  (11.9 KB → 3.7 KB), not from the rewritten copy (D136).
- **A per-run helper called from several sites of a structural method gets `NoInlining`**, like a cold path: it runs
  once per run of rows, and each inlined copy bloats the caller's loops over ids.
- **An argument a generated helper uses twice is a temp, and its constants stop folding.** The tile-load interceptor
  takes the column (`x + k`) and both checks it and adds it to the address, so the JIT evaluates `x + k` into a
  register first: each load of a stencil got its own add and sign extension, and the loads of a column did not share
  one base address (Laplacian column loop 52 instructions through the interceptor, 33 by hand). A walk that hands
  out the base (`c.Columns(step)`: the column's address once, the offsets as constants of each call) lets every
  offset fold into the load's displacement (39). The store goes the same way: a `Span.CopyTo` into the row checks
  its slice twice (start and length, 9 instructions), a store whose bound is proven by the walk (`col.Store(v, into)`:
  the store's end checked against the tile's width once per shape, the row's length by one compare) leaves one
  compare in the loop (34). Before building a helper around a hot load or store, read whether its argument is used
  once and which of its checks the JIT can prove.
- **Read Tier1 code from the benchmark process** (BDN `--dev`, `DOTNET_JitDisasm` and `DOTNET_JitStdOutFile` set on the
  run; the child inherits them). A scratch driver with other components compiles differently (9.5 vs 11.9 KB).
- **Make a pass-safety test discriminate**: a test that a pass survives arrivals fixes `InitialEntityCapacity`, or
  `Grow`'s own `StorageVersion` bump hides a missing one.

## Roofline: is a pass bound by memory or by compute (Williams, Waterman, Patterson 2009)

Before choosing the next change to a pass, place it on this machine's roofline; it says which kind of change can
pay. A measuring method, not a feature (borrowed-ideas.md item 6).

1. **Bytes and operations per row.** Bytes: each column the pass reads (its size), each column it writes (its size,
   plus the size again for the read for ownership when the store is plain and the column is not also read; nothing
   extra when streamed, `StreamingStores`), presence bits and change ticks it touches (a bit and 8 bytes per row,
   usually amortized per 64-row word). Operations: the arithmetic of one row as the vector loop runs it, a lane each
   (a fused multiply-add counts 2, a compare, min, max, select or blend 1). A call with no cheap count (`Sin`, `Exp`,
   a gather) is counted from the Tier1 loop: `tools/perf/loopbound.sh` gives the instructions per vector.
2. **Arithmetic intensity** I = operations / bytes.
3. **The roofs, measured on the machine and session that measures the pass** (BenchmarkDotNet, one thread):
   `RooflineBenchmark` (`Read`: 4 bytes a float, `Update` (`a += b * k`): 12 bytes a float, at 256 KiB a column (the
   L2) and 512 MiB (memory, past the last-level cache): bandwidth = bytes / mean) and `RooflinePeakBenchmark`
   (`Fma` on the widest vector, `FmaVector` on `Vector<float>`, the width of the generated loops: 8 floats on x86
   even with AVX-512; flops = 2^20 x 8 x lanes x 2 / mean). Use the roof of the level the pass's columns live in (the
   sum of the bytes of every column it moves against the L2 and `CacheSizes.LastLevel`) and of its shape (read-only:
   `Read`; read and write: `Update`). A parallel pass shares the memory roof: four threads do not get four times
   the one-thread bandwidth from memory; measure the roof with the same thread count before reading a parallel pass.
4. **Ridge** = peak / bandwidth. Attainable = min(peak, I x bandwidth). Measured: bytes x rows / mean against the
   bandwidth roof, operations x rows / mean against the peak.
5. **Reading it:**
   - I below the ridge and the pass near the bandwidth roof: **memory-bound**. More lanes, unrolling or cheaper math
     change nothing; fewer bytes do: fuse passes that move the same columns (`FusionMode`), narrower lanes (`Half`,
     `short`, `byte` columns), split the hot fields from cold ones (EECS091), skip unwritten words (change ticks),
     stream a write-only column past the last-level cache, and fewer passes per tick.
   - I above the ridge and the pass near the peak: **compute-bound**. The vector loop (EECS055 reasons keep a method
     scalar), wider vectors (the 512-bit peak against `Vector<T>`'s), cheaper math (`FloatMode.Fast`, a division by a
     constant), fewer operations per row, threads.
   - Far below both roofs: **neither**. Latency (a chase: prefetch, `Lookup<T>` gathers), overhead (per run, chunk,
     table or system: few rows per run, `SystemDispatchBenchmark`), a scalar loop (EECS055), or a dependency chain
     (`tools/perf/loopbound.sh`, `audit-vector-loops`). Fix that first; the roofline is not the bound yet.

Roofs of the reference VM (Xeon 2.10 GHz, AVX-512, L2 2 MiB per core, LLC 260 MiB, .NET 10.0.13, 2026-10-30,
default job, two runs: r1 / r2):

| Roof | Mean | Roof |
|---|---|---|
| L2 read (256 KiB) | 1.94 us (r2; r1 measured 1 MiB, 7.91 us: 132 GB/s) | 135 GB/s |
| L2 update (2 x 256 KiB, 12 B a float) | 6.70 us (r2; r1's 2 x 1 MiB filled the L2: 70 GB/s, not a roof) | 117 GB/s |
| Memory read (512 MiB) | 49.3 / 48.8 ms | 10.9-11.0 GB/s |
| Memory update (2 x 512 MiB) | 86.3 / 88.4 ms | 18.2-18.7 GB/s |
| Peak, 512-bit FMA | 1.56 / 1.61 ms | 166-172 Gflop/s |
| Peak, `Vector<float>` FMA (8 lanes) | 1.31 ms (r2) | 102 Gflop/s |

Ridge of the generated loops: 102 / 117 = 0.87 flop per byte from the L2, 102 / 18.2 = 5.6 from memory.

Worked examples (`KernelBenchmark`, generated vector loops, 100,000 rows: 400 KB a column, the L2):

| Pass | Bytes / ops per row | I | Mean r1 / r2 | Measured | Verdict |
|---|---|---|---|---|---|
| `Integrate` (`heat += speed * Dt`) | 12 B (read 2 columns, write 1 of them) / 2 | 0.17 | 10.1 / 10.8 us | 111-119 GB/s, 19 Gflop/s | at the L2 update roof (95-100 %): memory-bound. Unrolling or 512-bit lanes cannot help; fusing it with the next pass over `Heat`, or a narrower column, can |
| `Count` (`ticks.Value++`) | 8 B / 1 | 0.13 | 7.95 / 8.09 us | 99-101 GB/s | 85 % of the update roof: memory-bound |
| `Step` (a clamp, a branch as a blend) | 20 B (read 3, write 2) / about 11 | 0.55 | 23.5 / 22.3 us | 85-90 GB/s, 47-49 Gop/s | below the ridge, attainable 64 Gop/s: 75 % of it. Near the roof; the rest is the blend's chain (`tools/perf/loopbound.sh`), not bandwidth |
| `Wave` (`Sin` and `Exp` per row) | 12 B / not countable by hand | high | 193 / 175 us | 6.2-6.9 GB/s, 5-6 % of the L2 roof | compute-bound: at the `Vector<float>` peak the row costs as much as 180-200 flops (.NET's vector `Sin` / `Exp` of floats work in doubles). The levers are the math and the width, never the memory |

What it said here: the cheap generated loops are already at the L2's bandwidth, so the next step for them is fewer
bytes (fusion, narrower lanes), not instructions; past the last-level cache the same `Integrate` would run at the
memory roof (18 GB/s, six times slower per byte), where a write-only column's streaming store and fusion pay most.
Only passes with real math per row (`Wave`) gain from the vector loop's width.

## Report

A table: idea | source | what EasyEcs does now | expected gain | benchmark | result (numbers) | verdict (build /
drop / later). Ideas for later go to `docs/content/roadmap.mdx`.
