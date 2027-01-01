using System;
using System.IO;
using System.Runtime.CompilerServices;
using Nino.Core;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

[NinoType]
public partial struct Title : IComponent   // managed: written by its Nino formatter
{
    public string Text;
}

public struct Padded : IComponent { public byte Flag; public long Value; } // 7 bytes of padding after Flag

public struct Grip { private EntityId _holder; public Grip(EntityId holder) => _holder = holder; public EntityId Holder => _holder; }
public struct Held : IComponent { public Grip Grip; }                 // an id two levels down, in a private field

// One component in three builds: Stats as it was, renamed to Vitals with a field appended (both [NinoType]s, written by
// their formatter), and a raw one that took over the name. A test registers one of them at a time, as a deploy would.
[NinoType(format: NinoFormat.VersionTolerant)]
public partial struct Stats : IComponent { public int Hp; }

[NinoType(format: NinoFormat.VersionTolerant), NinoFormerName("EasyEcs.UnitTest.Stats")]
public partial struct Vitals : IComponent { public int Hp; public int Mana; }

[NinoFormerName("EasyEcs.UnitTest.Stats")]
public struct RawStats : IComponent { public int Hp; }

// One raw and one managed component as three builds wrote them: a field more, a field of another type.
public struct SpotXY : IComponent { public int X, Y; }
[NinoFormerName("EasyEcs.UnitTest.SpotXY")]
public struct SpotXYZ : IComponent { public int X, Y, Z; }
[NinoFormerName("EasyEcs.UnitTest.SpotXY")]
public struct SpotFloats : IComponent { public float X, Y; }
[NinoType]
public partial struct Dispatch : IComponent { public string Text; public int Stamp; }
[NinoType, NinoFormerName("EasyEcs.UnitTest.Dispatch")]
public partial struct ShortDispatch : IComponent { public string Text; }

/// <summary>A component a later build no longer has.</summary>
public struct Discarded : IComponent { public int X; }

// A restart's types: configuration the new version brings, a world-local cache Nino cannot write, persisted balances.
[NinoType]
public partial struct Config : ISingletonComponent { public int Rate; }
public record struct Cache(object Handle) : ISingletonComponent;     // no formatter: a save that writes it throws
public record struct Balance(int Gold) : IComponent, ITracked;
public record struct Session(object Socket) : IComponent;             // runtime only, no formatter

// Runtime state declared once on the type: no save writes it, so neither needs a formatter.
[NotSaved]
public record struct Socket(object Handle) : IComponent;
[NotSaved]
public record struct Connections(object Pool) : ISingletonComponent;

public class SerializationTests
{
    [Test]
    public void NotSavedTypesAreLeftOutOfEverySaveAndALoadKeepsTheWorldsOwn()
    {
        byte[] bytes, some;
        var pool = new object();
        using (var world = new World())
        {
            world.AddSingleton<Connections>() = new Connections(new object());
            world.AddSingleton<Config>() = new Config { Rate = 4 };
            var a = world.CreateEntity(new Balance(3), new Socket(new object()));
            world.CreateEntity(new Socket(new object()));
            a.Disable<Socket>();                                                // a Disabled<Socket> goes with Socket
            bytes = Save(world);                                                // no formatter needed: never written
            var output = new NinoArrayBufferWriter();
            world.SaveEntitiesWith(output, [a.Id], ComponentSet.Create().With<Balance>().With<Socket>()); // named, still left out
            some = output.WrittenSpan.ToArray();
            var without = new NinoArrayBufferWriter();
            world.SaveWithout(without, ComponentSet.Create().WithSingleton<Config>());
            Assert.That(without.WrittenCount, Is.GreaterThan(0));
        }

        using var loaded = new World();
        loaded.AddSingleton<Connections>() = new Connections(pool);
        loaded.Load(bytes);
        Assert.That((loaded.EntityCount, loaded.Count<Balance>(), loaded.Count<Socket>(), loaded.GetSingleton<Config>().Rate), Is.EqualTo((2, 1, 0, 4)));
        Assert.That(loaded.GetSingleton<Connections>().Pool, Is.SameAs(pool));    // the world's own, kept
        using var bare = new World();
        bare.Load(bytes);
        Assert.That(bare.HasSingleton<Connections>(), Is.False);

        using var moved = new World();
        Assert.That(moved.LoadEntities(some), Is.EqualTo(1));
        Assert.That((moved.Count<Balance>(), moved.Count<Socket>()), Is.EqualTo((1, 0)));
    }

    [Test]
    public void SnapshotsCopyNotSavedTypesAsAnyOther()
    {
        using var world = new World();
        var handle = new object();
        world.AddSingleton<Connections>() = new Connections(handle);
        var e = world.CreateEntity(new Socket(handle));
        var snapshot = world.Capture();
        e.Destroy();
        world.SetConnections(null);
        world.Restore(snapshot);
        Assert.That((world.Count<Socket>(), world.GetSingleton<Connections>().Pool), Is.EqualTo((1, handle)));
    }

    private static byte[] Save(World world)
    {
        var output = new NinoArrayBufferWriter();
        world.Save(output);
        return output.WrittenSpan.ToArray();
    }

    [Test]
    public void ALoadedWorldHasTheSavedEntitiesComponentsAndSingletons()
    {
        byte[] bytes;
        EntityId hero, crate, gone;
        using (var world = new World())
        {
            hero = world.CreateEntity(new Position(1, 2), new Armor(5), new Title { Text = "hero" });
            gone = world.CreateEntity(new Health(1));
            crate = world.CreateEntity(new Position(3, 4), new Health(9));
            var entity = world.GetEntity(crate);
            entity.Disable<Health>();                                    // kept value, absent
            entity.Set(new DynamicBuffer<DynamicBufferTests.Loot>());
            entity.Get<DynamicBuffer<DynamicBufferTests.Loot>>().Add(new DynamicBufferTests.Loot(7, 2));
            world.GetEntity(gone).Destroy();                             // a free id, version bumped
            world.AddSingleton<Score>() = new Score(3, 4);
            bytes = Save(world);
        }

        using var loaded = new World();
        loaded.CreateEntity(new Velocity(1, 1));                         // replaced by the load
        loaded.Load(bytes);

        Assert.That(loaded.EntityCount, Is.EqualTo(2));
        var h = loaded.GetEntity(hero);                                   // same id and version
        Assert.That(h.Read<Position>(), Is.EqualTo(new Position(1, 2)));
        Assert.That(h.Read<Armor>(), Is.EqualTo(new Armor(5)));
        Assert.That(h.Get<Title>().Text, Is.EqualTo("hero"));
        var c = loaded.GetEntity(crate);
        Assert.That(c.Has<Health>(), Is.False);
        Assert.That(c.IsDisabled<Health>(), Is.True);
        Assert.That(c.Enable<Health>() && c.Read<Health>().Value == 9, Is.True);
        Assert.That(c.Read<DynamicBuffer<DynamicBufferTests.Loot>>()[0], Is.EqualTo(new DynamicBufferTests.Loot(7, 2)));
        Assert.That(loaded.IsAlive(gone), Is.False);
        Assert.That(loaded.GetSingleton<Score>(), Is.EqualTo(new Score(3, 4)));
        Assert.That(loaded.Count<Velocity>(), Is.Zero);
        Assert.That(loaded.CreateEntity().Index, Is.EqualTo(gone.Index)); // the free list is the saved one
    }

    [Test]
    public void IndexesHierarchiesAndGroupsFollowTheLoadedValues()
    {
        byte[] bytes;
        EntityId parent;
        using (var world = new World())
        {
            parent = world.CreateEntity(new Health(1));
            world.CreateEntity(new ChildOf(parent), new Zone(2), new Health(5));
            world.CreateEntity(new ChildOf(parent), new Zone(3), new Health(7));
            bytes = Save(world);
        }

        using var loaded = new World();
        loaded.GroupBy<Zone>();
        loaded.Load(bytes);

        int sum = 0;
        foreach (var item in loaded.Query<Health>(QueryFilter.Create().InGroup<Zone>(3))) sum += item.Component1.Value;
        Assert.That(sum, Is.EqualTo(7));
        Assert.That(loaded.Index<ChildOf, EntityId>().Count(parent), Is.EqualTo(2));
        loaded.GetEntity(parent).Destroy();                              // the cascade works on loaded entities
        Assert.That(loaded.EntityCount, Is.Zero);
    }

    [Test]
    public void SavingAgainAllocatesNothing()
    {
        using var world = new World();
        for (int i = 0; i < 1000; i++) world.CreateEntity(new Position(i, i), new Health(i));
        var output = new NinoArrayBufferWriter();
        world.Save(output);
        output.ResetWrittenCount();
        world.Save(output);

        output.ResetWrittenCount();
        long before = Allocations.Baseline();
        world.Save(output);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    [Test]
    public void ALoadCanLeaveTheChangeTicksAlone()
    {
        byte[] saved;
        using (var world = new World())
        {
            for (int i = 0; i < 200; i++) world.CreateEntity(new Armor(i), new Seen());
            for (int i = 0; i < 100; i++) world.CreateEntity(new Seen()).Set(new Armor(1)).Remove<Armor>(); // removed before the save
            saved = Save(world);
        }

        using var restarted = new World();                                    // the next process: written ticks before the load
        restarted.AddSystem<ChangedTests.ArmorWatch>();
        for (int i = 0; i < 300; i++) restarted.CreateEntity(new Armor(i), new Seen());
        restarted.Update();
        restarted.Update();
        restarted.Load(saved, markWritten: false);
        restarted.AddSystem<RemovedTests.ArmorLoss>();                         // added after the load: its first run
        restarted.Update();
        Assert.That(SeenCount(restarted), Is.Zero);                            // nothing counts as written or removed
        Assert.That(restarted.Count<Armor>(QueryFilter.Create().Changed<Armor>(1)), Is.Zero);

        Entity written = default;
        foreach (var item in restarted.Query<Seen>())
            if (item.Entity.TryGet(out Armor armor) && armor.Value == 7) written = item.Entity;
        written.Set(new Armor(8));
        restarted.Update();
        Assert.That(SeenCount(restarted), Is.EqualTo(1));                      // a write after the load is seen

        restarted.Load(saved);                                                 // the default: every loaded row is written
        restarted.Update();
        Assert.That(SeenCount(restarted), Is.EqualTo(300));                    // 200 changed, 100 removed

        static int SeenCount(World world)
        {
            int sum = 0;
            foreach (var item in world.Query<Seen>()) sum += item.Component1.Count;
            return sum;
        }
    }

    [Test]
    public void LoadingAgainReusesItsRowsAndDropsWhatTheBytesLack()
    {
        byte[] full, empty;
        using (var world = new World())
        {
            for (int i = 0; i < 1000; i++) world.CreateEntity(new Position(i, i), new Health(i));
            for (int i = 0; i < 100; i++)                                // lists too: a load refills the last load's
            {
                var bag = world.CreateEntity(new DynamicBuffer<DynamicBufferTests.Loot>());
                for (int k = 0; k <= i % 5; k++) bag.Get<DynamicBuffer<DynamicBufferTests.Loot>>().Add(new DynamicBufferTests.Loot(i, k));
            }

            world.AddSingleton<Score>() = new Score(1, 2);
            full = Save(world);
        }

        using (var world = new World()) empty = Save(world);

        using var loaded = new World();
        loaded.Load(full);
        loaded.Load(empty);                                               // nothing of the first load stays
        Assert.That((loaded.EntityCount, loaded.HasSingleton<Score>()), Is.EqualTo((0, false)));
        loaded.Load(full);
        loaded.Load(full);                                                // warm: first calls compile and cache

        long before = Allocations.Baseline();
        loaded.Load(full);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);  // types are looked up by id
        int sum = 0;
        foreach (var item in loaded.Query<Health>()) sum += item.Component1.Value;
        int loot = 0;
        foreach (var item in loaded.Read<DynamicBuffer<DynamicBufferTests.Loot>>()) loot += item.Component1.Count;
        Assert.That((loaded.EntityCount, sum, loot, loaded.GetSingleton<Score>()), Is.EqualTo((1100, 999 * 1000 / 2, 300, new Score(1, 2))));
    }

    [Test]
    public void AMovedGroupGetsNewIdsAndItsReferencesFollow()
    {
        byte[] bytes;
        EntityId player, sword;
        var output = new NinoArrayBufferWriter();
        using (var world = new World())
        {
            var guild = world.CreateEntity(new Health(100));              // stays behind
            player = world.CreateEntity(new Health(10), new Follows(guild));
            sword = world.CreateEntity(new ChildOf(player), new Follows(player), new Held { Grip = new Grip(player) });
            world.GetEntity(player).Link(new MemberOf(sword));
            world.GetEntity(player).Link(new MemberOf(guild));
            world.SaveEntities(output, [sword, player, EntityId.Null]);   // order kept, an empty id skipped
            bytes = output.WrittenSpan.ToArray();
        }

        using var arrival = new World();
        for (int i = 0; i < 5; i++) arrival.CreateEntity(new Position(i, i)); // ids taken here: the group gets others
        var moved = new Entity[2];
        Assert.That(arrival.LoadEntities(bytes, moved), Is.EqualTo(2));
        var (s, p) = (moved[0], moved[1]);
        Assert.That((s.Id, p.Id), Is.Not.EqualTo((sword, player)));
        Assert.That(s.Read<ChildOf>().Parent, Is.EqualTo(p.Id));         // inside the group: the new entity
        Assert.That(s.Read<Follows>().Target, Is.EqualTo(p.Id));
        Assert.That(s.Get<Held>().Grip.Holder, Is.EqualTo(p.Id));
        Assert.That(p.Read<Follows>().Target, Is.EqualTo(EntityId.Null)); // the guild did not come
        ref readonly var parties = ref p.Read<DynamicBuffer<MemberOf>>();                // buffer elements too
        Assert.That((parties[0], parties[1]), Is.EqualTo((new MemberOf(s), new MemberOf(EntityId.Null))));
        Assert.That(arrival.Index<Follows, EntityId>().Count(p), Is.EqualTo(1)); // indexes learn the new values
        Assert.That(arrival.Index<ChildOf, EntityId>().Count(p), Is.EqualTo(1));
        p.Destroy();                                                      // the cascade reaches the moved child
        Assert.That((s.IsAlive, arrival.EntityCount), Is.EqualTo((false, 5)));
    }

    [Test]
    public void AMovedGroupLandsInItsZonesAndItsIndexes()
    {
        var output = new NinoArrayBufferWriter();
        var group = new EntityId[300];
        using (var world = new World())
        {
            for (int i = 0; i < group.Length; i++) group[i] = world.CreateEntity(new Zone(i % 3), new Health(i));
            for (int i = 0; i < group.Length; i++) world.GetEntity(group[i]).Set(new Follows(group[i % 7]));
            world.SaveEntities(output, group);
        }

        using var arrival = new World();
        arrival.GroupBy<Zone>();
        arrival.Index<Follows, EntityId>();
        var moved = new Entity[group.Length];
        Assert.That(arrival.LoadEntities(output.WrittenSpan, moved), Is.EqualTo(group.Length));
        for (int zone = 0; zone < 3; zone++)
            Assert.That(arrival.Count<Health>(QueryFilter.Create().InGroup<Zone>(zone)), Is.EqualTo(100)); // every row moved, none skipped
        for (int i = 0; i < moved.Length; i++)
            Assert.That((moved[i].Read<Zone>().Id, moved[i].Read<Health>().Value), Is.EqualTo((i % 3, i)));
        Assert.That(arrival.Index<Follows, EntityId>().Count(moved[0].Id), Is.EqualTo(43)); // i = 0, 7, ..., 294
        Assert.That(moved[294].Read<Follows>().Target, Is.EqualTo(moved[0].Id));
    }

    [Test]
    public void AChildWhoseParentStayedIsARootAfterTheMove()
    {
        var output = new NinoArrayBufferWriter();
        using var world = new World();
        var parent = world.CreateEntity(new Health(1));
        var child = world.CreateEntity(new ChildOf(parent), new Health(2));
        world.SaveEntities(output, [child]);
        var moved = new Entity[1];
        world.LoadEntities(output.WrittenSpan, moved);                    // a copy into the same world
        Assert.That((moved[0].Has<ChildOf>(), moved[0].Read<Health>().Value, world.EntityCount), Is.EqualTo((false, 2, 3)));
    }

    [Test]
    public void EqualWorldsSaveEqualBytesWhateverTheirPadding()
    {
        byte[] Saved(byte garbage)
        {
            using var world = new World();
            var e = world.CreateEntity(new Padded { Flag = 1, Value = 2 });
            ref var value = ref e.Get<Padded>();
            Unsafe.Add(ref Unsafe.As<Padded, byte>(ref value), 1) = garbage;   // a padding byte after Flag
            return Save(world);
        }

        Assert.That(Saved(0xAB), Is.EqualTo(Saved(0)));                       // padding is not saved as it lies in memory
    }

    [Test]
    public void ADamagedSaveIsRefusedAndTheWorldStaysAsItWas()
    {
        byte[] bytes;
        using (var world = new World())
        {
            world.CreateEntity(new Position(1, 2), new Title { Text = "kept" });
            world.CreateEntity(new Health(3)).Set(new DynamicBuffer<DynamicBufferTests.Loot>());
            world.AddSingleton<Score>() = new Score(1, 1);
            bytes = Save(world);
        }

        using var loaded = new World();
        var mine = loaded.CreateEntity(new Velocity(5, 5));
        for (int length = 0; length < bytes.Length; length++)          // cut anywhere
            Assert.Throws<InvalidDataException>(() => loaded.Load(bytes.AsSpan(0, length)), $"cut at {length}");
        Assert.That((loaded.EntityCount, mine.Read<Velocity>()), Is.EqualTo((1, new Velocity(5, 5))));

        var count = bytes.AsSpan().ToArray();
        BitConverter.TryWriteBytes(count.AsSpan(8), int.MaxValue);       // a type count no save could hold
        Assert.Throws<InvalidDataException>(() => loaded.Load(count));
        loaded.Load(bytes);
        Assert.That(loaded.EntityCount, Is.EqualTo(2));
    }

    [Test]
    public void ASetSavesItsComponentsOnly()
    {
        var output = new NinoArrayBufferWriter();
        Entity[] moved = new Entity[2];
        using (var world = new World())
        {
            var actor = world.CreateEntity(new Position(1, 2), new Health(3), new Name("runtime"));   // Name has no formatter
            actor.Set(new Frozen()).Set(new DynamicBuffer<DynamicBufferTests.Loot>());
            actor.Disable<Health>();                                       // kept value, absent
            var bare = world.CreateEntity(new Name("runtime only"));
            Assert.Catch(() => world.SaveEntities(output, [actor.Id]));   // every column: Name cannot be written

            output.ResetWrittenCount();
            var stored = ComponentSet.Create().With<Position>().With(typeof(Health)).With<Frozen>();
            world.SaveEntitiesWith(output, [actor.Id, bare.Id], in stored);
        }

        using var arrival = new World();
        Assert.That(arrival.LoadEntities(output.WrittenSpan, moved), Is.EqualTo(2));
        var (a, b) = (moved[0], moved[1]);
        Assert.That((a.Read<Position>(), a.Has<Frozen>(), a.Has<Name>(), a.Has<DynamicBuffer<DynamicBufferTests.Loot>>()),
            Is.EqualTo((new Position(1, 2), true, false, false)));
        Assert.That((a.IsDisabled<Health>(), a.Enable<Health>(), a.Read<Health>()), Is.EqualTo((true, true, new Health(3))));
        Assert.That((b.IsAlive, b.Has<Name>()), Is.EqualTo((true, false)));      // in the group, with none of the set
    }

    [Test]
    public void ASetIsBuiltFromTypesOrTypeArguments()
    {
        var set = ComponentSet.Create().With(typeof(Position)).With<Armor>();
        Assert.That((set.Contains<Position>(), set.Contains<Armor>(), set.Contains<Health>()), Is.EqualTo((true, true, false)));
        Assert.That(ComponentSet.Create().Contains<Position>(), Is.False);
        Assert.Throws<ArgumentException>(() => ComponentSet.Create().With(typeof(string)));   // not a component type
    }

    [Test]
    public void SavingOneEntityOfALargeWorldAgainAllocatesNothing()
    {
        using var world = new World();
        world.CreateEntities(new Entity[10_000], new Position(), new Health(1));
        var actor = world.CreateEntity(new Position(1, 1), new Health(1), new Armor(1));
        var stored = ComponentSet.Create().With<Position>().With<Health>().With<Armor>();
        var output = new NinoArrayBufferWriter();
        for (int i = 0; i < 3; i++)
        {
            output.ResetWrittenCount();
            world.SaveEntitiesWith(output, [actor.Id], in stored);
        }

        output.ResetWrittenCount();
        long before = Allocations.Baseline();
        world.SaveEntitiesWith(output, [actor.Id], in stored);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    [Test]
    public void ASaveFromBeforeTheRetiredRenameLoadsItsRetiredEntities()
    {
        // Saved by 4.6, when the tag was EasyEcs.Destroyed: Position(1, 2) on entity 0, and entity 1 destroyed while it
        // held Lease(3), so retired (Lease and the tag left).
        var bytes = Convert.FromBase64String(
            "RUVDUwIAAAADAAAAr1cydgAIAAAAILSKXbtg0DsAAQAAAAAAAACw3w35AAQAAABf7quSAgAAAAEAAAABAAAAAAAAAAIAAAABAAAAAAAAAAEAAAAB" +
            "AAAAAAAAAAkAAAAAAACAPwAAAEADAAAAAQAAAAAAAAACAAAAAQAAAAEAAAABAAAAAgAAAAAAEQAAAAH+/////////wAAQEAAAIBABQAAAAADAAAA" +
            "AAAAAAAAAAA=");
        using var world = new World();
        world.Load(bytes);
        var retired = world.GetEntity(new EntityId(1, 1));
        Assert.That((retired.IsAlive, retired.IsRetired, retired.Read<Lease>().Slot, retired.Has<Position>()), Is.EqualTo((true, true, 3, false)));
        Assert.That(world.GetEntity(new EntityId(0, 1)).Read<Position>(), Is.EqualTo(new Position(1, 2)));
        retired.Remove<Lease>();                                                // released: the entity is freed
        Assert.That((retired.IsAlive, world.EntityCount), Is.EqualTo((false, 1)));
    }

    [Test]
    public void ARenamedTypeWithAnAppendedFieldLoadsItsOldRows()
    {
        byte[] bytes;
        try
        {
            TypeRegistry.Forget(type => type == typeof(Vitals) || type == typeof(RawStats)); // the build that has Stats
            using (var world = new World())
            {
                world.CreateEntity(new Stats { Hp = 7 }, new Position(1, 1));
                bytes = Save(world);
            }

            TypeRegistry.Forget(type => type == typeof(Stats));                                // the build that renamed it
            TypeRegistry.Component<Vitals>();
            using var loaded = new World();
            loaded.Load(bytes);
            foreach (var item in loaded.Query<Vitals, Position>())
                Assert.That((item.Component1.Hp, item.Component1.Mana, item.Component2), Is.EqualTo((7, 0, new Position(1, 1))));
            Assert.That(loaded.Count<Vitals>(), Is.EqualTo(1));

            TypeRegistry.Forget(type => type == typeof(Vitals));                               // a raw type of that name
            TypeRegistry.Component<RawStats>();
            var refused = Assert.Throws<InvalidDataException>(() => loaded.Load(bytes));
            Assert.That(refused!.Message, Does.Contain("Nino formatter"));
        }
        finally
        {
            TypeRegistry.Component<Stats>();
            TypeRegistry.Component<Vitals>();
            TypeRegistry.Component<RawStats>();
        }
    }

    [Test]
    public void TypesSharingAnIdAreRefused()
    {
        byte[] bytes;
        using (var world = new World())
        {
            world.CreateEntity(new Stats { Hp = 1 });
            bytes = Save(world);
        }

        using var loaded = new World();
        var refused = Assert.Throws<InvalidDataException>(() => loaded.Load(bytes)); // Stats, Vitals and RawStats share it
        Assert.That(refused!.Message, Does.Contain("NinoFormerName"));
    }

    [Test]
    public void BytesThatAreNotASaveAreRefused()
    {
        using var world = new World();
        Assert.Throws<InvalidDataException>(() => world.Load(new byte[16]));
    }

    private static readonly ComponentSet Runtime = ComponentSet.Create().WithSingleton<Config>().WithSingleton<Cache>().With<Session>();
    private static readonly ComponentSet NewConfig = ComponentSet.Create().WithSingleton<Config>();

    private static byte[] OldProcess()
    {
        using var world = new World();
        world.AddSingleton<Config>() = new Config { Rate = 1 };
        world.AddSingleton<Cache>() = new Cache(new object());
        world.AddSingleton<Score>() = new Score(1, 2);
        for (int i = 0; i < 10; i++) world.CreateEntity(new Balance(i), new Session(new object()));
        world.CreateEntity(new Session(new object()));                     // only runtime state: written empty
        Assert.Catch(() => world.Save(new NinoArrayBufferWriter()));         // the cache and the sessions cannot be written
        var output = new NinoArrayBufferWriter();
        world.SaveWithout(output, in Runtime);                                     // never touched: no formatter needed
        return output.WrittenSpan.ToArray();
    }

    [Test]
    public void ARestartLeavesTheRuntimeTypesOutAndKeepsTheNewConfiguration()
    {
        var bytes = OldProcess();
        using var resumed = new World();                                    // the new process
        resumed.AddSingleton<Config>() = new Config { Rate = 2 };
        var config = resumed.SingletonRef<Config>();
        resumed.LoadKeeping(bytes, in NewConfig);

        Assert.That((resumed.GetSingleton<Config>().Rate, config.Value.Rate), Is.EqualTo((2, 2)));   // the same box
        config.Value.Rate = 3;
        Assert.That(resumed.GetSingleton<Config>().Rate, Is.EqualTo(3));
        Assert.That((resumed.HasSingleton<Cache>(), resumed.GetSingleton<Score>()), Is.EqualTo((false, new Score(1, 2))));
        Assert.That((resumed.EntityCount, resumed.Count<Balance>(), resumed.Count<Session>()), Is.EqualTo((11, 10, 0)));
        int gold = 0;
        foreach (var item in resumed.Read<Balance>()) gold += item.Component1.Gold;
        Assert.That(gold, Is.EqualTo(45));

        resumed.Load(bytes);                                                // without keep: the save lacks Config
        Assert.That(resumed.HasSingleton<Config>(), Is.False);
    }

    [Test]
    public void AKeptSingletonIsLeftAsTheWorldHasIt()
    {
        byte[] withConfig, without;
        using (var world = new World())
        {
            world.AddSingleton<Config>() = new Config { Rate = 1 };
            world.CreateEntity(new Balance(5));
            withConfig = Save(world);
            world.RemoveSingleton<Config>();
            without = Save(world);
        }

        using var loaded = new World();
        loaded.AddSingleton<Config>() = new Config { Rate = 7 };
        var config = loaded.SingletonRef<Config>();
        loaded.LoadKeeping(without, in NewConfig);                                 // the save lacks it: not removed
        Assert.That(loaded.GetSingleton<Config>().Rate, Is.EqualTo(7));
        loaded.LoadKeeping(withConfig, in NewConfig);                              // the save has it: its value is skipped
        Assert.That((loaded.GetSingleton<Config>().Rate, config.Value.Rate), Is.EqualTo((7, 7)));

        using var bare = new World();                                       // a kept singleton the world lacks stays absent
        bare.LoadKeeping(withConfig, in NewConfig);
        Assert.That((bare.HasSingleton<Config>(), bare.EntityCount), Is.EqualTo((false, 1)));
        bare.Load(withConfig);
        Assert.That(bare.GetSingleton<Config>().Rate, Is.EqualTo(1));
        bare.LoadKeeping(withConfig, in NewConfig);                                // kept as the last load left it
        Assert.That(bare.GetSingleton<Config>().Rate, Is.EqualTo(1));
    }

    [Test]
    public void MarkWrittenAppliesToTheLoadedRowsOnly()
    {
        var bytes = OldProcess();
        using var resumed = new World();
        resumed.AddSingleton<Config>() = new Config { Rate = 2 };
        resumed.LoadKeeping(bytes, in NewConfig, markWritten: false);
        Assert.That(resumed.Count<Balance>(QueryFilter.Create().Changed<Balance>(1)), Is.Zero);
        Assert.That(resumed.GetSingleton<Config>().Rate, Is.EqualTo(2));
        resumed.LoadKeeping(bytes, in NewConfig);                                  // the default: loaded rows are written
        Assert.That(resumed.Count<Balance>(QueryFilter.Create().Changed<Balance>(1)), Is.EqualTo(10));
        Assert.That(resumed.GetSingleton<Config>().Rate, Is.EqualTo(2));
    }

    [Test]
    public void TheCallsOfEarlierVersionsBindAsBefore()
    {
        var bytes = OldProcess();
        using var resumed = new World();
        resumed.AddSingleton<Config>() = new Config { Rate = 2 };
        resumed.Load(bytes, default);                                       // markWritten: false, not an empty set
        Assert.That(resumed.Count<Balance>(QueryFilter.Create().Changed<Balance>(1)), Is.Zero);
        Assert.That(resumed.HasSingleton<Config>(), Is.False);              // nothing kept: the save has none
        resumed.Load(bytes, false);
        Assert.That(resumed.Count<Balance>(QueryFilter.Create().Changed<Balance>(1)), Is.Zero);
        resumed.Load(bytes);
        Assert.That(resumed.Count<Balance>(QueryFilter.Create().Changed<Balance>(1)), Is.EqualTo(10));
    }

    [Test]
    public void ASetOfTheWrongKindIsRefused()
    {
        using var world = new World();
        world.CreateEntity(new Balance(1));
        var bytes = Save(world);
        Assert.Throws<ArgumentException>(() => world.LoadKeeping(bytes, ComponentSet.Create().With<Balance>()));   // entities are replaced
        Assert.Throws<ArgumentException>(() => world.SaveEntitiesWith(new NinoArrayBufferWriter(), [], in NewConfig)); // no singletons there
        Assert.That(world.EntityCount, Is.EqualTo(1));

        var set = ComponentSet.Create().With(typeof(Config)).With(typeof(Balance));
        Assert.That((set.ContainsSingleton<Config>(), set.Contains<Balance>(), set.ContainsSingleton<Cache>(), set.Contains<Session>()),
            Is.EqualTo((true, true, false, false)));
    }

    [Test]
    public void SavingWithoutAndLoadingKeepingAgainAllocateNothing()
    {
        using var world = new World();
        world.AddSingleton<Config>() = new Config { Rate = 1 };
        world.AddSingleton<Cache>() = new Cache(new object());
        world.AddSingleton<Score>() = new Score(1, 2);
        for (int i = 0; i < 1000; i++) world.CreateEntity(new Balance(i), new Session(null));
        var output = new NinoArrayBufferWriter();
        for (int i = 0; i < 3; i++)
        {
            output.ResetWrittenCount();
            world.SaveWithout(output, in Runtime);
            world.LoadKeeping(output.WrittenSpan, in NewConfig);
        }

        output.ResetWrittenCount();
        long before = Allocations.Baseline();
        world.SaveWithout(output, in Runtime);
        world.LoadKeeping(output.WrittenSpan, in NewConfig);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        Assert.That((world.Count<Balance>(), world.GetSingleton<Config>().Rate, world.HasSingleton<Cache>()), Is.EqualTo((1000, 1, false)));
    }

    [Test]
    public void AComponentWhoseSizeOrFieldsChangedIsRefused()
    {
        Assert.That(Reload<SpotXY, SpotXYZ>(new SpotXY { X = 1 }), Does.Contain("size").And.Contain("8 bytes saved, 12 now"));
        Assert.That(Reload<SpotXY, SpotFloats>(new SpotXY { X = 1 }), Does.Contain("The fields of").And.Contain("changed"));
        Assert.That(Reload<Dispatch, ShortDispatch>(new Dispatch { Text = "a", Stamp = 2 }), Does.Contain("The fields of").And.Contain("changed"));

        // Saved by the build with TOld, loaded by the one with TNew: the message of the refusal.
        static string Reload<TOld, TNew>(TOld value) where TOld : struct, IComponent where TNew : struct, IComponent
        {
            Type[] builds = [typeof(SpotXY), typeof(SpotXYZ), typeof(SpotFloats), typeof(Dispatch), typeof(ShortDispatch)];
            try
            {
                TypeRegistry.Forget(type => Array.IndexOf(builds, type) >= 0 && type != typeof(TOld));
                using var world = new World();
                world.CreateEntity(value, new Position(1, 1));
                var bytes = Save(world);
                TypeRegistry.Forget(type => type == typeof(TOld));
                TypeRegistry.Component<TNew>();
                using var loaded = new World();
                var mine = loaded.CreateEntity(new Health(3));
                string message = Assert.Throws<InvalidDataException>(() => loaded.Load(bytes))!.Message;
                Assert.That((loaded.EntityCount, mine.Read<Health>().Value), Is.EqualTo((1, 3)), "the world stays as it was");
                return message;
            }
            finally
            {
                TypeRegistry.Component<SpotXY>();
                TypeRegistry.Component<SpotXYZ>();
                TypeRegistry.Component<SpotFloats>();
                TypeRegistry.Component<Dispatch>();
                TypeRegistry.Component<ShortDispatch>();
            }
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TablesThatDifferByATypeNoLongerKnownLoadIntoOne(bool partlyFirst)
    {
        // Two tables of positions and health, one of them with a component the loading build lacks; in one of the two
        // some rows lack their health.
        const int count = 100;
        byte[] bytes;
        try
        {
            using (var world = new World())
            {
                for (int i = 0; i < 2 * count; i++)
                {
                    var e = world.CreateEntity(new Position(i, 0), new Health(i));
                    if (i >= count) e.Set(new Discarded { X = i });
                }

                int from = partlyFirst ? 0 : count;
                for (int i = from; i < from + count; i += 3) world.GetEntity(new EntityId(i, 1)).Remove<Health>(); // in place
                bytes = Save(world);
            }

            TypeRegistry.Forget(type => type == typeof(Discarded));
            using var loaded = new World();
            loaded.Load(bytes);
            Assert.That((loaded.Count<Position>(), loaded.Count<Health>()), Is.EqualTo((2 * count, 2 * count - 34)));
            foreach (var row in loaded.Read<Position>())
            {
                int i = (int)row.Position.X;
                bool lacks = i < count == partlyFirst && i % count % 3 == 0;
                Assert.That((row.Entity.TryGet<Health>(out var health), health.Value), Is.EqualTo((!lacks, lacks ? 0 : i)), $"entity {i}");
            }
        }
        finally
        {
            TypeRegistry.Component<Discarded>();
        }
    }

    [Test]
    public void ASaveWithAnyNumberDamagedLoadsOrIsRefusedAsDamaged()
    {
        byte[] bytes;
        using (var world = new World())
        {
            world.CreateEntity(new Position(1, 2), new Title { Text = "kept" }).Set(new DynamicBuffer<DynamicBufferTests.Loot>());
            var e = world.CreateEntity(new Position(1, 2), new Health(3));
            e.Remove<Health>();
            world.CreateEntity(new Health(3)).Destroy();
            world.AddSingleton<Score>() = new Score(1, 1);
            bytes = Save(world);
        }

        using var loaded = new World();
        foreach (int number in new[] { -1, 1 << 20, int.MaxValue, int.MinValue })
            for (int at = 0; at + 4 <= bytes.Length; at++)
            {
                var damaged = bytes.AsSpan().ToArray();
                BitConverter.TryWriteBytes(damaged.AsSpan(at), number);
                try
                {
                    loaded.Load(damaged);
                }
                catch (InvalidDataException)
                {
                    loaded.Load(bytes); // what a refused load read does not reach the next one
                    Assert.That((loaded.EntityCount, loaded.Count<Position>(), loaded.Count<Title>(), loaded.Count<Health>(), loaded.Count<DynamicBuffer<DynamicBufferTests.Loot>>()),
                        Is.EqualTo((2, 2, 1, 0, 1)), $"after {number} at {at}");
                }
                catch (Exception e)
                {
                    Assert.Fail($"{number} at {at} of {bytes.Length}: {e}");
                }
            }
    }

    [Test]
    public void AWorldsFirstLoadRefusedLeavesNothingToTheNext()
    {
        byte[] bytes;
        using (var world = new World())
        {
            world.CreateEntity(new Position(1, 2), new Title { Text = "kept" });
            world.CreateEntity(new Health(3));
            world.AddSingleton<Score>() = new Score(1, 1);
            bytes = Save(world);
        }

        for (int length = 0; length < bytes.Length; length++)
        {
            using var loaded = new World();
            Assert.Throws<InvalidDataException>(() => loaded.Load(bytes.AsSpan(0, length)));
            loaded.Load(bytes);
            Assert.That((loaded.EntityCount, loaded.Count<Position>(), loaded.Count<Health>()), Is.EqualTo((2, 1, 1)), $"after a cut at {length}");
        }
    }

    [NinoType]
    public partial struct Line { public string Text; public int Number; }

    [Test]
    public void ABufferOfManagedItemsIsSavedItemByItem()
    {
        byte[] bytes;
        using (var world = new World())
        {
            for (int n = 0; n < 3; n++)
            {
                ref var lines = ref world.CreateEntity(new Health(n)).GetOrAdd<DynamicBuffer<Line>>();
                for (int i = 0; i < n * 3; i++) lines.Add(new Line { Text = i % 2 == 0 ? $"line {i}" : null, Number = i });
            }

            bytes = Save(world);
        }

        using var loaded = new World();
        for (int round = 0; round < 2; round++) // the second load refills the lists of the first
        {
            loaded.Load(bytes);
            int seen = 0;
            foreach (var row in loaded.Read<Health, DynamicBuffer<Line>>())
            {
                seen++;
                Assert.That(row.Component2.Count, Is.EqualTo(row.Component1.Value * 3));
                for (int i = 0; i < row.Component2.Count; i++)
                    Assert.That((row.Component2[i].Text, row.Component2[i].Number), Is.EqualTo((i % 2 == 0 ? $"line {i}" : null, i)));
            }

            Assert.That(seen, Is.EqualTo(3));
        }
    }

    /// <summary>Per entity and world-wide.</summary>
    public record struct Volume(int Level) : IComponent, ISingletonComponent;

    [Test]
    public void ATypeThatIsBothKindsIsNamedByItsKind()
    {
        using var world = new World();
        world.CreateEntity(new Volume(1));
        world.AddSingleton<Volume>() = new Volume(2);
        Assert.That(() => ComponentSet.Create().With(typeof(Volume)), Throws.ArgumentException.With.Message.Contains("both"));
        var set = ComponentSet.Create().WithSingleton<Volume>();
        Assert.That((set.Contains<Volume>(), set.ContainsSingleton<Volume>()), Is.EqualTo((false, true)));
    }
}
