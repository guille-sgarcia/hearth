using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearth.Core.Js;
using Hearth.Core.Relationships;

namespace Hearth.Core.CharacterMind;

/// <summary>character-mind/src/schema.ts: the versioned mind save, strict on read, canonical on write.</summary>
public static partial class Mind
{
    static readonly string[] PHASES = { "idle", "travel", "perform" };
    static readonly string[] GOAL_KINDS = { "satisfy_need", "keep_schedule", "idle" };
    static readonly string[] MIND_KEYS =
    {
        "schemaVersion", "personId", "homePlaceId", "x", "z", "needs", "phase", "goal", "route", "metersAlong", "actionId",
        "secondsOnAction", "actionDuration", "pendingEffects", "pendingBlockId", "pendingPlaceId", "scheduleKeptAt", "commitment",
    };

    static bool IsRecord(JsonElement value) => value.ValueKind == JsonValueKind.Object;

    static string KindOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => JsNumber.Format(value.GetDouble()),
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        JsonValueKind.Undefined => "undefined",
        _ => "[object]",
    };

    static Dictionary<string, JsonElement> Fields(JsonElement value)
    {
        var fields = new Dictionary<string, JsonElement>();
        foreach (var property in value.EnumerateObject()) fields[property.Name] = property.Value;
        return fields;
    }

    static Dictionary<string, JsonElement> ExactKeys(JsonElement value, IReadOnlyList<string> keys, string label)
    {
        var fields = Fields(value);
        foreach (var key in fields.Keys)
            if (!keys.Contains(key)) throw new MindInputError($"{label} has unknown field \"{key}\"");
        foreach (var key in keys)
            if (!fields.ContainsKey(key)) throw new MindInputError($"{label} is missing \"{key}\"");
        return fields;
    }

    static double Finite(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.Number || !double.IsFinite(value.GetDouble())) throw new MindInputError($"{label} must be a finite number");
        return value.GetDouble();
    }

    static CityPoint ReadPoint(JsonElement value, string label)
    {
        if (!IsRecord(value)) throw new MindInputError($"{label} must be a point");
        var f = ExactKeys(value, new[] { "x", "z" }, label);
        return new CityPoint(Finite(f["x"], $"{label}.x"), Finite(f["z"], $"{label}.z"));
    }

    static string? StringOrNull(JsonElement value, string message)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.String) throw new MindInputError(message);
        return value.GetString();
    }

    static Route? ReadRoute(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (!IsRecord(value)) throw new MindInputError("route must be an object or null");
        var allowed = new[] { "destinationId", "segments", "meters", "points", "spotId" };
        var f = Fields(value);
        foreach (var key in f.Keys)
            if (!allowed.Contains(key)) throw new MindInputError($"route has unknown field \"{key}\"");
        foreach (var key in new[] { "destinationId", "segments", "meters", "points" })
            if (!f.ContainsKey(key)) throw new MindInputError($"route is missing \"{key}\"");
        var destinationId = StringOrNull(f["destinationId"], "route destination must be a string or null");
        string? spotId = null;
        if (f.TryGetValue("spotId", out var spot))
        {
            if (spot.ValueKind != JsonValueKind.Null && (spot.ValueKind != JsonValueKind.String || spot.GetString()!.Length == 0))
                throw new MindInputError("route spotId must be a string or null");
            spotId = spot.ValueKind == JsonValueKind.Null ? null : spot.GetString();
        }
        if (f["segments"].ValueKind != JsonValueKind.Array) throw new MindInputError("route segments must be an array");
        var segments = new List<RouteSegment>();
        var index = 0;
        foreach (var segment in f["segments"].EnumerateArray())
        {
            if (!IsRecord(segment)) throw new MindInputError($"route segment {index} must be an object");
            var s = ExactKeys(segment, new[] { "from", "to", "meters" }, $"route segment {index}");
            var meters = Finite(s["meters"], $"route segment {index} meters");
            if (meters < 0) throw new MindInputError($"route segment {index} meters cannot be negative");
            segments.Add(new RouteSegment { From = ReadPoint(s["from"], $"route segment {index} from"), To = ReadPoint(s["to"], $"route segment {index} to"), Meters = meters });
            index++;
        }
        var points = f["points"];
        var hasPoints = points.ValueKind == JsonValueKind.Array && points.GetArrayLength() > 0;
        var fallback = hasPoints ? ReadPoint(points[0], "route point") : new CityPoint(0, 0);
        var rebuilt = FinishRoute(destinationId, segments, fallback, spotId);
        if (segments.Count == 0 && hasPoints) return FinishRoute(rebuilt.DestinationId, new List<RouteSegment>(), ReadPoint(points[0], "route point"), spotId);
        return rebuilt;
    }

    static Goal? ReadGoal(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (!IsRecord(value)) throw new MindInputError("goal must be an object or null");
        var f = ExactKeys(value, new[] { "kind", "needId", "blockId", "placeId", "actionId", "phase" }, "goal");
        if (f["kind"].ValueKind != JsonValueKind.String || !GOAL_KINDS.Contains(f["kind"].GetString())) throw new MindInputError("goal kind is not recognized");
        if (f["phase"].ValueKind != JsonValueKind.String || !PHASES.Contains(f["phase"].GetString())) throw new MindInputError("goal phase is not recognized");
        if (f["needId"].ValueKind != JsonValueKind.Null && (f["needId"].ValueKind != JsonValueKind.String || !IsNeedId(f["needId"].GetString()!)))
            throw new MindInputError("goal need is not recognized");
        var ids = new Dictionary<string, string?>();
        foreach (var key in new[] { "blockId", "placeId", "actionId" }) ids[key] = StringOrNull(f[key], $"goal {key} must be a string or null");
        return new Goal(f["kind"].GetString()!, f["needId"].ValueKind == JsonValueKind.Null ? null : f["needId"].GetString(), ids["blockId"], ids["placeId"], ids["actionId"], f["phase"].GetString()!);
    }

    static OrderedMap<double> ReadNeeds(JsonElement value)
    {
        if (!IsRecord(value)) throw new MindInputError("needs must be an object");
        var f = ExactKeys(value, NEED_IDS, "needs");
        var needs = new OrderedMap<double>();
        foreach (var id in NEED_IDS)
        {
            var amount = Finite(f[id], $"needs.{id}");
            AssertNeedValue(amount, $"needs.{id}");
            needs[id] = amount;
        }
        return needs;
    }

    static OrderedMap<double>? ReadEffects(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (!IsRecord(value)) throw new MindInputError("pending effects must be an object or null");
        var effects = new OrderedMap<double>();
        foreach (var property in value.EnumerateObject())
        {
            if (!IsNeedId(property.Name)) throw new MindInputError($"pending effect has unknown need \"{property.Name}\"");
            effects[property.Name] = Finite(property.Value, $"pending effect {property.Name}");
        }
        return effects;
    }

    /// <summary>canonicalMind on a parsed save: every rule the TypeScript reader checks.</summary>
    public static MindState CanonicalMind(JsonElement value)
    {
        if (!IsRecord(value)) throw new MindInputError("mind save must be an object");
        var f = ExactKeys(value, MIND_KEYS, "mind");
        if (f["schemaVersion"].ValueKind != JsonValueKind.Number || f["schemaVersion"].GetDouble() != MIND_SCHEMA_VERSION)
            throw new MindInputError($"mind schema version {KindOf(f["schemaVersion"])} is not supported");
        if (f["personId"].ValueKind != JsonValueKind.String || f["personId"].GetString()!.Length == 0) throw new MindInputError("personId must be a non-empty string");
        if (f["homePlaceId"].ValueKind != JsonValueKind.String || f["homePlaceId"].GetString()!.Length == 0) throw new MindInputError("homePlaceId must be a non-empty string");
        if (f["phase"].ValueKind != JsonValueKind.String || !PHASES.Contains(f["phase"].GetString())) throw new MindInputError("phase is not recognized");
        if (!IsRecord(f["scheduleKeptAt"])) throw new MindInputError("scheduleKeptAt must be an object");
        var scheduleKeptAt = new OrderedMap<double>();
        foreach (var property in f["scheduleKeptAt"].EnumerateObject())
        {
            var at = property.Value;
            if (at.ValueKind != JsonValueKind.Number || !JsMath.IsSafeInteger(at.GetDouble()) || at.GetDouble() < 0)
                throw new MindInputError($"scheduleKeptAt.{property.Name} must be a non-negative integer sim second");
            scheduleKeptAt[property.Name] = at.GetDouble();
        }
        Commitment? commitment = null;
        if (f["commitment"].ValueKind != JsonValueKind.Null)
        {
            if (!IsRecord(f["commitment"])) throw new MindInputError("commitment must be an object or null");
            var c = ExactKeys(f["commitment"], new[] { "actionId" }, "commitment");
            commitment = new Commitment { ActionId = StringOrNull(c["actionId"], "commitment actionId must be a string or null") };
        }
        var strings = new Dictionary<string, string?>();
        foreach (var key in new[] { "actionId", "pendingBlockId", "pendingPlaceId" }) strings[key] = StringOrNull(f[key], $"{key} must be a string or null");
        var secondsOnAction = Finite(f["secondsOnAction"], "secondsOnAction");
        var actionDuration = Finite(f["actionDuration"], "actionDuration");
        var metersAlong = Finite(f["metersAlong"], "metersAlong");
        if (!JsMath.IsSafeInteger(secondsOnAction) || secondsOnAction < 0) throw new MindInputError("secondsOnAction must be a non-negative integer");
        if (!JsMath.IsSafeInteger(actionDuration) || actionDuration < 0) throw new MindInputError("actionDuration must be a non-negative integer");
        if (metersAlong < 0) throw new MindInputError("metersAlong cannot be negative");
        var phase = f["phase"].GetString()!;
        var route = ReadRoute(f["route"]);
        if (phase == "travel" && route == null) throw new MindInputError("travel requires a route");
        return new MindState
        {
            PersonId = f["personId"].GetString()!,
            HomePlaceId = f["homePlaceId"].GetString()!,
            X = Finite(f["x"], "x"),
            Z = Finite(f["z"], "z"),
            Needs = ReadNeeds(f["needs"]),
            Phase = phase,
            Goal = ReadGoal(f["goal"]),
            Route = route,
            MetersAlong = metersAlong,
            ActionId = strings["actionId"],
            SecondsOnAction = secondsOnAction,
            ActionDuration = actionDuration,
            PendingEffects = ReadEffects(f["pendingEffects"]),
            PendingBlockId = strings["pendingBlockId"],
            PendingPlaceId = strings["pendingPlaceId"],
            ScheduleKeptAt = scheduleKeptAt,
            Commitment = commitment,
        };
    }

    public static string SerializeMind(MindState state)
    {
        using var document = JsonDocument.Parse(WriteMind(state));
        return WriteMind(CanonicalMind(document.RootElement));
    }

    public static MindState ParseMind(string raw)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(raw);
        }
        catch (JsonException)
        {
            throw new MindInputError("mind save is not JSON");
        }
        using (document) return CanonicalMind(document.RootElement);
    }

    // ---- writing, JSON.stringify style (no whitespace)
    static string Q(string? s) => s == null ? "null" : CityPersist.Quote(s);
    static string N(double n) => JsNumber.Format(n);
    static string Pt(CityPoint p) => $"{{\"x\":{N(p.X)},\"z\":{N(p.Z)}}}";

    /// <summary>Object keys in JavaScript property order: array-index keys ascending, then the rest as inserted.</summary>
    static IEnumerable<KeyValuePair<string, double>> JsOrder(OrderedMap<double> map)
    {
        static bool IsIndex(string key) => key.Length > 0 && key.All(char.IsAsciiDigit) && (key == "0" || key[0] != '0') && key.Length < 11 && ulong.Parse(key, System.Globalization.CultureInfo.InvariantCulture) < 4294967295;
        return map.Where((kv) => IsIndex(kv.Key)).OrderBy((kv) => ulong.Parse(kv.Key, System.Globalization.CultureInfo.InvariantCulture)).Concat(map.Where((kv) => !IsIndex(kv.Key)));
    }

    static string Map(OrderedMap<double> map) => "{" + string.Join(",", JsOrder(map).Select((kv) => $"{Q(kv.Key)}:{N(kv.Value)}")) + "}";

    public static string WriteRoute(Route? route)
    {
        if (route == null) return "null";
        var segments = string.Join(",", route.Segments.Select((s) => $"{{\"from\":{Pt(s.From)},\"to\":{Pt(s.To)},\"meters\":{N(s.Meters)}}}"));
        return $"{{\"destinationId\":{Q(route.DestinationId)},\"spotId\":{Q(route.SpotId)},\"segments\":[{segments}],\"meters\":{N(route.Meters)},\"points\":[{string.Join(",", route.Points.Select(Pt))}]}}";
    }

    public static string WriteGoal(Goal? goal) => goal == null ? "null" :
        $"{{\"kind\":{Q(goal.Kind)},\"needId\":{Q(goal.NeedId)},\"blockId\":{Q(goal.BlockId)},\"placeId\":{Q(goal.PlaceId)},\"actionId\":{Q(goal.ActionId)},\"phase\":{Q(goal.Phase)}}}";

    static string WriteMind(MindState s)
    {
        var sb = new StringBuilder("{");
        sb.Append($"\"schemaVersion\":{N(s.SchemaVersion)},\"personId\":{Q(s.PersonId)},\"homePlaceId\":{Q(s.HomePlaceId)},\"x\":{N(s.X)},\"z\":{N(s.Z)}");
        sb.Append($",\"needs\":{Map(s.Needs)},\"phase\":{Q(s.Phase)},\"goal\":{WriteGoal(s.Goal)},\"route\":{WriteRoute(s.Route)}");
        sb.Append($",\"metersAlong\":{N(s.MetersAlong)},\"actionId\":{Q(s.ActionId)},\"secondsOnAction\":{N(s.SecondsOnAction)},\"actionDuration\":{N(s.ActionDuration)}");
        sb.Append($",\"pendingEffects\":{(s.PendingEffects == null ? "null" : Map(s.PendingEffects))},\"pendingBlockId\":{Q(s.PendingBlockId)},\"pendingPlaceId\":{Q(s.PendingPlaceId)}");
        sb.Append($",\"scheduleKeptAt\":{Map(s.ScheduleKeptAt)},\"commitment\":{(s.Commitment == null ? "null" : $"{{\"actionId\":{Q(s.Commitment.ActionId)}}}")}}}");
        return sb.ToString();
    }
}
