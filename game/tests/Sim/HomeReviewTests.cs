using System;
using System.IO;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using V = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class HomeReviewTests
{
    const string Alder = "alder-house";
    static double Marks(World w) => w.Economy.Households.Single(h => h.Id == "ash").Marks;
    static HouseholdModel Check(BuildingResult<HouseholdModel> r)
    {
        Assert.True(r.Ok, string.Join(", ", r.Issues.Select(i => i.Message)));
        return r.Value;
    }

    static void Apply(World w, BuildingSession session, HouseholdModel next)
    {
        Check(Play.ApplyEdit(session, Model.Ok(next), BuildLife.PursePort(w)));
        BuildPlayTests.Commit(w, session);
    }

    static World Cottage(string lot = Alder)
    {
        var w = Worlds.CreateLane(7);
        Assert.Equal(40, Marks(w));
        Assert.True(HomePlots.Buy(w, "ash", lot).Ok);
        var s = new BuildingSession("lane", Check(BuildLife.OpenHome(w, lot)));
        var empty = HomePlots.Check(s.Model);
        Assert.False(empty.Door || empty.Bed || empty.Food || empty.Toilet || empty.Wash);
        Apply(w, s, Check(StarterHome.Build(s.Model)));
        Assert.Equal(0, Marks(w));
        var ready = HomePlots.Check(s.Model);
        Assert.True(ready.Door && ready.Bed && ready.Food && ready.Toilet && ready.Wash, ready.Missing);
        Assert.Equal(40, ready.Total);
        Assert.True(HomeHousing.MoveHome(w, "ash", lot).Ok);
        return w;
    }

    [Fact]
    public void FurnishingKeepsTheOriginalBirchStreetFrontAndGlazingKeepsItsRoof()
    {
        var w = Worlds.CreateLane(7);
        HomeHousing.SwitchHousehold(w, "birch");
        var m = Check(BuildLife.OpenHome(w));
        m.FloorFinishes["room"] = "parquet";
        m.Walls[0].Paid = 5;
        Assert.Equal((true, true), BuildLife.OriginalShell(m, false));
        m.Openings[0].Style = "different";
        Assert.Equal((false, true), BuildLife.OriginalShell(m, false));
        m.Walls.RemoveAt(0);
        Assert.Equal((false, false), BuildLife.OriginalShell(m, false));
    }

    [Theory]
    [InlineData(Alder)]
    [InlineData("hazel-house")]
    public void StarterCostsTheInitialPurseAndTheLastExitIsProtected(string lot)
    {
        var w = Cottage(lot);
        var home = Check(BuildLife.OpenHome(w));
        Assert.Equal(2, Rooms.DeriveRooms(home).Count);
        Assert.Null(HomePlots.ExitRefusal(w, home));
        Assert.False(BuildLife.OutsideLot(home));
        var mira = w.Agents.First(a => a.Id == "mira");
        foreach (var fixture in new[] { "bed", "larder", "toilet", "sink" })
        {
            var obj = w.Objects.First(o => o.ChunkId == lot && ObjectActions.FixtureOf(o) == fixture);
            Assert.NotEqual(true, obj.Unreachable);
            Assert.True(Grid.FindPath(mira.X, mira.Z, obj.UseX, obj.UseZ) != null, fixture);
        }
        var sealedHome = Check(V.TryRemoveOpening(home, "entry"));
        Assert.Contains("door", HomePlots.ExitRefusal(w, sealedHome));
        var offer = HomeHousing.Homes(w, "ash").Single(o => o.Lot == "ash-house");
        Assert.Contains("Sale +", offer.Breakdown);
        Assert.Equal(offer.Fee - offer.Sale, offer.Due);
    }

    [Fact]
    public void SellingThenClearingCannotRefundTheSameWallsTwice()
    {
        var w = Cottage();
        BuildLife.RefundPurse(w, 400);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            var before = Marks(w);
            var value = HomeHousing.PriceOf(w, Alder);
            Assert.True(HomeHousing.SetTenure(w, "ash", "rent").Ok);
            var sold = Marks(w);
            w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
            Assert.Equal(value, HomeHousing.PriceOf(w, Alder));
            var session = new BuildingSession("lot", Check(BuildLife.OpenHome(w)));
            var cleared = session.Model;
            foreach (var wall in cleared.Walls.ToList()) cleared = Check(V.TryRemoveWall(cleared, wall.Id));
            foreach (var roof in cleared.Roofs.ToList()) cleared = Check(V.TryRemoveRoof(cleared, roof.Id));
            Apply(w, session, cleared);
            Assert.Equal(sold, Marks(w));
            Assert.True(HomeHousing.SetTenure(w, "ash", "own").Ok);
            var rebuilt = Check(V.TryAddRoom(cleared, "main", new(38.5,-21.5), new(45.5,-14.5)));
            foreach (var wall in rebuilt.Walls) wall.Paid = Cost.WallPrice(wall);
            Apply(w, session, Stories.CoverClosedRooms(rebuilt));
            Assert.True(Marks(w) < before);
        }
    }

    [Fact]
    public void MovingOutLeavesTheStructureWithNoSalvageForTheNextTenant()
    {
        var w = Cottage();
        BuildLife.RefundPurse(w, 30);
        var before = Marks(w);
        var quote = HomeHousing.Homes(w, "ash", sell: true).Single(o => o.Lot == "ash-house");
        Assert.True(HomeHousing.MoveHome(w, "ash", "ash-house", sell: true).Ok);
        Assert.Equal(before + quote.Sale + quote.Furniture - quote.Fee, Marks(w));
        Assert.Equal(0, Cost.ChargedTotal(w.Buildings[Alder]));
        Assert.Equal(28, HomeHousing.PriceOf(w, Alder));
        Assert.True(HomePlots.Buy(w, "ash", Alder).Ok);
        Assert.Equal(0, Cost.ChargedTotal(Check(BuildLife.OpenHome(w, Alder))));
    }

    [Fact]
    public void GreenAndForeignEditsMigrateOnceWithAnUntouchedDiskCopy()
    {
        var w = Worlds.CreateLane(7);
        w.Building = Check(V.TryAddRoom(w.Building, "hut", new(0,0), new(5,5)));
        var raw = SaveFormat.SaveWorld(w, typeScriptOnly: true);
        var dir = Directory.CreateTempSubdirectory("homes-");
        try
        {
            // (Put there as the game of that time did: without the check of its own that a save has now.)
            File.WriteAllText(Path.Combine(dir.FullName, "save.json"), raw);
            var loaded = AppSave.OpenSave(dir.FullName)!;
            Assert.Equal(4, Check(BuildLife.OpenHome(loaded, "cinder-green")).Walls.Count);
            AppSave.WriteSave(dir.FullName, SaveFormat.SaveWorld(loaded));
            AppSave.OpenSave(dir.FullName);
            Assert.Equal(raw, File.ReadAllText(Path.Combine(dir.FullName, "save.v2")));
        }
        finally { dir.Delete(true); }

        w.Building = BuildLife.AdoptStructure(Sample.CreateHousehold("old", "birch-house"), "birch-house");
        w.Building.Walls[0].Paid = 5;
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, typeScriptOnly: true));
        static double Birch(World world) => world.Economy.Households.Single(h => h.Id == "birch").Marks;
        Assert.Equal(Marks(w), Marks(copy));
        Assert.Equal(Birch(w) + 5, Birch(copy));
        Assert.Equal(0, Cost.ChargedTotal(copy.Building));
        Assert.Equal(Birch(copy), Birch(SaveFormat.LoadWorld(SaveFormat.SaveWorld(copy))));
    }

    [Fact]
    public void OldOverhangsCanBeRemovedOneAtATimeButNoNewEncroachmentIsAllowed()
    {
        var w = Worlds.CreateLane(7);
        var model = Check(BuildLife.OpenHome(w));
        foreach (var z in new[] { 5, 9 })
            model = Check(V.TryAddWall(model, new WallSegment { Id = $"far-{z}", A = new(18.5,z), B = new(21,z), Height = 2.4, Thickness = .22 }));
        var reduced = Check(V.TryRemoveWall(model, "far-5"));
        Assert.True(BuildLife.OutsideLot(reduced));
        Assert.False(BuildLife.OutsideLot(reduced, model));
        Assert.True(BuildLife.OutsideLot(model, reduced));
        Assert.True(HomePlots.Buy(w, "ash", Alder).Ok);
        var m = Check(BuildLife.OpenHome(w, Alder));
        var furniture = Check(V.TryAddFurniture(m, new FurniturePiece
        {
            Id = "bench", Kind = "prop", Catalog = "garden-bench", Position = new(47.9,-13), Rotation = .6, Footprint = new(2,1.2),
        }));
        Assert.True(BuildLife.OutsideLot(furniture, m));
        var fence = Revise.TryAddFence(m, new YardFence { Id = "f", A = new(24,-16), B = new(28,-16), Kind = "wood" }, _ => false);
        var path = Revise.TryAddPath(m, new YardPath { Id = "p", A = new(10,-16), B = new(14,-16), Width = .9 }, _ => false);
        Assert.True(BuildLife.OutsideLot(Check(fence), m));
        Assert.True(BuildLife.OutsideLot(Check(path), m));
    }

    [Fact]
    public void ADisbandedHouseholdCannotKeepOrOverrideAPlotClaim()
    {
        var w = Cottage();
        Assert.True(HomePlots.Buy(w, "birch", "hazel-house").Ok);
        foreach (var a in w.Agents.Where(a => a.HouseholdId == "birch").ToList()) Life.Relocate(w, a, "ash");
        Assert.False(w.PlotOwners.ContainsKey("hazel-house"));
        Assert.Contains(HomePlots.Offers(w, "ash"), p => p.Lot == "hazel-house");
        foreach (var a in w.Agents.Where(a => a.HouseholdId == "ash").ToList()) Life.Relocate(w, a, "maple");
        HomeHousing.SwitchHousehold(w, "maple");
        BuildLife.RefundPurse(w, 120);
        w.Buildings[Alder] = Check(V.TryRemoveFurniture(w.Buildings[Alder], "cold"));
        Assert.True(HomePlots.Buy(w, "maple", Alder).Ok);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        Assert.True(HomePlots.Owned(loaded, Alder, "maple"));
        Assert.DoesNotContain(loaded.Households, h => h.HomeChunkId == Alder);
    }

    [Fact]
    public void AFamilyOfFiveGetsABedWarningAndBringsItsBabysCot()
    {
        var w = Worlds.CreateLane(11);
        Life.Ensure(w);
        Family.Ensure(w);
        w.Life!.Family!.Infants.Add(new Infant { Id = "bab", Name = "Bab", HouseholdId = "ash" });
        Furnish.Cot(w, "ash");
        w.Building = Check(BuildLife.OpenHome(w));
        w.BuildRevision++;
        BuildLife.PublishHousehold(w);
        foreach (var id in new[] { "adele","ren","nia" }) Life.Relocate(w, w.Agents.First(a => a.Id == id), "ash");
        var offer = HomeHousing.Homes(w, "ash").Single(o => o.Lot == "maple-house");
        Assert.Equal("1 bed for 5", offer.BedLabel);
        Assert.Equal("2 beds for 5", (offer with { Beds = 2 }).BedLabel);
        Assert.True(HomeHousing.MoveHome(w, "ash", offer.Lot).Ok);
        Assert.Equal("maple-house", Care.CotOf(w, "ash")?.ChunkId);
        Assert.DoesNotContain(w.Buildings["ash-house"].Furniture, piece => BuildLife.FixtureOfPiece(piece) == "cot");
        Assert.DoesNotContain(w.Objects, o => o.Kind == "cot" && o.ChunkId == "ash-house");
        Assert.Equal(5, w.Objects.Count(o => o.ChunkId == offer.Lot && o.Kind == "bed" && o.Unreachable != true));
        HomeHousing.SwitchHousehold(w, "cedar");
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var day = w.Clock.Day;
        while (w.Clock.Day < day + 1) SimLoop.Simulate(w, 1);
        Assert.True(w.Life.Family.Infants[0].Fed > 0);
    }

    [Fact]
    public void AShiftAndDuePromiseSurviveWhileOldQueuesAndVisitsEndAndPartyMoves()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        Agent Get(string id) => w.Agents.First(a => a.Id == id);
        Life.Relocate(w, Get("nia"), "birch");
        var jonah = Get("jonah");
        var work = Workplaces.WORK_SITES.First();
        (jonah.X, jonah.Z) = (work.UseX, work.UseZ);
        jonah.Channels = null;
        jonah.Action = new() { Type = "shift", WorkplaceId = work.Id };
        var guest = Get("adele");
        (guest.X, guest.Z) = (10, 6);
        w.Visits.Add(new Visit { HostHouseholdId = "ash", GuestId = guest.Id });
        var mira = Get("mira");
        mira.Queue = Enumerable.Range(0, 8).Select(_ => new QueuedUse { ObjectId = "ash-bed", Verb = "sleep" }).ToList();
        var promise = new Promise { From = mira.Id, To = guest.Id, Due = Life.Now(w) };
        w.Life!.Promises.Add(promise);
        var party = new TownEvent { State = "on", HostId = mira.Id, Venue = "ash-house", Invited = new() { guest.Id } };
        w.Town!.Events.Add(party);
        Assert.True(HomeHousing.MoveHome(w, "ash", "maple-house").Ok);
        Assert.Equal((work.UseX, work.UseZ), (jonah.X, jonah.Z));
        Assert.Equal("shift", jonah.Action?.Type);
        Assert.Equal("maple-house", jonah.HomeChunkId);
        Assert.Empty(mira.Queue);
        Assert.DoesNotContain(w.Visits, v => v.GuestId == guest.Id);
        Assert.NotEqual("ash-house", Hearth.Core.Sim.Layout.InsideClosedHouse(guest.X, guest.Z)?.Id);
        Assert.Contains(promise, w.Life.Promises);
        Assert.Equal("maple-house", party.Venue);
        Assert.Equal("on", party.State);
    }
}
