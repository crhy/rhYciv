using System.Text.Json;
using System.Text.RegularExpressions;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Production;
using Model.Core.Units;
using RhyCiv.Engine;
using RhyCiv.Engine.Diplomacy;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.Production;
using RhyCiv.Engine.SaveLoad;
using RhyCiv.Engine.SaveLoad.SavFile;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;

namespace RhyCiv.Tests.SaveLoad;

/// <summary>
/// State the save format used to drop on the way out (#206): the production
/// switch penalty, the per-city support option, the airlift reception turn, the
/// cease-fire deadline and the trade routes a caravan opened. Each is set in a
/// real generated game, written out and read back the way the Load Game command
/// does it, and checked on the far side -- including a second consecutive round
/// trip, and a save stripped of the new fields to prove the old reader still
/// loads and falls back where it must.
/// </summary>
public class ReloadedStateTests : IDisposable
{
    private readonly string _directory =
        Directory.CreateTempSubdirectory("rhyciv-reload-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void ProductionChanged_SurvivesTheReloadAndTheSwitchBackCostsNothingMore()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var civ = game.GetPlayerCiv;
        var city = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Shield Test");

        var orders = ProductionOrder.GetAll(rules);
        var unitOrder = orders.OfType<UnitProductionOrder>().First();
        var buildingOrder = orders.OfType<BuildingProductionOrder>()
            .First(order => !order.Improvement.IsWonder);

        city.ItemInProduction = unitOrder;
        city.ShieldsProgress = 40;
        city.ChangeProduction(buildingOrder, rules);

        var expected = 40 - 40 * Math.Clamp(rules.Cosmic.ShieldPenaltyTypeChange, 0, 100) / 100;
        Assert.Equal(expected, city.ShieldsProgress);
        Assert.True(city.ProductionChanged);

        var reloaded = TwiceReloaded(game, ruleset);
        var reloadedCity = reloaded.AllCities.First(candidate => candidate.Name == "Shield Test");

        // The flag and the shields both come back, so switching back to the unit
        // charges nothing a second time: the penalty is once a turn, not once a
        // switch. Two consecutive round trips, because the issue asks for the
        // same assertions there.
        Assert.True(reloadedCity.ProductionChanged);
        Assert.Equal(expected, reloadedCity.ShieldsProgress);

        reloadedCity.ChangeProduction(unitOrder, rules);
        Assert.Equal(expected, reloadedCity.ShieldsProgress);
    }

    /// <summary>
    /// The migration fixture for the city fields: a save written before any of
    /// them carries none, and reads back as the behaviour those saves were played
    /// with -- no switch charged yet, support off, never lifted, no routes.
    /// </summary>
    [Fact]
    public void ALegacyCity_FallsBackToTheBehaviourOldSavesWerePlayedWith()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var civ = game.GetPlayerCiv;
        var city = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Legacy City");

        var orders = ProductionOrder.GetAll(rules);
        city.ItemInProduction = orders.OfType<UnitProductionOrder>().First();
        city.ShieldsProgress = 40;
        city.ChangeProduction(orders.OfType<BuildingProductionOrder>()
            .First(order => !order.Improvement.IsWonder), rules);
        city.SupportTroopsInCity = true;
        city.AirliftTurn = 3;
        city.TradeRoutes = [new TradeRoute { Commodity = rules.CaravanCommoditie[0], Destination = 0 }];
        city.ActiveTradeRoutes = 1;

        var path = Path.Combine(_directory, "legacy-city.sav");
        Write(game, ruleset, path);
        File.WriteAllText(path, WithoutProperties(File.ReadAllText(path),
            "ProductionChanged", "SupportTroopsInCity", "AirliftTurn", "Routes"));

        var reloaded = new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
        var reloadedCity = reloaded.AllCities.First(candidate => candidate.Name == "Legacy City");

        Assert.False(reloadedCity.ProductionChanged);
        Assert.False(reloadedCity.SupportTroopsInCity);
        Assert.Equal(-1, reloadedCity.AirliftTurn);
        Assert.Empty(reloadedCity.TradeRoutes);
        Assert.Equal(0, reloadedCity.ActiveTradeRoutes);

        // The shields the switch had already charged are still there: the penalty
        // is simply charged again on the next switch, as the turn reset allows.
        Assert.Equal(40 - 40 * Math.Clamp(rules.Cosmic.ShieldPenaltyTypeChange, 0, 100) / 100,
            reloadedCity.ShieldsProgress);
    }

    [Fact]
    public void SupportTroopsInCity_SurvivesTheReloadAndKeepsItsTroopsOnSupport()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var civ = game.GetPlayerCiv;
        var city = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Support Test");
        var unit = civ.Units.First(candidate => !candidate.Dead);
        unit.HomeCity = city;
        var government = rules.Governments[civ.Government];

        // The option is what forces the homed unit onto support whatever the
        // government's free budget would allow; without it the same unit is free.
        city.SupportTroopsInCity = false;
        city.SetUnitSupport(government);
        Assert.False(unit.NeedsSupport);

        city.SupportTroopsInCity = true;
        city.SetUnitSupport(government);
        Assert.True(unit.NeedsSupport);

        var reloaded = SaveAndLoad(game, ruleset);
        var reloadedCity = reloaded.AllCities.First(candidate => candidate.Name == "Support Test");
        var reloadedUnit = reloaded.AllCivilizations.First(candidate => candidate.Id == civ.Id)
            .Units.First(candidate => !candidate.Dead && candidate.HomeCity == reloadedCity);

        Assert.True(reloadedCity.SupportTroopsInCity);
        Assert.True(reloadedUnit.NeedsSupport);
    }

    [Fact]
    public void AirliftTurn_SurvivesTheReloadAndRefusesASecondLiftTheSameTurn()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var civ = game.GetPlayerCiv;

        var from = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Lift From");
        // The two starting settlers share a square, and founding a city consumes
        // the one that built it: the other is still standing on the new city's
        // square until it is walked off to found the far runway.
        var secondSettler = civ.Units.First(unit => !unit.Dead);
        secondSettler.CurrentLocation = from.Location
            .Neighbours().First(tile => tile.CityHere == null && tile.Type != TerrainType.Ocean);
        var to = CityActions.BuildCity(secondSettler, game, "Lift To");

        SeedAirbase(from.Location);
        SeedAirbase(to.Location);

        var plane = Airplane(civ);
        plane.CurrentLocation = from.Location;
        Assert.True(AirliftFunctions.TryAirlift(game, plane, to.Location));
        Assert.Equal(0, to.AirliftTurn);

        var reloaded = SaveAndLoad(game, ruleset);
        var reloadedTo = reloaded.AllCities.First(candidate => candidate.Name == "Lift To");
        var reloadedFrom = reloaded.AllCities.First(candidate => candidate.Name == "Lift From");

        // The explicit zero of the game's first turn is kept rather than read as
        // "never lifted", so the same-turn restriction still stands.
        Assert.Equal(0, reloadedTo.AirliftTurn);

        // A city tile's effects are not rebuilt on load, so the runways are
        // seeded as the issue's probe did.
        SeedAirbase(reloadedTo.Location);
        SeedAirbase(reloadedFrom.Location);
        var reloadedCiv = reloaded.AllCivilizations.First(candidate => candidate.Id == civ.Id);
        var secondPlane = Airplane(reloadedCiv);
        secondPlane.CurrentLocation = reloadedFrom.Location;

        Assert.False(AirliftFunctions.TryAirlift(reloaded, secondPlane, reloadedTo.Location));

        // On the next turn the same destination is offered again.
        var path = Path.Combine(_directory, "next-turn.sav");
        Write(game, ruleset, path);
        SetTurnNumber(path, 1);
        var nextTurn = new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
        var nextTo = nextTurn.AllCities.First(candidate => candidate.Name == "Lift To");
        var nextFrom = nextTurn.AllCities.First(candidate => candidate.Name == "Lift From");
        Assert.Equal(0, nextTo.AirliftTurn);
        Assert.Equal(1, nextTurn.TurnNumber);

        SeedAirbase(nextTo.Location);
        SeedAirbase(nextFrom.Location);
        var nextCiv = nextTurn.AllCivilizations.First(candidate => candidate.Id == civ.Id);
        var thirdPlane = Airplane(nextCiv);
        thirdPlane.CurrentLocation = nextFrom.Location;

        Assert.True(AirliftFunctions.TryAirlift(nextTurn, thirdPlane, nextTo.Location));
    }

    [Fact]
    public void CeaseFireDeadline_SurvivesReloadsAndExpiresOnItsTurn()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var a = game.GetPlayerCiv;
        var b = game.AllCivilizations.First(civilization =>
            civilization.Id != a.Id && civilization.PlayerType != PlayerType.Barbarians);

        DiplomacyFunctions.Between(a, b).CeaseFire = true;
        DiplomacyFunctions.Between(a, b).CeaseFireTurn = 1;
        DiplomacyFunctions.Between(b, a).CeaseFire = true;
        DiplomacyFunctions.Between(b, a).CeaseFireTurn = 1;

        var reloaded = SaveAndLoad(game, ruleset);
        var ra = reloaded.AllCivilizations.First(civilization => civilization.Id == a.Id);
        var rb = reloaded.AllCivilizations.First(civilization => civilization.Id == b.Id);

        // The deadline rides beside the flags for both parties, so it comes back
        // as the absolute turn it was, not as -1.
        Assert.True(DiplomacyFunctions.Between(ra, rb).CeaseFire);
        Assert.Equal(1, DiplomacyFunctions.Between(ra, rb).CeaseFireTurn);
        Assert.Equal(1, DiplomacyFunctions.Between(rb, ra).CeaseFireTurn);

        // On turn 0 the deadline has not come: the cease-fire stands.
        DiplomacyFunctions.ExpireCeaseFires(reloaded);
        Assert.True(DiplomacyFunctions.Between(ra, rb).CeaseFire);
        Assert.Equal(1, DiplomacyFunctions.Between(ra, rb).CeaseFireTurn);

        // Two consecutive round trips keep it, and on turn 1 it expires.
        var twice = TwiceReloaded((Game)reloaded, ruleset);
        var twiceA = twice.AllCivilizations.First(civilization => civilization.Id == a.Id);
        var twiceB = twice.AllCivilizations.First(civilization => civilization.Id == b.Id);
        Assert.True(DiplomacyFunctions.Between(twiceA, twiceB).CeaseFire);
        Assert.Equal(1, DiplomacyFunctions.Between(twiceA, twiceB).CeaseFireTurn);

        var path = Path.Combine(_directory, "ceasefire.sav");
        Write(twice, ruleset, path);
        SetTurnNumber(path, 1);
        var onTurnOne = new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
        var turnOneA = onTurnOne.AllCivilizations.First(civilization => civilization.Id == a.Id);
        var turnOneB = onTurnOne.AllCivilizations.First(civilization => civilization.Id == b.Id);

        DiplomacyFunctions.ExpireCeaseFires(onTurnOne);
        Assert.False(DiplomacyFunctions.Between(turnOneA, turnOneB).CeaseFire);
        Assert.Equal(-1, DiplomacyFunctions.Between(turnOneA, turnOneB).CeaseFireTurn);
    }

    [Fact]
    public void ALegacySaveWithoutTheDeadline_CountsFromTheTurnItWasLoaded()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var a = game.GetPlayerCiv;
        var b = game.AllCivilizations.First(civilization =>
            civilization.Id != a.Id && civilization.PlayerType != PlayerType.Barbarians);

        DiplomacyFunctions.Between(a, b).CeaseFire = true;
        DiplomacyFunctions.Between(a, b).CeaseFireTurn = 1;
        DiplomacyFunctions.Between(b, a).CeaseFire = true;
        DiplomacyFunctions.Between(b, a).CeaseFireTurn = 1;

        var path = Path.Combine(_directory, "legacy.sav");
        Write(game, ruleset, path);
        File.WriteAllText(path, WithoutProperties(File.ReadAllText(path), "CeaseFireTurns"));

        var reloaded = new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
        var ra = reloaded.AllCivilizations.First(civilization => civilization.Id == a.Id);
        var rb = reloaded.AllCivilizations.First(civilization => civilization.Id == b.Id);

        // The flag survives; the deadline is the relation's own -1, and the next
        // ExpireCeaseFires starts the count from the load turn as it always did.
        Assert.True(DiplomacyFunctions.Between(ra, rb).CeaseFire);
        Assert.Equal(-1, DiplomacyFunctions.Between(ra, rb).CeaseFireTurn);

        DiplomacyFunctions.ExpireCeaseFires(reloaded);
        Assert.True(DiplomacyFunctions.Between(ra, rb).CeaseFire);
        Assert.Equal(DiplomacyFunctions.CeaseFireDuration, DiplomacyFunctions.Between(ra, rb).CeaseFireTurn);
    }

    [Fact]
    public void TradeRoutes_SurviveTheReloadAndBringTheirTradeBack()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var civ = game.GetPlayerCiv;
        var rival = game.AllCivilizations.First(civilization =>
            civilization.Id != civ.Id && civilization.PlayerType != PlayerType.Barbarians);

        var home = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Trade Home");
        var foreign = CityActions.BuildCity(rival.Units.First(unit => !unit.Dead), game, "Trade Foreign");
        home.TileTrade = 10;
        foreign.TileTrade = 10;

        var caravan = new Unit
        {
            Owner = civ,
            HomeCity = home,
            CaravanCommodity = 1,
            TypeDefinition = new UnitDefinition
            {
                Name = "Caravan", Cost = 50, AIrole = AiRoleType.Trade,
                Flags = Enumerable.Repeat(false, 13).ToArray()
            }
        };
        civ.Units.Add(caravan);
        caravan.CurrentLocation = foreign.Location;

        CaravanActions.EstablishTradeRoute(game, caravan, foreign);

        Assert.Single(home.TradeRoutes);
        Assert.Single(foreign.TradeRoutes);
        Assert.Equal(1, home.ActiveTradeRoutes);
        Assert.Equal(3, CaravanActions.TradeFromRoutes(game, home));

        var moneyAfterDelivery = civ.Money;
        var scienceAfterDelivery = civ.Science;

        var reloaded = SaveAndLoad(game, ruleset);
        var reloadedHome = reloaded.AllCities.First(candidate => candidate.Name == "Trade Home");
        var reloadedCiv = reloaded.AllCivilizations.First(candidate => candidate.Id == civ.Id);

        Assert.Single(reloadedHome.TradeRoutes);
        Assert.Equal(1, reloadedHome.ActiveTradeRoutes);

        // The route points at the city it was opened to. Tile trade is worked out
        // from the city's squares each turn and is not part of the save, so the
        // squares are given the trade they had: with the route back the city earns
        // what the route is worth, and with none it earns nothing at all.
        var partner = reloaded.AllCities[reloadedHome.TradeRoutes[0].Destination];
        Assert.Equal("Trade Foreign", partner.Name);
        reloadedHome.TileTrade = 10;
        partner.TileTrade = 10;
        Assert.Equal(3, CaravanActions.TradeFromRoutes(reloaded, reloadedHome));

        // Restoring the routes must not pay for the delivery again.
        Assert.Equal(moneyAfterDelivery, reloadedCiv.Money);
        Assert.Equal(scienceAfterDelivery, reloadedCiv.Science);
    }

    [Fact]
    public void ARouteWithZeroIds_SurvivesTheReload()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        var civ = game.GetPlayerCiv;
        var home = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Zero Pair");

        // The legacy reader's empty-slot filter would drop this pair; the route
        // reader keeps every pair the city actually holds.
        home.TradeRoutes = [new TradeRoute { Commodity = rules.CaravanCommoditie[0], Destination = 0 }];
        home.ActiveTradeRoutes = 1;

        var reloaded = SaveAndLoad(game, ruleset);
        var reloadedHome = reloaded.AllCities.First(candidate => candidate.Name == "Zero Pair");

        Assert.Single(reloadedHome.TradeRoutes);
        Assert.Equal(0, reloadedHome.TradeRoutes[0].Destination);
        Assert.Equal(0, reloadedHome.TradeRoutes[0].Commodity.Id);
        Assert.Equal(1, reloadedHome.ActiveTradeRoutes);
    }

    private IGame SaveAndLoad(IGame game, Ruleset ruleset)
    {
        var path = Path.Combine(_directory, "roundtrip.sav");
        Write(game, ruleset, path);
        return new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
    }

    private IGame TwiceReloaded(IGame game, Ruleset ruleset)
    {
        var first = SaveAndLoad(game, ruleset);
        return SaveAndLoad(first, ruleset);
    }

    private static void Write(IGame game, Ruleset ruleset, string path)
    {
        var serializer = new GameSerializer();
        AtomicFile.Write(path,
            stream => serializer.Write(stream, game, ruleset, new Dictionary<string, string>()));
    }

    /// <summary>
    /// The turn the save is read as. TurnNumber is written only when it is not
    /// zero, so a save from the first turn has no such property to edit and gets
    /// one added instead.
    /// </summary>
    private static void SetTurnNumber(string path, int turn)
    {
        var text = File.ReadAllText(path);
        text = Regex.IsMatch(text, "\"TurnNumber\":\\s*\\d+")
            ? Regex.Replace(text, "\"TurnNumber\":\\s*\\d+", $"\"TurnNumber\": {turn}")
            : Regex.Replace(text, "(\"data\":\\s*\\{)", $"$1\n  \"TurnNumber\": {turn},");
        File.WriteAllText(path, text);
    }

    /// <summary>
    /// The save text with the named properties removed everywhere, the way an
    /// older build wrote it: a legacy fixture for the migration tests.
    /// </summary>
    private static string WithoutProperties(string text, params string[] names)
    {
        using var document = JsonDocument.Parse(text);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            WriteWithout(document.RootElement, writer, names);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteWithout(JsonElement element, Utf8JsonWriter writer, string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            element.WriteTo(writer);
            return;
        }

        writer.WriteStartObject();
        foreach (var property in element.EnumerateObject())
        {
            if (names.Contains(property.Name))
            {
                continue;
            }

            writer.WritePropertyName(property.Name);
            WriteValueWithout(property.Value, writer, names);
        }

        writer.WriteEndObject();
    }

    private static void WriteValueWithout(JsonElement value, Utf8JsonWriter writer, string[] names)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            WriteWithout(value, writer, names);
            return;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStartArray();
            foreach (var item in value.EnumerateArray())
            {
                WriteValueWithout(item, writer, names);
            }

            writer.WriteEndArray();
            return;
        }

        value.WriteTo(writer);
    }

    private static void SeedAirbase(Tile tile)
    {
        tile.EffectsList.Add(new ActiveEffect(
            new TerrainImprovementAction { Target = ImprovementConstants.Airbase },
            ImprovementTypes.Airbase));
    }

    private static Unit Airplane(Civilization owner) => new()
    {
        Owner = owner,
        TypeDefinition = new UnitDefinition
        {
            Move = 3, Range = 4, Flags = new bool[15], Domain = UnitGas.Air
        }
    };
}