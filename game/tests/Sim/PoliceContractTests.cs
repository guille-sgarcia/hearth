using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

public class PoliceContractTests
{
    readonly ITestOutputHelper output;
    public PoliceContractTests(ITestOutputHelper output) => this.output = output;

    static string Work([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../core/Sim/Work"));

    [Fact]
    public void PoliceOnlyReadDisclosedFiles()
    {
        var forbidden = new Regex(@"\.\s*(Doer|PlanId|Alibi|Stays|Maker|Planted|Source|False|Kept|Cases|CaseOf|ClueOf|StateOf)\b");
        var files = Directory.EnumerateFiles(Work(), "*.cs", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(Path.GetFileName(f), "^(Station|Police|Investigation)")).ToList();
        Assert.Contains(files, f => f.EndsWith("Investigation.cs"));
        foreach (var source in files)
            foreach (var line in File.ReadLines(source))
                Assert.False(forbidden.IsMatch(line), $"{Path.GetFileName(source)} reads private records: {line}");
    }

    [Fact]
    public void OldSlotGetsSmallCasesAndBothInterviewSeats()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var w = CrimeSample.Lane();
            AppSave.WriteSave(dir.FullName, SaveFormat.SaveWorld(w));
            var back = AppSave.OpenSave(dir.FullName)!;
            // (Until the settings are on screen an old game is not given them unasked.)
            Assert.Equal(Crime.NEW_GAMES == "everyone", Crime.Petty(back));
            Assert.Equal("mine", Crime.DarkOf(back));
            Assert.Equal(2, Station.Cells(back).Count);
            Assert.Equal(2, Station.InterviewChairs(back).Count);
            Assert.Single(Station.Benches(back));
            Assert.Empty(Station.Cells(Worlds.CreateWorld(1)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ThoroughAndBriefCanvassesUseTheSameEvidence()
    {
        // Matched interviews from the same shuffled list of neighbours. One
        // extra visit costs 30 minutes. Travel and meal time are excluded.
        const int lanes = 60;
        int Trial(int seed, int visits)
        {
            var w = CrimeSample.Lane(seed);
            var id = CrimeSample.Stage(w).Id;
            var a = CrimeSample.P(w, "mira");
            Careers.TakeOn(w, a, Careers.Police);
            for (int i = 0; i < 3; i++) Careers.StepUp(w, a);
            Skills.Practice(a, "logic", 90);
            Skills.Practice(a, "charisma", 80);
            Shift.BeginShift(a, Station.Id, w);
            void Do(double x, double z, string task, string target, string topic = "saw")
            {
                a.X = x;
                a.Z = z;
                Assert.Null(Investigation.Start(w, a, id, task, target, topic));
                Investigation.Advance(w, a, a.Action!, a.Action!.PoliceOrder!.Left);
            }
            var spot = Detecting.Spots(w, id).First();
            Do(spot.X, spot.Z, "search", spot.Id);
            var lab = Station.Lab(w);
            var sample = Crime.File(w, id)!.Clues.Single(c => c.NeedsLab);
            Do(lab.X, lab.Z, "lab", sample.Id);
            var file = Crime.File(w, id)!;
            var who = file.Clues.Single().Points!;
            Do(69.1, -15.2, "name", who);
            foreach (var b in w.Agents.Where(b => b != a && Grown.Is(b) && b.Id != file.Victim && b.Id != who)
                .OrderBy(b => Life.Hash(w, b.Id, "canvass")).Take(visits))
            {
                Do(b.X, b.Z, "ask", b.Id);
                Do(b.X, b.Z, "ask", b.Id, "heard");
            }
            if (Law.MayArrest(w, id, who, a.Id) != null) return 0;
            var named = CrimeSample.P(w, who);
            Do(named.X, named.Z, "arrest", who);
            w.Clock.Day++;
            w.Clock.Minute = 660;
            Crime.Tick(w);
            return Crime.File(w, id)!.State == "solved" ? 1 : 0;
        }
        var careful = Enumerable.Range(101, lanes).Sum(s => Trial(s, 5));
        var brief = Enumerable.Range(101, lanes).Sum(s => Trial(s, 4));
        output.WriteLine($"Canvass over {lanes} staged files: careful {careful}, brief {brief}");
        Assert.True(careful > brief);
    }
}
