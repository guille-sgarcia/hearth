using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using V = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HomeRecheckTests
{
    const string Lot = "alder-house";
    static double Cash(World w) => w.Economy.Households.Single(h => h.Id == "ash").Marks;
    static HouseholdModel Ok(BuildingResult<HouseholdModel> result)
    {
        Assert.True(result.Ok, string.Join(", ", result.Issues.Select(i => i.Message)));
        return result.Value;
    }
    static void Apply(World w, HouseholdModel before, HouseholdModel after)
    {
        var session = new BuildingSession("lane", before);
        Ok(Play.ApplyEdit(session, Model.Ok(after), BuildLife.PursePort(w)));
        BuildPlayTests.Commit(w, session);
    }
    static World Cottage(int seed = 7)
    {
        var w = Worlds.CreateLane(seed);
        Assert.True(HomePlots.Buy(w, "ash", Lot).Ok);
        var m = Ok(BuildLife.OpenHome(w, Lot));
        Apply(w, m, Ok(StarterHome.Build(m)));
        Assert.Equal(0, Cash(w));
        Assert.True(HomeHousing.MoveHome(w, "ash", Lot).Ok);
        return w;
    }

    [Fact]
    public void EveryLaneHouseKeepsItsStreetFrontAfterPaintingAndNeedsAnExit()
    {
        var w = Worlds.CreateLane(7);
        Assert.Equal(7, w.Households.Count);
        foreach (var h in w.Households.ToList())
        {
            Assert.True(HomeHousing.SwitchHousehold(w, h.Id).Ok);
            var shell = Ok(BuildLife.OpenHome(w));
            var wall = shell.Walls.First(a => a.Exterior != null);
            var painted = Ok(Revise.TrySetInterior(shell, wall.Id, "reed"));
            Assert.Equal((true, true), BuildLife.OriginalShell(painted, BuildLife.AshBathOn(w)));
            Assert.Single(painted.Walls, a => a.Interior == "reed");
            Assert.True(HomePlots.ExitRefusal(w, painted) == null, h.Id);
            var shut = Ok(V.TryRemoveOpening(painted, "front-" + h.HomeChunkId));
            Assert.Contains("door", HomePlots.ExitRefusal(w, shut));
            shut.Walls.Clear();
            Assert.NotNull(HomePlots.ExitRefusal(w, shut));
        }
    }

    [Fact]
    public void CopiesAndStairStoriesCannotMultiplyTheSaleValue()
    {
        var m = Ok(V.TryAddRoom(Sample.CreateHousehold("ash", Lot), "hall", new(36.5,-21), new(41.5,-15)));
        foreach (var wall in m.Walls) wall.Paid = Cost.WallPrice(wall);
        m = Ok(V.TryAddOpening(m, Joinery.Card("window-porch").Make("pane","hall-north", 2)));
        var roofed = Stories.CoverClosedRooms(m);
        Cost.Transfer(roofed);
        var withRoof = Ok(Revise.TryCopyRoom(roofed, Rooms.DeriveRooms(roofed).Single().Id));
        Assert.Equal(Cost.Improvements(roofed) + Cost.ChargedTotal(withRoof), Cost.Improvements(withRoof));
        Cost.Transfer(m);
        var prior = Cost.Improvements(m);
        var room = Rooms.DeriveRooms(m).Single();
        var rise = Stories.FlightRise(0,1,Stories.GroundWallTop(m));
        var stair = new StairRun { Id = "stairs", Position = new(39,-19.2), Width = 1, Run = 3.2, Rise = rise,
            Steps = Stories.FlightSteps(rise), Story = 0, Form = "straight", Direction = "up", Paid = Cost.StairPrice() };
        var raised = Stories.RaiseForStair(Ok(V.TryAddStair(m, stair)));
        raised = Stories.RaiseForStair(Ok(V.TryAddStair(raised, stair with { Id = "more", Position = new(39,-16.8) })));
        Assert.Contains(raised.Walls, a => a.Story == 1);
        Assert.All(raised.Walls.Where(a => a.Story == 1), a => Assert.Null(a.Transferred));
        var copied = Ok(Revise.TryCopyRoom(m, room.Id));
        Assert.Equal(prior + Cost.ChargedTotal(copied), Cost.Improvements(copied));
        Assert.All(copied.Openings.Where(o => o.Id != "pane"), o => Assert.Null(o.Transferred));
        // Random build, sell, strip and buy cycles. A complete cycle must always lose money.
        for (var seed = 0; seed < 25; seed++)
        {
            var w = Worlds.CreateLane(seed + 1);
            BuildLife.RefundPurse(w, 2000);
            Assert.True(HomePlots.Buy(w, "ash", Lot).Ok);
            var home = w.Households.First(h => h.Id == "ash");
            home.HomeChunkId = Lot;
            home.Tenure = "own";
            w.PlotOwners.Remove(Lot);
            var rng = new Random(seed);
            for (var i = 0; i < 10; i++)
            {
                var cash = Cash(w);
                var build = rng.Next(2) == 0 ? copied : raised;
                Apply(w, m, Model.CloneModel(build));
                Assert.True(HomeHousing.SetTenure(w, "ash", "rent").Ok);
                var sold = w.Buildings[Lot];
                Assert.Equal(0, Cost.ChargedTotal(sold));
                var stripped = Model.CloneModel(m);

                Apply(w, sold, stripped);
                Assert.True(HomeHousing.SetTenure(w, "ash", "own").Ok);
                Assert.True(Cash(w) <= cash, $"seed {seed}, cycle {i}");
            }
        }
    }

    [Fact]
    public void RenovationsChargeOnlyTheDeltaAndTheTenantPaysOnce()
    {
        var w = Worlds.CreateLane(7);
        BuildLife.RefundPurse(w, 300);
        var m = Ok(BuildLife.OpenHome(w));
        var r = m.Roofs.First();
        var changed = Ok(Revise.TrySetChimney(m, r.Id, true));
        Assert.Equal(Cost.MARKS.chimney, Cost.ChargedTotal(changed) - Cost.ChargedTotal(m));
        changed = Ok(Revise.TrySetChimney(changed, r.Id, false));
        Assert.Equal(Cost.ChargedTotal(m), Cost.ChargedTotal(changed));
        changed = Ok(Revise.TrySetDormer(m, r.Id, true));
        Assert.Equal(Cost.MARKS.dormer, Cost.ChargedTotal(changed) - Cost.ChargedTotal(m));
        var wall = m.Walls.First();
        var drag = Ok(Revise.TryMoveWallEnd(m, wall.Id, "a", new(wall.A.X + .25, wall.A.Z)));
        Assert.InRange(Cost.ChargedTotal(drag) - Cost.ChargedTotal(m), 0, 1);
        var basePrice = HomeHousing.PriceOf(w, "ash-house");
        Apply(w, m, changed);
        var before = Cash(w);
        Assert.Equal(basePrice, HomeHousing.PriceOf(w, "ash-house"));
        Assert.True(HomeHousing.SetTenure(w, "ash", "own").Ok);
        Assert.Equal(before - basePrice, Cash(w));
        Assert.Equal(Math.Floor((basePrice + Cost.MARKS.dormer) * .75), HomeHousing.SaleOf(w, "ash-house"));
    }

    [Fact]
    public void LegacyPlotSalesAndSellingAnUnwantedPlotArePaidJustOnce()
    {
        var w = Worlds.CreateLane(7);
        var offer = HomePlots.Offers(w, "ash").First(p => p.Lot == Lot);
        Assert.Equal(40, offer.StarterTotal);
        Assert.Contains("28", offer.NextStep);
        Assert.Contains(Guide.STEPS, s => s.Id == "homes" && s.How.Contains("40"));
        Assert.True(HomePlots.Buy(w, "ash", Lot).Ok);
        Assert.True(HomePlots.Sell(w, "ash", Lot).Ok);
        Assert.Equal(37, Cash(w));
        Assert.False(HomePlots.Sell(w, "ash", Lot).Ok);
        w = Cottage();
        w.Town!.Costs = null;
        Assert.Equal(21, HomeHousing.SaleOf(w, Lot));
        Assert.False(HomePlots.Sell(w, "ash", Lot).Ok);
        var back = HomeHousing.Homes(w, "ash").Single(o => o.Lot == "ash-house");
        Assert.Contains("Need", back.Reason);
        Assert.Contains("Sale +21", back.Breakdown);
        Assert.Contains("Move −24", back.Breakdown);
    }

    [Fact]
    public void AFinishedButUnoccupiedPlotIncludesPaidContentsWhenSold()
    {
        var w = Worlds.CreateLane(7);
        Assert.True(HomePlots.Buy(w, "ash", Lot).Ok);
        var empty = Ok(BuildLife.OpenHome(w, Lot));
        Apply(w, empty, Ok(StarterHome.Build(empty)));
        var offer = HomePlots.Offers(w, "ash").Single(o => o.Lot == Lot);
        Assert.True(offer.Ready);
        Assert.Equal("Move in", offer.NextStep);
        Assert.Equal(30, offer.SellFor);
        Assert.True(HomePlots.Sell(w, "ash", Lot).Ok);
        Assert.Equal(30, Cash(w));
        Assert.Equal(0, Cost.ChargedTotal(w.Buildings[Lot]));
        Assert.False(HomePlots.Sell(w, "ash", Lot).Ok);
    }

    [Fact]
    public void ErasureRefundsEveryYardToolAndCanReduceAnOldEncroachment()
    {
        var w = Worlds.CreateLane(7);
        Assert.True(HomePlots.Buy(w, "ash", Lot).Ok);
        var m = Ok(BuildLife.OpenHome(w, Lot));
        Vec2 a = new(40,-19), b = new(44,-19), mid = new(42,-19);
        var yard = new Yard { Plant = "herb", PlantPaid = 1, Fences = new(), Hedges = new() };
        m.Yard = yard;
        yard.Paths.Add(new() { Id = "path", A = a, B = b, Width = 1, Paid = 1 });
        yard.Rails.Add(new() { Id = "rail", A = a, B = b, Paid = 1 });
        yard.Fences.Add(new() { Id = "fence", A = a, B = b, Paid = 1 });
        yard.Hedges.Add(new() { Id = "hedge", A = a, B = b, Paid = 1 });
        m.Terrain = new() { new() { Id = "hill", X = 42, Z = -19, Radius = 2, Paid = 1 } };
        for (var i = 5; i >= 0; i--)
        {
            m = Ok(Revise.TryEraseYard(m, mid));
            Assert.Equal(i, Cost.ChargedTotal(m));
        }
        Assert.True(BuildLife.OutsideLot(Ok(Revise.TryAddTerrain(m, new TerrainPatch
            { Id = "hill", Kind = "rise", X = 58, Z = -18, Radius = 3, Height = .5 })), m));
        var roof = Model.CloneModel(m);
        roof.Roofs.Add(new() { Id = "roof", A = new(55,-18), B = new(61,-18), Depth = 3 });
        Assert.True(BuildLife.OutsideLot(roof, m));
        m.Walls.Add(new() { Id = "wall", A = a, B = new(52,-19), Thickness = .22, Height = 2.4 });
        var less = Ok(Revise.TryMoveWallEnd(m, "wall", "b", new(50,-19)));
        Assert.False(BuildLife.OutsideLot(less, m));
        Assert.True(BuildLife.OutsideLot(m, less));
    }

    [Theory]
    [InlineData("go")]
    [InlineData("board")]
    [InlineData("home")]
    [InlineData("talk")]
    [InlineData("event")]
    public void MovingLeavesTripsTalkAndClassInProgress(string activity)
    {
        var w = Worlds.CreateLane(7);
        Life.Relocate(w, w.Agents.First(a => a.Id == "nia"), "birch");
        var person = w.Agents.First(a => a.Id == "jonah");
        person.Channels = null;
        var type = activity is "board" or "home" ? "go" : activity;
        person.Action = new() { Type = type, Next = activity switch
        {
            "go" => new() { Type = "shift" },
            "board" => new() { Type = "board", Aim = CommuteAim.Work(Workplaces.WORK_SITES.First().Id) },
            "home" => new() { Type = "arrive", Aim = CommuteAim.Home(), By = "walk" },
            _ => null,
        } };
        (person.X, person.Z) = activity == "event" ? (130,6.1) : (23,-4);
        var before = (person.X, person.Z);
        Assert.True(HomeHousing.MoveHome(w, "ash", "maple-house").Ok);
        Assert.Equal(before, (person.X, person.Z));
        Assert.Equal(type, person.Action?.Type);
        Assert.Equal("maple-house", person.HomeChunkId);
        if (activity == "home")
        {
            var end = person.Action!.Waypoints!.Last();
            var door = Commute.HomeDoor(person);
            Assert.Equal((door.X, door.Z), (end.X, end.Z));
        }
    }

    [Fact]
    public void ThePlayedResidentKeepsEatingForFiveDaysOnTheStartingPurse()
    {
        var w = Cottage(11);
        var player = w.Agents.Single(a => a.Role == "player");
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var firstDay = w.Clock.Day;
        for (int i = 0; i < 800; i++)
        {
            SimLoop.Simulate(w, 1);
            Assert.True(player.Needs.Hunger > 0, $"Day {w.Clock.Day} at {Time.FormatClock(w.Clock.Minute)}");
        }
        Assert.Equal(firstDay + 5, w.Clock.Day);
    }

    [Fact]
    public void WithoutATableEvenTheLastSnackCanBeEatenStanding()
    {
        var w = Cottage();
        var model = Ok(BuildLife.OpenHome(w));
        var empty = Ok(V.TryRemoveFurniture(model, "dining"));
        Apply(w, model, empty);
        Assert.False(HomePlots.Check(empty).Dining);
        var p = w.Agents.First(a => a.Id == "mira");
        Actions.CancelAction(w, p);
        var fridge = w.Objects.First(o => o.ChunkId == Lot && o.Kind == "fridge");
        (p.X, p.Z) = (fridge.UseX, fridge.UseZ);
        p.Carried = new() { Kind = "food", From = "fridge" };
        p.Needs.Hunger = 8;
        fridge.Servings = 0;
        var intent = Decisions.ChooseIntent(w, p);
        Assert.Equal("eat", intent.Type);
        Assert.Equal(fridge.Id, intent.ObjectId);
        Actions.BeginIntent(w, p, intent);
        for (var i = 0; i < 200 && p.Needs.Hunger < 20; i++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.True(p.Needs.Hunger >= 20);
        Assert.Equal(0, fridge.Servings);
    }

    [Fact]
    public void TheCottageHasDiningLightAndAnHonestBedCount()
    {
        var w = Cottage();
        var m = Ok(BuildLife.OpenHome(w));
        var check = HomePlots.Check(m, 2);
        Assert.True(check.Dining && check.Ready);
        Assert.Equal(40, check.Total);
        Assert.Equal("2 beds for 2", check.BedLabel);
        Assert.Contains(m.Furniture, f => f.Kind == "seat");
        Assert.Contains(m.Furniture, f => f.Catalog == "living/rug");
        Assert.Equal(2, m.Furniture.Count(f => f.Catalog == "decor/floor-lamp"));
        Assert.Equal("1 bed for 2", HomePlots.Check(Ok(V.TryRemoveFurniture(m, "first")), 2).BedLabel);
        var p = w.Agents.First(a => a.Id == "mira");
        Actions.CancelAction(w,p);
        var fridge = w.Objects.First(o => o.ChunkId == Lot && o.Kind == "fridge");
        p.Carried = new() { Kind = "food", From = "fridge" };
        p.Needs.Hunger = 8;
        var count = fridge.Servings;
        Assert.True(Actions.QueueUse(w,p,fridge.Id,"snack").Ok);
        for (var i = 0; i < 1000 && p.Needs.Hunger < 20; i++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.True(p.Needs.Hunger >= 20);
        Assert.Equal(count, fridge.Servings);
    }
}
