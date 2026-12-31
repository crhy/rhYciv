using Moq;
using RhyCiv.Engine;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Production;
using RaylibUI.RunGame.Commands;

namespace RhyCiv.Tests.Production;

/// <summary>
/// The City Status advisor (matrix row 31 of docs/CIV2-UI-ADDITIONS.md) sorts its
/// table by the column whose header cell was clicked, and clicking the same column
/// again reverses the order. The sort itself is the tested surface: the header row
/// and its click wiring are the Raylib client's, and the order the rows take comes
/// from <see cref="FindCity.SortCities"/>.
/// </summary>
public class CityStatusAdvisorColumnSortTests
{
    [Fact]
    public void CitiesSortByTheChosenColumn()
    {
        var (game, _) = ATwoCivGameWithACityEach();
        game.AllCities[0].Size = 5;
        game.AllCities[1].Size = 1;

        var bySize = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Size, ascending: true);

        Assert.Equal(game.AllCities[1], bySize[0]);
        Assert.Equal(game.AllCities[0], bySize[1]);
    }

    [Fact]
    public void ClickingTheSameColumnAgainReversesTheOrder()
    {
        var (game, _) = ATwoCivGameWithACityEach();
        game.AllCities[0].Size = 2;
        game.AllCities[1].Size = 9;

        var ascending = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Size, ascending: true);
        var descending = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Size, ascending: false);

        Assert.Same(ascending[^1], descending[0]);
        Assert.Same(ascending[0], descending[^1]);
    }

    [Fact]
    public void NumericColumnsCompareByValueNotByText()
    {
        var (game, _) = ATwoCivGameWithACityEach();
        // "10" sorts before "2" as text; the column must not.
        game.AllCities[0].Size = 2;
        game.AllCities[1].Size = 10;

        var sorted = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Size, ascending: true);

        Assert.Equal(2, sorted[0].Size);
        Assert.Equal(10, sorted[1].Size);
    }

    [Fact]
    public void TiesFallBackToTheCityNameSoTheOrderIsTheSameEveryTime()
    {
        var (game, _) = ATwoCivGameWithACityEach();
        game.AllCities[0].Size = 3;
        game.AllCities[1].Size = 3;
        var names = game.AllCities.Select(c => c.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();

        var sorted = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Size, ascending: true);

        Assert.Equal(names, sorted.Select(c => c.Name).ToList());
    }

    [Fact]
    public void TheTribeColumnGroupsCitiesByTheirOwner()
    {
        var (game, _) = ATwoCivGameWithACityEach();
        var owners = game.AllCities.Select(c => c.Owner.Adjective).ToList();

        var sorted = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Tribe, ascending: true);

        Assert.Equal(
            owners.OrderBy(o => o, StringComparer.CurrentCultureIgnoreCase).ToList(),
            sorted.Select(c => c.Owner.Adjective).ToList());
    }

    [Fact]
    public void TheMakingColumnSortsByWhatTheCityIsBuilding()
    {
        var (game, _) = ATwoCivGameWithACityEach();
        game.AllCities[0].ItemInProduction = Project("Ziggurat");
        game.AllCities[1].ItemInProduction = Project("Library");

        var sorted = FindCity.SortCities(game.AllCities, FindCity.CityStatusColumn.Making, ascending: true);

        Assert.Equal("Library", sorted[0].ItemInProduction.Title);
        Assert.Equal("Ziggurat", sorted[1].ItemInProduction.Title);
    }

    private static IProductionOrder Project(string title)
    {
        var order = new Mock<IProductionOrder>();
        order.Setup(o => o.Title).Returns(title);
        return order.Object;
    }

    /// <summary>
    /// The shared two-civ test game, one city founded per civ so the Tribe column
    /// has two tribes to sort.
    /// </summary>
    private static (Game Game, Rules Rules) ATwoCivGameWithACityEach()
    {
        var (game, _, rules) = CleanRoomGameFactory.CreateGame();
        var player = new MockPlayer(game.GetPlayerCiv);
        game.ConnectPlayer(player);

        var names = new[] { "Alesia", "Barbaricum" };
        var playable = game.AllCivilizations
            .Where(civ => civ.PlayerType != PlayerType.Barbarians)
            .ToList();
        for (var i = 0; i < playable.Count; i++)
        {
            CityActions.BuildCity(playable[i].Units.First(unit => !unit.Dead), game, names[i]);
        }

        return (game, rules);
    }
}