using RhyCiv.Engine.Advances;
using RhyCiv.Engine.Diplomacy;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.Player;

namespace RhyCiv.Tests.Diplomacy;

/// <summary>
/// Issue #179, "No trade tech or world maps in diplomacy", checked on a real
/// generated game rather than a mock board: the reporter's screen is two courts
/// met early in a game, and what the audience must offer them is Civ II's pair --
/// ask to exchange knowledge and ask to share world maps.
/// </summary>
public class Issue179Tests
{
    [Fact]
    public void ARealGameOffersTheMapTradeAndTheKnowledgeExchange()
    {
        var (game, _, rules) = CleanRoomGameFactory.CreateGame();
        var human = game.AllCivilizations.First(c => c.PlayerType == PlayerType.Local);
        var ai = game.AllCivilizations.First(c => c.PlayerType == PlayerType.Ai);

        DiplomacyFunctions.MakeContact(game, human, ai);

        // Play on to roughly the turn in the reporter's screenshot. The exact turn
        // is not the point; what is, is that by then each court has walked ground
        // the other has never seen.
        var guard = 0;
        while (game.TurnNumber < 18 && guard++ < 200)
        {
            game.ChoseNextCiv();
        }

        // World maps: each side holds ground the other lacks, so Civ II's "ask to
        // share world maps" is on the menu and both would gain from it.
        var (toHuman, toAi) = DiplomacyFunctions.MapsEachSideWouldGain(game, human, ai);
        Assert.True(toHuman > 0 && toAi > 0,
            $"each court must hold ground the other lacks (human would gain {toHuman}, ai would gain {toAi})");
        Assert.Contains(DiplomacyFunctions.Proposal.ShareWorldMaps,
            DiplomacyFunctions.AvailableProposals(game, human, ai));

        // Trade tech: put an advance in each court that the other lacks, and Civ
        // II's "ask to exchange knowledge" appears beside the one-way gift.
        var humanOnly = rules.Advances[^1].Index;
        var aiOnly = rules.Advances[^2].Index;
        Knows(game, human, humanOnly);
        Knows(game, ai, aiOnly);

        Assert.Contains(DiplomacyFunctions.Proposal.ExchangeKnowledge,
            DiplomacyFunctions.AvailableProposals(game, human, ai));

        var exchanged = DiplomacyFunctions.ExchangeKnowledge(game, human, ai);
        Assert.Contains(humanOnly, exchanged);
        Assert.Contains(aiOnly, exchanged);
        Assert.True(AdvanceFunctions.HasTech(human, aiOnly),
            "the human court should have taken the advance the computer civilisation held");
        Assert.True(AdvanceFunctions.HasTech(ai, humanOnly),
            "the computer civilisation should have taken the advance the human court held");
    }

    /// <summary>
    /// Puts an advance into a civilisation's own list, growing the array the way
    /// <c>GiveAdvance</c> does: a civilisation that holds nothing keeps an empty
    /// list, so an index into it means nothing until it is grown.
    /// </summary>
    private static void Knows(IGame game, Civilization civ, int advanceIndex)
    {
        if (civ.Advances.Length < game.Rules.Advances.Length)
        {
            var grown = new bool[game.Rules.Advances.Length];
            Array.Copy(civ.Advances, grown, civ.Advances.Length);
            civ.Advances = grown;
        }

        civ.Advances[advanceIndex] = true;
    }
}