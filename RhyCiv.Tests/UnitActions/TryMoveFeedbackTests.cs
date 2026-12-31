using RhyCiv.Engine.Diplomacy;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using Model.Core;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;

namespace RhyCiv.Tests.UnitActions;

/// <summary>
/// The keyboard move commands used to return without a word when there was no
/// active unit, or one that had died, was not on the map, or had already ended
/// its turn: the key simply did nothing and the player was left with a unit
/// that looked stuck. Each case now goes out through the same MoveBlocked
/// channel as every other refused move, so the interface can say why.
/// </summary>
public class TryMoveFeedbackTests
{
    private static MockGame GameWith(MockPlayer player)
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

        return new MockGame
        {
            Rules = new Rules(),
            Maps = [map],
            Players = [player]
        };
    }

    private static Unit GroundUnit(Civilization owner, Tile? tile = null)
    {
        var unit = new Unit
        {
            Owner = owner,
            TypeDefinition = new UnitDefinition
            {
                Domain = UnitGas.Ground, Move = 2, Attack = 1, Defense = 1, Hitp = 1, Firepwr = 1,
                Flags = Enumerable.Repeat(false, 13).ToArray()
            }
        };
        if (tile != null)
        {
            unit.X = tile.X;
            unit.Y = tile.Y;
            unit.CurrentLocation = tile;
        }
        return unit;
    }

    private static Tile TileOn(MockGame game) =>
        game.Maps[0].Tile[3, 5];

    [Fact]
    public void TryMoveNorth_WithNoActiveUnit_TellsThePlayerNoUnitIsSelected()
    {
        var player = new MockPlayer(new Civilization { Id = 0 });
        var game = GameWith(player);
        player.ActiveUnit = null;

        MovementFunctions.TryMoveNorth(game);

        Assert.True(player.MoveBlockedCalled, "a move key press with nothing selected should say so");
        Assert.Equal(BlockedReason.NoUnitSelected, player.LastBlockedReason);
    }

    [Fact]
    public void TryMoveWest_WithATurnEndedUnit_TellsThePlayerWhy()
    {
        var civ = new Civilization { Id = 0 };
        var player = new MockPlayer(civ);
        var game = GameWith(player);
        var unit = GroundUnit(civ, TileOn(game));
        unit.MovePointsLost = unit.MaxMovePoints;
        player.ActiveUnit = unit;

        MovementFunctions.TryMoveWest(game);

        Assert.True(player.MoveBlockedCalled);
        Assert.Equal(BlockedReason.UnitTurnEnded, player.LastBlockedReason);
        Assert.Same(unit, player.LastBlockedUnit);
    }

    [Fact]
    public void TryMoveSouth_WithADeadUnit_TellsThePlayerWhy()
    {
        var civ = new Civilization { Id = 0 };
        var unit = GroundUnit(civ);
        unit.Dead = true;
        var player = new MockPlayer(civ);
        var game = GameWith(player);
        player.ActiveUnit = unit;

        MovementFunctions.TryMoveSouth(game);

        Assert.True(player.MoveBlockedCalled);
        Assert.Equal(BlockedReason.UnitDead, player.LastBlockedReason);
    }

    [Fact]
    public void TryMoveEast_WithAUnitOffTheMap_TellsThePlayerWhy()
    {
        var civ = new Civilization { Id = 0 };
        var unit = GroundUnit(civ);
        unit.CurrentLocation = null;
        var player = new MockPlayer(civ);
        var game = GameWith(player);
        player.ActiveUnit = unit;

        MovementFunctions.TryMoveEast(game);

        Assert.True(player.MoveBlockedCalled);
        Assert.Equal(BlockedReason.NotOnMap, player.LastBlockedReason);
    }

    [Fact]
    public void MoveC2_GroundUnitIntoTheSeaAtAnEnemyShip_TellsThePlayerWhy()
    {
        var (civ, theirs, player, game) = AtWarWorld();
        var from = game.Maps[0].Tile[3, 5];
        var sea = game.Maps[0].Tile[4, 5];
        sea.Terrain = new Terrain
        {
            Name = "Ocean", Type = TerrainType.Ocean, Specials = Array.Empty<Special>(), Defense = 100
        };

        var attacker = GroundUnit(civ, from);
        var ship = new Unit
        {
            Owner = theirs,
            TypeDefinition = new UnitDefinition
            {
                Domain = UnitGas.Sea, Move = 4, Attack = 2, Defense = 1, Hitp = 1, Firepwr = 1,
                Flags = Enumerable.Repeat(false, 13).ToArray()
            },
            CurrentLocation = sea
        };

        MovementFunctions.MoveC2(game, attacker, sea.X - from.X, sea.Y - from.Y);

        Assert.True(player.MoveBlockedCalled, "a ground unit sent into the sea at a ship should be told why");
        Assert.Equal(BlockedReason.CannotAttackSea, player.LastBlockedReason);
    }

    [Fact]
    public void MoveC2_SubmarineAtALandUnit_TellsThePlayerWhy()
    {
        var (civ, theirs, player, game) = AtWarWorld();
        var from = game.Maps[0].Tile[3, 5];
        var target = game.Maps[0].Tile[4, 5];

        var sub = new Unit
        {
            Owner = civ,
            TypeDefinition = new UnitDefinition
            {
                Domain = UnitGas.Sea, Move = 4, Attack = 2, Defense = 1, Hitp = 1, Firepwr = 1,
                Flags = Enumerable.Repeat(false, 13).ToArray()
            },
            X = from.X,
            Y = from.Y,
            CurrentLocation = from
        };
        sub.TypeDefinition.Flags[3] = true; // SubmarineAdvantagesDisadvantages

        var defender = GroundUnit(theirs, target);

        MovementFunctions.MoveC2(game, sub, target.X - from.X, target.Y - from.Y);

        Assert.True(player.MoveBlockedCalled, "a submarine sent at land should be told why");
        Assert.Equal(BlockedReason.SubmarineCannotAttackLand, player.LastBlockedReason);
        Assert.Equal(target, defender.CurrentLocation);
    }

    /// <summary>
    /// Two civilisations already at war, so the move is a plain attack and not
    /// the war-declaration step that would otherwise come first.
    /// </summary>
    private static (Civilization Mine, Civilization Theirs, MockPlayer Player, MockGame Game) AtWarWorld()
    {
        var mine = new Civilization { Id = 0, TribeName = "Mine" };
        var theirs = new Civilization { Id = 1, TribeName = "Theirs" };
        DiplomacyFunctions.Between(mine, theirs).War = true;

        var player = new MockPlayer(mine);
        var game = GameWith(player);
        game.Players = [player, new MockPlayer(theirs)];
        return (mine, theirs, player, game);
    }
}