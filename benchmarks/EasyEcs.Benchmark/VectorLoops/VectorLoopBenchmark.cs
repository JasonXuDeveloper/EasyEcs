using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace EasyEcs.Benchmark;

/// <summary>
/// What the generated vector loops give, on 100,000 rows: six rules a game server runs, each written once for one row
/// and run as a <c>[ForEach]</c> method twice, one row at a time (SimdMode.Off, <c>OneByOne</c>, the baseline of its
/// case) and as the vector loop the generator writes (<c>VectorLoop</c>). <c>Move</c> moves a two-float position by a
/// velocity; <c>Burn</c> damages the units whose fire ticks now, heals the others, clamps both and counts the burned
/// ([Sum]); <c>Recharge</c> reads a <c>ReadOnlyMaybe&lt;Boost&gt;</c> that half the rows have; <c>Rest</c> fills the
/// stamina (a short) of the units whose one-field bool component says they are not fighting; <c>Mitigate</c> divides integers by the row's armor; <c>Aim</c>
/// normalizes a direction with <c>MathF.Sqrt</c>. Setup checks that both forms leave the same bits. 0 bytes either way.
/// </summary>
[MemoryDiagnoser, GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory), CategoriesColumn]
public partial class VectorLoopBenchmark
{
    private const int Units = 100_000;
    private const float Dt = 1f / 30;

    private World _move, _moveRows, _burn, _burnRows, _recharge, _rechargeRows, _rest, _restRows, _mitigate, _mitigateRows, _aim, _aimRows;

    [GlobalSetup]
    public void Setup()
    {
        (_moveRows, _move) = (Movers(), Movers());
        (_burnRows, _burn) = (Burning(), Burning());
        (_rechargeRows, _recharge) = (Batteries(), Batteries());
        (_restRows, _rest) = (Resting(), Resting());
        (_mitigateRows, _mitigate) = (Hits(), Hits());
        (_aimRows, _aim) = (Gunners(), Gunners());

        // Enough ticks for every branch of every rule to have run on every row
        for (int tick = 0; tick < 10; tick++)
        {
            MoveOneByOne();
            MoveVectorLoop();
            if (BurnOneByOne() != BurnVectorLoop()) throw new InvalidOperationException("Burn counted differently");
            RechargeOneByOne();
            RechargeVectorLoop();
            RestOneByOne();
            RestVectorLoop();
            MitigateOneByOne();
            MitigateVectorLoop();
            AimOneByOne();
            AimVectorLoop();
        }

        Check<Position>(_moveRows, _move);
        Check<Health>(_burnRows, _burn);
        Check<Fire>(_burnRows, _burn);
        Check<Charge>(_rechargeRows, _recharge);
        Check<Stamina>(_restRows, _rest);
        Check<Damage>(_mitigateRows, _mitigate);
        Check<Facing>(_aimRows, _aim);
    }

    private static void Check<T>(World expected, World actual) where T : unmanaged, IComponent
    {
        if (!Bytes<T>(expected).AsSpan().SequenceEqual(Bytes<T>(actual)))
            throw new InvalidOperationException($"the vector loop left {typeof(T).Name} different from one row at a time");
    }

    private static byte[] Bytes<T>(World world) where T : unmanaged, IComponent
    {
        var values = new List<T>(Units);
        foreach (var item in world.Query<T>()) values.Add(item.Component1);
        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(values)).ToArray();
    }

    private static World Create(Action<World, Random> add)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = Units });
        var random = new Random(1);
        for (int i = 0; i < Units; i++) add(world, random);
        return world;
    }

    private static float Between(Random random, float low, float high) => low + random.NextSingle() * (high - low);

    private static World Movers() => Create(static (world, random) => world.CreateEntity(
        new Position(Between(random, -500, 500), Between(random, -500, 500)),
        new Velocity(Between(random, -5, 5), Between(random, -5, 5))));

    private static World Burning() => Create(static (world, random) => world.CreateEntity(
        new Health(Between(random, 1, 100)), new Fire(random.Next(3), Between(random, 1, 5))));

    private static World Batteries() => Create(static (world, random) =>
    {
        var unit = world.CreateEntity(new Charge(Between(random, 0, 100)), new Boost(Between(random, 1, 5)));
        if (random.Next(2) == 0) unit.Remove<Boost>();
    });

    private static World Resting() => Create(static (world, random) => world.CreateEntity(
        new Stamina((short)random.Next(100)), new Fighting(random.Next(4) == 0)));

    private static World Hits() => Create(static (world, random) => world.CreateEntity(
        new Hit(random.Next(1, 1000)), new Armor(random.Next(200)), new Damage(0)));

    private static World Gunners() => Create(static (world, random) => world.CreateEntity(
        new Offset(Between(random, -50, 50), Between(random, -50, 50)), new Facing(0, 0)));

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var world in (ReadOnlySpan<World>)
                 [_move, _moveRows, _burn, _burnRows, _recharge, _rechargeRows, _rest, _restRows, _mitigate, _mitigateRows, _aim, _aimRows])
            world.Dispose();
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Move")]
    public void MoveOneByOne() => Rules.MoveRows(_moveRows);

    [Benchmark, BenchmarkCategory("Move")]
    public void MoveVectorLoop() => Rules.Move(_move);

    [Benchmark(Baseline = true), BenchmarkCategory("Burn")]
    public int BurnOneByOne()
    {
        Rules.BurnRows(_burnRows);
        return _burnRows.Burned.Units;
    }

    [Benchmark, BenchmarkCategory("Burn")]
    public int BurnVectorLoop()
    {
        Rules.Burn(_burn);
        return _burn.Burned.Units;
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Recharge")]
    public void RechargeOneByOne() => Rules.RechargeRows(_rechargeRows);

    [Benchmark, BenchmarkCategory("Recharge")]
    public void RechargeVectorLoop() => Rules.Recharge(_recharge);

    [Benchmark(Baseline = true), BenchmarkCategory("Rest")]
    public void RestOneByOne() => Rules.RestRows(_restRows);

    [Benchmark, BenchmarkCategory("Rest")]
    public void RestVectorLoop() => Rules.Rest(_rest);

    [Benchmark(Baseline = true), BenchmarkCategory("Mitigate")]
    public void MitigateOneByOne() => Rules.MitigateRows(_mitigateRows);

    [Benchmark, BenchmarkCategory("Mitigate")]
    public void MitigateVectorLoop() => Rules.Mitigate(_mitigate);

    [Benchmark(Baseline = true), BenchmarkCategory("Aim")]
    public void AimOneByOne() => Rules.AimRows(_aimRows);

    [Benchmark, BenchmarkCategory("Aim")]
    public void AimVectorLoop() => Rules.Aim(_aim);

    public record struct Position(float X, float Y) : IComponent;
    public record struct Velocity(float X, float Y) : IComponent;
    public record struct Health(float Value) : IComponent;

    /// <summary>Burns every third tick.</summary>
    public record struct Fire(int Tick, float Damage) : IComponent;

    public record struct Charge(float Value) : IComponent;
    public record struct Boost(float Amount) : IComponent;
    public record struct Stamina(short Value) : IComponent;
    public record struct Fighting(bool Value) : IComponent;
    public record struct Hit(int Raw) : IComponent;
    public record struct Armor(int Value) : IComponent;
    public record struct Damage(int Value) : IComponent;
    public record struct Offset(float X, float Y) : IComponent;
    public record struct Facing(float X, float Y) : IComponent;

    public partial struct Burned : ISingletonComponent
    {
        [Sum] public int Units;
    }

    /// <summary>
    /// Each rule once, called by two <c>[ForEach]</c> methods: the generator inlines it into the vector loop of the one
    /// and calls it per row in the other.
    /// </summary>
    public static class Rules
    {
        [ForEach(SimdMode = SimdMode.Require)]
        public static void Move(ref Position position, in Velocity velocity) => MoveOne(ref position, in velocity);

        [ForEach(SimdMode = SimdMode.Off)]
        public static void MoveRows(ref Position position, in Velocity velocity) => MoveOne(ref position, in velocity);

        private static void MoveOne(ref Position position, in Velocity velocity)
        {
            position.X += velocity.X * Dt;
            position.Y += velocity.Y * Dt;
        }

        [ForEach(SimdMode = SimdMode.Require)]
        public static void Burn(ref Health health, ref Fire fire, ref Reduce<Burned> burned)
        {
            if (++fire.Tick == 3)
            {
                fire.Tick = 0;
                health.Value = MathF.Max(health.Value - fire.Damage, 0f);
                burned.Value.Units++;
            }
            else
            {
                health.Value = MathF.Min(health.Value + 1f, 100f);
            }
        }

        [ForEach(SimdMode = SimdMode.Off)]
        public static void BurnRows(ref Health health, ref Fire fire, ref Reduce<Burned> burned) => Burn(ref health, ref fire, ref burned);

        [ForEach(SimdMode = SimdMode.Require)]
        public static void Recharge(ref Charge charge, ReadOnlyMaybe<Boost> boost)
        {
            float next = charge.Value + 1f + (boost.HasValue ? boost.Value.Amount : 0f);
            charge.Value = next > 100f ? next - 100f : next;
        }

        [ForEach(SimdMode = SimdMode.Off)]
        public static void RechargeRows(ref Charge charge, ReadOnlyMaybe<Boost> boost) => Recharge(ref charge, boost);

        [ForEach(SimdMode = SimdMode.Require)]
        public static void Rest(ref Stamina stamina, in Fighting fighting) => RestOne(ref stamina, in fighting);

        [ForEach(SimdMode = SimdMode.Off)]
        public static void RestRows(ref Stamina stamina, in Fighting fighting) => RestOne(ref stamina, in fighting);

        private static void RestOne(ref Stamina stamina, in Fighting fighting)
        {
            if (!fighting.Value) stamina.Value = stamina.Value < 100 ? (short)(stamina.Value + 1) : (short)0;
        }

        [ForEach(SimdMode = SimdMode.Require)]
        public static void Mitigate(in Hit hit, in Armor armor, ref Damage damage) => MitigateOne(in hit, in armor, ref damage);

        [ForEach(SimdMode = SimdMode.Off)]
        public static void MitigateRows(in Hit hit, in Armor armor, ref Damage damage) => MitigateOne(in hit, in armor, ref damage);

        private static void MitigateOne(in Hit hit, in Armor armor, ref Damage damage) => damage.Value = hit.Raw * 100 / (100 + armor.Value);

        [ForEach(SimdMode = SimdMode.Require)]
        public static void Aim(in Offset offset, ref Facing facing) => AimOne(in offset, ref facing);

        [ForEach(SimdMode = SimdMode.Off)]
        public static void AimRows(in Offset offset, ref Facing facing) => AimOne(in offset, ref facing);

        private static void AimOne(in Offset offset, ref Facing facing)
        {
            float length = MathF.Sqrt(offset.X * offset.X + offset.Y * offset.Y) + 1e-3f;
            facing.X = offset.X / length;
            facing.Y = offset.Y / length;
        }
    }
}
