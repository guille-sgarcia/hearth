using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Where the lane's stories and its crimes meet: who may be in one, what is said when one of them is killed or locked in, and what is never said.</summary>
[Collection("Walk field")]
public class CrimeAndStoriesTests
{
    readonly ITestOutputHelper output;
    public CrimeAndStoriesTests(ITestOutputHelper output) => this.output = output;

    static StoryState S(World w) => w.Life!.Story!;
    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static double Marks(World w, string id) => w.Economy.Households.Single((one) => one.Id == P(w, id).HouseholdId).Marks;

    public static IEnumerable<object[]> Kinds() => Situations.ALL.Where((def) => !def.Called).Select((def) => new object[] { def.Id });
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
        Crime.StateOf(w).Custody.Add(new Custody { Id = Crime.CustodyId(w), Who = who, CaseId = item.Id, State = "jail", From = Life.Now(w), Until = Life.Now(w) + 9 * 1440, Jailed = Life.Now(w), Days = 9 });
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
                if (!Grown.Is(P(one, who!))) continue;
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
        foreach (var (id, label) in new[] { ("dark:guilt", "What I did will not leave me"), ("dark:thoughts", "Dark thoughts about Hugo"), ("dark:hush", "Paying Nia to keep quiet"), ("dark:told", "What Maren told me"), ("dark:relief", "It is behind me"), ("dark:friend", "Nia asked what is eating me"), ("dark:word", "The police had a word with me") })
        {
            Life.AddMoodlet(w, P(w, other), id, label, -12, "sad", 2880);
            Assert.False(Director.Start(w, "hard_time", me), $"\"{label}\" was put on a card");
        }
        // What everybody knows may be asked after, and it is that which is said.
        Life.AddMoodlet(w, P(w, other), "dark:shock", "I was the one who found Hugo", -8, "sad", 2880);
        Assert.True(Director.Start(w, "hard_time", me));
        Assert.Contains("I was the one who found Hugo", Director.Waiting(w)!.Cause);
    }

    /// <summary>
    /// Weeks of a lane with a real enmity in it, played by itself: the plan, the deed, the finding, a cell, and the stories going on all the while.
    /// Whoever is in a story is there for it, each minute; and nobody is said to be gone or dead before they are found.
    /// </summary>
    [Theory]
    [InlineData(7)]
    [InlineData(11)]
    [InlineData(19)]
    public void WeeksOfBothTogether(double seed)
    {
        const string DOER = CrimePathTests.DOER, TARGET = CrimePathTests.TARGET;
        var world = CrimePathTests.Bad(seed: seed);
        var plan = CrimePathTests.Begin(world);
        var name = Life.First(P(world, TARGET));
        var (stories, open, killed, dark, locked, arrested, minutes) = (0, 0, false, 0, 0, false, 0);
        double? deed = null;
        var log = new HashSet<LifeEvent>(ReferenceEqualityComparer.Instance);
        CrimePathTests.Play(world, 32, null, (w) =>
        {
            minutes++;
            if (plan.State is "planning" or "ready") { CrimePathTests.Hold(w, 90); plan.Doubt = Math.Min(plan.Doubt, 40); }
            var state = S(w);
            var bodies = w.Life!.Crime!.Bodies;
            if (bodies.Count > 0) (killed, dark, deed) = (true, dark + 1, deed ?? Life.Now(w));
            if (w.Life.Crime.Custody.Exists((row) => row.State is "held" or "jail")) locked++;
            foreach (var row in w.Life.Log.Where((row) => log.Add(row)))
                if (bodies.Exists((body) => body.Who == TARGET)) Assert.False(row.Text.Contains(name) && (row.Text.Contains("left the lane") || row.Text.Contains("died") || row.Text.Contains("killed")), row.Text);
            open += state.Open.Count;
            foreach (var row in state.Open)
                foreach (var id in new[] { row.Me, row.Other, row.Third }) if (id != null && !Director.Unfound(w, row.Me, row.Other, row.Third)) Assert.True(w.Agents.Exists((a) => a.Id == id) && !Law.Kept(w, id), $"{row.Kind} is open with {id}, who is not to be had");
            foreach (var row in state.Errands)
                if (!Director.Unfound(w, row.Me, row.Other, row.Third)) Assert.DoesNotContain(new[] { row.Me, row.Other, row.Third }, (id) => id != null && Law.Kept(w, id));
            // (The one who did it is taken in, if the lane has not got to it in a week.)
            if (deed is { } at && !arrested && Life.Now(w) - at > 7 * 1440)
            {
                arrested = true;
                if (w.Agents.Exists((a) => a.Id == DOER) && !Law.Kept(w, DOER) && w.Life.Crime.Cases.Find((item) => item.Victim == TARGET && Crime.IsDark(item.Kind)) is { State: "open" or "cold" } item)
                {
                    Crime.Leave(w, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.9, Text = "I saw it", Place = item.Place, Points = DOER, Holder = "nia", Spot = item.Place + "/ground", Source = "test" });
                    w.Life.Crime.Custody.Add(new Custody { Id = Crime.CustodyId(w), Who = DOER, CaseId = item.Id, State = "jail", From = Life.Now(w), Until = Life.Now(w) + 9 * 1440, Jailed = Life.Now(w), Days = 9 });
                }
            }
        });
        stories = S(world).Past.Count;
        output.WriteLine($"seed {seed}: {minutes} steps, {stories} stories, a card open in {open} of them; plan {plan.State} {plan.End}, killed {killed}, unfound for {dark}, somebody locked in for {locked}");
        foreach (var row in S(world).Past.Where((row) => new[] { row.Me, row.Other, row.Third }.Contains(TARGET) || new[] { row.Me, row.Other, row.Third }.Contains(DOER)).TakeLast(12)) output.WriteLine($"  day {row.Day} {row.Kind} [{row.Answer}]: {row.Line} / {row.Came}");
        Assert.True(stories > 8);
        // (An empty list of meals, and the journal's oldest day, are let go of on loading: next does that without any of this.)
        string Text(World w)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(SaveFormat.SaveWorld(w, "x"))!;
            var life = node["world"]!["life"]!.AsObject();
            if (life["meals"] is System.Text.Json.Nodes.JsonArray { Count: 0 }) life.Remove("meals");
            if (life["journal"]?["days"] is System.Text.Json.Nodes.JsonArray days) while (days.Count > 20) days.RemoveAt(0);
            return node.ToJsonString();
        }
        var loaded = Copy(world);
        Assert.Null(Soak.Difference(Text(world), Text(loaded)));
        // And it goes on as the one that was never shut.
        foreach (var one in new[] { world, loaded })
        {
            BuildLife.PublishHousehold(one);
            CrimePathTests.Play(one, 1);
        }
        output.WriteLine($"  a day on: {Soak.Difference(Text(world), Text(loaded)) ?? "the same"}");
    }
}
