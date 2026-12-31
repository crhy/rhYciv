using RhyCiv.Engine;
using RhyCiv.Engine.Diplomacy;
using RhyCiv.Engine.Production;
using RhyCiv.Tests.Mocks;
using Model.Core;
using Model.Core.Advances;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Player;

namespace RhyCiv.Tests.Cities;

/// <summary>
/// Marco Polo's Embassy (Civilopedia): finishing it "establishes diplomatic
/// contact and embassies with every other civilization". The builder's courts
/// are opened to the whole world the moment the wonder stands.
/// </summary>
public class MarcoPoloEmbassyTests
{
    [Fact]
    public void MarcoPoloOpensContactAndEmbassiesWithEveryOtherCivilisation()
    {
        var (game, _, city) = World();
        var owner = city.Owner;

        WonderProgress.Completed(game, city, MarcoPolo());

        foreach (var rival in game.AllCivilizations.Where(c => c != owner && c.Alive))
        {
            Assert.True(DiplomacyFunctions.HaveMet(owner, rival),
                $"The {owner.TribeName} never met the {rival.TribeName}.");
            Assert.True(DiplomacyFunctions.HasEmbassyWith(owner, rival),
                $"The {owner.TribeName} holds no embassy with the {rival.TribeName}.");
        }
    }

    [Fact]
    public void OtherWondersLeaveRelationsAlone()
    {
        var (game, _, city) = World();

        WonderProgress.Completed(game, city, Pyramids());

        foreach (var rival in game.AllCivilizations.Where(c => c != city.Owner && c.Alive))
        {
            Assert.False(DiplomacyFunctions.HasEmbassyWith(city.Owner, rival));
        }
    }

    private static (MockGame Game, MockPlayer[] Players, City City) World()
    {
        var civilizations = new List<Civilization>
        {
            new() { Id = 0, TribeName = "Americans", Adjective = "American", Alive = true },
            new() { Id = 1, TribeName = "Romans", Adjective = "Roman", Alive = true },
            new() { Id = 2, TribeName = "Egyptians", Adjective = "Egyptian", Alive = true }
        };

        var marcoPolo = MarcoPolo();
        foreach (var civilization in civilizations)
        {
            civilization.Cities.Add(CityBuilding(civilization, $"{civilization.Adjective} capital", null));
        }

        var city = CityBuilding(civilizations[0], "Washington", marcoPolo);
        civilizations[0].Cities.Add(city);

        var players = civilizations.Select(civ => new MockPlayer(civ)).ToArray();
        var game = new MockGame
        {
            Rules = new Rules { Improvements = [marcoPolo] },
            AllCivilizations = civilizations,
            Players = players.Cast<IPlayer>().ToArray()
        };

        ProductionPossibilities.InitializeProductionLists(civilizations,
            [new BuildingProductionOrder(marcoPolo, 0, 0)]);

        return (game, players, city);
    }

    private static Improvement MarcoPolo() =>
        new()
        {
            Name = "Marco Polo's Embassy", Type = 48, Cost = 200, IsWonder = true,
            Prerequisite = AdvancesConstants.Nil, ExpiresAt = AdvancesConstants.Nil
        };

    private static Improvement Pyramids() =>
        new()
        {
            Name = "Pyramids", Type = 40, Cost = 200, IsWonder = true,
            Prerequisite = AdvancesConstants.Nil, ExpiresAt = AdvancesConstants.Nil
        };

    private static City CityBuilding(Civilization owner, string name, Improvement? wonder) =>
        new()
        {
            Name = name,
            Owner = owner,
            ItemInProduction = wonder == null
                ? new BuildingProductionOrder(new Improvement { Name = "Temple", Type = 1, Cost = 40 }, 1, 0)
                : new BuildingProductionOrder(wonder, 0, 0)
        };
}