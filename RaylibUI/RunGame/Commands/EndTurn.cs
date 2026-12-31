using JetBrains.Annotations;
using Model.Input;
using Model;
using Model.Controls;
using Model.Core;
using RhyCiv.Engine.Multiplayer;

namespace RaylibUI.RunGame.Commands;

[UsedImplicitly]
public class EndTurn(GameScreen gameScreen) : IGameCommand
{
    public string Id => CommandIds.EndTurn;
    
    public Shortcut[] ActivationKeys { get; set; } = [new (Key.Enter), new(Key.N, ctrl: true)];
    public CommandStatus Status { get; private set; }

    public bool Update()
    {
        if (gameScreen.Session is MultiplayerClient)
        {
            // A client's turn is whose civilisation the table is on, not which mode
            // the screen is in: while a rival is playing the screen sits in
            // Processing, and the client's own turn arrives as a new state.
            Status = gameScreen.Game.ActivePlayer.Civilization.Id == gameScreen.Player.Civilization.Id
                ? CommandStatus.Priority
                : CommandStatus.Disabled;
            return Status != CommandStatus.Disabled;
        }

        Status = gameScreen.ActiveMode == gameScreen.ViewPiece || gameScreen.ActiveMode == gameScreen.Moving
            ? CommandStatus.Priority
            : CommandStatus.Disabled;
        return Status != CommandStatus.Disabled;
    }

    public void Action()
    {
        if (gameScreen.Session is MultiplayerHost host)
        {
            // The host's own civilisation is processed as usual; once its turn has
            // moved on, the remote players' orders are applied, their civilisations
            // resolved, and the whole game sent back to everyone.
            if (gameScreen.Game.ProcessEndOfTurn())
            {
                gameScreen.Game.ChoseNextCiv();
                host.SubmitTurn();
            }

            return;
        }

        if (gameScreen.Session is MultiplayerClient client)
        {
            // The client's end of turn is its orders leaving for the host; the next
            // state the host sends is the turn as resolved, and the screen is
            // rebuilt on it the way a loaded game is.
            client.SendOrders(MultiplayerOrders.FromGame(gameScreen.Game, gameScreen.Player.Civilization));
            var (_, game) = client.ReceiveState();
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

            return;
        }

        if (gameScreen.Game.ProcessEndOfTurn())
        {
            gameScreen.Game.ChoseNextCiv();
        }
    }

    public bool Checked => false;
    public MenuCommand? Command { get; set; }
    public string ErrorDialog => string.Empty;
    public DialogImageElements? ErrorImage => null;
    public string? Name => "End Turn";
}