using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Building;

/// <summary>Seen in the running game: from the fourth tread on, whoever climbed was drawn standing on the floor, inside the staircase.</summary>
[Collection("Walk field")]
public class StairFeetTests
{
    [Fact]
    public void WhoeverClimbsStandsOnTheTread()
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        var stair = Occupy.WalkField().Stairs.First((row) => row.FromStory == 0);
        var me = world.Agents.First();
        double last = 0;
        for (var n = 0; n <= 40; n++)
        {
            var t = n / 40.0;
            (me.X, me.Z, me.Story) = (stair.Foot.X + (stair.Land.X - stair.Foot.X) * t, stair.Foot.Z + (stair.Land.Z - stair.Foot.Z) * t, 0);
            me.Action = new Action { Type = "go", Waypoints = new() { new Waypoint(stair.Land.X, stair.Land.Z, 1) } };
            var snap = new SimSnapshot();
            snap.Fill(world, 1, 0, 1, 1);
            Assert.True(snap.Agents.First((agent) => agent.Id == me.Id).Climbing);
            if (Occupy.StairVisual(me.X, me.Z, 0) is not { } tread) continue;
            Assert.Equal(tread, Occupy.TreadUnder(me.X, me.Z, 0, 0, true));
            // Steered by hand there is no route: from tread to tread it is carried on.
            Assert.Equal(tread, Occupy.TreadUnder(me.X, me.Z, 0, last, false));
            // And whoever only passes underneath stays on the floor.
            if (tread > 0.6) Assert.Null(Occupy.TreadUnder(me.X, me.Z, 0, 0, false));
            last = tread;
        }
        Assert.True(last > 2);
        // On the same floor it is no climb.
        me.Action = new Action { Type = "go", Waypoints = new() { new Waypoint(stair.Foot.X, stair.Foot.Z, 0) } };
        var flat = new SimSnapshot();
        flat.Fill(world, 1, 0, 1, 1);
        Assert.False(flat.Agents.First((agent) => agent.Id == me.Id).Climbing);
    }
}
