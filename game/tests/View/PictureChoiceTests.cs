using System;
using System.Linq;
using Hearth.Core.View;
using Xunit;

namespace Hearth.Core.Tests.View;

public class PictureChoiceTests
{
    static double[] Costs(double ms) => Enumerable.Repeat(ms, PictureChoice.Frames).ToArray();

    [Theory]
    [InlineData(3, PictureChoice.High)]
    [InlineData(12, PictureChoice.Medium)]
    [InlineData(17, PictureChoice.Medium)]
    [InlineData(40, PictureChoice.Low)]
    public void TheCardsOwnTimeDecides(double ms, int expected) => Assert.Equal(expected, PictureChoice.Of(Costs(ms), 60, strong: false));

    [Fact]
    public void AStallOrTwoDoesNotTipIt()
    {
        var costs = Costs(3);
        (costs[4], costs[20]) = (180, 95);
        Assert.Equal(PictureChoice.High, PictureChoice.Of(costs, 60, strong: true));
    }

    [Fact]
    public void ACardThatCannotSayIsTakenByItsKind()
    {
        Assert.Equal(PictureChoice.Low, PictureChoice.Of(Costs(0), 60, strong: false));
        Assert.Equal(PictureChoice.Medium, PictureChoice.Of(Array.Empty<double>(), 60, strong: true));
    }

    [Fact]
    public void ASlowerScreenAsksLess() => Assert.Equal(PictureChoice.High, PictureChoice.Of(Costs(10), 30, strong: false));
}

public class PictureTrialTests
{
    static readonly PictureChoice.Trial Then = new("GTX 1050 Ti", 1920, 1080, false);

    [Fact]
    public void TheSameMachineIsNotTriedAgainAndThePlayersChoiceNeverIs()
    {
        Assert.False(PictureChoice.Again(Then, Then));
        // (A window dragged a little larger; a laptop unplugged after it was tried on mains.)
        Assert.False(PictureChoice.Again(Then, Then with { Width = 2000, Height = 1200 }));
        Assert.False(PictureChoice.Again(Then, Then with { Battery = true }));
        Assert.False(PictureChoice.Again(null, Then with { Card = "Another" }));
    }

    [Fact]
    public void AnotherCardSizeOrPowerIsTriedAgain()
    {
        Assert.True(PictureChoice.Again(Then, Then with { Card = "RTX 5070" }));
        Assert.True(PictureChoice.Again(Then, Then with { Width = 3840, Height = 2160 }));
        Assert.True(PictureChoice.Again(Then with { Battery = true }, Then));
        // (A stamp of a window says nothing.)
        Assert.False(PictureChoice.Again(Then, Then with { Width = 200, Height = 100 }));
    }

    [Theory]
    [InlineData(true, 1280, 720, true)]
    [InlineData(false, 1280, 720, false)]
    [InlineData(true, 64, 64, false)]
    public void AWindowNobodySeesIsNotTimed(bool seen, int width, int height, bool fair) => Assert.Equal(fair, PictureChoice.Fair(seen, width, height));
}
