using RhyCiv.Engine;
using RhyCiv.Engine.Advances;
using RhyCiv.Engine.Enums;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Units;

namespace RhyCiv.Tests.Units;

/// <summary>
/// Leonardo's Workshop (Civilopedia): a civilisation that holds it upgrades its
/// obsolete units to the next equivalent unit for free when the advance that brings
/// the replacement is researched. Warriors become Phalanx the moment Bronze Working
/// is known, and nothing is paid for the change.
/// </summary>
public class LeonardoWorkshopTests
{
    [Fact]
    public void TheWorkshopUpgradesAnObsoleteUnitForFree()
    {
        var (game, civ, rules) = Board(withWorkshop: true);
        var warrior = rules.UnitTypes.First(unit => unit.Name == "Warriors");
        var unit = new Unit { Owner = civ, TypeDefinition = warrior };
        civ.Units.Add(unit);

        game.GiveAdvance(rules.AdvanceMappings["A08"], civ);

        Assert.Equal("Phalanx", unit.TypeDefinition.Name);
    }

    [Fact]
    public void WithoutTheWorkshopTheUnitStaysAsItWas()
    {
        var (game, civ, rules) = Board(withWorkshop: false);
        var warrior = rules.UnitTypes.First(unit => unit.Name == "Warriors");
        var unit = new Unit { Owner = civ, TypeDefinition = warrior };
        civ.Units.Add(unit);

        game.GiveAdvance(rules.AdvanceMappings["A08"], civ);

        Assert.Equal("Warriors", unit.TypeDefinition.Name);
    }

    private static (Game Game, Civilization Civ, Rules Rules) Board(bool withWorkshop)
    {
        var (game, _, rules) = CleanRoomGameFactory.CreateGame();
        var civ = game.GetPlayerCiv;
        var city = new City { Name = "Capital", Owner = civ };
        civ.Cities.Add(city);

        if (withWorkshop)
        {
            city.AddImprovement(new Improvement
            {
                Name = "Leonardo's Workshop",
                Type = (int)ImprovementType.DvWorkshop,
                ExpiresAt = -1,
            });
        }

        return (game, civ, rules);
    }
}