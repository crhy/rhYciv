using System.Reflection;
using Model.Core;
using Model.Core.GoodyHuts;
using Model.Core.GoodyHuts.Outcomes;
using Model.Core.Mapping;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.TestFiles;

namespace RhyCiv.Tests.Units;

/// <summary>
/// The horde a goody hut unleashes is always a pair, and three on Restless
/// Tribes or Raging Hordes. Never the lone warrior it regressed to.
/// <para>
/// Hut barbarians dropped from 2 to 1 on Villages Only and Roving Bands
/// because <c>BarbarianActivity + 1</c> capped at 1 for activity 0 (#161).
/// Civ II hut hordes are at least a pair and scale to 3 with activity -- the
/// same pair-to-three scaling on the Barbarity answer as the uprising
/// raiders use (BarbarianUprisings' PartySize of 2/3/4).
/// </para>
/// <para>
/// The first test drives the real game's Barbarity answer through the exact
/// helper <c>ApplyBarbarianOutcome</c> takes its spawn squares by; the second
/// walks a unit into real huts on a loaded game and counts the barbarians the
/// outcome actually puts on the map, so the lower bound cannot silently
/// regress again in the helper or in the spawn path that reads it.
/// </para>
/// </summary>
public class GoodyHutBarbarianTests
{
    [Theory]
    [InlineData(BarbarianActivityType.VillagesOnly, 2)]
    [InlineData(BarbarianActivityType.RovingBands, 2)]
    [InlineData(BarbarianActivityType.RestlessTribes, 3)]
    [InlineData(BarbarianActivityType.RagingHordes, 3)]
    public void AHutHorde_IsAPairAndThreeOnRestlessOrRaging(BarbarianActivityType activity, int expected)
    {
        // The real game with the Barbarity question answered a particular way;
        // the factory throws if the loaded game does not report the activity
        // it was asked for, so the test cannot silently drift off the setting.
        var (game, _, _) = CleanRoomGameFactory.CreateGame(activity);

        // Not a copy of the rule: the number the hut outcome itself sizes its
        // horde by. Remove the Math.Max(2, ...) floor and the first two cases
        // drop to 1 and this fails.
        var horde = MovementFunctions.BarbarianHordeSize(game);

        Assert.Equal(expected, horde);
        Assert.NotEqual(1, horde);
    }

    [Theory]
    [InlineData(BarbarianActivityType.VillagesOnly, 2)]
    [InlineData(BarbarianActivityType.RestlessTribes, 3)]
    public void AHutWalkedInto_SpawnsTheWholeHordeOnTheMap(BarbarianActivityType activity, int expected)
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame(activity);

        // The template game is turn 1 with no cities, where the No Cities Rule
        // withholds a horde from every hut. Age it past turn 50 so its huts are
        // open country and the horde outcome can be drawn at all.
        typeof(Game)
            .GetField("<TurnNumber>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(game, 60);

        var human = game.AllCivilizations.First(c => c.PlayerType == PlayerType.Local);
        var finder = human.Units.First();
        var barbarians = game.AllCivilizations.First(c => c.PlayerType == PlayerType.Barbarians);
        var huts = game.Maps[0].Tile.Cast<Tile>().Where(t => t is { HasGoodyHut: true }).ToList();

        // The horde draw a scenario supplies: one outcome, drawn evenly, so
        // every hut opened here unleashes the horde and each one is a sample.
        var goodyHutField = typeof(Tile)
            .GetField("_goodyHut", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var opened = 0;
        foreach (var hut in huts)
        {
            // Squares the horde can stand on, the way ApplyBarbarianOutcome
            // picks them: no ocean, no impassable ground, no city, nobody else's
            // units standing there.
            var eligible = hut.Neighbours()
                .Where(tile => tile.Type != TerrainType.Ocean && !tile.Terrain.Impassable
                               && tile.CityHere == null)
                .Where(tile => tile.UnitsHere.All(unit => unit.Owner == barbarians))
                .ToList();
            if (eligible.Count < expected)
            {
                continue;
            }

            goodyHutField.SetValue(hut, new GoodyHut([new BarbariansOutcome()]));

            // Stand on the first eligible square and walk into the hut: the real
            // movement path, the real outcome, the real spawn.
            finder.CurrentLocation.UnitsHere.Remove(finder);
            finder.CurrentLocation = eligible[0];
            finder.X = eligible[0].X;
            finder.Y = eligible[0].Y;
            finder.MovePointsLost = 0;

            var before = barbarians.Units.Select(unit => unit.Id).ToHashSet();
            MovementFunctions.ExecuteUnitMove(game, finder, hut, eligible[0]);

            var spawned = barbarians.Units.Where(unit => !before.Contains(unit.Id)).ToList();
            Assert.Equal(expected, spawned.Count);
            Assert.NotEqual(1, spawned.Count);
            opened++;
        }

        Assert.True(opened >= 5, $"the test map should carry enough huts to sample; opened {opened}");
    }
}
