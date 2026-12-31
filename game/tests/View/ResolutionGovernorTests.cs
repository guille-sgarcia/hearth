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

    static int Feed(ResolutionGovernor g, double seconds, Func<double, (double gpu, double wall)> sample)
    {
        int moves = 0;
        for (double t = 0; t < seconds;)
        {
            var (gpu, wall) = sample(g.Scale);
            if (g.Frame(gpu, wall / 1000)) moves++;
            t += wall / 1000;
        }
        return moves;
    }

    [Fact]
    public void AshNightCountsTimeOutsideTheCard()
    {
        var g = new ResolutionGovernor(60, .67);
        Assert.Equal(1, Feed(g, 60, s => s > .6 ? (15.29, 19.42) : (13.27, 17.53)));
        Assert.Equal(.6, g.Scale);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void WaitingForRefreshIsFreeButMissingRefreshIsNot(int rate)
    {
        var g = new ResolutionGovernor(rate, .67);
        double slot = 1000.0 / rate;
        Feed(g, 60, s => (slot * .25 * s * s, slot));
        Assert.Equal(1, g.Scale);
        Assert.Equal(1, Feed(g, 60, s => (slot * .9 * s * s, s == 1 ? slot * 2 : slot)));
        Assert.True(g.Scale < 1);
    }

    [Fact]
    public void AProcessorLimitRestoresTheExactPresetAndStaysThere()
    {
        var g = new ResolutionGovernor(60, .67);
        Assert.Equal(2, Feed(g, 300, s => (15 * s * s, 22)));
        Assert.Equal(.67, g.Scale);
    }

    [Fact]
    public void NoiseAtTheDeadlineDoesNotCauseHunting()
    {
        var g = new ResolutionGovernor(60, .67);
        var random = new Random(42);
        int changes = Feed(g, 300, s => (11.8 + random.NextDouble() - .5, 17 + random.NextDouble() - .5));
        Assert.InRange(changes, 0, 2);
    }

    [Fact]
    public void ALongFrameAloneDoesNotLowerThePicture()
    {
        var g = new ResolutionGovernor(60);
        Feed(g, .65, _ => (12, 1000.0 / 60));
        Assert.False(g.Frame(99, .1));
        Assert.Equal(0, Feed(g, 5, _ => (12, 1000.0 / 60)));
        Assert.Equal(1, g.Scale);
    }

    static ResolutionGovernor Blocked()
    {
        var g = new ResolutionGovernor(60, .67);
        Assert.Equal(2, Feed(g, 10, s => (12 * s * s / (.67 * .67), 1000.0 / 30)));
        return g;
    }

    [Fact]
    public void ABlockedVsyncedSceneCanGetCheaper()
    {
        var g = Blocked();
        Feed(g, 30, _ => (4, 1000.0 / 60));
        Assert.Equal(1, g.Scale);
    }

    [Fact]
    public void ABlockedVsyncedSceneCanBecomeGpuLimited()
    {
        var g = Blocked();
        Assert.Equal(1, Feed(g, 30, s => s > .6 ? (14.5, 1000.0 / 30) : (12, 1000.0 / 60)));
        Assert.Equal(.6, g.Scale);
    }

    [Fact]
    public void TenMinutesOfMissedRefreshDoNotRepeatTheFailedTrial()
    {
        var g = Blocked();
        Assert.Equal(0, Feed(g, 600, _ => (12, 1000.0 / 30)));
    }

    [Fact]
    public void ADoubleRefreshWaitFadesInTimeToRecoverWithinThirtySeconds()
    {
        var g = new ResolutionGovernor(60, .67);
        Feed(g, 5, s => s > .6 ? (15, 1000.0 / 30) : (12, 1000.0 / 60));
        Assert.Equal(.6, g.Scale);
        Feed(g, 30, _ => (4, 1000.0 / 60));
        Assert.Equal(1, g.Scale);
    }

    [Fact]
    public void OverlappingWorkHoldsAshNightAndRecoversOnALighterStreet()
    {
        var g = new ResolutionGovernor(60, .67);
        static (double, double) Overlap(double gpu, double cpu) => (gpu, Math.Max(gpu, cpu) + .4);
        // The same card that missed at 19.42 ms with serial presentation meets the deadline here.
        Assert.Equal(0, Feed(g, 60, _ => Overlap(15.29, 4.2)));
        Assert.Equal(.67, g.Scale);
        Assert.Equal(3, Feed(g, 30, s => Overlap(8 * s * s, 11)));
        Assert.Equal(1, g.Scale);
    }

    [Fact]
    public void StreetWaitsForTwoQuietSecondsBeforeClimbingButCanDropWhileLoading()
    {
        var g = new ResolutionGovernor(60, .67);
        for (int i = 0; i < 360; i++) Assert.False(g.Frame(9.29, 1.0 / 60, loading: true));
        for (int i = 0; i < 119; i++) Assert.False(g.Frame(9.29, 1.0 / 60));
        for (int i = 0; i < 60; i++) g.Frame(9.29, 1.0 / 60);
        Assert.Equal(.8, g.Scale);
        for (int i = 0; i < 75; i++) g.Frame(15.29, .01942, loading: true);
        Assert.True(g.Scale < .8);
    }
}
