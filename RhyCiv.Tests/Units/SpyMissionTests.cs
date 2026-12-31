using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Production;
using RhyCiv.Engine.UnitActions;
using Model.Constants;
using Model.Core;
using Model.Core.Advances;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;
using RhyCiv.Tests.Mocks;

namespace RhyCiv.Tests.Units;

/// <summary>
/// What a Spy's missions cost it, from Civ II's own mission table (the
/// In-Depth Guide Table 1.1, recorded in docs/CIV2-COMPARISON.md):
///
/// - Establish embassy: Killed, for a Diplomat and a Spy alike.
/// - Investigate city / Steal technology / Incite a revolt: the Diplomat is
///   killed; the Spy may survive, and Civ II moves a surviving Spy to the
///   nearest friendly city rather than leaving it where it stands.
/// - Bribe a unit: Mission Success for both (covered in DiplomatActionsTests).
///
/// The survival chance itself is "may survive" with no figure in any source the
/// repository records, so it stays certain and is not claimed to be measured.
/// </summary>
public class SpyMissionTests
{
    private const int Alphabet = 0;
    private const int Writing = 1;
    private const int Pottery = 2;

    // A flat 12x12 world. The Spy works an enemy city at tile index (6,6);
    // the civilisation's own cities sit at (8,2) -- nearer -- and (2,8) --
    // farther. Stored X is doubled (x = 2 * column + row % 2), as everywhere
    // else in the tests.
    private static (MockGame Game, Map Map, Civilization Mine, Civilization Rival) World()
    {
        var map = new Map(true, 0) { Tile = new Tile[12, 12], XDim = 12, YDim = 12 };
        var terrain = new Terrain { Type = TerrainType.Grassland, MoveCost = 1, Specials = [] };
        for (var x = 0; x < map.XDim; x++)
        for (var y = 0; y < map.YDim; y++)
        {
            map.Tile[x, y] = new Tile(x * 2 + y % 2, y, terrain, 1, map, x, new bool[9]);
        }

        var mine = new Civilization { Id = 0, TribeName = "Americans", PlayerType = PlayerType.Local };
        var rival = new Civilization { Id = 1, TribeName = "Zulus", PlayerType = PlayerType.Ai };

        var game = new MockGame
        {
            AllCivilizations = [mine, rival],
            Maps = [map],
            Rules = new Rules(),
            Players = [new MockPlayer(mine), new MockPlayer(rival)],
        };

        return (game, map, mine, rival);
    }

    private static Unit SpyOf(Civilization owner, Tile tile) => Place(owner, tile, spy: true);
    private static Unit DiplomatOf(Civilization owner, Tile tile) => Place(owner, tile, spy: false);

    private static Unit Place(Civilization owner, Tile tile, bool spy)
    {
        var unit = new Unit
        {
            Owner = owner,
            TypeDefinition = new UnitDefinition
            {
                Name = spy ? "Spy" : "Diplomat",
                Domain = UnitGas.Ground,
                Move = 2,
                Attack = 0,
                Defense = 1,
                AIrole = AiRoleType.Diplomacy,
                Type = spy ? (int)UnitType.Spy : (int)UnitType.Diplomat,
                Flags = Enumerable.Repeat(false, 20).ToArray(),
            },
        };
        unit.X = tile.X;
        unit.Y = tile.Y;
        unit.CurrentLocation = tile;
        owner.Units.Add(unit);
        return unit;
    }

    private static City CityAt(Civilization owner, Tile tile, string name)
    {
        var city = new City { Name = name, Owner = owner, Location = tile, Size = 4 };
        tile.CityHere = city;
        owner.Cities.Add(city);
        return city;
    }

    [Fact]
    public void ASpyEstablishingAnEmbassy_IsKilled()
    {
        var (game, map, mine, rival) = World();
        var enemyCity = CityAt(rival, map.Tile[6, 6], "Ulundi");
        var spy = SpyOf(mine, map.Tile[6, 6]);

        Assert.True(DiplomatActions.EstablishEmbassy(game, spy, enemyCity));

        // The table gives "Killed" for an embassy, for both agents: opening
        // relations is not one of the jobs a Spy walks out of.
        Assert.True(spy.Dead);
        Assert.DoesNotContain(spy, enemyCity.Location.UnitsHere);
        Assert.True(RhyCiv.Engine.Diplomacy.DiplomacyFunctions.HasEmbassyWith(mine, rival));
    }

    [Fact]
    public void ASpyInvestigatingACity_SurvivesAndIsMovedToTheNearestFriendlyCity()
    {
        var (game, map, mine, rival) = World();
        var enemyCity = CityAt(rival, map.Tile[6, 6], "Ulundi");
        var near = CityAt(mine, map.Tile[8, 2], "Near");
        var far = CityAt(mine, map.Tile[2, 8], "Far");
        var spy = SpyOf(mine, map.Tile[6, 6]);

        Assert.True(DiplomatActions.InvestigateCity(game, spy, enemyCity));

        // The report is obtained and the Spy lives, but it is not left standing
        // in the enemy city: Civ II moves it to the nearest friendly city.
        Assert.False(spy.Dead);
        Assert.Same(near.Location, spy.CurrentLocation);
        Assert.NotSame(far.Location, spy.CurrentLocation);
        Assert.DoesNotContain(spy, enemyCity.Location.UnitsHere);
        // The job has spent the day on it.
        Assert.True(spy.TurnEnded);
    }

    [Fact]
    public void ASpyStealingATechnology_SurvivesAndIsMovedToTheNearestFriendlyCity()
    {
        var (game, map, mine, rival) = World();
        game.Rules.Advances =
        [
            new Advance { Index = Alphabet, Name = "Alphabet", Prereq1 = -1, Prereq2 = -1 },
            new Advance { Index = Writing, Name = "Writing", Prereq1 = -1, Prereq2 = -1 },
            new Advance { Index = Pottery, Name = "Pottery", Prereq1 = -1, Prereq2 = -1 },
        ];
        // Granting an advance rebuilds the production lists; an empty list is
        // enough for a theft that only needs the advance to land.
        game.Rules.ProductionOrders = [];
        ProductionPossibilities.InitializeProductionLists(game.AllCivilizations, []);
        mine.Advances = [false, false, true];
        mine.AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch];
        rival.Advances = [false, true, true];
        rival.AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch];

        var enemyCity = CityAt(rival, map.Tile[6, 6], "Ulundi");
        var near = CityAt(mine, map.Tile[8, 2], "Near");
        var spy = SpyOf(mine, map.Tile[6, 6]);

        Assert.True(DiplomatActions.StealTechnology(game, spy, enemyCity, Writing));

        Assert.True(enemyCity.TechnologyStolen);
        Assert.False(spy.Dead);
        Assert.Same(near.Location, spy.CurrentLocation);
        Assert.True(spy.TurnEnded);
    }

    [Fact]
    public void ASpyIncitingARevolt_IsPlacedInTheCityItBought()
    {
        var (game, map, mine, rival) = World();
        mine.Money = 100_000;
        var enemyCity = CityAt(rival, map.Tile[6, 6], "Ulundi");
        CityAt(mine, map.Tile[8, 2], "Near");
        var spy = SpyOf(mine, map.Tile[6, 6]);

        Assert.True(DiplomatActions.InciteRevolt(game, spy, enemyCity));

        // The bought city is now the Spy's, at distance zero: the nearest
        // friendly city is the one it already stands in, so there is no move.
        Assert.False(spy.Dead);
        Assert.Same(mine, enemyCity.Owner);
        Assert.Same(enemyCity.Location, spy.CurrentLocation);
    }

    [Fact]
    public void ASpyWithNoFriendlyCity_StaysWhereItStands()
    {
        var (game, map, mine, rival) = World();
        var enemyCity = CityAt(rival, map.Tile[6, 6], "Ulundi");
        var spy = SpyOf(mine, map.Tile[6, 6]);

        Assert.True(DiplomatActions.InvestigateCity(game, spy, enemyCity));

        // Nowhere to be moved to: the Spy survives where it stands.
        Assert.False(spy.Dead);
        Assert.Same(enemyCity.Location, spy.CurrentLocation);
    }

    [Fact]
    public void ADiplomatInvestigatingACity_Dies()
    {
        var (game, map, mine, rival) = World();
        var enemyCity = CityAt(rival, map.Tile[6, 6], "Ulundi");
        CityAt(mine, map.Tile[8, 2], "Near");
        var diplomat = DiplomatOf(mine, map.Tile[6, 6]);

        Assert.True(DiplomatActions.InvestigateCity(game, diplomat, enemyCity));

        // The Diplomat is spent on the report, as the table says, and is not
        // moved anywhere: it is dead where it stood.
        Assert.True(diplomat.Dead);
    }
}