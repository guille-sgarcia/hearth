using System;
using Hearth.Anim;
using Xunit;

namespace Hearth.Core.Tests.Anim;

public class HairFallTests
{
    const float Column = 0.08f;

    [Fact]
    public void HangingFreeItGoesDownAndALittleToItsOwnSide()
    {
        var back = HairFall.Way((0.05f, -0.1f, -0.1f), (0, 0, -1), 0.05f, false, Column, 1);
        var front = HairFall.Way((0.05f, -0.1f, 0.1f), (0, 0, 1), 0.05f, true, Column, 1);
        Assert.True(back.Y < -0.5f && back.Z < 0 && back.X == 0);
        Assert.True(front.Y < -0.5f && front.Z > 0 && front.X == 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void OnTheShouldersSlopeItNeverSlidesOutward(int side)
    {
        // The top of a shoulder: up and out to its side.
        var skin = (side * 0.6f, 0.8f, 0f);
        foreach (bool front in new[] { true, false })
        {
            var way = HairFall.Way((side * 0.07f, -0.12f, 0), skin, 0, front, Column, 1);
            Assert.True(way.X * side <= 0, "outward");
            Assert.True(front ? way.Z > 0.5f : way.Z < -0.5f, "over the top to its own side");
            Assert.Equal(0, HairFall.Lift(skin, front).X);
        }
    }

    [Fact]
    public void DownTheBackItFollowsTheSkin()
    {
        var way = HairFall.Way((0.03f, -0.2f, -0.12f), (0, 0.2f, -0.98f), 0, false, Column, 1);
        Assert.True(way.Y < -0.9f);
        // Along the surface: nothing into it or off it.
        Assert.Equal(0, way.Y * 0.2f + way.Z * -0.98f, 2);
    }

    [Fact]
    public void OutsideItsColumnItIsBroughtIn()
    {
        Assert.True(HairFall.Way((0.12f, -0.1f, -0.1f), (0, 0, -1), 0.05f, false, Column, 1).X < 0);
        Assert.True(HairFall.Way((-0.12f, -0.1f, -0.1f), (0, 0, -1), 0.05f, false, Column, 1).X > 0);
    }

    [Fact]
    public void BesideTheNeckItIsLiftedSideways()
    {
        var lift = HairFall.Lift((0.99f, 0.05f, 0.1f), false);
        Assert.Equal(0.99f, lift.X, 3);
        var over = HairFall.Lift((0.6f, 0.8f, 0), false);
        Assert.Equal(1, MathF.Sqrt(over.X * over.X + over.Y * over.Y + over.Z * over.Z), 3);
    }
}
