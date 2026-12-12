using Hearth.Core.Relationships;
using Xunit;
using static Hearth.Core.Relationships.Bonds;
using static Hearth.Core.Tests.Relationships.R;

namespace Hearth.Core.Tests.Relationships;

/// <summary>relationships/test/updates.test.ts.</summary>
public class UpdatesTests
{
    static readonly string[] AB = { "ada", "beck" };

    [Fact]
    public void StartsStrangersWhoWillNotAcceptOrSeekCompany()
    {
        var city = At(BlankCity(), "kiln-market", AB, 100);
        var ada = InfluenceOn(city, "ada", "beck", Ctx("social", "kiln-market"));
        Assert.False(ada.Met);
        Assert.Equal("stranger", ada.Label);
        Assert.False(ada.AcceptSocial);
        Assert.False(ada.SeekCompany);
        Assert.True(ada.CrossHousehold);
        Assert.Null(GetBond(city, "ada", "beck"));
    }

    [Fact]
    public void AGreetingIsNotEnoughToAcceptAndARealTalkIs()
    {
        var city = At(BlankCity(), "kiln-market", AB, 100);
        var greeted = Interact(city, "kiln-market", "ada", "beck", "greet", 101);
        Assert.True(greeted.TargetAfter.Met);
        Assert.False(greeted.TargetAfter.AcceptSocial);
        var g = GetBond(greeted.City, "beck", "ada")!;
        Assert.Equal((21.0, 25.5, 4.0, 1.0), (g.Affection, g.Trust, g.Familiarity, g.MeetingCount));

        city = At(BlankCity(), "kiln-market", AB, 100);
        var talked = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 110);
        Assert.False(talked.TargetBefore.AcceptSocial);
        Assert.True(talked.TargetAfter.AcceptSocial);
        Assert.False(talked.TargetAfter.SeekCompany);
        Assert.Equal("friendly", talked.TargetAfter.Label);
        var b = GetBond(talked.City, "ada", "beck")!;
        Assert.Equal((40.0, 39.0, 39.0, 10.0, 0.0, 50.0, 18.0, "kiln-market"),
            (b.Affection, b.Trust, b.Respect, b.Familiarity, b.Resentment, b.Compatibility, b.Attraction, b.FirstMetPlaceId));
        var back = GetBond(talked.City, "beck", "ada")!;
        Assert.Equal((40.0, 39.0), (back.Affection, back.Trust));
    }

    [Fact]
    public void ASecondTalkMakesThemSeekEachOtherOut()
    {
        var city = At(BlankCity(), "kiln-market", AB, 100);
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 110).City;
        var second = Interact(city, "kiln-market", "beck", "ada", "pleasant_talk", 140);
        Assert.True(second.ActorAfter.SeekCompany);
        Assert.Equal("close", second.ActorAfter.Label);
        Assert.Contains("familiarity-warmth", second.ActorAfter.Reasons);
        Assert.Equal(20, GetBond(second.City, "ada", "beck")?.Familiarity);
    }

    [Fact]
    public void AnInsultIsDirectedAndABetrayalLaterMakesTheTargetAvoidThem()
    {
        var city = At(BlankCity(), "kiln-market", AB, 100);
        var insult = Interact(city, "kiln-market", "ada", "beck", "insult", 110);
        Assert.True(GetBond(insult.City, "beck", "ada")!.Resentment > GetBond(insult.City, "ada", "beck")!.Resentment);
        Assert.True(insult.TargetAfter.Willingness < insult.ActorAfter.Willingness);
        Assert.False(insult.TargetAfter.AcceptSocial);

        city = At(BlankCity(), "kiln-market", AB, 100);
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 110).City;
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 140).City;
        Assert.True(InfluenceOn(city, "beck", "ada").SeekCompany);
        var betrayal = Interact(city, "kiln-market", "ada", "beck", "betray", 180);
        Assert.False(betrayal.TargetBefore.Avoid);
        Assert.True(betrayal.TargetAfter.Avoid);
        Assert.False(betrayal.TargetAfter.AcceptSocial);
        Assert.False(betrayal.TargetAfter.SeekCompany);
        Assert.Equal("strained", betrayal.TargetAfter.Label);
        Assert.Contains("betrayal-scar", betrayal.TargetAfter.Reasons);
        Assert.Equal("Broke a promise at Kiln market", betrayal.Memory.Note);
        Assert.False(betrayal.ActorAfter.Avoid);
    }

    [Fact]
    public void DeepTalkBuildsMoreTrustThanSmallTalkAndApologiesCutResentment()
    {
        var @base = At(BlankCity(), "kiln-market", AB, 100);
        var chat = Interact(@base, "kiln-market", "ada", "beck", "pleasant_talk", 110);
        var deep = Interact(@base, "kiln-market", "ada", "beck", "deep_talk", 110);
        Assert.True(GetBond(deep.City, "beck", "ada")!.Trust > GetBond(chat.City, "beck", "ada")!.Trust);

        var city = Interact(@base, "kiln-market", "ada", "beck", "insult", 110).City;
        var wounded = GetBond(city, "beck", "ada")!.Resentment;
        var apology = Interact(city, "kiln-market", "ada", "beck", "apologize", 130);
        Assert.True(GetBond(apology.City, "beck", "ada")!.Resentment < wounded);
        Assert.True(apology.TargetAfter.Willingness > apology.TargetBefore.Willingness);
    }

    [Fact]
    public void FlirtationLandsDifferentlyOnceTheyActuallyLikeEachOther()
    {
        var city = At(BlankCity(), "kiln-market", AB, 100);
        var unwanted = Interact(city, "kiln-market", "ada", "beck", "flirt", 110);
        Assert.Equal("Unwanted flirtation at Kiln market", unwanted.Memory.Note);
        Assert.True(GetBond(unwanted.City, "beck", "ada")!.Resentment > 0);
        Assert.True(unwanted.TargetAfter.Willingness < unwanted.TargetBefore.Willingness);

        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 120).City;
        city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 150).City;
        var welcome = Interact(city, "kiln-market", "ada", "beck", "flirt", 180);
        Assert.True(welcome.Memory.Valence > 0);
        Assert.True(GetBond(welcome.City, "beck", "ada")!.Attraction > GetBond(city, "beck", "ada")!.Attraction);
    }

    [Fact]
    public void RepeatsTheSameMeetingsIntoTheSameGraph()
    {
        BehaviorInfluence Run()
        {
            var city = At(BlankCity(), "kiln-market", AB, 90);
            city = Interact(city, "kiln-market", "ada", "beck", "pleasant_talk", 100).City;
            city = Interact(city, "kiln-market", "beck", "ada", "help", 130).City;
            return InfluenceOn(city, "ada", "beck");
        }
        Same(Run(), Run());
    }

    [Fact]
    public void KeepsFeelingsInside0To100()
    {
        var city = At(BlankCity(), "kiln-market", AB, 10);
        for (var minute = 20; minute < 50; minute += 1) city = Interact(city, "kiln-market", "ada", "beck", "compliment", minute).City;
        var bond = GetBond(city, "beck", "ada")!;
        Assert.True(bond.Affection <= 100);
        Assert.True(bond.Affection > 80);
    }
}
