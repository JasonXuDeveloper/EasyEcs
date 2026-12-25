# The examples and the benchmarks in the newest forms (owner, L57)

Every example and every benchmark's EasyEcs side is read again against today's forms, whenever it was last changed. A
form is replaced wherever the newer one can express the same thing; one that stays says why in a comment. Skills:
`audit-code` (exemplar), `audit-perf` (A/B), `audit-naming` for a new name, `feature` for an API it turns out to need.

Status: the samples, templates and demo are done, and so are the examples in the XML docs, the analyzer's messages and
the site's own code (2026-12-24, tables below). The benchmarks are done too (2026-12-25, items 1-5).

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

## XML docs, analyzer messages, the site's code

Every `<code>` block and code-like `<c>` of `src/` (except `VectorLoops`' internals in `Kernel/` and `Emit*.cs`), the
descriptors' messages, the code-fix titles and the snippets under `docs/app`, `docs/src`, `docs/scripts`. Changed
examples were compiled against the sources with every EECS rule a warning.

| Where | Outcome |
|---|---|
| `IDirectMapped<TKey>` | was a hand-written `Key` / `Slots` / `SlotOf`; now `[UniqueKey(SlotsPerAxis = 64)]`, which generates the same slot function. The tuple is unnamed: a named one is refused (EECS036) |
| `[Sum]`, `[Accumulate]` on the struct | were positional records, whose reductions run one row at a time (EECS055, a property); now fields |
| `Reduce<T>` | the method required `Health` without using it (EECS026); it now reads it |
| `Maybe<T>` | the `Regen` signature now says it writes the buff (a reader takes `ReadOnlyMaybe<T>`, EECS025) |
| `World.Descendants` | was a hand loop collecting ids; `AddTo(ids, includeRoot: true)` |
| `IIndexed<TKey>` | names the generated `world.XIndex` |
| EECS092's message and description | told users to write the `Clear` that `[Drain]` replaces (EECS109); `[Drain]` first, `Clear` for a span reader |
| Home page's SIMD card | showed a batch `[ForEach]` over spans, and a batch / per-entity ratio now 1.0x; a method for one row, against Friflo's hand-written SIMD |
| `llms.txt` facts (en, zh) | said a system derives from `EcsSystem`; `[EcsSystem] ref struct` |
| Home page's hero and three steps, the demo's labels | stay: newest; vector loops generated |
| `[ForEach]`, `MaxRows`, `[Consume]`, `[EntityMethod]`, `[Drain]`, pair, system, group, grid, declaration and parameter examples | stay: newest. The pair example's `Separate` and the cell examples compile without an EECS warning |
| `[GaussSeidel]`, `ISystemGroup` (`Receive { ... }`), `ITileLayers` (`=> ...`) | stay: elided bodies; a relaxation is a tile step, no newer form |
| `NativeAbi`'s C listing, the bindings' model listing | stay: C and a file format, no EasyEcs forms |
| Analyzer and code-fix doc comments that show the old form | stay: they say what the rule detects and rewrites |
| EECS129's `GetOrAddSingleton<T>()` | stays: it exists for tags and generic singletons, which have no generated member |
| `feature-comparison.ts`: a batch `[ForEach]` | stays while the comparison benchmark uses one (benchmarks, item 3 below) |

## Benchmarks: what stands between them and full speed

1. **WorldSimulation, the headline: done.** Its results are unchanged (digest of every component and counter at 1,000,
   10,000 and 100,000 entities; `EasyEcs.Comparison --check`). us, three interleaved rounds, base / new, 0 B: 10,000
   entities 76.6 / 62.3, 75.9 / 62.9, 74.3 / 61.4; 100,000 entities 859 / 712, 959 / 725, 840 / 767.

   | Method | Outcome |
   |---|---|
   | `CombatSystem.Fight` | a vector loop: cooldown and damage for every row, `Emit<Hit>` for the units hit; the rolls and the two changes in a `[Drain]`, `Afflict`. The changes flip bits in place, so doing them after the pass moves no row |
   | `DeathSystem.CheckDeath` | two vector loops, `KillNpc` and `KillPlayer`, over tables of their own: no `HasNpc` per row |
   | totals | `[Accumulate, Sum] WorldStats` through `Reduce<WorldStats>`; `AoiChanges` is gone |
   | `RespawnSystem.Despawn` | stays: each NPC is destroyed and its successor created at once, and bulk calls would hand out ids and rows in another order |
   | `ShootingSystem.Shoot` | stays: it creates an entity with values of the shooter's |
   | `Rng.Chance` | stays: `EntityRandom` draws other numbers, a change of the rules every port shares |
   | parallel | not tried: a separate row if one is wanted |
2. **BattleServer: done**, with several structural changes per method taught to the generator (D183). Its results are
   unchanged (digests at 1,000 and 30,000 units). 100,000 units, ms, base / new: 2.70 / 2.55, 2.66 / 2.46, 2.75 / 2.57.

   | Method | Outcome |
   |---|---|
   | `ZoneSystem.Enter` | a vector loop on request (`SimdMode.Require`, a value per row): about 46 us to 8-12 per tick at 30,000 units |
   | `StatusSystem.Thaw` | a vector loop as written (three changes, one condition); few units thaw, so its time is level to 2 us slower of 11 |
   | `StatusSystem.Afflict` | stays `Off`: only the units that just attacked, one in 6 to 12, need a roll, and a vector loop draws one for every unit. With every change taken out, two draws a unit cost 105-122 us as a vector loop and 58 row by row. `Emit` and `[Drain]` change the order rows move in, and with it the results |
3. **`EasyEcs.Comparison`, the EasyEcs side: read, one by one.** The other libraries' code is unchanged.

   | Class | Outcome |
   |---|---|
   | handles in `FeatureBenchmark`, `StructureComparisons`, `QueryComparisons`, `OperationBenchmark` | the generated members (`WriteHp()`, `RemoveBuff()`, `SetRating(...)`, `DisableVigor()`); the same calls inlined |
   | `BulkComparisons` (bulk start, volley), `StructureComparisons` (squads) | `CreateEntities(count, values)`: nobody read the handles. Friflo, Arch and DefaultEcs make one entity per call and keep theirs |
   | `StunRecover` | stays `Off`, one entity at a time: the ports do the same, and `RemoveAll` is the bulk comparison's |
   | the group and index lookups, the checks in setup | stay: a query with a filter known at run time (`InGroup(zone)`) is the documented form; checks are not timed |
4. **The feature classes: read, one by one.** 105 `SimdMode.Off`:

   | Rows | Outcome |
   |---|---|
   | `*Scalar`, `*Rows`, `*Each`, `*HandWritten`, `*Off`, `PerRow`, the unnamed rows of `EmitBenchmark` and `ReduceBenchmark` (their summary says so) | kept as twin of a vector row |
   | `HotColdBenchmark` (5) | kept: the row is the memory a pass walks, and only the split form would get a vector loop |
   | `Crowd` (4), `Nearest` (3): a grid or a list walked per row | kept: the forms the pair method is measured against (`Pairs`, `NearestPlayer`) |
   | `Timers.Woken` | cannot: it re-arms each entity in the wheel, in order |
   | `BattleServer.Afflict` | cannot profitably (table above) |

   Generic calls on handles became the generated members wherever a member exists. Those left are nested
   components named like another of their namespace (`Position`, `Armor`, `Dead`: such a type gets no members),
   `World.Read<T>()` walks, the generic call as the thing measured (`AccessBenchmark`, `SingleEntityBenchmark`), and the span kernels
   (`CoreClusters`). `ConsumeBenchmark` and `HierarchyBenchmark` create by count.
5. **Forms no benchmark shows**, from the public types and attribute properties against the benchmarks' text: `[Product]`
   and `[MaxBy]` run the loops `[Sum]` and `[MinBy]` have rows for; `[GaussSeidel(MaxSweeps)]` is a limit, not a path;
   `[UpdateBefore]`, `[Any]`, `[All]` and the diagnostics types cost at registration or per query, not per row. No row
   is missing.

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
3. WorldSimulation and BattleServer, with the generator work they ask for (done).
4. The comparisons, then the feature classes (done).
5. Then the docs pass (`docs-pass.md`), whose pages include these files.
