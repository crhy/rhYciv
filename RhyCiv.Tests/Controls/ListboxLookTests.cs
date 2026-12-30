using Raylib_CSharp.Colors;

namespace RhyCiv.Tests.Controls;

/// <summary>
/// The look a list falls back to when it is built without one (rq07 item 4).
/// <para>
/// A <see cref="Model.Controls.ListboxDefinition"/> carries no <c>Type</c> unless
/// the caller sets one, so its <see cref="Model.Controls.ListboxLooks"/> are the
/// defaults -- and the Foreign Ministry's list of civilisations is built exactly
/// that way. Those defaults were the serif face the rest of the interface does not
/// use, and a selection band of raylib's Gray under white text, which measures
/// 3.84:1 and so fails the 4.5:1 the titles and body text are held to. The
/// fallback is now the sans the interface draws with and a band dark enough to
/// read white on. Only the pure colour decision is tested here; the font objects
/// come from raylib and need a GL context the test runner does not have.
/// </para>
/// </summary>
public class ListboxLookTests
{
    /// <summary>WCAG relative luminance of an sRGB colour.</summary>
    private static double Luminance(Color colour)
    {
        static double Channel(int value)
        {
            var c = value / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(colour.R) + 0.7152 * Channel(colour.G) + 0.0722 * Channel(colour.B);
    }

    private static double Contrast(Color front, Color back)
    {
        var lighter = Math.Max(Luminance(front), Luminance(back));
        var darker = Math.Min(Luminance(front), Luminance(back));
        return (lighter + 0.05) / (darker + 0.05);
    }

    [Fact]
    public void SelectedRowTextClearsTheContrastFloor()
    {
        var looks = new Model.Controls.ListboxLooks();

        Assert.True(Contrast(looks.SelectedTextColorFront, looks.SelectedTextBackgroundColor) >= 4.5,
            $"selected row measures {Contrast(looks.SelectedTextColorFront, looks.SelectedTextBackgroundColor):0.00}:1");
    }

    [Fact]
    public void SelectedBandIsNotTheOldGreyThatFailed()
    {
        var looks = new Model.Controls.ListboxLooks();

        // Raylib's Gray is 130,130,130: white on it is 3.84:1, which is what the
        // Foreign Ministry's selected civilisation was drawn with.
        Assert.NotEqual(Color.Gray, looks.SelectedTextBackgroundColor);
        Assert.True(Contrast(Color.White, Color.Gray) < 4.5);
    }

    [Fact]
    public void UnselectedRowTextClearsTheContrastFloor()
    {
        var looks = new Model.Controls.ListboxLooks();

        // The box behind an unselected row is blank by default, so the row text is
        // read against whatever the dialog paints under it -- stone in the compact
        // look. Black on the stone texture's mean colour is what the titles are
        // held to as well.
        Assert.True(Contrast(looks.TextColorFront, new Color(129, 119, 106, 255)) >= 4.5);
    }
}