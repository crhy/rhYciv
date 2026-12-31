using System.Linq;
using Model.Core;
using Model.Core.Units;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Production;

namespace RhyCiv.Engine.Units;

/// <summary>
/// Leonardo's Workshop (Civilopedia): a civilisation that holds it upgrades its
/// obsolete units to the next equivalent unit for free when the advance that brings
/// the replacement is researched. The successor is the unit the advance unlocks --
/// the same domain, a cost at least as high, and not the unit already standing --
/// which is the rule the engine's own production list already uses to replace an
/// obsolete unit.
/// </summary>
public static class LeonardoFunctions
{
    /// <summary>
    /// Upgrades every unit of <paramref name="civ"/> that the researched advance
    /// replaces, if the civilisation holds the active Leonardo's Workshop.
    /// </summary>
    public static void UpgradeObsoleteUnits(IGame game, Civilization civ, int advanceIndex)
    {
        if (!WonderFunctions.OwnsActiveWonder(civ, ImprovementType.DvWorkshop))
        {
            return;
        }

        var successors = ProductionOrder.GetAll(game.Rules)
            .OfType<UnitProductionOrder>()
            .Where(order => order.RequiredTech == advanceIndex)
            .ToList();

        foreach (var unit in civ.Units.Where(unit => !unit.Dead).ToList())
        {
            var successor = successors.FirstOrDefault(candidate =>
                candidate.UnitDefinition.Domain == unit.Domain &&
                candidate.UnitDefinition.Type != unit.Type &&
                candidate.Cost >= unit.Cost);

            if (successor == null)
            {
                continue;
            }

            // The upgrade is free -- that is what the Workshop is for -- but the
            // unit has just changed kit, so its day is spent.
            unit.TypeDefinition = successor.UnitDefinition;
            unit.MovePointsLost = unit.MaxMovePoints;
        }
    }
}