using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Golden traces: createWorld(seed), then one sim hour at a time, and after each hour every agent's
/// position, action, needs and money must match the fixture within 1e-6. The fixtures were first
/// written by the TypeScript sim (game/tools/golden.ts, now removed); since the lane got its nine
/// residents they are C#-owned snapshots. Rewrite them with <c>HEARTH_REGEN_GOLDEN=1</c> (see
/// <see cref="Snapshots"/>) when a change to the sim is meant to change them.
/// </summary>
public class GoldenTests
{
    readonly ITestOutputHelper output;

    public GoldenTests(ITestOutputHelper output) => this.output = output;

    public static string Fixture(string name) => Snapshots.PathOf(name);

    static double R(double value) => Math.Round(value * 1e6, MidpointRounding.AwayFromZero) / 1e6;

    static string? TargetOf(Hearth.Core.Sim.Action? action)
    {
        if (action == null) return null;
        if (action.Type == "go")
        {
            var next = action.Next!;
            return $"{next.Type}:{next.ObjectId ?? next.PartnerId ?? next.WorkplaceId ?? next.HostHouseholdId ?? next.Aim?.Place ?? ""}";
        }
        return action.ObjectId ?? action.PartnerId ?? action.WorkplaceId ?? action.Aim?.Place;
    }

    public sealed record AgentFrame(string Id, double X, double Z, double Story, string? Action, string? Target, double[] Needs, double Money);

    public sealed record Frame(double Day, double Minute, double Rng, List<AgentFrame> Agents);

    public static Frame Trace(World world) => new(
        world.Clock.Day,
        world.Clock.Minute,
        world.Rng,
        world.Agents.Select(agent =>
        {
            var motives = Needs.MotiveLevelsOf(agent);
            return new AgentFrame(agent.Id, agent.X, agent.Z, agent.Story ?? 0, agent.Action?.Type, TargetOf(agent.Action),
                new[] { agent.Needs.Hunger, agent.Needs.Energy, agent.Needs.Social, agent.Needs.Purpose, motives.Fun, motives.Hygiene, motives.Comfort },
                agent.Money);
        }).ToList());

    static Frame Read(JsonElement e) => new(
        e.GetProperty("day").GetDouble(),
        e.GetProperty("minute").GetDouble(),
        e.GetProperty("rng").GetDouble(),
        e.GetProperty("agents").EnumerateArray().Select(a => new AgentFrame(
            a.GetProperty("id").GetString()!,
            a.GetProperty("x").GetDouble(),
            a.GetProperty("z").GetDouble(),
            a.GetProperty("story").GetDouble(),
            a.GetProperty("action").ValueKind == JsonValueKind.Null ? null : a.GetProperty("action").GetString(),
            a.GetProperty("target").ValueKind == JsonValueKind.Null ? null : a.GetProperty("target").GetString(),
            a.GetProperty("needs").EnumerateArray().Select(n => n.GetDouble()).ToArray(),
            a.GetProperty("money").GetDouble())).ToList());

    /// <summary>The first difference between the expected and the replayed frame, or null.</summary>
    public static string? Compare(Frame want, Frame got, double tolerance)
    {
        bool Near(double a, double b) => Math.Abs(a - b) <= tolerance;
        if (want.Day != got.Day || !Near(want.Minute, R(got.Minute))) return $"clock {want.Day}/{want.Minute} vs {got.Day}/{got.Minute}";
        if (want.Rng != got.Rng) return $"rng {want.Rng} vs {got.Rng}";
        for (var i = 0; i < want.Agents.Count; i++)
        {
            var w = want.Agents[i];
            var g = got.Agents[i];
            var who = w.Id;
            if (!Near(w.X, R(g.X)) || !Near(w.Z, R(g.Z)) || w.Story != g.Story) return $"{who} at ({w.X}, {w.Z}, {w.Story}) vs ({g.X}, {g.Z}, {g.Story})";
            if (w.Action != g.Action || w.Target != g.Target) return $"{who} doing {w.Action} {w.Target} vs {g.Action} {g.Target}";
            for (var n = 0; n < w.Needs.Length; n++) if (!Near(w.Needs[n], R(g.Needs[n]))) return $"{who} need {n}: {w.Needs[n]} vs {g.Needs[n]}";
            if (!Near(w.Money, R(g.Money))) return $"{who} money {w.Money} vs {g.Money}";
        }
        return null;
    }

    static string N(double value) => Hearth.Core.Js.JsNumber.Format(R(value));

    static string Q(string? value) => value == null ? "null" : JsonSerializer.Serialize(value);

    /// <summary>A frame as golden.ts wrote it: compact JSON, numbers rounded to 1e-6.</summary>
    static string Json(Frame frame)
    {
        var text = new StringBuilder();
        text.Append($"{{\"day\":{N(frame.Day)},\"minute\":{N(frame.Minute)},\"rng\":{Hearth.Core.Js.JsNumber.Format(frame.Rng)},\"agents\":[");
        for (var i = 0; i < frame.Agents.Count; i++)
        {
            var a = frame.Agents[i];
            if (i > 0) text.Append(',');
            text.Append($"{{\"id\":{Q(a.Id)},\"x\":{N(a.X)},\"z\":{N(a.Z)},\"story\":{N(a.Story)},\"action\":{Q(a.Action)},\"target\":{Q(a.Target)},\"needs\":[{string.Join(",", a.Needs.Select(N))}],\"money\":{N(a.Money)}}}");
        }
        text.Append("]}");
        return text.ToString();
    }

    /// <summary>The trace of <paramref name="days"/> days from createWorld(seed), as the fixture holds it.</summary>
    public static string Record(double seed, int days, bool lifeOff = false)
    {
        var world = Worlds.CreateWorld(seed);
        world.LifeOff = lifeOff;
        var frames = new List<string> { Json(Trace(world)) };
        for (var hour = 0; hour < 24 * days; hour++)
        {
            SimLoop.Simulate(world, 40);
            frames.Add(Json(Trace(world)));
        }
        return $"{{\"seed\":{Hearth.Core.Js.JsNumber.Format(seed)},\"days\":{days},\"frames\":[{string.Join(",", frames)}]}}\n";
    }

    /// <summary>Replays a fixture; returns the number of hourly frames that matched before the first difference.</summary>
    int Replay(string name, out string? difference)
    {
        if (Snapshots.Regenerating)
        {
            var parts = name.Replace("golden-seed", "").Replace("day.json", "").Split('-');
            Snapshots.Expect(name, Record(double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1]), lifeOff: true));
        }
        using var doc = JsonDocument.Parse(File.ReadAllText(Fixture(name)));
        var seed = doc.RootElement.GetProperty("seed").GetDouble();
        var frames = doc.RootElement.GetProperty("frames").EnumerateArray().Select(Read).ToList();
        var world = Worlds.CreateWorld(seed);
        // The TypeScript traces are of the base sim; the life layer is traced by LifeGoldenTests.
        world.LifeOff = true;
        difference = Compare(frames[0], Trace(world), 1e-6);
        if (difference != null) return 0;
        for (var hour = 1; hour < frames.Count; hour++)
        {
            SimLoop.Simulate(world, 40);
            difference = Compare(frames[hour], Trace(world), 1e-6);
            if (difference != null)
            {
                output.WriteLine($"{name}: hour {hour}: {difference}");
                return hour;
            }
        }
        return frames.Count;
    }

    [Theory]
    [InlineData("golden-seed7-1day.json")]
    [InlineData("golden-seed42-1day.json")]
    public void FirstDayMatchesTheSnapshot(string name)
    {
        var matched = Replay(name, out var difference);
        Assert.True(difference == null, $"{name}: diverged after {matched} hours: {difference}");
    }

    [Theory]
    [InlineData("golden-seed7-2day.json")]
    [InlineData("golden-seed42-2day.json")]
    public void TwoDaysMatchTheSnapshot(string name)
    {
        var matched = Replay(name, out var difference);
        output.WriteLine($"{name}: {matched} of 49 frames match");
        Assert.True(difference == null, $"{name}: diverged after {matched} hours: {difference}");
    }

    [Fact]
    public void ARecordedTraceReplaysAgainstItself()
    {
        var text = Record(3, 1);
        using var doc = JsonDocument.Parse(text);
        var frames = doc.RootElement.GetProperty("frames").EnumerateArray().Select(Read).ToList();
        Assert.Equal(25, frames.Count);
        Assert.Equal(9, frames[0].Agents.Count);
        var world = Worlds.CreateWorld(3);
        for (var hour = 1; hour < frames.Count; hour++)
        {
            SimLoop.Simulate(world, 40);
            Assert.Null(Compare(frames[hour], Trace(world), 1e-6));
        }
    }

    [Fact]
    public void ReportsTheTimeForOneSimDay()
    {
        var world = Worlds.CreateWorld(7);
        var watch = Stopwatch.StartNew();
        for (var hour = 0; hour < 24; hour++) SimLoop.Simulate(world, 40);
        watch.Stop();
        output.WriteLine($"one sim day headless, with lives: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(2, world.Clock.Day);
    }
}
