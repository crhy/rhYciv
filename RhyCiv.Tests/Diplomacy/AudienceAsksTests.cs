using System.Text.RegularExpressions;

namespace RhyCiv.Tests.Diplomacy;

/// <summary>
/// The two asks the parley carries that the original has and this screen did not:
/// exchange knowledge, and share world maps (#201, and #179 before it).
/// <para>
/// The trades themselves are pinned in <see cref="DiplomacyTests"/>. What is pinned
/// here is the audience's own half of each ask -- that a court the engine would
/// refuse is told so, in words, instead of the trade happening anyway and the
/// player being left to guess. A refusal with no reason is indistinguishable from
/// the offer having silently failed, which is how the Diplomat shipped doing
/// nothing for two releases.
/// </para>
/// <para>
/// The audience is not instantiable headless (its constructor needs a live host),
/// so the wiring is walked from the source, as the dialog guard does.
/// </para>
/// </summary>
public class AudienceAsksTests
{
    /// <summary>
    /// The knowledge exchange is the trade the player raises, so the court's own
    /// answer decides it. An icy court refuses, and is told it refused.
    /// </summary>
    [Fact]
    public void AKnowledgeExchangeIsGatedByTheCourtAndARefusalIsShown()
    {
        var body = AudienceMethod("ExchangeKnowledge");

        Assert.Contains("DiplomacyFunctions.WouldAccept", body);
        Assert.Contains("DiplomacyFunctions.Proposal.ExchangeKnowledge", body);

        var refused = RefusalDialogIn(body);
        Assert.True(refused.Length > 0,
            "The knowledge exchange trades whatever the court's answer allows, so the " +
            "player must be shown a refusal when it is declined; without one the offer " +
            "looks like it did nothing.");
        AssertDefined(refused);
    }

    /// <summary>
    /// The map trade is gated the same way, so the two asks behave alike and a cold
    /// court turns both down with a sentence rather than in silence.
    /// </summary>
    [Fact]
    public void AWorldMapShareIsGatedByTheCourtAndARefusalIsShown()
    {
        var body = AudienceMethod("ShareMaps");

        Assert.Contains("DiplomacyFunctions.WouldAccept", body);
        Assert.Contains("DiplomacyFunctions.Proposal.ShareWorldMaps", body);

        var refused = RefusalDialogIn(body);
        Assert.True(refused.Length > 0,
            "The map trade must be shown as declined when the court refuses it.");
        AssertDefined(refused);
    }

    /// <summary>
    /// Both asks are offered in the audience, and only where each side would gain --
    /// the condition Civ II's "have a proposal to make" list carries for them.
    /// </summary>
    [Fact]
    public void TheAudienceOffersBothAsks()
    {
        var source = Source();

        Assert.Matches(new Regex(@"ExchangeKnowledgeButton"), source);
        Assert.Matches(new Regex(@"WorldMapsButton"), source);
        Assert.Contains("DiplomacyFunctions.ExchangeKnowledge(game, us, other)", source);
        Assert.Contains("DiplomacyFunctions.ShareWorldMaps(game, us, other)", source);
    }

    private static string Source() => File.ReadAllText(Path.Combine(RepositoryRoot(),
        "RaylibUI", "RunGame", "Commands", "Diplomacy.cs"));

    /// <summary>
    /// The body of one of the audience's handlers, from its signature to the closing
    /// brace of the method.
    /// </summary>
    private static string AudienceMethod(string name)
    {
        var source = Source();
        var start = source.IndexOf($"private void {name}(Civilization other)",
            StringComparison.Ordinal);
        Assert.True(start >= 0, $"The audience has no {name} handler to ask about.");

        var open = source.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{')
            {
                depth++;
            }
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[(open + 1)..i];
                }
            }
        }

        throw new InvalidOperationException($"{name} has no closing brace.");
    }

    private static string RefusalDialogIn(string body)
    {
        var match = new Regex(@"Step\(\s*""([A-Z0-9_]*REFUSED)""").Match(body);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static void AssertDefined(string dialog)
    {
        var defined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(Path.Combine(RepositoryRoot(),
            "RaylibUI", "FOSSart", "Standalone", "Game.txt")))
        {
            if (line.StartsWith('@'))
            {
                defined.Add(line[1..].Split('=')[0].Trim());
            }
        }

        Assert.True(defined.Contains(dialog),
            $"{dialog} is asked for by the parley and is not in Game.txt, so nothing " +
            "would be shown and the refusal would never be seen.");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "rhYciv.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}