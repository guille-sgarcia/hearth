using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>The furnished workplaces: nobody is shut in, and whoever works there is at the piece they work at.</summary>
[Collection("Walk field")]
public class WorkplaceRoomTests
{
    public static IEnumerable<object[]> Sites => Workplaces.WORK_SITES.Select(site => new object[] { site.Id });

    static WorkSite Site(string id) => Workplaces.WorkSiteById(id)!;

    [Theory, MemberData(nameof(Sites))]
    public void WhoeverStandsInsideWalksOutToTheLane(string id)
    {
        var site = Site(id);
        var (world, player) = Living();
        var (free, outside) = (0, new List<string>());
        for (var x = site.MinX + .5; x < site.MaxX - .4; x += .4)
            for (var z = site.MinZ + .5; z < site.MaxZ - .4; z += .4)
            {
                if (Grid.BodyBlocked(x, z, Grid.PINCH_RADIUS)) continue;
                free++;
                if (!WalksOut(world, player, site, x, z)) outside.Add($"{x - site.DoorX:0.00},{z - 5.85:0.00}");
            }
        Assert.True(outside.Count == 0, $"{id}: shut in at {string.Join("; ", outside)}");
        Assert.True(free > 30, $"{id}: {free} free spots");
    }

    [Theory]
    [InlineData("bakery")]
    [InlineData("clinic")]
    [InlineData("reading-room")]
    [InlineData("ellison-stall")]
    public void SomebodySavedWhereAPieceNowStandsIsClearOfItAndWalksOut(string id)
    {
        var site = Site(id);
        foreach (var tool in site.Tools)
        {
            var (made, them) = Living();
            (them.X, them.Z) = (tool.X, tool.Z);
            var world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(made));
            var player = world.Agents.First(agent => agent.Id == them.Id);
            Assert.False(Grid.BodyBlocked(player.X, player.Z, Grid.BODY_RADIUS), $"{id}: in {tool}");
            Assert.True(WalksOut(world, player, site, player.X, player.Z), $"{id}: shut in by {tool}");
        }
    }

    static (World, Agent) Living()
    {
        var world = Worlds.CreateLane(11);
        var player = world.Agents.First(agent => agent.Role == "player");
        Autonomy.Set(world, player, "off");
        world.Clock.Minute = 10 * 60;
        // (The others keep off: this is about the furniture.)
        world.Agents.RemoveAll(agent => agent != player && Workplaces.InsideWorkplace(agent.X, agent.Z) != null);
        return (world, player);
    }

    static bool WalksOut(World world, Agent player, WorkSite site, double x, double z)
    {
        Actions.CancelAction(world, player);
        (player.X, player.Z, player.Story, player.Action) = (x, z, 0, null);
        if (!Actions.QueueWalk(world, player, site.DoorX, 1.7, 0).Ok) return false;
        for (var i = 0; i < 60 && player.Z > site.MinZ - .2; i++) SimLoop.Simulate(world, .25);
        return player.Z <= site.MinZ - .2;
    }

    static AgentSnapshot At(double x, double z, string action = "shift", string posture = "shift") =>
        new AgentSnapshot("a", "A", "resident", x, z, 0, 0, action, null, null, null, 1, 1, 1, 1, 1, 1, 1, 0, "content", null, null, new Appearance()) { Posture = posture };

    [Theory]
    [InlineData("bakery")]
    [InlineData("clinic")]
    [InlineData("reading-room")]
    [InlineData("ellison-stall")]
    public void TheyStandOrSitAtTheEdgeOfTheirPiece(string id)
    {
        var site = Site(id);
        var spots = new List<WorkSpots.Spot>();
        foreach (var (x, z) in WorkSpots.Stands(site))
        {
            Assert.False(Grid.BodyBlocked(x, z, Grid.BODY_RADIUS), $"{id}: the floor at {x}, {z}");
            var spot = WorkSpots.Of(At(x, z));
            Assert.NotNull(spot);
            var at = spot!.Value;
            Assert.True(Acts.Has(at.Act), at.Act);
            spots.Add(at);
            // The edge ahead of them: near enough to reach over, and they are not inside it. (The stool is theirs.)
            var pieces = site.Tools.Where(tool => at.Seat == null || tool.Sx > .3).ToList();
            var ahead = pieces.Select(tool => Ahead(tool, at)).Where(d => d != null).Min();
            Assert.NotNull(ahead);
            Assert.InRange(ahead!.Value, .2, .5);
            Assert.DoesNotContain(pieces, tool => Math.Abs(at.X - tool.X) < tool.Sx / 2 + .1 && Math.Abs(at.Z - tool.Z) < tool.Sz / 2 + .1);
            // Drawn near where the sim has them: others go round them there.
            Assert.True(Math.Sqrt(Math.Pow(at.X - x, 2) + Math.Pow(at.Z - z, 2)) < .55);
        }
        Assert.Contains(spots, spot => spot.Act == id);
        Assert.True(Math.Sqrt(Math.Pow(spots[0].X - spots[1].X, 2) + Math.Pow(spots[0].Z - spots[1].Z, 2)) > .7);
        Assert.Null(WorkSpots.Of(At(site.UseX, site.UseZ, "go", "go")));
        Assert.Null(WorkSpots.Of(At(site.UseX, site.UseZ, "use")));
        Assert.Null(WorkSpots.Of(At(site.UseX + 1.6, site.UseZ - 1.6)));
    }

    [Theory]
    [InlineData("bakery")]
    [InlineData("clinic")]
    [InlineData("reading-room")]
    [InlineData("ellison-stall")]
    public void WhereverInTheRoomAShiftBeginsBothAreAtTheirWork(string id)
    {
        var site = Site(id);
        for (var z = site.MinZ + .7; z < site.UseZ; z += .3)
        {
            var (world, player) = Living();
            var other = world.Agents.First(agent => agent != player);
            foreach (var agent in new[] { player, other })
            {
                (agent.X, agent.Z, agent.Story, agent.Action) = (site.DoorX, z, 0, null);
                Shift.BeginShift(agent, id, world);
                Assert.NotNull(WorkSpots.Of(At(agent.X, agent.Z)));
            }
            Assert.NotEqual(WorkSpots.Of(At(player.X, player.Z)), WorkSpots.Of(At(other.X, other.Z)));
            // An hour on, and after a save, they are still there; and where the second used to be saved, they are put right.
            (player.X, player.Z) = (site.UseX + .85, site.UseZ);
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            var (a, b) = (loaded.Agents.First(agent => agent.Id == player.Id), loaded.Agents.First(agent => agent.Id == other.Id));
            Assert.NotNull(WorkSpots.Of(At(a.X, a.Z)));
            Assert.NotEqual(WorkSpots.Of(At(a.X, a.Z)), WorkSpots.Of(At(b.X, b.Z)));
        }
    }

    /// <summary>What stands before a workplace is gone round: nobody comes to its door through the bench, the barrow or a post.</summary>
    [Theory]
    [InlineData("bakery")]
    [InlineData("clinic")]
    [InlineData("reading-room")]
    [InlineData("ellison-stall")]
    public void WhoeverComesToTheDoorGoesRoundWhatStandsBeforeIt(string id)
    {
        var site = Site(id);
        var yard = site.Tools.Where(tool => tool.Z < site.MinZ).ToList();
        Assert.NotEmpty(yard);
        foreach (var (x, z) in new[] { (site.DoorX - 9, 1.7), (site.DoorX - 9, -.5), (site.DoorX + 9, 1.7), (site.DoorX + 9, -.5), (site.DoorX, -2.0) })
        {
            var (world, player) = Living();
            (player.X, player.Z, player.Story, player.Action) = (x, z, 0, null);
            Assert.True(Actions.QueueWalk(world, player, site.UseX, site.UseZ, 0).Ok);
            for (var i = 0; i < 400 && player.Z < site.MinZ + .6; i++)
            {
                SimLoop.Simulate(world, .1);
                Assert.DoesNotContain(yard, tool => Math.Abs(player.X - tool.X) < tool.Sx / 2 + .1 && Math.Abs(player.Z - tool.Z) < tool.Sz / 2 + .1);
            }
            Assert.True(player.Z >= site.MinZ + .6, $"{id}: from {x}, {z} no further than {player.X:0.00}, {player.Z:0.00}");
        }
    }

    /// <summary>The way from the street is as it was: the floor before the door and in it is clear, and from there one comes to each place of work and back out past the yard.</summary>
    [Theory]
    [InlineData("bakery")]
    [InlineData("clinic")]
    [InlineData("reading-room")]
    [InlineData("ellison-stall")]
    public void TheDoorAndEveryPlaceOfWorkAreReachedFromTheStreet(string id)
    {
        var site = Site(id);
        var yard = site.Tools.Where(tool => tool.Z < site.MinZ).ToList();
        // (A street lamp stands beside two of the ways in, nearer the walk, and is gone round.)
        for (var z = 2.0; z <= site.MinZ + .3; z += .1) Assert.False(Grid.BodyBlocked(site.DoorX, z, Grid.BODY_RADIUS), $"{id}: the way in at {z:0.0}");
        Assert.DoesNotContain(yard, tool => Math.Abs(site.DoorX - tool.X) < tool.Sx / 2 + Grid.BODY_RADIUS);
        foreach (var stand in WorkSpots.Stands(site))
        {
            var (world, player) = Living();
            foreach (var (fromX, fromZ, x, z) in new[]
            {
                (site.DoorX, -.5, site.DoorX, 1.7), (site.DoorX, 1.7, stand.X, stand.Z),
                (stand.X, stand.Z, site.DoorX - 9, -2.0), (stand.X, stand.Z, site.DoorX + 9, -2.0),
            })
            {
                Actions.CancelAction(world, player);
                (player.X, player.Z, player.Story, player.Action) = (fromX, fromZ, 0, null);
                Assert.True(Actions.QueueWalk(world, player, x, z, 0).Ok, $"{id}: no way from {fromX}, {fromZ} to {x}, {z}");
                double Left() => Math.Sqrt(Math.Pow(player.X - x, 2) + Math.Pow(player.Z - z, 2));
                for (var i = 0; i < 400 && Left() > .3; i++)
                {
                    SimLoop.Simulate(world, .1);
                    Assert.DoesNotContain(yard, tool => Math.Abs(player.X - tool.X) < tool.Sx / 2 + .1 && Math.Abs(player.Z - tool.Z) < tool.Sz / 2 + .1);
                }
                Assert.True(Left() <= .3, $"{id}: to {x}, {z} no further than {player.X:0.00}, {player.Z:0.00}");
            }
        }
    }

    [Fact]
    public void APupilHasASeatAtADeskAndNoTwoHaveTheSame()
    {
        var site = Site("reading-room");
        var (world, player) = Living();
        var lesson = new TownEvent { Id = "school-0", Kind = "school", Title = "At school", Venue = site.Id, X = 130.0, Z = 6.1, Radius = 1.7 };
        var pupils = world.Agents.Take(5).ToList();
        foreach (var pupil in pupils) (pupil.X, pupil.Z, pupil.Story) = (site.DoorX, 1.7, 0);
        // (All to their places first: while one is walked out below the world runs, and the rest may stir.)
        var places = new List<Spot>();
        foreach (var pupil in pupils)
        {
            places.Add(Happenings.SpotFor(world, lesson, pupil));
            (pupil.X, pupil.Z) = (places[^1].X, places[^1].Z);
        }
        var taken = new HashSet<(float, float)>();
        foreach (var place in places)
        {
            Assert.False(Grid.BodyBlocked(place.X, place.Z, Grid.PINCH_RADIUS), $"{place}");
            // Still at the lesson there, as the sim counts it (Actions.BeginEvent), and not shut in behind the bench.
            Assert.True(Math.Sqrt(Math.Pow(place.X - lesson.X, 2) + Math.Pow(place.Z - lesson.Z, 2)) < lesson.Radius + .6);
            var seat = WorkSpots.Of(At(place.X, place.Z, "linger", "linger") with { LingerAt = "school" });
            if (taken.Count == 4) { Assert.Null(seat); continue; }
            Assert.NotNull(seat);
            Assert.True(taken.Add((seat!.Value.X, seat.Value.Z)), "two on one seat");
            // On the bench, which is solid, its desk before them toward the board.
            Assert.Equal("study", seat.Value.Act);
            Assert.NotNull(seat.Value.Seat);
            Assert.Contains(site.Tools, tool => Math.Abs(seat.Value.X - tool.X) < tool.Sx / 2 && Math.Abs(seat.Value.Z - tool.Z) < tool.Sz / 2);
            Assert.True(Math.Sin(seat.Value.Yaw) < -.9);
        }
        Assert.Equal(4, taken.Count);
        foreach (var place in places)
        {
            var (empty, alone) = Living();
            Assert.True(WalksOut(empty, alone, site, place.X, place.Z), $"shut in at {place}");
        }
        // Whoever walks past a desk with nothing to do with the lesson does not sit down at it.
        var (x, z) = WorkSpots.Seats().First();
        Assert.Null(WorkSpots.Of(At(x, z, "idle", "idle")));
    }

    /// <summary>Somebody sitting in class does not step aside, so each has a way out with the other three at their places.</summary>
    [Fact]
    public void APupilLeavesWhileTheOthersSit()
    {
        var site = Site("reading-room");
        var seats = WorkSpots.Seats().ToList();
        foreach (var from in seats)
        {
            bool Free(double x, double z) => !Grid.BodyBlocked(x, z, Grid.PINCH_RADIUS + .01) && !seats.Any(other => other != from && Math.Sqrt(Math.Pow(x - other.X, 2) + Math.Pow(z - other.Z, 2)) < .6);
            var seen = new HashSet<(int, int)> { (0, 0) };
            var queue = new Queue<(int X, int Z)>(seen);
            var away = false;
            while (!away && queue.TryDequeue(out var at))
                foreach (var next in new[] { (at.X + 1, at.Z), (at.X - 1, at.Z), (at.X, at.Z + 1), (at.X, at.Z - 1) })
                {
                    var (x, z) = (from.X + next.Item1 * .05, from.Z + next.Item2 * .05);
                    if (x < site.MinX || x > site.MaxX || z < site.MinZ || z > site.MaxZ || !Free(x, z) || !seen.Add(next)) continue;
                    if (away = Math.Sqrt(Math.Pow(x - site.UseX, 2) + Math.Pow(z - site.UseZ, 2)) < .3) break;
                    queue.Enqueue(next);
                }
            Assert.True(away, $"shut in by the others at {from}");
        }
    }

    [Fact]
    public void ALoadLeavesWhoeverStandsClearWhereTheyAre()
    {
        // A hand's breadth off the counter's corner, where the squares round both would meet and the bodies do not.
        var (world, player) = Living();
        (player.X, player.Z) = (60.55, 4.55);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)).Agents.First(agent => agent.Id == player.Id);
        Assert.Equal((60.55, 4.55), (loaded.X, loaded.Z));
    }

    static double? Ahead(WorkTool tool, WorkSpots.Spot at)
    {
        var (fx, fz) = (Math.Sin(at.Yaw), Math.Cos(at.Yaw));
        for (var d = 0.0; d < 1; d += .01)
            if (Math.Abs(at.X + fx * d - tool.X) < tool.Sx / 2 && Math.Abs(at.Z + fz * d - tool.Z) < tool.Sz / 2) return d;
        return null;
    }
}
