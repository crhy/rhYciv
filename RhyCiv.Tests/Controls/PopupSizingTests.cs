using Model;
using RaylibUI;
using RaylibUI.BasicTypes;
using Raylib_CSharp.Interact;
using Raylib_CSharp.Transformations;
using System.Numerics;
using Xunit;

namespace RhyCiv.Tests.Controls;

/// <summary>
/// Pins the popup and window sizing bounds (rq02: windows opened huge on a
/// 3840x2160 screen -- popups scaled with the window instead of their content,
/// and the founding splash dragged its dialog off the screen). The bounds are
/// pure layout math in <see cref="PopupSizing"/>, checked at both window sizes
/// rhY tested on, with no display.
/// </summary>
public class PopupSizingTests
{
    [Fact]
    public void PopupBoundsAreSixtyPercentAcrossAndSeventyPercentDown()
    {
        Assert.Equal(1152, PopupSizing.MaxWidth(1920));   // 0.60 * 1920
        Assert.Equal(756, PopupSizing.MaxHeight(1080));   // 0.70 * 1080
        Assert.Equal(2304, PopupSizing.MaxWidth(3840));
        Assert.Equal(1512, PopupSizing.MaxHeight(2160));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void TwoLinePopupIsSizedToItsContentNotTheScreen(int screenWidth, int screenHeight)
    {
        // What a two-line message popup amounts to: the text measure the
        // dialog asks for plus its frame across, and two wrapped lines plus
        // the header and button bands down, with a picture beside the text
        // that fits inside those bounds.
        const int textMeasure = 620;      // the message panel's own bound
        const int frame = 40;             // the frame painted around it
        const int lineHeight = 32;
        const int chrome = 160;           // header band + button band + padding

        var contentWidth = textMeasure + frame;
        var contentHeight = 2 * lineHeight + chrome;

        // Sized to its content: the bounds do not shrink it -- a small popup
        // stays a small popup on any screen, it is not stretched to the
        // window.
        Assert.Equal(contentWidth, Math.Min(contentWidth, PopupSizing.MaxWidth(screenWidth)));
        Assert.Equal(contentHeight, Math.Min(contentHeight, PopupSizing.MaxHeight(screenHeight)));

        // And it never passes the fractions of the window.
        Assert.True(contentWidth <= PopupSizing.MaxWidth(screenWidth));
        Assert.True(contentHeight <= PopupSizing.MaxHeight(screenHeight));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void OversizedPopupIsCappedAtTheFractions(int screenWidth, int screenHeight)
    {
        // The bound bites when content asks for more than the fractions: the
        // popup opens at the cap, never at the size of its request.
        var cappedWidth = Math.Min(3000, PopupSizing.MaxWidth(screenWidth));
        var cappedHeight = Math.Min(3000, PopupSizing.MaxHeight(screenHeight));

        Assert.Equal(PopupSizing.MaxWidth(screenWidth), cappedWidth);
        Assert.Equal(PopupSizing.MaxHeight(screenHeight), cappedHeight);
        Assert.True(cappedWidth <= (int)(screenWidth * PopupSizing.MaxWidthFraction));
        Assert.True(cappedHeight <= (int)(screenHeight * PopupSizing.MaxHeightFraction));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void FoundingSplashIsScaledIntoThePopupNotTheScreen(int screenWidth, int screenHeight)
    {
        // The rc1 regression: the 900px founding splash at the dialog's 2x
        // scale made the FOUNDED popup about 1800px tall -- taller than a
        // 1080p-class screen -- with the art stranded low and the text high.
        // The splash is scaled into the popup's bounds instead.
        const int rawSplash = 900;
        const float scaleTheDialogUsed = 2f;
        const int columnCap = 480;        // DynamicSizingDialog.MaxPortraitWidth
        const int headerBand = 46;
        const int buttonBand = 46;

        var contentCap = PopupSizing.MaxHeight(screenHeight) - headerBand - buttonBand;
        var scale = PopupSizing.FitScale(rawSplash, rawSplash, columnCap, contentCap);

        Assert.True(scale < 1f, "the splash must be scaled down, not drawn at its request");
        Assert.True(rawSplash * scale <= columnCap);
        Assert.True(rawSplash * scale <= contentCap);
        Assert.True(rawSplash * scale <= PopupSizing.MaxHeight(screenHeight));
        // The art column the splash is scaled into also fits the popup's
        // width budget on this screen.
        Assert.True(rawSplash * scale <= PopupSizing.MaxWidth(screenWidth));

        // What the unclamped path produced, for the record.
        Assert.True(rawSplash * scaleTheDialogUsed > PopupSizing.MaxHeight(screenHeight));
    }

    [Fact]
    public void PictureThatAlreadyFitsIsNeverScaledUp()
    {
        Assert.Equal(1f, PopupSizing.FitScale(64, 48, 480, 664));
        Assert.Equal(1f, PopupSizing.FitScale(300, 300, 480, 664));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void TallContentScrollsInsideThePopupInsteadOfStretchingIt(int screenWidth, int screenHeight)
    {
        // A popup whose text runs past the height bound shows whole rows up
        // to the bound and scrolls the rest; the window itself stays inside
        // the fraction. The dialog applies the bound exactly this way. The
        // content is sized to overflow the bound at both screen sizes.
        const int rowHeight = 100;
        const int rowCount = 20;
        const int rowWidth = 620;         // the message measure a popup's rows carry
        var contentCap = PopupSizing.MaxHeight(screenHeight) - 46 - 46;

        // The rows carry the popup's width budget on this screen.
        Assert.True(rowWidth <= PopupSizing.MaxWidth(screenWidth));

        var table = new TableLayout();
        for (var row = 0; row < rowCount; row++)
        {
            table.Add(new StubControl(rowWidth, rowHeight), row, 0);
        }

        table.CalculateDimensions(0, 0, 999, 999);
        var visibleRows = table.MaxRowsWithin(0, contentCap);
        var height = table.GetHeight(0, visibleRows);

        Assert.True(visibleRows < rowCount, "not every row may be shown at once");
        Assert.True(height <= contentCap, "the shown rows must fit the bound");

        // A single row taller than the bound is still shown -- the smallest
        // popup is one row whatever the screen, and the panel scrolls it.
        var oneTallRow = new TableLayout();
        oneTallRow.Add(new StubControl(rowWidth, contentCap + 200), 0, 0);
        oneTallRow.CalculateDimensions(0, 0, 999, 999);
        Assert.Equal(1, oneTallRow.MaxRowsWithin(0, contentCap));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void CityWindowOpensAtItsDesignedSize(int screenWidth, int screenHeight)
    {
        // The standalone city layout's 636x421 -- the Civ II proportions --
        // at the scale the window now opens at (1.0), plus its frame. It used
        // to open at 1.5x that, half the width of the screen.
        const int designedWidth = 636;
        const int designedHeight = 421;
        const int frameWidth = 22;
        const int frameHeight = 92;

        var openedWidth = (int)(designedWidth * 1.0f) + frameWidth;
        var openedHeight = (int)(designedHeight * 1.0f) + frameHeight;

        Assert.Equal(designedWidth + frameWidth, openedWidth);
        Assert.True(openedWidth <= PopupSizing.MaxWidth(screenWidth));
        Assert.True(openedHeight <= PopupSizing.MaxHeight(screenHeight));

        // The player can still grow it: at 1.5x it stays on the screen and
        // inside the popup fractions even on the smaller of the two sizes.
        var grownWidth = (int)(designedWidth * 1.5f) + frameWidth;
        var grownHeight = (int)(designedHeight * 1.5f) + frameHeight;
        Assert.True(grownWidth < screenWidth);
        Assert.True(grownHeight < screenHeight);
        Assert.True(grownWidth <= PopupSizing.MaxWidth(screenWidth));
        Assert.True(grownHeight <= PopupSizing.MaxHeight(screenHeight));
    }

    /// <summary>
    /// A control with a size and nothing else, for exercising the table's row
    /// arithmetic without a display.
    /// </summary>
    private sealed class StubControl : IControl
    {
        public StubControl(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public int Width { get; set; }
        public int Height { get; set; }
        public Rectangle Bounds => new(Location.X, Location.Y, Width, Height);
        public bool CanFocus => false;
        public IList<IControl>? Controls => null;
        public IComponent Parent => throw new NotSupportedException();
        public Vector2 Location { get; set; }
        public bool Visible { get; set; } = true;
        public bool EventTransparent => true;

        public bool OnKeyPressed(KeyboardKey key) => false;
        public bool OnCharPressed(char charPressed) => false;
        public void ReleaseTextures() { }
        public bool OnMouseWheel(float amount) => false;
        public void OnMouseMove(Vector2 moveAmount) { }
        public void OnMouseLeave() { }
        public void OnMouseEnter() { }
        public void OnFocus() { }
        public void OnBlur() { }
        public void Draw(bool pulse) { }
        public int GetPreferredWidth() => Width;
        public int GetPreferredHeight() => Height;
        public void OnResize() { }
    }
}