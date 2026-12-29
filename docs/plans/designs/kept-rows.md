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

## Stage 1: the real implementation (`EntityList`, internal)

`Lookups/EntityList.cs` + ArityGenerator's `EntityListWalks.g.cs`; tests `Lookups/EntityListTests.cs`; benchmarks
`Lookups/EntityListBenchmark.cs`. A place is a table id and a row; one `StorageVersion` (64 bits now: it does not wrap) per 64 entities
says whether their places are right. `--dev` job, two rounds, one walk over the whole list in random order, us, the tick's
moves subtracted; the 2.1 GHz VM (Sapphire Rapids, 2 MiB L2):

| Walk | 10,000 | 100,000 | 262,144 |
| --- | --- | --- | --- |
| Handles | 32-33 | 692-697 | 2,238-2,298 |
| `world.Prefetch` | 28-29 | 493-499 | 1,470-1,501 |
| DefaultEcs | 13 | 191-200 | 973-986 |
| **List, no row moved** | 16-17 | 200-208 | 881-934 |
| List, one row moved since | 29-30 | 491-496 | 1,661-1,701 |
| List, 1 % moved since | 31-32 | 518-538 | 2,042-2,114 |
| List filled with others, then walked | 52-54 | 818-832 | 2,327-2,353 |
| The caller's own handles compared at each walk, no row moved | 25-26 | 346-352 | 1,191-1,240 |

The handles' row was measured before `Entity.At` took the table by reference (one move fewer in a handle's access). One
round after it, no row moved: handles 28.6 / 654 / 2,079, the list 17.2 / 196 / 911, prefetching 17.3 / 198 / 897.

What was found on the way:
- `EntityId ==` on ids the JIT holds in registers writes two halves to the stack and reads them back as one word: a store that is
  not forwarded. With that and a branch on the last table looked at, the first version took 86 us at 10,000 after a move, now 30. `EntityList` compares words in memory; the
  operator itself is unchanged and worth its own item.
- One field more in the walk is spilled and reloaded at every step; the walk has five that live across its cold calls.
- A prefetch pays only while a check runs (two misses an entity): a walk that finds its rows right overlaps its misses by itself, and
  prefetching a block first cost 1.5x at 100,000.
- After a structural change made by the body the elements left in the block look themselves up (up to 63), instead of
  checking again: one comparison less a step.

**Correction.** The "row moved" and "% moved" rows above moved no row: the benchmark toggled a component whose place the row kept
(presence bits), so they measured a check after a structural change, not one after moves. Stage 2 measures both apart.

## Stage 2: what ships (`EntityList`, public; D195 has the numbers and the losing cases)

Whether a block has to be checked is asked of its tables now, not of the world's `StorageVersion`:
- `World.Vacated` counts the rows that lost their entity (`Archetype.Vacate`, at the six places that take entities out of rows), and
  `Archetype.LastVacated` is the count at the table's last one. Creations, growth and presence bits change neither.
- A block keeps the id of the one table all its entities are in, -1 for several. While that table lost none since, the block is right.
- It helps changes outside the listed tables and in place (0.4-0.6 of the time). After a listed entity moved, the walk checks as in stage
  1: level with it, no faster.

Tried on the way (`--dev`, two rounds; one listed entity moved, against stage 1):

| Form | 10,000 | 100,000 | 262,144 |
| --- | --- | --- | --- |
| A version per eight rows of a table | 1.7-2.0 | 2.0-2.4 | 1.8-1.9 |
| The check in two passes (find the moved ones, then look them up) | 1.23-1.32 | 1.09-1.27 | 1.05-1.28 |

When a block's table is found decides the rest (default job, three rounds, against stage 1; "filled" is a list filled and walked once):

| Form | 1 % moved, 10,000 | Filled, 10,000 | Filled, 100,000 |
| --- | --- | --- | --- |
| In the check that looked something up, all 64 places read | 1.05-1.06 | | |
| The same, stopping at the first place in another table | 1.03-1.05 | 1.09-1.15 | 1.05-1.10 |
| The looked-up places compared with the first, the scan only if they agree | 1.01-1.02 | 1.02-1.08 | 1.02-1.08 |
| **In the next check that finds every place right (ships)** | 1.03-1.04 | 1.00-1.04 | 1.01-1.10 |

The last is over 3 % in no row in all three rounds. With 100 rows of an unlisted table changed it takes 0.37-0.63 of the time.

Structural changes (three interleaved default rounds: churn, bulk, destroy, sort, migration, group moves): level. The nearest is
`BulkBenchmark.StunAndLift` at 1.02-1.05. A table takes 8 bytes more.

Both walks stay. The prefetching one is faster while it checks from 100,000 entities on (one entity moved: 480 µs against 546), and level
otherwise; the plain one cannot do it by itself, because it does not know which components the body uses.
