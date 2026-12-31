using System.Reflection;
using System.Text.Json;
using RhyCiv.Engine;
using RhyCiv.Engine.Advances;
using RhyCiv.Engine.Diplomacy;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.SaveLoad;
using RhyCiv.Engine.SaveLoad.SavFile;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.Mocks;
using RhyCiv.Tests.TestFiles;
using Model.Core;
using Model.Core.Advances;
using Model.Core.GameRules;
using Model.Core.Player;

namespace RhyCiv.Tests.Advances;

/// <summary>
/// Issue #202: the Philosophy reward and its notification as one saved-game
/// scenario. Two civilisations, one that discovers Philosophy and one that
/// comes later to it, in an uninterrupted game and across a reload -- the
/// first discoverer is rewarded once, the later one is only told, and an
/// older save that knows the advance but not who found it is told
/// neutrally rather than named wrongly. The discovery record is driven
/// through the real completed-advance path and the real save/load path.
/// </summary>
public class PhilosophySaveLoadScenarioTests : IDisposable
{
    private readonly string _directory =
        Directory.CreateTempSubdirectory("rhyciv-philosophy-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>Science above any cost a civ at the start of a game can pay.</summary>
    private const int ResearchEnough = 100_000;

    [Fact]
    public void AnUninterruptedGame_RewardsTheFirstDiscovererOnceAndExplainsToTheRival()
    {
        var (game, _, a, b, playerA, playerB, philosophy) = TwoCivsOneCityEach();
        DiplomacyFunctions.MakeContact(game, a, b);

        var owed = TwoCheapest(game.Rules, a, philosophy);
        var beforeA = Snapshot(a);
        var beforeB = Snapshot(b);

        FinishPhilosophy(game, playerA, a, philosophy);

        Assert.True(AdvanceFunctions.HasTech(a, philosophy));
        Assert.Equal(new[] { philosophy }.Concat(owed).OrderBy(i => i), Gained(a, beforeA));
        Assert.True(game.PhilosophyDiscoveredBy(a));
        Assert.Equal(new[] { $"The {a.TribeName} have discovered Philosophy." },
            playerB.RivalDiscoveryNotices);

        FinishPhilosophy(game, playerB, b, philosophy);

        Assert.True(AdvanceFunctions.HasTech(b, philosophy));
        Assert.Equal(new[] { philosophy }, Gained(b, beforeB));
        Assert.Equal(new[]
        {
            $"The {a.TribeName} have discovered Philosophy.",
            $"The {a.TribeName} have discovered Philosophy.",
        }, playerB.RivalDiscoveryNotices);

        var discoveries = PhilosophyDiscoveries(game, philosophy);
        Assert.Single(discoveries);
        Assert.Equal(a.Id, discoveries[0].Civ);
    }

    [Fact]
    public void AReloadedGame_KeepsTheFirstDiscovererAndDoesNotRewardTheRivalAgain()
    {
        var (game, ruleset, a, b, playerA, _, philosophy) = TwoCivsOneCityEach();
        DiplomacyFunctions.MakeContact(game, a, b);

        var owed = TwoCheapest(game.Rules, a, philosophy);
        FinishPhilosophy(game, playerA, a, philosophy);

        var reloaded = (Game)SaveAndLoad(game, ruleset);
        var ra = reloaded.AllCivilizations.First(c => c.Id == a.Id);
        var rb = reloaded.AllCivilizations.First(c => c.Id == b.Id);

        Assert.True(AdvanceFunctions.HasTech(ra, philosophy));
        Assert.True(reloaded.PhilosophyDiscoveredBy(ra));
        // The save trims trailing unknowns, so compare what is known rather
        // than the array's length: A came back with the reward intact.
        Assert.Equal(a.Advances.Count(known => known), ra.Advances.Count(known => known));
        foreach (var free in owed)
        {
            Assert.True(AdvanceFunctions.HasTech(ra, free));
        }

        var playerB = new MockPlayer(rb);
        reloaded.Players[rb.Id] = playerB;
        var beforeB = Snapshot(rb);

        FinishPhilosophy(reloaded, playerB, rb, philosophy);

        Assert.True(AdvanceFunctions.HasTech(rb, philosophy));
        Assert.Equal(new[] { philosophy }, Gained(rb, beforeB));
        Assert.Equal(new[] { $"The {a.TribeName} have discovered Philosophy." },
            playerB.RivalDiscoveryNotices);

        var discoveries = PhilosophyDiscoveries(reloaded, philosophy);
        Assert.Single(discoveries);
        Assert.Equal(a.Id, discoveries[0].Civ);
    }

    [Fact]
    public void AnOlderSaveThatKnowsPhilosophyButNotTheDiscoverer_IsToldNeutrally()
    {
        var (game, ruleset, a, b, _, _, philosophy) = TwoCivsOneCityEach();

        // A holds Philosophy from an older save: the advance is known, the
        // discoverer is not on the record.
        game.GiveAdvance(philosophy, a);
        var legacy = WithoutDiscoverers(SaveBytes(game, ruleset));

        var reloaded = (Game)new JsonSavFile().LoadGame(legacy, ruleset,
            RulesParser.ParseRules(ruleset));
        var ra = reloaded.AllCivilizations.First(c => c.Id == a.Id);
        var rb = reloaded.AllCivilizations.First(c => c.Id == b.Id);

        Assert.True(AdvanceFunctions.HasTech(ra, philosophy));
        Assert.False(reloaded.PhilosophyDiscoveredBy(ra));

        var playerB = new MockPlayer(rb);
        reloaded.Players[rb.Id] = playerB;
        var beforeB = Snapshot(rb);

        FinishPhilosophy(reloaded, playerB, rb, philosophy);

        Assert.True(AdvanceFunctions.HasTech(rb, philosophy));
        Assert.Equal(new[] { philosophy }, Gained(rb, beforeB));
        Assert.Equal(new[] { "Philosophy has been discovered in a faraway land." },
            playerB.RivalDiscoveryNotices);
    }

    [Fact]
    public void PhilosophyTakenThroughTrade_IsNotAnnouncedAgainNorRewarded()
    {
        var (game, _, a, b, playerA, playerB, philosophy) = TwoCivsOneCityEach();
        DiplomacyFunctions.MakeContact(game, a, b);

        FinishPhilosophy(game, playerA, a, philosophy);
        var noticesBefore = playerB.RivalDiscoveryNotices.Count;
        var beforeB = Snapshot(b);

        // A diplomat or a conquered city hands the advance over: the record
        // still names the original discoverer, and nobody is told again.
        game.GiveAdvance(philosophy, b);

        Assert.True(AdvanceFunctions.HasTech(b, philosophy));
        Assert.Equal(new[] { philosophy }, Gained(b, beforeB));
        Assert.True(game.PhilosophyDiscoveredBy(a));
        Assert.Equal(noticesBefore, playerB.RivalDiscoveryNotices.Count);

        var discoveries = PhilosophyDiscoveries(game, philosophy);
        Assert.Single(discoveries);
        Assert.Equal(a.Id, discoveries[0].Civ);
    }

    /// <summary>
    /// A fresh shipped-ruleset game with two civilisations, each settled: the
    /// player's civilisation A and a computer civilisation B whose player slot
    /// is swapped for a recording mock, so B's turn can be run and its notices
    /// read.
    /// </summary>
    private (Game Game, Ruleset Ruleset, Civilization A, Civilization B,
        MockPlayer PlayerA, MockPlayer PlayerB, int Philosophy) TwoCivsOneCityEach()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        var playerA = new MockPlayer(game.GetPlayerCiv);
        game.ConnectPlayer(playerA);
        var a = game.GetPlayerCiv;
        CityActions.BuildCity(a.Units.First(unit => !unit.Dead), game, "Seat A");
        Assert.NotEmpty(a.Cities);

        var b = game.AllCivilizations.First(civilization =>
            civilization.Id != a.Id && civilization.Alive &&
            civilization.PlayerType == PlayerType.Ai);
        CityActions.BuildCity(b.Units.First(unit => !unit.Dead), game, "Seat B");
        Assert.NotEmpty(b.Cities);

        var playerB = new MockPlayer(b);
        game.Players[b.Id] = playerB;

        var philosophy = rules.Advances.First(advance => advance.Name == "Philosophy").Index;
        Assert.False(AdvanceFunctions.HasTech(a, philosophy));
        Assert.False(AdvanceFunctions.HasTech(b, philosophy));

        return (game, ruleset, a, b, playerA, playerB, philosophy);
    }

    /// <summary>
    /// Finishes a civilisation's research of Philosophy through the real
    /// completed-advance path: its turn runs with it active and its science
    /// above any cost, so the advance lands and the reward and the notice are
    /// decided by the engine, not by the test.
    /// </summary>
    private static void FinishPhilosophy(Game game, IPlayer player, Civilization civ, int philosophy)
    {
        MakeActive(game, civ);
        civ.ReseachingAdvance = philosophy;
        civ.Science = ResearchEnough;
        game.CitiesTurn(player);
    }

    private static void MakeActive(Game game, Civilization civ)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(Game).GetField("_activeCiv", flags)!.SetValue(game, civ);
        typeof(Game).GetField("_activeCivId", flags)!.SetValue(game, civ.Id);
    }

    private static List<int> TwoCheapest(Rules rules, Civilization civ, int philosophy) =>
        rules.Advances
            .Where(advance => advance.Index != philosophy &&
                              !AdvanceFunctions.HasTech(civ, advance.Index) &&
                              GroupAccess(civ, advance.AdvanceGroup) != AdvanceGroupAccess.Prohibited)
            .OrderBy(advance => advance.Index)
            .Take(AdvanceFunctions.PhilosophyFreeAdvances)
            .Select(advance => advance.Index)
            .ToList();

    private static AdvanceGroupAccess GroupAccess(Civilization civ, int group) =>
        group >= 0 && group < civ.AllowedAdvanceGroups.Length
            ? civ.AllowedAdvanceGroups[group]
            : AdvanceGroupAccess.CanResearch;

    private static bool[] Snapshot(Civilization civ) => (bool[])civ.Advances.Clone();

    private static List<int> Gained(Civilization civ, bool[] before) =>
        Enumerable.Range(0, civ.Advances.Length)
            .Where(index => civ.Advances[index] && (index >= before.Length || !before[index]))
            .ToList();

    private static List<ResearchEvent> PhilosophyDiscoveries(Game game, int philosophy) =>
        DiscoveryEvents(game)
            .Where(researchEvent => researchEvent.Advance == philosophy)
            .ToList();

    private static List<ResearchEvent> DiscoveryEvents(Game game)
    {
        var events = (System.Collections.IEnumerable)typeof(History)
            .GetField("_events", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(game.History)!;
        return events.Cast<HistoryEvent>()
            .OfType<ResearchEvent>()
            .Where(researchEvent => researchEvent.EventType == HistoryEventType.AdvanceDiscovered)
            .ToList();
    }

    private IGame SaveAndLoad(Game game, Ruleset ruleset)
    {
        var path = Path.Combine(_directory, "philosophy.sav");
        AtomicFile.Write(path, stream => new GameSerializer().Write(
            stream, game, ruleset, new Dictionary<string, string>()));
        return new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
    }

    private static byte[] SaveBytes(Game game, Ruleset ruleset)
    {
        using var stream = new MemoryStream();
        new GameSerializer().Write(stream, game, ruleset, new Dictionary<string, string>());
        return stream.ToArray();
    }

    /// <summary>
    /// The same save with the discovery record taken out, the way a save written
    /// before the record existed looks: the advance is known, the discoverer is
    /// not.
    /// </summary>
    private static byte[] WithoutDiscoverers(byte[] save)
    {
        using var document = JsonDocument.Parse(save);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name != "game")
                {
                    property.WriteTo(writer);
                    continue;
                }

                writer.WriteStartObject("game");
                foreach (var gameProperty in property.Value.EnumerateObject())
                {
                    if (gameProperty.Name != "data")
                    {
                        gameProperty.WriteTo(writer);
                        continue;
                    }

                    writer.WriteStartObject("data");
                    foreach (var dataProperty in gameProperty.Value.EnumerateObject())
                    {
                        if (dataProperty.Name != "Discoverers")
                        {
                            dataProperty.WriteTo(writer);
                        }
                    }
                    writer.WriteEndObject();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }
}