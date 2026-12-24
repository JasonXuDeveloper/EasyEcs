using System.Buffers;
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
        // The whole wave in one call: one pass through the structural gate and at most one table growth. The
        // handles land in a pooled array (an Entity holds its world, so it cannot live on the stack).
        int wave = world.Spawner.Wave;
        var handles = ArrayPool<Entity>.Shared.Rent(wave);
        world.Instantiate(Bullet.Prefab, handles.AsSpan(0, wave));
        ArrayPool<Entity>.Shared.Return(handles);
    }
}
