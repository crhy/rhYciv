using Raylib_CSharp.Transformations;

namespace Model.Controls;

public class ConsumableResourceArea : ResourceArea
{
    public ConsumableResourceArea(string name, Rectangle bounds, Func<int, OutputType, string> getDisplayDetails,
        bool noSurplus = false, bool labelBelow = false) : base(bounds, labelBelow)
    {
        Name = name;
        GetDisplayDetails = getDisplayDetails;
        NoSurplus = noSurplus;
    }

    public string Name { get; set; }
    public Func<int, OutputType, string> GetDisplayDetails { get; }
    public bool NoSurplus { get; }

    /// <summary>
    /// Whether the row counts out its surplus before its waste, so the waste
    /// ends up at the row's right-hand edge the way the trade row's corruption
    /// does. Left off, the row keeps its consumption, waste, surplus order.
    /// </summary>
    public bool SurplusBeforeLoss { get; init; }
}