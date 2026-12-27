using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Methods that read arrays of static readonly fields (Kernel.Arrays.cs): what a vector loop makes of them is the method's
/// result bit for bit, also when an element changes, an array is too short, or the caller's variable lies in one.
/// </summary>
public static class StaticArrays
{
    public record struct Rower(float X, float Y) : IComponent { public float X = X, Y = Y; }
    public record struct Rudder : IComponent { public float X, Y; }
    public record struct Simmer(float V) : IComponent { public float V = V; }
    public record struct Rung(int V) : IComponent, ITracked { public int V = V; }
    public record struct Sumup(int V) : IComponent { public int V = V; }
    public struct Station { public float X, Y; public int Kind; }
    public enum Calling { None, Smith = 5, Baker = 9 }
    public record struct Errand(Calling V) : IComponent { public Calling V = V; }

    public static readonly float[] Gains = [0.5f, -2, float.NaN, 3.25f];
    public static readonly int[] Steps = { 3, -7, int.MaxValue, 11, 5, 6, 7, 8 };
    public static readonly Calling[] Callings = [Calling.Baker, Calling.Smith, Calling.None];
    public static readonly Station[] Stations = new Station[5];
    public static readonly float[] Short = new float[3];
    public static readonly float[] Missing = Nothing();
    public static readonly int[] Codes = new int[8]; // an int per code: the wrong length for its table when replaced
    private static readonly float s_own = 1.5f;
    private static readonly float[] s_mine = [2, 4, 8];

    static StaticArrays()
    {
        for (int i = 0; i < Stations.Length; i++) Stations[i] = new Station { X = i * 1.5f - 2, Y = 7 - i, Kind = i * i };
        for (int i = 0; i < Codes.Length; i++) Codes[i] = 100 - i;
    }

    private static float[] Nothing() => null;

    /// <summary>The nearest of sixteen points a class keeps to itself.</summary>
    public static class Route
    {
        private static readonly float[] Xs = new float[16], Ys = new float[16];

        static Route()
        {
            for (int i = 0; i < 16; i++) (Xs[i], Ys[i]) = (i % 4 * 10 - 15, i / 4 * 10 - 15);
            (Xs[9], Ys[9]) = (Xs[2], Ys[2]); // a tie
        }

        public static void Nearest(float x, float y, ref float ax, ref float ay)
        {
            float best = float.MaxValue, bx = 0, by = 0;
            for (int i = 0; i < 16; i++)
            {
                float dx = Xs[i] - x, dy = Ys[i] - y, d = dx * dx + dy * dy;
                if (d < best) (best, bx, by) = (d, dx, dy);
            }
            (ax, ay) = (bx, by);
        }

        public static void Move(int i, float x) => Xs[i] = x;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Steer(in Rower s, ref Rudder a) => Route.Nearest(s.X, s.Y, ref a.X, ref a.Y);

    [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
    public static void SteerParallel(in Rower s, ref Rudder a) => Route.Nearest(s.X, s.Y, ref a.X, ref a.Y);

    [ForEach(SimdMode = SimdMode.Require), Changed<Rung>]
    public static void SteerChanged(in Rower s, ref Rudder a) => Route.Nearest(s.X, s.Y, ref a.X, ref a.Y);

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Constant(ref Rower s) { s.X = s.X * Gains[3] + s_own; s.Y = s.Y + s_mine[2] - Gains[0]; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void ByCounter(ref Sumup t) { for (int i = 0; i < 4; i++) t.V = t.V * 31 + Steps[2 * i + 1] - Steps[7 - i]; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void ToItsLength(ref Sumup t) { for (int i = 0; i < Steps.Length; i++) t.V = (t.V ^ Steps[i]) + Steps.Length; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfEach(ref Rower s, ref Sumup t)
    {
        foreach (var place in Stations)
        {
            if (place.X > s.X) s.X = place.X;
            s.Y += place.Y;
            t.V += place.Kind;
        }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfEnums(ref Errand w, ref Sumup t) { foreach (var trade in Callings) if (w.V == trade) t.V++; w.V = Callings[1]; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Pick(ref Simmer w, in Rung k) => w.V += Gains[k.V];

    [ForEach(SimdMode = SimdMode.Require)]
    public static void PickField(ref Simmer w, in Rung k) => w.V += Stations[k.V].Y * Stations[k.V].X;

    [ForEach(SimdMode = SimdMode.Require)]
    public static void PastTheEnd(ref Simmer w, in Rung k) { w.V += 1; if (k.V > 60) for (int i = 0; i < 4; i++) w.V += Short[i]; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void OfNull(ref Simmer w, in Rung k) { w.V += 1; if (k.V > 60) w.V += Missing[0]; }

    [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
    public static void PastTheEndParallel(ref Simmer w, in Rung k) { w.V += 1; if (k.V > 60) for (int i = 0; i < 4; i++) w.V += Short[i]; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Heat(int slot) { Gains[0] += slot; Gains[3] -= 1; }

    // the call writes the elements that the rows after it read, from the setup, in place and as a table
    [ForEach(SimdMode = SimdMode.Require)]
    public static void WrittenByABranch(ref Simmer w, in Rung k)
    {
        if (k.V == 3) Heat(k.V);
        w.V += Gains[0];
        for (int i = 0; i < 2; i++) w.V += Gains[3 * i];
        w.V -= Gains[k.V & 1];
    }

    // the table is first loaded in a branch that turns out to be cold
    [ForEach(SimdMode = SimdMode.Require)]
    public static void TableInAColdBranch(ref Sumup t, in Rung k)
    {
        if (k.V == 5) { t.V += Codes[k.V]; Heat(0); }
        t.V += Codes[k.V];
    }
}

/// <summary>Reductions into a variable that may lie in the static memory the rows read.</summary>
public static class StaticAliases
{
    public static readonly int[] Table = new int[8];
    private static readonly int[] s_hidden = new int[4];
    public static readonly float[] Floats = new float[4];
    public static int Bonus;
    public static readonly StaticArrays.Sumup[] Cells = new StaticArrays.Sumup[3];
    public static readonly List<int> Listed = [1, 2, 3];

    public static void Reset()
    {
        for (int i = 0; i < Table.Length; i++) Table[i] = i + 1;
        for (int i = 0; i < 4; i++) (s_hidden[i], Floats[i]) = (i + 2, i + 0.5f);
        Bonus = 1;
        for (int i = 0; i < 3; i++) Cells[i].V = i + 1;
        (Listed[0], Listed[1], Listed[2]) = (1, 2, 3);
    }

    public static ref int Hidden => ref s_hidden[1];
    public static ref int InList => ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Listed)[1];
    public static int FromHidden(int i) => s_hidden[i];
    [MethodImpl(MethodImplOptions.NoInlining)] private static int Slow(int i) => Table[i];

    [ForEach(SimdMode = SimdMode.Require)] public static void OfElement(in StaticArrays.Rung k, ref int t) => t += k.V + Table[2];
    [ForEach(SimdMode = SimdMode.Require)] public static void OfElements(in StaticArrays.Rung k, ref int t) => t += k.V * Table[1] - Table[0] + Table[3];
    [ForEach(SimdMode = SimdMode.Require)] public static void OfTable(in StaticArrays.Rung k, ref int t) => t += Table[k.V & 7];
    [ForEach(SimdMode = SimdMode.Require)] public static void OfHelper(in StaticArrays.Rung k, ref int t) => t += k.V ^ FromHidden(1);
    [ForEach] public static void OfHelperByRow(in StaticArrays.Rung k, ref int t) => t += FromHidden(k.V & 3);
    [ForEach] public static void OfFloats(in StaticArrays.Rung k, ref float t) => t += Floats[k.V & 3];
    [ForEach] public static void OfField(in StaticArrays.Rung k, ref int t) => t += k.V + Bonus;
    [ForEach] public static void OfStructs(in StaticArrays.Rung k, ref int t) => t += k.V + Cells[1].V;
    [ForEach] public static void OfList(in StaticArrays.Rung k, ref int t) => t += k.V + Listed[1];
    [ForEach] public static void OfColdBranch(in StaticArrays.Rung k, ref int t) { t += k.V; if (k.V == 9) t += Slow(2); }
    [ForEach] public static void OfProperty(in StaticArrays.Rung k, ref int t) => t += k.V + Doubled;
    private static int Doubled => Table[4] * 2;
}

/// <summary>Types that say when their static constructor ran.</summary>
public static class Started
{
    public static readonly List<string> Log = [];

    public static class Always { public static readonly float[] V = [1, 2]; static Always() => Log.Add("always"); }
    public static class Sometimes { public static readonly float[] V = [1, 2]; static Sometimes() => Log.Add("sometimes"); }

    [ForEach(SimdMode = SimdMode.Require)] public static void ReadsAlways(ref StaticArrays.Simmer w) => w.V += Always.V[1];

#pragma warning disable EECS055 // row by row, as the constructor must not run before a row takes the branch
    [ForEach] public static void ReadsSometimes(ref StaticArrays.Simmer w) { if (w.V > 1000) w.V += Sometimes.V[1]; }
#pragma warning restore EECS055
}

[TestFixture, NonParallelizable] // the arrays are shared
public class StaticArrayTests
{
    private static readonly int[] Counts = [1, 3, 8, 17, 64, 100, 333];

    private static (World World, Entity[] Entities) Filled(int rows)
    {
        var world = new World();
        world.Reserve<StaticArrays.Rower, StaticArrays.Rudder, StaticArrays.Simmer, StaticArrays.Rung>(rows);
        var random = new Random(rows);
        float[] odd = [float.NaN, 0f, -0f, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, 0f];
        var entities = new Entity[rows];
        float Value(int i) => i % 13 == 5 ? odd[i / 13 % odd.Length] : random.NextSingle() * 40 - 20;
        for (int i = 0; i < rows; i++)
        {
            entities[i] = world.CreateEntity(new StaticArrays.Rower(Value(i), Value(i + 3)), new StaticArrays.Rudder(), new StaticArrays.Simmer(i), new StaticArrays.Rung(i % 4));
            entities[i].Set(new StaticArrays.Sumup(random.Next()));
            entities[i].Set(new StaticArrays.Errand((StaticArrays.Calling)(i % 10)));
        }
        return (world, entities);
    }

    /// <summary>A world's values as bits: a NaN is the NaN the method gives.</summary>
    private static int[] Bits(Entity[] entities) =>
    [
        .. entities.SelectMany(e => new[]
        {
            Bits(e.Read<StaticArrays.Rower>().X), Bits(e.Read<StaticArrays.Rower>().Y), Bits(e.Read<StaticArrays.Rudder>().X), Bits(e.Read<StaticArrays.Rudder>().Y),
            Bits(e.Read<StaticArrays.Simmer>().V), e.Read<StaticArrays.Sumup>().V, (int)e.Read<StaticArrays.Errand>().V,
        }),
    ];

    private static int Bits(float value) => float.IsNaN(value) ? int.MinValue : BitConverter.SingleToInt32Bits(value);

    private static void Same(Action<World> pass, Action<Entity> row, Action reset = null)
    {
        foreach (int count in Counts)
        {
            var (world, entities) = Filled(count);
            var (twin, twins) = Filled(count);
            using var _ = world;
            using var __ = twin;
            reset?.Invoke();
            pass(world);
            reset?.Invoke();
            foreach (var e in twins) row(e);
            Assert.That(Bits(entities), Is.EqualTo(Bits(twins)), $"{count} rows");
        }
        reset?.Invoke();
    }

    [Test]
    public void TheNearestPointOfAHelpersOwnArrays()
    {
        static void Row(Entity e) => StaticArrays.Steer(e.Read<StaticArrays.Rower>(), ref e.Get<StaticArrays.Rudder>());
        Same(StaticArrays.Steer, Row);
        Same(StaticArrays.SteerParallel, Row);
    }

    [Test]
    public void AMaskedPassReadsThemToo()
    {
        var (world, entities) = Filled(150);
        var (twin, twins) = Filled(150);
        using var _ = world;
        using var __ = twin;
        StaticArrays.SteerChanged(world, 0);
        world.Update();
        ulong since = world.ChangeTick;
        for (int i = 0; i < 150; i++) entities[i].Set(new StaticArrays.Rower(i, -i));
        for (int i = 0; i < 150; i += 1 + i % 5) entities[i].Set(new StaticArrays.Rung(1));
        StaticArrays.SteerChanged(world, since);
        foreach (var e in twins) StaticArrays.Steer(e.Read<StaticArrays.Rower>(), ref e.Get<StaticArrays.Rudder>());
        for (int i = 0; i < 150; i++) twins[i].Set(new StaticArrays.Rower(i, -i));
        for (int i = 0; i < 150; i += 1 + i % 5) StaticArrays.Steer(twins[i].Get<StaticArrays.Rower>(), ref twins[i].Get<StaticArrays.Rudder>());
        Assert.That(entities.Select(e => e.Read<StaticArrays.Rudder>()), Is.EqualTo(twins.Select(e => e.Read<StaticArrays.Rudder>())));
    }

    [Test]
    public void ElementsAtConstantsAndCounters()
    {
        Same(StaticArrays.Constant, static e => StaticArrays.Constant(ref e.Get<StaticArrays.Rower>()));
        Same(StaticArrays.ByCounter, static e => StaticArrays.ByCounter(ref e.Get<StaticArrays.Sumup>()));
        Same(StaticArrays.ToItsLength, static e => StaticArrays.ToItsLength(ref e.Get<StaticArrays.Sumup>()));
        Same(StaticArrays.OfEach, static e => StaticArrays.OfEach(ref e.Get<StaticArrays.Rower>(), ref e.Get<StaticArrays.Sumup>()));
        Same(StaticArrays.OfEnums, static e => StaticArrays.OfEnums(ref e.Get<StaticArrays.Errand>(), ref e.Get<StaticArrays.Sumup>()));
    }

    [Test]
    public void ElementsAtAnIndexOfTheRow()
    {
        Same(StaticArrays.Pick, static e => StaticArrays.Pick(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()));
        Same(StaticArrays.PickField, static e => StaticArrays.PickField(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()));
        Same(StaticArrays.TableInAColdBranch, static e => StaticArrays.TableInAColdBranch(ref e.Get<StaticArrays.Sumup>(), e.Read<StaticArrays.Rung>()));
    }

    /// <summary>The pass and the method row by row throw the same exception, with the same rows written before it.</summary>
    private static void Throws<TException>(Action<World> pass, Action<Entity> row, int slot) where TException : Exception
    {
        foreach (int at in new[] { 0, 5, 40, 99 })
        {
            var (world, entities) = Filled(100);
            var (twin, twins) = Filled(100);
            using var _ = world;
            using var __ = twin;
            entities[at].Get<StaticArrays.Rung>().V = slot;
            twins[at].Get<StaticArrays.Rung>().V = slot;
            Assert.That(() => pass(world), NUnit.Framework.Throws.TypeOf<TException>(), $"row {at}");
            Assert.That(() => { foreach (var e in twins) row(e); }, NUnit.Framework.Throws.TypeOf<TException>(), $"row {at}");
            Assert.That(Bits(entities), Is.EqualTo(Bits(twins)), $"row {at}");
        }
    }

    [Test]
    public void AReadOutsideTheArrayThrowsInItsRow()
    {
        Throws<IndexOutOfRangeException>(StaticArrays.PastTheEnd, static e => StaticArrays.PastTheEnd(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()), 61);
        Throws<NullReferenceException>(StaticArrays.OfNull, static e => StaticArrays.OfNull(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()), 61);
        foreach (int slot in new[] { 4, -1, int.MaxValue, int.MinValue })
            Throws<IndexOutOfRangeException>(StaticArrays.Pick, static e => StaticArrays.Pick(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()), slot);
        Throws<IndexOutOfRangeException>(StaticArrays.PickField, static e => StaticArrays.PickField(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()), 5);
    }

    [Test]
    public void AShortArrayNoRowReadsPastIsNoError()
    {
        static void Row(Entity e) => StaticArrays.PastTheEnd(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>());
        Same(StaticArrays.PastTheEnd, Row);
        Same(StaticArrays.PastTheEndParallel, Row);
        Same(StaticArrays.OfNull, static e => StaticArrays.OfNull(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()));
    }

    [Test]
    public void AnElementWrittenDuringThePass() =>
        Same(StaticArrays.WrittenByABranch, static e => StaticArrays.WrittenByABranch(ref e.Get<StaticArrays.Simmer>(), e.Read<StaticArrays.Rung>()),
            static () => (StaticArrays.Gains[0], StaticArrays.Gains[3]) = (0.5f, 3.25f));

    [Test]
    public void AnElementWrittenBetweenPasses()
    {
        static void Row(Entity e) => StaticArrays.Steer(e.Read<StaticArrays.Rower>(), ref e.Get<StaticArrays.Rudder>());
        Same(StaticArrays.Steer, Row);
        StaticArrays.Route.Move(7, 3.5f);
        try { Same(StaticArrays.Steer, Row); }
        finally { StaticArrays.Route.Move(7, 15); }
    }

    private delegate void Into<T>(World world, ref T total);
    private delegate void Row<T>(in StaticArrays.Rung slot, ref T total);
    private delegate ref T Of<T>();

    private static void Aliased<T>(string name, Of<T> place, Into<T> pass, Row<T> row)
    {
        foreach (int count in new[] { 1, 16, 65, 200 })
        {
            var (world, entities) = Filled(count);
            using var _ = world;
            for (int i = 0; i < count; i++) entities[i].Get<StaticArrays.Rung>().V = i % 11;
            StaticAliases.Reset();
            pass(world, ref place());
            T total = place();
            StaticAliases.Reset();
            ref T expected = ref place();
            foreach (var e in entities) row(e.Read<StaticArrays.Rung>(), ref expected);
            Assert.That(total, Is.EqualTo(expected), $"{name}, {count} rows");
        }
    }

    [Test]
    public void TheCallersVariableLiesInWhatTheRowsRead()
    {
        Aliased("an element", static () => ref StaticAliases.Table[2], StaticAliases.OfElement, StaticAliases.OfElement);
        Aliased("elements", static () => ref StaticAliases.Table[1], StaticAliases.OfElements, StaticAliases.OfElements);
        Aliased("a table", static () => ref StaticAliases.Table[5], StaticAliases.OfTable, StaticAliases.OfTable);
        Aliased("a helper's array", static () => ref StaticAliases.Hidden, StaticAliases.OfHelper, StaticAliases.OfHelper);
        Aliased("a helper's array, by row", static () => ref StaticAliases.Hidden, StaticAliases.OfHelperByRow, StaticAliases.OfHelperByRow);
        Aliased("a float sum", static () => ref StaticAliases.Floats[2], StaticAliases.OfFloats, StaticAliases.OfFloats);
        Aliased("a static field", static () => ref StaticAliases.Bonus, StaticAliases.OfField, StaticAliases.OfField);
        Aliased("a field of an element", static () => ref StaticAliases.Cells[1].V, StaticAliases.OfStructs, StaticAliases.OfStructs);
        Aliased("a list", static () => ref StaticAliases.InList, StaticAliases.OfList, StaticAliases.OfList);
        Aliased("a cold branch", static () => ref StaticAliases.Table[2], StaticAliases.OfColdBranch, StaticAliases.OfColdBranch);
        Aliased("a property", static () => ref StaticAliases.Table[4], StaticAliases.OfProperty, StaticAliases.OfProperty);
    }

    [Test]
    public void AVariableBesideThem()
    {
        var (world, entities) = Filled(200);
        using var _ = world;
        StaticAliases.Reset();
        int total = 5, expected = 5;
        StaticAliases.OfTable(world, ref total);
        foreach (var e in entities) StaticAliases.OfTable(e.Read<StaticArrays.Rung>(), ref expected);
        Assert.That(total, Is.EqualTo(expected));
    }

    [Test]
    public void AStaticConstructorRunsWhenTheFirstRowReadsItsType()
    {
        using (var empty = new World())
        {
            Started.ReadsAlways(empty);
            Assert.That(Started.Log, Is.Empty); // no row, no constructor
        }
        var (world, entities) = Filled(40);
        using var _ = world;
        Started.ReadsSometimes(world);
        Assert.That(Started.Log, Does.Not.Contain("sometimes"));
        Started.ReadsAlways(world);
        Assert.That(Started.Log, Is.EqualTo(new[] { "always" }));
        entities[30].Get<StaticArrays.Simmer>().V = 2000;
        Started.ReadsSometimes(world);
        Assert.That(Started.Log, Is.EqualTo(new[] { "always", "sometimes" }));
        Assert.That(entities[30].Get<StaticArrays.Simmer>().V, Is.EqualTo(2002));
    }
}
