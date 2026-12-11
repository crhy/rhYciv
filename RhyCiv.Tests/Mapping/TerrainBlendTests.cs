using Model.Core.Mapping;
using Model.ImageSets;
using Model.Images;
using Raylib_CSharp.Images;
using System.Reflection;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// rq08 item 2 (rhY, 2026-12-10): "Grassland, plains and desert meet in sharp
/// diamond steps with no blending, so the map reads as a checkerboard … Coasts are
/// already blended; use the same idea." The land dither is the same per-edge blend
/// mask the coast uses: where two terrains meet, <see cref="TerrainLoader"/> builds
/// each terrain's quadrant feathered so the neighbour's ground bleeds across the
/// shared diamond edge and fades toward the tile centre, and the two tiles either
/// side of the edge agree on one wandering border line. These tests read that
/// feather back off the built dither maps: the neighbour's terrain must be strongest
/// along the shared edge and gone by the centre, which is what stops the map reading
/// as a quilt of hard diamonds.
/// </summary>
public class TerrainBlendTests
{
    /// <summary>TerrainType.Ocean is 10, so every per-terrain array needs 11 cells.</summary>
    private const int TerrainCells = 11;

    [Fact]
    public void FeatheredDither_BlendsTheNeighbourTerrainAcrossTheSharedEdge()
    {
        var terrain = Art();

        // The north-east edge dither for desert: the ground a tile paints where its
        // north-east neighbour is desert. DitherMaps[0] is the NE quadrant.
        var desert = (int)TerrainType.Desert;
        var quadrant = terrain.DitherMaps[0].Images[desert];
        var colours = quadrant.LoadColors();
        var w = quadrant.Width;
        var h = quadrant.Height;

        // The feather's ground-space distance for this quadrant: 0 at the tile
        // centre, 1 along the diamond edge the two tiles share. Replicated here so
        // the alpha can be binned by how far it sits from that edge.
        double edge = 0;
        double centre = 0;
        var edgeCount = 0;
        var centreCount = 0;
        for (var py = 0; py < h; py++)
        {
            var tileY = (py + 0.5) / h * 16.0;
            var ny = tileY / 16.0 - 1.0;
            for (var px = 0; px < w; px++)
            {
                var tileX = 32 + (px + 0.5) / w * 32.0;
                var nx = tileX / 32.0 - 1.0;
                var d = Math.Abs(nx) + Math.Abs(ny);
                var alpha = colours[py * w + px].A / 255.0;
                if (d >= 0.8 && d <= 1.0)
                {
                    edge += alpha;
                    edgeCount++;
                }
                else if (d <= 0.2)
                {
                    centre += alpha;
                    centreCount++;
                }
            }
        }

        var edgeAlpha = edgeCount > 0 ? edge / edgeCount : 0;
        var centreAlpha = centreCount > 0 ? centre / centreCount : 0;
        Console.Error.WriteLine(
            $"NE desert dither {w}x{h}: alpha near the shared edge {edgeAlpha:F3}, " +
            $"near the tile centre {centreAlpha:F3}");

        Assert.True(edgeCount > 0 && centreCount > 0, "the dither quadrant has no edge or centre pixels");
        Assert.True(centreAlpha < 0.05,
            $"the neighbour's terrain reaches the tile centre (alpha {centreAlpha:F3}); it should fade out");
        Assert.True(edgeAlpha > centreAlpha + 0.1,
            $"the neighbour's terrain is not concentrated at the shared edge (edge {edgeAlpha:F3}, " +
            $"centre {centreAlpha:F3}); the join would read as a hard diamond step");

        Image.UnloadColors(colours);
        quadrant.Unload();
    }

    /// <summary>
    /// The terrain set the game builds at scale 2 through the same loader calls, then
    /// the feathered dither maps the coast-style blend is cut from.
    /// </summary>
    private static TerrainSet Art()
    {
        Directory.SetCurrentDirectory(FindRepositoryRoot());

        var terrain = new TerrainSet(64, 32, 2);
        terrain.BaseTiles = new IImageSource[TerrainCells];
        var applied = (bool)Invoke("ApplyFossTerrainTextures", terrain, 0, null)!;
        Assert.True(applied, "the bundled FOSS terrain art did not load");
        terrain.HighResBaseTiles = applied;

        var mask = Image.GenColor(64, 32, Raylib_CSharp.Colors.Color.Blank);
        terrain.DitherMaps = new[]
        {
            Feather(mask, terrain.BaseTiles, 32, 0),
            Feather(mask, terrain.BaseTiles, 32, 16),
            Feather(mask, terrain.BaseTiles, 0, 16),
            Feather(mask, terrain.BaseTiles, 0, 0),
        };
        mask.Unload();

        Assert.Equal(4, terrain.DitherMaps.Length);
        return terrain;
    }

    private static DitherMap Feather(Image mask, IImageSource[] baseTiles, int offsetX, int offsetY) =>
        (DitherMap)Invoke("BuildDitherMaps", mask, baseTiles, offsetX, offsetY, null, true)!;

    private static object? Invoke(string name, params object[] args)
    {
        var method = typeof(RhyCiv.UI.Classic.ImageLoader.TerrainLoader).GetMethod(name,
            BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"TerrainLoader.{name} not found");
        return method.Invoke(null, args);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}