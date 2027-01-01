# Owner review queue

Proposals an agent judged not worth doing (or not yet), kept for the owner to review. Each entry: what was proposed,
by whom or which round, why it was not done, and what would change the verdict. The owner moves an entry to the
roadmap (do it), to `docs/content/decisions.mdx` (settled, with the reason), or deletes it. Done or decided entries
leave this file; it is not published on the site.

## Two analyzer rules: a component removed to pause it, a flag where a tag would do (feat-analyzer-lane2, backlog A14)

Owner, 2026-12-25 (L68): not built.

**Proposed by** the analyzer sweep (2026-11-07, `analyzer.md` 3): (a) `entity.Remove<T>()` in one system and a
`Set<T>` / `Add<T>` of the same T on that entity in another, to pause what T drives, where `Disable<T>` hides
the component, keeps its value and moves no row; (b) `if (!c.Flag) return;` as a `[ForEach]` method's first
statement, where a tag and `[With<T>]` skip the rows without reading them.

**Why not.** (a) No signal in the code tells a pause from an end and a new start: a status effect removed when it
expires and set again by the next hit is the same pair of calls, and finding the pair needs the flow of one entity
across systems, which the analyzer does not follow (one entity per call is not a fact of the syntax). Every report it
could make would be a guess; the cleanup-and-disable page teaches `Disable<T>`. (b) One mistake, one fix: since e45aac7
EECS055 reports a bool the method uses alone among its component's fields as a Warning with the split (a one-bool
component is a byte column the vector loop reads as a mask), so that code already gets a fix that keeps every row in
place. A tag is faster only when the flag rarely flips (each flip is a structural change, a row moving between
archetypes), and how often it flips is not in the code. A second rule would contradict the first on the same line.

What would change the verdict: (a) a runtime count of Remove-then-Set of one type on one entity within a few ticks
(introspection could report it, the analyzer cannot); (b) the same kind of runtime count of how often a bool field
flips per row, which would let a profile-guided hint choose between the split and the tag.

## Countdown timers as a generated form (Finish 1a scan, finish-scan.md item 2; owner, 2026-11-07: not built)

**Proposed by** the generated-members scan: a component that counts down every tick, the entity or the component
going when it runs out, appears at 21 sites (the template's and the demo's `LifetimeSystem`, GameLoop's `Simulation`,
BattleServer's Expire / Burn / Thaw / cooldown, the demo's Fade and Burst, and pages: structural-changes,
project-structure, getting-started, testing, change-tracking, cleanup-and-disable, diagnostics). The generated form
would be a field attribute (`record struct Lifetime([Expires(Then = Expire.Destroy)] int Ticks)`) and a generated
system the user still registers (`world.AddSystem<LifetimeExpiry>()`), about six lines saved per timer.

**Why not.** Only about 10 of the 21 do nothing else when the time runs out (Burn deals damage, Thaw enables two
components, the cooldown resets and attacks, Burst fires); the unit differs (ticks, or seconds from a `Clock.Dt`
singleton); the registration line and its place in the order stay the user's (D56; D120 declined a generated system
the schedule places by itself); and the hand form is already the fast one (a vector loop whose structural write marks
rows, D122, once the `--t.Ticks` value form vectorizes: backlog, vector-loop lane). The faster design is an absolute
deadline read every tick and written once (`samples/VoxelServer/Systems/Zombies.cs`: `clock.Tick < cooldown.Until`, no
write per row per tick): a docs lesson for the docs pass (`docs-todos.md`, "Sweep 2026-11-07"), which a generated
countdown would teach against.

What would change the verdict: users' code showing many timers that only destroy or remove when they run out.

## Machine-bound items of #159: thread pinning, the helpers' queue line (feat-later-research, 2026-11-03)

**Not built: this shared 4-core VM cannot show them.** Owner (2026-11-07): the entry stays here; it needs a quiet
machine with 8 or more cores, so it is not part of the owner's M4 run list (`docs/plans/owner/owner-m4.md`). Two low-latency ideas of `borrowed-ideas.md` "#159 remainder":

- **The helpers' queue counter apart from its gate** (`Workers`: `_queued`, which spinning helpers read, shares a
  cache line with the `SpinGate` every `Post` and `Take` compare-and-swaps). The bound is one or two cache-line
  transfers per post and per take, about 0.1-0.3 µs of a pass that wakes helpers (5 µs and more, D22 / D130), under
  1 %, where parallel classes on this VM move 10-40 % between runs of the same code.
- **Pinning the helper threads to cores** (`sched_setaffinity`, `isolcpus`): needs cores no other process runs on.

What would change the verdict: a quiet machine with 8 or more cores (no SMT sharing, or with it, to see both). Run
`ParallelForBenchmark` (LightParallelFor at 10,000 records) and `ParallelSystemsBenchmark` with `--launchCount 6` on
base and on base plus the queue counter on a line of its own (a padded struct holding `Gate` at one line and `_queued`
at the next); a gain past the spread of the six launches ships. Pinning needs an option the owner would name
(`WorldOptions` has no thread settings today), so it is a public API question first.

## Atan2 and Asin lowerings: not built (feat-inner-loops-rest, 2026-11-07)

**Not built: .NET 10 has no vector form of them, and D127 rules out a polynomial of the generator's own.** The roadmap
item of D90 asked for Atan2 / Asin / Pow. `Pow` of floats by any exponent ships under `FloatMode.Fast` as
`Exp(y * Log(x))` in doubles through .NET's vector `Exp` / `Log` (`LaneMath.Pow`, within 2 ulps over the tested
inputs; lanes with x <= 0, an infinite x or y, or NaN run the method), which stays inside D127. `Atan2` and `Asin` have
no such composition from the vector functions .NET 10 has (`Sin`, `Cos`, `Exp`, `Log`, `Log2`, `Hypot`): the
inverses need an argument reduction and a minimax polynomial, which is the code D127 says the generator does not
write (a precision contract EasyEcs would own on every ISA, ARM64 included).

What would change the verdict: a .NET release with `Vector512.Atan2` / `Asin` (the generator then lowers them as it
does `Sin`), or the owner accepting a polynomial of EasyEcs's own under `FloatMode.Fast` with a stated ulp bound (the
exhaustive `LaneMathTests` sweep would prove it).

## VoxelServer's Dig and Gone stay scalar (feat-inner-loops-rest WP8, 2026-11-07)

**Inherent, no rewrite vectorizes them.** `ItemSystem.Dig` (Items.cs) finds the chunk under the player through
`world.ChunkIndex.TryGet` (an index probe, scalar by D131), writes another entity's buffer (`chunk.WriteBlock()`),
instantiates an item with values computed per row and sets an indexed component (`SetScore`): each is a side effect
the vector loop does not take, and the rows are the players that dig this tick (a handful). `AoiDespawnSystem.Gone`
(Aoi.cs) counts the viewers of a chunk through the same index probe (`Aoi.ViewersOf`); its unconditional
`RemoveVisible` would be a marked structural change, but the probe keeps the method scalar, and the rows are the
entities despawned this tick. Splitting the remove into a `[Consume]`-like pass would move one bulk remove for a
second walk over those few rows: nothing to win. The schedule names another reason for `Gone` (and `Moved`): "field
Visible.Placed is a bool among 3 fields: a vector loop takes a bool in a component of its own". It is the reason
the translation meets first (Visible is read as lanes before the `World` parameter is weighed), and it carries no
split advice (WP8 (e) defers that advice past an inherent reason), but it is not a fix either: with `Placed` split out
the method would stop at "it takes the World". Naming the inherent parameter first for every lane reason would change
the reported reason of many methods (and their tests); left as is, recorded here.

What would change the verdict on the order: users splitting a component on the advice of a schedule line and finding
another reason behind it.

What would change the verdict: index probes in vector loops (D131 keeps them scalar: a probe per lane is a hash walk
per lane), or a workload where thousands of rows dig or despawn per tick.

## A masked AVX-512 tail for flat element loops: dropped (feat-inner-loops-rest (b), 2026-11-08)

**Built, measured, reverted: slower at every short length.** The form ran a flat element loop's elements past its last
whole vector through masked loads and stores (`Interleaved.LoadPart` / `StorePart` over `Vector512.LoadUnsafe` under a
mask) inside the `__Elements{k}` helper, and let a loop shorter than one vector enter the helper where Vector512 is
hardware. `FlatTailBenchmark` (sparks of two floats scaled and offset in place, the generated form, BenchmarkDotNet
A/B on this machine, AVX-512):

| Elements | Base (loop as written past the last vector) | Masked tail |
|---|---|---|
| 4 | 64 µs | 167 µs |
| 12 | 80 µs | 183 µs |
| 20 | 102 µs | 217 µs |
| 64 | 256 µs | 248 µs |

The 4-element case, where the masked block never ran (8 floats, half of one Vector512), lost as much as the others, so
the cost is not the masked moves but the call: with the guard widened to any length every row now calls the
NoInlining helper and pays its frame (pinned locals, the Vector512 setup and the mask computed per call), where the base
build's guard keeps a short buffer in the loop as written, inline. Kept from the work: the fix that puts the helpers'
`#line hidden` on a line of its own (a method body of one line produced CS1040), with its test.

What would change the verdict: elements long enough that most rows already enter the helper (then only the tail's
cost counts: 64 elements came out even), or a helper the JIT inlines into the job (the frame goes with the call).

## An element-loop form for a tile cursor's indexer: not built (feat-lane4-generator, backlog G6, 2026-11-08)

**Proposed by** generator.md ("In areas owned", Settle's loops): a `for (int x = 0; x < n; x++)` loop of a Tile
`[ForEach]` method reading `c[x + dx, dy, dz]` through a TileCursor (or a Tile, a column walk) could become an element
loop, each offset a stream like `s[i - 1]` over a span.

**Why not.** Each indexer call is a checked offset into the padded buffer (dy and dz bounds, the halo), not a span: an
element loop would have to prove the column's range once per loop, which is what the tile loads already do
(`c.Load256(x + dx, dy, dz)`, checked once per loop by the TileLoads interceptor), and the step as a whole is what a
cell method (`Cell<TCell, TTile>`) writes, rows as vector loops with the halo, blank rows skipped and the shape's
constants folded; EECS103 v2 (HandStencil) rewrites a cursor stencil written by hand into that cell method. A third
form would vectorize the same loops a cell method already does, without its blank-row proof or halo reads in place.
What ships instead: EECS055's reason at such a loop names both forms ("it reads a tile's cells at its index 'x' ...:
write the step as a cell method (Cell<TCell, TTile>), whose rows get vector loops, or load whole vectors in the loop").

What would change the verdict: a stencil a cell method cannot express (writing its own tile at other cells than the
row's, or reading cells at offsets computed per row) that users write with the indexer in a hot pass.

## Doc comments per arity as `inheritdoc`: not done (feat-lane4-rest, backlog G18, 2026-11-08)

**Proposed by** generated-text.md: the arity variants ArityGenerator writes (World.Queries, World.Lambdas) repeat the
same XML doc comment per arity; `/// <inheritdoc cref="..."/>` pointing at one variant would shorten the text.

**Why not.** The text is not generated in users' builds: it is EasyEcs.Core's own source, compiled once into the
package, so the saving is only in our build (World.Queries carries 220,842 bytes of doc comments, World.Lambdas
19,165) and in no user's keystroke. What the comments feed is the public surface: IntelliSense reads the package's XML
file, where `inheritdoc` is resolved only by tools that support it (the compiler writes it through, VS resolves it,
some editors show the bare tag), and tools/docs/ApiDocs would have to resolve it and keep a Chinese entry per arity
in step with the variant it points to. The cost lands on users and on the API reference for a size win nobody sees.
What ships instead: ComponentGenerator's members and the view's `TryGetX` (the parts users' builds generate) got
their text shortened (the alias block, one lookup).

What would change the verdict: ApiDocs resolving `inheritdoc` itself (one zh entry for a family) and the compiler's
XML output resolving it for every editor, or doc comments showing up in a profile of the package's build.

## The rest of the generated-text cleanups (G17): overridden by the owner (L15), done in feat-generated-text-2

**Proposed by** generated-text.md step 5: hoisted scalar setup, `this.v0`, pair broadcasts, struct-local aliases,
dead narrow temps, unused masks, `ids, 0`, discards for unused fields, the identity copies, one body per width.

**The verdict was** "not done": the JIT already drops what these lines say twice. The owner overrode it (L15, "the
text gets shorter even where the JIT already removes the copy"): feat-generated-text-2 package A removed the
temporaries, single-use setup locals, `this.v0 = default`, the `AllBitsSet &` masks and more, aliased the repeated
type names and dropped needless parentheses (the backlog entry has the counts). What is left and why:

- Identity copies (40 in GeneratedTextTests' corpus, from 108): a local declared from a lane (`var __l8 = __t9;`, a
  struct local's lanes) where neither is written again later; the generator writes the declaration before it knows
  the rest of the body, so removing it needs a pass over the finished body per local. Kept at its budget.
- Locals never read (4,564): mostly `out` lanes a deinterleave must name and accumulator holds; the budget stays.
- Parentheses between operators of different kinds (`(x >> k) & 1`) and around negative operands stay on purpose.
- Package B (masked selects once per store) and C (one body per width) are measured on their own.

## Changing the ClosedSystems stage: not done (feat-lane4-rest, backlog G11 9c, 2026-11-08)

**Proposed by** generator.md 9c: `ClosedSystems` (the syntax provider that finds closed generic systems named by
AddSystem<G<P>>, [UpdateAfter<G<P>>] and the other system APIs) runs on every keystroke; measure it before changing it.

**Why not.** Measured with GeneratorBenchmark, the stage on against its predicate returning false (the corpus names no
closed generic system, so the output is the same), three BenchmarkDotNet runs per side: the ranges overlap and the
sign of the difference changes between runs and between the benchmark's two namespace variants (EditMethodBody
506-626 ms with the stage against 475-595 ms without), and the allocation is the same to 0.15 MB. Its predicate is a type test per node of the edited tree and its transform
binds only a generic name inside a system API's type arguments; nothing in it shows above the benchmark's noise, so
there is nothing to buy with a change (the backlog item has the numbers).

What would change the verdict: a corpus whose files name many closed generic systems (the transform then binds each
on every edit of its file), measured with this stage's tracked step.

## A code fix from a layer read by hand to the Layer parameter: not built (feat-ground-layer, 2026-11-16)

**Proposed by** the feat-ground-layer brief: a hand-written read like `rocks[x, 3, row.Z]` in a ground step turned
into the `Layer<TCell, TTile, TLayer>` parameter of a ground cell method (L34).

**Why not.** The read never sits in a ground cell method: a cell method has no `row` and no second tile to read (a
`Tile<,>` it took by value would need its own exchange per cell). It sits in a `ref Tile<TCell, Ground<TTile>>` step
written by hand, as `GroundHeatSystem` is, and turning that step into a cell method is EECS103 v2's rewrite
(HandStencil), which recognizes only a walk of `Columns(lanes)` with `col.Store`, not a scalar loop over x with
indexer reads (GroundHeatSystem's form). So the fix would first need EECS103 to read scalar indexer loops as cells
(every read `c[x + dx, dy, dz]` a stream, the loop over the row's width) and only then map a read of another tile at
a constant layer and `row.Z` to a new `ILayer` struct the fix would also have to declare (a type the user names).
Two new recognizers and a generated type for one shape no sample or benchmark writes yet.

What would change the verdict: EECS103 learning the scalar indexer walk (then the layer read is one more stream kind
of the same rewrite, the ILayer struct declared next to the system), or a sample writing ground steps by hand.

## The helpers' work estimate from runs alone (C11): dropped (feat-lane1-core, 2026-11-09)

**Proposed by** the lane 1 core plan (backlog C11, P1): a parallel pass chose its helpers from "summed thread time x
the last probe's ratio", which counts the helpers' own contention as work; the plan ran a probe alone every period
while wide and learned the cost per item (`perItem`) from those alone runs only (P1b: a merge pass under the floor
runs its 16 chunks on the caller).

**Why not.** Both variants measured slower (the first lane 1 run, lost with its container on 2026-11-09; its numbers
survive in the backlog): ParallelRunner 1000 10.3 -> 16.4 us, ChunkSize Light 100k 18.1 -> 22.2 us,
SumParallelReduce 6.0 -> 8.1 us. The cause found: the noise of one probe's ratio sends passes to runs alone, and a
cost taken from runs alone (no contention in it) is low, so light passes were cut into fewer, longer chunks and lost
their helpers. One variant was not measured then: the base chunk sizing kept and the probes alone deciding the
helpers (backlog C11; package E of the lane's rerun measures it and updates this entry).

What would change the verdict: a probe whose ratio is stable over a few periods (a median of several alone runs, not
the last one), measured on the same classes, or a machine whose helpers' contention dominates the summed thread time.

## The query enumerator's short path for tables without holes (C13): dropped (feat-lane1-core, 2026-11-09)

**Proposed by** the lane 1 core plan (backlog C13, P4): skip the id load and the tombstone test per row of the query
enumerator in tables without holes, one mode test per table.

**Why not.** The Tier1 listing of the enumerator's `MoveNext` (the first lane 1 run) shows the walk's state making a
round trip through the stack every row, in base and in the change alike: the id load is not on that dependency chain,
so skipping it buys nothing, and the mode test lengthens the loop (MicroBenchmarks QueryWrite 1.21x slower).

What would change the verdict: an enumerator whose state stays in registers across `MoveNext` (a JIT that promotes the
struct's fields of a `foreach` over a ref struct enumerator, or a different shape of the enumerator), after which the
id load would be on the loop's critical path; check with `tools/perf/jitdisasm.sh` first.

## A retired entity's bits flipped in place (C15): dropped (feat-lane1-core, 2026-11-09)

**Proposed by** the lane 1 core plan (backlog C15, P5): create the rows of a cleanup mask in a table with the `Retired`
column, so retiring an entity flips a presence bit in place instead of moving its row (CleanupBenchmark 106 -> about
60 us expected).

**Why not.** Measured slower (the first lane 1 run): CleanupBenchmark 105.6 -> 133.5 us. The cause found: the release
pass tests all 10,000 rows' bits, and every freed entity leaves a hole that the pass's end fills from the table's tail;
destroy fell 53 -> 29 us but release rose 32 -> 76 us.

What would change the verdict: a release that walks only the retired rows (a list of them kept by the retire step, or
the word summaries of the Retired column skipping words with none) and holes left for the next creations instead of
filled at once; both are measured on CleanupBenchmark and DestroyLogBenchmark.

## `Removed<T>` from a log of removals (C17): not built (feat-lane1-core, 2026-11-09)

**Proposed by** the lane 1 core plan (backlog C17, P7, low): answer `Removed<T>` from a log of the removals instead of
scanning the table's word summaries.

**Why not.** Measured before building (the first lane 1 run): the cost of a `Removed<T>` pass is per visited row
(21-37 ns), which a log still pays (it visits the same rows); the summary scan the log would replace costs about 28 ns
in all. Nothing to buy.

What would change the verdict: a `Removed<T>` pass over a very large table with few removals, where the scan of the
word summaries (not the visited rows) dominates, measured with RemovalComparison at that shape.

## A batch pass's tested tables out of line (C14): not shipped (feat-lane1-core, 2026-11-14)

**Proposed by** the lane 1 core plan (backlog C14, the frame split of `World.Masked` / `Batches`): run a table whose
rows must be tested out of line (a NoInlining walk per table or chunk), so the job's loop inlines under that walk's own
budget and the pass over tables keeps only the lean loop of a table whose rows all pass.

**Why not.** The masked half is in the base already: the first lane 1 run measured it from 3315196, before 42b8e9d
("Run a masked pass's walk over words out of line") made `MaskedRuns` NoInlining, and its LateHoles gain (Move2
0.79-0.84x, Move3 0.82-0.92x, Step 100k 0.86-0.89x) is that commit's. The rebuild ran the batch half
(`ForEachBatchRuns`' tested loop as a NoInlining `TestedRuns`) against fc26ea4, default job, two interleaved rounds:
the batch passes over tested tables are a wash (KernelBenchmark CycleHolesScalar 1,000: base 5,533 / 5,973 ns, head
5,660 / 5,978 ns; 100,000: 614 / 586 us against 635 / 585 us; OptionalScalar 100,000: 152 / 146 us against 139 / 141
us; 1,000: 1,347 / 1,477 ns against 1,420 / 1,447 ns), all 0 B. LateHoles read slower on head in both rounds (Move2
1,000: 335 / 339 ns against 453 / 400 ns) on a machine at load 5-13 from other agents' runs, but its Tier1 code is the
same: `Masked` 2,126 bytes on both sides, `MaskedRuns` 2,289 against 2,291 and 2,722 against 2,709, instruction for
instruction apart from addresses (listings from the benchmark process, `--dev`), and a base `--dev` run read
Move2 1,000 at 387 ns, inside head's range. So the gap is process placement, not code, and the batch half buys nothing.

What would change the verdict: a batch job whose loop runs past the inliner's budget of `Batches` (two widths of
loops, or lookups, as LookupGatherBenchmark's ParallelHeavy did for masked passes before 42b8e9d), seen as a call per
run in `tools/perf/inlining.sh`; then the same split pays and is measured on that job.

## C# 15 extension indexers: not added (feat-net11, net11.md B10; owner, L22)

**Proposed by** the .NET 11 research (docs/plans/designs/net11.md, B10): C# 15 lets an `extension` block declare an
indexer, so access could read `world[entity]` or `entity[typeof-like key]` beside the generated members.

**Why not.** The owner decided (ledger L22): the generated members (`entity.Health`, `world.Score`) are already the
short form of every access, and an indexer would be a second syntax for the same thing, with no speed to gain (both
inline to the same column access). It changes the public API, so it was asked, not built.

What would change the verdict: an access the generated members cannot name (a key only known at run time, such as a
component chosen by data), where an indexer would be the only short form.

## .NET 11's Unzip / Zip and CreateGeometricSequence in the vector loops: not used (feat-net11, net11.md B1, B2)

**Proposed by** the .NET 11 research (docs/plans/designs/net11.md): the new portable lane APIs for the de-interleaving
loads of `Interleaved` (B1) and the lane-bit masks (B2).

**Why not** (net11.md section 3 has the listings). B1: on AVX2 `Vector256.UnzipEven` / `UnzipOdd` take 8 shuffles for
a pair of fields where `Interleaved.Load2` takes 4; on AVX-512 they become `vpermt2ps`, which `Avx512F.VL` has offered
since .NET 8 (a candidate for the Core lane on both runtimes, not a .NET 11 item); ARM64 already uses LD2 / LD3 / LD4.
B2: `CreateGeometricSequence(1, 2)` folds to the same constant as the literals on x64, so a .NET 11 branch would only
fork the code.

What would change the verdict: B1, a JIT lowering of Unzip on AVX2 shorter than shufps + vpermpd; B2, the owner's M4
numbers for ARM64, where the masks are static readonly fields a folded constant could replace.

## The slim event kept on .NET 10 for the helpers' wake: not done (research-scratch-flake, 2026-12-17)

**Proposed by** the research-scratch-flake round: keep the helpers on a `ManualResetEventSlim` where the runtime is
.NET 10 (its lock an `object` under the native Monitor: no allocation) and park them on an `AutoResetEvent` only from
.NET 11 (its lock a `Lock`, whose wait event a blocked `Set` made on the posting thread: 120 B).

**Why not.** The `AutoResetEvent` wakes a parked helper about 2 µs later on .NET 10 under Linux and level on .NET 11:
ParkedWakeBenchmark (300 µs idle, then a pass of 16,384 light rows on 4 threads), medians of 6 interleaved rounds on
.NET 10 305.1 µs (slim) against 307.4 µs (auto), the rounds' spread 304.5-308.2 on both; 4 rounds on .NET 11 306.2
against 306.2. It is paid once per pass that finds the helpers parked (idle past their 100 µs spin): a 60 Hz tick wakes
them once, 2 µs in 16.7 ms. Back-to-back passes do not park and measured level within the machine's noise
(ParallelPassBenchmark, ParallelSystemsBenchmark, ParallelRunnerBenchmark, SystemDispatchBenchmark.ParallelStage, 2-6
rounds). Two primitives picked by the runtime's version would be a branch and a second wait path for that.

What would change the verdict: a workload that parks its helpers between most of its passes (passes more than 100 µs
apart, many per tick) and measures the 2 µs per pass there, or a .NET 10 servicing release whose slim event allocates
too (then one primitive again).

## Two boxes per wide cluster, and clusters cut where the key jumps: not built (research-pair-wide-clusters, 2026-12-17)

**Proposed by** research-pair-churn's open line: after a sort about 3 % of a crowd's clusters of 8 rows span a jump
of the Morton order (up to the map), so (a) draw each wide cluster as two boxes, the rows on each side of its widest
step, or (b) cut a cluster where the key jumps (clusters of fewer rows than the lanes).

**Why not.** Both answer the jumps, and the key that has none answers them better. A model of the cluster pairs over
the benchmarks' crowd (100,000 rows, crowd / sparse): Morton 343.6k / 148.3k; (a) 314.5k / 128.9k; (b) 310.9k /
128.7k, before what its partial lanes cost; a Hilbert key 251.1k / 87.9k, which shipped (by half the cutoff 226.0k /
87.6k). On top of Hilbert, (a) and (b) change the pairs by under 0.5 %: only 13 of 12,500 clusters stay wide, where
the curve leaves the map. Each would add work to every pass (a second box drawn and checked per cluster, or a
cluster's rows kept apart from its lanes) for that.

What would change the verdict: a key whose jumps stay (an `[OrderBy]` of the user's own; three axes take the
Hilbert key since `research-pair-hilbert-3d`) and a measured share of the pass's pairs in its wide clusters.

## A tile step optimized at once: not done (research-tile-step-tiering, 2026-12-18)

**Proposed by** research-voxel-pingpong: the voxel scent's `[GaussSeidel]` step (Vector128 code) runs at Tier0 for a
part of the sample's short run (0.40 ms a tick in its `MeasureSystems` against 0.17 for the hand-written form, which
`stackalloc` kept from OSR and so had compiled with full opts at once); get the generated job's method optimized sooner
without losing PGO.

**Why not.** The method is not stuck: no method of a short run is promoted until the runtime's call-counting delay
passes (100 ms with no new Tier0 code; the sample compiles about 3,560 methods at Tier0 and is first quiet at about
1.0 s), then one background compiler takes them through Instrumented Tier0 to Tier1. The step went Instrumented at tick
972-1,193 of 1,200, and Core's part of the pass with it. Tier1 with PGO needs the instrumented runs first, and when
they start is the process's setting, so no generated code can make it sooner. The only per-method hint,
`AggressiveOptimization` (which the generator could set only on a copy of the user's body), compiles with full opts
and no PGO: over the first 300 ticks 0.21 ms a tick against 0.24-0.27, but the rest of the early cost is Core's Tier0
code, and the steady state pays: TileColdStart's `[GaussSeidel]` rows on one thread +4 to +24 % in both of two rounds
(none over the rule), the sample's step after 3,000 ticks 0.037-0.045 ms against 0.031-0.039. Numbers: backlog
`research-tile-step-tiering`.

What would change the verdict: a runtime API to promote a method's tier, or a short-lived host (a test, a sample run of
seconds) that wants its first seconds over its steady state: it sets `System.Runtime.TieredCompilation.CallCountingDelayMs`
to 0 in its runtimeconfig (`<RuntimeHostConfigurationOption>`; BenchmarkDotNet's job sets the same as
`DOTNET_TC_CallCountingDelayMs`), measured in the sample at 0.20-0.22 ms a tick over 1,200 ticks against 0.39-0.46,
with the first 300 ticks slower (0.33-0.37: the background compiler competes with them).

## Emit lists reserved for a pass's peak of chunks: not built (research-voxel-late-allocs, 2026-12-18)

Owner, 2026-12-25 (L69): `world.ReserveEmitted<T>` is not added.

**Proposed by** research-voxel-late-allocs: the voxel server at 2,000 players allocates 342,720 B in SendEntitiesSystem
after its warm-up (of 567,904 left), and no reserve can stop it. Cause (an allocation trace of the late ticks and a probe
of `EmitPool<EntityUpdate>`): the pass emits one record per moved row, each chunk of it into a list of the pool; the
night's zombies raise the pass's rows, its chunks (cut by count, 1,024 rows) go from 3 to 9 at ticks 301, 357, 401 and
501, and each new chunk takes a new list of 16 records that doubles to 1,024 (16 -> 1,024: 56,448 B of arrays and the
list, 57,120 B a chunk; 6 chunks). A list keeps its size, so the 9 lists hold the next nights without allocating.

**Why not.** What a chunk's list needs is its records, which only the method knows (one per row here; any number
elsewhere). Sizing each chunk's list from its rows (the room `World.ChunkRoom` already gives the chunk slots) would hold
the tables' room times the record's size for every emitting pass, however few records it emits (a pass emitting a few
events over a million rows would hold a million records). Two forms would cover it, both larger than a fix: (a) a
reserve the user states, `world.ReserveEmitted<T>(records)`, with the chunks' lists made of blocks taken from one pool,
so that the records a pass emits in total bound it (a chunk past its block takes another, appended as a segment, as
`EmitStore` joins chunks); (b) the generator proving "at most one record per row" (one `Add` outside any loop) and the
cut sizing those passes' lists from their rows. A new list taking the pool's largest size at once would halve the bytes
(one array of 1,024 instead of the doubling chain), but the singleton's own list returns to the same pool at the
size of a whole pass's records, so its largest size is no chunk's.

What would change the verdict: a server whose emitting passes grow after its warm-up every day rather than once (the
voxel server's lists stay after its first night), or the owner choosing (a)'s API.

## A value index's lists reserved by length: not built (research-voxel-late-allocs, 2026-12-18)

**Proposed by** research-voxel-late-allocs: after its warm-up the voxel server's index lists allocate about 110 KB
(DigSystem 39,856 B, GridSystem 29,432, NightSpawnSystem 24,752, AoiViewSystem 7,080, FootprintSystem 4,392,
ItemExpirySystem 3,672, PickupSystem 1,504, PlayerRespawnSystem 328): new arrays of a key's entities
(`SpareIds.Grow`: 8 to 256 ids, 88 B to 2,072 B) and the spare lists by length growing (`SpareIds.Return`). The keys
are a chunk (`InChunk`, `Footprint`: a horde of zombies in one chunk at night, 65 to 128 entities) and a drop tick
(`Dropped`: the items dug in one tick, which rises over the run); each new peak of the keys holding 5-8, 9-16, ... 129-256
entities at once takes arrays of that length.

**Why not.** `Reserve` gives an index room for a key per entity reserved, an array of 4 each (`SpareIds.Reserve`), which
covers keys of up to four entities. Spares are kept by length (a list doubling to its power of two), so covering any
spread of n entities over keys needs arrays at every length: about 2n ids per length class, log2(n) classes: 2 log2(n) times
the ids themselves (22 times for 2,000 items, 27 for the chunk index's 10,000 entities). Taking a longer spare when none of
the length is free was tried: 115,136 -> 102,000 B (11 %), and arrays then sit in shorter lists. A slab of ids shared by
the lists (lists as runs of a pool, moved when they grow) would bound it by the entities, a redesign of the index.

What would change the verdict: an API naming the largest key (`Reserve` of an index with a key size, the user's
peak: a chunk's entities), or a measured index whose lists churn by length every tick (here they settle after the
first night).

## A parallel pass's state made when its system is added: not done (research-voxel-late-allocs, 2026-12-18)

**Proposed by** research-voxel-late-allocs: what is left of the voxel server's late allocations once the reserved peaks
are covered is the first run of code after the warm-up, the zombies' passes at the first night: a pass's first
parallel run makes its chunk state (`WorkOf`: its work, 416-424 B, and its chunk slots sized from `World.ChunkRoom`,
8,544 B; ZombieTarget, ZombieChase and Fire), a vector loop's masked tail for a component first walked there makes its
per-thread buffer on every thread (`Interleaved.Tail<T>` through `ThreadSetup`, 200 B; in some runs the runtime grows a
thread's thread-static storage with it, 16,344 B, landing in Fire or ZombieChase as tiering moves it, never with
`TieredCompilation=0`), the first save of a zombie runs Nino's layout initializers of its components (about 23 KB in
ChunkSaveSystem at tick 656), and loads and saves of groups larger than any before give the save's staging world new
tables and blocks (ChunkReadSystem 22,120 B at tick 661; ChunkSaveSystem's other 18 KB over 8 ticks).

**Why not.** None is a peak a reserve sizes: each is code or a kind of data the world meets for the first time. Making
the pass's work and slots in the generated `Create` would move the 9 KB of each pass to `AddSystem`, but the tables a
reserve made may not exist yet there, and the tails, the runtime's statics and Nino's layouts stay. A warm-up that runs
every path (a night, a save and a load of each kind) covers all of them, as the sample's `Steady` check shows (0 B).

What would change the verdict: a server whose first run of a path costs a frame budget, not bytes; or a `Prewarm` API
for systems the owner wants.

## BenchmarkDotNet's 672 B one-offs: no workaround in the config (research-tile-bdn-1b, 2026-12-18)

**Proposed by** research-tile-bdn-1b: keep the runtime's array-pool trims out of the GC-stats run. About one launch in
100 shows exactly 672 B in BDN's `// GC:` line (1 B in the Allocated column at 500-1,500 ops): every forced full
collection runs `SharedArrayPool<byte>.Trim` and `SharedArrayPool<char>.Trim` on the finalizer thread, and BDN 0.15.2
measures right after a `Collect` it does not wait on (backlog item for the evidence). Two ways were found:
(a) the job's environment `BENCHMARKDOTNET_UNITTEST_BLOCK_FINALIZER_FOR_MEMORYDIAGNOSER` set to BDN's `..._ACTIVE`
value, which makes `FinalizerBlocker.MaybeStart` collect until a finalizer of its own runs and then hold the finalizer
thread through the measured ops (the trims queued before it have run); (b) a runtime switch that stops the trims: .NET
10 has none (`DOTNET_SYSTEM_BUFFERS_ARRAYPOOL_TRIMSHARED=false` changes nothing; the callback is registered
unconditionally).

**Why not.** (a) is a hook BDN keeps for its own unit tests, undocumented and free to change or vanish in any release;
it would also change how every class of both benchmark projects (the peers' too) is measured, with extra collections
and a blocked finalizer, to remove at most 672 B once per ~100 launches. The signature is recorded in `audit-perf`, so a
reading of exactly 672 B (or 336 B) is recognized without another investigation.

What would change the verdict: BDN waiting for finalizers after its second collection, or a supported option to block
them, upstream; or the one-offs landing on the site's published rows (a class whose GC-stats run has fewer than 672
operations would show 1 B or more an op).

## The lane kernel's skip, by a hint of the pass rate: not built (feat-lane-shapes-33, 2026-12-20)

**Proposed by** shape 33 (lane-kernel.md, "Shape 33", item 2): a step whose every write is under one comparison leaves
the vector when no lane passes (`if (LI.AllGreaterThan(x, y)) continue;`), as the emitted loops' `Code.Skip` does. It was
built and measured: ChangeTracking's sparse writes 15-30 % faster, but Turn, whose rows pass at random, 23-397 % slower
(a mispredicted branch a vector; under SSE4.1 a vector is one row).

**Why not.** Whether the skip pays depends on how often rows pass, which the code does not say, and a slower common case
is not worth a faster rare one. A hint would say it: an attribute on the method or the condition (for example
`[ForEach(RarelyPasses = true)]`, or a call such as `Rarely(cond)` the generator reads), a public API, so the owner's
call. Reverted; the code is kept in the shape's scratch (`item2-reverted/`) for a rebuild.

The owner chose the self-tuning form first, no new API (ledger L53, 2026-12-21).

**Outcome (shape 34, 2026-12-22):** the self-tuning form recovers the gain with Turn level, so the hint is not needed for
the lane kernel: ChangeTracking's sparse writes 19-35 % faster at the default widths, with AVX2 and at 256 bits, level
under SSE4.1. The emitted loops' `Code.Skip` did make the same trade (up to 3 times slower on rows that pass at random)
and was changed too. The one row a hint could still have bought (Guard, one lane written, 10,000 rows of which 1 % pass) is no
longer slower: 0.95 of the time before at the default widths, 0.98 at 256 bits (2026-12-25, lane-kernel.md "Shape 34").

What would change the verdict: a real pass shaped like that row mattering more than rows that pass at random; then a hint,
or a test every vector for one written lane again.

## VoxelServer as two region worlds: built, L55 (voxel-regions, 2026-12-23)

**Proposed by** the owner's answer Q7 / G14 (2026-10-27). An earlier version of this entry advised against it (ghost
chunks copied after every pass, special cases in most systems); the owner confirmed it (L55). Built as two zones with one
exchange per tick: ghosts stay and take only what changed, and lack the components that would make them act, so of the
systems only the view, the night's spawn, the hunt, the attack and the pickup know that a border exists. The design,
what differs from one world and what was dropped: `docs/plans/designs/voxel-rewrite.md`, section 14.

## More C# ECS libraries in the comparison: Frent, fennecs, TinyEcs, Flecs.NET (comparison-cases, 2026-12-25; not added)

**Proposed by** the comparison pass, which looked at what else a visitor might ask about. On NuGet that day:

| Library | Package | Newest version | Stable? |
|---|---|---|---|
| Frent | `Frent` | 0.9.1-beta (2026-10-29) | no: every listed version of 0.5 and later is a beta |
| fennecs | `fennecs` | 0.7.3 (2026-08-05) | a release, before 1.0 |
| TinyEcs | `TinyEcs.Main` | 2.0.0 | yes (the package `TinyECS` is another, older library) |
| Flecs.NET | `Flecs.NET.Release` | 4.0.4-build.548 (2025-03-12); newest without a suffix 4.0.3 | a binding of the C library flecs |

**Why not.** Adding a library is not one row: it means a port of the headline tick and of every case it has a feature
for (change and removal detection, indexes, relations, hierarchy, bulk calls, saves, parallel work, neighbors), each
written the way its docs teach, checked in setup, kept current at every release, plus its column in the feature table
and a head-to-head page in two languages. A library ported carelessly into one case would be worse than none. The three
compared are the most used.

What would change the verdict: users asking about one of them, or one of them passing DefaultEcs in NuGet downloads
while releasing stable versions; then port all cases for that one.

## A relation's links grown by half instead of doubled (bench-cases, 2026-12-26; dropped)

**Proposed by** the study of `RelationComparison`'s memory: the array of links is doubled, so up to half of it is unused
(80,000 links in room for 131,072). Growing it by half would leave a third at most.

**Why not.** It copies more often, and building the links up shows it. Six alternating rounds, 8 links per player, medians
of growing by half against doubling: 1.056 with 1,000 players (slower in every round, the ranges do not overlap), 0.979
with 9,000 and 0.998 with 40,000 (within the spread). The steady state is level (0.981). What the memory study did ship is
a smaller link, 16 bytes instead of 20: the source it also held was never read.

What would change the verdict: a world of many relations whose unused links weigh more than its start; then growing by
half from a size past which the copies no longer show.

## Columns that start at different offsets of a page: not built (walk from table to table, 2026-12-26)

**Proposed by** the study of `FragmentationComparison`: capacities double, so columns of 4 KiB and more all start at a
page boundary, and a pass over many partly filled tables wants the same sets of the L1 (12 ways here). From 13 tables
of 625 four-byte rows on, a pass took 40 ns a table instead of 20. Asking mimalloc for a quarter more for blocks that are
whole KiB, up to 8 or 16, moves the starts apart without an offset to store.

**Why not.** It gained where one light pass over one column repeats and all its rows nearly fill the L1: 42 to 29 ns a
table at 16 tables of 625 rows, 21 to 14-16 at 24 of 300. Nothing changed for a position moved by a velocity (24 bytes a
row) at any of 16 sizes, nor from 1,100 rows a table on. 16 tables of 2,500 rows took about 5 % more (170-175 ns against
161, one launch each, the cause not looked for). Those columns take a quarter more memory. In a frame
the systems between two runs of a pass replace what it left in the L1, so the case is mostly a benchmark's. Measured by a
probe (best of 100 samples, two launches), not BenchmarkDotNet.

What would change the verdict: a real frame whose passes stay in the L1 over many small tables.

## An index by entity id for one component's random access: not built (random-access, 2026-12-28)

**Proposed by** backlog 5e: a world that asks for it keeps, for one component, the version and the row's place per entity id
(8 bytes an entity), so that access through a handle reads one line of it and then the row.

**Why not.** The bar was to be level with DefaultEcs, and a hand-laid copy of the layout, which pays nothing for row moves,
creates and destroys, is not: 41.8 us against 21.0 at 100,000 entities, 63.8 against 35.7 at 262,144, 330 against 239 at
16,000,000 (numbers and variants in D187). It would still make access through a handle 1.5 times faster at 100,000 and 1.2
at 262,144, and nothing at 16,000,000. A loop that holds the index and walks 8-byte ids gets to 1.17-1.40 times
DefaultEcs' time, and needs a new public accessor. The cost to a row move, a create and a destroy was not measured: the
access alone decided.

What would change the verdict: the owner wanting the 1.5 times for 8 bytes an entity and a write per moved row, though it
stays behind DefaultEcs; then the cost to structural changes is measured first.

## The nearest of many points by its index, looked up once at the end: not built (backlog 5f item 7, 2026-12-31)

**Proposed by** the owner's list for the vector loops: `Seek` keeps the index of the nearest target instead of its x and y, and
reads the target once at the end (4-5 % faster in Rust on an M4).

**Why not.** On x64 it is slower, 0 B either way (2.10 GHz Sapphire Rapids VM, µs at 1,000 / 10,000 rows, the two loops written
by hand beside each other):

| Loop | keeps x and y | keeps the index |
| --- | --- | --- |
| Vector512 | 2.51 / 25.6 | 2.66 / 26.5 |
| Vector256, AVX-512 machine | 3.29 / 32.0 | 3.76 / 37.1 |
| Vector256, AVX2 only | 5.46 / 55.3 | 5.77 / 57.5 |

The lookup at the end (a permute of a table or a gather per coordinate) costs more than the one select a step it saves.

What would change the verdict: a measurement of the generated loop on ARM64 that gains more than the 4-5 %, enough for a form
of its own there.

## A column per field: not built again (backlog 5f item 7, 2026-12-31)

**Proposed by** the owner's list, to be checked against D90 first. `[Layout(Soa)]` was measured and dropped in
[D90](content/decisions.mdx): `ref Position` is a reference to one struct in one place, which a column per field cannot give.
What the list wanted from it, no shuffles for statements of single fields, is what D197 now does without moving a field.

What would change the verdict: an owner decision to give up `ref T` for such components.

## A reduction that holds a nested struct as a vector loop: not built (2027-01-01)

`Reduce<Extent>`, where `Extent` holds an `Area` of four floats, runs row by row: `ReduceBenchmark.BoundsParallelReduce` takes
104 us over 100,000 rows, and the same box with the four floats as fields of the reduction 12 us. The cause is in the generator:
`Kernel.Reduced` gives lanes only to fields of a reduction that are numbers, and reads `Combine` field by field.

Not built, because the flat form does the same job, is shorter (`[Min]` and `[Max]` write `Combine`), and EECS055 names the field that
stands in the way. The threading page says to write it flat.

What would change the verdict: a reduction type from another library that cannot be flattened, or a user asking for it.
