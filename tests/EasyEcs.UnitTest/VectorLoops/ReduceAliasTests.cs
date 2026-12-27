using System;
using System.Linq;
using NUnit.Framework;
using static EasyEcs.UnitTest.TileTests;

namespace EasyEcs.UnitTest;

/// <summary>
/// Passes that reduce into the caller's variable and read, through each kind of parameter, memory that variable may lie in:
/// what a row reads there is what the rows before it left.
/// </summary>
public static partial class Aliased
{
    public record struct ScoreCell(int V) : IComponent { public int V = V; }
    public record struct HeftCell(long V) : IComponent;
    public record struct PalCell(EntityId To) : IComponent;
    public record struct OreSpot(TilePos Pos) : IComponent, ITile<TilePos>
    {
        readonly TilePos IIndexed<TilePos>.Key => Pos;
        static int ITileShape.Width => 4;
        static int ITileShape.Depth => 4;
        static TilePos ITile<TilePos>.Beside(TilePos p, TileFaces face) => new(p.X + 1000, p.Y, 0);
    }
    public record struct OreCell(int V);
    [NotSaved] public record struct CoinCell(int[] Coins) : IComponent;
    public record struct BonusHeld(int V) : ISingletonComponent { public int V = V; }
    public record struct Scored(long Sum, int Factor) { public int Factor = Factor; }

    [ForEach] public static void OfFriends(in PalCell f, Lookup<ScoreCell> points, ref int t) => t += points[f.To].Value.V;
#pragma warning disable EECS087 // the read through the World is what this pass covers
    [ForEach] public static void OfWorld(World world, in PalCell f, ref int t) => t += world.GetEntity(f.To).Get<ScoreCell>().V;
#pragma warning restore EECS087
#pragma warning disable EECS027 // the read through the Entity is what this pass covers
    [ForEach] public static void OfEntity(Entity e, in HeftCell w, ref int t) => t += e.Get<ScoreCell>().V + (int)w.V;
#pragma warning restore EECS027
    [ForEach] public static void OfColdEntity(Entity e, in HeftCell w, ref int t) { t += (int)w.V; if (w.V == 7) t += e.Get<ScoreCell>().V; }
    [ForEach] public static void OfBuffers(in DynamicBuffer<int> b, ref int t) { foreach (int x in b.AsReadOnlySpan()) t += x; }
    [ForEach] public static void OfIndexed(in DynamicBuffer<int> b, ref int t) { var s = b.AsReadOnlySpan(); for (int i = 0; i < s.Length; i++) t += s[i]; }
    [EntityMethod] public static void OfOne(in DynamicBuffer<int> b, ref int t) { foreach (int x in b.AsReadOnlySpan()) t += x; }
    [ForEach] public static void OfArrays(in CoinCell p, ref int t) => t += p.Coins[1];
    [ForEach] public static void OfTable(in HeftCell w, int[] table, ref int t) => t += table[(int)w.V];
    [ForEach] public static void OfSpan(in HeftCell w, ReadOnlySpan<int> table, ref int t) => t += table[(int)w.V];
    [ForEach] public static void OfRun(ReadOnlySpan<ScoreCell> run, ref int t) { foreach (var p in run) t += p.V; }
    [ForEach] public static void OfTiles(Tile<OreCell, OreSpot> ore, ref int t) { ore.ExchangeHalo(); t += ore[1, 0, 1].V; }
    [ForEach] public static void OfBonus(in ScoreCell p, in BonusHeld bonus, ref int t) => t += p.V + bonus.V;
    [ForEach] public static void OfValue(in ScoreCell p, in int add, ref int t) => t += p.V + add;
    [ForEach] public static void OfField(in ScoreCell p, in int factor, ref Scored t) { t.Sum += p.V; t.Factor += factor; }
}

[TestFixture]
public class ReduceAliasTests
{
    private delegate ref int Place(World world, Entity[] entities);
    private delegate void Pass(World world, Entity[] entities, ref int total);

    private static (World World, Entity[] Entities) Filled(int rows)
    {
        var world = new World();
        var entities = new Entity[rows];
        world.Reserve<Aliased.ScoreCell, Aliased.HeftCell>(rows);
        for (int i = 0; i < rows; i++) entities[i] = world.CreateEntity(new Aliased.ScoreCell(i % 11 + 1), new Aliased.HeftCell(i % 9));
        for (int i = 0; i < rows; i++)
        {
            entities[i].Set(new Aliased.PalCell(entities[(i * 7 + 3) % rows]));
            entities[i].Set(new Aliased.CoinCell([i, i + 1]));
            entities[i].Set(new DynamicBuffer<int>());
            for (int k = 0; k < 40; k++) entities[i].Get<DynamicBuffer<int>>().Add(k + i);
        }
        world.GetOrAddSingleton<Aliased.BonusHeld>() = new Aliased.BonusHeld(3);
        return (world, entities);
    }

    /// <summary>The pass over one world, the method called on each row in order over its twin: the variable, and every value it may be.</summary>
    private static void Same(string name, Place place, Pass pass, Pass rows)
    {
        foreach (int count in new[] { 1, 16, 65, 200 })
        {
            var (world, entities) = Filled(count);
            var (twin, twins) = Filled(count);
            using var _ = world;
            using var __ = twin;
            ref int total = ref place(world, entities);
            ref int expected = ref place(twin, twins);
            pass(world, entities, ref total);
            rows(twin, twins, ref expected);
            Assert.That(total, Is.EqualTo(expected), $"{name}, {count} rows");
            Assert.That(entities.Select(e => e.Get<Aliased.ScoreCell>()), Is.EqualTo(twins.Select(e => e.Get<Aliased.ScoreCell>())), $"{name}, {count} rows");
        }
    }

    private static Pass EachRow(Pass row) => (World world, Entity[] entities, ref int total) =>
    {
        foreach (var entity in entities) row(world, [entity], ref total);
    };

    [Test]
    public void AVariableInAComponentReadOfOtherEntities()
    {
        static ref int Third(World w, Entity[] e) => ref e[e.Length / 3].Get<Aliased.ScoreCell>().V;
        Same("Lookup", Third, (World w, Entity[] _, ref int t) => Aliased.OfFriends(w, ref t),
            EachRow((World w, Entity[] e, ref int t) => Aliased.OfFriends(e[0].Get<Aliased.PalCell>(), new Lookup<Aliased.ScoreCell>(w, null), ref t)));
        Same("World", Third, (World w, Entity[] _, ref int t) => Aliased.OfWorld(w, ref t),
            EachRow((World w, Entity[] e, ref int t) => Aliased.OfWorld(w, e[0].Get<Aliased.PalCell>(), ref t)));
        Same("Entity", Third, (World w, Entity[] _, ref int t) => Aliased.OfEntity(w, ref t),
            EachRow((World w, Entity[] e, ref int t) => Aliased.OfEntity(e[0], e[0].Get<Aliased.HeftCell>(), ref t)));
        Same("Entity in a cold branch", (_, e) => ref e[Math.Min(7, e.Length - 1)].Get<Aliased.ScoreCell>().V, (World w, Entity[] _, ref int t) => Aliased.OfColdEntity(w, ref t),
            EachRow((World w, Entity[] e, ref int t) => Aliased.OfColdEntity(e[0], e[0].Get<Aliased.HeftCell>(), ref t)));
    }

    [Test]
    public void AVariableInARowsBufferOrArray()
    {
        static ref int Element(World w, Entity[] e) => ref e[e.Length / 2].Get<DynamicBuffer<int>>().AsSpan()[20];
        Same("DynamicBuffer", Element, (World w, Entity[] _, ref int t) => Aliased.OfBuffers(w, ref t),
            EachRow((World _, Entity[] e, ref int t) => { foreach (ref int x in e[0].Get<DynamicBuffer<int>>().AsSpan()) t += x; }));
        Same("a loop over an index", Element, (World w, Entity[] _, ref int t) => Aliased.OfIndexed(w, ref t),
            EachRow((World _, Entity[] e, ref int t) => { foreach (ref int x in e[0].Get<DynamicBuffer<int>>().AsSpan()) t += x; }));
        Same("an [EntityMethod]", Element, EachRow((World _, Entity[] e, ref int t) => Aliased.OfOne(e[0], ref t)),
            EachRow((World _, Entity[] e, ref int t) => { foreach (ref int x in e[0].Get<DynamicBuffer<int>>().AsSpan()) t += x; }));
        Same("an array", (_, e) => ref e[e.Length / 2].Get<Aliased.CoinCell>().Coins[1], (World w, Entity[] _, ref int t) => Aliased.OfArrays(w, ref t),
            EachRow((World _, Entity[] e, ref int t) => Aliased.OfArrays(e[0].Get<Aliased.CoinCell>(), ref t)));
    }

    [Test]
    public void AVariableInATableOfTheCallers()
    {
        int[] table = [.. Enumerable.Range(1, 9)], twin = [.. table];
        var (world, entities) = Filled(100);
        using var _ = world;
        Aliased.OfTable(world, table, ref table[4]);
        foreach (var e in entities) Aliased.OfTable(e.Get<Aliased.HeftCell>(), twin, ref twin[4]);
        Assert.That(table, Is.EqualTo(twin));
        Aliased.OfSpan(world, table, ref table[5]);
        foreach (var e in entities) Aliased.OfSpan(e.Get<Aliased.HeftCell>(), twin, ref twin[5]);
        Assert.That(table, Is.EqualTo(twin));
    }

    [Test]
    public void AVariableInTheRunABatchMethodTakes() =>
        Same("Span", (_, e) => ref e[e.Length / 2].Get<Aliased.ScoreCell>().V, (World w, Entity[] _, ref int t) => Aliased.OfRun(w, ref t),
            EachRow((World _, Entity[] e, ref int t) => t += e[0].Get<Aliased.ScoreCell>().V));

    [Test]
    public void AVariableInACellOfATile()
    {
        using var world = new World();
        Span<int> cells = [5, 11, 3];
        var tiles = new Entity[3];
        for (int i = 0; i < 3; i++)
        {
            tiles[i] = world.CreateEntity(new Aliased.OreSpot(new TilePos(i, 0, 0)), new DynamicBuffer<Aliased.OreCell>());
            tiles[i].Get<DynamicBuffer<Aliased.OreCell>>().SetCount(16).Fill(new Aliased.OreCell(cells[i]));
        }
        ref int total = ref System.Runtime.InteropServices.MemoryMarshal.Cast<Aliased.OreCell, int>(tiles[1].Get<DynamicBuffer<Aliased.OreCell>>().AsSpan())[5];
        Aliased.OfTiles(world, ref total);
        foreach (ref int cell in cells) cells[1] += cell;
        Assert.That(total, Is.EqualTo(cells[1]));
    }

    [Test]
    public void AVariableThatIsAnotherOfTheCallersValues()
    {
        Same("a singleton", (w, _) => ref w.GetOrAddSingleton<Aliased.BonusHeld>().V, (World w, Entity[] _, ref int t) => Aliased.OfBonus(w, ref t),
            EachRow((World w, Entity[] e, ref int t) => Aliased.OfBonus(e[0].Get<Aliased.ScoreCell>(), in w.GetOrAddSingleton<Aliased.BonusHeld>(), ref t)));
        Same("an in value", (w, _) => ref w.GetOrAddSingleton<Aliased.BonusHeld>().V, (World w, Entity[] _, ref int t) => Aliased.OfValue(w, in t, ref t),
            EachRow((World _, Entity[] e, ref int t) => Aliased.OfValue(e[0].Get<Aliased.ScoreCell>(), in t, ref t)));
        var (world, entities) = Filled(20);
        using var _ = world;
        Aliased.Scored totals = new(1, 3), expected = totals;
        Aliased.OfField(world, in totals.Factor, ref totals);
        foreach (var e in entities) Aliased.OfField(e.Get<Aliased.ScoreCell>(), in expected.Factor, ref expected);
        Assert.That(totals, Is.EqualTo(expected), "a field of the struct");
    }

    private const string Types = "using EasyEcs; public struct A : IComponent { public int V; } public struct L : IComponent { public EntityId To; public int K; } "
        + "[NotSaved] public struct Held : IComponent { public int N; public int[] Of; } public struct Far : IComponent { public System.Numerics.Vector3 At; } ";

    // A type that cannot hold the variable keeps the vector loop; one that may keeps the rows, and EECS055 says why.
    [TestCase("in A a, in L l, Lookup<Far> far, ref int t", "t += a.V; if (a.V == 9) t += (int)far[l.To].Value.At.X;", true)]
    [TestCase("in A a, in L l, Lookup<L> far, ref int t", "t += a.V; if (a.V == 9) t += far[l.To].Value.K;", false)]
    [TestCase("in A a, in L l, Lookup<L> far, ref long t", "t += a.V; if (a.V == 9) t += far[l.To].Value.K;", true)]
    [TestCase("in A a, int[] table, ref int t", "t += a.V; if (a.V == 9) t += table[0];", true)] // tested once a run
    [TestCase("Entity e, in A a, ref int t", "t += a.V; if (a.V == 9) t += e.Id.Index;", true)]
    [TestCase("Entity e, in A a, ref int t", "t += a.V; if (a.V == 9) t += e.Get<L>().K;", false)]
    public void OnlyATypeThatMayHoldTheVariableKeepsTheRows(string parameters, string body, bool vector)
    {
        string source = Types + $"public static partial class S {{ [ForEach(SimdMode = SimdMode.Require)] static void M({parameters}) {{ {body} }} }}";
        string reasons = string.Concat(GeneratorTests.Analyze([source]).Result.Where(d => d.Id is "EECS055" or "EECS056").Select(d => d.GetMessage()));
        Assert.That(reasons, vector ? Is.Empty : Does.Contain("it takes 't' by ref, which may lie in what a row reads through"));
    }

    // What no lane holds runs row by row anyway: on the run's copy of a variable that cannot lie there, through the ref itself
    // where it may, and a loop over the elements tests its span.
    [TestCase("[ForEach] static void M(in DynamicBuffer<int> b, ref long t) { foreach (int x in b.AsReadOnlySpan()) t += x; }", true, false)]
    [TestCase("[ForEach] static void M(in DynamicBuffer<int> b, ref int t) { foreach (int x in b.AsReadOnlySpan()) t += x; }", false, true)]
    [TestCase("[ForEach] static void M(in Held h, ref long t) => t += h.Of[0];", true, false)]
    [TestCase("[ForEach] static void M(in Held h, ref int t) => t += h.Of[0];", false, false)]
    [TestCase("[ForEach] static void M(in A a, World w, ref int t) => t += a.V;", false, false)]
    [TestCase("[ForEach] static void M(ReadOnlySpan<A> run, ref long t) { foreach (var a in run) t += a.V; }", true, false)]
    [TestCase("[ForEach] static void M(ReadOnlySpan<A> run, ref int t) { foreach (var a in run) t += a.V; }", true, true)]
    public void ARunsCopyIsOfAVariableThatCannotLieThere(string method, bool copy, bool tested)
    {
        string code = ReduceOpTests.Code("using System; " + Types + $"public static partial class S {{ {method} }}");
        Assert.That(code.Contains("var l"), Is.EqualTo(copy), code);
        Assert.That(code.Contains("LaneKernel.Holds("), Is.EqualTo(tested), code);
        Assert.That(code.Contains("__Elements0("), Is.EqualTo(method.Contains("foreach")), code);
    }

    [Test]
    public void APairMethodTakesNoVariableByRef()
    {
        string source = "using EasyEcs; public struct Fp : IComponent { public float X, Y; } public static partial class S { [ForEach] static void M("
            + "in Fp p, [Neighbor] in Fp q, ref int t) { float dx = p.X - q.X, dy = p.Y - q.Y; if (dx * dx + dy * dy >= 4f) return; t++; } }";
        Assert.That(GeneratorTests.Analyze([source]).Result.Select(d => d.GetMessage()), Has.Some.Contains("takes 't'"));
    }
}
