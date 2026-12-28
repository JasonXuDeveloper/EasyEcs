using System;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// The equality the compiler writes for a record struct as lanes (Kernel.Struct.cs, FieldwiseEquality): <c>Equals</c> of
/// every field, so two NaN are equal and the zeros too, nested record structs the same way. Each method is required to get
/// a vector loop and gives what its row by row copy gives, bit for bit.
/// </summary>
public static class RecordEqualities
{
    public enum Side { Left, Right, Both }

    public readonly record struct Cell(int X, int Z);
    public readonly record struct AimPoint(float X, Cell Near, Side Side);

    public record struct StandsIn(Cell Cell) : IComponent;
    public record struct LastShown(Cell Cell) : IComponent;
    public record struct Aims(AimPoint AimPoint) : IComponent;
    public record struct LastAims(AimPoint AimPoint) : IComponent;
    public record struct CellMoves(int Count) : IComponent { public int Count = Count; }
    public record struct HomeCell(Cell Cell) : ISingletonComponent;
    public record struct Stretch(double From, double To) : IComponent;
    public record struct StretchGoal(double From, double To) : IComponent;
    public record struct Reaches(long Count) : IComponent { public long Count = Count; }

    /// <summary>An equality written by hand: only X counts.</summary>
    public readonly record struct Loose(int X, int Z) { public bool Equals(Loose other) => X == other.X; public override int GetHashCode() => X; }
    public record struct Rough(Loose Cell) : IComponent;

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Move(in StandsIn at, ref LastShown shown, ref CellMoves moves)
    {
        if (shown.Cell == at.Cell) return;
        moves.Count++;
        shown = new LastShown(at.Cell);
    }
    [ForEach(SimdMode = SimdMode.Off)]
    public static void MoveByRow(in StandsIn at, ref LastShown shown, ref CellMoves moves)
    {
        if (shown.Cell == at.Cell) return;
        moves.Count++;
        shown = new LastShown(at.Cell);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Aim(in Aims a, in LastAims b, ref CellMoves moves) => moves.Count += a.AimPoint != b.AimPoint ? 3 : 1;
    [ForEach(SimdMode = SimdMode.Off)]
    public static void AimByRow(in Aims a, in LastAims b, ref CellMoves moves) => moves.Count += a.AimPoint != b.AimPoint ? 3 : 1;

    [ForEach(SimdMode = SimdMode.Require)]
    public static void AtHome(in StandsIn at, in HomeCell home, ref CellMoves moves) { if (at.Cell == home.Cell) moves.Count -= 7; }
    [ForEach(SimdMode = SimdMode.Off)]
    public static void AtHomeByRow(in StandsIn at, in HomeCell home, ref CellMoves moves) { if (at.Cell == home.Cell) moves.Count -= 7; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Reach(in Stretch span, in StretchGoal goal, ref Reaches hits) { if (new StretchGoal(span.From, span.To) == goal) hits.Count++; }
    [ForEach(SimdMode = SimdMode.Off)]
    public static void ReachByRow(in Stretch span, in StretchGoal goal, ref Reaches hits) { if (new StretchGoal(span.From, span.To) == goal) hits.Count++; }

    [ForEach]
    public static void Roughly(in Rough at, ref CellMoves moves) { if (at.Cell == new Loose(1, 1)) moves.Count++; }
}

[TestFixture]
public class RecordEqualityTests
{
    private static World Filled(int rows, out Entity[] entities)
    {
        var world = new World();
        var random = new Random(rows);
        world.GetOrAddSingleton(new RecordEqualities.HomeCell(new(1, 0)));
        float[] odd = [float.NaN, 0f, -0f, 1f];
        world.Reserve<RecordEqualities.StandsIn, RecordEqualities.LastShown, RecordEqualities.CellMoves, RecordEqualities.Aims, RecordEqualities.LastAims>(rows);
        entities = new Entity[rows];
        for (int i = 0; i < rows; i++)
        {
            RecordEqualities.Cell Cell() => new(random.Next(2), random.Next(2));
            RecordEqualities.AimPoint AimPoint() => new(odd[random.Next(odd.Length)], new(random.Next(2), 5), (RecordEqualities.Side)random.Next(2));
            double Edge() => odd[random.Next(odd.Length)];
            entities[i] = world.CreateEntity(new RecordEqualities.StandsIn(Cell()), new RecordEqualities.LastShown(Cell()), new RecordEqualities.CellMoves(i),
                new RecordEqualities.Aims(AimPoint()), new RecordEqualities.LastAims(AimPoint()));
            entities[i].Set(new RecordEqualities.Stretch(Edge(), Edge()));
            entities[i].Set(new RecordEqualities.StretchGoal(Edge(), Edge()));
            entities[i].Set(new RecordEqualities.Reaches(i));
            entities[i].Set(new RecordEqualities.Rough(new(random.Next(2), random.Next(2))));
        }
        return world;
    }

    [Test]
    public void AnEqualityTheCompilerWroteIsTheMethodsRowByRow([Values(1, 7, 16, 61, 1000)] int rows)
    {
        using var lanes = Filled(rows, out var a);
        using var byRow = Filled(rows, out var b);
        RecordEqualities.Move(lanes); RecordEqualities.MoveByRow(byRow);
        RecordEqualities.Aim(lanes); RecordEqualities.AimByRow(byRow);
        RecordEqualities.AtHome(lanes); RecordEqualities.AtHomeByRow(byRow);
        RecordEqualities.Reach(lanes); RecordEqualities.ReachByRow(byRow);
        for (int i = 0; i < rows; i++)
        {
            Assert.That(a[i].Read<RecordEqualities.CellMoves>().Count, Is.EqualTo(b[i].Read<RecordEqualities.CellMoves>().Count), $"row {i}");
            Assert.That(a[i].Read<RecordEqualities.LastShown>().Cell, Is.EqualTo(b[i].Read<RecordEqualities.LastShown>().Cell), $"row {i}");
            Assert.That(a[i].Read<RecordEqualities.Reaches>().Count, Is.EqualTo(b[i].Read<RecordEqualities.Reaches>().Count), $"row {i}");
        }
    }

    [Test]
    public void AnEqualityWrittenByHandDecides()
    {
        using var world = Filled(200, out var entities);
        RecordEqualities.Roughly(world);
        for (int i = 0; i < entities.Length; i++)
            Assert.That(entities[i].Read<RecordEqualities.CellMoves>().Count, Is.EqualTo(i + (entities[i].Read<RecordEqualities.Rough>().Cell.X == 1 ? 1 : 0)));
    }
}
