using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/look-fixture.ts: a small catalogue exercising channels, variants, clears, hats, sided jewellery, a planned item and the tattoo/detail slots.</summary>
public static class LookFixture
{
    static CatalogueItem Base(string id, string slot, string label, Wear wear, params Channel[] channels) => new()
    {
        Id = id, Slot = slot, Label = label, Status = "live", Occasions = null, Moods = new List<string>(), Lean = "any", Formality = 1,
        Wear = wear, Channels = channels.ToList(), Icon = new IconSpec { Kind = "glyph", Glyph = "x" },
    };

    public static Wear W(params (string Key, object Value)[] pairs)
    {
        var wear = new Wear();
        foreach (var (k, v) in pairs) wear.Add(new KeyValuePair<string, object>(k, v));
        return wear;
    }

    static Channel Ch(string id, string key, string label, string set, string def) => new() { Id = id, Key = key, Label = label, SwatchSet = set, Default = def };

    public static List<CatalogueItem> Items() => new()
    {
        Fix(Base("top.fixture-tee", "top", "Fixture tee", W(("topStyle", "tee")),
            Ch("primary", "top", "Main", "cloth", "#111111"), Ch("accent", "topAccent", "Trim", "cloth", "#222222")), (item) =>
        {
            item.Variants = new List<VariantAxis>
            {
                new() { Id = "print", Label = "Print", Default = "none", Options = new() { new() { Id = "none", Label = "Plain", Wear = W(("print", "none")) }, new() { Id = "dots", Label = "Dots", Wear = W(("print", "dots")) } } },
                new() { Id = "sleeve", Label = "Sleeves", Default = "std", Options = new() { new() { Id = "std", Label = "Short", Wear = W() }, new() { Id = "long", Label = "Long", Status = "planned", Wear = W(("topSleeve", "long")) } } },
            };
            item.Clears = new List<string> { "full", "belt" };
        }),
        Fix(Base("full.fixture-gown", "full", "Fixture gown", W(("topStyle", "dress"), ("bottomStyle", "leggings")), Ch("primary", "top", "Main", "cloth", "#333333")),
            (item) => item.Clears = new List<string> { "top", "bottom" }),
        Fix(Base("hat.fixture-knit", "hat", "Fixture knit", W(("hat", "knit")), Ch("primary", "hatColor", "Main", "knit", "#444444")), (item) => item.HatHair = "compact"),
        Fix(Base("hat.none", "hat", "No hat", W()), (item) => item.None = true),
        Base("ear.fixture-drop", "earL", "Drop", W(("earL", "drop")), Ch("metal", "earLColor", "Metal", "metal", "#c9ccd2")),
        Fix(Base("pierce.fixture-stud", "noseL", "Stud", W(("noseL", "stud"))), (item) => item.Status = "planned"),
        Base("tattoo.fixture-rose", "tattoo", "Rose", W(), Ch("ink", "faceArtColor", "Ink", "ink", "#1a1a1a")),
        Base("detail.fixture-mole", "moles", "Moles", W(), Ch("primary", "faceArtColor", "Colour", "skin", "#3a2a20")),
        Base("makeup.fixture-shadow", "shadow", "Wash", W(("shadowStyle", "wash")), Ch("primary", "shadowColor", "Colour", "shadow", "#8a6a5a")),
        // a broken recipe that tries to write a shape key: the projection must ignore it
        Base("belt.fixture-wide", "belt", "Wide", W(("belt", "black"), ("weight", 0.99))),
    };

    static CatalogueItem Fix(CatalogueItem item, Action<CatalogueItem> change)
    {
        change(item);
        return item;
    }

    public static readonly Catalogue FIXTURE = Make();

    static Catalogue Make()
    {
        var sets = new OrderedMap<List<Swatch>>();
        foreach (var id in LookData.SWATCHES.Keys) sets[id] = new List<Swatch>();
        return new Catalogue(Items(), sets);
    }

    /// <summary>A deterministic next() for tests.</summary>
    public static Func<double> Seq(double seed)
    {
        var s = (uint)(long)seed;
        if (s == 0) s = 1;
        return () =>
        {
            s = unchecked(s * 1664525u + 1013904223u);
            return s / 4294967296.0;
        };
    }

    public static Func<double> Stream(double seed) => new RngStream(seed).Next;
}

/// <summary>test/look-check.ts: a strict structural check of a LookV2 against the catalogue.</summary>
public static class LookCheck
{
    static readonly Regex[] DENY =
    {
        new(@"\bsims?\b", RegexOptions.IgnoreCase), new(@"\bcas\b", RegexOptions.IgnoreCase), new(@"create[- ]a[- ]sim", RegexOptions.IgnoreCase),
        new("plumbob", RegexOptions.IgnoreCase), new("simoleon", RegexOptions.IgnoreCase), new(@"\bmaxis\b", RegexOptions.IgnoreCase),
        new(@"\bllama\b", RegexOptions.IgnoreCase), new("sul sul", RegexOptions.IgnoreCase), new(@"\bsimlish\b", RegexOptions.IgnoreCase),
        new("willow ?creek", RegexOptions.IgnoreCase), new("oasis springs", RegexOptions.IgnoreCase), new("newcrest", RegexOptions.IgnoreCase),
        new(@"\bwoohoo\b", RegexOptions.IgnoreCase), new(@"\bbuild mode\b", RegexOptions.IgnoreCase), new(@"\bgallery\b", RegexOptions.IgnoreCase),
        new(@"\bmoodlet", RegexOptions.IgnoreCase), new(@"\bcc\b", RegexOptions.IgnoreCase), new(@"\bea\b", RegexOptions.IgnoreCase),
        new("electronic arts", RegexOptions.IgnoreCase),
    };

    public static bool Denied(string text) => DENY.Any((re) => re.IsMatch(text));

    public static List<string> PickIssues(Pick? pick, string slot, Catalogue cat, string path, bool liveOnly)
    {
        var output = new List<string>();
        if (pick == null) return output;
        if (!cat.ById.TryGetValue(pick.Id, out var item)) return new List<string> { $"{path}: unknown item {pick.Id}" };
        if (item.Slot != slot) output.Add($"{path}: {pick.Id} is a {item.Slot}, not {slot}");
        if (liveOnly && !Support.ItemLive(item, pick.V)) output.Add($"{path}: {pick.Id} is not live");
        foreach (var (ch, hex) in pick.C ?? new OrderedMap<string>())
        {
            if (!Appearances.IsColor(hex)) output.Add($"{path}.c.{ch}: bad colour {hex}");
            if (!item.Channels.Any((c) => c.Id == ch)) output.Add($"{path}.c.{ch}: no such channel on {pick.Id}");
        }
        foreach (var (axis, opt) in pick.V ?? new OrderedMap<string>())
        {
            var a = item.Variants?.FirstOrDefault((x) => x.Id == axis);
            if (a == null || !a.Options.Any((o) => o.Id == opt)) output.Add($"{path}.v.{axis}: unknown option {opt}");
        }
        return output;
    }

    public static List<string> OutfitIssues(Outfit o, Catalogue cat, string path, bool liveOnly)
    {
        var output = new List<string>();
        foreach (var (slot, pick) in o.Wear)
        {
            if (!LookSlots.GARMENT_SLOTS.Contains(slot)) output.Add($"{path}.wear.{slot}: not a garment slot");
            output.AddRange(PickIssues(pick, slot, cat, $"{path}.wear.{slot}", liveOnly));
        }
        foreach (var (slot, pick) in o.Acc)
        {
            if (!LookSlots.ACCESSORY_SLOTS.Contains(slot)) output.Add($"{path}.acc.{slot}: not an accessory slot");
            output.AddRange(PickIssues(pick, slot, cat, $"{path}.acc.{slot}", liveOnly));
        }
        var w = o.Wear;
        if (w.Get("full") != null && (w.Get("top") != null || w.Get("bottom") != null)) output.Add($"{path}: full with separates");
        if (w.Get("full") == null && !(w.Get("top") != null && w.Get("bottom") != null)) output.Add($"{path}: not dressed (needs top and bottom, or full)");
        if (w.Get("shoes") == null) output.Add($"{path}: no shoes");
        return output;
    }

    public static List<string> LookIssues(LookV2 look, Catalogue cat, bool liveOnly = true)
    {
        var output = new List<string>();
        if (look.V != 2) output.Add("v");
        var p = look.Person;
        foreach (var key in ShapeKeys.SHAPE_KEYS)
        {
            if (!p.Shape.TryGetValue(key, out var v) || !(v >= 0 && v <= 1)) output.Add($"shape.{key}: {v}");
        }
        if (!Appearances.IsColor(p.Skin.Tone) || !(p.Skin.Shade >= 0 && p.Skin.Shade <= 1)) output.Add("skin");
        if (!Appearances.IsColor(p.Eyes.Iris) || (p.Eyes.IrisR != null && !Appearances.IsColor(p.Eyes.IrisR))) output.Add("eyes");
        if (!Appearances.IsColor(p.HairColor.Base)) output.Add("hairColor");
        output.AddRange(PickIssues(p.Hair, "hair", cat, "person.hair", liveOnly));
        output.AddRange(PickIssues(p.Brows, "brows", cat, "person.brows", liveOnly));
        output.AddRange(PickIssues(p.FacialHair, "facialHair", cat, "person.facialHair", liveOnly));
        foreach (var (layer, l) in p.Makeup)
        {
            output.AddRange(PickIssues(l, layer, cat, $"person.makeup.{layer}", liveOnly));
            if (l != null && !(l.Amount >= 0 && l.Amount <= 1)) output.Add($"person.makeup.{layer}.amount");
        }
        foreach (var (slot, l) in p.Details) output.AddRange(PickIssues(l, slot, cat, $"person.details.{slot}", liveOnly));
        foreach (var (zone, t) in p.Tattoos) output.AddRange(PickIssues(t, "tattoo", cat, $"person.tattoos.{zone}", liveOnly));
        if (p.Tattoos.Count > LookSlots.MAX_TATTOOS) output.Add("too many tattoos");
        foreach (var (slot, pick) in p.Piercings) output.AddRange(PickIssues(pick, slot, cat, $"person.piercings.{slot}", liveOnly));
        foreach (var occ in LookSlots.OCCASIONS)
        {
            var list = look.Outfits.Get(occ);
            if (list == null || list.Count < LookSlots.MIN_OUTFITS || list.Count > LookSlots.MAX_OUTFITS)
            {
                output.Add($"outfits.{occ}: count");
                continue;
            }
            var ids = new HashSet<string>();
            for (var i = 0; i < list.Count; i++)
            {
                if (!ids.Add(list[i].Id)) output.Add($"outfits.{occ}[{i}]: duplicate id");
                output.AddRange(OutfitIssues(list[i], cat, $"outfits.{occ}[{i}]", liveOnly));
            }
        }
        return output;
    }

    /// <summary>This checker's issues, plus validateLook's.</summary>
    public static List<string> ValidIssues(LookV2 look, Catalogue cat)
    {
        var output = LookIssues(look, cat);
        output.AddRange(LookValidate.ValidateLook(look, cat).Issues.Select((i) => $"validateLook {i.Path}: {i.Code}"));
        return output;
    }

    /// <summary>`toEqual`: the same JSON, keys in any order.</summary>
    public static string Canon(object? value)
    {
        if (value == null) return "null";
        var node = JsonNode.Parse(JsonSerializer.Serialize(value, value.GetType(), JsJson.Options));
        return Sort(node)?.ToJsonString() ?? "null";
    }

    static JsonNode? Sort(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy((kv) => kv.Key, StringComparer.Ordinal).Select((kv) => new KeyValuePair<string, JsonNode?>(kv.Key, Sort(kv.Value)))),
        JsonArray a => new JsonArray(a.Select(Sort).ToArray()),
        null => null,
        _ => node.DeepClone(),
    };
}
