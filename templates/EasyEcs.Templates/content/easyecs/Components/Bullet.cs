using EasyEcs;

namespace EasyEcsApp;

// What every bullet starts with. A [Prefab] struct names the components of a kind of entity and their starting
// values; the generator writes Bullet.Prefab, which world.Instantiate copies.
[Prefab]
public partial struct Bullet
{
    public Position Position;
    public Velocity Velocity = new(10, 0);
    public Lifetime Lifetime = new(3 * Clock.TicksPerSecond); // three seconds
}
