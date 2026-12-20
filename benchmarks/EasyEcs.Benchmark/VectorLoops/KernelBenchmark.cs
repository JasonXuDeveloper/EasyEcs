using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// A [ForEach] method written for one row, over components of one float each: as the per-row loop (<c>Scalar</c>, the
/// job the generator wrote before it vectorized such methods: RyuJIT does not vectorize loops itself), as a batch method
/// written by hand with <c>Vector&lt;float&gt;</c> (<c>HandWritten</c>) and with <c>Vector512&lt;float&gt;</c>
/// (<c>HandWritten512</c>, the widest the hardware may have), and as the generator's vector loop of the same per-row
/// method (<c>Generated</c>, Kernel.cs). <c>Step</c> computes (a clamp, a branch on random data; <c>StepHelpers</c> is the
/// same method written through helpers it calls, inlined into its vector loop: Kernel.Inlining.cs); <c>Integrate</c> and
/// <c>Count</c> stream memory (one float multiply-add, one int increment per row; <c>Haul</c> is Integrate with a
/// singleton's value among its arithmetic, a uniform of the run, and <c>HolesHaul</c> the same over masked words); <c>Expire</c> is a timer (<c>--</c> as the
/// value tested), <c>Survey</c> running totals kept in a singleton taken by ref, <c>SteerTable</c> a singleton's table of
/// eight waypoints read at the row's index (BattleServer's Steer: a permute per field) and <c>Aim</c> / <c>Bearing</c> /
/// <c>Sway</c> math with no vector form called once per lane (an Atan2 alone, which the gate keeps as written and
/// <c>AimForced</c> opens; an Atan2 among a direction's arithmetic; a Sin without FloatMode.Fast), each against its twin with
/// SimdMode.Off. <c>Move2</c> / <c>Move3</c> /
/// <c>Move4</c> (a position of 2, 3 or 4 floats moved by a velocity: each field alike, a flat loop over the columns' lanes;
/// <c>Move2HandCast</c> is the same by hand, the columns cast to floats; <c>Push</c> is Move2 assigned whole, <c>Move2Gaps</c>
/// Move2 over a table whose every third row lacks the velocity: masked words, which split the fields; <c>Move3Gaps</c> the
/// same for Move3, the masked job the runner inlines only below the JIT's 32 IL locals), <c>Seek</c> (3 floats: a direction, its length, a
/// division) and <c>Travel</c> (3 doubles) take components of several fields, which the vector loop splits into one
/// vector per field (Interleaved), in a world of their own. <c>Clamp</c> (Math.Clamp by a singleton's bounds, checked
/// per vector), <c>Quantize</c> (float to int and back) and <c>Gate</c> (bool locals joined by &amp;&amp;, || and !, a
/// pattern) are the calls, conversions and masks a vector loop takes. <c>Tally</c> (an int count, sum, Min and Max) and
/// <c>Energy</c> (a float sum, FloatMode.Fast) and <c>Spread</c> (a float Min and Max) reduce into a singleton: one
/// accumulator per lane, folded in lane order (the floats' two per lane, a chain each, in the loop over whole vectors);
/// <c>Cycle</c> writes heat on both branches and counts one, over whole vectors and over <c>_holes</c> (masked words).
/// <c>Ratio</c> divides ints by constants (8: shifts, 7: doubles) and a float by 2 (a product), <c>Share</c> by a divisor
/// per row (doubles), and <c>Grade</c> switches over that divisor (a switch expression with a guard, a switch statement),
/// over <c>_ratios</c>.
/// <c>Wealth</c> sums the int column into a long and <c>Accrue</c> adds it to a column of longs: lanes of two sizes, each
/// long a pair of vectors per step (Kernel.Pairs.cs).
/// <c>Optional</c> takes a <c>Maybe&lt;Mass&gt;</c> over <c>_holes</c> (a lane mask of the rows that have it).
/// <c>Hurt</c> / <c>HurtHot</c> have a
/// cold branch (a call when a health reaches 0) that no row / one row in a hundred takes. <c>MoveVector</c> is the Godot sample's move (a
/// component of one Vector2 assigned whole: a flat loop). <c>Steer</c> uses 3 of the 12 fields of a wide component (permutes
/// gather them into lanes and back on AVX-512, NEON table lookups on ARM64, the other 9 kept as loaded); <c>Glide</c> the
/// float of a component of mixed types (3 words a row); <c>Dive</c> (heavy math: a square root, a division) and <c>Ledger</c>
/// (light) 3 and 2 of a wide component's 8 eight-byte words (doubles, longs). Dive takes AVX2's permutes too; Steer, Glide
/// and Ledger run rows there, and Ledger on AVX-512 as well. <c>Brake</c> uses 2 of the 8 floats of a wide component under
/// light math, a shape ARM64's gate refuses (table lookups against too few operations at 4 rows a vector):
/// <c>BrakeForced</c> is the same method with SimdMode.Require, every form forced open (owner-m4.md 4). <c>Brighten</c> runs on byte lanes (a saturating sum and a wrapping one, 64 rows per Vector512);
/// <c>BrightenHoles</c> / <c>GradeHoles</c> run Brighten / Grade over masked words (every third row's read component removed in place);
/// <c>TallyHoles</c> / <c>SpreadHoles</c> run the reductions Tally / Spread over them (<c>_tickHoles</c>).
/// <c>Wave</c> calls Sin and Exp per row (FloatMode.Fast: .NET's vector forms). <c>StepParallel</c> / <c>SeekParallel</c> run
/// <c>Step</c> / <c>Seek</c> on several threads, the per-row parallel job against the vector loop in each chunk. <c>Holes</c> / <c>Halves</c> run <c>Step</c> over
/// a table where every third row / a random half of the rows lacks <c>Mass</c> (<c>RigHoles</c>: Brake's math over a wide
/// component's rows, every third without <c>Mass</c>) (removed in place): rows the vector loop
/// leaves out (a lane mask per word of 64 rows). 0 bytes either way.
/// </summary>
[MemoryDiagnoser, IsaColumn]
public partial class KernelBenchmark
{
    [Params(1_000, 100_000)] public int Entities;

    private World _world, _ratios, _fields, _fragments, _gaps, _holes, _halves, _pixels, _pixelHoles, _ratioHoles, _vectors, _calm, _hot, _craft, _ledger, _rigs, _steer, _tickHoles;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _world.SetPull(0.75f);
        _world.SetWindow(-40f, 120f);
        _world.AddSingleton<Census>();
        _world.Reserve<Heat, Speed, Mass, Ticks>(Entities);
        var random = new Random(1);
        for (int i = 0; i < Entities; i++)
            _world.CreateEntity(new Heat { Value = (float)random.NextDouble() * 200 - 50 },
                new Speed { Value = (float)random.NextDouble() * 20 - 10 }, new Mass { Value = (float)random.NextDouble() * 5 },
                new Ticks { Value = i });

        _ledger = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _ledger.Reserve<Ticks, Balance>(Entities);
        for (int i = 0; i < Entities; i++)
            _ledger.CreateEntity(new Ticks { Value = random.Next(int.MinValue, int.MaxValue) }, new Balance { Value = random.NextInt64() });

        _ratios = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _ratios.Reserve<Ticks, Den, Heat>(Entities);
        for (int i = 0; i < Entities; i++)
            _ratios.CreateEntity(new Ticks { Value = random.Next(-1_000_000, 1_000_000) }, new Den { Value = random.Next(1, 100) * (random.Next(2) * 2 - 1) },
                new Heat { Value = (float)random.NextDouble() * 200 - 50 });

        // Grade and Brighten over masked words: every third row's read component removed in place
        _ratioHoles = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _ratioHoles.Reserve<Ticks, Den, Heat>(Entities);
        for (int i = 0; i < Entities; i++)
        {
            var row = _ratioHoles.CreateEntity(new Ticks { Value = random.Next(-1_000_000, 1_000_000) }, new Den { Value = random.Next(1, 100) * (random.Next(2) * 2 - 1) },
                new Heat { Value = (float)random.NextDouble() * 200 - 50 });
            if (i % 3 == 0) row.Remove<Den>();
        }

        // Tally and Spread over masked words: every third row lacks Ticks, every third from the second lacks Heat
        _tickHoles = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _tickHoles.Reserve<Ticks, Heat>(Entities);
        var draws = new Random(3); // its own stream: the worlds after it keep their values
        for (int i = 0; i < Entities; i++)
        {
            var row = _tickHoles.CreateEntity(new Ticks { Value = draws.Next(-1_000_000, 1_000_000) }, new Heat { Value = (float)draws.NextDouble() * 200 - 50 });
            if (i % 3 == 0) row.Remove<Ticks>();
            else if (i % 3 == 1) row.Remove<Heat>();
        }

        _holes = Holes(Entities, i => i % 3 == 0);
        _fragments = Fragments();
        _gaps = Gaps(Entities);
        _halves = Holes(Entities, i => random.Next(2) == 0);

        _rigs = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _rigs.Reserve<Rig, Mass>(Entities);
        for (int i = 0; i < Entities; i++)
        {
            var rig = _rigs.CreateEntity(new Rig { X = (float)random.NextDouble(), P = (float)random.NextDouble() - 0.5f, Q = (float)random.NextDouble() * 4, A1 = i },
                new Mass { Value = (float)random.NextDouble() * 5 });
            if (i % 3 == 0) rig.Remove<Mass>();
        }

        _steer = new World(new WorldOptions { InitialEntityCapacity = Entities });
        ref var route = ref _steer.GetOrAddRoute8();
        for (int k = 0; k < 8; k++) route.Points[k] = new Waypoint(k * 40 - 160, (k * 37 % 11) * 20 - 100);
        _steer.Reserve<Spot, Leg, Heading, Facing>(Entities);
        for (int i = 0; i < Entities; i++)
            _steer.CreateEntity(new Spot((float)random.NextDouble() * 400 - 200, (float)random.NextDouble() * 400 - 200), new Leg(random.Next(8)),
                new Heading((float)random.NextDouble() * 2 - 1, (float)random.NextDouble() * 2 - 1), new Facing());

        _pixels = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _pixels.Reserve<Lum, Glow>(Entities);
        for (int i = 0; i < Entities; i++)
            _pixels.CreateEntity(new Lum { V = (byte)random.Next(256) }, new Glow { V = (byte)random.Next(256) });

        _pixelHoles = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _pixelHoles.Reserve<Lum, Glow>(Entities);
        for (int i = 0; i < Entities; i++)
        {
            var pixel = _pixelHoles.CreateEntity(new Lum { V = (byte)random.Next(256) }, new Glow { V = (byte)random.Next(256) });
            if (i % 3 == 0) pixel.Remove<Glow>();
        }

        _calm = Wounded(Entities, 0);
        _hot = Wounded(Entities, 0.01);

        _vectors = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _vectors.SetPull(1f / 60);
        _vectors.Reserve<Pos2D, Vel2D>(Entities);
        for (int i = 0; i < Entities; i++)
            _vectors.CreateEntity(new Pos2D(new Vector2((float)random.NextDouble(), (float)random.NextDouble())),
                new Vel2D(new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f)));

        _craft = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _craft.SetPull(1f / 60);
        _craft.Reserve<Craft>(Entities);
        for (int i = 0; i < Entities; i++)
            _craft.CreateEntity(new Craft { X = (float)random.NextDouble(), VX = (float)random.NextDouble() - 0.5f, VY = (float)random.NextDouble() - 0.5f, Fuel = i });
        _craft.Reserve<Walker>(Entities);
        for (int i = 0; i < Entities; i++)
            _craft.CreateEntity(new Walker { Speed = (float)random.NextDouble() * 4, Alive = true, Team = (byte)i, Rank = (short)i, Hp = i });
        _craft.Reserve<Probe>(Entities);
        for (int i = 0; i < Entities; i++)
            _craft.CreateEntity(new Probe { X = random.NextDouble(), Id = i, P = random.NextDouble() - 0.5, Tag = i * 7, Q = random.NextDouble() * 4 });
        _craft.Reserve<Rig>(Entities);
        for (int i = 0; i < Entities; i++)
            _craft.CreateEntity(new Rig { X = (float)random.NextDouble(), P = (float)random.NextDouble() - 0.5f, Q = (float)random.NextDouble() * 4, A1 = i });

        _fields = new World(new WorldOptions { InitialEntityCapacity = Entities });
        _fields.Reserve<P2, V2, P3, V3, P4, V4, D3>(Entities);
        float F() => (float)random.NextDouble() * 10 - 5;
        for (int i = 0; i < Entities; i++)
            _fields.CreateEntity(new P2 { X = F(), Y = F() }, new V2 { X = F(), Y = F() }, new P3 { X = F(), Y = F(), Z = F() },
                new V3 { X = F(), Y = F(), Z = F() }, new P4 { X = F(), Y = F(), Z = F(), W = F() }, new V4 { X = F(), Y = F(), Z = F(), W = F() },
                new D3 { X = F(), Y = F(), Z = F() });
    }

    /// <summary>
    /// A fragmented world: 1,000 tables of 5 to 20 rows (Heat, Speed, P2, V2, P3, V3 and the tags of the table's number),
    /// so most rows are a run's last rows, after its last whole vector.
    /// </summary>
    private static World Fragments()
    {
        var world = new World();
        var random = new Random(5);
        float F() => (float)random.NextDouble() * 10 - 5;
        for (int table = 0; table < 1000; table++)
        {
            world.Reserve<Heat, Speed, P2, V2, P3, V3>(5 + table % 16);
            for (int row = 0; row < 5 + table % 16; row++)
            {
                var e = world.CreateEntity(new Heat { Value = F() }, new Speed { Value = F() }, new P2 { X = F(), Y = F() }, new V2 { X = F(), Y = F() },
                    new P3 { X = F(), Y = F(), Z = F() }, new V3 { X = F(), Y = F(), Z = F() });
                if ((table & 1) != 0) e.Set(new Tag0());
                if ((table & 2) != 0) e.Set(new Tag1());
                if ((table & 4) != 0) e.Set(new Tag2());
                if ((table & 8) != 0) e.Set(new Tag3());
                if ((table & 16) != 0) e.Set(new Tag4());
                if ((table & 32) != 0) e.Set(new Tag5());
                if ((table & 64) != 0) e.Set(new Tag6());
                if ((table & 128) != 0) e.Set(new Tag7());
                if ((table & 256) != 0) e.Set(new Tag8());
                if ((table & 512) != 0) e.Set(new Tag9());
            }
        }

        return world;
    }

    public struct Tag0 : IComponent;
    public struct Tag1 : IComponent;
    public struct Tag2 : IComponent;
    public struct Tag3 : IComponent;
    public struct Tag4 : IComponent;
    public struct Tag5 : IComponent;
    public struct Tag6 : IComponent;
    public struct Tag7 : IComponent;
    public struct Tag8 : IComponent;
    public struct Tag9 : IComponent;

    /// <summary>A world of P2 and V2 whose every third row lacks V2 (in place: a presence bit), so every word of rows is masked.</summary>
    private static World Gaps(int entities)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = entities });
        world.Reserve<P2, V2>(entities);
        world.Reserve<P3, V3>(entities);
        var random = new Random(4);
        float F() => (float)random.NextDouble() * 10 - 5;
        for (int i = 0; i < entities; i++)
        {
            var entity = world.CreateEntity(new P2 { X = F(), Y = F() }, new V2 { X = F(), Y = F() });
            if (i % 3 == 0) entity.Remove<V2>();
            var moved = world.CreateEntity(new P3 { X = F(), Y = F(), Z = F() }, new V3 { X = F(), Y = F(), Z = F() });
            if (i % 3 == 0) moved.Remove<V3>();
        }

        return world;
    }

    /// <summary>Healths that take no damage, a share <paramref name="rate"/> of them at 0: those take the cold branch every pass.</summary>
    private static World Wounded(int entities, double rate)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = entities });
        world.Reserve<Heat, Speed>(entities);
        var random = new Random(3);
        for (int i = 0; i < entities; i++)
            world.CreateEntity(new Heat { Value = random.NextDouble() < rate ? 0 : 100 }, new Speed());
        return world;
    }

    /// <summary>A world of Heat, Speed and Mass whose rows in <paramref name="hole"/> lose Mass (in place: a presence bit).</summary>
    private static World Holes(int entities, Func<int, bool> hole)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = entities });
        world.SetPull(0.75f);
        world.Reserve<Heat, Speed, Mass>(entities);
        var random = new Random(2);
        for (int i = 0; i < entities; i++)
        {
            var entity = world.CreateEntity(new Heat { Value = (float)random.NextDouble() * 200 - 50 },
                new Speed { Value = (float)random.NextDouble() * 20 - 10 }, new Mass { Value = (float)random.NextDouble() * 5 });
            if (hole(i)) entity.Remove<Mass>();
        }

        return world;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world.Dispose();
        _fields.Dispose();
        _gaps.Dispose();
        _holes.Dispose();
        _halves.Dispose();
        _rigs.Dispose();
        _pixels.Dispose();
        _pixelHoles.Dispose();
        _ratioHoles.Dispose();
        _vectors.Dispose();
        _craft.Dispose();
        _calm.Dispose();
        _hot.Dispose();
        _ledger.Dispose();
        _steer.Dispose();
        _tickHoles.Dispose();
    }

    [Benchmark(Baseline = true)]
    public void StepScalar()
    {
        var job = new StepRows { Pull = _world.Pull };
        _world.ForEach<Heat, Speed, Mass, StepRows>(ref job);
    }

    [Benchmark]
    public void StepHandWritten() => Kernels.StepBatch(_world);

    [Benchmark]
    public void StepHandWritten512() => Kernels.StepBatch512(_world);

    [Benchmark]
    public void StepGenerated() => Kernels.Step(_world);

    // Step written through the user's own helpers: inlined into the vector loop, it must cost what StepGenerated does.
    [Benchmark]
    public void StepHelpers() => Kernels.StepHelpers(_world);

    // Integer division: by constants (shifts for 8, doubles for 7) and by a divisor per row (doubles, its 0 lanes guarded).
    [Benchmark]
    public void RatioScalar()
    {
        var job = new RatioRows();
        _ratios.ForEach<Ticks, Den, Heat, RatioRows>(ref job);
    }

    [Benchmark]
    public void RatioGenerated() => Kernels.Ratio(_ratios);

    [Benchmark]
    public void ShareScalar()
    {
        var job = new ShareRows();
        _ratios.ForEach<Ticks, Den, ShareRows>(ref job);
    }

    [Benchmark]
    public void ShareGenerated() => Kernels.Share(_ratios);

    // Switches over a divisor per row (random signs and sizes): each arm a mask, the first that matches wins.
    [Benchmark]
    public void GradeScalar()
    {
        var job = new GradeRows();
        _ratios.ForEach<Ticks, Den, Heat, GradeRows>(ref job);
    }

    [Benchmark]
    public void GradeGenerated() => Kernels.Grade(_ratios);

    [Benchmark]
    public void GradeHolesScalar()
    {
        var job = new GradeRows();
        _ratioHoles.ForEach<Ticks, Den, Heat, GradeRows>(ref job);
    }

    [Benchmark]
    public void GradeHolesGenerated() => Kernels.Grade(_ratioHoles);

    [Benchmark]
    public void HolesScalar()
    {
        var job = new StepRows { Pull = _holes.Pull };
        _holes.ForEach<Heat, Speed, Mass, StepRows>(ref job);
    }

    [Benchmark]
    public void HolesGenerated() => Kernels.Step(_holes);

    [Benchmark]
    public void RigHolesScalar()
    {
        var job = new RigHolesRows();
        _rigs.ForEach<Rig, Mass, RigHolesRows>(ref job);
    }

    [Benchmark]
    public void RigHolesGenerated() => Kernels.RigHoles(_rigs);

    [Benchmark]
    public void HalvesScalar()
    {
        var job = new StepRows { Pull = _halves.Pull };
        _halves.ForEach<Heat, Speed, Mass, StepRows>(ref job);
    }

    [Benchmark]
    public void HalvesGenerated() => Kernels.Step(_halves);

    [Benchmark]
    public void IntegrateScalar()
    {
        var job = new IntegrateRows();
        _world.ForEach<Heat, Speed, IntegrateRows>(ref job);
    }

    [Benchmark]
    public void IntegrateHandWritten() => Kernels.IntegrateBatch(_world);

    [Benchmark]
    public void IntegrateGenerated() => Kernels.Integrate(_world);

    // Integrate with a singleton's value among its arithmetic (a uniform of the run), over every row and over _holes
    // (masked words): the lane kernel's walk broadcasts it before its loop.
    [Benchmark]
    public void HaulScalar() => Kernels.HaulRows(_world);

    [Benchmark]
    public void HaulGenerated() => Kernels.Haul(_world);

    [Benchmark]
    public void HolesHaulScalar() => Kernels.HaulRows(_holes);

    [Benchmark]
    public void HolesHaulGenerated() => Kernels.Haul(_holes);

    [Benchmark]
    public void CountScalar()
    {
        var job = new CountRows();
        _world.ForEach<Ticks, CountRows>(ref job);
    }

    [Benchmark]
    public void CountGenerated() => Kernels.Count(_world);

    [Benchmark]
    public void Move2Scalar()
    {
        var job = new Move2Rows();
        _fields.ForEach<P2, V2, Move2Rows>(ref job);
    }

    [Benchmark]
    public void Move2Generated() => Kernels.Move2(_fields);

    [Benchmark]
    public void Move2HandCast() => Kernels.Move2Cast(_fields);

    // Move2 written as a whole assignment (new P2 { X = ..., Y = ... }), and over a table whose words are masked.
    [Benchmark]
    public void PushGenerated() => Kernels.Push(_fields);

    [Benchmark]
    public void Move2GapsScalar()
    {
        var job = new Move2Rows();
        _gaps.ForEach<P2, V2, Move2Rows>(ref job);
    }

    [Benchmark]
    public void Move2GapsGenerated() => Kernels.Move2(_gaps);

    [Benchmark]
    public void Move3GapsScalar()
    {
        var job = new Move3Rows();
        _gaps.ForEach<P3, V3, Move3Rows>(ref job);
    }

    [Benchmark]
    public void Move3GapsGenerated() => Kernels.Move3(_gaps);

    [Benchmark]
    public void Move3Scalar()
    {
        var job = new Move3Rows();
        _fields.ForEach<P3, V3, Move3Rows>(ref job);
    }

    [Benchmark]
    public void Move3Generated() => Kernels.Move3(_fields);

    // The fragmented world (its own size, whatever Entities says): one float, three floats split, two floats flat.
    [Benchmark]
    public void FragmentsIntegrateScalar()
    {
        var job = new IntegrateRows();
        _fragments.ForEach<Heat, Speed, IntegrateRows>(ref job);
    }

    [Benchmark]
    public void FragmentsIntegrateGenerated() => Kernels.Integrate(_fragments);

    [Benchmark]
    public void FragmentsMove3Generated() => Kernels.Move3(_fragments);

    [Benchmark]
    public void FragmentsMove2Generated() => Kernels.Move2(_fragments);

    [Benchmark]
    public void Move4Scalar()
    {
        var job = new Move4Rows();
        _fields.ForEach<P4, V4, Move4Rows>(ref job);
    }

    [Benchmark]
    public void Move4Generated() => Kernels.Move4(_fields);

    [Benchmark]
    public void SeekScalar()
    {
        var job = new SeekRows();
        _fields.ForEach<P3, V3, SeekRows>(ref job);
    }

    [Benchmark]
    public void SeekGenerated() => Kernels.Seek(_fields);

    [Benchmark]
    public void TravelScalar()
    {
        var job = new TravelRows();
        _fields.ForEach<D3, TravelRows>(ref job);
    }

    [Benchmark]
    public void TravelGenerated() => Kernels.Travel(_fields);

    [Benchmark]
    public void ClampScalar()
    {
        var job = new ClampRows { Window = _world.Window };
        _world.ForEach<Heat, Speed, ClampRows>(ref job);
    }

    [Benchmark]
    public void ClampGenerated() => Kernels.Clamp(_world);

    [Benchmark]
    public void QuantizeScalar()
    {
        var job = new QuantizeRows();
        _world.ForEach<Heat, Ticks, QuantizeRows>(ref job);
    }

    [Benchmark]
    public void QuantizeGenerated() => Kernels.Quantize(_world);

    [Benchmark]
    public void GateScalar()
    {
        var job = new GateRows();
        _world.ForEach<Heat, Speed, Mass, GateRows>(ref job);
    }

    [Benchmark]
    public void GateGenerated() => Kernels.Gate(_world);

    [Benchmark]
    public void TallyScalar()
    {
        var job = new TallyRows { Tally = new Reduce<Tally> { Value = Tally.Identity } };
        _world.ForEachBatch<Ticks, TallyRows>(ref job);
        _world.GetOrAddSingleton<Tally>() = job.Tally.Value;
    }

    [Benchmark]
    public void TallyGenerated() => Kernels.Tally(_world);

    [Benchmark]
    public void TallyHolesScalar()
    {
        var job = new TallyRows { Tally = new Reduce<Tally> { Value = Tally.Identity } };
        _tickHoles.ForEachBatch<Ticks, TallyRows>(ref job);
        _tickHoles.GetOrAddSingleton<Tally>() = job.Tally.Value;
    }

    [Benchmark]
    public void TallyHolesGenerated() => Kernels.Tally(_tickHoles);

    // Writes and a count under a condition, over whole vectors and over masked words (every third row lacks Mass).
    [Benchmark]
    public void CycleScalar()
    {
        var job = new CycleRows { Tally = new Reduce<Tally> { Value = Tally.Identity } };
        _world.ForEachBatch<Heat, Mass, CycleRows>(ref job);
        _world.GetOrAddSingleton<Tally>() = job.Tally.Value;
    }

    [Benchmark]
    public void CycleGenerated() => Kernels.Cycle(_world);

    [Benchmark]
    public void CycleHolesScalar()
    {
        var job = new CycleRows { Tally = new Reduce<Tally> { Value = Tally.Identity } };
        _holes.ForEachBatch<Heat, Mass, CycleRows>(ref job);
        _holes.GetOrAddSingleton<Tally>() = job.Tally.Value;
    }

    [Benchmark]
    public void CycleHolesGenerated() => Kernels.Cycle(_holes);

    [Benchmark]
    public void EnergyScalar()
    {
        var job = new EnergyRows { Energy = new Reduce<Energy> { Value = Energy.Identity } };
        _world.ForEachBatch<Heat, Speed, EnergyRows>(ref job);
        _world.GetOrAddSingleton<Energy>() = job.Energy.Value;
    }

    [Benchmark]
    public void EnergyGenerated() => Kernels.Energy(_world);

    [Benchmark]
    public void SpreadScalar()
    {
        var job = new SpreadRows { Spread = new Reduce<Spread> { Value = Spread.Identity } };
        _world.ForEachBatch<Heat, SpreadRows>(ref job);
        _world.GetOrAddSingleton<Spread>() = job.Spread.Value;
    }

    [Benchmark]
    public void SpreadGenerated() => Kernels.Spread(_world);

    [Benchmark]
    public void SpreadHolesScalar()
    {
        var job = new SpreadRows { Spread = new Reduce<Spread> { Value = Spread.Identity } };
        _tickHoles.ForEachBatch<Heat, SpreadRows>(ref job);
        _tickHoles.GetOrAddSingleton<Spread>() = job.Spread.Value;
    }

    [Benchmark]
    public void SpreadHolesGenerated() => Kernels.Spread(_tickHoles);

    [Benchmark]
    public void WealthScalar()
    {
        var job = new WealthRows { Wealth = new Reduce<Wealth> { Value = Wealth.Identity } };
        _ledger.ForEachBatch<Ticks, WealthRows>(ref job);
        _ledger.GetOrAddSingleton<Wealth>() = job.Wealth.Value;
    }

    [Benchmark]
    public void WealthGenerated() => Kernels.Wealth(_ledger);

    [Benchmark]
    public void AccrueScalar()
    {
        var job = new AccrueRows();
        _ledger.ForEach<Balance, Ticks, AccrueRows>(ref job);
    }

    [Benchmark]
    public void AccrueGenerated() => Kernels.Accrue(_ledger);

    [Benchmark]
    public void OptionalScalar()
    {
        var job = new OptionalRows();
        _holes.ForEachBatch<Heat, Speed, OptionalRows>(ref job);
    }

    [Benchmark]
    public void OptionalGenerated() => Kernels.Optional(_holes);

    [Benchmark]
    public void WaveScalar()
    {
        var job = new WaveRows();
        _world.ForEach<Heat, Speed, Mass, WaveRows>(ref job);
    }

    [Benchmark]
    public void WaveGenerated() => Kernels.Wave(_world);

    [Benchmark]
    public void HurtScalar()
    {
        var job = new HurtRows();
        _calm.ForEach<Heat, Speed, HurtRows>(ref job);
    }

    [Benchmark]
    public void HurtGenerated() => Kernels.Hurt(_calm);

    [Benchmark]
    public void HurtHotScalar()
    {
        var job = new HurtRows();
        _hot.ForEach<Heat, Speed, HurtRows>(ref job);
    }

    [Benchmark]
    public void HurtHotGenerated() => Kernels.Hurt(_hot);

    [Benchmark]
    public void MoveVectorScalar()
    {
        var job = new MoveVectorRows { Pull = _vectors.Pull };
        _vectors.ForEach<Pos2D, Vel2D, MoveVectorRows>(ref job);
    }

    [Benchmark]
    public void MoveVectorGenerated() => Kernels.MoveVector(_vectors);

    [Benchmark]
    public void ClampVectorScalar()
    {
        var job = new ClampVectorRows();
        _vectors.ForEach<Pos2D, Vel2D, ClampVectorRows>(ref job);
    }

    [Benchmark]
    public void ClampVectorGenerated() => Kernels.ClampVector(_vectors);

    [Benchmark]
    public void SteerScalar()
    {
        var job = new SteerRows { Pull = _craft.Pull };
        _craft.ForEach<Craft, SteerRows>(ref job);
    }

    [Benchmark]
    public void SteerGenerated() => Kernels.Steer(_craft);

    [Benchmark]
    public void GlideScalar()
    {
        var job = new GlideRows { Pull = _craft.Pull };
        _craft.ForEach<Walker, GlideRows>(ref job);
    }

    [Benchmark]
    public void GlideGenerated() => Kernels.Glide(_craft);

    [Benchmark]
    public void DiveScalar()
    {
        var job = new DiveRows();
        _craft.ForEach<Probe, DiveRows>(ref job);
    }

    [Benchmark]
    public void DiveGenerated() => Kernels.Dive(_craft);

    [Benchmark]
    public void LedgerScalar()
    {
        var job = new LedgerRows();
        _craft.ForEach<Probe, LedgerRows>(ref job);
    }

    [Benchmark]
    public void LedgerGenerated() => Kernels.Ledger(_craft);

    [Benchmark]
    public void BrakeScalar()
    {
        var job = new BrakeRows { Pull = _craft.Pull };
        _craft.ForEach<Rig, BrakeRows>(ref job);
    }

    [Benchmark]
    public void BrakeGenerated() => Kernels.Brake(_craft);

    [Benchmark]
    public void BrakeForced() => Kernels.BrakeForced(_craft);

    [Benchmark]
    public void BrightenScalar()
    {
        var job = new BrightenRows();
        _pixels.ForEach<Lum, Glow, BrightenRows>(ref job);
    }

    [Benchmark]
    public void BrightenGenerated() => Kernels.Brighten(_pixels);

    [Benchmark]
    public void BrightenHolesScalar()
    {
        var job = new BrightenRows();
        _pixelHoles.ForEach<Lum, Glow, BrightenRows>(ref job);
    }

    [Benchmark]
    public void BrightenHolesGenerated() => Kernels.Brighten(_pixelHoles);

    [Benchmark]
    public void StepParallelScalar()
    {
        var job = new StepRows { Pull = _world.Pull };
        _world.ForEachParallel<Heat, Speed, Mass, StepRows>(ref job);
    }

    [Benchmark]
    public void StepParallelGenerated() => Kernels.StepParallel(_world);

    [Benchmark]
    public void SeekParallelScalar()
    {
        var job = new SeekRows();
        _fields.ForEachParallel<P3, V3, SeekRows>(ref job);
    }

    [Benchmark]
    public void SeekParallelGenerated() => Kernels.SeekParallel(_fields);

    [Benchmark]
    public void ExpireScalar() => Kernels.ExpireRows(_world);

    [Benchmark]
    public void ExpireGenerated() => Kernels.Expire(_world);

    [Benchmark]
    public void CoolScalar() => Kernels.CoolRows(_world);

    [Benchmark]
    public void CoolGenerated() => Kernels.Cool(_world);

    [Benchmark]
    public void SurveyScalar() => Kernels.SurveyRows(_world);

    [Benchmark]
    public void SurveyGenerated() => Kernels.Survey(_world);

    [Benchmark]
    public void SteerTableScalar() => Kernels.SteerTableRows(_steer);

    [Benchmark]
    public void SteerTableGenerated() => Kernels.SteerTable(_steer);

    [Benchmark]
    public void AimScalar() => Kernels.AimRows(_steer);

    [Benchmark]
    public void AimGenerated() => Kernels.Aim(_steer);

    [Benchmark]
    public void AimForced() => Kernels.AimForced(_steer);

    [Benchmark]
    public void BearingScalar() => Kernels.BearingRows(_steer);

    [Benchmark]
    public void BearingGenerated() => Kernels.Bearing(_steer);

    [Benchmark]
    public void SwayScalar() => Kernels.SwayRows(_steer);

    [Benchmark]
    public void SwayGenerated() => Kernels.Sway(_steer);

    public record struct Facing(float Angle) : IComponent;
    public record struct Spot(float X, float Y) : IComponent;
    public record struct Leg(int Waypoint) : IComponent;
    public record struct Heading(float X, float Y) : IComponent;
    public record struct Waypoint(float X, float Y);

    /// <summary>Eight waypoints every NPC picks from by its leg: BattleServer's Steer.</summary>
    public struct Route8 : ISingletonComponent { public Waypoints8 Points; }

    [InlineArray(8)]
    public struct Waypoints8 { private Waypoint _first; }

    public record struct Window(float Min, float Max) : ISingletonComponent;

    /// <summary>Running totals a [ForEach] method keeps in a singleton taken by ref: a count, a long sum, a maximum.</summary>
    public struct Census : ISingletonComponent { public int Hot; public long Sum; public int Peak; }

    /// <summary>A count, a sum, a minimum and a maximum of ints: exact in any order of the rows.</summary>
    public partial struct Tally : ISingletonComponent
    {
        [Sum] public int Count;
        [Sum] public int Sum;
        [Min] public int Low;
        [Max] public int High;
    }

    /// <summary>The lowest and highest float: exact in any order of the rows (IEEE 754:2019 minimum and maximum).</summary>
    public partial struct Spread : ISingletonComponent
    {
        [Min] public float Low;
        [Max] public float High;
    }

    private struct SpreadRows : IForEachBatch<Heat>
    {
        public Reduce<Spread> Spread;

        public void Execute(EntitySpan entities, Span<Heat> heat)
        {
            var spread = Spread;
            for (int i = 0; i < heat.Length; i++) Kernels.Spread(in heat[i], ref spread);
            Spread = spread;
        }

        static int IForEachBatch<Heat>.WriteMask => 0;
    }

    /// <summary>A long sum of int rows: exact in any order, as a pair of long accumulators per vector of rows.</summary>
    public partial struct Wealth : ISingletonComponent
    {
        [Sum] public long Total;
    }

    public struct Balance : IComponent { public long Value; }

    private struct WealthRows : IForEachBatch<Ticks>
    {
        public Reduce<Wealth> Wealth;

        public void Execute(EntitySpan entities, Span<Ticks> ticks)
        {
            var wealth = Wealth;
            for (int i = 0; i < ticks.Length; i++) Kernels.Wealth(in ticks[i], ref wealth);
            Wealth = wealth;
        }

        static int IForEachBatch<Ticks>.WriteMask => 0;
    }

    private struct AccrueRows : IForEach<Balance, Ticks>, INoStructuralChanges
    {
        public void Execute(ref Balance balance, ref Ticks ticks) => Kernels.Accrue(ref balance, in ticks);
        static int IForEach<Balance, Ticks>.WriteMask => 1;
    }

    private struct CycleRows : IForEachBatch<Heat, Mass>
    {
        public Reduce<Tally> Tally;

        public void Execute(EntitySpan entities, Span<Heat> heat, Span<Mass> mass)
        {
            var tally = Tally;
            for (int i = 0; i < heat.Length; i++) Kernels.Cycle(ref heat[i], in mass[i], ref tally);
            Tally = tally;
        }

        static int IForEachBatch<Heat, Mass>.WriteMask => 1;
    }

    /// <summary>A float sum: vectorized only under FloatMode.Fast, since one sum per lane rounds in another order.</summary>
    public partial struct Energy : ISingletonComponent
    {
        [Sum] public float Total;
    }

    /// <summary>The batch job [ForEach] compiled a reduction to before: the partial result in a local, the method per row.</summary>
    private struct TallyRows : IForEachBatch<Ticks>
    {
        public Reduce<Tally> Tally;

        public void Execute(EntitySpan entities, Span<Ticks> ticks)
        {
            var tally = Tally;
            for (int i = 0; i < ticks.Length; i++) Kernels.Tally(in ticks[i], ref tally);
            Tally = tally;
        }

        static int IForEachBatch<Ticks>.WriteMask => 0;
    }

    private struct EnergyRows : IForEachBatch<Heat, Speed>
    {
        public Reduce<Energy> Energy;

        public void Execute(EntitySpan entities, Span<Heat> heat, Span<Speed> speed)
        {
            var energy = Energy;
            for (int i = 0; i < heat.Length; i++) Kernels.Energy(in heat[i], in speed[i], ref energy);
            Energy = energy;
        }

        static int IForEachBatch<Heat, Speed>.WriteMask => 0;
    }

    private struct ClampRows : IForEach<Heat, Speed>, INoStructuralChanges
    {
        public Window Window;
        public void Execute(ref Heat heat, ref Speed speed) => Kernels.Clamp(ref heat, in speed, in Window);
        static int IForEach<Heat, Speed>.WriteMask => 1;
    }

    private struct QuantizeRows : IForEach<Heat, Ticks>, INoStructuralChanges
    {
        public void Execute(ref Heat heat, ref Ticks ticks) => Kernels.Quantize(ref heat, ref ticks);
        static int IForEach<Heat, Ticks>.WriteMask => 3;
    }

    private struct GateRows : IForEach<Heat, Speed, Mass>, INoStructuralChanges
    {
        public void Execute(ref Heat heat, ref Speed speed, ref Mass mass) => Kernels.Gate(ref heat, in speed, in mass);
        static int IForEach<Heat, Speed, Mass>.WriteMask => 1;
    }

    public struct P2 : IComponent { public float X, Y; }
    public struct V2 : IComponent { public float X, Y; }
    public struct P3 : IComponent { public float X, Y, Z; }
    public struct V3 : IComponent { public float X, Y, Z; }
    public struct P4 : IComponent { public float X, Y, Z, W; }
    public struct V4 : IComponent { public float X, Y, Z, W; }
    public struct D3 : IComponent { public double X, Y, Z; }

    private struct Move2Rows : IForEach<P2, V2>, INoStructuralChanges
    {
        public void Execute(ref P2 p, ref V2 v) => Kernels.Move2(ref p, in v);
        static int IForEach<P2, V2>.WriteMask => 1;
    }

    private struct Move3Rows : IForEach<P3, V3>, INoStructuralChanges
    {
        public void Execute(ref P3 p, ref V3 v) => Kernels.Move3(ref p, in v);
        static int IForEach<P3, V3>.WriteMask => 1;
    }

    private struct Move4Rows : IForEach<P4, V4>, INoStructuralChanges
    {
        public void Execute(ref P4 p, ref V4 v) => Kernels.Move4(ref p, in v);
        static int IForEach<P4, V4>.WriteMask => 1;
    }

    private struct SeekRows : IForEach<P3, V3>, INoStructuralChanges
    {
        public void Execute(ref P3 p, ref V3 v) => Kernels.Seek(ref p, ref v);
        static int IForEach<P3, V3>.WriteMask => 3;
    }

    private struct TravelRows : IForEach<D3>, INoStructuralChanges
    {
        public void Execute(ref D3 d) => Kernels.Travel(ref d);
        static int IForEach<D3>.WriteMask => 1;
    }

    public struct Heat : IComponent { public float Value; }
    public struct Ticks : IComponent { public int Value; }
    public struct Den : IComponent { public int Value; }
    public struct Speed : IComponent { public float Value; }
    public struct Mass : IComponent { public float Value; }
    public record struct Pull(float Value) : ISingletonComponent;

    /// <summary>The batch job a method taking a Maybe compiled to before: the optional column once per run, a presence bit per row.</summary>
    private struct OptionalRows : IForEachBatch<Heat, Speed>
    {
        public void Execute(EntitySpan entities, Span<Heat> heat, Span<Speed> speed)
        {
            var mass = new MaybeColumn<Mass>(in entities, false);
            for (int i = 0; i < heat.Length; i++) Kernels.Optional(ref heat[i], in speed[i], mass[i]);
        }
    }

    private struct HurtRows : IForEach<Heat, Speed>, INoStructuralChanges
    {
        public void Execute(ref Heat heat, ref Speed speed) => Kernels.Hurt(ref heat, in speed);
        static int IForEach<Heat, Speed>.WriteMask => 1;
    }

    public record struct Pos2D(Vector2 Value) : IComponent;
    public record struct Vel2D(Vector2 Value) : IComponent;

    private struct MoveVectorRows : IForEach<Pos2D, Vel2D>, INoStructuralChanges
    {
        public Pull Pull;
        public void Execute(ref Pos2D place, ref Vel2D motion) => Kernels.MoveVector(ref place, in motion, in Pull);
        static int IForEach<Pos2D, Vel2D>.WriteMask => 1;
    }

    private struct ClampVectorRows : IForEach<Pos2D, Vel2D>, INoStructuralChanges
    {
        public void Execute(ref Pos2D place, ref Vel2D motion) => Kernels.ClampVector(ref place, in motion);
        static int IForEach<Pos2D, Vel2D>.WriteMask => 1;
    }

#pragma warning disable EECS091 // the wide row is what this case measures
    /// <summary>A wide component: 12 floats a row, of which Steer uses 3.</summary>
    public struct Craft : IComponent
    {
        public float X, Y, VX, VY, Fuel, Mass, Drag, Heat, Spin, Tilt, Yaw, Roll;
    }

    /// <summary>A wide component of mixed types: 3 words a row (a float, a bool, a byte, a short, an int), of which Glide uses the float.</summary>
    public struct Walker : IComponent
    {
        public float Speed;
        public bool Alive;
        public byte Team;
        public short Rank;
        public int Hp;
    }

    /// <summary>A wide component of 8 eight-byte words a row (doubles and longs), of which Dive uses 3 and Ledger 2.</summary>
    public struct Probe : IComponent
    {
        public double X;
        public long Id;
        public double Y, P;
        public long Tag;
        public double Heat, Spin, Q;
    }
    /// <summary>A wide component of 8 floats a row, of which Brake uses 2.</summary>
    public struct Rig : IComponent
    {
        public float X, A1, A2, P, A4, A5, A6, Q;
    }
#pragma warning restore EECS091

    private struct RigHolesRows : IForEach<Rig, Mass>, INoStructuralChanges
    {
        public void Execute(ref Rig rig, ref Mass mass) => Kernels.RigHoles(ref rig, in mass);
        static int IForEach<Rig, Mass>.WriteMask => 1;
    }

    private struct BrakeRows : IForEach<Rig>, INoStructuralChanges
    {
        public Pull Pull;
        public void Execute(ref Rig rig) => Kernels.Brake(ref rig, in Pull);
        static int IForEach<Rig>.WriteMask => 1;
    }

    private struct SteerRows : IForEach<Craft>, INoStructuralChanges
    {
        public Pull Pull;
        public void Execute(ref Craft craft) => Kernels.Steer(ref craft, in Pull);
        static int IForEach<Craft>.WriteMask => 1;
    }

    private struct GlideRows : IForEach<Walker>, INoStructuralChanges
    {
        public Pull Pull;
        public void Execute(ref Walker walker) => Kernels.Glide(ref walker, in Pull);
        static int IForEach<Walker>.WriteMask => 1;
    }

    private struct DiveRows : IForEach<Probe>, INoStructuralChanges
    {
        public void Execute(ref Probe probe) => Kernels.Dive(ref probe);
        static int IForEach<Probe>.WriteMask => 1;
    }

    private struct LedgerRows : IForEach<Probe>, INoStructuralChanges
    {
        public void Execute(ref Probe probe) => Kernels.Ledger(ref probe);
        static int IForEach<Probe>.WriteMask => 1;
    }

    public struct Lum : IComponent { public byte V; }
    public struct Glow : IComponent { public byte V; }

    private struct BrightenRows : IForEach<Lum, Glow>, INoStructuralChanges
    {
        public void Execute(ref Lum lum, ref Glow glow) => Kernels.Brighten(ref lum, in glow);
        static int IForEach<Lum, Glow>.WriteMask => 1;
    }

    private struct WaveRows : IForEach<Heat, Speed, Mass>
    {
        public void Execute(ref Heat heat, ref Speed speed, ref Mass mass) => Kernels.Wave(ref heat, in speed, in mass);
    }

    /// <summary>The per-row job [ForEach] compiled to before: one call of the method per row, inlined.</summary>
    private struct StepRows : IForEach<Heat, Speed, Mass>, INoStructuralChanges
    {
        public Pull Pull;
        public void Execute(ref Heat heat, ref Speed speed, ref Mass mass) => Kernels.Step(ref heat, ref speed, in mass, in Pull);
        static int IForEach<Heat, Speed, Mass>.WriteMask => 3;
    }

    private struct IntegrateRows : IForEach<Heat, Speed>, INoStructuralChanges
    {
        public void Execute(ref Heat heat, ref Speed speed) => Kernels.Integrate(ref heat, in speed);
        static int IForEach<Heat, Speed>.WriteMask => 1;
    }

    private struct RatioRows : IForEach<Ticks, Den, Heat>, INoStructuralChanges
    {
        public void Execute(ref Ticks ticks, ref Den den, ref Heat heat) => Kernels.Ratio(ref ticks, in den, ref heat);
        static int IForEach<Ticks, Den, Heat>.WriteMask => 5;
    }

    private struct GradeRows : IForEach<Ticks, Den, Heat>, INoStructuralChanges
    {
        public void Execute(ref Ticks ticks, ref Den den, ref Heat heat) => Kernels.Grade(ref ticks, in den, ref heat);
        static int IForEach<Ticks, Den, Heat>.WriteMask => 5;
    }

    private struct ShareRows : IForEach<Ticks, Den>, INoStructuralChanges
    {
        public void Execute(ref Ticks ticks, ref Den den) => Kernels.Share(ref ticks, in den);
        static int IForEach<Ticks, Den>.WriteMask => 1;
    }

    private struct CountRows : IForEach<Ticks>, INoStructuralChanges
    {
        public void Execute(ref Ticks ticks) => Kernels.Count(ref ticks);
        static int IForEach<Ticks>.WriteMask => 1;
    }

    public static class Kernels
    {
        private const float Limit = 10f, Drag = 0.25f, Dt = 1f / 30;

        // The per-row methods: the generator writes their vector loops; the Scalar jobs call them per row.
        [ForEach]
        internal static void Step(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)
        {
            float force = heat.Value * 0.5f - mass.Value * pull.Value;
            speed.Value = MathF.Max(MathF.Min(speed.Value + force - Drag, Limit), -Limit);
            if (heat.Value > 100f) heat.Value = 100f;
            else heat.Value += speed.Value * 0.125f;
        }

        // Step as a user splits it into helpers (Kernel.Inlining.cs): a value, a clamp, a ref parameter, an early return.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void StepHelpers(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)
        {
            speed.Value = Clamped(speed.Value + Force(heat, mass, pull) - Drag, Limit);
            Warm(ref heat, speed.Value);
        }

        private static float Force(in Heat heat, in Mass mass, in Pull pull) => heat.Value * 0.5f - mass.Value * pull.Value;

        private static float Clamped(float value, float limit) => MathF.Max(MathF.Min(value, limit), -limit);

        private static void Warm(ref Heat heat, float speed)
        {
            if (heat.Value > 100f)
            {
                heat.Value = 100f;
                return;
            }

            heat.Value += speed * 0.125f;
        }

        [ForEach]
        internal static void Integrate(ref Heat heat, in Speed speed) => heat.Value += speed.Value * Dt;

        [ForEach]
        internal static void Haul(ref Heat heat, in Speed speed, in Mass mass, in Pull pull) => heat.Value += (speed.Value - mass.Value * pull.Value) * Dt;

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void HaulRows(ref Heat heat, in Speed speed, in Mass mass, in Pull pull) => heat.Value += (speed.Value - mass.Value * pull.Value) * Dt;

        // Reductions into a singleton: integers exact, so vectorized as written; a float sum only under FloatMode.Fast.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Tally(in Ticks ticks, ref Reduce<Tally> tally)
        {
            tally.Value.Count++;
            if ((ticks.Value & 1) == 0) tally.Value.Sum += ticks.Value;
            tally.Value.Low = Math.Min(tally.Value.Low, ticks.Value);
            tally.Value.High = Math.Max(tally.Value.High, ticks.Value);
        }

        // The extremes of a float column: a Min and a Max, exact under Precise, each a chain of 4 cycles per vector.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Spread(in Heat heat, ref Reduce<Spread> spread)
        {
            spread.Value.Low = MathF.Min(spread.Value.Low, heat.Value);
            spread.Value.High = MathF.Max(spread.Value.High, heat.Value);
        }

        // An int column summed into a long, and added to a column of longs: lanes of two sizes.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Wealth(in Ticks ticks, ref Reduce<Wealth> wealth) => wealth.Value.Total += ticks.Value;

        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Accrue(ref Balance balance, in Ticks ticks) => balance.Value += ticks.Value * 3L;

        [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
        internal static void Energy(in Heat heat, in Speed speed, ref Reduce<Energy> energy) => energy.Value.Total += heat.Value * speed.Value * speed.Value;

        [ForEach]
        internal static void Count(ref Ticks ticks) => ticks.Value++;

        // A timer: -- as the value tested, the row reset when it runs out (a third of the rows each pass at 1k). Written in
        // the method, as users write it: through a helper the inliner already hoists the step out of the condition.
        [ForEach]
        internal static void Expire(ref Ticks ticks, ref Heat heat)
        {
            if (--ticks.Value <= 0)
            {
                ticks.Value = 3;
                heat.Value *= 0.5f;
            }
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void ExpireRows(ref Ticks ticks, ref Heat heat) => ExpireRow(ref ticks, ref heat);

        // The timer beside math a row's lanes do faster than the row (a square root): what the step's vector loop buys
        // where the light timer above is bound by memory either way.
        [ForEach]
        internal static void Cool(ref Ticks ticks, ref Heat heat)
        {
            if (--ticks.Value <= 0) ticks.Value = 3;
            heat.Value = MathF.Sqrt(heat.Value * heat.Value + 1f) * 0.5f;
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void CoolRows(ref Ticks ticks, ref Heat heat) => CoolRow(ref ticks, ref heat);

        private static void CoolRow(ref Ticks ticks, ref Heat heat)
        {
            if (--ticks.Value <= 0) ticks.Value = 3;
            heat.Value = MathF.Sqrt(heat.Value * heat.Value + 1f) * 0.5f;
        }

        private static void ExpireRow(ref Ticks ticks, ref Heat heat)
        {
            if (--ticks.Value <= 0)
            {
                ticks.Value = 3;
                heat.Value *= 0.5f;
            }
        }

        // Running totals of a singleton taken by ref: the lanes fold into it once per run (written in the method, as above).
#pragma warning disable EECS086 // running totals of a ref singleton in the vector loop: the form under test
        [ForEach]
        internal static void Survey(in Heat heat, in Ticks ticks, ref Census census)
        {
            if (heat.Value > 50f) census.Hot++;
            census.Sum += ticks.Value;
            census.Peak = Math.Max(census.Peak, ticks.Value);
        }
#pragma warning restore EECS086

        // Math with no vector form called once per lane (LaneMath.PerLane): Aim is the call alone (the gate keeps it as
        // written; Forced opens it), Bearing an Atan2 among a direction's arithmetic, Sway a Sin without FloatMode.Fast.
        [ForEach]
        internal static void Aim(in Heading h, ref Facing f) => f = new Facing(MathF.Atan2(h.Y, h.X));

        [ForEach(SimdMode = SimdMode.Require)]
        internal static void AimForced(in Heading h, ref Facing f) => f = new Facing(MathF.Atan2(h.Y, h.X));

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void AimRows(in Heading h, ref Facing f) => f = new Facing(MathF.Atan2(h.Y, h.X));

        [ForEach]
        internal static void Bearing(in Spot p, in Heading h, ref Facing f) => BearingRow(in p, in h, ref f);

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void BearingRows(in Spot p, in Heading h, ref Facing f) => BearingRow(in p, in h, ref f);

        private static void BearingRow(in Spot p, in Heading h, ref Facing f)
        {
            float length = MathF.Sqrt(h.X * h.X + h.Y * h.Y) + 1e-3f;
            float nx = h.X / length, ny = h.Y / length;
            float px = p.X * 0.01f - nx, py = p.Y * 0.01f - ny;
            float turn = (nx * px + ny * py) * 0.25f + MathF.Max(px, py) - MathF.Min(nx, ny);
            f = new Facing(MathF.Atan2(py, px) * 0.5f + turn * turn - MathF.Abs(nx - ny) * 0.125f);
        }

        [ForEach]
        internal static void Sway(in Spot p, in Heading h, ref Facing f) => SwayRow(in p, in h, ref f);

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void SwayRows(in Spot p, in Heading h, ref Facing f) => SwayRow(in p, in h, ref f);

        private static void SwayRow(in Spot p, in Heading h, ref Facing f)
        {
            float phase = p.X * 0.05f + p.Y * 0.03f + h.X * 2;
            float amplitude = MathF.Abs(h.Y) * 0.5f + 0.25f, bias = MathF.Max(p.X, p.Y) * 0.001f - MathF.Min(h.X, h.Y);
            f = new Facing(MathF.Sin(phase) * amplitude + bias * bias - phase * 0.125f + MathF.Sqrt(amplitude + 1));
        }

        // A singleton's table of 8 waypoints read at the row's leg (BattleServer's Steer): one permute per field (Kernel.Tables.cs).
        [ForEach]
        internal static void SteerTable(in Spot p, in Leg leg, ref Heading v, in Route8 route) => SteerRow(in p, in leg, ref v, in route);

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void SteerTableRows(in Spot p, in Leg leg, ref Heading v, in Route8 route) => SteerRow(in p, in leg, ref v, in route);

        private static void SteerRow(in Spot p, in Leg leg, ref Heading v, in Route8 route)
        {
            var target = route.Points[leg.Waypoint];
            float dx = target.X - p.X, dy = target.Y - p.Y, length = MathF.Sqrt(dx * dx + dy * dy) + 1;
            v = new Heading(dx / length * 2, dy / length * 2);
        }

        [ForEach(SimdMode = SimdMode.Off)]
        internal static void SurveyRows(in Heat heat, in Ticks ticks, ref Census census) => SurveyRow(in heat, in ticks, ref census);

        private static void SurveyRow(in Heat heat, in Ticks ticks, ref Census census)
        {
            if (heat.Value > 50f) census.Hot++;
            census.Sum += ticks.Value;
            census.Peak = Math.Max(census.Peak, ticks.Value);
        }

        // By constants: the quotient and remainder of 8 are shifts, of 7 a division of doubles; a float halved is a product.
        [ForEach]
        internal static void Ratio(ref Ticks ticks, in Den den, ref Heat heat)
        {
            ticks.Value = ticks.Value / 7 + ticks.Value % 8 + den.Value;
            heat.Value = heat.Value / 2f + 1f;
        }

        // By a divisor per row (never 0 here; a 0 would send its vector's rows to the method).
        [ForEach]
        internal static void Share(ref Ticks ticks, in Den den) => ticks.Value = ticks.Value / den.Value + ticks.Value % den.Value * 1000 + 7919;

        // A switch expression and a switch statement (a default section, a label of two values) over a divisor per row.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Grade(ref Ticks ticks, in Den den, ref Heat heat)
        {
            heat.Value = den.Value switch
            {
                < -50 => heat.Value * 0.5f,
                < 0 when heat.Value > 0 => -heat.Value,
                > 50 => heat.Value + 1f,
                _ => 3f,
            };
            switch (den.Value & 3)
            {
                case 0:
                    ticks.Value += 2;
                    break;
                case 1 or 2:
                    ticks.Value -= den.Value;
                    break;
                default:
                    ticks.Value ^= 1;
                    break;
            }
        }

        // Each branch writes heat, and one counts: masked words select their passing lanes inside these writes.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Cycle(ref Heat heat, in Mass mass, ref Reduce<Tally> tally)
        {
            if (heat.Value > 50f)
            {
                heat.Value -= 100f + mass.Value;
                tally.Value.Count++;
            }
            else heat.Value += 30f;
        }

        [ForEach]
        internal static void Move2(ref P2 p, in V2 v)
        {
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
        }

        [ForEach]
        internal static void Push(ref P2 p, in V2 v) => p = new P2 { X = p.X + v.X * Dt, Y = p.Y + v.Y * Dt };

        [ForEach]
        internal static void Move3(ref P3 p, in V3 v)
        {
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
            p.Z += v.Z * Dt;
        }

        [ForEach]
        internal static void Move4(ref P4 p, in V4 v)
        {
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
            p.Z += v.Z * Dt;
            p.W += v.W * Dt;
        }

        // Steers toward a point at a fixed speed: a length, a division, writes to both components.
        [ForEach]
        internal static void Seek(ref P3 p, ref V3 v)
        {
            float dx = 1 - p.X, dy = 2 - p.Y, dz = 3 - p.Z;
            float scale = 4 / MathF.Max(MathF.Sqrt(dx * dx + dy * dy + dz * dz), 1e-6f);
            v.X = dx * scale;
            v.Y = dy * scale;
            v.Z = dz * scale;
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
            p.Z += v.Z * Dt;
        }

        // An optional component: ReadOnlyMaybe<Mass> as a lane mask of the rows that have it (every third row of _holes lacks it).
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Optional(ref Heat heat, in Speed speed, ReadOnlyMaybe<Mass> mass)
        {
            if (mass.HasValue) heat.Value += speed.Value * Dt / MathF.Max(mass.Value.Value, 0.5f);
            else heat.Value += speed.Value * Dt;
        }

        // A cold branch: a call under a condition few rows meet. A vector with such a row runs its rows through the method.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Hurt(ref Heat health, in Speed damage)
        {
            health.Value -= damage.Value;
            if (health.Value <= 0)
            {
                health.Value = 0;
                Died();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Died() => Deaths++;

        internal static int Deaths;

        // The Godot sample's move: a component of a Vector2 assigned whole, Vector2's operators lane by lane (a flat loop).
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void MoveVector(ref Pos2D place, in Vel2D motion, in Pull pull) =>
            place = new Pos2D(place.Value + motion.Value * pull.Value);

        // Vector2.Clamp: Min(Max(value, min), max) lane by lane, the order Vector2.Clamp takes.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void ClampVector(ref Pos2D place, in Vel2D motion) =>
            place = new Pos2D(Vector2.Clamp(place.Value, -motion.Value, motion.Value));

        // 3 of a wide component's 12 fields: gathered by permutes into lanes (AVX-512), a few dependent operations each.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Steer(ref Craft craft, in Pull pull)
        {
            float d = craft.VX * pull.Value;
            float s = MathF.Sqrt(craft.VY * craft.VY + d * d);
            craft.X = MathF.Max(craft.X + s * pull.Value, 0f);
            craft.VX = craft.VX * craft.VY - s;
        }

        // 1 of a mixed component's 5 fields (3 words a row): a vector of 4 rows takes 3 vectors on ARM64, 16 rows 3 on AVX-512.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Glide(ref Walker walker, in Pull pull) =>
            walker.Speed = MathF.Max(walker.Speed * 0.75f - pull.Value, 0) + pull.Value * pull.Value;

        // 3 of a wide component's 8 eight-byte words, heavy math (a square root, a division): permutes on AVX-512 and AVX2.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Dive(ref Probe probe)
        {
            probe.X = probe.X - probe.P * 0.25 + Math.Sqrt(Math.Abs(probe.Q));
            probe.Q = Math.Min(probe.Q + probe.X * probe.P, 10) * 0.5 - probe.Q / 3;
        }

        // 2 of its longs, light math: 8 rows a vector gain too little for the permutes, so x64 runs its rows (the wide
        // gate, which EECS055 names); the case that keeps the gate honest.
#pragma warning disable EECS055
        [ForEach]
        internal static void Ledger(ref Probe probe)
        {
            probe.Id = (probe.Id + probe.Tag * 3) ^ (probe.Tag >> 2);
            probe.Tag = (probe.Tag ^ 0x55) + probe.Id - 7;
        }
#pragma warning restore EECS055

        // 2 of a wide component's 8 floats, light math: AVX-512's permutes pay, ARM64's table lookups do not (its gate).
        [ForEach]
        internal static void Brake(ref Rig rig, in Pull pull)
        {
            rig.X = rig.X - rig.P * pull.Value;
            rig.Q = MathF.Min(rig.Q + rig.X, 10) * 0.5f + pull.Value * pull.Value;
        }

        // Brake's math over rows of which every third lacks Mass: every word of the table masked, a wide component's lanes
        // under the passing rows' mask.
        [ForEach]
        internal static void RigHoles(ref Rig rig, in Mass mass)
        {
            rig.X = rig.X - rig.P * mass.Value;
            rig.Q = MathF.Min(rig.Q + rig.X, 10) * 0.5f + mass.Value * mass.Value;
        }

        // Brake with every wide form forced open: what ARM64's refused table lookups would cost.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void BrakeForced(ref Rig rig, in Pull pull)
        {
            rig.X = rig.X - rig.P * pull.Value;
            rig.Q = MathF.Min(rig.Q + rig.X, 10) * 0.5f + pull.Value * pull.Value;
        }

        // Narrow lanes: a saturating byte sum (AddSaturate), then a wrapping one past a threshold: 64 rows per Vector512.
        [ForEach(SimdMode = SimdMode.Require)]
        internal static void Brighten(ref Lum lum, in Glow glow)
        {
            lum.V = (byte)Math.Min(lum.V + (glow.V >> 2), 255);
            if (lum.V > 250) lum.V = (byte)(lum.V - glow.V);
        }

        // Sin and Exp per row: .NET's vector approximations under FloatMode.Fast, the CRT's sinf / expf per row otherwise.
        [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
        internal static void Wave(ref Heat heat, in Speed speed, in Mass mass) =>
            heat.Value = MathF.Sin(speed.Value) * 0.5f + MathF.Exp(-mass.Value);

        // Step and Seek on several threads: each chunk's runs of rows through the vector loop (parallel for simd).
        [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
        internal static void StepParallel(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)
        {
            float force = heat.Value * 0.5f - mass.Value * pull.Value;
            speed.Value = MathF.Max(MathF.Min(speed.Value + force - Drag, Limit), -Limit);
            if (heat.Value > 100f) heat.Value = 100f;
            else heat.Value += speed.Value * 0.125f;
        }

        [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
        internal static void SeekParallel(ref P3 p, ref V3 v)
        {
            float dx = 1 - p.X, dy = 2 - p.Y, dz = 3 - p.Z;
            float scale = 4 / MathF.Max(MathF.Sqrt(dx * dx + dy * dy + dz * dz), 1e-6f);
            v.X = dx * scale;
            v.Y = dy * scale;
            v.Z = dz * scale;
            p.X += v.X * Dt;
            p.Y += v.Y * Dt;
            p.Z += v.Z * Dt;
        }

        [ForEach]
        internal static void Travel(ref D3 d)
        {
            d.X = Math.FusedMultiplyAdd(d.Y, 0.5, d.X);
            d.Y = Math.Max(d.Y - d.Z * 0.25, -100);
            d.Z = d.Z > 10 ? -d.Z : d.Z + 1;
        }

        [ForEach]
        internal static void Clamp(ref Heat heat, in Speed speed, in Window window) =>
            heat.Value = Math.Clamp(heat.Value + speed.Value * Dt, window.Min, window.Max);

        // A float truncated to an int, the int back to a float: a fixed-point step.
        [ForEach]
        internal static void Quantize(ref Heat heat, ref Ticks ticks)
        {
            int whole = (int)heat.Value;
            ticks.Value = (ticks.Value & 1023) + whole;
            heat.Value = whole + (heat.Value - whole) * 0.5f + ticks.Value * 1e-4f;
        }

        [ForEach]
        internal static void Gate(ref Heat heat, in Speed speed, in Mass mass)
        {
            bool fast = speed.Value > 2 || speed.Value < -2;
            bool heavy = mass.Value > 2.5f;
            if (fast && !heavy) heat.Value = Math.Clamp(heat.Value, -5f, 5f);
            else if (!fast || heat.Value is > 50 and < 100) heat.Value = MathF.Max(heat.Value - 1, -50);
        }

        // Move2 by hand: both columns cast to flat float lanes (a row's X and Y are consecutive), one vector per step.
        [ForEach]
        internal static void Move2Cast(Span<P2> p, ReadOnlySpan<V2> v)
        {
            var pf = MemoryMarshal.Cast<P2, float>(p);
            var vf = MemoryMarshal.Cast<V2, float>(v);
            var dt = new Vector<float>(Dt);
            int i = 0;
            for (; i <= pf.Length - Vector<float>.Count; i += Vector<float>.Count)
                (new Vector<float>(pf.Slice(i)) + new Vector<float>(vf.Slice(i)) * dt).CopyTo(pf.Slice(i));
            for (; i < pf.Length; i++) pf[i] += vf[i] * Dt;
        }

        // What a person writes by hand for the same work: a batch method over the runs of rows.
        [ForEach]
        internal static void StepBatch(Span<Heat> heat, Span<Speed> speed, ReadOnlySpan<Mass> mass, in Pull pull)
        {
            var h = MemoryMarshal.Cast<Heat, float>(heat);
            var s = MemoryMarshal.Cast<Speed, float>(speed);
            var m = MemoryMarshal.Cast<Mass, float>(mass);
            int i = 0;
            var half = new Vector<float>(0.5f);
            var p = new Vector<float>(pull.Value);
            var drag = new Vector<float>(Drag);
            var limit = new Vector<float>(Limit);
            var hot = new Vector<float>(100f);
            var eighth = new Vector<float>(0.125f);
            for (; i <= h.Length - Vector<float>.Count; i += Vector<float>.Count)
            {
                var vh = new Vector<float>(h.Slice(i));
                var vs = new Vector<float>(s.Slice(i));
                var vm = new Vector<float>(m.Slice(i));
                var force = vh * half - vm * p;
                vs = Vector.Max(Vector.Min(vs + force - drag, limit), -limit);
                vh = Vector.ConditionalSelect(Vector.GreaterThan<float>(vh, hot), hot, vh + vs * eighth);
                vh.CopyTo(h.Slice(i));
                vs.CopyTo(s.Slice(i));
            }
            for (; i < h.Length; i++) Step(ref heat[i], ref speed[i], in mass[i], in pull);
        }

        [ForEach]
        internal static void StepBatch512(Span<Heat> heat, Span<Speed> speed, ReadOnlySpan<Mass> mass, in Pull pull)
        {
            ref float h = ref Unsafe.As<Heat, float>(ref MemoryMarshal.GetReference(heat));
            ref float s = ref Unsafe.As<Speed, float>(ref MemoryMarshal.GetReference(speed));
            ref float m = ref Unsafe.As<Mass, float>(ref MemoryMarshal.GetReference(mass));
            nint i = 0, n = heat.Length;
            if (Vector512.IsHardwareAccelerated)
            {
                var half = Vector512.Create(0.5f);
                var p = Vector512.Create(pull.Value);
                var drag = Vector512.Create(Drag);
                var limit = Vector512.Create(Limit);
                var hot = Vector512.Create(100f);
                var eighth = Vector512.Create(0.125f);
                for (; i <= n - Vector512<float>.Count; i += Vector512<float>.Count)
                {
                    var vh = Vector512.LoadUnsafe(ref h, (nuint)i);
                    var vs = Vector512.LoadUnsafe(ref s, (nuint)i);
                    var vm = Vector512.LoadUnsafe(ref m, (nuint)i);
                    var force = vh * half - vm * p;
                    vs = Vector512.Max(Vector512.Min(vs + force - drag, limit), -limit);
                    vh = Vector512.ConditionalSelect(Vector512.GreaterThan(vh, hot), hot, vh + vs * eighth);
                    vh.StoreUnsafe(ref h, (nuint)i);
                    vs.StoreUnsafe(ref s, (nuint)i);
                }
            }
            for (; i < n; i++) Step(ref heat[(int)i], ref speed[(int)i], in mass[(int)i], in pull);
        }

        [ForEach]
        internal static void IntegrateBatch(Span<Heat> heat, ReadOnlySpan<Speed> speed)
        {
            var h = MemoryMarshal.Cast<Heat, float>(heat);
            var s = MemoryMarshal.Cast<Speed, float>(speed);
            var dt = new Vector<float>(Dt);
            int i = 0;
            for (; i <= h.Length - Vector<float>.Count; i += Vector<float>.Count)
                (new Vector<float>(h.Slice(i)) + new Vector<float>(s.Slice(i)) * dt).CopyTo(h.Slice(i));
            for (; i < h.Length; i++) Integrate(ref heat[i], in speed[i]);
        }
    }
}
