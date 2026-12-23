using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Nino.Core;
using NUnit.Framework;

namespace EasyEcs.UnitTest.Voxel;

using VoxelServer;   // inside the namespace: wins over the shared test fixtures (Position, Velocity, Health)

/// <summary>
/// The VoxelServer sample's map as two zones (samples/VoxelServer/Zones): the water and the scent are those of one world,
/// a body is in one zone at a time with all it has, a client keeps its view over the border, the ghosts are what their
/// owners are, and the threads' timing changes nothing.
/// </summary>
public class VoxelZonesTests
{
    private static readonly QueryFilter Own = QueryFilter.Create().Without<Ghost>();
    private static readonly QueryFilter Ghosts = QueryFilter.Create().With<Ghost>();

    [Test]
    public void TheWaterIsBlockForBlockThatOfOneWorld()
    {
        using var one = Trench(1, out int z);
        using var two = Trench(2, out _);
        Ticks(one, 150);                              // the chunks loaded (the far ones a tick later) and the lakes at rest
        Ticks(two, 150);
        long before = WaterEastOf(two, z);
        for (int tick = 0; tick < 200; tick++)
        {
            if (tick % 20 == 3)                       // the players dig a trench from the spring over the border, layer by layer
                foreach (var map in new[] { one, two })
                    foreach (var zone in map.Zones)
                        foreach (var player in zone.Query<Dig>()) player.Dig.Value = tick / 20 < 4;
            else
                foreach (var map in new[] { one, two })
                    foreach (var zone in map.Zones)
                        foreach (var player in zone.Query<Dig>()) player.Dig.Value = false;
            one.Tick();
            two.Tick();
            AssertSame<Block>(one, two, tick);
            AssertSame<Fluid>(one, two, tick);
        }
        Assert.That(WaterEastOf(two, z), Is.GreaterThan(before), "the trench took water over the border");
    }

    [Test]
    public void TheScentSettlesAsInOneWorldAndLeadsAZombieOverTheBorder()
    {
        using var one = Hunted(1, out _);
        using var two = Hunted(2, out var zombieAt);
        Ticks(one, 80);
        Ticks(two, 80);
        AssertSame<Scent>(one, two, 80);
        AssertSame<Trail>(one, two, 80);
        Assert.That(two.Zones[1].Any<Zombie>(), Is.True, "the zombie starts in the east");

        // It walks: the player stands in the west, the only way there is over the border.
        foreach (var zone in two.Zones) zone.System<ZombieChaseSystem>().Enabled = true;
        float closest = float.MaxValue;
        for (int i = 0; i < 400; i++)
        {
            two.Tick();
            AssertConsistent(two, i);
            if (!two.Zones[0].Any<Zombie>()) continue;
            var player = two.Zones[0].PlayerIndex.Get(0).Position.Value;
            foreach (var zombie in two.Zones[0].Read<Zombie, Position>())
                closest = MathF.Min(closest, Vector3.Distance(zombie.Position.Value, player));
        }
        Assert.That(closest, Is.LessThan(1.2f), $"the zombie from {zombieAt} reaches the player");
    }

    [Test]
    public void NothingIsLostOrInTwoZones()
    {
        using var map = new Map(2, Rules.CapacityFor(200));
        foreach (var zone in map.Zones)
        {
            zone.System<ChunkUnloadSystem>().Enabled = false;    // what is in the region files is not counted here
            zone.System<ItemExpirySystem>().Enabled = false;
        }
        map.AddPlayers(200);
        for (int tick = 1; tick <= 700; tick++)
        {
            map.Tick();
            AssertConsistent(map, tick);
            var stats = map.Stats;
            Assert.That(map.Count<Player>(), Is.EqualTo(200), $"players at tick {tick}");
            Assert.That(map.Count<Zombie>(), Is.EqualTo(stats.ZombiesSpawned - stats.ZombiesBurned), $"zombies at tick {tick}");
            long blocks = 0;                          // on the ground and in the inventories: every block dug, once
            foreach (var zone in map.Zones)
            {
                foreach (var item in zone.Read<Item>()) blocks += item.Item.Count;
                foreach (var player in zone.Read<DynamicBuffer<ItemStack>>())
                    foreach (var stack in player.Component1) blocks += stack.Count;
            }
            Assert.That(blocks, Is.EqualTo(stats.BlocksDug), $"blocks at tick {tick}");
            Assert.That(ChunksInView(map), Is.EqualTo(stats.ChunksSent - stats.ChunksForgotten), $"views at tick {tick}");
        }
        Assert.That(map.Stats.Crossed, Is.GreaterThan(200));
        Assert.That(map.Stats.ItemsPickedUp, Is.GreaterThan(100));
    }

    [Test]
    public void APlayerWalkingBackAndForthKeepsItsViewAndWhatItCarries()
    {
        using var map = Quiet(2);
        var at = new Vector3(Rules.BorderX * Terrain.Size - 2.5f, Terrain.SurfaceHeight(Rules.BorderX * Terrain.Size - 3, 8) + 1, 8.5f);
        var start = Add(map, 0, at);
        start.WriteItemStack().Add(new ItemStack(Block.Stone, 7));
        start.SetScore(42);
        Ticks(map, 10);
        Assert.That(ChunksInView(map), Is.EqualTo(25), "both zones serve the view of a client near the border");
        Assert.That(map.Zones.Select(zone => zone.Any<ViewCenter>()), Is.All.True);
        long sent = map.Stats.ChunksSent;

        int crossings = 0, side = 0;
        for (int tick = 0; tick < 400; tick++)
        {
            side = map.Zones[0].Any<Input>() ? 0 : 1;
            var player = map.Zones[side].PlayerIndex.Get(0);
            float x = player.Position.Value.X - Rules.BorderX * Terrain.Size;
            if (x > 3) player.Input.Walk = new Vector2(-1, 0);
            else if (x < -3 || player.Input.Walk == Vector2.Zero) player.Input.Walk = new Vector2(1, 0);
            map.Tick();
            AssertConsistent(map, tick);
            if (!map.Zones[side].Any<Input>()) crossings++;
            Assert.That(ChunksInView(map), Is.InRange(20, 25), $"the view at tick {tick}");
        }
        Assert.That(crossings, Is.GreaterThan(10));
        // A step into the next chunk brings one row of five into view, on either side of the border or over it.
        Assert.That(map.Stats.ChunksSent - sent, Is.LessThanOrEqualTo(5 * crossings));
        side = map.Zones[0].Any<Input>() ? 0 : 1;
        var arrived = map.Zones[side].PlayerIndex.Get(0);
        Assert.That(arrived.Score.BlocksDug, Is.EqualTo(42));
        Assert.That(arrived.ItemStack[0], Is.EqualTo(new ItemStack(Block.Stone, 7)));
    }

    [Test]
    public void AnItemInReachOverTheBorderIsPickedUp()
    {
        using var map = Quiet(2);
        int border = Rules.BorderX * Terrain.Size, y = Terrain.SurfaceHeight(border - 1, 8) + 1;
        Add(map, 0, new Vector3(border - 0.4f, y, 8.5f));
        var east = map.Zones[1];
        Ticks(map, 5);
        var item = new Vector3(border + 0.4f, Terrain.SurfaceHeight(border, 8) + 1, 8.5f);
        east.Instantiate(east.Prefabs.Item, new Position(item), new InChunk(Terrain.ChunkOf(item)), new Item(Block.Stone, 3), new Dropped(east.Clock.Tick));
        Ticks(map, Rules.PickupDelay + 5);
        Assert.That(map.Count<Item>(), Is.Zero);
        Assert.That(map.Zones[0].PlayerIndex.Get(0).ItemStack[0], Is.EqualTo(new ItemStack(Block.Stone, 3)));
    }

    [Test]
    public void ARestartGoesOnWithBothZones()
    {
        using var map = new Map(2, Rules.CapacityFor(50));
        map.AddPlayers(50);
        // The first night: zombies in both zones, chunks in the region files. A multiple of every [UpdateInterval]: a world
        // counts its updates from its start, so only then do the restarted systems run on the ticks the others run on.
        Ticks(map, 400);
        var startup = ComponentSet.Create().WithSingleton<Prefabs>().WithSingleton<Regions>();
        var files = map.Files.Select(_ => new RegionFiles(1024)).ToArray();
        using var restarted = new Map(2, Rules.CapacityFor(50), files: files);
        for (int z = 0; z < 2; z++)
        {
            map.Files[z].CopyTo(files[z]);
            var save = new NinoArrayBufferWriter();
            map.Zones[z].SaveWithout(save, in startup);
            restarted.Zones[z].LoadKeeping(save.WrittenSpan, in startup);
        }
        AssertConsistent(restarted, 400);
        Assert.That(map.Zones.Select(zone => zone.Any<Zombie>()), Is.All.True);
        for (int tick = 0; tick < 300; tick++)
        {
            map.Tick();
            restarted.Tick();
            AssertConsistent(restarted, tick);
            Assert.That(State(restarted), Is.EqualTo(State(map)), $"{tick} ticks after the restart");
        }
        foreach (var file in files) file.Dispose();
    }

    [Test]
    public void TheThreadsTimingChangesNothing()
    {
        var runs = new List<string>[2];
        for (int run = 0; run < 2; run++)
        {
            using var map = new Map(2, Rules.CapacityFor(100));
            if (run == 1) map.Zones[1].AddSystem<LateSystem>();  // the second run's east zone is late, now and then
            map.AddPlayers(100);
            runs[run] = [];
            for (int i = 0; i < 500; i++)
            {
                map.Tick();
                if (i % 50 == 0) runs[run].Add(State(map));
            }
            runs[run].Add(map.Stats.ToString());
        }
        Assert.That(runs[1], Is.EqualTo(runs[0]));
    }

    /// <summary>What must hold after every exchange: each entity with its owner, each ghost as its owner is.</summary>
    private static void AssertConsistent(Map map, int tick)
    {
        var clients = new HashSet<int>();
        for (int z = 0; z < 2; z++)
        {
            World zone = map.Zones[z], other = map.Zones[1 - z];
            foreach (var body in zone.Read<InChunk>(Own))
                if (!zone.Zone.Owns(body.InChunk.Pos)) Assert.Fail($"tick {tick}: a body of zone {z} stands in {body.InChunk.Pos}");
            foreach (var player in zone.Read<Player>(Own))
                if (!clients.Add(player.Player.Client)) Assert.Fail($"tick {tick}: client {player.Player.Client} is in two zones");
            foreach (var ghost in zone.Read<Player, Position>(Ghosts))
                if (other.PlayerIndex.Get(ghost.Player.Client).Position != ghost.Position) Assert.Fail($"tick {tick}: a ghost stands elsewhere");
            int beside = 0, ghosts = 0;
            foreach (var chunk in other.Read<Chunk>(Own))
                if (zone.Zone.Within(chunk.Chunk.Pos, 1)) beside++;
            foreach (var ghost in zone.Read<Chunk>(Ghosts))
            {
                ghosts++;
                var owner = other.ChunkIndex.Get(ghost.Chunk.Pos);
                if (!Bytes<Block>(ghost.Entity).SequenceEqual(Bytes<Block>(owner))
                    || !Bytes<Fluid>(ghost.Entity).SequenceEqual(Bytes<Fluid>(owner))
                    || !Bytes<Scent>(ghost.Entity).SequenceEqual(Bytes<Scent>(owner)) || ghost.Entity.FluidCount != owner.FluidCount)
                    Assert.Fail($"tick {tick}: the ghost of {ghost.Chunk.Pos} is not what its chunk is");
            }
            Assert.That(ghosts, Is.EqualTo(beside), $"tick {tick}: the ghost chunks of zone {z}");
        }
    }

    // The cells of every chunk of the map, of both maps: the same.
    private static void AssertSame<T>(Map one, Map two, int tick) where T : unmanaged
    {
        int chunks = 0;
        foreach (var zone in two.Zones)
            foreach (var chunk in zone.Read<Chunk>(Own))
            {
                chunks++;
                var expected = one.Zones[0].ChunkIndex.Get(chunk.Chunk.Pos);
                if (!Bytes<T>(chunk.Entity).SequenceEqual(Bytes<T>(expected)))
                    Assert.Fail($"tick {tick}: the {typeof(T).Name} of {chunk.Chunk.Pos} differs");
            }
        Assert.That(chunks, Is.EqualTo(one.Count<Chunk>()));
    }

    private static ReadOnlySpan<byte> Bytes<T>(Entity chunk) where T : unmanaged =>
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(chunk.Read<DynamicBuffer<T>>().AsReadOnlySpan());

    private static long ChunksInView(Map map)
    {
        long count = 0;
        foreach (var zone in map.Zones)
            foreach (var chunk in zone.Read<Viewers>()) count += chunk.Viewers.Count;
        return count;
    }

    // Where everything is and how much water and scent there is, the zones apart.
    private static string State(Map map)
    {
        var text = new List<string>();
        foreach (var zone in map.Zones)
        {
            long bodies = 0;                          // a sum: a load may order a table's rows otherwise
            foreach (var body in zone.Read<Position>(Own)) bodies += body.Position.GetHashCode();
            long water = 0, scent = 0;
            foreach (var chunk in zone.Read<Chunk>(Own))
            {
                foreach (byte level in Bytes<Fluid>(chunk.Entity)) water += level;
                foreach (byte strength in Bytes<Scent>(chunk.Entity)) scent += strength;
            }
            text.Add($"{zone.Count<Chunk>()} chunks, {zone.Count<Zombie>()} zombies, {zone.Count<Item>()} items, water {water}, scent {scent}, bodies {bodies}");
        }
        return string.Join("; ", text);
    }

    private static void Ticks(Map map, int count)
    {
        for (int i = 0; i < count; i++) map.Tick();
    }

    // A map where nothing happens by itself: no bots, no spawns, no sun, no hits, no current.
    private static Map Quiet(int zones)
    {
        var map = new Map(zones, Rules.CapacityFor(50));
        foreach (var zone in map.Zones)
        {
            zone.System<FakeClientsSystem>().Enabled = false;
            zone.System<NightSpawnSystem>().Enabled = false;
            zone.System<FireSystem>().Enabled = false;
            zone.System<ZombieAttackSystem>().Enabled = false;
            zone.System<FloatSystem>().Enabled = false;
        }
        return map;
    }

    private static Entity Add(Map map, int client, Vector3 at)
    {
        var zone = map.ZoneAt(at);
        return zone.Instantiate(zone.Prefabs.Player, new Player(client), new Position(at), new InChunk(Terrain.ChunkOf(at)), Footprint.At(at));
    }

    // Players in a row, a block apart, from a spring of the last chunk west of the border to eight blocks east of it.
    private static Map Trench(int zones, out int z)
    {
        var map = Quiet(zones);
        int spring = 0;
        while (!Rules.HasSpring(new ChunkPos(Rules.BorderX - 1, spring))) spring++;
        z = spring * Terrain.Size + Terrain.Size / 2;
        int x = (Rules.BorderX - 1) * Terrain.Size + Terrain.Size / 2 + 1;
        for (int i = 0; i < 16; i++) Add(map, i, new Vector3(x + i + 0.5f, Terrain.SurfaceHeight(x + i, z) + 1, z + 0.5f));
        return map;
    }

    private static long WaterEastOf(Map map, int z)
    {
        long water = 0;
        foreach (var chunk in map.Zones[1].Read<Chunk, FluidCount>(Own))
            if (chunk.Chunk.Pos == Terrain.ChunkOf(Rules.BorderX * Terrain.Size, z)) water += chunk.FluidCount.Blocks;
        return water;
    }

    // One player standing west of the border and one zombie, which does not walk yet, east of it.
    private static Map Hunted(int zones, out Vector3 zombieAt)
    {
        var map = Quiet(zones);
        foreach (var zone in map.Zones) zone.System<ZombieChaseSystem>().Enabled = false;
        int row = 0;                                 // no water in the way
        while (Rules.HasSpring(new ChunkPos(Rules.BorderX - 1, row)) || Rules.HasSpring(new ChunkPos(Rules.BorderX, row))) row++;
        int border = Rules.BorderX * Terrain.Size, z = row * Terrain.Size + 8;
        Add(map, 0, new Vector3(border - 5.5f, Terrain.SurfaceHeight(border - 6, z) + 1, z + 0.5f));
        Ticks(map, 5);                               // the chunks load
        zombieAt = new Vector3(border + 6.5f, Terrain.SurfaceHeight(border + 6, z) + 1, z + 0.5f);
        var east = map.ZoneAt(zombieAt);
        east.Instantiate(east.Prefabs.Zombie, new Position(zombieAt), new InChunk(Terrain.ChunkOf(zombieAt)));
        return map;
    }
}

/// <summary>Holds the zone it runs in back for up to a millisecond, at random.</summary>
[EcsSystem]
public ref struct LateSystem
{
    private static void OnUpdate()
    {
        if (Random.Shared.Next(4) == 0) Thread.SpinWait(Random.Shared.Next(100_000));
    }
}
