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
            Assert.Equal(m.Furniture.Select(p => p.Id), copy.Buildings[h.HomeChunkId].Furniture.Select(p => p.Id));
        }
        var old = SaveFormat.LoadWorld(saved);
        BuildLife.PublishHousehold(old);
        Assert.Equal(original.Buildings.Keys, old.Buildings.Keys);
        Assert.DoesNotContain(old.Objects, o => o.Id.Contains("stove"));
    }

    [Fact]
    public void EveryWorkplaceCanReachEachGroundFloorEssential()
    {
        var w = Worlds.CreateFurnishedLane(7001);
        var failures = new List<string>();
        foreach (var obj in w.Objects.Where(o => w.Buildings.ContainsKey(o.ChunkId) && (o.Story ?? 0) == 0 &&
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
        void Walk(SimObject source, string? command = null, string? expect = null)
        {
            Actions.CancelAction(w, a);
            (a.X, a.Z, a.Story) = (step.X, step.Z, 0);
            var result = Actions.QueueUse(w, a, source.Id, command ?? ObjectActions.OffersFor(source).First().Id);
            bool Arrived() => Channels.ActivitiesOf(a).Any(t => t.Type == "use" && t.ObjectId == (expect ?? source.Id));
            for (var i = 0; result.Ok && i < 1100 && !Arrived(); i++) SimLoop.Simulate(w, Time.SUBSTEP);
            if (!Arrived()) errors.Add($"{expect ?? source.Id} {result.Reason} stopped at {a.X:F2},{a.Z:F2}/{a.Story}, target {source.UseX:F2},{source.UseZ:F2}");
        }
        Walk(Find("larder"));
        if (objects.Any(o => o.Kind == "cupboard")) Walk(Find("cupboard"));
        Walk(Find("counter"), "cook", Piece("stove"));
        Walk(Find("table"));
        a.Carried = new Carried { Kind = "dish", Dirty = true };
        Walk(Find("sink"), "wash", Piece("kitchen/sink"));
        a.Carried = null;
        Walk(Find("toilet"));
        foreach (var obj in objects.Where(o => o.Kind is "bed" or "sink" or "tub" or "shower")) Walk(obj);
        Assert.True(errors.Count == 0, string.Join(" | ", errors));
        Assert.Equal(0, Stranded.Recoveries(w));
    }
}
