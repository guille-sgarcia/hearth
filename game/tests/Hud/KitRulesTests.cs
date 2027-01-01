using System;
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

    [Theory]
    [InlineData(true, 1f, 0, 1.32f)]
    [InlineData(true, 1f, 5, 0f)]
    [InlineData(false, 0.4f, 0, 0.5f)]
    [InlineData(false, 0.4f, 4, 0f)]
    [InlineData(false, 0.8f, 0, 0f)]
    [InlineData(false, 0f, 0, 0f)]
    public void AShelfPictureIsTakenAgainUntilThePieceFillsIt(bool cut, float reach, int tries, float by) =>
        Assert.Equal(by, KitRules.Retake(cut, reach, tries), 3);

    [Fact]
    public void AnEmptyPanelHasNowhereForTheKeyboard() => Assert.Equal(-1, KitRules.StillThere([], "a", 0));

    [Theory]
    [InlineData("Everyday", "Everyday clothes")]
    [InlineData("Sleepwear", "Sleepwear")]
    [InlineData("Swim", "Swimwear")]
    [InlineData("Going out", "Clothes for going out")]
    public void WhatTheyHaveOnReadsAsWords(string outfit, string words) => Assert.Equal(words, KitRules.Wearing(outfit));

    [Theory]
    [InlineData(2.5, 0, 1)]
    [InlineData(2.5, 2, 0.5)]
    [InlineData(2.5, 3, 0)]
    [InlineData(6, 4, 1)]
    public void AStepIsFullHalfOrEmpty(double done, int step, double full) => Assert.Equal(full, KitRules.Pip(done, step));

    [Theory]
    [InlineData("", "Level 1: Better baskets", "Level 1: Better baskets")]
    [InlineData("Better baskets", "Level 3: Herbs grow back", "Level 3: Herbs grow back")]
    [InlineData("No more shocks. Every mend holds", "", "Every mend holds")]
    [InlineData("Every mend holds", "", "Every mend holds")]
    [InlineData("", "", "")]
    public void ASkillSaysWhatComesNext(string now, string next, string line) => Assert.Equal(line, KitRules.SkillLine(now, next));

    [Fact]
    public void ANumberNeverStandsAloneOnALine()
    {
        // (Ten to a letter.)
        static float Wide(string text) => text.Length * 10;
        Assert.Equal(new[] { "The purse", "holds only 40" }, KitRules.Lines("The purse holds only 40", 200, Wide));
        var lines = KitRules.Lines("Meals from it come out better, with less mess. The purse holds 40", 260, Wide);
        Assert.Equal(3, lines.Count);
        Assert.Equal("The purse holds 40", lines[^1]);
        Assert.All(lines, (l) => Assert.True(Wide(l) <= 260));
        Assert.Empty(KitRules.Lines("", 260, Wide));
    }

    [Fact]
    public void ALineOverSomeoneKeepsOffTheNextOnesHead()
    {
        // Jonah's line with a very long name, and Mira's head beside him.
        var line = new ChoiceRing.Box(540, 417, 602, 61);
        ChoiceRing.Box[] heads = [new(905, 440, 80, 80)];
        var by = KitRules.OffHeads(line, (0, 0), heads, (_) => true)!.Value;
        Assert.False(heads[0].Meets(line.Moved(by.X, by.Y)));
        Assert.Equal(0, by.Y);
        // It stays where it went.
        Assert.Equal(by, KitRules.OffHeads(line, by, heads, (_) => true));
        // With no room at the sides it goes over the head; with none at all it is not shown.
        Assert.Equal((0f, -44f), KitRules.OffHeads(line, (0, 0), heads, (at) => at.X == 540));
        Assert.Null(KitRules.OffHeads(line, (0, 0), heads, (_) => false));
    }

    [Fact]
    public void ALineWithoutAPlaceWaitsUntilItWasSeen()
    {
        Assert.True(KitRules.Waits(false, 0, 0));
        Assert.True(KitRules.Waits(false, 0.2, 3));
        Assert.False(KitRules.Waits(true, 0, 3));
        // Seen already: its time runs on behind whoever passes. Old news is not kept.
        Assert.False(KitRules.Waits(false, 1, 0));
        Assert.False(KitRules.Waits(false, 0, 7));
    }

    [Fact]
    public void ALineInNobodysWayStaysInTheMiddle() =>
        Assert.Equal((0f, 0f), KitRules.OffHeads(new(100, 100, 300, 44), (0, 0), [new(200, 150, 60, 60)], (_) => true));

    [Fact]
    public void AQuestionGivesWayToAnOpenPanel()
    {
        // As at 1100 by 620: the card in the middle stood 24 units into People.
        var card = new ChoiceRing.Box(490, 84, 460, 300);
        var room = new ChoiceRing.Box(22, 20, 1396, 772);
        ChoiceRing.Box people = new(913, 174, 520, 536), guide = new(8, 6, 420, 259), head = new(690, 320, 50, 66);
        Assert.Equal((453f, 84f), KitRules.Seat(card, room, [people, guide]));
        var at = KitRules.Seat(card, room, [people, guide, head])!.Value;
        var there = (card with { X = at.X, Y = at.Y }).Grown(-0.5f);
        foreach (var k in new[] { people, guide, head }) Assert.False(k.Meets(there));
    }

    [Fact]
    public void AQuestionAsksForLessWhereThereIsNoRoomForAll()
    {
        var card = new ChoiceRing.Box(100, 0, 100, 100);
        var room = new ChoiceRing.Box(0, 0, 300, 100);
        ChoiceRing.Box panel = new(150, 0, 150, 100), face = new(20, 20, 40, 40);
        Assert.Equal((50f, 0f), KitRules.Seat(card, room, [panel, face], [panel]));
        Assert.Null(KitRules.Seat(card, room, [room]));
        Assert.Equal((100f, 0f), KitRules.Seat(card, room, [face]));
    }

    [Theory]
    // Every window the game is made for, in the interface's own units: 1100x620, 1280x720, 1366x768, 1600x900, 1920x1080, and 200 % at 1920x1080.
    [InlineData(1440, 811)]
    [InlineData(1524, 857)]
    [InlineData(1626, 914)]
    [InlineData(1905, 1071)]
    [InlineData(1920, 1080)]
    [InlineData(1440, 810)]
    public void QuestionsThatDoNotWaitAreAllInSightBesideAnOpenPanel(float wide, float high)
    {
        ChoiceRing.Box Air(float x, float y, float w, float h) => new ChoiceRing.Box(x, y, w, h).Grown(14);
        var room = new ChoiceRing.Box(22, 20, wide - 44, high - 40);
        // The person, the clock, the row of panels, the house bar, the board of the workplace; and the guide. A panel as high as there is room, right or left.
        ChoiceRing.Box who = Air(22, high - 264, 476, 244), clock = Air(wide / 2 - 200, high - 152, 400, 132), bar = Air(wide - 502, high - 96, 480, 76),
            top = Air(wide - 462, 20, 440, 78), guide = Air(22, 20, 392, 230);
        foreach (var panel in new[] { Air(wide - 514, 112, 492, high - 224), Air(22, 24, 492, high - 232) })
            // As they are, and with the largest letters.
            foreach (var (asked, work) in new[] { (165f, 300f), (165f, 440f), (230f, 380f), (290f, 440f) })
            {
                ChoiceRing.Box housemate = new(wide - 452, 112, 430, asked), boss = new((wide - 460) / 2, 84, 460, work);
                ChoiceRing.Box[] stands = [who, clock, bar, top, panel];
                var at = KitRules.QuestionSeats([housemate, boss], room, [.. stands, guide], stands);
                Assert.NotNull(at);
                var one = housemate with { X = at[0].X, Y = at[0].Y };
                var other = boss with { X = at[1].X, Y = at[1].Y };
                Assert.False(one.Meets(other), $"{one} on {other}");
                foreach (var card in new[] { one, other })
                {
                    Assert.True(new ChoiceRing.Box(0, 0, wide, high).Holds(card), $"{card} out of the window");
                    Assert.False(card.Grown(-0.5f).Meets(who));
                    Assert.False(card.Grown(-0.5f).Meets(clock));
                    Assert.False(card.Grown(-0.5f).Meets(panel), $"{card} behind {panel}");
                }
            }
    }

    [Fact]
    public void AQuestionThatCanStayDoesNotMoveForAnother()
    {
        var room = new ChoiceRing.Box(0, 0, 1000, 500);
        ChoiceRing.Box one = new(800, 0, 200, 100), other = new(400, 0, 200, 100);
        Assert.Equal([(800f, 0f), (400f, 0f)], KitRules.Seats([one, other], room, (IReadOnlyList<ChoiceRing.Box>[])[[]]));
        Assert.Null(KitRules.Seats([one, other], new(0, 0, 250, 120), (IReadOnlyList<ChoiceRing.Box>[])[[]]));
    }

    [Theory]
    // In reach first; then the nearest; again: the next, and round; one who has gone: from the first.
    [InlineData("rug", null, "rug")]
    [InlineData("rug", "rug", "person:a")]
    [InlineData("rug", "person:b", "rug")]
    [InlineData("person:b", "person:b", "person:a")]
    [InlineData("", null, "person:a")]
    [InlineData("", "gone", "person:a")]
    public void TheRingOpensOverWhatIsNearest(string reach, string? open, string next) =>
        Assert.Equal(next, KitRules.NextTarget(reach, ["person:a", "person:b"], open));

    [Fact]
    public void WithNobodyNearNoRingOpens()
    {
        Assert.Equal("", KitRules.NextTarget("", [], null));
        Assert.Equal(("RB", "E"), (KitRules.ReachCap(true, "E"), KitRules.ReachCap(false, "E")));
    }

    [Theory]
    // It fits; the largest text, made smaller; so long that only the least is left (15 px at 1280x720).
    [InlineData(23, 124f, 23)]
    [InlineData(30, 157.5f, 24)]
    [InlineData(30, 400f, 18)]
    public void AMoodWordFitsItsGround(int size, float wide, int letters)
    {
        Assert.Equal(letters, KitRules.Letters(size, wide, 14, 132));
        if (letters > 18) Assert.True((wide - 14) * letters / size + 14 <= 132);
    }

    [Fact]
    public void WhatIsGreyedOutCanBeReadAtNight()
    {
        // The foot of a greyed pill (#dbe6ef at 0.82) on a panel at its darkest, 0.69 grey.
        const string night = "#d3dce4";
        Assert.Equal(21, KitRules.Contrast("#000000", "#ffffff"), 1);
        Assert.True(KitRules.Contrast(KitRules.OFF_INK, night) >= 4.5);
        Assert.True(KitRules.Contrast("#5b7086", night) < 4.5);
        // The reason on a greyed card: Kit.Soft (#35506a) with a tenth of the ground.
        int Kept(int ink, int ground) => (int)Math.Round(ink * KitRules.OFF_CARD + ground * (1 - KitRules.OFF_CARD));
        var soft = $"#{Kept(0x35, 0xd3):x2}{Kept(0x50, 0xdc):x2}{Kept(0x6a, 0xe4):x2}";
        Assert.True(KitRules.Contrast(soft, night) >= 4.5);
    }

    [Theory]
    [InlineData(300, 100, 860, 300)]
    [InlineData(2000, 100, 860, 760)]
    [InlineData(2000, 840, 860, 60)]
    [InlineData(16, 840, 860, 16)]
    public void AListIsAsHighAsWhatIsInItWhileThereIsRoom(float inside, float around, float most, float high) =>
        Assert.Equal(high, KitRules.ScrollHigh(inside, around, most));
}
