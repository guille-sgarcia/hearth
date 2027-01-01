using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Act = Hearth.Core.Sim.Action;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>Cars on the lane (core/Sim/Road): the way they take, boarding, stopping, and what they do about each other and people.</summary>
[Collection("Walk field")]
public class RideStopTests : IDisposable
{
    public RideStopTests() => BuildLife.ResetPublished();

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    internal static World Lane()
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        foreach (var a in w.Agents)
        {
            Actions.CancelAction(w, a);
            a.Queue = null;
            (a.X, a.Z) = (20, 20);
        }
        return w;
    }

    /// <summary>On the pavement at x, about to get into a car.</summary>
    internal static void Hail(World w, Agent a, double x, bool north, CommuteAim aim)
    {
        (a.X, a.Z, a.Story) = (x, Road.WaitZ(north), 0);
        Channels.Place(Channels.EnsureChannels(a), new Act { Type = "go", Waypoints = new(), Next = new() { Type = "board", Aim = aim }, Stuck = 0 }, true);
        Channels.Mirror(a);
    }

    internal static CarPose Car(Agent a) => new(a.X, a.Z, Math.Sin(a.Yaw), Math.Cos(a.Yaw));
    internal static bool Rides(Agent a) => a.Action?.Type == "ride";

    static IEnumerable<(double X, double Z)> Corners(CarPose p)
    {
        foreach (var (l, w) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            yield return (p.X + l * Road.HALF_LENGTH * p.Hx + w * Road.HALF_WIDTH * p.Hz, p.Z + l * Road.HALF_LENGTH * p.Hz - w * Road.HALF_WIDTH * p.Hx);
    }

    internal static void OnTheRoad(CarPose p, string what)
    {
        foreach (var (x, z) in Corners(p))
            Assert.True(x >= Layout.ASPHALT.MinX && x <= Layout.ASPHALT.MaxX && z >= Layout.ASPHALT.MinZ && z <= Layout.ASPHALT.MaxZ, $"{what}: a corner at {x:0.00}, {z:0.00}");
    }

    [Fact]
    public void TheRoadIsTheOneThatIsDrawn()
    {
        Assert.Equal((Layout.ASPHALT.MinX, Layout.ASPHALT.MaxX, Layout.ASPHALT.MinZ, Layout.ASPHALT.MaxZ), (Road.WEST, Road.EAST, Road.SOUTH_KERB, Road.NORTH_KERB));
        // Room to go by a car at the kerb, and by one that comes the other way.
        Assert.True(Math.Abs(Road.StandZ(true) - Road.DriveZ(true)) > 2 * Road.HALF_WIDTH + .14);
        Assert.True(Road.DriveZ(true) - Road.DriveZ(false) > 2 * Road.HALF_WIDTH + .14);
    }

    [Fact]
    public void EveryWayFromAnyKerbToAnyOtherStaysOnTheRoadAndKeepsRight()
    {
        var sides = new[] { true, false };
        for (var x = Road.WEST; x <= Road.EAST; x += 4.5)
        for (var goal = Road.WEST; goal <= Road.EAST; goal += 4.5)
        foreach (var north in sides)
        foreach (var toNorth in sides)
        {
            var from = Road.PickUpX(x);
            var to = Road.SetDownX(from, goal, toNorth);
            var route = new Road.Route(from, north, to, toNorth);
            if (!route.Fits)
            {
                Assert.True(Math.Abs(to - from) < 2 * Road.SwerveX + 2, $"no way from {from} to {to}");
                continue;
            }
            var name = $"{from} {north} to {to} {toNorth}";
            var last = route.At(0);
            Assert.True(Math.Abs(from - last.X) + Math.Abs(Road.StandZ(north) - last.Z) < 1e-6, $"{name} starts at {last.X}, {last.Z}");
            for (var s = 0.0; ; s = Math.Min(route.Length, s + .1))
            {
                var pose = route.At(s);
                OnTheRoad(pose, $"{name} at {s:0.0} of {route.Length:0.0}");
                Assert.Equal(1, pose.Hx * pose.Hx + pose.Hz * pose.Hz, 6);
                // No jump, no spin: a car's middle moves little further than its wheels, and the heading turns no faster than they allow.
                Assert.True(Math.Sqrt(Math.Pow(pose.X - last.X, 2) + Math.Pow(pose.Z - last.Z, 2)) < .13, $"{name} jumps at {s:0.0}");
                Assert.True(pose.Hx * last.Hx + pose.Hz * last.Hz > .996, $"{name} spins at {s:0.0}");
                if (s > route.Out && s < route.In) Assert.True((pose.Hx > 0) == (pose.Z > Road.MIDDLE) && Math.Abs(pose.Z - Road.MIDDLE) > Road.HALF_WIDTH, $"{name} is not on the right at {s:0.0}");
                last = pose;
                if (s >= route.Length) break;
            }
            Assert.True(Math.Abs(to - last.X) + Math.Abs(Road.StandZ(toNorth) - last.Z) < 1e-6, $"{name} ends at {last.X}, {last.Z}");
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void BoardAndAlightTogetherAtEveryStop(int count)
    {
        var w = Lane();
        var riders = w.Agents.Take(count).ToArray();
        var doors = Layout.STRUCTURES.Concat(HomePlots.Sites)
            .Where(s => s.Kind == "house" && s.DoorX != null)
            .Select(s => (X: s.DoorX!.Value, North: s.MinZ > 0))
            .Concat(Workplaces.WORK_SITES.Select(s => (X: s.DoorX, North: true)));
        foreach (var (x, north) in doors)
        foreach (var dt in new[] { .05, .3 })
        {
            // Everyone at one door at once, to the same place.
            var aim = CommuteAim.Work(x < 80 ? "press" : "harbor");
            for (var i = 0; i < count; i++) Hail(w, riders[i], Road.PickUpX(x) + (i - (count - 1) / 2.0) * .7, north, aim);
            DriveAll(w, riders, dt, $"door {x}, {count} people, step {dt}");
            var site = Workplaces.WorkSiteById(aim.WorkplaceId!)!;
            foreach (var a in riders)
                Assert.True(Commute.AtWorkplace(a, site) || Math.Abs(a.X - site.DoorX) < 16 && a.Z > Road.NORTH_KERB, $"{a.Id} ended at {a.X:0.0}, {a.Z:0.0} from door {x}");
        }
    }

    [Fact]
    public void CarsFromBothSidesThatMeetWhereOneTurnsDoNotHoldEachOther()
    {
        // Day 2 of seed 2: one turned round in front of the other, and both stood for as long as they had patience.
        foreach (var lead in Enumerable.Range(0, 60).Select(i => i * .1))
        {
            var w = Lane();
            var soren = w.Agents.Single(a => a.Id == "soren");
            var maren = w.Agents.Single(a => a.Id == "maren");
            Hail(w, soren, -29, true, CommuteAim.Work("orchard-rows"));
            for (var t = 0.0; t < lead; t += .05) Actions.ProgressAction(w, soren, .05, .075);
            Hail(w, maren, -12.5, false, CommuteAim.Work("kiln-market"));
            var took = DriveAll(w, new[] { soren, maren }, .05, $"lead {lead:0.0}");
            Assert.True(took < 40, $"lead {lead:0.0}: {took:0} s");
        }
    }

    /// <summary>Until nobody rides or is on the way to a car. Returns the seconds it took.</summary>
    internal static double DriveAll(World w, Agent[] riders, double dt, string what)
    {
        var rode = new HashSet<string>();
        var t = 0.0;
        for (; t < 200 && riders.Any(a => Rides(a) || a.Action?.Next?.Type == "board"); t += dt)
        foreach (var a in riders)
        {
            var was = Car(a);
            var rides = Rides(a);
            Actions.ProgressAction(w, a, dt, dt * Time.DEFAULT_TIMESCALE);
            if (!Rides(a))
            {
                if (rides) Assert.False(a.Z < Road.NORTH_KERB && a.Z > Road.SOUTH_KERB, $"{what}: {a.Id} got out into the road at {a.X:0.0}, {a.Z:0.0}");
                continue;
            }
            rode.Add(a.Id);
            OnTheRoad(Car(a), $"{what}, {a.Id}");
            if (rides) Assert.True(Math.Sqrt(Math.Pow(a.X - was.X, 2) + Math.Pow(a.Z - was.Z, 2)) <= Actions.RIDE_SPEED * dt * 1.35 + .001);
            foreach (var b in riders)
                if (b != a && Rides(b)) Assert.False(Road.TooNear(Car(a), Car(b), .3, .05), $"{what}: {a.Id} at {a.X:0.00}, {a.Z:0.00} and {b.Id} at {b.X:0.00}, {b.Z:0.00}");
        }
        Assert.True(riders.All(a => rode.Contains(a.Id)), $"{what}: not everyone got a car");
        Assert.True(t < 200, $"{what}: somebody is still on the way");
        return t;
    }

    [Theory]
    [InlineData(.05)]
    [InlineData(.3)]
    public void ACarStopsForWhoeverStandsInTheRoadAndGoesOnWhenTheyHaveGone(double dt)
    {
        var w = Lane();
        var (rider, body) = (w.Agents[0], w.Agents[1]);
        Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
        (body.X, body.Z) = (32, Road.DriveZ(true));
        // (They will not be asked aside: somebody who is busy there.)
        Channels.Place(Channels.EnsureChannels(body), new Act { Type = "linger", Remaining = 100, Label = "Here" }, true);
        Channels.Mirror(body);
        for (var t = 0.0; t < 9; t += dt)
        {
            Actions.ProgressAction(w, rider, dt, dt * 1.5);
            if (Rides(rider)) Assert.True(Road.Distance(Car(rider), body.X, body.Z) > .15, $"{Road.Distance(Car(rider), body.X, body.Z)} m from them");
        }
        Assert.True(Rides(rider));
        Assert.True(rider.X < 32 && rider.X > 26 && rider.Action!.Speed == 0, $"at {rider.X}");
        (body.X, body.Z) = (20, 20);
        for (var t = 0.0; t < 12 && Rides(rider); t += dt) Actions.ProgressAction(w, rider, dt, dt * 1.5);
        Assert.False(Rides(rider));
        Assert.True(Math.Abs(rider.X - 53.2) < 2, $"out at {rider.X}");
    }

    [Fact]
    public void NobodyIsHeldForEverBySomebodyWhoStaysInTheRoad()
    {
        var w = Lane();
        var (rider, body) = (w.Agents[0], w.Agents[1]);
        Hail(w, rider, 10, true, CommuteAim.Work("harbor"));
        (body.X, body.Z) = (32, Road.DriveZ(true));
        Channels.Place(Channels.EnsureChannels(body), new Act { Type = "linger", Remaining = 100, Label = "Here" }, true);
        Channels.Mirror(body);
        for (var t = 0.0; t < 40 && (t < 1 || Rides(rider)); t += .05) Actions.ProgressAction(w, rider, .05, .075);
        Assert.Equal("arrive", rider.Action?.Next?.Type);
        Assert.True(rider.Z > Road.NORTH_KERB, $"out at {rider.X:0.0}, {rider.Z:0.0}");
    }

    [Fact]
    public void WhoeverBreaksOffARideStandsOnThePavement()
    {
        var w = Lane();
        var rider = w.Agents[0];
        for (var t = .5; t < 9; t += .5)
        {
            Hail(w, rider, -12.5, false, CommuteAim.Work("harbor"));
            for (var s = 0.0; s < t; s += .05) Actions.ProgressAction(w, rider, .05, .075);
            Assert.True(Rides(rider));
            var x = rider.X;
            Actions.CancelAction(w, rider);
            Assert.Null(rider.Action);
            Assert.True(rider.Z > Road.NORTH_KERB || rider.Z < Road.SOUTH_KERB, $"after {t} s at {rider.X:0.0}, {rider.Z:0.0}");
            Assert.True(Math.Abs(rider.X - x) < 2.2);
        }
    }

    [Fact]
    public void ARideInAnOldSaveGoesOnFromTheRoadAndEndsAtWork()
    {
        // Made by 6fd30b9e in the middle of rides to work: one car on the pavement at a house door.
        using var file = File.OpenRead(Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", "rides-6fd30b9e.json.gz"));
        using var text = new StreamReader(new GZipStream(file, CompressionMode.Decompress));
        var w = SaveFormat.LoadWorld(text.ReadToEnd());
        var riders = w.Agents.Where(Rides).ToList();
        Assert.True(riders.Count >= 3);
        foreach (var a in riders)
        {
            OnTheRoad(Car(a), a.Id);
            foreach (var b in riders) if (a != b) Assert.False(Road.TooNear(Car(a), Car(b), .3, .05), $"{a.Id} in {b.Id}");
        }
        var goals = riders.ToDictionary(a => a, a => Commute.Schedule(w, a)!);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var there = new HashSet<Agent>();
        while (w.Clock.Minute < goals.Values.Max(j => j.Start) + 6 && there.Count < riders.Count)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            foreach (var (a, job) in goals) if (w.Clock.Minute <= job.Start + 6 && Commute.AtWorkplace(a, job.Site)) there.Add(a);
            foreach (var a in w.Agents.Where(Rides)) OnTheRoad(Car(a), a.Id);
        }
        Assert.True(there.Count == riders.Count, "late: " + string.Join(", ", riders.Except(there).Select(a => a.Id)));
    }

    [Fact]
    public void DrivingMakesNoGarbage()
    {
        var w = Lane();
        for (var i = 0; i < 4; i++) Hail(w, w.Agents[i], -29 + i * 12, true, CommuteAim.Work("press"));
        for (var t = 0.0; t < 4; t += .05) for (var i = 0; i < 4; i++) Actions.ProgressAction(w, w.Agents[i], .05, .075);
        Assert.All(w.Agents.Take(4), a => Assert.True(Rides(a)));
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var n = 0; n < 60; n++) for (var i = 0; i < 4; i++) Actions.ProgressAction(w, w.Agents[i], .05, .075);
        var made = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.All(w.Agents.Take(4), a => Assert.True(Rides(a)));
        Assert.True(made < 240 * 32, $"{made / 240.0:0} bytes a step");
    }
}
