using System;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Sim speed, in sim days a second, for the README's numbers. Runs only with HEARTH_BENCH=1:
/// `HEARTH_BENCH=1 dotnet test tests -c Release --filter TownBench --logger "console;verbosity=detailed"`.
/// </summary>
public class TownBenchTests
{
    readonly ITestOutputHelper output;
    public TownBenchTests(ITestOutputHelper output) => this.output = output;

    double DaysPerSecond(World world, double days, bool watch)
    {
        var step = 1 / Time.DEFAULT_TIMESCALE;
        if (watch) world.Watch = new Watch { X = -60, Z = -40 };
        var end = world.Clock.Day + days;
        var clock = Stopwatch.StartNew();
        while (world.Clock.Day < end) SimLoop.Simulate(world, step);
        return days / clock.Elapsed.TotalSeconds;
    }

    [Fact]
    public void SimDaysPerSecond()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_BENCH") != "1") return;
        DaysPerSecond(Worlds.CreateLane(1), 0.25, false); // warm up
        output.WriteLine($"TypeScript lane, 5 people:          {DaysPerSecond(Worlds.CreateWorld(7), 2, false):0.00} sim days/s");
        output.WriteLine($"Full lane, 9 people:                {DaysPerSecond(Worlds.CreateLane(7), 2, false):0.00} sim days/s");
        output.WriteLine($"Full lane, camera away from all:    {DaysPerSecond(Worlds.CreateLane(7), 2, true):0.00} sim days/s");
        var off = Worlds.CreateLane(7);
        off.Town!.Rhythm = false;
        output.WriteLine($"Full lane, no town rhythm:          {DaysPerSecond(off, 2, false):0.00} sim days/s");
    }
}
