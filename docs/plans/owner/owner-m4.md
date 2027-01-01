# The owner's hardware runs, after all code changes (internal, not published)

> The owner (2026-11-07): every run that needs hardware this VM does not have is the owner's, on an M4, once every code
> change is done (backlog: "owner, after code"). One command on a quiet machine, plugged in, about two and a half hours:
>
> ```bash
> git checkout master && git pull
> tools/perf/arm64.sh --quick   # first: does every step work on this machine?
> tools/perf/arm64.sh
> ```
>
> Send `BenchmarkDotNet.Artifacts/arm64-results.tar.gz`. A run cut short goes on where it stopped when started again.
> It needs the .NET 11 SDK, git, cmake, the Xcode command line tools and cargo (it names what is missing).
> The agent that reads the reports records the numbers in the decision records named here.

Until 2027-01-01 this file held loose commands. They failed in zsh (it does not split `$F` into its words) and asked
for two checkouts run by hand; the script replaces them.

## What each step decides

| Step | What it compares | What changes what |
|---|---|---|
| `checks` | The bodies of another assembly (`ForeignBodyTests`), the Native AOT app, the Rust host of `samples/Interop` | A failure is a bug on ARM64: fixed before the release |
| `loops` | Vector loops (`Generated`) against the method row by row (`Scalar`), and the forms the ARM64 gate refuses, forced (`BrakeForced`, `AimForced`) | `Generated` slower at 100,000 rows -> the gate closes for that form; a forced form faster in both sizes -> the gate loosens (`Kernel.Wide.cs`), `ParityTests` rerun |
| `aot` | The same pairs under Native AOT | `Generated` slower than `Scalar` only here -> the lane tables are read through the ILC listing and written as literals |
| `arrays` | Loops over arrays, axes and random draws: `AxisLoopBenchmark`, `StaticArrayBenchmark`, `InlineArrayBenchmark`, `EntityRandomBenchmark` | `Wrap` or `Settle` slower than `Scalar` -> the shuffle count of the gate is set for ARM64 on its own; `PassEntityRandom` -> the random lanes stay closed there |
| `held` | Constants held in registers (D199) against `9a200b77`, the commit before, two rounds | `Steer` not faster -> the held constants (`HeldSteps`) go; anything slower -> its cause is found |
| `heap` | A world's memory from mimalloc against the pinned heap, which EasyEcs uses without the library | mimalloc slower -> osx-arm64 keeps the pinned heap |

Dropped with the rewrite: the no-change check of `85e0394` against `d5e0227` (the lane tables under Native AOT). Both are
months old and their code has changed since; `aot` answers the question for the code that ships. The demo in a browser: it is
WebAssembly, the same on every machine, and CI and the site run it.

By hand, optional: a Godot export of `samples/Godot` to iOS or Android starts, without the log line the fallback to the
pinned heap writes.

## Not on the M4

- **SVE's PRFB**: the M4 has SVE in streaming mode only. The proof is the CI's `arm64` job (`ubuntu-24.04-arm`), run by
  hand: Actions -> CI -> Run workflow on the work branch. Its step "The prefetch this runner issues" passing (and
  every test) -> done; failing -> `Prefetching.IsSupported` keeps x86 only. The job has never run (backlog Finish 4):
  a wrong runner label fails at once and is fixed then.
- **The prefetch gates on an x86 machine with a 32 MiB last-level cache: not run** (owner, 2026-11-07). The docs pass
  records in the gates' decision record that they were proven only on this VM (260 MiB LLC), and that this run
  (`EASYECS_BENCH_ENTITIES=262144,1048576,4194304,16777216`, the four `*Prefetch*` / `*ChaseGate*` classes, Auto /
  Off / On per form) is what would move a gate.
