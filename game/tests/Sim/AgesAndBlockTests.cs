using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;
using SimLayout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// test/ages-and-block.test.ts. The "live tick" case checks live-tick.ts, the web build's
/// worker-to-window message, which the Godot build replaces with <see cref="SimThread"/> snapshots;
/// it is not ported.
/// </summary>
public class AgesAndBlockTests
{
    static List<string> OpenAt(double day, double minute) =>
        Workplaces.WORK_SITES.Where((site) => BlockLife.ShopOpen(site.Id, day, minute)).Select((site) => site.Id).ToList();

    static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);

    [Fact]
    public void StartsTheLaneAsAdultsAndNamesAStageFromAge()
    {
        var world = Worlds.CreateWorld(1);
        Assert.Equal(29, Aging.YearsOf(P(world, "mira")));
        Assert.Equal(31, Aging.YearsOf(P(world, "jonah")));
        Assert.Equal(44, Aging.YearsOf(P(world, "adele")));
        Assert.Equal(27, Aging.YearsOf(P(world, "ren")));
        Assert.All(world.Agents, (agent) => Assert.Equal("adult", agent.LifeStage));
        Assert.Equal("child", Aging.LifeStageOf(17.9));
        Assert.Equal("adult", Aging.LifeStageOf(18));
        Assert.Equal("adult", Aging.LifeStageOf(64.9));
        Assert.Equal("elder", Aging.LifeStageOf(65));
        Assert.Equal(Aging.DEFAULT_YEARS_PER_DAY, world.AgeYearsPerDay);
    }

    [Fact]
    public void AgesWithTheClockAndAHigherSpeedOrPaceAgesFurther()
    {
        var slow = Worlds.CreateWorld(1);
        var fast = Worlds.CreateWorld(1);
        slow.AgeYearsPerDay = 1;
        fast.AgeYearsPerDay = 4;
        var before = Aging.YearsOf(slow.Agents[0]);
        Aging.AgePeople(slow, 1440);
        Aging.AgePeople(fast, 1440);
        Assert.Equal(1, Aging.YearsOf(slow.Agents[0]) - before, 2);
        Assert.Equal(4, Aging.YearsOf(fast.Agents[0]) - before, 2);

        var calm = Worlds.CreateWorld(1);
        var rush = Worlds.CreateWorld(1);
        calm.AgeYearsPerDay = 365;
        rush.AgeYearsPerDay = 365;
        rush.Clock.TimeScale = 6;
        var calmBefore = Aging.YearsOf(calm.Agents[0]);
        var rushBefore = Aging.YearsOf(rush.Agents[0]);
        SimLoop.Simulate(calm, 1);
        SimLoop.Simulate(rush, 1);
        Assert.True(Aging.YearsOf(rush.Agents[0]) - rushBefore > (Aging.YearsOf(calm.Agents[0]) - calmBefore) * 3);
    }

    [Fact]
    public void CanHoldAgeWhileTheDayStillMoves()
    {
        var world = Worlds.CreateWorld(1);
        var mira = P(world, "mira");
        // A life spreads whole starting ages over the year once, so birthdays do not all fall together.
        Life.Ensure(world);
        var age = Aging.YearsOf(mira);
        var minute = world.Clock.Minute;
        Aging.SetAgeSpeed(world, 0);
        SimLoop.Simulate(world, 2);
        Assert.True(world.Clock.Minute > minute);
        Assert.Equal(age, Aging.YearsOf(mira));
        Aging.SetAgeSpeed(world, -5);
        Assert.Equal(Aging.DEFAULT_YEARS_PER_DAY, world.AgeYearsPerDay);
        Aging.SetAgeSpeed(world, double.NaN);
        Assert.Equal(Aging.DEFAULT_YEARS_PER_DAY, world.AgeYearsPerDay);
    }

    [Fact]
    public void FollowsABirthdayIntoTheNextStageWithoutMovingThePerson()
    {
        var world = Worlds.CreateWorld(1);
        var mira = P(world, "mira");
        var (x, z) = (mira.X, mira.Z);
        mira.AgeYears = 17.5;
        mira.LifeStage = "child";
        world.AgeYearsPerDay = 365;
        SimLoop.Simulate(world, 2);
        Assert.Equal("adult", mira.LifeStage);
        Assert.True(Aging.YearsOf(mira) > 18);
        Assert.Contains(mira.Memory, (item) => item.Text == "Mira is an adult now");
        Assert.Equal(x, mira.X);
        Assert.Equal(z, mira.Z);

        mira.AgeYears = 64.2;
        mira.LifeStage = "adult";
        Aging.AgePeople(world, 1440);
        Assert.Equal("elder", mira.LifeStage);
        Assert.Contains(mira.Memory, (item) => item.Text == "Mira is an elder now");
        Assert.Equal(x, mira.X);
        Assert.Equal(z, mira.Z);
    }

    [Fact]
    public void KeepsAgeStageAndTheBlockRecordInASaveAndFillsThemForAnOlderOne()
    {
        var world = Worlds.CreateWorld(4);
        world.AgeYearsPerDay = 2;
        var mira = P(world, "mira");
        mira.AgeYears = 12;
        mira.LifeStage = "child";
        world.Clock.Minute = 3 * 60;
        BlockLife.DriftNeighborhood(world, 12 * 60);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        var again = P(loaded, "mira");
        Assert.Equal(2, loaded.AgeYearsPerDay);
        Assert.Equal(12, again.AgeYears);
        Assert.Equal("child", again.LifeStage);
        Assert.Equal(world.Neighborhood.Bustle, loaded.Neighborhood.Bustle, 2);
        Assert.Equal(world.Neighborhood.Drift, loaded.Neighborhood.Drift);

        var envelope = JsonNode.Parse(SaveFormat.SaveWorld(world))!;
        var raw = envelope["world"]!.AsObject();
        raw.Remove("ageYearsPerDay");
        raw.Remove("neighborhood");
        foreach (var agent in raw["agents"]!.AsArray())
        {
            agent!.AsObject().Remove("ageYears");
            agent.AsObject().Remove("lifeStage");
        }
        var older = SaveFormat.LoadWorld(envelope.ToJsonString());
        Assert.Equal(Aging.DEFAULT_YEARS_PER_DAY, older.AgeYearsPerDay);
        Assert.Equal(29, P(older, "mira").AgeYears);
        Assert.All(older.Agents, (agent) => Assert.Equal("adult", agent.LifeStage));
        Assert.Equal(new[] { "adele", "hugo", "jonah", "maren", "mira", "nia", "ren", "soren", "tess" }, older.Neighborhood.ResidentIds);
    }

    [Fact]
    public void ReadsABusyMorningAThinnerSaturdayAndAShutNight()
    {
        var world = Worlds.CreateWorld(1);
        Assert.Equal(OpenAt(1, 9 * 60 + 24), world.Neighborhood.OpenShopIds);
        Assert.Equal(Workplaces.WORK_SITES.Count, world.Neighborhood.OpenShopIds.Count);
        Assert.Equal("busy", BlockLife.BustleTone(world.Neighborhood.Bustle));
        Assert.Equal("busy block", BlockLife.BlockToneLabel(world.Neighborhood.Bustle));
        Assert.True(OpenAt(6, 10 * 60).Count > 0);
        Assert.True(OpenAt(6, 10 * 60).Count < Workplaces.WORK_SITES.Count);
        Assert.Empty(OpenAt(7, 12 * 60));
        Assert.Empty(OpenAt(1, 3 * 60));
        Assert.True(world.Neighborhood.Bustle >= BlockLife.BUSY_AT);
    }

    [Fact]
    public void DriftsQuieterWhenTheShopsShutAndBusierWhenTheyOpenAgain()
    {
        var world = Worlds.CreateWorld(1);
        var started = world.Neighborhood.Bustle;
        world.Clock.Minute = 3 * 60;
        BlockLife.DriftNeighborhood(world, 60);
        Assert.Empty(world.Neighborhood.OpenShopIds);
        Assert.True(world.Neighborhood.Bustle < started);
        Assert.True(world.Neighborhood.Bustle > BlockLife.QUIET_AT);
        Assert.Equal("busy", BlockLife.BustleTone(world.Neighborhood.Bustle));
        Assert.Empty(world.Neighborhood.Drift);

        BlockLife.DriftNeighborhood(world, 12 * 60);
        Assert.Equal("quiet", BlockLife.BustleTone(world.Neighborhood.Bustle));
        Assert.Contains("The block grew quieter", world.Neighborhood.Drift);

        world.Clock.Day = 2;
        world.Clock.Minute = 10 * 60;
        BlockLife.DriftNeighborhood(world, 12 * 60);
        Assert.Equal("busy", BlockLife.BustleTone(world.Neighborhood.Bustle));
        Assert.Contains("The block grew busier", world.Neighborhood.Drift);
    }

    [Fact]
    public void LetsANewDayNudgeBustleALittleFromWhoIsHomeAndWhichDoorsAreOpen()
    {
        Assert.Equal(0, BlockLife.DayLine(0, 4, 0, 8));
        Assert.Equal(1, BlockLife.DayLine(4, 4, 8, 8), 2);
        Assert.Equal(0.5, BlockLife.DayLine(2, 4, 4, 8), 2);

        var shut = Worlds.CreateWorld(1);
        shut.Clock.Day = 7;
        shut.Clock.Minute = 12 * 60;
        shut.Neighborhood.Bustle = 0.36;
        var ids = shut.Agents.Select((agent) => agent.Id).ToList();
        var spots = shut.Agents.Select((agent) => (agent.Id, agent.X, agent.Z)).ToList();
        var homes = shut.Households.Select((home) => home.HomeChunkId).ToList();
        BlockLife.DriftNeighborhood(shut, 0, true);
        Assert.Empty(shut.Neighborhood.OpenShopIds);
        Assert.True(shut.Agents.Count(Commute.AtHome) < shut.Agents.Count);
        Assert.Equal(0.36 - BlockLife.DAY_SHIFT, shut.Neighborhood.Bustle, 2);
        Assert.Contains("A new day shifted the block", shut.Neighborhood.Drift);
        Assert.Equal(ids, shut.Agents.Select((agent) => agent.Id));
        Assert.Equal(homes, shut.Households.Select((home) => home.HomeChunkId));
        Assert.Equal(spots, shut.Agents.Select((agent) => (agent.Id, agent.X, agent.Z)).ToList());

        var full = Worlds.CreateWorld(1);
        full.Clock.Day = 7;
        full.Clock.Minute = 12 * 60;
        full.Neighborhood.Bustle = 0.36;
        foreach (var agent in full.Agents)
        {
            if (Commute.AtHome(agent)) continue;
            var home = SimLayout.STRUCTURES.FirstOrDefault((item) => item.Id == agent.HomeChunkId);
            if (home == null) continue;
            agent.X = (home.MinX + home.MaxX) / 2;
            agent.Z = (home.MinZ + home.MaxZ) / 2;
        }
        Assert.Equal(full.Agents.Count, full.Agents.Count(Commute.AtHome));
        BlockLife.DriftNeighborhood(full, 0, true);
        Assert.Equal(ids.Count, full.Agents.Count);
        Assert.Equal(0.36 + BlockLife.DAY_SHIFT, full.Neighborhood.Bustle, 2);

        var open = Worlds.CreateWorld(1);
        open.Clock.Minute = 10 * 60;
        open.Neighborhood.Bustle = 0.5;
        BlockLife.DriftNeighborhood(open, 0, true);
        Assert.Equal(Workplaces.WORK_SITES.Count, open.Neighborhood.OpenShopIds.Count);
        Assert.Equal(0.5 + BlockLife.DAY_SHIFT, open.Neighborhood.Bustle, 2);

        var held = Worlds.CreateWorld(1);
        held.Clock.Day = 7;
        held.Clock.Minute = 12 * 60;
        held.Neighborhood.Bustle = 0.36;
        BlockLife.DriftNeighborhood(held, 0);
        Assert.Equal(0.36, held.Neighborhood.Bustle, 2);
        Assert.Empty(held.Neighborhood.Drift);
    }

    [Fact]
    public void NudgesTheBlockWhenTheClockCrossesMidnight()
    {
        var world = Worlds.CreateWorld(1);
        world.Clock.Minute = 1439;
        world.Neighborhood.Bustle = 0.5;
        var ids = world.Agents.Select((agent) => agent.Id).ToList();
        var homes = world.Households.Select((home) => home.HomeChunkId).ToList();
        SimLoop.Simulate(world, 1);
        Assert.Equal(2, world.Clock.Day);
        Assert.Equal(ids, world.Agents.Select((agent) => agent.Id));
        Assert.Equal(homes, world.Households.Select((home) => home.HomeChunkId));
        Assert.True(Math.Abs(world.Neighborhood.Bustle - (0.5 - BlockLife.DAY_SHIFT)) < 0.005);
        Assert.Contains("A new day shifted the block", world.Neighborhood.Drift);
    }

    [Fact]
    public void NotesWhoMovedOntoTheBlockAndWhoLeft()
    {
        var world = Worlds.CreateWorld(1);
        var index = world.Agents.FindIndex((agent) => agent.Id == "ren");
        var gone = world.Agents[index];
        world.Agents.RemoveAt(index);
        BlockLife.DriftNeighborhood(world, 0);
        Assert.Contains("Someone left the block", world.Neighborhood.Drift);
        Assert.DoesNotContain("ren", world.Neighborhood.ResidentIds);
        var (x, z) = (gone.X, gone.Z);

        world.Agents.Add(gone);
        BlockLife.DriftNeighborhood(world, 0);
        Assert.Contains("Someone moved onto the block", world.Neighborhood.Drift);
        Assert.Contains("ren", world.Neighborhood.ResidentIds);
        Assert.Equal(x, gone.X);
        Assert.Equal(z, gone.Z);
    }

    [Fact]
    public void DoesNotTeleportAnyoneWhenAChunkComesBackOnScreen()
    {
        var world = Worlds.CreateWorld(2);
        var mira = world.Agents.First((agent) => agent.Role == "player");
        var adele = P(world, "adele");
        var sofa = world.Objects.First((obj) => obj.Id == "ash-sofa");
        Assert.Equal(adele.Id, sofa.OccupantId);
        Assert.Equal("use", adele.Action?.Type);
        var placed = world.Agents.Select((agent) => (agent.Id, agent.X, agent.Z, agent.Yaw)).ToList();

        mira.X = 110;
        mira.Z = 6;
        Streams.ApplyStream(world, 8, 2);
        Assert.DoesNotContain("ash-house", world.ActiveChunks);
        var offscreen = world.Agents.Select((agent) => (agent.Id, agent.X, agent.Z, agent.Yaw, agent.Action)).ToList();

        world.Clock.Minute = 3 * 60;
        world.AgeYearsPerDay = 12;
        Aging.AgePeople(world, 1440);
        BlockLife.DriftNeighborhood(world, 12 * 60);
        foreach (var agent in world.Agents)
        {
            var spot = offscreen.First((item) => item.Id == agent.Id);
            Assert.Equal(spot.X, agent.X);
            Assert.Equal(spot.Z, agent.Z);
            Assert.Equal(spot.Yaw, agent.Yaw);
            Assert.Same(spot.Action, agent.Action);
        }
        Assert.Equal(adele.Id, sofa.OccupantId);

        var home = placed.First((item) => item.Id == mira.Id);
        mira.X = home.X;
        mira.Z = home.Z;
        Streams.ApplyStream(world, 8, 2);
        Assert.Contains("ash-house", world.ActiveChunks);
        foreach (var agent in world.Agents)
        {
            if (agent.Id == mira.Id) continue;
            var spot = placed.First((item) => item.Id == agent.Id);
            Assert.Equal(spot.X, agent.X);
            Assert.Equal(spot.Z, agent.Z);
            Assert.Equal(spot.Yaw, agent.Yaw);
        }
        Assert.Equal("use", adele.Action?.Type);
        Assert.Equal("ash-sofa", adele.Action?.ObjectId);
        Assert.Equal(adele.Id, sofa.OccupantId);
    }
}
