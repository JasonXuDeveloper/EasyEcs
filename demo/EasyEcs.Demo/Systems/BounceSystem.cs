using EasyEcs;

namespace EasyEcs.Demo;

// Turns sparks back at the walls and makes them flash: the hit is written as data (Flash),
// FadeSystem takes it from there.
[EcsSystem]
public ref struct BounceSystem
{
    [ForEach]
    static void Bounce(Entity spark, ref Position p, ref Velocity v, in Arena arena)
    {
        bool hit = false;
        if (p.X < 0 || p.X > arena.Width)
        {
            // Min and Max, not Clamp: Clamp throws on inverted bounds, and a method that may throw cannot also
            // leave SetFlash to the end of the pass, so it would run one spark at a time
            p.X = Math.Min(Math.Max(p.X, 0), arena.Width);
            v.X = -v.X;
            hit = true;
        }

        if (p.Y < 0 || p.Y > arena.Height)
        {
            p.Y = Math.Min(Math.Max(p.Y, 0), arena.Height);
            v.Y = -v.Y;
            hit = true;
        }

        if (hit)
        {
            spark.SetFlash(Units.FlashTime);
        }
    }
}
