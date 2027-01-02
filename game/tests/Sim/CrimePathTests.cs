using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>The path (core/Sim/Crime/Plots): steps on different days that people truly go and do, being seen, being talked round, giving up; and the one it is meant for.</summary>
public class CrimePathTests
{
    readonly ITestOutputHelper output;
    public CrimePathTests(ITestOutputHelper output) => this.output = output;

    internal const string DOER = "maren", TARGET = "hugo";
    static Agent P(World world, string id) => CrimeSample.P(world, id);

    /// <summary>Maren and Hugo are deep in it: a feud of three weeks and a nature for it.</summary>
    internal static World Bad(string dark = "everyone", double seed = 7, params string[] nature)
    {
        var world = CrimeMotiveTests.Lane(dark, seed);
        CrimeMotiveTests.Nature(world, DOER, nature.Length > 0 ? nature : new[] { "grudge-holder", "hot-headed" });
        CrimeMotiveTests.Feud(world, DOER, TARGET, 21);
        Hold(world, 90);
        return world;
    }

    internal static void Hold(World world, double heat)
    {
        var state = Crime.StateOf(world);
        var grudge = Brooding.GrudgeOf(world, DOER, TARGET);
        if (grudge == null) state.Grudges.Add(grudge = new Grudge { Who = DOER, Target = TARGET, Kind = "feud", Text = "Hugo and I have been enemies for 21 days", Since = Life.Now(world), Eased = Life.Now(world) });
        grudge.Heat = heat;
    }

    internal static Plan Begin(World world)
    {
        var (plan, why) = Plots.Begin(world, P(world, DOER), P(world, TARGET));
        Assert.True(plan != null, why);
        return plan!;
    }

    internal static void Play(World world, double days, Func<bool>? until = null, Action<World>? each = null, double step = 1)
    {
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(world) + days * 1440;
        while (Life.Now(world) < end && until?.Invoke() != true) { SimLoop.Simulate(world, step); each?.Invoke(world); }
    }

    internal static void MakePlayer(World world, string id)
    {
        foreach (var agent in world.Agents) agent.Role = agent.Id == id ? "player" : "resident";
    }

    [Fact]
    public void AResidentTakesTheStepsOnDifferentDaysAndLeavesOnlyWhatIsReal()
    {
        var done = 0;
        foreach (var seed in new[] { 7.0, 11, 19 })
        {
            var world = Bad(seed: seed);
            var plan = Begin(world);
            var stood = new Dictionary<string, HashSet<string>>();
            var counted = 0.0;
            Play(world, 16, () => plan.State != "planning", (w) =>
            {
                Hold(w, 90);
                plan.Doubt = Math.Min(plan.Doubt, 40);
                // (Each minute that was counted, as it is counted: in between they may turn aside from somebody, and come back.)
                if (plan.Errand is not { Stood: > 0 } errand) counted = 0;
                else if (errand.Stood > counted)
                {
                    counted = errand.Stood;
                    var who = P(w, DOER);
                    Assert.True(Math.Abs(who.X - errand.X) + Math.Abs(who.Z - errand.Z) < 6, $"{errand.For}: at {who.X:0},{who.Z:0}, not {errand.X:0},{errand.Z:0}");
                    if (!stood.TryGetValue(errand.For, out var places)) stood[errand.For] = places = new();
                    places.Add(Trail.PlaceOf(who));
                }
            }, step: 0.1);
            output.WriteLine($"{seed}: {plan.State} {plan.End} tries {plan.Tries} way {plan.Way} " + string.Join(", ", plan.Steps.Select((step) => $"{step.Id} {step.State} {step.At / 1440:0.0}")) + $"; seen by {string.Join(" ", plan.Notices.Select((row) => row.Who + ":" + row.Step))}");
            if (plan.State != "ready") continue;
            done++;
            var days = plan.Steps.Where((step) => step.At != null).Select((step) => Math.Floor(step.At!.Value / 1440)).ToList();
            Assert.Equal(days.Count, days.Distinct().Count());
            Assert.Contains("cinder-street", stood["habits"]);
            foreach (var clue in world.Life!.Crime!.Clues)
            {
                Assert.Equal(plan.Id, clue.PlanId);
                Assert.Equal(DOER, clue.Points);
                Assert.Contains(clue.Source, new[] { "sale", "step", "sight" });
                if (clue.Kind == "bought") Assert.NotNull(plan.Steps.Single((step) => step.Id == "thing").At);
                if (clue.Kind == "seen") Assert.Contains(plan.Notices, (row) => row.Who == clue.Holder);
            }
        }
        Assert.True(done >= 2, "most get as far as being ready when nothing talks them out of it");
    }

    [Fact]
    public void WhoMayBeginAndWhoNever()
    {
        var world = Bad();
        var (maren, hugo) = (P(world, DOER), P(world, TARGET));
        Assert.Null(Plots.MayBegin(world, maren, hugo));
        // Too little of it.
        Hold(world, 30);
        Assert.NotNull(Plots.MayBegin(world, maren, hugo));
        Hold(world, 90);
        // It is not in them.
        CrimeMotiveTests.Nature(world, DOER, "forgiving", "hot-headed");
        Assert.NotNull(Plots.MayBegin(world, maren, hugo));
        CrimeMotiveTests.Nature(world, DOER, "grudge-holder", "hot-headed");
        // A child, on either side.
        foreach (var who in new[] { maren, hugo })
        {
            var (years, stage) = (who.AgeYears, who.Life!.Stage);
            (who.AgeYears, who.Life.Stage) = (17, "teen");
            Assert.NotNull(Plots.MayBegin(world, maren, hugo));
            (who.AgeYears, who.Life.Stage) = (years, stage);
        }
        // Somebody who is all a child has.
        var child = P(world, "ren");
        Life.Relocate(world, child, hugo.HouseholdId);
        (child.AgeYears, child.Life!.Stage) = (8, "child");
        Assert.Contains("child", Plots.MayBegin(world, maren, hugo));
        Life.Relocate(world, P(world, "adele"), hugo.HouseholdId);
        Assert.Null(Plots.MayBegin(world, maren, hugo));
        // Only one at a time, and only where the setting allows it.
        Begin(world);
        Assert.NotNull(Plots.MayBegin(world, maren, hugo));
        var mine = Bad("mine");
        Assert.NotNull(Plots.MayBegin(mine, P(mine, DOER), P(mine, TARGET)));
        MakePlayer(mine, DOER);
        Assert.Null(Plots.MayBegin(mine, P(mine, DOER), P(mine, TARGET)));
        var off = Bad("off");
        MakePlayer(off, DOER);
        Assert.NotNull(Plots.MayBegin(off, P(off, DOER), P(off, TARGET)));
        Assert.Empty(PlotCards.Thoughts(off, P(off, DOER)));
    }

    [Fact]
    public void WithOnlyMeNoResidentEverBegins()
    {
        var world = Bad("mine");
        for (var i = 0; i < 60; i++) { world.Clock.Day += 1; Plots.Turn(world, Crime.StateOf(world), Life.Now(world)); }
        Assert.Empty(world.Life!.Crime!.Plans);
    }

    [Fact]
    public void AFriendWhoNoticesTalksThemRound()
    {
        var world = Bad();
        var plan = Begin(world);
        var friend = SocialModel.Feelings(world, "nia", DOER);
        (friend.Friendship, friend.Closeness, friend.Resentment) = (90, 80, 0);
        SocialModel.Feelings(world, "nia", TARGET).Friendship = 10;
        plan.Notices.Add(new PlanNotice { Who = "nia", Step = "habits", At = Life.Now(world) });
        Plots.Step(world, Crime.StateOf(world), Life.Now(world));
        Assert.Contains(P(world, "nia").Life!.Wants, (want) => want.Kind == "talk" && want.Target == DOER);
        var before = plan.Doubt;
        // (One good talk a day.)
        for (var i = 0; i < 6 && plan.State != "over"; i++)
        {
            if (i > 0) world.Clock.Day += 1;
            world.Clock.Minute += 5;
            Life.Remember(world, P(world, DOER), "confided", "Talked properly with Nia", "nia", 0.6, 52);
            Plots.Step(world, Crime.StateOf(world), Life.Now(world));
            if (i == 0) Assert.InRange(plan.Doubt, before + 25, before + 60);
        }
        Assert.Equal(("over", "talked"), (plan.State, plan.End));
        Assert.True(Brooding.GrudgeOf(world, DOER, TARGET)!.Heat < 40);
        Assert.Equal("Friends would not leave them alone with it", plan.Because);
        Assert.Empty(world.Life!.Crime!.Clues);
    }

    [Fact]
    public void WhoIsFondOfTheOtherWarnsThem()
    {
        var world = Bad();
        var plan = Begin(world);
        SocialModel.Feelings(world, "nia", TARGET).Friendship = 90;
        SocialModel.Feelings(world, "nia", DOER).Friendship = 5;
        plan.Notices.Add(new PlanNotice { Who = "nia", Step = "habits", At = Life.Now(world) });
        Plots.Step(world, Crime.StateOf(world), Life.Now(world));
        var sign = Assert.Single(Danger.SignsOf(world, TARGET));
        Assert.Equal(("warned", "nia", DOER), (sign.Kind, sign.By, sign.About));
    }

    [Fact]
    public void ThePlayerPlansStepByStepAndCanLetItGo()
    {
        var world = Bad("mine");
        MakePlayer(world, DOER);
        world.Life!.Crime!.Grudges.Clear();
        var me = P(world, DOER);
        Assert.Equal(TARGET, Assert.Single(PlotCards.Thoughts(world, me)).Target);
        Begin(world);
        var card = PlotCards.Of(world, me)!;
        Assert.Equal(4, card.Steps.Count);
        Assert.All(card.Choices.Where((choice) => choice.Step != "drop"), (choice) => Assert.NotNull(choice.Not));
        Assert.Null(card.Choices.Single((choice) => choice.Step == "drop").Not);
        var risk = card.Risk;
        foreach (var (step, way) in new[] { ("habits", (string?)null), ("way", "candlestick"), ("alibi", null) })
        {
            world.Clock.Day += 1;
            world.Clock.Minute = 18 * 60;
            (me.Needs.Hunger, me.Needs.Energy) = (80, 80);
            var home = Commute.HomeDoor(me);
            Actions.CancelAction(world, me);
            (me.X, me.Z, me.Story) = (home.X, home.Z, 0);
            Assert.Null(PlotCards.Do(world, me, step, way));
            Assert.True(PlotCards.Of(world, me)!.Doing);
            Play(world, 0.5, () => PlotCards.Of(world, me)?.Doing != true);
            Assert.True(Plots.PlanOf(world, DOER) is { } now && Plots.Done(now, step), $"{step} {me.X:0.0},{me.Z:0.0} {me.Action?.Type} {System.Text.Json.JsonSerializer.Serialize(world.Life.Crime.Plans.Last())}");
            Assert.NotNull(PlotCards.Do(world, me, "alibi"));
        }
        card = PlotCards.Of(world, me)!;
        Assert.True(card.Risk < risk, "thinking it through makes it safer");
        Assert.Contains(card.Why, (row) => row.Worse);
        Assert.True(Plots.Drop(world, me));
        Assert.Null(PlotCards.Of(world, me));
        Assert.Empty(world.Life.Crime.Clues);
    }

    [Fact]
    public void StepsThatCannotBeDoneSayWhy()
    {
        var world = Bad("mine");
        MakePlayer(world, DOER);
        var me = P(world, DOER);
        var plan = Begin(world);
        Assert.Contains("Not before", PlotCards.Do(world, me, "habits"));
        plan.Next = 0;
        Assert.Contains("way", PlotCards.Do(world, me, "thing"));
        plan.Way = "cup";
        world.Clock.Minute = 22 * 60;
        Assert.Contains("shut", PlotCards.Do(world, me, "thing"));
        Assert.Equal("Which way?", PlotCards.Do(world, me, "way", "nonsense"));
    }

    // ---- the one it is meant for

    [Fact]
    public void WhoeverIsMeantCanLockUpTellThePoliceOrMakePeace()
    {
        var world = Bad();
        MakePlayer(world, TARGET);
        var plan = Begin(world);
        Assert.Empty(Danger.Cards(world));
        Assert.Null(Danger.TellPolice(world, P(world, TARGET)));
        Danger.Give(world, plan, "watched", "Maren stood across the way for a good while, watching the house", null);
        var card = Assert.Single(Danger.Cards(world));
        Assert.Equal(new[] { "lock", "company", "peace", "police" }, card.Out.Select((way) => way.Id));
        Danger.Lock(world, P(world, TARGET).HouseholdId);
        Assert.True(Danger.Locked(world, P(world, TARGET).HouseholdId));
        // The police: a case, with what was truly seen; and a word with her, which weighs.
        var item = Danger.TellPolice(world, P(world, TARGET))!;
        Assert.Same(item, Danger.TellPolice(world, P(world, TARGET)));
        Assert.Equal(("threat", "open"), (item.Kind, item.State));
        Assert.DoesNotContain("Maren", Crime.File(world, item.Id)!.Title);
        Assert.Single(Detecting.Ask(world, item.Id, TARGET, Crime.TOWN, "saw", "calm", 1).Statement!.Clues);
        var doubt = plan.Doubt;
        Assert.True(Danger.Word(world, item.Id, DOER, Crime.TOWN));
        Assert.True(plan.Doubt > doubt + 30);
        // An apology works on her at the next look.
        doubt = plan.Doubt;
        world.Clock.Minute += 30;
        Life.Remember(world, P(world, TARGET), "apologized", "Said sorry to Maren", DOER, 0.2, 30);
        Life.Remember(world, P(world, DOER), "kind", "Hugo apologized", TARGET, 0.45, 45);
        Plots.Step(world, Crime.StateOf(world), Life.Now(world));
        Assert.True(plan.State == "over" || plan.Doubt > doubt + 30);
    }

    [Fact]
    public void APlanHalfwayThroughIsTheSameAfterSaving()
    {
        var world = Bad();
        var plan = Begin(world);
        Play(world, 12, () => plan.Errand is { Stood: > 2 }, (w) => { Hold(w, 90); plan.Doubt = Math.Min(plan.Doubt, 40); });
        Assert.NotNull(plan.Errand);
        var text = SaveFormat.SaveWorld(world, "x");
        var back = SaveFormat.LoadWorld(text);
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(back, "x")));
        Play(world, 0.5);
        Play(back, 0.5);
        Assert.Equal(plan.Steps.Select((step) => step.State), back.Life!.Crime!.Plans[0].Steps.Select((step) => step.State));
    }
}
