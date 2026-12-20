using System;
using Hearth.Anim;
using Xunit;

public class LieSolveTests
{
    [Fact]
    public void ALegLowersUntilItsHeelMeetsTheMattress()
    {
        // A straight leg 0.85 long hinged at the hip 0.1 above the mattress: the heel's height is
        // 0.1 - 0.85 sin(x); it rests where that is zero.
        float x = LieSolve.Root(a => 0.1f - 0.85f * MathF.Sin(a), -0.6f, 0.6f);
        Assert.Equal(MathF.Asin(0.1f / 0.85f), x, 4);
        // Falling or rising gaps alike.
        Assert.Equal(0.25f, LieSolve.Root(a => 0.25f - a, -1, 1), 4);
        Assert.Equal(-0.5f, LieSolve.Root(a => a + 0.5f, -1, 1), 4);
    }

    [Fact]
    public void ALegThatCannotReachStopsWhereItComesClosest()
    {
        Assert.Equal(0.6f, LieSolve.Root(a => 1 - a, -0.6f, 0.6f));
        Assert.Equal(-0.6f, LieSolve.Root(a => 2 + a, -0.6f, 0.6f));
    }
}
