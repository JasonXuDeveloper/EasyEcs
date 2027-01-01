using System;
using System.Buffers;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using EasyEcs.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Game logic as a plugin: an assembly of components, a singleton and a system, compiled here with the generators and
/// loaded into a collectible context, then reloaded as a new version that keeps the data.
/// </summary>
public class UnloadTests
{
    // Version 1 adds the bonus once per update; version 2 twice. The plugin's components ride on entities of the host.
    private const string Plugin = """
        using EasyEcs;
        using EasyEcs.UnitTest;
        namespace Plugin;

        public record struct Score(int Value) : IComponent, ITracked;
        public record struct Badge(int Level) : IComponent, IIndexed<int> { public int Key => Level; }
        public record struct Team(int Id) : IComponent, IGroup { public int Group => Id; }
        public record struct Settings(int Bonus) : ISingletonComponent;

        [EcsSystem]
        public ref struct Scoring
        {
            [ForEach, With<Position>]
            static void Add(ref Score score, in Settings settings) => score.Value += settings.Bonus * VERSION;
        }

        public static class Entry
        {
            public static void Setup(World world, Entity[] players)
            {
                world.SetSettings(1);
                world.AddSystem<Scoring>();
                foreach (var player in players) player.SetScore(0).SetBadge(1).SetTeam(7);
                world.BadgeIndex.Count(1);   // an index the world keeps
                world.GroupBy<Team>();       // tables split by a plugin's group
            }

            public static void AddScoring(World world) => world.AddSystem<Scoring>();

            public static int ScoreOf(Entity player) => player.Score.Value;
        }
        """;

    // Pair methods over a host's component (its order type is the plugin's) and over a plugin's, with a managed
    // component on the sorted tables (the sorts keep spare columns of its type).
    private const string Crowds = """
        using EasyEcs;
        using EasyEcs.UnitTest;
        namespace Plugin;

        public record struct Near(int Count) : IComponent;
        public record struct Spot(float X, float Y) : IComponent;
        public record struct Label(string Name) : IComponent;
        public record struct Warmth(float T);

        // A tile method over the plugin's cells and plates: the world keeps the tile steps of its job.
        public record struct Plate(TileTests.TilePos Pos) : IComponent, ITile<TileTests.TilePos>
        {
            readonly TileTests.TilePos IIndexed<TileTests.TilePos>.Key => Pos;
            static int ITileShape.Width => 16;
            static int ITileShape.Depth => 16;
            static TileTests.TilePos ITile<TileTests.TilePos>.Beside(TileTests.TilePos p, TileFaces face) => face switch
            {
                TileFaces.North => p with { Z = p.Z - 1 },
                TileFaces.South => p with { Z = p.Z + 1 },
                TileFaces.West => p with { X = p.X - 1 },
                _ => p with { X = p.X + 1 },
            };
        }

        public record struct Sighting(EntityId Near);

        [EcsSystem]
        public ref struct Crowd
        {
            // The plugin's records: the world keeps the lists its chunks emit into.
            [ForEach(Parallel = true)]
            static void Sight(EntityId id, in Spot spot, Emit<Sighting> sightings) => sightings.Add(new Sighting(id));

            [ForEach]
            static void Spread(ref Tile<Warmth, Plate> warmth)
            {
                warmth.ExchangeHalo();
                foreach (var row in warmth.Rows(TileStencil.Layer))
                {
                    var cells = warmth.At(row);
                    var into = warmth.Write(row);
                    for (int x = 0; x < 16; x++) into[x] = new Warmth((cells[x - 1, 0, 0].T + cells[x + 1, 0, 0].T) * 0.5f);
                }
            }

            [ForEach]
            static void ByPosition(in Position p, ref Near near, [Neighbor] in Position q)
            {
                float dx = q.X - p.X, dy = q.Y - p.Y;
                if (dx * dx + dy * dy < 4f) near.Count += VERSION;
            }

            [ForEach]
            static void BySpot(in Spot p, ref Near near, [Neighbor] in Spot q)
            {
                float dx = q.X - p.X, dy = q.Y - p.Y;
                if (dx * dx + dy * dy < 4f) near.Count += VERSION;
            }
        }

        public static class Entry
        {
            public static Entity[] Setup(World world, Entity[] players)
            {
                world.AddSystem<Crowd>();
                foreach (var player in players) player.Set(new Near(0)).Set(new Label("player"));
                var spots = new Entity[20];
                for (int i = 0; i < spots.Length; i++) spots[i] = world.CreateEntity(new Spot(i, 0), new Near(0), new Label("spot"));
                for (int x = 0; x < 2; x++) world.CreateEntity(new Plate(new TileTests.TilePos(x, 0, 0))).GetOrAdd<DynamicBuffer<Warmth>>().SetCount(256);
                return spots;
            }

            public static int NearOf(Entity entity) => entity.Get<Near>().Count;
        }
        """;

    // A plugin that builds its entities from a prefab holding a buffer type of its own.
    private const string Prefabs = """
        using EasyEcs;
        namespace Plugin;

        public record struct Loot(int Item);
        public record struct Chest(int Value) : IComponent;

        public static class Entry
        {
            private static readonly Prefab Kept = Chest();

            public static Prefab Chest() => new Prefab().Set(new Chest(3)).SetBuffer(new Loot(1), new Loot(2));

            public static Prefab Join(Prefab member) => member.Set(new Chest(4));

            public static int Setup(World world)
            {
                var chest = Kept;
                var made = world.Instantiate(chest);
                made.Get<DynamicBuffer<Loot>>().Add(new Loot(4));
                return made.Read<DynamicBuffer<Loot>>().Count + world.Instantiate(chest).Read<DynamicBuffer<Loot>>().Count;
            }
        }
        """;

    private sealed class PluginContext() : AssemblyLoadContext(isCollectible: true); // the host's assemblies by fallback

    private static byte[] Compile(int version, string source = Plugin)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.") || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Append(typeof(World).Assembly.Location).Append(typeof(Position).Assembly.Location)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p));
        var parse = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var compilation = CSharpCompilation.Create("Plugin",
            [CSharpSyntaxTree.ParseText(source.Replace("VERSION", version.ToString()), parse)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        CSharpGeneratorDriver.Create([new SystemGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator(), new PartGenerator().AsSourceGenerator()],
            parseOptions: parse).RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        using var stream = new MemoryStream();
        var result = output.Emit(stream);
        Assert.That(result.Success, Is.True, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return stream.ToArray();
    }

    private static MethodInfo Entry(Assembly plugin, string name) => plugin.GetType("Plugin.Entry")!.GetMethod(name)!;

    [Test]
    public void AReloadKeepsTheDataAndTheOldVersionUnloads()
    {
        using var world = new World();
        var players = new Entity[3];
        for (int i = 0; i < players.Length; i++) players[i] = world.CreateEntity(new Position(i, 0));
        var bystander = world.CreateEntity(new Velocity(1, 1));

        var (unloaded, saved, bits) = RunAndUnload(world, players, Compile(1));
        for (int i = 0; i < 20 && unloaded.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(unloaded.IsAlive, Is.False, "nothing of EasyEcs roots the old version");
        Assert.That(world.Systems.Count, Is.Zero);
        Assert.That(players[0].Get<Position>(), Is.EqualTo(new Position(0, 0)), "the host's components stay");
        Assert.That(bystander.Has<Velocity>(), Is.True);
        Assert.That(world.DescribeTables().SelectMany(t => t.Columns).Any(c => c.Type.Assembly.GetName().Name == "Plugin"), Is.False);

        // Version 2 takes the bits version 1 gave back, and the saved values.
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(Compile(2)));
        RuntimeHelpers.RunModuleConstructor(plugin.ManifestModule.ModuleHandle); // registers its types for loading
        world.Load(saved);
        Assert.That(ComponentInfo.Count, Is.LessThanOrEqualTo(bits), "released bits are reused");
        Assert.That(Entry(plugin, "ScoreOf").Invoke(null, [players[0]]), Is.EqualTo(3), "three updates of version 1");

        Entry(plugin, "AddScoring").Invoke(null, [world]);
        world.Update();
        Assert.That(Entry(plugin, "ScoreOf").Invoke(null, [players[0]]), Is.EqualTo(5), "version 2 adds twice the bonus");
        Assert.That(bystander.Get<Velocity>(), Is.EqualTo(new Velocity(1, 1)));

        world.RemoveTypes(context);
        context.Unload();
    }

    // Not inlined: no reference to the plugin's types survives on the test's stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Context, byte[] Saved, int Bits) RunAndUnload(World world, Entity[] players, byte[] image)
    {
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(image));
        Entry(plugin, "Setup").Invoke(null, [world, players]);
        for (int i = 0; i < 3; i++) world.Update();
        Assert.That(Entry(plugin, "ScoreOf").Invoke(null, [players[0]]), Is.EqualTo(3));

        var output = new ArrayBufferWriter<byte>();
        world.Save(output);
        int bits = ComponentInfo.Count;

        world.RemoveTypes(plugin);
        context.Unload();
        return (new WeakReference(context), output.WrittenSpan.ToArray(), bits);
    }

    [Test]
    public void RemovingTypesKeepsTheRestWorking()
    {
        using var world = new World();
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(Compile(1)));
        var players = new[] { world.CreateEntity(new Position(0, 0), new Health(10)), world.CreateEntity(new Position(1, 0)) };
        Entry(plugin, "Setup").Invoke(null, [world, players]);
        world.Update();
        int position = world.Count<Position>();
        var snapshot = world.Capture();

        world.RemoveTypes(context);
        context.Unload();

        Assert.Throws<InvalidOperationException>(() => world.Restore(snapshot), "its tables were dropped");

        Assert.That(world.Count<Position>(), Is.EqualTo(position), "cached queries lost the dropped tables, not the rows");
        players[0].Set(new Velocity(1, 0));                     // transitions are rebuilt
        Assert.That(world.Count<Position, Velocity>(), Is.EqualTo(1));
        Assert.That(players[0].Get<Health>(), Is.EqualTo(new Health(10)));
        world.Update();                                          // no system left

        // The old snapshot captured again: its copies were of other tables (the dropped ones shifted the rest), so
        // none is reused for a table it does not belong to.
        world.Capture(snapshot);
        players[1].Set(new Health(3));
        world.Restore(snapshot);
        Assert.That((players[0].Get<Health>(), players[0].Has<Velocity>(), players[1].Has<Health>()),
            Is.EqualTo((new Health(10), true, false)));
    }

    [Test]
    public void OrdersAndPairStatesOfAPluginLetItUnload()
    {
        // The world kept a plugin's order requests (closures over its types), the order of host tables its pair method
        // over a host component asked for, its pair state's clusters of the dropped tables and the sorts' spare columns
        // of its managed component, the tile steps of its tile method and the lists of its emitting one: the context never unloaded (fix-core-lane1). A
        // type taking a reclaimed bit gets its own order, not the request of the type that had the bit.
        using var world = new World();
        var players = new Entity[3];
        for (int i = 0; i < players.Length; i++) players[i] = world.CreateEntity(new Position(i, 0));
        var host = world.CreateEntity(new Position(5, 5)); // a host table the plugin's order of Position reached

        var unloaded = RunCrowdsAndUnload(world, players);
        for (int i = 0; i < 20 && unloaded.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(unloaded.IsAlive, Is.False, "nothing of EasyEcs roots the old version");
        Assert.That(World.Source(host).Table.Order, Is.Null, "the plugin's order of a host table went with it");

        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(Compile(2, Crowds)));
        var spots = (Entity[])Entry(plugin, "Setup").Invoke(null, [world, players])!;
        for (int i = 0; i < 3; i++) world.Update();
        var order = World.Source(spots[0]).Table.Order;
        Assert.That(order?.GetType().GetGenericArguments()[0], Is.EqualTo(plugin.GetType("Plugin.Spot")), "its own order");
        Assert.That(Entry(plugin, "NearOf").Invoke(null, [spots[5]]), Is.EqualTo(3 * 2 * 3), "three neighbors within 2, twice a pass");
        world.RemoveTypes(context);
        context.Unload();
    }

    // Not inlined: no reference to the plugin's types survives on the test's stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RunCrowdsAndUnload(World world, Entity[] players)
    {
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(Compile(1, Crowds)));
        var spots = (Entity[])Entry(plugin, "Setup").Invoke(null, [world, players])!;
        for (int i = 0; i < 12; i++) world.Update(); // the sorts, pair passes, a re-sort
        Assert.That(Entry(plugin, "NearOf").Invoke(null, [spots[5]]), Is.EqualTo(12 * 3), "three neighbors within 2 per pass");
        Assert.That(World.Source(spots[0]).Table.Order, Is.Not.Null);

        world.RemoveTypes(context);
        context.Unload();
        return new WeakReference(context);
    }

    [Test]
    public void APluginWithAPrefabOfItsOwnBuffersUnloads()
    {
        using var world = new World();
        world.CreateEntity(new Position(0, 0));
        var unloaded = RunPrefabsAndUnload(world);
        for (int i = 0; i < 20 && unloaded.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(unloaded.IsAlive, Is.False, "nothing of EasyEcs roots the old version");
    }

    // Not inlined: no reference to the plugin's types survives on the test's stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RunPrefabsAndUnload(World world)
    {
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(Compile(1, Prefabs)));
        Assert.That(Entry(plugin, "Setup").Invoke(null, [world]), Is.EqualTo(5), "the copy written has three, the shared list two");
        world.RemoveTypes(context);
        context.Unload();
        return new WeakReference(context);
    }

    [Test]
    public void APrefabTheHostKeepsOfAnUnloadedPluginThrows()
    {
        using var world = new World();
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(Compile(1, Prefabs)));
        var kept = (Prefab)Entry(plugin, "Chest").Invoke(null, [])!;
        Assert.That(world.Instantiate(kept).IsAlive, Is.True);
        var group = new Prefab().Set(new Position(1, 1)); // a host's entity first, then the plugin's
        ((Prefab)Entry(plugin, "Join").Invoke(null, [group.AddMember()])!).Set(new Position(2, 2));
        world.Instantiate(group);
        world.RemoveTypes(context);
        context.Unload();

        void Refused(Action use) => Assert.That(Assert.Throws<InvalidOperationException>(() => use())!.Message, Does.Contain("has unloaded"));
        void All()
        {
            Refused(() => world.Instantiate(kept));
            Refused(() => world.Instantiate(kept, new Position(1, 1)));
            Refused(() => world.Instantiate(kept, new Entity[3]));
            Refused(() => world.Reserve(kept, 3));
            Refused(() => world.ReserveBuffers(kept, 3));
            int before = world.EntityCount;
            Refused(() => world.Instantiate(group));
            Refused(() => world.Instantiate(group, 3));
            Refused(() => world.Reserve(group, 3));
            Assert.That(world.EntityCount, Is.EqualTo(before), "a group is made whole or not at all");
            Refused(() => _ = new Prefab(kept));
            Refused(() => kept.Set(new Velocity(1, 1)));
            Assert.That(kept.Has<Velocity>(), Is.False);
        }

        All();
        var next = new PluginContext(); // its types must not take the bits the kept prefab still has columns of
        var again = next.LoadFromStream(new MemoryStream(Compile(2, Prefabs)));
        Assert.That(Entry(again, "Setup").Invoke(null, [world]), Is.EqualTo(5));
        All();
        world.RemoveTypes(next);
        next.Unload();
    }

    // A link of the plugin's with a rule for destroyed targets, and passes long enough to run on several threads.
    private const string Links = """
        using EasyEcs;
        using EasyEcs.UnitTest;
        namespace Plugin;

        [WhenTargetDestroyed(TargetPolicy.Destroy)]
        public partial record struct Summoned([LookupKey] EntityId By) : IComponent;
        public record struct Mana(int Value) : IComponent;

        [EcsSystem]
        public ref struct Regenerate
        {
            [ForEach(Parallel = true, ChunkSize = 64, SimdMode = SimdMode.Off)]
            static void Run(ref Mana mana) => mana.Value += VERSION;
        }

        public static class Entry
        {
            public static void Setup(World world, Entity owner)
            {
                for (int i = 0; i < 20_000; i++) world.CreateEntity(new Mana(0));
                world.CreateEntity(new Summoned(owner.Id));
                world.AddSystem<Regenerate>();
            }

            public static int Least(World world)
            {
                int least = int.MaxValue;
                foreach (var row in world.Read<Mana>()) least = System.Math.Min(least, row.Component1.Value);
                return least;
            }
        }
        """;

    [Test]
    public void APluginWithTargetRulesAndParallelPassesUnloads()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        world.Index<Follows, EntityId>().WhenTargetDestroyed(TargetPolicy.Remove); // the host's own rule stays
        var owner = world.CreateEntity(new Position(0, 0));
        var unloaded = RunLinksAndUnload(world, owner, Compile(1, Links));
        for (int i = 0; i < 20 && unloaded.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(unloaded.IsAlive, Is.False, "nothing of EasyEcs roots the old version");
        var fan = world.CreateEntity(new Follows(owner.Id));
        owner.Destroy();
        Assert.That((fan.IsAlive, fan.Has<Follows>()), Is.EqualTo((true, false)));
    }

    // Not inlined: no reference to the plugin's types survives on the test's stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RunLinksAndUnload(World world, Entity owner, byte[] image)
    {
        var context = new PluginContext();
        var plugin = context.LoadFromStream(new MemoryStream(image));
        Entry(plugin, "Setup").Invoke(null, [world, owner]);
        for (int i = 0; i < 3; i++) world.Update();
        Assert.That(Entry(plugin, "Least").Invoke(null, [world]), Is.EqualTo(3));
        var other = world.CreateEntity();
        other.Destroy(); // prepares the rules
        world.RemoveTypes(context);
        context.Unload();
        return new WeakReference(context);
    }
}
