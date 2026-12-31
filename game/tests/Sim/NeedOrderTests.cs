using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class NeedOrderTests
{
    static (World World, Agent Player) Morning()
    {
        var world = ReactionTests.Calm();
        var player = world.Agents.First((a) => a.Role == "player");
        // At home, beside the bed.
        var bed = world.Objects.First((o) => o.Kind == "bed" && o.ChunkId == player.HomeChunkId);
        (player.X, player.Z, player.Story) = (bed.UseX, bed.UseZ, bed.Story ?? 0);
        return (world, player);
    }

    static bool Heads(World world, Agent agent, string id) =>
        Channels.ActivitiesOf(agent).Any((a) => a.ObjectId == id || a.Next?.ObjectId == id) || agent.Queue?.Any((q) => q.ObjectId == id) == true;

    [Theory]
    [InlineData("hunger")]
    [InlineData("energy")]
    [InlineData("hygiene")]
    [InlineData("fun")]
    [InlineData("comfort")]
    [InlineData("purpose")]
    public void TheBestWayIsOneTheyMayUseAndGoesOnTheirList(string need)
    {
        var (world, player) = Morning();
        Lower(player, need, 40);
        var best = NeedOrder.Ways(world, player, need).First((w) => !w.Person);
        var obj = world.Objects.First((o) => o.Id == best.TargetId);
        Assert.True(Households.MayEnter(world, player, obj));
        Assert.True(NeedOrder.Send(world, player, need).Ok);
        Assert.True(Channels.ActivitiesOf(player).Any() || player.Queue!.Count > 0);
        // Pressed again it does not order a second.
        var again = NeedOrder.Send(world, player, need);
        Assert.False(again.Ok);
        Assert.Contains("already", again.Reason);
    }

    static void Lower(Agent agent, string need, double to)
    {
        switch (need)
        {
            case "hunger": agent.Needs.Hunger = to; break;
            case "energy": agent.Needs.Energy = to; break;
            case "social": agent.Needs.Social = to; break;
            case "purpose": agent.Needs.Purpose = to; break;
            default:
                var had = Needs.MotiveLevelsOf(agent);
                var side = new Motives { Fun = had.Fun, Hygiene = had.Hygiene, Comfort = had.Comfort };
                if (need == "fun") side.Fun = to; else if (need == "hygiene") side.Hygiene = to; else side.Comfort = to;
                agent.Motives = side;
                break;
        }
    }

    [Fact]
    public void WhatSomeoneElseHoldsIsPassedOver()
    {
        var (world, player) = Morning();
        Lower(player, "energy", 20);
        var first = NeedOrder.Ways(world, player, "energy")[0];
        world.Objects.First((o) => o.Id == first.TargetId).OccupantId = world.Agents.First((a) => a.Id != player.Id).Id;
        Assert.DoesNotContain(NeedOrder.Ways(world, player, "energy"), (w) => w.TargetId == first.TargetId);
        if (NeedOrder.Send(world, player, "energy").Ok) Assert.False(Heads(world, player, first.TargetId));
    }

    [Fact]
    public void AFullNeedSendsNobody()
    {
        var (world, player) = Morning();
        Lower(player, "hunger", 97);
        Assert.False(NeedOrder.Send(world, player, "hunger").Ok);
        Assert.Empty(player.Queue!);
    }

    [Fact]
    public void AnEmptyFridgeIsNoMeal()
    {
        var (world, player) = Morning();
        foreach (var obj in world.Objects) if (ObjectActions.FixtureOf(obj) is "larder" or "cupboard") obj.Servings = 0;
        Assert.DoesNotContain(NeedOrder.Ways(world, player, "hunger"), (w) => ObjectActions.FixtureOf(world.Objects.First((o) => o.Id == w.TargetId)) is "larder" or "cupboard");
    }

    [Fact]
    public void CompanyIsSomeoneTheyKnowWhoWillTalk()
    {
        var (world, player) = Morning();
        Lower(player, "social", 30);
        var housemate = world.Agents.First((a) => a.Id != player.Id && a.HouseholdId == player.HouseholdId);
        (housemate.X, housemate.Z, housemate.Story) = (player.X + 1.5, player.Z, player.Story);
        Assert.Equal(housemate.Id, NeedOrder.Ways(world, player, "social")[0].TargetId);
        Assert.True(NeedOrder.Send(world, player, "social").Ok);
        Assert.True(Channels.LiveTalk(player) != null || Channels.ActivitiesOf(player).Any((a) => a.Next?.Type == "talk"));
    }

    [Fact]
    public void ReadingTheWaysChangesNothing()
    {
        var (world, player) = Morning();
        var before = world.Rng;
        foreach (var need in Needs.ShownNeedIds(player)) NeedOrder.Ways(world, player, need);
        Assert.Equal(before, world.Rng);
        Assert.Empty(Channels.ActivitiesOf(player));
    }

    // ---- what a need never breaks off

    static (World World, Agent Player) AtWork(bool ownIdea = true)
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        w.Clock.Minute = 10 * 60;
        var a = w.Agents.Single((p) => p.Role == "player");
        var site = Workplaces.WorkSiteById("harbor")!;
        (a.X, a.Z, a.Story) = (site.UseX, site.UseZ, 0);
        a.Life!.SelfDirected = ownIdea ? true : null;
        a.Needs.Energy = 80;
        Shift.BeginShift(a, "harbor", w);
        return (w, a);
    }

    [Theory]
    [InlineData("full")]
    [InlineData("low")]
    [InlineData("off")]
    public void ALeftShiftStaysLeftForTheDayAndLosesNoPay(string autonomy)
    {
        var (w, a) = AtWork(ownIdea: autonomy != "off");
        Autonomy.Set(w, a, autonomy);
        if (a.Action?.Type != "shift") Shift.BeginShift(a, "harbor", w);
        void Pass(int minutes, System.Action<int> each)
        {
            for (var i = 0; i < minutes; i++)
            {
                foreach (var need in Needs.ShownNeedIds(a)) Lower(a, need, 80);
                SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
                each(i);
            }
        }
        Pass(40, _ => Assert.Equal("shift", a.Action?.Type));
        var worked = a.Action!.Banked!.Value;
        Assert.InRange(worked, 38 * 60, 42 * 60);
        Actions.StopOne(w, a, "posture");
        Assert.NotEqual("shift", a.Action?.Type);
        // It keeps through a save, and all the shift's other hours.
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        a = w.Agents.Single((p) => p.Role == "player");
        var day = w.Clock.Day;
        Pass(4 * 60, _ => Assert.False(a.Action?.Type == "shift" || Commute.WorkTrip(a.Action) || a.Action?.Next?.Type == "shift", $"back at work at {w.Clock.Minute:0}"));
        Assert.Equal(day, w.Clock.Day);
        // Told to go in again, they do, and the part of an hour counts.
        var site = Workplaces.WorkSiteById("harbor")!;
        (a.X, a.Z, a.Story) = (site.UseX, site.UseZ, 0);
        Actions.StopAction(w, a);
        Actions.AttendWork(w, a, "harbor", "follow");
        Assert.Equal("shift", a.Action?.Type);
        Assert.Equal(worked, a.Action!.Banked!.Value, 3);
        Assert.Null(a.Life!.PartHour);
        Assert.Null(a.Life.LeftWork);
    }

    static void Bank(Agent a, double minutes) => a.Action!.Banked = minutes * 60;

    [Theory]
    [InlineData(true, "walk")]
    [InlineData(false, "walk")]
    [InlineData(true, "watch")]
    [InlineData(false, "alone")]
    [InlineData(true, "leave")]
    public void HoweverAShiftIsBrokenOffItsPartHourWaits(bool ownIdea, string way)
    {
        var (w, a) = AtWork(ownIdea);
        Bank(a, 40);
        if (way == "walk") Assert.True(Actions.QueueWalk(w, a, a.X, a.Z + 2, 0).Ok);
        else if (way == "leave") Actions.StopAction(w, a, asked: true);
        else Actions.AttendWork(w, a, "harbor", way);
        Assert.NotEqual("shift", a.Action?.Type);
        Assert.Equal((2400d, "harbor"), (a.Life!.PartHour, a.Life.PartHourAt));
        Assert.Equal(way != "walk", a.Life.LeftWork == w.Clock.Day);
        Shift.BeginShift(a, "harbor", w);
        Assert.Equal(2400, a.Action!.Banked);
    }

    [Theory]
    [InlineData("follow")]
    [InlineData("assign")]
    public void BeingToldToWorkWhileAtWorkGoesOnWithTheHour(string how)
    {
        foreach (var ownIdea in new[] { true, false })
        {
            var (w, a) = AtWork(ownIdea);
            Bank(a, 40);
            Actions.AttendWork(w, a, "harbor", how);
            Assert.Equal(("shift", 2400d), (a.Action?.Type, a.Action?.Banked));
            Assert.Null(a.Life!.PartHour);
        }
    }

    [Fact]
    public void ALeftShiftHoldsWhileSomeoneElseIsPlayed()
    {
        var (w, a) = AtWork();
        Actions.StopOne(w, a, "posture");
        var other = w.Agents.First((p) => p.Id != a.Id && p.HouseholdId == a.HouseholdId);
        (a.Role, other.Role) = ("resident", "player");
        for (var i = 0; i < 120; i++)
        {
            foreach (var need in Needs.ShownNeedIds(a)) Lower(a, need, 80);
            SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
            Assert.False(a.Action?.Type == "shift" || Commute.WorkTrip(a.Action), $"back at work at {w.Clock.Minute:0}");
        }
    }

    [Fact]
    public void ATurnElsewhereDoesNotTouchTheirOwnJob()
    {
        var (w, a) = AtWork();
        Bank(a, 40);
        Actions.StopOne(w, a, "posture");
        a.Life!.LeftWork = null;
        Shift.BeginShift(a, "bakery", w);
        Bank(a, 20);
        Actions.StopOne(w, a, "posture");
        Assert.Null(a.Life.LeftWork);
        Assert.Equal((2400d, "harbor"), (a.Life.PartHour, a.Life.PartHourAt));
    }

    [Fact]
    public void TheDayAfterALeftShiftIsAWorkingDayAgain()
    {
        var (w, a) = AtWork();
        Actions.StopOne(w, a, "posture");
        Assert.Null(Commute.Today(w, a));
        w.Clock.Day += 1;
        Assert.NotNull(Commute.Today(w, a));
    }

    [Fact]
    public void WhoLeavesTheirShiftTakesTheWorkClothesOff()
    {
        var (w, a) = AtWork();
        WorkWear.On(a, Workplaces.WorkSiteById("harbor")!.CareerId, 1);
        Shift.BeginShift(a, "harbor", w);
        Assert.Equal(WorkWear.POST, a.Wearing.Outfit);
        Actions.StopOne(w, a, "posture");
        Assert.NotEqual(WorkWear.POST, a.Wearing.Outfit);
    }

    [Theory]
    [InlineData("hunger", true)]
    [InlineData("hunger", false)]
    [InlineData("energy", true)]
    [InlineData("social", true)]
    [InlineData("fun", true)]
    public void APressDuringAShiftWaitsUntilAfterWork(string need, bool ownIdea)
    {
        var (w, a) = AtWork(ownIdea);
        Lower(a, need, 55);
        Assert.Equal("work", NeedOrder.Bound(w, a));
        Assert.True(NeedOrder.Send(w, a, need).Ok);
        Assert.Equal("work", Assert.Single(a.Queue!).After);
        Assert.Equal("listed", NeedOrder.Seen(a, need));
        for (var i = 0; i < 30; i++) SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
        Assert.Equal("shift", a.Action?.Type);
        Assert.Single(a.Queue!);
        Assert.False(NeedOrder.Send(w, a, need).Ok);
    }

    [Fact]
    public void WhatWaitedIsDoneWhenTheShiftCloses()
    {
        var (w, a) = AtWork();
        Lower(a, "hunger", 55);
        Assert.True(NeedOrder.Send(w, a, "hunger").Ok);
        var id = a.Queue![0].ObjectId;
        // (It keeps through a save.)
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        a = w.Agents.Single((p) => p.Role == "player");
        Assert.Equal("work", Assert.Single(a.Queue!).After);
        double left = -1;
        for (var i = 0; i < 12 * 60 && left < 0; i++)
        {
            var had = a.Action;
            if (a.Action?.Type == "shift") (a.Needs.Energy, a.Needs.Hunger) = (80, 55);
            if (a.Action?.Type == "shift") { Lower(a, "fun", 80); Lower(a, "hygiene", 80); }
            SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
            if (a.Action?.Type != "shift") left = w.Clock.Minute;
        }
        Assert.False(Shift.CareerWindowOpen(left, Workplaces.WorkSiteById("harbor")!.CareerId));
        SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
        Assert.True(Heads(w, a, id), $"{a.Action?.Type} {a.Action?.Next?.Type} {a.Action?.Next?.ObjectId}");
    }

    [Theory]
    [InlineData(30, false)]
    [InlineData(15, true)]
    public void OnlyACriticalNeedMayLeaveWorkAndOnlyWhenAsked(double value, bool leaves)
    {
        var (w, a) = AtWork();
        Lower(a, "energy", value);
        Assert.True(NeedOrder.Send(w, a, "energy").Ok);
        Assert.Equal("shift", a.Action?.Type);
        NeedOrder.Send(w, a, "energy", now: true);
        Assert.Equal(leaves, a.Action?.Type != "shift");
        if (leaves) Assert.Equal("", NeedOrder.Bound(w, a));
    }

    [Fact]
    public void OnTheWayToWorkItWaitsToo()
    {
        var (w, a) = AtWork();
        Actions.CancelAction(w, a);
        a.X += 12;
        Actions.BeginIntent(w, a, new Intent { Type = "job", WorkplaceId = "harbor" });
        a.Life!.SelfDirected = true;
        Assert.Equal("shift", a.Action?.Next?.Type);
        Lower(a, "hunger", 55);
        Assert.True(NeedOrder.Send(w, a, "hunger").Ok);
        Assert.Equal("shift", a.Action?.Next?.Type);
        Assert.Equal("work", a.Queue![0].After);
    }
}
