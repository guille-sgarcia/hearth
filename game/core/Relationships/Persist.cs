using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hearth.Core.Js;

namespace Hearth.Core.Relationships;

/// <summary>
/// relationships/src/persist.ts: versioned JSON for the whole city, canonical (sorted entries,
/// fixed key order, two-space indent, trailing newline), and a strict reader that refuses anything else.
/// </summary>
public static class CityPersist
{
    static readonly string[] PERSON_KEYS = { "householdId", "id", "placeId", "placeSinceSeconds", "traits" };
    static readonly string[] PLACE_KEYS = { "householdId", "id", "kind", "name" };
    static readonly string[] BOND_KEYS =
    {
        "affection", "attraction", "compatibility", "familiarity", "firstMetPlaceId", "fromId", "lastMetPlaceId",
        "lastSimSeconds", "meetingCount", "resentment", "respect", "toId", "trust",
    };
    static readonly string[] MEMORY_KEYS = { "actorId", "id", "intensity", "kind", "note", "participantA", "participantB", "placeId", "simSeconds", "valence" };
    static readonly string[] CITY_KEYS = { "bonds", "cityId", "memories", "nextMemorySeq", "people", "places", "schemaVersion" };

    static CityRelationshipError Invalid(string message) => new("invalid-save", message);

    public static string SerializeCity(CityRelationships city)
    {
        // assertCity on the city as it is: a round trip through the canonical form checks the same rules.
        var normalized = DeserializeCity(Write(Canonical(city), 0));
        return Write(Canonical(normalized), 0) + "\n";
    }

    public static CityRelationships DeserializeCity(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw Invalid("Relationship save is not valid JSON");
        }
        using (document) return AssertCity(document.RootElement);
    }

    public static void SaveCity(CityRelationships city, string filePath)
    {
        var json = SerializeCity(city);
        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        var temporary = Path.Combine(dir, $".{Path.GetFileName(filePath)}.{Environment.ProcessId}.tmp");
        File.WriteAllText(temporary, json, new UTF8Encoding(false));
        try
        {
            File.Move(temporary, filePath, overwrite: true);
        }
        catch
        {
            try { File.Delete(temporary); } catch { /* already gone */ }
            throw;
        }
    }

    public static CityRelationships LoadCity(string filePath) => DeserializeCity(File.ReadAllText(filePath));

    // ── canonical form: (key, value) lists written in order ──

    sealed class Obj : List<(string Key, object? Value)> { }

    static Obj Canonical(CityRelationships city)
    {
        var bonds = city.Bonds.ToList();
        JsMath.StableSort(bonds, (a, b) => { var c = JsMath.LocaleCompare(a.FromId, b.FromId); return c != 0 ? c : JsMath.LocaleCompare(a.ToId, b.ToId); });
        var memories = city.Memories.ToList();
        JsMath.StableSort(memories, (a, b) => JsMath.LocaleCompare(a.Id, b.Id));
        var people = city.People.ToList();
        JsMath.StableSort(people, (a, b) => JsMath.LocaleCompare(a.Id, b.Id));
        var places = city.Places.ToList();
        JsMath.StableSort(places, (a, b) => JsMath.LocaleCompare(a.Id, b.Id));
        return new Obj
        {
            ("bonds", bonds.Select(CanonicalBond).ToList<object?>()),
            ("cityId", city.CityId),
            ("memories", memories.Select(CanonicalMemory).ToList<object?>()),
            ("nextMemorySeq", city.NextMemorySeq),
            ("people", people.Select(CanonicalPerson).ToList<object?>()),
            ("places", places.Select(CanonicalPlace).ToList<object?>()),
            ("schemaVersion", city.SchemaVersion),
        };
    }

    static object CanonicalPerson(Person p)
    {
        var traits = new Obj();
        foreach (var key in p.Traits.Keys.OrderBy((k) => k, StringComparer.Ordinal)) traits.Add((key, p.Traits[key]));
        return new Obj { ("householdId", p.HouseholdId), ("id", p.Id), ("placeId", p.PlaceId), ("placeSinceSeconds", p.PlaceSinceSeconds), ("traits", traits) };
    }

    static object CanonicalPlace(Place p)
    {
        var o = new Obj();
        if (p.Kind == "residence" && p.HouseholdId != null) o.Add(("householdId", p.HouseholdId));
        o.Add(("id", p.Id));
        o.Add(("kind", p.Kind));
        o.Add(("name", p.Name));
        return o;
    }

    static object CanonicalBond(Bond b) => new Obj
    {
        ("affection", b.Affection), ("attraction", b.Attraction), ("compatibility", b.Compatibility), ("familiarity", b.Familiarity),
        ("firstMetPlaceId", b.FirstMetPlaceId), ("fromId", b.FromId), ("lastMetPlaceId", b.LastMetPlaceId), ("lastSimSeconds", b.LastSimSeconds),
        ("meetingCount", b.MeetingCount), ("resentment", b.Resentment), ("respect", b.Respect), ("toId", b.ToId), ("trust", b.Trust),
    };

    static object CanonicalMemory(SharedMemory m) => new Obj
    {
        ("actorId", m.ActorId), ("id", m.Id), ("intensity", m.Intensity), ("kind", m.Kind), ("note", m.Note),
        ("participantA", m.ParticipantA), ("participantB", m.ParticipantB), ("placeId", m.PlaceId), ("simSeconds", m.SimSeconds), ("valence", m.Valence),
    };

    /// <summary>`JSON.stringify(value, null, 2)`.</summary>
    static string Write(object? value, int depth)
    {
        var pad = new string(' ', (depth + 1) * 2);
        var end = new string(' ', depth * 2);
        switch (value)
        {
            case null: return "null";
            case string s: return Quote(s);
            case double d: return double.IsFinite(d) ? JsNumber.Format(d) : "null";
            case Obj o:
                if (o.Count == 0) return "{}";
                return "{\n" + string.Join(",\n", o.Select((kv) => $"{pad}{Quote(kv.Key)}: {Write(kv.Value, depth + 1)}")) + "\n" + end + "}";
            case List<object?> list:
                if (list.Count == 0) return "[]";
                return "[\n" + string.Join(",\n", list.Select((item) => pad + Write(item, depth + 1))) + "\n" + end + "]";
            default: throw new InvalidOperationException($"cannot write {value.GetType().Name}");
        }
    }

    /// <summary>A JSON string as JavaScript writes it.</summary>
    public static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(ch);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    // ── the strict reader ──

    static CityRelationships AssertCity(JsonElement value)
    {
        RecordOf(value, "City");
        AssertExactKeys(value, CITY_KEYS, "City");
        var version = value.GetProperty("schemaVersion");
        if (version.ValueKind != JsonValueKind.Number || version.GetDouble() != RELATIONSHIP_SCHEMA_VERSION)
            throw Invalid($"Unsupported relationship schema {Show(version)}; expected 1");
        var cityId = StringId(value.GetProperty("cityId"), "City id");
        var people = ArrayOf(value.GetProperty("people"), "people").Select(ParsePerson).ToList();
        var places = ArrayOf(value.GetProperty("places"), "places").Select(ParsePlace).ToList();
        var bonds = ArrayOf(value.GetProperty("bonds"), "bonds").Select(ParseBond).ToList();
        var memories = ArrayOf(value.GetProperty("memories"), "memories").Select(ParseMemory).ToList();
        var nextMemorySeq = Integer(value.GetProperty("nextMemorySeq"), "nextMemorySeq", 1);
        var city = new CityRelationships { SchemaVersion = 1, CityId = cityId, People = people, Places = places, Bonds = bonds, Memories = memories, NextMemorySeq = nextMemorySeq };
        AssertUnique(people.Select((p) => p.Id), "person");
        AssertUnique(places.Select((p) => p.Id), "place");
        AssertUnique(bonds.Select((b) => $"{b.FromId}\u0000{b.ToId}"), "bond");
        AssertUnique(memories.Select((m) => m.Id), "memory");
        var personIds = new HashSet<string>(people.Select((p) => p.Id));
        var placeIds = new HashSet<string>(places.Select((p) => p.Id));
        foreach (var person in people)
        {
            if (person.PlaceId != null && !placeIds.Contains(person.PlaceId)) throw Invalid($"{person.Id} is at unknown place {person.PlaceId}");
        }
        foreach (var bond in bonds)
        {
            if (!personIds.Contains(bond.FromId) || !personIds.Contains(bond.ToId)) throw Invalid($"Bond {bond.FromId} → {bond.ToId} names an unknown person");
            if (!placeIds.Contains(bond.FirstMetPlaceId) || !placeIds.Contains(bond.LastMetPlaceId)) throw Invalid($"Bond {bond.FromId} → {bond.ToId} names an unknown place");
            var reverse = bonds.FirstOrDefault((e) => e.FromId == bond.ToId && e.ToId == bond.FromId)
                ?? throw Invalid($"Bond {bond.FromId} → {bond.ToId} is missing its pair");
            if (reverse.Compatibility != bond.Compatibility || reverse.MeetingCount != bond.MeetingCount || reverse.FirstMetPlaceId != bond.FirstMetPlaceId
                || reverse.LastMetPlaceId != bond.LastMetPlaceId || reverse.LastSimSeconds != bond.LastSimSeconds)
                throw Invalid($"Bond {bond.FromId} → {bond.ToId} does not match its pair");
        }
        foreach (var memory in memories)
        {
            if (!personIds.Contains(memory.ParticipantA) || !personIds.Contains(memory.ParticipantB)) throw Invalid($"Memory {memory.Id} names an unknown person");
            if (!placeIds.Contains(memory.PlaceId)) throw Invalid($"Memory {memory.Id} names an unknown place");
            if (!(string.CompareOrdinal(memory.ParticipantA, memory.ParticipantB) < 0)) throw Invalid($"Memory {memory.Id} participants are out of order");
            if (memory.ActorId != memory.ParticipantA && memory.ActorId != memory.ParticipantB) throw Invalid($"Memory {memory.Id} actor is not part of it");
            var match = Regex.Match(memory.Id, "^mem-([0-9]+)$");
            var seq = match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : double.NaN;
            if (!match.Success || seq < 1 || seq >= nextMemorySeq) throw Invalid($"Memory {memory.Id} is outside nextMemorySeq");
        }
        return city;
    }

    static string Show(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => JsNumber.Format(e.GetDouble()),
        JsonValueKind.String => e.GetString()!,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        JsonValueKind.Undefined => "undefined",
        _ => "[object Object]",
    };

    static Person ParsePerson(JsonElement value)
    {
        RecordOf(value, "Person");
        AssertExactKeys(value, PERSON_KEYS, "Person");
        var placeId = value.GetProperty("placeId");
        var since = value.GetProperty("placeSinceSeconds");
        var nowhere = placeId.ValueKind == JsonValueKind.Null && since.ValueKind == JsonValueKind.Null;
        var somewhere = placeId.ValueKind == JsonValueKind.String && since.ValueKind == JsonValueKind.Number;
        if (!nowhere && !somewhere) throw Invalid("A person is either nowhere or in one place since a sim second");
        return new Person
        {
            Id = StringId(value.GetProperty("id"), "Person id"),
            HouseholdId = StringId(value.GetProperty("householdId"), "Household id"),
            Traits = ParseTraits(value.GetProperty("traits")),
            PlaceId = nowhere ? null : StringId(placeId, "Place id"),
            PlaceSinceSeconds = nowhere ? null : Minute(since, "placeSinceSeconds"),
        };
    }

    static Place ParsePlace(JsonElement value)
    {
        RecordOf(value, "Place");
        var kind = value.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString()! : null;
        if (kind == null || (kind != "residence" && !Bonds.IsSharedPlaceKind(kind))) throw Invalid("Place kind must be residence, workplace, shop, or park");
        AssertExactKeys(value, kind == "residence" ? PLACE_KEYS : PLACE_KEYS.Where((key) => key != "householdId").ToArray(), "Place");
        var nameEl = value.GetProperty("name");
        var name = nameEl.ValueKind == JsonValueKind.String ? nameEl.GetString()! : null;
        if (name == null || name.Trim().Length == 0 || name.Trim() != name) throw Invalid("Place name must be a non-empty string");
        if (kind != "residence") return new Place { Id = StringId(value.GetProperty("id"), "Place id"), Name = name, Kind = kind };
        return new Place { Id = StringId(value.GetProperty("id"), "Place id"), Name = name, Kind = "residence", HouseholdId = StringId(value.GetProperty("householdId"), "Household id") };
    }

    static Bond ParseBond(JsonElement value)
    {
        RecordOf(value, "Bond");
        AssertExactKeys(value, BOND_KEYS, "Bond");
        var fromId = StringId(value.GetProperty("fromId"), "Person id");
        var toId = StringId(value.GetProperty("toId"), "Person id");
        if (fromId == toId) throw Invalid("A bond cannot point at the same person");
        double U(string key) => Range(value.GetProperty(key), key, 0, 100);
        return new Bond
        {
            FromId = fromId, ToId = toId,
            Affection = U("affection"), Trust = U("trust"), Attraction = U("attraction"), Respect = U("respect"),
            Familiarity = U("familiarity"), Resentment = U("resentment"), Compatibility = U("compatibility"),
            MeetingCount = Integer(value.GetProperty("meetingCount"), "meetingCount", 0),
            FirstMetPlaceId = StringId(value.GetProperty("firstMetPlaceId"), "Place id"),
            LastMetPlaceId = StringId(value.GetProperty("lastMetPlaceId"), "Place id"),
            LastSimSeconds = Minute(value.GetProperty("lastSimSeconds"), "lastSimSeconds"),
        };
    }

    static SharedMemory ParseMemory(JsonElement value)
    {
        RecordOf(value, "Memory");
        AssertExactKeys(value, MEMORY_KEYS, "Memory");
        var kindEl = value.GetProperty("kind");
        var kind = kindEl.ValueKind == JsonValueKind.String ? kindEl.GetString()! : null;
        if (kind == null || !Bonds.INTERACTION_RULES.ContainsKey(kind)) throw Invalid("Memory kind is unknown");
        var noteEl = value.GetProperty("note");
        var note = noteEl.ValueKind == JsonValueKind.String ? noteEl.GetString()! : null;
        if (note == null || note.Trim().Length == 0) throw Invalid("Memory note must be a non-empty string");
        return new SharedMemory
        {
            Id = StringId(value.GetProperty("id"), "Memory id"),
            ParticipantA = StringId(value.GetProperty("participantA"), "Person id"),
            ParticipantB = StringId(value.GetProperty("participantB"), "Person id"),
            ActorId = StringId(value.GetProperty("actorId"), "Person id"),
            PlaceId = StringId(value.GetProperty("placeId"), "Place id"),
            Kind = kind,
            SimSeconds = Minute(value.GetProperty("simSeconds"), "simSeconds"),
            Valence = Range(value.GetProperty("valence"), "valence", -1, 1),
            Intensity = Range(value.GetProperty("intensity"), "intensity", 0, 100),
            Note = note,
        };
    }

    static OrderedMap<double> ParseTraits(JsonElement value)
    {
        RecordOf(value, "Traits");
        var traits = new OrderedMap<double>();
        foreach (var p in value.EnumerateObject().OrderBy((p) => p.Name, StringComparer.Ordinal))
        {
            StringId(p.Name, "Trait name");
            if (p.Value.ValueKind != JsonValueKind.Number || p.Value.GetDouble() is var t && (t < -1 || t > 1)) throw Invalid($"Trait {p.Name} must be from -1 to 1");
            traits[p.Name] = p.Value.GetDouble();
        }
        return traits;
    }

    static void RecordOf(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.Object) throw Invalid($"{label} must be an object");
    }

    static IEnumerable<JsonElement> ArrayOf(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.Array) throw Invalid($"{label} must be an array");
        return value.EnumerateArray().ToList();
    }

    static void AssertExactKeys(JsonElement record, string[] allowed, string label)
    {
        var keys = record.EnumerateObject().Select((p) => p.Name).ToList();
        foreach (var key in keys)
        {
            if (!allowed.Contains(key)) throw Invalid($"{label} has unknown field {key}");
        }
        foreach (var key in allowed)
        {
            if (!keys.Contains(key)) throw Invalid($"{label} is missing {key}");
        }
    }

    static void AssertUnique(IEnumerable<string> ids, string label)
    {
        var seen = new HashSet<string>();
        foreach (var id in ids)
        {
            if (!seen.Add(id)) throw Invalid($"Duplicate {label} {id}");
        }
    }

    static string StringId(JsonElement value, string label) =>
        StringId(value.ValueKind == JsonValueKind.String ? value.GetString() : null, label);

    static string StringId(string? value, string label)
    {
        if (value == null || value.Length == 0 || value.Length > 80 || value.Trim() != value)
            throw Invalid($"{label} must be a non-empty id up to 80 characters");
        if (value.Any((ch) => ch <= '\u001f')) throw Invalid($"{label} cannot contain control characters");
        return value;
    }

    static double Minute(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.Number || value.GetDouble() < 0) throw Invalid($"{label} must be a non-negative finite number");
        return value.GetDouble();
    }

    static double Integer(JsonElement value, string label, double min)
    {
        if (value.ValueKind != JsonValueKind.Number || !JsMath.IsInteger(value.GetDouble()) || value.GetDouble() < min)
            throw Invalid($"{label} must be an integer >= {JsNumber.Format(min)}");
        return value.GetDouble();
    }

    static double Range(JsonElement value, string label, double min, double max)
    {
        if (value.ValueKind != JsonValueKind.Number || value.GetDouble() < min || value.GetDouble() > max)
            throw Invalid($"{label} must be from {JsNumber.Format(min)} to {JsNumber.Format(max)}");
        return value.GetDouble();
    }

    const double RELATIONSHIP_SCHEMA_VERSION = 1;
}
