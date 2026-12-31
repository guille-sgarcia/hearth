using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Where the lane's stories and its crimes meet: who may be in one, what is said when one of them is killed or locked in, and what is never said.</summary>
[Collection("Walk field")]
public class CrimeAndStoriesTests
{
    static StoryState S(World w) => w.Life!.Story!;
    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static double Marks(World w, string id) => w.Economy.Households.Single((one) => one.Id == P(w, id).HouseholdId).Marks;

    public static IEnumerable<object[]> Kinds() => Situations.ALL.Select((def) => new object[] { def.Id });
    public static IEnumerable<object[]> Shared() => Kinds().Where((row) => { var w = SituationsTests.Set((string)row[0], out var me); return Director.Start(w, (string)row[0], me) && S(w).Open[0].Other is { } other && Grown.Is(P(w, other)); });

    /// <summary>Killed at home, and nobody knows.</summary>
    static Case Kill(World w, string who, string doer)
    {
        var target = P(w, who);
        var item = Crime.Happened(w, "killing", target.HomeChunkId, target.X, target.Z, 0, who, doer);
        Aftermath.Killed(w, Crime.StateOf(w), item, target, Life.Now(w));
        return item;
    }

    static void Lock(World w, string who, string victim)
    {
        var item = Crime.Happened(w, "attempt", P(w, victim).HomeChunkId, 26, -17, 0, victim, who);
        item.State = "solved";
        Crime.StateOf(w).Custody.Add(new Custody { Id = "u900", Who = who, CaseId = item.Id, State = "jail", From = Life.Now(w), Until = Life.Now(w) + 9 * 1440, Jailed = Life.Now(w), Days = 9 });
        Assert.True(Law.Kept(w, who));
    }

    static List<string> Said(World w) => w.Life!.Log.Select((row) => row.Text).Concat(S(w).Past.SelectMany((row) => new[] { row.Line, row.Came ?? "" })).Concat(Actions.TakeNotices(w)).ToList();
    static string Somebody(World w, params string?[] not) => w.Agents.First((a) => Grown.Is(a) && a.Role != "player" && !not.Contains(a.Id)).Id;

    [Theory]
    [MemberData(nameof(Shared))]
    public void OfSomebodyKilledNothingIsSaidUntilTheyAreFound(string kind)
    {
        var w = SituationsTests.Set(kind, out var me);
        Assert.True(Director.Start(w, kind, me));
        var ask = S(w).Open[0];
        var name = Life.First(P(w, ask.Other!));
        var before = Said(w);
        Actions.TakeNotices(w);
        var item = Kill(w, ask.Other!, Somebody(w, me, ask.Other, ask.Third));
        // Hours of it, over a save, and past the time there was to answer.
        for (var i = 0; i < 40; i++)
        {
            w.Clock.Minute += 1;
            Director.Tick(w, i % 30 == 0);
        }
        w = Copy(w);
        S(w).Open[0].Until = Life.Now(w) - 1;
        Director.Tick(w, true);
        Assert.Null(Director.Waiting(w));
        Assert.DoesNotContain(Said(w).Except(before), (line) => line.Contains(name) && (line.Contains("left the lane") || line.Contains("died") || line.Contains("killed")));
        Assert.Empty(S(w).Past);
        // Found: then it is said, once, and truly.
        Aftermath.Alarm(w, Crime.CaseOf(w, item.Id)!, P(w, me), Life.Now(w));
        w.Clock.Minute += 1;
        Director.Tick(w, false);
        Assert.Empty(S(w).Open);
        Assert.Contains($"{name} was killed with something still open between them and", Assert.Single(S(w).Past).Line);
        Director.Tick(w, true);
        Assert.Single(S(w).Past);
    }

    [Theory]
    [InlineData("birthday", "gift")]
    [InlineData("good_news", "flowers")]
    public void WhatWasBoughtForSomebodyKilledGoesBackOnceTheyAreFound(string kind, string choice)
    {
        var w = SituationsTests.Set(kind, out var me);
        Assert.True(Director.Start(w, kind, me));
        var (other, had) = (S(w).Open[0].Other!, Marks(w, me));
        Assert.True(Director.Answer(w, S(w).Open[0].Id, choice).Ok);
        S(w).Errands[0].From = Life.Now(w);
        var paid = had - Marks(w, me);
        Assert.True(paid > 0);
        var item = Kill(w, other, Somebody(w, me, other));
        Director.Tick(w, false);
        // Not a word, no marks back yet, and nobody stands about waiting for them.
        Assert.Single(S(w).Errands);
        Assert.False(Errands.Holds(w, P(w, me)));
        var now = Marks(w, me);
        Aftermath.Alarm(w, item, P(w, me), Life.Now(w));
        Director.Tick(w, false);
        Assert.Empty(S(w).Errands);
        Assert.Equal(now + paid, Marks(w, me));
        Assert.Contains("was killed", S(w).Past.Single().Came);
        Assert.Contains("went back to the shop", S(w).Past.Single().Came);
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void AnOpenSituationEndsWithAWordWhenOneOfThemIsLockedIn(string kind)
    {
        var w = SituationsTests.Set(kind, out var me);
        Assert.True(Director.Start(w, kind, me));
        var ask = S(w).Open[0];
        var name = Life.First(P(w, ask.Other!));
        Lock(w, ask.Other!, Somebody(w, me, ask.Other, ask.Third));
        Director.Tick(w, false);
        Assert.Empty(S(w).Open);
        Assert.Contains($"{name} is locked in at the station", Assert.Single(S(w).Past).Line);
    }

    /// <summary>Whoever it would be about is locked in, or out on a dark errand: it is about somebody else, or it does not come up.</summary>
    [Theory]
    [MemberData(nameof(Shared))]
    public void NobodyLockedInOrOutOnAPlanIsPutInASituation(string kind)
    {
        foreach (var how in new[] { "cell", "plan" })
        {
            var w = SituationsTests.Set(kind, out var me);
            var first = Copy(w);
            Assert.True(Director.Start(first, kind, me));
            var (other, third) = (S(first).Open[0].Other!, S(first).Open[0].Third);
            foreach (var who in new[] { other, third, me }.Where((id) => id != null).Distinct())
            {
                var one = Copy(w);
                Assert.True(Grown.Is(P(one, who!)));
                var victim = Somebody(one, me, other, third);
                if (how == "cell") Lock(one, who!, victim);
                else Crime.StateOf(one).Plans.Add(new Plan { Id = "p900", Who = who!, Target = victim, State = "moment", Since = Life.Now(one) });
                if (!Director.Start(one, kind, me)) continue;
                Assert.NotEqual(me, who);
                Assert.DoesNotContain(who, new[] { S(one).Open[0].Other, S(one).Open[0].Third });
            }
        }
    }

    [Fact]
    public void WhatWeighsOnSomebodyIsNotReadOutWhenOnlyTheyKnowIt()
    {
        var w = SituationsTests.Set("hard_time", out var me);
        Assert.True(Director.Start(w, "hard_time", me));
        var other = S(w).Open[0].Other!;
        S(w).Open.Clear();
        foreach (var agent in w.Agents) agent.Life!.Moodlets.Clear();
        foreach (var (id, label) in new[] { ("dark:guilt", "What I did will not leave me"), ("dark:thoughts", "Dark thoughts about Hugo"), ("dark:hush", "Paying Nia to keep quiet"), ("dark:told", "What Maren told me"), ("dark:grudge", "Hugo and I"), ("dark:sign", "Somebody means me harm"), ("dark:word", "The police had a word with me") })
        {
            Life.AddMoodlet(w, P(w, other), id, label, -12, "sad", 2880);
            Assert.False(Director.Start(w, "hard_time", me), $"\"{label}\" was put on a card");
        }
        // What everybody knows may be asked after, and it is that which is said.
        Life.AddMoodlet(w, P(w, other), "dark:shock", "I was the one who found Hugo", -8, "sad", 2880);
        Assert.True(Director.Start(w, "hard_time", me));
        Assert.Contains("I was the one who found Hugo", Director.Waiting(w)!.Cause);
    }
}
