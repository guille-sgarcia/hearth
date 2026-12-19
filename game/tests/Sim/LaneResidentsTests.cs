using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Cedar, Willow, Moss and Orchard each have a resident, and they and Nia take the open ferry, orchard,
/// kiln, clinic and reading-room shifts through the ordinary commute. Adele still reads at the Ash bookcase
/// (ShopStudyTests).
/// </summary>
public class LaneResidentsTests
{
    static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);

    static readonly Dictionary<string, string> POSTS = new()
    {
        ["nia"] = "ferry",
        ["soren"] = "orchard-rows",
        ["maren"] = "kiln-market",
        ["tess"] = "clinic",
        ["hugo"] = "reading-room",
    };

    [Fact]
    public void GivesEachHouseThatStoodEmptyOneResidentWhoOwnsIt()
    {
        var world = Worlds.CreateWorld(7);
        string Members(string id) => string.Join(",", world.Households.First((home) => home.Id == id).MemberIds);
        Assert.Equal("soren", Members("cedar"));
        Assert.Equal("maren", Members("willow"));
        Assert.Equal("tess", Members("moss"));
        Assert.Equal("hugo", Members("orchard"));
        foreach (var id in new[] { "cedar", "willow", "moss", "orchard" })
        {
            var home = world.Households.First((item) => item.Id == id);
            Assert.Equal("own", home.Tenure);
            var resident = P(world, home.MemberIds[0]);
            Assert.Equal(home.HomeChunkId, resident.HomeChunkId);
            Assert.Equal(home.HomeChunkId, Layout.ChunkContaining(resident.X, resident.Z)?.Id);
            Assert.Equal("adult", resident.LifeStage);
            var purse = world.Economy.Households.First((item) => item.Id == id);
            Assert.Equal(resident.Money, purse.Marks);
            Assert.Contains(world.Economy.Leases, (lease) => lease.OccupantHouseholdId == id && lease.WeeklyRentMarks == 0);
        }
        Assert.Equal(new[] { 36.0, 41, 33, 52 }, new[] { "soren", "maren", "tess", "hugo" }.Select((id) => P(world, id).AgeYears));
    }

    [Fact]
    public void EmploysNiaAndTheNewResidentsAtTheOpenWorkplaces()
    {
        var world = Worlds.CreateWorld(7);
        foreach (var (id, workplace) in POSTS)
        {
            var job = Commute.LaneJob(world, P(world, id));
            Assert.NotNull(job);
            Assert.Equal(workplace, job!.Site.Id);
            Assert.Equal(workplace, Jobs.JobFor(id)?.WorkplaceId);
        }
        // Every workplace on the lane now has someone whose job it is; Jonah keeps the Ellison stall besides the bakery (LaneShop).
        Assert.Equal(Workplaces.WORK_SITES.Select((site) => site.Id).Where((id) => id != "ellison-stall").OrderBy((id) => id, StringComparer.Ordinal),
            LaneJobs.LANE_JOBS.Select((job) => job.WorkplaceId).OrderBy((id) => id, StringComparer.Ordinal));
    }

    [Fact]
    public void SendsThemToTheirShiftsOnTheirOwnAndPaysTheirHouseholds()
    {
        var world = Worlds.CreateWorld(7);
        var before = POSTS.Keys.ToDictionary((id) => id, (id) => P(world, id).Money);
        while (world.Clock.Minute < 11 * 60 + 30) SimLoop.Simulate(world, 10);
        foreach (var (id, workplace) in POSTS)
        {
            var person = P(world, id);
            Assert.Equal("shift", person.Action?.Type);
            Assert.Equal(workplace, person.Action?.WorkplaceId);
            Assert.Equal(workplace, Workplaces.InsideWorkplace(person.X, person.Z)?.Id);
        }
        while (world.Clock.Minute < 15 * 60) SimLoop.Simulate(world, 10);
        foreach (var id in POSTS.Keys) Assert.True(P(world, id).Money > before[id], $"{id} was not paid");
        Assert.Contains(world.Economy.Ledger.OfType<WageEntry>(), (entry) => entry.CharacterId == "tess");
    }

    [Fact]
    public void LetsAHungryResidentEatLunchOnShiftButNotThePlayer()
    {
        var world = Worlds.CreateWorld(7);
        while (world.Clock.Minute < 11 * 60 + 30) SimLoop.Simulate(world, 10);
        var tess = P(world, "tess");
        Assert.Equal("shift", tess.Action?.Type);
        tess.Needs.Hunger = Shift.LUNCH_BELOW - 1;
        SimLoop.Simulate(world, 1);
        Assert.True(tess.Needs.Hunger > Shift.LUNCH_BELOW + 30);
        Assert.Equal("shift", tess.Action?.Type);
        Assert.Contains(tess.Memory, (memory) => memory.Text == "Ate lunch on the shift at the Lane clinic");

        var fed = new Agent { Needs = new NeedValues { Hunger = 40 } };
        Assert.False(Shift.TakeLunch(fed));
        Assert.Equal(40, fed.Needs.Hunger);
    }

    [Fact]
    public void LetsANightStreetOfNineResidentsGoQuiet()
    {
        Assert.Equal("quiet", BlockLife.BustleTone(BlockLife.StreetPull(9, 0, 10)));
        Assert.Equal("busy", BlockLife.BustleTone(BlockLife.StreetPull(9, 10, 10)));
        Assert.True(BlockLife.StreetPull(9, 0, 10) > BlockLife.StreetPull(5, 0, 10));
    }
}
