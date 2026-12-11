using RhyCiv.Engine.IO;
using RaylibUI;
using Model.Core.GameRules;

namespace RhyCiv.Tests.Advances;

/// <summary>
/// The badge beside an advance in the research list is the advance's own (#rq07
/// item 5).
/// <para>
/// The list wore one of four category pictures for eighty-eight advances, so
/// Bronze Working, Masonry and Pottery all carried the same gear and Horseback
/// Riding and Warrior Code the same banner -- inside one list, the player could
/// not tell two advances apart by their picture at all. The art set carries a
/// 36x20 picture named for every advance; these tests pin that the name an
/// advance reduces to is the name a picture is actually stored under, and that no
/// two advances reduce to the same one.
/// </para>
/// </summary>
public class AdvanceArtTests
{
    private static Rules ShippedRules()
    {
        var repository = FindRepositoryRoot();
        var standalone = Path.Combine(repository, "RaylibUI", "FOSSart", "Standalone");
        return RulesParser.ParseRules(new Ruleset("rhYciv Standalone", [], standalone));
    }

    private static string PictureDirectory() =>
        Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", AdvanceArt.PictureDirectory);

    [Fact]
    public void EveryShippedAdvanceReducesToAPictureThatExists()
    {
        var directory = PictureDirectory();

        foreach (var advance in ShippedRules().Advances)
        {
            var name = AdvanceArt.FileName(advance);

            Assert.False(string.IsNullOrEmpty(name), $"{advance.Name} reduces to no file name");
            Assert.True(File.Exists(Path.Combine(directory, $"{name}.png")),
                $"{advance.Name} reduces to {name}, which is not in the art set");
        }
    }

    [Fact]
    public void NoTwoAdvancesShareAPicture()
    {
        var names = ShippedRules().Advances.Select(AdvanceArt.FileName).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheCategoryBadgesAloneWouldHaveSharedThem()
    {
        // What the list used to do: one badge per knowledge category, however many
        // advances that category holds. Kept as the record of why the change was
        // made, and as a guard that the shipped rules still group this way.
        var shared = ShippedRules().Advances
            .GroupBy(advance => (advance.Epoch, advance.KnowledgeCategory))
            .Where(group => group.Count() > 1)
            .ToList();

        Assert.NotEmpty(shared);
        Assert.True(shared.Max(group => group.Count()) >= 9,
            $"the largest category holds {shared.Max(group => group.Count())} advances");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}