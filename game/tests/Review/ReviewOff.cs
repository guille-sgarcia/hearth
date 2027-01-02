using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>
/// Ordinary life, on this branch and on the one before it: names nothing of crime, so that the same file runs on both. <c>REVIEW_OFF="seed days off|mine lane|game"</c>:
/// a letter for each day of the whole save (without what is only here), and what the lane came to.
/// </summary>
[Collection("Walk field")]
public class ReviewOff : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    [Fact]
    public void TheSameLife()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_OFF") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        var (seed, days, dark, kind) = (double.Parse(parts[0]), double.Parse(parts[1]), parts[2], parts[3]);
        BuildLife.ResetPublished();
        var world = kind == "game" ? Hearth.Core.Menu.NewGames.Begin(seed, null) : Worlds.CreateLane(seed);
        Life.Ensure(world);
        typeof(World).Assembly.GetType("Hearth.Core.Sim.Crime")?.GetMethod("SetDark", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new object[] { world, dark });
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var letters = new StringBuilder();
        var today = world.Clock.Day;
        var end = Life.Now(world) + days * 1440;
        var crime = world.Life!.GetType().GetProperty("Crime");
        string Text()
        {
            var had = crime?.GetValue(world.Life);
            crime?.SetValue(world.Life, null);
            var text = SaveFormat.SaveWorld(world, "x");
            crime?.SetValue(world.Life, had);
            return text;
        }
        while (Life.Now(world) < end)
        {
            SimLoop.Simulate(world, 1);
            if (world.Clock.Day == today) continue;
            today = world.Clock.Day;
            letters.Append(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Text())))[..4]);
            if (Environment.GetEnvironmentVariable("REVIEW_DUMP") is { } dump) File.WriteAllText($"{dump}-{today:000}.json", Text());
        }
        var police = world.Life.GetType().GetProperty("Police")?.GetValue(world.Life) != null;
        Console.WriteLine($"OUT OFF {asked} people {world.Agents.Count} police {police} friends {world.Life.Bonds.Count((bond) => bond.Stage is "friend" or "good_friend" or "close_friend")} feuds {world.Life.Bonds.Count((bond) => bond.Feud != "")} partners {world.Life.Bonds.Count((bond) => bond.Romance is "partners" or "living")} mood {world.Agents.Average((agent) => agent.Life?.Mood ?? 0):0.0} marks {world.Economy.Households.Sum((home) => home.Marks):0} jobs {world.Economy.Households.Sum((home) => home.Employments.Count)} | {letters}");
    }
}
