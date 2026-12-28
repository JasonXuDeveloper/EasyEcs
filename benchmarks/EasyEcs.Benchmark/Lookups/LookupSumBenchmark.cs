using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// A sum of other entities' component into the caller's variable by <c>ref</c>, which may lie in one of them
/// (<c>Lookup&lt;T&gt;.MayHold</c>, D191): a local, a field of another component (an address among the columns: the pass
/// searches the tables once enough of its rows ran) and a component the rows read (row by row through it). In a world of
/// two tables and of 1,000, over 10 rows, 1,000 and 100,000. <c>Gathered</c>: the vector loop <c>SimdMode.Require</c> asks for.
/// </summary>
[MemoryDiagnoser]
public partial class LookupSumBenchmark
{
    public record struct Prize(int V) : IComponent { public int V = V; }
    public record struct Hunts(EntityId At) : IComponent;
    public record struct Purse(int V) : IComponent { public int V = V; }
    public struct Mark<T> : IComponent;

    [Params(10, 1_000, 100_000)] public int Entities;
    [Params(2, 1_000)] public int Tables;

    private World _world;
    private Entity _first;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World(new WorldOptions { InitialEntityCapacity = Entities + Tables });
        _first = _world.CreateEntity(new Prize(1), new Purse(0));
        _world.Reserve<Prize>(Tables);
        for (int t = 2; t < Tables; t++) // a table per set of marks, each with a Prize
        {
            var entity = _world.CreateEntity(new Prize(t));
            if ((t & 1) != 0) entity.Set(new Mark<byte>());
            if ((t & 2) != 0) entity.Set(new Mark<sbyte>());
            if ((t & 4) != 0) entity.Set(new Mark<short>());
            if ((t & 8) != 0) entity.Set(new Mark<ushort>());
            if ((t & 16) != 0) entity.Set(new Mark<int>());
            if ((t & 32) != 0) entity.Set(new Mark<uint>());
            if ((t & 64) != 0) entity.Set(new Mark<long>());
            if ((t & 128) != 0) entity.Set(new Mark<ulong>());
            if ((t & 256) != 0) entity.Set(new Mark<float>());
            if ((t & 512) != 0) entity.Set(new Mark<double>());
        }
        _world.Reserve<Prize, Hunts>(Entities);
        var before = _first;
        for (int i = 0; i < Entities; i++) before = _world.CreateEntity(new Prize(i), new Hunts(before));
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark(Baseline = true)] public int Local() { int t = 0; Passes.Sum(_world, ref t); return t; }
    [Benchmark] public int Gathered() { int t = 0; Passes.Gathered(_world, ref t); return t; }
    [Benchmark] public int InAnotherComponent() { ref int t = ref _first.Get<Purse>().V; Passes.Sum(_world, ref t); return t; }
    [Benchmark] public int InTheRows() { ref int t = ref _first.Get<Prize>().V; Passes.Sum(_world, ref t); return t; }

    public static partial class Passes
    {
        [ForEach] public static void Sum(in Hunts hunts, Lookup<Prize> prizes, ref int t) { t += prizes[hunts.At].Value.V; }
        [ForEach(SimdMode = SimdMode.Require)] public static void Gathered(in Hunts hunts, Lookup<Prize> prizes, ref int t) { t += prizes[hunts.At].Value.V; }
    }
}
