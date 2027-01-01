# VoxelServer

A Minecraft-style server on an ECS world: 20 ticks a second like a vanilla server, chunks loaded around the players,
saved to region files behind them and read back when a player returns, water that spreads and recedes by Minecraft's
rules and carries whatever stands in it, blocks dug into items anyone can pick up, zombies at night that follow
the nearest player's scent around walls and pits and catch fire under the sky by day, only what changed sent to the clients, and the world saved
when the server stops. The map is two worlds, each on its own thread, with ghosts and handovers at the border between
them. Fifty bots play for a minute of game time, a day and a night twice. Read
[GameLoop](../GameLoop) first.

What each file teaches, with its code, is on the docs site:
[VoxelServer](https://ecs.xgamedev.net/en/docs/samples/voxel-server)
([中文](https://ecs.xgamedev.net/zh/docs/samples/voxel-server)).

## Files, in reading order

| File | What it holds |
|---|---|
| [Components/](Components) | the data, one file per part of the world: [Chunks.cs](Components/Chunks.cs) (blocks, chunks, load requests, `Fresh`, `Unloading`, `Viewers`), [Water.cs](Components/Water.cs) (the water, its height map and the data of its passes), [Bodies.cs](Components/Bodies.cs) (`Position`, `Velocity`, `Health`, `InChunk`, `Visible`: what every player, zombie and item has, and the `EntityUpdate` clients get), [Players.cs](Components/Players.cs) (`Input`, `Score`, the inventory, `ViewCenter`), [Mobs.cs](Components/Mobs.cs) (zombies, items), [Scent.cs](Components/Scent.cs) (the zombies' distance field: `Ground`, `Footing`, `Scent`, `Seed`, `Trail`, `Footprint`), [Singletons.cs](Components/Singletons.cs) |
| [Groups.cs](Groups.cs) | the groups around the simulation (the default group): `ClientInput`, `Replication` |
| [Rules.cs](Rules.cs) | the numbers of the game (ticks, speeds, damage, ranges) and the spawn points |
| [Terrain.cs](Terrain.cs) | chunk coordinates, terrain generation, `Nearby` (the blocks, water and height map around a body, one chunk lookup), the square of chunks around a point and the strip a view gains |
| [Systems/Chunks.cs](Systems/Chunks.cs) | `ChunkReadSystem`, `ChunkGenerateSystem`, `ChunkUnloadSystem`, `ChunkSaveSystem`: a chunk's life |
| [Systems/Water/](Systems/Water) | one system per file: [HeightMap.cs](Systems/Water/HeightMap.cs) and [Wake.cs](Systems/Water/Wake.cs) (a block update), then the passes: [Flow.cs](Systems/Water/Flow.cs) (the shader, which reads its halo from the neighbors and writes the next water into the tile's second buffer, swapped in after the pass), [Settle.cs](Systems/Water/Settle.cs) (the step's count, and sleep); [Float.cs](Systems/Water/Float.cs) |
| [Systems/Scent/](Systems/Scent) | the zombies' distance field, one system per file: [Footing.cs](Systems/Scent/Footing.cs) (where a zombie can stand), [Footprint.cs](Systems/Scent/Footprint.cs) (the column a player stands on), [Hunt.cs](Systems/Scent/Hunt.cs) (the field sleeps by day), [Seed.cs](Systems/Scent/Seed.cs) (the scent under the players), then the pass: [Step.cs](Systems/Scent/Step.cs) (the shader, a `[GaussSeidel]` step settling each chunk in place) |
| [Systems/Movement.cs](Systems/Movement.cs) | `PlayerMoveSystem`, `PhysicsSystem` (steps, walls, gravity), `GridSystem` (the entities by chunk) |
| [Systems/Aoi.cs](Systems/Aoi.cs) | the areas of interest: `AoiViewSystem` (a player's view), `AoiChunkSystem` (a chunk loaded), `AoiSpawnSystem` (an entity crossing), `AoiDespawnSystem` (an entity gone) |
| [Systems/Zombies.cs](Systems/Zombies.cs) | `NightSpawnSystem`, `ZombieTargetSystem`, `ZombieChaseSystem` (down the scent's trail), `ZombieAttackSystem`, `FireSystem` (the sun, the fire, the water) |
| [Systems/Items.cs](Systems/Items.cs) | `DigSystem`, `PickupSystem` and the inventory, `ItemExpirySystem` (the ordered index of drop ticks) |
| [Systems/Health.cs](Systems/Health.cs) | `ZombieDeathSystem`, `PlayerRespawnSystem` |
| [Systems/Replication.cs](Systems/Replication.cs) | `SendChunksSystem`, `ChunkSentSystem`, `SendEntitiesSystem`, `SendPacketsSystem`, `ClockSystem` (the first system of the simulation) |
| [Zones/](Zones) | the map as two worlds: [Zone.cs](Zones/Zone.cs) (the three rules, `Zone`, `Ghost`), [Border.cs](Zones/Border.cs) (the exchange between two ticks: bodies that crossed, ghost players, ghost chunks), [Map.cs](Zones/Map.cs) (the zones and their tick) |
| [Program.cs](Program.cs) | the world and its options, the prefabs, the systems in tick order, the players, the top diggers, the save on stop |
| [Host/](Host) | plumbing that is not the ECS lesson: the bots that stand in for clients, the region files in memory, the tick loop and its report, the thread of the second zone, options |
| [Benchmark/](Benchmark) | `TickBenchmark`: a hundred ticks of the server under BenchmarkDotNet, from the same saved state each iteration (`dotnet run -c Release --project samples/VoxelServer/Benchmark -- --filter '*'`) |

## Run it

```bash
dotnet run -c Release --project samples/VoxelServer                      # 50 bots, one minute of game time
dotnet run -c Release --project samples/VoxelServer -- --players 2000    # a crowd
dotnet run -c Release --project samples/VoxelServer -- --zones 1         # the map as one world
dotnet run -c Release --project samples/VoxelServer -- --realtime        # 20 ticks a second, like a vanilla server
dotnet run -c Release --project samples/VoxelServer -- --schedule        # the order the systems run in
```

## Expected output

```text
tick   200 (day  ): 50 players, 90 chunks, 4022 water, 0 zombies, 78 items
tick   400 (night): 50 players, 115 chunks, 7370 water, 44 zombies, 109 items
tick   600 (day  ): 50 players, 148 chunks, 8762 water, 128 zombies, 119 items
tick   800 (day  ): 50 players, 162 chunks, 10328 water, 0 zombies, 117 items
tick  1000 (night): 50 players, 176 chunks, 13908 water, 44 zombies, 93 items
tick  1200 (day  ): 50 players, 196 chunks, 13487 water, 128 zombies, 112 items
zones: 22 and 28 players; 784 bodies crossed the border
chunks: 227 generated, 83 unloaded, 52 loaded back
blocks dug: 649; items: 385 picked up, 236 expired
zombies: 257 spawned, 128 burned, 327 hits; player deaths: 37
water: 17806 cells filled, 9778 ticks of bodies carried
view: 3974 chunks sent, 2724 forgotten; 46778 entities came into view, 18478 left it, 21910 despawned
sent: 34556 block updates, 2708023 entity updates (47154 KiB)
top diggers: player 9 (27) player 48 (23) player 1 (23)
restarted from the save: 50 players, 196 chunks, 13487 water, 128 zombies; 31 chunks in the region files
```

The world, the springs, the bots and the spawns come from integer hashes, so every run prints the same. The chunks
grow as the bots walk out; the ones left behind go to the region files and come back when a bot returns. The water
spreads from the springs and fills the pits the bots dig; zombies rise each night and burn by day.

stderr gets the timings, which depend on the machine: the average tick against the 50 ms budget, each system's
average run and its allocations, and the size of the save. The allocations are the chunks' buffers while the pool has
none to give back, the region files, and the tables and indexes growing to their peak. Even with 2,000 players
and their zombies a tick takes a small part of the budget on a 4-core VM, most of it in the physics, the water and
the pickups: the bots start packed on a strip 48 blocks wide, so every view is full.

## How it differs from a vanilla server

- Days are 30 seconds, items last 15 seconds and fire hurts four times as often, so a one-minute run sees all of it.
- The server moves the players (from their input); a vanilla server trusts the client's movement and checks it.
- One distance decides which chunks are loaded and simulated around a player and which entities it sees: those of
  its chunks. A vanilla server tracks each entity within a range of its kind, checked every tick.
- No mob cap, no light levels, no despawn of far mobs, no keep-alive and no players joining or leaving.
