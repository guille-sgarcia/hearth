using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>look/types.ts slot lists.</summary>
public static class LookSlots
{
    public static readonly string[] OCCASIONS = { "everyday", "formal", "active", "sleep", "party", "swim" };
    public static readonly string[] SWATCH_SETS =
    {
        "cloth", "clothBright", "denim", "leather", "knit", "metal", "hair", "eyes", "skin",
        "lip", "shadow", "liner", "blush", "nail", "ink", "lens", "paint",
    };
    public const int MIN_OUTFITS = 1;
    public const int MAX_OUTFITS = 5;
    /// <summary>Shader projector budget.</summary>
    public const int MAX_TATTOOS = 8;
    public static readonly string[] GARMENT_SLOTS = { "top", "bottom", "full", "shoes", "socks", "tights" };
    public static readonly string[] ACCESSORY_SLOTS = { "hat", "glasses", "earL", "earR", "neck", "wristL", "wristR", "ringL", "ringR", "belt" };
    public static readonly string[] PIERCING_SLOTS = { "earUpL", "earUpR", "noseL", "noseR", "septum", "browL", "browR", "lip" };
    public static readonly string[] MAKEUP_LAYERS = { "shadow", "liner", "blush", "lips", "contour", "paint", "nails" };
    public static readonly string[] DETAIL_SLOTS = { "freckles", "moles", "beautyMark", "birthmark", "lines", "underEye", "scar" };
    public static readonly string[] TATTOO_ZONES =
    {
        "upperArmL", "upperArmR", "forearmL", "forearmR", "handL", "handR", "chestL", "chestR", "ribsL", "ribsR",
        "upperBack", "lowerBack", "nape", "neckSide", "thighL", "thighR", "calfL", "calfR", "ankleL", "ankleR",
    };
}

/// <summary>look/project.ts: LookV2 to the flat render look the figure draws. Inputs are never written.</summary>
public static class LookProject
{
    static readonly Lazy<Dictionary<string, CatalogueItem>> BRIDGE = new(() => LookData.V1_ITEMS.ToDictionary(item => item.Id));
    static readonly Lazy<HashSet<string>> SHAPE_SET = new(() => new HashSet<string>(LookData.SHAPE_KEYS.Select(k => k.Key)));

    /// <summary>The item an id names: the catalogue's, else the v1 bridge's.</summary>
    public static CatalogueItem? ItemOf(Catalogue cat, string id) =>
        cat.ById.TryGetValue(id, out var item) ? item : BRIDGE.Value.TryGetValue(id, out var bridged) ? bridged : null;

    /// <summary>Candidates for a slot: the catalogue's items, then bridge items whose ids the catalogue lacks.</summary>
    public static List<CatalogueItem> ItemsFor(Catalogue cat, string slot)
    {
        var own = cat.SlotItems(slot).ToList();
        own.AddRange(LookData.V1_ITEMS.Where(item => item.Slot == slot && !cat.ById.ContainsKey(item.Id)));
        return own;
    }

    public static readonly IReadOnlyDictionary<string, string> HAT_HAIR = new Dictionary<string, string>
    {
        ["hair.long"] = "hair.tie", ["hair.waves"] = "hair.tie", ["hair.pony"] = "hair.tie", ["hair.curls"] = "hair.bob", ["hair.locs"] = "hair.tie", ["hair.coils"] = "hair.buzz",
    };

    public static readonly IReadOnlyDictionary<string, string> AMOUNT_KEY = new Dictionary<string, string>
    {
        ["blush"] = "blush", ["liner"] = "liner", ["lips"] = "lipTint", ["shadow"] = "shadowAmount", ["contour"] = "contour", ["paint"] = "faceArtAmount",
        ["freckles"] = "freckles",
    };

    /// <summary>The base every projection starts from: today's defaults with every amount layer off.</summary>
    static OrderedMap<object> Base()
    {
        var b = Render.DefaultRender();
        b["blush"] = 0.0;
        b["lipTint"] = 0.0;
        b["liner"] = 0.0;
        b["freckles"] = 0.0;
        return b;
    }

    static void WriteWear(OrderedMap<object> output, Wear wear)
    {
        foreach (var (key, value) in wear)
        {
            if (SHAPE_SET.Value.Contains(key)) continue;
            output[key] = value;
        }
    }

    /// <summary>The chosen option of each axis (a missing or unknown choice uses the axis default).</summary>
    public static VariantOption? ChosenOption(VariantAxis axis, Pick pick)
    {
        var id = pick.V?.Get(axis.Id);
        return axis.Options.FirstOrDefault(o => o.Id == id) ?? axis.Options.FirstOrDefault(o => o.Id == axis.Default) ?? axis.Options.FirstOrDefault();
    }

    /// <summary>Write one pick's recipe onto a flat look: base wear, chosen variants, then channel colours.</summary>
    public static void ApplyPick(OrderedMap<object> output, Pick pick, CatalogueItem item)
    {
        WriteWear(output, item.Wear);
        foreach (var axis in item.Variants ?? new List<VariantAxis>())
        {
            var option = ChosenOption(axis, pick);
            if (option != null) WriteWear(output, option.Wear);
        }
        foreach (var ch in item.Channels)
        {
            if (LookData.COLOUR_MAY_BE_EMPTY.Contains(ch.Key) && string.IsNullOrEmpty(pick.C?.Get(ch.Id))) continue;
            var hex = PickColour(pick, ch.Id, item);
            if (!string.IsNullOrEmpty(hex)) output[ch.Key] = hex;
        }
    }

    static void Put(OrderedMap<object> output, Pick? pick, Catalogue cat)
    {
        if (pick == null) return;
        var item = ItemOf(cat, pick.Id);
        if (item != null) ApplyPick(output, pick, item);
    }

    static double Clamp01(double value) => double.IsFinite(value) ? Math.Min(1, Math.Max(0, value)) : 0;

    public static OrderedMap<object> LookFor(PersonLook person, Outfit outfit, Catalogue cat)
    {
        var output = Base();
        output["frame"] = person.Frame;
        if (person.Head != null) output[Heads.KEY] = person.Head;
        foreach (var (key, def) in LookData.SHAPE_KEYS)
        {
            output[key] = person.Shape.TryGetValue(key, out var value) ? value : def;
        }
        output["skin"] = person.Skin.Tone;
        output["skinShade"] = person.Skin.Shade;
        output["eye"] = person.Eyes.Iris;
        output["eyeR"] = person.Eyes.IrisR ?? "";

        var hair = outfit.Hair ?? person.Hair;
        var hatPick = outfit.Acc.Get("hat");
        var hat = hatPick != null ? ItemOf(cat, hatPick.Id) : null;
        if (hat?.HatHair == "compact")
        {
            if (HAT_HAIR.TryGetValue(hair.Id, out var mapped) && ItemOf(cat, mapped) != null) hair = new Pick { Id = mapped, C = hair.C, V = hair.V };
        }
        Put(output, hair, cat);
        output["hairColor"] = person.HairColor.Base;

        Put(output, person.Brows, cat);
        if (person.Brows.Follow) output["browColor"] = "";
        if (person.FacialHair != null)
        {
            Put(output, person.FacialHair, cat);
            if (person.FacialHair.Follow) output["beardColor"] = "";
        }

        foreach (var layer in LookSlots.MAKEUP_LAYERS)
        {
            Layer? value;
            if (outfit.Makeup != null && outfit.Makeup.ContainsKey(layer)) value = outfit.Makeup[layer];
            else value = person.Makeup.Get(layer);
            if (value == null) continue;
            Put(output, value, cat);
            if (AMOUNT_KEY.TryGetValue(layer, out var key)) output[key] = Clamp01(value.Amount);
        }
        var freckles = person.Details.Get("freckles");
        if (freckles != null)
        {
            Put(output, freckles, cat);
            output["freckles"] = Clamp01(freckles.Amount);
        }
        output["marks"] = EncodeMarks(person.Details, cat);
        output["tattoos"] = EncodeTattoos(person.Tattoos, cat);

        foreach (var slot in LookSlots.PIERCING_SLOTS) Put(output, person.Piercings.Get(slot), cat);

        var full = outfit.Wear.Get("full");
        foreach (var slot in LookSlots.GARMENT_SLOTS)
        {
            if (full != null && (slot == "top" || slot == "bottom")) continue;
            Put(output, outfit.Wear.Get(slot), cat);
        }
        foreach (var slot in LookSlots.ACCESSORY_SLOTS) Put(output, outfit.Acc.Get(slot), cat);

        // Older station uniforms used the wide brim. Keep both saves on the
        // fitted service cap without changing hats in personal outfits.
        if (outfit.Id == WorkWear.POST && hatPick?.Id is "hat.cap" or "hat.brim" &&
            hatPick.C?.Get("primary") == "#15283f")
            output["hat"] = "police";

        var earL = output.Get("earL") as string;
        var earR = output.Get("earR") as string;
        output["earrings"] = earL == earR && earL == "stud" ? "studs" : earL == earR && earL == "hoop" ? "hoops" : "none";
        return output;
    }

    /// <summary>Falls back to the occasion's first outfit, then everyday[0].</summary>
    public static Appearance WornLook(LookV2 look, Wearing wearing, Catalogue cat) =>
        Appearance.FromRender(LookFor(look.Person, OutfitOf(look, wearing), cat));

    /// <summary>The outfit `wearing` names; else the occasion's first outfit; else everyday[0].</summary>
    public static Outfit OutfitOf(LookV2 look, Wearing wearing)
    {
        var list = look.Outfits.Get(wearing.Occasion) ?? new List<Outfit>();
        return list.FirstOrDefault(o => o.Id == wearing.Outfit) ?? list.FirstOrDefault() ?? look.Outfits["everyday"][0];
    }

    /// <summary>The pick's colour for a channel, else the item's channel default ("" if the item has no such channel).</summary>
    public static string PickColour(Pick pick, string ch, CatalogueItem item) =>
        pick.C?.Get(ch) ?? item.Channels.FirstOrDefault(c => c.Id == ch)?.Default ?? "";

    // ── encode.ts ──

    static string Num(double value, double lo, double hi)
    {
        var v = double.IsFinite(value) ? Math.Min(hi, Math.Max(lo, value)) : lo;
        return JsNumber.Format(JsMath.Round(v * 1000) / 1000);
    }

    static string ColourOf(Pick pick, string ch, CatalogueItem? item)
    {
        var own = pick.C?.Get(ch);
        if (Appearances.IsColor(own)) return own!.ToLowerInvariant();
        var def = item?.Channels.FirstOrDefault(c => c.Id == ch)?.Default;
        return Appearances.IsColor(def) ? def!.ToLowerInvariant() : "";
    }

    public static string EncodeTattoos(OrderedMap<Tattoo> tattoos, Catalogue cat)
    {
        var parts = new List<string>();
        foreach (var zone in LookSlots.TATTOO_ZONES)
        {
            var tat = tattoos.Get(zone);
            if (tat == null) continue;
            var ink = ColourOf(tat, "ink", cat.ById.GetValueOrDefault(tat.Id));
            parts.Add($"{zone}={tat.Id},{ink},{Num(tat.Amount, 0, 1)},{Num(tat.Scale, 0.5, 1.5)},{Num(tat.Turn, -1, 1)},{(tat.Mirror == true ? 1 : 0)}");
        }
        return string.Join(";", parts);
    }

    public static string EncodeMarks(OrderedMap<Layer> details, Catalogue cat)
    {
        var parts = new List<string>();
        foreach (var slot in LookSlots.DETAIL_SLOTS)
        {
            if (slot == "freckles") continue;
            var layer = details.Get(slot);
            if (layer == null) continue;
            var colour = ColourOf(layer, "primary", cat.ById.GetValueOrDefault(layer.Id));
            parts.Add($"{slot}={layer.Id},{colour},{Num(layer.Amount, 0, 1)}");
        }
        return string.Join(";", parts);
    }
}

/// <summary>look/apply.ts and validate.ts validateWearing.</summary>
public static class LookApply
{
    /// <summary>setLook: the look, a wearing that fits it, and the appearance they make.</summary>
    public static void SetLook(Agent agent, LookV2 look, Catalogue? cat = null)
    {
        agent.Look = look;
        agent.Wearing = ValidateWearing(agent.Wearing, look);
        agent.Appearance = YoungLook.Apply(LookProject.WornLook(look, agent.Wearing, cat ?? LookData.CATALOGUE), Aging.YearsOf(agent));
    }

    public static void SetWearing(Agent agent, Wearing wearing, Catalogue? cat = null)
    {
        agent.Wearing = ValidateWearing(wearing, agent.Look);
        agent.Appearance = YoungLook.Apply(LookProject.WornLook(agent.Look, agent.Wearing, cat ?? LookData.CATALOGUE), Aging.YearsOf(agent));
    }

    public static Wearing ValidateWearing(Wearing? src, LookV2 look)
    {
        var occasion = src != null && LookSlots.OCCASIONS.Contains(src.Occasion) ? src.Occasion : "everyday";
        var list = look.Outfits[occasion];
        var outfit = src != null && list.Any(o => o.Id == src.Outfit) ? src.Outfit : list[0].Id;
        return new Wearing { Occasion = occasion, Outfit = outfit };
    }
}
