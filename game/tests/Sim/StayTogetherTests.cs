using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class StayTogetherTests
{
    static (World W, Agent A, Agent B) Pair(int seed)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        w.Clock.Minute = 17 * 60 + 10;
        var a = w.Agents.First(p => p.Role == "player");
        var b = w.Agents.First(p => LifeStages.RomanceFits(w, a, p));
        foreach (var p in w.Agents)
        {
            Actions.CancelAction(w, p);
            p.Life!.OffDay = w.Clock.Day;
            p.Needs = SimulateTests.N(90, 90, 80, 80);
        }
        w.Society.Groups.Clear();
        (a.X, a.Z, b.X, b.Z) = (10, 0, 11.1, 0);
        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            var f = SocialModel.Feelings(w, from.Id, to.Id);
            f.Trust = f.Friendship = f.Attraction = f.Closeness = 80;
            f.Resentment = 0;
        }
        return (w, a, b);
    }

    static void Minutes(World w, double n) => SimLoop.Simulate(w, n / w.Clock.TimeScale);

    [Theory]
    [InlineData("kiss", "kiss", 1.5)]
    [InlineData("kind", "hug", 1.5)]
    [InlineData("fond", "hold hands", 1.5)]
    [InlineData("kiss", "kiss", 9)]
    public void AnAcceptedOrderStopsBothWalksAndResumesTheSameRoutes(string offer, string kind, double pace)
    {
        var (w, a, b) = Pair(7);
        w.Clock.TimeScale = pace;
        Assert.True(Actions.QueueWalk(w, a, 6, 0).Ok);
        Assert.True(Actions.QueueWalk(w, b, 15, 0).Ok);
        var first = a.Action;
        var second = b.Action;
        SimLoop.Simulate(w, Time.SUBSTEP);
        var positions = (a.X, a.Z, b.X, b.Z);
        Actions.OfferSocial(w, a, b.Id, offer);
        // The first 4.5 game minutes are held at all three clock speeds.
        for (int n = 0; n < Math.Round(4.5 / (Time.SUBSTEP * pace)); n++)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            Assert.Equal(positions, (a.X, a.Z, b.X, b.Z));
            Assert.Null(Channels.ReadChannels(a).Posture);
            Assert.Null(Channels.ReadChannels(b).Posture);
            Assert.Equal(kind, Touches.Of(w, a)?.Kind);
            Assert.Equal(kind, Touches.Of(w, b)?.Kind);
        }
        for (int n = 0; n < 130 && a.Action != first; n++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Same(first, a.Action);
        Assert.Same(second, b.Action);
        SimLoop.Simulate(w, 0.6);
        Assert.True(a.X < positions.Item1 && b.X > positions.Item3);
    }

    [Fact]
    public void APassingNeighbourCannotBuryTheRouteUnderStepAsideRequests()
    {
        var (w, a, b) = Pair(9210);
        (a.X, a.Z, b.X, b.Z) = (5, 0, 6.1, 0);
        Actions.QueueWalk(w, a, 35, 0);
        Actions.QueueWalk(w, b, 36, 0);
        var route = b.Action;
        var passer = w.Agents.First(p => p != a && p != b);
        (passer.X, passer.Z) = (7.4, 0);
        Actions.QueueWalk(w, passer, 1, 0);
        for (var i = 0; i < 5; ++i)
        {
            b.X = a.X + 1;
            b.Z = a.Z;
            Actions.OfferSocial(w, a, b.Id, "kind");
            Assert.True(TouchPause.Active(b));
            for (var step = 0; step < 180 && TouchPause.Active(b); ++step)
            {
                Assert.Same(route, Assert.Single(b.Channels!.Paused).Action);
                SimLoop.Simulate(w, Time.SUBSTEP);
            }
            Assert.Same(route, b.Action);
            SimLoop.Simulate(w, 0.3);
        }
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(4.5)]
    [InlineData(9)]
    public void GreetingCostsTheSameGameTimeEvenOnTheWayToWork(double scale)
    {
        var (w, a, b) = Pair(9216);
        w.Clock.TimeScale = scale;
        b.Life!.OffDay = null;
        var job = Commute.Schedule(w, b)!;
        w.Clock.Minute = job.Start - 19;
        b.ThinkAt = 0;
        Actions.UpdateCommutes(w);
        var route = b.Action;
        Assert.True(Commute.WorkTrip(route));
        Actions.OfferSocial(w, a, b.Id, "kind");
        Assert.True(TouchPause.Active(b));
        var start = Life.Now(w);
        while (TouchPause.Active(b) && Life.Now(w) < start + 12) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.InRange(Life.Now(w) - start, 5.9, 6.5);
        Assert.Same(route, b.Action);
        Assert.InRange(b.SocialCooldown, 0, 8);
    }

    [Fact]
    public void AResidentGreetingPausesAnErrandButDoesNotReplayTheApproach()
    {
        var (w, a, b) = Pair(7);
        a.Role = "resident";
        w.Agents.First(p => p != a && p != b).Role = "player";
        Actions.QueueWalk(w, b, 15, 0);
        var errand = b.Action;
        a.X = 6;
        Actions.BeginIntent(w, a, new Intent { Type = "seek", PartnerId = b.Id });
        Assert.Equal("talk", a.Action?.Next?.Type);
        a.X = 10;
        var reply = SocialOffers.PerformSocial(w, a, b, "kind");
        Assert.False(reply.Refused);
        SimLoop.Simulate(w, 2);
        Assert.Equal("hug", Touches.Of(w, a)?.Kind);
        Assert.Equal(11.1, b.X, 4);
        Assert.DoesNotContain(Channels.ActivitiesOf(a), act => act.Next?.PartnerId == b.Id);
        SimLoop.Simulate(w, 2.5);
        Assert.Same(errand, b.Action);
        Assert.True(b.X > 11.1);
    }

    [Fact]
    public void ANewOrderCutsTheTouchShortWithoutLosingTheOtherWalk()
    {
        var (w, a, b) = Pair(7);
        Actions.QueueWalk(w, b, 15, 0);
        var walk = b.Action;
        Actions.OfferSocial(w, a, b.Id, "kiss");
        Minutes(w, 1);
        Assert.Equal("kiss", Touches.Of(w, b)?.Kind);
        Assert.True(Actions.QueueWalk(w, a, 7, 0).Ok);
        SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Equal("go", a.Action?.Type);
        Assert.Same(walk, b.Action);
        Assert.Null(Touches.Of(w, b));
    }

    [Fact]
    public void ASecondTouchKeepsTheFirstDestination()
    {
        var (w, a, b) = Pair(9211);
        Actions.QueueWalk(w, a, 6, 0);
        var go = a.Action;
        Actions.OfferSocial(w, a, b.Id, "kind");
        Minutes(w, 1);
        Actions.OfferSocial(w, a, b.Id, "kiss");
        Assert.Equal("kiss", Touches.Of(w, a)?.Kind);
        Minutes(w, 8);
        Assert.Same(go, a.Action);
    }

    [Fact]
    public void StarvationDuringAHugSupersedesTheOldErrand()
    {
        var (w, a, b) = Pair(9203);
        Actions.QueueWalk(w, b, 25, 0);
        var old = b.Action;
        Actions.OfferSocial(w, a, b.Id, "kind");
        Assert.True(TouchPause.Active(b));
        b.Needs.Hunger = 3;
        Minutes(w, 2);
        Assert.DoesNotContain(old, Channels.ActivitiesOf(b));
        Assert.Equal("eat", b.Action?.Next?.Verb ?? b.Action?.Verb);
    }

    [Fact]
    public void AResidentCanBeRedirectedDuringATouch()
    {
        var (w, a, b) = Pair(9218);
        Actions.QueueWalk(w, b, 25, 0);
        Actions.OfferSocial(w, a, b.Id, "kind");
        Assert.True(Actions.QueueWalk(w, b, 16, 0).Ok);
        Minutes(w, 1);
        Assert.Equal(16, b.Action!.Waypoints![^1].X, 2);
        Assert.False(TouchPause.Active(a));
    }

    [Fact]
    public void KindWordsWithoutAHugStillOverrideFreeWill()
    {
        var (w, a, b) = Pair(9222);
        SocialModel.Feelings(w, a.Id, b.Id).Friendship = 10;
        Actions.QueueWalk(w, a, 6, 0);
        a.Life!.SelfDirected = true;
        Actions.OfferSocial(w, a, b.Id, "kind");
        Assert.False(TouchPause.Active(a));
        Assert.False(Autonomy.PlayingSelf(a));
    }

    [Fact]
    public void TheGroupsOriginalSpeakerNeedNotBeInTheHug()
    {
        var (w, a, b) = Pair(9223);
        Actions.QueueWalk(w, b, 20, 0);
        Actions.OfferSocial(w, a, b.Id, "kind");
        var g = SocialModel.SharedGroup(w, a.Id, b.Id)!;
        g.StartedBy = w.Agents.First(p => p != a && p != b).Id;
        Minutes(w, 3);
        Assert.Null(g.Chat);
    }

    [Fact]
    public void ASpouseDoesNotAskForAnAlreadyBookedEvening()
    {
        var (w, a, b) = Pair(9252);
        a.Role = "resident";
        Life.Couple(w, a, b, "partners");
        Life.BondOf(w, a.Id, b.Id)!.Union = "married";
        Assert.NotNull(Happenings.HostGathering(w, b.Id, "party", "Party", w.Clock.Day + 1));
        Assert.NotEqual("plan_date", Life.OfferFor(w, a, b));
    }

    [Fact]
    public void AfterReloadThePausedWalkStillReachesItsDestination()
    {
        var (w, a, b) = Pair(5);
        Actions.QueueWalk(w, a, 6, 0);
        a.Life!.SelfDirected = true;
        Actions.OfferSocial(w, a, b.Id, "kiss");
        Minutes(w, 2);
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
        a = w.Agents.Single(p => p.Role == "player");
        Assert.Equal("kiss", Touches.Of(w, a)?.Kind);
        Minutes(w, 1);
        Assert.Equal(10, a.X, 4);
        for (int i = 0; i < 300 && Math.Abs(a.X - 6) > 0.2; i++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.InRange(a.X, 5.8, 6.2);
    }

    static (World W, Agent A, Agent B, TownEvent Party) Wedding(int seed)
    {
        var (w, a, b) = Pair(seed);
        Life.Couple(w, a, b, "partners");
        var bond = Life.BondOf(w, a.Id, b.Id)!;
        bond.Union = "engaged";
        var party = Happenings.HostGathering(w, a.Id, "wedding", "Wedding", w.Clock.Day, 1080, 1260,
            "cinder-green", w.Agents.Select(p => p.Id))!;
        bond.MeetingId = party.Id;
        w.Clock.TimeScale = 9;
        // Everyone walks in. No staged poses or direct calls to Meetings.
        for (var i = 0; i < w.Agents.Count; i++)
            (w.Agents[i].X, w.Agents[i].Z) = (30 + i, 16);
        Minutes(w, 60);
        Assert.Equal("married", bond.Union);
        return (w, a, b, party);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    public void NewlywedsRemainCloseAndFreeOfOtherChatsWhileGuestsDriftHome(int seed)
    {
        var (w, a, b, party) = Wedding(seed);
        var guests = Happenings.There(w, party).Count(p => p != a && p != b);
        Assert.True(guests >= 2);
        for (var i = 0; i < 40; i++)
        {
            Assert.Equal(party.Id, a.Action?.EventId);
            Assert.Equal(party.Id, b.Action?.EventId);
            Assert.Equal("linger", a.Action?.Type);
            Assert.Equal("linger", b.Action?.Type);
            Assert.Null(SocialModel.GroupOf(w, a.Id));
            Assert.Null(SocialModel.GroupOf(w, b.Id));
            Assert.InRange(Sight.Gap(a, b), 0.55, 1.9);
            Assert.Null(Live.Held(w, a));
            Assert.Null(Live.Held(w, b));
            Minutes(w, 1);
        }
        Assert.True(Happenings.There(w, party).Count(p => p != a && p != b) < guests);
    }

    [Fact]
    public void SpousesCanAskEachOtherOutAgainAfterTheFirstWeek()
    {
        var (w, a, b, _) = Wedding(7);
        a.Role = "resident";
        double DateScore() => SocialStories.Score(w, b, a, "plan_date",
            SocialModel.Feelings(w, b.Id, a.Id), SocialModel.Feelings(w, a.Id, b.Id));
        Assert.True(double.IsNegativeInfinity(DateScore()));
        w.Clock.Day += 7;
        Assert.True(DateScore() > 0);
        Assert.Equal("plan_date", Life.OfferFor(w, b, a));
        a.Role = "player";
        Assert.NotEqual("plan_date", Life.OfferFor(w, b, a));
    }

    [Fact]
    public void AnUrgentNeedOrAnOrderOverridesTheReception()
    {
        var (w, a, b, party) = Wedding(7);
        Assert.Equal(party.Id, a.Action?.EventId);
        Assert.True(Actions.QueueWalk(w, a, party.X - 3, party.Z).Ok);
        b.Needs.Hunger = 4;
        SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.NotEqual(party.Id, a.Action?.EventId);
        Assert.NotEqual(party.Id, b.Action?.EventId);
    }
}
