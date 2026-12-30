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
