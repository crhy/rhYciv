using System.Numerics;
using RhyCiv.Engine;
using Model;
using Model.Core.Cities;
using Raylib_CSharp.Colors;
using Raylib_CSharp.Rendering;
using Raylib_CSharp.Textures;
using Raylib_CSharp.Transformations;

namespace RaylibUI.RunGame.GameControls.CityControls;

public class FoodStorageBox : BaseControl
{
    /// <summary>
    /// How far below the panel's top edge the first row of grain sits, at the
    /// window's own scale. The granary heading is kept above it.
    /// </summary>
    public static int FirstGrainRowOffset(float scale) => (int)(15 * scale) + 3;

    private readonly CityWindow _cityWindow;
    private readonly Color _pen1, _pen2;
    private readonly Texture2D _foodIcon;
    private readonly IUserInterface _active;
    private readonly City _city;
    private float _iconWidth, _iconHeight;
    private readonly int _boxRows;
    private readonly Rectangle _panelBounds;
    private float IconScale => ResourceIconScale.ToHeight(_foodIcon,
        ResourceIconScale.LargeLogicalSize * Math.Min(_cityWindow.Scale, 1.25f));

    public FoodStorageBox(CityWindow cityWindow) : base(cityWindow, true)
    {
        _cityWindow = cityWindow;
        _city = _cityWindow.City;
        _active = cityWindow.MainWindow.ActiveInterface;
        _panelBounds = _cityWindow.CityWindowProps.FoodStorage;
        _pen1 = new Color(75, 155, 35, 255);
        _pen2 = new Color(0, 51, 0, 255);
        _foodIcon = TextureCache.GetImage(_active.ResourceImages
            .First(r => r.Name == "Food")
            .LargeImage);
        _boxRows = cityWindow.CurrentGameScreen.Game.Rules.Cosmic.RowsFoodBox;
    }

    public override void OnResize()
    {
        Location = new(_cityWindow.LayoutPadding.Left + _panelBounds.X * _cityWindow.Scale, 
            _cityWindow.LayoutPadding.Top + _panelBounds.Y * _cityWindow.Scale);
        Width = (int)(_panelBounds.Width * _cityWindow.Scale);
        Height = (int)(_panelBounds.Height * _cityWindow.Scale);
        base.OnResize();

        _iconWidth = _foodIcon.Width * IconScale;
        _iconHeight = _foodIcon.Height * IconScale;
    }

    public override void Draw(bool pulse)
    {
        base.Draw(pulse);

        //Graphics.DrawRectangleLinesEx(Bounds, 1f, Color.Yellow);

        var foodPerRow = _city.Size + 1;
        var wheat_spacing = _city.Size switch
        {
            int n when (n <= 9) => 17,
            int n when (n == 10) => 16,
            int n when (n == 11) => 13,
            int n when (n == 12) => 12,
            int n when (n == 13) => 11,
            int n when (n == 14) => 10,
            int n when (n == 15 || n == 16) => 9,
            int n when (n == 17) => 8,
            int n when (n >= 18 && n <= 20) => 7,
            int n when (n == 21 || n == 22) => 6,
            int n when (n >= 23 && n <= 26) => 5,
            int n when (n >= 27 && n <= 33) => 4,
            int n when (n >= 34 && n <= 40) => 3,
            int n when (n >= 41 && n <= 80) => 2,
            int n when (n >= 81) => 1,
            _ => 17,
        };
        wheat_spacing = (int)(wheat_spacing * _cityWindow.Scale);
        var boxWidth = _city.Size * wheat_spacing + _iconWidth + 7 * _cityWindow.Scale;

        // The window's food storage panel is the frame now; this box used to draw a
        // second one of its own inside it, sized to the city rather than the panel.
        var posX = Bounds.X + Width / 2f - boxWidth / 2f;

        // Draw wheat icons
        var foodStore = _city.FoodInStorage;
        int count = 0;
        posX += 3 * _cityWindow.Scale;
        for (int row = 0; row < _boxRows && count < foodStore; row++)
        {
            for (int col = 0; col < foodPerRow && count < foodStore; col++)
            {
                Graphics.DrawTextureEx(_foodIcon,
                    new Vector2((int)posX + wheat_spacing * col,
                        Bounds.Y + FirstGrainRowOffset(_cityWindow.Scale) + _iconHeight * row),
                    0f, IconScale, Color.White);
                count++;
            }
        }

        // 3rd horizontal line (granary effect)
        var storage = _city.GetFoodStorage();
        if (storage > 0)
        {
            var lineWidth = boxWidth - 10 * _cityWindow.Scale;
            var startingX = posX + 2 * _cityWindow.Scale;
            var startingY = Bounds.Y + 87 * _cityWindow.Scale;
            Graphics.DrawLineEx(new Vector2(startingX, startingY), new Vector2(startingX + lineWidth, startingY), 1f, _pen1);
        }
    }
}
