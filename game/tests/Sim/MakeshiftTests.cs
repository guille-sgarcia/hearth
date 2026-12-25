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
            if (other.Role != "player") other.Life!.Autonomy = "off";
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

    /// <summary>They lay down where they stood, across the bookcase or half through the wall: head, knees and feet need room too.</summary>
    [Theory]
    [InlineData("ash-house")]
    [InlineData("birch-house")]
    [InlineData("maple-house")]
    [InlineData("willow-house")]
    public void WhoeverSleepsOnTheFloorHasRoomToLie(string home)
    {
        var (world, nia) = Bedless();
        nia.HomeChunkId = home;
        world.Objects.RemoveAll((o) => o.ChunkId == home && (o.Kind == "bed" || ObjectActions.FixtureOf(o) is "lounge" or "seat"));
        var wrong = new List<string>();
        foreach (var from in world.Objects.Where((o) => o.ChunkId == home && (o.Story ?? 0) == 0 && o.Unreachable != true).ToList())
        {
            Actions.CancelAction(world, nia);
            (nia.X, nia.Z, nia.Story, nia.Needs.Energy) = (from.UseX, from.UseZ, 0, 5);
            for (var i = 0; i < 400 && nia.Action?.Type != "linger"; i++)
            {
                if (nia.Action == null || nia.Action.Type == "idle") Actions.BeginIntent(world, nia, new Intent { Type = "sleep", OfferId = Makeshift.FLOOR_ID });
                else Actions.ProgressAction(world, nia, 0.3, 0.45);
            }
            if (nia.Action?.Type != "linger") { wrong.Add($"{from.Id}: {nia.Action?.Type} at {nia.X:0.00},{nia.Z:0.00}"); continue; }
            for (var along = -0.8; along <= 0.7; along += 0.1)
            {
                var (x, z) = (nia.X + Math.Sin(nia.Yaw) * along, nia.Z + Math.Cos(nia.Yaw) * along);
                if (Grid.BodyBlocked(x, z, 0.12, nia.Story ?? 0)) { wrong.Add($"{from.Id}: lies through something at {x:0.00},{z:0.00}"); break; }
            }
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>Someone who had a plate in hand held it all night.</summary>
    [Fact]
    public void NothingIsInHandAsleepOnTheFloor()
    {
        var (world, nia) = Bedless();
        nia.Carried = new Carried { Kind = "dish" };
        Assert.Equal("plate", Live.Held(world, nia));
        Until(world, () => Sleeps(nia), 60);
        nia.Carried = new Carried { Kind = "dish" };
        Assert.Equal("linger", nia.Action?.Type);
        Assert.Null(Live.Held(world, nia));
    }

    /// <summary>The desk chair's back is drawn from 13.80 to 13.86, the seat to 14.20: whoever sleeps there sits clear of the one and on the other.</summary>
    [Theory]
    [InlineData("sleep")]
    [InlineData("sit")]
    public void WhoeverSitsInTheDeskChairIsNotInItsBack(string verb)
    {
        var chair = new ObjectSnapshot { Id = "ash-desk-chair", Kind = "sofa", Fixture = "seat", X = 13.95, Z = 7.15, UseX = 13.3, UseZ = 7.15 };
        var agent = new AgentSnapshot { Id = "mira", Action = "use", Verb = verb, Clip = "sit", ObjectId = chair.Id, Stage = "hold" };
        var place = Hearth.Play.Placing.Of(agent, new SimSnapshot(), new Dictionary<string, ObjectSnapshot> { [chair.Id] = chair });
        Assert.Equal(Hearth.People.PoseKind.Sit, place.Kind);
        Assert.Equal(verb == "sleep", place.Sleeping);
        Assert.InRange(place.X, 13.86 + 0.14, 14.20 - 0.1);
        Assert.Equal(7.15, place.Z, 2);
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
