using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;
using SimLayout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/shop-study.test.ts.</summary>
public class ShopStudyTests
{
    static Agent Settled(World world, string id)
    {
        var agent = world.Agents.First((item) => item.Id == id);
        agent.Needs = SimulateTests.N(92, 92, 92, 95);
        agent.Motives = new Motives { Fun = 92, Hygiene = 92, Comfort = 92 };
        agent.SocialCooldown = 40;
        agent.Action = null;
        agent.ThinkAt = 0;
        return agent;
    }

    static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);

    [Fact]
    public void PaysItsKeeperWhileThePlayerAndTheKeeperAreInTheHouse()
    {
        var world = Worlds.CreateWorld(1);
        var mira = P(world, "mira");
        var jonah = P(world, "jonah");
        mira.X = 8;
        mira.Z = 6;
        jonah.X = 10;
        jonah.Z = 8;
        Assert.Equal("ash-house", SimLayout.InsideClosedHouse(mira.X, mira.Z)?.Id);
        Assert.Equal("ash-house", SimLayout.InsideClosedHouse(jonah.X, jonah.Z)?.Id);
        Assert.True(LaneShop.ShopOpen(world.Clock.Day, world.Clock.Minute));
        Assert.Equal("Ellison stall", Workplaces.WorkSiteById("ellison-stall")?.Name);

        var before = Link.PurseMarks(world);
        var paid = LaneShop.OperateShop(world, 60);
        Assert.Equal(LaneShop.ShopHourlyMarks(), paid);
        Assert.Equal(3, LaneShop.ShopHourlyMarks());
        Assert.Equal(before + paid, Link.PurseMarks(world));
        Assert.Equal(before + paid, jonah.Money);
        Assert.Equal(before + paid, mira.Money);
        Assert.Equal(8, mira.X);
        Assert.Equal(10, jonah.X);
        Assert.Contains(jonah.Memory, (item) => item.Text == "The Ellison stall paid 3 marks");

        world.Clock.Minute = 22 * 60;
        Assert.False(LaneShop.ShopOpen(world.Clock.Day, world.Clock.Minute));
        Assert.Equal(0, LaneShop.OperateShop(world, 90));
        Assert.Equal(before + paid, Link.PurseMarks(world));
    }

    [Fact]
    public void BanksStallTimeOnThePlayClockWithoutWalkingThePlayerOutOfTheHouse()
    {
        var world = Worlds.CreateWorld(1);
        var mira = P(world, "mira");
        var jonah = P(world, "jonah");
        mira.X = 8;
        mira.Z = 6;
        jonah.X = 10;
        jonah.Z = 8;
        jonah.Action = new SimAction { Type = "talk", PartnerId = "mira", Remaining = 500 };
        SimLoop.Simulate(world, 2);
        Assert.Equal(3 * 60, world.ShopBank!.Value, 5);
        Assert.Equal(40, Link.PurseMarks(world));
        Assert.Equal("ash-house", SimLayout.InsideClosedHouse(mira.X, mira.Z)?.Id);
        Assert.Equal(10, jonah.X);
    }

    [Fact]
    public void SendsTheKeeperToTheStallWhenNothingMoreUrgentIsWaiting()
    {
        var world = Worlds.CreateWorld(3);
        var jonah = Settled(world, LaneShop.SHOP_KEEPER_ID);
        jonah.X = 10;
        jonah.Z = 8;
        var intent = Decisions.ChooseIntent(world, jonah);
        Assert.Equal("tend", intent.Type);
        Assert.Null(intent.ObjectId);
        Actions.BeginIntent(world, jonah, new Intent { Type = "tend" });
        Assert.Equal("go", jonah.Action?.Type);
        var last = jonah.Action!.Waypoints![^1];
        var stall = Workplaces.WorkSiteById("ellison-stall")!;
        Assert.True(Math.Sqrt((last.X - stall.UseX) * (last.X - stall.UseX) + (last.Z - stall.UseZ) * (last.Z - stall.UseZ)) < 1.5);
    }

    [Fact]
    public void DoesNotPayOnSundayOrBeforeSaturdayOpeningAndDoesNotPayAStoodHourTwice()
    {
        var world = Worlds.CreateWorld(8);
        var keeper = Settled(world, LaneShop.SHOP_KEEPER_ID);
        keeper.X = 10;
        keeper.Z = 8;
        world.Clock.Day = 7;
        world.Clock.Minute = 10 * 60;
        Assert.False(LaneShop.ShopOpen(world.Clock.Day, world.Clock.Minute));
        Assert.Equal(0, LaneShop.OperateShop(world, 60));
        Assert.Null(LaneShop.TendOffer(world, keeper));

        world.Clock.Day = 6;
        world.Clock.Minute = 8 * 60 + 30;
        Assert.False(LaneShop.ShopOpen(world.Clock.Day, world.Clock.Minute));
        Assert.Equal(0, LaneShop.OperateShop(world, 20));

        world.Clock.Day = 1;
        world.Clock.Minute = 10 * 60;
        var player = world.Agents.First((agent) => agent.Role == "player");
        player.Action = new SimAction { Type = "shift", WorkplaceId = "ellison-stall", Banked = 0 };
        var before = Link.PurseMarks(world);
        Assert.Equal(0, LaneShop.OperateShop(world, 60));
        Assert.Equal(LaneShop.ShopHourlyMarks(), Shift.AccrueShift(world, player, 60));
        Assert.Equal(before + LaneShop.ShopHourlyMarks(), Link.PurseMarks(world));
    }

    [Fact]
    public void SendsTheStudentToTheBookcaseAndRaisesThePageTickOnlyWhileTheyAreThere()
    {
        var world = Worlds.CreateWorld(4);
        var adele = Settled(world, Study.STUDENT_ID);
        var sofa = world.Objects.FirstOrDefault((obj) => obj.Id == "ash-sofa");
        if (sofa?.OccupantId == adele.Id) sofa.OccupantId = null;
        adele.X = 12;
        adele.Z = 6;
        Assert.False(Study.InTrainingRoom(adele));
        var intent = Decisions.ChooseIntent(world, adele);
        Assert.Equal("study", intent.Type);
        Assert.Null(intent.ObjectId);
        Actions.BeginIntent(world, adele, new Intent { Type = "study" });
        Assert.Equal("go", adele.Action?.Type);
        Assert.Equal("use", adele.Action!.Next?.Type);
        Assert.Equal(Study.TRAINING_ROOM_OBJECT, adele.Action.Next?.ObjectId);
        Assert.Equal("read", adele.Action.Next?.Clip);

        adele.X = Study.TRAINING_ROOM_X;
        adele.Z = Study.TRAINING_ROOM_Z;
        Study.PracticeSkill(world, 10);
        var learned = Study.ReadingSkill(adele);
        Assert.Equal("page", learned?.Part);
        Assert.Equal(10 * Study.SKILL_GAIN_PER_MINUTE, learned!.Tick, 5);

        var mira = P(world, "mira");
        mira.X = Study.TRAINING_ROOM_X;
        mira.Z = Study.TRAINING_ROOM_Z;
        Study.PracticeSkill(world, 5);
        Assert.Null(mira.Skills);
        Assert.Equal(15, Study.ReadingSkill(adele)!.Tick, 5);

        adele.X = 28;
        adele.Z = 1;
        Assert.False(Study.InTrainingRoom(adele));
        Study.PracticeSkill(world, 10);
        var faded = Study.ReadingSkill(adele)?.Tick ?? 0;
        Assert.Equal(15 - 10 * Study.SKILL_FADE_PER_MINUTE, faded, 5);
        Assert.True(15 - faded < 10 * Study.SKILL_GAIN_PER_MINUTE);

        Study.PracticeSkill(world, 10_000);
        Assert.Equal(0, Study.ReadingSkill(adele)?.Tick);
        adele.X = Study.TRAINING_ROOM_X;
        adele.Z = Study.TRAINING_ROOM_Z;
        Study.PracticeSkill(world, 250);
        Assert.Equal(100, Study.ReadingSkill(adele)?.Tick);
    }

    [Fact]
    public void DoesNotTeachAtTheBookcaseWhenItIsShut()
    {
        var world = Worlds.CreateWorld(11);
        var adele = Settled(world, Study.STUDENT_ID);
        adele.X = Study.TRAINING_ROOM_X;
        adele.Z = Study.TRAINING_ROOM_Z;
        world.Clock.Minute = 22 * 60;
        Assert.False(Study.BookcaseOpen(world.Clock.Day, world.Clock.Minute));
        Study.PracticeSkill(world, 10);
        Assert.Equal(0, Study.ReadingSkill(adele)?.Tick ?? 0);

        world.Clock.Day = 7;
        world.Clock.Minute = 11 * 60;
        Assert.False(Study.BookcaseOpen(world.Clock.Day, world.Clock.Minute));
        Assert.Null(Study.StudyOffer(world, adele));
        Study.PracticeSkill(world, 10);
        Assert.Equal(0, Study.ReadingSkill(adele)?.Tick ?? 0);
    }

    [Fact]
    public void KeepsTheStallBankAndThePageTickInASave()
    {
        var world = Worlds.CreateWorld(5);
        var adele = P(world, Study.STUDENT_ID);
        adele.X = Study.TRAINING_ROOM_X;
        adele.Z = Study.TRAINING_ROOM_Z;
        Study.PracticeSkill(world, 6);
        LaneShop.OperateShop(world, 20);
        var raw = SaveFormat.SaveWorld(world, "2026-12-07T00:00:00.000Z");
        var loaded = SaveFormat.LoadWorld(raw);
        Assert.Equal(world.ShopBank ?? 0, loaded.ShopBank!.Value, 5);
        var a = Study.ReadingSkill(P(loaded, Study.STUDENT_ID));
        var b = Study.ReadingSkill(adele);
        Assert.Equal((b?.Id, b?.Part, b?.Tick), (a?.Id, a?.Part, a?.Tick));

        var parsed = JsonNode.Parse(raw)!;
        parsed["world"]!["shopBank"] = -8;
        var student = parsed["world"]!["agents"]!.AsArray().First((agent) => (string?)agent!["id"] == Study.STUDENT_ID)!;
        student["skills"] = JsonNode.Parse("[{\"id\":\"reading\",\"part\":\"page\",\"tick\":4},{\"id\":\"sword\",\"part\":\"edge\",\"tick\":9}]");
        var cleaned = SaveFormat.LoadWorld(parsed.ToJsonString());
        Assert.Equal(0, cleaned.ShopBank);
        var skills = P(cleaned, Study.STUDENT_ID).Skills!;
        Assert.Single(skills);
        Assert.Equal(("reading", "page", 4.0), (skills[0].Id, skills[0].Part, skills[0].Tick));
    }

    [Fact]
    public void TurnsAPersonAwayAndStillLetsTheKitchenCook()
    {
        var world = Worlds.CreateWorld(12);
        var player = world.Agents.First((agent) => agent.Role == "player");
        world.Clock.Minute = 22 * 60;
        var away = Actions.QueueUse(world, player, "green-counter", "cook");
        Assert.False(away.Ok);
        Assert.Equal("The counter is closed", away.Reason);
        Assert.NotEqual("use", player.Action?.Type);

        var counter = world.Objects.First((obj) => obj.Id == "green-counter");
        player.X = counter.UseX;
        player.Z = counter.UseZ;
        player.Action = null;
        Assert.False(Actions.QueueUse(world, player, "green-counter", "cook").Ok);
        Assert.Equal("go", player.Action?.Type);
        Assert.Contains(player.Memory, (item) => item.Text == "The counter is closed");

        player.Action = null;
        Assert.True(Actions.QueueUse(world, player, "ash-counter", "cook").Ok);

        var bakery = Workplaces.WorkSiteById("bakery")!;
        player.X = bakery.UseX;
        player.Z = bakery.UseZ;
        player.Action = null;
        player.Memory = new List<Memory>();
        world.Control.Interact = true;
        SimLoop.Simulate(world, 0.05);
        Assert.NotEqual("shift", player.Action?.Type);
        Assert.Contains(player.Memory, (item) => item.Text == "The counter is closed");
    }
}
