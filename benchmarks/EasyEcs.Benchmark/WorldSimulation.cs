using System.Runtime.CompilerServices;

namespace EasyEcs.Benchmark.Scenario;

// A realistic MMO/battle-server world: players and NPCs move, fight, gain and lose status effects,
// projectiles spawn and expire every tick, entities die and respawn. Systems are written as users should write them:
// one responsibility each, stateless (world state lives in the WorldStats singleton), coupled only via data.

public struct Position : IComponent { public float X, Y; }
public struct Velocity : IComponent { public float X, Y; }
public struct Health : IComponent { public int Value, Max; }
public struct AoiCell : IComponent { public int Cell; }
public struct Attack : IComponent { public int Damage, Cooldown, Interval; }
public struct Lifetime : IComponent { public int Ticks; }
public struct Burning : IComponent { public int Ticks, DamagePerTick; }
public struct Player : IComponent { public long AccountId; }
public struct Npc : IComponent { public int TemplateId; }
public struct Projectile : IComponent { public int OwnerId; }
public struct Stunned : IComponent { public int Ticks; }
public struct Dead : IComponent;

// Totals since the start. [Accumulate, Sum]: a pass that counts into it (a ref Reduce<WorldStats>) adds its result to the
// total when it ends, so its count stays in registers and the pass can be a vector loop.
[Accumulate, Sum]
public partial struct WorldStats : ISingletonComponent
{
    public long Tick;
    public int CellChanges, Hits, Deaths, NpcKills, Spawns;
}

/// <summary>Deterministic per-entity pseudo random (no shared Random, no allocation).</summary>
public static class Rng
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(long tick, int id)
    {
        ulong x = (ulong)tick * 0x9E3779B97F4A7C15UL ^ (uint)id * 0xBF58476D1CE4E5B9UL;
        x ^= x >> 31;
        x *= 0x94D049BB133111EBUL;
        return (uint)(x ^ (x >> 29));
    }

    /// <summary>True with probability permille / 1000.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Chance(long tick, int id, int salt, uint permille) => Hash(tick + salt * 7919L, id) % 1000 < permille;
}

/// <summary>Integrates movement, bounces at the borders, skips stunned and dead entities.</summary>
[EcsSystem]
public ref struct MovementSystem
{
    [ForEach, Without<Stunned>, Without<Dead>]
    private static void Move(ref Position p, ref Velocity v)
    {
        p.X += v.X;
        p.Y += v.Y;
        if (p.X < 0 || p.X > 4096) v.X = -v.X;
        if (p.Y < 0 || p.Y > 4096) v.Y = -v.Y;
    }
}

/// <summary>
/// Area-of-interest grid: recompute the cell, count cell changes (would trigger enter/leave sync). The count is a
/// reduction, so the method runs as a vector loop with a count per lane.
/// </summary>
[EcsSystem]
public ref struct AoiSystem
{
    [ForEach, Without<Dead>]
    private static void UpdateCell(in Position p, ref AoiCell aoi, ref Reduce<WorldStats> stats)
    {
        int cell = (int)(p.Y * (1f / 64f)) * 64 + (int)(p.X * (1f / 64f));
        if (cell == aoi.Cell) return;
        aoi.Cell = cell;
        stats.Value.CellChanges++;
    }
}

/// <summary>A unit that traded a hit this tick: a record of <see cref="CombatSystem.Fight"/>, not a component.</summary>
public readonly record struct Hit(EntityId Unit);

/// <summary>
/// NPC/player attacks on cooldown; some hits set the unit on fire or stun it (structural changes). Every row's cooldown
/// and damage run as a vector loop that emits the units hit; the rolls, which few rows need, run once per hit.
/// </summary>
[EcsSystem]
public ref struct CombatSystem
{
    [ForEach, Without<Dead>, Without<Stunned>]
    private static void Fight(Entity entity, ref Attack attack, ref Health health, ref Reduce<WorldStats> stats, Emit<Hit> hits)
    {
        if (--attack.Cooldown > 0) return;
        attack.Cooldown = attack.Interval;
        health.Value -= attack.Damage;
        stats.Value.Hits++;
        hits.Add(new Hit(entity.Id));
    }

    [Drain]
    private static void Afflict(in Hit hit, in WorldStats stats, World world)
    {
        bool burns = Rng.Chance(stats.Tick, hit.Unit.Index, 1, 50), stuns = Rng.Chance(stats.Tick, hit.Unit.Index, 2, 20);
        if (!burns && !stuns || !world.TryGetEntity(hit.Unit, out var unit)) return;
        if (burns && !unit.HasBurning) unit.Set(new Burning { Ticks = 10, DamagePerTick = 3 });
        else if (stuns) unit.Set(new Stunned { Ticks = 5 });
    }
}

/// <summary>Status effects tick and expire (component removal = archetype transition every few ticks per entity).</summary>
[EcsSystem]
public ref struct StatusSystem
{
    [ForEach]
    private static void Burn(Entity entity, ref Burning burning, ref Health health)
    {
        health.Value -= burning.DamagePerTick;
        if (--burning.Ticks <= 0)
            entity.RemoveBurning();
    }

    [ForEach]
    private static void Recover(Entity entity, ref Stunned stunned)
    {
        if (--stunned.Ticks <= 0)
            entity.RemoveStunned();
    }
}

/// <summary>
/// Turns depleted health into death: marks the entity (respawn reacts later) and counts it. A method per kind, over
/// tables of its own, so the NPC kills need no test of the row.
/// </summary>
[EcsSystem]
public ref struct DeathSystem
{
    [ForEach, With<Npc>, Without<Dead>]
    private static void KillNpc(Entity npc, in Health health, ref Reduce<WorldStats> stats)
    {
        if (health.Value > 0) return;
        npc.SetDead();
        stats.Value.Deaths++;
        stats.Value.NpcKills++;
    }

    [ForEach, Without<Npc>, Without<Dead>]
    private static void KillPlayer(Entity player, in Health health, ref Reduce<WorldStats> stats)
    {
        if (health.Value > 0) return;
        player.SetDead();
        stats.Value.Deaths++;
    }
}

/// <summary>Projectiles expire (entity churn every tick).</summary>
[EcsSystem]
public ref struct LifetimeSystem
{
    [ForEach]
    private static void Expire(Entity entity, ref Lifetime lifetime)
    {
        if (--lifetime.Ticks <= 0)
            entity.Destroy();
    }
}

/// <summary>Dead NPCs are replaced by fresh ones; dead players respawn in place.</summary>
[EcsSystem]
public ref struct RespawnSystem
{
    [ForEach, With<Dead>, With<Npc>]
    private static void Despawn(Entity entity, World world)
    {
        entity.Destroy();
        Simulation.SpawnNpc(world, entity.Id.Index * 31 + 7);
    }

    [ForEach, With<Dead>, With<Player>]
    private static void Respawn(Entity entity, ref Health health)
    {
        health.Value = health.Max;
        entity.RemoveDead();
    }
}

/// <summary>About 5% of living players fire a projectile each tick.</summary>
[EcsSystem]
public ref struct ShootingSystem
{
    [ForEach, With<Player>, Without<Dead>]
    private static void Shoot(Entity shooter, in Position p, in Velocity v, ref WorldStats stats, World world)
    {
        if (!Rng.Chance(stats.Tick, shooter.Id.Index, 3, 50)) return;
        stats.Spawns++;
        // The ports of EasyEcs.Comparison store each library's int id here and nothing reads it back: an EntityId would
        // make this one component twice as wide as theirs (EECS130 says to store the EntityId where the id is used).
#pragma warning disable EECS130
        world.CreateEntity(p, new Velocity { X = v.X * 4, Y = v.Y * 4 }, new Lifetime { Ticks = 20 },
            new Projectile { OwnerId = shooter.Id.Index });
#pragma warning restore EECS130
    }
}

/// <summary>Ticks the world clock (last).</summary>
[EcsSystem]
public ref struct ClockSystem
{
    static void OnUpdate(World world) => world.WorldStats.Tick++;
}

public static class Simulation
{
    /// <summary>
    /// Run warm-up ticks and verify the simulation is actually busy (fights, deaths, spawns, AOI churn), so a
    /// benchmark can never silently measure an idle world.
    /// </summary>
    public static void WarmUp(World world, int ticks = 200)
    {
        ref var stats = ref world.WorldStats;
        for (int i = 0; i < ticks; i++) world.Update();
        if (stats.Hits == 0 || stats.Deaths == 0 || stats.Spawns == 0 || stats.CellChanges == 0)
            throw new System.InvalidOperationException(
                $"Simulation is idle: hits={stats.Hits} deaths={stats.Deaths} spawns={stats.Spawns} cells={stats.CellChanges}");
    }

    /// <summary>Build a world with <paramref name="entities"/> actors: 30% players, 70% NPCs.</summary>
    public static World Create(int entities)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = entities * 2 });
        world.AddSingleton<WorldStats>();
        world.AddSystem<MovementSystem>();
        world.AddSystem<AoiSystem>();
        world.AddSystem<CombatSystem>();
        world.AddSystem<StatusSystem>();
        world.AddSystem<DeathSystem>();
        world.AddSystem<LifetimeSystem>();
        world.AddSystem<RespawnSystem>();
        world.AddSystem<ShootingSystem>();
        world.AddSystem<ClockSystem>();

        for (int i = 0; i < entities; i++)
        {
            if (i % 10 < 3) SpawnPlayer(world, i);
            else SpawnNpc(world, i);
        }

        return world;
    }

    private static void SpawnPlayer(World world, int seed)
    {
        var (p, v, h, a) = Roll(seed);
        h.Max = h.Value = 500;
        world.CreateEntity(p, v, h, a, new AoiCell { Cell = -1 }, new Player { AccountId = seed });
    }

    public static void SpawnNpc(World world, int seed)
    {
        var (p, v, h, a) = Roll(seed);
        world.CreateEntity(p, v, h, a, new AoiCell { Cell = -1 }, new Npc { TemplateId = seed % 50 });
    }

    private static (Position, Velocity, Health, Attack) Roll(int seed)
    {
        uint r = Rng.Hash(seed, seed);
        int hp = 100 + (int)(r % 100);
        return (new Position { X = r % 4096, Y = (r >> 12) % 4096 },
            new Velocity { X = (int)(r % 7) - 3, Y = (int)((r >> 8) % 7) - 3 },
            new Health { Value = hp, Max = hp },
            new Attack { Interval = 5 + (int)(r % 10), Cooldown = (int)(r % 10), Damage = 5 + (int)(r % 5) });
    }
}
