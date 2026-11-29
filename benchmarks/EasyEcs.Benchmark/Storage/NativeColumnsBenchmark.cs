using System;
using System.Numerics;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// C19 (docs/plans/designs/native-columns.md): a world's unmanaged arrays on the pinned object heap against native
/// memory. A world of <see cref="Rows"/> entities holds five such arrays (three columns of 4, 12 and 8 bytes, the 16-byte
/// entity records, the 8-byte entity rows: 48 bytes a row); each case allocates them, writes every byte once (the first
/// touch a creation pays) and lets them go, as a world created and disposed does. <c>Pinned</c> is the pinned heap (the
/// fallback where mimalloc does not load); <c>NativeMemory</c> the C runtime's allocator (glibc: it returns large blocks
/// to the kernel and faults them back); <c>Mimalloc</c> the allocator the core's columns use (its blocks stay resident
/// for the next world). <c>WorldCreate</c> is the whole operation (a world created with that capacity, the entities made
/// in bulk, disposed): its Gen2 column is what the change exists to lower.
/// </summary>
[MemoryDiagnoser, PageFaultDiagnoser]
public unsafe class NativeColumnsBenchmark
{
    [Params(100_000, 1_000_000, 4_000_000)] public int Rows;

    private static readonly int[] RowBytes = [4, 12, 8, 16, 8];
    private readonly byte[][] _pinned = new byte[5][];
    private readonly void*[] _native = new void*[5];
    private delegate* unmanaged<nuint, nuint, void*> _miMalloc;
    private delegate* unmanaged<void*, void> _miFree;

    [GlobalSetup]
    public void Setup()
    {
        // The library EasyEcs.Core copies beside the benchmark (tools/native/mimalloc.sh).
        if (!NativeLibrary.TryLoad("mimalloc", typeof(World).Assembly, null, out var library)) return;
        _miMalloc = (delegate* unmanaged<nuint, nuint, void*>)NativeLibrary.GetExport(library, "mi_malloc_aligned");
        _miFree = (delegate* unmanaged<void*, void>)NativeLibrary.GetExport(library, "mi_free");
    }

    [Benchmark(Baseline = true)]
    public long Pinned()
    {
        long sum = 0;
        for (int i = 0; i < RowBytes.Length; i++)
        {
            int bytes = Rows * RowBytes[i];
            var array = GC.AllocateUninitializedArray<byte>(bytes + 64, pinned: true);
            array.AsSpan().Fill(1);
            _pinned[i] = array;
            sum += array[bytes - 1];
        }

        Array.Clear(_pinned);
        return sum;
    }

    [Benchmark]
    public long NativeMemory() => Native(false);

    [Benchmark]
    public long Mimalloc() => _miMalloc == null ? 0 : Native(true);

    private long Native(bool mimalloc)
    {
        long sum = 0;
        for (int i = 0; i < RowBytes.Length; i++)
        {
            int bytes = Rows * RowBytes[i];
            var column = mimalloc ? _miMalloc((nuint)bytes, 64) : System.Runtime.InteropServices.NativeMemory.AlignedAlloc((nuint)bytes, 64);
            new Span<byte>(column, bytes).Fill(1);
            _native[i] = column;
            sum += ((byte*)column)[bytes - 1];
        }

        for (int i = 0; i < RowBytes.Length; i++)
        {
            if (mimalloc) _miFree(_native[i]);
            else System.Runtime.InteropServices.NativeMemory.AlignedFree(_native[i]);
            _native[i] = null;
        }

        return sum;
    }

    [Benchmark]
    public int WorldCreate()
    {
        using var world = new World(new WorldOptions { InitialEntityCapacity = Rows });
        world.Reserve<ColumnHp, ColumnPlace, ColumnDrift>(Rows);
        var entities = GC.AllocateUninitializedArray<Entity>(Rows);
        world.CreateEntities(entities, new ColumnHp(1), new ColumnPlace(Vector3.One), new ColumnDrift(2));
        return world.EntityCount;
    }

    public record struct ColumnHp(int Value) : IComponent;
    public record struct ColumnPlace(Vector3 Value) : IComponent;
    public record struct ColumnDrift(long Value) : IComponent;
}
