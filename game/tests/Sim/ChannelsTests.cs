using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/channels.test.ts.</summary>
public class ChannelsTests
{
    static Agent PlayerOf(World world) => world.Agents.First((agent) => agent.Role == "player");

    /// <summary>Keep the other people from taking a piece or starting their own day.</summary>
    internal static void Park(World world, string exceptId)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Id == exceptId) continue;
            agent.Action = new SimAction { Type = "talk", PartnerId = exceptId, Remaining = 8000 };
            agent.Channels = null;
            JsJson.DeleteKey(agent, "channels");
            agent.SocialCooldown = 400;
            agent.Queue = new List<QueuedUse>();
            agent.ThinkAt = 9_000_000;
        }
    }

    static string? Name(SimAction? action) => action == null ? null : action.Type switch
    {
        "talk" => "talk",
        "go" => "walk",
        "shift" => "shift",
        "ride" => "ride",
        _ => action.Verb,
    };

    sealed record Kinds(string? Posture, string? Hands, string? Attention, List<string> Paused);

    static Kinds KindsOf(Agent agent)
    {
        var body = Channels.ReadChannels(agent);
        return new Kinds(Name(body.Posture), Name(body.Hands), Name(body.Attention),
            (agent.Channels?.Paused ?? new List<PausedActivity>()).Select((item) => $"{item.Channel}:{Name(item.Action)}").ToList());
    }

    static SimAction Sit(SimObject seat, double remaining, double stageTime = 0) => new()
    {
        Type = "use", ObjectId = seat.Id, Verb = "sit", Clip = "sit", Remaining = remaining, Stage = "hold", StageTime = stageTime, Label = "Sit",
    };

    static SimObject Obj(World world, string id) => world.Objects.First((obj) => obj.Id == id);

    [Fact]
    public void SitsAndEatsAtTheSameTime()
    {
        var world = Worlds.CreateWorld(3);
        var mira = PlayerOf(world);
        Park(world, mira.Id);
        var table = Obj(world, "ash-table");
        var seat = Obj(world, "ash-seat");
        var approach = ObjectActions.ApproachOf(world, table, mira.Id, "eat");
        mira.X = approach.X;
        mira.Z = approach.Z;
        mira.Story = table.Story ?? 0;
        mira.Action = Sit(seat, 30);
        seat.OccupantId = mira.Id;
        var started = Actions.QueueUse(world, mira, table.Id, "eat");
        Assert.Equal(new Outcome(true), started);
        var kinds = KindsOf(mira);
        Assert.Equal(("sit", "eat", (string?)null), (kinds.Posture, kinds.Hands, kinds.Attention));

        var sit = mira.Channels?.Posture;
        var eat = mira.Channels?.Hands;
        Assert.True(sit?.Type == "use" && eat?.Type == "use", "channels were not split");
        var sitLeft = sit!.Remaining;
        var eatLeft = eat!.Remaining;
        Actions.ProgressAction(world, mira, 1, 0);
        Assert.Equal("hold", eat.Stage);
        Actions.ProgressAction(world, mira, 0.1, 1);
        Assert.True(sit.Remaining < sitLeft);
        Assert.True(eat.Remaining < eatLeft);
        Assert.Equal("sit", KindsOf(mira).Posture);
        Assert.Equal("eat", KindsOf(mira).Hands);
    }

    [Fact]
    public void WalksAndTalksAtTheSameTime()
    {
        var world = Worlds.CreateWorld(4);
        var mira = PlayerOf(world);
        var jonah = world.Agents.First((agent) => agent.Id == "jonah");
        Park(world, mira.Id);
        jonah.Action = null;
        jonah.Queue = new List<QueuedUse>();
        jonah.X = mira.X + 0.9;
        jonah.Z = mira.Z;
        jonah.SocialCooldown = 0;
        mira.Action = new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(mira.X + 6, mira.Z, 0) }, Next = Followup.Idle(), Stuck = 0 };
        var x = mira.X;
        Actions.BeginIntent(world, mira, new Intent { Type = "seek", PartnerId = jonah.Id });
        Assert.Equal("walk", KindsOf(mira).Posture);
        Assert.Equal("talk", KindsOf(mira).Attention);
        var talk = mira.Channels?.Attention;
        Assert.True(talk?.Type == "talk", "talk did not start");
        var left = talk!.Remaining;
        SimLoop.Simulate(world, 0.45);
        Assert.True(mira.X > x + 0.2);
        Assert.Equal("walk", KindsOf(mira).Posture);
        Assert.Equal("talk", KindsOf(mira).Attention);
        Assert.True(talk.Remaining < left);
        Assert.Equal("talk", KindsOf(jonah).Attention);
    }

    [Fact]
    public void PausesHandsAndAttentionForSleepThenResumesThem()
    {
        var world = Worlds.CreateWorld(5);
        var mira = PlayerOf(world);
        Park(world, mira.Id);
        var table = Obj(world, "ash-table");
        var seat = Obj(world, "ash-seat");
        var bed = Obj(world, "ash-bed");
        var approach = ObjectActions.ApproachOf(world, table, mira.Id, "eat");
        mira.X = approach.X;
        mira.Z = approach.Z;
        mira.Story = seat.Story ?? 0;
        mira.Needs.Energy = 40;
        mira.Needs.Hunger = 40;
        mira.Action = Sit(seat, 22);
        seat.OccupantId = mira.Id;
        Assert.True(Actions.QueueUse(world, mira, table.Id, "eat").Ok);
        Actions.ProgressAction(world, mira, 1, 0);
        var sit = mira.Channels?.Posture;
        var eat = mira.Channels?.Hands;
        Assert.True(sit?.Type == "use" && eat?.Type == "use", "expected to be sitting and eating");
        Assert.Equal("hold", eat!.Stage);
        var sitLeft = sit!.Remaining!.Value;
        var eatLeft = eat.Remaining!.Value;

        Actions.BeginIntent(world, mira, new Intent { Type = "sleep", ObjectId = bed.Id, OfferId = "sleep" });
        var during = KindsOf(mira);
        Assert.Null(during.Hands);
        Assert.Null(during.Attention);
        Assert.True(during.Posture == "walk" || during.Posture == "sleep");
        Assert.Contains("hands:eat", during.Paused);
        Assert.Contains("posture:sit", during.Paused);
        Assert.Equal(sitLeft, sit.Remaining);
        Assert.Equal(eatLeft, eat.Remaining);

        var sleep = new SimAction
        {
            Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 4, Stage = "exit",
            StageTime = ObjectActions.EXIT_SECONDS["sleep"] - 0.04, UntilRested = false, Label = "Sleep",
        };
        var channels = mira.Channels!;
        channels.Posture = sleep;
        channels.Hands = null;
        channels.Attention = null;
        mira.Action = sleep;
        bed.OccupantId = mira.Id;
        SimLoop.Simulate(world, 0.2);

        Assert.Equal("sit", KindsOf(mira).Posture);
        Assert.Equal("eat", KindsOf(mira).Hands);
        Assert.Same(sit, mira.Channels?.Posture);
        Assert.Same(eat, mira.Channels?.Hands);
        Assert.True(sit.Remaining <= sitLeft);
        Assert.True(sit.Remaining > sitLeft - 1);
        Assert.True(eat.Remaining <= eatLeft);
        Assert.True(eat.Remaining > eatLeft - 1);
        var afterSit = sit.Remaining;
        var afterEat = eat.Remaining;
        Actions.ProgressAction(world, mira, 0.05, 0.4);
        Assert.True(sit.Remaining < afterSit);
        Assert.True(eat.Remaining < afterEat);
    }

    [Fact]
    public void KeepsSittingWhileALaterChoiceWaits()
    {
        var world = Worlds.CreateWorld(6);
        var mira = PlayerOf(world);
        Park(world, mira.Id);
        var seat = Obj(world, "ash-seat");
        var desk = Obj(world, "ash-desk");
        var approach = ObjectActions.ApproachOf(world, seat, mira.Id, "sit");
        mira.X = approach.X;
        mira.Z = approach.Z;
        mira.Story = seat.Story ?? 0;
        mira.Action = Sit(seat, 20, 1);
        seat.OccupantId = mira.Id;
        Assert.True(Actions.QueueUse(world, mira, desk.Id, "work").Ok);
        Assert.Equal("sit", KindsOf(mira).Posture);
        Assert.Null(KindsOf(mira).Hands);
        Assert.Equal(new[] { "Work" }, mira.Queue?.Select((item) => item.Label));
        Assert.Null(desk.OccupantId);
        Assert.Equal(mira.Id, seat.OccupantId);
        var sit = mira.Channels?.Posture;
        Assert.True(sit?.Type == "use", "sit did not stay");
        Actions.ProgressAction(world, mira, 0.2, 0.2);
        Assert.Equal("hold", sit!.Stage);
        Assert.Equal("sit", KindsOf(mira).Posture);
        Assert.Equal(new[] { "Work" }, mira.Queue?.Select((item) => item.Label));
        Assert.Null(desk.OccupantId);
        Assert.Equal(mira.Id, seat.OccupantId);
    }

    static (World World, Agent Mira) SittingAndEating()
    {
        var world = Worlds.CreateWorld(3);
        var mira = PlayerOf(world);
        Park(world, mira.Id);
        var table = Obj(world, "ash-table");
        var approach = ObjectActions.ApproachOf(world, table, mira.Id, "eat");
        (mira.X, mira.Z, mira.Story) = (approach.X, approach.Z, table.Story ?? 0);
        mira.Action = Sit(Obj(world, "ash-seat"), 30);
        Obj(world, "ash-seat").OccupantId = mira.Id;
        Actions.QueueUse(world, mira, table.Id, "eat");
        Actions.ProgressAction(world, mira, 1, 0);
        return (world, mira);
    }

    [Fact]
    public void EachOfSeveralThingsAtOnceIsShownAndStopsByItself()
    {
        var (world, mira) = SittingAndEating();
        mira.Queue = new List<QueuedUse> { new() { ObjectId = "ash-table", Verb = "eat", Label = "Eat again" } };
        var shown = Hearth.Hud.HudCapture.QueueOf(world, mira);
        Assert.Equal(new[] { "posture", "hands" }, shown.Where((item) => item.Kind == "stop").Select((item) => item.Channel));
        Actions.StopOne(world, mira, "hands");
        Assert.Equal("exit", mira.Channels!.Hands!.Stage);
        Assert.Equal("hold", mira.Channels.Posture!.Stage);
        Assert.Single(mira.Queue);
        Actions.StopOne(world, mira, "posture");
        Assert.Equal("exit", mira.Channels.Posture!.Stage);
    }

    /// <summary>The same on a housemate's card, where what the player told them outlasts a break of their own, but not the player's Stop.</summary>
    [Fact]
    public void OneThingStoppedOnAHousemateLeavesTheirOrdersAndTheLastOneDoesNot()
    {
        var (world, mira) = SittingAndEating();
        Life.Ensure(world);
        mira.Role = "resident";
        mira.Queue = new List<QueuedUse> { new() { ObjectId = "ash-table", Verb = "eat", Label = "Eat again" } };
        mira.Life!.Told = true;
        Consent.Stop(world, mira, "hands");
        Assert.Equal("exit", mira.Channels!.Hands!.Stage);
        Assert.Equal("hold", mira.Channels.Posture!.Stage);
        Assert.Single(mira.Queue);
        Assert.True(Consent.Told(mira));
        mira.Channels.Hands = null;
        Consent.Stop(world, mira, "hands");
        Assert.Single(mira.Queue);
        Consent.Stop(world, mira, "posture");
        Assert.Equal("exit", mira.Channels.Posture!.Stage);
        Assert.Empty(mira.Queue);
        Assert.Null(mira.Life.Aside);
        Assert.False(Consent.Told(mira));
    }

    [Fact]
    public void StoppingTheOnlyThingEmptiesTheListAsEver()
    {
        var (world, mira) = SittingAndEating();
        mira.Channels!.Hands = null;
        mira.Queue = new List<QueuedUse> { new() { ObjectId = "ash-table", Verb = "eat", Label = "Eat again" } };
        Actions.StopOne(world, mira, "posture");
        Assert.Equal("exit", mira.Channels.Posture!.Stage);
        Assert.Empty(mira.Queue);
    }

    [Fact]
    public void AStopPressedTwiceStopsNothingElse()
    {
        var (world, mira) = SittingAndEating();
        mira.Queue = new List<QueuedUse> { new() { ObjectId = "ash-table", Verb = "eat", Label = "Eat again" } };
        // The meal ended by itself just before its stop was pressed.
        mira.Channels!.Hands = null;
        Actions.StopOne(world, mira, "hands");
        Assert.Equal("hold", mira.Channels.Posture!.Stage);
        Assert.Single(mira.Queue);
    }

    [Fact]
    public void ALunchAtWorkIsStoppedWithoutTheShift()
    {
        var (world, mira) = SittingAndEating();
        var lunch = mira.Channels!.Hands;
        Shift.BeginShift(mira, Workplaces.WORK_SITES[0].Id);
        mira.Channels.Hands = lunch;
        var shown = Hearth.Hud.HudCapture.QueueOf(world, mira).Where((item) => item.Kind == "stop").ToList();
        Assert.Equal(new[] { "posture", "hands" }, shown.Select((item) => item.Channel));
        Assert.Equal(("Working", Workplaces.WORK_SITES[0].Name, "Leave the shift"), (shown[0].Label, shown[0].Place, shown[0].Hint));
        Actions.StopOne(world, mira, "hands");
        Assert.Equal("shift", mira.Channels.Posture?.Type);
    }
}
