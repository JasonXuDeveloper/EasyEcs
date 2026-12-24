using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct Stamina(int Value) : IComponent;
public struct Felled : IComponent;
public struct Shoved : IComponent;
public record struct Daze(int Ticks) : IComponent;
public record struct Aegis(int Layers) : IComponent;
public partial record struct Banner([LookupKey] int Team) : IComponent;
public partial record struct Crest([UniqueKey] int Id) : IComponent;
public record struct Remains(int Slot) : ICleanupComponent;
public record struct Fallen(EntityId Who);
public record struct Peak(int Value);

/// <summary>The round of <see cref="LambdaStunRows"/>.</summary>
public record struct StunRound(int Value) : ISingletonComponent;

/// <summary>The lambda pass of StructuralLoopTests one row at a time.</summary>
[EcsSystem]
public ref struct LambdaStunRows
{
    [ForEach(SimdMode = SimdMode.Off), Without<Daze>]
    static void Stun(Entity e, in Stamina v, in StunRound round)
    {
        if ((v.Value & 7) == 3) e.SetDaze(round.Value);
    }
}

/// <summary>
/// Structural changes under a condition, in vector loops: each method marks the rows its condition passes, and the
/// system applies the change to them in bulk when the pass ends (Kernel.Structural.cs, MarkedRows). Each method has a twin
/// in <see cref="ScalarRules"/> that runs one row at a time; the two worlds must end alike.
/// </summary>
[EcsSystem]
public ref struct VectorRules
{
    // Rows move between tables before the vector passes (a structural change by another method in the same tick).
    [ForEach(SimdMode = SimdMode.Off)]
    static void Shove(Entity e, in Stamina v)
    {
        if ((v.Value & 15) == 5) e.Set(new Shoved());
        else if ((v.Value & 15) == 6) e.Remove<Shoved>();
    }

    [ForEach(SimdMode = SimdMode.Require), Without<Felled>]
    static void Fall(Entity e, in Stamina v, Emit<Fallen> fallen)
    {
        if (v.Value > 0) return;
        e.SetFelled();
        fallen.Add(new Fallen(e.Id));
    }

    [ForEach(SimdMode = SimdMode.Require), Without<Daze>]
    static void Stun(Entity e, in Stamina v)
    {
        if ((v.Value & 7) == 3) e.SetDaze(2);
    }

    [ForEach(SimdMode = SimdMode.Require), With<Aegis>]
    static void Strip(Entity e, in Stamina v)
    {
        if (v.Value > 50 && v.Value < 60) e.RemoveAegis();
    }

    [ForEach(SimdMode = SimdMode.Require), With<Aegis>]
    static void Hide(Entity e, in Stamina v)
    {
        if ((v.Value & 15) == 0) e.Disable<Aegis>();
    }

    [ForEach(SimdMode = SimdMode.Require), With<Disabled<Aegis>>]
    static void Show(Entity e, in Stamina v)
    {
        if ((v.Value & 3) == 0) e.Enable<Aegis>();
    }

    [ForEach(SimdMode = SimdMode.Require), Without<Banner>]
    static void Enlist(Entity e, in Stamina v)
    {
        if ((v.Value & 31) == 1) e.Set(new Banner(7));
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Peaks(in Stamina v, Emit<Peak> peaks)
    {
        if (v.Value > 90) peaks.Add(new Peak(v.Value));
    }

    [ForEach(SimdMode = SimdMode.Require), With<Felled>]
    static void Reap(Entity e, in Stamina v)
    {
        if (v.Value < -80) e.Destroy();
    }

    // ++ / -- as a value (a timer), then a change of the method's own component that nothing reads after it: the writes
    // before the change are stored, the change applied after the pass (Kernel.Step, Kernel.UsedAfter).
    [ForEach(SimdMode = SimdMode.Require)]
    static void Wear(Entity e, ref Daze d)
    {
        if (--d.Ticks <= 0) e.RemoveDaze();
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Renew(Entity e, in Stamina v, ref Daze d)
    {
        if (v.Value < -50) return;
        if (v.Value > 40 && d.Ticks++ == 1) e.Set(new Daze(3));
    }

    [ForEach(SimdMode = SimdMode.Require)]
    static void Thin(Entity e, ref Aegis a)
    {
        a.Layers -= 1000; // every row below 0 within a few rounds: the tables it disables in exist before a measure
        if (a.Layers < 0) e.Disable<Aegis>();
    }
}

/// <summary>Bounds that are the same for every row: a singleton's.</summary>
public record struct Limits(int Low, int High) : ISingletonComponent;

/// <summary>
/// A Math.Clamp to bounds of the pass beside a change after it: the bounds are tested once, before the pass. Its twin runs
/// row by row.
/// </summary>
public static class ClampedPasses
{
    [ForEach(SimdMode = SimdMode.Require), Without<Shoved>]
    public static void Hold(Entity e, ref Stamina v, in Limits limits, int margin)
    {
        if (v.Value >= limits.Low && v.Value <= limits.High) return;
        v.Value = Math.Clamp(v.Value, limits.Low + margin, limits.High - margin);
        e.SetShoved();
    }

    [ForEach(SimdMode = SimdMode.Require), Without<Felled>]
    public static void Cap(Entity e, ref Stamina v, in Limits limits)
    {
        if (v.Value > limits.High) e.SetFelled();
        v.Value = Math.Clamp(v.Value, -50, limits.High);
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Shoved>]
    public static void HoldRows(Entity e, ref Stamina v, in Limits limits, int margin)
    {
        if (v.Value >= limits.Low && v.Value <= limits.High) return;
        v.Value = Math.Clamp(v.Value, limits.Low + margin, limits.High - margin);
        e.SetShoved();
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Felled>]
    public static void CapRows(Entity e, ref Stamina v, in Limits limits)
    {
        if (v.Value > limits.High) e.SetFelled();
        v.Value = Math.Clamp(v.Value, -50, limits.High);
    }
}

/// <summary><see cref="VectorRules"/> one row at a time.</summary>
[EcsSystem]
public ref struct ScalarRules
{
    [ForEach(SimdMode = SimdMode.Off)]
    static void Shove(Entity e, in Stamina v)
    {
        if ((v.Value & 15) == 5) e.Set(new Shoved());
        else if ((v.Value & 15) == 6) e.Remove<Shoved>();
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Felled>]
    static void Fall(Entity e, in Stamina v, Emit<Fallen> fallen)
    {
        if (v.Value > 0) return;
        e.SetFelled();
        fallen.Add(new Fallen(e.Id));
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Daze>]
    static void Stun(Entity e, in Stamina v)
    {
        if ((v.Value & 7) == 3) e.SetDaze(2);
    }

    [ForEach(SimdMode = SimdMode.Off), With<Aegis>]
    static void Strip(Entity e, in Stamina v)
    {
        if (v.Value > 50 && v.Value < 60) e.RemoveAegis();
    }

    [ForEach(SimdMode = SimdMode.Off), With<Aegis>]
    static void Hide(Entity e, in Stamina v)
    {
        if ((v.Value & 15) == 0) e.Disable<Aegis>();
    }

    [ForEach(SimdMode = SimdMode.Off), With<Disabled<Aegis>>]
    static void Show(Entity e, in Stamina v)
    {
        if ((v.Value & 3) == 0) e.Enable<Aegis>();
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Banner>]
    static void Enlist(Entity e, in Stamina v)
    {
        if ((v.Value & 31) == 1) e.Set(new Banner(7));
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Peaks(in Stamina v, Emit<Peak> peaks)
    {
        if (v.Value > 90) peaks.Add(new Peak(v.Value));
    }

    [ForEach(SimdMode = SimdMode.Off), With<Felled>]
    static void Reap(Entity e, in Stamina v)
    {
        if (v.Value < -80) e.Destroy();
    }

    // ++ / -- as a value (a timer), then a change of the method's own component that nothing reads after it: the writes
    // before the change are stored, the change applied after the pass (Kernel.Step, Kernel.UsedAfter).
    [ForEach(SimdMode = SimdMode.Off)]
    static void Wear(Entity e, ref Daze d)
    {
        if (--d.Ticks <= 0) e.RemoveDaze();
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Renew(Entity e, in Stamina v, ref Daze d)
    {
        if (v.Value < -50) return;
        if (v.Value > 40 && d.Ticks++ == 1) e.Set(new Daze(3));
    }

    [ForEach(SimdMode = SimdMode.Off)]
    static void Thin(Entity e, ref Aegis a)
    {
        a.Layers -= 1000; // every row below 0 within a few rounds: the tables it disables in exist before a measure
        if (a.Layers < 0) e.Disable<Aegis>();
    }
}

public record struct Grit(byte Value) : IComponent;
public record struct Fuse(byte Value) : IComponent;
public struct Shaken : IComponent;
public struct Cracked : IComponent;

/// <summary>A tag set under a condition of byte lanes: rows marked in every word (Interleaved.Lanes8, Lanes.Ballot).</summary>
public static class NarrowMarks
{
    [ForEach(SimdMode = SimdMode.Require), Without<Shaken>]
    internal static void Quake(Entity e, in Grit g, in Fuse f)
    {
        if (g.Value > 200 && f.Value < 60 || g.Value == 7) e.Set(new Shaken());
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Shaken>]
    internal static void QuakeScalar(Entity e, in Grit g, in Fuse f)
    {
        if (g.Value > 200 && f.Value < 60 || g.Value == 7) e.Set(new Shaken());
    }

    // A byte timer: -- as a value in byte lanes (it wraps from 0 to 255 as C# does).
    [ForEach(SimdMode = SimdMode.Require), Without<Shaken>]
    internal static void Fizzle(Entity e, ref Grit g)
    {
        if (--g.Value == 0 || g.Value++ == 100) e.Set(new Shaken());
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Shaken>]
    internal static void FizzleScalar(Entity e, ref Grit g)
    {
        if (--g.Value == 0 || g.Value++ == 100) e.Set(new Shaken());
    }

    // The mark's mask read after its input is written (it stays a local of the loop: shape 27, MarkBits).
    [ForEach(SimdMode = SimdMode.Require), Without<Cracked>]
    internal static void Crack(Entity e, ref Grit g, in Fuse f)
    {
        bool hit = g.Value > 9 && f.Value != 3;
        g.Value = f.Value;
        if (hit) e.Set(new Cracked());
    }

    [ForEach(SimdMode = SimdMode.Off), Without<Cracked>]
    internal static void CrackScalar(Entity e, ref Grit g, in Fuse f)
    {
        bool hit = g.Value > 9 && f.Value != 3;
        g.Value = f.Value;
        if (hit) e.Set(new Cracked());
    }

    // A change on every row: the mark is the word's bits alone.
    [ForEach(SimdMode = SimdMode.Require), With<Shaken>, Without<Cracked>]
    internal static void Settle(Entity e, ref Grit g)
    {
        g.Value++;
        e.Set(new Cracked());
    }

    [ForEach(SimdMode = SimdMode.Off), With<Shaken>, Without<Cracked>]
    internal static void SettleScalar(Entity e, ref Grit g)
    {
        g.Value++;
        e.Set(new Cracked());
    }
}

/// <summary>
/// Methods over a table with presence holes (masked words between runs of whole words): the marked rows close their
/// holes and the records come out in the method's row order only if the pass hands its job the rows in table order.
/// </summary>
public static class MaskedOrder
{
    [ForEach(SimdMode = SimdMode.Require), With<Aegis>]
    internal static void Hide(Entity e, in Stamina v)
    {
        if ((v.Value & 15) == 0) e.Disable<Aegis>();
    }

    [ForEach(SimdMode = SimdMode.Off), With<Aegis>]
    internal static void HideRows(Entity e, in Stamina v)
    {
        if ((v.Value & 15) == 0) e.Disable<Aegis>();
    }

    [ForEach(SimdMode = SimdMode.Require), With<Aegis>]
    internal static void Peaks(in Stamina v, Emit<Peak> peaks)
    {
        if (v.Value > 90) peaks.Add(new Peak(v.Value));
    }

    [ForEach(SimdMode = SimdMode.Off), With<Aegis>]
    internal static void PeaksRows(in Stamina v, Emit<Peak> peaks)
    {
        if (v.Value > 90) peaks.Add(new Peak(v.Value));
    }

    // Every row's id in table order (the order later passes visit and emit in).
    [ForEach(SimdMode = SimdMode.Off), With<Stamina>]
    internal static void Visit(Entity e, Emit<Fallen> seen) => seen.Add(new Fallen(e.Id));
}

/// <summary>A unique key given to the rows a condition passes: one value for many rows, so the method stays scalar.</summary>
[EcsSystem]
public ref struct CrownRule
{
    [ForEach]
    static void Crown(Entity e, in Stamina v)
    {
        if (v.Value == 42) e.SetCrest(1);
    }
}

public class StructuralLoopTests
{
    private static readonly WorldOptions Logged = new() { DestroyLogCapacity = 1 << 16 };

    private static World Make<TSystem>(int count, int seed, Entity[] entities) where TSystem : struct, allows ref struct
    {
        var world = new World(Logged);
        world.Reserve<Stamina>(count);
        var random = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            var e = entities[i] = world.CreateEntity(new Stamina(random.Next(-100, 101)));
            if (i % 2 == 0) e.Set(new Aegis(i));
            if (i % 4 == 1) e.Set(new Remains(i)); // destroyed: retired until its cleanup component goes
            if (i % 3 == 0) e.Set(new Shoved());
        }
        world.AddSystem<TSystem>();
        return world;
    }

    /// <summary>
    /// The vector world and the scalar one over the same random rows, <paramref name="rounds"/> updates with new values
    /// each: every entity ends alike (alive or not, its components, their values), the records come out in the same
    /// order, the index holds the same entities and the destroy log the same ids.
    /// </summary>
    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(7, 3)]
    [TestCase(64, 4)]
    [TestCase(65, 5)]
    [TestCase(1000 + 13, 6)]
    [TestCase(10000 + 3, 7)]
    public void VectorPassesChangeWhatTheScalarMethodChanges(int count, int seed)
    {
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = Make<VectorRules>(count, seed, a);
        using var scalar = Make<ScalarRules>(count, seed, b);
        AssertVectorized(vector);
        var random = new Random(seed * 31);
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < count; i++)
            {
                int value = random.Next(-100, 101);
                if (round == 3) value = -100; // every row passes Fall and Reap
                if (round == 4) value = 100;  // no row passes them
                if (a[i].IsAlive && a[i].Has<Stamina>()) a[i].Set(new Stamina(value));
                if (b[i].IsAlive && b[i].Has<Stamina>()) b[i].Set(new Stamina(value));
                if (round == 2 && i % 8 == 0 && a[i].IsAlive && b[i].IsAlive && a[i].Has<Remains>()) // cleanup done: freed
                {
                    a[i].Remove<Remains>();
                    b[i].Remove<Remains>();
                }
            }
            vector.Update();
            scalar.Update();
            AssertSame(vector, scalar, a, b, round);
        }
    }

    /// <summary>
    /// A table with presence holes: runs of whole words with words of some passing rows between them. The pass hands the
    /// vector job each run before the word after it (MaskedRuns), so the rows it marks close their holes as the method's
    /// moves do and its records come out in the method's order; the job handed the word first moved rows out of order.
    /// </summary>
    [TestCase(1000)]
    [TestCase(10000 + 3)]
    public void AMaskedWordAfterARunKeepsTheRowOrder(int count)
    {
        using var vector = new World();
        using var scalar = new World();
        var a = new Entity[count];
        var b = new Entity[count];
        var random = new Random(count);
        for (int i = 0; i < count; i++)
        {
            var (v, aegis) = (new Stamina(random.Next(-100, 101)), new Aegis(i));
            a[i] = vector.CreateEntity(v, aegis);
            b[i] = scalar.CreateEntity(v, aegis);
            if ((i >> 6) % 3 == 2 && i % 7 == 0) // every third word has holes: runs of two whole words, then a masked one
            {
                a[i].RemoveAegis();
                b[i].RemoveAegis();
            }
        }

        MaskedOrder.Peaks(vector);
        MaskedOrder.PeaksRows(scalar);
        Assert.That(Peaks(vector.GetSingleton<Emitted<Peak>>().Items), Is.EqualTo(Peaks(scalar.GetSingleton<Emitted<Peak>>().Items)));

        MaskedOrder.Hide(vector);
        MaskedOrder.HideRows(scalar);
        MaskedOrder.Visit(vector);
        MaskedOrder.Visit(scalar);
        Assert.That(Ids(vector.GetSingleton<Emitted<Fallen>>().Items), Is.EqualTo(Ids(scalar.GetSingleton<Emitted<Fallen>>().Items)));
    }

    /// <summary>
    /// A structural change under a condition of byte lanes, in tables with presence holes (masked words of 64 byte lanes)
    /// and a tail: the marked rows are the rows the method changes, row for row.
    /// </summary>
    [TestCase(5, 1)]
    [TestCase(200, 2)]
    [TestCase(5000 + 7, 3)]
    public void ByteLanesMarkTheRowsTheMethodChanges(int count, int seed)
    {
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = new World();
        using var scalar = new World();
        var random = new Random(seed);
        vector.Reserve<Grit, Fuse>(count);
        scalar.Reserve<Grit, Fuse>(count);
        for (int i = 0; i < count; i++)
        {
            var (g, f) = (new Grit((byte)random.Next(256)), new Fuse((byte)random.Next(256)));
            a[i] = vector.CreateEntity(g, f);
            b[i] = scalar.CreateEntity(g, f);
        }
        for (int i = 0; i < count; i++)
            if (i % 5 == 2) // presence holes: masked words
            {
                a[i].Remove<Fuse>();
                b[i].Remove<Fuse>();
            }

        NarrowMarks.Quake(vector);
        NarrowMarks.QuakeScalar(scalar);
        for (int i = 0; i < count; i++) Assert.That(a[i].Has<Shaken>(), Is.EqualTo(b[i].Has<Shaken>()), $"row {i}");
        for (int round = 0; round < 3; round++)
        {
            NarrowMarks.Fizzle(vector);
            NarrowMarks.FizzleScalar(scalar);
            for (int i = 0; i < count; i++)
            {
                Assert.That(a[i].Has<Shaken>(), Is.EqualTo(b[i].Has<Shaken>()), $"row {i}, round {round}");
                Assert.That(a[i].Read<Grit>(), Is.EqualTo(b[i].Read<Grit>()), $"row {i}, round {round}");
            }
        }
    }

    /// <summary>
    /// The marks of byte lanes with their mask in the ballot (lane-kernel.md, "Shape 27"): a mask of two compares, one
    /// whose input is written before the mark, and a change on every row, in tables with presence holes and tails of
    /// every length: the marked rows are the method's, row for row.
    /// </summary>
    [TestCase(1, 1)]
    [TestCase(63, 2)]
    [TestCase(64, 3)]
    [TestCase(65, 4)]
    [TestCase(130, 5)]
    [TestCase(1000 + 21, 6)]
    public void MarksWithTheirMaskInTheBallotAreTheMethods(int count, int seed)
    {
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = new World();
        using var scalar = new World();
        var random = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            var (g, f) = (new Grit((byte)random.Next(256)), new Fuse((byte)random.Next(8)));
            a[i] = vector.CreateEntity(g, f);
            b[i] = scalar.CreateEntity(g, f);
            if (i % 7 == 3) // presence holes: masked words
            {
                a[i].Remove<Fuse>();
                b[i].Remove<Fuse>();
            }
        }
        NarrowMarks.Quake(vector);
        NarrowMarks.QuakeScalar(scalar);
        NarrowMarks.Crack(vector);
        NarrowMarks.CrackScalar(scalar);
        for (int i = 0; i < count; i++)
        {
            Assert.That(a[i].Has<Cracked>(), Is.EqualTo(b[i].Has<Cracked>()), $"row {i}");
            Assert.That(a[i].Read<Grit>(), Is.EqualTo(b[i].Read<Grit>()), $"row {i}");
        }
        for (int i = 0; i < count; i++)
            if (i % 3 == 0 && a[i].Has<Cracked>()) // Settle's rows: Shaken without Cracked, in holes again
            {
                a[i].Remove<Cracked>();
                b[i].Remove<Cracked>();
            }
        NarrowMarks.Settle(vector);
        NarrowMarks.SettleScalar(scalar);
        for (int i = 0; i < count; i++)
        {
            Assert.That(a[i].Has<Cracked>(), Is.EqualTo(b[i].Has<Cracked>()), $"row {i}, settled");
            Assert.That(a[i].Has<Shaken>(), Is.EqualTo(b[i].Has<Shaken>()), $"row {i}, settled");
        }
    }

    /// <summary>
    /// A lambda pass that changes structure under a condition gets the vector loop a [ForEach] method does (its marked
    /// rows changed after the pass): it ends where the method row by row does.
    /// </summary>
    [TestCase(1000, 1)]
    [TestCase(77, 2)]
    [TestCase(3, 3)]
    public void ALambdaPassChangingStructureEndsWhereTheMethodDoes(int count, int seed)
    {
        using var vector = new World();
        using var scalar = new World();
        scalar.AddSystem<LambdaStunRows>();
        var random = new Random(seed);
        var a = new Entity[count];
        var b = new Entity[count];
        for (int i = 0; i < count; i++)
        {
            a[i] = vector.CreateEntity(new Stamina(random.Next(-100, 101)));
            b[i] = scalar.CreateEntity(a[i].Get<Stamina>());
            if (i % 5 == 0)
            {
                a[i].SetDaze(1);
                b[i].SetDaze(1);
            }
        }
        for (int round = 0; round < 4; round++)
        {
            for (int i = 0; i < count; i++)
            {
                int value = random.Next(-100, 101);
                a[i].SetStamina(value);
                b[i].SetStamina(value);
            }
            vector.ForEach(round, [Without<Daze>] static (Entity e, in Stamina v, int round) => { if ((v.Value & 7) == 3) e.SetDaze(round); });
            scalar.SetStunRound(round);
            scalar.Update();
            for (int i = 0; i < count; i++)
            {
                Assert.That(a[i].Has<Daze>(), Is.EqualTo(b[i].Has<Daze>()), $"Daze of row {i}, round {round}");
                if (a[i].Has<Daze>()) Assert.That(a[i].Get<Daze>(), Is.EqualTo(b[i].Get<Daze>()), $"Daze of row {i}, round {round}");
            }
        }
    }

    /// <summary>
    /// A lambda pass changing structure through a generated writer (<c>e.SetDaze</c>) that runs row by row: here a value
    /// per row keeps it scalar on any hardware, as the method's own job is what hardware without vectors runs for the
    /// vector form above. The generator cannot bind the writer (another generator's output), so it reads it by name: the
    /// job must not promise no structural change, or the frozen gate throws at the first change.
    /// </summary>
    [TestCase(1000, 1)]
    [TestCase(77, 2)]
    public void ALambdaPassChangingStructureRowByRowRunsUnfrozen(int count, int seed)
    {
        using var world = new World();
        var random = new Random(seed);
        var entities = new Entity[count];
        world.Reserve<Stamina>(count);
        for (int i = 0; i < count; i++)
        {
            entities[i] = world.CreateEntity(new Stamina(random.Next(-100, 101)));
            if (i % 5 == 0) entities[i].SetDaze(-1);
        }
        world.ForEach([Without<Daze>] static (Entity e, in Stamina v) => { if ((v.Value & 7) == 3) e.SetDaze(v.Value); });
        for (int i = 0; i < count; i++)
        {
            int value = entities[i].Get<Stamina>().Value;
            int? daze = i % 5 == 0 ? -1 : (value & 7) == 3 ? value : null;
            Assert.That(entities[i].Has<Daze>() ? entities[i].Get<Daze>().Ticks : (int?)null, Is.EqualTo(daze), $"row {i}");
        }
    }

    [Test]
    public void ATableEmptiedByTheMarkedRowsIsFreedInRowOrder()
    {
        // Every row of the tables Reap visits passes: whole tables are freed at once, their ids in row order.
        const int count = 300;
        var a = new Entity[count];
        var b = new Entity[count];
        using var vector = Make<VectorRules>(count, 9, a);
        using var scalar = Make<ScalarRules>(count, 9, b);
        for (int round = 0; round < 2; round++)
        {
            for (int i = 0; i < count; i++)
            {
                if (a[i].IsAlive && a[i].Has<Stamina>()) a[i].Set(new Stamina(-100));
                if (b[i].IsAlive && b[i].Has<Stamina>()) b[i].Set(new Stamina(-100));
            }
            vector.Update();
            scalar.Update();
            AssertSame(vector, scalar, a, b, round);
        }
        // The freed ids come back in the same order: new entities get the same ids in both worlds.
        for (int i = 0; i < 50; i++)
            Assert.That(vector.CreateEntity(new Stamina(1)).Id, Is.EqualTo(scalar.CreateEntity(new Stamina(1)).Id));
    }

    [Test]
    public void AUniqueKeyGivenUnderAConditionStaysScalar()
    {
        using var world = new World();
        world.AddSystem<CrownRule>();
        Assert.That(world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops,
            Is.EqualTo(new[] { "Crown: scalar (it gives Crest, a unique key, to the rows it marks: one value would be claimed by every row)" }));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PassesAllocateNothing(bool vectorized)
    {
        const int count = 4096 + 5;
        var a = new Entity[count];
        using var world = vectorized ? Make<VectorRules>(count, 11, a) : Make<ScalarRules>(count, 11, a);
        // Values that repeat every 4 rounds: after the warm-up every table the rules reach exists, so the rounds measured
        // change rows between tables that are there (a new combination of components would allocate its table).
        var values = new int[4, count];
        var random = new Random(3);
        for (int r = 0; r < 4; r++)
            for (int i = 0; i < count; i++) values[r, i] = random.Next(-100, 101);
        int round = 0;
        void Round()
        {
            for (int i = 0; i < count; i++)
                if (a[i].IsAlive && a[i].Has<Stamina>()) a[i].Set(new Stamina(values[round & 3, i]));
            round++;
            world.Update();
            world.GetSingleton<Emitted<Fallen>>().Items.Clear();
            world.GetSingleton<Emitted<Peak>>().Items.Clear();
        }
        Assert.That(Allocations.Steady(Round, 40, 8), Is.Zero); // tables, query caches, marks
    }

    private static void AssertVectorized(World world)
    {
        if (!System.Numerics.Vector.IsHardwareAccelerated) Assert.Ignore("no vector hardware: the scalar job runs");
        foreach (var loop in world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops)
            if (!loop.StartsWith("Shove", StringComparison.Ordinal))
                Assert.That(loop, Does.Contain(": vector"), loop);
    }

    private static void AssertSame(World vector, World scalar, Entity[] a, Entity[] b, int round)
    {
        for (int i = 0; i < a.Length; i++)
        {
            string at = $"round {round}, entity {i}";
            Assert.That(a[i].IsAlive, Is.EqualTo(b[i].IsAlive), at);
            if (!b[i].IsAlive) continue;
            Assert.That(a[i].Has<Retired>(), Is.EqualTo(b[i].Has<Retired>()), at);
            Assert.That(a[i].Has<Felled>(), Is.EqualTo(b[i].Has<Felled>()), at);
            Assert.That(a[i].Has<Shoved>(), Is.EqualTo(b[i].Has<Shoved>()), at);
            Assert.That(a[i].Has<Daze>() ? a[i].Read<Daze>().Ticks : -1, Is.EqualTo(b[i].Has<Daze>() ? b[i].Read<Daze>().Ticks : -1), at);
            Assert.That(a[i].Has<Aegis>(), Is.EqualTo(b[i].Has<Aegis>()), at);
            Assert.That(a[i].IsDisabled<Aegis>(), Is.EqualTo(b[i].IsDisabled<Aegis>()), at);
            if (b[i].Has<Aegis>() && !b[i].IsDisabled<Aegis>()) Assert.That(a[i].Read<Aegis>().Layers, Is.EqualTo(b[i].Read<Aegis>().Layers), at);
            Assert.That(a[i].Has<Banner>(), Is.EqualTo(b[i].Has<Banner>()), at);
        }

        // Records in row order, and rows in the same order: the moves after the pass keep the method's row order.
        Assert.That(Ids(vector.GetSingleton<Emitted<Fallen>>().Items), Is.EqualTo(Ids(scalar.GetSingleton<Emitted<Fallen>>().Items)), $"round {round}");
        Assert.That(Peaks(vector.GetSingleton<Emitted<Peak>>().Items), Is.EqualTo(Peaks(scalar.GetSingleton<Emitted<Peak>>().Items)), $"round {round}");
        vector.GetSingleton<Emitted<Fallen>>().Items.Clear();
        scalar.GetSingleton<Emitted<Fallen>>().Items.Clear();
        vector.GetSingleton<Emitted<Peak>>().Items.Clear();
        scalar.GetSingleton<Emitted<Peak>>().Items.Clear();

        Assert.That(vector.Index<Banner, int>().Count(7), Is.EqualTo(scalar.Index<Banner, int>().Count(7)));
        Assert.That(Destroyed(vector), Is.EqualTo(Destroyed(scalar)), () => $"round {round}: {string.Join(" ", Destroyed(vector))} / {string.Join(" ", Destroyed(scalar))}");
    }

    private static List<EntityId> Ids(in DynamicBuffer<Fallen> records)
    {
        var ids = new List<EntityId>();
        foreach (var record in records.AsReadOnlySpan()) ids.Add(record.Who);
        return ids;
    }

    private static List<int> Peaks(in DynamicBuffer<Peak> records)
    {
        var values = new List<int>();
        foreach (var record in records.AsReadOnlySpan()) values.Add(record.Value);
        return values;
    }

    private static EntityId[] Destroyed(World world)
    {
        var ids = new EntityId[1 << 16];
        world.DestroyedSince(0, ids, out int count);
        return ids.AsSpan(0, count).ToArray();
    }

    // Bounds out of order throw at the first row that reaches the clamp, as the method written does: the rows before it are
    // as it left them, those after untouched. With no such row nothing throws.
    [TestCase(-20, 20, false)]
    [TestCase(20, -20, true)]
    [TestCase(-1000, 1000, false)]
    [TestCase(4, 9, true)]   // in order without the margin
    public void AClampToBoundsOfThePassMatchesTheScalarLoop(int low, int high, bool throws)
    {
        const int count = 1000 + 13;
        var (a, b) = (new Entity[count], new Entity[count]);
        using var vector = new World();
        using var scalar = new World();
        foreach (var (world, entities) in new[] { (vector, a), (scalar, b) })
        {
            world.SetLimits(low, high);
            var random = new Random(3);
            for (int i = 0; i < count; i++) entities[i] = world.CreateEntity(new Stamina(random.Next(-100, 100)));
        }

        if (throws)
        {
            Assert.Throws<ArgumentException>(() => ClampedPasses.Hold(vector, 3));
            Assert.Throws<ArgumentException>(() => ClampedPasses.HoldRows(scalar, 3));
        }
        else
        {
            ClampedPasses.Hold(vector, 3);
            ClampedPasses.HoldRows(scalar, 3);
        }

        ClampedPasses.Cap(vector);
        ClampedPasses.CapRows(scalar);

        for (int i = 0; i < count; i++)
        {
            Assert.That(a[i].Stamina, Is.EqualTo(b[i].Stamina), $"entity {i}");
            Assert.That(a[i].Has<Shoved>(), Is.EqualTo(b[i].Has<Shoved>()), $"entity {i}");
            Assert.That(a[i].Has<Felled>(), Is.EqualTo(b[i].Has<Felled>()), $"entity {i}");
        }
    }
}
