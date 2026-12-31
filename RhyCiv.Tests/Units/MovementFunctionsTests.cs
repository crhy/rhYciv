using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.UnitActions;
using Model.Core;
using Model.Core.Advances;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;

namespace RhyCiv.Tests.Units;
using Mocks;

public class MovementFunctionsTests
{
    private readonly MockGame _game;
    private readonly Map _map;
    private readonly Civilization _civ;
    private readonly Civilization _enemyCiv;

    public MovementFunctionsTests()
    {
        _game = CreateMockGame();
        _map = CreateTestMap();
        _civ = CreateTestCivilization(0, "TestCiv");
        _enemyCiv = CreateTestCivilization(1, "EnemyCiv");
        _game.AllCivilizations.Add(_civ);
        _game.AllCivilizations.Add(_enemyCiv);
        _game.Players = [new MockPlayer(_civ), new MockPlayer((_enemyCiv))];
        _game.Maps.Add(_map);
    }

    #region ActiveUnitCannotMove Tests

    [Fact]
    public void ActiveUnitCannotMove_NullUnit_ReturnsTrue()
    {
        // Arrange
        Unit? unit = null;

        // Act
        var result = MovementFunctions.ActiveUnitCannotMove(unit);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void ActiveUnitCannotMove_DeadUnit_ReturnsTrue()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.Dead = true;

        // Act
        var result = MovementFunctions.ActiveUnitCannotMove(unit);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void ActiveUnitCannotMove_NoMovePoints_ReturnsTrue()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(0, 0);
        unit.MovePointsLost = unit.MovePoints;
        unit.Dead = false;

        // Act
        var result = MovementFunctions.ActiveUnitCannotMove(unit);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void ActiveUnitCannotMove_HasMovePoints_ReturnsFalse()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.Dead = false;
        unit.CurrentLocation = _map.TileC2(0, 0);

        // Act
        var result = MovementFunctions.ActiveUnitCannotMove(unit);

        // Assert
        Assert.False(result);
    }

    #endregion

    #region MoveCost Tests

    [Fact]
    public void MoveCost_BasicMovement_ReturnsCorrectCost()
    {
        // Arrange
        var tileFrom = _map.TileC2(0, 0);
        var tileTo = _map.TileC2(1, 0);
        var cosmicRules = new CosmicRules();
        var baseMoveCost = 10;

        // Act
        var result = MovementFunctions.MoveCost(tileTo, tileFrom, baseMoveCost, cosmicRules);

        // Assert
        Assert.True(result > 0);
    }

    [Fact]
    public void MoveCost_WithRoad_ReducesCost()
    {
        // Arrange
        var tileFrom = _map.TileC2(0, 0);
        var tileTo = _map.TileC2(1, 0);
        var cosmicRules = new CosmicRules();
        var baseMoveCost = 10;

        var road = SetupRoadProperties();

        // Add road to both tiles
        tileTo.AddImprovement(road, new AllowedTerrain(), 1, [], []);
        tileFrom.AddImprovement(road, new AllowedTerrain(), 1, [], []);

        // Act
        var result = MovementFunctions.MoveCost(tileTo, tileFrom, baseMoveCost, cosmicRules);

        // Assert
        // With road, cost should be reduced
        Assert.True(result <= baseMoveCost);
    }

    private static TerrainImprovement SetupRoadProperties()
    {
        var road = new TerrainImprovement()
        {
            Id = ImprovementTypes.Road,
            Levels = new List<ImprovementLevel>
            {
                new()
                {
                    RequiredTech = AdvancesConstants.Nil,
                    Effects =
                    [
                        new TerrainImprovementAction
                        {
                            Target = ImprovementConstants.Movement,
                            Action = ImprovementActions.Set,
                            Value = 3,
                        }
                    ]
                },
                new()
                {
                    RequiredTech = (int)AdvanceType.Railroad,
                    Effects =
                    [
                        new TerrainImprovementAction
                        {
                            Target = ImprovementConstants.Movement,
                            Action = ImprovementActions.Set,
                            Value = 0,
                        }
                    ],
                    BuildCostMultiplier = 50
                }
            },
            AllCitys = true,
            Shortcut = "R",
            Layer = 5,
            HasMultiTile = true
        };
        return road;
    }

    #endregion

    #region IsFriendlyTile Tests

    [Fact]
    public void IsFriendlyTile_EmptyTile_ReturnsFalse()
    {
        // Arrange
        var tile = _map.TileC2(0, 0);

        // Act
        var result = MovementFunctions.IsFriendlyTile(tile, _civ);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void IsFriendlyTile_FriendlyCity_ReturnsTrue()
    {
        // Arrange
        var tile = _map.TileC2(0, 0);
        var city = new City
        {
            Owner = _civ,
            Location = tile
        };
        tile.CityHere = city;

        // Act
        var result = MovementFunctions.IsFriendlyTile(tile, _civ);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void IsFriendlyTile_EnemyCity_ReturnsFalse()
    {
        // Arrange
        var tile = _map.TileC2(0, 0);
        var city = new City
        {
            Owner = _enemyCiv,
            Location = tile
        };
        tile.CityHere = city;

        // Act
        var result = MovementFunctions.IsFriendlyTile(tile, _civ);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void IsFriendlyTile_FriendlyUnit_ReturnsTrue()
    {
        // Arrange
        var tile = _map.TileC2(0, 0);
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = tile;
        tile.UnitsHere.Add(unit);

        // Act
        var result = MovementFunctions.IsFriendlyTile(tile, _civ);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void IsFriendlyTile_EnemyUnit_ReturnsFalse()
    {
        // Arrange
        var tile = _map.TileC2(0, 0);
        var unit = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        unit.CurrentLocation = tile;
        tile.UnitsHere.Add(unit);

        // Act
        var result = MovementFunctions.IsFriendlyTile(tile, _civ);

        // Assert
        Assert.False(result);
    }

    #endregion

    #region IsNextToEnemy Tests

    [Fact]
    public void IsNextToEnemy_NoEnemies_ReturnsFalse()
    {
        // Arrange
        var tile = _map.TileC2(5, 5);

        // Act
        var result = MovementFunctions.IsNextToEnemy(tile, _civ, UnitGas.Ground);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void IsNextToEnemy_EnemyOnAdjacentTile_ReturnsTrue()
    {
        // Arrange
        var tile = _map.TileC2(5, 5);
        var adjacentTile = tile.Neighbours().First();
        var enemyUnit = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        enemyUnit.CurrentLocation = adjacentTile;
        adjacentTile.UnitsHere.Add(enemyUnit);

        // Act
        var result = MovementFunctions.IsNextToEnemy(tile, _civ, UnitGas.Ground);

        // Assert
        Assert.True(result);
    }

    #endregion

    #region Zone of control culprit Tests

    [Fact]
    public void EnemiesNextTo_ReturnsTheEnemyWhoseZoneCoversTheTile()
    {
        // Arrange
        var tile = _map.TileC2(5, 5);
        var neighbours = tile.Neighbours().ToList();

        var enemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        enemy.CurrentLocation = neighbours[0];

        var friendly = CreateTestUnit(UnitGas.Ground, _civ);
        friendly.CurrentLocation = neighbours[1];

        var carried = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        carried.CurrentLocation = neighbours[2];
        carried.InShip = CreateTestUnit(UnitGas.Sea, _enemyCiv);

        var otherDomain = CreateTestUnit(UnitGas.Air, _enemyCiv);
        otherDomain.CurrentLocation = neighbours[3];

        // Act
        var result = MovementFunctions.EnemiesNextTo(tile, _civ, UnitGas.Ground).ToList();

        // Assert
        Assert.Single(result);
        Assert.Same(enemy, result[0]);
    }

    [Fact]
    public void Moveto_ZocBlock_NamesTheEnemyThatBlocksIt()
    {
        // Arrange: one enemy whose zone covers both the tile the unit stands on
        // and the tile it is trying to reach.
        var tileFrom = _map.TileC2(2, 2);
        var tileTo = _map.TileC2(2, 0);
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = tileFrom;
        unit.X = tileFrom.X;
        unit.Y = tileFrom.Y;
        var enemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        enemy.CurrentLocation = CommonNeighbours(tileFrom, tileTo).First();
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorth(_game);

        // Assert
        Assert.Equal(tileFrom, unit.CurrentLocation);
        Assert.Equal(BlockedReason.Zoc, player.LastBlockedReason);
        Assert.Same(enemy, player.LastBlockedBy);
    }

    [Fact]
    public void Moveto_ZocBlock_ReportsTheDestinationSideEnemyWhenBothSidesHaveOne()
    {
        // Arrange: an enemy covering only the tile the unit leaves, and another
        // covering the destination. The destination-side enemy is the culprit.
        var tileFrom = _map.TileC2(2, 2);
        var tileTo = _map.TileC2(2, 0);
        var common = CommonNeighbours(tileFrom, tileTo).ToList();
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = tileFrom;
        unit.X = tileFrom.X;
        unit.Y = tileFrom.Y;

        var toSideEnemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        toSideEnemy.CurrentLocation = common[0];

        var fromSideEnemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        fromSideEnemy.CurrentLocation = tileFrom.Neighbours()
            .First(t => t != tileFrom && t != tileTo && !tileTo.Neighbours().Contains(t));

        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorth(_game);

        // Assert
        Assert.Equal(BlockedReason.Zoc, player.LastBlockedReason);
        Assert.Same(toSideEnemy, player.LastBlockedBy);
    }

    [Fact]
    public void Moveto_ZocBlock_LeavesCausedByNullForOtherRefusals()
    {
        // Arrange: the EdgeOfMap refusal reports no enemy culprit.
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 0);
        unit.X = 2;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorth(_game);

        // Assert
        Assert.Equal(BlockedReason.EdgeOfMap, player.LastBlockedReason);
        Assert.Null(player.LastBlockedBy);
    }

    [Fact]
    public void Moveto_ZocBlock_EscapingIsRefusedByTheNearbyEnemyCoveringTheDestination()
    {
        // Arrange — the issue's own shape (#157): the unit stands beside one
        // enemy, and the square it escapes to is covered by a second enemy
        // standing nearby. The move away is refused, and the enemy that refuses
        // it is the nearby one, not the one beside the unit.
        var tileFrom = _map.TileC2(6, 2);
        var tileTo = _map.TileC2(4, 2);
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = tileFrom;
        unit.X = tileFrom.X;
        unit.Y = tileFrom.Y;

        var besideEnemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        besideEnemy.CurrentLocation = _map.TileC2(8, 2);

        var nearbyEnemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        nearbyEnemy.CurrentLocation = _map.TileC2(5, 1);

        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // The unit is in the beside enemy's zone; the destination is in the
        // nearby enemy's zone and not the beside one's.
        Assert.True(MovementFunctions.IsNextToEnemy(tileFrom, _civ, UnitGas.Ground));
        Assert.True(MovementFunctions.IsNextToEnemy(tileTo, _civ, UnitGas.Ground));
        Assert.DoesNotContain(besideEnemy, MovementFunctions.EnemiesNextTo(tileTo, _civ, UnitGas.Ground).ToList());

        // Act
        MovementFunctions.Moveto(_game, unit, tileTo.X, tileTo.Y);

        // Assert
        Assert.Equal(tileFrom, unit.CurrentLocation);
        Assert.Equal(BlockedReason.Zoc, player.LastBlockedReason);
        Assert.Same(nearbyEnemy, player.LastBlockedBy);
    }

    [Fact]
    public void Moveto_ZocUnit_WalksAwayToASquareNoZoneCovers()
    {
        // Arrange — the same unit and the enemy beside it, with no second enemy
        // covering the escape square: the move away simply happens.
        var tileFrom = _map.TileC2(6, 2);
        var tileTo = _map.TileC2(4, 2);
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = tileFrom;
        unit.X = tileFrom.X;
        unit.Y = tileFrom.Y;

        var besideEnemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        besideEnemy.CurrentLocation = _map.TileC2(8, 2);

        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.Moveto(_game, unit, tileTo.X, tileTo.Y);

        // Assert
        Assert.Equal(tileTo, unit.CurrentLocation);
        Assert.False(player.MoveBlockedCalled);
    }

    private IEnumerable<Tile> CommonNeighbours(Tile tileFrom, Tile tileTo)
    {
        var to = tileTo.Neighbours().ToList();
        return tileFrom.Neighbours().Where(t => t != tileFrom && t != tileTo && to.Contains(t));
    }

    #endregion

    #region GetPossibleMoves Tests

    [Fact]
    public void GetPossibleMoves_LandUnit_ReturnsValidMoves()
    {
        // Arrange
        var (tile, _) = GetOfTypeNextToLand();
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = tile;
        var count = tile.Neighbours().Count(t => t.Terrain.Type != TerrainType.Ocean);

        // Act
        var possibleMoves = MovementFunctions.GetPossibleMoves(tile, unit).ToList();

        // Assert
        Assert.Equal(possibleMoves.Count, count);
    }


    [Fact]
    public void GetPossibleMoves_SeaUnit_OnlyReturnsOceanTiles()
    {
        // Arrange
        var (tile, _) = GetOfTypeNextToLand(TerrainType.Ocean);
        var unit = CreateTestUnit(UnitGas.Sea, _civ);
        unit.CurrentLocation = tile;
        unit.MovePointsLost = 0;

        // Act
        var possibleMoves = MovementFunctions.GetPossibleMoves(tile, unit).ToList();

        // Assert
        // All possible moves should be ocean tiles
        Assert.All(possibleMoves, t => Assert.Equal(TerrainType.Ocean, t.Terrain.Type));
    }

    [Fact]
    public void GetPossibleMoves_SeaUnit_ReturnsAllTiles_When_CarryingUnits()
    {
        // Arrange
        var (tile, _) = GetOfTypeNextToLand(TerrainType.Ocean);
        var unit = CreateTestUnit(UnitGas.Sea, _civ, 2);
        var carried = CreateTestUnit(UnitGas.Ground, _civ);
        carried.CurrentLocation = tile;
        unit.CurrentLocation = tile;
        unit.CarriedUnits.Add(carried);
        carried.InShip = unit;
        unit.MovePointsLost = 0;
        var count = tile.Neighbours().Count();

        // Act
        var possibleMoves = MovementFunctions.GetPossibleMoves(tile, unit).ToList();

        // Assert
        // All possible moves should be ocean tiles
        Assert.Equal(possibleMoves.Count, count);
    }

    #endregion

    #region City Exit Zone Of Control Tests (#159)

    /// <summary>
    /// Puts a city of <paramref name="owner"/> on a tile, the way the other
    /// fixtures do: built in code, no save file.
    /// </summary>
    private City PlaceCity(Tile tile, Civilization owner)
    {
        var city = new City
        {
            Owner = owner,
            Location = tile,
            X = tile.X,
            Y = tile.Y,
            Size = 2
        };
        owner.Cities.Add(city);
        tile.CityHere = city;
        return city;
    }

    /// <summary>
    /// The city stands on (6,2), the enemy land unit on (8,2), and (7,1) is empty
    /// ground touching both — the square the zone rule used to refuse. All three
    /// are Civ2-style coordinates, as every lookup below is.
    /// </summary>
    private (Tile cityTile, Tile enemyTile, Tile exitTile) CityExitSetup()
    {
        var cityTile = _map.TileC2(6, 2);
        var enemyTile = _map.TileC2(8, 2);
        var exitTile = _map.TileC2(7, 1);

        var enemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        enemy.CurrentLocation = enemyTile;

        return (cityTile, enemyTile, exitTile);
    }

    [Fact]
    public void GetPossibleMoves_UnitInItsOwnCity_LeavesToAnyEmptyTileDespiteEnemyZoc()
    {
        // Arrange
        var (cityTile, _, exitTile) = CityExitSetup();
        PlaceCity(cityTile, _civ);
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = cityTile;
        unit.X = cityTile.X;
        unit.Y = cityTile.Y;
        var player = (MockPlayer)_game.Players[0];

        // Both the city and the square outside it are covered by the enemy's zone.
        Assert.True(MovementFunctions.IsNextToEnemy(cityTile, _civ, UnitGas.Ground));
        Assert.True(MovementFunctions.IsNextToEnemy(exitTile, _civ, UnitGas.Ground));

        // Act
        var possibleMoves = MovementFunctions.GetPossibleMoves(cityTile, unit).ToList();

        // Assert
        Assert.Contains(exitTile, possibleMoves);

        MovementFunctions.Moveto(_game, unit, exitTile.X, exitTile.Y);

        Assert.Equal(exitTile, unit.CurrentLocation);
        Assert.False(player.MoveBlockedCalled);
    }

    [Fact]
    public void Moveto_UnitOnGroundWithNoCity_IsStillBlockedByEnemyZoc()
    {
        // Arrange — the same three squares, only nothing has founded a city.
        var (cityTile, _, exitTile) = CityExitSetup();
        Assert.False(cityTile.IsCityPresent);
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = cityTile;
        unit.X = cityTile.X;
        unit.Y = cityTile.Y;
        var player = (MockPlayer)_game.Players[0];

        // Act
        MovementFunctions.Moveto(_game, unit, exitTile.X, exitTile.Y);

        // Assert
        Assert.True(player.MoveBlockedCalled);
        Assert.Equal(BlockedReason.Zoc, player.LastBlockedReason);
        Assert.Equal(cityTile, unit.CurrentLocation);
    }

    [Fact]
    public void IsNextToEnemy_EnemyOfAnotherDomain_LeavesALandExitOpen()
    {
        // Arrange — the exemption is the city alone; a warship moored next door
        // has never held a legionnaire in place.
        var cityTile = _map.TileC2(6, 2);
        var enemyTile = _map.TileC2(8, 2);
        var exitTile = _map.TileC2(7, 1);
        var seaEnemy = CreateTestUnit(UnitGas.Sea, _enemyCiv);
        seaEnemy.CurrentLocation = enemyTile;
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = cityTile;
        unit.X = cityTile.X;
        unit.Y = cityTile.Y;
        var player = (MockPlayer)_game.Players[0];
        Assert.False(cityTile.IsCityPresent);

        // Assert the domain rule itself
        Assert.False(MovementFunctions.IsNextToEnemy(cityTile, _civ, UnitGas.Ground));
        Assert.True(MovementFunctions.IsNextToEnemy(cityTile, _civ, UnitGas.Sea));

        // Act
        var possibleMoves = MovementFunctions.GetPossibleMoves(cityTile, unit).ToList();

        // Assert
        Assert.Contains(exitTile, possibleMoves);

        MovementFunctions.Moveto(_game, unit, exitTile.X, exitTile.Y);

        Assert.Equal(exitTile, unit.CurrentLocation);
        Assert.False(player.MoveBlockedCalled);
    }

    [Fact]
    public void Path_FromACityTile_WalksOutThroughAnEnemyAdjacentSquare()
    {
        // Arrange — the city at (7,3), the enemy at (8,2), and (9,3) the only
        // square from which a two-square route to (11,3) is possible. The city
        // and that square both sit inside the enemy's zone, so the route used
        // to be found the long way round.
        var cityTile = _map.TileC2(7, 3);
        var enemyTile = _map.TileC2(8, 2);
        var intermediate = _map.TileC2(9, 3);
        var destination = _map.TileC2(11, 3);
        PlaceCity(cityTile, _civ);
        var enemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        enemy.CurrentLocation = enemyTile;
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = cityTile;

        Assert.True(MovementFunctions.IsNextToEnemy(cityTile, _civ, UnitGas.Ground));
        Assert.True(MovementFunctions.IsNextToEnemy(intermediate, _civ, UnitGas.Ground));

        // Act
        var path = RhyCiv.Engine.Units.Path.CalculatePathBetween(_game, cityTile, destination, UnitGas.Ground,
            unit.MaxMovePoints, _civ, false, false, false);

        // Assert
        Assert.NotNull(path);
        Assert.Equal(2, path!.Tiles.Length);
        Assert.Equal(intermediate, path!.Tiles[0]);
        Assert.Equal(destination, path!.Tiles[1]);
    }

    [Fact]
    public void GetPossibleMoves_UnitBesideAnEnemy_IncludesItsOwnCityInsideTheZone()
    {
        // Arrange — the unit stands at (6,2) with an enemy at (8,2), and its own
        // empty city is at (7,1), inside the enemy's zone. Moveto and the path's
        // first step both let a unit walk into its own city however close the
        // enemy is; the move list the AI and the Lua see must offer the same
        // escape (#157).
        var unitTile = _map.TileC2(6, 2);
        var enemyTile = _map.TileC2(8, 2);
        var cityTile = _map.TileC2(7, 1);
        PlaceCity(cityTile, _civ);
        var enemy = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        enemy.CurrentLocation = enemyTile;
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = unitTile;
        unit.X = unitTile.X;
        unit.Y = unitTile.Y;
        var player = (MockPlayer)_game.Players[0];

        Assert.True(MovementFunctions.IsNextToEnemy(unitTile, _civ, UnitGas.Ground));
        Assert.True(MovementFunctions.IsNextToEnemy(cityTile, _civ, UnitGas.Ground));

        // Act
        var possibleMoves = MovementFunctions.GetPossibleMoves(unitTile, unit).ToList();

        // Assert
        Assert.Contains(cityTile, possibleMoves);

        MovementFunctions.Moveto(_game, unit, cityTile.X, cityTile.Y);

        Assert.Equal(cityTile, unit.CurrentLocation);
        Assert.False(player.MoveBlockedCalled);
    }

    #endregion

    #region GetIslandsFor Tests

    [Fact]
    public void GetIslandsFor_LandUnit_ReturnsLandIslands()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        var tile = _map.TileC2(5, 5);
        tile.Island = 1;
        unit.CurrentLocation = tile;

        // Act
        var islands = MovementFunctions.GetIslandsFor(unit).ToList();

        // Assert
        Assert.NotEmpty(islands);
        Assert.Contains(1, islands);
    }

    [Fact]
    public void GetIslandsFor_SeaUnit_ReturnsSeaIslands()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Sea, _civ);
        var tile = _map.TileC2(5, 5);
        tile.Terrain = new Terrain { Type = TerrainType.Ocean };
        tile.Island = 0;
        unit.CurrentLocation = tile;

        // Act
        var islands = MovementFunctions.GetIslandsFor(unit).ToList();

        // Assert
        Assert.NotEmpty(islands);
        Assert.Contains(0, islands);
    }

    #endregion

    #region AttackAtTile Tests

    [Fact]
    public void AttackAtTile_EnemyUnit_ReturnsTrue()
    {
        // Arrange
        var attackingUnit = CreateTestUnit(UnitGas.Ground, _civ);
        var defendingUnit = CreateTestUnit(UnitGas.Ground, _enemyCiv);
        var (tile, from) = GetOfTypeNextToLand();

        attackingUnit.CurrentLocation = from;
        defendingUnit.CurrentLocation = tile;
        tile.UnitsHere.Add(defendingUnit);

        // Act
        var result = MovementFunctions.AttackAtTile(attackingUnit, _game, tile);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void AttackAtTile_EmptyTile_ReturnsFalse()
    {
        // Arrange
        var attackingUnit = CreateTestUnit(UnitGas.Ground, _civ);
        var tile = _map.TileC2(5, 5);
        attackingUnit.CurrentLocation = _map.TileC2(4, 5);

        // Act
        var result = MovementFunctions.AttackAtTile(attackingUnit, _game, tile);

        // Assert
        Assert.False(result);
    }

    #endregion

    #region UnitMoved Tests

    [Fact]
    public void ExecuteUnitMove_ValidMove_ReturnsTrue()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        var (tileFrom, tileTo) = GetOfTypeNextToLand();
        unit.CurrentLocation = tileFrom;
        unit.MovePointsLost = 0;
        tileFrom.UnitsHere.Add(unit);

        // Act
        MovementFunctions.ExecuteUnitMove(_game, unit, tileTo, tileFrom);

        // Assert
        Assert.Equal(tileTo, unit.CurrentLocation);
    }

    #region Movement Direction Tests

    [Fact]
    public void TryMoveNorth_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 2);
        unit.X = 2;
        unit.Y = 2;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorth(_game);

        // Assert
        Assert.Equal(2, unit.X);
        Assert.Equal(0, unit.Y);
        Assert.Equal(_map.TileC2(2, 0), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveNorth_EdgeOfMap_CallsMoveBlocked()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 0);
        unit.X = 2;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorth(_game);

        // Assert
        Assert.True(player.MoveBlockedCalled);
        Assert.Equal(BlockedReason.EdgeOfMap, player.LastBlockedReason);
    }

    [Fact]
    public void TryMoveNorthEast_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(0, 2);
        unit.X = 0;
        unit.Y = 2;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorthEast(_game);

        // Assert
        Assert.Equal(1, unit.X);
        Assert.Equal(1, unit.Y);
        Assert.Equal(_map.TileC2(1, 1), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveEast_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 0);
        unit.X = 2;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveEast(_game);

        // Assert
        Assert.Equal(4, unit.X);
        Assert.Equal(0, unit.Y);
        Assert.Equal(_map.TileC2(4, 0), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveSouthEast_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 0);
        unit.X = 2;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveSouthEast(_game);

        // Assert
        Assert.Equal(3, unit.X);
        Assert.Equal(1, unit.Y);
        Assert.Equal(_map.TileC2(3, 1), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveSouth_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 0);
        unit.X = 2;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveSouth(_game);

        // Assert
        Assert.Equal(2, unit.X);
        Assert.Equal(2, unit.Y);
        Assert.Equal(_map.TileC2(2, 2), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveSouthWest_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(2, 0);
        unit.X = 2;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveSouthWest(_game);

        // Assert
        Assert.Equal(1, unit.X);
        Assert.Equal(1, unit.Y);
        Assert.Equal(_map.TileC2(1, 1), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveWest_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(4, 0);
        unit.X = 4;
        unit.Y = 0;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveWest(_game);

        // Assert
        Assert.Equal(2, unit.X);
        Assert.Equal(0, unit.Y);
        Assert.Equal(_map.TileC2(2, 0), unit.CurrentLocation);
    }

    [Fact]
    public void TryMoveNorthWest_ValidMove_MovesUnit()
    {
        // Arrange
        var unit = CreateTestUnit(UnitGas.Ground, _civ);
        unit.CurrentLocation = _map.TileC2(1, 1);
        unit.X = 1;
        unit.Y = 1;
        var player = (MockPlayer)_game.Players[0];
        player.ActiveUnit = unit;

        // Act
        MovementFunctions.TryMoveNorthWest(_game);

        // Assert
        Assert.Equal(0, unit.X);
        Assert.Equal(0, unit.Y);
        Assert.Equal(_map.TileC2(0, 0), unit.CurrentLocation);
    }

    #endregion

    [Fact]
    public void ExecuteUnitMove_WithCarriedUnits_UpdatesCarriedUnitsLocation()
    {
        // Arrange
        var transport = CreateTestUnit(UnitGas.Sea, _civ);
        transport.TypeDefinition.Hold = 2;
        transport.X = 0;
        transport.Y = 0;
        var passenger = CreateTestUnit(UnitGas.Ground, _civ);
        passenger.X = 0;
        passenger.Y = 0;

        var tileFrom = _map.TileC2(0, 0);
        var tileTo = _map.TileC2(1, 0);
        tileFrom.Terrain.Type = TerrainType.Ocean;
        tileTo.Terrain.Type = TerrainType.Ocean;

        transport.CurrentLocation = tileFrom;
        passenger.CurrentLocation = tileFrom;
        passenger.InShip = transport;
        transport.CarriedUnits.Add(passenger);

        // Act
        MovementFunctions.ExecuteUnitMove(_game, transport, tileTo, tileFrom);

        // Assert
        Assert.Equal(tileTo, transport.CurrentLocation);
        Assert.Equal(tileTo, passenger.CurrentLocation);
        Assert.Equal(tileTo.X, passenger.X);
        Assert.Equal(tileTo.Y, passenger.Y);
    }

    private Tuple<Tile, Tile> GetOfTypeNextToLand(TerrainType type = TerrainType.Plains)
    {
        for (int i = 0; i < _map.Tile.GetLength(0); i++)
        {
            for (int j = 0; j < _map.Tile.GetLength(1); j++)
            {
                if (_map.Tile[i, j].Terrain.Type == type)
                {
                    var to = _map.Tile[i, j].Neighbours().FirstOrDefault(t => t.Terrain.Type != TerrainType.Ocean);
                    if (to != null)
                    {
                        return new Tuple<Tile, Tile>(_map.Tile[i, j], to);
                    }
                }
            }
        }

        throw new Exception("No valid tiles found");
    }


    #endregion

    #region Helper Methods

    private MockGame CreateMockGame()
    {
        return new MockGame
        {
            AllCivilizations = new List<Civilization>(),
            Maps = new List<Map>(),
            Rules = new Rules()
        };
    }

    private Map CreateTestMap()
    {
        var map = new Map(true, 0)
        {
            Tile = new Tile[10, 10],
            XDim = 10,
            YDim = 10
        };

        var plains = new Terrain { Type = TerrainType.Plains, Specials = [] };
        var ocean = new Terrain { Type = TerrainType.Ocean, Specials = [] };
        var seed = 1;

        // Initialize all tiles with correct staggered Civ2 coordinates
        for (int x = 0; x < map.XDim; x++)
        {
            for (int y = 0; y < map.YDim; y++)
            {
                int xC2 = x * 2 + (y % 2);
                // Make the first row (y=0) and second column (x=1) Ocean for some variety, but most Plains
                var terrain = (x == 5 && y == 5) ? ocean : plains; 
                // Wait, existing tests need ocean next to land.
                // Let's make y=0 Ocean.
                if (y == 5) terrain = ocean;

                map.Tile[x, y] = new Tile(xC2, y, terrain, seed, map, x, new bool[2])
                {
                    Island = 1
                };
            }
        }

        return map;
    }

    private Civilization CreateTestCivilization(int id, string name)
    {
        return new Civilization
        {
            Id = id,
            TribeName = name,
            Money = 1000
        };
    }

    private Unit CreateTestUnit(UnitGas domain, Civilization owner, int hold = 0)
    {
        return new Unit
        {
            Owner = owner,
            TypeDefinition = new UnitDefinition
            {
                Domain = domain,
                Move = 10,
                Flags = Enumerable.Repeat(false, 13).ToArray(),
                Attack = 5,
                Defense = 3,
                Hold = hold
            },
            Dead = false,
        };
    }

    #endregion
}