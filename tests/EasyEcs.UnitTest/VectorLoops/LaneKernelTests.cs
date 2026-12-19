using System;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public record struct Rise(float Value) : IComponent;
public record struct Lift(float Value) : IComponent;
public record struct Tock(int Value) : IComponent;
public record struct Tick(int Value) : IComponent;
public record struct Glide2(float X, float Y) : IComponent;
public record struct Push2(float X, float Y) : IComponent;
public record struct Glide3(float X, float Y, float Z) : IComponent;
public record struct Push3(float X, float Y, float Z) : IComponent;
public record struct Sag(float Value) : ISingletonComponent;
public record struct Gait(int Value) : ISingletonComponent;

/// <summary>Flat jobs (SystemGenerator.LaneStepOf): each one walk over Core's lane kernel, uniforms broadcast before its loop
/// (Step and Ease: the ones of ++ and -- as a constant of the step).</summary>
[EcsSystem]
public ref struct LaneKernelSystem
{
    [ForEach] static void Climb(ref Rise r, in Lift l) => r.Value += l.Value * 0.25f - 1f;
    [ForEach] static void Ratio(ref Rise r, in Lift l) => r.Value = -(r.Value / (l.Value + 2f));
    [ForEach] static void Count(ref Tock t, in Tick k) => t.Value = (t.Value * 3 + k.Value ^ 5) & ~k.Value | 6;
    [ForEach] static void Slide(ref Glide2 p, in Push2 v) => p = new Glide2(p.X + v.X * 0.5f, p.Y + v.Y * 0.5f);
    [ForEach] static void Drift(ref Glide3 p, in Push3 v) { p.X -= v.X; p.Y -= v.Y; p.Z -= v.Z; }
    [ForEach] static void Fall(ref Rise r, in Lift l, in Sag g) => r.Value += (l.Value - g.Value) * g.Value + 0.5f;
    [ForEach] static void Pace(ref Tock t, in Tick k, in Gait s) => t.Value = t.Value * s.Value + (k.Value ^ s.Value);
    [ForEach] static void Sink(ref Glide2 p, in Push2 v, in Sag g) => p = new Glide2(p.X - v.X * g.Value, p.Y - v.Y * g.Value);
    [ForEach] static void Step(ref Tock t, in Tick k) { t.Value++; t.Value += k.Value; }
    [ForEach] static void Ease(ref Rise r, in Lift l) { r.Value--; r.Value *= l.Value; }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneKernelRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Climb(ref Rise r, in Lift l) => r.Value += l.Value * 0.25f - 1f;
    [ForEach(SimdMode = SimdMode.Off)] static void Ratio(ref Rise r, in Lift l) => r.Value = -(r.Value / (l.Value + 2f));
    [ForEach(SimdMode = SimdMode.Off)] static void Count(ref Tock t, in Tick k) => t.Value = (t.Value * 3 + k.Value ^ 5) & ~k.Value | 6;
    [ForEach(SimdMode = SimdMode.Off)] static void Slide(ref Glide2 p, in Push2 v) => p = new Glide2(p.X + v.X * 0.5f, p.Y + v.Y * 0.5f);
    [ForEach(SimdMode = SimdMode.Off)] static void Drift(ref Glide3 p, in Push3 v) { p.X -= v.X; p.Y -= v.Y; p.Z -= v.Z; }
    [ForEach(SimdMode = SimdMode.Off)] static void Fall(ref Rise r, in Lift l, in Sag g) => r.Value += (l.Value - g.Value) * g.Value + 0.5f;
    [ForEach(SimdMode = SimdMode.Off)] static void Pace(ref Tock t, in Tick k, in Gait s) => t.Value = t.Value * s.Value + (k.Value ^ s.Value);
    [ForEach(SimdMode = SimdMode.Off)] static void Sink(ref Glide2 p, in Push2 v, in Sag g) => p = new Glide2(p.X - v.X * g.Value, p.Y - v.Y * g.Value);
    [ForEach(SimdMode = SimdMode.Off)] static void Step(ref Tock t, in Tick k) { t.Value++; t.Value += k.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Ease(ref Rise r, in Lift l) { r.Value--; r.Value *= l.Value; }
}

/// <summary>A reduction of int lanes: a count, a sum under a condition, the lowest and the highest.</summary>
public partial struct LaneTally : ISingletonComponent
{
    [Sum] public int Count;
    [Sum] public int Even;
    [Min] public int Low;
    [Max] public int High;
}

/// <summary>A sum of int lanes into a long: the lanes widened into two accumulators of long lanes.</summary>
public partial struct LaneWealth : ISingletonComponent
{
    [Sum] public long Total;
}

/// <summary>A singleton's running totals: a long sum of int lanes and a count, folded into its fields after each width.</summary>
public struct LaneBank : ISingletonComponent { public long Total; public int Count; }

/// <summary>Reductions (SystemGenerator.LaneStepOf): each one walk, its accumulators before its loop, folded after it.</summary>
[EcsSystem]
public ref struct LaneReduceSystem
{
    [ForEach] static void Tally(in Tick k, ref Reduce<LaneTally> tally)
    {
        tally.Value.Count++;
        if ((k.Value & 1) == 0) tally.Value.Even += k.Value;
        tally.Value.Low = Math.Min(tally.Value.Low, k.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }

    [ForEach] static void Wealth(in Tock t, ref Reduce<LaneWealth> wealth) => wealth.Value.Total += t.Value;
#pragma warning disable EECS086 // running totals of a ref singleton in the lane kernel: the form under test
    [ForEach] static void Bank(in Tock t, in Tick k, ref LaneBank bank) { bank.Total += t.Value; bank.Count += k.Value; }
#pragma warning restore EECS086
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneReduceRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Tally(in Tick k, ref Reduce<LaneTally> tally)
    {
        tally.Value.Count++;
        if ((k.Value & 1) == 0) tally.Value.Even += k.Value;
        tally.Value.Low = Math.Min(tally.Value.Low, k.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }

    [ForEach(SimdMode = SimdMode.Off)] static void Wealth(in Tock t, ref Reduce<LaneWealth> wealth) => wealth.Value.Total += t.Value;
#pragma warning disable EECS086 // running totals of a ref singleton in the lane kernel: the form under test
    [ForEach(SimdMode = SimdMode.Off)] static void Bank(in Tock t, in Tick k, ref LaneBank bank) { bank.Total += t.Value; bank.Count += k.Value; }
#pragma warning restore EECS086
}

/// <summary>The extremes of a float column: a Min and a Max of floats, the same in any order.</summary>
public partial struct LaneSpread : ISingletonComponent
{
    [Min] public float Low;
    [Max] public float High;
}

/// <summary>A float sum (FloatMode.Fast): its lanes add the rows in the emitted loops' order.</summary>
public partial struct LaneEnergy : ISingletonComponent
{
    [Sum] public float Total;
}

/// <summary>Float reductions (SystemGenerator.LaneStepOf): their chains paired in the walk as in the emitted loops.</summary>
[EcsSystem]
public ref struct LaneFloatReduceSystem
{
    [ForEach] static void Spread(in Rise r, ref Reduce<LaneSpread> spread)
    {
        spread.Value.Low = MathF.Min(spread.Value.Low, r.Value);
        spread.Value.High = MathF.Max(spread.Value.High, r.Value);
    }

    [ForEach(FloatMode = FloatMode.Fast)]
    static void Energy(in Rise r, in Lift l, ref Reduce<LaneEnergy> energy) => energy.Value.Total += r.Value * l.Value * l.Value;
}

/// <summary>The Min and Max row by row (SimdMode.Off); the sum's order is the emitted loops' (<see cref="LaneKernelTests"/>).</summary>
[EcsSystem]
public ref struct LaneFloatReduceRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Spread(in Rise r, ref Reduce<LaneSpread> spread)
    {
        spread.Value.Low = MathF.Min(spread.Value.Low, r.Value);
        spread.Value.High = MathF.Max(spread.Value.High, r.Value);
    }
}

/// <summary>The row with the lowest int key ([MinBy]): a tie keeps the earlier row.</summary>
public partial record struct LaneLeast(EntityId Holder, [MinBy] int Score) : ISingletonComponent;

#pragma warning disable EECS017 // the holder as an Entity: the kept row's other form (the fold reads the run's entity itself)
/// <summary>The row with the highest float key ([MaxBy]), held as its Entity: a NaN never replaces another.</summary>
public partial struct LaneHeaviest : ISingletonComponent
{
    public Entity Holder;
    [MaxBy] public float Weight;
}
#pragma warning restore EECS017

/// <summary>The row nearest a point of the run ([MinBy] of a float distance over a component of two fields).</summary>
public partial record struct LaneNearest(EntityId Holder, [MinBy] float Distance) : ISingletonComponent;

/// <summary>
/// The row whose first field of two reaches farthest ([MaxBy] of a float key read from a component of two fields, the
/// other unread: the battle server's FindWeakest's form, Health's Value beside its Max).
/// </summary>
public partial record struct LaneFarthest(EntityId Holder, [MaxBy] float Reach) : ISingletonComponent;

/// <summary>Kept rows (SystemGenerator.LaneStepOf): per lane the best key and its row, folded after the walk's loop.</summary>
[EcsSystem]
public ref struct LaneKeptSystem
{
    [ForEach] static void Least(Entity e, in Tick k, ref Reduce<LaneLeast> least)
    {
        if (k.Value < least.Value.Score) least.Value = new LaneLeast(e.Id, k.Value);
    }

    [ForEach] static void Heaviest(Entity e, in Rise r, ref Reduce<LaneHeaviest> heaviest)
    {
        if (heaviest.Value.Weight < r.Value) heaviest.Value = new LaneHeaviest { Holder = e, Weight = r.Value };
    }

    [ForEach] static void Nearest(Entity e, in Glide2 p, in Sag at, ref Reduce<LaneNearest> nearest)
    {
        float dx = p.X - at.Value, dy = p.Y + at.Value, distance = dx * dx + dy * dy;
        if (distance < nearest.Value.Distance) nearest.Value = new LaneNearest(e.Id, distance);
    }

    [ForEach] static void Farthest(Entity e, in Push2 v, ref Reduce<LaneFarthest> farthest)
    {
        if (farthest.Value.Reach < v.X) farthest.Value = new LaneFarthest(e.Id, v.X);
    }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneKeptRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Least(Entity e, in Tick k, ref Reduce<LaneLeast> least)
    {
        if (k.Value < least.Value.Score) least.Value = new LaneLeast(e.Id, k.Value);
    }

    [ForEach(SimdMode = SimdMode.Off)] static void Heaviest(Entity e, in Rise r, ref Reduce<LaneHeaviest> heaviest)
    {
        if (heaviest.Value.Weight < r.Value) heaviest.Value = new LaneHeaviest { Holder = e, Weight = r.Value };
    }

    [ForEach(SimdMode = SimdMode.Off)] static void Nearest(Entity e, in Glide2 p, in Sag at, ref Reduce<LaneNearest> nearest)
    {
        float dx = p.X - at.Value, dy = p.Y + at.Value, distance = dx * dx + dy * dy;
        if (distance < nearest.Value.Distance) nearest.Value = new LaneNearest(e.Id, distance);
    }

    [ForEach(SimdMode = SimdMode.Off)] static void Farthest(Entity e, in Push2 v, ref Reduce<LaneFarthest> farthest)
    {
        if (farthest.Value.Reach < v.X) farthest.Value = new LaneFarthest(e.Id, v.X);
    }
}

/// <summary>[ForEach] methods outside systems taking a value: the uniform read through the value's local of the setup.</summary>
public static class LaneKernelPasses
{
    [ForEach] static void Scale(ref Rise r, in Lift l, float by) => r.Value = r.Value * by + l.Value;
    [ForEach] static void Raise(ref Tock t, in Tick k, int by) => t.Value += k.Value * by + 1;
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
public static class LaneKernelPassRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Scale(ref Rise r, in Lift l, float by) => r.Value = r.Value * by + l.Value;
    [ForEach(SimdMode = SimdMode.Off)] static void Raise(ref Tock t, in Tick k, int by) => t.Value += k.Value * by + 1;
}

/// <summary>A count of the rows over a bound (a comparison's lanes subtracted from the accumulator).</summary>
public partial struct LaneHot : ISingletonComponent
{
    [Sum] public int Hot;
}

/// <summary>A sum under a comparison (the masked add, AddWhereGreaterThan).</summary>
public partial struct LanePositive : ISingletonComponent
{
    [Sum] public int Sum;
}

/// <summary>
/// Selects under one comparison (SystemGenerator.Compared): each as the fused member, a mask used twice computed again
/// at each use, an operand written before the mask's last use copied first; Min / Max against a literal and of two
/// vectors, a square root, a count of a comparison in a reduction.
/// </summary>
[EcsSystem]
public ref struct LaneSelectSystem
{
    [ForEach] static void Cooldown(ref Tock t) => t.Value = t.Value > 0 ? t.Value - 1 : 30;
    [ForEach] static void Cap(ref Rise r, in Lift l) => r.Value = r.Value > 100f ? 100f : r.Value + l.Value * 0.125f;
    [ForEach] static void Floor(ref Rise r) { if (r.Value < -5f) r.Value = -5f; }
    [ForEach] static void Bound(ref Rise r, in Lift l) => r.Value = Math.Max(Math.Min(r.Value + l.Value - 0.25f, 10f), -10f);
    [ForEach] static void Clamp(ref Rise r, in Lift l) => r.Value = Math.Min(Math.Max(r.Value, -l.Value), l.Value);
    [ForEach] static void Root(ref Rise r) => r.Value = MathF.Sqrt(r.Value * r.Value + 1f) * 0.5f;
    [ForEach] static void Copy(ref Tock t, in Tick k) { if (t.Value != k.Value) t.Value = k.Value; }
    [ForEach] static void Expire(ref Tock t, ref Rise r)
    {
        t.Value--;
        if (t.Value <= 0) { t.Value = 3; r.Value *= 0.5f; }
    }
    [ForEach] static void Respawn(ref Tock t, ref Rise r)
    {
        if (t.Value <= 0) { t.Value = 100; r.Value += 1f; }
    }
    [ForEach] static void Same(ref Rise r, in Lift l) { if (r.Value == l.Value) r.Value = 0f; }
    [ForEach] static void Cycle(ref Rise r, in Lift l, ref Reduce<LaneHot> hot)
    {
        if (r.Value > 50f) { r.Value -= 100f + l.Value; hot.Value.Hot++; }
        else r.Value += 30f;
    }
    [ForEach] static void Positive(in Tick k, ref Reduce<LanePositive> positive) { if (k.Value > 0) positive.Value.Sum += k.Value; }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneSelectRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Cooldown(ref Tock t) => t.Value = t.Value > 0 ? t.Value - 1 : 30;
    [ForEach(SimdMode = SimdMode.Off)] static void Cap(ref Rise r, in Lift l) => r.Value = r.Value > 100f ? 100f : r.Value + l.Value * 0.125f;
    [ForEach(SimdMode = SimdMode.Off)] static void Floor(ref Rise r) { if (r.Value < -5f) r.Value = -5f; }
    [ForEach(SimdMode = SimdMode.Off)] static void Bound(ref Rise r, in Lift l) => r.Value = Math.Max(Math.Min(r.Value + l.Value - 0.25f, 10f), -10f);
    [ForEach(SimdMode = SimdMode.Off)] static void Clamp(ref Rise r, in Lift l) => r.Value = Math.Min(Math.Max(r.Value, -l.Value), l.Value);
    [ForEach(SimdMode = SimdMode.Off)] static void Root(ref Rise r) => r.Value = MathF.Sqrt(r.Value * r.Value + 1f) * 0.5f;
    [ForEach(SimdMode = SimdMode.Off)] static void Copy(ref Tock t, in Tick k) { if (t.Value != k.Value) t.Value = k.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Expire(ref Tock t, ref Rise r)
    {
        t.Value--;
        if (t.Value <= 0) { t.Value = 3; r.Value *= 0.5f; }
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Respawn(ref Tock t, ref Rise r)
    {
        if (t.Value <= 0) { t.Value = 100; r.Value += 1f; }
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Same(ref Rise r, in Lift l) { if (r.Value == l.Value) r.Value = 0f; }
    [ForEach(SimdMode = SimdMode.Off)] static void Cycle(ref Rise r, in Lift l, ref Reduce<LaneHot> hot)
    {
        if (r.Value > 50f) { r.Value -= 100f + l.Value; hot.Value.Hot++; }
        else r.Value += 30f;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Positive(in Tick k, ref Reduce<LanePositive> positive) { if (k.Value > 0) positive.Value.Sum += k.Value; }
}

/// <summary>A count into a long under a comparison: a counter of the passing lanes per vector (Kernel.Counted).</summary>
public partial struct LaneHits : ISingletonComponent
{
    [Sum] public long Hits;
}

/// <summary>
/// Reductions over masked words of several tables (shape 31: their lanes carried from word to word, folded once per
/// table or chunk by the runner's FoldWords), serial and parallel: ints, a long of int lanes, a count, float Min / Max.
/// </summary>
[EcsSystem]
public ref struct LaneWordsSystem
{
    [ForEach] static void Tally(in Tick k, ref Reduce<LaneTally> tally)
    {
        tally.Value.Count++;
        if ((k.Value & 1) == 0) tally.Value.Even += k.Value;
        tally.Value.Low = Math.Min(tally.Value.Low, k.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }

    [ForEach] static void Spread(in Rise r, ref Reduce<LaneSpread> spread)
    {
        spread.Value.Low = MathF.Min(spread.Value.Low, r.Value);
        spread.Value.High = MathF.Max(spread.Value.High, r.Value);
    }

    [ForEach(Parallel = true)] static void Wealth(in Tock t, ref Reduce<LaneWealth> wealth) => wealth.Value.Total += t.Value;
    [ForEach(Parallel = true)] static void Hits(in Tick k, ref Reduce<LaneHits> hits) { if (k.Value > 10) hits.Value.Hits++; }
}

/// <summary>A reduction fused with a method before it over the same rows: the fused walk folds its member's carried lanes.</summary>
[EcsSystem]
public ref struct LaneFusedWordsSystem
{
    [ForEach] static void Grow(ref Tick k) => k.Value = k.Value > 90 ? -90 : k.Value + 3;
    [ForEach] static void Tally(in Tick k, ref Reduce<LaneTally> tally)
    {
        tally.Value.Count++;
        if ((k.Value & 1) == 0) tally.Value.Even += k.Value;
        tally.Value.Low = Math.Min(tally.Value.Low, k.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneFusedWordsRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Grow(ref Tick k) => k.Value = k.Value > 90 ? -90 : k.Value + 3;
    [ForEach(SimdMode = SimdMode.Off)] static void Tally(in Tick k, ref Reduce<LaneTally> tally)
    {
        tally.Value.Count++;
        if ((k.Value & 1) == 0) tally.Value.Even += k.Value;
        tally.Value.Low = Math.Min(tally.Value.Low, k.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }
}

/// <summary>A sum and a Max whose vector sends a lane that throws to the method (Math.Clamp with its bounds crossed): a pass that throws.</summary>
[EcsSystem]
public ref struct LaneClampedSystem
{
    [ForEach] static void Clamped(in Tick k, in Tock t, ref Reduce<LaneTally> tally)
    {
        tally.Value.Even += Math.Clamp(k.Value, 0, t.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }
}

/// <summary>The same method row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneClampedRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Clamped(in Tick k, in Tock t, ref Reduce<LaneTally> tally)
    {
        tally.Value.Even += Math.Clamp(k.Value, 0, t.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneWordsRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Tally(in Tick k, ref Reduce<LaneTally> tally)
    {
        tally.Value.Count++;
        if ((k.Value & 1) == 0) tally.Value.Even += k.Value;
        tally.Value.Low = Math.Min(tally.Value.Low, k.Value);
        tally.Value.High = Math.Max(tally.Value.High, k.Value);
    }

    [ForEach(SimdMode = SimdMode.Off)] static void Spread(in Rise r, ref Reduce<LaneSpread> spread)
    {
        spread.Value.Low = MathF.Min(spread.Value.Low, r.Value);
        spread.Value.High = MathF.Max(spread.Value.High, r.Value);
    }

    [ForEach(SimdMode = SimdMode.Off)] static void Wealth(in Tock t, ref Reduce<LaneWealth> wealth) => wealth.Value.Total += t.Value;
    [ForEach(SimdMode = SimdMode.Off)] static void Hits(in Tick k, ref Reduce<LaneHits> hits) { if (k.Value > 10) hits.Value.Hits++; }
}

public record struct Spur(float Value) : IComponent;
public record struct Notch(int Value) : IComponent;
public struct LaneMark : IComponent;

/// <summary>
/// Selects under masks combined (SystemGenerator.SelectTrees: a tree of selects under one comparison each) and under a
/// Maybe&lt;T&gt;'s presence (the fused members over the vector's presence bits): an | of two float comparisons, bool locals
/// joined by &amp;&amp;, || and ! around a clamp, a switch expression with a guard and a switch statement over an int,
/// a float and an int Maybe and a tag's; selects against +0 bits under masks combined, of floats and ints, and against
/// -0f (shape 14).
/// </summary>
[EcsSystem]
public ref struct LaneMaskSystem
{
    [ForEach] static void Bounce(ref Rise r, in Lift l) { if (l.Value < -1f || l.Value > 1f) r.Value = -r.Value; }
    [ForEach] static void Gate(ref Rise r, in Lift l, in Tick k)
    {
        bool fast = l.Value > 2 || l.Value < -2;
        bool heavy = k.Value > 25;
        if (fast && !heavy) r.Value = Math.Clamp(r.Value, -5f, 5f);
        else if (!fast || r.Value is > 50 and < 100) r.Value = MathF.Max(r.Value - 1, -50);
    }
    [ForEach] static void Grade(ref Tock t, in Tick k, ref Rise r)
    {
        r.Value = k.Value switch
        {
            < -50 => r.Value * 0.5f,
            < 0 when r.Value > 0 => -r.Value,
            > 50 => r.Value + 1f,
            _ => 3f,
        };
        switch (k.Value & 3)
        {
            case 0: t.Value += 2; break;
            case 1 or 2: t.Value -= k.Value; break;
            default: t.Value ^= 1; break;
        }
    }
    [ForEach] static void Optional(ref Rise r, in Lift l, ReadOnlyMaybe<Spur> s)
    {
        if (s.HasValue) r.Value += l.Value * 0.25f / MathF.Max(s.Value.Value, 0.5f);
        else r.Value += l.Value * 0.25f;
    }
    [ForEach] static void Regen(ref Tock t, ReadOnlyMaybe<Notch> n) => t.Value += n.HasValue ? 1 + n.Value.Value : 1;
    [ForEach, With<Tick>] static void Marked(ref Tock t, ReadOnlyMaybe<LaneMark> m) { if (m.HasValue) t.Value++; }
    // selects against +0 bits (shape 14): the mask's and-not of the value, its and; -0f keeps its select (its sign bit)
    [ForEach] static void Snuff(ref Rise r, in Lift l) { if (l.Value < -3f || l.Value > 3f) r.Value = 0f; }
    [ForEach] static void Hold(ref Rise r, in Lift l) => r.Value = l.Value < -2f || l.Value > 2f ? r.Value : 0;
    [ForEach] static void Chill(ref Rise r, in Lift l) { if (l.Value < -4f || l.Value > 4f) r.Value = -0f; }
    [ForEach] static void Drop(ref Tock t, in Tick k) { if (k.Value > 25 || k.Value < -25) t.Value = 0; }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneMaskRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Bounce(ref Rise r, in Lift l) { if (l.Value < -1f || l.Value > 1f) r.Value = -r.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Gate(ref Rise r, in Lift l, in Tick k)
    {
        bool fast = l.Value > 2 || l.Value < -2;
        bool heavy = k.Value > 25;
        if (fast && !heavy) r.Value = Math.Clamp(r.Value, -5f, 5f);
        else if (!fast || r.Value is > 50 and < 100) r.Value = MathF.Max(r.Value - 1, -50);
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Grade(ref Tock t, in Tick k, ref Rise r)
    {
        r.Value = k.Value switch
        {
            < -50 => r.Value * 0.5f,
            < 0 when r.Value > 0 => -r.Value,
            > 50 => r.Value + 1f,
            _ => 3f,
        };
        switch (k.Value & 3)
        {
            case 0: t.Value += 2; break;
            case 1 or 2: t.Value -= k.Value; break;
            default: t.Value ^= 1; break;
        }
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Optional(ref Rise r, in Lift l, ReadOnlyMaybe<Spur> s)
    {
        if (s.HasValue) r.Value += l.Value * 0.25f / MathF.Max(s.Value.Value, 0.5f);
        else r.Value += l.Value * 0.25f;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Regen(ref Tock t, ReadOnlyMaybe<Notch> n) => t.Value += n.HasValue ? 1 + n.Value.Value : 1;
    [ForEach(SimdMode = SimdMode.Off), With<Tick>] static void Marked(ref Tock t, ReadOnlyMaybe<LaneMark> m) { if (m.HasValue) t.Value++; }
    [ForEach(SimdMode = SimdMode.Off)] static void Snuff(ref Rise r, in Lift l) { if (l.Value < -3f || l.Value > 3f) r.Value = 0f; }
    [ForEach(SimdMode = SimdMode.Off)] static void Hold(ref Rise r, in Lift l) => r.Value = l.Value < -2f || l.Value > 2f ? r.Value : 0;
    [ForEach(SimdMode = SimdMode.Off)] static void Chill(ref Rise r, in Lift l) { if (l.Value < -4f || l.Value > 4f) r.Value = -0f; }
    [ForEach(SimdMode = SimdMode.Off)] static void Drop(ref Tock t, in Tick k) { if (k.Value > 25 || k.Value < -25) t.Value = 0; }
}

public record struct Gauge(int Now, int Max) : IComponent;
public record struct Body4(float X, float Y, float VX, float VY) : IComponent;

/// <summary>The extremes of both fields of a two-field component: Bounds' form (a Min and a Max of floats per field).</summary>
public partial struct LaneBox : ISingletonComponent
{
    [Min] public float MinX;
    [Min] public float MinY;
    [Max] public float MaxX;
    [Max] public float MaxY;
}

/// <summary>An int sum and Max of the fields of a two-field component.</summary>
public partial struct LaneStock : ISingletonComponent
{
    [Sum] public int Now;
    [Max] public int Max;
}

/// <summary>
/// Components of several fields used apart (shape 7: Interleaved's loads and stores at each width of the lane kernel):
/// fields crossed, a select over one field under another's comparison, an int clamp and a select of two fields, four
/// fields under masks combined (which keep the emitted loops), three fields beside a one-field component; reductions of
/// each field (Bounds' Min and Max of floats, an int sum and Max).
/// </summary>
[EcsSystem]
public ref struct LaneInterleavedSystem
{
    [ForEach] static void Swirl(ref Glide2 p, in Push2 v) => p = new Glide2(p.X + v.Y * 0.5f, p.Y - v.X);
    [ForEach] static void Flip(ref Glide3 p, in Lift l) { if (p.Z > l.Value) p.X = -p.X; p.Y += l.Value; }
    [ForEach] static void Fill(ref Gauge g, in Tick k) => g = g with { Now = Math.Min(g.Max, g.Now + (k.Value & 3)) };
    [ForEach] static void Wrap(ref Gauge g, in Tick k) { g.Now = g.Now < g.Max ? g.Now + 1 : k.Value; }
    [ForEach] static void Bounce(ref Body4 b, in Lift l)
    {
        b.X += b.VX;
        b.Y += b.VY;
        if (b.X < -10f || b.X > 10f) b.VX = -b.VX * l.Value;
    }
    [ForEach] static void Box(in Glide2 p, ref Reduce<LaneBox> box)
    {
        box.Value.MinX = MathF.Min(box.Value.MinX, p.X);
        box.Value.MinY = MathF.Min(box.Value.MinY, p.Y);
        box.Value.MaxX = MathF.Max(box.Value.MaxX, p.X);
        box.Value.MaxY = MathF.Max(box.Value.MaxY, p.Y);
    }
    [ForEach] static void Stock(in Gauge g, ref Reduce<LaneStock> stock)
    {
        stock.Value.Now += g.Now;
        stock.Value.Max = Math.Max(stock.Value.Max, g.Max);
    }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneInterleavedRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Swirl(ref Glide2 p, in Push2 v) => p = new Glide2(p.X + v.Y * 0.5f, p.Y - v.X);
    [ForEach(SimdMode = SimdMode.Off)] static void Flip(ref Glide3 p, in Lift l) { if (p.Z > l.Value) p.X = -p.X; p.Y += l.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Fill(ref Gauge g, in Tick k) => g = g with { Now = Math.Min(g.Max, g.Now + (k.Value & 3)) };
    [ForEach(SimdMode = SimdMode.Off)] static void Wrap(ref Gauge g, in Tick k) { g.Now = g.Now < g.Max ? g.Now + 1 : k.Value; }
    [ForEach(SimdMode = SimdMode.Off)] static void Bounce(ref Body4 b, in Lift l)
    {
        b.X += b.VX;
        b.Y += b.VY;
        if (b.X < -10f || b.X > 10f) b.VX = -b.VX * l.Value;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Box(in Glide2 p, ref Reduce<LaneBox> box)
    {
        box.Value.MinX = MathF.Min(box.Value.MinX, p.X);
        box.Value.MinY = MathF.Min(box.Value.MinY, p.Y);
        box.Value.MaxX = MathF.Max(box.Value.MaxX, p.X);
        box.Value.MaxY = MathF.Max(box.Value.MaxY, p.Y);
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Stock(in Gauge g, ref Reduce<LaneStock> stock)
    {
        stock.Value.Now += g.Now;
        stock.Value.Max = Math.Max(stock.Value.Max, g.Max);
    }
}

/// <summary>A component of an int field and a float field (shape 10: a field of another type than its column).</summary>
public record struct Weighted(int Id, float Weight) : IComponent;

/// <summary>A count of rows whose cell changed (AoiSystem's reduction).</summary>
public partial struct LaneMoves : ISingletonComponent
{
    [Sum] public int Count;
}

/// <summary>
/// Integer quotients and conversions between lane types (shape 10): a quotient and remainder by constants (8: shifts, 7:
/// LaneMath.Quotient through doubles) beside a float halved, a float truncated to an int and back (NaN, infinities and
/// values past int's range saturate), int fields converted into float ones (interleaved), a float field of a column of
/// another type (Interleaved's int lanes reinterpreted), a cell computed from two floats and counted where it changed.
/// </summary>
[EcsSystem]
public ref struct LaneConvertSystem
{
    [ForEach] static void Ratio(ref Tock t, in Tick k, ref Rise r) { t.Value = t.Value / 7 + t.Value % 8 + k.Value; r.Value = r.Value / 2f + 1f; }
    [ForEach] static void Quantize(ref Rise r, ref Tock t)
    {
        int whole = (int)r.Value;
        t.Value = (t.Value & 1023) + whole;
        r.Value = whole + (r.Value - whole) * 0.5f + t.Value * 1e-4f;
    }
    [ForEach] static void Steer(ref Glide2 g, in Gauge m, in Tick k) => g = new Glide2(g.X * 0.5f + m.Now, g.Y * 0.5f + m.Max + k.Value);
    [ForEach] static void Weigh(ref Weighted w, in Lift l) => w.Weight = w.Weight * l.Value + w.Id;
    [ForEach] static void Cell(in Glide2 p, ref Tock cell, ref Reduce<LaneMoves> moves)
    {
        int c = (int)(p.Y * (1f / 64f)) * 64 + (int)(p.X * (1f / 64f));
        if (c == cell.Value) return;
        cell.Value = c;
        moves.Value.Count++;
    }
}

/// <summary>The same methods row by row (SimdMode.Off).</summary>
[EcsSystem]
public ref struct LaneConvertRows
{
    [ForEach(SimdMode = SimdMode.Off)] static void Ratio(ref Tock t, in Tick k, ref Rise r) { t.Value = t.Value / 7 + t.Value % 8 + k.Value; r.Value = r.Value / 2f + 1f; }
    [ForEach(SimdMode = SimdMode.Off)] static void Quantize(ref Rise r, ref Tock t)
    {
        int whole = (int)r.Value;
        t.Value = (t.Value & 1023) + whole;
        r.Value = whole + (r.Value - whole) * 0.5f + t.Value * 1e-4f;
    }
    [ForEach(SimdMode = SimdMode.Off)] static void Steer(ref Glide2 g, in Gauge m, in Tick k) => g = new Glide2(g.X * 0.5f + m.Now, g.Y * 0.5f + m.Max + k.Value);
    [ForEach(SimdMode = SimdMode.Off)] static void Weigh(ref Weighted w, in Lift l) => w.Weight = w.Weight * l.Value + w.Id;
    [ForEach(SimdMode = SimdMode.Off)] static void Cell(in Glide2 p, ref Tock cell, ref Reduce<LaneMoves> moves)
    {
        int c = (int)(p.Y * (1f / 64f)) * 64 + (int)(p.X * (1f / 64f));
        if (c == cell.Value) return;
        cell.Value = c;
        moves.Value.Count++;
    }
}

public record struct Quarry(EntityId Target) : IComponent;

/// <summary>
/// A chase fused with an interleaved job (PrefetchFormsBenchmark's HuntWalk): the walk has a chase twin, whose runner
/// holds the chasing method's prefetches, so Steer keeps its emitted loops (SystemGenerator.WithSharedWalks; inlined
/// there at 256 bits, it left LF.Count a call in its loop).
/// </summary>
[EcsSystem]
public ref struct LaneChaseSystem
{
    [ForEach] static void Aim(in Glide2 p, in Quarry q, ref Push2 h, Lookup<Glide2> places)
    {
        var at = places[q.Target];
        h = at.HasValue ? new Push2(at.Value.X - p.X, at.Value.Y - p.Y) : default;
    }

    [ForEach] static void Steer(in Glide2 p, in Quarry q, ref Push2 h) => h = new Push2(h.X * 0.5f + p.X, h.Y * 0.5f + q.Target.Index);
}

/// <summary>
/// The lane kernel's flat jobs against the methods row by row, bit for bit: every length to past a 512-bit vector's
/// tails, long runs, NaN (any NaN as one) and the zeros, and masked words (rows whose read component is disabled); a singleton's value
/// among the arithmetic (a uniform of the run, float and int, changed between updates). The CI runs the suite
/// in the default mode; this class also under DOTNET_PreferredVectorBitWidth=256, DOTNET_EnableAVX=0 and
/// DOTNET_EnableHWIntrinsic=0 (the kernel's chain from 256, 128 and no width).
/// </summary>
public class LaneKernelTests
{
    private static readonly int[] Lengths = [.. Enumerable.Range(0, 70), 255, 1000, 1021];

    [Test]
    public void FlatJobsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneKernelSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(10).And.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
        Assert.That(loops.Count(l => l.Contains(", flat,")), Is.EqualTo(3)); // Slide, Drift and Sink: lanes of whole rows
    }

    [TestCaseSource(nameof(Lengths))]
    public void FlatJobsMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<LaneKernelSystem>();
            scalar.AddSystem<LaneKernelRows>();
            for (int round = 0; round < 3; round++)
            {
                // a uniform read once per run, as the method reads it per row: a new value each update, NaN and infinity
                foreach (var world in new[] { vector, scalar })
                {
                    world.GetOrAddSingleton<Sag>() = new Sag(round switch { 0 => 0.75f, 1 => float.NaN, _ => float.PositiveInfinity });
                    world.GetOrAddSingleton<Gait>() = new Gait(3 - round * 7);
                }
                vector.Update();
                scalar.Update();
            }
            Assert.That(Columns(vector), Is.EqualTo(Columns(scalar)), $"{count} rows{(holes ? ", masked words" : "")}");
        }
    }

    // A parameter's value as the walk's uniform (its local of the setup read as the job's field): entry points and
    // lambda passes against the methods row by row, a new value each run, NaN and infinity among them.
    [TestCaseSource(nameof(Lengths))]
    public void ValuesOfARunMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), lambda = Make(count, holes), scalar = Make(count, holes);
            for (int round = 0; round < 3; round++)
            {
                float by = round switch { 0 => 0.75f, 1 => float.NaN, _ => float.PositiveInfinity };
                int step = 3 - round * 7;
                LaneKernelPasses.Scale(vector, by);
                LaneKernelPasses.Raise(vector, step);
                lambda.ForEach(by, static (ref Rise r, in Lift l, float x) => r.Value = r.Value * x + l.Value);
                lambda.ForEach(step, static (ref Tock t, in Tick k, int x) => t.Value += k.Value * x + 1);
                LaneKernelPassRows.Scale(scalar, by);
                LaneKernelPassRows.Raise(scalar, step);
            }
            string expected = Columns(scalar), where = $"{count} rows{(holes ? ", masked words" : "")}";
            Assert.That(Columns(vector), Is.EqualTo(expected), where);
            Assert.That(Columns(lambda), Is.EqualTo(expected), where + ", lambda passes");
        }
    }

    [Test]
    public void ReductionsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneReduceSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(3).And.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
    }

    // Reductions as walks (their accumulators per width, folded after the loop into the partial result or the singleton
    // held by reference) against the methods row by row: int sums wrap and Min / Max of ints take any order, so the
    // results are the method's at every length; masked words keep their loops, whole runs walk.
    [TestCaseSource(nameof(Lengths))]
    public void ReductionsMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<LaneReduceSystem>();
            scalar.AddSystem<LaneReduceRows>();
            string where = $"{count} rows{(holes ? ", masked words" : "")}";
            for (int round = 0; round < 3; round++)
            {
                foreach (var world in new[] { vector, scalar }) world.GetOrAddSingleton<LaneBank>() = new LaneBank { Total = round * 1_000_000_007L, Count = -round };
                vector.Update();
                scalar.Update();
                Assert.That(vector.GetOrAddSingleton<LaneTally>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneTally>()), where);
                Assert.That(vector.GetOrAddSingleton<LaneWealth>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneWealth>()), where);
                Assert.That(vector.GetOrAddSingleton<LaneBank>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneBank>()), where);
            }
        }
    }

    // Reductions over masked words of two tables (every second row also holds a Spur), holes of each read component
    // removed in place, serial and parallel on 1 and 4 threads: the lanes each width carried across a table's words
    // fold once per table or chunk, into the same results as the method row by row (shape 31).
    [TestCaseSource(nameof(Lengths))]
    public void MaskedWordsReductionsFoldOncePerTable(int count)
    {
        foreach (int threads in new[] { 1, 4 })
        {
            using World vector = Words(count, threads), scalar = Words(count, threads);
            vector.AddSystem<LaneWordsSystem>();
            scalar.AddSystem<LaneWordsRows>();
            string where = $"{count} rows, {threads} threads";
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(vector.GetOrAddSingleton<LaneTally>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneTally>()), where);
                var (v, s) = (vector.GetOrAddSingleton<LaneSpread>(), scalar.GetOrAddSingleton<LaneSpread>());
                Assert.That((Bits(v.Low), Bits(v.High)), Is.EqualTo((Bits(s.Low), Bits(s.High))), where);
                Assert.That(vector.GetOrAddSingleton<LaneWealth>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneWealth>()), where);
                Assert.That(vector.GetOrAddSingleton<LaneHits>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneHits>()), where);
            }
        }

    }

    // Fused with a method before it (a walk past SystemCode.FusedRows: smaller ones run each pass on its own), the masked
    // words' reduction folds through the fused walk's FoldWords, which calls its member's (shape 31).
    [Test]
    public void AFusedWalkFoldsItsMembersCarriedLanes()
    {
        int count = 2 * SystemCode.FusedRows + 1021; // two thirds of the rows hold a Tick
        using World vector = Words(count, 1), scalar = Words(count, 1);
        vector.AddSystem<LaneFusedWordsSystem>();
        scalar.AddSystem<LaneFusedWordsRows>();
        for (int round = 0; round < 3; round++)
        {
            vector.Update();
            scalar.Update();
            Assert.That(vector.GetOrAddSingleton<LaneTally>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneTally>()), $"round {round}");
        }
    }

    private static World Words(int count, int threads)
    {
        var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
        var random = new Random(count);
        world.Reserve<Tick, Rise, Tock>(count);
        for (int i = 0; i < count; i++)
        {
            var e = world.CreateEntity(new Tick(random.Next(-100, 100)), new Rise(KernelTests.NextFloat(random, i)), new Tock(random.Next()));
            if (i % 2 == 0) e.Set(new Spur(1f));
            if (i % 3 == 1) e.Remove<Tick>();
            if (i % 5 == 2) e.Remove<Rise>();
            if (i % 7 == 3) e.Remove<Tock>();
        }
        return world;
    }

    // A pass that throws in a masked word leaves the thread's carried lanes as they were: the next pass's job starts each
    // width at the identity on its own first word, so its result is the method's (shape 31).
    [Test]
    public void AMaskedWordsReductionAfterAPassThatThrew()
    {
        using World vector = Clamped(), scalar = Clamped();
        vector.AddSystem<LaneClampedSystem>();
        scalar.AddSystem<LaneClampedRows>();
        Assert.That(vector.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops[0], Does.Contain("vector"));
        var bad = default(Entity);
        foreach (var e in vector.Entities) if (e.Has<Tick>() && e.Read<Tock>().Value == 7) bad = e;
        bad.Get<Tock>() = new Tock(-1); // Math.Clamp(x, 0, -1) throws, halfway through the table
        Assert.Catch(() => vector.Update());
        bad.Get<Tock>() = new Tock(7);
        for (int round = 0; round < 3; round++)
        {
            vector.Update();
            scalar.Update();
            Assert.That(vector.GetOrAddSingleton<LaneTally>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneTally>()), $"round {round}");
        }

        static World Clamped()
        {
            var world = new World();
            world.Reserve<Tick, Tock>(1000);
            for (int i = 0; i < 1000; i++)
            {
                var e = world.CreateEntity(new Tick(i % 50 - 10), new Tock(i == 500 ? 7 : 20 + i % 13));
                if (i % 3 == 1) e.Remove<Tick>();
            }
            return world;
        }
    }

    // The carried lanes' object is the thread's, made on its first word: a pass in steady state allocates nothing, on one
    // thread and on four (shape 31).
    [Test]
    public void MaskedWordsReductionsAllocateNothing()
    {
        foreach (int threads in new[] { 1, 4 })
        {
            using var world = new World(new WorldOptions { MaxDegreeOfParallelism = threads });
            world.Reserve<Tick, Rise, Tock>(4096);
            for (int i = 0; i < 4096; i++)
            {
                var e = world.CreateEntity(new Tick(i % 200 - 100), new Rise(i * 0.25f), new Tock(i));
                if (i % 3 == 1) e.Remove<Tick>();
                if (i % 5 == 2) e.Remove<Rise>();
                if (i % 7 == 3) e.Remove<Tock>();
            }
            world.AddSystem<LaneWordsSystem>();
            Assert.That(Allocations.Steady(world.Update, 50, 10), Is.Zero, $"{threads} threads");
        }
    }

    [Test]
    public void KeptRowsTakeTheLaneKernel()
    {
        using var world = new World();
        world.GetOrAddSingleton<Sag>() = new Sag(0.5f);
        world.AddSystem<LaneKeptSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(4));
        Assert.That(loops[0], Does.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
        Assert.That(loops[1], Does.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
        Assert.That(loops[2], Does.Contain("vector (lane kernel")); // two fields used apart: Interleaved's widths
        Assert.That(loops[3], Does.Contain("vector (lane kernel"));
    }

    // Kept rows as walks (per lane the best key and its row, the lanes folded by key and then by row, the holder read
    // from the run's entities after the vectors) against the methods row by row: the row kept is the first of the best
    // in row order whichever widths take the rows, so value and holder are the method's at every length, ties (a
    // narrow range of keys, then every key alike), NaN and the zeros included; masked words keep their loops.
    [TestCaseSource(nameof(Lengths))]
    public void KeptRowsMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<LaneKeptSystem>();
            scalar.AddSystem<LaneKeptRows>();
            string where = $"{count} rows{(holes ? ", masked words" : "")}";
            var (ve, se) = (All(vector), All(scalar));
            for (int round = 0; round < 4; round++)
            {
                foreach (var (world, entities) in new[] { (vector, ve), (scalar, se) })
                {
                    world.GetOrAddSingleton<Sag>() = new Sag(round * 0.75f - 1f);
                    // rounds 2 and 3: keys from a few values (ties in every vector), then one value for every row
                    if (round >= 2)
                        for (int i = 0; i < entities.Length; i++)
                        {
                            int k = round == 2 ? i * 7 % 5 : 0;
                            if (entities[i].Has<Tick>()) entities[i].Get<Tick>() = new Tick(k - 2); // (disabled on a masked word's holes)
                            entities[i].Get<Rise>() = new Rise(new[] { 1f, -0f, float.NaN, 0f, 1f }[k]);
                            entities[i].Get<Glide2>() = new Glide2(k, -k);
                            if (entities[i].Has<Push2>()) entities[i].Get<Push2>() = new Push2(new[] { 0f, -0f, float.NaN, 1f, 0f }[k], k);
                        }
                }
                vector.Update();
                scalar.Update();
                Assert.That(vector.GetOrAddSingleton<LaneLeast>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneLeast>()), where);
                var (vh, sh) = (vector.GetOrAddSingleton<LaneHeaviest>(), scalar.GetOrAddSingleton<LaneHeaviest>());
                Assert.That((vh.Holder.Id, Bits(vh.Weight)), Is.EqualTo((sh.Holder.Id, Bits(sh.Weight))), where);
                var (vn, sn) = (vector.GetOrAddSingleton<LaneNearest>(), scalar.GetOrAddSingleton<LaneNearest>());
                Assert.That((vn.Holder, Bits(vn.Distance)), Is.EqualTo((sn.Holder, Bits(sn.Distance))), where);
                var (vf, sf) = (vector.GetOrAddSingleton<LaneFarthest>(), scalar.GetOrAddSingleton<LaneFarthest>());
                Assert.That((vf.Holder, Bits(vf.Reach)), Is.EqualTo((sf.Holder, Bits(sf.Reach))), where);
            }
        }
    }

    [Test]
    public void FloatReductionsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneFloatReduceSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(2));
        Assert.That(loops[0], Does.Contain("vector (lane kernel: Vector512, Vector256, Vector128)")); // Min and Max: any order
        Assert.That(loops[1], Does.Contain("vector (lane kernel: Vector512, Vector<float>'s width)")); // a float sum: the emitted loops' widths
    }

    // A float Min and Max as a walk with paired chains against the method row by row: they give the same bits in any
    // order (NaN and the zeros among the values), on every width; masked words keep their loops.
    [TestCaseSource(nameof(Lengths))]
    public void FloatMinAndMaxMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<LaneFloatReduceSystem>();
            scalar.AddSystem<LaneFloatReduceRows>();
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                var (v, s) = (vector.GetOrAddSingleton<LaneSpread>(), scalar.GetOrAddSingleton<LaneSpread>());
                Assert.That((Bits(v.Low), Bits(v.High)), Is.EqualTo((Bits(s.Low), Bits(s.High))), $"{count} rows{(holes ? ", masked words" : "")}");
            }
        }
    }

    // A float sum (FloatMode.Fast) as a walk adds its rows in the emitted loops' order, bit for bit: 512 bits two vectors
    // an iteration into two sets of lanes, then one, then Vector<T>'s width the same way, the rows after it one by one
    // (EmittedSum, the emitted loops written out). A 128-bit width after 256 would add rows the method adds there.
    [TestCaseSource(nameof(Lengths))]
    public void AFloatSumAddsInTheEmittedLoopsOrder(int count)
    {
        using var world = new World();
        var random = new Random(count);
        var (rise, lift) = (new float[count], new float[count]);
        world.Reserve<Rise, Lift>(count);
        for (int i = 0; i < count; i++)
        {
            (rise[i], lift[i]) = ((float)(random.NextDouble() * 20 - 10), (float)(random.NextDouble() * 4 - 2));
            world.CreateEntity(new Rise(rise[i]), new Lift(lift[i]));
        }
        world.AddSystem<LaneFloatReduceSystem>();
        for (int round = 0; round < 3; round++)
        {
            world.Update();
            Assert.That(Bits(world.GetOrAddSingleton<LaneEnergy>().Total), Is.EqualTo(Bits(EmittedSum(rise, lift))), $"{count} rows");
        }
    }

    // The emitted loops of LaneFloatReduceSystem.Energy (SystemGenerator.VectorLoops with its paired loop) over one run.
    private static float EmittedSum(float[] r, float[] l)
    {
        float total = 0; // LaneEnergy.Identity
        int i = 0, rows = r.Length;
        if (System.Runtime.Intrinsics.Vector512.IsHardwareAccelerated && rows >= 16)
        {
            System.Runtime.Intrinsics.Vector512<float> a = default, b = a;
            for (int last = rows - 32; i <= last; i += 16)
            {
                a += Load512(r, i) * Load512(l, i) * Load512(l, i);
                i += 16;
                b += Load512(r, i) * Load512(l, i) * Load512(l, i);
            }
            a += b;
            for (int last = rows - 16; i <= last; i += 16) a += Load512(r, i) * Load512(l, i) * Load512(l, i);
            total += System.Runtime.Intrinsics.Vector512.Sum(a);
        }
        int n = System.Numerics.Vector<float>.Count;
        if (System.Numerics.Vector.IsHardwareAccelerated && rows - i >= n)
        {
            System.Numerics.Vector<float> a = default, b = a;
            for (int last = rows - 2 * n; i <= last; i += n)
            {
                a += new System.Numerics.Vector<float>(r, i) * new System.Numerics.Vector<float>(l, i) * new System.Numerics.Vector<float>(l, i);
                i += n;
                b += new System.Numerics.Vector<float>(r, i) * new System.Numerics.Vector<float>(l, i) * new System.Numerics.Vector<float>(l, i);
            }
            a += b;
            for (int last = rows - n; i <= last; i += n)
                a += new System.Numerics.Vector<float>(r, i) * new System.Numerics.Vector<float>(l, i) * new System.Numerics.Vector<float>(l, i);
            total += System.Numerics.Vector.Sum(a);
        }
        for (; i < rows; i++) total += r[i] * l[i] * l[i];
        return total;

        static System.Runtime.Intrinsics.Vector512<float> Load512(float[] x, int at) => System.Runtime.Intrinsics.Vector512.Create(x.AsSpan(at, 16));
    }

    [Test]
    public void SelectsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneSelectSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(12).And.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
    }

    // Selects under one comparison, Min / Max, a square root and a count of a comparison as walks against the methods
    // row by row: the fused members select the same lanes (an int <= as the select of a > swapped, a float < as a >
    // of the operands swapped, != as == swapped), NaN and the zeros among the values; masked words too.
    [TestCaseSource(nameof(Lengths))]
    public void SelectsMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            vector.AddSystem<LaneSelectSystem>();
            scalar.AddSystem<LaneSelectRows>();
            string where = $"{count} rows{(holes ? ", masked words" : "")}";
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Columns(vector), Is.EqualTo(Columns(scalar)), where);
                Assert.That(vector.GetOrAddSingleton<LaneHot>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneHot>()), where);
                Assert.That(vector.GetOrAddSingleton<LanePositive>(), Is.EqualTo(scalar.GetOrAddSingleton<LanePositive>()), where);
            }
        }
    }

    [Test]
    public void CombinedMasksAndMaybesTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneMaskSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(10));
        // Gate's bool local stands in both conditions: a comparison at two leaves of a tree keeps the emitted loops
        Assert.That(loops.Where(l => !l.StartsWith("Gate:")), Has.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
        Assert.That(loops.Single(l => l.StartsWith("Gate:")), Does.Contain("vector").And.Not.Contain("lane kernel"));
    }

    // Selects under masks combined, as trees of selects under one comparison each, and under a Maybe's presence, as
    // walks against the methods row by row: NaN and the zeros among the values (a NaN fails every comparison, so an
    // ! of one is its select swapped, never a <=), rows with and without each Maybe (a table with every row, one with
    // some, one with none), masked words too.
    [TestCaseSource(nameof(Lengths))]
    public void CombinedMasksAndMaybesMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            foreach (var world in new[] { vector, scalar })
            {
                int i = 0;
                var all = new System.Collections.Generic.List<Entity>();
                foreach (var e in world.Entities) all.Add(e);
                foreach (var e in all)
                {
                    // three tables: every Maybe, some (a component absent from the table), and presence bits per row
                    if (i % 5 != 2) e.Set(new Spur(i % 7 - 3f));
                    if (i % 4 != 1) e.Set(new Notch(i % 9 - 4));
                    if (i % 4 == 0) e.Set(new LaneMark());
                    if (i % 6 == 3) e.Disable<Spur>();
                    i++;
                }
            }
            vector.AddSystem<LaneMaskSystem>();
            scalar.AddSystem<LaneMaskRows>();
            string where = $"{count} rows{(holes ? ", masked words" : "")}";
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Columns(vector), Is.EqualTo(Columns(scalar)), where);
            }
        }
    }

    [Test]
    public void InterleavedJobsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneInterleavedSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(7));
        // Fill and Wrap share a walk (one component): the runner inlines both, so their walks share one walk's budget,
        // and Wrap's, past it, keeps the emitted loops (SystemGenerator.WithSharedWalks); Bounce selects under masks
        // combined, which keep the emitted loops on Interleaved's permutes (the trees' blends on the permutes' port)
        Assert.That(loops.Where(l => !l.StartsWith("Wrap:") && !l.StartsWith("Bounce:")),
            Has.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128 on ARM64), interleaved fields"));
        Assert.That(loops.Single(l => l.StartsWith("Wrap:")), Does.Contain("vector (Vector512 or Vector<int>), interleaved fields").And.Contain("one walk with Fill"));
        Assert.That(loops.Single(l => l.StartsWith("Bounce:")), Does.Contain("vector (Vector512 or Vector<float>), interleaved fields"));
    }

    // Components of several fields used apart as walks against the methods row by row: Interleaved's loads and stores at
    // each width the kernel runs them on (512, 256 bits; 128 on ARM64 only, x64's rows after 256 bits the method's), NaN
    // and the zeros among the values, masked words too; the reductions of each field (a Min and a Max of floats, NaN and
    // the zeros compared by their bits).
    [TestCaseSource(nameof(Lengths))]
    public void InterleavedJobsMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            foreach (var world in new[] { vector, scalar })
            {
                int i = 0;
                var all = new System.Collections.Generic.List<Entity>();
                foreach (var e in world.Entities) all.Add(e);
                foreach (var e in all)
                {
                    float F(int k) => KernelTests.NextFloat(new Random(i * 4 + k), i + k);
                    e.Set(new Gauge(i * 7 % 23 - 5, i % 11));
                    e.Set(new Body4(F(0) * 4f, F(1), F(2), F(3)));
                    i++;
                }
            }
            vector.AddSystem<LaneInterleavedSystem>();
            scalar.AddSystem<LaneInterleavedRows>();
            string where = $"{count} rows{(holes ? ", masked words" : "")}";
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Columns(vector), Is.EqualTo(Columns(scalar)), where);
                Assert.That(Box(vector.GetOrAddSingleton<LaneBox>()), Is.EqualTo(Box(scalar.GetOrAddSingleton<LaneBox>())), where);
                Assert.That(vector.GetOrAddSingleton<LaneStock>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneStock>()), where);
            }
        }

        static int[] Box(LaneBox b) => [Bits(b.MinX), Bits(b.MinY), Bits(b.MaxX), Bits(b.MaxY)];
    }

    // Interleaved's loads and stores at each width, with the index vectors a walk reads before its loop (LaneShuffle):
    // the fields of a vector of rows of 2, 3 and 4 fields, and the rows written back from them, against the column read
    // and written field by field.
    [Test]
    public void InterleavedLoadsAreTheFieldsOfTheRows()
    {
        // 4-byte lanes (shape 7) and 8-byte ones (shape 9: Tables64's index vectors at 512 bits, immediates at 256)
        if (System.Runtime.Intrinsics.Vector512.IsHardwareAccelerated)
        {
            Check<Lane512<int>, int>(j => j * 31 - 7);
            Check<Lane512<long>, long>(j => j * 0x1_0000_0031L - 7);
        }
        if (System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated && System.Runtime.Intrinsics.X86.Avx2.IsSupported)
        {
            Check<Lane256<int>, int>(j => j * 31 - 7);
            Check<Lane256<long>, long>(j => j * 0x1_0000_0031L - 7);
        }
        if (System.Runtime.Intrinsics.Arm.AdvSimd.Arm64.IsSupported)
        {
            Check<Lane128<int>, int>(j => j * 31 - 7);
            Check<Lane128<long>, long>(j => j * 0x1_0000_0031L - 7);
        }

        static void Check<L, T>(Func<int, T> value) where L : struct, ILane<L, T> where T : unmanaged
        {
            for (int fields = 2; fields <= 4; fields++)
            {
                var column = new T[L.Count * fields * 2];
                for (int j = 0; j < column.Length; j++) column[j] = value(j);
                var written = new T[column.Length];
                for (nint row = 0; row <= L.Count; row += L.Count)
                {
                    var f = new L[4];
                    if (fields == 2) L.Load2(ref column[0], row, S(LaneShuffle.Load2A), S(LaneShuffle.Load2B), out f[0], out f[1]);
                    else if (fields == 3)
                        L.Load3(ref column[0], row, S(LaneShuffle.Load3A), S(LaneShuffle.Load3B), S(LaneShuffle.Load3C), S(LaneShuffle.Load3D),
                            S(LaneShuffle.Load3E), S(LaneShuffle.Load3F), out f[0], out f[1], out f[2]);
                    else L.Load4(ref column[0], row, S(LaneShuffle.Load4A), S(LaneShuffle.Load4B), S(LaneShuffle.Load4C), S(LaneShuffle.Load4D),
                        out f[0], out f[1], out f[2], out f[3]);
                    for (int j = 0; j < L.Count; j++)
                        for (int k = 0; k < fields; k++)
                            Assert.That(L.Element(f[k], j), Is.EqualTo(column[(row + j) * fields + k]), $"{typeof(L).Name}, {fields} fields, row {row + j}");
                    if (fields == 2) L.Store2(f[0], f[1], S(LaneShuffle.Store2A), S(LaneShuffle.Store2B), ref written[0], row);
                    else if (fields == 3)
                        L.Store3(f[0], f[1], f[2], S(LaneShuffle.Store3A), S(LaneShuffle.Store3B), S(LaneShuffle.Store3C), S(LaneShuffle.Store3D),
                            S(LaneShuffle.Store3E), S(LaneShuffle.Store3F), ref written[0], row);
                    else L.Store4(f[0], f[1], f[2], f[3], S(LaneShuffle.Store4A), S(LaneShuffle.Store4B), S(LaneShuffle.Store4C),
                        S(LaneShuffle.Store4D), ref written[0], row);
                }
                Assert.That(written, Is.EqualTo(column), $"{typeof(L).Name}, {fields} fields");
            }

            static L S(int table) => L.Shuffle(table);
        }
    }

    // A select under a Maybe's presence bits and the masked add: every width against the select they stand for.
    [Test]
    public void SelectPassingIsTheSelectOfThePresentRows()
    {
        Check<Lane512<int>>();
        Check<Lane256<int>>();
        Check<Lane128<int>>();

        static void Check<L>() where L : struct, ILane<L, int>
        {
            var random = new Random(7);
            var a = new int[L.Count];
            var b = new int[L.Count];
            for (int round = 0; round < 64; round++)
            {
                ulong rows = (ulong)random.NextInt64() ^ ((ulong)random.NextInt64() << 1);
                for (int j = 0; j < L.Count; j++)
                {
                    a[j] = random.Next(int.MinValue, int.MaxValue);
                    b[j] = random.Next(int.MinValue, int.MaxValue);
                }
                var selected = L.SelectPassing(rows, L.Load(ref a[0], 0), L.Load(ref b[0], 0));
                var added = L.AddWherePassing(L.Load(ref a[0], 0), L.Load(ref b[0], 0), rows);
                for (int j = 0; j < L.Count; j++)
                {
                    bool present = (rows >> j & 1) != 0;
                    Assert.That(L.Element(selected, j), Is.EqualTo(present ? a[j] : b[j]), $"{typeof(L).Name} lane {j}");
                    Assert.That(L.Element(added, j), Is.EqualTo(present ? unchecked(a[j] + b[j]) : a[j]), $"{typeof(L).Name} lane {j}");
                }
            }
        }
    }

    // A sum under a condition in one member (the add masked by the comparison, as the emitted loops' ConditionalSelect
    // of an add contracts): every width against the select it stands for, lanes that match and lanes that do not
    // (AddWhereGreaterThan: lanes over, equal and under).
    [Test]
    public void AddWhereEqualIsTheSelectOfTheSum()
    {
        Check<Lane512<int>>();
        Check<Lane256<int>>();
        Check<Lane128<int>>();

        static void Check<L>() where L : struct, ILane<L, int>
        {
            var random = new Random(5);
            var acc = new int[L.Count];
            var value = new int[L.Count];
            var x = new int[L.Count];
            var y = new int[L.Count];
            for (int round = 0; round < 64; round++)
            {
                for (int j = 0; j < L.Count; j++)
                {
                    acc[j] = random.Next(int.MinValue, int.MaxValue);
                    value[j] = random.Next(int.MinValue, int.MaxValue);
                    x[j] = random.Next(4);
                    y[j] = random.Next(4);
                }
                var sum = L.AddWhereEqual(L.Load(ref acc[0], 0), L.Load(ref value[0], 0), L.Load(ref x[0], 0), L.Load(ref y[0], 0));
                var over = L.AddWhereGreaterThan(L.Load(ref acc[0], 0), L.Load(ref value[0], 0), L.Load(ref x[0], 0), L.Load(ref y[0], 0));
                for (int j = 0; j < L.Count; j++)
                {
                    Assert.That(L.Element(sum, j), Is.EqualTo(x[j] == y[j] ? unchecked(acc[j] + value[j]) : acc[j]), $"{typeof(L).Name} lane {j}");
                    Assert.That(L.Element(over, j), Is.EqualTo(x[j] > y[j] ? unchecked(acc[j] + value[j]) : acc[j]), $"{typeof(L).Name} lane {j}");
                }
            }
        }
    }

    [Test]
    public void QuotientsAndConversionsTakeTheLaneKernel()
    {
        using var world = new World();
        world.AddSystem<LaneConvertSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        Assert.That(loops, Has.Length.EqualTo(5));
        Assert.That(loops.Where(l => l.StartsWith("Ratio:") || l.StartsWith("Quantize:")),
            Has.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128)"));
        Assert.That(loops.Where(l => l.StartsWith("Steer:") || l.StartsWith("Weigh:") || l.StartsWith("Cell:")),
            Has.All.Contain("vector (lane kernel: Vector512, Vector256, Vector128 on ARM64), interleaved fields"));
    }

    [Test]
    public void AnInterleavedJobFusedWithAChaseKeepsItsLoops()
    {
        using var world = new World();
        world.AddSystem<LaneChaseSystem>();
        var loops = world.DescribeSchedule().Groups[0].Stages[0].Systems[0].Loops;
        var steer = loops.Single(l => l.StartsWith("Steer:"));
        Assert.That(steer, Does.Contain("interleaved fields").And.Contain("one walk with Aim").And.Not.Contain("lane kernel"));
    }

    // Quotients and conversions against the methods row by row: values of every sign past the shifts' and the doubles'
    // edges (int.MaxValue, negatives from the conversions), floats with NaN, infinities and values past int's range (the
    // conversion saturates, NaN to 0), int fields into float ones, a float field of an int column, masked words too; the
    // count of the cells that changed (a whole run's reduction).
    [TestCaseSource(nameof(Lengths))]
    public void QuotientsAndConversionsMatchTheMethodBitForBit(int count)
    {
        foreach (bool holes in new[] { false, true })
        {
            using World vector = Make(count, holes), scalar = Make(count, holes);
            foreach (var world in new[] { vector, scalar })
            {
                int i = 0;
                var all = new System.Collections.Generic.List<Entity>();
                foreach (var e in world.Entities) all.Add(e);
                foreach (var e in all)
                {
                    float F(int k) => KernelTests.NextFloat(new Random(i * 4 + k), i + k);
                    e.Set(new Gauge(i % 5 == 0 ? int.MaxValue - i : i * 7919 - 100_000, i % 3 == 0 ? int.MinValue + i : i));
                    e.Set(new Weighted(i % 7 == 0 ? int.MinValue : i * 31 - 500, F(0) * 1e6f));
                    if (i % 4 == 0) e.Set(new Rise(i % 8 == 0 ? float.NaN : 3e9f * (i % 3 - 1)));
                    if (i % 6 == 1) e.Set(new Tock(i % 4 == 1 ? int.MinValue + i : -i * 12345));
                    i++;
                }
            }
            vector.AddSystem<LaneConvertSystem>();
            scalar.AddSystem<LaneConvertRows>();
            string where = $"{count} rows{(holes ? ", masked words" : "")}";
            for (int round = 0; round < 3; round++)
            {
                vector.Update();
                scalar.Update();
                Assert.That(Columns(vector), Is.EqualTo(Columns(scalar)), where);
                Assert.That(vector.GetOrAddSingleton<LaneMoves>(), Is.EqualTo(scalar.GetOrAddSingleton<LaneMoves>()), where);
            }
        }
    }

    // The members at each width against the scalar operations the vector ones match: ConvertToInt32 (toward zero,
    // saturating, NaN to 0) and ConvertToSingle of every kind of value, Quotient of every sign by constants and by lanes
    // of their own (int.MinValue by 1, by int.MaxValue).
    [Test]
    public void ConversionsAndQuotientsAreTheScalarOperations()
    {
        Check<Lane512<int>, Lane512<float>>();
        Check<Lane256<int>, Lane256<float>>();
        Check<Lane128<int>, Lane128<float>>();

        static void Check<LI, LF>() where LI : struct, ILane<LI, int> where LF : struct, ILane<LF, float>
        {
            var random = new Random(10);
            float[] edges = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 2147483648f, -2147483904f, -0f, 0.99999994f, -1.5f, 16777217f];
            int[] divisors = [1, -1, 7, -7, 8, 3, int.MaxValue, int.MinValue];
            var f = new float[LI.Count];
            var n = new int[LI.Count];
            var d = new int[LI.Count];
            for (int round = 0; round < 256; round++)
            {
                for (int j = 0; j < LI.Count; j++)
                {
                    f[j] = random.Next(4) == 0 ? edges[random.Next(edges.Length)] : (float)(random.NextDouble() * 6e9 - 3e9) / (1 << random.Next(31));
                    n[j] = random.Next(4) == 0 ? (random.Next(2) == 0 ? int.MinValue : int.MaxValue) : random.Next(int.MinValue, int.MaxValue);
                    d[j] = random.Next(2) == 0 ? divisors[random.Next(divisors.Length)] : random.Next(int.MinValue, int.MaxValue) | 1;
                    if (n[j] == int.MinValue && d[j] == -1) d[j] = 7;
                }
                var ints = LF.ConvertToInt32<LI>(LF.Load(ref f[0], 0), LI.Create(136), LF.Create(2147483648f), LI.Create(int.MaxValue));
                var floats = LI.ConvertToSingle<LF>(LI.Load(ref n[0], 0));
                var quotients = LI.Quotient(LI.Load(ref n[0], 0), LI.Load(ref d[0], 0));
                for (int j = 0; j < LI.Count; j++)
                {
                    Assert.That(LI.Element(ints, j), Is.EqualTo((int)f[j]), $"{typeof(LI).Name} lane {j}: (int){f[j]}");
                    Assert.That(BitConverter.SingleToInt32Bits(LF.Element(floats, j)), Is.EqualTo(BitConverter.SingleToInt32Bits(n[j])), $"{typeof(LF).Name} lane {j}");
                    Assert.That(LI.Element(quotients, j), Is.EqualTo(n[j] / d[j]), $"{typeof(LI).Name} lane {j}: {n[j]} / {d[j]}");
                }
            }
        }
    }

    // ILane.KeptRow at each width (the tree of halves) against the scalar fold it replaced, lane by lane: the best key,
    // a tie to the lower row, lanes without a row (-1, the identity's key) never taken; keys from a few values (ties in
    // most rounds), +0 and -0 alike; [MinBy] and [MaxBy], int and float keys. A lane holds a row only for a key strictly
    // better than the identity (the walk's selects), so the keys are finite and the identity an infinity.
    [Test]
    public void KeptRowIsTheScalarFoldOfTheLanes()
    {
        Check<Lane512<int>, Lane512<float>>();
        Check<Lane256<int>, Lane256<float>>();
        Check<Lane128<int>, Lane128<float>>();

        static void Check<LI, LF>() where LI : struct, ILane<LI, int> where LF : struct, ILane<LF, float>
        {
            var random = new Random(23);
            float[] values = [0f, -0f, 1f, -1f, float.MaxValue, float.MinValue, 2.5f];
            var f = new float[LI.Count];
            var n = new int[LI.Count];
            var rows = new int[LI.Count];
            for (int round = 0; round < 4096; round++)
            {
                bool lowest = round % 2 == 0;
                float fIdentity = lowest ? float.PositiveInfinity : float.NegativeInfinity;
                int nIdentity = lowest ? int.MaxValue : int.MinValue;
                // distinct rows (a run's), some lanes holding none
                int next = random.Next(1000);
                for (int j = 0; j < LI.Count; j++)
                {
                    rows[j] = random.Next(4) == 0 ? -1 : next + random.Next(1, 50) * LI.Count + j;
                    f[j] = rows[j] < 0 ? fIdentity : values[random.Next(round % 3 == 0 ? 2 : values.Length)];
                    n[j] = rows[j] < 0 ? nIdentity : random.Next(round % 3 == 0 ? 2 : 6) - 3;
                }
                int fRow = LF.KeptRow(LF.Load(ref f[0], 0), LI.As<LF, float>(LI.Load(ref rows[0], 0)), lowest, out float fKey);
                int nRow = LI.KeptRow(LI.Load(ref n[0], 0), LI.Load(ref rows[0], 0), lowest, out int nKey);
                var (fBest, fBestKey) = Fold(f, rows, lowest);
                var (nBest, nBestKey) = Fold(Array.ConvertAll(n, x => (float)x), rows, lowest);
                string where = $"{typeof(LI).Name} round {round}";
                Assert.That(fRow, Is.EqualTo(fBest), where);
                Assert.That(nRow, Is.EqualTo(nBest), where);
                if (fBest >= 0) Assert.That(BitConverter.SingleToInt32Bits(fKey), Is.EqualTo(BitConverter.SingleToInt32Bits(fBestKey)), where);
                if (nBest >= 0) Assert.That((float)nKey, Is.EqualTo(nBestKey), where);
            }
        }

        // the fold the walks wrote before: lane by lane, the best key, then the lower row
        static (int Row, float Key) Fold(float[] keys, int[] rows, bool lowest)
        {
            int best = -1;
            float key = default;
            for (int j = 0; j < keys.Length; j++)
                if (rows[j] >= 0 && (best < 0 || (lowest ? keys[j] < key : keys[j] > key) || keys[j] == key && rows[j] < best)) (best, key) = (rows[j], keys[j]);
            return (best, key);
        }
    }

    // ILane.KeptRow of two sets (a walk's paired loop: the second set's rows the run's first half) at each width against the
    // scalar fold of both sets' lanes: the best key, a tie to the lower row whichever set holds it.
    [Test]
    public void TwoSetKeptRowIsTheScalarFoldOfBothSets()
    {
        Check<Lane512<int>, Lane512<float>>();
        Check<Lane256<int>, Lane256<float>>();
        Check<Lane128<int>, Lane128<float>>();

        static void Check<LI, LF>() where LI : struct, ILane<LI, int> where LF : struct, ILane<LF, float>
        {
            var random = new Random(24);
            float[] values = [0f, -0f, 1f, -1f, float.MaxValue, float.MinValue, 2.5f];
            int n = LI.Count;
            var f = new float[2 * n];
            var k = new int[2 * n];
            var rows = new int[2 * n];
            for (int round = 0; round < 4096; round++)
            {
                bool lowest = round % 2 == 0;
                float fIdentity = lowest ? float.PositiveInfinity : float.NegativeInfinity;
                int kIdentity = lowest ? int.MaxValue : int.MinValue;
                // [0, n): the first set, [n, 2n): the second; rows of a lane distinct across the sets (even and odd)
                for (int j = 0; j < 2 * n; j++)
                {
                    rows[j] = random.Next(4) == 0 ? -1 : 2 * (random.Next(1, 500) * n + j % n) + (j < n ? 0 : 1);
                    f[j] = rows[j] < 0 ? fIdentity : values[random.Next(round % 3 == 0 ? 2 : values.Length)];
                    k[j] = rows[j] < 0 ? kIdentity : random.Next(round % 3 == 0 ? 2 : 6) - 3;
                }
                int fRow = LF.KeptRow(LF.Load(ref f[0], 0), LI.As<LF, float>(LI.Load(ref rows[0], 0)),
                    LF.Load(ref f[0], n), LI.As<LF, float>(LI.Load(ref rows[0], n)), lowest, out float fKey);
                int kRow = LI.KeptRow(LI.Load(ref k[0], 0), LI.Load(ref rows[0], 0), LI.Load(ref k[0], n), LI.Load(ref rows[0], n), lowest, out int kKey);
                var (fBest, fBestKey) = Fold(f, rows, lowest);
                var (kBest, kBestKey) = Fold(Array.ConvertAll(k, x => (float)x), rows, lowest);
                string where = $"{typeof(LI).Name} round {round}";
                Assert.That(fRow, Is.EqualTo(fBest), where);
                Assert.That(kRow, Is.EqualTo(kBest), where);
                if (fBest >= 0) Assert.That(BitConverter.SingleToInt32Bits(fKey), Is.EqualTo(BitConverter.SingleToInt32Bits(fBestKey)), where);
                if (kBest >= 0) Assert.That((float)kKey, Is.EqualTo(kBestKey), where);
            }
        }

        static (int Row, float Key) Fold(float[] keys, int[] rows, bool lowest)
        {
            int best = -1;
            float key = default;
            for (int j = 0; j < keys.Length; j++)
                if (rows[j] >= 0 && (best < 0 || (lowest ? keys[j] < key : keys[j] > key) || keys[j] == key && rows[j] < best)) (best, key) = (rows[j], keys[j]);
            return (best, key);
        }
    }

    // ILane.MinAcross / MaxAcross (a tree of halves) at each width and lane type against Min / Max folded lane by lane, as
    // the walks folded before: the same bits, NaN, the zeros and the infinities included (IEEE's minimum and maximum take
    // any order).
    [Test]
    public void MinAndMaxAcrossAreTheScalarFold()
    {
        Each<float>([0f, -0f, 1f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.Epsilon, 3.5f]);
        Each<double>([0d, -0d, 1d, -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon, 3.5d]);
        Each<int>([0, 1, -1, int.MinValue, int.MaxValue, 7, -7]);
        Each<long>([0L, 1L, -1L, long.MinValue, long.MaxValue, 1L << 40, -(1L << 40)]);
        Each<short>([0, 1, -1, short.MinValue, short.MaxValue, 300]);
        Each<ushort>([0, 1, ushort.MaxValue, 0x8000, 300]);
        Each<sbyte>([0, 1, -1, sbyte.MinValue, sbyte.MaxValue, 5]);
        Each<byte>([0, 1, byte.MaxValue, 0x80, 5]);

        static void Each<T>(T[] values) where T : unmanaged, System.Numerics.INumber<T>
        {
            Check<Lane512<T>, T>(values);
            Check<Lane256<T>, T>(values);
            Check<Lane128<T>, T>(values);
        }

        static void Check<L, T>(T[] values) where L : struct, ILane<L, T> where T : unmanaged, System.Numerics.INumber<T>
        {
            var random = new Random(L.Count);
            var lanes = new T[L.Count];
            for (int round = 0; round < 2048; round++)
            {
                // a few values (repeats in most rounds), or any of them
                int pool = round % 3 == 0 ? 2 : values.Length;
                for (int j = 0; j < lanes.Length; j++) lanes[j] = values[random.Next(pool)];
                T min = lanes[0], max = lanes[0];
                for (int j = 1; j < lanes.Length; j++) (min, max) = (T.Min(min, lanes[j]), T.Max(max, lanes[j]));
                var vector = L.Load(ref lanes[0], 0);
                string where = $"{typeof(L).Name} round {round}";
                Assert.That(Bits(L.MinAcross(vector)), Is.EqualTo(Bits(min)), where);
                Assert.That(Bits(L.MaxAcross(vector)), Is.EqualTo(Bits(max)), where);
            }
        }

        // every NaN as one: which NaN a fold of two returns is not the rule's
        static string Bits<T>(T value) where T : unmanaged, System.Numerics.INumber<T> =>
            T.IsNaN(value) ? "NaN" : Convert.ToHexString(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));
    }

    private static Entity[] All(World world)
    {
        var all = new System.Collections.Generic.List<Entity>();
        foreach (var e in world.Entities) all.Add(e);
        return [.. all];
    }

    private static World Make(int count, bool holes)
    {
        var world = new World();
        var random = new Random(count);
        world.Reserve<Rise, Lift, Tock, Tick, Glide2, Push2, Glide3, Push3>(count);
        for (int i = 0; i < count; i++)
        {
            float F(int k) => KernelTests.NextFloat(random, i + k);
            var e = world.CreateEntity(new Rise(F(0)), new Lift(F(1)), new Tock(random.Next()), new Tick(random.Next(-100, 100)),
                new Glide2(F(2), F(3)), new Push2(F(4), F(5)), new Glide3(F(6), F(7), F(8)), new Push3(F(9), F(10), F(11)));
            // a component the methods read removed in place leaves its row out: the table's words of rows are masked (its
            // presence bits; a disabled one moves its row to the table of its Disabled<T> tag, where no row passes, shape 30)
            if (holes && i % 3 == 1)
            {
                e.Remove<Lift>();
                e.Remove<Tick>();
                e.Remove<Push2>();
                e.Remove<Push3>();
            }
        }
        return world;
    }

    // The bits of each value, every NaN as one: which NaN an operation of two NaN operands returns follows the operand
    // order the JIT picks for + and *, which differs between compiles of the same method (KernelTests.Same).
    private static int Bits(float value) => float.IsNaN(value) ? int.MinValue : BitConverter.SingleToInt32Bits(value);

    private static string Columns(World world)
    {
        var text = new System.Text.StringBuilder();
        foreach (var e in world.Entities)
        {
            text.Append(Bits(e.Read<Rise>().Value)).Append(',').Append(e.Read<Tock>().Value).Append(',');
            var (g2, g3) = (e.Read<Glide2>(), e.Read<Glide3>());
            foreach (float f in new[] { g2.X, g2.Y, g3.X, g3.Y, g3.Z }) text.Append(Bits(f)).Append(',');
            if (e.TryGet(out Gauge gauge)) text.Append(gauge.Now).Append(',').Append(gauge.Max).Append(',');
            if (e.TryGet(out Weighted w)) text.Append(w.Id).Append(',').Append(Bits(w.Weight)).Append(',');
            if (e.TryGet(out Body4 b4))
                foreach (float f in new[] { b4.X, b4.Y, b4.VX, b4.VY }) text.Append(Bits(f)).Append(',');
            text.Append(';');
        }
        return text.ToString();
    }
}
