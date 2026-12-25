using Arch.Core;
using Rng = EasyEcs.Benchmark.Scenario.Rng;

namespace EcsComparison.ArchPort;

// Arch: Move runs over the query's chunk spans (GetChunkIterator), faster here than InlineQuery (Arch's inlined,
// delegate-free query path); UpdateCell stays on InlineQuery, where the two came out level. The systems that add,
// remove, create or destroy run by InlineStructuralEntityQuery, Arch's structural query (3.2): changes apply at once,
// as in EasyEcs, and an entity moved during the pass is not visited again. Arch's docs give it or a CommandBuffer for
// this; the structural query was the faster of the two on this tick.

public struct Position { public float X, Y; }
public struct Velocity { public float X, Y; }
public struct Health { public int Value, Max; }
public struct AoiCell { public int Cell; }
public struct Attack { public int Damage, Cooldown, Interval; }
public struct Lifetime { public int Ticks; }
public struct Burning { public int Ticks, DamagePerTick; }
public struct Player { public long AccountId; }
public struct Npc { public int TemplateId; }
public struct Projectile { public int OwnerId; }
public struct Stunned { public int Ticks; }
public struct Dead;

public sealed class ArchSimulation : ISimulation
{
    private static readonly QueryDescription Moving = new QueryDescription().WithAll<Position, Velocity>().WithNone<Stunned, Dead>();
    private static readonly QueryDescription Cells = new QueryDescription().WithAll<Position, AoiCell>().WithNone<Dead>();
    private static readonly QueryDescription Fighters = new QueryDescription().WithAll<Attack, Health>().WithNone<Dead, Stunned>();
    private static readonly QueryDescription Burns = new QueryDescription().WithAll<Burning, Health>();
    private static readonly QueryDescription Stuns = new QueryDescription().WithAll<Stunned>();
    private static readonly QueryDescription Alive = new QueryDescription().WithAll<Health>().WithNone<Dead>();
    private static readonly QueryDescription Expiring = new QueryDescription().WithAll<Lifetime>();
    private static readonly QueryDescription DeadNpcs = new QueryDescription().WithAll<Dead, Npc>();
    private static readonly QueryDescription DeadPlayers = new QueryDescription().WithAll<Dead, Player, Health>();
    private static readonly QueryDescription Shooters = new QueryDescription().WithAll<Player, Position, Velocity>().WithNone<Dead>();

    private readonly World _world = World.Create();
    private readonly Counters _c = new();

    public ArchSimulation(int entities)
    {
        for (int i = 0; i < entities; i++)
        {
            var r = Rules.Roll(i);
            if (Rules.IsPlayer(i))
                _world.Create(new Position { X = r.X, Y = r.Y }, new Velocity { X = r.VX, Y = r.VY },
                    new Health { Value = Rules.PlayerHealth, Max = Rules.PlayerHealth },
                    new Attack { Damage = r.Damage, Cooldown = r.Cooldown, Interval = r.Interval },
                    new AoiCell { Cell = -1 }, new Player { AccountId = i });
            else
                _world.Create(new Position { X = r.X, Y = r.Y }, new Velocity { X = r.VX, Y = r.VY },
                    new Health { Value = r.Health, Max = r.Health },
                    new Attack { Damage = r.Damage, Cooldown = r.Cooldown, Interval = r.Interval },
                    new AoiCell { Cell = -1 }, new Npc { TemplateId = i % Rules.NpcTemplates });
        }
    }

    public string Library => "Arch";

    public void Tick()
    {
        Move();

        var aoi = new UpdateCell { C = _c };
        _world.InlineQuery<UpdateCell, Position, AoiCell>(in Cells, ref aoi);

        var fight = new Fight { C = _c, W = _world };
        _world.InlineStructuralEntityQuery<Fight, Attack, Health>(in Fighters, ref fight);

        var burn = new Burn { W = _world };
        _world.InlineStructuralEntityQuery<Burn, Burning, Health>(in Burns, ref burn);
        var recover = new Recover { W = _world };
        _world.InlineStructuralEntityQuery<Recover, Stunned>(in Stuns, ref recover);

        var death = new CheckDeath { C = _c, W = _world };
        _world.InlineStructuralEntityQuery<CheckDeath, Health>(in Alive, ref death);

        var expire = new Expire { W = _world };
        _world.InlineStructuralEntityQuery<Expire, Lifetime>(in Expiring, ref expire);

        var despawn = new Despawn { W = _world };
        _world.InlineStructuralEntityQuery<Despawn, Npc>(in DeadNpcs, ref despawn);
        var respawn = new Respawn { W = _world };
        _world.InlineStructuralEntityQuery<Respawn, Health>(in DeadPlayers, ref respawn);

        var shoot = new Shoot { C = _c, W = _world };
        _world.InlineStructuralEntityQuery<Shoot, Position, Velocity>(in Shooters, ref shoot);

        _c.Tick++;
    }

    private void Move()
    {
        foreach (ref var chunk in _world.Query(in Moving).GetChunkIterator())
        {
            var ps = chunk.GetSpan<Position>()[..chunk.Count];
            var vs = chunk.GetSpan<Velocity>()[..chunk.Count];
            for (int i = 0; i < ps.Length; i++)
            {
                ref var p = ref ps[i];
                ref var v = ref vs[i];
                p.X += v.X;
                p.Y += v.Y;
                if (p.X < 0 || p.X > Rules.MapSize) v.X = -v.X;
                if (p.Y < 0 || p.Y > Rules.MapSize) v.Y = -v.Y;
            }
        }
    }

    public Counters Snapshot()
    {
        _c.Entities = _world.Size;
        return _c;
    }

    public void Dispose()
    {
        World.Destroy(_world);
    }

    private struct UpdateCell : IForEach<Position, AoiCell>
    {
        public Counters C;

        public void Update(ref Position p, ref AoiCell aoi)
        {
            int cell = Rules.Cell(p.X, p.Y);
            if (cell == aoi.Cell) return;
            aoi.Cell = cell;
            C.CellChanges++;
        }
    }

    private struct Fight : IForEachWithEntity<Attack, Health>
    {
        public Counters C;
        public World W;

        public void Update(Entity e, ref Attack attack, ref Health health)
        {
            if (--attack.Cooldown > 0) return;
            attack.Cooldown = attack.Interval;
            C.Hits++;
            health.Value -= attack.Damage;

            if (Rng.Chance(C.Tick, e.Id, Rules.BurnSalt, Rules.BurnPermille) && !W.Has<Burning>(e))
                W.Add(e, new Burning { Ticks = Rules.BurnTicks, DamagePerTick = Rules.BurnDamage });
            else if (Rng.Chance(C.Tick, e.Id, Rules.StunSalt, Rules.StunPermille) && !W.Has<Stunned>(e))
                W.Add(e, new Stunned { Ticks = Rules.StunTicks });
        }
    }

    private struct Burn : IForEachWithEntity<Burning, Health>
    {
        public World W;

        public void Update(Entity e, ref Burning burning, ref Health health)
        {
            health.Value -= burning.DamagePerTick;
            if (--burning.Ticks <= 0) W.Remove<Burning>(e);
        }
    }

    private struct Recover : IForEachWithEntity<Stunned>
    {
        public World W;

        public void Update(Entity e, ref Stunned stunned)
        {
            if (--stunned.Ticks <= 0) W.Remove<Stunned>(e);
        }
    }

    private struct CheckDeath : IForEachWithEntity<Health>
    {
        public Counters C;
        public World W;

        public void Update(Entity e, ref Health health)
        {
            if (health.Value > 0) return;
            C.Deaths++;
            if (W.Has<Npc>(e)) C.NpcKills++;
            W.Add(e, new Dead()); // last: the refs are not valid after the move
        }
    }

    private struct Expire : IForEachWithEntity<Lifetime>
    {
        public World W;

        public void Update(Entity e, ref Lifetime lifetime)
        {
            if (--lifetime.Ticks <= 0) W.Destroy(e);
        }
    }

    private struct Despawn : IForEachWithEntity<Npc>
    {
        public World W;

        public void Update(Entity e, ref Npc _)
        {
            int seed = Rules.RespawnSeed(e.Id);
            var r = Rules.Roll(seed);
            W.Destroy(e);
            W.Create(new Position { X = r.X, Y = r.Y }, new Velocity { X = r.VX, Y = r.VY },
                new Health { Value = r.Health, Max = r.Health },
                new Attack { Damage = r.Damage, Cooldown = r.Cooldown, Interval = r.Interval },
                new AoiCell { Cell = -1 }, new Npc { TemplateId = seed % Rules.NpcTemplates });
        }
    }

    private struct Respawn : IForEachWithEntity<Health>
    {
        public World W;

        public void Update(Entity e, ref Health health)
        {
            health.Value = health.Max;
            W.Remove<Dead>(e);
        }
    }

    private struct Shoot : IForEachWithEntity<Position, Velocity>
    {
        public Counters C;
        public World W;

        public void Update(Entity e, ref Position p, ref Velocity v)
        {
            if (!Rng.Chance(C.Tick, e.Id, Rules.ShootSalt, Rules.ShootPermille)) return;
            C.Spawns++;
            W.Create(p, new Velocity { X = v.X * Rules.ProjectileSpeed, Y = v.Y * Rules.ProjectileSpeed },
                new Lifetime { Ticks = Rules.ProjectileTicks }, new Projectile { OwnerId = e.Id });
        }
    }
}
