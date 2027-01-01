using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review of swarm/road f488efa9. Each of these states a rule the change makes; the names say what is asked. Those that fail show a fault.</summary>
[Collection("Walk field")]
public class RoadReviewTests : IDisposable
{
    readonly ITestOutputHelper _log;
    public RoadReviewTests(ITestOutputHelper log) { _log = log; BuildLife.ResetPublished(); }
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Lane()
    {
        var w = Worlds.CreateLane();
        for (var i = 0; i < w.Agents.Count; i++)
        {
            Actions.CancelAction(w, w.Agents[i]);
            (w.Agents[i].X, w.Agents[i].Z, w.Agents[i].Story) = (20 + i * 1.4, 16, 0);
        }
        return w;
    }

    static void Hail(Agent a, double x, bool north, CommuteAim aim)
    {
        (a.X, a.Z, a.Story) = (x, Road.WaitZ(north), 0);
        Channels.Place(Channels.EnsureChannels(a), new Act { Type = "go", Waypoints = new(), Next = new() { Type = "board", Aim = aim }, Stuck = 0 }, true);
        Channels.Mirror(a);
    }

    static CarPose Car(Agent a) => new(a.X, a.Z, Math.Sin(a.Yaw), Math.Cos(a.Yaw));
    static bool Rides(Agent a) => a.Action?.Type == "ride";
    static bool Meet(Agent a, Agent b) => Rides(a) && Rides(b) && Road.TooNear(Car(a), Car(b), -.05, -.05);
    static string Say(Agent a) => $"{a.Id} {a.X:0.00},{a.Z:0.00} {a.Action?.Type}/{a.Action?.Next?.Type}";

    [Fact]
    public void ACarIsNeverMadeWhereAnotherStands()
    {
        var w = Lane();
        var p = w.Agents.Take(6).ToArray();
        // Five cars wait at one kerb, a sixth person comes out of the same door.
        var xs = new[] { 10, 13.6, 6.4, 17.2, 2.8 };
        for (var i = 0; i < 5; i++) { Hail(p[i], xs[i], true, CommuteAim.Work("harbor")); Actions.ProgressAction(w, p[i], .0001, .0001); }
        Assert.All(p.Take(5), a => Assert.True(Rides(a)));
        Hail(p[5], 10, true, CommuteAim.Work("harbor"));
        Actions.ProgressAction(w, p[5], .0001, .0001);
        var held = 0.0; string? met = null;
        for (var t = 0.0; t < 60 && p.Any(Rides); t += .05)
        {
            foreach (var a in p) Actions.ProgressAction(w, a, .05, .075);
            for (var i = 0; i < 6; i++) for (var k = i + 1; k < 6; k++) if (Meet(p[i], p[k])) { held += .05; met ??= $"{Say(p[i])} in {Say(p[k])}"; }
        }
        Assert.True(met == null, $"{met}, for {held:0.0} s");
    }

    [Theory]
    [InlineData(-3.6)] [InlineData(-2)] [InlineData(0)] [InlineData(2)] [InlineData(3)] [InlineData(5)]
    public void TwoWhoTurnRoundOppositeEachOtherDoNotWaitForEachOther(double apart)
    {
        var w = Lane();
        var (a, b) = (w.Agents[0], w.Agents[1]);
        Hail(a, 58.4, true, CommuteAim.Home());
        Hail(b, 58.4 + apart, false, CommuteAim.Work("press"));
        var still = 0.0; var stood = 0.0; var t = 0.0; var walked = "";
        for (; t < 90 && (Rides(a) || Rides(b) || t < 1); t += .05)
        {
            var was = (a.X, b.X, Rides(a), Rides(b));
            Actions.ProgressAction(w, a, .05, .075); Actions.ProgressAction(w, b, .05, .075);
            if (Rides(a) && Rides(b) && a.X == was.Item1 && b.X == was.Item2) { stood += .05; still = Math.Max(still, stood); } else stood = 0;
            if (was.Item3 && !Rides(a) && a.X > 20 || was.Item4 && !Rides(b) && b.X < 100) walked = $"{Say(a)} / {Say(b)} after {t:0.0} s";
        }
        _log.WriteLine($"apart {apart}: both stood {still:0.0} s, {walked}");
        Assert.True(still < 5, $"both cars stood {still:0.0} s ({still * 1.5:0} minutes at the normal pace) and then somebody walked: {walked}");
    }

    /// <summary>Somebody in a cab is offered a chat by the played person: the usual card, no order to the rider.</summary>
    [Fact]
    public void ARideBrokenOffForAChatDoesNotStartAgainInTheMiddleOfTheRoad()
    {
        var w = Lane();
        var me = w.Agents.First(a => a.Role == "player"); var rider = w.Agents.First(a => a != me);
        foreach (var a in new[] { me, rider }) { a.Needs = SimulateTests.N(80, 80, 80, 40); a.Motives = Needs.StartingMotives(a.Needs); a.SocialCooldown = 0; a.ThinkAt = 1e9; }
        w.Clock.Minute = 11 * 60;
        Hail(rider, 10, true, CommuteAim.Work("press"));
        for (var t = 0.0; t < 3; t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.True(Rides(rider));
        (me.X, me.Z, me.Story) = (rider.X + 6, -1.2, 0);
        var said = ""; foreach (var offer in new[] { "chat", "smalltalk", "talk", "joke", "greet" }) { said = Actions.OfferSocial(w, me, rider.Id, offer); if (!Rides(rider)) break; }
        _log.WriteLine($"{said} -> {Say(rider)}, paused {string.Join(",", rider.Channels?.Paused.Select(q => q.Action.Type) ?? Array.Empty<string>())}");
        if (Rides(rider)) { Assert.Fail("not taken up: " + said); }
        var jump = "";
        for (var t = 0.0; t < 400 && jump == ""; t += .05)
        {
            var (x, z, r) = (rider.X, rider.Z, Rides(rider)); SimLoop.Simulate(w, .05);
            var d = Math.Sqrt(Math.Pow(rider.X - x, 2) + Math.Pow(rider.Z - z, 2));
            if (Rides(rider) && !r && d > 2 || Rides(rider) && r && d > 1) jump = $"after {t:0.0} s from {x:0.00},{z:0.00} to {Say(rider)}, {d:0.0} m";
        }
        Assert.True(jump == "", jump);
    }

    [Fact]
    public void AnOldRideNearItsDoorGoesOnToTheDoor()
    {
        foreach (var left in new[] { .5, 1, 2, 3, 3.7, 5 })
        {
            var w = Lane(); var a = w.Agents[0]; var site = Workplaces.WorkSiteById("press")!;
            (a.X, a.Z, a.Yaw) = (site.DoorX - left, StreetMap.LANE_Z, Math.PI / 2);
            Channels.Place(Channels.EnsureChannels(a), new Act { Type = "ride", Aim = CommuteAim.Work("press"), Waypoints = new() { new(site.DoorX, StreetMap.LANE_Z) } }, true); Channels.Mirror(a);
            Actions.JoinRoads(w); var t = 0.0; var start = Say(a) + $" yaw {a.Yaw:0.0}";
            for (; t < 60 && Rides(a); t += .05) Actions.ProgressAction(w, a, .05, .075);
            _log.WriteLine($"{left} m before the door: {start}, {t:0.0} s more by car");
            Assert.True(t < 4, $"{left} m before the door it takes {t:0.0} s more: {start}");
        }
    }

    [Theory]
    [InlineData("hugo", "reading-room")] [InlineData("tess", "clinic")] [InlineData("soren", "press")] [InlineData("maren", "kiln-market")]
    public void ACarThatStopsSoonerForAWalkStillGetsThemThereInTime(string who, string place)
    {
        double worst = 99; var tell = "";
        for (var before = 70; before <= 90; before += 5)
        {
            var w = Lane(); w.Clock.Day = 2; var a = w.Agents.First(x => x.Id == who); var job = Commute.Today(w, a);
            if (job == null || job.Site.Id != place) { _log.WriteLine($"{who} works at {job?.Site.Id}"); return; }
            foreach (var o in w.Agents) { o.ThinkAt = 1e9; if (o != a && o.Life != null) o.Life.Autonomy = "off"; }
            a.Needs = SimulateTests.N(90, 90, 90, 90); a.Motives = Needs.StartingMotives(a.Needs);
            var door = Commute.HomeDoor(a); w.Clock.Minute = job.Start - before; Commute.MarkGoing(a, 2, place, "ride"); Hail(a, Road.PickUpX(door.X), door.Z > 0, CommuteAim.Work(place));
            double left = 0; for (var t = 0.0; t < 90 && !Commute.AtWorkplace(a, job.Site); t += .05) { SimLoop.Simulate(w, .05); }
            left = job.Start - w.Clock.Minute; if (left < worst) (worst, tell) = (left, $"off {before} minutes before: there {left:0.0} minutes before opening");
            _log.WriteLine($"{who} {tell} wet {Weathers.WeatherOf(w).Wet}, {before} -> {left:0.0}");
        }
        Assert.True(worst > 2, tell);
    }

    [Fact]
    public void AWrongNumberInASaveDoesNotReachThePerson()
    {
        var w = Lane(); var a = w.Agents[0]; Hail(a, 10, true, CommuteAim.Work("press"));
        for (var t = 0.0; t < 3; t += .05) Actions.ProgressAction(w, a, .05, .075);
        a.Action!.Along = double.NaN; Actions.ProgressAction(w, a, .05, .075);
        Assert.True(double.IsFinite(a.X), "the person is nowhere: " + Say(a));
    }

    /// <summary>The played person rides, and the player clicks a neighbour in a front garden and picks "Chat": out, a chat, and then?</summary>
    [Fact]
    public void WhoGotOutForAChatIsNotThrownIntoAnotherCar()
    {
        var w = Lane();
        var me = w.Agents.First(a => a.Role == "player"); var other = w.Agents.First(a => a != me);
        foreach (var a in new[] { me, other }) { a.Needs = SimulateTests.N(80, 80, 80, 40); a.Motives = Needs.StartingMotives(a.Needs); a.SocialCooldown = 0; a.ThinkAt = 1e9; }
        w.Clock.Minute = 11 * 60;
        Hail(me, 10, true, CommuteAim.Work("press"));
        for (var t = 0.0; t < 3; t += .05) Actions.ProgressAction(w, me, .05, .075);
        Assert.True(Rides(me));
        (other.X, other.Z, other.Story) = (me.X + 6, 1.5, 0);
        _log.WriteLine(Actions.OfferSocial(w, me, other.Id, "chat") + " -> " + Say(me));
        Assert.False(Rides(me));
        for (var t = 0.0; t < 400; t += .05)
        {
            var (x, z, was) = (me.X, me.Z, Say(me)); SimLoop.Simulate(w, .05);
            var d = Math.Sqrt(Math.Pow(me.X - x, 2) + Math.Pow(me.Z - z, 2));
            Assert.True(d < 2, $"after {t:0.0} s thrown {d:0.0} m, from {was} to {Say(me)}");
        }
    }

    /// <summary>At the fastest pace the played person's ride home goes six times slower than everybody else's. Whoever drives behind them must still get home.</summary>
    [Fact]
    public void NobodyIsHeldUpForHoursBehindThePlayedPersonsCar()
    {
        double Ride(bool played)
        {
            var w = Lane(); w.Clock.Minute = 17 * 60; w.Clock.TimeScale = Time.PACE_SCALE[3];
            var me = w.Agents.First(a => a.Role == "player"); var other = w.Agents.First(a => a != me);
            foreach (var a in w.Agents) { a.ThinkAt = 1e9; a.Needs = SimulateTests.N(90, 90, 90, 90); a.Motives = Needs.StartingMotives(a.Needs); if (a.Life != null) { a.Life.Autonomy = "off"; a.Life.SelfDirected = null; } }
            if (played) { Hail(me, 95, true, CommuteAim.Home()); for (var t = 0.0; t < 6; t += .05) Actions.ProgressAction(w, me, .05, .075); Assert.True(Rides(me), Say(me)); }
            Hail(other, 112, true, CommuteAim.Home());
            var from = w.Clock.Minute; for (var t = 0.0; t < 90 && (Rides(other) || t < 1); t += .05) SimLoop.Simulate(w, .05);
            return w.Clock.Minute - from;
        }
        var (alone, behind) = (Ride(false), Ride(true));
        _log.WriteLine($"alone {alone:0} minutes, behind the played person {behind:0}");
        Assert.True(behind < alone + 30, $"alone {alone:0} minutes, behind the played person {behind:0}");
    }
}
