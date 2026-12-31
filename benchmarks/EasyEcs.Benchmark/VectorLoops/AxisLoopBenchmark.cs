using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Rules of some fields of a component (D197), each against the method row by row. <c>Fall</c> moves a point by its velocity
/// with gravity and a ground on one of three axes, <c>FallWide</c> the same in doubles; <c>Settle</c> has a rule per axis, <c>Turn</c>
/// writes one of two fields and <c>Wrap</c> bounds it, which the gate leaves to the loop that splits them;
/// <c>Hurt</c> and <c>Hit</c> count integers down under conditions, the comparison's mask the number added.
/// </summary>
[MemoryDiagnoser]
public class AxisLoopBenchmark
{
    public record struct Spot(float X, float Y, float Z) : IComponent { public float X = X, Y = Y, Z = Z; }
    public record struct Speed(float X, float Y, float Z) : IComponent { public float X = X, Y = Y, Z = Z; }
    public record struct WideSpot(double X, double Y, double Z) : IComponent { public double X = X, Y = Y, Z = Z; }
    public record struct WideSpeed(double X, double Y, double Z) : IComponent { public double X = X, Y = Y, Z = Z; }
    public record struct Heading(float Angle, float Reach) : IComponent { public float Angle = Angle, Reach = Reach; }
    public record struct Shield(int Ticks) : IComponent { public int Ticks = Ticks; }
    public record struct Life(int Points) : IComponent { public int Points = Points; }

    [Params(10, 1_000, 10_000, 100_000)] public int Entities;

    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _world.Reserve<Spot, Speed, WideSpot, WideSpeed, Heading, Shield, Life>(Entities);
        var random = new System.Random(1);
        for (int i = 0; i < Entities; i++)
            _world.CreateEntity(new Spot(i, random.Next(100), -i), new Speed(1, random.Next(5), -1), new WideSpot(i, random.Next(100), -i),
                new WideSpeed(1, random.Next(5), -1), new Heading(random.Next(6), 1), new Shield(random.Next(1 << 28)), new Life(1 << 30));
    }

    [GlobalCleanup] public void Cleanup() => _world.Dispose();

    [Benchmark] public void FallScalar() => AxisPasses.FallScalar(_world);
    [Benchmark] public void FallGenerated() => AxisPasses.FallGenerated(_world);
    [Benchmark] public void FallWideScalar() => AxisPasses.FallWideScalar(_world);
    [Benchmark] public void FallWideGenerated() => AxisPasses.FallWideGenerated(_world);
    [Benchmark] public void SettleScalar() => AxisPasses.SettleScalar(_world);
    [Benchmark] public void SettleGenerated() => AxisPasses.SettleGenerated(_world);
    [Benchmark] public void TurnScalar() => AxisPasses.TurnScalar(_world);
    [Benchmark] public void TurnGenerated() => AxisPasses.TurnGenerated(_world);
    [Benchmark] public void WrapScalar() => AxisPasses.WrapScalar(_world);
    [Benchmark] public void WrapGenerated() => AxisPasses.WrapGenerated(_world);
    [Benchmark] public void HurtScalar() => AxisPasses.HurtScalar(_world);
    [Benchmark] public void HurtGenerated() => AxisPasses.HurtGenerated(_world);
    [Benchmark] public void HitScalar() => AxisPasses.HitScalar(_world);
    [Benchmark] public void HitGenerated() => AxisPasses.HitGenerated(_world);
}

public static class AxisPasses
{
    [ForEach(SimdMode = SimdMode.Off)]
    internal static void FallScalar(ref AxisLoopBenchmark.Spot p, ref AxisLoopBenchmark.Speed v) => Fall(ref p, ref v);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void FallGenerated(ref AxisLoopBenchmark.Spot p, ref AxisLoopBenchmark.Speed v) => Fall(ref p, ref v);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void FallWideScalar(ref AxisLoopBenchmark.WideSpot p, ref AxisLoopBenchmark.WideSpeed v) => FallWide(ref p, ref v);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void FallWideGenerated(ref AxisLoopBenchmark.WideSpot p, ref AxisLoopBenchmark.WideSpeed v) => FallWide(ref p, ref v);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void SettleScalar(ref AxisLoopBenchmark.Spot p) => Settle(ref p);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void SettleGenerated(ref AxisLoopBenchmark.Spot p) => Settle(ref p);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void TurnScalar(ref AxisLoopBenchmark.Heading h) => Turn(ref h);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void TurnGenerated(ref AxisLoopBenchmark.Heading h) => Turn(ref h);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void WrapScalar(ref AxisLoopBenchmark.Heading h) => Wrap(ref h);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void WrapGenerated(ref AxisLoopBenchmark.Heading h) => Wrap(ref h);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void HurtScalar(ref AxisLoopBenchmark.Shield s, ref AxisLoopBenchmark.Life l) => Hurt(ref s, ref l);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void HurtGenerated(ref AxisLoopBenchmark.Shield s, ref AxisLoopBenchmark.Life l) => Hurt(ref s, ref l);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void HitScalar(ref AxisLoopBenchmark.Shield s, ref AxisLoopBenchmark.Life l) => Hit(ref s, ref l);

    [ForEach(SimdMode = SimdMode.Require)]
    internal static void HitGenerated(ref AxisLoopBenchmark.Shield s, ref AxisLoopBenchmark.Life l) => Hit(ref s, ref l);

    private static void Fall(ref AxisLoopBenchmark.Spot p, ref AxisLoopBenchmark.Speed v)
    {
        v.Y -= 0.16f;
        p.X += v.X;
        p.Y += v.Y;
        p.Z += v.Z;
        if (p.Y < 0)
        {
            p.Y = 0;
            v.Y = 0;
        }
    }

    private static void FallWide(ref AxisLoopBenchmark.WideSpot p, ref AxisLoopBenchmark.WideSpeed v)
    {
        v.Y -= 0.16;
        p.X += v.X;
        p.Y += v.Y;
        p.Z += v.Z;
        if (p.Y < 0)
        {
            p.Y = 0;
            v.Y = 0;
        }
    }

    private static void Settle(ref AxisLoopBenchmark.Spot p)
    {
        p.X += 0.5f;
        p.Y -= 0.16f;
        p.Z += 0.5f;
        if (p.Y < 0) p.Y = 0;
    }

    private static void Turn(ref AxisLoopBenchmark.Heading h) => h.Angle += 0.25f;

    private static void Wrap(ref AxisLoopBenchmark.Heading h)
    {
        h.Angle += 0.25f;
        if (h.Angle > 6.25f) h.Angle -= 6.25f;
    }

    private static void Hurt(ref AxisLoopBenchmark.Shield s, ref AxisLoopBenchmark.Life l)
    {
        if (s.Ticks > 0) s.Ticks -= 1;
        else if (l.Points > 0) l.Points -= 1;
    }

    private static void Hit(ref AxisLoopBenchmark.Shield s, ref AxisLoopBenchmark.Life l)
    {
        if (s.Ticks > 0 && l.Points > 0) l.Points -= 1;
    }
}
