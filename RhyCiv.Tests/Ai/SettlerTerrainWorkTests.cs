using System.Linq;
using RhyCiv.Engine;
using RhyCiv.Engine.Advances;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.Scripting.ScriptObjects;
using RhyCiv.Engine.Scripting.UnitActions;
using RhyCiv.Engine.Terrains;
using RhyCiv.Engine.UnitActions;
using RhyCiv.Tests.TestFiles;
using Model.Constants;
using Model.Core;
using Model.Core.Cities;
using Model.Core.Mapping;
using Model.Core.Units;
using Neo.IronLua;
using Xunit;

namespace RhyCiv.Tests.Ai;

/// What the default AI's settlers and engineers do with their land (issue #7).
/// <para>
/// The engine's own worker heuristic (<c>AiPlayer.SettlerAction</c>) knew how to
/// irrigate, mine, road and clear pollution, but <c>default.ai.lua</c> could not
/// reach it: its settler branch had a TODO where the improvements belonged, so a
/// computer civilisation founded cities and then wandered. <c>AiInterface.TerrainWork</c>
/// is now the worker half of that heuristic, and the script calls it.
/// </para>
/// <para>
/// The scenarios use the clean room map's own squares: (23,5) is Plains beside
/// the sea on the northern continent and takes irrigation, (25,5) is Plains with
/// no water beside it and takes only a road, and (22,22) is the southern
/// continent's best farmland square.
/// </para>
public class SettlerTerrainWorkTests
{
    [Fact]
    public void Settler_IrrigatesTheSquareBesideTheSea()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(23, 5);
        CreateFourCities(game, civ, (24, 4), (25, 5), (26, 4), (25, 3));
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Irrigation, improvement.Improvement.Id);
    }

    [Fact]
    public void Settler_CleansPollutionBeforeIrrigating()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(23, 5);
        CreateFourCities(game, civ, (24, 4), (25, 5), (26, 4), (25, 3));
        AddImprovement(game, home, ImprovementTypes.Pollution);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Pollution, improvement.Improvement.Id);
    }

    [Fact]
    public void Settler_RoadsAPlainSquareWithNoWaterBesideIt()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(25, 5);
        CreateFourCities(game, civ, (23, 5), (24, 4), (22, 4), (24, 6));
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Road, improvement.Improvement.Id);
    }

    [Fact]
    public void Engineer_RoadsTheSquareItStandsOn()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(25, 5);
        CreateFourCities(game, civ, (23, 5), (24, 4), (22, 4), (24, 6));
        var engineer = game.Rules.UnitTypes.First(t => t.IsEngineer);
        var unit = CreateUnit(civ, game, home, engineer);

        var action = WorkOn(game, aiPlayer, unit);

        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Road, improvement.Improvement.Id);
    }

    [Fact]
    public void Settler_MinesTheSquareTheRulesAllowMiningOn()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(25, 5);
        CreateFourCities(game, civ, (23, 5), (24, 4), (22, 4), (24, 6));
        home.Terrain = game.Rules.Terrains[home.Z].First(t => t.CanMine != -2);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Mining, improvement.Improvement.Id);
    }

    [Fact]
    public void Settler_RoadsInsteadOfMiningOverExistingIrrigation()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(25, 5);
        CreateFourCities(game, civ, (23, 5), (24, 4), (22, 4), (24, 6));
        home.Terrain = game.Rules.Terrains[home.Z].First(t => t.CanMine != -2);
        AddImprovement(game, home, ImprovementTypes.Irrigation);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        // Mining sits in the same exclusive group as the irrigation already on
        // the square, so the worker roads instead of undoing its own work.
        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Road, improvement.Improvement.Id);
    }

    [Fact]
    public void Settler_LeavesAFinishedRoadAloneUntilTheRailroadTechIsHad()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(25, 5);
        CreateFourCities(game, civ, (23, 5), (24, 4), (22, 4), (24, 6));
        AddImprovement(game, home, ImprovementTypes.Road);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        // Nothing left to do on the square, so no improvement is chosen.
        Assert.IsNotType<BuildImprovementAction>(action);
    }

    [Fact]
    public void Settler_UpgradesARoadToARailroadOnceTheTechIsHad()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(25, 5);
        CreateFourCities(game, civ, (23, 5), (24, 4), (22, 4), (24, 6));
        AddImprovement(game, home, ImprovementTypes.Road);
        game.GiveAdvance((int)AdvanceType.Railroad, civ);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        var improvement = Assert.IsType<BuildImprovementAction>(action);
        Assert.Equal(ImprovementTypes.Road, improvement.Improvement.Id);
    }

    [Fact]
    public void Settler_StepsTowardWorkInsideItsCityRadius()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(23, 3);
        CreateFourCities(game, civ, (24, 4), (25, 5), (26, 4), (25, 3));
        AddImprovement(game, home, ImprovementTypes.Road);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        // The square itself is finished, so the settler takes a step towards the
        // nearest square of the civilisation's own land that wants work: the
        // step lands on one of the city radius's workable squares.
        var move = Assert.IsType<MoveAction>(action);
        Assert.True(move.Tile != home, "the settler stayed put");
        Assert.True(civ.Cities.Any(city => city.Location.CityRadius().Contains(move.Tile)),
            $"the step to ({move.Tile.X},{move.Tile.Y}) left the civilisation's own land");
        Assert.NotNull(TerrainImprovementFunctions.PickWork(game, unit, move.Tile, cleanOnly: false));
    }

    [Fact]
    public void Settler_MovesToABetterCitySiteOutsideTheRadius()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(22, 22);
        var cities = CreateFourCities(game, civ, (24, 4), (25, 5), (26, 4), (25, 3));

        // Every square the cities' radii reach is finished, so the worker has no
        // step towards work to take, and no city is near the southern square:
        // the settler goes looking for a site instead.
        foreach (var city in cities)
            foreach (var tile in city.Location.CityRadius())
                if (tile != null)
                {
                    AddImprovement(game, tile, ImprovementTypes.Irrigation);
                    AddImprovement(game, tile, ImprovementTypes.Road);
                }

        AddImprovement(game, home, ImprovementTypes.Irrigation);
        AddImprovement(game, home, ImprovementTypes.Road);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        // (20,22) is the most fertile square the settler can reach.
        var move = Assert.IsType<MoveAction>(action);
        Assert.Equal(20, move.Tile.X);
        Assert.Equal(22, move.Tile.Y);
    }

    [Fact]
    public void Settler_ExpandsBeforeImprovingWhileTheEmpireIsSmall()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(23, 5);
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        // No cities yet, so the settler is still expanding: no improvement is
        // chosen, and the script's city-site branch takes over.
        Assert.IsNotType<BuildImprovementAction>(action);
        var move = Assert.IsType<MoveAction>(action);
        Assert.True(move.Tile.Fertility > home.Fertility,
            $"the settler moved to ({move.Tile.X},{move.Tile.Y}) with fertility {move.Tile.Fertility}, not better than ({home.X},{home.Y}) at {home.Fertility}");
    }

    [Fact]
    public void Settler_StandingOnItsOwnCitySquare_Wanders()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var cityTile = game.Maps[0].TileC2(24, 4);
        CreateFourCities(game, civ, (24, 4), (25, 5), (26, 4), (25, 3));
        var unit = CreateUnit(civ, game, cityTile, SettlerType(game));

        var action = WorkOn(game, aiPlayer, unit);

        // A city square takes no improvement; the settler walks on.
        Assert.IsType<MoveAction>(action);
    }

    [Fact]
    public void Settler_IrrigatesToTheSameChoiceEveryTime()
    {
        var first = IrrigationChoice();
        var second = IrrigationChoice();

        Assert.Equal(first, second);
    }

    // The irrigation scenario built twice; nothing in the worker draws a random
    // number, so the chosen improvement is the same both times.
    private static int IrrigationChoice()
    {
        var (game, aiPlayer, civ) = CreateGameAndAi();
        var home = game.Maps[0].TileC2(23, 5);
        CreateFourCities(game, civ, (24, 4), (25, 5), (26, 4), (25, 3));
        var unit = CreateUnit(civ, game, home, SettlerType(game));

        var improvement = Assert.IsType<BuildImprovementAction>(WorkOn(game, aiPlayer, unit));
        return improvement.Improvement.Id;
    }

    private static UnitAction? WorkOn(Game game, AiPlayer aiPlayer, Unit unit)
    {
        var result = aiPlayer.Ai.Call(AiEvent.UnitOrdersNeeded, new LuaTable { { "Unit", new UnitApi(unit, game) } });
        return UnwrapLuaResult(result) as UnitAction;
    }

    private static (Game game, AiPlayer aiPlayer, Civilization civ) CreateGameAndAi()
    {
        var (game, _, _) = CleanRoomGameFactory.CreateGame();

        var civ = game.AllCivilizations.First(c => c.PlayerType != PlayerType.Barbarians);
        var aiPlayer = (AiPlayer)game.Players[civ.Id];

        return (game, aiPlayer, civ);
    }

    private static UnitDefinition SettlerType(Game game) =>
        game.Rules.UnitTypes.First(t => t.AIrole == AiRoleType.Settle && !t.IsEngineer);

    private static City[] CreateFourCities(Game game, Civilization civ, params (int x, int y)[] spots)
    {
        var cities = new City[spots.Length];
        for (var i = 0; i < spots.Length; i++)
        {
            var (x, y) = spots[i];
            var tile = game.Maps[0].TileC2(x, y);
            var city = new City
            {
                Owner = civ,
                WhoBuiltIt = civ,
                Name = "Testopolis",
                Size = 1,
                Location = tile,
                X = tile.X,
                Y = tile.Y,
                MapIndex = tile.Z
            };

            tile.CityHere = city;
            civ.Cities.Add(city);
            game.AllCities.Add(city);
            cities[i] = city;
        }

        return cities;
    }

    private static void AddImprovement(Game game, Tile tile, int improvementId)
    {
        var improvement = game.TerrainImprovements[improvementId];
        var terrain = improvement.AllowedTerrains[tile.Z].FirstOrDefault(t => t.TerrainType == (int)tile.Type)
                      ?? improvement.AllowedTerrains[tile.Z].First();
        tile.AddImprovement(improvement, terrain, 0, game.Rules.Terrains[tile.Z], null);
    }

    private static Unit CreateUnit(Civilization civ, Game game, Tile tile, UnitDefinition type)
    {
        var unit = new Unit
        {
            Id = civ.Units.Count,
            Owner = civ,
            TypeDefinition = type,
            CurrentLocation = tile,
            X = tile.X,
            Y = tile.Y,
            MapIndex = tile.Z
        };

        civ.Units.Add(unit);
        return unit;
    }

    private static object? UnwrapLuaResult(object? result)
    {
        if (result is LuaResult { Count: > 0 } luaResult)
        {
            return luaResult[0];
        }

        return result;
    }
}