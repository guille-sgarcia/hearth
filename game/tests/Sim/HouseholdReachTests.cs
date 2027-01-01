using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HouseholdReachTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(11)]
    [InlineData(43)]
    [InlineData(125)]
    public void ChangesKeepTheSameObjectsRoutesAndOrderAsFreshPublication(int seed)
    {
        var world = Worlds.CreateFurnishedLane(seed);
        var random = new Random(seed);
        void Verify()
        {
            BuildLife.PublishHousehold(world);
            var solids = Occupy.WalkField().Solids;
            // Compare the broad phase against every span, on both sides of
            // cell boundaries and near the ends of walls and furniture.
            foreach (var span in solids.Where(s => s.Story == 0))
            {
                var p = new Vec2(span.A.X + random.NextDouble() - .5, span.A.Z + random.NextDouble() - .5);
                foreach (var radius in new[] { 0, .02, .3, .42, .5, 1.0 })
                    Assert.Equal(solids.Any(s => s.Story == 0 && Geom.DistToSegment(s.A, s.B, p) <= s.Thickness / 2 + radius),
                        Occupy.LiveBlocked(p, 0, radius));
            }
            string Snapshot()
            {
                var door = Households.DoorStep("ash-house")!.Value;
                var routes = world.Objects.Where(o => o.ChunkId == "ash-house" && (o.Story ?? 0) == 0)
                    .Select(o => Grid.FindPath(door.X, door.Z, o.UseX, o.UseZ, lived: true)).ToList();
                return JsJson.Stringify(world.Objects) + JsJson.Stringify(routes);
            }
            var before = Snapshot();
            Dispose();
            BuildLife.PublishHousehold(world);
            Assert.Equal(before, Snapshot());
        }

        Verify();
        Furnish.Cot(world, "ash");
        Verify();
        Life.Relocate(world, world.Agents.First(a => a.Id == "adele"), "ash");
        Verify();
        void Change(HouseholdModel model)
        {
            world.Buildings["ash-house"] = model;
            world.BuildRevision++;
            Verify();
        }
        var house = world.Buildings["ash-house"];
        var extra = Furnish.FreePlace(house, "ash-house", "bed");
        Assert.NotNull(extra);
        Change(extra);
        var bed = extra.Furniture.Last();
        var moved = extra with { Furniture = extra.Furniture.Select(p => p == bed ?
            p with { Position = p.Position with { X = p.Position.X + .1 } } : p).ToList() };
        Change(moved);
        Change(house);
        Change(house with { Openings = house.Openings.Where(o => o.Kind != "door").ToList() });
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(Worlds.CreateLane(seed)));
        Verify();
    }
}
