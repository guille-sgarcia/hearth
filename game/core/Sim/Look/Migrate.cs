using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>look/migrate.ts: a v1 flat Appearance to a LookV2.</summary>
public static class LookMigrate
{
    static readonly Dictionary<string, string[]> OWNS = new()
    {
        ["top"] = new[] { "topStyle", "top", "topAccent", "print" },
        ["bottom"] = new[] { "bottomStyle", "bottom" },
        ["full"] = new[] { "topStyle", "top", "topAccent", "print", "bottomStyle", "bottom" },
        ["shoes"] = new[] { "shoeStyle", "shoes" },
        ["hair"] = new[] { "hair" },
        ["neck"] = new[] { "necklace" },
        ["belt"] = new[] { "belt" },
        ["lips"] = new[] { "lipColor" },
        ["brows"] = Array.Empty<string>(),
        ["blush"] = Array.Empty<string>(),
        ["liner"] = Array.Empty<string>(),
        ["freckles"] = Array.Empty<string>(),
    };

    static string EarValue(string earrings) => earrings switch { "studs" => "stud", "hoops" => "hoop", _ => "none" };

    static bool EmptyChoice(string slot, Appearance flat) => slot switch
    {
        "top" => flat.TopStyle == "dress",
        "bottom" => flat.TopStyle == "dress",
        "full" => flat.TopStyle != "dress",
        "neck" => flat.Necklace == "none",
        "belt" => flat.Belt == "none",
        "earL" or "earR" => flat.Earrings == "none",
        _ => false,
    };

    static (int Hit, int Of) Score(string slot, Appearance flat, OrderedMap<object> output)
    {
        if (slot == "earL") return ((output.Get("earL") as string) == EarValue(flat.Earrings) ? 1 : 0, 1);
        if (slot == "earR") return ((output.Get("earR") as string) == EarValue(flat.Earrings) ? 1 : 0, 1);
        var keys = OWNS.TryGetValue(slot, out var owned) ? owned : Array.Empty<string>();
        var hit = 0;
        foreach (var key in keys) if (Equals(output.Get(key), flat.GetField(key))) hit += 1;
        return (hit, keys.Length);
    }

    static OrderedMap<object> View(Appearance flat)
    {
        var view = Render.DefaultRender();
        foreach (var key in view.Keys) if (Appearance.IsField(key)) view[key] = flat.GetField(key)!;
        return view;
    }

    static Pick PickFor(CatalogueItem item, Appearance flat)
    {
        var view = View(flat);
        var pick = new Pick { Id = item.Id };
        var c = new OrderedMap<string>();
        foreach (var ch in item.Channels)
        {
            var value = view.Get(ch.Key);
            if (value is string s && Appearances.IsColor(s)) c[ch.Id] = s;
        }
        if (c.Count > 0) pick.C = c;
        var v = new OrderedMap<string>();
        foreach (var axis in item.Variants ?? new List<VariantAxis>())
        {
            var fits = axis.Options.Where(o => o.Wear.All(kv => Equals(view.Get(kv.Key), kv.Value))).ToList();
            var best = fits.FirstOrDefault(o => o.Wear.Count > 0) ?? fits.FirstOrDefault();
            if (best != null && best.Id != axis.Default) v[axis.Id] = best.Id;
        }
        if (v.Count > 0) pick.V = v;
        return pick;
    }

    /// <summary>The pick that reproduces the v1 value(s) of `slot` in `flat`, or null when the slot is empty.</summary>
    public static Pick? ItemForFlat(string slot, Appearance flat, Catalogue cat)
    {
        if (EmptyChoice(slot, flat)) return null;
        var live = LookProject.ItemsFor(cat, slot).Where(item => item.Status == "live" && !item.None).ToList();
        var candidates = live.Where(item => item.V1).Concat(live.Where(item => !item.V1));
        Pick? best = null;
        var bestHit = 0;
        foreach (var item in candidates)
        {
            var pick = PickFor(item, flat);
            var output = Render.DefaultRender();
            LookProject.ApplyPick(output, pick, item);
            var (hit, of) = Score(slot, flat, output);
            if (hit == of) return pick;
            if (hit > bestHit)
            {
                best = pick;
                bestHit = hit;
            }
        }
        return best;
    }

    static Layer? MakeLayer(string slot, double amount, Appearance flat, Catalogue cat)
    {
        var pick = ItemForFlat(slot, flat, cat);
        return pick != null ? new Layer { Id = pick.Id, C = pick.C, V = pick.V, Amount = amount } : null;
    }

    /// <summary>The person half of a v1 look.</summary>
    public static PersonLook PersonFromV1(Appearance flat, Catalogue cat)
    {
        var shape = new OrderedMap<double>();
        foreach (var (key, def) in LookData.SHAPE_KEYS) shape[key] = def;
        foreach (var key in LookData.BODY_KEYS_V1.Concat(LookData.FACE_KEYS_V1)) shape[key] = flat.Slider(key);
        var makeup = new OrderedMap<Layer>();
        var lips = MakeLayer("lips", flat.LipTint, flat, cat);
        if (lips != null) makeup["lips"] = lips;
        if (flat.Blush > 0) { var l = MakeLayer("blush", flat.Blush, flat, cat); if (l != null) makeup["blush"] = l; }
        if (flat.Liner > 0) { var l = MakeLayer("liner", flat.Liner, flat, cat); if (l != null) makeup["liner"] = l; }
        var details = new OrderedMap<Layer>();
        if (flat.Freckles > 0) { var l = MakeLayer("freckles", flat.Freckles, flat, cat); if (l != null) details["freckles"] = l; }
        var brows = ItemForFlat("brows", flat, cat) ?? new Pick { Id = "brow.natural" };
        return new PersonLook
        {
            Frame = flat.Frame,
            WearPref = flat.Frame,
            Shape = shape,
            Skin = new SkinTone { Tone = flat.Skin, Shade = 0.5 },
            Eyes = new Eyes { Iris = flat.Eye },
            Hair = ItemForFlat("hair", flat, cat) ?? new Pick { Id = "hair.long" },
            HairColor = new HairColor { Base = flat.HairColor },
            Brows = new FollowPick { Id = brows.Id, C = brows.C, V = brows.V, Follow = true },
            FacialHair = null,
            Makeup = makeup,
            Details = details,
            Tattoos = new OrderedMap<Tattoo>(),
            Piercings = new OrderedMap<Pick>(),
        };
    }

    /// <summary>The outfit half of a v1 look: what the flat look wears.</summary>
    public static Outfit OutfitFromV1(Appearance flat, Catalogue cat, string id)
    {
        var wear = new OrderedMap<Pick>();
        var acc = new OrderedMap<Pick>();
        foreach (var slot in new[] { "top", "bottom", "full", "shoes" })
        {
            var pick = ItemForFlat(slot, flat, cat);
            if (pick != null) wear[slot] = pick;
        }
        foreach (var slot in new[] { "neck", "earL", "earR", "belt" })
        {
            var pick = ItemForFlat(slot, flat, cat);
            if (pick != null) acc[slot] = pick;
        }
        return new Outfit { Id = id, Wear = wear, Acc = acc };
    }

    static readonly string[] SOFT = { "#f4f1ec", "#d9cdb8", "#f2a7c0", "#4a5a7a", "#8a7a66", "#2f6f8f" };
    static readonly string[] NEUTRAL = { "#1f1d22", "#2c3e6b", "#4a5a7a", "#8a7a66", "#f4f1ec", "#3a3a40" };
    static readonly string[] BRIGHT = { "#c8202c", "#e86a9a", "#f0c94a", "#3f8a5c", "#2f6f8f", "#7a5a9a", "#b0623a" };

    static string One(string[] list, Func<double> next) => list[(int)(Math.Floor(next() * list.Length) % list.Length)];

    /// <summary>A plain outfit for an occasion built from v1 pieces only.</summary>
    public static Outfit FallbackOutfit(PersonLook person, string occasion, Catalogue cat, Func<double> next, string id, Outfit? from = null)
    {
        var fem = person.WearPref == "feminine" || (person.WearPref == "any" && person.Frame == "feminine");
        var flat = new Appearance { Frame = person.Frame };
        void Set(string top, string bottom, string shoe)
        {
            flat.TopStyle = top;
            flat.BottomStyle = bottom;
            flat.ShoeStyle = shoe;
        }
        switch (occasion)
        {
            case "sleep":
                Set(One(new[] { "tee", "tank" }, next), One(new[] { "shorts", "leggings" }, next), "barefoot");
                flat.Top = One(SOFT, next); flat.TopAccent = flat.Top; flat.Bottom = One(SOFT, next);
                break;
            case "swim":
                Set(fem ? One(new[] { "tank", "croptop" }, next) : "tank", fem ? One(new[] { "shorts", "mini" }, next) : "shorts", "barefoot");
                flat.Top = One(BRIGHT, next); flat.TopAccent = flat.Top; flat.Bottom = One(BRIGHT, next);
                break;
            case "active":
                Set(One(new[] { "tee", "tank" }, next), fem ? One(new[] { "leggings", "shorts" }, next) : "shorts", "sneakers");
                flat.Top = One(BRIGHT, next); flat.TopAccent = "#f4f1ec"; flat.Bottom = One(NEUTRAL, next); flat.Shoes = One(new[] { "#f4f1ec", "#1f1d22" }, next);
                break;
            case "formal":
                Set(fem ? One(new[] { "collar", "dress" }, next) : "collar", fem ? One(new[] { "skirt", "trousers" }, next) : "trousers", fem ? One(new[] { "flats", "heels" }, next) : "boots");
                if (flat.TopStyle == "dress") flat.BottomStyle = "leggings";
                flat.Top = One(new[] { "#f4f1ec", "#2c3e6b", "#1f1d22" }, next); flat.TopAccent = One(NEUTRAL, next);
                flat.Bottom = One(NEUTRAL, next); flat.Shoes = One(new[] { "#1f1d22", "#5a3a22" }, next);
                break;
            case "party":
                Set(fem ? One(new[] { "dress", "croptop", "sweater" }, next) : One(new[] { "collar", "sweater" }, next), fem ? One(new[] { "mini", "skirt", "jeans" }, next) : "jeans", fem ? "heels" : "boots");
                if (flat.TopStyle == "dress") flat.BottomStyle = "leggings";
                flat.Top = One(BRIGHT, next); flat.TopAccent = One(new[] { "#f4f1ec", "#1f1d22", "#f0c94a" }, next);
                flat.Bottom = One(NEUTRAL, next); flat.Shoes = One(new[] { "#1f1d22", "#c8202c", "#f4f1ec" }, next);
                break;
            case "everyday":
                Set(fem ? One(new[] { "tee", "sweater", "cardigan" }, next) : One(new[] { "tee", "sweater", "hoodie" }, next), "jeans", "sneakers");
                flat.Top = One(BRIGHT, next); flat.TopAccent = "#f4f1ec"; flat.Bottom = "#4a5a7a";
                break;
        }
        var outfit = OutfitFromV1(flat, cat, id);
        if (from != null && (occasion == "formal" || occasion == "party")) outfit.Acc = JsJson.Clone(from.Acc);
        return outfit;
    }

    /// <summary>Default outfits: the catalogue's (defaults.ts) when available, else v1-piece fallbacks. `everyday` is kept.</summary>
    public static OrderedMap<List<Outfit>> OutfitsAround(PersonLook person, Outfit everyday, Catalogue cat, Func<double> next)
    {
        OrderedMap<List<Outfit>>? made = null;
        try
        {
            var got = LookDefaults.DefaultOutfits(person, cat == LookData.CATALOGUE ? LookData.Generated : cat, next,
                new Dictionary<string, List<Outfit>> { ["everyday"] = new() { everyday } });
            if (LookSlots.OCCASIONS.All(o => got.Get(o) is { Count: > 0 })) made = got;
        }
        catch (Exception)
        {
            made = null;
        }
        var output = new OrderedMap<List<Outfit>>();
        foreach (var occasion in LookSlots.OCCASIONS)
        {
            output[occasion] = occasion == "everyday"
                ? new List<Outfit> { everyday }
                : made?.Get(occasion) ?? new List<Outfit> { FallbackOutfit(person, occasion, cat, next, $"{occasion}-1", everyday) };
        }
        return output;
    }

    public static LookV2 LookFromV1(Appearance a, Catalogue cat, Func<double> next)
    {
        var flat = Appearances.NormalizeAppearance(a.ToV1Json());
        var person = PersonFromV1(flat, cat);
        var everyday = OutfitFromV1(flat, cat, "everyday-1");
        return new LookV2 { V = 2, Person = person, Outfits = OutfitsAround(person, everyday, cat, next), Rotate = "random" };
    }

    static readonly Dictionary<(Catalogue, string), LookV2> PLAIN = new();

    /// <summary>A complete look for a fresh person of this frame. Callers clone it before changing it.</summary>
    public static LookV2 PlainLook(string frame, Catalogue cat)
    {
        lock (PLAIN)
        {
            if (PLAIN.TryGetValue((cat, frame), out var look)) return look;
            uint s = 0x9e3779b9;
            double Next()
            {
                s = unchecked(s * 1664525u + 1013904223u);
                return s / 4294967296.0;
            }
            look = LookFromV1(new Appearance { Frame = frame, Hair = frame == "feminine" ? "long" : "crop" }, cat, Next);
            PLAIN[(cat, frame)] = look;
            return look;
        }
    }
}
