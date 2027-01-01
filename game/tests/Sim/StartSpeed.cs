using System;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool, the same on both sides: HEARTH_STARTS=1. Milliseconds to begin a game, the first (cold) and then the median of twenty.</summary>
[Collection("Timing")]
public class StartSpeed
{
    [Fact]
    public void Run()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_STARTS") == null) return;
        var fresh = typeof(StartSpeed).Assembly.GetType("Hearth.Core.Tests.Sim.ReviewCards")?.GetMethod("Fresh");
        void Time(string what, Action<int> one)
        {
            var all = Enumerable.Range(1, 21).Select((i) => { var c = Stopwatch.StartNew(); one(i); return c.Elapsed.TotalMilliseconds; }).ToList();
            var rest = all.Skip(1).OrderBy((x) => x).ToList();
            Console.WriteLine($"START {what}: first {all[0]:0} ms, median {rest[10]:0.0}, longest after {rest[^1]:0}");
        }
        if (Environment.GetEnvironmentVariable("HEARTH_STARTS") == "fresh" && fresh != null) { Time("new lane, furnished", (i) => fresh.Invoke(null, new object[] { (double)i })); Time("new lane, bare", (i) => ReviewBare(i)); }
        Time("classic", (i) => NewGames.Begin(i, null, null, 0.5));
    }
    static void ReviewBare(int i) => typeof(World).Assembly.GetType("Hearth.Core.Sim.Casts")!.GetMethod("CreateLane")!.Invoke(null, typeof(World).Assembly.GetType("Hearth.Core.Sim.Casts")!.GetMethod("CreateLane")!.GetParameters().Select((p, n) => n == 0 ? (object)(double)i : p.DefaultValue).ToArray());
}
