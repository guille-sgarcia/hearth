using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using V = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HomeAccessTests : IDisposable
{
    public HomeAccessTests() => BuildLife.ResetPublished();
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static HouseholdModel Check(BuildingResult<HouseholdModel> result)
    {
        Assert.True(result.Ok, string.Join(", ", result.Issues.Select(x => x.Message)));
        return result.Value;
    }

    [Fact]
    public void WorkersCanWalkBackToAPaintedLaneHouse()
    {
        var failures = new List<string>();
        var w = Worlds.CreateLane(7001);
        foreach (var home in w.Households.ToList())
        {
            Assert.True(HomeHousing.SwitchHousehold(w, home.Id).Ok);
            var entry = Check(BuildLife.OpenHome(w));
            var painted = Check(Revise.TrySetInterior(entry, entry.Walls.First().Id, "reed"));
            Assert.Null(HomePlots.ExitRefusal(w, painted, entry));
            BuildPlayTests.Commit(w, new BuildingSession("lane", painted));
            var food = w.Objects.First(o => o.ChunkId == home.HomeChunkId &&
                o.Kind is "cupboard" or "fridge" && o.Unreachable != true);
            foreach (var site in Workplaces.WORK_SITES)
            {
                var path = Grid.FindPath(site.UseX, site.UseZ, food.UseX, food.UseZ, lived: true);
                if (path == null) failures.Add($"{site.Id} to {food.Id}");
                else Assert.Equal((food.UseX, food.UseZ), (path[^1].X, path[^1].Z));
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} routes missing: {string.Join(", ", failures.Take(6))}");
    }

    [Fact]
    public void DoneRejectsARoomAroundSoren()
    {
        var w = Worlds.CreateLane(7005);
        Assert.True(HomeHousing.SwitchHousehold(w, "cedar").Ok);
        var entry = Check(BuildLife.OpenHome(w));
        var room = Check(V.TryAddRoom(entry, "box", new(-27.25, 7.75), new(-25.25, 9.75)));
        var reason = HomePlots.ExitRefusal(w, room, entry);
        Assert.Contains("Soren", reason);
        Assert.Contains("way out", reason);
    }

    [Fact]
    public void MovingAWallMustLeaveAnExitForASleepingYoungVisitor()
    {
        var w = Worlds.CreateLane(7005);
        Assert.True(HomeHousing.SwitchHousehold(w, "cedar").Ok);
        var entry = Check(BuildLife.OpenHome(w));
        // Keep the existing beds clear of this new room.
        entry.Furniture.RemoveAll(p => BuildLife.FixtureOfPiece(p) == "bed");
        var soren = w.Agents.Single(a => a.Id == "soren");
        (soren.X, soren.Z) = (0, 0);
        var guest = w.Agents.First(a => a.HouseholdId != "cedar");
        (guest.X, guest.Z, guest.AgeYears) = (-26.25, 8.75, 3);
        Channels.Place(Channels.EnsureChannels(guest), new Hearth.Core.Sim.Action
            { Type = "use", Verb = "sleep", Clip = "sleep", Stage = "hold", Remaining = 90 });
        var room = Check(V.TryAddRoom(entry, "box", new(-27.25, 7.75), new(-25.25, 9.75)));
        var open = Check(Revise.TryMoveWallEnd(room, "box-west", "b", new(-27.25, 9)));
        Assert.Null(HomePlots.ExitRefusal(w, open, entry));
        var closed = Check(Revise.TryMoveWallEnd(open, "box-west", "b", new(-27.25, 7.75)));
        Assert.Contains(guest.Name, HomePlots.ExitRefusal(w, closed, open));
        var door = Check(V.TryAddOpening(closed, new Opening
            { Id = "exit", WallId = "box-west", Along = .4, Kind = "door", Width = 1.2, Height = 2.05 }));
        Assert.Null(HomePlots.ExitRefusal(w, door, open));
    }

    const string Lot = "alder-house";
    static World WithCottage(int seed, string owner = "ash")
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        BuildLife.PublishHousehold(w);
        Assert.True(HomeHousing.SwitchHousehold(w, owner).Ok);
        BuildLife.RefundPurse(w, 3000);
        Assert.True(HomePlots.Buy(w, owner, Lot).Ok);
        var session = new BuildingSession("lane", Check(BuildLife.OpenHome(w, Lot)));
        Assert.True(Play.ApplyEdit(session, StarterHome.Build(session.Model), BuildLife.PursePort(w)).Ok);
        BuildPlayTests.Commit(w, session);
        return w;
    }

    static bool FromOutside(World w, string lot, params string[] fixtures)
    {
        var step = Households.DoorStep(lot)!.Value;
        return w.Objects.Any(o => o.ChunkId == lot && o.Unreachable != true && fixtures.Contains(ObjectActions.FixtureOf(o)) &&
            (o.Story ?? 0) == 0 && Grid.FindPath(step.X, step.Z, o.UseX, o.UseZ, lived: true) != null);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(80)]
    public void UnloadingDoesNotBlockTheCottage(int count)
    {
        var w = WithCottage(11);
        var old = Check(BuildLife.OpenHome(w));
        string[] shelf = ["side-table", "nightstand", "floor-lamp", "seat", "bookshelf", "floor-plant", "framed-print", "dresser"];
        double paid = 0;
        for (int i = 0; i < count; i++)
        {
            var card = Catalog.ShelfEntry(shelf[i % (count == 80 ? 3 : shelf.Length)])!;
            old.Furniture.Add(new FurniturePiece { Id = $"mine{i}", Kind = card.Kind!, Catalog = card.Catalog,
                Footprint = card.Footprint!, Position = new(5 + i % 10, 4 + i / 10), Paid = card.Price });
            paid += card.Price;
        }
        w.Buildings[old.ResidencePlaceId] = old;
        double Cash() => w.Economy.Households.Single(h => h.Id == "ash").Marks;
        var before = Cash();
        var due = HomeHousing.Homes(w, "ash").Single(h => h.Lot == Lot).Due;
        var progress = new List<MoveProgress>();
        var move = HomeHousing.MoveHome(w, "ash", Lot, progress: progress.Add);
        Assert.True(move.Ok, move.Reason);
        Assert.Equal(new MoveProgress("Packing", 0, count), progress.First());
        Assert.Equal(new MoveProgress("Unpacking", count, count), progress.Last());
        Assert.Equal(Enumerable.Range(0, count), progress.Where(p => p.Stage == "Finding places").Select(p => p.Done));
        var kept = w.Buildings[Lot].Furniture.Where(p => p.Id.StartsWith("mine")).ToList();
        Assert.NotEmpty(kept);
        Assert.Equal(paid, kept.Sum(p => p.Paid ?? 0) + Cash() - before + due);
        if (kept.Count < count) Assert.Contains("Refunded", move.Detail);
        foreach (var fixture in new[] { "bed", "larder", "toilet" })
            Assert.True(FromOutside(w, Lot, fixture), $"{fixture} in {move.Detail}, check {HomePlots.Missing(w.Buildings[Lot])}, " +
                string.Join(", ", w.Objects.Where(o => o.ChunkId == Lot && ObjectActions.FixtureOf(o) == fixture).Select(o => $"{o.Id} {o.UseX},{o.UseZ} unreachable={o.Unreachable}")));
        WalkInside(w, Lot, new[] { "bed", "larder", "toilet" }.Select(f =>
            w.Objects.First(o => o.ChunkId == Lot && o.Unreachable != true && ObjectActions.FixtureOf(o) == f).Id).ToArray());
    }

    [Theory]
    [InlineData(9335)]
    [InlineData(9364)]
    public void ComingBackWithTheCottageFurnitureLeavesRoomToWalk(int seed)
    {
        var w = WithCottage(seed);
        var away = HomeHousing.MoveHome(w, "ash", Lot);
        Assert.True(away.Ok, away.Reason);
        var back = HomeHousing.MoveHome(w, "ash", "ash-house");
        Assert.True(back.Ok, back.Reason);
        WalkInside(w, "ash-house", "ash-bed", "ash-fridge", "ash-toilet");
    }

    [Fact]
    public void PassingTheStairsOnAnOrdinaryWalkCannotPutSomebodyInTheLoft()
    {
        var w = Worlds.CreateLane(8157);
        BuildLife.PublishHousehold(w);
        var a = w.Agents.Single(a => a.Id == "jonah");
        Actions.CancelAction(w, a);
        (a.X, a.Z, a.Story) = (15.28, 7.6, 0);
        Channels.Place(Channels.EnsureChannels(a), new Hearth.Core.Sim.Action
        {
            Type = "go", Waypoints = new() { new(15.28, 7.8, 0), new(15.28, 7.5, 0) },
            Next = Followup.Idle(),
        });
        Channels.Mirror(a);
        for (var i = 0; i < 20 && a.Action?.Type == "go"; i++)
        {
            Actions.ProgressAction(w, a, .05, .45);
            Assert.Equal(0, a.Story);
        }
    }

    [Fact]
    public void ABoxBehindTheDoorCannotCutOffAshHouse()
    {
        var w = Worlds.CreateLane(9271);
        var entry = Check(BuildLife.OpenHome(w));
        entry = Check(V.TryRemoveWall(entry, "kept-ash-house-10"));
        var hutch = Catalog.ShelfEntry("room-dining-hutch")!;
        entry = Check(V.TryAddFurniture(entry, new FurniturePiece
        {
            Id = "hutch", Kind = hutch.Kind!, Catalog = hutch.Catalog, Footprint = hutch.Footprint!,
            Position = new(11.40478030937015, 4.55521791500748), Rotation = Math.PI / 2, Paid = hutch.Price,
        }));
        Assert.Null(HomePlots.ExitRefusal(w, entry, entry));
        var room = Check(V.TryAddRoom(entry, "box", new(9, 5), new(11, 7)));
        // The half-metre grid can return a path through this gap, but the
        // walker cannot turn round the hutch and the head of the bed.
        Assert.NotNull(HomePlots.ExitRefusal(w, room, entry));
        BuildPlayTests.Commit(w, new BuildingSession("lane", entry));
        WalkInside(w, "ash-house", "ash-bed", "ash-fridge", "ash-toilet");
    }

    static void WalkInside(World w, string lot, params string[] ids)
    {
        var mira = w.Agents.Single(a => a.Id == "mira");
        var step = Households.DoorStep(lot)!.Value;
        Autonomy.Set(w, mira, "off");
        foreach (var id in ids)
        {
            Actions.CancelAction(w, mira);
            (mira.X, mira.Z, mira.Story) = (step.X, step.Z, 0);
            var fixture = w.Objects.Single(o => o.Id == id);
            var offer = ObjectActions.OffersFor(fixture).First();
            Assert.True(Actions.QueueUse(w, mira, id, offer.Id).Ok, id);
            bool Using() => Channels.ActivitiesOf(mira).Any(a => a.Type == "use" && a.ObjectId == id);
            for (var i = 0; i < 1200 && !Using(); i++) SimLoop.Simulate(w, Time.SUBSTEP);
            Assert.True(Using(), $"{id} from {mira.X}, {mira.Z}");
        }
        Assert.Equal(0, Stranded.Recoveries(w));
    }

    [Fact]
    public void TheClinicAndReadingRoomCanReachTheOriginalAshBathroom()
    {
        var w = Worlds.CreateLane(7);
        BuildLife.PublishHousehold(w);
        foreach (var id in new[] { "clinic", "reading-room" })
        foreach (var thing in new[] { "ash-toilet", "ash-tub" })
        {
            var site = Workplaces.WorkSiteById(id)!;
            var o = w.Objects.Single(o => o.Id == thing);
            Assert.True(Grid.FindPath(site.UseX, site.UseZ, o.UseX, o.UseZ, lived: true) != null, $"{id} to {thing}");
        }
    }

    [Fact]
    public void MovingAtQuarterToEightLeavesMiraWaitingAtWork()
    {
        var w = WithCottage(701);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        w.Clock.Minute = 465;
        var mira = w.Agents.Single(a => a.Id == "mira");
        var site = Commute.Today(w, mira)!.Site;
        Actions.CancelAction(w, mira);
        (mira.X, mira.Z) = (site.UseX, site.UseZ);
        mira.Needs = SimulateTests.N(90, 90, 90, 90);
        mira.Motives = Needs.StartingMotives(mira.Needs);
        mira.SocialCooldown = 120;
        mira.Life!.SelfDirected = true;
        Actions.BeginIntent(w, mira, Decisions.ChooseIntent(w, mira));
        Assert.Equal("linger", mira.Action?.Type);
        var position = (mira.X, mira.Z);
        Assert.True(HomeHousing.MoveHome(w, "ash", Lot).Ok);
        Assert.Equal(position, (mira.X, mira.Z));
        while (w.Clock.Minute < 482) SimLoop.Simulate(w, .05);
        Assert.Equal("shift", mira.Action?.Type);
    }

    [Theory]
    [InlineData("ash")]
    [InlineData("birch")]
    [InlineData("cedar")]
    [InlineData("maple")]
    [InlineData("moss")]
    [InlineData("willow")]
    [InlineData("orchard")]
    public void TheNextFamilyHasFoodEvenWhenTheFridgeWasSold(string leaving)
    {
        var w = WithCottage(11, leaving);
        var house = Check(BuildLife.OpenHome(w));
        var lot = house.ResidencePlaceId;
        // Replace every inherited food store with a paid one that leaves with its owner.
        for (int i = 0; i < house.Furniture.Count; i++)
        {
            var p = house.Furniture[i];
            if (BuildLife.FixtureOfPiece(p) is "larder" or "cupboard")
                house.Furniture[i] = p with { Id = "mine" + i, Builtin = null, Paid = 10 };
        }
        BuildPlayTests.Commit(w, new BuildingSession("lane", house));
        Assert.True(HomeHousing.MoveHome(w, leaving, Lot, sell: true).Ok);
        Assert.False(FromOutside(w, lot, "larder", "cupboard"));
        var incoming = leaving == "ash" ? "birch" : "ash";
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        BuildLife.PublishHousehold(copy);
        var newcomer = copy.Agents.First(a => a.HouseholdId == incoming);
        Assert.NotNull(Lodging.Settle(copy, newcomer, lot, false));
        Assert.True(FromOutside(copy, lot, "larder", "cupboard"));
        BuildLife.PublishHousehold(w);
        Assert.True(HomeHousing.SwitchHousehold(w, incoming).Ok);
        BuildLife.RefundPurse(w, 500);
        var move = HomeHousing.MoveHome(w, incoming, lot);
        Assert.True(move.Ok, move.Reason);
        Assert.True(FromOutside(w, lot, "larder", "cupboard"));
        Assert.Contains(w.Objects, o => o.ChunkId == lot && o.Servings > 0 &&
            ObjectActions.FixtureOf(o) is "larder" or "cupboard" && o.Unreachable != true);
    }

    [Fact]
    public void AQueuedSaveSeesTheWholeMoveWithoutAdvancingTheClock()
    {
        var w = WithCottage(11);
        using var sim = new SimThread(w);
        var minute = w.Clock.Minute;
        sim.PostPaused(current =>
        {
            Assert.True(HomeHousing.MoveHome(current, "ash", Lot).Ok);
            return current;
        });
        var saved = sim.Save();
        sim.Advance(3);
        Assert.Null(sim.TakeFault());
        var copy = SaveFormat.LoadWorld(saved.GetAwaiter().GetResult());
        Assert.Equal(minute, sim.Latest().Minute);
        Assert.Equal(Lot, copy.Households.Single(h => h.Id == "ash").HomeChunkId);
        Assert.All(copy.Agents.Where(a => a.HouseholdId == "ash"), a => Assert.Equal(Lot, a.HomeChunkId));
    }

    [Fact]
    public void NobodyCanLoseTheStairsWhileStandingInTheLoft()
    {
        var w = Worlds.CreateLane(9354);
        var mira = w.Agents.Single(a => a.Id == "mira");
        (mira.X, mira.Z, mira.Story) = (7.2, 10.8, 1);
        var entry = Check(BuildLife.OpenHome(w));
        var cut = Model.CloneModel(entry);
        cut.Stairs.Clear();
        Assert.NotNull(HomePlots.ExitRefusal(w, cut, entry));
        BuildPlayTests.Commit(w, new BuildingSession("lane", entry));
        Autonomy.Set(w, mira, "off");
        Actions.CancelAction(w, mira);
        var fridge = w.Objects.Single(o => o.Id == "ash-fridge");
        var food = ObjectActions.OffersFor(fridge).First();
        Assert.True(Actions.QueueUse(w, mira, fridge.Id, food.Id).Ok);
        bool Arrived() => Channels.ActivitiesOf(mira).Any(a => a.Type == "use" && a.ObjectId == fridge.Id);
        for (var i = 0; i < 1200 && !Arrived(); i++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.True(Arrived(), $"Still at {mira.X}, {mira.Z} on {mira.Story}");
        Assert.Equal(0, mira.Story);
        Assert.Equal(0, Stranded.Recoveries(w));
    }

    [Fact]
    public void AStrandedPersonInAnOldSaveGetsOutAfterRepeatedFailedWalks()
    {
        var w = Worlds.CreateLane(7005);
        Assert.True(HomeHousing.SwitchHousehold(w, "cedar").Ok);
        var entry = Check(BuildLife.OpenHome(w));
        var room = Check(V.TryAddRoom(entry, "box", new(-27.25, 7.75), new(-25.25, 9.75)));
        BuildPlayTests.Commit(w, new BuildingSession("lane", room));
        var soren = w.Agents.Single(a => a.Id == "soren");
        (soren.X, soren.Z) = (-26.25, 8.75);
        var step = Households.DoorStep("cedar-house")!.Value;
        bool Trapped() => Grid.FindPath(soren.X, soren.Z, step.X, step.Z, lived: true) == null;
        Assert.True(Trapped());
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(w) + 180;
        while (Life.Now(w) < end) SimLoop.Simulate(w, .05);
        Assert.False(Trapped());
        Assert.Equal(1, Stranded.Recoveries(w));
    }
}
