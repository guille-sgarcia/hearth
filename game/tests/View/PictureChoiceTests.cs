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
