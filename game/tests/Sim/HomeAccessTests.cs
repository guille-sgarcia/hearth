using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using V = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HomeAccessTests : IDisposable
{
    public HomeAccessTests() => BuildLife.ResetPublished();
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static HouseholdModel Check(BuildingResult<HouseholdModel> result)
    {
        Assert.True(result.Ok, string.Join(", ", result.Issues.Select(x => x.Message)));
        return result.Value;
    }

    [Fact]
    public void WorkersCanWalkBackToAPaintedLaneHouse()
    {
        var failures = new List<string>();
        var w = Worlds.CreateLane(7001);
        foreach (var home in w.Households.ToList())
        {
            Assert.True(HomeHousing.SwitchHousehold(w, home.Id).Ok);
            var entry = Check(BuildLife.OpenHome(w));
            var painted = Check(Revise.TrySetInterior(entry, entry.Walls.First().Id, "reed"));
            Assert.Null(HomePlots.ExitRefusal(w, painted, entry));
            BuildPlayTests.Commit(w, new BuildingSession("lane", painted));
            var food = w.Objects.First(o => o.ChunkId == home.HomeChunkId &&
                o.Kind is "cupboard" or "fridge" && o.Unreachable != true);
            foreach (var site in Workplaces.WORK_SITES)
            {
                var path = Grid.FindPath(site.UseX, site.UseZ, food.UseX, food.UseZ, lived: true);
                if (path == null) failures.Add($"{site.Id} to {food.Id}");
                else Assert.Equal((food.UseX, food.UseZ), (path[^1].X, path[^1].Z));
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} routes missing: {string.Join(", ", failures.Take(6))}");
    }

    [Fact]
    public void DoneRejectsARoomAroundSoren()
    {
        var w = Worlds.CreateLane(7005);
        Assert.True(HomeHousing.SwitchHousehold(w, "cedar").Ok);
        var entry = Check(BuildLife.OpenHome(w));
        var room = Check(V.TryAddRoom(entry, "box", new(-27.25, 7.75), new(-25.25, 9.75)));
        var reason = HomePlots.ExitRefusal(w, room, entry);
        Assert.Contains("Soren", reason);
        Assert.Contains("way out", reason);
    }
}
