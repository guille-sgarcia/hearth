using System;
using System.Linq;
using Hearth.Anim;
using Xunit;

namespace Hearth.Core.Tests.Anim;

public class ClothFallTests
{
    const float Cell = 0.005f, Bed = -0.1f, Clear = 0.006f;

    /// <summary>One thigh each side: a circle of radius r, its middle c out from the body's middle, resting on the bed.</summary>
    static float[] Thighs(float c = 0.09f, float r = 0.075f)
    {
        var top = new float[80];
        for (int i = 0; i < top.Length; i++)
        {
            float d = i * Cell - c;
            top[i] = MathF.Abs(d) < r ? Bed + r + MathF.Sqrt(r * r - d * d) : Bed;
        }
        return top;
    }

    [Fact]
    public void TheClothLiesOverTheLegsAndNeverUnderTheSkin()
    {
        var top = Thighs();
        var line = ClothFall.Slice(top, Cell, Bed, 0.7f, Clear, 97);
        int far = Array.IndexOf(line, line.MaxBy(p => p.X));
        for (int i = 0; i < far; i++)
        {
            // (The outermost cells are the thigh's steep side, half of it under the overhang.)
            int k = (int)MathF.Round(line[i].X / Cell);
            if (k * Cell > 0.15f) break;
            Assert.True(line[i].Z >= top[k] - 0.004f, $"at {line[i].X:0.000} the cloth is at {line[i].Z:0.000}, the leg at {top[k]:0.000}");
        }
        Assert.True(line.Max(p => p.Z) < top.Max() + 0.01f);
    }

    [Fact]
    public void ItsEdgeRestsOnTheBedAndItsBackLiesFlat()
    {
        var line = ClothFall.Slice(Thighs(), Cell, Bed, 0.7f, Clear, 97);
        var edge = line.MaxBy(p => p.X);
        Assert.InRange(edge.Z, Bed, Bed + 0.006f);
        Assert.Equal(0, line[^1].X, 3);
        Assert.InRange(line[^1].Z, Bed, Bed + 0.003f);
        Assert.True(line.All(p => p.Z >= Bed));
    }

    [Fact]
    public void TheClothKeepsItsLengthUntilItMustGather()
    {
        // Between just reaching round these legs and lying as wide as it may, every length is kept.
        float Laid(float length) => ClothFall.LengthOf(ClothFall.Slice(Thighs(), Cell, Bed, length, Clear, 400));
        float taut = Laid(0.1f), wide = Laid(3);
        Assert.True(wide - taut > 0.05f, $"{taut:0.000} to {wide:0.000}");
        foreach (float share in new[] { 0.2f, 0.5f, 0.8f })
        {
            float length = taut + (wide - taut) * share;
            Assert.InRange(Laid(length), length - 0.003f, length + 0.003f);
        }
        float most = ClothFall.Slice(Thighs(), Cell, Bed, 3, Clear, 97).Max(p => p.X);
        Assert.InRange(most, 0.165f, 0.4f);
    }

    [Fact]
    public void BetweenTheLegsItSagsButDoesNotFallToTheBed()
    {
        var top = Thighs();
        float middle = ClothFall.Slice(top, Cell, Bed, 0.7f, Clear, 97)[0].Z;
        Assert.True(middle < top.Max());
        Assert.True(middle > Bed + 0.6f * (top.Max() - Bed));
    }

    [Fact]
    public void WithNoBodyItLiesFlat()
    {
        var top = Enumerable.Repeat(Bed, 60).ToArray();
        Assert.All(ClothFall.Slice(top, Cell, Bed, 0.3f, Clear, 40), p => Assert.InRange(p.Z, Bed, Bed + 0.004f));
    }

    [Fact]
    public void TheHullIsTautAcrossAGap()
    {
        Assert.Equal(new[] { 1, 1, 1, 0.5f, 0 }, ClothFall.Hull([0, 0, 1, 0.5f, 0]));
    }

    [Fact]
    public void ARelativeShapesNormalLandsOnTheOneWanted()
    {
        var r = ClothFall.RelativeNormal((0, 0, 1), (0.6f, 0, 0.8f));
        float x = r.X, z = 1 + r.Z, l = MathF.Sqrt(x * x + z * z);
        Assert.Equal(0.6f, x / l, 4);
        Assert.Equal(0.8f, z / l, 4);
        Assert.Equal(1, MathF.Sqrt(r.X * r.X + r.Y * r.Y + r.Z * r.Z), 4);
    }
}
