using EasyEcs;

namespace EasyEcsApp;

// Spawns a wave of bullets every second.
// The game's rules live in systems like this one, never in Program.cs.
// [UpdateInterval] runs the system on one update in every second's worth of ticks; Phase = 1 makes the first of
// them the first update.
[EcsSystem, UpdateInterval(Clock.TicksPerSecond, Phase = 1)]
public ref struct SpawnSystem
{
    static void OnUpdate(World world)
    {
        // The whole wave in one call: one pass through the structural gate and at most one table growth. Nothing
        // here needs the bullets' handles, so none are written.
        world.Instantiate(Bullet.Prefab, world.Spawner.Wave);
    }
}
