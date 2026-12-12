using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hearth.Core.CharacterMind;
using Hearth.Core.Js;
using Xunit;
using static Hearth.Core.CharacterMind.Mind;
using static Hearth.Core.Tests.CharacterMind.MindFixture;

namespace Hearth.Core.Tests.CharacterMind;

/// <summary>character-mind/test/pathing.test.ts: pathing across one city.</summary>
public class MindPathingTests
{
    static readonly CityPoint AshDoorstep = new(0, 6);

    [Fact]
    public void FollowsTheStreetAroundABlockInsteadOfCuttingThroughIt()
    {
        var city = CompileCity(AshRow());
        var route = FindRoute(city, AshDoorstep, "market")!;
        Assert.Equal(AshDoorstep, route.Points[0]);
        Assert.True(HasPoint(route.Points, 0, -10));
        Assert.True(HasPoint(route.Points, 20, -10));
        Assert.True(route.Meters > Distance(AshDoorstep, new CityPoint(20, -14)));
        Assert.True(Math.Abs(route.Meters - 40) < 1e-5);
        var market = city.Places["market"];
        Assert.True(IsInsidePlace(market, route.Points[^1]));
        Assert.False(IsInsidePlace(market, AshDoorstep));
    }

    [Fact]
    public void GivesTwoHomesDifferentRoutesToTheSamePublicShop()
    {
        var city = CompileCity(AshRow());
        var fromAsh = FindRoute(city, AshDoorstep, "market")!;
        var fromBirch = FindRoute(city, new CityPoint(40, 6), "market")!;
        Assert.True(HasPoint(fromAsh.Points, 0, 0));
        Assert.False(HasPoint(fromBirch.Points, 0, 0));
        Assert.True(HasPoint(fromBirch.Points, 40, -10));
        Assert.Equal("market", fromAsh.DestinationId);
        Assert.Equal("market", fromBirch.DestinationId);
    }

    [Fact]
    public void WalksFromOneResidenceToTheOtherAlongPublicStreets()
    {
        var city = CompileCity(AshRow());
        var route = FindRoute(city, AshDoorstep, "house-birch")!;
        Assert.True(HasPoint(route.Points, 0, -10));
        Assert.True(HasPoint(route.Points, 20, -10));
        Assert.True(HasPoint(route.Points, 40, 0));
        Assert.True(IsInsidePlace(city.Places["house-birch"], route.Points[^1]));
        Assert.True(IsInsidePlace(city.Places["house-ash"], AshDoorstep));
    }

    [Fact]
    public void StopsAtZeroLengthWhenThePersonIsAlreadyInsideThePlace()
    {
        var route = FindRoute(CompileCity(AshRow()), AshDoorstep, "house-ash")!;
        Assert.Equal(0, route.Meters);
        Assert.Empty(route.Segments);
    }

    [Fact]
    public void BreaksEqualLengthTiesByTheSmallerNodeSequence()
    {
        var map = new CityMap
        {
            Places = new() { new() { Id = "hall", Name = "Hall", Kind = "commons", X = 5, Z = 5, Radius = 1, GateNodeId = "t" } },
            Walk = new() { new() { Id = "s", X = 0, Z = 0 }, new() { Id = "a", X = 5, Z = 0 }, new() { Id = "b", X = 0, Z = 5 }, new() { Id = "t", X = 5, Z = 5 } },
            Links = new() { new() { From = "s", To = "a", Meters = 5 }, new() { From = "a", To = "t", Meters = 5 }, new() { From = "s", To = "b", Meters = 5 }, new() { From = "b", To = "t", Meters = 5 } },
        };
        var route = FindRoute(CompileCity(map), new CityPoint(0, 0), "hall")!;
        Assert.Equal(new double[] { 0, 5, 5 }, route.Points.Select((p) => p.X));
        Assert.Equal(new double[] { 0, 0, 5 }, route.Points.Select((p) => p.Z));
    }

    [Fact]
    public void HonorsAOneWayStreet()
    {
        var map = new CityMap
        {
            Places = new()
            {
                new() { Id = "west-house", Name = "West house", Kind = "residence", X = 0, Z = 3, Radius = 1, GateNodeId = "s" },
                new() { Id = "east-shop", Name = "East shop", Kind = "shop", X = 10, Z = 3, Radius = 1, GateNodeId = "t" },
            },
            Walk = new() { new() { Id = "s", X = 0, Z = 0 }, new() { Id = "a", X = 5, Z = 0 }, new() { Id = "t", X = 10, Z = 0 } },
            Links = new() { new() { From = "s", To = "a", Meters = 5 }, new() { From = "a", To = "t", Meters = 5 } },
        };
        var city = CompileCity(map);
        Assert.NotNull(FindRoute(city, new CityPoint(0, 3), "east-shop"));
        Assert.Null(FindRoute(city, new CityPoint(10, 3), "west-house"));
    }

    [Fact]
    public void CrossesTheOpenPlaneWhenADistrictHasNoStreetGraphYet()
    {
        var house = new CityPlace { Id = "cinder-lane-house", Name = "Ellison house on Cinder Lane", Kind = "residence", X = 0, Z = 0, Radius = 16 };
        var harbor = new CityPlace { Id = "harbor-desk", Name = "Harbor desk", Kind = "workplace", X = 240, Z = 60, Radius = 8 };
        var city = CompileCity(new CityMap
        {
            Places = new()
            {
                house, harbor,
                new() { Id = "press-room", Name = "Press room", Kind = "workplace", X = -180, Z = 90, Radius = 6 },
                new() { Id = "kiln-market", Name = "Kiln market", Kind = "shop", X = 48, Z = -36, Radius = 10 },
            },
        });
        var route = FindRoute(city, new CityPoint(0, 0), "harbor-desk")!;
        Assert.True(route.Meters > 200);
        Assert.True(Distance(new CityPoint(house.X, house.Z), new CityPoint(harbor.X, harbor.Z)) > house.Radius + harbor.Radius);
        Assert.True(IsInsidePlace(harbor, route.Points[^1]));
        Assert.False(IsInsidePlace(house, route.Points[^1]));
    }

    [Fact]
    public void InterpolatesAPositionAlongThePolyline()
    {
        var route = FindRoute(CompileCity(AshRow()), AshDoorstep, "market")!;
        Assert.Equal(new CityPoint(0, 3), PointAlong(route, 3));
    }

    [Fact]
    public void RejectsALotOrASecondSceneStuffedIntoTheCity()
    {
        // A typed CityMap has nowhere to put a `lot` key; the nearest stuffing a C# caller can do is a place
        // of a kind that is not on the one city plane, which the compiler refuses the same way.
        var map = AshRow();
        map.Places.Add(new CityPlace { Id = "lot", Name = "Lot", Kind = "lot", X = 0, Z = 0, Radius = 1 });
        Assert.Throws<MindInputError>(() => CompileCity(map));
        Assert.DoesNotContain(typeof(CityMap).GetMembers(), (m) => m.Name.Contains("Lot", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>character-mind/test/rooms.test.ts: room routes and visible lane life.</summary>
public class MindRoomsTests
{
    static readonly OrderedMap<double> QUIET = N(("appetite", 0), ("stamina", 0), ("relief", 0), ("freshness", 0), ("company", 0), ("spark", 0), ("comfort", 0), ("purpose", 0));

    static bool Near(CityPoint point, double x, double z, double slack = 1e-6) => Math.Abs(point.X - x) < slack && Math.Abs(point.Z - z) < slack;

    static bool HitsAnyWall(Route route) => route.Segments.Any((segment) => LANE_WALLS.Any((wall) => SegmentHitsWall(segment.From, segment.To, wall)));

    static (MindState State, Route Route) Arrive(LaneResident person)
    {
        var state = CreateMind(person.Id, person.HomePlaceId, person.X, person.Z, person.Needs);
        var ctx = new DecisionContext { City = LaneCity(), Actions = LaneActions(), Schedule = person.Schedule, DecayPerSecond = QUIET };
        Route? route = null;
        for (var step = 0; step < 180; step += 1)
        {
            var result = AdvanceMind(state, LANE_MORNING + step, 1, ctx);
            var choice = result.Events.FirstOrDefault((e) => e.Type == "choose");
            if (choice?.Decision?.Route is { Meters: > 0 } chosen) route = chosen;
            state = result.State;
            if (result.Events.Any((e) => e.Type == "arrive"))
                return (state, route ?? throw new InvalidOperationException($"{person.Id} arrived without a route"));
        }
        throw new InvalidOperationException($"{person.Id} did not reach a spot");
    }

    [Fact]
    public void RejectsADoorThatIsNotOnARoomWall()
    {
        var city = LaneCity();
        var (rooms, doors, spots) = city.Interiors!.Value;
        city.Interiors = (rooms, doors.Select((d) => d.Id == "ash-front" ? new Doorway { Id = d.Id, X = d.X, Z = 6, A = d.A, B = d.B } : d).ToList(), spots);
        Assert.Throws<MindInputError>(() => CompileCity(city));
    }

    [Fact]
    public void WalksThroughTheBedroomDoorInsteadOfThePartition()
    {
        var route = FindRoomRoute(CompileCity(LaneCity()), new CityPoint(6, 1), "ash-bed")!;
        Assert.Equal("ash-bed", route.SpotId);
        Assert.Contains(route.Points, (p) => Near(p, 5, 4));
        Assert.Contains(route.Points, (p) => Near(p, 2.5, 9));
        Assert.False(HitsAnyWall(route));
        Assert.Contains(LANE_WALLS, (wall) => SegmentHitsWall(new CityPoint(6, 6), new CityPoint(1.5, 12), wall));
    }

    [Fact]
    public void KeepsTheKitchenAndTheParlorOnTheirOwnFloors()
    {
        var city = CompileCity(LaneCity());
        Assert.Equal(new[] { "ash-kitchen" }, RoomsAt(city, new CityPoint(8, 12)));
        Assert.Equal(new[] { "ash-bedroom" }, RoomsAt(city, new CityPoint(1.5, 12)));
        Assert.Equal(new[] { "birch-parlor" }, RoomsAt(city, new CityPoint(27, 12)));
        var kitchen = FindRoomRoute(city, new CityPoint(3, 1.4), "ash-pantry")!;
        var parlor = FindRoomRoute(city, new CityPoint(12, 1), "birch-seat")!;
        Assert.Contains(kitchen.Points, (p) => Near(p, 7.5, 9));
        Assert.Contains(parlor.Points, (p) => Near(p, 29, 4));
        Assert.Contains(parlor.Points, (p) => Near(p, 29, 9));
        Assert.False(HitsAnyWall(kitchen));
        Assert.False(HitsAnyWall(parlor));
    }

    [Fact]
    public void SendsEachPersonThroughRoomsToSleepEatWorkOrAVisit()
    {
        var people = LaneResidents();
        var mira = Arrive(people[0]);
        var jonah = Arrive(people[1]);
        var ada = Arrive(people[2]);
        var bo = Arrive(people[3]);

        Assert.Equal("sleep", mira.State.ActionId);
        Assert.Equal("perform", mira.State.Phase);
        Assert.True(JsMath.Hypot(mira.State.X - 1.5, mira.State.Z - 12) < 0.05);
        Assert.True(mira.State.Z > 11);

        Assert.Equal("cook", jonah.State.ActionId);
        Assert.True(JsMath.Hypot(jonah.State.X - 8, jonah.State.Z - 12) < 0.05);
        Assert.Contains(jonah.Route.Points, (p) => Near(p, 7.5, 9));

        Assert.Equal("work-shift", ada.State.ActionId);
        Assert.True(JsMath.Hypot(ada.State.X - 4, ada.State.Z - -9) < 0.05);
        Assert.Contains(ada.Route.Points, (p) => Near(p, 4, -6));

        Assert.Equal("visit-birch", bo.State.ActionId);
        Assert.True(JsMath.Hypot(bo.State.X - 27, bo.State.Z - 12) < 0.05);
        Assert.Contains(bo.Route.Points, (p) => p.X >= 24 && p.Z >= 4 && p.Z <= 9);
        Assert.False(HitsAnyWall(bo.Route));

        var choice = Decide(CreateMind("ada", "house-ash", 4, -0.5), new DecisionContext { SimSecond = LANE_MORNING, City = LaneCity(), Actions = LaneActions(), Schedule = people[2].Schedule });
        Assert.Equal("work-shift", choice.ActionId);
        Assert.Equal("work-desk", choice.Route.SpotId);
    }
}

/// <summary>fixtures/character-mind.json: whole days, lane walks and ash-row decisions, compared to the TypeScript output exactly.</summary>
public class MindFixtureTests
{
    static readonly JsonElement Fixture = JsonDocument.Parse(File.ReadAllText(
        Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", "character-mind.json"))).RootElement;

    static void SameTrace(JsonElement want, IReadOnlyList<MindEvent> events, string label)
    {
        var lines = Trace(events);
        var moves = lines.Where((line, i) => events[i].Type != "choose" || events[i].ActionId != null).ToList();
        var wantMoves = want.GetProperty("moves").EnumerateArray().Select((e) => e.GetString()!).ToList();
        for (var i = 0; i < Math.Min(moves.Count, wantMoves.Count); i++)
            Assert.True(wantMoves[i] == moves[i], $"{label} move {i}: want {wantMoves[i]}, got {moves[i]}");
        Assert.Equal(wantMoves.Count, moves.Count);
        Assert.Equal(want.GetProperty("count").GetInt32(), lines.Count);
        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).ToLowerInvariant();
        Assert.Equal(want.GetProperty("sha256").GetString(), sha);
    }

    [Fact]
    public void WholeDaysOnTheLaneMatchTheTypeScriptTrace()
    {
        foreach (var day in Fixture.GetProperty("days").EnumerateArray())
        {
            var person = DayPeople().First((p) => p.Id == day.GetProperty("id").GetString());
            Assert.Equal(day.GetProperty("diary").GetString(), FormatDay(person, RunDay(person)));
            var result = AdvanceMind(CreateMind(person.Id, "house-ash", person.X, person.Z, N(("stamina", 42), ("appetite", 74), ("company", 72), ("purpose", 58), ("comfort", 64))),
                0, DAY_SIM_SECONDS, new DecisionContext
                {
                    City = LaneCity(), Actions = DayActions().Where((a) => person.Offered.Contains(a.Id)).ToList(), Schedule = person.Schedule, Personality = person.Personality,
                });
            SameTrace(day.GetProperty("events"), result.Events, person.Id);
            Assert.Equal(day.GetProperty("state").GetString(), SerializeMind(result.State));
        }
    }

    [Fact]
    public void LaneWalksMatchTheTypeScriptTrace()
    {
        foreach (var walk in Fixture.GetProperty("lane").EnumerateArray())
        {
            var person = LaneResidents().First((p) => p.Id == walk.GetProperty("id").GetString());
            var result = AdvanceMind(CreateMind(person.Id, person.HomePlaceId, person.X, person.Z, person.Needs), LANE_MORNING, 600,
                new DecisionContext { City = LaneCity(), Actions = LaneActions(), Schedule = person.Schedule });
            SameTrace(walk.GetProperty("events"), result.Events, person.Id);
            Assert.Equal(walk.GetProperty("state").GetString(), SerializeMind(result.State));
        }
    }

    [Fact]
    public void AshRowDecisionsMatchTheTypeScriptJson()
    {
        var cases = new Dictionary<string, (MindState State, double SimSecond, ScheduleBlock[] Schedule, double? Marks)>
        {
            ["ada-noon"] = (CreateMind("ada", "house-ash", 0, 6, N(("appetite", 10))), 12 * HOUR_SIM_SECONDS, Array.Empty<ScheduleBlock>(), null),
            ["ada-ten-work"] = (CreateMind("ada", "house-ash", 0, 6, N(("appetite", 90), ("stamina", 90), ("spark", 90), ("purpose", 70))), 10 * HOUR_SIM_SECONDS, new[] { WorkBlock() }, null),
            ["bo-ten"] = (CreateMind("bo", "house-birch", 40, 6, N(("spark", 20), ("purpose", 90))), 10 * HOUR_SIM_SECONDS, Array.Empty<ScheduleBlock>(), null),
            ["night-purse"] = (CreateMind("ada", "house-ash", 0, 0, N(("appetite", 5), ("stamina", 5))), 3 * HOUR_SIM_SECONDS, Array.Empty<ScheduleBlock>(), 4),
            ["day-purse"] = (CreateMind("ada", "house-ash", 0, 0, N(("appetite", 5), ("stamina", 5))), 12 * HOUR_SIM_SECONDS, Array.Empty<ScheduleBlock>(), 4),
            ["bo-late"] = (CreateMind("bo", "house-birch", 0, 0, N(("stamina", 5))), 23 * HOUR_SIM_SECONDS, Array.Empty<ScheduleBlock>(), null),
        };
        var seen = 0;
        foreach (var entry in Fixture.GetProperty("ash").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var c = cases[name];
            var ctx = new DecisionContext { SimSecond = c.SimSecond, City = AshRow(), Actions = DistrictActions(), Schedule = c.Schedule, WalkMetersPerSecond = 1, Marks = c.Marks };
            var want = entry.GetProperty("decision").GetString()!;
            var got = DecisionJson(Decide(c.State, ctx));
            Assert.True(want == got, $"{name}: {Hearth.Core.Tests.Sim.SaveTests.FirstDifference(want, got)}");
            var walked = AdvanceMind(c.State, c.SimSecond, 240, ctx);
            SameTrace(entry.GetProperty("events"), walked.Events, name);
            Assert.Equal(entry.GetProperty("state").GetString(), SerializeMind(walked.State));
            seen++;
        }
        Assert.Equal(cases.Count, seen);
    }
}
