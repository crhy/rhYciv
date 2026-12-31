using System.Reflection;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.GameRules;
using Model.Core.Mapping;
using Model.Core.Units;
using Moq;
using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Tests.TestFiles;

namespace RhyCiv.Tests.Cities;

/// <summary>
/// Pins for the issue #28 buildings whose effect arrived as a data value or a
/// happiness-pass read rather than a dedicated effect, so nothing else could
/// silently drop them again.
/// <para>
/// The Recycling Center, the Hydro and the Nuclear Plant carry their Civ II
/// industrial-pollution divisors as <see cref="Effects.IndustrialPollutionModifier"/>
/// values in improvements.lua (Recycling 2 -> divisor 3, Hydro/Nuclear 1 ->
/// divisor 2). <see cref="CityExtensions"/> turns the summed modifiers into the
/// divisor in CalculatePollution; these tests read the divisor off the loaded
/// rules and check the arithmetic the script promises. The Democracy half of
/// the Police Station's field-unhappiness relief (CityHappiness.UsesFieldRelief)
/// had no test of its own -- only the Republic case was pinned -- so it is
/// pinned here too.
/// </para>
/// </summary>
public class Issue28EffectPins
{
    // Production high enough that every divisor still leaves pollution above
    // zero: 90 / 3 - 20 = 10, 90 / 2 - 20 = 25, and the bare 90 - 20 = 70.
    private const int Production = 90;

    [Fact]
    public void RecyclingCentreDividesIndustrialPollutionByThree()
    {
        var (_, _, rules) = CleanRoomGameFactory.CreateGame();
        var recycling = rules.Improvements[(int)ImprovementType.RecyclCentre];

        // The script's data is what the divisor comes from: modifier 2 reads as
        // divisor 3 (1 + modifier) in CalculatePollution.
        Assert.Equal(2, recycling.Effects[Effects.IndustrialPollutionModifier]);

        var (_, city, _) = CreatePollutionCity();

        Assert.Equal(70, PollutionOf(city));

        city.AddImprovement(recycling);
        Assert.Equal(10, PollutionOf(city));
    }

    [Fact]
    public void HydroPlantHalvesIndustrialPollution()
    {
        var (_, _, rules) = CleanRoomGameFactory.CreateGame();
        var hydro = rules.Improvements[(int)ImprovementType.HydroPlant];

        Assert.Equal(1, hydro.Effects[Effects.IndustrialPollutionModifier]);

        var (_, city, _) = CreatePollutionCity();
        city.AddImprovement(hydro);

        Assert.Equal(25, PollutionOf(city));
    }

    [Fact]
    public void NuclearPlantHalvesIndustrialPollution()
    {
        var (_, _, rules) = CleanRoomGameFactory.CreateGame();
        var nuclear = rules.Improvements[(int)ImprovementType.NuclearPlant];

        Assert.Equal(1, nuclear.Effects[Effects.IndustrialPollutionModifier]);

        var (_, city, _) = CreatePollutionCity();
        city.AddImprovement(nuclear);

        Assert.Equal(25, PollutionOf(city));
    }

    /// <summary>
    /// Civ II relieves field/war unhappiness under Republic and Democracy; the
    /// Republic half was pinned in CityHappinessTests, the Democracy half had
    /// none. Democracy charges two unhappy citizens per deployed combat unit
    /// (no first-unit relief), and the Police Station takes one off that rate:
    /// two units in the field go from 4 unhappy to 2. The city is size 5 so the
    /// clamp at city size does not mask the halved figure.
    /// </summary>
    [Fact]
    public void DemocracyPoliceStationHalvesFieldUnhappiness()
    {
        var (game, city, civ) = CreateFieldUnhappyCity(size: 5);
        civ.Government = (int)GovernmentType.Democracy;

        var fieldTile = city.Location.Map.Tile[0, 0];
        AddWarrior(civ, city, fieldTile);
        AddWarrior(civ, city, fieldTile);

        Assert.Equal(4, city.CalculateHappiness(game.Object).UnhappyCitizens);

        city.AddImprovement(new Improvement { Type = (int)ImprovementType.PoliceStat });

        Assert.Equal(2, city.CalculateHappiness(game.Object).UnhappyCitizens);
    }

    private static (Mock<IGame> Game, City City, Civilization Civ) CreatePollutionCity()
    {
        var civ = new Civilization { Id = 1 };
        var city = new City { Owner = civ, Size = 10, Production = Production, Name = "Test" };
        var game = new Mock<IGame>();
        return (game, city, civ);
    }

    private static int PollutionOf(City city)
    {
        // CalculatePollution is private static; the suite reaches it the same
        // way CityExtensionsTests.CalculatePollution_Cases does.
        var method = typeof(CityExtensions).GetMethod(
            "CalculatePollution", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return (int)method.Invoke(null, new object[] { city })!;
    }

    private static (Mock<IGame> Game, City City, Civilization Civ) CreateFieldUnhappyCity(int size)
    {
        var rules = new Rules
        {
            Governments = Enumerable.Range(0, 7).Select(_ => new Government()).ToArray()
        };
        // Small enough city, small enough empire: no size or riot unhappiness,
        // so the field penalty is the only source.
        rules.Cosmic.CitySizeUnhappyChieftain = 7;
        rules.Cosmic.RiotFactor = 14;

        var map = new Map(flat: false, index: 0)
        {
            XDim = 10,
            YDim = 10,
            Tile = new Tile[10, 10]
        };
        var terrain = new Terrain
        {
            Name = "Plains",
            Type = TerrainType.Plains,
            Defense = 100,
            Specials = []
        };
        for (var y = 0; y < map.YDim; y++)
        {
            for (var x = 0; x < map.XDim; x++)
            {
                map.Tile[x, y] = new Tile(2 * x + y % 2, y, terrain, 0, map, x, new bool[2]);
            }
        }

        var civ = new Civilization
        {
            Id = 1,
            Government = (int)GovernmentType.Despotism,
            PlayerType = PlayerType.Local,
            Advances = new bool[100],
            TaxRate = 40,
            ScienceRate = 60
        };
        var city = new City
        {
            Owner = civ,
            WhoBuiltIt = civ,
            Location = map.Tile[4, 4],
            Size = size,
            Name = "Test City"
        };
        city.Location.CityHere = city;
        civ.Cities.Add(city);

        var game = new Mock<IGame>();
        game.SetupGet(g => g.Rules).Returns(rules);
        game.SetupGet(g => g.DifficultyLevel).Returns((int)DifficultyType.Chieftain);
        game.SetupGet(g => g.Maps).Returns([map]);
        return (game, city, civ);
    }

    private static Unit AddWarrior(Civilization civ, City homeCity, Tile location)
    {
        var unit = new Unit
        {
            Owner = civ,
            HomeCity = homeCity,
            TypeDefinition = new UnitDefinition
            {
                Attack = 1,
                Defense = 1,
                Flags = new bool[20]
            },
            CurrentLocation = location
        };
        civ.Units.Add(unit);
        return unit;
    }
}