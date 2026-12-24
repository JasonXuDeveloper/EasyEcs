# The examples and the benchmarks in the newest forms (owner, L57)

Every example and every benchmark's EasyEcs side is read again against today's forms, whenever it was last changed. A
form is replaced wherever the newer one can express the same thing; one that stays says why in a comment. Skills:
`audit-code` (exemplar), `audit-perf` (A/B), `audit-naming` for a new name, `feature` for an API it turns out to need.

Status: the samples, templates and demo are done (2026-12-24, table below). The benchmarks were read on 2026-12-23,
nothing built or measured yet. "Candidate" means the newer form exists in the source; that it fits and is no slower is
proven when it is applied.

## Samples, templates, demo

Done: every C# file read; the analyzer at its default severities reports nothing; outputs unchanged.

| Where | Outcome |
|---|---|
| GameLoop, template, demo, Actors: `new Prefab().Set…` recipes | `[Prefab]` structs (`Player`, `Bullet`, `Spark`, `ShopKind`, `BankKind`). VoxelServer keeps builders: its recipes have buffers and absent columns |
| GameLoop clients, Actors' keys: `[LookupKey]` on a key that names one entity | `[UniqueKey]`, with the guide's actor pattern and the public skill |
| Template `SpawnSystem`: `Tick % Interval` in `OnUpdate` | `[UpdateInterval(Clock.TicksPerSecond, Phase = 1)]`. The pooled array of handles stays: no bulk `Instantiate` without a span (`World.cs`, `ArityGenerator`), and no API was added |
| MultiWorld | `Border` walks with `Read`, as VoxelServer's; its `Tally` is `[Accumulate]`. Its ghosts are still made again each exchange (every unit moves) |
| Godot `Render` | a `[ForEach]` runner; scalar, the buffer is packed by a running count, as the demo's `Frame.Write` |
| `Clamp` against `Min(Max())` | both write `Min(Max())`. `Math.Clamp` with bounds not known to be in order vectorizes with a check, except in a method that also defers a structural change (demo `Bounce`): there it is scalar |
| SaveLoad `WorldText` | `Read`, `HasItem` and `Item` (there is no generated `TryGet` for a buffer) |
| `World` parameters (GameLoop requests, demo `BurstSystem`, Actors `Mailman`) | stay: each spawns, destroys or writes another entity, or is host code |
| GameLoop `ReplicationSystem` | stays: it writes bytes into the send buffer on one thread; `Emit` and `[Drain]` would copy each record for nothing |
| HelloWorld, HotReload, VoxelServer | unchanged. VoxelServer's EECS055 and EECS107 suggestions (`ZombieTargetSystem`: sliced, stops at the first far ring) are left as reviewed |

## Benchmarks: what stands between them and full speed

1. **WorldSimulation, the headline.** Two of its methods opt out of the vector loop, and its reasons were measured before
   the lane-shape work: `CombatSystem.Fight` (two different structural changes, chance from the entity id) and
   `DeathSystem.CheckDeath` (the `HasNpc` read on the rare dead row). Try again: splitting a rare branch from the pass
   (cooldown and damage as a vector loop, the hit row by row through `Emit` / `[Drain]`), totals as
   `[Accumulate, Sum]` instead of `ref WorldStats`, `Respawn` and `Despawn` as bulk calls. No pass is parallel:
   a parallel variant is a separate row, never a replacement for the one-thread row.
2. **BattleServer.** Three scalar methods (`ZoneSystem`, the roll with three changes, the three changes of a row): the
   same split, or the generator learns several changes per method (`audit-vector-loops`), which serves 1 as well.
3. **`EasyEcs.Comparison`, the EasyEcs side.** Generic calls (`_entities[Next()].Get<Hp>().Value--`, `Remove<Buff>()`,
   `entity.Remove<Stunned>()`), hand loops over `Query<...>` in timed code, `StunRecover` scalar by option: each in the
   form the docs teach. Loops of setup checks are not timed and may stay.
4. **The feature classes** (`benchmarks/EasyEcs.Benchmark`): 104 `SimdMode.Off`, 90 generic calls, 25 suppressed rules.
   A row that is the scalar or generic twin of a comparison stays and is named so; every other row moves to the newest
   form. Each class gets a line in the table this work adds here: kept as twin, moved, or cannot (with the cause).
5. **Forms no benchmark shows.** List the public attributes and parameters without a row, and add the missing ones.

Rules that keep the numbers honest:

- the workload stays the same: the same results, checked in setup, before and after;
- the other libraries keep their own best public form; when EasyEcs' side gains a form, look for theirs too, and a change
  of the shared rules changes every port;
- a change ships by L33 (every round, 0 B, nothing slower); a newer form that is slower is a bug to find, not a reason to
  keep the old one silently;
- the site's numbers are read once, at the bench sync, on the final code.

## Order

1. After `voxel-regions` merges (its measurements need the machine to themselves).
2. The samples, templates and demo (done).
3. WorldSimulation and BattleServer, with the generator work they ask for (`generated-member-var-loops` goes with it).
4. The comparisons, then the feature classes.
5. Then the docs pass (`docs-pass.md`), whose pages include these files.
