using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// test/review-sim-fixes.test.ts. The last case ("carries visits ... to the window's world") checks
/// live-tick.ts, the worker-to-window message of the web build; the Godot build shares the world
/// through <see cref="SimThread"/> snapshots instead (SimThreadTests), so that case is not ported.
/// </summary>
public class ReviewSimFixesTests
{
    static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);

    [Fact]
    public void KeepsEveryResidentWashedAndMovingAndEndsVisitsOverTwoDays()
    {
        var world = Worlds.CreateWorld(7);
        world.Clock.TimeScale = 1.5;
        var lowestNia = 100.0;
        var visitsSeen = 0;
        var longestVisit = 0.0;
        var stuckSince = new Dictionary<string, int>();
        var worstStuck = 0;
        for (var m = 0; m < 1440 * 2; m += 1)
        {
            for (var k = 0; k < 14; k++) SimLoop.Simulate(world, 0.05);
            var now = world.Clock.Day * 1440 + world.Clock.Minute;
            foreach (var visit in world.Visits)
            {
                visitsSeen += 1;
                longestVisit = Math.Max(longestVisit, now - (visit.Since ?? now));
            }
            if (m > 1440) lowestNia = Math.Min(lowestNia, Needs.MotiveLevelsOf(P(world, "nia")).Hygiene);
            foreach (var agent in world.Agents)
            {
                if (agent.Role == "player") continue;
                var arrived = Channels.RunningActivities(agent).Any((action) => action.Type == "go" && action.Waypoints!.Count == 0);
                if (!arrived) stuckSince.Remove(agent.Id);
                else
                {
                    if (!stuckSince.ContainsKey(agent.Id)) stuckSince[agent.Id] = m;
                    worstStuck = Math.Max(worstStuck, m - stuckSince[agent.Id]);
                }
            }
        }
        Assert.True(lowestNia > 0);
        Assert.True(visitsSeen > 0);
        Assert.True(longestVisit <= Households.VISIT_MINUTES + 1);
        Assert.True(worstStuck < 5);
        foreach (var agent in world.Agents)
        {
            if (agent.Role != "player") Assert.True(agent.Needs.Hunger > 0, agent.Id);
        }
    }

    [Fact]
    public void StartsAdeleAndRenAsGuestsAtAshAndSeesThemHomeAfterTheVisitsTime()
    {
        var world = Worlds.CreateWorld(1);
        Assert.True(Households.IsGuest(world, "adele", "ash"));
        Assert.True(Households.IsGuest(world, "ren", "ash"));
        var opened = world.Clock.Day * 1440 + world.Clock.Minute;
        Assert.All(world.Visits, (visit) => Assert.Equal(opened, visit.Since));
        world.Clock.Minute += Households.VISIT_MINUTES - 1;
        Households.EndVisits(world);
        Assert.True(Households.IsGuest(world, "adele", "ash"));
        world.Clock.Minute += 2;
        Households.EndVisits(world);
        Assert.Empty(world.Visits);
        var sofa = world.Objects.First((obj) => obj.Id == "ash-sofa");
        Assert.False(Households.MayEnter(world, P(world, "adele"), sofa));
    }

    [Fact]
    public void EndsAVisitAtNightAndWhenTheGuestGoesHomeToUseSomething()
    {
        var world = Worlds.CreateWorld(2);
        world.Clock.Minute = 21 * 60;
        Households.EndVisits(world);
        Assert.Empty(world.Visits);

        world.Clock.Minute = 14 * 60;
        var adele = P(world, "adele");
        Assert.True(Households.ArriveGuest(world, adele, "ash"));
        Actions.CancelAction(world, adele);
        Actions.BeginIntent(world, adele, Intent.Use("eat", "birch-cupboard"));
        Assert.False(Households.IsGuest(world, "adele", "ash"));
    }

    [Fact]
    public void ScoresAVisitFromABaseOf30AndAsksNobodyOverLateAtNight()
    {
        Assert.Equal(30, Decisions.VISIT_BASE);
        var world = Worlds.CreateWorld(4);
        Households.LeaveGuest(world, "adele");
        Households.LeaveGuest(world, "ren");
        var jonah = P(world, "jonah");
        jonah.Needs = SimulateTests.N(90, 90, 20, 90);
        jonah.SocialCooldown = 0;
        var door = Households.DoorStep("birch-house")!.Value;
        jonah.X = door.X;
        jonah.Z = door.Z + 4;
        world.Clock.Minute = 22 * 60;
        for (var i = 0; i < 20; i++) Assert.NotEqual("visit", Decisions.ChooseIntent(world, jonah).Type);
    }

    [Fact]
    public void PaysAShiftThatIsLeftRunning()
    {
        var world = Worlds.CreateWorld(3);
        world.Clock.Minute = 9 * 60;
        world.Clock.TimeScale = 90;
        Jobs.SetShiftRun(world, "jonah", true);
        var jonah = P(world, "jonah");
        var before = Link.PurseMarks(world);
        for (var i = 0; i < 10; i++) SimLoop.Simulate(world, 0.05);
        Assert.True(world.ShiftBank.Get("jonah") > 0);
        for (var i = 0; i < 20; i++) SimLoop.Simulate(world, 0.05);
        Assert.Contains(jonah.Memory, (line) => Regex.IsMatch(line.Text, "^Earned \\d+ marks from the "));
        Assert.True(Link.PurseMarks(world) > before);
    }

    [Fact]
    public void LetsAPausedSitGoWhenAChatEndsThroughDropMemberOrALeave()
    {
        foreach (var how in new[] { "drop", "leave" })
        {
            var world = Worlds.CreateWorld(5);
            var adele = P(world, "adele");
            var ren = P(world, "ren");
            Actions.CancelAction(world, adele);
            Actions.CancelAction(world, ren);
            var sofa = world.Objects.First((obj) => obj.Id == "ash-sofa");
            var sit = new SimAction { Type = "use", ObjectId = sofa.Id, Verb = "sit", Clip = "sit", Remaining = 40, Stage = "hold", Label = "Sit" };
            var talk = new SimAction { Type = "talk", PartnerId = "ren", Remaining = 20 };
            adele.Channels = new BodyChannels { Posture = null, Hands = null, Attention = talk, Paused = new List<PausedActivity> { new() { Channel = "posture", Action = sit } } };
            adele.Action = talk;
            sofa.OccupantId = adele.Id;
            adele.X = sofa.UseX + 4;
            adele.Z = sofa.UseZ;
            ren.Channels = new BodyChannels { Attention = new SimAction { Type = "talk", PartnerId = "adele", Remaining = 20 }, Paused = new List<PausedActivity>() };
            ren.Action = ren.Channels.Attention;
            SocialModel.FormGroup(world, new List<string> { "adele", "ren" }, "stand", "chat", "ren", "ren", 20);
            if (how == "drop") SocialModel.DropMember(world, "ren");
            else SocialOffers.PerformSocial(world, adele, ren, "leave");
            Assert.Null(adele.Channels?.Attention);
            Assert.NotEqual("talk", adele.Action?.Type);
            Assert.Null(sofa.OccupantId);
        }
    }
}
