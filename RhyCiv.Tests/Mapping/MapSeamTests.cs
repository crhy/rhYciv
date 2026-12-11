using Model.Core.Mapping;
using Model.ImageSets;
using Model.Images;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Tests.TestFiles;
using RaylibUI;
using RaylibUI.RunGame.GameControls.Mapping;
using RaylibUtils;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Images;
using System.Reflection;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// rq08 item 4 (rhY, 2026-12-10): "Thin lines show between water tiles … Find
/// whether these are texture-bleed or half-pixel seams … and fix them." The test
/// composes a flat-ocean map the way the map does -- every tile an ocean tile
/// picking its sea variant from its own (X + Y) / 2 and (X - Y) / 2 -- then draws
/// two screen-adjacent tiles where BaseGameView draws them (resize to the drawn
/// size, blend onto the black canvas at the grid offsets) and reads the pixels
/// back along their shared diamond edge. A seam that shows as a line is a gap
/// where the canvas shows through; the assertion is that there is none.
/// </summary>
public class MapSeamTests
{
    [Fact]
    public void FlatOcean_HasNoSeamPixelsAlongSharedTileEdges()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];

        // A flat ocean: every tile open sea, nothing revealed only by knowledge.
        foreach (var tile in map.Tile)
        {
            if (tile is null)
            {
                continue;
            }

            tile.Terrain.Type = TerrainType.Ocean;
            tile.CityHere = null;
            tile.Improvements.Clear();
        }

        map.MapRevealed = true;

        Directory.SetCurrentDirectory(FindRepositoryRoot());
        var terrain = new Model.ImageSets.TerrainSet(64, 32, 2);
        terrain.BaseTiles = new IImageSource[11];
        var applied = (bool)Invoke("ApplyFossTerrainTextures", terrain, 0, null)!;
        Assert.True(applied);
        terrain.HighResBaseTiles = applied;
        Invoke("LoadShore", terrain);

        var (a, b) = PickAdjacentOceanTiles(map);

        var aDetails = MapImage.MakeTileGraphic(a, map, terrain, game, game.Players[1].Civilization.Id);
        var bDetails = MapImage.MakeTileGraphic(b, map, terrain, game, game.Players[1].Civilization.Id);

        foreach (var zoom in new[] { 2, 8 })
        {
            // The same truncation GetDimensions applies, field by field.
            var tileW = terrain.TileWidth.ZoomScale(zoom);
            var tileH = terrain.TileHeight.ZoomScale(zoom);
            var halfW = terrain.HalfWidth.ZoomScale(zoom);
            var halfH = terrain.HalfHeight.ZoomScale(zoom);

            var aScaled = aDetails.Image.Copy();
            aScaled.Resize(tileW, tileH);
            var bScaled = bDetails.Image.Copy();
            bScaled.Resize(tileW, tileH);

            var canvas = Image.GenColor(tileW * 2, tileH * 2, Color.Black);

            // A at the origin; the tile sharing A's south-east diamond edge is
            // drawn one row down and one half-tile across (BaseGameView row/col).
            TileCompositor.Blend(canvas, aScaled, 0, 0);
            TileCompositor.Blend(canvas, bScaled, halfW, halfH);

            var colours = canvas.LoadColors();

            // A's south-east edge runs from its right corner (tileW, halfH) to its
            // bottom corner (halfW, tileH); B's north-west edge is the same segment.
            var p1 = new System.Numerics.Vector2(tileW, halfH);
            var p2 = new System.Numerics.Vector2(halfW, tileH);
            var edge = p2 - p1;
            var perp = new System.Numerics.Vector2(edge.Y, -edge.X);
            var perpUnit = System.Numerics.Vector2.Normalize(perp);

            var gaps = 0;
            var samples = 0;
            for (var t = 0.3f; t <= 0.7001f; t += 0.1f)
            {
                var onEdge = p1 + edge * t;
                for (var k = -3; k <= 3; k++)
                {
                    var sx = (int)System.MathF.Round(onEdge.X + perpUnit.X * k);
                    var sy = (int)System.MathF.Round(onEdge.Y + perpUnit.Y * k);
                    if (sx < 0 || sy < 0 || sx >= canvas.Width || sy >= canvas.Height)
                    {
                        continue;
                    }

                    var c = colours[sy * canvas.Width + sx];
                    samples++;
                    if (c.R + c.G + c.B < 40)
                    {
                        gaps++;
                    }
                }
            }

            Console.Error.WriteLine(
                $"zoom {zoom}: tile {tileW}x{tileH} half {halfW}x{halfH}; " +
                $"edge samples {samples}, gap pixels {gaps}");

            Assert.Equal(0, gaps);

            Image.UnloadColors(colours);
            aScaled.Unload();
            bScaled.Unload();
            canvas.Unload();
        }

        aDetails.Image.Unload();
        bDetails.Image.Unload();
    }

    private static object? Invoke(string name, params object[] args)
    {
        var method = typeof(RhyCiv.UI.Classic.ImageLoader.TerrainLoader).GetMethod(name,
            BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"TerrainLoader.{name} not found");
        return method.Invoke(null, args);
    }

    private static (Tile, Tile) PickAdjacentOceanTiles(Map map)
    {
        for (var y = 2; y < map.YDim - 2; y += 2)
        {
            for (var x = 1; x < map.XDim - 1; x++)
            {
                var a = map.Tile[x, y];
                var b = map.Tile[x, y + 1];
                if (a is null || b is null || a.CityHere is not null || b.CityHere is not null ||
                    a.Special != -1 || b.Special != -1 || a.HasGoodyHut || b.HasGoodyHut)
                {
                    continue;
                }

                return (a, b);
            }
        }

        throw new InvalidOperationException("no adjacent interior tile pair");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("repo root not found");
    }
}