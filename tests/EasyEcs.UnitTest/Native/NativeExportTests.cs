using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using EasyEcs.Generated;
using EasyEcs.Native;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// The C ABI of EasyEcs.Native (docs/plans/designs/interop.md, WP1): the exports NativeGenerator writes for this assembly's
// [ExportWorld] method, called as a native host calls them, through unmanaged function pointers to the
// [UnmanagedCallersOnly] methods (tests/EasyEcs.Native.Aot publishes the same exports and a C program calls them).

public struct NativeTicks : ISingletonComponent
{
    public int Default, Physics, ThrowAt;
}

public struct NativePhysics : ISystemGroup;

public struct NativeMarker : IComponent
{
    public int V;
}

[EcsSystem]
public ref struct NativeDefaultSystem
{
    private static void OnUpdate(World world)
    {
        ref var ticks = ref world.GetSingleton<NativeTicks>();
        if (++ticks.Default == ticks.ThrowAt) throw new InvalidOperationException("the system failed on purpose");
    }
}

[EcsSystem, UpdateInGroup<NativePhysics>]
public ref struct NativePhysicsSystem
{
    private static void OnUpdate(World world) => world.GetSingleton<NativeTicks>().Physics++;
}

/// <summary>The world the tests' exports make: two systems, three entities; what it did, for the tests to check.</summary>
public static class NativeWorldFactory
{
    /// <summary>The last world made, and its entities.</summary>
    public static World Last;

    public static EntityId[] Entities;

    /// <summary>Set: the next create throws.</summary>
    public static bool Fail;

    [ExportWorld]
    private static World Create() // private in a static class: reached through an UnsafeAccessor
    {
        if (Fail) throw new InvalidOperationException("no world today");
        var world = new World();
        world.AddSingleton<NativeTicks>();
        world.AddSystem<NativeDefaultSystem>();
        world.AddSystem<NativePhysicsSystem>();
        Entities = new EntityId[3];
        for (int i = 0; i < 3; i++) Entities[i] = world.CreateEntity(new NativeMarker { V = i });

        return Last = world;
    }
}

[NonParallelizable] // NativeWorldFactory's statics
public unsafe class NativeExportTests
{
    private static ulong Create()
    {
        ulong world;
        Assert.That(((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)((nint)(&world)), Is.EqualTo(NativeAbi.Ok), LastError());
        Assert.That(world, Is.Not.Zero);
        return world;
    }

    private static int Destroy(ulong world) => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldDestroy)(world);
    private static int Update(ulong world) => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldUpdate)(world);
    private static int UpdateGroup(ulong world, int group) => ((delegate* unmanaged<ulong, int, int>)&WorldExports.WorldUpdateGroup)(world, group);
    private static int Count(ulong world) => ((delegate* unmanaged<ulong, int>)&WorldExports.EntityCount)(world);
    private static int IsAlive(ulong world, EntityId id) => ((delegate* unmanaged<ulong, ulong, int>)&WorldExports.EntityIsAlive)(world, Id(id));
    private static int DestroyEntity(ulong world, EntityId id) => ((delegate* unmanaged<ulong, ulong, int>)&WorldExports.EntityDestroy)(world, Id(id));

    private static int Group(ulong world, string name, out int group)
    {
        byte[] text = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* p = text)
        fixed (int* g = &group)
            return ((delegate* unmanaged<ulong, nint, nint, int>)&WorldExports.WorldGroup)(world, (nint)p, (nint)g);
    }

    private static string LastError() => Marshal.PtrToStringUTF8(((delegate* unmanaged<nint>)&WorldExports.LastError)());

    private static ulong Id(EntityId id) => Unsafe.BitCast<EntityId, ulong>(id);

    [TearDown]
    public void Reset() => NativeWorldFactory.Fail = false;

    [Test]
    public void TheVersionIsMajorOneMinorOne()
    {
        uint version = ((delegate* unmanaged<uint>)&WorldExports.AbiVersion)();
        Assert.That(version, Is.EqualTo(NativeAbi.Version));
        Assert.That((version >> 16, version & 0xFFFF), Is.EqualTo((1u, 1u)), "1.1: the exports of components, singletons and queries");
    }

    [Test]
    public void AWorldMadeByTheMethodUpdatesItsSystemsAndCountsItsEntities()
    {
        ulong world = Create();
        var made = NativeWorldFactory.Last;
        Assert.That(Count(world), Is.EqualTo(3));
        Assert.That(Update(world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(made.GetSingleton<NativeTicks>().Default, Is.EqualTo(2));
        Assert.That(made.GetSingleton<NativeTicks>().Physics, Is.Zero, "the default group only");
        Assert.That(Destroy(world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(() => made.CreateEntity(), Throws.InstanceOf<ObjectDisposedException>(), "disposed");
    }

    [Test]
    public void AGroupIsFoundByItsTypesNameAndUpdatedAlone()
    {
        ulong world = Create();
        var ticks = NativeWorldFactory.Last;
        Assert.That(Group(world, "NativePhysics", out int physics), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Group(world, "Default", out int fallback), Is.EqualTo(NativeAbi.Ok));
        Assert.That(fallback, Is.Zero);
        Assert.That(physics, Is.Positive);
        Assert.That(UpdateGroup(world, physics), Is.EqualTo(NativeAbi.Ok));
        Assert.That(UpdateGroup(world, physics), Is.EqualTo(NativeAbi.Ok));
        Assert.That(UpdateGroup(world, fallback), Is.EqualTo(NativeAbi.Ok));
        Assert.That(ticks.GetSingleton<NativeTicks>().Physics, Is.EqualTo(2));
        Assert.That(ticks.GetSingleton<NativeTicks>().Default, Is.EqualTo(1));
        Assert.That(UpdateGroup(world, 1000), Is.EqualTo(NativeAbi.Ok), "a group the world has no system of: a no-op, as Update<TGroup>");

        // The id is the group's in every world of the process.
        ulong other = Create();
        Assert.That(Group(other, "NativePhysics", out int again), Is.EqualTo(NativeAbi.Ok));
        Assert.That(again, Is.EqualTo(physics));
        Destroy(other);
        Destroy(world);
    }

    [Test]
    public void AGroupTheWorldDoesNotHaveIsAnInvalidArgument()
    {
        ulong world = Create();
        Assert.That(Group(world, "Nowhere", out int group), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(group, Is.EqualTo(-1));
        Assert.That(LastError(), Does.Contain("easyecs_world_group").And.Contain("'Nowhere'"));
        Assert.That(UpdateGroup(world, -1), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(((delegate* unmanaged<ulong, nint, nint, int>)&WorldExports.WorldGroup)(world, 0, (nint)(&group)), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)(0), Is.EqualTo(NativeAbi.InvalidArgument));
        Destroy(world);
    }

    [Test]
    public void EntitiesAreAliveUntilDestroyedAndAStaleIdIsNot()
    {
        ulong world = Create();
        var ids = NativeWorldFactory.Entities;
        Assert.That(IsAlive(world, ids[1]), Is.EqualTo(1));
        Assert.That(DestroyEntity(world, ids[1]), Is.EqualTo(1));
        Assert.That(IsAlive(world, ids[1]), Is.Zero);
        Assert.That(DestroyEntity(world, ids[1]), Is.Zero, "already destroyed");
        Assert.That(Count(world), Is.EqualTo(2));
        Assert.That(IsAlive(world, default), Is.Zero, "the null id");
        Assert.That(IsAlive(world, new EntityId(1 << 30, 1)), Is.Zero, "an index past the world's");

        // The index is reused with a new version: the old id stays dead.
        var reused = NativeWorldFactory.Last.CreateEntity().Id;
        Assert.That(reused.Index, Is.EqualTo(ids[1].Index));
        Assert.That(IsAlive(world, ids[1]), Is.Zero);
        Assert.That(IsAlive(world, reused), Is.EqualTo(1));
        Destroy(world);
    }

    [Test]
    public void ADestroyedWorldsHandleIsRefusedEvenWhenItsSlotIsReused()
    {
        ulong first = Create();
        Assert.That(Destroy(first), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Destroy(first), Is.EqualTo(NativeAbi.InvalidWorld), "twice");
        ulong second = Create(); // takes the first's slot
        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That((uint)second, Is.EqualTo((uint)first), "the same slot, another version");
        Assert.That(Update(first), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(LastError(), Does.Contain("easyecs_world_update").And.Contain($"0x{first:x16}"));
        Assert.That(Count(first), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(IsAlive(first, NativeWorldFactory.Entities[0]), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(DestroyEntity(first, NativeWorldFactory.Entities[0]), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(UpdateGroup(first, 0), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(Group(first, "Default", out _), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(Count(0), Is.EqualTo(NativeAbi.InvalidWorld), "0 is no world");
        Assert.That(Count(ulong.MaxValue), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(Count(second), Is.EqualTo(3));
        Destroy(second);
    }

    [Test]
    public void ManyWorldsLiveAtOnce()
    {
        var worlds = new ulong[40]; // past the table's first sizes
        for (int i = 0; i < worlds.Length; i++) worlds[i] = Create();
        for (int i = 0; i < worlds.Length; i++) Assert.That(Count(worlds[i]), Is.EqualTo(3));
        for (int i = 0; i < worlds.Length; i += 2) Assert.That(Destroy(worlds[i]), Is.EqualTo(NativeAbi.Ok));
        for (int i = 0; i < worlds.Length; i++) Assert.That(Count(worlds[i]), Is.EqualTo(i % 2 == 0 ? NativeAbi.InvalidWorld : 3));
        for (int i = 1; i < worlds.Length; i += 2) Destroy(worlds[i]);
    }

    [Test]
    public void AnExceptionComesBackAsAStatusAndItsMessage()
    {
        NativeWorldFactory.Fail = true;
        ulong world = 123;
        Assert.That(((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)((nint)(&world)), Is.EqualTo(NativeAbi.Failed));
        Assert.That(world, Is.Zero);
        Assert.That(LastError(), Is.EqualTo("easyecs_world_create: System.InvalidOperationException: no world today"));
        NativeWorldFactory.Fail = false;

        world = Create();
        NativeWorldFactory.Last.GetSingleton<NativeTicks>().ThrowAt = 2;
        Assert.That(Update(world), Is.EqualTo(NativeAbi.Ok));
        Assert.That(Update(world), Is.EqualTo(NativeAbi.Failed));
        Assert.That(LastError(), Does.Contain("easyecs_world_update").And.Contain("the system failed on purpose"));
        Assert.That(Update(world), Is.EqualTo(NativeAbi.Ok), "the world goes on");
        Assert.That(LastError(), Does.Contain("the system failed on purpose"), "a success leaves the message, as errno");
        Destroy(world);
    }

    [Test]
    public void TheLastErrorIsPerThread()
    {
        Assert.That(Count(0), Is.EqualTo(NativeAbi.InvalidWorld));
        string mine = LastError();
        string theirs = null;
        var thread = new Thread(() =>
        {
            theirs = LastError(); // nothing failed on this thread yet
            Group(0, "x", out _);
        });
        thread.Start();
        thread.Join();
        Assert.That(theirs, Is.Empty);
        Assert.That(LastError(), Is.EqualTo(mine));
        Assert.That(mine, Does.Contain("easyecs_entity_count"));
    }

    [Test]
    public void AMessageLongerThanTheBufferGrowsIt()
    {
        ulong world = Create();
        string name = new string('g', 600) + "群";
        Assert.That(Group(world, name, out _), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(LastError(), Does.Contain(name));
        Destroy(world);
    }

    [Test]
    public void SteadyCallsAllocateNothing()
    {
        ulong world = Create();
        var id = NativeWorldFactory.Entities[0];
        Group(world, "NativePhysics", out int physics);
        Assert.That(Allocations.Steady(() =>
        {
            Update(world);
            UpdateGroup(world, physics);
            Count(world);
            IsAlive(world, id);
            DestroyEntity(world, default);
        }, 100, 1000), Is.Zero);
        Destroy(world);
    }
}
