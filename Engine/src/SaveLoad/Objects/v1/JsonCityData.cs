using System;
using System.Linq;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.SaveLoad.SerializationUtils;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Production;

namespace RhyCiv.Engine.SaveLoad;

public class JsonCityData
{
    public JsonCityData()
    {
        
    }

    public JsonCityData(City city, Rules gameRules, IProductionOrder[] productionOrders)
    {
        X = city.X;
        Y = city.Y;
        Z = city.MapIndex;
        OwnerId = city.OwnerId;
        StolenTech = city.StolenTech;
        ImprovementSold = city.ImprovementSold;
        WeLoveKingDay = city.WeLoveKingDay;
        Disorder = city.CivilDisorder;
        FirstTurnProductionDue = city.FirstTurnProductionDue;
        Objective = city.Objective;
        Size = city.Size;
        Builder = city.WhoBuiltIt.Id;
        Name = city.Name;
        ProductionOrder = Array.IndexOf(productionOrders, city.ItemInProduction);
        FoodStorage = city.FoodInStorage;
        SheildsProgress = city.ShieldsProgress;
        TechnologyStolen = city.TechnologyStolen ? true : null;
        NoOfSpecialistsx4 = city.NoOfSpecialistsx4;
        SpecialistTypes = city.SpecialistTypes.Clamp();
        CommoditySupplied = city.CommoditySupplied?.Select(c=>c.Id).ToArray();
        CommodityDemanded = city.CommodityDemanded?.Select(c=>c.Id).ToArray();
        TradeRoutePartnerCity = city.TradeRoutePartnerCity;
        CommodityInRoute = city.CommodityInRoute != null ? city.CommodityInRoute.Select(c=>c.Id).ToArray() : null;
        // The routes the city actually holds, as commodity/partner pairs: the
        // legacy fields above are what older saves and classic .sav files carry,
        // and a caravan's route was never written into them (#206).
        Routes = city.TradeRoutes.Length > 0
            ? city.TradeRoutes.Select(route => new[] { route.Commodity.Id, route.Destination }).ToArray()
            : null;
        ProductionChanged = city.ProductionChanged;
        SupportTroopsInCity = city.SupportTroopsInCity;
        // Nullable so an absent field -- an older save -- reads as "never lifted"
        // (-1) while an explicit zero, a city that took its lift on the game's
        // first turn, is kept rather than confused with the absence.
        AirliftTurn = city.AirliftTurn >= 0 ? city.AirliftTurn : null;
        Workers = city.Location.Map.CityRadius(city.Location, true).Select(c=> c != null && c.WorkedBy == city).ToArray().Clamp();
        Improvements = gameRules.Improvements.Select(possible=>city.Improvements.Any(actual=> actual == possible)).ToArray().Clamp();
    }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public int OwnerId { get; set; }
    public bool StolenTech { get; set; }
    public bool ImprovementSold { get; set; }
    public bool WeLoveKingDay { get; set; }
    public bool Disorder { get; set; }

    /// <summary>
    /// Whether the founding turn's production is still owed to this city.
    /// Absent from saves written before #166, which loads as false.
    /// </summary>
    public bool FirstTurnProductionDue { get; set; }
    public int Objective { get; set; }
    public int Size { get; set; }
    public int Builder { get; set; }
    public string Name { get; set; } = string.Empty;
    public int ProductionOrder { get; set; }
    public int FoodStorage { get; set; }
    public int SheildsProgress { get; set; }

    /// <summary>
    /// Whether an advance has already been taken out of this city. Nullable so a
    /// save written before technology theft existed loads as never robbed.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(ForgivingNullableConverter<bool>))]
    public bool? TechnologyStolen { get; set; }
    public int NoOfSpecialistsx4 { get; set; }
    public int[]? SpecialistTypes { get; set; }
    
    public int[]? CommoditySupplied { get; set; }
    public int[]? CommodityDemanded { get; set; }
    public int[]? TradeRoutePartnerCity { get; set; }
    public int[]? CommodityInRoute { get; set; }

    /// <summary>
    /// The trade routes the city holds, each as a [commodity, partner city] pair.
    /// Written for cities whose routes were opened in play; the legacy
    /// CommodityInRoute/TradeRoutePartnerCity fields above remain for older saves
    /// and classic .sav files, and the reader keeps both paths.
    /// </summary>
    public int[][]? Routes { get; set; }

    /// <summary>
    /// Whether the city has already paid the penalty for switching what it builds
    /// this turn. Absent from saves written before #206, which loads as not yet
    /// charged -- the switch is charged once more after a reload, as it would be
    /// on the turn after the reset.
    /// </summary>
    public bool ProductionChanged { get; set; }

    /// <summary>
    /// The per-city "support troops" option (#158). Absent from saves written
    /// before #206, which loads as off, the behaviour those saves were played with.
    /// </summary>
    public bool SupportTroopsInCity { get; set; }

    /// <summary>
    /// The turn this city last received an airlift, or absent when it has not.
    /// Nullable so an older save reads as -1 (never) while an explicit zero --
    /// a lift taken on the game's first turn -- is kept.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(ForgivingNullableConverter<int>))]
    public int? AirliftTurn { get; set; }

    public bool[] Workers { get; set; } = [];
    public bool[] Improvements { get; set; } = [];
}
