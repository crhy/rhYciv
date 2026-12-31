using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using RhyCiv.Engine.Advances;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.Production;
using RhyCiv.Engine.SaveLoad.SerializationUtils;
using Model.Core;
using Model.Core.Advances;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Production;
using Model.Core.Units;

namespace RhyCiv.Engine.SaveLoad;

public class GameSerializer
{
    
    public static readonly CityInfo? DummyCityHere = new();
    
    public void Write(Stream saveFile, IGame game, Ruleset ruleset, Dictionary<string, string> viewData)
    {
        //For debug purposes we write out formatted json, once we're satisfied it works we can minify and gzip it
        // using var compressor = new GZipStream(saveFile, CompressionMode.Compress);
        using var writer = new Utf8JsonWriter(saveFile, new JsonWriterOptions { Indented = true });

        writer.WriteStartObject();
        writer.WriteNumber("version", 0.1);
        writer.WriteStartObject("extendedMetadata");
        foreach (var pair in ruleset.Metadata)
        {
            writer.WriteString(pair.Key, pair.Value);
        }
        writer.WriteEndObject();
        writer.WriteStartObject("viewData");
        foreach (var pair in viewData)
        {
            writer.WriteString(pair.Key, pair.Value);
        }
        writer.WriteEndObject();
        writer.WriteStartObject("game");
        writer.WriteNonDefaultFields("opts", game.Options);
        writer.WriteNonDefaultFields("data", new JsonGameData(game));
        var encoder = game.ImprovementEncoder;
        writer.WriteStartObject("encoder");
        foreach (var pair in encoder.EncoderData)
        {
            writer.WriteString(pair.Key, pair.Value);
        }
        writer.WriteEndObject();
        writer.WritePropertyName("maps");
        MapSerializer.Write(writer, game.Maps, encoder);
        writer.WriteStartArray("civs");
        foreach (var civilization in game.AllCivilizations.Skip(1)) // Don't include barbarians at all we know about them
        {
            writer.WriteNonDefaultFields(new JsonCivData(civilization, game.Rules));
        }
        writer.WriteEndArray();
        var productionOrders = ProductionOrder.GetAll(game.Rules);
        writer.WriteStartArray("cities");
        foreach (var city in game.AllCities)
        {
            writer.WriteNonDefaultFields(new JsonCityData(city, game.Rules, productionOrders));
        }
        writer.WriteEndArray();
        writer.WriteStartArray("units");
        var activeUnit = game.ActivePlayer.ActiveUnit;
        int activeUnitIndex = -1;
        int index = 0;
        foreach (var unit in game.AllCivilizations.SelectMany(civilization =>
                     civilization.Units.Where(unit => !unit.Dead)))
        {
            if (unit == activeUnit)
            {
                activeUnitIndex = index;
            }

            index++;
            writer.WriteNonDefaultFields(new JsonUnitData(unit, game.AllCities));
        }

        writer.WriteEndArray();
        if (activeUnitIndex != -1)
        {
            writer.WriteNumber("activeUnit", activeUnitIndex);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
        
        writer.Flush();
    }


    public static IGame Read(JsonElement gameElement, Ruleset activeRuleSet, Rules rules)
    {
        ImprovementEncoder? improvementEncoder = null;
        if (gameElement.TryGetProperty("encoder", out var encoderElement))
        {
            improvementEncoder = new ImprovementEncoder(encoderElement);
        }
     
        var gameObjects = new JsonSaveObjects
        {
            Maps = MapSerializer.Read(gameElement.GetProperty("maps"), rules, improvementEncoder),
            Civilizations = new [] {Barbarians.Civilization}
                .Concat(gameElement.GetProperty("civs").Deserialize<JsonCivData[]>()
                    .Select((cd,index) => HydrateCiv(cd,index +1, rules))).ToList(),
            Options = JsonSerializer.Deserialize<Options>(gameElement.GetProperty("opts").GetRawText()),
            GameData = JsonSerializer.Deserialize<JsonGameData>(gameElement.GetProperty("data").GetRawText())
        };
        
        // Hydrate Cities
        var productionOrders = ProductionOrder.GetAll(rules);
        gameObjects.Cities = gameElement.GetProperty("cities").Deserialize<JsonCityData[]>().Select((data, index) => HydrateCity(data, index, rules, gameObjects.Maps, gameObjects.Civilizations, productionOrders)).ToList();
        
        //Active unit
        var activeUnitIndex = -1;
        if (gameElement.TryGetProperty("activeUnit", out JsonElement activeUnitElement))
        {
            activeUnitIndex = activeUnitElement.GetInt32();
        }
        
        //Hydrate units
        var unitData = gameElement.GetProperty("units").Deserialize<JsonUnitData[]>();
        for (var index = 0; index < unitData.Length; index++)
        {
            var unit = HydrateUnit(unitData[index], rules, gameObjects.Maps, gameObjects.Civilizations,
                gameObjects.Cities);
            if (index == activeUnitIndex)
            {
                gameObjects.ActiveUnit = unit;
            }
        }

        return new Game(rules, gameObjects, activeRuleSet.Paths);
    }

    private static Unit HydrateUnit(JsonUnitData unitData, Rules rules, List<Map> maps, List<Civilization> civilizations, List<City> cities)
    {
        var x = unitData.X;
        var y = unitData.Y;
        var mapNo = unitData.Z;
        var validTile = maps[mapNo].IsValidTileC2(x, y);

        var civilization = civilizations[unitData.CivId];
        var unit = new Unit
        {
            Id = civilization.Units.Count,
            TypeDefinition = rules.UnitTypes[unitData.TypeId],
            Dead = x < 0 || !validTile,
            CurrentLocation = validTile ? maps[mapNo].TileC2(x, y) : null,
            X = x,
            Y = y,
            MapIndex = mapNo,
            MovePointsLost = unitData.MovePointsLost,
            HitPointsLost = unitData.HitPointsLost,
            MadeFirstMove = unitData.MadeFirstMove,
            Veteran = unitData.Veteran,
            Owner = civilization,
            PrevXy = [unitData.PrevX, unitData.PrevY],
            Order = unitData.Order,
            HomeCity = unitData.HomeCity == 0 ? null : cities[unitData.HomeCity - 1],
            GoToX = unitData.GoToX,
            GoToY = unitData.GoToY,
            CaravanCommodity = unitData.Commodity,
            Counter = unitData.Counter,
            TurnsAirborne = unitData.TurnsAirborne
        };
        if (unitData.ExtendedData != null)
        {
            foreach (var keyValuePair in unitData.ExtendedData)
            {
                unit.ExtendedData[keyValuePair.Key] = keyValuePair.Value;
            }
        }
        
        civilization.Units.Add(unit);
        return unit;
    }

    private static City HydrateCity(JsonCityData cityData, int index, Rules rules, List<Map> maps,
        List<Civilization> civilizations, IProductionOrder[] productionOrders)
    {
        var x = cityData.X;
        var y = cityData.Y;
        var mapNo = cityData.Z;
        var tile = maps[mapNo].TileC2(x, y);
        var owner = civilizations[cityData.OwnerId];
        var specialistQuarterCount = cityData.NoOfSpecialistsx4;
        if (specialistQuarterCount == 0 && cityData.Workers is { Length: > 0 })
        {
            specialistQuarterCount = System.Math.Max(0,
                cityData.Size + 1 - cityData.Workers.Count(worked => worked)) * 4;
        }
        var city = new City
        {
            X = x,
            Y = y,
            MapIndex = mapNo,
            StolenTech = cityData.StolenTech,
            ImprovementSold = cityData.ImprovementSold,
            WeLoveKingDay = cityData.WeLoveKingDay,
            CivilDisorder = cityData.Disorder,
            FirstTurnProductionDue = cityData.FirstTurnProductionDue,
            Objective = cityData.Objective,
            Owner = owner,
            Size = cityData.Size,
            WhoBuiltIt = civilizations[cityData.Builder],
            FoodInStorage = cityData.FoodStorage,
            ShieldsProgress = cityData.SheildsProgress,
            TechnologyStolen = cityData.TechnologyStolen ?? false,
            NoOfSpecialistsx4 = specialistQuarterCount,
            SpecialistTypes = cityData.SpecialistTypes ?? [],
            Name = cityData.Name,
            ItemInProduction = cityData.ProductionOrder != -1 ? productionOrders[cityData.ProductionOrder] : null,
            CommoditySupplied = cityData.CommoditySupplied?.Where(c => c < rules.CaravanCommoditie.Length)
                .Select(c => rules.CaravanCommoditie[c]).ToArray(),
            CommodityDemanded = cityData.CommodityDemanded?.Where(c => c < rules.CaravanCommoditie.Length)
                .Select(c => rules.CaravanCommoditie[c]).ToArray(),
            //CommodityInRoute = commodityInRoute.Select(c => (CommodityType)c).ToArray(),
            TradeRoutePartnerCity = cityData.TradeRoutePartnerCity,
            //Science = science,    //what does this mean???
            //Tax = tax,
            //NoOfTradeIcons = noOfTradeIcons,
            // HappyCitizens = happyCitizens,
            // UnhappyCitizens = unhappyCitizens,
            ProductionChanged = cityData.ProductionChanged,
            SupportTroopsInCity = cityData.SupportTroopsInCity,
            AirliftTurn = cityData.AirliftTurn ?? -1,
            Location = tile
        };
        
        owner.Cities.Add(city);

        if (tile.PlayerKnowledge != null)
        {
            foreach (var playerTile in tile.PlayerKnowledge)
            {
                if (playerTile != null && playerTile.CityHere == DummyCityHere)
                {
                    playerTile.CityHere = new CityInfo { Name = city.Name, Size = city.Size, OwnerId = city.OwnerId };
                }
            }
        }

        if (cityData.Routes != null)
        {
            // Routes opened in play, written as commodity/partner pairs: every
            // pair is a real route, including one whose commodity and partner are
            // both zero, which the legacy reader's empty-slot filter would drop.
            city.TradeRoutes = cityData.Routes
                .Where(pair => pair.Length == 2)
                .Select(pair => new TradeRoute
                {
                    Commodity = rules.CaravanCommoditie[pair[0] % rules.CaravanCommoditie.Length],
                    Destination = pair[1]
                }).ToArray();
            city.ActiveTradeRoutes = city.TradeRoutes.Length;
        }
        else if (cityData.CommodityInRoute != null && cityData.TradeRoutePartnerCity != null)
        {
            city.TradeRoutes = cityData.CommodityInRoute.Zip(cityData.TradeRoutePartnerCity)
                .Where(tuple => UnitActions.CaravanActions.IsRecordedRoute(tuple.First, tuple.Second))
                .Select(tuple => new TradeRoute
                {
                    Commodity = rules.CaravanCommoditie[tuple.First % rules.CaravanCommoditie.Length],
                    Destination = tuple.Second
                }).ToArray();
            city.ActiveTradeRoutes = city.TradeRoutes.Length;
        }

        if (cityData.Workers != null)
        {
            foreach (var (first, second) in maps[mapNo].CityRadius(tile, true).Zip(cityData.Workers))
            {
                if (first != null && second)
                {
                    first.WorkedBy = city;
                }
            }
        }
        
        tile.CityHere = city;

        if (cityData.Improvements != null)
        {
            for (var improvementNo = 0;
                 improvementNo < cityData.Improvements.Length && improvementNo < rules.Improvements.Length - 1;
                 improvementNo++)
                if (cityData.Improvements[improvementNo])
                    city.AddImprovement(rules.Improvements[improvementNo + 1]);
        }

        return city;
    }

    private static Civilization HydrateCiv(JsonCivData jsonCivData, int id, Rules rules)
    {
        var style = jsonCivData.CityStyle - 1;
        
        var tribe = rules.Leaders[jsonCivData.TribeId];
        var gender = jsonCivData.Gender;
        
        var gov = rules.Governments[jsonCivData.GovernmentId];
        var leaderTitle = tribe.Titles.FirstOrDefault(t=>t.Gov == jsonCivData.GovernmentId) as IGovernmentTitles ?? gov;
        var researchingAdvance = jsonCivData.ResearchingAdvance;
        if (researchingAdvance < 0 || researchingAdvance >= rules.Advances.Length)
        {
            researchingAdvance = AdvancesConstants.Nil;
        }

        // A goal that no longer names an advance in these rules -- a save carried
        // across a ruleset change -- is dropped rather than kept as a number the
        // research chooser cannot make sense of.
        var researchGoal = jsonCivData.ResearchGoal ?? -1;
        if (researchGoal < 0 || researchGoal >= rules.Advances.Length)
        {
            researchGoal = -1;
        }

        return new Civilization
        {
            TribeId = jsonCivData.TribeId,
            Id = id,
            Alive = jsonCivData.Alive,
            CityStyle = style == -1 ? tribe.CityStyle : style ,
            LeaderName = string.IsNullOrWhiteSpace(jsonCivData.LeaderName) ? (gender == 1 ? tribe.NameFemale : tribe.NameMale) : jsonCivData.LeaderName,
            LeaderGender = gender,
            LeaderTitle = (gender == 0) ? leaderTitle.TitleMale : leaderTitle.TitleFemale,
            TribeName = string.IsNullOrWhiteSpace(jsonCivData.TribeName) ? tribe.Plural : jsonCivData.TribeName,
            Adjective = string.IsNullOrWhiteSpace(jsonCivData.Adjective) ? tribe.Adjective : jsonCivData.Adjective,
            Money = jsonCivData.Money,
            Science = jsonCivData.Science,
            ReseachingAdvance = researchingAdvance,
            ResearchGoal = researchGoal,
            AnarchyTurnsRemaining = Math.Max(0, jsonCivData.AnarchyTurnsRemaining ?? 0),
            Advances = jsonCivData.Advances ?? [],
            ScienceRate = jsonCivData.SciRate,
            PlayerType = jsonCivData.PlayerType,
            TaxRate = jsonCivData.TaxRate,
            Government = jsonCivData.GovernmentId,
            AllowedAdvanceGroups = tribe.AdvanceGroups ?? [AdvanceGroupAccess.CanResearch],
            FutureTechCount = jsonCivData.FutureTechCount,
            Patience = jsonCivData.Patience,
            Betrayals = jsonCivData.Betrayals,
            CasualtiesPerUnitType = jsonCivData.CasualtiesPerUnitType ?? [],
            Attitude = jsonCivData.Attitude ?? [],
            Reputation = jsonCivData.Reputation ?? [],
            Relations = HydrateRelations(jsonCivData.Relations, jsonCivData.CeaseFireTurns),
            PowerRating = jsonCivData.PowerRating?.ToList() ?? [],
            ThroneRoom = jsonCivData.ThroneRoom ?? new ThroneRoom()
        };
    }

    private static Relation?[] HydrateRelations(int[]? summaries, int[]? ceaseFireTurns)
    {
        if (summaries == null)
        {
            return [];
        }

        var relations = summaries.Select(summary =>
        {
            var relation = new Relation();
            relation.UpdateFrom(summary);
            return (Relation?)relation;
        }).ToArray();

        // The deadline rides beside the flags: a save that carries one puts the
        // absolute expiry turn back on the relation it belongs to. A save without
        // one leaves the relation's own -1, and ExpireCeaseFires counts from the
        // load turn as it always did.
        if (ceaseFireTurns != null)
        {
            for (var index = 0; index < relations.Length && index < ceaseFireTurns.Length; index++)
            {
                if (relations[index] != null)
                {
                    relations[index]!.CeaseFireTurn = ceaseFireTurns[index];
                }
            }
        }

        return relations;
    }
}
