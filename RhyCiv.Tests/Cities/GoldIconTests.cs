using Model;
using Moq;
using RhyCiv.UI.Classic;

namespace RhyCiv.Tests.Cities;

/// <summary>
/// #198: the gold icon a city's improvements and the Civilopedia's maintenance
/// line draw was the 14-pixel flat yellow ellipse the ICONS sheet generator paints
/// at (16, 320), while Food, Shields and Trade beside it were already the painted
/// high-resolution medallions. Gold now comes out of
/// <see cref="ClassicInterface.ResourceImages"/> the same way, so the icon is the
/// painted art and is fitted to the space it has rather than taken at its native
/// sheet size.
/// </summary>
public class GoldIconTests
{
    private static ClassicInterface ShippedDefaults() =>
        new Mock<ClassicInterface>(new Mock<IMain>().Object).Object;

    [Fact]
    public void GoldIsAResourceImageLikeFoodShieldsAndTrade()
    {
        var images = ShippedDefaults().ResourceImages;
        var gold = images.First(i => i.Name == "Gold");

        Assert.Contains(images, i => i.Name == "Food");
        Assert.Equal("Icons/Resources/gold", gold.LargeImage.Filename);
        Assert.Equal(0, gold.LargeImage.Location.Width);
        Assert.Equal(0, gold.LargeImage.Location.Height);
    }

    [Fact]
    public void TheGoldMedallionIsThePaintedArtAndNotASheetPatch()
    {
        var path = Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", "Icons", "Resources", "gold.png");

        Assert.True(File.Exists(path), $"missing gold medallion: {path}");
        Assert.True(new FileInfo(path).Length > 5000, "the gold medallion is suspiciously small");
        Assert.True(ClassicInterface.ResourceIconSize >= 48,
            $"the medallions must stay high resolution, now {ClassicInterface.ResourceIconSize}");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}