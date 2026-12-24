using EasyEcs;

namespace EasyEcs.Demo;

// The kind of a spark: the components it starts with. The generator writes Spark.Prefab, which
// Instantiate copies; a burst passes each spark's own values, written in the same row copy.
[Prefab]
public partial struct Spark
{
    public Position Position;
    public Velocity Velocity;
    public Lifetime Lifetime = new(1, 1);
}

// The tuning of the demo, shared by the systems.
public static class Units
{
    // Seconds a spark glows after a wall hit.
    public const float FlashTime = 0.35f;

    // The speed of a fresh spark, as a fraction of the arena's shorter side per second. Drag slows
    // it down, so the color of a spark (by speed) tells how old it is.
    public const float BurstSpeed = 0.6f;

    // The share of its speed a spark loses per second, to drag.
    public const float Drag = 0.8f;

    // What a spark keeps of its speed over a step of `dt` seconds.
    public static float Keep(float dt) => MathF.Max(0, 1 - Drag * dt);

    // The emitters, spread evenly along their curve.
    public const int Emitters = 5;
}
