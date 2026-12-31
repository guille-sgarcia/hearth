using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Layout = Hearth.Core.Sim.Layout;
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
        model.Terrain = [new TerrainPatch { Id = "lawn", Kind = kind, X = 10, Z = 20, Radius = radius, Height = height }];
        var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(model));
        Occupy.SetWalkField(Occupy.FieldFromModel(loaded));
        try
        {
            var patches = Occupy.WalkField().Terrain;
            Assert.Single(patches);
            var faces = new List<(Vec3, Vec3, Vec3)>();
            TerrainGrid.Surface(patches, -4, 8, 21, 33, (a, b, c) => faces.Add((a, b, c)));
            foreach (double fraction in new[] { 0, .5, 1 })
            {
                double x = 10 + radius * fraction;
                double expected = fraction == 1 ? 0 : kind == "terrace" ? height : height * Math.Cos(fraction * Math.PI / 2);
                Assert.Equal(expected, Occupy.TerrainHeight(x, 20), 8);
                Assert.InRange(Math.Abs(Drawn(faces, x, 20) - expected), 0, .02);
                var picked = TerrainGrid.Pick(patches, new(x, 5, 20), new(0, -1, 0));
                Assert.Equal(expected, picked.Y, 4);
            }
        }
        finally { Occupy.SetWalkField(null); }
    }

    static double Drawn(List<(Vec3, Vec3, Vec3)> faces, double x, double z)
    {
        foreach (var (a, b, c) in faces)
        {
            var area = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            var u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / area;
            var v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / area;
            if (u >= -1e-8 && v >= -1e-8 && u + v <= 1.00000001) return a.Y * u + b.Y * v + c.Y * (1 - u - v);
        }
        throw new InvalidOperationException("Gap in the lawn mesh");
    }

    [Theory]
    [InlineData("rise", 1.1)]
    [InlineData("dip", -.7)]
    [InlineData("terrace", .28)]
    public void FeetStayWithinTwoCentimetresAcrossTheRim(string kind, double height)
    {
        foreach (double radius in new[] { 1.2, 3.2 })
        {
            var patch = new FieldTerrain("off grid", kind, .037, .059, radius, height);
            var field = new[] { patch };
            var faces = new List<(Vec3, Vec3, Vec3)>();
            TerrainGrid.Surface(field, -5, -5, 5, 5, (a, b, c) => faces.Add((a, b, c)));
            double worst = 0;
            for (int angle = 0; angle < 24; angle++)
                for (int i = 0; i <= 105; i++)
                {
                    var x = patch.X + Math.Cos(angle * Math.PI / 12) * radius * i / 100;
                    var z = patch.Z + Math.Sin(angle * Math.PI / 12) * radius * i / 100;
                    worst = Math.Max(worst, Math.Abs(Drawn(faces, x, z) - Occupy.TerrainHeight(field, x, z)));
                }
            Assert.InRange(worst, 0, .02);
        }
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
        // The middle is 95 cm from the level ground round the doorstep: a full rise does not fit there, a dip does.
        Assert.Equal(height > 0 ? .7448 : height, Occupy.TerrainHeight(patches, 10, 1), 8);
        Assert.Equal(0, Occupy.TerrainHeight(patches, 10, 2.9), 8);
        Assert.Equal(0, Occupy.TerrainHeight(patches, 10, 3.4), 8);
        // (The doorstep is level too, and the grass climbs from its edge.)
        Assert.Equal(0, Occupy.TerrainHeight(patches, 10, 2.3), 8);
        Assert.InRange(Occupy.TerrainHeight(patches, 10, 1.6) / height, .1, .5);
    }

    [Fact]
    public void TurnedFloorAndObliquePickUseCityCoordinates()
    {
        var model = Sample.CreateHousehold("garden", "cinder-green");
        model.CityAnchor = new CityAnchor(10, 18, Math.PI / 2);
        model.Floors = [new FloorSpan { Id = "pad", A = new(-1, -1), B = new(1, 1), Story = 0 }];
        var centre = Geom.LocalToCity(model.CityAnchor, new Vec2(0, 3));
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

    [Theory]
    [InlineData(1.1, 1)]
    [InlineData(2.2, 1)]
    [InlineData(1.1, 3)]
    [InlineData(-2.2, 1)]
    public void OldSaveKeepsItsOnlyWayOut(double height, int count)
    {
        var home = Sample.CreateHousehold("front", "ash-house");
        home.Terrain = Enumerable.Range(0, count).Select(i => new TerrainPatch
        {
            Id = $"saved-{i}", Kind = height < 0 ? "dip" : "rise", X = 10, Z = 2, Radius = 3.2, Height = height
        }).ToList();
        var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(home));
        // Bare field patches reproduce the original cosine, without a foundation.
        var old = loaded.Terrain!.Select(p => new FieldTerrain(p.Id, p.Kind, p.X, p.Z, p.Radius, p.Height)).ToList();
        var current = FieldTerrain.Of(loaded);
        try
        {
            var door = Households.DoorStep("ash-house")!.Value;
            bool Street(List<FieldTerrain> patches, double x, double z)
            {
                Occupy.SetWalkField(new WalkField { Terrain = patches });
                return Grid.FindPath(x, z, 10, -3) != null;
            }
            var wasOpen = Street(old, door.X, door.Z);
            var open = Street(current, door.X, door.Z);
            Assert.True(!wasOpen || open);
            Assert.True(open);
            Assert.True(Street(current, 10, 2));
            Assert.True(Street(current, 10, 3.5));
            // Every previously walkable edge at a saved position stays open.
            for (double z = -1.75; z < 5.75; z += Layout.CELL)
                for (double x = 6.25; x < 13.75; x += Layout.CELL)
                    foreach (var step in new[] { new Vec2(Layout.CELL, 0), new Vec2(0, Layout.CELL) })
                    {
                        double Delta(List<FieldTerrain> field) => Math.Abs(Occupy.TerrainHeight(field, x, z) -
                            Occupy.TerrainHeight(field, x + step.X, z + step.Z));
                        if (Delta(old) <= Occupy.STEP_HEIGHT) Assert.True(Delta(current) <= Occupy.STEP_HEIGHT);
                    }
        }
        finally { Occupy.SetWalkField(null); }
    }

    [Fact]
    public void EveryGroundWallMeetsTheLawn()
    {
        var model = Sample.CreateHousehold("lawn", "green");
        void Check(double x, double z)
        {
            foreach (double height in new[] { 1.1, -.7 })
            {
                model.Terrain = [new TerrainPatch { Id = "edge", Kind = height > 0 ? "rise" : "dip", X = x, Z = z, Radius = 3.2, Height = height }];
                Assert.Equal(0, Occupy.TerrainHeight(FieldTerrain.Of(model), x, z), 8);
            }
        }
        // What the lane stands in a yard is drawn at the lane's level: Ash's garden table, its mailbox, the green's bench.
        Check(10, 14.2);
        Check(7.4, 1.6);
        Check(22.4, 4.15);
        foreach (var wall in Layout.WALLS)
        {
            Check(wall.X, wall.Z);
            Check(wall.X + wall.Sx / 2, wall.Z + wall.Sz / 2);
        }
        var built = Sample.SampleHousehold();
        built.CityAnchor = new CityAnchor(90, -20, .55);
        foreach (var wall in built.Walls.Where(w => Stories.StoryOf(w.Story) == 0))
        {
            var at = Geom.LocalToCity(built.CityAnchor, wall.A);
            model.Terrain = [new TerrainPatch { Id = "edge", Kind = "rise", X = at.X, Z = at.Z, Radius = 3.2, Height = 1.1 }];
            Assert.Equal(0, Occupy.TerrainHeight(FieldTerrain.All([built, model]), at.X, at.Z), 8);
        }
    }

    [Theory]
    [InlineData("rise", 1.1, 3.2, false)]
    [InlineData("dip", -.7, 3.2, false)]
    [InlineData("terrace", .28, 3.2, false)]
    [InlineData("terrace", 2.2, 3.2, false)]
    [InlineData("terrace", 2.2, 1.2, false)]
    [InlineData("rise", 1.1, 3.2, true)]
    [InlineData("terrace", 2.2, 1.2, true)]
    public void AdjacentSquaresAgreeOnEveryRaisedOrLoweredEdge(string kind, double height, double radius, bool overlap)
    {
        var patches = new List<FieldTerrain> { new("corner", kind, .037, .059, radius, height) };
        bool stacked = overlap && kind == "terrace";
        if (stacked) patches.Add(new("stacked", kind, .037, .059, radius, height));
        else if (overlap) patches.Add(new("border", "dip", 2.4, -.04, 3.2, -.7));
        bool reachedLimit = false;
        var edges = new Dictionary<(Vec3, Vec3), int>();
        void Edge(Vec3 a, Vec3 b)
        {
            if (a.Y == 0 && b.Y == 0) return;
            var key = a.X < b.X || a.X == b.X && a.Z < b.Z ? (a, b) : (b, a);
            edges[key] = edges.GetValueOrDefault(key) + 1;
        }
        for (int x = -10; x <= 0; x += 10)
            for (int z = -10; z <= 0; z += 10)
                TerrainGrid.Surface(patches, x, z, x + 10, z + 10, (a, b, c) =>
                {
                    var area2 = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
                    const double smallest = 1.0 / (512 * 512);
                    Assert.True(area2 >= smallest);
                    reachedLimit |= area2 == smallest;
                    Edge(a, b);
                    Edge(b, c);
                    Edge(c, a);
                });
        if (stacked) Assert.True(reachedLimit);
        Assert.NotEmpty(edges);
        Assert.All(edges.Values, count => Assert.Equal(2, count));
    }

    static readonly (string Kind, double Height, double Radius)[] Shapes =
    {
        ("rise", 1.1, 3.2), ("dip", -.7, 3.2), ("terrace", .28, 3.2), ("rise", 2.2, 3.2), ("rise", 2.2, 14), ("dip", -2.2, 3.2),
    };

    [Fact]
    public void NoFootOfAYardPieceHangsInTheAir()
    {
        foreach (var (kind, height, radius) in Shapes)
        {
            var lawn = new[] { new FieldTerrain("a", kind, 0, 0, radius, height) };
            foreach (var (w, d) in new[] { (.5, .5), (1.6, .6), (2.0, 1.0) })
                for (double x = -radius - 1; x <= radius + 1; x += .37)
                    for (double yaw = 0; yaw < 3; yaw += .7)
                    {
                        var stand = YardGround.Under(lawn, new(x, .4), yaw, w, d);
                        double most = double.NegativeInfinity, least = double.PositiveInfinity;
                        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                        {
                            double lx = sx * w / 2, lz = sz * d / 2;
                            var foot = new Vec2(x + lx * Math.Cos(yaw) + lz * Math.Sin(yaw), .4 - lx * Math.Sin(yaw) + lz * Math.Cos(yaw));
                            Assert.True(stand.Holds(new(foot.X * .999 + x * .001, foot.Z * .999 + .0004)));
                            var over = stand.HeightAt(foot) - Occupy.TerrainHeight(lawn, foot.X, foot.Z);
                            most = Math.Max(most, over);
                            least = Math.Min(least, over);
                        }
                        Assert.InRange(most, -1e-9, 1e-9);
                        // On the hill the build tool makes a chair's legs are at most 10 cm in the grass, and that only across its foot.
                        if (kind == "rise" && height == 1.1 && w == .5) Assert.InRange(least, -.101, 0);
                    }
        }
    }

    [Fact]
    public void ARunIsCutWhereTheGroundBends()
    {
        Vec2 a = new(-6, .3), b = new(6, .3);
        Assert.Equal(new[] { 0.0, 1.0 }, YardGround.Cuts(null, a, b, 0, .04));
        Assert.Equal(13, YardGround.Cuts(null, a, b, 1, .06).Count);
        foreach (var (kind, height, radius) in Shapes)
        {
            var lawn = new[] { new FieldTerrain("a", kind, 0, 0, radius, height) };
            var cuts = YardGround.Cuts(lawn, a, b, 0, .04);
            Assert.Equal(0, cuts[0]);
            Assert.Equal(1, cuts[^1]);
            for (int i = 1; i < cuts.Count; i++)
            {
                Assert.True(cuts[i] > cuts[i - 1]);
                // (A length is never cut below 15 cm: on the terrace's own edge that is what limits it.)
                for (double t = 0; t <= 1; t += .1)
                {
                    double H(double u) => Occupy.TerrainHeight(lawn, a.X + (b.X - a.X) * u, .3);
                    var at = cuts[i - 1] + (cuts[i] - cuts[i - 1]) * t;
                    Assert.InRange(Math.Abs(H(at) - H(cuts[i - 1]) * (1 - t) - H(cuts[i]) * t), 0, .09);
                }
            }
        }
    }

    [Fact]
    public void PavingLaidInEighthsIsNeverUnderTheDrawnLawn()
    {
        foreach (var (kind, height, radius) in Shapes)
        {
            var lawn = new[] { new FieldTerrain("a", kind, .037, .059, radius, height) };
            var faces = new List<(Vec3, Vec3, Vec3)>();
            TerrainGrid.Surface(lawn, -5, -5, 5, 5, (a, b, c) => faces.Add((a, b, c)));
            const double cell = .125;
            var under = 0.0;
            for (double x = -4.5; x < 4.5; x += cell)
            {
                double H(double px, double pz) => Occupy.TerrainHeight(lawn, px, pz);
                // The middle of a square, and of its long edge: where the paving is furthest off its own corners.
                var middle = (H(x, .5) + H(x + cell, .5 + cell)) / 2;
                under = Math.Max(under, Drawn(faces, x + cell / 2, .5 + cell / 2) - middle);
                under = Math.Max(under, Drawn(faces, x + cell / 2, .5) - (H(x, .5) + H(x + cell, .5)) / 2);
            }
            Assert.InRange(under, 0, height is 2.2 or -2.2 && radius < 4 ? .04 : .025);
        }
    }

    [Fact]
    public void ASeatAndWhatStandsOnATableShareTheirGround()
    {
        var model = Sample.CreateHousehold("yard", "alder-house");
        model.Terrain = [new TerrainPatch { Id = "hill", Kind = "rise", X = 80, Z = 40, Radius = 3.2, Height = 1.1 }];
        var bench = new FurniturePiece { Id = "bench", Kind = "bench", Position = new(81.4, 40.2), Rotation = .4, Footprint = new() { Width = 1.5, Depth = .5 } };
        model.Furniture = [bench];
        Occupy.PublishModels([model], false, false);
        try
        {
            var stand = Assert.Single(Occupy.WalkField().Stands);
            Assert.Equal(stand.Rise, Occupy.SeatGround(81.4, 40.2), 9);
            Assert.InRange(Math.Abs(stand.Rise - Occupy.TerrainHeight(81.4, 40.2)), 0, .1);
            Assert.Equal(Occupy.TerrainHeight(79, 40.2), Occupy.SeatGround(79, 40.2), 9);
            model.Terrain = [];
            Assert.Null(YardGround.Of(model, bench, FieldTerrain.Of(model)));
        }
        finally { Occupy.SetWalkField(null); }
    }
}
