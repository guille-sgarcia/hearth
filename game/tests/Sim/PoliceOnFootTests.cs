using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Officers and cars on the same lane: until the patrol car is a ride like the others' they walk, and nobody goes through anybody.</summary>
[Collection("Walk field")]
public class PoliceOnFootTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    [Theory]
    [InlineData(965001)] [InlineData(965002)] [InlineData(965003)]
    public void AnOfficerIsNeverInACarAndGetsThere(int seed)
    {
        BuildLife.ResetPublished();
        var world = CrimeSample.NewGame(seed);
        world.Clock.TimeScale = Time.PACE_SCALE[1];
        var me = world.Agents.First((agent) => agent.Role == "player");
        PoliceDay.Register(world);
        Careers.TakeOn(world, me, Careers.Police);
        while (Life.JobStep(world, me.Id) < 3 && Life.Promote(world, me, false)) { }
        // (A Monday morning, when the others ride to work.)
        world.Clock.Day += 1;
        while (!Town.WorkDay(Careers.Police, world.Clock.Day)) world.Clock.Day += 1;
        world.Clock.Minute = 8 * 60;
        var homes = world.Households.Select((home) => home.HomeChunkId).Where((home) => home != me.HomeChunkId).ToList();
        var (rides, near, arrived, steps) = (0, 0, 0, 0);
        foreach (var place in homes.OrderByDescending((home) => Math.Abs(Households.DoorStep(home)!.Value.X - Station.Site.DoorX)).Take(3))
        {
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
            Shift.BeginShift(me, Station.Id, world);
            var door = Households.DoorStep(place)!.Value;
            // (Nobody of their own: that case they may not lead.)
            var strangers = world.Agents.Where((agent) => agent != me && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId && Family.Relation(world, me.Id, agent.Id) == "").Select((agent) => agent.Id).ToList();
            var victim = strangers[0];
            var item = Crime.Happened(world, "attempt", place, door.X, door.Z, 0, victim, strangers[^1]);
            Crime.Reported(world, item, victim);
            Assert.True(Crime.Lead(world, item.Id, me.Id));
            Assert.Null(Investigation.Start(world, me, item.Id, "search", $"{place}/ground", "saw", "calm"));
            for (var n = 0; n < 60_000 && me.Action?.PoliceOrder != null && me.Action.Waypoints != null; n++)
            {
                var (x, z) = (me.X, me.Z);
                SimLoop.Simulate(world, Time.SUBSTEP);
                steps++;
                Assert.True(double.Hypot(me.X - x, me.Z - z) <= Actions.WALK_SPEED * Time.SUBSTEP * 2.5 + 0.05, $"went {double.Hypot(me.X - x, me.Z - z):0.00} m in a step");
                foreach (var other in world.Agents.Where((agent) => agent != me && agent.Action is { Type: "ride", Along: >= 0 }))
                {
                    rides++;
                    var gap = Road.Distance(new CarPose(other.X, other.Z, JsTrig.Sin(other.Yaw), JsTrig.Cos(other.Yaw)), me.X, me.Z);
                    if (gap < 3) near++;
                    Assert.True(gap > 0, $"in {other.Id}'s car at {me.X:0.0},{me.Z:0.0}");
                }
            }
            if (double.Hypot(me.X - door.X, me.Z - door.Z) < 2.5) arrived++;
        }
        Console.WriteLine($"OUT FOOT {seed} arrived {arrived} of 3, {steps} steps, {rides} beside a ride, {near} of them within 3 m");
        Assert.Equal(3, arrived);
    }
}
