using System;
using System.Linq;
using System.Collections.Generic;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

public class BondLedgerTests(ITestOutputHelper log)
{
    [Fact]
    public void SavingPrunesOnlyContributionsBelowTheLoadThreshold()
    {
        var w = ReactionTests.Calm(501);
        var row = SocialModel.Feelings(w, "mira", "jonah");
        BondChange Change(string id, double affinity) => new()
        {
            Holder = "mira", Affinity = affinity,
            Chain = new() { new Memory { Id = id, Text = "A conversation" } }
        };
        row.Contributions = new() { Change("faded", -0.00009), Change("kept", 0.0001) };
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed"));
        Assert.Equal("kept", Assert.Single(row.Contributions!).Chain[0].Id);
        var copy = SocialModel.Feelings(loaded, "mira", "jonah");
        Assert.Equal("kept", Assert.Single(copy.Contributions!).Chain[0].Id);
    }

    [Fact]
    public void DecisionChangesWithoutTheNamedEvidence()
    {
        for (int seed = 1; seed <= 300; seed++)
        {
            var w = ReactionTests.Calm(seed);
            var a = w.Agents.First(p => p.Id == "jonah");
            var b = w.Agents.First(p => p.Id == "nia");
            var row = SocialModel.Feelings(w, a.Id, b.Id);
            var reverse = SocialModel.Feelings(w, b.Id, a.Id);
            reverse.Resentment = 43;
            reverse.Friendship = 20;
            reverse.Contributions = null;
            row.Contributions = null;
            row.Friendship = 25;
            row.Trust = 44;
            row.Resentment = 35;
            var harm = Life.Remember(w, a, "argument", "We had a row", b.Id, -0.6, 55);
            SocialModel.NudgeFrom(w, a.Id, b.Id, harm, ("resentment", 12 + seed % 20), ("trust", -8));
            var unrelated = Life.Remember(w, a, "gift", "A present", b.Id, 0.9, 90);
            SocialModel.NudgeFrom(w, a.Id, b.Id, unrelated, ("closeness", 6));
            ReactionRecord Last() => w.Life!.RecentReactions![^1];
            DirectedFeelings Remove(Memory expected)
            {
                Assert.Equal(expected.Id, Assert.Single(Last().Causes));
                return BondLedger.Without(row, row.Contributions!.Where(c => Last().Causes.Contains(c.Chain[0].Id!)));
            }
            ReactionHistory.Record(w, a, b, "away", -1);
            Assert.True(Remove(harm).Resentment < Reactions.SORE);
            BondLedger.Feud(w, a, b, row, reverse, "rivals");
            Assert.True((Remove(harm).Resentment + reverse.Resentment) / 2 < 44);
            reverse.Resentment = 0;
            ReactionHistory.Record(w, a, b, "argue", -1);
            Assert.True(Remove(harm).Resentment < 40);
            var preview = new OfferPreview(w, b, a);
            Assert.NotNull(preview.Refusal("confide"));
            BondLedger.Refusal(w, b, a, "confide", ReactionHistory.Record(w, a, b, "refuse", -1));
            Assert.Null(preview.WithFeelings("confide", Remove(harm)));
            var home = new Household { MemberIds = new() { a.Id } };
            Hearth.Core.Sim.Relationships.ShiftAffinity(w, a.Id, b.Id, 10 - Hearth.Core.Sim.Relationships.AffinityBetween(w, a.Id, b.Id));
            var pending = new List<BondChange>();
            BondLedger.Pending(w, pending, a.Id, b.Id, ("trust", -2));
            BondLedger.PendingAffinity(w, pending, b.Id, a.Id, -6);
            BondLedger.Commit(w, a.Id, b.Id, harm, pending);
            BondLedger.Door(w, b, home, a);
            Assert.Equal(harm.Id, Assert.Single(Last().Causes));
            Assert.True(Hearth.Core.Sim.Relationships.AffinityBetween(w, a.Id, b.Id) - row.Contributions!.Single(c => c.Chain[0].Id == harm.Id).Affinity >= Households.WELCOME_AFFINITY);
            row.Resentment = 35;
            reverse.Resentment = 30;
            row.Contributions = null;
            var apology = Life.Remember(w, a, "apology_for", "They apologized", b.Id, 0.6, 55);
            SocialModel.NudgeFrom(w, a.Id, b.Id, apology, ("resentment", -15));
            var peace = BondLedger.Feud(w, a, b, row, reverse, "", true);
            SocialStories.FeudChanged(w, new PairBond(), a, b, "", false, peace);
            Assert.Contains("after an apology", peace!.Line);
            Assert.True((Remove(apology).Resentment + reverse.Resentment) / 2 >= 28);
            row.Resentment = 0;
            row.Contributions = null;
            SocialModel.NudgeFrom(w, a.Id, b.Id, unrelated, ("friendship", 48 + seed % 10));
            ReactionHistory.Record(w, a, b, "warm", 1);
            Assert.True(Remove(unrelated).Friendship < 72);
            ReactionHistory.Record(w, a, b, "comfort", 1);
            Assert.True(Remove(unrelated).Friendship < 45);
            row.Friendship = 12;
            row.Contributions = null;
            var slight = Life.Remember(w, a, "insult", "A remark", b.Id, -0.6, 44, participants: new() { b.Id, a.Id });
            SocialModel.NudgeFrom(w, a.Id, b.Id, slight, ("friendship", -8));
            a.Needs.Social = 65;
            Assert.Contains("remark", SocialStories.NotNow(w, a, b));
            a.Needs.Social = 85;
            Assert.DoesNotContain("remark", SocialStories.NotNow(w, a, b));
            a.Needs.Hunger = 5;
            Assert.Contains("eat first", SocialStories.NotNow(w, a, b));
            a.Needs.Energy = 5;
            Assert.Contains("eyes open", SocialStories.NotNow(w, a, b));
        }
    }

    [Fact]
    public void RetainedHistorySurvivesHealingFadingAndReload()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var b = w.Agents[1];
        var teller = w.Agents[2];
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        row.Contributions = null;
        row.Resentment = 0;
        var source = Life.Remember(w, teller, "argument", "A row", b.Id, -0.6, 50);
        var heard = Life.Remember(w, a, "heard", "I heard about a row", b.Id, -0.3, 25, null, teller.Id, source.Id);
        SocialModel.NudgeFrom(w, a.Id, b.Id, heard, ("resentment", 60));
        SocialModel.Nudge(w, a.Id, b.Id, ("resentment", -12));
        Assert.Equal(48, Assert.Single(row.Contributions!).Resentment, 5);
        a.Memory.Clear();
        teller.Memory.Clear();
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        var restored = SocialModel.Feelings(loaded, a.Id, b.Id);
        Assert.Equal(source.Text, Assert.Single(restored.Contributions!).Chain.Last().Text);
        for (var i = 0; i < 12; i++)
        {
            w.Clock.Day++;
            var m = Life.Remember(w, a, "argument", $"Row {i}", b.Id, -0.5, 25);
            SocialModel.NudgeFrom(w, a.Id, b.Id, m, ("resentment", 1));
        }
        Assert.Equal(8, row.Contributions!.Count);
    }

    [Fact]
    public void GossipThatCrossesTheThresholdLeadsBackToTheTeller()
    {
        foreach (var seed in Seeds)
        {
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            StartWithGossip(w);
        }
    }

    // Exercise the same lane twice. Keep the unprompted denominator independent
    // of the controlled scene so quiet seeds cannot silently skip the source check.
    static void StartWithGossip(World w)
    {
        var a = w.Agents.First(p => p.Id == "jonah");
        var b = w.Agents.First(p => p.Id == "nia");
        var teller = w.Agents.First(p => p.Id == "adele");
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        (row.Friendship, row.Resentment, row.Contributions) = (20, 39, null);
        var reverse = SocialModel.Feelings(w, b.Id, a.Id);
        (reverse.Familiarity, reverse.Resentment) = (50, 0);
        var original = Life.Remember(w, teller, "turned_away", "Nia didn't ask me in", b.Id, -0.35, 34);
        var position = (teller.X, teller.Z);
        (a.X, a.Z, teller.X, teller.Z) = (0, 0, -1, 0);
        Chatter.Apply(w, teller, a, new("gossip", "Pass it on", 1, b.Id, original.Id), "lands", true);
        (teller.X, teller.Z) = position;
        ReactionTests.Stand(a, 0, 0);
        ReactionTests.Stand(b, 4, 0, a);
        a.Yaw = Math.PI / 2;
        Reactions.Tick(w);
        var reaction = w.Life!.RecentReactions!.Single(r => r.Kind == "away" && r.ActorId == a.Id);
        Assert.NotNull(reaction.ResultId);
        var cause = Assert.Single(ReactionHistory.Explain(w, reaction).Causes);
        Assert.Equal(teller.Id, cause.Heard);
        Assert.Equal(original.Id, cause.From?.Id);
        Assert.Equal(original.Text, cause.From?.Text);
        Assert.Equal(39, BondLedger.Without(row, row.Contributions!).Resentment, 6);
    }

    static readonly int[] Seeds = { 7, 42, 12, 15, 24, 33, 52, 68 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FourWeeksOfDecisions(bool startWithGossip)
    {
        int total = 0, named = 0, gossip = 0;
        foreach (var seed in Seeds)
        {
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            if (startWithGossip) StartWithGossip(w);
            w.Clock.TimeScale = 9;
            ReactionRecord? last = null;
            int count = 0, covered = 0, heard = 0, dates = 0, prompt = 0, missed = 0, peak = 0;
            var kinds = new Dictionary<string, int>();
            var missing = new HashSet<string>();
            for (var minute = 0; minute < 28 * 1440; minute++)
            {
                SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
                foreach (var agent in w.Agents) peak = Math.Max(peak, agent.Memory.Count);
                if (w.Life!.RecentReactions is not { Count: > 0 } records || records[^1] == last) continue;
                for (int i = records.Count - 1; i >= 0 && records[i] != last; i--)
                {
                    var r = records[i];
                    if (r.Kind == "date_kept") { dates++; if (r.At % 1440 < 1081) prompt++; }
                    if (r.Kind == "missed_meeting") missed++;
                    if (r.Kind is not ("away" or "argue" or "feud" or "peace" or "rift" or "triangle" or "jealous" or "reconcile" or "breakup") &&
                        !(r.Kind == "refuse" && r.Basis is "mood" or "accumulated" or "bond" or "direct")) continue;
                    if (r.Kind != "away") count++;
                    var key = r.Kind + "/" + r.Basis + (r.Causes.Count > 0 ? "+" : "-");
                    kinds[key] = kinds.GetValueOrDefault(key) + 1;
                    if (r.Causes.Count == 0)
                    {
                        if (r.Kind == "away" && missing.Add(r.ActorId + "/" + r.TargetId))
                        {
                            var row = SocialModel.Feelings(w, r.ActorId, r.TargetId);
                            log.WriteLine($"Unexplained {seed} day {w.Clock.Day} {r.ActorId}/{r.TargetId} resentment {row.Resentment} from {string.Join(", ", (row.Contributions ?? new()).Select(c => $"{c.Chain[0].Kind} {c.Resentment:F1}"))}");
                        }
                        continue;
                    }
                    if (r.Kind != "away") covered++;
                    if (r.Basis == "bond")
                        foreach (var c in ReactionHistory.Explain(w, r).Causes)
                        {
                            var kept = w.Agents.Single(a => a.Id == c.HolderId).Memory.Find(m => m.Id == c.Id);
                            Assert.True(kept != null && kept.Repaired != true && kept.Text == c.Text,
                                $"Seed {seed} day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)}: {r.ActorId} {r.Kind} {r.TargetId} at {r.At:F1} (now {Life.Now(w):F1}) because {c.HolderId} {c.Id} \"{c.Text}\"; " +
                                (kept == null ? "no longer remembered" : $"now \"{kept.Text}\", repaired {kept.Repaired}"));
                        }
                    var t = ReactionHistory.Explain(w, r);
                    var via = t.Causes.Any(c => c.Heard != null && c.From?.Text != null);
                    foreach (var link in t.Causes.Where(c => c.Heard != null))
                    {
                        Assert.Equal(link.Heard, link.From?.HolderId);
                        Assert.False(string.IsNullOrWhiteSpace(link.From?.Text));
                    }
                    if (via) heard++;
                    if (covered <= 3 || via && heard <= 2)
                    {
                        string Name(string id) => Family.NameOf(w, id);
                        string Show(MemoryLink m) => $"{Name(m.HolderId)} ({m.Day} {m.Minute:0}) {m.Text}" + (m.From == null ? "" : " via " + Show(m.From));
                        log.WriteLine($"Seed {seed} day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)} {Name(t.ActorId)} {t.Kind} {Name(t.TargetId)} {t.Line} {t.Heading} {string.Join(" / ", t.Causes.Select(Show))} {t.Note} {t.Journal?.Text}");
                    }
                }
                last = records[^1];
            }
            Assert.InRange(peak, 0, 16 + Memories.NOTABLE_CAP + Memories.MILESTONE_CAP);
            log.WriteLine($"Lane {seed} dates={prompt}/{dates} missed={missed} peak={peak}");
            log.WriteLine($"Seed {seed}: {covered}/{count}, hearsay {heard}. {string.Join(", ", kinds)}");
            if (startWithGossip) Assert.True(heard > 0, $"Missing gossip chain for seed {seed}");
            total += count;
            named += covered;
            gossip += heard;
        }
        log.WriteLine($"Four weeks (gossip scene {startWithGossip}): {named}/{total}, hearsay {gossip}");
        // This is a fidelity check, not a quota that rewards speculative causes.
        Assert.InRange(named, 1, total);
        if (startWithGossip) Assert.True(gossip >= Seeds.Length);
    }
}
