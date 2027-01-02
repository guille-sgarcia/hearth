using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>The render extras (look/render.ts RenderExtras) of a flat look: every key that is not a v1 field.</summary>
public sealed partial class Appearance
{
    /// <summary>Render keys beyond v1, by their TypeScript names (string or double values). Not saved.</summary>
    [JsonIgnore]
    public OrderedMap<object> Extras { get; set; } = new();

    partial void CopyExtrasImpl(Appearance from) => Extras = from.Extras.Clone(v => v);

    /// <summary>Any render key: a v1 field or an extra.</summary>
    public object? Get(string key) => IsField(key) ? GetField(key) : Extras.Get(key);

    public void Set(string key, object value)
    {
        if (IsField(key)) SetField(key, value);
        else Extras[key] = value;
    }

    /// <summary>The flat look as one ordered map (v1 keys then extras), as the TypeScript object reads.</summary>
    public OrderedMap<object> ToRender()
    {
        var map = new OrderedMap<object>();
        foreach (var key in LookData.DEFAULT_RENDER.Keys) map[key] = Get(key) ?? LookData.DEFAULT_RENDER[key];
        foreach (var key in Extras.Keys) if (!map.ContainsKey(key)) map[key] = Extras[key];
        return map;
    }

    public static Appearance FromRender(OrderedMap<object> render)
    {
        var look = new Appearance();
        foreach (var key in render.Keys) look.Set(key, render[key]);
        return look;
    }

    /// <summary>The v1 fields as a JSON object (for normalizeAppearance).</summary>
    public JsonElement ToV1Json()
    {
        var map = new Dictionary<string, object?>();
        foreach (var key in LookData.DEFAULT_RENDER.Keys) if (IsField(key)) map[key] = GetField(key);
        return JsonSerializer.SerializeToElement(map);
    }
}

/// <summary>render.ts tables.</summary>
public static class Render
{
    /// <summary>`{ ...DEFAULT_RENDER }`.</summary>
    public static OrderedMap<object> DefaultRender() => LookData.DEFAULT_RENDER.Clone(v => v);

    public static readonly string[] BROW_SHAPES = { "natural", "straight", "arched", "angled", "thin", "full", "none" };
    public static readonly string[] FACIAL_HAIR = { "none", "stubble", "moustache", "goatee", "strap", "sideburns", "short", "full" };
    public static readonly string[] SHADOW_STYLES = { "none", "wash", "crease", "halo", "smoky", "cut" };
    public static readonly string[] LINER_STYLES = { "none", "tight", "classic", "wing", "graphic", "lower" };
    public static readonly string[] LIP_FINISHES = { "sheer", "satin", "matte", "gloss" };
    public static readonly string[] FACE_ART = { "none", "stripes", "dots", "stars", "band", "freckle-paint" };
    public static readonly string[] NAIL_FINISHES = { "sheer", "gloss", "matte" };
    public static readonly string[] EAR_ITEMS = { "none", "stud", "hoop", "drop", "huggie", "chain" };
    public static readonly string[] EAR_UPPER = { "none", "helix", "cuff", "tragus" };
    public static readonly string[] FACE_PIERCE = { "none", "stud", "ring" };
    public static readonly string[] LIP_PIERCE = { "none", "stud", "ring", "side" };
    public static readonly string[] WRIST_ITEMS = { "none", "bangle", "cuff", "beads", "watch-round", "watch-square" };
    public static readonly string[] RING_ITEMS = { "none", "band", "gem" };
    public static readonly string[] GLASSES = { "none", "round", "rect", "cat", "aviator" };
    public static readonly string[] HATS = { "none", "knit", "cap", "brim", "police" };
    public static readonly string[] SOCKS = { "none", "trainer", "crew", "knee", "over" };
    public static readonly string[] TIGHTS = { "none", "sheer", "opaque" };
    public static readonly string[] TOP_SLEEVE = { "std", "none", "cap", "short", "elbow", "three-quarter", "long" };
    public static readonly string[] TOP_NECK = { "std", "crew", "scoop", "vee", "deep-vee", "boat", "square", "mock" };
    public static readonly string[] TOP_LENGTH = { "std", "crop", "waist", "hip", "tunic" };
    public static readonly string[] TOP_FIT = { "std", "fitted", "regular", "loose", "oversized" };
    public static readonly string[] BOTTOM_LENGTH = { "std", "micro", "short", "bermuda", "capri", "full" };
    public static readonly string[] BOTTOM_CUT = { "std", "skinny", "straight", "wide", "flare" };

    /// <summary>render.ts RENDER_KEYS: the keys of DEFAULT_RENDER, in order.</summary>
    public static IReadOnlyList<string> RENDER_KEYS => LookData.DEFAULT_RENDER.Keys.ToList();

    /// <summary>render.ts COLOUR_KEYS: every key holding a hex colour.</summary>
    public static readonly IReadOnlySet<string> COLOUR_KEYS = new HashSet<string> { "skin", "eye", "lipColor", "hairColor", "top", "topAccent", "bottom", "shoes", "eyeR", "browColor", "beardColor", "shadowColor", "linerColor", "blushColor", "faceArtColor", "nailColor", "earLColor", "earRColor", "necklaceColor", "earUpColor", "facePierceColor", "wristLColor", "wristRColor", "ringColor", "glassesColor", "lensTint", "hatColor", "hatAccent", "socksColor", "tightsColor", };

    /// <summary>render.ts RENDER_ENUMS: the allowed values of every enum-valued render key (v1 enums included).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> RENDER_ENUMS = new Dictionary<string, string[]>
    {
        ["frame"] = new[] { "feminine", "masculine" },
        ["hair"] = Appearances.HAIR_STYLES,
        ["topStyle"] = Appearances.TOP_STYLES,
        ["bottomStyle"] = Appearances.BOTTOM_STYLES,
        ["shoeStyle"] = Appearances.SHOE_STYLES,
        ["print"] = Appearances.PRINTS,
        ["belt"] = Appearances.BELTS,
        ["necklace"] = Appearances.NECKLACES,
        ["earrings"] = Appearances.EARRINGS,
        ["browShape"] = BROW_SHAPES,
        ["facialHair"] = FACIAL_HAIR,
        ["shadowStyle"] = SHADOW_STYLES,
        ["linerStyle"] = LINER_STYLES,
        ["lipFinish"] = LIP_FINISHES,
        ["faceArt"] = FACE_ART,
        ["nailFinish"] = NAIL_FINISHES,
        ["earL"] = EAR_ITEMS,
        ["earR"] = EAR_ITEMS,
        ["earUpL"] = EAR_UPPER,
        ["earUpR"] = EAR_UPPER,
        ["noseL"] = FACE_PIERCE,
        ["noseR"] = FACE_PIERCE,
        ["septum"] = FACE_PIERCE,
        ["browPierceL"] = FACE_PIERCE,
        ["browPierceR"] = FACE_PIERCE,
        ["lipPierce"] = LIP_PIERCE,
        ["wristL"] = WRIST_ITEMS,
        ["wristR"] = WRIST_ITEMS,
        ["ringL"] = RING_ITEMS,
        ["ringR"] = RING_ITEMS,
        ["glasses"] = GLASSES,
        ["hat"] = HATS,
        ["socks"] = SOCKS,
        ["tights"] = TIGHTS,
        ["topSleeve"] = TOP_SLEEVE,
        ["topNeck"] = TOP_NECK,
        ["topLength"] = TOP_LENGTH,
        ["topFit"] = TOP_FIT,
        ["bottomLength"] = BOTTOM_LENGTH,
        ["bottomCut"] = BOTTOM_CUT,
    };
}
