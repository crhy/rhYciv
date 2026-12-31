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

namespace RhyCiv.Tests.Advances;

/// <summary>
/// Philosophy: the first civilisation to discover it carries two advances away
/// with it for nothing, and every other civilisation that is beaten to it is
/// told somebody was. Both halves are driven through the real completed-advance
/// path (<c>GameTurn.CitiesTurn</c> -> research resolution), so pulling the
/// first-discovery check out of the grant takes these tests down with it.
/// <para>
/// Philosophy itself is looked up by name in the shipped rules rather than by
/// <c>(int)AdvanceType.Philosophy</c>: the legacy enum numbers it 60, but the
/// rules keep their own order (the same trap as #169's Monarchy).
/// </para>
/// </summary>
public class PhilosophyFreeAdvancesTests : IDisposable
{
    private readonly string _directory =
        Directory.CreateTempSubdirectory("rhyciv-philosophy-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void TheFirstCivToDiscoverPhilosophy_GainsTwoMoreAdvances()
    {
        var (game, _, rules, civ, player, philosophy) = AtTheResearchTable();
        var before = Snapshot(civ);
        var owed = TwoCheapest(rules, civ, philosophy);
        Assert.Equal(2, owed.Count);

        civ.ReseachingAdvance = philosophy;
        civ.Science = ResearchEnough;
        game.CitiesTurn(player);

        Assert.True(AdvanceFunctions.HasTech(civ, philosophy));
        Assert.Equal(new[] { philosophy }.Concat(owed).OrderBy(i => i), Gained(civ, before));
    }

    [Fact]
    public void ACivDiscoveringPhilosophyAfterSomebodyElse_GainsOnlyItself()
    {
        var (game, _, rules, civ, player, philosophy) = AtTheResearchTable();

        // A rival has the discovery first; it is not barred from it either,
        // which is what the grant's first-discovery guard reads.
        var rival = game.AllCivilizations.First(other =>
            other.Id != civ.Id && other.Alive && other.PlayerType != PlayerType.Barbarians);
        game.GiveAdvance(philosophy, rival);
        Assert.True(AdvanceFunctions.HasTech(rival, philosophy));

        var before = Snapshot(civ);
        civ.ReseachingAdvance = philosophy;
        civ.Science = ResearchEnough;
        game.CitiesTurn(player);

        Assert.True(AdvanceFunctions.HasTech(civ, philosophy));
        Assert.Equal(new[] { philosophy }, Gained(civ, before));
    }

    [Fact]
    public void TheFreeAdvances_AreNeverOnesTheCivIsBarredFrom()
    {
        var (game, _, rules, civ, player, philosophy) = AtTheResearchTable();

        // Move the cheapest advance the civ would have taken into a group of
        // its own and bar that group: the grant has to step past it to the next
        // cheapest, and every advance it does take must be a legal one.
        var unbarred = TwoCheapest(rules, civ, philosophy);
        var banned = rules.Advances.First(advance =>
            advance.Index != philosophy && !AdvanceFunctions.HasTech(civ, advance.Index));
        rules.Advances[banned.Index].AdvanceGroup = 1;
        civ.AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch, AdvanceGroupAccess.Prohibited];

        var expected = TwoCheapest(rules, civ, philosophy);
        Assert.DoesNotContain(banned.Index, expected);
        Assert.NotEqual(unbarred, expected);

        var before = Snapshot(civ);
        civ.ReseachingAdvance = philosophy;
        civ.Science = ResearchEnough;
        game.CitiesTurn(player);

        Assert.Equal(new[] { philosophy }.Concat(expected).OrderBy(i => i), Gained(civ, before));
        foreach (var gained in Gained(civ, before))
        {
            Assert.NotEqual(AdvanceGroupAccess.Prohibited,
                GroupAccess(civ, rules.Advances[gained].AdvanceGroup));
        }
    }

    /// <summary>
    /// The discovery and the payment are the game's own history (#206): they used
    /// to live only in process memory, so a reload forgot who found Philosophy and
    /// was free to pay the two advances again -- and every civilisation after the
    /// reload read the empty record as its own first discovery.
    /// </summary>
    [Fact]
    public void TheDiscoveryAndThePayment_RideTheSaveAndAreNotPaidTwice()
    {
        var (game, ruleset, rules, civ, player, philosophy) = AtTheResearchTable();
        DiscoverPhilosophy(game, civ, player, philosophy);

        Assert.True(game.PhilosophyDiscoveredBy(civ));
        Assert.True(AdvanceFunctions.PhilosophyFreeAdvancesPaid);

        var reloaded = SaveAndLoad(game, ruleset);
        var reloadedCiv = reloaded.AllCivilizations.First(other => other.Id == civ.Id);

        Assert.True(reloaded.PhilosophyDiscoveredBy(reloadedCiv));
        Assert.True(AdvanceFunctions.PhilosophyFreeAdvancesPaid);

        // The rival is beaten to Philosophy on the far side of the reload: it is
        // told about the discovery and paid nothing for it.
        var rival = Rival(reloaded);
        var rivalBefore = Snapshot(rival);
        reloaded.GiveAdvance(philosophy, rival);
        reloaded.PhilosophyFreeAdvanceGrant(rival);
        Assert.Equal(new[] { philosophy }, Gained(rival, rivalBefore));

        // And the holder is not handed its two advances a second time either.
        var holderBefore = Snapshot(reloadedCiv);
        reloaded.PhilosophyFreeAdvanceGrant(reloadedCiv);
        Assert.Empty(Gained(reloadedCiv, holderBefore));
    }

    /// <summary>
    /// A save written before the record existed carries neither the discoverers
    /// nor the payment. The holder keeps what it learned, nobody is named as the
    /// discoverer, and the free advances are owed to whoever discovers Philosophy
    /// next -- not to the holder, which already has them and is not named.
    /// </summary>
    [Fact]
    public void ALegacySaveWithoutTheRecord_KeepsTheHolderAndNamesNobody()
    {
        var (game, ruleset, rules, civ, player, philosophy) = AtTheResearchTable();
        DiscoverPhilosophy(game, civ, player, philosophy);

        var path = Path.Combine(_directory, "legacy-philosophy.sav");
        Write(game, ruleset, path);
        File.WriteAllText(path, WithoutProperties(File.ReadAllText(path),
            "AdvancesDiscoveredBy", "PhilosophyFreeAdvancesPaid"));

        var reloaded = new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
        var reloadedCiv = reloaded.AllCivilizations.First(other => other.Id == civ.Id);

        Assert.True(AdvanceFunctions.HasTech(reloadedCiv, philosophy));
        Assert.False(reloaded.PhilosophyDiscoveredBy(reloadedCiv));
        Assert.False(AdvanceFunctions.PhilosophyFreeAdvancesPaid);

        var holderBefore = Snapshot(reloadedCiv);
        reloaded.PhilosophyFreeAdvanceGrant(reloadedCiv);
        Assert.Empty(Gained(reloadedCiv, holderBefore));

        var rival = Rival(reloaded);
        var rivalBefore = Snapshot(rival);
        reloaded.GiveAdvance(philosophy, rival);
        reloaded.PhilosophyFreeAdvanceGrant(rival);

        // With nobody named as the discoverer the two advances are owed to no one:
        // the holder already has them and is not named, and the rival's discovery
        // is not the first either. What survives is the holder's own knowledge.
        Assert.Equal(new[] { philosophy }, Gained(rival, rivalBefore));
    }

    /// <summary>
    /// Drives Philosophy home the way a completed research does: the civilisation
    /// is researching it and has more science than any cost it can meet, so the
    /// turn's research resolution grants it and pays the discoverer.
    /// </summary>
    private static void DiscoverPhilosophy(Game game, Civilization civ, MockPlayer player, int philosophy)
    {
        civ.ReseachingAdvance = philosophy;
        civ.Science = ResearchEnough;
        game.CitiesTurn(player);

        Assert.True(AdvanceFunctions.HasTech(civ, philosophy));
    }

    private static Civilization Rival(IGame game) =>
        game.AllCivilizations.First(civilization =>
            civilization.Id != game.GetPlayerCiv.Id && civilization.Alive &&
            civilization.PlayerType != PlayerType.Barbarians);

    private IGame SaveAndLoad(Game game, Ruleset ruleset)
    {
        var path = Path.Combine(_directory, "roundtrip.sav");
        Write(game, ruleset, path);
        return new JsonSavFile().LoadGame(File.ReadAllBytes(path), ruleset,
            RulesParser.ParseRules(ruleset));
    }

    private static void Write(Game game, Ruleset ruleset, string path)
    {
        var serializer = new GameSerializer();
        AtomicFile.Write(path,
            stream => serializer.Write(stream, game, ruleset, new Dictionary<string, string>()));
    }

    /// <summary>
    /// The save text with the named properties removed everywhere, the way an
    /// older build wrote it: a legacy fixture for the migration test.
    /// </summary>
    private static string WithoutProperties(string text, params string[] names)
    {
        using var document = JsonDocument.Parse(text);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            WriteWithout(document.RootElement, writer, names);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteWithout(JsonElement element, Utf8JsonWriter writer, string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            element.WriteTo(writer);
            return;
        }

        writer.WriteStartObject();
        foreach (var property in element.EnumerateObject())
        {
            if (names.Contains(property.Name))
            {
                continue;
            }

            writer.WritePropertyName(property.Name);
            WriteValueWithout(property.Value, writer, names);
        }

        writer.WriteEndObject();
    }

    private static void WriteValueWithout(JsonElement value, Utf8JsonWriter writer, string[] names)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            WriteWithout(value, writer, names);
            return;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStartArray();
            foreach (var item in value.EnumerateArray())
            {
                WriteValueWithout(item, writer, names);
            }

            writer.WriteEndArray();
            return;
        }

        value.WriteTo(writer);
    }

    [Fact]
    public void TheNotice_NamesTheDiscoverersOnlyOnceTheyAreMet()
    {
        var (game, discoverer, other) = SmallBoard();

        Assert.Null(game.PhilosophyDiscoveredNotice(other));

        game.GiveAdvance(PhilosophyOnSmallBoard, discoverer);

        Assert.Equal("Philosophy has been discovered in a faraway land.",
            game.PhilosophyDiscoveredNotice(other));

        DiplomacyFunctions.MakeContact(game, other, discoverer);

        Assert.Equal("The Serpents have discovered Philosophy.",
            game.PhilosophyDiscoveredNotice(other));
        Assert.Null(game.PhilosophyDiscoveredNotice(discoverer));
    }

    /// <summary>Science above any cost a civ at the start of a game can pay.</summary>
    private const int ResearchEnough = 100_000;

    /// <summary>
    /// A fresh shipped-ruleset game with the local civilisation at the research
    /// table: a city to pay for research, and Philosophy not yet known.
    /// </summary>
    private static (Game Game, Ruleset Ruleset, Rules Rules, Civilization Civ,
                        MockPlayer Player, int Philosophy)
        AtTheResearchTable()
    {
        var (game, ruleset, rules) = CleanRoomGameFactory.CreateGame();
        var player = new MockPlayer(game.GetPlayerCiv);
        game.ConnectPlayer(player);
        var civ = game.GetPlayerCiv;

        Assert.Same(civ, game.GetActiveCiv);

        // Research is paid by cities, and the shipped opening has the local
        // civ on the road rather than in a town: settle one first.
        CityActions.BuildCity(civ.Units.First(unit => !unit.Dead), game, "Research Seat");
        Assert.NotEmpty(civ.Cities);

        var philosophy = rules.Advances.First(advance => advance.Name == "Philosophy").Index;
        Assert.False(AdvanceFunctions.HasTech(civ, philosophy));
        Assert.NotEqual(AdvanceGroupAccess.Prohibited,
            GroupAccess(civ, rules.Advances[philosophy].AdvanceGroup));

        return (game, ruleset, rules, civ, player, philosophy);
    }

    /// <summary>
    /// The two free advances, by the engine's own rule: research is paid per
    /// civilisation rather than per advance, so every advance costs the same
    /// and the cheapest two are the earliest in the rules that the civilisation
    /// does not know and is not barred from.
    /// </summary>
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

    // The knowledge array can grow while the advances arrive, so anything past
    // the old length counts as not known before.
    private static List<int> Gained(Civilization civ, bool[] before) =>
        Enumerable.Range(0, civ.Advances.Length)
            .Where(index => civ.Advances[index] && (index >= before.Length || !before[index]))
            .ToList();

    private const int PhilosophyOnSmallBoard = 4;

    private static (MockGame Game, Civilization Discoverer, Civilization Other) SmallBoard()
    {
        var advances = new[]
        {
            SmallAdvance("Alphabet", 0),
            SmallAdvance("Writing", 1, 0),
            SmallAdvance("Literacy", 2, 1),
            SmallAdvance("Bronze Working", 3),
            SmallAdvance("Philosophy", PhilosophyOnSmallBoard, 2, 3),
        };

        var discoverer = new Civilization
        {
            Id = 0,
            Alive = true,
            TribeName = "Serpents",
            Advances = new bool[advances.Length],
            AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch],
        };
        var other = new Civilization
        {
            Id = 1,
            Alive = true,
            TribeName = "Moths",
            Advances = new bool[advances.Length],
            AllowedAdvanceGroups = [AdvanceGroupAccess.CanResearch],
        };

        var game = new MockGame
        {
            // ProductionOrders set empty: granting an advance re-lists what the
            // civilisation can build from it, and this board has nothing to build.
            Rules = new Rules { Advances = advances, ProductionOrders = [] },
            AllCivilizations = [discoverer, other],
            Players = [new MockPlayer(discoverer), new MockPlayer(other)],
        };
        return (game, discoverer, other);
    }

    private static Advance SmallAdvance(string name, int index, int prereq1 = -1, int prereq2 = -1) =>
        new() { Name = name, Index = index, Prereq1 = prereq1, Prereq2 = prereq2, AdvanceGroup = 0 };
}
