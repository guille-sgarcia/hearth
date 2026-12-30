using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

public class RideStopTests
{
    static World Lane()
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

    static void Start(Agent a, double x, Act action)
    {
        (a.X, a.Z, a.Story) = (x, StreetMap.LANE_Z, 0);
        Channels.Place(Channels.EnsureChannels(a), action, true);
        Channels.Mirror(a);
    }

    static Act Board(CommuteAim aim) => new()
    {
        Type = "go", Waypoints = new(), Next = new() { Type = "board", Aim = aim }
    };

    [Fact]
    public void OpposingCabsAtWillowDoNotBothGiveUp()
    {
        var w = Lane();
        var maren = w.Agents.Single(a => a.Id == "maren");
        var soren = w.Agents.Single(a => a.Id == "soren");
        // Seed 304, day 2. The first leg of Maren's ride goes west to
        // the junction. Soren is already heading east through the stop.
        Start(maren, -8.1, Board(CommuteAim.Work("kiln-market")));
        Actions.ProgressAction(w, maren, .3, .45);
        Assert.True(maren.Action!.Waypoints![0].X < maren.X);
        var orchard = Workplaces.WorkSiteById("orchard-rows")!;
        Start(soren, -9.26, new Act { Type = "ride", Aim = CommuteAim.Work(orchard.Id),
            Waypoints = new() { new(orchard.DoorX, StreetMap.LANE_Z) } });
        Finish(w, new[] { soren, maren }, .3);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void BoardAndAlightTogetherAtEveryStop(int count)
    {
        var w = Lane();
        var riders = w.Agents.Take(count).ToArray();
        var stops = Layout.STRUCTURES.Concat(HomePlots.Sites)
            .Where(s => s.Kind == "house" && s.DoorX != null)
            .Select(s => s.DoorX!.Value)
            .Concat(Workplaces.WORK_SITES.Select(s => s.DoorX))
            .Concat(StreetMap.LaneCity().Nodes.Values.Where(n => n.Z == StreetMap.LANE_Z).Select(n => n.X))
            .Distinct();
        foreach (var x in stops)
        foreach (var dt in new[] { .05, .3 })
        {
            // Everyone boards on the same tick, in less than four metres of curb.
            var aim = CommuteAim.Work(x < 40 ? "press" : "harbor");
            if (Math.Abs(x - Workplaces.WorkSiteById(aim.WorkplaceId!)!.DoorX) < 10)
                aim = CommuteAim.Work("press");
            for (var i = 0; i < count; i++)
                Start(riders[i], x + (i - (count - 1) / 2.0) * 1.16, Board(aim));
            foreach (var a in riders)
            {
                Actions.ProgressAction(w, a, dt, dt * Time.DEFAULT_TIMESCALE);
                Assert.Equal("ride", a.Action?.Type);
            }
            Finish(w, riders, dt);

            // Approach the same stop from both directions. Passengers
            // already out of the cab remain at the curb for the next one.
            for (var i = 0; i < count; i++)
                Start(riders[i], x + (i % 2 == 0 ? -1 : 1) * (8 + i / 2 * 1.16),
                    new Act { Type = "ride", Aim = aim, Waypoints = new() { new(x, StreetMap.LANE_Z) } });
            Finish(w, riders, dt, x);
        }
    }

    static void Finish(World w, Agent[] riders, double dt, double? stop = null)
    {
        for (var i = 0; i < 1000 && riders.Any(a => a.Action?.Type == "ride"); i++)
        foreach (var a in riders)
        {
            if (a.Action?.Type != "ride") continue;
            var (x, z) = (a.X, a.Z);
            Actions.ProgressAction(w, a, dt, dt * Time.DEFAULT_TIMESCALE);
            Assert.True(Math.Pow(a.X - x, 2) + Math.Pow(a.Z - z, 2) <= Math.Pow(Actions.RIDE_SPEED * dt, 2) + .0001);
            Assert.False(Bodies.BlockedByBody(w, a, a.X, a.Z));
            if (a.Action?.Type == "ride") continue;
            Assert.Equal("arrive", a.Action?.Next?.Type);
            var end = stop ?? Commute.StreetStop(a, a.Action!.Next!.Aim!)!.Value.X;
            Assert.True(Math.Sqrt(Math.Pow(a.X - end, 2) + Math.Pow(a.Z - StreetMap.LANE_Z, 2)) <= 1.8,
                $"{a.Id} left the ride at {a.X},{a.Z} instead of stop {end} at dt {dt}");
        }
        Assert.DoesNotContain(riders, a => a.Action?.Type == "ride");
    }
}
