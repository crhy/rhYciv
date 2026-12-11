using RhyCiv.Engine.IO;
using RaylibUI.RunGame.Commands;

namespace RhyCiv.Tests.IO;

/// <summary>
/// Game &gt; Quit has to offer a way out, and Ok has to take it.
/// <para>
/// The dialog asked rhY to confirm leaving the game, showed no choices and an
/// empty picture box, and Ok did nothing at all: the parser read the '@options'
/// line as the start of a new section, so the dialog's choices were cut off
/// before it ever saw them, the answer Ok carried was not one the quit command
/// recognised, and the click fell through without quitting or returning to the
/// menu. These tests pin the definition the quit command reads and the answer it
/// acts on, so the button can never be a silent no-op again.
/// </para>
/// </summary>
public class ReallyQuitPopupTests
{
    [Fact]
    public void ReallyQuitOffersTheTwoQuitChoicesWithTheDesktopPreselected()
    {
        var standalone = Path.Combine(RepositoryRoot(), "RaylibUI", "FOSSart", "Standalone");
        var boxes = PopupBoxReader.LoadPopupBoxes([standalone], "Game.txt");

        Assert.True(boxes.TryGetValue("REALLYQUIT", out var box),
            "REALLYQUIT is not defined in Game.txt, so the Quit command shows nothing.");
        Assert.NotNull(box!.Options);
        Assert.Equal(["Quit to the main menu", "Quit to the desktop"], box.Options!);

        // The desktop choice is preselected, so pressing Ok quits without the
        // player first having to pick anything.
        Assert.Equal(1, box.Default);
    }

    [Fact]
    public void OkAlwaysLeavesTheGameOrReturnsToTheMenuAndNeverDoesNothing()
    {
        // The two choices the dialog offers, in the order Game.txt lists them.
        Assert.Equal(QuitChoice.MainMenu, Quit.ChoiceFor(0));
        Assert.Equal(QuitChoice.Desktop, Quit.ChoiceFor(1));

        // No option chosen -- no options panel, or a definition that lost its
        // options -- still leaves the game rather than doing nothing.
        Assert.Equal(QuitChoice.Desktop, Quit.ChoiceFor(-1));
        Assert.Equal(QuitChoice.Desktop, Quit.ChoiceFor(7));
    }

    [Fact]
    public void OkConfirmsEvenWhenTheRulesetNamesItAnotherWay()
    {
        // The dialog's buttons are the ruleset's own text, and a ruleset's
        // labels.txt renames Labels.Ok. Comparing the clicked text with
        // Labels.Ok exactly then lets a differently-named Ok fall through --
        // the popup closes and the game carries on, which reads as Quit doing
        // nothing (rhY's rc2 report). This dialog offers Ok and Cancel and
        // nothing else, so anything that is not Cancel is Ok.
        var ok = Labels.Ok;
        var cancel = Labels.Cancel;
        try
        {
            Labels.Ok = "OK";
            Assert.True(Quit.Confirms("Ok"));
            Assert.False(Quit.Confirms("Cancel"));

            Labels.Ok = "Okay";
            Labels.Cancel = "Abort";
            Assert.True(Quit.Confirms("Ok"));
            Assert.False(Quit.Confirms("Cancel"));
            Assert.False(Quit.Confirms("Abort"));
        }
        finally
        {
            Labels.Ok = ok;
            Labels.Cancel = cancel;
        }

        // The bundled text: Ok confirms, Cancel does not.
        Assert.True(Quit.Confirms("Ok"));
        Assert.False(Quit.Confirms("Cancel"));
    }

    internal static string RepositoryRoot()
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

/// <summary>
/// Every dialog in Game.txt that declares choices has those choices after
/// parsing.
/// <para>
/// '@options' and '@checkbox' are bare '@NAME' lines with no '=', so a parser
/// that reads every bare '@NAME' line as a new section cuts a dialog off right
/// before its choices: the dialog is drawn with none, and whatever the code
/// built on the player's pick never runs. The quit dialog shipped that way --
/// no choices, Ok did nothing -- and the same fault silently empties every
/// other choice dialog in the game. The file is walked here the way it is meant
/// to be read, independently of the parser, and every dialog's declared choices
/// are compared with what the parser actually produced.
/// </para>
/// </summary>
public class GameTxtChoiceDialogTests
{
    private static readonly HashSet<string> Directives = new(StringComparer.Ordinal) { "options", "checkbox" };

    [Fact]
    public void EveryDialogThatDeclaresOptionsKeepsThem()
    {
        var standalone = Path.Combine(ReallyQuitPopupTests.RepositoryRoot(), "RaylibUI", "FOSSart", "Standalone");
        var gameText = Path.Combine(standalone, "Game.txt");
        var boxes = PopupBoxReader.LoadPopupBoxes([standalone], "Game.txt");

        // Walk the file: a bare @NAME line that is neither a keyed property nor
        // one of the section's own directives opens a new section.
        var declaredOptions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var declaredCheckbox = new HashSet<string>(StringComparer.Ordinal);
        string? section = null;
        List<string>? collecting = null;

        foreach (var raw in File.ReadLines(gameText))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith('@'))
            {
                var name = line[1..].Split('=')[0].Trim();
                if (!line.Contains('=') && !Directives.Contains(name))
                {
                    section = name;
                    collecting = null;
                    continue;
                }

                if (section == null)
                {
                    continue;
                }

                if (name == "options")
                {
                    collecting = new List<string>();
                    declaredOptions[section] = collecting;
                }
                else if (name == "checkbox")
                {
                    declaredCheckbox.Add(section);
                    collecting = null;
                }
            }
            else if (collecting != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    collecting = null;
                }
                else
                {
                    collecting.Add(line.Trim());
                }
            }
        }

        Assert.NotEmpty(declaredOptions);

        var problems = new List<string>();
        foreach (var (name, expected) in declaredOptions)
        {
            if (!boxes.TryGetValue(name, out var box))
            {
                problems.Add($"{name}: the dialog is missing from the parsed text");
                continue;
            }

            Assert.NotEmpty(expected);
            if (box.Options is null || !box.Options.SequenceEqual(expected))
            {
                var parsed = box.Options is null
                    ? "no options"
                    : "[" + string.Join(", ", box.Options) + "]";
                problems.Add($"{name}: declared [{string.Join(", ", expected)}] but parsed {parsed}");
            }
        }

        foreach (var name in declaredCheckbox)
        {
            if (boxes.TryGetValue(name, out var box) && !box.Checkbox)
            {
                problems.Add($"{name}: declares @checkbox but parsed without it");
            }
        }

        Assert.True(problems.Count == 0,
            "These dialogs declare choices that the parser drops:\n  " + string.Join("\n  ", problems));
    }
}