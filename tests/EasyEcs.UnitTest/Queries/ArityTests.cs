using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// The members ArityGenerator writes for 1 to 9 components, each arity by the same program: a template expanded per arity
/// and compiled once. Component i of row r holds 10 r + i and every entity has all nine, so a member that took another
/// component's bit, column or stamp at one arity reads a wrong value or stamps a component it was not given.
/// </summary>
public class ArityTests
{
    private const int Most = 9;

    // In the templates, [*text|separator*] is the text once per component of the arity (# the component's number, from
    // 1), [!text|separator!] once per component of all nine, and @ the arity.
    private const string Shared = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using EasyEcs;
        using NUnit.Framework;
        namespace Arity;

        [*public record struct K#(int Value) : IComponent, ITracked, IIndexed<int> { public int Key => Value; }|
        *]
        public struct Moved : IComponent;
        public record struct Hits(int Value) : IComponent;

        public static class Rows
        {
            public static World World() => new(new WorldOptions { MaxDegreeOfParallelism = 2 });

            /// <summary>Entities with all nine components, component i of row r holding 10 r + i.</summary>
            public static Entity[] Make(World world, int count)
            {
                var rows = new Entity[count];
                for (int r = 0; r < count; r++) rows[r] = world.CreateEntity([*new K#(10 * r + #)|, *]);
                return rows;
            }

            public static int?[] Values(Entity entity) => [[*entity.TryGet(out K# c#) ? c#.Value : null|, *]];

            /// <summary>The components (bit i - 1 for component i) some row of which was written at or after a tick.</summary>
            public static int Written(World world, ulong since) =>
                [*(world.Any<K#>(QueryFilter.Create().Changed<K#>(since)) ? 1 << (# - 1) : 0)| + *];
        }
        """;

    private const string PerArity = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using EasyEcs;
        using NUnit.Framework;
        namespace Arity;

        public static class Structural@
        {
            const int All = (1 << @) - 1;

            static int?[] Given(int row) => Enumerable.Range(1, 9).Select(i => i <= @ ? 10 * row + i : (int?)null).ToArray();

            static void Holds(World world, int row, params Entity[] entities)
            {
                foreach (var entity in entities)
                {
                    Assert.That(Rows.Values(entity), Is.EqualTo(Given(row)));
                    Assert.That(entity.Has<[*K#|, *]>(), Is.True);
                    [*Assert.That(world.Index<K#, int>().TryFind(10 * row + #, out _), Is.True, "K# is indexed");|
                    *]
                }
            }

            public static void Run()
            {
                using var world = Rows.World();
                [*world.Index<K#, int>().Count(0);|
                *]
                world.Reserve<[*K#|, *]>(100);
                ulong since = Next(world);
                Holds(world, 1, world.CreateEntity([*new K#(10 + #)|, *]));
                Assert.That(Rows.Written(world, since), Is.EqualTo(All), "a create writes what it is given");

                // One that has the components (written in place), one without them, one with the last alone.
                var bare = world.CreateEntity(new Hits(1));
                var last = world.CreateEntity(new K@(5));
                foreach (var entity in new[] { world.CreateEntity([*new K#(0)|, *]), bare, last })
                {
                    since = Next(world);
                    Holds(world, 2, entity.Set([*new K#(20 + #)|, *]));
                    Assert.That(Rows.Written(world, since), Is.EqualTo(All));
                }

                var entities = new Entity[3];
                since = Next(world);
                world.CreateEntities(entities, [*new K#(30 + #)|, *]);
                Holds(world, 3, entities);
                Assert.That(Rows.Written(world, since), Is.EqualTo(All));
                int before = world.Count<[*K#|, *]>();
                world.CreateEntities(4, [*new K#(40 + #)|, *]);
                [*Assert.That(world.Index<K#, int>().Count(40 + #), Is.EqualTo(4), "K#");|
                *]
                Assert.That(world.Count<[*K#|, *]>(), Is.EqualTo(before + 4));

                // Remove takes the components of its arity and leaves the others.
                var whole = Rows.Make(world, 1)[0];
                whole.Remove<[*K#|, *]>();
                Assert.That(Rows.Values(whole), Is.EqualTo(Enumerable.Range(1, 9).Select(i => i <= @ ? (int?)null : i)));
                Assert.That(bare.Remove<[*K#|, *]>().Has<Hits>(), Is.True);
                Assert.That(Rows.Values(bare), Is.All.Null);
                [*Assert.That(world.Index<K#, int>().Count(#), Is.Zero, "K# left its index");|
                *]
            }

            public static void Prefabs()
            {
                using var world = Rows.World();
                var recipe = new Prefab().Set(new Hits(7)).Set([*new K#(#)|, *]);
                Holds(world, 0, world.Instantiate(recipe));

                ulong since = Next(world);
                var given = world.Instantiate(recipe, [*new K#(10 + #)|, *]);
                Holds(world, 1, given);
                Assert.That(given.Get<Hits>().Value, Is.EqualTo(7));
                Assert.That(Rows.Written(world, since), Is.EqualTo(All));

                recipe.Remove<[*K#|, *]>();
                var bare = world.Instantiate(recipe);
                Assert.That(Rows.Values(bare), Is.All.Null);
                var entities = new Entity[3];
                world.Instantiate(recipe, entities, [*new K#(20 + #)|, *]);
                Holds(world, 2, entities);
                world.Instantiate(recipe, 4, [*new K#(30 + #)|, *]);
                [*Assert.That(world.Index<K#, int>().Count(30 + #), Is.EqualTo(4), "K#");|
                *]
            }

            /// <summary>The tick of the writes from here on.</summary>
            static ulong Next(World world)
            {
                world.Update();
                return world.ChangeTick;
            }
        }

        public static class Queries@
        {
            public static void Run()
            {
                using var world = Rows.World();
                var rows = Rows.Make(world, 200);
                // Each component of the arity is missing from one row (in place), and one row has a tag (another table).
                [*rows[20 * #].Remove<K#>();|
                *]
                rows[3].Set(new Moved());
                world.Update();
                ulong since = world.ChangeTick;
                var expected = Enumerable.Range(0, 200).Where(r => r % 20 != 0 || r == 0 || r > 20 * @).ToArray();

                var seen = new List<int>();
                foreach (var row in world.Read<[*K#|, *]>())
                {
                    int r = row.Component1.Value / 10;
                    Assert.That(new[] { [*row.Component#.Value|, *] }, Is.EqualTo(Enumerable.Range(1, @).Select(i => 10 * r + i)));
                    Assert.That(row.Entity, Is.EqualTo(rows[r]));
                    seen.Add(r);
                }

                Assert.That(seen, Is.EquivalentTo(expected));
                Assert.That(Rows.Written(world, since), Is.Zero, "a Read writes nothing");

                seen.Clear();
                foreach (var row in world.Query<[*K#|, *]>(QueryFilter.Create().Without<Moved>()))
                {
                    int r = row.Component1.Value / 10;
                    Assert.That(new[] { [*row.Component#.Value|, *] }, Is.EqualTo(Enumerable.Range(1, @).Select(i => 10 * r + i)));
                    Assert.That(row.Entity, Is.EqualTo(rows[r]));
                    row.Component@.Value = -row.Component@.Value;
                    seen.Add(r);
                }

                Assert.That(seen, Is.EquivalentTo(expected.Where(r => r != 3)));
                Assert.That(Rows.Written(world, since), Is.EqualTo((1 << @) - 1), "a Query writes every component it hands out, no other");
                foreach (int r in seen) Assert.That(rows[r].Read<K@>().Value, Is.EqualTo(-(10 * r + @)));

                var tagged = QueryFilter.Create().With<Moved>();
                Assert.That((world.Count<[*K#|, *]>(), world.Count<[*K#|, *]>(tagged)), Is.EqualTo((expected.Length, 1)));
                var ids = new EntityId[200];
                Assert.That(world.CollectIds<[*K#|, *]>(ids), Is.EqualTo(expected.Length));
                Assert.That(ids.Take(expected.Length), Is.EquivalentTo(expected.Select(r => rows[r].Id)));
                Assert.That(world.DestroyAll<[*K#|, *]>(), Is.EqualTo(expected.Length));
                Assert.That((world.Any<[*K#|, *]>(), world.EntityCount), Is.EqualTo((false, @)), "the rows that lack one stay");
            }
        }

        // Every pass negates the last component, the only one its WriteMask names, of the rows whose components it was all
        // handed right. Plain jobs change structure on the way (a row moves to another table), the others promise not to.
        public static class Passes@
        {
            const int Last = 1 << (@ - 1);

            static void Visit([*int c#|, *], ref K@ last)
            {
                int row = c1 / 10;
                if ([*c# == 10 * row + #| && *]) last.Value = -last.Value;
            }

            struct Plain : IForEach<[*K#|, *]>
            {
                public static int WriteMask => Last;
                public void Execute([*ref K# c#|, *]) => Visit([*c#.Value|, *], ref c@);
            }

            struct Stable : IForEach<[*K#|, *]>, INoStructuralChanges
            {
                public static int WriteMask => Last;
                public void Execute([*ref K# c#|, *]) => Visit([*c#.Value|, *], ref c@);
            }

            struct Moving : IForEachEntity<[*K#|, *]>
            {
                public static int WriteMask => Last;

                public void Execute(Entity entity, [*ref K# c#|, *])
                {
                    if (c1.Value / 10 % 50 == 7) entity.Set(new Moved());
                    Visit([*c#.Value|, *], ref c@);
                }
            }

            struct StableEntity(Entity[] rows) : IForEachEntity<[*K#|, *]>, INoStructuralChanges
            {
                public static int WriteMask => Last;

                public void Execute(Entity entity, [*ref K# c#|, *])
                {
                    if (entity == rows[c1.Value / 10]) Visit([*c#.Value|, *], ref c@);
                }
            }

            struct Batch(Entity[] rows) : IForEachMasked<[*K#|, *]>, INoStructuralChanges
            {
                public static int WriteMask => Last;

                public void Execute(EntitySpan entities, [*Span<K#> c#|, *])
                {
                    for (int i = 0; i < entities.Length; i++)
                        if (entities[i] == rows[c1[i].Value / 10]) Visit([*c#[i].Value|, *], ref c@[i]);
                }

                public void Execute(EntitySpan entities, ulong passing, [*Span<K#> c#|, *])
                {
                    for (int i = 0; i < entities.Length; i++)
                        if ((passing >> i & 1) != 0 && entities[i] == rows[c1[i].Value / 10]) Visit([*c#[i].Value|, *], ref c@[i]);
                }
            }

            delegate void Pass(World world, Entity[] rows, in QueryFilter filter);

            public static void Run()
            {
                Check("ForEach", static (world, rows, in filter) => { var job = new Plain(); world.ForEach<[*K#|, *], Plain>(ref job, filter); });
                Check("ForEach, stable", static (world, rows, in filter) => { var job = new Stable(); world.ForEach<[*K#|, *], Stable>(ref job, filter); });
                Check("ForEachEntity", static (world, rows, in filter) => { var job = new Moving(); world.ForEachEntity<[*K#|, *], Moving>(ref job, filter); });
                Check("ForEachEntity, stable", static (world, rows, in filter) => { var job = new StableEntity(rows); world.ForEachEntity<[*K#|, *], StableEntity>(ref job, filter); });
                Check("ForEachBatch", static (world, rows, in filter) => { var job = new Batch(rows); world.ForEachBatch<[*K#|, *], Batch>(ref job, filter); });
                Check("ForEachMasked", static (world, rows, in filter) => { var job = new Batch(rows); world.ForEachMasked<[*K#|, *], Batch>(ref job, filter); });
                Check("ForEachCollected", static (world, rows, in filter) => { var job = new Moving(); world.ForEachCollected<[*K#|, *], Moving>(ref job, 1000, filter); });
            }

            public static void Parallel()
            {
                Check("ForEachParallel", static (world, rows, in filter) => { var job = new Stable(); world.ForEachParallel<[*K#|, *], Stable>(ref job, filter, 64); });
                Check("ForEachEntityParallel", static (world, rows, in filter) => { var job = new StableEntity(rows); world.ForEachEntityParallel<[*K#|, *], StableEntity>(ref job, filter, 64); });
                Check("ForEachBatchParallel", static (world, rows, in filter) => { var job = new Batch(rows); world.ForEachBatchParallel<[*K#|, *], Batch>(ref job, filter, 64); });
                Check("ForEachMaskedParallel", static (world, rows, in filter) => { var job = new Batch(rows); world.ForEachMaskedParallel<[*K#|, *], Batch>(ref job, filter, 64); });
            }

            public static void Handles()
            {
                Check("entity.Run", static (world, rows, in filter) => { var job = new Moving(); foreach (var row in rows) row.Run<[*K#|, *], Moving>(ref job, filter); });
                Check("entity.Run, stable", static (world, rows, in filter) => { var job = new StableEntity(rows); foreach (var row in rows) row.Run<[*K#|, *], StableEntity>(ref job, filter); });
                Check("list.ForEach", static (world, rows, in filter) => { var job = new Plain(); Listed(world, rows).ForEach<[*K#|, *], Plain>(ref job, filter); });
                Check("list.ForEachEntity", static (world, rows, in filter) => { var job = new Moving(); Listed(world, rows).ForEachEntity<[*K#|, *], Moving>(ref job, filter); });
                // Without a filter a block in one table takes its columns once.
                Check("list.ForEach, stable", static (world, rows, in _) => { var job = new Stable(); Listed(world, rows.Where(r => !r.Has<Hits>())).ForEach<[*K#|, *], Stable>(ref job); });
                Check("list.ForEachEntity, stable", static (world, rows, in _) => { var job = new StableEntity(rows); Listed(world, rows.Where(r => !r.Has<Hits>())).ForEachEntity<[*K#|, *], StableEntity>(ref job); });
                Check("world.Prefetch", static (world, rows, in filter) =>
                {
                    int at = 0;
                    foreach (var row in world.Prefetch<[*K#|, *]>(rows))
                    {
                        Assert.That(row, Is.EqualTo(rows[at++]));
                        if (row.Has<[*K#|, *]>() && !row.Has<Hits>()) Visit([*row.Read<K#>().Value|, *], ref row.Get<K@>());
                    }

                    Assert.That(at, Is.EqualTo(rows.Length));
                });
            }

            static EntityList Listed(World world, IEnumerable<Entity> rows)
            {
                var list = new EntityList(world);
                list.Assign(rows.ToArray());
                return list;
            }

            // Over whole tables, and over tables where each component of the arity is missing from one row (in place).
            static void Check(string name, Pass pass)
            {
                foreach (bool holes in new[] { false, true })
                {
                    using var world = Rows.World();
                    var rows = Rows.Make(world, 300);
                    for (int r = 250; r < 260; r++) rows[r].Set(new Hits(0)); // filtered out
                    if (holes)
                    {
                        [*rows[20 * #].Remove<K#>();|
                        *]
                    }

                    world.Update();
                    ulong since = world.ChangeTick;
                    pass(world, rows, QueryFilter.Create().Without<Hits>());
                    Assert.That(Rows.Written(world, since), Is.EqualTo(Last), $"{name}, holes {holes}: written");
                    for (int r = 0; r < rows.Length; r++)
                    {
                        int hole = holes && r % 20 == 0 && r / 20 <= @ ? r / 20 : 0;
                        bool visited = hole == 0 && r is < 250 or >= 260;
                        var expected = Enumerable.Range(1, 9).Select(i => i == hole ? (int?)null : i == @ && visited ? -(10 * r + i) : 10 * r + i);
                        Assert.That(Rows.Values(rows[r]), Is.EqualTo(expected), $"{name}, holes {holes}, row {r}");
                    }
                }
            }
        }
        """;

    // From two components on: one alone is With, Changed or Removed.
    private const string Sets = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using EasyEcs;
        using NUnit.Framework;
        namespace Arity;

        public static class Sets@
        {
            static IEnumerable<int> Found(World world, Entity[] rows, in QueryFilter filter)
            {
                var ids = new EntityId[32];
                int count = world.CollectIds<Hits>(ids, filter);
                return ids.Take(count).Select(id => Array.FindIndex(rows, r => r.Id == id));
            }

            public static void Run()
            {
                using var world = Rows.World();
                // Row i holds component i alone (row 0 none).
                var rows = new Entity[10];
                for (int r = 0; r < rows.Length; r++) rows[r] = world.CreateEntity(new Hits(0));
                Give(rows);
                var arity = Enumerable.Range(1, @);
                Assert.That(Found(world, rows, QueryFilter.Create().WithAny<[*K#|, *]>()), Is.EquivalentTo(arity));
                world.ForEach([WithAny<[*K#|, *]>] static (ref Hits hits) => hits.Value++);
                Assert.That(rows.Select(r => r.Get<Hits>().Value), Is.EqualTo(Enumerable.Range(0, 10).Select(r => r >= 1 && r <= @ ? 1 : 0)));

                world.Update();
                ulong since = world.ChangeTick;
                var changed = QueryFilter.Create().ChangedAny<[*K#|, *]>(since);
                Assert.That(Found(world, rows, changed), Is.Empty);
                Give(rows);
                Assert.That(Found(world, rows, changed), Is.EquivalentTo(arity));
                world.ForEach(since, [ChangedAny<[*K#|, *]>] static (ref Hits hits) => hits.Value += 10);

                var removed = QueryFilter.Create().RemovedAny<[*K#|, *]>(since);
                Assert.That(Found(world, rows, removed), Is.Empty);
                [!rows[#].Remove<K#>();|
                !]
                Assert.That(Found(world, rows, removed), Is.EquivalentTo(arity));
                world.ForEach(since, [RemovedAny<[*K#|, *]>] static (ref Hits hits) => hits.Value += 100);
                Assert.That(rows.Select(r => r.Get<Hits>().Value), Is.EqualTo(Enumerable.Range(0, 10).Select(r => r >= 1 && r <= @ ? 111 : 0)));
            }

            static void Give(Entity[] rows)
            {
                [!rows[#].Set(new K#(#));|
                !]
            }
        }
        """;

    private static readonly Lazy<Assembly> Program = new(Compile);

    private static string Expand(string template, int arity)
    {
        string Each(Match match, int count) =>
            string.Join(match.Groups[2].Value, Enumerable.Range(1, count).Select(i => match.Groups[1].Value.Replace("#", i.ToString())));
        string text = Regex.Replace(template, @"\[\*(.*?)\|([^|]*?)\*\]", m => Each(m, arity), RegexOptions.Singleline);
        text = Regex.Replace(text, @"\[!(.*?)\|([^|]*?)!\]", m => Each(m, Most), RegexOptions.Singleline);
        return text.Replace("@", arity.ToString());
    }

    private static Assembly Compile()
    {
        var sources = Enumerable.Range(1, Most).Select(n => Expand(PerArity, n))
            .Concat(Enumerable.Range(2, Most - 1).Select(n => Expand(Sets, n))).Prepend(Expand(Shared, Most));
        var compilation = CSharpCompilation.Create("Arity", sources.Select((s, i) => CSharpSyntaxTree.ParseText(s, GeneratorHost.Parse, $"Arity{i}.cs", System.Text.Encoding.UTF8)),
            [.. GeneratorHost.References, MetadataReference.CreateFromFile(typeof(Assert).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, allowUnsafe: true));
        CSharpGeneratorDriver.Create(GeneratorHost.Generators(), parseOptions: GeneratorHost.Parse).RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        using var image = new MemoryStream();
        var result = output.Emit(image);
        Assert.That(result.Success, Is.True, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return Assembly.Load(image.ToArray());
    }

    private static void Run(string concern, int arity, string method = "Run") =>
        Program.Value.GetType($"Arity.{concern}{arity}")!.GetMethod(method)!.CreateDelegate<Action>()();

    [Test]
    public void StructuralChangesGiveAndTakeTheComponentsOfTheirArity([Range(1, Most)] int arity) => Run("Structural", arity);

    [Test]
    public void PrefabsGiveAndTakeTheComponentsOfTheirArity([Range(1, Most)] int arity) => Run("Structural", arity, "Prefabs");

    [Test]
    public void QueriesHandOutTheComponentsOfTheirArity([Range(1, Most)] int arity) => Run("Queries", arity);

    [Test]
    public void PassesHandOutTheirComponentsAndStampTheWrittenOne([Range(1, Most)] int arity) => Run("Passes", arity);

    [Test]
    public void ParallelPassesHandOutTheirComponentsAndStampTheWrittenOne([Range(1, Most)] int arity) => Run("Passes", arity, "Parallel");

    [Test]
    public void WalksOverHandlesTakeTheirComponentsAndStampTheWrittenOne([Range(1, Most)] int arity)
    {
        var sizes = (CacheSizes.LastLevel, CacheSizes.L2);
        CacheSizes.LastLevel = CacheSizes.L2 = 0; // the walks prefetch, as in a world past the last-level cache
        try
        {
            Run("Passes", arity, "Handles");
        }
        finally
        {
            (CacheSizes.LastLevel, CacheSizes.L2) = sizes;
        }
    }

    [Test]
    public void SetFiltersTakeTheComponentsOfTheirArity([Range(2, Most)] int arity) => Run("Sets", arity);
}
