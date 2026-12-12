using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Tests that publish a walk field other than the world's: they run alone, after the parallel tests.</summary>
[CollectionDefinition("Walk field", DisableParallelization = true)]
public class WalkFieldCollection { }

/// <summary>test/steps.test.ts.</summary>
public class StepsTests
{
    static double Overlap(StepBox a, StepBox b)
    {
        var x = Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX);
        var y = Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom);
        var z = Math.Min(a.MaxZ, b.MaxZ) - Math.Max(a.MinZ, b.MinZ);
        if (x <= 1e-4 || y <= 1e-4 || z <= 1e-4) return 0;
        return x * y * z;
    }

    static StepBox FoundationBox(string id)
    {
        var structure = Hearth.Core.Sim.Layout.STRUCTURES.First((item) => item.Id == id);
        return new StepBox(
            structure.MinX - Steps.FOUNDATION_LIP,
            structure.MaxX + Steps.FOUNDATION_LIP,
            structure.MinZ - Steps.FOUNDATION_LIP,
            structure.MaxZ + Steps.FOUNDATION_LIP,
            0,
            Steps.FOUNDATION_TOP);
    }

    [Fact]
    public void GivesEveryClosedHouseAFlightAndLeavesThePavilionAlone()
    {
        var flights = Steps.FrontFlights();
        Assert.Equal(
            new[] { "ash-house", "birch-house", "cedar-house", "maple-house", "moss-house", "orchard-house", "willow-house" }.OrderBy((id) => id, StringComparer.Ordinal),
            flights.Select((flight) => flight.Id).OrderBy((id) => id, StringComparer.Ordinal));
    }

    [Fact]
    public void StartsOnTheGroundAndEndsFlushWithTheFinishedFloor()
    {
        foreach (var flight in Steps.FrontFlights())
        {
            Assert.Equal(0, flight.Ground.Bottom);
            Assert.Equal(Steps.FOUNDATION_TOP, flight.Ground.Top);
            Assert.Equal(Steps.FOUNDATION_TOP, flight.Floor.Bottom);
            Assert.Equal(Steps.HOUSE_FLOOR, flight.Floor.Top);
            Assert.Equal(flight.Slab.Top, flight.Floor.Top);
            Assert.Equal(0, Overlap(flight.Ground, flight.Floor));
            Assert.Equal(0, Overlap(flight.Ground, FoundationBox(flight.Id)));
            Assert.Equal(0, Overlap(flight.Floor, FoundationBox(flight.Id)));
            Assert.Equal(0, Overlap(flight.Ground, flight.Slab));
            Assert.True(flight.Floor.MaxZ > flight.Slab.MinZ && flight.Floor.MinZ < flight.Slab.MaxZ);
        }
    }

    [Fact]
    public void PlantsAWalkerOnEachAshTreadAndOnTheFloor()
    {
        var ash = Steps.FrontFlights().First((flight) => flight.Id == "ash-house");
        var x = (ash.Ground.MinX + ash.Ground.MaxX) / 2;
        var lowerZ = (ash.Ground.MinZ + ash.Ground.MaxZ) / 2;
        var upperZ = (ash.Floor.MinZ + Math.Min(ash.Floor.MaxZ, ash.Ground.MaxZ)) / 2;
        var floorZ = (ash.Slab.MinZ + ash.Slab.MaxZ) / 2;
        Assert.True(Steps.OnFrontTread(x, lowerZ));
        Assert.Equal(Steps.FOUNDATION_TOP, Steps.FrontContact(x, lowerZ));
        Assert.Equal(Steps.HOUSE_FLOOR, Steps.FrontContact(x, upperZ));
        Assert.False(Steps.OnFrontTread(x, floorZ));
        Assert.Equal(Steps.HOUSE_FLOOR, Steps.FrontContact(x, floorZ));
        Assert.Null(Steps.FrontContact(x, ash.Ground.MinZ - 0.2));
    }
}

/// <summary>test/steps.test.ts: interior stairs (publishes the sample household's walk field).</summary>
[Collection("Walk field")]
public class InteriorStairsTests
{
    [Fact]
    public void UsesLevelTreadsFromTheLowerFinishedFloorToTheUpperOne()
    {
        try
        {
            var model = Sample.SampleHousehold();
            Occupy.PublishModel(model);
            var stair = model.Stairs[0];
            var groundTop = Stories.GroundWallTop(model);
            var fromY = Stories.FinishedFloorY(0, groundTop);
            var toY = Stories.FinishedFloorY(1, groundTop);
            var treads = Math.Max(1, stair.Steps);
            var tops = new HashSet<double> { fromY, toY };
            for (var tread = 1; tread <= treads; tread += 1) tops.Add(fromY + tread / treads * (toY - fromY));
            var run = stair.Run;
            var lowest = double.PositiveInfinity;
            var highest = double.NegativeInfinity;
            for (var step = 0; step <= 32; step += 1)
            {
                var x = stair.Position.X - run / 2 - 0.15 + step / 32.0 * (run + 0.3);
                var height = Occupy.StairVisual(x, stair.Position.Z, 0);
                Assert.NotNull(height);
                if (height is not double h) continue;
                Assert.Contains(tops, (top) => Math.Abs(top - h) < 1e-6);
                lowest = Math.Min(lowest, h);
                highest = Math.Max(highest, h);
            }
            Assert.Equal(fromY, lowest, 6);
            Assert.Equal(toY, highest, 6);
            var first = stair.Position.X - run / 2 + run / treads / 2;
            var last = stair.Position.X + run / 2 - run / treads / 2;
            Assert.Equal(fromY + (toY - fromY) / treads, Occupy.StairVisual(first, stair.Position.Z, 0)!.Value, 6);
            Assert.Equal(toY, Occupy.StairVisual(last, stair.Position.Z, 0)!.Value, 6);
        }
        finally
        {
            Occupy.SetWalkField(null);
        }
    }
}
