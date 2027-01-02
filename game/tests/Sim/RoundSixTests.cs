using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>What the critic's look at 19e32ccb found: each of these failed there.</summary>
public class RoundSixTests(ITestOutputHelper output)
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static StoryState S(World w) => w.Life!.Story!;

    static World At(string career, double seed, string played)
    {
        var w = WorkTradesTests.At(career, seed);
        foreach (var agent in w.Agents) agent.Role = agent.Id == played ? "player" : "resident";
        return w;
    }

    /// <summary>All there is, but for the card itself and the notice of it.</summary>
    static string Rest(World w)
    {
        var node = JsonNode.Parse(SaveFormat.SaveWorld(w, "x"))!;
        node["world"]!.AsObject().Remove("notices");
        foreach (var agent in node["world"]!["agents"]!.AsArray())
            if (agent!["life"]?["work"] is JsonObject work) foreach (var key in new[] { "ask", "askUntil", "askDay", "lastAsk", "asks", "carded" }) work.Remove(key);
        return node.ToJsonString();
    }

    // ---- 1: what comes up at work is put to the player for everybody at home

    [Fact]
    public void AShiftCanRunOutOfFreshQuestions()
    {
        var w = At(Careers.Police, 7, "jonah");
        var mira = P(w, "mira");
        var book = mira.Life!.Work!;
        (book.Minutes, book.Effort, book.Boss, mira.Needs.Energy) = (390, 390, 0, 70);
        book.Asks = new() { "behind", "row", "late", "order", "new hand" };
        book.LastAsk = "new hand";
        WorkMoments.Tick(w, mira, book);
        Assert.Null(book.Ask);
        Assert.DoesNotContain("behind", book.Asks);
    }

    public static IEnumerable<object[]> Trades() => Workplaces.WORK_SITES.Select((site) => new object[] { site.CareerId });

    [Theory]
    [MemberData(nameof(Trades))]
    public void NothingIsDecidedAtWorkForSomebodyOfTheHousehold(string career)
    {
        var (asked, met) = (0, new HashSet<string>());
        for (var seed = 1; seed <= 30; seed++)
        {
            var w = At(career, seed, "jonah");
            var mira = P(w, "mira");
            Assert.True(LifeGoals.Played(w, mira));
            var book = mira.Life!.Work!;
            (book.Minutes, book.Effort) = (390, seed % 3 * 130);
            (book.Boss, book.Crew, mira.Needs.Energy) = (seed % 5 * 20 - 40, seed % 4 * 20 - 20, seed % 4 == 0 ? 20 : 70);
            var before = Rest(w);
            WorkMoments.Tick(w, mira, book);
            Assert.Null(Soak.Difference(before, Rest(w)));
            if (book.Ask is not { } id) continue;
            (asked, _) = (asked + 1, met.Add(id));
            // And no answer is no answer: no gain, no loss, nothing to come of it.
            book.AskUntil = Life.Now(w) - 1;
            WorkMoments.Tick(w, mira, book);
            Assert.Null(book.Ask);
            Assert.Null(Soak.Difference(before, Rest(w)));
            WorkMoments.Tick(w, mira, book);
            Assert.Null(book.Ask);
        }
        output.WriteLine($"{career}: asked {asked} of 30, {string.Join(" ", met)}");
        Assert.InRange(asked, 5, 21);
        Assert.True(met.Count >= 3);
    }

    [Fact]
    public void TheCriticsCaseIsPutToThePlayerWithHerNameOnIt()
    {
        var w = At("harbor-clerk", 7, "jonah");
        var mira = P(w, "mira");
        mira.Life!.Work!.Minutes = 390;
        WorkMoments.Tick(w, mira, mira.Life.Work);
        Assert.Equal(0, mira.Life.Work.Boss);
        Assert.NotNull(mira.Life.Work.Ask);
        var card = WorkMoments.Waiting(Copy(w))!;
        Assert.Equal(("mira", "Mira"), (card.Who, card.Name));
        Assert.Contains("nothing is decided", card.By);
        // An answer to what was asked before is none to this.
        Assert.False(WorkMoments.Take(w, mira, true, card.Id + "-before").Ok);
        Assert.Equal(card, WorkMoments.Waiting(w));
        Assert.True(WorkMoments.Take(w, mira, true, card.Id).Ok);
        Assert.Null(WorkMoments.Waiting(w));
    }

    [Fact]
    public void ANeighbourGoesOnDecidingAtWork()
    {
        var did = 0;
        for (var seed = 1; seed <= 30; seed++)
        {
            var w = At("bakery", seed, "nia");
            var mira = P(w, "mira");
            mira.Life!.Work!.Minutes = 390;
            var before = Rest(w);
            WorkMoments.Tick(w, mira, mira.Life.Work);
            Assert.Null(mira.Life.Work.Ask);
            if (Rest(w) != before) did++;
        }
        Assert.InRange(did, 5, 20);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void AHouseholdOfSeveralEarnersIsAskedNoMoreOftenThanOne(int earners)
    {
        const int days = 600;
        var w = At("harbor-clerk", 3, "mira");
        var home = new[] { "mira", "jonah", "nia", "ren", "adele" }.Take(earners).Select((id) => P(w, id)).ToList();
        if (earners == 1) w.Economy = w.Economy with { Households = w.Economy.Households.Select((one) => one with { Employments = one.Employments.Where((job) => job.CharacterId != "jonah").ToList() }).ToList() };
        foreach (var agent in home) if (agent.HouseholdId != "ash") Life.Relocate(w, agent, "ash");
        var cards = new List<int>();
        for (var day = 10; day < 10 + days; day++)
        {
            (w.Clock.Day, w.Clock.Minute) = (day, 15 * 60);
            w.Life!.Minute = Math.Floor(Life.Now(w));
            foreach (var agent in home)
            {
                var book = agent.Life!.Work ??= new WorkBook();
                (book.At, book.Day, book.Minutes, book.Effort, book.Ask, book.AskUntil) = (Careers.JobOf(w, agent.Id)!.CareerId, day, 300, 150, null, null);
                WorkMoments.Tick(w, agent, book);
                if (book.Ask != null) cards.Add(day);
            }
        }
        output.WriteLine($"{earners}: {cards.Count} cards in {days} days");
        Assert.Equal(cards.Count, cards.Distinct().Count());
        Assert.InRange(cards.Count, days * 0.25, days * 0.47);
    }

    // ---- 2: nobody is told they have had no company who has

    static World Host(string choice)
    {
        var w = SituationsTests.Set("host", out var me);
        Assert.True(Director.Start(w, "host", me));
        Assert.True(Director.Answer(w, S(w).Open[0].Id, choice).Ok);
        return w;
    }

    static string Told(World w)
    {
        var row = S(w).Later.Single((one) => one.Kind == "host");
        w.Clock.Day = Math.Max(w.Clock.Day, Math.Floor(row.Due / 1440) + 1);
        w.Clock.Minute = 12 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        Director.Tick(w, true);
        return S(w).Past.Single((one) => one.Kind == "host").Came!;
    }

    [Theory]
    [InlineData("nothing", "still not had anybody round")]
    [InlineData("invited", "has asked people round after all")]
    [InlineData("came and gone", "has had people round after all")]
    [InlineData("a visit", "has had people round after all")]
    [InlineData("a visit to jonah", "has had people round after all")]
    public void NotThisWeekIsLookedAtAgain(string what, string said)
    {
        var w = Host("not");
        switch (what)
        {
            case "invited":
                Assert.NotNull(Happenings.HostGathering(w, "mira", "gathering", null, w.Clock.Day + 1, 18 * 60, 21 * 60, null, new[] { "nia", "adele" }));
                break;
            case "came and gone":
                var item = Happenings.HostGathering(w, "mira", "gathering", null, w.Clock.Day, 18 * 60, 21 * 60, null, new[] { "nia" })!;
                (item.State, item.Came) = ("on", new() { "nia" });
                Director.Tick(w, false);
                w.Town!.Events.Remove(item);
                break;
            case "a visit" or "a visit to jonah":
                w.Visits.Add(new Visit { GuestId = "nia", HostHouseholdId = "ash", Since = Life.Now(w) });
                Director.Tick(w, false);
                w = Copy(w);
                w.Visits.Clear();
                break;
        }
        var told = Told(w);
        output.WriteLine(told);
        Assert.Contains(said, told);
    }

    [Theory]
    [InlineData("a visit")]
    [InlineData("invited")]
    [InlineData("jonah invited")]
    public void ItDoesNotComeUpForSomebodyWhoHasHadCompany(string what)
    {
        var w = SituationsTests.Set("host", out var me);
        if (what == "a visit")
        {
            w.Visits.Add(new Visit { GuestId = "nia", HostHouseholdId = "ash", Since = Life.Now(w) });
            Director.Tick(w, false);
            w.Visits.Clear();
            w.Clock.Day += 1;
        }
        else Happenings.HostGathering(w, what == "invited" ? me : "jonah", "gathering", null, w.Clock.Day + 1, 18 * 60, 21 * 60, null, new[] { "nia" });
        Assert.False(Director.Start(w, "host", me));
        // Days later it may.
        if (what != "a visit") return;
        w.Clock.Day += 4;
        Assert.True(Director.Start(w, "host", me));
        // And somebody at the door while it waits is an answer to it.
        w.Visits.Add(new Visit { GuestId = "nia", HostHouseholdId = "ash", Since = Life.Now(w) });
        w.Clock.Minute += 5;
        Assert.False(Director.Answer(w, S(w).Open[0].Id, "not").Ok);
    }

    // ---- 3: one purchase, one repayment

    [Theory]
    [InlineData("birthday", "gift", "", false)]
    [InlineData("birthday", "gift", null, false)]
    [InlineData("good_news", "flowers", "", false)]
    [InlineData("good_news", "flowers", null, true)]
    [InlineData("birthday", "gift", "x", true)]
    [InlineData("birthday", "gift", "s987", false)]
    public void ARowWithoutANumberIsNotAnotherPurchase(string kind, string choice, string? id, bool firstToo)
    {
        var w = SituationsTests.Set(kind, out var me);
        double Marks() => w.Economy.Households.Single((one) => one.Id == P(w, me).HouseholdId).Marks;
        var had = Marks();
        Assert.True(Director.Start(w, kind, me));
        Assert.True(Director.Answer(w, S(w).Open[0].Id, choice).Ok);
        var paid = had - Marks();
        Assert.True(paid > 0);
        (S(w).Errands[0].From, S(w).Errands[0].Until) = (Life.Now(w) - 5, Life.Now(w) - 1);
        var node = JsonNode.Parse(SaveFormat.SaveWorld(w, "x"))!;
        var list = node["world"]!["life"]!["story"]!["errands"]!.AsArray();
        list.Add(list[0]!.DeepClone());
        list[1]!["id"] = id;
        if (firstToo) list[0]!["id"] = id;
        w = SaveFormat.LoadWorld(node.ToJsonString());
        SimLoop.Simulate(w, 2);
        Assert.Empty(S(w).Errands);
        // (With no number on either there is nothing to pay back by.)
        Assert.Equal(firstToo ? had - paid : had, Marks());
        w = Copy(w);
        SimLoop.Simulate(w, 2);
        Assert.Equal(firstToo ? had - paid : had, Marks());
    }

    // ---- and what the suite turned up

    [Theory]
    [InlineData("reconcile")]
    [InlineData("breakup")]
    public void WhatADecisionWasMadeOnIsNotPushedOutByTheMemoryOfIt(string kind)
    {
        // (Seed 7, day 16: Adele had fourteen things on her mind, and the faintest of them was the reason.)
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var (adele, maren) = (P(w, "adele"), P(w, "maren"));
        adele.Memory.Clear();
        var reason = Life.Remember(w, adele, "plan_date", "Maren and Adele's date was set for day 13", "maren", 0.4, 12);
        for (var i = 1; i < Memories.NOTABLE_CAP; i++) Life.Remember(w, adele, "good_talk", $"Something else {i}", "ren", 0.4, 60 + i);
        Assert.Equal(Memories.NOTABLE_CAP, adele.Memory.Count((m) => m.Notable));
        ReactionHistory.Record(w, adele, maren, kind, kind == "breakup" ? -1 : 1, trigger: reason);
        Life.Remember(w, adele, kind, "What they decided", "maren", 0.7, 72);
        Assert.Contains(adele.Memory, (m) => m.Id == reason.Id);
    }
}
