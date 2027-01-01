using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Building;

/// <summary>Two faults found in review of swarm/terrain 2edb9845: both fail there.</summary>
[Collection("Walk field")]
public class ReviewTerrainFaults
{
    /// <summary>A rug (2.45 x 1.6 m, 2 cm thick) laid on the top of the build tool's own 1.1 m rise is wholly under the grass.</summary>
    [Fact]
    public void ARugOnTheToolsHillIsNotUnderTheGrass()
    {
        var lawn = new[] { new FieldTerrain("hill", "rise", 0, 0, 3.2, 1.1) };
        var stand = YardGround.Under(lawn, new(0, 0), 0, 2.45, 1.6);
        var deepest = 0.0; int under = 0, all = 0;
        for (double x = -1.2; x <= 1.2; x += .1)
            for (double z = -.8; z <= .8; z += .1)
            {
                var sunk = Occupy.TerrainHeight(lawn, x, z) - stand.HeightAt(new(x, z));
                deepest = Math.Max(deepest, sunk); all++;
                if (sunk > .03) under++;
            }
        Assert.True(under < all / 2, FormattableString.Invariant($"{under} of {all} points of the rug are over 3 cm under the lawn, the deepest {deepest:0.00} m"));
    }

    /// <summary>The lawn is level round the lane's own doorsteps, but not round the steps the game draws before a door the player built
    /// (HouseholdView.Walk: two treads, out to 0.93 m from the sill): the lower one is buried.</summary>
    [Fact]
    public void TheStepsOfABuiltDoorAreNotBuried()
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        try
        {
            var world = Worlds.CreateLane(7);
            Assert.True(HomePlots.Buy(world, "ash", "alder-house").Ok);
            var home = BuildLife.OpenHome(world, "alder-house").Value;
            home = Hearth.Core.Building.Validate.TryAddRoom(home, "main", new(38.5, -23.5), new(45.5, -18.5)).Value;
            home = Hearth.Core.Building.Validate.TryAddOpening(home, new Opening { Id = "front", WallId = "main-north", Along = 2.9, Kind = "door", Width = 1.2, Height = 2.05 }).Value;
            var hill = Revise.TryAddTerrain(home, new TerrainPatch { Id = "hill", Kind = "rise", X = 42, Z = -15.2, Radius = 3.2, Height = 1.1 });
            Assert.True(hill.Ok && !BuildLife.OutsideLot(hill.Value, home));
            var lawn = FieldTerrain.Of(hill.Value);
            // The lower tread's top is 17 cm over the lot.
            var front = Occupy.TerrainHeight(lawn, 42, -18.5 + .93);
            Assert.True(front < .17, FormattableString.Invariant($"the lawn is {front:0.00} m high at the front of the lower step"));
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
