using Model.Interface;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Fonts;
using System.Numerics;

namespace Model.Controls;

public class ListboxLooks
{
    public Color BoxBackgroundColor { get; set; } = Color.Blank;
    public Color BoxLineColor { get; set; } = Color.Blank;

    /// <summary>
    /// Row text face. This was Times New Roman, and a list built without a
    /// <see cref="ListboxDefinition.Type"/> or an explicit <see cref="Looks"/>
    /// kept it -- so the Foreign Ministry's list of civilisations, the Go To list
    /// and the pillage list came out serif in the middle of a sans interface.
    /// The fallback is now the face the interface itself draws with (#rq07).
    /// </summary>
    public Font Font { get; set; } = Fonts.Arial;

    /// <summary>
    /// Row text size. This was 12, set when the interface was laid out against a
    /// much smaller window, and it is what made the city names in the Go To dialog
    /// unreadable. Rows size themselves from their label's preferred height, so
    /// raising it grows the row rather than clipping the text. 18 was still being
    /// reported as hard to read at 1080p in 0.1.5.
    /// </summary>
    public int FontSize { get; set; } = 22;
    public Color TextColorFront { get; set; } = Color.Black;
    public Color TextColorShadow { get; set; } = Color.Blank;
    public Vector2 TextShadowOffset { get; set; } = Vector2.Zero;

    public Font SelectedTextFont { get; set; } = Fonts.Arial;

    /// <summary>
    /// The band behind the selected row. Raylib's Gray is 130,130,130, against
    /// which white text measures 3.84:1 -- under the 4.5:1 the rest of the
    /// interface is held to, and the Foreign Ministry's selected civilisation was
    /// the worst-read line on the screen. 107,107,107 is the band the research and
    /// production lists already use, and gives white 5.33:1.
    /// </summary>
    public Color SelectedTextBackgroundColor { get; set; } = new Color(107, 107, 107, 255);
    public Color SelectedTextColorFront { get; set; } = Color.White;
    public Color SelectedTextColorShadow { get; set; } = Color.Black;
    public Vector2 SelectedTextShadowOffset { get; set; } = new(1, 1);
}
