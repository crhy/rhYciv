using System.Numerics;
using Model.Core.Mapping;
using RhyCiv.Engine;

namespace RaylibUtils;

/// <summary>
/// The map's pure geometry: how zoom scales the grid, where a tile sits on
/// screen, which tile is under a point of the view, and where the rows of the
/// diamond grid start and end within the view.
/// <para>
/// These were spread through the render path -- <c>ImageUtils</c>,
/// <c>GameScreen</c>, <c>MapControl</c> and <c>BaseGameView</c> -- so the only
/// way to check them was to play the game. They are the shape of the Civ II
/// grid: rows staggered by half a tile, rows overlapping by half a tile, the
/// east-west seam wrapped on a round world and clamped on a flat one, and the
/// diagonal cut that decides which row owns a point near a tile's corner. They
/// live here so they can be unit tested (RhyCiv.Tests/Raylib/MapMathTests).
/// </para>
/// </summary>
public static class MapMath
{
    /// <summary>
    /// How much bigger one step of zoom draws the map.
    /// </summary>
    /// <remarks>
    /// A constant proportion, so a step of the wheel does the same thing wherever
    /// you happen to be. The scale used to be linear in (8 + zoom) / 8, which made
    /// the steps wildly uneven: from the furthest out, one step *doubled* the
    /// scale, while up close one step changed it by two and a half per cent. That
    /// is a factor of nearly forty between the biggest step and the smallest, and
    /// it is what "the zoom is all over the place" describes -- zoomed out it
    /// leaps, zoomed in the wheel appears to do nothing.
    /// <para>
    /// At 1.09 a step is nine per cent and eight of them double the scale. The
    /// reachable range is kept roughly as it was, about an eighth up to five
    /// times, by moving the ends of the zoom range to suit (see GameScreen).
    /// </para>
    /// </remarks>
    public const double ZoomStep = 1.09;

    /// <summary>The factor the grid is drawn at for a zoom level.</summary>
    public static float ZoomScale(int zoom) => (float)Math.Pow(ZoomStep, zoom);

    /// <summary>
    /// Source pixels to compose per logical tile pixel: enough to cover the zoom
    /// and the display's own density, so nothing is ever upscaled on the way to
    /// the screen.
    /// </summary>
    /// <remarks>
    /// Doubling bands rather than an exact match: rebuilding a terrain set
    /// resizes every base texture and recomposes every overlay, so it must not
    /// happen on each notch of the mouse wheel.
    /// </remarks>
    public static int TerrainRenderScaleFor(int zoom, double displayScaleFactor, int maximumRenderScale)
    {
        var drawnScale = ZoomScale(zoom) * displayScaleFactor;

        var scale = 1;
        while (scale < drawnScale && scale < maximumRenderScale)
        {
            scale *= 2;
        }

        return Math.Clamp(scale, 1, maximumRenderScale);
    }

    /// <summary>
    /// Where the centre of a tile sits in the view, in the view's own pixels,
    /// with the view's offset taken off. <paramref name="xshift"/> is the map's
    /// half-tile column shift at the seam; the column is wrapped into the map's
    /// width, so a tile just past the seam centre on the far side.
    /// </summary>
    public static Vector2 TileCenter(Tile tile, MapDimensions dimensions, int xshift, Vector2 offsets)
    {
        var column = Utils.WrapNumber(tile.XIndex - xshift / 2, tile.Map.XDim);
        return new Vector2(
            column * dimensions.TileWidth + tile.Odd * dimensions.HalfWidth + dimensions.HalfWidth,
            tile.Y * dimensions.HalfHeight + dimensions.HalfHeight) - offsets;
    }

    /// <summary>
    /// The tile under a point of the view, given in the view's own coordinates
    /// -- inside the padding rather than outside it -- plus the view's offset.
    /// Returns null when the point is past the map's first or last row.
    /// <para>
    /// The row is the point's y divided by the half tile height, because rows
    /// overlap by half a tile; an odd row's columns are shifted by half a tile
    /// width, so the point is shifted back before the column is worked out. The
    /// seam wraps on a round world (a column past the last wraps to the first)
    /// and is clamped on a flat one. Near a tile's left or right corner the
    /// diagonal cut decides whether the point belongs to the row above: the cut
    /// is the triangle at the corner of the diamond, <c>HalfHeight * HalfWidth</c>
    /// at the shipped tile size.
    /// </para>
    /// </summary>
    public static (int X, int Y)? ScreenToTile(Vector2 inView, Vector2 offsets, MapDimensions dimensions,
        bool flat, int mapWidth, int mapHeight, int xshift, int xdim)
    {
        var clickedTilePosition = inView + offsets;
        var y = Math.DivRem((int)clickedTilePosition.Y, dimensions.HalfHeight, out var yRemainder);
        var odd = y % 2 == 1;
        var clickX = (int)(odd ? clickedTilePosition.X - dimensions.HalfWidth : clickedTilePosition.X);
        if (clickX < 0)
        {
            clickX = flat ? 0 : clickX + dimensions.TotalWidth;
        }
        else if (clickX > dimensions.TotalWidth)
        {
            clickX = flat ? dimensions.TotalWidth - 1 : clickX - dimensions.TotalWidth;
        }

        var x = Math.DivRem(clickX, dimensions.TileWidth, out var xRemainder);

        if (xRemainder < dimensions.HalfWidth && y > 0)
        {
            if (yRemainder * dimensions.HalfWidth + xRemainder * dimensions.HalfHeight < dimensions.DiagonalCut)
            {
                y -= 1;
                if (!odd)
                {
                    x -= 1;
                    if (x < 0)
                    {
                        x = flat ? 0 : mapWidth - 1;
                    }
                }
            }
        }
        else if (xRemainder > dimensions.HalfWidth)
        {
            if ((dimensions.TileWidth - xRemainder) * dimensions.HalfHeight + yRemainder * dimensions.HalfWidth < dimensions.DiagonalCut)
            {
                y -= 1;
                if (odd)
                {
                    x += 1;
                    if (x == mapWidth)
                    {
                        x = flat ? x - 1 : 0;
                    }
                }
            }
        }

        if (0 <= y && y < mapHeight)
        {
            return (Utils.WrapNumber(2 * x + xshift, 2 * xdim) / 2, y);
        }

        return null;
    }

    /// <summary>
    /// The x a row of diamonds starts at: the view's offset taken off, plus half
    /// a tile for an odd row's stagger. On a round world narrower than the view
    /// the row is shifted by one map width so the seam shows on the side the
    /// world ends at; a flat world never shifts.
    /// </summary>
    public static float RowStartX(int parity, float offsetX, float halfWidth, float totalWidth, float viewWidth, bool flat)
    {
        var xpos = -offsetX + parity * halfWidth;
        if (!flat && xpos + totalWidth < viewWidth)
        {
            xpos = viewWidth >= totalWidth ? xpos : xpos + totalWidth;
        }
        return xpos;
    }

    /// <summary>
    /// The y of the top edge of a row of the grid, given the view's offset: rows
    /// sit one half tile height apart, and the offset is where the view is on
    /// the map.
    /// </summary>
    public static float RowTop(int row, float offsetY, float halfHeight) => row * halfHeight - offsetY;
}