using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Fourteen sim days of the whole lane, headless, on two seeds: everyone eats, sleeps and works on
/// their work days, nobody starves or stands frozen, happenings are held with people at them, and
/// the seasons turn (three-day seasons, so a fortnight sees all four and the next spring).
/// </summary>
public class TownLivenessTests
{
    readonly ITestOutputHelper output;
    public TownLivenessTests(ITestOutputHelper output) => this.output = output;

    public sealed class Day
    {
        public bool Ate, Slept, Worked, WorkDay;
        public double MinHunger = 100, MinEnergy = 100;
        public double LongestStill;
    }

    public sealed record Run(World World, Dictionary<string, List<Day>> Days, List<string> Seasons, double Seconds, Dictionary<string, TownEvent> Held);

    /// <summary>Run the lane for `days` days a sim minute at a time, watching everyone.</summary>
    public static Run Live(double seed, int days, double seasonDays = 3)
    {
        var world = Worlds.CreateLane(seed);
        Town.SetSeasonDays(world, seasonDays);
        var log = world.Agents.ToDictionary((agent) => agent.Id, (_) => new List<Day>());
        var still = world.Agents.ToDictionary((agent) => agent.Id, (agent) => (X: agent.X, Z: agent.Z, Key: "", Since: 0.0));
        var seasons = new List<string>();
        var held = new Dictionary<string, TownEvent>();
        var watch = Stopwatch.StartNew();
        var start = world.Clock.Day;
        // One sim minute = 1/1.5 real seconds at the normal pace.
        var step = 1 / Time.DEFAULT_TIMESCALE;
        while (world.Clock.Day < start + days)
        {
            SimLoop.Simulate(world, step);
            var now = world.Clock.Day * 1440 + world.Clock.Minute;
            var season = Hearth.Core.Sim.Seasons.DateOf(world).Id;
            if (seasons.Count == 0 || seasons[^1] != season) seasons.Add(season);
            foreach (var item in world.Town!.Events) held[item.Id] = item;
            foreach (var agent in world.Agents)
            {
                var index = (int)(world.Clock.Day - start);
                // (Somebody's cousin may come to stay: the days before, and the one they came on, are not asked about.)
                if (!log.ContainsKey(agent.Id))
                {
                    log[agent.Id] = Enumerable.Range(0, index + 1).Select((_) => new Day { Ate = true, Slept = true }).ToList();
                    still[agent.Id] = (agent.X, agent.Z, "", now);
                }
                var days0 = log[agent.Id];
                while (days0.Count <= index) days0.Add(new Day());
                var today = days0[index];
                var job = Commute.LaneJob(world, agent);
                // (Nor is a day off: ill, or with a little one.)
                today.WorkDay = job != null && Town.WorkDay(job.Site.CareerId, world.Clock.Day) && agent.Life?.OffDay != world.Clock.Day;
                foreach (var action in Channels.RunningActivities(agent))
                {
                    if (action.Type == "use" && action.Verb == "eat") today.Ate = true;
                    if (action.Type == "use" && action.Verb == "sleep") today.Slept = true;
                    if (action.Type == "shift") today.Worked = true;
                }
                // Lunch on a long shift (Life.Tick) is a meal too.
                if (agent.Life?.Lunch == world.Clock.Day) today.Ate = true;
                today.MinHunger = Math.Min(today.MinHunger, agent.Needs.Hunger);
                today.MinEnergy = Math.Min(today.MinEnergy, agent.Needs.Energy);
                // Frozen: awake, standing in one place with the same action for hours.
                var running = Channels.RunningActivities(agent);
                var key = string.Join(",", running.Select((action) => action.Type + ":" + (action.ObjectId ?? action.Next?.ObjectId ?? action.WorkplaceId ?? "")));
                var was = still[agent.Id];
                var moved = Math.Abs(agent.X - was.X) + Math.Abs(agent.Z - was.Z) > 0.05;
                var asleep = running.Any((action) => action.Type == "use" && action.Verb == "sleep") || running.Any((action) => action.Type == "shift");
                if (moved || key != was.Key || asleep) still[agent.Id] = (agent.X, agent.Z, key, now);
                else today.LongestStill = Math.Max(today.LongestStill, now - was.Since);
            }
        }
        watch.Stop();
        return new Run(world, log, seasons, watch.Elapsed.TotalSeconds, held);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    public void TheWholeLaneLivesForAFortnight(double seed)
    {
        var run = Live(seed, 14);
        var world = run.World;
        output.WriteLine($"seed {seed}: 14 days in {run.Seconds:0.0} s ({14 / run.Seconds:0.00} sim days/s); seasons {string.Join(" > ", run.Seasons)}");
        foreach (var (id, days) in run.Days)
        {
            var line = string.Join(" ", days.Select((d) => $"{(d.Ate ? "E" : "-")}{(d.Slept ? "S" : "-")}{(d.WorkDay ? d.Worked ? "W" : "w" : ".")}{d.MinHunger,3:0}/{d.LongestStill,3:0}"));
            output.WriteLine($"{id,-6} {line}");
        }
        foreach (var item in run.Held.Values) output.WriteLine($"  day {item.Day} {item.Title} [{item.State}{(item.Covered ? ", covered" : "")}] came {item.Came.Count}: {string.Join(",", item.Came)} most {item.Most}");
        foreach (var note in world.Town.Notes.TakeLast(30)) output.WriteLine($"  {note.Day}/{Time.FormatClock(note.Minute)} [{note.Kind}] {note.Text}");

        Assert.InRange(world.Agents.Count, 9, 10);
        // The first and last days are partial; every whole day in between is checked.
        foreach (var (id, days) in run.Days)
        {
            // The played person does what the player says; headless, nobody does.
            if (world.Agents.First((agent) => agent.Id == id).Role == "player") continue;
            var whole = days.Skip(1).Take(days.Count - 2).ToList();
            Assert.All(whole, (d) => Assert.True(d.Ate, $"{id} went a day without eating"));
            Assert.All(whole, (d) => Assert.True(d.Slept, $"{id} went a day without sleep"));
            Assert.All(whole.Where((d) => d.WorkDay), (d) => Assert.True(d.Worked, $"{id} missed a work day"));
            // (Somebody deep in talk may come to supper very late, and does.)
            Assert.All(days, (d) => Assert.True(d.MinHunger > 1, $"{id} starved ({d.MinHunger:0})"));
            Assert.All(days, (d) => Assert.True(d.LongestStill < 240, $"{id} stood frozen for {d.LongestStill:0} minutes"));
        }
        // Every resident with a job worked at some point.
        foreach (var agent in world.Agents.Where((agent) => agent.Role != "player" && Commute.LaneJob(world, agent) != null))
            Assert.Contains(run.Days[agent.Id], (d) => d.Worked);
        // Happenings were held, with people at them.
        var held = run.Held.Values.Where((item) => item.State == "over").ToList();
        Assert.True(held.Count >= 4, $"only {held.Count} happenings were held");
        Assert.True(held.Count((item) => item.Came.Count >= 2) >= 3, "too few happenings drew a crowd");
        // The year turned: all four seasons and the next spring.
        Assert.Equal(new[] { "spring", "summer", "autumn", "winter", "spring" }, run.Seasons);
    }
}
