using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim.Look;

/// <summary>shape-keys.ts ShapeDef: one row per shape key (labels and groups are generated from the TypeScript).</summary>
public sealed record ShapeDef(string Key, string Label, string Group, string Tier, IReadOnlyList<string>? Frames, bool Unipolar, double Spread, bool Simple);

/// <summary>
/// shape-keys.ts: every body and face shape key a person can have, with the words the creator
/// shows for it. Tiers: "v1" | "rows" | "A" | "B" | "C". Groups are the TypeScript's ShapeGroup strings.
/// </summary>
public static class ShapeKeys
{
    public static readonly string[] BODY_KEYS_V1 = { "height", "weight", "muscle", "shoulders", "chest", "waist", "hips", "legs" };
    public static readonly string[] FACE_KEYS_V1 =
    {
        "headSize", "jaw", "chin", "cheeks", "eyeSize", "eyeSpacing", "eyeTilt", "browWeight", "browArch",
        "noseSize", "noseWidth", "lips", "mouthWidth", "smile", "ears",
    };
    public static readonly string[] BODY_KEYS_NEW =
    {
        "neckWidth", "doubleChin", "torsoLength", "vShape", "ribcage", "belly", "buttocks", "waistHeight",
        "breastLift", "breastSpacing", "breastShape",
        "upperArmFat", "upperArmMuscle", "forearmFat", "forearmMuscle",
        "thighFat", "thighMuscle", "calfFat", "calfMuscle", "handSize", "footSize",
        "neckLength", "armLength", "breastFirmness",
    };
    public static readonly string[] FACE_KEYS_BAKED =
    {
        "temples", "faceFat", "cheekHeight", "cheekHollow", "browHeight", "browDepth",
        "lidHeight", "lidFold", "eyeInner", "underEye",
        "noseProjection", "bridgeWidth", "bridgeProfile", "tipLift", "tipWidth", "nostrilFlare",
        "mouthHeight", "mouthDepth", "upperLip", "lowerLip", "bowShape", "philtrum",
        "chinWidth", "chinLength", "jawAngle", "jawLine", "underbite",
        "outlineOval", "outlineRound", "outlineSquare", "outlineDiamond", "outlineHeart",
    };
    public static readonly string[] FACE_KEYS_BAKE_B =
    {
        "foreheadHeight", "foreheadSlope", "skullBack", "eyeHeight", "eyeDepth", "noseHeight", "nostrilTilt",
        "earHeight", "earAngle", "earTilt", "earLobe",
        "dimples", "chinCleft", "earPoint", "outlineLong", "outlineTriangle",
    };

    public static readonly string[] BODY_KEYS = BODY_KEYS_V1.Concat(BODY_KEYS_NEW).ToArray();
    public static readonly string[] FACE_KEYS = FACE_KEYS_V1.Concat(FACE_KEYS_BAKED).Concat(FACE_KEYS_BAKE_B).ToArray();
    public static readonly string[] SHAPE_KEYS = BODY_KEYS.Concat(FACE_KEYS).ToArray();
    public static readonly string[] NEW_SHAPE_KEYS = BODY_KEYS_NEW.Concat(FACE_KEYS_BAKED).Concat(FACE_KEYS_BAKE_B).ToArray();

    public static readonly IReadOnlySet<string> UNIPOLAR = new HashSet<string>
    {
        "outlineOval", "outlineRound", "outlineSquare", "outlineDiamond", "outlineHeart",
        "outlineLong", "outlineTriangle", "dimples", "chinCleft", "earPoint",
    };

    public static readonly string[] BODY_GROUPS = { "build", "neck", "torso", "bust", "arms", "legs", "hands-feet" };
    public static readonly string[] FACE_GROUPS = { "head", "forehead", "brow", "eyes", "nose", "mouth", "cheeks", "jaw", "chin", "ears" };

    /// <summary>One row per shape key, in SHAPE_KEYS order.</summary>
    public static IReadOnlyList<ShapeDef> SHAPE_DEFS => LookData.SHAPE_DEFS;

    static readonly Lazy<Dictionary<string, ShapeDef>> BY_KEY = new(() => SHAPE_DEFS.ToDictionary((d) => d.Key));

    public static IReadOnlyDictionary<string, ShapeDef> SHAPE_DEF => BY_KEY.Value;

    public static bool IsShapeKey(string key) => BY_KEY.Value.ContainsKey(key);

    /// <summary>0 if UNIPOLAR, else 0.5.</summary>
    public static double ShapeDefault(string key) => UNIPOLAR.Contains(key) ? 0 : 0.5;

    /// <summary>The keys of one group, in SHAPE_KEYS order.</summary>
    public static IReadOnlyList<string> ShapesIn(string group) => SHAPE_DEFS.Where((d) => d.Group == group).Select((d) => d.Key).ToList();
}

/// <summary>support.ts: what the figure can draw today.</summary>
public static class Support
{
    /// <summary>Render keys the figure draws.</summary>
    public static IReadOnlySet<string> LIVE_KEYS => LookData.LIVE_KEYS;

    /// <summary>Stages the figure can redraw fast enough for hover previews and live scrubbing.</summary>
    public static IReadOnlySet<string> LIVE_FAST => LookData.LIVE_FAST;

    static bool WearLive(Wear wear) => wear.All((kv) => LIVE_KEYS.Contains(kv.Key));

    /// <summary>A variant option is live when it is not planned and every key it writes is live.</summary>
    public static bool OptionLive(VariantOption option) => option.Status != "planned" && WearLive(option.Wear);

    /// <summary>A channel is live when the colour key it fills is live.</summary>
    public static bool ChannelLive(Channel channel) => LIVE_KEYS.Contains(channel.Key);

    /// <summary>Status live and every key of the base wear and of the chosen variant options live.</summary>
    public static bool ItemLive(CatalogueItem item, IReadOnlyDictionary<string, string>? v = null)
    {
        if (v == null) return item.Live;
        if (!item.WearLive) return false;
        foreach (var axis in item.Variants ?? new List<VariantAxis>())
        {
            var id = v.TryGetValue(axis.Id, out var chosen) ? chosen : axis.Default;
            var option = axis.Options.FirstOrDefault((o) => o.Id == id);
            if (option != null && !option.Live) return false;
        }
        return true;
    }

    public static bool ShapeLive(string key) => LIVE_KEYS.Contains(key);

    /// <summary>Fill in an item's live flags (catalogue/index.ts leaves this to support.ts; the generated data has them precomputed).</summary>
    internal static void MarkLive(CatalogueItem item)
    {
        foreach (var axis in item.Variants ?? new List<VariantAxis>())
        {
            foreach (var option in axis.Options) option.Live = OptionLive(option);
        }
        item.WearLive = item.Status == "live" && WearLive(item.Wear);
        item.Live = item.WearLive && (item.Variants ?? new List<VariantAxis>()).All((axis) =>
            axis.Options.FirstOrDefault((o) => o.Id == axis.Default) is not { } o || o.Live);
    }
}
