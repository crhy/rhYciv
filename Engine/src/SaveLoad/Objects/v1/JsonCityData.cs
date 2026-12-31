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
        SupportTroopsInCity = city.SupportTroopsInCity;
        TradeRoutePartnerCity = city.TradeRoutePartnerCity;
        CommodityInRoute = city.CommodityInRoute != null ? city.CommodityInRoute.Select(c=>c.Id).ToArray() : null;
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

    /// <summary>
    /// The per-city "support troops" option (#158). Absent from saves written
    /// before it existed, which load as false -- the option was not there to be
    /// turned on.
    /// </summary>
    public bool SupportTroopsInCity { get; set; }
    public int[]? TradeRoutePartnerCity { get; set; }
    public int[]? CommodityInRoute { get; set; }
    public bool[] Workers { get; set; } = [];
    public bool[] Improvements { get; set; } = [];
}
