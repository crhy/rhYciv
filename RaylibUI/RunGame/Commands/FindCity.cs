using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.Production;
using Model;
using Model.Controls;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Production;
using Model.Input;
using RaylibUI.BasicTypes;

namespace RaylibUI.RunGame.Commands;

/// <summary>
/// Find City: pick a city by name, take the map to it, and change what it is
/// building.
/// <para>
/// The taking-the-map-to-it half was never written. The dialog listed every city
/// on the board and its Ok did nothing whatever -- an empty branch with the one
/// line that would have done the work commented out -- so the command looked
/// broken from the moment it was reachable.
/// </para>
/// <para>
/// The advisor this command is (matrix row 31 of docs/CIV2-UI-ADDITIONS.md) also
/// reports what each city is at work on, and lets the player say otherwise without
/// opening that city's window: the list says what a city is making, and choosing a
/// city offers its legal alternatives in the same dialog the city window's Change
/// button raises. The list is a table with a column header -- City, Tribe, Size,
/// Shields, Food, Making -- and clicking a header cell sorts the rows by that
/// column, clicking it again reverses the order.
/// </para>
/// </summary>
public class FindCity(GameScreen gameScreen)
    : AlwaysOnCommand(gameScreen, CommandIds.FindCity, [new Shortcut(Key.C, true)])
{
    /// <summary>
    /// The columns the City Status table sorts by.
    /// </summary>
    public enum CityStatusColumn
    {
        City,
        Tribe,
        Size,
        Shields,
        Food,
        Making
    }

    private List<City> _cities = [];
    private CityStatusColumn _column = CityStatusColumn.City;
    private bool _ascending = true;
    private readonly ListboxDefinition _listbox = new()
    {
        Type = ListboxType.Default,
        Rows = 16,
    };

    public override void Action()
    {
        // Sorted by name, because the list is searched by typing a name's first
        // letter and that is only meaningful in alphabetical order.
        _cities = GameScreen.Game.AllCities
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _listbox.Groups = BuildRows();
        _listbox.HeaderColumnClicked = SortByColumn;

        // ReSharper disable once StringLiteralTypo
        GameScreen.ShowPopup("FINDCITY", DialogClick, listBox: _listbox);
    }

    /// <summary>
    /// The table as the dialog shows it: the column header row first, then one row
    /// per city, every cell carrying the width of its column so the rows line up.
    /// </summary>
    private List<ListboxGroup> BuildRows()
    {
        var rows = new List<ListboxGroup>
        {
            new() { IsHeader = true, Elements = HeaderElements() }
        };
        rows.AddRange(_cities.Select(city => new ListboxGroup { Elements = RowElements(city) }));
        return rows;
    }

    private List<ListboxGroupElement> HeaderElements()
    {
        return
        [
            new() { Text = HeaderText(CityStatusColumn.City, "City"), Width = ColumnWidths[0] },
            new() { Text = HeaderText(CityStatusColumn.Tribe, "Tribe"), Width = ColumnWidths[1] },
            new() { Text = HeaderText(CityStatusColumn.Size, "Size"), Width = ColumnWidths[2], HorizontalAlignment = HorizontalAlignment.Center },
            new() { Text = HeaderText(CityStatusColumn.Shields, "Shields"), Width = ColumnWidths[3], HorizontalAlignment = HorizontalAlignment.Center },
            new() { Text = HeaderText(CityStatusColumn.Food, "Food"), Width = ColumnWidths[4], HorizontalAlignment = HorizontalAlignment.Center },
            new() { Text = HeaderText(CityStatusColumn.Making, "Making") },
        ];
    }

    private static readonly int[] ColumnWidths = [150, 100, 50, 70, 60];

    private string HeaderText(CityStatusColumn column, string text) =>
        column == _column ? $"{text} {(_ascending ? "^" : "v")}" : text;

    /// <summary>
    /// A city as the table lists it: which tribe it belongs to, how big it is, what
    /// it is producing, and what its workshops are busy with.
    /// </summary>
    private static List<ListboxGroupElement> RowElements(City city) =>
    [
        new() { Text = city.Name, Width = ColumnWidths[0] },
        new() { Text = city.Owner.Adjective, Width = ColumnWidths[1] },
        new() { Text = city.Size.ToString(), Width = ColumnWidths[2], HorizontalAlignment = HorizontalAlignment.Center },
        new() { Text = city.Production.ToString(), Width = ColumnWidths[3], HorizontalAlignment = HorizontalAlignment.Center },
        new() { Text = $"{city.SurplusHunger:+#;-#;0}", Width = ColumnWidths[4], HorizontalAlignment = HorizontalAlignment.Center },
        new() { Text = city.ItemInProduction?.Title ?? "-" },
    ];

    /// <summary>
    /// A header cell was clicked: sort by that column, and clicking the same column
    /// again reverses the order. The rows are rebuilt in place so the dialog stays
    /// open with the new order showing.
    /// </summary>
    private void SortByColumn(int column)
    {
        var clicked = (CityStatusColumn)column;
        if (clicked == _column)
        {
            _ascending = !_ascending;
        }
        else
        {
            _column = clicked;
            _ascending = true;
        }

        _cities = SortCities(_cities, _column, _ascending);
        _listbox.Groups = BuildRows();
        _listbox.RebuildListbox?.Invoke();
    }

    /// <summary>
    /// The cities ordered by one column, ties broken by name so the order is the
    /// same every time it is asked for. Clicking the same column again reverses
    /// the whole order, the column and the name tie-break together.
    /// </summary>
    public static List<City> SortCities(IList<City> cities, CityStatusColumn column, bool ascending) =>
        cities.OrderBy(city => city, new CityStatusComparer(column, ascending)).ToList();

    /// <summary>
    /// One column's order, and the city name behind it so two cities neither of
    /// which the column separates still come out the same way every time.
    /// </summary>
    private sealed class CityStatusComparer(CityStatusColumn column, bool ascending) : IComparer<City>
    {
        public int Compare(City? x, City? y)
        {
            var left = x!;
            var right = y!;
            var byColumn = column switch
            {
                CityStatusColumn.Tribe => string.Compare(left.Owner.Adjective, right.Owner.Adjective,
                    StringComparison.CurrentCultureIgnoreCase),
                CityStatusColumn.Size => left.Size.CompareTo(right.Size),
                CityStatusColumn.Shields => left.Production.CompareTo(right.Production),
                CityStatusColumn.Food => left.SurplusHunger.CompareTo(right.SurplusHunger),
                CityStatusColumn.Making => string.Compare(left.ItemInProduction?.Title ?? string.Empty,
                    right.ItemInProduction?.Title ?? string.Empty, StringComparison.CurrentCultureIgnoreCase),
                _ => string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase),
            };

            if (byColumn != 0)
            {
                return ascending ? byColumn : -byColumn;
            }

            var byName = string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
            return ascending ? byName : -byName;
        }
    }

    private void DialogClick(string button, int index, IList<bool>? checkboxes, IDictionary<string, string>? _)
    {
        // Row 0 is the column header; the cities follow it.
        var rowIndex = index - 1;
        if (button != Labels.Ok || rowIndex < 0 || rowIndex >= _cities.Count)
        {
            return;
        }

        var city = _cities[rowIndex];

        // The view anchor is how the map is pointed somewhere that is not the
        // active unit; it is what middle-click panning uses, and it survives until
        // something moves the unit selection.
        GameScreen.SetViewAnchor(city.Location);

        // What the city is making was asked for in the list; what it could make
        // instead belongs to its owner. Somebody else's city is reported, not
        // ordered about, which is how the city window treats it too.
        if (city.OwnerId == GameScreen.Player.Civilization.Id)
        {
            GameScreen.QueueAfterCurrentPopup(() => OfferProduction(city));
        }
    }

    /// <summary>
    /// The picked city's workshops, and the projects they could take on: the same
    /// dialog, the same rows and the same costs the city window's Change button
    /// raises, raised from the advisor instead.
    /// </summary>
    private void OfferProduction(City city)
    {
        var allowed = ProductionPossibilities.GetAllowedProductionOrders(city);
        if (allowed.Count == 0)
        {
            return;
        }

        var active = GameScreen.MainWindow.ActiveInterface;
        var shieldRows = GameScreen.Game.Rules.Cosmic.RowsShieldBox;
        GameScreen.ShowPopup("PRODUCTION",
            handleButtonClick: (_, chosen, _, _) => ChooseProduction(city, allowed, chosen),
            replaceStrings: [city.Name],
            listBox: new ListboxDefinition
            {
                ImageShift = false,
                Rows = Math.Min(9, allowed.Count),
                Groups = allowed.Select(order => DescribeOrder(order, city, active, shieldRows)).ToList(),
                // The list opens on what the city is making, so the player can see
                // the present project before choosing another.
                SelectedId = IndexOfReference(allowed, city.ItemInProduction),
            });
    }

    /// <summary>
    /// One project as the advisor offers it: the city window's build-list row, with
    /// the city's current project marked as such.
    /// </summary>
    private static ListboxGroup DescribeOrder(IProductionOrder order, City city, IUserInterface active, int shieldRows)
    {
        var row = order.GetBuildListEntry(active, city, shieldRows);
        if (ReferenceEquals(order, city.ItemInProduction))
        {
            row.Elements.Add(new ListboxGroupElement
            {
                Text = "at work on this",
                TextSizeOverride = 16,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        return row;
    }

    private void ChooseProduction(City city, IList<IProductionOrder> offered, int chosen)
    {
        if (chosen < 0 || chosen >= offered.Count)
        {
            return;
        }

        var next = offered[chosen];
        var rules = GameScreen.Game.Rules;

        // Crossing from a unit to a building or a wonder takes a share of the
        // shields already gathered, so the player is asked before that happens --
        // the same warning the city window gives, and for the same reason.
        var penalty = city.ProductionChangePenalty(next, rules);
        if (penalty > 0)
        {
            GameScreen.ShowPopup("CHANGEPRODUCTION",
                handleButtonClick: (confirm, _, _, _) =>
                {
                    if (confirm == Labels.Ok)
                    {
                        TryChangeProduction(city, offered, next, rules);
                    }
                },
                replaceNumbers: [penalty, Math.Max(0, city.ShieldsProgress)],
                replaceStrings: [city.ItemInProduction?.Title ?? string.Empty, next.Title]);
            return;
        }

        TryChangeProduction(city, offered, next, rules);
    }

    /// <summary>
    /// Switches the city's project to one of the alternatives the advisor offered,
    /// and reports whether the change stands.
    /// <para>
    /// The engine does the switching: it knows the ruleset's penalty rate, counts
    /// wonders as their own category, and charges at most once a turn. Only a
    /// project the advisor offered may be applied, and the engine's own check has
    /// to agree afterwards that this city can make it; anything else is refused
    /// with the city still building what it was.
    /// </para>
    /// </summary>
    public static bool TryChangeProduction(City city, IList<IProductionOrder> offered,
        IProductionOrder next, Rules rules)
    {
        var current = city.ItemInProduction;
        if (next == null || ReferenceEquals(next, current) ||
            !offered.Any(order => ReferenceEquals(order, next)))
        {
            return false;
        }

        city.ChangeProduction(next, rules);
        if (!ProductionPossibilities.ProductionValid(city))
        {
            city.ItemInProduction = current;
            return false;
        }

        // The city window shows a city's construction queue when it has one, so the
        // queue follows the change instead of going on naming the old project. The
        // shields already spent carry over, as they do when the change is made from
        // the window.
        var carried = Math.Max(0, city.ShieldsProgress);
        city.ConstructionQueue.Clear();
        city.ConstructionQueue.Enqueue(next, rules.Cosmic.RowsShieldBox);
        if (city.ConstructionQueue.Current is { } queued)
        {
            queued.RemainingCost = Math.Max(0, next.Cost - carried);
            queued.Status = carried > 0 ? ItemStatus.InProgress : ItemStatus.Queued;
        }

        return true;
    }

    private static int IndexOfReference(IList<IProductionOrder> orders, IProductionOrder? order)
    {
        for (var i = 0; i < orders.Count; i++)
        {
            if (ReferenceEquals(orders[i], order))
            {
                return i;
            }
        }

        return 0;
    }
}
