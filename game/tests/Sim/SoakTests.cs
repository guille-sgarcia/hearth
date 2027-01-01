using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The lane under a player who does anything (<see cref="Soak"/>). The short run is a test; the long one is a tool:
/// <c>game/tools/soak.sh [days] [seeds]</c>, which sets <c>HEARTH_SOAK=days:from-to</c>.
/// </summary>
[Collection("Walk field")]
public class SoakTests
{
    readonly ITestOutputHelper _output;
    public SoakTests(ITestOutputHelper output) => _output = output;

    void Say(Soak soak, double seed)
    {
        var line = $"seed {seed}: {soak.Faults.Count} faults; net used {soak.Nets.Count} times; {string.Join(", ", soak.Asked.Select((p) => $"{p.Key} {p.Value.Done}/{p.Value.Done + p.Value.Refused}"))}";
        _output.WriteLine(line);
        if (Environment.GetEnvironmentVariable("HEARTH_SOAK") != null) Console.WriteLine(line);
        foreach (var fault in soak.Faults.Concat(soak.Nets))
        {
            _output.WriteLine("  " + fault);
            if (Environment.GetEnvironmentVariable("HEARTH_SOAK") != null) Console.WriteLine("  " + fault);
        }
    }

    [Theory]
    [InlineData(7, 4)]
    [InlineData(19, 4)]
    public void AnythingThePlayerDoesLeavesTheLaneSound(double seed, int days)
    {
        var soak = new Soak(seed);
        soak.Run(days, reloadEvery: 2);
        Say(soak, seed);
        Assert.True(soak.Faults.Count == 0, string.Join("\n", soak.Faults));
    }

    /// <summary>For finding what a save leaves out: <c>HEARTH_PARTING=days:from-to</c> says where a copy loaded after so many days first goes its own way, eight times a seed.</summary>
    [Fact]
    public void WhereASaveParts()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_PARTING") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':', '-');
        for (var seed = int.Parse(parts[1]); seed <= int.Parse(parts[2]); seed++)
        {
            var soak = new Soak(seed);
            soak.Run(int.Parse(parts[0]));
            for (var spot = 0; spot < 8; spot++) Console.WriteLine($"seed {seed} spot {spot}: {soak.FirstParting(seed * 100 + spot) ?? "never"}");
        }
    }

    [Fact]
    public void TheLongRun()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_SOAK") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':');
        var days = int.Parse(parts[0]);
        var span = (parts.Length > 1 ? parts[1] : "1-20").Split('-');
        var faults = new List<string>();
        for (var seed = int.Parse(span[0]); seed <= int.Parse(span[^1]); seed++)
        {
            // (HEARTH_LANE=fresh: a cast of its own for each seed. own: a household of eight moved in on one.)
            var soak = new Soak(seed, Environment.GetEnvironmentVariable("HEARTH_LANE") switch { "fresh" => Casts.CreateLane, "own" => StoryStartTests.OwnLane, "house" => WantTests.AnyHouse, _ => null }, Environment.GetEnvironmentVariable("HEARTH_LANE") == "house" || Environment.GetEnvironmentVariable("HEARTH_POOR") == "1");
            // (At the fastest pace from the first; the runs change it as they go.)
            soak.World.Clock.TimeScale = Time.PACE_SCALE[3];
            soak.Run(days);
            Say(soak, seed);
            foreach (var (sort, row) in soak.Unfed) if (row.Low > 0 || sort == "free") Console.WriteLine($"HUNGRY {seed} {sort}: {row.Low:0} min under five, {row.Empty:0} at nothing{(row.Longest > 0 ? $", {row.Longest:0} on end ({row.Where})" : "")}");
            faults.AddRange(soak.Faults);
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}
