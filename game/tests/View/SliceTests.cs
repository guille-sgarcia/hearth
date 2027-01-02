using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

public class SliceTests
{
    static readonly int[] Box = { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5 };

    static void Add(List<Vector3> at, List<int> index, Vector3 from, Vector3 to)
    {
        var first = at.Count;
        at.AddRange(Enumerable.Range(0, 8).Select((i) => new Vector3((i & 1) == 0 ? from.X : to.X, (i & 2) == 0 ? from.Y : to.Y, (i & 4) == 0 ? from.Z : to.Z)));
        index.AddRange(Box.Select((i) => first + i));
    }

    static Vector3[] Points(List<Vector3> at, Slice.Half half) => half.Corners.Select((c) => Vector3.Lerp(at[c.A], at[c.B], c.T)).ToArray();

    static float Area(IReadOnlyList<Vector3> at, IReadOnlyList<int> index) =>
        Enumerable.Range(0, index.Count / 3).Sum((f) => Vector3.Cross(at[index[f * 3 + 1]] - at[index[f * 3]], at[index[f * 3 + 2]] - at[index[f * 3]]).Length() / 2);

    static float Top(Slice.Cut cut) => Area(cut.Top, Enumerable.Range(0, cut.Top.Length).ToArray());

    /// <summary>A wall 4 x 2.7 x 0.2 m with a window from 0.92 to 1.97, in four blocks as the lane's file has them.</summary>
    static (List<Vector3> At, List<int> Index) Wall(float sill)
    {
        var (at, index) = (new List<Vector3>(), new List<int>());
        Add(at, index, new(0, 0, 0), new(1.5f, 2.7f, .2f));
        Add(at, index, new(2.5f, 0, 0), new(4, 2.7f, .2f));
        if (sill > 0) Add(at, index, new(1.5f, 0, 0), new(2.5f, sill, .2f));
        Add(at, index, new(1.5f, 1.97f, 0), new(2.5f, 2.7f, .2f));
        return (at, index);
    }

    [Fact]
    public void AWallCutUnderItsWindowIsWholeAndFlatOnTop()
    {
        var (at, index) = Wall(.92f);
        var cut = Slice.At(at, index, .7f)!;
        var (below, above) = (Points(at, cut.Below), Points(at, cut.Above));
        Assert.Equal(.7f, below.Max((p) => p.Y), 5);
        Assert.Equal(.7f, above.Min((p) => p.Y), 5);
        Assert.Equal(4 * .2f, Top(cut), 4);
        Assert.All(cut.Top, (p) => Assert.Equal(.7f, p.Y));
        Assert.Equal(Area(at, index), Area(below, cut.Below.Index) + Area(above, cut.Above.Index), 3);
    }

    [Fact]
    public void AnOpeningDownToTheFloorStaysOpen()
    {
        var (at, index) = Wall(0);
        var cut = Slice.At(at, index, .7f)!;
        Assert.Equal(3 * .2f, Top(cut), 4);
        Assert.DoesNotContain(cut.Top, (p) => p.X > 1.51f && p.X < 2.49f);
    }

    [Fact]
    public void AnOutlineWithACornerIsFilledWithoutCoveringTheCorner()
    {
        // An L: a prism over six corners.
        var plan = new Vector2[] { new(0, 0), new(3, 0), new(3, 1), new(1, 1), new(1, 3), new(0, 3) };
        var (at, index) = (new List<Vector3>(), new List<int>());
        foreach (var y in new[] { 0f, 2f }) at.AddRange(plan.Select((p) => new Vector3(p.X, y, p.Y)));
        for (var i = 0; i < 6; i++) { var j = (i + 1) % 6; index.AddRange(new[] { i, j, j + 6, i, j + 6, i + 6 }); }
        var cut = Slice.At(at, index, .5f)!;
        Assert.Equal(5, Top(cut), 4);
        for (var f = 0; f < cut.Top.Length; f += 3)
        {
            var middle = (cut.Top[f] + cut.Top[f + 1] + cut.Top[f + 2]) / 3;
            Assert.False(middle.X > 1 && middle.Z > 1);
        }
    }

    [Fact]
    public void WhatIsAllOnOneSideIsNotCut()
    {
        var (at, index) = Wall(.92f);
        Assert.Null(Slice.At(at, index, 3));
        Assert.Null(Slice.At(at, index, 2.7f));
        Assert.Null(Slice.At(at, index, -1));
    }

    /// <summary>What the faces that look each way add up to, with the side they are seen from: a face turned over would take away from it.</summary>
    static Dictionary<(int, int, int), float> Facing(IReadOnlyList<Vector3> at, IReadOnlyList<int> index)
    {
        var sums = new Dictionary<(int, int, int), float>();
        for (var f = 0; f < index.Count; f += 3)
        {
            var (a, b, c) = (at[index[f]], at[index[f + 1]], at[index[f + 2]]);
            var n = Vector3.Cross(b - a, c - a);
            if (n.Length() < 1e-9f) continue;
            var u = Vector3.Normalize(n);
            var key = ((int)MathF.Round(u.X * 10), (int)MathF.Round(u.Y * 10), (int)MathF.Round(u.Z * 10));
            sums[key] = sums.GetValueOrDefault(key) + n.Length() / 2;
        }
        return sums;
    }

    [Theory]
    [InlineData(.5f)]
    [InlineData(.92f)]
    public void BothHalvesFaceAsTheWallDid(float height)
    {
        var (at, index) = Wall(.92f);
        var cut = Slice.At(at, index, height)!;
        var both = new Dictionary<(int, int, int), float>();
        foreach (var half in new[] { cut.Below, cut.Above })
        {
            var points = half.Corners.Select((c) => Vector3.Lerp(at[c.A], at[c.B], c.T)).ToList();
            Assert.All(points, (p) => Assert.True(float.IsFinite(p.X + p.Y + p.Z)));
            Assert.All(half.Index, (i) => Assert.InRange(i, 0, points.Count - 1));
            foreach (var (way, area) in Facing(points, half.Index)) both[way] = both.GetValueOrDefault(way) + area;
        }
        foreach (var (way, area) in Facing(at, index)) Assert.Equal(area, both.GetValueOrDefault(way), 3);
    }
}
