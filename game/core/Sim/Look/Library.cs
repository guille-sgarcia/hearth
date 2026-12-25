using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>library.ts LibraryStore: where the library's one JSON text lives.</summary>
public interface ILibraryStore
{
    string? Read();
    void Write(string text);
}

/// <summary>
/// The library kept in two places: the save slot (the world's <c>looks</c>) and the player's own file.
/// It reads the slot when the save has one (a save carries its looks to another machine), else the
/// file; it writes both.
/// </summary>
public sealed class SlotLibraryStore : ILibraryStore
{
    readonly ILibraryStore file;
    string? slot;
    readonly Action<string> keep;

    /// <param name="slot">The save's library text now (null when the save has none).</param>
    /// <param name="keep">Puts new text in the save slot (on the sim's thread, in the game).</param>
    public SlotLibraryStore(ILibraryStore file, string? slot, Action<string> keep)
    {
        this.file = file;
        this.slot = slot;
        this.keep = keep;
    }

    public string? Read() => slot ?? file.Read();

    public void Write(string text)
    {
        slot = text;
        keep(text);
        try { file.Write(text); }
        catch (Exception) { /* the slot still has it */ }
    }
}

/// <summary>A store over a key-value storage (localStorage in the browser; the Godot side passes its own). Null storage reads empty and refuses writes.</summary>
public sealed class StorageStore : ILibraryStore
{
    readonly IDictionary<string, string>? storage;
    readonly string key;

    public StorageStore(IDictionary<string, string>? storage, string key = LookLibrary.LIBRARY_KEY)
    {
        this.storage = storage;
        this.key = key;
    }

    public string? Read() => storage != null && storage.TryGetValue(key, out var text) ? text : null;

    public void Write(string text)
    {
        if (storage == null) throw new InvalidOperationException("No storage is available in this browser.");
        storage[key] = text;
    }
}

/// <summary>types.ts SavedLook: kind "person" (Look, DisplayName?), "outfit" (Occasion, Outfit without id) or "styled" (Styled).</summary>
public sealed class SavedLook : JsObject
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string SavedAt { get; set; } = "";
    public LookV2? Look { get; set; }
    public string? DisplayName { get; set; }
    public string? Occasion { get; set; }
    public OutfitPart? Outfit { get; set; }
    public StyledLook? Styled { get; set; }

    public static SavedLook Person(string name, LookV2 look, string? displayName = null) =>
        new() { Kind = "person", Name = name, Look = look, DisplayName = displayName };

    public static SavedLook OfOutfit(string name, string occasion, OutfitPart outfit) =>
        new() { Kind = "outfit", Name = name, Occasion = occasion, Outfit = outfit };

    public static SavedLook OfStyled(string name, StyledLook styled) =>
        new() { Kind = "styled", Name = name, Styled = styled };
}

/// <summary>An import that could not be used: the words to show the player.</summary>
public sealed record LibraryError(string Error);

/// <summary>
/// library.ts: the player's saved looks (people, outfits, styles), kept as one JSON text under
/// LIBRARY_KEY. Reading never throws: broken entries are dropped, a broken store reads as empty.
/// </summary>
public static class LookLibrary
{
    public const string LIBRARY_KEY = "hearth.looks.v1";
    const string PREFIX = "hearth-look:";
    static readonly string[] KINDS = { "person", "outfit", "styled" };

    static bool IsObj(JsonNode? v) => v is JsonObject;

    static bool IsStr(JsonNode? v) => v is JsonValue value && value.GetValueKind() == JsonValueKind.String;

    static string? Str(JsonNode? v) => IsStr(v) ? v!.GetValue<string>() : null;

    static bool IsColor(JsonNode? v) => Appearances.IsColor(Str(v));

    // ── structural checks ──

    static bool PickOk(JsonNode? raw, string slot, Catalogue cat)
    {
        if (raw is not JsonObject o || Str(o["id"]) is not { } id) return false;
        if (!cat.ById.TryGetValue(id, out var item) || item.Slot != slot) return false;
        if (o.ContainsKey("c") && (o["c"] is not JsonObject c || !c.All((kv) => IsColor(kv.Value)))) return false;
        if (o.ContainsKey("v") && (o["v"] is not JsonObject v || !v.All((kv) => IsStr(kv.Value)))) return false;
        return true;
    }

    static bool OutfitOk(JsonNode? raw, Catalogue cat)
    {
        if (raw is not JsonObject o || o["wear"] is not JsonObject wear || o["acc"] is not JsonObject acc) return false;
        foreach (var (slot, pick) in wear)
        {
            if (!LookSlots.GARMENT_SLOTS.Contains(slot) || !PickOk(pick, slot, cat)) return false;
        }
        foreach (var (slot, pick) in acc)
        {
            if (!LookSlots.ACCESSORY_SLOTS.Contains(slot) || !PickOk(pick, slot, cat)) return false;
        }
        bool Truthy(string key) => wear[key] != null;
        var dressed = Truthy("full") ? !Truthy("top") && !Truthy("bottom") : Truthy("top") && Truthy("bottom");
        if (!dressed || !Truthy("shoes")) return false;
        if (o.ContainsKey("hair") && !PickOk(o["hair"], "hair", cat)) return false;
        if (o.ContainsKey("name") && !IsStr(o["name"])) return false;
        return true;
    }

    /// <summary>A light structural check of a whole look.</summary>
    public static bool LookLooksSound(JsonNode? raw, Catalogue cat)
    {
        if (raw is not JsonObject o || !IsTwo(o["v"]) || o["person"] is not JsonObject p || o["outfits"] is not JsonObject outfits) return false;
        if (Str(p["frame"]) is not ("feminine" or "masculine")) return false;
        if (p["shape"] is not JsonObject shape || !ShapeKeys.SHAPE_KEYS.All((k) => shape[k] is JsonValue v && v.GetValueKind() == JsonValueKind.Number)) return false;
        if (p["skin"] is not JsonObject skin || !IsColor(skin["tone"]) || p["eyes"] is not JsonObject eyes || !IsColor(eyes["iris"])) return false;
        if (!PickOk(p["hair"], "hair", cat) || p["hairColor"] is not JsonObject hc || !IsColor(hc["base"])) return false;
        if (!PickOk(p["brows"], "brows", cat)) return false;
        foreach (var occ in LookSlots.OCCASIONS)
        {
            if (outfits[occ] is not JsonArray list || list.Count == 0 || !list.All((x) => OutfitOk(x, cat) && IsStr(x!["id"]))) return false;
        }
        return true;
    }

    static bool IsTwo(JsonNode? v) => v is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.GetValue<double>() == 2;

    static bool StyledOk(JsonNode? raw, Catalogue cat)
    {
        if (raw is not JsonObject o || !IsStr(o["id"]) || !IsStr(o["label"]) || o["moods"] is not JsonArray || o["outfits"] is not JsonObject outfits) return false;
        if (o.ContainsKey("hair") && !PickOk(o["hair"], "hair", cat)) return false;
        foreach (var (occ, outfit) in outfits)
        {
            if (!LookSlots.OCCASIONS.Contains(occ) || !OutfitOk(outfit, cat)) return false;
        }
        return true;
    }

    static LookV2? CheckPerson(JsonNode? raw, Catalogue cat)
    {
        try
        {
            // The validator repairs small damage; an entry without a person or outfits at all is junk, not a look.
            if (raw is not JsonObject o || !IsTwo(o["v"]) || o["person"] is not JsonObject || o["outfits"] is not JsonObject) return null;
            var look = JsonSerializer.Deserialize<LookV2>(raw.ToJsonString(), JsJson.Lenient);
            var (value, issues) = LookValidate.ValidateLook(look, cat);
            var fatal = issues.Any((i) => i.Code == "bad-version" || (i.Code == "not-object" && (i.Path == "" || i.Path == "person" || i.Path == "outfits")));
            return fatal ? null : value;
        }
        catch (Exception)
        {
            return LookLooksSound(raw, cat) ? JsJson.Parse<LookV2>(raw!.ToJsonString()) : null;
        }
    }

    /// <summary>One entry, checked and deep-copied; null when it cannot be used.</summary>
    public static SavedLook? CheckEntry(JsonNode? raw, Catalogue cat)
    {
        if (raw is not JsonObject o || Str(o["id"]) is not { } id || Str(o["name"]) is not { } name || Str(o["savedAt"]) is not { } savedAt) return null;
        var kind = Str(o["kind"]);
        if (kind == null || !KINDS.Contains(kind)) return null;
        var head = new SavedLook { Kind = kind, Id = id, Name = name, SavedAt = savedAt };
        try
        {
            if (kind == "person")
            {
                var look = CheckPerson(o["look"], cat);
                if (look == null) return null;
                head.Look = look;
                head.DisplayName = Str(o["displayName"]);
                return head;
            }
            if (kind == "outfit")
            {
                if (Str(o["occasion"]) is not { } occasion || !LookSlots.OCCASIONS.Contains(occasion) || !OutfitOk(o["outfit"], cat)) return null;
                head.Occasion = occasion;
                head.Outfit = JsJson.Parse<OutfitPart>(o["outfit"]!.ToJsonString());
                return head;
            }
            if (!StyledOk(o["styled"], cat)) return null;
            head.Styled = JsJson.Parse<StyledLook>(o["styled"]!.ToJsonString());
            return head;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    // ── store ──

    static List<JsonNode?> ReadRaw(ILibraryStore store)
    {
        try
        {
            var text = store.Read();
            if (string.IsNullOrEmpty(text)) return new List<JsonNode?>();
            var parsed = JsonNode.Parse(text);
            if (parsed is JsonArray list) return list.ToList();
            if (parsed is JsonObject o && o["looks"] is JsonArray looks) return looks.ToList();
            return new List<JsonNode?>();
        }
        catch (Exception)
        {
            return new List<JsonNode?>();
        }
    }

    static void WriteAll(ILibraryStore store, IEnumerable<JsonNode?> looks)
    {
        var array = new JsonArray(looks.Select((x) => x?.DeepClone()).ToArray());
        store.Write(new JsonObject { ["v"] = 1, ["looks"] = array }.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    /// <summary>Validates; drops broken entries; never throws.</summary>
    public static List<SavedLook> LoadLibrary(ILibraryStore store, Catalogue cat)
    {
        var output = new List<SavedLook>();
        var seen = new HashSet<string>();
        foreach (var raw in ReadRaw(store))
        {
            var entry = CheckEntry(raw, cat);
            if (entry != null && seen.Add(entry.Id)) output.Add(entry);
        }
        return output;
    }

    static string Base36(long n)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (n == 0) return "0";
        var sb = new StringBuilder();
        while (n > 0)
        {
            sb.Insert(0, digits[(int)(n % 36)]);
            n /= 36;
        }
        return sb.ToString();
    }

    /// <summary>Adds an entry (kind, name and its payload; the id and time are made here) and writes the library. Throws if the store cannot be written.</summary>
    public static SavedLook SaveToLibrary(ILibraryStore store, SavedLook e, DateTimeOffset now)
    {
        var existing = ReadRaw(store);
        var ids = new HashSet<string>(existing.OfType<JsonObject>().Select((x) => Str(x["id"])).OfType<string>());
        var @base = $"{e.Kind}-{Base36(now.ToUnixTimeMilliseconds())}";
        var id = @base;
        for (var n = 2; ids.Contains(id); n++) id = $"{@base}-{n}";
        var entry = JsJson.Clone(e);
        entry.Id = id;
        entry.SavedAt = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        JsJson.WithKeys(entry, OrderOf(entry));
        entry = JsJson.Clone(entry);
        existing.Add(JsonNode.Parse(JsJson.Stringify(entry)));
        WriteAll(store, existing);
        return entry;
    }

    /// <summary>`{ ...e, id, savedAt }`: the caller's keys first, then id and time.</summary>
    static string[] OrderOf(SavedLook e)
    {
        var keys = new List<string> { "kind", "name" };
        if (e.Kind == "person")
        {
            keys.Add("look");
            if (e.DisplayName != null) keys.Add("displayName");
        }
        else if (e.Kind == "outfit") keys.AddRange(new[] { "occasion", "outfit" });
        else keys.Add("styled");
        keys.AddRange(new[] { "id", "savedAt" });
        return keys.ToArray();
    }

    public static void RemoveFromLibrary(ILibraryStore store, string id)
    {
        var existing = ReadRaw(store);
        var kept = existing.Where((x) => !(x is JsonObject o && Str(o["id"]) == id)).ToList();
        if (kept.Count != existing.Count) WriteAll(store, kept);
    }

    // ── text export ──

    /// <summary>"hearth-look:" + base64url(JSON).</summary>
    public static string ExportLook(SavedLook e)
    {
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsJson.Stringify(e)));
        return PREFIX + b64.Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>The entry, or a <see cref="LibraryError"/> with the words to show.</summary>
    public static object ImportLook(string? text, Catalogue cat)
    {
        var trimmed = (text ?? "").Trim();
        if (!trimmed.StartsWith(PREFIX, StringComparison.Ordinal)) return new LibraryError("That text is not a saved look.");
        JsonNode? raw;
        try
        {
            var b64 = trimmed.Substring(PREFIX.Length).Replace('-', '+').Replace('_', '/');
            b64 += new string('=', (4 - b64.Length % 4) % 4);
            var bytes = Convert.FromBase64String(b64);
            var json = new UTF8Encoding(false, true).GetString(bytes);
            raw = JsonNode.Parse(json);
        }
        catch (Exception)
        {
            return new LibraryError("That saved look is damaged and cannot be read.");
        }
        return (object?)CheckEntry(raw, cat) ?? new LibraryError("That saved look uses pieces this game does not have.");
    }

    /// <summary>The style of what the person wears now: hair, colour, facial hair, makeup and that outfit.</summary>
    public static StyledLook StyledFrom(LookV2 look, Wearing at)
    {
        var p = look.Person;
        var outfit = LookProject.OutfitOf(look, at);
        var occasion = LookSlots.OCCASIONS.Contains(at.Occasion) ? at.Occasion : "everyday";
        var makeup = p.Makeup.Clone((v) => v);
        foreach (var (layer, value) in outfit.Makeup ?? new OrderedMap<Layer?>())
        {
            if (value == null) makeup.Remove(layer);
            else makeup[layer] = value;
        }
        var rest = OutfitPart.Of(outfit);
        rest.Hair = null;
        rest.Makeup = null;
        JsJson.DeleteKey(rest, "hair");
        JsJson.DeleteKey(rest, "makeup");
        var styled = new StyledLook
        {
            Id = $"mine.{occasion}",
            Label = outfit.Name ?? "My style",
            Frames = new List<string> { p.Frame },
            Moods = new List<string>(),
            Hair = outfit.Hair ?? p.Hair,
            HairColor = p.HairColor,
            Makeup = makeup,
            Outfits = new OrderedMap<OutfitPart> { [occasion] = rest },
        };
        styled.SetFacialHair(p.FacialHair);
        return JsJson.Clone(styled);
    }
}
