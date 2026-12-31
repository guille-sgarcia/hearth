using System.Collections.Generic;
using System.Linq;
using Xunit;
using Hearth.Hud.Glass;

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
    [InlineData("", "", "Watch TV", "not met yet · watching TV")]
    [InlineData("", "", "Get a snack", "not met yet · getting a snack")]
    [InlineData("", "", "Ride home", "not met yet · riding home")]
    [InlineData("", "", "At school", "not met yet · at school")]
    [InlineData("", "Rivals", "TV with Ren", "rivals · TV with Ren")]
    public void WhoIsUnderThePointerInAFewWords(string kin, string stage, string doing, string said) => Assert.Equal(said, KitRules.About(kin, stage, doing));

    [Theory]
    [InlineData("hunger", "Hunger", 55, "", "", "Hunger 55 · press to eat")]
    [InlineData("hunger", "Hunger", 55, "work", "", "Hunger 55 · eats after work")]
    [InlineData("hunger", "Hunger", 55, "work", "listed", "Hunger 55 · eats after work")]
    [InlineData("hygiene", "Hygiene", 30, "school", "", "Hygiene 30 · washes after school")]
    [InlineData("energy", "Energy", 12, "", "listed", "Energy 12 · on the list")]
    [InlineData("fun", "Fun", 41, "", "now", "Fun 41 · seeing to it now")]
    [InlineData("social", "Company", 96, "", "", "Company 96")]
    public void ANeedsHintSaysWhatAPressDoes(string id, string label, double value, string bound, string seen, string said) =>
        Assert.Equal(said, KitRules.NeedTip(id, label, value, bound, seen));

    [Fact]
    public void MiddlingShowsBeforeLow()
    {
        Assert.True(KitRules.IsMiddling(39, false));
        Assert.False(KitRules.IsMiddling(40, false));
        Assert.True(KitRules.IsMiddling(43, true));
        Assert.Equal("Leave work and eat now", KitRules.LeaveNow("hunger", "work"));
    }

    [Theory]
    [InlineData("energy", "Sleep", false, "Tired · go to bed")]
    [InlineData("energy", "Lounge", false, "Tired · lounge")]
    [InlineData("hunger", "No food here", true, "Hungry · no food here")]
    public void APillOverTheWaySaysWhatIsWrongAndWhatToDo(string need, string verb, bool missing, string said) =>
        Assert.Equal(said, KitRules.Plea(need, verb, missing));

    [Theory]
    [InlineData("Brother", "Brother", "Chat", true, "Your brother · talking with you")]
    [InlineData("", "Close friend", "Read", false, "Close friend · reading")]
    [InlineData("", "Stranger", "", false, "Stranger")]
    [InlineData("", "Stranger", "Free", false, "Stranger")]
    public void UnderANameStandsWhoTheyAreAndWhatTheyDo(string kin, string stage, string doing, bool withYou, string said) =>
        Assert.Equal(said, KitRules.Beside(kin, stage, doing, withYou));

    [Theory]
    [InlineData(428.9, "Work at 08:00", "Leave by 07:08")]
    [InlineData(429, "Late for work: leave now", "It starts at 08:00")]
    [InlineData(470, "Late for work: leave now", "It starts at 08:00")]
    public void TheWorkReminderSaysWhenTheyAreLate(double minute, string title, string words) =>
        Assert.Equal((title, words), KitRules.Work("Work at 08:00, leave by 07:08", minute));

    [Theory]
    // It says the same and stands elsewhere; the nearest of several alike; gone: what is in its place, or the last.
    [InlineData("b", 0, 1)]
    [InlineData("x", 4, 3)]
    [InlineData("x", 0, 2)]
    [InlineData("gone", 1, 1)]
    [InlineData("gone", 9, 3)]
    public void AnewMadePanelGivesTheKeyboardBack(string said, int place, int at) =>
        Assert.Equal(at, KitRules.StillThere(["a", "b", "x", "x"], said, place));

    [Theory]
    [InlineData(new[] { 120f, 90f, 160f }, true)]
    [InlineData(new[] { 40f, 90f, 160f }, true)]
    [InlineData(new[] { 120f, 90f, 260f }, false)]
    [InlineData(new[] { 30f, 40f, 50f }, false)]
    [InlineData(new float[0], false)]
    public void TheGuideFoldsOnlyWhereThatFreesSomeone(float[] heights, bool folds) => Assert.Equal(folds, KitRules.InTheWay(heights, 60, 240));

    [Fact]
    public void AnEmptyPanelHasNowhereForTheKeyboard() => Assert.Equal(-1, KitRules.StillThere([], "a", 0));

    [Theory]
    [InlineData("Everyday", "Everyday clothes")]
    [InlineData("Sleepwear", "Sleepwear")]
    [InlineData("Swim", "Swimwear")]
    [InlineData("Going out", "Clothes for going out")]
    public void WhatTheyHaveOnReadsAsWords(string outfit, string words) => Assert.Equal(words, KitRules.Wearing(outfit));
}
