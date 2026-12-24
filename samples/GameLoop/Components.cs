using System.Buffers;
using EasyEcs;
using GameLoop.Host;

namespace GameLoop;

// ---- Requests: input as data ----
// ReceiveInputSystem turns each client message into an entity holding one of these.
// The request systems handle them and destroy them in the same tick.

public record struct JoinRequest(int Client) : IComponent;

public record struct MoveRequest(int Client, float X, float Y) : IComponent;

public record struct FireRequest(int Client) : IComponent;

public record struct LeaveRequest(int Client) : IComponent;

// ---- Simulation state ----

// A connected player. [UniqueKey]: a client id names one player, which world.ClientIndex finds (a second player with
// the same id would throw).
public partial record struct Client([UniqueKey] int Id) : IComponent;

// ITracked records every write, so replication can visit only the entities that moved.
public record struct Position(float X, float Y) : IComponent, ITracked;

public record struct Velocity(float X, float Y) : IComponent;

// How many ticks a bullet has left before it disappears.
public record struct Lifetime(int Ticks) : IComponent;

// ---- Kinds: what players and bullets start with ----
// A [Prefab] struct names a kind's components and their starting values; the generator writes Player.Prefab and
// Bullet.Prefab, which world.Instantiate copies.

[Prefab]
public partial struct Player
{
    public Position Position;
    public Velocity Velocity;
}

[Prefab]
public partial struct Bullet
{
    public Position Position;
    public Velocity Velocity;
    public Lifetime Lifetime = new(Simulation.TicksPerSecond); // one second
}

// ---- Singletons: one value per world ----

// The fixed time step and the number of ticks simulated so far.
public record struct Simulation(float DeltaTime, long Tick) : ISingletonComponent
{
    public const int TicksPerSecond = 30;
}

// The messages the network thread hands over (the host's mailbox: a connection, never saved).
[NotSaved]
public record struct Inbox(Mailbox<ClientMessage> Messages) : ISingletonComponent;

// Replicated positions waiting to be sent, and how many updates they hold (a send buffer, never saved).
[NotSaved]
public record struct Outbox(ArrayBufferWriter<byte> Bytes, int Updates) : ISingletonComponent;

// Counters the host prints when it stops. [Accumulate] makes each pass that counts into it (a ref Reduce<Stats>) add
// its result to the total when the pass ends; [Sum] combines every field by addition.
[Accumulate, Sum]
public partial record struct Stats : ISingletonComponent
{
    public long Received, Joined, Left, Fired, Replicated, SentBytes;
}

// ---- System groups: when systems run ----
// Systems without a group run on world.Update(), the fixed simulation tick.
// Systems in these groups run only when the host calls world.Update<TGroup>().

public struct InputGroup : ISystemGroup;

public struct ReplicationGroup : ISystemGroup;
