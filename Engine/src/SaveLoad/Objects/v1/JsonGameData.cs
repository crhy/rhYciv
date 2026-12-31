using Model.Core;
using RhyCiv.Engine.Advances;

namespace RhyCiv.Engine.SaveLoad;

/// <summary>
/// Encapsulate and map the fields of the game object that need to be serialized
/// </summary>
public class JsonGameData : IGameData
{
    /// <summary>
    /// Slots in the saved per-tribe city counter. Fixed by the save format, and
    /// Game.LoadGame reads the array's own length back, so it is only ever the
    /// width written here.
    /// </summary>
    private const int TribeSlots = 21;

    /// <summary>
    /// This constructor is to deserialize data
    /// </summary>
    public JsonGameData()
    {
        
    }

    /// <summary>
    /// This constructor provides mapping from the game object for serialization
    /// </summary>
    /// <param name="game"></param>
    public JsonGameData(IGame game)
    {
        DifficultyLevel = game.DifficultyLevel;
        TurnNumber = game.TurnNumber;
        StartingYear = game.Date.StartingYear == -4000 ? 0 : game.Date.StartingYear;
        TurnYearIncrement = game.Date.TurnYearIncrement;
        BarbarianActivity = game.BarbarianActivity;
        NoPollutionSkulls = game.PollutionSkulls;
        GlobalTempRiseOccured = game.GlobalTempRiseOccured;
        NoOfTurnsOfPeace = game.NoOfTurnsOfPeace;

        // Indexed by TribeId, which is how Game.LoadGame reads it back. The
        // barbarians carry TribeId -1 and the load side already skips them
        // explicitly, but nothing skipped them here: CityActions.BuildCity records a
        // count for whichever civilisation founded a city, barbarians included, so
        // the first barbarian city made this index the array with -1 and every save
        // from then on threw IndexOutOfRangeException. Anything outside the array is
        // dropped rather than trusted, which also covers a ruleset with more tribes
        // than the format has slots.
        CitiesBuiltSoFar = new int[TribeSlots];
        foreach (var civAndCityCount in game.CitiesBuiltSoFar)
        {
            int tribeId = civAndCityCount.Key.TribeId;
            if (tribeId < 0 || tribeId >= CitiesBuiltSoFar.Length)
            {
                continue;
            }

            CitiesBuiltSoFar[tribeId] = civAndCityCount.Value;
        }

        // The discovery record lives in process memory, so without this a reload
        // forgot who found what first -- Philosophy's free advances were paid
        // again to whoever researched it next (#206). Absent from older saves,
        // which the loader reads as an unknown record.
        AdvancesDiscoveredBy = AdvanceFunctions.DiscoveryRecord(game);
        PhilosophyFreeAdvancesPaid = AdvanceFunctions.PhilosophyFreeAdvancesPaid;
    }
    public int DifficultyLevel { set; get; }
    public int TurnNumber { set; get; }
    public int StartingYear { set; get; }
    public int TurnYearIncrement { set; get; }
    public int BarbarianActivity { set; get; }
    public int NoPollutionSkulls { set; get; }
    public int GlobalTempRiseOccured { set; get; }
    public int NoOfTurnsOfPeace { set; get; }
    public int[] CitiesBuiltSoFar { set; get; }

    /// <summary>
    /// Who discovered each advance first, one entry per advance in the rules and
    /// -1 where nobody has: the record the engine keeps in memory while playing.
    /// Absent from saves written before #206, which load with nobody recorded.
    /// </summary>
    public int[]? AdvancesDiscoveredBy { set; get; }

    /// <summary>
    /// Whether the first discoverer of Philosophy has been paid its two free
    /// advances, so a reload does not pay them twice. Absent when not yet paid.
    /// </summary>
    public bool PhilosophyFreeAdvancesPaid { set; get; }
}