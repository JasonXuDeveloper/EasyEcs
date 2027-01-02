# The owner's hardware runs (internal, not published)

> Every run that needs hardware this VM does not have is the owner's, on an M4, once every code change is done (owner,
> 2026-11-07). **Done on 2027-01-02**: two runs of `tools/perf/arm64.sh` (Apple M4, macOS 27.0.1, .NET 10.0.0). Nothing is left. The
> script stays for the next change to the ARM64 forms: `tools/perf/arm64.sh --fresh`, about an hour and a half, plugged in, Low
> Power Mode off, the machine unused; its report is `BenchmarkDotNet.Artifacts/arm64-results.tar.gz`.

## What each step decides, and what it said

| Step | What changes what | 2027-01-02 |
|---|---|---|
| `checks` | A failure is a bug on ARM64: fixed before the release | passed twice: the vector loop tests, the Native AOT app, the Rust host |
| `loops` | `Generated` slower than `Scalar` -> the gate closes for that form; a forced form faster in both sizes -> it loosens | every open form wins, 1.15 to 92 times; `Brake` and `Aim`, forced, gain nothing: the gates stay. `Brake`'s rows were 1.23 to 1.47 times slower than the plain loop: fixed (D146) |
| `aot` | `Generated` slower only here -> the lane tables are written as literals | no such case: they stay statics (H5) |
| `arrays` | `Generated` slower -> the gate is set for ARM64 on its own | all win but `Pick`, 1.2 times slower at 100,000 rows: fixed (`TableLanes.Pick128`, one `TBL`) |
| `pairs` | `Generated` slower in its fastest round -> its cause is found | after the fixes: `Brake` level (1.00, 1.02), `Pick` and `PickPoint` 1.35 to 2.1 times faster than the rows |

Two more questions were answered once and left the script (git has the steps):

- **Constants held in registers (D199)** against the commit before them: `Steer` 0.82 of the time at 1,000 rows, level at 100,000: they stay.
  `Hurt` and `Hit`, two axis loops run along, were within the noise (fastest process 0.86 to 1.07).
- **mimalloc against the pinned heap**: faster only where a world grows; slower in ticks, copies and restores. A Mac with Apple silicon keeps
  the pinned heap by default (D170, with the numbers).

Noise: a process macOS puts on an efficiency core takes 1.5 to 1.7 times as long, for minutes. So sides alternate in rounds and the
fastest process of each is read.

## Not on the M4

- **SVE's PRFB**: the M4 has SVE in streaming mode only. The proof is the CI's `arm64` job (`ubuntu-24.04-arm`), run by
  hand: Actions -> CI -> Run workflow on the work branch. Its step "The prefetch this runner issues" passing (and
  every test) -> done; failing -> `Prefetching.IsSupported` keeps x86 only. Done: the job is green since
  3dc23883 (run 52857671449).
- **The prefetch gates on an x86 machine with a 32 MiB last-level cache: not run** (owner, 2026-11-07). The docs pass
  records in the gates' decision record that they were proven only on this VM (260 MiB LLC), and that this run
  (`EASYECS_BENCH_ENTITIES=262144,1048576,4194304,16777216`, the four `*Prefetch*` / `*ChaseGate*` classes, Auto /
  Off / On per form) is what would move a gate.
