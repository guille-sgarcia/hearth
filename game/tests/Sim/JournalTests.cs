using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>The household journal: what is written down, how the recap is picked, its bounds, and saves old and new.</summary>
public class JournalTests
{
    static Agent P(World w, string id) => w.Agents.First((item) => item.Id == id);

    [Fact]
    public void ReloadKeepsTheWholeEveningsVisitsNotJustTheFirst()
    {
        var w = Fresh();
        var first = new JournalEntry { Id = "j1", Kind = "visit", Day = 1, Minute = 900, Text = "One visit." };
        var both = new JournalEntry { Id = "j1", Kind = "visit", Day = 1, Minute = 1100, Text = "Two visits.", Of = new() { "j1", "j2" } };
        w.Life!.Journal = new() { Today = new() { first }, Days = new() { new() { Day = 1, Lines = new() { both } } } };
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        var line = loaded.Life!.Journal!.Days.Single().Lines.Single();
        Assert.Equal(both.Text, line.Text);
        Assert.Equal(both.Of, line.Of);
    }

    [Fact]
    public void EveryRecapLineComesFromSomethingRecordedThatDay()
    {
        var w = Worlds.CreateLane(42);
        foreach (var agent in w.Agents) agent.Role = "resident";
        var recorded = new Dictionary<string, JournalEntry>();
        var memories = new HashSet<string>();
        var names = w.Agents.ToDictionary((a) => a.Id, Life.First);
        while (w.Clock.Day < 7)
        {
            SimLoop.Simulate(w, 0.5 / Time.DEFAULT_TIMESCALE);
            foreach (var entry in w.Life?.Journal?.Today ?? new()) recorded[entry.Id] = entry;
            foreach (var agent in w.Agents) foreach (var memory in agent.Memory) if (memory.Id != null) memories.Add(memory.Id);
        }
        var journal = w.Life!.Journal!;
        Assert.Equal(6, journal.Days.Count);
        foreach (var page in journal.Days)
        {
            var top = page.Lines.Where((line) => line.Top == true).ToList();
            Assert.InRange(top.Count, 1, Journal.MOST);
            Assert.True(page.Lines.Count <= Journal.PAGE);
            Assert.Equal(page.Lines.Select((line) => line.Text).Distinct().Count(), page.Lines.Count);
            foreach (var line in page.Lines)
            {
                foreach (var id in line.Of ?? new List<string> { line.Id })
                {
                    Assert.True(recorded.TryGetValue(id, out var from), $"{line.Text} has no event {id}");
                    Assert.Equal(page.Day, from!.Day);
                    if (line.Of == null) Assert.Equal(from.Text, line.Text);
                    if (from.Source != null) Assert.Contains(from.Source, memories);
                }
                // Whoever the sentence names is in the entry, and it reads as a sentence.
                foreach (var (id, name) in names)
                    if (line.Text.Contains(name + " ") && line.Kind is not ("offended" or "gathering" or "outing" or "company" or "feud" or "friends" or "drift" or "low" or "row" or "breakup")) Assert.Contains(id, line.Who);
                Assert.True(char.IsUpper(line.Text[0]) && line.Text[^1] is '.' or '!' or '?', line.Text);
                Assert.DoesNotContain("  ", line.Text);
                Assert.DoesNotContain("someone", line.Text);
                Assert.DoesNotContain(" me ", line.Text);
                Assert.DoesNotContain(" my ", line.Text);
            }
        }
    }

    [Fact]
    public void AFinishedGoalIsOnTheDaysPageAndInTheWeeksCount()
    {
        var w = Fresh();
        var mira = P(w, "mira");
        w.Life!.Tidy["ash"] = 90;
        mira.Life!.Goals ??= new GoalBook();
        Assert.True(LifeGoals.Choose(w, mira, "cook"));
        var book = mira.Life.Goals!;
        // (The first way of the two it turns: the best cook on the lane.)
        book.Held[0].Path = "a";
        (book.Cooked, book.Fed, book.CookDays) = (30, 30, 30);
        mira.Skills = new List<Skill> { new() { Id = "cooking", Part = Skills.PART, Tick = 100 } };
        while (LifeGoals.Check(w, mira)) { }
        Assert.Contains(w.Life.Journal!.Today, (entry) => entry.Kind == "goal" && entry.Who.Contains("mira") && entry.Text.Contains("best cook"));
        Assert.Contains(w.Life.Journal.Today, (entry) => entry.Kind == "goal_step");
        var day = w.Clock.Day;
        Journal.EndDay(w, day);
        var page = w.Life.Journal.Days.Single((item) => item.Day == day);
        Assert.Contains(page.Lines, (line) => line.Kind == "goal" && line.Top == true);
        Journal.EndDay(w, 7);
        Assert.Contains("1 goal reached", w.Life.Journal.Weeks.Single().Tally);
    }

    static World Fresh()
    {
        var w = ReactionTests.Calm();
        w.Life!.Journal = new JournalState();
        return w;
    }

    [Fact]
    public void AFallingOutIsToldWithItsCause()
    {
        var w = Fresh();
        var (maren, soren) = (P(w, "maren"), P(w, "soren"));
        var promise = Life.Remember(w, maren, "broken_promise", "Soren never came by like they said", soren.Id, -0.6, 55);
        w.Life!.Bonds.RemoveAll((b) => b.A == "maren" && b.B == "soren");
        w.Life.Bonds.Add(new PairBond { A = "maren", B = "soren", Stage = "acquaintance" });
        foreach (var (a, b) in new[] { ("maren", "soren"), ("soren", "maren") })
        {
            var row = SocialModel.Feelings(w, a, b);
            (row.Resentment, row.Friendship) = (42, 25);
        }
        SocialModel.NudgeFrom(w, maren.Id, soren.Id, promise, ("resentment", 5));
        w.Clock.Minute = 629.9;
        w.Life.Minute = 10 + Math.Floor(Life.Now(w)) - 11;
        w.Clock.Minute = 630;
        Life.Tick(w, 0.1);
        Assert.Contains(w.Life.Journal!.Today, (e) => e.Text == "Maren fell out with Soren after Soren broke a promise to Maren.");
    }

    [Fact]
    public void TheHouseholdAndItsFriendsComeBeforeStrangers()
    {
        var w = Fresh();
        Life.Tick(w, 0.1);
        w.Life!.Journal = new JournalState();
        w.Life.Bonds.Clear();
        w.Life.Bonds.Add(new PairBond { A = "mira", B = "nia", Stage = "good_friend" });
        Journal.Note(w, "gift", 36, "Mira brought Jonah a gift", "jonah", "mira");
        Journal.Note(w, "gift", 36, "Nia brought Ren a gift", "ren", "nia");
        Journal.Note(w, "gift", 36, "Hugo brought Tess a gift", "tess", "hugo");
        Journal.Note(w, "feud", 80, "Hugo and Soren can't stand each other now", "hugo", "soren");
        Journal.EndDay(w, w.Clock.Day);
        var page = Assert.Single(w.Life.Journal!.Days);
        var lines = page.Lines.Select((line) => line.Text).ToList();
        Assert.Contains("Mira brought Jonah a gift.", lines);
        Assert.Contains("Nia brought Ren a gift.", lines);
        Assert.Contains("Hugo and Soren can't stand each other now.", lines);
        Assert.DoesNotContain("Hugo brought Tess a gift.", lines);
        Assert.Empty(w.Life.Journal.Today);
    }

    [Fact]
    public void GoingToBedOffersTheRecapOnceAndLateNewsStillGoesOnThePage()
    {
        var w = Fresh();
        var player = w.Agents.First((a) => a.Role == "player");
        Journal.Note(w, "gift", 36, "Jonah brought Mira a gift", "jonah", "mira");
        void Sleep() => player.Action = new Hearth.Core.Sim.Action { Type = "use", ObjectId = "bed", Verb = "sleep", Clip = "sleep", Stage = "hold", Remaining = 400 };
        w.Clock.Minute = 14 * 60;
        Sleep();
        Journal.Tick(w);
        Assert.Empty(w.Life!.Journal!.Days);
        w.Clock.Minute = 22 * 60;
        Journal.Tick(w);
        var page = Assert.Single(w.Life.Journal.Days);
        Assert.Equal(w.Clock.Day, w.Life.Journal.Offered);
        var recap = page.Lines.Where((line) => line.Top == true).Select((line) => line.Text).ToList();
        Assert.Equal(new[] { "Jonah brought Mira a gift." }, recap);
        Journal.Tick(w);
        Assert.Single(w.Life.Journal.Days);
        Journal.Note(w, "dating", 80, "Jonah and Ren had their first kiss, and are dating now", "jonah", "ren");
        Journal.EndDay(w, w.Clock.Day);
        Assert.Contains(w.Life.Journal.Days.Single().Lines, (line) => line.Kind == "dating");
        Assert.Contains(w.Life.Journal.Days.Single().Lines, (line) => line.Kind == "gift");
    }

    [Fact]
    public void AQuietDayHasNoPageAndNothingIsMadeUp()
    {
        var w = Fresh();
        Journal.EndDay(w, w.Clock.Day);
        Assert.Empty(w.Life!.Journal!.Days);
    }

    static World Busy(int days)
    {
        var w = Fresh();
        for (var day = 1; day <= days; day++)
        {
            w.Clock.Day = day;
            for (var i = 0; i < 90; i++)
                Journal.Note(w, $"kind{i}", 40 + i % 30, $"Mira did thing {i} with Jonah on day {day}, and it took some time to tell", i % 2 == 0 ? "mira" : "jonah");
            Journal.Note(w, "friends", 50, "Mira and Jonah became friends", "mira", "jonah");
            Journal.EndDay(w, day);
        }
        return w;
    }

    [Fact]
    public void TheJournalIsBoundedInTheSaveAndKeepsItsWeeks()
    {
        var w = Busy(400);
        var journal = w.Life!.Journal!;
        Assert.Equal(Journal.KEEP_DAYS, journal.Days.Count);
        Assert.Equal(Journal.KEEP_WEEKS, journal.Weeks.Count);
        Assert.All(journal.Days, (page) => Assert.True(page.Lines.Count <= Journal.PAGE));
        Assert.All(journal.Weeks, (week) => Assert.InRange(week.Lines.Count, 1, 4));
        Assert.Contains("7 new friendships", journal.Weeks[^1].Tally);
        var size = JsonNode.Parse(SaveFormat.SaveWorld(w))!["world"]!["life"]!["journal"]!.ToJsonString().Length;
        Assert.True(size < 120_000, $"journal is {size} characters");
    }

    [Fact]
    public void TheJournalAndCooldownsComeBackFromASave()
    {
        var w = Busy(9);
        Journal.Note(w, "gift", 36, "Jonah brought Mira a gift", "jonah", "mira");
        w.Life!.Glances = new Hearth.Core.Js.OrderedMap<double> { ["greet|a|b"] = 99999 };
        Reactions.Stage(w, "row", P(w, "soren"), P(w, "maren"));
        Life.Remember(w, P(w, "nia"), "heard", "x", "soren", -0.3, 30, null, "maren", "m1").Told = "saw_row";
        var raw = SaveFormat.SaveWorld(w);
        var again = SaveFormat.LoadWorld(raw);
        Assert.Equal(JsonNode.Parse(raw)!["world"]!["life"]!.ToJsonString(), JsonNode.Parse(SaveFormat.SaveWorld(again))!["world"]!["life"]!.ToJsonString());
        Assert.Equal(9, again.Life!.Journal!.Days.Count);
        Assert.Equal("saw_row", P(again, "nia").Memory.Single((m) => m.Heard != null).Told);
        Assert.Equal("row", again.Life.Scenes!.Single().Kind);
    }

    [Fact]
    public void ABrokenJournalIsRepairedAndAnOldSaveGrowsOne()
    {
        var w = Busy(3);
        var save = JsonNode.Parse(SaveFormat.SaveWorld(w))!.AsObject();
        var journal = save["world"]!["life"]!["journal"]!.AsObject();
        journal["days"]!.AsArray().Add(null);
        journal["days"]!.AsArray().Add(new JsonObject { ["day"] = 2, ["household"] = null, ["lines"] = new JsonArray(new JsonObject { ["id"] = "" }, null) });
        journal["weeks"] = null;
        journal["nextId"] = 1;
        var loaded = SaveFormat.LoadWorld(save.ToJsonString());
        Assert.Equal(3, loaded.Life!.Journal!.Days.Count);
        var ids = loaded.Life.Journal.Days.SelectMany((page) => page.Lines).Select((line) => line.Id).ToHashSet();
        Assert.DoesNotContain(Journal.Note(loaded, "gift", 36, "Jonah brought Mira a gift", "jonah", "mira")!.Id, ids);

        // From before the journal: nothing there, and it starts with the first thing that happens.
        var old = JsonNode.Parse(SaveFormat.SaveWorld(Worlds.CreateLane(3)))!.AsObject();
        old["world"]!.AsObject().Remove("life");
        var world = SaveFormat.LoadWorld(old.ToJsonString());
        for (var hour = 0; hour < 16; hour++) SimLoop.Simulate(world, 40);
        Assert.NotNull(world.Life!.Journal);
        Assert.NotEmpty(world.Life.Journal!.Days);
        Assert.NotNull(SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)).Life!.Journal);
    }

    [Fact]
    public void TheBaseSimKeepsNoJournal()
    {
        var w = Worlds.CreateWorld(7);
        w.LifeOff = true;
        for (var hour = 0; hour < 20; hour++) SimLoop.Simulate(w, 40);
        Assert.Null(w.Life?.Journal);
    }

    /// <summary>Loaded late in the evening, what happens again that day tells on the page already written, as it does unsaved.</summary>
    [Fact]
    public void WhatHappensAgainAfterThePageIsWrittenCountsTheSameOnceLoaded()
    {
        var w = Worlds.CreateLane(42);
        SimLoop.Simulate(w, 0.05);
        var (tess, adele) = (w.Agents[0], w.Agents[1]);
        var entry = Journal.Note(w, "cold", 26, "One did not want to talk to the other", tess.Id, adele.Id)!;
        w.Life!.Journal!.Days.Add(new JournalDay { Day = w.Clock.Day, Household = tess.HouseholdId, Lines = new List<JournalEntry> { entry } });
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        foreach (var world in new[] { w, copy }) Journal.Note(world, "cold", 26, "One did not want to talk to the other", tess.Id, adele.Id);
        Assert.Equal(27, w.Life.Journal.Days[^1].Lines[0].Weight);
        Assert.Equal(27, copy.Life!.Journal!.Days[^1].Lines[0].Weight);
    }

    [Fact]
    public void TheOldestPageStaysTillMidnightInALoadedGameToo()
    {
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        world.Clock.Day = 40;
        world.Clock.Minute = 22 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        var book = world.Life.Journal ??= new JournalState();
        book.Days.Clear();
        for (var day = 40 - Journal.KEEP_DAYS; day <= 40; day++)
            book.Days.Add(new JournalDay { Day = day, Household = "ash", Lines = new() { new JournalEntry { Id = $"j{day}", Day = day, Kind = "row", Text = $"Day {day}.", Weight = 50, Who = new() { "mira" } } } });
        book.Offered = 40;
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        Assert.Equal(book.Days.Select((page) => page.Day), copy.Life!.Journal!.Days.Select((page) => page.Day));
        foreach (var one in new[] { world, copy }) { Journal.EndDay(one, 40); Assert.Equal((Journal.KEEP_DAYS, 13), (one.Life!.Journal!.Days.Count, one.Life.Journal.Days[0].Day)); }
    }
}
