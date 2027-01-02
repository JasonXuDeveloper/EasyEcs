# EasyEcs.Templates

Start a [C# game server](https://ecs.xgamedev.net/en/docs/guide/basics/project-structure) on .NET 10+.
The starter project spawns, moves and expires bullets at 20 ticks per second.

## Commands

```bash
dotnet new install EasyEcs.Templates
dotnet new easyecs -n MyServer
cd MyServer
dotnet run -- --ticks 100
```

For NUnit tests, use `dotnet new easyecs -n MyServer --tests` **instead of** the second command.
From `MyServer`, run `dotnet test MyServer.Tests` to test each system in isolation.

Using a coding agent? Install the optional [EasyEcs skill](https://ecs.xgamedev.net/en/docs/ai) in `MyServer`:

```bash
npx skills add JasonXuDeveloper/EasyEcs
```

Try asking it to add gravity to the bullets and test that their vertical velocity changes after one tick.
To add a system yourself, run `dotnet new easyecs-system -n RegenSystem -o Systems`.

`easyecs-system` takes the project's root namespace when it runs inside the project, as above; pass
`--namespace` to choose another.

## What you get

```text
MyServer/
├── MyServer.csproj
├── Program.cs                   the host: world setup, the fixed-tick loop, Ctrl+C, --ticks
├── Components/
│   ├── Movement.cs              Position, Velocity
│   ├── Lifetime.cs              Lifetime: ticks left before an entity goes
│   ├── Clock.cs                 Clock: a singleton, the tick and its length
│   ├── Bullet.cs                Bullet: a [Prefab], what every bullet starts with
│   └── Spawner.cs               Spawner: a singleton, the wave size
├── Systems/
│   ├── SpawnSystem.cs           a wave of bullets from the prefab every second
│   ├── MovementSystem.cs        moves by velocity over one tick
│   ├── LifetimeSystem.cs        destroys what ran out of time
│   ├── ClockSystem.cs           advances the clock
│   └── RegenSystem.cs           (from easyecs-system)
└── MyServer.Tests/              (with --tests)
    ├── MyServer.Tests.csproj
    ├── SpawnSystemTests.cs
    ├── MovementSystemTests.cs
    ├── LifetimeSystemTests.cs
    └── ClockSystemTests.cs
```

What each part teaches:

- **Components/**: components are plain data, grouped by what they describe; singletons (`Clock`, `Spawner`) hold
  one value per world. A `[Prefab]` struct, `Bullet`, declares what every bullet starts with.
- **Systems/**: one system per file and per responsibility, no state of their own. The game's rules live here:
  even "spawn a wave every second" is `SpawnSystem`, an `[UpdateInterval]` system reading the `Spawner`.
- **Program.cs**: only the host. It sets the singletons (with named arguments), adds the systems in order, and
  calls `world.Update()` on a fixed tick, printing the entity count once a second and
  `stopped after N ticks` at the end.
- **Tests**: a system is tested through a world of its own: the singletons and entities it needs, one update,
  assertions on the data it left.
- **easyecs-system**: a system file with nothing but the system and a sketch of a `[ForEach]` method to fill in
  with your components.

## How the package is built

`EasyEcs.Templates/content/` holds the templates; `EASYECS_VERSION` in it becomes the version of
`Directory.Build.props` when the package is packed. `templates/smoke.sh` packs EasyEcs and the templates into a
local feed, creates `easyecs --tests` and an `easyecs-system` in its `Systems/` folder (checking the namespace),
then builds, runs and tests the result (CI runs it).
