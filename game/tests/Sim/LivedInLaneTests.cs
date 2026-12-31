using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>A new game on a lane of other people: each house somebody lives in has all that a day needs, for as many as they are, and is not its neighbour's twin.</summary>
[Collection("Walk field")]
public class LivedInLaneTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static World Fresh(double seed, HouseholdPlan? own = null) => NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = own }, 0.5);

    static HouseholdPlan Of(int people, string? house = null)
    {
        var plan = HouseholdPlan.Fresh(people) with { House = house };
        for (var i = 1; i < people; i++) plan = plan.Add(i, 20 + i);
        return plan;
    }

    /// <summary>Everything a house is to have, in reach of the door, and where build mode would let it stand.</summary>
    static void Complete(World w, Household home)
    {
        var m = w.Buildings[home.HomeChunkId];
        var things = w.Objects.Where((o) => o.ChunkId == home.HomeChunkId && o.Unreachable != true).ToList();
        int Has(params string[] fixtures) => things.Count((o) => fixtures.Contains(ObjectActions.FixtureOf(o)));
        var why = $"{home.HomeChunkId} of {home.MemberIds.Count}";
        Assert.True(Has("bed") >= home.MemberIds.Count, $"{why}: {Has("bed")} beds");
        foreach (var fixture in new[] { "larder", "sink", "toilet", "table", "lounge", "counter" }) Assert.True(Has(fixture) > 0, $"{why} has no {fixture}");
        Assert.True(Has("shower", "tub") > 0, $"{why} has nowhere to bathe");
        Assert.True(Has("seat", "bench") >= 2, $"{why} has {Has("seat", "bench")} chairs");
        Assert.Contains(m.Furniture, (p) => p.Catalog?.Contains("stove") == true);
        Assert.Equal(Family.InfantsAt(w, home.Id).Any(), Has("cot") > 0);
        foreach (var level in Rooms.StoriesOf(m))
            foreach (var room in Rooms.DeriveRooms(m, level))
                Assert.True(m.Furniture.Any((p) => (p.Story ?? 0) == level && BuildLife.FixtureOfPiece(p) == "lamp" && Geom.PointInPolygon(p.Position, room.Polygon)), $"{why}: a room without a lamp");
        // What there is to watch or to hear is in front of somebody sitting down.
        foreach (var screen in things.Where((o) => o.Kind is "television" or "stereo"))
            Assert.True(things.Any((o) => ObjectActions.FixtureOf(o) is "seat" or "lounge" && ObjectActions.SeatFaces(o, screen) && Math.Sqrt(Math.Pow(o.X - screen.X, 2) + Math.Pow(o.Z - screen.Z, 2)) <= 2.6), $"{why}: nobody can sit in front of {screen.Id}");
        // A few things that are nobody's need.
        Assert.True(m.Furniture.Count((p) => p.Catalog != null && (p.Catalog.Contains("picture") || p.Catalog.Contains("plant") || p.Catalog.Contains("books") || p.Catalog.Contains("rug") || p.Catalog.Contains("vase") || p.Catalog.Contains("photo"))) >= 3, $"{why} is bare");
        Assert.All(m.Furniture, (p) => Assert.Equal(0, p.Paid ?? 0));
        foreach (var piece in m.Furniture)
        {
            var edit = Revise.TryMoveFurniture(m, piece.Id, piece.Position);
            Assert.True(edit.Ok, $"{why}: {piece.Id} {(edit.Ok ? "" : edit.Issues[0].Message)}");
        }
        Assert.Equal(m.Furniture.Count, m.Furniture.Select((p) => p.Id).Distinct().Count());
        foreach (var obj in things.Where((o) => (o.Story ?? 0) == 0 && ObjectActions.FixtureOf(o) is "bed" or "larder" or "cupboard" or "table" or "counter" or "toilet" or "sink" or "shower" or "tub" or "cot"))
            Assert.True(Grid.FindPath(Workplaces.WORK_SITES[0].UseX, Workplaces.WORK_SITES[0].UseZ, obj.UseX, obj.UseZ, lived: true) != null, $"{why}: no way to {obj.Id}");
        Assert.DoesNotContain(w.Objects, (o) => o.ChunkId == home.HomeChunkId && o.Unreachable == true && ObjectActions.FixtureOf(o) is "bed" or "toilet" or "larder");
        foreach (var agent in w.Agents.Where((a) => a.HouseholdId == home.Id)) Assert.False(Grid.BodyBlocked(agent.X, agent.Z, 0.05, agent.Story ?? 0), $"{why}: {agent.Id} stands in something");
    }

    [Fact]
    public void EveryHouseSomebodyLivesInHasAllADayNeeds()
    {
        for (var seed = 1; seed <= 24; seed++)
        {
            var w = Fresh(seed);
            foreach (var home in w.Households) Complete(w, home);
            // The empty ones are as they were, and the marks nobody's but the house's own.
            foreach (var house in Lodging.HOUSES.Where((id) => w.Households.All((home) => home.HomeChunkId != id))) Assert.False(w.Buildings.ContainsKey(house));
            Assert.Empty(w.Town!.BedShort ?? new());
            Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x")), "x")));
        }
    }

    [Fact]
    public void AHouseholdOfOnesOwnHasABedForEachInWhicheverHouse()
    {
        foreach (var house in Lodging.HOUSES)
            for (var people = 1; people <= Math.Min(8, LaneInteriors.Sleeps(house)); people += people < 3 ? 1 : 2)
            {
                var w = Fresh(5, Of(people, house));
                var home = w.Households.Single((one) => one.HomeChunkId == house);
                Assert.Equal(people, home.MemberIds.Count);
                foreach (var one in w.Households) Complete(w, one);
            }
        // With nothing chosen they go where there is a bed for all.
        var eight = Fresh(5, Of(8));
        Complete(eight, eight.Households.Single((one) => one.MemberIds.Count == 8));
        // A little one too, with a cot, and room to walk round all of it.
        foreach (var house in Lodging.HOUSES)
        {
            var w = Fresh(6, Of(4, house).Add(9, 1).Relate(0, 4, "parent"));
            Assert.Single(w.Life!.Family!.Infants.Where((one) => one.HouseholdId == w.Households.Single((home) => home.HomeChunkId == house).Id));
            Complete(w, w.Households.Single((home) => home.HomeChunkId == house));
        }
    }

    [Fact]
    public void WhatTheMenuSaysOfBedsIsWhatThereIs()
    {
        foreach (var house in NewGames.Houses(NewGames.Lane(NewGames.FRESH, 5)))
        {
            Assert.True(house.Sleeps >= 7, $"{house.Id} {house.Sleeps}");
            var w = Fresh(5, Of(house.Sleeps, house.Id));
            Assert.True(w.Objects.Count((o) => o.ChunkId == house.Id && o.Unreachable != true && ObjectActions.FixtureOf(o) == "bed") >= house.Sleeps);
        }
    }

    [Fact]
    public void NoTwoHousesAreAlikeNorTheSameHouseOnTwoLanes()
    {
        string Colours(HouseholdModel m) => string.Join(",", m.Walls.Select((wall) => wall.Interior).Distinct().OrderBy((one) => one)) + "|" + string.Join(",", m.Furniture.Where((p) => p.Kind == "bed").Take(1).Select((p) => p.Finish)) + "|" + m.Furniture.First((p) => p.Catalog == "home/curtains").Finish;
        string Things(HouseholdModel m) => string.Join(",", m.Furniture.Select((p) => p.Catalog + p.Finish));
        var ash = new HashSet<string>();
        var pastimes = new HashSet<string>();
        for (var seed = 1; seed <= 12; seed++)
        {
            var w = Fresh(seed);
            var houses = w.Households.Select((home) => w.Buildings[home.HomeChunkId]).ToList();
            Assert.Equal(houses.Count, houses.Select(Colours).Distinct().Count());
            ash.Add(Things(w.Buildings["ash-house"]));
            foreach (var m in houses) pastimes.UnionWith(m.Furniture.Where((p) => p.Catalog is "home/easel" or "home/guitar" or "home/telescope" or "home/chess-table").Select((p) => p.Catalog!));
            // The same number is the same lane, to the last cushion.
            Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(Fresh(seed), "x")));
        }
        Assert.True(ash.Count >= 10, $"{ash.Count}");
        Assert.Equal(4, pastimes.Count);
    }

    [Fact]
    public void ItIsForNewGamesOnly()
    {
        var bare = Casts.CreateLane(4);
        var saved = SaveFormat.SaveWorld(bare, "x");
        var back = SaveFormat.LoadWorld(saved);
        SimLoop.Simulate(back, 5);
        Assert.DoesNotContain(back.Buildings.Keys, (id) => Lodging.HOUSES.Contains(id));
        // (And the classic lane's plans are what they were.)
        var classic = NewGames.Begin(new NewGame(NewGames.CLASSIC, NewGames.CLASSIC_SEED), 0.5);
        Assert.Contains(classic.Buildings["cedar-house"].Furniture, (p) => p.Builtin == "cedar-armchair");
        Assert.Contains(classic.Buildings["cedar-house"].Walls, (wall) => wall.Interior == "sage");
    }

    [Fact]
    public void TheyLiveInThemForThreeDays()
    {
        var w = Fresh(9, Of(5));
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var slept = new HashSet<string>();
        var until = Life.Now(w) + 3 * 1440;
        while (Life.Now(w) < until)
        {
            SimLoop.Simulate(w, 1);
            foreach (var agent in w.Agents) if (agent.Action is { Type: "use", Verb: "sleep", ObjectId: { } id } && w.Objects.Any((o) => o.Id == id && o.ChunkId == agent.HomeChunkId && ObjectActions.FixtureOf(o) == "bed")) slept.Add(agent.Id);
        }
        Assert.True(w.Agents.Count - slept.Count <= 1, $"never in a bed of their own house: {string.Join(", ", w.Agents.Select((a) => a.Id).Except(slept))}");
        Assert.All(w.Agents.Where((a) => a.Role != "player"), (a) => Assert.True(a.Needs.Hunger > 5, $"{a.Id} {a.Needs.Hunger}"));
    }
}
