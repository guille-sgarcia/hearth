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
                var met = TerrainGrid.Meet(patches, new(x, 5, 20), new(0, -1, 0));
                if (Math.Abs(expected) < 1e-4) Assert.Null(met);
                else Assert.Equal(expected, met!.Value.At.Y, 4);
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
        var hit = TerrainGrid.Meet(patches, new(centre.X - 3, 5.1, centre.Z), new(.6, -.8, 0))!.Value.At;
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
        // So are the road and the pavements: a hollow would leave the slabs in the air, a hill would bury them and the cars.
        for (double x = -41; x < 120; x += 7)
            foreach (var z in new[] { -10.5, -9.5, -6, -3.2, -1.05 })
                Check(x, z);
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
    public void AYardPieceStandsLevelOverAllItsGroundAndItsFootingReachesTheLowest()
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
                        for (double u = -1; u <= 1.001; u += .05)
                            for (double v = -1; v <= 1.001; v += .05)
                            {
                                double lx = u * w / 2, lz = v * d / 2;
                                var foot = new Vec2(x + lx * Math.Cos(yaw) + lz * Math.Sin(yaw), .4 - lx * Math.Sin(yaw) + lz * Math.Cos(yaw));
                                if (Math.Abs(u) < .99 && Math.Abs(v) < .99) Assert.True(stand.Holds(foot));
                                var ground = Occupy.TerrainHeight(lawn, foot.X, foot.Z);
                                most = Math.Max(most, ground);
                                least = Math.Min(least, ground);
                            }
                        // (Its ground is asked every 20 cm: between those a crest may be a little higher, most on a bank no tool makes. The footing goes 5 cm further down.)
                        var slack = Math.Abs(height) == 2.2 && radius < 4 ? .05 : .025;
                        Assert.InRange(most - stand.Rise, -1e-9, slack);
                        Assert.InRange(stand.Low - least, -1e-9, slack);
                        Assert.Equal(stand.Rise - stand.Low > .02, stand.HasFooting);
                    }
        }
    }

    /// <summary>The top of what was laid, at a point.</summary>
    static double? TopOf(Draped sheet, double x, double z)
    {
        double? top = null;
        for (int i = 0; i < sheet.Index.Count; i += 3)
        {
            Vec3 a = sheet.At[sheet.Index[i]], b = sheet.At[sheet.Index[i + 1]], c = sheet.At[sheet.Index[i + 2]];
            var area = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
            if (Math.Abs(area) < 1e-9) continue;
            double v = ((x - a.X) * (c.Z - a.Z) - (z - a.Z) * (c.X - a.X)) / area, w = ((b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X)) / area;
            if (v < -1e-9 || w < -1e-9 || v + w > 1 + 1e-9) continue;
            var y = a.Y + v * (b.Y - a.Y) + w * (c.Y - a.Y);
            if (top is not { } t || y > t) top = y;
        }
        return top;
    }

    [Fact]
    public void WhatIsLaidOnTheLawnLiesInOneOrder()
    {
        // As it was before any ground was shaped: the path over the planting, and five centimetres over the grass.
        Assert.Equal(.05, YardGround.PathTop);
        Assert.InRange(YardGround.WalkTop - YardGround.PlantingTop, .002, .01);
        Assert.InRange(YardGround.PathTop - YardGround.WalkTop, .002, .01);
        var yard = new Yard { Plant = "lawn", Paths = [new YardPath { Id = "p", A = new(-2.9, -1.3), B = new(2.7, 1.9), Width = .9 }] };
        var path = yard.Paths[0];
        foreach (var (kind, height, radius) in Shapes.Append(("none", 0, 1)))
        {
            var lawn = height == 0 ? [] : new[] { new FieldTerrain("a", kind, .3, .2, radius, height) };
            double H(Vec2 p) => Occupy.TerrainHeight(lawn, p.X, p.Z);
            Draped bed = new(), paving = new();
            bed.Add(new(-3, 0), new(3, 0), 6, H, p => Draped.PlantingOver(yard, [], p));
            paving.Add(path.A, path.B, path.Width, H, _ => YardGround.PathTop);
            double length = Geom.Dist(path.A, path.B), ux = (path.B.X - path.A.X) / length, uz = (path.B.Z - path.A.Z) / length;
            for (double along = .02; along < length; along += .11)
                for (double across = -.44; across <= .44; across += .08)
                {
                    double x = path.A.X + ux * along - uz * across, z = path.A.Z + uz * along + ux * across;
                    if (Math.Abs(x) > 2.99 || Math.Abs(z) > 2.99) continue;
                    var over = TopOf(paving, x, z)!.Value - TopOf(bed, x, z)!.Value;
                    Assert.True(over > .002, FormattableString.Invariant($"{kind} {height}: the path is {over:0.000} over the planting at {x:0.00}, {z:0.00}"));
                }
        }
    }

    /// <summary>The plot's own flagstones run from its door to the lane, over the planting and under a rug.</summary>
    [Fact]
    public void TheFrontWalkLiesOverThePlantingAndUnderARug()
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        try
        {
            var world = Worlds.CreateLane(7);
            Assert.True(HomePlots.Buy(world, "ash", "alder-house").Ok);
            var home = BuildLife.OpenHome(world, "alder-house").Value;
            Assert.Empty(YardGround.FrontWalk(home));
            home = Hearth.Core.Building.Validate.TryAddRoom(home, "main", new(38.5, -23.5), new(45.5, -18.5)).Value;
            home = Hearth.Core.Building.Validate.TryAddOpening(home, new Opening { Id = "front", WallId = "main-north", Along = 2.9, Kind = "door", Width = 1.2, Height = 2.05 }).Value;
            var walk = YardGround.FrontWalk(home);
            var (from, to) = Assert.Single(walk);
            var door = HomePlots.Entrance(home)!;
            Assert.Equal(door.Outside.X, from.X, 6);
            Assert.InRange(from.Z - door.Outside.Z, .05, .15);
            Assert.Equal(-10.8, to.Z, 6);
            home.Yard ??= new();
            home.Yard.Plant = "lawn";
            var bed = Revise.PlantCenter(home);
            var crossed = 0;
            foreach (var (kind, height, radius) in Shapes)
            {
                var lawn = new[] { new FieldTerrain("a", kind, from.X + .3, -14.2, radius, height) };
                double H(Vec2 p) => Occupy.TerrainHeight(lawn, p.X, p.Z);
                Draped planting = new(), flags = new();
                planting.Add(new(bed.X - 3, bed.Z), new(bed.X + 3, bed.Z), 6, H, p => Draped.PlantingOver(home.Yard, walk, p));
                flags.Add(from, to, YardGround.WalkWidth, H, _ => YardGround.WalkTop);
                for (double x = from.X - .61; x <= from.X + .61; x += .1)
                    for (double z = from.Z + .02; z < to.Z; z += .11)
                    {
                        if (TopOf(planting, x, z) is not { } under) continue;
                        var over = TopOf(flags, x, z)!.Value - under;
                        Assert.True(over > .002, FormattableString.Invariant($"{kind} {height}: the walk is {over:0.000} over the planting at {x:0.00}, {z:0.00}"));
                        crossed++;
                    }
            }
            Assert.True(crossed > 200, $"{crossed}");
            var rug = new FurniturePiece { Id = "rug", Kind = "prop", Catalog = "living/rug", Position = new(from.X + 1.2, -12), Footprint = new() { Width = 2, Depth = 1 } };
            Assert.Equal(YardGround.WalkTop, YardGround.LaidUnder(home, rug));
            rug.Position = new(from.X + 6, -12);
            Assert.Equal(0, YardGround.LaidUnder(home, rug));
            // (Laying a path of one's own takes the flagstones away.)
            home.Yard.Paths.Add(new YardPath { Id = "p", A = new(from.X + 5, -12), B = new(from.X + 7, -12), Width = .9 });
            Assert.Empty(YardGround.FrontWalk(home));
            Assert.Equal(YardGround.PathTop, YardGround.LaidUnder(home, rug));
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }

    /// <summary>A rug from the catalogue, put on a rise: it is bent to it, has no footing and is no step for who walks there.</summary>
    [Fact]
    public void ACatalogueRugLiesOnItsHill()
    {
        var model = Sample.CreateHousehold("yard", "alder-house");
        model.Terrain = [new TerrainPatch { Id = "hill", Kind = "rise", X = 80, Z = 40, Radius = 3.2, Height = 1.1 }];
        var rug = new FurniturePiece { Id = "rug", Kind = "prop", Catalog = "living/rug", Position = new(81.4, 40.2), Rotation = .4, Footprint = new() { Width = 2.45, Depth = 1.6 } };
        model.Furniture = [rug];
        Assert.Equal("flat", Catalog.MountOf(rug));
        var stand = YardGround.Of(model, rug, FieldTerrain.Of(model))!.Value;
        Assert.True(stand.Lies && !stand.HasFooting);
        Assert.Equal(Occupy.TerrainHeight(FieldTerrain.Of(model), 81.4, 40.2), stand.Rise, 9);
        // On the level grass beyond the hill there is nothing to bend it to.
        rug.Position = new(90, 40);
        var level = YardGround.Of(model, rug, FieldTerrain.Of(model))!.Value;
        Assert.True(!level.Lies && !level.HasFooting && level.Rise == 0);
        foreach (var at in new Vec2[] { new(81.4, 40.2), new(90, 40) })
        {
            rug.Position = at;
            Occupy.PublishModels([model], false, false);
            try { Assert.Empty(Occupy.WalkField().Stands); }
            finally { Occupy.SetWalkField(null); }
        }
    }

    /// <summary>The lane's own furniture is drawn again after an edit to the ground only if some of it is out on what changed.</summary>
    [Fact]
    public void OnlyGroundUnderTheLanesOwnFurnitureMovesIt()
    {
        var model = Sample.CreateHousehold("yard", "alder-house");
        model.Builtins = ["a-chair"];
        model.Furniture = [new FurniturePiece { Id = "chair", Kind = "seat", Builtin = "a-chair", Position = new(81.4, 40.2), Footprint = new() { Width = .6, Depth = .6 } }];
        FieldTerrain near = new("a", "rise", 80, 40, 3.2, 1.1), far = new("b", "rise", 95, 40, 3.2, 1.1);
        Assert.True(YardGround.MovesBuiltins(model, [], [near]) && YardGround.MovesBuiltins(model, [near, far], [far]));
        Assert.False(YardGround.MovesBuiltins(model, [near], [near, far]));
        model.Floors = [new FloorSpan { Id = "f", A = new(79, 38), B = new(84, 43) }];
        Assert.False(YardGround.MovesBuiltins(model, [], [near]));
    }

    /// <summary>A rug (2.45 x 1.6 m, 2 cm thick) laid on the top of the build tool's own rise, and across its side, lies on the grass all over.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1.7, .3, .6)]
    [InlineData(3, -.4, 1.2)]
    public void ARugFollowsTheGround(double x, double z, double yaw)
    {
        var lawn = new[] { new FieldTerrain("hill", "rise", 0, 0, 3.2, 1.1) };
        var stand = YardGround.Under(lawn, new(x, z), yaw, 2.45, 1.6, lies: true);
        Assert.True(stand.Lies && !stand.HasFooting);
        Assert.NotEqual(stand.Lie, YardGround.Under([new FieldTerrain("hill", "rise", .1, 0, 3.2, 1.1)], new(x, z), yaw, 2.45, 1.6, lies: true).Lie);
        Vec2 City(double lx, double lz) => new(x + lx * Math.Cos(yaw) + lz * Math.Sin(yaw), z - lx * Math.Sin(yaw) + lz * Math.Cos(yaw));
        List<Vec2> at = [City(-1.225, -.8), City(1.225, -.8), City(1.225, .8), City(-1.225, .8)];
        var (middles, index) = Draped.Cut(at, [0, 1, 2, 0, 2, 3], .15);
        foreach (var (a, b) in middles) at.Add(new((at[a].X + at[b].X) / 2, (at[a].Z + at[b].Z) / 2));
        var sheet = new Draped();
        // (Its underside: a hair over the ground and a finger's breadth more.)
        foreach (var p in at) sheet.At.Add(new(p.X, Occupy.TerrainHeight(lawn, p.X, p.Z) + .032, p.Z));
        sheet.Index.AddRange(index);
        var faces = new List<(Vec3, Vec3, Vec3)>();
        TerrainGrid.Surface(lawn, -5, -5, 5, 5, (a, b, c) => faces.Add((a, b, c)));
        for (double lx = -1.2; lx <= 1.2; lx += .1)
            for (double lz = -.79; lz <= .79; lz += .1)
            {
                var p = City(lx, lz);
                Assert.InRange(TopOf(sheet, p.X, p.Z)!.Value - Drawn(faces, p.X, p.Z), .001, .06);
            }
    }

    /// <summary>Two treads stand before a door the player built, out to 0.93 m from the sill, the lower one 17 cm high.</summary>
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
            foreach (var (kind, height) in new[] { ("rise", 1.1), ("dip", -.7), ("terrace", .28) })
            {
                var shaped = Revise.TryAddTerrain(home, new TerrainPatch { Id = "hill", Kind = kind, X = 42, Z = -15.2, Radius = 3.2, Height = height });
                Assert.True(shaped.Ok && !BuildLife.OutsideLot(shaped.Value, home));
                var lawn = FieldTerrain.Of(shaped.Value);
                for (double x = 41; x <= 43; x += .1)
                    for (double z = -18.5; z <= -18.5 + .93; z += .1) Assert.Equal(0, Occupy.TerrainHeight(lawn, x, z), 9);
                // (And the ground is still shaped further out.)
                Assert.True(Math.Abs(Occupy.TerrainHeight(lawn, 42, -15.2)) > .2);
            }
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }

    [Fact]
    public void ThePointerMeetsTheGroundThatIsSeenFirst()
    {
        var lawn = new[] { new FieldTerrain("hill", "rise", 0, 0, 3.2, 1.1), new FieldTerrain("hollow", "dip", 7, .5, 3.2, -.7), new FieldTerrain("step", "terrace", -6, 1, 2, .28) };
        int met = 0, level = 0;
        for (double tx = -9; tx <= 11; tx += .9)
            for (double tz = -4; tz <= 5; tz += .9)
                foreach (var (ex, ey, ez) in new[] { (-14.0, 1.0, 2.0), (3.5, 2.5, 9.0), (1.0, 7.0, -8.0), (16.0, .3, 1.0) })
                {
                    // (Some look up, at a crest over the eye.)
                    Vec3 eye = new(ex, ey, ez), to = new(tx - ex, .4 - ey, tz - ez);
                    var far = Math.Sqrt(to.X * to.X + to.Y * to.Y + to.Z * to.Z);
                    Vec3 way = new(to.X / far, to.Y / far, to.Z / far);
                    // Step by step, as slow as it takes: the first point under the lawn.
                    double? first = null;
                    for (double t = 0; t < 120 && first == null; t += .005)
                        if (eye.Y + way.Y * t <= Occupy.TerrainHeight(lawn, eye.X + way.X * t, eye.Z + way.Z * t)) first = t;
                    var high = first is { } at ? Occupy.TerrainHeight(lawn, eye.X + way.X * at, eye.Z + way.Z * at) : 0;
                    var hit = TerrainGrid.Meet(lawn, eye, way);
                    if (Math.Abs(high) < .002) { if (high == 0) { Assert.Null(hit); level++; } continue; }
                    Assert.NotNull(hit);
                    Assert.InRange(hit.Value.Far, first!.Value - .03, first.Value + .03);
                    met++;
                }
        Assert.True(met > 100 && level > 100, $"{met} met shaped ground, {level} level");
    }

    /// <summary>After an edit to the ground alone the house itself is not drawn again; after any other it is.</summary>
    [Fact]
    public void AnEditOfTheGroundAloneIsToldFromEveryOther()
    {
        var home = Sample.SampleHousehold();
        home.Furniture = [new FurniturePiece { Id = "bench", Kind = "bench", Position = new(2, 2), Footprint = new() { Width = 1.5, Depth = .5 } }];
        home.Yard = new Yard { Plant = "lawn", Paths = [new YardPath { Id = "p", A = new(1, 1), B = new(3, 1), Width = .9 }] };
        var patch = new TerrainPatch { Id = "hill", Kind = "rise", X = 80, Z = 40, Radius = 3.2, Height = 1.1 };
        var shaped = Revise.TryAddTerrain(home, patch).Value;
        Assert.True(Model.OnlyGroundDiffers(home, shaped) && Model.OnlyGroundDiffers(shaped, home));
        Assert.True(Model.OnlyGroundDiffers(shaped, Revise.TryAddTerrain(shaped, patch with { Id = "b", X = 84 }).Value));
        Assert.False(Model.OnlyGroundDiffers(shaped, Model.CloneModel(shaped)));
        foreach (var change in new Action<HouseholdModel>[]
        {
            m => m.Furniture[0].Rotation += .1, m => m.Furniture.RemoveAt(0), m => m.Walls[0].Exterior = "brick", m => m.Openings[0].Along += .1,
            m => m.Yard!.Plant = "herb", m => m.Yard!.Paths[0].Width = 1.2, m => m.Yard = null, m => m.Foundation = new Foundation { Height = .4 },
            m => m.FloorFinishes["x"] = "tile", m => m.LaneFacade = "spaced", m => m.Builtins = ["a"], m => m.CityAnchor.X += 1,
        })
        {
            var other = Model.CloneModel(shaped);
            change(other);
            Assert.False(Model.OnlyGroundDiffers(home, other));
        }
    }

    [Fact]
    public void TheGroundToolIsOnTheYardShelf()
    {
        Assert.Contains("terrain", Catalog.YARD_SHELF);
        var shelf = Catalog.BuildShelf([]);
        Assert.All(Catalog.YARD_SHELF, id => Assert.Contains(shelf, entry => entry.Id == id));
        // (It was listed and still not to be seen: a card without a picture was hidden.)
        Assert.True(Catalog.ShownWithoutPicture("terrain"));
        Assert.All(new[] { "garden-bench", "erase", "cloth" }, id => Assert.False(Catalog.ShownWithoutPicture(id)));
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
            // (Level, at the height of its uphill end.)
            Assert.InRange(stand.Rise - Occupy.TerrainHeight(81.4, 40.2), 0, .45);
            Assert.Equal(stand.Rise, Occupy.SeatGround(81.9, 40), 9);
            Assert.Equal(Occupy.TerrainHeight(79, 40.2), Occupy.SeatGround(79, 40.2), 9);
            model.Terrain = [];
            Assert.Null(YardGround.Of(model, bench, FieldTerrain.Of(model)));
        }
        finally { Occupy.SetWalkField(null); }
    }
}
