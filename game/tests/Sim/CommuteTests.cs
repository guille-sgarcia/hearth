using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// test/commute.test.ts. The last case ("draws the cab on the street") checks the Three.js view
/// (view/street-ride.ts) and belongs to the Godot view, so it is not ported here.
/// </summary>
public class CommuteTests
{
    static Agent Resident(string id) => Worlds.CreateWorld(1).Agents.First((item) => item.Id == id);

    static Agent Ready(World world, string id)
    {
        var agent = world.Agents.First((item) => item.Id == id);
        foreach (var other in world.Agents)
        {
            if (other.Action?.Type == "talk") other.Action = null;
        }
        agent.Action = null;
        return agent;
    }

    static WorkSite Press => Workplaces.WorkSiteById("press")!;

    [Fact]
    public void WalksAShortHopAndRidesWhenTheTripIsLongWetOrLate()
    {
        Assert.Equal("walk", Commute.ChooseCommute(new CommuteChoice(Commute.WALK_ALWAYS, true, true)));
        Assert.Equal("walk", Commute.ChooseCommute(new CommuteChoice(20, false, false)));
        Assert.Equal("ride", Commute.ChooseCommute(new CommuteChoice(20, true, false)));
        Assert.Equal("ride", Commute.ChooseCommute(new CommuteChoice(20, false, true)));
        Assert.Equal("walk", Commute.ChooseCommute(new CommuteChoice(Commute.WALK_WHEN_PRESSED, true, false)));
        Assert.Equal("ride", Commute.ChooseCommute(new CommuteChoice(Commute.WALK_WHEN_PRESSED + 0.1, false, true)));
        Assert.Equal("walk", Commute.ChooseCommute(new CommuteChoice(Commute.WALK_WHEN_FAIR, false, false)));
        Assert.Equal("ride", Commute.ChooseCommute(new CommuteChoice(Commute.WALK_WHEN_FAIR + 1, false, false)));
    }

    [Fact]
    public void TreatsRainAndStormsAsAWetStreetAndNotEveryHour()
    {
        var wet = false;
        var dry = false;
        for (var day = 1; day <= 48 && !(wet && dry); day += 1)
        {
            foreach (var minute in new[] { 8 * 60, 11 * 60, 14 * 60 })
            {
                if (Commute.LaneIsWet(4, day, minute)) wet = true;
                else dry = true;
            }
        }
        Assert.True(wet);
        Assert.True(dry);
        Assert.Equal(Commute.LaneIsWet(4, 1, 8 * 60), Commute.LaneIsWet(4, 1, 8 * 60 + 30));
    }

    [Fact]
    public void KeepsTheCabOnTheCarriagewayBetweenHomeAndThePress()
    {
        var adele = Resident("adele");
        var meters = Commute.CommuteMeters(new Spot(adele.X, adele.Z), new Spot(Press.UseX, Press.UseZ));
        Assert.True(meters > Commute.WALK_WHEN_FAIR);
        var stops = Commute.RideStops(10, Press.DoorX);
        Assert.NotEmpty(stops);
        foreach (var stop in stops)
        {
            Assert.True(stop.Z < 2.2);
            Assert.True(stop.Z > -12);
        }
        Assert.Equal(new Spot(Press.DoorX, StreetMap.LANE_Z), stops[^1]);
    }

    [Fact]
    public void SendsAdeleAlongTheStreetInARideWhenSheIsLateForThePress()
    {
        var world = Worlds.CreateWorld(1);
        var adele = Ready(world, "adele");
        var rode = false;
        for (var t = 0.0; t < 22 && !rode; t += 0.05)
        {
            SimLoop.Simulate(world, 0.05);
            rode = adele.Action?.Type == "ride";
        }
        var riding = adele.Action;
        Assert.Equal("ride", riding?.Type);
        Assert.Equal("work", riding!.Aim!.Place);
        Assert.Equal(Press.Id, riding.Aim.WorkplaceId);
        Assert.Equal(StreetMap.LANE_Z, adele.Z, 0);
        var x = adele.X;
        SimLoop.Simulate(world, 1.2);
        Assert.True(adele.X > x + 2);
        Assert.True(Math.Abs(adele.Z - StreetMap.LANE_Z) < 1.5);
        var later = adele.Action?.Type;
        Assert.True(later == "ride" || later == "go");
    }

    [Fact]
    public void WalksTheLastFewMetersInsteadOfHailingACabAtTheDoor()
    {
        var world = Worlds.CreateWorld(2);
        var adele = Ready(world, "adele");
        adele.X = Press.DoorX;
        adele.Z = 1.2;
        SimLoop.Simulate(world, 0.2);
        Assert.Equal("go", adele.Action?.Type);
        var next = adele.Action!.Next!;
        Assert.Equal("arrive", next.Type);
        Assert.Equal("work", next.Aim?.Place);
        Assert.Equal("press", next.Aim?.WorkplaceId);
        Assert.Equal("walk", next.By);
    }

    [Fact]
    public void RidesHomeAlongTheStreetWhenTheShiftCloses()
    {
        var world = Worlds.CreateWorld(3);
        var adele = Ready(world, "adele");
        world.Clock.Minute = 16 * 60 + 10;
        adele.X = Press.UseX;
        adele.Z = Press.UseZ;
        adele.Action = new SimAction { Type = "shift", WorkplaceId = Press.Id, Banked = 0 };
        var headingHome = false;
        for (var t = 0.0; t < 16 && !headingHome; t += 0.05)
        {
            SimLoop.Simulate(world, 0.05);
            var action = adele.Action;
            headingHome =
                (action?.Type == "ride" && action.Aim?.Place == "home") ||
                (action?.Type == "go" && (action.Next?.Type == "board" || action.Next?.Type == "arrive") && action.Next.Aim?.Place == "home");
        }
        Assert.True(headingHome);
        for (var t = 0.0; t < 20; t += 0.05) SimLoop.Simulate(world, 0.05);
        var homeRide = adele.Action;
        Assert.Equal("ride", homeRide?.Type);
        Assert.Equal("home", homeRide!.Aim!.Place);
        Assert.Equal(StreetMap.LANE_Z, adele.Z, 0);
        var x = adele.X;
        SimLoop.Simulate(world, 1.2);
        Assert.True(adele.X < x - 2);
    }

    [Fact]
    public void NamesTheRideSoItCanBeSeenAndStopped()
    {
        Assert.Equal("Ride to the Print shop", Commute.CommuteLabel(new SimAction { Type = "ride", Waypoints = new List<Waypoint>(), Aim = CommuteAim.Work("press") }));
        Assert.Equal("Walk out to the cab", Commute.CommuteLabel(new SimAction { Type = "go", Waypoints = new List<Waypoint>(), Next = new Followup { Type = "board", Aim = CommuteAim.Work("press") }, Stuck = 0 }));
        Assert.Null(Commute.CommuteLabel(new SimAction { Type = "go", Waypoints = new List<Waypoint>(), Next = Followup.Idle(), Stuck = 0 }));
    }

    static SimAction ShiftOf(Agent agent)
    {
        var shift = agent.Channels?.Posture?.Type == "shift" ? agent.Channels.Posture : agent.Action;
        Assert.True(shift?.Type == "shift", "expected a shift");
        return shift!;
    }

    [Fact]
    public void PaysThePrintShopOnlyAfterTheTripIsFinished()
    {
        double Stand(string status)
        {
            var world = Worlds.CreateWorld(1);
            var adele = Ready(world, "adele");
            adele.X = Press.UseX;
            adele.Z = Press.UseZ;
            adele.ThinkAt = 1e9;
            adele.Commute = new CommuteTrip { Day = world.Clock.Day, WorkplaceId = Press.Id, Status = status, By = "ride" };
            Shift.BeginShift(adele, Press.Id, world);
            ShiftOf(adele).Banked = 3500;
            var before = adele.Money;
            SimLoop.Simulate(world, 3);
            return adele.Money - before;
        }
        Assert.True(Stand("arrived") > 0);
        Assert.Equal(0, Stand("left"));
        Assert.Equal(0, Stand("missed"));
    }

    [Fact]
    public void StoppingTheCabForfeitsTheDaysPay()
    {
        var world = Worlds.CreateWorld(1);
        var adele = Ready(world, "adele");
        var rode = false;
        for (var t = 0.0; t < 22 && !rode; t += 0.05)
        {
            SimLoop.Simulate(world, 0.05);
            rode = adele.Action?.Type == "ride";
        }
        Assert.Equal("ride", adele.Action?.Type);
        Actions.StopAction(world, adele);
        Assert.Equal("left", adele.Commute?.Status);
        Assert.NotEqual("ride", adele.Action?.Type);
        adele.X = Press.UseX;
        adele.Z = Press.UseZ;
        adele.ThinkAt = 1e9;
        Shift.BeginShift(adele, Press.Id, world);
        var shift = adele.Channels?.Posture;
        Assert.True(shift?.Type == "shift", "expected a shift");
        shift!.Banked = 3500;
        var before = adele.Money;
        SimLoop.Simulate(world, 3);
        Assert.Equal(before, adele.Money);
    }

    [Fact]
    public void MissingTheTripKeepsTheShiftFromPaying()
    {
        var world = Worlds.CreateWorld(1);
        var adele = Ready(world, "adele");
        adele.ThinkAt = 1e9;
        world.Clock.Minute = 16 * 60 + 10;
        SimLoop.Simulate(world, 0.2);
        Assert.Equal("missed", adele.Commute?.Status);
        world.Clock.Minute = 10 * 60;
        adele.X = Press.UseX;
        adele.Z = Press.UseZ;
        adele.ThinkAt = 1e9;
        Shift.BeginShift(adele, Press.Id, world);
        var shift = adele.Channels?.Posture;
        Assert.True(shift?.Type == "shift", "expected a shift");
        shift!.Banked = 3500;
        var before = adele.Money;
        SimLoop.Simulate(world, 3);
        Assert.Equal(before, adele.Money);
        Assert.Contains(adele.Memory, (item) => item.Text.Contains("will not pay"));
    }
}
