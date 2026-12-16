using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using EasyEcs.Generated;
using EasyEcs.Native;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// Host systems (EasyEcs.Native 1.2, docs/plans/designs/interop.md WP4): easyecs_{query}_add_system puts a callback into the
// world's schedule, each update hands it every run of the query at once with the structure frozen; called through
// unmanaged function pointers as a native host calls them, its callbacks [UnmanagedCallersOnly] methods.
[NonParallelizable] // NativeWorldFactory's statics
public unsafe class NativeHostSystemTests
{
    /// <summary>What a callback saw and did, in memory the callback reaches through its user pointer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Seen
    {
        public int Calls, Runs, Rows, Status;
        public ulong World;
        public int Default; // NativeTicks.Default when it ran: its place against NativeDefaultSystem
    }

    private ulong _world;
    private Seen* _seen;
    private World World => NativeWorldFactory.Last;

    [SetUp]
    public void Create()
    {
        ulong world;
        Assert.That(((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)((nint)(&world)), Is.EqualTo(NativeAbi.Ok));
        _world = world;
        _seen = (Seen*)NativeMemory.AllocZeroed((nuint)sizeof(Seen));
        _seen->World = world;
        Last = World;
    }

    [TearDown]
    public void Destroy()
    {
        ((delegate* unmanaged<ulong, int>)&WorldExports.WorldDestroy)(_world);
        NativeMemory.Free(_seen);
    }

    private static World Last;

    private static string LastError() => Marshal.PtrToStringUTF8(((delegate* unmanaged<nint>)&WorldExports.LastError)());

    private static ulong Id(EntityId id) => Unsafe.BitCast<EntityId, ulong>(id);

    private static int Update(ulong world) => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldUpdate)(world);

    private static int Remove(ulong world, ulong system) => ((delegate* unmanaged<ulong, ulong, int>)&WorldExports.WorldRemoveSystem)(world, system);

    /// <summary>easyecs_movers_add_system with the callback <paramref name="callback"/> and the user pointer <paramref name="user"/>.</summary>
    private static int Add(ulong world, string name, int group, string after, string before, uint writes, nint callback, void* user, out ulong system)
    {
        byte[] Text(string s) => s == null ? null : Encoding.UTF8.GetBytes(s + "\0");
        ulong added = 0;
        fixed (byte* n = Text(name))
        fixed (byte* a = Text(after))
        fixed (byte* b = Text(before))
        {
            int status = ((delegate* unmanaged<ulong, nint, int, nint, nint, uint, nint, nint, nint, int>)&WorldExports.MoversAddSystem)(
                world, (nint)n, group, (nint)a, (nint)b, writes, callback, (nint)user, (nint)(&added));
            system = added;
            return status;
        }
    }

    private static nint Lift => (nint)(delegate* unmanaged<nint, nint, int, int>)&LiftRuns;
    private static nint Break => (nint)(delegate* unmanaged<nint, nint, int, int>)&BreakRuns;
    private static nint Reenter => (nint)(delegate* unmanaged<nint, nint, int, int>)&ReenterUpdate;
    private static nint Fail => (nint)(delegate* unmanaged<nint, nint, int, int>)&FailRuns;

    /// <summary>Counts what it sees and adds 1 to every position's X.</summary>
    [UnmanagedCallersOnly]
    private static int LiftRuns(nint user, nint runs, int count)
    {
        var seen = (Seen*)user;
        var run = (MoversRun*)runs;
        seen->Calls++;
        seen->Runs += count;
        seen->Default = Last.GetSingleton<NativeTicks>().Default;
        for (int r = 0; r < count; r++)
        {
            seen->Rows += (int)run[r].Count;
            for (int i = 0; i < run[r].Count; i++) run[r].Pos[i].X += 1;
        }

        return 0;
    }

    /// <summary>Destroys the first entity it is handed: a structural call, refused under the frozen structure.</summary>
    [UnmanagedCallersOnly]
    private static int BreakRuns(nint user, nint runs, int count)
    {
        var seen = (Seen*)user;
        seen->Calls++;
        seen->Status = ((delegate* unmanaged<ulong, ulong, int>)&WorldExports.EntityDestroy)(seen->World, Id(*((MoversRun*)runs)->Entities));
        return seen->Status;
    }

    /// <summary>Updates its own world from inside the update: refused.</summary>
    [UnmanagedCallersOnly]
    private static int ReenterUpdate(nint user, nint runs, int count)
    {
        var seen = (Seen*)user;
        seen->Calls++;
        seen->Status = Update(seen->World);
        return 0;
    }

    /// <summary>Fails without calling the library: its own status.</summary>
    [UnmanagedCallersOnly]
    private static int FailRuns(nint user, nint runs, int count) => -7;

    /// <summary>Movers in several tables: the first spawned plain, others with one or two of C1..C3 more.</summary>
    private EntityId[] Spawn(int count)
    {
        var ids = new EntityId[count];
        World.Reserve<NativePos, NativeVel>(count);
        for (int i = 0; i < count; i++)
        {
            var e = World.CreateEntity(new NativePos { X = i }, new NativeVel());
            if (i % 2 == 1) e.Set(new C1(i));
            if (i % 3 == 1) e.Set(new C2(i));
            if (i % 5 == 1) e.Set(new C3(i));
            ids[i] = e.Id;
        }

        return ids;
    }

    private static string[] Order(World world) =>
        world.DescribeSchedule().Groups.First(g => g.Name == "Default").Stages.SelectMany(s => s.Systems).Select(s => s.Name).ToArray();

    [Test]
    public void AHostSystemRunsAtItsPlaceWithEveryRunOfItsQuery()
    {
        var ids = Spawn(60);
        Assert.That(Add(_world, "Lift", 0, null, "NativeDefaultSystem", 1, Lift, _seen, out ulong lift), Is.EqualTo(NativeAbi.Ok), LastError());
        Assert.That(lift, Is.Not.Zero);
        Assert.That(Order(World), Is.EqualTo(new[] { "Lift", "NativeDefaultSystem" }));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Calls, Is.EqualTo(1));
        Assert.That(_seen->Default, Is.Zero, "before NativeDefaultSystem");
        Assert.That(_seen->Runs, Is.EqualTo(World.DescribeTables().Count(t => t.Entities > 0 && t.Columns.Any(c => c.Type == typeof(NativePos)))), "one run per table, all at once");
        Assert.That(_seen->Rows, Is.EqualTo(60));
        for (int i = 0; i < ids.Length; i++) Assert.That(World.GetEntity(ids[i]).Read<NativePos>().X, Is.EqualTo(i + 1));

        // Placed after it instead; the default group's update calls it, the others' do not.
        Assert.That(Remove(_world, lift), Is.EqualTo(1));
        Assert.That(Add(_world, "Lift", 0, "NativeDefaultSystem", null, 1, Lift, _seen, out lift), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Order(World), Is.EqualTo(new[] { "NativeDefaultSystem", "Lift" }));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Default, Is.EqualTo(2), "after NativeDefaultSystem's second update");
        int group;
        byte[] physics = Encoding.UTF8.GetBytes("NativePhysics\0");
        fixed (byte* p = physics) ((delegate* unmanaged<ulong, nint, nint, int>)&WorldExports.WorldGroup)(_world, (nint)p, (nint)(&group));
        Assert.That(((delegate* unmanaged<ulong, int, int>)&WorldExports.WorldUpdateGroup)(_world, group), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Calls, Is.EqualTo(2));
        Assert.That(World.System<NativeDefaultSystem>().Name, Is.EqualTo("NativeDefaultSystem"));
        SystemHandle host = default;
        foreach (var system in World.Systems)
            if (system.Type == null) host = system;
        Assert.That(host.Name, Is.EqualTo("Lift"), "no type, a name");

        // In another group, which the world has.
        Assert.That(Add(_world, "Fall", group, null, null, 0, Lift, _seen, out _), Is.EqualTo(NativeAbi.Ok));
        Assert.That(((delegate* unmanaged<ulong, int, int>)&WorldExports.WorldUpdateGroup)(_world, group), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Calls, Is.EqualTo(3));
    }

    [Test]
    public void ItsWritesAreStampedAndItsReadsNot()
    {
        var add = (delegate* unmanaged<ulong, nint, int, nint, nint, uint, nint, nint, nint, int>)&WorldExports.NativeHeatAddSystem;
        var spawn = (delegate* unmanaged<ulong, int, nint, nint, int>)&WorldExports.NativeHeatSpawn;
        Assert.That(spawn(_world, 5, 0, 0), Is.EqualTo(5));
        byte[] reader = Encoding.UTF8.GetBytes("Reader\0"), writer = Encoding.UTF8.GetBytes("Writer\0");
        ulong system;
        ulong since = World.ChangeTick + 1;
        fixed (byte* r = reader)
            Assert.That(add(_world, (nint)r, 0, 0, 0, 0, Count, (nint)_seen, (nint)(&system)), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(World.Count<NativeHeat>(QueryFilter.Create().Changed<NativeHeat>(since)), Is.Zero, "a reader stamps nothing");
        fixed (byte* w = writer)
            Assert.That(add(_world, (nint)w, 0, 0, 0, 1, Count, (nint)_seen, (nint)(&system)), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(World.Count<NativeHeat>(QueryFilter.Create().Changed<NativeHeat>(since)), Is.EqualTo(5), "a writer's runs stamped");
        Assert.That(_seen->Rows, Is.EqualTo(5 + 5 + 5), "two updates of the reader, one of the writer");
        var writes = World.DescribeSchedule().Groups[0].Stages.SelectMany(s => s.Systems).Single(s => s.Name == "Writer");
        Assert.That(writes.Writes, Is.EqualTo(new[] { "NativeHeat" }));
        Assert.That(writes.RunsAlone, Is.True, "a stage of its own, on the updating thread");
    }

    private static nint Count => (nint)(delegate* unmanaged<nint, nint, int, int>)&CountRuns;

    [UnmanagedCallersOnly]
    private static int CountRuns(nint user, nint runs, int count)
    {
        var seen = (Seen*)user;
        for (int r = 0; r < count; r++) seen->Rows += (int)((nint*)runs)[r * 3];
        return 0;
    }

    [Test]
    public void AStructuralCallInsideTheCallbackFailsAsAStatusAndSoDoesTheUpdate()
    {
        var ids = Spawn(3);
        Assert.That(Add(_world, "Breaker", 0, null, null, 0, Break, _seen, out ulong breaker), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Failed));
        Assert.That(_seen->Status, Is.EqualTo(NativeAbi.Failed), "easyecs_entity_destroy caught the gate's throw");
        Assert.That(LastError(), Does.StartWith("easyecs_world_update:").And.Contain("'Breaker' returned -1").And.Contain("frozen"));
        Assert.That(World.IsAlive(ids[0]), Is.True);
        Assert.That(Remove(_world, breaker), Is.EqualTo(1));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok), "thawed");
        World.GetEntity(ids[0]).Destroy();

        // Its own failure, with no call failing: its status alone.
        Assert.That(Add(_world, "Failing", 0, null, null, 0, Fail, _seen, out ulong failing), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Failed));
        Assert.That(LastError(), Does.EndWith("the host system 'Failing' returned -7"));
        Assert.That(Remove(_world, failing), Is.EqualTo(1));

        // An update from inside the update is refused (the callback sees the status; returning 0, it goes on).
        Assert.That(Add(_world, "Reenter", 0, null, null, 0, Reenter, _seen, out ulong reenter), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Status, Is.EqualTo(NativeAbi.InvalidArgument), "no update from inside an update");
        Assert.That(LastError(), Does.Contain("easyecs_world_update").And.Contain("host system"));
        Assert.That(Remove(_world, reenter), Is.EqualTo(1));
    }

    [Test]
    public void ArgumentsAreCheckedAndRemovalsTakeHostSystemsOnly()
    {
        Assert.That(Add(_world, null, 0, null, null, 0, Lift, _seen, out _), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(Add(_world, "", 0, null, null, 0, Lift, _seen, out _), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(Add(_world, "X", 0, null, null, 0, 0, _seen, out _), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(Add(_world, "X", 0, null, null, 4, Lift, _seen, out _), Is.EqualTo(NativeAbi.InvalidArgument), "movers has two columns");
        Assert.That(LastError(), Does.StartWith("easyecs_movers_add_system:").And.Contain("0x4"));
        Assert.That(Add(_world, "X", 99, null, null, 0, Lift, _seen, out _), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(Add(_world, "X", 0, "Nowhere", null, 0, Lift, _seen, out _), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(LastError(), Does.Contain("'Nowhere'"));
        Assert.That(Add(_world + 1, "X", 0, null, null, 0, Lift, _seen, out ulong none), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(none, Is.Zero);
        Assert.That(((delegate* unmanaged<ulong, nint, int, nint, nint, uint, nint, nint, nint, int>)&WorldExports.MoversAddSystem)(
            _world, 0, 0, 0, 0, 0, Lift, 0, 0), Is.EqualTo(NativeAbi.InvalidArgument), "no handle pointer");
        Assert.That(World.Systems.Count, Is.EqualTo(2), "nothing added");

        // Removal: a C# system's handle, a stale one, another world's handle.
        var csharp = World.System<NativeDefaultSystem>();
        Assert.That(Remove(_world, (ulong)(uint)csharp.Version << 32 | (uint)(csharp.Index + 1)), Is.Zero);
        Assert.That(World.HasSystem<NativeDefaultSystem>(), Is.True);
        Assert.That(Remove(_world, 0), Is.Zero);
        Assert.That(Remove(_world, ulong.MaxValue), Is.Zero);
        Assert.That(Add(_world, "Lift", 0, null, null, 0, Lift, _seen, out ulong lift), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Remove(_world + 1, lift), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(Remove(_world, lift), Is.EqualTo(1));
        Assert.That(Remove(_world, lift), Is.Zero);
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Calls, Is.Zero, "removed before any update");
    }

    [Test]
    public void ADestroyedWorldTakesItsHostSystemsWithIt()
    {
        Spawn(4);
        for (int i = 0; i < 20; i++) Assert.That(Add(_world, "Lift" + i, 0, null, null, 1, Lift, _seen, out _), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Calls, Is.EqualTo(20));
        Assert.That(((delegate* unmanaged<ulong, int>)&WorldExports.WorldDestroy)(_world), Is.EqualTo(NativeAbi.Ok));
        NativeMemory.Free(_seen);
        Create(); // a new world, its numbers reused
        Spawn(4);
        Assert.That(Add(_world, "Lift", 0, null, null, 1, Lift, _seen, out _), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(_world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(_seen->Calls, Is.EqualTo(1));
    }

    [Test]
    public void AnUpdateWithAHostSystemAllocatesNothing()
    {
        Spawn(300); // eight tables: the run buffer grows once, at the first update
        Assert.That(Add(_world, "Lift", 0, null, null, 1, Lift, _seen, out _), Is.EqualTo(NativeAbi.Ok));
        ulong world = _world;
        Assert.That(Allocations.Steady(() => Update(world), 100, 1000), Is.Zero);
    }
}
