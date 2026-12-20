using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Methods over whole values of 16, 32 and 64 bytes, users' structs of one lane type (lane-kernel.md, "Shape 12"):
/// <c>Recompute</c> sets eight int stats from a base and a bonus, each field alike with a cap (32 bytes: lane-wise
/// arithmetic and a Min); <c>Grow</c> sets them to the base times the row's level (a value of one int per row read by
/// each of the row's eight lanes); <c>Snapshot</c> copies a 4x4 matrix of floats whole (64 bytes, an interpolation's history);
/// <c>Respawn</c> resets the stats to the base where the health is spent (32 bytes selected under a condition of another
/// component, one per row); <c>Show</c> copies the matrix where the row is visible (64 bytes under a condition);
/// <c>Turn</c> takes a goal rotation of four floats where its weight passes a half (16 bytes under a condition);
/// <c>Sync</c> copies a <c>Vector4</c> that changed and marks its row dirty (a whole value's equality and a write of
/// another component; <c>Mirror</c> the same form whose rows always pass: it keeps the facing negated). Each <c>Generated</c> method is the plain [ForEach] method, against its twin with SimdMode.Off
/// (<c>Scalar</c>); <c>Grow</c>, <c>Snapshot</c> and <c>Respawn</c> also by hand (<c>HandWritten</c>: a 256-bit vector per
/// row times its level's broadcast, the span copy, a 256-bit vector per row selected whole). <c>RecomputeHoles</c> / <c>ShowHoles</c> /
/// <c>TurnHoles</c> / <c>SyncHoles</c> run over a world where every third row lacks the bonus / the visibility / the
/// weight / the facing (masked words). Sync's steady state is every row sent: no row changes after the first pass. Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser, IsaColumn]
public class WholeValueBenchmark
{
    [Params(1_000, 100_000)] public int Rows;

    private World _world, _holes;

    [GlobalSetup]
    public void Setup()
    {
        _world = Populate(Rows, false);
        _holes = Populate(Rows, true);
        for (int i = 0; i < 10; i++)
        {
            RecomputeScalar(); RecomputeGenerated(); RecomputeHolesScalar(); RecomputeHolesGenerated();
            GrowScalar(); GrowGenerated(); GrowHandWritten();
            SnapshotScalar(); SnapshotGenerated(); SnapshotHandWritten();
            RespawnScalar(); RespawnGenerated(); RespawnHandWritten();
            ShowScalar(); ShowGenerated(); ShowHolesScalar(); ShowHolesGenerated();
            TurnScalar(); TurnGenerated(); TurnHolesScalar(); TurnHolesGenerated();
            SyncScalar(); SyncGenerated(); SyncHolesScalar(); SyncHolesGenerated();
            MirrorScalar(); MirrorGenerated();
        }
    }

    private static World Populate(int rows, bool holes)
    {
        var world = new World(new WorldOptions { InitialEntityCapacity = rows });
        world.Reserve<Stats, BaseStats, Bonus, Health, Pose, PoseLast, Visible>(rows);
        var random = new Random(12);
        for (int i = 0; i < rows; i++)
        {
            var entity = world.CreateEntity(new Stats { Value = Attributes.Random(random, 500) }, new BaseStats { Value = Attributes.Random(random, 400) },
                new Bonus { Value = Attributes.Random(random, 100) }, new Health { Value = random.Next(-50, 150) },
                new Pose { Value = Matrix.Random(random) }, new PoseLast { Value = Matrix.Random(random) }, new Visible { Value = random.Next(2) });
            entity.Set(new Spin { Value = Quat.Random(random) }, new SpinGoal { Value = Quat.Random(random) }, new Weight { Value = (float)random.NextDouble() },
                new Facing { Value = new Vector4(random.Next(4), 1, 2, 3) }, new FacingSent { Value = new Vector4(random.Next(4), 1, 2, 3) }, new Dirty(),
                new Level { Value = random.Next(1, 61) });
            entity.Set(new Mirrored());
            if (holes && i % 3 == 0)
            {
                entity.Remove<Bonus>();
                entity.Remove<Visible>();
                entity.Remove<Weight>();
                entity.Remove<Facing>();
            }
        }

        return world;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world.Dispose();
        _holes.Dispose();
    }

    [Benchmark] public void RecomputeScalar() => Wholes.RecomputeRows(_world);
    [Benchmark] public void RecomputeGenerated() => Wholes.Recompute(_world);
    [Benchmark] public void RecomputeHolesScalar() => Wholes.RecomputeRows(_holes);
    [Benchmark] public void RecomputeHolesGenerated() => Wholes.Recompute(_holes);
    [Benchmark] public void GrowScalar() => Wholes.GrowRows(_world);
    [Benchmark] public void GrowGenerated() => Wholes.Grow(_world);
    [Benchmark] public void GrowHandWritten() => Wholes.GrowBatch(_world);
    [Benchmark] public void SnapshotScalar() => Wholes.SnapshotRows(_world);
    [Benchmark] public void SnapshotGenerated() => Wholes.Snapshot(_world);
    [Benchmark] public void SnapshotHandWritten() => Wholes.SnapshotBatch(_world);
    [Benchmark] public void RespawnScalar() => Wholes.RespawnRows(_world);
    [Benchmark] public void RespawnGenerated() => Wholes.Respawn(_world);
    [Benchmark] public void RespawnHandWritten() => Wholes.RespawnBatch(_world);
    [Benchmark] public void ShowScalar() => Wholes.ShowRows(_world);
    [Benchmark] public void ShowGenerated() => Wholes.Show(_world);
    [Benchmark] public void ShowHolesScalar() => Wholes.ShowRows(_holes);
    [Benchmark] public void ShowHolesGenerated() => Wholes.Show(_holes);
    [Benchmark] public void TurnScalar() => Wholes.TurnRows(_world);
    [Benchmark] public void TurnGenerated() => Wholes.Turn(_world);
    [Benchmark] public void TurnHolesScalar() => Wholes.TurnRows(_holes);
    [Benchmark] public void TurnHolesGenerated() => Wholes.Turn(_holes);
    [Benchmark] public void SyncScalar() => Wholes.SyncRows(_world);
    [Benchmark] public void SyncGenerated() => Wholes.Sync(_world);
    [Benchmark] public void SyncHolesScalar() => Wholes.SyncRows(_holes);
    [Benchmark] public void SyncHolesGenerated() => Wholes.Sync(_holes);
    [Benchmark] public void MirrorScalar() => Wholes.MirrorRows(_world);
    [Benchmark] public void MirrorGenerated() => Wholes.Mirror(_world);

    /// <summary>Eight stats of a character: 32 bytes of int lanes.</summary>
    public struct Attributes
    {
        public int Hp, Mana, Attack, Defense, Speed, Crit, Dodge, Luck;

        public static Attributes Random(Random random, int max) => new()
        {
            Hp = random.Next(max), Mana = random.Next(max), Attack = random.Next(max), Defense = random.Next(max),
            Speed = random.Next(max), Crit = random.Next(max), Dodge = random.Next(max), Luck = random.Next(max),
        };
    }

    /// <summary>A 4x4 matrix: 64 bytes of float lanes.</summary>
    public struct Matrix
    {
        public float M11, M12, M13, M14, M21, M22, M23, M24, M31, M32, M33, M34, M41, M42, M43, M44;

        public static Matrix Random(Random random)
        {
            var m = new Matrix();
            Span<float> lanes = MemoryMarshal.CreateSpan(ref m.M11, 16);
            for (int k = 0; k < lanes.Length; k++) lanes[k] = (float)random.NextDouble() * 10 - 5;
            return m;
        }
    }

    /// <summary>A rotation of four floats: 16 bytes.</summary>
    public struct Quat
    {
        public float X, Y, Z, W;

        public static Quat Random(Random random) => new()
        {
            X = (float)random.NextDouble(), Y = (float)random.NextDouble(), Z = (float)random.NextDouble(), W = (float)random.NextDouble(),
        };
    }

    public struct Stats : IComponent { public Attributes Value; }
    public struct BaseStats : IComponent { public Attributes Value; }
    public struct Bonus : IComponent { public Attributes Value; }
    public struct Health : IComponent { public int Value; }
    public struct Level : IComponent { public int Value; }
    public struct Pose : IComponent { public Matrix Value; }
    public struct PoseLast : IComponent { public Matrix Value; }
    public struct Visible : IComponent { public int Value; }
    public struct Spin : IComponent { public Quat Value; }
    public struct SpinGoal : IComponent { public Quat Value; }
    public struct Weight : IComponent { public float Value; }
    public struct Facing : IComponent { public Vector4 Value; }
    public struct FacingSent : IComponent { public Vector4 Value; }
    public struct Dirty : IComponent { public int Value; }
    public struct Mirrored : IComponent { public Vector4 Value; }
}

public static class Wholes
{
    private const int Cap = 999;

    [ForEach]
    public static void Recompute(ref WholeValueBenchmark.Stats stats, in WholeValueBenchmark.BaseStats b, in WholeValueBenchmark.Bonus bonus)
    {
        stats.Value.Hp = Math.Min(b.Value.Hp + bonus.Value.Hp, Cap);
        stats.Value.Mana = Math.Min(b.Value.Mana + bonus.Value.Mana, Cap);
        stats.Value.Attack = Math.Min(b.Value.Attack + bonus.Value.Attack, Cap);
        stats.Value.Defense = Math.Min(b.Value.Defense + bonus.Value.Defense, Cap);
        stats.Value.Speed = Math.Min(b.Value.Speed + bonus.Value.Speed, Cap);
        stats.Value.Crit = Math.Min(b.Value.Crit + bonus.Value.Crit, Cap);
        stats.Value.Dodge = Math.Min(b.Value.Dodge + bonus.Value.Dodge, Cap);
        stats.Value.Luck = Math.Min(b.Value.Luck + bonus.Value.Luck, Cap);
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void RecomputeRows(ref WholeValueBenchmark.Stats stats, in WholeValueBenchmark.BaseStats b, in WholeValueBenchmark.Bonus bonus)
    {
        stats.Value.Hp = Math.Min(b.Value.Hp + bonus.Value.Hp, Cap);
        stats.Value.Mana = Math.Min(b.Value.Mana + bonus.Value.Mana, Cap);
        stats.Value.Attack = Math.Min(b.Value.Attack + bonus.Value.Attack, Cap);
        stats.Value.Defense = Math.Min(b.Value.Defense + bonus.Value.Defense, Cap);
        stats.Value.Speed = Math.Min(b.Value.Speed + bonus.Value.Speed, Cap);
        stats.Value.Crit = Math.Min(b.Value.Crit + bonus.Value.Crit, Cap);
        stats.Value.Dodge = Math.Min(b.Value.Dodge + bonus.Value.Dodge, Cap);
        stats.Value.Luck = Math.Min(b.Value.Luck + bonus.Value.Luck, Cap);
    }

    [ForEach]
    public static void Grow(ref WholeValueBenchmark.Stats stats, in WholeValueBenchmark.BaseStats b, in WholeValueBenchmark.Level level)
    {
        stats.Value.Hp = b.Value.Hp * level.Value;
        stats.Value.Mana = b.Value.Mana * level.Value;
        stats.Value.Attack = b.Value.Attack * level.Value;
        stats.Value.Defense = b.Value.Defense * level.Value;
        stats.Value.Speed = b.Value.Speed * level.Value;
        stats.Value.Crit = b.Value.Crit * level.Value;
        stats.Value.Dodge = b.Value.Dodge * level.Value;
        stats.Value.Luck = b.Value.Luck * level.Value;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void GrowRows(ref WholeValueBenchmark.Stats stats, in WholeValueBenchmark.BaseStats b, in WholeValueBenchmark.Level level)
    {
        stats.Value.Hp = b.Value.Hp * level.Value;
        stats.Value.Mana = b.Value.Mana * level.Value;
        stats.Value.Attack = b.Value.Attack * level.Value;
        stats.Value.Defense = b.Value.Defense * level.Value;
        stats.Value.Speed = b.Value.Speed * level.Value;
        stats.Value.Crit = b.Value.Crit * level.Value;
        stats.Value.Dodge = b.Value.Dodge * level.Value;
        stats.Value.Luck = b.Value.Luck * level.Value;
    }

    // by hand: one row a 256-bit vector times its level's broadcast
    [ForEach]
    internal static void GrowBatch(Span<WholeValueBenchmark.Stats> stats, ReadOnlySpan<WholeValueBenchmark.BaseStats> b, ReadOnlySpan<WholeValueBenchmark.Level> level)
    {
        ref int s = ref Unsafe.As<WholeValueBenchmark.Stats, int>(ref MemoryMarshal.GetReference(stats));
        ref int r = ref Unsafe.As<WholeValueBenchmark.BaseStats, int>(ref MemoryMarshal.GetReference(b));
        if (!Vector256.IsHardwareAccelerated)
        {
            for (int k = 0; k < stats.Length; k++) GrowRows(ref stats[k], in b[k], in level[k]);
            return;
        }
        for (int k = 0; k < stats.Length; k++)
        {
            nuint at = (nuint)k * 8;
            (Vector256.LoadUnsafe(ref r, at) * Vector256.Create(level[k].Value)).StoreUnsafe(ref s, at);
        }
    }

    [ForEach]
    public static void Snapshot(ref WholeValueBenchmark.PoseLast last, in WholeValueBenchmark.Pose pose) => last.Value = pose.Value;

    [ForEach(SimdMode = SimdMode.Off)]
    public static void SnapshotRows(ref WholeValueBenchmark.PoseLast last, in WholeValueBenchmark.Pose pose) => last.Value = pose.Value;

    // the best form by hand: the run's rows as one memory copy
    [ForEach]
    internal static void SnapshotBatch(Span<WholeValueBenchmark.PoseLast> last, ReadOnlySpan<WholeValueBenchmark.Pose> pose) =>
        MemoryMarshal.Cast<WholeValueBenchmark.Pose, WholeValueBenchmark.PoseLast>(pose).CopyTo(last);

    [ForEach]
    public static void Respawn(ref WholeValueBenchmark.Stats stats, in WholeValueBenchmark.BaseStats b, in WholeValueBenchmark.Health health)
    {
        if (health.Value <= 0) stats.Value = b.Value;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void RespawnRows(ref WholeValueBenchmark.Stats stats, in WholeValueBenchmark.BaseStats b, in WholeValueBenchmark.Health health)
    {
        if (health.Value <= 0) stats.Value = b.Value;
    }

    // by hand: one row a 256-bit vector, selected whole by its health's mask (no branch per row)
    [ForEach]
    internal static void RespawnBatch(Span<WholeValueBenchmark.Stats> stats, ReadOnlySpan<WholeValueBenchmark.BaseStats> b, ReadOnlySpan<WholeValueBenchmark.Health> health)
    {
        ref int s = ref Unsafe.As<WholeValueBenchmark.Stats, int>(ref MemoryMarshal.GetReference(stats));
        ref int r = ref Unsafe.As<WholeValueBenchmark.BaseStats, int>(ref MemoryMarshal.GetReference(b));
        if (!Vector256.IsHardwareAccelerated)
        {
            for (int k = 0; k < stats.Length; k++) if (health[k].Value <= 0) stats[k].Value = b[k].Value;
            return;
        }
        for (int k = 0; k < stats.Length; k++)
        {
            var mask = Vector256.Create(health[k].Value <= 0 ? -1 : 0);
            nuint at = (nuint)k * 8;
            Vector256.ConditionalSelect(mask, Vector256.LoadUnsafe(ref r, at), Vector256.LoadUnsafe(ref s, at)).StoreUnsafe(ref s, at);
        }
    }

    [ForEach]
    public static void Show(ref WholeValueBenchmark.PoseLast last, in WholeValueBenchmark.Pose pose, in WholeValueBenchmark.Visible visible)
    {
        if (visible.Value != 0) last.Value = pose.Value;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void ShowRows(ref WholeValueBenchmark.PoseLast last, in WholeValueBenchmark.Pose pose, in WholeValueBenchmark.Visible visible)
    {
        if (visible.Value != 0) last.Value = pose.Value;
    }

    [ForEach]
    public static void Turn(ref WholeValueBenchmark.Spin spin, in WholeValueBenchmark.SpinGoal goal, in WholeValueBenchmark.Weight weight)
    {
        if (weight.Value > 0.5f) spin.Value = goal.Value;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void TurnRows(ref WholeValueBenchmark.Spin spin, in WholeValueBenchmark.SpinGoal goal, in WholeValueBenchmark.Weight weight)
    {
        if (weight.Value > 0.5f) spin.Value = goal.Value;
    }

    [ForEach]
    public static void Sync(ref WholeValueBenchmark.FacingSent sent, ref WholeValueBenchmark.Dirty dirty, in WholeValueBenchmark.Facing facing)
    {
        if (facing.Value != sent.Value)
        {
            sent.Value = facing.Value;
            dirty.Value = 1;
        }
    }

    // Sync's form whose rows always pass: the copy kept is the facing negated, which differs from the facing again
    [ForEach]
    public static void Mirror(ref WholeValueBenchmark.Mirrored mirrored, ref WholeValueBenchmark.Dirty dirty, in WholeValueBenchmark.Facing facing)
    {
        if (facing.Value != mirrored.Value)
        {
            mirrored.Value = -facing.Value;
            dirty.Value = 1;
        }
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void MirrorRows(ref WholeValueBenchmark.Mirrored mirrored, ref WholeValueBenchmark.Dirty dirty, in WholeValueBenchmark.Facing facing)
    {
        if (facing.Value != mirrored.Value)
        {
            mirrored.Value = -facing.Value;
            dirty.Value = 1;
        }
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void SyncRows(ref WholeValueBenchmark.FacingSent sent, ref WholeValueBenchmark.Dirty dirty, in WholeValueBenchmark.Facing facing)
    {
        if (facing.Value != sent.Value)
        {
            sent.Value = facing.Value;
            dirty.Value = 1;
        }
    }
}
