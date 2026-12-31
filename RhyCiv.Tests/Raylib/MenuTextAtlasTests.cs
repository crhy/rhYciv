using RaylibUI;

namespace RhyCiv.Tests.RaylibUI;

/// <summary>
/// The menu text of #33 is drawn from a glyph atlas at least as large as the
/// legible size it is drawn at, so bilinear filters it down cleanly instead of
/// stretching a small atlas up. <para>
/// The looks ask for fourteen-point menu text (UI.Compact, UI.CompatAlternate);
/// the f232 clamp raises it to the legibility floor, and the chrome faces are
/// baked through <see cref="FontPlan"/> at the size the body copy uses
/// (Helpers.LoadFonts: Arial at 20, bold at 34, Tnr at 22). These tests pin that
/// relationship: if a bake ever shrinks below the size drawn on its face, the
/// menu goes back to sampling an under-sized atlas. Only the pure decisions are
/// tested; the raylib LoadEx/Draw paths need a GL context.
/// </para>
/// </summary>
public class MenuTextAtlasTests
{
    [Theory]
    [InlineData(14, 16)]  // the shipped looks' menu size, raised to the floor
    [InlineData(16, 16)]
    [InlineData(20, 20)]
    public void MenuSizeIsClampedToTheLegibilityFloor(int asked, int expected)
    {
        Assert.Equal(expected, TextRendering.LegibleUiFontSize(asked));
    }

    [Fact]
    public void EveryChromeFaceAtlasCoversTheSizesDrawnOnIt()
    {
        var arialAtlas = FontPlan.AtlasSizeFor(20);    // body, menu, labels, buttons
        var boldAtlas = FontPlan.AtlasSizeFor(34);     // headings
        var tnrAtlas = FontPlan.AtlasSizeFor(22);      // Civilopedia body

        Assert.True(arialAtlas >= TextRendering.LegibleUiFontSize(14),
            $"menu text drawn at {TextRendering.LegibleUiFontSize(14)} would sample an atlas baked at {arialAtlas}");
        Assert.True(arialAtlas >= TextRendering.LegibleUiFontSize(18),
            $"labels and buttons drawn at 18 would sample an atlas baked at {arialAtlas}");
        Assert.True(boldAtlas >= TextRendering.LegibleUiFontSize(28),
            $"headings drawn at 28 would sample an atlas baked at {boldAtlas}");
        Assert.True(boldAtlas >= 34,
            $"large headings drawn at 34 would sample an atlas baked at {boldAtlas}");
        Assert.True(tnrAtlas >= TextRendering.LegibleUiFontSize(22),
            $"Civilopedia text drawn at 22 would sample an atlas baked at {tnrAtlas}");
    }
}