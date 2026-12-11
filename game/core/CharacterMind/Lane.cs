using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.CharacterMind;

public sealed record LaneResident(string Id, string Name, string HomePlaceId, double X, double Z, string Color, OrderedMap<double> Needs, List<ScheduleBlock> Schedule);

public sealed record DayPerson(string Id, string Name, double X, double Z, Personality Personality, IReadOnlyList<string> Offered, IReadOnlyList<ScheduleBlock> Schedule);

public sealed record DayLeg(string ActionId, string RoomId, string PlaceId, double AtSecond, bool ThroughStreet, bool ThroughDoor, bool CrossesWall, Route Route);

/// <summary>character-mind/src/lane.ts and day.ts: one continuous lane and a full weekday on it.</summary>
public static partial class Mind
{
    public const double LANE_MORNING = 10 * HOUR_SIM_SECONDS;

    static IEnumerable<WalkLink> Link(string from, string to) => new[] { new WalkLink { From = from, To = to }, new WalkLink { From = to, To = from } };

    static CityPlace P(string id, string name, string kind, double x, double z, double radius, string? gate) =>
        new() { Id = id, Name = name, Kind = kind, X = x, Z = z, Radius = radius, GateNodeId = gate };

    static WalkNode W(string id, double x, double z) => new() { Id = id, X = x, Z = z };

    static FloorRoom Room(string id, string placeId, string name, double minX, double minZ, double maxX, double maxZ) =>
        new() { Id = id, PlaceId = placeId, Name = name, MinX = minX, MinZ = minZ, MaxX = maxX, MaxZ = maxZ };

    static Doorway Door(string id, double x, double z, string a, string b) => new() { Id = id, X = x, Z = z, A = a, B = b };

    static RoomSpot Spot(string id, string placeId, string roomId, string name, double x, double z) =>
        new() { Id = id, PlaceId = placeId, RoomId = roomId, Name = name, X = x, Z = z };

    public static CityMap LaneCity() => new()
    {
        Places = new()
        {
            P("house-ash", "Ash House", "residence", 5, 9, 8, "ash-curb"),
            P("house-birch", "Birch House", "residence", 29, 9, 8, "birch-curb"),
            P("workshop", "Lane Workshop", "workplace", 4, -9, 6, "work-curb"),
            P("market", "Lane Market", "shop", 20, -9, 6, "market-curb"),
        },
        Walk = new() { W("ash-curb", 5, 1), W("mid", 16, 1), W("birch-curb", 29, 1), W("work-curb", 4, -2), W("market-curb", 20, -2) },
        Links = Link("ash-curb", "mid").Concat(Link("mid", "birch-curb")).Concat(Link("ash-curb", "work-curb")).Concat(Link("mid", "market-curb")).ToList(),
        Interiors = (
            new List<FloorRoom>
            {
                Room("ash-hall", "house-ash", "Ash hall", 0, 4, 10, 9),
                Room("ash-bedroom", "house-ash", "Ash bedroom", 0, 9, 5, 14),
                Room("ash-kitchen", "house-ash", "Ash kitchen", 5, 9, 10, 14),
                Room("birch-hall", "house-birch", "Birch hall", 24, 4, 34, 9),
                Room("birch-parlor", "house-birch", "Birch parlor", 24, 9, 34, 14),
                Room("work-room", "workshop", "Workshop floor", 0, -12, 8, -6),
                Room("market-room", "market", "Market stall", 16, -12, 24, -6),
            },
            new List<Doorway>
            {
                Door("ash-front", 5, 4, "outside", "ash-hall"),
                Door("ash-bedroom-door", 2.5, 9, "ash-hall", "ash-bedroom"),
                Door("ash-kitchen-door", 7.5, 9, "ash-hall", "ash-kitchen"),
                Door("birch-front", 29, 4, "outside", "birch-hall"),
                Door("birch-parlor-door", 29, 9, "birch-hall", "birch-parlor"),
                Door("work-door", 4, -6, "outside", "work-room"),
                Door("market-door", 20, -6, "outside", "market-room"),
            },
            new List<RoomSpot>
            {
                Spot("ash-bed", "house-ash", "ash-bedroom", "Bed", 1.5, 12),
                Spot("ash-pantry", "house-ash", "ash-kitchen", "Pantry", 8, 12),
                Spot("birch-seat", "house-birch", "birch-parlor", "Parlor chair", 27, 12),
                Spot("work-desk", "workshop", "work-room", "Desk", 4, -9),
                Spot("market-counter", "market", "market-room", "Counter", 20, -9),
            }),
    };

    static SolidWall Wall(string axis, double at, double from, double to, params (double, double)[] gaps) => new(axis, at, from, to, gaps);

    public static readonly IReadOnlyList<SolidWall> LANE_WALLS = new[]
    {
        Wall("z", 4, 0, 10, (4.5, 5.5)), Wall("z", 14, 0, 10), Wall("x", 0, 4, 14), Wall("x", 10, 4, 14),
        Wall("z", 9, 0, 10, (2, 3), (7, 8)), Wall("x", 5, 9, 14),
        Wall("z", 4, 24, 34, (28.5, 29.5)), Wall("z", 14, 24, 34), Wall("x", 24, 4, 14), Wall("x", 34, 4, 14),
        Wall("z", 9, 24, 34, (28.5, 29.5)),
        Wall("z", -6, 0, 8, (3.5, 4.5)), Wall("z", -12, 0, 8), Wall("x", 0, -12, -6), Wall("x", 8, -12, -6),
        Wall("z", -6, 16, 24, (19.5, 20.5)), Wall("z", -12, 16, 24), Wall("x", 16, -12, -6), Wall("x", 24, -12, -6),
    };

    public static List<Affordance> LaneActions() => new()
    {
        new() { Id = "sleep", PlaceId = "house-ash", SpotId = "ash-bed", Tags = new() { "sleep" }, DurationSeconds = 90, Effects = Needs(("stamina", 35), ("comfort", 10)), Access = "household" },
        new() { Id = "cook", PlaceId = "house-ash", SpotId = "ash-pantry", Tags = new() { "meal" }, DurationSeconds = 70, Effects = Needs(("appetite", 45)), Access = "household" },
        new() { Id = "work-shift", PlaceId = "workshop", SpotId = "work-desk", Tags = new() { "work" }, DurationSeconds = 160, Effects = Needs(("purpose", 20), ("stamina", -4)) },
        new() { Id = "visit-birch", PlaceId = "house-birch", SpotId = "birch-seat", Tags = new() { "visit" }, DurationSeconds = 90, Effects = Needs(("company", 35)) },
    };

    public static ScheduleBlock LaneWorkBlock() => new()
    {
        Id = "desk-shift", PlaceId = "workshop", ActionTag = "work", StartSeconds = 9 * HOUR_SIM_SECONDS, EndSeconds = 17 * HOUR_SIM_SECONDS, Priority = 1.4,
    };

    public static List<LaneResident> LaneResidents() => new()
    {
        new("mira", "Mira", "house-ash", 6, 1, "#9c3b2e", Needs(("stamina", 10)), new()),
        new("jonah", "Jonah", "house-ash", 3, 1.4, "#2f5c49", Needs(("appetite", 10)), new()),
        new("ada", "Ada", "house-ash", 4, -0.5, "#244e7a", Needs(), new() { LaneWorkBlock() }),
        new("bo", "Bo", "house-ash", 12, 1, "#6b4c9a", Needs(("company", 10)), new()),
    };

    // ---- day.ts
    const double H = HOUR_SIM_SECONDS;
    const string HOME = "house-ash";

    static OpenWindow Hours(double start, double end) => new(start * H, end * H);

    static ScheduleBlock Block(string id, string placeId, string actionTag, double startHour, double endHour, double priority) =>
        new() { Id = id, PlaceId = placeId, ActionTag = actionTag, StartSeconds = startHour * H, EndSeconds = endHour * H, Priority = priority };

    /// <summary>Errands on spots the lane already has. Opening hours keep each one in its part of the day.</summary>
    public static List<Affordance> DayActions() => new()
    {
        new() { Id = "sleep", PlaceId = "house-ash", SpotId = "ash-bed", Tags = new() { "sleep" }, DurationSeconds = 90, Effects = Needs(("stamina", 35), ("comfort", 8)), Access = "household", Open = Hours(22, 7) },
        new() { Id = "cook", PlaceId = "house-ash", SpotId = "ash-pantry", Tags = new() { "meal" }, DurationSeconds = 40, Effects = Needs(("appetite", 45)), Access = "household", Open = Hours(7, 8.5) },
        new() { Id = "work-shift", PlaceId = "workshop", SpotId = "work-desk", Tags = new() { "work" }, DurationSeconds = 50, Effects = Needs(("purpose", 16), ("stamina", -6)), Open = Hours(9, 17) },
        new() { Id = "market-lunch", PlaceId = "market", SpotId = "market-counter", Tags = new() { "meal" }, DurationSeconds = 30, Effects = Needs(("appetite", 40), ("stamina", -2)), Open = Hours(12, 13) },
        new() { Id = "market-supper", PlaceId = "market", SpotId = "market-counter", Tags = new() { "meal" }, DurationSeconds = 30, Effects = Needs(("appetite", 40), ("stamina", -2)), Open = Hours(17.5, 19) },
        new() { Id = "visit-birch", PlaceId = "house-birch", SpotId = "birch-seat", Tags = new() { "visit" }, DurationSeconds = 40, Effects = Needs(("company", 30), ("stamina", -6)), Open = Hours(10, 20) },
    };

    public static List<DayPerson> DayPeople()
    {
        ScheduleBlock Breakfast(string id) => Block($"{id}-breakfast", HOME, "meal", 7, 8.5, 1.3);
        ScheduleBlock Sleep(string id) => Block($"{id}-sleep", HOME, "sleep", 22, 7, 1.6);
        ScheduleBlock Lunch(string id) => Block($"{id}-lunch", "market", "meal", 12, 13, 1.5);
        return new()
        {
            new("mira", "Mira", 2.2, 11.2, PersonalityFromTraits(diligence: 0.7, sociability: 0), new[] { "sleep", "cook", "work-shift", "market-lunch" },
                new[] { Sleep("mira"), Breakfast("mira"), Block("mira-morning", "workshop", "work", 9, 12, 1.4), Lunch("mira"), Block("mira-afternoon", "workshop", "work", 13, 17, 1.4) }),
            new("jonah", "Jonah", 1.2, 11.5, PersonalityFromTraits(sociability: 0.35), new[] { "sleep", "cook", "market-lunch", "visit-birch" },
                new[] { Sleep("jonah"), Breakfast("jonah"), Lunch("jonah"), Block("jonah-visit", "house-birch", "visit", 15, 17, 1.4) }),
            new("ada", "Ada", 2.4, 12.4, PersonalityFromTraits(diligence: 0.85, sociability: 0.1), new[] { "sleep", "cook", "work-shift", "market-supper" },
                new[] { Sleep("ada"), Breakfast("ada"), Block("ada-morning", "workshop", "work", 9, 12, 1.5), Block("ada-afternoon", "workshop", "work", 13, 17, 1.5), Block("ada-supper", "market", "meal", 17.5, 19, 1.5) }),
            new("bo", "Bo", 1.6, 12.6, PersonalityFromTraits(sociability: 0.8), new[] { "sleep", "cook", "visit-birch", "market-lunch" },
                new[] { Sleep("bo"), Breakfast("bo"), Block("bo-visit", "house-birch", "visit", 10, 12, 1.5), Lunch("bo") }),
        };
    }

    static bool Near(IReadOnlyList<CityPoint> points, double x, double z, double slack = 0.6) =>
        points.Any((point) => Math.Abs(point.X - x) < slack && Math.Abs(point.Z - z) < slack);

    static (bool ThroughStreet, bool ThroughDoor, bool CrossesWall) DescribeRoute(Route route)
    {
        var city = LaneCity();
        var throughStreet = city.Walk.Any((node) => Near(route.Points, node.X, node.Z));
        var throughDoor = (city.Interiors?.Doors ?? new List<Doorway>()).Any((door) => Near(route.Points, door.X, door.Z));
        var crossesWall = route.Segments.Any((segment) => LANE_WALLS.Any((wall) => SegmentHitsWall(segment.From, segment.To, wall)));
        return (throughStreet, throughDoor, crossesWall);
    }

    static List<DayLeg> LegsFrom(IReadOnlyList<MindEvent> events)
    {
        var compiled = CompileCity(LaneCity());
        var legs = new List<DayLeg>();
        string? choiceAction = null;
        Route? choiceRoute = null;
        string? lastAction = null;

        void Push(MindEvent ev)
        {
            if (string.IsNullOrEmpty(choiceAction) || choiceRoute == null || choiceAction == lastAction)
            {
                choiceAction = null;
                return;
            }
            var rooms = RoomsAt(compiled, new CityPoint(ev.X, ev.Z));
            var info = DescribeRoute(choiceRoute);
            legs.Add(new DayLeg(choiceAction, rooms.Count > 0 ? rooms[0] : "outside", ev.PlaceId ?? choiceRoute.DestinationId ?? "outside", ev.Second,
                info.ThroughStreet, info.ThroughDoor, info.CrossesWall, choiceRoute));
            lastAction = choiceAction;
            choiceAction = null;
        }

        foreach (var ev in events)
        {
            if (ev.Type == "choose")
            {
                choiceAction = ev.Decision?.ActionId;
                choiceRoute = ev.Decision?.Route;
                continue;
            }
            if (ev.Type == "arrive") Push(ev);
            else if (ev.Type == "complete" && !string.IsNullOrEmpty(choiceAction)) Push(ev);
        }
        return legs;
    }

    /// <summary>Advance one person from midnight through the following night.</summary>
    public static List<DayLeg> RunDay(DayPerson person)
    {
        var actions = DayActions().Where((action) => person.Offered.Contains(action.Id)).ToList();
        var mind = CreateMind(person.Id, HOME, person.X, person.Z,
            Needs(("stamina", 42), ("appetite", 74), ("company", 72), ("purpose", 58), ("comfort", 64)));
        var result = AdvanceMind(mind, 0, DAY_SIM_SECONDS, new DecisionContext
        {
            City = LaneCity(), Actions = actions, Schedule = person.Schedule, Personality = person.Personality,
        });
        return LegsFrom(result.Events);
    }

    public static string FormatDay(DayPerson person, IReadOnlyList<DayLeg> legs) => string.Join("\n", legs.Select((leg) =>
    {
        var tod = leg.AtSecond % DAY_SIM_SECONDS;
        var hour = Math.Floor(tod / H);
        var minute = Math.Floor((tod % H) / 60);
        var clock = $"{JsNumber.Format(hour).PadLeft(2, '0')}:{JsNumber.Format(minute).PadLeft(2, '0')}";
        var street = leg.ThroughStreet ? " along the street" : "";
        var door = leg.ThroughDoor ? " through a door" : "";
        return $"{clock} {person.Name} {leg.ActionId} in {leg.RoomId}{street}{door}";
    }));
}
