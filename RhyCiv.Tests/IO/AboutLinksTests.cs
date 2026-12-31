using System.IO;

namespace RhyCiv.Tests.IO;

/// <summary>
/// The About popup carries the community links crhy/rhYciv#107 asked for: the
/// four links under the build version, and only once. The links arrive through
/// the AboutGame filler substituted into the dialog's %STRING0; the dialog text
/// in Game.txt must not also list them, or the player sees every link twice in
/// the same popup.
/// </summary>
public class AboutLinksTests
{
    [Fact]
    public void TheAboutFillerCarriesTheFourLinksUnderTheVersion()
    {
        var filler = global::RaylibUI.RunGame.Commands.AboutGame.VersionAndLinks;

        var lines = filler.Split('\n');
        Assert.False(string.IsNullOrWhiteSpace(lines[0]),
            "The first line of the filler is the build version; the links go under it.");
        Assert.Contains("rhYciv.org", filler, StringComparison.Ordinal);
        Assert.Contains("rhYciv.com", filler, StringComparison.Ordinal);
        Assert.Contains("Discord: https://discord.gg/wyWN7HrcHX", filler, StringComparison.Ordinal);
        Assert.Contains("Telegram: https://t.me/+JaW5Iy5CTN9hNmRh", filler, StringComparison.Ordinal);

        var versionEnd = filler.IndexOf('\n');
        Assert.True(versionEnd > 0 && filler.IndexOf("rhYciv.org", StringComparison.Ordinal) > versionEnd,
            "The links must sit under the version line, not above it.");
    }

    [Fact]
    public void TheAboutDialogTextDoesNotRepeatTheLinks()
    {
        var gameText = File.ReadAllText(Path.Combine(RepositoryRoot(),
            "RaylibUI", "FOSSart", "Standalone", "Game.txt"));
        var about = AboutSection(gameText);

        foreach (var link in new[] { "rhYciv.org", "rhYciv.com", "discord.gg", "t.me" })
        {
            Assert.DoesNotContain(link, about, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string AboutSection(string gameText)
    {
        // The paragraphs of the @ABOUT section without its property lines and the
        // ^ separators: the text the dialog draws for itself. Parsed the way
        // DialogsExistTests reads sections, so a property is not mistaken for the
        // next dialog.
        var properties = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "title", "width", "button", "options", "default", "listbox", "checkbox", "x", "y" };

        var lines = new List<string>();
        var inSection = false;
        foreach (var line in gameText.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith('@'))
            {
                var name = line[1..].Split('=')[0].Trim();
                if (properties.Contains(name))
                {
                    continue;
                }

                if (inSection)
                {
                    break;
                }

                inSection = name.Equals("ABOUT", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inSection && line != "^")
            {
                lines.Add(line);
            }
        }

        return string.Join("\n", lines);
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