using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;
using Moq;

namespace RhyCiv.Tests.Cities;

public class CityExtensionsTests
{
    private (Mock<IGame> game, Rules rules, Civilization civ, Map map) SetupGame()
    {
        var rules = new Rules
        {
            Governments =
            [
                new Government { Level = 0, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 0, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 1, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 1, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 2, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 2, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 }
            ]
        };
        rules.Cosmic.FoodEatenPerTurn = 2;
        var civ = new Civilization { Id = 1, Government = 0 };
        // Use a larger map to get a reasonable ScaleFactor
        var map = new Map(true, 5) { XDim = 40, YDim = 10 }; // ScaleFactor = 400 / 4000 = 0.1
        map.Tile = new Tile[40, 10];
        for (int y = 0; y < 10; y++)
        {
            for (int x_idx = 0; x_idx < 40; x_idx++)
            {
                int x = x_idx * 2 + y % 2;
                var tile = new Tile(x, y, new Terrain { Name = "Plains", Type = TerrainType.Plains, Specials = Array.Empty<Special>(), Defense = 100 }, 0, map, x_idx + y * 40, new bool[2]);
                tile.SetVisible(civ.Id);
                map.Tile[x_idx, y] = tile;
            }
        }
        var game = new Mock<IGame>();
        game.Setup(g => g.Rules).Returns(rules);
        game.Setup(g => g.MaxDistance).Returns(100.0);
        game.Setup(g => g.AllCivilizations).Returns(new List<Civilization> { civ });
        return (game, rules, civ, map);
    }

    [Fact]
    public void GetPopulation_ReturnsCorrectValue()
    {
        var city = new City { Size = 1 };
        Assert.Equal(10000, city.GetPopulation());
        city.Size = 3;
        // 1*10000 + 2*10000 + 3*10000 = 60000
        Assert.Equal(60000, city.GetPopulation());
    }

    [Fact]
    public void GetOrganizationLevel_ReturnsCorrectValue()
    {
        var (_, rules, civ, _) = SetupGame();
        var city = new City { Owner = civ };

        // Anarchy and Despotism sit at level 0, and a celebration does not lift
        // them: Civ II's celebration bonus is Republic / Democracy only
        // (CIV2-PARITY-DEEP-AUDIT CE3), so the low-organisation tile penalty
        // stays through We Love the King Day.
        Assert.Equal(0, city.GetOrganizationLevel(rules));

        city.WeLoveKingDay = true;
        Assert.Equal(0, city.GetOrganizationLevel(rules));

        civ.Government = 5; // Republic, Level 2
        city.WeLoveKingDay = false;
        Assert.Equal(2, city.GetOrganizationLevel(rules));

        city.WeLoveKingDay = true;
        Assert.Equal(3, city.GetOrganizationLevel(rules));

        civ.Government = 2; // Monarchy, Level 1
        Assert.Equal(1, city.GetOrganizationLevel(rules));
    }

    [Fact]
    public void IsNextToOcean_ReturnsCorrectValue()
    {
        var (_, _, _, map) = SetupGame();
        var tile = map.Tile[1, 1];
        var city = new City { Location = tile };
        
        Assert.False(city.IsNextToOcean());
        
        // (0, 1) is a neighbor of (1, 1) in staggered grid
        map.Tile[0, 1].Terrain = new Terrain { Type = TerrainType.Ocean };
        Assert.True(city.IsNextToOcean());
    }

    [Fact]
    public void IsNextToRiver_ReturnsCorrectValue()
    {
        var (_, _, _, map) = SetupGame();
        var tile = map.Tile[1, 1];
        var city = new City { Location = tile };
        
        Assert.False(city.IsNextToRiver());
        
        // (0, 1) is a neighbor of (1, 1)
        map.Tile[0, 1].River = true;
        Assert.True(city.IsNextToRiver());
    }

    [Fact]
    public void SetUnitSupport_CalculatesSupportCorrectly()
    {
        var (_, rules, civ, _) = SetupGame();
        var city = new City { Owner = civ, Size = 2 };
        var govt = rules.Governments[0];
        govt.NumberOfFreeUnitsPerCity = 1;
        
        var unit1 = new Unit { Owner = civ, HomeCity = city, TypeDefinition = new UnitDefinition { Flags = new bool[20] } };
        var unit2 = new Unit { Owner = civ, HomeCity = city, TypeDefinition = new UnitDefinition { Flags = new bool[20] } };
        city.SupportedUnits.AddRange(new[] { unit1, unit2 });
        civ.Units.AddRange(new[] { unit1, unit2 });
        
        city.SetUnitSupport(govt);
        
        Assert.False(unit1.NeedsSupport); // First unit is free
        Assert.True(unit2.NeedsSupport);  // Second unit needs support
        
        govt.NumberOfFreeUnitsPerCity = -1; // -1 means city size
        city.SetUnitSupport(govt);
        Assert.False(unit1.NeedsSupport);
        Assert.False(unit2.NeedsSupport);
    }

    [Fact]
    public void CityWithSupportTroopsFlagForcesEveryUnitToNeedSupport()
    {
        // The per-city "support troops" option (#158) grants this city no free
        // support at all, so even a government that frees as many units as the
        // city has size (-1) leaves every homed unit on support.
        var (_, rules, civ, _) = SetupGame();
        var city = new City { Owner = civ, Size = 2, SupportTroopsInCity = true };
        var govt = rules.Governments[0];
        govt.NumberOfFreeUnitsPerCity = -1;

        var unit1 = new Unit { Owner = civ, HomeCity = city, TypeDefinition = new UnitDefinition { Flags = new bool[20] } };
        var unit2 = new Unit { Owner = civ, HomeCity = city, TypeDefinition = new UnitDefinition { Flags = new bool[20] } };
        civ.Units.AddRange(new[] { unit1, unit2 });

        city.SetUnitSupport(govt);

        Assert.True(unit1.NeedsSupport);
        Assert.True(unit2.NeedsSupport);
    }

    [Fact]
    public void GetFoodStorage_ReturnsCorrectValue()
    {
        var city = new City();
        Assert.Equal(0, city.GetFoodStorage());
        
        var storage1 = new Improvement { Type = 1, Effects = { [Effects.FoodStorage] = 50 } };
        city.AddImprovement(storage1);
        Assert.Equal(50, city.GetFoodStorage());
        
        var storage2 = new Improvement { Type = 2, Effects = { [Effects.FoodStorage] = 50 } };
        city.AddImprovement(storage2);
        Assert.Equal(100, city.GetFoodStorage());
        
        // Test with invalid total storage (> 100)
        var storage3 = new Improvement { Type = 3, Effects = { [Effects.FoodStorage] = 10 } };
        city.OrderedImprovements.Clear();
        city.AddImprovement(storage1);
        city.AddImprovement(storage2);
        city.AddImprovement(storage3);
        // Sum is 110, so it should take Max of valid ones (50)
        Assert.Equal(50, city.GetFoodStorage());
    }

    [Fact]
    public void CalculateOutput_SimpleCase()
    {
        var (game, rules, civ, map) = SetupGame();
        var tile = map.Tile[1, 1];
        tile.Terrain.Food = 2;
        tile.Terrain.Shields = 1;
        tile.Terrain.Trade = 1;
        tile.Terrain.Defense = 100;
        
        var city = new City { Owner = civ, Location = tile, Size = 1 };
        city.WorkedTiles.Add(tile);
        civ.Cities.Add(city);
        
        city.CalculateOutput(0, game.Object);
        
        Assert.Equal(2, city.FoodProduction);
        Assert.Equal(1, city.TotalProduction);
        // No capital in the game, so the distance defaults to MaxDistance and
        // caps at 32 for corruption / 16 for waste (rhYciv#127):
        // corruption = 1 * 32 * (15/4) / 100 = 1.2 -> 1; waste = 1 * 16 * (15/4) / 100 = 0.6 -> 0.
        Assert.Equal(0, city.Trade); // 1 - 1
        Assert.Equal(0, city.Waste);
        Assert.Equal(1, city.Corruption);
        Assert.Equal(1, city.Production); // TotalProduction (1) - Support (0) - Waste (0)
        Assert.Equal(2, city.FoodConsumption); // Size (1) * FoodEatenPerTurn (2)
        Assert.Equal(0, city.SurplusHunger);
    }

    [Fact]
    public void CalculateOutput_WithFactory_AppliesProductionBonus()
    {
        var (game, rules, civ, map) = SetupGame();
        var tile = map.Tile[1, 1];
        tile.Terrain.Food = 2;
        // Kept below the despotism-style per-tile penalty threshold (>= 3) so the
        // bonus under test is the only thing separating this from the simple case.
        tile.Terrain.Shields = 2;
        tile.Terrain.Trade = 1;
        tile.Terrain.Defense = 100;

        var city = new City { Owner = civ, Location = tile, Size = 1 };
        city.WorkedTiles.Add(tile);
        civ.Cities.Add(city);
        // Capital, so distance-based waste/corruption is zero and does not
        // obscure the production multiplier under test.
        city.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.Capital] = 0 } });
        city.AddImprovement(new Improvement { Type = 15, Effects = { [Effects.ProductionMultiplier] = 50 } });

        city.CalculateOutput(0, game.Object);

        // Factory: base 2 shields * (100 + 50) / 100 = 3.
        Assert.Equal(3, city.TotalProduction);
        Assert.Equal(3, city.Production);
    }

    [Fact]
    public void CalculatePollution_Cases()
    {
        var (game, rules, civ, map) = SetupGame();
        var city = new City { Owner = civ, Size = 10, Production = 30 };
        
        // We use reflection because CalculatePollution is private static
        var calculatePollutionMethod = typeof(CityExtensions).GetMethod("CalculatePollution", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(calculatePollutionMethod);

        // Case 1: No improvements
        // Industrial: (30 / 1) - 20 = 10.
        // Population: modifier = 0.
        // Total = 10.
        var result = (int)calculatePollutionMethod.Invoke(null, new object[] { city });
        Assert.Equal(10, result);
        
        // Case 2: With industrial pollution elimination
        city.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.EliminateIndustrialPollution] = 1 } });
        result = (int)calculatePollutionMethod.Invoke(null, new object[] { city });
        Assert.Equal(0, result);
        
        // Case 3: With population pollution modifier
        city.OrderedImprovements.Clear();
        city.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.EliminateIndustrialPollution] = 1 } });
        city.AddImprovement(new Improvement { Type = 2, Effects = { [Effects.PopulationPollutionModifier] = 2 } });
        // Industrial: 0.
        // Population: 10 * 2 / 4 = 5.
        // Total = 5.
        result = (int)calculatePollutionMethod.Invoke(null, new object[] { city });
        Assert.Equal(5, result);
    }

    [Fact]
    public void CalculateOutput_WithCorruptionAndWaste()
    {
        var (game, rules, civ, map) = SetupGame();
        var cityTile = map.Tile[1, 1];
        var city = new City { Owner = civ, Location = cityTile, Size = 1 };
        civ.Cities.Add(city);
        
        // Use a fixed distance for government
        rules.Governments[0].Distance = 10;
        
        cityTile.Terrain.Trade = 100;
        cityTile.Terrain.Shields = 100;
        city.WorkedTiles.Add(cityTile);
        
        // Distance fixed at 10 squares for this government; there is no map
        // scale term (rhYciv#127).
        // Trade = 99 (low organization).
        // corruption = 99 * 10 * (15/4) / 100 = 37.125 -> 37.
        // waste = 99 * 10 * (15/4) / 100 = 37.125 -> 37.
        
        city.CalculateOutput(0, game.Object);
        
        Assert.Equal(37, city.Corruption);
        Assert.Equal(37, city.Waste);
        Assert.Equal(62, city.Trade); // 99 - 37
        Assert.Equal(62, city.Production); // 99 - 37
    }

    [Fact]
    public void AutoAddDistributionWorkers_AddsCorrectTiles()
    {
        var (game, rules, civ, map) = SetupGame();
        var cityTile = map.Tile[1, 1]; // coords [1, 1], X=3, Y=1
        var city = new City { Owner = civ, Location = cityTile, Size = 2 };
        cityTile.CityHere = city;
        city.WorkedTiles.Add(cityTile);
        cityTile.WorkedBy = city;
        
        // Neighbors of (1, 1) [coords]
        // [0, 1] is one of them.
        var neighbor = map.Tile[0, 1];
        neighbor.Terrain.Food = 4; // High food
        neighbor.Terrain.Specials = Array.Empty<Special>();
        neighbor.SetVisible(civ.Id);
        
        city.AutoAddDistributionWorkers(rules);
        
        Assert.Contains(neighbor, city.WorkedTiles);
        Assert.Equal(city, neighbor.WorkedBy);
    }

    [Fact]
    public void ShrinkAndGrowCity_WorksCorrectly()
    {
        var (game, rules, civ, map) = SetupGame();
        var cityTile = map.Tile[1, 1];
        var city = new City { Owner = civ, Location = cityTile, Size = 1 };
        cityTile.CityHere = city;
        city.WorkedTiles.Add(cityTile);
        cityTile.WorkedBy = city;
        civ.Cities.Add(city);

        // High food neighbor to ensure AutoAdd works
        var neighbor = map.Tile[0, 1];
        neighbor.Terrain.Food = 4;
        neighbor.SetVisible(civ.Id);

        city.GrowCity(game.Object);
        Assert.Equal(2, city.Size);
        // Total worked tiles should be Size + 1 = 3
        Assert.Equal(3, city.WorkedTiles.Count);

        city.ShrinkCity(game.Object);
        Assert.Equal(1, city.Size);
        // Size + 1 = 2
        Assert.Equal(2, city.WorkedTiles.Count);
    }

    [Fact]
    public void AutoRemoveWorkersDistribution_RemovesSpecialistBeforeMapWorker()
    {
        var (_, rules, civ, map) = SetupGame();
        var cityTile = map.Tile[1, 1];
        var workerTile = map.Tile[0, 1];
        var city = new City
        {
            Owner = civ,
            Location = cityTile,
            Size = 1,
            NoOfSpecialistsx4 = 4
        };
        cityTile.WorkedBy = city;
        workerTile.WorkedBy = city;

        city.AutoRemoveWorkersDistribution(rules);

        Assert.Equal(0, city.NoOfSpecialistsx4);
        Assert.Equal(city, workerTile.WorkedBy);
    }

    [Fact]
    public void AutoAddDistributionWorkers_LeavesSpecialistsOffMap()
    {
        var (_, rules, civ, map) = SetupGame();
        var cityTile = map.Tile[1, 1];
        var city = new City
        {
            Owner = civ,
            Location = cityTile,
            Size = 2,
            NoOfSpecialistsx4 = 4
        };
        cityTile.CityHere = city;
        cityTile.WorkedBy = city;

        foreach (var tile in cityTile.CityRadius())
        {
            tile.SetVisible(civ.Id);
        }

        city.AutoAddDistributionWorkers(rules);

        Assert.Equal(2, city.WorkedTiles.Count);
    }

    [Fact]
    public void GetSaleValue_IsAGoldPieceForEveryShieldItCost()
    {
        // Cost is in shields -- a Temple is 40, and production charges exactly
        // that -- so the sale pays 40 whatever the shield box's row size.
        var (_, rules, _, _) = SetupGame();
        rules.Cosmic.RowsShieldBox = 12;
        var improvement = new Improvement { Cost = 40 };

        Assert.Equal(40, improvement.GetSaleValue(rules));
    }

    [Fact]
    public void TransferConstructionProgress_MovesProgressAndWakesCoworker()
    {
        var (_, _, civ, map) = SetupGame();
        var tile = map.Tile[1, 1];
        var improvement = new TerrainImprovement { Id = 4 };
        var coworker = new Unit
        {
            Owner = civ,
            CurrentLocation = tile,
            Building = improvement.Id,
            Counter = 6,
            Order = (int)OrderType.BuildRoad
        };
        var worker = new Unit
        {
            Owner = civ,
            CurrentLocation = tile,
            Building = improvement.Id,
            Counter = 2
        };

        worker.TransferConstructionProgress(improvement);

        Assert.Equal(8, worker.Counter);
        Assert.Equal(0, coworker.Counter);
        Assert.Equal(0, coworker.Building);
        Assert.Equal((int)OrderType.NoOrders, coworker.Order);
    }

    private City BuildWorkingCity(Map map, Civilization civ, int size)
    {
        var location = map.Tile[10, 4];
        var city = new City { Owner = civ, Location = location, Size = size, Name = "Test" };
        location.CityHere = city;
        location.WorkedBy = city;
        return city;
    }

    [Fact]
    public void MakeSpecialist_TakesACitizenOffTheLand()
    {
        var (game, rules, civ, map) = SetupGame();
        var city = BuildWorkingCity(map, civ, 4);
        city.AutoAddDistributionWorkers(rules);

        var workedBefore = city.WorkedTiles.Count;

        Assert.True(city.MakeSpecialist(rules));
        Assert.Equal(4, city.NoOfSpecialistsx4);
        Assert.Equal(workedBefore - 1, city.WorkedTiles.Count);
        // The freed citizen becomes an entertainer.
        Assert.Equal(PeopleType.Elvis, city.GetSpecialistTypes().Single());
    }

    [Fact]
    public void MakeSpecialist_NeverGivesUpTheCityCentre()
    {
        var (game, rules, civ, map) = SetupGame();
        var city = BuildWorkingCity(map, civ, 1);
        city.AutoAddDistributionWorkers(rules);

        Assert.True(city.MakeSpecialist(rules));
        Assert.Contains(city.Location, city.WorkedTiles);
    }

    [Fact]
    public void MakeSpecialist_StopsWhenEveryCitizenIsASpecialist()
    {
        var (game, rules, civ, map) = SetupGame();
        var city = BuildWorkingCity(map, civ, 2);
        city.AutoAddDistributionWorkers(rules);

        Assert.True(city.MakeSpecialist(rules));
        Assert.True(city.MakeSpecialist(rules));
        Assert.False(city.MakeSpecialist(rules));
        Assert.Equal(2, city.NoOfSpecialistsx4 / 4);
    }

    [Fact]
    public void MakeWorker_PutsASpecialistBackOnTheLand()
    {
        var (game, rules, civ, map) = SetupGame();
        var city = BuildWorkingCity(map, civ, 3);
        city.AutoAddDistributionWorkers(rules);
        var workedBefore = city.WorkedTiles.Count;

        Assert.True(city.MakeSpecialist(rules));
        Assert.True(city.MakeWorker(rules));

        Assert.Equal(0, city.NoOfSpecialistsx4);
        Assert.Equal(workedBefore, city.WorkedTiles.Count);
    }

    [Fact]
    public void MakeWorker_DoesNothingWithoutASpecialist()
    {
        var (game, rules, civ, map) = SetupGame();
        var city = BuildWorkingCity(map, civ, 3);
        city.AutoAddDistributionWorkers(rules);

        Assert.False(city.MakeWorker(rules));
    }

    // -----------------------------------------------------------------------
    //  Waste and corruption, pinned across every government and distance (#129)
    //
    //  Waste has never been set beside Civ II's figure on any position under any
    //  government, and it shares ComputeDistanceFactor with corruption, whose
    //  distance term #127 shows is about three times too large. Civ II is not on
    //  this machine, so what lands is the table this game produces today -- since
    //  rhYciv#6 that is the sourced TenTen table (Apolyton 62524), keyed by
    //  government rather than by the ruleset index -- in the same shape
    //  RHYCIV_REPORT prints beside "shields", "support", "waste" and "production"
    //  (RaylibUI/Main.AutoStart.cs) and that can be put next to a Civ II city
    //  screen. A later change to the shared distance factor then shows up as a
    //  diff in these tests instead of a silent change in the numbers a player is
    //  shown.
    //
    //  One city in every case, on a map whose ScaleFactor is 1.0 so a government's
    //  Distance is already the effective distance factor:
    //
    //    * one worked square worth 102 shields / 100 trade / 5 food;
    //    * the civ sits under Despotism (index 1, Level 0 in the shipped ruleset)
    //      and the organisation level comes from the civ's own government, not from
    //      the index passed to CalculateOutput, so the yields never move between
    //      cases: the low-organisation penalty gives 101 shields, 99 trade, 4 food;
    //    * one unit that needs support, so Support is 1, the waste base
    //      (totalSheilds - Support) is exactly 100 and the corruption base
    //      (totalTrade) is 99;
    //    * no improvements, no wonders, no trade routes.
    //
    //  At distance 16 -- the Math.Min(16, distance) clamp -- that gives today:
    //
    //    government          waste   corruption
    //    Anarchy (0)            60      59
    //    Despotism (1)          48      47
    //    Monarchy (2)           20      39
    //    Communism (3)           0       0
    //    Fundamentalism (4)      0       0
    //    Republic (5)           10      29
    //    Democracy (6)           0       0
    //
    //  which is 15 / 4 (Anarchy), 15 / 5 (Despotism), 15 / 6 corruption and
    //  15 / 12 waste (Monarchy), 15 / 8 corruption and 15 / 24 waste (Republic)
    //  applied to the 99-trade and 100-shield bases, each floored once at the
    //  end; Communism, Fundamentalism and Democracy pay nothing under the
    //  sourced table.
    // -----------------------------------------------------------------------

    private (Mock<IGame> game, Rules rules, Civilization civ, City city) WasteFixture(int distance)
    {
        var rules = new Rules
        {
            Governments =
            [
                // The shipped ruleset's seven governments in its own order, with
                // the Level RulesParser gives each index. Every one carries this
                // case's fixed Distance, so the government index is the only thing
                // moving the figures.
                new Government { Name = "Anarchy", Level = 0, Distance = distance, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Despotism", Level = 0, Distance = distance, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Monarchy", Level = 1, Distance = distance, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Communism", Level = 1, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Fundamentalism", Level = 1, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Republic", Level = 2, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() },
                new Government { Name = "Democracy", Level = 2, Distance = distance, SettlersConsumption = 2, UnitTypesAlwaysFree = Array.Empty<int>() }
            ]
        };

        var civ = new Civilization { Id = 1, Government = 1 }; // Despotism
        var map = new Map(true, 5) { XDim = 40, YDim = 100 }; // ScaleFactor = 4000 / 4000 = 1.0
        map.Tile = new Tile[40, 100];
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                var tile = new Tile(x, y, new Terrain
                {
                    Name = "Plains",
                    Type = TerrainType.Plains,
                    Specials = Array.Empty<Special>(),
                    Defense = 100
                }, 0, map, x + y * 40, new bool[2]);
                tile.SetVisible(civ.Id);
                map.Tile[x, y] = tile;
            }
        }

        var location = map.Tile[10, 4];
        location.Terrain.Food = 5;
        location.Terrain.Shields = 102;
        location.Terrain.Trade = 100;

        var city = new City { Owner = civ, Location = location, Size = 4, Name = "Wastebase" };
        location.CityHere = city;
        // Setting WorkedBy puts the square in WorkedTiles by itself, so it is
        // added nowhere else.
        location.WorkedBy = city;
        civ.Cities.Add(city);

        // NeedsSupport defaults to true, so this is the one unit the city pays for.
        civ.Units.Add(new Unit { Owner = civ, HomeCity = city,
            TypeDefinition = new UnitDefinition { Flags = new bool[20] } });

        var game = new Mock<IGame>();
        game.Setup(g => g.Rules).Returns(rules);
        game.Setup(g => g.MaxDistance).Returns(100.0);
        game.Setup(g => g.AllCivilizations).Returns(new List<Civilization> { civ });
        return (game, rules, civ, city);
    }

    [Fact]
    public void WasteUnderEveryGovernment()
    {
        var (game, rules, _, city) = WasteFixture(16);
        var waste = new List<int>();

        for (var government = 0; government < rules.Governments.Length; government++)
        {
            city.CalculateOutput(government, game.Object);
            waste.Add(city.Waste);
        }

        Assert.Equal(new[] { 60, 48, 20, 0, 0, 10, 0 }, waste);

        // The fixture overrides the shipped ruleset's own Distance values, which
        // are 0 for Communism (Cosmic.CommunismEquivalentPalaceDistance) and for
        // Democracy -- see RulesParser.DefaultDistanceFromIndex -- so in a real
        // game under those two the distance branch is skipped and both waste and
        // corruption are 0 however far the city is from the palace.
        rules.Governments[3].Distance = 0;
        rules.Governments[6].Distance = 0;
        foreach (var government in new[] { 3, 6 })
        {
            city.CalculateOutput(government, game.Object);
            Assert.Equal(0, city.Waste);
            Assert.Equal(0, city.Corruption);
        }
    }

    [Fact]
    public void CorruptionUnderEveryGovernment()
    {
        // The same fixture: #127's suspect distance term feeds both figures, so
        // both are pinned together and move together.
        var (game, rules, _, city) = WasteFixture(16);
        var corruption = new List<int>();

        for (var government = 0; government < rules.Governments.Length; government++)
        {
            city.CalculateOutput(government, game.Object);
            corruption.Add(city.Corruption);
        }

        Assert.Equal(new[] { 59, 47, 39, 0, 0, 29, 0 }, corruption);
    }

    [Fact]
    public void WasteGrowsWithDistanceThenClamps()
    {
        var (game, rules, civ, city) = WasteFixture(1);
        var wasteByDistance = new List<int>();

        for (var distance = 1; distance <= 24; distance++)
        {
            rules.Governments[1].Distance = distance; // Despotism, ScaleFactor 1.0
            city.CalculateOutput(1, game.Object);
            wasteByDistance.Add(city.Waste);
        }

        // Rises every step up to the clamp: 3, 6, 9 ... 45 for distances 1..15.
        for (var distance = 1; distance < 16; distance++)
        {
            Assert.True(wasteByDistance[distance] > wasteByDistance[distance - 1],
                $"waste must still grow from distance {distance} to {distance + 1}, " +
                $"got {wasteByDistance[distance - 1]} then {wasteByDistance[distance]}");
        }

        // Math.Min(16, distance) in CityExtensions flattens everything from 16 on:
        // 100 * 16 * (15 / 5) / 100 = 48 for Despotism, and distances 17..24 pay
        // exactly that.
        Assert.Equal(48, wasteByDistance[15]);
        for (var distance = 17; distance <= 24; distance++)
        {
            Assert.Equal(wasteByDistance[15], wasteByDistance[distance - 1]);
        }

        // Every distance above came from the fixed branch, where the government
        // carries a Distance. The other one is a government whose Distance is -1
        // -- Anarchy, Despotism, Monarchy, Fundamentalism and Republic in the
        // shipped ruleset -- which measures the city from its owner's palace.
        // Pinned as well, so a change to that measurement lands as a diff rather
        // than a quiet move in what the player is shown: since rhYciv#127
        // Utilities.DistanceTo is the true Euclidean distance on a flat map (it
        // used to return the square, #127's "roughly three times too large"), a
        // palace three rows away measures 3, ComputeDistanceFactor halves it to
        // 1.5, and 1.5 is the distance both figures are read from.
        var palace = new City { Owner = civ, Location = city.Location.Map.Tile[10, 7], Size = 1 };
        palace.Location.CityHere = palace;
        palace.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.Capital] = 0 } });
        civ.Cities.Add(palace);

        rules.Governments[1].Distance = -1;
        city.CalculateOutput(1, game.Object);

        // waste 100 * min(16, 1.5) * 15/5 / 100 = 4.5 -> 4
        // corruption 99 * min(32, 1.5) * 15/5 / 100 = 4.455 -> 4
        Assert.Equal(4, city.Waste);
        Assert.Equal(4, city.Corruption);
    }

    [Fact]
    public void WasteIsZeroForTheCapital()
    {
        var (game, rules, _, city) = WasteFixture(16);
        city.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.Capital] = 0 } });

        city.CalculateOutput(1, game.Object);

        // ComputeDistanceFactor returns 0 for a capital, and the whole distance
        // branch -- waste and corruption alike -- is skipped.
        Assert.Equal(0, city.Waste);
        Assert.Equal(0, city.Corruption);
        Assert.Equal(101, city.TotalProduction);
        Assert.Equal(100, city.Production);
    }

    [Fact]
    public void ProductionAccountsForWaste()
    {
        var (game, rules, _, city) = WasteFixture(16);
        var production = new List<int>();

        for (var government = 0; government < rules.Governments.Length; government++)
        {
            city.CalculateOutput(government, game.Object);
            Assert.Equal(city.TotalProduction - city.Support - city.Waste, city.Production);
            production.Add(city.Production);
        }

        // 101 shields, one unit in support, and the waste table above come off:
        // what the shield box shows is the city's production with waste taken out.
        Assert.Equal(new[] { 40, 52, 80, 100, 100, 90, 100 }, production);

        // The same identity holds for the capital, where waste is 0.
        city.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.Capital] = 0 } });
        city.CalculateOutput(1, game.Object);
        Assert.Equal(city.TotalProduction - city.Support - city.Waste, city.Production);
        Assert.Equal(100, city.Production);
    }
}
