using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class DispositionTests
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

    [Theory, MemberData(nameof(Traits))]
    public void ChangesAtLeastThirtyPercentOfPairedEveningChoicesOverAFortnight(string id)
    {
        // Counterfactual choices: same lane, time, needs, axes and tie-break roll; only the trait changes.
        int changed = 0, total = 0;
        foreach (var seed in new[] { 7, 42 })
        {
            var w = Worlds.CreateLane(seed);
            Life.Ensure(w);
            var a = w.Agents[0];
            w.Clock.TimeScale = 9;
            for (var day = 0; day < 14; day++)
            {
                w.Clock.Day = day + 1;
                w.Clock.Minute = 1080 + day * 10;
                a.Needs.Hunger = 70 + day;
                a.Needs.Purpose = 80 - day;
                a.Needs.Social = 75 + day;
                var rng = w.Rng;
                a.Life!.Traits = new();
                var control = Decisions.ChooseIntent(w, a);
                w.Rng = rng;
                a.Life.Traits.Add(id);
                var treated = Decisions.ChooseIntent(w, a);
                if ((control.Type, control.OfferId, control.ObjectId) != (treated.Type, treated.OfferId, treated.ObjectId))
                {
                    Assert.Contains(Disposition.Of(a).Single().Name, a.Life.Why);
                    changed++;
                }
                total++;
            }
        }
        Assert.True(changed >= total * 0.3, $"{id}: {changed}/{total} choices changed");
    }
}
