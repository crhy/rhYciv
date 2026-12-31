using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.UnitActions;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Player;
using Model.Core.Units;
using RhyCiv.Tests.Mocks;

namespace RhyCiv.Tests.UnitActions;

/// <summary>
/// Industrial Sabotage (Civilopedia): an agent walks into somebody else's city and
/// blows one building out of it. The Diplomat is spent on the job, as Civ II spends
/// one; a Spy walks away having used a move.
/// </summary>
public class SabotageTests
{
    [Fact]
    public void SabotageDestroysAChosenBuilding()
    {
        var (game, mine, theirs, city) = World();
        var temple = Building("Temple", 1);
        city.AddImprovement(temple);
        var diplomat = DiplomatOf(mine, game);

        Assert.True(DiplomatActions.Sabotage(game, diplomat, city, temple));

        Assert.False(city.ImprovementExists(temple.Type));
        Assert.True(diplomat.Dead);
    }

    [Fact]
    public void SabotageOfSomethingTheCityDoesNotHaveCostsNothing()
    {
        var (game, mine, _, city) = World();
        var diplomat = DiplomatOf(mine, game);

        Assert.False(DiplomatActions.Sabotage(game, diplomat, city, Building("Temple", 1)));

        Assert.False(diplomat.Dead);
    }

    [Fact]
    public void ASpyWalksAwayFromTheRubble()
    {
        var (game, mine, _, city) = World();
        // A Spy's survival is by chance; this test is about the Spy walking away,
        // so the roll is seeded to land on surviving.
        game.Random = new FastRandom(SeedThatSurvives());
        var temple = Building("Temple", 1);
        city.AddImprovement(temple);
        var spy = DiplomatOf(mine, game);
        spy.TypeDefinition.Type = (int)UnitType.Spy;

        Assert.True(DiplomatActions.Sabotage(game, spy, city, temple));

        Assert.False(city.ImprovementExists(temple.Type));
        Assert.False(spy.Dead);
    }

    /// <summary>A seed whose first roll lands under the Spy's survival chance.</summary>
    private static int SeedThatSurvives()
    {
        for (var seed = 1; seed < 10_000; seed++)
        {
            if (new FastRandom(seed).Next(100) < 50)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("no seed found");
    }

    private static (MockGame Game, Civilization Mine, Civilization Theirs, City City) World()
    {
        var map = new Map(true, 0) { Tile = new Tile[4, 4], XDim = 4, YDim = 4 };
        var terrain = new Terrain { Type = TerrainType.Grassland, MoveCost = 1, Specials = [] };
        for (var x = 0; x < map.XDim; x++)
        for (var y = 0; y < map.YDim; y++)
        {
            map.Tile[x, y] = new Tile(x * 2 + y % 2, y, terrain, 1, map, x, new bool[2]);
        }

        var mine = new Civilization { Id = 0, TribeName = "Americans", Money = 1000 };
        var theirs = new Civilization { Id = 1, TribeName = "Romans" };

        var game = new MockGame
        {
            AllCivilizations = [mine, theirs],
            Maps = new List<Map> { map },
            Rules = new Rules { Governments = [new Government()] },
            Players = new IPlayer[] { new MockPlayer(mine), new MockPlayer(theirs) },
        };

        var city = new City { Name = "Rome", Location = map.Tile[2, 2], Owner = theirs, Size = 2 };
        map.Tile[2, 2].CityHere = city;
        theirs.Cities.Add(city);

        return (game, mine, theirs, city);
    }

    private static Unit DiplomatOf(Civilization owner, MockGame game)
    {
        var tile = game.Maps[0].Tile[1, 1];
        var unit = new Unit
        {
            Owner = owner,
            Dead = false,
            X = tile.X,
            Y = tile.Y,
            CurrentLocation = tile,
            TypeDefinition = new UnitDefinition
            {
                Name = "Diplomat",
                Domain = UnitGas.Ground,
                Move = 6,
                Attack = 0,
                Defense = 1,
                AIrole = AiRoleType.Diplomacy,
                Flags = Enumerable.Repeat(false, 20).ToArray(),
            },
        };
        owner.Units.Add(unit);
        return unit;
    }

    private static Improvement Building(string name, int type) =>
        new() { Name = name, Type = type, Cost = 40 };
}