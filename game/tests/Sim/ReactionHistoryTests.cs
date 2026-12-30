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
        Assert.Empty(thread.Causes);
        Assert.Equal("accumulated", thread.Basis);
        Assert.Null(Journal.Because(w, a, b));
        Assert.Contains("straight through", thread.Journal!.Text);

        Assert.Equal(0, thread.X);
    }

    [Fact]
    public void HearsayStillFindsTodaysEntryWhenTheTellerForgets()
    {
        var (w, a, b) = Pair();
        var teller = w.Agents.Single(p => p.Id == "mira");
        var source = Life.Remember(w, teller, "broken_promise", "Never came by", b.Id, -0.6, 55);
        var relay = w.Agents.First(p => p != a && p != b && p != teller);
        var middle = Life.Remember(w, relay, "heard", "A promise", b.Id, -0.6, 55, heard: teller.Id, from: source.Id);
        var heard = Life.Remember(w, a, "betrayed_secret", "Heard about a promise", b.Id, -0.4, 24,
            heard: relay.Id, from: middle.Id, participants: new() { b.Id, a.Id });
        heard.Told = "betrayed_secret";
        b.X = 1;
        SocialModel.Feelings(w, a.Id, b.Id).Friendship = 80;
        SocialModel.Feelings(w, a.Id, b.Id).Trust = 80;
        SocialModel.Feelings(w, a.Id, b.Id).Resentment = 0;
        Assert.True(SocialOffers.PerformSocial(w, b, a, "favour").Refused);
        relay.Memory.Clear();
        MemoryLink Link() => ReactionHistory.Recent(w, a.Id).Single(r => r.Kind == "refuse").Causes.Single();
        Assert.Equal(middle.Text, Link().From!.Text);
        Assert.Equal(relay.Id, Link().Heard);
        Assert.Equal(source.Text, Link().From!.From!.Text);
        var copy = heard;
        a.Memory.Remove(copy);
        Assert.True(Link().Missing);
        Assert.Equal(copy.Text, Link().Text);
        Assert.Equal(source.Text, Link().From!.From!.Text);
        Assert.Equal("−", Link().Sign);
        teller.Memory.Remove(source);
        Assert.True(Link().From!.Missing);
        Assert.NotNull(Link().From!.From!.Journal);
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
        SocialModel.Feelings(w, a.Id, b.Id).Friendship = 80;
        var cause = Life.Remember(w, a, "broken_promise", "Never came by", "mira", -1, 80);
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
        Assert.Null(Journal.Because(w, a, b));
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
        Assert.Equal("No single reason", r.Heading);
        Assert.Empty(r.Causes);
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

    [Fact]
    public void CounterfactualRefusalsAcrossThreeHundredSeeds()
    {
        int checkedOffers = 0, refused = 0, named = 0, joint = 0, bonds = 0;
        for (var seed = 1; seed <= 300; seed++)
        {
            var w = ReactionTests.Calm(seed);
            var a = w.Agents.Single(p => p.Id == "nia");
            var b = w.Agents.Single(p => p.Id == "jonah");
            b.X = a.X + 1;
            var random = new Random(seed);
            var row = SocialModel.Feelings(w, b.Id, a.Id);
            row.Trust = random.Next(100);
            row.Friendship = random.Next(100);
            foreach (var kind in new[] { "argument", "offended" })
            {
                var eventMemory = Life.Remember(w, b, kind, kind, a.Id, -0.6, 50);
                SocialModel.NudgeFrom(w, b.Id, a.Id, eventMemory, ("trust", -random.Next(2, 15)),
                    ("friendship", -random.Next(3, 18)), ("resentment", random.Next(1, 14)));
            }
            b.Needs.Social = random.Next(100);
            b.Needs.Energy = random.Next(10, 100);
            b.Traits.Sociability = random.NextDouble();
            var other = w.Agents.First(p => p != a && p != b);
            var ids = new[] { "chat","leave","join","joke","walk","sit","meal","kind","confide","opening","fond","argue",
                "apology","kiss","partner","movein","breakup","play","gift","present","child","adopt","propose","plan_date",
                "wedding","favour","tell_secret","keep_secret","lie","challenge_lie","insult","apology_for:insult",
                "warn:" + other.Id,"introduce:" + other.Id,"betray_secret:" + other.Id };
            var remembered = b.Memory.ToList();
            foreach (var kind in new[] { "argument", "turned_away", "saw_row", "caught_lie", "betrayed_secret" })
            {
                b.Memory.Clear();
                if (seed % 5 == 0) b.Memory.AddRange(remembered);
                b.Life!.Moodlets.Clear();
                Life.Remember(w, b, kind, kind, a.Id, -1, random.Next(10, 90));
                if (seed % 2 == 0) Life.Remember(w, b, "broken_promise", "A promise", other.Id, -0.6, 50);
                if (seed % 3 == 0) Life.AddMoodlet(w, b, "event", "Jealous", -12, "angry", 90);
                Moods.Refresh(w, b);
                foreach (var id in ids.Concat(SocialOffers.SocialMenuOf(w, a, b).Offers.Select(o => o.Id)).Distinct())
                {
                    if (id is "leave" or "join" || !Grown.Allows(a, b, id)) continue;
                    checkedOffers++;
                    var reply = SocialOffers.AnswerOffer(w, a, b, id);
                    if (reply.Kind != "refuse") continue;
                    refused++;
                    var causes = RefusalEvidence.Causes(w, a, b, id, reply);
                    if (causes.Count == 0)
                    {
                        var record = new ReactionRecord { Basis = reply.Busy ? "busy" : "accumulated" };
                        BondLedger.Refusal(w, a, b, id, record);
                        if (record.Causes.Count == 0) continue;
                        bonds++;
                        var removed = row.Contributions!.Where(c => record.Causes.Contains(c.Chain[0].Id!)).ToArray();
                        var live = (DirectedFeelings)row.ShallowCopy();
                        bool RefusesWithout(System.Collections.Generic.IEnumerable<BondChange> set)
                        {
                            var test = BondLedger.Without(live, set);
                            foreach (var axis in DirectedFeelings.FEELINGS) row[axis] = test[axis];
                            var result = SocialOffers.AnswerOffer(w, a, b, id);
                            foreach (var axis in DirectedFeelings.FEELINGS) row[axis] = live[axis];
                            return result.Kind == "refuse";
                        }
                        Assert.False(RefusesWithout(removed), $"seed {seed}, {kind}, {id}");
                        foreach (var c in removed) Assert.True(RefusesWithout(removed.Where(x => x != c)));
                        continue;
                    }
                    named++;
                    var original = b.Memory;
                    bool StillRefuses(System.Collections.Generic.IEnumerable<Memory> remove)
                    {
                        var before = (DirectedFeelings)row.ShallowCopy();
                        var trial = BondLedger.Without(before, (row.Contributions ?? new()).Where(c =>
                            remove.Any(m => m.Id == c.Chain[0].Id)));
                        foreach (var axis in DirectedFeelings.FEELINGS) row[axis] = trial[axis];
                        b.Memory = original.Except(remove).ToList();
                        Moods.Refresh(w, b);
                        var answer = SocialOffers.AnswerOffer(w, a, b, id);
                        foreach (var axis in DirectedFeelings.FEELINGS) row[axis] = before[axis];
                        b.Memory = original;
                        Moods.Refresh(w, b);
                        return answer.Kind == "refuse";
                    }
                    Assert.False(StillRefuses(causes), $"seed {seed}, {kind}, {id}");
                    if (causes.Count > 1)
                    {
                        joint++;
                        foreach (var cause in causes) Assert.True(StillRefuses(causes.Where(m => m != cause)));
                    }
                }
            }
        }
        Assert.True(bonds > 0);
        Console.WriteLine($"300 seeds, {checkedOffers} answers, {refused} refusals, {named} direct or mood, {joint} joint, {bonds} bond");
        Assert.True(named > 0 && joint > 0);
    }
}
