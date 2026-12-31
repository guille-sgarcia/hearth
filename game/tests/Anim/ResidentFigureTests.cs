using System.Linq;
using Hearth.Core.Sim;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>The figures the game is shipped with are the ones it asks for: whoever cuts them ahead of time and the view that draws them come by one way to one look, which is what a figure is kept under.</summary>
public class ResidentFigureTests
{
    [Fact]
    public void AllNineWhoAreCutAheadAreFoundAtFirstPlay()
    {
        // What is cut ahead of time (Play/BakeFigures): each resident of a new lane, as they are.
        var ahead = Worlds.CreateLane(7).Agents.ToDictionary(a => ResidentLook.Of(a).ToJson(), a => a.Id);
        Assert.Equal(9, ahead.Count);
        // What is asked for by a new game: what the view is told of each, once the lane has begun to live.
        var world = Worlds.CreateLane(7); Life.Ensure(world); LifeStages.StageOf(world.Agents[0]);
        var snap = new SimSnapshot(); snap.Fill(world, 1, 1, 1, 1);
        Assert.Equal(9, snap.Agents.Count);
        foreach (var agent in snap.Agents)
            Assert.True(ahead.TryGetValue(ResidentLook.Of(agent.Appearance, agent.Id, agent.DrawnStage).ToJson(), out var id) && id == agent.Id, $"{agent.Id} ({agent.DrawnStage}) would be cut anew");
        // (By the broad stage alone, as it was, most of them are not.)
        Assert.Contains(world.Agents, a => !ahead.ContainsKey(ResidentLook.Of(a.Appearance, a.Id, LifeStages.StageOf(a)).ToJson()));
    }
}
