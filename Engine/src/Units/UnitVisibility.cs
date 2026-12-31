using System.Linq;
using Model.Core;
using Model.Core.Units;
using RhyCiv.Engine.MapObjects;

namespace RhyCiv.Engine.Units;

/// <summary>
/// Who can see a unit on the map.
/// <para>
/// Civ II hides a submarine from civilisations that have no ship which can spot it
/// nearby (Civilopedia: "most units cannot see it until it attacks"); every other
/// unit is seen by anybody whose map shows the square. The spotter is a unit with
/// Civ II's anti-submarine flag, on the submarine's square or beside it.
/// </para>
/// </summary>
public static class UnitVisibility
{
    /// <summary>Whether <paramref name="viewer"/> (by civilisation id) can see <paramref name="unit"/>.</summary>
    public static bool IsVisibleTo(Unit unit, int viewerCivId)
    {
        if (unit.Owner.Id == viewerCivId || !unit.SubmarineAdvantagesDisadvantages)
        {
            return true;
        }

        var where = unit.CurrentLocation;
        if (where == null)
        {
            return false;
        }

        // A ship that can spot submarines gives the boat away: one on the square or
        // beside it sees beneath the water.
        return where.UnitsHere
            .Concat(where.Neighbours().SelectMany(tile => tile.UnitsHere))
            .Any(unit => !unit.Dead && unit.Owner.Id == viewerCivId && unit.UnitCanSpotSubmarines);
    }
}