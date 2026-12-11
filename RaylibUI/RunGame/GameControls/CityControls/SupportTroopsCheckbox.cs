using System.Numerics;
using Model;
using Model.Images;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Rendering;
using Raylib_CSharp.Transformations;
using RaylibUtils;
using RhyCiv.Engine;

namespace RaylibUI.RunGame.GameControls.CityControls;

/// <summary>
/// The per-city "support troops" option (#158) shown in the classic city window.
/// <para>
/// Clicking it flips <see cref="City.SupportTroopsInCity"/> and immediately runs
/// <see cref="CityExtensions.SetUnitSupport"/> again, so the units homed to this
/// city drop onto support (or come back off it) the moment the box is ticked,
/// whatever the government's free-unit budget would otherwise have allowed.
/// </para>
/// </summary>
public class SupportTroopsCheckbox : BaseControl
{
    private const int TextGap = 6;
    private const string LabelText = "Support troops in this city";

    private readonly CityWindow _cityWindow;
    private readonly IImageSource _boxUnchecked;
    private readonly IImageSource _boxChecked;
    private readonly int _boxWidth;
    private readonly int _boxHeight;
    private readonly Rectangle _layoutBox;

    public SupportTroopsCheckbox(CityWindow cityWindow, IImageSource boxUnchecked, IImageSource boxChecked, Rectangle layoutBox)
        : base(cityWindow, eventTransparent: false)
    {
        _cityWindow = cityWindow;
        _boxUnchecked = boxUnchecked;
        _boxChecked = boxChecked;
        _layoutBox = layoutBox;
        var active = cityWindow.MainWindow.ActiveInterface;
        _boxWidth = Images.GetImageWidth(boxChecked, active);
        _boxHeight = Images.GetImageHeight(boxChecked, active);
        Click += (_, _) => Toggle();
    }

    private void Toggle()
    {
        _cityWindow.City.SupportTroopsInCity = !_cityWindow.City.SupportTroopsInCity;

        // Recompute which of the city's own units are on support so the units box
        // and the support count answer the click straight away.
        var government = _cityWindow.CurrentGameScreen.Game.Rules.Governments[_cityWindow.City.Owner.Government];
        _cityWindow.City.SetUnitSupport(government);
        _cityWindow.UpdateProduction();
    }

    public override void OnResize()
    {
        var scale = _cityWindow.Scale;
        Location = new Vector2(
            _cityWindow.LayoutPadding.Left + _layoutBox.X * scale,
            _cityWindow.LayoutPadding.Top + _layoutBox.Y * scale);
        Width = (int)(_layoutBox.Width * scale);
        Height = (int)(_layoutBox.Height * scale);
        base.OnResize();
    }

    public override void Draw(bool pulse)
    {
        if (!Visible)
        {
            return;
        }

        var active = _cityWindow.MainWindow.ActiveInterface;
        var scale = _cityWindow.Scale;

        var box = _cityWindow.City.SupportTroopsInCity ? _boxChecked : _boxUnchecked;
        var texture = TextureCache.GetImage(box);
        if (texture.Width > 0 && texture.Height > 0)
        {
            // The checkbox art is 32 pixels square and the row it sits in is 18
            // tall, so it is fitted to the row instead of drawn at its own size:
            // at its own size it hung over the heading above it and the box below
            // (rq06 item 12). The words take the same size and shadow as the
            // headings beside it rather than a smaller, shadowless one.
            var fit = Math.Min(1f, Bounds.Height / (float)Math.Max(1, _boxHeight));
            var drawWidth = (int)Math.Round(_boxWidth * fit * scale);
            var drawHeight = (int)Math.Round(_boxHeight * fit * scale);
            Graphics.DrawTexturePro(texture,
                new Rectangle(0, 0, texture.Width, texture.Height),
                new Rectangle(Bounds.X, Bounds.Y + (Height - drawHeight) / 2f, drawWidth, drawHeight),
                Vector2.Zero, 0f, Color.White);

            var fontSize = Math.Max(TextRendering.MinimumFittedFontSize,
                (int)Math.Round(active.Look.CityWindowFontSize * scale * 0.78f));
            var textPosition = new Vector2(
                Bounds.X + drawWidth + TextGap * scale,
                Bounds.Y + (Height - fontSize) / 2f);
            TextRendering.DrawWithShadow(active.Look.CityWindowFont, LabelText, textPosition, fontSize, 0f,
                new Color(46, 34, 16, 255), new Color(245, 240, 226, 200), new Vector2(1, 1));
        }

        base.Draw(pulse);
    }
}
