using EasyEcs;

namespace GameLoop;

// One system per kind of request. Each finds the player by client id and acts;
// [Consume] destroys the requests it visited when its pass ends: a request lives for one tick.

// Removes a player that left. It runs before JoinSystem, so a client that
// leaves and joins again in the same tick ends up joined.
[EcsSystem]
public ref struct LeaveSystem
{
    [ForEach, Consume]
    static void Leave(in LeaveRequest leave, ref Reduce<Stats> stats, World world)
    {
        if (world.ClientIndex.TryGet(leave.Client, out var player))
        {
            player.Destroy();
            stats.Value.Left++;
        }
    }
}

// Creates a player from the prefab. A second join of the same client is ignored.
[EcsSystem]
public ref struct JoinSystem
{
    [ForEach, Consume]
    static void Join(in JoinRequest join, ref Reduce<Stats> stats, World world)
    {
        bool alreadyJoined = world.ClientIndex.TryGet(join.Client, out _);
        if (!alreadyJoined)
        {
            // The prefab's components plus the client id, with the players spread out along
            // the X axis: given values land in the final table in one row copy.
            world.Instantiate(
                Player.Prefab,
                new Client(join.Client),
                new Position(join.Client * 10, 0));
            stats.Value.Joined++;
        }
    }
}

// Sets the velocity a client asked for.
[EcsSystem]
public ref struct MoveSystem
{
    [ForEach, Consume]
    static void Steer(in MoveRequest move, World world)
    {
        if (world.ClientIndex.TryGet(move.Client, out var player))
        {
            player.Velocity = new Velocity(move.X, move.Y);
        }
    }
}

// Fires a bullet from the player's position, in the direction the player moves.
[EcsSystem]
public ref struct FireSystem
{
    const float BulletSpeed = 4;

    [ForEach, Consume]
    static void Fire(in FireRequest fire, ref Reduce<Stats> stats, World world)
    {
        if (world.ClientIndex.TryGet(fire.Client, out var player))
        {
            Position from = player.Position;
            Velocity aim = player.Velocity;
            world.Instantiate(
                Bullet.Prefab,
                from,
                new Velocity(aim.X * BulletSpeed, aim.Y * BulletSpeed));
            stats.Value.Fired++;
        }
    }
}
