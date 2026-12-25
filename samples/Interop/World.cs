using EasyEcs;
using EasyEcs.Native;
using Interop;

// What the host can see, and nothing else: the monsters (spawned from arrays and handed out as runs of the world's own
// rows, with get and set functions for each of their components) and the two singletons.
[assembly: ExportQuery<Position, Velocity, Health>(Name = "monsters")]
[assembly: ExportComponent<Tower>]
[assembly: ExportComponent<Score>]

namespace Interop;

internal static class Game
{
    // The method behind easyecs_world_create: one call, one world.
    [ExportWorld]
    static World Create()
    {
        var world = new World();
        world.AddSingleton<Tower>() = new Tower(Range: 12, Damage: 3);
        world.AddSingleton<Score>();
        world.AddSystem<MoveSystem>();
        world.AddSystem<BurnSystem>();
        world.AddSystem<DeathSystem>();
        world.AddSystem<LeakSystem>();
        return world;
    }
}
