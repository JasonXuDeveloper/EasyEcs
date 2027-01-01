---
name: audit-vector-loops
description: "Audit and extend the vector loops the EasyEcs generator writes from plain [ForEach] methods (Kernel*.cs, Burst's idea) - which reads, value writes, tag and structural writes, conditions and parameters become SIMD, side effects that keep a method scalar, the exact fixable reason EECS055 / EECS056 report (and the split it suggests), and the proof each form needs. Use when a method stays scalar, when adding a vectorized form, or when changing Kernel. Triggers: Kernel*.cs, EECS055, EECS056, Vector<T>, SIMD, \"not vectorized\", \"why scalar\", if conditions, side effects, 向量化, SIMD, 没有 SIMD, 拆分条件."
metadata:
  internal: true
---

# Vector loops audit

Users write a plain `[ForEach]` method; the generator emits the vector loop (`Kernel*.cs`, D68 / D90). The goal:
every method that only reads and writes components of the rows it visits runs as SIMD, whether it writes a number,
a state (a tag) or the table itself (adding, removing, destroying). Files: `Kernel.cs` (`Kernel.Vectorize`: the loop
or the reason), `Kernel.Narrow.cs`, `Kernel.Struct.cs`, `Kernel.Wide.cs`, the job emission in `SystemGenerator.cs`,
`Interleaved.cs` / `Lanes.cs` / `World.Bulk.cs` in the core. `audit-generator` owns the rest of the generators;
`audit-analyzer` owns the EECS055 / EECS056 descriptors.

## Every vector form runs on ARM64 too (the owner's rule)

A form is done only when ARM64 (NEON / AdvSimd, 128-bit; SVE is not used) runs it as a vector loop, or the reason
it cannot is recorded and the form falls back to rows there:
- Write with the cross-platform `Vector128` / `Vector256` / `Vector<T>` APIs first; an x86 intrinsic (AVX2 permutes,
  AVX-512 `CompressStore`, gathers) is one path behind `IsSupported`, next to an AdvSimd or `Vector128` path
  (`AdvSimd.Arm64.VectorTableLookup` for permutes and compress, 4-wide blocks for 8-wide ones).
- On ARM64 `Vector256.IsHardwareAccelerated` is false and Vector256 runs as software: pick the width from
  `IsHardwareAccelerated`, never from `IsSupported` of an x86 class alone.
- A gather pays only when each lane's address is one gather away: resolving a lane's table through a chain of
  loads (record, table, column, presence) costs what the row-by-row lookup costs (D131's walk). Layout that puts a
  vector's targets in one table (`GroupBy`, ordered rows) is what makes gathers win.
- No gather on ARM64 in .NET 10: a gather form says what ARM64 does (rows, or scalar lane fills if measured).
- Proof on this x86 machine: the tests run once more with `DOTNET_EnableAVX=0` (128-bit paths); benchmark classes
  guard every intrinsic so they run on ARM64, and result tables carry an ISA column. The owner runs ARM64 numbers.
  The .NET 10 knobs are `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX2=0`, `DOTNET_EnableAVX=0`; `DOTNET_EnableAVX512F=0`
  is silently ignored, so read the ISA column of every result before trusting it. `DOTNET_EnableAVX=0` is not a
  NEON proxy for loops that need a deinterleave (pairs of multi-field components): x86's 128-bit path runs them one
  pair at a time where NEON's LD2-4 would not, so their ARM64 verdict waits for the M4.
- **Selects at 128 bits on x64 without AVX** (package E, docs/plans/designs/lane-kernel.md): SSE4.1's BLENDVPS /
  PBLENDVB read their mask from XMM0. Where the register allocator kept a value the loop carries in XMM0 (a constant
  hoisted out of the runner's loops, an accumulator), it stores and reloads it around the blend in every iteration:
  a store-to-load chain carried by the loop, which bounds a short loop (Tally, Cool, Brighten, Step 1.4-2.3 times
  slower under `DOTNET_EnableAVX=0`). The xor form `f ^ ((t ^ f) & m)` (`Interleaved.Select`) has no fixed register
  but costs two uops more per select, three cycles of latency where the blend takes one, and temporaries that stop
  the JIT hoisting the loop's constants (Gate: every constant loaded in each iteration). So `Kernel.Selects`
  (applied before `Kernel.V` is replaced, on one loop's text) writes `Interleaved.Select` only in a loop with one
  select; a loop with several keeps ConditionalSelect (Gate, Grade, Clamp and a masked Step ran 8-24 % slower in the
  xor form). With AVX and on ARM64 `Interleaved.Select` is ConditionalSelect, the same bits. A new emission site of
  a Vector<T> / Vector128 loop calls `Kernel.Selects`; the Vector512 text keeps ConditionalSelect (mask registers).
  Check an SSE-only listing for `movaps [rbp-..], xmm0` inside a loop body, and for constants loaded in it.
- **Compaction-shaped loops** (a mask to a list of rows or values): store whole vectors while the destination has
  room for one, then the last selected elements one write per set bit. A step that branches on its part of the mask,
  or a variable-length partial store per step, kills the 128-bit and AVX2 forms. Sparse words (12 or fewer set bits)
  take one write per bit. Tables are `ReadOnlySpan<byte>` literals (assembly data), never `static readonly`.

Where each form stands on ARM64 (2026-10-26; update this table when a form gains its ARM64 path, and add every new
form to it):

| Form | x86 | ARM64 today | ARM64 path to add |
|---|---|---|---|
| Plain vector loop (`Vector<T>`, Vector512 block where AVX-512), masked tail, narrow and mixed lanes, math lowerings (`LaneMath`, `LaneMath.PerLane`), `Lanes.Bits`, `Emit.AddLanes` | vector | vector (`Vector<T>` is 128-bit) | none needed |
| EntityRandom draws (`RandomLanes`: six 8-byte multiplies per lane, `RandomLanes.IsAccelerated` = vectors of 256 bits and up) | vector (AVX2, AVX-512; rows under SSE alone) | rows (two lanes of emulated multiplies per 128 bits lose to the scalar draw: EntityRandomBenchmark under `DOTNET_EnableAVX=0`) | owner's M4 run of EntityRandomBenchmark to confirm the gate |
| Tables at a lane index (`TableLanes.Pick`: AVX-512 / AVX2 VPERMD, `Vector128.Shuffle`) | vector | vector (`Vector128.Shuffle`: TBL) | owner's M4 run of KernelBenchmark SteerTable |
| Components of several fields, `Vector2/3/4` (`Interleaved`: AVX2 / AVX-512 shuffles, NEON LD2-4 / ST2-4) | vector | vector | none needed |
| Narrow lanes' masks of a word (`Interleaved.Lanes8` / `Lanes16`: the word's bits spread by a multiply per ulong) | vector | vector (`Vector<T>` of 128 bits: 2 ulongs) | none needed |
| Wide components (`Kernel.Wide`: AVX-512 two-source permutes; ARM64 NEON TBL / TBX, `Interleaved.Pick` / `PickInto`) | vector on AVX-512 | vector where its own gate pays ("(Vector512 only)" otherwise) | M4 numbers to check the gate's cost model |
| A whole value written under a condition (`Interleaved.StoreSelected`: AVX-512's masked store, `FlatCode.Selected512`) | vector on AVX-512 only (AVX2's masked store is microcoded on Zen 2 and 3) | rows (NEON has no masked store; loading and storing every row loses to copying the passing ones, 1.2-2.3x) | none on NEON |
| Mask to rows (`Lanes.Compact`: AVX-512 CompressStore; AVX2 table + VPMOVZXBD; 128-bit PSHUFB / TBL table) | every ISA (8-byte lanes: AVX-512 or the bit walk) | TBL table | owner's M4 rerun of `CompressBenchmark` |
| `Lookup` gathers (`LookupLanes`, on request) | AVX2 | rows (D131) | none in .NET 10 |
| Core scans (`BitMask`, tick filters, `Tile` copies) | vector | vector (AdvSimd / `Vector128` paths) | none needed |
| Prefetch of lookup chases (`Lookup.Prefetch` / `PrefetchRow`, `Sse.Prefetch0`) | prefetch | nothing (.NET 10 has no ARM64 prefetch outside SVE) | none in .NET 10 |

The `arm64` CI job runs the unit tests on ARM64 hardware, and `EveryVectorFormRunsAsAVectorLoopOnARM64` prints every
vector method's loop line there and fails on "; rows on this hardware" except gathers,
EntityRandom draws, "(Vector512 only)" forms and AVX-512's masked stores.
- **A gate per form**: a form with several widths gates each width on its own cost model and emits only the widths
  that pay; EECS055 reports the reason only when none pays. Lines for one width carry a marker (`Kernel.Mark512` /
  `Mark128`) that `SystemGenerator` keeps or drops per loop, so one kernel text serves both widths. `__loops` lines end
  with "; rows on this hardware" when the running machine has none of the emitted widths: a vector claim is about this
  machine.
- **ARM64 on this x86 machine** (qemu-user): `qemu-user-static libc6-arm64-cross libstdc++6-arm64-cross
  libgcc-s1-arm64-cross`, `QEMU_LD_PREFIX=/usr/aarch64-linux-gnu QEMU_CPU=neoverse-n1 DOTNET_EnableWriteXorExecute=0`
  (qemu 8.2's default "max" CPU crashes optimized .NET code), a self-contained linux-arm64 publish with a small
  reflection test runner (NUnitLite's dispatcher crashed), ARM64 Tier1 code through `DOTNET_TieredCompilation=0
  DOTNET_JitDisasm=... DOTNET_JitStdOutFile=...`. Correctness and machine code only: timings come from real hardware.
  CoreCLR under qemu is not reliable past that: with SVE (neoverse-n2) the runner crashed in its first test, with SVE
  off it overflowed the stack, and the aarch64 sysroot has no libssl; so an SVE path (the PRFB prefetch) is proven only
  by the arm64 CI job or real hardware, and its report says so.

## What becomes a vector loop

- **Reads**: `in` / `ref` component parameters (one column load per lane group, interleaved fields deinterleaved),
  `Maybe<T>` (presence as a lane mask), singletons (broadcast once per pass), constants and job fields. Reads of other
  entities through `Lookup<T>` (`lookup[id]`, `Read`, `Has` at an `EntityId` lane) are AVX2 gathers from the one table
  a vector's targets live in (Kernel.Lookups.cs, D131), written only for `SimdMode.Require`: what they
  take depends on the rows, the body and where the targets live (D131's tables: 0.5-0.8 of the method row by row over
  100,000 rows, up to 1.2 over 1,000, more below), which is the data's, so Auto keeps the rows one by one and EECS055 says why
  (Info); a run of fewer than `LookupLanes.FewestRows` rows is the method's. A vector it cannot resolve leaves before
  its gathers and backs off (3, 15, 63 vectors run the method in one out-of-line call per span); a change there is
  measured with `LookupGatherBenchmark` (all three spreads, 1k to 1M) and the tests in `KernelLookupTests` (every form
  against its `SimdMode.Off` twin, bit for bit, 1 and 4 threads, 0 B). Sorting the reads by target table was measured
  and dropped (1.37-9.0 times the row-by-row time); an index lookup stays scalar.
- **Value writes**: assignments, compound assignments, several fields (a `Mut<T>` parameter keeps the method scalar); under a condition a masked
  blend (`Vector.ConditionalSelect`) then a store; a tracked component stamped only where the mask is set.
- **State and structural writes**: a tag or component added or removed, a destroy (`[Consume]`), recognized by
  meaning, not by name: the generated members (`SetDead()`, `RemoveX()`, `SetX(v)`) and the generic forms
  (`Set<T>()`, `Set(new T())`, `Remove<T>()`, `Destroy()`) through `Symbols.StructuralChange` (`Kernel.Structural.cs`).
  The condition runs as a vector loop into a lane mask, the passing rows are marked (`MarkedRows`), and the change is
  applied after the pass by the `World.Bulk` row ops: whole words where a table changes in place, else row by row in
  the order the pass marked them, inside a pass of their own, so every table keeps the method's row order (later
  passes emit in the scalar method's order, ids are freed in its order: D122). A destroy reaches other rows through the
  target rules (`ChildOf`, `WhenTargetDestroyed`): the pass asks `World.DestroysAlone` first and runs the method's own
  job where a rule could take one of its rows away (D186, `DestroyLoopTests`); a new way for a destroy to touch another
  entity belongs in that test (`World.RulesSpare`). `Emit<T>` records of one
  to four lanes of one size (an `EntityId` is two of 4 bytes) are appended compacted (`Emit<T>.AddLanes`,
  `RecordLanes`, D182): each field compressed by the mask, interleaved, stored as whole vectors. Several 8-byte lanes
  take 512-bit vectors only (`Code.Records512`): at 256 bits they lost at low pass rates. Every row takes the vector form (the last rows through
  `Interleaved.LoadTail`), and hardware without the loop's vectors runs the method's own job (`Job{i}Rows`), which
  makes the changes row by row: it must not carry `INoStructuralChanges`, or its frozen pass throws at the first
  change. Whether a body changes structure is read by name where the generator cannot bind a generated writer
  (another generator's output: `Symbols.IsStable` for methods, `LambdaPass.IsStable` through
  `Symbols.UnboundEntityWriter` for lambda passes); a lambda pass that missed it passed every test with vectors and
  threw under `DOTNET_EnableHWIntrinsic=0` (fix-no-simd-structural), so a structural form is proven there too, and by a
  twin that stays scalar on any hardware (`ALambdaPassChangingStructureRowByRowRunsUnfrozen`). Several
  changes under one condition, each of a uniform value, are given to each marked row in the method's order
  (`MarkedRows.ForEach`, never change by change: the row order would differ, and with it what later passes emit); changes
  under several conditions or of a row's value replay the method on the marked rows, only on `SimdMode.Require` and
  only when it only reads (it loses where most rows change: D183); a method may change a component it takes only when nothing uses that parameter after the
  change (`Kernel.UsedAfter`: a later reference in the body, or any reference in a loop holding the change; a Maybe of
  it is refused), since the method sees the change at once and a vector loop after the pass; a method that changes structure has
  no cold branch (its rows cannot run the method during the pass). A **cold branch** (`Kernel.Branch`, one mechanism:
  add what it may hold there, never a second path) holds whatever throws `Unsupported` without `IsWholeMethod` under a
  condition: a call, a use of the Entity, a write of a value the loop reads once per run (`Kernel.Reread` reads
  every such value again after the method ran, else the condition compares a stale broadcast), and the statements after
  `if (c) return;` unless the reason is one the user can rewrite. `ColdRows`, one static per job and per
  element loop, sends more vectors to the method while bails follow one another, and keeps that from pass to pass by
  where the rows lie (never once per job: the last table would decide for all); a change is measured with `ColdBranchBenchmark` at every rate, not only where no row takes
  the branch. The loop over vectors holds no call and shares no value with the call after it but the columns' refs and the
  row count: the JIT keeps what lives over a call in the frame and goes through it every vector, called or not; the row
  index is each width's own (`OwnIndex`), and a run whose rows rest ends with their call (`Resting`), for the same reason. Rows of a
  masked word that a cold branch sends go from one set bit to the next (`PassingRows`): with holes at random a test per row cost 1.14 times
  (a lookup sends one vector's rows at a time and keeps the test: there the walk cost 1.03 to 1.05). A batch
  method whose loop has nothing for its vector form (a short span, rows that rest) runs the method itself, asked before it
  (`Asked`), or, where that cannot be told from its parameters, its loop uncut (`Pieces`): cut into pieces, or beside the call of the
  vector form, the same loop ran 1.03 to 1.10 times. A method
  most of whose rows are scalar ran 9 % slower after a single 512-bit vector, the same instructions (D189; a lower clock fits it),
  so nothing makes a vector before `ColdRows.Rests` is asked: compare with `DOTNET_EnableAVX512=0` before looking for a cause in it. The generic form keeps its EECS033 Warning (a
  better generated member exists), never an Error.
- **Wide and mixed rows** (`Kernel.Wide`): a component of more fields than the loop splits, or of mixed types, where
  the method uses a few fields of one lane size. Load several rows as whole vectors, pick each used field into one
  vector with permutes (two-source `vpermt2*` on AVX-512; single-source `vpermpd` / `vpermps` plus blends on AVX2),
  write back only the vectors holding written fields, the other bytes as loaded. One row per vector (one useful lane)
  never pays. It pays only when the method's operations outweigh the permutes (`Gate`); otherwise EECS055 suggests
  splitting the used fields into a component of their own, which is always the fastest form.
  The 32 IL locals are checked by counting the emitted loop (`Kernel.FitLocals`, constant broadcasts that
  `SystemGenerator.Constant` removes left out), not by a cost model: past 32 the AVX-512 form is dropped, the 128-bit
  form stays, and with neither the method is scalar with the reason (fixable when a split helps). Fewer locals come
  from extracting a field into its own name, reusing a merge's first input and one temporary for the packed stores.
- **Lanes of two sizes** (`Kernel.Pairs`): columns twice as wide as the narrowest are a pair of vectors per vector of
  the narrow lanes (WidenLower / WidenUpper). Four times as wide (byte cells beside float cells, a byte beside an int)
  stays scalar: Kernel.Pairs follows a wide value as two halves (`_half` 0 and 1), and a form of four quarters (two
  widening steps, four copies of every wide operation) is not built or measured. EECS055 says so and what to change (widen the narrow type to half
  the wide one, or split the method by lane size); a test keeps that reason (`ACellStepOfMixedLanesSaysWhatToChange`).
- **Inner loops** (Burst's loop vectorizer): a scalar `for` / `foreach` over a span inside a method the generator
  already compiles (a `[ForEach]` method, a `ParallelFor` job's `Execute`) is a vector loop over its elements: a
  `DynamicBuffer<T>`'s elements, an `[InlineArray]` or fixed buffer field, an `IForSpan<T>` / `IForRange` body, a
  neighbor list. One core for every element loop; the per-row loop and the element loop share the same lowering of
  the body. Inferred, no declaration (`audit-generator`, declaration surface: inference first).
  Built for methods run row by row (Kernel.Loops.cs, SystemGenerator.Elements.cs): the loop body is desugared into a
  static local function (elements as ref parameters, `Lane.Streams`; the method's unwritten variables as values) and
  translated by `Vectorize`; the method is copied (BodyCopy) with a NoInlining `__Elements{k}` (called for a span of a whole vector) before each
  loop that returns the index it stopped at, so the loop as written runs the tail and any vector a lane of which would
  throw. A for-loop runs the vector form only under its guard (bound within every span, written spans apart:
  `__Apart`), else the loop as written runs and throws where it would. Each loop left scalar is a schedule line and
  an EECS055 at its keyword with the reason (a second descriptor of the id; loops that walk no span are not reported).
  Check a new element-loop form against the method under SimdMode.Off bit for bit (ElementLoopTests), empty and short
  buffers, 1 and 4 threads, 0 B; and the generated text of existing code unchanged but for the loop lines (dump both
  trees with EmitCompilerGeneratedFiles: file names of lambda and tile-load files hash the source path, compare those by
  content).
  What an element loop takes beyond writing its elements: a variable of the method written only as one reduction
  (`t += e`, `t = Math.Min(t, e)`, a masked `n++`, `found |= c`: `ReduceOp.Of` → `Lane.Sums` → `Kernel.Summed`, a
  `Reduction` with no T whose lanes start at the operation's identity and fold into the variable when the vectors stop, also at a
  bail after the vector's lanes are set back; a float sum only under FloatMode.Fast, two chains as a row loop's);
  the index read as a value (`_index`: lanes `Row + Indices` of int; widened to an 8-byte integer through
  `WideIndex`, which keeps the int's low 32 bits and sign-extends as the conversion does); a batch method's loops over
  its rows; neighbors at constant offsets (`s[i ± k]`, |k| <= 64: a stream per (span, offset), passed from its
  element at index + k so no ref points before a span's start, outside its object; a guard per offset; a span
  written and read at another offset stays scalar, since a vector loads before it stores while the loop as written
  reads what it just wrote; aliasing between different spans is `__Apart` at run time, not a proof from roots); a
  lambda pass's body (`WithElementLoops`); calls inlined as a method's; a method's private static helpers
  and fields through accessors of the copy (`BodyCopy.Accessors`). Not reported by EECS055 (`WalksElements`): a loop
  computing with vector types (written by hand: EECS103's in a batch method), a method whose body names one (its loops
  are the hand-written loop's tail), a loop holding another (each inner loop is its own), elements that are not plain
  values. Read the schedule's loop line for a cold branch (`; the elements of a vector with a lane that takes a cold
  branch run as written: ...`): an element loop whose common case is the cold branch bails on almost every vector
  (`ColdRows` has it run as written, never faster), so a vector form with a cold line is checked like a scalar one (the height map's `(byte)y` was one: `Scalar` dropped
  numeric conversions, a C# `case A or B when c` guarding both patterns).
- **Cells of a tile** (the shader form, built on the inner loop): a method that computes one cell from its neighbors
  by offset; the generator writes the pad, the row walk and the element loop, the neighbor reads unaligned loads at
  offsets in the padded texture, so users write no `Load128`. Built (Kernel.Cells.cs, SystemGenerator.Cells.cs): a
  `[ForEach]` method taking a `Cell<TCell, TTile>` by value and an `out TOut` (the entity's `DynamicBuffer<TOut>`);
  its body is an element loop over a row: each constant offset `w[dx, dy, dz]` / `w.Value` a stream from the row's
  start plus `Cell.Offset`, the out cell a written stream, `X` the index's lanes, `Y` / `Z` and the method's other
  parameters values. What keeps it scalar: the cell used other than at a constant offset (handed to a helper, a
  variable offset: fixable), a parameter by ref or ref-like, a wide cell, gathers, records, structural changes; the
  reason is the schedule line and EECS055 / EECS056 on the method. Rows the offsets do not read (no `X`/`Y`/`Z`) are
  skipped and get what the method computes on `Cell.Blank` (exact for any body, no f(0) = 0 assumption). The bar is
  the hand-written `Load128` tile method (TileBenchmark: Blur9_Cell, Laplacian_Cell, TileActive's Cell), checked in
  Tier1 (one load per offset folded into the arithmetic, no call in the row). Lessons kept:
  - The row's loop runs inline in the pass, not as an AggressiveInlining local function: the JIT inlines no callee with
    more than 32 locals (three widths of nine streams are more), and a call per row of 16 cells costs as much as the
    row. Inline, the loop's names (`e1`, `i`, `rows`, `at`, `x{n}`, and Kernel's own `__p{n}` copies of the values)
    share the pass's scope, so the pass names its parameters `__arg{n}` and its locals with two underscores.
  - Each width (Vector512, Vector<T>, Vector128) is emitted; the constants fold the ones a row of 16 bytes cannot take,
    so a byte row runs one Vector128 iteration on AVX2 and AVX-512 alike.
  - The Vector128 copy is the Vector512 text with the type replaced, so a helper the text calls needs a Vector128
    overload, or the copy is dropped (`OfOneWidth`: Interleaved, Lanes, LookupLanes have none; the schedule line then
    omits "Vector128" and a narrow row runs cell by cell). LaneMath has them: with AVX, 4 lanes widen into one
    Vector256 of doubles (vcvtdq2pd / vcvttpd2dq for the quotient; AVX2 has no long-to-double conversion, so the
    path through longs would be emulated). The same holds for the wider forms: `Vector<int>`'s went through longs until
    a CI machine without AVX-512 showed the loop slower than its method. So every row that compares a vector loop with its
    method is measured with AVX-512 and under `DOTNET_EnableAVX512=0`; a loop above its method in either is a bug. A new helper Kernel emits gets its Vector128 form with it, checked in Tier1
    under `DOTNET_EnableAVX512=0` (`DOTNET_JitStdOutFile` appends: delete the file between runs).
  - A column the loop only writes is not loaded (`Kernel.Unloaded`: the JIT keeps a dead load, which may fault); every
    element loop does the same.
  - A target-typed `new(...)` is a conversion to its own type around the creation (`Keeps`), as a switch expression is.
  - Byte lanes: a sum of non-negative values that may pass 255 (Life's count of eight neighbors) is followed as its
    saturated lanes too (`Wide.Saturated`: a chain of AddSaturate, exact since every partial sum is non-negative), and a
    comparison with a constant below 255 reads those (`count == 3` is one `vpaddusb` chain and a `vpcmpeqb`). A sum or difference of two unsigned lanes against any
    other constant (`a + b <= 255`) is decided by its carry and its low bits (`Kernel.Carried`).
- **Not kernels** (measured or overlapping, D90): parent transforms stay scalar, and so do `Lookup<T>` reads in
  `SimdMode.Auto` (above, D131); a per-element parameter for buffers would say what an inner loop says.
- **Hand-written SIMD where the plain form vectorizes** is reported (`audit-analyzer`, written by hand where the
  generator writes it): `Vector128` / `Vector<T>` code in a batch or tile method whose plain form becomes the same loop.
- **Reductions** (D191): every operation is one row of `Kernel/ReduceOp.cs` (identity, step, fold, how code writes it,
  whether order shows, whether its chain takes two sets), and every place that reduces reads it: recognition
  (`ReduceOp.Read` / `Of` / `Combination`), attributes, `EECS065` / `EECS086`, the emitted loops and the lane kernel. Never
  match an operation anywhere else; a new one is a row there and an `ILaneFold` in Core's LaneKernel.Folds.cs, with its
  cases in ReduceOpTests (every lane type, every destination, holes, no AVX-512, no AVX) and ReduceOpBenchmark.
  A caller's `ref` may lie in a row the pass reads: `LaneKernel.Holds` tests it once per run and sends the run to
  `__InPlace`, the method through the `ref` itself, for the row form too (its copy in a local hid what the rows wrote).
  A loop that marks rows or emits records cannot go back to its rows, so it refuses a `ref` whose type its components hold.
  A `T` read through a `Lookup<T>` is looked for once per pass (`Lookup<T>.MayHold` / `Holds`, a field of the job): outside
  the address range of the world's columns it lies in none, inside it the tables are searched once the rows that ran one by
  one pay for that, so a pass of few rows in a world of many tables costs what it did.
  Memory with no address before the rows run (World, any Entity, a tile, a buffer's or an array's elements, what a looked-up
  `T` leads to) is `Symbols.Unlocated`: the method stays row by row without the copy. A new kind of parameter through
  which a row reads memory gets its case in `MayShareMemory` (testable once a run or a pass) or `Unlocated`, and one in ReduceAliasTests.
  Static memory is found in the body and its helpers (`Shared/BodyMemory.cs`, D192): a field and an array's elements are
  tested by address too, a class instance or collection is `Unlocated`; its cases are in StaticArrayTests. The same walk
  finds components read through an `Entity`, whether it is the row's, one a component holds or one an index found
  (`ReadsThrough`): by the types of the parameters alone, `f.Target.Get<Score>()` summed into a copy that missed the writes.
- **Per-chunk parameters**: `Reduce<T>` (lane partials combined in chunk order), `Emit<T>` (records of the passing
  rows compacted, in row order); a singleton or a value of the caller's (a number, a bool, a struct of them) taken by
  `ref` and written only as reductions (`Kernel.RunningTotals`, `Summed`: identity accumulators folded into it once per
  run, single thread); a `[MinBy]` / `[MaxBy]` kept row of a 4-byte key and one Entity / EntityId field, written
  `if (key < r.Value.Key) r.Value = new T { Key = key, Holder = e.Id };` (`Kernel.KeptReduction` / `KeptRowWrite`: the
  best key and its row per lane, a tie to the lower row, as the method's strict compare keeps the first); on the lane kernel a
  row is a running vector started at `LI.Create((int)i) + LI.Indices` and stepped by the lanes' count, the holder an
  `int` the job writes after the run, shapes 15 and 23; the lanes fold by `LaneKernel.KeptRow`'s tree of halves, never
  lane by lane at a variable index, which stores the vector to the stack once per lane). A
  loop-carried select chain (a kept row's key and row: compare and blend, one per vector) is halved with two sets of
  accumulators over the run's two halves, not over alternate vectors: the first half's set is the kept-so-far of the
  step's own selects with the second's as the candidate, so a tie keeps the lower row, and one fold follows. Alternate
  vectors needed a second fold of the lanes, which cost more than the chain saved on runs of 1,000 rows; the second half
  assigns the first half's locals (Roslyn gives the locals of disjoint scopes a slot each: a count per scope would be
  wrong), and a walk that two sets would still push past `InlinedLocals` keeps one set. Row order is
  part of every per-chunk result and of the marked rows: a pass hands its job the rows in table order (the masked walk
  hands a run of whole words to the job before the word after it, `MaskedRuns`), and a test of a vector form with a
  structural change or a record compares the order of the rows against its scalar twin, in tables with presence holes
  (StructuralLoopTests.AMaskedWordAfterARunKeepsTheRowOrder). `EntityRandom` draws of the row's entity
  (`random.X(entity.Id, stream, ...)` and the static form over a uniform seed and tick, the stream uniform) are lanes
  (Kernel/Kernel.Random.cs over Core's `RandomLanes`: the ids read as 8-byte lanes from the run's slots, the hash in
  64-bit lanes, narrowed to the method's lanes): `Bits` in 8-byte lanes, `Float` / `Chance` / `Range(float)` /
  `Range(int)` in 4-byte ones; an int `Range` whose bounds are not constants bails the lanes where max < min (the
  method throws there). The loop runs where vectors hold 256 bits or more (`Code.Draws`, `RandomLanes.IsAccelerated`):
  at 128 bits two lanes of emulated 64-bit multiplies were 1.25 times as slow as the scalar draw (EntityRandomBenchmark
  under `DOTNET_EnableAVX=0`), at 256 already faster. Proof: EntityRandomTests bit for bit against SimdMode.Off (holes,
  versions above 1, parallel chunks); a draw of another entity or a varying stream keeps its reason.
- **Conditions**: `if` / `else` chains, nested ifs, early `return` (a mask of rows still running), ternaries, `&&`,
  `||`, `!`, comparisons across fields of several components and singletons, `Math.Min` / `Max` / `Abs` / `Clamp`,
  the saturating and narrow-lane idioms. `++` / `--` used as a value (`if (--t.Ticks <= 0)`, a timer; `Kernel.Step`):
  written in the lanes that evaluate it (masked under `&&`, `||` and a branch of `?:`), the postfix value held first;
  inside a switch arm, `??` or `?.`, or after a read of the same place in the statement, it keeps a fixable reason
  (write the change in a statement of its own). A tag taken as a parameter (`in Boss`) is a filter with no lanes, a
  `ReadOnlyMaybe<Boss>` its presence; a method taking only tags stays scalar. `[StructLayout(LayoutKind.Sequential)]`
  without Pack or Size is C#'s own layout and keeps the loop (`Kernel.SequentialLayout`); Explicit, Pack or Size keep
  the inherent reason.
- **Which loop text a vector job gets: the lane kernel for flat jobs** (owner L33, docs/plans/designs/lane-kernel.md).
  A job whose loop is straight-line lane arithmetic over 4-byte float / int lanes of one-field components (or a flat
  loop over fields alike, or components of several fields deinterleaved), with constants and uniform scalars (a
  singleton's value) for its setup and no mask kept across statements, reduction, structural change, record, bail,
  gather, draw, prefetch, streamed column or wide component, is one `Walk` over Core's lane types (`ILane`, `Lane512/256/128<T>`) and Core's `LaneKernel`
  inlines it at 512, 256, then 128 bits: a whole run's walks into one `NoInlining` method per run, the job passed by
  value (walks inlined into the runner exhaust its inlining budget, a method per width costs a call per width on small
  tables), or, for a walk of at most 16 lane operations over at most 6 components, into the runner itself
  (`LaneKernel.RunInlined`, `SystemGenerator.InlinesWalk`: the runner takes three widths, and past
  that edge it reaches the JIT's 512 locals; a change to the step's text or to the runner rechecks the edge with the
  sweep of lane-kernel.md, "The call per run", and `tools/perf/inlining.sh`, which reports lane operations left as
  calls), a masked word's walks into the runner's walk over words (`MaskedRuns`, a root holding nothing else of the
  job: a call per word of at most 64 rows cost as much as its vectors; what it does per word besides the job is
  counted too, since a word of byte lanes is one 512-bit vector: it reads the passing rows through `RowWords`, set up
  once, never the filter's lists per word, and a vector with no passing row is a scalar test of the word, `AnyRow`,
  before any mask is built; the walk holds no value more across the job than it needs, as a scalar masked word's row
  loop inlined into it spills per row past the registers: a change to `MaskedRuns`' locals is checked on
  RigHolesGenerated's Tier1 row loop under `DOTNET_EnableAVX512=0`; lane-kernel.md, "Shape 18"; and nothing a word does
  once per word that a table could do once: a reduction's masked words (several accumulators or a Min / Max; one
  sum's fold costs what carrying it does) combine each word's lanes into the thread's object of the job's type with
  one operation and fold once per table or chunk, `IForEachMasked.FoldWords` called by `MaskedRuns` before the first
  word and after the last, a fused walk calling its members', since a fold per word of 64 rows cost as much as its
  vectors (Spread's float folds, shape 31); in the job's fields the 512 bytes every pass's `new` zeroed cost a small
  table 2-5 ns, in `[ThreadStatic]` statics of vector type (boxed) every word called the runtime's helper, and lanes
  carried through the loop chained a float Min / Max across the table; a kept row keeps its fold per word: a whole run
  between two words folds first and would win a tie); the exact test is `SystemGenerator.LaneStepOf`
  (src/EasyEcs.Generator/AGENTS.md, "The lane kernel's shape"). Every other shape keeps its loops per width. A shape
  joins the kernel only once it measures level or better at 0 B against its emitted loops (shapes joined so far:
  `++` / `--`, a parameter's value, integer reductions, selects under one comparison and Min / Max, float reductions,
  masks combined as select trees and a `Maybe<T>`'s presence, components of several fields used apart, lanes of 1, 2
  and 8 bytes and long lanes beside int ones (shape 8: a walk interface and runners per size, `LaneKernel.Run1` ...),
  8-byte fields used apart (shape 9), integer quotients and conversions between float and int lanes and a field of
  another type than its column (shape 10: a constant the JIT builds inside a vector operation, such as
  `ConvertToInt32`'s fixup table, stays a memory operand in a walk's loop where the emitted loop's CSE across its masked
  loop hoisted it, so the member takes it as an argument the walk broadcasts: check the walk's Tier1 loop for
  `{1to16}` operands; and run inlining.sh under `DOTNET_EnableAVX512=0` too, where the 256-bit walk is the one inlined:
  a fused group with a chase twin left `LF.Count` a call there, so its interleaved walk keeps its loops), negated
  masks (shape 11: the JIT forms an and-not only within one tree, never across a lane struct's `~` and `&`, so
  `m & ~n` is the member `AndNot(m, n)`, `~a & ~b & m` two of them; and a walk reached by reference loads its column
  refs again per vector after each store, since a store might write them: the runners walk each width on a local
  copy; read the walk's Tier1 loop for `mov rX, bword ptr [rdi+..]` inside it), whole values of 16 to 64 bytes
  as flat loops of their lanes (shape 12: a component of one field beside them is its row's value spread over the row's
  lanes, `LoadRows` with a `Spread(n)` constant; but a vector form wins only where it computes: a whole value only
  copied is already the method's vector moves (Snapshot 1.26x under SSE4.1), and a whole value written under a
  condition becomes a select that loads and stores every row where the method copies the passing rows, a branch the
  predictor learns when the rows repeat each tick (Respawn, Show 1.2-2.3x at 1,000 rows), so both stay scalar with
  their reason, except where a Vector512 holds several rows (32 bytes a row or less, shape 32: Respawn): AVX-512's
  masked store (`Interleaved.StoreSelected`) writes the passing rows' lanes and loads nothing, the only width that
  runs (`vpmaskmovd`, AVX2's, is microcoded on Zen 2 and 3), while a row a vector (Show) still loses to the method's
  learned branch at 1,000 rows: measure the method's branch before a select of wide rows; a Vector2 / 3 / 4's `==` /
  `!=` is the and of its fields' equalities / the or of their inequalities (shape 32: Sync, Same; whole runs at 512
  bits alone, where 16 rows a vector pay the deinterleave of both values: at 8 the method's one compare a row won,
  Sync 1.4x with AVX2; below AVX-512 a pass of its own runs the method's own job, whose runner beat the same rows
  through the masked one by 5-9 % at 1,000 rows; a record struct's compiler-written `==` is `Equals` of each field,
  NaN equal to NaN, at every width: FieldwiseEquality, RecordEqualityBenchmark), and a method whose
  every write is under its last `if` skips a vector of rows none passes before its stores (`Code.Skip`), by
  what the skip saves, since the pass rate is not in the code (shape 34: several lanes written a row, a test every
  vector, before the loads the mask does not read; one lane, and the lane kernel's step, a test and then blocks untested
  in whole runs, no test in masked words: a test every vector cost up to 3x there where rows pass at random; measure such
  a branch at several pass rates, PassRateBenchmark; where the rows can be read ahead cheaply, a branch-free sample of a
  block's first 64 rows picks the method, whose predicted branch wins on rows that all pass or rarely pass, or the
  vector loop, on rows that mix: shape 35, the row test's blocks, at 4 of the rarer kind for one written lane and 16
  for several; keep the method's block loop the twin's to the byte, at its method's start: one more instruction a row cost
  10 %, and the same loop 25 bytes further on up to 2x where the predictor learns the rows' branches); a component of one field beside 2 or 4 fields of its type is spread like beside a whole value (shape 32:
  Turn's whole runs one permute a vector where the interleaved walk took two Load4 and a Store4)); left: a
  comparison at two leaves of a tree, reductions and flat loops of lanes other than 4 bytes, a not no and and no
  select takes over them (a select under nots alone swaps its arms over the mask without them, shape 13: `~a & ~b ? x
  : y` is `(a | b) ? y : x`; read a rewrite of the text past the kernel's `\u0001` call marks and the commas of type
  argument lists, which a split by arguments cuts; a select against a zero arm is an and or an and-not of its mask in
  the vectors' form, shape 14: the JIT folds a select of a zero only where it sees the constant, never a uniform read
  from the walk's struct nor `LF.Select`'s explicit blend, and the trees' form keeps its fused members with the zero a
  constant, since `x & mask` over a 512-bit comparison makes the mask register a vector first, `vpmovm2d`; an arm
  of `-0f` keeps its select; a narrow literal hoisted as a uniform is a constant of the walk in every spelling, shape
  16: `unchecked((byte)(0))` and a constant's `(byte)0` read through one `Peeled`, written `(byte)0` as the narrow
  zero is, so one value is one constant and the step's lane operations count it once, `LaneOperations`), a 4-byte masked word whose kept value is a cast, masks combined over
  interleaved fields, a masked word's reduction: lane-kernel.md,
  "feat-lane-shapes"); a component of several fields runs on the widths Interleaved has a form for
  (`LaneKernel.RunInterleaved*`: 512, 256 with AVX2, 128 on ARM64 alone; x64 has no 128-bit deinterleave), and any
  constant a lane member would read inside the loop (Interleaved's permute index vectors) is an argument the walk
  declares before its loop (`LaneShuffle`, `ILane.Shuffle`): read in the member, the walk's loop loaded each from memory
  every vector where the emitted loop holds them in registers (lane-kernel.md, "Shape 7"); the methods of a system's
  fused group are inlined into one runner, so their inlined walks share one `InlinedWalkOperations` (`WithSharedWalks`),
  and two systems' fused walk (pairs found after the jobs are written) inlines two jobs' walks too: check
  `tools/perf/inlining.sh` over a class with such pairs (OrderingBenchmark) whenever a walk grows (shape 7 calls the
  256-bit width of an interleaved walk where 512 runs, `WalkInterleaved256`, to fit);
  a loop bound by one port (Interleaved's permutes on port 5) loses to a form adding uops there (the select trees'
  blends: MoveBodies 1.18x by llvm-mca), so check the port of a shape's extra instructions; a walk's struct that takes a
  local by reference (a reduction's `Reduce<T>`) exposes it for the whole method even where no width runs, so the
  method's rows update it in memory: build the walk behind the intrinsics of the widths it runs written in place
  (`Vector512.IsHardwareAccelerated || ...`, constants the importer folds so the branch is never imported; behind a
  property the call is inlined only after import and the local stays exposed; Bounds 1.1-1.5x under
  `DOTNET_EnableAVX2=0` before); a float sum's walk keeps the emitted
  loops' order bit for bit: their pairing (`PairedText`), their widths (`LaneKernel.RunVectorT`: 512 bits, then
  `Vector<T>`'s alone, never a 128-bit width after 256) and their fold (lane-kernel.md, "Shape 5"); a Core change
  that adds a parameter to a runner every flat job inlines (`Ends`) moves their prologues and loop alignment, so a
  new width set is a method of its own (`VectorTEnds`); a value the loop does not change, a constant
  included, is declared before the walk's loop, never left for the JIT to hoist (RyuJIT declines to hoist a cheap tree
  such as a broadcast once its count of the loop's vector locals reaches the registers it assumes, and a lane struct's
  inlined temporaries count; a constant written in place stays in a register only where its CSE takes it, and where
  it does not each vector reloads it from memory: Haul's walk under SSE4.1, a fourth load per vector; lane-kernel.md,
  package F); an operation the JIT must fuse with a select (a masked add, a mask register) is
  one lane member holding the whole expression (`SelectEqual`, `AddWhereEqual`): a lane member's argument that is not a
  local or a constant reaches it as the inliner's temporary, and `ConditionalSelect(m, a + b, a)` over temporaries is a
  blend, not `vpaddd {k}` (Tally, package F); a mask local of one comparison is written into each of its uses as the
  fused member, never kept as a lane local (it would be a vector, `vpmovm2d` and a `vpternlogd` blend; shape 4); a
  float Min / Max against a constant is `MinConstant` / `MaxConstant` over the constant's broadcast declared before
  the loop (x86's `minps` with the constant first): written in the call the constant stays a load in the loop, and a
  broadcast local reaches `Vector512.Min` as a lane struct's field, the IEEE sequence (`vrangeps` and two
  `vfixupimmps`; lane-kernel.md, "Shape 4"); masks combined with `& | ~` are at 512 bits a tree of selects under one
  comparison each (`SelectTrees`), never a mask combined through lane structs (a vector: `vpmovm2d` per comparison,
  `vpord`, `vpternlogd`), and at the other widths the masks as vectors (no mask registers there: a select is up to
  three instructions, Grade's tree 1.3x under `DOTNET_EnableAVX2=0`), the two forms two methods of the walk (`ILaneForms4`)
  chosen by a `typeof` the JIT folds at import (`LaneKernel.Forms`; both in one body cost the runner's inlining budget); only where no comparison
  stands at two leaves (each leaf is a blend, so a mask shared by two conditions costs blends the emitted loop's one
  combined mask does not: Gate 1.2x; lane-kernel.md, "Shape 6"); a
  `Maybe<T>`'s presence is the mask computed inside the member (`SelectPassing`, `AddWherePassing`); a new lane operation goes into `ILane` and `StepText` together, and
  LaneKernelTests runs bit for bit under every width setting (default, `DOTNET_PreferredVectorBitWidth=256`,
  `DOTNET_EnableAVX=0`, `DOTNET_EnableHWIntrinsic=0`).

## Side effects keep a method scalar (or need care)

A vector loop evaluates every lane of both sides of a branch, so it is correct only when evaluating a masked-off lane
changes nothing and cannot fail:

- **Short-circuit guards**: `b != 0 && a / b > k` must not divide by zero in a masked-off lane: a safe divisor under
  the mask, or scalar. Integer division, checked arithmetic, array indexing and casts that throw are the usual cases.
- **Calls**: a call to user code with source in the compilation is inlined before translation (`Kernel.Inlining.cs`:
  static, extension and C# 14 extension members, struct instance members including ones writing `this`, local
  functions, up to 8 deep; ref/out bound to the caller's variables). A known pure runtime call (math) is translated.
  What stays a call keeps the method scalar, with its reason from `ReasonForCall` (shared by the generator and the
  analyzer): virtual, interface or delegate targets, another assembly, recursion, deeper than 8, a body refused on
  syntax before any binding (a loop, lambda, try/throw, `goto case`, `fixed`/unsafe, stackalloc, ...; switches are inlined), a writing helper
  inside a larger expression (fixable: "call it in a statement of its own"), and a body naming a private, protected
  or file-local member no accessor reaches (a private instance field of a struct and a `static readonly` one go through an
  `[UnsafeAccessor]`, D193): the inlined body moves into the generated job, which cannot reach it (fixable: "make it
  internal", EECS096's wording). A `static readonly` field a helper reads becomes a setup uniform, read once per run
  (never per vector: the Native AOT class-init rule). Lambda passes do not inline.
  **Another assembly** built with EasyEcs is read from what its generator recorded (`Recorder.cs` writes
  `[assembly: ConstructorFields]` / `[assembly: InlineBody]`, `Recorded.cs` reads them per referenced assembly): a
  recorded body is bound in a speculative model of the caller and inlined like a source helper. Its hidden fields are
  lanes (a field of the row's component) or `[UnsafeAccessor]` externs on the job (a static readonly field, read
  once per run; a field of another struct value); its hidden static helpers are recorded as local functions, not
  accessors, so the loop sees their bodies. Only members taking and returning values are recorded; a mutable hidden
  static stays scalar; an assembly without records keeps "declared in another assembly". When the inliner gains a
  form (as 8j added switches), check that the recorder records it too (`ForeignBodyTests`).
- **Shared state**: writes to statics, captured fields or another entity; the order of anything observable (records,
  logs) beyond what `Emit<T>` keeps.
- **A method reading its own write**: a structural write deferred to the end of the pass is correct only when the
  method cannot observe it (it does not read the tag it sets, the filter does not depend on it in this pass).
- **Floating point**: no reassociation or contraction unless fast math is on (`SimdMode`); results bit-identical to
  the scalar method otherwise, and at 1 and 4 threads.
- **Math rewrites (strength reduction) are proven bit for bit, not by algebra**: a rewrite of a call or operator into
  cheaper vector operations is exact only if it matches the scalar result for every input, checked exhaustively over
  all 2^32 floats (and sampled doubles) against the runtime the user runs. The C runtime's `pow` is not correctly
  rounded, so `MathF.Pow(x, 2)` differs from `x * x` by 1 ulp on about 1.5M floats (likewise `Pow(x, 0.5)` against
  `Sqrt`, `Pow(x, -1)` against `1 / x`; `Pow(x, 0)` is NaN for signaling NaNs): Pow rewrites belong to fast math only.
  `Pow(x, 1)` / `Pow(x, 0)` send NaN lanes to the method (the C runtime's `pow` of NaN differs between platforms).
  Exact by default: `Pow(x, 1)`; a float division by a power-of-two constant as a multiply by its reciprocal; integer
  division and `%` (by a power of two: shifts, any lane size; by another constant: times the double after its
  reciprocal, `LaneMath.QuotientBy`; by any divisor: through `double` on 32-bit lanes, `LaneMath.Quotient`, both exact; 64-bit lanes stay scalar; the lanes that
  would throw, 0 or MinValue / -1, are sent to the method as `Clamp` does); integer `Abs` / `CopySign` / `Math.Sign`
  with the throwing lanes guarded the same way. Fast math only: `Pow` by a small integer or 0.5, division by any other
  constant, `Log10`, `Tan`, `Sinh` / `Cosh` / `Tanh` through .NET's vector `Exp` / `Log` / `Sin` / `Cos` in double
  precision (`LaneMath`; `Log2(x) * c` was 3.4 ulps off, `Pow(x, -2)` is `(1 / x)^2`: `1 / (x * x)` broke the bound
  where `x * x` is subnormal). The exhaustive sweeps (`LaneMathTests`, category `Exhaustive`) take about 8 minutes in
  Release on 4 cores and far longer in Debug: run them with `-c Release` after any change to a lowering (D127). Never:
  functions .NET has no vector form for, written as our own polynomials (`Atan2`, `Cbrt`, general `Pow`). Instead
  they, and the approximate ones without FloatMode.Fast, run once per lane inside the loop (`LaneMath.PerLane`,
  Kernel/Kernel.PerLane.cs: the scalar function's bits) when the body does at least `Kernel.PerLaneWork` vector
  operations per call (the gate; `SimdMode.Require` opens it; KernelBenchmark's Aim / Bearing / Sway pairs set the
  number); a lighter body stays as written and its reason names the functions and the fix. Uniform arguments already
  need none of this: the scalar call runs once per pass.
- **Tables at a lane index**: a uniform `[InlineArray]` of at most 16 elements of 4-byte lanes read at an int of the
  row (`waypoints.Points[goal.Waypoint]`, Kernel/Kernel.Tables.cs): a column per field loaded once per run
  (`TableLanes.Load`, a setup line; at the head of a loop that starts again after the method's rows, so a pass inlines it
  once per width: with two columns written twice the loop's own loads and picks stayed calls, 1.5 times row by row at 10
  rows, StaticArrayBenchmark's PickPoint), one permute per vector of the column per read (`TableLanes.Pick`: VPERMD over 16
  or 8 values, `Vector128.Shuffle` per vector of 4: PSHUFB / TBL), the lanes whose index is outside the table sent
  to the method (it throws). Proof: InlineArrayTests bit for bit and the throwing index, KernelBenchmark SteerTable,
  BattleServer's Steer. More than 16 elements, 8-byte lanes or an element of mixed sizes keep the reason.
- **Deconstructions** (D193, Kernel/Kernel.Deconstruction.cs): the value is a `Subject`, as a pattern's is, so a new form of
  value is added there once and both read it. New locals are declared before any target is written; a part of another type
  than its target is refused with the fix. DeconstructionTests: a tuple, a record, a type's own `Deconstruct`, nested, a swap,
  narrow lanes, holes.
- **Elements at an unrolled loop's counter** are broadcast where they are used (`ReadsSteps`), whatever holds them; a step's
  locals take the first step's names (`Reuse`), except those a later step reads (`Carried`: an int of a narrow kernel).
- **Arrays of `static readonly` fields** (D192, Kernel/Kernel.Arrays.cs): the reference is fixed, the elements are not, so an
  element is read once per run at most and again after the method ran rows (`Kernel.Reread`). An element at a constant is a
  setup broadcast; at an unrolled loop's counter it is broadcast where it is used (one setup local per element and step passes
  the 32 locals); at an int of the row the array is a table. No index is checked in the loop: `Code.Arrays` tests each array
  once per run, and a failing run is the method's (`__InPlace`), which throws where the row would. A job that cannot run its
  rows one by one (it marks or emits, a cell, a pair, an element loop) refuses them. A field of a type with a static
  constructor must be read by every row, or the loop would run the constructor early. Private fields go through an
  `UnsafeAccessor`, the method's own type's and a helper's alike. New ways to read static memory get a case in
  StaticArrayTests: null, short, out of range, changed by a cold branch, the caller's `ref` in it.

## Reasons users can fix

`Kernel.Vectorize` returns the loop or one reason; the analyzer reports that reason (EECS055 / EECS056), so a method
left scalar is exactly a method reported. Switches and patterns are lane masks (`Kernel.Switches.cs`): a
switch expression selects from its last arm up, each arm's mask (pattern and `when` guard and the lanes no earlier arm
took) held once, unmatched lanes sent to the method so `SwitchExpressionException` still throws; a switch statement runs
each section as masked writes, `default` taking the rest wherever it stands; property, positional, type and `var`
patterns over value types become field compares or a constant. Each form left scalar has its own reason: list patterns,
values no lane holds (strings, classes, narrow numbers), declarations of non-lane types, `goto case`, a `break` before a
section's end, loops in sections; over a struct call the inliner refuses, the reason suggests a `[ForEach]` method that
stores the call's result in a component field of 4 or 8 bytes first. Check: a target-typed expression (`byte b = v
switch {...}`) can carry a conversion to its own type that Roslyn does not mark identity; `Keeps` treats it as one. Every stage reading the
body catches its exceptions (`audit-generator` "Done means"). EasyEcs's own scalar APIs get a reason saying what they are (a key probe
has no vector form), never "defined in another assembly"; an inlined helper keeps its value's type where the caller
gives none (`var x = Helper()` over a target-typed `new(...)` / `default`), or the local prints as `??`. Each reason
is classified once, in Kernel, as:

- **fixable** (EECS055 Warning, the fix in the message): the reason names the exact statement or sub-expression that
  blocks the loop and what to write instead. Typical: a condition with a call or a lookup ("split it into its own
  `[ForEach]` method: a vector pass sets a tag, a second pass over the tagged rows does the scalar part"), too many
  branches for one loop (split by tag or by group), a per-row lookup (`Lookup<T>` hoisted or a component copied in), a
  component of too many fields (split the component), a bool among other fields that the method uses alone (move it
  into a component of its own: a byte column the loop reads as a mask; two bools used together stay a bool among
  fields), a mixed type the loop cannot widen. A split advice is fixable only when no later parameter keeps the method
  scalar: Kernel's parameter loop holds it until the parameters are read, and an inherent reason of a later one (a
  parallel Maybe<T>, the World) wins;
- **inherent** (not reported, or Info): the algorithm needs scalar work (a call into user code whose result decides
  the row; an element loop leaving early, or writing the method's variables other than as sums, Mins or Maxes).

The owner's rule: plain code that a small rewrite would turn into a vector loop must warn. When in doubt, a reason
is fixable; a reason stays inherent only when no rewrite of the method keeps its meaning and vectorizes. A fixable
reason whose rewrite is mechanical gets a code fix (`audit-analyzer`). Hand-written SIMD the plain form would
generate warns too (EECS103: batch loops, loops over spans inside a method, and Tile stencils, `audit-analyzer`).

Reason strings are stable and specific; tests pin them. Rank the reasons by how often they appear over `samples/`,
`BattleServer.cs`, `WorldSimulation.cs`, templates and the docs examples: the most frequent fixable reason is the next
form to support.

## Proof for each new form

- A test that the vector loop equals the scalar method on random data, edges included (no row passes, every row
  passes, an empty table, a structural change by another system in the same tick); bit-identical at 1 and 4 threads.
- The 0 B allocation test; a `KernelBenchmark` case against the scalar method and the hand-written fast form (bulk
  call, hand-written SIMD) at several pass rates (1 %, 10 %, 50 %) and sizes (10k, 100k).
- Tier1 asm (`tools/perf/jitdisasm.sh`): no call in the loop body, no unexpected range check.
- A change to `Kernel` leaves the code generated for `WorldSimulation.cs` and `BattleServer.cs` identical, or ships
  with their BenchmarkDotNet numbers.
- The docs show `You write` / `The generator writes` from real output wherever the form appears (`audit-docs`).

## Read the loop the JIT wrote, not only the text the generator wrote

Every loop is also checked against `audit-generator`, "Tuned for the machine" (chains, branches, caches, front end):
run `llvm-mca -mcpu=icelake-server` (and `znver4`) on the Tier1 loop body to see whether it is bound by a dependency
chain, by ports or by memory before choosing a change (`tools/perf/loopbound.sh <class>` does it for every loop of a
benchmark class). First place the pass on the roofline (`audit-perf`, "Roofline"): a loop whose bytes per row already
run at the L2's or memory's bandwidth (KernelBenchmark's Integrate and Count at 100k rows) gains nothing from fewer
uops, only from fewer bytes. A uop the model saves is not a win until BenchmarkDotNet shows one on the worlds: the masked skip
tested on the word's bits modelled 8-20 % faster per vector and was 9-10 % slower on BattleServer, a branch the
model counts as free in front of every vector while real words rarely skip. Ablate one change at a time against the
same head.

Read the Tier1 listing of a runner whose first calls ran another path (a table with no holes yet runs the flat loop):
a static readonly table read before its class is initialized costs a class-initialization helper call per use for
the life of the process (`Interleaved.InitializeTables` initializes the loops' tables when the module loads; a new
table class goes there).

Every round reads the Tier1 code of the samples' loops (`tools/perf/jitdisasm.sh samples/MultiWorld 'EasyEcs.World:Masked'`)
next to the generated text, and asks per loop: how many instructions per vector, which of them move data instead of
computing. Lessons so far (MultiWorld, .NET 10, AVX-512):

- **Fewer instructions is a hypothesis, the M4 is the proof**: replacing the `fixed` blocks of the NEON
  `Interleaved.LoadN` / `StoreN` with `Unsafe.AsPointer` over pinned columns, and the `static readonly` index tables
  with vectors of literals, removed 32-58 instructions and 18-33 stack accesses per job in the Tier1 ARM64 code
  under qemu, and made every multi-field `KernelBenchmark` loop 25-58% slower on an Apple M4 (Move2 142 -> 179 ns,
  Glide 166 -> 263 ns at 1,000 entities); both were reverted. A change to a NEON path or to how a loop reaches its
  constants ships only after a BenchmarkDotNet A/B on real ARM64 hardware (the owner's M4: before and after
  worktrees, `KernelBenchmark` `*Generated` filters); qemu proves correctness, never speed. The Native AOT cost of a
  `static readonly` vector read in a loop (a class-initialization check per iteration) is real: Native AOT compiles
  every loop before any class is initialized, so `InitializeTables` cannot help there. The ILC preinitializes a
  static readonly vector of literals (the generated `__x` permutes were read through a held static base, no check) but
  not one built by code (`Tables32` / `Tables64` from `Tables.LoadN`, `Masks` from a loop): those cost two helper
  checks and a dozen zmm spills per vector of Move2's masked loop. The x64 forms (AVX2 `Permute3*`, the 512-bit
  tables, the 128/256/512-bit lane masks, the generated `__x`) are vectors of literals in place (feat-later-memory,
  feat-aot-tables); ARM64's forms (`Masks.Narrow`, the `__y` TBL tables, NEON LD/ST under `fixed`) keep their
  statics until the owner's M4 measures a change. Read an AOT loop with
  `<IlcArg Include="--codegenopt:JitDisasm=*Masked*" />` in a scratch harness project and `dotnet publish -v:n` (the
  listing lands in the build log; `JitStdOutFile` keeps only the last method ILC compiled):
  `CORINFO_HELP_READYTORUN_NONGCSTATIC_BASE` in a block a back edge returns to is the check (the helper itself sits
  in a cold block at the method's end; follow the jump into it). Read it at three instruction sets: `native`
  (AVX-512 here), `x86-64-v3`, and no `IlcInstructionSet` at all: ILC's default x64 baseline has no AVX, so
  `Vector<T>` is 16 bytes there and the loops run their 128-bit form, which is where `Masks.Narrow` still cost a
  check per vector after the 256/512-bit forms were literals (Step's masked loop 85 instructions and 9 stack
  accesses with it, 74 and 1 without). Under the JIT the same static costs nothing: Tier1 folds an initialized
  static readonly vector into a constant, so JIT listings of both forms are identical. A static the loop reads
  once per run (`__layoutN`, `Maybe<T>`'s zero rows) is fine.

- **Copies in the text are free, shuffles are not**: `var __c = __s;` and `__t` temporaries for a whole-value
  assignment vanish (the JIT copy-propagates them) once the method is compiled, but each one is an IL local, and
  locals decide whether the method is inlined at all (32 at most, below). That is why removing the loads' copies
  changed Move3's runner (D126): its masked `Execute` fell from 36 to 24 locals and was inlined instead of called
  per word, so a text cleanup ships only with Tier1 listings and the runtime's inlining events compared. The rules for the text, and which change needs which proof, are
  `audit-generator`'s ("The generated text"). Compare
  listings with `DOTNET_TieredPGO=0`: with PGO on, Tier1 follows the profile the run collected. What costs is
  deinterleaving: `Move` (`position += velocity`, two floats each) spends 6 `vpermt2ps` and 4 permutation-table loads
  per 16 rows on 2 adds. A pass whose every write field k depends only on field k of inputs with the same layout
  (element-wise: `+=`, `*= scalar`, `Lerp`) runs over the flattened floats with no deinterleave; deinterleave only
  when fields mix (`x * x + y * y`).
- **Permutation tables are loaded per permute, and that is right** (D126): every `vpermt2ps` / `vpermi2ps` overwrites
  one operand, so a table kept in a register is copied before each permute anyway; the `[rip+const]` load costs the
  same. Hoisting tables into arguments changes nothing per vector.
- **A mask the rows already have is the start of the active mask** (D126, done): the masked form starts its condition
  chain from `pass`, one `ConditionalSelect` per write, no trailing selects per column and accumulator.
- **Element-wise passes take flat lanes** (D126, done), whole vectors only: splitting a masked word's flat lanes
  into per-field masks lost to the deinterleaving loop, so masked words leave the flat loop. A whole value (5 to 16
  lanes a row, `Code.FlatOnly`) has no deinterleaving loop: its masked words take the flat loop's masked form where a
  row is a power of two of lanes (shape 30, `SystemGenerator.MaskedFlat`): a vector of one row or a part of one skips
  on the row's bit and stores as computed, a vector of several rows (Vector512, 8 int lanes a row) skips on their bits
  and keeps each store under `Interleaved.RowLanes32In512` written in the select (a mask local is a vector:
  `vpmovm2d` and `vptestmd`; in the select, Recompute's `vpminsd {k1}`). A test of masked words makes its holes by
  `Remove<T>()` (presence bits in place): `Disable<T>()` moves the row to the table of its `Disabled<T>` tag, where no
  row passes, so a disabled hole never reaches a word of passing and failing rows (shape 30: WholeValueTests passed
  a throwing masked loop that way; its holes and LaneKernelTests' are removals since).
- **The job must stay inlined into the runner**: `World.Masked` / the run loop inline the job's `Execute`; text that
  grows the body past the JIT's inlining budget turns it into a call per run (per 64-row word in a masked table) and
  costs far more than it saves. A masked AVX-512 tail for the last rows (D126) won 0.5-0.66x on a world of 1,000 tiny
  tables for a one-float body and lost up to 3.7x on `CycleHoles` for this reason: check the Tier1 listing of the
  runner (`tools/perf/jitdisasm.sh`, `EasyEcs.World:Masked`) for `call ...Execute` after any change that adds text to the
  body. The answer is in the generator, not in less code (the owner's rule): it shapes what it writes so the hot
  loop stays inlined (cold parts in `NoInlining` helpers called once per run, each width in its own method, or a
  generated entry that runs the word loop itself), and a test pins `call ...Execute`-free runners. The plan and its
  measurements: `docs/plans/designs/inner-loops.md`, WP0b.
- **The JIT never inlines a method that declares more than 32 IL locals**, `AggressiveInlining` or not (RyuJIT's
  `MAX_INL_LCLS`, observation `CALLEE_TOO_MANY_LOCALS`, reported "too many locals"; the callee is then marked
  noinline for every later call site, "noinline per IL/cached result"). It is exact on every job measured: 32 locals
  inline, 33 do not (Move3's masked `Execute`: 36 with the loads' copies, 24 without). So every generated method a
  runner must inline (`Execute` of each form, a per-width method of WP0b) keeps **at most 32 IL locals**; count them in
  the IL, not in the C# (`ilspycmd --ilcode`, `.locals` of the method): Roslyn folds a copy only when the copied-to
  local is never written again, and every `out` argument, `var`, pattern and compiler temporary is one. The generator
  counts the locals it declares per method and splits (WP0b) before 32; a test pins the count for each form's corpus.
  Count declarations, not live ranges: release Roslyn gives every declared local its own slot, even in disjoint
  scopes; a `default` struct argument adds a temp and so does every `out _`. Check a change with `tools/perf/inlining.sh`
  (it lists every generated job a runner does not inline).
  "too many locals" on a job within 32 is the other limit: the root has reached the 512 JIT locals (arguments, returns and
  temporaries of every inlinee included), and each call site of the job in the runner takes its whole share again. Look
  first for a second call site (D194), then for a helper with fewer temporaries; a `NoInlining` helper called in the loop
  spills its vectors (`PrefetchAhead`: 1.15-1.19 of the time).
- **The JIT does not hoist a constant out of a block that a `continue` skips**: in masked and gather loops keep the
  broadcast in a setup local; a literal in place pays only in loops over whole vectors (D135).
  Read why an inline failed from the runtime's own events, not by guessing: an in-process `EventListener` on
  `Microsoft-Windows-DotNETRuntime` with the JitTracing keyword (0x1000) gets `MethodJitInliningSucceeded` /
  `MethodJitInliningFailed` with the reason (`DOTNET_JitPrintInlinedMethods` needs a checked runtime).
- **The four copies of the body are text, not code**: two widths × masked/unmasked; the width the hardware lacks is
  removed at JIT time (`IsHardwareAccelerated` is a constant). They cost generator output and build time, and IL the
  inliner may count before it removes the dead width (the lesson above): measure any copy added.
  One body for both widths needs a generic vector abstraction: `ISimdVector<TSelf, T>` is internal in .NET 10, so it
  would be our own static-abstract wrapper, adopted only if BenchmarkDotNet and the Tier1 code show no loss.

- **No vector lives over a call, not even one a loop rarely makes** (D196). No vector register is callee-saved on x64
  SysV (Windows keeps the low 128 bits of xmm6-15), so the JIT writes a value needed after the call to the frame where it is
  computed and reads it back every vector, call or no call. Once the frame puts it across a cache line, the reload waits for
  its store: whole processes 1.3-3.4x slower, the frame's place drawn at start (two groups of BenchmarkDotNet
  launches, `audit-perf`). So a rare call (a list that grows, a mark) comes after the stores, takes the scalars it needs
  before it, and totals of integers are folded and started again beside it: `SystemGenerator.Loops.cs` `CallsLast`. A Core
  helper a loop inlines returns whether it did the work (`Emit.AddLanes`) and leaves the cold call to the loop. Check a new
  form's listing for `vmovups [rbp-..], zmm` in its loop.

- **A `fixed` in a loop's helper is two frame stores a call** (D197): a pinned local lives in the frame. The table's columns
  and the tail's array never move, so `Interleaved.Load/Store2-4` take them as they are; only spans and tile cells go
  through `LoadMoving` / `StoreMoving`. A new caller of a load that takes an address states why its memory cannot move.
- **A statement of one field stays in the interleaved lanes** (D197): its constant is a vector that is neutral at the other
  fields' places, its condition a mask of its places (`Kernel.Flat`, `FlatCode.Partial`). It pays only while the work done
  on lanes of other fields is less than the shuffles saved (`Work`): a form it did not help on AVX-512 or AVX2 is refused by
  the gate, not kept for the other machine.
- **Under a mask that is a vector, a step of 1 is one operation** (D197): `x + m`, `x - m`, `AndNot(x, m)`. With mask registers
  (AVX-512) the masked select is as short, and the step's `one` is an argument made before the loop: written as `One`
  inside, it was remade for every vector.
- **Read the listing for frame stores and constants**: `FRAME=1 tools/perf/loopbound.sh <class>`. A frame store in a hot loop
  is a finding; a constant is one unless the iteration starts a value anew (a search's best).

- **What runs once per vector loop counts on short loops**: a cell pass runs one loop per row (16 bytes of a voxel
  chunk), so the setup and the fold after it run per row. A Reduce<T> folded through `T.Combine` once per lane was
  16 calls per row with every accumulator spilled around each (the voxel water's cell pass 3.3x its rows' work); each
  field folds on its own now (`Kernel` fold: sums by `Vector.Sum`, Min / Max lane by lane, exact since Combine is
  proven field by field). Read a new form's listing for calls between its loops, not only inside them. Even folded
  field by field, starting and folding the accumulators per row cost more than the row (18 vectors, 14 horizontal sums
  and four Min / Max loops around one Vector128): a cell pass with a result starts them before the walk and folds once
  after it (`SystemGenerator.Elements.cs` `Hoisted`, per width; exact for integer sums, Min and Max; not with a bail
  or paired chains), the water's pass 2.71-3.07 -> 1.62-1.77 ms. A count of rows (`+= 1` under a condition) into a
  field of another size than the lanes is a scalar plus the mask's popcount (`Kernel.Counts`), whatever that size: an
  int total over bool rows has no lanes to add in (`InLanes`), so any other write of it stays scalar, and a field the
  method leaves alone costs nothing. A maximum kept by a comparison (`if (x > r.Value.F) r.Value.F = x`) is the
  `Math.Max` for integers (`GuardedExtremum`); a float's stays scalar, since the two differ for a NaN and for 0 and -0.
  EECS086 reads both as a maximum, so what it advises must keep the loop: `FixesTheDiagnostic` fails otherwise.
- **A halo read in place pays for cross stencils, not box ones** (inner-loops.md WP5): a shift in registers per
  shifted stream (PALIGNR / VPALIGNR / VALIGND, port 5) plus edge loads per row beats copying a cross stencil's band
  rows, but a box stencil shifts on 2r + 1 rows with corner loads each, and a halo of one copies cheaply (Blur9
  1.11-1.22x): `SystemGenerator.Cells.cs` reads in place only when every offset has Dx == 0 or Dz == 0.
- **A written column's load stays in the loop even when its value is dead**: the JIT keeps a byref load that may
  fault, so it still reads the line. A form that must not touch the line (streaming stores) drops the load itself
  (`default(V<T>)` in place of the column's load).

- **No call may sit where lane vectors are live.** SysV keeps no vector register across a call, so the JIT stores every
  live vector where it is defined, on every iteration, also when the call never runs. A cold path of a vector loop is one
  call, the last thing done with the lanes (`Emit<T>.AddLast`), and what only passing rows need (the ids' lanes) is
  computed behind the test for a passing row.
- **A short repeated pass lets the branch predictor learn the data**: at 20,000 rows the row loop's speed at 5-25 % pass
  is bimodal between processes. Compare a branch against lanes at 100,000 rows, with random data and with the
  benchmark's own, and say which.

Each lesson becomes a form with its proof (above) or an entry in `docs/owner-review.md` with the measurement.
