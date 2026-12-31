using System.Numerics;
using Model.Core.Mapping;
using RaylibUtils;
using RhyCiv.Tests.TestFiles;
using RhyCiv.Engine;
using RaylibUI.RunGame;

namespace RhyCiv.Tests.RaylibUI;

/// <summary>
/// The map's geometry, checked as maths rather than by playing (#67, review
/// section 4: the zoom, tile-to-screen and screen-to-tile transforms and the
/// visible rows are pure functions and belong under test).
/// <para>
/// The grid is Civ II's: rows staggered by half a tile, rows overlapping by half
/// a tile, the east-west seam wrapped on a round world and clamped on a flat
/// one, and a diagonal cut that decides which row owns a point near a tile's
/// corner. The numbers are the shipped tile size -- 64x32 tiles, half 32x16,
/// diagonal cut 32*16 -- so the tests pin the shape the renderer actually draws.
/// Only pure arithmetic is used; nothing here P/Invokes raylib.
/// </para>
/// </summary>
public class MapMathTests
{
    private const int TileWidth = 64;
    private const int TileHeight = 32;
    private const int HalfWidth = 32;
    private const int HalfHeight = 16;
    private const int DiagonalCut = HalfWidth * HalfHeight;

    private static MapDimensions Dimensions(int mapWidth) => new()
    {
        TotalWidth = mapWidth * TileWidth,
        TotalHeight = 100 * HalfHeight + HalfHeight,
        HalfHeight = HalfHeight,
        TileHeight = TileHeight,
        TileWidth = TileWidth,
        HalfWidth = HalfWidth,
        DiagonalCut = DiagonalCut,
    };

    [Fact]
    public void ZoomIsOneAtZeroAndGrowsWithEveryStep()
    {
        Assert.Equal(1f, MapMath.ZoomScale(0));

        for (var zoom = GameScreen.MinimumZoom; zoom < GameScreen.MaximumZoom; zoom++)
        {
            Assert.True(MapMath.ZoomScale(zoom + 1) > MapMath.ZoomScale(zoom),
                $"zoom {zoom + 1} should draw bigger than zoom {zoom}");
        }
    }

    [Fact]
    public void TheZoomRangeIsRoughlyAnEighthToFiveTimes()
    {
        // The range was kept roughly as it was when the steps were made even:
        // about an eighth of the authored size at the far end, about five times
        // at the near end (the comment on MapMath.ZoomStep).
        Assert.InRange((double)MapMath.ZoomScale(GameScreen.MinimumZoom), 0.1, 0.15);
        Assert.InRange((double)MapMath.ZoomScale(GameScreen.MaximumZoom), 4.5, 6.0);
    }

    [Fact]
    public void TerrainRenderScaleCoversTheDrawnScaleInBandsOfTwo()
    {
        for (var zoom = GameScreen.MinimumZoom; zoom <= GameScreen.MaximumZoom; zoom++)
        {
            var scale = MapMath.TerrainRenderScaleFor(zoom, 1.0, 8);

            Assert.InRange(scale, 1, 8);
            Assert.Contains(scale, new[] { 1, 2, 4, 8 });

            // Either the band covers what the zoom draws, or the ceiling was hit.
            Assert.True(scale >= MapMath.ZoomScale(zoom) || scale == 8);
        }

        // A display twice as dense asks for one band up at zoom 0; the furthest
        // zoom asks for the ceiling.
        Assert.Equal(2, MapMath.TerrainRenderScaleFor(0, 2.0, 8));
        Assert.Equal(8, MapMath.TerrainRenderScaleFor(GameScreen.MaximumZoom, 1.0, 8));
    }

    [Theory]
    [InlineData(32, 16, 0, 0)]      // centre of tile (0, 0), even row
    [InlineData(96, 16, 1, 0)]      // centre of tile (1, 0)
    [InlineData(256, 32, 3, 1)]     // centre of tile (3, 1), odd row
    [InlineData(384, 64, 5, 3)]     // centre of tile (5, 3)
    public void ScreenToTileFindsTheTileUnderAPoint(int x, int y, int expectedX, int expectedY)
    {
        var tile = MapMath.ScreenToTile(new Vector2(x, y), Vector2.Zero, Dimensions(100),
            flat: false, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);

        Assert.NotNull(tile);
        Assert.Equal((expectedX, expectedY), tile.Value);
    }

    [Fact]
    public void ScreenToTileIsNullPastTheLastRow()
    {
        // (32, 1608) sits exactly on a column boundary, so the diagonal cut does
        // not pull it back: row 100 of a 100-row map does not exist.
        var tile = MapMath.ScreenToTile(new Vector2(32, 100 * HalfHeight + 8), Vector2.Zero,
            Dimensions(100), flat: false, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);

        Assert.Null(tile);
    }

    [Fact]
    public void TheDiagonalCutMovesAPointNearACornerToTheRowAbove()
    {
        // Left corner of an odd-row tile on a flat world: the point is inside the
        // corner triangle, so it belongs to the row above, not the row it sits in.
        var flatPoint = MapMath.ScreenToTile(new Vector2(10, 18), Vector2.Zero, Dimensions(100),
            flat: true, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);
        Assert.Equal((0, 0), flatPoint);

        // Right corner of an even-row tile on a round world: same cut, row above,
        // and the column is not shifted because the row it moved to is odd.
        var roundPoint = MapMath.ScreenToTile(new Vector2(45, 36), Vector2.Zero, Dimensions(100),
            flat: false, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);
        Assert.Equal((0, 1), roundPoint);
    }

    [Fact]
    public void TheSeamWrapsOnARoundWorldAndIsClampedOnAFlatOne()
    {
        // Left of the seam on a flat world: clamped to column 0.
        var flatEdge = MapMath.ScreenToTile(new Vector2(-10, 5), Vector2.Zero, Dimensions(100),
            flat: true, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);
        Assert.Equal((0, 0), flatEdge);

        // The same point on a round world wraps to the far side -- and the cut
        // then pulls it above the first row, which a 100-row map does not have.
        var roundEdge = MapMath.ScreenToTile(new Vector2(-10, 5), Vector2.Zero, Dimensions(100),
            flat: false, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);
        Assert.Null(roundEdge);

        // One tile past the right edge wraps to column 0, row 0.
        var wrapped = MapMath.ScreenToTile(new Vector2(100 * TileWidth + HalfWidth, HalfHeight),
            Vector2.Zero, Dimensions(100), flat: false, mapWidth: 100, mapHeight: 100, xshift: 0, xdim: 100);
        Assert.Equal((0, 0), wrapped);
    }

    [Fact]
    public void TileCenterAndScreenToTileAgreeOnEveryTileOfTheGeneratedMaps()
    {
        // The two transforms are inverses: the centre of a tile, given back to
        // the hit test, finds that tile. Checked on the real generated maps, for
        // every tile, with the seam shift both even and odd and the view offset
        // off the map's origin -- the offsets cancel between the two calls.
        var (game, _, _) = CleanRoomGameFactory.CreateGame();

        foreach (var map in game.Maps)
        {
            var dimensions = new MapDimensions
            {
                TotalWidth = map.Tile.GetLength(0) * TileWidth,
                TotalHeight = map.Tile.GetLength(1) * HalfHeight + HalfHeight,
                HalfHeight = HalfHeight,
                TileHeight = TileHeight,
                TileWidth = TileWidth,
                HalfWidth = HalfWidth,
                DiagonalCut = DiagonalCut,
            };

            foreach (var xshift in new[] { 0, 4 })
            {
                foreach (var offsets in new[] { Vector2.Zero, new Vector2(17f, 9f) })
                {
                    for (var y = 0; y < map.Tile.GetLength(1); y++)
                    {
                        for (var x = xshift / 2 + 1; x < map.Tile.GetLength(0) - 1; x++)
                        {
                            var tile = map.Tile[x, y];
                            var center = MapMath.TileCenter(tile, dimensions, xshift, offsets);
                            var found = MapMath.ScreenToTile(center, offsets, dimensions,
                                map.Flat, map.Tile.GetLength(0), map.Tile.GetLength(1), xshift, map.XDim);

                            Assert.NotNull(found);
                            Assert.Equal((tile.XIndex, tile.Y), found.Value);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void RowStartXStaggersOddRowsAndWrapsTheSeam()
    {
        // Even row, offset off the left edge: the row starts where the offset says.
        Assert.Equal(-10f, MapMath.RowStartX(0, 10f, HalfWidth, 6400f, 768f, flat: false));
        // Odd row: half a tile further right.
        Assert.Equal(22f, MapMath.RowStartX(1, 10f, HalfWidth, 6400f, 768f, flat: false));
        // A flat world never shifts, odd row included.
        Assert.Equal(22f, MapMath.RowStartX(1, 10f, HalfWidth, 6400f, 768f, flat: true));
        // Round world narrower than the view: no shift, the seam is visible.
        Assert.Equal(0f, MapMath.RowStartX(0, 0f, HalfWidth, 100f, 768f, flat: false));
        // Round world wider than the view with the row short of filling it: the
        // row is shifted by one map width so the far side shows.
        Assert.Equal(700f, MapMath.RowStartX(0, 300f, HalfWidth, 1000f, 768f, flat: false));
    }

    [Fact]
    public void RowTopIsTheRowEdgeMinusTheViewOffset()
    {
        Assert.Equal(38f, MapMath.RowTop(3, 10f, HalfHeight));
        Assert.Equal(-16f, MapMath.RowTop(-1, 0f, HalfHeight));
    }
}