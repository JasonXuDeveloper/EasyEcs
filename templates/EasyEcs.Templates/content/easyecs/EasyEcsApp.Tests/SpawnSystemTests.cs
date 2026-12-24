using EasyEcs;
using NUnit.Framework;

namespace EasyEcsApp.Tests;

// A system is tested through a world of its own: the singletons and entities it needs,
// one update, then assertions on the data it left.
public class SpawnSystemTests
{
    [Test]
    public void SpawnsAWaveOnTheFirstUpdate()
    {
        using var world = new World();
        world.SetSpawner(Wave: 3);
        world.AddSystem<SpawnSystem>();

        world.Update();

        Assert.That(world.Count<Lifetime>(), Is.EqualTo(3));
    }

    [Test]
    public void SpawnsTheNextWaveASecondLater()
    {
        using var world = new World();
        world.SetSpawner(Wave: 3);
        world.AddSystem<SpawnSystem>();

        for (int i = 0; i < Clock.TicksPerSecond; i++)
        {
            world.Update();
        }

        Assert.That(world.Count<Lifetime>(), Is.EqualTo(3), "nothing between waves");
        world.Update();

        Assert.That(world.Count<Lifetime>(), Is.EqualTo(6));
    }
}
