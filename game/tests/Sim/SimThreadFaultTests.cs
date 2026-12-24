using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>When something throws on the sim's thread, or the game is shut while something is asked of it.</summary>
[Collection("Walk field")]
public class SimThreadFaultTests
{
    static bool Until(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(20)) return false;
            Thread.Sleep(5);
        }
        return true;
    }

    [Fact]
    public void ACommandThatThrowsIsDroppedAndTheDayGoesOn()
    {
        using var sim = new SimThread(Worlds.CreateWorld(7)) { Pace = 8 };
        sim.Start();
        sim.Post((_) => throw new InvalidOperationException("no such chair"));
        Exception? fault = null;
        Assert.True(Until(() => (fault = sim.TakeFault()) != null));
        Assert.Equal("no such chair", fault!.Message);
        var at = sim.Latest().Substeps;
        Assert.True(Until(() => sim.Latest().Substeps > at + 5));
        Assert.Null(sim.Failure);
        Assert.Null(sim.TakeFault());
    }

    [Fact]
    public void AStepThatThrowsHoldsTheDayAndALoadedWorldGoesOn()
    {
        using var sim = new SimThread(Worlds.CreateWorld(7)) { Pace = 8 };
        sim.Start();
        // Nothing a step can work with.
        sim.Post((world) => { world.Agents = null!; return world; });
        Assert.True(Until(() => sim.Failure != null || sim.TakeFault() != null));
        // Asked things are still answered, rather than waited on for ever.
        Assert.True(sim.Ask((world) => world.Seed).Wait(TimeSpan.FromSeconds(20)));
        var good = Worlds.CreateWorld(42);
        sim.ReplaceWorld(good);
        Assert.True(Until(() => sim.Latest().Seed == 42 && sim.Latest().Substeps > 5));
        Assert.Null(sim.Failure);
    }

    [Fact]
    public void ASaveAskedForAsTheGameShutsIsStillMade()
    {
        var sim = new SimThread(Worlds.CreateWorld(7));
        var save = sim.Save();
        sim.Dispose();
        Assert.True(save.Wait(TimeSpan.FromSeconds(20)));
        Assert.Contains("\"agents\"", save.Result);
        // Afterwards nothing throws and nothing is waited on for ever.
        sim.Post((world) => world);
        sim.SetControl(1, 0);
        Assert.True(sim.Ask((world) => world.Seed).IsCanceled);
        sim.Dispose();
    }

    [Fact]
    public void ALoadedWorldsHouseIsWalkedInAtOnceWithTheClockHeld()
    {
        try
        {
            BuildLife.ResetPublished();
            var plain = Worlds.CreateLane(7);
            BuildLife.PublishHousehold(plain);
            var built = Worlds.CreateLane(7);
            var session = new BuildingSession("cinder-lane", built.Building);
            session.Replace(BuildLife.AdoptStructure(session.Model, "maple-house"));
            Assert.True(session.AddFurniture(new FurniturePiece { Id = "mine", Kind = "table", Position = new Vec2(10, -18), Rotation = 0, Footprint = new Footprint(1.4, 0.8), Story = 0 }).Ok);
            built.Building = session.Model;
            built.BuildRevision += 1;
            using var sim = new SimThread(plain) { Pace = 0 };
            sim.ReplaceWorld(built);
            sim.Advance(0);
            Assert.Contains(sim.Latest().Objects, (o) => o.Id == "raised-mine");
        }
        finally
        {
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
        }
    }
}
