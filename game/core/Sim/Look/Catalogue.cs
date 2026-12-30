using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>A flat recipe (`Partial&lt;RenderLook&gt;`): render keys to a string or a number, in authored order.</summary>
public sealed class Wear : List<KeyValuePair<string, object>>
{
}

public sealed record Swatch(string Key, string Hex, string Family);

/// <summary>types.ts IconSpec: kind "garment" (shape, sleeve?, length?), "hair" (style), "glyph" (glyph) or "thumb" (file).</summary>
public sealed class IconSpec
{
    public string Kind = "glyph";
    public string? Shape;
    public double? Sleeve;
    public double? Length;
    public string? Style;
    public string? Glyph;
    public string? File;
}

public sealed class Channel
{
    public string Id = "";
    public string Key = "";
    public string Label = "";
    /// <summary>A named swatch set, or null when <see cref="SwatchList"/> holds the hexes.</summary>
    public string? SwatchSet;
    public List<string>? SwatchList;
    public string Default = "";
}

public sealed class VariantOption
{
    public string Id = "";
    public string Label = "";
    public string? Status;
    public Wear Wear = new();
    /// <summary>support.ts optionLive, precomputed.</summary>
    public bool Live;
}

public sealed class VariantAxis
{
    public string Id = "";
    public string Label = "";
    public string Default = "";
    public List<VariantOption> Options = new();
}

/// <summary>types.ts CatalogueItem.</summary>
public sealed class CatalogueItem
{
    public string Id = "";
    public string Slot = "";
    public string Label = "";
    public string Status = "live";
    /// <summary>Null means "all".</summary>
    public List<string>? Occasions;
    public List<string> Moods = new();
    public List<string>? Facets;
    public string Lean = "any";
    public double Formality;
    public Wear Wear = new();
    public List<Channel> Channels = new();
    public List<VariantAxis>? Variants;
    public List<string>? Clears;
    public string? HatHair;
    public double? Weight;
    /// <summary>Extra search words.</summary>
    public List<string>? Words;
    public IconSpec Icon = new();
    public bool V1;
    public bool None;
    /// <summary>support.ts itemLive(item) with every axis at its default, precomputed.</summary>
    public bool Live;
    /// <summary>support.ts: status live and the base wear writes only live keys.</summary>
    public bool WearLive;
}

/// <summary>types.ts Catalogue, built as catalogue/index.ts makeCatalogue builds it.</summary>
public sealed class Catalogue
{
    public IReadOnlyList<CatalogueItem> Items { get; }
    public IReadOnlyDictionary<string, CatalogueItem> ById { get; }
    public OrderedMap<List<CatalogueItem>> BySlot { get; } = new();
    public OrderedMap<List<Swatch>> Sets { get; }
    readonly Dictionary<string, CatalogueItem> nones = new();

    /// <summary>catalogue/index.ts makeCatalogue. <paramref name="markLive"/> fills each item's live flags from support.ts (the generated catalogue has them already).</summary>
    public Catalogue(IReadOnlyList<CatalogueItem> items, OrderedMap<List<Swatch>> sets, bool markLive = true)
    {
        var byId = new Dictionary<string, CatalogueItem>();
        foreach (var item in items)
        {
            if (markLive) Support.MarkLive(item);
            if (byId.ContainsKey(item.Id)) throw new InvalidOperationException($"duplicate catalogue id {item.Id}");
            byId[item.Id] = item;
            var list = BySlot.Get(item.Slot);
            if (list == null) BySlot[item.Slot] = list = new List<CatalogueItem>();
            list.Add(item);
        }
        foreach (var slot in BySlot.Keys)
        {
            var list = BySlot[slot];
            JsMath.StableSort(list, (a, b) => (b.None ? 1 : 0) - (a.None ? 1 : 0));
            var none = list.FirstOrDefault(item => item.None);
            if (none != null) nones[slot] = none;
        }
        // Object.freeze(items): the list cannot be changed (the items themselves are plain classes).
        Items = Array.AsReadOnly(items.ToArray());
        ById = byId;
        Sets = sets;
    }

    public CatalogueItem? None(string slot) => nones.TryGetValue(slot, out var item) ? item : null;

    public List<CatalogueItem> SlotItems(string slot) => BySlot.Get(slot) ?? new List<CatalogueItem>();

    /// <summary>The hex colours a channel offers (a named swatch set or an inline list).</summary>
    public IReadOnlyList<string> ChannelSwatches(string? set, IReadOnlyList<string>? list) =>
        set != null ? (Sets.Get(set) ?? new List<Swatch>()).Select(s => s.Hex).ToList() : list ?? (IReadOnlyList<string>)Array.Empty<string>();
}

/// <summary>
/// catalogue/renames.ts: old item id → new id. Removing a shipped id is only allowed through an
/// entry here, so saves and library entries that name it still resolve. Empty today.
/// </summary>
public static class LookRenames
{
    public static readonly IReadOnlyDictionary<string, string> RENAMES = new Dictionary<string, string>();

    /// <summary>Follows renames to the current id (cycles stop where they repeat).</summary>
    public static string ResolveId(string id)
    {
        var current = id;
        var seen = new HashSet<string>();
        while (RENAMES.TryGetValue(current, out var next) && seen.Add(current)) current = next;
        return current;
    }
}

/// <summary>The generated look data (LookData.g.json) and the catalogue built from it.</summary>
public static class LookData
{
    static readonly Lazy<Loaded> DATA = new(Load);

    sealed class Loaded
    {
        public Catalogue Catalogue = null!;
        public Catalogue Generated = null!;
        public List<CatalogueItem> Bridge = null!;
        public OrderedMap<object> DefaultRender = null!;
        public List<(string Key, double Default)> ShapeKeys = null!;
        public List<string> BodyKeysV1 = null!;
        public List<string> FaceKeysV1 = null!;
        public HashSet<string> ColourMayBeEmpty = null!;
        public List<ShapeDef> ShapeDefs = null!;
        public HashSet<string> LiveKeys = null!;
        public HashSet<string> LiveFast = null!;
        public OrderedMap<string> KeyStage = null!;
        public List<string> NaturalHair = null!;
        public List<ShapePreset> BodyPresets = null!;
        public List<ShapePreset> FacePresets = null!;
        public List<ShapePreset> FeaturePresets = null!;
        public List<StyledLook> StyledLooks = null!;
    }

    /// <summary>The swatch sets alone (for catalogues built in tests).</summary>
    public static OrderedMap<List<Swatch>> SWATCHES => DATA.Value.Catalogue.Sets;
    public static IReadOnlyList<ShapeDef> SHAPE_DEFS => DATA.Value.ShapeDefs;
    public static IReadOnlySet<string> LIVE_KEYS => DATA.Value.LiveKeys;
    public static IReadOnlySet<string> LIVE_FAST => DATA.Value.LiveFast;
    public static OrderedMap<string> KEY_STAGE => DATA.Value.KeyStage;
    public static IReadOnlyList<string> NATURAL_HAIR => DATA.Value.NaturalHair;
    public static IReadOnlyList<ShapePreset> BODY_PRESETS => DATA.Value.BodyPresets;
    public static IReadOnlyList<ShapePreset> FACE_PRESETS => DATA.Value.FacePresets;
    public static IReadOnlyList<ShapePreset> FEATURE_PRESETS => DATA.Value.FeaturePresets;
    public static IReadOnlyList<StyledLook> STYLED_LOOKS => DATA.Value.StyledLooks;

    public static Catalogue CATALOGUE => DATA.Value.Catalogue;
    /// <summary>Original catalogue for v1 migration and TypeScript replay, without native additions.</summary>
    public static Catalogue Generated => DATA.Value.Generated;
    public static IReadOnlyList<CatalogueItem> V1_ITEMS => DATA.Value.Bridge;
    /// <summary>render.ts DEFAULT_RENDER: every render key, in order, with its default.</summary>
    public static OrderedMap<object> DEFAULT_RENDER => DATA.Value.DefaultRender;
    public static IReadOnlyList<(string Key, double Default)> SHAPE_KEYS => DATA.Value.ShapeKeys;
    public static IReadOnlyList<string> BODY_KEYS_V1 => DATA.Value.BodyKeysV1;
    public static IReadOnlyList<string> FACE_KEYS_V1 => DATA.Value.FaceKeysV1;
    public static IReadOnlySet<string> COLOUR_MAY_BE_EMPTY => DATA.Value.ColourMayBeEmpty;

    static Loaded Load()
    {
        using var stream = typeof(LookData).Assembly.GetManifestResourceStream("Hearth.Core.Sim.Look.LookData.g.json")
            ?? throw new InvalidOperationException("LookData.g.json is not embedded");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var sets = new OrderedMap<List<Swatch>>();
        foreach (var set in root.GetProperty("sets").EnumerateObject())
        {
            sets[set.Name] = set.Value.EnumerateArray().Select(s => new Swatch(s.GetProperty("key").GetString()!, s.GetProperty("hex").GetString()!, s.GetProperty("family").GetString()!)).ToList();
        }
        var items = root.GetProperty("items").EnumerateArray().Select(ReadItem).ToList();
        var generated = new Catalogue(items, sets, markLive: false);
        foreach (var entry in root.GetProperty("items").EnumerateArray())
        {
            if (Str(entry, "id") is not ("bottom.jeans" or "bottom.trousers")) continue;
            var leg = ReadItem(entry);
            foreach (var option in leg.Variants!.Single(a => a.Id == "cut").Options)
                if (option.Id is "skinny" or "straight" or "wide") (option.Status, option.Live) = ("live", true);
            items[items.FindIndex(i => i.Id == leg.Id)] = leg;
        }
        foreach (var (style, label, length) in new[] { ("coils", "Close coils", "short"), ("locs", "Shoulder locs", "long") })
            items.Add(new CatalogueItem
            {
                Id = "hair." + style, Slot = "hair", Label = label, Wear = new Wear { new("hair", style) },
                Icon = new IconSpec { Kind = "hair", Style = style }, Facets = [length, "coily"],
                Moods = ["casual", "bold"], V1 = true, Live = true, WearLive = true
            });
        var render = new OrderedMap<object>();
        foreach (var p in root.GetProperty("defaultRender").EnumerateObject()) render[p.Name] = Value(p.Value);
        return new Loaded
        {
            Catalogue = new Catalogue(items, sets, markLive: false),
            Generated = generated,
            Bridge = [.. root.GetProperty("bridge").EnumerateArray().Select(ReadItem), .. items.Skip(generated.Items.Count)],
            DefaultRender = render,
            ShapeKeys = root.GetProperty("shapeKeys").EnumerateArray().Select(e => (e[0].GetString()!, e[1].GetDouble())).ToList(),
            BodyKeysV1 = Strings(root.GetProperty("bodyKeysV1"))!,
            FaceKeysV1 = Strings(root.GetProperty("faceKeysV1"))!,
            ColourMayBeEmpty = new HashSet<string>(Strings(root.GetProperty("colourMayBeEmpty"))!),
            ShapeDefs = root.GetProperty("shapeDefs").EnumerateArray().Select((d) => new ShapeDef(
                Str(d, "key")!, Str(d, "label")!, Str(d, "group")!, Str(d, "tier")!,
                d.TryGetProperty("frames", out var frames) ? Strings(frames) : null,
                d.TryGetProperty("unipolar", out var uni) && uni.ValueKind == JsonValueKind.True,
                d.GetProperty("spread").GetDouble(),
                d.TryGetProperty("simple", out var simple) && simple.ValueKind == JsonValueKind.True)).ToList(),
            LiveKeys = new HashSet<string>(Strings(root.GetProperty("liveKeys"))!) { "bottomCut" },
            LiveFast = new HashSet<string>(Strings(root.GetProperty("liveFast"))!),
            KeyStage = new OrderedMap<string>(root.GetProperty("keyStage").EnumerateObject().Select((p) => new KeyValuePair<string, string>(p.Name, p.Value.GetString()!))),
            NaturalHair = Strings(root.GetProperty("naturalHair"))!,
            BodyPresets = Presets(root.GetProperty("bodyPresets")),
            FacePresets = Presets(root.GetProperty("facePresets")),
            FeaturePresets = Presets(root.GetProperty("featurePresets")),
            StyledLooks = JsJson.Parse<List<StyledLook>>(root.GetProperty("styledLooks").GetRawText()),
        };
    }

    static List<ShapePreset> Presets(JsonElement list) => list.EnumerateArray().Select((p) =>
    {
        var patch = new OrderedMap<double>();
        foreach (var kv in p.GetProperty("patch").EnumerateObject()) patch[kv.Name] = kv.Value.GetDouble();
        return new ShapePreset(Str(p, "id")!, Str(p, "label")!, Str(p, "scope")!, Str(p, "group"),
            p.TryGetProperty("frames", out var frames) ? Strings(frames) : null, patch);
    }).ToList();

    static object Value(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (object)(e.GetString() ?? "");

    static List<string>? Strings(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(x => x.GetString()!).ToList() : null;

    static Wear ReadWear(JsonElement e)
    {
        var wear = new Wear();
        foreach (var p in e.EnumerateObject()) wear.Add(new KeyValuePair<string, object>(p.Name, Value(p.Value)));
        return wear;
    }

    static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static IconSpec ReadIcon(JsonElement e) => new()
    {
        Kind = Str(e, "kind") ?? "glyph",
        Shape = Str(e, "shape"),
        Sleeve = e.TryGetProperty("sleeve", out var sleeve) ? sleeve.GetDouble() : null,
        Length = e.TryGetProperty("length", out var length) ? length.GetDouble() : null,
        Style = Str(e, "style"),
        Glyph = Str(e, "glyph"),
        File = Str(e, "file"),
    };

    static CatalogueItem ReadItem(JsonElement e)
    {
        var item = new CatalogueItem
        {
            Id = Str(e, "id")!,
            Slot = Str(e, "slot")!,
            Label = Str(e, "label") ?? "",
            Status = Str(e, "status") ?? "live",
            Occasions = e.GetProperty("occasions").ValueKind == JsonValueKind.Array ? Strings(e.GetProperty("occasions")) : null,
            Moods = Strings(e.GetProperty("moods")) ?? new List<string>(),
            Facets = e.TryGetProperty("facets", out var facets) ? Strings(facets) : null,
            Lean = Str(e, "lean") ?? "any",
            Formality = e.GetProperty("formality").GetDouble(),
            Wear = ReadWear(e.GetProperty("wear")),
            Clears = e.TryGetProperty("clears", out var clears) ? Strings(clears) : null,
            HatHair = Str(e, "hatHair"),
            Weight = e.TryGetProperty("weight", out var weight) ? weight.GetDouble() : null,
            Words = e.TryGetProperty("words", out var words) ? Strings(words) : null,
            Icon = ReadIcon(e.GetProperty("icon")),
            V1 = e.TryGetProperty("v1", out var v1) && v1.ValueKind == JsonValueKind.True,
            None = e.TryGetProperty("none", out var none) && none.ValueKind == JsonValueKind.True,
            Live = e.GetProperty("live").GetBoolean(),
            WearLive = e.GetProperty("wearLive").GetBoolean(),
        };
        foreach (var ch in e.GetProperty("channels").EnumerateArray())
        {
            var swatches = ch.GetProperty("swatches");
            item.Channels.Add(new Channel
            {
                Id = Str(ch, "id")!,
                Key = Str(ch, "key")!,
                Label = Str(ch, "label") ?? "",
                SwatchSet = swatches.ValueKind == JsonValueKind.String ? swatches.GetString() : null,
                SwatchList = Strings(swatches),
                Default = Str(ch, "default") ?? "",
            });
        }
        if (e.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array)
        {
            item.Variants = variants.EnumerateArray().Select(a => new VariantAxis
            {
                Id = Str(a, "id")!,
                Label = Str(a, "label") ?? "",
                Default = Str(a, "default") ?? "",
                Options = a.GetProperty("options").EnumerateArray().Select(o => new VariantOption
                {
                    Id = Str(o, "id")!,
                    Label = Str(o, "label") ?? "",
                    Status = Str(o, "status"),
                    Wear = ReadWear(o.GetProperty("wear")),
                    Live = o.GetProperty("live").GetBoolean(),
                }).ToList(),
            }).ToList();
        }
        return item;
    }
}
