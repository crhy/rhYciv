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
/// A Spy is not certain to walk away from a job (docs/CIV2-COMPARISON.md: "a Spy's
/// survival is currently certain rather than a chance, and Civ II moves a surviving
/// Spy to the nearest friendly city"). A Spy that survives is moved to the nearest
/// city of its own civilisation; one that is caught dies where it stood.
/// </summary>
public class SpySurvivalTests
{
    [Fact]
    public void ASpyWhoSurvivesIsMovedToTheNearestFriendlyCity()
    {
        var (game, mine, _, city) = World();
        var near = CityAt(mine, game.Maps[0].Tile[4, 3], "Near");
        CityAt(mine, game.Maps[0].Tile[0, 0], "Far");
        game.Random = new FastRandom(SeedWhere(survives: true));

        var spy = SpyOf(mine, game, city.Location);
        var temple = Building("Temple", 1);
        city.AddImprovement(temple);

        Assert.True(DiplomatActions.Sabotage(game, spy, city, temple));

        Assert.False(spy.Dead);
        Assert.Same(near.Location, spy.CurrentLocation);
        Assert.Contains(spy, near.Location.UnitsHere);
    }

    [Fact]
    public void ASpyWhoIsCaughtDiesInplace()
    {
        var (game, mine, _, city) = World();
        CityAt(mine, game.Maps[0].Tile[4, 3], "Near");
        game.Random = new FastRandom(SeedWhere(survives: false));

        var spy = SpyOf(mine, game, city.Location);
        var temple = Building("Temple", 1);
        city.AddImprovement(temple);

        Assert.True(DiplomatActions.Sabotage(game, spy, city, temple));

        Assert.True(spy.Dead);
        Assert.Same(city.Location, spy.CurrentLocation);
    }

    /// <summary>A seed whose first roll lands on the side of the chance being tested.</summary>
    private static int SeedWhere(bool survives)
    {
        for (var seed = 1; seed < 10_000; seed++)
        {
            if ((new FastRandom(seed).Next(100) < 50) == survives)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("no seed found");
    }

    private static (MockGame Game, Civilization Mine, Civilization Theirs, City City) World()
    {
        var map = new Map(true, 0) { Tile = new Tile[8, 8], XDim = 8, YDim = 8 };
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

        var city = new City { Name = "Rome", Location = map.Tile[4, 4], Owner = theirs, Size = 2 };
        map.Tile[4, 4].CityHere = city;
        theirs.Cities.Add(city);

        return (game, mine, theirs, city);
    }

    private static City CityAt(Civilization owner, Tile tile, string name)
    {
        var city = new City { Name = name, Location = tile, Owner = owner, Size = 1 };
        tile.CityHere = city;
        owner.Cities.Add(city);
        return city;
    }

    private static Unit SpyOf(Civilization owner, MockGame game, Tile tile)
    {
        var unit = new Unit
        {
            Owner = owner,
            Dead = false,
            X = tile.X,
            Y = tile.Y,
            CurrentLocation = tile,
            TypeDefinition = new UnitDefinition
            {
                Name = "Spy",
                Domain = UnitGas.Ground,
                Move = 6,
                Attack = 0,
                Defense = 1,
                AIrole = AiRoleType.Diplomacy,
                Type = (int)UnitType.Spy,
                Flags = Enumerable.Repeat(false, 20).ToArray(),
            },
        };
        owner.Units.Add(unit);
        return unit;
    }

    private static Improvement Building(string name, int type) =>
        new() { Name = name, Type = type, Cost = 40 };
}