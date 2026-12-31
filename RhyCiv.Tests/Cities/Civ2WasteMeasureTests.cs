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

/// <summary>
/// The waste figures rhYciv#129 asks to be set beside Civ II's, at the one
/// position the comparison doc has actually measured against Civilization II --
/// tradesave.sav, A.D. 1700, turn 196 -- and under the two governments the issue
/// names, Despotism and Monarchy, with Republic kept as the government the doc
/// table was traced under.
///
/// Kells and Carmarthen sit four columns and six rows from the capital, the same
/// offset the corruption measurement uses, so the engine stores tile X doubled
/// and Utilities.DistanceTo reads 10 for that offset (an 8 by 6 doubled triangle).
/// ComputeDistanceFactor halves it -- 5, the distance in Civ II map squares --
/// and adds the difficulty term only under governments whose Level is below 1, so
/// the difficulty is chieftain (0) and every government here reads distance 5.
///
/// Each city carries the shields and support the doc table gives it. Under
/// Despotism the organisation level is 0 and the low-organisation rule takes a
/// shield off every worked square worth three or more, so the terrain figure is
/// one higher there to reach the same total; under Monarchy and Republic it is
/// the figure the city screen shows.
///
///     city            shields / support / waste base   Despotism  Monarchy  Republic
///     Kells           9 / 2 / 7                        1          0         0
///     Carmarthen      8 / 2 / 6                        0          0         0
///     Kells, distance 16 (the Math.Min clamp)          3          1         0
///
/// Waste = (totalSheilds - support) * min(16, distance) * TenTen / 100, floored,
/// with the sourced TenTen factors (Apolyton 62524): Despotism 15/5, Monarchy
/// 15/12, Republic 15/24.
/// </summary>
public class Civ2WasteMeasureTests
{
    private const int CapitalCol = 10;
    private const int CapitalRow = 4;
    // Four columns and six rows away, as Kells and Carmarthen sit from the
    // capital in tradesave.sav.
    private const int MeasureCol = CapitalCol + 4;
    private const int MeasureRow = CapitalRow + 6;
    // Sixteen columns east of the capital on the same row: stored X 52 against
    // the capital's 20, a flat-earth distance of 32, which halved is exactly the
    // Math.Min(16, distance) clamp waste reaches.
    private const int DistantCol = CapitalCol + 16;
    private const int DistantRow = CapitalRow;

    private static Government Despotism() => new()
        { Level = 0, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 };

    private static Government Monarchy() => new()
        { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 };

    private static Government Republic() => new()
        { Level = 2, SettlersConsumption = 0, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = -1 };

    private static (Mock<IGame> game, Civilization civ, Map map) SetupMeasure(int government)
    {
        var rules = new Rules
        {
            Governments = new[]
            {
                Despotism(),
                Despotism(), // index 1
                Monarchy(),  // index 2
                new Government { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = 0 },
                new Government { Level = 1, SettlersConsumption = 1, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = 0 },
                Republic(), // index 5
                new Government { Level = 2, SettlersConsumption = 0, UnitTypesAlwaysFree = Array.Empty<int>(), Distance = 0 }
            }
        };
        rules.Cosmic.FoodEatenPerTurn = 2;
        // The civ's own government, not the index passed to CalculateOutput, is
        // what the organisation level reads, so the two must agree.
        var civ = new Civilization { Id = 1, Government = government };
        // Flat earth, so a city sixteen columns east measures 32 and not the
        // wrapped 8; the corruption measurement holds on both kinds.
        var map = new Map(true, 0) { XDim = 40, YDim = 12 };
        map.Tile = new Tile[40, 12];
        for (int y = 0; y < 12; y++)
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
        // Chieftain: the difficulty term the sources keep at zero under Monarchy
        // and Republic is added under Despotism, so 0 leaves the distance at 5.
        game.SetupGet(g => g.DifficultyLevel).Returns(0);
        return (game, civ, map);
    }

    private static City AddCity(Mock<IGame> game, Civilization civ, Map map, int col, int row,
        int terrainShields, bool capital)
    {
        var tile = map.Tile[col, row];
        tile.Terrain.Food = 2;
        tile.Terrain.Shields = terrainShields;
        tile.Terrain.Trade = 4;
        var city = new City { Owner = civ, Location = tile, Size = 1 };
        city.WorkedTiles.Add(tile);
        tile.CityHere = city;
        if (capital)
        {
            city.AddImprovement(new Improvement { Type = 1, Effects = { [Effects.Capital] = 0 } });
        }
        // Two units that need support, so Support is 2 as the doc table gives it.
        civ.Units.AddRange(new[]
        {
            new Unit { Owner = civ, HomeCity = city, TypeDefinition = new UnitDefinition { Flags = new bool[20] } },
            new Unit { Owner = civ, HomeCity = city, TypeDefinition = new UnitDefinition { Flags = new bool[20] } }
        });
        civ.Cities.Add(city);
        return city;
    }

    // Despotism, Level 0: the low-organisation rule takes a shield off the worked
    // square, so the terrain carries one more to still show 9 shields.
    private static int TerrainShieldsFor(int government, int shields) =>
        government == 1 ? shields + 1 : shields;

    // Kells in tradesave.sav: 9 shields, 2 in support, 7 as the waste base, four
    // columns and six rows from the capital.
    private static (Mock<IGame> game, City city) Kells(int government)
    {
        var (game, civ, map) = SetupMeasure(government);
        AddCity(game, civ, map, CapitalCol, CapitalRow, TerrainShieldsFor(government, 9), capital: true);
        var city = AddCity(game, civ, map, MeasureCol, MeasureRow, TerrainShieldsFor(government, 9), capital: false);
        return (game, city);
    }

    [Fact]
    public void Kells_UnderDespotism_WastesOneShield()
    {
        var (game, city) = Kells(1);
        city.CalculateOutput(1, game.Object);

        Assert.Equal(9, city.TotalProduction);
        Assert.Equal(2, city.Support);
        // 7 * min(16, 5) * 15/5 / 100 = 1.05 -> 1
        Assert.Equal(1, city.Waste);
        Assert.Equal(6, city.Production);
    }

    [Fact]
    public void Kells_UnderMonarchy_WastesNone()
    {
        var (game, city) = Kells(2);
        city.CalculateOutput(2, game.Object);

        Assert.Equal(9, city.TotalProduction);
        // 7 * 5 * 15/12 / 100 = 0.4375 -> 0
        Assert.Equal(0, city.Waste);
        Assert.Equal(7, city.Production);
    }

    // The government the doc's trade table was traced under, and the one figure
    // there already agrees on: 9 shields, 2 support, 7 production.
    [Fact]
    public void Kells_UnderRepublic_ProducesTheSevenTheDocShows()
    {
        var (game, city) = Kells(5);
        city.CalculateOutput(5, game.Object);

        Assert.Equal(9, city.TotalProduction);
        // 7 * 5 * 15/24 / 100 = 0.21875 -> 0
        Assert.Equal(0, city.Waste);
        Assert.Equal(7, city.Production);
    }

    // Carmarthen in tradesave.sav: 8 shields, 2 in support, 6 production.
    [Fact]
    public void Carmarthen_UnderDespotism_WastesNone()
    {
        var (game, civ, map) = SetupMeasure(1);
        AddCity(game, civ, map, CapitalCol, CapitalRow, TerrainShieldsFor(1, 9), capital: true);
        var city = AddCity(game, civ, map, MeasureCol, MeasureRow, TerrainShieldsFor(1, 8), capital: false);
        city.CalculateOutput(1, game.Object);

        Assert.Equal(8, city.TotalProduction);
        // 6 * 5 * 15/5 / 100 = 0.9 -> 0
        Assert.Equal(0, city.Waste);
        Assert.Equal(6, city.Production);
    }

    [Fact]
    public void Carmarthen_UnderMonarchy_WastesNone()
    {
        var (game, civ, map) = SetupMeasure(2);
        AddCity(game, civ, map, CapitalCol, CapitalRow, TerrainShieldsFor(2, 9), capital: true);
        var city = AddCity(game, civ, map, MeasureCol, MeasureRow, TerrainShieldsFor(2, 8), capital: false);
        city.CalculateOutput(2, game.Object);

        Assert.Equal(8, city.TotalProduction);
        // 6 * 5 * 15/12 / 100 = 0.375 -> 0
        Assert.Equal(0, city.Waste);
        Assert.Equal(6, city.Production);
    }

    // The case the issue asks for: a city far enough to reach the clamp, under
    // the two governments it names. Sixteen columns east is distance 16 after
    // halving, so min(16, distance) stops moving and waste grows no further.
    [Fact]
    public void DistantCity_UnderDespotism_WastesThree()
    {
        var (game, civ, map) = SetupMeasure(1);
        AddCity(game, civ, map, CapitalCol, CapitalRow, TerrainShieldsFor(1, 9), capital: true);
        var city = AddCity(game, civ, map, DistantCol, DistantRow, TerrainShieldsFor(1, 9), capital: false);
        city.CalculateOutput(1, game.Object);

        Assert.Equal(9, city.TotalProduction);
        // 7 * min(16, 16) * 15/5 / 100 = 3.36 -> 3
        Assert.Equal(3, city.Waste);
        Assert.Equal(4, city.Production);
    }

    [Fact]
    public void DistantCity_UnderMonarchy_WastesOne()
    {
        var (game, civ, map) = SetupMeasure(2);
        AddCity(game, civ, map, CapitalCol, CapitalRow, TerrainShieldsFor(2, 9), capital: true);
        var city = AddCity(game, civ, map, DistantCol, DistantRow, TerrainShieldsFor(2, 9), capital: false);
        city.CalculateOutput(2, game.Object);

        Assert.Equal(9, city.TotalProduction);
        // 7 * 16 * 15/12 / 100 = 1.4 -> 1
        Assert.Equal(1, city.Waste);
        Assert.Equal(6, city.Production);
    }
}