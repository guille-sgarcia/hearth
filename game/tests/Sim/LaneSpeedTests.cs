using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// What a tick of the sim costs. It names nothing of crime, so the same file runs on a core without it.
/// <c>HEARTH_SPEED="seed days off|mine|everyone|new"</c> ("new": everyone and the small cases, as a new game begins).
/// </summary>
[Collection("Walk field")]
public class LaneSpeedTests
{
    [Fact]
    public void Ticks()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_SPEED") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        var (seed, days, mode) = (double.Parse(parts[0]), double.Parse(parts[1]), parts[2]);
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(seed);
            Life.Ensure(world);
            var crime = typeof(World).Assembly.GetType("Hearth.Core.Sim.Crime");
            void Call(string name, object with) => crime?.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new[] { world, with });
            Call("SetDark", mode == "new" ? "everyone" : mode == "station" ? "off" : mode);
            if (mode is "new" or "station") Call("SetPetty", true);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            // (Two days first, for the compiler and the caches.)
            var warm = Life.Now(world) + 2 * 1440;
            while (Life.Now(world) < warm) SimLoop.Simulate(world, 1);
            GC.Collect();
            var end = Life.Now(world) + days * 1440;
            var ticks = new List<double>(400000);
            var watch = new Stopwatch();
            double people = 0;
            while (Life.Now(world) < end)
            {
                watch.Restart();
                SimLoop.Simulate(world, Time.SUBSTEP);
                ticks.Add(watch.Elapsed.TotalMilliseconds);
                people += world.Agents.Count;
            }
            var total = ticks.Sum();
            var hours = days * 24;
            people /= ticks.Count;
            ticks.Sort();
            Console.WriteLine($"OUT speed {mode} {seed} hour {total / hours:0.000} ms tick {total / ticks.Count * 1000:0.0} us people {people:0.0} p50 {ticks[ticks.Count / 2] * 1000:0.0} us p999 {ticks[(int)(ticks.Count * 0.999)]:0.00} ms worst {ticks[^1]:0.0} ms over30 {ticks.Count((t) => t > 30)}");
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
