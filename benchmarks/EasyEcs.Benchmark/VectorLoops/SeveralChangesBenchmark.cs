using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Methods that make several structural changes, or set a value of their own on each row, at a pass rate of
/// <see cref="PassPercent"/> percent over <see cref="Rows"/> rows, as vector loops and one row at a time (Each,
/// SimdMode.Off). <c>Freeze</c> makes two changes under one condition: the loop marks the rows, each then gets both.
/// <c>Roll</c> makes other changes under each of two conditions and <c>Level</c> sets a value per row: the loop marks the
/// rows and the method runs again on them. Freeze and Roll end with their changes undone in bulk, the same calls in every
/// case, so each operation starts from the same tables. Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser]
public class SeveralChangesBenchmark
{
    [Params(10_000, 100_000)] public int Rows;

    [Params(1, 10, 50, 100)] public int PassPercent;

    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World();
        _world.Reserve<Health>(Rows);
        _world.AddSingleton<Cutoff>() = new Cutoff(PassPercent);
        var random = new System.Random(7);
        for (int i = 0; i < Rows; i++) _world.CreateEntity(new Health(random.Next(100)), new Attack(i), new Tier(0));
        for (int i = 0; i < 10; i++)
        {
            Freeze();
            FreezeEach();
            Roll();
            RollEach();
            Level();
            LevelEach();
        }
    }

    [GlobalCleanup]
    public void Dispose() => _world.Dispose();

    [Benchmark]
    public int Freeze()
    {
        Rolls.Freeze(_world);
        return Undo();
    }

    [Benchmark]
    public int FreezeEach()
    {
        Rolls.FreezeEach(_world);
        return Undo();
    }

    [Benchmark]
    public int Roll()
    {
        Rolls.Roll(_world);
        return Undo();
    }

    [Benchmark]
    public int RollEach()
    {
        Rolls.RollEach(_world);
        return Undo();
    }

    [Benchmark]
    public void Level() => Rolls.Level(_world);

    [Benchmark]
    public void LevelEach() => Rolls.LevelEach(_world);

    private int Undo() => _world.RemoveAll<Burning>() + _world.RemoveAll<Frozen>() + _world.EnableAll<Attack>();

    public record struct Health(int Value) : IComponent;
    public record struct Attack(int Power) : IComponent;
    public record struct Tier(int Value) : IComponent;
    public record struct Burning(int Ticks) : IComponent;
    public record struct Frozen(int Ticks) : IComponent;
    public record struct Cutoff(int Value) : ISingletonComponent;
}

public static class Rolls
{
    [ForEach(SimdMode = SimdMode.Require)]
    static void Freeze(Entity unit, in SeveralChangesBenchmark.Health health, in SeveralChangesBenchmark.Cutoff cutoff)
    {
        if (health.Value >= cutoff.Value) return;
        unit.Set(new SeveralChangesBenchmark.Frozen(4));
        unit.Disable<SeveralChangesBenchmark.Attack>();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void FreezeEach(Entity unit, in SeveralChangesBenchmark.Health health, in SeveralChangesBenchmark.Cutoff cutoff)
    {
        if (health.Value >= cutoff.Value) return;
        unit.Set(new SeveralChangesBenchmark.Frozen(4));
        unit.Disable<SeveralChangesBenchmark.Attack>();
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Roll(Entity unit, in SeveralChangesBenchmark.Health health, in SeveralChangesBenchmark.Cutoff cutoff)
    {
        if (health.Value < cutoff.Value / 2) unit.Set(new SeveralChangesBenchmark.Burning(10));
        else if (health.Value < cutoff.Value)
        {
            unit.Set(new SeveralChangesBenchmark.Frozen(4));
            unit.Disable<SeveralChangesBenchmark.Attack>();
        }
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void RollEach(Entity unit, in SeveralChangesBenchmark.Health health, in SeveralChangesBenchmark.Cutoff cutoff)
    {
        if (health.Value < cutoff.Value / 2) unit.Set(new SeveralChangesBenchmark.Burning(10));
        else if (health.Value < cutoff.Value)
        {
            unit.Set(new SeveralChangesBenchmark.Frozen(4));
            unit.Disable<SeveralChangesBenchmark.Attack>();
        }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Level(Entity unit, in SeveralChangesBenchmark.Health health, in SeveralChangesBenchmark.Cutoff cutoff)
    {
        if (health.Value < cutoff.Value) unit.Set(new SeveralChangesBenchmark.Tier(health.Value >> 2));
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void LevelEach(Entity unit, in SeveralChangesBenchmark.Health health, in SeveralChangesBenchmark.Cutoff cutoff)
    {
        if (health.Value < cutoff.Value) unit.Set(new SeveralChangesBenchmark.Tier(health.Value >> 2));
    }
}
