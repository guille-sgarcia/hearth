using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class TelevisionTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    [Theory]
    [InlineData("ash-television"), InlineData("maple-television"), InlineData("moss-television")]
    public void EveryTelevisionIsWatchedFromAFreeSeatThatFacesIt(string id)
    {
        var world = Worlds.CreateFurnishedLane(11);
        var set = world.Objects.Single((o) => o.Id == id);
        var agent = world.Agents[0];
        var seat = ObjectActions.SeatBeside(world, set, agent.Id);
        Assert.NotNull(seat);
        Assert.True(ObjectActions.SeatFaces(seat!, set));
        var spot = ObjectActions.ApproachOf(world, set, agent.Id, "watch");
        Assert.Equal((seat!.UseX, seat.UseZ), (spot.X, spot.Z));
        ObjectActions.ClaimWatchSeat(world, set, agent.Id);
        Assert.Equal(agent.Id, seat.OccupantId);
        // Whoever comes next takes another, or stands.
        Assert.NotEqual(seat.Id, ObjectActions.SeatBeside(world, set, "somebody")?.Id);
    }
}
