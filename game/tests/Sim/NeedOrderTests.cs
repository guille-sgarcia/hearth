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
}
