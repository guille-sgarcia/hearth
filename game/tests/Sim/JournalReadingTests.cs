using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The journal over real days of the lane, to be read: <c>HEARTH_MEASURE=1</c> prints every recap of
/// several seeds for two weeks (<c>HEARTH_SEEDS=7,42</c>, <c>HEARTH_DAYS=14</c>), with how often people
/// reacted and what the lane came to say of them. Without it nothing runs here; JournalTests check the rules.
/// </summary>
public class JournalReadingTests
{
    readonly ITestOutputHelper output;
    public JournalReadingTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void ReadTheRecaps()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_MEASURE") != "1") return;
        var seeds = (Environment.GetEnvironmentVariable("HEARTH_SEEDS") ?? "7,42,1234").Split(',').Select(double.Parse).ToList();
        var days = int.Parse(Environment.GetEnvironmentVariable("HEARTH_DAYS") ?? "14");
        foreach (var seed in seeds)
        {
            var world = Worlds.CreateLane(seed);
            foreach (var agent in world.Agents) agent.Role = "resident";
            var seen = new Dictionary<string, double>();
            var kinds = new SortedDictionary<string, int>();
            var memories = new SortedDictionary<string, HashSet<string>>();
            var start = world.Clock.Day;
            while (world.Clock.Day < start + days)
            {
                SimLoop.Simulate(world, 1 / Time.DEFAULT_TIMESCALE);
                foreach (var agent in world.Agents)
                {
                    if (agent.Life?.React is { } react && (!seen.TryGetValue(agent.Id, out var at) || at != react.At))
                    {
                        seen[agent.Id] = react.At;
                        kinds[react.Kind] = kinds.GetValueOrDefault(react.Kind) + 1;
                    }
                    foreach (var memory in agent.Memory)
                    {
                        var kind = memory.Heard != null ? $"heard:{memory.Told}" : memory.Kind;
                        if (kind is not ("saw_row" or "saw_couple" or "heartache" or "jealous" or "snubbed" or "comforted" or "saw_breakup") && !(kind?.StartsWith("heard:") ?? false)) continue;
                        if (!memories.TryGetValue(kind!, out var ids)) memories[kind!] = ids = new();
                        ids.Add(agent.Id + memory.Id);
                    }
                }
            }
            output.WriteLine($"==== seed {seed}: reactions {string.Join(", ", kinds.Select((k) => $"{k.Key} {k.Value}"))}");
            output.WriteLine($"memories: {string.Join(", ", memories.Select((m) => $"{m.Key} {m.Value.Count}"))}");
            var journal = world.Life!.Journal!;
            foreach (var page in journal.Days)
            {
                output.WriteLine($"-- Day {page.Day} ({Calendar.WeekdayName(page.Day)})");
                foreach (var line in page.Lines) output.WriteLine($"   {(line.Top == true ? "*" : " ")} {Time.FormatClock(line.Minute)} [{line.Kind} {line.Weight}] {line.Text}");
            }
            foreach (var week in journal.Weeks) output.WriteLine($"## Week {week.Week}: {week.Tally}\n" + string.Join("\n", week.Lines.Select((l) => $"     day {l.Day}: {l.Text}")));
            foreach (var agent in world.Agents)
                output.WriteLine($"   held about {agent.Id}: " + string.Join(", ", world.Agents.Where((o) => o.Id != agent.Id).SelectMany((o) => o.Memory.Where((m) => m.About == agent.Id && m.Kind != null).Select((m) => $"{o.Id}:{(m.Heard != null ? "h/" + m.Told : m.Kind)}:{m.Weight:0}"))));
            foreach (var agent in world.Agents)
                output.WriteLine($"   {Life.First(agent)}: {string.Join(" | ", Repute.Of(world, agent.Id).Select((r) => $"{r.Label}: {r.Reason}"))}");
        }
    }
}
