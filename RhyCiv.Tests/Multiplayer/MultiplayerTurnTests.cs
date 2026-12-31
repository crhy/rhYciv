using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Multiplayer;
using RhyCiv.Engine.Production;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.Units;

namespace RhyCiv.Tests.Multiplayer;

/// <summary>
/// Native multiplayer (matrix rows 14-15 of docs/CIV2-UI-ADDITIONS.md) end to end
/// over a real loopback connection: a client joins and is given a civilisation,
/// its orders arrive at the host, the host resolves the turn, and the client lives
/// on the game the host sends back.
/// </summary>
public class MultiplayerTurnTests
{
    [Fact]
    public async Task AJoiningClientPlaysItsCivilisationAndItsOrdersResolveOnTheHost()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        var hostCiv = game.GetPlayerCiv;
        game.ConnectPlayer(new MockPlayer(hostCiv));

        CityActions.BuildCity(hostCiv.Units.First(unit => !unit.Dead), game, "Alesia");
        var rivalCiv = game.AllCivilizations
            .First(civ => civ.Id != hostCiv.Id && civ.PlayerType != PlayerType.Barbarians);
        var rivalCity = CityActions.BuildCity(rivalCiv.Units.First(unit => !unit.Dead), game, "Barbaricum");

        // The settler that founded the city is spent, so the civilisation the client
        // will play has a warrior of its own to give an order to.
        var rivalUnit = new Unit
        {
            Owner = rivalCiv,
            TypeDefinition = rules.UnitTypes[(int)UnitType.Warriors],
            Order = (int)OrderType.NoOrders,
            MapIndex = rivalCity.Location.Z,
            X = rivalCity.X,
            Y = rivalCity.Y,
            CurrentLocation = rivalCity.Location,
            Id = rivalCiv.Units.Count,
        };
        rivalCiv.Units.Add(rivalUnit);

        var host = new MultiplayerHost(game, rules, ruleset);
        host.Start();

        // The client parses its own rules for every state it takes: the game's
        // constructor runs the ruleset's scripts over the rules it is given, so
        // sharing one set of rules between two games adds the same effect twice.
        var (client, _, joinedGame) = await MultiplayerClient.Connect("127.0.0.1", host.Port, ruleset);

        // The client took a civilisation of its own, and the game it holds is the
        // host's game as it stood: both cities are there.
        Assert.NotEqual(hostCiv.Id, client.CivId);
        Assert.Equal(client.CivId, joinedGame.AllCivilizations.First(c => c.Id == client.CivId).Id);
        Assert.Contains(joinedGame.AllCities, city => city.Name == "Alesia");
        Assert.Contains(joinedGame.AllCities, city => city.Name == "Barbaricum");

        // The client's turn: fortify its unit, and give its city a project the
        // engine allows it.
        var rivalCityOnClient = joinedGame.AllCities.First(city => city.Name == "Barbaricum");
        var allowed = ProductionPossibilities.GetAllowedProductionOrders(rivalCityOnClient);
        // The dearest thing it may build, so the turn cannot finish it: the point
        // is that the project the client chose is the one that comes back.
        var target = allowed
            .Where(order => !ReferenceEquals(order, rivalCityOnClient.ItemInProduction))
            .OrderByDescending(order => order.Cost)
            .First();

        var orders = new MultiplayerOrders
        {
            Civ = client.CivId,
            Units = [new MultiplayerUnitOrder(rivalCiv.Units.Where(unit => !unit.Dead).ToList().IndexOf(rivalUnit),
                (int)OrderType.Fortify, rivalUnit.X, rivalUnit.Y, rivalUnit.CurrentLocation.Z)],
            Cities = [new MultiplayerCityOrder(joinedGame.AllCities.IndexOf(rivalCityOnClient), target.Title)],
        };
        client.SendOrders(orders);

        Assert.True(await host.UntilOrdersArrive(), "the host never received the client's orders");

        // The host's own end of turn, as the End Turn command runs it, then the
        // session resolves the remote civilisation and sends the game back.
        if (game.ProcessEndOfTurn())
        {
            game.ChoseNextCiv();
        }

        host.SubmitTurn();

        var (turn, received) = client.ReceiveState();
        Assert.True(turn >= 0);

        var receivedRivalCity = received.AllCities.First(city => city.Name == "Barbaricum");
        Assert.Equal(client.CivId, receivedRivalCity.OwnerId);
        Assert.NotNull(receivedRivalCity.ItemInProduction);
        Assert.Equal(target.Title, receivedRivalCity.ItemInProduction.Title);

        var receivedRival = received.AllCivilizations.First(civ => civ.Id == client.CivId);
        var receivedUnit = receivedRival.Units.First(unit => unit.Type == (int)UnitType.Warriors);
        Assert.True(receivedUnit.Order is (int)OrderType.Fortify or (int)OrderType.Fortified,
            $"the fortified unit came back as order {receivedUnit.Order}");

        // The host's own city is untouched by the client's orders.
        var receivedHostCity = received.AllCities.First(city => city.Name == "Alesia");
        Assert.Equal(hostCiv.Id, receivedHostCity.OwnerId);
    }
}