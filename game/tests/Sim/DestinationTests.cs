using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/destination.test.ts.</summary>
public class DestinationTests
{
    static double Hypot(double x, double z) => Math.Sqrt(x * x + z * z);

    static bool LineClear(double ax, double az, double bx, double bz, double radius = Grid.BODY_RADIUS)
    {
        var length = Hypot(bx - ax, bz - az);
        var slices = Math.Max(1, (int)Math.Ceiling(length / 0.1));
        for (var i = 1; i < slices; i += 1)
        {
            var t = (double)i / slices;
            if (Grid.BodyBlocked(ax + (bx - ax) * t, az + (bz - az) * t, radius, 0)) return false;
        }
        return true;
    }

    static Agent PlayerOf(World world) => world.Agents.First((agent) => agent.Role == "player");
    static Agent Adele(World world) => world.Agents.First((agent) => agent.Id == "adele");
    static SimObject Obj(World world, string id) => world.Objects.First((obj) => obj.Id == id);

    static void ParkOthers(World world, string exceptId)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Id == exceptId) continue;
            agent.Action = new SimAction { Type = "talk", PartnerId = exceptId, Remaining = 8000 };
            agent.SocialCooldown = 400;
            agent.Queue = new List<QueuedUse>();
        }
    }

    static (World World, Agent Mira) Fresh()
    {
        var world = Worlds.CreateWorld(1);
        var mira = PlayerOf(world);
        ParkOthers(world, mira.Id);
        mira.Action = null;
        mira.Queue = new List<QueuedUse>();
        return (world, mira);
    }

    static Agent FreeAdele(World world)
    {
        var adele = Adele(world);
        adele.Action = null;
        adele.Queue = new List<QueuedUse>();
        adele.Story = 0;
        return adele;
    }

    static SimAction Going(Agent agent)
    {
        var going = agent.Action;
        Assert.True(going?.Type == "go", "walk did not start");
        return going!;
    }

    static string[] Labels(Agent agent) => agent.Queue?.Select((item) => item.Label).ToArray() ?? Array.Empty<string>();

    [Fact]
    public void DoesNotWalkThePlayerFromAHeldDirectionKey()
    {
        var world = Worlds.CreateWorld(1);
        var mira = PlayerOf(world);
        ParkOthers(world, mira.Id);
        var x = mira.X;
        world.Control.WishX = 1;
        world.Control.WishZ = 0;
        SimLoop.Simulate(world, 1);
        Assert.Equal(x, mira.X);
        Assert.Null(mira.Action);
    }

    [Fact]
    public void QueuesAWalkThatTurnsAdvancesAndIdlesShortOfATeleport()
    {
        var (world, mira) = Fresh();
        var fromX = mira.X;
        var goalX = mira.X - 3;
        var goalZ = mira.Z;
        Assert.True(Actions.QueueWalk(world, mira, goalX, goalZ, 0).Ok);
        var going = Going(mira);
        Assert.Equal("idle", going.Next?.Type);
        Assert.Equal("Go here", going.Next?.Label);
        var yaw = mira.Yaw;
        SimLoop.Simulate(world, 0.35);
        Assert.Equal("go", mira.Action?.Type);
        Assert.NotEqual(fromX, mira.X);
        Assert.True(Hypot(mira.X - goalX, mira.Z - goalZ) > 0.4);
        Assert.NotEqual(yaw, mira.Yaw);
        var idle = false;
        for (var t = 0; t < 80 && !idle; t += 1)
        {
            SimLoop.Simulate(world, 0.1);
            idle = mira.Action == null;
        }
        Assert.True(idle);
        Assert.True(Hypot(mira.X - goalX, mira.Z - goalZ) < 0.75);
    }

    [Fact]
    public void FinishesTheWalkBeforeAQueuedSitAndStopLeavesTheSpotFree()
    {
        var (world, mira) = Fresh();
        var seat = Obj(world, "ash-seat");
        Assert.True(Actions.QueueWalk(world, mira, 10.2, 5.2, 0).Ok);
        Assert.True(Actions.QueueUse(world, mira, seat.Id, "sit").Ok);
        Assert.Equal(new[] { "Sit" }, Labels(mira));
        Assert.Equal("idle", Going(mira).Next?.Type);
        var walking = mira.X;
        Actions.StopAction(world, mira);
        Assert.Null(mira.Action);
        Assert.Empty(mira.Queue!);
        Assert.Equal(walking, mira.X);
        Assert.Null(seat.OccupantId);
    }

    [Fact]
    public void DoesNotSendASecondPersonToASpotSomeoneIsAlreadyBoundFor()
    {
        var (world, mira) = Fresh();
        var adele = FreeAdele(world);
        adele.X = 11.2;
        adele.Z = 7.4;
        Assert.True(Actions.QueueWalk(world, mira, 11.2, 7.4, 0).Ok);
        var last = Going(mira).Waypoints![^1];
        var apart = Bodies.BodyClearance(mira.Appearance, adele.Appearance);
        Assert.True(Hypot(last.X - adele.X, last.Z - adele.Z) >= apart - 0.02);
    }

    [Fact]
    public void KeepsALaterWalkWhenAnEarlierOneIsTakenOffTheList()
    {
        var world = Worlds.CreateWorld(1);
        var mira = PlayerOf(world);
        ParkOthers(world, mira.Id);
        mira.Action = new SimAction { Type = "use", ObjectId = "ash-seat", Verb = "sit", Clip = "sit", Remaining = 30, Stage = "hold", StageTime = 0, Label = "Sit" };
        var seat = Obj(world, "ash-seat");
        seat.OccupantId = mira.Id;
        Assert.True(Actions.QueueWalk(world, mira, 9.2, 6.2, 0).Ok);
        Assert.True(Actions.QueueUse(world, mira, "ash-bed", "nap").Ok);
        Assert.Equal(new[] { "Go here", "Nap" }, Labels(mira));
        Actions.DropQueued(mira, 0);
        Assert.Equal(new[] { "Nap" }, Labels(mira));
        Assert.Equal(mira.Id, seat.OccupantId);
    }

    [Fact]
    public void CrossesOpenFloorInOneStraightWalk()
    {
        var (world, mira) = Fresh();
        var goalX = mira.X - 1.6;
        var goalZ = mira.Z + 0.35;
        Assert.True(LineClear(mira.X, mira.Z, goalX, goalZ));
        Assert.True(Actions.QueueWalk(world, mira, goalX, goalZ, 0).Ok);
        var going = Going(mira);
        Assert.True(going.Waypoints!.Count <= 2);
        var (ax, az) = (mira.X, mira.Z);
        foreach (var point in going.Waypoints)
        {
            Assert.True(LineClear(ax, az, point.X, point.Z));
            (ax, az) = (point.X, point.Z);
        }
    }

    [Fact]
    public void GoesAroundTheBedInsteadOfCuttingThroughIt()
    {
        var (world, mira) = Fresh();
        mira.X = 12.9;
        mira.Z = 6.5;
        Assert.False(LineClear(mira.X, mira.Z, 13.5, 3.35, 0.2));
        Assert.True(Actions.QueueWalk(world, mira, 13.5, 3.35, 0).Ok);
        var (ax, az) = (mira.X, mira.Z);
        foreach (var point in Going(mira).Waypoints!)
        {
            Assert.True(LineClear(ax, az, point.X, point.Z, 0.28), $"{ax},{az} -> {point.X},{point.Z}");
            (ax, az) = (point.X, point.Z);
        }
    }

    [Fact]
    public void FreesTheTableAndTheChairWhenTheWalkToEatIsStopped()
    {
        var (world, mira) = Fresh();
        var table = Obj(world, "ash-table");
        var seat = Obj(world, "ash-seat");
        Assert.True(Actions.QueueUse(world, mira, table.Id, "eat").Ok);
        Assert.Equal(mira.Id, table.OccupantId);
        Assert.Equal(mira.Id, seat.OccupantId);
        var (x, z) = (mira.X, mira.Z);
        Actions.StopAction(world, mira);
        Assert.Equal(x, mira.X);
        Assert.Equal(z, mira.Z);
        Assert.Null(mira.Action);
        Assert.Empty(mira.Queue!);
        Assert.Null(table.OccupantId);
        Assert.Null(seat.OccupantId);
    }

    [Fact]
    public void FreesAPausedSeatAndTheBedWhenSleepIsCancelledOnTheWay()
    {
        var world = Worlds.CreateWorld(1);
        var mira = PlayerOf(world);
        ParkOthers(world, mira.Id);
        var table = Obj(world, "ash-table");
        var seat = Obj(world, "ash-seat");
        var bed = Obj(world, "ash-bed");
        var approach = ObjectActions.ApproachOf(world, table, mira.Id, "eat");
        mira.X = approach.X;
        mira.Z = approach.Z;
        mira.Story = table.Story ?? 0;
        mira.Action = null;
        mira.Queue = new List<QueuedUse>();
        Assert.True(Actions.QueueUse(world, mira, seat.Id, "sit").Ok);
        Assert.True(Actions.QueueUse(world, mira, table.Id, "eat").Ok);
        Actions.BeginIntent(world, mira, new Intent { Type = "sleep", ObjectId = bed.Id, OfferId = "sleep" });
        Assert.Equal(mira.Id, seat.OccupantId);
        Assert.Equal(mira.Id, bed.OccupantId);
        Actions.StopAction(world, mira);
        Assert.Null(seat.OccupantId);
        Assert.Null(table.OccupantId);
        Assert.Null(bed.OccupantId);
        Assert.Empty(mira.Queue!);
    }

    [Fact]
    public void FreesTheChairWhenSleepTakesOverTheWalkAndStopFreesTheBed()
    {
        var (world, mira) = Fresh();
        var adele = FreeAdele(world);
        var seat = Obj(world, "ash-seat");
        var bed = Obj(world, "ash-bed");
        Assert.True(Actions.QueueUse(world, mira, seat.Id, "sit").Ok);
        Assert.Equal(mira.Id, seat.OccupantId);
        Actions.BeginIntent(world, mira, new Intent { Type = "sleep", ObjectId = bed.Id, OfferId = "sleep" });
        Assert.Null(seat.OccupantId);
        Assert.Equal(mira.Id, bed.OccupantId);
        Assert.True(Actions.QueueUse(world, adele, seat.Id, "sit").Ok);
        Assert.Equal(adele.Id, seat.OccupantId);
        Actions.StopAction(world, mira);
        Assert.Null(bed.OccupantId);
        Assert.Equal(adele.Id, seat.OccupantId);
    }

    [Fact]
    public void KeepsASeatSleepHadPausedUntilThatSleepIsCancelled()
    {
        var world = Worlds.CreateWorld(1);
        var mira = PlayerOf(world);
        ParkOthers(world, mira.Id);
        var adele = FreeAdele(world);
        var seat = Obj(world, "ash-seat");
        var bed = Obj(world, "ash-bed");
        var approach = ObjectActions.ApproachOf(world, seat, mira.Id, "sit");
        mira.X = approach.X;
        mira.Z = approach.Z;
        mira.Story = seat.Story ?? 0;
        mira.Action = new SimAction { Type = "use", ObjectId = seat.Id, Verb = "sit", Clip = "sit", Remaining = 20, Stage = "hold", StageTime = 1, Label = "Sit" };
        mira.Queue = new List<QueuedUse>();
        seat.OccupantId = mira.Id;
        Actions.BeginIntent(world, mira, new Intent { Type = "sleep", ObjectId = bed.Id, OfferId = "sleep" });
        Assert.Equal(mira.Id, seat.OccupantId);
        Assert.Equal(mira.Id, bed.OccupantId);
        Assert.False(Actions.QueueUse(world, adele, seat.Id, "sit").Ok);
        Actions.StopAction(world, mira);
        Assert.Null(seat.OccupantId);
        Assert.Null(bed.OccupantId);
        Assert.Empty(mira.Queue!);
        Assert.True(Actions.QueueUse(world, adele, seat.Id, "sit").Ok);
    }

    [Fact]
    public void DoesNotSendASecondPersonToAStandingSpotWaitingOnTheList()
    {
        var (world, mira) = Fresh();
        var adele = FreeAdele(world);
        adele.X = mira.X;
        adele.Z = mira.Z + 3;
        var first = (X: mira.X - 1.4, Z: mira.Z + 0.2);
        var second = (X: mira.X + 1.5, Z: mira.Z + 0.15);
        Assert.True(Actions.QueueWalk(world, mira, first.X, first.Z, 0).Ok);
        Assert.True(Actions.QueueWalk(world, mira, second.X, second.Z, 0).Ok);
        var waiting = mira.Queue?.FirstOrDefault((item) => item.To != null)?.To;
        Assert.NotNull(waiting);
        Assert.True(Actions.QueueWalk(world, adele, waiting!.X, waiting.Z, waiting.Story).Ok);
        var last = Going(adele).Waypoints![^1];
        var apart = Bodies.BodyClearance(mira.Appearance, adele.Appearance);
        Assert.True(Hypot(last.X - waiting.X, last.Z - waiting.Z) >= apart - 0.02);
    }

    [Fact]
    public void DoesNotStartAUseOnAStandingSpotSomeoneAlreadyHas()
    {
        var (world, mira) = Fresh();
        var adele = FreeAdele(world);
        var seat = Obj(world, "ash-seat");
        Assert.True(Actions.QueueUse(world, mira, seat.Id, "sit").Ok);
        var last = Going(mira).Waypoints![^1];
        adele.X = last.X;
        adele.Z = last.Z;
        adele.Story = last.Story ?? 0;
        adele.Queue = new List<QueuedUse>
        {
            new() { ObjectId = "", Verb = "sit", Clip = "sit", Label = "Go here", Hold = 0, To = new FloorPoint { X = adele.X + 4, Z = adele.Z, Story = 0 } },
        };
        for (var step = 0; step < 400; step += 1)
        {
            if (mira.Action?.Type != "go") break;
            Actions.ProgressAction(world, mira, 0.2, 0);
        }
        var after = mira.Action;
        Assert.False(after != null && after.Type == "use" && after.ObjectId == seat.Id);
        Assert.NotEqual(mira.Id, seat.OccupantId);
    }

    [Fact]
    public void DoesNotLetASecondPersonTakeAChairSomeoneIsWalkingTo()
    {
        var (world, mira) = Fresh();
        var adele = FreeAdele(world);
        Assert.True(Actions.QueueUse(world, mira, "ash-seat", "sit").Ok);
        var seat = Obj(world, "ash-seat");
        Assert.Equal(mira.Id, seat.OccupantId);
        Assert.False(Actions.QueueUse(world, adele, "ash-seat", "sit").Ok);
        Assert.Equal(mira.Id, seat.OccupantId);
    }

    [Fact]
    public void DoesNotStandASecondPersonOnTheSpotTheChairIsUsedFrom()
    {
        var (world, mira) = Fresh();
        var adele = FreeAdele(world);
        var seat = Obj(world, "ash-seat");
        adele.X = seat.UseX;
        adele.Z = seat.UseZ;
        var sent = Actions.QueueUse(world, mira, seat.Id, "sit");
        var apart = Bodies.BodyClearance(mira.Appearance, adele.Appearance);
        if (!sent.Ok)
        {
            Assert.Null(seat.OccupantId);
            return;
        }
        var last = Going(mira).Waypoints![^1];
        Assert.True(Hypot(last.X - adele.X, last.Z - adele.Z) >= apart - 0.02);
    }

    [Fact]
    public void KeepsTheFirstWalkWhileASecondOneWaitsThenDoesTheSecond()
    {
        var (world, mira) = Fresh();
        var first = (X: mira.X - 1.4, Z: mira.Z + 0.2);
        var second = (X: mira.X + 1.5, Z: mira.Z + 0.15);
        Assert.True(Actions.QueueWalk(world, mira, first.X, first.Z, 0).Ok);
        Assert.True(Actions.QueueWalk(world, mira, second.X, second.Z, 0).Ok);
        Assert.Equal(new[] { "Go here" }, Labels(mira));
        var last = Going(mira).Waypoints![^1];
        Assert.True(Hypot(last.X - first.X, last.Z - first.Z) < 0.75);
        Assert.True(Hypot(last.X - second.X, last.Z - second.Z) > 1);
        var reachedFirst = false;
        for (var t = 0; t < 80 && !reachedFirst; t += 1)
        {
            SimLoop.Simulate(world, 0.1);
            reachedFirst = Hypot(mira.X - first.X, mira.Z - first.Z) < 0.75;
            if (!reachedFirst) Assert.True(Hypot(mira.X - second.X, mira.Z - second.Z) > 1);
        }
        Assert.True(reachedFirst);
        var reachedSecond = false;
        for (var t = 0; t < 80 && !reachedSecond; t += 1)
        {
            SimLoop.Simulate(world, 0.1);
            reachedSecond = Hypot(mira.X - second.X, mira.Z - second.Z) < 0.75;
        }
        Assert.True(reachedSecond);
    }
}
