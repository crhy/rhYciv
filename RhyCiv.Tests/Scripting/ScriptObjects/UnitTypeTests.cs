using Model.Constants;
using Model.Core.Units;
using RhyCiv.Engine;
using RhyCiv.Engine.Scripting.ScriptObjects;
using RhyCiv.Engine.Units;
using Neo.IronLua;

namespace RhyCiv.Tests.Scripting.ScriptObjects;

public class UnitTypeTests
{
    [Fact]
    public void UnitType_Properties()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var def = game.Rules.UnitTypes.First();
        var api = new UnitType(def, game);

        Assert.Equal(def.Name, api.name);
        Assert.Equal(def.Attack, api.attack);
        Assert.Equal(def.Defense, api.defense);
        Assert.Equal(def.Cost, api.cost);
    }

    [Fact]
    public void AdvancedFlags_ShortBitmaskKeepsItsBitsAndClearsTheRest()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var def = game.Rules.UnitTypes.First();
        var api = new UnitType(def, game);
        def.IsEngineer = true;

        // Only bits 0 and 1 are set, so the decoded array is shorter than the
        // setter reads. It used to throw; padding must keep the bits that are set.
        api.advancedFlags = 0b11;

        Assert.True(def.Invisible);
        Assert.True(def.NonDispandable);
        Assert.False(def.UnbribaleBarb);
        Assert.False(def.IsEngineer);
    }

    [Fact]
    public void UnitType_Lua_Access()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var def = game.Rules.UnitTypes.First();
        def.Name = "Phalanx";
        var api = new UnitType(def, game);

        using var l = new Lua();
        var g = l.CreateEnvironment();
        g["ut"] = api;

        var result = g.DoChunk("return ut.name, ut.attack", "test.lua");
        Assert.Equal("Phalanx", (string)result[0]);
        Assert.Equal(def.Attack, (int)result[1]);
    }

    /// <summary>
    /// Which unit types are free of support under Fundamentalism, and the effects
    /// scripts read, are worked out once when the ruleset is parsed. Changing a type's
    /// flags through the API has to carry that derived state with them, or a scenario
    /// that hands a unit type the fanatics flag gets the behaviour it was parsed with.
    /// </summary>
    [Fact]
    public void SettingTheFreeSupportFlagMakesTheTypeFreeUnderFundamentalism()
    {
        var (game, _, civ) = ApiTestHarness.CreateGameAndAi();
        var def = FightingUnitWithoutFreeSupport(game);
        var unit = ApiTestHarness.CreateUnit(civ, def, ApiTestHarness.FindEmptyTile(game));

        Assert.DoesNotContain(def.Type, game.Rules.Governments[4].UnitTypesAlwaysFree);

        new UnitType(def, game).flags = 1 << 11;

        Assert.Contains(def.Type, game.Rules.Governments[4].UnitTypesAlwaysFree);
        Assert.True(unit.FreeSupport(game.Rules.Governments[4].UnitTypesAlwaysFree));
    }

    [Fact]
    public void ClearingTheFreeSupportFlagTakesTheTypeOffTheFreeList()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var def = game.Rules.UnitTypes.First(t => t.Flags.Length > 11 && t.Flags[11]);

        Assert.Contains(def.Type, game.Rules.Governments[4].UnitTypesAlwaysFree);

        new UnitType(def, game).flags = 0;

        Assert.DoesNotContain(def.Type, game.Rules.Governments[4].UnitTypesAlwaysFree);
    }

    [Fact]
    public void SettingTheFreeSupportFlagAddsTheEffectsScriptsRead()
    {
        var (game, _, _) = ApiTestHarness.CreateGameAndAi();
        var def = FightingUnitWithoutFreeSupport(game);
        var api = new UnitType(def, game);

        api.flags = 1 << 11;

        Assert.Equal(1, def.Effects[UnitEffect.Fanatics]);
        Assert.Equal(4, def.Effects[UnitEffect.FreeSupport]);

        api.flags = 0;

        Assert.False(def.Effects.ContainsKey(UnitEffect.Fanatics));
        Assert.False(def.Effects.ContainsKey(UnitEffect.FreeSupport));
    }

    /// <summary>A fighting unit no scenario has already marked as a fanatic.</summary>
    private static UnitDefinition FightingUnitWithoutFreeSupport(Game game) =>
        game.Rules.UnitTypes.First(t =>
            t.Flags.Length > 11 && !t.Flags[11] &&
            t.AIrole is not AiRoleType.Diplomacy and not AiRoleType.Trade);
}