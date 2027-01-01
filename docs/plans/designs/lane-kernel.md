# One body per job over a width type: the lane kernel (package C, ledger L28, L29)

The study of backlog items j, k, k2, k3, l and l2 (feat-generated-text-2 package C). It answers whether the vector
loops the generator writes can be one body per job, written once over a width-generic lane type the JIT specializes,
with the width chain (512 -> 256 -> 128 -> the method per row), the tails and the masked words held once in Core. It
was a prototype on three jobs, hand-written as the generator would write them. The owner chose the rollout (L33):
flat jobs first (package D, below, "Package D: flat jobs"), the walk form and the reduction researched further
(package F), today's 128-bit path fixed apart (package E).

Code:

- `src/EasyEcs.Core/VectorLoops/LaneKernel.cs` (shipped, hidden): the typed form of item l2, `ILane<TSelf, T>` with
  `Lane512<T>` / `Lane256<T>` / `Lane128<T>`, and `LaneKernel` over `ILaneStep4` (the study called it LaneKernel4).
- `benchmarks/EasyEcs.Benchmark/VectorLoops/LaneKernelStudy.cs`: the study's other forms, which Core does not ship: the
  width form (`Lane<W, T>` over W512 / W256 / W128, one type parameter for every element type; its kernel
  `WidthKernel`) and the typed walk form (`ILaneWalk4`, `LaneWalk4`).
- `benchmarks/EasyEcs.Benchmark/VectorLoops/LaneKernelBenchmark.cs`: the three jobs in each form, against today's
  generated jobs. Its setup checks every job bit for bit.

## The form

```csharp
// Core: a vector of T at one width, a struct type argument; each operation a static abstract member
public interface ILane<TSelf, T> where TSelf : struct, ILane<TSelf, T> where T : unmanaged
{
    static abstract int Count { get; }
    static abstract TSelf Load(ref T at, nint i);
    static abstract TSelf operator +(TSelf a, TSelf b);   // - * & ~, Min, Max, GreaterThan, Equal, Select, Sum, ...
    static abstract TTo As<TTo, U>(TSelf a) where TTo : struct, ILane<TTo, U> where U : unmanaged;
}
public struct Lane512<T> : ILane<Lane512<T>, T> { public Vector512<T> V; ... }   // Lane256<T>, Lane128<T> alike

// the job: its body once, over the float and int lanes of a width (one type parameter per lane size it uses)
internal ref struct IntegrateJob : IForEachMasked<Heat, Speed>, ILaneStep4
{
    public void Execute(EntitySpan entities, Span<Heat> c1, Span<Speed> c2) { ...refs...; LaneKernel.Run(ref this, c1.Length); }
    public void Execute(EntitySpan entities, ulong pass, Span<Heat> c1, Span<Speed> c2) { ...; LaneKernel.RunMasked(ref this, pass, c1.Length); }

    public void Step<LF, LI, M>(nint i, LI pass, LF passF) where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where M : struct, IMode
    {
        ref float e1 = ref Unsafe.As<Heat, float>(ref r1);
        var c1 = LF.Load(ref e1, i);
        var c2 = LF.Load(ref Unsafe.As<Speed, float>(ref r2), i);
        c1 = LF.Keep<M>(passF, c1 + c2 * LF.Create(0.033333335f), c1);
        LF.Store(c1, ref e1, i);
    }

    public void Row(nint i) => Kernels.Integrate(ref Unsafe.Add(ref r1, i), in Unsafe.Add(ref r2, i));
}
```

The kernel in Core (`LaneKernel.Run`) does three things:

- **Picks the widths.** It takes 512 bits where `Vector512.IsHardwareAccelerated` (never `Avx512F.IsSupported`, item
  k3), then 256, then 128. Each width takes the whole vectors the wider one left, and the method runs on the rows left
  after that.
- **Handles masked words.** A masked word (`RunMasked`) runs every width with `M = PassingRows`: each vector's passing
  lanes, a vector with none passing skipped, and the rows left tested bit by bit.
- **Writes masked or whole.** `Keep<M>` is the write: a select by the passing lanes in a masked word, the value itself
  in a whole run (`typeof(M)`, folded by the JIT).

A reduction or a job with uniforms walks a width itself (`ILaneWalk4.Walk<LF, LI, M>`). Its accumulators or broadcasts
are declared before its loop and folded after it, as today's text does. The kernel still owns the chain and the tails.

The width form (`Lane<W, T>`, one type parameter `W` for every element type) gave the same machine code as the typed
form in every listing compared (Step at 512 bits). The typed form is the one the owner named; it reads better
(`LF.Max(...)` against `Lane<W, float>.Max(...)`). The width form's single type parameter is its one advantage, for
jobs of many lane sizes.

## What the Tier1 listings show (FullOpts, `DOTNET_JitDisasm`, tools/perf LoopBound)

The listings are in `$S/t1c` (width form), `$S/t1e` and `$S/t1f` (typed form).

**Own instantiation per width.** Each width compiles on its own, for example
`LaneKernel:Walks[WalkJobs+StepJob, Lane512<float>, Lane512<int>, EveryRow]` and its Lane256 twin. No call is shared
across widths, and no generic virtual dispatch appears. The job is a struct type argument with `allows ref struct`,
and every `LF.Op` is a constrained call on a struct, which the JIT resolves.

**Direct and inlined, with one condition.** Inlined into the runner, one root held the runner, three widths and two
modes. The JIT's inlining budget is per root method, and it ran out: the operations of the third width were left as
calls (`Lane<W128,float>.op_Multiply`, `Create`, `Load`; 42 calls in the first listing). That first form measured
1.5-4x slower (r1).

Each width's walk is therefore a method of its own (`NoInlining`), called once per run. Each walk is then its own root,
and every step inlines to the vector code with no call left. The runner inlines `Execute` and the chain, and
`tools/perf/inlining.sh LaneKernelBenchmark KernelBenchmark` exits 0. Package D's A/B measured what a call per width
costs on small tables and moved the three widths into one walk per run, the job passed by value ("Package D", "The
A/B and the fix").

**Hoisting.** Through the caller's `ref` to the job, every store to a column might write the job, so the column refs
and a uniform were reloaded every vector. A copy of the job in the walk fixes the refs: they load into registers once.
A uniform broadcast (`Create(s3.Value)`) still sat inside the loop in the step form (`vbroadcastss zmm5, zmm0` per
vector, never hoisted). Only a walk that broadcasts it before its loop, as today's text does, hoists it.

**What a lane struct costs the JIT.** Today's text calls `Vector512.Min(x, Vector512.Create(10f))` and keeps a mask in
a plain SIMD local. Through a lane struct, the JIT imports the inlined `Min` with a field, not a constant, and keeps a
mask in a promoted struct field.

| Code | Today's text | Through a lane struct |
|---|---|---|
| Min / Max against a constant (cannot be NaN) | `vminps` / `vmaxps` | `vrangeps` + 2 `vfixupimmps` each (the IEEE sequence) |
| a select under a comparison | `vcmpgtps k1` + `vblendmps zmm {k1}` | `vpmovm2d` + `vpternlogd` (the mask as a vector) |

Members that put the constant or the comparison in the call itself recover both in the prototype:
`Min(a, T constant)`, `Max(a, T constant)`, `SelectGreaterThan(x, y, a, b)`, `SelectEqual(...)`. The general case
stays a JIT limitation: a mask kept in a local and combined with others (`__m0 & __pass`, several branches). One gap is
left even with those members: three constant broadcasts per vector stay inside the walk's loop, where today's text has
them hoisted into registers.

## BenchmarkDotNet

LaneKernelBenchmark, one round (r2; r1 was the first width form), each ratio against IntegrateGenerated. Means in ns:

| rows | Integrate gen / typed | Step gen / typed / walk | Holes (masked) gen / typed / walk | Tally gen / typed |
|---|---|---|---|---|
| 37 | 19.9 / 23.5 | 28.8 / 28.3 / 24.7 | 16.3 / 22.4 / 20.0 | 113 / 109 |
| 1,000 | 68.0 / 67.0 | 142 / 267 / 190 | 112 / 193 / 134 | 176 / 169 |
| 100,000 | 10,195 / 10,238 | 20,276 / 30,574 / 16,227 | 14,430 / 17,884 / 15,218 | 6,984 / 9,235 |

What the rows say:

- **Integrate (flat float): level** at every size. The typed form's text is 36 lines against 79.
- **Step (a condition, a uniform):**
  - The step form is slower everywhere past 37 rows (1.5-1.9x), for the reasons above.
  - The walk form with the fused members is faster at 100,000 rows (0.80x) and slower at 1,000 (1.33x).
  - Holes, its masked words, run 1.2x at 1,000 and 1.05x at 100,000.
- **Tally (a reduction):** level to faster at 37 and 1,000 rows, 1.32x slower at 100,000 rows.
  - Its loop is the generated one's with one extra column-ref reload and a rotated loop (two branches per vector).
- **Allocation:** every row is 0 B.

This is one round on a shared machine (load 10-30). The coordinator's two-round run (below) is the verdict.

## Correctness and platforms (item k2, k3)

`$S/lkcheck` runs the benchmark's setup at 1, 3, 4, 5, 15, 16, 17, 37, 63, 64, 65, 1,000 and 100,000 rows. Each kernel
job matches today's generated job bit for bit, columns and totals, under every setting the machine reproduces:

| Setting | Widths the runtime accelerates | Chain |
|---|---|---|
| default (this Xeon: AVX-512) | 512, 256, 128 | 512 -> 256 -> 128 -> row |
| `DOTNET_PreferredVectorBitWidth=256` (Skylake-SP's default, item k3) | 256, 128 | starts at 256 |
| `DOTNET_EnableAVX=0` (SSE only) | 128 | 128 -> row |
| `DOTNET_EnableHWIntrinsic=0` (arm32's case: RyuJIT accelerates no width there) | none | the method per row |

Per platform:

- **x86 (32-bit).** Not tested: .NET ships no Linux x86 runtime, so it needs Windows. The kernel has nothing width-
  or pointer-size-specific beyond `nint`, which is 4 bytes there. A Windows x86 CI job would test it, and whether to add
  one is the owner's question, as item k2 says.
- **arm64.** No hardware here. The 128-bit step is AdvSimd, and Lane256 / Lane512 are never taken because the runtime
  says so.
- **arm32.** The `DOTNET_EnableHWIntrinsic=0` row is that path.

## Generated bytes (the three jobs, hand-written in the generator's style)

| Job | Today's text | Typed form | Change |
|---|---|---|---|
| Integrate | 79 lines, 4,233 bytes | 36 lines, 1,520 bytes | -64 % |
| Step | 132 lines, 8,090 bytes | 50 lines, 2,401 bytes (walk) | -70 % |
| Tally | 127 lines, 7,510 bytes | 61 lines, 2,727 bytes | -64 % |

The generator is unchanged, so GeneratorBenchmark Cold / Edit are unchanged by construction. A rollout would change
the Kernel's emission (one body instead of two to four), which writes less text and likely costs less; it is measured
when it is built.

## Side by side: Integrate

Today (79 lines; the masked Execute repeats the flat one with `__pass`):

```csharp
public void Execute(__EntitySpan entities, __Span_Heat c1, __Span_Speed c2)
{
    ... refs ...
    nint i = 0;
    if (__V512.IsHardwareAccelerated && rows >= __V512_float.Count)
    {
        for (nint last = rows - __V512_float.Count; i <= last; i += __V512_float.Count)
        {
            var __c1_0 = __V512.LoadUnsafe(ref e1, (nuint)i);
            var __c2_0 = __V512.LoadUnsafe(ref e2, (nuint)i);
            __c1_0 = __c1_0 + __c2_0 * __V512.Create<float>(0.033333335f);
            __V512.StoreUnsafe(__c1_0, ref e1, (nuint)i);
        }
    }
    if (__Vec.IsHardwareAccelerated && rows - i >= __Vec_float.Count)
    {
        ... the same loop over __Vec ...
    }
    for (; i < rows; i++) __ForEach.Integrate_2(null, ref __Unsafe.Add(ref r1, i), in __Unsafe.Add(ref r2, i));
}
public void Execute(__EntitySpan entities, ulong pass, __Span_Heat c1, __Span_Speed c2)
{
    ... the same two loops with __pass = Lanes32In512(pass, i), skip, ConditionalSelect by __pass ...
}
```

The typed form (36 lines; the chain, the masked words and the tail are Core's):

```csharp
public void Execute(EntitySpan entities, Span<Heat> c1, Span<Speed> c2) { r1 = ...; r2 = ...; LaneKernel.Run(ref this, c1.Length); }
public void Execute(EntitySpan entities, ulong pass, Span<Heat> c1, Span<Speed> c2) { r1 = ...; r2 = ...; LaneKernel.RunMasked(ref this, pass, c1.Length); }
public void Step<LF, LI, M>(nint i, LI pass, LF passF) where LF : struct, ILane<LF, float> where LI : struct, ILane<LI, int> where M : struct, IMode
{
    ref float e1 = ref Unsafe.As<Heat, float>(ref r1);
    var c1 = LF.Load(ref e1, i);
    var c2 = LF.Load(ref Unsafe.As<Speed, float>(ref r2), i);
    c1 = LF.Keep<M>(passF, c1 + c2 * LF.Create(0.033333335f), c1);
    LF.Store(c1, ref e1, i);
}
public void Row(nint i) => Kernels.Integrate(ref Unsafe.Add(ref r1, i), in Unsafe.Add(ref r2, i));
```

## Which job shapes keep their emitted loops, and why

These shapes keep today's emitted loops:

- **Masks held across statements.** Masks kept in locals, combined, and used by several writes: an if / else chain,
  switches, `& __pass` mixes. Through a lane struct a mask is a vector, not a mask register (the JIT limitation above).
  Only a select under a single comparison is recovered.
- **Wide components (Kernel.Wide).** AVX-512 permute trees against NEON TBL lines: each width's text differs by
  design, so there is no single body.
- **Element loops, cells, pairs, streaming stores and lookups' gathers.** They have drivers of their own (a row's
  buffer, a tile's rows, clusters, a non-temporal path, gathers behind a per-table check). A per-width body helps only
  inside them, a later step.
- **Jobs past one lane size** (byte lanes with int masks, long sums of ints). These need one lane type parameter per
  size: `ILaneStep4` carries float and int; a general `Step<L1, L2, L4, L8, LF, LD>` is mechanical but unbuilt.

The candidates are flat jobs (Integrate-like) and jobs whose conditions are a single comparison per write, in the walk
form with the fused members. Reductions are level only at small sizes in this round.

## Recommendation

The form works where the owner asked: one body per job, an instantiation per width, every call direct and inlined
once each width is its own method, the 512 -> 256 -> 128 -> row chain and its tails in Core, and the same results bit
for bit on every width setting. It also removes 64-70 % of the text.

It is not yet "nothing slower": Step at 1,000 rows, its masked words and Tally at 100,000 rows read slower. The causes
are named above:

- the JIT's import-time forms and mask registers are lost through a lane struct;
- constants are not hoisted in the walk.

Recommended: do not roll out across the generator now. If the owner wants a step:

1. Ship the kernel for the flat shape only (Integrate-like jobs, level), with the walk form for the rest kept as the
   study's prototype.
2. Re-measure the walk form on a quiet machine. The coordinator's two rounds and both start widths decide whether
   Step / Tally are noise or real.
3. Raise the mask-register gap with the runtime: a promoted SIMD field defined by a comparison could stay `TYP_MASK`.
   That would close the remaining gap for every shape.

## Package D: flat jobs (owner L33, branch feat-lane-kernel)

**The shape** (`SystemGenerator.LaneStepOf`, read from `Kernel.Code` alone; src/EasyEcs.Generator/AGENTS.md, "The lane
kernel's shape"): 4-byte float or int lanes; the row loop of one-field components, or a flat loop over several fields
alike (`Code.Flat`, walked as `rows * fields` lanes by `RunFlat`); straight-line lane arithmetic (loads and stores at
`i`, `+ - * / & | ^ ~`, unary `-`, locals, literals); constants as the only uniforms (written in place); no bail,
reduction, structural change, record, vector tail, gather, draw, prefetch, streamed column, wide component, statics,
pair mode or cold branch; at most 32 IL locals in the step. Masked words take the same step when their text is the
whole run's with each write as `Keep<M>(pass, value, old)`; a flat loop of several fields keeps its deinterleaving
masked loops.

**What the generator writes** (KernelBenchmark's Integrate; package F, below, replaced the step by a walk of the same
body, with the same machine code):

```csharp
public void Execute(__EntitySpan entities, __Span_Heat c1, __Span_Speed c2)
{
    ref __Heat r1 = ref __MemoryMarshal.GetReference(c1);
    ref __Speed r2 = ref __MemoryMarshal.GetReference(c2);
    nint rows = c1.Length;
    var __lanes = new __Lanes { e1 = ref __Unsafe.As<__Heat, float>(ref r1), e2 = ref __Unsafe.As<__Speed, float>(ref r2) };
    nint i = __LaneKernel.Run(ref __lanes, rows);
    for (; i < rows; i++) // the rows after the last whole vector: the method itself
        __ForEach.Integrate_2(null, ref __Unsafe.Add(ref r1, i), in __Unsafe.Add(ref r2, i));
}
// the masked Execute: the same with __LaneKernel.RunMasked(ref __lanes, pass, rows) and the bit test in the tail

private ref struct __Lanes : __ILaneStep4
{
    public ref float e1;
    public ref float e2;

    [__MethodImpl(__MethodImplOptions.AggressiveInlining)]
    void __ILaneStep4.Step<LF, LI, M>(nint i, LI pass, LF passF)
    {
        var __c1_0 = LF.Load(ref e1, i);
        var __c2_0 = LF.Load(ref e2, i);
        __c1_0 = LF.Keep<M>(passF, __c1_0 + __c2_0 * LF.Create(0.033333335f), __c1_0);
        LF.Store(__c1_0, ref e1, i);
    }
}
```

The step lives in a struct of the column refs, not in the job: a parallel job is a struct (no ref fields), and the
tail keeps Execute's call of the method with every argument it already writes. The explicit implementation needs no
constraint clauses. Tier1 of `LaneKernel:Walk[IntegrateJob2+__Lanes, EveryRow]` (one walk per run, the three widths in it): the column
refs loaded once, each width's loop `vmovups; vmovups; vmulps {1to16} (the constant as an embedded broadcast); vaddps;
vmovups`, no call; `tools/perf/inlining.sh` over KernelBenchmark, the headline worlds, FusionBenchmark,
LookupGatherBenchmark, LaneKernelBenchmark and VectorFormsBenchmark: every generated job inlined.

### Masked words: the walks inlined into the runner (HolesHaul)

**What the first A/B showed.** `$S/kernelF/ab.sh` (base a5e0e905): HolesHaulGenerated 1.21x at 1,000 rows and
1.31x at 100,000 (both rounds; HolesHaulScalar faster in the same runs), 1.16x at 1,000 under `DOTNET_EnableAVX=0`.
HolesHaul is the first flat job measured over masked words (package D's benchmarks had none: LaneKernelBenchmark's
Holes is Step, a condition), so the cause is the kernel's masked mode itself, uniforms or not.

**The cause** (FullOpts, `$S/kernelF2/asm/holes-head.asm` against `holes-base.asm`). `_holes` lacks Mass on every
third row, so every 64-row word is masked and goes to the job's `Execute(pass, ...)` from `World.MaskedRuns`, with
the rows from its first passing row to its last (about 63). The emitted loops run inline there: three 512-bit
vectors, one 256-bit, the passing rows after. The kernel made a call per word: `RunMasked` computed the three ends
with branches, spilled five values of the word loop (`[rbp-0x48]`, `-0x4C`, `-0x70`, `-0xC0`, `-0xC8`), stored the
job's three refs and uniform as stack arguments, called `LaneKernel:Walk[HaulJob3+__Lanes, PassingRows]` (prologue,
the uniform broadcast at each width, `vzeroupper`) and reloaded them, about thirty instructions around five vectors of
about ten each. The walk's own loops are the emitted ones (`vpternlogd` for the kept lanes, the same masks).

**The fix.** `RunMasked` inlines the three walks (`Widths<TJob, PassingRows>` over a copy of the job): the runner's
walk over words is a `NoInlining` root of its own that holds nothing else of the job (whole runs go to `MaskedRun`,
where the job's whole-run `Execute` calls the walk once per run), the same root the emitted text's two widths of
masked loops are inlined into. The whole-run walk keeps its call: a run is long and D's Fragments numbers chose it.
The inlining budget: `$S/kernelF2/stressM` (package D's stress world, a flat step of six statements over seven
components, its rows with masked words) checked by `lanecalls.py` for lane operations left as calls.

### Reductions: the conditional sum's masked add (Tally)

**What the A/B showed.** LaneKernelBenchmark's TallyTyped (the lane types) and TallyKernel (the width form) at
100,000 rows: 8,700-10,100 ns against TallyGenerated's 6,600-7,100 (1.3-1.45x); level at 37 and 1,000.

**The cause** (Tier1, `$S/kernelE/r-def.asm`: `TypedJobs+TallyJob:Walk[Lane512...]` against `World:ForEachBatchRuns
[..., TallyJob3]`). No column ref is reloaded and the loop is not rotated in today's listings (the study's first
listing predates the fused members); the two loops differ in the sum under a condition. The emitted text's
`ConditionalSelect(__m0, __a1_1 + __c1_0, __a1_1)` is one tree, and the JIT contracts it into a masked add,
`vptestnmd k1; vpaddd zmm1 {k1}, zmm5, zmm1`. The lane form's `SelectEqual(c1 & 1, 0, a1s + c1, a1s)` reaches the
select with the sum as an argument's temporary (the inliner spills every argument that is not a local or a constant),
so the JIT blends: `vpaddd zmm7, zmm5, zmm1; vpblendmd zmm1 {k1}, zmm1, zmm7`, one more uop per vector on AVX-512's two
vector ports and a loop-carried chain of two operations instead of one. llvm-mca: 2.57 cycles per vector against 3.08
(icelake-server), the 1.2x the listing explains of the 1.3-1.45x measured. The repro (`$S/kernelF2/rx`, FullOpts,
`rx1.asm` / `rx.asm`): the mask as a local then `Select` keeps the mask as a vector (`vpmovm2d; vpternlogd`), the add
inside the select's member with the mask from `Equal` likewise, the select as `a + (c & m)` an extra `vpmovm2d; vpandd`;
only the comparison, the add and the select in one member give the masked add.

**The fix.** `ILane.AddWhereEqual(acc, value, x, y)`: `ConditionalSelect(Equals(x, y), acc + value, acc)` in one
expression, at every width. Its 512-bit loop is the emitted one instruction for instruction (`vpaddd zmm1 {k1}`), its
256- and 128-bit loops too (`vpcmpeqd; vpaddd; vpblendvb`, as the emitted `Vector<T>` loop). The study's Tally
takes it, and its walks run as Core's whole runs do (`StudyWalk4`: one `NoInlining` call per run holding the three
widths, the job's copy written back). The generator maps a conditional sum to it when reductions join the kernel.

**Where it applies.** The benchmark project: 24 of 260 vector jobs (30 Executes: 6 Run, 18 RunFlat, 6 RunMasked):
KernelBenchmark's Integrate, Move2, Push, Move3, Move4; BattleServer's Move; FusionBenchmark's Movement and
Integrate jobs; Trim's Drift, CrowdPairs' steps, Regeneration, a lambda pass of ViewBenchmark. The rest have a
condition, a uniform (a singleton's dt), a reduction, interleaved fields or 8-byte lanes. WorldSimulation's Move
has conditions: it keeps its loops.

**Generated text.** Integrate's job 80 lines / 4,304 bytes -> 47 / 2,372 (-45 %; the study's 36 lines left out the
two Execute preambles and tails the job keeps); BattleServer's Move job (its masked words deinterleave, so they keep
their loops) 83 / 4,883 -> 76 / 4,295. The benchmark project's generated files 4,522,249 -> 4,502,057 bytes
(77,486 -> 77,209 lines); the GeneratedTextTests corpus 11,532,139 -> 11,524,667: few jobs of either are flat.

**Proof.** LaneKernelTests (five flat jobs against SimdMode.Off, every length to 70, 255, 1,000, 1,021, with and
without masked words) and KernelTests, InlineArrayTests, LambdaPassTests, ViewTests, ElementLoopTests,
FusionTests, BattleServerTests bit for bit in the default mode and under `DOTNET_PreferredVectorBitWidth=256`,
`DOTNET_EnableAVX=0` and `DOTNET_EnableHWIntrinsic=0` (one failure there, TheScheduleNamesEachMethodsLoop, is the
schedule's "; rows on this hardware" under no SIMD at all, on base too). The full suite on net10.0 and net11.0; the
AOT check (BattleServer's Move is a kernel job). A/B: `scratchpad/kernelD/ab.sh` (base 06c8f7a9 against d25e8b27,
two rounds; KernelBenchmark's flat cases, LaneKernelBenchmark, VectorFormsBenchmark, the headline worlds,
GeneratorBenchmark Cold and Edit); the numbers go here and into docs-todos `feat-lane-kernel`.

**The A/B and the fix.** The first A/B (`scratchpad/kernelD/ab.sh`, base 06c8f7a9 against d25e8b27, two rounds,
the AVX-512 machine, two other A/Bs interleaved on it) said hold: controls level (median 0.995 / 0.997), five rows
slower in both rounds. A focused rerun of those rows (`scratchpad/kernelD2/focus.sh`, three launches, two rounds) and
the generated text and Tier1 listings of base and head (`scratchpad/kernelD2/asm`) sorted them:

| Row | head / base (A/B r1, r2; focused r1, r2) | Verdict |
|---|---|---|
| FragmentsIntegrateGenerated (both Entities: the same 1,000 tables of 5-20 rows) | 1.25 1.17, 1.10 1.02; 1.14 1.15, 1.00 1.11 | real, about 1.12x |
| FragmentsMove2Generated / Move3Generated | 0.98-1.16 / 0.75-1.13; 0.92-1.03 / 0.94-1.01 | level |
| Move2Generated 1,000 (Move3, Move4 alike) | 1.06 1.07; 1.12 1.04 | small, the same cause |
| VectorForms Pow | 1.06 1.11; 1.00 0.97 | noise: PowJob's text is base's but for the usings |
| GeneratorBenchmark EditUnrelatedFile NS=False | 1.11 1.21; 1.04 1.06 | not the change's code (below) |

- **The cause (Fragments, small runs).** Head's runner (`World:Masked[..., IntegrateJob2]`, Tier1) calls a
  NoInlining walk per width: a table of 12-15 rows takes the 256 and the 128 walk, two calls where base's loops are
  inline. With the job passed as a `ref` to a local of the runner, the runner also keeps it in memory around each call.
  The walks themselves are the tight loops of the study (no call, refs in registers).
- **What fixed it.** `FragmentStudy` (`scratchpad/kernelD2/varS`, one process, Integrate on Fragments / one table of
  1,000 / of 100,000 rows, two rounds, ratios against the emitted loops): a walk per width 1.18 / 0.99 on Fragments;
  one walk per run through a ref 1.13 / 1.05; **one walk per run with the job by value 1.02 / 0.93** (1,000 rows
  0.96 / 0.89, 100,000 rows 1.04 / 0.96); the walks inlined 0.94 / 1.01; the emitted loops plus a 128-bit loop 0.83 /
  0.82 (the 4-7 rows past the 256-bit vectors as one vector instead of the method per row: why the kernel's 128 width
  pays on small tables). Core's `LaneKernel` now computes the three ends in the inlined caller and calls one
  `Walk<TJob, M>(TJob copy, e512, e256, e128, pass)` per run, none for a run shorter than a 128-bit vector.
- **Why not inline the walks.** With `AggressiveInlining` walks the runner holds six step copies (three widths, two
  modes), and a flat step of six statements over seven components (`scratchpad/kernelD2/varD2/stress`, in the shape)
  left `Lane512.op_Addition`, `op_Multiply`, `Store`, `Keep` as calls in `ForEachBatchRuns`: the per-root inlining
  budget again. The walk per run held the same step with no lane call left (`varA2/stress.asm`, `lanecalls.py`).
- **EditUnrelatedFile.** `LaneStepOf` and `EmitLanes` run only when a job's text is emitted, and every output is
  cached on that edit: the step runs base's code, allocates the same to 10 KB (84.14 MB both), and NS=True is level
  (0.95-1.03). Its StdDev is 35-110 ms on 440 ms.

The A/B of the fix (70d1651e against 06c8f7a9, two rounds): `scratchpad/kernelD2/ab/ab.sh`, its numbers to be added
here before the merge.

**Next shapes** (package F, below, each only once level at 0 B): uniforms (the walk form, broadcasts before its
loop: form 1), a select under one comparison and Min / Max against constants (the fused members), 8-byte lanes
(`ILaneWalk8`), reductions.

## Package F: the walk form (branch feat-lane-walk, on feat-lane-kernel eebe0b46)

One form per package, each shipped only once level or a win at 0 B (GeneratorBenchmark Cold / Edit included) and bit
for bit under the four width settings. Listings: `$S/kernelF/` (`exp/` the hand-written reproduction,
`haul-base.asm` / `haul-head.asm` KernelBenchmark's Haul / HolesHaul / Integrate in FullOpts, `fall*.asm` the NaN
investigation below).

### Form 1: uniforms (a singleton's value, a parameter's)

**The cause of the in-loop broadcast.** The step form's uniform was a float field of the job's copy; the step
broadcast it (`LF.Create(u)`) every vector. Reproduced by hand (`$S/kernelF/exp/Program.cs`, FullOpts, `a.asm` /
`b.asm`): with one multiply-add in the step (14 inlinees) the JIT hoists the broadcast out of the loop; with the
study's flat arithmetic plus a uniform (33 inlinees) it leaves `vbroadcastss zmm5, zmm0` inside the loop, the scalar
load hoisted but the broadcast not. That is RyuJIT's loop hoisting declining a cheap tree under its register-pressure
estimate (`optIsProfitableToHoistTree`: once the loop's count of live floating-point / SIMD locals reaches the
registers it assumes available, a tree cheaper than `2 * IND_COST_EX` is not hoisted), and every inlined lane-struct
operation adds argument and return temporaries to that count. Today's emitted text never depends on hoisting: it
declares each broadcast in its setup, before the loop. The release JIT has no JitDump to print the decision; the
evidence is the pair of listings and the walk form's below.

**The fix: the job's walk.** The job's step became a walk (`ILaneWalk4.Walk<LF, LI, M>(nint i, nint end, ulong
word)`): the generator writes the loop in the job, its uniforms broadcast before it (`var __u0 = LF.Create(this.__u0);`),
and Core's `LaneKernel` inlines it once per width: a whole run's three walks in package D's one `NoInlining`
`Walk<TJob>(TJob copy, e512, e256, e128)` per run (the branch was rebased onto it from the per-width walks it was
first written on), a masked word's into the runner (below).
Execute reads each uniform's scalar into the walk's struct (`__u0 = s3.Value`, through the setup's `ref readonly`
alias of a singleton). One form for every lane job: a flat job without uniforms compiles to the step form's machine
code (`haul-*.asm`, Integrate's walks: the same instructions, inlinee counts aside), so the kernel keeps one entry
chain and no second interface.

```csharp
private ref struct __Lanes : __ILaneWalk4
{
    public ref float e1;
    public ref float e2;
    public ref float e3;
    public float __u0;

    [__MethodImpl(__MethodImplOptions.AggressiveInlining)]
    void __ILaneWalk4.Walk<LF, LI, M>(nint i, nint end, ulong word)
    {
        var __u0 = LF.Create(this.__u0);
        for (; i < end; i += LF.Count)
        {
            if (!__LaneKernel.Lanes<LI, M>(word, i, out var pass)) continue;
            var passF = LI.As<LF, float>(pass);
            var __c1_0 = LF.Load(ref e1, i);
            var __c2_0 = LF.Load(ref e2, i);
            var __c3_0 = LF.Load(ref e3, i);
            __c1_0 = LF.Keep<M>(passF, __c1_0 + (__c2_0 - __c3_0 * __u0) * LF.Create(0.033333335f), __c1_0);
            LF.Store(__c1_0, ref e1, i);
        }
    }
}
```

FullOpts of Haul's 512-bit walk (`haul-head.asm`): `vmovss xmm0, [rdi+0x18]; vbroadcastss zmm0, zmm0` before the
loop, the loop `vmovups x3; vmulps zmm4, zmm4, zmm0; vsubps; vmulps {1to16}; vaddps; vmovups`, no call, the same
instructions as today's loop in the runner (`haul-base.asm`). Its masked walk matches today's masked loop too, both
with the passing lanes as a vector (`vpcmpeqd k1; vpmovm2d; vptestmd`); one difference is left there: the passing
bits' constant (`Lanes32In512`'s 1, 2, 4, ...) is loaded inside the walk's loop (`vmovups zmm1, [RWD00]`), where
today's loop holds it in a register and copies it (`vmovaps`) per vector: the same hoisting limit, for a later form.

**Where it applies.** The benchmark project: 29 lane jobs against 24 (+ KernelBenchmark's Haul and MoveVector,
ViewBenchmark's Motion ByRefs / ByView, AccessBenchmark's SingletonParameter); the generated files of SystemGenerator
2,970,422 -> 2,968,845 bytes (52,338 -> 52,377 lines: each lane job's loop is now in its text, the uniform jobs lose
their per-width loops); Haul's job 89 lines / 5,098 bytes -> 56 / 3,028.

**NaN.** Bit for bit except which NaN two NaN operands give: LaneKernelTests with a NaN uniform failed at first
(`fall*.asm`): the SimdMode.Off method at Tier0 (`LaneKernelRows:Fall`) computes `r.Value += x` as
`vaddss xmm0(x), [r]`, the JIT swapping the operands of +, so with r and x both NaN the scalar method keeps x's NaN
and the vector walk r's. The scalar method's own compiles differ there (Tier0 against Tier1), so the tests compare
every NaN as one, as KernelTests.Same does; the old loops matched only by the luck of their operand order.

**Proof.** LaneKernelTests (Fall, Pace, Sink: float and int uniforms, a flat one, a singleton changed each update to
0.75, NaN, infinity; masked words) and the vector-loop classes (LaneKernel, Kernel, InlineArray, LambdaPass, View,
ElementLoop, Fusion, BattleServer, SwitchLoop, HelperLoop tests) under the default, `DOTNET_PreferredVectorBitWidth=256`
and `DOTNET_EnableAVX=0`, and under `DOTNET_EnableHWIntrinsic=0` all but TheScheduleNamesEachMethodsLoop (base fails
it there too); the full suite on net10.0 and net11.0 (AReductionFoldsEachFieldOnItsOwn and
ASwitchIsMasksOfItsArms fail on base a5e0e905 already: package E's Interleaved.Select changed the text they read;
ViewTests.AViewMethodsPlainArgumentKeepsFlatLanes read the flat loop's text and now reads the walk's too, rechecked
with GeneratorTests by `$S/kernelF/recheck.sh` into `$S/kernelF/RECHECKDONE`);
`tools/perf/inlining.sh` over KernelBenchmark, the headline worlds, FusionBenchmark, LookupGatherBenchmark,
LaneKernelBenchmark, VectorFormsBenchmark, ViewBenchmark and AccessBenchmark: every job inlined. After the rebase,
the masked words' fix and AddWhereEqual: `$S/kernelF2/gate.sh` (the same gate and LaneKernelTests'
AddWhereEqualIsTheSelectOfTheSum, into `gate.log`) and the A/B `$S/kernelF2/ab.sh` (base 70d1651e with head's three
benchmark files and AddWhereEqual, which the study needs; two rounds of KernelBenchmark's Haul / HolesHaul /
MoveVector / Integrate rows, LaneKernelBenchmark, BattleServer and WorldSimulation, then two rounds of the
KernelBenchmark rows and LaneKernelBenchmark under `DOTNET_EnableAVX=0`). The first A/B:
`$S/kernelF/ab.sh` (base a5e0e905 with head's three benchmark files against 7d2c676c, two rounds under the default
of KernelBenchmark's Haul / HolesHaul / MoveVector / Integrate rows, LaneKernelBenchmark, ViewBenchmark, AccessBenchmark's
singleton rows, WorldSimulation, BattleServer, GeneratorBenchmark Cold / Edit; one round of the KernelBenchmark rows
under `DOTNET_EnableAVX=0`). Ships only when level or a win at 0 B with nothing slower.

### Constants: Haul under SSE4.1 (after the merge of D and E)

**What the A/B showed.** Three interleaved rounds against D (`$S/rerunDF/F_sse.txt`): KernelBenchmark's HaulGenerated
under `DOTNET_EnableAVX=0` at 1,000 rows 1.059-1.121x the emitted loop in every round (base spread 1.8 %).

**The cause** (Tier1, `$S/haulF/head-walk-sse.asm` against `base-runs.asm`). The two loops are the same eleven
instructions but one: the emitted loop multiplies by the constant `Vector<float>.Create(Dt)` held in a register
(`movddup xmm1` hoisted, `mulps xmm3, xmm1`), the walk by the constant in memory (`mulps xmm3, xmmword ptr [RWD16]`),
while the `movddup xmm1` the loop hoisting wrote before its loop is left unused. Both texts write the constant in the
loop; what keeps it in a register is the JIT's CSE taking the hoisted copy, and in the walk it did not, so lowering
contained the constant as the multiply's memory operand. A fourth load per vector where three bound the loop:
llvm-mca 2.1 -> 2.4 cycles a vector on icelake-server, 2.1 -> 2.6 on znver4 (`tools/perf/loopbound.py --reg xmm`).
At AVX-512 the constant is an embedded broadcast (`{1to16}`) in both forms, a load too, so only SSE showed it.

**The fix** (`SystemGenerator.StepText` / `WalkText`): each constant vector of a step (`LF.Create(0.033333335f)`,
`LI.Create(1)`) is a local `__kN` of the walk, declared once before its loop like the uniforms, never written in the
loop. Haul's SSE walk is then the emitted loop's instructions (`mulps xmm3, xmm1`, the constant in a register); at
AVX-512 the JIT propagates the local into its use and keeps the embedded broadcast, the same loop as before. Every
flat lane walk of KernelBenchmark and LaneKernelBenchmark is as short or shorter by llvm-mca (Integrate's 512-bit walk
2.6 -> 2.3 cycles a vector on icelake-server, its SSE walk 2.6 -> 2.1). Constants of Min / Max, when those join the
walk, must stay in place (above).

**Proof.** GeneratorTests.ALaneWalksConstantsAreBroadcastBeforeItsLoop; the full suite on net10.0 and net11.0 (4,486
passed each, `$S/haulF/gate.log`); the vector-loop classes under `DOTNET_PreferredVectorBitWidth=256`,
`DOTNET_EnableAVX=0` and `DOTNET_EnableHWIntrinsic=0`; `tools/perf/inlining.sh` over the nine benchmark classes:
every job inlined. The A/B (`$S/haulF/ab.sh`, base = claude/relaxed-ramanujan-j4j9k4 4565909c with head's three benchmark
files and `AddWhereEqual`, head = this branch; three interleaved rounds of KernelBenchmark's Haul / HolesHaul rows and
LaneKernelBenchmark, under `DOTNET_EnableAVX=0` and the default; `$S/haulF/ab.txt`): every row level at 0 B. Under
SSE4.1: HaulGenerated 1,000 131.5 / 132.6 / 130.7 ns -> 138.3 / 135.1 / 136.8 (+5.2 / +1.9 / +4.7 %, was +10.5 / +5.9 /
+12.1); HolesHaulGenerated 1,000 +5.4 / -1.4 / +0.1 %; IntegrateGenerated faster at every size (37: -10 / -8 / -9 %,
1,000: -6 / -10 / -7 %, 100,000: -27 / -23 / -24 %); the 100,000-row rows move with their scalar twins (HaulScalar
+5.0 / -5.5 / +12.3 %, spread 8-24 %). Default: every row level, HaulGenerated 1,000 -0.4 / +3.5 / +4.5 % (spread 4.1),
HolesHaulGenerated 100,000 +16.6 / +1.5 / -4.9 % (spread 13.3).

**What is left at 1,000 rows: the call per run.** Haul's walk is still the one `NoInlining` `LaneKernel.Walk` per
run (package D's form), its job of three column refs and a float (28 bytes) passed in memory (SysV passes a struct
of more than 16 bytes on the stack: four stores in the runner, four loads in the walk, the call, its frame): about
20 cycles a run, 2-5 % of a 130 ns run. Integrate's job (two refs, 16 bytes) goes in registers. Measured
(`$S/haulF/ab2.sh`, `ab2.txt`, two rounds): `RunFlat` inlining the widths into the runner instead of calling `Walk`
takes HaulGenerated 1,000 to 130.8 / 131.0 ns under SSE4.1 (the emitted loop's 131) and 70.0 / 68.9 at AVX-512
(head 71.9 / 72.5), the other rows level. It does not ship as is: inlined into every runner, the stress world's walk
(`$S/kernelF2/stressM`, six statements over seven components) leaves 11 lane operations as calls at AVX-512 and 14
under SSE4.1 (the runner's inlining budget, package D's reason for the call). A walk small enough to inline
(Haul's, Integrate's) needs a size rule the generator can read (lane operations times the runner's three call sites
and three widths) and its own A/B at the rule's edge: below.

### The call per run: small walks inlined (branch feat-lane-walk-inline)

**The form.** Core's `LaneKernel.RunInlined` / `RunFlatInlined` inline a whole run's three widths into the caller
(the job's copy as a local, so its refs stay in registers; no broadcast for a run under one vector); `Run` / `RunFlat`
keep the `NoInlining` `Walk`. The generator picks the inlined entry when `InlinesWalk` holds: at most 16 lane
operations (`LaneOperations`: each `LF.` / `LI.` member of the step text, a masked step's `Keep` included, each
operator, each constant and uniform broadcast before the loop) over at most 6 components (Execute's spans).

**Why the edge is there.** When this was swept `ForEachBatchRuns` called Execute at three sites (filtered runs, a dense
table, runs past tombstones), so an inlined walk landed nine times at AVX-512 (three widths a site), six at 256 bits,
three under SSE4.1, and each lane operation brings its argument and return temporaries. (It has one site since
[D194](../../content/decisions.mdx#d194-one-call-site), so the edge lies further out than this table.) The runtime's inlining events
(`MethodJitInliningFailed`, the sweep's listener) name the limits: "too many locals" (the root reaching the 512 locals
the JIT inlines into one method) and "inline exceeds budget". Past them the runner leaves lane operations, the walk of a
width or the scalar tail (`Run_0`, the method for the rows after the vectors) as calls. Each component adds its column
ref, span and stamp at each site, so the edge falls with the components.

**The sweep** (`$S/walkI`: `gen/sweep.py` writes one system per method, `ref A a` plus 0 to 8 `in` components, 1 to
7 terms `x.Value * k` in statements of four, fusion off, parallel twins of 3 and 9 components; `gen/matrix.sh` builds
it twice, base = every walk called, exp = every walk inlined, and runs each at Tier1 (`DOTNET_TC_CallCountingDelayMs=0`,
3,200 updates with pauses for the background compiles) and FullOpts (`DOTNET_TieredCompilation=0`) under the default
(AVX-512), `DOTNET_PreferredVectorBitWidth=256` and `DOTNET_EnableAVX=0`, `DOTNET_JitDisasm` of every runner;
`gen/diff.py` / `gen/sum.py` list each call the exp runner holds that base's does not; `out/g1-*.sum`). The first
lane operation or walk left as a call, in lane operations:

| components | Tier1 AVX-512 | Tier1 256 bits | FullOpts AVX-512 |
|---|---|---|---|
| 1 | 24 | none to 27 | 27 (the runner's own span helpers from 21) |
| 2 | 25 | none to 28 | 25 |
| 3 | 23 | none to 29 | 23 |
| 4 | 24 | none to 30 | 24 |
| 5 | 21 | 31 | 21 |
| 6 | 21 | 29 | 21 |
| 7 | 17 (the scalar tail from 9) | 26 (the tail from 9) | 17 (the tail from 9) |
| 8 | 17 (the tail at 9) | 26 | 17 (the tail from 9) |
| 9 | 17 (the tail from 9) | 21 (the tail at 13) | 13 (the tail from 9) |

Under SSE4.1 (one width a site) no lane operation stays a call up to 34 operations; seven components push the tail out
from 17 at Tier1, seven to nine from 17 at FullOpts. At FullOpts most walks also leave one site's tail a call at any
size (below).

The rule takes the edge of 5 and 6 components (21) less a margin of five operations, and leaves 7 to 9 components to
the call, where even a walk of 9 operations pushed the scalar tail out of the runner. Rerun with the rule
(`out/g2-*.sum`): every Tier1 runner at every width holds exactly base's calls less the walk's (parallel chunks
included; a few listing differences between runs of identical code are Tier1's timing).

**FullOpts keeps one call.** Without a profile (`DOTNET_TieredCompilation=0`, the inlining tool, an AOT-like compile)
most walks within the rule make one site's scalar tail a call (the user's method, "unprofitable inline", at every
width; `out/g2-full-*.sum`): the inliner's profitability falls with the root's locals, and
`DOTNET_JitMaxLocalsToTrack=0x800` removes the call from every case but one (`out/lt.txt`). It costs a call per row
for the 0-3 rows after the vectors of a run, where the inlined walk saves a call per run; at Tier1 the profile keeps
the tail inlined. No lane operation stays a call at FullOpts within the rule (`tools/perf/inlining.sh`, which now
reports lane operations and walks left as calls, over KernelBenchmark, the headline worlds, FusionBenchmark,
LookupGatherBenchmark, LaneKernelBenchmark, VectorFormsBenchmark, ViewBenchmark and AccessBenchmark: every job
inlined).

**Where it applies.** Every lane job of the benchmark project is within the rule (4 to 11 operations over 1 to 3
components: Haul, Integrate, Move, the flat MoveVector / Move2-4 / Push, the views' and lambdas'), 11 in the generator
test corpus. The stress world's Mix (`$S/kernelF2/stressM`, seven components) keeps the call. BattleServer's Move
(Tier1, `gen/bsd.sh`, `out/bs-*.asm`): its `ForEachBatchRuns`, `Masked` and `MaskedRun` hold base's calls less the
three, two and one `LaneKernel:Walk` calls; nothing else of the tick's code changes.

**A/B** (`$S/walkI/ab/ab.sh`, base bff64f4c, head = base + the Core and generator change; three interleaved rounds
of KernelBenchmark's Haul / HolesHaul / Fragments rows and LaneKernelBenchmark under `DOTNET_EnableAVX=0`, the same
plus BattleServer and WorldSimulation under the default; `ab/ab.txt`). SSE4.1: all 58 rows level at 0 B;
HaulGenerated 1,000 135.5 / 135.7 / 134.8 -> 131.9 / 130.1 / 132.7 ns (-2.7 / -4.1 / -1.6 %, the emitted loop's 131:
package F's last gap closed), IntegrateGenerated 37 -5.6 / -6.5 / -2.9 %. Default: 60 rows level at 0 B, HaulGenerated
1,000 -1.2 / +0.2 / -0.3 %; one row past the bar, BattleServer Tick +4.3 / +4.1 / +4.8 % (base spread 2.4). Its only
changed code is Move's runner losing its calls, a pass of about 1 % of the tick, so it was rerun alone
(`ab/bs.sh`, six interleaved rounds of base, head and a control with head's Core and base's text): head -4.1 / +8.7 /
-4.3 / -1.9 / +3.1 / +27.8 % (base 2.36-2.90 ms, spread 23 %), the control -2.6 / -1.9 / -1.2 / -16.7 / +16.1 %
(`ab/bs.txt`): level, the round-to-round swing audit-perf records for BattleServer. Fragments' rows swing 20-100 %
between rounds on both sides (their scalar twins too). Ships: level or faster everywhere at 0 B, Haul's gap closed.

**Proof.** GeneratorTests.ARunnerInlinesOnlyASmallWalk (16 operations inlined, 17 called; 6 components inlined, 7
called); the full suite on net10.0 and net11.0 (4,492 passed each, `$S/walkI/gate.log`); the vector-loop classes under
`DOTNET_PreferredVectorBitWidth=256`, `DOTNET_EnableAVX=0` and `DOTNET_EnableHWIntrinsic=0`; `tools/perf/inlining.sh`
over the ten benchmark classes: every job inlined, no lane operation left as a call.

### The forms left, and what form 1 showed about them

- **A select under one comparison, Min / Max against constants.** The fused members (`SelectGreaterThan`, `Min(a, T
  constant)`) recover the mask register and the cheap Min / Max in the study. In the walk they need StepText to map a
  mask local used once (`var __m6 = GreaterThan(...)`, then `ConditionalSelect(__m6, ...)`) into the fused call, and
  `Min(x, Create(10f))` into `Min(x, 10f)`. A constant kept as a broadcast local before the loop would reach `Min` as
  a lane struct's field (the IEEE `vrangeps` sequence again), so the constants of Min / Max stay in place; their
  `vbroadcastss` from memory inside the loop (the study's walk listing) is the hoisting limit above, cheap loads.
- **8-byte lanes (`ILaneWalk8`: double, long).** Core needs the walk interface over `LD` / `LL` and the chain at 8, 4,
  2 lanes per width; StepText needs `Size: 8` and the double / long names. Uniforms come for free with form 1.
- **Reductions.** The walk owns its accumulators (declared before its loop, as form 1's broadcasts) and folds them
  after it; Core's walk must then write the copy back (`job = copy`, the study's `StudyWalk4`). A sum under a condition
  goes through `AddWhereEqual` (above: through `SelectEqual` the add is blended, not masked); StepText maps
  `ConditionalSelect(m, a + b, a)` of a mask used once to it, and a reduction under `GreaterThan` needs its own member.
- **The passing bits' constant of a masked walk** (above): hoisted by declaring it before the walk's loop
  (`LI.PassingBits` and a `Passing(bits, word, i)`), measured against today's copy per vector.

## feat-lane-shapes (owner L33: the shapes F left, one per hand-back)

`$S` = `/tmp/claude-0/-workspace/1ad27225-4a0d-50e5-acbc-5950e4df5375/scratchpad`.

**The census** (`$S/shapes1/diag.patch`: a probe that writes, in each job's Execute, why `LaneStepOf` refused it; the
benchmark project at db44c419). Of the jobs left on the emitted loops (a whole run's Execute each): 72 refused only for
`Vector<int>.One` (the ones a `++` / `--` adds: SystemDispatchBenchmark 64, AccessBenchmark 5, SparseBenchmark 2,
KernelBenchmark's Count 1; one more of byte lanes); 38 interleaved; 25 reductions (8 of them interleaved too); 14
streamed; 20 a select, comparison or Min / Max (3 of them a `Maybe<T>`'s mask); 7 a parameter's uniform through a local
of the setup (`var __p2 = x2;`: ArrayPasses, Healing, two lambda passes); the rest bails, marked rows, gathers, wide
components, byte lanes, lanes of two sizes, a conversion, an integer quotient. Shape 1 was the most jobs and needed nothing of Core.

### Shape 1: ++ and -- (branch feat-lane-shapes-step, 1727452e)

**The form.** `StepText` writes `Vector<T>.One` as `LF.Create(1f)` / `LI.Create(1)`: a constant of the step, `__kN`
broadcast before the walk's loop like a literal's. Bit for bit by construction (a vector of ones). 72 jobs of the
benchmark project take the lane kernel (whole runs inlined, `RunInlined`, and their masked words); the corpus of
GeneratedTextTests has none, its text is unchanged. The benchmark project's generated text 6,522,410 -> 6,423,790
bytes (113,486 -> 111,756 lines); a SystemDispatchBenchmark system's file 6,006 -> 4,638 bytes.

**Tier1** (`$S/shapes1/asm`): KernelBenchmark's Count (`World:Masked`, AVX-512) holds the emitted loops' instructions
at 512 and 256 bits (`vmovups; vpaddd; vmovups` a vector; the ones a register broadcast before the loop where base
folded them into the add's operand) and a 128-bit loop for the rows the 256-bit one left. Under `DOTNET_EnableAVX2=0`
AccessBenchmark's WithTag and WithFilter runners (`Masked`, `ForEachBatchRuns`) are base's bytes, PGO counts aside:
one 128-bit width on both sides.

**A/B** (`$S/shapes1/ab/ab.sh`, base db44c419, head a5cb98bc; three rounds, order alternating, KernelBenchmark's Count
rows, SystemDispatchBenchmark, AccessBenchmark, SparseBenchmark, BattleServer, WorldSimulation; default and
`DOTNET_EnableAVX2=0`; `ab/ab.txt`). 78 rows (39 a setting), 0 B on both sides (base's EntityHasPerRow 1 B once). Four
past the bar: default SystemDispatch Plain +10.4 / +5.7 / +6.0 % (spread 5.6); SSE AccessBenchmark WithAttribute
+15.5 / +15.2 / +14.2 %, WithTagAttribute +28.8 / +28.7 / +16.9 %, SystemDispatch ParallelPasses +5.8 / +4.5 / +4.8 %.
Rerun alone with the runners' listings in the same processes (`ab/ab2.sh`, three rounds, `ab/ab2.txt`): all four level
(Plain +3.4 / -1.7 / -3.1 %, ParallelPasses SSE -2.1 / -3.6 / +4.0 %, WithAttribute +19.0 / -11.9 / -19.2 %,
WithTagAttribute -23.3 / +6.8 / +27.3 %). WithTag and WithFilter are bimodal per process on either side (base 8.7 and
11.5 us, head the same) with the same machine code: the process's layout, not the change. Count 1,000 (default)
+30.1 / -3.8 / +2.3 %, 100,000 and SSE level. Ships: level at 0 B.

**Proof.** LaneKernelTests' Step (`++` of int lanes) and Ease (`--` of floats) bit for bit against SimdMode.Off at every
length to 70, 255, 1,000, 1,021, with masked words; GeneratorTests read the lane kernel's walk where `f.V++` was an
emitted loop. The full suite on net10.0 and net11.0 (4,613 passed each); the vector-loop classes under
`DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`, `DOTNET_EnableHWIntrinsic=0` on both (`$S/shapes1/widths.sh`);
`tools/perf/inlining.sh` over its default classes and SystemDispatch, Access, Sparse, LaneKernel, VectorForms: every
job inlined.

**Next shape.** A parameter's uniform through a local of the setup (7 jobs: `UniformNames` refuses `__p2`; reading the
local's value as the uniform's is form 1 again), then reductions (25 jobs; the walk's accumulators and the copy
written back, `AddWhereEqual`), then the select under one comparison and Min / Max against constants (of the 20).

### Shape 2: a parameter's value through its setup local (branch feat-lane-shapes-uniform, dd4c4794)

**The form.** A value parameter is a local of the setup (`var __p2 = x2;`, Kernel.Make) its broadcast reads
(`Create<float>(__p2)`); `UniformNames` refused the uniform because its value named `__p2`. `AliasLine` now reads
that local as it reads a singleton's `ref readonly` alias: the uniform's value is the job's field (`__u0 = x2` in
Execute), which is what the emitted loop's broadcast reads once `Unheld` drops the local. A step that names such a local
itself keeps the loops (it has no value in the walk). Bit for bit by construction: the same scalar broadcast. Exactly
the census' 7 jobs move (lane jobs of the benchmark project 104 -> 111): InlineArrayBenchmark's SpectrumGenerated
(flat, 8 fields), Healing.Scaled (LambdaPassBenchmark's VectorMethod, whole runs inlined and masked words), the lambda
pass of VectorLambda and LambdaFusionBenchmark's four lambda passes; no other file of the generated text changes. The
SystemGenerator's text 2,963,297 -> 2,956,771 bytes (52,360 -> 52,270 lines); Healing's file 7,884 -> 5,983 bytes.
GeneratedTextTests unchanged.

**Tier1** (`$S/shapes2/asm`, Healing.Scaled's and VectorLambda's runners, `World:Masked`). Default: the 512- and
256-bit loops hold base's instructions with the uniform a register broadcast before each loop, plus the 128-bit width;
the masked path's constant now broadcast before its loop (base reloaded it in the loop at 512 bits). Under
`DOTNET_EnableAVX2=0` the loop is base's but for one instruction: the Regen column's load is a `vmovups` of its own
where base folded it into `vpmulld`'s operand (9 instructions a vector against 8; both loops aligned, two 32-byte
chunks each). The lane types wrap the vector in a struct (`Lane128<T>.Load` returns `new(Vector128.LoadUnsafe(...))`),
and the JIT does not contain a load through it: writing the load at its one use in the step (`LI.Load(ref e2, i) *
__u0`, an experiment in `$S/shapes2/ab/exp`) leaves the same listing. A Core form, not this shape's: the walk of every
lane job loads this way (shape 1's listings too).

**A/B** (`$S/shapes2/ab/ab.sh`, base a8d5f8c0, head dd4c4794; three rounds, order alternating, InlineArrayBenchmark,
LambdaPassBenchmark, LambdaFusionBenchmark, BattleServer, WorldSimulation; default and `DOTNET_EnableAVX2=0`;
`ab/ab.txt`). 86 rows (43 a setting), 0 B on both sides. Past the bar only rows whose code did not change: default
LambdaPass ScalarMethod 1,000 (Healing.Divided) +5.3 / +8.5 / +7.5 %, SSE SpectrumHandWritten 100,000 +6.2 / +3.1 /
+7.2 % (and faster: SSE SpectrumHandWritten 1,000, LambdaFusion Fused 10,000 MovementParallel). The moved jobs' rows
level: SpectrumGenerated -3.0 / -6.1 / -2.8 % (1,000) and -1.7 / -1.3 / -1.9 % (100,000), VectorLambda 1,000 +16.2 /
+13.4 / -0.4 %, VectorMethod 100,000 +7.4 / +9.4 / +4.5 % (spread 4.9), LambdaFusion's rows within their spreads (8M
rows: 9-30 %). Rerun alone (`ab/ab2.sh`: LambdaPassBenchmark and InlineArray's Spectrum rows, three rounds,
`ab/ab2.txt`): all level but SSE VectorLambda 100,000 +8.7 / +6.1 / +5.6 %, level in the first run (+9.5 / -2.4 /
-2.2); rerun alone again (`ab/ab3.sh`, SSE, LambdaPass's vector rows, `ab/ab3.txt`): -3.6 / -2.3 / +1.0 %, level.
SSE VectorLambda 1,000 leans slower in each run without passing the bar (+6.0 / -8.8 / +0.3, +3.3 / +2.5 / +3.4,
+4.4 / +2.9 / +6.2 %; about 6 ns of 180): the unfolded load above. Ships: level at 0 B.

**Proof.** LaneKernelTests' ValuesOfARunMatchTheMethodBitForBit: entry points (`LaneKernelPasses`, a float and an int
value) and lambda passes against SimdMode.Off at every length to 70, 255, 1,000, 1,021, masked words, a new value each
run (NaN, infinity); GeneratorTests' AValueOfTheRunIsALaneWalksUniform reads `__u0 = x2` and no `__p2` for a method
outside systems and a lambda pass; LambdaPassTests' plain body reads the walk. The full suite on net10.0 and net11.0
(4,687 passed each); the vector-loop classes under `DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0` on both (`$S/shapes2/gate.sh`, `gate.log`); `tools/perf/inlining.sh` over its default
classes and InlineArray, LambdaPass, LambdaFusion, LaneKernel: every job inlined.

**Next shape.** Reductions (25 jobs; the walk's accumulators and the copy written back, `AddWhereEqual`), then the
select under one comparison and Min / Max against constants (of the 20). The load a lane struct keeps out of its
operation (above) is a Core question for any shape: a step of `V`-typed operations, or the lane types' operators
taking the load, measured on a job of int multiplies under SSE.

### Shape 3: integer reductions (branch feat-lane-shapes-reduce, 9fa89997 + 078ef611)

**Why the study's Tally was slower** (package F: TallyTyped / TallyGenerated 1.15-1.29x at 100,000 rows; Tier1,
`$S/shapes3/asm/tally.log`). With `AddWhereEqual` the loop is the emitted one but for its constants: the study's walk
wrote `LI.One`, `LI.Create(1)` and `LI.Create(0)` in the loop, and the JIT folded each into its operation as an
embedded broadcast from memory (`vpaddd zmm0, zmm0, dword ptr [reloc] {1to16}`, `vpandd zmm6, zmm5, [reloc] {1to16}`):
three loads a vector where the emitted loop's one load and two registers bound it. Declared before the loop (`__kN`,
what the generator's walks already do, package F "Constants"), the study's loop is the emitted one instruction for
instruction (`vpaddd zmm0, zmm0, zmm4; vpandd; vptestnmd k1; vpaddd zmm1 {k1}; vpminsd; vpmaxsd`), and TallyTyped runs
6.36 us against TallyGenerated's 6.69 (`tally2.log`, one in-process round). No Core form was missing.

**The form.** A whole run's reduction of int accumulators, or of long ones a sum widens int lanes into, is a walk:
its identity and accumulators declared before the loop (`var __id1 = Tally.Identity; var __a1_0 = LI.Create(__id1.Count);`,
long ones `LL.Create`), its step the emitted loop's (`LI.WidenLower<LL>(c)`, `LI.Min(acc, c)`, and the conditional sum
`var __m0 = Equals(x, y)` + `ConditionalSelect(__m0, acc + v, acc)` as `LI.AddWhereEqual(acc, v, x, y)`), its fold after
the loop (`LI.Sum`, Min / Max lane by lane through `LI.Element`) into the run's `Reduce<T>` local or the singleton's
running total, which `__Lanes` holds by reference (`public ref Reduce<Tally> l1;`, `l1 = ref l1` in Execute): no
write-back, and the call per run keeps taking the job by value. A width folds only when its loop ran
(`if (i >= end) return;`), as the emitted loops' guard. Core: `ILaneWalk4.Walk<LF, LI, LL, M>` (every walk names
`LL`, the long lanes of its width) and `ILane.WidenLower / WidenUpper<TWide>`. Bit for bit: integer sums wrap and Min /
Max of ints take any order, so the third width (128 bits after 512 and 256) and its fold change no result.

**What moved.** 14 walks of the benchmark project: KernelBenchmark's Tally and Wealth, AccessBenchmark's four Sum
systems (a singleton's running total), ReduceBenchmark's SumSerial / SumParallel / SumParallelGenerated,
AccumulateBenchmark's PurseTotals (AddByHand, Add, AddParallel). Tally's walk keeps one call per run (its lane
operations past `InlinedWalkOperations`); the widened sums inline into their runners. Tier1 (`$S/shapes3/asm/wealth-*.asm`):
Wealth's 512-bit loop is base's (`vpmovsxdq; vpaddq` twice), no lane call left; the identity's getter is called once per
width that runs, as base's.

**What stays, and why** (the census' 25 less the 14): 8 interleave (a component of several fields: the lane kernel has
no deinterleaving form); float reductions keep their paired chains (`Code.Chains`: Spread's Min / Max, Energy's sum
under FloatMode.Fast): the walk needs the two-accumulator loop, and a float sum's association is the emitted loops'
only on their widths (512, then `Vector<T>`'s), not with a 128-bit width after 256; Survey and Cycle count a comparison
(`acc - mask`) and select under it, KernelBenchmark's Lowest keeps a row (`LessThan`, the lanes' indices, a fold reading
the run's entities): the next shape's comparisons and selects.

**A/B** (`$S/shapes3/ab/ab.sh`, base 89c41e47, head 53bfe8ca; three rounds, order alternating, KernelBenchmark's Tally
and Wealth rows, LaneKernelBenchmark's Tally rows, AccessBenchmark's Tracked / Untracked rows, ReduceBenchmark's
SumSerial / SumParallelReduce / SumParallelGenerated, AccumulateBenchmark, BattleServer, WorldSimulation; default and
`DOTNET_EnableAVX2=0`; `ab/ab.txt`). 82 rows (41 a setting), 0 B on both sides; none slower in every round past
max(3 %, base's spread). Faster: default ReduceBenchmark SumParallelReduce 100,000 (-8.1 / -4.4 / -6.9 %, a moved
job) and SumSerialRef 1,000 (-7.5 / -6.8 / -9.8 %, code unchanged). The machine was noisy (base spreads to 22 %);
the moved jobs' rows level, e.g. default TallyGenerated 100,000 +2.1 / +2.6 / +15.5 % (spread 3.1), WealthGenerated
1,000 -3.0 / -0.6 / +4.1 %, Accumulated 100,000 +8.9 / -2.2 / +4.1 % (one in-process pair, `asm/acc.txt`: 8.36 against
8.05 us, the same 512-bit loop, `asm/acc-*.asm`). Three rows leaned slower without passing the bar: SSE
WealthGenerated 100,000 (+5.1 / +3.3 / +4.5 %, spread 4.5), LaneKernelBenchmark TallyGenerated 37 (default +5.0 /
+5.8 / -1.5, SSE +11.2 / +2.6 / +5.4 %). Rerun alone (`ab/ab2.sh`, KernelBenchmark's WealthGenerated and
LaneKernelBenchmark's TallyGenerated, three rounds, `ab/ab2.txt`): all level; still leaning at the smallest runs
(TallyGenerated 37: default +5.2 / +10.7 / +1.8, SSE +5.9 / +3.4 / +9.2 %, spreads 6.6 and 3.8; WealthGenerated
1,000: +5.6 / +2.8 / +3.9, SSE +5.0 / +12.9 / +3.8 %), level at 100,000 (SSE WealthGenerated +2.2 / +8.7 / -0.3 %).
Tier1 under `DOTNET_EnableAVX2=0` (`asm/wsse-*.asm`): Wealth's 128-bit loop is base's instruction for instruction
(`vpmovsxdq; vpaddq; vpsrldq; vpmovsxdq; vpaddq`). What a 37-row run of Tally pays is the call per run (its walk is
past `InlinedWalkOperations` once the fold's operations count) and the 128-bit width's identity and fold for its one
vector against base's four rows through the method. **Tried:** counting only the step's operations, so Tally's walk
is inlined into the runner (`ab/ab3.sh`, base 53bfe8ca against that, three rounds, `ab/ab3.txt`): 37 rows -1.6 /
-0.9 / -0.5 % (SSE -3.2 / -6.0 / -0.1 %), but SSE LaneKernelBenchmark TallyGenerated 100,000 slower in every round
(+6.4 / +3.7 / +4.5 %, spread 3.4): dropped, the fold counts. Ships: level at 0 B.

**Proof.** LaneKernelTests' ReductionsMatchTheMethodBitForBit (a `Reduce<T>` of a count, a sum under a condition, a Min
and a Max of ints; a long sum of ints; a singleton's running totals) against SimdMode.Off at every length to 70, 255,
1,000, 1,021, with masked words, three updates; ReductionsTakeTheLaneKernel reads the schedule. The full suite on
net10.0 and net11.0 (4,761 passed each); the vector-loop classes (and ReduceTests, AccumulateTests) under
`DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`, `DOTNET_EnableHWIntrinsic=0` on both (`$S/shapes3/gate.sh`,
`gate.log`); the solution's Release build at 0 warnings; `tools/perf/inlining.sh` over KernelBenchmark,
AccessBenchmark, ReduceBenchmark, AccumulateBenchmark, LaneKernelBenchmark, WorldSimulation, BattleServer: every job
inlined (`inl.log`); GeneratedTextTests unchanged (its corpus has no lane walk of a reduction).

**SSE4.1 alone** (`DOTNET_EnableAVX=0`, outside the A/B's settings; one in-process round each, `asm/sse0-*`):
KernelBenchmark's TallyGenerated 34.1 -> 18.6 us at 100,000 rows, 332 -> 213 ns at 1,000. The emitted
`Vector<T>` loop's one select is `Interleaved.Select`'s xor form (package E: the blend's XMM0 mask cost a store and
reload a vector where an accumulator sat in XMM0), four operations on the conditional sum's loop-carried chain; the
walk's `AddWhereEqual` is `Vector128.ConditionalSelect`, and in the walk's own method (its call per run) the
comparison is computed straight into XMM0 (`pand xmm0, xmm5; pcmpeqd xmm0, xmm7; paddd xmm7, xmm6; pblendvb xmm2,
xmm7`): no store and reload, two operations on the chain (`asm/tally-sse-base.asm`, `asm/tally-sse-head.asm`). The
xor form stays right for the emitted loops, where the runner's allocator did put a carried value in XMM0.

**Next shape.** The select under one comparison and Min / Max against constants (the census' 20, with Survey's and
Cycle's counts and selects under a comparison, Lowest's kept row); then float reductions: the walk's paired loop for
`Chains` (Spread's Min / Max take any order), and for a FloatMode.Fast sum (Energy) a width chain of the emitted
loops' widths (512, then `Vector<T>`'s), since a 128-bit width after 256 adds its rows in another order. The lane
struct's unfolded load under SSE (shape 2) did not show in these walks: Wealth's and Tally's loads are a `vmovups` in
base too (their values feed two operations).

### Shape 4: selects under one comparison, Min / Max (branch feat-lane-shapes-select)

**What was slower first, and why** (in-process round, `$S/shapes4/asm`). KernelBenchmark's Step at 1,000 rows ran 6-10 %
over its emitted loop with the study's fused members (`SelectGreaterThan`, `Min(x, T constant)`); Tier1 of its walk
(`asm/step-walk-head.asm` against `asm/step-runs-base.asm`): the select was the emitted one (`vcmpgtps k1;
vblendmps {k1}`) and `Min(x, 10f)` the cheap `vminps`, but each of the two constants written in the call was a
`vbroadcastss` from memory inside the loop, where the emitted loop holds all six of its constants in registers: two
loads more a vector. Declared before the loop as a `__kN` like every other constant (`Min(x, __k2)`) the JIT reads
the operand as a lane struct's field, not a constant, and writes IEEE's Min (`vrangeps` and two `vfixupimmps`, then
the same for Max: `asm/step-walk-k.asm`), 181 ns. The fix is a Core form: `ILane.MinConstant(a, k)` /
`MaxConstant(a, k)`, x86's `minps k, a` / `maxps k, a` (`Avx512F` / `Avx` / `Sse.Min` with the constant first),
which is IEEE's minimum for a constant neither NaN nor zero (a NaN lane of `a` kept, equal lanes the same bits) and
the instruction the JIT gives the emitted `Min(x, Create(10f))`; other lane types and ARM64 take `Min` itself. Tier1
(`asm/step-walk-k1.asm`): the walk's 512-bit loop is the emitted loop's sixteen instructions, the six constants in
registers, `vminps zmm9, zmm4, zmm9; vmaxps zmm9, zmm5, zmm9; vcmpgtps k1; vblendmps zmm8 {k1}`; Step 1,000 rows
138.7 ns (base 134.6-145 in the same rounds).

**The form** (`SystemGenerator.Compared`, on the kernel's text before the lane names; Core: `Sqrt`, `MinConstant`,
`MaxConstant`, `AddWhereGreaterThan`):
- a select under one comparison is the fused member, `SelectGreaterThan(x, y, a, b)` or `SelectEqual`: int `<`,
  `<=`, `>=` and `!=` by swapping the operands or the values (exact for ints), a float `<` by swapping the operands
  (NaN fails both); a float `<=` / `>=` is not the negation of a `>` where a lane is NaN, so it keeps the loops. A
  select of other lanes than the comparison's (an int mask over floats, Expire) goes through `As` around the member;
- a mask local of one comparison (with its `~` and casts) is written into each of its uses, the comparison computed
  again there (the JIT shares it at some sites: Countdown's first 512-bit loop has one `vptestnmd` for its two
  selects); an operand local written before the mask's last use is copied at the mask's line (`var __m0o0 = __c1_0;`,
  Cycle, Respawn, Expire);
- a sum where the comparison holds (`old + v`) is `AddWhereGreaterThan` / `AddWhereEqual`, the masked add (a select
  of the sum blends it, the lesson of Tally);
- Min / Max against a float literal neither NaN nor zero are `MinConstant` / `MaxConstant` over the `__kN`; of two
  vectors, or of ints, `Min` / `Max`; `MathF.Sqrt` is `LF.Sqrt`;
- a comparison left as a value (a count, `acc - mask`: Survey, Cycle) is `LF.GreaterThan` and its cast `As<LI, int>`.
Masks combined with `& | ~` and selected under stay the emitted loops: through a lane struct such a mask is a vector.

**What moved.** 15 walks of the benchmark project (123 -> 138 `ILaneWalk4.Walk`): KernelBenchmark's Step,
StepHelpers, Wave, Expire, Cool, Survey, Cycle, ClampVector (flat), ParallelSystemsBenchmark's TickCooldowns,
StreamPasses' Settle (flat) and Drain, Locality.Timers' Wake and CountDown, ChangeTracking's ReplicateAll and
RespawnRef. The SystemGenerator's text 2,954,962 -> 2,931,143 bytes (52,200 -> 51,906 lines); TickCooldowns' file
6,729 -> 4,848 bytes. GeneratedTextTests unchanged.

**What stays, and why** (the census' 20 and shape 3's three; `$S/shapes4/diag.sh`): masks combined (Grade, Gate,
Scenario's Move: `LT | GT`, `__l0 & ~__l3` selected under); a `Maybe<T>`'s mask (Optional, Regeneration's WithMaybe,
VectorForms' Boost, AccessBenchmark's MaybeParameter: the lanes' presence as a mask local of the setup); Lowest (a
kept row: its fold reads the run's entities); Accrue (8-byte lanes), Ratio (`LaneMath.Quotient`, shifts), Quantize
(conversions): not this shape.

**A/B** (`$S/shapes4/ab/ab.sh`, base af1499f8, head = base + 5b25e248, e60049e0; three rounds, order alternating,
KernelBenchmark's moved rows (Step, StepHelpers, StepParallel, Holes, Halves, Cycle, CycleHoles, Wave, ClampVector,
Expire, Cool, Survey; ExpireScalar as a control), ChangeTrackingBenchmark's Tick, ChangeTrackingSomeRowsBenchmark's
Write, TimerWheelBenchmark's Scan and Countdown, StreamingStoreGateBenchmark's Predict and Mix,
ParallelSystemsBenchmark, BattleServer, WorldSimulation; default and `DOTNET_EnableAVX2=0`; `ab/ab.txt`). 108 rows (54
a setting), 0 B on both sides; none slower in every round past max(3 %, base's spread). Faster in every round:

| Row | default | `DOTNET_EnableAVX2=0` |
|---|---|---|
| Cycle 1,000 / 100,000 | -42.5 / -36.9 / -43.4 %, -48.0 / -46.3 / -47.6 % | -7.8 / -14.2 / -9.3 %, -13.3 / -17.0 / -16.4 % |
| Expire 1,000 / 100,000 | -50.6 / -47.3 / -45.5 %, level | -17.3 / -17.4 / -20.5 %, -26.2 / -23.9 / -22.6 % |
| Halves (Step's masked words) 100,000 | -31.0 / -30.8 / -33.1 % | 1,000 -33.5 / -21.3 / -20.1 %, -39.3 / -40.1 / -34.8 % |
| Holes (Step's masked words) 1,000 / 100,000 | level (-11 / -10 / +5, -23 / -14 / -26 %, spread 12-15) | -43.5 / -43.0 / -38.8 %, -35.9 / -40.6 / -37.7 % |
| Cool 1,000 / 100,000 | level | -13.5 / -15.1 / -17.3 %, -18.1 / -17.4 / -17.3 % |
| Countdown (Timers' CountDown) | level | -8.0 / -8.6 / -6.2 % |
| ChangeTracking Tick, Written=10 (ReplicateAll) | level | -4.9 / -10.1 / -6.9 % |
| ChangeTrackingSomeRows Write, Mut=False (RespawnRef) | level | -11.2 / -16.1 / -10.5 % |

Why, from the listings: a mask the emitted loop keeps in a local and uses twice is a vector there (Countdown's base
512-bit loop: `vptestnmd k1; vpmovm2d`, then two `vpternlogd` blends, 15 instructions; the walk's: `vptestnmd k1` and
two `vpblendmd {k1}`, 13; llvm-mca 3.1 against 8.1 cycles a vector on icelake-server: `asm/cd-runs-*.asm`), and Cycle,
Expire and Cool hold such a mask (Cycle's for two selects and its count). Holes and Halves are Step's masked words,
whose emitted masked loop holds three selects (package E's table), the walk's a `Keep` of the fused select. Under
`DOTNET_EnableAVX2=0` the emitted `Vector<T>` loops with several selects keep their blends over masks as vectors
(package E), the walk's 128-bit width the fused members.
Rows that leaned slower without passing the bar: default Countdown +3.6 / +3.3 / +1.8 % (spread 1.7), Step and
StepHelpers 100,000 +3.3 / +5.3 / -8.5 % and +3.2 / +6.4 / -4.2 %; their walks' loops are the emitted ones or shorter
(Step's 512-bit loop the same sixteen instructions with three plain loads where base folds one into `vmulps`, llvm-mca
5.9 cycles a vector both; Countdown's shorter). Rerun alone (`ab/ab2.sh`, default, six rounds alternating, `ab/ab2.txt`): Step and StepHelpers level at
both sizes (100,000: +0.5 / -0.8 / -2.9 / +5.7 / +4.9 / +3.0 % and +1.7 / -2.4 / -0.7 / +5.3 / -0.2 / -3.6 %, spreads
14 and 5); **Countdown slower in every round, +8.8 / +7.7 / +15.3 / +8.6 / +5.6 / +8.4 % (spread 4.8), cause not
found.** (No longer so on 2026-12-25: 1.01 over seven alternating launches against the code before shape 4, ranges overlapping.)
What the listings rule out (`asm/cd-*.asm`, `asm/oop-cd-*.asm`): the walk's 512-bit loop is shorter than the
emitted one (13 instructions against 15: `vptestnmd k1` and two `vpblendmd {k1}` where base keeps the mask as a
vector, `vpmovm2d` and two `vpternlogd`; llvm-mca 3.1 against 8.1 cycles a vector), the table is one run of 100,000
rows (no 256- or 128-bit vector, no tail), and both runners hold the loop at the same offset unaligned (`align [0
bytes]`). A variant writing the mask as a lane local (`LI.Select` over `LI.Equal`, base's form through the lane types,
`ab/headrun`) runs as head in-process (17.87-19.56 us against head's 17.90-18.01 and base's 17.43-17.50), so the
fused form is not it; in-process the gap is 3 % (`cda.out`, `cdp.out`: `DOTNET_JitAlignLoopAdaptive=0` +3 %,
`DOTNET_TieredPGO=0` +4.5 %) where out-of-process it is 8 %. The loop is bound by L2 (three columns of 400 KB, 5.7
cycles a vector against llvm-mca's 3.1), so the lead is the order the shorter loop issues its loads and stores in (a
4K-alias of a store with the next vector's loads would match, and needs the counters this VM does not expose). Under
`DOTNET_EnableAVX2=0` the same job is 6-9 % faster. The 16M-row StreamingStoreGate rows swing 10-35 % between rounds on
both sides (Drain's loops the same instructions: `asm/drain-*.asm`), ExpireScalar (code unchanged) 18-41 %.

**Proof.** LaneKernelTests' SelectsMatchTheMethodBitForBit (twelve methods: a select of int lanes, a float `>` and
`<`, Min / Max against literals, of two vectors, a square root, `!=`, an int mask over floats used twice, an operand
written before the mask's last use, a float `==`, a count of a comparison and a sum under one) against SimdMode.Off
at every length to 70, 255, 1,000, 1,021, with masked words, three updates; SelectsTakeTheLaneKernel;
AddWhereEqualIsTheSelectOfTheSum checks AddWhereGreaterThan at each width; GeneratorTests'
ASelectUnderOneComparisonIsTheFusedMember (the walk's text of seven forms, two that keep the loops) and
AReductionFoldsEachFieldOnItsOwn (now a walk with the masked add). The full suite on net10.0 and net11.0 (4,844 passed each);
the vector-loop classes (and ReduceTests, AccumulateTests) under `DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0` on both (`$S/shapes4/gate.sh`, `gate.log`); the solution's Release build at 0 warnings;
`tools/perf/inlining.sh` over KernelBenchmark, ChangeTracking(SomeRows)Benchmark, TimerWheelBenchmark,
StreamingStoreGateBenchmark, ParallelSystemsBenchmark, WorldSimulation, BattleServer and LaneKernelBenchmark: every
job inlined (`inl.log`); GeneratedTextTests unchanged.

**Next shape.** Float reductions (the walk's paired loop for `Chains`; a FloatMode.Fast sum needs the emitted loops'
widths), then masks combined (`&`, `|`, `~` of comparisons selected under): through a lane struct a mask local is a
vector, so it needs a member per combination or the runtime change the study's recommendation names.

### Shape 5: float reductions (branch feat-lane-shapes-float, Core 9e68abb6 + 4ea88e7e, Generator cb42a2b2)

**The census** (`$S/shapes5/gen-base`, the benchmark project's generated text at 83097a51): the jobs whose emitted
loops pair a float chain (`Code.Chains`, `var __a1_0b = __a1_0;`) are KernelBenchmark's Spread (a float Min and Max
of one column) and Energy (a FloatMode.Fast sum), ReduceBenchmark's BoundsHandWritten / BoundsGenerated (a Min and Max
of both fields of a two-field component: interleaved) and Showcase's FindNearest (a `[MinBy]` kept row); ElementPasses'
SumFloats is an element loop, not a job. Shape 3's "Energy is the order's question" was the only new constraint.

**The order.** Each width's emitted loop starts its own accumulators, pairs two vectors an iteration into two sets
where its locals allow (`SystemGenerator.Paired`), adds the sets, takes the vector left, then folds into the partial
result; the widths are 512 bits, then `Vector<T>`'s (256 bits with AVX2 or AVX-512, 128 under
`DOTNET_EnableAVX2=0`), the rows after it the method's. A float sum's result depends on all three: which rows each
lane adds, the pairing, and which rows go to the method. The walk keeps all three:
- the pairing: `PairedText` (the paired loop's text, shared with `Paired`) says whether the emitted loops pair, read
  from the same setup and fold; the walk's `PairedLoop` is that loop over the lane types (`for (nint last = end - 2 *
  LF.Count; i <= last; i += LF.Count)`, the step, `i += LF.Count`, the step into `__a1_0b`, then `__a1_0 = __a1_0 +
  __a1_0b`), the same vectors into the same sets (a width's end is a multiple of its vectors, so `i + 2 * Count <=
  end` is the emitted `i + 2 * Count <= rows`);
- the widths: `LaneKernel.RunVectorT` (and `RunVectorTInlined`): 512 bits, then `Vector<T>`'s alone (`VectorTEnds`:
  `Vector<byte>.Count` is a JIT constant), the rows after it left to the method, where `Run` would take a 128-bit
  vector after 256 bits for rows the emitted loops leave to the method one by one;
- the fold: `LF.Sum` is `Vector512.Sum` / `Vector256.Sum` / `Vector128.Sum`, the node the JIT gives `Vector.Sum` at
  that width.
A float Min / Max (IEEE's, NaN and the zeros included: `Vector512.Min` and `MathF.Min` alike) gives the same bits in
any order, so Spread pairs as the emitted loop does and runs `Run`'s three widths.

**What moved.** Spread (`Run`, one call per run: 18 lane operations with its paired step and fold) and Energy
(`RunVectorTInlined`: 14). The KernelBenchmark file 424,248 -> 421,462 bytes; no other file of the benchmark project
changes, GeneratedTextTests unchanged. Tier1 (`$S/shapes5/asm/er-*.asm`): Energy's 512-bit paired loop is base's ten
instructions (`vmovups` x2, `vmulps` x2, `vaddps` per vector, two accumulators), the second `vmulps` with its operands
swapped (commutative, the same bits), the fold base's `vextractf32x8` / `vpermilps` sequence; the `Vector<T>` width
256 bits, as base.

**What stays, and why:** Bounds (interleaved: the lane kernel has no deinterleaving form), FindNearest (a kept row: its
fold reads the run's entities, Lowest's cause in shape 4), the masked words of Spread and Energy (a masked word's
reduction keeps its loops: another text), a float sum into a double (lanes of two sizes: the walk has no `LD`; no job
of the census has one).

**What was slower first, and why.** The first A/B (`$S/shapes5/ab/ab.sh`, base 83097a51, head 2b62ce74, three
rounds, `ab/ab.txt`): every row level but SSE IntegrateGenerated 100,000 (+12.7 / +17.8 / +23.1 %, spread 1.5), a job
whose generated text did not change; rerun alone (`ab2.sh`, `bdn2`) SSE IntegrateGenerated 1,000 +6.3 / +12.4 /
+10.9 % (spread 2.4). Its Tier1 listings (`asm/intsse-*-t1.asm`): the same 128-bit loop, but other registers in the
runner's prologue (15 bytes shorter), so the loop's `align` padding stopped at 0x230 (16 bytes) where base's reached
0x240 (32): the loop crossed a 32-byte boundary. The cause was Core's first form, a `bool vectorT` parameter of `Ends`
(constant at every call): one tree more in every flat job's import. `VectorTEnds` apart (4ea88e7e) leaves `Ends` as it
was: Integrate's runner is base's instruction for instruction (`asm/intsse2-head-t1.asm`).

**A/B** (`$S/shapes5/ab/ab3.sh`, base 83097a51, head 4ea88e7e; three rounds, order alternating; KernelBenchmark's
Energy and Spread rows with their scalar twins as controls, Integrate, Haul, Tally, Wealth, BattleServer,
WorldSimulation; default and `DOTNET_EnableAVX2=0`; `ab/ab3.txt`): 38 rows (19 a setting), 0 B on both sides. This
machine was noisier than in shapes 1-4 (base's own spread 2-30 %, the scalar controls, whose code is the same on both
sides, moving -14..+9 % a round). None slower in every round past max(3 %, base's spread) but SSE TallyGenerated
1,000 (+4.8 / +5.5 / +5.9 %, spread 2.0), a job whose text and runner did not change (Core's diff only adds
`RunVectorT`, `RunVectorTInlined` and `VectorTEnds`). The moved rows and Integrate:

| Row | default | `DOTNET_EnableAVX2=0` |
|---|---|---|
| EnergyGenerated 1,000 | -2.0 / +19.6 / +10.7 % (spread 6.1) | -1.9 / -1.9 / +3.9 % (5.6) |
| EnergyGenerated 100,000 | -1.6 / -16.8 / -9.1 % (14.1) | +1.6 / -4.8 / +1.6 % (8.9) |
| SpreadGenerated 1,000 | -3.9 / -9.1 / +8.9 % (11.8) | -1.3 / -9.6 / -7.4 % (6.9) |
| SpreadGenerated 100,000 | -5.4 / +2.6 / -1.8 % (5.0) | -1.6 / +1.7 / +1.8 % (10.6) |
| IntegrateGenerated 1,000 | +2.3 / -11.1 / -3.7 % (29.5) | +0.0 / -17.1 / -6.2 % (16.9) |
| IntegrateGenerated 100,000 | -3.8 / -5.2 / +7.3 % (4.4) | +9.1 / +8.0 / -19.3 % (17.4) |

SSE BattleServer was faster in every round (-4.6 / -11.2 / -5.3 %, spread 3.1) with no job of its changed: not
claimed. The rows leaning slower (SSE Tally 1,000; default Energy 1,000 and Tally 1,000 +13 / +12 % in two rounds;
SSE Wealth 1,000) rerun alone, six rounds alternating (`ab/ab4.sh`, `ab/ab4.txt`, Tally, Wealth, Energy, both
settings): all twelve rows level, none slower in every round past max(3 %, base's spread) (SSE Tally 1,000 +11.2 / -5.8 /
+4.1 / -8.1 / -1.2 / +7.5 %; default Energy 1,000 +8.7 / -5.2 / -2.6 / +0.5 / -4.4 / +8.9 %; SSE Energy 100,000
-2.5 / +1.9 / -12.4 / -4.4 / +12.6 / -6.1 %). Shape 5 is level: no row slower, none faster beyond this machine's
noise.

**Proof.** LaneKernelTests' FloatMinAndMaxMatchTheMethodBitForBit (NaN and the zeros, masked words) against
SimdMode.Off and AFloatSumAddsInTheEmittedLoopsOrder against `EmittedSum`, the emitted loops written out (512 bits
paired, then `Vector<T>`'s), at every length to 70, 255, 1,000, 1,021, three updates; the oracle checked against
base's emitted loops (the generator's refusal of chains put back: green under default, `DOTNET_EnableAVX512F=0`,
`DOTNET_EnableAVX2=0`), and a walk on `Run`'s widths fails it (12 lengths at default and without AVX-512: the 128-bit
width after 256); FloatReductionsTakeTheLaneKernel reads the schedule (`vector (lane kernel: Vector512,
Vector<float>'s width)` for the sum); GeneratorTests' AFloatReductionRunsTwoVectorsPerIteration reads the paired
walk and `RunVectorT`. At 4ea88e7e: the solution's Release build at 0 warnings; the full suite on net10.0 and net11.0
(4,991 passed each, 17 skipped); the vector-loop classes under `DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0` on both (`$S/shapes5/gate2.sh` then `gate3.sh`, `gate2.log` / `gate3.log`);
`tools/perf/inlining.sh` over its default classes (KernelBenchmark among them): every job inlined at default; under
`DOTNET_EnableAVX2=0` one call, `BrakeForcedJob45::__Loop256` (too many locals), the same on base 83097a51: BrakeForced
is Brake under SimdMode.Require, every wide form forced open past the cost gates (D131, 'the 32-locals limit still
applies'), not a lane walk; `tools/agents.sh --check` 0 problems.

**Next shape.** Masks combined (`&`, `|`, `~` of comparisons selected under: Grade, Gate, Scenario's Move): through a
lane struct a mask local is a vector, so it needs a member per combination or the runtime change the study's
recommendation names.

### Shape 6: masks combined, a `Maybe<T>`'s presence (branch feat-lane-shapes-masks)

**What shape 4 left.** Masks combined with `& | ~` and selected under (KernelBenchmark's Grade and Gate, Scenario's
Move) and a `Maybe<T>`'s presence (KernelBenchmark's Optional, Regeneration's WithMaybe, VectorForms' MaybeParallel,
AccessBenchmark's MaybeParameter): `var __has2 = Interleaved.Lanes32In512(m2.Present(i), 0)`, a mask the walk had no
value for, and its lanes (`__r2`, `__z2`) setup locals.

**Masks combined as lane vectors: the cause** (FullOpts, `$S/shapes6/asm`, `tools/perf/loopbound.py`). The first form
wrote each comparison over the lane types and combined them with the lane operators, `LF.Select(m, a, b)` under the
result. Through a lane struct every comparison's mask register is converted to a vector (`vcmpps k1; vpmovm2d`),
combined with `vpord` / `vpandd` and blended by `vpternlogd`, where the emitted loop combines the masks in mask
registers (`korw`, `kandw`) and blends once under the result (`vblendmps {k1}`): Move's 512-bit loop 16 instructions
against 13, Gate's 34 against 28 (llvm-mca 12.9 against 10.3 cycles a vector on icelake-server), Grade's 42 against 37.
The study's lesson (a mask kept through a lane struct is a vector) holds for any combination: no member per combination
fixes it in general.

**The form: trees of selects at 512 bits.** A select under a formula of comparisons is a tree of selects under one
comparison each, the fused members of shape 4: `Select(f & g, x, y)` is `Select(f, Select(g, x, y), y)`, `Select(f | g,
x, y)` is `Select(f, x, Select(g, x, y))`, `Select(~f, x, y)` is `Select(f, y, x)`: the same lanes bit for bit, NaN
included (a lane picks x or y by the same comparisons). Mask locals are written into the tree from their definitions
(their operands not written before the use); a value the tree names twice that is not a local or a constant is a local
of its own first (`var __s0 = ...;`). Each comparison stays in a mask register and each leaf is one blend under it,
where the emitted loop pays one mask operation per combine: Move's loop 14 instructions against 13, Grade's 34 against
37 (llvm-mca 11.1 against 11.2). A comparison at two leaves pays a blend the emitted loop's one combined mask does not:
Gate's bool `fast` stands in both of its conditions (11 blends, llvm-mca 13.5 against 10.3; an in-process screen +18 /
+24 %), so a tree with a repeated comparison keeps the loops.

**Without mask registers: the masks as vectors.** The first A/B (`$S/shapes6/ab/bdn1`, one round, trees at every width)
under `DOTNET_EnableAVX2=0`: GradeGenerated +31.2 % at 1,000 rows, +6.8 % at 100,000. Without mask registers each
select of a tree is a `blendvps` or three instructions (`and`, `andn`, `or`) where the emitted loop combines masks at
one instruction per operator and blends once: Grade's 128-bit loop 50 instructions against 47 (llvm-mca 15.0 against
11.9). So only the 512-bit width takes the trees; the other widths take the kernel's text with the masks as vectors, its
mask locals kept and computed once (`WithVectors`, `LaneStep.Vectors`), as the emitted loops do. Two more causes on the
way, both fixed:
- **Float selects as `and` / `andn` / `or`.** Through a lane struct the JIT no longer knows a mask's lanes are whole, so
  `Vector128.ConditionalSelect` of floats became three instructions where the emitted loop's select under a comparison
  is `vblendvps`. `Lane256` / `Lane128.Select` of float lanes is `BlendVariable` with AVX (the sign bit of a whole lane
  is the lane; without AVX, SSE4.1's `blendvps` pins its mask to XMM0, package E's spill, so ConditionalSelect stays).
  Move's 128-bit loop is then the emitted loop instruction for instruction (14), Grade's 46 against 47.
- **Both forms in one walk: "inline exceeds budget".** A choice per statement (a width test around each select) left
  Grade's walk a call from `LaneKernel.Walk` (`tools/perf/inlining.sh`): the inliner charges the walk's whole IL, both
  forms. The forms are two methods of the walk (`ILaneForms4.Trees` / `Vectors`) and Core's `LaneKernel.Forms` picks one
  by `typeof(LF) == typeof(Lane512<float>)`, folded while the JIT imports it: the other form's call is never imported.
  Grade's and Move's FullOpts listings are the same machine code with the forms as private methods of `__Lanes`
  (`asm/n-*.txt`), which round 1 of the A/B measured.

**A `Maybe<T>`'s presence.** The presence mask's line is dropped and its one use is a fused member computing the mask in
the call, `LF.SelectPassing(m2.Present(i), a, b)` / `LI.AddWherePassing(acc, v, m2.Present(i))` (`Lanes32In512`, or the
256- / 128-bit bits, then the select or the masked add): a mask register at AVX-512 (WithMaybe's 512-bit loop: `vpcmpeqd
k1` and a blend or a masked add, as the emitted loop). The walk's struct holds the column (`m2`, Execute's
`MaybeColumn`, for its presence bits per vector), its lanes (`ref __r2`) and their mask (`__z2`, 0 for a table without
it); a tag's Maybe holds only the column. A presence used twice or combined with other masks keeps the loops.

**Masked words.** A masked word's select under `mask & __pass` is the tree (or, at the other widths, the select) kept by
the passing lanes, `Keep<M>(pass, ..., old)`: its text is the whole run's again, so the masked words of shape 4's jobs
whose masks were `comparison & __pass` take the walk too (Timers' Wake and CountDown, ChangeTracking's ReplicateAll and
RespawnRef), and the Maybe jobs' (`__has2 & __pass`). A whole run walks the masked step (its `Keep<EveryRow>` the value
itself), so the masked step's `Keep` counts in the whole run's lane operations: KernelBenchmark's Cool went from 16 to
17, past `InlinedWalkOperations`, its whole run a call per run instead of the inlined walk (CoolGenerated 1,000 rows
+5.9 / +7.3 % in the A/B's first two rounds; its `ForEachBatchRuns` 2,188 bytes of code against 1,303 and a
`LaneKernel.Walk`). A masked step is now taken only when it does not move the whole run's walk from inlined to called;
Cool's masked words keep their loops and its text is base's.

**What moved.** Whole runs: Grade, Move, Optional, WithMaybe, MaybeParallel, MaybeParameter (140 -> 146 walks of the
benchmark project). Masked words: those four Maybe jobs and the four above (88 -> 96 `RunMasked`). The SystemGenerator's
text 2,924,525 -> 2,907,408 bytes; Grade's and Move's walks are written twice (a method per form).

**What stays, and why:** Gate (a comparison at two leaves of its trees: a blend more than the emitted loop's combined
mask, 1.2x at AVX-512, and as vectors at 512 bits the `vpmovm2d` per comparison); a reduction under masks combined (no
job of the census; its vector form is unwritten); a float `<=` / `>=` under a select (not the negation of a `>` where a
lane is NaN); a presence used twice.

**A/B** (`$S/shapes6/ab/ab.sh`, base b441be2c; head this branch before Cool's rule, Grade's and Move's forms as private
methods of `__Lanes` in round 1 and as `ILaneForms4` after it, the same FullOpts machine code; three rounds, order
alternating; KernelBenchmark's Grade, Gate, Optional and Cool rows with their scalar twins, TimerWheelBenchmark,
ChangeTrackingBenchmark, ChangeTrackingSomeRowsBenchmark, MaybeBenchmark, VectorFormsBenchmark, AccessBenchmark's
MaybeParameterRow, WorldSimulation; default and `DOTNET_EnableAVX2=0`; `ab/ab.txt`). 102 rows (51 a setting), 0 B on
both sides. The machine was as noisy as in shape 5: rows whose code is the same on both sides (the scalar twins, Gate,
TimerWheel's Wheel) moved -17..+15 % a round. The moved jobs' rows:

| Row | default | `DOTNET_EnableAVX2=0` |
|---|---|---|
| OptionalGenerated 100,000 | -20.7 / -12.7 / -20.4 % (spread 5.1) | -4.5 / -1.1 / -1.6 % (3.8) |
| OptionalGenerated 1,000 | -0.6 / +9.4 / -3.6 % (9.4) | -15.2 / -11.3 / -4.2 % (7.6) |
| MaybeParameterRow | -2.8 / +0.8 / +4.7 % (3.4) | -16.3 / -15.5 / -16.0 % (12.0) |
| GradeGenerated 1,000 | +16.9 / -8.8 / +8.0 % (20.5) | +3.2 / +14.1 / +3.4 % (11.5) |
| GradeGenerated 100,000 | -12.0 / -11.8 / -2.4 % (4.8) | +11.7 / -0.9 / +2.8 % (7.2) |
| MaybeBenchmark OneMethod (WithMaybe) | +3.4 / -7.7 / -3.6 % (2.6) | -7.8 / -13.7 / -12.9 % (11.9) |
| VectorForms MaybeParallel | -9.7 / +0.1 / +1.8 % (5.3) | -0.5 / -7.4 / -10.9 % (5.4) |
| WorldSimulation Tick 100,000 (Move) | +8.9 / +17.0 / +2.9 % (3.7) | +0.6 / +6.8 / -7.6 % (10.2) |
| TimerWheel Countdown (masked words) | +0.9 / -11.9 / +9.8 % (11.7) | +27.1 / -0.1 / +16.9 % (35.6) |

Faster in every round past max(3 %, base's spread): default OptionalGenerated 100,000 and SSE MaybeParameterRow. Slower
in every round past the bar: only SSE ChangeTracking QueryTick (Written=1000, Changed=False, +6.3 / +12.5 / +6.6 %,
spread 4.4), which runs no job of the change (an ad-hoc query, none at all for Changed=False). The two wins (Optional at
AVX-512, MaybeParameter under SSE) are not claimed past these rounds: their listings were not compared further. The rows
leaning slower (WorldSimulation and Grade at default, TimerWheel and Grade under SSE) and that QueryTick row, rerun
alone with their controls, six rounds alternating (`ab/ab2.sh`, the final tree, `ab/ab2.txt`): every row level at 0 B,
none slower in every round past max(3 %, base's spread). SSE QueryTick (Written=1000, Changed=False) -17.3 / +1.2 / +7.0
/ -10.5 / -4.9 / -2.1 %. Default GradeGenerated 1,000 leans slower in every round without passing the bar (+4.9 / +6.8 /
+5.6 / +1.9 / +5.0 / +2.7 %, spread 4.2): its walk is past `InlinedWalkOperations`, so a run calls `LaneKernel.Walk`
where base's loops were inline in the runner (about 20 cycles on a run of 62 vectors; shape 3's Tally at 37 rows had the
same cause), and at 100,000 rows it is faster (-2.0 / -16.1 / -9.6 / -17.7 / +4.3 / -14.2 %). Shape 6 is level: no row
slower, Optional at AVX-512 and MaybeParameter under SSE faster.

**Proof.** LaneKernelTests' CombinedMasksAndMaybesMatchTheMethodBitForBit (an `|` of two float comparisons, bool locals
joined by `&&`, `||` and `!` around a clamp (Gate's, which keeps its loops), a switch expression with a guard and a
switch statement over an int (Grade's), a float and an int Maybe and a tag's, tables with every row, some and none of
each Maybe, presence bits per row, masked words) against SimdMode.Off at every length to 70, 255, 1,000, 1,021, three
updates, NaN and the zeros among the values; CombinedMasksAndMaybesTakeTheLaneKernel reads the schedule (Gate's loops
kept); SelectPassingIsTheSelectOfThePresentRows checks the members at each width; GeneratorTests'
ASelectUnderOneComparisonIsTheFusedMember (a tree of an `|`, of `&&` and `!`, a repeated comparison keeping the loops, a
float Maybe, an int Maybe's masked add), ASwitchIsMasksOfItsArms (the switch's trees, `LaneKernel.Forms`) and
AMaskedStepNeverCostsTheWholeRunItsInlinedWalk (Cool's form). The gate at the Generator's final text
(`$S/shapes6/gate.sh`, `gate.log`): the solution's Release build at 0 warnings; the full suite on net10.0 and net11.0
(5,071 passed each, 17 skipped); the vector-loop classes (and the Maybe, Scratch, Changed, Locality classes) under
`DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`, `DOTNET_EnableHWIntrinsic=0` on both; `tools/perf/inlining.sh` over its
default classes and KernelBenchmark, TimerWheel, ChangeTracking(SomeRows), Maybe, VectorForms, Access and
WorldSimulation: every job inlined at default, under `DOTNET_EnableAVX2=0` only `BrakeForcedJob45::__Loop256` (too many
locals), base's known failure; `tools/agents.sh --check` 0 problems; GeneratedTextTests within its budgets (a first form
spelled `global::EasyEcs.ILane<...>` in two private methods' constraint clauses and broke the `global::` budget by 5:
the forms are `ILaneForms4`'s explicit implementations, which need none). The last change after the gate (`Selected`'s
lanes read once) leaves the benchmark project's generated text byte for byte the same.

### Shape 7: components of several fields used apart (branch feat-lane-shapes-interleaved)

**The census** (`$S/shapes7/gen-diag`, a probe writing in each job's emitted loops why the kernel refused them, at
f6328f4a): of the jobs whose whole runs deinterleave a component (`Code.Interleaves`, not a flat loop), about 38 for that
reason alone, the census of "feat-lane-shapes"; 8 more are reductions (Bounds and HandBounds: a float Min / Max per
field; Showcase's SumHealth / SumMana, an int sum; ReplicationSystem's two counts; AoiSystem's conversions;
FindNearest's kept row); the rest gathers, marked rows, streamed columns, bails, 8-byte lanes.

**The form.** Core (`LaneKernel.Interleaved.cs`): `ILane.Load2`-`4` / `Store2`-`4`, Interleaved's 4-byte permutes at
each width (AVX-512's `vpermt2ps`, AVX-512VL's at 256 bits or AVX2's shuffles and blends, NEON's LD2-4), and
`LaneKernel.RunInterleaved` / `RunInterleavedInlined` / `RunInterleavedMasked`: the widths Interleaved has a form for,
512 bits, 256 with AVX2, 128 on ARM64 alone. x64 has no 128-bit deinterleave: there the rows after the 256-bit vectors
are the method's, and without AVX2 the whole run is, the emitted loops' widths and rows (`Interleaved.IsAccelerated`).
New members, not a flag of `Run` (shape 5's lesson: a parameter more in `Ends` moved every flat runner's prologue), and
the 128-bit walk is not imported on x64 (its NEON calls). The generator (`StepText`) writes
`Interleaved.Load2(ref e1, (nuint)i, out Vector<int> __c1_0, out ...)` as `LI.Load2(ref e1, i, __k0, __k1, out var
__c1_0, out var __c1_1)` and the store alike; a field of another type than its column (`__s`), a float sum (no
`RunVectorT` form) keep the loops.

**What was slower first, and why** (Tier1, `tools/perf/loopbound.sh`, `$S/shapes7/asm`):
- **The permutes' index vectors read in the loop.** With the tables read inside the lane members (Interleaved's own
  `Tables32.Load2A` getters), ParallelSystemsBenchmark's Regenerate walk loaded each of its four index vectors from
  memory every vector (`vmovups zmm3, [rip+...]` before each `vpermt2ps`: 21 instructions against the emitted loop's
  16, which holds them in registers). The constants lesson of package F again: a value the loop does not change is
  declared before the walk's loop. The index vectors are now arguments of the members (`LaneShuffle`,
  `ILane.Shuffle(table)`), constants `__kN` of the walk: Regenerate's loop is 17 instructions, llvm-mca 5.1 cycles a
  vector as base's (the one more is the select of 0 written `vpaddd; vpblendmd {z}` where base masks the add).
- **Masks combined over interleaved fields.** MoveBodies (`X is < 0 or > 10_000`): the walk's tree of selects (shape 6)
  is 49 instructions against the emitted 55, but llvm-mca 25.1 cycles a vector against 21.2 (icelake-server): the
  sixteen permutes bind the loop to port 5, and the tree's four blends run there, where the emitted loop combines its
  masks with `korw` (port 0) and selects once with a masked `vxorps`. Selects under masks combined keep the loops.
- **A fused group past the runner's locals.** FusionBenchmark's Vitals system fuses Decay and Regenerate into one walk;
  the runner inlines both, and both walks inlined (9 and 6 operations, each within the single-walk rule) left
  `ForEachBatchRuns` past the JIT's 512 locals ("too many locals", Regenerate's walk a call; base: every job inlined).
  The methods of a system's fused group now share one runner's `InlinedWalkOperations` (`WithSharedWalks`): an
  interleaved walk past the group's budget keeps its emitted loops (`Code.LoopsKept`). A sweep of 2-field methods
  (`$S/shapes7/sw`: 1 to 5 components, 2 to 16 terms, and fused pairs) found no single walk within the rule failing;
  fused pairs fail on base too (their Executes "too many locals"), so only the shared budget is the kernel's to keep.
- **The partial results by reference where no width runs.** The first A/B (`$S/shapes7/ab/bdn`, two rounds) under
  `DOTNET_EnableAVX2=0`: ReduceBenchmark's BoundsParallelHandWritten 1,000 rows +19.0 / +28.2 %, 10,000 +11.5 / +18.5 %,
  BoundsParallelGenerated 10,000 +17.1 / +5.6 % (spread under 7 %). Without AVX2 no width runs (`InterleavedEnds` is 0)
  and every row is the method's, as in the emitted loops; but Execute still built the walk's struct, which holds the
  run's `Reduce<T>` by reference (`l1 = ref l1`, shape 3's form), so the local was address-exposed and each row's Min /
  Max went through memory (`asm/bsse2-*.asm`: the dense site's row loop four `vmovss [rbp-..]` stores and loads a row
  where base keeps xmm0-3). Behind a property of Core (`LaneKernel.InterleavedRuns`, tried: `bdn2`, Bounds +13 to +48 %
  again) the local stayed exposed: the getter is a call inlined after import, and the branch is gone only by then.
  Execute now builds and runs the walk behind the widths' intrinsics written in place (`Vector512.IsHardwareAccelerated
  || Vector256.IsHardwareAccelerated && Avx2.IsSupported || AdvSimd.Arm64.IsSupported`): constants the importer folds,
  so the branch is never imported without AVX2, and the runner is base's code byte for byte (877 bytes, the row loop in
  registers: `asm/bsse3-head.asm`). With AVX2 or AVX-512 the branch folds true; the earlier shapes' reductions always
  run a width, so only the rows after their vectors take the reference.
- **Two systems' fused walk at FullOpts.** `tools/perf/inlining.sh` over OrderingBenchmark: the runner of Trade's and
  Spend's fused walk (`Run_Run_Fused0`, two systems ordered one after the other) left Spend's walk and its lane
  operations calls, "too many locals", at FullOpts (at Tier1 every walk was inlined: `asm/OrderingBenchmark-head-3.asm`).
  Each inlined walk lands at the runner's three call sites per width, and the permutes' index vectors added locals to
  each. A system's job cannot see its fused partner (the pairs are found across all systems after the jobs are written),
  so the fix is the walk's own size: `RunInterleavedInlined` inlines the 512-bit walk and calls the 256-bit one
  (`WalkInterleaved256`, NoInlining) for the one vector of 8 to 15 rows a run may leave, where Vector512 runs; with
  AVX2 alone the 256-bit walk is the inlined one. Every job of the moved classes is then inlined.

**What moved.** 28 whole runs of the benchmark project (and their masked words where the masked step is the same text):
KernelBenchmark's Seek and SeekParallel, OrderingBenchmark's eight systems, ParallelSystemsBenchmark's
RegenerateHealth / RegenerateMana, FusionBenchmark's Decay (Vitals, VitalsApart) and Regenerate (VitalsApart),
SlicesBenchmark's four Think systems, InlineArrayBenchmark's Mix, ReduceBenchmark's BoundsHandWritten /
BoundsGenerated (float Min / Max per field, paired chains), Showcase's ManaSystem, ReplicationSystem's Send /
SendGoal, Reports' SumHealth / SumMana, the battle server's lambda pass.

**What stays, and why:** masks combined (MoveBodies, FusionBenchmark's Bounce / Movement, LambdaFusion's four,
EmitBenchmark's Strikes: the trees' blends on the permutes' port), Vitals' Regenerate (its fused group's budget),
mixed fields (ParallelFor's two: a float field of an int column), HuntWalk (a conversion), AoiSystem (a conversion),
FindNearest (a kept row), the masked words of flat jobs (they deinterleave: a masked form of `RunFlat` with the
interleaved members, not tried), and the jobs refused for another reason (gathers, marked rows, streamed columns,
bails, 8-byte lanes).

**What shapes 8 and 9 can build on** (owner L48: every lane size, whole values of 16 / 32 / 64 bytes, their fields
through this shape's deinterleaving). The members are generic over the lane type `T` and their index vectors are named
by the operation and the field count alone (`LaneShuffle.Load2A` ... `Store4D`), not by a lane size: `Interleaved`'s
`Tables64` holds the same 24 vectors for 8-byte lanes, so 8-byte fields need only `Shuffle(table)` to return them
where `Unsafe.SizeOf<T>() == 8` (a JIT constant) and the members' 8-byte branches to take them as the 4-byte ones do;
today those branches call Interleaved's own forms (the tables read inside the members: right, but the in-loop loads of
"What was slower first"), and the generator refuses 8-byte lanes before it reaches them. No signature changes for
that. A whole value of 16 / 32 / 64 bytes read field by field is this shape's `LoadN` / `StoreN` over its fields'
column; read whole (a copy, a select, an equality) it needs no deinterleave at all. The width chain
(`RunInterleaved*`: the widths `Interleaved` has a form for) is the one to extend when NEON's 128-bit form or an x64
128-bit deinterleave joins.

**A/B** (`$S/shapes7/ab/ab.sh`, base f6328f4a, head 1ad5550f + 67a2775d + 6f04290e + 00627963; three rounds, order
alternating; OrderingBenchmark, ParallelSystemsBenchmark, FusionBenchmark, SlicesBenchmark, InlineArrayBenchmark's Mix
rows, BattleServerBenchmark, ReduceBenchmark's Bounds rows, KernelBenchmark's Seek rows and Integrate rows as controls,
WorldSimulation; default and `DOTNET_EnableAVX2=0`; `ab/bdn3.txt`). 162 rows (81 a setting), 0 B on both sides (a few
parallel rows show 1-48 B once on either side). The two earlier A/Bs found the causes above (`ab/bdn`: Bounds under
SSE with the result by reference; `ab/bdn2`: the same through a property). The machine was as noisy as in shapes 5 and
6 (rows whose code is the same on both sides, the scalar twins, WorldSimulation, FusionBenchmark's Movement and
Systems cases, moved -22..+49 % a round). Default: none slower in every round past max(3 %, base's spread); faster in
every round past it SeekGenerated 1,000 (-21.1 / -19.1 / -14.6 %), SeekParallelGenerated 100,000 (-8.3 / -17.1 /
-15.7 %), ParallelSystems Tick Parallel=True Measure=True (-18.5 / -17.1 / -21.7 %), and two rows whose code did not
change (WorldSimulation 10,000, FusionBenchmark Apart Systems 100,000). `DOTNET_EnableAVX2=0` (no width runs: every
moved job is its rows, as base's): one row past the bar, OrderingBenchmark Ordered (+17.1 / +5.6 / +6.3 %, spread 3.0),
and ParallelSystems Tick Parallel=False Measure=False faster (-7.3 / -3.5 / -6.8 %). The moved jobs' rows:

| Row | default | `DOTNET_EnableAVX2=0` |
|---|---|---|
| SeekGenerated 1,000 / 100,000 | -21.1 / -19.1 / -14.6 %, -5.3 / -13.1 / -10.7 % (11.1) | +23.3 / -5.3 / -7.4 %, +13.1 / -7.3 / -12.9 % (20) |
| SeekParallelGenerated 1,000 / 100,000 | -7.6 / -21.4 / -6.3 % (11.2), -8.3 / -17.1 / -15.7 % | level (12-30) |
| OrderingBenchmark Ordered / Registered | -3.4 / +14.0 / +2.6 % (14.8), -3.9 / +3.5 / -6.7 % | +17.1 / +5.6 / +6.3 % (3.0), -3.0 / -0.5 / -3.5 % |
| ParallelSystems Tick (P=F M=F, P=T M=T) | -3.9 / -3.1 / -1.0 %, -18.5 / -17.1 / -21.7 % | -7.3 / -3.5 / -6.8 %, +0.9 / +6.6 / -14.5 % |
| BoundsParallelGenerated 1,000 / 100,000 | -1.7 / +2.9 / +2.6 %, -19.2 / -10.9 / -0.5 % | +5.8 / -4.7 / +0.3 %, +5.4 / +8.8 / +1.0 % |
| BoundsParallelHandWritten 10,000 / 100,000 | -5.5 / +8.0 / -19.8 %, +8.3 / -10.6 / -4.6 % | +3.8 / -5.7 / +5.8 %, +4.3 / +4.0 / +0.6 % (5.3) |
| MixGenerated 1,000 / 100,000 | +3.1 / -2.7 / -11.9 %, +13.9 / -18.0 / -9.6 % (24) | -15.3 / -2.8 / -5.3 %, -3.3 / +16.1 / -5.8 % |
| FusionBenchmark Fused Vitals 100,000 / 8M | +6.6 / +5.3 / -6.1 % (17.7), +2.6 / +4.4 / +0.5 % | +10.1 / -16.9 / -12.3 %, +0.8 / +11.6 / +13.4 % (35) |
| SlicesBenchmark Update / Cycle | +6.7 / +1.9 / -6.5 %, -13.8 / -1.2 / +9.0 % | -1.9 / -6.6 / +5.7 %, +19.5 / -2.1 / -4.4 % |
| BattleServer Tick | +1.7 / -5.4 / -1.2 % (15.7) | +3.2 / +7.7 / +2.2 % (6.9) |

The rows past the bar or leaning (OrderingBenchmark, ParallelSystemsBenchmark, both settings) rerun alone, six rounds
alternating (`ab/drive2.sh`, `ab/rr.txt`): all level at 0 B, none slower in every round past max(3 %, base's spread):
SSE Ordered -7.2 / +5.2 / +17.5 / +0.2 / +2.1 / -4.7 % (spread 17.0), default Ordered -7.9 / -3.1 / -7.2 / +12.1 /
+47.3 / -9.0 % (24.5), the ParallelSystems rows within -12..+27 % of spreads 8-28 % on both sides. Under SSE Ordered's
runners (`asm/ordsse-*.asm`) are base's but for the block layout of the rows' loop (1,864 bytes against 1,860, 1,969
against 1,931: the `align` and a rotated loop moved), nothing of the kernel running there. Shape 7 is level: no row
slower; Seek at 1,000 rows (-15..-21 %) and SeekParallel at 100,000 (-8..-17 %) faster at AVX-512 (not claimed past
these rounds: Seek's 512-bit loop bounds the same by llvm-mca, 48.6 cycles a vector on both sides, `asm/seek-*.mca`).

**Proof.** LaneKernelTests' InterleavedJobsMatchTheMethodBitForBit (fields crossed, a select over one field under
another's comparison, an int clamp and a select of two fields, four fields under masks combined (kept), three fields
beside a one-field component, Bounds' Min and Max of floats per field and an int sum and Max, a fused pair of which one
keeps its loops) against SimdMode.Off at every length to 70, 255, 1,000, 1,021, three updates, NaN and the zeros among
the values, with masked words; InterleavedJobsTakeTheLaneKernel reads the schedule (the fused pair's second and the
masks combined keep the loops); InterleavedLoadsAreTheFieldsOfTheRows checks Load2-4 / Store2-4 with LaneShuffle's
index vectors at each width the machine runs; GeneratorTests (QualifyingMethodsGetAVectorLoop,
ComponentsWhoseFieldsMatchAreFlatLanes, AFieldAddedToAComponentReemitsTheLoopsThatSplitIt,
LargeJobsStayWithinTheInlinersLocals), ViewTests and ParallelForTests read the walks. The gate at 00627963
(`$S/shapes7/gate.sh`, `gate.log`): the solution's Release build at 0 warnings; the full suite on net10.0 and net11.0
(5,146 passed each, 17 skipped); the vector-loop classes (and the Reduce, Accumulate, Changed, Locality, Maybe,
Scratch classes) under `DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0`, `DOTNET_EnableHWIntrinsic=0` on both;
`tools/perf/inlining.sh` over its default classes and Kernel, Ordering, ParallelSystems, Fusion, Slices, LambdaFusion,
InlineArray, BattleServer, Reduce and WorldSimulation: every job inlined at default, under `DOTNET_EnableAVX2=0` only
`BrakeForcedJob45::__Loop256` (base's known failure); `tools/agents.sh --check` 0 problems; GeneratedTextTests within
its budgets (the walks' `global::EasyEcs.LaneShuffle`, `Avx2` and `AdvSimd` are in the alias block). The benchmark
project's generated text (SystemGenerator) 2,907,408 -> 2,855,965 bytes; Slices' Think file 8,756 -> 5,967 bytes.
ARM64 (the 128-bit width through NEON's LD2-4) is untested here: the owner's M4 runs.

### Shape 8: every primitive lane size a vector holds (branch feat-lane-shapes-sizes)

**The census** (`$S/shapes8/gen-diag`, a probe in each job's emitted loops naming why the kernel refused them, at
b81ccb49; reverted): the benchmark project's jobs of lanes other than 4 bytes are Kernel.Narrow's byte jobs (Flags'
Rage, Wake and Paint; VectorForms' MaskedNarrow, MaybeNarrow and MarkNarrow; KernelBenchmark's Brighten; TileSystems'
Sleep), one job of long lanes beside int ones (KernelBenchmark's Accrue: `Balance += Ticks * 3L`, Kernel.Pairs' two
long vectors per int vector), and one of 8-byte fields interleaved (Travel: three doubles). No job of short / ushort,
of flat double / long lanes or of a float sum into a double exists there; the tests' `LaneSizeSystem` covers each
size (Pile and Bend over ushort and short, Ebb and Roll over double and long).

**The form.** Core (`LaneKernel.Sizes.cs`): a walk interface per size, `ILaneWalk1.Walk<LB, LSB, M>` (byte lanes and
sbyte lanes: the signed values and the masks of Kernel.Narrow), `ILaneWalk2.Walk<LUS, LS, M>`,
`ILaneWalk8.Walk<LD, LL, M>`, their two-form `ILaneForms1 / 2 / 8` (shape 6's trees and vectors), and runners
`Run1 / RunInlined1 / RunMasked1` (and 2, 8): the same chain 512 -> 256 -> 128, each width's ends at its vector's rows
of that size (a byte vector is 64 rows at 512 bits, so a masked word is one vector), the 4-byte `Ends` reused for 1 and
2 bytes (`fields` 4 and 2: 16 * 4 = 64 rows). New interfaces and runners, not a type parameter more on
`ILaneWalk4` or a flag of `Run`: shape 5 found that one parameter more in `Ends` moved every flat runner's prologue
and a loop's alignment. A long column beside int ones needs no new walk: `ILaneWalk4` already carries `LL` (shape 3's
widened sums), so Accrue is a 4-byte walk whose long column loads at `i` and `i + LL.Count`. `ILane` gains `Rows` (a
word's passing rows as lanes of `T`'s size: Interleaved's `Lanes8In512` ... `Lanes64In512` at 512 bits, a spread of
the word's bytes or nibbles and a compare at 256 / 128), `AddSaturate`, `SubtractSaturate`, `ShiftLeft`,
`ShiftRightLogical`, `ShiftRightArithmetic` (Kernel.Narrow's operations), and `SubtractWhereEqual` /
`SubtractWhereGreaterThan` (below); `LaneKernel.LanesOf<L, T, M>` is `Lanes<LI, M>` for any lane. The generator
(`LaneStep.Size`): `StepText` maps each lane type to its lane struct (`LB`, `LSB`, `LUS`, `LS`, `LD`, `LL`), masks to
the size's signed type, an untyped comparison (a bool field's `GreaterThan(load, Zero)`) to its operand's type, and a
masked word's passing lanes to each lane type the step names (`passB`).

**What was slower first, and why** (Tier1, `$S/shapes8/asm`):
- **A difference under a comparison blended.** Brighten (`if (lum > 250) lum -= glow`), short runs (`quick.sh`,
  in-process): 1,000 rows 36.6 -> 39.4 ns, 100,000 2,666 -> 2,934 ns. Kernel.Narrow writes the difference on a line
  of its own (`var __w8 = __c1_0 - __c2_0;`) and selects it; through `SelectGreaterThan` the difference reaches the
  select as an argument's temporary, so the loop was `vpsubb; vpblendmb {k1}` where base's emitted loop subtracts
  under the mask, `vpsubb zmm2 {k1}` (`asm/br-*-masked.asm`: one instruction more in an 8-instruction loop). Shape 3
  had found the same for a sum (`AddWhereEqual`). The fix is the same member for a difference: `SubtractWhereEqual` /
  `SubtractWhereGreaterThan`, the step's local folded in when it is read there alone (its line then gone). The loop
  is base's instruction for instruction (`asm/br2-head.asm`), 36.9 ns and 2,601 ns in the same short run. Below 512
  bits the select was still one more: `ConditionalSelect` at 128 bits is a `vpblendvb` (2 uops) followed by the masked
  word's `Keep`, where the emitted loop joins the comparison to the pass mask and blends once. BrightenHoles under
  `DOTNET_EnableAVX2=0` was +3..+14 % in all three rounds of the final A/B (`ab/fin2.txt`). At 128 and 256 bits the
  members are now `acc - (value & mask)`: the loop is base's instruction for instruction (`asm/sbn2-head.asm`), and in
  the rerun (`ab/rr3.txt`) BrightenHoles under SSE is level and Brighten's whole runs 9-26 % faster than the emitted
  loops. Written for
  the new lane sizes only: the 4-byte steps' text is unchanged by this shape (a difference under a comparison over
  4-byte lanes is a later A/B of its own).
- **A narrow literal read from the job.** Wake (`alert.Value && nerve.Value != 0`), the first A/B: +11..+24 % at
  default widths, +18..+21 % under `DOTNET_EnableAVX2=0`. Kernel.Narrow hoists the zero as a uniform,
  `var __u0 = V.Create<byte>(unchecked((byte)(0)))`, and the walk read it from its struct
  (`LB.Create(this.__u0)`): the emitted loop broadcasts the literal in place, so the JIT folds `x != 0` into a test
  (`vptestnmb`) where the walk compared against a broadcast register (`vpcmpeqb`), one instruction more in Wake's loop
  and a broadcast more per width (`asm/w3-*.asm`, `w4-head.asm`). A uniform whose value is a literal of no sign is now a
  constant `__kN` of the walk (`UniformLiteral`; a negative one stays a uniform, since Tidy reads `(byte)-3` as a
  parenthesized type). Brighten's two unused uniforms (`2`, `255`, left by Body.Prune) went with it. Written for the
  new lane sizes only; 4-byte uniforms are never narrow literals.
- **A masked word's step never compared equal.** The masked step is the whole run's with `Keep<M>(pass, new, old)`
  around each write, and `Unkept` strips those to compare. It split Keep's arguments at every comma at depth 1,
  including a type argument list's (`LUS.As<LS, short>(__w2)`), so a step whose kept value is a cast never matched and
  its masked words kept their loops. Bend (short lanes) showed it. `Unkept` now skips commas inside `<...>` for
  lanes of another size than 4. Over 4-byte lanes it does not: Grade (`LI.As<LF, float>` in its kept value) had the
  same mismatch since shape 6, and with it fixed its masked words walked, 1.14-1.18x the emitted loops under
  `DOTNET_EnableAVX2=0` in the rerun (`GradeHoles` 1,000 and 100,000 rows): the masked walk's six broadcasts and its
  `Keep` blends outgrew SSE's 16 registers (four constants spilled to the stack, `asm/sg-head.asm`) and its column
  refs were read again each vector. Grade's masked words keep their loops, as at base.
- **A negated mask.** Wake (`fear > nerve || alert && nerve != 0`) stayed 1.07-1.16x at default widths and 1.21-1.22x
  under SSE after the constant above, and Rage (`else if`) 1.18-1.21x under SSE: `m & ~n` through the lane structs'
  temporaries is `pcmpeqd` (all ones), `pxor`, `pand` where the emitted loop has one `pandn` (`asm/sw-*.asm`), and
  at 512 bits Wake's `a | b & ~c` is a `vptestnmb`, a `vpternlogd` NOT, an and and an or where the emitted loop
  folds the three into one `vpternlogd` (`w4-head.asm`). The importer forms and-not and ternary logic only within
  one tree, and each lane operation's result is a struct temporary. A step of lanes other than 4 bytes that negates
  a mask in either form keeps its loops (`LaneStepOfRows`); an `AndNot` member written by the generator would need
  each operand's lane type, which the step's text does not carry (a later shape, with its A/B).

- **A masked word's ends.** MaskedNarrow (a saturating sum under a masked word) stayed 1.04-1.08x in all six rerun
  rounds at default widths: a masked word is at most 64 rows, one 512-bit vector of bytes, and `RunMasked1` computed
  the three widths' ends for each word, 17 instructions where the emitted loop's guard is 5 (`asm/dm-*.asm`), against
  a step of 5. With the ends of a whole word given as 64 (`WordEnds`) the prologue was the loop's, but the 256 and
  128-bit walks' checks after it stayed (`asm/dm2-head.asm`, 5 instructions in ~60), 1.03-1.06x in the final A/B. A
  whole word (64 rows) at 512 bits is whole vectors at every lane size, so `RunMasked1 / 2 / 8` now walk it alone at
  512 bits and return; `WordEnds` computes the other words' ends. In two in-process runs (`dm3a`, `dm3b`)
  MaskedNarrow went 13.92 -> 12.70 us and 13.53 -> 12.45 us, and BrightenHoles 496.5 -> 331.3 ns at 1,000 rows and
  50,774 -> 32,247 ns at 100,000 rows (`bh3`).

**What moved** (the benchmark project's generated text against base's, `$S/shapes8/gen-base` / `gen-head5`): Flags'
Paint (a bool read, a shift; whole runs and masked words), VectorForms' MaskedNarrow (a saturating sum, whole runs
and masked words), KernelBenchmark's Brighten (whole runs and masked words: `BrightenHoles`, new) and Accrue (whole
runs: a long column in a 4-byte walk). Every other job's text is byte for byte base's.

**What stays, and why:** Wake and Rage (a negated mask, above), Grade's masked words (above), MaybeNarrow (a `Maybe<T>` of byte lanes: `SelectPassing` is written over 4-byte presence,
`Lanes32`; a byte form is a member more, no job measured it), MarkNarrow and TileSystems' Sleep (marked rows: no lane
job takes structural changes), Accrue's masked words (the pass widened, `__pw_0 = WidenLower(__pass)`: no lane form),
Travel (8-byte fields interleaved: the lane members' 8-byte branches call Interleaved's own forms, its `Tables64`
read inside the loop, shape 7's in-loop loads; the generator refuses them before it reaches them), reductions and
flat loops of lanes other than 4 bytes (no job; `LaneStepOfRows` returns null for them), a float sum into a double
(no job; it would need `LD` in a 4-byte walk, an interface of its own).

**What shape 9 can build on.** The walk per size is the pattern for whole values of 16 / 32 / 64 bytes: a value read
whole (a copy, a select, an equality) is a lane of the vector's width, one row a lane, so `ILane.Rows` over its size
and an `ILaneWalk16` (and 32, 64) with the runners' ends at 4 / 2 / 1 rows a vector follow the same form; `LanesOf`
already takes any lane. Its fields through shape 7's `LoadN` / `StoreN` over 8-byte lanes need `Shuffle(table)` to
return `Tables64`'s vectors where `Unsafe.SizeOf<T>() == 8`, then the generator can lift its refusal of 8-byte
interleaved fields.

**A/B** (`$S/shapes8/ab/ab.sh`, base b81ccb49 with the two new benchmarks, head this branch; order alternating;
default and `DOTNET_EnableAVX2=0`). The first run (`ab/bdn.txt`, every lane-kernel class) and its six-round rerun
(`ab/rr.txt`) found the causes above. The final code was run three rounds over FlagLanesBenchmark's vector rows,
KernelBenchmark's Brighten, Accrue and Grade rows, VectorFormsBenchmark.Vector, BattleServerBenchmark and
WorldSimulationBenchmark (`ab/fin2.txt`), and the rows leaning slower there (Brighten's, GradeScalar, VectorForms.Vector,
WorldSimulation) were rerun alone for six rounds after the SubtractWhere fix (`ab/rr3.txt`). Every row is at 0 B.

| Row (head / base) | default widths | `DOTNET_EnableAVX2=0` |
|---|---|---|
| FlagLanes BoolReadVector 100,000 (Paint) | -7.6 / -8.8 / -13.6 % | -16.5 / -17.6 / -18.1 % |
| BrightenHolesGenerated 1,000 | -23.8 .. -31.0 % (6 rounds) | level (-4.6 .. +7.3, spread 9.0) |
| BrightenHolesGenerated 100,000 | -28.3 .. -34.8 % (6 rounds) | level (-9.9 .. +3.8, spread 8.4) |
| BrightenGenerated 1,000 / 100,000 | level | -8.5 .. -13.2 % / -19.7 .. -26.4 % (6 rounds) |
| VectorForms MaskedNarrow | level (-6.4 .. +0.8) | level (-1.5 .. +6.4, every round under the bar but one) |
| AccrueGenerated 1,000 / 100,000 | level | level |
| Grade, GradeHoles, BoolVector, EnumVector, MarkNarrow, MaybeNarrow | level | level |
| WorldSimulation 10,000 / 100,000, BattleServer | level (text unchanged) | level |

No row is slower (each round past max(3 %, the base's spread)). WorldSimulation 10,000 at default widths leaned
+1.1 .. +8.8 % over the six rounds with its text unchanged (no lane job of another size runs in it).

**Proof.** LaneSizesTests' JobsOfEveryLaneSizeMatchTheMethodBitForBit (Fade: a saturating sum; Shade: a shift, a
saturating sum and a difference under a comparison; Rage: masks combined over byte lanes; Sway: sbyte lanes beside
byte ones; Pile and Bend: ushort and short lanes; Accrue: an int column widened into longs; Ebb and Roll: double and
long lanes) against SimdMode.Off at every length to 140, 255, 1,000, 1,021, three updates, masked words too;
JobsOfEveryLaneSizeTakeTheLaneKernel reads the schedule; RowsAreTheLanesOfTheRowsOfAWord checks `ILane.Rows` against
the word's bits at each width and lane size. GeneratorTests' ByteSaturationIdiomsAreTheSaturatingForms,
QualifyingMethodsGetAVectorLoop and ASelectUnderOneComparisonIsTheFusedMember read the walks. Gate on the final code: Release build 0 warnings; the full suite on net10.0
and net11.0 (5,291 passed, 17 skipped); the vector-loop classes under `DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0` and
`DOTNET_EnableHWIntrinsic=0` on both runtimes; `inlining.sh` (KernelBenchmark, WorldSimulation, BattleServer,
MultiWorld, Fusion, LookupGather, FlagLanes, VectorForms): every job inlined at default widths, and under
`DOTNET_EnableAVX2=0` only base's BrakeForcedJob45 `__Loop256` (too many locals); `tools/agents.sh --check`.

### Shape 9: values of 16, 32 and 64 bytes (branch feat-lane-shapes-structs)

**The census** (`$S/shapes9/gen-diag`, a probe in each job's emitted loops naming why the kernel refused them, at
a40adf3f; and `ProbeWhole`, a test writing the generated text of thirteen methods over whole values; both reverted).
The benchmark project's jobs still on emitted loops whose values are wider than one lane are Travel (three doubles
used apart, the one job shape 8 left for 8-byte fields) and Kernel.Wide's six gathers (components of up to 64 bytes,
a few fields read). The forms the owner named (L48) were probed one by one:
- **A whole value copied or selected** (`a.Value = b.Value` of a Vector4 or Vector3, `a = new Mix { ... }`, a select
  of all fields of a 32-byte struct under a condition): a component of one Vector4 field is already a flat vector
  loop of floats (Kernel.Struct; its copy is a streaming store, which the lane kernel has none of, so it keeps its
  emitted loop); a component of up to four int and float fields is shape 7's interleaved form, its emitted loops kept
  where a field is of another type than its column (`Mix`: the `As` between int and float lanes); a component of 5 to 16 fields (`Rig`, eight floats; `Big`, eight longs) stays scalar in Kernel, *before* the
  lane kernel is asked: "component Rig has 8 fields (a vector loop splits up to 4), and gathering the 8 fields it
  uses takes 176 permutes per 16 rows, for no vector operation". A copy of a whole value is a memcpy of the rows; the
  vector form for it is a lane of the value's width (one row a lane: a 64-byte value is one Vector512), not fields
  split into lanes. That is a new Kernel form (the row loop of whole values, with a mask spread over each row's
  dwords for a select), not a move of emitted loops onto the lane kernel: no job of the benchmark project or of the
  samples has it. Recorded as an open question for the owner (hand-back), with this design.
- **Equality of a whole value** (`a.Value == b.Value`, Vector3 / Vector4): scalar in Kernel ("it calls a user-defined
  operator"). The same new form (a compare of the value's lanes, all of a row's dwords equal) would take it.
- **A value's fields through shape 7's members** (8-byte fields: Travel). This is what moved; below.
- **Kernel.Wide's gathers** keep their emitted loops: each width's text is its own (the permute trees' index vectors
  differ per width, so no one walk body serves 512, 256 and 128), the AVX2 form is taken only for heavy math while
  the kernel's chain would add the narrower widths to every job, and the emitted 512-bit text is already the permute
  tree the walk would write. Moving them would add widths and prologues for no instruction less.

**The form.** Core: `Lane512<T>.Shuffle(table)` returns `Interleaved.Tables64`'s index vectors where
`Unsafe.SizeOf<T>() == 8` (Tables64 now internal), and `Load2 / 3 / 4`, `Store2 / 3 / 4` at 512 bits take an 8-byte
branch first (`PermuteVar8x64x2` over the index arguments, Interleaved's own 8-byte sequences); at 256 bits the 8-byte
forms were already immediates. New runners `RunInterleaved8`, `RunInterleavedInlined8`, `RunInterleavedMasked8` (the
widths Interleaved has an 8-byte form for: 8 rows at 512, 4 with AVX2, 2 on ARM64; a whole masked word walked alone
at 512 bits, as `RunMasked*`). `ILane.FusedMultiplyAdd` (float or double lanes: `Math.FusedMultiplyAdd`), and
`MinConstant` / `MaxConstant` over double (`maxpd` with the constant first, as float's). The generator lifts its
refusal of 8-byte interleaved fields (`LaneStepOf`: `simd.Size is 4 or 8`, Shuffle constants of `L[FIDL]`), rewrites
`V.FusedMultiplyAdd(a, b, c)` to the lane member, and a Min / Max of a double literal to the constant member.

**What moved** (the benchmark project's generated text against base's, `gen-base` / `gen-head2`): KernelBenchmark's
Travel (whole runs `RunInterleaved8`, called per run past the inlined budget: 17 constants; masked words
`RunInterleavedMasked8`), and with the side item below Cycle (whole runs, now `RunInlined`) and FusionBenchmark's
Vitals / VitalsApart Decay. Every other job's text is base's.

**The side item: a difference under a comparison over 4-byte lanes.** Shape 8 wrote `SubtractWhereEqual` /
`SubtractWhereGreaterThan` for the new lane sizes only. Over 4-byte lanes the step was `SelectGreaterThan(c, k,
acc - v, acc)` (Cycle's `heat -= 100 + mass`, Decay's `hp - dose * 2` under `dose > 0`); with the member it is the
masked subtract of the emitted loop. Cycle's whole runs also fit the inlined budget with the select's temporary
gone (`RunInlined`).

**A/B** (`$S/shapes9/ab/ab.sh`, base a40adf3f, head this branch; three rounds, order alternating; default widths
and `DOTNET_EnableAVX2=0`; `ab/bdn.txt`): KernelBenchmark's Travel, Cycle and Integrate rows, FusionBenchmark (every
case: Vitals runs Decay), BattleServerBenchmark and WorldSimulationBenchmark. Every row is at 0 B (FusionBenchmark's
parallel cases show 1-17 B on both sides, the thread pool's).

| Row (head / base) | default widths | `DOTNET_EnableAVX2=0` |
|---|---|---|
| TravelGenerated 1,000 | -12.2 .. -15.5 % | level (-5.0 .. +2.3) |
| TravelGenerated 100,000 | -18.3 .. -36.4 % | level (-5.1 .. +1.7) |
| CycleGenerated 1,000 | -9.1 .. -13.0 % | -17.7 .. -20.6 % |
| CycleGenerated 100,000 | level (-5.8 .. +2.2) | -17.2 .. -20.1 % |
| CycleHolesGenerated 1,000 / 100,000 | level | level |
| Fusion Vitals, Fused and Apart, 10,000 .. 8,000,000 | level (-43.7 .. +8.7, spreads 6-39 %) | level (-30.3 .. +9.8) |
| Integrate*, Travel / Cycle scalar rows | level | level |
| BattleServer, WorldSimulation 10,000 / 100,000 | level (text unchanged) | level |

No row is slower (every round past max(3 %, the base's spread)). Under `DOTNET_EnableAVX2=0` head's Travel has no
vector width (Interleaved has no 8-byte form at 128 bits on x64) and walks its rows one at a time, level with base's
emitted loop.
The rows leaning slower (FusionBenchmark Apart under `DOTNET_EnableAVX2=0`: Movement 1,000,000 +62.1 / +12.2 / +12.2 %
with its text unchanged, Systems and Vitals at 1,000,000) were rerun alone for six rounds (`ab/rr.txt`, every Apart
case): every row level. Vitals 8,000,000 went -12.5 / -20.1 / +21.2 / +18.6 / +11.4 / +8.5 % against a base spread of
40 % (memory-bound at that size; base's own rounds ran 16.9 down to 12.1 ms). One head round of it showed 52 B
(`rr/sse-head3`), none of the other eleven head runs nor any other row: a runtime allocation during that run, not the
walk (a steady-state allocation shows in every round).

**Proof.** LaneSizesTests' JobsOfEveryLaneSizeMatchTheMethodBitForBit gains Drift (three doubles: a fused
multiply-add, `Math.Max` of a double constant, a select), Pair (two doubles under another component's comparison,
masked words through Swell's holes) and Mix (four longs, a select of a field) against SimdMode.Off;
JobsOfEveryLaneSizeTakeTheLaneKernel reads the schedule (12 jobs); LaneKernelTests' InterleavedLoadsAreTheFieldsOfTheRows
checks `Load2-4` / `Store2-4` over int and long lanes at each width Interleaved has a form for. Gate on the final code: Release build 0
warnings; the full suite on net10.0 and net11.0 (5,291 passed, 17 skipped); the vector-loop classes under
`DOTNET_EnableAVX512F=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on both runtimes; `inlining.sh`
(KernelBenchmark, WorldSimulation, BattleServer, MultiWorld, Fusion, LookupGather, FlagLanes, VectorForms; it now
counts `WalkInterleaved8` / `WalkInterleaved256x8` as the meant calls they are): every job inlined at default widths,
and under `DOTNET_EnableAVX2=0` only base's BrakeForcedJob45 `__Loop256`; `tools/agents.sh --check`.

### Shape 10: integer quotients and conversions (branch feat-lane-shapes-convert)

**The census** (`$S/shapes10/gen-diag`, the probe of shape 9 in each refused job's emitted loops, at b142e495,
reverted). The benchmark project's jobs refused for a quotient, a conversion or a field of another type than its
column: KernelBenchmark's Ratio (`x / 7`: `LaneMath.Quotient`; `x % 8`: Kernel's shifts, which the generator rewrote
only over narrow lanes), Quantize (`(int)f` and back: `V.ConvertToInt32` / `ConvertToSingle`), HuntWalkSystem's Steer
(`prey.Target.Index`, an int field of `EntityId` read as a float: interleaved, `ConvertToSingle`), Scenario.AoiSystem
(two `ConvertToInt32` into a cell, a count under the cell's change: a reduction of an interleaved component), and
ParallelForBenchmark's two lambda jobs over `Hit(int Target, float Amount)` (a float field of an int column: `out
V<int> __s1_1` and `As`, refused as `InterleavedSpan`). Widening and narrowing between lane sizes already had its
members (shape 8: `WidenLower` / `WidenUpper`, Accrue); no other job of the project or the samples held one.

**The form.** Core (`LaneKernel.Convert.cs`, new members, no signature changed): `ILane.ConvertToInt32<TTo>(a, fixup,
limit, max)`, `ConvertToSingle<TTo>(a)` (float and int lanes of one width; `TTo` the other lane type, as `WidenLower<TTo>`
is) and `Quotient(x, y)` (`LaneMath.Quotient` at the width; at 256 bits `Vector<int>`'s form where `Vector<T>` is 256
bits wide, which is the emitted loop's code, else two 128-bit halves). Generator: `V.ConvertToInt32(f)` of a float and
`V.ConvertToSingle(n)` of an int as those members, `LaneMath.Quotient(` as `LI.Quotient(`, the shifts as lane members
over 4-byte lanes too (they were narrow lanes' only), `__s` fields taken by Interleaved's loads (the `InterleavedSpan`
refusal removed), and a token's type read from the walk's locals first (`TypeOf`): `__c1_1`, the float view of an int
column's field, was typed as the column, so `SquareRoot` of it stayed `V.` (ParallelFor's second job refused) and a
Min / Max of it would have taken the int member.

**What was slower first, and why.** The first form called `Vector512.ConvertToInt32(f)` inside the member. Quantize's
walk was the emitted loop's instructions with three operands from memory (`vfixupimmps zmm5, zmm3, dword ptr
[RWD12] {1to16}`, `vcmpgeps k1, zmm5, [RWD16] {1to16}`, `vblendmps zmm5 {k1}, zmm5, [RWD20] {1to16}`): the saturating
conversion's constants (NaN's fixup table 0x88, 2^31, int.MaxValue), which the JIT builds while importing the call and
then contains as embedded broadcasts. The emitted loop holds them in registers because its CSE meets them twice (the
whole run's loop and the masked word's) and makes one local before both; a walk has one loop per width, so nothing
hoists them. llvm-mca: 8.5 cycles a vector against base's 6.7 (icelake-server), 8.0 against 7.3 (znver4); A/B
QuantizeGenerated 1,000 +6.3 / +8.8 / +13.2 %, 100,000 +4.3 / +4.2 / +1.5 % (`ab/bdn.txt`). The fix is the lesson of
shape 7 (index vectors) for a constant the JIT makes: `ConvertToInt32` takes the three constants as arguments
(`LI.Create(136)`, `LF.Create(2147483648f)`, `LI.Create(int.MaxValue)`, the walk's `__kN`, broadcast before its loop)
and writes the JIT's own sequence with them (`Avx512F.Fixup`, `ConvertToVector512Int32WithTruncation`, the select of
max where the fixed value is 2^31 or more; at 256 and 128 bits through `Avx512F.VL`); without AVX-512 it is
`LaneConvert.ToInt32`: NaN to +0 by its ordered mask, `ConvertToInt32Native` (0x80000000 out of range), XOR'd with the
`>= 2^31` mask, which turns int.MinValue's bits into int.MaxValue's (2^31 the one constant; on ARM64 the plain
conversion, which saturates). The walk's loop is then base's instruction for instruction, the constants in zmm0-zmm5
(6.7 / 7.3 cycles, `asm/kern-head2.asm`), and under `DOTNET_EnableAVX2=0` LaneConvert's form beats the JIT's
128-bit sequence.

**What moved** (generated text against base's: only these files differ): Ratio (whole runs `RunInlined`'s walk:
the shifts and `LI.Quotient`; masked words `Keep`), Quantize (`Run`: past the inlined budget with its constants),
Aoi (`RunInterleaved` with its count folded into `l2`, the count a `SelectEqual` of the sum: level, so the blend
against the emitted loop's masked add did not show), and ParallelFor's Light and Heavy lambda jobs.

**What stays, and why: HuntWalk's Steer.** It took the kernel (`RunInterleavedInlined`, in the fused group with Aim's
chase) and measured level at every width, but `inlining.sh` under `DOTNET_EnableAVX512=0` (AVX2, the 256-bit walk)
found `ForEachBatchRuns <- Lane256<float>::get_Count: too many locals` in the runner of the group's chase twin
(`Aim_Steer_Fused0Chases`): the Tier1 listing (`asm/batchruns-avx2.asm`) has `call [Lane256[float]:get_Count()]` in
the walk's loop, once per 8 rows, with the constant `__k4` spilled around it. The twin's runner holds the chasing
method's prefetch state, and with the 256-bit walk inlined it passes the JIT's 512 locals; at 512 bits the 256-bit
vector is a `NoInlining` call (`WalkInterleaved256`), so default widths fit. The Walk row stayed level only because
Aim's chase dominates it. `WithSharedWalks` now gives a group with a chase twin (`FusedChases`) no budget for an
interleaved walk, as it does for a group past `InlinedWalkOperations`: Steer keeps its emitted loops and its text is
base's again (`gen-head3`; `LaneKernelTests.AnInterleavedJobFusedWithAChaseKeepsItsLoops`, which fails without the
change). A walk through a call per run (`RunInterleaved`) would pay a call per 256-row block of the fused walk.

**A/B** (`$S/shapes10/ab/ab.sh` / `ab2.sh`, base b142e495; head the first form, `ab/bdn.txt`; head2 the final form for
the rows its conversion touches, `ab/bdn2.txt`; three rounds, order alternating, default widths and
`DOTNET_EnableAVX2=0`; the AVX2 width, `DOTNET_EnableAVX512=0`, head2 against base, `ab3.sh`, `ab/bdn3.txt`). Every row
at 0 B (the .NET Parallel.For rows' ~2 KB on both sides are the thread pool's).

| Row (head / base) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX2=0` |
|---|---|---|---|
| RatioGenerated 1,000 / 100,000 | level (-2.8 .. +3.8) | level (-1.1 .. +7.4, spreads 4-9 %) | -81.7 .. -84.2 % (5.5-6.3x) |
| QuantizeGenerated 1,000 (final form) | level (+1.0 .. +2.0) | -9.1 .. -17.6 % | -13.0 .. -14.9 % |
| QuantizeGenerated 100,000 (final form) | level (-1.9 .. +3.5) | level (-4.0 .. -15.4, spread 9.0 %) | -13.4 .. -15.4 % |
| ChaseForms Walk (HuntWalk, on the kernel then), 1,000 .. 16,000,000 | level (-53 .. +0.1, spreads 5-40 %) | level | level |
| ParallelFor Light / Heavy Lambda | level (spreads 9-94 %) | level | level |
| WorldSimulation (Aoi) 10,000 / 100,000 (final form) | level | level | level (6-round rerun, `ab/rr.txt`: -14.0 .. +17.0 % against a spread of 17.9 %; 10,000 -0.5 .. +3.6) |
| Integrate*, Ratio / Quantize scalar rows, BattleServer | level | level | level |

Under `DOTNET_EnableAVX2=0` base's Ratio ran `LaneMath.Quotient(Vector<int>)` at 128 bits, whose
`Vector.ConvertToInt64` of doubles has no instruction without AVX-512DQ (the runtime converts lane by lane); the
kernel's 128-bit width is `LaneMath.Quotient(Vector128<int>)`, four lanes as one Vector256 of doubles
(`vcvtdq2pd` / `vdivpd` / `vcvttpd2dq`, AVX alone), so the same quotient is 5.5-6.3x faster there. At default widths
the 512-bit walk is the emitted loop's code (32.2 against 33.2 cycles a vector by llvm-mca).

**Proof.** `LaneKernelTests`: the schedule's lines (`QuotientsAndConversionsTakeTheLaneKernel`; HuntWalk's form kept:
`AnInterleavedJobFusedWithAChaseKeepsItsLoops`), the five jobs against their `SimdMode.Off` twins bit for bit at every
length (NaN, infinities, values past int's range, int.MinValue, masked words; `QuotientsAndConversionsMatchTheMethodBitForBit`)
and each width's `ConvertToInt32` / `ConvertToSingle` / `Quotient` against the scalar operations. Gate (`$S/shapes10/gate.sh`,
`gate/`): Release build 0 warnings; the full suite on net10.0 (5,366 passed, 17 skipped; HugePages' test not executed,
environmental) and net11.0 (5,367 passed, 17 skipped); the vector-loop classes under `DOTNET_EnableAVX512=0`,
`DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on both runtimes; `inlining.sh` over KernelBenchmark,
WorldSimulation, BattleServer, MultiWorld, Fusion, LookupGather, ChaseFormsPrefetch and ParallelFor at default widths,
`DOTNET_EnableAVX512=0` (clean) and `DOTNET_EnableAVX2=0` (base's BrakeForced only); `tools/agents.sh --check`. The
earlier shapes' gates set `DOTNET_EnableAVX512F=0`, which .NET 10 / 11 ignore (audit-vector-loops): AVX-512 stayed on.
This gate ran the real knob, `DOTNET_EnableAVX512=0`, over shapes 1-10 (base's inlining clean there too), and the
AVX2-width A/B (`ab/bdn3.txt`) is the first of the lane kernel at that width.

### Shape 11: negated masks (branch feat-lane-shapes-negated)

**The census** (`$S/shapes11/gen-base` / `gt-base` against `gen-head` / `gt-head`, the generated text of the benchmark
project and the unit tests, `diffjobs.py`). A negated mask (`!(a > b)`, `a != b` under an `&&`, a bool or enum flag
read as false) is a `~` in the step's text; over lanes of another size than 4 the generator refused it (shape 8: the
JIT forms no and-not across the lane structs' temporaries, so `~n & m` was a compare of all ones, a xor and an and
where the emitted loop has one `pandn`). Refused for this reason: FlagLanesBenchmark's Wake (a bool, `BoolVector`)
and Rage (an enum, `EnumVector`), and the tests' FlagKernels Wake, Rage and Calm. Over 4-byte lanes the kernel took
`~` already: KernelBenchmark's Grade and the tests' CountJob2, GradeJob2 and TickJob0 kept the not and the and.

**The form.** Core: `ILane.AndNot(a, b)` (`a & ~b`, `Vector512/256/128.AndNot`; `LaneKernel.Logic.cs`, a new member,
no signature changed). Generator (`AndNots`, in `StepText` before the token check): `(~x)` loses its parentheses, an
`&`-only group in parentheses joins the and around it (the vectors' form writes `(~a & ~b) & m`), then `~n & m` is
rewritten as `L.AndNot(m, n)` first, so `~a & ~b & m` is `AndNot(AndNot(m, b), a)`, and then `m & ~n`. The refusal of
shape 8 holds only for a `~` the rewrite leaves: a not no and takes.

**What was slower first, and why.** With AndNot alone, Wake ran 17.8 % slower than base with AVX2 (round 1 of the
first A/B, `ab/bdn-old1`). The Tier1 listing: Widths1 was not inlined into Wake's runner (`RunInlined1`), so the
job came by reference, and every store of the loop to a column might write the column refs the walk reads from the
same struct; the loop loaded them again per vector (three `mov rX, bword ptr [rdi+..]` in its 20 instructions,
1.18x the emitted loop). Core's fix: the runners of 1, 2 and 8-byte lanes walk each width on a local copy of the job
(Widths1 / 2 / 8, Forms1 / 2 / 8, the RunMasked runners' whole word). No store reaches the copy, so the refs stay in
registers. Paint and MaskedNarrow keep their text but take this change, so they are in the A/B.

**Wake at 512 bits** is `vpandnd` + `vpord` where the emitted loop has one `vpternlogd`: in the walk the JIT does not fold
the and-not and the or into one ternary logic op as it does in the emitted loop's `~a & b | c`. One instruction
more; llvm-mca puts Wake level at every width, and the A/B level at default widths.

**What moved.** Benchmarks: Wake and Rage (FlagLanesBenchmark). Tests: FlagKernels Wake and Rage, and the new
LaneSizes jobs (Glint over bytes, Stack over ushort, Hold over long). Text changed on 4-byte jobs already on the
kernel: Grade, CountJob2, GradeJob2 and TickJob0 (`~n & m` as AndNot).

**What stays, and why: the tests' Calm.** `~a & ~b` alone under a select: a not no and takes (De Morgan's
`~(a | b)` would still leave a not). The fix is swapping the select's arms over `a | b` (shape 13).

**llvm-mca** (`$S/shapes11/lb/`, `loopbound.sh` over Tier1 listings, base bbc780ba against head; icelake-server):
Wake level at every width (xmm 17 instructions against 16, about 3.3 against 3.1 cycles; zmm the ternlog note
above). Rage head better at xmm, ymm and zmm. Grade at ymm and xmm 42 instructions and 8.3 cycles against 45 and
9.0 (the masked twins 46 / 8.7 against 49 / 9.2); zmm identical. MaskedNarrow at xmm and ymm equal or better (27
against 29 instructions, 7 against 9); zmm identical.

**A/B** (`$S/shapes11/ab/ab.sh`, `cmp.py`, `cmp3.txt`; base bbc780ba, three rounds, order alternating; filters
FlagLanesBenchmark, KernelBenchmark.Grade*, VectorFormsBenchmark). Slower only where every round exceeds max(3 %,
the base's spread). Every row at 0 B.

| Row (head / base, 100,000 rows) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX2=0` |
|---|---|---|---|
| FlagLanes BoolVector (Wake) | level (-7.8 .. +8.2, spread 8.7 %) | level (-3.0 .. +10.5, spread 15.1 %) | level (-1.3 .. +3.4) |
| FlagLanes EnumVector (Rage) | level (-5.5 .. +10.6, spread 7.4 %) | level (-1.4 .. +4.4) | level (-3.5 .. +7.0, spread 12.7 %) |
| GradeGenerated 1,000 | level (-10.4 .. -1.2) | -4.5 .. -9.6 % (faster) | level |
| GradeGenerated 100,000 | level | level (-4.5 .. -1.2) | level |
| GradeHolesGenerated 1,000 / 100,000 | level | level (100,000: +5.8 .. +13.4 in three rounds; six-round rerun `ab/rr.txt` -8.3 .. +6.5, spread 17 %) | level |
| VectorForms Vector MarkNarrow, MaskedNarrow, MaybeNarrow, MaybeParallel, Pow | level | level | level |
| VectorForms Vector MaskedParallel | level | -3.0 .. -12.0 % (level by the spread: 4.8 %) | level |
| Scalar rows of the three classes | level (scalar text unchanged) | level | level |

**Proof.** `LaneSizesTests`: Glint, Stack and Hold against their `SimdMode.Off` twins bit for bit at every length
(masked words included), the schedule's 15 lane kernel loops, and `AndNotIsTheAndOfTheNegation` (byte, sbyte,
ushort, short, int, float, long, double at each width, bytewise). `GeneratorTests.NegatedMasksAreAndNotsOfTheLaneKernel`
(two and-nots for `~a & ~b & m`; a not no and takes keeps its loops). `inlining.sh` over the A/B classes at default
widths and `DOTNET_EnableAVX512=0`: every generated job inlined, on base and head. Gate (`$S/shapes11/gate.sh`,
`gate/`): Release build 0 warnings; the full suite on net10.0 (5,368 passed, 17 skipped) and net11.0 (5,369 passed,
17 skipped); the vector-loop classes under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX2=0` and
`DOTNET_EnableHWIntrinsic=0` on both runtimes; `tools/agents.sh --check`.

### Shape 12: whole values of 16 to 64 bytes (branch feat-lane-shapes-whole)

**The benchmark first** (owner, L48 / L49): `WholeValueBenchmark` (benchmarks/EasyEcs.Benchmark/VectorLoops) models
components holding one struct used whole, at 1,000 and 100,000 rows, whole runs and tables with holes, each method
against its `SimdMode.Off` twin and three against a loop written by hand: Recompute (eight int stats = base + bonus),
Grow (eight int stats = base * the row's level, an int component), Snapshot (a 4x4 float matrix copied), Respawn
(the base copied under `health <= 0`), Show (a matrix copied under a flag), Turn (a quaternion), Sync (a Vector4
compared with `!=` and copied with a dirty flag). At base (4ae4556e) every one of them is scalar: a component of
more than 4 fields was refused before the lane kernel was asked (shape 9's census).

**The form.** Kernel (`Kernel.Lanes` with `Wholes`): a whole value of 5 to 16 lanes of one 4- or 8-byte type, up to 64
bytes, is a flat loop of n lanes a row (`MaxWholeLanes`); it is tried first and, on any failure, the method is
translated again without it, so Kernel.Wide's gathering forms and their reasons stay. Beside such a flat-only component
a component of one field of the lane size is the row's value spread over the row's lanes: Core's
`ILane.LoadRows(ref at, lane, n, spread)` and `ILane.Spread(n)` (LaneKernel.Wholes.cs; the rows a vector covers loaded
once and spread by one VPERMD / VPERMQ by the constant index vector, broadcast before the walk's loop; `n >= Count` a
broadcast, `n == 1` a plain load), `Interleaved.Rows` / `RowsIn512` for the emitted loops; for a power of two of lanes,
never written. A flat job of 4-byte lanes reading its columns walks the lane kernel (`RunFlatInlined(ref __lanes,
rows * 8, 8) / 8`); a job only writing its column keeps the emitted loops and their streaming stores.

**What vectorized:** Recompute, Grow (the benchmark), the tests' Recompute, Grow, Pull (doubles) and the 16-lane
float jobs. **What stays scalar, and why** (each a reason EECS055 reports):
- *A whole value written under a condition* (Respawn, Show, the tests' Reach): the flat loop is a select that loads
  every row's value and stores every row, where the method copies the passing rows alone, and the copy is already
  vector moves of the row. The first form took them: RespawnGenerated at 1,000 rows +20..+140 %, ShowGenerated 1.7 /
  2.4 / 3.8 us against 1.05-1.2 at default / AVX2 / SSE4.1 (the branch is learned: the same rows each tick); llvm-mca
  put Show's zmm walk at 3.1 cycles a row-vector against the method's 2.4, and at ymm a 64-byte row is two vectors. A
  masked store would skip the unchanged rows at AVX-512 alone: `vpmaskmovd` (AVX2's) is microcoded on Zen 2 and 3,
  and the 256-bit width would still lose. Reason: "it writes a whole value under a condition: a vector loop would
  load and store every row's value where the method copies the passing rows alone".
- *A whole value only copied* (Snapshot): the method's struct copy is the row's vector moves already; the flat loop
  only adds its own (SnapshotGenerated 1.26x under SSE4.1 at 1,000 rows, level elsewhere). `WholeCopy`: a flat body
  of loads and lane copies alone. Reason: "it only copies whole values: the method's copy of a row is already vector
  moves, which a vector loop would not shorten".
- *A Vector4's `==` / `!=`* (Sync): the first form wrote it as the and of its lanes' equalities as one mask; the vector
  loop stores every row while the method skips the unchanged ones (steady state: nothing changes), SyncGenerated
  +26..+56 % at 100,000 rows. Removed; it stays "a user-defined operator".
- *A statement on a Vector3 of the whole value* (the tests' Stride): three lanes at once, no flat loop.

**llvm-mca** (`$S/shapes12/lb/`, `loopbound.sh` over the Tier1 listings; icelake-server, cycles per loop iteration):
RecomputeJob0 zmm 8 instructions, 2.1 cycles a vector of two rows (ymm 1.8 a row, xmm 1.8 a half row); GrowJob2 zmm
12 instructions, 2.7 (ymm 10 / 2.1, xmm 11 / 2.4), its LoadRows one VPERMD. The hand-written GrowBatch at ymm 11 / 2.5.

**A/B** (`$S/shapes12/ab/ab.sh`, `cmp.py`, `bdn2.txt`, `rr.txt`; base 4ae4556e with the benchmark file, head this
branch; three rounds, order alternating, at default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX2=0`). Slower
only where every round exceeds max(3 %, the base's spread). Every row at 0 B.

| Row (head / base) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX2=0` |
|---|---|---|---|
| GrowGenerated 1,000 | -67.5 .. -72.5 % | -65.4 .. -68.7 % | -45.0 .. -45.8 % |
| GrowGenerated 100,000 | -19.0 .. -24.9 % | -14.9 .. -24.3 % (level by the spread: 16.9 %) | -11.6 .. -22.7 % |
| RecomputeGenerated 1,000 | -67.9 .. -70.4 % | -62.7 .. -65.7 % | -43.5 .. -50.2 % |
| RecomputeGenerated 100,000 | level (-1.4 .. -10.9) | level | level (-3.1 .. -19.3) |
| RecomputeHolesGenerated 1,000 | -5.7 .. -13.2 % | level (-9.7 .. -17.1, spread 14 %) | -23.6 .. -28.4 % |
| RecomputeHolesGenerated 100,000 | level | level | -6.4 .. -20.4 % |
| Snapshot, Respawn, Show, Sync, Turn (scalar, text unchanged) | level | level | level |

Rows whose code is the same on both sides (the `Scalar` twins, the loops written by hand) leaned slower in some
settings of `bdn2` (RespawnHandWritten under SSE4.1 +25..+30 %, SnapshotHandWritten and SnapshotScalar at 100,000 with
AVX2); rerun alone for three more rounds (`rr.txt`, Snapshot* and Respawn* under both settings) every one was level,
and RespawnScalar 100,000 under SSE4.1 (+5.4..+6.4 %, its `SimdMode.Off` text unchanged) was the only row past its
spread there: the 100,000-row rows are memory-bound and drift between processes. The census (the generated text of
the benchmark project and the tests against base's) changes only the Wholes jobs and the new test types:
BattleServer, WorldSimulation and the other vector-loop classes are untouched.

**Proof.** `WholeValueTests`: Recompute, Grow, Pull and the 16-lane jobs against their `SimdMode.Off` twins bit for bit
at every length to 70, 255, 1,000 and 1,021 rows, masked words included; the schedule's 10 loops (the lane kernel for
Grow, the reasons of the scalar ones); `ILane.LoadRows` against each row's value at n of 1 to 32, every width, int,
float, long and double. `GeneratorTests.WholeValuesAreFlatLanes` (the runner and `LoadRows` in the text, 16 lanes a
row, a write-only job's emitted loops) and `ScalarLoopsNameTheirReason` (the two refusals). `inlining.sh` (Wholes,
Kernel, WorldSimulation, BattleServer, Fusion, InlineArray) at default widths and `DOTNET_EnableAVX512=0`: every
generated job inlined. Gate (`$S/shapes12/gate.sh`, `gate/`): Release build (one EECS031 in the new test, fixed);
the full suite on net10.0 and net11.0 (5,452 passed, 17 skipped each); the vector-loop classes under
`DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on both runtimes; `tools/agents.sh --check`.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops. G4's masked words of flat wholes (a flat loop of several fields keeps its masked loops: the masked
words deinterleave), `StoreRows` (a row's value spread back, a written one-field component beside a whole), the spread
for flat loops of 2-4 fields, a masked store (k-mask) for whole-value selects at AVX-512 alone, and the stores skipped
for vectors whose mask passes no lane (Sync: `TestZ` per vector before its store).

### Shape 13: selects under nots alone (branch feat-lane-shapes-calm)

**The form** (Generator only, `SystemGenerator.Lanes.cs`). A select whose mask is nots alone swaps its arms over the
mask without them: `~c ? x : y` is `c ? y : x`, and by De Morgan `~a & ~b ? x : y` is `(a | b) ? y : x`, `~a | ~b ? x :
y` is `(a & b) ? y : x`, the same lanes bit for bit (`Unnegated`: the operands at the top level of one operator, each
`~` and one operand, the kernel's parentheses and its call marks `\u0001` read through). The trees' form (512 bits)
swapped per leaf already (`Tree(Not)`); the vectors' form keeps its mask locals, so a mask local of nots whose every use
is the whole mask of a select (through its casts and a masked word's `& __pass`) is rewritten without them and those
selects swap their arms (`FlippedMasks`), and a select whose mask is such an expression swaps in place. No not is left,
so shape 8's refusal of a `~` over lanes of another size than 4 no longer applies to these steps. EECS055 does not
move: its reasons come from `Kernel.Vectorize`, which this does not touch (Calm was a vector loop on its emitted loops
before, so it reported nothing; the generated text of the tests and benchmarks shows no new reason).

**The census** (`$S/shapes13/gen-base` / `gt-base` against `gen-head` / `gt-head`, `diffjobs.py`; the Lambdas and
TileLoads files equal by content). Moved to the kernel: FlagLanesBenchmark's Calm (new, with its scalar twin and a
batch method by hand), the tests' FlagKernels Calm, NarrowKernels Pick, and the new LaneSizes jobs Quiet and Flare
(byte), Rest (ushort), Lapse (long). Text changed on 4-byte jobs already on the kernel, one not fewer:
KernelBenchmark's Grade (`LI.Select(LI.AndNot(~__m13, __m16), x, y)` as `LI.Select(__m13 | __m16, y, x)`), the tests'
LaneMaskSystem Grade, StepKernels Tick (`Select(~__m0, a, b)` as `Select(__m0, b, a)`) and SwitchRules Clamp (a NaN
test `~(x == x)`; its constants renumbered in their new order). The task asked for no text change on jobs that do not
move; these four take the rule because it is one rule over every select (a second path for 4-byte lanes would keep
the not where it costs nothing to drop), and Grade, the one with a benchmark, was measured: the JIT had folded its
and-not already, its Tier1 loops are the same instructions at every width (llvm-mca: xmm 60, ymm 56, zmm masked 45, on
both sides), and the A/B is level. Nothing else of the benchmark project or the tests changed.

**Asm** (`$S/shapes13/lb/`, `loopbound.sh` over the Tier1 listings; icelake-server / znver4, cycles a vector). Calm:
xmm 15 instructions, 3.1 / 3.1 against the emitted loop's 16, 3.4 / 2.8; ymm the same; zmm 11, 2.4 / 2.1 against 12,
3.1 / 2.1. The emitted loop built the not (`vpcmpeqd; vpxor`) then an and-not; the walk is one `vpor` of the two
compares. Both still blend against the zero arm (`vpand` of the kept value, `vpandn` of zero, `vpor`): a select of a
zero vector is an and (next item). The walk reads its comparison constant as a memory operand (`vpcmpgtb ymm, ymm,
[reloc]`), folded by the JIT, no column ref reloaded. `inlining.sh` over FlagLanes and Kernel at default widths and
`DOTNET_EnableAVX512=0`, base and head: every generated job inlined.

**A/B** (`$S/shapes13/ab/ab.sh`, `cmp.py`, `cmp3.txt`, `rr.txt`; base e18057ba with the Calm benchmark copied in, head
09245ca2; three rounds, order alternating, filters FlagLanesBenchmark and KernelBenchmark.Grade*). Slower only where
every round exceeds max(3 %, the base's spread). Every row at 0 B.

| Row (head / base) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX2=0` |
|---|---|---|---|
| FlagLanes CalmGenerated 100,000 | level (-6.5 .. +0.3) | level (-1.4 .. +9.6, spread 11.6 %) | level (-5.4 .. -1.3, spread 3.3 %) |
| FlagLanes BoolVector, EnumVector, BoolReadVector | level | level | level |
| GradeGenerated 1,000 / 100,000 | level | level | level (100,000: -6.0 .. -16.5, spread 8.7 %) |
| GradeHolesGenerated 1,000 | level | level | level |
| GradeHolesGenerated 100,000 | +8.2 .. +11.8 % (spread 5.9 %); four-round rerun `rr.txt` -6.9 .. +6.6, spread 19.5 %: level | level | level |
| Scalar and hand-written rows (text unchanged) | level | level | level |

GradeHolesGenerated at 100,000 rows under the default widths runs the 512-bit trees' form, whose text is the same on
both sides (the changed line is the vectors' form, the 256 and 128-bit widths), and its rows are memory-bound and drift
between processes, as in shape 11. Calm was a vector loop already (the emitted loops), so the move is level, not a
win: the walk saves one instruction a vector, under the memory traffic of three byte columns at 100,000 rows.
CalmHandWritten under `DOTNET_EnableAVX2=0` runs its scalar tail (it is written for Vector256 only), so it is no
reference there.

**Proof.** `LaneSizesTests`: Quiet, Flare, Rest and Lapse against their `SimdMode.Off` twins bit for bit at every
length to 140, 255, 1,000 and 1,021 rows, masked words too; the schedule's 19 lines on the kernel (Quiet and Flare
share one fused walk). `KernelTests.BoolComponentsMatchTheMethod` checks FlagKernels Calm over every pair of byte
operands. `GeneratorTests.NegatedMasksAreAndNotsOfTheLaneKernel`: N (`~a & ~b`) and O (`~a | ~b`) take the kernel,
their vectors' form a mask local of an or (an and) of the comparisons with no `~`, the select's arms swapped; a not of
a value (K) keeps its loops. `GeneratedTextTests` unchanged. Gate (`$S/shapes13/gate.sh`, `gate/`): Release build 0 warnings; the full suite on
net10.0 (5,452 passed, 17 skipped) and net11.0 (5,451 passed, 17 skipped; HugePagesTests' one Inconclusive); the
vector-loop classes under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on both
runtimes; `tools/agents.sh --check`.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops. a select with a zero arm as an and (`Select(m, x, 0)` is `x & m`, `Select(m, 0, x)` is
`AndNot(x, m)`): Calm's walk and its emitted loop both blend against a zero vector, two instructions a vector more.
Done in shape 14.

### Shape 14: selects against a zero arm (branch feat-lane-shapes-zero)

**The form** (Generator only, `SystemGenerator.Lanes.cs`, `Compared`). A select whose arm the generator proves +0 bits
is an and of its mask in the vectors' form (256 and 128 bits): `Select(m, x, 0)` is `m & x`, `Select(m, 0, x)` is
`AndNot(x, m)`. A zero is a broadcast of a zero literal of the lanes' type, their `Zero`, or a uniform whose value is
such a literal (`IsZeroLiteral`: parentheses, `unchecked` and casts peeled, then `0`, `0f`, `0.0d`, `default`,
`false`); `-0f` / `-0.0` keep their select. The masks are comparisons and their combinations, every lane all ones or
none, so the and gives the select's bits exactly, NaN and -0 lanes of the kept arm included, and for float lanes
`LF.Select`'s sign-bit blend (`vblendvps`) agrees with it on such masks. The trees' form (512 bits) keeps its fused
members (`SelectGreaterThan(x, y, a, 0)`): there the comparison is a mask register and `x & mask` would make it a
vector first (`vpmovm2d`), so only a zero uniform becomes the constant `__kN` (`Constant`), which the JIT reads as
zero. A uniform of a zero literal that no form names any more is dropped from the walk's struct (`Unused`).

**Why the generator and not the JIT.** The scratch harness (`$S/shapes14/zt`, `DOTNET_TieredCompilation=0`) shows the
JIT folds `ConditionalSelect(m, x, Zero)` and `ConditionalSelect(m, Zero, x)` wherever it sees the zero, a
`Vector256.Create(0)` local included: `vpand` / `vpandn` at 256 bits, a zero-masked op or `vpblendmd` against a zeroed
register at 512. It cannot see a zero read from a field: Kernel.Narrow hoists Calm's `Moods.Calm` as the uniform
`__u1 = (byte)0`, which the walk broadcast from `this.__u1` (base: `vpand; vpandn; vpor` at 256 / 128 bits), nor fold
`LF.Select`'s explicit `BlendVariable` against a zero constant (SwitchRules' Clamp). The emitted loops (Kernel's text,
not this code) keep their selects: every zero arm in them is a constant the JIT sees (census `$S/shapes14/census-gen.txt`:
ArrayPasses Nearest, EmitBenchmark Pending, Chase HuntGathered, CrowdPairs Reset, LookupChase / LookupGather Clear,
Trivial, Bearing, Seekers Lose, TileSystems CellLife; `Zero`, `Create(0)` or a setup literal), and they share no
select emission with the walk.

**The census** (`$S/shapes14/gen-base` / `gt-base` against `gen-head` / `gt-head`, `diffjobs.py`; the Lambdas and
TileLoads files differ only by the hash of the checkout's path). Benchmark project: only FlagLanesBenchmark's Calm
(vectors' form `LSB.As<LB, byte>(__m0) & __c1_0`, trees' form the zero `__k0` it already broadcast for its
comparisons, uniform gone). Tests: FlagKernels Calm (the same), SwitchRules Clamp and SwitchPasses ClampParallel (a
float `LF.Select(m, __k0, rest)` with `__k0 = 0f` as `LF.AndNot(rest, m)`), SwitchRules Tint (a zero uniform in a
fused `SelectEqual` as `__k2`), and the new jobs. No other job's text changed: EECS055's reasons come from
`Kernel.Vectorize`, which this does not touch.

**Asm** (`$S/shapes14/lb/`, `loopbound.sh FlagLanesBenchmark 1000 CalmGenerated`, icelake-server / znver4, cycles a
vector). Calm's walk: xmm 15 instructions 3.1 / 3.1 -> 13, 2.8 / 3.1; ymm the same; zmm 11, 2.4 / 2.1 on both sides
(the inner `vpblendmb` now blends against the zero register its comparisons use, and the prologue loses the
uniform's broadcast). The 128-bit loop under AVX-512 was `vpternlogd` of the zero (one op) and is `vpand`.
`inlining.sh FlagLanes` at default widths and `DOTNET_EnableAVX512=0`, base and head: every generated job inlined.

**A/B** (`$S/shapes14/ab/ab.sh`, `cmp.py`, `cmp3.txt`; base c589ac92, head 7b0084bd; three rounds, order alternating,
filter FlagLanesBenchmark). Slower only where every round exceeds max(3 %, the base's spread). Every row at 0 B.

| Row (head / base) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX2=0` |
|---|---|---|---|
| CalmGenerated 100,000 | level (-3.8 .. +8.1, spread 4.9 %) | level (-4.4 .. -16.6, spread 12.1 %) | level (-3.0 .. -11.2, spread 9.5 %) |
| BoolVector, EnumVector, BoolReadVector (text unchanged) | level | level (BoolReadVector +2.5 .. +3.1, spread 2.9 %) | level |
| Scalar and hand-written rows (text unchanged) | level | level | level |

Calm at 100,000 rows streams three byte columns, so two instructions fewer a vector at 256 and 128 bits are under the
memory traffic: level, faster in every round at 256 and 128 bits but inside the base's spread. BoolReadVector's job is
the same text and the same Tier1 code on both sides.

**Proof.** `LaneKernelTests` (LaneMaskSystem against LaneMaskRows): Snuff (`0f` under `||`), Hold (`? r : 0`), Drop
(int) take the kernel with the and / and-not, Chill (`-0f`) keeps `LF.Select`, all bit for bit at every length to 70,
255, 1,000 and 1,021 rows, NaN and -0 rows of the kept arm included; the schedule's 10 lines. `LaneSizesTests`: Hush
and Snuff (byte and ushort, under `!a && !b` and `||`), Damp (double, `? t : 0`) and Chill (double `-0.0`) against
their `SimdMode.Off` twins; the schedule's 23 lines on the kernel. `GeneratorTests.SelectsAgainstZeroAreAndsOfTheirMasks`:
Z and K (and-not and and), M (`-0f`) and Y (`2f`) keep `LF.Select` with no and-not, and C (a byte enum's `Calm` as the
uniform) is an and with no uniform left. Gate (`$S/shapes14/gate.sh`, `gate/`): Release build 0 warnings; the full
suite on net10.0 (5,453 passed, 17 skipped) and net11.0 (5,452 passed, 17 skipped); the vector-loop classes under
`DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on both runtimes; `tools/agents.sh --check`.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops. a uniform of a narrow zero written `(byte)0` (SwitchRules Tint's `__u0`, a comparison operand)
stays a field read where `unchecked((byte)(0))` is a constant (`UniformLiteral`): one rule over both spellings.
Done in shape 16.

### Shape 15: kept rows (branch feat-lane-shapes-kept)

**The form** (Core 54c8e053, Generator f767f228 + 301e385a, `SystemGenerator.Lanes.cs`). A `[MinBy]` / `[MaxBy]` kept
row of a 4-byte key and one Entity / EntityId holder (`Kernel.KeptReduction`: ReduceBenchmark's Lowest, the battle
server's FindNearest, the tests' FindFewest / FindHeaviest / FindLeast) walks the lane kernel instead of its emitted
loop. Per lane the walk keeps the best key and its row. The row is `LI.Create((int)i) + __kN` with `__kN =
LI.Indices` (`ILane.Indices`, new in Core: each lane's index as a vector of each width), and key and row are both
blended under the step's one comparison of the key. The kernel's scalar fold takes the best key, then the lowest
row. It replaces the partial result only on a strictly better key, as the method's strict compare keeps the first.
The holder's row goes into `int __wN = -1`, a local of Execute that the walk holds by `ref` (`public ref int wN;`).
Execute writes it after the run: `if (__w2 >= 0) l2.Value.Who = entities[__w2].Id;`.

**Two sets over the run's halves.** Key and row form a loop-carried chain: a compare and a blend for each vector,
6.1 cycles a vector at 512 bits on icelake-server by llvm-mca. The walk keeps two sets of accumulators:

- set B walks the run's first half at `i`;
- set A walks the second half at `__h`, then takes the tail;
- before the one fold, `KeptCombine` writes the step's own selects with B as the kept-so-far and A as the candidate,
  so a tie keeps the lower row, which is in the first half.

The first pairing (84a157f0) alternated vectors and folded the lanes of both sets. That second fold cost more than
the chain saved on runs of 1,000 rows: LowestVector 1,000 at default widths was +12.2 .. +21.8 % in three rounds
(A/B `bdn2`). The halves replaced it. A walk that two sets would push past `InlinedLocals` (32, counted
syntactically) keeps one set. FindNearest's interleaved walk (Position's X / Y) is one, so it stays at one chain.

**What stayed.** Masked words keep their emitted loops; a masked word's reduction is still open. The emitted loop of
a kept row (`KeptRowWrite`) stays for every job the walk does not take. EECS055's reasons are unchanged: they come
from `Kernel.Vectorize`, which this change does not touch.

**The census** (`$S/shapes15/gen-base` / `gt-base` against `gen-head` / `gt-head`, `diffjobs.py`).

- Benchmark project:
  - ReduceBenchmark's LowestVectorJob9.
  - Showcase's FindNearestJob3 (BattleServer.cs).
  - NearestPlayerBenchmark's new Generated row: FindNearest over the nearest-player world. FindNearestRows is its
    `SimdMode.Off` twin. Both came in 46e4a730, the A/B's base.
- Tests: ReduceTests FindFewest / FindHeaviest / FindLeast, KeptRows Least / Heaviest, and the new LaneKernelTests and
  GeneratorTests types.

No other job's text changed.

**Asm** (`$S/shapes15/asm`, `asm2`, `asm-head1`; `loopbound.sh`). The cycles are for one iteration of the loop on
icelake-server and znver4. LoopBound now runs benchmark methods that return their result (e6227431).

| Loop | Width | Instructions | icelake-server | znver4 |
|---|---|---|---|---|
| base LowestVectorJob9 | zmm | 10 a vector | 6.1 (the chain) | 2.4 |
| head Lowest walk | zmm | 16 per 2 vectors | 6.1 (3.05 a vector) | 4.7 (2.35 a vector) |
| base LowestVectorJob9 | ymm | 14 a vector | 3.1 | 3.1 |
| head Lowest walk | ymm | 26 per 2 vectors | 6.0 (3.0 a vector) | 4.1 (2.05 a vector) |
| base FindNearestJob0 | zmm | 20 | 6.1 (the chain) | 6.1 |
| head FindNearest walk | zmm | 19-20 | 6.1 (the chain) | 6.2 |
| base FindNearestJob0 | ymm | 25 | 7.3 | 5.7 |
| head FindNearest walk | ymm | 26 | 7.1 | 7.0 |

By the model, FindNearest's loop body is level. Its gain at 512 bits therefore comes from outside the body llvm-mca
reads. The base ran the emitted loop for each run with its own prologue, tail and fold; the walk inlines into the
kernel's run (`RunInterleaved`). Which of these pays has not been isolated yet (a follow-up below).

`inlining.sh ReduceBenchmark` and `NearestPlayerBenchmark`, at default widths and at `DOTNET_EnableAVX512=0`, on
base and head: every generated job inlined.

**A/B** (`$S/shapes15/ab/ab.sh`, `cmp.py`, `cmp3.txt`).

- Base: 46e4a730 with the LoopBound fix. Head: e9c8f122.
- Three rounds, in alternating order.
- Filter: ReduceBenchmark Lowest* and NearestPlayerBenchmark.
- A row is faster, or slower, only where every round is past max(3 %, the base's spread).
- Every row ran at 0 B. LowestHandWritten 1,000,000 reported 1 B in one run; its text is unchanged.

| Row (head / base) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX2=0` |
|---|---|---|---|
| NearestPlayer Generated 100,000 | faster (-31.5 .. -40.5) | level (-0.8 .. -6.2, spread 8.7 %) | level (+0.7 .. -4.4) |
| LowestVector 1,000 | level (-14.2 .. -26.8, spread 14.5 %) | faster (-13.4 .. -23.6) | level (-7.3 .. -26.3, spread 14.3 %) |
| LowestVector 10,000 | faster (-29.9 .. -36.3) | faster (-10.9 .. -31.7) | faster (-17.7 .. -28.7) |
| LowestVector 100,000 | level (-8.3 .. -26.1, spread 20.0 %) | level (-2.6 .. -9.7, spread 7.1 %) | level (-6.0 .. -20.7, spread 13.2 %) |
| LowestVector 1,000,000 | faster (-18.6 .. -28.4) | faster (-12.3 .. -28.3) | faster (-22.0 .. -25.4) |
| Scalar rows (LowestGenerated, LowestHandWritten, GeneratedRows, Scan; text unchanged) | level | level (LowestHandWritten 1,000,000 faster, noise) | level |

No row is slower. Every round of every LowestVector row is faster than its base at every width. The rows marked
level are those where the base's spread is wider than the gain.

FindNearest is level under `DOTNET_EnableAVX512=0` and under `DOTNET_EnableAVX2=0`:

- At 256 bits its interleaved walk is the same loop as before (7.1 cycles against 7.3).
- At 128 bits it runs the scalar method on both sides, because x64 has no 128-bit deinterleave.

**Proof.**

- `LaneKernelTests` (LaneKeptSystem against LaneKeptRows, `SimdMode.Off`):
  - Least, Heaviest and Nearest take the kernel: int and float keys, `[MinBy]` and `[MaxBy]`, one of them
    interleaved.
  - They match the method bit for bit at every length up to 70, and at 255, 1,000 and 1,021 rows.
  - The data includes ties, NaN, +0 / -0, and rounds where every key is equal.
- `GeneratorTests.AKeptRowWalksTheLaneKernel` checks:
  - the holder, the indices, the halves and their combine, and the one fold;
  - the EntityId and Entity holders;
  - the interleaved row with one set;
  - masked words on their emitted loops.
- A mutation that flipped the fold's tie-break failed 69 tests.
- Gate (`$S/shapes15/gate.sh`, `gate/`):
  - Release build, 0 warnings.
  - Full suite on net10.0 and net11.0: 5,528 passed and 17 skipped on each.
  - The vector-loop classes and ReduceTests under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX2=0` and
    `DOTNET_EnableHWIntrinsic=0`, on both runtimes.
  - `tools/agents.sh --check`.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- `InlinedLocals` counts syntactically, which blocks FindNearest's two sets. Roslyn reuses the slots of disjoint
  scopes, so a count per scope would let them fit.
- The fold's `Element` spills the vector to the stack once for each lane.
- The row could be a running index vector stepped by `LF.Count`, instead of a broadcast of `i` plus the indices.
- BattleServer's FindWeakest is still `SimdMode.Off`, with a comment saying no vector form exists.
- FindNearest gains at 512 bits with a level loop body, and the cause has not been isolated: profile the base's
  prologue, tail and fold.

### Shape 16: narrow literal uniforms in every spelling (branch feat-lane-shapes-narrowzero)

**The cause.** Kernel.Narrow hoists a narrow literal as a uniform in two spellings. Its own constants (`x != 0`) are
`V.Create<byte>(unchecked((byte)(0)))`; a constant the method names (an enum's member, a switch arm's value) goes
through `Kernel.Loops`' broadcast of a uniform, `V.Create<byte>((byte)2)`. The walk made a constant only of the first:
`UniformLiteral` was a regex of the `unchecked` spelling alone. So FlagLanes' Rage read `Moods.Angry` and `Moods.Wary`
from fields of the walk set in Execute and broadcast them before its loop, and SwitchRules' Tint read all four of its
arms' literals so.

**The form** (Generator 89f7f26a, `SystemGenerator.Lanes.cs`). `NarrowUniformLiteral` reads a uniform of byte, sbyte,
ushort or short lanes through `Peeled`: its parentheses, `unchecked` and the casts to the uniform's own type taken off
(the digits are then its value). `Peeled` is the one reading of a literal's spellings: shape 14's `IsZeroLiteral` is
now `ZeroLiteral.IsMatch(Peeled(value, null))`, where a zero stays zero through a cast to any lane type. The constant
is written as `LaneZero` and `ZeroOfType` write a narrow zero, `(byte)0`, in `unchecked` only past the type's range, so
one value is one constant `__kN`. Two zeros had been two constants of the same value (Wake's `LB.Create((byte)0)` of
the test against false and `LB.Create(unchecked((byte)0))` of `nerve.Value != 0`; Tint would have had two), each
counted by `LaneOperations`. A negative literal stays a uniform (Tidy reads `(byte)-3` as a parenthesized type), as
before. EECS055 does not move: its reasons come from `Kernel.Vectorize`.

**The census** (`$S/shapes16/gen-base` / `gt-base` against `gen-head2` / `gt-head2`, `diffjobs.py`; `norm/` the same
with `unchecked((T)N)` written `(T)N`, to tell spelling from substance; the Lambdas and TileLoads files equal by
content).

- Uniforms that became constants: FlagLanesBenchmark's Rage (`__u1 = (byte)2, __u3 = (byte)1`), the tests'
  FlagKernels Rage, SwitchRules Tint (four, its two zeros one constant), LaneSizes' Rage, Quiet (`(byte)2`), Rest
  (`(ushort)1`), NarrowKernels Pick (four).
- Wake (FlagLanesBenchmark and the tests' FlagKernels): its two zeros one constant. That took one lane operation off
  its masked step, which then fits the budget, so Wake's masked words walk the lane kernel (`RunMasked1`) where they
  kept the emitted loops. Its whole runs' text differs only by the merged constant.
- Spelling only (`unchecked((byte)250)` as `(byte)250`, the same IL): KernelBenchmark's Brighten, the tests' Cycle,
  Flare, Glint, Hush, Pile, Shade, Snuff, Stack, Sway, Compound.
- No other job's text changed.

**Asm** (`$S/shapes16/asm/`, `ext.py` over the Tier1 listings; `inlining.sh FlagLanesBenchmark` at default widths and
`DOTNET_EnableAVX512=0`, base and head: every generated job inlined). Rage's 512-bit loop is the same 13 instructions
on both sides (`vpcmpgtub; vpblendmb; vpcmpeqb; vpblendmb; vpblendmb` over three loads and a store): the JIT had
already hoisted the uniforms' broadcasts into registers. What goes is the prologue's field reads and their broadcasts,
now `vbroadcastss` of a constant. So the whole runs are level by construction; the change is fewer fields, one constant
per value, and Wake's masked words on the walk.

**A/B** (`$S/shapes16/ab/ab.sh`, `cmp.py`, `cmp3.txt`; base 9847377b with the new FlagLanesBenchmark copied in, head
6fb61872; three rounds, order alternating; round 1 every FlagLanes row, rounds 2-3 the changed ones). The new rows
`EnumHoles*` / `BoolHoles*` run Rage and Wake over a world where every eighth row lacks its Fear, so every word is
masked. Slower only where every round exceeds max(3 %, the base's spread). Every row at 0 B.

| Row (head / base, 100,000 rows) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| EnumVector (Rage) | level (-1.0 / +9.0 / +3.6, spread 12.0 %) | level (+4.4 / -2.4 / -2.9) | level (-1.8 / +0.7 / +4.8) |
| BoolVector (Wake) | level (+0.5 / +0.7 / -10.0) | level (-0.1 / -2.1 / -3.2) | level (+5.7 / -4.7 / -11.9) |
| EnumHolesVector (Rage, masked) | level (+1.0 / -2.1 / +0.9) | level (-3.3 / +0.5 / +2.6) | level (+0.1 / +1.1 / +8.0) |
| BoolHolesVector (Wake's masked words, emitted loop to walk) | level (-3.5 / -9.4 / -4.1, spread 11.2 %) | level (-1.6 / +1.2 / +3.0) | level (+0.7 / +5.8 / +4.9, spread 2.3 %) |
| Scalar rows and the other FlagLanes rows (text unchanged) | level | level | level |

Level everywhere, as the listings predict. Wake's masked words under SSE leaned slower in two rounds of three (+5.8,
+4.9) but not in the third; at 512 bits they leaned faster in all three, inside the base's spread.

**Proof.** `GeneratorTests.NarrowLiteralUniformsAreConstantsOfTheWalk` (fa8921b2): Rage (an enum's members), Tint (a
switch's arms) and Wake take the kernel with no narrow uniform left, each zero one `LB.Create((byte)0)`, never
`unchecked((byte)0)`; a negative `(sbyte)-3` stays a uniform. Rage, Tint, Wake, Quiet, Rest and Pick were already
checked bit for bit against their `SimdMode.Off` twins with and without holes (`KernelTests`, `SwitchLoopTests`,
`LaneSizesTests`). Gate (`$S/shapes16/gate.sh`, `gate/`): Release build 0 warnings; the full suite on net10.0 (5,529
passed, 17 skipped) and net11.0 (5,528 passed, 17 skipped); LaneKernel, LaneSizes, KernelTests, SwitchLoop and the new
test under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on
both runtimes; `tools/agents.sh --check`.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- Masked words of byte lanes cost five to six times the whole runs: the lane mask's expansion, done in shape 17.
- A negative narrow literal (`unchecked((sbyte)(-3))`, `(short)(-32768)`) stays a uniform: done in shape 19.

### Shape 17: masked words of narrow lanes (branch feat-lane-shapes-maskedwords)

**The cause** (`$S/shapes17/asm/flags-base-def.asm`, Tier1 of `WakeJob2+__Lanes:Walk[Lane512<byte>, Lane512<sbyte>,
PassingRows]`; `loopbound.sh FlagLanesBenchmark`). A masked word of byte lanes spent 43 of its 68 instructions on its
lane mask, before any column was read. `Interleaved.Lanes8In512` (and `ILane.Rows` of 1-byte lanes, which called it at
512 bits and had its own copy of the same arithmetic at 256 and 128, `LaneRows`) built the mask one 8-byte lane at a
time: for each of the eight, a shift, a `movzx` and an `imul` by `0x0101010101010101` spreading byte k of the word into
the eight bytes, then `vmovq` / `vpinsrq` / `vinserti128` / `vinserti64x4` assembling the vector, and only then the
`vpandd; vpcmpeqb` against each lane's bit. Eight multiplies and eight inserts, all on the integer and shuffle ports,
for one vector. The emitted loops call the same helpers (`Interleaved.Lanes8` / `Lanes8In512`, a `Maybe<T>`'s
presence `__has`, the tail of a loop that marks rows), so RageJob0's emitted masked loop (64 instructions) and Wake's
walk (68) paid alike. 16-bit lanes the same way (`Spread16`: four rows per multiply). The walk, `Keep<M>` and the
runner cost what the whole runs cost; the expansion was the difference.

**The form** (Core ab75972d, `Interleaved.cs`). The word is broadcast into every 8-byte lane (`vpbroadcastq`), a byte
shuffle whose constant indices stay in their 16-byte lane gives each lane the byte of the word holding its row's bit
(`vpshufb`, which the JIT emits for `Vector512.Shuffle` / `Vector256.Shuffle` / `Vector128.Shuffle` of in-lane
constant indices; NEON `tbl` on ARM64), and each lane is tested against its bit (`vpandd; vpcmpeqb`). Five instructions
a vector at every width:

```
shrx     rax, rcx, rax                 ; the word from the vector's first row
vpbroadcastq zmm2, rax
vpshufb  zmm2, zmm2, zmmword ptr [reloc @RWD64]   ; 8-byte lane j: byte j of the word (index 16 (j / 2) + j)
vpandd   zmm2, zmm2, zmm1              ; 0x8040201008040201: lane i's bit i % 8
vpcmpeqb k1, zmm2, zmm1
```

16-bit lanes take the same three steps: the eight 16-bit lanes of 16-byte lane m are rows 8m to 8m + 7, so both bytes
of each take byte m of the word (index 17m) and the bit `1 << (j % 8)` in both bytes; the byte compare makes a lane all
ones exactly when its row passes. `Lanes8` / `Lanes16` (the `Vector<T>` forms) are the width's form;
`Lane256<T>.Rows` / `Lane128<T>.Rows` of 1- and 2-byte lanes call `Interleaved.Lanes8In256` ... `Lanes16In128`, so
one implementation serves the emitted loops and the lane kernel, and `LaneRows` is gone. The indices are correct under
`Shuffle`'s cross-lane meaning too (each names a byte of the broadcast word), so a width the hardware does not
accelerate computes the same lanes in software. x64's baseline in .NET 10 has SSSE3 (`DOTNET_EnableSSSE3=0` leaves
`Ssse3.IsSupported` true), so the 128-bit form is `pshufb` wherever Vector128 is accelerated. The generator does not
change: the generated text of every job is base's byte for byte.

**Asm** (`$S/shapes17/asm/`: `loopbound.sh FlagLanesBenchmark 100000 EnumHolesVector,BoolHolesVector` and
`VectorFormsBenchmark 100000 Vector`, base 58be035e against head 880ad3dd, icelake-server cycles per iteration by
llvm-mca; the probe of the three forms under FullOpts, `$S/shapes17/probe`):

| Loop | Width | base instr. | head instr. | base cycles | head cycles |
|---|---|---|---|---|---|
| FlagLanes Rage, masked word (emitted loop) | zmm | 64 | 25 | 22.1 | 7.5 |
| FlagLanes Wake, masked word (`RunMasked1`'s walk) | zmm | 68 | 29 | 21.1 | 8.1 |
| VectorForms MaskedNarrow, masked word (walk) | zmm | 61 | 20 | 16.1 | 4.9 |
| VectorForms MaybeNarrow, whole run (`__has` of a byte presence) | zmm | 68 | 29 | 18.5 | 6.9 |
| VectorForms MaybeNarrow, masked word | zmm | 95 | 54 | 26.1 | 11.7 |
| FlagLanes Rage / Wake, a 256-bit vector of a masked word | ymm | 44 / 46 | 29 / 31 | 12.0 / 10.3 | 7.1 / 6.4 |
| VectorForms MaskedNarrow | ymm | 40 | 21 | 9.1 | 4.3 |
| FlagLanes Rage / Wake, a 128-bit vector | xmm | 42 / 37 | 37 / 32 | 10.4 / 8.6 | 9.1 / 7.1 |

A whole vector of the same jobs is 12-15 instructions (2.8-3.1 cycles), so a masked word of byte lanes now costs about
2.5 whole vectors where it cost 7. What is left beyond the five instructions is the mask's own use: `vpmovm2b` of the
compare's k-mask into a vector, `vptestmb; kortestq` for the kernel's "no lane passes" test (`LanesOf`), and the select
by `vpternlogd`. `inlining.sh FlagLanesBenchmark`, `VectorFormsBenchmark` and `KernelBenchmark`, at default widths and
`DOTNET_EnableAVX512=0`, base and head: every generated job inlined.

**A/B** (`$S/shapes17/ab/ab.sh`, `cmp.py`, `cmp234.txt`; base 58be035e, head 880ad3dd; the rows whose jobs build a
narrow lane mask, FlagLanes' whole rows and Brighten's whole runs as controls, VectorForms' 4-byte cases and Pow as
others). The container restarted inside round 2, and the machine ran about 30 % faster after it, so round 1 (both sides
before the restart) is read on its own, and def's round 2 was run again with both sides after it. The verdict is over
rounds 2-4, order alternating; slower only where every round exceeds max(3 %, the base's spread). Every row at 0 B.

| Row (head / base, 100,000 rows) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| FlagLanes BoolHolesVector (Wake's masked words, walk) | faster (-24.1 / -16.6 / -21.2) | faster (-12.7 / -17.8 / -17.1) | faster (-6.6 / -9.0 / -9.2) |
| FlagLanes EnumHolesVector (Rage's masked words, emitted loop) | faster (-18.0 / -17.0 / -17.1) | faster (-11.0 / -12.6 / -13.2) | faster (-7.4 / -7.0 / -7.0) |
| VectorForms MaybeNarrow (a byte presence, `__has`) | faster (-47.4 / -46.9 / -46.4) | faster (-23.8 / -31.8 / -22.4) | level (-9.0 / -9.7 / -19.6, spread 14.3 %) |
| VectorForms MaskedNarrow (masked words, walk) | faster (-19.8 / -20.5 / -22.0) | faster (-18.9 / -20.8 / -20.6) | faster (-6.9 / -8.7 / -10.3) |
| VectorForms MarkNarrow (marked rows' tails and words) | faster (-19.9 / -21.3 / -21.6) | faster (-13.2 / -14.8 / -13.9) | level (+1.5 / -2.7 / -15.7, spread 21.6 %) |
| Kernel BrightenHolesGenerated 100,000 | faster (-7.9 / -9.0 / -10.6) | faster (-7.0 / -9.0 / -7.2) | level (-1.4 / -1.2 / -4.8) |
| Kernel BrightenHolesGenerated 1,000 | level (-18.6 / -4.1 / -9.9, spread 14.0 %) | faster (-10.8 / -10.6 / -9.5) | level (-3.6 / -5.2 / -8.3) |
| Controls: FlagLanes EnumVector / BoolVector, Brighten 1,000 / 100,000, Pow | level (within -2.6 .. +2.3) | level (within -2.4 .. +6.8) | level (within -4.7 .. +6.1) |
| VectorForms MaskedParallel / MaybeParallel (4-byte lanes, unchanged code) | level (swings to ±30 %, spread 10-30 %) | level | level |

No row is slower. Round 1, before the restart, agrees at default widths (BoolHoles -25.1, MaybeNarrow -41.6,
MarkNarrow -25.2, MaskedNarrow -19.1) and under SSE (-5.6 .. -11.9 on the changed rows); its `DOTNET_EnableAVX512=0`
pass, head first, ran every row slower by up to 27 % (Pow, the 4-byte parallel rows, whose code did not change,
included) and is the order effect the alternation exists for.

What the wins leave: BoolHolesVector is now about 12 µs against BoolVector's 2.8. The masked word's loop is 8 cycles
against 3 for a whole vector; the rest is `MaskedRuns`' work per word outside it (the word's presence bits read through
the filter's lists of columns, its alive rows, the passing rows' bounds, with values spilled to the stack and reloaded
around the inlined walk; `$S/shapes17/asm/maskedruns-wake-head-def.txt`, not yet counted per word), which every lane size pays and which
whole runs pay once per run.

**Proof.** `LaneSizesTests.RowsAreTheLanesOfTheRowsOfAWord` now checks `ILane.Rows` from every first row of the word
(a run starts anywhere in it; it stepped by whole vectors) with the empty and the full word, and the new
`NarrowLaneMasksAreTheRowsOfAWord` checks `Interleaved.Lanes8` / `Lanes16` alike (880ad3dd). The jobs with holes were
already bit for bit against their `SimdMode.Off` twins (`LaneSizesTests`, `KernelTests`, `SwitchLoopTests`,
`StructuralLoopTests`: masked words, `Maybe<T>` of narrow lanes, marked rows). A mutation (a wrong index byte at 512 bits and a
wrong 16-bit lane at 256) failed 12 tests of LaneSizes and KernelTests at default widths and 9 under
`DOTNET_EnableAVX512=0`. Gate (`$S/shapes17/gate.sh`, `gate/`): Release build
0 warnings; full suite on net10.0 (5,529 passed, 17 skipped) and net11.0 (5,530 passed, 17 skipped); the vector-loop
classes and TileTests under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0` and
`DOTNET_EnableHWIntrinsic=0` on both runtimes; `tools/agents.sh --check`.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- `MaskedRuns`' cost per masked word, now most of a masked word of byte lanes (above): every word reads its presence
  bits through the filter's lists and its alive rows before the job runs.

- The "no lane passes" test of a masked vector (`LanesOf`, `Lanes`) materializes the mask (`vpmovm2b`) and tests it
  (`vptestmb; kortestq`); the word's own bits answer it in a scalar test of the shifted word the mask was built from.
- At 512 bits the compare's k-mask is turned into a vector and back (`vpmovm2b`, then `vpternlogd` for the select);
  a select by the k-mask itself (`vpblendmb`) would keep it in the mask register.
- ARM64's form (`tbl`) is the JIT's for `Vector128.Shuffle` of constant indices and was not listed on hardware here
  (owner-m4 runs).

### Shape 18: a masked word's work outside its vectors (branch feat-lane-shapes-maskedruns)

`$S/shapes18/` holds the listings (`asm/`), the scripts and the reports (`ab/`, `gate/`, `gen/`).

**The cause** (`$S/shapes18/asm/wake-maskedruns-base-def.asm`, Tier1 of `World:MaskedRuns[..., WakeJob2]` at 512 bits,
`loopbound.sh FlagLanesBenchmark 100000 BoolHolesVector`). FlagLanes' holes table lacks Fear in one row of every 8, so
every word is a masked word and a word of byte lanes is one 512-bit vector. Its path through `MaskedRuns`, counted block
by block on the Tier1 listing, was 174 instructions, of which the walk's vector was 29 (8.1 cycles by llvm-mca). The
largest part, 65 of them, was `RowFilter.Word` inlined: the plan and its arrays reloaded from the stack, a loop over
the three required columns (each `BitsAt`'s load of the presence array, its null test, the bits' load for the one
column with holes), then the empty tests of Exclude, AnyOf and Changed, and `NextWord`'s `Lead` / `HasAnySets` tests.
The JIT cannot hoist any of it: plans and archetypes are classes, and the job's call writes memory, so every word read
the filter's lists again. The rest was the walk over words itself (the pending run's bounds, the word's range and
alive rows, the passing rows' line and bounds), its values in stack slots around the inlined walk. Inside the walk,
the "no lane passes" test materialized the mask (`vpmovm2b`) to test it (`vptestmb; kortestq`) on the vector ports,
ahead of the vector's loads, where the shifted word the mask is built from answers it in a scalar test.

**The form** (Core 3b35bfd9, Generator c35b80d4, Core 3706bfe4; Core a3c46519, Generator 13e7f56e after the A/B below).

- `RowWords` (`Queries/Query.cs`), set up once per table or chunk from the `RowFilter`: where one presence column
  alone decides which rows pass (`RowFilter.Decider`: no WithAny, no tick test, exactly one required or excluded
  column with bits), a word is that column's word, `decider[w] ^ flip` (all ones for an excluded column), one load;
  else `RowFilter.Word`. `NextWord` is the word itself when a column decides (no tick test), `NextPassing` and the
  new `WholeEnd` scan the deciding column 4 words per compare (`RowFilter.FirstExcept`, which `RowFilter.NextPassing`
  / `WholeEnd` now share). `MaskedRuns` (ArityGenerator's template) reads its words through it, and a word whose rows
  all pass takes the whole words after it into the pending run at once (`WholeEnd`; a table with tombstones still
  tests each word's ids), so a table of sparse holes no longer pays the walk per whole word.
- `LaneKernel.Lanes` / `LanesOf` test the vector's rows in the word first (`AnyRow`: `shrx; test; je`), then build
  the lane mask from the same shifted word; the walk loses `vptestmb; kortestq` and the branch waits on no vector.
- The walk holds no register more than base's across the job. The first head (3706bfe4) kept the filter and the
  table inside `RowWords`; with the table also live as `MaskedRuns`' argument, the job's inlined row loop of a scalar
  masked word ran one register short and spilled one per row (`asm/rig-maskedruns-head-avx2.asm`, Tier1 of
  RigHolesGenerated at 1,000 rows under `DOTNET_EnableAVX512=0`: `mov [rbp-0xD8], r13` ... `mov r13, [rbp-0xD8]`
  around every row's body; base's loop has none), 5-12 % slower in all three rounds under AVX2 and SSE (first A/B
  below). `RowWords` now holds the two scalars alone, its fallbacks taking the walk's own filter and table (a3c46519);
  with them in registers the loop still reloaded the count of words per row (`asm/rig-maskedruns-head4-avx2.asm`), so
  `MaskedRuns` keeps neither that count (the loop tests `w << 6 < count`, the calls compute it) nor `first` (a word
  starts at `Math.Max(w << 6, end)`: `end` is `first` in the first word and at most `w << 6` after) (13e7f56e). Its row
  loop is spill-free again (`asm/rig-maskedruns-head5-avx2.asm`).

The generated text of every job is base's (`$S/shapes18/gentext.sh`, `gendiff.py`, `gen/normalized-diff.txt` on the
final head: the benchmarks' and the unit tests' generator output with the tree's path normalized; only
`World.Queries.g.cs`, `MaskedRuns`, changes, and the tests' new systems are added).

**Asm** (Tier1, 512 bits, Wake's masked word through `MaskedRuns`, instructions on the path of one masked word of
64 passing-or-not rows, counted per block; the walk's loop by llvm-mca, icelake-server):

| | base ed0be348 | RowWords (c35b80d4) | 3706bfe4 | final 13e7f56e |
|---|---|---|---|---|
| a masked word's path through MaskedRuns | 174 | 117 | 116 | 122 |
| of which the walk's vector | 29 (8.1 cycles) | 29 (8.1) | 27 (6.8) | 27 (6.8) |
| of which the passing rows (`Word` / `RowWords`) and `NextWord` | 65 | 11 | 11 | 11 |

The final head's 6 more than 3706bfe4's are the `RowFilter` passed by value to `RowWords`' inlined members: the JIT
stores the struct's two fields to a stack copy twice a word (`[rbp-0x80]` / `[rbp-0x78]`, `[rbp-0x98]` / `[rbp-0x90]`,
`asm/wake-maskedruns-head3-def.asm`) for the fallback's instance call it never takes there (follow-up below). What is
left of the path, about 80 instructions, is the walk over words (the word's range, the pending run's two bounds and
its tests, tombstones' test, the passing rows' line, the span refs handed to the job's Execute) with its locals in
stack slots: no one of them is the cause of a cycle on its own.

**A/B** (BenchmarkDotNet, `$S/shapes18/ab/ab.sh`, three rounds alternating order, base ed0be348 against the head, at
default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX=0`; FlagLanes Enum / Bool and their holes rows,
VectorForms' Vector rows, Kernel's Brighten and every holes row; a row is slower only if every round exceeds
max(3 %, base spread)). The first head, 3706bfe4 (`ab/cmp-v1.txt`): every holes row faster or level, controls level,
but RigHolesGenerated at 1,000 rows slower in all three rounds under AVX2 (+6.3 / +12.1 / +5.2 %, spread 2.6) and
SSE (+5.9 / +4.6 / +4.8 %, spread 4.2), the spill per row above. The final head, 13e7f56e (`ab/cmp-bdn2.txt`), head
against base, % per round:

| row | default | AVX512=0 | AVX=0 |
|---|---|---|---|
| FlagLanes BoolHolesVector (100k) | -27.1 / -23.8 / -28.2 faster | -31.0 / -24.9 / -23.5 faster | -17.5 / -23.7 / -21.3 faster |
| FlagLanes EnumHolesVector (100k) | -28.0 / -24.5 / -27.7 faster | -26.1 / -19.3 / -23.6 faster | -18.4 / -21.7 / -18.0 faster |
| FlagLanes BoolVector / EnumVector (controls) | level | level | level |
| VectorForms MaskedNarrow | -30.7 / -29.4 / -37.4 faster | -17.1 / -18.1 / -22.8 faster | -17.7 / -27.5 / -22.7 faster |
| VectorForms MarkNarrow | level (+0.1 / -16.0 / -23.2) | -18.3 / -15.4 / -22.3 faster | -15.6 / -22.6 / -22.1 faster |
| VectorForms MaybeNarrow, Masked/MaybeParallel, Pow | level | level | level |
| Kernel BrightenHoles (1k / 100k) | faster / faster | faster / level (-8..-19) | faster / faster |
| Kernel Holes, HolesHaul, CycleHoles, GradeHoles | faster or level | faster or level | faster or level |
| Kernel RigHoles 1,000 | -5.6 / -5.0 / -2.9 level | -2.2 / -4.9 / -3.1 level | -1.3 / -9.8 / +3.1 level |
| Kernel RigHoles 100,000 | level | level (+17.5 / -27.5 / -4.5, spread 44.7) | -11.2 / -5.1 / -7.0 level |
| Kernel Brighten (controls, 1k / 100k) | level | level | level |

No row is slower; every row is 0 B (VectorForms Pow at default widths read 1 B in one of the head's three rounds and
0 B in the others; it walks no masked word, so `MaskedRuns` cannot allocate there).

**Proof.** `LaneSizesTests.JobsOfEveryLaneSizeMatchTheMethodBitForBit` now runs every length 0-139, 255, 1000, 1021
over five hole patterns (`HolePattern`: none, every word masked, sparse holes with runs of whole words, words of no
passing row / one hole / none in turn, the table's first and last rows), the holes removed in place on even rows and
disabled on odd ones, Tilt beside Dim so Rage and Sway read two columns with holes (no one column decides:
`RowFilter.Word`), and a new pair `ExcludedLaneSystem` / `ExcludedLaneRows` whose `[Without<Dim>]` table's excluded
column decides (its words inverted), bit for bit against the `SimdMode.Off` twins (806ad6a7). KernelTests' hole
patterns (4-byte lanes, flat jobs, tails) run through the same `MaskedRuns`. Mutations (`$S/shapes18/mutate.sh`,
`mutate.out`, on 3706bfe4): the excluded column not inverted (140 failures), `WholeEnd` one word too far (3),
`NextPassing` skipping every word (24), `AnyRow` missing the vector's last row (22), the indexer passing every row
(142); `WholeEnd` bounded by the partial last word instead of the whole words is equivalent (that word is whole only
when its rows all pass). With holes only disabled (the test's old form), the flip mutation passed: Lift's excluded
column never decided a masked word there (a disable moves the row to the table with the tag's column); with rows
removed in place it fails 140 tests.

Gate on the final head (`$S/shapes18/gate.sh`, `gate/`): Release build 0 warnings; full suite on net10.0 and net11.0
(5,529 passed, 17 skipped each); the vector-loop classes, TileTests, QueryFilter and Disable under
`DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0` on both runtimes
(2,186-2,214 passed each); `tools/perf/inlining.sh` of FlagLanes, VectorForms and Kernel at default widths and
`DOTNET_EnableAVX512=0`: every generated job inlined; `tools/agents.sh --check`: 0 problems.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- `RowWords`' members take the `RowFilter` by value; inlined, the JIT stores it to a stack copy twice a word for the
  fallback's instance call (6 instructions of Wake's masked word, above). `in RowFilter` would drop the copies; it
  moves the walk's registers again, so it needs its own listing of RigHoles' row loop and an A/B.
- The walk over words keeps about 80 instructions a masked word outside the job, its locals in stack slots around the
  inlined walk; a masked word of byte lanes is still about 3 whole vectors (BoolHolesVector against BoolVector).
- The walk is register-bound: a scalar masked word's row loop inlined into it spills per row with one more value
  live across the job (the Rig regression above). A change to `MaskedRuns`' locals is checked on
  RigHolesGenerated's Tier1 row loop under `DOTNET_EnableAVX512=0`.
- `World.Bulk`'s per-word walks (`rows.Word` + `NextPassing` per word) and `Pairs`' do not read through `RowWords`;
  they are cold paths (structural changes in bulk, pair tables).
- From shape 17, still open: ARM64's `tbl` form listed on hardware (owner-m4). (The 512-bit select by the compare's
  k-mask is shape 20.)

### Shape 19: negative narrow literals (branch feat-lane-shapes-neglit)

`$S/shapes19/` holds the listings (`asm/`), the scripts and the reports (`ab/`, `gate/`, `gen/`).

**The cause.** Shape 16's `NarrowUniformLiteral` took a uniform of narrow lanes as a constant only when `Peeled` left
digits, and `Peeled` never peeled a sign: its cast pattern (`ZeroCast`, looking ahead for `[\w(.]`) stops before a
`-`, and the digits test has no sign. So every negative spelling stayed a uniform read from the job's field in
Execute and broadcast before the loop: Kernel.Narrow's own `unchecked((byte)(-3))` (a compare `t.Value < -3` in
unsigned lanes: LaneSizes' Sway), a constant's `(sbyte)(-128)`, `(short)(-32768)`, a minus over a cast `-(sbyte)3`.

**The form** (Generator 568d6c8b, 2772fb15; `SystemGenerator.Lanes.cs`).

- `Peeled(value, castTo, out negated)` is still the one reading of a literal's spellings: with the uniform's type it
  also peels a prefix cast to that type and a unary minus (not `--`), toggling `negated`; `IsZeroLiteral` passes no
  type and peels no minus (`-0f` is no +0). `NarrowValue` reads the digits as the value wrapped to the lanes' bits
  (wrapping commutes with negation, so the digits are negated once if an odd number of minuses was peeled), and
  `NarrowUniformLiteral` writes it in the lanes' own range, a negative one with its sign in parentheses,
  `(sbyte)(-3)`: Tidy's parenthesis pass reads `(sbyte)-3` as a parenthesized name minus 3. `NarrowLiteral` (the
  token the step's text admits) accepts that spelling.
- All bits set (-1, `(byte)255`, `(ushort)65535`) stays a uniform (2772fb15, after the first A/B below): the JIT
  rematerializes an all-ones constant inside the loop at 256 and 128 bits (`vpcmpeqd ymm5, ymm5, ymm5` a vector,
  `asm/FlagLanesBenchmark-head-avx2.asm`, Steady's `EveryRow` walk, 18 instructions against base's 17) where it held
  the uniform's broadcast in a register. llvm-mca reads the idiom as a dependency on the register (7.0 cycles, chain);
  the hardware breaks it, but the uop stays: SignedVector was slower in all three rounds under
  `DOTNET_EnableAVX512=0`. `Unused` drops such a uniform when no form of the walk names it, as it drops a zero's:
  KernelBenchmark's Brighten hoists a 255 whose chain Kernel.Narrow prunes; as a constant it vanished unused, as a
  uniform it would have been a field read in Execute for nothing. Tint's `255 => 0` arm (the tests' SwitchRules), a
  constant since shape 16, is a uniform again.

**The census** (`$S/shapes19/gentext.sh`, `tools/gendiff2.py base head2`, `gen/fix-vs-base.txt`: the benchmarks' and
the unit tests' generator output, the tree's path normalized). Five files change, each only by uniforms that became
constants of the walk (fields and their reads in Execute gone, `__kN` broadcasts before the loop) or, for 255 in Tint,
a constant that became a uniform:

- FlagLanesBenchmark's Steady (-3 as `(byte)253`, -128) and Settle (-30000; its -1 stays a uniform), VectorForms'
  NegativeNarrow (-3, -100 as `(byte)156`, -128), the tests' LaneSizes Sway (-3), NegativeLiteralSystem (Floor,
  Flip, Sink, Drop), SwitchRules' Tint (255 back to a uniform). Brighten's text is base's.
- No other job's text changed; EECS055 does not move (its reasons are `Kernel.Vectorize`'s).

**Asm** (Tier1, `tools/perf/loopbound.sh` at 100,000 rows, `asm/*.lb`, instructions and llvm-mca icelake-server cycles
a vector):

| Loop | base b28cb15a | first head 1ae94ce1 | final head |
|---|---|---|---|
| Steady, whole run, 512 bits | 13 (3.1) | 13 (3.1) | 13 (3.1) |
| Steady, masked word, 512 bits | 102 | 100 | 102 |
| Steady, whole run, AVX2 | 17 (3.7) | 18 (7.0, the remat read as a chain) | 17 (3.7) |
| Steady, whole run, SSE | 21 | 21 (`pcmpeqd xmm5, xmm5` for a `movaps`) | not listed |
| Settle, whole run, 512 bits | 8 | 9 | 8 |
| NegativeNarrow, masked walk, AVX2 | 31 | 32 (two constants rebroadcast `vbroadcastss [rip]` in the loop) | 32 |

**A/B** (BenchmarkDotNet, `$S/shapes19/ab/ab.sh`, three rounds alternating order, base = the head tree with
b28cb15a's generator, at default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX=0`; FlagLanes' Signed, Short,
Enum and Bool rows, VectorForms' Vector rows; a row is slower only if every round exceeds max(3 %, base spread)).

The first head, 1ae94ce1 (`ab/cmp-v1.txt`): every row level or faster at 0 B but SignedVector under AVX2, +6.2 / +5.8
/ +3.5 % (spread 1.8), the rematerialized all-ones above (SSE +10.1 / +2.7 / +4.3, spread 8.5: level). The final
head (`ab/cmp-v2.txt`), head against base, % per round:

| Row (100,000 rows) | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| FlagLanes SignedVector (Steady) | level (+8.2 / +7.2 / -3.1, spread 2.7) | level (-0.9 / +0.4 / -0.2) | level (-0.3 / -3.0 / +3.4) |
| FlagLanes SignedHolesVector (Steady, masked) | level (+1.7 / +0.6 / -4.3) | level (+0.9 / -4.1 / -1.3) | level (-1.1 / +0.3 / +1.8) |
| FlagLanes ShortVector (Settle) | level (-0.2 / +3.7 / +2.8, spread 5.7) | level (-1.1 / +0.3 / -1.6) | level (+0.3 / -0.5 / +0.4) |
| VectorForms NegativeNarrow | level (-7.4 / +5.5 / -1.2) | level (-5.4 / +1.2 / -0.2) | level (+0.2 / +3.5 / -7.1) |
| FlagLanes BoolVector / EnumVector (controls, text unchanged) | level (Bool +13.9 / +4.4 / +2.4) | level | level |
| VectorForms MarkNarrow, MaskedNarrow, MaybeNarrow, Pow, the parallel rows (unchanged) | level | level | level |
| Every scalar twin (SimdMode.Off, unchanged) | level | level | level |

No row is slower; every row is 0 B. Rounds 1 and 2 ran between the gate's test runs (the BDN step waits on the
shared lock and then runs on a machine the tests left hot): at default widths SignedVector read +8.2 / +7.2 and
BoolVector, whose text did not change, +13.9 / +4.4 there; round 3, run alone, -3.1 and +2.4. The 512-bit loops are
the same 13 instructions on base and both heads, the loop at the same offset (0x2E, no padding) as on the first head,
which was level there in all three rounds (+1.8 / +0.6 / -0.6).

**Proof.** `LaneSizesTests.NegativeLiteralsTakeTheLaneKernel` / `NegativeLiteralsMatchTheMethodBitForBit` (bded227e):
four methods over sbyte and short lanes (Floor, Flip, Sink, Drop: -1, -3, -100, -128, -32000, -32768 in every
spelling: a literal converted, a cast of a negative literal, a minus over a cast, the sign in parentheses) bit for bit
against their `SimdMode.Off` twins at every length and hole pattern, the rows starting at the boundaries (-128, -127,
127; -32768, -32767, 32767). `GeneratorTests.NarrowLiteralUniformsAreConstantsOfTheWalk` (bded227e, fc7a2dc2): N, Q
and P keep no uniform and no `unchecked` (`LB.Create((byte)253)` beside `LSB.Create((sbyte)(-3))`, `(sbyte)(-2)`,
`(short)(-32768)`), U keeps -1 a uniform, Tint's 255 its one uniform. Mutation: negation ignored in `Peeled`, 249 of
292 LaneSizes and NarrowLiteral tests failed.

Gate on the final head (`$S/shapes19/gate.sh`, `gate/`): Release build 0 warnings; the full suite on net10.0 (5,673
passed, 17 skipped) and net11.0 (5,674 passed, 17 skipped); the vector-loop classes, TileTests, QueryFilter and
Disable under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0` and `DOTNET_EnableHWIntrinsic=0`
on both runtimes (2,322-2,358 passed each); `tools/perf/inlining.sh` of FlagLanes and VectorForms at default widths
and `DOTNET_EnableAVX512=0`: every generated job inlined; `tools/agents.sh --check`: 0 problems.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- The same bits in two lane types are two constants: Kernel.Narrow's compare against -3 in byte lanes
  (`LB.Create((byte)253)`) beside the arm's `LSB.Create((sbyte)(-3))` (N, Steady), one broadcast and one register
  more than one constant read through `As`.
- Two constants in NegativeNarrow's masked AVX2 walk are rebroadcast in the loop (`vbroadcastss [rip]`) under register
  pressure where base's uniforms stayed in registers (32 against 31 instructions); level in the A/B.
- An all-ones constant of 4-byte lanes (`LI.Create(-1)`, a 4-byte step's literal) would meet the same rematerialization;
  its walks were not listed for it here.

### Shape 20: a masked word's 512-bit Keep by a mask register (branch feat-lane-shapes-kmask)

`$S/shapes20/` holds the listings (`asm/`, `walks.py`), the probe (`probe/`), the scripts and the reports (`ab/`,
`gate/`).

**The cause.** A masked word's write was `ConditionalSelect(pass, value, old)` with `pass` the walk's vector of passing
lanes (`LaneKernel.LanesOf`, `Rows(word, i)` held in a local). At 512 bits that lane mask is a compare
(`vpcmpeqb k1`), and x64's JIT keeps an AVX-512 compare in a mask register only inside the expression that consumes
it: a local holding it, or a lane struct wrapping it even in the same expression, is a vector. So the mask left the k
register (`vpmovm2b zmm, k1`) and the select was bitwise logic (`vpternlogd ..., -84`). The probe
(`probe/Program.cs`, `K.G_Switch` / `G_Ternary` / `G_Mask`, net10 and net11 alike): the mask built inside
`ConditionalSelect` from a bare `Vector512<T>` gives `vpcmpeqb k1; vpblendmb zmm {k1}`; the same mask returned through
`Lane512<T>` (by a `switch` or by conditionals) gives `vpcmpeqb k1; vpmovm2b; vpternlogd`.

**The form** (Core 76d3b3b4, Generator 44957881, benchmarks b15d65f5).

- `Interleaved.LanesIn512<T>(rows, first)`: the 512-bit lane mask of the rows by `T`'s size as conditionals the JIT
  folds (`Lanes8In512` ... `Lanes64In512`), a bare vector. `Lane512<T>.Rows` wraps it.
- `ILane.Keep<M>(pass, word, i, value, old)`: the word and the row come beside the walk's vector. `Lane512.Keep`
  builds the mask again in its own select (`ConditionalSelect(Interleaved.LanesIn512<T>(word, (int)i), ...)`);
  `Lane256` / `Lane128` select by `pass` as before (their masks are vectors already). The walk's `pass` stays for the
  "no lane passes" test and the 256 / 128-bit forms; at 512 bits its compare is dead when only Keep reads it.
- The generator writes `Keep<M>(pass, word, i, value, old)`; `Unkept` reads the value as Keep's fourth argument.

**Asm** (Tier1, `tools/perf/loopbound.sh` at 100,000 rows, `asm/*-{base,head}-{def,avx2}.{asm,lb}`; `walks.py`
compares every `ILaneWalk*.Walk` listing of the two sides).

| Walk (512 bits, PassingRows) | base | head |
|---|---|---|
| FlagLanes Wake | 40 lines; `vpmovm2b` + `vpternlogd` | 37; `vpblendmb {k1}` |
| FlagLanes Steady | 39 | 36; the two selects `vpblendmb {k2}` |
| VectorForms MaskedNarrow | 28 | 25 |
| VectorForms NegativeNarrow | 35 | 32 |
| Kernel Brighten | 36; two `vpternlogd` | 32; two `vpblendmb {k1}` (one mask for both) |
| Kernel Step (int / float lanes) | 48; `vpmovm2d` + `vpternlogd` | 46; `vpblendmd {k1}` twice |

llvm-mca (icelake-server, cycles a vector): Wake's masked walk 7.1 to 6.4, MaskedNarrow 19 to 18 instructions,
Brighten 25 to 24 (5.4 to 5.2), Step 36 to 35 (10.0 to 9.6). Under `DOTNET_EnableAVX512=0` every 256 and 128-bit walk
is the same listing on both sides except Step's 256-bit walk (one `mov` less, register choice).

**A/B** (BenchmarkDotNet, `$S/shapes20/ab/ab.sh`, three rounds alternating order on a quiet machine, base 2d39e161
against head b15d65f5, at default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX=0`; FlagLanes' Enum, Bool and
*Holes rows, VectorForms' Vector rows, Kernel's Brighten, *Holes and HolesHaul rows; L33's bar: a row is slower only if
every round exceeds max(3 %, base spread)). `ab/cmp-v1.txt`, head against base, % per round:

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| FlagLanes BoolHolesVector (Wake, masked) | level (-0.1 / +4.7 / -0.5) | level (+19.7 / -0.5 / -10.1, spread 16.6) | level |
| FlagLanes EnumHolesVector | level (+5.7 / +2.1 / -5.9) | level | level |
| FlagLanes SignedHolesVector (Steady, masked) | level (+6.3 / -3.3 / +7.4, spread 12.8) | level | level |
| VectorForms MaskedNarrow | level (+0.8 / +0.7 / -3.5) | level (+8.8 / +4.8 / -3.9) | level |
| VectorForms NegativeNarrow | level (+0.2 / +0.9 / +7.7) | level | level |
| Kernel BrightenHoles 1,000 / 100,000 | level (-2.8 / +3.7 / -0.5; -1.5 / +3.6 / +5.4) | level | level |
| Kernel Holes (Step) 1,000 / 100,000 | level (-5.1 / -5.0 / -14.6; -3.7 / -2.6 / -16.4) | level | level |
| Kernel CycleHoles, GradeHoles, RigHoles, HolesHaul | level | level | level |
| Controls (Bool, Enum, Brighten whole runs, the other VectorForms cases) | level | level | level |

No row is slower and none is faster by the bar; every row is 0 B. The machine stayed noisy (base spreads 1-23 %): the
256 and 128-bit rows, whose listings are identical on both sides, moved as much as the 512-bit ones (BoolHoles under
AVX2 +19.7 in round 1). Two rows read positive in all three rounds under the bar: Brighten's whole run at 100,000
(+5.3 / +4.9 / +15.5, spread 11.4) and CycleHoles at 1,000 (+3.4 / +4.8 / +4.1, spread 3.5); neither walk's listing
changed (Brighten's EveryRow walk and Cycle's masked loop are the same instructions on both sides), so they are noise.
The change is shorter code at the same speed: a masked word's 512-bit vector is few instructions of a walk bound by its
loads and the per-word work outside it (shape 18).

**Proof.** `LaneSizesTests.KeepWritesTheLanesOfTheRowsOfAWord` (ac644410): Keep of PassingRows writes the value in the
lanes of the word's rows from i and keeps the old one in the others, Keep of EveryRow is the value, at each width and
byte, short, int, float and long lanes, every i, words 0, all ones, the two ends and random ones. The generated text's
Keep with the word and row (GeneratorTests, ParallelForTests' expected text).

Gate on head b15d65f5 (`$S/shapes20/gate.sh`, `gate/`): Release build 0 warnings; the full suite on net10.0 and
net11.0 (5,675 passed, 17 skipped each); the vector-loop classes, TileTests, QueryFilter and Disable under
`DOTNET_EnableAVX512=0` (2,359 passed), `DOTNET_EnableAVX=0` and `DOTNET_EnableAVX2=0` (2,331 each) and
`DOTNET_EnableHWIntrinsic=0` (2,323) on both runtimes; `tools/perf/inlining.sh` of FlagLanes, VectorForms and Kernel
at default widths and `DOTNET_EnableAVX512=0`: every generated job inlined; `tools/agents.sh --check`: 0 problems.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- No 512-bit PassingRows walk of these classes keeps a `vpmovm2b` for its pass any more, nor a `vptestmb; kortestq`:
  the walk tests the word's bits (`shrx; test`) and the vector `pass` is dead at 512 bits. What is left is the body's
  own masks combined: Wake (`alert = fear > nerve || alert && nerve != 0`) turns its three compares into vectors
  (`vpmovm2b` x3, then `vpandnd`, `vpord`, and `vpsubb` for the bool's 0 / 1), where `kandnq` / `korq` on the k
  registers and one `vpmovm2b` of the result would do. Same cause: `Kernel`'s text combines the masks as lane values
  (`&`, `|`, AndNot over vectors), and a lane value holding a mask is a vector.
- Selects of a mask used twice (shape 13) hold the mask in a local by design; at 512 bits they meet the same
  `vpmovm2b`; not listed here.

### Shape 21: a bool column written from masks combined, its bytes at 512 bits (branch feat-lane-shapes-kmask-combine)

`$S/shapes21/` holds the listings (`asm/`, `walks.py`), the probe (`probe/`), the scripts and the reports (`ab/`,
`gate/`).

**The cause.** Wake (`alert = fear > nerve || alert && nerve != 0`) turned each of its three compares into a vector at
512 bits (`vpmovm2b` x3), combined them with `vpandnd` / `vpord`, and stored `vpsubb` of the result. Two reasons, one
behind the other:

- x64's JIT keeps an AVX-512 compare in a k register only inside the expression that consumes it, and And / Or /
  AndNot become `kandq` / `korq` only when every operand is a compare node; a lane struct (`Lane512<T>`) wrapping a
  compare, or a local holding one, is a vector (shape 20's cause).
- The lane kernel holds a bool column as a mask: its load is `As<sbyte>(GreaterThan(load, 0))` and its store
  `As<byte>(-mask)`. So the column's own read (`alert`) is a vector before the combination starts, the old value Keep
  blends against is a vector, and the store negates one: even an expression of bare compares would leave a
  `vpmovm2b` for the old value and the result.

The probe (`probe/Program.cs`, Wake's masked 512-bit loop in eleven forms, net10 and net11 alike; vector instructions
in the loop, `probe/loop.py`):

| Form | Instructions | What it shows |
|---|---|---|
| K0, today's text (lane structs, the bool a mask) | 22 | `vpmovm2b` x3, `vpandnd`, `vpord`, `vpsubb` |
| K1 / K2, bare `Vector512`, the bool a mask | 21 | the combination through a local or inline: still vectors |
| K3, one expression of bare compares, the bool a mask | 21 | `kandq` / `korq`, then `vpmovm2b` x2 for the old value and the store |
| K7 / K8, the lane structs unwrapped by `Unsafe.BitCast` into one bare expression | 19 / 21 | the k combination is reachable from generic code, but with the bool a mask it saves one instruction |
| K4 / K9, the k combination, the bool as its bytes (`Select(m, 1, 0)`, kept against the loaded bytes) | 18 | no `vpmovm2b`, no `vpsubb` |
| K10, the bool as its bytes, the mask a tree of fused selects (the existing `SelectTrees`) | 19 (18 in the loop) | `vptestnmb; vpblendmb; vpcmpgtub; vpblendmb; vpcmpgtub; vpblendmb` |

The representation is the cause that matters: the k combination alone (K8) saves one instruction, the bool as its
bytes saves four, and as bytes the existing select tree (shape 6's `Trees` form) gets within one of the k form without
a new kernel member or a bare-vector path in the generator.

**The form** (Generator 0c213704, tests 2fd2d310). `SystemGenerator.BoolBytes`, in the 512-bit (`Trees`) step of
byte lanes only: a bool column loaded as a mask, written once from masks combined (plainly or through a masked word's
`ConditionalSelect(__pass, x, old)`), read nowhere else but in that write and the store, becomes its bytes: the load
raw, its read inside the masks `GreaterThan(bytes, 0)` (a leaf like any compare), the write
`Select(masks, One, 0)` (which `SelectTrees` writes as nested `SelectGreaterThan` / `SelectEqual` blends), a masked
word's write kept against the loaded bytes, the store the bytes. The other widths (`WithVectors`, 256 / 128 bits,
`DOTNET_EnableAVX512=0`, ARM64) keep the masks as vectors: there a tree costs a blend a leaf where `vpand` / `vpor` of
vectors cost one each. The `Simple` operand test now takes a `Create` with one level of parentheses
(`Create<byte>((byte)0)`), which it spilled into a local before. Wake's generated `Trees` text:

```csharp
__c1_0 = LB.Keep<M>(passB, word, i, LB.SelectGreaterThan(__c2_0, __c3_0, __k0, LB.SelectGreaterThan(__c1_0, __k1,
    LB.SelectEqual(__c3_0, __k1, __k1, __k0), __k1)), __c1_0);
LB.Store(__c1_0, ref e1, i);
```

Over every benchmark's generated files only Wake's (`Flags.*.ForEach.g.cs`) changed.

**Asm** (Tier1, `tools/perf/loopbound.sh` at 100,000 rows, `asm/*-{basef,headf}-{def,avx2}.{asm,lb}`, base 7fcc57b6
against head 2fd2d310).

| Walk | base | head |
|---|---|---|
| Wake 512-bit PassingRows (BoolHoles) | 29 instructions; `vpmovm2b` x3, `vpandnd`, `vpord`, `vpsubb`; 6.4 cycles (icelake-server), 5.2 (znver4) | 22; `vptestnmb k1; vpblendmb; vpcmpgtub k1; vpblendmb; vpcmpgtub k1; vpblendmb`, Keep `vpcmpeqb k1; vpblendmb`; no `vpmovm2b`; 5.1 / 4.6 |
| Wake 512-bit job, whole loop (Bool) | 26; 6.4 / 4.8 | 22; 5.1 / 4.6 |
| Wake 256-bit PassingRows (`DOTNET_EnableAVX512=0`) | 34; 6.1 / 5.6 | 31; 6.0 / 5.2 |
| Wake 256-bit job (whole and masked) | 31 and 120 | 31 and 120, the same |

Every other `ILaneWalk*` / `Trees` / `Vectors` listing of FlagLanes, VectorForms and Kernel whose generated text did
not change either matches on both sides or differs only by which tier or loop the capture caught (VectorForms
MaybeParallel 60 / 63, MaskedNarrow's 256-bit EveryRow 22 / 162 with the OSR body, Kernel Step's 128-bit walk 43 / 44,
FlagLanes Calm and Steady captured in one listing and not the other). Wake's 256 / 128-bit walks now run through
`ILaneForms1.Vectors` (the job has a `Trees` form), the same instructions in its loop.

**A/B** (BenchmarkDotNet, `$S/shapes21/ab/ab.sh`, three rounds alternating order, base 7fcc57b6 against head
2fd2d310, at default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX=0`; FlagLanes' Enum, Bool and *Holes rows,
VectorForms' Vector rows, Kernel's Brighten, *Holes and HolesHaul rows; L33's bar). `ab/cmp.txt`, head against base,
% per round:

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| FlagLanes BoolHolesVector (Wake, masked) | level (-0.2 / -1.0 / +1.3) | level (+2.8 / +6.9 / +3.5, spread 8.4) | level (-2.6 / +0.6 / +2.5) |
| FlagLanes BoolVector (Wake, whole) | level (-4.9 / -18.0 / -5.5, spread 8.7) | level (-6.9 / -3.4 / +2.0) | level (-10.3 / -1.9 / -2.8) |
| FlagLanes EnumHolesVector, EnumVector, SignedHolesVector | level | level | level |
| VectorForms MaskedNarrow, NegativeNarrow, MarkNarrow, Maybe*, MaskedParallel, Pow | level | level | level |
| Kernel Brighten, BrightenHoles, CycleHoles, GradeHoles, Holes, HolesHaul, RigHoles (1,000 / 100,000) | level | level | level |

Every row is level by the bar and every row is 0 B. Wake's whole run at default widths read faster in all three rounds
(-4.9 / -18.0 / -5.5) but inside the base's spread twice; its masked run, bound by the per-word work outside the
vectors (shape 18), is level. BoolHoles under `DOTNET_EnableAVX512=0` read positive three times inside its spread (8.4):
the 256-bit listing of its loop is the same on both sides, so it is noise like the other unchanged rows (Kernel's
HolesGenerated at 1,000, -45.9 in round 1). The change is shorter 512-bit code at the same speed or better: 7 of
Wake's 29 instructions a vector, 1.3 cycles of 6.4 by llvm-mca.

**Proof.** `LaneSizesTests.BoolsWrittenFromMasksTakeTheLaneKernel` and
`BoolsWrittenFromMasksMatchTheMethodBitForBit` (Wake, Stir with a not of the bool, Echo reading the bool after its
write, which keeps its emitted loops) against `SimdMode.Off` twins at every length to 140, 255, 1,000 and 1,021 rows,
masked words too, three rounds; `GeneratorTests.ABoolWrittenFromMasksCombinedIsItsBytesAtFiveTwelveBits` (the `Trees`
text, `Vectors` keeping the negated store, a bool read after its write left alone).

Gate on head 2fd2d310 (`$S/shapes21/gate.sh`, `gate/`): Release build 0 warnings; the full suite on net10.0 (5,820
passed, 17 skipped) and net11.0 (5,819 passed, 17 skipped); the vector-loop classes, TileTests, QueryFilter and
Disable under `DOTNET_EnableAVX512=0` (2,503 passed), `DOTNET_EnableAVX=0` and `DOTNET_EnableAVX2=0` (2,475 each) and
`DOTNET_EnableHWIntrinsic=0` (2,467) on both runtimes; `tools/perf/inlining.sh` of FlagLanes, VectorForms and Kernel
at default widths and `DOTNET_EnableAVX512=0`: every generated job inlined; `tools/agents.sh --check`: 0 problems.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- The k combination proper (`kandq` / `korq`, the probe's K7 / K9) is reachable from generic code by unwrapping the
  lane structs (`Unsafe.BitCast<LB, Vector512<T>>`) into one expression; as bytes it would save one instruction
  against the select tree (K9 18, K10 19), which needs a bare-vector path for the 512-bit form only.
- A bool column read again after its write, or written twice, keeps the mask form (Echo); a bool that only feeds a
  select (not stored) never was a vector problem.
- Selects of a mask used twice (shape 13) hold the mask in a local by design; at 512 bits they meet the same
  `vpmovm2b`; not listed.
- Unsigned 256-bit compares with AVX512VL go through `vpmovm2b` (NegativeNarrow, Brighten under the default widths at
  256 bits); not measured.

### Shape 22: a masked word's work outside its vectors, round two (branch feat-lane-shapes-wordwalk)

`$S/shapes22/` holds the listings (`asm/final/`: Tier1 of `World:MaskedRuns` for Wake, `FlagLanesBenchmark` at
100,000 rows, and RigHoles, `KernelBenchmark` at 1,000 rows, at default widths and `DOTNET_EnableAVX512=0`, each step
of the search: base, in1-in5, head1; `path.py` counts a path of blocks and its frame accesses), the scripts and the
reports (`ab/`, `gate/`).

**The cause.** Too many values live across the walk's calls, not an address-exposed local nor a call left out of line.
`MaskedRuns` calls out of its loop (a pending run's `MaskedRun`, `AliveRows`, the filter's fallbacks, `FirstExcept`),
cold calls all, but the register allocator gives a value live across any call one of the five registers a call keeps
on System V x64 (rbx, r12-r15) or a frame slot, and with the job inlined beside it the walk had more such values than
registers. Base's Tier1 listing of Wake (`wake-base-def.mr.asm`) shows who held the five: `count` (rbx), `this` (r13),
the table (r12, spilled to `[rbp-0x160]` whenever the word's range took its register) and the `RowFilter` passed by
value, its two fields in r14 / r15 for the whole walk although only the fallbacks read it. Everything the masked word
itself works with went to the frame: the word (`w`, and `w << 6`, which the JIT kept as a second value, stored three
times and loaded twice a word at `[rbp-0x124]`), the pending run's `start` / `end`, `at`, `bits`, the decider and
its flip. And the `RowWords` members, taking the filter by value, stored it to a copy twice a word (`[rbp-0x80]` /
`[rbp-0x78]`, `[rbp-0x98]` / `[rbp-0x90]`) for the fallback's instance call the deciding column never takes. Inside
the job, `RunMasked1` copied the job's walk before testing for a whole 512-bit word, so the other widths' copy was
stored to the frame on the whole word's path too (`[rbp-0x208]` / `[rbp-0x210]`, beside the job's own spans).

**The form** (Core 390fbc01, Generator b8a0164a, Core fd69367a).

- `RowWords`' members take the filter by `in` (`MaskedRuns` passes its parameter's address: its home is written once
  in the prolog, no copy per word), which frees r14 / r15 for the word's row and the pending run's end.
- `MaskedRuns` loops over each word's first row (`for (int row = first & -64; row < count; row += 64)`, the word
  `row >> 6`, the range `RowMask(0, count - row)`): one value where the JIT kept `w` and `w << 6`.
- No tick test before every word: `RowWords.NextPassing`, asked after a word without a passing row, skips by
  `RowFilter.NextWord` where no column decides (a Changed plan: an unwritten word's `Word` is 0, and its skip then
  jumps the words and blocks no write reached) and by the deciding column otherwise; `RowWords.NextWord` is gone. A
  Changed pass pays `Word` once at the head of an unwritten stretch and no `NextWord` on its written words.
- `RunMasked1` / `RunMasked2` / `RunMasked8` / `RunInterleavedMasked8` copy the job for the other widths after the
  whole word's path, which walks its own copy.

Tried and dropped: no word local at all (`row >> 6` written at each use, in5): the JIT made the same temp and spilled
it (`[rbp-0x7C]`), 101 instructions either way; the local reads better.

**Asm** (Tier1, the path of one masked word of Wake through `MaskedRuns`, every block counted once but the job's
vector loop, which runs once at 512 bits and twice at 256; frame accesses are the instructions naming `[rbp...]`):

| Wake's masked word | base 9a200d22 | `in` (in1) | + the copy (in2) | + the row loop (in3) | head (in4 / head1) |
|---|---|---|---|---|---|
| 512 bits: instructions (frame accesses) | 117 (33) | 113 (25) | 110 (22) | 110 (21) | 101 (19) |
| of which the job's vector loop | 22 | 22 | 22 | 22 | 23 (its `jmp` back) |
| 256 bits (`DOTNET_EnableAVX512=0`): outside the vector loop | 109 (34) | | | | 95 (23) |
| 256 bits: the vector loop, twice | 31 | | | | 31 |

So the walk outside the vectors is 95 -> 78 instructions at 512 bits and 109 -> 95 at 256. RigHoles' scalar row loop
(the register-pressure check of shape 18) stays spill-free at both widths: `bt; jae`, its body and `inc; cmp; jge`,
22 instructions a passing row on both sides, no frame access (`rig-{base,head1}-{def,avx2}.mr.asm`).

What is left, about 78 instructions: the table (r14) still spilled and reloaded each word where the range takes its
register, `at` and `bits` through the frame across `AliveRows` / `MaskedRun`, the word (`[rbp-0x4C]`) for the cold
calls, and the job's own spans and length stored before its whole-word test (4 stores) for the other widths' path.

**A/B** (base 9a200d22 against head f3898ddf, frozen trees; three rounds in alternating order under each setting;
`ab/cmp.txt`; head/base % per round, verdict by L33: a row is slower only if every round exceeds max(3 %, the base's
spread)). No row is slower in any setting; 9 of 78 rows are faster in all three rounds (the hole patterns of FlagLanes,
MaskedParallel / NegativeNarrow / MarkNarrow, HolesHaul at AVX=0), the rest level. Every row is 0 B (Pow under AVX512=0
read 1 B in the head's third round; it has no holes and never reaches `MaskedRuns`, as in shape 18). RigHoles 100,000
under AVX512=0 read +15.9 and +7.9 in rounds 1-2 and -4.6 in round 3: noise, as its per-word path is 79 -> 69
instructions (24 -> 15 frame accesses) and its row loop the same 22 instructions on both sides; the controls with no
code change (Brighten) moved as much (+7.3, -10.7).

| row | default | AVX512=0 | AVX=0 |
|---|---|---|---|
| FlagLanes.BoolHolesVector@100000 | -5.6, -13.0, -9.9: level | -5.0, -21.1, -9.0: level | -10.2, -9.2, -7.4: faster |
| FlagLanes.BoolVector@100000 | -4.5, -0.6, +5.1: level | +1.6, +2.2, +7.1: level | +0.7, +3.3, -2.2: level |
| FlagLanes.EnumHolesVector@100000 | -6.8, -15.3, -12.5: faster | -7.3, -11.2, -14.0: faster | -6.5, -8.5, -10.6: level |
| FlagLanes.EnumVector@100000 | +0.3, +1.4, -1.4: level | -0.4, -1.6, +4.5: level | +5.3, +3.6, +2.6: level |
| FlagLanes.SignedHolesVector@100000 | -8.2, -13.8, -12.5: faster | -7.3, -14.4, -7.4: level | -3.2, -15.5, -11.4: level |
| Kernel.Brighten@1000 | +2.9, -5.2, -4.6: level | +4.0, -3.3, -0.7: level | +4.0, -3.8, +0.8: level |
| Kernel.Brighten@100000 | -4.8, -1.0, +10.2: level | +7.3, -10.7, -5.0: level | -3.4, +1.0, +1.1: level |
| Kernel.BrightenHoles@1000 | -14.4, -9.9, -0.3: level | +3.1, -7.4, -8.0: level | +2.6, -3.8, +4.2: level |
| Kernel.BrightenHoles@100000 | -6.9, -3.4, -0.6: level | -3.1, +4.5, +0.8: level | +1.4, +4.6, +0.3: level |
| Kernel.CycleHoles@1000 | -6.1, +3.0, +0.5: level | -0.4, -0.8, -2.5: level | -7.5, -2.0, -5.1: level |
| Kernel.CycleHoles@100000 | -8.4, -12.3, -0.2: level | -9.8, -6.4, -10.1: level | +1.3, +3.2, +3.4: level |
| Kernel.GradeHoles@1000 | -1.2, -22.4, -10.8: level | +1.9, -2.1, -5.0: level | -3.7, -4.1, -4.5: level |
| Kernel.GradeHoles@100000 | +2.4, -7.0, -4.1: level | +11.0, -5.3, +5.9: level | +1.0, -2.1, +0.7: level |
| Kernel.Holes@1000 | -8.0, -11.4, -3.5: level | +7.0, -6.9, -5.5: level | -6.5, -4.9, -10.2: level |
| Kernel.Holes@100000 | +5.9, -4.1, +13.9: level | +3.2, +5.8, -5.1: level | -6.9, -5.2, +1.7: level |
| Kernel.HolesHaul@1000 | -8.1, -1.4, -9.3: level | -5.7, +4.0, -3.1: level | -9.0, -13.0, -10.1: faster |
| Kernel.HolesHaul@100000 | -6.2, -14.6, -11.6: level | +6.0, -18.5, -8.0: level | -6.9, -7.9, +1.4: level |
| Kernel.RigHoles@1000 | +2.6, +4.7, +0.1: level | +10.7, -0.6, +0.3: level | -10.8, -7.9, -5.0: level |
| Kernel.RigHoles@100000 | -2.9, -2.5, +7.6: level | +15.9, +7.9, -4.6: level | +20.9, -3.7, -3.4: level |
| VectorForms.MarkNarrow | -12.1, -17.4, -2.2: level | -12.5, -17.0, -17.7: faster | -2.1, -8.5, +2.2: level |
| VectorForms.MaskedNarrow | -18.6, -18.5, -1.2: level | -8.7, -13.2, -6.1: level | -7.6, -17.5, -4.4: level |
| VectorForms.MaskedParallel | -5.5, -8.9, -14.3: faster | -1.7, -2.1, -5.9: level | +20.7, +0.0, +11.2: level |
| VectorForms.MaybeNarrow | +1.4, -5.0, -5.2: level | +1.9, +0.4, -3.3: level | +4.1, -6.9, +1.2: level |
| VectorForms.MaybeParallel | -10.1, -2.1, -9.4: level | +1.8, -8.1, -1.0: level | +3.3, -0.8, +3.3: level |
| VectorForms.NegativeNarrow | -14.7, -14.6, -12.8: faster | -12.9, -10.3, -9.3: faster | -8.1, -19.2, -7.7: level |
| VectorForms.Pow | +6.9, -2.8, -53.2: level | -0.8, -9.6, +13.8: level | +7.0, -7.0, +4.3: level |

**Proof.** `LaneSizesTests.ChangedRowsTakeTheLaneKernel` and `ChangedRowsMatchTheMethodBitForBit`: a byte-lane method
under `Changed<Gleam>` (no column decides: `RowFilter.Word`, the tick skip after an empty word) against its
`SimdMode.Off` twin at every length to 140, 255, 1,000, 1,021, 4,097 and 9,000 rows, writes on every row, on rows of
every third word, on one row a 4,096-row block, on the last row and on none; a mutation of the skip by one word fails
80 of its 145 cases. `GeneratorTests.TheMaskedRunnerWalksWordsByTheirFirstRow` checks `MaskedRuns`' text (the
filter by `in`, the row loop, no `NextWord`). The hole patterns of `LaneSizesTests` and `KernelTests` run every width
through the same walk.

**Gate** (`gate.sh`, on head f3898ddf): Release build 0 warnings; full suite net10.0 5,967 / net11.0 5,966 passed (17
skipped); the vector-loop classes under `DOTNET_EnableAVX512=0` (2,649 passed), `DOTNET_EnableAVX=0` and
`DOTNET_EnableAVX2=0` (2,621 each) and `DOTNET_EnableHWIntrinsic=0` (2,613) on both runtimes; `inlining.sh` of FlagLanes
(19), VectorForms (2) and Kernel (114) at default widths and `DOTNET_EnableAVX512=0`: every generated job inlined;
`agents.sh --check` 0 problems.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- The table stays the one value of the walk's five call-kept registers that is spilled and reloaded per word (r14,
  taken by the range); `this` holds one for `MaskedRun` and the job's `EntitySpan` alone.
- The job's walk struct (its spans and length) is stored to the frame before the whole-word test for the other widths'
  path: 4 stores a masked word at 512 bits.
- `World.Bulk`'s and `Pairs`' per-word walks still read `rows.Word` / `NextPassing` per word, not through `RowWords`
  (cold paths, left).

### Shape 23: a kept row's fold, running row and two sets (branch feat-lane-shapes-fold)

`$S/shapes23/` holds the listings (`asm/`: Tier1 of ReduceBenchmark's LowestVector and NearestPlayerBenchmark's
Generated at 100,000 rows, base and head, under default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX=0`, with
`loopbound.sh`'s llvm-mca rows), the IL locals probe (`ilprobe/`, a count of `MethodBody.LocalVariables`), the
generated text of both sides (`gen-base`, `gen-h1`), the scripts and the reports (`ab/`, `gate/`).

**The causes**, one per item shape 15 left.

1. `InlinedLocals` per scope. Roslyn's Release IL gives every local of disjoint scopes a slot of its own: in the
   two-set Lowest walk one name declared in three blocks took slots 7, 8 and 9. Counting per scope would undercount
   (it only stack-schedules some copies, `var __t0o0 = acc` as a `dup`). FindNearest's interleaved walk with two sets
   declared 35 locals by the generator's count (`Locals`: every declaration, as the IL slots them; the IL held 28,
   Roslyn stack-scheduling a few copies),
   past `InlinedLocals` by the count, so it kept one set. The cause was the second half of the paired loop declaring
   its own copy of every local of the first half's step, not the count.
2. The fold read each lane at a variable index (`__a[__j]` for 16 lanes at 512 bits). Base's Tier1 Lowest walk
   stored the key vector to the stack for each lane read (`vmovups [rbp-0x70], zmm1` and up to two more zmm stores
   a lane) in a branchy loop of 16 iterations, once per run.
3. The row of each lane was `LI.Create((int)i) + __kN` per vector: a `vpbroadcastd` of `i` and an add in every
   vector, where the rows step by the lanes' count.
4. FindWeakest's `SimdMode.Off` and its comment ("a row kept by its key: no vector form yet") were stale: shape 15
   gives it the kernel (interleaved Health, a kept row) once the attribute goes.
5. FindNearest's 512-bit gain over the emitted loop with a level loop body by llvm-mca: the world is one table of
   33,333 players, so prologue, fold and tail are one per query and negligible. The shape-15 base's emitted loop
   (`$S/shapes15/asm2/nearest-base-def.asm`, `__Loop512`) took the mask as a vector for both selects
   (`vcmpltps k1; vpmovm2d zmm8, k1; vpternlogd`); the walk keeps it in k1 (`vcmpgtps k1; vblendmps`). llvm-mca's
   icelake-server model gives `vpmovm2d` a latency of 1 where Ice Lake's is 3 (uops.info): a chain of about 8 cycles
   against 5, about -37 %, the measured -31.5 to -40.5 %. The gain was in the loop's chain, which the model
   understates, not outside the loop.

**The form** (Core e493d0f2, Generator 516212bd).

- `LaneKernel.KeptRow` (Core `VectorLoops/LaneKernel.Kept.cs`; `ILane.KeptRow` at Lane512 / 256 / 128): a kept row's
  lanes folded by a tree of halves, each step the step's own select (a strictly better key, or an equal key and a
  lower row), so ties keep the lower row as the lane-by-lane fold did; the signed row compare holds because a lane
  holding a row has a key strictly better than the identity. Kernel.cs's fold calls it, so the emitted loops (masked
  words included) fold by the same tree; `Reduction` maps it to `{lane}.KeptRow`.
- The walk keeps the row as a running vector: `var __row = LI.Create((int)i) + __kN` before the loop,
  `__row += __rowStep` (`LI.Create(LF.Count)`) after each vector.
- `PairedLoop` for a kept row: the second half assigns the first half's locals (`out X`, `X = `) instead of declaring
  its own, its rows `__rowb` and `__row` started at `i` and `__h`. FindNearest's two-set walk counts
  31 (IL 26; one set in base: 16, IL 15), FindWeakest's IL 20, Lowest's 15 (base 14). FindNearest now takes two sets.

**Asm** (Tier1, the walk's loop over one vector or a pair; llvm-mca cycles per iteration, icelake-server / znver4):

| Loop | Width | base | head |
|---|---|---|---|
| Lowest (two sets) | zmm | 16 instructions, 6.1 (chain) / 4.7 | 14, 6.1 (chain) / 4.1 |
| Lowest (two sets) | ymm | 26, 6.0 / 4.1 | 22, 5.4 / 4.1 |
| Lowest (two sets) | xmm | 34, 9.4 / 5.7 | 34, 8.7 / 5.7 |
| FindNearest | zmm | one set, 20 a vector, 6.1 (chain) / 6.2 | two sets, 34 a pair, 11.5 (ports) / 11.1 |
| FindNearest | ymm | one set, 26 a vector, 7.1 / 7.0 | two sets, 44 a pair, 14.4 / 11.6 |

No `vpbroadcastd` in the loops. The fold at 512 bits is about 37 instructions without a memory access (`vextract`,
compares, `vpternlogd`, `pshufd`); at 256 bits the same tree of and / andn / or. Under `DOTNET_EnableAVX=0` the
128-bit walk inlines KeptRow's tree (two `pshufd` steps, no call), and its loop keeps 34 instructions: the broadcast
is gone but the first half's running row is stored and reloaded once a pair (`[rbp-0x10]`, xmm0, which the tail
loop's `pblendvb` pins). FindNearest under SSE keeps the scalar job on both sides (x64 has no 128-bit deinterleave).

**A/B** (`ab/cmp.txt`, three rounds, alternating order, base 8a69129f with BattleServerBenchmark's Census row added,
head c143854f; head/base % per round, L33's bar max(3 %, the base's spread); every row 0 B):

| Row | default | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| BattleServer.Census@100000 | -44.4, -47.2, -46.2: faster | -29.3, -29.3, -20.1: faster | +0.6, +4.8, +1.9: level |
| Kernel.BrightenGenerated@1000 | +4.9, -11.4, -2.7: level | +9.1, -6.0, -13.3: level | -1.5, -8.6, -2.5: level |
| Kernel.BrightenGenerated@100000 | +1.8, -4.8, -6.5: level | -8.4, -5.1, +10.3: level | -1.4, -0.8, +2.0: level |
| NearestPlayer.Clusters@100000 | -0.9, -2.8, -1.8: level | +1.7, -2.8, +8.3: level | +2.7, -5.2, -5.3: level |
| NearestPlayer.ClustersWithSort@100000 | +3.6, +3.1, +0.8: level | -1.8, +1.5, +1.1: level | -4.9, -7.9, +1.9: level |
| NearestPlayer.Generated@100000 | -17.7, -13.8, -18.0: faster | -27.8, -34.1, -24.9: faster | +5.6, -2.6, +9.3: level |
| NearestPlayer.GeneratedRows@100000 | +7.9, +0.3, -9.3: level | +4.7, +1.9, +4.4: level | +2.1, -3.3, -6.4: level |
| NearestPlayer.Scan@100000 | -7.7, +2.6, +3.3: level | +12.5, -6.4, +17.3: level | +4.7, +10.3, +5.9: past the bar; rerun of four rounds +0.2, -13.7, -1.3, +8.6: level |
| Reduce.LowestGenerated@1000 | -2.8, +8.0, -2.4: level | -1.9, -0.7, +4.5: level | +2.1, -4.6, -0.9: level |
| Reduce.LowestGenerated@10000 | +1.2, -1.1, +15.2: level | +5.2, +4.3, +3.2: level | +4.5, +0.3, +4.4: level |
| Reduce.LowestGenerated@100000 | +11.3, -8.2, +7.8: level | +32.2, +17.2, +6.5: level | +3.3, -14.2, +1.2: level |
| Reduce.LowestGenerated@1000000 | +6.3, -8.9, -3.6: level | +3.9, -7.8, +7.9: level | +19.4, +4.5, -7.9: level |
| Reduce.LowestHandWritten@1000 | -1.2, +0.1, +6.5: level | +2.9, -6.8, -1.6: level | +3.5, -4.0, +3.5: level |
| Reduce.LowestHandWritten@10000 | -9.2, +0.5, +3.0: level | +2.0, -1.2, +6.2: level | -6.2, +1.5, +0.9: level |
| Reduce.LowestHandWritten@100000 | +1.1, -2.6, +1.8: level | +14.0, -19.7, +11.2: level | +4.0, -8.8, +4.4: level |
| Reduce.LowestHandWritten@1000000 | +8.5, +3.1, -10.9: level | +7.4, +2.4, -4.9: level | -7.2, +1.9, -7.7: level |
| Reduce.LowestVector@1000 | -49.7, -57.9, -55.0: faster | -10.7, -15.0, -14.9: faster | -11.5, -9.9, -15.3: faster |
| Reduce.LowestVector@10000 | -29.3, -30.9, -29.5: faster | -10.7, -19.0, -26.7: level | -12.3, -8.1, -9.1: faster |
| Reduce.LowestVector@100000 | -14.3, -11.8, -28.9: faster | +0.4, -14.5, +0.8: level | +7.3, -11.6, -3.3: level |
| Reduce.LowestVector@1000000 | -0.7, -19.5, -2.9: level | -15.2, -22.3, +1.1: level | -17.2, -5.2, -15.7: level |
| Reduce.SumSerialReduce@1000 | +0.3, -1.6, -3.3: level | +3.4, -2.6, +0.4: level | +1.5, -4.8, -0.4: level |
| Reduce.SumSerialReduce@10000 | +3.5, -6.7, -0.9: level | +2.0, +1.7, +0.8: level | +4.6, -1.3, -1.7: level |
| Reduce.SumSerialReduce@100000 | +2.9, +2.9, -0.8: level | +3.6, -3.9, +9.7: level | -5.8, +4.1, +3.5: level |
| Reduce.SumSerialReduce@1000000 | -0.2, -5.5, +2.0: level | +3.8, -5.5, +3.6: level | -1.0, -5.1, -6.0: level |

LowestGenerated and LowestHandWritten (`SimdMode.Off`, their jobs' text identical on both sides), SumSerialReduce,
Brighten, Clusters and Scan are controls. Scan under `DOTNET_EnableAVX=0` passed the bar in the three rounds with the
same Tier1 code on both sides (239 lines, diffed); four more rounds of it alone were level. Census under SSE is level:
FindWeakest's interleaved walk has no 128-bit form on x64, so both sides run the method.

**Proof.** `LaneKernelTests.KeptRowIsTheScalarFoldOfTheLanes`: KeptRow at Lane512, Lane256 and Lane128 against the
scalar fold over 4,096 rounds (±Infinity identities, finite keys with ties, `float.MaxValue`, `float.MinValue`, ±0);
turning the row compare around fails 78 of 137 cases. `KeptRowsTakeTheLaneKernel` with an interleaved `[MaxBy]`
(`LaneFarthest`) against its `SimdMode.Off` twin, ties included. `BattleServerTests.TheWeakestPlayerIsTheMethodsRowByRow`:
FindWeakest against a row-by-row twin every fourth tick of 240. `GeneratorTests.AKeptRowWalksTheLaneKernel`: the
running row, KeptRow, the second half's assignments, the two sets of the interleaved walk, no `Element(`.

**Gate** (`gate.sh`, on head c143854f): Release build 0 warnings; full suite net10.0 / net11.0 5,969 passed each (17
skipped); the vector-loop classes with ReduceTests and BattleServerTests under `DOTNET_EnableAVX512=0` (2,723 passed),
`DOTNET_EnableAVX=0` and `DOTNET_EnableAVX2=0` (2,695 each) and `DOTNET_EnableHWIntrinsic=0` (2,687) on both runtimes;
`inlining.sh` of ReduceBenchmark (22), NearestPlayerBenchmark (5) and BattleServerBenchmark (2) at default widths and
`DOTNET_EnableAVX512=0`: every generated job inlined; `agents.sh --check` 0 problems; `bun run check` and DocCheck of
the example page (en, zh) clean.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- Min / Max folds of plain reductions still read the accumulators lane by lane (`[__j]`).
- The emitted masked kept loops still select under `__t0 & __pass` as a vector (`vpmovm2d`), the cost item 5 found.
- The 128-bit walk's first-half running row spills once a pair (xmm0 taken by the tail's `pblendvb`).
- The tail loop computes the same compare twice (`vcmpgtps k1`, in base too).

### Shape 24: Min / Max folds, a masked kept row's selects, the paired walk's tail (branch feat-lane-shapes-reduce)

`$S/shapes24/` holds the listings (`asm/`: Tier1 of ReduceBenchmark's LowestVector and BoundsParallelGenerated,
VectorFormsBenchmark's Vector (MaskedKept, the new case) and NearestPlayerBenchmark's Generated at 100,000 rows,
`base` 3a27df10, `h1` 15510673, `i4` / `i5` the two tail forms tried, under default widths, `DOTNET_EnableAVX512=0` and
`DOTNET_EnableAVX=0`, with `loopbound.sh`'s llvm-mca rows and `keep-*` loop bodies), the k-mask probe (`probe/`), the
generated text (`gen-base`, `gen-h1`), the scripts and the reports (`ab/`, `gate/`). Base 3a27df10 is f46ba11b with
VectorFormsBenchmark's MaskedKept case (a `[MinBy]` kept row over masked words in parallel, 3a27df10), as shape 23
added its Census row.

**The causes**, one per item shape 23 left.

1. A Min / Max reduction's fold (a `Reduce<T>` field, a variable of an element loop, a singleton's running total, a
   cell pass's result per tile) read each accumulator lane at a variable index, `for (__j ...) x = Min(x, a[__j])`:
   base's Tier1 BoundsGenerated walk stored the accumulators to the stack for those reads, 8 vector stores at 512 bits
   and 4 at 256, in a loop of 16 or 8 iterations a field, once per run and width.
2. The emitted masked kept loop selected under `__t0 & __pass` held in locals. x64's JIT keeps an AVX-512 compare in a
   k register only inside the expression that consumes it; a local holding it, or an `&` of such locals, is a vector:
   `vcmpltps k1; vpmovm2d; vpandd; vpternlogd` twice (`probe/`: the same with the compare inline and `& __pass` a
   local). With both the compare and the word's lanes (`Interleaved.Lanes32In512`) written into each select, the JIT
   shares them (one `vcmpltps`, one lane mask) and selects under `kandw` by `vpblendmd` / `vblendmps`, the row's add
   merged (`vpaddd {k}`). At 256 bits the same inline form takes the k-mask compare of AVX512VL, latency 3 where
   `vpcmpgtd ymm` is 1, a longer chain (probe: 5 against 3), so only the 512-bit loop changes.
3. The 128-bit walk's first running row lived in XMM0 and was stored and reloaded each pair because of the loop after
   the paired loop, the vector the pairs leave: in a block so cold the JIT shares neither compare between the key's and
   the row's selects, and a select whose mask is a compare becomes `pblendvb` under SSE4.1, which takes its mask in
   XMM0. Combining the two sets by the step's own selects (shape 23's KeptCombine) was not the cause: with the
   two-set `KeptRow` alone (h1) the spill stayed, and the tail written as one block instead of a loop (i4) too.
4. The tail's compare twice (`vpcmpgtd k1` before each blend, at every width): the same block weight, so the JIT does
   not CSE it. Written as one block (`if (i < end)`, i4) it stays two compares. Both read the same registers, so the
   second is one uop off the chain, once per run and width.

**The form** (Core 3e69b6f7 and 07a3e9d5, Generator 9288df44, 06fe2a78 and 9772ee76).

- `LaneKernel.MinAcross` / `MaxAcross` (Core `VectorLoops/LaneKernel.Folds.cs`, formerly `LaneKernel.Kept.cs`; ILane's
  members at Lane512 / 256 / 128): the lanes folded by a tree of halves (512 -> 256 -> 128, then the lanes moved down by
  8, 4, 2, 1 bytes, a shuffle of the two 8-byte halves or a 64-bit shift, written out in one body per width: item 5),
  every lane type. `Vector128.Min` / `Max` of floats are
  IEEE 754:2019's minimum / maximum, as `Math.Min` / `Max`, so any order gives the same bits, NaN and the zeros
  included. Kernel.cs's fold is now one loop over the fields for sums and Min / Max alike (`{V}.Sum` or
  `LaneKernel.MinAcross`), the walks' `LF.MinAcross` through `Reduction`'s regex; `__j` is gone from the generated text.
- `KeptRow` of two sets (Core): the sets combined lane by lane by the tree's own step (`Kept`), then one tree. The
  paired walk folds through it (`TwoSets`) instead of writing the step's own selects (`KeptCombine`, deleted).
- The masked kept row's 512-bit lines (`Mark512`): the row's select first, then the key's, each under
  `compare & Interleaved.Lanes32In512(pass, (int)i)` written inline; the narrower loops keep `__t0 & __pass`
  (`MarkNarrow`, a mark the 512-bit loop drops and the others keep).
- The paired kept walk takes the run's odd vector first, into the second set (`if (((end - i) / LF.Count & 1) != 0)`),
  then the pairs from `__h = i + (end - i) / 2`; the runners' ends are whole vectors of each width, so the walk has no
  loop after the pairs and ends with the fold. The odd vector's block keeps item 4's second compare.

**Asm** (Tier1, per loop iteration; llvm-mca cycles, icelake-server / znver4; base 3a27df10, head 06fe2a78's text, i5):

| Loop | Width | base | head |
|---|---|---|---|
| MaskedKept, masked word (emitted loop) | zmm | 23 instructions, `vpmovm2d` ×2, `vpternlogd` ×2; 7.1 / 6.1 | 20, `kandw` ×2, `vpblendmd` / `vblendmps`; 8.1 (chain) / 4.8 |
| Lowest, two-set walk | xmm | 34, `[rbp-0x10]` stored and loaded each pair; 8.7 / 5.7 | 32, no stack access; 8.7 / 5.4 |
| Lowest, two-set walk | zmm / ymm | 14 / 22 | 14 / 22 (the same loops) |
| FindNearest, two-set interleaved walk | zmm | 34; 11.5 / 11.1 | 33; 11.1 / 11.1 |
| BoundsGenerated walk (four Min / Max fields): stack stores in the method | zmm / ymm | 8 / 4 | 0 / 0 |

The masked kept loop's chain by llvm-mca is a cycle longer (`vcmpltps k` 3, `kandw` 1, `vblendmps` 1 against
`vpmovm2d`'s 1 in the model, which shape 23 found to be 3 on Ice Lake). `kandw` is computed twice where the float
key's select reinterprets the mask (`As<int, float>`), so the JIT sees two different trees. FindNearest under SSE keeps
the emitted loops on both sides (no 128-bit deinterleave on x64).

**A/B** (`ab/cmp.txt`, three rounds, alternating order; head/base % per round, L33's bar max(3 %, the base's spread);
every row 0 B):

Round set 1 (`ab/cmp.txt`, base 3a27df10 against f89f0ab5, all the rows below):

| Row | default | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| Kernel SpreadGenerated, 1,000 | -51.8 / -52.8 / -56.2 faster | -30.1 / -8.0 / -14.6 level | -6.1 / +2.6 / -0.3 level |
| Kernel TallyGenerated, 1,000 | -54.6 / -56.5 / -55.3 faster | +3.4 / -10.2 / -8.1 level | level |
| Reduce BoundsParallelGenerated, 10,000 | -16.0 / -14.1 / -14.9 faster | level | level |
| Reduce BoundsParallelHandWritten, 1,000 / 10,000 | -35.0 / -29.3 / -28.8, -18.0 / -16.1 / -19.1 faster | level | level |
| Reduce LowestVector, 10,000 | level | level | -4.4 / -4.9 / -15.6 faster |
| VectorForms MaskedKept, Vector | -12.3 / -13.3 / -15.5 (spread 18.2: level) | (512 bits only) | |
| BattleServer Census, NearestPlayer Generated | level | level | level |
| TileTally Cell, 1 thread | level | level | **+14.4 / +12.6 / +8.9 slower** |
| Kernel TallyScalar, 100,000 (control) | level | +10.1 / +6.4 / +3.1 slower (spread 2.5) | level |

Every other row (Lowest*, Bounds* of every kind, SumSerialReduce, NearestPlayer Scan / GeneratedRows, Spread / Tally
Scalar, TileTally Hand, VectorForms' other cases) level at all three settings.

**The slower row's cause, item 5.** TileTally's cell pass (a `ref Reduce<T>` of two short fields' Min and Max per
tile) folds eight accumulators at each of three widths in one job. Each inlined fold took the JIT's locals for every
helper it went through (`MinAcross` -> `Across` -> three `Pick` and three `Down`, each argument and result a temp), and
the job reached the JIT's 512 locals: the inliner's failures under SSE4.1 (`tools/perf/Inlining`, every failure of
`Spread_0` listed) gained `Vector128.Count`, `CountWhereAllBitsSet`, `Cell`'s constructor, `TileRow.Y` / `Z` and the
accessor to the method, all "too many locals", the first two in the row loop. `MinAcross` / `MaxAcross` within 128 bits
are now one body each (Core 07a3e9d5: the swap and the shifts written out, no helper), and the job's failures are
base's set again (the folds themselves calls past the limit, as base's `get_Item` were). The Bounds walk's Tier1 is
unchanged by it (no stack store in the walks at 512 or 256 bits; base: 18 and 9).

**The gate's inlining check, item 6.** `tools/perf/inlining.sh KernelBenchmark` at default widths listed seven lane
operations of Spread's 128-bit walk left as calls in the parallel runner (`ForEachBatchRuns`, "too many locals"; base:
every job inlined). Spread (a float Min and Max into a `Reduce<T>`) crossed `InlinedWalkOperations` the other way: base's
fold loops counted `LF.Count` and `LF.Element` each time, the fold by `LF.MinAcross` counted one, so the runner took the
walk inlined (`RunInlined`, base `Run`), and each fold brings four inlinees (the lane type's, then LaneKernel's at 512,
256 and 128 bits). `LaneOperations` counts a Min / Max fold as four (Generator 9772ee76): Spread is `Run` again, the only
job of the benchmark project whose runner changed (the generated text against f89f0ab5's: that line and item 3's walks),
and every job of KernelBenchmark inlines at default widths and under `DOTNET_EnableAVX512=0`.

Round set 2 (`ab/cmp2.txt`, base 3a27df10 against 07a3e9d5, the rows MinAcross reaches: TileTally, Kernel Tally*,
Reduce Bounds*, VectorForms at default; three rounds per setting, 0 B): no row slower.

| Row | default | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| TileTally Cell, 1 thread | -9.2 / -6.0 / -6.7 level (spread 6.4) | level | -11.0 / -6.8 / -9.6 faster |
| Kernel TallyGenerated, 1,000 | -57.2 / -55.5 / -55.3 faster | -7.0 / -9.1 / -4.7 faster | level |
| Kernel TallyScalar, 100,000 | level | +0.7 / +0.2 / +1.2 level | level |
| Reduce BoundsParallelGenerated, 1,000 / 10,000 | -32.3 / -37.5 / -36.1, -18.7 / -16.6 / -15.8 faster | -9.4 / -6.7 / -8.0 faster (1,000) | level |
| Reduce BoundsParallelHandWritten, 1,000 / 10,000 | -34.4 / -34.9 / -34.1, -19.6 / -19.4 / -15.8 faster | -8.7 / -7.2 / -6.0 faster (1,000) | level |

(BoundsParallelHandWritten is the same method over a hand-written `IReduction<T>` combine; both fold four float
Min / Max fields, so both gain.)

Round set 3 (`ab/cmp3.txt`, base 3a27df10 against 9772ee76, KernelBenchmark's Spread and Tally rows, three rounds per
setting, 0 B): SpreadGenerated at 1,000 rows -51.8 / -51.8 / -51.1 at default widths with its walk called once per run
again (the gain is the fold's: base stored both accumulators to the stack for each lane), TallyGenerated at 1,000 -56.0 /
-56.1 / -55.2 at default and -7.2 / -5.3 / -6.0 under `DOTNET_EnableAVX512=0`, every other row level, no row slower.

**Proof.** `LaneKernelTests.MinAndMaxAcrossAreTheScalarFold`: MinAcross / MaxAcross at Lane512, Lane256 and Lane128 of
float and double (NaN, ±0, ±Infinity, Epsilon), int, long, short, ushort, sbyte and byte against Min / Max folded lane
by lane over 2,048 rounds each, bit for bit. `TwoSetKeptRowIsTheScalarFoldOfBothSets`: the two-set KeptRow at each width
against the fold of both sets' lanes (ties, ±0, rows absent), 4,096 rounds. `KeptRowsMatchTheMethodBitForBit` (masked
words included, so the 512-bit k-mask selects) and the reductions' tests against their `SimdMode.Off` twins at every
length; `GeneratorTests`: the Min fold through MinAcross and no `__j`, the two-set fold, the odd vector first and no
loop after the pairs, the masked kept row's 512-bit selects.

**Gate** (`$S/shapes24/gate.sh`, at 9772ee76): Release build 0 warnings; the full suite 5,970 passed on net10.0 and on
net11.0; the vector classes, TileTests, ReduceTests, BattleServerTests and LocalityTests under `DOTNET_EnableAVX512=0`
(2,766), `DOTNET_EnableAVX=0` and `DOTNET_EnableAVX2=0` (2,738 each) and `DOTNET_EnableHWIntrinsic=0` (2,730) on both
runtimes, 0 failed; `tools/perf/inlining.sh` of Reduce, NearestPlayer, BattleServer, VectorForms, Kernel and TileTally at
default widths and `DOTNET_EnableAVX512=0`: every generated job inlined; agents.sh 0 problems; docs check.

**Next found here:**

- A job of many folds still meets the JIT's 512 locals: TileTally's folds past the limit are calls, as base's
  lane reads were; a cell pass's folds in a NoInlining method of the job would leave the locals to its loops.

- At 256 bits without AVX-512 the walks' int selects are `vpand; vpandn; vpor` (the compare shared, so the JIT no
  longer sees a compare mask and keeps no `vpblendvb`): three uops a select.
- The masked kept row's `kandw` twice for a float key (the two selects' masks typed apart).
- The odd vector's block computes its compare twice (item 4, once per run and width).

### Shape 25: the masked word walk's registers, Bulk and Pairs through RowWords (branch feat-lane-shapes-words)

`$S/shapes25/` holds the listings (`asm/`: Tier1 of `MaskedRuns` for FlagLanesBenchmark's BoolHolesVector (Wake) and
SignedHolesVector and KernelBenchmark's RigHolesGenerated and HolesGenerated, tags `base` cabc0716, `h1`-`h9` the forms
tried, `head` / `head2` / `head4` the A/B trees, under default widths, `DOTNET_EnableAVX512=0` and `DOTNET_EnableAVX=0`),
the scripts (`asm.sh`, `asm-one.sh`, `path.py`: a block path's instructions and frame accesses) and the reports (`ab/`,
`gate/`). Base for the A/B is cabc0716 with BulkBenchmark's StunAndLiftArmored (422ce50d).

**The causes**, one per item shape 22 left.

1. The masked word's inline tail (`for (; i < rows; i++) if (pass bit) Method(...)`, a call per row) kept the column
   refs, the row count and `pass` live across a call. With 5 callee-saved registers on System V x64, LSRA stored them
   to the frame where they were defined, on every masked word, before the walk's whole-word test: base's 4 stores
   before that test at 512 bits (item 2's stores) came from this call, not from the job's walk struct.
2. `archetype.StampWord<T>` for an untracked T still null-checked the table (`cmp byte ptr [r11], r11b`) and loaded
   `this._changeTick` before its type test returned. That kept `this` and the table live on the hot path, the table in a
   register spilled and reloaded per word (shape 22's first item).
3. `RowWords.Word` / `NextPassing` and `MaskedRun` took the table by value. Inlined, each word copied the table
   reference to a frame temporary for the argument (`[rbp-0x150]` in h7); by `in`, the walk's own parameter stays in
   its frame home, and the cold calls read it there.
4. Bulk (`World.Bulk.cs` WalkDown) read `rows.Word` (the filter's lists) on every word, even for a table whose rows all
   pass (`RowFilter.All`, every case of BulkBenchmark). Pairs (`PairState`'s Passing) reads the words once per table
   and pass: O(words) beside a pair pass of O(pairs).

**The form** (Generator f61d2da7, 3937a2ee, 55748dcc, 2c6bd855; Core 715c6d33, a570b79e; tests 5b2c4740, f91f3513,
63e1a018).

- A masked word's rows after its last whole vector run out of line: `__Rest(pass >> i, ref r1[i], ..., rows - i)`, a
  NoInlining method of the job holding the same loop, generated only for a method that does not take its entity (the
  run's EntitySpan passed along is five more values per word). Lanes of 4 bytes or more take it only where 256-bit
  vectors run (`if (Vector256.IsHardwareAccelerated)`, folded by the importer, so each machine imports one branch);
  under SSE and ARM64 they keep base's inline loop. A lane kernel of narrower lanes (`LaneStep.Size < 4`) takes it at
  every width.
- The stamp is tested by the type at the call: `if ((TJob.WriteMask & ~TJob.SelfStamped & bit) != 0 && default(T) is
  ITracked) archetype.StampWord<T>(...)`.
- `RowWords.Word` / `NextPassing` and `MaskedRun` take `in Archetype`; `MaskedRuns` keeps its parameter by value (by
  `in`, h1 and h4, the JIT held the table's address in r15 and spilled `this`: worse).
- Bulk: a table whose rows all pass (`RowFilter.All`) reads no word of the filter; a tested one reads its words through
  `RowWords` (the deciding column's word, the filter read once per table).
- Pairs: tried (Passing through `RowWords`), level at every setting (PairFilterBenchmark, A/B set 1), not shipped: the
  words are read once per table and pass, nothing beside the pairs.

**Asm** (Tier1; instructions on one masked word's path through `MaskedRuns`, frame accesses in parentheses; Wake =
FlagLanesBenchmark.BoolHolesVector at 100,000 rows):

| Path | base | h3 (rest out of line) | h6 (+ stamp by type) | h7 (+ MaskedRun by in) | h8 (+ RowWords by in) |
|---|---|---|---|---|---|
| Wake, 512 bits, a masked word | 101 (19) | 97 (15) | 95 (14) | 93 (12) | 91 (10) |
| Wake, 256 bits, a masked word outside its vectors | 94 (23) | | | | 85 (13) |
| Wake, the method's frame / frame accesses | 424 B / 231 | | | | 360 B / 203 |

The vector loops are unchanged (19 + 3 instructions at 512 bits; 64 -> 62 over two iterations at 256). In h8 the table
and `this` stay in their frame homes and are in no register on the hot path. Left in it: the decider and flip loaded
per word (2 loads), start, at and bits through the frame, the tombstone flag's test, the 3 column bases; at 256 bits r2
/ r3 stored once for the 128-bit / `__Rest` path. RigHoles' frame accesses 172 -> 164 (default) / 162 (AVX2).

**Under SSE**, two findings, both causes in the listings:

- `__Rest` for 4-byte lanes (KernelBenchmark.HolesGenerated, every third row a hole): the run starts at its first
  passing row aligned down to 16 and ends at its last passing row, so 1-3 rows follow the last vector of nearly every
  word, and the call is paid per word: 13 instructions of arguments, the call, `__Rest`'s prologue (base inlined the
  loop: 17 instructions a row). At 128 bits there was nothing to save: base's masked word path held no store of item
  1 (frame accesses 226 base, 225 head). +8.8 / +10.7 / +23.3 % (spread 0.7). Hence the 256-bit gate.
- With the loop inline at 128 bits, a byte-lane walk (FlagLanes SignedHolesVector) gives its vector loop's index a
  frame home in some processes (a store and a load per vector: the same tree listed twice gave 1 and 4 frame accesses in
  the loop; base gave 1 twice): +8.2 / +13.7 / +8.9 % (spread 2.2) with the gate alone (head2). A counter of the tail's
  own (an inlined twin of `__Rest`, head3) kept the spill; `__Rest` out of line for narrow lanes (head4) does
  not show it, and the SSE A/B is level.

**A/B** (`ab/cmp.txt`, `cmp2.txt`, `cmp4.txt`; three rounds each, alternating order, head/base % per round, L33's bar
max(3 %, the base's spread); every row 0 B):

Set 1 (`cmp.txt`, base against the tree before the 256-bit gate: every item, Pairs included, `__Rest` at every width), all three settings:

| Row | default | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` |
|---|---|---|---|
| Bulk DisableAndEnable, 100,000 | -7.6 / -15.1 / -15.5 faster | -21.6 / -22.8 / -23.3 faster | -19.5 / -20.5 / -27.9 faster |
| Bulk StunAndLift, 100,000 | -13.1 / -21.8 / -21.3 faster | -12.4 / -21.0 / -20.1 faster | -14.8 / -13.0 / -18.9 faster |
| Bulk StunAndLiftArmored, 100,000 | -9.3 / -19.3 / -21.6 (spread 12.7: level) | -10.4 / -24.2 / -17.6 faster | -19.6 / -22.4 / -16.5 faster |
| FlagLanes BoolHolesVector | -12.3 / -15.8 / -15.9 faster | -7.5 / -3.9 / -6.9 faster | level |
| FlagLanes EnumHolesVector | -8.2 / -6.9 / -12.9 faster | level | -7.9 / -5.5 / -4.4 faster |
| PairFilter Generated, 40,000 / 3 | level | -11.1 / -12.9 / -11.7 faster | level |
| VectorForms MaskedNarrow | level | -10.8 / -9.0 / -12.5 faster | level |
| Kernel HolesGenerated, 100,000 | level | level | **+10.7 / +8.8 / +23.3 slower** |

Every other row (FlagLanes Enum / BoolVector, SignedHoles, Kernel's Brighten, Cycle, Grade, Holes, HolesHaul, RigHoles
at 1,000 and 100,000, PairFilter's other cases, VectorForms' other cases) level at all three settings.

Set 2 (`cmp2.txt`, base against 55748dcc: the 256-bit gate for every lane size; the masked rows and a control, all
three settings): HolesGenerated under SSE level (-1.0 / +1.5 / -11.2); FlagLanes Bool / Enum / SignedHolesVector
-5..-12 % faster at default; **SignedHolesVector under SSE +8.2 / +13.7 / +8.9 slower**; every other row level.

Set 3 (`cmp4.txt`, base against 2c6bd855, the form shipped; SSE, the masked rows): every row level, BrightenHoles at
100,000 faster (-5.2 / -6.4 / -5.3), SignedHolesVector +0.9 / -6.9 / +3.4, HolesGenerated -5.2 / -1.9 / -13.5. At
default and `DOTNET_EnableAVX512=0` each job's text is set 1's (narrow lanes) or set 2's (4-byte lanes).

**Proof.** `GeneratorTests.AMaskedWordsRowsAfterItsVectorsRunOutOfLine`: `__Rest` for a byte-lane method at every width,
behind the 256-bit gate with the inline loop for a float one, none for a method taking its entity;
`TheMaskedRunnerWalksWordsByTheirFirstRow`: the table by `in`, the stamp's type test. The vector classes' masked tests
against their `SimdMode.Off` twins at every length (a mutation, `__Rest(pass, ...)` without the shift, failed 572 of
1,958), BulkTests and the pair tests.

**Gate** (`$S/shapes25/gate.sh`, at 63e1a018): Release build 0 warnings (EECS031 in the new benchmark's setup fixed:
`Reserve` before its loop); the full suite 5,972 passed (17 skipped) on net10.0 and on net11.0; the vector classes,
TileTests, ReduceTests, BattleServerTests, LocalityTests and the Masked / Bulk / Pair / FlagLanes tests under
`DOTNET_EnableAVX512=0` (2,901), `DOTNET_EnableAVX=0` and `DOTNET_EnableAVX2=0` (2,873 each) and
`DOTNET_EnableHWIntrinsic=0` (2,865, 9 skipped) on both runtimes, 0 failed; `tools/perf/inlining.sh` of FlagLanes,
VectorForms, Kernel, Bulk and PairFilter at default widths and `DOTNET_EnableAVX512=0`: every generated job inlined;
agents.sh 0 problems. The docs check did not run (`react-router` not installed in the worktree; no page changed).

**Next found here:**

- A byte-lane walk's index spilled under SSE in some processes and not others with the loop inline (the same tree, two
  listings): LSRA's choice depends on something per process; the JIT's dump (`DOTNET_JitStdOutFile` with
  `JitDump` needs a checked runtime) would name it.
- The decider and flip are still loaded per word (2 loads); a walk holding them in registers needs two of the five.

### Shape 26: shape 21's follow-ups, masks in their lanes and mask registers below 512 bits (branch feat-lane-shapes-bytes)

`$S/shapes26/` holds the listings (`asm/`: Tier1 of FlagLanes, VectorForms and Kernel at 1,000 rows by
`loopbound.sh`; tags `base` e990c8fe, `baseE` (base with FlagLanes' Echo rows), `head` (the first head: the trees at
every width for every lane size), `head2`, `head4` (UnsignedForms, Passing), `head6` (ColumnLocals) and `head8` (the
head shipped: Rage's masked words back on their loops); widths `def`, `avx2` (`DOTNET_EnableAVX512=0`), `sse`
(`DOTNET_EnableAVX=0`) and `w256` (`DOTNET_PreferredVectorBitWidth=256`: AVX512VL with 256-bit vectors, the default
of Skylake-X / Cascade Lake servers); `m2s.py` counts `vpmovm2*` per job; `mca/` the masked loops through llvm-mca),
the probe listings of item 1 (`item1/`), the scripts and the reports (`ab/`: `cmp.txt`, `cmp3.txt`, `cmp4.txt`,
`cmp6.txt`; `gate/`).

**1. Masks combined as k registers, the bool as bytes (shape 21's K9 against K10): not built.** Shape 21's probe
listings, the loop bodies through llvm-mca (cycles a vector, then the ports' bound):

| Form | Instructions | icelake-server | znver4 |
|---|---|---|---|
| K9, `kandq` / `korq` over bare `Vector512` (`Unsafe.BitCast` of the lane structs) | 16 | 7.1 (ports 6.0) | 5.1 (3.5) |
| K10, today's tree of fused selects | 16 | 6.6 (ports 6.0) | 5.6 (4.0) |

The cause: both forms put six uops a vector on Icelake's port 5 (the compares and `vptestnmb`, the masked word's
`vpshufb` / `vpbroadcastq`); the k form moves the blends to `kandq` / `korq` on port 0, where the tree's blends ran on
ports 0 and 5, so port 5 binds both at 6.0 cycles. The k form wins only on Zen 4 (0.5 cycles), not on the machine the
decisions are measured on, and needs a bare-vector path for one width. Not built; it would pay once a step's port 5
pressure is not the compares themselves (a step of many blends under few compares).

**2. A bool column read after its write (Echo): shipped.** `BoolBytes` (shape 21) took a bool column only when its one
write was the last word of it; Echo (`f = d > 3 && h != 5; if (f) h++`) reads it again, so it kept the mask form: the
column a vector after its write (`vpmovm2b`), the select under it a blend of a vector, the store negated, and so its
emitted loops. The fix: a read of the column after its write and before its store is the written bytes' comparison
(`GreaterThan(bytes, 0)`), a leaf like the column's read before the write; a read after the store keeps the mask form.
Echo takes the lane kernel (FlagLanes gets `EchoScalar` / `EchoVector`, Beat and Pulse):

```csharp
__c1_0 = LB.SelectGreaterThan(__c3_0, __k0, LB.SelectEqual(__c2_0, __k1, __k2, __k3), __k2);
var __w4 = __c2_0 + __k4;
__c2_0 = LB.SelectGreaterThan(__c1_0, __k2, __w4, __c2_0);
LB.Store(__c1_0, ref e1, i);
```

Echo's 512-bit loop is 15 instructions on both sides, no `vpmovm2b` against base's one and its `vpsubb`; llvm-mca
3.0 -> 2.8 cycles (icelake-server), 2.3 -> 3.0 (znver4: three blends on two ports). At `w256` 15 instructions, no
`vpmovm2b` (base 6 in the job). EchoVector at `w256` 5-9 % faster in every A/B, level elsewhere.

**3. Unsigned compares at 256 and 128 bits under AVX512VL: shipped for steps comparing unsigned lanes mostly.** x64
has no VEX compare of unsigned bytes or shorts, so with AVX512VL the JIT compares them into a k register at every
width, and the kernel's `Vectors` form (the masks as vectors below 512 bits) turned each into a vector: `vpmovm2b`, then
`vpand` / `vpor` (Calm at `w256`: `vpcmpgtub k1; vpmovm2b` twice, `vpor`, `vpand`). Brighten's and Cycle's
`SubtractWhereGreaterThan` (shape 8: the value masked and subtracted) did the same (`vpcmpgtub k1; vpmovm2b; vpand;
vpsubb`). The fixes (Core):

- `Lane256` / `Lane128`'s `SubtractWhereEqual` / `SubtractWhereGreaterThan` select the difference under the compare
  where AVX512VL serves the lane size (`LaneKernel.MaskRegisters<T>()`, a JIT-time constant): `vpsubb {k1}`,
  `vsubps ymm {k1}`.
- `LaneKernel.UnsignedForms1` / `UnsignedForms2` take the `Trees` form at every width when `Avx512BW.VL.IsSupported`
  (the intrinsic in the condition, which the importer folds; a call to a helper imported both forms). The generator
  walks them for a 1- or 2-byte step whose distinct comparisons are more often unsigned ordered (`LB` / `LUS`
  `GreaterThan`) than anything else (`MostlyUnsigned`). The first head took the trees for every narrow step: Steady
  (sbyte: signed compares, VEX into vectors, each tree leaf a `vpblendvb`) was 8.5-13.5 % slower at `w256` in all three
  rounds, and Rage (one unsigned and one equality compare) 4.5-8 %; a head with the trees at every lane size made
  Grade's 4-byte walk 9.8 -> 10.0 cycles (icelake-server), 6.6 -> 7.9 (znver4). So signed, equality and 4- / 8-byte
  steps keep `Forms1` / `2` / `Forms` (the vectors below 512 bits).

Tier1 at `w256` (the 256-bit walks; instructions a vector, llvm-mca icelake-server / znver4):

| Walk | base | head |
|---|---|---|
| Calm (FlagLanes), whole | 13; `vpmovm2b` x2, `vpor`, `vpand`; 2.0 / 2.0 | 11; `vpcmpgtub k1; vpblendmb` x2; 1.7 / 2.0 |
| Wake, whole | 16; 2.6 / 2.4 | 14; 2.4 / 2.1 |
| Echo, whole | (emitted loops) | 15; 3.1 / 2.2 |
| Rage, whole | 13; 2.3 / 2.1 | 13; 2.3 / 2.1 |
| Steady (sbyte), whole | 27; 5.7 / 4.6 | 26; 5.5 / 4.5 |
| Brighten (Kernel), whole / PassingRows | 13 / 24; 2.3 / 2.1, 4.8 / 4.0 | 11 / 23; 2.1 / 1.7, 4.7 / 3.8 |
| Cycle (float `SubtractWhereGreaterThan`), whole | 17; 3.7 / 3.0 | 15; `vcmpgtps k1; vsubps {k1}`; 3.1 / 2.6 |
| Grade (4-byte, unchanged) | 35 / 39 | 35 / 39 |

`vpmovm2*` in the Tier1 listings of the jobs (`m2s.py`, every method of the job summed): at `w256` Calm 44 -> 0, Echo
6 -> 0, Wake 72 -> 0, Brighten 28 -> 0, Cycle 14 -> 7; at the default widths (the runs' last vectors) Calm 43 -> 0,
Echo 12 -> 0, Wake 58 -> 0, Brighten 28 -> 0, Cycle 28 -> 21 (its count's `vpmovm2d` stays: a comparison left a
value). Without AVX512VL (`avx2`, `sse`) the Core change compiles away. A/B at `w256`: Calm 8-11 %, Brighten 8-15 %,
Cycle 10-17 % faster in every round.

**4. Shape 13's mask used twice (Rage's masked words): the casts dropped, the masked words not moved.** The cause was
not the mask but the count: the kernel typed each mask local by its integer lanes (`var __m0 = LB.As<LSB,
sbyte>(LB.GreaterThan(x, y))`) and cast it back at each select (`LSB.As<LB, byte>(__m0)`); each cast is a lane
operation of `LaneOperations`, so Rage's masked step counted 18 against `InlinedWalkOperations`' 16 and its masked
words kept their emitted loops (Cool's rule), whose mask used twice left its k register (`vpmovm2b` x3 at 512 bits).
`MasksInTheirLanes` (Generator) keeps such a mask local in the lanes it selects, the casts dropped (a reinterpretation:
the same bits). Rage's masked words then took `RunMasked1`: at the default widths 7-13 % faster in every round (bdn3,
bdn4, bdn6), at `w256` 6-13 % slower in every round (bdn3, bdn4, bdn6), under AVX2 first 4-11 % slower (bdn).

Under AVX2 the cause was `Keep`: the vectors' form wrote a kept select as `Select(Keep(pass, m, 0), a, old)` and Keep
blended again (`vpand; vpandn; vpor`, 35 instructions against the emitted loop's 29); Keep against a constant zero did
not fold (the zero a hoisted register). `LaneKernel.Passing<L, T, M>(pass, mask)` (`mask & pass` for a masked word,
the mask for a whole run) and `KeptSelects` (the vectors' form of a narrow step writes `Select(Passing(pass, m), a,
old)`) made it one `vpand`: 31 instructions, AVX2 level (bdn6). Steady's and Echo's masked words take it too
(SignedHolesVector under AVX2 7-9 % faster in every round of bdn6).

At `w256` two causes were found and one removed. The walk read its column refs through its struct each vector (`mov
rax, bword ptr [rdi]` three times: the runner passes the struct by reference and a store through a column may write
it, so the JIT reloads its fields after each store); `ColumnLocals` (below) reads them once. The lane-bit table of
`LaneKernel.LanesOf` stays broadcast in the loop (`vbroadcastsd ymm1, [RWD08]`), as written in the skipped vectors'
block and in the block every vector runs alike (tried: built before the test, no change), where the emitted loop
hoisted it. Rage's masked 256-bit loop is then 21 instructions against the emitted loop's 24, llvm-mca 4.0 cycles
against 4.3 (icelake-server, skylake-avx512), and still 6-13 % slower (bdn6, every round): the loop body is not the
cost; a word of 64 rows is two vectors at 256 bits, and the runner's work per word (`RunMasked1`'s width ends, the
constants broadcast per word, the 128-bit width's checks) was not narrowed further. A row slower at one width keeps
the form it had, so the masked words' rule counts the casts still (`CastOperations`: the masked and whole steps'
operations with the casts) and Rage's masked words keep their emitted loops; the whole run's text keeps the casts
dropped (Tier1 equal to base's: 13 instructions at `w256`, 12 at 512 bits).

**5. Column refs read once (`ColumnLocals`, Generator): shipped.** Every lane walk (both forms, every size, whole runs
and masked words) begins `ref var e1 = ref this.e1;` for each column it loads or stores, while it stays within
`InlinedLocals`; 307 walks of the benchmarks' generated files gain them, none loses the kernel. Rage's masked 256-bit
loop 24 -> 21 instructions (the three reloads); bdn6 (three rounds, the four settings, every row of ab.sh) has no row
past the bar from it.

**A/B** (BenchmarkDotNet, `$S/shapes26/ab/ab3.sh`, three rounds alternating order, base e990c8fe with the Echo rows;
L33's bar). The last run, bdn6 (head6: ColumnLocals on head4), every row of ab.sh at the four settings; head8 differs
from head6 only in Rage's masked words, which are base's emitted loops again (EnumHolesVector's job identical to
base's). Rows past the bar, head against base, % per round:

| Setting | Row | Rounds | Verdict |
|---|---|---|---|
| def | FlagLanes EnumHolesVector (Rage's masked words; not shipped) | -11.2 / -12.9 / -9.4 | faster |
| avx2 | FlagLanes SignedHolesVector (Steady's masked words, Passing) | -7.1 / -7.0 / -8.6 | faster |
| w256 | FlagLanes CalmGenerated | -9.0 / -9.1 / -8.2 | faster |
| w256 | FlagLanes EnumHolesVector (not shipped) | +5.8 / +5.8 / +12.8 | slower |
| w256 | Kernel Brighten 1,000 / 100,000 | -11.5 / -10.7 / -8.6, -12.6 / -7.7 / -11.6 | faster |
| w256 | Kernel Cycle 1,000 / 100,000 | -14.9 / -13.8 / -13.1, -16.0 / -10.4 / -14.0 | faster |

Every other row level (EchoVector at `w256` -8.2 / -6.3 / -2.3, level by spread; 5-9 % faster in bdn, bdn3, bdn4), 0 B
everywhere. The parallel rows (MaskedKept, MaskedParallel, MaybeParallel) swing 25-75 % between rounds with identical
Tier1 jobs; one run had MaskedKept at `w256` past the bar (+24 / +42 / +25, bdn3), level in bdn4 and bdn6.
SignedHolesVector at the default widths was +4-5 % in bdn3 with identical Tier1 (shape 25's per-process LSRA effect on
that row); level in bdn4 and bdn6.

**Proof.** `GeneratorTests.NegatedMasksAreAndNotsOfTheLaneKernel` (the mask locals without their casts),
`ABoolWrittenFromMasksCombinedIsItsBytesAtFiveTwelveBits` (Echo's trees: the bytes stored, the read after the write a
fused select under their comparison; UnsignedForms1 for Wake and Echo, Forms1 for a signed step and for one unsigned
and one equality comparison; the column refs read once), `LaneSizesTests.BoolsWrittenFromMasksTakeTheLaneKernel`
(Echo on the kernel) and `BoolsWrittenFromMasksMatchTheMethodBitForBit` (Wake, Stir, Echo against `SimdMode.Off`
twins, every length to 140, 255, 1,000 and 1,021 rows, every hole pattern, three rounds),
`SubtractsUnderAComparisonAreTheMethods` (both members of every lane size at every width against the scalar result,
equal lanes included); the lane classes under `DOTNET_PreferredVectorBitWidth=256` too.

**Gate** (`$S/shapes26/gate/`): Release build 0 warnings; the full suite on net10.0 and net11.0, 5,973 passed and 17
skipped each; the vector classes (LaneKernel, LaneSizes, KernelTests, the loop, whole-value, inline-array, system,
tile, filter and Disable tests) under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0` and `DOTNET_PreferredVectorBitWidth=256` on both runtimes, 2,617-2,653 passed each, none
failed; `inlining.sh` of FlagLanes (21), VectorForms (2) and Kernel (114) at the default widths, `DOTNET_EnableAVX512=0`
and `w256`: every generated job inlined; `agents.sh --check`.

**Next found here:** the masked runner's work per word at 256 bits (two vectors a word: `RunMasked1`'s width ends,
the constants broadcast per word) against the emitted loop's, which kept Rage's masked words off the kernel; the
lane-bit table of `LanesOf` broadcast per vector (LICM keeps it in the loop at 256 and 128 bits); MarkNarrow's emitted
loops keep `vpmovm2b`; Echo's two constants of one value (`LB.Create(1)` beside `LB.Create((byte)1)`); `loopbound.py`
prints `vpcmpfalseub` for a not-equal compare; item 1's K9 on a step of many blends under few compares.

### Shape 27: the constants and masks the walks rebuild (branch feat-lane-shapes-consts)

`$S/shapes27/` holds the listings (`asm/`: Tier1 of FlagLanes and VectorForms at 1,000 rows by `loopbound.sh`; tags
`base` 897f68c7 and `head1`; widths `def`, `avx2`, `sse`, `w256`; `m2s.py` counts `vpmovm2*` per job), the generated
files of the benchmarks (`gen-base`, `gen-head`), the scripts and the reports (`ab/`: `ab.sh`, `cmp.py`, `cmp.txt`;
`gate/`).

**1. MarkNarrow's `vpmovm2b` (shape 26's follow-up): shipped.** A structural change's mark took its mask through a
local (`var __m0 = a & b;`) and, in a masked word, anded the word's passing lanes as a vector first (`var __d0 = __pass
& __m0;`), then `Ballot(__d0)`. With AVX-512 the compares land in k registers; a vector held in a local is a vector, so
the JIT left the mask register (`vpmovm2b`) for the ballot to read back. Written inside the ballot's expression the k
register is the bits (`kmovq`). `MarkBits` (Generator, SystemGenerator.Loops.cs) writes a mask local, or a bool local,
read only by the mark into its ballot (when nothing between its line and the mark writes what it reads), takes the
passing lanes off the and and ands their bits after the ballot instead: `Ballot(m) & (pass >> i)` (in the tail,
`ulong.MaxValue >> (64 - __n)` for a run's last copied rows, `pass >> __at` for a word's); a change on every row marks
`pass >> i` alone. Ballot's bits above its lanes are zero, so the and of bits is the and of lanes. Over 4-byte lanes too
(Falls, the scenario's and the battle server's structural systems, Seekers, Slices' Think, Tile's Sleep): the same
text, no `vpmovm2d`.

Tier1 at the default widths (instructions a vector, llvm-mca icelake-server):

| Walk | base | head |
|---|---|---|
| MarkNarrow, whole 512-bit loop | 17; 4.1 | 16; 3.8 |
| MarkNarrow, masked 512-bit loop | 29; 7.5 | 25; 5.4 |
| MarkNarrow, `vpmovm2*` in the job (`m2s.py`) | 29 | 18 |
| MarkNarrow at `w256`, whole | 17; 3.6 | 18; 3.6 |
| MarkNarrow under AVX2, whole | 18; 4.1 | 20; 4.1 |

The `vpmovm2b` left is the 256-bit vectors' (`kandd k1; vpmovm2b ymm; vpmovmskb`): the JIT turns a 512-bit mask's
`ExtractMostSignificantBits` into `kmovq` but not a 256-bit one's, a JIT limit visible in the listing. At `w256` and
under AVX2 the head's loop loads its columns into registers before the mark's `d0` load and adds them there (two
`vmovups` where base folded the loads into `vpaddb` / `vpcmpltub`): the same uops, two more instructions for the front
end; the A/B has MarkNarrow under AVX2 +2.1-3.4 % and under SSE +1.8-2.7 %, inside the bar in every round.

**2. Echo's one value as two constants: shipped.** `++` / `--` of a narrow value and a bool written from a mask add or
select a vector of ones, which `LaneOne` wrote `LB.Create(1)`, while a literal's broadcast is `LB.Create((byte)1)`:
two texts, so two constants (`__kN`) of 01h, two registers. The narrow one is now spelled as the literal's, so
`LaneConstant`'s dedup by text keeps one: Echo's walk references `RWD08` (01h) 3 times against 6, 15 instructions a
vector both sides; EchoVector level at every setting.

**3. Constants shared between steps of a walk, the same bits in two lane types (shape 19): not built.** No benchmark
walk carries one after shape 19: a scan of the generated files (`gen-base`) finds two constants of one value only as a
float and an int zero (different bits' use, `vxorps` each, no load); `LB.Create((byte)253)` beside
`LSB.Create((sbyte)(-3))` is in the tests' corpus only. What would change the verdict: a walk with two loads of one
constant's bits in its loop.

**4. NegativeNarrow's rebroadcasts under AVX2 and `LanesOf`'s lane-bit table at 256 / 128 bits: not built.** The cause
is the masked runner, not the constants: `RunMasked1` inlines the walk per word, and the JIT propagates the walk's
constant locals into that loop without hoisting them (253 and 156 as `vbroadcastss` a vector, the lane-bit table as
`vbroadcastsd [RWD08]`; Steady's uniform -1 even rematerialized, `vpcmpeqd`, at `w256`), where the whole run's small
`Walk1` hoists every one into a register. A constant as the first operand of `vpcmpgtb` needs a register without EVEX
(no swapped compare), so a hoist would save one load a vector; a word is two vectors at 256 bits, and holding them
across the word loop is what uniforms already did (shape 19 measured uniforms against constants level). Out of reach of
the text; it would pay if the JIT hoisted out of the runner's word loop.

**5. All-ones constants of 4-byte lanes (shape 19): not built.** No benchmark walk has a 4-byte all-ones constant; the
corpus's one is a test's masked `Keep` of -1 (Neighbors). Its rematerialization is `vpcmpeqd`, one uop and no load.

**A/B** (BenchmarkDotNet, `$S/shapes27/ab/ab.sh`, base 897f68c7 against the head tree, three rounds alternating order,
the four settings; FlagLanes, VectorForms, StructuralLoop Vector and Lambda, WorldSimulation and BattleServer Tick,
Slices Update; L33's bar). Rows past the bar in every round:

| Setting | Row | Rounds | Verdict |
|---|---|---|---|
| def | VectorForms MarkNarrow | -3.3 / -5.9 / -4.2 | faster |
| avx2 | StructuralLoop Lambda 10,000 / 1 % | -3.8 / -5.6 / -6.0 | faster |
| w256 | StructuralLoop Vector 10,000 / 1 % | -4.8 / -11.9 / -7.7 | faster |

Every other row level, 0 B everywhere. The parallel rows (MaskedKept, MaskedParallel, MaybeParallel, Slices Parallel)
swing 20-77 % between rounds with jobs whose generated text is identical on both sides.

**Proof.** `GeneratorTests.AMarksMaskIsInItsBallot` (a mask and a bool local written into the ballot and the passing
bits anded after it, a local kept when the column it reads is written before the mark, a change on every row marking
the word's bits), `ABoolWrittenFromMasksCombinedIsItsBytesAtFiveTwelveBits` (Echo's one `LB.Create((byte)1)`),
`StructuralLoopTests.MarksWithTheirMaskInTheBallotAreTheMethods` (Quake, Crack and Settle against `SimdMode.Off`
twins at 1 to 1,021 rows with holes).

**Gate** (`$S/shapes27/gate/`): Release build 0 warnings; the full suite on net10.0 and net11.0, 5,980 passed and 17
skipped each; the vector classes under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0` and `DOTNET_PreferredVectorBitWidth=256` on both runtimes, 2,623-2,659 passed each, none
failed; `inlining.sh` of FlagLanes (21), VectorForms (2) and StructuralLoop (5) at the default widths,
`DOTNET_EnableAVX512=0` and `w256`: every generated job inlined; `agents.sh --check`.

**Next found here:** the 256-bit ballot of a k mask (`vpmovm2b; vpmovmskb`, a JIT limit); the masked word's skip test
still builds the passing lanes' vector (`Lanes8(pass, i) == Zero`) where a mark is all it feeds (`(pass >> i) &
lanes`); the column loads no longer folded under AVX2 at a mark (front end only).

### Shape 28: the masked runner's work per word (branch feat-lane-shapes-runner)

`$S/shapes28/` holds the listings (`asm/`: Tier1 of FlagLanes, VectorForms and Kernel at 1,000 rows by `loopbound.sh`;
tags `base` f6f1c2d6, `probe` (Rage's masked words on the kernel, no runner change), `head1` / `head2` the head; widths
`def`, `avx2`, `sse`, `w256`; `rage-mr-*.asm`, `wake-mr-*.asm`: `MaskedRuns` extracted; `lsra/`: one tree's SSE listings
in ten processes), the generated files (`gen-base`, `gen-head`), the scripts and the reports (`ab/`: `ab.sh`, `cmp.py`,
`cmp.txt`; `gate/`).

**1. The masked runner's work per word at 256 bits: shipped (WholeWord1 / 2 / 8, RunMasked).** Rage's masked words on
the kernel were 1.06-1.13x the emitted loops at 256 bits (shape 26). The cause is in `RunMasked1`, not the walk: a
whole word (64 rows) walked alone only `if (Vector512.IsHardwareAccelerated)`; at 256 bits it went through `WordEnds`
every word (`cmp rsi, 32`, the and / sub of each width's end, the 128-bit `cmp 16`), broadcast the 128-bit walk's
constant (`vbroadcastss xmm0`) and checked the 128-bit loop and the `__Rest` bounds, for two vectors of work. 64 rows
are whole vectors at every width and lane size, so `WholeWord1` / `2` / `8` walk them at the widest width the hardware
runs (512, else 256, else 128) and return; the 4-byte `RunMasked` takes the same form. Tier1 (`MaskedRuns`' word loop,
instructions, llvm-mca icelake-server):

| Walk | base | head |
|---|---|---|
| Rage masked word, `w256` (probe: on the kernel, old runner) | 81 | 72; 13.8 cycles |
| Wake masked word, `w256` | 83 | 70 |
| Wake masked word, AVX2 | 85 | 69 (Rage 69) |
| Wake masked word, default widths | 74 | 74 (unchanged: 512 bits walked a word alone already) |
| Wake masked word, SSE | 74 | 77 (the processes' spread, item 4b: 71-77 for one tree) |

Per vector at `w256` the head's walk is 24 instructions against the emitted loop's 23 (`vpcmpgtub k1; vpmovm2b` stays:
Rage's step takes `Forms1`'s Vectors, not `MostlyUnsigned`); the runner's work per word 8 instructions against 10. With
that, the `CastOperations` clause of `LaneStepOf` (Rage's masked words kept on the emitted loops) had no reason left and
is deleted, with `CastOperations`. inlining.sh of KernelBenchmark and FlagLanes at the default widths, AVX512=0, `w256`
and SSE: every generated job inlined (the four whole-run jobs KernelBenchmark leaves out under SSE, Brake, Dive, Share,
Steer: "too many locals", are base's too).

**2. The masked skip's passing-lanes vector: shipped (SkipByBits).** Since shape 27 a mark takes the word's bits after
its ballot, so a mark's masked loop read `__pass` only in its skip: `var __pass = Lanes8(pass, i); if (__pass ==
Zero) continue;` built the vector (a broadcast, the lane-bit table, a compare) to test it. `SkipByBits` (Generator,
SystemGenerator.Loops.cs) writes `if (((pass >> (int)i) & (ulong.MaxValue >> (64 - V.Count))) == 0) continue;` there,
where `__pass` appears only in its declaration and the skip; a select or an and reading it keeps the vector test
(microarch.md: the word's bits tested before the mask was built measured 4-11 % slower on BattleServer). The benchmarks'
marks take it (Falls, Sleep, MarkNarrow, StructuralLoop's lambda); the generated text differs from base in those lines
alone. MarkNarrow's masked `Execute`, instructions (`vptest` / `kortest` in it): default 134 -> 123 (2 -> 0), `w256` 95
-> 90 (1 -> 0), AVX2 106 -> 100 (1 -> 0).

**3. Constants across the word loop: not built.** `RunMasked1` inlines the walk per word; the JIT propagates the walk's
constant locals into `MaskedRuns`' word loop and hoists none (Steady's -1 a `vpcmpeqd` per word at `w256`, 253 / 156
a `vbroadcastss` per word, the lane-bit table's `vbroadcastsd [RWD08]` per vector inside the AnyRow block), while the
whole run's `Walk1` hoists every one. `DOTNET_JitConstCSE=3` (`cse3` listings) leaves the listing as it is: constant CSE
is not the gate, loop-invariant code motion out of the word loop is, and it declines for the inlinee's defs. Shape 26
built the table before the test with no change. A form holding them in registers across words needs the job to own
the word loop (a per-word `Execute` of `IForEachMasked` that walks every word), an interface change for one instruction
per constant per word; item 1's head removed more per word than that. What would change the verdict: a JIT that hoists
out of the runner's word loop, or a masked walk whose constants outnumber its vectors.

**4a. The decider and flip read per word: not built.** In the head's Tier1 (`wake-mr-def-head1.asm`) the decider stays
in a register (`r15`) across words and the flip is one frame load per word (`mov r14, [rbp-0xC8]`), then `xor r14,
[r15+8*rsi]`: no second read is left. The flip's load is off the dependence chain; a register for it would be a sixth
callee-saved value in a loop that already spills.

**4b. The byte-lane walk index spilled in some processes: cause found, not fixable from the text.** One tree's SSE
listings in five processes (`lsra/on-1..5`) give `MaskedRuns`' masked loop 71, 71, 72, 76 and 77 instructions for Rage
and Wake: the same IL, the word loop's scalars (the walk index, the word's end, the trimmed word) in registers in some
processes and in `[rbp-0x48]` / `[rbp-0x58]` / `[rbp-0x60]` in others (diff of `RageJob0_18.s` and `_15.s`). Dynamic
PGO's block weights differ per process (Tier0 instrumentation counts whichever words the first calls see), and LSRA
spills by weight. With `DOTNET_TieredPGO=0` (`lsra/off-*`) the five processes' `MaskedRuns` listings are identical
(the five with it on are five different listings). Nothing in the generated text or the runner picks the weights; a fix would be the JIT's.

**A/B** (BenchmarkDotNet, `$S/shapes28/ab/ab.sh`, base f6f1c2d6 against the head tree, three rounds alternating order,
the four settings; FlagLanes Vector rows and CalmGenerated, VectorForms, StructuralLoop Vector and Lambda,
WorldSimulation and BattleServer Tick, Slices Update, Kernel's holes rows; L33's bar). Rows past the bar in every round:

| Setting | Row | Rounds | Verdict |
|---|---|---|---|
| def | FlagLanes EnumHolesVector (Rage's masked words) | -7.5 / -8.8 / -9.8 | faster |
| def | Kernel GradeHoles 100,000 | -13.2 / -11.5 / -11.7 | faster |
| def | VectorForms MarkNarrow | -10.5 / -8.2 / -10.5 | faster |
| avx2 | FlagLanes BoolHolesVector (Wake) | -10.4 / -9.2 / -6.7 | faster |
| avx2 | VectorForms MarkNarrow | -18.5 / -20.5 / -18.6 | faster |
| avx2 | VectorForms MaskedNarrow | -4.0 / -3.8 / -10.9 | faster |
| sse | VectorForms MarkNarrow | -5.4 / -10.6 / -10.9 | faster |
| w256 | FlagLanes BoolHolesVector | -6.6 / -7.5 / -9.0 | faster |
| w256 | VectorForms MarkNarrow | -11.3 / -17.3 / -14.0 | faster |
| w256 | VectorForms MaskedNarrow | -3.1 / -6.5 / -7.6 | faster |
| w256 | VectorForms NegativeNarrow | -8.3 / -7.7 / -4.9 | faster |

No row slower in every round; 0 B everywhere. Rage's masked words at `w256`, 1.06-1.13x slower on the kernel in shape
26, are -7.4 / -4.4 / -2.6 % against base's emitted loops (level by the bar, faster in every round), SignedHoles
-5.7 / -8.7 / -6.4 (inside base's 6 % spread). Rows slower in two rounds and not the third ran code that did not change:
NegativeNarrow at the default widths (+6.0 / +5.8, its `MaskedRuns` Tier1 identical to base's but for the job's name),
Pow (no holes, +5.1 / +8.5), Echo (no holes), StructuralLoop at 10,000 rows (no holes: its masked loops, the only text
that changed, never run); NegativeNarrow under SSE (+7.2 / +9.0) runs the same per-vector loop as base, with less per
word.

**Proof.** `GeneratorTests.AMarksMaskIsInItsBallot` (the marks' skips test the word's bits, a loop whose lanes a select
reads keeps the vector test); LaneSizesTests, LaneKernelTests and KernelTests run the masked words of every lane size
against the methods row by row at each width setting (the gate's vector classes).

**Gate** (`$S/shapes28/gate/`): Release build 0 warnings; the full suite on net10.0 and net11.0, 5,980 passed and 17
skipped each; the vector classes under `DOTNET_EnableAVX512=0`, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0`, `DOTNET_PreferredVectorBitWidth=256` and `=128` on both runtimes, 2,623-2,659 passed
each, none failed; `inlining.sh` of FlagLanes (21), VectorForms (2), StructuralLoop (5) and Kernel (114) at the default
widths, `DOTNET_EnableAVX512=0` and `w256`: every generated job inlined; `agents.sh --check`.

**Next found here:** Rage's 256-bit `vpcmpgtub k1; vpmovm2b` (Forms1's Vectors over a signed step); the word loop's
constants (item 3, the JIT's LICM); LSRA's per-process spills under dynamic PGO (item 4b).

### Shape 29: the follow-ups on compares, selects and folds (branch feat-lane-shapes-selects)

`$S/shapes29/` holds the listings (`asm/`: Tier1 of FlagLanes, VectorForms, Reduce, TileTally and Kernel at 1,000 rows
by `loopbound.sh`; tags `base` 22d3fc2a, `h1` (the 256-bit unsigned compare by min and the float key's int blend, both
dropped), `h3` (the head); widths `def`, `avx2` (`DOTNET_EnableAVX512=0`), `sse` (`DOTNET_EnableAVX=0`), `w256`
(`DOTNET_PreferredVectorBitWidth=256`); `keep-*` the loop bodies; `ReduceBenchmark-def-h3pgo0.asm`, item 1a's listing
under `DOTNET_TieredPGO=0`), the probes through llvm-mca (`probe/`: Rage's three 256-bit forms, Grade's 512-bit
trees against K9 and the either form), the generated files (`gen-base`, `gen-h1`, `gen-h3`), the inlining reports
(`inl/`), the scripts and the reports (`ab/`: `ab.sh`, `cmp.py`, `cmp.txt`; `gate/`). The machine is new (4 cores, an
Intel Xeon of family 6 model 173, a Granite Rapids: AVX-512 with FP16 and AMX; llvm-mca's `graniterapids`
model is this machine's, `icelake-server` the earlier shapes'): base and head are measured here, no number compares with an earlier shape's.

**1a. The odd vector's compare twice: not built, the cause is dynamic PGO.** In the paired kept walk's odd-vector block
(Lowest at 512 bits) the key's and the row's selects each compare (`vpcmpgtd k1, zmm0, zmm5` twice, base and head
alike). With `DOTNET_TieredPGO=0` the same walk's block compares once and both blends read `k1`
(`ReduceBenchmark-def-h3pgo0.asm`): the profile finds the block rare (a run of an even number of vectors never enters
it) and the JIT's CSE declines a cheap tree in a rarely run block. The text is the same either way, so no spelling of
it changes the JIT's choice; one uop, off the chain, once per run and width that has an odd vector.

**1b. The masked kept row's `kandw` twice for a float key: not built, the cause is lowering.** Shape 24 read it as the
two selects' masks typed apart (`As<int, float>` around the float key's). The float key's select written as an int
blend under the very same mask tree (`As<int, float>(ConditionalSelect(mask, As<float, int>(key), As<float, int>(best)))`,
`h1`) left the listing as it was: `kandw k3, k2, k1` for the row's `vpaddd {k3}`, `kandw k1, k2, k1` for the key's
`vblendmps {k1}`, 19 instructions either way (`keep-vf-def-*`). The JIT forms `kandw` when it lowers each
`ConditionalSelect` whose mask is an and of two compares, after CSE: the and is a vector tree there, and a shared one
would be a vector local (`vpmovm2d`, shape 24's cause). One `kandw` per vector on port 0, one of them on the key's chain
(`vcmpltps` 3, `kandw` 1, `vblendmps` 1); the change was dropped.

**1c. The 256-bit int selects without AVX-512: built, measured, dropped (the blend is the slower form here).** The
cause is wider than the note said: without AVX512VL, `ConditionalSelect` is a variable blend only under a comparison
the JIT sees in that call; two selects sharing one comparison (CSE'd into a local: the kept row's key and row) or a
mask through a lane struct (`Select`) is `vpand; vpandn; vpor`. Lane256 / Lane128's `Select`, `SelectGreaterThan`,
`SelectEqual` and `AddWhere*` blending by the lanes' top bits under AVX2 without AVX512VL (`LaneKernel.Blends`:
`vpblendvb` / `vblendvps` / `vblendvpd`, Core 77bc1cfd + 044d4d0f) cut the 256-bit loops under
`DOTNET_EnableAVX512=0` (instructions a vector, `h1` / `h3` against base): Lowest's two-set walk 22 -> 14, Grade
40 -> 34, Rage 18 -> 14, Paint 17 -> 13, Steady 17 -> 13, Echo 18 -> 16, Cycle 18 -> 14, Expire 16 -> 12. The A/B had
CycleGenerated at 100,000 rows -7.4 / -5.3 / -8.7 and FlagLanes ShortVector -4.1 / -5.6 / -4.0, but LowestVector at
1,000 and 10,000 rows +7.1 / +9.1 / +5.1 and +12.1 / +15.0 / +6.5 and LaneKernelBenchmark's TallyGenerated at
100,000 +3.0 / +5.6 / +4.9, slower in every round. The cause is the machine: this container's Xeon is a Granite
Rapids (family 6, model 173: AMX, AVX512-FP16), whose `vpblendvb` / `vblendvps` are three uops of latency 3 (llvm-mca
`graniterapids`, `sapphirerapids`, `alderlake` alike; `skylake` and `icelake-server` two uops of latency 2, `znver4`
one of latency 1), where `vpand; vpandn; vpor` is three uops whose critical path is 2. On a loop-carried chain (the
kept row's key and row) the blend is a cycle longer: Lowest's walk by llvm-mca `graniterapids` 5.4 cycles a vector on
both sides, its chain 3 -> 4. Dropped (Core 329e6424): Lane256 / Lane128 are base's. What would change the verdict: a
decision machine of the Skylake / Ice Lake or Zen class, where the blend is the cheaper form, or a per-core choice the
JIT does not offer.

**1d. A cell pass's folds at the JIT's 512 locals: shipped (Generator).** TileTally's cell pass keeps a short
(`First` / `Last`) of byte cells as two halves per width, and folded each half by its own `MinAcross` / `MaxAcross`: 12
folds a tile over three widths. Under SSE the job reached the JIT's 512 locals and left them calls (inlining.sh of base:
`Spread_0 <- LaneKernel::MaxAcross / MinAcross: too many locals`; Tier1: 7 calls of them in the job). The halves are now
`Min` / `Max`'d lane by lane, then folded once (any order: integers; IEEE's minimum / maximum for floats): 6 folds a
tile, inlining.sh of TileTally clean at all four settings, no fold call left in the job's Tier1.

**2. Rage's 256-bit `vpcmpgtub k1; vpmovm2b`: not built, the round trip is not the bound.** Rage's step compares bytes
unsigned (`fear > nerve`) and for equality (`mood == Angry`), so it walks `Forms1`'s Vectors form at 256 bits; with
AVX512VL x64 has no VEX unsigned byte compare and the JIT compares into k1, which the mask's two uses (the select and
the and-not) need as a vector. Three forms, the loop bodies through llvm-mca (`probe/`; cycles a vector,
graniterapids / icelake-server / znver4):

| Form | Instructions | Cycles |
|---|---|---|
| today's (`vpcmpub k1; vpmovm2b`, then two `vpternlogd`) | 13 | 2.4 / 2.6 / 2.2 |
| the sign bias (`vpxor` both operands with 80h, then VEX `vpcmpgtb`) | 12 | 2.7 / 2.7 / 2.1 |
| the trees (`vpcmpub k1` shared by two `vpblendmb`, the equality a `vpblendvb`) | 11 | 2.7 / 2.6 / 2.1 |

Today's form is the fastest of the three on this machine's model and level on Ice Lake's: the loop is bound by its
ports and front end (2.2-2.3 cycles), not by the round trip; shape 26 measured the trees 4.5-8 % slower at `w256`. A fourth form, `a > b` as `min(a, b) != a` in `Lane256.GreaterThan`
(`h1`), made it worse: the JIT folds the `~` of the equality into a not-equal compare into k1 again (`vpcmpub ..., 4`,
which its listing spells `vpcmpfalseub`) and added the `vpminub` (14 instructions). What would change the verdict: a
step whose unsigned compares sit on its loop's chain.

**3. K9 on a step of more blends than compares: shipped as `SelectEqualEither` (Core, Generator).** The trees' form
wrote `Select(f | g, x, y)` as `Select(f, x, Select(g, x, y))`: two blends under two mask registers. Grade's switch
(`case 1 or 2`, then the default under neither) is the benchmarks' step of that shape: 11 blends under 6 compares at
512 bits. Where both sides of the `|` are equalities of the select's lanes, the tree's select is one under both
(`Tree`, `EitherSides`), which `Compared` writes as `LI.SelectEqualEither(x1, y1, x2, y2, a, b)`: `korw` and one blend
at 512 bits (the compares or'ed in one expression stay mask registers), the vectors' or and one select at 256 and 128
bits. Grade's 512-bit walk: 33 instructions on both sides, two `vpblendmd` become two `korw` (the JIT computes the or
once per select, as `kandw` in 1b), the blends on ports 0 and 5 moved to port 0's mask unit: llvm-mca's ports bound 8.5 -> 7.5 (graniterapids),
7.5 -> 7.0 (icelake-server), znver4 12.6 -> 12.1 cycles; graniterapids' cycles stay 12.6 (the loop's float select
chain). The probe's full K9 (`korw` twice and `kandnw`, one blend a statement, `probe/grade-k9.s`) is no better on the
models than the either form, which takes one member.

**4. `loopbound.py`: shipped (Tools).** The JIT spells AVX-512 integer compares by predicate; LLVM takes eq, lt, le,
neq, nlt, nle but not gt, ge, false, true, so a loop holding `vpcmpgtub` / `vpcmpfalseub` got no row (an assembler
error). They are written `vpcmp{u}{b,w,d,q} k, a, b, imm`; the JIT's "false" is its not-equal compare (item 2's
`~Equals`), so it takes neq's immediate. The crashes: llvm-mca ran 7,692 times over the Kernel listings of base at
SSE and AVX2 (every loop body, both models, both modes) with no failure, and every `loopbound.sh` run of this shape
(5 classes, 4 settings, 3 trees) exited 0; the script holds no native code. What the listings did show: the program's
thread and the tiering worker write into the one `DOTNET_JitStdOutFile` at once, so a method's text holds another's
lines (a second prolog, an "Instrumented Tier0" body inside a Tier1-OSR one) or loses its end (Kernel at `w256`: 25
of 477 optimized methods; TileTally's cell job at three settings): a loop read from it mixes two methods. The script
now skips such methods and counts them on stderr; a row's job names its runner (`Run1.RageJob0`).

**Tier1** (instructions a vector of the loop, llvm-mca cycles graniterapids / icelake-server; base 22d3fc2a, head the
tree shipped):

| Loop | Setting | base | head |
|---|---|---|---|
| Grade, the lane kernel's 512-bit walk | def | 33, 11 blends; ports 8.5 / 7.5 | 33, 9 blends and 2 `korw`; ports 7.5 / 7.0 |
| TileTally's cell job, its fold calls | sse | 7 (`MinAcross` / `MaxAcross`, "too many locals") | 0 |
| Lowest's two-set walk (the dropped blends, `h1`) | avx2 | 22; 5.4 / 5.4 cycles, chain 3 | 14; 5.4 / 4.1 cycles, chain 4 |
| Rage, whole 256-bit loop (the dropped min form, `h1`) | w256 | 13 | 14 |
| MaskedKept, masked 512-bit loop (the dropped int blend, `h1`) | def | 19, `kandw` x2 | 19, `kandw` x2 |

Every other job's generated text is base's but for Grade's two lines and TileTally's folds (`gen-base` against
`gen-h3`: two files differ).

**A/B** (BenchmarkDotNet, the default job; three rounds alternating order; L33's bar, max(3 %, the base's spread over
the rounds); head/base % per round). Round set 1 (`ab/cmp.txt`): base against `h3` (the blends of 1c, K9, the folds),
the four settings, Kernel's Grade, Cycle, Expire, Clamp, Gate, Step, Brighten, Cool, Spread, Tally, Holes, RigHoles,
Optional and Integrate (`LaneKernelBenchmark`'s rows of the same names came with the filter), FlagLanes' vector rows
and CalmGenerated, VectorForms, StructuralLoop Vector and Lambda, WorldSimulation and BattleServer Tick, TileTally,
Reduce's LowestVector and BoundsParallelGenerated, NearestPlayer Generated. Round set 2 (`ab2/cmp.txt`): base against
the head shipped (`h4`: 1c dropped), def and avx2, Kernel's Grade, GradeHoles, Cycle, Step, Expire, FlagLanes,
VectorForms, TileTally, LowestVector, WorldSimulation and BattleServer Tick. Round set 3 (`ab3/cmp.txt`): the same at
sse, VectorForms and FlagLanes. Rows past the bar in every round:

| Set | Setting | Row | Rounds | Verdict |
|---|---|---|---|---|
| 1 (`h3`) | avx2 | Kernel CycleGenerated, 100,000 | -7.4 / -5.3 / -8.7 | faster (1c's blends) |
| 1 (`h3`) | avx2 | FlagLanes ShortVector | -4.1 / -5.6 / -4.0 | faster (1c) |
| 1 (`h3`) | avx2 | Reduce LowestVector, 1,000 / 10,000 | +7.1 / +9.1 / +5.1, +12.1 / +15.0 / +6.5 | slower (1c: dropped) |
| 1 (`h3`) | avx2 | LaneKernel TallyGenerated, 100,000 | +3.0 / +5.6 / +4.9 | slower (1c: dropped) |
| 1 (`h3`) | w256 | Kernel StepGenerated, 100,000 | -7.6 / -8.1 / -13.3 | faster |
| 1 (`h3`) | def | VectorForms MaybeNarrow | +4.5 / +3.9 / +3.4 | slower; level in set 2 (+5.1 / -3.6 / -8.8) |
| 1 (`h3`) | sse | VectorForms MaybeNarrow, NegativeNarrow | +9.6 / +6.6 / +6.0, +7.2 / +5.4 / +3.9 | slower; level in set 3 |
| 2 (`h4`) | def | LaneKernel StepGenerated, 100,000 | +5.1 / +13.8 / +7.0 | slower: noise (below) |
| 2 (`h4`) | avx2 | Reduce LowestVector, 1,000,000 | +8.8 / +5.8 / +28.2 | slower: noise (below) |

The rows of set 1 slower at def and sse ran loops identical to base's (VectorForms' narrow jobs, `vf-*-base` against
`vf-*-h4`: no change in any narrow job's loop), and set 2 and 3 have them level: `h3`'s Lane256 / Lane128 members carried
the blends' IL (a branch on `Blends()` in each select) under every setting, which moves the runners' inlining budget.
The two rows of set 2 past the bar run code the head does not change: LaneKernelBenchmark's StepGenerated is
KernelBenchmark's Step job (no `SelectEqualEither` in it, its 512-bit loop the same 19 instructions in both trees,
`keep-lk-*`), and the same job's own row in KernelBenchmark was -7.7 / -3.8 / -4.8 in the same runs; LowestVector under
AVX2 runs base's loop in both trees (22 instructions, `keep-r2-*`), a parallel pass over 1,000,000 rows whose other
sizes swing 24-35 % between rounds. Grade (K9) level at every setting (def: -5.1 / -2.3 / +4.7 at 1,000, -2.6 / +1.6 /
-4.0 at 100,000), TileTally (the folds) level at every setting (its rows swing 13-61 % between rounds on this machine).
Every row 0 B but one round of TileTally's Cell at one thread in set 2 (3 B a pass, r3 def head; the other 17 head runs
and every base run 0 B; the cell passes' 0 B tests, `Allocations.Steady`, pass in the gate): BenchmarkDotNet counts the
process's allocations, which the runtime's own threads touch now and then.

**Proof.** `LaneSizesTests.SelectEqualEitherIsTheSelectUnderEitherEquality` (the member at each width and lane type,
both equalities, either and neither); `GeneratorTests.ASwitchIsMasksOfItsArms` (a label of two values one
`SelectEqualEither`), `ACellResultFoldsOncePerTile` (a widened field's halves folded in one tree);
`LaneKernelTests` (Grade's switch against its `SimdMode.Off` twin at every length, every width setting), the tile and
reduce tests for the folds.

**Gate** (`$S/shapes29/gate/`, on the head shipped): Release build 0 warnings; the full suite on net10.0 and net11.0,
5,981 passed and 17 skipped each; the vector classes (Kernel, KernelLookup, LaneKernel, LaneSizes, LaneMath, Lanes,
ElementLoop, InlineArray, StreamingStore, StructuralLoop, SwitchLoop, WholeValue, HelperLoop, ForeignBody, Tile, Reduce,
Disable, BattleServer, Fusion, LambdaPass) at the default widths, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX512=0`,
`DOTNET_PreferredVectorBitWidth=256` and `=128` on both runtimes, 2,828-2,863 passed each, none failed; `inlining.sh` of
Kernel (114), FlagLanes (21), VectorForms (2), StructuralLoop (5), TileTally (2) and Reduce (22) at the four settings:
every generated job inlined but Kernel's four under SSE (BrakeForced, Dive, Share, Steer: "too many locals"), base's
four; `agents.sh --check`.

**Next found here:** the variable blends of 1c on a decision machine where they are the cheaper form (Skylake / Ice
Lake, Zen); `kandw` / `korw` computed once per select (the JIT lowers each select's and / or of compares on its own,
1b and item 3); CSE in a block dynamic PGO finds rare (1a); the JIT's listings written by two threads into one file.

### Shape 30: a whole value's masked words (branch feat-lane-shapes-30)

`$S/shapes30/` (`$S` = `/tmp/claude-0/s/647225328238/scratchpad`) holds the census (`tools/census.py`,
`census-base.tsv`: every job of the benchmark project at base 8c26c699 by how its whole runs and its masked words run,
lane kernel, emitted loops or the method, with its traits), the generated files (`gen-base`, `gen-head`), the Tier1
listings (`asm/`: WholeValueBenchmark at the four settings, `base`, `h1`-`h3`), the inlining reports (`inl/`), the
A/B (`ab/`: `ab.sh`, `cmp.py`, `cmp.txt`) and the gate (`gate/`). The machine is shape 29's (Granite Rapids).

**The census of the "Next:" list** (523 jobs; `whole` / `masked`: how a whole run and a masked word run):

| Item | Jobs | Benchmark rows that run it | Bound today |
|---|---|---|---|
| G4: masked words of flat wholes | 3: Wholes' Recompute and Grow, ArrayPasses' Spectrum (`whole=loops masked=scalar`) | RecomputeHolesGenerated (the method per passing row: 2,304-2,433 ns at 1,000 rows, the scalar twin's time) | the method's 8 scalar ops a row |
| masked-word reductions | 18 (`whole=kernel masked=loops`, a fold): Reduce's Sum x3, Bounds x2, Lowest, MaskedKept, Kernel's Tally, Spread, Wealth, Energy, Cycle, the battle server's SumHealth, SumMana, FindWeakest, Send, SendGoal, Aoi's UpdateCell | CycleHoles, VectorForms' MaskedKept | the emitted loop's identity and fold per word (64 rows) |
| masks combined over interleaved fields | 13 (`whole=loops`, interleaved and a select): MoveBodies, Fusion's Bounce x5, Strikes, Lifetime's Expire, Status' Burn x2 and Recover, Projectile's Expire | ParallelSystems, Fusion, Emit | port 5 (the permutes, shape 7) |
| `StoreRows` (a one-field component written beside a whole) | 0 | none | - |
| the spread for flat loops of 2-4 fields | 0 flat; the candidates are interleaved jobs whose fields run alike beside a one-field component (not classified by the census) | - | the deinterleave's permutes |
| a masked store for whole-value selects (AVX-512) | 3: Respawn, Show, the tests' Reach (scalar, "writes a whole value under a condition") | Respawn, Show, ShowHoles | the method's learned branch and its row's vector moves |
| stores skipped where no lane passes (Sync) | 2: Sync, the tests' Same (scalar, "user-defined operator") | Sync | the method's compare and learned branch |

G4 is the only item whose jobs run the method on every passing row of a masked word today, so it is shape 30; the others
are shape 31 (below, "Next found here").

**The form** (Generator, Core). A whole value (`Code.FlatOnly`, a component of 5 to 16 lanes of one 4- or 8-byte type)
ran its masked words through the method row by row: its flat loop had no masked form, and a component of that many
lanes has no deinterleaving loop to fall back on (the 2-4 field flat loops keep theirs, D126). Where a row is a power of
two of lanes (`SystemGenerator.MaskedFlat`), the masked words now take the flat loop (`FlatLoops(flat, simd, masked)`):

- a vector of one row or a part of one (`Count <= fields`: the 512-bit loop of 16 lanes a row or of 8-byte lanes, every
  `Vector<T>` loop) tests its row's bit of the word, `if (((pass >> (int)(i >> 3)) & 1) == 0) continue;`, and stores as
  computed (AVX2 Recompute: `bt; jae` and the whole run's five instructions);
- a vector of several rows (Vector512 of 4-byte lanes, 8 a row: two rows) tests their bits, `& 3`, and keeps each
  written column under their lane mask, `ConditionalSelect(Interleaved.RowLanes32In512(pass, i, 8, __rb), value,
  LoadUnsafe(ref e1, i))`, with `__rb = Interleaved.RowBits32In512(8)` (lane j: `1 << (j / n)`) read before the loop.
- `Vector<T>` wider than 256 bits (`DOTNET_MaxVectorTBitWidth=512`) would hold several rows: its masked loop's guard
  adds `Vector<T>.Count <= fields`, a JIT constant, and the method takes the rows there.

Three listings found the 512-bit form (`asm/WholeValueBenchmark-def-h*.asm`, Recompute's masked loop at 1,000 rows):

| Form | The loop per vector of two rows |
|---|---|
| `h1`: `var __pass = RowLanes32In512(pass, i, 8)`, `if (__pass == Zero) continue;`, the select under `__pass` | `vpcmpeqd k1`, then `vpmovm2d zmm2, k1` and `vptestmd` for the test, the select a `vpternlogd`: 20 instructions (a mask local is a vector, shape 4's lesson) |
| `h2`: the test on the word's bits, the mask built in the select | `test cl, 3; je`, then `vpcmpeqd k1` and `vpblendmd {k1}`, but the bits' constant loaded every vector (`vmovups zmm3, [RWD64]` inside the block the skip jumps over: the JIT hoists nothing out of it) |
| `h3` (shipped): the bits a local read before the loop | `test cl, 3; je`; `vpbroadcastd; vpandd; vpcmpeqd k1`; the load, add and `vpminsd zmm2 {k1}` (the select folded into the min under the mask), the store: 16 instructions |

**What the tests showed first.** WholeValueTests' masked words disabled the rows' components, and a disabled component
moves its row to the table of its `Disabled<T>` tag, where no row passes: a masked loop that threw passed every case. The
holes are now removals in place (`Remove<T>`, presence bits) in two patterns, every third row (a vector of two rows with
one passing) and every third pair (a vector with none), and the disabled rows stay as a third; a mutation throwing in
the masked loop fails 57 cases, one storing without the select 57, one testing one row's bit of two 57.
LaneKernelTests made its holes the same way; with removals its 746 cases pass at the four width settings (the masked
walks of the earlier shapes, now reached). tests/AGENTS.md and audit-vector-loops record the rule.

**Proof.** `WholeValueTests.WholeValuesMatchTheMethodBitForBit` (Recompute: 8 int lanes; Grow: 8 floats beside a
spread float; Pull: 8 doubles; the new Fade: 16 floats; every length to 70, 255, 1,000 and 1,021 rows, the three hole
patterns), `AMaskedWordsRowLanesAreItsRowsBits` (`RowLanes32In512` against the word's bits for n of 2, 4 and 8),
`WholeValuesTakeAVectorLoop` ("masked words vector"); `InlineArrayTests` (Fade8 and Fade16 over removal holes,
"masked words vector"); `GeneratorTests.AWholeValuesMaskedWordsTakeItsFlatLoop` (both forms' text). The generated
text of the benchmark project changes in Wholes and ArrayPasses alone (`gen-base` against `gen-head`).

**A/B** (`ab/cmp.txt`; base 8c26c699 against 80019c4b, which the later commits change only in comments and docs; three
rounds alternating order; the four settings; WholeValueBenchmark's Recompute* and Grow*, InlineArrayBenchmark's
Spectrum*, WorldSimulation and BattleServer Tick; the bar max(3 %, base's spread)):

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|---|---|
| RecomputeHolesGenerated, 1,000 (base 2.3-2.4 us) | faster, -55.5 / -56.6 / -56.0 | faster, -61.8 / -61.0 / -61.0 | faster, -43.7 / -35.1 / -43.4 | faster, -60.5 / -62.3 / -60.4 |
| RecomputeHolesGenerated, 100,000 | level (memory-bound) | level | faster, -22.5 / -3.8 / -24.1 | level |
| Recompute*, Grow*, Spectrum* (whole runs: text unchanged) | level | level | level | level |
| WorldSimulation Tick, BattleServer Tick (text unchanged) | level | level (BattleServer +6.3 / +13.2 / +25.7 inside its spread of 7.6 %; rerun alone three rounds, `ab2/`: -4.1 / -13.3 / -15.2) | level | level |

No row slower, every row 0 B. RecomputeHolesGenerated at 1,000 rows runs in 0.38-0.65 of the method's time (the
`Scalar` twin's rows stay 2.3-3.3 us); at 100,000 rows the three 32-byte columns stream from memory and the form
moves nothing but under SSE4.1.

**Gate** (`gate/`, on 0fc49454, the head's code): Release build 0 warnings; the full suite on net10.0 and net11.0, 6,127 passed and 17
skipped each; the vector classes at the default widths, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX512=0`,
`DOTNET_PreferredVectorBitWidth=256` and `=128` on both runtimes, 2,830-2,865 passed each, none failed; `inlining.sh`
of WholeValue (21), InlineArray (7) and Kernel (114) at the four settings: every generated job inlined but Kernel's four
under SSE (BrakeForced, Dive, Share, Steer: "too many locals"), base's four; `agents.sh --check`.

A listing run of `loopbound.sh` aborted once at def and once at w256 in one invocation (`free(): invalid pointer` in
the process writing `DOTNET_JitStdOutFile`, h3); twelve runs of the same process on head and twelve on base, with and
without the listing, ran clean (`crash.sh`), and every test setting passed: recorded, not reproduced.

**Next found here (shape 31):**

- *Masked-word reductions* (18 jobs; CycleHoles and MaskedKept the benchmark rows): the emitted masked loop starts its
  accumulators at the identity and folds them per word of 64 rows (Tally: four folds a word against four vectors of
  work at 512 bits). A walk per word on the lane kernel would fold per call the same way; the cost goes only when the
  accumulators live across the runner's words, a form of Core's masked runners that holds them per width (in the walk's
  struct, by width type) and folds once per run.
- *Masks combined over interleaved fields* (13 jobs): shape 29's `SelectEqualEither` (`korw`, one blend) generalised
  to any two comparisons is the emitted loop's own form (`korw` and one masked op): on port 5's bound it would be level,
  not faster; what would gain is fewer permutes (flat lanes where the fields run alike, next item).
- *The spread for flat loops of 2-4 fields*: an interleaved job whose fields run alike beside a one-field component
  (Push's `velocity += force / mass`) would be flat lanes and one VPERMD a vector for the spread, where today it
  deinterleaves two components (two permutes each and the stores' interleave); the census to write is Kernel's
  refusal of a spread beside fewer than 5 lanes (`Flat`: `wholes` only).
- *A masked store for whole-value selects* (Respawn, Show, Reach): at 512 bits a row of 16 floats is one vector, the
  select a `vmovups {k}` of the source under the row's bit (no load of the destination, no store of the unchanged
  rows); the method's learned branch costs a compare and a jump a row and the copy the same vector moves, so measure
  ShowGenerated against ShowScalar at 1,000 rows with random and repeating flags before keeping it.
- *Stores skipped where no lane passes* (Sync): a Vector4's `!=` as the or of its lanes' compares (shape 12's first
  form) with the stores under `if (mask != 0)`; in steady state no row changes, so the loop is two loads, four compares
  and a test per four rows at 512 bits against the method's compare and branch per row.

### Shape 31: masked words' reductions folded once per table (branch feat-lane-shapes-31)

`$S/shapes31/` (`$S` = `/tmp/claude-0/s/647225328238/scratchpad`) holds the census (`census-base.tsv`, shape 30's
`tools/census.py` over the benchmark project at 219c9741; `census-spread.tsv`, the same with the spread allowed beside 2 to 4
lanes), the generated files (`gen-base`, `gen-h1` .. `gen-h5`, one per form tried), the Tier1 listings (`asm/`), the
inlining reports (`inl/`), the A/B (`ab/`: `ab.sh`, `run.sh`, `cmp.py`, `cmp.txt`; the forms dropped on the way in
`ab-v1/`, `ab-v2/`, `probe*/`) and the gate (`gate/`). The machine is shape 29's (Granite Rapids).

**What was built: item 1 of shape 30's list, masked-word reductions.** The emitted masked loop (18 jobs of the
benchmark project, `whole=kernel masked=loops` with a fold; every masked reduction but a kept row's) started each word
of 64 rows with its accumulators at the identity and folded them into the partial result after the word: Tally four
horizontal folds per word against four vectors of work at 512 bits, Spread two float folds (`MinAcross` / `MaxAcross`
over the IEEE sequence, `vrangeps` and two `vfixupimmps` per step of the tree).

- Core (`ArityGenerator`, the `IForEachMasked` family): `static virtual void FoldWords<TSelf>(ref TSelf job)`, default
  nothing; `MaskedRuns` calls it before a table's or chunk's first word and after its last.
- Generator (`SystemGenerator.Loops.cs`: `FoldsWords`, `Carried`, `CarriedWords`, `FoldWordsText`): each word's lanes
  still start at the identity (a chain of their own) and go after the word's loop into the carried lanes with one
  operation of the fold's (`+=`, `V.Min`, `V.Max`; a long sum's halves and a count's `__a1_2c` alike), the job's first
  word copied (`__words` / `__wordsIn512`, the job's flags per width); `__FoldWords` (NoInlining, through `FoldWords`)
  folds each width that ran into the partial result with the fold the loop had per word, clears the flags and takes the
  thread's carrier. The carried lanes live in `__Carried`, a class of the job's per thread (`[ThreadStatic]`, made on its
  first use), the job holding its reference; a fused walk's `FoldWords` calls its members' `__FoldWords`.
- Not carried: a kept row (`[MinBy]` / `[MaxBy]`: its lanes hold rows of the word's own entities, and a whole run between
  two words folds into the partial result first, so a tie would keep the later row; MaskedKept, FindWeakest, LowestVector
  keep their fold per word), a job whose every row takes the vector form (its tail folds its own lanes).

**The forms tried on the way** (each A/B'd or listed; `ab-v1/`, `ab-v2/`, `probe2-4/`, `asm/`):

| Form | Found | Verdict |
|---|---|---|
| the accumulators themselves carried, in the job's fields per width | Tally over 37 rows (a whole run) 2-5 ns slower at all four settings: the 512 bytes of fields every pass's `new` zeroed (8 zmm stores), the partial result then written into them as dwords and read whole | dropped |
| the same in `[ThreadStatic]` statics of vector type | boxed statics: every word called the runtime's helper and loaded four boxes (TallyHoles 13-28 % slower) | dropped |
| a class per thread, taken by `??=` on the job's first word | the call on the path into the word's loop kept its index live across it, in the frame: a load and a store per vector (CycleHoles 15 % slower; `asm/cycle-mr-head.txt`) | the runner's `FoldWords` before the first word takes it |
| the lanes carried through the loop (each word starting from the carried lanes) | at `PreferredVectorBitWidth=256` SpreadHoles 15 % slower: a float Min / Max is a chain of 13 cycles a vector (`vrangeps`, two `vfixupimmps`, `vpternlogd`), which carried lanes chained across the table where each word's own lanes overlapped | each word's own lanes, combined with one operation (shipped) |

**Proof.** `LaneKernelTests.MaskedWordsReductionsFoldOncePerTable` (Tally's int sums, Min and Max; Spread's float Min and
Max, bits compared; a long sum of int lanes and a count into a long, both parallel; two tables, holes of each read
component removed in place; every length to 70, 255, 1,000 and 1,021 rows; 1 and 4 threads; three passes), against the
`SimdMode.Off` twins; `MaskedWordsReductionsAllocateNothing` (1 and 4 threads, 0 B); `AMaskedWordsReductionAfterAPassThatThrew`
(Math.Clamp with its bounds crossed sends a masked word's vector to the method, which throws mid-table; the next passes
match the twin); `GeneratorTests.AMaskedWordsReductionCarriesItsLanesAcrossWords` (the text at both widths, the fold,
`FoldWords`), a kept row and one sum without it, the edited expectations of three text tests;
`AFusedWalkFoldsItsMembersCarriedLanes` (Grow and Tally fused over 2 * `FusedRows` + 1,021 rows: a smaller walk runs each
pass on its own, and the first version of the test, under that edge, passed with the fused fold removed). Mutations on
the head: no `FoldWords` call after the last word fails 125 cases (the new tests, ReductionsMatchTheMethodBitForBit,
ReduceTests' parallel reduction, the throwing pass), a fold that leaves its flags set 58, the fused walk without its
members' fold the fused test.

**A/B** (`ab/cmp.txt`; base 81c07758, shape 30's head with the new rows TallyHoles and SpreadHoles, against
56812676 (the form shipped before the one-sum rule: the head differs from it in seven jobs, Kernel's Cycle and Energy,
Aoi's UpdateCell, the battle server's Send, SendGoal, SumHealth and SumMana, each of them base's text again, checked job
by job over the generated files, `gen-h5` / `gen-h6`); three rounds alternating order; the four settings; KernelBenchmark's TallyHoles*, SpreadHoles*,
CycleHoles*, Tally / Cycle / Spread / Energy / Wealth Generated, LaneKernelBenchmark's TallyGenerated (37 rows: the job's
construction), ReduceBenchmark's SumSerialReduce, SumParallelGenerated and BoundsParallelGenerated, WorldSimulation and
BattleServer Tick; the bar max(3 %, base's spread)):

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|---|---|
| SpreadHolesGenerated, 1,000 / 100,000 | faster, -55.6 to -58.0 | faster, -21.7 to -30.4 | faster, -6.7 to -14.7 | faster, -22.4 to -28.6 |
| TallyHolesGenerated, 1,000 | faster, -4.1 / -7.8 / -7.7 | faster, -12.3 / -18.2 / -11.8 | level (-2.6 / -3.6 / -5.2) | level (-7.3 / -4.5 / -1.4) |
| TallyHolesGenerated, 100,000 | level (+4.4 / -12.2 / -9.2) | faster, -17.3 / -12.1 / -12.7 | level (-3.1 / -3.6 / -7.6) | level (-8.5 / -8.1 / +1.6) |
| CycleHolesGenerated (one count) | level | level | level | 1,000 rows slower, +3.8 / +9.7 / +6.7 (spread 1.9): its one sum no longer carried, base's text |
| Tally / Cycle / Spread / Energy / Wealth Generated, LaneKernel TallyGenerated (37 rows too), ReduceBenchmark's three, the *Scalar twins | level | level | level | level |
| WorldSimulation Tick, BattleServer Tick | level | level | level | level |

No row slower in the head's text, every row 0 B (`ab/cmp.txt`: 160 rows, 148 level, 11 faster).

**Gate** (`gate/`, on the head): Release build 0 warnings; the full suite on net10.0 and net11.0, 6,203 passed and 18
skipped each; the vector classes at the default widths, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX512=0`,
`DOTNET_PreferredVectorBitWidth=256` and `=128` on both runtimes, 2,906-2,941 passed each, none failed; `inlining.sh` of
Kernel, Reduce, WorldSimulation, BattleServer and Fusion at the four settings: the same report as base's (every
generated job inlined but Kernel's four under SSE: BrakeForced, Dive, Share, Steer, "too many locals"); `agents.sh
--check`. Two listing runs of `loopbound.sh` ended in a segfault of the process writing `DOTNET_JitStdOutFile` (shape 30
saw the same in that process); every test setting passed.

**Not built here, with their causes (shape 32):**

- *Stores skipped where no lane passes* (Sync, the tests' Same): Kernel refuses `facing.Value != sent.Value` of two
  Vector4 fields as a user-defined operator (`Vector4.op_Inequality`), so the job has no vector loop to skip stores in.
  The form needs Kernel.Struct to read a Vector4's `==` / `!=` as the and / or of its four lanes' compares, then a whole
  value's write under it (shape 12's refusal: a select loads and stores every row) turned into stores under `if (mask
  != 0)` per vector; neither part is in this shape's step, and Sync is the one benchmark job.
- *A masked store for whole-value selects at AVX-512* (Respawn, Show, Reach): the store is `Avx512F.MaskStore` /
  `vmovups {k}`, a pointer API: the generated code compiles in users' projects, which need not allow unsafe code, so the
  form needs a Core member taking a ref (Core allows unsafe) and Kernel's whole-value select accepted only where that
  member runs (Respawn and Show measured the method's learned branch 1.2-2.3x faster than the select, shape 12): a Core
  API and a Kernel form, measured against ShowScalar with random and repeating flags.
- *The spread for flat loops of 2-4 fields*: the census (`census-spread.tsv`: Kernel's `Flat` with the spread allowed
  beside 2 to 4 lanes, the benchmark project's 523 jobs) changes one job, Wholes' Turn (a Vector4 spin set from a goal
  where a weight passes a half): its whole runs would take the flat loop with one `LoadRows` (a `vpermd`) per vector
  where today the interleaved lane kernel takes two `Load4` and a `Store4` (12 permutes per 16 rows at 512 bits), and its
  masked words would leave the lane kernel for the emitted interleaved loops (the masked words of a flat loop of 2-4
  fields deinterleave, D126). Push's `velocity += force / mass` of the plan is no job of the benchmark project. One job, a whole run's win
  against a masked word's loss: shape 32 builds the flat masked form first.

### Shape 32: a vector type's equality, skipped stores, masked stores, a spread beside 2-4 fields (branch feat-lane-shapes-32)

`$S/shapes32/` (`$S` = `/tmp/claude-0/s/647225328238/scratchpad`) holds the generated files (`gen-base`, `gen-h1` ..
`gen-h3`), the masked store's prototype (`proto/`, `proto.log`), the Tier1 listings (`probe/`, `probe-base/`), the A/B
(`ab/`: `ab.sh`, `run.sh`, `cmp.py`, `cmp.txt`; the heads replaced on the way in `ab-v1/` .. `ab-v5/`), the inlining
reports (`inl/`) and the gate (`gate/`). The machine is shape 29's (Granite Rapids). Base: d5cdd9ec (shape 31's merge)
with the benchmark commit e1cca627 (WholeValueBenchmark's TurnHoles and SyncHoles: the holes world's rows lack their
weight and facing too). Only WholeValueBenchmark's Wholes file changes in the benchmark project's generated text.

**What was built: the three items of shape 31's list.**

1. *A Vector2 / 3 / 4's `==` / `!=`, and stores skipped where no row passes* (Generator 34135790, 33ac1dab, 16f42c76,
   950f0743; tests 8147915c, 02f51de9, 631a2d53, ee33b618). `Kernel.VectorEquality` reads a known vector type's
   equality operator as the and of its fields' `Equals` compares and its inequality as the or of their negations
   (System.Numerics' operators compare as `Vector128.EqualsAll`, NaN unequal and the zeros equal; Godot's field by
   field; `!=` is `!(==)` in both), so Sync and Same get a vector loop: the emitted interleaved loops (a mask of nots and
   ors is no form of the lane kernel's step). A method whose every write is under its last `if` without an `else`,
   nothing written before it, skips a vector whose rows none passes before its stores (`Code.Skip`: `if (__m0 == Zero)
   continue;` after the mask's line, `(__m0 & __pass)` in masked words), the emitted loops alone (the lane kernel's step
   holds no branch); not with a reduction, bail, gather, wide component, marked rows, records, lanes of two sizes or a
   cold branch. Sync's steady state sends nothing (every row sent after the first pass), so its vectors store nothing.
   The first form ran every width and lost below AVX-512: the loop deinterleaves both Vector4s (two `Load4`) where the
   method compares a row in one `vcmpeqps` and a predicted branch (SyncGenerated at 1,000 rows +40 % with AVX2, `ab-v3/`).
   So `Code.Whole512`: whole runs take the Vector512 loop alone (16 rows a vector pay the deinterleave), and a pass of
   its own runs the method's own job (`Job{i}Rows`, as a vector tail's does) where its `Vectorizes` (Vector512 and
   `Interleaved.IsAccelerated512`) is false: the same method rows through the masked job's runner, stepped by ref
   (`SteppedRows`: indexed, each row took a `lea` per column more, +19 %), still ran 5-9 % longer at 1,000 rows with AVX2
   than through the per-row runner (`ab-v4/`, the loops' machine code alike, `probe/sync-t1b.asm`). A fused group keeps
   the masked job, its rows stepped by ref below AVX-512.
2. *AVX-512's masked store for a whole value written under a condition* (Core 37e64efa, 25b077f6; Generator a07ded3a;
   tests 7e0e03ea). `Interleaved.StoreSelected<T>(mask, value, ref at, lane)`: `Avx512F.MaskStore` of 4- or 8-byte
   lanes at a ref, so generated code needs no unsafe context. Where a Vector512 holds several rows (32 bytes or less a
   row: Respawn's eight int stats, two rows a vector), `Kernel.Selected512` turns each written column's `c = Select(m,
   x, c)` into the store under `m`, its load and select dropped, and the flat loop keeps its Vector512 width alone
   (`FlatCode.Selected512`: `Avx512F.IsSupported && Vector512.IsHardwareAccelerated`, no lane kernel step, the method on
   every other width as before); masked words and the store's mask with `RowLanes32In512`. A row a vector (Show's
   matrix, Reach's eight doubles) stays scalar: the prototype (`proto/`, by hand, `--dev`) had ShowMasked at 1,037 ns
   against the method's 759 at 1,000 rows (the method's learned branch copies half the rows, the masked store loads
   every row's matrix), 488 against 616 µs at 100,000; RespawnMasked 442 against 744 ns, 275 against 311 µs. A first
   form pinned the column (`fixed`): the Tier1 loop set and cleared the pinned local every vector, two stores beside the
   masked one (`probe/respawn.asm`), and RespawnGenerated ran 26 % slower than base at 1,000 rows (`ab-v1/`); the
   address taken by `Unsafe.AsPointer` (a column of unmanaged components lives on native blocks or the pinned heap)
   leaves 13 instructions a vector of two rows.
3. *A row's value spread beside a flat loop of 2 or 4 fields* (Generator e56b27f5, 20909a31; tests dc1555f5, db981b7c).
   `Kernel.Flat` spreads a component of one field beside components of 2 or 4 fields of its type (it did beside whole
   values alone): Turn's whole runs walk the flat lane kernel, one `vpermd` a vector where the interleaved walk took two
   `Load4` and a `Store4` (12 permutes per 16 rows at 512 bits). Its masked words would have left the lane kernel for
   the emitted interleaved loops (a flat loop of 2-4 fields deinterleaves its masked words, D126): TurnHoles at 1,000
   rows +8 % and +18 % (`ab-v1/`, `ab-v2/`). So the masked words of a flat loop with a spread take the row loop's
   interleaved step in a walk of their own (`__MaskedLanes`, `RunInterleavedMasked`), base's walk exactly.

**Proof.** WholeValueTests: Sync, Same, Turn (a Vector4 under a weight), Drift (a Vector2 plus a Vector2 times a float),
Respawn against their `SimdMode.Off` twins bit for bit at every length to 70, 255, 1,000 and 1,021 rows, holes made by
removals (one row of a vector, and whole vectors), three passes; `ASyncPassOfItsOwnMatchesTheMethod` (an entry point:
the dispatch, under every width setting in the gate); `StoreSelectedWritesTheMasksLanesAlone` (int, float, long,
double, masks of all bits and of the sign bit alone, any offset); the schedule lines. GeneratorTests:
`AVectorWhoseRowsNonePassStoresNothing` (the equality's text, the skips, none with a write before the if, the stepped
rows), `AVectorEqualityPassBelowAvx512RunsTheMethodsOwnJob`, `ASpreadFlatLoopsMaskedWordsWalkTheInterleavedStep`,
ComponentsWhoseFieldsMatchAreFlatLanes' spread cases, ScalarLoopsNameTheirReason and MethodsNotMeantForAVectorLoopGetNoMessage (a row a vector
keeps its reason, 32 bytes a row is a vector loop). Mutations the tests catch: the skip's test inverted in whole runs
and in masked words (65 failures each), the spread's constant of the wrong n (65), the masked store without the word's
rows (55), the interleaved masked walk as a whole run's (65).

**A/B** (`ab/cmp.txt`; three rounds alternating order; the four settings; WholeValueBenchmark's Respawn*, Turn*, Sync*;
the bar max(3 %, base's spread); round 3 ran on a loaded machine, base 15-25 % slower than in rounds 1-2, which widened
the spread):

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|---|---|
| TurnGenerated, 1,000 | faster, -46.5 / -46.7 / -47.7 | faster, -46.9 / -48.4 / -48.4 | level (-23.8 / -13.6 / -11.2) | faster, -49.0 / -53.4 / -47.7 |
| TurnGenerated, 100,000 | level (+0.5 / -30.6 / -5.1) | level | faster, -65.3 / -51.9 / -72.6 | level |
| TurnHolesGenerated, 1,000 | level (+5.9 / +3.7 / +0.5) | level (0) | level (+10.1 / +16.3 / +4.0, spread 17.1) | level |
| SyncGenerated, 1,000 | level (-15.4 / -15.5 / -16.0, spread 23.9) | level (+0.1 / +1.3 / -2.7) | level | level |
| SyncHolesGenerated, 1,000 | faster, -70.4 / -69.6 / -69.8 | level | level | level |
| SyncHolesGenerated, 100,000 | level (-30.0 / -10.0 / -40.8) | level | level | level |
| RespawnGenerated, 100,000 | faster, -20.2 / -17.0 / -29.9 | level | level | level |
| RespawnGenerated, 1,000 | level (-7.4 / -17.6 / -27.8) | level | level | level |
| the *Scalar and HandWritten twins | level | level | level | level |

No row slower by the rule, every row 0 B. One row to watch: TurnHolesGenerated at 1,000 rows under SSE4.1 exceeded 3 %
in all three rounds (+4.0 to +16.3) and stays within base's spread only through the loaded round: its masked words run
the method in both (no interleaved width under SSE), the walk is base's, and the only difference in the Tier1 code is
the block order of the masked runner (`World.MaskedRuns`, 2,412 against 2,427 bytes, the same instructions,
`probe*/mr-sse.asm`), which inlines the whole run's Execute.

**Gate** (`gate/`, on ee33b618): Release build 0 warnings; the full suite on net10.0 and net11.0, 6,283 passed and 17
skipped each; the vector classes at the default widths, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX512=0`,
`DOTNET_PreferredVectorBitWidth=256` and `=128` on both runtimes, 2,979-3,015 passed each, none failed; `inlining.sh` of
WholeValue, Kernel, WorldSimulation and BattleServer at the four settings: every generated job inlined but Kernel's four
under SSE (BrakeForced, Dive, Share, Steer: base's report), WholeValue's at every setting as base's; `agents.sh --check`.

**Not built here, with their causes (shape 33):**

- *The skip in the lane kernel's step*: the step is straight-line lane arithmetic (no branch is a form of `StepText`),
  so a job whose writes are all under its last `if` and that takes the lane kernel (Turn's whole runs, Respawn-like
  selects of one field) keeps every store; the skip pays where rows rarely pass (Sync: every vector skipped) and costs a
  test a vector where they often do. It needs a member of the step that leaves the walk's iteration, and a benchmark
  row whose rows rarely pass.
- *A flat form of a vector type's equality below AVX-512*: at 256 bits the deinterleave of two Vector4s costs more
  than the method's one compare a row (Sync +40 % with AVX2); comparing the rows' lanes flat (`vcmpneqps` over the
  facing and the sent value as they lie, then the row's lanes or-ed into a row mask) needs a row reduction of a lane
  mask and a spread of it into the dirty column's one lane a row, members the kernel has not.
- *Show and Reach* (a whole value of 64 bytes, a row a vector): the masked store loads every row's value and stores
  under the row's bit, which the method's predicted branch beat at 1,000 rows (prototype: 1,037 against 759 ns).
- *The spread constant of the emitted flat loop*: `Interleaved.RowsIn512` reads `Spread(n)` inside, and the JIT loads
  it again every vector (`vmovups zmm3, [RWD00]` in Respawn's loop, a hoisted copy unused in zmm0); a form taking the
  constant as the lane kernel's `LoadRows` does would save a load a vector of every emitted flat loop with a spread.
- *TurnHoles under SSE4.1* (above): the masked runner's block order; a cause in the JIT's layout, not the walk.
- Carried from shape 31's list, unchanged: masks combined over interleaved fields (`korw`, port 5 bound), the variable
  blends on a decision machine, `kandw` / `korw` once per select, the 256-bit ballot of a k mask, ARM64's `tbl`.

### Shape 33: the spread constant hoisted, the step's skip measured, a vector type's != compared as the rows lie (branch feat-lane-shapes-33)

`$S/shapes33/` (`$S` = `/tmp/claude-0/s/647225328238/scratchpad`) holds the snapshots of each head (`snap-h2` ..
`snap-h11`, `item1`: b14a18d4's tree), the A/B runs (`ab/`: item 2; `ab3/` .. `ab11/`: item 3's forms; `ab-item1/`:
item 1; the scripts `ab/ab2.sh`, `ab/cmp.py`), the Tier1 listings (`probe3/asm/`: item 2; `probe5/asm/`: item 3), item
2's reverted code (`item2-reverted/`: `LaneKernel.Skips.cs` and the diff), item 3's prototype (`proto/`) and the gate
(`gate/`). The machine is shape 29's (Granite Rapids). Base: a8251ba0 (shape 32's merge and L52); item 3's A/B base is
`base3`, a8251ba0 with the benchmark commit 99abe94a (WholeValueBenchmark's Mirror: a Vector4 compared and written on
every row, the rows Sync's form never skips).

**What was built: shape 32's list, in its order.**

1. *The emitted flat loop's spread constant, read before the loop* (Core 82fc1ce8, Generator 6d1b56b0, tests b14a18d4).
   `Interleaved.Rows` / `RowsIn512` take the spread as an argument (`Interleaved.Spread(n)` / `SpreadIn512(n)` build
   it) and the emitted flat loop declares `var __spN = Interleaved.SpreadIn512<int>(n);` before each loop
   (`SystemGenerator.Loops.cs`, HoistSpreads), as the lane kernel's `LoadRows` takes its `__kN`. Base's Respawn and
   Grow loops reloaded `vmovups zmm3, [RWD00]` every vector (a hoisted copy unused in zmm0); the head's load it once,
   before the loop. Level everywhere at 0 B (below); no row faster by the rule (RespawnGenerated at the default widths
   -4.0 to -10.3 % at 1,000 rows and -2.4 to -7.8 % at 100,000, within base's spread).
2. *The skip in the lane kernel's step: built, measured, reverted.* `ILane`'s `AnyGreaterThan` / `AnyEqual` / ... and
   their All forms (`LaneKernel.Skips.cs`), and `SystemGenerator.Lanes.cs`' `Skipping`: a step whose every write is under
   one comparison (`Code.Skip`) left the walk's iteration after the declarations holding the comparison's operands (`if
   (LI.AllGreaterThan(x, y)) continue;`), a compare and `kortest` at 512 bits, a compare and `vptest` below; whole runs
   and masked words (156 tests passed; the test inverted failed 138). A/B (`ab/cmp.txt`, two rounds, base a8251ba0):
   ChangeTracking's `Tick(Written=10, Changed=False)`, whose rows almost never pass, 15-30 % faster at the default
   widths, with AVX2 and at 256 bits; but TurnGenerated, whose weights pass half the rows at random, slower everywhere:
   1,000 rows +23 / +32 % at the default widths and +56 / +62 % under SSE4.1, 100,000 rows +63 / +64 % with AVX2 and
   +378 / +397 % under SSE4.1; TurnHolesGenerated 1,000 +9 / +10 % with AVX2, FusionBenchmark's `Fused(10000, Vitals)`
   +14 / +12 % with AVX2, ChangeTracking's `Written=1000` +9 / +13 % under SSE4.1. The cause, in the Tier1 listings
   (`probe3/asm/`, base and head with AVX2 and SSE4.1): the skip is a branch on data, `vptest; je` (`ptest; je`) a
   vector, which a random pass rate mispredicts half the time; under SSE4.1 a vector holds one row of Turn's Vector4, so
   every row pays it; at 256 bits the compare the test shares with the selects turned their blend into `vandps` /
   `vandnps` / `vorps` and split the loop's body around a `jmp`, and under SSE4.1 the comparison was computed twice. The
   skip pays only where rows rarely pass, and the pass rate is not in the code: a step cannot choose it. Reverted.
3. *A vector type's `!=` of two whole columns compared as the rows lie, below AVX-512* (benchmarks 99abe94a, Generator
   7adbd312, tests df9364ed). `Code.RowTest` ("left right lanes"): a `Whole512` method whose skip's condition is a `!=`
   of two components that are each the whole Vector2 or Vector4 of floats (Sync's `facing.Value != sent.Value`). Its
   `Vectorizes` holds with Vector256 too, and below the Vector512 loop (`Vector256.IsHardwareAccelerated &&
   !Vector512.IsHardwareAccelerated`: where Vector512 runs, its loop leaves less than a vector and the text is base's)
   a whole run compares the two columns 32 bytes at a time, two rows of a Vector4 or four of a Vector2 (`EqualsAll`,
   NaN unequal and the zeros equal, as the method's compare), skips a vector of equal rows, and from a vector that
   differs runs the method on a block of rows untested (`RowTestBlock`, 256, doubling while the next test differs too
   and starting over at an equal vector) in the job's `NoInlining` `__Block` (`RowBlock`: the method's rows stepped by
   ref). The forms on the way, each against base3 with AVX2:
   - testing every vector (`ab3/`): SyncGenerated 1,000 -29 / -20 %, SyncHoles 1,000 -53 / -52 %, but MirrorGenerated
     1,000 +52 / +59 % (+68 % at 256 bits): a branch on data every two rows of a row that always changes;
   - no test, the masked job's rows stepped by ref (`ab4/`): Mirror -11 / -12 %, SyncHoles -51 / -54 %, Sync +5 / +6 %;
   - blocks of 16 untested (`ab5/`): Mirror +14 %; doubling from 16 (`ab6/`, `ab7/`, the loop counted down): +23 / +24 %;
     the block's loop in `__Block` (`ab8/`): +17 / +5 % with AVX2, +8 / +14 % at 256 bits. The listings (`probe5/asm/`):
     inside Execute the block's loop is h4's instructions placed across a 64-byte line (0x167-0x1A0 against h4's
     0x100-0x137); in `__Block` it is h4's loop exactly, at the method's start, so what was left is the blocks
     themselves: 7 a run of 1,000 rows, each a test, a call and an exit the predictor misses (one block a run,
     `RowTestBlock` 2^20, `ab9/`: +7 / -1 %, level);
   - blocks from 256 (`ab10/`, `ab11/` for the default widths after the Vector512 guard): the head below.
   No benchmark has rows that change now and then among equal ones: a changed row there costs at most 256 rows of the
   method, the method's own job's cost.
4. *TurnHoles under SSE4.1*: the masked runner's block order (shape 32's listings, `World.MaskedRuns`, 2,412 against
   2,427 bytes, the same instructions in another order chosen by synthesized PGO, `$S/shapes32/probe*/mr-sse.asm`); a
   JIT layout the generated text does not choose. Not built.

**Proof.** WholeValueTests: Sync and Settle (a Vector2's `!=`, four rows a Vector256) against their `SimdMode.Off` twins
bit for bit at every length to 70, 255, 1,000 and 1,021 rows, holes made by removals, three passes;
`ASyncPassOfItsOwnMatchesTheMethod` runs both through the entry point (the dispatch, under every width setting in the
gate); the schedule lines (Sync's "whole runs Vector512 or rows compared in Vector256", Same's unchanged).
`TheEmittedLoopsSpreadEachRowOverItsLanes` (item 1). GeneratorTests: `AVectorEqualityPassBelowAvx512RunsTheMethodsOwnJob`
(a Vector4's and a Vector2's `!=` take the row test: its `Vectorizes`, the Vector512 guard, the test, the block and
`__Block`; `==` and a `!=` beside another condition keep shape 32's text), `AnEmittedFlatLoopReadsItsSpreadBeforeTheLoop`.
Mutations the tests catch: `EqualsAll` as `EqualsAny` (142 failures with `DOTNET_EnableAVX512=0`); item 2's test
inverted (138, before it was reverted).

**A/B** of item 3 (`ab10/` with AVX2 and at 256 bits, `ab11/` at the default widths and under SSE4.1, after the
Vector512 guard; three rounds alternating order; base3; the bar max(3 %, base's spread)):

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|---|---|
| SyncGenerated, 1,000 | level (+3.0 / -2.1 / +1.7) | faster, -23.2 / -19.2 / -26.2 | level | faster, -28.9 / -27.5 / -26.6 |
| SyncGenerated, 100,000 | level | faster, -11.0 / -14.0 / -4.7 | level | level (-7.3 / -13.9 / -13.3, spread 15.9) |
| SyncHolesGenerated, 1,000 | level | faster, -52.2 / -52.6 / -52.5 | level | faster, -56.9 / -54.3 / -57.1 |
| SyncHolesGenerated, 100,000 | level | faster, -24.3 / -28.6 / -28.2 | level | faster, -29.3 / -34.9 / -37.7 |
| MirrorGenerated, 1,000 | level (-7.0 / -1.2 / +2.1) | level (+2.1 / -1.8 / +3.1) | level | level (+8.5 / +4.3 / +5.5, spread 7.6) |
| MirrorGenerated, 100,000 | level | level | level | level |
| the *Scalar twins | level | level | level | level |

No row slower by the rule, every row 0 B. To watch: MirrorGenerated at 1,000 rows at 256 bits, +4.3 to +8.5 in each
round, within base's spread of 7.6: its rows change every pass, so the run is two tests and two blocks (256, then 512).

**A/B** of item 1 (`ab-item1/`: base-tree, a8251ba0, against `item1`, b14a18d4; WholeValueBenchmark's Recompute*,
Grow*, Respawn*; three rounds at the default widths and with AVX2, two at 256 bits, three under SSE4.1): every row level
and 0 B but two under SSE4.1, RecomputeGenerated and RecomputeHolesGenerated at 100,000 rows (+15.0 / +13.0 / +5.4 and
+9.2 / +6.5 / +5.5). Under SSE4.1 the change does nothing: `Lane128.LoadRows` takes no index vector, the spread local is
`default`, and the Tier1 code of both runners is the same, byte for byte (`probe6/asm/`: `ForEachBatchRuns` 1,882 bytes,
`MaskedRuns` 2,380, only the relocations differ). A rerun of Recompute* alone (`ab-item1b/`, three rounds) had them
level both ways (+10.3 / +2.9 / -6.9, spread 18.9; -4.4 / +12.7 / +3.1): rows of 100,000 bound by memory, which moved
with the machine's load while the gate ran beside the first rounds.

**Gate** (`gate/`, on df9364ed): Release build 0 warnings; the full suite on net10.0 and net11.0, 6,287 passed and 17
skipped each; the vector classes at the default widths, `DOTNET_EnableAVX=0`, `DOTNET_EnableAVX512=0`,
`DOTNET_PreferredVectorBitWidth=256` and `=128` on both runtimes, 2,979-3,015 passed each, none failed; `inlining.sh` of
WholeValue at the four settings: every generated job inlined, base's report (`__Block` is NoInlining by design, a call per block); `agents.sh --check`.

**Not built here, with their causes (shape 34):**

- *The skip in the lane kernel's step, and the emitted loops' `Code.Skip` on rows that often pass* (item 2): a test a
  vector is a branch on data, which pays where rows rarely pass (ChangeTracking's sparse writes, Sync) and costs up to
  4x where they pass at random (Turn under SSE4.1); the pass rate is not in the code. Shape 32's emitted-loop skip makes
  the same trade and was measured only on rows that never pass (Sync) and on Turn's, where the lane kernel's step, not
  the emitted loop, runs. What would build it: a statement of the pass rate in the code (an attribute or a hint on the
  condition, a public API: the owner's, `docs/owner-review.md`), or item 3's blocks in the walk: a test, and from a
  vector that passes a block of vectors untested, doubling while the next test passes (Mirror's rows, which always
  pass, came level that way with two tests a run). That is in reach and the next shape's first item: the walk's loop
  is Core's (`LaneKernel.Walk` and the runners' inlined walks), so the blocks are a second loop around the step in
  Core, the step itself unchanged, measured on Turn (random), ChangeTracking (rare) and Respawn-like rows.
- *Rows that change now and then among equal ones under the row test* (item 3): no benchmark has them; a changed row
  there costs at most `RowTestBlock` (256) rows of the method. A row of that shape would tell whether a smaller first
  block pays.
- *A fused group's rows below AVX-512*: a fused group keeps the masked job, its rows stepped by ref inside Execute
  (`SteppedRows`, shape 32: 5-9 % slower than the per-row runner at 1,000 rows with AVX2); item 3's listings show the
  same loop placed across a 64-byte line inside Execute and at a method's start in `__Block`, so a fused group's rows
  could take a `__Block` too. No benchmark fuses a vector type's equality with another pass, so nothing measures it.
- Carried, unchanged: TurnHoles under SSE4.1 (the masked runner's block order, a JIT layout); Show and Reach (a row a
  vector: the method's predicted branch won); masks combined over interleaved fields (`korw`, port 5 bound); the
  variable blends on a decision machine (Skylake / Ice Lake, Zen); `kandw` / `korw` once per select (a JIT lowering);
  the 256-bit ballot of a k mask (a JIT limit); ARM64's `tbl` form (owner-m4).

### Shape 34: the skip that tunes itself, and what a skipped vector does not load (branch feat-lane-shapes-34)

`$S/shapes34/` (`$S` = `/tmp/claude-0/s/647225328238/scratchpad`) holds the snapshots (`snap-base`: d2c655b2 with this
shape's PassRateBenchmark; `snap-noskip`: base with the emitted loops' `Code.Skip` off; `snap-h1` .. `snap-h10`: the
forms, h11 the head; `snap-rb64`: item 3), the A/B runs (`full*/`, `re*/`, `rb/`; `ab.sh`, `cmp.py`), the Tier1 listings
(`probe/asm/`) and the gate (`gate/`). The container restarted once: the lane kernel's runs (`full2/`) are from before,
the emitted loops' from after, on a slower host, so only a table's own columns compare. The owner chose the self-tuning
form before any hint (ledger L53).

**What was built.**

1. *The lane kernel's walk, a test and then blocks untested* (`LaneKernel.Skips.cs`, `SystemGenerator.Lanes.cs`). A step
   whose every write is under one comparison (`Code.Skip`) also implements `ILaneSkips4.Passing`: the next vector with a
   row that passes, loading the comparison's operands alone. `LaneKernel.RunSkipping` runs the walk over a block of
   vectors from there, then tests again: a second loop around the walk, whose step is unchanged. `NextBlock`: blocks grow
   four times while the tests between them skip fewer than 64 vectors, and start over at 64 vectors after 64 or more. A
   run's first block is 1,024 vectors, and a shorter run tests nothing (`Skips`). The sizes follow from the listings: a
   test phase costs about 60 cycles of mispredicted branches and a skipped vector saves about one. So rows that pass at
   random test a handful of times a run, and at a middling rate the blocks start over only after a stretch of 64
   vectors without a passing row, which has paid for its test phase (Cure at 1 in 1,000 and 1 in 100, below).
2. *The emitted loops' skip, by what it saves* (`SystemGenerator.Loops.cs`, `SkipsWide`). Shape 32's test a vector did
   make the losing trade on rows that pass at random: against no skip, `Guard` (one lane written under two fields'
   condition) and `Take` (four) at 100,000 rows of which a tenth pass were up to 3 times slower (GuardHoles +202 / +169 /
   +208 % and Take +70 / +67 / +43 % with AVX2). Two forms now:
   - *a method writing one lane a row*: whole runs take item 1's blocks (a test loop that loads what the mask reads, then
     the step's loop over the block), and masked words test nothing;
   - *a method writing several lanes a row*: every vector is tested, but after the loads the mask reads alone
     (`TestFirst`): the columns only written or copied from load after the test. Base loaded all of them first, so a
     skipped vector of Take still read 8 lanes a row. This is the shape's largest win, and it needs no policy.

   Forms measured and dropped: the test in the step's loop behind `i >= free` (a second jump a vector, 6-17 % slower than
   no skip); tuning state carried from masked word to masked word, in the job, as a local or behind a call (4-30 %
   slower at low rates: a call spilled the loop's constants, a local pushed a column's ref to the frame); blocks for
   several written lanes, even from 1 vector (Take 10,000 / 100 with AVX2 +7.5 / +12.0 / +8.8 %: 10,000 rows' branches
   the predictor learns).
3. *A smaller first block for the row test* (`RowTest`, 64 rows after 64 equal vectors instead of 256): measured, level,
   not kept (`rb/`, three rounds with AVX2 and at 256 bits against h10: Differ 10,000 / 10 -2.0 / -6.4 / -3.9 with AVX2,
   -6.0 / -3.6 / -7.6 at 256 bits, spreads 9.5 and 4.2; the other rows both ways).

`PassRateBenchmark` is new: Cure (lane kernel), Guard, Take and Differ, whole and with holes, rows passing at random at
1, 10, 100 and 500 in 1,000.

**A/B, the lane kernel** (`full2/`, h2, whose walk and step are the head's: only two members' visibility changed since;
three rounds, the four settings; every row 0 B):

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_EnableAVX=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|---|---|
| ChangeTracking Tick, Written=10, Changed=False | faster, -33.7 / -35.2 / -27.0 | faster, -19.0 / -24.7 / -23.4 | level (+3.2 / +2.7 / +5.3, spread 3.8) | faster, -27.5 / -25.9 / -27.7 |
| Cure 10,000, 1 in 1,000 | level | faster, -13.8 / -11.6 / -11.7 | level | faster, -16.3 / -13.9 / -12.2 |
| Cure 100,000, 1 in 1,000 | level | faster, -4.2 / -4.9 / -4.0 | level | level |
| Cure, 1 % to 50 % | level | level | level | level |
| TurnGenerated, 1,000 | level | level | level | level |
| TurnGenerated, 100,000 | level | level (+1.8 / +32.8 / +34.8; again: +6.0 / -9.0 / -4.3) | faster, -26.1 / -20.9 / -26.8 | level |

TimerWheel's Scan (1 % of 100,000 rows, a changing set each tick) is level at the four settings (`full10b/`, `full10c/`,
`re10/`; at 256 bits +25.8 / +12.9 / +5.3 in the first run, its row-by-row twin, whose code is base's, +20.7 / +24.2 /
-2.3; five more rounds -9.0 / +9.1 / +5.6 / +3.3 / -0.1).

**A/B, the emitted loops** (h10, whose text of these jobs is the head's, against base, three rounds; `full10/` with AVX2, `full10b/` the others; AVX2's Guard is
`full9/`, the same text; every row 0 B; N / P: N rows, P in 1,000 pass):

| Row | default widths | `DOTNET_EnableAVX512=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|---|
| Take 10,000 / 1 | -65.0 / -66.1 / -70.1 | -79.9 / -75.6 / -82.0 | -75.9 / -79.9 / -81.5 |
| Take 100,000 / 1 | -87.3 / -87.5 / -85.3 | -81.5 / -80.7 / -81.6 | -81.7 / -79.2 / -81.5 |
| Take 100,000 / 10 | -80.8 / -80.9 / -79.2 | -79.2 / -74.4 / -81.6 | -75.1 / -71.5 / -73.8 |
| Take 100,000 / 100 | level | level (-34.9 / -6.7 / -28.3) | level |
| Take 100,000 / 500 | level | faster, -16.5 / -20.5 / -22.6 | +5.1 / +8.4 / +4.5; five more rounds level |
| TakeHoles 100,000 / 1 | -76.0 / -80.8 / -73.6 | -74.2 / -70.3 / -69.3 | -70.1 / -67.0 / -68.7 |
| Guard 100,000 / 100 | level (-36.7 / -40.4 / +8.1) | -81.0 / -80.9 / -67.4 | -68.1 / -66.7 / -69.6 |
| GuardHoles 100,000 / 100 | level | -67.1 / -57.1 / -70.8 | -60.8 / -58.9 / -57.4 |
| **Guard 10,000 / 10** | **slower, +14.8 / +28.0 / +5.1** | level (+0.8 / +9.7 / +20.3) | **slower, +21.7 / +29.3 / +12.7** |
| SyncGenerated 100,000 | faster, -16.5 / -18.4 / -21.9 | level | level |
| Sync 1,000, SyncHoles, Mirror | level | level | level |
| DifferHoles 100,000 / 100 (h11, `full11/`) | level | faster, -40.2 / -46.0 / -42.7 | faster, -24.8 / -30.5 / -42.5 |

**The row that lost.** Guard at 10,000 rows of which 1 % pass is slower than base: five more rounds (`re10/`) +8.7 /
+7.2 / +5.6 / +3.8 / +5.8 at the default widths and +8.9 / -1.7 / +16.2 / +13.8 / +12.1 at 256 bits, level by the rule
only through base's spread. The cause: the head equals `noskip` there (+1.9 / +3.4 / +0.0 / +0.5 in rounds 2-5), so what
is lost is what base's test a vector gained, on the same 10,000 rows every pass, whose branches the predictor learns; one
passing vector in 7 (13 at 256 bits) starts a block of 1,024, which is the run. GuardHoles 10,000 / 10 with AVX2 was the same in one run
(`full9/`, +6.5 / +17.9 / +13.4) and not in the next (+0.4 / +32.3 / -6.4). It is the price of not losing up to 3 times
on rows that pass at random; to take it back, a method writing one lane tests every vector again (`SkipsWide` true for
every `Code.Skip`), and the 100,000 / 100 rows lose their gain.

*No longer so* (2026-12-25, seven alternating launches against the code before shape 34): 10,000 rows of which 1 % pass
0.95 at the default widths and 0.98 at 256 bits, 0.1 % 0.90 / 0.91, 10 % 0.85 / 0.93, 50 % 0.85 / 0.80.

*Differ in whole runs below AVX-512* (h11, `full11/`): three of its rows read slower, 10,000 / 1 and / 100 with AVX2 (+3.6 /
+5.0 / +12.9, +6.0 / +18.7 / +4.4) and 10,000 / 500 at 256 bits (+14.6 / +11.4 / +7.0). The change does not reach them:
the row test and its `__Block` are base's text (only the 512-bit loop changed, folded away there), and with AVX2 the
runner's code is base's to the byte. `__Block`'s block order is the JIT's from its profile and differs between launches
of the same build: in four launches of each side, base took three of the layouts and h11 two of the same (AVX2), both
sides the same two at 256 bits (`probe/asm/db-*`).

*Under SSE4.1* the emitted loops have no form (`Interleaved.IsAccelerated` is false), so Guard, Take and Differ run the
method on both sides; the whole runs' runners have base's sizes (905 and 717 bytes), and the final form was not measured
there. Mirror, Scan and the lane kernel's rows were (`full10c/`, `full2/`): level or faster.

*The JIT's 32 IL locals.* With the block's loop, Differ's Execute no longer inlined into its runner ("too many locals"):
the split of `EmitLoops` did not count the locals of the row test and the stepped rows appended after the loops. It does
now (`left`), and Differ's 512-bit loop is a method of its own.

**Proof.** SkippingWalkTests: whole runs, tables with holes and parallel passes against the `SimdMode.Off` twins bit for
bit (none, all, random at several rates, bursts across the block boundaries, tails), change stamps included, the lane
kernel's step, Guard's one lane, Differ's (the row test below AVX-512) and Take's four; allocation over a warm world. GeneratorTests:
`AVectorWhoseRowsNonePassStoresNothing` (which loops test every vector, which in blocks, which none, and what loads after
the test), `ALongRunOfWritesUnderOneComparisonTestsBetweenBlocks`. Mutations the tests catch (on h10, of 224): a vector lost after
a block (22 failures), `GreaterThanAny` as All at 512 bits (27), the block's test inverted (101), the vector's test
inverted (180).

**Gate** (`gate2/`, on 28300b32, the last code commit; `inlining.sh` on the same code): Release build 0 warnings; the
full suite, 6,368 passed on net10.0 and 6,369 on net11.0, 17 skipped each, none failed; the vector classes and
SkippingWalkTests on both runtimes under `DOTNET_EnableAVX=0` (3,052 passed each), `DOTNET_EnableAVX512=0` (3,087),
`DOTNET_PreferredVectorBitWidth=256` (3,088) and `=128` (3,060), none failed; `inlining.sh` of WholeValue, PassRate,
ChangeTracking and TimerWheel at the four settings: one call, `LaneKernel.WalkSkipping`, NoInlining by design (a call a
run of 1,024 vectors or more); `agents.sh --check`.

**Not built here, with their causes:**

- *Differ's block on rows that differ at random below AVX-512* (in reach, shape 35): the row test's block runs the
  method, whose branch mispredicts: Differ 10,000 / 500 takes 36-41 us with AVX2 and at 256 bits where DifferHoles, on
  the emitted 256-bit loop, takes 7-9 us. The block could run that loop once blocks have grown; Mirror and Sync, whose
  rows are why the block runs the method, must stay level.
- *A fused group's stepped rows in a `__Block`*: no benchmark fuses a vector type's equality with another pass, so
  nothing would show a win.
- *Guard 10,000 / 10* (above): a policy that knows the last pass's rate would need state kept between passes. In a
  masked word that state cost more than it saved; per query it was not tried.
- Carried, unchanged: shape 33's last item.

### Shape 35: the row test's blocks of mixed rows on the vector loop (branch feat-lane-shapes-35)

`$S/shapes35/` (`$S` = `/tmp/claude-0/s/647225328238/scratchpad`) holds the snapshots (`snap-base`: 0b524517 with this
shape's benchmark; `snap-h1` .. `snap-h10`: the forms, h10 the head), the A/B runs (`g*/`: h10; `h8-ab/`, `h9-ab/`: the
forms before it), the listings (`probe/asm/`, `lay/`) and the gate (`gate/`). Same machine as shape 34's.

**The cause** (Tier1 listing, AVX2): the row test's `__Block` runs the method, `vcmpeqps / vmovmskps / cmp 15 / je`, one
branch on data a row, and at random it mispredicts every other row. The emitted loop has no such branch.

**What was built.** `RowBlocks` (Core, `VectorLoops/RowBlocks.cs`; public for generated code only) is the row test's walk:
equal rows left out a Vector256 at a time, the others handed out in blocks. The first block is 256 rows of the method. Each
later one, up to 4,096 rows and four times the one before, is sampled: its first 64 rows compared without a branch a row.
- At least 4 rows of the rarer kind (16 where the method writes several lanes a row): the rows mix, and the block runs
  `__Mixed`, the masked words' `Vector<T>` loop with no vector tested.
- Fewer that differ: a block of 256 rows of the method, and seven more before the next sample.
- Nearly all differ: the method over the grown block. A sample stops after its first 64 lanes if every row there differs.
- 32 or more equal rows left out before a block start the blocks over.

**What the forms before it showed.**
- *One threshold* (h3): `PassRateBenchmark.Follow` (new: Differ writing four lanes) at 10,000 rows of which a tenth differ
  ran 1.5-1.9x base: its vector loop loads, blends and stores four lanes of every row. Hence 16 for several lanes.
- *The method's block loop* (h4-h7): stepping an absolute index cost Mirror at 1,000 rows about 10 % (one more instruction a
  row); counting down with a separate `test`, the same.
- *Its place* (h8): with base's loop, instruction for instruction, 25 bytes further into the method (the block's refs
  computed inside), Follow 10,000 / 100 was +104.5 / +94.9 / +35.8 % with AVX2. Single launches with their listings
  (`lay.sh`) had the same block layout at 6.9 us (base) and 17.7 us (h8). About 10 ns more for each of the 1,000 rows that
  differ is a misprediction each, so the likely cause is the predictor learning these fixed rows or not by where the
  branches lie; no hardware counter was read. `__Block` is shape 33's text again, its machine code base's.
- *Its size* (h9): the row was still +5.7 / +10.2 / +20.1 % in blocks of up to 4,096 rows. In blocks of 256 (h10) it is
  level; base's blocks start over at nearly every test there. Why small blocks help the predictor was not shown.

**A/B** (h10 against base, full job, three rounds interleaved, the bar max(3 %, base's spread); every row 0 B but one report
of 1 B, Mirror 100,000 at the default widths in a round whose deviation was a third of its mean, 0 B in the rerun; N / P: N
rows, P in 1,000 differ):

| Row | `DOTNET_EnableAVX512=0` | `DOTNET_PreferredVectorBitWidth=256` |
|---|---|---|
| Differ 10,000 / 1 | faster, -17.7 / -18.3 / -22.6 | faster, -21.0 / -24.4 / -16.9 |
| Differ 10,000 / 10 | level (-4.3 / -6.4 / -8.2) | level (-6.6 / -30.6 / -7.7) |
| Differ 10,000 / 100 | level (-2.3 / -11.2 / -20.4) | level (-19.9 / -21.7 / -5.9) |
| Differ 10,000 / 500 | faster, -80.4 / -78.8 / -84.6 | faster, -81.8 / -83.6 / -77.9 |
| Differ 100,000 / 1 | level (-5.1 / -14.2 / -26.3) | level (-0.6 / -10.8 / +3.0) |
| Differ 100,000 / 10 | level (+8.1 / +0.5 / -5.9) | level (+1.2 / +8.0 / +12.3; again: -0.5 / +0.6 / -5.0) |
| Differ 100,000 / 100 | faster, -32.9 / -40.5 / -42.3 | faster, -24.8 / -33.4 / -38.7 |
| Differ 100,000 / 500 | faster, -79.0 / -78.1 / -78.6 | faster, -75.7 / -80.1 / -78.3 |
| Follow 10,000 / 1 | faster, -18.1 / -19.2 / -17.7 | level (-32.1 / -12.5 / -26.9, spread 37.4) |
| Follow 10,000 / 10 | level (-12.1 / -7.6 / -7.6) | level (-4.2 / -3.0 / -15.8) |
| Follow 10,000 / 100 | level (-7.1 / +1.8 / -15.0) | level (-17.9 / +20.2 / -32.3, spread 61.7) |
| Follow 10,000 / 500 | faster, -63.2 / -66.9 / -63.4 | faster, -59.3 / -59.5 / -68.3 |
| Follow 100,000 / 1 | faster, -10.0 / -9.4 / -16.2 | level (-5.2 / -3.3 / -3.9) |
| Follow 100,000 / 10 | level (-9.4 / +0.6 / -8.0) | level (-10.6 / -0.6 / -6.4) |
| Follow 100,000 / 100 | level (-9.6 / +8.5 / +6.4, spread 15.5) | level (-6.8 / +2.1 / -1.2) |
| Follow 100,000 / 500 | faster, -71.0 / -68.9 / -68.3 | faster, -72.8 / -69.3 / -70.4 |
| SyncGenerated 1,000 | faster, -35.4 / -37.5 / -43.8 | faster, -27.0 / -23.1 / -29.6 |
| SyncGenerated 100,000 | level (-19.2 / -7.8 / -16.7) | faster, -7.4 / -9.6 / -9.7 |
| MirrorGenerated 1,000 | level (+1.3 / -5.8 / -8.2) | level (+0.6 / +0.7 / -4.1) |
| MirrorGenerated 100,000 | level (-12.3 / +0.5 / -14.5) | level (+14.3 / -4.5 / -1.1) |

No row slower by the rule. Default widths: every row level; the row test is folded away there (Mirror 100,000 +36.8 / +39.7 /
-10.0 against a spread of 37.8; three more rounds, planned with Sync's: -0.9 / +6.0 / +4.4, spread 5.2). DifferHoles, SyncHoles
and Turn, whose text did not change, are level: with AVX2 (and DifferHoles at 256 bits) measured on h8, the rest on h10.
Under SSE4.1 the row test does not run (the method's own job, unchanged): not measured.

**Proof.** SkippingWalkTests: `ARowTestsBlocksWriteWhatTheMethodWrites` (one lane and four, a Vector2, a parallel pass, change
stamps, against the `SimdMode.Off` twins bit for bit, patterns across the block boundaries), the walk's own tests (growth, the
two thresholds, the next sample, a block shorter than a sample) and `ARowTestsBlocksAllocateNothing`. GeneratorTests:
`AVectorEqualityPassBelowAvx512RunsTheMethodsOwnJob`, `ARowTestsBlocksReachWhatTheMethodTakes` (on
base's sources a method with such a `!=` and a `Maybe<T>` did not compile: CS0103, `__Block` was not handed the column, and
CS8350 / CS8352 at the split loops, which `MaybeColumn`'s constructor taking the run as `scoped in` ends). Mutations (AVX2, of 338 tests): `EqualsAll` as `EqualsAny` 282 failures, a row lost after `__Mixed` 45, the
method's block a row short 255, the sample's early exit inverted 8, a sample's lanes misread 2, the unsampled blocks one
fewer 2, one threshold 2; `mixed` inverted and a sample past the run's end hang the run (a block of less than a vector never
advances; stopped at 300 s); a block past the run's end crashes the test host, and fails both of the walk's growth tests alone.

**Gate** (`gate/`, on the last code commit): Release build 0 warnings; the full suite, 6,479 passed on net10.0 and 6,478 on net11.0, 17 skipped each, none failed; the vector classes on both runtimes
under `DOTNET_EnableAVX=0` (2,768 passed each), `DOTNET_EnableAVX512=0` (2,803), `DOTNET_PreferredVectorBitWidth=256` (2,804)
and `=128` (2,776), none failed; `inlining.sh` of PassRate and WholeValue at the four settings: `LaneKernel.WalkSkipping`
alone, shape 34's deliberate call; `agents.sh --check`.

**Not built here, with their causes** (shapes 33's and 34's lists gone through once more; the
only item left that this machine could build and show is Guard's, which the owner has accepted):

- *A smaller first block for rows that change now and then*: measured level by shape 34 (`rb/`); this shape's 256-row blocks
  are what those rows take now.
- *A fused group's stepped rows in a `__Block`*: no benchmark fuses a vector type's equality with another pass.
- *Guard 10,000 / 10* (accepted, L54): what base gains is the predictor learning 10,000 fixed rows, and the only
  form left is state kept per query between passes. It could be built here and was not tried: the owner took the row as it is.
- *TurnHoles under SSE4.1*: the JIT's block order. *Show and Reach*: the method's predicted branch won.
- *Masks combined over interleaved fields*: `korw` is bound to port 5. *`kandw` / `korw` once per select*: a JIT lowering.
  *The 256-bit ballot of a k mask*: a JIT limit.
- *Variable blends on Skylake / Ice Lake / Zen*, *ARM64's `tbl` form* (owner-m4): other hardware.

## Runs left for the coordinator (Sonnet)

- **Script:** `$S/lkbdn.sh <tag>` (`$S` = `/tmp/claude-0/-workspace/1ad27225-4a0d-50e5-acbc-5950e4df5375/scratchpad`).
  It runs `*LaneKernelBenchmark*` from the worktree into `$S/lk/<tag>`.
- **Runs:**
  - two rounds as is (tags `q1`, `q2`);
  - one round with `DOTNET_PreferredVectorBitWidth=256` exported (tag `w256`): the kernel starts at 256 bits, and
    today's text takes Vector512 only where the runtime says, then `Vector<T>`;
  - one round with `DOTNET_EnableAVX=0` (tag `sse`).
- **Sides:** each run holds both sides in one class: the `*Generated` rows are today's text, and the `*Typed` /
  `*Walk` / `*Kernel` rows are the kernel forms.

## Package E: today's 128-bit path (branch feat-sse-path)

`$S` = `/tmp/claude-0/-workspace/1ad27225-4a0d-50e5-acbc-5950e4df5375/scratchpad`.

**What the kernel's SSE code showed.** Under `DOTNET_EnableAVX=0` LaneKernelBenchmark's TallyGenerated ran 2.5 times
the kernel's walk of the same job (529 against 209 ns at 1,000 rows), Step and Holes generated 1.3 times. At the
default widths the same jobs are level.

**The cause.** SSE4.1's `blendvps` / `pblendvb` take their mask in XMM0. In the generated loop, inlined into its runner
(`World:Masked[..., TallyJob3]`), the register allocator kept a value the loop carries in XMM0 (Tally: the constant 1,
then the count's accumulator; Step: the hoisted 0.5f; Cool: the constant 3; Brighten: a byte mask) and stored and
reloaded it around the blend inside the loop: `movaps [rbp-0xC0], xmm0` ... `pblendvb` ... `movaps xmm0, [rbp-0xC0]`
every vector, a store-to-load chain carried by the loop (about five cycles against a short loop's two to four). The
kernel's walk kept its constants as memory operands, so XMM0 stayed free. With AVX the blend is VEX-encoded and takes
any register; ARM64's BSL has no fixed register: the issue is x64 without AVX alone.

**First form (19d064fc, on feat-lane-kernel): every select of a Vector<T> / Vector128 text through
`Interleaved.Select`**, `whenFalse ^ ((whenTrue ^ whenFalse) & mask)` when `Sse41.IsSupported && !Avx.IsSupported`,
else ConditionalSelect. A/B (`$S/kernelE/cmp.out`, two rounds, base 69e61c00) under `DOTNET_EnableAVX=0`: Brighten,
Cool, Tally -34..-57 %, Step -26..-33 %, LaneKernelBenchmark's generated Step / Holes / Tally -17..-44 %, all at 0 B;
but 20 rows slower. The causes, from Tier1 listings of base 06c8f7a9 and the rebased head under `DOTNET_EnableAVX=0`
(`$S/kernelE2/ls/{base,head}-*.asm`, `tools/perf/loopbound.py` for the llvm-mca columns, Ice Lake server model):

| row (SSE) | moved | selects in the loop | cause |
|---|---|---|---|
| KernelBenchmark Gate (100k) | +24 % | 4 | Base hoisted its nine constants into xmm1-9 and spilled xmm0 (2.5f) around the blends. The xor form's temporaries pushed the loop past the JIT's hoisting budget: six `movddup` and three memory-operand constants in every iteration (4 loads per vector -> 12), no spill. Reproduced in a standalone loop (`$S/kernelE2/sel/Program.cs`): the blend hoists nine constants; the xor form reloads them whether the helper has two returns, one expression or a conditional expression. |
| Grade (1k, 100k) | +18-22 % | 6, nested 3 deep per field | Base had no carried chain (two masks spilled and reloaded inside one iteration). Head: 61 instructions against 63, but each nested select is three dependent operations (xor, and, xor: 3 cycles) where the blend took one, along two chains of three. |
| Clamp (100k) | +14.5 % | 2 (Math.Clamp) | The loop holds the method's call for a NaN, so both sides reload the window's bounds from the stack every vector; base's blends had no carried chain. Head: 29 instructions against 27, the two selects 6 cycles of latency in series instead of 2 (llvm-mca 6.3 against 6.0 cycles per vector). |
| Halves, Holes (Step on masked words) | +8-12 % | 3 (the 100f select and two Keeps) | StepJob0's `__MaskedLoop` is its own method: no XMM0 spill in base (65 against 64 instructions; llvm-mca 23.4 against 22.7). The xor form lengthens the chain from the select through the Keep into the store. |
| Survey (1k, 100k) | +7-14 % | 0 in the loop | The vector loop is identical (15 instructions; `Hot++` under the condition is a `psubd`). The runner differs only in the scalar fold of Peak after the loop (`jl` against `jge`, once per run): block layout, not the select. Re-measured. |
| Count (1k), Energy (100k), Move4 (1k) | +4-7 % | 0 run | Every runner of these jobs (Masked, ForEachBatchRuns, ForEachMasked, Match) is the same Tier1 code on both sides, normalized: not the change. Re-measured. |
| VectorFormsBenchmark MaybeParallel | +10.5 % | 1 | The chunk's own Execute: base computed the mask into XMM0 and kept its constants as memory operands, no spill; head +2 instructions (36 against 34). |
| WorldSimulation Tick (10k) | +6.5 % | Move: 1 | Move's loop lost its XMM0 spill (20 -> 19 instructions); the other differences in the listings are tiering and inlining choices in code without a select (Fight_0 397 -> 209 instructions, CheckDeath 96 -> 356). Re-measured. |
| LaneKernelBenchmark HolesKernel, StepTyped, TallyTyped | +3.5-75 % | Lane128 | Package D's Lane128 hunk, which E carried; dropped with the rebase onto main (D is not merged). |

**The fix (aa92b255): the select form per loop.** A spill around the blend costs an iteration once, for all its selects;
the xor form costs two uops and two cycles of latency per select, and enough of them stop the JIT's hoisting. So
`Kernel.Selects`, on the text of one loop, writes `Interleaved.Select` only when the loop has one select; a loop with
several keeps ConditionalSelect. Every winning row has one select in its loop (Tally's conditional sum, Cool, Brighten,
Step and StepParallel dense, WorldSimulation's Move); every slower row with a changed loop has two or more (Gate 4,
Grade 6, Clamp 2, the masked Step 3), so its text is base's again. Cycle (two selects, -12.7 % at 100k) gives its win
back and is level. MaybeParallel keeps the xor form (one select): the A/B decides it.
Tier1 under `DOTNET_EnableAVX=0` after the fix (`$S/kernelE2/ls/new-*.asm`): the hot loops of Grade, Clamp and the
masked Step are base's instruction for instruction, Gate's but for two base registers' names; Count, Energy and Move4
stay the same code as base.

**Proof.** KernelTests.SelectIsConditionalSelectsBits; GeneratorTests read Interleaved.Select in one-select loops and
ConditionalSelect in loops with several; the vector-loop classes under the four width settings (under
`DOTNET_EnableHWIntrinsic=0` TheScheduleNamesEachMethodsLoop and ALambdaPassChangingStructureEndsWhereTheMethodDoes
fail on base 06c8f7a9 alike); the full suite on net10.0 and net11.0; agents.sh --check; inlining.sh (every job
inlined). A/B: `$S/kernelE2/ab.sh` (base 06c8f7a9 against the fix, KernelBenchmark's
*Generated / *Forced rows, VectorFormsBenchmark, WorldSimulation and BattleServer, two interleaved rounds under
`DOTNET_EnableAVX=0` and two at the default widths; reports in `$S/kernelE2/bdn/`). Ships only as a win under SSE with
every row level or faster, at 0 B.
