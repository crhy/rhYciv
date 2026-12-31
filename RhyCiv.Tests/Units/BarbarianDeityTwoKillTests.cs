using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;

namespace RhyCiv.Tests.Units;

/// <summary>
/// Issue #75: "One horse went along and killed TWO fortified warriors in cities.
/// Without stopping to heal first."
/// <para>
/// A Deity horseman (attack 2, +25% on Deity) against a fortified warrior in a
/// city (defence 1, +50% fortify, x1 terrain) fights at 2.5 against 1.5 and wins
/// about seven battles in eight. Civ II floors a damaged ground unit's movement at
/// one point, not at the MovementMultiplier, so the raider that just took a beating
/// is meant to swing its next blow weakened. The engine floored ground movement at
/// the multiplier instead, which kept a hurt raider at full strength for its second
/// swing: one Deity horseman two-shot two fortified city defenders in a single turn
/// and walked off (#61, #75).
/// </para>
/// <para>
/// The seed below is advanced past the first twenty-two draws so the first fight is
/// a close win that leaves the horseman badly hurt with two movement points left.
/// That is the case the rule is about: hurt, below the movement multiplier, and the
/// second garrison still standing because the weakened swing does not finish it.
/// </para>
/// </summary>
public class BarbarianDeityTwoKillTests
{
    private const int MovementMultiplier = 3;

    [Fact]
    public void ADamagedRaiderIsWeakenedForItsNextSwing()
    {
        var (game, horseman, warrior1, _) = Stage();
        AdvancePastTheFirstTwentyTwoDraws(game);

        MovementFunctions.AttackAtTile(horseman, game, game.Maps[0].Tile[2, 2]);

        // The garrison falls to the first swing.
        Assert.True(warrior1.Dead, "the first city's fortified warrior dies to the raider");

        // The raider is hurt, and Civ II's damage rule bites: its movement drops
        // below the MovementMultiplier, so the next blow is struck at a fraction of
        // full strength rather than at full strength.
        Assert.True(horseman.HitPointsLost > 0, "the raider took damage in the fight");
        Assert.True(horseman.MovePoints < MovementMultiplier,
            "a damaged raider is below the movement multiplier, so its next swing is weakened");
    }

    [Fact]
    public void OneDeityHorsemanDoesNotTwoShotTwoFortifiedCityWarriors()
    {
        var (game, horseman, warrior1, warrior2) = Stage();
        AdvancePastTheFirstTwentyTwoDraws(game);

        // Turn one, first swing: the raider hits the first city's fortified garrison
        // and kills it, badly hurt.
        MovementFunctions.AttackAtTile(horseman, game, game.Maps[0].Tile[2, 2]);
        Assert.True(warrior1.Dead);

        // Still hunting with the two movement points it has left, it reaches for the
        // next city in the same turn. The swing is struck at a fraction of strength.
        MovementFunctions.AttackAtTile(horseman, game, game.Maps[0].Tile[1, 1]);

        // The weakened second swing does not kill the second garrison: the two-shot
        // is gone. The raider that charged in wounded is the one that falls.
        Assert.False(warrior2.Dead,
            "the second fortified city warrior survives the weakened swing");
    }

    private static (MockGame Game, Unit Horseman, Unit Warrior1, Unit Warrior2) Stage()
    {
        var rules = new Rules
        {
            Governments =
            [
                new Government { Level = 0, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
            ],
        };
        var map = new Map(true, 5) { XDim = 10, YDim = 10 };
        map.Tile = new Tile[10, 10];
        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 10; x++)
            {
                map.Tile[x, y] = new Tile(x * 2 + y % 2, y,
                    new Terrain { Name = "Plains", Type = TerrainType.Plains, Specials = Array.Empty<Special>(), Defense = 2 },
                    0, map, x + y * 10, new bool[2]);
            }
        }

        var barbarians = new Civilization { Id = 0, PlayerType = PlayerType.Barbarians };
        var enemy = new Civilization { Id = 1, PlayerType = PlayerType.Ai };
        var game = new MockGame
        {
            AllCivilizations = [barbarians, enemy],
            Maps = [map],
            Rules = rules,
            Players = [new MockPlayer(barbarians), new MockPlayer(enemy)],
            Difficulty = (int)DifficultyType.Deity,
        };

        // The bundled RULES.txt figures: Horsemen 2/1/10hp/1 firepower/move 2,
        // Warriors 1/1/10hp/1 firepower/move 1, at the default movement multiplier
        // of 3 (Horsemen 6 MP, Warriors 3 MP).
        var horsemen = new UnitDefinition
        {
            Name = "Horsemen", Domain = UnitGas.Ground, Move = 6, AttackPerTurn = 2,
            Attack = 2, Defense = 1, Hitp = 10, Firepwr = 1, Cost = 20,
        };
        var warriors = new UnitDefinition
        {
            Name = "Warriors", Domain = UnitGas.Ground, Move = 3, AttackPerTurn = 1,
            Attack = 1, Defense = 1, Hitp = 10, Firepwr = 1, Cost = 10,
        };

        // Both cities stand on squares adjacent to the raider's square, so one turn
        // is enough to reach both: that is the two-shot the issue reports.
        var city1 = new City { Owner = enemy, Size = 2, X = 4, Y = 2, MapIndex = 2 };
        var city2 = new City { Owner = enemy, Size = 2, X = 2, Y = 1, MapIndex = 3 };
        enemy.Cities.AddRange([city1, city2]);

        var tile1 = map.Tile[2, 2];
        var tile2 = map.Tile[1, 1];
        tile1.CityHere = city1;
        tile2.CityHere = city2;
        city1.Location = tile1;
        city2.Location = tile2;

        var warrior1 = new Unit
        {
            Id = 0, Owner = enemy, TypeDefinition = warriors,
            X = tile1.X, Y = tile1.Y, MapIndex = tile1.Z, CurrentLocation = tile1,
            Order = (int)OrderType.Fortified,
        };
        var warrior2 = new Unit
        {
            Id = 1, Owner = enemy, TypeDefinition = warriors,
            X = tile2.X, Y = tile2.Y, MapIndex = tile2.Z, CurrentLocation = tile2,
            Order = (int)OrderType.Fortified,
        };
        tile1.UnitsHere.Add(warrior1);
        tile2.UnitsHere.Add(warrior2);

        var from = map.Tile[1, 2];
        var horseman = new Unit
        {
            Id = 2, Owner = barbarians, TypeDefinition = horsemen,
            X = from.X, Y = from.Y, MapIndex = from.Z, CurrentLocation = from,
            Order = (int)OrderType.NoOrders,
        };
        from.UnitsHere.Add(horseman);

        return (game, horseman, warrior1, warrior2);
    }

    // The harness seeds the game's generator at 42. Drawing past the first twenty-two
    // values lands the first combat on a seed where the raider wins narrowly and is
    // left badly hurt -- the case the movement floor is about.
    private static void AdvancePastTheFirstTwentyTwoDraws(MockGame game)
    {
        for (var i = 0; i < 22; i++)
        {
            game.Random.Next();
        }
    }
}