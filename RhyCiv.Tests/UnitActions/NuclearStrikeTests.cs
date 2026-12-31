using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using Model.Core;
using Model.Core.Cities;
using Model.Core.Mapping;
using Model.Core.GameRules;
using Model.Core.Player;
using Model.Core.Units;

namespace RhyCiv.Tests.UnitActions;

/// <summary>
/// A nuclear strike (Civilopedia, Civ II's rules): everything standing on the
/// target square dies whichever side it belongs to, a city there loses half its
/// people, the ground around it is left poisoned, the missile is spent, and everyone
/// who can see it happen is told. None of this was tested.
/// </summary>
public class NuclearStrikeTests
{
    [Fact]
    public void AStrikeKillsWhatStandsOnTheSquareAndHalvesTheCity()
    {
        var (game, mine, enemy, tile) = World();
        var city = new City { Name = "Rome", Location = tile, Owner = enemy, Size = 4 };
        tile.CityHere = city;
        enemy.Cities.Add(city);

        var defender = UnitOn(enemy, tile, "Warriors", UnitGas.Ground);
        var missile = UnitOn(mine, tile, "Missile", UnitGas.Air, UnitType.NuclearMsl);

        MovementFunctions.AttackAtTile(missile, game, tile);

        Assert.True(defender.Dead);
        Assert.Equal(2, city.Size);
        Assert.True(missile.Dead);
        Assert.DoesNotContain(missile, mine.Units);
    }

    [Fact]
    public void TheGroundAroundTheBlastIsPoisoned()
    {
        var (game, mine, enemy, tile) = World();
        UnitOn(enemy, tile, "Warriors", UnitGas.Ground);

        var missile = MissileNextTo(mine, tile);
        MovementFunctions.AttackAtTile(missile, game, tile);

        Assert.True(Polluted(tile));
        foreach (var neighbour in tile.Neighbours())
        {
            Assert.True(Polluted(neighbour), $"the square beside the blast was left clean");
        }
    }

    [Fact]
    public void EveryoneWhoCanSeeItIsTold()
    {
        var (game, mine, enemy, tile) = World();
        UnitOn(enemy, tile, "Warriors", UnitGas.Ground);
        tile.SetVisible(mine.Id);
        tile.SetVisible(enemy.Id);

        var missile = MissileNextTo(mine, tile);
        MovementFunctions.AttackAtTile(missile, game, tile);

        Assert.Contains(tile, ((MockPlayer)game.Players[mine.Id]).NuclearStrikes.Select(strike => strike.Target));
        Assert.Contains(tile, ((MockPlayer)game.Players[enemy.Id]).NuclearStrikes.Select(strike => strike.Target));
    }

    /// <summary>
    /// The missile stands beside its target: it is an air unit, and a missile on
    /// the square it is about to destroy would be shot down before it arrived.
    /// </summary>
    private static Unit MissileNextTo(Civilization owner, Tile tile) =>
        UnitOn(owner, tile.Neighbours().First(), "Missile", UnitGas.Air, UnitType.NuclearMsl);

    private static bool Polluted(Tile tile) =>
        tile.Improvements.Any(improvement => improvement.Improvement == ImprovementTypes.Pollution);

    private static (MockGame Game, Civilization Mine, Civilization Enemy, Tile Tile) World()
    {
        var map = new Map(true, 0) { Tile = new Tile[6, 6], XDim = 6, YDim = 6 };
        var terrain = new Terrain { Type = TerrainType.Plains, MoveCost = 1, Specials = [] };
        for (var x = 0; x < map.XDim; x++)
        for (var y = 0; y < map.YDim; y++)
        {
            map.Tile[x, y] = new Tile(x * 2 + y % 2, y, terrain, 1, map, x, new bool[2])
            {
                PlayerKnowledge = [new PlayerTile(), new PlayerTile()],
            };
        }

        var mine = new Civilization { Id = 0, TribeName = "Americans", PlayerType = PlayerType.Local, Alive = true };
        var enemy = new Civilization { Id = 1, TribeName = "Romans", Alive = true };

        var game = new MockGame
        {
            AllCivilizations = [mine, enemy],
            Maps = new List<Map> { map },
            Rules = new Rules
            {
                Governments = [new Government()],
                Terrains = [[terrain]],
            },
            TerrainImprovements = new Dictionary<int, TerrainImprovement>
            {
                [ImprovementTypes.Pollution] = new TerrainImprovement
                {
                    Id = ImprovementTypes.Pollution,
                    AllowedTerrains = [[new AllowedTerrain { TerrainType = (int)TerrainType.Plains }]],
                },
            },
            Players = new IPlayer[] { new MockPlayer(mine), new MockPlayer(enemy) },
        };

        return (game, mine, enemy, map.Tile[3, 3]);
    }

    private static Unit UnitOn(Civilization owner, Tile tile, string name, UnitGas domain,
        UnitType? type = null)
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
                Name = name,
                Domain = domain,
                Move = 2,
                Attack = 2,
                Defense = 2,
                Type = type is { } unitType ? (int)unitType : 0,
                Flags = Enumerable.Repeat(false, 20).ToArray(),
            },
        };
        tile.UnitsHere.Add(unit);
        owner.Units.Add(unit);
        return unit;
    }
}