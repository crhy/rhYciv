using System.Net;
using System.Net.Sockets;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.Net;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.GameRules;

namespace RhyCiv.Tests.Net;

/// <summary>
/// Two machines playing one game: the world crosses at the end of a turn, and
/// each side is seated on the civilisation the other machine handed it.
/// <para>
/// These run the real session over a loopback connection and the real save as the
/// wire format, because the thing worth proving is that the two ends agree about
/// whose turn it is — which no hand-built stand-in can show.
/// </para>
/// </summary>
public class MultiplayerTurnTests : IDisposable
{
    private MultiplayerSession? _host;
    private MultiplayerSession? _rival;

    public void Dispose()
    {
        MultiplayerGame.Session = null;
        MultiplayerGame.RivalCivId = -1;
        _host?.Dispose();
        _rival?.Dispose();
    }

    [Fact]
    public void ARivalCivilisation_HandsItsTurnOverInsteadOfPlayingItHere()
    {
        var (game, _, _) = CreateTwoCivilisationGame();
        var rival = SeatedOnTheRival(game);

        StartHumanTurn(game);

        // The turn belongs to another machine, so nothing here plays it and the
        // session is told to wait for the answer.
        Assert.True(game.AwaitingRemoteTurn);
        Assert.Equal(rival.Id, game.GetActiveCiv.Id);
    }

    [Fact]
    public void TheWorldThatArrives_SeatsTheRivalOnTheMachineThatReceivedIt()
    {
        var (game, ruleset, rules) = CreateTwoCivilisationGame();
        var rival = SeatedOnTheRival(game);

        var (hostSession, rivalSession) = Pair();
        _host = hostSession;
        _rival = rivalSession;
        MultiplayerGame.Session = hostSession;
        MultiplayerGame.RivalCivId = rival.Id;

        StartHumanTurn(game);
        Assert.True(game.AwaitingRemoteTurn);

        // The world crosses one way: the host plays its civilisation and hands
        // the turn on to the rival, who receives it seated on that civilisation.
        // The rival parses its own rules, as a second machine does, because the
        // scripts that set up improvements run once per game and would otherwise
        // be run twice over the same rule objects.
        hostSession.SendState(game, ruleset, rival.Id);
        var incoming = rivalSession.ReceiveState(ruleset, RulesParser.ParseRules(ruleset));
        incoming.Game.ResumeRotationFrom(incoming.SenderCivId);

        Assert.Equal(rival.Id, incoming.Game.GetPlayerCiv!.Id);
        Assert.Equal(rival.Id, incoming.Game.GetActiveCiv.Id);
        Assert.Equal(game.TurnNumber, incoming.Game.TurnNumber);

        // The civilisation that sent the world is the one on the sending machine,
        // which is the seat the rotation is resumed from on this side.
        Assert.Equal(game.GetPlayerCiv!.Id, incoming.SenderCivId);
    }

    [Fact]
    public async Task TheAnswerComesBackToTheHost_AndTheRotationCarriesOnFromTheRival()
    {
        var (game, ruleset, _) = CreateTwoCivilisationGame();
        var hostCiv = game.GetPlayerCiv!;
        var rival = SeatedOnTheRival(game);

        var (hostSession, rivalSession) = Pair();
        _host = hostSession;
        _rival = rivalSession;
        MultiplayerGame.Session = hostSession;
        MultiplayerGame.RivalCivId = rival.Id;

        StartHumanTurn(game);

        // The rival's machine takes the world and plays it while the host waits
        // for the answer, which is what the two machines do in play.
        var rivalPlays = Task.Run(() =>
        {
            var incoming = rivalSession.ReceiveState(ruleset, RulesParser.ParseRules(ruleset));
            incoming.Game.ResumeRotationFrom(incoming.SenderCivId);
            rivalSession.SendState(incoming.Game, ruleset, hostCiv.Id);
            return incoming.Game;
        });

        // Each machine reads the world with rules of its own, which is what a
        // second machine does and what the improvement scripts require.
        Game? arrived = null;
        MultiplayerGame.ExchangeTurn(game, ruleset, RulesParser.ParseRules(ruleset),
            (received, _) => arrived = (Game)received);

        var seated = await rivalPlays;
        Assert.Equal(rival.Id, seated.GetPlayerCiv!.Id);
        Assert.NotNull(arrived);
        Assert.Equal(hostCiv.Id, arrived!.GetPlayerCiv!.Id);

        var turnWhenItArrived = arrived.TurnNumber;
        arrived.ChoseNextCiv();

        // The rival was the last civilisation in the rotation, so the world moves
        // on to the next turn and the host is dealt in. Without the rotation being
        // resumed after the rival, the civilisations before it would be run a
        // second time and the turn would not have moved on at all.
        Assert.Equal(turnWhenItArrived + 1, arrived.TurnNumber);
        Assert.Equal(hostCiv.Id, arrived.GetActiveCiv.Id);
    }

    /// <summary>
    /// The human civilisation's own turn, under way and then ended, which is the
    /// point at which a networked game hands the world over.
    /// </summary>
    private static void StartHumanTurn(Game game)
    {
        game.ChoseNextCiv();
        game.ProcessEndOfTurn();
        game.ChoseNextCiv();
    }

    private static Civilization SeatedOnTheRival(Game game)
    {
        var rival = game.AllCivilizations.First(civ => civ.Id != game.GetPlayerCiv!.Id &&
                                                      civ.PlayerType != PlayerType.Barbarians);
        rival.PlayerType = PlayerType.Remote;
        return rival;
    }

    private static (Game Game, Ruleset Ruleset, Rules Rules) CreateTwoCivilisationGame()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv!));
        return (game, ruleset, rules);
    }

    /// <summary>
    /// A host and a client joined to it, over a port picked so two tests running
    /// side by side do not collide.
    /// </summary>
    private static (MultiplayerSession Host, MultiplayerSession Rival) Pair()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var host = MultiplayerSession.Listen(port);
        var rival = MultiplayerSession.Join("127.0.0.1", port);
        host.AcceptRival();
        return (host, rival);
    }
}