using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Layout = Hearth.Core.Sim.Layout;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Four whole days of the lane, eight seeds, looked at from outside every step: where the cars are, and when people get to work.
/// Only positions are read, so this runs against any version of the rides.
/// </summary>
[Collection("Walk field")]
public class CabRideTests
{
    readonly ITestOutputHelper _log;
    public CabRideTests(ITestOutputHelper log) => _log = log;

    // The drawn cab without its mirrors.
    const double HALF_WIDTH = 0.575, HALF_LENGTH = 1.275;

    readonly record struct Car(string Id, double X, double Z, double Sin, double Cos)
    {
        public IEnumerable<(double X, double Z)> Corners()
        {
            foreach (var (a, b) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                yield return (X + a * HALF_WIDTH * Cos + b * HALF_LENGTH * Sin, Z - a * HALF_WIDTH * Sin + b * HALF_LENGTH * Cos);
        }

        public bool OnTheRoad => Corners().All((p) => p.X >= Layout.ASPHALT.MinX && p.X <= Layout.ASPHALT.MaxX && p.Z >= Layout.ASPHALT.MinZ && p.Z <= Layout.ASPHALT.MaxZ);

        public bool Touches(Car other)
        {
            if (Math.Abs(X - other.X) > 3 || Math.Abs(Z - other.Z) > 3) return false;
            foreach (var (nx, nz) in new[] { (Sin, Cos), (Cos, -Sin), (other.Sin, other.Cos), (other.Cos, -other.Sin) })
            {
                var mine = Corners().Select((p) => p.X * nx + p.Z * nz).ToArray();
                var theirs = other.Corners().Select((p) => p.X * nx + p.Z * nz).ToArray();
                if (mine.Max() <= theirs.Min() || theirs.Max() <= mine.Min()) return false;
            }
            return true;
        }

        /// <summary>How far a point is inside the car (0: outside).</summary>
        public double Depth(double x, double z)
        {
            double dx = x - X, dz = z - Z;
            return Math.Max(0, Math.Min(HALF_LENGTH - Math.Abs(dx * Sin + dz * Cos), HALF_WIDTH - Math.Abs(dx * Cos - dz * Sin)));
        }
    }

    static bool Rides(Agent a) => a.Action?.Type == "ride" || a.Channels?.Posture?.Type == "ride";

    // What the lane did before cars kept to the road (6fd30b9e), same seeds, same days, by this same test: the mean of
    // when people got to work against opening time on days 2 to 4 (minutes, below 0 is early).
    [Theory]
    [InlineData(1, -15.88)]
    [InlineData(2, -12.68)]
    [InlineData(3, -8.97)]
    [InlineData(4, -16.20)]
    [InlineData(5, -15.22)]
    [InlineData(6, -8.83)]
    [InlineData(7, -21.45)]
    [InlineData(8, -15.16)]
    public void CarsKeepToTheRoadAndToThemselvesAndPeopleGetThere(int seed, double wasMean)
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(seed);
            // Seeds take the paces in turn, the fastest most often: there a step is the longest.
            var pace = seed % 4 == 0 ? 2 : 3;
            world.Clock.TimeScale = Time.PACE_SCALE[pace];
            var since = new Dictionary<string, double>();
            var arrived = new Dictionary<string, double>();
            var jobs = world.Agents.Where((a) => Commute.Schedule(world, a) != null).ToDictionary((a) => a.Id, (a) => Commute.Schedule(world, a)!);
            int rides = 0, off = 0, met = 0, steps = 0;
            double longest = 0;
            var faults = new List<string>();
            var cars = new List<Car>();
            var trail = new MorningTrail();
            while (world.Clock.Day < 5)
            {
                SimLoop.Simulate(world, Time.SUBSTEP);
                trail.Look(world);
                var now = world.Clock.Day * 1440 + world.Clock.Minute;
                var at = $"day {world.Clock.Day} {Time.FormatClock(world.Clock.Minute)}";
                cars.Clear();
                foreach (var a in world.Agents)
                {
                    if (Rides(a))
                    {
                        if (since.TryAdd(a.Id, now)) rides++;
                        longest = Math.Max(longest, now - since[a.Id]);
                        var car = new Car(a.Id, a.X, a.Z, Math.Sin(a.Yaw), Math.Cos(a.Yaw));
                        steps++;
                        if (!car.OnTheRoad)
                        {
                            off++;
                            if (faults.Count < 8) faults.Add($"{at}: {a.Id}'s car off the road at {a.X:0.00}, {a.Z:0.00}");
                        }
                        foreach (var other in cars)
                            if (car.Touches(other))
                            {
                                met++;
                                if (faults.Count < 8) faults.Add($"{at}: {a.Id}'s car in {other.Id}'s at {a.X:0.00}, {a.Z:0.00}");
                            }
                        cars.Add(car);
                    }
                    else if (since.Remove(a.Id) && a.Z > Layout.ASPHALT.MinZ && a.Z < Layout.ASPHALT.MaxZ && faults.Count < 8)
                        faults.Add($"{at}: {a.Id} got out into the road at {a.X:0.00}, {a.Z:0.00}");
                    if (world.Clock.Day >= 2 && jobs.TryGetValue(a.Id, out var job) && Town.WorkDay(job.Site.CareerId, world.Clock.Day) &&
                        world.Clock.Minute > job.Start - 150 && world.Clock.Minute < job.End && Commute.AtWorkplace(a, job.Site))
                        arrived.TryAdd($"{a.Id} day {world.Clock.Day}", world.Clock.Minute - job.Start);
                }
                foreach (var a in world.Agents)
                    if (!Rides(a) && (a.Story ?? 0) == 0)
                        foreach (var car in cars)
                            if (car.Depth(a.X, a.Z) > 0.05 && faults.Count < 8) faults.Add($"{at}: {car.Id}'s car goes through {a.Id} at {a.X:0.00}, {a.Z:0.00}");
            }
            var mean = arrived.Values.Average();
            var late = arrived.Where((p) => p.Value > 6).ToList();
            _log.WriteLine($"CABS seed {seed} pace {pace}: {rides} rides, longest {longest:0.0} min, {steps} steps, {off} off the road, {met} in each other; {arrived.Count} came, mean {mean:0.00}, late {late.Count} {string.Join(", ", late.Select((p) => $"{p.Key} {p.Value:0.0}"))}");
            Assert.True(faults.Count == 0, string.Join("\n", faults));
            Assert.True(rides >= 40, $"only {rides} rides");
            Assert.True(longest < 65, $"a ride took {longest:0.0} minutes");
            Assert.True(mean < wasMean + 3, $"people came to work {mean:0.0} minutes from opening, before {wasMean:0.0}");
            // (The played person picks their own morning, and came some 8 minutes late now and then with the old cars too. Which seed it is
            // changes with whatever else is new in the town, so it is not held to a seed. Cars that hold each other up cost an hour.)
            var me = world.Agents.Single((a) => a.Role == "player").Id;
            Assert.True(late.Count <= 1 && late.All((p) => p.Key.StartsWith(me + " ") && p.Value < 15), "late: " + string.Join("\n", late.Select((p) => trail.Of(p.Key))));
            // Nobody stayed away: nine people, three working days (day 1 is a Monday).
            Assert.Equal(jobs.Count * 3, arrived.Count);
        }
        finally
        {
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
        }
    }

    [Fact]
    public void WhoeverIsUpstairsLeavesInTimeForTheStairs()
    {
        // Seed 6: Mira read in the loft until it was time to go, by a reckoning that had her downstairs, and came 10.7 minutes late.
        try
        {
            BuildLife.ResetPublished();
            var w = Worlds.CreateLane(6);
            SimLoop.Simulate(w, Time.SUBSTEP);
            var me = w.Agents.Single(a => a.Role == "player");
            var job = Commute.Schedule(w, me)!;
            (me.X, me.Z, me.Story) = (10.4, 11.85, 0);
            var below = Commute.Plan(w, me, job);
            me.Story = 1;
            var above = Commute.Plan(w, me, job);
            _log.WriteLine($"{below.Minutes:0.0} min from downstairs, {above.Minutes:0.0} from the loft");
            Assert.True(above.Minutes > below.Minutes + 4 && above.LeaveBy <= below.LeaveBy, $"{above.Minutes:0.0} and {below.Minutes:0.0}");
        }
        finally
        {
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
        }
    }
}
