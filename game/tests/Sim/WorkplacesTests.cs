using System;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/workplaces.test.ts.</summary>
public class WorkplacesTests
{
    static readonly string[] NAMED = { "Harbor", "Bakery", "Ferry", "Dye works", "Orchard", "Kiln market", "Ellison stall", "Print shop", "Lane clinic", "Reading room" };

    static WorkSite Site(string id) => Workplaces.WORK_SITES.First((site) => site.Id == id);

    [Fact]
    public void GivesEveryCatalogCareerAStationInsideItsOwnBuilding()
    {
        Assert.Equal(NAMED, Workplaces.WORK_SITES.Select((site) => site.Name));
        var careers = Workplaces.WORK_SITES.Select((site) => site.CareerId).ToHashSet();
        foreach (var career in Catalog.CAREERS) Assert.True(careers.Contains(career.Id), career.Id);
        foreach (var site in Workplaces.WORK_SITES)
        {
            Assert.True(Workplaces.WageOf(site) > 0, site.Id);
            Assert.True(site.UseZ > site.MinZ + 0.5);
            Assert.True(site.UseZ < site.MaxZ);
            Assert.False(Layout.PointBlocked(site.UseX, site.UseZ), $"{site.Id} station");
            Assert.False(Layout.PointBlocked(site.DoorX, site.MinZ), $"{site.Id} door");
            Assert.False(Layout.PointBlocked(site.DoorX, 1.7), $"{site.Id} approach");
            Assert.NotNull(Grid.FindPath(site.DoorX, 1.7, site.UseX, site.UseZ));
        }
        var harbor = Workplaces.WORK_SITES[0];
        var press = Workplaces.WORK_SITES[^1];
        Assert.True(press.UseX > harbor.UseX);
        Assert.Equal(6, Workplaces.WageOf(harbor));
        Assert.Equal(4, Workplaces.WageOf(Site("press")));
        Assert.Equal(3, Workplaces.WageOf(Site("ellison-stall")));
    }

    [Fact]
    public void WalksFromAshAlongTheLaneToTheHarborAndOnToThePress()
    {
        var harbor = Workplaces.WORK_SITES[0];
        var fromAsh = Grid.FindPath(10.4, 10.35, harbor.UseX, harbor.UseZ);
        Assert.NotNull(fromAsh);
        Assert.Contains(fromAsh!, (point) => point.Z < 2.2);
        Assert.All(fromAsh!, (point) => Assert.True(point.Z > -12 && point.Z < 14));
        for (var i = 0; i < Workplaces.WORK_SITES.Count - 1; i += 1)
        {
            var left = Workplaces.WORK_SITES[i];
            var right = Workplaces.WORK_SITES[i + 1];
            var path = Grid.FindPath(left.UseX, left.UseZ, right.UseX, right.UseZ);
            Assert.NotNull(path);
            Assert.True(path!.Any((point) => point.Z < left.MinZ - 0.3), $"{left.Id} returns to the street");
        }
    }

    [Fact]
    public void PaysTheHarborWageForAnHourOnShiftAndBanksAPartialHour()
    {
        var world = Worlds.CreateWorld(1);
        var player = world.Agents.First((agent) => agent.Role == "player");
        var harbor = Workplaces.WORK_SITES[0];
        player.X = harbor.UseX;
        player.Z = harbor.UseZ;
        player.Action = null;
        world.Control.Interact = true;
        SimLoop.Simulate(world, 0.05);
        var started = player.Action;
        Assert.True(started != null && started.Type == "shift", "expected a harbor shift");
        Assert.Equal("harbor", started!.WorkplaceId);
        var before = player.Money;
        SimLoop.Simulate(world, 20);
        Assert.Equal(before, player.Money);
        var banking = player.Action;
        Assert.True(banking != null && banking.Type == "shift", "shift ended early");
        Assert.True(banking!.Banked > 1500);
        SimLoop.Simulate(world, 20.5);
        Assert.Equal(before + Workplaces.WageOf(harbor) + Workplaces.WageOf(Site("ellison-stall")), player.Money);
        Assert.Contains(player.Memory, (item) => item.Text.Contains("Harbor"));
    }

    [Fact]
    public void PaysNothingOutsideTheShiftAndStopsWhenThePlayerWalksOff()
    {
        var world = Worlds.CreateWorld(2);
        var player = world.Agents.First((agent) => agent.Role == "player");
        var ferry = Site("ferry");
        Autonomy.Set(world, player, "off"); // Only Off stays on a closed shift until walked away.
        player.X = ferry.UseX;
        player.Z = ferry.UseZ;
        world.Clock.Minute = 20 * 60;
        player.Action = new SimAction { Type = "shift", WorkplaceId = "ferry", Banked = 0 };
        var before = player.Money;
        SimLoop.Simulate(world, 40.5);
        Assert.Equal(before, player.Money);
        var night = player.Action;
        Assert.True(night != null && night.Type == "shift", "night shift ended");
        Assert.Equal(0, night!.Banked);

        world.Clock.Minute = 10 * 60;
        player.Action = new SimAction { Type = "shift", WorkplaceId = "ferry", Banked = 0 };
        var stood = player.X;
        Assert.True(Actions.QueueWalk(world, player, player.X + 4, player.Z, 0).Ok);
        SimLoop.Simulate(world, 0.2);
        Assert.NotEqual("shift", player.Action?.Type);
        Assert.True(Math.Abs(player.X - stood) < 2);
        var left = player.Money;
        SimLoop.Simulate(world, 40);
        // The ferry shift has ended. The Ellison stall is open, so that hour still pays.
        Assert.Equal(left + Workplaces.WageOf(Site("ellison-stall")), player.Money);
    }

    [Fact]
    public void CountsOnlyTheOpenHoursOfAShift()
    {
        Assert.Equal(60, Shift.MinutesInShift(9 * 60, 60, 8 * 60, 16 * 60));
        Assert.Equal(30, Shift.MinutesInShift(15 * 60 + 30, 60, 8 * 60, 16 * 60));
        Assert.Equal(0, Shift.MinutesInShift(20 * 60, 60, 8 * 60, 16 * 60));
    }
}
