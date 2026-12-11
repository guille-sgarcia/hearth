using System.Linq;
using Hearth.Core.Relationships;
using Xunit;
using static Hearth.Core.Relationships.Bonds;
using static Hearth.Core.Tests.Relationships.R;

namespace Hearth.Core.Tests.Relationships;

/// <summary>relationships/test/city-meetings.test.ts: one city, many households.</summary>
public class CityMeetingsTests
{
    [Fact]
    public void DoesNotExposeALotSwitchOrAPerHouseholdGraph()
    {
        var names = typeof(Bonds).Assembly.GetTypes().Where((t) => t.Namespace == "Hearth.Core.Relationships")
            .SelectMany((t) => t.GetMethods().Select((m) => m.Name)).ToHashSet();
        Assert.DoesNotContain("SwitchLot", names);
        Assert.DoesNotContain("LoadLot", names);
        Assert.DoesNotContain("HouseholdGraph", names);
    }

    [Fact]
    public void PeopleFromDifferentHouseholdsMeetInASharedPlaceAndKeepThatBondAtHome()
    {
        var city = At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 9 * 60);
        Assert.False(InfluenceOn(city, "beck", "ada").AcceptSocial);

        var met = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 9 * 60 + 10);
        Assert.False(met.TargetBefore.AcceptSocial);
        Assert.True(met.TargetAfter.AcceptSocial);
        Assert.Equal("kiln-market", met.Memory.PlaceId);
        Assert.True(met.TargetAfter.CrossHousehold);
        Assert.Equal("kiln-market", met.TargetAfter.LastMetPlaceId);

        var together = InfluenceOn(met.City, "beck", "ada", Ctx("social", "kiln-market"));
        city = Arrive(met.City, "ada", "ada-home", 10 * 60);
        city = Arrive(city, "beck", "beck-home", 10 * 60);
        var apart = InfluenceOn(city, "beck", "ada", Ctx("social"));
        var phantomLot = InfluenceOn(city, "beck", "ada", Ctx("social", "kiln-market"));

        Assert.True(apart.AcceptSocial);
        Assert.False(apart.SeekCompany);
        Assert.DoesNotContain("together-now", apart.Reasons);
        Assert.True(together.Willingness > apart.Willingness);
        Same(apart, phantomLot);
        Same(GetBond(met.City, "beck", "ada"), GetBond(city, "beck", "ada"));
        Assert.Equal(new[] { "ada" }, PeopleInHousehold(city, "north-walk").Select((p) => p.Id));
        Assert.Equal(new[] { "beck" }, PeopleInHousehold(city, "cinder-court").Select((p) => p.Id));
        Assert.Equal(2, BondsCrossingHouseholds(city).Count);
    }

    [Fact]
    public void TreatsSameHouseholdAndCrossHouseholdMeetingsWithTheSameFeelings()
    {
        var cross = Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 50), "kiln-market", "ada", "beck", "pleasant_talk", 60).City;
        var same = CreateCity("cinder");
        same = AddPerson(same, "ada", "north-walk", null);
        same = AddPerson(same, "beck", "north-walk", null);
        same = AddPlace(same, "kiln-market", "Kiln market", "shop");
        same = Interact(At(same, "kiln-market", new[] { "ada", "beck" }, 50), "kiln-market", "ada", "beck", "pleasant_talk", 60).City;

        var crossBond = GetBond(cross, "ada", "beck")!;
        var sameBond = GetBond(same, "ada", "beck")!;
        Assert.Equal(crossBond.Affection, sameBond.Affection);
        Assert.Equal(crossBond.Trust, sameBond.Trust);
        Assert.Equal(crossBond.Familiarity, sameBond.Familiarity);
        Assert.Equal(crossBond.Resentment, sameBond.Resentment);
        Assert.Equal(crossBond.Compatibility, sameBond.Compatibility);
        Assert.Equal(InfluenceOn(same, "ada", "beck").Willingness, InfluenceOn(cross, "ada", "beck").Willingness);
        Assert.True(InfluenceOn(cross, "ada", "beck").CrossHousehold);
        Assert.False(InfluenceOn(same, "ada", "beck").CrossHousehold);
    }

    [Fact]
    public void KeepsEveryHouseholdOnOneGraphWhenAThirdPersonMeetsThemSomewhereElse()
    {
        var city = BlankCity();
        city = Person(city, "cho", "east-lane", 0.7);
        city = AddPlace(city, "cho-home", "East Lane house", "residence", "east-lane");
        city = AddPlace(city, "cinder-park", "Cinder Park", "park");

        city = Interact(At(city, "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "pleasant_talk", 110).City;
        var afterMarket = GetBond(city, "ada", "beck");

        city = Arrive(city, "ada", "cinder-park", 200);
        city = Arrive(city, "cho", "cinder-park", 200);
        city = Interact(city, "cinder-park", "cho", "ada", "shared_meal", 220).City;

        Same(afterMarket, GetBond(city, "ada", "beck"));
        Assert.Null(GetBond(city, "beck", "cho"));
        Assert.False(InfluenceOn(city, "beck", "cho").Met);
        Assert.False(InfluenceOn(city, "beck", "cho").AcceptSocial);
        Assert.Equal("cinder-park", GetBond(city, "ada", "cho")?.FirstMetPlaceId);

        var meal = InfluenceOn(city, "ada", "cho", Ctx("meal"));
        var social = InfluenceOn(city, "ada", "cho", Ctx("social"));
        Assert.True(meal.Willingness > social.Willingness);
        Assert.Contains("memory:shared_meal", meal.Reasons);

        city = Arrive(city, "ada", "ada-home", 300);
        city = Arrive(city, "cho", "cho-home", 300);
        city = Arrive(city, "beck", "beck-home", 300);
        Assert.True(InfluenceOn(city, "beck", "ada").AcceptSocial);
        Assert.NotNull(GetBond(city, "ada", "cho"));
        Assert.True(BondsCrossingHouseholds(city).Count >= 4);
    }

    [Fact]
    public void RemembersTheFirstMeetingPlaceAfterTheyTalkAgainAcrossTown()
    {
        var city = Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "pleasant_talk", 110).City;
        city = AddPlace(city, "cinder-park", "Cinder Park", "park");
        city = Interact(At(city, "cinder-park", new[] { "ada", "beck" }, 400), "cinder-park", "ada", "beck", "pleasant_talk", 420).City;
        var bond = GetBond(city, "ada", "beck")!;
        Assert.Equal("kiln-market", bond.FirstMetPlaceId);
        Assert.Equal("cinder-park", bond.LastMetPlaceId);
        Assert.Equal(2, bond.MeetingCount);
    }

    [Fact]
    public void AllowsAGuestInAResidenceAndRefusesAMeetingTheyDidNotAttend()
    {
        var city = Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "greet", 110).City;
        var greeted = GetBond(city, "ada", "beck");
        city = At(city, "ada-home", new[] { "ada", "beck" }, 180);
        var visit = Interact(city, "ada-home", "beck", "ada", "help", 190);
        Assert.True(GetBond(visit.City, "ada", "beck")!.Familiarity > (greeted?.Familiarity ?? 0));
        Assert.Equal("kiln-market", GetBond(visit.City, "ada", "beck")?.FirstMetPlaceId);
        Assert.Equal("ada-home", visit.Memory.PlaceId);

        Throws(() => Interact(visit.City, "kiln-market", "ada", "beck", "pleasant_talk", 200), "not both at kiln-market");
        Assert.Equal("ada-home", GetBond(visit.City, "ada", "beck")?.LastMetPlaceId);
    }

    [Fact]
    public void MovingHouseDoesNotClearWhoTheyHaveMet()
    {
        var city = Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "pleasant_talk", 120).City;
        var before = GetBond(city, "beck", "ada");
        city = SetHomeHousehold(city, "ada", "east-lane");
        Same(before, GetBond(city, "beck", "ada"));
        Assert.True(InfluenceOn(city, "beck", "ada").AcceptSocial);
        Assert.True(InfluenceOn(city, "beck", "ada").CrossHousehold);
    }

    [Fact]
    public void ASharedMealIsRememberedLaterAsAMealIncludingAfterAGrudgeFadesOnlyPartway()
    {
        var city = Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "shared_meal", 130).City;
        city = Arrive(city, "ada", "ada-home", 200);
        city = Arrive(city, "beck", "beck-home", 200);
        Assert.True(InfluenceOn(city, "beck", "ada", Ctx("meal")).Willingness > InfluenceOn(city, "beck", "ada", Ctx("social")).Willingness);

        city = At(city, "kiln-market", new[] { "ada", "beck" }, 300);
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 310).City;
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 340).City;
        city = Interact(city, "kiln-market", "ada", "beck", "betray", 400).City;
        var trust = GetBond(city, "beck", "ada")?.Trust;
        city = Arrive(city, "ada", "ada-home", 420);
        city = Arrive(city, "beck", "beck-home", 420);
        Assert.True(InfluenceOn(city, "beck", "ada").Avoid);

        var faded = AdvanceCity(city, 40 * 3600);
        Assert.Equal(trust, GetBond(faded, "beck", "ada")?.Trust);
        Assert.Equal(0, GetBond(faded, "beck", "ada")?.Resentment);
        Assert.False(InfluenceOn(faded, "beck", "ada").Avoid);
        Assert.False(InfluenceOn(faded, "beck", "ada").AcceptSocial);
    }

    [Fact]
    public void RefusesASharedPlaceOwnedByAHouseholdASelfMeetingAndTimeThatRunsBackward()
    {
        var city = BlankCity();
        Throws(() => AddPlace(city, "plaza", "Plaza", "shop", "north-walk"), "belongs to the city");
        Throws(() => Interact(At(city, "kiln-market", new[] { "ada" }, 10), "kiln-market", "ada", "ada", "greet", 11), "themself");
        Throws(() => Arrive(At(city, "kiln-market", new[] { "ada" }, 50), "ada", "ada-home", 40), "cannot arrive");
    }
}
