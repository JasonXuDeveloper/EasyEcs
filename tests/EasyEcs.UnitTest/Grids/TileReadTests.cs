using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Reading a <see cref="Tile{TCell, TTile}"/> by hand: the rows its mask names for cells of 1 to 16 bytes and a tile as
/// deep as a mask has bits, a copy of the tile made before the halo was exchanged, the neighbor of one face, and the
/// misuses each refuses.
/// </summary>
public partial class TileReadTests
{
    public record struct GridPos(int X, int Y, int Z);

    /// <summary>A strip of 4 x 64 cells: with its halo, more rows than a mask has bits.</summary>
    [Tile(Width = 4, Depth = 64)]
    public partial record struct Strip([LookupKey] GridPos At) : IComponent;

    /// <summary>A pad of 4 x 6 cells with a halo of 2.</summary>
    [Tile(Width = 4, Depth = 6, Halo = 2)]
    public partial record struct Pad([LookupKey] GridPos At) : IComponent;

    /// <summary>A block of 4 x 3 x 2 cells with a neighbor on each of its six faces.</summary>
    [Tile(Width = 4, Depth = 3, Height = 2, Faces = TileFaces.All)]
    public partial record struct Block([LookupKey] GridPos At) : IComponent;

    public record struct Flow(int X, int Y, int Z);

    private static Entity Make<TCell, TTile>(World world, TTile tile, params int[] wet) where TCell : unmanaged where TTile : struct, IComponent, ITileShape
    {
        var entity = world.CreateEntity(tile);
        var cells = entity.GetOrAdd<DynamicBuffer<TCell>>().SetCount(TTile.Width * TTile.Depth * TTile.Height);
        cells.Clear();
        foreach (int cell in wet) System.Runtime.InteropServices.MemoryMarshal.AsBytes(cells.Slice(cell, 1))[^1] = 1; // the last byte alone
        return entity;
    }

    private static Tile<TCell, TTile> TileOf<TCell, TTile>(Entity entity, [System.Diagnostics.CodeAnalysis.UnscopedRef] out TileNeighbors around)
        where TCell : unmanaged where TTile : struct, IComponent, ITile<GridPos>
    {
        TileNeighbors.Of<TTile, TTile, GridPos>(LookupExtensions.Prepared<TTile, GridPos>(entity.World), entity, out around);
        return new Tile<TCell, TTile>(entity, in around);
    }

    [Test]
    public void RowsNamesTheRowsACellOfAnySizeReaches()
    {
        Check<byte>();
        Check<short>();
        Check<int>();
        Check<long>();
        Check<Flow>();                                // 12 bytes
        Check<(long, long)>();

        static void Check<TCell>() where TCell : unmanaged
        {
            using var world = new World();
            Make<TCell, Strip>(world, new Strip(new GridPos(0, 0, 0)), 4 * 63 + 2);               // its last row lies north of the middle
            var middle = Make<TCell, Strip>(world, new Strip(new GridPos(0, 0, 1)), 4 * 20 + 3, 4 * 40);
            var south = Make<TCell, Strip>(world, new Strip(new GridPos(0, 0, 2)), 4 * 1);        // not its first row
            string cell = typeof(TCell).Name;
            Assert.That(Rows<TCell, Strip>(middle), Is.EqualTo(new[] { 0, 19, 20, 21, 39, 40, 41 }), cell);
            Assert.That(Rows<TCell, Strip>(south), Is.EqualTo(new[] { 0, 1, 2 }), cell);
            Assert.That(Rows<TCell, Strip>(south, Ones<TCell>()), Is.EqualTo(Enumerable.Range(0, 64)), cell + ": the border west and east of every row");

            Make<TCell, Pad>(world, new Pad(new GridPos(0, 0, 0)), 4 * 4);                        // the second row from its south end
            var pad = Make<TCell, Pad>(world, new Pad(new GridPos(0, 0, 1)));
            Assert.That(Rows<TCell, Pad>(pad), Is.EqualTo(new[] { 0, 1 }), cell);
            Assert.That(Rows<TCell, Pad>(Make<TCell, Pad>(world, new Pad(new GridPos(9, 0, 9)))), Is.Empty, cell);
        }

        static TCell Ones<TCell>() where TCell : unmanaged
        {
            var cell = default(TCell);
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<TCell>(ref cell))[^1] = 1;
            return cell;
        }
    }

    private static List<int> Rows<TCell, TTile>(Entity entity, TCell border = default) where TCell : unmanaged where TTile : struct, IComponent, ITile<GridPos>
    {
        var tile = TileOf<TCell, TTile>(entity, out _);
        tile.ExchangeHalo(0, 0, border);
        var rows = new List<int>();
        foreach (var row in tile.Rows(TileStencil.Layer)) rows.Add(row.Z);
        return rows;
    }

    [Test]
    public void ACopyMadeBeforeTheExchangeReadsTheSameTexture()
    {
        using var world = new World();
        var block = Make<int, Block>(world, new Block(new GridPos(0, 0, 0)));
        var above = Make<int, Block>(world, new Block(new GridPos(0, 1, 0)));
        for (int i = 0; i < 24; i++)
        {
            block.Get<DynamicBuffer<int>>().AsSpan()[i] = i;
            above.Get<DynamicBuffer<int>>().AsSpan()[i] = 100 + i;
        }

        var tile = TileOf<int, Block>(block, out _);
        var early = tile;
        tile.ExchangeHalo(1, 1);
        for (int y = 0; y <= 2; y++)
            for (int z = -1; z <= 3; z++)
                for (int x = -1; x <= 4; x++)
                    Assert.That(early[x, y, z], Is.EqualTo(tile[x, y, z]), $"({x}, {y}, {z})");
        Assert.That((early[2, 2, 1], early.At(new TileRow<Block>(1, 2))[1, 0, 0]), Is.EqualTo((106, 21)));

        foreach (bool copied in new[] { true, false })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Cell(5, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Cell(0, 1, -2));
            Assert.Throws<ArgumentOutOfRangeException>(() => Cell(0, 3, 0), "two layers over the one exchanged");
            Assert.Throws<ArgumentOutOfRangeException>(() => Row(0, 0), "a layer not exchanged");
            Assert.Throws<ArgumentOutOfRangeException>(() => Row(1, 3));

            void Cell(int x, int y, int z)
            {
                var read = Exchanged(out var first, out _);
                _ = copied ? first[x, y, z] : read[x, y, z];
            }

            void Row(int y, int z)
            {
                var read = Exchanged(out var first, out _);
                _ = copied ? first.At(new TileRow<Block>(y, z)) : read.At(new TileRow<Block>(y, z));
            }
        }

        Tile<int, Block> Exchanged([System.Diagnostics.CodeAnalysis.UnscopedRef] out Tile<int, Block> first, [System.Diagnostics.CodeAnalysis.UnscopedRef] out TileNeighbors around)
        {
            var read = TileOf<int, Block>(block, out around);
            first = read;
            read.ExchangeHalo(1, 1);
            return read;
        }
    }

    [Test]
    public void TheNeighborAcrossEachFaceIsFoundByItsFace()
    {
        using var world = new World();
        var middle = Make<int, Block>(world, new Block(new GridPos(0, 0, 0)));
        var below = Make<int, Block>(world, new Block(new GridPos(0, -1, 0)));
        var above = Make<int, Block>(world, new Block(new GridPos(0, 1, 0)));
        var tile = TileOf<int, Block>(middle, out _);
        Assert.That((tile.Beside(TileFaces.Below), tile.Beside(TileFaces.Above), tile.Beside(TileFaces.North)), Is.EqualTo((below.Id, above.Id, default(EntityId))));
        Assert.Throws<ArgumentOutOfRangeException>(() => TileOf<int, Block>(middle, out _).Beside(TileFaces.North | TileFaces.South));
        Assert.Throws<ArgumentException>(() => TileNeighbors.Of<Block, Block, GridPos>(null, middle, out _), "no index of the grid");
    }

    public record struct Level(int V);

    /// <summary>A step whose sweeps after the first read other layers than it: each continues on the texture the first made.</summary>
    [EcsSystem]
    public ref struct NarrowingSweeps
    {
        [ForEach, GaussSeidel]
        static void Settle(ref Tile<Level, Block> levels)
        {
            levels.ExchangeHalo(0, levels.Sweep == 0 ? 1 : 0);
            foreach (var row in levels.Rows(TileStencil.Layer))
            {
                var cells = levels.At(row);
                var into = levels.Write(row);
                for (int x = 0; x < 4; x++) into[x] = new Level(Math.Max(cells[x, 0, 0].V, cells[x - 1, 0, 0].V));
            }
        }
    }

    [Test]
    public void SweepsThatExchangeOtherLayersThanTheFirstThrow()
    {
        using var world = new World();
        Make<Level, Block>(world, new Block(new GridPos(0, 0, 0)), 0);
        world.AddSystem<NarrowingSweeps>();
        var error = Assert.Catch(() => world.Update());
        Assert.That(error.GetBaseException().Message, Does.Contain("same layers"));
    }
}
