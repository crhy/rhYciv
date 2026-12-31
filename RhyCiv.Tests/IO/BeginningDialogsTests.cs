using Model.Controls;
using Model.Core;
using RhyCiv.Engine.IO;
using RaylibUI;
using Xunit;

namespace RhyCiv.Tests.IO;

/// <summary>
/// The dialogs the #45 screenshots show and the opening flow raises — INIT
/// ("In the Beginning"), FOUNDED and NAMECITY — must render as the large,
/// centred message panel the issue asked for, not the small strip with
/// clumped-to-one-side text they were before ae8ca519. CivDialog renders a
/// dialog as that panel when <c>IsMessageLayout</c> holds: body text present,
/// no choices, no listbox, no text entry, no picture. This walks the real
/// parser chain (PopupBoxReader → DialogElements) over Game.txt and pins the
/// shape those dialogs have to keep, so a copy edit cannot quietly turn one
/// back into a strip or a choice list.
/// </summary>
public class BeginningDialogsTests
{
    // The three dialogs of the beginning: rhY's second #45 screenshot is INIT,
    // the founding popup over the city window is FOUNDED (its "…people look to
    // you to make it prosper" line is in the first screenshot), and the city
    // that follows the opening is NAMECITY.
    private static readonly string[] OpeningDialogs = ["INIT", "FOUNDED", "NAMECITY"];

    private static Dictionary<string, PopupBox> LoadGameText()
    {
        var repository = RepositoryRoot();
        var standalone = Path.Combine(repository, "RaylibUI", "FOSSart", "Standalone");
        Assert.True(Directory.Exists(standalone), $"No standalone art folder at {standalone}");
        return PopupBoxReader.LoadPopupBoxes([standalone], "Game.txt");
    }

    [Fact]
    public void OpeningDialogsParseToLargeCentredMessagePanels()
    {
        var boxes = LoadGameText();

        foreach (var name in OpeningDialogs)
        {
            Assert.True(boxes.TryGetValue(name, out var box),
                $"{name} is not in Game.txt, so the opening shows nothing for it");

            // The shape CivDialog's IsMessageLayout keys on: text, no options,
            // no listbox. A dialog with any of those renders as the small
            // strip instead of the large centred panel #45 asked for.
            var dialog = new DialogElements(box);
            Assert.False(dialog.Compact);
            Assert.NotNull(dialog.Text);
            Assert.NotEmpty(dialog.Text);
            // A bare ^ line is a paragraph spacer: CivDialog renders it as a
            // space between the paragraphs. Any other empty line is a blank
            // in the copy, which is what made the old popups look broken.
            var styles = dialog.LineStyles ?? [];
            for (var i = 0; i < dialog.Text.Count; i++)
            {
                var style = i < styles.Count ? styles[i] : TextStyles.Left;
                if (string.IsNullOrWhiteSpace(dialog.Text[i]))
                {
                    Assert.Equal(TextStyles.LeftOwnLine, style);
                }
            }
            Assert.Null(dialog.Options);
            Assert.Null(dialog.Listbox);
            Assert.Null(dialog.TextBoxes);
        }
    }

    [Fact]
    public void OpeningDialogsHaveAHeaderAndAButton()
    {
        var boxes = LoadGameText();

        foreach (var name in OpeningDialogs)
        {
            var box = boxes[name];
            Assert.False(string.IsNullOrWhiteSpace(box.Title),
                $"{name} has no header, so the popup cannot say what it is");
            Assert.NotNull(box.Button);
            Assert.NotEmpty(box.Button);
            Assert.All(box.Button, b => Assert.False(string.IsNullOrWhiteSpace(b)));
        }
    }

    [Fact]
    public void TwoParagraphOpeningDialogsKeepTheirSecondParagraphAsItsOwnLine()
    {
        var boxes = LoadGameText();

        // INIT and FOUNDED are two paragraphs. ae8ca519 separated them with `^`
        // lines because a blank line between paragraphs was read as the start
        // of an options list: the second paragraph turned into a stray radio
        // button. A blank-line separation would make Options non-null, which
        // the message-panel assertion above would also catch; this pins the
        // paragraph structure itself.
        foreach (var name in new[] { "INIT", "FOUNDED" })
        {
            var box = boxes[name];
            Assert.NotNull(box.LineStyles);
            Assert.Contains(TextStyles.LeftOwnLine, box.LineStyles);
            Assert.Null(box.Options);
        }
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void MessagePanelIsAtLeastTheClassicWidthAndWithinTheScreenCap(int screenWidth, int screenHeight)
    {
        var boxes = LoadGameText();

        // CivDialog.MessagePanelWidth: a third of the window, clamped to a
        // book-like measure. rq02 capped popups at fractions of the screen;
        // ae8ca519 gave message dialogs a panel of their own. Both have to
        // hold for the opening dialogs at the two sizes rhY tested on.
        var panelWidth = Math.Clamp((int)(screenWidth * 0.34f), 420, 620);

        Assert.True(panelWidth <= PopupSizing.MaxWidth(screenWidth),
            "The message panel is wider than the popup cap of the screen");

        foreach (var name in OpeningDialogs)
        {
            var box = boxes[name];
            Assert.NotNull(box.Width);
            Assert.True(panelWidth >= box.Width,
                $"{name} was designed for a {box.Width}px dialog; the message panel " +
                $"of {panelWidth}px at {screenWidth}x{screenHeight} is narrower than its copy");
        }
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