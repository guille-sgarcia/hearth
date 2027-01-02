using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class FurnishedHomeTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    [Theory]
    [InlineData("ash")]
    [InlineData("birch")]
    [InlineData("cedar")]
    [InlineData("maple")]
    [InlineData("willow")]
    [InlineData("moss")]
    [InlineData("orchard")]
    public void WalkFromTheDoorToEveryStartingOffer(string household)
    {
        var w = NewGames.Begin(77, household);
        var person = w.Agents.Single(a => a.Role == "player");
        var step = Households.DoorStep(person.HomeChunkId)!.Value;
        foreach (var other in w.Agents)
        {
            Actions.CancelAction(w, other);
            Autonomy.Set(w, other, "off");
            (other.X, other.Z, other.Story) = (25, 0, 0);
        }

        var errors = new List<string>();
        var offers = w.Objects.Where(o => o.ChunkId == person.HomeChunkId)
            .SelectMany(o => ObjectActions.OffersFor(o).Concat(LiveOffers.For(w, person, o))
                .DistinctBy(action => action.Id).Select(action => (o, action))).ToList();
        Assert.NotEmpty(offers);
        foreach (var (obj, offer) in offers)
        {
            Actions.CancelAction(w, person);
            person.Queue = null;
            person.Carried = null;
            person.Needs.Hunger = person.Needs.Energy = person.Needs.Social = person.Needs.Purpose = 50;
            if (person.Motives != null) person.Motives.Fun = person.Motives.Hygiene = 50;
            if (obj.Servings != null) obj.Servings = 8;
            (person.X, person.Z, person.Story) = (step.X, step.Z, 0);
            var station = Kitchen.Station(w, person, obj, offer);
            var result = Actions.QueueUse(w, person, obj.Id, offer.Id);
            if (!result.Ok)
            {
                errors.Add($"{obj.Id}/{offer.Id} refused {result.Reason}");
                continue;
            }
            // (A light on the ceiling has its switch on the wall, and changes at once; any other is walked to like the rest, and changes under their hand.)
            if (offer.Light.HasValue && ObjectActions.Overhead(obj))
            {
                // (By its id: whoever has moved in meanwhile was given a bed, and the pieces of the houses were made anew.)
                Assert.Equal(offer.Light, w.Objects.Single(o => o.Id == obj.Id).Lit);
                continue;
            }
            bool Entered() => Channels.ActivitiesOf(person).Any(t => t.Type == "use" && t.ObjectId == station.Id && t.Clip == offer.Clip);
            for (int i = 0; i < 1800 && !Entered(); i++)
            {
                SimLoop.Simulate(w, Time.SUBSTEP);
                if (person.Action == null && !(person.Queue?.Count > 0)) break;
            }
            if (!Entered()) errors.Add($"{obj.Id}/{offer.Id} stopped at {person.X:F2},{person.Z:F2}");
            else if (offer.Light.HasValue)
            {
                if (obj.Lit == offer.Light) errors.Add($"{obj.Id}/{offer.Id} changed before the hand was there");
                for (int i = 0; i < 100 && obj.Lit != offer.Light; i++) SimLoop.Simulate(w, Time.SUBSTEP);
                if (obj.Lit != offer.Light) errors.Add($"{obj.Id}/{offer.Id} did not change");
            }
        }
        Assert.True(errors.Count == 0, string.Join(" | ", errors));
    }

    [Theory]
    [InlineData("cook-quick")]
    [InlineData("cook-meal")]
    [InlineData("cook-family")]
    public void EmptyFridgeRefusesBeforeWalkingToTheStove(string offer)
    {
        var w = NewGames.Begin(91, "ash");
        var person = w.Agents.Single(a => a.Role == "player");
        var fridge = w.Objects.Single(o => o.Id == "ash-fridge");
        fridge.Servings = 0;
        Actions.CancelAction(w, person);
        var outcome = Actions.QueueUse(w, person, fridge.Id, offer);
        Assert.False(outcome.Ok);
        Assert.Equal($"{fridge.Label} is empty", outcome.Reason);
        Assert.Null(person.Action);
        Assert.False(person.Queue?.Count > 0);
        Actions.BeginIntent(w, person, new Intent { Type = "work", ObjectId = fridge.Id, OfferId = offer });
        Assert.Null(person.Action);
    }

    [Fact]
    public void CeilingLightsSwitchEvenOverABed()
    {
        var w = NewGames.Begin(91, "ash");
        var person = w.Agents.Single(a => a.Role == "player");
        var lamps = w.Objects.Where(o => o.Id.EndsWith("room-decor-ceiling-light")).ToList();
        Assert.NotEmpty(lamps);
        foreach (var lamp in lamps)
        {
            Assert.False(lamp.Unreachable == true, lamp.Id);
            Assert.True(Actions.QueueUse(w, person, lamp.Id, "turn-off").Ok);
            Assert.False(lamp.Lit);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CounterOffersWashingOnlyWithADishAndUsesTheKitchenSinkIfPresent(bool hasSink)
    {
        var w = NewGames.Begin(91, "ash");
        var person = w.Agents.Single(a => a.Role == "player");
        var counter = w.Objects.Single(o => o.Id == "ash-counter");
        var home = w.Buildings["ash-house"];
        var sink = home.Furniture.Single(p => p.Catalog == "kitchen/sink");
        if (!hasSink)
        {
            home.Furniture.Remove(sink);
            w.BuildRevision++;
            BuildLife.PublishHousehold(w);
        }
        Actions.CancelAction(w, person);
        Assert.Null(LiveOffers.Find(w, person, counter, "wash-dishes"));
        person.Carried = new Carried { Kind = "dish", Dirty = true };
        Assert.True(Actions.QueueUse(w, person, counter.Id, "wash-dishes").Ok);
        Assert.Equal(hasSink ? Builtins.SimId(sink, home) : counter.Id, person.Action?.Next?.ObjectId ?? person.Action?.ObjectId);
        for (var i = 0; i < 1100 && person.Carried != null; i++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Null(person.Carried);
    }

    [Theory]
    [InlineData("cedar")]
    [InlineData("orchard")]
    public void MirrorAndBasinEachHaveAFreeQuarterMetreClick(string household)
    {
        var home = Worlds.CreateFurnishedLane(11).Buildings[household + "-house"];
        var mirror = home.Furniture.Single(p => p.Catalog == "bathroom/arched-mirror");
        var sink = home.Furniture.Single(p => p.Builtin == household + "-sink");
        foreach (var p in new[] { mirror, sink })
        {
            var points = from dx in Enumerable.Range(-3, 7)
                         from dz in Enumerable.Range(-3, 7)
                         select new Vec2((Math.Round(p.Position.X * 4) + dx) / 4, (Math.Round(p.Position.Z * 4) + dz) / 4);
            Assert.Contains(points, point => Edit.FurnitureAt(home, point, 0)?.Id == p.Id);
        }
    }

    [Fact]
    public void GroundFloorDeskLeavesTheStairCupboardClear()
    {
        var w = Worlds.CreateFurnishedLane(11);
        foreach (var (id, x, useX) in new[] { ("ash-desk", 14.55, 13.15), ("ash-desk-chair", 13.95, 13.30) })
        {
            var obj = w.Objects.Single(o => o.Id == id);
            Assert.Equal(x, obj.X, 4);
            Assert.Equal(5.95, obj.Z, 4);
            Assert.Equal(useX, obj.UseX, 4);
            Assert.Equal(5.95, obj.UseZ, 4);
        }
    }

    [Fact]
    public void ReadingViewsBetweenEditsReusesTheCollection()
    {
        var views = new BuildingViews<object>();
        var houses = Worlds.CreateFurnishedLane(11).Buildings.Values.ToList();
        views.Sync(houses, true, () => new object(), (_, _) => { }, _ => { });
        Assert.Same(views.Views, views.Views);
        Assert.Equal(houses.Count, views.Views.Count());
        views.Sync(Array.Empty<HouseholdModel>(), true, () => new object(), (_, _) => { }, _ => { });
        Assert.Empty(views.Views);
    }
}
