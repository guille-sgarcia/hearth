using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>A home with no bed: they sleep on the sofa, in a chair or on the floor, wake less rested, and know why.</summary>
[Collection("Walk field")]
public class MakeshiftTests : IDisposable
{
    public MakeshiftTests() => BuildLife.ResetPublished();

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    /// <summary>Maple House at ten at night with Nia worn out in it, its beds gone, and only some of what one can sit on.</summary>
    static (World World, Agent Nia) Bedless(params string[] keep)
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        world.Clock.Minute = 22 * 60;
        var nia = world.Agents.First((a) => a.Role == "resident" && LifeStages.StageOf(a) != "child");
        foreach (var other in world.Agents.Where((a) => a != nia))
        {
            Actions.CancelAction(world, other);
            other.Life!.Autonomy = "off"; // The played person can now claim the same sofa.
        }
        world.Objects.RemoveAll((o) => o.ChunkId == nia.HomeChunkId && (o.Kind == "bed" || ObjectActions.FixtureOf(o) is "lounge" or "seat" && !keep.Contains(ObjectActions.FixtureOf(o))));
        Actions.CancelAction(world, nia);
        var stand = world.Objects.First((o) => o.ChunkId == nia.HomeChunkId && o.Kind is "sink" or "cupboard" or "fridge" && (o.Story ?? 0) == 0 && o.ChunkId == nia.HomeChunkId);
        (nia.X, nia.Z, nia.Story, nia.ThinkAt) = (stand.UseX, stand.UseZ, 0, 0);
        (nia.Needs.Energy, nia.Needs.Hunger) = (0, 90);
        return (world, nia);
    }

    static bool Sleeps(Agent agent) => agent.Action is { Verb: "sleep" } and ({ Type: "use" } or { Type: "linger" });

    static void Until(World world, Func<bool> done, double minutes)
    {
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        for (var i = 0; i < minutes / 0.45 && !done(); i++) SimLoop.Simulate(world, 0.05);
    }

    /// <summary>Before, whatever they began was broken off for being exhausted: a minute's wash, and across to the other sink, all night.</summary>
    [Theory]
    [InlineData("lounge", Makeshift.SOFA, 80)]
    [InlineData("seat", Makeshift.CHAIR, 65)]
    [InlineData("", Makeshift.FLOOR, 55)]
    public void SomeoneWornOutWithoutABedSleepsOnWhatThereIs(string keep, string where, double rest)
    {
        var (world, nia) = Bedless(keep);
        Until(world, () => Sleeps(nia), 60);
        Assert.True(Sleeps(nia), $"{nia.Action?.Type} {nia.Action?.ObjectId} at {nia.X:0.0},{nia.Z:0.0}");
        Assert.Equal(where, nia.Action!.Label);
        Assert.Equal("sleep", SocialModel.PostureOf(nia));
        Until(world, () => !Sleeps(nia), 14 * 60);
        Assert.False(Sleeps(nia));
        // Through the night, not up again at midnight; up less rested than from a bed; and it says why.
        var wake = Rhythm.WakeMinute(world, nia, world.Clock.Day);
        Assert.InRange(world.Clock.Minute, wake - 15, wake + 30);
        Assert.InRange(nia.Needs.Energy, rest - 12, rest);
        Assert.Contains(nia.Life!.Moodlets, (m) => m.Id == "no-bed" && m.Value < 0 && m.Label.EndsWith("no bed", StringComparison.Ordinal));
    }

    /// <summary>With a bed free nobody takes the sofa; with someone else asleep in the only one, they do.</summary>
    [Fact]
    public void TheSofaIsOnlyForWhoHasNoBed()
    {
        var world = Worlds.CreateLane(11);
        BuildLife.PublishHousehold(world);
        SimLoop.Simulate(world, 0.05);
        var me = world.Agents.First((a) => a.Role == "player");
        me.Needs.Energy = 10;
        var beds = world.Objects.Where((o) => o.ChunkId == me.HomeChunkId && o.Kind == "bed").ToList();
        Assert.NotEmpty(beds);
        Assert.False(Makeshift.NoBed(world, me));
        var others = world.Agents.Where((a) => a != me).Take(beds.Count).ToList();
        for (var i = 0; i < beds.Count; i++)
        {
            beds[i].OccupantId = others[i].Id;
            Channels.Place(Channels.EnsureChannels(others[i]), new Hearth.Core.Sim.Action { Type = "use", ObjectId = beds[i].Id, Verb = "sleep", Clip = "sleep", Remaining = 300, Stage = "hold", StageTime = 0 });
            Channels.Mirror(others[i]);
        }
        Assert.True(Makeshift.NoBed(world, me));
    }

    /// <summary>Saved half way through a night on the floor, the copy sleeps on and wakes when the first does.</summary>
    [Fact]
    public void ANightOnTheFloorIsSaved()
    {
        var (world, nia) = Bedless();
        Until(world, () => Sleeps(nia), 60);
        Until(world, () => false, 60);
        Assert.Equal("linger", nia.Action?.Type);
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-01-01T00:00:00.000Z"));
        var same = copy.Agents.First((a) => a.Id == nia.Id);
        Assert.Equal(Makeshift.FLOOR, same.Action?.Label);
        Assert.Equal(nia.Action!.Remaining, same.Action!.Remaining);
        Until(copy, () => !Sleeps(same), 14 * 60);
        Assert.Contains(same.Life!.Moodlets, (m) => m.Id == "no-bed");
    }
}
