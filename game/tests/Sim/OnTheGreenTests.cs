using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>What a happening puts on the Green is solid, its stalls, beds, hampers, fire and lantern posts: people stand round them and walk round them.</summary>
[Collection("Walk field")]
public class OnTheGreenTests : IDisposable
{
    public OnTheGreenTests() => BuildLife.ResetPublished();

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static double Now(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    static void Step(World world)
    {
        world.Clock.TimeScale = Time.PACE_SCALE[2];
        SimLoop.Simulate(world, 0.5);
    }

    /// <summary>A lane on the morning of the first happening of this kind, a while before it opens.</summary>
    static (World World, TownEvent Item) Before(string kind, int seed)
    {
        var world = Worlds.CreateLane(seed);
        var season = Seasons.SeasonDaysOf(world);
        var day = Enumerable.Range(1, 60).First((d) => Happenings.PublicFor(d, season).Any((item) => item.Kind == kind));
        world.Clock.Day = day;
        world.Clock.Minute = Happenings.PublicFor(day, season).First((item) => item.Kind == kind).Start - 60;
        Step(world);
        return (world, world.Town!.Events.First((item) => item.Kind == kind && item.Day == day));
    }

    static double Nearest(TownEvent item, Agent agent) => OnTheGreen.For(item).Min((stall) => OnTheGreen.Distance(stall, agent.X, agent.Z));

    [Theory]
    [InlineData("market", 1)]
    [InlineData("market", 5)]
    [InlineData("market", 11)]
    [InlineData("market", 23)]
    [InlineData("cider", 1)]
    [InlineData("cider", 5)]
    [InlineData("cider", 11)]
    [InlineData("cider", 23)]
    [InlineData("planting", 1)]
    [InlineData("planting", 11)]
    [InlineData("planting", 23)]
    [InlineData("picnic", 1)]
    [InlineData("picnic", 11)]
    [InlineData("picnic", 23)]
    [InlineData("bonfire", 1)]
    [InlineData("bonfire", 11)]
    [InlineData("bonfire", 23)]
    [InlineData("lanterns", 1)]
    [InlineData("lanterns", 11)]
    [InlineData("lanterns", 23)]
    public void NobodyIsEverInAStall(string kind, int seed)
    {
        var (world, item) = Before(kind, seed);
        while (item.State == "planned") Step(world);
        Step(world);
        Assert.Equal(OnTheGreen.For(item), Occupy.WalkField().Standing);
        while (item.State == "on")
        {
            foreach (var agent in world.Agents.Where((agent) => (agent.Story ?? 0) == 0))
                Assert.True(Nearest(item, agent) > 0.2, $"{agent.Name} is {Nearest(item, agent):0.00} m from a stall at {Time.FormatClock(world.Clock.Minute)}, {agent.Channels?.Posture?.Type}");
            foreach (var guest in Happenings.There(world, item))
                Assert.True(Nearest(item, guest) > 0.29, $"{guest.Name} stands {Nearest(item, guest):0.00} m from a stall");
            Step(world);
        }
        // (A fire draws a handful on a fine evening.)
        Assert.True(item.Came.Count > (kind == "bonfire" ? 0 : 2), $"only {item.Came.Count} came");
        Step(world);
        Assert.Empty(Occupy.WalkField().Standing);
        Assert.Equal(0, Stranded.Recoveries(world));
    }

    [Theory]
    [InlineData("market", false)]
    [InlineData("market", true)]
    [InlineData("cider", false)]
    [InlineData("cider", true)]
    [InlineData("planting", false)]
    [InlineData("planting", true)]
    [InlineData("picnic", false)]
    [InlineData("picnic", true)]
    [InlineData("bonfire", false)]
    [InlineData("bonfire", true)]
    [InlineData("lanterns", false)]
    [InlineData("lanterns", true)]
    public void StallsStandOnOpenGroundAndEveryRouteGoesRoundThem(string kind, bool covered)
    {
        var world = Worlds.CreateLane(3);
        BuildLife.PublishHousehold(world);
        var at = covered ? Happenings.PAVILION : kind switch { "planting" or "picnic" => Happenings.PICNIC, "bonfire" or "lanterns" => Happenings.BONFIRE, _ => Happenings.MARKET };
        var item = new TownEvent { Id = "test", Kind = kind, Venue = "cinder-green", X = at.X, Z = at.Z, Radius = covered ? 3.6 : kind switch { "bonfire" => 3.2, "lanterns" => 3.4, _ => 4.2 }, Covered = covered, State = "on", Day = world.Clock.Day, Start = 0, End = 1439 };
        var stalls = OnTheGreen.For(item);
        foreach (var stall in stalls)
            for (var x = stall.X - 1.2; x < stall.X + 1.2; x += 0.1)
                for (var z = stall.Z - 1.2; z < stall.Z + 1.2; z += 0.1)
                    if (OnTheGreen.Distance(stall, x, z) <= 0) Assert.False(Grid.BodyBlocked(x, z, 0.02), $"a stall stands in something at {x:0.0},{z:0.0}");
        var counter = Hearth.Core.Sim.Layout.PROP_TEMPLATES.First((prop) => prop.Id == "green-counter");
        world.Town!.Events.Add(item);
        BuildLife.PublishHousehold(world);
        Assert.False(Grid.BodyBlocked(counter.UseX, counter.UseZ), "a stall is in the way of the cafe counter");
        foreach (var stall in stalls)
        {
            Assert.True(Grid.BodyBlocked(stall.X, stall.Z, 0.02));
            // Its corners too, not a round thing in the middle.
            foreach (var x in new[] { 0.1 - stall.HalfWidth, stall.HalfWidth - 0.1 })
                foreach (var z in new[] { stall.Back + 0.1, stall.Front - 0.1 })
                    Assert.True(stall.At(x, z) is var corner && Grid.BodyBlocked(corner.X, corner.Z, 0.02));
        }
        var walked = 0;
        var round = Enumerable.Range(0, 16).Select((i) => new Spot(at.X + 4.4 * Math.Cos(i * Math.PI / 8), at.Z + 4.4 * Math.Sin(i * Math.PI / 8))).Where((spot) => !Grid.BodyBlocked(spot.X, spot.Z)).ToList();
        foreach (var from in round)
            foreach (var to in round)
            {
                if (from == to) continue;
                var path = Grid.FindPath(from.X, from.Z, to.X, to.Z, 0, null, lived: true);
                Assert.NotNull(path);
                walked++;
                var (x, z) = (from.X, from.Z);
                foreach (var point in path!)
                {
                    for (var t = 0.0; t <= 1; t += 0.05)
                        Assert.All(stalls, (stall) => Assert.True(OnTheGreen.Distance(stall, x + (point.X - x) * t, z + (point.Z - z) * t) > 0));
                    (x, z) = (point.X, point.Z);
                }
            }
        Assert.True(walked > 100, $"only {walked} routes");
    }

    /// <summary>Whoever plants stands at a bed, turned to it, and can get there from outside.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryBedCanBeReached(bool covered)
    {
        var world = Worlds.CreateLane(3);
        var at = covered ? Happenings.PAVILION : Happenings.PICNIC;
        var item = new TownEvent { Id = "test", Kind = "planting", Venue = "cinder-green", X = at.X, Z = at.Z, Radius = covered ? 3.6 : 4, Covered = covered, State = "on", Day = world.Clock.Day, Start = 0, End = 1439 };
        world.Town!.Events.Add(item);
        BuildLife.PublishHousehold(world);
        var gate = Happenings.MARKET;
        foreach (var bed in OnTheGreen.For(item))
        {
            var near = OnTheGreen.Places(item).Where((place) => OnTheGreen.Distance(bed, place.X, place.Z) < 0.5 && !Grid.BodyBlocked(place.X, place.Z)).ToList();
            Assert.True(near.Count >= 3, $"{near.Count} places at the bed at {bed.X:0.0},{bed.Z:0.0}");
            foreach (var place in near)
            {
                Assert.NotNull(Grid.FindPath(gate.X, gate.Z, place.X, place.Z, 0, null, lived: true));
                var faced = OnTheGreen.Faces(item, place.X, place.Z);
                Assert.Equal(0, OnTheGreen.Distance(bed, faced.X, faced.Z));
            }
        }
        var spot = Happenings.SpotFor(world, item, world.Agents[0]);
        Assert.Contains(spot, OnTheGreen.Places(item));
    }

    /// <summary>Somebody is on the way to the very point where a stall goes up: they end up beside it, without pressing against it first.</summary>
    [Theory]
    [InlineData("cider")]
    [InlineData("market")]
    [InlineData("bonfire")]
    public void AWalkThatEndsWhereAStallGoesUpEndsBesideIt(string kind)
    {
        var (world, item) = Before(kind, 11);
        while (Now(world) < item.StartsAt - 2) Step(world);
        Assert.Equal("planned", item.State);
        var stall = OnTheGreen.For(item)[0];
        var walker = world.Agents.First((agent) => agent.Role == "player"); // (Nobody else keeps to a walk: they think again on the way.)
        Actions.StopAction(world, walker);
        (walker.X, walker.Z, walker.Story) = (item.X + 5, item.Z - 1, 0);
        Assert.Null(Actions.QueueWalk(world, walker, stall.X, stall.Z).Reason);
        Hearth.Core.Sim.Action Doing() => Channels.EnsureChannels(walker).Posture!;
        var walk = Doing();
        Assert.True(OnTheGreen.Distance(stall, walk.Waypoints![^1].X, walk.Waypoints[^1].Z) <= 0, "the walk has to end in the stall for this test");
        // (Put it up at once, while they are under way.)
        item.State = "on";
        OnTheGreen.Publish(world);
        var goal = walk.Waypoints![^1];
        Assert.InRange(OnTheGreen.Distance(stall, goal.X, goal.Z), 0.29, 1.5);
        for (var i = 0; i < 400 && Doing() == walk; i++)
        {
            Assert.True((walk.Stuck ?? 0) < 30, $"{walker.Name} presses against the stall");
            SimLoop.Simulate(world, 0.1);
        }
        Assert.NotSame(walk, Doing());
        Assert.True(JsMath.Hypot(walker.X - goal.X, walker.Z - goal.Z) < 0.5, $"{walker.Name} stopped {JsMath.Hypot(walker.X - goal.X, walker.Z - goal.Z):0.00} m short");
    }

    /// <summary>A save from before stalls were solid, with people standing and walking right through them.</summary>
    [Theory]
    [InlineData("market")]
    [InlineData("cider")]
    [InlineData("planting")]
    [InlineData("picnic")]
    [InlineData("bonfire")]
    [InlineData("lanterns")]
    public void AnOldSaveMadeAmongTheStallsLeavesNobodyStuck(string kind)
    {
        var (world, item) = Before(kind, 11);
        while (item.State == "planned" || Now(world) < item.StartsAt + 90) Step(world);
        var stalls = OnTheGreen.For(item);
        var caught = world.Agents.Where((agent) => (agent.Story ?? 0) == 0 && agent.Channels?.Posture?.Type is null or "linger" or "go").Take(4).ToList();
        Assert.Equal(4, caught.Count);
        for (var i = 0; i < caught.Count; i++)
        {
            var stall = stalls[i % stalls.Count];
            (caught[i].X, caught[i].Z) = (stall.X + (i < stalls.Count ? 0 : 0.5), stall.Z + (i < stalls.Count ? 0.1 : -0.1));
        }
        var ids = caught.Select((agent) => agent.Id).ToList();
        var text = SaveFormat.SaveWorld(world, "x");

        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
        var loaded = SaveFormat.LoadWorld(text);
        BuildLife.PublishHousehold(loaded);
        var again = loaded.Town!.Events.First((other) => other.Id == item.Id);
        var people = ids.Select((id) => loaded.Agents.First((agent) => agent.Id == id)).ToList();
        foreach (var agent in people) Assert.True(Nearest(again, agent) > 0.29, $"{agent.Name} is still in a stall");
        var first = people.ToDictionary((agent) => agent.Id, (agent) => (agent.X, agent.Z));
        var moved = new HashSet<string>();
        while (Now(loaded) < again.EndsAt + 120)
        {
            Step(loaded);
            foreach (var agent in people)
            {
                if (JsMath.Hypot(agent.X - first[agent.Id].X, agent.Z - first[agent.Id].Z) > 2) moved.Add(agent.Id);
                if (again.State == "on" && (agent.Story ?? 0) == 0) Assert.True(Nearest(again, agent) > 0.2, $"{agent.Name} went back into a stall");
            }
        }
        // (The played person waits for their player.)
        Assert.All(people.Where((agent) => agent.Role != "player"), (agent) => Assert.Contains(agent.Id, moved));
        Assert.Equal(0, Stranded.Recoveries(loaded));
    }

    [Theory]
    [InlineData("market")]
    [InlineData("cider")]
    [InlineData("planting")]
    [InlineData("picnic")]
    [InlineData("bonfire")]
    [InlineData("lanterns")]
    public void AMarketSavedHalfwayGoesOnTheSame(string kind)
    {
        var (world, item) = Before(kind, 11);
        while (item.State == "planned" || Now(world) < item.StartsAt + 60) Step(world);
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        for (var i = 0; i < 300; i++)
        {
            Step(world);
            Step(copy);
            if (i % 10 == 9 && Soak.Difference(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(copy, "x")) is { } parted) Assert.Fail($"{i + 1} steps on, at {Time.FormatClock(world.Clock.Minute)}: {parted}");
        }
    }
}
