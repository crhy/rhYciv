using Model.Core.Mapping;
using Model.ImageSets;
using Model.Images;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.UI.Classic.ImageLoader;
using RaylibUtils;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Images;
using RaylibUI.RunGame.GameControls.Mapping;
using RhyCiv.Tests.TestFiles;
using System.Reflection;

namespace RhyCiv.Tests.Terrains;

/// <summary>
/// rhYciv #155 ("Weird coastal tiles"): the sea tile's land part must be cut from
/// the neighbour's own terrain, not from one fixed grass-and-sand picture. The old
/// sixteen corner pictures "always painted grass and sand whatever the land was"
/// (commit e9823e4b); the fix draws the neighbour's terrain under the shore mask,
/// so a desert coast is desert down to the sand. These tests compose a sea tile
/// through the real art path with a grassland and a desert neighbour and read the
/// pixels back inside the shore mask's cut-out region: the two coasts must differ,
/// and each must be its neighbour's terrain.
/// <para>
/// The neighbours' Terrain objects are replaced, not mutated: the map's ocean
/// tiles share one Terrain instance, so setting .Type on one neighbour and then
/// on another clobbers the first (the edge set [Grassland, Ocean, ...] would end
/// up all-Ocean and the shore mask would be 0).
/// </para>
/// </summary>
public class ShoreNeighbourTerrainTests
{
    private const int TileWidth = 64;
    private const int TileHeight = 32;

    /// <summary>TerrainType.Ocean is 10, so every per-terrain array needs 11 cells.</summary>
    private const int TerrainCells = 11;

    /// <summary>
    /// The eight neighbours run NE, E, SE, S, SW, W, NW, N, so the four corners
    /// (N, E, S, W) sit at these positions -- the same order
    /// <see cref="MapImage"/> reads them in.
    /// </summary>
    private static readonly int[] CornerNeighbourIndices = [7, 1, 3, 5];

    private static readonly Dictionary<int, TerrainSet> _art = new();

    [Fact]
    public void EdgeNeighbourTerrain_IsCutIntoTheSeaTile()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);
        var art = Art(2);

        // Mask 0x01: land on the NE edge only, everything else sea.
        var grass = Compose(tile, map, art, game, TerrainType.Ocean,
            [TerrainType.Grassland, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean],
            [TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean], true);
        var desert = Compose(tile, map, art, game, TerrainType.Ocean,
            [TerrainType.Desert, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean],
            [TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean], true);
        try
        {
            var region = ShoreLandRegion(art, 0x01);
            Assert.True(region.Count > 200, $"only {region.Count} pixels cut out for mask 001");

            var grassMean = MeanColour(grass, region);
            var desertMean = MeanColour(desert, region);
            var grassBase = TerrainBaseMean(art, TerrainType.Grassland);
            var desertBase = TerrainBaseMean(art, TerrainType.Desert);

            // One fixed picture for every land (the old coast) would make the two
            // means identical; the fix must make them differ by the terrain.
            Assert.True(Distance(grassMean, desertMean) > 40,
                $"the grass and desert coasts average to {Fmt(grassMean)} and {Fmt(desertMean)} " +
                $"inside the cut-out (distance {Distance(grassMean, desertMean):0}), the same picture");
            Assert.True(Distance(grassMean, grassBase) < Distance(grassMean, desertBase),
                $"the grassland coast is closer to the desert base {Fmt(desertBase)} than to the " +
                $"grassland base {Fmt(grassBase)}");
            Assert.True(Distance(desertMean, desertBase) < Distance(desertMean, grassBase),
                $"the desert coast is closer to the grassland base {Fmt(grassBase)} than to the " +
                $"desert base {Fmt(desertBase)}");
        }
        finally
        {
            grass.Unload();
            desert.Unload();
        }
    }

    [Fact]
    public void CornerNeighbourTerrain_IsCutIntoTheSeaTile()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);
        var art = Art(2);

        // Mask 0x10: land touching only the N corner (both edges beside it are
        // sea), drawn as the rounded point of the corner tile's own terrain.
        var grass = Compose(tile, map, art, game, TerrainType.Ocean,
            [TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean],
            [TerrainType.Grassland, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean], true);
        var desert = Compose(tile, map, art, game, TerrainType.Ocean,
            [TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean],
            [TerrainType.Desert, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean], true);
        try
        {
            var region = ShoreLandRegion(art, 0x10);
            Assert.True(region.Count > 50, $"only {region.Count} pixels cut out for mask 010");

            var grassMean = MeanColour(grass, region);
            var desertMean = MeanColour(desert, region);
            var desertBase = TerrainBaseMean(art, TerrainType.Desert);
            var grassBase = TerrainBaseMean(art, TerrainType.Grassland);

            Assert.True(Distance(grassMean, desertMean) > 30,
                $"the grass and desert corner coasts average to {Fmt(grassMean)} and {Fmt(desertMean)} " +
                $"inside the cut-out (distance {Distance(grassMean, desertMean):0}), the same picture");
            Assert.True(Distance(grassMean, grassBase) < Distance(grassMean, desertBase),
                $"the grassland corner is closer to the desert base {Fmt(desertBase)} than to the " +
                $"grassland base {Fmt(grassBase)}");
            Assert.True(Distance(desertMean, desertBase) < Distance(desertMean, grassBase),
                $"the desert corner is closer to the grassland base {Fmt(grassBase)} than to the " +
                $"desert base {Fmt(desertBase)}");
        }
        finally
        {
            grass.Unload();
            desert.Unload();
        }
    }

    /// <summary>
    /// The terrain set the game would build at this scale, through the same loader
    /// calls <see cref="TerrainLoader"/> makes: the FOSS terrain diamonds and the
    /// shore block.
    /// </summary>
    private static TerrainSet Art(int renderScale)
    {
        if (_art.TryGetValue(renderScale, out var cached))
        {
            return cached;
        }

        Directory.SetCurrentDirectory(FindRepositoryRoot());

        var terrain = new TerrainSet(TileWidth, TileHeight, renderScale);
        terrain.BaseTiles = new IImageSource[TerrainCells];
        terrain.DitherMaps = Enumerable.Range(0, 4)
            .Select(_ => new DitherMap
            {
                X = 0,
                Y = 0,
                Images = Enumerable.Range(0, TerrainCells)
                    .Select(_ => Image.GenColor(TileWidth, TileHeight, Color.Blank))
                    .ToArray(),
            })
            .ToArray();

        var applied = (bool)Invoke("ApplyFossTerrainTextures", terrain, 0, null)!;
        Assert.True(applied, "the bundled FOSS terrain art did not load");
        terrain.HighResBaseTiles = applied;

        Invoke("LoadShore", terrain);
        Assert.Equal(256, terrain.Shore.Length);
        Assert.Equal(256, terrain.ShoreLand.Length);

        _art[renderScale] = terrain;
        return terrain;
    }

    private static object? Invoke(string name, params object[] args)
    {
        var method = typeof(TerrainLoader).GetMethod(name,
            BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"TerrainLoader.{name} not found");
        return method.Invoke(null, args);
    }

    /// <summary>
    /// Sets the sea tile and its neighbours up as asked and composes the tile
    /// exactly as the map view does. The neighbours get fresh Terrain objects (the
    /// map's ocean tiles share one instance), and everything the tile and its
    /// neighbours carry is put back afterwards.
    /// </summary>
    private static Image Compose(Tile target, Map map, TerrainSet art, Game game,
        TerrainType targetType, TerrainType[]? edgeTypes, TerrainType[]? cornerTypes, bool revealed)
    {
        var direct = map.DirectNeighbours(target, true).ToArray();
        var ring = map.Neighbours(target, nullForInvalid: true).ToArray();

        var touched = new List<Tile>();
        void Remember(Tile? tile)
        {
            if (tile != null && !touched.Contains(tile))
            {
                touched.Add(tile);
            }
        }

        Remember(target);
        foreach (var neighbour in direct)
        {
            Remember(neighbour);
        }

        foreach (var neighbour in ring)
        {
            Remember(neighbour);
        }

        var before = touched
            .Select(tile => (Tile: tile, Terrain: tile.Terrain))
            .ToArray();
        var wasRevealed = map.MapRevealed;

        try
        {
            target.Terrain = new Terrain { Type = targetType };

            if (edgeTypes != null)
            {
                for (var edge = 0; edge < 4 && edge < direct.Length; edge++)
                {
                    direct[edge]!.Terrain = new Terrain { Type = edgeTypes[edge] };
                }
            }

            if (cornerTypes != null)
            {
                for (var corner = 0; corner < 4; corner++)
                {
                    var neighbour = ring[CornerNeighbourIndices[corner]];
                    if (neighbour != null)
                    {
                        neighbour.Terrain = new Terrain { Type = cornerTypes[corner] };
                    }
                }
            }

            map.MapRevealed = revealed;

            var details = MapImage.MakeTileGraphic(target, map, art, game,
                game.Players[1].Civilization.Id);
            return details.Image;
        }
        finally
        {
            foreach (var (tile, terrain) in before)
            {
                tile.Terrain = terrain;
            }

            map.MapRevealed = wasRevealed;
        }
    }

    /// <summary>
    /// The pixels of the composed tile that fall inside the shore mask's cut-out
    /// land region: where the neighbour's terrain is drawn under the shore overlay.
    /// </summary>
    private static List<(int X, int Y)> ShoreLandRegion(TerrainSet art, int mask)
    {
        // The shore mask ships as a grayscale PNG: its luminance is the cut-out.
        var landMask = Images.ExtractBitmap(art.ShoreLand[mask]);
        var region = new List<(int, int)>();
        for (var y = 0; y < landMask.Height; y++)
        {
            for (var x = 0; x < landMask.Width; x++)
            {
                if (landMask.GetColor(x, y).R > 0)
                {
                    region.Add((x, y));
                }
            }
        }

        return region;
    }

    private static (int R, int G, int B) MeanColour(Image image, List<(int X, int Y)> region)
    {
        long r = 0, g = 0, b = 0;
        foreach (var (x, y) in region)
        {
            var colour = image.GetColor(x, y);
            r += colour.R;
            g += colour.G;
            b += colour.B;
        }

        return ((int)(r / region.Count), (int)(g / region.Count), (int)(b / region.Count));
    }

    /// <summary>The mean colour of a terrain's own diamond, over its middle half.</summary>
    private static (int R, int G, int B) TerrainBaseMean(TerrainSet art, TerrainType type)
    {
        var baseTile = Images.ExtractBitmap(art.BaseTiles[(int)type]);
        long r = 0, g = 0, b = 0;
        var count = 0;
        for (var y = 0; y < baseTile.Height; y++)
        {
            var ny = (y + 0.5) / baseTile.Height * 2.0 - 1.0;
            for (var x = 0; x < baseTile.Width; x++)
            {
                var nx = (x + 0.5) / baseTile.Width * 2.0 - 1.0;
                if (Math.Abs(nx) + Math.Abs(ny) > 0.5)
                {
                    continue;
                }

                var colour = baseTile.GetColor(x, y);
                r += colour.R;
                g += colour.G;
                b += colour.B;
                count++;
            }
        }

        return ((int)(r / count), (int)(g / count), (int)(b / count));
    }

    private static double Distance((int R, int G, int B) a, (int R, int G, int B) b) =>
        Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B));

    private static string Fmt((int R, int G, int B) c) => $"({c.R},{c.G},{c.B})";

    /// <summary>
    /// A tile the composition can use without anything else being painted on it:
    /// no hut, city, improvement or resource special, and every neighbour on the map.
    /// </summary>
    private static Tile PickCleanTile(Map map)
    {
        foreach (var tile in map.Tile)
        {
            if (tile == null || tile.Special != -1 || tile.HasGoodyHut ||
                tile.CityHere != null || tile.Improvements.Count > 0)
            {
                continue;
            }

            if (map.DirectNeighbours(tile, true).Any(neighbour => neighbour == null) ||
                map.Neighbours(tile, nullForInvalid: true).Any(neighbour => neighbour == null))
            {
                continue;
            }

            return tile;
        }

        throw new InvalidOperationException("the test map has no clean tile with all neighbours");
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