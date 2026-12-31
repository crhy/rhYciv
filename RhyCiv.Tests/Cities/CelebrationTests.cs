using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;
using Moq;

namespace RhyCiv.Tests.Cities;

/// <summary>
/// Issue #131, item 4: We Love the King Day had only ever been read off the
/// record it produces (<c>CityHappiness.CanCelebrate</c>), never off a turn the
/// game actually runs, and never under the two governments Civ II gives the
/// celebration bonus to. These run <c>GameTurn.CitiesTurn</c> over a real game
/// and check what the player is told and what the city's yields become.
/// </summary>
public class CelebrationTests
{
    [Fact]
    public void ARepublicCityWithNoUnhappyCitizensCelebratesOnItsTurn()
    {
        var (city, game, player) = CelebratingCity(GovernmentType.Republic);

        game.CitiesTurn(player);

        Assert.True(city.WeLoveKingDay);
        Assert.Single(player.CelebrationsStarted);
        Assert.Same(city, player.CelebrationsStarted[0]);
        Assert.Empty(player.CelebrationsCanceled);
    }

    [Fact]
    public void ADemocracyCityCelebratesTheSameWay()
    {
        var (city, game, player) = CelebratingCity(GovernmentType.Democracy);

        game.CitiesTurn(player);

        Assert.True(city.WeLoveKingDay);
        Assert.Single(player.CelebrationsStarted);
        Assert.Same(city, player.CelebrationsStarted[0]);
    }

    [Fact]
    public void ACelebrationEndsWhenTheCityTurnsUnhappy()
    {
        var (city, game, player) = CelebratingCity(GovernmentType.Republic);

        game.CitiesTurn(player);
        Assert.True(city.WeLoveKingDay);

        // The same city grown past its born-content threshold: the celebration
        // ends on the turn it turns unhappy, and the player is told.
        city.Size = 8;
        city.SurplusHunger = 0;
        city.FoodInStorage = 0;

        game.CitiesTurn(player);

        Assert.False(city.WeLoveKingDay);
        Assert.Single(player.CelebrationsCanceled);
        Assert.Same(city, player.CelebrationsCanceled[0]);
        Assert.True(city.CalculateHappiness(game).UnhappyCitizens > 0);
    }

    [Fact]
    public void DespotismCelebrationKeepsTheLowOrganisationTilePenalty()
    {
        // Civ II's celebration bonus -- rapture growth and the +1 trade on every
        // trade-producing tile -- is Republic / Democracy only, and it never
        // removes the Despotism / Monarchy tile penalty (CIV2-PARITY-DEEP-AUDIT
        // CE3). A celebrating Despotism city therefore yields exactly what the
        // same city yields while it riots.
        var (game, _, civ, city) = CelebrationFixture(GovernmentType.Despotism);

        city.CalculateOutput((int)GovernmentType.Despotism, game.Object);
        var quiet = (Production: city.TotalProduction, TileTrade: city.TileTrade);

        city.WeLoveKingDay = true;
        city.CalculateOutput((int)GovernmentType.Despotism, game.Object);

        Assert.Equal(0, city.GetOrganizationLevel(game.Object.Rules));
        Assert.Equal(quiet.Production, city.TotalProduction);
        Assert.Equal(quiet.TileTrade, city.TileTrade);
        Assert.Equal(101, city.TotalProduction);
        Assert.Equal(99, city.TileTrade);
    }

    [Fact]
    public void RepublicCelebrationZeroesCorruptionAndWaste()
    {
        var (game, _, civ, city) = CelebrationFixture(GovernmentType.Republic);

        city.CalculateOutput((int)GovernmentType.Republic, game.Object);
        Assert.Equal(30, city.Corruption);
        Assert.Equal(10, city.Waste);

        city.WeLoveKingDay = true;
        city.CalculateOutput((int)GovernmentType.Republic, game.Object);

        // Republic sits at organisation level 2 already, so the celebration takes
        // it to 3: the yields stay where they were -- Republic pays neither the
        // low-organisation penalty nor the extra trade a level above 1 buys --
        // and what the celebration does buy is the government's corruption and
        // waste going to zero for the length of the party.
        Assert.Equal(3, city.GetOrganizationLevel(game.Object.Rules));
        Assert.Equal(102, city.TotalProduction);
        Assert.Equal(101, city.TileTrade);
        Assert.Equal(0, city.Corruption);
        Assert.Equal(0, city.Waste);
        Assert.Equal(101, city.Trade);
    }

    [Fact]
    public void DemocracyCelebrationStaysOnTheDemocracyCorruptionTable()
    {
        // The government index is shifted one step during a celebration; past
        // Democracy there is no step left, and the switch's default branch is
        // Anarchy's. A celebrating Democracy city must keep Democracy's own
        // zero corruption and waste rather than fall off the end of the table.
        var (game, _, civ, city) = CelebrationFixture(GovernmentType.Democracy);
        civ.Government = (int)GovernmentType.Democracy;

        city.WeLoveKingDay = true;
        city.CalculateOutput((int)GovernmentType.Democracy, game.Object);

        Assert.Equal(0, city.Corruption);
        Assert.Equal(0, city.Waste);
        Assert.Equal(101, city.Trade);
    }

    /// <summary>
    /// A real game, one city, and the player told when its celebration starts and
    /// ends. The city is given three citizens, no unhappy ones and six luxury
    /// points -- enough for <c>CanCelebrate</c> -- with its food store held flat
    /// so the turn's growth branch cannot move the size under test.
    /// </summary>
    private static (City City, Game Game, MockPlayer Player) CelebratingCity(
        GovernmentType government)
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var player = new MockPlayer(game.GetPlayerCiv);
        game.ConnectPlayer(player);
        var civ = game.GetPlayerCiv;

        civ.Government = (int)government;
        civ.TaxRate = 0;
        civ.ScienceRate = 0;

        var city = CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Celebrating");
        city.Size = 3;
        city.Trade = 6;
        city.SurplusHunger = 0;
        city.FoodInStorage = 0;

        return (city, game, player);
    }

    /// <summary>
    /// One city on one square worth 102 shields / 100 trade, one unit in support,
    /// and the seven shipped governments at a fixed distance -- the fixture
    /// <c>CityExtensionsTests</c> uses for its waste and corruption table, so the
    /// figures below are the same ones those tests pin.
    /// </summary>
    internal static (Mock<IGame> Game, Rules Rules, Civilization Civ, City City) CelebrationFixture(
        GovernmentType government)
    {
        var distance = 16;
        var rules = new Rules
        {
            Governments =
            [
                new Government { Name = "Anarchy", Level = 0, Distance = distance, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Despotism", Level = 0, Distance = distance, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Monarchy", Level = 1, Distance = distance, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Communism", Level = 1, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Fundamentalism", Level = 1, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Republic", Level = 2, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Democracy", Level = 2, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() }
            ]
        };

        var civ = new Civilization { Id = 1, Government = (int)government, PlayerType = PlayerType.Local };
        var map = new Map(true, 5) { XDim = 40, YDim = 100 };
        map.Tile = new Tile[40, 100];
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                var tile = new Tile(x, y, new Terrain
                {
                    Name = "Plains",
                    Type = TerrainType.Plains,
                    Specials = Array.Empty<Special>(),
                    Defense = 100
                }, 0, map, x + y * 40, new bool[2]);
                tile.SetVisible(civ.Id);
                map.Tile[x, y] = tile;
            }
        }

        var location = map.Tile[10, 4];
        location.Terrain.Food = 5;
        location.Terrain.Shields = 102;
        location.Terrain.Trade = 100;

        var city = new City { Owner = civ, Location = location, Size = 4, Name = "Celebrating" };
        location.CityHere = city;
        location.WorkedBy = city;
        civ.Cities.Add(city);
        civ.Units.Add(new Unit
        {
            Owner = civ,
            HomeCity = city,
            TypeDefinition = new UnitDefinition { Flags = new bool[20] }
        });

        var game = new Mock<IGame>();
        game.Setup(g => g.Rules).Returns(rules);
        game.Setup(g => g.MaxDistance).Returns(100.0);
        game.Setup(g => g.AllCivilizations).Returns(new List<Civilization> { civ });
        return (game, rules, civ, city);
    }
}