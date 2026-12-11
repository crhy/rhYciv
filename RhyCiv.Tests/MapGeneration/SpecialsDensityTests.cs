using Model.Core;
using Model.Core.GameRules;
using Model.Core.Mapping;
using RhyCiv.Engine;
using RhyCiv.Engine.IO;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Tests.TestFiles;
using RhyCiv.UI.Classic.Rules;
using System.Reflection;

namespace RhyCiv.Tests.MapGeneration;

/// <summary>
/// rq08 item 5 (rhY, 2026-12-10): "Whales sit on most ocean tiles near land; sheep and
/// huts are on a large share of land tiles. Count specials per 100 tiles on seed 1337
/// and compare with Civ II's rate (about 1 special per 3x3 block pattern, huts about
/// 1 per 32 tiles; check the ruleset and the generator). Report the numbers; adjust
/// only if the generator departs from the ruleset."
/// <para>
/// The generator places specials and huts with the formulas Tile.cs carries from
/// Civ II (the Civfanatics resource formula and the apolyton hut hash), and the
/// ruleset sets no density of its own, so the numbers below are a measurement, not
/// a target: they pin the rate the shipped generator produces on the seed rhY
/// reviewed, and any later change that cranks the density has to argue past them.
/// The map is generated through the same path autostart uses -- FastRandom(1337),
/// the standalone ruleset, 50x80, five civs -- so the counted world is the one the
/// rq08 screenshots were taken from.
/// </para>
/// <remarks>
/// The range here is measured rather than chosen. On seed 1337 the generator placed
/// 259 specials on 4000 tiles (6.47/100, every formula hit resolving to a named
/// resource) and 42 huts on 1206 land tiles (3.48/100 land, about 1 per 29 land
/// tiles against Civ II's 1 per 32). Ocean specials came to 6.26/100 ocean tiles,
/// and only 17 of the 2794 ocean tiles held one at all that touches land -- whales
/// follow the same position lattice as everything else, not the coastlines. These
/// are the numbers rhY was shown for rq08 item 5; the generator departs from neither
/// the Civ II formulas nor the ruleset, which set no density of their own.
/// </remarks>
/// </summary>
public class SpecialsDensityTests
{
    [Fact]
    public async Task Seed1337SpecialsAndHutsStayAtTheCivIiRate()
    {
        var ruleset = new Ruleset(
            "rhYciv specials density",
            new Dictionary<string, string> { ["Source"] = "SpecialsDensityTests" },
            CleanRoomGameFactory.StandaloneDirectory,
            CleanRoomGameFactory.ScriptsDirectory);
        Labels.UpdateLabels(ruleset);
        var rules = RulesParser.ParseRules(ruleset);

        var config = new GameInitializationConfig
        {
            Random = new FastRandom(1337),
            Rules = rules,
            WorldSize = [50, 80],
            NumberOfCivs = 5,
            QuickStart = true,
            BarbarianActivity = 1,
            DifficultyLevel = 2
        };

        // CompleteConfig reads the static ConfigObject, so point it at this config
        // exactly as autostart does: the opponent civs it picks draw on the same
        // FastRandom(1337) stream before GenerateMap takes the resource seed, and
        // skipping that would count a different world than the screenshots show.
        var configField = typeof(Initialization)
            .GetField("_config", BindingFlags.NonPublic | BindingFlags.Static)!;
        configField.SetValue(null, config);
        try
        {
            config.PlayerCiv = Initialization.MakeCivilization(config, rules.Leaders[0], true, 1);
            config.Gender = config.PlayerCiv.LeaderGender;
            Initialization.CompleteConfig();

            var maps = await MapGenerator.GenerateMap(config);
            var map = Assert.Single(maps);
            var tiles = map.Tile.Cast<Tile>().Where(tile => tile != null).ToArray();

            var total = tiles.Length;
            var land = tiles.Count(tile => tile.Type != TerrainType.Ocean);
            var ocean = total - land;
            var formula = tiles.Count(tile => tile.Special != -1);
            var drawn = tiles.Count(tile => tile.SpecialsName != null);
            var huts = tiles.Count(tile => tile.HasGoodyHut);
            var oceanSpecials = tiles.Count(tile =>
                tile.Type == TerrainType.Ocean && tile.SpecialsName != null);
            var nearLandSpecials = tiles.Count(tile =>
                tile.Type == TerrainType.Ocean && tile.SpecialsName != null &&
                map.DirectNeighbours(tile, true)
                    .Any(neighbour => neighbour != null && neighbour.Type != TerrainType.Ocean));

            Console.Error.WriteLine(
                $"seed 1337 map {map.XDim}x{map.YDim} = {total} tiles, " +
                $"land {land} ({100.0 * land / total:F1}%), ocean {ocean}");
            Console.Error.WriteLine(
                $"specials: formula {formula} ({100.0 * formula / total:F2}/100 tiles), " +
                $"drawn {drawn} ({100.0 * drawn / total:F2}/100 tiles)");
            Console.Error.WriteLine(
                $"huts: {huts} ({100.0 * huts / Math.Max(1, land):F2}/100 land, " +
                $"{100.0 * huts / total:F2}/100 tiles)");
            Console.Error.WriteLine(
                $"ocean specials: {oceanSpecials} ({100.0 * oceanSpecials / Math.Max(1, ocean):F2}/100 ocean), " +
                $"of which {nearLandSpecials} touch land " +
                $"({100.0 * nearLandSpecials / Math.Max(1, ocean):F2}/100 ocean)");
            foreach (var group in tiles.Where(tile => tile.SpecialsName != null)
                         .GroupBy(tile => tile.SpecialsName!)
                         .OrderByDescending(group => group.Count()))
            {
                Console.Error.WriteLine(
                    $"  {group.Key,-12} {group.Count(),5} ({100.0 * group.Count() / total:F2}/100 tiles)");
            }

            Assert.Equal(4000, total);
            Assert.InRange(100.0 * formula / total, 4.5, 8.0);
            Assert.InRange(100.0 * drawn / total, 3.0, 9.0);
            Assert.InRange(100.0 * huts / Math.Max(1, land), 1.5, 5.0);
            Assert.InRange(100.0 * oceanSpecials / Math.Max(1, ocean), 0.0, 12.0);
        }
        finally
        {
            Initialization.ClearInitializationConfig();
        }
    }
}