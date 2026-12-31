using System;
using System.Collections.Generic;
using Hearth.Core.Building;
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
}
