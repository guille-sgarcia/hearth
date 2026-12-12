using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

public sealed record Axes(string? H = null, string? V = null);

/// <summary>Kind "segment" (From, To bones) or "point" (Bone plus Offset in metres).</summary>
public sealed record RegionPlace(string Kind, double Radius, string? From = null, string? To = null, string? Bone = null, (double X, double Y, double Z)? Offset = null);

/// <summary>Scope body or face. Hot: the hotspot it belongs to when sculpt is off.</summary>
public sealed record Region(string Id, string Label, string Scope, Axes Front, Axes Profile, bool Symmetric, string Hot, RegionPlace At, IReadOnlyList<string>? Frames = null);

/// <summary>Zone: hair, face, clothes or extras.</summary>
public sealed record HotChip(string Label, string Zone, string Tab);

/// <summary>regions.ts: sculpt regions, the shape keys each drag axis moves, and the drag math.</summary>
public static class Regions
{
    static RegionPlace Seg(string from, string to, double radius) => new("segment", radius, From: from, To: to);
    static RegionPlace Pt(string bone, double x, double y, double z, double radius) => new("point", radius, Bone: bone, Offset: (x, y, z));
    static Region R(string id, string label, string scope, Axes front, Axes profile, string hot, RegionPlace at) => new(id, label, scope, front, profile, true, hot, at);

    public static readonly IReadOnlyList<Region> REGIONS = new[]
    {
        R("neck", "Neck", "body", new("neckWidth", "neckLength"), new("doubleChin", "neckLength"), "torso", Seg("neck", "head", 0.06)),
        R("shoulders", "Shoulders", "body", new("shoulders", "vShape"), new("vShape"), "torso", Pt("chest", 0.17, 0.12, 0, 0.07)),
        R("chest", "Chest", "body", new("chest", "ribcage"), new("chest", "breastLift"), "torso", Pt("chest", 0.07, 0.02, 0.08, 0.08)),
        R("waist", "Waist", "body", new("waist", "waistHeight"), new("belly", "torsoLength"), "torso", Seg("spine", "chest", 0.11)),
        R("hips", "Hips", "body", new("hips", "legs"), new("buttocks", "legs"), "legs", Pt("hips", 0.12, -0.04, 0, 0.09)),
        R("upperArm", "Upper arm", "body", new("upperArmFat", "upperArmMuscle"), new("upperArmFat", "upperArmMuscle"), "torso", Seg("armL", "foreL", 0.05)),
        R("forearm", "Forearm", "body", new("forearmFat", "forearmMuscle"), new("forearmFat", "forearmMuscle"), "wrist", Seg("foreL", "handL", 0.045)),
        R("hand", "Hand", "body", new("handSize"), new("handSize"), "hand", Pt("handL", 0.02, -0.07, 0, 0.05)),
        R("thigh", "Thigh", "body", new("thighFat", "thighMuscle"), new("thighFat", "thighMuscle"), "legs", Seg("legL", "shinL", 0.08)),
        R("calf", "Calf", "body", new("calfFat", "calfMuscle"), new("calfFat", "calfMuscle"), "legs", Seg("shinL", "footL", 0.06)),
        R("foot", "Foot", "body", new("footSize"), new("footSize"), "feet", Pt("footL", 0, -0.04, 0.07, 0.06)),
        R("forehead", "Forehead", "face", new(V: "foreheadHeight"), new("foreheadSlope", "foreheadHeight"), "head", Pt("head", 0, 0.16, 0.085, 0.035)),
        R("brow", "Brow", "face", new("browWeight", "browHeight"), new("browDepth", "browArch"), "face", Pt("head", 0.035, 0.125, 0.095, 0.022)),
        R("eyes", "Eyes", "face", new("eyeSpacing", "eyeSize"), new("eyeDepth", "eyeHeight"), "face", Pt("head", 0.032, 0.1, 0.09, 0.02)),
        R("nose", "Nose", "face", new("noseWidth", "noseSize"), new("noseProjection", "tipLift"), "face", Pt("head", 0, 0.07, 0.11, 0.02)),
        R("cheeks", "Cheeks", "face", new("cheeks", "cheekHeight"), new("cheekHollow", "cheekHeight"), "face", Pt("head", 0.05, 0.065, 0.075, 0.025)),
        R("mouth", "Mouth", "face", new("mouthWidth", "lips"), new("mouthDepth", "mouthHeight"), "face", Pt("head", 0, 0.035, 0.1, 0.022)),
        R("jaw", "Jaw", "face", new("jaw", "jawAngle"), new("jawLine", "jawAngle"), "face", Pt("head", 0.055, 0.02, 0.05, 0.025)),
        R("chin", "Chin", "face", new("chinWidth", "chinLength"), new("chin", "chinLength"), "face", Pt("head", 0, 0.0, 0.09, 0.02)),
        R("ears", "Ears", "face", new("ears", "earHeight"), new("earAngle", "earHeight"), "ear", Pt("head", 0.075, 0.09, 0.0, 0.025)),
        R("skull", "Head", "face", new("headSize", "faceFat"), new("skullBack", "headSize"), "head", Pt("head", 0, 0.2, -0.01, 0.06)),
    };

    public static readonly IReadOnlyDictionary<string, Region> REGION = REGIONS.ToDictionary((r) => r.Id);

    /// <summary>The live axes of a region in a view; null when nothing is left to drag, or the region does not apply to this frame.</summary>
    public static Axes? RegionAxes(string id, bool profile, string? frame = null, Func<string, bool>? live = null)
    {
        live ??= Support.ShapeLive;
        if (!REGION.TryGetValue(id, out var region)) return null;
        if (frame != null && region.Frames != null && !region.Frames.Contains(frame)) return null;
        var want = profile ? region.Profile : region.Front;
        var h = want.H != null && live(want.H) ? want.H : null;
        var v = want.V != null && live(want.V) ? want.V : null;
        return h != null || v != null ? new Axes(h, v) : null;
    }

    /// <summary>The regions that can be sculpted now in a scope.</summary>
    public static List<Region> LiveRegions(string scope, string? frame = null, Func<string, bool>? live = null) =>
        REGIONS.Where((r) => r.Scope == scope && (RegionAxes(r.Id, false, frame, live) != null || RegionAxes(r.Id, true, frame, live) != null)).ToList();

    public const double DRAG_SPAN = 320;

    /// <summary>Screen drag (pixels, y down) to the change in the two axes.</summary>
    public static (double H, double V) DragToDelta(double dx, double dy, double side, double span = DRAG_SPAN) => ((dx * side) / span, -dy / span);

    public const double AXIS_FLAT = 35;
    public const double AXIS_STEEP = 60;

    /// <summary>Which axis a drag moves ("h", "v" or "both"), with hysteresis.</summary>
    public static string AxisFor(double dx, double dy, string? prev = null)
    {
        if (dx == 0 && dy == 0) return prev ?? "both";
        var angle = (Math.Atan2(Math.Abs(dy), Math.Abs(dx)) * 180) / Math.PI;
        if (prev == "h") return angle > AXIS_STEEP ? "v" : "h";
        if (prev == "v") return angle < AXIS_FLAT ? "h" : "v";
        if (angle < AXIS_FLAT) return "h";
        if (angle > AXIS_STEEP) return "v";
        return "both";
    }

    /// <summary>New values for a region's keys from where they started and the drag so far.</summary>
    public static Hearth.Core.Js.OrderedMap<double> SculptPatch(IReadOnlyDictionary<string, double> start, Axes axes, (double H, double V) delta, string axis = "both")
    {
        var output = new Hearth.Core.Js.OrderedMap<double>();
        void Set(string? key, double d)
        {
            if (key == null) return;
            var from = output.TryGetValue(key, out var o) ? o : start.TryGetValue(key, out var s) ? s : 0.5;
            output[key] = Math.Min(1, Math.Max(0, from + d));
        }
        if (axis != "v") Set(axes.H, delta.H);
        if (axis != "h") Set(axes.V, delta.V);
        return output;
    }

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<HotChip>> HOTSPOT_CHIPS = new Dictionary<string, IReadOnlyList<HotChip>>
    {
        ["head"] = new HotChip[] { new("Hair", "hair", "hair"), new("Hat", "extras", "hat"), new("Face", "face", "head") },
        ["ear"] = new HotChip[] { new("Earrings", "extras", "earL"), new("Ear piercing", "extras", "earUpL") },
        ["face"] = new HotChip[] { new("Face", "face", "head"), new("Glasses", "extras", "glasses") },
        ["torso"] = new HotChip[] { new("Top", "clothes", "top"), new("Necklace", "extras", "neck") },
        ["wrist"] = new HotChip[] { new("Wrist", "extras", "wristL"), new("Rings", "extras", "ringL") },
        ["hand"] = new HotChip[] { new("Rings", "extras", "ringL"), new("Wrist", "extras", "wristL") },
        ["legs"] = new HotChip[] { new("Bottom", "clothes", "bottom"), new("Legwear", "clothes", "socks") },
        ["feet"] = new HotChip[] { new("Shoes", "clothes", "shoes") },
    };

    public static readonly IReadOnlyList<(string Hot, RegionPlace At)> HOT_PLACES = new[]
    {
        ("head", Pt("head", 0, 0.19, 0, 0.09)), ("ear", Pt("head", 0.078, 0.09, 0, 0.025)), ("face", Pt("head", 0, 0.08, 0.08, 0.06)),
        ("torso", Seg("hips", "neck", 0.15)), ("torso", Seg("armL", "foreL", 0.05)), ("wrist", Pt("handL", 0, 0, 0, 0.035)),
        ("hand", Pt("handL", 0.02, -0.08, 0, 0.045)), ("legs", Seg("legL", "shinL", 0.08)), ("legs", Seg("shinL", "footL", 0.06)),
        ("feet", Pt("footL", 0, -0.04, 0.07, 0.07)),
    };
}
