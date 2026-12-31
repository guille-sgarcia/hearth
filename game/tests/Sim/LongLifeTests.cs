using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class LongLifeTests(ITestOutputHelper output)
{
    static (World W, Agent A, Agent B) Partners(int seed)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        var a = w.Agents.Single(p => p.Id == "maren");
        var b = w.Agents.Single(p => p.Id == "tess");
        foreach (var person in w.Agents)
        {
            Actions.CancelAction(w, person);
            (person.X, person.Z, person.Story) = (person == a ? 10 : person == b ? 11 : 55, 0, 0);
            person.Needs = SimulateTests.N(90, 90, 90, 90);
        }
        w.Clock.Minute = 1080;
        Life.Couple(w, a, b, "partners");
        Life.BondOf(w, a.Id, b.Id)!.PartnersSince = Life.Now(w) - 5 * 1440;
        return (w, a, b);
    }

    [Fact]
    public void AConfessionIsLocalAndLeadsToAConversationAndARecordedChoice()
    {
        for (int seed = 5101; seed < 5401; seed++) CheckConfession(seed);
    }

    static void CheckConfession(int start)
    {
        var (w, a, b) = Partners(start);
        var admirer = w.Agents.First(p => p.Role != "player" && p != b && LifeStages.RomanceFits(w, p, a));
        (admirer.X, admirer.Z) = (9, 0);
        b.X = 50;
        var row = SocialModel.Feelings(w, admirer.Id, a.Id);
        row.Friendship = 85;
        row.Attraction = 30;
        var affection = Life.Remember(w, admirer, "flirt", "We flirted", a.Id, 0.5, 55);
        SocialModel.NudgeFrom(w, admirer.Id, a.Id, affection, ("attraction", 55));
        // Find a compatible pair without making every seed force the same triangle.
        for (int seed = start; seed < start + 50 && w.Life!.Moments == null; seed++)
        {
            w.Seed = seed;
            Live.Tick(w);
        }
        var admission = Assert.Single(w.Life!.RecentReactions!, r => r.Kind == "triangle" && r.ActorId == admirer.Id);
        Assert.Equal(affection.Id, Assert.Single(admission.Causes));
        Assert.True(BondLedger.Without(row, row.Contributions!.Where(c => c.Chain[0].Id == affection.Id)).Attraction < 34);
        Assert.DoesNotContain(b.Memory, m => m.Kind == "jealous");
        (b.X, b.Z) = (11, 0);
        w.Clock.Minute += 15;
        Live.Tick(w);
        var hurt = Assert.Single(b.Memory, m => m.Kind == "jealous");
        var rift = Assert.Single(w.Life.RecentReactions!, r => r.Kind == "rift");
        var jealousy = Assert.Single(w.Life.RecentReactions!, r => r.Kind == "jealous");
        Assert.Equal(a.Memory.Single(m => m.Kind == "admission").Id, Assert.Single(jealousy.Causes));
        Assert.Contains(hurt.Id!, rift.Causes);
        Assert.Contains(Life.First(admirer), rift.Line!);
    }

    [Fact]
    public void TheSameBrokenPromiseCanBeMendedOrEndInAnActualBreakup()
    {
        int mended = 0, parted = 0;
        foreach (var seed in Enumerable.Range(5101, 300))
        {
            var (w, a, b) = Partners(seed);
            var wound = Life.Remember(w, a, "broken_promise", "Tess never came", b.Id, -0.7, 65);
            a.Life!.Traits = new() { seed % 2 == 0 ? "forgiving" : "grudge-holder" };
            var row = SocialModel.Feelings(w, a.Id, b.Id);
            row.Trust = row.Closeness = seed % 2 == 0 ? 95 : 30;
            Live.Tick(w);
            var pair = Life.BondOf(w, a.Id, b.Id)!;
            Assert.Equal(wound.Id, pair.Partnership!.ReasonId);
            var before = (DirectedFeelings)row.ShallowCopy();
            var draw = Life.Hash(w, a.Id, "try-again:" + b.Id, 0);
            bool Mends(DirectedFeelings f) => draw < Math.Clamp((f.Trust + f.Closeness - f.Resentment) / 240 +
                (seed % 2 == 0 ? 0.3 : -0.2), 0.12, 0.92);
            var without = BondLedger.Without(before, row.Contributions!.Where(c => c.Chain[0].Id == wound.Id));
            Assert.Contains(w.Life!.RecentReactions!, r => r.Kind == "rift" && r.Causes.Contains(wound.Id!));
            w.Clock.Day += 4;
            Live.Tick(w);
            var decision = Assert.Single(w.Life.RecentReactions!, r => r.Kind is "breakup" or "reconcile");
            Assert.Equal(Mends(before), decision.Kind == "reconcile");
            Assert.Equal(Mends(before) != Mends(without), decision.Causes.Contains(wound.Id!));
            if (pair.Romance == "ex")
            {
                parted++;
                Assert.Equal("breakup", decision.Kind);
                Assert.Contains(wound.Text, decision.Background);
                Assert.NotNull(Moments.View(w, a));
            }
            else
            {
                mended++;
                Assert.True(wound.Repaired);
                Assert.Equal("reconcile", decision.Kind);
            }
        }
        Assert.True(mended > 0 && parted > 0);
    }

    static (World W, Agent A, Agent B, PairBond Pair) SecondChance(int trust = 80, int closeness = 75)
    {
        var (w, a, b) = Partners(5324);
        Assert.True(Life.Hash(w, a.Id, "try-again:" + b.Id, 0) > 0.92);
        Assert.True(Life.Hash(w, a.Id, "second-chance:" + b.Id, 0) > 0.92);
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        var hurt = Life.Remember(w, a, "broken_promise", "Tess never came", b.Id, -0.7, 65);
        pair.Partnership = new() { Hurt = a.Id, ReasonId = hurt.Id, LastIssue = Life.Now(w) - 1440 };
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        row.Trust = trust;
        row.Closeness = closeness;
        SocialStories.RelationshipsTick(w);
        return (w, a, b, pair);
    }

    [Fact]
    public void SecondChanceRequiresBothThresholdsAndOnlyDelaysOneFailedDecision()
    {
        Assert.Equal("ex", SecondChance(79, 75).Pair.Romance);
        Assert.Equal("ex", SecondChance(80, 74).Pair.Romance);
        var (w, a, b, pair) = SecondChance();
        var start = Life.Now(w);
        Assert.Equal(start, pair.Partnership!.SecondChanceAt);
        Assert.Contains(w.Life!.RecentReactions!, r => r.Kind == "second_chance" && r.Line!.Contains("keeping a promise"));
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        Assert.Equal(start, Life.BondOf(loaded, a.Id, b.Id)!.Partnership!.SecondChanceAt);
        w.Clock.Day++;
        SocialStories.RelationshipsTick(w);
        Assert.True(Life.Together(w, a.Id, b.Id));
        w.Clock.Day++;
        SocialStories.RelationshipsTick(w);
        Assert.Equal("ex", pair.Romance);
        Assert.Contains(w.Life.RecentReactions!, r => r.Kind == "breakup" && r.Background!.Contains("Tess never came"));
    }

    [Fact]
    public void SecondChanceRemembersTheOpenIssueAfterMemoryEviction()
    {
        var (w, a, b) = Partners(5324);
        var wound = Life.Remember(w, a, "broken_promise", "Tess never came", b.Id, -0.7, 65);
        Live.Tick(w);
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        Assert.Equal(wound.Id, pair.Partnership!.OpenHurt!.Id);
        a.Memory.Remove(wound);
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        row.Trust = row.Closeness = 90;
        w.Clock.Day += 4;
        SocialStories.RelationshipsTick(w);
        Assert.NotNull(pair.Partnership.SecondChanceAt);
        var decision = ReactionHistory.Explain(w, w.Life!.RecentReactions!.Last(r => r.Kind == "second_chance"));
        Assert.Equal("second_chance", Hearth.Hud.HudCapture.CardFor(w, b, "person:" + a.Id)?.LatestDecision?.Kind);
        Assert.Contains("more time", decision.Title("A", "B"));
        Assert.NotNull(decision.Journal);
        Assert.Equal(wound.Text, Assert.Single(decision.Causes).Text);
        Assert.Equal(wound.Day, decision.Causes[0].Day);
        w.Clock.Day += 2;
        SocialStories.RelationshipsTick(w);
        Assert.Contains(w.Life!.RecentReactions!, r => r.Kind == "breakup" && r.Background!.Contains(wound.Text));
    }

    [Theory]
    [InlineData("make_amends")]
    [InlineData("breakup")]
    public void SecondChanceLeavesTheChoiceWithThePlayer(string choice)
    {
        var (w, a, b, pair) = SecondChance();
        w.Agents[0].Role = "resident";
        b.Role = "player";
        Assert.Contains(SocialOffers.SocialMenuOf(w, b, a).Offers, o => o.Id == choice);
        SocialOffers.PerformSocial(w, b, a, choice, ordered: true);
        if (choice == "breakup") Assert.Equal("ex", pair.Romance);
        else
        {
            Assert.Null(pair.Partnership!.Hurt);
            Assert.Equal(1, pair.Partnership.Repairs);
            Assert.True(Life.Together(w, a.Id, b.Id));
        }
    }

    [Fact]
    public void SecondChanceEndsOnAWitnessedKissOrARealKeptPromise()
    {
        var (w, a, b, pair) = SecondChance();
        Reactions.Jealous(w, a, b, w.Agents[0], true, true, null);
        Assert.Equal("ex", pair.Romance);

        (w, a, b, pair) = SecondChance();
        w.Life!.Promises.Add(new Promise { From = b.Id, To = a.Id, Due = Life.Now(w) + 1000 });
        Life.OnGroupClosed(w, new GroupClose(new() { b.Id, a.Id }, new(), "chat") { StartedBy = b.Id, FocusId = a.Id });
        SocialStories.RelationshipsTick(w);
        Assert.Equal(1, pair.Partnership!.Repairs);
        Assert.Null(pair.Partnership.Hurt);
    }

    [Fact]
    public void ThePlayersRelationshipIsNotResolvedForThem()
    {
        var (w, a, b) = Partners(5101);
        w.Agents[0].Role = "resident";
        b.Role = "player";
        Life.Remember(w, a, "broken_promise", "Tess never came", b.Id, -0.8, 80);
        Live.Tick(w);
        Assert.Null(Life.BondOf(w, a.Id, b.Id)!.Partnership?.Hurt);
        Assert.True(Life.Together(w, a.Id, b.Id));
    }

    [Fact]
    public void AWeeklyJournalHasNoRepeatedSentence()
    {
        var w = Worlds.CreateLane(5105);
        Life.Ensure(w);
        for (int day = 1; day <= 8; day++)
        {
            w.Clock.Day = day;
            Journal.Note(w, "confide", 70, "Jonah and Mira spoke frankly", "jonah", "mira");
            Journal.EndDay(w, day);
        }
        Assert.Equal(new[] { 1d, 8d }, w.Life!.Journal!.Days.Select(p => p.Day));
    }

    // HEARTH_LANES=first:count:days. Record each transition once; a new couple
    // arriving already partnered isn't a courtship that happened on this lane.
    [Fact]
    public void FollowTheLane()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_LANES") is not { Length: > 0 } runs) return;
        var args = runs.Split(':').Select(int.Parse).ToArray();
        var couples = new Dictionary<string, int>();
        var early = new Dictionary<string, int>();
        var firsts = new List<int>();
        var ruptures = 0;
        var repairs = 0;
        var both = 0;
        foreach (var seed in Enumerable.Range(args[0], args[1]))
        {
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            w.Clock.TimeScale = 9;
            var start = Life.Now(w);
            var seen = new HashSet<LifeEvent>();
            var records = new HashSet<ReactionRecord>();
            var pairings = new HashSet<string>();
            var month = new HashSet<string>();
            var parties = new HashSet<string>();
            int empty = 0;
            var promotions = new Dictionary<string, double>();
            int first = 0, splits = 0, ruptured = 0, madeUp = 0, triangle = 0, married = 0, joys = 0;
            var peak = 0;
            for (var minute = 0; minute < args[2] * 1440; minute += 10)
            {
                SimLoop.Simulate(w, 10 / w.Clock.TimeScale);
                var day = (int)w.Clock.Day;
                foreach (var item in w.Town!.Events)
                    if (item.State == "over" && item.Kind is "supper" or "party" && parties.Add(item.Id) &&
                        !item.Came.Any(id => id != item.HostId)) empty++;
                foreach (var line in w.Life!.Log)
                {
                    if (!seen.Add(line)) continue;
                    if (line.Text.Contains("are dating") && line.About.Count == 2)
                    {
                        if (first == 0) first = day;
                        var key = string.Join('/', line.About.OrderBy(x => x, StringComparer.Ordinal));
                        pairings.Add(key);
                        if (line.Day <= 28) month.Add(key);
                        joys++;
                    }
                    if (line.Text.Contains("got a raise")) promotions.TryAdd(line.About[0], line.Day);
                    if (line.Text.Contains("broke up")) splits++;
                    if (line.Text.Contains("friends now") || line.Text.Contains("married ")) joys++;
                    if (seed < args[0] + 2 && day <= 28) output.WriteLine($"DIARY {seed} {day}/{Time.FormatClock(line.Minute)} {line.Text}");
                }
                foreach (var r in w.Life.RecentReactions ?? Enumerable.Empty<ReactionRecord>())
                {
                    if (r.At < start || !records.Add(r)) continue;
                    if (r.Kind == "rift") ruptured++;
                    if (r.Kind == "reconcile") madeUp++;
                    if (r.Kind == "triangle") triangle++;
                    if (r.Kind == "married") married++;
                    if (seed < args[0] + 2 && day <= 28 && (SocialStories.Known(r.Kind) || r.Kind is "rift" or "reconcile" or "triangle"))
                        output.WriteLine($"DIARY {seed} {day}/{Time.FormatClock(r.At % 1440)} {r.Kind}: {r.Line}");
                }
                foreach (var a in w.Agents) peak = Math.Max(peak, a.Memory.Count);
            }
            if (first > 0) firsts.Add(first);
            foreach (var key in pairings) couples[key] = couples.GetValueOrDefault(key) + 1;
            foreach (var key in month) early[key] = early.GetValueOrDefault(key) + 1;
            if (ruptured > 0) ruptures++;
            if (madeUp > 0) repairs++;
            if (ruptured > 0 && madeUp > 0) both++;
            output.WriteLine($"RUN {seed} {args[2]}d first={first} couples={string.Join(',', pairings)} rifts={ruptured} repairs={madeUp} splits={splits} triangles={triangle} married={married} joy={joys} empty={empty}/{parties.Count} promotions={string.Join(',', promotions.Select(p => $"{p.Key}:{p.Value}"))} memory={peak} ledger={w.Economy.Ledger.Count}");
            Assert.InRange(peak, 0, 16 + Memories.NOTABLE_CAP + Memories.MILESTONE_CAP);
        }
        output.WriteLine($"RUN total {args[1]}: rifts={ruptures} repairs={repairs} both={both} firsts={string.Join(',', firsts)} pairs={string.Join(',', couples.OrderByDescending(p => p.Value).Select(p => $"{p.Key}:{p.Value}"))}");
        output.WriteLine($"RUN first 28d pairs={string.Join(',', early.OrderByDescending(p => p.Value).Select(p => $"{p.Key}:{p.Value}"))}");
    }
}
