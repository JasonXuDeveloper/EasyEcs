using System;
using EasyEcs;
using EasyEcs.Native;
using EasyEcs.Native.Aot;

// The exports of 1.1: the movers query (spawn from arrays, runs of rows) and so Position's and Velocity's own functions,
// the Clock singleton's.
[assembly: ExportQuery<Position, Velocity>(Name = "movers")]
[assembly: ExportComponent<Clock>]

namespace EasyEcs.Native.Aot;

// The world smoke.c drives: entities move along x each update and one is spawned, the clock ticks; the Reap group
// destroys the ones that went 3 or further; the Fail group throws (its exception must come back to C as a status and a
// message).

public struct Position : IComponent
{
    public float X;
}

public struct Velocity : IComponent
{
    public float X;
}

public struct Clock : ISingletonComponent
{
    public long Ticks;
}

public struct Reap : ISystemGroup;

public struct Fail : ISystemGroup;

[EcsSystem]
public ref struct Move
{
    [ForEach]
    private static void Step(ref Position position, in Velocity velocity) => position.X += velocity.X;
}

[EcsSystem]
public ref struct Spawn
{
    private static void OnUpdate(World world) => world.CreateEntity(new Position(), new Velocity { X = 1 });
}

[EcsSystem]
public ref struct Tick
{
    private static void OnUpdate(World world) => world.GetOrAddClock().Ticks++;
}

[EcsSystem, UpdateInGroup<Reap>]
public ref struct Reaper
{
    [ForEach]
    private static void Far(Entity entity, in Position position)
    {
        if (position.X >= 3) entity.Destroy();
    }
}

[EcsSystem, UpdateInGroup<Fail>]
public ref struct Failing
{
    private static void OnUpdate() => throw new InvalidOperationException("the Fail group failed");
}

internal static class SmokeWorld
{
    // Private in a static class: the exports reach it through an UnsafeAccessor, which Native AOT must keep.
    [ExportWorld]
    private static World Create()
    {
        var world = new World();
        world.AddSystem<Move>();
        world.AddSystem<Spawn>();
        world.AddSystem<Tick>();
        world.AddSystem<Reaper>();
        world.AddSystem<Failing>();
        for (int i = 0; i < 4; i++) world.CreateEntity(new Position(), new Velocity { X = 1 });
        return world;
    }
}
