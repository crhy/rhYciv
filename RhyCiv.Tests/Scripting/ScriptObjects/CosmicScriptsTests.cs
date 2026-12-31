using RhyCiv.Engine;
using RhyCiv.Engine.Enums;
using Model.Core.Cities;
using Model.Core.Mapping;
using Neo.IronLua;

namespace RhyCiv.Tests.Scripting.ScriptObjects;

/// <summary>
/// The aqueduct and sewer growth caps are tied to the improvements configured
/// through the cosmic script API rather than to the hardcoded Aqueduct / Sewer
/// System improvement ids. The defaults keep today's behaviour byte-for-byte;
/// a scenario that remaps the improvement must move the cap with it.
/// </summary>
public class CosmicScriptsTests
{
    [Fact]
    public void DefaultsPointAtTheHardcodedAqueductAndSewerImprovements()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);

        Assert.Equal((int)ImprovementType.Aqueduct, cosmic.aqueductImprovement);
        Assert.Equal((int)ImprovementType.SewerSystem, cosmic.sewerImprovement);
    }

    [Fact]
    public void ByDefaultACityStallsAtTheAqueductCapUntilTheAqueductIsBuilt()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);
        cosmic.sizeAquaduct = 8;
        cosmic.sizeSewer = 12;

        var city = new City { Size = 8 };
        Assert.False(city.CanGrow(game.Rules));

        city.OrderedImprovements.Add((int)ImprovementType.Aqueduct, Improvement((int)ImprovementType.Aqueduct));
        Assert.True(city.CanGrow(game.Rules));
    }

    [Fact]
    public void ByDefaultACityStallsAtTheSewerCapUntilTheSewerIsBuilt()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);
        cosmic.sizeAquaduct = 8;
        cosmic.sizeSewer = 12;

        var city = new City { Size = 12 };
        city.OrderedImprovements.Add((int)ImprovementType.Aqueduct, Improvement((int)ImprovementType.Aqueduct));
        Assert.False(city.CanGrow(game.Rules));

        city.OrderedImprovements.Add((int)ImprovementType.SewerSystem, Improvement((int)ImprovementType.SewerSystem));
        Assert.True(city.CanGrow(game.Rules));
    }

    [Fact]
    public void CanGrowHonoursTheConfiguredAqueductImprovementNotTheHardcodedOne()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);
        cosmic.sizeAquaduct = 8;
        cosmic.sizeSewer = 12;
        cosmic.aqueductImprovement = 42;

        var city = new City { Size = 8 };
        // The hardcoded Aqueduct no longer lifts the cap once the improvement is remapped...
        city.OrderedImprovements.Add((int)ImprovementType.Aqueduct, Improvement((int)ImprovementType.Aqueduct));
        Assert.False(city.CanGrow(game.Rules));

        // ...but the configured improvement does.
        city.OrderedImprovements.Add(42, Improvement(42));
        Assert.True(city.CanGrow(game.Rules));
    }

    [Fact]
    public void CanGrowHonoursTheConfiguredSewerImprovementNotTheHardcodedOne()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);
        cosmic.sizeAquaduct = 8;
        cosmic.sizeSewer = 12;
        cosmic.aqueductImprovement = 42;
        cosmic.sewerImprovement = 43;

        var city = new City { Size = 12 };
        city.OrderedImprovements.Add(42, Improvement(42));
        // The hardcoded Sewer System is ignored now that the improvement is remapped...
        city.OrderedImprovements.Add((int)ImprovementType.SewerSystem, Improvement((int)ImprovementType.SewerSystem));
        Assert.False(city.CanGrow(game.Rules));

        // ...and the configured sewer lifts the cap.
        city.OrderedImprovements.Add(43, Improvement(43));
        Assert.True(city.CanGrow(game.Rules));
    }

    [Fact]
    public void ScenarioLuaCanSetTheConfiguredImprovements()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);

        using var l = new Lua();
        var env = l.CreateEnvironment();
        env["cosmic"] = cosmic;

        var result = env.DoChunk(
            "cosmic.aqueductImprovement = 42; cosmic.sewerImprovement = 43; return cosmic.aqueductImprovement, cosmic.sewerImprovement",
            "test.lua");

        Assert.Equal(42, (int)result[0]);
        Assert.Equal(43, (int)result[1]);
        Assert.Equal(42, game.Rules.Cosmic.AqueductImprovementType);
        Assert.Equal(43, game.Rules.Cosmic.SewerImprovementType);
    }

    /// <summary>
    /// The common movement multiplier is the yardstick every terrain and unit
    /// allowance is measured against, so raising it has to carry the rest with it:
    /// a road that cost a third of a movement point still costs a third, a railway
    /// stays free, and every unit type's allowance scales.
    /// </summary>
    [Fact]
    public void RaisingTheRoadMultiplier_KeepsEachTerrainItsShareOfAPoint()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);

        Assert.Equal(3, game.Rules.Cosmic.MovementMultiplier);

        cosmic.roadMultiplier = 6;

        Assert.Equal(6, game.Rules.Cosmic.MovementMultiplier);
        Assert.Equal(2, game.Rules.Cosmic.RoadMovement);
        Assert.Equal(0, game.Rules.Cosmic.RailroadMovement);
    }

    [Fact]
    public void RaisingTheRoadMultiplier_ScalesEveryUnitsAllowance()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var before = game.Rules.UnitTypes.Select(type => type.Move).ToArray();

        new CosmicScripts(game).roadMultiplier = 6;

        Assert.Equal(before.Select(move => move * 2).ToArray(),
            game.Rules.UnitTypes.Select(type => type.Move).ToArray());
    }

    [Fact]
    public void RaisingTheRoadMultiplier_MovesTheCostBuiltIntoRoads()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var road = game.TerrainImprovements[ImprovementTypes.Road];
        var tile = game.Maps[0].Tile[0, 0];
        tile.EffectsList.Add(new ActiveEffect(
            new TerrainImprovementAction
            {
                Target = ImprovementConstants.Movement,
                Action = ImprovementActions.Set,
                Value = 1
            },
            source: ImprovementTypes.Road));

        new CosmicScripts(game).roadMultiplier = 6;

        Assert.Equal(2, RoadMovement(road));
        Assert.Equal(2, tile.EffectsList.Single(effect => effect.Source == ImprovementTypes.Road).Value);
    }

    [Fact]
    public void TheRoadMultiplier_RejectsAValueThatWouldLeaveUnitsWithoutMovement()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var cosmic = new CosmicScripts(game);
        var moves = game.Rules.UnitTypes.Select(type => type.Move).ToArray();

        cosmic.roadMultiplier = 0;
        cosmic.roadMultiplier = -2;

        Assert.Equal(3, game.Rules.Cosmic.MovementMultiplier);
        Assert.Equal(moves, game.Rules.UnitTypes.Select(type => type.Move).ToArray());
    }

    [Fact]
    public void ScenarioLuaCanSetTheRoadMultiplier()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();

        using var l = new Lua();
        var env = l.CreateEnvironment();
        env["cosmic"] = new CosmicScripts(game);

        var result = env.DoChunk("cosmic.roadMultiplier = 6; return cosmic.roadMultiplier", "test.lua");

        Assert.Equal(6, (int)result[0]);
        Assert.Equal(6, game.Rules.Cosmic.MovementMultiplier);
    }

    private static int RoadMovement(TerrainImprovement improvement) =>
        improvement.Levels[0].Effects.Single(effect => effect.Target == ImprovementConstants.Movement).Value;

    private static Improvement Improvement(int type) =>
        new() { Type = type, Name = type.ToString() };
}
