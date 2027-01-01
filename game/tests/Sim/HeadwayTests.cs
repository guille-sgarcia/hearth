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

    /// <summary>Nia, between Hugo (who stood and talked) and the tree by Ash House: the way found round him was pulled straight
    /// through him again, every time she looked for one, until the net let her errand go after a quarter of an hour.</summary>
    [Fact]
    public void TheWayRoundSomebodyIsNotPulledStraightThroughThem()
    {
        var (world, _, _) = Lane();
        var (nia, hugo) = (world.Agents.Single(a => a.Id == "nia"), world.Agents.Single(a => a.Id == "hugo"));
        foreach (var other in world.Agents.Where(a => a != nia && a != hugo)) (other.X, other.Z, other.Story) = (60, 0, 0);
        (hugo.X, hugo.Z, hugo.Story, nia.X, nia.Z, nia.Story) = (7.91, .64, 0, 8.09, .20, 0);
        // (At work, so he does not step aside.)
        Channels.Place(Channels.EnsureChannels(hugo), new Hearth.Core.Sim.Action { Type = "shift", WorkplaceId = "ferry" });
        Channels.Mirror(hugo);
        Channels.Place(Channels.EnsureChannels(nia), new Hearth.Core.Sim.Action
            { Type = "go", Waypoints = new() { new(10.08, 1.19), new(18.13, .79) }, Next = new() { Type = "idle" } });
        Channels.Mirror(nia);
        var steps = new List<string>();
        for (var i = 0; i < 40 && nia.X < 10; i++)
        {
            Actions.ProgressAction(world, nia, .3, .45);
            steps.Add($"{nia.X:0.00}, {nia.Z:0.00}");
        }
        Assert.Equal((7.91, .64), (hugo.X, hugo.Z));
        Assert.True(nia.X >= 10, "she went " + string.Join("; ", steps));
    }

    /// <summary>Somebody joined Hugo and Maren while they hugged. Both were sent to their place in the ring with every step meanwhile, and
    /// afterwards went there and back for a quarter of an hour, one walk after another.</summary>
    [Fact]
    public void WhoeverIsHuggedPilesUpNoWalks()
    {
        var (world, _, _) = Lane();
        foreach (var a in world.Agents) (a.X, a.Z, a.Story) = (60, 0, 0);
        world.Society.Groups.Clear();
        var (adele, hugo, maren) = (world.Agents.Single(a => a.Id == "adele"), world.Agents.Single(a => a.Id == "hugo"), world.Agents.Single(a => a.Id == "maren"));
        (hugo.X, hugo.Z, maren.X, maren.Z, adele.X, adele.Z) = (30, -1.75, 31, -1.75, 34, -1.75);
        foreach (var (who, with) in new[] { (hugo, maren), (maren, hugo) })
        {
            Channels.Place(Channels.EnsureChannels(who), new Hearth.Core.Sim.Action { Type = "talk", Stage = "touch", PartnerId = with.Id, Remaining = 20 });
            Channels.Mirror(who);
        }
        SocialModel.FormGroup(world, new List<string> { "adele", "hugo", "maren" }, "stand", "chat", "hugo", "maren", 20);
        for (var i = 0; i < 20; i++) Actions.ApplyGroupShift(world);
        Assert.Empty(hugo.Channels!.Paused);
        Assert.Empty(maren.Channels!.Paused);
        // Once it is over they do go to their place, by one walk.
        hugo.Channels.Attention!.Stage = null;
        for (var i = 0; i < 20; i++) Actions.ApplyGroupShift(world);
        Assert.Equal("go", hugo.Action?.Type);
        Assert.Empty(hugo.Channels!.Paused);
    }

    /// <summary>Nobody on an ordinary day needs it, however far they walk.</summary>
    [Fact]
    public void AnOrdinaryWeekDoesNotUseTheNet()
    {
        var world = Worlds.CreateLane(5);
        BuildLife.PublishHousehold(world);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        // The last steps of whoever does not get on, to say how it came to that.
        var steps = new Dictionary<string, Queue<string>>();
        for (var i = 0; i < 5 * 1440 / 0.45 && Headway.UsesOf(world).Count == 0; i++)
        {
            SimLoop.Simulate(world, 0.05);
            foreach (var a in world.Agents)
            {
                if ((a.Channels?.Posture ?? a.Action) is not { Type: "go", Waypoints.Count: > 0 } walk) continue;
                if (!steps.TryGetValue(a.Id, out var last)) steps[a.Id] = last = new();
                last.Enqueue($"{Time.FormatClock(world.Clock.Minute)} {a.X:0.00}, {a.Z:0.00} to {string.Join(" ", walk.Waypoints!.Take(3).Select(p => $"({p.X:0.00}, {p.Z:0.00})"))} of {walk.Waypoints!.Count}, {walk.Next?.Type} {walk.Next?.ObjectId}, stuck {walk.Stuck:0}, idle {walk.Idle:0.0}, replans {walk.Replans:0}; by " +
                    string.Join(", ", world.Agents.Where(o => o != a && Math.Abs(o.X - a.X) + Math.Abs(o.Z - a.Z) < 2).Select(o => $"{o.Id} {o.X:0.00}, {o.Z:0.00} {o.Action?.Type}")));
                if (last.Count > 60) last.Dequeue();
            }
        }
        var uses = string.Join("\n", Headway.UsesOf(world));
        Assert.True(uses == "", uses + "\n" + string.Join("\n", steps.Where(s => uses.Contains($" {s.Key} ")).SelectMany(s => s.Value)));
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
