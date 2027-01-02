using System;
using System.Runtime.InteropServices;
using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;

#pragma warning disable EECS031 // the tests grow tables entity by entity on purpose: the resizes are what they check

namespace EasyEcs.UnitTest;

public record struct NativeHp(int Value) : IComponent;
public record struct NativePlace(long X, long Y) : IComponent;
public record struct NativeName(string Name) : IComponent;
public record struct NativeFlag(byte Value) : IComponent;
public record struct NativeLink(EntityId Target) : IRelation;

/// <summary>
/// The unmanaged columns on mimalloc's blocks (NativeColumns, NativeBlocks): which columns are native, a world never
/// disposed freed by its finalizer, Dispose and trims freeing blocks, a resize during a pass keeping the old block until
/// the pass ends, the pinned-heap fallback reading alike, and creation counted in gen2 collections.
/// </summary>
public unsafe class NativeColumnsTests
{
    private bool _was;

    [SetUp]
    public void Remember() => _was = NativeBlocks.Enabled;

    [TearDown]
    public void Restore() => NativeBlocks.Enabled = _was;

    private static void RequireMimalloc()
    {
        if (!NativeBlocks.Loaded) Assert.Ignore("mimalloc is not loaded here (tools/native/mimalloc.sh)");
    }

    [Test]
    public void MimallocLoadsWhereThePackageCarriesIt()
    {
        // Built by tools/native/mimalloc.sh and copied beside the assembly: it must load (CI builds it before the tests).
        string file = OperatingSystem.IsWindows() ? "mimalloc.dll" : OperatingSystem.IsMacOS() ? "libmimalloc.dylib" : "libmimalloc.so";
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, file))) Assert.Ignore($"no {file} beside the tests");
        if (AppContext.TryGetSwitch(NativeBlocks.Switch, out _)) Assert.Ignore("the switch chose, not the default");
        Assert.That(NativeBlocks.Loaded, Is.True);
        // Apple silicon ticks and copies faster on the pinned heap: the default there, whatever is loaded (D170).
        bool apple = OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        Assert.That(NativeBlocks.Enabled, Is.EqualTo(!apple));
    }

    [Test]
    public void APinnedColumnPassesAnArraysTwoBillionBytes([Values(false, true)] bool sized)
    {
        nint bytes = unchecked((nint)((4L << 30) + (1 << 20))); // past 2^32 too, where a size cut to 32 bits would be a small block
        if (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes < 2L * bytes) Assert.Ignore("needs a machine with more memory");
        NativeBlocks.Enabled = false;
        var (huge, prefault) = (HugePages.Enabled, HugePages.Prefault);
        HugePages.Enabled = HugePages.Prefault = false; // nothing zeroes or faults the pages: two are touched
        try
        {
            var owner = new NativeColumns();
            var block = owner.Allocate(bytes, sized);
            Assert.That(block.Native, Is.False);
            Assert.That((long)block.Rows % Archetype.CacheLine, Is.Zero);
            ((byte*)block.Rows)[0] = 1;
            ((byte*)block.Rows)[bytes - 1] = 2; // the last row's last byte is the block's
            Assert.That(((byte*)block.Rows)[0], Is.EqualTo(1));
            Assert.That(block.Pinned.Length * (long)Archetype.CacheLine, Is.GreaterThanOrEqualTo((long)bytes + Archetype.CacheLine - 1));
        }
        finally
        {
            (HugePages.Enabled, HugePages.Prefault) = (huge, prefault);
        }
    }

    [Test]
    public void APinnedBlocksLinesHoldItsRowsWhereverTheArrayStarts()
    {
        foreach (long bytes in new long[] { 0, 1, 63, 64, 65, 4096, int.MaxValue, 1L << 32, 1L << 36 })
        {
            long held = ColumnBlock.PinnedLines((nint)bytes) * (long)Archetype.CacheLine;
            Assert.That(held, Is.InRange(bytes + Archetype.CacheLine - 1, bytes + 2 * Archetype.CacheLine));
        }

        Assert.Throws<OverflowException>(() => ColumnBlock.PinnedLines(unchecked((nint)(1L << 38))));
    }

    [Test]
    public void UnmanagedColumnsAreAlignedBlocksAndManagedOnesArrays([Values(false, true)] bool native)
    {
        if (native) RequireMimalloc();
        NativeBlocks.Enabled = native;
        using var world = new World();
        var table = world.CreateEntity(new NativeHp(1), new NativePlace(2, 3), new NativeName("a")).LocateArchetype(out _, true);
        for (int c = 0; c < table.Columns.Length; c++)
        {
            if (ComponentInfo.Of(table.Components[c]).Managed)
            {
                Assert.That(table.Columns[c], Is.InstanceOf<NativeName[]>());
                continue;
            }

            var block = (ColumnBlock)table.Columns[c];
            Assert.That(block.Native, Is.EqualTo(native), $"column {c}");
            Assert.That((long)block.Rows % Archetype.CacheLine, Is.Zero, $"column {c}: row 0 on a cache line");
            Assert.That(block.Bytes, Is.EqualTo((nint)table.Slots.Length * ComponentInfo.Of(table.Components[c]).Size), $"column {c}");
        }

        // The table's two unmanaged columns, its entity rows and the empty table's, the entity records, the free ids, the row addresses.
        Assert.That(world.Native.Blocks, Is.EqualTo(native ? 7 : 0));
    }

    [Test]
    public void DisposeFreesEveryBlock()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        var world = new World();
        var entities = new Entity[10_000];
        world.CreateEntities(entities, new NativeHp(1), new NativePlace(1, 2));
        Assert.That(world.Native.Blocks, Is.GreaterThan(0));
        world.Dispose();
        // The entity records stay (handles still read them to find themselves stale): the finalizer frees them.
        Assert.That(world.Native.Blocks, Is.EqualTo(1));
        Assert.That(entities[0].IsAlive, Is.False);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference World, WeakReference Blocks) Abandoned()
    {
        var world = new World();
        var entities = new Entity[10_000];
        world.CreateEntities(entities, new NativeHp(1), new NativePlace(1, 2));
        Assert.That(world.Native.Blocks, Is.GreaterThan(0));
        // Long weak reference: cleared once the finalizer ran and the owner was collected, not when it became f-reachable.
        return (new WeakReference(world), new WeakReference(world.Native, trackResurrection: true));
    }

    [Test]
    public void AWorldNeverDisposedHasItsBlocksFreedByTheFinalizer()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        var (world, blocks) = Abandoned();
        for (int i = 0; i < 4 && (world.IsAlive || blocks.IsAlive); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(world.IsAlive, Is.False, "the world has no finalizer: collected at once");
        Assert.That(blocks.IsAlive, Is.False, "the blocks' owner finalized and collected");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AbandonedSnapshot(World world)
    {
        var snapshot = world.Capture();
        Assert.That(snapshot.Native.Blocks, Is.GreaterThan(0), "the copies are blocks of the snapshot's");
        return new WeakReference(snapshot.Native, trackResurrection: true);
    }

    [Test]
    public void ADroppedSnapshotHasItsCopiesFreedByTheFinalizer()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        using var world = new World();
        world.CreateEntities(new Entity[10_000], new NativeHp(1), new NativePlace(1, 2));
        var blocks = AbandonedSnapshot(world);
        for (int i = 0; i < 4 && blocks.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.That(blocks.IsAlive, Is.False);
    }

    [Test]
    public void RelationLinksLiveOnBlocksAndFollowTheirSources()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        using var world = new World();
        var target = world.CreateEntity();
        var sources = new Entity[1000];
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = world.CreateEntity();
            sources[i].Link(new NativeLink(target)); // the links outgrow their first block several times
        }

        Assert.That(world.Relations<NativeLink>().Find(target).Count, Is.EqualTo(sources.Length));
        for (int i = 0; i < sources.Length; i += 2) sources[i].Destroy();
        Assert.That(world.Relations<NativeLink>().Find(target).Count, Is.EqualTo(sources.Length / 2));
    }

    [Test]
    public void AResizeDuringAPassKeepsTheOldBlockUntilThePassEnds([Values(false, true)] bool native)
    {
        if (native) RequireMimalloc();
        NativeBlocks.Enabled = native;
        using var world = new World();
        var first = world.CreateEntity(new NativeHp(7));
        var table = first.LocateArchetype(out _, true);
        var old = (ColumnBlock)table.Columns[table.ColumnIndex(ComponentType<NativeHp>.Bit)];
        ref var held = ref first.Get<NativeHp>(); // an address into the old block, as a pass in flight holds
        world.BeginPass();
        for (int i = 0; i < 1000; i++) world.CreateEntity(new NativeHp(i)); // the table grows: a new block
        Assert.That(table.Columns[table.ColumnIndex(ComponentType<NativeHp>.Bit)], Is.Not.SameAs(old));
        Assert.That(world.Native.HasRetired, Is.EqualTo(native), "the old block waits");
        Assert.That(held.Value, Is.EqualTo(7), "the old block still reads");
        world.EndPass();
        Assert.That(world.Native.HasRetired, Is.False, "freed by the last pass's end");
        Assert.That(first.Get<NativeHp>().Value, Is.EqualTo(7));
    }

    [Test]
    public void AResizeOutsidePassesIsFreedByTheNextPassEndOrUpdate()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        using var world = new World();
        for (int i = 0; i < 1000; i++) world.CreateEntity(new NativeHp(i));
        Assert.That(world.Native.HasRetired, Is.True);
        world.Update();
        Assert.That(world.Native.HasRetired, Is.False);
    }

    [Test]
    public void TrimExcessFreesTheBlocksItLetsGoAtTheNextUpdate()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        using var world = new World();
        var entities = new Entity[100_000];
        world.CreateEntities(entities, new NativeHp(1), new NativePlace(1, 2));
        var lone = world.CreateEntity(new NativePlace(5, 6)); // a table of its own, emptied below: dropped by the trim
        lone.Destroy();
        for (int i = entities.Length - 1; i >= 100; i--) entities[i].Destroy();
        world.Update(); // nothing retired before the trim
        long before = world.Native.Bytes;
        world.TrimExcess();
        // The trim retires what it lets go (a free inside the call would cost mimalloc a look at each page); the next
        // update frees it.
        Assert.That(world.Native.HasRetired, Is.True, "the trim only retires");
        world.Update();
        Assert.That(world.Native.HasRetired, Is.False, "the next update frees them");
        Assert.That(before - world.Native.Bytes, Is.GreaterThanOrEqualTo(100_000L * (sizeof(int) + 2 * sizeof(float))), "the 100k-row blocks are freed");
        for (int i = 0; i < 100; i++) Assert.That(entities[i].Get<NativePlace>(), Is.EqualTo(new NativePlace(1, 2)));
    }

    [Test]
    public void ReserveAndTrimWithoutAnUpdateHoldOneTrimsBlocks()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = true;
        using var world = new World();
        world.CreateEntity(new NativeHp(1), new NativePlace(1, 2));
        world.Update();
        world.Reserve<NativeHp, NativePlace>(100_000);
        world.TrimExcess();
        long once = world.Native.Bytes;
        for (int i = 0; i < 20; i++)
        {
            world.Reserve<NativeHp, NativePlace>(100_000);
            world.TrimExcess(); // frees the previous trim's blocks, retires its own
        }

        Assert.That(world.Native.Bytes, Is.LessThanOrEqualTo(once), "retired blocks do not pile up between trims");
    }

    [Test]
    public void WorldsOnBlocksAndOnThePinnedHeapSaveAlike()
    {
        RequireMimalloc();
        var saves = new ArrayBufferWriter<byte>[2];
        for (int w = 0; w < 2; w++)
        {
            NativeBlocks.Enabled = w == 0;
            using var world = new World();
            for (int i = 0; i < 50_000; i++)
            {
                var entity = world.CreateEntity(new NativeHp(i), new NativePlace(i, -i));
                if (i % 3 == 0) entity.Set(new NativeFlag(1));
                if (i % 5 == 0) entity.Destroy();
            }

            var snapshot = world.Capture();
            foreach (var entity in world.Entities) entity.Get<NativeHp>() = new NativeHp(-1);
            world.Restore(snapshot);
            world.TrimExcess();
            saves[w] = new ArrayBufferWriter<byte>();
            world.Save(saves[w]);
        }

        Assert.That(saves[0].WrittenSpan.SequenceEqual(saves[1].WrittenSpan), Is.True);
    }

    /// <summary>Gen2 collections while <paramref name="worlds"/> worlds of <paramref name="rows"/> entities are created, filled and disposed.</summary>
    private static int Gen2During(int worlds, int rows)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var entities = new Entity[rows];
        int before = GC.CollectionCount(2);
        for (int w = 0; w < worlds; w++)
        {
            using var world = new World(new WorldOptions { InitialEntityCapacity = rows });
            world.Reserve<NativeHp, NativePlace>(rows);
            world.CreateEntities(entities, new NativeHp(1), new NativePlace(2, 3));
        }

        return GC.CollectionCount(2) - before;
    }

    [Test]
    public void CreatingWorldsOnBlocksStartsFewerGen2Collections()
    {
        RequireMimalloc();
        NativeBlocks.Enabled = false;
        Gen2During(1, 1_000_000); // warm both paths up
        int pinned = Gen2During(8, 1_000_000);
        NativeBlocks.Enabled = true;
        Gen2During(1, 1_000_000);
        int blocks = Gen2During(8, 1_000_000);
        TestContext.Out.WriteLine($"gen2 collections over 8 worlds of 1M entities: pinned {pinned}, blocks {blocks}");
        Assert.That(blocks, Is.LessThanOrEqualTo(pinned));
    }
}
