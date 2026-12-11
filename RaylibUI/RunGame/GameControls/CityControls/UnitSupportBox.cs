using Model;
using Model.Controls;
using Model.Constants;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using Raylib_CSharp.Colors;
using RaylibUI.BasicTypes;

namespace RaylibUI.RunGame.GameControls.CityControls;

public class UnitSupportBox : Listbox
{
    private readonly CityWindow _cityWindow;
    private float _oldScale = 0f;
    private int _unitsSignature = -1;

    public UnitSupportBox(CityWindow cityWindow) : base(cityWindow)
    {
        _cityWindow = cityWindow;

        // Disbanding a unit changes this list without resizing the window, so the
        // box has to be told to lay out again. CityCitizensBox listens to the same
        // signal for the same reason.
        _cityWindow.ResourceProductionChanged += (_, _) => OnResize();
        ItemSelected += OpenPopup;
    }


    /// <summary>
    /// Identity and order of the units this box is showing. The list is rebuilt
    /// when this changes, not only when the window is rescaled: disbanding a unit
    /// leaves the scale alone, so the box went on showing a unit that no longer
    /// existed until something else resized the window.
    /// </summary>
    private int UnitsSignature()
    {
        var signature = new HashCode();
        foreach (var unit in _cityWindow.City.SupportedUnits)
        {
            signature.Add(unit);
        }
        return signature.ToHashCode();
    }

    public override void OnResize()
    {
        var signature = UnitsSignature();
        if (_oldScale != _cityWindow.Scale || _unitsSignature != signature)
        {
            Definition = MakeListbox(_cityWindow);
            _oldScale = _cityWindow.Scale;
            _unitsSignature = signature;
        }

        var pos = _cityWindow.CityWindowProps.UnitSupport.Box;
        Location = new(_cityWindow.LayoutPadding.Left + pos.X * _cityWindow.Scale,
            _cityWindow.LayoutPadding.Top + pos.Y * _cityWindow.Scale);
        Width = (int)(pos.Width * _cityWindow.Scale);
        Height = (int)(pos.Height * _cityWindow.Scale);

        base.OnResize();
    }

    static ListboxDefinition MakeListbox(CityWindow cityWindow)
    {
        var units = GetSortedUnits(cityWindow)
            .ToList();
        var active = cityWindow.MainWindow.ActiveInterface;
        var properties = cityWindow.CityWindowProps.UnitSupport;

        List<ListboxGroup> groups = [];
        foreach (var unit in units)
        {
            var group = new ListboxGroup()
            {
                Elements = [new ListboxGroupElement { Unit = unit, Game = cityWindow.CurrentGameScreen.Game, ScaleIcon = UnitScaleFor(cityWindow, properties)}],
                Height = (int)Math.Ceiling(properties.Box.Height / properties.Rows * cityWindow.Scale)
            };
            groups.Add(group);
        }

        // An empty box said nothing about whether there was nothing to support or
        // the list had failed to load, so it now says so (rq06 item 13).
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
            Columns = properties.Columns,
            HorizontalStacking = true,
            Selectable = false,
            Looks = new ListboxLooks()
            {
                Font = active.Look.CityWindowFont,
                FontSize = Math.Max(10, (int)Math.Round(active.Look.CityWindowFontSize * cityWindow.Scale * 0.72f)),
                TextColorFront = Color.Black,
                TextColorShadow = Color.Gray
            },
            Groups = groups
        };
    }

    private static IEnumerable<Model.Core.Units.Unit> GetSortedUnits(CityWindow cityWindow) =>
        cityWindow.City.SupportedUnits
            .OrderBy(unit => unit.AiRole == AiRoleType.Settle ? 0 : unit.AttackBase > 0 ? 1 : 2)
            .ThenBy(unit => unit.Domain)
            .ThenByDescending(unit => unit.DefenseBase)
            .ThenByDescending(unit => unit.AttackBase)
            .ThenBy(unit => unit.Type);

    private void OpenPopup(object? sender, ListboxSelectionEventArgs args)
    {
        var units = GetSortedUnits(_cityWindow).ToList();
        if (args.Index < 0 || args.Index >= units.Count)
        {
            return;
        }

        CityUnitMenu.Show(_cityWindow, units[args.Index]);
    }

    /// <summary>
    /// How large to draw a unit in one cell of this box. The old value was a fixed
    /// 0.82 that took no account of the city window's scale, so at the default 1.5
    /// the box grew and the units in it did not. This fills the cell it is given
    /// and grows with the window.
    /// </summary>
    private static float UnitScaleFor(CityWindow cityWindow, UnitBox properties)
    {
        var unit = cityWindow.MainWindow.ActiveInterface.UnitImages.UnitRectangle;
        if (unit.Width <= 0 || unit.Height <= 0 || properties.Rows <= 0 || properties.Columns <= 0)
        {
            return cityWindow.Scale;
        }

        // Fit the row, not the column. Civ II sizes these to the height of the row
        // and lets neighbours overlap a little; fitting the cell width as well
        // shrank every unit to about seven tenths of the size it should be.
        var cellHeight = properties.Box.Height / properties.Rows;
        return Math.Max(0.1f, cellHeight / unit.Height * cityWindow.Scale);
    }
}
