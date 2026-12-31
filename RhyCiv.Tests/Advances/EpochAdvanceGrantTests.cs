using RhyCiv.Engine;
using RhyCiv.Engine.Advances;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Constants;
using Model.Core;
using Model.Core.Advances;
using Model.Core.GameRules;

namespace RhyCiv.Tests.Advances;

/// <summary>
/// Granting an advance to a civilisation whose knowledge array is shorter than
/// the rules -- the shape a save leaves behind, because saving trims trailing
/// false values and loading accepts the compact array. The epoch check used to
/// read a sibling technology by index before the array was expanded, so the
/// first grant of an epoch technology threw IndexOutOfRangeException (#206).
/// <para>
/// The four technologies are the ones the issue reported by their legacy
/// <c>AdvanceType</c> names -- Automobile, Engineering, Iron Working and
/// Physics -- at the indices the loaded rules put them at: 5, 24, 38 and 60,
/// which the rules call Automobile, Electronics, Invention and Philosophy.
/// </para>
/// </summary>
public class EpochAdvanceGrantTests
{
    /// <summary>The four technologies #206 reported, by the shipped rules' own index.</summary>
    private static readonly int[] ReportedTechnologies = [5, 24, 38, 60];

    [Fact]
    public void TheReportedEpochTechnologies_GrantCleanly_OnEmptyTrimmedAndFullKnowledgeArrays()
    {
        // Zero and one are the shapes a trimmed save leaves; the full length is
        // the shape a fresh civilisation starts with.
        foreach (var knowledge in new[] { 0, 1, -1 })
        {
            var (game, civ, rules) = FreshGame();
            civ.Advances = knowledge < 0 ? new bool[rules.Advances.Length] : new bool[knowledge];

            foreach (var index in ReportedTechnologies)
            {
                game.GiveAdvance(index, civ);
                Assert.True(AdvanceFunctions.HasTech(civ, index),
                    $"technology {index} was not known after the grant");
            }
        }
    }

    [Fact]
    public void TheEpochMovesOnlyWhenTheGroupsLastTechnologyLands()
    {
        var (game, civ, rules) = FreshGame();
        civ.Advances = new bool[0];

        // The largest epoch group, so the transition is observable: every
        // technology of the group but the last leaves the epoch where it was.
        var group = rules.Advances
            .Where(advance => advance.Effects.ContainsKey(Effects.EpochTech))
            .GroupBy(advance => advance.Effects[Effects.EpochTech])
            .OrderByDescending(members => members.Count())
            .First();
        Assert.True(group.Count() >= 2, "the shipped rules need an epoch group of two or more");

        foreach (var advance in group.Take(group.Count() - 1))
        {
            game.GiveAdvance(advance.Index, civ);
            Assert.NotEqual(group.Key, civ.Epoch);
        }

        game.GiveAdvance(group.Last().Index, civ);
        Assert.Equal(group.Key, civ.Epoch);

        // Already known: the grant is a no-op and the epoch stays where it landed.
        game.GiveAdvance(group.Last().Index, civ);
        Assert.Equal(group.Key, civ.Epoch);
    }

    [Fact]
    public void AGrantTheCivilisationIsBarredFrom_LeavesNoDiscoveryRecord()
    {
        var (game, civ, rules) = FreshGame();
        var barred = rules.Advances.First(advance => !AdvanceFunctions.HasTech(civ, advance.Index));
        rules.Advances[barred.Index].AdvanceGroup = 1;
        civ.AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch, AdvanceGroupAccess.Prohibited];

        game.GiveAdvance(barred.Index, civ);

        Assert.False(AdvanceFunctions.HasTech(civ, barred.Index));
        Assert.False(game.HasAdvanceBeenDiscovered(barred.Index));
    }

    private static (Game Game, Civilization Civ, Rules Rules) FreshGame()
    {
        var (game, _, rules) = CleanRoomGameFactory.CreateGame();
        game.ConnectPlayer(new MockPlayer(game.GetPlayerCiv));
        return (game, game.GetPlayerCiv, rules);
    }
}