using RhyCiv.Engine.Advances;
using RhyCiv.Tests.Mocks;
using RhyCiv.Engine.Enums;
using Model.Core;
using Model.Core.Advances;
using Model.Core.GameRules;

namespace RhyCiv.Tests.Advances;

/// <summary>
/// The research menu is not the whole tree. Civ II hands out "a menu of possible
/// advances (often not all that you have qualified for)", and this game offered
/// every advance the civilisation qualified for at every difficulty -- the menu
/// only ever shrank as advances were learned, never as the difficulty rose.
/// <para>
/// The narrowing here keeps the advances the ruleset itself rates most valuable
/// and drops the rest, so the computer's pick always survives the cut.
/// </para>
/// </summary>
public class ResearchCullingTests
{
    // Six advances that can all be begun at once, rated 2, 3, 4, 5, 6 and 3.
    private const int Alphabet = 0;
    private const int Bronze = 1;
    private const int Mysticism = 2;
    private const int Philosophy = 3;
    private const int Monotheism = 4;
    private const int Writing = 5;

    [Theory]
    [InlineData((int)DifficultyType.Chieftain, 6)]
    [InlineData((int)DifficultyType.Warlord, 6)]
    [InlineData((int)DifficultyType.Prince, 5)]
    [InlineData((int)DifficultyType.King, 4)]
    [InlineData((int)DifficultyType.Emperor, 3)]
    [InlineData((int)DifficultyType.Deity, 2)]
    public void Culling_OffersFewerAdvancesAsTheDifficultyRises(int difficulty, int offered)
    {
        var (game, civ) = Board(difficulty);

        Assert.Equal(offered,
            AdvanceFunctions.CalculateAvailableResearch(game, civ).Count);
    }

    [Fact]
    public void Culling_KeepsTheHighestRatedAdvancesAndDropsTheLowest()
    {
        var (game, civ) = Board((int)DifficultyType.Deity);

        var offered = AdvanceFunctions.CalculateAvailableResearch(game, civ)
            .Select(a => a.Index)
            .OrderBy(i => i)
            .ToList();

        // Monotheism (6) and Philosophy (5) survive; Alphabet (2) does not.
        Assert.Equal(new[] { Philosophy, Monotheism }, offered);
    }

    [Fact]
    public void Culling_NeverEmptiesTheMenu()
    {
        var advances = new[] { Advance("Alphabet", Alphabet, aiValue: 2) };
        var game = new MockGame
        {
            Rules = new Rules { Advances = advances },
            DifficultyLevel = (int)DifficultyType.Deity,
        };
        var civ = new Civilization
        {
            Id = 1,
            Advances = new bool[advances.Length],
            AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch],
        };

        var offered = AdvanceFunctions.CalculateAvailableResearch(game, civ);

        Assert.Equal(new[] { Alphabet }, offered.Select(a => a.Index));
    }

    private static (MockGame Game, Civilization Civ) Board(int difficulty)
    {
        var advances = new[]
        {
            Advance("Alphabet", Alphabet, aiValue: 2),
            Advance("Bronze Working", Bronze, aiValue: 3),
            Advance("Mysticism", Mysticism, aiValue: 4),
            Advance("Philosophy", Philosophy, aiValue: 5),
            Advance("Monotheism", Monotheism, aiValue: 6),
            Advance("Writing", Writing, aiValue: 3),
        };

        var civ = new Civilization
        {
            Id = 1,
            Advances = new bool[advances.Length],
            AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch],
        };

        return (new MockGame
        {
            Rules = new Rules { Advances = advances },
            DifficultyLevel = difficulty,
        }, civ);
    }

    // No prerequisites, so all six can be begun at once.
    private static Advance Advance(string name, int index, int aiValue) =>
        new() { Name = name, Index = index, AIvalue = aiValue, Prereq1 = -1, Prereq2 = -1 };
}