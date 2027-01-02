using System;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Timing")]
public class SpeedFigures
{
    /// <summary>Asked for with HEARTH_SPEED=days:seed,seed: milliseconds for an hour of a lane at the fastest pace, a lane at a time. The first is cold: it pays for compiling everything once.</summary>
    [Fact]
    public void AnHourOfTheLaneInMilliseconds()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_SPEED") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':');
        foreach (var seed in parts[1].Split(',').Select(int.Parse))
        {
            var world = Worlds.CreateLane(seed);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            // (HEARTH_ALONE=1: nobody moves in, so that as many people are counted as on a lane without the stories.)
            if (Environment.GetEnvironmentVariable("HEARTH_ALONE") == "1") typeof(SpeedFigures).Assembly.GetType("Hearth.Core.Tests.Sim.NobodyMovesIn")?.GetMethod("On")!.Invoke(null, new object[] { world });
            double Now() => world.Clock.Day * 1440 + world.Clock.Minute;
            var (start, watch) = (Now(), Stopwatch.StartNew());
            while (Now() - start < int.Parse(parts[0]) * 1440) SimLoop.Simulate(world, Time.SUBSTEP);
            Console.WriteLine($"SPEED {seed}: {watch.Elapsed.TotalMilliseconds / (int.Parse(parts[0]) * 24):0.000} ms an hour, {world.Agents.Count} people");
        }
    }
}
