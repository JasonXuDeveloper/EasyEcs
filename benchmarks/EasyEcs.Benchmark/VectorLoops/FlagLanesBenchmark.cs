using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Methods over enum and bool components. Before enums and bools had lanes these methods ran row by row (<c>*Scalar</c>:
/// the same method with <c>SimdMode.Off</c>, the loop they had); now each is a vector loop of 1-byte lanes
/// (<c>*Vector</c>). <c>Enum</c> sets a byte enum from two byte components; <c>Bool</c> writes a bool from a comparison
/// and itself; <c>BoolRead</c> writes a byte under a bool; <c>Calm</c> sets an enum where two bools are both false (a
/// select under <c>~a &amp; ~b</c>, its arms swapped over <c>a | b</c> by the lane kernel), also by hand
/// (<c>CalmHandWritten</c>: 256-bit vectors of the three columns). <c>*Holes*</c> run Enum and Bool over a second world
/// where every eighth row lacks its <c>Fear</c> (presence holes: every word of rows is a masked word). <c>Signed</c>
/// compares an sbyte with -1 and -3 and writes -128 (negative narrow literals: -3 and -128 constants of the walk since
/// shape 19, -1, all bits set, a uniform),
/// <c>SignedHoles</c> over the holes, <c>Short</c> the same over a short (-30000, -1). <c>Echo</c> writes a bool from
/// two comparisons and then reads it, raising a byte where it holds (the written bytes' comparison since shape 26). <c>Count</c>
/// toggles a bool and counts the lit rows into an int total (the mask's popcount: the total is four times as wide as the
/// lanes), <c>CountHoles</c> over the holes. The forms end bit for bit equal
/// (KernelTests and LaneSizesTests check every pair of operands). Steady state allocates 0 bytes.
/// </summary>
[MemoryDiagnoser]
public partial class FlagLanesBenchmark
{
    [Params(100_000)] public int Rows;

    private World _world;
    private World _holes;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World();
        _world.Reserve<Mood, Fear, Nerve, Alert, Glow, Ease, Seen>(Rows);
        _world.Reserve<Lean, Drift, Beat, Pulse, Lamp>(Rows);
        for (int i = 0; i < Rows; i++)
        {
            var e = _world.CreateEntity(new Mood((Moods)(i % 3)), new Fear((byte)(i * 7)), new Nerve((byte)(i * 13)), new Alert(i % 2 == 0), new Glow((byte)i),
                new Ease((Moods)(i % 3)), new Seen(i % 3 == 0));
            e.Set(new Lamp(i % 3 == 0));
            e.Set(new Lean((sbyte)(i * 5)), new Drift((short)(i * 331)), new Beat(i % 5 == 0), new Pulse((byte)(i * 3)));
        }
        _holes = new World();
        _holes.Reserve<Mood, Fear, Nerve, Alert, Lean, Lamp>(Rows);
        for (int i = 0; i < Rows; i++)
        {
            var e = _holes.CreateEntity(new Mood((Moods)(i % 3)), new Fear((byte)(i * 7)), new Nerve((byte)(i * 13)), new Alert(i % 2 == 0),
                new Lean((sbyte)(i * 5)), new Lamp(i % 3 == 0));
            if (i % 8 == 3) e.Remove<Fear>(); // a presence hole of a queried component: every word a masked word
        }
        for (int i = 0; i < 10; i++)
        {
            EnumScalar();
            EnumVector();
            BoolScalar();
            BoolVector();
            BoolReadScalar();
            BoolReadVector();
            CalmScalar();
            CalmGenerated();
            CalmHandWritten();
            EnumHolesScalar();
            EnumHolesVector();
            BoolHolesScalar();
            BoolHolesVector();
            SignedScalar();
            SignedVector();
            SignedHolesScalar();
            SignedHolesVector();
            ShortScalar();
            ShortVector();
            EchoScalar();
            EchoVector();
            CountScalar();
            CountVector();
            CountHolesScalar();
            CountHolesVector();
        }
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _world.Dispose();
        _holes.Dispose();
    }

    [Benchmark(Baseline = true)] public void EnumScalar() => Flags.RageScalar(_world);
    [Benchmark] public void EnumVector() => Flags.Rage(_world);
    [Benchmark] public void BoolScalar() => Flags.WakeScalar(_world);
    [Benchmark] public void BoolVector() => Flags.Wake(_world);
    [Benchmark] public void BoolReadScalar() => Flags.PaintScalar(_world);
    [Benchmark] public void BoolReadVector() => Flags.Paint(_world);
    [Benchmark] public void CalmScalar() => Flags.CalmScalar(_world);
    [Benchmark] public void CalmGenerated() => Flags.Calm(_world);
    [Benchmark] public void CalmHandWritten() => Flags.CalmBatch(_world);
    [Benchmark] public void EnumHolesScalar() => Flags.RageScalar(_holes);
    [Benchmark] public void EnumHolesVector() => Flags.Rage(_holes);
    [Benchmark] public void BoolHolesScalar() => Flags.WakeScalar(_holes);
    [Benchmark] public void BoolHolesVector() => Flags.Wake(_holes);
    [Benchmark] public void SignedScalar() => Flags.SteadyScalar(_world);
    [Benchmark] public void SignedVector() => Flags.Steady(_world);
    [Benchmark] public void SignedHolesScalar() => Flags.SteadyScalar(_holes);
    [Benchmark] public void SignedHolesVector() => Flags.Steady(_holes);
    [Benchmark] public void ShortScalar() => Flags.SettleScalar(_world);
    [Benchmark] public void ShortVector() => Flags.Settle(_world);
    [Benchmark] public void EchoScalar() => Flags.EchoScalar(_world);
    [Benchmark] public void EchoVector() => Flags.Echo(_world);
    [Benchmark] public void CountScalar() => Flags.CountScalar(_world);
    [Benchmark] public void CountVector() => Flags.Count(_world);
    [Benchmark] public void CountHolesScalar() => Flags.CountScalar(_holes);
    [Benchmark] public void CountHolesVector() => Flags.Count(_holes);

    public enum Moods : byte { Calm, Wary, Angry }
    public record struct Mood(Moods Value) : IComponent;
    public record struct Fear(byte Value) : IComponent;
    public record struct Nerve(byte Value) : IComponent;
    public record struct Alert(bool Value) : IComponent;
    public record struct Glow(byte Value) : IComponent;
    public record struct Ease(Moods Value) : IComponent;
    public record struct Seen(bool Value) : IComponent;
    public record struct Lean(sbyte Value) : IComponent;
    public record struct Drift(short Value) : IComponent;
    public record struct Beat(bool Value) : IComponent;
    public record struct Pulse(byte Value) : IComponent;
    public record struct Lamp(bool Lit) : IComponent;
    [Sum] public partial struct Lights : ISingletonComponent { public int Lit; }
}

public static class Flags
{
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Rage(ref FlagLanesBenchmark.Mood mood, in FlagLanesBenchmark.Fear fear, in FlagLanesBenchmark.Nerve nerve)
    {
        if (fear.Value > nerve.Value) mood.Value = FlagLanesBenchmark.Moods.Angry;
        else if (mood.Value == FlagLanesBenchmark.Moods.Angry) mood.Value = FlagLanesBenchmark.Moods.Wary;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void RageScalar(ref FlagLanesBenchmark.Mood mood, in FlagLanesBenchmark.Fear fear, in FlagLanesBenchmark.Nerve nerve)
    {
        if (fear.Value > nerve.Value) mood.Value = FlagLanesBenchmark.Moods.Angry;
        else if (mood.Value == FlagLanesBenchmark.Moods.Angry) mood.Value = FlagLanesBenchmark.Moods.Wary;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Wake(ref FlagLanesBenchmark.Alert alert, in FlagLanesBenchmark.Fear fear, in FlagLanesBenchmark.Nerve nerve) =>
        alert.Value = fear.Value > nerve.Value || alert.Value && nerve.Value != 0;

    [ForEach(SimdMode = SimdMode.Off)]
    public static void WakeScalar(ref FlagLanesBenchmark.Alert alert, in FlagLanesBenchmark.Fear fear, in FlagLanesBenchmark.Nerve nerve) =>
        alert.Value = fear.Value > nerve.Value || alert.Value && nerve.Value != 0;

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Paint(ref FlagLanesBenchmark.Glow glow, in FlagLanesBenchmark.Alert alert, in FlagLanesBenchmark.Fear fear)
    {
        if (alert.Value) glow.Value = fear.Value;
        else glow.Value = (byte)(glow.Value >> 1);
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void PaintScalar(ref FlagLanesBenchmark.Glow glow, in FlagLanesBenchmark.Alert alert, in FlagLanesBenchmark.Fear fear)
    {
        if (alert.Value) glow.Value = fear.Value;
        else glow.Value = (byte)(glow.Value >> 1);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Calm(ref FlagLanesBenchmark.Ease ease, in FlagLanesBenchmark.Alert alert, in FlagLanesBenchmark.Seen seen)
    {
        if (!alert.Value && !seen.Value) ease.Value = FlagLanesBenchmark.Moods.Calm;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void CalmScalar(ref FlagLanesBenchmark.Ease ease, in FlagLanesBenchmark.Alert alert, in FlagLanesBenchmark.Seen seen)
    {
        if (!alert.Value && !seen.Value) ease.Value = FlagLanesBenchmark.Moods.Calm;
    }

    // an sbyte against -1 and -3, -128 written: -3 and -128 constants of the walk (shape 19), uniforms read in Execute
    // before; -1, all bits set, stays a uniform (the JIT rematerializes an all-ones constant in the loop)
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Steady(ref FlagLanesBenchmark.Lean lean, in FlagLanesBenchmark.Fear fear)
    {
        if (lean.Value == -1) lean.Value = -128;
        else if (lean.Value < -3) lean.Value = (sbyte)(lean.Value + (sbyte)(fear.Value & 3));
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void SteadyScalar(ref FlagLanesBenchmark.Lean lean, in FlagLanesBenchmark.Fear fear)
    {
        if (lean.Value == -1) lean.Value = -128;
        else if (lean.Value < -3) lean.Value = (sbyte)(lean.Value + (sbyte)(fear.Value & 3));
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Echo(ref FlagLanesBenchmark.Beat beat, ref FlagLanesBenchmark.Pulse pulse, in FlagLanesBenchmark.Fear fear)
    {
        beat.Value = fear.Value > 40 && pulse.Value != 9;
        if (beat.Value) pulse.Value = (byte)(pulse.Value + 1);
    }

    [ForEach(SimdMode = SimdMode.Off)]
    public static void EchoScalar(ref FlagLanesBenchmark.Beat beat, ref FlagLanesBenchmark.Pulse pulse, in FlagLanesBenchmark.Fear fear)
    {
        beat.Value = fear.Value > 40 && pulse.Value != 9;
        if (beat.Value) pulse.Value = (byte)(pulse.Value + 1);
    }

    [ForEach(SimdMode = SimdMode.Require), With<FlagLanesBenchmark.Fear>]
    public static void Count(ref FlagLanesBenchmark.Lamp lamp, ref Reduce<FlagLanesBenchmark.Lights> lights)
    {
        lamp.Lit = !lamp.Lit;
        if (lamp.Lit) lights.Value.Lit++;
    }

    [ForEach(SimdMode = SimdMode.Off), With<FlagLanesBenchmark.Fear>]
    public static void CountScalar(ref FlagLanesBenchmark.Lamp lamp, ref Reduce<FlagLanesBenchmark.Lights> lights)
    {
        lamp.Lit = !lamp.Lit;
        if (lamp.Lit) lights.Value.Lit++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Settle(ref FlagLanesBenchmark.Drift drift) => drift.Value = drift.Value < -30000 ? (short)-1 : (short)(drift.Value - 9);

    [ForEach(SimdMode = SimdMode.Off)]
    public static void SettleScalar(ref FlagLanesBenchmark.Drift drift) => drift.Value = drift.Value < -30000 ? (short)-1 : (short)(drift.Value - 9);

    // by hand: 32 rows a 256-bit vector, the enum kept where either bool is set (Calm is 0: an and with the mask)
    [ForEach]
    internal static void CalmBatch(Span<FlagLanesBenchmark.Ease> ease, ReadOnlySpan<FlagLanesBenchmark.Alert> alert, ReadOnlySpan<FlagLanesBenchmark.Seen> seen)
    {
        ref byte e = ref Unsafe.As<FlagLanesBenchmark.Ease, byte>(ref MemoryMarshal.GetReference(ease));
        ref byte a = ref Unsafe.As<FlagLanesBenchmark.Alert, byte>(ref MemoryMarshal.GetReference(alert));
        ref byte s = ref Unsafe.As<FlagLanesBenchmark.Seen, byte>(ref MemoryMarshal.GetReference(seen));
        int k = 0;
        if (Vector256.IsHardwareAccelerated)
            for (; k <= ease.Length - Vector256<byte>.Count; k += Vector256<byte>.Count)
            {
                var either = Vector256.LoadUnsafe(ref a, (nuint)k) | Vector256.LoadUnsafe(ref s, (nuint)k);
                (Vector256.LoadUnsafe(ref e, (nuint)k) & ~Vector256.Equals(either, Vector256<byte>.Zero)).StoreUnsafe(ref e, (nuint)k);
            }
        for (; k < ease.Length; k++)
            if (!alert[k].Value && !seen[k].Value) ease[k].Value = FlagLanesBenchmark.Moods.Calm;
    }
}
