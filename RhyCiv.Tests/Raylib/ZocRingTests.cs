using System.Numerics;
using Model.Core.Mapping;
using RaylibUI.RunGame.GameControls.Mapping;

namespace RhyCiv.Tests.RaylibUI;

/// <summary>
/// Where the ring drawn around the enemy whose zone of control refused a move
/// sits (#157).
/// <para>
/// The zone has no art, so a blocked move rings the culprit's square for a few
/// seconds. The ring is placed with the arithmetic the map view uses for its
/// elements - the column times the tile width, plus half a tile on the odd rows,
/// less the view's offset, wrapped into the map's width. These tests pin that
/// arithmetic without a GL context, the way the text-legibility tests pin the
/// font sizing.
/// </para>
/// </summary>
public class ZocRingTests
{
    private static Map CreateMap()
    {
        var map = new Map(true, 0)
        {
            Tile = new Tile[10, 10],
            XDim = 10,
            YDim = 10
        };

        var plains = new Terrain { Type = TerrainType.Plains, Specials = [] };
        for (var x = 0; x < map.XDim; x++)
        {
            for (var y = 0; y < map.YDim; y++)
            {
                map.Tile[x, y] = new Tile(x * 2 + (y % 2), y, plains, 1, map, x, new bool[2]);
            }
        }

        return map;
    }

    private static MapDimensions Dim() => new MapDimensions
    {
        TotalWidth = 1280,
        TotalHeight = 640,
        TileWidth = 128,
        TileHeight = 64,
        HalfWidth = 64,
        HalfHeight = 32,
        DiagonalCut = 32
    };

    [Fact]
    public void RingSitsOnTheTilesColumnTimesTileWidth()
    {
        // The tile at C2 (6,2) is column 3 of an even row: no stagger.
        var map = CreateMap();
        var tile = map.TileC2(6, 2);

        var pos = MapControl.ZocRingPosition(tile, 0, Vector2.Zero, Dim(), map.XDim);

        Assert.Equal(new Vector2(3 * 128, 2 * 32), pos);
    }

    [Fact]
    public void RingCarriesTheOddRowStagger()
    {
        // The tile at C2 (5,1) is column 2 of an odd row: half a tile right.
        var map = CreateMap();
        var tile = map.TileC2(5, 1);

        var pos = MapControl.ZocRingPosition(tile, 0, Vector2.Zero, Dim(), map.XDim);

        Assert.Equal(new Vector2(2 * 128 + 64, 1 * 32), pos);
    }

    [Fact]
    public void RingFollowsTheViewOffsetAndColumnShift()
    {
        // Column 3 with the map shifted by two columns is column 2 on screen,
        // then the view offset is taken off.
        var map = CreateMap();
        var tile = map.TileC2(6, 2);

        var pos = MapControl.ZocRingPosition(tile, 2, new Vector2(10, 5), Dim(), map.XDim);

        Assert.Equal(new Vector2(2 * 128 - 10, 2 * 32 - 5), pos);
    }

    [Fact]
    public void RingWrapsARoundTheMapsLeftEdge()
    {
        // Column 0 with the map shifted by two columns wraps to the last column.
        var map = CreateMap();
        var tile = map.TileC2(0, 2);

        var pos = MapControl.ZocRingPosition(tile, 2, Vector2.Zero, Dim(), map.XDim);

        Assert.Equal(new Vector2(9 * 128, 2 * 32), pos);
    }
}