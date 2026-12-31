using System.Reflection;
using System.Runtime.Serialization;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Tests.Mocks;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;

namespace RhyCiv.Tests.UnitActions;

/// <summary>
/// Civ II air units carry a fuel range counted in turns: a fighter must land
/// every turn and a bomber may spend one turn out, crashing once the range is
/// used up away from a city, airbase or carrier. The count runs at the turn
/// boundary (<c>Game.ResolveAirFuel</c>), so these tests drive that boundary
/// directly and pin where the counter starts, resets and kills.
/// </summary>
public class AirFuelTests
{
    [Fact]
    public void FighterCrashesAtTheEndOfTheFirstTurnAirborne()
    {
        var (civ, player, tile) = World();
        var fighter = AirUnit(civ, fuelRange: 1, tile);

        ResolveAirFuel(civ, player);

        Assert.True(fighter.Dead, "a fighter with one turn of fuel crashes after one turn away");
        Assert.Equal(1, fighter.TurnsAirborne);
        Assert.Contains(fighter, player.LostUnits.Select(lost => lost.Unit));
    }

    [Fact]
    public void BomberSurvivesTheFirstTurnAirborneAndCrashesOnTheSecond()
    {
        var (civ, player, tile) = World();
        var bomber = AirUnit(civ, fuelRange: 2, tile);

        ResolveAirFuel(civ, player);
        Assert.False(bomber.Dead, "a bomber with two turns of fuel survives its first turn out");
        Assert.Equal(1, bomber.TurnsAirborne);

        ResolveAirFuel(civ, player);
        Assert.True(bomber.Dead, "the bomber crashes when its second turn out is used up");
        Assert.Equal(2, bomber.TurnsAirborne);
    }

    [Fact]
    public void FighterRefuelsAtItsOwnCity()
    {
        var (civ, player, tile) = World();
        tile.CityHere = new City { Owner = civ, Location = tile, Size = 1 };
        var fighter = AirUnit(civ, fuelRange: 1, tile);

        ResolveAirFuel(civ, player);
        ResolveAirFuel(civ, player);

        Assert.False(fighter.Dead);
        Assert.Equal(0, fighter.TurnsAirborne);
    }

    [Fact]
    public void FighterRefuelsAtAnAirbase()
    {
        var (civ, player, tile) = World();
        tile.EffectsList.Add(new ActiveEffect(
            new TerrainImprovementAction { Target = ImprovementConstants.Airbase },
            ImprovementTypes.Airbase));
        var fighter = AirUnit(civ, fuelRange: 1, tile);

        ResolveAirFuel(civ, player);
        ResolveAirFuel(civ, player);

        Assert.False(fighter.Dead);
        Assert.Equal(0, fighter.TurnsAirborne);
    }

    [Fact]
    public void FighterRefuelsOnACarrier()
    {
        var (civ, player, tile) = World();
        var carrier = new Unit
        {
            Owner = civ,
            TypeDefinition = new UnitDefinition
            {
                Domain = UnitGas.Sea, Move = 4, Attack = 1, Defense = 1, Hitp = 1, Firepwr = 1,
                Flags = Enumerable.Repeat(false, 13).ToArray()
            }
        };
        carrier.TypeDefinition.Flags[7] = true; // CanCarryAirUnits
        var fighter = AirUnit(civ, fuelRange: 1, tile);
        fighter.InShip = carrier;

        ResolveAirFuel(civ, player);
        ResolveAirFuel(civ, player);

        Assert.False(fighter.Dead);
        Assert.Equal(0, fighter.TurnsAirborne);
    }

    [Fact]
    public void EnemyCityDoesNotRefuelAFighter()
    {
        var (civ, player, tile) = World();
        tile.CityHere = new City { Owner = new Civilization { Id = 1, TribeName = "Theirs" }, Location = tile, Size = 1 };
        var fighter = AirUnit(civ, fuelRange: 1, tile);

        ResolveAirFuel(civ, player);

        Assert.True(fighter.Dead, "a captured city's airfield is not the fighter's own");
    }

    private static (Civilization Civ, MockPlayer Player, Tile Tile) World()
    {
        var map = new Map(true, 5) { XDim = 10, YDim = 10 };
        map.Tile = new Tile[10, 10];
        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 10; x++)
            {
                map.Tile[x, y] = new Tile(x * 2 + y % 2, y,
                    new Terrain { Name = "Plains", Type = TerrainType.Plains, Specials = Array.Empty<Special>(), Defense = 100 },
                    0, map, x + y * 10, new bool[2]);
            }
        }

        var civ = new Civilization { Id = 0, TribeName = "Mine" };
        return (civ, new MockPlayer(civ), map.Tile[3, 5]);
    }

    private static Unit AirUnit(Civilization owner, int fuelRange, Tile tile)
    {
        var unit = new Unit
        {
            Owner = owner,
            TypeDefinition = new UnitDefinition
            {
                Domain = UnitGas.Air, Move = 2, Attack = 1, Defense = 1, Hitp = 1, Firepwr = 1,
                Range = fuelRange,
                Flags = Enumerable.Repeat(false, 13).ToArray()
            },
            X = tile.X,
            Y = tile.Y,
            CurrentLocation = tile
        };
        owner.Units.Add(unit);
        return unit;
    }

    /// <summary>
    /// The turn-boundary check itself, driven directly: it reads nothing from
    /// the game beyond the civilisation it is handed, so an uninitialised
    /// instance is enough (the same trick GameTurnAdvanceTests uses).
    /// </summary>
    private static void ResolveAirFuel(Civilization civ, MockPlayer player)
    {
        var game = (Game)FormatterServices.GetUninitializedObject(typeof(Game));
        typeof(Game)
            .GetMethod("ResolveAirFuel", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(game, [civ, player]);
    }
}