using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class StationSiteTests
{
    [Fact]
    public void SouthFrontageIsClearIncludingVacantPlotsAndAllExistingCommutes()
    {
        // Include the outside board, shell thickness and pedestrian clearance.
        static bool Clear(double x, double z, double radius) =>
            x + radius < 67.5 || x - radius > 84.5 || z + radius < -25.5 || z - radius > -12;
        foreach (var house in Layout.STRUCTURES.Concat(HomePlots.Sites))
            Assert.True(house.MaxX < 67.5 || house.MinX > 84.5 || house.MinZ > -12 || house.MaxZ < -25.5, house.Id);
        foreach (var chunk in Layout.CHUNKS.Where(c => c.Kind == "house"))
            Assert.True(chunk.Bounds.MaxX < 67.5, chunk.Id);
        foreach (var tree in Layout.TREES) Assert.True(Clear(tree.X, tree.Z, 2 * tree.Scale));
        foreach (var p in Layout.LAMPS.Concat(Layout.SHRUBS).Concat(Layout.ASH_FLOWER_BEDS))
            Assert.True(Clear(p.X, p.Z, 1));
        foreach (var p in Layout.PROP_TEMPLATES) Assert.True(Clear(p.X, p.Z, 1), p.Id);
        Assert.True(Layout.SOUTH_WALK.MinZ > -12 && Layout.NORTH_WALK.MinZ > -12 && StreetMap.LANE_Z > -12);
        foreach (var house in Layout.STRUCTURES.Concat(HomePlots.Sites).Where(h => h.Kind == "house"))
        foreach (var site in Workplaces.WORK_SITES.Where(s => s.CareerId != Careers.Police))
        {
            var door = new Spot(house.DoorX!.Value, house.MinZ > 0 ? house.MinZ : house.MaxZ);
            var end = new Spot(site.UseX, site.UseZ);
            // Every segment is in the same open half-plane as both endpoints.
            // Adding solids wholly beyond it cannot lengthen any of these paths.
            Assert.True(door.Z >= -12 && end.Z >= -12);
            foreach (var p in StreetMap.RouteTo(door, end, null) ?? new())
                Assert.True(p.Z >= -12, $"{house.Id} to {site.Id}");
            var path = Grid.FindPath(door.X, door.Z, end.X, end.Z);
            Assert.NotNull(path);
            Assert.All(path!, p => Assert.True(p.Z >= -12, $"{house.Id} to {site.Id}"));
        }
    }
}
