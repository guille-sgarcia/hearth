using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class TelevisionPowerTests
{
    const string Set = "ash-television";
    static SimSnapshot Snapshot(World world)
    {
        var snapshot = new SimSnapshot();
        snapshot.Fill(world, 1, 1, 1, 1);
        return snapshot;
    }

    [Fact]
    public void OnlyActualWatchersKeepTheirSetOn()
    {
        var screen = new TelevisionPower();
        var snapshot = new SimSnapshot();
        Assert.False(screen.Update(snapshot, Set, 0));
        var viewer = new AgentSnapshot { Action = "use", ObjectId = Set, Clip = "watch", Stage = "hold" };
        snapshot.Agents.Add(viewer with { Action = "go" });
        Assert.False(screen.Update(snapshot, Set, 0));
        snapshot.Agents[0] = viewer with { Stage = "enter", StageTime = .1 };
        Assert.False(screen.Update(snapshot, Set, .1));
        snapshot.Agents[0] = viewer;
        Assert.False(screen.Update(snapshot, "another-tv", .1));
        Assert.True(screen.Update(snapshot, Set, .1));
        snapshot.Agents.Add(viewer with { Id = "second" });
        snapshot.Agents[0] = viewer with { Stage = "exit", StageTime = .5 };
        Assert.True(screen.Update(snapshot, Set, 5));
        snapshot.Agents.RemoveAt(1);
        Assert.True(screen.Update(snapshot, Set, .1));
        Assert.False(screen.Update(snapshot, Set, .3));
    }

    [Fact]
    public void ReplacementDoesNotLightUpForADepartingViewer()
    {
        var snapshot = new SimSnapshot();
        snapshot.Agents.Add(new AgentSnapshot { Action = "use", ObjectId = Set, Clip = "watch", Stage = "exit" });
        Assert.False(new TelevisionPower().Update(snapshot, Set, .016));
    }

    [Fact]
    public void InterruptionAndWorldReplacementClearThePicture()
    {
        var screen = new TelevisionPower();
        var snapshot = new SimSnapshot();
        snapshot.Agents.Add(new AgentSnapshot { Action = "use", ObjectId = Set, Clip = "watch", Stage = "hold" });
        Assert.True(screen.Update(snapshot, Set, 1));
        snapshot.Agents.Clear();
        Assert.False(screen.Update(snapshot, Set, .5));
        snapshot.Agents.Add(new AgentSnapshot { Action = "use", ObjectId = Set, Clip = "watch", Stage = "hold" });
        Assert.True(screen.Update(snapshot, Set, 1));
        Assert.False(screen.Update(new SimSnapshot { WorldVersion = 2 }, Set, 0));
    }

    [Fact]
    public void RestoredWatchActionPowersTheSetWithoutASavedSwitch()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(11);
            var viewer = world.Agents.First(a => a.Id == "adele");
            var tv = world.Objects.First(o => o.Id == Set);
            foreach (var obj in world.Objects.Where(o => o.OccupantId == viewer.Id)) obj.OccupantId = null;
            tv.OccupantId = viewer.Id;
            viewer.Action = new Hearth.Core.Sim.Action
            {
                Type = "use", Clip = "watch", Verb = "sit", ObjectId = Set, Stage = "hold", Remaining = 6, Label = "Watch"
            };
            Assert.True(new TelevisionPower().Update(Snapshot(world), Set, 0));
            var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "tv"));
            Assert.True(new TelevisionPower().Update(Snapshot(loaded), Set, 0));
        }
        finally
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
    }
}
