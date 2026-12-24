using EasyEcs;
using Nino.Core;
using VoxelServer;

// A Minecraft-style server: 20 ticks a second, chunks loaded around the players, blocks dug into items, springs whose
// water runs and carries whoever stands in it, zombies at night. Options: --players N (50), --ticks N (1200: one
// minute, a day and a night twice), --zones 1 (the map as one world, not two), --realtime, --schedule (print the order
// the systems run in and stop).
int players = Support.Option(args, "--players", 50);
int ticks = Support.Option(args, "--ticks", 1200);
int zones = Support.Option(args, "--zones", 2) == 1 ? 1 : 2;

var capacity = Rules.CapacityFor(players);
using var map = new Map(zones, capacity, measure: true);

if (args.Contains("--schedule"))
{
    Console.WriteLine(map.Zones[0].DescribeSchedule());
    return;
}

map.AddPlayers(players);
Server.Run(map, ticks, args.Contains("--realtime"));

// #region leaderboard
// The best three diggers: the ordered index walks the scores from the top, no sort and no list of all the players. Each
// zone gives its best three, and the best of those are the map's.
var best = new List<(int Dug, int Client)>();
foreach (var zone in map.Zones)
{
    int taken = 0;
    foreach (var digger in zone.ScoreIndex.Descending())
    {
        best.Add((digger.Score.BlocksDug, digger.Player.Client));
        if (++taken == 3) break;
    }
}
Console.WriteLine($"top diggers: {string.Join(' ', best.OrderDescending().Take(3).Select(p => $"player {p.Client} ({p.Dug})"))}");
// #endregion leaderboard

// #region save
// Stop the way a vanilla server does: save the world; the unloaded chunks are in the region files already. The prefabs
// and the region files are not in the save: every start builds the prefabs (a Prefab has no serialized form) and
// opens the files. A restart does both, then loads the save beside them. Each zone is saved, its ghosts with it, between
// two ticks: the saves are of one moment, and the restarted zones see over the border at once.
var startup = ComponentSet.Create().WithSingleton<Prefabs>().WithSingleton<Regions>();
using var restarted = new Map(zones, capacity, files: map.Files);
long saved = 0;
for (int z = 0; z < zones; z++)
{
    var save = new NinoArrayBufferWriter();                                // Save writes into it in place, no copy
    map.Zones[z].SaveWithout(save, in startup);
    // Everything counts as written: a block dug in the last tick still reaches the height map and the water beside it.
    restarted.Zones[z].LoadKeeping(save.WrittenSpan, in startup);
    saved += save.WrittenCount;
}
Console.WriteLine($"restarted from the save: {restarted.Count<Player>()} players, {restarted.Count<Chunk>()} chunks, " +
                  $"{Server.WaterIn(restarted)} water, {restarted.Count<Zombie>()} zombies; {map.Files.Sum(f => f.Count)} chunks in the region files");
Console.Error.WriteLine($"save: {saved / 1024} KiB");
// #endregion save

// Not part of the lesson: the check that a tick in steady state allocates nothing (Host/Steady.cs).
Steady.Check(map, capacity);

// A zone's world, the same on every start (and in Benchmark/): its options, its singletons, its prefabs and what it
// reserves, its systems, its players.
public static class Startup
{
    public static World Create(RegionFiles regions, in Capacity capacity, bool measure, Zone zone)
    {
        // #region options
        // A chunk's height map and a player's inventory are longer than a buffer's pool keeps by default: let each chunk
        // or player made reuse the lists of one that went. (The blocks and the water are a chunk's tiles, Tile<Block,
        // Chunk>: their pools are sized from the tile's shape when the program loads, the water's with the second list
        // its step writes.)
        DynamicBuffer<Surface>.MaxPooledLength = Terrain.Columns;
        DynamicBuffer<ItemStack>.MaxPooledLength = Rules.InventorySlots;

        // ParallelSystems: consecutive systems whose data do not conflict share a stage and run at once (the order
        // below puts such systems next to each other); the result is the one of running them one by one.
        var world = new World(new WorldOptions { MeasureSystems = measure, ParallelSystems = true });
        // #endregion options

        world.SetClock(Tick: 0, DayLength: Rules.DayLength);
        world.AddSingleton<EntityRandom>() = new EntityRandom(Rules.Seed);  // each Update() draws new numbers
        world.AddSingleton<Stats>();
        world.AddSingleton<Hunt>();
        world.SetZone(zone.From, zone.To);
        world.AddSingleton<Beyond>();
        world.AddSingleton<Exchanged>();
        world.SetRegions(regions);
        SetPrefabs(world);
        Reserve(world, capacity);
        AddSystems(world);
        return world;
    }

    public static void AddSystems(World world)
    {
        // #region systems
        // One tick, in this order: what the clients asked for, the world around them, movement, the rules of the game,
        // what is sent back. Systems that touch other data sit side by side, so they share a stage (--schedule shows
        // the stages): the walk and the zombies' targets beside the height map, the chase beside the water's step.
        // None of them reads what the water writes, so the order gives the same world as one system at a time.
        world.AddSystem<FakeClientsSystem>();
        world.AddSystem<ClockSystem>();
        world.AddSystem<ChunkReadSystem>();
        world.AddSystem<ChunkGenerateSystem>();
        world.AddSystem<HeightMapSystem>();
        world.AddSystem<NightSpawnSystem>();                 // before anything moves: Zones/
        world.AddSystem<PlayerMoveSystem>();
        world.AddSystem<ZombieTargetSystem>();
        world.AddSystem<WaterWakeSystem>();
        world.AddSystem<WaterFlowSystem>();                  // a stage of two
        world.AddSystem<ZombieChaseSystem>();
        world.AddSystem<WaterSettleSystem>();
        world.AddSystem<ZombieAttackSystem>();
        world.AddSystem<DigSystem>();                        // before anything moves, too
        world.AddSystem<PlayerRespawnSystem>();
        world.AddSystem<FloatSystem>();
        world.AddSystem<PhysicsSystem>();
        world.AddSystem<GridSystem>();
        world.AddSystem<FootprintSystem>();
        world.AddSystem<FootingSystem>();
        world.AddSystem<HuntSystem>();
        world.AddSystem<SeedSystem>();
        world.AddSystem<ScentStepSystem>();
        world.AddSystem<PickupSystem>();
        world.AddSystem<ItemExpirySystem>();
        world.AddSystem<FireSystem>();
        world.AddSystem<ZombieDeathSystem>();
        world.AddSystem<ChunkUnloadSystem>();
        world.AddSystem<ChunkSaveSystem>();
        world.AddSystem<AoiViewSystem>();
        world.AddSystem<AoiChunkSystem>();
        world.AddSystem<AoiSpawnSystem>();
        world.AddSystem<AoiDespawnSystem>();
        world.AddSystem<SendChunksSystem>();
        world.AddSystem<ChunkSentSystem>();
        world.AddSystem<SendEntitiesSystem>();
        world.AddSystem<SendPacketsSystem>();
        // #endregion systems
    }

    // #region players
    public static void AddPlayer(World zone, int client)
    {
        var at = Rules.SpawnPoint(client);
        zone.Instantiate(zone.Prefabs.Player, new Player(client), new Position(at), new InChunk(Terrain.ChunkOf(at)), Footprint.At(at));
    }
    // #endregion players

    // #region capacity
    // Pooling reuses what the world gave back; the first time the world reaches a size still allocates it. A server
    // sized for its players reserves that peak before the first tick instead: the tables and the entity storage of
    // every kind (and the indexes, which follow the storage), and the buffer lists of the chunks. Then a tick
    // allocates only for a peak no reserve sizes (a chunk holding more entities than any before it, a longer list of
    // packets), once: a tick the world has been through allocates nothing (Host/Steady.cs checks it).
    static void Reserve(World world, in Capacity capacity)
    {
        // Each Reserve sizes the entity storage for its own count; the world holds them all at once.
        world.EnsureEntityCapacity(capacity.Chunks + capacity.Players + capacity.Zombies + capacity.Items + capacity.Requests);
        ref readonly var prefabs = ref world.Prefabs;
        world.Reserve(prefabs.Chunk, capacity.Chunks);
        world.Reserve(prefabs.Player, capacity.Players);
        world.Reserve(prefabs.Zombie, capacity.Zombies);
        world.Reserve(prefabs.Item, capacity.Items);
        world.Reserve<LoadRequest>(capacity.Requests);
        world.ReserveBuffers(prefabs.Chunk, capacity.Chunks);          // the lists of the buffers a chunk gets
        world.ReserveBuffers(prefabs.Player, capacity.Players);
    }
    // #endregion capacity

    // #region prefabs
    // The recipes chunks, players, zombies and items are created from: every start builds them. A chunk has every
    // component and tag it will ever have, the tags absent, so all chunks share one table (Systems/Chunks.cs); a zombie
    // has Burning, absent, for the same reason. A zombie carries the Vision it hunts within; a player's view is
    // Rules.PlayerVision, the same for every player (Aoi.Range).
    public static void SetPrefabs(World world) =>
        world.SetPrefabs(
            Chunk: new Prefab()
                .SetChunk(default).SetBuffer<Block>().SetBuffer<Fluid>().SetBuffer<Surface>()
                .SetViewers(0, 0).Set(FluidCount.Dry).SetFluidStep(TileFaces.None).SetStepped(StepResult.None).SetFluidAhead(FluidCount.Dry)
                .Set(new Fresh(), new Flowing()).SetAbsent<Unloading>()
                .SetGround(default).SetBuffer<Footing>().SetBuffer<Scent>().SetBuffer<Seed>().SetBuffer<Trail>(),
            Player: new Prefab()
                .SetPlayer(0).SetInChunk(default).SetAbsent<Visible>().SetScore(0).SetFootprint(default, 0)
                .SetPosition(default).SetVelocity(default).SetOnGround(false).SetBlocked(false)
                .SetHealth(Rules.PlayerHealth).SetInput(default).SetDig(false).SetBuffer<ItemStack>(),
            Zombie: new Prefab()
                .Set(new Zombie()).SetVision(Rules.ZombieVision).SetInChunk(default).SetAbsent<Visible>().SetTarget(default)
                .SetPosition(default).SetVelocity(default).SetOnGround(false).SetBlocked(false)
                .SetHealth(Rules.ZombieHealth).SetCooldown(0).SetSunlit(false).SetInWater(false).SetAbsent<Burning>(),
            Item: new Prefab()
                .SetItem(default, 1).SetInChunk(default).SetAbsent<Visible>().SetPosition(default).SetVelocity(new System.Numerics.Vector3(0, 0.2f, 0))
                .SetOnGround(false).SetBlocked(false).SetDropped(0));
    // #endregion prefabs
}
