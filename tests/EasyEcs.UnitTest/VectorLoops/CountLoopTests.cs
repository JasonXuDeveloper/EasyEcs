using System;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// LitTotals whose fields have another size than the loop's lanes (an int count over bool, byte or double rows, a long left
/// alone beside it): the rows are counted by the popcount of the mask. Each method against its twin with SimdMode.Off.
/// </summary>
public partial class CountLoopTests
{
    public partial record struct Lantern : IComponent { public bool On; }
    public partial record struct OilLevel : IComponent { public byte Value; }
    public partial record struct WickCharge : IComponent { public double Value; }
    public record struct FlameHeat(int Value) : IComponent, ITracked;
    public record struct GlassShield(int Value) : IComponent;

    [Accumulate, Sum]
    public partial record struct LitTotals : ISingletonComponent { public long Tick; public int Sent; public byte Low; public float Mass; }

    public record struct LitRunning : ISingletonComponent { public int Seen; public long Dark; }

    [EcsSystem]
    public ref struct Counting
    {
        [ForEach(SimdMode = SimdMode.Require), Changed<FlameHeat>]
        static void Light(ref Lantern lit, ref Reduce<LitTotals> totals)
        {
            if (lit.On) return;
            lit.On = true;
            totals.Value.Sent++;
        }

        [ForEach(SimdMode = SimdMode.Require), With<GlassShield>]
        static void Levels(ref OilLevel level, ref Reduce<LitTotals> totals)
        {
            totals.Value.Sent += level.Value > 100 ? 1 : 0;
            totals.Value.Tick++;                                              // every row
            if (level.Value < 50) totals.Value.Low += 1;
            level.Value++;
        }

        [ForEach(SimdMode = SimdMode.Require)]
        static void Drain(ref WickCharge charge, ref Reduce<LitTotals> totals)
        {
            charge.Value *= 0.5;
            if (charge.Value < 1.0) totals.Value.Sent++;
        }

#pragma warning disable EECS086 // the running total taken by ref is the form under test
        [ForEach(SimdMode = SimdMode.Require)]
        static void Run(in Lantern lit, ref LitRunning running)
        {
            running.Seen++;
            if (!lit.On) running.Dark++;
        }
#pragma warning restore EECS086
    }

    [EcsSystem]
    public ref struct CountingByRow
    {
        [ForEach(SimdMode = SimdMode.Off), Changed<FlameHeat>]
        static void Light(ref Lantern lit, ref Reduce<LitTotals> totals)
        {
            if (lit.On) return;
            lit.On = true;
            totals.Value.Sent++;
        }

        [ForEach(SimdMode = SimdMode.Off), With<GlassShield>]
        static void Levels(ref OilLevel level, ref Reduce<LitTotals> totals)
        {
            totals.Value.Sent += level.Value > 100 ? 1 : 0;
            totals.Value.Tick++;
            if (level.Value < 50) totals.Value.Low += 1;
            level.Value++;
        }

        [ForEach(SimdMode = SimdMode.Off)]
        static void Drain(ref WickCharge charge, ref Reduce<LitTotals> totals)
        {
            charge.Value *= 0.5;
            if (charge.Value < 1.0) totals.Value.Sent++;
        }

#pragma warning disable EECS086 // the running total taken by ref is the form under test
        [ForEach(SimdMode = SimdMode.Off)]
        static void Run(in Lantern lit, ref LitRunning running)
        {
            running.Seen++;
            if (!lit.On) running.Dark++;
        }
#pragma warning restore EECS086
    }

    private static (World World, Entity[] Rows) Filled(int rows)
    {
        var world = new World();
        world.GetOrAddSingleton<LitTotals>();
        world.GetOrAddSingleton<LitRunning>();
        var random = new Random(7);
        var entities = new Entity[rows];
        world.Reserve<Lantern, OilLevel, WickCharge, FlameHeat>(rows);
        for (int i = 0; i < rows; i++)
        {
            var e = entities[i] = world.CreateEntity(new Lantern { On = random.Next(3) == 0 }, new OilLevel { Value = (byte)random.Next(256) },
                new WickCharge { Value = random.NextDouble() * 8 }, new FlameHeat(i));
            if (random.Next(2) == 0) e.Set(new GlassShield(1));
        }
        return (world, entities);
    }

    [Test]
    public void RowsAreCountedAsTheMethodCountsThem([Values(0, 1, 15, 63, 64, 65, 129, 1000, 5003)] int rows)
    {
        var (vector, vectorRows) = Filled(rows);
        var (scalar, scalarRows) = Filled(rows);
        using var first = vector;
        using var second = scalar;
        vector.AddSystem<Counting>();
        scalar.AddSystem<CountingByRow>();
        var random = new Random(11);
        for (int tick = 0; tick < 5; tick++)
        {
            foreach (int i in Enumerable.Range(0, rows / 3).Select(_ => random.Next(rows)))
                foreach (var entities in new[] { vectorRows, scalarRows })
                {
                    entities[i].Set(new FlameHeat(tick));
                    entities[i].Set(new Lantern());
                }
            vector.Update();
            scalar.Update();
            Assert.That(vector.GetSingleton<LitTotals>(), Is.EqualTo(scalar.GetSingleton<LitTotals>()), $"tick {tick}");
            Assert.That(vector.GetSingleton<LitRunning>(), Is.EqualTo(scalar.GetSingleton<LitRunning>()), $"tick {tick}");
        }
        for (int i = 0; i < rows; i++)
        {
            Assert.That(vectorRows[i].Get<Lantern>(), Is.EqualTo(scalarRows[i].Get<Lantern>()), $"row {i}");
            Assert.That(vectorRows[i].Get<OilLevel>(), Is.EqualTo(scalarRows[i].Get<OilLevel>()), $"row {i}");
        }
        if (rows > 100) Assert.That(vector.GetSingleton<LitTotals>().Sent, Is.Positive);
    }
}
