using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class DispositionTests(Xunit.Abstractions.ITestOutputHelper output)
{
    public static IEnumerable<object[]> Traits => Disposition.All.Select(d => new object[] { d.Id });

    [Fact]
    public void CastAndStoryKeepThreeDistinctNamedTraitsAlongsideTheAxes()
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        Assert.Equal(16, Disposition.All.Length);
        Assert.All(w.Agents, a => Assert.InRange(a.Life!.Traits!.Count, 1, 3));
        Assert.Equal(16, w.Agents.SelectMany(a => a.Life!.Traits!).Distinct().Count());
        var story = Backstory.EMPTY.WithTrait("neat", true).WithTrait("ambitious", true)
            .WithTrait("romantic", true).WithTrait("anxious", true).WithTrait("loner", true);
        Life.SeedBackstory(w, "mira", story);
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        var a = back.Agents.Single(p => p.Id == "mira");
        Assert.Equal(new[] { "romantic", "anxious", "loner" }, a.Life!.Traits);
        Assert.Equal(0.85, a.Traits.Neatness);
    }

    [Theory, MemberData(nameof(Traits))]
    public void ActivityAvoidanceWitnessMoodAndVoice(string id)
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        var a = w.Agents[0];
        a.Life!.Traits = new() { id };
        var d = Disposition.Of(a).Single();
        var obj = w.Objects.First(o => ObjectActions.FixtureOf(o) == d.Fixture);
        Assert.Contains(d.Offer, LiveOffers.For(w, a, obj));
        LiveOffers.OnFinished(w, a, d.Offer.Verb, d.Clip, obj, d.Activity);
        Assert.Contains(a.Life.Moodlets, m => m.Id == "trait:" + id);
        Assert.True(d.Bias(new Intent { Type = d.Avoids }) < 0);
        var b = w.Agents[1];
        var c = w.Agents[2];
        (a.X, b.X, c.X) = (10, 11, 12);
        a.Z = b.Z = c.Z = 0;
        Reactions.Stage(w, "row", b, c);
        Reactions.Tick(w);
        Assert.Contains(a.Life.Moodlets, m => m.Id == "row:" + id && m.Label.Contains(d.Reaction));
        var lines = Enumerable.Range(0, 500).Select(i => Lines.Say(w, a, b, new TopicOption("small_talk", "Chat", 1), i).Line).ToList();
        Assert.Contains(d.Line, lines);
        Assert.Contains(d.Aside, lines);
        Life.Remember(w, a, "argument", "A row", b.Id, -0.8, 50);
        a.Action = new Hearth.Core.Sim.Action { Type = "use", Clip = "read" };
        if (id == "family-minded") (a.X, a.Z) = (12.9, 6.45);
        a.Needs.Social = id == "romantic" ? 90 : 20;
        a.Needs.Hunger = id == "generous" ? 90 : 20;
        a.Needs.Energy = id == "lazy" ? 95 : 20;
        a.Needs.Purpose = 20;
        a.Motives!.Fun = 90;
        a.Motives.Hygiene = 20;
        Assert.Contains(Moods.Compute(w, a), m => m.Id == "nature:" + id && m.Label.Contains(d.Name));
    }

    [Fact]
    public void AJealousPartnerTakesAFlirtHarder()
    {
        double Resentment(bool jealous)
        {
            var w = Worlds.CreateLane(7);
            Life.Ensure(w);
            var a = w.Agents[0];
            var b = w.Agents.First(p => LifeStages.RomanceFits(w, a, p));
            var c = w.Agents.First(p => p != a && LifeStages.RomanceFits(w, b, p));
            Life.Couple(w, a, b, "partners");
            a.Life!.Traits = jealous ? new() { "jealous" } : new();
            var row = SocialModel.Feelings(w, a.Id, b.Id);
            var before = row.Resentment;
            Reactions.Jealous(w, a, b, c, false, true, null);
            return row.Resentment - before;
        }
        Assert.True(Resentment(true) > 1.3 * Resentment(false));
    }

    [Fact]
    public void OneEveningChangesHowTheySpendTime()
    {
        // Actual minutes, not scores. Compare a trait to the same evening without it,
        // then compare every unordered pair of controls to estimate seed variation.
        Dictionary<string, int> Evening(int seed, string? id)
        {
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            var a = w.Agents[0];
            w.Clock.Minute = 17 * 60;
            w.Clock.TimeScale = 9;
            a.Life!.Traits = id == null ? new() : new() { id };
            var minutes = new Dictionary<string, int>();
            for (int i = 0; i < 300; i++)
            {
                SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
                var action = a.Action;
                var what = SocialModel.GroupOf(w, a.Id) != null ? "talk" :
                    action?.Type == "use" ? action.Clip! : action?.Type ?? "idle";
                minutes[what] = minutes.GetValueOrDefault(what) + 1;
            }
            return minutes;
        }
        static double Difference(Dictionary<string, int> a, Dictionary<string, int> b) =>
            a.Keys.Union(b.Keys).Sum(k => System.Math.Abs(a.GetValueOrDefault(k) - b.GetValueOrDefault(k))) / 2.0;
        var seeds = new[] { 5, 7, 11, 12, 13, 42 }.Concat(Enumerable.Range(601, 20));
        var control = seeds.Select(s => Evening(s, null)).ToList();
        var noise = control.SelectMany((a, i) => control.Skip(i + 1).Select(b => Difference(a, b))).Average();
        foreach (var trait in new[] { "jealous", "vain", "forgiving", "grudge-holder", "gossip" })
        {
            var treated = seeds.Select(s => Evening(s, trait)).ToList();
            var moved = treated.Select((a, i) => Difference(a, control[i])).Average();
            var talk = treated.Select((a, i) => a.GetValueOrDefault("talk") - control[i].GetValueOrDefault("talk")).ToArray();
            var extraTalk = talk.Average();
            // Paired 95% t interval: 26 independent seed differences, not 325 control pairs.
            var variance = talk.Sum(d => (d - extraTalk) * (d - extraTalk)) / (talk.Length - 1);
            var margin = 2.05954 * System.Math.Sqrt(variance / talk.Length);
            output.WriteLine($"TRIAL evening {trait} {moved:F1} minutes vs noise {noise:F1}, extra talk {extraTalk:F1} " +
                $"(paired 95% CI [{extraTalk - margin:F1}, {extraTalk + margin:F1}])");
            Assert.True(moved > noise, trait);
            if (trait == "gossip") Assert.True(extraTalk > 0);
        }
    }

    [Fact]
    public void ChangesAtLeastThirtyPercentOfPairedEveningChoicesOverAFortnight()
    {
        // Run the lane continuously. Sample the same free evening at home in a copy, so a
        // counterfactual choice never changes the neighbours, memories or next day's RNG.
        var changed = Disposition.All.ToDictionary(d => d.Id, _ => 0);
        var seedOnly = 0;
        static bool Different(Intent left, Intent right) =>
            (left.Type, left.OfferId, left.ObjectId, left.PartnerId, left.HostHouseholdId) !=
            (right.Type, right.OfferId, right.ObjectId, right.PartnerId, right.HostHouseholdId);
        var total = 0;
        foreach (var seed in new[] { 7, 42 })
        {
            var lane = Worlds.CreateLane(seed);
            Life.Ensure(lane);
            lane.Agents[0].Life!.Traits = new();
            lane.Clock.TimeScale = 9;
            for (var day = 0; day < 14; day++)
            {
                SimLoop.Simulate(lane, ((day + 1) * 1440 + 1080 - Life.Now(lane)) / lane.Clock.TimeScale);
                var w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane, "2026-01-01T00:00:00.000Z"));
                var a = w.Agents[0];
                Actions.CancelAction(w, a);
                (a.X, a.Z, a.Story) = (12.9, 6.45, 0);
                a.Needs = SimulateTests.N(80, 80, 80, 80);
                a.Motives = Needs.StartingMotives(a.Needs);
                // Remove every signature pastime from every arm, not just the one being tested.
                w.Life!.Works ??= new();
                foreach (var d in Disposition.All) w.Life.Works.Did[$"trait:{d.Id}:{a.Id}"] = w.Clock.Day;
                var rng = w.Rng;
                var control = Decisions.ChooseIntent(w, a);
                w.Seed = seed == 7 ? 42 : 7;
                w.Rng = Worlds.CreateWorld(w.Seed).Rng;
                if (Different(control, Decisions.ChooseIntent(w, a))) seedOnly++;
                w.Seed = seed;
                foreach (var d in Disposition.All)
                {
                    w.Rng = rng;
                    a.Life!.Traits = new() { d.Id };
                    var treated = Decisions.ChooseIntent(w, a);
                    Assert.False(treated.OfferId?.StartsWith("trait:") == true);
                    if (!Different(control, treated)) continue;
                    changed[d.Id]++;
                }
                total++;
            }
        }
        output.WriteLine($"Paired out of {total}; seed-only {seedOnly}; " + string.Join(", ", changed.Select(p => $"{p.Key} {p.Value}")));
        Assert.All(changed, pair => Assert.True(pair.Value >= total * 0.3 && pair.Value > seedOnly, $"{pair.Key}: {pair.Value}/{total} choices changed"));
    }
}
