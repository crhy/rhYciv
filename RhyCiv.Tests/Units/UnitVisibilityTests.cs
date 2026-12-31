using RhyCiv.Engine.Enums;
using RhyCiv.Engine.MapObjects;
using RhyCiv.Engine.Units;
using Model.Constants;
using Model.Core;
using Model.Core.Mapping;
using Model.Core.Units;

namespace RhyCiv.Tests.Units;

/// <summary>
/// Who can see a unit on the map. Civ II hides a submarine from civilisations that
/// have no ship which can spot it nearby (Civilopedia: "most units cannot see it
/// until it attacks"); every other unit is seen by anybody whose map shows the
/// square.
/// </summary>
public class UnitVisibilityTests
{
    [Fact]
    public void ASubmarineIsHiddenFromACivilisationWithNoSpotter()
    {
        var (sub, viewer, _) = World();

        Assert.False(UnitVisibility.IsVisibleTo(sub, viewer.Id));
    }

    [Fact]
    public void ASpottingShipOnTheSquareRevealsTheSubmarine()
    {
        var (sub, viewer, tile) = World();
        Spotter(viewer, tile);

        Assert.True(UnitVisibility.IsVisibleTo(sub, viewer.Id));
    }

    [Fact]
    public void ASpottingShipBesideTheSquareRevealsTheSubmarine()
    {
        var (sub, viewer, tile) = World();
        Spotter(viewer, tile.Neighbours().First());

        Assert.True(UnitVisibility.IsVisibleTo(sub, viewer.Id));
    }

    [Fact]
    public void TheOwnersOwnUnitIsAlwaysSeen()
    {
        var (sub, _, _) = World();

        Assert.True(UnitVisibility.IsVisibleTo(sub, sub.Owner.Id));
    }

    [Fact]
    public void AnyOtherUnitIsSeenByEverybody()
    {
        var (sub, viewer, _) = World();
        sub.TypeDefinition.Flags[3] = false;

        Assert.True(UnitVisibility.IsVisibleTo(sub, viewer.Id));
    }

    private static (Unit Submarine, Civilization Viewer, Tile Tile) World()
    {
        var map = new Map(true, 0) { Tile = new Tile[4, 4], XDim = 4, YDim = 4 };
        var terrain = new Terrain { Type = TerrainType.Ocean, MoveCost = 1, Specials = [] };
        for (var x = 0; x < map.XDim; x++)
        for (var y = 0; y < map.YDim; y++)
        {
            map.Tile[x, y] = new Tile(x * 2 + y % 2, y, terrain, 1, map, x, new bool[2]);
        }

        var owner = new Civilization { Id = 0, TribeName = "Americans" };
        var viewer = new Civilization { Id = 1, TribeName = "Romans" };

        var tile = map.Tile[2, 2];
        var submarine = new Unit
        {
            Owner = owner,
            Dead = false,
            X = tile.X,
            Y = tile.Y,
            CurrentLocation = tile,
            TypeDefinition = new UnitDefinition
            {
                Name = "Submarine",
                Domain = UnitGas.Sea,
                Move = 2,
                Attack = 3,
                Defense = 2,
                Flags = Enumerable.Repeat(false, 20).ToArray(),
            },
        };
        // The submarine's own flag: Civ II's "submarine advantages/disadvantages"
        // bit, which is what makes the boat a submarine at all.
        submarine.TypeDefinition.Flags[3] = true;
        tile.UnitsHere.Add(submarine);
        owner.Units.Add(submarine);

        return (submarine, viewer, tile);
    }

    private static void Spotter(Civilization viewer, Tile tile)
    {
        var spotter = new Unit
        {
            Owner = viewer,
            Dead = false,
            X = tile.X,
            Y = tile.Y,
            CurrentLocation = tile,
            TypeDefinition = new UnitDefinition
            {
                Name = "Destroyer",
                Domain = UnitGas.Sea,
                Move = 3,
                Attack = 2,
                Defense = 3,
                Flags = Enumerable.Repeat(false, 20).ToArray(),
            },
        };
        // The anti-submarine flag: the one ship class Civ II lets see a boat.
        spotter.TypeDefinition.Flags[4] = true;
        tile.UnitsHere.Add(spotter);
        viewer.Units.Add(spotter);
    }
}