using System;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// Apart from FusionTests.cs, whose generated text GeneratedTextTests counts.
public partial class FusionTests
{
    /// <summary>Two systems of one vector loop each, in one walk; the second writes a tracked component.</summary>
    [EcsSystem]
    public ref struct March
    {
        [ForEach, With<Stamina>]
        static void Run(ref Locus p, in Drift v) => p = new Locus(p.X + v.X, p.Y + v.Y);
    }

    [EcsSystem]
    public ref struct Weary
    {
        [ForEach, With<Drift>]
        static void Run(in Locus p, ref Stamina stamina) => stamina.Value -= p.X > 25 ? 1 : 0;
    }

    [EcsSystem]
    public ref struct MarchApart
    {
        [ForEach, With<Stamina>]
        static void Run(ref Locus p, in Drift v) => p = new Locus(p.X + v.X, p.Y + v.Y);
    }

    [EcsSystem]
    public ref struct WearyApart
    {
        [ForEach(FusionMode = FusionMode.Off), With<Drift>]
        static void Run(in Locus p, ref Stamina stamina) => stamina.Value -= p.X > 25 ? 1 : 0;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RowsLackingAComponentAreNeitherWalkedNorStamped(bool vector)
    {
        const int count = SystemCode.FusedRows * 4 + 77; // fused to the last update: the rows left stay above the gate
        using var fused = Populate(count, false, w => { if (vector) { w.AddSystem<March>(); w.AddSystem<Weary>(); } else { w.AddSystem<Stride>(); w.AddSystem<Tire>(); } });
        using var twin = Populate(count, true, w => { if (vector) { w.AddSystem<MarchApart>(); w.AddSystem<WearyApart>(); } else { w.AddSystem<StrideApart>(); w.AddSystem<TireApart>(); } });
        Assert.That(Schedule(fused), Does.Contain("one walk"));
        if (vector) Assert.That(Schedule(fused), Does.Not.Contain("Run: scalar"));
        for (int i = 0; i < 6; i++)
        {
            foreach (var world in new[] { fused, twin })
                for (int n = i; n < count; n += 5 + i) // in place: single rows, then whole stretches of them
                    if (n / 300 % 4 != 3) world.GetEntity(new EntityId(n, 1)).Remove<Drift>();
                    else if (n % 2 == 0) world.GetEntity(new EntityId(n, 1)).Set(new Drift(1, 2));
            fused.Update();
            twin.Update();
        }

        AssertSame(fused, twin);
        Assert.That(fused.Count<Locus, Drift, Stamina>(), Is.GreaterThan(SystemCode.FusedRows));
        Assert.That(fused.Count<Stamina>(), Is.GreaterThan(fused.Count<Stamina, Drift>()));
    }
}
