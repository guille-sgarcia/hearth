using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/bodies.test.ts.</summary>
public class BodiesTests
{
    static (Agent Mira, Agent Adele) StandInBedroom(World world)
    {
        var mira = SimulateTests.Person(world, "mira");
        var adele = SimulateTests.Person(world, "adele");
        var bed = world.Objects.FirstOrDefault((obj) => obj.Id == "ash-bed");
        if (bed != null) bed.OccupantId = null;
        mira.Action = null;
        adele.Action = null;
        mira.Story = 0;
        adele.Story = 0;
        mira.X = 11.2;
        mira.Z = 6.6;
        adele.X = 13.2;
        adele.Z = 6.6;
        return (mira, adele);
    }

    [Fact]
    public void UsesABodySizedRadiusThatGrowsWithTheSculptedTorso()
    {
        var world = Worlds.CreateWorld(1);
        var radius = Bodies.BodyRadius(SimulateTests.Person(world, "mira").Appearance);
        Assert.True(radius > 0.14);
        Assert.True(radius < 0.45);
        var slim = Appearances.MakeAppearance(new (string, object)[] { ("frame", "feminine"), ("weight", 0.0), ("hips", 0.0), ("shoulders", 0.0), ("chest", 0.0) });
        var wide = Appearances.MakeAppearance(new (string, object)[] { ("frame", "feminine"), ("weight", 1.0), ("hips", 1.0), ("shoulders", 1.0), ("chest", 1.0) });
        Assert.True(Bodies.BodyRadius(wide) > Bodies.BodyRadius(slim) + 0.02);
    }

    [Fact]
    public void StopsAWalkerAtAnotherBodyInsteadOfSteppingOntoThem()
    {
        var world = Worlds.CreateWorld(1);
        var (mira, adele) = StandInBedroom(world);
        Assert.False(Grid.BodyBlocked(mira.X, mira.Z, 0.2));
        Assert.False(Grid.BodyBlocked(adele.X, adele.Z, 0.2));
        var need = Bodies.BodyClearance(mira.Appearance, adele.Appearance);
        for (var i = 0; i < 80; i += 1) Actions.MoveAgent(world, mira, 1, 0, 0.05);
        var gap = JsMath.Hypot(mira.X - adele.X, mira.Z - adele.Z);
        Assert.True(gap >= need - 1e-6);
        Assert.True(gap < need + 0.12);
        Assert.True(mira.X < adele.X);
    }

    [Fact]
    public void DoesNotLetTwoWalkersPassThroughEachOther()
    {
        var world = Worlds.CreateWorld(1);
        var (mira, adele) = StandInBedroom(world);
        var need = Bodies.BodyClearance(mira.Appearance, adele.Appearance);
        for (var i = 0; i < 80; i += 1)
        {
            Actions.MoveAgent(world, mira, 1, 0, 0.05);
            Actions.MoveAgent(world, adele, -1, 0, 0.05);
        }
        Assert.True(JsMath.Hypot(mira.X - adele.X, mira.Z - adele.Z) >= need - 1e-6);
        Assert.True(mira.X < adele.X);
    }

    [Fact]
    public void LetsTwoPeopleOnDifferentStoriesShareAPlanPosition()
    {
        var world = Worlds.CreateWorld(1);
        var (mira, adele) = StandInBedroom(world);
        adele.Story = 1;
        var before = mira.X;
        Actions.MoveAgent(world, mira, 1, 0, 0.05);
        Assert.True(mira.X > before);
    }

    [Fact]
    public void EndsAWalkAtBodyClearanceWhenTheWaypointIsAnotherPerson()
    {
        var world = Worlds.CreateWorld(1);
        world.Clock.Minute = 17 * 60;
        foreach (var visit in world.Visits) visit.Since = world.Clock.Day * 1440 + world.Clock.Minute;
        var (mira, adele) = StandInBedroom(world);
        Autonomy.Set(world, mira, "off"); // The waypoint must stay still throughout this walk.
        Autonomy.Set(world, adele, "off"); // Test the end of this walk, not the next errand.
        adele.Needs = SimulateTests.N(90, 90, 90, 90);
        foreach (var agent in world.Agents)
        {
            if (agent.Id == "adele" || agent.Id == "mira") continue;
            agent.Action = new SimAction { Type = "use", ObjectId = "ash-sofa", Verb = "sit", Remaining = 400 };
            agent.ThinkAt = 1e9;
        }
        mira.X = 11.2;
        mira.Z = 6.6;
        adele.X = 12.6;
        adele.Z = 6.6;
        adele.Action = new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(mira.X, mira.Z) }, Next = new Followup { Type = "idle" }, Stuck = 0 };
        adele.ThinkAt = 1e9;
        var need = Bodies.BodyClearance(mira.Appearance, adele.Appearance);
        var minGap = double.PositiveInfinity;
        for (var i = 0; i < 80; i += 1)
        {
            SimLoop.Simulate(world, 0.05);
            minGap = Math.Min(minGap, JsMath.Hypot(mira.X - adele.X, mira.Z - adele.Z));
        }
        Assert.True(minGap >= need - 1e-6);
        Assert.True(adele.X > mira.X);
    }
}
