using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/duties.test.ts.</summary>
public class DutiesTests
{
    static readonly string[] SIX = { "desk", "counter", "clinic", "design", "class", "shop" };

    static Agent Player(World world) => world.Agents.First((agent) => agent.Role == "player");

    [Fact]
    public void GivesEveryPlaceOnTheLaneAPersonARoutineAndAChoiceThatComesFromTheRoom()
    {
        var world = Worlds.CreateWorld(3);
        var kinds = Workplaces.WORK_SITES.Select((site) => Duties.DutyKind(site.Id)).ToHashSet();
        foreach (var kind in SIX) Assert.Contains(kind, kinds);
        foreach (var site in Workplaces.WORK_SITES)
        {
            var view = Duties.DutyViewOf(world, site.Id);
            Assert.NotNull(view);
            Assert.NotEmpty(view!.Faces);
            Assert.True(view.Routine.Length > 0, site.Id);
            Assert.Equal(2, view.Choices.Count);
            Assert.True(view.Demand.Length > 0, site.Id);
            Assert.DoesNotContain("checklist", view.Demand.ToLowerInvariant());
        }
        Assert.Equal(new[] { "take", "hold" }, Duties.DutyViewOf(world, "ferry")!.Choices.Select((choice) => choice.Id));
    }

    [Fact]
    public void LetsAChoiceRewriteTheNextDaysBoard()
    {
        var world = Worlds.CreateWorld(4);
        Duties.ChooseDuty(world, "bakery", "sera");
        Assert.Equal("sera", Duties.DutyViewOf(world, "bakery")!.Choice);
        Duties.RollDuties(world);
        var next = Duties.DutyViewOf(world, "bakery")!;
        Assert.Null(next.Choice);
        Assert.Contains("Sera is back", next.Demand);
        Assert.Contains("Ludo", next.Demand);
        Assert.Equal("Bake Sera another tart", next.Choices.First((choice) => choice.Id == "sera").Label);
        Assert.DoesNotContain(next.Faces, (face) => face.Name == "Ludo");
        Assert.Contains(next.Faces, (face) => face.Name == "Sera");

        Duties.ChooseDuty(world, "harbor", "hold");
        Duties.RollDuties(world);
        world.Clock.Minute = 16 * 60 + 30;
        Assert.True(Duties.DutyPostOf(world, "harbor")!.Late);
        Assert.True(Duties.DutyOpen(world, "harbor", true));
        Assert.False(Duties.DutyOpen(world, "harbor", false));
        Assert.True(Duties.DutyViewOf(world, "harbor")!.Open);
    }

    [Fact]
    public void FinishesRoutineWorkOnItsOwnAfterThePlayerLeavesWithoutPayingAFollowedShift()
    {
        var world = Worlds.CreateWorld(5);
        var player = Player(world);
        var harbor = Workplaces.WORK_SITES[0];
        player.X = harbor.UseX;
        player.Z = harbor.UseZ;
        world.Control!.Interact = true;
        SimLoop.Simulate(world, 0.05);
        Assert.Equal("shift", player.Action?.Type);
        // (Out to the walk before the door.)
        Assert.True(Actions.QueueWalk(world, player, player.X, 1.6, player.Story ?? 0).Ok);
        SimLoop.Simulate(world, 0.25);
        Assert.NotEqual("shift", player.Action?.Type);
        var before = player.Money;
        world.Clock.TimeScale = 30;
        SimLoop.Simulate(world, 0.25);
        Assert.True(Duties.DutyPostOf(world, "harbor")!.RoutineDone);
        Assert.Equal(before, player.Money);
    }

    [Fact]
    public void SkipsPaperworkAndStillKeepsTheChoice()
    {
        var world = Worlds.CreateWorld(6);
        Duties.SkipRoutine(world, "harbor");
        Assert.True(Duties.DutyViewOf(world, "harbor")!.RoutineDone);
        Duties.ChooseDuty(world, "harbor", "hold");
        Assert.True(Duties.DutyPostOf(world, "harbor")!.Late);
        Assert.True(Duties.DutyPostOf(world, "harbor")!.RoutineDone);
    }

    [Fact]
    public void PaysTheStallWhileBramIsLeftRunningAndThePlayerIsElsewhere()
    {
        var world = Worlds.CreateWorld(7);
        var player = Player(world);
        Autonomy.Set(world, player, "off");
        player.X = 0;
        player.Z = 0;
        Actions.AttendWork(world, player, "ellison-stall", "alone");
        var before = player.Money;
        world.Clock.TimeScale = 60;
        SimLoop.Simulate(world, 1.2);
        Assert.Equal(3, player.Money - before);
        Assert.True(Duties.DutyPostOf(world, "ellison-stall")!.Running);
        Assert.Null(player.Action);
    }

    [Fact]
    public void SwitchesAttendanceDuringTheDayAndStepsInOnlyWhenAsked()
    {
        var world = Worlds.CreateWorld(8);
        var player = Player(world);
        var clinic = Workplaces.WORK_SITES.First((site) => site.Id == "clinic");
        player.X = clinic.UseX;
        player.Z = clinic.UseZ;
        Actions.AttendWork(world, player, "clinic", "watch");
        Assert.Null(player.Action);
        Assert.Equal("watch", Duties.DutyPostOf(world, "clinic")!.Attendance);
        Actions.AttendWork(world, player, "clinic", "assign");
        Assert.Equal("shift", player.Action?.Type);
        Actions.AttendWork(world, player, "clinic", "alone");
        Assert.Null(player.Action);
        Assert.Equal("alone", Duties.DutyPostOf(world, "clinic")!.Attendance);
    }

    [Fact]
    public void RecordsAPieceSetInBuildModeAsTheKilnsDecision()
    {
        var world = Worlds.CreateWorld(9);
        Duties.ChooseDuty(world, "kiln-market", "lay");
        Assert.True(Duties.DutyPostOf(world, "kiln-market")!.WantsBuild);
        world.Building.Furniture.Add(new FurniturePiece
        {
            Id = "kiln-piece",
            Kind = "table",
            Position = new Vec2(0, 0),
            Rotation = 0,
            Footprint = new Footprint { Width = 1, Depth = 1 },
        });
        Duties.SettleLay(world);
        Assert.Equal("lay", Duties.DutyPostOf(world, "kiln-market")!.Choice);
        Assert.Equal("table", Duties.DutyPostOf(world, "kiln-market")!.Laid);
        Assert.False(Duties.DutyPostOf(world, "kiln-market")!.WantsBuild);
        Duties.RollDuties(world);
        Assert.Contains("table", Duties.DutyViewOf(world, "kiln-market")!.Demand);
    }

    [Fact]
    public void KeepsTodaysChoiceInASave()
    {
        var world = Worlds.CreateWorld(10);
        Duties.ChooseDuty(world, "reading-room", "oven");
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Assert.Equal("oven", Duties.DutyPostOf(loaded, "reading-room")!.Choice);
        Duties.RollDuties(loaded);
        Assert.Contains("oven book", Duties.DutyViewOf(loaded, "reading-room")!.Demand);
    }
}
