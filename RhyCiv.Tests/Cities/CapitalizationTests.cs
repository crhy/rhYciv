using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Production;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.Cities;
using Model.Core.Production;

namespace RhyCiv.Tests.Cities;

/// <summary>
/// A city producing Capitalization turns its shield output into treasury income
/// instead of accumulating construction progress (Civilopedia: "it converts the
/// city's shield output into additional treasury income instead of accumulating
/// construction progress"). The shields go to the owner's treasury one for one;
/// nothing is banked toward the 999-shield cost, so the building never finishes
/// while it stays in production.
/// </summary>
public class CapitalizationTests
{
    [Fact]
    public void ProducingCapitalization_ConvertsShieldsIntoGold()
    {
        var (game, city, player) = CityProducingCapitalization();
        var civ = game.GetPlayerCiv;
        var shields = city.Production;
        var tax = city.GetTax();
        var moneyBefore = civ.Money;

        game.CitiesTurn(player);

        Assert.Equal(0, city.ShieldsProgress);
        Assert.Equal(moneyBefore + tax + shields, civ.Money);
    }

    private static (Game Game, City City, MockPlayer Player) CityProducingCapitalization()
    {
        var (game, _, rules) = CleanRoomGameFactory.CreateGame();
        var player = new MockPlayer(game.GetPlayerCiv);
        game.ConnectPlayer(player);
        var civ = game.GetPlayerCiv;
        var city = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Alesia");
        city.FoodInStorage = 0;
        civ.Money = 500;

        var capitalization = rules.Improvements[(int)ImprovementType.Capitalization];
        Assert.True(capitalization.Prerequisite >= 0, $"prerequisite resolved to {capitalization.Prerequisite}");
        if (civ.Advances.Length <= capitalization.Prerequisite)
        {
            var grown = new bool[rules.Advances.Length];
            Array.Copy(civ.Advances, grown, civ.Advances.Length);
            civ.Advances = grown;
        }
        civ.Advances[capitalization.Prerequisite] = true;

        // The build list is filled at game start and only appended to as advances
        // are discovered, so the order has to be added here the way discovery would.
        ProductionPossibilities.AddItems(civ.Id, ProductionOrder.GetAll(rules)
            .OfType<BuildingProductionOrder>()
            .Where(order => order.Improvement.Type == (int)ImprovementType.Capitalization));

        city.ItemInProduction = ProductionPossibilities.GetAllowedProductionOrders(city)
            .OfType<BuildingProductionOrder>()
            .First(order => order.Improvement.Type == (int)ImprovementType.Capitalization);
        return (game, city, player);
    }
}