using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class ReactionHistoryTests
{
    static (World, Agent, Agent) Pair()
    {
        var world = ReactionTests.Calm();
        var a = world.Agents.Single(p => p.Id == "jonah");
        var b = world.Agents.Single(p => p.Id == "nia");
        ReactionTests.Stand(a, 0, 0);
        ReactionTests.Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        var row = SocialModel.Feelings(world, a.Id, b.Id);
        (row.Friendship, row.Resentment) = (15, 60);
        var back = SocialModel.Feelings(world, b.Id, a.Id);
        (back.Friendship, back.Resentment, back.Familiarity) = (45, 0, 60);
        return (world, a, b);
    }

    [Fact]
    public void LaterAndOppositeGrievancesCannotRewriteTheSnub()
    {
        var (w, a, b) = Pair();
        Life.Remember(w, b, "argument", "A row", a.Id, -1, 95);
        var cause = Life.Remember(w, a, "broken_promise", "Never came by", b.Id, -0.7, 50);
        Life.Remember(w, a, "offended", "A slight", b.Id, -0.2, 20);
        Reactions.Tick(w);
        Life.Remember(w, a, "argument", "A later row", b.Id, -1, 100);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        var thread = ReactionHistory.Recent(loaded, a.Id).Single(r => r.Kind == "away");
        Assert.Equal(2, thread.Causes.Count);
        Assert.Equal(cause.Id, thread.Causes[0].Id);
        Assert.Contains("promise", Journal.Because(w, a, b)!.Value.Clause);
        Assert.Contains("straight through", thread.Journal!.Text);
        Assert.NotNull(thread.Causes[0].Journal);
        Assert.Equal(0, thread.X);
    }

    [Fact]
    public void HearsayStillFindsTodaysEntryWhenTheTellerForgets()
    {
        var (w, a, b) = Pair();
        var teller = w.Agents.Single(p => p.Id == "mira");
        var source = Life.Remember(w, teller, "broken_promise", "Never came by", b.Id, -0.6, 55);
        Life.Remember(w, a, "heard", "Heard about a promise", b.Id, -0.4, 24, heard: teller.Id, from: source.Id);
        Reactions.Tick(w);
        MemoryLink Link() => ReactionHistory.Recent(w, a.Id).Single(r => r.Kind == "away").Causes.Single();
        Assert.Equal(teller.Id, Link().Heard);
        Assert.Equal(source.Text, Link().From!.Text);
        var copy = a.Memory.Single(m => m.Heard == teller.Id);
        a.Memory.Remove(copy);
        Assert.True(Link().Missing);
        Assert.Equal(copy.Text, Link().Text);
        Assert.Equal(source.Text, Link().From!.Text);
        Assert.Equal("−", Link().Sign);
        teller.Memory.Remove(source);
        Assert.True(Link().From!.Missing);
        Assert.NotNull(Link().From!.Journal);
        a.Memory.Clear();
        Assert.True(Link().Missing);
        Assert.Null(Journal.Because(w, a, b));
    }

    [Fact]
    public void OldSaveHasNoHistory()
    {
        var (w, a, _) = Pair();
        var raw = SaveFormat.SaveWorld(w);
        Assert.DoesNotContain("recentReactions", raw);
        Assert.Empty(ReactionHistory.Recent(SaveFormat.LoadWorld(raw), a.Id));
    }

    [Fact]
    public void RefusalFollowsTheActualMoodEvenWithAStrongerGrievance()
    {
        var (w, a, b) = Pair();
        var cause = Life.Remember(w, a, "broken_promise", "Never came by", "mira", -0.7, 60);
        Life.Remember(w, a, "turned_away", "A rejection", b.Id, -1, 100);
        a.Life!.Feeling = new Emotion { Name = "angry", Strength = 0.8 };
        a.Life.Shown = Moods.Compute(w, a);
        var line = new OfferPreview(w, b, a).Refusal("chat");
        var answer = SocialOffers.PerformSocial(w, b, a, "chat");
        Assert.True(answer.Refused);
        Assert.Equal(line, answer.Line);
        var thread = ReactionHistory.Recent(w, a.Id).Single();
        Assert.Equal(cause.Id, Assert.Single(thread.Causes).Id);
        Assert.Contains(Life.First(w.Agents.Single(p => p.Id == "mira")), Journal.Because(w, a, b)!.Value.Clause);
    }

    [Fact]
    public void TiredRefusalDoesNotBlameAnUnrelatedArgument()
    {
        var (w, a, b) = Pair();
        Life.Remember(w, a, "argument", "A row", b.Id, -1, 100);
        a.Needs.Energy = 10;
        Assert.True(SocialOffers.PerformSocial(w, b, a, "chat").Refused);
        Assert.Empty(ReactionHistory.Recent(w, a.Id).Single().Causes);
        Assert.Null(Journal.Because(w, a, b));
    }

    [Theory]
    [InlineData("chat")]
    [InlineData("confide")]
    [InlineData("apology")]
    [InlineData("child")]
    public void PreviewIsReadOnlyAndMatchesLive(string id)
    {
        var (w, a, b) = Pair();
        a.Motives = null;
        var before = SaveFormat.SaveWorld(w, "fixed");
        var preview = new OfferPreview(w, b, a).Refusal(id);
        Assert.Equal(before, SaveFormat.SaveWorld(w, "fixed"));
        var result = SocialOffers.PerformSocial(w, b, a, id);
        Assert.Equal(result.Refused ? result.Line : null, preview);
    }

    [Fact]
    public void FullSocialNeedAndLaterGrievanceAreSeparate()
    {
        var (w, a, b) = Pair();
        a.Needs.Social = 80;
        Life.Remember(w, a, "offended", "A slight", b.Id, -0.15, 20);
        Assert.True(SocialOffers.PerformSocial(w, b, a, "chat").Refused);
        var thread = ReactionHistory.Recent(w, a.Id).Single();
        Assert.Equal("none", thread.Basis);
        Assert.Empty(thread.Causes);
        w.Clock.Minute++;
        Life.Remember(w, b, "broken_promise", "Never came", a.Id, -0.8, 60);
        Assert.Contains("promise", Journal.Because(w, a, b)!.Value.Clause);
    }

    [Fact]
    public void ActiveMoodIncludesEventsAlongsideMemories()
    {
        var (w, a, b) = Pair();
        var m = Life.Remember(w, a, "argument", "A row", b.Id, -0.55, 20);
        a.Life!.Feeling = new Emotion { Name = "angry", Strength = 0.8 };
        a.Life.Shown = new()
        {
            new Moodlet { Source = "memory", Id = m.Id!, Value = -2.2, Emotion = "angry" },
            new Moodlet { Label = "Jealous", Value = -12, Emotion = "angry" }
        };
        Assert.True(SocialOffers.PerformSocial(w, b, a, "chat").Refused);
        var r = ReactionHistory.Recent(w, a.Id).Single();
        Assert.Equal("mood", r.Basis);
        Assert.Equal("Partly because", r.Heading);
        Assert.Contains("Jealous", r.MoodLabels);
    }

    [Fact]
    public void ArgumentHasItsOwnJournalAndLocation()
    {
        var (w, a, b) = Pair();
        Life.OnAccepted(w, a, b, "argue");
        var r = ReactionHistory.Recent(w, a.Id).Single();
        Assert.NotNull(r.Journal);
        Assert.Equal(a.X, w.Life!.Journal!.Today.Single(e => e.Id == r.Journal.Id).X);
    }

    [Fact]
    public void UnchangedReadsReuseThreadsAndStayWithinAllocationBudget()
    {
        var (w, a, b) = Pair();
        while (w.Agents.Count < 20)
        {
            var extra = (Agent)b.ShallowCopy();
            extra.Id = "extra" + w.Agents.Count;
            w.Agents.Add(extra);
        }
        SocialModel.EnsureSociety(w);
        Life.Remember(w, a, "broken_promise", "Never came", b.Id, -0.7, 60);
        for (var i = 0; i < 64; i++) Life.OnAccepted(w, a, b, "argue");
        var view = ReactionHistory.Recent(w, a.Id);
        var menu = SocialOffers.SocialMenuOf(w, a, b);
        var offers = menu.Offers;
        void Read()
        {
            Assert.Same(view, ReactionHistory.Recent(w, a.Id));
            var preview = new OfferPreview(w, a, b, menu);
            foreach (var offer in offers) preview.Refusal(offer.Id);
        }
        Read();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Read();
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / 1000;
        Console.WriteLine($"Recent and {offers.Count} previews: {timer.Elapsed.TotalMilliseconds / 1000:F4} ms, {bytes} bytes per capture");
        Assert.InRange(bytes, 0, 20000);
    }
}
