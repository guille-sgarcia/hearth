using System;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// test/jobs.test.ts. The HUD prompt check (`promptFor`) belongs to the view and is not ported; the
/// rest of that case is.
/// </summary>
public class JobsTests
{
    static void HoldOthers(World world, string id)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Id == id) continue;
            agent.Action = new SimAction { Type = "talk", PartnerId = id, Remaining = 100000 };
        }
    }

    static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);
    static WorkSite Site(string id) => Workplaces.WORK_SITES.First((site) => site.Id == id);
    static int WageCount(World world, string characterId) => world.Economy.Ledger.OfType<WageEntry>().Count((entry) => entry.CharacterId == characterId);

    [Fact]
    public void GivesEachPersonAWorkplaceThatAlreadyStandsOnTheLane()
    {
        var world = Worlds.CreateWorld(1);
        Assert.Equal(new[] { "adele", "hugo", "jonah", "maren", "mira", "nia", "ren", "soren", "tess" }, LaneJobs.LANE_JOBS.Select((job) => job.CharacterId).OrderBy((id) => id, StringComparer.Ordinal));
        foreach (var job in LaneJobs.LANE_JOBS)
        {
            var site = Workplaces.WORK_SITES.FirstOrDefault((item) => item.Id == job.WorkplaceId);
            Assert.NotNull(site);
            Assert.Equal(job.CareerId, site!.CareerId);
            Assert.Equal(site.Id, Workplaces.InsideWorkplace(site.UseX, site.UseZ)?.Id);
            var employment = world.Economy.Households.SelectMany((home) => home.Employments).FirstOrDefault((item) => item.CharacterId == job.CharacterId);
            Assert.Equal(site.Id, employment?.WorkplacePlaceId);
            Assert.Equal(job.CareerId, employment?.CareerId);
        }
    }

    [Fact]
    public void PaysForPlayingTheHarborShiftAndNotForAShiftAtSomeoneElsesWorkplace()
    {
        var world = Worlds.CreateWorld(1);
        HoldOthers(world, "mira");
        var mira = P(world, "mira");
        var harbor = Site("harbor");
        var bakery = Site("bakery");
        mira.X = bakery.UseX;
        mira.Z = bakery.UseZ;
        mira.Action = null;
        world.Control.Interact = true;
        SimLoop.Simulate(world, 0.05);
        Assert.Null(mira.Action);

        mira.X = harbor.UseX;
        mira.Z = harbor.UseZ;
        world.Control.Interact = true;
        SimLoop.Simulate(world, 0.05);
        Assert.Equal("shift", mira.Action?.Type);
        Assert.Equal("harbor", mira.Action?.WorkplaceId);
        var before = mira.Money;
        world.Clock.TimeScale = 90;
        SimLoop.Simulate(world, 1.2);
        Assert.Equal(before + Workplaces.WageOf(harbor) + 3, mira.Money);
        var paid = world.Economy.Ledger.OfType<WageEntry>().FirstOrDefault((entry) => entry.CharacterId == "mira");
        Assert.Equal("harbor", paid?.PlaceId);
    }

    [Fact]
    public void LetsTheShiftRunAwayFromTheWorkplaceAndDoesNotPayThatHourTwice()
    {
        var harbor = Site("harbor");
        var played = Worlds.CreateWorld(2);
        HoldOthers(played, "mira");
        var player = P(played, "mira");
        player.X = harbor.UseX;
        player.Z = harbor.UseZ;
        player.Action = new SimAction { Type = "shift", WorkplaceId = "harbor", Banked = 0 };
        played.Clock.TimeScale = 90;
        SimLoop.Simulate(played, 1.2);
        var playedPay = player.Money - 40;

        var running = Worlds.CreateWorld(2);
        HoldOthers(running, "mira");
        var away = P(running, "mira");
        Actions.AttendWork(running, away, "harbor", "alone");
        away.X = 12.9;
        away.Z = 6.45;
        away.Action = null;
        running.Clock.TimeScale = 90;
        SimLoop.Simulate(running, 1.2);
        Assert.Equal(playedPay, away.Money - 40);
        Assert.Equal(Workplaces.WageOf(harbor) + 3, playedPay);
        Duties.ChooseDuty(running, "harbor", "clear");
        Duties.RollDuties(running);
        Assert.Contains("coaster", Duties.DutyViewOf(running, "harbor")?.Demand);
        Assert.Equal("File the new coaster slip", Duties.DutyViewOf(running, "harbor")?.Choices.FirstOrDefault((choice) => choice.Id == "clear")?.Label);

        var both = Worlds.CreateWorld(2);
        HoldOthers(both, "mira");
        var standing = P(both, "mira");
        Actions.AttendWork(both, standing, "harbor", "alone");
        standing.X = harbor.UseX;
        standing.Z = harbor.UseZ;
        standing.Action = new SimAction { Type = "shift", WorkplaceId = "harbor", Banked = 0 };
        both.Clock.TimeScale = 90;
        SimLoop.Simulate(both, 1.2);
        Assert.Equal(playedPay, standing.Money - 40);
        Assert.Equal(1, WageCount(both, "mira"));
    }

    [Fact]
    public void PaysARunningShiftOnlyWhileThatWorkplaceIsOpen()
    {
        var world = Worlds.CreateWorld(3);
        HoldOthers(world, "mira");
        var mira = P(world, "mira");
        Actions.AttendWork(world, mira, "harbor", "alone");
        world.Clock.Minute = 20 * 60;
        world.Clock.TimeScale = 90;
        SimLoop.Simulate(world, 1.2);
        Assert.Equal(40, mira.Money);
    }

    [Fact]
    public void BillsRentOnSimpleMoneyAndPaysTrackedMoneyOnlyInsideTheWorkplace()
    {
        var simple = Worlds.CreateWorld(4);
        Link.SyncPurse(simple, Hearth.Core.Economy.Time.WEEK_SIM_SECONDS);
        Assert.Contains(simple.Economy.Ledger, (entry) => entry.Kind == "rent");
        Assert.DoesNotContain(simple.Economy.Ledger, (entry) => entry.Kind == "wage");

        var tracked = Worlds.CreateWorld(4);
        HoldOthers(tracked, "mira");
        Jobs.SetMoneyMode(tracked, "tracked");
        var mira = P(tracked, "mira");
        var harbor = Site("harbor");
        mira.X = 13.15;
        mira.Z = 7.15;
        mira.Action = new SimAction { Type = "shift", WorkplaceId = "harbor", Banked = 0 };
        tracked.Clock.Minute = 20 * 60;
        tracked.Clock.TimeScale = 90;
        SimLoop.Simulate(tracked, 1.2);
        Assert.Equal(40, mira.Money);

        tracked.Clock.Minute = 10 * 60;
        mira.X = harbor.UseX;
        mira.Z = harbor.UseZ;
        SimLoop.Simulate(tracked, 1.2);
        Assert.Equal(40 + Workplaces.WageOf(harbor) + 3, mira.Money);
        Assert.Equal(1, WageCount(tracked, "mira"));
    }

    [Fact]
    public void SendsAResidentToTheirWorkplaceDuringTheShiftButRespectsPlayerAutonomy()
    {
        var world = Worlds.CreateWorld(5);
        var adele = P(world, "adele");
        adele.Needs = SimulateTests.N(90, 90, 90, 40);
        adele.Action = null;
        adele.ThinkAt = 0;
        HoldOthers(world, "adele");
        Assert.Equal("press", LaneJobs.LANE_JOBS.FirstOrDefault((job) => job.CharacterId == "adele")?.WorkplaceId);
        Duties.ChooseDuty(world, "press", "notice");
        Duties.RollDuties(world);
        Assert.Contains("lane notice", Duties.DutyViewOf(world, "press")?.Demand);
        var mira = P(world, "mira");
        Assert.Equal("harbor", Decisions.ChooseIntent(world, mira).WorkplaceId);
        Autonomy.Set(world, mira, "off");
        var intent = Decisions.ChooseIntent(world, mira);
        Assert.Equal("wander", intent.Type);
        Assert.Null(intent.ObjectId);
        Assert.Null(intent.WorkplaceId);
    }

    [Fact]
    public void RemembersSimpleOrTrackedMoneyAndYesterdaysWorkplaceChoice()
    {
        var world = Worlds.CreateWorld(6);
        Jobs.SetMoneyMode(world, "tracked");
        Duties.ChooseDuty(world, "harbor", "hold");
        Duties.RollDuties(world);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-11-10T00:00:00.000Z"));
        Assert.Equal("tracked", loaded.MoneyMode);
        Assert.Contains("late boat", Duties.DutyViewOf(loaded, "harbor")?.Demand);
        Assert.Equal(40, P(loaded, "mira").Money);
    }
}
