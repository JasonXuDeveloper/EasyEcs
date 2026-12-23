using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// A sleeping field whose tiles come and go (the chunks around walking players): each update destroys
/// <see cref="Moved"/> plates of a torus of still Life and creates new ones in their places, then runs the stepping
/// pass. The new plates and those around them step once, the others sleep: what is left is what the pass does to find
/// the tiles that joined or left. <c>Still</c>: the same field with none.
/// </summary>
[MemoryDiagnoser]
public class TileJoinBenchmark
{
    [Params(1, 4)] public int Threads;

    [Params(Plot.Default, 256)] public int Side;

    private const int Moved = 4;

    private World _still, _moving;
    private Entity[] _plates;
    private int _next;

    [GlobalSetup]
    public void Setup()
    {
        Plot.Side = Side;
        _still = Field();
        _moving = Field();
        _plates = new Entity[Side * Side];
        foreach (var plate in _moving.Read<LifePlot>()) _plates[plate.LifePlot.Pos.Z * Side + plate.LifePlot.Pos.X] = plate.Entity;
        for (int i = 0; i < 100; i++)
        {
            Still();
            JoinAndLeave();
        }
    }

    private World Field()
    {
        var world = new World(new WorldOptions { MaxDegreeOfParallelism = Threads });
        world.Reserve<LifePlot>(Side * Side + Moved);
        for (int n = 0; n < Side * Side; n++) Plate(world, n);
        world.AddSystem<TileSystems.PingLifeSystem>();
        return world;
    }

    private Entity Plate(World world, int n)
    {
        var plate = world.CreateEntity(new LifePlot(new Plot(n % Side, n / Side)));
        plate.GetOrAdd<DynamicBuffer<Seed>>().SetCount(256);
        return plate;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _still.Dispose();
        _moving.Dispose();
    }

    [Benchmark(Baseline = true)] public void Still() => _still.Update();

    [Benchmark]
    public void JoinAndLeave()
    {
        for (int i = 0; i < Moved; i++)
        {
            _next = (_next + 997) % _plates.Length; // far apart: 997 is prime
            _plates[_next].Destroy();
            _plates[_next] = Plate(_moving, _next);
        }

        _moving.Update();
    }
}
