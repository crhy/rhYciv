using RhyCiv.Engine;
using RhyCiv.Engine.Diplomacy;
using Model.Core;
using Model.Core.Cities;

namespace RhyCiv.Tests.Diplomacy;

/// <summary>
/// The Eiffel Tower and the United Nations raise how every other civilisation
/// regards their owner (Civilopedia: "rival leaders view your nation more
/// favourably"; "exceptional diplomatic influence"). The docs give no number, so
/// each active wonder adds twenty-five points to Civ II's hundred-point scale.
/// </summary>
public class WonderAttitudeTests
{
    [Fact]
    public void TheEiffelTowerMakesRivalsSeeTheOwnerMoreFavourably()
    {
        var (owner, rival, city) = Board();
        city.AddImprovement(Wonder("Eiffel Tower", 59));

        Assert.Equal(65, DiplomacyFunctions.Attitude(rival, owner));
    }

    [Fact]
    public void WithoutTheWonderTheRivalsOpinionIsUnchanged()
    {
        var (owner, rival, _) = Board();
        rival.Attitude = [40, 50];

        Assert.Equal(40, DiplomacyFunctions.Attitude(rival, owner));
    }

    [Fact]
    public void TheUnitedNationsAddsTheSameStanding()
    {
        var (owner, rival, city) = Board();
        city.AddImprovement(Wonder("United Nations", 63));

        Assert.Equal(65, DiplomacyFunctions.Attitude(rival, owner));
    }

    [Fact]
    public void AdjustingAttitudeDoesNotBankTheWonderBonus()
    {
        var (owner, rival, city) = Board();
        city.AddImprovement(Wonder("Eiffel Tower", 59));
        rival.Attitude = [40, 50];

        DiplomacyFunctions.AdjustAttitude(rival, owner, 5);
        DiplomacyFunctions.AdjustAttitude(rival, owner, 5);

        // Ten points of genuine change on top of the standing the wonder grants.
        Assert.Equal(75, DiplomacyFunctions.Attitude(rival, owner));
        Assert.Equal(50, rival.Attitude[owner.Id]);
    }

    private static (Civilization Owner, Civilization Rival, City City) Board()
    {
        var owner = new Civilization { Id = 0, TribeName = "Americans", Alive = true };
        var rival = new Civilization { Id = 1, TribeName = "Romans", Alive = true, Attitude = [40, 50] };
        var city = new City { Name = "Washington", Owner = owner };
        owner.Cities.Add(city);
        return (owner, rival, city);
    }

    private static Improvement Wonder(string name, int type) =>
        new() { Name = name, Type = type, ExpiresAt = -1 };
}