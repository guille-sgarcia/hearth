using System.Collections.Generic;
using System.Linq;
using Xunit;
using Hearth.Hud.Cloth;

namespace Hearth.Core.Tests.Hud;

public class KitRulesTests
{
    static readonly string[] IDS = { "hunger", "energy", "fun", "hygiene", "social", "comfort", "purpose" };

    static List<(string, double)> Needs(params double[] values) => IDS.Zip(values).Select((n) => (n.First, n.Second)).ToList();

    [Fact]
    public void ANeedIsLowUnderTwentyFiveUntilThirty()
    {
        Assert.False(KitRules.IsLow(25, false));
        Assert.True(KitRules.IsLow(24.9, false));
        Assert.True(KitRules.IsLow(29.9, true));
        Assert.False(KitRules.IsLow(30, true));
    }

    [Fact]
    public void TheFourLowestStandInTheirUsualOrder()
    {
        Assert.Equal(new[] { "hunger", "fun", "social", "purpose" }, KitRules.Row(Needs(40, 90, 20, 80, 30, 70, 10), []));
        Assert.Equal(new[] { "hunger", "energy", "fun", "hygiene" }, KitRules.Row(Needs(50, 50, 50, 50, 50, 50, 50), []));
        Assert.Equal(new[] { "hunger" }, KitRules.Row([("hunger", 80)], []));
    }

    [Fact]
    public void ANeedGivesUpItsPlaceOnlyToOneWellBelowIt()
    {
        string[] before = ["hunger", "energy", "fun", "hygiene"];
        Assert.Equal(before, KitRules.Row(Needs(50, 50, 50, 50, 46, 90, 90), before));
        Assert.Equal(new[] { "hunger", "energy", "fun", "social" }, KitRules.Row(Needs(50, 50, 50, 50.5, 44, 90, 90), before));
    }

    [Theory]
    [InlineData("brother", "Close friend", "Eating", "brother · eating")]
    [InlineData("", "Close friend", "Free", "close friend")]
    [InlineData("", "", "Watch TV", "not met yet · watch TV")]
    [InlineData("", "Rivals", "TV with Ren", "rivals · TV with Ren")]
    public void WhoIsUnderThePointerInAFewWords(string kin, string stage, string doing, string said) => Assert.Equal(said, KitRules.About(kin, stage, doing));
}
