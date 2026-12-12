using System.Collections.Generic;
using System.Linq;
using Hearth.Core.CharacterMind;
using Hearth.Core.Js;
using static Hearth.Core.CharacterMind.Mind;

namespace Hearth.Core.Tests.CharacterMind;

/// <summary>character-mind/test/fixture.ts.</summary>
internal static class MindFixture
{
    public static CityMap AshRow()
    {
        var pairs = new[] { ("ash-door", "corner"), ("corner", "market-door"), ("market-door", "east"), ("east", "birch-door"), ("birch-door", "work-door") };
        var links = new List<WalkLink>();
        foreach (var (from, to) in pairs)
        {
            links.Add(new WalkLink { From = from, To = to });
            links.Add(new WalkLink { From = to, To = from });
        }
        return new CityMap
        {
            Places = new()
            {
                new() { Id = "house-ash", Name = "Ash house", Kind = "residence", X = 0, Z = 6, Radius = 2, GateNodeId = "ash-door" },
                new() { Id = "house-birch", Name = "Birch house", Kind = "residence", X = 40, Z = 6, Radius = 2, GateNodeId = "birch-door" },
                new() { Id = "market", Name = "Market", Kind = "shop", X = 20, Z = -16, Radius = 2, GateNodeId = "market-door" },
                new() { Id = "workshop", Name = "Workshop", Kind = "workplace", X = 40, Z = 18, Radius = 2, GateNodeId = "work-door" },
                new() { Id = "green", Name = "Green", Kind = "commons", X = -8, Z = -10, Radius = 2, GateNodeId = "corner" },
            },
            Walk = new()
            {
                new() { Id = "ash-door", X = 0, Z = 0 }, new() { Id = "corner", X = 0, Z = -10 }, new() { Id = "market-door", X = 20, Z = -10 },
                new() { Id = "east", X = 40, Z = -10 }, new() { Id = "birch-door", X = 40, Z = 0 }, new() { Id = "work-door", X = 40, Z = 12 },
            },
            Links = links,
        };
    }

    public static List<Affordance> DistrictActions() => new()
    {
        new() { Id = "work-shift", PlaceId = "workshop", Tags = new() { "work" }, DurationSeconds = 30, Effects = Needs(("purpose", 20), ("stamina", -5)), Access = "public" },
        new() { Id = "buy-meal", PlaceId = "market", Tags = new() { "meal" }, DurationSeconds = 10, Effects = Needs(("appetite", 55)), MarksCost = 8, Access = "public", Open = new OpenWindow(8 * HOUR_SIM_SECONDS, 18 * HOUR_SIM_SECONDS) },
        new() { Id = "sleep-ash", PlaceId = "house-ash", Tags = new() { "sleep" }, DurationSeconds = 20, Effects = Needs(("stamina", 60)), Access = "household", HouseholdPlaceId = "house-ash" },
        new() { Id = "sleep-birch", PlaceId = "house-birch", Tags = new() { "sleep" }, DurationSeconds = 20, Effects = Needs(("stamina", 60)), Access = "household", HouseholdPlaceId = "house-birch" },
        new() { Id = "stroll-green", PlaceId = "green", Tags = new() { "stroll" }, DurationSeconds = 10, Effects = Needs(("spark", 30), ("company", 10)), Access = "public" },
        new() { Id = "visit-birch", PlaceId = "house-birch", Tags = new() { "visit" }, DurationSeconds = 15, Effects = Needs(("company", 40)), Access = "public" },
    };

    public static ScheduleBlock WorkBlock() => new()
    {
        Id = "day-shift", PlaceId = "workshop", ActionTag = "work", StartSeconds = 9 * HOUR_SIM_SECONDS, EndSeconds = 17 * HOUR_SIM_SECONDS, Priority = 0.9, LeadSeconds = 30 * 60,
    };

    public static bool HasPoint(IEnumerable<CityPoint> points, double x, double z) => points.Any((p) => p.X == x && p.Z == z);

    public static List<Affordance> Only(params string[] ids) => DistrictActions().Where((a) => ids.Contains(a.Id)).ToList();

    public static OrderedMap<double> N(params (string, double)[] values) => Needs(values);

    // ---- JSON.stringify(decision), for the fixture comparison
    static string Q(string? s) => s == null ? "null" : Hearth.Core.Relationships.CityPersist.Quote(s);
    static string F(double n) => JsNumber.Format(n);

    public static string DecisionJson(Decision d)
    {
        var scores = string.Join(",", d.Scores.Select((s) =>
            $"{{\"actionId\":{Q(s.ActionId)},\"eligible\":{(s.Eligible ? "true" : "false")},\"score\":{F(s.Score)},\"needUtility\":{F(s.NeedUtility)}," +
            $"\"scheduleUtility\":{F(s.ScheduleUtility)},\"socialUtility\":{F(s.SocialUtility)},\"travelMeters\":{F(s.TravelMeters)},\"travelSeconds\":{F(s.TravelSeconds)}," +
            $"\"travelCost\":{F(s.TravelCost)},\"motiveNeed\":{Q(s.MotiveNeed)},\"blockId\":{Q(s.BlockId)},\"destinationId\":{Q(s.DestinationId)}" +
            (s.Reject != null ? $",\"reject\":{Q(s.Reject)}" : "") + "}"));
        return $"{{\"goal\":{WriteGoal(d.Goal)},\"actionId\":{Q(d.ActionId)},\"placeId\":{Q(d.PlaceId)},\"phase\":{Q(d.Phase)},\"route\":{WriteRoute(d.Route)},\"scores\":[{scores}]}}";
    }

    public static List<string> Trace(IEnumerable<MindEvent> events) =>
        events.Select((e) => $"{F(e.Second)} {e.Type} {e.ActionId ?? "null"} {e.PlaceId ?? "null"} {F(e.X)} {F(e.Z)}").ToList();
}
