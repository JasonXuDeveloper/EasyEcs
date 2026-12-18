using System;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using EasyEcs.Benchmark.Locality;

namespace EasyEcs.Benchmark;

/// <summary>
/// <see cref="Crowd"/>'s sum over three axes (<see cref="Swarm"/>: a flock, a school, drones): every row sums a push from
/// each neighbor within the cutoff as the generated pair method, its tables ordered by the key of the position over
/// three axes. Each tick the rows step along their velocity (forth, then back), the world updates (the ordered tables'
/// cadence: a sort every 10 updates, so the keys of every row are paid twice in the 20 ticks of an invocation) and the
/// pass runs: the vector loop (Generated), one pair at a time (GeneratedRows), writing both sides of each unordered pair
/// once (GeneratedBoth). Keys: the re-sort of a sorted table alone, a key per row and the check that they are in order.
/// Setup checks every pass against the double-precision reference.
/// </summary>
[MemoryDiagnoser, IsaColumn]
public class Pairs3DBenchmark
{
    private const int Ticks = 20;

    [Params(10_000, 100_000)] public int Entities;
    [Params(Density.Crowd, Density.Sparse)] public Density Density;

    private World _world;
    private int _tick;

    [GlobalSetup]
    public void Setup()
    {
        Isa.Print();
        _world = Swarm.Create(Entities, Density);
        Check(nameof(Generated), static w => Swarm.Separate(w));
        Check(nameof(GeneratedRows), static w => Swarm.SeparateRows(w));
        Check(nameof(GeneratedBoth), static w => Swarm.SeparateBoth(w));
    }

    private void Check(string name, Action<World> pass)
    {
        for (int t = 0; t < Ticks; t++) Tick(pass);
        int at = Swarm.FirstMismatch(_world);
        if (at >= 0) throw new InvalidOperationException($"{name} differs from the reference at row {at}");
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    /// <summary>Step the swarm (forth for half the ticks, then back), update (the cadence's sorts), run the pass.</summary>
    private void Tick(Action<World> pass)
    {
        if (_tick++ % Ticks >= Ticks / 2) Swarm.StepBack(_world);
        else Swarm.StepForward(_world);
        _world.Update();
        Swarm.Reset(_world);
        pass(_world);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Ticks)]
    public void Generated()
    {
        for (int t = 0; t < Ticks; t++) Tick(static w => Swarm.Separate(w));
    }

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void GeneratedRows()
    {
        for (int t = 0; t < Ticks; t++) Tick(static w => Swarm.SeparateRows(w));
    }

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void GeneratedBoth()
    {
        for (int t = 0; t < Ticks; t++) Tick(static w => Swarm.SeparateBoth(w));
    }

    /// <summary>The sort of a table already in order: every row's key and the check, no row moved.</summary>
    [Benchmark]
    public void Keys() => _world.SortRows<Swarm.Position>();
}

/// <summary>
/// The pair question of <see cref="Crowd"/> over three axes: uniform positions in a cube sized so a row has 24 (a crowd)
/// or 2 (sparse) neighbors within the cutoff on average, velocities in [-1, 1], the same term per pair with a third axis.
/// </summary>
public static class Swarm
{
    public record struct Position(float X, float Y, float Z) : IComponent;
    public record struct Velocity(float X, float Y, float Z) : IComponent;
    public record struct Push(float X, float Y, float Z) : IComponent;

    /// <summary>A swarm of <paramref name="entities"/> in a cube sized for <paramref name="density"/>.</summary>
    public static World Create(int entities, Density density, int seed = 42)
    {
        float neighbors = density == Density.Crowd ? 24 : 2;
        float extent = MathF.Cbrt(entities * 4 / 3f * MathF.PI * Crowd.Range2 * Crowd.Range / neighbors);
        var world = new World(new WorldOptions { InitialEntityCapacity = entities + 16 });
        var all = new Entity[entities];
        world.CreateEntities(all, new Position(), new Velocity(), new Push());
        var random = new Random(seed);
        foreach (var item in world.Query<Position, Velocity>())
        {
            item.Component1 = new Position(random.NextSingle() * extent, random.NextSingle() * extent, random.NextSingle() * extent);
            item.Component2 = new Velocity(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
        }

        return world;
    }

    [ForEach]
    public static void StepForward(ref Position p, in Velocity v) =>
        p = new Position(p.X + v.X * CrowdPairs.Step, p.Y + v.Y * CrowdPairs.Step, p.Z + v.Z * CrowdPairs.Step);

    [ForEach]
    public static void StepBack(ref Position p, in Velocity v) =>
        p = new Position(p.X - v.X * CrowdPairs.Step, p.Y - v.Y * CrowdPairs.Step, p.Z - v.Z * CrowdPairs.Step);

    [ForEach]
    public static void Reset(ref Push push) => push = default;

    [ForEach]
    public static void Separate(in Position p, in Velocity v, ref Push push, [Neighbor] in Position q, [Neighbor] in Velocity u)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, d2 = dx * dx + dy * dy + dz * dz;
        if (d2 >= Crowd.Range2 || d2 == 0) return;
        float w = Crowd.Range2 - d2;
        push.X += w * (dx + Crowd.Drag * (u.X - v.X));
        push.Y += w * (dy + Crowd.Drag * (u.Y - v.Y));
        push.Z += w * (dz + Crowd.Drag * (u.Z - v.Z));
    }

    /// <summary><see cref="Separate"/> taking the neighbor's entity: one pair at a time.</summary>
    [ForEach]
    public static void SeparateRows(in Position p, in Velocity v, ref Push push, [Neighbor] in Position q, [Neighbor] in Velocity u,
        [Neighbor] Entity other)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, d2 = dx * dx + dy * dy + dz * dz;
        if (d2 >= Crowd.Range2 || d2 == 0 || other.Id.Index < 0) return;
        float w = Crowd.Range2 - d2;
        push.X += w * (dx + Crowd.Drag * (u.X - v.X));
        push.Y += w * (dy + Crowd.Drag * (u.Y - v.Y));
        push.Z += w * (dz + Crowd.Drag * (u.Z - v.Z));
    }

    /// <summary><see cref="Separate"/> writing both sides, each unordered pair once.</summary>
    [ForEach]
    public static void SeparateBoth(in Position p, in Velocity v, ref Push push, [Neighbor] in Position q, [Neighbor] in Velocity u,
        [Neighbor] ref Push back)
    {
        float dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, d2 = dx * dx + dy * dy + dz * dz;
        if (d2 >= Crowd.Range2 || d2 == 0) return;
        float w = Crowd.Range2 - d2;
        float x = w * (dx + Crowd.Drag * (u.X - v.X)), y = w * (dy + Crowd.Drag * (u.Y - v.Y)), z = w * (dz + Crowd.Drag * (u.Z - v.Z));
        push.X += x;
        push.Y += y;
        push.Z += z;
        back.X -= x;
        back.Y -= y;
        back.Z -= z;
    }

    /// <summary>
    /// The first row whose push differs from the sum in double over every pair the float test selects by more than
    /// 1e-5 * (1 + the sum of the terms' magnitudes), or -1. Cells of the cutoff: O(n * 27 neighbors' cells), a check.
    /// </summary>
    public static int FirstMismatch(World world)
    {
        var rows = new List<(Position P, Velocity V, Push Push)>();
        foreach (var item in world.Query<Position, Velocity, Push>()) rows.Add((item.Component1, item.Component2, item.Component3));
        var cells = new Dictionary<(int, int, int), List<int>>();
        for (int i = 0; i < rows.Count; i++)
        {
            var key = Cell(rows[i].P);
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
            list.Add(i);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var (p, v, push) = rows[i];
            var (cx, cy, cz) = Cell(p);
            double sx = 0, sy = 0, sz = 0, magnitude = 0;
            for (int gx = cx - 1; gx <= cx + 1; gx++)
            for (int gy = cy - 1; gy <= cy + 1; gy++)
            for (int gz = cz - 1; gz <= cz + 1; gz++)
            {
                if (!cells.TryGetValue((gx, gy, gz), out var list)) continue;
                foreach (int j in list)
                {
                    var (q, u, _) = rows[j];
                    float dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 >= Crowd.Range2 || d2 == 0) continue;
                    double w = Crowd.Range2 - d2;
                    double x = w * (dx + Crowd.Drag * ((double)u.X - v.X)), y = w * (dy + Crowd.Drag * ((double)u.Y - v.Y));
                    double z = w * (dz + Crowd.Drag * ((double)u.Z - v.Z));
                    sx += x;
                    sy += y;
                    sz += z;
                    magnitude += Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
                }
            }

            double tolerance = 1e-5 * (1 + magnitude);
            if (Math.Abs(push.X - sx) > tolerance || Math.Abs(push.Y - sy) > tolerance || Math.Abs(push.Z - sz) > tolerance) return i;
        }

        return -1;
    }

    private static (int, int, int) Cell(Position p) =>
        ((int)MathF.Floor(p.X / Crowd.Range), (int)MathF.Floor(p.Y / Crowd.Range), (int)MathF.Floor(p.Z / Crowd.Range));
}
