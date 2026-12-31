using System;
using System.Collections.Generic;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Building;

[Collection("Walk field")]
public class TerrainTests
{
    [Theory]
    [InlineData("rise", 1.5, 2.2)]
    [InlineData("rise", 3.2, 1.1)]
    [InlineData("dip", 4, -.7)]
    [InlineData("terrace", 6, .28)]
    public void LoadedLawnAndPointerFollowTheWalkField(string kind, double radius, double height)
    {
        var model = Sample.SampleHousehold();
        model.Terrain = [new TerrainPatch { Id = "lawn", Kind = kind, X = 10, Z = 16, Radius = radius, Height = height }];
        var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(model));
        Occupy.SetWalkField(Occupy.FieldFromModel(loaded));
        try
        {
            var patches = Occupy.WalkField().Terrain;
            Assert.Single(patches);
            var vertices = new Dictionary<double, double>();
            TerrainGrid.Visit(patches, -4, 8, 21, 33, (l, t, r, b) =>
            {
                if (t != 16 && b != 16) return;
                vertices[l] = Occupy.TerrainHeight(patches, l, 16);
                vertices[r] = Occupy.TerrainHeight(patches, r, 16);
            });
            foreach (double fraction in new[] { 0, .5, 1 })
            {
                double x = 10 + radius * fraction;
                double expected = fraction == 1 ? 0 : kind == "terrace" ? height : height * Math.Cos(fraction * Math.PI / 2);
                Assert.Equal(expected, Occupy.TerrainHeight(x, 16), 8);
                var a = Math.Floor(x / TerrainGrid.Step) * TerrainGrid.Step;
                var b = Math.Ceiling(x / TerrainGrid.Step) * TerrainGrid.Step;
                double drawn = vertices[a] + (vertices[b] - vertices[a]) * (x - a) / TerrainGrid.Step;
                Assert.InRange(Math.Abs(drawn - expected), 0, .02);
                var picked = TerrainGrid.Pick(patches, new(x, 5, 16), new(0, -1, 0));
                Assert.Equal(expected, picked.Y, 4);
            }
        }
        finally { Occupy.SetWalkField(null); }
    }

    [Fact]
    public void OverlapAddsAndSteepEdgesBlockSteps()
    {
        Occupy.SetWalkField(new WalkField { Terrain = [new("crest", "rise", 0, 0, 1.25, 2), new("hollow", "dip", 0, 0, 1.25, -.2)] });
        try
        {
            Assert.Equal(1.8, Occupy.TerrainHeight(0, 0), 8);
            Assert.True(Occupy.HeightStepBlocked(new(1, 0), new(1.25, 0)));
            Assert.False(Occupy.HeightStepBlocked(new(0, 0), new(.25, 0)));
        }
        finally { Occupy.SetWalkField(null); }
    }

    [Theory]
    [InlineData(1.1)]
    [InlineData(-.7)]
    public void AshFrontPathMeetsTheFoundationAtGrade(double height)
    {
        var model = Sample.CreateHousehold("garden", "cinder-green");
        model.Terrain = [new TerrainPatch { Id = "front", Kind = height > 0 ? "rise" : "dip", X = 10, Z = 1, Radius = 3.2, Height = height }];
        var patches = FieldTerrain.Of(model);
        Assert.Equal(height, Occupy.TerrainHeight(patches, 10, 1), 8);
        Assert.Equal(0, Occupy.TerrainHeight(patches, 10, 2.9), 8);
        Assert.Equal(0, Occupy.TerrainHeight(patches, 10, 3.4), 8);
        var middle = Occupy.TerrainHeight(patches, 10, 2.5);
        Assert.InRange(middle / height, .1, .5);
    }

    [Fact]
    public void TurnedFloorAndObliquePickUseCityCoordinates()
    {
        var model = Sample.CreateHousehold("garden", "cinder-green");
        model.CityAnchor = new CityAnchor(10, 18, Math.PI / 2);
        model.Floors = [new FloorSpan { Id = "pad", A = new(-1, -1), B = new(1, 1), Story = 0 }];
        var centre = Geom.LocalToCity(model.CityAnchor, new Vec2(0, 2.5));
        model.Terrain = [new TerrainPatch { Id = "hill", Kind = "rise", X = centre.X, Z = centre.Z, Radius = 3.2, Height = 1.1 }];
        var patches = FieldTerrain.Of(model);
        Assert.Equal(0, Occupy.TerrainHeight(patches, 10, 18));
        var hit = TerrainGrid.Pick(patches, new(centre.X - 3, 5.1, centre.Z), new(.6, -.8, 0));
        Assert.Equal(centre.X, hit.X, 4);
        Assert.Equal(1.1, hit.Y, 4);
    }

    [Fact]
    public void WalkingRouteGoesAroundAnImpassableRise()
    {
        Occupy.SetWalkField(new WalkField { Terrain = [new("steep", "rise", 10.25, 17.25, 1.25, 2.2)] });
        try
        {
            var path = Grid.FindPath(7.25, 17.25, 13.25, 17.25);
            Assert.NotNull(path);
            Assert.Contains(path!, p => Math.Abs(p.Z - 17.25) >= 1);
            var previous = new Vec2(7.25, 17.25);
            foreach (var point in path!)
            {
                var next = new Vec2(point.X, point.Z);
                Assert.False(Occupy.HeightStepBlocked(previous, next));
                previous = next;
            }
        }
        finally { Occupy.SetWalkField(null); }
    }
}
