using System;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using EasyEcs.Benchmark.Scenario;
using A = Arch.Core;
using AP = EcsComparison.ArchPort;
using D = DefaultEcs;
using DP = EcsComparison.DefaultEcsPort;

namespace EcsComparison.Operations;

// The same operations in Arch (chunk loops; structural queries for changes made while iterating; per-entity Create
// where the handles are needed, its bulk Create returns none) and DefaultEcs (entity sets and the component pools).
// Neither has singleton components in a query, so that case sums into a field as Friflo's loop does. DefaultEcs has no
// contiguous spans over the rows of a query (no SIMD case) and no batch form apart from its entity span (no batched
// entity case).
public partial class OperationBenchmark
{
    private static readonly A.QueryDescription ArchFighters = new A.QueryDescription().WithAll<AP.Attack>().WithNone<AP.Stunned>();
    private static readonly A.QueryDescription ArchStunned = new A.QueryDescription().WithAll<AP.Stunned>();

    private A.World _arch;
    private A.Query _aHealth, _aMoving, _aRead3, _aPlayers, _aAlive, _aCells, _aFighters, _aStunned;
    private A.Entity[] _aSpawned;

    private D.World _default;
    private D.EntitySet _dHealth, _dMoving, _dRead3, _dPlayers, _dAlive, _dCells, _dFighters, _dStunned;
    private D.Entity[] _dSpawned;

    [GlobalSetup(Targets = [nameof(Arch_Iterate1), nameof(Arch_Iterate2), nameof(Arch_Iterate2Simd), nameof(Arch_Iterate3),
        nameof(Arch_With), nameof(Arch_Entity), nameof(Arch_EntityBatch), nameof(Arch_Singleton), nameof(Arch_Toggle),
        nameof(Arch_CreateDestroy), nameof(Arch_Instantiate)])]
    public void SetupArch()
    {
        _arch = A.World.Create();
        for (int i = 0; i < Entities; i++)
        {
            var r = Rules.Roll(i);
            var p = new AP.Position { X = r.X, Y = r.Y };
            var v = new AP.Velocity { X = r.VX, Y = r.VY };
            var h = new AP.Health { Value = r.Health, Max = r.Health };
            var a = new AP.Attack { Damage = r.Damage, Cooldown = r.Cooldown, Interval = r.Interval };
            var e = Rules.IsPlayer(i)
                ? _arch.Create(p, v, h, a, new AP.AoiCell { Cell = -1 }, new AP.Player { AccountId = i })
                : _arch.Create(p, v, h, a, new AP.AoiCell { Cell = -1 }, new AP.Npc { TemplateId = i % 50 });
            if (i % 10 == 9) _arch.Add(e, new AP.Burning { Ticks = 1000, DamagePerTick = 0 });
            if (i % 3 == 0) _arch.Create(p, v, new AP.Lifetime { Ticks = 1000 }, new AP.Projectile { OwnerId = i });
        }

        _aHealth = _arch.Query(new A.QueryDescription().WithAll<AP.Health>());
        _aMoving = _arch.Query(new A.QueryDescription().WithAll<AP.Position, AP.Velocity>().WithNone<AP.Stunned, AP.Dead>());
        _aRead3 = _arch.Query(new A.QueryDescription().WithAll<AP.Position, AP.Velocity, AP.Health>());
        _aPlayers = _arch.Query(new A.QueryDescription().WithAll<AP.Health, AP.Player>().WithNone<AP.Dead>());
        _aAlive = _arch.Query(new A.QueryDescription().WithAll<AP.Health>().WithNone<AP.Dead>());
        _aCells = _arch.Query(new A.QueryDescription().WithAll<AP.Position, AP.AoiCell>().WithNone<AP.Dead>());
        _aFighters = _arch.Query(in ArchFighters);
        _aStunned = _arch.Query(in ArchStunned);
        _aSpawned = new A.Entity[Spawn];
        Arch_Toggle();
        Arch_CreateDestroy();
        Arch_Instantiate();
    }

    [GlobalSetup(Targets = [nameof(DefaultEcs_Iterate1), nameof(DefaultEcs_Iterate2), nameof(DefaultEcs_Iterate3),
        nameof(DefaultEcs_With), nameof(DefaultEcs_Entity), nameof(DefaultEcs_Singleton), nameof(DefaultEcs_Toggle),
        nameof(DefaultEcs_CreateDestroy), nameof(DefaultEcs_Instantiate)])]
    public void SetupDefaultEcs()
    {
        _default = new D.World(Entities * 2);
        for (int i = 0; i < Entities; i++)
        {
            var r = Rules.Roll(i);
            var p = new DP.Position { X = r.X, Y = r.Y };
            var v = new DP.Velocity { X = r.VX, Y = r.VY };
            var e = _default.CreateEntity();
            e.Set(p);
            e.Set(v);
            e.Set(new DP.Health { Value = r.Health, Max = r.Health });
            e.Set(new DP.Attack { Damage = r.Damage, Cooldown = r.Cooldown, Interval = r.Interval });
            e.Set(new DP.AoiCell { Cell = -1 });
            if (Rules.IsPlayer(i)) e.Set(new DP.Player { AccountId = i });
            else e.Set(new DP.Npc { TemplateId = i % 50 });
            if (i % 10 == 9) e.Set(new DP.Burning { Ticks = 1000, DamagePerTick = 0 });
            if (i % 3 != 0) continue;
            var shot = _default.CreateEntity();
            shot.Set(p);
            shot.Set(v);
            shot.Set(new DP.Lifetime { Ticks = 1000 });
            shot.Set(new DP.Projectile { OwnerId = i });
        }

        _dHealth = _default.GetEntities().With<DP.Health>().AsSet();
        _dMoving = _default.GetEntities().With<DP.Position>().With<DP.Velocity>().Without<DP.Stunned>().Without<DP.Dead>().AsSet();
        _dRead3 = _default.GetEntities().With<DP.Position>().With<DP.Velocity>().With<DP.Health>().AsSet();
        _dPlayers = _default.GetEntities().With<DP.Health>().With<DP.Player>().Without<DP.Dead>().AsSet();
        _dAlive = _default.GetEntities().With<DP.Health>().Without<DP.Dead>().AsSet();
        _dCells = _default.GetEntities().With<DP.Position>().With<DP.AoiCell>().Without<DP.Dead>().AsSet();
        _dFighters = _default.GetEntities().With<DP.Attack>().AsSet(); // not filtered by the stun it adds while iterating
        _dStunned = _default.GetEntities().With<DP.Stunned>().AsSet();
        _dSpawned = new D.Entity[Spawn];
        DefaultEcs_Toggle();
        DefaultEcs_CreateDestroy();
        DefaultEcs_Instantiate();
    }

    // ---- Arch ----

    // Chunk spans (GetSpan, Entities), sliced to the chunk's count: faster here than GetFirst with Unsafe.Add over the
    // chunk's index enumerator, and than InlineQuery.
    [Benchmark]
    public void Arch_Iterate1()
    {
        foreach (ref var chunk in _aHealth.GetChunkIterator())
        {
            var h = chunk.GetSpan<AP.Health>()[..chunk.Count];
            for (int i = 0; i < h.Length; i++) h[i].Max ^= 1;
        }
    }

    [Benchmark]
    public void Arch_Iterate2()
    {
        foreach (ref var chunk in _aMoving.GetChunkIterator())
        {
            var ps = chunk.GetSpan<AP.Position>()[..chunk.Count];
            var vs = chunk.GetSpan<AP.Velocity>()[..chunk.Count];
            for (int i = 0; i < ps.Length; i++)
            {
                ref var p = ref ps[i];
                ref var v = ref vs[i];
                p.X += v.X;
                p.Y += v.Y;
                if (p.X < 0 || p.X > 4096) v.X = -v.X;
                if (p.Y < 0 || p.Y > 4096) v.Y = -v.Y;
            }
        }
    }

    [Benchmark]
    public void Arch_Iterate2Simd()
    {
        foreach (ref var chunk in _aMoving.GetChunkIterator())
            SimdMove.Run(MemoryMarshal.Cast<AP.Position, float>(chunk.GetSpan<AP.Position>()[..chunk.Count]),
                MemoryMarshal.Cast<AP.Velocity, float>(chunk.GetSpan<AP.Velocity>()[..chunk.Count]));
    }

    [Benchmark]
    public void Arch_Iterate3()
    {
        foreach (ref var chunk in _aRead3.GetChunkIterator())
        {
            var ps = chunk.GetSpan<AP.Position>()[..chunk.Count];
            var vs = chunk.GetSpan<AP.Velocity>()[..chunk.Count];
            var hs = chunk.GetSpan<AP.Health>()[..chunk.Count];
            for (int i = 0; i < ps.Length; i++) ps[i].X = vs[i].X + hs[i].Max;
        }
    }

    [Benchmark]
    public void Arch_With()
    {
        foreach (ref var chunk in _aPlayers.GetChunkIterator())
        {
            var h = chunk.GetSpan<AP.Health>()[..chunk.Count];
            for (int i = 0; i < h.Length; i++) h[i].Max ^= 1;
        }
    }

    [Benchmark]
    public void Arch_Entity()
    {
        long sum = 0;
        foreach (ref var chunk in _aAlive.GetChunkIterator())
        {
            var h = chunk.GetSpan<AP.Health>()[..chunk.Count];
            var entities = chunk.Entities;
            for (int i = 0; i < h.Length; i++)
            {
                var entity = entities[i];
                if (h[i].Value <= 0) sum += entity.Id; // never true
            }
        }

        _sink += sum;
    }

    [Benchmark]
    public void Arch_EntityBatch()
    {
        long sum = 0;
        foreach (ref var chunk in _aAlive.GetChunkIterator())
        {
            var h = chunk.GetSpan<AP.Health>()[..chunk.Count];
            var entities = chunk.Entities;
            for (int i = 0; i < h.Length; i++)
                if (h[i].Value <= 0) sum += entities[i].Id;
        }

        _sink += sum;
    }

    [Benchmark]
    public void Arch_Singleton()
    {
        float origin = Grid.OriginAt(_pass++);
        foreach (ref var chunk in _aCells.GetChunkIterator())
        {
            var ps = chunk.GetSpan<AP.Position>()[..chunk.Count];
            var cs = chunk.GetSpan<AP.AoiCell>()[..chunk.Count];
            for (int i = 0; i < ps.Length; i++)
            {
                int cell = (int)((ps[i].Y + origin) * Grid.PerCell) * 64 + (int)((ps[i].X + origin) * Grid.PerCell);
                if (cell == cs[i].Cell) continue;
                cs[i].Cell = cell;
                _changes++;
            }
        }
    }

    [Benchmark]
    public void Arch_Toggle()
    {
        var stun = new ArchStun { World = _arch };
        _arch.InlineStructuralEntityQuery<ArchStun, AP.Attack>(in ArchFighters, ref stun);
        var recover = new ArchUnstun { World = _arch };
        _arch.InlineStructuralEntityQuery<ArchUnstun, AP.Stunned>(in ArchStunned, ref recover);
    }

    [Benchmark]
    public void Arch_CreateDestroy()
    {
        var spawned = _aSpawned;
        for (int i = 0; i < spawned.Length; i++)
            spawned[i] = _arch.Create(new AP.Position(), new AP.Velocity(), new AP.Lifetime { Ticks = 20 },
                new AP.Projectile { OwnerId = i });
        for (int i = 0; i < spawned.Length; i++) _arch.Destroy(spawned[i]);
    }

    /// <summary>Arch has no prefabs: the six values passed to <c>Create</c>, which returns the handle.</summary>
    [Benchmark]
    public void Arch_Instantiate()
    {
        var spawned = _aSpawned;
        for (int i = 0; i < spawned.Length; i++)
            spawned[i] = _arch.Create(new AP.Position(), new AP.Velocity(), new AP.Health { Value = 100, Max = 100 },
                new AP.Attack { Damage = 5, Cooldown = 0, Interval = 20 }, new AP.AoiCell { Cell = -1 }, new AP.Npc { TemplateId = 7 });
        for (int i = 0; i < spawned.Length; i++) _arch.Destroy(spawned[i]);
    }

    private struct ArchStun : A.IForEachWithEntity<AP.Attack>
    {
        public A.World World;

        public void Update(A.Entity e, ref AP.Attack attack)
        {
            if (Rng.Chance(0, e.Id, 2, 50)) World.Add(e, new AP.Stunned { Ticks = 1 });
        }
    }

    private struct ArchUnstun : A.IForEachWithEntity<AP.Stunned>
    {
        public A.World World;

        public void Update(A.Entity e, ref AP.Stunned stunned) => World.Remove<AP.Stunned>(e);
    }

    // ---- DefaultEcs ----

    [Benchmark]
    public void DefaultEcs_Iterate1()
    {
        var healths = _default.GetComponents<DP.Health>();
        foreach (ref readonly var e in _dHealth.GetEntities()) healths[e].Max ^= 1;
    }

    [Benchmark]
    public void DefaultEcs_Iterate2()
    {
        var positions = _default.GetComponents<DP.Position>();
        var velocities = _default.GetComponents<DP.Velocity>();
        foreach (ref readonly var e in _dMoving.GetEntities())
        {
            ref var p = ref positions[e];
            ref var v = ref velocities[e];
            p.X += v.X;
            p.Y += v.Y;
            if (p.X < 0 || p.X > 4096) v.X = -v.X;
            if (p.Y < 0 || p.Y > 4096) v.Y = -v.Y;
        }
    }

    [Benchmark]
    public void DefaultEcs_Iterate3()
    {
        var positions = _default.GetComponents<DP.Position>();
        var velocities = _default.GetComponents<DP.Velocity>();
        var healths = _default.GetComponents<DP.Health>();
        foreach (ref readonly var e in _dRead3.GetEntities()) positions[e].X = velocities[e].X + healths[e].Max;
    }

    [Benchmark]
    public void DefaultEcs_With()
    {
        var healths = _default.GetComponents<DP.Health>();
        foreach (ref readonly var e in _dPlayers.GetEntities()) healths[e].Max ^= 1;
    }

    [Benchmark]
    public void DefaultEcs_Entity()
    {
        long sum = 0;
        var healths = _default.GetComponents<DP.Health>();
        foreach (ref readonly var e in _dAlive.GetEntities())
            if (healths[e].Value <= 0) sum += DP.DefaultEcsSimulation.Id(e); // never true

        _sink += sum;
    }

    [Benchmark]
    public void DefaultEcs_Singleton()
    {
        float origin = Grid.OriginAt(_pass++);
        var positions = _default.GetComponents<DP.Position>();
        var cells = _default.GetComponents<DP.AoiCell>();
        foreach (ref readonly var e in _dCells.GetEntities())
        {
            ref var p = ref positions[e];
            ref var c = ref cells[e];
            int cell = (int)((p.Y + origin) * Grid.PerCell) * 64 + (int)((p.X + origin) * Grid.PerCell);
            if (cell == c.Cell) continue;
            c.Cell = cell;
            _changes++;
        }
    }

    [Benchmark]
    public void DefaultEcs_Toggle()
    {
        foreach (ref readonly var e in _dFighters.GetEntities())
            if (Rng.Chance(0, DP.DefaultEcsSimulation.Id(e), 2, 50)) e.Set(new DP.Stunned { Ticks = 1 });

        var stunned = _dStunned.GetEntities();
        for (int i = stunned.Length - 1; i >= 0; i--) stunned[i].Remove<DP.Stunned>(); // from the end: the set shrinks
    }

    [Benchmark]
    public void DefaultEcs_CreateDestroy()
    {
        var spawned = _dSpawned;
        for (int i = 0; i < spawned.Length; i++)
        {
            var e = spawned[i] = _default.CreateEntity();
            e.Set(new DP.Position());
            e.Set(new DP.Velocity());
            e.Set(new DP.Lifetime { Ticks = 20 });
            e.Set(new DP.Projectile { OwnerId = i });
        }

        for (int i = 0; i < spawned.Length; i++) spawned[i].Dispose();
    }

    /// <summary>DefaultEcs has no prefabs: the six components set on a new entity (faster than cloning one with
    /// <c>CopyTo</c>).</summary>
    [Benchmark]
    public void DefaultEcs_Instantiate()
    {
        var spawned = _dSpawned;
        for (int i = 0; i < spawned.Length; i++)
        {
            var e = spawned[i] = _default.CreateEntity();
            e.Set(new DP.Position());
            e.Set(new DP.Velocity());
            e.Set(new DP.Health { Value = 100, Max = 100 });
            e.Set(new DP.Attack { Damage = 5, Cooldown = 0, Interval = 20 });
            e.Set(new DP.AoiCell { Cell = -1 });
            e.Set(new DP.Npc { TemplateId = 7 });
        }

        for (int i = 0; i < spawned.Length; i++) spawned[i].Dispose();
    }
}
