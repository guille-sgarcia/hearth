using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class ErrandDailyTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    [Fact]
    public void ALongTripToAnOldFriendStartsWithSupper()
    {
        var w = Worlds.CreateLane(17);
        Life.Ensure(w);
        w.Clock.Minute = 18 * 60;
        var me = w.Agents.Single(a => a.Role == "player");
        var friend = w.Agents.Single(a => a.Id == "adele");
        var food = w.Objects.First(o => o.ChunkId == me.HomeChunkId && o.Kind == "fridge");
        (me.X, me.Z) = (food.UseX, food.UseZ);
        (friend.X, friend.Z) = (me.X + 65, me.Z);
        me.Needs = SimulateTests.N(55, 95, 31, 95);
        me.Motives = new Motives { Fun = 90, Hygiene = 90, Comfort = 90 };
        me.SocialCooldown = 0;
        Hearth.Core.Sim.Relationships.ShiftAffinity(w, me.Id, friend.Id, 100);
        Wants.Offer(w, me, "talk", friend.Id, "Catch up", true);
        foreach (var p in w.Agents) Actions.CancelAction(w, p);
        Assert.Equal("eat", Decisions.ChooseIntent(w, me).Type);
        me.Needs.Hunger = 95;
        Assert.Equal("seek", Decisions.ChooseIntent(w, me).Type);
    }

    [Fact]
    public void AReachableYardCannotServeAsTheFrontOfAnIndoorSink()
    {
        var w = Worlds.CreateLane(711);
        BuildLife.PublishHousehold(w);
        BuildLife.RefundPurse(w, 100);
        Assert.True(HomePlots.Buy(w, "ash", "alder-house").Ok);
        var m = BuildLife.OpenHome(w, "alder-house").Value;
        m = Validate.TryAddRoom(m, "main", new(38, -22), new(46, -14)).Value;
        m = Validate.TryAddOpening(m, new Opening { Id = "door", WallId = "main-north", Along = 3.4,
            Kind = "door", Width = 1.2, Height = 2.05 }).Value;
        var sink = Catalog.ShelfEntry("sink-good")!;
        m.Furniture.Add(new FurniturePiece { Id = "test-sink", Kind = sink.Kind!, Catalog = sink.Catalog,
            Footprint = sink.Footprint!, Position = new(42, -14 - sink.Footprint!.Depth / 2 - .09) });
        w.Building = m;
        w.BuildRevision++;
        BuildLife.PublishHousehold(w);
        var piece = w.Objects.Single(o => o.Id.EndsWith("test-sink", StringComparison.Ordinal));
        Assert.Equal("sink", ObjectActions.FixtureOf(piece));
        Assert.NotEqual(true, piece.Unreachable);
        Assert.True(piece.UseZ < -14, $"Washing from the yard at {piece.UseZ}");
    }

    [Fact]
    public void ALongStreetLegOnlyAsksANeighbourToStepAsideLocally()
    {
        var w = Worlds.CreateLane(713);
        Life.Ensure(w);
        var a = w.Agents.First(p => p.Id == "adele");
        var b = w.Agents.First(p => p.Id == "ren");
        foreach (var p in w.Agents) Actions.CancelAction(w, p);
        (a.X, a.Z, b.X, b.Z) = (10, -2, 11.2, -2);
        Channels.Place(Channels.EnsureChannels(a), new Hearth.Core.Sim.Action
            { Type = "go", Waypoints = new() { new(38, -2) }, Next = Followup.Idle(), Stuck = 0 });
        Channels.Mirror(a);
        for (int n = 0; n < 50 && b.Action == null; n++) Actions.ProgressAction(w, a, .05, .075);
        Assert.NotNull(b.Action);
        var spot = b.Action!.Waypoints![0];
        Assert.InRange(double.Hypot(spot.X - b.X, spot.Z - b.Z), .1, 2);
    }
}
