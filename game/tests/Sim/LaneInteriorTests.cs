using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class LaneInteriorTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    /// <summary>A shower stall's door folds out a quarter of a metre: nothing may stand there, and whoever showers stands clear of it.</summary>
    [Fact]
    public void TheDoorOfEveryShowerStallHasRoomToFold()
    {
        var w = Worlds.CreateFurnishedLane(11);
        var stalls = 0;
        foreach (var home in w.Buildings.Values)
            foreach (var stall in home.Furniture.Where(p => p.Catalog == "bathroom/shower-stall"))
            {
                stalls++;
                // (The glass is 0.34 m before the piece's middle; the leaves reach 0.21 m further, and a hand's breadth.)
                var (s, c) = (Math.Sin(stall.Rotation), Math.Cos(stall.Rotation));
                foreach (var other in home.Furniture.Where(p => p != stall && (p.Story ?? 0) == (stall.Story ?? 0) && Catalog.MountOf(p) is not ("flat" or "wall" or "ceiling" or "top")))
                {
                    var (dx, dz) = (other.Position.X - stall.Position.X, other.Position.Z - stall.Position.Z);
                    var (x, z) = (dx * c - dz * s, dx * s + dz * c);
                    var side = Math.Abs(Math.Cos(other.Rotation - stall.Rotation)) > 0.7;
                    var (half, deep) = side ? (other.Footprint.Width / 2, other.Footprint.Depth / 2) : (other.Footprint.Depth / 2, other.Footprint.Width / 2);
                    Assert.False(Math.Abs(x) - half < 0.44 && z + deep > 0.34 && z - deep < 0.58, $"{home.ResidencePlaceId}: {other.Id} at {x:0.00}, {z:0.00} is where the door of {stall.Id} folds");
                }
            }
        Assert.Equal(5, stalls);
    }

    [Fact]
    public void RebuildOnlyTheEditedLotAndKeepItsNeighboursAcrossUndoAndLoad()
    {
        var w = Worlds.CreateFurnishedLane(11);
        var views = new BuildingViews<object>();
        var drawn = new Dictionary<string, object>();
        var changes = new List<string>();
        void Show()
        {
            changes.Clear();
            views.Sync(w.Buildings.Values.Where(Occupy.Placed).ToList(), true, () => new object(),
                (view, model) =>
                {
                    changes.Add(model.ResidencePlaceId);
                    if (drawn.TryGetValue(model.ResidencePlaceId, out var previous)) Assert.Same(previous, view);
                    drawn[model.ResidencePlaceId] = view;
                }, _ => Assert.Fail("An unchanged lot was removed"));
        }
        Show();
        Assert.Equal(7, changes.Count);
        Show();
        Assert.Empty(changes);
        var home = w.Buildings["birch-house"];
        var id = home.ResidencePlaceId;
        void Edit(HouseholdModel model)
        {
            w.Buildings[id] = model;
            Show();
            Assert.Equal(id, Assert.Single(changes));
        }
        var wall = home.Walls[0];
        var painted = Revise.TrySetInterior(home, wall.Id, wall.Interior == "plaster" ? "sage" : "plaster").Value;
        Edit(painted);
        var moved = painted.Furniture.SelectMany(p => new[] { .1, -.1 }.Select(dx =>
            Revise.TryMoveFurniture(painted, p.Id, p.Position with { X = p.Position.X + dx }))).First(result => result.Ok).Value;
        Edit(moved);
        var session = new BuildingSession("lane", moved);
        Assert.True(session.AddWall(wall with { Id = "upstairs", Story = 1 }).Ok);
        Edit(session.Model);
        Assert.True(session.Undo());
        Edit(session.Model);
        var saved = SaveFormat.SaveWorld(w);
        Edit(home);
        w = SaveFormat.LoadWorld(saved);
        Show();
        Assert.Equal(id, Assert.Single(changes));
        w = SaveFormat.LoadWorld(saved);
        Show();
        Assert.Empty(changes);
    }

    [Fact]
    public void AHillThatCrossesIntoTheNextLotDrawsThatYardAgainToo()
    {
        // An older save may hold such a hill, and what stands on the neighbour's side of it has to come down with it.
        var w = NewGames.Begin(11, "ash");
        var views = new BuildingViews<object>();
        var changes = new List<string>();
        void Show()
        {
            changes.Clear();
            views.Sync(w.Buildings.Values.Where(Occupy.Placed).ToList(), true, () => new object(), (_, m) => changes.Add(m.ResidencePlaceId), _ => { });
        }
        Show();
        var home = w.Buildings["birch-house"];
        var lot = Hearth.Core.Sim.Layout.ChunkById(home.AdoptedStructureId!)!.Bounds;
        var next = w.Buildings.Values.Where(m => m != home && Occupy.Placed(m) && m.AdoptedStructureId != null)
            .OrderBy(m => Math.Abs(Hearth.Core.Sim.Layout.ChunkById(m.AdoptedStructureId!)!.Bounds.MinX - lot.MaxX)).First();
        var there = Hearth.Core.Sim.Layout.ChunkById(next.AdoptedStructureId!)!.Bounds;
        void Hill(double x, double z)
        {
            w.Buildings[home.ResidencePlaceId] = w.Buildings[home.ResidencePlaceId] with { Terrain = new() { new() { Id = "hill", X = x, Z = z, Radius = 1, Height = .5 } } };
            Show();
        }
        Hill((lot.MinX + lot.MaxX) / 2, (lot.MinZ + lot.MaxZ) / 2);
        Assert.Equal(home.ResidencePlaceId, Assert.Single(changes));
        Hill((there.MinX + there.MaxX) / 2, (there.MinZ + there.MaxZ) / 2);
        Assert.Equal(new[] { home.ResidencePlaceId, next.ResidencePlaceId }.Order(), changes.Order());
        Hill((lot.MinX + lot.MaxX) / 2, (lot.MinZ + lot.MaxZ) / 2);
        Assert.Equal(new[] { home.ResidencePlaceId, next.ResidencePlaceId }.Order(), changes.Order());
    }

    [Fact]
    public void ANewGameGivesEveryHouseholdAnEditableHomeAndOlderSavesKeepTheirOwn()
    {
        var original = Worlds.CreateLane(11);
        var saved = SaveFormat.SaveWorld(original);
        var w = NewGames.Begin(11, "ash");
        foreach (var h in w.Households)
        {
            var m = w.Buildings[h.HomeChunkId];
            var things = w.Objects.Where(o => o.ChunkId == h.HomeChunkId && o.Unreachable != true).ToList();
            Assert.True(BuildLife.OriginalShell(m, true).Walls, h.Id);
            Assert.Contains(m.Furniture, p => p.Catalog?.Contains("mirror") == true);
            Assert.Contains(m.Furniture, p => p.Catalog == "home/curtains" && Swatches.Has(p.Finish));
            Assert.All(m.Furniture.Where(p => p.Kind == "bed"), p => Assert.True(Swatches.Has(p.Finish)));
            Assert.True(m.Walls.Select(p => p.Interior).Distinct().Count() >= 2);
            var toilet = m.Furniture.Single(p => BuildLife.FixtureOfPiece(p) == "toilet");
            var bath = Rooms.DeriveRooms(m).Single(r => Geom.PointInPolygon(toilet.Position, r.Polygon));
            Assert.Contains(Rooms.RoomFinish(m, bath), new[] { "sea", "diamond", "checker", "slate", "terracotta" });
            Assert.Contains(m.FloorFinishes.Keys, key => m.FloorFinishes.Get(key) is "ash" or "parquet" or "walnut");
            Assert.Contains(m.Furniture, p => p.Catalog == "kitchen/sink");
            Assert.Contains(m.Furniture, p => p.Catalog?.Contains("stove") == true);
            Assert.True(things.Count(o => o.Kind == "bed") >= h.MemberIds.Count, h.Id);
            foreach (var fixture in new[] { "larder", "toilet", "table", "sink", "lamp", "counter" })
                Assert.True(things.Any(o => ObjectActions.FixtureOf(o) == fixture), h.Id + " needs " + fixture);
            foreach (var screen in things.Where(o => o.Kind is "television" or "stereo"))
                Assert.True(things.Any(o => ObjectActions.FixtureOf(o) is "seat" or "lounge" &&
                    ObjectActions.SeatFaces(o, screen) && Math.Sqrt(Math.Pow(o.X - screen.X, 2) + Math.Pow(o.Z - screen.Z, 2)) <= 2.5),
                    screen.Id);
        }
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        BuildLife.PublishHousehold(copy);
        foreach (var h in w.Households)
        {
            var m = w.Buildings[h.HomeChunkId];
            SameFinishes(m, copy.Buildings[h.HomeChunkId]);
        }
        var old = SaveFormat.LoadWorld(saved);
        BuildLife.PublishHousehold(old);
        Assert.Equal(original.Buildings.Keys, old.Buildings.Keys);
        Assert.DoesNotContain(old.Objects, o => o.Id.Contains("stove"));
    }

    static void SameFinishes(HouseholdModel before, HouseholdModel after)
    {
        Assert.Equal(before.Furniture.Select(p => (p.Id, p.Finish)), after.Furniture.Select(p => (p.Id, p.Finish)));
        Assert.Equal(before.Walls.Select(p => (p.Id, p.Interior)), after.Walls.Select(p => (p.Id, p.Interior)));
        Assert.Equal(before.FloorFinishes.Keys.Select(k => (k, before.FloorFinishes.Get(k))),
            after.FloorFinishes.Keys.Select(k => (k, after.FloorFinishes.Get(k))));
    }

    [Fact]
    public void WalkingToWorkFromEachBedTakesNoLongerThanInTheOriginalLane()
    {
        // Start early with the same wake-up point on the clock, clear of other residents.
        // Only the starting bed and the route out of each house should change.
        static double Travel(string id, bool furnished)
        {
            BuildLife.ResetPublished();
            Occupy.SetWalkField(null);
            var w = furnished ? Worlds.CreateFurnishedLane(701) : Worlds.CreateLane(701);
            BuildLife.PublishHousehold(w);
            var a = w.Agents.Single(a => a.Id == id);
            HomeHousing.SwitchHousehold(w, a.HouseholdId!);
            // Relocating neighbours isn't enough: they walk back across the commute.
            w.Agents.RemoveAll(other => other != a);
            a.Role = "player";
            Actions.CancelAction(w, a);
            Autonomy.Set(w, a, "off");
            w.Clock.Day = 3;
            w.Clock.Minute = 120;
            w.Clock.TimeScale = 9;
            var beds = w.Objects.Where(o => o.ChunkId == a.HomeChunkId && o.Kind == "bed");
            var bed = id is "jonah" or "ren" ? beds.Last() : beds.First();
            (a.X, a.Z, a.Story) = (bed.UseX, bed.UseZ, bed.Story ?? 0);
            var site = Workplaces.WorkSiteById(Jobs.JobFor(id)!.WorkplaceId)!;
            Actions.AttendWork(w, a, site.Id, "follow");
            for (var i = 0; i < 1500 && !Commute.AtWorkplace(a, site); i++) SimLoop.Simulate(w, .05);
            Assert.True(Commute.AtWorkplace(a, site), id);
            return w.Clock.Minute - 120;
        }

        foreach (var id in new[] { "mira", "jonah", "ren", "adele", "soren", "nia", "maren", "tess", "hugo" })
        {
            var before = Travel(id, false);
            var after = Travel(id, true);
            // (A cab comes every so often: a bed turned to have its head to a wall is a step further from the door, and may cost one.)
            Assert.True(after <= before + 5, $"{id} took {after:F1} minutes, was {before:F1}");
        }
    }

    [Fact]
    public void EveryStartingPieceCanBePlacedByBuildMode()
    {
        var w = Worlds.CreateFurnishedLane(11);
        var errors = new List<string>();
        foreach (var model in w.Buildings.Values)
        foreach (var piece in model.Furniture)
        {
            var edit = Revise.TryMoveFurniture(model, piece.Id, piece.Position);
            if (!edit.Ok) errors.Add($"{model.ResidencePlaceId} {edit.Issues[0].Message}");
        }
        Assert.True(errors.Count == 0, string.Join(" | ", errors));
    }

    [Fact]
    public void EveryWorkplaceCanReachEachGroundFloorEssential()
    {
        var w = Worlds.CreateFurnishedLane(7001);
        CheckRoutes(w);
    }

    static void CheckRoutes(World w, string? house = null)
    {
        var failures = new List<string>();
        foreach (var obj in w.Objects.Where(o => (house == null || o.ChunkId == house) && w.Buildings.ContainsKey(o.ChunkId) && (o.Story ?? 0) == 0 &&
            ObjectActions.FixtureOf(o) is "bed" or "larder" or "cupboard" or "table" or "counter" or "toilet" or "sink" or "shower" or "tub"))
        {
            if (obj.Unreachable == true) failures.Add(obj.Id + " nowhere to stand");
            foreach (var site in Workplaces.WORK_SITES)
                if (Grid.FindPath(site.UseX, site.UseZ, obj.UseX, obj.UseZ, lived: true) == null)
                    failures.Add(site.Id + " to " + obj.Id);
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures: {string.Join(", ", failures.Distinct())}");
    }

    [Theory]
    [InlineData("ash")]
    [InlineData("birch")]
    [InlineData("cedar")]
    [InlineData("maple")]
    [InlineData("willow")]
    [InlineData("moss")]
    [InlineData("orchard")]
    public void ARealWalkerUsesTheKitchenBathAndBeds(string id)
    {
        var w = NewGames.Begin(11, id);
        WalkRooms(w);
        const string cottage = "alder-house";
        string lot = w.Households.Single(h => h.Id == id).HomeChunkId;
        var model = BuildLife.OpenHome(w, lot).Value;
        var repaint = Revise.TrySetInterior(model, model.Walls.First().Id, "plum").Value;
        var cover = Revise.TrySetPieceFinish(repaint, model.Furniture.First(p => p.Kind == "bed").Id, "berry").Value;
        var initial = Hearth.Core.Building.Validate.TrySetFloor(cover, Rooms.DeriveRooms(model).First().Id, "painted").Value;
        BuildPlayTests.Commit(w, new BuildingSession("lane", initial));
        BuildLife.RefundPurse(w, 3000);
        Assert.True(HomePlots.Buy(w, id, cottage).Ok);
        var session = new BuildingSession("lane", BuildLife.OpenHome(w, cottage).Value);
        Assert.True(Play.ApplyEdit(session, StarterHome.Build(session.Model), BuildLife.PursePort(w)).Ok);
        BuildPlayTests.Commit(w, session);
        var away = HomeHousing.MoveHome(w, id, cottage);
        Assert.True(away.Ok, away.Reason);
        var back = HomeHousing.MoveHome(w, id, lot, sell: true);
        Assert.True(back.Ok, back.Reason);
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        BuildLife.PublishHousehold(copy);
        SameFinishes(initial, copy.Buildings[lot]);
        Assert.Contains(copy.Objects, o => o.ChunkId == lot && o.Servings > 0 && ObjectActions.FixtureOf(o) is "cupboard" or "larder");
        CheckRoutes(copy, lot);
        WalkRooms(copy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CookingAndWashingKeepTheirRecipeAndUseTheWorktopWhenAppliancesAreGone(bool remove)
    {
        var w = NewGames.Begin(91, "ash");
        var model = w.Buildings["ash-house"];
        if (remove)
        {
            model.Furniture.RemoveAll(p => p.Catalog is "kitchen/stove" or "kitchen/sink");
            w.BuildRevision++;
            BuildLife.PublishHousehold(w);
        }
        Life.Ensure(w);
        string Station(string catalog) => remove ? "ash-counter" : Builtins.SimId(model.Furniture.Single(p => p.Catalog == catalog), model);
        Agent Cook() => w.Agents.Single(a => a.Role == "player");
        var start = Households.DoorStep("ash-house")!.Value;
        foreach (var person in w.Agents)
        {
            Actions.CancelAction(w, person);
            Autonomy.Set(w, person, "off");
            (person.X, person.Z) = person == Cook() ? (start.X, start.Z) : (22, 3);
        }
        double? Stock() => w.Objects.Single(o => o.Id == "ash-fridge").Servings;
        var stock = Stock();
        Assert.True(Actions.QueueUse(w, Cook(), "ash-fridge", "cook-family").Ok);
        Assert.Equal(Station("kitchen/stove"), Cook().Action?.Next?.ObjectId);
        Assert.Equal(16, Cook().Action!.Next!.Hold);
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        BuildLife.PublishHousehold(w);
        for (var i = 0; i < 1600 && Stock() == stock; ++i) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Equal(stock - 2, Stock());
        Assert.Contains(w.Life!.Meals!, meal => meal.HouseholdId == "ash");
        Actions.CancelAction(w, Cook());
        Cook().Carried = new Carried { Kind = "dish", Dirty = true };
        Actions.BeginIntent(w, Cook(), new Intent { Type = "work", ObjectId = "ash-sink", OfferId = "wash" });
        var wash = Cook().Action;
        Assert.Equal(Station("kitchen/sink"), wash?.Next?.ObjectId ?? wash?.ObjectId);
        for (var i = 0; i < 1100 && Cook().Carried != null; ++i) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Null(Cook().Carried);
    }

    static void WalkRooms(World w)
    {
        var a = w.Agents.Single(a => a.Role == "player");
        var lot = a.HomeChunkId;
        var model = w.Buildings[lot];
        var objects = w.Objects.Where(o => o.ChunkId == lot).ToList();
        SimObject Find(string f) => objects.First(o => ObjectActions.FixtureOf(o) == f);
        string Piece(string stem) => Builtins.SimId(model.Furniture.Single(p => p.Catalog?.Contains(stem) == true), model);
        var step = Households.DoorStep(lot)!.Value;
        var errors = new List<string>();
        Autonomy.Set(w, a, "off");
        foreach (var other in w.Agents.Where(o => o != a && (o.HomeChunkId == lot || Hearth.Core.Sim.Layout.InsideClosedHouse(o.X, o.Z)?.Id == lot)))
        {
            Actions.CancelAction(w, other);
            Autonomy.Set(w, other, "off");
            (other.X, other.Z) = (22, 3);
        }
        void Walk(SimObject source, string? command = null, string? expect = null, bool fromDoor = true)
        {
            Actions.CancelAction(w, a);
            if (fromDoor) (a.X, a.Z, a.Story) = (step.X, step.Z, 0);
            var result = Actions.QueueUse(w, a, source.Id, command ?? ObjectActions.OffersFor(source).First().Id);
            bool Arrived() => Channels.ActivitiesOf(a).Any(t => t.Type == "use" && t.ObjectId == (expect ?? source.Id));
            for (var i = 0; result.Ok && i < 1100 && !Arrived(); i++) SimLoop.Simulate(w, Time.SUBSTEP);
            if (!Arrived()) errors.Add($"{expect ?? source.Id} {result.Reason} stopped at {a.X:F2},{a.Z:F2}/{a.Story}, target {source.UseX:F2},{source.UseZ:F2}");
        }
        Walk(Find("larder"));
        if (objects.Any(o => o.Kind == "cupboard")) Walk(Find("cupboard"));
        Walk(Find("larder"), "cook-quick", Piece("stove"));
        var counter = objects.First(o => ObjectActions.FixtureOf(o) == "counter" && o.Id != Piece("stove"));
        Walk(counter, "cook", Piece("stove"));
        Walk(Find("table"));
        a.Carried = new Carried { Kind = "dish", Dirty = true };
        Walk(Find("sink"), "wash", Piece("kitchen/sink"));
        a.Carried = null;
        Walk(Find("toilet"));
        foreach (var obj in objects.Where(o => o.Kind is "bed" or "sink" or "tub" or "shower")) Walk(obj);
        if (lot == "ash-house")
        {
            Walk(objects.First(o => o.Story == 1 && o.Kind == "desk"), "work");
            Walk(Find("larder"), fromDoor: false);
        }
        Assert.True(errors.Count == 0, string.Join(" | ", errors));
        Assert.Equal(0, Stranded.Recoveries(w));
    }
}
