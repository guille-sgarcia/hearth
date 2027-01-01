using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>What a reading of 7faa88a5 found: whose say a thing is, cards that are no longer so, and lines that were not true.</summary>
[Collection("Walk field")]
public class RoundSevenTests
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static StoryState S(World w) => w.Life!.Story!;
    static bool Played(World w, string? id) => id != null && w.Agents.FirstOrDefault((a) => a.Id == id) is { } who && LifeGoals.Played(w, who);
    static void Minute(World w, double by = 1, bool half = false) { w.Clock.Minute += by; Director.Tick(w, half); }
    static void Forever(World w) => (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);

    /// <summary>The player goes on to somebody else, as Tab does it.</summary>
    static void Control(World w, string id)
    {
        if (typeof(World).Assembly.GetType("Hearth.Core.Sim.Consent")?.GetMethod("Control") is { } way) { way.Invoke(null, new object[] { w, P(w, id) }); return; }
        foreach (var agent in w.Agents.Where((a) => a.Role == "player")) { agent.Role = "resident"; if (agent.Action?.Type == "go" && agent.Action.Next?.Type == "idle") agent.Action = null; }
        P(w, id).Role = "player";
    }

    static World Card(string kind, out string me, out StoryAsk ask)
    {
        var w = SituationsTests.Set(kind, out me);
        Assert.True(Director.Start(w, kind, me));
        ask = S(w).Open[0];
        return w;
    }

    static StoryView View(World w, StoryAsk ask) => new(w, Situations.Def(ask.Kind)!, P(w, ask.Me), ask.Other == null ? null : P(w, ask.Other), ask.Third == null ? null : P(w, ask.Third), ask.What) { Id = ask.Id, Since = ask.Since, Ref = ask.Ref };
    static string Later(World w, StoryAsk ask, string answer) => View(w, ask).Def.Answer(answer)!.Later!(View(w, ask));

    static void Moves(World w, string who, string to)
    {
        var home = w.Households.Single((one) => one.Id == to);
        foreach (var one in w.Households) one.MemberIds.Remove(who);
        home.MemberIds.Add(who);
        (P(w, who).HouseholdId, P(w, who).HomeChunkId) = (to, home.HomeChunkId);
    }

    static void Fall(World w, string a, string b)
    {
        if (Life.BondOf(w, a, b) is not { } bond)
        {
            var (lo, hi) = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
            w.Life!.Bonds.Add(bond = new PairBond { A = lo, B = hi, Stage = "friend" });
        }
        bond.Feud = "enemies";
        foreach (var (from, to) in new[] { (a, b), (b, a) }) { var row = SocialModel.Feelings(w, from, to); (row.Resentment, row.Friendship) = (90, 0); }
    }

    static string Elsewhere(World w, string who) => w.Households.First((one) => one.Id != P(w, who).HouseholdId && one.MemberIds.Count > 0).Id;

    // ---- 1: whose say it is

    [Fact]
    public void WhatTheyWereToldToDoComesBeforeAnErrandAlsoOnceSomebodyElseIsPlayed()
    {
        var w = Card("hard_time", out var me, out var ask);
        Assert.Equal("mira", me);
        Forever(w);
        // Something to do, and something after it.
        var (first, then) = (w.Objects.First((o) => o.ChunkId == P(w, me).HomeChunkId && ObjectActions.FixtureOf(o) is "sink" or "stove" or "counter"), w.Objects.First((o) => o.ChunkId == P(w, me).HomeChunkId && ObjectActions.FixtureOf(o) is "sofa" or "chair" or "bench" or "table" or "bed"));
        P(w, me).Action = new Hearth.Core.Sim.Action { Type = "use", ObjectId = first.Id, Verb = "work", Clip = "work", Remaining = 90, Stage = "hold", Label = "Cook" };
        P(w, me).Queue = new() { new QueuedUse { ObjectId = then.Id, Verb = "sit", Clip = "sit", Label = "Sit", Hold = 20 } };
        Assert.True(Director.Answer(w, ask.Id, "listen").Ok);
        Control(w, "jonah");
        for (var i = 0; i < 30; i++) Minute(w);
        Assert.Equal("Cook", P(w, me).Action?.Label);
        Assert.Single(P(w, me).Queue!);
        w = Copy(w);
        Minute(w);
        Assert.Equal("Cook", P(w, me).Action?.Label);
        // Done with it, they go.
        (P(w, me).Action, P(w, me).Queue, P(w, me).Channels) = (null, null, null);
        for (var i = 0; i < 15 && P(w, me).Action == null; i++) Minute(w);
        Assert.StartsWith("To see how", P(w, me).Action?.Next?.Label);
    }

    /// <summary>Every neighbour, every situation that could be about the played household: nobody of it is sent for, or made anybody's host.</summary>
    [Fact]
    public void ANeighbourSettlesNothingInTheNameOfThePlayedHousehold()
    {
        var (looked, settled) = (0, 0);
        foreach (var def in Situations.ALL.Where((def) => !def.Called))
        {
            var made = SituationsTests.Set(def.Id, out var me);
            var found = def.Find(new StoryView(made, def, P(made, me), null, null, null))!;
            foreach (var theirs in new[] { found.Other?.Id, found.Third?.Id }.Where((id) => id != null).Distinct())
            {
                if (P(made, theirs!).HouseholdId == P(made, me).HouseholdId) continue;
                for (var day = 0; day < 12; day++)
                {
                    var w = Copy(made);
                    // (The day is a neighbour's mood: it changes what they lean to.)
                    P(w, me).Traits = new Traits { Sociability = day % 4 / 3.0, Diligence = day % 3 / 2.0, Playfulness = day % 2, Neatness = day % 5 / 4.0 };
                    foreach (var agent in w.Agents) agent.Role = "resident";
                    P(w, theirs!).Role = "player";
                    var before = w.Town!.Events.Select((item) => item.Id).ToHashSet();
                    looked++;
                    Director.Raise(w, new StoryView(w, def, P(w, me), found.Other == null ? null : P(w, found.Other.Id), found.Third == null ? null : P(w, found.Third.Id), found.What) { Ref = found.Ref });
                    settled += S(w).Past.Count;
                    Assert.DoesNotContain(w.Town.Events, (item) => !before.Contains(item.Id) && Played(w, item.HostId));
                    Assert.All(S(w).Errands, (row) => Assert.DoesNotContain(row.Who, (id) => Played(w, id)));
                }
            }
        }
        Assert.True(looked > 200 && settled > looked * 0.8, $"{settled} of {looked}");
    }

    [Fact]
    public void SomebodySetToDoNothingIsNotWalkedAcrossTheLane()
    {
        // (An older save, with a neighbour's errand in it that has her in.)
        var w = SituationsTests.Set("own_company", out var host);
        Assert.True(Director.Start(w, "own_company", host));
        Forever(w);
        S(w).Open[0].Other = "mira";
        w.Clock.Minute = 17 * 60;
        Assert.True(Director.Answer(w, S(w).Open[0].Id, "ask").Ok);
        foreach (var agent in w.Agents) agent.Role = agent.Id == "jonah" ? "player" : "resident";
        Assert.True(Autonomy.Set(w, P(w, "mira"), "off"));
        (P(w, "mira").Action, P(w, "mira").Channels) = (null, null);
        for (var i = 0; i < 150; i++) { Minute(w); Assert.Null(P(w, "mira").Action); }
        // And one she was asked about herself she goes to: that is the player's word.
        w = Card("hard_time", out var me, out var ask);
        Assert.True(Autonomy.Set(w, P(w, me), "off"));
        Assert.True(Director.Answer(w, ask.Id, "listen").Ok);
        for (var i = 0; i < 15 && P(w, me).Action == null; i++) Minute(w);
        Assert.StartsWith("To see how", P(w, me).Action?.Next?.Label);
    }

    [Fact]
    public void ACardIsForTheHouseholdItCameTo()
    {
        var w = Card("loan", out var me, out var ask);
        Forever(w);
        var had = w.Economy.Households.Single((one) => one.Id == P(w, "nia").HouseholdId).Marks;
        Control(w, "nia");
        Minute(w);
        Assert.Null(Director.Waiting(w));
        Assert.False(Director.Answer(w, ask.Id, "give").Ok);
        // While it waits it is there when they come back.
        for (var i = 0; i < 30; i++) Minute(w);
        Control(w, "jonah");
        Minute(w);
        Assert.Equal(ask.Id, Director.Waiting(w)?.Id);
        // Away for good, they settle it themselves: and nothing of it that would be the played household's to say.
        Control(w, "nia");
        S(w).Open[0].Until = Life.Now(w) + 60;
        for (var i = 0; i < 70; i++) Minute(w);
        Assert.Empty(S(w).Open);
        Assert.DoesNotContain(Assert.Single(S(w).Past).Answer, new[] { "lend" });
        Assert.True(S(w).NextOwn < 1e9);
        Assert.Equal(had, w.Economy.Households.Single((one) => one.Id == P(w, "nia").HouseholdId).Marks);
    }

    // ---- 2: a sleeping baby

    [Fact]
    public void NobodyIsGotUpForABabyWhoIsAsleepAndOnlyWantsAChange()
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        SimLoop.Simulate(w, 1);
        var home = P(w, "mira").HouseholdId;
        foreach (var agent in w.Agents) agent.Role = agent.HouseholdId == home ? "resident" : agent.Id == "nia" ? "player" : "resident";
        (w.Clock.Day, w.Clock.Minute) = (3, 23 * 60);
        w.Life!.Minute = Math.Floor(Life.Now(w));
        Family.StateOf(w).People.Add(new TreePerson { Id = "wren", Name = "Wren Vale", Frame = "feminine", Parents = new() { "mira", "jonah" } });
        var baby = new Infant { Id = "wren", Name = "Wren Vale", HouseholdId = home, Years = 0.5, Fed = 90, Comfort = 90, Clean = 30, Rest = 40, Asleep = true, CaredAt = Life.Now(w) };
        Family.StateOf(w).Infants.Add(baby);
        Furnish.Cot(w, home);
        foreach (var id in new[] { "mira", "jonah" })
        {
            var bed = w.Objects.First((o) => o.HomeOf(w, home) && ObjectActions.FixtureOf(o) == "bed");
            (P(w, id).X, P(w, id).Z, P(w, id).Channels) = (bed.UseX, bed.UseZ, null);
            P(w, id).Action = new Hearth.Core.Sim.Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 480, Stage = "hold", Label = "Sleep" };
            (P(w, id).Needs.Energy, P(w, id).Needs.Hunger) = (40, 90);
        }
        // Two hours of wanting a change, asleep.
        for (var i = 0; i < 120 && baby.Asleep; i++)
        {
            w.Clock.Minute += 1;
            Care.Tick(w, w.Clock.Minute, 1);
            Assert.DoesNotContain(w.Agents.Where((a) => a.HouseholdId == home), (a) => a.Life!.Moodlets.Any((mood) => mood.Id == "broken-night"));
        }
        Assert.True(baby.Clean < 28);
        Assert.Equal(0, baby.Missed);
        // It wakes in the end, and then somebody does come.
        (baby.Clean, baby.Asleep) = (15, false);
        for (var i = 0; i < 12; i++) { w.Clock.Minute += 1; Care.Tick(w, w.Clock.Minute, 1); }
        Assert.Contains(w.Agents.Where((a) => a.HouseholdId == home), (a) => a.Life!.Moodlets.Any((mood) => mood.Id == "broken-night"));
        Assert.Equal(0, baby.Missed);
    }

    // ---- 3: is it still so?

    [Fact]
    public void APieContestIsNotEnteredWhenItIsOver()
    {
        foreach (var choice in new[] { "enter", "eat" })
        {
            var w = Card("two_cooks", out _, out var ask);
            Forever(w);
            (w.Clock.Day, w.Clock.Minute, ask.Until) = (double.Parse(ask.What!), 16 * 60, 1e9);
            w.Life!.Minute = Math.Floor(Life.Now(w));
            Assert.Null(Director.Waiting(w));
            var (ok, line) = Director.Answer(w, ask.Id, choice);
            Assert.False(ok);
            Assert.Contains("too late", line);
            Assert.DoesNotContain(w.Town!.Events, (item) => item.Title.Contains("pies"));
        }
    }

    /// <summary>Asked when it is shown and when it is answered, whatever the situation: what is not so any more is not there to press.</summary>
    [Fact]
    public void WhatIsNoLongerSoIsNotShownAndClosesWithALine()
    {
        var closed = 0;
        foreach (var def in Situations.ALL.Where((def) => !def.Called))
        {
            var w = Card(def.Id, out _, out var ask);
            Forever(w);
            if (ask.Other != null) Fall(w, ask.Me, ask.Other);
            foreach (var agent in w.Agents) (agent.Needs.Social, agent.Needs.Energy) = (95, 95);
            if (def.Still(View(w, ask))) continue;
            closed++;
            Assert.Null(Director.Waiting(w));
            var (ok, line) = Director.Answer(w, ask.Id, def.Answers[0].Id);
            Assert.False(ok);
            Assert.True(line.Length > 12 && line != "That has passed", $"{def.Id}: {line}");
            Assert.Empty(S(w).Open);
        }
        Assert.True(closed >= 8, $"{closed}");
    }

    [Theory]
    [InlineData("ask")]
    [InlineData("learn")]
    public void HowItWentAtSchoolIsNotSaidBeforeTheBell(string answer)
    {
        for (var seed = 0; seed < 6; seed++)
        {
            var w = Card("answers", out var me, out var ask);
            Forever(w);
            w.Clock.Minute += seed * 7;
            Assert.True(Director.Answer(w, ask.Id, answer).Ok);
            SituationsTests.Until(w, 1, () => S(w).Errands.Count == 0);
            var row = Assert.Single(S(w).Later);
            Assert.True(row.Due % 1440 >= 14.6 * 60, $"{row.Due % 1440}");
            // (And a row from an older save, due in the morning, waits for the bell.)
            var grade = P(w, me).Life!.Youth!.Grade;
            row.Due = Math.Floor(row.Due / 1440) * 1440 + 9.5 * 60;
            (w.Clock.Day, w.Clock.Minute) = (Math.Floor(row.Due / 1440), 10 * 60);
            w.Life!.Minute = Math.Floor(Life.Now(w));
            Director.Tick(w, true);
            Assert.Null(S(w).Past.Single((past) => past.Id == ask.Id).Came);
            Assert.Equal(grade, P(w, me).Life!.Youth!.Grade);
            P(w, me).Life!.Youth!.SchoolDays += 1;
            w.Clock.Minute = 16 * 60;
            for (var i = 0; i < 12 && S(w).Later.Count > 0; i++) { S(w).Later[0].Due = Math.Min(S(w).Later[0].Due, Life.Now(w)); Director.Tick(w, true); w.Clock.Minute += 30; }
            Assert.DoesNotContain("was not at school", S(w).Past.Single((past) => past.Id == ask.Id).Came);
            Assert.NotEqual(grade, P(w, me).Life!.Youth!.Grade);
        }
    }

    [Fact]
    public void WhatComesOfAPartnerIsNotToldOfAnEx()
    {
        foreach (var answer in new[] { "less", "supper", "no" })
        {
            var w = Card("jealous", out var me, out var ask);
            Life.BondOf(w, me, ask.Other!)!.Romance = "ex";
            Assert.Contains("parted", Later(w, ask, answer));
        }
        var ex = SituationsTests.Set("ex", out var who);
        Assert.True(Director.Start(ex, "ex", who));
        if (S(ex).Open[0].Third is { } with)
        {
            Assert.Contains(Director.Waiting(ex)!.Choices, (choice) => choice.Id == "tell");
            Life.BondOf(ex, who, with)!.Romance = "ex";
            Assert.DoesNotContain(Director.Waiting(ex)!.Choices, (choice) => choice.Id == "tell");
        }
        var note = Card("note", out var asked, out var letter);
        var before = SocialModel.Feelings(note, asked, letter.Other!).Attraction;
        Life.BondOf(note, asked, letter.Other!)!.Romance = "ex";
        Assert.Contains("Things have changed", Later(note, letter, "keep"));
        Assert.Equal(before, SocialModel.Feelings(note, asked, letter.Other!).Attraction);
    }

    [Theory]
    [InlineData("house")]
    [InlineData("lane")]
    public void AKeepsakeIsNotLostByNotLookingForIt(string answer)
    {
        var w = Card("keepsake", out var me, out var ask);
        Forever(w);
        Assert.True(Director.Answer(w, ask.Id, answer).Ok);
        S(w).Errands[0].Until = Life.Now(w) - 1;
        Minute(w);
        Assert.Empty(S(w).Errands);
        Assert.Equal(me, w.Life!.Family!.Keepsakes[^1].Holder);
        Assert.Contains("behind the shelf", S(w).Past.Single().Line);
        // Asked about, and whoever was to look out for it is gone: it is found all the same.
        if (answer != "lane") return;
        w = Card("keepsake", out me, out ask);
        Forever(w);
        Assert.True(Director.Answer(w, ask.Id, answer).Ok);
        SituationsTests.Until(w, 2, () => S(w).Errands.Count == 0);
        w.Agents.Remove(P(w, ask.Other!));
        Minute(w);
        Assert.DoesNotContain(S(w).Later, (row) => row.Kind == "keepsake");
        Assert.Equal(me, w.Life!.Family!.Keepsakes[^1].Holder);
    }

    [Theory]
    [InlineData("chores", "tidy")]
    [InlineData("house_row", "made it up")]
    [InlineData("report", "caught up")]
    public void SomebodyWhoHasMovedOutIsTheReasonGiven(string kind, string untrue)
    {
        var w = Card(kind, out var me, out var ask);
        Moves(w, ask.Other!, Elsewhere(w, me));
        var (ok, line) = Director.Answer(w, ask.Id, Situations.Def(kind)!.Answers[0].Id);
        Assert.False(ok);
        Assert.DoesNotContain(untrue, line);
        Assert.Contains("not live", line);
    }

    [Theory]
    [InlineData("own_company", "company since")]
    [InlineData("fine_day", "day is nearly over")]
    public void AFallingOutIsTheReasonGiven(string kind, string untrue)
    {
        var w = Card(kind, out var me, out var ask);
        Fall(w, me, ask.Other!);
        var (ok, line) = Director.Answer(w, ask.Id, Situations.Def(kind)!.Answers[0].Id);
        Assert.False(ok);
        Assert.DoesNotContain(untrue, line);
        Assert.Contains("fallen out", line);
    }

    [Fact]
    public void ALoanBetweenTwoWhoShareAPurseIsNoDebt()
    {
        var w = Card("loan", out var me, out var ask);
        Moves(w, ask.Other!, P(w, me).HouseholdId);
        Assert.Contains("share a home and a purse", Later(w, ask, "lend"));
        Assert.DoesNotContain(P(w, me).Memory, (m) => m.Text.Contains("still owes"));
    }

    [Fact]
    public void TwoWhoHaveMadeItUpAreSaidToHave()
    {
        var w = Card("peacemaker", out _, out var ask);
        Life.BondOf(w, ask.Other!, ask.Third!)!.Feud = "";
        foreach (var (a, b) in new[] { (ask.Other!, ask.Third!), (ask.Third!, ask.Other!) }) SocialModel.Nudge(w, a, b, ("resentment", -90), ("friendship", 40));
        Assert.Contains("made it up", Later(w, ask, "out"));
    }

    // ---- lines that were not so

    [Fact]
    public void SomebodyAtHomeIsNotAskedToComeOver()
    {
        var w = SituationsTests.Set("illness", out var me);
        Assert.True(Director.Start(w, "illness", me));
        var mate = w.Agents.First((a) => a.Id != me && a.HouseholdId == P(w, me).HouseholdId).Id;
        S(w).Open[0].Other = mate;
        Assert.DoesNotContain(Director.Waiting(w)!.Choices, (choice) => choice.Label.Contains("come over"));
        Assert.DoesNotContain("coming over", Later(w, S(w).Open[0], "ask"));
        Assert.DoesNotContain(new[] { "jealous", "old_row" }, (kind) => Card(kind, out var whose, out var ask) is { } world && P(world, ask.Third ?? ask.Other!).HouseholdId == P(world, whose).HouseholdId);
    }

    [Fact]
    public void WorkIsOnlyLeftBySomebodyWhoIsThere()
    {
        var w = Card("promise", out var me, out _);
        Assert.Contains(Director.Waiting(w)!.Choices, (choice) => choice.Label.StartsWith("Miss work"));
        P(w, me).Action = new Hearth.Core.Sim.Action { Type = "shift", WorkplaceId = "harbor", Remaining = 100 };
        Assert.Contains(Director.Waiting(w)!.Choices, (choice) => choice.Label.StartsWith("Leave work"));
    }

    [Fact]
    public void RentNobodyAnsweredForIsStillOwing()
    {
        var w = Card("rent", out _, out var ask);
        Forever(w);
        ask.Until = Life.Now(w);
        Minute(w);
        Assert.Contains("still owing", S(w).Past.Single().Line);
    }

    [Fact]
    public void TheSunIsOutWhenItIsSatIn()
    {
        for (var day = 2.0; day < 90; day++)
        {
            var w = SituationsTests.Set("fine_day", out var me);
            (w.Clock.Day, w.Clock.Minute) = (day, 11 * 60);
            w.Life!.Minute = Math.Floor(Life.Now(w));
            if (Director.Start(w, "fine_day", me)) Assert.Equal("clear", Weathers.WeatherOf(w).Kind);
        }
    }

    [Fact]
    public void SmallLinesSayWhatIsSo()
    {
        // More than one of a thing is said so.
        var w = Card("keepsake", out var me, out var ask);
        ask.What = "Nia's reading glasses";
        Assert.StartsWith("Nia's reading glasses mean a lot", Director.Waiting(w)!.Cause);
        Assert.Contains("they are not on their shelf", Director.Waiting(w)!.Text);
        ask.What = "Nia's fountain pen";
        Assert.StartsWith("Nia's fountain pen means a lot", Director.Waiting(w)!.Cause);
        // One mark is one mark.
        w = Card("rent", out me, out _);
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == P(w, me).HouseholdId ? h with { Arrears = 1 } : h).ToList() };
        Assert.StartsWith("1 mark of rent is owing", Director.Waiting(w)!.Cause);
        // Supper is when it is, a storm by day is no night, and a row is not said never to have been had.
        w = Card("nobody_came", out _, out _);
        Assert.Contains(Director.Waiting(w)!.Choices, (choice) => choice.Label == "Go and have supper with them this evening");
        w = Card("storm", out _, out ask);
        Assert.DoesNotContain("night", Later(w, ask, "lamp"));
        w = Card("old_row", out me, out ask);
        P(w, me).Memory.Single((m) => m.Id == ask.Ref).Kind = "argument";
        foreach (var social in new[] { 0.0, 0.5, 1 })
        {
            P(w, me).Traits.Sociability = social;
            Assert.DoesNotContain("never heard", Director.Waiting(w)!.Text);
        }
    }

    /// <summary>The answer to the false weight speaks of the weight, and not of something nobody has mentioned.</summary>
    [Fact]
    public void WhatIsHiddenIsWhatWasFound()
    {
        var w = WorkTradesTests.At("stall-keeper", 7);
        var who = P(w, "mira");
        var moment = WorkMoments.OfTrades().Single((one) => one.Text.Contains("pound weight"));
        Assert.StartsWith("Hide the false weight", moment.Answers[1]);
        (who.Life!.Work!.Ask, who.Life.Work.AskUntil) = (moment.Id, Life.Now(w) + 120);
        var said = WorkMoments.Take(w, who, false).Line;
        Assert.Contains("weight is under the turnips", said);
        Assert.DoesNotContain("slip", said);
    }

    // ---- goals

    [Fact]
    public void WhoeverCouldCookAlreadyWasNotTaught()
    {
        var w = SituationsTests.Set("loan", out var me);
        void Cooks(string id, double points) => P(w, id).Skills = new() { new Skill { Id = "cooking", Part = Skills.PART, Tick = points } };
        foreach (var agent in w.Agents) Cooks(agent.Id, 0);
        Cooks("jonah", 60);
        Cooks("nia", 5);
        SocialModel.Feelings(w, me, "nia").Friendship = SocialModel.Feelings(w, "nia", me).Friendship = 80;
        P(w, me).Life!.Goals = new GoalBook { CookDays = 20 };
        Assert.True(LifeGoals.Choose(w, P(w, me), "cook"));
        P(w, me).Life!.Goals!.Held[0].Done = new() { 0, 1 };
        Assert.True(LifeGoals.Turn(w, P(w, me), "b").Ok);
        w = Copy(w);
        for (var i = 0; i < 4; i++) LifeGoals.Check(w, P(w, me));
        Assert.Equal(2, P(w, me).Life!.Goals!.Held[0].Done.Count);
        Cooks("nia", 45);
        P(w, me).Life!.Goals!.CookDays = 20;
        for (var i = 0; i < 4; i++) LifeGoals.Check(w, P(w, me));
        Assert.NotNull(P(w, me).Life!.Goals!.Held[0].Finished);
        Assert.Contains("taught Nia", S(w).Endings.Single((row) => row.Who == me).Text);
    }

    [Fact]
    public void ANeighbourDoesNotSetOutToBuyAHouse()
    {
        for (var neat = 0.0; neat <= 1; neat += 0.25)
        {
            var w = SituationsTests.Set("loan", out _);
            var ren = P(w, "ren");
            ren.Traits.Neatness = neat;
            ren.Life!.Goals = new GoalBook();
            Assert.True(LifeGoals.Choose(w, ren, "save"));
            ren.Life.Goals!.Held[0].Done = new() { 0, 1 };
            LifeGoals.Check(w, ren);
            Assert.Equal("a", ren.Life.Goals.Held[0].Path);
        }
    }

    [Fact]
    public void LosingTheJobIsToldOfTheWayThatWasChosen()
    {
        var w = SituationsTests.Set("poach", out var me);
        P(w, me).Life!.Goals = new GoalBook();
        Assert.True(LifeGoals.Choose(w, P(w, me), "work"));
        (P(w, me).Life!.Goals!.Held[0].Done, P(w, me).Life!.Goals!.Held[0].Path) = (new() { 0, 1 }, "b");
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Employments = h.Employments.Where((job) => job.CharacterId != me).ToList() }).ToList() };
        LifeGoals.Check(w, P(w, me));
        Assert.Contains("the crew", w.Life!.Log[^1].Text);
        Assert.DoesNotContain("promotion", w.Life.Log[^1].Text);
    }

    // ---- a new game

    [Fact]
    public void ANewLaneBeginsOnAFairDay()
    {
        for (var seed = 1; seed <= 25; seed++)
        {
            var w = Casts.CreateLane(seed);
            for (var hour = 0; hour < 24; hour++) { w.Clock.Minute = hour * 60; Assert.Contains(Weathers.WeatherOf(w).Kind, new[] { "clear", "cloudy" }); }
        }
    }

    [Fact]
    public void NobodyOfSeventyIsGivenAPostToLoseAtMidnight()
    {
        var plan = HouseholdPlan.Fresh(4).Edit(0, (one) => one with { Years = 40, Career = Workplaces.WORK_SITES[0].CareerId });
        Assert.NotNull(plan.People[0].Career);
        Assert.Null(plan.Edit(0, (one) => one with { Years = 70 }).People[0].Career);
    }
}

static class RoundSevenHelp
{
    public static bool HomeOf(this SimObject obj, World w, string household) => obj.ChunkId == w.Households.Single((one) => one.Id == household).HomeChunkId;
}
