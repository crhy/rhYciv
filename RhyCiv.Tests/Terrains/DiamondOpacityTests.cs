using Model.Core.Mapping;
using Model.ImageSets;
using Model.Images;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.UI.Classic.ImageLoader;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Images;
using RaylibUI.RunGame.GameControls.Mapping;
using RhyCiv.Tests.TestFiles;
using System.Reflection;

namespace RhyCiv.Tests.Terrains;

/// <summary>
/// rhY, 0.2.4 rc1 (screenshots 02, 07 and 09 in
/// docs/screens/rc1-feedback-2026-12-09/): black triangles along tile edges near
/// coasts and at the map edge -- diamond tile corners left unpainted, with the
/// view showing through. <c>BaseGameView</c> clears the view image to black, so
/// every transparent pixel inside a tile's diamond reads as a black notch on the
/// map, and a semi-transparent one reads as a dark fringe.
/// <para>
/// These tests compose every tile the map can draw -- each shore mask, each
/// marching-squares coastline, every river gauge and mouth, every terrain base --
/// through the real art path (<see cref="TerrainLoader"/>'s FOSS loaders and
/// <see cref="MapImage.MakeTileGraphic"/>) and read the pixels back: nothing
/// inside the diamond may be transparent, and nothing may be half-transparent
/// either, because over a black canvas that is a dark bleed.
/// </para>
/// </summary>
public class DiamondOpacityTests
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

    /// <summary>
    /// The image cache hands every source back under a name derived from its art
    /// file and scale, so two sets built in two tests would share cache entries.
    /// One set per scale is therefore built once for the whole run and kept: the
    /// game holds its terrain art for the session too, and unloading it here would
    /// leave the cache pointing at freed images the next set would read.
    /// </summary>
    private static readonly Dictionary<int, TerrainSet> _art = new();

    [Fact]
    public void EveryTerrainBase_IsOpaqueInsideTheDiamond()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);

        foreach (var scale in new[] { 2, 4, 8 })
        {
            var art = Art(scale);
            for (var type = 0; type < TerrainCells; type++)
            {
                var scan = Compose(tile, map, art, game, (TerrainType)type,
                    edgeTypes: null, cornerTypes: null, riverFlags: null,
                    tileRiver: false, riverFlow: -1, revealed: true);
                AssertOpaque(scan, $"terrain {(TerrainType)type} at scale {scale}");
            }
        }
    }

    [Fact]
    public void EveryShoreMask_IsOpaqueInsideTheDiamond()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);

        foreach (var key in CanonicalShoreMasks())
        {
            var scan = Compose(tile, map, Art(2), game, TerrainType.Ocean,
                ShoreEdges(key), ShoreCorners(key), riverFlags: null,
                tileRiver: false, riverFlow: -1, revealed: true);
            AssertOpaque(scan, $"shore mask {key:000} at scale 2");
        }

        foreach (var scale in new[] { 4, 8 })
        {
            foreach (var key in RepresentativeShoreMasks())
            {
                var scan = Compose(tile, map, Art(scale), game, TerrainType.Ocean,
                    ShoreEdges(key), ShoreCorners(key), riverFlags: null,
                    tileRiver: false, riverFlow: -1, revealed: true);
                AssertOpaque(scan, $"shore mask {key:000} at scale {scale}");
            }
        }
    }

    [Fact]
    public void MarchCoastFallback_IsOpaqueInsideTheDiamond()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);
        var art = Art(2);

        // The marching-squares set is what the map falls back to when the shore
        // block is not installed; empty the shore to take that path.
        var shore = art.Shore;
        var shoreLand = art.ShoreLand;
        art.Shore = [];
        art.ShoreLand = [];
        try
        {
            foreach (var mask in Enumerable.Range(0, 16))
            {
                var scan = Compose(tile, map, art, game, TerrainType.Ocean,
                    MarchEdges(mask), MarchCorners(mask), riverFlags: null,
                    tileRiver: false, riverFlow: -1, revealed: true);
                AssertOpaque(scan, $"march coast mask {mask:02d} at scale 2");
            }
        }
        finally
        {
            art.Shore = shore;
            art.ShoreLand = shoreLand;
        }
    }

    [Fact]
    public void EveryRiverTile_IsOpaqueInsideTheDiamond()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);

        foreach (var mask in Enumerable.Range(0, 16))
        {
            foreach (var flow in new[] { 0, 1, 2, 3 })
            {
                var scan = Compose(tile, map, Art(2), game, TerrainType.Grassland,
                    LandEdges(), null, RiverFlags(mask),
                    tileRiver: true, riverFlow: flow, revealed: true);
                AssertOpaque(scan, $"river mask {mask:02d} gauge {flow} at scale 2");
            }
        }

        // The unbanded fallback picture, and the highest zoom.
        var unbanded = Compose(tile, map, Art(2), game, TerrainType.Grassland,
            LandEdges(), null, RiverFlags(0x0F),
            tileRiver: true, riverFlow: -1, revealed: true);
        AssertOpaque(unbanded, "river mask 0f with no flow at scale 2");

        foreach (var scale in new[] { 4, 8 })
        {
            foreach (var (mask, flow) in new[] { (0x0F, 0), (0x01, 3), (0x00, 1) })
            {
                var scan = Compose(tile, map, Art(scale), game, TerrainType.Grassland,
                    LandEdges(), null, RiverFlags(mask),
                    tileRiver: true, riverFlow: flow, revealed: true);
                AssertOpaque(scan, $"river mask {mask:02d} gauge {flow} at scale {scale}");
            }
        }
    }

    [Fact]
    public void RiverMouths_AreOpaqueInsideTheDiamond()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickCleanTile(map);

        foreach (var scale in new[] { 2, 8 })
        {
            for (var dir = 0; dir < 4; dir++)
            {
                // A mouth over open water: every edge neighbour is sea, one of
                // them carries the river.
                var open = new TerrainType[4];
                var river = new bool[4];
                river[dir] = true;
                var scan = Compose(tile, map, Art(scale), game, TerrainType.Ocean,
                    open, null, river, tileRiver: false, riverFlow: -1, revealed: true);
                AssertOpaque(scan, $"river mouth {dir} over open water at scale {scale}");

                // A mouth at the coast: the river's land neighbour beside it,
                // composited together with the shore.
                var coastal = LandEdges();
                coastal[dir] = TerrainType.Grassland;
                var joined = Compose(tile, map, Art(scale), game, TerrainType.Ocean,
                    coastal, null, river, tileRiver: false, riverFlow: -1, revealed: true);
                AssertOpaque(joined, $"river mouth {dir} at the coast at scale {scale}");
            }
        }
    }

    /// <summary>
    /// The terrain set the game would build at this scale, through the same
    /// loader calls <c>TerrainLoader.LoadTerrain</c> makes once the classic
    /// sheets are in place: FOSS terrain diamonds, the shore block, the
    /// marching-squares fallback, the banded rivers and the connection overlays.
    /// </summary>
    private static TerrainSet Art(int renderScale)
    {
        if (_art.TryGetValue(renderScale, out var cached))
        {
            return cached;
        }

        // The loader finds the bundled art from the working directory upwards;
        // the test host starts in the build output, so point it at the checkout.
        Directory.SetCurrentDirectory(FindRepositoryRoot());

        var terrain = new TerrainSet(TileWidth, TileHeight, renderScale);
        terrain.BaseTiles = new IImageSource[TerrainCells];
        terrain.River = new IImageSource[16];
        terrain.RiverMouth = new IImageSource[4];
        terrain.Forest = BlankSources("forest", renderScale);
        terrain.Hills = BlankSources("hills", renderScale);
        terrain.Mountains = BlankSources("mountains", renderScale);
        terrain.GrasslandShield = BlankSource("shield", renderScale);
        terrain.Huts = BlankSource("huts", renderScale);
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
        Assert.True(terrain.Sea.Length > 0, "the open sea block did not load");
        Assert.Equal(256, terrain.Shore.Length);
        Assert.Equal(256, terrain.ShoreLand.Length);

        terrain.CoastMarch = (IImageSource[])Invoke("LoadCoastMarch", terrain)!;
        Assert.Equal(16, terrain.CoastMarch.Length);

        TerrainLoader.ApplyFossRiverArt(terrain);
        Assert.Equal(4, terrain.RiverBands.Length);
        Assert.All(terrain.River, river => Assert.NotNull(river));
        Assert.NotNull(terrain.RiverMouth[0]);

        Invoke("ApplyFossOverlayArt", terrain);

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
    /// Sets the tile and its neighbours up as asked, composes the tile exactly
    /// as the map view does, and reads the composed pixels back. Everything the
    /// tile and its neighbours carry is put back afterwards, so one clean tile
    /// can pose for every configuration.
    /// </summary>
    private static Scan Compose(Tile target, Map map, TerrainSet art, Game game,
        TerrainType targetType, TerrainType[]? edgeTypes, TerrainType[]? cornerTypes,
        bool[]? riverFlags, bool tileRiver, int riverFlow, bool revealed)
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
            .Select(tile => (Tile: tile, Type: tile.Terrain.Type, River: tile.River))
            .ToArray();
        var wasRevealed = map.MapRevealed;

        try
        {
            target.Terrain.Type = targetType;
            target.River = tileRiver;
            target.RiverFlow = riverFlow;

            if (edgeTypes != null)
            {
                for (var edge = 0; edge < 4 && edge < direct.Length; edge++)
                {
                    direct[edge]!.Terrain.Type = edgeTypes[edge];
                }
            }

            if (cornerTypes != null)
            {
                for (var corner = 0; corner < 4; corner++)
                {
                    var neighbour = ring[CornerNeighbourIndices[corner]];
                    if (neighbour != null)
                    {
                        neighbour.Terrain.Type = cornerTypes[corner];
                    }
                }
            }

            if (riverFlags != null)
            {
                for (var edge = 0; edge < 4 && edge < direct.Length; edge++)
                {
                    direct[edge]!.River = riverFlags[edge];
                }
            }

            map.MapRevealed = revealed;

            var details = MapImage.MakeTileGraphic(target, map, art, game,
                game.Players[1].Civilization.Id);
            try
            {
                return ScanDiamond(details.Image);
            }
            finally
            {
                details.Image.Unload();
            }
        }
        finally
        {
            foreach (var (tile, type, river) in before)
            {
                tile.Terrain.Type = type;
                tile.River = river;
            }

            map.MapRevealed = wasRevealed;
        }
    }

    /// <summary>
    /// Counts the pixels inside the tile's diamond that are not fully opaque.
    /// The diamond is the same taxicab region the loader cuts the art with, read
    /// here off the composed tile at its drawn size.
    /// </summary>
    private static Scan ScanDiamond(Image image)
    {
        var width = image.Width;
        var height = image.Height;
        var transparent = 0;
        var semiTransparent = 0;
        var firstAt = string.Empty;

        for (var y = 0; y < height; y++)
        {
            var ny = (y + 0.5) / height * 2.0 - 1.0;
            for (var x = 0; x < width; x++)
            {
                var nx = (x + 0.5) / width * 2.0 - 1.0;
                if (Math.Abs(nx) + Math.Abs(ny) > 1.0)
                {
                    continue;
                }

                var alpha = image.GetColor(x, y).A;
                if (alpha == 0)
                {
                    transparent++;
                    if (firstAt.Length == 0)
                    {
                        firstAt = $"({x},{y})";
                    }
                }
                else if (alpha < 255)
                {
                    semiTransparent++;
                }
            }
        }

        return new Scan(transparent, semiTransparent, firstAt);
    }

    private static void AssertOpaque(Scan scan, string what)
    {
        Assert.True(scan.Transparent == 0 && scan.SemiTransparent == 0,
            $"{what}: {scan.Transparent} transparent and {scan.SemiTransparent} " +
            $"half-transparent pixels inside the diamond (first transparent at {scan.FirstAt}); " +
            "the black view canvas shows through");
    }

    private sealed record Scan(int Transparent, int SemiTransparent, string FirstAt);

    /// <summary>The distinct shore masks the art is generated for.</summary>
    private static IEnumerable<int> CanonicalShoreMasks()
    {
        var keys = new SortedSet<int>();
        for (var mask = 0; mask < 256; mask++)
        {
            keys.Add(CanonicalShoreMask(mask));
        }

        return keys;
    }

    private static int CanonicalShoreMask(int mask)
    {
        var method = typeof(TerrainLoader).GetMethod("CanonicalShoreMask",
            BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!;
        return (int)method.Invoke(null, new object[] { mask })!;
    }

    /// <summary>A spread of the shore masks for the higher zooms, where the sweep is too slow.</summary>
    private static IEnumerable<int> RepresentativeShoreMasks()
    {
        var wanted = new[] { 0x00, 0x01, 0x03, 0x07, 0x0F, 0x30, 0xC0, 0x55, 0xF0, 0x11, 0x22, 0x44, 0x88, 0xCC };
        return wanted.Where(mask => CanonicalShoreMask(mask) == mask);
    }

    private static TerrainType[] ShoreEdges(int key) =>
        [.. Enumerable.Range(0, 4)
            .Select(edge => (key & (1 << edge)) != 0 ? TerrainType.Grassland : TerrainType.Ocean)];

    private static TerrainType[] ShoreCorners(int key) =>
        [.. Enumerable.Range(0, 4)
            .Select(corner => (key & (1 << (4 + corner))) != 0 ? TerrainType.Grassland : TerrainType.Ocean)];

    /// <summary>
    /// The marching-squares mask reads the land state of the tile's four
    /// vertices (N=8, E=4, S=2, W=1); with every edge neighbour sea, each vertex
    /// is land exactly when its corner tile is.
    /// </summary>
    private static TerrainType[] MarchEdges(int mask) =>
        [TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean, TerrainType.Ocean];

    private static TerrainType[] MarchCorners(int mask) =>
        [
            (mask & 8) != 0 ? TerrainType.Grassland : TerrainType.Ocean,   // N
            (mask & 4) != 0 ? TerrainType.Grassland : TerrainType.Ocean,   // E
            (mask & 2) != 0 ? TerrainType.Grassland : TerrainType.Ocean,   // S
            (mask & 1) != 0 ? TerrainType.Grassland : TerrainType.Ocean,   // W
        ];

    private static TerrainType[] LandEdges() =>
        [TerrainType.Grassland, TerrainType.Grassland, TerrainType.Grassland, TerrainType.Grassland];

    private static bool[] RiverFlags(int mask) =>
        [.. Enumerable.Range(0, 4).Select(edge => (mask & (1 << edge)) != 0)];

    /// <summary>
    /// A tile the composition can use without anything else being painted on
    /// it: no hut, city, improvement or resource special, and every neighbour
    /// on the map.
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

    private static IImageSource BlankSource(string tag, int scale) =>
        new MemoryStorage(Image.GenColor(TileWidth, TileHeight, Color.Blank), $"diamond-opacity-{tag}-s{scale}");

    private static IImageSource[] BlankSources(string tag, int scale) =>
        Enumerable.Range(0, 16).Select(i => BlankSource($"{tag}-{i}", scale)).ToArray();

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