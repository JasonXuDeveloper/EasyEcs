using System;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>Eight int stats: a whole value of 32 bytes.</summary>
public struct Stat8 { public int Hp, Mana, Attack, Defense, Speed, Crit, Dodge, Luck; }

/// <summary>A 4x4 matrix: a whole value of 64 bytes of floats.</summary>
public struct Mat16 { public float M11, M12, M13, M14, M21, M22, M23, M24, M31, M32, M33, M34, M41, M42, M43, M44; }

/// <summary>Eight floats: 32 bytes.</summary>
public struct Oct8 { public float A, B, C, D, E, F, G, H; }

/// <summary>Six floats (two Vector3s): 24 bytes, not a power of two of lanes.</summary>
public struct Hex6 { public Vector3 From, To; }

/// <summary>Eight doubles: 64 bytes of 8-byte lanes.</summary>
public struct Dbl8 { public double A, B, C, D, E, F, G, H; }

public struct Stat : IComponent { public Stat8 Value; }
public struct StatBase : IComponent { public Stat8 Value; }
public struct StatBonus : IComponent { public Stat8 Value; }
public struct LifeLeft : IComponent { public int Value; }
public struct Pose16 : IComponent { public Mat16 Value; }
public struct Pose16Last : IComponent { public Mat16 Value; }
public struct Shown : IComponent { public int Value; }
public struct Gain8 : IComponent { public Oct8 Value; }
public struct GainScale : IComponent { public float Value; }
public struct Span6 : IComponent { public Hex6 Value; }
public struct Span6Step : IComponent { public Hex6 Value; }
public struct Wide8 : IComponent { public Dbl8 Value; }
public struct Wide8Goal : IComponent { public Dbl8 Value; }
public struct Gate8 : IComponent { public double Value; }
public struct Facing4 : IComponent { public Vector4 Value; }
public struct Facing4Sent : IComponent { public Vector4 Value; }
public struct Changed4 : IComponent { public int Value; }
public struct Fade16 : IComponent { public float Value; }
public struct Spin4 : IComponent { public Vector4 Value; }
public struct Spin4Goal : IComponent { public Vector4 Value; }
public struct Sway2 : IComponent { public Vector2 Value; }
public struct Sway2Step : IComponent { public Vector2 Value; }

/// <summary>
/// Whole values as one lane per field (lane-kernel.md, "Shape 12"): a component of 5 to 16 lanes of one type walked as
/// a flat loop of n lanes per row, beside components of one field whose row's value each of the row's lanes reads
/// (spread: LoadRows), 4- and 8-byte lanes, their masked words too (shape 30); and a Vector4's == / != as the and of its fields' equalities.
/// </summary>
[EcsSystem]
public ref struct WholeValueSystem
{
    [ForEach] static void Recompute(ref Stat s, in StatBase b, in StatBonus bonus)
    {
        s.Value.Hp = Math.Min(b.Value.Hp + bonus.Value.Hp, 999);
        s.Value.Mana = Math.Min(b.Value.Mana + bonus.Value.Mana, 999);
        s.Value.Attack = Math.Min(b.Value.Attack + bonus.Value.Attack, 999);
        s.Value.Defense = Math.Min(b.Value.Defense + bonus.Value.Defense, 999);
        s.Value.Speed = Math.Min(b.Value.Speed + bonus.Value.Speed, 999);
        s.Value.Crit = Math.Min(b.Value.Crit + bonus.Value.Crit, 999);
        s.Value.Dodge = Math.Min(b.Value.Dodge + bonus.Value.Dodge, 999);
        s.Value.Luck = Math.Min(b.Value.Luck + bonus.Value.Luck, 999);
    }
    [ForEach] static void Snapshot(ref Pose16Last last, in Pose16 pose) => last.Value = pose.Value;
    [ForEach] static void Respawn(ref Stat s, in StatBase b, in LifeLeft life) { if (life.Value <= 0) s.Value = b.Value; }
    [ForEach] static void Show(ref Pose16Last last, in Pose16 pose, in Shown shown) { if (shown.Value != 0) last.Value = pose.Value; }
    [ForEach] static void Grow(ref Gain8 g, in GainScale k)
    {
        g.Value.A *= k.Value; g.Value.B *= k.Value; g.Value.C *= k.Value; g.Value.D *= k.Value;
        g.Value.E *= k.Value; g.Value.F *= k.Value; g.Value.G *= k.Value; g.Value.H *= k.Value;
    }
    [ForEach] static void Stride(ref Span6 s, in Span6Step step)
    {
        s.Value.From += step.Value.From;
        s.Value.To += step.Value.To;
    }
    [ForEach] static void Reach(ref Wide8 w, in Wide8Goal goal, in Gate8 gate) { if (gate.Value > 0.5) w.Value = goal.Value; }
    [ForEach] static void Pull(ref Wide8 w, in Wide8Goal goal, in Gate8 gate)
    {
        w.Value.A += (goal.Value.A - w.Value.A) * gate.Value; w.Value.B += (goal.Value.B - w.Value.B) * gate.Value;
        w.Value.C += (goal.Value.C - w.Value.C) * gate.Value; w.Value.D += (goal.Value.D - w.Value.D) * gate.Value;
        w.Value.E += (goal.Value.E - w.Value.E) * gate.Value; w.Value.F += (goal.Value.F - w.Value.F) * gate.Value;
        w.Value.G += (goal.Value.G - w.Value.G) * gate.Value; w.Value.H += (goal.Value.H - w.Value.H) * gate.Value;
    }
    [ForEach] static void Sync(ref Facing4Sent sent, ref Changed4 changed, in Facing4 facing)
    {
        if (facing.Value != sent.Value)
        {
            sent.Value = facing.Value;
            changed.Value = 1;
        }
    }
    [ForEach] static void Same(ref Changed4 changed, in Facing4 facing, in Facing4Sent sent) { if (facing.Value == sent.Value) changed.Value = 0; }
    [ForEach] static void Fade(ref Pose16Last last, in Fade16 f)
    {
        last.Value.M11 *= f.Value; last.Value.M12 *= f.Value; last.Value.M13 *= f.Value; last.Value.M14 *= f.Value;
        last.Value.M21 *= f.Value; last.Value.M22 *= f.Value; last.Value.M23 *= f.Value; last.Value.M24 *= f.Value;
        last.Value.M31 *= f.Value; last.Value.M32 *= f.Value; last.Value.M33 *= f.Value; last.Value.M34 *= f.Value;
        last.Value.M41 *= f.Value; last.Value.M42 *= f.Value; last.Value.M43 *= f.Value; last.Value.M44 *= f.Value;
    }
    [ForEach] static void Turn(ref Spin4 spin, in Spin4Goal goal, in Fade16 w) { if (w.Value > 0.5f) spin.Value = goal.Value; }
    [ForEach] static void Drift(ref Sway2 d, in Sway2Step step, in Fade16 w) => d.Value += step.Value * w.Value;
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct WholeValueRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Recompute(ref Stat s, in StatBase b, in StatBonus bonus)
    {
        s.Value.Hp = Math.Min(b.Value.Hp + bonus.Value.Hp, 999);
        s.Value.Mana = Math.Min(b.Value.Mana + bonus.Value.Mana, 999);
        s.Value.Attack = Math.Min(b.Value.Attack + bonus.Value.Attack, 999);
        s.Value.Defense = Math.Min(b.Value.Defense + bonus.Value.Defense, 999);
        s.Value.Speed = Math.Min(b.Value.Speed + bonus.Value.Speed, 999);
        s.Value.Crit = Math.Min(b.Value.Crit + bonus.Value.Crit, 999);
        s.Value.Dodge = Math.Min(b.Value.Dodge + bonus.Value.Dodge, 999);
        s.Value.Luck = Math.Min(b.Value.Luck + bonus.Value.Luck, 999);
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Snapshot(ref Pose16Last last, in Pose16 pose) => last.Value = pose.Value;
    [ForEach(SimdMode = SimdMode.Off)] static void Respawn(ref Stat s, in StatBase b, in LifeLeft life) { if (life.Value <= 0) s.Value = b.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Show(ref Pose16Last last, in Pose16 pose, in Shown shown) { if (shown.Value != 0) last.Value = pose.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Grow(ref Gain8 g, in GainScale k)
    {
        g.Value.A *= k.Value; g.Value.B *= k.Value; g.Value.C *= k.Value; g.Value.D *= k.Value;
        g.Value.E *= k.Value; g.Value.F *= k.Value; g.Value.G *= k.Value; g.Value.H *= k.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Stride(ref Span6 s, in Span6Step step)
    {
        s.Value.From += step.Value.From;
        s.Value.To += step.Value.To;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Reach(ref Wide8 w, in Wide8Goal goal, in Gate8 gate) { if (gate.Value > 0.5) w.Value = goal.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Pull(ref Wide8 w, in Wide8Goal goal, in Gate8 gate)
    {
        w.Value.A += (goal.Value.A - w.Value.A) * gate.Value; w.Value.B += (goal.Value.B - w.Value.B) * gate.Value;
        w.Value.C += (goal.Value.C - w.Value.C) * gate.Value; w.Value.D += (goal.Value.D - w.Value.D) * gate.Value;
        w.Value.E += (goal.Value.E - w.Value.E) * gate.Value; w.Value.F += (goal.Value.F - w.Value.F) * gate.Value;
        w.Value.G += (goal.Value.G - w.Value.G) * gate.Value; w.Value.H += (goal.Value.H - w.Value.H) * gate.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Sync(ref Facing4Sent sent, ref Changed4 changed, in Facing4 facing)
    {
        if (facing.Value != sent.Value)
        {
            sent.Value = facing.Value;
            changed.Value = 1;
        }
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Same(ref Changed4 changed, in Facing4 facing, in Facing4Sent sent) { if (facing.Value == sent.Value) changed.Value = 0; }
    [ForEach(SimdMode = SimdMode.Off)] static void Fade(ref Pose16Last last, in Fade16 f)
    {
        last.Value.M11 *= f.Value; last.Value.M12 *= f.Value; last.Value.M13 *= f.Value; last.Value.M14 *= f.Value;
        last.Value.M21 *= f.Value; last.Value.M22 *= f.Value; last.Value.M23 *= f.Value; last.Value.M24 *= f.Value;
        last.Value.M31 *= f.Value; last.Value.M32 *= f.Value; last.Value.M33 *= f.Value; last.Value.M34 *= f.Value;
        last.Value.M41 *= f.Value; last.Value.M42 *= f.Value; last.Value.M43 *= f.Value; last.Value.M44 *= f.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Turn(ref Spin4 spin, in Spin4Goal goal, in Fade16 w) { if (w.Value > 0.5f) spin.Value = goal.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Drift(ref Sway2 d, in Sway2Step step, in Fade16 w) => d.Value += step.Value * w.Value;
}

/// <summary>
/// Sync as a pass of its own (an entry point, no fused walk): its whole runs take Vector512 alone, and below AVX-512 the
/// rows compared as they lie, two a Vector256, the method on the rows of a vector where any differs (shape 33; under
/// SSE the method's own job, shape 32), against the method row by row; Settle the same over a Vector2, four rows a
/// Vector256.
/// </summary>
public static class WholeSolo
{
    [ForEach]
    public static void Sync(ref Facing4Sent sent, ref Changed4 changed, in Facing4 facing)
    {
        if (facing.Value != sent.Value)
        {
            sent.Value = facing.Value;
            changed.Value = 1;
        }
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void SyncRows(ref Facing4Sent sent, ref Changed4 changed, in Facing4 facing)
    {
        if (facing.Value != sent.Value)
        {
            sent.Value = facing.Value;
            changed.Value = 1;
        }
    }

    [ForEach]
    public static void Settle(ref Sway2 d, in Sway2Step step) { if (step.Value != d.Value) d.Value = step.Value; }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void SettleRows(ref Sway2 d, in Sway2Step step) { if (step.Value != d.Value) d.Value = step.Value; }
}

/// <summary>
/// The whole-value jobs against the methods row by row, bit for bit (any NaN equal to any NaN: KernelTests.Same): every
/// length to past a 512-bit vector of rows of every width, long runs, and masked words (rows whose read component is
/// disabled); and LoadRows at each width and lane size.
/// </summary>
public class WholeValueTests
{
    private static readonly int[] Lengths = [.. Enumerable.Range(0, 70), 255, 1000, 1021];

    [Test]
    public void WholeValuesTakeAVectorLoop()
    {
        using var world = new World();
        world.AddSystem<WholeValueSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        string all = string.Join("\n", loops);
        string Of(string name) => loops.Single(l => l.StartsWith(name + ":"));
        Assert.That(loops, Has.Length.EqualTo(13), all);
        // arithmetic on each lane of a whole value, beside a row's value too: a flat loop, its masked words too (shape
        // 30: 8 lanes a row, two rows a Vector512 of 4-byte lanes; 16 lanes, one; 8 of 8 bytes, one)
        foreach (var name in new[] { "Recompute", "Grow", "Pull", "Fade" })
            Assert.That(Of(name), Does.Contain(": vector (").And.Contain("flat").And.Contain("masked words vector"), all);
        // a flat job of 4-byte lanes reading its components (no column it only writes) walks the lane kernel
        Assert.That(Of("Grow"), Does.Contain("lane kernel"), all);
        // a whole value only copied: the method's struct copy is already vector moves
        Assert.That(Of("Snapshot"), Does.Contain(": scalar (").And.Contain("only copies whole values"), all);
        // a whole value written under a condition: the method copies the passing rows alone
        foreach (var name in new[] { "Show", "Reach" })
            Assert.That(Of(name), Does.Contain(": scalar (").And.Contain("writes a whole value under a condition"), all);
        // the same of two rows a Vector512 (32 bytes a row): stored under the select's mask, AVX-512's alone (shape 32)
        Assert.That(Of("Respawn"), Does.Contain(": vector (Vector512 only: AVX-512's masked stores)").And.Contain("flat").And.Contain("masked words vector"), all);
        // a statement on a Vector3 of the whole value is three lanes at once: no flat loop, and the reason says why
        Assert.That(Of("Stride"), Does.Contain("scalar (component Span6 has 6 fields").And.Contain("every statement on one lane of each whole value"), all);
        // a Vector4's == / != is the and of its fields' equalities / the or of their inequalities (shape 32)
        // its != of two whole columns below AVX-512: the rows compared as they lie (shape 33); an == keeps the method there
        Assert.That(Of("Sync"), Does.Contain(": vector (whole runs Vector512 or rows compared in Vector256, masked words Vector512 or Vector<").And.Contain("masked words vector"), all);
        Assert.That(Of("Same"), Does.Contain(": vector (whole runs Vector512, masked words Vector512 or Vector<").And.Contain("masked words vector"), all);
        // a flat loop of 2 or 4 fields beside a row's value of one field spread over the row's lanes (shape 32): its
        // whole runs the flat lane kernel, its masked words the interleaved loops
        foreach (var name in new[] { "Turn", "Drift" })
            Assert.That(Of(name), Does.Contain(": vector (").And.Contain("flat").And.Contain("lane kernel").And.Contain("masked words vector"), all);
    }

    [TestCaseSource(nameof(Lengths))]
    public void WholeValuesMatchTheMethodBitForBit(int count)
    {
        foreach (int holes in new[] { 0, 1, 2, 3 })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<WholeValueSystem>();
            scalar.AddSystem<WholeValueRows>();
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                var a = All(vector);
                var b = All(scalar);
                Assert.That(a.Count, Is.EqualTo(b.Count));
                for (int k = 0; k < a.Count; k++)
                    Assert.That(Row(a[k]), Is.EqualTo(Row(b[k])), $"{count} rows{(holes > 0 ? $", masked words {holes}" : "")}, round {round}, row {k}");
            }
        }
    }

    [Test]
    public void LoadRowsSpreadsEachRowOverItsLanes()
    {
        foreach (int n in new[] { 1, 2, 4, 8, 16, 32 })
        {
            Check<Lane512<int>, int>(n);
            Check<Lane256<int>, int>(n);
            Check<Lane128<int>, int>(n);
            Check<Lane512<float>, float>(n);
            Check<Lane256<float>, float>(n);
            Check<Lane128<float>, float>(n);
            Check<Lane512<long>, long>(n);
            Check<Lane256<long>, long>(n);
            Check<Lane128<long>, long>(n);
            Check<Lane512<double>, double>(n);
            Check<Lane256<double>, double>(n);
            Check<Lane128<double>, double>(n);
        }

        static void Check<L, T>(int n) where L : struct, ILane<L, T> where T : unmanaged
        {
            var rows = new T[64];
            new Random(n).NextBytes(MemoryMarshal.AsBytes(rows.AsSpan()));
            var spread = L.Spread(n);
            for (int lane = 0; lane + L.Count <= rows.Length * n && lane < 4096; lane += L.Count)
            {
                var lanes = L.LoadRows(ref rows[0], lane, n, spread);
                for (int j = 0; j < L.Count; j++)
                {
                    T expected = rows[(lane + j) / n], actual = L.Element(lanes, j);
                    Assert.That(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in actual)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in expected))), Is.True,
                        $"{typeof(L).Name}, {n} lanes a row, lane {lane + j}");
                }
            }
        }
    }

    [Test]
    public void AMaskedWordsRowLanesAreItsRowsBits()
    {
        var random = new Random(30);
        foreach (int n in new[] { 2, 4, 8 })
        {
            var bits = Interleaved.RowBits32In512(n);
            for (int round = 0; round < 64; round++)
            {
                ulong word = round switch { 0 => 0, 1 => ulong.MaxValue, _ => (ulong)random.NextInt64() ^ ((ulong)random.Next() << 63) };
                for (int lane = 0; lane < 64 * n; lane += Vector512<int>.Count)
                {
                    var mask = Interleaved.RowLanes32In512(word, lane, n, bits);
                    for (int j = 0; j < Vector512<int>.Count; j++)
                        Assert.That(mask[j], Is.EqualTo((word >> ((lane + j) / n) & 1) != 0 ? -1 : 0), $"{n} lanes a row, lane {lane + j}");
                }
            }
        }
    }

    [TestCaseSource(nameof(Lengths))]
    public void ASyncPassOfItsOwnMatchesTheMethod(int count)
    {
        foreach (int holes in new[] { 0, 1, 2 })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            for (int round = 0; round < 3; round++)
            {
                WholeSolo.Sync(vector);
                WholeSolo.SyncRows(scalar);
                WholeSolo.Settle(vector);
                WholeSolo.SettleRows(scalar);
                var a = All(vector);
                var b = All(scalar);
                Assert.That(a.Count, Is.EqualTo(b.Count));
                for (int k = 0; k < a.Count; k++)
                    Assert.That(Row(a[k]), Is.EqualTo(Row(b[k])), $"{count} rows{(holes > 0 ? $", masked words {holes}" : "")}, round {round}, row {k}");
            }
        }
    }

    [Test]
    public void StoreSelectedWritesTheMasksLanesAlone()
    {
        if (!System.Runtime.Intrinsics.X86.Avx512F.IsSupported) Assert.Ignore("AVX-512 only");
        Check<int>(k => k * 7 - 3);
        Check<float>(k => k * 0.5f - 9);
        Check<long>(k => (long)k << 40);
        Check<double>(k => k / 3.0);

        static void Check<T>(Func<int, T> of) where T : unmanaged
        {
            var random = new Random(typeof(T).Name.Length);
            for (int round = 0; round < 64; round++)
            {
                int count = Vector512<T>.Count, at = random.Next(4);
                var memory = Enumerable.Range(0, count + 8).Select(k => of(-k - 1)).ToArray();
                var before = (T[])memory.Clone();
                var value = Vector512.Create(Enumerable.Range(0, count).Select(of).ToArray());
                var lanes = Enumerable.Range(0, count).Select(_ => random.Next(2) == 1).ToArray();
                // all bits set where the lane is stored, a sign bit alone in some lanes too, as a comparison's or not
                var mask = Vector512.Create(Enumerable.Range(0, count).Select(k => Bits<T>(lanes[k] ? (k % 3 == 0 ? -1L : long.MinValue) : k % 5)).ToArray());
                Interleaved.StoreSelected(mask, value, ref memory[0], (nuint)at);
                for (int k = 0; k < memory.Length; k++)
                {
                    int lane = k - at;
                    T expected = lane >= 0 && lane < count && lanes[lane] ? value[lane] : before[k];
                    Assert.That(memory[k], Is.EqualTo(expected), $"{typeof(T).Name}, round {round}, element {k}");
                }
            }
        }

        static T Bits<T>(long bits) where T : unmanaged
        {
            if (System.Runtime.CompilerServices.Unsafe.SizeOf<T>() == 8) return System.Runtime.CompilerServices.Unsafe.As<long, T>(ref bits);
            int narrow = bits == long.MinValue ? int.MinValue : (int)bits;
            return System.Runtime.CompilerServices.Unsafe.As<int, T>(ref narrow);
        }
    }

    [Test]
    public void TheEmittedLoopsSpreadEachRowOverItsLanes()
    {
        var rows = Enumerable.Range(0, 64).Select(k => k * 3 - 7).ToArray();
        foreach (int n in new[] { 2, 4, 8, 16 })
            for (int lane = 0; lane + Vector512<int>.Count <= rows.Length * n; lane += Vector512<int>.Count)
            {
                var wide = Interleaved.RowsIn512(ref rows[0], lane, n, Interleaved.SpreadIn512<int>(n));
                for (int j = 0; j < Vector512<int>.Count; j++) Assert.That(wide[j], Is.EqualTo(rows[(lane + j) / n]), $"512 bits, {n} a row, lane {lane + j}");
                if (lane % Vector<int>.Count != 0) continue;
                var narrow = Interleaved.Rows(ref rows[0], lane, n, Interleaved.Spread<int>(n));
                for (int j = 0; j < Vector<int>.Count; j++) Assert.That(narrow[j], Is.EqualTo(rows[(lane + j) / n]), $"Vector<T>, {n} a row, lane {lane + j}");
            }
    }

    // holes: 0 none; 1 every third row out (a vector of two rows with one passing); 2 every third pair of rows out (a
    // vector of two rows with none passing, which the masked loop skips); 3 every third row's components disabled
    private static World Make(int count, int holes)
    {
        var world = new World();
        var random = new Random(count);
        world.Reserve<Stat, StatBase, StatBonus, LifeLeft, Pose16, Pose16Last, Shown>(count);
        for (int i = 0; i < count; i++)
        {
            var e = world.CreateEntity(new Stat { Value = Stats(random) }, new StatBase { Value = Stats(random) }, new StatBonus { Value = Stats(random) },
                new LifeLeft { Value = random.Next(-3, 4) }, new Pose16 { Value = Matrix(random, i) }, new Pose16Last { Value = Matrix(random, i + 1) },
                new Shown { Value = random.Next(3) - 1 });
            e.Set(new Gain8 { Value = Octet(random, i) }, new GainScale { Value = KernelTests.NextFloat(random, i + 2) },
                new Span6 { Value = new Hex6 { From = Vector3(random, i), To = Vector3(random, i + 1) } },
                new Span6Step { Value = new Hex6 { From = Vector3(random, i + 2), To = Vector3(random, i + 3) } });
            e.Set(new Wide8 { Value = Doubles(random, i) }, new Wide8Goal { Value = Doubles(random, i + 1) }, new Gate8 { Value = i % 9 == 0 ? double.NaN : random.NextDouble() });
            // a facing equal to the one sent on some rows, unequal by one field, or by a NaN or the zeros' sign
            var facing = new Vector4(KernelTests.NextFloat(random, i), KernelTests.NextFloat(random, i + 1), KernelTests.NextFloat(random, i + 2), KernelTests.NextFloat(random, i + 3));
            var sent = (i % 4) switch { 0 => facing, 1 => facing with { Z = facing.Z + 1 }, 2 => facing with { X = facing.X == 0 ? -facing.X : facing.X }, _ => new Vector4(KernelTests.NextFloat(random, i + 4)) };
            e.Set(new Facing4 { Value = facing }, new Facing4Sent { Value = sent }, new Changed4 { Value = random.Next(2) }, new Fade16 { Value = KernelTests.NextFloat(random, i + 5) });
            e.Set(new Spin4 { Value = new Vector4(KernelTests.NextFloat(random, i + 6), KernelTests.NextFloat(random, i + 7), KernelTests.NextFloat(random, i + 8), KernelTests.NextFloat(random, i + 9)) },
                new Spin4Goal { Value = new Vector4(KernelTests.NextFloat(random, i + 10), KernelTests.NextFloat(random, i + 11), KernelTests.NextFloat(random, i + 12), KernelTests.NextFloat(random, i + 13)) },
                new Sway2 { Value = new Vector2(KernelTests.NextFloat(random, i + 14), KernelTests.NextFloat(random, i + 15)) },
                new Sway2Step { Value = new Vector2(KernelTests.NextFloat(random, i + 16), KernelTests.NextFloat(random, i + 17)) });
            // a component the methods read removed in place leaves its row out: the table's words of rows are masked (its
            // presence bits; a disabled component moves its row to the table of its Disabled<T> tag, where no row passes)
            if (holes is 1 or 2 && (holes == 1 ? i % 3 == 1 : i / 2 % 3 == 1))
            {
                e.Remove<StatBonus>();
                e.Remove<LifeLeft>();
                e.Remove<Pose16>();
                e.Remove<GainScale>();
                e.Remove<Span6Step>();
                e.Remove<Gate8>();
                e.Remove<Facing4>();
                e.Remove<Fade16>();
            }
            if (holes == 3 && i % 3 == 1)
            {
                e.Disable<StatBonus>();
                e.Disable<LifeLeft>();
                e.Disable<Pose16>();
                e.Disable<GainScale>();
                e.Disable<Span6Step>();
                e.Disable<Gate8>();
                e.Disable<Facing4>();
                e.Disable<Fade16>();
            }
        }
        return world;
    }

    private static Stat8 Stats(Random r) => new()
    {
        Hp = r.Next(-2000, 2000), Mana = r.Next(600), Attack = r.Next(), Defense = r.Next(int.MinValue, 0), Speed = r.Next(1000),
        Crit = int.MaxValue - r.Next(3), Dodge = r.Next(-5, 5), Luck = r.Next(),
    };

    private static Mat16 Matrix(Random r, int i)
    {
        var m = new Mat16();
        var lanes = MemoryMarshal.CreateSpan(ref m.M11, 16);
        for (int k = 0; k < 16; k++) lanes[k] = KernelTests.NextFloat(r, i + k);
        return m;
    }

    private static Oct8 Octet(Random r, int i)
    {
        var o = new Oct8();
        var lanes = MemoryMarshal.CreateSpan(ref o.A, 8);
        for (int k = 0; k < 8; k++) lanes[k] = KernelTests.NextFloat(r, i + k);
        return o;
    }

    private static Dbl8 Doubles(Random r, int i)
    {
        var d = new Dbl8();
        var lanes = MemoryMarshal.CreateSpan(ref d.A, 8);
        for (int k = 0; k < 8; k++) lanes[k] = (i + k) % 7 == 0 ? double.NaN : r.NextDouble() * 200 - 100;
        return d;
    }

    private static Vector3 Vector3(Random r, int i) => new(KernelTests.NextFloat(r, i), KernelTests.NextFloat(r, i + 1), KernelTests.NextFloat(r, i + 2));

    // A row's components as bits, every NaN one value (which NaN an operation of two returns is not defined).
    private static System.Collections.Generic.List<Entity> All(World world)
    {
        var all = new System.Collections.Generic.List<Entity>();
        foreach (var e in world.Entities) all.Add(e);
        return all;
    }

    private static string Row(Entity e)
    {
        var text = new System.Text.StringBuilder();
        void Add<T>(in T value) where T : unmanaged
        {
            var bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value));
            if (typeof(T) == typeof(Mat16) || typeof(T) == typeof(Oct8) || typeof(T) == typeof(Hex6) || typeof(T) == typeof(Vector4) || typeof(T) == typeof(Vector2))
                foreach (var f in MemoryMarshal.Cast<byte, float>(bytes)) text.Append(float.IsNaN(f) ? "NaN" : BitConverter.SingleToInt32Bits(f).ToString()).Append(',');
            else if (typeof(T) == typeof(Dbl8))
                foreach (var d in MemoryMarshal.Cast<byte, double>(bytes)) text.Append(double.IsNaN(d) ? "NaN" : BitConverter.DoubleToInt64Bits(d).ToString()).Append(',');
            else text.Append(Convert.ToHexString(bytes)).Append(',');
            text.Append(';');
        }
        Add(e.Read<Stat>().Value);
        Add(e.Read<Pose16Last>().Value);
        Add(e.Read<Gain8>().Value);
        Add(e.Read<Span6>().Value);
        Add(e.Read<Wide8>().Value);
        Add(e.Read<Facing4Sent>().Value);
        Add(e.Read<Changed4>().Value);
        Add(e.Read<Spin4>().Value);
        Add(e.Read<Sway2>().Value);
        return text.ToString();
    }
}
