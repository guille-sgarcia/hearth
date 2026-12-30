using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

public class PoliceRealClueTests
{
    readonly ITestOutputHelper output;
    public PoliceRealClueTests(ITestOutputHelper output) => this.output = output;

    // Same household and feud each time. Vary the plan roll and the order
    // of the visits. The investigation receives only the public file id.
    [Theory]
    [InlineData("killing")]
    [InlineData("attempt")]
    public void MatchedFiles(string kind)
    {
        int n = 0;
        var wins = new int[3];
        var arrests = new int[3];
        var misses = new int[3];
        for (int roll = 1; n < 60 && roll <= 800; roll++)
        {
            var (world, plan) = CrimeDeedTests.Eve(id: $"p{roll}");
            for (int step = 0; step < 4; step++)
            {
                world.Clock.Minute++;
                Trail.Minute(world, Crime.StateOf(world), Life.Now(world));
                Plots.Minute(world, Crime.StateOf(world), Life.Now(world));
            }
            if (plan.End != kind) continue;
            world.Clock.Day++;
            world.Clock.Minute = 660;
            Aftermath.Minute(world, Crime.StateOf(world), Life.Now(world));
            Crime.Tick(world);
            var file = Assert.Single(Crime.Files(world).Where(f => f.Kind == kind));
            Assert.Equal("open", file.State);
            var save = SaveFormat.SaveWorld(world);
            for (int treatment = 0; treatment < 3; treatment++)
            {
                var w = SaveFormat.LoadWorld(save);
                var named = Investigate(w, file.Id, roll, treatment);
                if (named == null) continue;
                arrests[treatment]++;
                w.Clock.Day++;
                w.Clock.Minute = 660;
                Crime.Tick(w);
                if (Crime.File(w, file.Id)!.State != "solved") continue;
                if (named == CrimePathTests.DOER) wins[treatment]++;
                else misses[treatment]++;
            }
            n++;
        }
        output.WriteLine($"{kind} n={n} arrests {string.Join(",", arrests)} correct {string.Join(",", wins)} wrong {string.Join(",", misses)}");
        Assert.Equal(60, n);
    }

    static string? Investigate(World w, string id, int roll, int treatment)
    {
        const string by = "mira";
        const double skill = .6;
        CaseFile File() => Crime.File(w, id)!;
        var places = treatment == 2 ? new[] { File().Place, "ellison-stall", "cinder-street" } : new[] { File().Place };
        foreach (var place in places.Distinct())
        foreach (var spot in Detecting.Spots(w, id, place))
            Assert.Null(Detecting.Search(w, id, spot.Id, by, 25, skill).Refused);
        foreach (var clue in File().Clues.Where(c => c.NeedsLab))
            Assert.NotNull(Detecting.ReadInLab(w, clue.Id, by));
        var victim = File().Victim;
        var neighbours = w.Agents.Where(a => Grown.Is(a) && a.Id != by)
            .OrderByDescending(a => a.Id == victim).ThenBy(a => Life.Hash(w, a.Id, "canvass", roll));
        foreach (var a in neighbours.Take(treatment == 0 ? 4 : 5))
        foreach (var topic in new[] { "saw", "heard" })
            Detecting.Ask(w, id, a.Id, by, topic, "calm", skill);
        var leads = File().Clues.Select(c => c.Points).OfType<string>()
            .Concat(File().Statements.Where(s => s.Topic == "confess").Select(s => s.Who))
            .Where(who => who != by && who != victim).Distinct()
            .OrderByDescending(who => Law.Weigh(w, id, who).Total).ThenBy(who => who, StringComparer.Ordinal);
        foreach (var who in leads)
        {
            if (Detecting.Name(w, id, who, by) != null) continue;
            if (Law.MayArrest(w, id, who, by) != null) continue;
            Assert.Null(Law.Arrest(w, id, who, by).Refused);
            return who;
        }
        return null;
    }
}
