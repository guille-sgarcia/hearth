using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Core.View.Flora;
using Xunit;

namespace Hearth.Core.Tests.View;

public class FloraTests
{
    static readonly FloraPlan Plan = new();
    static readonly Lazy<List<Sprig>> Lawn = new(() =>
        Enumerable.Range(0, FloraPlan.Rows).SelectMany((r) => Enumerable.Range(0, FloraPlan.Columns).SelectMany((c) => Plan.Grass(c, r))).ToList());

    static IEnumerable<(string What, double X, double Z)> Rooted() =>
        Plan.Flowers.Select((f) => ("flower", f.X, f.Z)).Concat(Lawn.Value.Select((g) => ("grass", g.X, g.Z)));

    [Fact]
    public void TheSameSeedGrowsTheSameGarden()
    {
        var again = new FloraPlan();
        Assert.Equal(Plan.Trees, again.Trees);
        Assert.Equal(Plan.Shrubs, again.Shrubs);
        Assert.Equal(Plan.Hedges, again.Hedges);
        Assert.Equal(Plan.Flowers, again.Flowers);
        Assert.Equal(Plan.Grass(3, 2), again.Grass(3, 2));
        Assert.NotEqual(Plan.Flowers, new FloraPlan(8).Flowers);
    }

    [Fact]
    public void NothingRootsOnTheRoadOrItsWalks()
    {
        foreach (var (what, x, z) in Rooted())
        {
            Assert.False(z > Layout.SOUTH_WALK.MinZ && z < Layout.NORTH_WALK.MaxZ, $"{what} on the street at {x:0.00},{z:0.00}");
            Assert.False(x > Layout.ASPHALT.MinX && x < Layout.ASPHALT.MaxX && z > Layout.ASPHALT.MinZ && z < Layout.ASPHALT.MaxZ);
        }
        foreach (var t in Plan.Trees) Assert.False(z(t) > -13 && t.Backdrop && z(t) < 1.5, $"a backdrop tree on the road out at {t.X:0},{t.Z:0}");
        static double z(TreeSpot t) => t.Z;
    }

    [Fact]
    public void NothingRootsInAHouseOrAShop()
    {
        foreach (var (what, x, z) in Rooted())
        {
            foreach (var s in Layout.STRUCTURES) Assert.False(x > s.MinX - 0.2 && x < s.MaxX + 0.2 && z > s.MinZ - 0.2 && z < s.MaxZ + 0.2, $"{what} in {s.Id} at {x:0.00},{z:0.00}");
            foreach (var s in Workplaces.WORK_SITES) Assert.False(x > s.MinX && x < s.MaxX && z > s.MinZ && z < s.MaxZ, $"{what} in {s.Id}");
        }
    }

    [Fact]
    public void EveryDoorHasAClearWayToTheWalk()
    {
        var doors = Layout.STRUCTURES.Where((s) => s.DoorX != null).Select((s) => (s.Id, X: s.DoorX!.Value, From: s.MinZ > 0 ? -1.0 : s.MaxZ, To: s.MinZ > 0 ? s.MinZ : -10.55))
            .Concat(Workplaces.WORK_SITES.Select((s) => (s.Id, X: s.DoorX, From: -1.0, To: s.MinZ))).ToList();
        Assert.True(doors.Count >= 17);
        foreach (var door in doors)
        {
            foreach (var (what, x, z) in Rooted())
                Assert.False(Math.Abs(x - door.X) < 0.95 && z > door.From && z < door.To, $"{what} in the way to {door.Id} at {x:0.00},{z:0.00}");
            foreach (var h in Plan.Hedges)
                Assert.False(h.Z > door.From && h.Z < door.To && h.X0 < door.X + 0.75 && h.X1 > door.X - 0.75, $"a hedge across the way to {door.Id}");
            foreach (var s in Plan.Shrubs)
                Assert.False(s.Z > door.From && s.Z < door.To && Math.Abs(s.X - door.X) < 0.75 + s.Radius, $"a shrub in the way to {door.Id}");
            foreach (var t in Plan.StreetTrees)
                Assert.False(t.Z > door.From && t.Z < door.To && Math.Abs(t.X - door.X) < 0.9, $"a trunk in the way to {door.Id}");
        }
    }

    [Fact]
    public void TheLanesTreesStandWhereTheSimHasThem()
    {
        var street = Plan.StreetTrees.ToList();
        Assert.Equal(Layout.TREES.Count, street.Count);
        for (var i = 0; i < street.Count; i++)
        {
            Assert.Equal(Layout.TREES[i].X, street[i].X);
            Assert.Equal(Layout.TREES[i].Z, street[i].Z);
            // The crown keeps out of the houses, and is still a tree.
            Assert.InRange(street[i].Crown, 0.8, 3);
            Assert.True(street[i].Crown < FloraGround.ToWall(street[i].X, street[i].Z), $"tree {i} grows into a wall");
        }
        Assert.Equal(Layout.SHRUBS.Count, Plan.Shrubs.Count);
        Assert.True(street.Select((t) => t.Kind).Distinct().Count() >= 5);
    }

    [Fact]
    public void TreesWithNoTrunkInTheSimStandWhereNobodyWalks()
    {
        var b = Layout.BOUNDS;
        var far = Plan.Trees.Where((t) => t.Backdrop).ToList();
        Assert.InRange(far.Count, 60, 260);
        foreach (var t in far) Assert.True(t.X < b.MinX || t.X > b.MaxX || t.Z < b.MinZ || t.Z > b.MaxZ, $"at {t.X:0},{t.Z:0}");
    }

    [Fact]
    public void HedgesAreTheOnesTheSimWalksRound()
    {
        var walls = Layout.WALLS.Where((w) => w.Surface == "hedge").ToList();
        Assert.Equal(walls.Count, Plan.Hedges.Count);
        foreach (var h in Plan.Hedges) Assert.Contains(walls, (w) => w.StructureId == h.House && Math.Abs(w.Z - h.Z) < 1e-9 && Math.Abs(w.X - (h.X0 + h.X1) / 2) < 1e-9);
    }

    [Fact]
    public void AThinnerLawnIsTheSameLawnWithSomeLeftOut()
    {
        var cell = Plan.Grass(4, 5);
        Assert.True(cell.Count > 200);
        for (var i = 1; i < cell.Count; i++) Assert.True(cell[i].Rank >= cell[i - 1].Rank);
        // The first quarter still covers the square evenly: every ninth of it has some.
        var quarter = cell.Take(cell.Count / 4).ToList();
        double x0 = FloraPlan.Grassed.MinX + 4 * FloraPlan.CellSize, z0 = FloraPlan.Grassed.MinZ + 5 * FloraPlan.CellSize, third = FloraPlan.CellSize / 3;
        for (var k = 0; k < 9; k++)
        {
            var part = new Patch(x0 + k % 3 * third, z0 + k / 3 * third, x0 + (k % 3 + 1) * third, z0 + (k / 3 + 1) * third);
            if (cell.Count((s) => part.Holds(s.X, s.Z)) > 60) Assert.Contains(quarter, (s) => part.Holds(s.X, s.Z));
        }
    }

    [Fact]
    public void LessIsDrawnFurtherOffAndOnALowerPicture()
    {
        for (var q = 0; q < 3; q++)
        {
            var detail = FloraDetail.Of(q);
            for (var d = 0.0; d < 60; d += 1)
            {
                Assert.True(detail.Rank(d + 1) <= detail.Rank(d));
                if (q > 0) Assert.True(FloraDetail.Of(q - 1).Rank(d) <= detail.Rank(d));
            }
            Assert.Equal(0, detail.Rank(detail.GrassFar));
        }
    }

    [Fact]
    public void TheYearTurnsWithoutAStep()
    {
        foreach (var kind in Enum.GetValues<TreeKind>())
        {
            var was = FloraSeason.Tree(kind, 0.9999);
            for (var y = 0.0; y < 1; y += 0.001)
            {
                var now = FloraSeason.Tree(kind, y);
                Assert.True(Math.Abs(now.Leaves - was.Leaves) < 0.06 && Math.Abs(now.Turned - was.Turned) < 0.06 && Math.Abs(now.Blossom - was.Blossom) < 0.08 && Math.Abs(now.Fresh - was.Fresh) < 0.12, $"{kind} at {y:0.000}");
                was = now;
            }
        }
        foreach (var kind in Enum.GetValues<FlowerKind>())
            for (var y = 0.0; y < 1; y += 0.001) Assert.True(Math.Abs(FloraSeason.Flower(kind, y) - FloraSeason.Flower(kind, y + 0.001)) < 0.05, $"{kind} at {y:0.000}");
    }

    [Fact]
    public void TreesAreGreenInSummerTurnInAutumnAndStandBareInWinter()
    {
        foreach (var kind in Enum.GetValues<TreeKind>().Where((k) => k != TreeKind.Fir))
        {
            Assert.True(FloraSeason.Tree(kind, 0.02).Leaves > 0.4, $"{kind} on the first morning");
            Assert.Equal(1, FloraSeason.Tree(kind, 0.375).Leaves, 6);
            Assert.Equal(0, FloraSeason.Tree(kind, 0.375).Turned, 6);
            Assert.True(FloraSeason.Tree(kind, 0.61).Turned > 0.5);
            Assert.True(FloraSeason.Tree(kind, 0.875).Leaves < 0.01);
        }
        Assert.Equal(1, FloraSeason.Tree(TreeKind.Fir, 0.875).Leaves);
        Assert.True(FloraSeason.Tree(TreeKind.Cherry, 0.04).Blossom > 0.8);
        // Something is in flower from the first of spring to well into autumn.
        for (var y = 0.0; y < 0.66; y += 0.01) Assert.Contains(Enum.GetValues<FlowerKind>(), (k) => k != FlowerKind.Fern && FloraSeason.Flower(k, y) > 0.5);
    }

    [Fact]
    public void SmallThingsKeepTheirHours()
    {
        Assert.Equal(1, FloraSeason.Butterflies(0.3, 0, true), 6);
        Assert.Equal(0, FloraSeason.Butterflies(0.3, 1, true));
        Assert.Equal(0, FloraSeason.Butterflies(0.3, 0, false));
        Assert.Equal(0, FloraSeason.Butterflies(0.85, 0, true));
        Assert.Equal(1, FloraSeason.Fireflies(0.35, 1, true), 6);
        Assert.Equal(0, FloraSeason.Fireflies(0.35, 0, true));
        Assert.Equal(0, FloraSeason.Fireflies(0.85, 1, true));
        Assert.True(FloraSeason.Fall(0.64).Falling > 0.9);
        Assert.Equal(0, FloraSeason.Fall(0.3).Falling);
    }

    [Fact]
    public void AClimberLeavesTheWindowsClear()
    {
        var windows = new List<Patch> { new(1, 0.9, 2.2, 2.1), new(3.4, 0.9, 4.6, 2.1) };
        var leaves = FloraPlan.Climb(6, 2.6, 0.7, 2.6, windows, 200, 5);
        Assert.True(leaves.Count > 80);
        foreach (var (along, up, depth) in leaves)
        {
            Assert.InRange(along, 0, 6);
            Assert.InRange(up, 0, 2.6);
            Assert.InRange(depth, 0, 0.15);
            foreach (var w in windows) Assert.False(w.Holds(along, up, 0.19));
        }
        Assert.Equal(leaves, FloraPlan.Climb(6, 2.6, 0.7, 2.6, windows, 200, 5));
    }

    static List<Perch> Perches()
    {
        var list = new List<Perch>();
        for (var i = 0; i < 40; i++) list.Add(new Perch(i % 8 * 3, i < 24 ? 0 : 4, i / 8 * 4, i < 24));
        return list;
    }

    [Fact]
    public void BirdsGoUpWhenSomeoneWalksUpAndComeDownClear()
    {
        var flock = new BirdFlock(Perches(), 10, 3);
        var walker = new List<(double, double)> { (100, 100) };
        for (var i = 0; i < 20; i++) flock.Step(0.05, walker);
        var bird = flock.Birds.First((b) => b.Doing == BirdDoing.Peck);
        var at = (bird.X, bird.Z);
        walker[0] = (at.X + 0.5, at.Z);
        flock.Step(0.05, walker);
        Assert.Equal(BirdDoing.Fly, bird.Doing);
        Assert.Equal(1, flock.Scares);
        for (var i = 0; i < 20 * 12; i++) flock.Step(0.05, walker);
        foreach (var b in flock.Birds)
            if (b.Doing != BirdDoing.Fly && b.Y < 2) Assert.True(Math.Sqrt(Math.Pow(b.X - walker[0].Item1, 2) + Math.Pow(b.Z - walker[0].Item2, 2)) > BirdFlock.ShyUp);
    }

    [Fact]
    public void BirdsShareNoPerchFlySmoothlyAndRoostAtNight()
    {
        var flock = new BirdFlock(Perches(), 14, 9);
        var other = new BirdFlock(Perches(), 14, 9);
        var none = new List<(double, double)>();
        var flew = false;
        for (var i = 0; i < 4000; i++)
        {
            var was = flock.Birds.Select((b) => (b.X, b.Y, b.Z)).ToList();
            flock.Step(0.033, none);
            other.Step(0.033, none);
            for (var k = 0; k < was.Count; k++)
            {
                var b = flock.Birds[k];
                var moved = Math.Sqrt(Math.Pow(b.X - was[k].X, 2) + Math.Pow(b.Y - was[k].Y, 2) + Math.Pow(b.Z - was[k].Z, 2));
                Assert.True(moved < 1.2, $"a jump of {moved:0.00} m");
                flew |= b.Doing == BirdDoing.Fly;
                Assert.Equal(b.X, other.Birds[k].X);
            }
            var held = flock.Birds.Where((b) => b.At >= 0).Select((b) => b.At).ToList();
            Assert.Equal(held.Count, held.Distinct().Count());
        }
        Assert.True(flew);
        for (var i = 0; i < 400; i++) flock.Step(0.05, none, about: false);
        Assert.All(flock.Birds, (b) => Assert.Equal(BirdDoing.Away, b.Doing));
    }
}
