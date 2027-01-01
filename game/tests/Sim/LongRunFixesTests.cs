using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Faults that twenty casts left running for a month turned up, each on its own.</summary>
[Collection("Walk field")]
public class LongRunFixesTests
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);

    static World Lane()
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        return w;
    }

    [Fact]
    public void WhoeverIsGoneIsGoneFromTheOddsAndEndsTooAsALoadWouldHaveIt()
    {
        var w = Lane();
        var works = w.Life!.Works ??= new WorksState();
        works.Repairs.Add(new Repair { Id = "job-9", HomeId = "orchard", For = "hugo", Label = "sink", Marks = 5, Until = 9e6 });
        works.Table["orchard"] = "fine";
        (w.Life.Purse ??= new HomeBook()).Had["orchard:treat"] = 1;
        w.Life.Renovations = new() { new Renovation { House = "moss-house", After = 2, Seen = { "hugo", "nia" } } };
        Director.StateOf(w).Later.Add(new StoryLater { Id = "s1", Kind = "records", Answer = "ask", Me = "nia", Other = "hugo", Due = 9e6 });
        Passing.Die(w, P(w, "hugo"));
        Assert.Empty(works.Repairs);
        Assert.False(works.Table.ContainsKey("orchard"));
        Assert.Equal(new[] { "nia" }, w.Life.Renovations[0].Seen);
        Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(Copy(w), "x")));
        // (What was between them is said to stop there, at the next minute, and then stops.)
        SimLoop.Simulate(w, 2);
        Assert.Empty(w.Life.Story!.Later);
    }

    [Fact]
    public void AGiftIsOffEverybodysOwnFigureAtOnce()
    {
        var w = Lane();
        var (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        SocialModel.Nudge(w, "nia", "mira", ("friendship", 70), ("familiarity", 60), ("trust", 60));
        var before = mira.Money;
        Life.OnAccepted(w, mira, P(w, "nia"), "gift");
        var purse = w.Economy.Households.First((home) => home.Id == "ash").Marks;
        Assert.True(purse < before);
        Assert.Equal((purse, purse), (mira.Money, jonah.Money));
    }

    [Fact]
    public void AShutCounterIsNotStoodAtAllNight()
    {
        var w = Lane();
        var nia = P(w, "nia");
        (nia.X, nia.Z, nia.Action, nia.Channels) = (25.6, 11.15, null, null);
        (nia.Needs.Purpose, nia.Needs.Energy, nia.Needs.Hunger) = (0, 86, 80);
        foreach (var minute in new[] { 30, 120, 240 })
        {
            w.Clock.Minute = minute;
            for (var i = 0; i < 12; i++) Assert.NotEqual("green-counter", Decisions.ChooseIntent(w, nia).ObjectId);
        }
    }

    [Fact]
    public void ALineThatGathersSeveralIsReadBackAsItself()
    {
        var w = Lane();
        var first = Journal.Note(w, "visit", 20, "Nia called at Ash House, and Mira asked them in", "mira", "nia")!;
        w.Life!.Journal!.Days.Add(new JournalDay
        {
            Day = 1, Household = "ash",
            Lines = { new JournalEntry { Id = first.Id, Day = 1, Minute = 900, Kind = "visit", Text = "Nia and Ren came by Ash House.", Who = new() { "mira", "nia", "ren" }, Weight = 20, Of = new() { first.Id, "j99" } } },
        });
        Assert.Equal("Nia and Ren came by Ash House.", Copy(w).Life!.Journal!.Days[^1].Lines[0].Text);
    }

    /// <summary>Hungry, dirty, nothing in the house and the café shut: they get their wash, not a minute of it over and over.</summary>
    [Fact]
    public void AnUrgeStopsWhatTheyAreAtOnceAndThenLetsThemBe()
    {
        var w = Lane();
        var nia = P(w, "nia");
        Action Wash()
        {
            var use = new Action { Type = "use", ObjectId = "moss-sink", Verb = "wash", Clip = "rinse", Remaining = 20, Stage = "hold", StageTime = 0, Label = "Wash" };
            (nia.Channels, nia.Action) = (null, use);
            Channels.EnsureChannels(nia);
            Autonomy.Interrupts(w);
            return use;
        }
        nia.Needs.Hunger = 4;
        Assert.Equal("exit", Wash().Stage);
        Assert.Equal("hold", Wash().Stage);
        // Fed, and hungry again another day: it is new.
        nia.Needs.Hunger = 60;
        Wash();
        nia.Needs.Hunger = 4;
        Assert.Equal("exit", Wash().Stage);
    }

    [Fact]
    public void WhatIsListedForSomebodyOutOfSightIsLookedAtToo()
    {
        var w = Lane();
        var nia = P(w, "nia");
        w.Watch = new Watch { X = nia.X + 5000, Z = 0 };
        (nia.Channels, nia.Action, nia.Queue) = (null, null, new());
        nia.Life!.Autonomy = "off";
        nia.Queue.Add(new QueuedUse { ObjectId = "moss-sink", Verb = "work", Clip = "rinse", Label = "Wash", Hold = 5 });
        SimLoop.Simulate(w, 1);
        Assert.False(Away.InCameraRange(w, nia));
        Assert.Empty(nia.Queue);
        Assert.Equal("moss-sink", nia.Action?.ObjectId ?? nia.Action?.Next?.ObjectId);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(45, true)]
    public void ABabyWakesWhoeverCanGetUpAndNotSomebodyWornOut(double energy, bool woken)
    {
        var w = Lane();
        SimLoop.Simulate(w, 1);
        foreach (var id in new[] { "adele", "ren" }) P(w, id).AgeYears = 32;
        Life.Couple(w, P(w, "adele"), P(w, "ren"), "living");
        Expect.Give(w, "adele", "ren", 0.5);
        var infant = w.Life!.Family!.Infants[^1];
        var home = w.Agents.Where((a) => a.HouseholdId == infant.HouseholdId).ToList();
        (w.Clock.Day, w.Clock.Minute) = (w.Clock.Day + 1, 180);
        var beds = w.Objects.Where((o) => o.ChunkId == home[0].HomeChunkId && ObjectActions.FixtureOf(o) == "bed").ToList();
        for (var i = 0; i < home.Count; i++)
        {
            var bed = beds[i % beds.Count];
            (home[i].Queue, home[i].Channels, home[i].X, home[i].Z) = (new(), null, bed.X, bed.Z);
            home[i].Action = new Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 400, Stage = "hold", StageTime = 0, Label = "Sleep" };
            Channels.EnsureChannels(home[i]);
        }
        (infant.Asleep, infant.Rest, infant.Held, infant.Crying) = (false, 60, null, Life.Now(w) - 5);
        var up = false;
        for (var i = 0; i < 20; i++)
        {
            (infant.Fed, infant.Comfort, infant.Clean) = (5, 5, 5);
            foreach (var a in home) a.Needs.Energy = energy;
            SimLoop.Simulate(w, 0.5);
            up |= home.Any((a) => a.Life!.Moodlets.Any((m) => m.Id == "broken-night"));
        }
        Assert.Equal(woken, up);
    }

    [Fact]
    public void TheHomeSomebodyMovedOutOfIsForgottenWhenItIsGone()
    {
        var w = Lane();
        Life.Couple(w, P(w, "adele"), P(w, "ren"), "living");
        var bond = w.Life!.Bonds.First((b) => b.A == "adele" && b.B == "ren");
        (bond.Mover, bond.LeftHome) = ("ren", "a-house-that-was");
        Passing.Die(w, P(w, "hugo"));
        Assert.Null(bond.LeftHome);
        Assert.Equal("ren", bond.Mover);
    }

    [Fact]
    public void ToldNoAResidentLeavesThemBeForAWhile()
    {
        var w = Lane();
        var (tess, nia) = (P(w, "tess"), P(w, "nia"));
        SocialModel.Nudge(w, "nia", "tess", ("friendship", -90), ("resentment", 90), ("trust", -90));
        Assert.True(SocialOffers.PerformSocial(w, tess, nia, "confide").Refused);
        Assert.True(Headway.Avoids(w, tess, "nia"));
        w.Clock.Minute += Headway.AVOID + 1;
        Assert.False(Headway.Avoids(w, tess, "nia"));
        // The played one may try again at once.
        var me = w.Agents.First((a) => a.Role == "player");
        SocialModel.Nudge(w, "nia", me.Id, ("friendship", -90), ("resentment", 90), ("trust", -90));
        Assert.True(SocialOffers.PerformSocial(w, me, nia, "confide").Refused);
        Assert.False(Headway.Avoids(w, me, "nia"));
    }
}
