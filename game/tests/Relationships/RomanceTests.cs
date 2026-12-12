using System.Linq;
using Hearth.Core.Relationships;
using Xunit;
using static Hearth.Core.Relationships.Bonds;
using static Hearth.Core.Relationships.CityPersist;
using static Hearth.Core.Relationships.Neighborhood;
using static Hearth.Core.Relationships.Showcase;
using static Hearth.Core.Tests.Relationships.R;

namespace Hearth.Core.Tests.Relationships;

/// <summary>relationships/test/marriage.test.ts.</summary>
public class MarriageTests
{
    static CityRelationships Romance(CityRelationships city, string actorId, string targetId, double start)
    {
        var next = At(city, "kiln-market", new[] { actorId, targetId }, start);
        next = Interact(next, "kiln-market", actorId, targetId, "pleasant_talk", start + 20).City;
        return Interact(next, "kiln-market", actorId, targetId, "flirt", start + 60).City;
    }

    [Fact]
    public void MovesAMarriedCoupleIntoOneHome()
    {
        var city = Romance(BlankCity(), "ada", "beck", 100);
        city = Interact(city, "kiln-market", "ada", "beck", "romance", 200).City;
        var map = ShowcaseMap(new[] { "ada", "beck" });
        Assert.Contains("ada visits beck at Cinder Court house", ArrangeNeighborhood(city, map).Lines);
        Assert.Equal("north-walk", GetPerson(city, "ada")?.HouseholdId);

        var unmarried = city;
        Throws(() => Interact(unmarried, "kiln-market", "ada", "beck", "marry", 240), "at a home");
        Throws(() => Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "marry", 140), "not romantic");

        city = At(city, "beck-home", new[] { "ada", "beck" }, 400);
        var married = Interact(city, "beck-home", "ada", "beck", "marry", 430);
        Assert.Equal("Married at Cinder Court house", married.Memory.Note);
        Assert.Equal("cinder-court", GetPerson(married.City, "ada")?.HouseholdId);
        Assert.Equal("cinder-court", GetPerson(married.City, "beck")?.HouseholdId);
        Assert.Equal(new[] { "ada", "beck" }, PeopleInHousehold(married.City, "cinder-court").Select((p) => p.Id));
        Assert.Empty(PeopleInHousehold(married.City, "north-walk"));

        var scene = ArrangeNeighborhood(married.City, map);
        Assert.Empty(scene.Visits);
        Assert.Contains("ada lives with beck at Cinder Court house", scene.Lines);
        Assert.Contains("ada sits with beck at Cinder Court house", scene.Lines);
        Assert.Equal(("beck-home", "home"), (scene.Of("ada")!.PlaceId, scene.Of("ada")!.Posture));
        Assert.Equal(("beck-home", "home"), (scene.Of("beck")!.PlaceId, scene.Of("beck")!.Posture));
        Assert.Contains("beck", scene.Beside("ada"));
        Assert.Contains("data-lives=\"ada beck\"", RenderNeighborhoodSvg(scene, map, "Marriage"));
        Assert.Equal(scene.Lines, ArrangeNeighborhood(DeserializeCity(SerializeCity(married.City)), map).Lines);
    }

    [Fact]
    public void CutsTrustAndTheSharedSeatWhenARomanceHappensInFrontOfAPartner()
    {
        var city = Romance(BlankCity(), "ada", "beck", 100);
        city = Interact(city, "kiln-market", "ada", "beck", "romance", 200).City;
        city = AddPerson(city, "cho", "east-lane", null);
        city = AddPlace(city, "cho-home", "East Lane house", "residence", "east-lane");
        city = AddPlace(city, "cinder-park", "Cinder Park", "park");
        city = At(city, "beck-home", new[] { "beck" }, 300);
        city = Romance(city, "ada", "cho", 400);
        var trustBefore = GetBond(city, "beck", "ada")!.Trust;
        var adaTrustBefore = GetBond(city, "ada", "beck")!.Trust;

        var quiet = Interact(city, "kiln-market", "ada", "cho", "romance", 500);
        Assert.False(JealousOf(quiet.City, "beck", "ada"));
        Assert.Equal(trustBefore, GetBond(quiet.City, "beck", "ada")?.Trust);

        var witnessed = At(city, "kiln-market", new[] { "beck" }, 520);
        var exposed = Interact(witnessed, "kiln-market", "ada", "cho", "romance", 540);
        Assert.Equal("Began a romance at Kiln market", exposed.Memory.Note);
        Assert.Equal(trustBefore - JEALOUSY_TRUST_LOSS, GetBond(exposed.City, "beck", "ada")?.Trust);
        Assert.Equal(adaTrustBefore, GetBond(exposed.City, "ada", "beck")?.Trust);
        Assert.True(JealousOf(exposed.City, "beck", "ada"));

        var map = ShowcaseMap(new[] { "ada", "beck", "cho" });
        map.Gathering = new GatheringPlan("ada", "cinder-park");
        var before = ArrangeNeighborhood(quiet.City, map);
        var after = ArrangeNeighborhood(exposed.City, map);
        Assert.Contains("beck", before.Beside("ada"));
        Assert.Contains(before.Lines, (line) => line.StartsWith("ada sits with beck") || line.StartsWith("beck sits with ada"));
        Assert.DoesNotContain("beck", after.Beside("ada"));
        Assert.DoesNotContain("ada", after.Beside("beck"));
        Assert.DoesNotContain(after.Together, (pair) => pair.A == "ada" && pair.B == "beck");
        Assert.Contains("beck is jealous of ada", after.Lines);
        Assert.Equal(new[] { "ada", "beck", "cho" }, after.Presence.Where((row) => row.PlaceId == "cinder-park").Select((row) => row.PersonId).OrderBy((x) => x, System.StringComparer.Ordinal));
        Assert.Contains("data-jealous=\"beck ada\"", RenderNeighborhoodSvg(after, map, "Jealousy"));
    }
}

/// <summary>relationships/test/romance.test.ts.</summary>
public class RomanceTests
{
    static readonly string[] AB = { "ada", "beck" };

    static CityRelationships Courtship()
    {
        var city = At(BlankCity(), "kiln-market", AB, 100);
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 120).City;
        return Interact(city, "kiln-market", "ada", "beck", "flirt", 160).City;
    }

    [Fact]
    public void AWelcomeRomancePutsThemInTheSameHouse()
    {
        var before = Courtship();
        Assert.False(RomanticWith(before, "ada", "beck"));
        Assert.Empty(ArrangeNeighborhood(before, ShowcaseMap(AB)).Visits);

        var cold = Interact(At(BlankCity(), "kiln-market", AB, 100), "kiln-market", "ada", "beck", "romance", 140);
        Assert.Equal("Romance did not land at Kiln market", cold.Memory.Note);
        Assert.False(RomanticWith(cold.City, "ada", "beck"));

        var begun = Interact(before, "kiln-market", "ada", "beck", "romance", 200);
        Assert.Equal("Began a romance at Kiln market", begun.Memory.Note);
        Assert.True(RomanticWith(begun.City, "ada", "beck"));
        Assert.True(GetBond(begun.City, "beck", "ada")!.Attraction > GetBond(before, "beck", "ada")!.Attraction);
        Assert.Equal("fond", InfluenceOn(begun.City, "beck", "ada", Ctx("romance")).Tone);

        var scene = ArrangeNeighborhood(begun.City, ShowcaseMap(AB));
        Assert.Contains("ada visits beck at Cinder Court house", scene.Lines);
        Assert.Contains("ada is romantic with beck at Cinder Court house", scene.Lines);
        Assert.Contains("affection", scene.Romances[0].Reasons);
        Assert.Contains("attraction", scene.Romances[0].Reasons);
        Assert.Contains("attraction", scene.Visits[0].Reasons);
        Assert.Equal("visiting", scene.Of("ada")?.Posture);
        Assert.Contains("data-romance=\"ada beck\"", RenderNeighborhoodSvg(scene, ShowcaseMap(AB), "Romance"));
    }

    [Fact]
    public void ABreakupLeavesResentmentAndStopsTheVisits()
    {
        var together = Interact(Courtship(), "kiln-market", "ada", "beck", "romance", 200).City;
        Assert.Single(ArrangeNeighborhood(together, ShowcaseMap(AB)).Visits);
        var resentmentBefore = GetBond(together, "beck", "ada")!.Resentment;

        Throws(() => Interact(At(BlankCity(), "kiln-market", AB, 100), "kiln-market", "ada", "beck", "breakup", 140), "not romantic");

        var ended = Interact(together, "kiln-market", "ada", "beck", "breakup", 260);
        Assert.Equal("Ended the romance at Kiln market", ended.Memory.Note);
        Assert.False(RomanticWith(ended.City, "ada", "beck"));
        var left = GetBond(ended.City, "beck", "ada")!;
        Assert.True(left.Resentment >= NEIGHBORHOOD.welcomeResentment);
        Assert.True(left.Resentment > resentmentBefore);
        Assert.True(GetBond(ended.City, "ada", "beck")!.Resentment > resentmentBefore);

        var scene = ArrangeNeighborhood(ended.City, ShowcaseMap(AB));
        Assert.Empty(scene.Visits);
        Assert.Empty(scene.Romances);
        Assert.Empty(scene.Together);
        Assert.Contains("ada ended the romance with beck", scene.Lines);
        Assert.Equal(("ada", "beck"), (scene.Partings[0].ActorId, scene.Partings[0].OtherId));
        Assert.Equal(left.Resentment, scene.Partings[0].Resentment);
        Assert.Equal("ada-home", scene.Of("ada")?.PlaceId);
        Assert.Equal("beck-home", scene.Of("beck")?.PlaceId);
        Assert.DoesNotContain(scene.Lines, (line) => line.Contains("visits"));
        Assert.Equal(scene.Lines, ArrangeNeighborhood(DeserializeCity(SerializeCity(ended.City)), ShowcaseMap(AB)).Lines);
        Assert.Contains("data-parting=\"ada beck\"", RenderNeighborhoodSvg(scene, ShowcaseMap(AB), "Breakup"));
    }

    [Fact]
    public void InvitesOneGatheringFromAffectionRespectAndAGrudge()
    {
        var city = BlankCity();
        city = AddPerson(city, "cho", "east-lane", null);
        city = AddPerson(city, "dee", "south-walk", null);
        city = AddPlace(city, "cho-home", "East Lane house", "residence", "east-lane");
        city = AddPlace(city, "dee-home", "South Walk house", "residence", "south-walk");
        city = AddPlace(city, "harbor-desk", "Harbor desk", "workplace");
        city = AddPlace(city, "cinder-park", "Cinder Park", "park");

        city = At(city, "kiln-market", AB, 1000);
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 1100).City;
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 1300).City;
        for (var shift = 0; shift < 5; shift += 1)
        {
            double simSeconds = 2000 + shift * 400;
            city = At(city, "harbor-desk", new[] { "ada", "cho" }, simSeconds);
            city = Interact(city, "harbor-desk", "ada", "cho", "shared_work", simSeconds + 30).City;
        }
        city = At(city, "kiln-market", new[] { "ada", "dee" }, 5000);
        city = Interact(city, "kiln-market", "ada", "dee", "insult", 5100).City;
        city = Interact(city, "kiln-market", "ada", "dee", "insult", 5300).City;

        var people = new[] { "ada", "beck", "cho", "dee" };
        var map = ShowcaseMap(people);
        map.Homes.Add(new NeighborhoodHome("dee", "dee-home"));
        map.Places.Add(new NeighborhoodPlace("dee-home", "South Walk house", "residence", 240, 230));
        map.Seats.Add(new SeatSpot("dee-0", "dee-home", "dee-sofa", 0));
        map.Seats.Add(new SeatSpot("dee-1", "dee-home", "dee-sofa", 1));
        map.Gathering = new GatheringPlan("ada", "cinder-park");

        var planned = PlanGathering(city, "ada", "cinder-park", people, map);
        Assert.Equal(new[] { "beck", "cho" }, planned.Guests.Select((g) => g.PersonId));
        Assert.Contains("affection", planned.Guests.First((g) => g.PersonId == "beck").Reasons);
        Assert.Equal(new[] { "respect" }, planned.Guests.First((g) => g.PersonId == "cho").Reasons);
        Assert.Contains("resentment", planned.Excluded.First((row) => row.PersonId == "dee").Reasons);

        var before = SerializeCity(city);
        var scene = ArrangeNeighborhood(city, map);
        Assert.Equal(before, SerializeCity(city));
        Same(planned, scene.Gathering);
        Assert.Contains("ada gathers beck and cho at Cinder Park", scene.Lines);
        Assert.DoesNotContain(scene.Lines, (line) => line.Contains("gathers") && line.Contains("dee"));
        foreach (var personId in new[] { "ada", "beck", "cho" })
            Assert.Equal(("cinder-park", "gathered"), (scene.Of(personId)!.PlaceId, scene.Of(personId)!.Posture));
        Assert.Equal(("dee-home", "home"), (scene.Of("dee")!.PlaceId, scene.Of("dee")!.Posture));
        Assert.Contains("data-gather=\"ada beck cho\"", RenderNeighborhoodSvg(scene, map, "Gathering"));
    }
}

/// <summary>relationships/test/situations.test.ts.</summary>
public class SituationsTests
{
    static CityRelationships Talks(CityRelationships city, string a, string b, double start)
    {
        var next = At(city, "kiln-market", new[] { a, b }, start);
        next = Interact(next, "kiln-market", a, b, "pleasant_talk", start + 20).City;
        return Interact(next, "kiln-market", a, b, "pleasant_talk", start + 80).City;
    }

    static CityRelationships Court(CityRelationships city, string a, string b, double start)
    {
        var next = Talks(city, a, b, start);
        next = Interact(next, "kiln-market", a, b, "flirt", start + 140).City;
        return Interact(next, "kiln-market", a, b, "romance", start + 180).City;
    }

    static CityRelationships WithCho(CityRelationships city)
    {
        city = AddPerson(city, "cho", "east-lane", null);
        city = AddPlace(city, "cho-home", "East Lane house", "residence", "east-lane");
        return AddPlace(city, "cinder-park", "Cinder Park", "park");
    }

    [Fact]
    public void AnIntroductionLetsANewPairBeInvitedBeforeTheyAreClose()
    {
        var city = Talks(BlankCity(), "ada", "beck", 100);
        var alone = city;
        Throws(() => Interact(alone, "kiln-market", "ada", "beck", "introduce", 240), "nobody else");

        city = WithCho(city);
        city = At(city, "beck-home", new[] { "beck" }, 300);
        city = Talks(city, "ada", "cho", 400);
        var people = new[] { "ada", "beck", "cho" };
        Assert.Equal(new[] { "never-met" }, PlanGathering(city, "beck", "cinder-park", people).Excluded.First((row) => row.PersonId == "cho").Reasons);

        city = At(city, "kiln-market", people, 700);
        var introduced = Interact(city, "kiln-market", "ada", "beck", "introduce", 740);
        Assert.Equal("Made an introduction at Kiln market", introduced.Memory.Note);
        Assert.True(GetBond(introduced.City, "beck", "cho")!.Affection < 40);
        Assert.Equal(new[] { "introduced" }, PlanGathering(introduced.City, "beck", "cinder-park", people).Guests.First((g) => g.PersonId == "cho").Reasons);
    }

    [Fact]
    public void ASnubStopsTheVisitAndTheInvitationWithoutBecomingAvoidance()
    {
        var city = Talks(BlankCity(), "ada", "beck", 100);
        city = AddPlace(city, "cinder-park", "Cinder Park", "park");
        var map = ShowcaseMap(new[] { "ada", "beck" });
        Assert.Contains("ada visits beck at Cinder Court house", ArrangeNeighborhood(city, map).Lines);
        Assert.Equal(new[] { "beck" }, PlanGathering(city, "ada", "cinder-park", new[] { "ada", "beck" }).Guests.Select((g) => g.PersonId));

        city = At(city, "kiln-market", new[] { "ada", "beck" }, 400);
        var snubbed = Interact(city, "kiln-market", "ada", "beck", "snub", 440);
        Assert.Equal("Snubbed at Kiln market", snubbed.Memory.Note);
        Assert.False(InfluenceOn(snubbed.City, "beck", "ada").Avoid);
        Assert.False(InfluenceOn(snubbed.City, "ada", "beck").Avoid);
        Assert.Empty(ArrangeNeighborhood(snubbed.City, map).Visits);
        Assert.Contains("snub", PlanGathering(snubbed.City, "ada", "cinder-park", new[] { "ada", "beck" }).Excluded[0].Reasons);
    }

    [Fact]
    public void TakingSpaceStopsARomanticVisitUntilSomeoneReachesOut()
    {
        var city = Court(BlankCity(), "ada", "beck", 100);
        var map = ShowcaseMap(new[] { "ada", "beck" });
        var resentment = GetBond(city, "beck", "ada")!.Resentment;
        Assert.Single(ArrangeNeighborhood(city, map).Visits);
        Assert.True(RomanticWith(city, "ada", "beck"));

        city = At(city, "kiln-market", new[] { "ada", "beck" }, 400);
        var apart = Interact(city, "kiln-market", "ada", "beck", "distance", 440);
        Assert.True(RomanticWith(apart.City, "ada", "beck"));
        Assert.Equal(resentment, GetBond(apart.City, "beck", "ada")?.Resentment);
        Assert.Empty(ArrangeNeighborhood(apart.City, map).Visits);

        var back = Interact(apart.City, "kiln-market", "beck", "ada", "reach_out", 500);
        Assert.True(RomanticWith(back.City, "ada", "beck"));
        Assert.Single(ArrangeNeighborhood(back.City, map).Visits);
        var still = city;
        Throws(() => Interact(still, "kiln-market", "ada", "beck", "reach_out", 460), "not taking space");
    }

    [Fact]
    public void ReassuranceRestoresTheTrustJealousyTookAndTheSharedSeat()
    {
        var city = WithCho(Court(BlankCity(), "ada", "beck", 100));
        var trustAfterRomance = GetBond(city, "beck", "ada")!.Trust;
        city = At(city, "beck-home", new[] { "beck" }, 400);
        city = Talks(city, "ada", "cho", 500);
        city = Interact(city, "kiln-market", "ada", "cho", "flirt", 700).City;
        var quiet = Interact(city, "kiln-market", "ada", "cho", "romance", 760);
        Assert.Equal(trustAfterRomance, GetBond(quiet.City, "beck", "ada")?.Trust);

        var witnessed = At(city, "kiln-market", new[] { "beck" }, 800);
        var exposed = Interact(witnessed, "kiln-market", "ada", "cho", "romance", 840);
        var jealousTrust = GetBond(exposed.City, "beck", "ada")!.Trust;
        Assert.Equal(trustAfterRomance - JEALOUSY_TRUST_LOSS, jealousTrust);
        Assert.True(JealousOf(exposed.City, "beck", "ada"));

        var map = ShowcaseMap(new[] { "ada", "beck", "cho" });
        map.Gathering = new GatheringPlan("ada", "cinder-park");
        Assert.DoesNotContain("beck", ArrangeNeighborhood(exposed.City, map).Beside("ada"));

        Throws(() => Interact(Talks(BlankCity(), "ada", "beck", 100), "kiln-market", "ada", "beck", "reassure", 400), "not jealous");

        var together = At(exposed.City, "kiln-market", new[] { "ada", "beck" }, 900);
        var reassured = Interact(together, "kiln-market", "ada", "beck", "reassure", 940);
        Assert.Equal(jealousTrust + REASSURE_TRUST_RESTORE, GetBond(reassured.City, "beck", "ada")?.Trust);
        Assert.False(JealousOf(reassured.City, "beck", "ada"));
        Assert.Contains("beck", ArrangeNeighborhood(reassured.City, map).Beside("ada"));
    }
}
