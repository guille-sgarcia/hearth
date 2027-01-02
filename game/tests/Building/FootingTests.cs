using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Building;

/// <summary>The ground round a house is levelled, which leaves a sharp ridge beside it: no grass may come up through the flagstone a bench there stands on.</summary>
[Collection("Walk field")]
public class FootingTests
{
    static HouseholdModel Hilly(World world, string house, Func<int, (double X, double Z)?> hill)
    {
        var home = BuildLife.ShellFor(world, house.Split('-')[0], house);
        for (var n = 0; hill(n) is { } at; n++)
        {
            var shaped = Revise.TryAddTerrain(home, new TerrainPatch { Id = $"hill{n}", Kind = "rise", X = at.X, Z = at.Z, Radius = 3.2, Height = 1.1 });
            if (shaped.Ok && !BuildLife.OutsideLot(shaped.Value, home)) home = shaped.Value;
        }
        return home;
    }

    /// <summary>How far the ground comes up over the flagstone under a piece.</summary>
    static double Over(System.Collections.Generic.List<FieldTerrain> lawn, Stand stand, double step)
    {
        var most = double.NegativeInfinity;
        double c = Math.Cos(stand.Yaw), s = Math.Sin(stand.Yaw);
        for (var u = -stand.Width / 2; u <= stand.Width / 2; u += step)
            for (var v = -stand.Depth / 2; v <= stand.Depth / 2; v += step)
                most = Math.Max(most, Occupy.TerrainHeight(lawn, stand.At.X + u * c + v * s, stand.At.Z - u * s + v * c) - stand.Rise);
        return most;
    }

    [Fact]
    public void TheLawnStaysUnderTheFlagstoneByTheWall()
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        try
        {
            var lot = Layout.ChunkById("ash-house")!.Bounds;
            double[] across = [lot.MinX + 3.2, (lot.MinX + lot.MaxX) / 2, lot.MaxX - 3.2];
            var lawn = FieldTerrain.Of(Hilly(Worlds.CreateLane(7), "ash-house", n => n < 3 ? (across[n], lot.MaxZ - 3.2) : null));
            Assert.Equal(3, lawn.Count);
            var most = 0.0;
            for (var x = 4.0; x <= 16; x += .5) most = Math.Max(most, Over(lawn, YardGround.Under(lawn, new(x, 13.8), 0, 1.4, .62), .02));
            Assert.True(most < .01, FormattableString.Invariant($"the lawn is up to {most * 100:0.0} cm over the flagstone"));
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }

    [Fact]
    public void TheLawnStaysUnderEveryBenchBehindTheReadyMadeHouses()
    {
        BuildLife.ResetPublished(); Occupy.SetWalkField(null);
        try
        {
            var random = new Random(11);
            int benches = 0, through = 0;
            double most = 0, drawn = 0;
            var clock = new System.Diagnostics.Stopwatch();
            // (HEARTH_FOOTINGS: how many benches a house, and how finely each is looked at, for a longer count by hand.)
            var longer = Environment.GetEnvironmentVariable("HEARTH_FOOTINGS") == "long";
            foreach (var house in Lodging.HOUSES)
            {
                var lot = Layout.ChunkById(house)!.Bounds;
                double X() => lot.MinX + random.NextDouble() * (lot.MaxX - lot.MinX);
                double Z() => lot.MinZ + random.NextDouble() * (lot.MaxZ - lot.MinZ);
                var home = Hilly(Worlds.CreateLane(7), house, n => n < 12 ? (X(), Z()) : null);
                var lawn = FieldTerrain.Of(home);
                Assert.NotEmpty(lawn);
                var floors = Stories.WalkablePolygons(home, 0);
                for (var n = 0; n < (longer ? 1000 : 120); n++)
                {
                    var at = new Vec2(X(), Z());
                    if (floors.Any(floor => Geom.PointInPolygon(at, floor.ConvertAll(p => Geom.LocalToCity(home.CityAnchor, p))))) continue;
                    clock.Start();
                    var stand = YardGround.Under(lawn, at, random.NextDouble() * Math.PI, 1.4, .62);
                    clock.Stop();
                    var over = Over(lawn, stand, longer ? .02 : .04);
                    benches++;
                    // (And as it is drawn: the corners and the middles of the edges of its triangles.)
                    void Drawn(Vec3 p) { if (stand.Holds(new(p.X, p.Z))) drawn = Math.Max(drawn, p.Y - stand.Rise); }
                    void Edge(Vec3 a, Vec3 b) { Drawn(a); Drawn(new((a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2)); }
                    if (longer) TerrainGrid.Surface(lawn, Math.Floor(at.X - 1), Math.Floor(at.Z - 1), Math.Ceiling(at.X + 1), Math.Ceiling(at.Z + 1), (p, q, r) => { Edge(p, q); Edge(q, r); Edge(r, p); });
                    if (over > .01) through++;
                    most = Math.Max(most, over);
                }
            }
            if (longer) Console.WriteLine(FormattableString.Invariant($"FOOTINGS {benches} benches, {through} over 1 cm, most {most * 100:0.00} cm, drawn {drawn * 100:0.00} cm, {clock.Elapsed.TotalMilliseconds / benches:0.000} ms each"));
            Assert.True(through == 0, FormattableString.Invariant($"{through} of {benches} benches, up to {most * 100:0.0} cm"));
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
