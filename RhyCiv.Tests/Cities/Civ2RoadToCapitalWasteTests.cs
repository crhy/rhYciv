using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Moq;

namespace RhyCiv.Tests.Cities;

/// <summary>
/// Table-driven verification of the road-to-capital rule crhy/rhYciv#6 asks for,
/// from the sourced Apolyton 62524 thread ("The courthouse and a road to the
/// capital"): the courthouse multiplies corruption and waste by 1/2, and a road on
/// the path from the city to the capital multiplies waste by 2/3 and leaves
/// corruption alone. The courthouse acts first, the road second.
///
/// The worked example is a Despotism city four Civ II squares due south of its
/// capital (distance 4, difficulty 0), working a plains tile at trade 10 and
/// shields 20. Low organisation (Despotism) takes the -1 tile penalty, so trade
/// is 9 and shields 19:
///   corruption = 9 x 4 x 15/5 / 100 = 1.08 -> 1
///   waste      = 19 x 4 x 15/5 / 100 = 2.28 -> 2
/// with a road: waste = 2.28 x 2/3 = 1.52 -> 1, corruption stays 1;
/// with courthouse then road: waste = 2.28 x 1/2 x 2/3 = 0.76 -> 0,
/// corruption = 1.08 x 1/2 = 0.54 -> 0.
/// </summary>
public class Civ2RoadToCapitalWasteTests
{
    private const int Despotism = (int)GovernmentType.Despotism;

    private const int CapitalCol = 10;
    private const int CapitalRow = 4;
    private const int CityCol = 10;
    private const int CityRow = 12; // four Civ II squares due south (DistanceTo 8, halved)

    private static Rules BuildRules()
    {
        var rules = new Rules
        {
            Governments = new[]
            {
                new Government { Level = 0, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 0, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = 7 },
                new Government { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = 7 },
                new Government { Level = 2, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 },
                new Government { Level = 2, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = 7 }
            }
        };
        rules.Cosmic.FoodEatenPerTurn = 2;
        return rules;
    }

    private static (City city, City capital, Mock<IGame> game) BuildCity(
        bool courthouse, bool roadChain, bool brokenChain = false)
    {
        var rules = BuildRules();
        var civ = new Civilization { Id = 1, Government = Despotism };

        var map = new Map(false, 0) { XDim = 40, YDim = 20 };
        map.Tile = new Tile[40, 20];
        for (int y = 0; y < 20; y++)
        {
            for (int xIdx = 0; xIdx < 40; xIdx++)
            {
                int x = xIdx * 2 + y % 2;
                var tile = new Tile(x, y, new Terrain { Name = "Plains", Type = TerrainType.Plains, Specials = Array.Empty<Special>(), Defense = 100 }, 0, map, xIdx + y * 40, new bool[2]);
                tile.SetVisible(civ.Id);
                map.Tile[xIdx, y] = tile;
            }
        }

        var capitalTile = map.Tile[CapitalCol, CapitalRow];
        var capital = new City { Owner = civ, Location = capitalTile, Size = 1 };
        capital.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.Capital] = 0 } });
        civ.Cities.Add(capital);

        var cityTile = map.Tile[CityCol, CityRow];
        cityTile.Terrain.Food = 2;
        cityTile.Terrain.Shields = 20;
        cityTile.Terrain.Trade = 10;
        var city = new City { Owner = civ, Location = cityTile, Size = 1 };
        city.WorkedTiles.Add(cityTile);
        cityTile.CityHere = city;
        civ.Cities.Add(city);

        if (courthouse)
        {
            city.AddImprovement(new Improvement { Type = 2, Effects = { [Effects.ReduceCorruption] = 50 } });
        }

        if (roadChain)
        {
            // A roaded chain from the city up to the capital's square. The tiles
            // between are what the rule asks for; the two city squares themselves
            // are the ends of the path and need no road of their own.
            for (var y = CapitalRow + 1; y < CityRow; y++)
            {
                if (brokenChain && y >= 8)
                {
                    continue; // the stretch nearest the city is unroaded, so no road runs to it
                }

                map.Tile[CityCol, y].Improvements.Add(
                    new ConstructedImprovement { Improvement = ImprovementTypes.Road, Level = 0 });
            }
        }

        var game = new Mock<IGame>();
        game.Setup(g => g.Rules).Returns(rules);
        game.Setup(g => g.MaxDistance).Returns(100.0);
        game.Setup(g => g.AllCivilizations).Returns(new List<Civilization> { civ });
        game.SetupGet(g => g.DifficultyLevel).Returns(0);
        return (city, capital, game);
    }

    // (courthouse, road chain, broken chain, expected corruption, expected waste)
    public static IEnumerable<object[]> Cases()
    {
        yield return new object[] { false, false, false, 1, 2 }; // no road: waste 2.28 -> 2
        yield return new object[] { false, true, false, 1, 1 };  // road: 2.28 x 2/3 = 1.52 -> 1
        yield return new object[] { true, true, false, 0, 0 };   // courthouse then road: 0.76 -> 0
        yield return new object[] { false, true, true, 1, 2 };   // a gap in the chain: no reduction
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void RoadToCapital_ReducesWasteByTwoThirds_AndLeavesCorruptionAlone(
        bool courthouse, bool roadChain, bool brokenChain, int expectedCorruption, int expectedWaste)
    {
        var (city, _, game) = BuildCity(courthouse, roadChain, brokenChain);
        city.CalculateOutput(Despotism, game.Object);

        Assert.Equal(expectedCorruption, city.Corruption);
        Assert.Equal(expectedWaste, city.Waste);
    }

    // The road rule is about waste only: a roaded city keeps its full corruption.
    [Fact]
    public void RoadToCapital_LeavesCorruptionUntouched_KnownExample()
    {
        var (bare, _, bareGame) = BuildCity(courthouse: false, roadChain: false);
        bare.CalculateOutput(Despotism, bareGame.Object);
        var (roaded, _, roadedGame) = BuildCity(courthouse: false, roadChain: true);
        roaded.CalculateOutput(Despotism, roadedGame.Object);

        Assert.Equal(9, roaded.TileTrade);
        Assert.Equal(19, roaded.TotalProduction);
        Assert.Equal(bare.Corruption, roaded.Corruption); // 1 either way: the road spares waste, not corruption
        Assert.Equal(2, bare.Waste);
        Assert.Equal(1, roaded.Waste);
    }

    // The capital sits at distance 0 and is waste-free whether or not a road runs
    // to it; the rule is for provincial cities.
    [Fact]
    public void Capital_IsUnaffectedByTheRoadRule()
    {
        var (_, capital, game) = BuildCity(courthouse: false, roadChain: true);
        capital.CalculateOutput(Despotism, game.Object);
        Assert.Equal(0, capital.Corruption);
        Assert.Equal(0, capital.Waste);
    }
}