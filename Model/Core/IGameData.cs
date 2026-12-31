namespace Model.Core;

public interface IGameData
{
    int DifficultyLevel { get; }
    int TurnNumber { get; }
    int StartingYear { get; set;  }
    int TurnYearIncrement { get; set; }
    int BarbarianActivity { get; }
    int NoPollutionSkulls { get; }
    int GlobalTempRiseOccured { get; }
    int NoOfTurnsOfPeace { get; }
    int[] CitiesBuiltSoFar { get; set; }

    /// <summary>
    /// Who discovered each advance first, one entry per advance in the rules, or
    /// null for a save that carries no record.
    /// </summary>
    int[]? AdvancesDiscoveredBy { get; set; }

    /// <summary>Whether the first discoverer of Philosophy has been paid.</summary>
    bool PhilosophyFreeAdvancesPaid { get; set; }
}