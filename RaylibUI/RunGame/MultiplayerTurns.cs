using RhyCiv.Engine;
using RhyCiv.Engine.Diagnostics;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.Net;
using Model.Controls;
using Model.Core;
using RaylibUI.Dialogs;

namespace RaylibUI.RunGame;

/// <summary>
/// What happens at the end of a turn in a networked game: the world goes over to
/// the rival, and the rival's answer comes back and is put on screen.
/// <para>
/// Nothing happens here for an ordinary game, which is what keeps the turn
/// boundary of a single-player game exactly as it was.
/// </para>
/// </summary>
public static class MultiplayerTurns
{
    public static void AfterEndTurn(GameScreen screen)
    {
        if (MultiplayerGame.Session is null)
        {
            return;
        }

        var ruleset = screen.Main.ActiveRuleSet;
        var rules = RulesParser.ParseRules(ruleset);

        try
        {
            MultiplayerGame.ExchangeTurn(screen.Game as Game
                                          ?? throw new InvalidOperationException("the game is not a networked game"),
                ruleset, rules, screen.Main.StartGame);
            SessionLog.Record($"multiplayer turn {screen.Game.TurnNumber} handed to the rival");
        }
        catch (Exception e)
        {
            SessionLog.Record($"multiplayer handoff failed: {e.Message}");
            ShowLost(screen, e.Message);
        }
    }

    private static void ShowLost(GameScreen screen, string reason)
    {
        var elements = new DialogElements
        {
            Name = "MULTIPLAYERLOST",
            Title = "Multiplayer",
            Width = 420,
            Button = [Labels.Ok],
            Text = ["The game with your rival could not continue.", "", reason],
            LineStyles = [TextStyles.Left]
        };

        CivDialog? dialog = null;
        dialog = new CivDialog(screen.Main, elements, (_, _, _, _) => screen.CloseDialog(dialog));
        screen.ShowDialog(dialog, stack: true);
    }
}