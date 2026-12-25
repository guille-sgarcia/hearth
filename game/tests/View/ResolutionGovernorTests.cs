using System;
using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

public class ResolutionGovernorTests
{
    /// <summary>Runs a machine whose frame costs a fixed part and a part for the pixels; returns how often the scale moved.</summary>
    static int Run(ResolutionGovernor g, double seconds, Func<double, double> cost)
    {
        var moves = 0;
        for (double t = 0; t < seconds;)
        {
            var ms = cost(g.Scale);
            var frame = Math.Max(ms / 1000, 1 / 60.0);
            if (g.Frame(ms, frame)) moves++;
            t += frame;
        }
        return moves;
    }

    [Fact]
    public void AFastMachineKeepsTheFullPicture()
    {
        var g = new ResolutionGovernor(60);
        Assert.Equal(0, Run(g, 60, (_) => 6));
        Assert.Equal(1, g.Scale);
    }

    [Fact]
    public void ASlowMachineComesDownUntilItFitsAndStaysThere()
    {
        var g = new ResolutionGovernor(60);
        double Cost(double s) => 4 + 20 * s * s;
        Run(g, 10, Cost);
        Assert.InRange(Cost(g.Scale), 0, 1000 / 60.0);
        Assert.InRange(g.Scale, ResolutionGovernor.Lowest, 0.8);
        Assert.Equal(0, Run(g, 120, Cost));
    }

    [Fact]
    public void ItGoesBackUpWhenTheSceneGetsLighter()
    {
        var g = new ResolutionGovernor(60);
        Run(g, 10, (s) => 4 + 20 * s * s);
        Run(g, 60, (s) => 2 + 6 * s * s);
        Assert.Equal(1, g.Scale, 6);
    }

    [Fact]
    public void ItNeverGoesBelowTheFloorAndIgnoresStalls()
    {
        var g = new ResolutionGovernor(60);
        Run(g, 30, (_) => 200);
        Assert.Equal(ResolutionGovernor.Lowest, g.Scale, 6);
        var h = new ResolutionGovernor(60);
        for (var i = 0; i < 100; i++) Assert.False(h.Frame(900, 0.9));
        Assert.Equal(1, h.Scale);
    }
}
