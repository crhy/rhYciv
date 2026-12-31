namespace RhyCiv.Tests.IO;

/// <summary>
/// Issue #68 asks the project to carry its community links (Discord and
/// Telegram) outside the game, and the About dialog in Game.txt is where the
/// links live in-game. If the README and the website drift away from the
/// invites the About dialog names, players get a different room depending on
/// where they looked, and nothing else notices.
/// </summary>
public class CommunityLinksTests
{
    [Fact]
    public void ReadmeAndWebsitePointAtTheInvitesTheGameAboutDialogNames()
    {
        var repository = RepositoryRoot();
        var about = File.ReadAllLines(Path.Combine(repository,
            "RaylibUI", "FOSSart", "Standalone", "Game.txt"));

        var discord = AboutLink(about, "Discord");
        var telegram = AboutLink(about, "Telegram");

        Assert.False(string.IsNullOrWhiteSpace(discord));
        Assert.False(string.IsNullOrWhiteSpace(telegram));

        var readme = File.ReadAllText(Path.Combine(repository, "README.md"));
        Assert.Contains($"https://{discord}", readme);
        Assert.Contains($"https://{telegram}", readme);

        var site = File.ReadAllText(Path.Combine(repository, "website", "index.html"));
        Assert.Contains($"https://{discord}", site);
        Assert.Contains($"https://{telegram}", site);
    }

    private static string AboutLink(IEnumerable<string> lines, string name)
    {
        // The About block writes each link as "^Name: value", e.g. "^Discord: discord.gg/wyWN7HrcHX".
        var prefix = $"^{name}: ";
        foreach (var line in lines)
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                return line[prefix.Length..].Trim();
            }
        }

        return string.Empty;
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