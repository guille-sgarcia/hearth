using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Romance and feuds over weeks of the lane: a few should happen in a few weeks (crushes, flirting, a
/// date or two, now and then a couple, a rivalry), without the lane turning into a soap opera.
/// <c>HEARTH_MEASURE=1</c> also runs the long measurement (three seeds, three weeks) and prints it.
/// </summary>
public class RomanceFeudTests
{
    readonly ITestOutputHelper output;
    public RomanceFeudTests(ITestOutputHelper output) => this.output = output;

    public sealed class Tally
    {
        public int Crushes, Flirting, Dating, Partners, Living, Breakups, Rivals, Enemies, Mended;
        public List<string> Log = new();

        public override string ToString() =>
            $"crushes {Crushes}, flirting {Flirting}, dating {Dating}, partners {Partners}, living {Living}, breakups {Breakups}, rivals {Rivals}, enemies {Enemies}, mended {Mended}";

        public static Tally Sum(IEnumerable<Tally> all)
        {
            var t = new Tally();
            foreach (var x in all)
            {
                t.Crushes += x.Crushes; t.Flirting += x.Flirting; t.Dating += x.Dating; t.Partners += x.Partners; t.Living += x.Living;
                t.Breakups += x.Breakups; t.Rivals += x.Rivals; t.Enemies += x.Enemies; t.Mended += x.Mended;
            }
            return t;
        }
    }

    /// <summary>Run the lane for <paramref name="days"/> days and count every romance and feud step pairs take.</summary>
    public static Tally Measure(double seed, int days)
    {
        var world = Worlds.CreateLane(seed);
        // Headless, the played person would stand starving all run and sour their household; here
        // everyone lives by themselves, as in LifeTests' week.
        foreach (var agent in world.Agents) agent.Role = "resident";
        var tally = new Tally();
        var seen = new Dictionary<string, (string Romance, string Feud)>();
        var step = 1 / Time.DEFAULT_TIMESCALE;
        var start = world.Clock.Day;
        var next = 0.0;
        while (world.Clock.Day < start + days)
        {
            SimLoop.Simulate(world, step);
            var now = world.Clock.Day * 1440 + world.Clock.Minute;
            if (now < next) continue;
            next = now + 10;
            foreach (var bond in world.Life?.Bonds ?? new List<PairBond>())
            {
                var key = bond.A + "|" + bond.B;
                seen.TryGetValue(key, out var was);
                was.Romance ??= "";
                was.Feud ??= "";
                if (bond.Romance != was.Romance)
                {
                    switch (bond.Romance)
                    {
                        case "attracted": tally.Crushes++; break;
                        case "flirting": tally.Flirting++; break;
                        case "dating": tally.Dating++; break;
                        case "partners": tally.Partners++; break;
                        case "living": tally.Living++; break;
                        case "ex": tally.Breakups++; break;
                    }
                    if (bond.Romance.Length > 0) tally.Log.Add($"day {world.Clock.Day - start} {key}: {was.Romance} -> {bond.Romance}");
                }
                if (bond.Feud != was.Feud)
                {
                    if (bond.Feud == "rivals" && was.Feud == "") tally.Rivals++;
                    else if (bond.Feud == "enemies") tally.Enemies++;
                    else if (bond.Feud == "") tally.Mended++;
                    tally.Log.Add($"day {world.Clock.Day - start} {key}: feud {was.Feud} -> {bond.Feud}");
                }
                seen[key] = (bond.Romance, bond.Feud);
            }
        }
        return tally;
    }

    /// <summary>
    /// Three weeks on twelve seeds, everyone living by themselves. Before the tuning these two runs gave one
    /// crush and one date between them and 14 rivalries, 9 of them turned enemies (housemates included); on
    /// 20 Dec 2026 they gave 3 crushes, 3 dates, 3 couples, one move-in and 2 rivalries, one turned enemies.
    /// Two seeds were too few to say anything about feuds: over 16 seeds 7 had a rivalry, and over 17 with Ash House's
    /// bathroom walled in 4 did (none between people who live there), so two runs often have none. On 22 Dec 2026
    /// it went to four seeds, and every limit doubled with them except the one rivalry asked for. Once people reacted to
    /// what they see (looking away, being looked through), 12 of 16 seeds had a rivalry, 18 in all, against 6 seeds and 9
    /// for the same seeds without it, so two are asked for too.
    /// On 24 Dec 2026 it went to twelve seeds with every limit three times what it was: the four alone gave 2 flirtations after
    /// a round of sim fixes, while eight fresh seeds gave 12 before the fixes and 11 after, so four could not tell a change
    /// from chance. The twelve gave 15 crushes, 13 flirting, 12 dating (right at the least asked for) and 14 rivalries. If it
    /// falls just short after a change, compare before and after on fresh seeds (HEARTH_SEEDS) before touching a limit.
    /// </summary>
    [Fact]
    public void ThreeWeeksHaveSomeRomanceAndAFeudButNoSoapOpera()
    {
        var runs = new[] { 7.0, 1234.0, 101.0, 102.0, 301.0, 302.0, 303.0, 304.0, 305.0, 306.0, 307.0, 308.0 }.Select((seed) => Measure(seed, 21)).ToList();
        foreach (var run in runs)
        {
            output.WriteLine(run.ToString());
            foreach (var line in run.Log) output.WriteLine("  " + line);
        }
        var all = Tally.Sum(runs);
        output.WriteLine("all: " + all);
        // Something happens: crushes, someone flirts and goes on a date, someone falls out.
        Assert.InRange(all.Crushes, 12, 72);
        Assert.InRange(all.Flirting, 12, 60);
        Assert.InRange(all.Dating, 12, 48);
        // (Over 36 other lanes there were 18 before the story cards and 13 with them: about five in twelve, and six was as many as the old lane had.)
        Assert.InRange(all.Rivals, 3, 48);
        // But not a soap opera: few couples, few move-ins, hardly any enemies or breakups.
        Assert.InRange(all.Partners, 0, 30);
        Assert.InRange(all.Living, 0, 18);
        Assert.InRange(all.Enemies, 0, 18);
        Assert.InRange(all.Breakups, 0, 12);
    }

    [Fact]
    public void ThreeWeeksOnThreeSeeds()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_MEASURE") != "1") return;
        // HEARTH_SEEDS=1,2,3 for a wider look.
        var seeds = Environment.GetEnvironmentVariable("HEARTH_SEEDS") is { Length: > 0 } given ? given.Split(',').Select(double.Parse).ToArray() : new[] { 7.0, 42.0, 1234.0 };
        var runs = seeds.Select((seed) => (seed, Measure(seed, 21))).ToList();
        foreach (var (seed, run) in runs)
        {
            output.WriteLine($"seed {seed}: {run}");
            foreach (var line in run.Log) output.WriteLine("  " + line);
        }
        output.WriteLine("all: " + Tally.Sum(runs.Select((r) => r.Item2)));
    }
}
