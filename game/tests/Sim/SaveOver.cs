using System;
using System.IO;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool, the same on both sides: HEARTH_OVER=write:FOLDER saves classic lanes at days 1, 9 and 30; read:FOLDER loads them and plays three days on.</summary>
[Collection("Timing")]
public class SaveOver
{
    [Fact]
    public void Run()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_OVER") is not { Length: > 0 } asked) return;
        var (what, folder) = (asked[..asked.IndexOf(':')], asked[(asked.IndexOf(':') + 1)..]);
        void Days(World w, double days) { w.Clock.TimeScale = Time.PACE_SCALE[3]; var end = Life.Now(w) + days * 1440; while (Life.Now(w) < end) SimLoop.Simulate(w, 1); }
        if (what == "write")
            foreach (var seed in new[] { 7, 19 })
            {
                var w = Hearth.Core.Menu.NewGames.Begin(seed, null, null, 0.5);
                foreach (var days in new[] { 0, 8, 21 }) { Days(w, days); File.WriteAllText(Path.Combine(folder, $"next-{seed}-{w.Clock.Day}.json"), SaveFormat.SaveWorld(w, "2026-12-31T10:00:00.000Z")); }
            }
        else
            foreach (var file in Directory.GetFiles(folder, "next-*.json").OrderBy((f) => f))
            {
                var text = File.ReadAllText(file);
                var (one, two) = (SaveFormat.LoadWorld(text), SaveFormat.LoadWorld(text));
                var people = one.Agents.Count;
                Days(one, 1.5); Days(two, 1.5);
                two = SaveFormat.LoadWorld(SaveFormat.SaveWorld(two, "x"));
                Days(one, 1.5); Days(two, 1.5);
                Console.WriteLine($"OVER {Path.GetFileName(file)}: {people} people, then {one.Agents.Count}; saved again half way: {(SaveFormat.SaveWorld(one, "x") == SaveFormat.SaveWorld(two, "x") ? "the same" : Soak.Difference(SaveFormat.SaveWorld(one, "x"), SaveFormat.SaveWorld(two, "x")) ?? "the same but for the order of keys")}");
            }
    }
}
