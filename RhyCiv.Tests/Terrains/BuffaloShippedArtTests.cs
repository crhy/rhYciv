using System.Reflection;
using Model.Core.Mapping;
using Model.ImageSets;
using Model.Images;
using RhyCiv.Engine.Enums;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Images;
using RaylibUI.RunGame.GameControls.Mapping;
using RhyCiv.UI.Classic.ImageLoader;
using RhyCiv.Tests.TestFiles;

namespace RhyCiv.Tests.Terrains;

/// <summary>
/// The bison of #178 ("Buffalo behind grass"), checked on the art the game
/// actually ships instead of on solid-colour plates. <see cref="GrasslandSpecialTests"/>
/// proves the compositor's layer order with in-memory colours; this proves the
/// shipped grazing cutout — the ivory bison keyed from Other/buffalo.jpg into
/// Terrain/Specials/grassland_2.png — survives the whole path: the loader
/// composes it at the working tile size (TerrainLoader.ApplyFossSpecialArt),
/// the compositor draws it over the grass shield (MapImage.MakeTileGraphic),
/// and its ivory pixels land on the tile a player sees. The if/else pair that
/// dropped every grassland special draws no bison at all here, so these fail
/// on the bug and pass on the fix.
/// </summary>
public class BuffaloShippedArtTests
{
    private const int TileWidth = 64;
    private const int TileHeight = 32;

    /// <summary>TerrainType.Ocean is 10, so every per-terrain array needs 11 cells.</summary>
    private const int TerrainCells = 11;

    private const int GrasslandType = (int)TerrainType.Grassland;

    /// <summary>SpecialType.Buffalo is 1, the second special slot the sheets carry.</summary>
    private const int BuffaloSlot = (int)SpecialType.Buffalo;

    /// <summary>The bison cutout is an ivory dither on transparency; the grassland
    /// base under it is a black dither and the shield a dark green one, so ivory
    /// can only have come from the bison layer.</summary>
    private static bool IsBisonIvory(Color colour)
        => colour.R >= 200 && colour.G >= 185 && colour.B >= 150
           && colour.R >= colour.B && colour.R - colour.G <= 35;

    [Fact]
    public void ShippedBisonCutoutAndSourcePhotoExist()
    {
        var repository = FindRepositoryRoot();
        var cutout = Path.Combine(repository, "RaylibUI", "FOSSart", "Terrain", "Specials", "grassland_2.png");
        var photo = Path.Combine(repository, "RaylibUI", "FOSSart", "Other", "buffalo.jpg");

        Assert.True(File.Exists(cutout), $"missing bison cutout: {cutout}");
        Assert.True(new FileInfo(cutout).Length > 1000, "bison cutout is suspiciously small");
        Assert.True(File.Exists(photo), $"missing bison source photo: {photo}");
        Assert.True(new FileInfo(photo).Length > 1000, "bison source photo is suspiciously small");

        // The cutout must be a keyed sheet with the bison on it, the way
        // scripts/test_special_markers.py checks the other markers: RGBA,
        // transparent corner, and ivory art where the bison's body sits.
        var art = RaylibUtils.Images.LoadImageFromFile(cutout).Image;
        try
        {
            Assert.Equal(300, art.Width);
            Assert.Equal(300, art.Height);
            Assert.Equal(0, art.GetColor(0, 0).A);

            var ivory = 0;
            for (var y = 100; y < 300; y += 3)
            {
                for (var x = 0; x < 300; x += 3)
                {
                    if (IsBisonIvory(art.GetColor(x, y)))
                    {
                        ivory++;
                    }
                }
            }

            Assert.True(ivory > 500, $"the cutout carries only {ivory} ivory pixels, the bison is not on it");
        }
        finally
        {
            art.Unload();
        }
    }

    [Fact]
    public void BisonIsPaintedOverTheShieldOnTheShippedGrasslandArt()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var map = game.Maps[0];
        var tile = PickShieldedBareGrassland(map);
        GiveSpecial(tile, BuffaloSlot);

        var repository = FindRepositoryRoot();
        var created = new List<Image>();

        var art = new TerrainSet(TileWidth, TileHeight, TerrainLoader.DefaultTerrainRenderScale);

        // The shipped grassland painting for the terrain under test, blank plates
        // for the others so only the layers under test can leave a colour.
        var grassland = RaylibUtils.Images.LoadImageFromFile(
            Path.Combine(repository, "RaylibUI", "FOSSart", "Terrain", "grassland.png")).Image;
        created.Add(grassland);
        var bases = Enumerable.Range(0, TerrainCells)
            .Select(type => type == GrasslandType ? grassland : BlankPlate($"base-{type}"))
            .ToArray();
        for (var type = 0; type < TerrainCells; type++)
        {
            if (type != GrasslandType)
            {
                created.Add(bases[type]);
            }
        }

        art.BaseTiles = bases
            .Select((plate, type) => new MemoryStorage(plate, $"xc178-base-{type}"))
            .ToArray();

        // The shield exactly as the game composes it: the loader's soft-edged
        // disc from its own photo.
        var shield = ComposeShield(art, Path.Combine(repository, "RaylibUI", "FOSSart", "grassshield.jpg"));
        created.Add(shield);
        art.GrasslandShield = new MemoryStorage(shield, "xc178-shield");

        // The specials as the game composes them: blank cells first, then the
        // loader's own Foss pass bakes the shipped cutouts (bison included) at
        // the working tile size.
        var specialPlates = Enumerable.Range(0, 2).Select(slot =>
            Enumerable.Range(0, TerrainCells).Select(type => BlankPlate($"special-{slot}-{type}"))
        ).ToArray();
        foreach (var plate in specialPlates.SelectMany(row => row))
        {
            created.Add(plate);
        }

        art.Specials = specialPlates
            .Select((row, slot) => row
                .Select((plate, type) => new MemoryStorage(plate, $"xc178-special-{slot}-{type}"))
                .ToArray())
            .ToArray();
        ApplyFossSpecialArt(art);

        var huts = BlankPlate("huts");
        var blank = BlankPlate("blank");
        created.Add(huts);
        created.Add(blank);
        art.Huts = new MemoryStorage(huts, "xc178-huts");
        art.Blank = new MemoryStorage(blank, "xc178-blank");

        art.DitherMaps = Enumerable.Range(0, 4).Select(edge => new DitherMap
        {
            X = 0,
            Y = 0,
            Images = Enumerable.Range(0, TerrainCells).Select(_ => BlankPlate($"dither-{edge}")).ToArray()
        }).ToArray();
        created.AddRange(art.DitherMaps.SelectMany(m => m.Images));

        try
        {
            var withBison = MapImage.MakeTileGraphic(tile, map, art, game, game.Players[1].Civilization.Id);
            GiveSpecial(tile, -1);
            var withoutBison = MapImage.MakeTileGraphic(tile, map, art, game, game.Players[1].Civilization.Id);
            try
            {
                var ivoryWith = CountIvory(withBison.Image, middleThird: false);
                var ivoryWithout = CountIvory(withoutBison.Image, middleThird: false);

                Assert.True(ivoryWith > ivoryWithout,
                    $"the bison layer added no ivory pixels to the tile ({ivoryWith} with it, {ivoryWithout} without)");

                // The bison is lifted high in the diamond by the loader's fit, so
                // the middle third of the tile is where it sits over the shield:
                // more ivory there than on the same tile without the special is
                // the icon painted over the shield, as Civ II does.
                var middleWith = CountIvory(withBison.Image, middleThird: true);
                var middleWithout = CountIvory(withoutBison.Image, middleThird: true);
                Assert.True(middleWith > middleWithout,
                    $"the bison is not over the shielded middle of the tile ({middleWith} ivory with it, {middleWithout} without)");

                // The whole tile must differ where the bison sits: the special
                // layer is what a player sees change between the two tiles.
                var changed = CountChanged(withBison.Image, withoutBison.Image);
                Assert.True(changed > 0, "the bison special left no pixels on the tile at all");
            }
            finally
            {
                withBison.Image.Unload();
                withoutBison.Image.Unload();
            }
        }
        finally
        {
            foreach (var storage in art.Specials.SelectMany(row => row))
            {
                ((MemoryStorage)storage).Image.Unload();
            }

            foreach (var image in created)
            {
                image.Unload();
            }
        }
    }

    /// <summary>A shielded grassland tile with nothing else on it, so the composed
    /// tile carries only the base, the shield and the special under test.</summary>
    private static Tile PickShieldedBareGrassland(Map map)
    {
        foreach (var tile in map.Tile)
        {
            if (tile == null || tile.Type != TerrainType.Grassland || !tile.HasShield)
            {
                continue;
            }

            if (tile.HasGoodyHut || tile.River || tile.CityHere != null || tile.Improvements.Count > 0)
            {
                continue;
            }

            return tile;
        }

        throw new InvalidOperationException("the clean-room map has no shielded bare grassland tile");
    }

    /// <summary>Tile.Special is fixed in the constructor from the resource seed,
    /// so the test sets the backing field directly, as GrasslandSpecialTests does.</summary>
    private static void GiveSpecial(Tile tile, int slot)
    {
        typeof(Tile)
            .GetField("<Special>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(tile, slot);
    }

    private static Image BlankPlate(string tag)
        => Image.GenColor(TileWidth, TileHeight, Color.Blank);

    /// <summary>The loader's own shield composition, through reflection, on the
    /// shipped photo — the same call LoadTerrain makes.</summary>
    private static Image ComposeShield(TerrainSet terrain, string path)
    {
        var compose = typeof(TerrainLoader).GetMethod("ComposeShieldTile",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        return (Image)compose.Invoke(null, [terrain, path])!;
    }

    /// <summary>The loader's own Foss special pass, through reflection: it bakes
    /// the shipped cutouts into Specials at the working tile size.</summary>
    private static void ApplyFossSpecialArt(TerrainSet terrain)
    {
        var apply = typeof(TerrainLoader).GetMethod("ApplyFossSpecialArt",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        apply.Invoke(null, [terrain]);
    }

    /// <summary>Ivory bison pixels on the tile, over the whole tile or over its
    /// middle third, where the shield disc and the lifted bison both sit.</summary>
    private static int CountIvory(Image tile, bool middleThird)
    {
        var count = 0;
        var y0 = middleThird ? tile.Height / 3 : 0;
        var y1 = middleThird ? 2 * tile.Height / 3 : tile.Height;
        var x0 = middleThird ? tile.Width / 3 : 0;
        var x1 = middleThird ? 2 * tile.Width / 3 : tile.Width;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                if (IsBisonIvory(tile.GetColor(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static int CountChanged(Image first, Image second)
    {
        var count = 0;
        for (var y = 0; y < first.Height; y++)
        {
            for (var x = 0; x < first.Width; x++)
            {
                if (!SameColour(first.GetColor(x, y), second.GetColor(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static bool SameColour(Color first, Color second)
        => first.R == second.R && first.G == second.G && first.B == second.B && first.A == second.A;

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "RaylibUI")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}