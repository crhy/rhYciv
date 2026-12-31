using RhyCiv.Engine;
using RhyCiv.Engine.Advances;
using RhyCiv.Engine.IO;
using Model.Core.GameRules;

namespace RhyCiv.Tests.Advances;

/// <summary>
/// The AI value is what the computer's research chooser sorts by, so a ruleset
/// that gives every advance the same value leaves the choice to the list order.
/// The bundled ruleset shipped 4 for all 88 advances.
/// </summary>
public class AdvancesAiValueTests
{
    [Fact]
    public void BundledRuleset_RatesEveryAdvanceBetweenTwoAndSix()
    {
        var rules = ParseBundledRules();

        Assert.All(rules.Advances, advance =>
            Assert.InRange(advance.AIvalue, 2, 6));
    }

    [Fact]
    public void BundledRuleset_DoesNotRateEveryAdvanceTheSame()
    {
        var rules = ParseBundledRules();

        Assert.NotEqual(1, rules.Advances.Select(a => a.AIvalue).Distinct().Count());
    }

    [Fact]
    public void BundledRuleset_RatesTheGovernmentAdvancesHighest()
    {
        var rules = ParseBundledRules();
        var highest = rules.Advances.Max(a => a.AIvalue);

        foreach (var name in new[] { "Monarchy", "Communism", "Theology", "The Republic", "Democracy" })
        {
            var advance = rules.Advances.Single(a => a.Name == name);
            Assert.Equal(highest, advance.AIvalue);
        }
    }

    [Fact]
    public void BundledRuleset_RatesAnAdvanceThatLeadsNowhereLowest()
    {
        var rules = ParseBundledRules();
        var lowest = rules.Advances.Min(a => a.AIvalue);

        // Plastics unlocks no unit, no improvement and no government, and nothing
        // hangs beneath it: there is no route it opens.
        var plastics = rules.Advances.Single(a => a.Name == "Plastics");
        Assert.Equal(lowest, plastics.AIvalue);
    }

    private static Rules ParseBundledRules()
    {
        var repository = FindRepositoryRoot();
        var standalone = Path.Combine(repository, "RaylibUI", "FOSSart", "Standalone");
        return RulesParser.ParseRules(new Ruleset("rhYciv Standalone", [], standalone));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("rhYciv repository root not found");
    }
}