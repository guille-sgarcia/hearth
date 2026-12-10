using System;
using System.Diagnostics;
using System.Threading;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class SimThreadTests
{
    [Fact]
    public void AdvancingByHandRunsTheSameSubstepsAsSimulate()
    {
        var direct = Worlds.CreateWorld(7);
        for (var i = 0; i < 200; i++) SimLoop.Simulate(direct, Time.SUBSTEP);
        var threaded = Worlds.CreateWorld(7);
        var sim = new SimThread(threaded);
        for (var i = 0; i < 100; i++) sim.Advance(0.1);
        var snapshot = sim.Latest();
        Assert.Equal(200, snapshot.Substeps);
        Assert.Equal(direct.Clock.Minute, snapshot.Minute);
        for (var i = 0; i < direct.Agents.Count; i++)
        {
            Assert.Equal(direct.Agents[i].X, snapshot.Agents[i].X);
            Assert.Equal(direct.Agents[i].Z, snapshot.Agents[i].Z);
            Assert.Equal(direct.Agents[i].Needs.Hunger, snapshot.Agents[i].Hunger);
        }
    }

    [Fact]
    public void ThePaceMultipliesRealTimeAndZeroHoldsIt()
    {
        var sim = new SimThread(Worlds.CreateWorld(7)) { Pace = 4 };
        sim.Advance(0.5);
        Assert.Equal(40, sim.Latest().Substeps);
        sim.Pace = 0;
        sim.Advance(10);
        Assert.Equal(40, sim.Latest().Substeps);
    }

    [Fact]
    public void ALongStallIsDroppedRatherThanCaughtUp()
    {
        var sim = new SimThread(Worlds.CreateWorld(7));
        sim.Advance(60);
        Assert.Equal(SimThread.MAX_CATCH_UP, sim.Latest().Substeps);
        sim.Advance(0.05);
        Assert.Equal(SimThread.MAX_CATCH_UP + 1, sim.Latest().Substeps);
    }

    [Fact]
    public void ASnapshotHeldByTheViewIsNotWrittenWhileItHoldsIt()
    {
        var sim = new SimThread(Worlds.CreateWorld(7));
        sim.Advance(0.05);
        var held = sim.Latest();
        var frame = held.Frame;
        var minute = held.Minute;
        for (var i = 0; i < 10; i++) sim.Advance(0.05);
        Assert.Equal(frame, held.Frame);
        Assert.Equal(minute, held.Minute);
        var next = sim.Latest();
        Assert.NotSame(held, next);
        Assert.True(next.Frame > frame);
        Assert.Same(next, sim.Latest());
    }

    [Fact]
    public void CommandsRunOnTheSimBetweenSubsteps()
    {
        var sim = new SimThread(Worlds.CreateWorld(7));
        sim.SetControl(1, 0);
        sim.SetTimeScale(0);
        sim.Advance(0.05);
        var held = sim.Latest();
        Assert.Equal(0, held.TimeScale);
        var save = sim.Save("2026-01-01T00:00:00.000Z");
        sim.Advance(0);
        Assert.True(save.IsCompleted);
        Assert.Contains("\"savedAt\":\"2026-01-01T00:00:00.000Z\"", save.GetAwaiter().GetResult());
    }

    [Fact]
    public void ReplacingTheWorldPublishesTheNewOne()
    {
        var sim = new SimThread(Worlds.CreateWorld(7));
        var before = sim.Latest().WorldVersion;
        var next = Worlds.CreateWorld(42);
        next.Clock.Minute = 123;
        sim.ReplaceWorld(next);
        sim.Advance(0);
        var snapshot = sim.Latest();
        Assert.Equal(before + 1, snapshot.WorldVersion);
        Assert.Equal(123, snapshot.Minute);
    }

    [Fact]
    public void TheThreadRunsTheSimAndTheViewReadsItWithoutLocks()
    {
        using var sim = new SimThread(Worlds.CreateWorld(7)) { Pace = 8 };
        sim.Start();
        var watch = Stopwatch.StartNew();
        long lastFrame = 0;
        var reads = 0;
        while (watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            var snapshot = sim.Latest();
            Assert.True(snapshot.Frame >= lastFrame);
            Assert.Equal(snapshot.Agents.Count > 0, true);
            lastFrame = snapshot.Frame;
            reads += 1;
            if (snapshot.Substeps >= 40) break;
            Thread.Sleep(5);
        }
        sim.Stop();
        Assert.Null(sim.Failure);
        Assert.True(sim.Latest().Substeps >= 40, $"only {sim.Latest().Substeps} substeps in {reads} reads");
    }
}
