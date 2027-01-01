using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/social.test.ts.</summary>
public class SocialTests
{
    static World W() => Worlds.CreateWorld(4);
    static Agent P(World w, string id) => w.Agents.First((item) => item.Id == id);

    static void Clear(World w)
    {
        foreach (var agent in w.Agents)
        {
            agent.Action = null;
            agent.Queue = new List<QueuedUse>();
        }
        foreach (var obj in w.Objects) if (obj.OccupantId != null) obj.OccupantId = null;
    }

    static readonly (string, double)[] ALL_DOWN =
    {
        ("friendship", -100), ("trust", -100), ("familiarity", -100), ("closeness", -100), ("resentment", -100), ("attraction", -100),
    };

    static List<string> Offers(World w, Agent a, Agent b) => SocialOffers.SocialMenuOf(w, a, b).Offers.Select((item) => item.Id).ToList();

    static SimAction Use(string objectId, string verb, double remaining, string? label = null) =>
        new() { Type = "use", ObjectId = objectId, Verb = verb, Clip = verb, Remaining = remaining, Stage = "hold", Label = label };

    [Fact]
    public void KeepsEveryFeelingDifferentInEachDirection()
    {
        var w = W();
        var to = SocialModel.Feelings(w, "jonah", "mira");
        var back = SocialModel.Feelings(w, "mira", "jonah");
        foreach (var axis in DirectedFeelings.FEELINGS) Assert.NotEqual(to[axis], back[axis]);
        SocialModel.Nudge(w, "jonah", "mira", ("friendship", 40), ("resentment", -100));
        Assert.True(SocialModel.Feelings(w, "jonah", "mira").Friendship > SocialModel.Feelings(w, "mira", "jonah").Friendship);
        var sore = (DirectedFeelings)SocialModel.Feelings(w, "jonah", "mira").ShallowCopy();
        sore.Resentment = 80;
        sore.Friendship = 10;
        Assert.NotEqual(SocialModel.BondWord(SocialModel.Feelings(w, "jonah", "mira")), SocialModel.BondWord(sore));
    }

    [Fact]
    public void NamesMiraAndJonahAsSiblingsAndNobodyElseInTheHouse()
    {
        var w = W();
        Assert.True(SocialModel.IsKin(w, "mira", "jonah", "sibling"));
        Assert.False(SocialModel.IsKin(w, "adele", "ren"));
        Assert.False(SocialModel.IsKin(w, "mira", "adele"));
    }

    [Fact]
    public void ChangesWithFeelingsMoodPlaceAndWhatBothPeopleAreDoing()
    {
        var w = W();
        Clear(w);
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        mira.X = 28;
        mira.Z = 8;
        jonah.X = 29;
        jonah.Z = 8;
        SocialModel.Nudge(w, "mira", "jonah", ALL_DOWN);
        SocialModel.Nudge(w, "jonah", "mira", ALL_DOWN);
        var distant = Offers(w, mira, jonah);
        Assert.Contains("chat", distant);
        Assert.DoesNotContain("confide", distant);
        Assert.DoesNotContain("fond", distant);

        SocialModel.Nudge(w, "mira", "jonah", ("friendship", 70), ("trust", 70), ("familiarity", 40), ("closeness", 40), ("respect", 40));
        SocialModel.Nudge(w, "jonah", "mira", ("trust", 60), ("friendship", 50), ("familiarity", 40), ("closeness", 80), ("resentment", -100));
        mira.X = 8;
        mira.Z = 8;
        jonah.X = 9;
        jonah.Z = 8;
        Assert.Contains("confide", Offers(w, mira, jonah));

        jonah.Needs = SimulateTests.N(10, 90, 40, 80);
        jonah.Action = Use("ash-table", "eat", 6, "Eat");
        var eating = SocialOffers.SocialMenuOf(w, mira, jonah);
        Assert.Contains("Hungry", eating.Note);
        Assert.Contains("Eating", eating.Note);
        Assert.Contains("meal", eating.Offers.Select((item) => item.Id));
        Assert.Contains("walk", eating.Offers.Select((item) => item.Id));

        jonah.Action = Use("ash-bed", "sleep", 20);
        jonah.Needs.Energy = 10;
        Assert.Empty(SocialOffers.SocialMenuOf(w, mira, jonah).Offers);
    }

    [Fact]
    public void RefusesADistantChatAcceptsAWarmOneAndChangesAWalkIntoStaying()
    {
        var w = W();
        Clear(w);
        var mira = P(w, "mira");
        var ren = P(w, "ren");
        mira.X = 28;
        mira.Z = 8;
        ren.X = 29;
        ren.Z = 8.2;
        ren.Needs = SimulateTests.N(80, 80, 90, 80);
        SocialModel.Nudge(w, "ren", "mira", ("friendship", -100), ("resentment", -20));
        Assert.Equal("refuse", SocialOffers.AnswerOffer(w, mira, ren, "chat").Kind);
        SocialModel.Nudge(w, "ren", "mira", ("friendship", 80));
        Assert.Equal("accept", SocialOffers.AnswerOffer(w, mira, ren, "chat").Kind);
        ren.Action = Use("ash-sofa", "sit", 20, "Sit");
        var changed = SocialOffers.AnswerOffer(w, mira, ren, "walk");
        Assert.Equal("change", changed.Kind);
        Assert.Equal("sit", changed.OfferId);
    }

    [Fact]
    public void KeepsASeatedPersonInTheChairWhenTheyAccept()
    {
        var w = W();
        Clear(w);
        var mira = P(w, "mira");
        var adele = P(w, "adele");
        var sofa = w.Objects.First((obj) => obj.Id == "ash-sofa");
        adele.X = sofa.UseX;
        adele.Z = sofa.UseZ;
        adele.Action = Use(sofa.Id, "sit", 30, "Sit");
        sofa.OccupantId = adele.Id;
        mira.X = sofa.X + 1.2;
        mira.Z = sofa.Z;
        SocialModel.Nudge(w, "adele", "mira", ("friendship", 70), ("resentment", -40));
        var (x, z) = (adele.X, adele.Z);
        Actions.OfferSocial(w, mira, adele.Id, "chat");
        Assert.Equal("use", adele.Action?.Type);
        Assert.Equal("sit", SocialModel.PostureOf(adele));
        Assert.Equal("sit", SocialModel.SharedGroup(w, mira.Id, adele.Id)?.Mode);
        w.Clock.Minute = 3 * 60;
        SimLoop.Simulate(w, 1.2);
        Assert.Equal(x, adele.X, 5);
        Assert.Equal(z, adele.Z, 5);
        Assert.Equal("use", adele.Action?.Type);
        Assert.Contains("mira", SocialModel.GroupOf(w, adele.Id)?.MemberIds ?? new List<string>());
    }

    [Fact]
    public void LetsAWalkerKeepWalkingWhileTheTalkGoesOn()
    {
        var w = W();
        Clear(w);
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        mira.X = 28;
        mira.Z = 8;
        jonah.X = 30;
        jonah.Z = 8;
        jonah.Action = new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(34, 8) }, Next = Followup.Idle(), Stuck = 0 };
        SocialModel.Nudge(w, "jonah", "mira", ("friendship", 70), ("resentment", -40));
        Assert.Equal("change", SocialOffers.AnswerOffer(w, mira, jonah, "chat").Kind);
        Actions.OfferSocial(w, mira, jonah.Id, "chat");
        Assert.Equal("go", jonah.Action?.Type);
        Assert.Equal("walk", SocialModel.SharedGroup(w, mira.Id, jonah.Id)?.Mode);
        SimLoop.Simulate(w, 0.6);
        Assert.Contains(jonah.Action?.Type, new[] { "go", "talk" });
    }

    [Fact]
    public void SharesACenterAndShiftsTheRingWhenSomeoneJoinsOrLeaves()
    {
        var center = new Point2(10, 4);
        var pair = SocialModel.RingSlots(center, new[] { "mira", "jonah" });
        var three = SocialModel.RingSlots(center, new[] { "mira", "jonah", "ren" });
        Assert.Equal(2, pair.Count);
        Assert.Equal(3, three.Count);
        foreach (var slot in three) Assert.Equal(0.95, Math.Sqrt((slot.X - center.X) * (slot.X - center.X) + (slot.Z - center.Z) * (slot.Z - center.Z)), 5);
        var pairMira = pair.First((slot) => slot.Id == "mira");
        var threeMira = three.First((slot) => slot.Id == "mira");
        Assert.False(pairMira.X == threeMira.X && pairMira.Z == threeMira.Z);

        var w = W();
        Clear(w);
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        mira.X = 28;
        mira.Z = 8;
        jonah.X = 29.1;
        jonah.Z = 8;
        ren.X = 28.4;
        ren.Z = 11;
        foreach (var id in new[] { "jonah", "ren" })
        {
            SocialModel.Nudge(w, id, "mira", ("friendship", 80), ("resentment", -50));
            SocialModel.Nudge(w, "mira", id, ("friendship", 70), ("resentment", -50));
        }
        SocialModel.Nudge(w, "jonah", "ren", ("friendship", 70), ("resentment", -40));
        Actions.OfferSocial(w, mira, jonah.Id, "chat");
        var group = SocialModel.SharedGroup(w, "mira", "jonah");
        Assert.NotNull(group);
        var before = group!.Slots.Select((slot) => (slot.Id, slot.X, slot.Z)).ToList();
        Actions.OfferSocial(w, ren, mira.Id, "join");
        var after = SocialModel.GroupOf(w, "mira");
        Assert.NotNull(after);
        foreach (var id in new[] { "mira", "jonah", "ren" }) Assert.Contains(id, after!.MemberIds);
        var afterMira = after!.Slots.First((slot) => slot.Id == "mira");
        Assert.NotEqual(before.First((slot) => slot.Id == "mira"), (afterMira.Id, afterMira.X, afterMira.Z));
        var (rx, rz) = (ren.X, ren.Z);
        SimLoop.Simulate(w, 1.5);
        var moved = Math.Sqrt((ren.X - rx) * (ren.X - rx) + (ren.Z - rz) * (ren.Z - rz)) > 0.05 || ren.Action?.Type == "go" || jonah.Action?.Type == "go";
        Assert.True(moved);
        Actions.OfferSocial(w, ren, mira.Id, "leave");
        Assert.Null(SocialModel.GroupOf(w, "ren"));
        Assert.DoesNotContain("ren", SocialModel.GroupOf(w, "mira")!.MemberIds);
        Assert.Equal(2, SocialModel.GroupOf(w, "mira")!.Slots.Count);
    }

    /// <summary>"You join Mira" is told to the player when the player does it, and to nobody when a neighbour does.</summary>
    [Fact]
    public void OnlyThePlayersOwnJoiningIsToldAsYours()
    {
        var w = W();
        Clear(w);
        Agent Of(string id) => w.Agents.First((agent) => agent.Id == id);
        var (mira, jonah, ren) = (Of("mira"), Of("jonah"), Of("ren"));
        var played = w.Agents.Single((agent) => agent.Role == "player");
        foreach (var how in new[] { "join", "leave" })
        {
            foreach (var who in new[] { ren, jonah })
            {
                var other = who == ren ? jonah : ren;
                foreach (var agent in w.Agents) agent.Role = agent == who ? "player" : "resident";
                SocialOffers.PerformSocial(w, mira, other, "chat");
                if (how == "leave") SocialOffers.PerformSocial(w, ren, mira, "join");
                Assert.Equal(who == ren, SocialOffers.PerformSocial(w, ren, mira, how).Tell);
                w.Society.Groups.Clear();
            }
        }
        foreach (var agent in w.Agents) agent.Role = agent == played ? "player" : "resident";
    }

    [Fact]
    public void CarriesAFightToTheFamilyAndNotToAStranger()
    {
        var w = W();
        Clear(w);
        var adele = P(w, "adele");
        var mira = P(w, "mira");
        adele.X = 28;
        adele.Z = 8;
        mira.X = 29;
        mira.Z = 8;
        SocialModel.Nudge(w, "mira", "adele", ("resentment", 55), ("friendship", 20), ("closeness", 10), ("trust", 20));
        SocialModel.Nudge(w, "adele", "mira", ("resentment", 20), ("friendship", 30));
        var trust = SocialModel.Feelings(w, "jonah", "adele").Trust;
        Actions.OfferSocial(w, adele, mira.Id, "argue");
        var news = w.Society.News.FirstOrDefault((item) => item.Kind == "fight");
        Assert.Contains("jonah", news?.HeardBy ?? new List<string>());
        Assert.DoesNotContain("ren", news!.HeardBy);
        Assert.True(SocialModel.Feelings(w, "jonah", "adele").Trust < trust);
        Assert.Contains(P(w, "jonah").Memory, (item) => item.Text.Contains("had it out"));
    }

    [Fact]
    public void LetsAFriendIntroduceAnOpeningWithoutTouchingMoney()
    {
        var w = W();
        Clear(w);
        var jonah = P(w, "jonah");
        var mira = P(w, "mira");
        var adele = P(w, "adele");
        jonah.X = 28;
        jonah.Z = 8;
        mira.X = 29;
        mira.Z = 8;
        SocialModel.Nudge(w, "mira", "jonah", ("trust", 70), ("friendship", 60), ("resentment", -40));
        SocialModel.Nudge(w, "jonah", "adele", ("friendship", 80));
        var economy = JsJson.Stringify(w.Economy);
        var purse = mira.Money;
        Actions.OfferSocial(w, jonah, mira.Id, "opening:harbor-hands");
        var known = w.Society.Openings.First((item) => item.Id == "harbor-hands").KnownBy;
        foreach (var id in new[] { "jonah", "mira", "adele" }) Assert.Contains(id, known);
        Assert.Contains(w.Society.News, (item) => item.Kind == "opening" && item.HeardBy.Contains("adele"));
        Assert.Equal(economy, JsJson.Stringify(w.Economy));
        Assert.Equal(purse, mira.Money);
        Assert.NotEqual("shift", adele.Action?.Type);

        adele.X = 31;
        adele.Z = 8;
        var ren = P(w, "ren");
        ren.X = 32;
        ren.Z = 8;
        SocialModel.Nudge(w, "adele", "ren", ("friendship", 55), ("trust", 40));
        SocialModel.Nudge(w, "ren", "adele", ("trust", 50), ("friendship", 40), ("resentment", -30));
        Assert.Contains("opening:harbor-hands", Offers(w, adele, ren));
        Actions.OfferSocial(w, adele, ren.Id, "opening:harbor-hands");
        Assert.Contains("ren", w.Society.Openings.First((item) => item.Id == "harbor-hands").KnownBy);
        Assert.Equal(economy, JsJson.Stringify(w.Economy));
    }

    [Fact]
    public void TurnsARefusedInviteIntoADifferentOfferAndACoolerApproach()
    {
        var w = W();
        Clear(w);
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        var mira = P(w, "mira");
        jonah.X = 28;
        jonah.Z = 8;
        ren.X = 30;
        ren.Z = 8;
        mira.X = 26;
        mira.Z = 8;
        foreach (var agent in w.Agents)
        {
            agent.Needs = SimulateTests.N(90, 90, 90, 90);
            agent.SocialCooldown = 40;
            if (agent.Id != "jonah" && agent.Id != "ren" && agent.Id != "mira")
            {
                agent.X = 80;
                agent.Z = 20;
                agent.Action = Use("ash-bed", "sleep", 30);
            }
        }
        jonah.Needs.Social = 12;
        jonah.SocialCooldown = 0;
        SocialModel.Feelings(w, "ren", "jonah").Friendship = 10;
        SocialModel.Feelings(w, "ren", "jonah").Resentment = 0;
        SocialModel.Feelings(w, "ren", "jonah").Closeness = 8;
        // Ren knows Jonah well enough that keeping their distance is a snub (from a near stranger it is not).
        SocialModel.Feelings(w, "ren", "jonah").Familiarity = 50;
        var friendship = SocialModel.Feelings(w, "ren", "jonah").Friendship;
        var before = SocialDay.SeekBias(w, "jonah", "ren");
        Assert.Equal("refuse", SocialOffers.AnswerOffer(w, jonah, ren, "walk").Kind);
        Actions.OfferSocial(w, jonah, ren.Id, "walk");
        Assert.True(SocialModel.Feelings(w, "ren", "jonah").Friendship < friendship);
        Assert.True(SocialModel.Feelings(w, "ren", "jonah").Resentment > 0);
        Assert.Contains("walk", Offers(w, jonah, ren));

        w.Clock.Day += 1;
        jonah.SocialCooldown = 0;
        var tomorrow = SocialOffers.SocialMenuOf(w, jonah, ren);
        Assert.DoesNotContain(tomorrow.Offers, (item) => item.Id == "walk");
        Assert.Contains(tomorrow.Offers, (item) => item.Id == "chat" && item.Label == "A short word");
        Assert.True(SocialDay.SeekBias(w, "jonah", "ren") < before);
        Assert.Equal("change", SocialOffers.AnswerOffer(w, jonah, ren, "walk").Kind);
        var intent = Decisions.ChooseIntent(w, jonah);
        Assert.Equal("seek", intent.Type);
        Assert.Equal("mira", intent.PartnerId);
    }

    [Fact]
    public void MakesYesterdaysConversationPullThoseTwoTogether()
    {
        var w = W();
        Clear(w);
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        mira.X = 28;
        mira.Z = 8;
        jonah.X = 29;
        jonah.Z = 8;
        SocialModel.Nudge(w, "jonah", "mira", ("friendship", 70), ("resentment", -40));
        SocialModel.Nudge(w, "mira", "jonah", ("friendship", 60), ("resentment", -30));
        Actions.OfferSocial(w, mira, jonah.Id, "chat");
        var group = SocialModel.SharedGroup(w, "mira", "jonah");
        Assert.NotNull(group);
        SocialModel.CloseGroup(w, group!.Id);
        var sameDay = SocialDay.SeekBias(w, "mira", "jonah");
        w.Clock.Day += 1;
        Assert.True(SocialDay.SeekBias(w, "mira", "jonah") > sameDay);
    }

    [Fact]
    public void StillCarriesAFightToTheFamilyWhoKeepTheirDistanceTheNextDay()
    {
        var w = W();
        Clear(w);
        var adele = P(w, "adele");
        var mira = P(w, "mira");
        adele.X = 28;
        adele.Z = 8;
        mira.X = 29;
        mira.Z = 8;
        SocialModel.Nudge(w, "mira", "adele", ("resentment", 55), ("friendship", 20), ("closeness", 10), ("trust", 20));
        var before = SocialDay.SeekBias(w, "jonah", "adele");
        Actions.OfferSocial(w, adele, mira.Id, "argue");
        Assert.Contains(w.Society.News, (item) => item.Kind == "fight" && item.HeardBy.Contains("jonah"));
        Assert.True(SocialModel.IsKin(w, "jonah", "mira", "sibling"));
        w.Clock.Day += 1;
        Assert.True(SocialDay.SeekBias(w, "jonah", "adele") < before);
    }

    [Fact]
    public void RoundTripsFeelingsFamilyAndAnOpeningSomeoneHasLearned()
    {
        var w = W();
        SocialModel.Feelings(w, "mira", "jonah").Friendship = 91;
        SocialModel.Feelings(w, "mira", "jonah").Resentment = 3;
        Actions.OfferSocial(w, P(w, "jonah"), "mira", "opening:harbor-hands");
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-12-07T00:00:00.000Z"));
        Assert.Equal(91, SocialModel.Feelings(loaded, "mira", "jonah").Friendship);
        Assert.NotEqual(91, SocialModel.Feelings(loaded, "jonah", "mira").Friendship);
        Assert.True(SocialModel.IsKin(loaded, "mira", "jonah"));
        Assert.Contains("mira", loaded.Society.Openings.First((item) => item.Id == "harbor-hands").KnownBy);
        Assert.Equal(Hearth.Core.Sim.Relationships.AffinityBetween(w, "mira", "jonah"), Hearth.Core.Sim.Relationships.AffinityBetween(loaded, "mira", "jonah"));
    }
}
