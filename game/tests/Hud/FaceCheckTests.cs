using System;
using Hearth.Hud.Glass;
using Xunit;

namespace Hearth.Core.Tests.Hud;

/// <summary>What may go in a hoop: a head and shoulders, never an eye, a wall or nothing.</summary>
public class FaceCheckTests
{
    const int Side = 96;

    /// <summary>A head on shoulders, <paramref name="zoom"/> times as large as it should be, its hair starting at <paramref name="top"/>.</summary>
    static byte[] Drawn(double top = 0.14, double zoom = 1, bool flat = false)
    {
        var rgba = new byte[Side * Side * 4];
        for (var y = 0; y < Side; y++)
            for (var x = 0; x < Side; x++)
            {
                var (u, v) = (((x + 0.5) / Side - 0.5) / zoom, ((y + 0.5) / Side - top) / zoom);
                var head = Math.Pow(u / 0.24, 2) + Math.Pow((v - 0.32) / 0.32, 2) < 1;
                var body = v > 0.62 && Math.Abs(u) < 0.36;
                if (!head && !body) continue;
                var at = (y * Side + x) * 4;
                var light = (byte)(flat ? 120 : body ? 60 : v < 0.15 ? 90 : 200);
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (light, light, light, 255);
            }
        return rgba;
    }

    static byte[] Filled(Func<int, byte> light)
    {
        var rgba = new byte[Side * Side * 4];
        for (var i = 0; i < Side * Side; i++) (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (light(i), light(i), light(i), 255);
        return rgba;
    }

    [Fact]
    public void AHeadAndShouldersIsAFace() => Assert.Null(FaceCheck.Fault(Drawn(), Side));

    [Theory]
    [InlineData(0.11)]
    [InlineData(0.17)]
    public void ALittleOffIsStillOne(double top) => Assert.Null(FaceCheck.Fault(Drawn(top), Side));

    [Fact]
    public void WhatTheHoopsMustNeverShow()
    {
        Assert.Equal("nobody in it", FaceCheck.Fault(new byte[Side * Side * 4], Side));
        // An eye, close to: the head is larger than the picture.
        Assert.Contains("too close", FaceCheck.Fault(Drawn(-0.6, 4), Side));
        // A wall.
        Assert.NotNull(FaceCheck.Fault(Filled((_) => 110), Side));
        Assert.NotNull(FaceCheck.Fault(Filled((i) => (byte)(i * 7)), Side));
        // Small and low, or cut off at the top.
        Assert.NotNull(FaceCheck.Fault(Drawn(0.4), Side));
        Assert.NotNull(FaceCheck.Fault(Drawn(-0.1), Side));
        Assert.NotNull(FaceCheck.Fault(Drawn(0.14, 0.4), Side));
        // Somebody the card had not painted yet.
        Assert.Equal("it is all one colour", FaceCheck.Fault(Drawn(flat: true), Side));
    }
}
