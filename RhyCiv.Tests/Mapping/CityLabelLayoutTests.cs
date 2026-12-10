using System.Numerics;
using RaylibUI;
using RaylibUI.RunGame.GameControls.Mapping;

namespace RhyCiv.Tests.Mapping;

/// <summary>
/// Pins the city label sizing (rhY's rc1 screenshot, 2026-12-09: "Avaricum"
/// drawn very large beside its city). Civ II keeps a city's name about the width
/// of the city it labels; the label used to freeze at its cap and floor, so at
/// the default zoom a long name ran to more than twice the tile width. The name
/// is now fitted to a fixed multiple of the city's drawn width at every zoom.
/// The fit itself measures text through raylib natives, so the pure sizing the
/// fit runs on is pinned here and the wiring through the source.
/// </summary>
public class CityLabelLayoutTests
{
    [Theory]
    [InlineData(-24, 24)]
    [InlineData(-5, 24)]
    [InlineData(0, 24)]
    [InlineData(1, 26)]
    [InlineData(2, 28)]
    [InlineData(5, 28)]
    [InlineData(19, 28)]
    public void PreferredNameSizeTracksZoomThenHolds(int zoom, int expected)
    {
        var size = MapControl.CityLabelPreferredFontSize(zoom);

        Assert.Equal(expected, size);
        Assert.True(size >= TextRendering.MinimumFittedFontSize);
    }

    [Fact]
    public void PreferredNameSizeNeverShrinksBelowTheBase()
    {
        // Zooming out clamps the zoom into the tracked band, so the preferred
        // size never drops below the base; only the width fit may shrink it.
        for (var zoom = -24; zoom <= 0; zoom++)
        {
            Assert.Equal(24, MapControl.CityLabelPreferredFontSize(zoom));
        }
    }

    [Fact]
    public void WidthBudgetScalesWithTheDrawnCity()
    {
        var city = new Vector2(64, 48);

        Assert.Equal(96f, MapControl.CityLabelWidthBudget(city, 0));
        Assert.True(MapControl.CityLabelWidthBudget(city, 1) > MapControl.CityLabelWidthBudget(city, 0));
        Assert.True(MapControl.CityLabelWidthBudget(city, -10) < MapControl.CityLabelWidthBudget(city, 0));

        // The budget is a fixed multiple of the drawn footprint: a city drawn at
        // twice the width gets twice the label's room at the same zoom (the
        // footprint is rounded to whole pixels first, so compare at zoom 0).
        Assert.Equal(2f * MapControl.CityLabelWidthBudget(new Vector2(32, 24), 0),
            MapControl.CityLabelWidthBudget(city, 0));
    }

    [Fact]
    public void TheNameIsFittedToTheBudgetWithTheFittedFloor()
    {
        // The draw path must fit the name to what is left of the budget after the
        // population box and the gap, never below the fitted floor - the old code
        // floored the name at MinimumMapFontSize (20) and let it overrun the tile.
        var mapControl = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "RaylibUI", "RunGame", "GameControls", "Mapping", "MapControl.cs"));

        Assert.Contains("CityLabelWidthBudget(cityData.LogicalSize, zoom) - boxSize.X - gap", mapControl);
        Assert.Contains("TextRendering.FitFontSize(_active.Look.DefaultFont, name,", mapControl);
        Assert.Contains("minimumSize: TextRendering.MinimumFittedFontSize", mapControl);
        Assert.DoesNotContain("TextRendering.MinimumMapFontSize,", mapControl);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "RaylibUI")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}