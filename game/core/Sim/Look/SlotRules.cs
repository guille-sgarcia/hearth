using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim.Look;

/// <summary>look/types.ts SlotRule: who owns a slot, whether it must be filled, its label and framing.</summary>
public sealed record SlotRule(string Owner, bool Required, string Label, string Framing, string? Pair = null);

/// <summary>look/types.ts SLOTS, SLOT_RULES and FRAMINGS (the framing names).</summary>
public static class SlotRules
{
    public static readonly string[] HEAD_SLOTS = { "hair", "brows", "facialHair" };

    public static readonly string[] SLOTS = LookSlots.GARMENT_SLOTS.Concat(LookSlots.ACCESSORY_SLOTS).Concat(LookSlots.PIERCING_SLOTS)
        .Concat(HEAD_SLOTS).Concat(LookSlots.MAKEUP_LAYERS).Concat(LookSlots.DETAIL_SLOTS).Append("tattoo").ToArray();

    public static readonly string[] FRAMING_NAMES = { "full", "upper", "head", "ear", "legs", "feet", "hands", "back" };

    public static readonly IReadOnlyDictionary<string, SlotRule> SLOT_RULES = new Dictionary<string, SlotRule>
    {
        ["top"] = new("outfit", false, "Top", "upper"),
        ["bottom"] = new("outfit", false, "Bottom", "legs"),
        ["full"] = new("outfit", false, "Full-body piece", "full"),
        ["shoes"] = new("outfit", true, "Shoes", "feet"),
        ["socks"] = new("outfit", false, "Socks", "feet"),
        ["tights"] = new("outfit", false, "Tights", "legs"),
        ["hat"] = new("outfit", false, "Hat", "head"),
        ["glasses"] = new("outfit", false, "Glasses", "head"),
        ["earL"] = new("outfit", false, "Left earring", "ear", "earR"),
        ["earR"] = new("outfit", false, "Right earring", "ear", "earL"),
        ["neck"] = new("outfit", false, "Necklace", "upper"),
        ["wristL"] = new("outfit", false, "Left wrist", "hands", "wristR"),
        ["wristR"] = new("outfit", false, "Right wrist", "hands", "wristL"),
        ["ringL"] = new("outfit", false, "Left hand ring", "hands", "ringR"),
        ["ringR"] = new("outfit", false, "Right hand ring", "hands", "ringL"),
        ["belt"] = new("outfit", false, "Belt", "upper"),
        ["earUpL"] = new("person", false, "Upper ear, left", "ear", "earUpR"),
        ["earUpR"] = new("person", false, "Upper ear, right", "ear", "earUpL"),
        ["noseL"] = new("person", false, "Nose, left", "head", "noseR"),
        ["noseR"] = new("person", false, "Nose, right", "head", "noseL"),
        ["septum"] = new("person", false, "Septum", "head"),
        ["browL"] = new("person", false, "Brow, left", "head", "browR"),
        ["browR"] = new("person", false, "Brow, right", "head", "browL"),
        ["lip"] = new("person", false, "Lip", "head"),
        ["hair"] = new("both", true, "Hair", "head"),
        ["brows"] = new("person", true, "Brows", "head"),
        ["facialHair"] = new("person", false, "Facial hair", "head"),
        ["shadow"] = new("both", false, "Eye colour wash", "head"),
        ["liner"] = new("both", false, "Eyeliner", "head"),
        ["blush"] = new("both", false, "Blush", "head"),
        ["lips"] = new("both", false, "Lip colour", "head"),
        ["contour"] = new("both", false, "Contour", "head"),
        ["paint"] = new("both", false, "Face art", "head"),
        ["nails"] = new("both", false, "Nails", "hands"),
        ["freckles"] = new("person", false, "Freckles", "head"),
        ["moles"] = new("person", false, "Moles", "head"),
        ["beautyMark"] = new("person", false, "Beauty mark", "head"),
        ["birthmark"] = new("person", false, "Birthmark", "full"),
        ["lines"] = new("person", false, "Lines", "head"),
        ["underEye"] = new("person", false, "Under-eye shadow", "head"),
        ["scar"] = new("person", false, "Scar", "full"),
        ["tattoo"] = new("person", false, "Tattoo", "full"),
    };
}
