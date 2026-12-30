using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class DailyTests
{
    static (World W, Agent P, CommuteJob Job) Morning(int seed, string id, double pace = 9)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        var p = w.Agents.Single(a => a.Id == id);
        w.Agents.Single(a => a.Role == "player").Role = "resident";
        p.Role = "player";
        foreach (var a in w.Agents)
        {
            Actions.CancelAction(w, a);
            a.Needs = SimulateTests.N(90, 95, 80, 80);
            a.Motives = Needs.StartingMotives(a.Needs);
        }
        w.Clock.Day = 2;
        w.Clock.TimeScale = pace;
        var job = Commute.Today(w, p)!;
        w.Clock.Minute = job.Start - 150;
        return (w, p, job);
    }

    [Fact]
    public void ALongDayIncludesTimeToFreshenUpAndHaveCompany()
    {
        var (w, _, _) = Morning(501, "mira");
        var worker = w.Agents.Single(a => a.Id == "adele");
        var job = Commute.Schedule(w, worker)!;
        w.Clock.Minute = job.Start;
        (worker.X, worker.Z) = (job.Site.UseX, job.Site.UseZ);
        worker.Motives!.Hygiene = worker.Motives.Fun = worker.Needs.Social = 16;
        Shift.BeginShift(worker, job.Site.Id, w);
        while (w.Clock.Minute < job.End - 1)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            Assert.Equal("shift", worker.Action?.Type);
            Assert.True(worker.Motives.Hygiene > 0 && worker.Motives.Fun > 0);
        }
        Assert.True(worker.Needs.Social > 22);
    }

    [Fact]
    public void NeighboursCanStopForAMorningWordWithoutGivingUpTheirCommutes()
    {
        var (w, player, _) = Morning(507, "mira");
        var friends = w.Agents.Where(a => a != player).Take(2).ToArray();
        w.Clock.Minute = 430;
        for (var i = 0; i < 2; i++)
        {
            var a = friends[i];
            a.Needs.Social = 16;
            a.SocialCooldown = 0;
            SocialModel.Feelings(w, a.Id, friends[1-i].Id).Friendship = 85;
            (a.X, a.Z) = (10, -1 - i);
            var site = Commute.Schedule(w, a)!.Site;
            Channels.Place(Channels.EnsureChannels(a), new Act { Type = "go", Waypoints = new() { new(39, a.Z) },
                Next = new Followup { Type = "arrive", By = "walk", Aim = CommuteAim.Work(site.Id) } });
            Channels.Mirror(a);
        }
        var walks = friends.Select(a => a.Action).ToList();
        SimLoop.Simulate(w, 2 / 9.0);
        Assert.NotNull(SocialModel.SharedGroup(w, friends[0].Id, friends[1].Id));
        SimLoop.Simulate(w, 12 / 9.0);
        for (var i = 0; i < 2; i++) Assert.Same(walks[i], friends[i].Action);
    }
}
