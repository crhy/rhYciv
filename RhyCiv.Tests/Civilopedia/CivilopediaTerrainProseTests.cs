using Model.Controls;
using Model.Controls.Civilopedia;
using Model.Core.GameRules;
using Model.Core.Mapping;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;

namespace RhyCiv.Tests.Civilopedia;

/// <summary>
/// #106: Terrain Info pages carry the ruleset's own prose. Each base terrain
/// and each special addresses its own row of describe.txt's @@TERRAIN_INDEX
/// block through <see cref="CivilopediaLoader.GetTerrainIndex"/>, and
/// CivilopediaInfo embeds that text below the page's stats. The index tests
/// pin the arithmetic; these pin the prose side of the same contract: every
/// address resolves to text that names its own terrain, so the offsets and
/// the block cannot drift apart without a test failing.
/// </summary>
public class CivilopediaTerrainProseTests
{
    private const int TerrainPages = 33;

    [Fact]
    public void EveryTerrainAndSpecialPageCarriesItsOwnNamedProse()
    {
        var ruleset = BundledRuleset();
        var rules = RulesParser.ParseRules(ruleset);
        CivilopediaLoader.UpdateMapping(ruleset);

        var texts = new List<string>();
        foreach (var terrain in rules.Terrains[0])
        {
            AssertProse(rules, terrain, texts);
            foreach (var special in terrain.Specials)
            {
                AssertProse(rules, special, texts);
            }
        }

        Assert.Equal(TerrainPages, texts.Count);
        Assert.Equal(texts.Count, texts.Distinct().Count());
    }

    private static void AssertProse(Rules rules, ITerrain terrain, List<string> texts)
    {
        var address = CivilopediaLoader.GetTerrainIndex(terrain, rules);
        Assert.InRange(address, 0, CivilopediaLoader.TerrainIndex.Count - 1);

        var text = CivilopediaLoader.GetDescription(
            new CivilopediaEntry(CivilopediaInfoType.Terrains, CivilopediaWindowType.Info, 0), address);

        Assert.False(string.IsNullOrWhiteSpace(text), $"{terrain.Name} has no prose at {address}");
        Assert.Contains(terrain.Name, text, StringComparison.OrdinalIgnoreCase);
        texts.Add(text);
    }

    private static Ruleset BundledRuleset()
    {
        var standalone = Path.Combine(FindRepositoryRoot(), "RaylibUI", "FOSSart", "Standalone");
        return new Ruleset("rhYciv Standalone", [], standalone);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root");
    }
}