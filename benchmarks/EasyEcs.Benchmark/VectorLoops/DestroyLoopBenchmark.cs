using System;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Units that die under a condition and are counted, or recorded, at a rate of <see cref="PassPercent"/> percent over
/// <see cref="Rows"/> rows. <c>Rows</c>-suffixed cases run the method one row at a time (SimdMode.Off), the others as its
/// vector loop: <c>Count</c> counts and destroys in one method, <c>Split</c> in two (a counting pass, then a destroying
/// one), <c>Record</c> emits a record per death, <c>Die</c> only destroys. <see cref="Rules"/> is what a destroy may
/// apply in the world: nothing (None), <see cref="ChildOf"/> on entities the pass does not visit (Elsewhere: one weapon
/// per 64 units), or <see cref="ChildOf"/> on a few of the units themselves (InPass: the pass asks, then runs the method
/// row by row). Every operation creates the dead anew and writes every unit's health again, the same work in every case
/// (<c>Refill</c>: the writes alone), so the dying rows stay spread at random. Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser]
public class DestroyLoopBenchmark
{
    public enum Rule { None, Elsewhere, InPass }

    [Params(100, 10_000, 100_000)] public int Rows;

    [Params(1, 10, 50)] public int PassPercent;

    [Params(Rule.None, Rule.Elsewhere, Rule.InPass)] public Rule Rules;

    private World _world;
    private int[] _health;
    private QueryFilter _units;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World();
        _world.Reserve<Health>(Rows);
        _world.AddSingleton<FallenUnits>();
        var random = new Random(7);
        _health = new int[Rows];
        for (int i = 0; i < Rows; i++) _health[i] = random.Next(100) < PassPercent ? 0 : 1 + random.Next(99);
        _units = QueryFilter.Create().Without<ChildOf>();
        _world.CreateEntities(Rows, new Health(1));
        var leader = _world.CreateEntity(new Leader());
        if (Rules == Rule.Elsewhere)
            for (int i = 0; i < Rows; i += 64) _world.CreateEntity(new Weapon(i), new ChildOf(leader));
        if (Rules == Rule.InPass)
            for (int i = 0; i < 8; i++) _world.CreateEntity(new Health(1000), new ChildOf(leader));
        Write();

        int fallen = 0;
        foreach (var health in _health) fallen += health <= 0 ? 1 : 0;
        Check(CountRows(), fallen);
        Check(Count(), fallen);
        Check(Split(), fallen);
        Check(RecordRows(), fallen);
        Check(Record(), fallen);
        for (int i = 0; i < 10; i++)
        {
            CountRows();
            Count();
            Split();
            RecordRows();
            Record();
            DieRows();
            Die();
            Refill();
        }
        Check(_world.Count<Health>(_units), Rows);
    }

    private static void Check(int value, int expected)
    {
        if (value != expected) throw new InvalidOperationException($"{value} units, not {expected}");
    }

    [GlobalCleanup]
    public void Dispose() => _world.Dispose();

    [Benchmark(Baseline = true)]
    public int CountRows()
    {
        Deaths.CountRows(_world);
        Refill();
        return _world.GetSingleton<FallenUnits>().Count;
    }

    [Benchmark]
    public int Count()
    {
        Deaths.Count(_world);
        Refill();
        return _world.GetSingleton<FallenUnits>().Count;
    }

    [Benchmark]
    public int Split()
    {
        Deaths.CountOnly(_world);
        Deaths.Die(_world);
        Refill();
        return _world.GetSingleton<FallenUnits>().Count;
    }

    [Benchmark]
    public int RecordRows()
    {
        Deaths.RecordRows(_world);
        return Drain();
    }

    [Benchmark]
    public int Record()
    {
        Deaths.Record(_world);
        return Drain();
    }

    [Benchmark]
    public void DieRows()
    {
        Deaths.DieRows(_world);
        Refill();
    }

    [Benchmark]
    public void Die()
    {
        Deaths.Die(_world);
        Refill();
    }

    [Benchmark]
    public void Refill()
    {
        int dead = Rows - _world.Count<Health>(_units);
        if (dead != 0) _world.CreateEntities(dead, new Health(1));
        Write();
    }

    private int Drain()
    {
        ref var records = ref _world.GetSingleton<Emitted<Fall>>().Items;
        int count = records.Count;
        records.Clear();
        Refill();
        return count;
    }

    private void Write()
    {
        int at = 0;
        Deaths.Write(_world, _health, ref at);
    }

    public record struct Health(int Value) : IComponent;
    public record struct Weapon(int Power) : IComponent;
    public struct Leader : IComponent;
    public record struct Fall(EntityId Who);
}

/// <summary>What <see cref="Deaths"/> count (top level: the generator writes its Combine into it).</summary>
[Sum]
public partial record struct FallenUnits(int Count) : ISingletonComponent;

public static class Deaths
{
    [ForEach(SimdMode = SimdMode.Require)]
    static void Count(Entity unit, in DestroyLoopBenchmark.Health health, ref Reduce<FallenUnits> fallen)
    {
        if (health.Value > 0) return;
        fallen.Value.Count++;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void CountRows(Entity unit, in DestroyLoopBenchmark.Health health, ref Reduce<FallenUnits> fallen)
    {
        if (health.Value > 0) return;
        fallen.Value.Count++;
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void CountOnly(in DestroyLoopBenchmark.Health health, ref Reduce<FallenUnits> fallen)
    {
        if (health.Value <= 0) fallen.Value.Count++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Die(Entity unit, in DestroyLoopBenchmark.Health health)
    {
        if (health.Value <= 0) unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void DieRows(Entity unit, in DestroyLoopBenchmark.Health health)
    {
        if (health.Value <= 0) unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Record(Entity unit, in DestroyLoopBenchmark.Health health, Emit<DestroyLoopBenchmark.Fall> falls)
    {
        if (health.Value > 0) return;
        falls.Add(new DestroyLoopBenchmark.Fall(unit.Id));
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void RecordRows(Entity unit, in DestroyLoopBenchmark.Health health, Emit<DestroyLoopBenchmark.Fall> falls)
    {
        if (health.Value > 0) return;
        falls.Add(new DestroyLoopBenchmark.Fall(unit.Id));
        unit.Destroy();
    }

    [ForEach(SimdMode = SimdMode.Off), Without<ChildOf>]
    static void Write(ref DestroyLoopBenchmark.Health health, ReadOnlySpan<int> from, ref int at) => health = new DestroyLoopBenchmark.Health(from[at++]);
}
