using EasyEcs;

namespace Interop;

// One job each, no state of their own. They run in the order World.cs adds them: walk, burn, die, leak.

// Every monster walks one step: a vector loop over the position and velocity columns.
[EcsSystem]
public ref struct MoveSystem
{
    [ForEach]
    static void Move(ref Position position, in Velocity velocity)
    {
        position = new Position(position.X + velocity.X, position.Y + velocity.Y);
    }
}

// The tower burns the monsters in its range. Also a vector loop: the generator turns the condition into a mask.
[EcsSystem]
public ref struct BurnSystem
{
    [ForEach]
    static void Burn(in Position position, ref Health health, in Tower tower)
    {
        if (position.X < tower.Range) health.Value -= tower.Damage;
    }
}

// A monster with no health left dies, whatever took it. Still a vector loop: it counts the dead and marks them, and they
// are destroyed when the pass ends.
[EcsSystem]
public ref struct DeathSystem
{
    [ForEach]
    static void Die(Entity monster, in Health health, ref Reduce<Score> score)
    {
        if (health.Value > 0) return;
        score.Value.Killed++;
        monster.Destroy();
    }
}

// A monster that reaches the tower's position got through.
[EcsSystem]
public ref struct LeakSystem
{
    [ForEach]
    static void Leak(Entity monster, in Position position, ref Reduce<Score> score)
    {
        if (position.X > 0) return;
        score.Value.Leaked++;
        monster.Destroy();
    }
}
