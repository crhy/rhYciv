using System.Reflection;
using System.Runtime.Serialization;
using Model.Constants;
using Model.Core;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Player;
using Model.Core.Units;
using RhyCiv.Engine;
using RhyCiv.Tests.Mocks;
using RaylibUI;

namespace RhyCiv.Tests;

/// <summary>
/// The auto-start harness runs its test turns from the frame loop.
/// <para>
/// It used to end every turn inside the game's constructor, before the first
/// frame existed. #132's crashes end while the other civilisations are playing
/// and the map view is being rebuilt around them, which needs frames drawn
/// between the turns; run in the constructor they all happened before anything
/// was drawn, so the reported condition was never reached and the harness could
/// not reproduce it. One turn per step of the loop is what the harness now does,
/// and the step count is what is asserted here.
/// </para>
/// </summary>
public class AutoStartTestTurnTests
{
    [Fact]
    public void TestTurns_EndOneTurnPerScheduledStep()
    {
        var (game, _) = BoardWithThePlayerToMove();
        var before = game.TurnNumber;
        var steps = 0;

        Main.ScheduleTestTurns(game, game.GetPlayerCiv, 3, (delay, step) =>
        {
            steps++;
            step();
        }, TimeSpan.Zero);

        Assert.Equal(before + 3, game.TurnNumber);
        // The first step is scheduled up front, and every step that ends a turn
        // schedules the next one; the last does not.
        Assert.Equal(4, steps);
    }

    [Fact]
    public void TestTurns_StopAtTheAskedForCount()
    {
        var (game, _) = BoardWithThePlayerToMove();
        var scheduled = 0;

        Main.ScheduleTestTurns(game, game.GetPlayerCiv, 2, (delay, step) =>
        {
            scheduled++;
            step();
        }, TimeSpan.Zero);

        // A third call would mean the loop carries on past the count it was given.
        Assert.Equal(3, scheduled);
    }

    [Fact]
    public void TestTurns_WithNoneAskedFor_ScheduleNothing()
    {
        var (game, _) = BoardWithThePlayerToMove();
        var scheduled = 0;

        Main.ScheduleTestTurns(game, game.GetPlayerCiv, 0, (delay, step) =>
        {
            scheduled++;
            step();
        }, TimeSpan.Zero);

        Assert.Equal(0, scheduled);
    }

    /// <summary>
    /// The player, two computer civilisations and the barbarians, each holding a
    /// settler and nothing else -- the same board <see cref="GameTurnAdvanceTests"/>
    /// uses, so a turn here plays the rivals and comes back round to the player.
    /// </summary>
    private static (Game Game, Civilization Player) BoardWithThePlayerToMove()
    {
        var game = (Game)FormatterServices.GetUninitializedObject(typeof(Game));

        Set(game, "_rules", new Rules());
        Set(game, "_options", new Options());
        Set(game, "_scenarioData", new Scenario());
        Set(game, "_maps", new Map[0]);

        var civilizations = new[]
        {
            new Civilization { Id = 0, TribeName = "Barbarians", PlayerType = PlayerType.Barbarians, Alive = true },
            new Civilization { Id = 1, TribeName = "Americans", PlayerType = PlayerType.Local, Alive = true },
            new Civilization { Id = 2, TribeName = "Romans", PlayerType = PlayerType.Ai, Alive = true },
            new Civilization { Id = 3, TribeName = "Greeks", PlayerType = PlayerType.Ai, Alive = true },
        };
        foreach (var civ in civilizations.Where(c => c.PlayerType != PlayerType.Barbarians))
        {
            civ.Units.Add(new Unit
            {
                Owner = civ,
                TypeDefinition = new UnitDefinition
                {
                    AIrole = AiRoleType.Settle,
                    Flags = Enumerable.Repeat(false, 13).ToArray(),
                },
            });
        }

        SetBacking(game, nameof(Game.AllCivilizations), civilizations.ToList());
        SetBacking(game, nameof(Game.Players),
            civilizations.Select(civ => new MockPlayer(civ)).Cast<IPlayer>().ToArray());

        // The player has just finished their turn.
        Set(game, "_activeCivId", 1);
        Set(game, "_activeCiv", civilizations[1]);
        SetBacking(game, nameof(Game.TurnNumber), 5);

        return (game, civilizations[1]);
    }

    private static void Set(Game game, string field, object? value) =>
        typeof(Game)
            .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(game, value);

    // GetUninitializedObject runs no field initialisers, so read-only auto
    // properties come back null and have to be filled in behind their backs.
    private static void SetBacking(Game game, string property, object? value) =>
        Set(game, $"<{property}>k__BackingField", value);
}