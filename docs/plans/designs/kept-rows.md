# A list of handles that keeps its rows (owner, L77)

**Goal.** A list of handles walked more than once does not look its entities up again: faster than DefaultEcs' random access
while no row moved, and at least as fast as `world.Prefetch` (D188) otherwise. 0 B in steady state.

**What was tried first** (a hand-laid probe, `--dev` job, 10,000 hits in random order on an 8-byte component, us; 2.10 GHz VM, 2 MiB L2):

| Form | 10,000 | 100,000 | 262,144 | 16,000,000 |
| --- | --- | --- | --- | --- |
| Today's access | 27-29 | 64-65 | 78-79 | 323-344 |
| `world.Prefetch` | 26-27 | 46-48 | 58 | 231 |
| DefaultEcs | 13.5-14.2 | 21-22 | 36-37 | 227-235 |
| Records resolved in blocks of 32, AVX2 gathers | 31 | 57 | 66 | |
| The same, records and rows prefetched | 35 | 46 | 56 | |
| The same without prefetches, the body in lanes too | 27 | 51 | 56 | |
| 4-byte index, one comparison for liveness and range, 8-byte ids | 22 | 31 | 53 | 316 |
| The same, prefetched | 24 | 29 | 36 | 211 |
| **Kept rows, no row moved** | 10-13 | 14-18 | 18 | 114-121 |
| The same, prefetched | 11 | 14 | 16-17 | 103-106 |
| **Kept rows, each checked against its table's id** | 21 | 29-31 | 43-44 | 267-273 |
| The same, prefetched | 21-22 | 27 | 38-40 | 256-262 |
| First walk: looked up and kept | 38-40 | 75 | 92-94 | 448-450 |

SIMD lost: a gather is no faster than the scalar loads, and the bytes read per hit (a 16-byte handle, a 16-byte record) are the
cost. The kept row leaves both out. The block, lane and index rows are one round; the kept rows three (two at 16,000,000).

**Design.**
- A row is kept as its table and slot. `World.StorageVersion` equal to the walk's before: the kept rows are used as they are.
  It is read again at every step, as the body may make structural changes.
- Otherwise each kept row is checked against the id and version its table holds at that slot (`Archetype.Slots`), which
  answers liveness too; a miss goes through the entity's record and is kept again. A table that went (id reused, trimmed) must fail
  the check, not read freed memory.
- A row without the component (presence bits), a managed column, a dead handle: what `Entity.Get` does, at the same step.
- Prefetching on D147's gate, no second mechanism.
- One implementation for 1 to 9 components: the kept row is the entity's, not a component's (ArityGenerator writes the wrappers).

**Open: the public form**, for the owner's popup, with a name by `audit-naming`. Two shapes: an extension of D188's loop
(`foreach (var target in world.Prefetch<Wounds>(list))` over a list that keeps rows), or a type of its own walked with
`foreach`, whose element gives the component by `ref` without a second lookup. The numbers above need the second: an element that is
a plain `Entity` looks its component up again.

**Also to measure:** worlds of many tables; a tick with 0.1 %, 1 % and 10 % of the listed entities moved or destroyed; two to four walks a tick
of one list; the list growing and shrinking. The gain must hold in the real implementation, not only in the probe.
