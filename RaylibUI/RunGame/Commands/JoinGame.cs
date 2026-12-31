using Model;
using Model.Controls;
using Model.Core;
using Model.Input;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.Multiplayer;

namespace RaylibUI.RunGame.Commands;

/// <summary>
/// Native multiplayer (matrix rows 14-15 of docs/CIV2-UI-ADDITIONS.md): host the
/// game on a port and let others join it, or join somebody else's. The host keeps
/// the true game and resolves every turn; a joiner takes the host's game as it
/// stands, plays its civilisation, and sends its orders each turn.
/// </summary>
public class JoinGame(GameScreen gameScreen)
    : AlwaysOnCommand(gameScreen, CommandIds.JoinGame, [new Shortcut(Key.J, ctrl: true)])
{
    public override void Action()
    {
        GameScreen.ShowPopup("MULTIPLAYER", DialogClick,
            options: ["Host a game", "Join a game"],
            selectedOption: 0,
            textBoxes:
            [
                new TextBoxDefinition
                {
                    Index = 0, Name = "Address", Description = "Address:",
                    InitialValue = "127.0.0.1", Width = 220
                },
                new TextBoxDefinition
                {
                    Index = 1, Name = "Port", Description = "Port:",
                    InitialValue = "4242", MinValue = 1, Width = 90
                },
            ]);
    }

    private void DialogClick(string button, int index, IList<bool>? _, IDictionary<string, string>? texts)
    {
        if (button != Labels.Ok)
        {
            return;
        }

        var address = texts != null && texts.TryGetValue("Address", out var given) && !string.IsNullOrWhiteSpace(given)
            ? given.Trim()
            : "127.0.0.1";
        var port = texts != null && texts.TryGetValue("Port", out var portText) && int.TryParse(portText, out var parsed)
            ? parsed
            : 4242;

        if (index == 0)
        {
            Host(address, port);
        }
        else
        {
            Join(address, port);
        }
    }

    /// <summary>
    /// Opens the current game to players at the given port. Each one that joins is
    /// given a civilisation of its own and sent the game as it stands; turns are
    /// resolved here from the End Turn on.
    /// </summary>
    private void Host(string address, int port)
    {
        var host = new MultiplayerHost((Game)GameScreen.Game, GameScreen.Game.Rules,
            GameScreen.Main.ActiveRuleSet);
        host.Start(port);
        GameScreen.Session = host;
    }

    /// <summary>
    /// Connects to a host, takes the game it sends, and plays it as the civilisation
    /// the host chose. Every other civilisation becomes the host's to run: the
    /// client lives on the states the host sends back, one per turn.
    /// </summary>
    private async void Join(string address, int port)
    {
        try
        {
            var (client, _, game) = await MultiplayerClient.Connect(address, port,
                GameScreen.Main.ActiveRuleSet);

            foreach (var civ in game.AllCivilizations)
            {
                if (civ.Id != client.CivId && civ.PlayerType != PlayerType.Barbarians)
                {
                    civ.PlayerType = PlayerType.Ai;
                }
            }

            gameScreen.Main.StartGame(game, new Dictionary<string, string?> { ["Zoom"] = gameScreen.Zoom.ToString() });
            if (gameScreen.Main.ActiveScreen is GameScreen screen)
            {
                screen.Session = client;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Could not join {address}:{port}: {e.Message}");
            GameScreen.ShowPopup("FAILEDTOJOINMULTIPLAYER",
                handleButtonClick: (_, _, _, _) => { },
                replaceStrings: [address, e.Message]);
        }
    }
}