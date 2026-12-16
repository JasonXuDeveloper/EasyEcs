using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using EasyEcs.Generated;
using EasyEcs.Native;
using EasyEcs.UnitTest;
using NUnit.Framework;

// The exports of this assembly beside its [ExportWorld] method (NativeWorldFactory): a query of two components, a
// query of a tracked one, a component and a singleton on their own, one with a name of its own.
[assembly: ExportQuery<NativePos, NativeVel>(Name = "movers")]
[assembly: ExportQuery<NativeHeat>]
[assembly: ExportComponent<NativeMarker>(Name = "marker")]
[assembly: ExportComponent<NativeKey>]
[assembly: ExportComponent<NativeClock>]

namespace EasyEcs.UnitTest;

// The per-component exports of EasyEcs.Native (docs/plans/designs/interop.md, WP2): spawn from arrays, get / set /
// remove by id and for arrays of ids, singletons, the runs of rows of a query (zero copy), easyecs_size_of; called
// through unmanaged function pointers as a native host calls them.

public struct NativePos : IComponent
{
    public float X, Y;
}

public struct NativeVel : IComponent
{
    public float X, Y;
}

public struct NativeHeat : IComponent, ITracked
{
    public int V;
}

public struct NativeClock : ISingletonComponent
{
    public long Ticks;
    public float Dt;
}

public partial record struct NativeKey([UniqueKey] int Key) : IComponent;

/// <summary>A run of <c>easyecs_movers_runs</c> as C declares it: a count, then pointer-sized fields.</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MoversRun
{
    public nint Count;
    public EntityId* Entities;
    public NativePos* Pos;
    public NativeVel* Vel;
}

[NonParallelizable] // NativeWorldFactory's statics
public unsafe class NativeComponentExportTests
{
    private ulong _world;
    private World World => NativeWorldFactory.Last;

    [SetUp]
    public void Create()
    {
        ulong world;
        Assert.That(((delegate* unmanaged<nint, int>)&WorldExports.WorldCreate)((nint)(&world)), Is.EqualTo(NativeAbi.Ok));
        _world = world;
    }

    [TearDown]
    public void Destroy() => ((delegate* unmanaged<ulong, int>)&WorldExports.WorldDestroy)(_world);

    private static string LastError() => Marshal.PtrToStringUTF8(((delegate* unmanaged<nint>)&WorldExports.LastError)());

    private static ulong Id(EntityId id) => Unsafe.BitCast<EntityId, ulong>(id);

    private static int Spawn(ulong world, int count, NativePos* pos, NativeVel* vel, EntityId* ids) =>
        ((delegate* unmanaged<ulong, int, nint, nint, nint, int>)&WorldExports.MoversSpawn)(world, count, (nint)pos, (nint)vel, (nint)ids);

    private static int Runs(ulong world, MoversRun* runs, int capacity) =>
        ((delegate* unmanaged<ulong, nint, int, int>)&WorldExports.MoversRuns)(world, (nint)runs, capacity);

    private static int Get(ulong world, EntityId id, NativePos* value) =>
        ((delegate* unmanaged<ulong, ulong, nint, int>)&WorldExports.NativePosGet)(world, Id(id), (nint)value);

    private static int Set(ulong world, EntityId id, NativePos* value) =>
        ((delegate* unmanaged<ulong, ulong, nint, int>)&WorldExports.NativePosSet)(world, Id(id), (nint)value);

    private static int Remove(ulong world, EntityId id) => ((delegate* unmanaged<ulong, ulong, int>)&WorldExports.NativeVelRemove)(world, Id(id));

    private static int GetMany(ulong world, EntityId* ids, int count, NativePos* values) =>
        ((delegate* unmanaged<ulong, nint, int, nint, int>)&WorldExports.NativePosGetMany)(world, (nint)ids, count, (nint)values);

    private static int SetMany(ulong world, EntityId* ids, int count, NativePos* values) =>
        ((delegate* unmanaged<ulong, nint, int, nint, int>)&WorldExports.NativePosSetMany)(world, (nint)ids, count, (nint)values);

    private static int SizeOf(string name)
    {
        byte[] text = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* p = text) return ((delegate* unmanaged<nint, int>)&WorldExports.SizeOf)((nint)p);
    }

    /// <summary>Spawns <paramref name="count"/> movers at (i, -i) moving (1, 2), their ids returned.</summary>
    private EntityId[] SpawnMovers(int count)
    {
        var pos = new NativePos[count];
        var vel = new NativeVel[count];
        for (int i = 0; i < count; i++)
        {
            pos[i] = new NativePos { X = i, Y = -i };
            vel[i] = new NativeVel { X = 1, Y = 2 };
        }

        var ids = new EntityId[count];
        fixed (NativePos* p = pos)
        fixed (NativeVel* v = vel)
        fixed (EntityId* e = ids)
            Assert.That(Spawn(_world, count, p, v, e), Is.EqualTo(count), LastError());
        return ids;
    }

    [Test]
    public void SizesAreTheStructsAndARunIsACountAndAPointerPerColumn()
    {
        Assert.That(SizeOf("native_pos"), Is.EqualTo(8));
        Assert.That(SizeOf("marker"), Is.EqualTo(4), "its own name");
        Assert.That(SizeOf("native_clock"), Is.EqualTo(Unsafe.SizeOf<NativeClock>()));
        Assert.That(SizeOf("movers_run"), Is.EqualTo(sizeof(MoversRun)).And.EqualTo(4 * IntPtr.Size), "a query's run");
        Assert.That(SizeOf("native_heat"), Is.EqualTo(4), "a query of one component shares its name");
        Assert.That(SizeOf("native_heat_run"), Is.EqualTo(3 * IntPtr.Size));
        Assert.That(SizeOf("movers"), Is.EqualTo(NativeAbi.InvalidArgument), "a query's name alone is no type");
        Assert.That(SizeOf("native_marker"), Is.EqualTo(NativeAbi.InvalidArgument), "the name it was given replaces the type's");
        Assert.That(LastError(), Does.Contain("easyecs_size_of").And.Contain("'native_marker'"));
        Assert.That(((delegate* unmanaged<nint, int>)&WorldExports.SizeOf)(0), Is.EqualTo(NativeAbi.InvalidArgument));
    }

    [Test]
    public void SpawnedEntitiesHoldTheArraysValues()
    {
        var ids = SpawnMovers(1000);
        Assert.That(World.EntityCount, Is.EqualTo(1003));
        for (int i = 0; i < ids.Length; i += 97)
        {
            var entity = World.GetEntity(ids[i]);
            Assert.That(entity.Read<NativePos>(), Is.EqualTo(new NativePos { X = i, Y = -i }));
            Assert.That(entity.Read<NativeVel>(), Is.EqualTo(new NativeVel { X = 1, Y = 2 }));
        }

        // No arrays: default values; no ids array: not written.
        Assert.That(Spawn(_world, 3, null, null, null), Is.EqualTo(3));
        Assert.That(World.Count<NativePos, NativeVel>(), Is.EqualTo(1003));
        Assert.That(Spawn(_world, 0, null, null, null), Is.Zero);
        Assert.That(Spawn(_world, -1, null, null, null), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(LastError(), Does.Contain("easyecs_movers_spawn").And.Contain("-1"));
        Assert.That(Spawn(0, 1, null, null, null), Is.EqualTo(NativeAbi.InvalidWorld));
    }

    [Test]
    public void GetSetAndRemoveByIdAndStaleIds()
    {
        var ids = SpawnMovers(3);
        NativePos value;
        Assert.That(Get(_world, ids[2], &value), Is.EqualTo(1));
        Assert.That(value, Is.EqualTo(new NativePos { X = 2, Y = -2 }));
        value = new NativePos { X = 7, Y = 8 };
        Assert.That(Set(_world, ids[2], &value), Is.EqualTo(1));
        Assert.That(World.GetEntity(ids[2]).Read<NativePos>(), Is.EqualTo(value));

        // Set adds the component to an entity lacking it; get of one lacking it is 0 and zeroes the value.
        var marked = NativeWorldFactory.Entities[0];
        Assert.That(Get(_world, marked, &value), Is.Zero);
        Assert.That(value, Is.EqualTo(default(NativePos)));
        value = new NativePos { X = 1 };
        Assert.That(Set(_world, marked, &value), Is.EqualTo(1));
        Assert.That(World.GetEntity(marked).Read<NativePos>().X, Is.EqualTo(1));

        Assert.That(Remove(_world, ids[1]), Is.EqualTo(1));
        Assert.That(Remove(_world, ids[1]), Is.Zero, "removed already");
        Assert.That(World.GetEntity(ids[1]).Has<NativeVel>(), Is.False);

        // A stale id: destroyed, then its index reused.
        World.GetEntity(ids[0]).Destroy();
        var reused = World.CreateEntity(new NativePos { X = 99 }).Id;
        Assert.That(reused.Index, Is.EqualTo(ids[0].Index));
        value = new NativePos { X = 5 };
        Assert.That(Get(_world, ids[0], &value), Is.Zero);
        Assert.That(value, Is.EqualTo(default(NativePos)), "zeroed");
        value = new NativePos { X = 5 };
        Assert.That(Set(_world, ids[0], &value), Is.Zero);
        Assert.That(Remove(_world, ids[0]), Is.Zero);
        Assert.That(World.GetEntity(reused).Read<NativePos>().X, Is.EqualTo(99), "the new entity untouched");
        Assert.That(Get(_world, default, &value), Is.Zero, "the null id");

        Assert.That(Get(_world, ids[2], null), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(LastError(), Does.StartWith("easyecs_native_pos_get:"));
        Assert.That(Set(_world, ids[2], null), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(Get(_world + 1, ids[2], &value), Is.EqualTo(NativeAbi.InvalidWorld));
        Assert.That(Remove(0, ids[2]), Is.EqualTo(NativeAbi.InvalidWorld));
    }

    [Test]
    public void ArraysOfIdsReadAndWriteTheAliveOnes()
    {
        var ids = SpawnMovers(4);
        World.GetEntity(ids[1]).Destroy();
        var values = new NativePos[4];
        values.AsSpan().Fill(new NativePos { X = -1 });
        fixed (EntityId* e = ids)
        fixed (NativePos* v = values)
        {
            Assert.That(GetMany(_world, e, 4, v), Is.EqualTo(3));
            Assert.That(values, Is.EqualTo(new[] { new NativePos { X = 0, Y = 0 }, default, new NativePos { X = 2, Y = -2 }, new NativePos { X = 3, Y = -3 } }));
            for (int i = 0; i < 4; i++) values[i] = new NativePos { X = 10 + i };
            Assert.That(SetMany(_world, e, 4, v), Is.EqualTo(3));
            Assert.That(World.GetEntity(ids[3]).Read<NativePos>().X, Is.EqualTo(13));
            Assert.That(GetMany(_world, e, 0, v), Is.Zero);
            Assert.That(GetMany(_world, e, -2, v), Is.EqualTo(NativeAbi.InvalidArgument));
            Assert.That(LastError(), Does.StartWith("easyecs_native_pos_get_many:").And.Contain("-2"));
            Assert.That(SetMany(_world, null, 2, v), Is.EqualTo(NativeAbi.InvalidArgument));
            Assert.That(SetMany(_world, e, 2, null), Is.EqualTo(NativeAbi.InvalidArgument));
            Assert.That(SetMany(0, e, 2, v), Is.EqualTo(NativeAbi.InvalidWorld));
        }

        Assert.That(GetMany(_world, null, 0, null), Is.Zero, "no arrays for none");
    }

    [Test]
    public void ASingletonIsReadAndWrittenWhole()
    {
        var get = (delegate* unmanaged<ulong, nint, int>)&WorldExports.NativeClockGet;
        var set = (delegate* unmanaged<ulong, nint, int>)&WorldExports.NativeClockSet;
        var clock = new NativeClock { Ticks = 5 };
        Assert.That(get(_world, (nint)(&clock)), Is.Zero, "the world has none");
        Assert.That(clock, Is.EqualTo(default(NativeClock)));
        clock = new NativeClock { Ticks = 42, Dt = 0.5f };
        Assert.That(set(_world, (nint)(&clock)), Is.EqualTo(NativeAbi.Ok));
        Assert.That(World.GetSingleton<NativeClock>(), Is.EqualTo(clock));
        World.GetSingleton<NativeClock>().Ticks++;
        Assert.That(get(_world, (nint)(&clock)), Is.EqualTo(1));
        Assert.That(clock.Ticks, Is.EqualTo(43));
        clock.Ticks = 1;
        Assert.That(set(_world, (nint)(&clock)), Is.EqualTo(NativeAbi.Ok), "replaces");
        Assert.That(World.GetSingleton<NativeClock>().Ticks, Is.EqualTo(1));
        Assert.That(get(_world, 0), Is.EqualTo(NativeAbi.InvalidArgument));
        Assert.That(set(0, (nint)(&clock)), Is.EqualTo(NativeAbi.InvalidWorld));
    }

    [Test]
    public void RunsAreTheWorldsRowsWrittenInPlace()
    {
        var ids = SpawnMovers(300);
        var runs = new MoversRun[8];
        fixed (MoversRun* r = runs)
        {
            int count = Runs(_world, r, runs.Length);
            Assert.That(count, Is.EqualTo(1), "one table, dense");
            Assert.That(runs[0].Count, Is.EqualTo((nint)300));
            for (int i = 0; i < 300; i++)
            {
                Assert.That(runs[0].Entities[i], Is.EqualTo(ids[i]));
                Assert.That(runs[0].Pos[i].X, Is.EqualTo(i));
                runs[0].Pos[i].X += runs[0].Vel[i].X; // the host's own system
            }
        }

        Assert.That(World.GetEntity(ids[299]).Read<NativePos>().X, Is.EqualTo(300), "written in place, no copy");
        Assert.That(((long)(nint)runs[0].Pos & 63), Is.Zero, "a column starts on a cache line");
    }

    [Test]
    public void RunsSkipRowsLackingAComponentAndSpanTables()
    {
        var ids = SpawnMovers(200);
        // Rows 50 and 51 lose a component (presence bits: they stay in the table), one moves to another table.
        World.GetEntity(ids[50]).Remove<NativeVel>();
        World.GetEntity(ids[51]).Remove<NativePos>();
        World.GetEntity(ids[120]).Set(new NativeMarker { V = 1 });
        var runs = new MoversRun[8];
        int total = 0;
        fixed (MoversRun* r = runs)
        {
            int count = Runs(_world, r, runs.Length);
            Assert.That(count, Is.EqualTo(3), "rows 0-49 and 52-199 of the first table (one moved out), and the moved one's table");
            for (int i = 0; i < count; i++)
            {
                total += (int)runs[i].Count;
                for (int k = 0; k < runs[i].Count; k++)
                {
                    var id = runs[i].Entities[k];
                    Assert.That(id, Is.Not.EqualTo(ids[50]).And.Not.EqualTo(ids[51]));
                    Assert.That(World.GetEntity(id).Read<NativePos>(), Is.EqualTo(runs[i].Pos[k]));
                }
            }
        }

        Assert.That(total, Is.EqualTo(198).And.EqualTo(World.Count<NativePos, NativeVel>()));
    }

    [Test]
    public void RunsPastTheCapacityAreCountedNotWritten()
    {
        SpawnMovers(10);
        var tagged = SpawnMovers(10);
        foreach (var id in tagged) World.GetEntity(id).Set(new NativeMarker()); // a second table
        var runs = new MoversRun[3];
        runs[1].Count = -7;
        fixed (MoversRun* r = runs)
        {
            Assert.That(Runs(_world, r, 1), Is.EqualTo(2), "how many there are");
            Assert.That(runs[1].Count, Is.EqualTo((nint)(-7)), "nothing past the capacity");
            Assert.That(Runs(_world, null, 0), Is.EqualTo(2), "a count alone");
            Assert.That(Runs(_world, null, 1), Is.EqualTo(NativeAbi.InvalidArgument));
            Assert.That(Runs(_world, r, -1), Is.EqualTo(NativeAbi.InvalidArgument));
            Assert.That(LastError(), Does.StartWith("easyecs_movers_runs:"));
            Assert.That(Runs(0, r, 3), Is.EqualTo(NativeAbi.InvalidWorld));
        }
    }

    [Test]
    public void RunsOfATrackedComponentStampItsRows()
    {
        var spawn = (delegate* unmanaged<ulong, int, nint, nint, int>)&WorldExports.NativeHeatSpawn;
        var runs = (delegate* unmanaged<ulong, nint, int, int>)&WorldExports.NativeHeatRuns;
        Assert.That(spawn(_world, 5, 0, 0), Is.EqualTo(5));
        World.Update();
        ulong since = World.ChangeTick;
        World.Update();
        Assert.That(World.Count<NativeHeat>(QueryFilter.Create().Changed<NativeHeat>(since)), Is.Zero);
        var run = stackalloc nint[3];
        Assert.That(runs(_world, (nint)run, 1), Is.EqualTo(1));
        ((NativeHeat*)run[2])[0].V = 9;
        Assert.That(World.Count<NativeHeat>(QueryFilter.Create().Changed<NativeHeat>(since)), Is.EqualTo(5), "handed out to be written: stamped");
    }

    // A job running while the world is in a pass: a spawn from it throws inside the export (the gate is frozen).
    private struct SpawnDuringPass(ulong world) : IForEachBatch<NativePos>
    {
        public int Status;
        public EntityId Second;

        public void Execute(EntitySpan entities, Span<NativePos> c1)
        {
            var ids = stackalloc EntityId[2];
            ids[1] = new EntityId(5, 5);
            Status = Spawn(world, 2, null, null, ids);
            Second = ids[1];
        }
    }

    [Test]
    public void AFailedSpawnReturnsAStatusAndZeroesTheIdsItDidNotMake()
    {
        SpawnMovers(1);
        var job = new SpawnDuringPass(_world);
        World.ForEachBatch<NativePos, SpawnDuringPass>(ref job);
        Assert.That(job.Status, Is.EqualTo(NativeAbi.Failed));
        Assert.That(job.Second, Is.EqualTo(default(EntityId)));
        Assert.That(LastError(), Does.StartWith("easyecs_movers_spawn: System.InvalidOperationException"));

        // A set that throws: a unique key taken.
        var keySet = (delegate* unmanaged<ulong, ulong, nint, int>)&WorldExports.NativeKeySet;
        var key = new NativeKey(7);
        var ids = NativeWorldFactory.Entities;
        Assert.That(keySet(_world, Id(ids[0]), (nint)(&key)), Is.EqualTo(1));
        Assert.That(keySet(_world, Id(ids[1]), (nint)(&key)), Is.EqualTo(NativeAbi.Failed));
        Assert.That(LastError(), Does.StartWith("easyecs_native_key_set:"));
    }

    [Test]
    public void SteadyCallsAllocateNothing()
    {
        var ids = SpawnMovers(64);
        var values = new NativePos[64];
        var runs = new MoversRun[4];
        var clock = new NativeClock();
        var get = (delegate* unmanaged<ulong, nint, int>)&WorldExports.NativeClockGet;
        var set = (delegate* unmanaged<ulong, nint, int>)&WorldExports.NativeClockSet;
        set(_world, (nint)(&clock));
        fixed (EntityId* e = ids)
        fixed (NativePos* v = values)
        fixed (MoversRun* r = runs)
        {
            EntityId* ep = e;
            NativePos* vp = v;
            MoversRun* rp = r;
            ulong world = _world;
            Assert.That(Allocations.Steady(() =>
            {
                NativePos one;
                Get(world, ep[3], &one);
                Set(world, ep[3], &one);
                GetMany(world, ep, 64, vp);
                SetMany(world, ep, 64, vp);
                Runs(world, rp, 4);
                NativeClock c;
                get(world, (nint)(&c));
                set(world, (nint)(&c));
                Remove(world, default);
            }, 100, 1000), Is.Zero);
        }
    }
}
