using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Lines over people (merged, paced, only the played household's business), alerts, and the first-day guide.</summary>
public class FeedbackTests
{
    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);

    static World Lane()
    {
        var w = Worlds.CreateLane(3);
        Life.Ensure(w);
        foreach (var agent in w.Agents) { agent.Action = null; agent.Channels = null; agent.Queue = new List<QueuedUse>(); }
        w.Society.Groups.Clear();
        w.Visits.Clear();
        Feedback.Take(w, 0);
        return w;
    }

    // ---- lines

    [Fact]
    public void ManySmallNudgesBecomeOneLineWithItsReason()
    {
        var w = Lane();
        SocialModel.Nudge(w, "tess", "mira", ("friendship", 1));
        Assert.Empty(Feedback.Take(w, 1));
        var laugh = Life.Remember(w, P(w, "tess"), "good_talk", "Laughed with Mira", "mira", 0.5, 40);
        SocialModel.NudgeFrom(w, "tess", "mira", laugh, ("friendship", 1), ("trust", 1));
        SocialModel.Nudge(w, "mira", "tess", ("friendship", 3));
        SocialModel.Nudge(w, "tess", "mira", ("friendship", 1));
        Life.Remember(w, P(w, "tess"), "gift", "An unrelated gift", "mira", 0.8, 60);
        var pop = Assert.Single(Feedback.Take(w, 2));
        Assert.Equal(("tess", "bond", "Warmer to Mira", "Laughed with Mira", true, "up"), (pop.AgentId, pop.Kind, pop.Text, pop.Note, pop.Good, pop.Sound));
        Assert.Empty(Feedback.Take(w, 10));
        SocialModel.Nudge(w, "tess", "mira", ("friendship", -4), ("resentment", 6));
        var worse = Assert.Single(Feedback.Take(w, 20));
        Assert.Equal(("Hurt by Mira", false, "down"), (worse.Text, worse.Good, worse.Sound));
        // The reason is one that fits: the good talk does not explain the hurt.
        Assert.DoesNotContain("Laughed", worse.Note);
    }

    [Fact]
    public void WhatHappensTogetherIsSaidTogetherAndTheWeightiestLeads()
    {
        var w = Lane();
        var mira = P(w, "mira");
        Feedback.Want(w, mira, "Cook something good");
        Skills.Practice(mira, "cooking", 30);
        Feedback.Skill(w, mira, "cooking");
        var pop = Assert.Single(Feedback.Take(w, 1));
        Assert.Equal("skill", pop.Kind);
        Assert.Equal("Cook something good", pop.Note);
        Assert.Empty(Feedback.Take(w, 60));
    }

    [Fact]
    public void LinesArePacedPerPersonAndOverall()
    {
        var w = Lane();
        var shown = new List<(double At, Pop Pop)>();
        // Three people of a full house with something new every tenth of a second for a minute.
        P(w, "nia").HouseholdId = P(w, "tess").HouseholdId = "ash";
        for (var t = 0; t < 600; t++)
        {
            foreach (var id in new[] { "mira", "jonah", "nia", "tess" }) Feedback.Want(w, P(w, id), $"Thing {t}");
            foreach (var pop in Feedback.Take(w, t / 10.0)) shown.Add((t / 10.0, pop));
        }
        Assert.NotEmpty(shown);
        foreach (var mine in shown.GroupBy((s) => s.Pop.AgentId))
            Assert.All(mine.Zip(mine.Skip(1)), (pair) => Assert.True(pair.Second.At - pair.First.At >= Feedback.PER_PERSON - 1e-9));
        Assert.All(shown.GroupBy((s) => s.At), (at) => Assert.True(at.Count() <= Feedback.AT_ONCE));
        var moments = shown.Select((s) => s.At).Distinct().ToList();
        Assert.All(moments.Zip(moments.Skip(1)), (pair) => Assert.True(pair.Second - pair.First >= Feedback.BETWEEN - 1e-9));
        Assert.True(shown.Count <= 4 * (60 / Feedback.PER_PERSON + 1));
    }

    [Fact]
    public void OnlyThePlayedHouseholdAndThoseTheyDealWithAreShown()
    {
        var w = Lane();
        SocialModel.Nudge(w, "tess", "nia", ("friendship", 20));
        Feedback.Want(w, P(w, "nia"), "Have some fun");
        Feedback.Skill(w, P(w, "adele"), "cooking");
        Assert.Empty(Feedback.Take(w, 1));
        SocialModel.Nudge(w, "tess", "jonah", ("friendship", 20));
        Assert.Equal("tess", Assert.Single(Feedback.Take(w, 5)).AgentId);
        // Another household is played: it is their business now, and what waited is dropped.
        Feedback.Want(w, P(w, "mira"), "Have some fun");
        foreach (var agent in w.Agents) agent.Role = agent.Id == "nia" ? "player" : "resident";
        Assert.Empty(Feedback.Take(w, 10));
        Feedback.Want(w, P(w, "nia"), "Have some fun");
        Assert.Equal("nia", Assert.Single(Feedback.Take(w, 15)).AgentId);
    }

    [Fact]
    public void MarksAreToldFromThePurseOnceWithWhereTheyCameFrom()
    {
        var w = Lane();
        var jonah = P(w, "jonah");
        Link.CreditWage(w, jonah, 5, "bakery", "x", 3600);
        Link.CreditWage(w, jonah, 5, "bakery", "x", 3600);
        var pop = Assert.Single(Feedback.Take(w, 1));
        Assert.Equal(("jonah", "money", "+10 marks", true, "coin"), (pop.AgentId, pop.Kind, pop.Text, pop.Good, pop.Sound));
        Assert.StartsWith("From the", pop.Note);
        Link.SpendPurse(w, P(w, "mira"), 6, "ash-house", "host");
        var spent = Assert.Single(Feedback.Take(w, 5));
        Assert.Equal(("mira", "−6 marks", "Food for the guests"), (spent.AgentId, spent.Text, spent.Note));
        // A goal's gift is told by the goal, not again by the purse.
        Link.DepositWage(w, jonah, 12);
        Feedback.Money(w, "jonah", 12, "Cook 4 meals");
        Assert.Equal("+12 marks", Assert.Single(Feedback.Take(w, 9)).Text);
        Assert.Empty(Feedback.Take(w, 20));
    }

    [Fact]
    public void AMoodSwingIsSaidWithItsCauseAndNotEveryWobble()
    {
        var w = Lane();
        var mira = P(w, "mira");
        mira.Life!.Feeling = new Emotion { Name = "content", Strength = 0.3 };
        mira.Life.Mood = 2;
        Feedback.Take(w, 1);
        mira.Life.Mood = 7;
        mira.Life.Feeling = new Emotion { Name = "cheerful", Strength = 0.3 };
        Assert.DoesNotContain(Feedback.Take(w, 5), (p) => p.AgentId == "mira");
        mira.Life.Mood = -14;
        mira.Life.Feeling = new Emotion { Name = "sad", Strength = 0.6 };
        mira.Life.Shown = new List<Moodlet> { new() { Label = "Well rested", Value = 3 }, new() { Label = "Turned away", Value = -12 } };
        var pop = Assert.Single(Feedback.Take(w, 60), (p) => p.AgentId == "mira");
        Assert.Equal(("mood", "Sad", "Turned away", false), (pop.Kind, pop.Text, pop.Note, pop.Good));
    }

    [Fact]
    public void FeedbackLeavesTheSimAsItIs()
    {
        var a = Worlds.CreateLane(9);
        var b = Worlds.CreateLane(9);
        for (var i = 0; i < 8; i++)
        {
            SimLoop.Simulate(a, 20);
            SimLoop.Simulate(b, 20);
            Feedback.Take(b, i * 20);
            Attention.For(b);
        }
        Assert.Equal(SaveFormat.SaveWorld(a, "x"), SaveFormat.SaveWorld(b, "x"));
    }

    // ---- alerts

    [Fact]
    public void AlertsComeAndGoWithTheTrouble()
    {
        var w = Lane();
        w.Clock.Minute = 9 * 60;
        Assert.Empty(Attention.For(w));
        P(w, "jonah").Needs.Hunger = 5;
        P(w, "nia").Needs.Hunger = 5;
        var hungry = Assert.Single(Attention.For(w));
        Assert.Equal(("hunger:jonah", "Jonah is starving", true), (hungry.Id, hungry.Text, hungry.Urgent));
        Assert.Equal(P(w, "jonah").X, hungry.X);
        P(w, "jonah").Needs.Hunger = 60;
        Assert.Empty(Attention.For(w));
        w.Visits.Add(new Visit { GuestId = "tess", HostHouseholdId = "ash", Since = Life.Now(w) });
        // Not until they are there.
        Assert.Empty(Attention.For(w));
        P(w, "tess").X = P(w, "mira").X;
        P(w, "tess").Z = P(w, "mira").Z;
        w.Visits.Add(new Visit { GuestId = "hugo", HostHouseholdId = "birch", Since = Life.Now(w) });
        Assert.Equal("Tess is at the door", Assert.Single(Attention.For(w)).Text);
        w.Clock.Minute += Attention.AT_DOOR + 1;
        Assert.Empty(Attention.For(w));
    }

    [Fact]
    public void RentThatCannotBePaidIsSaidTheEveningBeforeAndWhenItIsOwed()
    {
        var w = Lane();
        var home = w.Economy.Households.First((h) => h.Id == "ash");
        Assert.True(home.WeeklyRentMarks > 0);
        Assert.True(Link.SpendPurse(w, P(w, "mira"), home.Marks - 1, "ash-house", "test"));
        var due = w.Economy.RentPeriodSimSeconds;
        w.Economy = w.Economy with { ClockSimSeconds = due - 12 * 3600 };
        Assert.Empty(Attention.For(w));
        w.Economy = w.Economy with { ClockSimSeconds = due - 3 * 3600 };
        Assert.Contains("due tonight", Assert.Single(Attention.For(w)).Text);
        w.Economy = Hearth.Core.Economy.Simulate.Advance(w.Economy, new List<Hearth.Core.Economy.Presence>(), 4 * 3600);
        var owed = Assert.Single(Attention.For(w));
        Assert.Contains("unpaid", owed.Text);
        Assert.True(owed.Urgent);
    }

    // ---- the guide

    [Fact]
    public void GuideStepsAreDoneByDoingThemInAnyOrder()
    {
        var w = Lane();
        Assert.False(Guide.Showing(w));
        // Not begun: doing things starts nothing.
        Assert.False(Guide.Do(w, "look"));
        Guide.Begin(w);
        Assert.InRange(Guide.STEPS.Length, 5, 8);
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        jonah.X = mira.X + 1.5;
        jonah.Z = mira.Z;
        // Talking alone is not picking a topic; picking one is.
        Actions.OfferSocial(w, mira, "jonah", "chat");
        Assert.DoesNotContain("talk", w.Life!.Guide!.Done);
        Actions.OfferSocial(w, mira, "jonah", "topic:small_talk");
        Assert.Contains("talk", w.Life.Guide.Done);
        // A resident's doings are not the player's.
        var chair = w.Objects.First((o) => o.ChunkId == "birch-house" && ObjectActions.FixtureOf(o) == "bed");
        Actions.QueueUse(w, P(w, "adele"), chair.Id, "nap");
        Assert.DoesNotContain("use", w.Life.Guide.Done);
        Assert.True(Actions.QueueUse(w, mira, w.Objects.First((o) => o.ChunkId == "ash-house" && ObjectActions.FixtureOf(o) == "bed").Id, "nap").Ok);
        Assert.Contains("use", w.Life.Guide.Done);
        foreach (var step in new[] { "build", "needs", "look", "goal", "homes" }) Assert.True(Guide.Do(w, step));
        Assert.False(Guide.Do(w, "goal"));
        Assert.False(Guide.Do(w, "nonsense"));
        Assert.True(Guide.Showing(w));
        Assert.True(Guide.Do(w, "pace"));
        // All done: gone, and nothing brings it back.
        Assert.False(Guide.Showing(w));
        Assert.False(Guide.Do(w, "look"));
        SimLoop.Simulate(w, 40);
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
        SimLoop.Simulate(again, 40);
        Assert.False(Guide.Showing(again));
    }

    [Fact]
    public void ADismissedGuideStaysAway()
    {
        var w = Lane();
        Guide.Begin(w);
        Guide.Do(w, "look");
        Guide.Dismiss(w);
        Assert.False(Guide.Showing(w));
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
        SimLoop.Simulate(again, 40);
        Assert.False(Guide.Showing(again));
        Assert.False(Guide.Do(again, "use"));
    }
}
