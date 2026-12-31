using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>
/// Picture tiles for the creator's choices (hair, makeup, accessories, clothes, shoes, presets and saved looks): which get a picture of
/// the person wearing the choice (rather than a drawn glyph), how it is framed, the look to picture
/// (the current member with that tile chosen, exactly as choosing it would make them) and a key to
/// keep the picture by. The Godot side renders and caches the pictures.
/// </summary>
public static class TilePictures
{
    /// <summary>Bumped when pictures are drawn differently, so old cached ones are not used.</summary>
    public const int VERSION = 11;

    /// <summary>
    /// Slots whose choices the figure draws, by framing: "hair" (the head and shoulders, turned), "face" (front on),
    /// "eyes" (closer, on the eyes), "neck" (the chin to the collarbones), "ear" (one ear, from the side), "top" (the
    /// shoulders to the hips), "waist", "legs", "shoes" and "full" (the whole person). Slots the figure does not draw
    /// yet (wrists, rings, tattoos) keep their glyphs: a picture would show nothing.
    /// </summary>
    static readonly Dictionary<string, string> FRAMING = new()
    {
        ["hair"] = "hair",
        ["brows"] = "eyes", ["liner"] = "eyes", ["shadow"] = "eyes",
        ["blush"] = "face", ["contour"] = "face", ["lips"] = "face", ["freckles"] = "face", ["glasses"] = "face",
        ["neck"] = "neck", ["earL"] = "ear", ["earR"] = "earR", ["earUpL"] = "ear", ["earUpR"] = "earR",
        ["facialHair"] = "beard", ["paint"] = "face", ["hat"] = "hair",
        ["noseL"] = "nose", ["noseR"] = "noseR", ["septum"] = "mouth", ["lip"] = "mouth", ["browL"] = "eyes", ["browR"] = "eyes",
        ["top"] = "top", ["belt"] = "waist", ["bottom"] = "legs", ["shoes"] = "shoes", ["full"] = "full",
    };

    /// <summary>Preset sections, by the end of their id ("presets:nose").</summary>
    static readonly Dictionary<string, string> PRESETS = new()
    {
        ["body"] = "full", ["styled"] = "full", ["face"] = "face", ["eyes"] = "eyes", ["brow"] = "eyes", ["brows"] = "eyes",
        ["nose"] = "nose", ["mouth"] = "mouth", ["jaw"] = "face", ["chin"] = "face", ["cheeks"] = "face", ["ears"] = "ear",
    };

    public static bool Pictured(string slot) => FRAMING.ContainsKey(slot);

    /// <summary>The framing of a slot's pictures, or null when it has none.</summary>
    public static string? Framing(string slot) => FRAMING.GetValueOrDefault(slot);

    /// <summary>The framing of a preset section's pictures ("presets:body"); a section not named here shows the face.</summary>
    public static string PresetFraming(string sectionId) => PRESETS.GetValueOrDefault(sectionId[(sectionId.IndexOf(':') + 1)..], "face");

    /// <summary>The framing of a saved look's picture.</summary>
    public static string SavedFraming(string kind) => kind == "person" ? "hair" : "full";

    /// <summary>Framings of the whole figure or its legs are drawn taller than wide.</summary>
    public static bool Tall(string framing) => framing is "full" or "legs";

    public static IEnumerable<string> Slots => FRAMING.Keys;

    /// <summary>
    /// The look as it is drawn for a picture of this slot, or null when the figure would show nothing of the choice
    /// (a bare lobe). An ear is pictured with the hair tied back off it.
    /// </summary>
    public static Appearance? Shown(Appearance look, string slot, string framing)
    {
        if (framing is not ("ear" or "earR")) return look;
        if (slot is "earL" or "earR" && Bare(look, slot)) return null;
        if (look.Get("hair") as string is "tie" or "crop" or "buzz" or "bald" or "sidepart") return look;
        var tied = Appearance.FromRender(look.ToRender());
        tied.Set("hair", "tie");
        return tied;
    }

    /// <summary>Whether a lobe has nothing in it: neither its own earring nor, when neither ear has its own, the pair.</summary>
    static bool Bare(Appearance look, string slot)
    {
        static bool None(object? v) => v as string is null or "none";
        if (!None(look.Get(slot))) return false;
        return !(None(look.Get("earL")) && None(look.Get("earR"))) || None(look.Get("earrings"));
    }

    /// <summary>
    /// The member's render look with a tile chosen: the tile's action's edits applied to the member's
    /// look, projected for what they wear. Null when the action edits nothing (a tile already on).
    /// </summary>
    public static Appearance? LookWith(LookV2 look, Wearing wearing, Catalogue? cat, VmAction choose)
    {
        var edited = look;
        bool any = false;
        foreach (var op in choose.Ops ?? Array.Empty<Op>())
        {
            if (op is not Op.Edit edit) continue;
            edited = CreatorDraft.Edit(edited, edit.Value, cat);
            any = true;
        }
        return any ? CreatorDraft.Project(edited, wearing, cat) : null;
    }

    /// <summary>A saved look on the member, as "Use" would put it on; an outfit is shown worn whatever its occasion.</summary>
    public static Appearance? LookWith(LookV2 look, Wearing wearing, Catalogue? cat, SavedLook saved)
    {
        if (saved.Kind != "outfit") return LookWith(look, wearing, cat, CreatorVM.ApplySavedAction(saved, look, wearing, false, "here"));
        var here = new SavedLook { Kind = saved.Kind, Id = saved.Id, Name = saved.Name, Occasion = wearing.Occasion, Outfit = saved.Outfit };
        return LookWith(look, wearing, cat, CreatorVM.ApplySavedAction(here, look, wearing));
    }

    /// <summary>What a picture below the chin does not show: the paint, eyes, brows, earrings and glasses, and the face's shape.</summary>
    static readonly HashSet<string> ABOVE_THE_CHIN = new(ShapeKeys.FACE_KEYS)
    {
        Heads.KEY, "eye", "eyeR", "lipColor", "lipTint", "lipFinish", "liner", "linerStyle", "linerColor", "shadowStyle", "shadowColor", "shadowAmount",
        "blush", "blushColor", "contour", "freckles", "browShape", "browColor", "browWeight", "browArch", "facialHair", "beardColor",
        "faceArt", "faceArtColor", "faceArtAmount", "glasses", "glassesColor", "lensTint", "lensShade", "hat", "hatColor", "hatAccent",
        "earrings", "earL", "earR", "earLColor", "earRColor", "earUpL", "earUpR", "earUpColor", "noseL", "noseR", "septum",
        "browPierceL", "browPierceR", "lipPierce", "facePierceColor",
    };
    static readonly HashSet<string> CLOTHES_ON_LEGS = new() { "hair", "hairColor", "necklace", "necklaceColor" };

    /// <summary>
    /// A file-safe key for a picture of this render look in this framing. Clothes and shoes are keyed without what
    /// their picture leaves out, so new makeup does not have every garment drawn again.
    /// </summary>
    public static string Key(Appearance render, string framing)
    {
        // (As the map of its keys: written as the object it is, the keys kept beside the plain ones were left out, and every beard, hat
        // or face art shared one picture.)
        object of = render.ToRender();
        if (framing is "top" or "waist" or "legs" or "shoes")
        {
            var seen = new OrderedMap<object>();
            var all = render.ToRender();
            foreach (var key in all.Keys)
                if (!ABOVE_THE_CHIN.Contains(key) && !(framing is "legs" or "shoes" && CLOTHES_ON_LEGS.Contains(key))) seen[key] = all[key];
            of = seen;
        }
        var text = $"{VERSION}|{framing}|{JsJson.Stringify(of)}";
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(text));
        return framing + "-" + Convert.ToHexString(hash, 0, 10).ToLowerInvariant();
    }
}
