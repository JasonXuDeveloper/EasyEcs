using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>An element of a buffer of struct elements: each field one lane.</summary>
public record struct Ember2(float Heat, float Glow);

/// <summary>What <see cref="NarrowRules"/> picks for an element.</summary>
public record struct Stratum(byte Value);

public struct Rate : IComponent { public float Value; }

/// <summary>What <see cref="ElementRules"/>' loops sum into variables of the method: sums, a Min, a Max, a count, the steps between neighbors.</summary>
public struct Spread : IComponent { public int Sum; public long Wide; public float Low, High; public int Above; public float Total; public long Steps; }

/// <summary>
/// [ForEach] methods that run row by row and loop over their buffers' spans (Kernel.Loops.cs): the generator copies
/// each with its loops' vector forms. <see cref="ElementRulesByRow"/> runs the same bodies with SimdMode.Off, as
/// written; the two worlds must end alike, bit for bit.
/// </summary>
[EcsSystem]
public ref struct ElementRules
{
    [ForEach]
    static void Sums(in DynamicBuffer<float> heat, in DynamicBuffer<int> from, ref Spread spread)
    {
        int sum = 0;
        foreach (int x in from.AsReadOnlySpan()) sum += x;
        long wide = 7;
        var src = from.AsReadOnlySpan();
        for (int i = 0; i < src.Length; i++) wide -= src[i];
        float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
        int above = 0;
        foreach (float h in heat.AsReadOnlySpan())
        {
            lo = MathF.Min(lo, h);
            hi = Math.Max(h, hi);
            if (h > 1) above++;
        }
        spread = new Spread { Sum = sum, Wide = wide, Low = lo, High = hi, Above = above, Total = spread.Total };
    }

    [ForEach(FloatMode = FloatMode.Fast)]
    static void Total(in DynamicBuffer<float> heat, ref Spread spread)
    {
        float t = 0;
        foreach (float h in heat.AsReadOnlySpan()) t += h;
        spread.Total = t;
    }

    [ForEach]
    static void Cool(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float k = rate.Value;
        var s = heat.AsSpan();
        for (int i = 0; i < s.Length; i++) s[i] = s[i] * k + 1f;
    }

    [ForEach]
    static void Floor(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float k = rate.Value;
        foreach (ref float h in heat.AsSpan()) h = h > k ? h - k : 0f;
    }

    [ForEach]
    static void Copy(in DynamicBuffer<int> from, ref DynamicBuffer<long> to)
    {
        var src = from.AsReadOnlySpan();
        var dst = to.AsSpan();
        for (int i = 0; i < src.Length; i++) dst[i] = src[i] * 3L + 1;
    }

    [ForEach]
    static void Glow(ref DynamicBuffer<Ember2> embers)
    {
        foreach (ref var e in embers.AsSpan())
            if (e.Heat > 2) e = new Ember2(e.Heat * 0.5f, e.Glow + e.Heat);
    }

    [ForEach]
    static void Ramp(ref DynamicBuffer<float> heat)
    {
        var s = heat.AsSpan();
        for (int i = 0; i < s.Length; i++) s[i] = s[i] * 0.5f + i;
    }

    [ForEach]
    static void Stamp(ref DynamicBuffer<long> to)
    {
        var d = to.AsSpan();
        for (int i = 1; i < d.Length; i++) d[i] += i * 5;
    }

    [ForEach]
    static void Smooth(in DynamicBuffer<int> from, ref DynamicBuffer<long> to, ref Spread spread)
    {
        var src = from.AsReadOnlySpan();
        var dst = to.AsSpan();
        for (int i = 2; i < dst.Length - 2; i++) dst[i] = src[i - 2] + 2L * src[i - 1] + 3L * src[i] - src[i + 1] + src[2 + i] + i; // neighbors at offsets
        long steps = 0;
        for (int i = 1; i < src.Length; i++) steps += (long)src[i] - src[i - 1];
        spread.Steps = steps;
    }

    [ForEach]
    static void Ease(Span<Rate> rates)
    {
        for (int i = 0; i < rates.Length; i++) rates[i].Value = rates[i].Value * 0.5f + 0.75f; // a batch method's loop over its rows
    }

    [ForEach]
    static void Fade(ref DynamicBuffer<Ember2> embers, in Rate rate)
    {
        foreach (ref var e in embers.AsSpan()) e = new Ember2(e.Heat * rate.Value - 0.25f, e.Glow * rate.Value - 0.25f); // each field alike: a flat loop
    }
}

/// <summary>The bodies of <see cref="ElementRules"/> as written: no vector form.</summary>
[EcsSystem]
public ref struct ElementRulesByRow
{
    [ForEach(SimdMode = SimdMode.Off)]
    static void Sums(in DynamicBuffer<float> heat, in DynamicBuffer<int> from, ref Spread spread)
    {
        int sum = 0;
        foreach (int x in from.AsReadOnlySpan()) sum += x;
        long wide = 7;
        var src = from.AsReadOnlySpan();
        for (int i = 0; i < src.Length; i++) wide -= src[i];
        float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
        int above = 0;
        foreach (float h in heat.AsReadOnlySpan())
        {
            lo = MathF.Min(lo, h);
            hi = Math.Max(h, hi);
            if (h > 1) above++;
        }
        spread = new Spread { Sum = sum, Wide = wide, Low = lo, High = hi, Above = above, Total = spread.Total };
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Total(in DynamicBuffer<float> heat, ref Spread spread)
    {
        float t = 0;
        foreach (float h in heat.AsReadOnlySpan()) t += h;
        spread.Total = t;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Cool(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float k = rate.Value;
        var s = heat.AsSpan();
        for (int i = 0; i < s.Length; i++) s[i] = s[i] * k + 1f;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Floor(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float k = rate.Value;
        foreach (ref float h in heat.AsSpan()) h = h > k ? h - k : 0f;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Copy(in DynamicBuffer<int> from, ref DynamicBuffer<long> to)
    {
        var src = from.AsReadOnlySpan();
        var dst = to.AsSpan();
        for (int i = 0; i < src.Length; i++) dst[i] = src[i] * 3L + 1;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Glow(ref DynamicBuffer<Ember2> embers)
    {
        foreach (ref var e in embers.AsSpan())
            if (e.Heat > 2) e = new Ember2(e.Heat * 0.5f, e.Glow + e.Heat);
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Ramp(ref DynamicBuffer<float> heat)
    {
        var s = heat.AsSpan();
        for (int i = 0; i < s.Length; i++) s[i] = s[i] * 0.5f + i;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Stamp(ref DynamicBuffer<long> to)
    {
        var d = to.AsSpan();
        for (int i = 1; i < d.Length; i++) d[i] += i * 5;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Smooth(in DynamicBuffer<int> from, ref DynamicBuffer<long> to, ref Spread spread)
    {
        var src = from.AsReadOnlySpan();
        var dst = to.AsSpan();
        for (int i = 2; i < dst.Length - 2; i++) dst[i] = src[i - 2] + 2L * src[i - 1] + 3L * src[i] - src[i + 1] + src[2 + i] + i; // neighbors at offsets
        long steps = 0;
        for (int i = 1; i < src.Length; i++) steps += (long)src[i] - src[i - 1];
        spread.Steps = steps;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Ease(Span<Rate> rates)
    {
        for (int i = 0; i < rates.Length; i++) rates[i].Value = rates[i].Value * 0.5f + 0.75f; // a batch method's loop over its rows
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Fade(ref DynamicBuffer<Ember2> embers, in Rate rate)
    {
        foreach (ref var e in embers.AsSpan()) e = new Ember2(e.Heat * rate.Value - 0.25f, e.Glow * rate.Value - 0.25f); // each field alike: a flat loop
    }
}

/// <summary>Passes of <see cref="ElementLoopTests"/> called on their own: a parallel element loop and its twin as written.</summary>
public static class ElementPasses
{
    [ForEach(Parallel = true, ChunkSize = 16)]
    internal static void CoolParallel(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float k = rate.Value;
        foreach (ref float h in heat.AsSpan()) h = h * k - 0.5f;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void CoolRows(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float k = rate.Value;
        foreach (ref float h in heat.AsSpan()) h = h * k - 0.5f;
    }

    // a stream read one element ahead: its guard (end <= from.Length - 1) fails on buffers of one length, so the loop as
    // written runs and throws at its last element
    [ForEach]
    internal static void Ahead(in DynamicBuffer<int> from, ref DynamicBuffer<long> to)
    {
        var src = from.AsReadOnlySpan();
        var dst = to.AsSpan();
        for (int i = 0; i < dst.Length; i++) dst[i] = src[i + 1];
    }

    private static readonly float Bias = 0.25f;

    private static float Lift(float h, float k) => h * k + 0.5f;

    // the copy reaches the private field and helper through accessors; the loop inlines the helper
    [ForEach]
    internal static void Warm(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float b = Bias + Lift(1f, rate.Value);
        foreach (ref float h in heat.AsSpan()) h = Lift(h, rate.Value) + b;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void WarmRows(ref DynamicBuffer<float> heat, in Rate rate)
    {
        float b = Bias + Lift(1f, rate.Value);
        foreach (ref float h in heat.AsSpan()) h = Lift(h, rate.Value) + b;
    }
}

/// <summary>
/// Narrow elements compared with byte and sbyte locals, which C# promotes to int: the locals keep their own type's range,
/// so the lanes hold the compare (the terrain of samples/VoxelServer: a layer's height against each column's top).
/// </summary>
[EcsSystem]
public ref struct NarrowRules
{
    [ForEach]
    static void Layer(in DynamicBuffer<byte> tops, in DynamicBuffer<sbyte> depths, ref DynamicBuffer<Stratum> into, in Spread at)
    {
        byte here = (byte)at.Sum, above = (byte)(at.Sum + 3);
        sbyte deep = (sbyte)at.Sum;
        var top = tops.AsReadOnlySpan();
        var depth = depths.AsReadOnlySpan();
        var picked = into.AsSpan();
        for (int i = 0; i < top.Length; i++) picked[i].Value = top[i] > above ? (byte)3 : top[i] > here ? (byte)2 : top[i] == here ? (byte)1 : (byte)0;
        for (int i = 0; i < depth.Length; i++) if (depth[i] < deep) picked[i].Value = 9;
    }
}

/// <summary>The body of <see cref="NarrowRules"/> as written: no vector form.</summary>
[EcsSystem]
public ref struct NarrowRulesByRow
{
    [ForEach(SimdMode = SimdMode.Off)]
    static void Layer(in DynamicBuffer<byte> tops, in DynamicBuffer<sbyte> depths, ref DynamicBuffer<Stratum> into, in Spread at)
    {
        byte here = (byte)at.Sum, above = (byte)(at.Sum + 3);
        sbyte deep = (sbyte)at.Sum;
        var top = tops.AsReadOnlySpan();
        var depth = depths.AsReadOnlySpan();
        var picked = into.AsSpan();
        for (int i = 0; i < top.Length; i++) picked[i].Value = top[i] > above ? (byte)3 : top[i] > here ? (byte)2 : top[i] == here ? (byte)1 : (byte)0;
        for (int i = 0; i < depth.Length; i++) if (depth[i] < deep) picked[i].Value = 9;
    }
}

public class ElementLoopTests
{
    [Test]
    public void NarrowElementsCompareWithNarrowLocals()
    {
        int[] at = [0, 1, 100, 126, 127, 128, 200, 252, 253, 255]; // past the sbyte's top, and at + 3 past the byte's
        var expected = Layers<NarrowRulesByRow>();
        Assert.That(Layers<NarrowRules>(), Is.EqualTo(expected));
        Assert.That(expected.Distinct(), Is.EquivalentTo(new byte[] { 0, 1, 2, 3, 9 }));

        using var bare = new World();
        bare.AddSystem<NarrowRules>();
        string[] loops = bare.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Is.Not.Empty.And.All.Contain("': vector ("), string.Join('\n', loops));

        byte[] Layers<TSystem>() where TSystem : struct, allows ref struct
        {
            using var world = new World();
            var random = new Random(11);
            foreach (int length in new[] { 0, 1, 15, 16, 70, 256 })
            foreach (int layer in at)
            {
                var e = world.CreateEntity(new DynamicBuffer<byte>(), new DynamicBuffer<sbyte>(), new DynamicBuffer<Stratum>(), new Spread { Sum = layer });
                for (int i = 0; i < length; i++)
                {
                    e.Get<DynamicBuffer<byte>>().Add((byte)(i % 3 == 0 ? layer + i % 5 : random.Next(256)));
                    e.Get<DynamicBuffer<sbyte>>().Add((sbyte)random.Next(-128, 128));
                    e.Get<DynamicBuffer<Stratum>>().Add(new Stratum(77));
                }
            }

            world.AddSystem<TSystem>();
            world.Update();
            var picked = new List<byte>();
            foreach (var item in world.Read<DynamicBuffer<Stratum>>())
                foreach (var one in item.Component1) picked.Add(one.Value);
            return picked.ToArray();
        }
    }

    private static World Make<TSystem>(int entities, int seed, Entity[] made, int threads = 1) where TSystem : struct, allows ref struct
    {
        var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
        var random = new Random(seed);
        world.Reserve<DynamicBuffer<float>, Rate, DynamicBuffer<int>, DynamicBuffer<long>, DynamicBuffer<Ember2>, Spread>(entities);
        for (int n = 0; n < entities; n++)
        {
            int length = random.Next(0, 70); // empty, shorter than a vector, whole vectors and a tail
            var e = made[n] = world.CreateEntity(new DynamicBuffer<float>(), new Rate { Value = random.Next(1, 8) * 0.25f },
                new DynamicBuffer<int>(), new DynamicBuffer<long>(), new DynamicBuffer<Ember2>(), new Spread());
            for (int i = 0; i < length; i++)
            {
                e.Get<DynamicBuffer<float>>().Add(random.Next(-40, 40) * 0.375f);
                e.Get<DynamicBuffer<int>>().Add(random.Next(int.MinValue, int.MaxValue));
                e.Get<DynamicBuffer<long>>().Add(0);
                e.Get<DynamicBuffer<Ember2>>().Add(new Ember2(random.Next(0, 20) * 0.5f, random.Next(-5, 5)));
            }
        }

        world.AddSystem<TSystem>();
        return world;
    }

    [Test]
    public void EveryLoopGetsAVectorForm()
    {
        using var world = new World();
        world.AddSystem<ElementRules>();
        string schedule = world.DescribeSchedule().ToString();
        foreach (var loop in world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops)
            Assert.That(loop, Does.Contain("loop 'f").And.Contain("': vector ("), schedule);
    }

    [TestCase(1, 1)]
    [TestCase(9, 2)]
    [TestCase(200, 3)]
    public void VectorFormsComputeWhatTheLoopsCompute(int count, int seed)
    {
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = Make<ElementRules>(count, seed, a);
        using var scalar = Make<ElementRulesByRow>(count, seed, b);
        for (int round = 0; round < 4; round++)
        {
            vector.Update();
            scalar.Update();
            for (int n = 0; n < count; n++)
            {
                string at = $"round {round}, entity {n}";
                var p = a[n].Read<DynamicBuffer<float>>().AsReadOnlySpan();
                var q = b[n].Read<DynamicBuffer<float>>().AsReadOnlySpan();
                Assert.That(p.Length, Is.EqualTo(q.Length), at);
                for (int i = 0; i < p.Length; i++)
                    Assert.That(BitConverter.SingleToInt32Bits(p[i]), Is.EqualTo(BitConverter.SingleToInt32Bits(q[i])), at);
                Assert.That(a[n].Read<DynamicBuffer<long>>().AsReadOnlySpan().SequenceEqual(b[n].Read<DynamicBuffer<long>>().AsReadOnlySpan()), at);
                var x = a[n].Read<DynamicBuffer<Ember2>>().AsReadOnlySpan();
                var y = b[n].Read<DynamicBuffer<Ember2>>().AsReadOnlySpan();
                for (int i = 0; i < x.Length; i++)
                {
                    Assert.That(BitConverter.SingleToInt32Bits(x[i].Heat), Is.EqualTo(BitConverter.SingleToInt32Bits(y[i].Heat)), at);
                    Assert.That(BitConverter.SingleToInt32Bits(x[i].Glow), Is.EqualTo(BitConverter.SingleToInt32Bits(y[i].Glow)), at);
                }
                // integer sums wrap and Min / Max take any order: bit for bit; the float sum (FloatMode.Fast) adds in another order
                Assert.That(a[n].Read<Rate>().Value, Is.EqualTo(b[n].Read<Rate>().Value), at);
                var u = a[n].Read<Spread>();
                var v = b[n].Read<Spread>();
                Assert.That((u.Sum, u.Wide, u.Above, u.Steps), Is.EqualTo((v.Sum, v.Wide, v.Above, v.Steps)), at);
                Assert.That(BitConverter.SingleToInt32Bits(u.Low), Is.EqualTo(BitConverter.SingleToInt32Bits(v.Low)), at);
                Assert.That(BitConverter.SingleToInt32Bits(u.High), Is.EqualTo(BitConverter.SingleToInt32Bits(v.High)), at);
                Assert.That(u.Total, Is.EqualTo(v.Total).Within(1e-3f * (1 + Math.Abs(v.Total))), at);
            }
        }
    }

    [Test]
    public void AMethodCallingPrivateHelpersIsCopiedWithAccessorsToThem()
    {
        const int count = 200;
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = Make<ElementRules>(count, 4, a);
        using var rows = Make<ElementRulesByRow>(count, 4, b);
        for (int round = 0; round < 3; round++)
        {
            ElementPasses.Warm(vector);
            ElementPasses.WarmRows(rows);
        }

        for (int n = 0; n < count; n++)
            Assert.That(a[n].Read<DynamicBuffer<float>>().AsReadOnlySpan().ToArray(), Is.EqualTo(b[n].Read<DynamicBuffer<float>>().AsReadOnlySpan().ToArray()), $"entity {n}");
        var tree = CSharpSyntaxTree.ParseText("""
            using EasyEcs;
            public static class R
            {
                private static float Scale = 2f;
                private static float Lift(float h) => h + 1f;
                [ForEach]
                static void A(ref DynamicBuffer<float> heat)
                {
                    Scale = Lift(Scale);
                    foreach (ref float h in heat.AsSpan()) h *= 3f;
                }
            }
            """, GeneratorTests.Parse, path: "/src/R.cs");
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(GeneratorTests.Components).AddSyntaxTrees(tree), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, string.Concat(output.SyntaxTrees.Where(GeneratorTests.IsCode).Select(t => t.ToString())));
        string generated = string.Concat(output.SyntaxTrees.Where(GeneratorTests.IsCode).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("A_0__Scale(owner) = A_0__Lift(owner, A_0__Scale(owner));")
            .And.Contain("UnsafeAccessorKind.StaticField, Name = \"Scale\")]").And.Contain("internal static extern ref float A_0__Scale(")
            .And.Contain("UnsafeAccessorKind.StaticMethod, Name = \"Lift\")]").And.Contain("internal static extern float A_0__Lift("), generated);
    }

    [Test]
    public void ALambdaPassLoopGetsTheVectorFormAndComputesTheLoop()
    {
        const int count = 300;
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = Make<ElementRules>(count, 9, a);
        using var rows = Make<ElementRulesByRow>(count, 9, b);
        for (int round = 0; round < 3; round++)
        {
            vector.ForEach(static (ref DynamicBuffer<float> heat, in Rate rate) =>
            {
                float k = rate.Value;
                long n = 0;
                foreach (ref float h in heat.AsSpan())
                {
                    h = h * k - 0.5f;
                    if (h > 0) n++;
                }
                heat.Add(n);
            });
            ElementPasses.CoolRows(rows);
            rows.ForEach(static (ref DynamicBuffer<float> heat) =>
            {
                long n = 0;
                foreach (float h in heat.AsReadOnlySpan()) if (h > 0) n++;
                heat.Add(n);
            });
        }

        for (int n = 0; n < count; n++)
            Assert.That(a[n].Read<DynamicBuffer<float>>().AsReadOnlySpan().ToArray(), Is.EqualTo(b[n].Read<DynamicBuffer<float>>().AsReadOnlySpan().ToArray()), $"entity {n}");
        string generated = string.Concat(GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(GeneratorTests.Components)
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
                using EasyEcs;
                public static class S
                {
                    public static void Run(World w) => w.ForEach(static (ref DynamicBuffer<float> heat) => { foreach (ref float h in heat.AsSpan()) h *= 2; });
                }
                """, GeneratorTests.Parse, path: "/src/S.cs")), out var output, out _).GetRunResult().GeneratedTrees.Select(t => t.ToString()));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        Assert.That(generated, Does.Contain("static nint __Elements0(ref float r1, nint i, nint rows, int at)"));
    }

    [TestCase(1)]
    [TestCase(4)]
    public void AParallelElementLoopIsBitForBitOnOneAndFourThreads(int threads)
    {
        const int count = 2_000;
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = Make<ElementRules>(count, 5, a, threads);
        using var rows = Make<ElementRulesByRow>(count, 5, b);
        for (int round = 0; round < 3; round++)
        {
            ElementPasses.CoolParallel(vector);
            ElementPasses.CoolRows(rows);
        }

        for (int n = 0; n < count; n++)
        {
            var p = a[n].Read<DynamicBuffer<float>>().AsReadOnlySpan();
            var q = b[n].Read<DynamicBuffer<float>>().AsReadOnlySpan();
            for (int i = 0; i < p.Length; i++)
                Assert.That(BitConverter.SingleToInt32Bits(p[i]), Is.EqualTo(BitConverter.SingleToInt32Bits(q[i])), $"entity {n}");
        }
    }

    [Test]
    public void ElementLoopsAllocateNothing()
    {
        var entities = new Entity[1000];
        using var world = Make<ElementRules>(entities.Length, 11, entities, 4);
        void Frame()
        {
            world.Update();
            ElementPasses.CoolParallel(world);
        }

        Assert.That(Allocations.Steady(Frame, 50, 10), Is.Zero);
    }

    private const string Decay = """
        public static class R
        {
            [ForEach]
            static void A(ref DynamicBuffer<float> heat, in P p)
            {
                float k = p.V;
                foreach (ref float h in heat.AsSpan()) h = h * k + 1f;
            }
        }
        """;

    /// <summary>
    /// A method whose body is one line (the closing brace on the line of its loop) is copied with its loop's vector form:
    /// the helpers after it start on a line of their own, where their #line directive may stand.
    /// </summary>
    [Test]
    public void AOneLineMethodIsCopiedWithItsLoopsVectorForm()
    {
        const string source = """
            using EasyEcs;
            public record struct Pair2(float A, float B);
            public static class R
            {
                [ForEach]
                static void A(ref DynamicBuffer<Pair2> b) { foreach (ref var e in b.AsSpan()) e = new Pair2(e.A * 2, e.B * 2); } // one line: the helpers' #line on a line of their own
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, GeneratorTests.Parse, path: "/src/Flat.cs");
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(GeneratorTests.Components).AddSyntaxTrees(tree), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Concat(output.SyntaxTrees.Where(GeneratorTests.IsCode).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("static nint __Elements0(ref __Pair2 r1, nint i, nint rows, int at)"), generated);
    }

    [Test]
    public void TheMethodIsCopiedWithTheLoopsVectorFormAndItsLines()
    {
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Decay, GeneratorTests.Parse, path: "/src/Loops.cs");
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(GeneratorTests.Components).AddSyntaxTrees(tree), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Concat(output.SyntaxTrees.Where(GeneratorTests.IsCode).Select(t => t.ToString()));
        Assert.That(generated + GeneratorTests.Unaliased(generated), Does.Contain("#nullable restore\n    internal static void A_0(")                // the copy, under the accessor's name, inlined as the method is
            .And.Contain("int __at0 = __span0.Length >= __Vec_float.Count ? (int)__Elements0(") // short spans skip the call
            .And.Contain("static nint __Elements0(ref float r1, nint i, nint rows, int at, float x1)")         // the vector form, k as its value
            .And.Contain("__Elements0(ref __MemoryMarshal.GetReference(__span0), 0, __span0.Length, 0, k)")
            .And.Contain("__span0.Slice(__at0)")                                                        // the loop as written runs the rest
            .And.Contain("#line 8 \"/src/Loops.cs\"").And.Contain("#line hidden").And.Contain("#line default")
            .And.Not.Contain("static extern void A_0("), generated);
    }

    [TestCase("var s = b.AsSpan(); for (int i = 0; i < s.Length; i++) { if (s[i] < 0) break; s[i] = 1; }", "it leaves the loop early ('break'): a vector loop runs every element")]
    [TestCase("float t = 0; foreach (var x in b.AsSpan()) t += x; b.Add(t);", "it sums floats into 't' in the order of the elements, which one sum per lane does not keep: set FloatMode = FloatMode.Fast to accept a sum that is not bit for bit the loop's")]
    [TestCase("float t = 0; foreach (var x in b.AsSpan()) { t += x; x.ToString(t.ToString()); } b.Add(t);", "it writes 't', a variable of the method, other than as one reduction ('t += e' (-=, ++, *=, &=, |=, ^=) or 't = Math.Min(t, e)' (Max)), or reads it besides: a vector loop writes the elements and such variables only")]
    [TestCase("int n = 0; foreach (var x in b.AsSpan()) n = n * 2 + (int)x; b.Add(n);", "it writes 'n', a variable of the method, other than as one reduction ('n += e' (-=, ++, *=, &=, |=, ^=) or 'n = Math.Min(n, e)' (Max)), or reads it besides: a vector loop writes the elements and such variables only")]
    [TestCase("var s = b.AsSpan(); var t = new float[4]; for (int i = 0; i < s.Length; i++) s[i] = t[i];", "it reads its index 'i' as a value ('t[i]'), not only as the index of a span (s[i])")]
    [TestCase("var s = b.AsSpan(); for (int i = 1; i < s.Length; i++) s[i] = s[i - 1];", "it writes span 's' and reads it at another index ('s[i - 1]'): each element would read what the loop wrote, or is about to write, one element before; write into another span")]
    [TestCase("var s = b.AsSpan(); for (int i = 1; i < s.Length; i++) s[i] = s[i * 2];", "it reads its index 'i' as a value ('i * 2'), not only as the index of a span (s[i])")]
    [TestCase("int n = 0; foreach (var x in b.AsSpan()) if (x < n) n = n * 2 + (int)x; else n++; b.Add(n);", "it writes 'n', a variable of the method, other than as one reduction ('n += e' (-=, ++, *=, &=, |=, ^=) or 'n = Math.Min(n, e)' (Max)), or reads it besides: a vector loop writes the elements and such variables only")]
    [TestCase("var s = b.AsSpan(); int n = s.Length; for (int i = 0; i < n; i++) if (s[i] < 0) n--;", "its bound 'n' is not a value the loop leaves alone (a variable it does not write, a span's Length, arithmetic)")]
    public void LoopsLeftScalarNameTheirReason(string body, string reason)
    {
        var diagnostics = GeneratorTests.Analyze([GeneratorTests.Components, $"public static class R {{ [ForEach] static void A(ref DynamicBuffer<float> b) {{ {body} }} }}"]).Result
            .Where(d => d.Id == "EECS055").ToArray();
        Assert.That(diagnostics.Select(d => d.GetMessage()), Is.EqualTo(new[] { $"This loop of [ForEach] method 'A' runs one element at a time, without a vector loop: {reason}" }));
        Assert.That(diagnostics[0].Severity, Is.EqualTo(DiagnosticSeverity.Info));
        Assert.That(diagnostics[0].Location.SourceTree!.ToString().Substring(diagnostics[0].Location.SourceSpan.Start, 3), Does.StartWith("for")); // at the loop's keyword
    }

    // A tile's cells read at the counter through the cursor's indexer: the reason names the forms that vectorize such a
    // stencil (a cell method, the cursor's whole-vector loads).
    [Test]
    public void ALoopOverATilesCellsNamesTheCellMethod()
    {
        const string source = "public record struct Tp(int X, int Z); public struct Warm : IComponent { public float T; }" +
            "[Tile(Width = 16, Depth = 4)] public partial record struct Pl([UniqueKey(SlotsPerAxis = 8)] Tp Pos) : IComponent;" +
            "public static class R { [ForEach] static void A(ref Tile<Warm, Pl> t, ref DynamicBuffer<float> b) { t.ExchangeHalo(); var s = b.AsSpan();" +
            " foreach (var row in t.Rows()) { var c = t.At(row); for (int x = 0; x < s.Length; x++) s[x] = c[x, 0, 0].T + c[x - 1, 0, 0].T; } } }";
        var messages = GeneratorTests.Analyze([GeneratorTests.Components, source]).Result
            .Where(d => d.Id == "EECS055" && d.GetMessage().StartsWith("This loop", StringComparison.Ordinal)).Select(d => d.GetMessage());
        Assert.That(messages, Is.EqualTo(new[] { "This loop of [ForEach] method 'A' runs one element at a time, without a vector loop: it reads a tile's cells at " +
            "its index 'x' ('c[x, 0, 0]'), each a checked offset, not a span: write the step as a cell method (Cell<TCell, TTile>), whose rows get vector " +
            "loops, or load whole vectors in the loop (c.Load256(x + dx, dy, dz))" }));
    }

    [TestCase("[ForEach] static void A(ref DynamicBuffer<float> b) { foreach (ref float x in b.AsSpan()) x *= 2; }")]                         // vectorized
    [TestCase("[ForEach] static void A(ref DynamicBuffer<float> b) { var s = b.AsSpan(); for (int i = 0; i < s.Length; i++) s[i] = i; }")]       // the index as a value
    [TestCase("[ForEach] static void A(EntitySpan entities, System.Span<P> p) { for (int i = 0; i < p.Length; i++) if (p[i].V < 0) p[i].V = entities[i].Id.Index; }")] // the index in another index, in a cold branch
    [TestCase("[ForEach] static void A(ref DynamicBuffer<int> b) { int n = 1; foreach (int x in b.AsSpan()) if (x < 0) n = n * 3 + x; b.Add(n); }")]             // a variable written in a cold branch
    [TestCase("[ForEach] static void A(ref DynamicBuffer<int> b) { int n = 0; foreach (int x in b.AsSpan()) n = System.Math.Max(n, x); b.Add(n); }")] // a Max into a variable
    [TestCase("[ForEach(SimdMode = SimdMode.Off)] static void A(ref DynamicBuffer<float> b) { foreach (ref float x in b.AsSpan()) if (x < 0) break; }")] // opted out
    [TestCase("[ForEach] static void A(ref DynamicBuffer<int> b) { int n = 0; for (int i = 0; i < 4; i++) n += i; b.Add(n); }")]                   // walks no span
    public void LoopsNotMeantForAVectorFormGetNoMessage(string members)
    {
        var ids = GeneratorTests.Analyze([GeneratorTests.Components, $"public static class R {{ {members} }}"]).Result.Select(d => d.Id);
        Assert.That(ids, Has.None.EqualTo("EECS055"));
    }

    [Test]
    public void ANeighborPastTheEndThrowsAsTheLoopDoes()
    {
        using var world = new World();
        var e = world.CreateEntity(new DynamicBuffer<int>(), new DynamicBuffer<long>());
        for (int i = 0; i < 40; i++) e.Get<DynamicBuffer<int>>().Add(i);
        for (int i = 0; i < 40; i++) e.Get<DynamicBuffer<long>>().Add(-1);
        Assert.Throws<IndexOutOfRangeException>(() => ElementPasses.Ahead(world));
        var to = e.Read<DynamicBuffer<long>>().AsReadOnlySpan();
        for (int i = 0; i < 39; i++) Assert.That(to[i], Is.EqualTo(i + 1L)); // the loop as written got that far
        Assert.That(to[39], Is.EqualTo(-1L));
        e.Get<DynamicBuffer<int>>().Add(40);
        ElementPasses.Ahead(world); // one longer: the vector form runs
        Assert.That(e.Read<DynamicBuffer<long>>()[39], Is.EqualTo(40L));
    }

    [Test]
    public void ATargetShorterThanTheBoundThrowsAsTheLoopDoes()
    {
        using var world = new World();
        world.AddSystem<ElementRules>();
        var e = world.CreateEntity(new DynamicBuffer<float>(), new Rate { Value = 1 }, new DynamicBuffer<int>(), new DynamicBuffer<long>(),
            new DynamicBuffer<Ember2>());
        for (int i = 0; i < 40; i++) e.Get<DynamicBuffer<int>>().Add(i);
        for (int i = 0; i < 20; i++) e.Get<DynamicBuffer<long>>().Add(0);
        Assert.Throws<IndexOutOfRangeException>(() => world.Update());
        var to = e.Read<DynamicBuffer<long>>().AsReadOnlySpan();
        for (int i = 0; i < 20; i++) Assert.That(to[i], Is.EqualTo(i * 3L + 1)); // the loop as written got that far
    }
}
