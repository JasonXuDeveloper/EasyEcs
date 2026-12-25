using System;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Maxima and minima kept by a comparison, <c>if (x &gt; r.Value.High) r.Value.High = x;</c>: a vector loop for integers of
/// every lane size, a total twice as wide, under another condition and over rows a filter tests. Each method against
/// its twin with SimdMode.Off.
/// </summary>
public partial class ExtremumLoopTests
{
    public record struct Tide(int Level) : IComponent, ITracked;
    public record struct Gust(ushort Knots) : IComponent;
    public record struct Foam(byte Height) : IComponent;
    public record struct Harbor(int Id) : IComponent;

    [Accumulate] public partial record struct TideRange([Max] int High, [Min] int Low, [Max] long Farthest) : ISingletonComponent;
    [Accumulate] public partial record struct GustPeak([Max] ushort Knots, [Min] ushort Calm) : ISingletonComponent;
    [Accumulate] public partial record struct FoamPeak([Max] byte Height, [Min] byte Flat) : ISingletonComponent;

    [EcsSystem]
    public ref struct PeaksByVector
    {
        [ForEach(SimdMode = SimdMode.Require)]
        static void Tides(in Tide tide, ref Reduce<TideRange> range)
        {
            if (tide.Level > range.Value.High) range.Value.High = tide.Level;
            if (range.Value.Low >= tide.Level) { range.Value.Low = tide.Level; }
            if (range.Value.Farthest < tide.Level) range.Value.Farthest = tide.Level;
        }

        [ForEach(SimdMode = SimdMode.Require), With<Harbor>, Changed<Tide>]
        static void Gusts(in Gust gust, ref Reduce<GustPeak> peak)
        {
            if (gust.Knots >= peak.Value.Knots) peak.Value.Knots = gust.Knots;
            if (gust.Knots > 100)
                if (gust.Knots < peak.Value.Calm) peak.Value.Calm = gust.Knots;
        }

        [ForEach(SimdMode = SimdMode.Require), With<Harbor>]
        static void Foams(in Foam foam, ref Reduce<FoamPeak> peak)
        {
            if (foam.Height > peak.Value.Height) peak.Value.Height = foam.Height;
            if (foam.Height < peak.Value.Flat) peak.Value.Flat = foam.Height;
        }
    }

    [EcsSystem]
    public ref struct PeaksByRow
    {
        [ForEach(SimdMode = SimdMode.Off)]
        static void Tides(in Tide tide, ref Reduce<TideRange> range)
        {
            if (tide.Level > range.Value.High) range.Value.High = tide.Level;
            if (range.Value.Low >= tide.Level) { range.Value.Low = tide.Level; }
            if (range.Value.Farthest < tide.Level) range.Value.Farthest = tide.Level;
        }

        [ForEach(SimdMode = SimdMode.Off), With<Harbor>, Changed<Tide>]
        static void Gusts(in Gust gust, ref Reduce<GustPeak> peak)
        {
            if (gust.Knots >= peak.Value.Knots) peak.Value.Knots = gust.Knots;
            if (gust.Knots > 100)
                if (gust.Knots < peak.Value.Calm) peak.Value.Calm = gust.Knots;
        }

        [ForEach(SimdMode = SimdMode.Off), With<Harbor>]
        static void Foams(in Foam foam, ref Reduce<FoamPeak> peak)
        {
            if (foam.Height > peak.Value.Height) peak.Value.Height = foam.Height;
            if (foam.Height < peak.Value.Flat) peak.Value.Flat = foam.Height;
        }
    }

    private static World Filled(int rows, int seed)
    {
        var world = new World();
        world.GetOrAddSingleton<TideRange>();
        world.GetOrAddSingleton<GustPeak>();
        world.GetOrAddSingleton<FoamPeak>();
        var random = new Random(seed);
        world.Reserve<Tide, Gust, Foam>(rows);
        for (int i = 0; i < rows; i++)
        {
            var e = world.CreateEntity(new Tide(random.Next(int.MinValue, int.MaxValue)),
                new Gust((ushort)random.Next(65536)), new Foam((byte)random.Next(20, 240)));
            if (random.Next(3) != 0) e.Set(new Harbor(i));
        }
        return world;
    }

    [Test]
    public void AComparedMaximumIsTheMethods([Values(0, 1, 15, 63, 64, 65, 129, 1000, 5003)] int rows, [Values(3, 4)] int seed)
    {
        using var vector = Filled(rows, seed);
        using var scalar = Filled(rows, seed);
        vector.AddSystem<PeaksByVector>();
        scalar.AddSystem<PeaksByRow>();
        for (int tick = 0; tick < 3; tick++)
        {
            vector.Update();
            scalar.Update();
            Assert.That(vector.GetSingleton<TideRange>(), Is.EqualTo(scalar.GetSingleton<TideRange>()));
            Assert.That(vector.GetSingleton<GustPeak>(), Is.EqualTo(scalar.GetSingleton<GustPeak>()));
            Assert.That(vector.GetSingleton<FoamPeak>(), Is.EqualTo(scalar.GetSingleton<FoamPeak>()));
        }
        if (rows > 100) Assert.That(vector.GetSingleton<TideRange>().High, Is.Positive);
    }
}
