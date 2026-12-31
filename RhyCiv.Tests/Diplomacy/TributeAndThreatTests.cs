using Model.Core;
using Model.Core.Player;
using Moq;
using RhyCiv.Engine;
using RhyCiv.Engine.Diplomacy;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Scripting.ScriptObjects;
using RhyCiv.Tests.TestFiles;
using Xunit;

namespace RhyCiv.Tests.Diplomacy;

/// <summary>
/// Tribute and threats (#174): demanding gold from a court that fears or dislikes
/// you, calling on an ally for help, and mending an injury with an apology. The
/// four Civ II dialogs for these -- DEMANDHELP, OVERABARREL, WORTHLESS, APOLOGIZE --
/// sat unused in Game.txt; this is the engine behind them.
/// </summary>
public class TributeAndThreatTests
{
    [Fact]
    public void AWeakerCourtPaysTheTributeDemanded()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var (us, them) = Pair(game);
        us.Money = 1000;
        them.Money = 500;
        us.PowerRating.Add(200);
        them.PowerRating.Add(100); // them weaker than us

        var ai = new AiPlayer(1, them, null, game, new Mock<AiInterface>(null, them, 0, null).Object);
        ai.ProposalReceived(us, new DiplomaticProposal { Kind = DiplomacyProposals.DemandTribute });

        Assert.Equal(1050, us.Money);
        Assert.Equal(450, them.Money);
        Assert.True(DiplomacyFunctions.Attitude(them, us) > DiplomacyFunctions.NeutralAttitude,
            "A court that has paid tribute should think better of the demander.");
    }

    [Fact]
    public void ATributeRenewsTheCeaseFire()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var (us, them) = Pair(game);
        us.Money = 1000;
        them.Money = 500;
        us.PowerRating.Add(200);
        them.PowerRating.Add(100);

        DiplomacyFunctions.DeclareWar(game, us, them);
        DiplomacyFunctions.AgreeCeaseFire(game, us, them);
        // Set the cease-fire about to lapse, so a tribute that restarts the count
        // is visibly longer than what was left of it.
        var relation = DiplomacyFunctions.Between(us, them);
        relation.CeaseFireTurn = game.TurnNumber + 1;
        var expiresBefore = relation.CeaseFireTurn;

        var ai = new AiPlayer(1, them, null, game, new Mock<AiInterface>(null, them, 0, null).Object);
        ai.ProposalReceived(us, new DiplomaticProposal { Kind = DiplomacyProposals.DemandTribute });

        Assert.True(DiplomacyFunctions.Between(us, them).CeaseFire,
            "Tribute should keep the cease-fire alive.");
        Assert.True(DiplomacyFunctions.Between(us, them).CeaseFireTurn > expiresBefore,
            "Tribute paid by either side restarts the cease-fire count.");
        Assert.Equal(game.TurnNumber + DiplomacyFunctions.CeaseFireDuration,
            DiplomacyFunctions.Between(us, them).CeaseFireTurn);
    }

    [Fact]
    public void AStrongerCourtRefusesATributeDemand()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var (us, them) = Pair(game);
        us.PowerRating.Add(100);
        them.PowerRating.Add(300); // them stronger than us

        Assert.False(DiplomacyFunctions.WouldAccept(game, us, them,
            DiplomacyFunctions.Proposal.DemandTribute),
            "A court that outmatches the demander should not pay tribute.");
    }

    [Fact]
    public void AnAllyAnswersADemandForHelp()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var (us, them) = Pair(game);
        us.Money = 0;
        them.Money = 500;
        DiplomacyFunctions.FormAlliance(us, them);

        var ai = new AiPlayer(1, them, null, game, new Mock<AiInterface>(null, them, 0, null).Object);
        ai.ProposalReceived(us, new DiplomaticProposal { Kind = DiplomacyProposals.DemandHelp });

        Assert.Equal(100, us.Money);
        Assert.Equal(400, them.Money);
    }

    [Fact]
    public void AnApologyMendsAttitude()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();
        var (us, them) = Pair(game);
        DiplomacyFunctions.DeclareWar(game, us, them); // them thinks the worse of us
        var before = DiplomacyFunctions.Attitude(them, us);

        var ai = new AiPlayer(1, them, null, game, new Mock<AiInterface>(null, them, 0, null).Object);
        ai.ProposalReceived(us, new DiplomaticProposal { Kind = DiplomacyProposals.Apologize });

        Assert.True(DiplomacyFunctions.Attitude(them, us) > before,
            "An apology should mend the attitude of the one injured.");
    }

    /// <summary>The local player and one computer civilisation they can deal with.</summary>
    private static (Civilization Us, Civilization Them) Pair(Game game)
    {
        var us = game.AllCivilizations.First(civ => civ.PlayerType == PlayerType.Local);
        var them = game.AllCivilizations.First(civ => civ != us && civ.Alive &&
                                                    civ.PlayerType != PlayerType.Barbarians);
        return (us, them);
    }
}