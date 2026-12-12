using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.CharacterMind;

// character-mind/src: types.ts (the decision half), time.ts, needs.ts, personality.ts, schedule.ts,
// score.ts, decide.ts and advance.ts. Need maps are OrderedMap<double> keyed by need id; a partial
// map (effects, weights, rates) holds only the ids it sets, in the order they were set.

/// <summary>A solid wall span. Gaps are open intervals along the wall, doorways the walker may use.</summary>
public sealed record SolidWall(string Axis, double At, double From, double To, IReadOnlyList<(double, double)> Gaps);

public sealed record OpenWindow(double StartSeconds, double EndSeconds);

public sealed record ScheduleBlock
{
    public string Id { get; init; } = "";
    public string PlaceId { get; init; } = "";
    public string ActionTag { get; init; } = "";
    public double StartSeconds { get; init; }
    public double EndSeconds { get; init; }
    public List<double>? Days { get; init; }
    public double Priority { get; init; }
    public double? LeadSeconds { get; init; }
}

public sealed record Affordance
{
    public string Id { get; init; } = "";
    public string PlaceId { get; init; } = "";
    public List<string> Tags { get; init; } = new();
    public double DurationSeconds { get; init; }
    public OrderedMap<double> Effects { get; init; } = new();
    public double? MarksCost { get; init; }
    /// <summary>"public" or "household"; null is public.</summary>
    public string? Access { get; init; }
    public string? HouseholdPlaceId { get; init; }
    public OpenWindow? Open { get; init; }
    public string? SpotId { get; init; }
}

public sealed record Personality
{
    public OrderedMap<double>? NeedWeights { get; init; }
    public double? ScheduleWeight { get; init; }
    public double? Stickiness { get; init; }
    public double? CriticalThreshold { get; init; }
    public double? TravelWeight { get; init; }
    public double? NightOwl { get; init; }
}

public sealed record ResolvedPersonality(OrderedMap<double> NeedWeights, double ScheduleWeight, double Stickiness, double CriticalThreshold, double TravelWeight, double NightOwl);

public sealed record Goal(string Kind, string? NeedId, string? BlockId, string? PlaceId, string? ActionId, string Phase);

public sealed class ActionScore
{
    public string? ActionId;
    public bool Eligible;
    public string? Reject;
    public double Score, NeedUtility, ScheduleUtility, SocialUtility, TravelMeters, TravelSeconds, TravelCost;
    public string? MotiveNeed;
    public string? BlockId;
    public string? DestinationId;
}

public sealed class Decision
{
    public Goal Goal = null!;
    public string? ActionId;
    public string? PlaceId;
    public string Phase = "idle";
    public Route Route = null!;
    public List<ActionScore> Scores = new();
}

public sealed class Commitment
{
    public string? ActionId;
}

public sealed class MindState
{
    public double SchemaVersion = 1;
    public string PersonId = "";
    public string HomePlaceId = "";
    public double X, Z;
    public OrderedMap<double> Needs = new();
    public string Phase = "idle";
    public Goal? Goal;
    public Route? Route;
    public double MetersAlong;
    public string? ActionId;
    public double SecondsOnAction;
    public double ActionDuration;
    public OrderedMap<double>? PendingEffects;
    public string? PendingBlockId;
    public string? PendingPlaceId;
    public OrderedMap<double> ScheduleKeptAt = new();
    public Commitment? Commitment;

    public CityPoint P => new(X, Z);

    /// <summary>{ ...state } — a shallow copy, the way the tests override one field.</summary>
    public MindState With(Action<MindState> change)
    {
        var copy = (MindState)MemberwiseClone();
        change(copy);
        return copy;
    }
}

public sealed record DecisionContext
{
    public double SimSecond { get; init; }
    public CityMap City { get; init; } = new();
    public IReadOnlyList<Affordance> Actions { get; init; } = Array.Empty<Affordance>();
    public IReadOnlyList<ScheduleBlock> Schedule { get; init; } = Array.Empty<ScheduleBlock>();
    public Personality? Personality { get; init; }
    public double? Marks { get; init; }
    public IReadOnlyList<string>? SpendableActionIds { get; init; }
    public IReadOnlyDictionary<string, double>? SocialBias { get; init; }
    public OrderedMap<double>? DecayPerSecond { get; init; }
    public double? WalkMetersPerSecond { get; init; }
}

public sealed record MindEvent(double Second, string Type, double X, double Z, string? ActionId, string? PlaceId, Decision? Decision);

public sealed record AdvanceResult(MindState State, List<MindEvent> Events);

public sealed record WindowHit(double Start, double End, double Presence);

public static partial class Mind
{
    // ---- types.ts constants
    public static readonly string[] NEED_IDS = { "appetite", "stamina", "relief", "freshness", "company", "spark", "comfort", "purpose" };
    public const double MIND_SCHEMA_VERSION = 1;
    public const double DEFAULT_NEED = 80;
    public const double DEFAULT_WALK_METERS_PER_SECOND = 1.4;
    public const double DEFAULT_TRAVEL_WEIGHT = 0.004;
    public const double DEFAULT_CRITICAL = 15;
    public const double DEFAULT_STICKINESS = 0.05;
    public const double HOUR_SIM_SECONDS = 60 * 60;
    public const double DAY_SIM_SECONDS = 24 * HOUR_SIM_SECONDS;
    public const double WEEK_SIM_SECONDS = 7 * DAY_SIM_SECONDS;

    /// <summary>Builds a partial need map in the order given: Needs(("appetite", 5), ("stamina", 4)).</summary>
    public static OrderedMap<double> Needs(params (string Id, double Value)[] values)
    {
        var map = new OrderedMap<double>();
        foreach (var (id, value) in values) map[id] = value;
        return map;
    }

    static double? Get(OrderedMap<double>? map, string id) => map != null && map.TryGetValue(id, out var v) ? v : null;

    // ---- time.ts
    public static void AssertSimSecond(double value, string label)
    {
        if (!JsMath.IsSafeInteger(value) || value < 0) throw new MindInputError($"{label} must be a non-negative integer sim second");
    }

    public static double SecondOfDay(double simSecond) => simSecond % DAY_SIM_SECONDS;
    public static double DayIndex(double simSecond) => Math.Floor(simSecond / DAY_SIM_SECONDS);
    public static double Weekday(double day) => ((day % 7) + 7) % 7;
    public static double HourOfDay(double simSecond) => Math.Floor(SecondOfDay(simSecond) / HOUR_SIM_SECONDS);

    /// <summary>Half-open daily window. `start > end` wraps past midnight. Equal bounds match nothing.</summary>
    public static bool InTimeWindow(double secondOfDayValue, double start, double end)
    {
        if (start == end) return false;
        if (start < end) return secondOfDayValue >= start && secondOfDayValue < end;
        return secondOfDayValue >= start || secondOfDayValue < end;
    }

    public static void AssertClockBound(double value, string label)
    {
        if (!JsMath.IsSafeInteger(value) || value < 0 || value >= DAY_SIM_SECONDS)
            throw new MindInputError($"{label} must be an integer sim second in [0, {JsNumber.Format(DAY_SIM_SECONDS)})");
    }

    // ---- needs.ts
    public static readonly OrderedMap<double> DEFAULT_DECAY_PER_HOUR = Needs(("appetite", 5), ("stamina", 4), ("relief", 6), ("freshness", 3), ("company", 3), ("spark", 4), ("comfort", 2), ("purpose", 3));
    public static readonly OrderedMap<double> DEFAULT_DECAY_PER_SECOND = Needs(NEED_IDS.Select((id) => (id, DEFAULT_DECAY_PER_HOUR[id] / HOUR_SIM_SECONDS)).ToArray());

    public static bool IsNeedId(string value) => NEED_IDS.Contains(value);

    public static double ClampNeed(double value) => value < 0 ? 0 : value > 100 ? 100 : value;

    public static double NeedUrgency(double value)
    {
        var deficit = (100 - value) / 100;
        return deficit * deficit;
    }

    public static OrderedMap<double> BlankNeeds(double value = DEFAULT_NEED) => Needs(NEED_IDS.Select((id) => (id, value)).ToArray());

    public static void AssertNeedValue(double value, string label)
    {
        if (!double.IsFinite(value) || value < 0 || value > 100) throw new MindInputError($"{label} must be a finite satisfaction from 0 to 100");
    }

    public static OrderedMap<double> FillNeeds(OrderedMap<double>? partial = null)
    {
        var needs = BlankNeeds();
        if (partial == null) return needs;
        foreach (var id in NEED_IDS)
        {
            if (Get(partial, id) is not double value) continue;
            AssertNeedValue(value, id);
            needs[id] = value;
        }
        return needs;
    }

    public static OrderedMap<double> DecayNeeds(OrderedMap<double> needs, double seconds, OrderedMap<double>? rates = null)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new MindInputError("decay seconds must be a non-negative finite number");
        var next = needs.Clone((v) => v);
        foreach (var id in NEED_IDS)
        {
            var rate = Get(rates, id) ?? DEFAULT_DECAY_PER_SECOND[id];
            if (!double.IsFinite(rate) || rate < 0) throw new MindInputError($"decay for {id} must be a non-negative finite number");
            next[id] = ClampNeed(next[id] - rate * seconds);
        }
        return next;
    }

    /// <summary>Night owls feel stamina loss less overnight and more in the morning.</summary>
    public static double StaminaTimeFactor(double secondOfDayValue, double nightOwl)
    {
        var hour = Math.Floor(secondOfDayValue / HOUR_SIM_SECONDS);
        if (hour >= 23 || hour < 6) return 1 - 0.5 * nightOwl;
        if (hour >= 7 && hour < 11) return 1 + 0.5 * nightOwl;
        return 1;
    }

    public static string? WorstCritical(OrderedMap<double> needs, double threshold)
    {
        string? worst = null;
        var worstValue = threshold;
        foreach (var id in NEED_IDS)
        {
            var value = needs[id];
            if (value > threshold) continue;
            if (worst == null || value < worstValue || (value == worstValue && string.CompareOrdinal(id, worst) < 0))
            {
                worst = id;
                worstValue = value;
            }
        }
        return worst;
    }

    // ---- personality.ts
    static double Unit(double? value, double fallback, string label)
    {
        var resolved = value ?? fallback;
        if (!double.IsFinite(resolved) || resolved < 0 || resolved > 1) throw new MindInputError($"{label} must be a finite number from 0 to 1");
        return resolved;
    }

    static double NonNegative(double? value, double fallback, string label)
    {
        var resolved = value ?? fallback;
        if (!double.IsFinite(resolved) || resolved < 0) throw new MindInputError($"{label} must be a non-negative finite number");
        return resolved;
    }

    public static ResolvedPersonality ResolvePersonality(Personality? personality)
    {
        var weights = new OrderedMap<double>();
        foreach (var id in NEED_IDS)
        {
            var weight = Get(personality?.NeedWeights, id) ?? 1;
            if (!double.IsFinite(weight) || weight < 0) throw new MindInputError($"need weight for {id} must be a non-negative finite number");
            weights[id] = weight;
        }
        var threshold = personality?.CriticalThreshold ?? DEFAULT_CRITICAL;
        if (!double.IsFinite(threshold) || threshold < 0 || threshold > 100) throw new MindInputError("criticalThreshold must be a finite number from 0 to 100");
        return new ResolvedPersonality(weights,
            NonNegative(personality?.ScheduleWeight, 1, "scheduleWeight"),
            NonNegative(personality?.Stickiness, DEFAULT_STICKINESS, "stickiness"),
            threshold,
            NonNegative(personality?.TravelWeight, DEFAULT_TRAVEL_WEIGHT, "travelWeight"),
            Unit(personality?.NightOwl, 0, "nightOwl"));
    }

    public static Personality PersonalityFromTraits(double? sociability = null, double? diligence = null, double? nightOwl = null)
    {
        var s = Unit(sociability, 0, "sociability");
        var d = Unit(diligence, 0, "diligence");
        return new Personality
        {
            NeedWeights = Needs(("company", 1 + s), ("purpose", 1 + d)),
            ScheduleWeight = 1 + d,
            NightOwl = Unit(nightOwl, 0, "nightOwl"),
        };
    }

    public static double ResolveWalkSpeed(double? value)
    {
        var speed = value ?? DEFAULT_WALK_METERS_PER_SECOND;
        if (!double.IsFinite(speed) || speed <= 0) throw new MindInputError("walkMetersPerSecond must be a finite number greater than 0");
        return speed;
    }

    // ---- schedule.ts
    public static void AssertScheduleBlock(ScheduleBlock block)
    {
        if (block == null) throw new MindInputError("schedule block must be an object");
        if (string.IsNullOrEmpty(block.Id)) throw new MindInputError("schedule block id must be a non-empty string");
        if (string.IsNullOrEmpty(block.PlaceId)) throw new MindInputError($"schedule block \"{block.Id}\" needs a place");
        if (string.IsNullOrEmpty(block.ActionTag)) throw new MindInputError($"schedule block \"{block.Id}\" needs an action tag");
        AssertClockBound(block.StartSeconds, $"schedule block \"{block.Id}\" start");
        AssertClockBound(block.EndSeconds, $"schedule block \"{block.Id}\" end");
        if (block.StartSeconds == block.EndSeconds) throw new MindInputError($"schedule block \"{block.Id}\" has an empty window");
        if (!double.IsFinite(block.Priority) || block.Priority < 0)
            throw new MindInputError($"schedule block \"{block.Id}\" priority must be a non-negative finite number");
        if (block.LeadSeconds is double lead && (!JsMath.IsSafeInteger(lead) || lead < 0))
            throw new MindInputError($"schedule block \"{block.Id}\" leadSeconds must be a non-negative integer");
        if (block.Days != null)
        {
            if (block.Days.Count == 0) throw new MindInputError($"schedule block \"{block.Id}\" days must be a non-empty list");
            foreach (var day in block.Days)
                if (!JsMath.IsSafeInteger(day) || day < 0 || day > 6) throw new MindInputError($"schedule block \"{block.Id}\" has a weekday outside 0..6");
        }
    }

    static (double Start, double End) Occurrence(double startDay, ScheduleBlock block)
    {
        var start = startDay * DAY_SIM_SECONDS + block.StartSeconds;
        var end = block.StartSeconds < block.EndSeconds
            ? startDay * DAY_SIM_SECONDS + block.EndSeconds
            : (startDay + 1) * DAY_SIM_SECONDS + block.EndSeconds;
        return (start, end);
    }

    /// <summary>The current or imminent occurrence of a block; presence 1 inside an unkept window, 0 once kept, a ramp during the lead.</summary>
    public static WindowHit? ActiveWindow(double simSecond, ScheduleBlock block, double? keptAt)
    {
        AssertScheduleBlock(block);
        var lead = block.LeadSeconds ?? 0;
        var day = DayIndex(simSecond);
        WindowHit? best = null;
        foreach (var startDay in new[] { day - 1, day })
        {
            if (startDay < 0) continue;
            if (block.Days != null && !block.Days.Contains(Weekday(startDay))) continue;
            var (start, end) = Occurrence(startDay, block);
            double? presence = null;
            if (simSecond >= start && simSecond < end)
            {
                var kept = keptAt is double k && k >= start && k < end;
                presence = kept ? 0 : 1;
            }
            else if (lead > 0 && simSecond >= start - lead && simSecond < start)
            {
                presence = (simSecond - (start - lead)) / lead;
            }
            if (presence is not double p) continue;
            var hit = new WindowHit(start, end, p);
            if (best == null || hit.Presence > best.Presence || (hit.Presence == best.Presence && hit.Start < best.Start)) best = hit;
        }
        return best;
    }

    // ---- city.ts / pathing.ts / rooms.ts pieces the street map did not need
    public static CityPlace? PlaceById(CompiledCity city, string id) => city.Places.TryGetValue(id, out var place) ? place : null;

    public static CityPoint PointAlong(Route route, double meters)
    {
        if (route.Points.Count == 0) throw new MindInputError("route has no points");
        var origin = route.Points[0];
        if (meters <= 0 || route.Segments.Count == 0) return origin;
        var left = meters;
        foreach (var segment in route.Segments)
        {
            if (left <= segment.Meters || segment.Meters == 0)
            {
                var t = segment.Meters == 0 ? 0 : left / segment.Meters;
                return new CityPoint(segment.From.X + (segment.To.X - segment.From.X) * t, segment.From.Z + (segment.To.Z - segment.From.Z) * t);
            }
            left -= segment.Meters;
        }
        return route.Segments[^1].To;
    }

    /// <summary>Street route, or a room route when the action names a spot.</summary>
    public static Route? RouteFor(CompiledCity city, CityPoint from, Affordance action)
    {
        if (action.SpotId != null)
        {
            if (city.Interior == null || !city.Interior.Spots.TryGetValue(action.SpotId, out var spot) || spot.PlaceId != action.PlaceId) return null;
            return FindRoomRoute(city, from, action.SpotId);
        }
        return FindRoute(city, from, action.PlaceId);
    }

    /// <summary>True when the open segment crosses a solid part of the wall. Ending on the wall, or passing through a gap, is not a hit.</summary>
    public static bool SegmentHitsWall(CityPoint from, CityPoint to, SolidWall wall)
    {
        var alongStart = wall.Axis == "z" ? from.X : from.Z;
        var alongEnd = wall.Axis == "z" ? to.X : to.Z;
        var crossStart = wall.Axis == "z" ? from.Z : from.X;
        var crossEnd = wall.Axis == "z" ? to.Z : to.X;
        var delta = crossEnd - crossStart;
        if (Math.Abs(delta) <= 1e-12) return false;
        if ((crossStart - wall.At) * (crossEnd - wall.At) >= 0) return false;
        var t = (wall.At - crossStart) / delta;
        var along = alongStart + t * (alongEnd - alongStart);
        var spanFrom = Math.Min(wall.From, wall.To);
        var spanTo = Math.Max(wall.From, wall.To);
        if (along < spanFrom - 1e-6 || along > spanTo + 1e-6) return false;
        foreach (var (g0, g1) in wall.Gaps)
        {
            var gapFrom = Math.Min(g0, g1);
            var gapTo = Math.Max(g0, g1);
            if (along >= gapFrom - 1e-6 && along <= gapTo + 1e-6) return false;
        }
        return true;
    }

    // ---- score.ts
    public sealed class ScoreInput
    {
        public double SimSecond;
        public CompiledCity City = null!;
        public CityPoint From;
        public string HomePlaceId = "";
        public OrderedMap<double> Needs = null!;
        public IReadOnlyList<Affordance> Actions = Array.Empty<Affordance>();
        public IReadOnlyList<ScheduleBlock> Schedule = Array.Empty<ScheduleBlock>();
        public OrderedMap<double> KeptAt = new();
        public ResolvedPersonality Personality = null!;
        public double? Marks;
        public IReadOnlyList<string>? SpendableActionIds;
        public IReadOnlyDictionary<string, double>? SocialBias;
        public double WalkMetersPerSecond;
    }

    static ActionScore BlankScore(string? actionId) => new() { ActionId = actionId };

    static (double Utility, string? Motive) NeedParts(OrderedMap<double> needs, OrderedMap<double> effects, ResolvedPersonality personality, double secondOfDayValue)
    {
        var staminaFactor = StaminaTimeFactor(secondOfDayValue, personality.NightOwl);
        double utility = 0;
        string? motive = null;
        double motiveValue = 0;
        foreach (var need in NEED_IDS)
        {
            var delta = Get(effects, need) ?? 0;
            if (delta == 0) continue;
            var value = needs[need];
            var weight = personality.NeedWeights[need] * (need == "stamina" ? staminaFactor : 1);
            double contribution;
            if (delta > 0)
            {
                var applied = Math.Min(delta, 100 - value);
                contribution = weight * NeedUrgency(value) * (applied / 100);
            }
            else
            {
                var hurt = Math.Min(-delta, value);
                var fragility = 0.25 + 0.75 * ((100 - value) / 100);
                contribution = -weight * (hurt / 100) * fragility;
            }
            utility += contribution;
            if (contribution > motiveValue)
            {
                motive = need;
                motiveValue = contribution;
            }
        }
        return (utility, motive);
    }

    static (double Utility, string? BlockId) ScheduleParts(Affordance action, IReadOnlyList<ScheduleBlock> schedule, double simSecond, OrderedMap<double> keptAt, double scheduleWeight)
    {
        double utility = 0;
        string? blockId = null;
        double best = 0;
        foreach (var block in schedule)
        {
            if (block.PlaceId != action.PlaceId || !action.Tags.Contains(block.ActionTag)) continue;
            var hit = ActiveWindow(simSecond, block, Get(keptAt, block.Id));
            if (hit == null || hit.Presence <= 0) continue;
            var part = scheduleWeight * block.Priority * hit.Presence;
            utility += part;
            if (part > best || (part == best && (blockId == null || string.CompareOrdinal(block.Id, blockId) < 0)))
            {
                best = part;
                blockId = block.Id;
            }
        }
        return (utility, blockId);
    }

    public static void AssertAffordance(Affordance action)
    {
        if (action == null) throw new MindInputError("affordance must be an object");
        if (string.IsNullOrEmpty(action.Id)) throw new MindInputError("affordance id must be a non-empty string");
        if (string.IsNullOrEmpty(action.PlaceId)) throw new MindInputError($"affordance \"{action.Id}\" needs a place");
        if (action.Tags == null || action.Tags.Any(string.IsNullOrEmpty)) throw new MindInputError($"affordance \"{action.Id}\" tags must be non-empty strings");
        if (!JsMath.IsSafeInteger(action.DurationSeconds) || action.DurationSeconds < 1)
            throw new MindInputError($"affordance \"{action.Id}\" durationSeconds must be an integer of at least 1");
        if (action.Effects == null) throw new MindInputError($"affordance \"{action.Id}\" needs effects");
        foreach (var (key, value) in action.Effects)
        {
            if (!IsNeedId(key)) throw new MindInputError($"affordance \"{action.Id}\" has unknown need \"{key}\"");
            if (!double.IsFinite(value)) throw new MindInputError($"affordance \"{action.Id}\" effect on {key} must be finite");
        }
        if (action.MarksCost is double cost && (!JsMath.IsSafeInteger(cost) || cost < 0))
            throw new MindInputError($"affordance \"{action.Id}\" marksCost must be a non-negative integer");
        if (action.Access != null && action.Access != "public" && action.Access != "household")
            throw new MindInputError($"affordance \"{action.Id}\" access must be public or household");
        if (action.Open != null)
        {
            AssertClockBound(action.Open.StartSeconds, $"affordance \"{action.Id}\" open start");
            AssertClockBound(action.Open.EndSeconds, $"affordance \"{action.Id}\" open end");
            if (action.Open.StartSeconds == action.Open.EndSeconds) throw new MindInputError($"affordance \"{action.Id}\" has an empty opening window");
        }
        if (action.SpotId != null && action.SpotId.Length == 0) throw new MindInputError($"affordance \"{action.Id}\" spotId must be a non-empty string");
    }

    public static void AssertScoreContext(ScoreInput input)
    {
        var seenActions = new HashSet<string>();
        foreach (var action in input.Actions)
        {
            AssertAffordance(action);
            if (!seenActions.Add(action.Id)) throw new MindInputError($"duplicate affordance \"{action.Id}\"");
        }
        var seenBlocks = new HashSet<string>();
        foreach (var block in input.Schedule)
        {
            AssertScheduleBlock(block);
            if (!seenBlocks.Add(block.Id)) throw new MindInputError($"duplicate schedule block \"{block.Id}\"");
        }
        if (input.Marks is double marks && (!JsMath.IsSafeInteger(marks) || marks < 0)) throw new MindInputError("marks must be a non-negative integer");
        if (input.SocialBias != null)
            foreach (var (id, bias) in input.SocialBias)
                if (!double.IsFinite(bias)) throw new MindInputError($"social bias for \"{id}\" must be finite");
    }

    static bool RefusesPurse(Affordance action, ScoreInput input)
    {
        if (action.MarksCost is not double cost || cost == 0) return false;
        if (input.SpendableActionIds != null && !input.SpendableActionIds.Contains(action.Id)) return true;
        if (input.Marks is double marks && marks < cost) return true;
        return false;
    }

    public static List<ActionScore> ScoreActions(ScoreInput input)
    {
        var tod = SecondOfDay(input.SimSecond);
        var scores = new List<ActionScore>();
        foreach (var action in input.Actions)
        {
            var score = BlankScore(action.Id);
            score.DestinationId = action.PlaceId;
            if (!input.City.Places.ContainsKey(action.PlaceId)) { score.Reject = "unknown-place"; scores.Add(score); continue; }
            if (action.Access == "household")
            {
                var home = action.HouseholdPlaceId ?? action.PlaceId;
                if (home != input.HomePlaceId) { score.Reject = "household"; scores.Add(score); continue; }
            }
            if (action.Open != null && !InTimeWindow(tod, action.Open.StartSeconds, action.Open.EndSeconds)) { score.Reject = "closed"; scores.Add(score); continue; }
            if (RefusesPurse(action, input)) { score.Reject = "purse"; scores.Add(score); continue; }
            var route = RouteFor(input.City, input.From, action);
            if (route == null) { score.Reject = "unreachable"; scores.Add(score); continue; }
            var needs = NeedParts(input.Needs, action.Effects, input.Personality, tod);
            var schedule = ScheduleParts(action, input.Schedule, input.SimSecond, input.KeptAt, input.Personality.ScheduleWeight);
            var social = input.SocialBias != null && input.SocialBias.TryGetValue(action.Id, out var bias) ? bias : 0;
            var travelSeconds = route.Meters / input.WalkMetersPerSecond;
            var travelCost = (travelSeconds / 60) * input.Personality.TravelWeight;
            score.Eligible = true;
            score.NeedUtility = needs.Utility;
            score.ScheduleUtility = schedule.Utility;
            score.SocialUtility = social;
            score.TravelMeters = route.Meters;
            score.TravelSeconds = travelSeconds;
            score.TravelCost = travelCost;
            score.MotiveNeed = needs.Motive;
            score.BlockId = schedule.BlockId;
            score.Score = needs.Utility + schedule.Utility + social - travelCost;
            scores.Add(score);
        }
        var wait = BlankScore(null);
        wait.Eligible = true;
        scores.Add(wait);
        return scores;
    }

    // ---- decide.ts
    static double CompareScores(ActionScore left, ActionScore right)
    {
        if (left.Score != right.Score) return left.Score > right.Score ? -1 : 1;
        if ((left.ActionId == null) != (right.ActionId == null)) return left.ActionId == null ? 1 : -1;
        return Math.Sign(string.CompareOrdinal(left.ActionId ?? "", right.ActionId ?? ""));
    }

    static bool Helps(Affordance? action, string need) => (Get(action?.Effects, need) ?? 0) > 0;

    static Goal GoalFor(ActionScore score, string phase)
    {
        var kind = "idle";
        if (!string.IsNullOrEmpty(score.BlockId)) kind = "keep_schedule";
        else if (!string.IsNullOrEmpty(score.MotiveNeed)) kind = "satisfy_need";
        return new Goal(kind, score.MotiveNeed, score.BlockId, score.DestinationId, score.ActionId, phase);
    }

    public static Decision DecideWithCity(MindState state, DecisionContext ctx, CompiledCity city)
    {
        AssertSimSecond(ctx.SimSecond, "simSecond");
        var personality = ResolvePersonality(ctx.Personality);
        var speed = ResolveWalkSpeed(ctx.WalkMetersPerSecond);
        var from = new CityPoint(state.X, state.Z);
        var input = new ScoreInput
        {
            SimSecond = ctx.SimSecond, City = city, From = from, HomePlaceId = state.HomePlaceId, Needs = state.Needs,
            Actions = ctx.Actions, Schedule = ctx.Schedule, KeptAt = state.ScheduleKeptAt, Personality = personality,
            Marks = ctx.Marks, SpendableActionIds = ctx.SpendableActionIds, SocialBias = ctx.SocialBias, WalkMetersPerSecond = speed,
        };
        AssertScoreContext(input);
        var scores = ScoreActions(input);
        var ranked = scores.Where((score) => score.Eligible).ToList();
        JsMath.StableSort(ranked, CompareScores);
        if (ranked.Count == 0) throw new MindInputError("decision produced no eligible choice");
        var best = ranked[0];

        var byId = new Dictionary<string, Affordance>();
        foreach (var action in ctx.Actions) byId[action.Id] = action;
        var chosen = best;
        var critical = WorstCritical(state.Needs, personality.CriticalThreshold);
        if (critical != null)
        {
            var helper = ranked.FirstOrDefault((score) => score.ActionId != null && Helps(byId.GetValueOrDefault(score.ActionId), critical));
            if (helper != null) chosen = helper;
        }
        else if (!string.IsNullOrEmpty(state.Commitment?.ActionId))
        {
            var committedId = state.Commitment!.ActionId;
            var committed = ranked.FirstOrDefault((score) => score.ActionId == committedId);
            if (committed != null && committed.Score >= 0 && committed.Score >= best.Score - personality.Stickiness) chosen = committed;
        }

        var chosenAction = chosen.ActionId != null ? byId.GetValueOrDefault(chosen.ActionId) : null;
        var route = FinishRoute(null, new List<RouteSegment>(), from);
        if (chosenAction != null)
        {
            route = RouteFor(city, from, chosenAction) ?? throw new MindInputError($"chosen action \"{chosenAction.Id}\" has no route");
        }
        var phase = route.Meters > 0 ? "travel" : chosenAction != null ? "perform" : "idle";
        return new Decision { Goal = GoalFor(chosen, phase), ActionId = chosen.ActionId, PlaceId = chosen.DestinationId, Phase = phase, Route = route, Scores = scores };
    }

    public static Decision Decide(MindState state, DecisionContext ctx) => DecideWithCity(state, ctx, CompileCity(ctx.City));

    // ---- advance.ts
    const double MAX_ELAPSED = 7 * DAY_SIM_SECONDS;

    public static Route? CopyRoute(Route? route)
    {
        if (route == null) return null;
        return new Route
        {
            DestinationId = route.DestinationId,
            SpotId = route.SpotId,
            Meters = route.Meters,
            Points = route.Points.ToList(),
            Segments = route.Segments.Select((s) => new RouteSegment { Meters = s.Meters, From = s.From, To = s.To }).ToList(),
        };
    }

    public static MindState CreateMind(string personId, string homePlaceId, double x, double z, OrderedMap<double>? needs = null)
    {
        if (string.IsNullOrEmpty(personId)) throw new MindInputError("personId must be a non-empty string");
        if (string.IsNullOrEmpty(homePlaceId)) throw new MindInputError("homePlaceId must be a non-empty string");
        if (!double.IsFinite(x) || !double.IsFinite(z)) throw new MindInputError("a person needs a finite position on the city plane");
        return new MindState { PersonId = personId, HomePlaceId = homePlaceId, X = x, Z = z, Needs = FillNeeds(needs) };
    }

    public static MindState CloneMind(MindState state) => new()
    {
        PersonId = state.PersonId,
        HomePlaceId = state.HomePlaceId,
        X = state.X,
        Z = state.Z,
        Needs = state.Needs.Clone((v) => v),
        Phase = state.Phase,
        Goal = state.Goal,
        Route = CopyRoute(state.Route),
        MetersAlong = state.MetersAlong,
        ActionId = state.ActionId,
        SecondsOnAction = state.SecondsOnAction,
        ActionDuration = state.ActionDuration,
        PendingEffects = state.PendingEffects?.Clone((v) => v),
        PendingBlockId = state.PendingBlockId,
        PendingPlaceId = state.PendingPlaceId,
        ScheduleKeptAt = state.ScheduleKeptAt.Clone((v) => v),
        Commitment = state.Commitment == null ? null : new Commitment { ActionId = state.Commitment.ActionId },
    };

    static void ClearActivity(MindState state)
    {
        state.Phase = "idle";
        state.Goal = null;
        state.Route = null;
        state.MetersAlong = 0;
        state.ActionId = null;
        state.SecondsOnAction = 0;
        state.ActionDuration = 0;
        state.PendingEffects = null;
        state.PendingBlockId = null;
        state.PendingPlaceId = null;
        state.Commitment = null;
    }

    static bool HelpsPending(MindState state, string need) => (Get(state.PendingEffects, need) ?? 0) > 0;

    static void ApplyPending(MindState state)
    {
        var effects = state.PendingEffects;
        if (effects == null) return;
        foreach (var need in NEED_IDS)
        {
            if (Get(effects, need) is not double delta) continue;
            state.Needs[need] = ClampNeed(state.Needs[need] + delta);
        }
    }

    static bool MoveOneSecond(MindState state, double speed, CityPlace? destination)
    {
        var route = state.Route;
        if (route == null || route.Meters <= 0)
        {
            if (!string.IsNullOrEmpty(route?.SpotId)) return true;
            return destination == null || IsInsidePlace(destination, state.P);
        }
        var left = speed;
        while (left > 1e-9)
        {
            var chunk = Math.Min(0.5, left);
            var nextAlong = Math.Min(route.Meters, state.MetersAlong + chunk);
            var moved = nextAlong - state.MetersAlong;
            if (moved <= 1e-12) break;
            state.MetersAlong = nextAlong;
            var point = PointAlong(route, state.MetersAlong);
            state.X = point.X;
            state.Z = point.Z;
            left -= moved;
            if (state.MetersAlong >= route.Meters - 1e-9) return true;
            // A spot route keeps going through the building. A place route may stop on the radius.
            if (string.IsNullOrEmpty(route.SpotId) && destination != null && IsInsidePlace(destination, point)) return true;
        }
        return false;
    }

    static MindEvent Event(double second, string type, MindState state, string? actionId, string? placeId, Decision? decision) =>
        new(second, type, state.X, state.Z, actionId, placeId, decision);

    static MindEvent CommitChoice(MindState state, DecisionContext ctx, CompiledCity city)
    {
        var decision = DecideWithCity(state, ctx, city);
        var action = decision.ActionId != null ? ctx.Actions.FirstOrDefault((item) => item.Id == decision.ActionId) : null;
        state.Goal = decision.Goal;
        state.Commitment = new Commitment { ActionId = decision.ActionId };
        state.Route = CopyRoute(decision.Route);
        state.MetersAlong = 0;
        state.ActionId = decision.ActionId;
        state.SecondsOnAction = 0;
        state.ActionDuration = action?.DurationSeconds ?? 0;
        state.PendingEffects = action?.Effects.Clone((v) => v);
        state.PendingBlockId = decision.Goal.BlockId;
        state.PendingPlaceId = decision.PlaceId;
        state.Phase = decision.Phase;
        if (decision.Phase == "idle")
        {
            state.Route = null;
            state.ActionId = null;
            state.PendingEffects = null;
        }
        return Event(ctx.SimSecond, "choose", state, decision.ActionId, decision.PlaceId, decision);
    }

    static MindEvent FinishAction(MindState state, double second)
    {
        ApplyPending(state);
        if (!string.IsNullOrEmpty(state.PendingBlockId)) state.ScheduleKeptAt[state.PendingBlockId] = second;
        var actionId = state.ActionId;
        var placeId = state.PendingPlaceId;
        ClearActivity(state);
        return Event(second, "complete", state, actionId, placeId, null);
    }

    static MindEvent? TickPerform(MindState state, double second)
    {
        state.SecondsOnAction += 1;
        return state.SecondsOnAction >= state.ActionDuration ? FinishAction(state, second) : null;
    }

    /// <summary>
    /// Advance one person along the city, one sim second at a time. The input state is not mutated.
    /// `ctx.SimSecond` is ignored; each second sets its own.
    /// </summary>
    public static AdvanceResult AdvanceMind(MindState original, double startSecond, double elapsedSeconds, DecisionContext ctx)
    {
        AssertSimSecond(startSecond, "startSecond");
        if (!JsMath.IsSafeInteger(elapsedSeconds) || elapsedSeconds < 0 || elapsedSeconds > MAX_ELAPSED)
            throw new MindInputError($"elapsedSeconds must be an integer from 0 to {JsNumber.Format(MAX_ELAPSED)}");
        var state = CloneMind(original);
        var events = new List<MindEvent>();
        if (elapsedSeconds == 0) return new AdvanceResult(state, events);

        var personality = ResolvePersonality(ctx.Personality);
        var speed = ResolveWalkSpeed(ctx.WalkMetersPerSecond);
        var city = CompileCity(ctx.City);
        var rates = ctx.DecayPerSecond;

        for (double offset = 0; offset < elapsedSeconds; offset += 1)
        {
            var simSecond = startSecond + offset;
            state.Needs = DecayNeeds(state.Needs, 1, rates);
            var live = ctx with { SimSecond = simSecond };

            var critical = WorstCritical(state.Needs, personality.CriticalThreshold);
            if ((state.Phase == "travel" || state.Phase == "perform") && critical != null && !HelpsPending(state, critical))
            {
                var preview = DecideWithCity(state, live, city);
                var next = preview.ActionId != null ? ctx.Actions.FirstOrDefault((item) => item.Id == preview.ActionId) : null;
                if (next != null && (Get(next.Effects, critical) ?? 0) > 0 && preview.ActionId != state.ActionId)
                {
                    var actionId = state.ActionId;
                    var placeId = state.PendingPlaceId;
                    ClearActivity(state);
                    events.Add(Event(simSecond, "interrupt", state, actionId, placeId, null));
                }
            }

            if (state.Phase == "travel")
            {
                var destination = !string.IsNullOrEmpty(state.PendingPlaceId) ? PlaceById(city, state.PendingPlaceId) : null;
                if (MoveOneSecond(state, speed, destination))
                {
                    state.Phase = !string.IsNullOrEmpty(state.ActionId) ? "perform" : "idle";
                    state.MetersAlong = state.Route?.Meters ?? state.MetersAlong;
                    events.Add(Event(simSecond, "arrive", state, state.ActionId, state.PendingPlaceId, null));
                }
            }
            else if (state.Phase == "perform")
            {
                var done = TickPerform(state, simSecond);
                if (done != null) events.Add(done);
            }
            else
            {
                var choice = CommitChoice(state, live, city);
                events.Add(choice);
                var chosenPhase = choice.Decision?.Phase;
                if (chosenPhase == "travel")
                {
                    var destination = !string.IsNullOrEmpty(state.PendingPlaceId) ? PlaceById(city, state.PendingPlaceId) : null;
                    if (MoveOneSecond(state, speed, destination))
                    {
                        state.Phase = !string.IsNullOrEmpty(state.ActionId) ? "perform" : "idle";
                        events.Add(Event(simSecond, "arrive", state, state.ActionId, state.PendingPlaceId, null));
                    }
                }
                else if (chosenPhase == "perform")
                {
                    var done = TickPerform(state, simSecond);
                    if (done != null) events.Add(done);
                }
            }
        }
        return new AdvanceResult(state, events);
    }
}
