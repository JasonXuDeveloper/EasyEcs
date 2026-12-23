---
name: feature
description: "The definition of done for an EasyEcs feature, rule or behavior change - core, generator, analyzer, code fix, tests, benchmarks, docs, commits. Use when building or reviewing any change before it merges; a fresh session working on a new request follows it. Triggers: any edit under src/, a new attribute, parameter, API or EECS rule, a bug fix, \"add\", \"implement\", \"fix\", 加功能, 实现, 修复, 改一下."
metadata:
  internal: true
---

# Shipping a feature

A feature, rule or change ships only with every part below that applies to it. Check them off before merging. Each
part names the skill that audits it.

Nothing found while building it is left for later (AGENTS.md, "Try it now; research a problem, never skip it"): a
slower case, an allocation, a scalar fallback or a gap to hand-written code is explained from the Tier1 assembly, the
generated source or a profile and fixed in the same branch before it merges.

## 1. Core (`audit-core`)

- One shared non-generic core with thin typed wrappers; T1..T9 variants come from `ArityGenerator` templates.
- Hot paths allocate nothing and run no LINQ, closures, boxing, `params object[]`, string formatting or iterators.
- A `[GaussSeidel]` sweep stops when no row changed against `Before` (taken at the sweep's start): anything that
  resets a tile's cells also resets `Before` and marks the rows written (`tile.ColdStart`), or the sweep stops early.
- Each invariant that skips a bounds check is documented next to the code.
- Structural changes go through the gate; `StorageVersion` is bumped where a pass must notice; per-entity state is
  `EntityMeta` only; id-keyed APIs validate the version.
- Synchronization is `System.Threading.Lock` or CAS, never `lock (object)`.
- A form that cannot run in parallel as written (scatter writes: symmetric pairs, histograms) gets the field's known
  parallel solutions built and measured (HPC: per-chunk buffers reduced in a fixed order, coloring, boundary split;
  never atomics on floats, which break determinism), not left serial on a per-core estimate (owner, 2026-10-28).
  Its chunks never come from the thread count (fixed rows per chunk, fixed color or reduction order), so the result
  is the same on any number of threads; a scatter pass cannot match the serial order's float bits (any parallel
  order of additions into a row differs), so its proof is equal bits at 1 and 4 threads, equal integer sums and float
  sums within rounding of the serial pass, and the 1-thread cost is documented, not avoided by a serial fallback on
  one thread (which would change the bits; symmetric pairs: 0-15 %).
- The feature is general (servers, Godot games, simulations) and off unless used: what it costs is paid only by
  worlds that use it.
- It works on every platform EasyEcs runs on: x64 and arm64, Native AOT, WebAssembly (the demo: Mono AOT, no
  threads), Godot (desktop and mobile); threads, native memory and intrinsics have a fallback (`audit-core`).
  Every SIMD path has an ARM64 path (`audit-vector-loops`, "Every vector form runs on ARM64 too").

## 2. Generator (`audit-generator`)

- Whatever users would otherwise write twice is generated (an attribute, a `[ForEach]` parameter, a generated
  member); where users write the plain form, the generator emits the fast one (vector loop: `audit-vector-loops`; per-chunk parameter,
  schedule) when it can.
- A new attribute, marker interface, parameter or option passes the declaration surface check (`audit-generator`):
  it removes code users write, the generator could not infer it, and no existing declaration says the same thing.
- Declarations users write once are read through one `Symbols` helper that the generator and the analyzer share, so
  "skipped by the generator" is exactly "reported by the analyzer".
- The generated text follows `audit-generator`, "The generated text": aliases instead of `global::` in bodies,
  no line that does nothing, a value said once, names after the fields, a form that refers to code another file
  generates instead of copying it; the change's sources join `GeneratedTextTests`' corpus; a text-only change is
  proven by identical IL, anything else by Tier1 listings.
- Generated code is tuned for the machine so users need not be (`audit-generator`, "Tuned for the machine"):
  no loop-carried chain, branch per row or second load of a row the generator could have avoided.
- Models are equatable and symbol-free, a tracking name per stage, a caching assertion and a generated-output test
  in `GeneratorTests`; generators report no diagnostics; partial and nested types are handled (the declaring chain
  is partial or reported).
- A form with a coloring or a schedule inferred from a key checks its limits: an All neighborhood on a 3-field key
  needs 8 Gauss-Seidel colors; a torus with an odd tile count per axis cannot be 2-colored and throws (a test and a
  clear message for each).

## 3. Analyzer (`audit-analyzer`)

- Every misuse that compiles and every pattern that works but costs gets an EECS rule, and so does hand-written
  code the generator would write.
- Severity: Error when the code is wrong; Warning when it is likely wrong, costs, or has a better form (a generated
    member, an attribute, a parameter: users miss Info); Info only for hints the user may not be able to act on.
- The message names the type or member and the fix; a scalar fallback's reason comes from `Kernel.Vectorize` and names the part to split when the user can fix it (`audit-vector-loops`).
- Tests: positive cases, negative cases, false-positive guards, the overlap test (one diagnostic per mistake).
- The rule list and range in AGENTS.md, `docs/content/guide/help/analyzer.mdx` + `.zh.mdx`, `skills/easyecs/SKILL.md` (the public skill).

## 4. Code fix (`audit-analyzer`)

Every rule whose fix is mechanical, including converting hand-written patterns to the generated or attribute form.
The analyzer computes the fix as diagnostic properties; a `CodeFixTests` case covers it.

## 5. Tests (`tests/EasyEcs.UnitTest`, one file per feature)

A test of how fast something settles (a field, a relaxation) counts sweeps or time, not updates: each tile
settles within one pass either way, so update counts come out equal.

A test project that references a sample builds the sample's generated code: when hundreds of unrelated CS7036 /
CS0122 errors appear, look for CS8785 first (a generator exception dropped every generated file).

Every test passes on both runtimes the unit tests target (`net10.0`, `net11.0`, owner L27: `dotnet test` runs both;
the package itself is net10.0), so generated code compiles against .NET 11's reference assemblies and matches there.

Behaviour; a regression test that fails before each bug fix; edge cases (stale and recycled ids, empty tables, structural changes mid-pass, retired entities,
exceptions mid-pass); the allocation test (0 B in steady state, measured through `Allocations.Of` or from `Allocations.Baseline()`,
which wait for a running background collection first, never from a raw first read; D128); after a copy-on-write capture the first replay starts from different rows than every later one, so a steady-state
check rehearses twice before it measures; on-stack replacement (OSR) compiles a job on the measuring thread and
allocates (168 B), and how many runs tiering needs depends on the backlog earlier tests leave, so any fixed warm-up
count races it: warm up through `Allocations.WarmUp(step, least)` (runs until no method compiled for 40 runs and
0.5 s), never a fixed count; a reference
implementation skips exactly what the method skips (a float reference over 16M random points meets exact
duplicates, `d2 == 0`, which a pair method skips as the row itself); bit-identical results at 1 and 4 threads for
parallel code; equivalence with the scalar method for vector loops; the AOT test when the feature reaches
generics or reflection (`tests/EasyEcs.Aot`); for each new or changed analyzer rule and code fix, its tests and edge
cases (`audit-analyzer`, "Tests: every rule, every edge").

- **The AOT check** (`tests/EasyEcs.Aot`) treats the analyzer's warnings as errors (EECS067 / 069 / 052 / 033): a new
  check there declares its keys (`[UniqueKey]` / `[LookupKey]`), marks unsaved data `[NotSaved]`, sets buffers in
  `CreateEntity`, and writes through the generated `Write*` methods.

- **Allocation tests of a feature on a cadence** (a re-sort every n ticks) warm up past one full cadence before
  asserting 0 B: the first re-sort grows a pooled buffer once (168 B under AVX=0).
- **A test or benchmark type's name is unique in its assembly**: a clash silently suppresses the generated extension
  members of one of them.
- **A pass over a prefab's tables skips tables with Count 0**: instantiation passes through empty intermediate tables.
- **A weak-reference test** ("the spare keeps no reference"): the JIT can keep an object alive in a stack slot of a
  method with a loop and `using` / `try`; read the referenced values in a `NoInlining` helper before asserting that the
  object was collected.
- **A split proven against the whole**: worlds split by area (zones, regions with ghost rows) run beside the same map
  as one world and compare integer totals, which do not depend on row order: a cheap exact proof that the exchange is
  right (MultiWorld; dropping the ghost copy missed 51,880 of 3.56M sightings).
- **A pool whose lists differ in length** grows one now and then until each has served the longest use, at a time the
  threads decide, and a pool per process also learns only by chance how many lists worlds on several threads hold at
  once: keep every list at the longest length seen and the pool in the world (`EmitPool`), and prove it with an order the
  test fixes (one world after the other in the warm-up, both at once in the measurement), not with a longer warm-up.

## 6. Benchmarks (`audit-perf` has the method)

BenchmarkDotNet only: before and after, two rounds, A/B copies outside the repo tree, under `flock /tmp/bench.lock`
on a quiet machine; Tier1 asm of new hot loops (`tools/perf/jitdisasm.sh`). Ships only as a net win at 0 B with no
regression in WorldSimulation, BattleServer and the feature's neighbors. A benchmark for anything not covered yet.
A change meant to make a pass faster states the pass's bytes and operations per row and where it sits on the
machine's roofline (`audit-perf`, "Roofline"): more SIMD for a pass already at the bandwidth roof is not the change
to make.

A feature proposed to remove code is checked on its sample before any benchmark round: write the sample with it
first (8h: `CopyEntities` grew MultiWorld's Border from 9 lines to 14, so it failed "less code" before its numbers).

## 7. Docs (`audit-docs`; written in the final docs pass)

Before the docs pass, the exemplar pass (`audit-code`, after every feature is built, before the docs pass and the benchmark sync) rewrites every sample, the demo, the
benchmark worlds, the usage tests and the docs' code examples with the most fitting forms, this feature's included:
note in the backlog where the feature should appear so that pass finds it.

Per `docs/WRITING.md`, en and zh structurally identical:
- the guide page's anatomy: what it is; when to use it (idea / warn Callouts); how to use it, recommended (generated)
  form first, with `You write` / `The generator writes` tabs (and in every headline example that uses the form:
  README `<details>`, docs home, getting started, the battle server walkthrough); a full example; how to use it fast; what it costs;
  pitfalls with their EECS rule; related Cards;
- every term borrowed from another field (OpenMP, MPI, stencil, halo, shader, lanes) explained where first used or
  in the page's "Before you start" section, with a glossary entry (WRITING.md);
- complexity rows in `docs/content/api.mdx` + `.zh.mdx`; XML docs with zh entries in `tools/docs/ApiDocs/zh`, the
  reference regenerated only at 0 ApiDocs problems and its diff read in both languages (`audit-docs`);
- numbers only through `docs/src/data/bench.json` (BenchTable), never typed on a page (decision records may quote);
- a decision record for every non-obvious choice and dropped idea; the roadmap;
- changelog, README "What's new"; a migration entry for a breaking change;
- `skills/easyecs/SKILL.md` (the public skill), the file map of each directory it touches (root AGENTS.md layout, `src/*/AGENTS.md`, `tests/` and `benchmarks/AGENTS.md`);
- the battle server (`BattleServer.cs` regions + `example.mdx`) and the samples use the feature where it belongs.

While code is still changing, collect these as docs to-dos; pages are written once at the end.

## 8. Commits and merge (`verify`)

- Logic, docs and CI in separate commits; author = repository owner, committer = the environment's signing
  identity; no session links.
- Parallel work in worktrees on branches off the work branch (`audit`).
- `verify` runs before anything reaches master.
- What the change taught (a rule, a technique, a check) is written into the skill it belongs to (AGENTS.md,
  Workflows).
- A feature borrowed from another field (HPC, GPU, MPI, OpenMP, databases, numerical methods) is named with that
  field's term where it behaves the same (`audit-naming`, "The reference design's vocabulary"), and the glossary maps
  the term to its source.
- Renames of released public API are reported first and applied after the owner's approval (`audit-naming`).
- **Names**: every name the change adds (API, generated members, attributes, rule ids' titles, internal types,
  files, tests, benchmarks, examples, headings, Chinese terms) passes `audit-naming`'s questions before it merges;
  it is cheapest to change before a release.
