using System.Reflection;
using Model.ImageSets;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Images;
using RaylibUtils;
using RhyCiv.UI.Classic.ImageLoader;

namespace RhyCiv.Tests.Terrains;

/// <summary>
/// The mountain Gold special must be a keyed cutout, not the flat yellow disc
/// the sheet generator draws when no painting exists (#150). The shipped art is
/// pinned by file presence, the runtime mapping that selects it for the mountain
/// slot is pinned, and the composed tile is measured: a shaded nugget has many
/// colours and is not dominated by the flat (246, 205, 47) disc yellow.
/// </summary>
public class MountainGoldSpecialTests
{
    [Fact]
    public void BundledGoldSpecialCutoutExists()
    {
        var repository = FindRepositoryRoot();
        var path = Path.Combine(repository, "RaylibUI", "FOSSart", "Terrain", "Specials", "mountains_1.png");

        Assert.True(File.Exists(path), $"missing mountain gold special: {path}");
        Assert.True(new FileInfo(path).Length > 1000, "mountain gold special is suspiciously small");
    }

    [Fact]
    public void SheetGeneratorFindsThePaintingForMountainsSlotOne()
    {
        // build_standalone_sheets.special_source is the same path ApplyFossSpecialArt
        // and the sheet builder both look for; a missing file falls back to the
        // yellow ellipse that issue #150 is about.
        var repository = FindRepositoryRoot();
        var path = Path.Combine(repository, "RaylibUI", "FOSSart", "Terrain", "Specials", "mountains_1.png");

        Assert.True(File.Exists(path));
    }

    [Fact]
    public void MountainsTerrainMapsToTheGoldPaintingAtRuntime()
    {
        // ApplyFossSpecialArt swaps each terrain's special slot for the bundled
        // painting named by FossSpecialTerrainNames[type]. The mountain gold
        // special (#150) is slot 1 of TerrainType.Mountains, so the entry at
        // (int)TerrainType.Mountains must be "mountains" for the loader to pick
        // mountains_1.png; reordering the array would silently drop gold back to
        // the disc. FindFossSpecialPath is the same lookup the loader uses.
        var field = typeof(TerrainLoader).GetField(
            "FossSpecialTerrainNames", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("TerrainLoader.FossSpecialTerrainNames not found");
        var names = (string?[])field.GetValue(null)!;
        Assert.Equal("mountains", names[(int)Model.Core.Mapping.TerrainType.Mountains]);

        var find = typeof(TerrainLoader).GetMethod(
            "FindFossSpecialPath", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("TerrainLoader.FindFossSpecialPath not found");
        var path = (string?)find.Invoke(null, ["mountains_1.png"]);
        Assert.NotNull(path);
        Assert.True(File.Exists(path!), $"FindFossSpecialPath returned a missing file: {path}");
    }

    [Fact]
    public void GoldSpecialComposesToAShadedNuggetNotAFlatDisc()
    {
        // #150: the mountain gold square rendered as the flat yellow disc the
        // sheet generator falls back to. The runtime fix composes the shipped
        // mountains_1.png cutout (ApplyFossSpecialArt -> ComposeSpecialTile at
        // 0.56 x 0.72). Measure the composed tile the way the loader builds it:
        // a shaded nugget has many colour buckets and is not dominated by the
        // flat disc yellow, while a reverted flat disc is near-uniform yellow.
        var artPath = Path.Combine(FindRepositoryRoot(),
            "RaylibUI", "FOSSart", "Terrain", "Specials", "mountains_1.png");
        Assert.True(File.Exists(artPath), $"missing mountain gold special: {artPath}");

        var terrain = new TerrainSet(64, 32, TerrainLoader.DefaultTerrainRenderScale);
        var compose = typeof(TerrainLoader).GetMethod(
            "ComposeSpecialTile", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("TerrainLoader.ComposeSpecialTile not found");
        var canvas = (Image)compose.Invoke(null, [terrain, artPath, 0.56f, 0.72f])!;
        Assert.True(canvas.Width > 1 && canvas.Height > 1, "composed gold tile is empty");

        var colours = canvas.LoadColors();
        var opaque = new List<Color>();
        for (var i = 0; i < colours.Length; i++)
        {
            if (colours[i].A > 24)
            {
                opaque.Add(colours[i]);
            }
        }
        Image.UnloadColors(colours);
        Assert.True(opaque.Count > 150, $"gold special drew too few pixels: {opaque.Count}");

        var buckets = new HashSet<(int, int, int)>();
        var discYellow = 0;
        foreach (var c in opaque)
        {
            buckets.Add((c.R / 16, c.G / 16, c.B / 16));
            if (MathF.Abs(c.R - 246f) <= 20f && MathF.Abs(c.G - 205f) <= 20f && MathF.Abs(c.B - 47f) <= 25f)
            {
                discYellow++;
            }
        }

        Assert.True(buckets.Count >= 40,
            $"gold special is near-uniform ({buckets.Count} colour buckets) - a flat disc, not a shaded nugget");
        Assert.True((double)discYellow / opaque.Count < 0.5,
            $"gold special is dominated by the flat disc yellow ({discYellow}/{opaque.Count})");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}
