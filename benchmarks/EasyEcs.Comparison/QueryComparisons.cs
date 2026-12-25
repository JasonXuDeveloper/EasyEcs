using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using EasyEcs;
using Nino.Core;
using Arch.Persistence;
using Rng = EasyEcs.Benchmark.Scenario.Rng;
using A = Arch.Core;
using D = DefaultEcs;
using F = Friflo.Engine.ECS;
using static Friflo.Engine.ECS.EntityStoreExtensions;
using static Friflo.Engine.ECS.IndexExtensions;

namespace EcsComparison.Features;

// Queries by value, conditional arithmetic, neighbor searches, parallel queries and saves, each library the way its
// docs recommend. Each setup checks the library's result before anything is measured.

/// <summary>EasyEcs: a player's rating (an ordered index) and zone (a group, or a value index).</summary>
public partial record struct Rating([LookupKey] int Value) : EasyEcs.IComponent;

public partial record struct Region([Group] int Value) : EasyEcs.IComponent;

public partial record struct RegionKey([LookupKey] int Value) : EasyEcs.IComponent;

public record struct Gold(int Value) : EasyEcs.IComponent;

public struct FRating : F.IIndexedComponent<int>
{
    public int Value;
    public int GetIndexedValue() => Value;
}

public struct FRegion : F.IIndexedComponent<int>
{
    public int Value;
    public int GetIndexedValue() => Value;
}

public struct FGold : F.IComponent { public int Value; }

/// <summary>
/// Queries by value: 100,000 players with a rating (0-4,999) and a zone (16 zones). Per operation 1,000 ratings and
/// 100 zones change, then the players rated 2,000-2,010 are counted and the gold of the players in 4 zones summed.
/// <list type="bullet">
/// <item>EasyEcs: an ordered value index (<c>Range</c>, keys kept sorted); the zone as a group (<c>GroupBy</c>, a
/// table per zone, <c>InGroup</c>) and as a value index (<c>Find</c>).</item>
/// <item>Friflo: <c>IIndexedComponent&lt;int&gt;</c>, <c>ValueInRange</c> and <c>ComponentIndex&lt;T, int&gt;()[zone]</c>.</item>
/// </list>
/// Arch and DefaultEcs have no range query (DefaultEcs' <c>EntityMultiMap</c> finds one key, see the index
/// comparison), so they are not part of this comparison.
/// </summary>
[MemoryDiagnoser]
public class ValueQueryComparison
{
    private const int Players = 100_000, Zones = 16;

    private EasyEcs.World _world;
    private EasyEcs.Entity[] _players;
    private ValueIndex<Rating, int> _ratings;
    private ValueIndex<RegionKey, int> _regions;
    private QueryFilter[] _inZone;
    private F.EntityStore _store;
    private F.Entity[] _fPlayers;
    private F.ArchetypeQuery<FRating> _fRange;
    private int _next;

    [GlobalSetup(Targets = [nameof(EasyEcs_Group), nameof(EasyEcs_Index)])]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World();
        _world.GroupBy<Region>();
        _world.EnsureEntityCapacity(Players); // the rows spread over a table per zone: the entity storage is what grows large
        _players = new EasyEcs.Entity[Players];
        for (int i = 0; i < Players; i++)
            _players[i] = _world.CreateEntity(new Rating(i % 5_000), new Region(i % Zones), new RegionKey(i % Zones), new Gold(i % 100));
        _ratings = _world.Index<Rating, int>();
        _regions = _world.Index<RegionKey, int>();
        _inZone = new QueryFilter[Zones];
        for (int z = 0; z < Zones; z++) _inZone[z] = QueryFilter.Create().InGroup<Region>(z);
        Check(EasyEcs_Group, i => _players[i].Read<Rating>().Value, i => _players[i].Read<Region>().Value, i => _players[i].Read<Gold>().Value);
        Check(EasyEcs_Index, i => _players[i].Read<Rating>().Value, i => _players[i].Read<RegionKey>().Value, i => _players[i].Read<Gold>().Value);
    }

    [GlobalSetup(Target = nameof(Friflo_IndexedComponent))]
    public void SetupFriflo()
    {
        _store = new F.EntityStore();
        _fPlayers = new F.Entity[Players];
        for (int i = 0; i < Players; i++)
            _fPlayers[i] = _store.CreateEntity(new FRating { Value = i % 5_000 }, new FRegion { Value = i % Zones }, new FGold { Value = i % 100 });
        _fRange = _store.Query<FRating>().ValueInRange<FRating, int>(2_000, 2_010);
        Check(Friflo_IndexedComponent, i => _fPlayers[i].GetComponent<FRating>().Value, i => _fPlayers[i].GetComponent<FRegion>().Value,
            i => _fPlayers[i].GetComponent<FGold>().Value);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        (_world, _store) = (null, null);
    }

    [Benchmark(Baseline = true)]
    public long EasyEcs_Group()
    {
        Change(out int zone);
        for (int i = 0; i < 1_000; i++) _players[Pick(i)].SetRating(NewRating(i));
        for (int i = 0; i < 100; i++) _players[Pick(i * 7)].SetRegion(NewZone(i));
        long total = 0;
        foreach (var _ in _ratings.Range(2_000, 2_010)) total += 1_000_000;
        for (int z = 0; z < 4; z++)
            foreach (var item in _world.Query<Gold>(_inZone[(zone + z) % Zones]))
                total += item.Component1.Value;
        return total;
    }

    [Benchmark]
    public long EasyEcs_Index()
    {
        Change(out int zone);
        for (int i = 0; i < 1_000; i++) _players[Pick(i)].SetRating(NewRating(i));
        for (int i = 0; i < 100; i++) _players[Pick(i * 7)].SetRegionKey(NewZone(i));
        long total = 0;
        foreach (var _ in _ratings.Range(2_000, 2_010)) total += 1_000_000;
        for (int z = 0; z < 4; z++)
            foreach (var player in _regions.Find((zone + z) % Zones))
                total += player.Gold.Value;
        return total;
    }

    [Benchmark]
    public long Friflo_IndexedComponent()
    {
        Change(out int zone);
        for (int i = 0; i < 1_000; i++) _fPlayers[Pick(i)].AddComponent(new FRating { Value = NewRating(i) });
        for (int i = 0; i < 100; i++) _fPlayers[Pick(i * 7)].AddComponent(new FRegion { Value = NewZone(i) });
        long total = 0;
        foreach (var _ in _fRange.Entities) total += 1_000_000;
        for (int z = 0; z < 4; z++)
            foreach (var player in _store.ComponentIndex<FRegion, int>()[(zone + z) % Zones])
                total += player.GetComponent<FGold>().Value;
        return total;
    }

    private void Change(out int zone) => zone = ++_next % Zones;
    private int Pick(int i) => (_next * 7_919 + i * 104_729) % Players;
    private int NewRating(int i) => (_next * 31 + i * 17) % 5_000;
    private int NewZone(int i) => (_next + i) % Zones;

    /// <summary>Warm up, then check one operation's result against the players' own components.</summary>
    private void Check(Func<long> operation, Func<int, int> rating, Func<int, int> zone, Func<int, int> gold)
    {
        for (int i = 0; i < 10; i++) operation();
        long total = operation(), expected = 0;
        int first = _next % Zones;
        for (int i = 0; i < Players; i++)
        {
            if (rating(i) is >= 2_000 and <= 2_010) expected += 1_000_000;
            if ((zone(i) - first + Zones) % Zones < 4) expected += gold(i);
        }

        if (total != expected) throw new InvalidOperationException($"computed {total}, expected {expected}");
    }
}

/// <summary>EasyEcs: a unit that burns on one tick in three and recovers on the other two.</summary>
public struct Scorch : EasyEcs.IComponent
{
    public int Phase;
    public float Damage;
}

public struct Blood : EasyEcs.IComponent { public float Value; }

public partial struct Scorched : ISingletonComponent
{
    [Sum] public int Units;
}

[EcsSystem]
public ref struct Scorching
{
    [ForEach(SimdMode = SimdMode.Require)]
    private static void Burn(ref Scorch scorch, ref Blood blood, ref Reduce<Scorched> scorched)
    {
        int phase = scorch.Phase + 1;
        if (phase == 3) phase = 0;
        scorch.Phase = phase;
        if (phase == 0)
        {
            blood.Value = Math.Max(blood.Value - scorch.Damage, 0f);
            scorched.Value.Units++;
        }
        else
        {
            blood.Value = Math.Min(blood.Value + ScorchRules.Recovery, ScorchRules.Full);
        }
    }
}

/// <summary>
/// The rules the other libraries' loops share (EasyEcs writes the same lines in its method, which the generator reads).
/// </summary>
public static class ScorchRules
{
    public const float Recovery = 2f, Full = 100f;

    /// <summary>A third of the units burn on any tick, spread unevenly over the rows.</summary>
    public static int Phase(int unit) => (int)(Rng.Hash(1, unit) % 3);

    public static float Damage(int unit) => 1 + Rng.Hash(2, unit) % 8;

    /// <summary>Advances one unit; true if it burned.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Tick(ref int phase, float damage, ref float blood)
    {
        if (++phase == 3) phase = 0;
        if (phase == 0)
        {
            blood = Math.Max(blood - damage, 0f);
            return true;
        }

        blood = Math.Min(blood + Recovery, Full);
        return false;
    }
}

/// <summary>
/// The hand-written vector loop of the conditional case (phase and damage interleaved, health on its own), 512 bits wide
/// where the hardware has them, as EasyEcs' generated loop is (emulated, <c>Vector512&lt;T&gt;</c> is far slower than
/// <c>Vector&lt;T&gt;</c>, hence the test).
/// </summary>
public static class SimdScorch
{
    public static int Run(Span<long> scorches, Span<float> bloods)
    {
        int burned = Vector512.IsHardwareAccelerated ? Run512(scorches, bloods, out int done) : RunVector(scorches, bloods, out done);
        var rest = MemoryMarshal.Cast<long, FScorch>(scorches);
        for (int i = done; i < bloods.Length; i++)
            if (ScorchRules.Tick(ref rest[i].Phase, rest[i].Damage, ref bloods[i]))
                burned++;
        return burned;
    }

    private static int RunVector(Span<long> scorches, Span<float> bloods, out int done)
    {
        var three = new Vector<int>(3);
        var recovery = new Vector<float>(ScorchRules.Recovery);
        var full = new Vector<float>(ScorchRules.Full);
        var low = new Vector<long>(0xFFFF_FFFFL);
        var burned = Vector<int>.Zero;
        var pairs = MemoryMarshal.Cast<long, Vector<long>>(scorches); // two for each vector of health
        var health = MemoryMarshal.Cast<float, Vector<float>>(bloods);
        for (int v = 0; v < health.Length; v++)
        {
            var a = pairs[2 * v];
            var b = pairs[2 * v + 1];
            var phase = Vector.Narrow(a, b) + Vector<int>.One;
            phase = Vector.ConditionalSelect(Vector.Equals(phase, three), Vector<int>.Zero, phase);
            var damage = Vector.AsVectorSingle(Vector.Narrow(Vector.ShiftRightLogical(a, 32), Vector.ShiftRightLogical(b, 32)));
            var burn = Vector.Equals(phase, Vector<int>.Zero); // -1 where the unit burns
            burned -= burn;
            var delta = Vector.ConditionalSelect(Vector.AsVectorSingle(burn), -damage, recovery);
            health[v] = Vector.Min(Vector.Max(health[v] + delta, Vector<float>.Zero), full);
            Vector.Widen(phase, out var first, out var second);
            pairs[2 * v] = Vector.ConditionalSelect(low, first, a);
            pairs[2 * v + 1] = Vector.ConditionalSelect(low, second, b);
        }

        done = health.Length * Vector<float>.Count;
        return Vector.Sum(burned);
    }

    private static int Run512(Span<long> scorches, Span<float> bloods, out int done)
    {
        var three = Vector512.Create(3);
        var recovery = Vector512.Create(ScorchRules.Recovery);
        var full = Vector512.Create(ScorchRules.Full);
        var low = Vector512.Create(0xFFFF_FFFFL);
        var burned = Vector512<int>.Zero;
        var pairs = MemoryMarshal.Cast<long, Vector512<long>>(scorches);
        var health = MemoryMarshal.Cast<float, Vector512<float>>(bloods);
        for (int v = 0; v < health.Length; v++)
        {
            var a = pairs[2 * v];
            var b = pairs[2 * v + 1];
            var phase = Vector512.Narrow(a, b) + Vector512<int>.One;
            phase = Vector512.ConditionalSelect(Vector512.Equals(phase, three), Vector512<int>.Zero, phase);
            var damage = Vector512.Narrow(a >>> 32, b >>> 32).AsSingle();
            var burn = Vector512.Equals(phase, Vector512<int>.Zero);
            burned -= burn;
            var delta = Vector512.ConditionalSelect(burn.AsSingle(), -damage, recovery);
            health[v] = Vector512.Min(Vector512.Max(health[v] + delta, Vector512<float>.Zero), full);
            var (first, second) = Vector512.Widen(phase);
            pairs[2 * v] = Vector512.ConditionalSelect(low, first, a);
            pairs[2 * v + 1] = Vector512.ConditionalSelect(low, second, b);
        }

        done = health.Length * Vector512<float>.Count;
        return Vector512.Sum(burned);
    }
}

public struct FScorch : F.IComponent { public int Phase; public float Damage; }
public struct FBlood : F.IComponent { public float Value; }
public struct AScorch { public int Phase; public float Damage; }
public struct ABlood { public float Value; }
public struct DScorch { public int Phase; public float Damage; }
public struct DBlood { public float Value; }

/// <summary>
/// Conditional arithmetic with a total: 100,000 units; on each tick a third of them burn (health down, not below
/// zero, and counted), the others recover (up, not above full). A hand-written SIMD loop needs a mask for the
/// condition and a blend for each clamp.
/// <list type="bullet">
/// <item>EasyEcs: a plain <c>[ForEach]</c> method with a <c>ref Reduce&lt;T&gt;</c> total, written for one unit; the
/// generator writes the vector loop (<c>SimdMode.Require</c> keeps it one).</item>
/// <item>Friflo: a loop over the query's chunk spans, and the same tick written by hand with vectors over
/// those spans (<c>Friflo_Simd</c>), to show what a user can reach by hand.</item>
/// <item>Arch: a loop over the query's chunks (<c>GetChunkIterator</c>, <c>Unsafe.Add</c>).</item>
/// <item>DefaultEcs: an entity set and the component pools' spans.</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class ConditionalComparison
{
    private const int Units = 100_000, WarmUpTicks = 30;

    private EasyEcs.World _world;
    private F.EntityStore _store;
    private F.ArchetypeQuery<FScorch, FBlood> _fUnits;
    private A.World _arch;
    private A.Query _aUnits;
    private D.World _default;
    private D.EntitySet _dUnits;

    private static readonly A.QueryDescription ArchUnits = new A.QueryDescription().WithAll<AScorch, ABlood>();

    [GlobalSetup(Target = nameof(EasyEcs_Vector))]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = Units });
        _world.Reserve<Scorch, Blood>(Units);
        var units = new EasyEcs.Entity[Units];
        for (int i = 0; i < Units; i++)
            units[i] = _world.CreateEntity(new Scorch { Phase = ScorchRules.Phase(i), Damage = ScorchRules.Damage(i) },
                new Blood { Value = ScorchRules.Full });
        _world.AddSystem<Scorching>();
        Check(EasyEcs_Vector, i => units[i].Read<Blood>().Value);
    }

    [GlobalSetup(Targets = [nameof(Friflo_Chunks), nameof(Friflo_Simd)])]
    public void SetupFriflo()
    {
        _store = new F.EntityStore();
        var units = new F.Entity[Units];
        for (int i = 0; i < Units; i++)
            units[i] = _store.CreateEntity(new FScorch { Phase = ScorchRules.Phase(i), Damage = ScorchRules.Damage(i) },
                new FBlood { Value = ScorchRules.Full });
        _fUnits = _store.Query<FScorch, FBlood>();
        Check(Friflo_Chunks, i => units[i].GetComponent<FBlood>().Value);
        // the hand-written loop, from the same start (the check above ran 30 ticks)
        for (int i = 0; i < Units; i++)
        {
            units[i].GetComponent<FScorch>().Phase = ScorchRules.Phase(i);
            units[i].GetComponent<FBlood>().Value = ScorchRules.Full;
        }

        Check(Friflo_Simd, i => units[i].GetComponent<FBlood>().Value);
    }

    [GlobalSetup(Target = nameof(Arch_Chunks))]
    public void SetupArch()
    {
        _arch = A.World.Create();
        var units = new A.Entity[Units];
        for (int i = 0; i < Units; i++)
            units[i] = _arch.Create(new AScorch { Phase = ScorchRules.Phase(i), Damage = ScorchRules.Damage(i) },
                new ABlood { Value = ScorchRules.Full });
        _aUnits = _arch.Query(in ArchUnits);
        Check(Arch_Chunks, i => _arch.Get<ABlood>(units[i]).Value);
    }

    [GlobalSetup(Target = nameof(DefaultEcs_Set))]
    public void SetupDefaultEcs()
    {
        _default = new D.World(Units);
        var units = new D.Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = _default.CreateEntity();
            units[i].Set(new DScorch { Phase = ScorchRules.Phase(i), Damage = ScorchRules.Damage(i) });
            units[i].Set(new DBlood { Value = ScorchRules.Full });
        }

        _dUnits = _default.GetEntities().With<DScorch>().With<DBlood>().AsSet();
        Check(DefaultEcs_Set, i => units[i].Get<DBlood>().Value);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        if (_arch != null) A.World.Destroy(_arch);
        _dUnits?.Dispose();
        _default?.Dispose();
        (_world, _store, _arch, _dUnits, _default) = (null, null, null, null, null);
    }

    [Benchmark(Baseline = true)]
    public int EasyEcs_Vector()
    {
        _world.Update();
        return _world.Scorched.Units;
    }

    [Benchmark]
    public int Friflo_Chunks()
    {
        int burned = 0;
        foreach (var (scorches, bloods, _) in _fUnits.Chunks)
        {
            var s = scorches.Span;
            var b = bloods.Span;
            for (int i = 0; i < s.Length; i++)
                if (ScorchRules.Tick(ref s[i].Phase, s[i].Damage, ref b[i].Value))
                    burned++;
        }

        return burned;
    }

    /// <summary>
    /// The same tick written by hand over the chunk spans with <c>Vector&lt;T&gt;</c>: a unit's phase and damage are
    /// one 64-bit lane, narrowed into a vector of phases and one of damages; the condition is a mask, each limit a
    /// maximum or minimum.
    /// </summary>
    [Benchmark]
    public int Friflo_Simd()
    {
        int burned = 0;
        foreach (var (scorches, bloods, _) in _fUnits.Chunks)
            burned += SimdScorch.Run(MemoryMarshal.Cast<FScorch, long>(scorches.Span), MemoryMarshal.Cast<FBlood, float>(bloods.Span));
        return burned;
    }

    [Benchmark]
    public int Arch_Chunks()
    {
        int burned = 0;
        foreach (ref var chunk in _aUnits.GetChunkIterator())
        {
            var first = chunk.GetFirst<AScorch, ABlood>();
            foreach (var index in chunk)
            {
                ref var scorch = ref Unsafe.Add(ref first.t0, index);
                if (ScorchRules.Tick(ref scorch.Phase, scorch.Damage, ref Unsafe.Add(ref first.t1, index).Value))
                    burned++;
            }
        }

        return burned;
    }

    [Benchmark]
    public int DefaultEcs_Set()
    {
        int burned = 0;
        var scorches = _default.GetComponents<DScorch>();
        var bloods = _default.GetComponents<DBlood>();
        foreach (ref readonly var e in _dUnits.GetEntities())
        {
            ref var scorch = ref scorches[e];
            if (ScorchRules.Tick(ref scorch.Phase, scorch.Damage, ref bloods[e].Value)) burned++;
        }

        return burned;
    }

    /// <summary>
    /// Warm up, then check the units burned on every tick and every unit's health against the same ticks run on plain
    /// arrays.
    /// </summary>
    private static void Check(Func<int> tick, Func<int, float> blood)
    {
        var phases = new int[Units];
        var health = new float[Units];
        for (int i = 0; i < Units; i++) (phases[i], health[i]) = (ScorchRules.Phase(i), ScorchRules.Full);

        for (int t = 0; t < WarmUpTicks; t++)
        {
            int expected = 0;
            for (int i = 0; i < Units; i++)
                if (ScorchRules.Tick(ref phases[i], ScorchRules.Damage(i), ref health[i]))
                    expected++;
            int burned = tick();
            if (burned != expected) throw new InvalidOperationException($"tick {t}: {burned} units burned, expected {expected}");
        }

        for (int i = 0; i < Units; i++)
            if (blood(i) != health[i]) throw new InvalidOperationException($"unit {i} has {blood(i)} health, expected {health[i]}");
    }
}

/// <summary>EasyEcs: an agent's place, its drift and the push of the agents around it.</summary>
public struct Station : EasyEcs.IComponent { public float X, Y; }
public struct Drift : EasyEcs.IComponent { public float X, Y; }
public struct Separation : EasyEcs.IComponent { public float X, Y; public int Near; }

[EcsSystem]
public ref struct Spacing
{
    [ForEach]
    private static void Move(ref Station p, ref Drift v)
    {
        p.X += v.X;
        p.Y += v.Y;
        if (p.X < 0f || p.X > NeighborRules.Side) v.X = -v.X;
        if (p.Y < 0f || p.Y > NeighborRules.Side) v.Y = -v.Y;
    }

    [ForEach]
    private static void Reset(ref Separation s) => s = default;

    [ForEach]
    private static void Separate(in Station me, ref Separation s, [Neighbor] in Station other)
    {
        float dx = me.X - other.X, dy = me.Y - other.Y, d = dx * dx + dy * dy;
        if (d >= NeighborRules.Radius * NeighborRules.Radius || d == 0f) return; // 0: itself
        float weight = NeighborRules.Radius * NeighborRules.Radius - d;
        s.X += weight * dx;
        s.Y += weight * dy;
        s.Near++;
    }
}

/// <summary>The rules of the neighbor comparison, and the grid the libraries without a neighbor search share.</summary>
public static class NeighborRules
{
    public const int Agents = 10_000;
    public const float Radius = 1f;

    /// <summary>The square world's side: about 8 agents within <see cref="Radius"/> of each.</summary>
    public const float Side = 63f;

    public static (float X, float Y) Start(int agent) =>
        (Rng.Hash(3, agent) % 63_000 / 1_000f, Rng.Hash(4, agent) % 63_000 / 1_000f);

    public static (float X, float Y) Speed(int agent) =>
        ((int)(Rng.Hash(5, agent) % 201) / 1_000f - 0.1f, (int)(Rng.Hash(6, agent) % 201) / 1_000f - 0.1f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Move(ref float x, ref float y, ref float vx, ref float vy)
    {
        x += vx;
        y += vy;
        if (x < 0f || x > Side) vx = -vx;
        if (y < 0f || y > Side) vy = -vy;
    }
}

/// <summary>
/// A uniform grid with cells as wide as the radius, the neighbor search a competent user writes where the library has
/// none. Positions go in by the order of the caller's query; <see cref="Solve"/> sorts them by cell (a counting sort),
/// then each agent looks at the 3 by 3 cells around it, the three cells of a row being one run of the sorted arrays.
/// Every array is reused: nothing is allocated after the grid is made.
/// </summary>
public sealed class NeighborGrid
{
    private const int Columns = (int)(NeighborRules.Side / NeighborRules.Radius);
    private const float ToCell = Columns / NeighborRules.Side;

    public readonly float[] X = new float[NeighborRules.Agents], Y = new float[NeighborRules.Agents];
    public readonly float[] PushX = new float[NeighborRules.Agents], PushY = new float[NeighborRules.Agents];
    public readonly int[] Near = new int[NeighborRules.Agents];

    private readonly int[] _cell = new int[NeighborRules.Agents], _agent = new int[NeighborRules.Agents];
    private readonly float[] _x = new float[NeighborRules.Agents], _y = new float[NeighborRules.Agents];
    private readonly int[] _start = new int[Columns * Columns + 1];

    public void Solve()
    {
        Array.Clear(_start);
        for (int i = 0; i < X.Length; i++)
        {
            int cx = Math.Clamp((int)(X[i] * ToCell), 0, Columns - 1), cy = Math.Clamp((int)(Y[i] * ToCell), 0, Columns - 1);
            _start[_cell[i] = cy * Columns + cx]++;
        }

        for (int c = 1; c < _start.Length; c++) _start[c] += _start[c - 1]; // each cell's end
        for (int i = X.Length - 1; i >= 0; i--) // filled from the back, which leaves each cell's start
        {
            int slot = --_start[_cell[i]];
            _agent[slot] = i;
            _x[slot] = X[i];
            _y[slot] = Y[i];
        }

        for (int k = 0; k < _agent.Length; k++)
        {
            float x = _x[k], y = _y[k], pushX = 0, pushY = 0;
            int near = 0, agent = _agent[k], cell = _cell[agent], cx = cell % Columns, cy = cell / Columns;
            int left = Math.Max(cx - 1, 0), right = Math.Min(cx + 1, Columns - 1);
            for (int row = Math.Max(cy - 1, 0), last = Math.Min(cy + 1, Columns - 1); row <= last; row++)
            {
                for (int j = _start[row * Columns + left], end = _start[row * Columns + right + 1]; j < end; j++)
                {
                    float dx = x - _x[j], dy = y - _y[j], d = dx * dx + dy * dy;
                    if (d >= NeighborRules.Radius * NeighborRules.Radius || d == 0f) continue; // 0: itself
                    float weight = NeighborRules.Radius * NeighborRules.Radius - d;
                    pushX += weight * dx;
                    pushY += weight * dy;
                    near++;
                }
            }

            PushX[agent] = pushX;
            PushY[agent] = pushY;
            Near[agent] = near;
        }
    }
}

public struct FStation : F.IComponent { public float X, Y; }
public struct FDrift : F.IComponent { public float X, Y; }
public struct FSeparation : F.IComponent { public float X, Y; public int Near; }
public struct AStation { public float X, Y; }
public struct ADrift { public float X, Y; }
public struct ASeparation { public float X, Y; public int Near; }
public struct DStation { public float X, Y; }
public struct DDrift { public float X, Y; }
public struct DSeparation { public float X, Y; public int Near; }

/// <summary>
/// Neighbors: 10,000 agents drift in a square, and each sums a separation push from every agent within a radius (about
/// 8 of them). One operation moves every agent and computes every push. The pushes do not steer the drift, so every
/// library's agents stay on the same paths and the neighbor counts can be compared exactly.
/// <list type="bullet">
/// <item>EasyEcs: a <c>[Neighbor]</c> pair method, written for one agent and one neighbor; the generator keeps the
/// rows sorted by position and writes the search and the vector loop.</item>
/// <item>Friflo, Arch, DefaultEcs: no neighbor search in the core package. All three use <see cref="NeighborGrid"/>,
/// plain C# written for this comparison, filled from and written back through each library's query (chunk spans in
/// Friflo and Arch, an entity set and pool spans in DefaultEcs).</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class NeighborComparison
{
    private const int WarmUpTicks = 30;

    private EasyEcs.World _world;
    private F.EntityStore _store;
    private F.ArchetypeQuery<FStation, FDrift> _fMoving;
    private F.ArchetypeQuery<FSeparation> _fPushed;
    private A.World _arch;
    private A.Query _aMoving, _aPushed;
    private D.World _default;
    private D.EntitySet _dAgents;
    private NeighborGrid _grid;

    private static readonly A.QueryDescription ArchMoving = new A.QueryDescription().WithAll<AStation, ADrift>();
    private static readonly A.QueryDescription ArchPushed = new A.QueryDescription().WithAll<ASeparation>();

    [GlobalSetup(Target = nameof(EasyEcs_Pairs))]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = NeighborRules.Agents });
        _world.Reserve<Station, Drift, Separation>(NeighborRules.Agents);
        var agents = new EasyEcs.Entity[NeighborRules.Agents];
        for (int i = 0; i < agents.Length; i++)
        {
            var (x, y) = NeighborRules.Start(i);
            var (vx, vy) = NeighborRules.Speed(i);
            agents[i] = _world.CreateEntity(new Station { X = x, Y = y }, new Drift { X = vx, Y = vy }, new Separation());
        }

        _world.AddSystem<Spacing>();
        Check(EasyEcs_Pairs, i =>
        {
            ref readonly var s = ref agents[i].Read<Separation>();
            return (s.X, s.Y, s.Near);
        });
    }

    [GlobalSetup(Target = nameof(Friflo_Grid))]
    public void SetupFriflo()
    {
        _grid = new NeighborGrid();
        _store = new F.EntityStore();
        var agents = new F.Entity[NeighborRules.Agents];
        for (int i = 0; i < agents.Length; i++)
        {
            var (x, y) = NeighborRules.Start(i);
            var (vx, vy) = NeighborRules.Speed(i);
            agents[i] = _store.CreateEntity(new FStation { X = x, Y = y }, new FDrift { X = vx, Y = vy }, new FSeparation());
        }

        _fMoving = _store.Query<FStation, FDrift>();
        _fPushed = _store.Query<FSeparation>();
        Check(Friflo_Grid, i =>
        {
            var s = agents[i].GetComponent<FSeparation>();
            return (s.X, s.Y, s.Near);
        });
    }

    [GlobalSetup(Target = nameof(Arch_Grid))]
    public void SetupArch()
    {
        _grid = new NeighborGrid();
        _arch = A.World.Create();
        var agents = new A.Entity[NeighborRules.Agents];
        for (int i = 0; i < agents.Length; i++)
        {
            var (x, y) = NeighborRules.Start(i);
            var (vx, vy) = NeighborRules.Speed(i);
            agents[i] = _arch.Create(new AStation { X = x, Y = y }, new ADrift { X = vx, Y = vy }, new ASeparation());
        }

        _aMoving = _arch.Query(in ArchMoving);
        _aPushed = _arch.Query(in ArchPushed);
        Check(Arch_Grid, i =>
        {
            var s = _arch.Get<ASeparation>(agents[i]);
            return (s.X, s.Y, s.Near);
        });
    }

    [GlobalSetup(Target = nameof(DefaultEcs_Grid))]
    public void SetupDefaultEcs()
    {
        _grid = new NeighborGrid();
        _default = new D.World(NeighborRules.Agents);
        var agents = new D.Entity[NeighborRules.Agents];
        for (int i = 0; i < agents.Length; i++)
        {
            var (x, y) = NeighborRules.Start(i);
            var (vx, vy) = NeighborRules.Speed(i);
            agents[i] = _default.CreateEntity();
            agents[i].Set(new DStation { X = x, Y = y });
            agents[i].Set(new DDrift { X = vx, Y = vy });
            agents[i].Set(new DSeparation());
        }

        _dAgents = _default.GetEntities().With<DStation>().With<DDrift>().With<DSeparation>().AsSet();
        Check(DefaultEcs_Grid, i =>
        {
            var s = agents[i].Get<DSeparation>();
            return (s.X, s.Y, s.Near);
        });
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        if (_arch != null) A.World.Destroy(_arch);
        _dAgents?.Dispose();
        _default?.Dispose();
        (_world, _store, _arch, _dAgents, _default, _grid) = (null, null, null, null, null, null);
    }

    [Benchmark(Baseline = true)]
    public void EasyEcs_Pairs() => _world.Update();

    [Benchmark]
    public void Friflo_Grid()
    {
        var grid = _grid;
        int n = 0;
        foreach (var (stations, drifts, _) in _fMoving.Chunks)
        {
            var p = stations.Span;
            var v = drifts.Span;
            for (int i = 0; i < p.Length; i++, n++)
            {
                NeighborRules.Move(ref p[i].X, ref p[i].Y, ref v[i].X, ref v[i].Y);
                grid.X[n] = p[i].X;
                grid.Y[n] = p[i].Y;
            }
        }

        grid.Solve();
        n = 0;
        foreach (var (separations, _) in _fPushed.Chunks)
        {
            var s = separations.Span;
            for (int i = 0; i < s.Length; i++, n++) s[i] = new FSeparation { X = grid.PushX[n], Y = grid.PushY[n], Near = grid.Near[n] };
        }
    }

    [Benchmark]
    public void Arch_Grid()
    {
        var grid = _grid;
        int n = 0;
        foreach (ref var chunk in _aMoving.GetChunkIterator())
        {
            var first = chunk.GetFirst<AStation, ADrift>();
            foreach (var index in chunk)
            {
                ref var p = ref Unsafe.Add(ref first.t0, index);
                ref var v = ref Unsafe.Add(ref first.t1, index);
                NeighborRules.Move(ref p.X, ref p.Y, ref v.X, ref v.Y);
                grid.X[n] = p.X;
                grid.Y[n] = p.Y;
                n++;
            }
        }

        grid.Solve();
        n = 0;
        foreach (ref var chunk in _aPushed.GetChunkIterator())
        {
            ref var first = ref chunk.GetFirst<ASeparation>();
            foreach (var index in chunk)
            {
                Unsafe.Add(ref first, index) = new ASeparation { X = grid.PushX[n], Y = grid.PushY[n], Near = grid.Near[n] };
                n++;
            }
        }
    }

    [Benchmark]
    public void DefaultEcs_Grid()
    {
        var grid = _grid;
        var stations = _default.GetComponents<DStation>();
        var drifts = _default.GetComponents<DDrift>();
        var separations = _default.GetComponents<DSeparation>();
        var agents = _dAgents.GetEntities();
        for (int n = 0; n < agents.Length; n++)
        {
            ref var p = ref stations[agents[n]];
            ref var v = ref drifts[agents[n]];
            NeighborRules.Move(ref p.X, ref p.Y, ref v.X, ref v.Y);
            grid.X[n] = p.X;
            grid.Y[n] = p.Y;
        }

        grid.Solve();
        for (int n = 0; n < agents.Length; n++)
            separations[agents[n]] = new DSeparation { X = grid.PushX[n], Y = grid.PushY[n], Near = grid.Near[n] };
    }

    /// <summary>
    /// Warm up, then check every agent against the same moves on plain arrays and every pair compared: the neighbor
    /// count exactly, the push within the rounding of adding it up in another order.
    /// </summary>
    private static void Check(Action tick, Func<int, (float X, float Y, int Near)> result)
    {
        for (int t = 0; t < WarmUpTicks; t++) tick();
        int count = NeighborRules.Agents;
        float[] x = new float[count], y = new float[count];
        for (int i = 0; i < count; i++)
        {
            var (px, py) = NeighborRules.Start(i);
            var (vx, vy) = NeighborRules.Speed(i);
            for (int t = 0; t < WarmUpTicks; t++) NeighborRules.Move(ref px, ref py, ref vx, ref vy);
            (x[i], y[i]) = (px, py);
        }

        long pairs = 0;
        for (int i = 0; i < count; i++)
        {
            float pushX = 0, pushY = 0;
            int near = 0;
            for (int j = 0; j < count; j++)
            {
                float dx = x[i] - x[j], dy = y[i] - y[j], d = dx * dx + dy * dy;
                if (d >= NeighborRules.Radius * NeighborRules.Radius || d == 0f) continue;
                float weight = NeighborRules.Radius * NeighborRules.Radius - d;
                pushX += weight * dx;
                pushY += weight * dy;
                near++;
            }

            var actual = result(i);
            if (actual.Near != near || Math.Abs(actual.X - pushX) > 1e-4f || Math.Abs(actual.Y - pushY) > 1e-4f)
                throw new InvalidOperationException(
                    $"agent {i}: {actual.Near} neighbors, push ({actual.X}, {actual.Y}); expected {near}, ({pushX}, {pushY})");
            pairs += near;
        }

        if (pairs < 6L * count || pairs > 9L * count)
            throw new InvalidOperationException($"{(float)pairs / count} neighbors per agent, not about 8");
    }
}

/// <summary>EasyEcs: an agent steering towards the nearest of 16 waypoints, on all cores.</summary>
public struct Agent : EasyEcs.IComponent
{
    public float X, Y, Vx, Vy;
}

public static class Steering
{
    [ForEach(Parallel = true)]
    static void Steer(ref Agent agent) => Waypoints.Steer(ref agent.X, ref agent.Y, ref agent.Vx, ref agent.Vy);
}

/// <summary>The per-entity work of the parallel comparison, shared by every library: heavy enough to split.</summary>
public static class Waypoints
{
    private static readonly float[] Xs = new float[16], Ys = new float[16];

    static Waypoints()
    {
        for (int i = 0; i < 16; i++) (Xs[i], Ys[i]) = (MathF.Cos(i) * 5_000, MathF.Sin(i) * 5_000);
    }

    public static void Steer(ref float x, ref float y, ref float vx, ref float vy)
    {
        float best = float.MaxValue, tx = 0, ty = 0;
        for (int i = 0; i < 16; i++)
        {
            float dx = Xs[i] - x, dy = Ys[i] - y, d = dx * dx + dy * dy;
            if (d < best) (best, tx, ty) = (d, Xs[i], Ys[i]);
        }

        float length = MathF.Sqrt(best) + 1e-3f;
        vx = (tx - x) / length;
        vy = (ty - y) / length;
        x += vx;
        y += vy;
    }
}

public struct FAgent : F.IComponent { public float X, Y, Vx, Vy; }
public struct AAgent { public float X, Y, Vx, Vy; }
public struct DAgent { public float X, Y, Vx, Vy; }

/// <summary>
/// A parallel query: 100,000 agents steer (the nearest of 16 waypoints, then a step) on all cores.
/// <list type="bullet">
/// <item>EasyEcs: <c>[ForEach(Parallel = true)]</c> (a runner: chunks of rows on the thread pool).</item>
/// <item>Friflo: a <c>QueryJob</c> with a <c>ParallelJobRunner</c>.</item>
/// <item>Arch: <c>InlineParallelQuery</c> on its job scheduler.</item>
/// <item>DefaultEcs: an <c>AComponentSystem</c> (the component pool's span) with a
/// <c>DefaultParallelRunner</c>.</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class ParallelQueryComparison
{
    private const int Agents = 100_000;

    private EasyEcs.World _world;
    private F.EntityStore _store;
    private F.QueryJob<FAgent> _fJob;
    private A.World _arch;
    private Schedulers.JobScheduler _scheduler;
    private D.World _default;
    private D.Threading.DefaultParallelRunner _runner;
    private DefaultSteer _dSteer;

    private static readonly A.QueryDescription ArchAgents = new A.QueryDescription().WithAll<AAgent>();

    [GlobalSetup(Target = nameof(EasyEcs_Parallel))]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = Agents });
        _world.Reserve<Agent>(Agents);
        var agents = new EasyEcs.Entity[Agents];
        for (int i = 0; i < Agents; i++) agents[i] = _world.CreateEntity(new Agent { X = i % 10_000, Y = i / 10, Vx = 1 });
        Check(EasyEcs_Parallel, i => (agents[i].Read<Agent>().X, agents[i].Read<Agent>().Y));
    }

    [GlobalSetup(Target = nameof(Friflo_QueryJob))]
    public void SetupFriflo()
    {
        _store = new F.EntityStore { JobRunner = new F.ParallelJobRunner(Environment.ProcessorCount) };
        var agents = new F.Entity[Agents];
        for (int i = 0; i < Agents; i++) agents[i] = _store.CreateEntity(new FAgent { X = i % 10_000, Y = i / 10, Vx = 1 });
        _fJob = _store.Query<FAgent>().ForEach(static (chunk, _) =>
        {
            var a = chunk.Span;
            for (int i = 0; i < a.Length; i++) Waypoints.Steer(ref a[i].X, ref a[i].Y, ref a[i].Vx, ref a[i].Vy);
        });
        Check(Friflo_QueryJob, i => (agents[i].GetComponent<FAgent>().X, agents[i].GetComponent<FAgent>().Y));
    }

    [GlobalSetup(Target = nameof(Arch_InlineParallelQuery))]
    public void SetupArch()
    {
        _scheduler = new Schedulers.JobScheduler(); // one worker per core, as Arch's docs set it up
        A.World.SharedJobScheduler = _scheduler;
        _arch = A.World.Create();
        var agents = new A.Entity[Agents];
        for (int i = 0; i < Agents; i++) agents[i] = _arch.Create(new AAgent { X = i % 10_000, Y = i / 10, Vx = 1 });
        Check(Arch_InlineParallelQuery, i => (_arch.Get<AAgent>(agents[i]).X, _arch.Get<AAgent>(agents[i]).Y));
    }

    [GlobalSetup(Target = nameof(DefaultEcs_ParallelRunner))]
    public void SetupDefaultEcs()
    {
        _default = new D.World(Agents);
        _runner = new D.Threading.DefaultParallelRunner(Environment.ProcessorCount);
        var agents = new D.Entity[Agents];
        for (int i = 0; i < Agents; i++)
        {
            agents[i] = _default.CreateEntity();
            agents[i].Set(new DAgent { X = i % 10_000, Y = i / 10, Vx = 1 });
        }

        _dSteer = new DefaultSteer(_default, _runner);
        Check(DefaultEcs_ParallelRunner, i => (agents[i].Get<DAgent>().X, agents[i].Get<DAgent>().Y));
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        if (_arch != null) A.World.Destroy(_arch);
        if (_scheduler != null) A.World.SharedJobScheduler = null;
        _scheduler?.Dispose();
        _dSteer?.Dispose();
        _runner?.Dispose();
        _default?.Dispose();
        (_world, _store, _arch, _scheduler, _dSteer, _runner, _default) = (null, null, null, null, null, null, null);
    }

    [Benchmark(Baseline = true)]
    public void EasyEcs_Parallel() => Steering.Steer(_world);

    [Benchmark]
    public void Friflo_QueryJob() => _fJob.RunParallel();

    [Benchmark]
    public void Arch_InlineParallelQuery()
    {
        var steer = new ArchSteer();
        _arch.InlineParallelQuery<ArchSteer, AAgent>(in ArchAgents, ref steer);
    }

    [Benchmark]
    public void DefaultEcs_ParallelRunner() => _dSteer.Update(0);

    private struct ArchSteer : A.IForEach<AAgent>
    {
        public void Update(ref AAgent a) => Waypoints.Steer(ref a.X, ref a.Y, ref a.Vx, ref a.Vy);
    }

    private sealed class DefaultSteer(D.World world, D.Threading.IParallelRunner runner)
        : D.System.AComponentSystem<int, DAgent>(world, runner, 1_024)
    {
        protected override void Update(int state, Span<DAgent> agents)
        {
            foreach (ref var a in agents) Waypoints.Steer(ref a.X, ref a.Y, ref a.Vx, ref a.Vy);
        }
    }

    /// <summary>Run 20 steps, then check every agent against the same 20 steps computed on one thread.</summary>
    private static void Check(Action step, Func<int, (float X, float Y)> position)
    {
        for (int s = 0; s < 20; s++) step();
        for (int i = 0; i < Agents; i += 997)
        {
            float x = i % 10_000, y = i / 10, vx = 1, vy = 0;
            for (int s = 0; s < 20; s++) Waypoints.Steer(ref x, ref y, ref vx, ref vy);
            if (position(i) != (x, y)) throw new InvalidOperationException($"agent {i} at {position(i)}, expected ({x}, {y})");
        }
    }
}

/// <summary>EasyEcs: a unit saved with its world.</summary>
public record struct Spot(float X, float Y) : EasyEcs.IComponent;

public record struct Stock(int Gold, int Wood) : EasyEcs.IComponent;

public struct FSpot : F.IComponent { public float X, Y; }
public struct FStock : F.IComponent { public int Gold, Wood; }
public struct ASpot { public float X, Y; }
public struct AStock { public int Gold, Wood; }
public record struct DSpot(float X, float Y);
public record struct DStock(int Gold, int Wood);

/// <summary>
/// Saving and loading a world: 10,000 units (a position and a stock each) are written and read back into a world.
/// Formats differ, so the table labels them:
/// <list type="bullet">
/// <item>EasyEcs: <c>Save</c> / <c>Load</c>, binary (Nino; unmanaged rows copied with a field hash).</item>
/// <item>Friflo: <c>EntitySerializer</c>, JSON (<c>WriteStore</c> / <c>ReadIntoStore</c>, into a kept store).</item>
/// <item>Arch: <c>ArchBinarySerializer</c> of its first-party package <c>Arch.Persistence</c>, through a stream into a
/// new world (faster than serializing into a buffer writer and reading a <c>byte[]</c>).</item>
/// <item>DefaultEcs: <c>BinarySerializer</c>, binary (<c>Serialize</c> / <c>Deserialize</c>, a new world each time;
/// the previous one is disposed).</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class SaveComparison
{
    private const int Units = 10_000;

    private EasyEcs.World _world, _loaded;
    private readonly NinoArrayBufferWriter _bytes = new();
    private F.EntityStore _store, _fLoaded;
    private A.World _arch, _aLoaded;
    private readonly ArchBinarySerializer _archSerializer = new();
    private F.Serialize.EntitySerializer _serializer;
    private D.World _default, _dLoaded;
    private D.Serialization.BinarySerializer _binary;
    private readonly MemoryStream _stream = new();

    [GlobalSetup(Target = nameof(EasyEcs_SaveLoad))]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = Units });
        _loaded = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = Units });
        _world.Reserve<Spot, Stock>(Units);
        for (int i = 0; i < Units; i++) _world.CreateEntity(new Spot(i, -i), new Stock(i % 100, i % 7));
        Check(() => EasyEcs_SaveLoad(), () =>
        {
            long sum = 0;
            foreach (var item in _loaded.Query<Spot, Stock>()) sum += (long)item.Component1.X + item.Component2.Gold + item.Component2.Wood;
            return sum;
        });
    }

    [GlobalSetup(Target = nameof(Friflo_Json))]
    public void SetupFriflo()
    {
        _store = new F.EntityStore();
        _fLoaded = new F.EntityStore();
        _serializer = new F.Serialize.EntitySerializer();
        for (int i = 0; i < Units; i++) _store.CreateEntity(new FSpot { X = i, Y = -i }, new FStock { Gold = i % 100, Wood = i % 7 });
        Check(() => Friflo_Json(), () =>
        {
            long sum = 0;
            foreach (var (spots, stocks, _) in _fLoaded.Query<FSpot, FStock>().Chunks)
                for (int i = 0; i < spots.Length; i++) sum += (long)spots.Span[i].X + stocks.Span[i].Gold + stocks.Span[i].Wood;
            return sum;
        });
    }

    [GlobalSetup(Target = nameof(Arch_Binary))]
    public void SetupArch()
    {
        _arch = A.World.Create();
        for (int i = 0; i < Units; i++) _arch.Create(new ASpot { X = i, Y = -i }, new AStock { Gold = i % 100, Wood = i % 7 });
        Check(() => Arch_Binary(), ArchSum);
    }

    private long ArchSum()
    {
        long sum = 0;
        foreach (ref var chunk in _aLoaded.Query(new A.QueryDescription().WithAll<ASpot, AStock>()).GetChunkIterator())
        {
            var first = chunk.GetFirst<ASpot, AStock>();
            foreach (var i in chunk)
                sum += (long)Unsafe.Add(ref first.t0, i).X + Unsafe.Add(ref first.t1, i).Gold + Unsafe.Add(ref first.t1, i).Wood;
        }

        return sum;
    }

    [Benchmark]
    public A.World Arch_Binary()
    {
        _stream.SetLength(0);
        _archSerializer.Serialize(_stream, _arch);
        _stream.Position = 0;
        if (_aLoaded != null) A.World.Destroy(_aLoaded); // the world of the previous load
        return _aLoaded = _archSerializer.Deserialize(_stream);
    }

    [GlobalSetup(Target = nameof(DefaultEcs_Binary))]
    public void SetupDefaultEcs()
    {
        _default = new D.World(Units);
        _binary = new D.Serialization.BinarySerializer();
        for (int i = 0; i < Units; i++)
        {
            var e = _default.CreateEntity();
            e.Set(new DSpot(i, -i));
            e.Set(new DStock(i % 100, i % 7));
        }

        Check(() => DefaultEcs_Binary(), () =>
        {
            long sum = 0;
            foreach (var e in _dLoaded) sum += (long)e.Get<DSpot>().X + e.Get<DStock>().Gold + e.Get<DStock>().Wood;
            return sum;
        });
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        _loaded?.Dispose();
        _default?.Dispose();
        _dLoaded?.Dispose();
        if (_arch != null) A.World.Destroy(_arch);
        if (_aLoaded != null) A.World.Destroy(_aLoaded);
        (_arch, _aLoaded) = (null, null);
        (_world, _loaded, _store, _fLoaded, _default, _dLoaded) = (null, null, null, null, null, null);
    }

    [Benchmark(Baseline = true)]
    public int EasyEcs_SaveLoad()
    {
        _bytes.ResetWrittenCount();
        _world.Save(_bytes);
        _loaded.Load(_bytes.WrittenSpan);
        return _bytes.WrittenCount;
    }

    [Benchmark]
    public F.EntityStore Friflo_Json()
    {
        _stream.SetLength(0);
        _serializer.WriteStore(_store, _stream);
        _stream.Position = 0;
        _serializer.ReadIntoStore(_fLoaded, _stream); // a store kept between loads, as EasyEcs' world is
        return _fLoaded;
    }

    [Benchmark]
    public D.World DefaultEcs_Binary()
    {
        _stream.SetLength(0);
        _binary.Serialize(_stream, _default);
        _stream.Position = 0;
        _dLoaded?.Dispose();                     // the world of the previous load
        return _dLoaded = _binary.Deserialize(_stream);
    }

    /// <summary>Warm up, then check the loaded world against the saved one (a checksum over every unit).</summary>
    private static void Check(Action roundTrip, Func<long> loaded)
    {
        for (int i = 0; i < 5; i++) roundTrip();
        long expected = 0;
        for (int i = 0; i < Units; i++) expected += i + i % 100 + i % 7;
        if (loaded() != expected) throw new InvalidOperationException($"loaded checksum {loaded()}, expected {expected}");
    }
}
