using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class DepartureTests
{
    static (World W, Agent A, CommuteJob Job) Morning(int seed, int day)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        w.Clock.Day = day;
        w.Clock.Minute = 400;
        w.Clock.TimeScale = 9;
        var a = w.Agents.Single(x => x.Id == "maren");
        Actions.CancelAction(w, a);
        a.ThinkAt = 0;
        a.SocialCooldown = 180;
        a.Needs = SimulateTests.N(82, 90, 80, 88);
        a.Motives = new Motives { Hygiene = 75, Comfort = 80, Fun = 80 };
        var job = Commute.Today(w, a)!;
        Assert.Equal("kiln-market", job.Site.Id);
        return (w, a, job);
    }

    static double Deadline(World w, Agent a, CommuteJob job)
    {
        for (int i = 0; i < 3; i++) w.Clock.Minute = Commute.Plan(w, a, job).LeaveBy - 5;
        return w.Clock.Minute + 5;
    }

    [Theory]
    [InlineData(7013, 5, "work")]
    [InlineData(10024, 3, "listen")]
    [InlineData(10050, 3, "read")]
    [InlineData(10006, 4, "dance")]
    [InlineData(10053, 4, "tidy")]
    [InlineData(10034, 3, "sit")]
    [InlineData(10045, 3, "watch")]
    public void ALeisureUseExitsNormallyAtTheDepartureDeadline(int seed, int day, string clip)
    {
        var (w, a, job) = Morning(seed, day);
        var piece = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind == "bed");
        (a.X, a.Z) = (piece.UseX, piece.UseZ);
        piece.OccupantId = a.Id;
        var due = Deadline(w, a, job);
        var activity = new Act { Type = "use", Clip = clip, Verb = "sit", ObjectId = piece.Id, Stage = "hold", Remaining = 65 };
        Channels.Place(Channels.EnsureChannels(a), activity);
        Channels.Mirror(a);
        SimLoop.Simulate(w, 4 / 9.0);
        Assert.Same(activity, a.Action);
        Assert.Equal("hold", activity.Stage);
        while (w.Clock.Minute < due) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Same(activity, a.Action);
        Assert.Equal("exit", activity.Stage);
        Assert.Equal(a.Id, piece.OccupantId);
        var end = w.Clock.Minute + 4;
        while (a.Action == activity && w.Clock.Minute < end) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.NotEqual(a.Id, piece.OccupantId);
        SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.True(Commute.WorkTrip(a.Action));
        while (w.Clock.Minute < job.Start + 15 && a.Action?.Type != "shift") SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Equal("shift", a.Action?.Type);
    }

    [Theory]
    [InlineData("bathe", false)]
    [InlineData("toilet", false)]
    [InlineData("dish", false)]
    [InlineData("eat", false)]
    [InlineData("work", true)]
    public void PersonalCareAndPlayerOrdersFinish(string clip, bool ordered)
    {
        var (w, a, job) = Morning(10006, 4);
        if (ordered)
        {
            w.Agents.Single(x => x.Role == "player").Role = "resident";
            a.Role = "player";
        }
        Deadline(w, a, job);
        var act = new Act { Type = "use", Verb = clip is "eat" or "dish" ? "eat" : "work", Clip = clip,
            ObjectId = w.Objects.First(o => o.ChunkId == a.HomeChunkId).Id, Remaining = 16, Stage = "hold" };
        if (act.Verb == "eat") a.Needs.Hunger = 20;
        Channels.Place(Channels.EnsureChannels(a), act);
        Channels.Mirror(a);
        SimLoop.Simulate(w, 6 / 9.0);
        Assert.Same(act, a.Action);
        Assert.Equal("hold", act.Stage);
    }

    [Fact]
    public void ReconsideringABoringStrollCannotPostponeDeparture()
    {
        var (w, a, job) = Morning(10017, 5);
        var due = Deadline(w, a, job);
        w.Clock.Minute = due;
        a.Motives!.Fun = 5;
        a.ThinkAt = Life.Now(w) + 3;
        Channels.Place(Channels.EnsureChannels(a), new Act { Type = "go",
            Waypoints = new() { new(a.X + 3, a.Z) }, Next = Followup.Idle() });
        Channels.Mirror(a);
        SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.True(Commute.WorkTrip(a.Action));
    }

    [Fact]
    public void DoNotStartAShowerFiveMinutesBeforeLeaving()
    {
        var (w, a, job) = Morning(10024, 3);
        Life.Relocate(w, a, "ash");
        var shower = w.Objects.First(o => o.Id == "ash-shower");
        (a.X, a.Z) = (shower.UseX, shower.UseZ);
        a.Motives!.Hygiene = 8;
        foreach (var o in w.Objects.Where(o => o != shower && ObjectActions.FixtureOf(o) is "sink" or "tub"))
            o.Unreachable = true;
        Deadline(w, a, job);
        Assert.NotEqual(shower.Id, Decisions.ChooseIntent(w, a).ObjectId);
        w.Clock.Minute -= 45;
        Assert.Equal(shower.Id, Decisions.ChooseIntent(w, a).ObjectId);
    }

    [Fact]
    public void RainDoesNotReduceTheTimeAllowedForTheSameCabRoute()
    {
        var (w, a, job) = Morning(7013, 5);
        var plans = Enumerable.Range(1, 60).Select(d =>
        {
            w.Clock.Day = d;
            return (Weathers.WeatherOf(w).Wet, Trip: Commute.Plan(w, a, job));
        }).ToArray();
        var dry = plans.First(p => !p.Wet).Trip;
        var wet = plans.First(p => p.Wet).Trip;
        Assert.Equal("ride", dry.Mode);
        Assert.Equal("ride", wet.Mode);
        Assert.True(wet.LeaveBy <= dry.LeaveBy);
    }
}
