using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

using Economy = Hearth.Core.Economy;

[Collection("Walk field")]
public class PromisesTests(Xunit.Abstractions.ITestOutputHelper output)
{
    static (World W, Agent Me, Agent Other) Scene(int seed)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        w.Clock.Minute = 600;
        var a = w.Agents.First(p => p.Id == "mira");
        var b = w.Agents.First(p => p.Id == "adele");
        foreach (var p in w.Agents)
        {
            Actions.CancelAction(w, p);
            (p.X, p.Z, p.Story) = (p == a ? 9 : p == b ? 10 : 60, 0, 0);
        }
        foreach (var row in new[] { SocialModel.Feelings(w, a.Id, b.Id), SocialModel.Feelings(w, b.Id, a.Id) })
        {
            row.Attraction = row.Friendship = row.Closeness = row.Trust = 75;
            row.Resentment = 0;
        }
        return (w, a, b);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlayerCanChooseAnotherDayWithoutASecondProposal(bool both)
    {
        var (w, a, b) = Scene(5312);
        Life.Couple(w, a, b, "partners");
        var bond = Life.BondOf(w, a.Id, b.Id)!;
        bond.Union = "engaged";
        Assert.False(SocialOffers.PerformSocial(w, a, b, "wedding").Refused);
        var item = Happenings.EventById(w, bond.MeetingId)!;
        w.Clock.Day = item.Day;
        item.State = "over";
        item.Came.Add(b.Id);
        if (both) item.Came.Add(a.Id);
        Live.Tick(w);
        Assert.Equal("engaged", bond.Union);
        Assert.Null(bond.MeetingId);
        Assert.Contains(w.Life!.Log, line => line.Text.Contains("still engaged"));
        Assert.Contains(b.Memory, m => m.Kind == (both ? "no_guests" : "missed_meeting"));
        Assert.False(SocialOffers.PerformSocial(w, a, b, "wedding:4").Refused);
        Assert.Equal(w.Clock.Day + 4, Happenings.EventById(w, bond.MeetingId)!.Day);
    }

    [Theory]
    [InlineData(5301, "stranger")]
    [InlineData(5302, "married")]
    [InlineData(5304, "ex")]
    [InlineData(5305, "booked")]
    [InlineData(5306, "helped")]
    [InlineData(5310, "betrayed")]
    public void NoImpossibleQuestions(int seed, string condition)
    {
        var (w, a, b) = Scene(seed);
        var row = SocialModel.Feelings(w, b.Id, a.Id);
        if (condition == "stranger") row.Friendship = 0;
        if (condition is "booked" or "married")
        {
            Life.Couple(w, a, b, "partners");
            var pair = Life.BondOf(w, a.Id, b.Id)!;
            if (condition == "married") pair.Union = "married";
            else row.Friendship = 27;
            pair.MeetingId = Happenings.HostGathering(w, b.Id, "invite", "Walk", 2, invited: new[] { a.Id })!.Id;
        }
        if (condition == "ex") Life.Couple(w, a, b, "ex");
        if (condition is "helped" or "betrayed")
        {
            row.Attraction = 0;
            b.Needs.Purpose = 10;
            if (condition == "helped") SocialOffers.PerformSocial(w, b, a, "favour");
            else Life.Remember(w, b, "betrayed_secret", "Told my secret", a.Id, -1, 85);
        }
        Live.Tick(w);
        Assert.Null(SocialStories.Pending(w));
    }

    [Fact]
    public void ANoIsAcknowledgedAndNotTreatedAsAMissedDate()
    {
        var (w, a, b) = Scene(5309);
        Live.Tick(w);
        var ask = SocialStories.Pending(w)!;
        Actions.TakeNotices(w);
        Assert.True(SocialStories.Reply(w, ask.Until, false));
        Assert.Contains(Actions.TakeNotices(w), notice => notice.Contains(Life.First(b)));
        Assert.Null(Life.BondOf(w, a.Id, b.Id)?.MeetingId);
    }

    [Theory]
    [InlineData("invite")]
    [InlineData("plan_date")]
    public void NoTownAnnouncementsOrChatterAboutPrivatePlans(string kind)
    {
        var (w, a, b) = Scene(5602);
        var item = Happenings.HostGathering(w, a.Id, kind, "Evening for two", 1, 1080, 1260, "cinder-green", new[] { b.Id })!;
        w.Clock.Minute = item.Start;
        Happenings.Advance(w);
        Assert.NotEqual(item, Topics.EventToTalkAbout(w));
        w.Clock.Minute = item.End;
        Happenings.Advance(w);
        Assert.DoesNotContain(w.Town!.Notes, n => n.Text.Contains("Evening for two") || n.Text.Contains("having people round"));
        Assert.DoesNotContain(w.Life!.Journal?.Today ?? new(), n => n.Kind == "gathering");
    }

    [Fact]
    public void WitnessesDoNotBorrowVowsOrKeepOtherPeoplesMilestones()
    {
        var (w, a, b) = Scene(5601);
        var guest = w.Agents.Single(p => p.Id == "jonah");
        var seen = Life.Remember(w, guest, "married", "They married", a.Id, 0.9, 85, participants: new() { guest.Id, a.Id, b.Id });
        var yes = Life.Remember(w, b, "propose", "Said yes", a.Id, 0.9, 85, participants: new() { a.Id, b.Id });
        w.Clock.Day++;
        Assert.Equal(seen, Topics.SharedMemory(guest, a, Life.Now(w)));
        for (int i = 0; i < 20; i++)
        {
            string Say(Agent p, Memory m) => Lines.Say(w, p, a, new("memory", "", 1, a.Id, m.Id), i).Line;
            Assert.DoesNotContain("marry you", Say(guest, seen));
            Assert.DoesNotContain("our vows", Say(guest, seen));
            Assert.DoesNotContain("You said yes", Say(b, yes));
        }
        Memories.FadeMemories(guest, 84 * 1440);
        Assert.DoesNotContain(seen, guest.Memory);
        for (int i = 0; i < 84; i++) Life.Remember(w, a, "child", $"Child {i}", null, 0.9, 92);
        Assert.Equal(Memories.MILESTONE_CAP, a.Memory.Count(Memories.Milestone));
    }

    [Fact]
    public void AnApologyDoesNotGrowBackAfterReloadAndFading()
    {
        var (w, a, b) = Scene(5101);
        SocialOffers.PerformSocial(w, a, b, "lie");
        SocialOffers.PerformSocial(w, b, a, "challenge_lie");
        Assert.False(SocialOffers.PerformSocial(w, a, b, "apology_for:caught_lie").Refused);
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
        w.Clock.Day += 84;
        a = w.Agents.Single(p => p.Id == a.Id);
        b = w.Agents.Single(p => p.Id == b.Id);
        Memories.FadeMemories(b, 84 * 1440);
        Assert.Contains(b.Memory, m => m.Kind == "caught_lie" && m.Repaired == true);
        Assert.DoesNotContain(SocialOffers.SocialMenuOf(w, a, b).Offers, o => o.Id == "apology_for:caught_lie");
    }

    [Theory]
    [InlineData(5205, 65)]
    [InlineData(5207, 30)]
    public void TheOtherDirectionStillEarnsTrust(int seed, double trust)
    {
        var (w, a, b) = Scene(seed);
        for (var i = 0; i < 10; i++)
        {
            SocialOffers.PerformSocial(w, a, b, "favour");
            w.Clock.Day++;
        }
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        row.Trust = trust;
        Assert.False(SocialOffers.PerformSocial(w, b, a, "favour").Refused);
        Assert.True(row.Trust > trust);
    }

    [Theory]
    [InlineData("low")]
    [InlineData("off")]
    public void AReminderWaitsForTheOrderAndFollowsTheMovedVenue(string level)
    {
        var (w, a, b) = Scene(5406);
        Autonomy.Set(w, a, level);
        Life.Couple(w, a, b, "dating");
        var bond = Life.BondOf(w, a.Id, b.Id)!;
        var item = Happenings.HostGathering(w, a.Id, "invite", "Walk", 1, 1080, 1260, "cinder-green", new[] { b.Id })!;
        bond.MeetingId = item.Id;
        w.Clock.Minute = 1034;
        Assert.Null(SocialStories.Reminder(w));
        w.Clock.Minute++;
        Assert.Equal(item.Id, SocialStories.Reminder(w)?.EventId);
        Assert.Null(a.Action);
        Assert.True(SocialStories.GoToIt(w, item.Id));
        Assert.Equal(item.Id, a.Action?.EventId);
        Assert.Null(SocialStories.Reminder(w));
        Actions.CancelAction(w, a);
        (a.X, a.Z) = (item.X, item.Z);
        Channels.Place(Channels.EnsureChannels(a), new Hearth.Core.Sim.Action { Type = "linger", EventId = item.Id, Remaining = 20 });
        Channels.Mirror(a);
        (item.Covered, item.X, item.Z) = (true, Happenings.PAVILION.X, Happenings.PAVILION.Z);
        Actions.ProgressAction(w, a, 0.05, 0.075);
        Assert.Equal("go", a.Action?.Type);
    }

    [Fact]
    public void ARepairedFeudDoesNotRestartTheSameWeek()
    {
        var (w, a, b) = Scene(5101);
        Life.Couple(w, a, b, "");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.Feud = "enemies";
        SocialModel.Feelings(w, a.Id, b.Id).Resentment = 38;
        SocialModel.Feelings(w, b.Id, a.Id).Resentment = 30;
        var repair = Life.Remember(w, a, "apology_for", "They made amends", b.Id, 0.6, 70);
        SocialModel.NudgeFrom(w, a.Id, b.Id, repair, ("resentment", -18));
        Life.Remember(w, a, "kind", "A later kindness", b.Id, 0.6, 70);
        w.Life!.Minute = Life.Now(w) - 1;
        Life.Tick(w, 1);
        Assert.Equal("", pair.Feud);
        Assert.Contains(w.Life.Log, l => l.Text.Contains("after an apology"));
        Assert.Equal(repair.Id, Assert.Single(Assert.Single(w.Life.RecentReactions!, r => r.Kind == "peace").Causes));
        foreach (var (from, to) in new[] { (a, b), (b, a) })
            SocialModel.Nudge(w, from.Id, to.Id, ("resentment", 90), ("friendship", -90));
        w.Clock.Day += 4;
        Life.Tick(w, 1);
        Assert.Equal("", pair.Feud);
        w.Clock.Day += 2;
        Life.Tick(w, 1);
        Assert.Equal("enemies", pair.Feud);
        Assert.Contains(w.Life.RecentReactions!, r => r.Kind == "feud" && !string.IsNullOrWhiteSpace(r.Line));
    }

    [Fact]
    public void EventSpeechKnowsTheHostAndNeverInventsAnEarlierFestival()
    {
        var (w, a, b) = Scene(5105);
        var item = Happenings.HostGathering(w, a.Id, "party", "Mira's house party", 1)!;
        foreach (var state in new[] { "planned", "on" })
        {
            item.State = state;
            for (int i = 0; i < 100; i++)
            {
                var topic = new TopicOption("event", "Talk", 1, item.Id);
                Assert.DoesNotContain("Mira's", Lines.Say(w, a, b, topic, i).Line);
                Assert.DoesNotContain("Glad you came", Lines.Say(w, b, a, topic, i).Line);
                var line = Lines.Say(w, w.Agents[1], w.Agents[4], topic, i).Line;
                Assert.DoesNotContain("Best the", line);
                Assert.DoesNotContain("Last time's", line);
            }
        }
        w.Clock.Day = 3;
        var lie = SocialOffers.SocialMenuOf(w, a, b).Offers.Single(o => o.Id == "lie");
        Assert.DoesNotContain("market", lie.Label);
        Assert.DoesNotContain("last spring", SocialOffers.PerformSocial(w, a, b, "tell_secret").Line);
        Assert.DoesNotContain("last spring", SocialModel.SharedGroup(w, a.Id, b.Id)!.Chat!.Line);
    }

    [Fact]
    public void PavilionWeddingNotifiesAndRemembersTheRealPlace()
    {
        var (w, a, b) = Scene(5314);
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.Union = "engaged";
        var day = Enumerable.Range(1, 90).First(d => Weathers.WeatherAt(w.Seed, d, 1080).Wet);
        var guest = w.Agents.First(p => p != a && p != b);
        var item = Happenings.HostGathering(w, a.Id, "wedding", "Our wedding", day, 1080, 1260,
            "cinder-green", new[] { b.Id, guest.Id })!;
        pair.MeetingId = item.Id;
        (w.Clock.Day, w.Clock.Minute) = (day, 1035);
        Live.Tick(w);
        Assert.Equal("the pavilion", item.Place);
        Assert.Contains(Actions.TakeNotices(w), text => text.Contains("pavilion"));
        w.Clock.Minute = 1080;
        Happenings.Advance(w);
        foreach (var p in new[] { a, b, guest }) (p.X, p.Z) = (item.X, item.Z);
        Live.Tick(w);
        w.Clock.Minute += 6;
        Live.Tick(w);
        Assert.Contains(a.Memory, m => m.Kind == "married" && m.Text.Contains("pavilion"));
    }

    [Fact]
    public void EightyFourDaysKeepBoundedPersonalMemoriesAndRecentAccounts()
    {
        var w = Worlds.CreateLane(5101);
        w.Clock.TimeScale = 9;
        var peak = 0;
        for (int day = 0; day < 84; day++)
        {
            SimLoop.Simulate(w, 1440 / w.Clock.TimeScale);
            foreach (var a in w.Agents)
            {
                peak = Math.Max(peak, a.Memory.Count);
                Assert.True(a.Memory.Count <= 16 + Memories.NOTABLE_CAP + Memories.MILESTONE_CAP);
                Assert.DoesNotContain(a.Memory, m => m.Participants?.Count > 2 && Memories.Milestone(m));
            }
            if (day % 14 == 13)
            {
                var total = Economy.LedgerTotals.AllTime(w.Economy);
                w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
                Assert.Equal(total, Economy.LedgerTotals.AllTime(w.Economy));
            }
        }
        output.WriteLine($"RUN 84 days peak memories={peak} retained={w.Economy.Ledger.Count} archived={w.Economy.Archived?.Entries}");
        Assert.True(w.Economy.Archived?.Entries > 0);
        Assert.True(w.Economy.Ledger.Count < 1200);
    }

    [Fact]
    public void ArchivedLedgerKeepsAllAmountsAndRecentDetailAfterReload()
    {
        var (w, _, _) = Scene(5101);
        for (var day = 1; day <= 84; day++)
        {
            var at = day * 86400;
            w.Economy.Ledger.Add(new Economy.WageEntry { At = at, Marks = day, SimSeconds = 3600, HouseholdId = "ash" });
            w.Economy.Ledger.Add(new Economy.RentEntry { At = at, Marks = 20, Unpaid = 5 });
            w.Economy.Ledger.Add(new Economy.SpendEntry { At = at, Marks = 3 });
            var total = Economy.LedgerTotals.AllTime(w.Economy);
            w.Economy = Economy.LedgerTotals.Compact(w.Economy, at);
            Assert.Equal(total, Economy.LedgerTotals.AllTime(w.Economy));
            Assert.True(w.Economy.Ledger.Count <= 24);
        }
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
        Assert.Equal(Economy.LedgerTotals.AllTime(w.Economy), Economy.LedgerTotals.AllTime(copy.Economy));
        Assert.Equal(84, copy.Economy.Ledger.OfType<Economy.WageEntry>().Last().Marks);
    }
}
