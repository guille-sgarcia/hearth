using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Whoever walks and gets nowhere lets the errand go, does not choose it again for a while, and is never moved.</summary>
[Collection("Walk field")]
public class HeadwayTests : IDisposable
{
    public HeadwayTests() => BuildLife.ResetPublished();

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static (World World, Agent Who, SimObject Sink) Lane()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var who = world.Agents.First((a) => a.Role == "resident" && LifeStages.StageOf(a) != "child");
        foreach (var other in world.Agents.Where((a) => a != who))
        {
            Actions.CancelAction(world, other);
            (other.X, other.Z) = (60, 0);
            if (other.Role != "player") other.Life!.Autonomy = "off";
        }
        Actions.CancelAction(world, who);
        var home = Hearth.Core.Sim.Layout.STRUCTURES.First((s) => world.Objects.Any((o) => o.ChunkId == who.HomeChunkId) && s.Id == who.HomeChunkId);
        (who.X, who.Z, who.Story) = (home.DoorX!.Value, 0.5, 0);
        return (world, who, world.Objects.First((o) => o.ChunkId == who.HomeChunkId && ObjectActions.FixtureOf(o) == "sink"));
    }

    [Fact]
    public void LastStepCanTurnAroundTheGrill()
    {
        var (world, who, _) = Lane();
        (who.X, who.Z) = (13.950, 2.481);
        var grill = world.Objects.Single(o => o.Id == "ash-grill");
        grill.OccupantId = who.Id;
        Channels.Place(Channels.EnsureChannels(who), new Hearth.Core.Sim.Action
        {
            Type = "go", Waypoints = new() { new(grill.UseX, grill.UseZ) },
            Next = new() { Type = "use", ObjectId = grill.Id, Verb = "work", Clip = "cook", Hold = 8 }
        });
        Channels.Mirror(who);
        // The direct gap between grill and hedge is too narrow. Walk
        // around the far end of the hedge before using the grill.
        var passed = false;
        for (int i = 0; i < 30 && who.Action?.Type == "go"; i++)
        {
            Actions.ProgressAction(world, who, .3, .45);
            passed |= who.X > 15.5;
        }
        Assert.True(passed);
        Assert.Equal("cook", who.Action?.Clip);
    }

    [Fact]
    public void ABlockedDeskIsReleasedWithoutMovingTheSleeper()
    {
        var (world, who, _) = Lane();
        (who.X, who.Z) = (13.963, 6.6);
        var other = world.Agents.Single(a => a.Role == "player");
        (other.X, other.Z) = (13.55, 6.35);
        Channels.Place(Channels.EnsureChannels(other), new Hearth.Core.Sim.Action
            { Type = "use", ObjectId = "ash-bed", Verb = "sleep", Clip = "sleep", Remaining = 120 });
        Channels.Mirror(other);
        var desk = world.Objects.Single(o => o.Id == "ash-desk");
        desk.OccupantId = who.Id;
        Channels.Place(Channels.EnsureChannels(who), new Hearth.Core.Sim.Action
        {
            Type = "go", Waypoints = new() { new(13.827, 5.935), new(desk.UseX, desk.UseZ) },
            Next = new() { Type = "use", ObjectId = desk.Id, Verb = "work", Clip = "work" }
        });
        Channels.Mirror(who);
        for (int i = 0; i < 7 && who.Action?.Type == "go"; i++) Actions.ProgressAction(world, who, .3, .45);
        Assert.Null(desk.OccupantId);
        Assert.True(Headway.Avoids(world, who, desk.Id));
        Assert.Equal((13.55, 6.35), (other.X, other.Z));
        Assert.Equal("sleep", other.Action?.Verb);
    }

    static Intent To(SimObject obj) => Intent.Use("wash", obj.Id);

    [Fact]
    public void AnObstructionAwayFromHomeDoesNotCostTheSleeperTheirBed()
    {
        var (world, who, _) = Lane();
        var bed = world.Objects.First(o => o.ChunkId == who.HomeChunkId && o.Kind == "bed");
        var sleep = new Followup { Type = "use", Verb = "sleep", Clip = "sleep", ObjectId = bed.Id };
        Assert.False(Commute.AtHome(who));
        Headway.NoRoute(world, who, sleep);
        Assert.True(Headway.Avoids(world, who, bed.Id));
        (who.X, who.Z) = (bed.UseX, bed.UseZ);
        world.Clock.Minute += Headway.AVOID_SHORT;
        Assert.True(Commute.AtHome(who));
        Assert.False(Headway.Avoids(world, who, bed.Id));
        Assert.False(Makeshift.NoBed(world, who));

        // A failed approach at the bed itself still has the full backoff.
        Headway.NoRoute(world, who, sleep);
        world.Clock.Minute += Headway.AVOID_SHORT;
        Assert.True(Headway.Avoids(world, who, bed.Id));
    }

    /// <summary>One sim minute after another of being sent to the same place, by a new route each time it was given up.</summary>
    static int Send(World world, Agent who, SimObject to, int minutes, Action<int> each)
    {
        for (var i = 0; i < minutes; i++)
        {
            if (Headway.Avoids(world, who, to.Id)) return i;
            if (who.Action == null) Actions.BeginIntent(world, who, To(to));
            each(i);
            world.Clock.Minute += 1;
            Headway.Tick(world);
        }
        return minutes;
    }

    [Fact]
    public void SomeoneHeldOnTheSpotLetsTheErrandGo()
    {
        var (world, who, sink) = Lane();
        var (x, z) = (who.X, who.Z);
        // Every few minutes the walk gives up and is begun again, as it was for hours.
        var took = Send(world, who, sink, 60, (i) => { if (i % 5 == 4) Actions.CancelAction(world, who); });
        Assert.InRange(took, 13, 20);
        Assert.NotEqual(sink.Id, who.Action?.Next?.ObjectId);
        Assert.Equal((x, z), (who.X, who.Z));
        var use = Assert.Single(Headway.UsesOf(world));
        Assert.Equal((who.Id, sink.Id), (use.Who, use.Key));
        // For a while it is not among what they choose from, and a save keeps that; then it is again.
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-01-01T00:00:00.000Z"));
        Assert.True(Headway.Avoids(copy, copy.Agents.First((a) => a.Id == who.Id), To(sink)));
        world.Clock.Minute += Headway.AVOID - 5;
        Assert.True(Headway.Avoids(world, who, To(sink)));
        world.Clock.Minute += 10;
        Assert.False(Headway.Avoids(world, who, To(sink)));
    }

    /// <summary>To and fro in front of the house, always moving and never nearer than the first time.</summary>
    [Fact]
    public void SomeoneGoingToAndFroLetsTheErrandGo()
    {
        var (world, who, sink) = Lane();
        var x = who.X;
        var took = Send(world, who, sink, 90, (i) =>
        {
            Actions.CancelAction(world, who);
            who.X = x + (i % 4) * 1.5;
            Actions.BeginIntent(world, who, To(sink));
        });
        Assert.InRange(took, 13, 40);
        Assert.Single(Headway.UsesOf(world));
    }

    /// <summary>Asked to a party by a household that hardly knows them, they are let in; they were turned away at the door and came back all evening.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverIsAskedToAPartyIsLetIn(bool asked)
    {
        var (world, who, _) = Lane();
        var home = world.Households.First((h) => h.Id != who.HouseholdId && h.MemberIds.Count > 0);
        world.Relationships.RemoveAll((r) => r.A == who.Id || r.B == who.Id);
        Assert.False(Households.Welcome(world, who, home.Id));
        world.Town!.Events.Add(new TownEvent
        {
            Id = "party", Kind = "party", Title = "Party", Place = home.Name, Venue = home.HomeChunkId, HostId = home.MemberIds[0], Radius = 3, Day = world.Clock.Day, Start = 0, End = 1439, State = "on",
            Invited = asked ? new List<string> { who.Id } : new List<string>(),
        });
        Assert.Equal(asked, Households.ArriveGuest(world, who, home.Id));
    }

    /// <summary>What was let go is left out of the choosing: worn clean through, they do not wash at the sink they cannot get to.</summary>
    [Fact]
    public void WhatWasLetGoIsNotChosen()
    {
        var (world, who, sink) = Lane();
        foreach (var other in world.Objects.Where((o) => o != sink && ObjectActions.FixtureOf(o) is "sink" or "shower" or "bath" or "tub").ToList()) other.Unreachable = true;
        sink.Unreachable = false;
        foreach (var need in NeedValues.Ids) who.Needs[need] = 95;
        who.Motives = Needs.StartingMotives(who.Needs);
        (who.Motives.Fun, who.Motives.Hygiene) = (95, 0);
        Assert.Equal(sink.Id, Decisions.ChooseIntent(world, who).ObjectId);
        who.Life!.Avoid = new Dictionary<string, double> { [sink.Id] = world.Clock.Day * 1440 + world.Clock.Minute + 60 };
        for (var i = 0; i < 20; i++) Assert.NotEqual(sink.Id, Decisions.ChooseIntent(world, who).ObjectId);
    }

    /// <summary>Nobody on an ordinary day needs it, however far they walk.</summary>
    [Fact]
    public void AnOrdinaryWeekDoesNotUseTheNet()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        for (var i = 0; i < 5 * 1440 / 0.45; i++)
        {
            SimLoop.Simulate(world, 0.05);
            if (world.Clock.Day == 5 && world.Clock.Minute is > 1241 and < 1260 && i % 4 == 0)
                foreach (var a in world.Agents.Where(a => a.Id is "adele")) System.IO.File.AppendAllText("/tmp/trace.txt", ($"TRACE {world.Clock.Minute:0.0} {a.Id} ({a.X:0.00},{a.Z:0.00}) {a.Action?.Type} {a.Action?.Label ?? a.Action?.Next?.Label} next {a.Action?.Next?.Type} {a.Action?.Next?.PartnerId} ev {a.Action?.EventId} stuck {a.Action?.Stuck} way {string.Join(";", (a.Action?.Waypoints ?? new()).Select(p => $"{p.X:0.0},{p.Z:0.0}"))} grp {SocialModel.GroupOf(world, a.Id)?.Id} h{a.Needs.Hunger:0} appt {SocialStories.Appointment(world, a)?.Kind} near {string.Join(" ", world.Agents.Where(o => o != a && Math.Abs(o.X - a.X) + Math.Abs(o.Z - a.Z) < 2.5).Select(o => $"{o.Id}({o.X:0.00},{o.Z:0.00} {(o.Channels?.Posture ?? o.Action)?.Type} {o.Action?.Label} {Channels.LiveTalk(o)?.PartnerId})"))} things {string.Join(" ", world.Objects.Where(o => Math.Abs(o.X - a.X) + Math.Abs(o.Z - a.Z) < 2.5).Select(o => $"{o.Id}({o.X:0.0},{o.Z:0.0})"))} blocked {Grid.BodyBlocked(a.X, a.Z)} {Grid.BodyBlocked(35.3, 12.3)}") + "\n");
        }
        Assert.True(Headway.UsesOf(world).Count == 0, string.Join("\n", Headway.UsesOf(world)));
    }

    /// <summary>With nobody in at either of two friends' houses, one lonely person walked from the one door to the other all day.</summary>
    [Fact]
    public void SomeoneWhoCalledAtAHouseDoesNotGoStraightBack()
    {
        var (world, who, _) = Lane();
        // (Everybody else is at work, so calling round is the only company there is.)
        foreach (var other in world.Agents.Where((a) => a != who))
        {
            Channels.Place(Channels.EnsureChannels(other), new Hearth.Core.Sim.Action { Type = "shift", WorkplaceId = "ferry" });
            Channels.Mirror(other);
            if (other.HouseholdId != who.HouseholdId) Hearth.Core.Sim.Relationships.ShiftAffinity(world, who.Id, other.Id, 60);
        }
        world.Objects.RemoveAll((o) => o.ChunkId != who.HomeChunkId || o.Kind == "phone" || ObjectActions.FixtureOf(o) == "phone");
        world.Clock.Minute = 10 * 60;
        var seen = new List<string>();
        var called = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            foreach (var need in NeedValues.Ids) who.Needs[need] = 95;
            who.Motives = Needs.StartingMotives(who.Needs);
            (who.Motives.Fun, who.Motives.Hygiene, who.Needs.Social, who.SocialCooldown) = (95, 95, 0, 0);
            var next = Decisions.ChooseIntent(world, who);
            seen.Add($"{next.Type} {next.ObjectId ?? next.PartnerId}");
            if (next.Type != "visit") continue;
            called.Add(next.HostHouseholdId!);
            var door = Households.DoorStep(world.Households.First((h) => h.Id == next.HostHouseholdId).HomeChunkId)!.Value;
            (who.X, who.Z) = (door.X, door.Z);
            Actions.BeginIntent(world, who, next);
            world.Clock.Minute += 5;
        }
        Assert.True(called.Count >= 2, $"called at {string.Join(", ", called)}; {string.Join(", ", seen)}");
        Assert.Equal(called.Distinct(), called);
    }
}
