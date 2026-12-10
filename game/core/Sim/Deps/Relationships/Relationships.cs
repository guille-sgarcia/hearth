using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Hearth.Core.Sim.Deps.Js;

namespace Hearth.Core.Sim.Deps.Relationships;

// Ported by the sim agent from the `relationships/src` package (types, num, check, compatibility,
// constants, city, behavior, romance, interactions): the bond graph `world.bondCity` holds.

public sealed class CityRelationshipError : Exception
{
    public string Code { get; }
    public CityRelationshipError(string code, string message) : base(message) => Code = code;
}

public sealed class Person : JsObject
{
    public string Id { get; set; } = "";
    public string HouseholdId { get; set; } = "";
    public OrderedMap<double> Traits { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? PlaceId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public double? PlaceSinceSeconds { get; set; }

    public Person Copy() => new()
    {
        Id = Id, HouseholdId = HouseholdId, Traits = Traits.Clone((v) => v), PlaceId = PlaceId, PlaceSinceSeconds = PlaceSinceSeconds,
        JsonKeyOrder = JsonKeyOrder, JsonExtra = JsonExtra,
    };
}

public sealed class Place : JsObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? HouseholdId { get; set; }

    public Place Copy() => new() { Id = Id, Name = Name, Kind = Kind, HouseholdId = HouseholdId, JsonKeyOrder = JsonKeyOrder, JsonExtra = JsonExtra };
}

public sealed class Bond : JsObject
{
    public string FromId { get; set; } = "";
    public string ToId { get; set; } = "";
    public double Affection { get; set; }
    public double Trust { get; set; }
    public double Respect { get; set; }
    public double Familiarity { get; set; }
    public double Resentment { get; set; }
    public double Attraction { get; set; }
    public double Compatibility { get; set; }
    public double MeetingCount { get; set; }
    public string FirstMetPlaceId { get; set; } = "";
    public string LastMetPlaceId { get; set; } = "";
    public double LastSimSeconds { get; set; }

    public Bond Copy() => (Bond)MemberwiseClone();
}

public sealed class SharedMemory : JsObject
{
    public string Id { get; set; } = "";
    public string ParticipantA { get; set; } = "";
    public string ParticipantB { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public string Kind { get; set; } = "";
    public double SimSeconds { get; set; }
    public double Valence { get; set; }
    public double Intensity { get; set; }
    public string Note { get; set; } = "";

    public SharedMemory Copy() => (SharedMemory)MemberwiseClone();
}

public sealed class CityRelationships : JsObject
{
    public double SchemaVersion { get; set; } = 1;
    public string CityId { get; set; } = "";
    public List<Person> People { get; set; } = new();
    public List<Place> Places { get; set; } = new();
    public List<Bond> Bonds { get; set; } = new();
    public List<SharedMemory> Memories { get; set; } = new();
    public double NextMemorySeq { get; set; } = 1;
}

public sealed class BehaviorInfluence
{
    public string ActorId = "";
    public string OtherId = "";
    public string ActorHouseholdId = "";
    public string OtherHouseholdId = "";
    public bool CrossHousehold;
    public bool Met;
    public string? LastMetPlaceId;
    public double Willingness;
    public bool AcceptSocial;
    public bool SeekCompany;
    public bool Avoid;
    public string Tone = "";
    public string Label = "";
    public List<string> Reasons = new();
}

public sealed class BehaviorContext
{
    public string? Situation;
    public string? PlaceId;
    public double? SimSeconds;
}

public sealed class FeelingDelta
{
    public double? Affection, Trust, Attraction, Respect, Familiarity, Resentment;
    public FeelingDelta Copy() => (FeelingDelta)MemberwiseClone();
}

public sealed record InteractionRule(FeelingDelta Actor, FeelingDelta Target, double? Compatibility, double Valence, double Intensity, string Note);

public sealed record Interaction(string PlaceId, string ActorId, string TargetId, string Kind, double SimSeconds);

public sealed record InteractionResult(CityRelationships City, SharedMemory Memory, BehaviorInfluence ActorBefore, BehaviorInfluence ActorAfter, BehaviorInfluence TargetBefore, BehaviorInfluence TargetAfter);

/// <summary>relationships/src: the city graph and its operations.</summary>
public static class Bonds
{
    // ---- num.ts
    public static double Clamp(double n, double min, double max) => Math.Min(max, Math.Max(min, n));

    public static double Round2(double n)
    {
        var rounded = JsMath.Round(n * 100) / 100;
        return rounded == 0 ? 0 : rounded;
    }

    public static double Round4(double n)
    {
        var rounded = JsMath.Round(n * 10000) / 10000;
        return rounded == 0 ? 0 : rounded;
    }

    public static double Nudge(double current, double delta)
    {
        if (delta == 0) return Round2(current);
        var factor = delta > 0 && current > 80 ? Math.Max(0, (100 - current) / 20) : 1;
        return Round2(Clamp(current + delta * factor, 0, 100));
    }

    // ---- check.ts
    private static readonly Regex Control = new("[\u0000-\u001f]", RegexOptions.Compiled);

    public static void AssertId(string? id, string label)
    {
        if (id == null || id.Length == 0 || id.Length > 80 || id.Trim() != id)
            throw new CityRelationshipError("invalid-id", $"{label} must be a non-empty id up to 80 characters");
        if (Control.IsMatch(id)) throw new CityRelationshipError("invalid-id", $"{label} cannot contain control characters");
    }

    public static void AssertMinute(double minute, string label)
    {
        if (!double.IsFinite(minute) || minute < 0)
            throw new CityRelationshipError("invalid-save", $"{label} must be a non-negative finite number");
    }

    public static void AssertTraits(OrderedMap<double> traits)
    {
        foreach (var (key, value) in traits)
        {
            AssertId(key, "Trait name");
            if (!double.IsFinite(value) || value < -1 || value > 1)
                throw new CityRelationshipError("invalid-id", $"Trait {key} must be a number from -1 to 1");
        }
    }

    // ---- compatibility.ts
    public static double CompatibilityFromTraits(OrderedMap<double> a, OrderedMap<double> b)
    {
        AssertTraits(a);
        AssertTraits(b);
        var keys = JsMath.SortStrings(a.Keys.Concat(b.Keys).Distinct());
        if (keys.Count == 0) return 50;
        double sum = 0;
        foreach (var key in keys)
        {
            var left = a.TryGetValue(key, out var l) ? l : 0;
            var right = b.TryGetValue(key, out var r) ? r : 0;
            sum += 1 - Math.Abs(left - right) / 2;
        }
        return Round2((sum / keys.Count) * 100);
    }

    public static OrderedMap<double> CopyTraits(OrderedMap<double>? traits)
    {
        var source = traits ?? new OrderedMap<double>();
        AssertTraits(source);
        var copy = new OrderedMap<double>();
        foreach (var key in JsMath.SortStrings(source.Keys)) copy[key] = source[key];
        return copy;
    }

    public static double InitialAttraction(double compatibility) => Round2(Math.Min(100, Math.Max(0, 8 + compatibility * 0.2)));

    public static (string, string) OrderedPair(string a, string b)
    {
        AssertId(a, "Person id");
        AssertId(b, "Person id");
        return string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
    }

    // ---- constants.ts
    public static class BEHAVIOR_THRESHOLDS
    {
        public const double acceptWillingness = 0.36, seekWillingness = 0.5, avoidWillingness = 0.22, avoidResentment = 48,
            strainedResentment = 35, hostileResentment = 60, seekFamiliarity = 20, warmthFamiliarity = 20, warmthAffection = 45,
            warmthResentment = 20, warmthBonus = 8, togetherBonus = 4, memoryScale = 22, scarIntensity = 25, driftFamiliarity = 8;
    }

    public static class BASE_FEELING
    {
        public const double affection = 20, trust = 25, respect = 35, familiarity = 0, resentment = 0;
    }

    public const double RESENTMENT_DECAY_PER_HOUR = 2.5;
    public const double MEMORY_FADE_PER_HOUR = 4;
    public const double AFFECTION_DRIFT_PER_HOUR = 0.35;
    public const int MEMORY_CAP_PER_PAIR = 24;

    private static FeelingDelta D(double? affection = null, double? trust = null, double? attraction = null, double? respect = null, double? familiarity = null, double? resentment = null) =>
        new() { Affection = affection, Trust = trust, Attraction = attraction, Respect = respect, Familiarity = familiarity, Resentment = resentment };

    public static readonly IReadOnlyDictionary<string, InteractionRule> INTERACTION_RULES = new Dictionary<string, InteractionRule>
    {
        ["greet"] = new(D(affection: 1, trust: 0.5, familiarity: 4), D(affection: 1, trust: 0.5, familiarity: 4), null, 0.2, 12, "Greeted"),
        ["pleasant_talk"] = new(D(affection: 20, trust: 14, familiarity: 10, respect: 4), D(affection: 20, trust: 14, familiarity: 10, respect: 4), null, 0.6, 40, "Talked"),
        ["deep_talk"] = new(D(affection: 18, trust: 16, familiarity: 12, respect: 8, resentment: -3), D(affection: 18, trust: 16, familiarity: 12, respect: 8, resentment: -3), 0.5, 0.8, 55, "Talked at length"),
        ["argument"] = new(D(affection: -6, trust: -4, familiarity: 5, respect: -3, resentment: 10), D(affection: -6, trust: -4, familiarity: 5, respect: -3, resentment: 10), null, -0.55, 48, "Argued"),
        ["compliment"] = new(D(familiarity: 2), D(affection: 6, respect: 4, familiarity: 2), null, 0.45, 28, "Complimented"),
        ["insult"] = new(D(familiarity: 2, resentment: 1), D(affection: -10, trust: -6, respect: -6, familiarity: 2, resentment: 16), null, -0.8, 60, "Insulted"),
        ["help"] = new(D(familiarity: 2, respect: 1), D(affection: 8, trust: 12, respect: 8, familiarity: 3, resentment: -6), null, 0.7, 50, "Helped"),
        ["betray"] = new(D(affection: -4, trust: -6, familiarity: 3, resentment: 2), D(affection: -18, trust: -30, respect: -10, familiarity: 4, resentment: 36), -6, -1, 90, "Broke a promise"),
        ["gift"] = new(D(familiarity: 1), D(affection: 8, trust: 3, familiarity: 2), null, 0.5, 32, "Gave a gift"),
        ["shared_meal"] = new(D(affection: 8, trust: 4, familiarity: 8), D(affection: 8, trust: 4, familiarity: 8), null, 0.65, 42, "Shared a meal"),
        ["shared_work"] = new(D(affection: 2, trust: 5, respect: 6, familiarity: 7), D(affection: 2, trust: 5, respect: 6, familiarity: 7), 1, 0.5, 40, "Worked together"),
        ["flirt"] = new(D(), D(), null, 0, 0, "Flirted"),
        ["romance"] = new(D(), D(), null, 0, 0, "Began a romance"),
        ["marry"] = new(D(), D(), null, 0, 0, "Married"),
        ["breakup"] = new(D(), D(), null, 0, 0, "Ended the romance"),
        ["jealousy"] = new(D(), D(), null, 0, 0, "Jealous of a romance"),
        ["introduce"] = new(D(familiarity: 2), D(familiarity: 2), null, 0.45, 28, "Made an introduction"),
        ["snub"] = new(D(familiarity: 1, resentment: 2), D(affection: -8, trust: -6, familiarity: 1, resentment: 12), null, -0.55, 40, "Snubbed"),
        ["reassure"] = new(D(familiarity: 2), D(familiarity: 2, resentment: -2), null, 0.7, 42, "Reassured"),
        ["distance"] = new(D(affection: -2, familiarity: 2), D(affection: -2, familiarity: 2), null, -0.2, 40, "Took some space"),
        ["reach_out"] = new(D(affection: 4, trust: 2, familiarity: 2), D(affection: 4, trust: 2, familiarity: 2), null, 0.55, 36, "Reached out"),
        ["reject_advance"] = new(D(attraction: -2, familiarity: 1), D(attraction: -8, affection: -2, familiarity: 1), null, -0.35, 36, "Turned down a flirt"),
        ["apologize"] = new(D(familiarity: 1), D(), null, 0.45, 35, "Apologized"),
        ["compete"] = new(D(affection: -1, respect: 2, familiarity: 4), D(affection: -1, respect: 2, familiarity: 4), null, 0.05, 24, "Competed"),
        ["support"] = new(D(trust: 1, familiarity: 1), D(affection: 6, trust: 10, respect: 5, familiarity: 3, resentment: -5), null, 0.7, 45, "Offered support"),
        ["ignore"] = new(D(familiarity: -1), D(affection: -3, familiarity: 1, resentment: 6), null, -0.4, 30, "Ignored"),
    };

    public static string SituationFor(string kind) => kind switch
    {
        "shared_meal" => "meal",
        "shared_work" => "work",
        "flirt" or "romance" or "marry" or "reassure" or "distance" or "reach_out" or "reject_advance" => "romance",
        "breakup" or "jealousy" or "snub" => "conflict",
        "introduce" => "social",
        "argument" or "insult" or "betray" => "conflict",
        "help" or "support" => "help",
        _ => "social",
    };

    // ---- city.ts
    public static bool IsSharedPlaceKind(string kind) => kind is "workplace" or "shop" or "park";

    public static CityRelationships CreateCity(string cityId)
    {
        AssertId(cityId, "City id");
        return new CityRelationships { SchemaVersion = 1, CityId = cityId, NextMemorySeq = 1 };
    }

    public static CityRelationships AddPerson(CityRelationships city, string id, string householdId, OrderedMap<double>? traits)
    {
        AssertId(id, "Person id");
        AssertId(householdId, "Household id");
        if (city.People.Any((entry) => entry.Id == id)) throw new CityRelationshipError("duplicate", $"Person {id} is already in {city.CityId}");
        var next = Clone(city);
        next.People.Add(new Person { Id = id, HouseholdId = householdId, Traits = CopyTraits(traits), PlaceId = null, PlaceSinceSeconds = null });
        JsMath.StableSort(next.People, (a, b) => JsMath.LocaleCompare(a.Id, b.Id));
        return next;
    }

    public static CityRelationships AddPlace(CityRelationships city, string id, string name, string kind, string? householdId = null)
    {
        AssertId(id, "Place id");
        if (name.Trim().Length == 0 || name.Trim() != name) throw new CityRelationshipError("invalid-place", "Place name must be a non-empty string");
        if (city.Places.Any((entry) => entry.Id == id)) throw new CityRelationshipError("duplicate", $"Place {id} is already in {city.CityId}");
        Place stored;
        if (IsSharedPlaceKind(kind))
        {
            if (householdId != null) throw new CityRelationshipError("invalid-place", $"City place {id} belongs to the city, not a household");
            stored = new Place { Id = id, Name = name, Kind = kind };
        }
        else if (kind == "residence")
        {
            if (householdId == null) throw new CityRelationshipError("invalid-place", $"Residence {id} needs a household id");
            AssertId(householdId, "Household id");
            stored = new Place { Id = id, Name = name, Kind = "residence", HouseholdId = householdId };
        }
        else throw new CityRelationshipError("invalid-place", $"Unknown place kind for {id}");
        var next = Clone(city);
        next.Places.Add(stored);
        JsMath.StableSort(next.Places, (a, b) => JsMath.LocaleCompare(a.Id, b.Id));
        return next;
    }

    public static CityRelationships Arrive(CityRelationships city, string personId, string placeId, double simSeconds)
    {
        AssertId(personId, "Person id");
        AssertId(placeId, "Place id");
        AssertMinute(simSeconds, "simSeconds");
        var person = RequirePerson(city, personId);
        RequirePlace(city, placeId);
        if (person.PlaceSinceSeconds != null && simSeconds < person.PlaceSinceSeconds)
            throw new CityRelationshipError("time-rewind", $"{personId} cannot arrive at sim second {JsMath.Str(simSeconds)} after being placed at {JsMath.Str(person.PlaceSinceSeconds.Value)}");
        if (person.PlaceId == placeId) return Clone(city);
        var next = Clone(city);
        var moving = RequirePerson(next, personId);
        moving.PlaceId = placeId;
        moving.PlaceSinceSeconds = simSeconds;
        return next;
    }

    public static Person? FindPerson(CityRelationships city, string personId) => city.People.FirstOrDefault((entry) => entry.Id == personId);
    public static Place? FindPlace(CityRelationships city, string placeId) => city.Places.FirstOrDefault((entry) => entry.Id == placeId);

    public static Bond? FindBond(CityRelationships city, string fromId, string toId)
    {
        foreach (var bond in city.Bonds) if (bond.FromId == fromId && bond.ToId == toId) return bond;
        return null;
    }

    public static List<SharedMemory> MemoriesBetween(CityRelationships city, string a, string b)
    {
        var (pa, pb) = OrderedPair(a, b);
        var list = city.Memories.Where((memory) => memory.ParticipantA == pa && memory.ParticipantB == pb).Select((m) => m.Copy()).ToList();
        JsMath.StableSort(list, CompareMemory);
        return list;
    }

    private static double CompareMemory(SharedMemory l, SharedMemory r)
    {
        var d = l.SimSeconds - r.SimSeconds;
        return d != 0 ? d : JsMath.LocaleCompare(l.Id, r.Id);
    }

    public static Person RequirePerson(CityRelationships city, string personId) =>
        FindPerson(city, personId) ?? throw new CityRelationshipError("unknown-person", $"No person {personId} in {city.CityId}");

    public static Place RequirePlace(CityRelationships city, string placeId) =>
        FindPlace(city, placeId) ?? throw new CityRelationshipError("unknown-place", $"No place {placeId} in {city.CityId}");

    public static (Bond, Bond) NewPairBonds(Person from, Person to, string placeId, double simSeconds)
    {
        var compatibility = CompatibilityFromTraits(from.Traits, to.Traits);
        var attraction = InitialAttraction(compatibility);
        Bond Make(string f, string t) => new()
        {
            FromId = f, ToId = t,
            Affection = BASE_FEELING.affection, Trust = BASE_FEELING.trust, Respect = BASE_FEELING.respect,
            Familiarity = BASE_FEELING.familiarity, Resentment = BASE_FEELING.resentment,
            Attraction = attraction, Compatibility = compatibility, MeetingCount = 0,
            FirstMetPlaceId = placeId, LastMetPlaceId = placeId, LastSimSeconds = simSeconds,
        };
        return (Make(from.Id, to.Id), Make(to.Id, from.Id));
    }

    public static CityRelationships Clone(CityRelationships city) => new()
    {
        SchemaVersion = city.SchemaVersion,
        CityId = city.CityId,
        People = city.People.Select((p) => p.Copy()).ToList(),
        Places = city.Places.Select((p) => p.Copy()).ToList(),
        Bonds = city.Bonds.Select((b) => b.Copy()).ToList(),
        Memories = city.Memories.Select((m) => m.Copy()).ToList(),
        NextMemorySeq = city.NextMemorySeq,
        JsonKeyOrder = city.JsonKeyOrder,
        JsonExtra = city.JsonExtra,
    };

    // ---- behavior.ts
    private sealed class Feelings
    {
        public double Affection, Trust, Attraction, Respect, Familiarity, Resentment, Compatibility;
    }

    public static BehaviorInfluence InfluenceOn(CityRelationships city, string actorId, string otherId, BehaviorContext? context = null)
    {
        context ??= new BehaviorContext();
        var actor = RequirePerson(city, actorId);
        var other = RequirePerson(city, otherId);
        if (actorId == otherId) throw new CityRelationshipError("self", $"{actorId} cannot form a relationship with themself");
        var bond = FindBond(city, actorId, otherId);
        Feelings feelings;
        if (bond != null)
            feelings = new Feelings { Affection = bond.Affection, Trust = bond.Trust, Attraction = bond.Attraction, Respect = bond.Respect, Familiarity = bond.Familiarity, Resentment = bond.Resentment, Compatibility = bond.Compatibility };
        else
        {
            var compatibility = CompatibilityFromTraits(actor.Traits, other.Traits);
            feelings = new Feelings
            {
                Affection = BASE_FEELING.affection, Trust = BASE_FEELING.trust, Respect = BASE_FEELING.respect, Familiarity = BASE_FEELING.familiarity,
                Resentment = BASE_FEELING.resentment, Attraction = InitialAttraction(compatibility), Compatibility = compatibility,
            };
        }
        var memories = bond != null ? MemoriesBetween(city, actorId, otherId) : new List<SharedMemory>();
        var together = context.PlaceId != null && actor.PlaceId == context.PlaceId && other.PlaceId == context.PlaceId;
        var situation = context.Situation ?? "social";
        var (willingness, scoredReasons) = ScoreFeelings(feelings, memories, situation, together, actorId);
        var met = bond != null;
        var scar = memories.Any((memory) => memory.Kind == "betray" && memory.Intensity >= BEHAVIOR_THRESHOLDS.scarIntensity && memory.ActorId != actorId);
        var avoid = scar || feelings.Resentment >= BEHAVIOR_THRESHOLDS.avoidResentment || willingness < BEHAVIOR_THRESHOLDS.avoidWillingness;
        var acceptSocial = met && !avoid && willingness >= BEHAVIOR_THRESHOLDS.acceptWillingness;
        var seekCompany = met && !avoid && feelings.Familiarity >= BEHAVIOR_THRESHOLDS.seekFamiliarity && willingness >= BEHAVIOR_THRESHOLDS.seekWillingness;
        var reasons = scoredReasons.ToList();
        reasons.Add(met ? "met" : "never-met");
        reasons.Add(actor.HouseholdId == other.HouseholdId ? "same-household" : "cross-household");
        if (together) reasons.Add("together-now");
        if (scar) reasons.Add("betrayal-scar");
        return new BehaviorInfluence
        {
            ActorId = actorId,
            OtherId = otherId,
            ActorHouseholdId = actor.HouseholdId,
            OtherHouseholdId = other.HouseholdId,
            CrossHousehold = actor.HouseholdId != other.HouseholdId,
            Met = met,
            LastMetPlaceId = bond?.LastMetPlaceId,
            Willingness = willingness,
            AcceptSocial = acceptSocial,
            SeekCompany = seekCompany,
            Avoid = avoid,
            Tone = ChooseTone(feelings, avoid, situation),
            Label = ChooseLabel(met, feelings, avoid, willingness),
            Reasons = JsMath.SortStrings(reasons.Distinct()),
        };
    }

    private static (double, List<string>) ScoreFeelings(Feelings feelings, List<SharedMemory> memories, string situation, bool together, string viewerId)
    {
        var reasons = new List<string>();
        var raw = feelings.Affection * 0.34 + feelings.Trust * 0.28 + feelings.Respect * 0.14 + feelings.Familiarity * 0.08 +
            feelings.Compatibility * 0.1 + feelings.Attraction * 0.06 - feelings.Resentment * 0.45;
        if (feelings.Familiarity >= BEHAVIOR_THRESHOLDS.warmthFamiliarity && feelings.Affection >= BEHAVIOR_THRESHOLDS.warmthAffection && feelings.Resentment < BEHAVIOR_THRESHOLDS.warmthResentment)
        {
            raw += BEHAVIOR_THRESHOLDS.warmthBonus;
            reasons.Add("familiarity-warmth");
        }
        if (feelings.Resentment >= BEHAVIOR_THRESHOLDS.strainedResentment) reasons.Add("resentment");
        var sorted = memories.ToList();
        JsMath.StableSort(sorted, CompareMemory);
        var recent = sorted.Skip(Math.Max(0, sorted.Count - 6)).ToList();
        for (var index = 0; index < recent.Count; index++)
        {
            var memory = recent[index];
            var recency = 1 - (recent.Count - 1 - index) * 0.12;
            var weight = memory.ActorId == viewerId && memory.Valence < 0 ? 0.25 : 1;
            var contribution = memory.Valence * weight * (memory.Intensity / 100) * BEHAVIOR_THRESHOLDS.memoryScale * recency;
            raw += contribution;
            if (Math.Abs(contribution) >= 3) reasons.Add($"memory:{memory.Kind}");
        }
        if (situation == "meal" && recent.Any((m) => m.Kind == "shared_meal" && m.Intensity >= 15)) { raw += 6; reasons.Add("memory:shared_meal"); }
        if (situation == "work" && recent.Any((m) => m.Kind == "shared_work" && m.Intensity >= 15)) { raw += 5; reasons.Add("memory:shared_work"); }
        if (situation == "romance" && recent.Any((m) => m.Kind == "reject_advance" && m.Intensity >= 20)) { raw -= 8; reasons.Add("memory:reject_advance"); }
        if (situation == "romance" && recent.Any((m) => m.Kind == "breakup" && m.Intensity >= 20 && m.ActorId != viewerId)) { raw -= 10; reasons.Add("memory:breakup"); }
        if (together) raw += BEHAVIOR_THRESHOLDS.togetherBonus;
        return (Round4(Clamp(raw, 0, 100) / 100), reasons);
    }

    private static string ChooseTone(Feelings f, bool avoid, string situation)
    {
        if (f.Resentment >= BEHAVIOR_THRESHOLDS.hostileResentment) return "hostile";
        if (avoid || f.Resentment >= BEHAVIOR_THRESHOLDS.strainedResentment) return "wary";
        if (situation == "romance" && f.Attraction >= 55 && f.Affection >= 40 && f.Resentment < 20) return "fond";
        if (f.Respect >= 70 && f.Respect >= f.Affection && f.Respect >= f.Trust) return "admiring";
        if (f.Affection >= 55 && f.Trust >= 45) return "warm";
        return "neutral";
    }

    private static string ChooseLabel(bool met, Feelings f, bool avoid, double willingness)
    {
        if (!met) return "stranger";
        if (f.Resentment >= BEHAVIOR_THRESHOLDS.hostileResentment || (avoid && f.Resentment >= BEHAVIOR_THRESHOLDS.avoidResentment)) return "hostile";
        if (f.Resentment >= BEHAVIOR_THRESHOLDS.strainedResentment || (avoid && met)) return "strained";
        if (willingness >= BEHAVIOR_THRESHOLDS.seekWillingness && !avoid) return "close";
        if (willingness >= BEHAVIOR_THRESHOLDS.acceptWillingness && !avoid) return "friendly";
        return "acquaintance";
    }

    // ---- romance.ts
    public const double JEALOUSY_TRUST_LOSS = 24;
    public const double REASSURE_TRUST_RESTORE = 28;

    private static SharedMemory? LatestOf(CityRelationships city, string a, string b, params string[] kinds)
    {
        var list = MemoriesBetween(city, a, b).Where((m) => kinds.Contains(m.Kind)).ToList();
        JsMath.StableSort(list, CompareMemory);
        return list.Count > 0 ? list[^1] : null;
    }

    public static bool RomanticWith(CityRelationships city, string a, string b)
    {
        var latest = LatestOf(city, a, b, "romance", "breakup");
        if (latest == null || latest.Kind != "romance" || latest.Valence <= 0) return false;
        var left = FindBond(city, a, b);
        var right = FindBond(city, b, a);
        if (left == null || right == null) return false;
        return new[] { left, right }.All((bond) => bond.Affection >= 40 && bond.Attraction >= 35 && bond.Resentment < 20);
    }

    public static bool MarriedWith(CityRelationships city, string a, string b)
    {
        var latest = LatestOf(city, a, b, "marry");
        return latest?.Kind == "marry" && latest.Valence > 0;
    }

    public static bool JealousOf(CityRelationships city, string a, string b)
    {
        var latest = LatestOf(city, a, b, "jealousy", "reassure");
        return latest?.Kind == "jealousy" && latest.Intensity >= 20;
    }

    public static bool TakingSpace(CityRelationships city, string a, string b)
    {
        var latest = LatestOf(city, a, b, "distance", "reach_out");
        return latest?.Kind == "distance" && latest.Intensity >= 15;
    }

    // ---- interactions.ts
    private sealed record Resolved(FeelingDelta Actor, FeelingDelta Target, double? Compatibility, double Valence, double Intensity, string Note);

    public static InteractionResult ApplyInteraction(CityRelationships city, Interaction interaction)
    {
        var (placeId, actorId, targetId, kind, simSeconds) = (interaction.PlaceId, interaction.ActorId, interaction.TargetId, interaction.Kind, interaction.SimSeconds);
        AssertMinute(simSeconds, "simSeconds");
        if (actorId == targetId) throw new CityRelationshipError("self", $"{actorId} cannot form a relationship with themself");
        var place = RequirePlace(city, placeId);
        var actor = RequirePerson(city, actorId);
        var target = RequirePerson(city, targetId);
        if (actor.PlaceId != placeId || target.PlaceId != placeId)
            throw new CityRelationshipError("not-together", $"{actorId} and {targetId} are not both at {placeId}. They have to meet in the city; nothing is loaded for them.");
        if ((actor.PlaceSinceSeconds != null && simSeconds < actor.PlaceSinceSeconds) || (target.PlaceSinceSeconds != null && simSeconds < target.PlaceSinceSeconds))
            throw new CityRelationshipError("time-rewind", $"Interaction at sim second {JsMath.Str(simSeconds)} is before someone arrived at {placeId}");
        if (!INTERACTION_RULES.ContainsKey(kind)) throw new CityRelationshipError("invalid-save", $"Unknown interaction {kind}");

        var context = new BehaviorContext { PlaceId = placeId, Situation = SituationFor(kind), SimSeconds = simSeconds };
        var actorBefore = InfluenceOn(city, actorId, targetId, context);
        var targetBefore = InfluenceOn(city, targetId, actorId, context);

        var next = Clone(city);
        var (createdFrom, createdTo) = EnsureBonds(next, actorId, targetId, placeId, simSeconds);
        var fromBond = FindBond(next, actorId, targetId) ?? createdFrom;
        var toBond = FindBond(next, targetId, actorId) ?? createdTo;
        if (simSeconds < fromBond.LastSimSeconds && fromBond.MeetingCount > 0)
            throw new CityRelationshipError("time-rewind", $"{actorId} and {targetId} already met at sim second {JsMath.Str(fromBond.LastSimSeconds)}");

        var resolved = ResolveFeelings(kind, next, actorId, targetId, toBond, place, simSeconds);
        WriteBond(next, ApplyDelta(fromBond, resolved.Actor, simSeconds, placeId));
        WriteBond(next, ApplyDelta(toBond, resolved.Target, simSeconds, placeId));
        if (resolved.Compatibility is double comp && comp != 0)
        {
            var current = Round2((fromBond.Compatibility + toBond.Compatibility) / 2);
            var compatibility = Nudge(current, comp);
            var actorBond = FindBond(next, actorId, targetId);
            var targetBond = FindBond(next, targetId, actorId);
            if (actorBond != null) actorBond.Compatibility = compatibility;
            if (targetBond != null) targetBond.Compatibility = compatibility;
        }
        var memory = Remember(next, actorId, targetId, placeId, place.Name, kind, simSeconds, resolved.Valence, resolved.Intensity, resolved.Note);
        if (kind == "romance" && resolved.Valence > 0) WitnessJealousy(next, actorId, targetId, place, simSeconds);
        return new InteractionResult(next, memory, actorBefore, InfluenceOn(next, actorId, targetId, context), targetBefore, InfluenceOn(next, targetId, actorId, context));
    }

    private static (Bond, Bond) EnsureBonds(CityRelationships city, string actorId, string targetId, string placeId, double simSeconds)
    {
        var existingFrom = FindBond(city, actorId, targetId);
        var existingTo = FindBond(city, targetId, actorId);
        if (existingFrom != null && existingTo != null) return (existingFrom, existingTo);
        var (from, to) = NewPairBonds(RequirePerson(city, actorId), RequirePerson(city, targetId), placeId, simSeconds);
        if (existingFrom == null) city.Bonds.Add(from);
        if (existingTo == null) city.Bonds.Add(to);
        return (FindBond(city, actorId, targetId) ?? from, FindBond(city, targetId, actorId) ?? to);
    }

    private static Bond ApplyDelta(Bond bond, FeelingDelta delta, double simSeconds, string placeId)
    {
        var next = bond.Copy();
        next.Affection = Nudge(bond.Affection, delta.Affection ?? 0);
        next.Trust = Nudge(bond.Trust, delta.Trust ?? 0);
        next.Attraction = Nudge(bond.Attraction, delta.Attraction ?? 0);
        next.Respect = Nudge(bond.Respect, delta.Respect ?? 0);
        next.Familiarity = Nudge(bond.Familiarity, delta.Familiarity ?? 0);
        next.Resentment = Nudge(bond.Resentment, delta.Resentment ?? 0);
        next.MeetingCount = bond.MeetingCount + 1;
        next.LastMetPlaceId = placeId;
        next.LastSimSeconds = simSeconds;
        return next;
    }

    private static void WriteBond(CityRelationships city, Bond bond)
    {
        var index = city.Bonds.FindIndex((entry) => entry.FromId == bond.FromId && entry.ToId == bond.ToId);
        if (index == -1) city.Bonds.Add(bond);
        else city.Bonds[index] = bond;
    }

    private static Resolved ResolveFeelings(string kind, CityRelationships city, string actorId, string targetId, Bond targetBond, Place place, double simSeconds)
    {
        switch (kind)
        {
            case "romance":
            {
                var welcome = targetBond.Affection >= 40 && targetBond.Compatibility >= 45 && targetBond.Attraction >= 24 && targetBond.Resentment < 15;
                if (welcome) return new(D(affection: 14, trust: 8, attraction: 26, familiarity: 4), D(affection: 14, trust: 8, attraction: 26, familiarity: 4), null, 0.8, 58, "Began a romance");
                return new(D(attraction: 1, familiarity: 1), D(resentment: 8, familiarity: 1, attraction: -2), null, -0.35, 32, "Romance did not land");
            }
            case "marry":
            {
                if (!RomanticWith(city, actorId, targetId)) throw new CityRelationshipError("not-romantic", $"{actorId} and {targetId} are not romantic, so there is no one to marry");
                if (place.Kind != "residence" || place.HouseholdId == null) throw new CityRelationshipError("invalid-place", $"A marriage has to happen at a home, not at {place.Id}");
                RequirePerson(city, actorId).HouseholdId = place.HouseholdId;
                RequirePerson(city, targetId).HouseholdId = place.HouseholdId;
                return new(D(affection: 8, trust: 10, familiarity: 6), D(affection: 8, trust: 10, familiarity: 6), null, 0.9, 70, "Married");
            }
            case "breakup":
                if (!RomanticWith(city, actorId, targetId)) throw new CityRelationshipError("not-romantic", $"{actorId} and {targetId} are not romantic, so there is no romance to end");
                return new(D(affection: -12, trust: -4, attraction: -10, familiarity: 2, resentment: 26), D(affection: -22, trust: -10, attraction: -18, familiarity: 2, resentment: 30), -4, -0.7, 48, "Ended the romance");
            case "jealousy":
                throw new CityRelationshipError("jealousy", "Jealousy follows a romance that happens in front of a partner. It is not something you start.");
            case "introduce":
                return ResolveIntroduce(city, actorId, targetId, place, simSeconds);
            case "reassure":
            {
                var targetJealous = JealousOf(city, targetId, actorId);
                var actorJealous = JealousOf(city, actorId, targetId);
                if (!targetJealous && !actorJealous) throw new CityRelationshipError("not-jealous", $"{actorId} cannot reassure {targetId}, who is not jealous");
                var jealousId = targetJealous ? targetId : actorId;
                var partnerId = jealousId == targetId ? actorId : targetId;
                var bond = FindBond(city, jealousId, partnerId);
                if (bond != null) bond.Trust = Nudge(bond.Trust, REASSURE_TRUST_RESTORE);
                return new(D(familiarity: 2), D(familiarity: 2, resentment: -2), null, 0.7, 42, "Reassured");
            }
            case "distance":
                if (!RomanticWith(city, actorId, targetId)) throw new CityRelationshipError("not-romantic", $"{actorId} and {targetId} are not romantic, so there is no closeness to step back from");
                return new(D(affection: -2, familiarity: 2), D(affection: -2, familiarity: 2), null, -0.2, 40, "Took some space");
            case "reach_out":
                if (!TakingSpace(city, actorId, targetId)) throw new CityRelationshipError("not-apart", $"{actorId} and {targetId} are not taking space");
                return new(D(affection: 4, trust: 2, familiarity: 2), D(affection: 4, trust: 2, familiarity: 2), null, 0.55, 36, "Reached out");
        }
        var rule = INTERACTION_RULES[kind];
        if (kind == "flirt")
        {
            var welcome = targetBond.Affection >= 40 && targetBond.Compatibility >= 45;
            if (welcome) return new(D(attraction: 12, affection: 4, familiarity: 2), D(attraction: 12, affection: 4, familiarity: 2), null, 0.55, 40, "Flirted");
            return new(D(attraction: 2, familiarity: 1), D(attraction: 1, resentment: 10, familiarity: 1), null, -0.45, 50, "Unwanted flirtation");
        }
        if (kind == "apologize")
        {
            if (targetBond.Resentment >= 10) return new(rule.Actor.Copy(), D(resentment: -14, trust: 6, affection: 3, familiarity: 1), null, rule.Valence, rule.Intensity, rule.Note);
            return new(rule.Actor.Copy(), D(resentment: -4, trust: 2, affection: 1, familiarity: 1), null, rule.Valence, rule.Intensity, rule.Note);
        }
        return new(rule.Actor, rule.Target, rule.Compatibility, rule.Valence, rule.Intensity, rule.Note);
    }

    private static Resolved ResolveIntroduce(CityRelationships city, string actorId, string targetId, Place place, double simSeconds)
    {
        var present = city.People.Where((person) => person.PlaceId == place.Id && person.Id != actorId && person.Id != targetId).ToList();
        var friends = present.Where((person) =>
        {
            var bond = FindBond(city, actorId, person.Id);
            return bond != null && bond.Affection >= 40 && bond.Resentment < 20;
        }).ToList();
        if (friends.Count == 0) throw new CityRelationshipError("nobody-to-introduce", $"{actorId} has nobody else at {place.Id} to introduce {targetId} to");
        foreach (var friend in friends)
        {
            EnsureBonds(city, targetId, friend.Id, place.Id, simSeconds);
            var towardFriend = FindBond(city, targetId, friend.Id);
            var towardTarget = FindBond(city, friend.Id, targetId);
            if (towardFriend == null || towardTarget == null) continue;
            WriteBond(city, ApplyDelta(towardFriend, D(affection: 14, trust: 10, familiarity: 12), simSeconds, place.Id));
            WriteBond(city, ApplyDelta(towardTarget, D(affection: 14, trust: 10, familiarity: 12), simSeconds, place.Id));
            Remember(city, targetId, friend.Id, place.Id, place.Name, "introduce", simSeconds, 0.55, 42, $"Introduced by {actorId}");
        }
        return new(D(familiarity: 2), D(familiarity: 2), null, 0.45, 28, "Made an introduction");
    }

    private static void WitnessJealousy(CityRelationships city, string actorId, string targetId, Place place, double simSeconds)
    {
        var present = city.People.Where((person) => person.PlaceId == place.Id && person.Id != actorId && person.Id != targetId).ToList();
        foreach (var witness in present)
        {
            foreach (var partnerId in new[] { actorId, targetId })
            {
                if (!RomanticWith(city, witness.Id, partnerId) && !MarriedWith(city, witness.Id, partnerId)) continue;
                var bond = FindBond(city, witness.Id, partnerId);
                if (bond == null) continue;
                bond.Trust = Nudge(bond.Trust, -JEALOUSY_TRUST_LOSS);
                Remember(city, witness.Id, partnerId, place.Id, place.Name, "jealousy", simSeconds, -0.5, 36, "Jealous of a romance");
            }
        }
    }

    private static SharedMemory Remember(CityRelationships city, string actorId, string targetId, string placeId, string placeName, string kind, double simSeconds, double valence, double intensity, string note)
    {
        var (pa, pb) = OrderedPair(actorId, targetId);
        var memory = new SharedMemory
        {
            Id = $"mem-{JsMath.Str(city.NextMemorySeq).PadLeft(4, '0')}",
            ParticipantA = pa,
            ParticipantB = pb,
            ActorId = actorId,
            PlaceId = placeId,
            Kind = kind,
            SimSeconds = simSeconds,
            Valence = Round2(valence),
            Intensity = Round2(intensity),
            Note = $"{note} at {placeName}",
        };
        city.NextMemorySeq += 1;
        city.Memories.Add(memory);
        var pair = city.Memories.Where((entry) => entry.ParticipantA == pa && entry.ParticipantB == pb).ToList();
        if (pair.Count > MEMORY_CAP_PER_PAIR)
        {
            JsMath.StableSort(pair, (a, b) =>
            {
                var d = a.Intensity - b.Intensity;
                if (d != 0) return d;
                d = a.SimSeconds - b.SimSeconds;
                return d != 0 ? d : JsMath.LocaleCompare(a.Id, b.Id);
            });
            var drop = pair[0];
            city.Memories = city.Memories.Where((entry) => entry.Id != drop.Id).ToList();
        }
        return memory;
    }
}
