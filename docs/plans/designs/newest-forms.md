# The examples and the benchmarks in the newest forms (owner, L57)

Every example and every benchmark's EasyEcs side is read again against today's forms, whenever it was last changed. A
form is replaced wherever the newer one can express the same thing; one that stays says why in a comment. Skills:
`audit-code` (exemplar), `audit-perf` (A/B), `audit-naming` for a new name, `feature` for an API it turns out to need.

Status: read on 2026-12-23, nothing built or measured yet. "Candidate" means the newer form exists in the source; that it
fits and is no slower is proven when it is applied.

## Samples, templates, demo

| Where | Today | Candidate |
|---|---|---|
| GameLoop `Prefabs`, `Program.cs`; template `Spawner`; demo `Units.Spark`; Actors' two kinds | `new Prefab().SetPosition(0, 0)...` kept in a singleton or a static | `[Prefab]` types, as BattleServer's `Grunt`; one whose values are options of the run stays a builder |
| template `SpawnSystem` | `Clock.Tick % spawner.Interval == 0` in `OnUpdate`; a pooled array rented for handles nobody reads | `[UpdateInterval]` where the interval is a constant; a bulk `Instantiate` without handles does not exist (`World.cs:201` wants a span): decide whether it is worth adding, `feature` |
| MultiWorld `Border` | two `foreach` over `Query<Position>` that fill id lists | the forms VoxelServer's region worlds settle on (`Zones/Border.cs`), so both samples teach one border; `[ForEach]` runners or `CollectIds` |
| Godot `Render` | `foreach` over `Query<Position>` writing a float array | a `[ForEach]` runner, as the demo's `Frame.Write`; then whether the scatter by a counter can be a vector loop |
| Godot `BounceSystem` | `Math.Clamp` on both axes | the demo writes `Min(Max())` and says `Clamp` keeps the loop scalar: check which holds now, and make the samples and the demo agree |
| SaveLoad `WorldText` | `player.TryGet<DynamicBuffer<Item>>(out var bag)`, the last generic call in the small samples | the generated `TryGet` member of the buffer |
| GameLoop request systems, Actors `Mailman`, demo `BurstSystem` | a `World` parameter | a narrower parameter (`Lookup<T>`, `Emit<T>`) where it covers the use; `World` stays where the method spawns |
| demo `Frame.Write` | row by row through `count++` | check for a form with the row's index; the reason in a comment if none |
| HelloWorld, HotReload, Actors' systems | in today's forms as read | none found; confirm with the analyzer at every severity |
| VoxelServer | on `voxel-regions` | read again after it merges, `GridSystem`'s `SimdMode.Off` included |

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
2. The samples, templates and demo.
3. WorldSimulation and BattleServer, with the generator work they ask for (`generated-member-var-loops` goes with it).
4. The comparisons, then the feature classes.
5. Then the docs pass (`docs-pass.md`), whose pages include these files.
