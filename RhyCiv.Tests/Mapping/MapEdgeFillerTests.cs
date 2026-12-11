using Model.ImageSets;
using Model.Images;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Images;
using Raylib_CSharp.Transformations;
using RaylibUI.RunGame.GameControls.Mapping;
using RaylibUI.RunGame.GameControls.Mapping.Views;
using RaylibUtils;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// rq08 item 3 (rhY, 2026-12-10): "A white sawtooth strip with black triangles
/// under it along the whole bottom row. The polar row should end in a straight
/// or naturally ragged glacier edge with no black triangles inside the map
/// frame."
/// <para>
/// The world ends at its first and last rows, and the view can run past either
/// edge: the black view background then showed through the diamond grid's gaps
/// as a band and triangles under the polar row. BaseGameView now continues the
/// grid past the edges with plain ocean tiles. This test lays three polar rows
/// onto a black frame, fills both edges through the real art path, and reads
/// the pixels back: nothing inside the frame may read as the background black.
/// Only CPU-side image work is used; uploading the texture P/Invokes raylib.
/// </para>
/// </summary>
public class MapEdgeFillerTests
{
    // Twelve tiles across the frame, and one column past it -- the map's own
    // width is many columns past the view, which is what lets the grid tile the
    // frame's right edge. OffsetX puts both parities' diamonds flush against
    // the frame's left edge.
    private const int ViewWidth = 768;
    private const int ColumnCount = 13;
    private const int TileWidth = 64;
    private const int TileHeight = 32;
    private const int HalfWidth = 32;
    private const int HalfHeight = 16;
    private const int OffsetX = 32;
    private const int TotalWidth = ColumnCount * TileWidth;

    /// <summary>Three polar rows, so the map's own bottom tips sit well above the frame's bottom.</summary>
    private const int PolarRows = 3;

    private const int ViewHeight = 100;

    [Fact]
    public void ThePolarRowEndsInOceanWithNoBlackInsideTheFrame()
    {
        var repository = FindRepositoryRoot();
        var ocean = LoadArt(repository, "ocean.png");
        var terrain = new TerrainSet(TileWidth, TileHeight)
        {
            HighResBaseTiles = true,
            Sea = [new MemoryStorage(ocean, "rq08-filler-ocean")],
        };

        var glacier = LoadArt(repository, "glacier.png");
        var frame = Image.GenColor(ViewWidth, ViewHeight, Color.Black);

        // The three polar rows the map itself draws: the same stagger and
        // placement BaseGameView uses, drawn through the real diamond art.
        for (var row = 0; row < PolarRows; row++)
        {
            var ypos = row * HalfHeight;
            var xpos = -OffsetX + row % 2 * HalfWidth;
            for (var col = 0; col < ColumnCount; col++)
            {
                frame.Draw(glacier, new Rectangle(0, 0, glacier.Width, glacier.Height),
                    new Rectangle(xpos, ypos, TileWidth, TileHeight), Color.White);
                xpos += TileWidth;
            }
        }

        // offsetY 0 puts the first row's top edge on the view's top edge and
        // the last row's tips two half-heights above the frame's bottom: both
        // map edges run past the frame, and both must come out filled.
        BaseGameView.DrawEdgeFiller(frame, terrain, Dimensions(), 1f, OffsetX, 0f,
            PolarRows, 0, ColumnCount, flat: false, ViewWidth, ViewHeight);

        // Nothing inside the frame may read as the background black: the polar
        // rows, the filler above the first row and the filler below the last
        // tile the frame completely. The two-pixel margin keeps the frame's own
        // edge rasterisation out of the count.
        var colours = frame.LoadColors();
        var black = new List<string>();
        for (var y = 2; y < ViewHeight - 2 && black.Count <= 12; y++)
        {
            for (var x = 2; x < ViewWidth - 2; x++)
            {
                var colour = colours[y * ViewWidth + x];
                if (colour.R == 0 && colour.G == 0 && colour.B == 0)
                {
                    black.Add($"({x},{y})");
                }
            }
        }

        Image.UnloadColors(colours);
        frame.Unload();

        Assert.True(black.Count == 0,
            $"the map edge still shows the black background at {string.Join(", ", black)}");
    }

    private static MapDimensions Dimensions() => new()
    {
        TotalWidth = TotalWidth,
        TotalHeight = (PolarRows + 1) * HalfHeight + HalfHeight,
        HalfHeight = HalfHeight,
        TileHeight = TileHeight,
        TileWidth = TileWidth,
        HalfWidth = HalfWidth,
        DiagonalCut = 0,
    };

    private static Image LoadArt(string repository, string file)
    {
        var path = Path.Combine(repository, "RaylibUI", "FOSSart", "Terrain", file);
        Assert.True(File.Exists(path), $"missing art: {path}");
        return Images.LoadImageFromFile(path).Image;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "RaylibUI")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}