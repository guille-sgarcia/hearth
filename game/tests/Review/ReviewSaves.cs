using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>
/// Saved, read back, and gone on with for a day beside the lane that was never saved: every place where the two are not the same. It names nothing of
/// crime, so that it runs on the branch before too. <c>REVIEW_SAVES="seed days"</c>.
/// </summary>
[Collection("Walk field")]
public class ReviewSaves : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    /// <summary>Where two saves part, as paths without numbers, each with an example.</summary>
    public static SortedDictionary<string, string> Parts(string a, string b)
    {
        var parts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (a == b) return parts;
        void Say(string at, string what) { if (!parts.ContainsKey(at)) parts[at] = what; }
        static string Short(JsonNode? node) { var text = node?.ToJsonString() ?? "null"; return text.Length > 90 ? text[..90] : text; }
        void Walk(JsonNode? x, JsonNode? y, string at)
        {
            if (x is JsonObject one && y is JsonObject two)
            {
                foreach (var key in one.Select((pair) => pair.Key).Concat(two.Select((pair) => pair.Key)).Distinct().ToList())
                    if (!one.ContainsKey(key) || !two.ContainsKey(key)) Say($"{at}.{key}", one.ContainsKey(key) ? $"only running: {Short(one[key])}" : $"only read back: {Short(two[key])}");
                    else Walk(one[key], two[key], $"{at}.{key}");
            }
            else if (x is JsonArray list && y is JsonArray other)
            {
                if (list.Count != other.Count) { Say(at + "[]", $"{list.Count} vs {other.Count}; first {Short(list.FirstOrDefault())} vs {Short(other.FirstOrDefault())}"); return; }
                for (var n = 0; n < list.Count; n++) Walk(list[n], other[n], at + "[]");
            }
            else if ((x?.ToJsonString() ?? "null") != (y?.ToJsonString() ?? "null")) Say(at, $"{Short(x)} vs {Short(y)}");
        }
        Walk(JsonNode.Parse(a), JsonNode.Parse(b), "");
        return parts;
    }

    [Fact]
    public void ReadBackAndGoneOn()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_SAVES") is not { Length: > 0 } asked) return;
        var (seed, days) = (double.Parse(asked.Split(' ')[0]), double.Parse(asked.Split(' ')[1]));
        BuildLife.ResetPublished();
        var world = Hearth.Core.Menu.NewGames.Begin(seed, null);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var random = new Random((int)seed);
        var from = Life.Now(world);
        foreach (var at in Enumerable.Range(0, 5).Select((n) => from + (5 + n * (days - 8) / 5 + random.NextDouble() * (days - 8) / 6) * 1440))
        {
            while (Life.Now(world) < at) SimLoop.Simulate(world, 1);
            var text = SaveFormat.SaveWorld(world, "x");
            var back = SaveFormat.LoadWorld(text);
            foreach (var (path, what) in Parts(text, SaveFormat.SaveWorld(back, "x"))) Console.WriteLine($"OUT SAVE {seed} day {world.Clock.Day:0} at once {path}: {what}");
            back.Clock.TimeScale = world.Clock.TimeScale;
            var end = Life.Now(world) + 1440;
            while (Life.Now(back) < end) SimLoop.Simulate(back, 1);
            BuildLife.PublishHousehold(world);
            while (Life.Now(world) < end) SimLoop.Simulate(world, 1);
            var parts = Parts(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(back, "x"));
            Console.WriteLine($"OUT SAVE {seed} day {world.Clock.Day:0} a day on: {(parts.Count == 0 ? "the same" : $"{parts.Count} places")}");
            foreach (var (path, what) in parts.Take(12)) Console.WriteLine($"OUT SAVE {seed} day {world.Clock.Day:0} a day on {path}: {what}");
        }
    }
}
