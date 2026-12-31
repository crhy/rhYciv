using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using Model.Controls;
using RaylibUI.BasicTypes;
using RaylibUI.BasicTypes.Controls;
using RaylibUtils;

namespace RaylibUI.RunGame.GameControls.CityControls;

public class ImprovementsBox : Listbox
{
    private readonly CityWindow _cityWindow;
    private float _oldScale = 0f;

    public ImprovementsBox(CityWindow cityWindow) : base(cityWindow)
    {
        _cityWindow = cityWindow;
        ItemSelected += SellSelectedImprovement;
    }

    public override void OnResize()
    {
        if (_oldScale != _cityWindow.Scale)
        {
            Definition = MakeListbox(_cityWindow);
            _oldScale = _cityWindow.Scale;
        }

        var pos = _cityWindow.CityWindowProps.Improvements.Box;
        Location = new(_cityWindow.LayoutPadding.Left + pos.X * _cityWindow.Scale,
            _cityWindow.LayoutPadding.Top + pos.Y * _cityWindow.Scale);
        Width = (int)(pos.Width * _cityWindow.Scale + ScrollBar.ScrollbarDimDefault);
        Height = (int)(pos.Height * _cityWindow.Scale);

        base.OnResize();
    }

    static ListboxDefinition MakeListbox(CityWindow cityWindow)
    {
        var active = cityWindow.MainWindow.ActiveInterface;
        var improvements = cityWindow.City.Improvements;
        var properties = cityWindow.CityWindowProps.Improvements;
        var firstWonderIndex = cityWindow.CurrentGameScreen.Game.Rules.FirstWonderIndex;

        List<ListboxGroup> groups = new();
        foreach (var improvement in improvements)
        {
            var icon = improvement.Icon ?? active.GetImprovementImage(improvement, firstWonderIndex)!;
            var iconScale = 0.5f * cityWindow.Scale;
            var iconWidth = Images.GetImageWidth(icon, active, iconScale);

            var group = new ListboxGroup()
            {
                Elements = [new ListboxGroupElement { Icon = icon, ScaleIcon = iconScale, Xoffset = (int)(3 * cityWindow.Scale) },
                            new ListboxGroupElement { Text = improvement.Name, Xoffset = iconWidth + (int)(8 * cityWindow.Scale) },
                            // The painted gold medallion fitted to the row's own band,
                            // not the 14-pixel flat yellow ellipse of the ICONS sheet
                            // (#198). FitIconToCell rather than a multiplier tuned to
                            // one source resolution, as ListboxGroupElement describes.
                            new ListboxGroupElement { Icon = active.ResourceImages.First(i => i.Name == "Gold").LargeImage,
                                                      Width = (int)(12 * cityWindow.Scale), Height = (int)(12 * cityWindow.Scale),
                                                      FitIconToCell = true, Xoffset = (int)(149 * cityWindow.Scale) }],
                Height = (int)(12 * cityWindow.Scale)
            };
            groups.Add(group);
        }

        // An empty box said nothing about whether the city had nothing standing in
        // it or the list had failed to load, so it now says so (rq06 item 14).
        if (groups.Count == 0)
        {
            groups.Add(new ListboxGroup
            {
                Elements = [new ListboxGroupElement { Text = Labels.For(LabelIndex.None), Xoffset = 0 }],
                Height = (int)(12 * cityWindow.Scale)
            });
        }

        return new ListboxDefinition()
        {
            Rows = properties.Rows,
            Selectable = false,
            Looks = new ListboxLooks()
            {
                Font = active.Look.CityWindowFont,
                FontSize = Math.Max(10, (int)Math.Round(active.Look.CityWindowFontSize * cityWindow.Scale * 0.72f)),
                TextColorFront = properties.LabelColor,
                TextColorShadow = properties.LabelColorShadow,
                TextShadowOffset = properties.ShadowOffset
            },
            Groups = groups
        };
    }

    private void SellSelectedImprovement(object? sender, ListboxSelectionEventArgs args)
    {
        var city = _cityWindow.City;
        var screen = _cityWindow.CurrentGameScreen;
        var active = _cityWindow.MainWindow.ActiveInterface;
        var improvement = city.Improvements[args.Index];

        if (city.ImprovementSold)
        {
            screen.ShowPopup("ALREADYSOLD");
        }
        else if (city.Improvements[args.Index].Type == 1)   // Can't sell palace
        {
            var improvementImage = improvement.Icon ?? active.GetImprovementImage(improvement, screen.Game.Rules.FirstWonderIndex)!;
            screen.ShowPopup("CANTHOCKTHIS", dialogImage: new([improvementImage]));
        }
        else
        {
            var improvementImage = improvement.Icon ?? active.GetImprovementImage(improvement, screen.Game.Rules.FirstWonderIndex)!;
            screen.ShowPopup("HOCKTHIS",
                handleButtonClick: (button, i, arg3, arg4) =>
                {
                    if (i == 0 && button == Labels.Ok)
                    {
                        if (city.SellImprovement(improvement))
                        {
                            city.Owner.Money += improvement.GetSaleValue(screen.Game.Rules);
                            Definition = MakeListbox(_cityWindow);
                            OnResize();
                        }
                    }
                },
                dialogImage: new([improvementImage]),
                replaceStrings: [improvement.Name],
                replaceNumbers: [improvement.GetSaleValue(screen.Game.Rules)]);
        }
    }
}
