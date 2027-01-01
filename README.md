# EasyEcs

**EasyEcs is a high-performance archetype Entity Component System (ECS) for C# and .NET 10 and later**, for anything
that updates many entities every frame or tick: game servers, Godot 4 games, simulations and real-time backends. You
write plain structs and a `[ForEach]` method for one row. A source generator turns it into a vector loop, an analyzer
catches mistakes at compile time, and a warmed-up world allocates nothing.

<!-- bench:intro -->
A warmed-up world of 100,000 entities runs nine simulation systems in **717 μs** and
allocates **0 B**. In 42 head-to-head benchmarks against Friflo.Engine.ECS, Arch and DefaultEcs,
EasyEcs is faster in 37, within the measurement error in 2 and slower in 3
([full comparison](https://ecs.xgamedev.net/en/docs/comparison#feature-by-feature)).
<!-- /bench:intro -->

**Documentation: [ecs.xgamedev.net](https://ecs.xgamedev.net)** (English · [中文](https://ecs.xgamedev.net/zh))

[![NuGet](https://img.shields.io/nuget/v/EasyEcs?logo=nuget&color=004880)](https://www.nuget.org/packages/EasyEcs)
[![Downloads](https://img.shields.io/nuget/dt/EasyEcs?logo=nuget)](https://www.nuget.org/packages/EasyEcs)
[![CI](https://img.shields.io/github/actions/workflow/status/JasonXuDeveloper/EasyEcs/ci.yml?branch=master&logo=github&label=CI)](https://github.com/JasonXuDeveloper/EasyEcs/actions/workflows/ci.yml)
[![.NET 10+](https://img.shields.io/badge/.NET-10%2B-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet)
[![License: MIT](https://img.shields.io/github/license/JasonXuDeveloper/EasyEcs)](https://github.com/JasonXuDeveloper/EasyEcs/blob/master/LICENSE)

**Try it in your browser:** set the [live particle demo](https://ecs.xgamedev.net/en/docs/demo) to **100k**, then
move your pointer across the particles. The demo's C# runs through Mono AOT to WebAssembly. Its
[movement](demo/EasyEcs.Demo/Systems/MovementSystem.cs) and [drag](demo/EasyEcs.Demo/Systems/DragSystem.cs) systems
are plain `[ForEach]` methods written for one particle, which the generator turns into vector loops.

<a href="https://ecs.xgamedev.net/en/docs/demo"><img src="docs/public/demo-vortex-100k.png" alt="The EasyEcs browser demo moving 100,000 sparks" width="560"></a>

```bash
dotnet add package EasyEcs        # generator, analyzer and Nino included
```

## Why EasyEcs

- **SIMD without writing it.** A `[ForEach]` method over numbers becomes a vector loop, the way Unity's Burst compiles a
  job, with the same results bit for bit. No vector types in your code.
- **No garbage.** After warm-up, updates, queries and structural changes allocate nothing, and unit tests guard it.
- **Structural changes apply at once.** Spawn, destroy, add and remove components in the middle of a pass; there is no
  command buffer to flush. Toggling a status back and forth flips a bit and moves no row, so state can be tags.
- **React to changes, not to events.** `[Changed<T>]` visits only the rows written since a system last ran, writes
  through `ref` included, and `[Removed<T>]` finds the entities that lost a component.
- **Mistakes fail the build.** The bundled analyzer (EECS002-EECS140, with code fixes) reports stateful systems, systems
  that call each other, parallel code that would race, structural changes off the owner thread and more, and says why a
  method lost its vector loop.
- **Parallel without locks.** `[ForEach(Parallel = true)]` spreads a method over the cores; `Reduce<T>`, `Emit<T>`,
  `Lookup<T>`, `Scratch<T>` and `EntityRandom` parameters do what shared state would do with locks.
- **Neighbors and grids.** A `[Neighbor]` parameter runs a method for every pair of entities within a distance. A grid
  (water, light, heat) is computed one cell at a time over tiles that share their edges with their neighbors.
- **Built for processes that run for months.** Ids are recycled behind version-checked handles, memory is bounded by
  the peak entity count, and each world has one owner thread, so one world per thread scales across cores.
- **Callable from C, Rust, Node and Go.** `EasyEcs.Native` publishes a world as a C shared library, and the build writes
  the bindings.

## Features

[Features](https://ecs.xgamedev.net/docs/features) describes each one with what it costs and when to use it, [What to use when](https://ecs.xgamedev.net/en/docs/choose)
picks between them by task, and [API and complexity](https://ecs.xgamedev.net/docs/api) lists every call.

| Job | Guide pages |
|---|---|
| Data | [Entities, components and tags](https://ecs.xgamedev.net/docs/guide/basics/entities-and-components), [prefabs and cloning](https://ecs.xgamedev.net/docs/guide/basics/prefabs), [singletons](https://ecs.xgamedev.net/docs/guide/basics/singletons), [dynamic buffers](https://ecs.xgamedev.net/docs/guide/data/dynamic-buffers), [structural changes](https://ecs.xgamedev.net/docs/guide/changes/structural-changes), [bulk changes](https://ecs.xgamedev.net/docs/guide/changes/bulk), [cleanup and disable](https://ecs.xgamedev.net/docs/guide/changes/cleanup-and-disable) |
| Logic | [Systems](https://ecs.xgamedev.net/docs/guide/basics/systems), [queries, struct jobs and lambda passes](https://ecs.xgamedev.net/docs/guide/basics/queries) |
| Speed | [Vector loops, parallel and batch methods](https://ecs.xgamedev.net/docs/guide/performance/high-performance), [reductions, lookups, emitted records, random numbers](https://ecs.xgamedev.net/docs/guide/performance/threading#reductions), [grids](https://ecs.xgamedev.net/docs/guide/performance/grids), [steps that settle](https://ecs.xgamedev.net/en/docs/guide/performance/settling-steps), [neighbor pairs](https://ecs.xgamedev.net/en/docs/guide/performance/pairs), [threads](https://ecs.xgamedev.net/docs/guide/performance/threading) |
| Changes | [Change tracking, removal detection, destroy log](https://ecs.xgamedev.net/docs/guide/changes/change-tracking) |
| Finding | [Value indexes and relations](https://ecs.xgamedev.net/docs/guide/data/indexes-and-relations), [hierarchy](https://ecs.xgamedev.net/docs/guide/data/hierarchy), [table groups](https://ecs.xgamedev.net/docs/guide/data/groups) |
| Saving | [Snapshots](https://ecs.xgamedev.net/docs/guide/saves/snapshots), [saves and restarts](https://ecs.xgamedev.net/docs/guide/saves/saves), [migration and plugin unloading](https://ecs.xgamedev.net/docs/guide/saves/migration-and-unload) |
| Operating | [Timing and introspection](https://ecs.xgamedev.net/docs/guide/production/diagnostics), [analyzer rules](https://ecs.xgamedev.net/docs/guide/help/analyzer), [other languages](https://ecs.xgamedev.net/en/docs/guide/production/interop) |

## Example

Data is plain structs, each system is one `[ForEach]` method, and systems cooperate only through the data they write:

```csharp
using EasyEcs;

public record struct Position(float X, float Y) : IComponent;
public record struct Velocity(float X, float Y) : IComponent;
public record struct Health(int Value) : IComponent, ITracked; // writes are tracked
public struct Dead : IComponent;                               // a tag
public record struct Clock(float Dt) : ISingletonComponent;    // one value per world

[EcsSystem]
public ref struct MovementSystem
{
    [ForEach, Without<Dead>]                                   // in reads, ref writes
    static void Move(ref Position p, in Velocity v, in Clock clock)
    {
        p.X += v.X * clock.Dt;
        p.Y += v.Y * clock.Dt;
    }
}

[EcsSystem, UpdateAfter<MovementSystem>]                       // registration order otherwise
public ref struct DeathSystem
{
    [ForEach, Without<Dead>, Changed<Health>]                  // written since last run
    static void Die(Entity unit, in Health hp)
    {
        if (hp.Value <= 0) unit.SetDead();                     // visible at once
    }
}
```

The host owns the world and ticks it:

```csharp
using var world = new World();
world.SetClock(1 / 30f);                                       // set the singleton first
world.AddSystem<MovementSystem>();
world.AddSystem<DeathSystem>();

var hero = world.CreateEntity(new Position(0, 0), new Velocity(1, 0), new Health(100));
world.Update();                                                // 0 B per update once warmed up
hero.SetHealth(0);                                             // DeathSystem sees it
world.Update();
System.Console.WriteLine(hero.IsDead);                         // True
```

<details>
<summary>What the generator writes for <code>Move</code></summary>

`Move` above is a method for one row. The generator writes it as a vector loop over the two columns (trimmed here; rows
past the last whole vector run `Move` itself):

```csharp doccheck=skip
// As it runs with AVX-512, with readable names; other processors run it over Vector256 or Vector128
var dt = Vector512.Create(clock.Dt);                     // read once, not per row
for (; i < end; i += Vector512<float>.Count)             // 16 floats: the X and Y of 8 entities
{
    var position = Vector512.LoadUnsafe(ref positions, i);
    var velocity = Vector512.LoadUnsafe(ref velocities, i);
    position = position + velocity * dt;
    position.StoreUnsafe(ref positions, i);
}
```

</details>

[A full battle server](https://ecs.xgamedev.net/docs/example) uses most features
(parallel steering, replication by change tracking and removal detection, NPC kinds as prefabs, bags of loot in
dynamic buffers, indexes, relations, snapshots, system groups, struct jobs) in one world; it is the battle server benchmark below and the world of the scenario tests. The step-by-step tutorial is
[Getting started](https://ecs.xgamedev.net/docs/getting-started).

## When to use it

| Good fit | Probably not |
|---|---|
| Game servers and simulations on .NET 10 and later (MMO zones, AOI, combat, voxel worlds, grids of water or heat), and Godot 4 .NET games ([sample](samples/Godot)) | Unity or other runtimes below .NET 10: EasyEcs targets `net10.0` (Unity support is [being evaluated](https://ecs.xgamedev.net/en/docs/roadmap#unity)) |
| Worlds where state flips constantly (buffs, deaths, spawns): structural changes are immediate and cheap | Code that needs structural changes recorded from many threads at once (use one owner thread and a queue) |
| Long-running processes where GC pauses and unbounded growth matter | Code that wants objects with behavior, or systems calling each other |
| One world per thread, many worlds per process; `ParallelSystems` for heavy independent systems | Many threads mutating one world's component values without coordination |

## Performance

The headline benchmark is a whole server tick of nine systems (movement, AOI, combat, status effects, death, respawn,
projectiles and more), with entities that spawn, die, gain and lose components every tick
([what it simulates](https://ecs.xgamedev.net/docs/performance#benchmarks)). The battle server row runs the [example](https://ecs.xgamedev.net/docs/example), which uses
most features (no grids or saves).

<!-- bench:tick -->
BenchmarkDotNet 0.15.2, .NET 10.0.16, INTEL XEON PLATINUM 8573C 2.30GHz, 2 cores, Ubuntu 26.04.1 LTS.

| One server tick | Entities | Time | Allocated per tick |
|---|---:|---:|---:|
| One world | 10,000 | 63.2 μs | 0 B |
| One world | 100,000 | 717 μs | 0 B |
| Four worlds, one per thread | 4 × 25,000 | 361 μs | 0 B |
| [Battle server](https://ecs.xgamedev.net/en/docs/example), most features | 100,000 | 2.59 ms | 0 B |

A `[ForEach]` method adding `Velocity` to `Position` costs 0.19 ns per entity (one archetype, a vector loop);
the same addition written as a plain loop over two arrays costs 0.99 ns.
<!-- /bench:tick -->

More benchmarks and how to run them are in [Performance](https://ecs.xgamedev.net/docs/performance):

```bash
dotnet run -c Release --project benchmarks/EasyEcs.Benchmark -- --filter '*'
```

## Compared with other ECS libraries

<!-- bench:comparison-summary -->
42 head-to-head benchmarks (project `EasyEcs.Comparison`, same machine) port the same work to Friflo.Engine.ECS 3.6, Arch 3.2 and DefaultEcs 0.17,
each library its own idiomatic way, and check in setup that every library computes the same result. EasyEcs is
faster in 37, within the measurement error in 2 and slower in 3. "Its time vs EasyEcs" is the time of the
fastest other library over the time of EasyEcs (2× = it takes twice as long); the site sorts the same data live
([feature by feature](https://ecs.xgamedev.net/en/docs/comparison#feature-by-feature)).

The full server tick over 100,000 entities, with what each library allocates per tick: EasyEcs 735 μs (0 B), Friflo.Engine.ECS 1.31 ms (0 B), Arch 1.94 ms (0 B), DefaultEcs 4.18 ms (60.9 KB).
<!-- /bench:comparison-summary -->

<!-- bench:comparison-tables -->
**Clear leads** (35), where the next-fastest library takes at least 1.25 times as long:

| What is measured | EasyEcs | Next fastest | Its time vs EasyEcs |
|---|---:|---|---:|
| [Add a component to 100,000 entities by query, then remove it](https://ecs.xgamedev.net/en/docs/comparison#bulk) | 18.7 μs | Arch 605 μs | **32×** |
| [Iterate with the entity handle of each row](https://ecs.xgamedev.net/en/docs/comparison#operations) | 6.44 μs | Friflo.Engine.ECS 53.8 μs | **8.4×** |
| [Add and remove a tag in the passes that find them (1,000 of 100,000)](https://ecs.xgamedev.net/en/docs/comparison#structural-changes) | 22.0 μs | Friflo.Engine.ECS 161 μs | **7.3×** |
| [Iterate two components and a singleton](https://ecs.xgamedev.net/en/docs/comparison#operations) | 35.1 μs | Friflo.Engine.ECS 209 μs | **6.0×** |
| [Iterate in batches, reading entity ids only where needed](https://ecs.xgamedev.net/en/docs/comparison#operations) | 5.76 μs | Friflo.Engine.ECS 32.5 μs | **5.6×** |
| [Add and remove a tag in the passes that find them (10 of 100,000)](https://ecs.xgamedev.net/en/docs/comparison#structural-changes) | 11.7 μs | Friflo.Engine.ECS 65.2 μs | **5.6×** |
| [Scan 100,000 entities for the 10 written, without a change filter](https://ecs.xgamedev.net/en/docs/comparison#change-tracking) | 6.04 μs | Friflo.Engine.ECS 32.7 μs | **5.4×** |
| [Steer 100,000 agents on all cores (parallel query)](https://ecs.xgamedev.net/en/docs/comparison#parallel) | 156 μs | DefaultEcs 764 μs | **4.9×** |
| [Four independent systems over 100,000 entities, in parallel](https://ecs.xgamedev.net/en/docs/comparison#parallel) | 79.0 μs | DefaultEcs 318 μs | **4.0×** |
| [Put 100 of 100,000 entities to sleep, wake the last ones](https://ecs.xgamedev.net/en/docs/comparison#disabling) | 10.5 μs | Friflo.Engine.ECS 39.7 μs | **3.8×** |
| [Move 100,000 entities: two components, per entity](https://ecs.xgamedev.net/en/docs/comparison#operations) | 62.8 μs | Friflo.Engine.ECS 220 μs | **3.5×** |
| [Create 100,000 three-component entities one by one in a fresh world, room reserved first](https://ecs.xgamedev.net/en/docs/comparison#cold-create) | 1.18 ms | Arch 3.58 ms, 3.85 MB allocated | **3.0×** |
| [Four independent systems over 100,000 entities, one after another](https://ecs.xgamedev.net/en/docs/comparison#parallel) | 136 μs | DefaultEcs 397 μs | **2.91×** |
| [Create 1,000 parent-child squads, destroy them in cascade](https://ecs.xgamedev.net/en/docs/comparison#hierarchy) | 349 μs | Friflo.Engine.ECS 934 μs | **2.68×** |
| [Move 10,000 agents and push each away from the neighbors within its radius](https://ecs.xgamedev.net/en/docs/comparison#neighbors) | 631 μs | Friflo.Engine.ECS 1.68 ms | **2.67×** |
| [Add a status component to 5% of 100,000 entities, then remove it](https://ecs.xgamedev.net/en/docs/comparison#operations) | 243 μs | DefaultEcs 642 μs | **2.64×** |
| [Query 100,000 players by value: a rating range, zone sums](https://ecs.xgamedev.net/en/docs/comparison#indexes-and-relations) | 95.1 μs | Friflo.Engine.ECS 251 μs | **2.64×** |
| [Iterate one component over 100,000 entities](https://ecs.xgamedev.net/en/docs/comparison#operations) | 17.0 μs | Arch 42.5 μs | **2.50×** |
| [Iterate with a filter: the players among 100,000 entities](https://ecs.xgamedev.net/en/docs/comparison#operations) | 5.13 μs | Arch 12.8 μs | **2.49×** |
| [Create 100,000 three-component entities in a fresh world in one call (the others' fastest way)](https://ecs.xgamedev.net/en/docs/comparison#cold-create) | 723 μs | Arch 1.40 ms, 3.85 MB allocated | **1.94×** |
| [Spawn 5,000 entities from a prefab, then destroy them](https://ecs.xgamedev.net/en/docs/comparison#operations) | 118 μs | Friflo.Engine.ECS 229 μs | **1.94×** |
| [Save 10,000 entities and load them back](https://ecs.xgamedev.net/en/docs/comparison#saves) | 88.4 μs | Arch 166 μs | **1.88×** |
| [The full server tick: nine systems over 10,000 entities](https://ecs.xgamedev.net/en/docs/comparison#the-same-server-tick) | 64.6 μs | Friflo.Engine.ECS 118 μs | **1.83×** |
| [Find the 10 of 100,000 entities written this tick](https://ecs.xgamedev.net/en/docs/comparison#change-tracking) | 436 ns | Arch 777 ns | **1.78×** |
| [The full server tick: nine systems over 100,000 entities](https://ecs.xgamedev.net/en/docs/comparison#the-same-server-tick) | 735 μs | Friflo.Engine.ECS 1.31 ms | **1.78×** |
| [Put 10,000 of 100,000 entities to sleep, wake the last ones](https://ecs.xgamedev.net/en/docs/comparison#disabling) | 366 μs | DefaultEcs 641 μs | **1.75×** |
| [Count 100 inventories through an index (1 item traded)](https://ecs.xgamedev.net/en/docs/comparison#indexes-and-relations) | 385 ns | DefaultEcs 651 ns | **1.69×** |
| [Scan 100,000 entities for the 1,000 written, without a change filter](https://ecs.xgamedev.net/en/docs/comparison#change-tracking) | 28.3 μs | Friflo.Engine.ECS 46.7 μs | **1.65×** |
| [Spawn 10,000 entities beside 100,000, then destroy them](https://ecs.xgamedev.net/en/docs/comparison#bulk) | 73.8 μs | Arch 116 μs | **1.57×** |
| [Find the 1,000 of 100,000 entities written this tick](https://ecs.xgamedev.net/en/docs/comparison#change-tracking) | 30.2 μs | Friflo.Engine.ECS 46.7 μs | **1.55×** |
| [Count 100 inventories through an index (100 items traded)](https://ecs.xgamedev.net/en/docs/comparison#indexes-and-relations) | 5.74 μs | DefaultEcs 7.82 μs | **1.36×** |
| [Create 100,000 three-component entities one by one in a fresh world, nothing reserved](https://ecs.xgamedev.net/en/docs/comparison#cold-create) | 1.55 ms | Arch 2.11 ms, 3.92 MB allocated | **1.36×** |
| [Rewire 100 of 10,000 friend lists, walk 100 follower sets](https://ecs.xgamedev.net/en/docs/comparison#indexes-and-relations) | 17.1 μs | Friflo.Engine.ECS 21.9 μs | **1.28×** |
| [Damage or heal 100,000 units under a condition, clamped, counting the damaged](https://ecs.xgamedev.net/en/docs/comparison#conditional-arithmetic) | 25.5 μs | Friflo.Engine.ECS 32.4 μs | **1.27×** |
| [Create 5,000 entities one by one, then destroy them](https://ecs.xgamedev.net/en/docs/comparison#operations) | 139 μs | Friflo.Engine.ECS 175 μs | **1.26×** |

<details>
<summary><b>The 2 close results and the 5 where another library is faster</b></summary>

**Close**, EasyEcs ahead by less than that:

| What is measured | EasyEcs | Next fastest | Its time vs EasyEcs |
|---|---:|---|---:|
| [Iterate three components over 100,000 entities](https://ecs.xgamedev.net/en/docs/comparison#operations) | 56.2 μs | Friflo.Engine.ECS 67.1 μs | 1.19× |
| [Move 100,000 entities with SIMD over spans](https://ecs.xgamedev.net/en/docs/comparison#operations) | 66.5 μs | Friflo.Engine.ECS 68.4 μs | 1.03× |

**Where another library is faster**, with the reason where the benchmark source gives one:

| What is measured | EasyEcs | Faster library | Its time vs EasyEcs | Why |
|---|---:|---|---:|---|
| [Find the 1,000 of 100,000 entities that lost a component](https://ecs.xgamedev.net/en/docs/comparison#removal-detection) | 63.0 μs | Friflo.Engine.ECS 62.4 μs | 0.99× (within error) | Friflo's `OnComponentRemoved` event collects each id as the removal happens; `[Removed<T>]` finds the removals when the pass runs. At this many removals the two cost about the same, and `[Removed<T>]` needs no subscription. |
| [Add to one component of 100,000 entities spread over 16 archetypes](https://ecs.xgamedev.net/en/docs/comparison#fragmentation) | 8.14 μs | Friflo.Engine.ECS 7.92 μs | 0.97× (within error) | The fastest loop of each other library is a vector loop written by hand, and does the same work as the one EasyEcs generates from a method for one unit. What differs is how often it starts: once per table in an archetype library, once over the one pool DefaultEcs keeps per component. |
| [Add to one component of 100,000 entities spread over 256 archetypes](https://ecs.xgamedev.net/en/docs/comparison#fragmentation) | 8.40 μs | DefaultEcs 8.03 μs | 0.96× | The fastest loop of each other library is a vector loop written by hand, and does the same work as the one EasyEcs generates from a method for one unit. What differs is how often it starts: once per table in an archetype library, once over the one pool DefaultEcs keeps per component. |
| [Find the 10 of 100,000 entities that lost a component](https://ecs.xgamedev.net/en/docs/comparison#removal-detection) | 712 ns | Friflo.Engine.ECS 585 ns | 0.82× | Friflo's `OnComponentRemoved` event pushes each id into a list you keep as the removal happens, a cost per removal; `[Removed<T>]` finds the removals through per-block summaries, a fixed cost per pass that 10 removals do not cover. `[Removed<T>]` needs no subscription. |
| [Read and write a component of 10,000 of 100,000 entities through handles, in shuffled order](https://ecs.xgamedev.net/en/docs/comparison#random-access) | 44.4 μs | DefaultEcs 18.7 μs | 0.42× | An archetype library finds the entity’s table and row, then the column; DefaultEcs indexes one pool per component by entity id and does not check that the entity is alive. |

</details>
<!-- /bench:comparison-tables -->

What each library has built in:

| | EasyEcs | Friflo.Engine.ECS | Arch | DefaultEcs |
|---|:-:|:-:|:-:|:-:|
| Structural changes inside a query loop, applied at once | ✅ | ❌ command buffer | ✅ structural queries | ⚠️ unsafe |
| Change tracking ("rows written since") | ✅ | ❌ | ❌ | ✅ explicit notify |
| Removal detection ("entities that lost a component since") | ✅ | ⚠️ events | ⚠️ a marker tag, or events (`Arch-Events`) | ✅ `WhenRemoved` sets |
| Prefabs and cloning | ✅ prefabs outside the world, `Clone` | ⚠️ clone an entity of the store | ❌ | ⚠️ `CopyTo` an entity |
| Value index | ✅ | ✅ | ❌ | ✅ |
| Relations with reverse lookup | ✅ | ✅ | ❌ | ❌ |
| In-memory world snapshot | ✅ | ❌ | ❌ | ❌ |
| Systems, groups, parallel systems | ✅ | ✅ (no parallel systems) | ❌ core | ✅ |
| Source-generated systems + analyzer | ✅ | ❌ | ❌ | ❌ |
| 0 B per tick | ✅ | ✅ | ✅ | ❌ |
| Events | ❌ (state is data) | ✅ | ⚠️ `Arch-Events` build | ✅ |
| Serialization | ✅ `Save` / `Load` (Nino) | ✅ JSON | ✅ `Arch.Persistence` | ✅ text, binary |
| Godot 4 (.NET) | ✅ net10.0+ project | ✅ | ✅ | ✅ |
| Unity / netstandard | ❌ net10.0+ | ✅ | ✅ | ✅ |

## Documentation

The documentation lives at **[ecs.xgamedev.net](https://ecs.xgamedev.net)**; its sources are the markdown files in
[`docs/content`](docs/content).

| | |
|---|---|
| [Getting started](https://ecs.xgamedev.net/docs/getting-started) | Step-by-step tutorial: entities, components, tags, queries, systems, singletons, groups, the update loop. |
| [Features](https://ecs.xgamedev.net/docs/features) | Every feature: what it does, when to use it, when not, what it costs. |
| [What to use when](https://ecs.xgamedev.net/en/docs/choose) | The first choice for each task, and when to use something else. |
| [Comparison](https://ecs.xgamedev.net/docs/comparison) | Features and benchmarks against Friflo.Engine.ECS, Arch and DefaultEcs. |
| [Guide](https://ecs.xgamedev.net/docs#guide) | One page per concept: entities and components, prefabs and cloning, queries, systems, singletons, structural changes, change tracking and removal detection, dynamic buffers, indexes and relations, hierarchy, groups, cleanup and disable, bulk changes, snapshots, saves, migration and unloading, `ref` and `await`, threading, high-performance code, vector loops, neighbor pairs, grids, hosting, testing, diagnostics, native interop, troubleshooting, analyzer rules. |
| [ECS principles](https://ecs.xgamedev.net/docs/ecs-principles) | How to design features with entities, components, singletons and systems. |
| [Design questions](https://ecs.xgamedev.net/docs/faq) | Why there are no events, what is thread-safe, how to change a component. |
| [Samples](https://ecs.xgamedev.net/en/docs/samples) | Runnable programs in learning order: hello world, a game loop, saving and loading, one world per thread, hot reload, actors, a Minecraft-style server, a Godot project, a world driven from C, Rust, Node and Go. |
| [API reference](https://ecs.xgamedev.net/docs/api) | Every public API with its complexity. |
| [Performance guide](https://ecs.xgamedev.net/docs/performance) | Which API to use when, do's and don'ts, benchmarks. |
| [Architecture](https://ecs.xgamedev.net/docs/architecture) | Storage, memory layout, archetypes, id recycling, iteration safety, generators. |
| [Migration guide](https://ecs.xgamedev.net/en/docs/migration) | What to change when upgrading: between 4.x releases, from v3 to v4 and from v2 to v3. |

The [documentation index](https://ecs.xgamedev.net/docs) suggests a reading order.

### With an AI assistant

Install the EasyEcs skill, and Claude Code, Cursor, Codex, Copilot or any agent that reads
[Agent Skills](https://agentskills.io) follows the EasyEcs rules when it writes your ECS code:

```bash
npx skills add JasonXuDeveloper/EasyEcs
```

[Using EasyEcs with AI assistants](https://ecs.xgamedev.net/en/docs/ai#agent-skill) covers the skill, `llms.txt` and the
Markdown copy of every page.

## What's new in 4.8

- **Vector loops** from plain `[ForEach]` methods, and `SimdMode.Require` to keep them
  ([vector loops](https://ecs.xgamedev.net/en/docs/guide/performance/vector-loops)).
- **Parallel passes without locks**: `Reduce<T>`, `Emit<T>`, `Lookup<T>`, `Scratch<T>`, `EntityRandom`
  ([threading](https://ecs.xgamedev.net/en/docs/guide/performance/threading#reductions)).
- **Grids** computed one cell or tile at a time ([grids](https://ecs.xgamedev.net/en/docs/guide/performance/grids))
  and **neighbor pairs** with
  `[Neighbor]` ([pairs](https://ecs.xgamedev.net/en/docs/guide/performance/pairs)).
- **Lists of handles**: `world.Prefetch<T>(list)` for a loop in a large world, and `EntityList`, which keeps each entity's row,
  for a list walked several times, in a `foreach` or as `list.ForEach(static (ref Health h) => ...)`
  ([entities](https://ecs.xgamedev.net/en/docs/guide/basics/entities-and-components#prefetch)).
- **Other languages**: `EasyEcs.Native` with bindings for C, Rust, Node and Go
  ([native interop](https://ecs.xgamedev.net/en/docs/guide/production/interop)).
- **An agent skill**: `npx skills add JasonXuDeveloper/EasyEcs` ([AI assistants](https://ecs.xgamedev.net/en/docs/ai#agent-skill)).
- **Needs code changes**: a system is now an `[EcsSystem]` ref struct of static methods instead of a class deriving
  from `EcsSystem` (there is a code fix; see the [migration guide](https://ecs.xgamedev.net/en/docs/migration#v4-8-systems)),
  `World.ParallelChunkRows` is `World.MaxChunkSize`, `[WithAny<T>]` with one type is gone, and several analyzer
  suggestions are warnings now.

Everything in each release is in the [changelog](https://ecs.xgamedev.net/en/docs/changelog), and what to change when upgrading in the
[migration guide](https://ecs.xgamedev.net/en/docs/migration).

## License

[MIT](https://github.com/JasonXuDeveloper/EasyEcs/blob/master/LICENSE)
