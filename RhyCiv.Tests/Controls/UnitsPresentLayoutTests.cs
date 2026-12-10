using RaylibUI.RunGame.GameControls.CityControls;

namespace RhyCiv.Tests.Controls;

/// <summary>
/// Pins the Units Present row split (rhY's rc1 screenshot, 2026-12-09: the
/// home-city name "Bib" printed over a fortified warrior). The caption used to
/// share the whole row height with the sprite and land on top of it; the row is
/// now split into a sprite area and a caption band, and the sprite is scaled to
/// the space above the band. The box itself is not instantiable headless (it
/// needs a live city window), so the layout math is pinned through the internal
/// helper the box calls and the scale formula through the source.
/// </summary>
public class UnitsPresentLayoutTests
{
    [Theory]
    // Compact look at scale 1 and 2, and the alternate look at both (the box
    // geometry is 84px over 2 rows; the caption font is 0.72 of the city window
    // font size, scaled).
    [InlineData(42, 10)]
    [InlineData(42, 12)]
    [InlineData(84, 20)]
    [InlineData(84, 23)]
    [InlineData(126, 30)]
    public void CaptionBandAndSpriteHeightFillTheRow(int rowHeight, int fontSize)
    {
        var (captionBand, spriteHeight) = UnitsPresentBox.UnitsPresentRowLayout(rowHeight, fontSize);

        Assert.Equal(rowHeight, captionBand + spriteHeight);
        Assert.True(captionBand >= fontSize,
            $"the caption band ({captionBand}px) is smaller than the caption font ({fontSize}px)");
        Assert.True(spriteHeight >= rowHeight / 2,
            $"the sprite shrank to {spriteHeight}px of a {rowHeight}px row; it must keep at least half");
        Assert.True(captionBand <= rowHeight / 2,
            $"the caption band took {captionBand}px of a {rowHeight}px row; more than half is the cap");
    }

    [Fact]
    public void BiggerCaptionsGetBiggerBandsUntilTheCap()
    {
        var rowHeight = 84;
        var (smallBand, smallSprite) = UnitsPresentBox.UnitsPresentRowLayout(rowHeight, 12);
        var (largeBand, largeSprite) = UnitsPresentBox.UnitsPresentRowLayout(rowHeight, 23);

        Assert.True(largeBand > smallBand, "a larger caption font did not get a larger band");
        Assert.True(largeSprite < smallSprite, "a larger caption font did not shrink the sprite");

        var (cappedBand, cappedSprite) = UnitsPresentBox.UnitsPresentRowLayout(rowHeight, 100);
        Assert.Equal(rowHeight / 2, cappedBand);
        Assert.Equal(rowHeight - rowHeight / 2, cappedSprite);
    }

    [Fact]
    public void SpriteIsScaledToTheSpaceAboveTheBand()
    {
        // The sprite's drawn height must be the sprite area, not the whole row:
        // scaling it to the row is what drew it through the caption. UnitScaleFor
        // needs a live city window, so the formula is pinned from the source.
        var box = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "RaylibUI", "RunGame", "GameControls", "CityControls", "UnitsPresentBox.cs"));

        Assert.Contains("(float)spriteHeight / unit.Height", box);
        Assert.DoesNotContain("cellHeight / unit.Height", box);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "RaylibUI")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}