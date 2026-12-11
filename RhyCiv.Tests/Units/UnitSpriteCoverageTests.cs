using System.Reflection;
using Raylib_CSharp.Images;
using RaylibUtils;
using RhyCiv.Engine.Enums;
using RhyCiv.UI.Classic;

namespace RhyCiv.Tests.Units;

/// <summary>
/// Pins that no unit type can end up with a missing or clipped icon (rhY's rc1
/// screenshot, 2026-12-09: sleeping units drawn as flat grey silhouettes and the
/// settler as a tiny icon, both read as "missing art"). Three contracts are
/// pinned here: every real unit type ships high-resolution art that the classic
/// interface's own name resolution finds; the bundled UNITS sheet's cells are
/// aligned and non-empty for the compact geometry; and where the sheet cannot
/// deliver a full cell (the alternate interface asks for 64px rows from a sheet
/// cut for 48px rows), the loader falls back to the high-resolution art. The
/// sleeping-unit shader is pinned too: greyscale must darken the sprite, not
/// flatten it to one undifferentiated blob. Only CPU-side image loads and pure
/// functions are used; Measure and the draw paths P/Invoke raylib natives.
/// </summary>
public class UnitSpriteCoverageTests
{
    // Settlers(0) through Explorer(50) are the real unit types; ExtraLands and
    // the Test slots (51-61) are editor-only placeholders.
    private const int RealUnitTypeCount = 51;

    private const int SheetCellWidth = 64;
    private const int SheetCellPitch = 65;

    [Fact]
    public void EveryRealUnitTypeShipsHighResolutionArt()
    {
        var repository = FindRepositoryRoot();
        var unitsDirectory = Path.Combine(repository, "RaylibUI", "FOSSart", "Units");
        Assert.True(Directory.Exists(unitsDirectory), $"missing unit art directory: {unitsDirectory}");

        // Drive the classic interface's real resolver rather than a copy of its
        // alias table: GetFossArtUnitNames yields the candidate file names (the
        // alias list plus the enum name) and NormalizeFossArtName is the key the
        // file index is built with, so a rename that breaks the lookup fails here.
        var namesMethod = typeof(ClassicInterface).GetMethod("GetFossArtUnitNames",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("ClassicInterface.GetFossArtUnitNames not found");
        var normalizeMethod = typeof(ClassicInterface).GetMethod("NormalizeFossArtName",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("ClassicInterface.NormalizeFossArtName not found");

        for (var type = 0; type < RealUnitTypeCount; type++)
        {
            var candidates = ((IEnumerable<string>)namesMethod.Invoke(null, [type])!).ToList();
            Assert.NotEmpty(candidates);

            var artPath = candidates
                .Select(name => Path.Combine(unitsDirectory, normalizeMethod.Invoke(null, [name]) + ".png"))
                .FirstOrDefault(File.Exists);
            Assert.True(artPath is not null,
                $"unit type {(UnitType)type} resolves to no art file under {unitsDirectory}");

            var art = Images.LoadImageFromFile(artPath).Image;
            Assert.True(art.Width > 1 && art.Height > 1, $"unit art loaded empty: {artPath}");

            var colours = art.LoadColors();
            var opaque = 0;
            for (var i = 0; i < colours.Length; i++)
            {
                if (colours[i].A > 24)
                {
                    opaque++;
                }
            }

            Image.UnloadColors(colours);
            Assert.True(opaque > 100,
                $"unit art for {(UnitType)type} is effectively empty ({opaque} visible pixels): {artPath}");
        }
    }

    [Fact]
    public void SettlerArtMatchesNeighbourFraming()
    {
        // rhY's rc2 feedback: "still have the weird wrong settlers unit". The rq03
        // family procession was scaled to nearly fill the 300px canvas the way the
        // chariot does, but every consumer fits the whole canvas into the 64x48 unit
        // box, so it drew as a low wide smear with each figure a third of the
        // neighbours' size. The sheet's infantry frame a single figure: measured at
        // the 24-alpha edge, warriors run 172x258 and engineers 152x260. The settler
        // must sit within 10% of both on each axis, or it reads as a different kind
        // of sprite on the map.
        var repository = FindRepositoryRoot();
        var settlers = BoundingBox(Path.Combine(repository, "RaylibUI", "FOSSart", "Units", "settlers.png"));
        var warriors = BoundingBox(Path.Combine(repository, "RaylibUI", "FOSSart", "Units", "warriors.png"));
        var engineers = BoundingBox(Path.Combine(repository, "RaylibUI", "FOSSart", "Units", "engineers.png"));

        Within10Percent("width", settlers.Width, warriors.Width, engineers.Width);
        Within10Percent("height", settlers.Height, warriors.Height, engineers.Height);
    }

    [Fact]
    public void SettlersResolveToTheSettlerCell()
    {
        // The map draws UnitImages.Units[(int)unit.Type].MapImage, which UnitLoader
        // fills from ClassicInterface.GetFossArtUnitImage(type) - the alias table,
        // not a cell index. A Settlers unit must resolve to settlers.png and never
        // to a neighbour's file, which is how "the wrong settler" could survive a
        // rename: drive the real resolver and pin the file it lands on.
        var namesMethod = typeof(ClassicInterface).GetMethod("GetFossArtUnitNames",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("ClassicInterface.GetFossArtUnitNames not found");
        var normalizeMethod = typeof(ClassicInterface).GetMethod("NormalizeFossArtName",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("ClassicInterface.NormalizeFossArtName not found");

        var candidates = ((IEnumerable<string>)namesMethod.Invoke(null, [(int)UnitType.Settlers])!).ToList();
        Assert.NotEmpty(candidates);

        var unitsDirectory = Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", "Units");
        var resolved = candidates
            .Select(name => Path.Combine(unitsDirectory, normalizeMethod.Invoke(null, [name]) + ".png"))
            .FirstOrDefault(File.Exists);

        Assert.NotNull(resolved);
        Assert.Equal("settlers.png", Path.GetFileName(resolved));
        Assert.False(Path.GetFileName(resolved).Contains("warrior"), "settlers resolves to a neighbour's art");
        Assert.False(Path.GetFileName(resolved).Contains("engineer"), "settlers resolves to a neighbour's art");
    }

    private static (int Width, int Height) BoundingBox(string path)
    {
        Assert.True(File.Exists(path), $"missing unit art: {path}");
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
        Assert.True(maxX >= minX && maxY >= minY, $"no opaque pixels in {path}");
        return (maxX - minX + 1, maxY - minY + 1);
    }

    private static void Within10Percent(string axis, int value, params int[] neighbours)
    {
        foreach (var neighbour in neighbours)
        {
            var diff = Math.Abs(value - neighbour) / (double)neighbour;
            Assert.True(diff <= 0.10,
                $"settler {axis} {value}px differs from a neighbour's {neighbour}px by {diff:P1} (limit 10%)");
        }
    }

    [Fact]
    public void CompactGeometryCellsAreAlignedAndNonEmptyOnTheSheet()
    {
        // The compact interface reads 48px rows at a 65px pitch from the bundled
        // sheet, which is built the same way (build_standalone_sheets: cell at
        // 1 + 65*(index % 9), 1 + 49*(index / 9), 64x48). Every real unit type
        // must land on a cell that is both on the sheet and carrying pixels.
        var sheetPath = Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", "Standalone", "UNITS.png");
        Assert.True(File.Exists(sheetPath), $"missing unit sheet: {sheetPath}");
        var sheet = Images.LoadImageFromFile(sheetPath).Image;

        const int rowsPxHeight = 48;
        var sheetColours = sheet.LoadColors();
        try
        {
            for (var type = 0; type < RealUnitTypeCount; type++)
            {
                var x = 1 + SheetCellPitch * (type % 9);
                var y = 1 + (rowsPxHeight + 1) * (type / 9);
                Assert.True(x + SheetCellWidth <= sheet.Width && y + rowsPxHeight <= sheet.Height,
                    $"unit type {(UnitType)type}'s cell ({x},{y},{SheetCellWidth},{rowsPxHeight}) is off the sheet");

                var opaque = 0;
                for (var cy = y; cy < y + rowsPxHeight; cy++)
                {
                    for (var cx = x; cx < x + SheetCellWidth; cx++)
                    {
                        if (sheetColours[cy * sheet.Width + cx].A > 24)
                        {
                            opaque++;
                        }
                    }
                }

                Assert.True(opaque > 0, $"unit type {(UnitType)type}'s cell on the sheet is empty");
            }
        }
        finally
        {
            Image.UnloadColors(sheetColours);
        }
    }

    [Fact]
    public void AlternateInterfaceRowsFallBackToTheHighResolutionArt()
    {
        // The alternate interface asks for nine 64px rows at a 65px pitch -
        // 1 + 65*8 + 64 = 585px - from a sheet cut for seven 48px rows (344px).
        // The cells past the fourth row are clipped or off the sheet entirely,
        // so the loader must fall back to the high-resolution art instead of
        // drawing a sliver of a sprite, which is how "missing art" read on the
        // map. Every real unit type ships that art (pinned above), so the
        // fallback always has something to deliver.
        var repository = FindRepositoryRoot();
        var sheet = Images.LoadImageFromFile(
            Path.Combine(repository, "RaylibUI", "FOSSart", "Standalone", "UNITS.png")).Image;
        var requiredHeight = 1 + SheetCellPitch * 8 + 64;
        Assert.True(sheet.Height < requiredHeight,
            $"the sheet grew to {sheet.Height}px; the fallback contract below may be obsolete");

        var loader = File.ReadAllText(Path.Combine(repository, "UI.Classic", "ImageLoader", "UnitLoader.cs"));
        Assert.Contains("uiProps.Image.Width < OriginalUnitWidth || uiProps.Image.Height < active.UnitsPxHeight", loader);
        Assert.Contains("image = mapSource", loader);
    }

    [Fact]
    public void SleepingUnitsAreGrayscaleNotFlatSilhouettes()
    {
        // The shader used to emit a flat 0.529 grey for every sleeping unit,
        // which drew the sprite as one undifferentiated blob - the rc1
        // screenshot's "grey silhouette of a horseman". It must use the
        // luminance it computes so the unit stays recognizable.
        var shader = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "RaylibUI", "Shaders", "grayscale.fs"));
        Assert.Contains("float gray = dot(texelColor.rgb, vec3(0.299, 0.587, 0.114));", shader);
        Assert.Contains("finalColor = vec4(gray, gray, gray, texelColor.a);", shader);
        Assert.DoesNotContain("finalColor = vec4(.529, .529, .529, texelColor.a);", shader);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "RaylibUI")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}