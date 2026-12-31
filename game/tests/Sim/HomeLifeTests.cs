using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using V = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HomeLifeTests : IDisposable
{
    const string Lot = "alder-house";

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static World Cottage(string household, bool move = true, bool empty = false)
    {
        var world = Worlds.CreateLane(1);
        Assert.True(HomeHousing.SwitchHousehold(world, household).Ok);
        BuildLife.PublishHousehold(world);
        for (var i = 0; i < 40; ++i) SimLoop.Simulate(world, .05);
        var purse = world.Economy.Households.Single(h => h.Id == household);
        if (purse.Marks < 40) BuildLife.RefundPurse(world, 40 - purse.Marks);
        Assert.True(HomePlots.Buy(world, household, Lot).Ok);
        if (empty) return world;
        var session = new BuildingSession("lane", BuildLife.OpenHome(world, Lot).Value);
        Assert.True(Play.ApplyEdit(session, StarterHome.Build(session.Model), BuildLife.PursePort(world)).Ok);
        BuildPlayTests.Commit(world, session);
        if (move) Assert.True(HomeHousing.MoveHome(world, household, Lot).Ok);
        return world;
    }

    [Fact]
    public void ANewcomerUsesTheSinkInsideTheHut()
    {
        var world = Cottage("birch", false, empty: true);
        var m = BuildLife.OpenHome(world, Lot).Value;
        m = V.TryAddRoom(m, "main", new(38, -22), new(46, -14)).Value;
        m = V.TryAddOpening(m, new Opening { Id = "front", WallId = "main-north", Along = 3.4, Kind = "door", Width = 1.2, Height = 2.05 }).Value;
        foreach (var (item, dx) in new[] { ("bed", -2.1), ("fridge", .7), ("toilet", 2.7) })
        {
            var e = Catalog.ShelfEntry(item)!;
            m = V.TryAddFurniture(m, new FurniturePiece { Id = item, Kind = e.Kind!, Catalog = e.Catalog, Footprint = e.Footprint!, Position = new(42 + dx, -20.5) }).Value;
        }
        world.Building = m;
        world.BuildRevision++;
        BuildLife.PublishHousehold(world);
        Assert.True(HomeHousing.MoveHome(world, "birch", Lot).Ok);
        var sink = world.Objects.Single(o => o.ChunkId == Lot && o.Fixture == "sink");
        Assert.NotEqual(true, sink.Unreachable);
        Assert.InRange(sink.UseX, 38.3, 45.7);
        Assert.InRange(sink.UseZ, -21.7, -14.3);
    }

    [Fact]
    public void ReturnFromTheHarbourFindsTheFridgeWithoutSkippingTheDoor()
    {
        var world = Cottage("orchard");
        var fridge = world.Objects.Single(o => o.ChunkId == Lot && o.Kind == "fridge");
        var entrance = HomePlots.Entrance(world.Buildings[Lot])!;
        for (int x = 80; x <= 137; x += 3)
        for (int z = -8; z <= 4; z += 2)
        {
            var path = Grid.FindPath(x, z, fridge.UseX, fridge.UseZ, lived: true);
            Assert.True(path != null, $"No way from {x}, {z}");
            Assert.InRange(Math.Abs(path[0].X - x) + Math.Abs(path[0].Z - z), 0, 2);
            Assert.Contains(path, p => Math.Abs(p.X - entrance.Inside.X) < 1 && Math.Abs(p.Z - entrance.Inside.Z) < 1);
            Assert.Equal((fridge.UseX, fridge.UseZ), (path[^1].X, path[^1].Z));
        }
    }

    [Fact]
    public void AFailedRouteReleasesTheClaimAndTheNextChoiceIsDifferent()
    {
        var w = Cottage("orchard");
        var p = w.Agents.Single(a => a.Role == "player");
        var f = w.Objects.Single(o => o.ChunkId == Lot && o.Kind == "fridge");
        f.Story = 3; // No stairs.
        p.Needs.Hunger = 10;
        var eat = Intent.Use("eat", f.Id);
        Actions.BeginIntent(w, p, eat);
        Assert.Null(f.OccupantId);
        Assert.True(Headway.Avoids(w, p, eat));
        Assert.NotEqual(f.Id, Decisions.ChooseIntent(w, p).ObjectId);
        Assert.Contains(Actions.TakeNotices(w), line => line.Contains(f.Label));
        Assert.Empty(Headway.UsesOf(w));
    }

    [Fact]
    public void LaneHouseEditsPreserveTheLastUsableEssentialsPresentAtEntry()
    {
        var w = Worlds.CreateLane(1);
        foreach (var h in w.Households.ToList())
        {
            HomeHousing.SwitchHousehold(w, h.Id);
            var entry = BuildLife.OpenHome(w).Value;
            foreach (var item in new[] { "bed", "food", "toilet" })
            {
                var change = Model.CloneModel(entry);
                int count = change.Furniture.RemoveAll(piece => item == "food"
                    ? BuildLife.FixtureOfPiece(piece) is "larder" or "cupboard" : BuildLife.FixtureOfPiece(piece) == item);
                if (count == 0 && item == "toilet") continue;
                Assert.True(HomePlots.ExitRefusal(w, change, entry)?.Contains(item) == true, $"{h.Id} lost {item}");
                Assert.Null(HomePlots.ExitRefusal(w, change, change));
            }
        }
    }

    [Fact]
    public void AnOversizedPurchaseIsRefundedAndThePackedCottageStaysReady()
    {
        var w = Cottage("ash", move: false);
        var old = BuildLife.OpenHome(w).Value;
        old.Furniture.Add(new FurniturePiece { Id = "oversize", Kind = "table", Paid = 25, Footprint = new(8, 8), Position = new(10, 9) });
        w.Buildings[old.ResidencePlaceId] = old;
        var before = w.Economy.Households.Single(h => h.Id == "ash").Marks;
        var due = HomeHousing.Homes(w, "ash").Single(h => h.Lot == Lot).Due;
        var result = HomeHousing.MoveHome(w, "ash", Lot);
        Assert.True(result.Ok, result.Reason);
        Assert.Equal(before - due + 25, w.Economy.Households.Single(h => h.Id == "ash").Marks);
        Assert.DoesNotContain(w.Buildings.Values.SelectMany(m => m.Furniture), p => p.Id == "oversize");
        Assert.Null(HomePlots.Missing(w.Buildings[Lot]));
    }

    [Fact]
    public void AFullVanLeavesTheDoorAndEssentialFixturesUsable()
    {
        var w = Cottage("ash", move: false);
        var old = BuildLife.OpenHome(w).Value;
        var cards = new[] { "planter", "bed", "room-dining-bench", "city-larder",
            "room-kitchen-fridge", "sink-good", "bath-plain", "armchair" };
        double paid = 0;
        for (int i = 0; i < 24; i++)
        {
            var card = Catalog.ShelfEntry(cards[i % cards.Length])!;
            old.Furniture.Add(new FurniturePiece
            {
                Id = $"van-{i}", Kind = card.Kind!, Catalog = card.Catalog, Footprint = card.Footprint!,
                Position = new(5 + 2 * (i % 6), 5 + 2 * (i / 6)), Paid = card.Price,
            });
            paid += card.Price;
        }
        w.Buildings[old.ResidencePlaceId] = old;
        var before = w.Economy.Households.Single(h => h.Id == "ash").Marks;
        var due = HomeHousing.Homes(w, "ash").Single(h => h.Lot == Lot).Due;
        var moved = HomeHousing.MoveHome(w, "ash", Lot);
        Assert.True(moved.Ok, moved.Reason);
        var packed = w.Buildings[Lot];
        var check = HomePlots.Check(packed);
        Assert.True(check.Ready && check.Wash, check.Missing);
        var kept = packed.Furniture.Where(p => p.Id.StartsWith("van-", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(kept);
        var credited = w.Economy.Households.Single(h => h.Id == "ash").Marks - before + due;
        Assert.Equal(paid, kept.Sum(p => p.Paid ?? 0) + credited);
    }

    [Fact]
    public void CopiesBuyTheActualShelfPiecesAndDoNotInheritTheHouseIdentity()
    {
        var m = V.TryAddRoom(Sample.CreateHousehold("ash", Lot), "hall", new(36.5,-21), new(41.5,-15)).Value;
        foreach (var (id, x) in new[] { ("bed-fine", 38.0), ("tv-fine", 40.2) })
        {
            var item = Catalog.ShelfEntry(id)!;
            m.Furniture.Add(new FurniturePiece { Id = id, Kind = item.Kind!, Catalog = item.Catalog, Footprint = item.Footprint!,
                Position = new(x, -18), Paid = 0, Builtin = id == "bed-fine" ? "ash-bed" : null });
        }
        var copied = Revise.TryCopyRoom(m, Rooms.DeriveRooms(m).Single().Id);
        Assert.True(copied.Ok, string.Join(", ", copied.Issues.Select(i => i.Message)));
        var bought = copied.Value.Furniture.Skip(2).ToList();
        Assert.Equal(510, bought.Sum(p => p.Paid ?? 0));
        Assert.All(bought, p => Assert.Null(p.Builtin));
    }

    [Fact]
    public void AnUnoccupiedPlotKeepsItsNewsAndTheChimneyCanBePutBackAtCost()
    {
        var w = Cottage("ash", move: false);
        w.Life!.Renovations = new() { new() { House = Lot, Before = 1, After = 9, Day = 1 } };
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        Assert.Equal(Lot, Assert.Single(copy.Life!.Renovations!).House);
        var m = copy.Buildings[Lot];
        var roofId = m.Roofs.Single().Id;
        var without = Revise.TrySetChimney(m, roofId, false).Value;
        Assert.Equal(Cost.MARKS.chimney, Cost.ChargedTotal(m) - Cost.ChargedTotal(without));
        Assert.Equal(Cost.ChargedTotal(m), Cost.ChargedTotal(Revise.TrySetChimney(without, roofId, true).Value));
    }

    [Fact]
    public void AResidentCaughtInTheMossHedgeStepsClear()
    {
        var w = Worlds.CreateLane(15);
        BuildLife.PublishHousehold(w);
        Life.Ensure(w);
        var tess = w.Agents.Single(a => a.Id == "tess");
        (tess.X, tess.Z, tess.Story) = (-30.5, -11.35, 0);
        Assert.True(Grid.BodyBlocked(tess.X, tess.Z, .02));
        Headway.Tick(w);
        Assert.False(Grid.BodyBlocked(tess.X, tess.Z));
        Assert.True(tess.Z > -12);
    }

    [Fact]
    public void WorkTakesPrecedenceOverChoresAndTheShiftSurvivesLowFun()
    {
        var w = Cottage("orchard");
        var p = w.Agents.Single(a => a.Role == "player");
        w.Clock.Minute = 750;
        p.Needs.Hunger = p.Needs.Energy = 70;
        p.Needs.Purpose = 5;
        p.Motives = new Motives { Fun = 5, Hygiene = 75, Comfort = 5 };
        var job = Decisions.ChooseIntent(w, p);
        Assert.Equal("job", job.Type);
        p.Life!.SelfDirected = true;
        Shift.BeginShift(p, job.WorkplaceId!, w);
        Actions.ProgressAction(w, p, .05, .45);
        Assert.Equal("shift", p.Action?.Type);
    }

    [Fact]
    public void TheWalkToFoodCountsAndAHouseGuestMayUseTheNearestSink()
    {
        var w = Cottage("moss");
        var tess = w.Agents.Single(a => a.Role == "player");
        tess.Life!.OffDay = w.Clock.Day;
        tess.Needs.Social = 0;
        tess.Needs.Energy = 70;
        tess.Motives = new Motives { Fun = 0, Hygiene = 60, Comfort = 5 };
        var cafe = w.Objects.Single(o => o.Id == "green-counter");
        (tess.X, tess.Z) = (cafe.UseX, cafe.UseZ);
        tess.Needs.Hunger = 12;
        Assert.Equal("cafe-snack", Decisions.ChooseIntent(w, tess).OfferId);

        w.Clock.Minute = 1280;
        (tess.X, tess.Z) = (130, 6);
        tess.Needs.Hunger = 27;
        Assert.Equal("eat", Decisions.ChooseIntent(w, tess).Type);

        var sink = w.Objects.Single(o => o.Id == "birch-sink");
        (tess.X, tess.Z) = (sink.UseX, sink.UseZ);
        tess.Needs.Hunger = 60;
        tess.Motives.Hygiene = 9;
        Assert.NotEqual(sink.Id, Decisions.ChooseIntent(w, tess).ObjectId);
        w.Visits.Add(new Visit { GuestId = tess.Id, HostHouseholdId = "birch", Since = Life.Now(w) });
        Assert.Equal(sink.Id, Decisions.ChooseIntent(w, tess).ObjectId);
    }

    [Fact]
    public void ALongShiftTripNeedsTimeToEarnPayAndFoodForBothLegs()
    {
        var w = Worlds.CreateLane(10);
        Life.Ensure(w);
        HomeHousing.SwitchHousehold(w, "birch");
        var adele = w.Agents.Single(a => a.Id == "adele");
        var site = Workplaces.WorkSiteById("press")!;
        var shift = Duties.DutyWindow(site.Id, false)!.Value;
        w.Clock.Minute = shift.Open;
        (adele.X, adele.Z) = (-8.27, 11.2);
        adele.Needs.Hunger = 28;
        Assert.Equal("eat", Decisions.ChooseIntent(w, adele).Type);
        adele.Needs.Hunger = 80;
        Assert.Equal("job", Decisions.ChooseIntent(w, adele).Type);
        w.Clock.Minute = shift.Close - 90;
        Assert.NotEqual("job", Decisions.ChooseIntent(w, adele).Type);
        Assert.Contains("Too late", adele.Life!.Why);
        (adele.X, adele.Z) = (site.UseX, site.UseZ);
        Assert.Equal("job", Decisions.ChooseIntent(w, adele).Type);
        Shift.BeginShift(adele, site.Id, w);
        adele.Life.SelfDirected = true;
        w.Clock.Minute = shift.Close;
        adele.Needs.Hunger = 22;
        Actions.ProgressAction(w, adele, .05, .45);
        Assert.True(adele.Needs.Hunger > 22);
    }

    [Fact]
    public void ArrivingAtWorkConsumesTheWalkInsteadOfPausingItUntilAfterWork()
    {
        var w = Worlds.CreateLane(8);
        Life.Ensure(w);
        var jonah = w.Agents.Single(a => a.Id == "jonah");
        Actions.CancelAction(w, jonah);
        var site = Workplaces.WorkSiteById("bakery")!;
        w.Clock.Minute = 600;
        (jonah.X, jonah.Z) = (site.UseX, site.UseZ);
        jonah.Action = new() { Type = "go", Waypoints = new(), Next = new() { Type = "shift", WorkplaceId = site.Id } };
        Actions.ProgressAction(w, jonah, .05, .45);
        Assert.Equal("shift", jonah.Action?.Type);
        Assert.DoesNotContain(jonah.Channels!.Paused, p => p.Action.Next?.Type == "shift");
        w.Clock.Minute = 800;
        Actions.ProgressAction(w, jonah, .05, .45);
        Assert.Empty(Channels.ActivitiesOf(jonah));
    }

    [Theory]
    [InlineData("birch")]
    [InlineData("moss")]
    [InlineData("orchard")]
    public void PlayedResidentsKeepEatingForTwoWeeksAfterTheMove(string household)
    {
        var w = Cottage(household);
        var p = w.Agents.Single(a => a.Role == "player");
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        for (var i = 0; i < 14 * 1440 / .45; ++i)
        {
            SimLoop.Simulate(w, .05);
            if (p.Needs.Hunger == 0) Assert.Fail($"{p.Id} day {w.Clock.Day} at {w.Clock.Minute}, {p.X}, {p.Z}, {p.Action?.Type}");
        }
    }
}
