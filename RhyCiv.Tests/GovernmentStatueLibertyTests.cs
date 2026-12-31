using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Tests.Mocks;
using Model.Core;
using Model.Core.Advances;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;

namespace RhyCiv.Tests;

/// <summary>
/// The Statue of Liberty (Civilopedia): a civilisation that raises it may change
/// government without the advance that normally opens each form, and a revolution
/// costs greatly reduced disruption -- one turn of Anarchy instead of two.
/// </summary>
public class GovernmentStatueLibertyTests
{
    private const int MonarchyAdvance = 53;

    [Fact]
    public void WithoutTheStatueAMonarchyNeedsItsAdvance()
    {
        var (_, civ, _) = Board();

        Assert.False(GovernmentFunctions.CanForm(civ, GovernmentType.Monarchy, BoardRules()));
    }

    [Fact]
    public void TheStatueOpensEveryGovernmentWithoutItsAdvance()
    {
        var (_, civ, city) = Board();
        RaiseStatue(city, civ);

        Assert.True(GovernmentFunctions.CanForm(civ, GovernmentType.Monarchy, BoardRules()));
        Assert.True(GovernmentFunctions.CanForm(civ, GovernmentType.Democracy, BoardRules()));
    }

    [Fact]
    public void TheStatueShortensARevolutionToOneTurnOfAnarchy()
    {
        var (game, civ, city) = Board();
        RaiseStatue(city, civ);

        GovernmentFunctions.BeginRevolution(game, civ);

        Assert.Equal((int)GovernmentType.Anarchy, civ.Government);
        Assert.Equal(1, civ.AnarchyTurnsRemaining);
    }

    [Fact]
    public void WithoutTheStatueARevolutionStillCostsTwoTurns()
    {
        var (game, civ, _) = Board();
        civ.Advances[MonarchyAdvance] = true;

        GovernmentFunctions.BeginRevolution(game, civ);

        Assert.Equal(GovernmentFunctions.AnarchyTurns, civ.AnarchyTurnsRemaining);
    }

    private static Rules BoardRules()
    {
        var governments = new Government[7];
        for (var i = 0; i < governments.Length; i++)
        {
            governments[i] = new Government
            {
                Name = ((GovernmentType)i).ToString(),
                MaxRates = new Dictionary<string, int> { ["Science"] = 60, ["Tax"] = 60 },
            };
        }

        var advances = new Advance[100];
        for (var i = 0; i < advances.Length; i++)
        {
            advances[i] = new Advance { Index = i, Name = $"Advance {i}", Prereq1 = -1, Prereq2 = -1 };
        }
        advances[MonarchyAdvance].Name = "Monarchy";

        return new Rules { Advances = advances, Governments = governments };
    }

    private static (MockGame Game, Civilization Civ, City City) Board()
    {
        var rules = BoardRules();
        var civ = new Civilization
        {
            Id = 0,
            TribeName = "Americans",
            PlayerType = PlayerType.Local,
            Government = (int)GovernmentType.Despotism,
            Advances = new bool[rules.Advances.Length],
            AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch],
        };

        var map = new Map(true, 0) { XDim = 10, YDim = 10 };
        map.Tile = new Tile[10, 10];
        var tile = new Tile(0, 0, new Terrain { Type = TerrainType.Plains }, 0, map, 0, new bool[2]);
        map.Tile[0, 0] = tile;

        var city = new City { Owner = civ, Name = "Alesia", Location = tile, MapIndex = 0, Size = 1 };
        civ.Cities.Add(city);

        return (new MockGame
        {
            Rules = rules,
            AllCivilizations = [civ],
            Players = [new MockPlayer(civ)],
        }, civ, city);
    }

    private static void RaiseStatue(City city, Civilization civ)
    {
        city.AddImprovement(new Improvement
        {
            Type = (int)ImprovementType.StatueLiberty,
            Name = "Statue of Liberty",
            ExpiresAt = -1,
        });
    }
}