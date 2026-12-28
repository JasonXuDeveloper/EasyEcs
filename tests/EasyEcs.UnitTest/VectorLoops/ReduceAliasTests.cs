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
    public record struct ExtraCell(int V) : IComponent { public int V = V; }
    public record struct NamedCell(string Name, int V) : IComponent { public int V = V; }
#pragma warning disable EECS017 // a stored handle is what this pass covers
    public record struct FollowCell(Entity Of) : IComponent;
#pragma warning restore EECS017
    public record struct LongKeyCell(long K) : IComponent, IIndexed<long> { readonly long IIndexed<long>.Key => K; }
    public record struct KeyCell(int K) : IComponent, IIndexed<int> { readonly int IIndexed<int>.Key => K; }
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
    [ForEach(SimdMode = SimdMode.Require)] public static void OfFriendsGathered(in PalCell f, Lookup<ScoreCell> points, ref int t) => t += points[f.To].Value.V;
    [ForEach] public static void OfFriendsInRuns(ReadOnlySpan<PalCell> run, Lookup<ScoreCell> points, ref int t) { foreach (var f in run) t += points[f.To].Value.V; }
    [ForEach] public static void OfTwoLookups(in PalCell f, Lookup<ScoreCell> points, Lookup<ExtraCell> extras, ref int t, ref int highest)
    {
        t += points[f.To].Value.V + extras[f.To].Value.V;
        highest = Math.Max(highest, points[f.To].Value.V);
    }
    [ForEach] public static void OfNamed(in PalCell f, Lookup<NamedCell> named, ref int t) => t += named[f.To].Value.V;
    [ForEach] public static void OfHandles(in FollowCell f, ref int t) => t += f.Of.Get<ScoreCell>().V;
    [ForEach] public static void OfLongKeys(in HeftCell w, Lookup<LongKeyCell> keys, ref int t) { if (keys.TryFind(w.V, out var e)) t += e.Get<ScoreCell>().V; }
    [ForEach] public static void OfEntities(EntitySpan entities, ReadOnlySpan<HeftCell> run, ref int t) { for (int i = 0; i < run.Length; i++) t += entities[i].Get<ScoreCell>().V; }
    [ForEach] public static void OfKeys(in HeftCell w, Lookup<KeyCell> keys, ref int t) { if (keys.TryFind((int)w.V, out var e)) t += e.Get<ScoreCell>().V; }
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
            entities[i].Set(new Aliased.FollowCell(entities[(i * 7 + 3) % rows]));
            entities[i].Set(new Aliased.KeyCell(i));
            entities[i].Set(new Aliased.LongKeyCell(i));
            entities[i].Set(new Aliased.NamedCell("n", i % 13));
            entities[i].Set(new Aliased.ExtraCell(i % 5));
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

    // Where a caller's int may lie, seen from a pass that looks ScoreCells up: outside every column, in one of another
    // component, in a ScoreCell of the pass's table, of a later table and of a row the pass does not visit.
    private static readonly (string Name, Place At)[] Places =
    [
        ("a field", static (_, _) => ref new Holder().V),
        ("another component", static (_, e) => ref e[e.Length / 3].Get<Aliased.ExtraCell>().V),
        ("the first row", static (_, e) => ref e[0].Get<Aliased.ScoreCell>().V),
        ("the last row", static (_, e) => ref e[^1].Get<Aliased.ScoreCell>().V),
        ("a row outside the pass", static (w, e) => ref Moved(w, e, outside: true).Get<Aliased.ScoreCell>().V),
        ("a later table", static (w, e) => ref Moved(w, e, outside: false).Get<Aliased.ScoreCell>().V),
        ("a row without the component of others", static (_, e) =>
        {
            e[0].Clone().Remove<Aliased.ScoreCell>(); // presence bits: no vector gathers from the column
            return ref e[^1].Get<Aliased.ScoreCell>().V;
        }),
        ("a singleton", static (w, _) => ref w.GetOrAddSingleton<Aliased.BonusHeld>().V),
    ];

    private sealed class Holder { public int V; }

    /// <summary>An entity in a table after the pass's, which a third of its rows look up.</summary>
    private static Entity Moved(World world, Entity[] entities, bool outside)
    {
        var entity = world.CreateEntity(new Aliased.ScoreCell(5), new Aliased.ExtraCell(1), new Aliased.OreSpot(new TilePos(9, 9, 9)));
        if (!outside) entity.Set(new Aliased.PalCell(entity));
        for (int i = 0; i < entities.Length; i += 3) entities[i].Set(new Aliased.PalCell(entity));
        return entity;
    }

    [Test]
    public void AVariableAnywhereBesideALookup()
    {
        foreach (var (name, at) in Places)
        {
            Same($"rows, {name}", at, (World w, Entity[] _, ref int t) => Aliased.OfFriends(w, ref t), Friends);
            Same($"gathers, {name}", at, (World w, Entity[] _, ref int t) => Aliased.OfFriendsGathered(w, ref t), Friends);
            Same($"runs, {name}", at, (World w, Entity[] _, ref int t) => Aliased.OfFriendsInRuns(w, ref t), Friends);
            int highest = 0, expected = 0;
            Same($"two lookups, {name}", at, (World w, Entity[] _, ref int t) => Aliased.OfTwoLookups(w, ref t, ref highest),
                (World w, Entity[] _, ref int t) =>
                {
                    foreach (var e in w.Query<Aliased.PalCell>())
                        Aliased.OfTwoLookups(e.Entity.Get<Aliased.PalCell>(), new Lookup<Aliased.ScoreCell>(w, null), new Lookup<Aliased.ExtraCell>(w, null), ref t, ref expected);
                });
            Assert.That(highest, Is.EqualTo(expected), name);
        }

        static void Friends(World w, Entity[] _, ref int t)
        {
            foreach (var e in w.Query<Aliased.PalCell>()) Aliased.OfFriends(e.Entity.Get<Aliased.PalCell>(), new Lookup<Aliased.ScoreCell>(w, null), ref t);
        }
    }

    [Test]
    public void AVariableInAManagedComponentLookedUp()
    {
        foreach (int row in new[] { 0, 5 })
            Same($"row {row}", (_, e) => ref e[Math.Min(row, e.Length - 1)].Get<Aliased.NamedCell>().V, (World w, Entity[] _, ref int t) => Aliased.OfNamed(w, ref t),
                EachRow((World w, Entity[] e, ref int t) => Aliased.OfNamed(e[0].Get<Aliased.PalCell>(), new Lookup<Aliased.NamedCell>(w, null), ref t)));
    }

    // An Entity a row holds or finds by a key reaches every component, whatever type the pass names.
    [Test]
    public void AVariableReachedThroughAnEntityOfAnotherRow()
    {
        static ref int Fifth(World w, Entity[] e) => ref e[Math.Min(5, e.Length - 1)].Get<Aliased.ScoreCell>().V;
        Same("a component's Entity", Fifth, (World w, Entity[] _, ref int t) => Aliased.OfHandles(w, ref t),
            EachRow((World _, Entity[] e, ref int t) => Aliased.OfHandles(e[0].Get<Aliased.FollowCell>(), ref t)));
        Pass found = EachRow((World w, Entity[] e, ref int t) => { if (w.Index<Aliased.KeyCell, int>().TryFind((int)e[0].Get<Aliased.HeftCell>().V, out var of)) t += of.Get<Aliased.ScoreCell>().V; });
        Same("a key of the variable's type", Fifth, (World w, Entity[] _, ref int t) => Aliased.OfKeys(w, ref t), found);
        Same("a key of another", Fifth, (World w, Entity[] _, ref int t) => Aliased.OfLongKeys(w, ref t), found);
        Same("a run's entities", Fifth, (World w, Entity[] _, ref int t) => Aliased.OfEntities(w, ref t),
            EachRow((World _, Entity[] e, ref int t) => t += e[0].Get<Aliased.ScoreCell>().V));
    }

    // The search a pass makes: none for memory no column's block holds, later than the rows that pay for it where one may.
    [Test]
    public void TheSearchWaitsForTheRowsThatPayForIt()
    {
        var (world, entities) = Filled(8);
        using var _ = world;
        int local = 0;
        Assert.That(Lookup<Aliased.ScoreCell>.MayHold(world, in local), Is.EqualTo((nint)0), "a local");
        Assert.That(Lookup<Aliased.NamedCell>.MayHold(world, in local), Is.EqualTo((nint)1), "a managed column is on the GC's heap");
        ref int other = ref entities[0].Get<Aliased.ExtraCell>().V;
        ref int own = ref entities[0].Get<Aliased.ScoreCell>().V;
        nint seen = Lookup<Aliased.ScoreCell>.MayHold(world, in other), seenOwn = Lookup<Aliased.ScoreCell>.MayHold(world, in own);
        Assert.That((seen, seenOwn), Is.EqualTo(((nint)1, (nint)1)));
        int rows = 0;
        while (Lookup<Aliased.ScoreCell>.Holds(world, in other, 8, ref seen)) rows += 8;
        Assert.That(seen, Is.EqualTo((nint)0));
        Assert.That(rows, Is.GreaterThanOrEqualTo(world.DescribeTables().Length * 32 - 8));
        while (seenOwn > 0) Assert.That(Lookup<Aliased.ScoreCell>.Holds(world, in own, 8, ref seenOwn), Is.True);
        Assert.That(Lookup<Aliased.ScoreCell>.Holds(world, in own, 8, ref seenOwn), Is.True, "found: every later run too");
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
        + "[NotSaved] public struct Held : IComponent { public int N; public int[] Of; } public struct Far : IComponent { public System.Numerics.Vector3 At; } "
        + "[NotSaved] public struct Deep : IComponent { public int K; public int[] Of; } [NotSaved] public struct Follows : IComponent { public Entity Of; } ";

    // A type that cannot hold the variable keeps the vector loop; one that may keeps the rows, and EECS055 says why.
    [TestCase("in A a, in L l, Lookup<Far> far, ref int t", "t += a.V; if (a.V == 9) t += (int)far[l.To].Value.At.X;", true)]
    [TestCase("in A a, in L l, Lookup<L> far, ref int t", "t += a.V; if (a.V == 9) t += far[l.To].Value.K;", true)] // looked for once a pass
    [TestCase("in A a, in L l, Lookup<Deep> far, ref int t", "t += a.V; if (a.V == 9) t += far[l.To].Value.K;", false)]
    [TestCase("Entity e, in A a, ref int t", "t += a.V; if (a.V == 9) t += (int)e.Get<Far>().At.X;", true)]
    [TestCase("in A a, in Follows f, ref int t", "t += a.V; if (a.V == 9) t += f.Of.Get<L>().K;", false)]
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
    [TestCase("[ForEach] static void M(in L l, Lookup<A> of, ref int t) => t += of[l.To].Value.V;", true, true)]
    [TestCase("[ForEach] static void M(in L l, Lookup<A> of, ref long t) => t += of[l.To].Value.V;", true, false)]
    [TestCase("[ForEach] static void M(in L l, Lookup<Deep> of, ref int t) => t += of[l.To].Value.K;", false, false)]
    [TestCase("[ForEach] static void M(in Follows f, ref int t) => t += f.Of.Get<A>().V;", false, false)]
    [TestCase("[ForEach] static void M(ReadOnlySpan<A> run, ref long t) { foreach (var a in run) t += a.V; }", true, false)]
    [TestCase("[ForEach] static void M(ReadOnlySpan<A> run, ref int t) { foreach (var a in run) t += a.V; }", true, true)]
    public void ARunsCopyIsOfAVariableThatCannotLieThere(string method, bool copy, bool tested)
    {
        string code = ReduceOpTests.Code("using System; " + Types + $"public static partial class S {{ {method} }}");
        Assert.That(code.Contains("var l"), Is.EqualTo(copy), code);
        Assert.That(code.Contains(".Holds("), Is.EqualTo(tested), code);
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
