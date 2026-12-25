using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>Aim: hips, chest, head, knee, foot or hand. Height: a fixed aim height in metres instead of the joint's.</summary>
public sealed record FramingSpec(string Aim, double? Height, double Distance, double Pitch, double Yaw);

/// <summary>framing.ts: camera framings, and which framing each zone, tab, slot and shape group asks for.</summary>
public static class Framings
{
    public static readonly IReadOnlyDictionary<string, FramingSpec> FRAMINGS = new Dictionary<string, FramingSpec>
    {
        ["full"] = new("hips", 0.92, 4.6, 0.06, 0),
        ["upper"] = new("chest", null, 2.9, 0.05, 0),
        ["head"] = new("head", null, 1.1, 0.02, 0),
        ["ear"] = new("head", null, 0.95, 0.02, -0.62),
        ["legs"] = new("knee", null, 2.2, 0.08, 0),
        ["feet"] = new("foot", null, 1.3, 0.42, 0),
        ["hands"] = new("hand", null, 0.8, 0.12, 0.5),
        ["back"] = new("hips", 0.92, 4.6, 0.06, Math.PI),
    };

    public static readonly IReadOnlyDictionary<string, string> GROUP_FRAMING = new Dictionary<string, string>
    {
        ["build"] = "full", ["neck"] = "upper", ["torso"] = "upper", ["bust"] = "upper", ["arms"] = "upper", ["legs"] = "legs", ["hands-feet"] = "full",
        ["head"] = "head", ["forehead"] = "head", ["brow"] = "head", ["eyes"] = "head", ["nose"] = "head", ["mouth"] = "head", ["cheeks"] = "head",
        ["jaw"] = "head", ["chin"] = "head", ["ears"] = "head",
    };

    public static readonly IReadOnlyDictionary<string, string> ZONE_FRAMING = new Dictionary<string, string>
    {
        ["body"] = "full", ["face"] = "head", ["hair"] = "head", ["skin"] = "full", ["makeup"] = "head", ["clothes"] = "full", ["extras"] = "upper", ["looks"] = "full", ["story"] = "upper",
    };

    static readonly IReadOnlyDictionary<string, string> TAB_FRAMING = new Dictionary<string, string>
    {
        ["shape"] = "full", ["presets"] = "full", ["detail"] = "full", ["overview"] = "full", ["tops"] = "upper", ["bottoms"] = "legs", ["legwear"] = "legs",
        ["ears"] = "ear", ["face-piercings"] = "head", ["wrists"] = "hands", ["rings"] = "hands", ["eyes"] = "head", ["tone"] = "full", ["details"] = "full",
        ["tattoos"] = "full", ["cheeks"] = "head", ["face-art"] = "head", ["styled"] = "full", ["library"] = "full", ["genetics"] = "head",
    };

    static readonly HashSet<string> SLOT_SET = new(SlotRules.SLOTS);
    static readonly HashSet<string> GROUP_SET = new(ShapeKeys.BODY_GROUPS.Concat(ShapeKeys.FACE_GROUPS));

    public static string FramingForSlot(string slot) => SlotRules.SLOT_RULES[slot].Framing;
    public static string FramingForGroup(string group) => GROUP_FRAMING[group];

    /// <summary>Choosing a zone or tab moves the camera here: the slot's framing, else the group's, else the zone's.</summary>
    public static string FramingFor(string zone, string tab)
    {
        if (zone == "face" || zone == "makeup") return GROUP_SET.Contains(tab) ? GROUP_FRAMING[tab] : tab == "nails" ? "hands" : "head";
        if (zone == "body" && GROUP_SET.Contains(tab)) return GROUP_FRAMING[tab];
        if (zone == "hair" && tab == "hair") return "upper";
        if (SLOT_SET.Contains(tab)) return SlotRules.SLOT_RULES[tab].Framing;
        if (GROUP_SET.Contains(tab)) return GROUP_FRAMING[tab];
        return TAB_FRAMING.TryGetValue(tab, out var f) ? f : ZONE_FRAMING[zone];
    }

    public const double FRAME_EASE_SECONDS = 0.35;

    public static double Ease(double t)
    {
        var k = Math.Min(1, Math.Max(0, t));
        return k * k * (3 - 2 * k);
    }

    public const double ZOOM_MIN = 0.55;
    public const double ZOOM_MAX = 1.6;

    public static double ZoomBy(double zoom, double wheelDelta)
    {
        var next = zoom * Math.Exp(Math.Sign(wheelDelta) * Math.Min(1, Math.Abs(wheelDelta) / 100) * 0.12);
        return Math.Min(ZOOM_MAX, Math.Max(ZOOM_MIN, next));
    }
}
