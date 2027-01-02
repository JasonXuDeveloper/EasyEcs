# EasyEcs

[![NuGet](https://img.shields.io/nuget/v/EasyEcs?logo=nuget&color=004880)](https://www.nuget.org/packages/EasyEcs)
[![Downloads](https://img.shields.io/nuget/dt/EasyEcs?logo=nuget)](https://www.nuget.org/packages/EasyEcs)
[![CI](https://img.shields.io/github/actions/workflow/status/JasonXuDeveloper/EasyEcs/ci.yml?branch=master&logo=github&label=CI)](https://github.com/JasonXuDeveloper/EasyEcs/actions/workflows/ci.yml)
[![.NET 10+](https://img.shields.io/badge/.NET-10%2B-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet)
[![License: MIT](https://img.shields.io/github/license/JasonXuDeveloper/EasyEcs)](https://github.com/JasonXuDeveloper/EasyEcs/blob/master/LICENSE)

**A high-performance C# Entity Component System (ECS) with a simple API and an official skill for AI coding agents.**

<!-- bench:intro -->
**Fastest of four C# ECS libraries in our game server benchmark. 100,000 entities, 9 systems, 735 μs per tick, no garbage after warm-up.** [Compare all four](https://ecs.xgamedev.net/en/docs/comparison#the-same-server-tick)
<!-- /bench:intro -->

Write your game rules in plain C#. EasyEcs generates SIMD loops for suitable methods, combines compatible passes
and adapts parallel work to the cost of each update. Use it for game servers, Godot 4 games, simulations and
real-time applications on .NET 10+.

[Quickstart](https://ecs.xgamedev.net/en/docs/getting-started) ·
[AI agents](https://ecs.xgamedev.net/en/docs/ai) ·
[Live particle demo](https://ecs.xgamedev.net/en/docs/demo) ·
[Benchmarks](https://ecs.xgamedev.net/en/docs/comparison) ·
[Docs](https://ecs.xgamedev.net/en/docs) · [中文文档](https://ecs.xgamedev.net/zh/docs)

**Add EasyEcs** to your .NET project. The source generator, analyzer and code fixes are included.

```bash
dotnet add package EasyEcs
```

**Using an AI coding agent?** Install the optional [EasyEcs skill](https://ecs.xgamedev.net/en/docs/ai#agent-skill)
in your project. It covers component design, parallel work, performance and how to fix analyzer diagnostics.

```bash
npx skills add JasonXuDeveloper/EasyEcs
```

The [Agent Skills](https://agentskills.io) format works with Claude Code, Codex, GitHub Copilot, Cursor, Gemini CLI,
OpenCode, Antigravity, Cline, Kiro CLI, Trae, Qwen Code, Kimi Code CLI and
[other agents](https://github.com/vercel-labs/skills/blob/main/docs/agents.md).
For chat assistants, share the [docs index](https://ecs.xgamedev.net/llms.txt) or a page as Markdown.

## 100,000 monsters. Write the rule for two.

Try this prompt with your agent:

> Calculate the push on each monster in a crowd. Push nearby monsters apart and nudge each one toward
> its neighbors' velocity. Reset the push every tick. Don't write a spatial grid by hand.

Here's the rule from the [crowd benchmark](https://github.com/JasonXuDeveloper/EasyEcs/blob/master/benchmarks/EasyEcs.Benchmark/Locality/CrowdPairs.cs)
as a system. Each monster has a position, a velocity and a push to apply when it moves.

<!-- crowd:system -->
```csharp
using EasyEcs;

[EcsSystem]
public ref struct SeparationSystem
{
    const float Range2 = 1f, Drag = 0.5f;

    [ForEach]
    static void Reset(ref Push push) => push = default;

    [ForEach(Parallel = true)]
    static void Separate(in Position position, in Velocity velocity,
        ref Push push, [Neighbor] in Position other,
        [Neighbor] in Velocity otherVelocity)
    {
        float dx = position.X - other.X, dy = position.Y - other.Y;
        float d2 = dx * dx + dy * dy;
        if (d2 >= Range2 || d2 == 0) return;

        float weight = Range2 - d2;
        push.X += weight * (dx + Drag * (otherVelocity.X - velocity.X));
        push.Y += weight * (dy + Drag * (otherVelocity.Y - velocity.Y));
    }
}
```

```mermaid
flowchart TB
    A["Current monster<br/>Position, Velocity"] -->|in: read| S[Separate]
    B["Neighbor<br/>Position, Velocity"] -->|Neighbor + in: read| S
    S -->|ref: add to| P["Current monster's Push"]
```

`[Neighbor]` supplies the other monster's components. Both positions and velocities are read-only (`in`).
Only the current monster's `Push` changes (`ref`). The distance check excludes monsters at or beyond the radius
and any at exactly the same point, including the monster itself.

<details>
<summary>Run the example: add these types below the system in Program.cs</summary>

<!-- crowd:program -->
```csharp
public record struct Position(float X, float Y) : IComponent;
public record struct Velocity(float X, float Y) : IComponent;
public record struct Push(float X, float Y) : IComponent;

public static class Program
{
    public static void Main()
    {
        using var world = new World();
        world.AddSystem<SeparationSystem>();
        var left = world.CreateEntity(new Position(0, 0), new Velocity(), new Push());
        world.CreateEntity(new Position(0.5f, 0), new Velocity(), new Push());
        world.Update();
        System.Console.WriteLine(left.Push.X); // -0.375
        System.Console.WriteLine(world.DescribeSchedule());
    }
}
```

Replace the contents of a .NET 10+ console project's `Program.cs` with the two blocks and run `dotnet run`.
With both monsters at rest, the one on the left gets a push to the left. The schedule describes the generated loops.

</details>

<details>
<summary>How does EasyEcs find nearby monsters?</summary>

The generator reads the radius from the distance check. EasyEcs keeps nearby positions close in memory
and skips whole groups that are too far apart. The method still checks the exact distance.
[Neighbor search and its limits](https://ecs.xgamedev.net/en/docs/guide/performance/pairs#cutoff)

</details>

<details>
<summary>What the generator writes: the SIMD loop</summary>

One neighbor is compared with several monsters at once. This is the inner step for X, trimmed and renamed.
`Vector<float>` adapts to the CPU. The loop writes back once it has visited the group's candidate neighbors.

<!-- crowd:vector -->
```csharp doccheck=skip
// Broadcast one neighbor across the current monsters.
var dx = x - Vector.Create(other.X);
var dy = y - Vector.Create(other.Y);
var d2 = dx * dx + dy * dy;
var skip = Vector.GreaterThanOrEqual(d2, range2) | Vector.Equals(d2, zero);
var next = pushX + (range2 - d2) * (dx + drag * (Vector.Create(otherVelocity.X) - vx));
// Keep the old push for inactive or out-of-range lanes.
pushX = Vector.ConditionalSelect(active & ~skip, next, pushX);
```

</details>

<details>
<summary>How does Parallel = true split the work?</summary>

The generated call (names shortened) passes two filters and the number of spatial axes, not a thread count:

<!-- crowd:parallel -->
```csharp doccheck=skip
SeparateJob job = default;
world.ForPairsParallel<Position, PositionOrder, SeparateJob>(
    ref job, in rows, in neighbors, 2);
```

The runtime hands out chunks of current monsters. Threads can read the same neighbor, but only one thread
writes each monster's push. Small jobs can stay on the calling thread.

</details>

<!-- bench:crowd -->
| Push calculation for 100,000 monsters | Time per tick | Allocated |
|---|---:|---:|
| Grid of entity IDs | 110 ms | 0 B |
| Grid of copied components | 46.7 ms | 0 B |
| EasyEcs, one thread | 5.14 ms | 0 B |
| EasyEcs, parallel | 2.73 ms | 0 B |
<!-- /bench:crowd -->

About 24 neighbors per monster. Includes clearing and accumulating pushes, not movement or rendering.
[Benchmark setup and results](https://ecs.xgamedev.net/en/docs/guide/performance/pairs#what-it-costs)

## Why EasyEcs

- **Separate rules, one loop.** Keep gravity and movement in separate methods. EasyEcs can
  [combine compatible passes](https://ecs.xgamedev.net/en/docs/guide/basics/systems#fusion) without changing their results.
- **SIMD without hand-written vectors.** Write the arithmetic for one entity. `SimdMode.Require` makes the build fail if a later edit
  prevents the generator from producing a vector loop.
- **No garbage.** Once every list has grown to the size your game needs (the warm-up), updating, querying, spawning and
  destroying allocate no memory, so the GC has nothing to collect. Unit tests guard it.
- **Changes apply at once.** Spawn, destroy, add and remove components in the middle of a loop; there is no command buffer
  to flush. Turning a status such as `Stunned` on and off flips one bit, so a state can simply be a component.
- **React to changes, not to events.** `[Changed<T>]` visits only the entities written since a system last ran, writes
  through `ref` included, and `[Removed<T>]` finds the entities that lost a component.
- **Build-time checks.** The bundled analyzer (with code fixes) reports stateful systems, systems
  that call each other, parallel code that would race, structural changes off the owner thread and more, and says why a
  method could not use SIMD.
- **Parallel without locks.** `[ForEach(Parallel = true)]` spreads a method over the cores; `Reduce<T>`, `Emit<T>`,
  `Lookup<T>`, `Scratch<T>` and `EntityRandom` parameters do what shared state would do with locks.
- **Neighbors and grids.** A `[Neighbor]` parameter runs a method for every pair of entities within a distance. A grid
  (water, light, heat) is computed one cell at a time over tiles that share their edges with their neighbors.
- **Built for processes that run for months.** Ids are recycled behind version-checked handles, memory is bounded by
  the peak entity count, and each world has one owner thread, so one world per thread scales across cores.
- **Callable from C, Rust, Node and Go.** `EasyEcs.Native` publishes a world as a C shared library, and the build writes
  the bindings.

For large worlds, [prefetch scattered reads](https://ecs.xgamedev.net/en/docs/guide/basics/entities-and-components#prefetch),
[spread work across ticks](https://ecs.xgamedev.net/en/docs/features#slices) or
[cap the work per update](https://ecs.xgamedev.net/en/docs/features#max-rows).
Quiet [grid tiles](https://ecs.xgamedev.net/en/docs/guide/performance/settling-steps#sleep) sleep until something can change them.
[Reused snapshots](https://ecs.xgamedev.net/en/docs/guide/saves/snapshots) can skip untouched tracked data when the structure stays the same.

**Check what changed after an edit.** `world.DescribeSchedule()` shows which methods got SIMD loops, which
share a pass and why systems wait. Turn on `WorldOptions.MeasureSystems` to inspect actual
[per-system times and allocations](https://ecs.xgamedev.net/en/docs/guide/production/diagnostics#timing).

## Performance

The headline benchmark is a whole server tick of nine systems (movement, AOI, combat, status effects, death, respawn,
projectiles and more), with entities that spawn, die, gain and lose components every tick
([what it simulates](https://ecs.xgamedev.net/en/docs/performance#benchmarks)). The battle server row runs the [example](https://ecs.xgamedev.net/en/docs/example), which uses
most features (no grids or saves).

<details>
<summary>Standalone benchmarks: one world, four worlds and the battle server</summary>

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

More benchmarks and how to run them are in [Performance](https://ecs.xgamedev.net/en/docs/performance):

```bash
dotnet run -c Release --project benchmarks/EasyEcs.Benchmark -- --filter '*'
```

</details>

## Compared with other ECS libraries

<!-- bench:comparison-summary -->
42 head-to-head benchmarks (project `EasyEcs.Comparison`, same machine) port the same work to Friflo.Engine.ECS 3.6, Arch 3.2 and DefaultEcs 0.17,
each library its own idiomatic way, and check in setup that every library computes the same result. EasyEcs is
faster in 37, within the measurement error in 2 and slower in 3. "Its time vs EasyEcs" is the time of the
fastest other library over the time of EasyEcs (2× = it takes twice as long); the site sorts the same data live
([feature by feature](https://ecs.xgamedev.net/en/docs/comparison#feature-by-feature)).

| Same server tick, 100,000 entities | Time | Allocated |
|---|---:|---:|
| EasyEcs | 735 μs | 0 B |
| Friflo.Engine.ECS | 1.31 ms | 0 B |
| Arch | 1.94 ms | 0 B |
| DefaultEcs | 4.18 ms | 60.9 KB |
<!-- /bench:comparison-summary -->

<details>
<summary>Compare individual operations, including close results and losses</summary>

<!-- bench:comparison-tables -->
The 10 biggest of 35 clear leads (the next-fastest library takes at least 1.25 times as long):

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

<details>
<summary><b>The other 25 clear leads</b></summary>

| What is measured | EasyEcs | Next fastest | Its time vs EasyEcs |
|---|---:|---|---:|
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

</details>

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

</details>

<details>
<summary>What each library has built in</summary>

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
| No garbage while updating | ✅ | ✅ | ✅ | ❌ |
| Events | ❌ (state is data) | ✅ | ⚠️ `Arch-Events` build | ✅ |
| Serialization | ✅ `Save` / `Load` (Nino) | ✅ JSON | ✅ `Arch.Persistence` | ✅ text, binary |
| Godot 4 (.NET) | ✅ net10.0+ project | ✅ | ✅ | ✅ |
| Unity / netstandard | ❌ net10.0+ | ✅ | ✅ | ✅ |

</details>

## When to use it

| Good fit | Probably not |
|---|---|
| Game servers and simulations on .NET 10 and later (MMO zones, AOI, combat, voxel worlds, grids of water or heat), and Godot 4 .NET games ([sample](samples/Godot)) | Unity or other runtimes below .NET 10: EasyEcs targets `net10.0` (Unity support is [being evaluated](https://ecs.xgamedev.net/en/docs/roadmap#unity)) |
| Worlds where state flips constantly (buffs, deaths, spawns): structural changes are immediate and cheap | Code that needs structural changes recorded from many threads at once (use one owner thread and a queue) |
| Long-running processes where GC pauses and unbounded growth matter | Code that wants objects with behavior, or systems calling each other |
| One world per thread, many worlds per process; `ParallelSystems` for heavy independent systems | Many threads mutating one world's component values without coordination |

## Features

[Features](https://ecs.xgamedev.net/en/docs/features) describes each one with what it costs and when to use it, [What to use when](https://ecs.xgamedev.net/en/docs/choose)
picks between them by task, and [API and complexity](https://ecs.xgamedev.net/en/docs/api) lists every call.

<details>
<summary>All guides by task</summary>

| Job | Guide pages |
|---|---|
| Data | [Entities, components and tags](https://ecs.xgamedev.net/en/docs/guide/basics/entities-and-components), [prefabs and cloning](https://ecs.xgamedev.net/en/docs/guide/basics/prefabs), [singletons](https://ecs.xgamedev.net/en/docs/guide/basics/singletons), [dynamic buffers](https://ecs.xgamedev.net/en/docs/guide/data/dynamic-buffers), [structural changes](https://ecs.xgamedev.net/en/docs/guide/changes/structural-changes), [bulk changes](https://ecs.xgamedev.net/en/docs/guide/changes/bulk), [cleanup and disable](https://ecs.xgamedev.net/en/docs/guide/changes/cleanup-and-disable) |
| Logic | [Systems](https://ecs.xgamedev.net/en/docs/guide/basics/systems), [queries, struct jobs and lambda passes](https://ecs.xgamedev.net/en/docs/guide/basics/queries) |
| Speed | [Vector loops, parallel and batch methods](https://ecs.xgamedev.net/en/docs/guide/performance/high-performance), [reductions, lookups, emitted records, random numbers](https://ecs.xgamedev.net/en/docs/guide/performance/threading#reductions), [grids](https://ecs.xgamedev.net/en/docs/guide/performance/grids), [steps that settle](https://ecs.xgamedev.net/en/docs/guide/performance/settling-steps), [neighbor pairs](https://ecs.xgamedev.net/en/docs/guide/performance/pairs), [threads](https://ecs.xgamedev.net/en/docs/guide/performance/threading) |
| Changes | [Change tracking, removal detection, destroy log](https://ecs.xgamedev.net/en/docs/guide/changes/change-tracking) |
| Finding | [Value indexes and relations](https://ecs.xgamedev.net/en/docs/guide/data/indexes-and-relations), [hierarchy](https://ecs.xgamedev.net/en/docs/guide/data/hierarchy), [table groups](https://ecs.xgamedev.net/en/docs/guide/data/groups) |
| Saving | [Snapshots](https://ecs.xgamedev.net/en/docs/guide/saves/snapshots), [saves and restarts](https://ecs.xgamedev.net/en/docs/guide/saves/saves), [migration and plugin unloading](https://ecs.xgamedev.net/en/docs/guide/saves/migration-and-unload) |
| Operating | [Timing and introspection](https://ecs.xgamedev.net/en/docs/guide/production/diagnostics), [analyzer rules](https://ecs.xgamedev.net/en/docs/guide/help/analyzer), [other languages](https://ecs.xgamedev.net/en/docs/guide/production/interop) |

</details>

## Documentation

Start with [Getting started](https://ecs.xgamedev.net/en/docs/getting-started); the
[documentation index](https://ecs.xgamedev.net/en/docs) suggests a reading order. Besides the guide pages above:

| | |
|---|---|
| [ECS principles](https://ecs.xgamedev.net/en/docs/ecs-principles) | How to design features with entities, components, singletons and systems. |
| [Design questions](https://ecs.xgamedev.net/en/docs/faq) | Why there are no events, what is thread-safe, how to change a component. |
| [Samples](https://ecs.xgamedev.net/en/docs/samples) | Runnable programs in learning order: hello world, a game loop, saving and loading, one world per thread, hot reload, actors, a Minecraft-style server, a Godot project, a world driven from C, Rust, Node and Go. |
| [Performance guide](https://ecs.xgamedev.net/en/docs/performance) | Which API to use when, do's and don'ts, benchmarks. |
| [Architecture](https://ecs.xgamedev.net/en/docs/architecture) | Storage, memory layout, archetypes, id recycling, iteration safety, generators. |
| [Migration guide](https://ecs.xgamedev.net/en/docs/migration) | What to change when upgrading: between 4.x releases, from v3 to v4 and from v2 to v3. |

Try the [particle demo](https://ecs.xgamedev.net/en/docs/demo) in your browser or walk through the
[battle server](https://ecs.xgamedev.net/en/docs/example) from steering to replication.

<a href="https://ecs.xgamedev.net/en/docs/demo"><img src="https://raw.githubusercontent.com/JasonXuDeveloper/EasyEcs/master/docs/public/demo-vortex-100k.png" alt="The EasyEcs browser demo moving 100,000 sparks" width="560"></a>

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
