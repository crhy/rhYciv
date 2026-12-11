using System.Numerics;
using Model.ImageSets;
using Raylib_CSharp.Images;
using RaylibUI;
using RaylibUI.RunGame.GameControls.Mapping.Views.ViewElements;
using RaylibUtils;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// rq08 item 1 (rhY, 2026-12-10): "Units do not scale with the map zoom. … the
/// settler figures are about a quarter of the tile's height and the unit shield
/// overlaps the left figure. Units must use the same zoom factor as the terrain,
/// with the shield placed as in Civ II (top-left, not covering the figure)."
/// <para>
/// Measured from the BEFORE captures (docs/screens/rq08, seed 1337): the figure
/// already tracked the terrain's 1.09-per-zoom factor — 36px tall against a 38px
/// tile at zoom 2, 61px against a 64px tile at zoom 8 — so the scale was never
/// the problem; the shield's placement was. These tests pin the zoom arithmetic
/// against regressions (the figure keeps the same share of the tile at every
/// zoom, and fills it rather than a quarter of it) and pin the Civ II placement:
/// the shield in the tile's top-left corner, the figure carried right so the
/// shield covers nothing. Only CPU-side image loads and pure functions are used;
/// the draw paths P/Invoke raylib natives.
/// </para>
/// </summary>
public class UnitMapArtTests
{
    // The FOSS unit art is a 300x300 canvas fitted into the 64x48 logical unit
    // cell (UnitLoader); the tiles are 64x32 (TerrainSet).
    private const int ArtSize = 300;
    private static readonly Vector2 LogicalUnitCell = new(64, 48);
    private const int TileHeight = 32;

    // GetShieldImages resizes the Civ II silhouette to an 18x24 badge.
    private const int ShieldWidth = 18;
    private const int ShieldHeight = 24;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public void TheSettlerFigureKeepsItsShareOfTheTileAtEveryZoom(int zoom)
    {
        var (_, _, _, contentHeight) = SettlerArtContentBox();

        // The same arithmetic the map draws with: the art fitted into the cell,
        // then scaled by the map zoom and clamped to the cell's footprint. The
        // tile takes the same ZoomScale factor, so the share cannot drift with
        // the zoom; the tile's own whole-pixel rounding is the compositor's and
        // lands on every element alike.
        var renderScale = ImageUtils.FittedRenderScale(ArtSize, ArtSize, 0f, LogicalUnitCell);
        var drawScale = TextureElement.FittedDrawScale(
            ImageUtils.ZoomScale(zoom), renderScale, LogicalUnitCell, ArtSize, ArtSize);

        var spriteHeight = ArtSize * drawScale;
        var tileHeight = TileHeight * ImageUtils.ZoomScale(zoom);
        var share = contentHeight * drawScale / tileHeight;

        // The figure fills the tile's height — 196/300 of the 48px cell over the
        // 32px tile — at every zoom, not a quarter of it. The drawn canvas grows
        // with the terrain factor, so the share cannot drift.
        Assert.Equal(LogicalUnitCell.Y * ImageUtils.ZoomScale(zoom), spriteHeight, 1e-2);
        Assert.Equal(contentHeight / (float)ArtSize * LogicalUnitCell.Y / TileHeight, share, 1e-4);
        Assert.True(share > 0.9, $"the figure takes {share:P0} of the tile's height at zoom {zoom}");
    }

    [Fact]
    public void TheMapShieldSitsInTheTilesTopLeftCornerAndCoversNothing()
    {
        // The classic offset the city window and status rows keep.
        var shield = new UnitShield { Offset = new Vector2(2, 4) };

        var mapOffset = ImageUtils.GetMapShieldOffset(shield, LogicalUnitCell.Y);

        // Top-left corner of the tile: two pixels inside the left edge, and the
        // top two pixels inside the tile's top edge — the unit box's top sits
        // 16px above it — with the badge fitting inside the 32px tile.
        Assert.Equal(2f, mapOffset.X);
        Assert.Equal(LogicalUnitCell.Y - TileHeight + 2, mapOffset.Y);
        var shieldTopInTile = mapOffset.Y - (LogicalUnitCell.Y - TileHeight);
        Assert.Equal(2f, shieldTopInTile);
        Assert.True(shieldTopInTile + ShieldHeight <= TileHeight,
            "the shield no longer fits inside the tile's height");

        // The fitted figure is carried right to the shield's right edge, so the
        // leftmost pixel of the art clears the shield.
        var drawnWidth = ArtSize * ImageUtils.FittedRenderScale(ArtSize, ArtSize, 0f, LogicalUnitCell);
        var centred = new Vector2(MathF.Max(0, (LogicalUnitCell.X - drawnWidth) / 2f), 0);
        var figure = ImageUtils.GetMapFigureOffset(centred, drawnWidth, LogicalUnitCell.X,
            mapOffset.X + ShieldWidth);
        Assert.Equal(mapOffset.X + ShieldWidth, figure.X);

        var (contentLeft, _, _, _) = SettlerArtContentBox();
        var figureLeftEdge = figure.X + contentLeft / (float)ArtSize * drawnWidth;
        Assert.True(figureLeftEdge >= mapOffset.X + ShieldWidth,
            $"the shield covers the figure from x={figureLeftEdge}");

        // Art that fills the whole unit rectangle — the classic sheet — keeps its
        // centred placement rather than being pushed off the tile.
        var classic = ImageUtils.GetMapFigureOffset(Vector2.Zero, LogicalUnitCell.X, LogicalUnitCell.X,
            mapOffset.X + ShieldWidth);
        Assert.Equal(Vector2.Zero, classic);
    }

    [Fact]
    public void TheMapDrawsUnitsAtTheTerrainZoomWithTheCornerShield()
    {
        var repository = FindRepositoryRoot();
        var baseGameView = File.ReadAllText(Path.Combine(repository, "RaylibUI", "RunGame",
            "GameControls", "Mapping", "Views", "BaseGameView.cs"));
        var mapControl = File.ReadAllText(Path.Combine(repository, "RaylibUI", "RunGame",
            "GameControls", "Mapping", "MapControl.cs"));
        var imageUtils = File.ReadAllText(Path.Combine(repository, "RaylibUI", "Bitmaps", "ImageUtils.cs"));

        // The unit box is anchored to the tile's bottom at the terrain's zoom …
        Assert.Contains("UnitRectangle.Height.ZoomScale(gameScreen.Zoom)", baseGameView);
        // … and every element on the map is drawn at that same zoom factor.
        Assert.Contains("scale: ImageUtils.ZoomScale(zoom)", mapControl);
        // The corner placement drives the shield, the figure and the counter.
        Assert.Contains("GetMapShieldOffset(shield, active.UnitImages.UnitRectangle.Height)", imageUtils);
        Assert.Contains("GetMapFigureOffset(unitDrawOffset,", imageUtils);
        Assert.Contains("figurePlacement.X + unitTexture.Width * unitRenderScale / 2f", imageUtils);
    }

    private static (int Left, int Top, int Width, int Height) SettlerArtContentBox()
    {
        var path = Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", "Units", "settlers.png");
        Assert.True(File.Exists(path), $"missing settler art: {path}");

        var art = Images.LoadImageFromFile(path).Image;
        var colours = art.LoadColors();
        var minX = art.Width;
        var maxX = -1;
        var minY = art.Height;
        var maxY = -1;
        for (var y = 0; y < art.Height; y++)
        {
            for (var x = 0; x < art.Width; x++)
            {
                if (colours[y * art.Width + x].A > 24)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        Image.UnloadColors(colours);
        return (minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "RaylibUI")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}