using EasyEcs;

namespace Interop;

// The components cross into the host as their bytes: plain fields, no references, no [StructLayout]. The build writes a
// C, Rust, Go and Node form of each one the world exports (World.cs).

// Where a monster is: the tower stands at x = 0.
public record struct Position(float X, float Y) : IComponent;

// How far it walks in one tick.
public record struct Velocity(float X, float Y) : IComponent;

public record struct Health(int Value) : IComponent;

// The one tower: it burns every monster closer than Range, every tick. The host may change it.
public record struct Tower(float Range, int Damage) : ISingletonComponent;

// How the wave ended so far. The host reads it. [Sum] makes it a reduction (the generator writes how two partial counts
// add up) and [Accumulate] makes each tick add to the total. Fields: a vector loop folds its lanes into fields.
[Accumulate, Sum]
public partial struct Score : ISingletonComponent
{
    public int Killed;
    public int Leaked;
}
