using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HomeLotsTests
{
    static double Marks(World world, string id) => world.Economy.Households.Single(h => h.Id == id).Marks;

    static void Edit(World world, string lot, double x)
    {
        var opened = BuildLife.OpenHome(world);
        Assert.True(opened.Ok);
        Assert.Equal(lot, opened.Value.AdoptedStructureId);
        var session = new BuildingSession("cinder-lane", opened.Value);
        var result = Hearth.Core.Building.Validate.TryAddFurniture(session.Model, new FurniturePiece
        {
            Id = "garden-1", Kind = "prop", Catalog = "garden-bench", Position = new Vec2(x, 1.7),
            Footprint = new Footprint(1, 0.5), Paid = 4,
        });
        Assert.True(result.Ok, string.Join(", ", result.Issues.Select(i => i.Message)));
        Assert.True(Play.ApplyEdit(session, result, BuildLife.PursePort(world)).Ok);
        BuildPlayTests.Commit(world, session);
    }

    [Fact]
    public void EachHouseKeepsItsOwnObjectsAndPurseAfterSwitchAndLoad()
    {
        var world = Worlds.CreateLane(7);
        var ash = Marks(world, "ash");
        var birch = Marks(world, "birch");
        Edit(world, "ash-house", 5);
        Assert.Equal(birch, Marks(world, "birch"));
        Assert.True(HomeHousing.SwitchHousehold(world, "birch").Ok);
        Assert.Contains("own home", BuildLife.OpenHome(world, "ash-house").Issues.Single().Message);
        Edit(world, "birch-house", -16);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        BuildLife.PublishHousehold(loaded);
        Assert.Equal(ash - 4, Marks(loaded, "ash"));
        Assert.Equal(birch - 4, Marks(loaded, "birch"));
        foreach (var lot in new[] { "ash-house", "birch-house" })
        {
            Assert.Contains(lot, Occupy.OmittedStructures());
            var model = loaded.Buildings[lot];
            Assert.Contains(model.Openings, o => o.Kind == "door" && o.Paid == 0);
            Assert.Contains(model.Openings, o => o.Kind == "window" && o.Paid == 0);
            var piece = Assert.Single(model.Furniture, p => p.Id == "garden-1");
            var obj = Assert.Single(loaded.Objects, o => o.Id == Builtins.SimId(piece, model));
            Assert.Equal(lot, obj.ChunkId);
            Assert.True(Occupy.LiveBlocked(piece.Position, 0));
        }
        Assert.Equal("birch-house", BuildLife.OpenHome(loaded).Value.AdoptedStructureId);
    }

    [Fact]
    public void SchemaTwoKeepsTheEditedLotEvenAfterChangingHouseholds()
    {
        var world = Worlds.CreateLane(7);
        Edit(world, "ash-house", 5);
        HomeHousing.SwitchHousehold(world, "birch");
        var old = JsonNode.Parse(SaveFormat.SaveWorld(world, typeScriptOnly: true))!;
        Assert.Equal(2, (int)old["schemaVersion"]!);
        var loaded = SaveFormat.LoadWorld(old.ToJsonString());
        Assert.Contains(loaded.Buildings["ash-house"].Furniture, p => p.Id == "garden-1");
        Assert.Equal("birch-house", BuildLife.OpenHome(loaded).Value.AdoptedStructureId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovingTakesOrSellsTheHouseholdsPurchases(bool sell)
    {
        var world = Worlds.CreateLane(7);
        var mira = world.Agents.First(a => a.Id == "mira");
        var nia = world.Agents.First(a => a.Id == "nia");
        Assert.False(HomeHousing.MoveHome(world, "ash", "maple-house").Ok);
        Life.Relocate(world, nia, "birch");
        Edit(world, "ash-house", 5);
        var before = Marks(world, "ash");
        var jobs = world.Economy.Households.Single(h => h.Id == "ash").Employments;
        mira.Memory.Add(new Memory { Text = "Our first day" });
        var moved = HomeHousing.MoveHome(world, "ash", "maple-house", sell: sell);
        Assert.True(moved.Ok, moved.Reason);
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        BuildLife.PublishHousehold(copy);
        Assert.Contains("ash-house", Lodging.EmptyHouses(copy));
        Assert.DoesNotContain(copy.Buildings["ash-house"].Furniture, p => p.Id == "garden-1");
        Assert.Equal(!sell, copy.Objects.Any(o => o.ChunkId == "maple-house" && o.Id.EndsWith("garden-1")));
        Assert.Equal(before - Hearth.Core.Economy.Catalog.MOVE_COST_MARKS + (sell ? 3 : 0), Marks(copy, "ash"));
        var purse = copy.Economy.Households.Single(h => h.Id == "ash");
        Assert.Equal("maple-house", purse.ResidencePlaceId);
        Assert.Equal(jobs.Select(j => j.CharacterId), purse.Employments.Select(j => j.CharacterId));
        Assert.Contains(copy.Agents.Single(a => a.Id == "mira").Memory, m => m.Text == "Our first day");
        foreach (var a in copy.Agents.Where(a => a.HouseholdId == "ash"))
        {
            Assert.Equal("maple-house", a.HomeChunkId);
            Assert.True(Commute.AtHome(a));
        }
        Assert.Contains(copy.Objects, o => o.ChunkId == "maple-house" && o.Kind == "bed");
        Assert.Contains(copy.Objects, o => o.ChunkId == "maple-house" && o.Kind == "cupboard");
        Assert.Equal("ash", copy.Economy.Leases.Single(l => l.PlaceId == "maple-house").OccupantHouseholdId);
    }

    [Theory]
    [InlineData("alder-house", 42)]
    [InlineData("hazel-house", 58)]
    public void BuyABarePlotThenLiveInTheRoomYouBuild(string lot, double x)
    {
        var world = Worlds.CreateLane(7);
        var starting = Marks(world, "ash");
        Assert.True(HomePlots.Buy(world, "ash", lot).Ok);
        Assert.Equal(starting - HomePlots.Price, Marks(world, "ash"));
        Assert.False(HomePlots.Buy(world, "birch", lot).Ok);
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Assert.True(HomePlots.Owned(world, lot, "ash"));
        Assert.False(HomeHousing.MoveHome(world, "ash", lot).Ok);
        var shell = BuildLife.OpenHome(world, lot).Value;
        Assert.Empty(shell.Walls);
        shell = Hearth.Core.Building.Validate.TryAddRoom(shell, "main", new(x - 4, -22), new(x + 4, -14)).Value;
        Assert.Contains("door", HomePlots.Missing(shell));
        shell = Hearth.Core.Building.Validate.TryAddOpening(shell, new Opening
        {
            Id = "front", WallId = "main-north", Along = 3.4, Kind = "door", Width = 1.2, Height = 2.05,
        }).Value;
        foreach (var (id, dx) in new[] { ("bed", -2.1), ("fridge", 0.7), ("toilet", 2.7) })
        {
            Assert.Contains(id, HomePlots.Missing(shell));
            var entry = Catalog.ShelfEntry(id)!;
            var result = Hearth.Core.Building.Validate.TryAddFurniture(shell, new FurniturePiece
            {
                Id = id, Kind = entry.Kind!, Catalog = entry.Catalog, Footprint = entry.Footprint!,
                Position = new(x + dx, -20.5),
            });
            Assert.True(result.Ok, string.Join(", ", result.Issues.Select(i => i.Message)));
            shell = result.Value;
        }
        Assert.Null(HomePlots.Missing(shell));
        BuildPlayTests.Commit(world, new BuildingSession("lane", shell));
        var move = HomeHousing.MoveHome(world, "ash", lot);
        Assert.True(move.Ok, move.Reason);
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        BuildLife.PublishHousehold(copy);
        Assert.Equal("own", Households.HouseholdById(copy, "ash")!.Tenure);
        Assert.Equal(0, copy.Economy.Households.Single(h => h.Id == "ash").WeeklyRentMarks);
        var jonah = copy.Agents.Single(a => a.Id == "jonah");
        Assert.True(Commute.AtHome(jonah));
        var mira = copy.Agents.Single(a => a.Id == "mira");
        Assert.NotEqual((mira.X, mira.Z), (jonah.X, jonah.Z));
        Assert.Equal(lot, Hearth.Core.Sim.Layout.InsideClosedHouse(jonah.X, jonah.Z)?.Id);
        Assert.Contains(lot, copy.ActiveChunks);
        var step = Households.DoorStep(lot)!.Value;
        Assert.NotNull(Grid.FindPath(step.X, step.Z, jonah.X, jonah.Z));
        Assert.NotNull(Grid.FindPath(jonah.X, jonah.Z, x, -8));
        var guest = copy.Agents.Single(a => a.Id == "adele");
        (guest.X, guest.Z) = (step.X, step.Z);
        Assert.Equal("ash", Households.NearestHostDoor(copy, guest)?.HouseholdId);
        foreach (var fixture in new[] { "bed", "larder", "toilet" })
        {
            var obj = copy.Objects.First(o => o.ChunkId == lot && ObjectActions.FixtureOf(o) == fixture);
            Assert.True(Households.MayEnter(copy, jonah, obj));
            Assert.NotEqual(true, obj.Unreachable);
            Assert.NotNull(Grid.FindPath(jonah.X, jonah.Z, obj.UseX, obj.UseZ));
        }
        Assert.Equal(HomePlots.Entrance(copy.Buildings[lot])!.Inside, Commute.AlightAt(mira, CommuteAim.Home()));
        foreach (var (fixture, action) in new[] { ("larder", "snack"), ("bed", "sleep") })
        {
            var obj = copy.Objects.First(o => o.ChunkId == lot && ObjectActions.FixtureOf(o) == fixture);
            Actions.CancelAction(copy, mira);
            Assert.True(Actions.QueueUse(copy, mira, obj.Id, action).Ok);
            bool Using() => Channels.ActivitiesOf(mira).Any(a => a.Type == "use" && a.ObjectId == obj.Id);
            for (var i = 0; i < 600 && !Using(); i++) SimLoop.Simulate(copy, Time.SUBSTEP);
            Assert.True(Using(), $"Mira never reached the {fixture} in {lot}");
        }
        var leave = HomeHousing.MoveHome(copy, "ash", "ash-house", sell: true);
        Assert.True(leave.Ok, leave.Reason);
        var offer = Assert.Single(HomePlots.Offers(copy, "ash"), p => p.Lot == lot);
        Assert.True(offer.Renovation);
        Assert.True(HomePlots.Buy(copy, "ash", lot).Ok);
        Assert.NotEmpty(BuildLife.OpenHome(copy, lot).Value.Walls);
    }
}
