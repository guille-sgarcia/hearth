using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// random.ts: coherent random looks. <see cref="Randomize"/> re-rolls only the parts asked for;
/// every other part is returned unchanged (untouched subtrees are shared, not copied).
/// </summary>
public static class LookRandom
{
    /// <summary>The parts the randomizer re-rolls and a padlock keeps ("eyeShape" is a drawer part on top of these).</summary>
    public static readonly string[] RANDOM_PARTS =
    {
        "body", "face", "skin", "eyes", "hair", "brows", "facialHair", "makeup", "details",
        "tattoos", "piercings", "accessories", "outfits", "currentOutfit",
    };

    static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));

    static double R3(double v) => JsMath.Round(v * 1000) / 1000;

    /// <summary>A standard normal draw (Box-Muller; two draws).</summary>
    public static double Gauss(Func<double> next)
    {
        var u = Math.Max(1e-9, next());
        var v = next();
        return Math.Sqrt(-2 * Ieee754.Log(u)) * Ieee754.Cos(2 * Math.PI * v);
    }

    static bool FrameApplies(string key, string frame)
    {
        var frames = ShapeKeys.SHAPE_DEF.TryGetValue(key, out var def) ? def.Frames : null;
        return frames == null || frames.Contains(frame);
    }

    static string PersonMood(PersonLook person, Func<double> next)
    {
        string[] lean = person.WearPref == "masculine" ? new[] { "casual", "utility", "classic", "sporty", "minimal", "smart" }
            : person.WearPref == "feminine" ? new[] { "romantic", "casual", "boho", "classic", "bold", "minimal", "cosy" }
            : LookFilter.MOODS;
        return LookDefaults.OneOf(next, lean);
    }

    static readonly HashSet<string> ADORNED = new() { "romantic", "bold", "boho", "smart", "classic" };

    static void RandomBody(OrderedMap<double> shape, string frame, Func<double> next, bool liveOnly)
    {
        foreach (var key in ShapeKeys.BODY_KEYS)
        {
            if (liveOnly && !Support.ShapeLive(key)) continue;
            if (!FrameApplies(key, frame)) continue;
            shape[key] = Clamp(0.5 + Gauss(next) * ShapeKeys.SHAPE_DEF[key].Spread, 0.08, 0.92);
        }
    }

    /// <summary>The eye-shape keys (the face's "eyes" group): what the `eyeShape` part re-rolls.</summary>
    public static readonly IReadOnlySet<string> EYE_SHAPE_KEYS = new HashSet<string>(ShapeKeys.ShapesIn("eyes"));

    static void RandomFace(OrderedMap<double> shape, string frame, Func<double> next, bool liveOnly, Func<string, bool>? only = null)
    {
        var presets = LookPresets.FACE_PRESETS.Where((p) => p.Frames == null || p.Frames.Contains(frame)).ToList();
        var preset = LookDefaults.OneOf(next, presets);
        foreach (var key in ShapeKeys.FACE_KEYS)
        {
            if (liveOnly && !Support.ShapeLive(key)) continue;
            if (only != null && !only(key)) continue;
            if (ShapeKeys.UNIPOLAR.Contains(key))
            {
                shape[key] = LookDefaults.Chance(next, 0.2) ? Clamp(next() * 0.6, 0, 1) : 0;
                continue;
            }
            var @base = preset.Patch.TryGetValue(key, out var p) ? p : ShapeKeys.ShapeDefault(key);
            shape[key] = Clamp(@base + Gauss(next) * ShapeKeys.SHAPE_DEF[key].Spread, 0.08, 0.92);
        }
    }

    static HairColor RandomHairColour(Catalogue cat, Func<double> next)
    {
        var hair = cat.Sets["hair"];
        var natural = hair.Where((s) => LookData.NATURAL_HAIR.Contains(s.Hex)).ToList();
        var fashion = hair.Where((s) => !LookData.NATURAL_HAIR.Contains(s.Hex)).ToList();
        bool native = cat == LookData.CATALOGUE;
        var list = LookDefaults.Chance(next, native ? 0.97 : 0.87) || fashion.Count == 0 ? natural : fashion;
        if (native && list == natural && natural.Count > 0)
        {
            // The swatches include several pale blondes and greys for editing.
            // Giving each equal odds makes these dominate a small cast.
            var shade = LookDefaults.Weighted(next, natural, s => LookColour.HexToHsl(s.Hex).L switch
            {
                > 0.7 => 0.12, > 0.5 => 0.4, _ => 1
            });
            return new HairColor { Base = shade!.Hex };
        }
        return new HairColor { Base = LookDefaults.OneOf(next, list.Count > 0 ? list : hair).Hex };
    }

    static Pick? DrawPersonItem(Catalogue cat, string slot, PersonLook person, string mood, Func<double> next, bool liveOnly)
    {
        var pool = LookDefaults.Candidates(cat, slot, liveOnly);
        var item = LookDefaults.Weighted(next, pool, (i) => (i.Weight ?? 1) * LookDefaults.LeanWeight(i, person.WearPref) * LookDefaults.MoodWeight(i, mood));
        if (item == null) return null;
        var pick = new Pick { Id = item.Id };
        if (item.Channels.Any((c) => c.Id == "metal")) pick.C = new OrderedMap<string> { ["metal"] = LookDefaults.OneOf(next, cat.Sets["metal"]).Hex };
        return pick;
    }

    static readonly Dictionary<string, Dictionary<string, (double P, double Lo, double Hi)>> MAKEUP_ODDS = new()
    {
        ["feminine"] = new() { ["shadow"] = (0.4, 0.2, 0.7), ["liner"] = (0.8, 0.2, 0.8), ["blush"] = (0.8, 0.1, 0.6), ["lips"] = (0.85, 0.2, 0.9), ["contour"] = (0.2, 0.1, 0.5), ["paint"] = (0.03, 0.4, 0.8), ["nails"] = (0.4, 1, 1) },
        ["any"] = new() { ["shadow"] = (0.25, 0.1, 0.5), ["liner"] = (0.4, 0.1, 0.5), ["blush"] = (0.4, 0.05, 0.4), ["lips"] = (0.4, 0.1, 0.5), ["contour"] = (0.1, 0.1, 0.4), ["paint"] = (0.03, 0.4, 0.8), ["nails"] = (0.2, 1, 1) },
        ["masculine"] = new() { ["shadow"] = (0.05, 0.1, 0.3), ["liner"] = (0.1, 0.05, 0.2), ["blush"] = (0.15, 0.02, 0.15), ["lips"] = (0.15, 0.02, 0.15), ["contour"] = (0.05, 0.1, 0.3), ["paint"] = (0.02, 0.4, 0.8), ["nails"] = (0.05, 1, 1) },
    };

    static OrderedMap<Layer> RandomMakeup(PersonLook person, Catalogue cat, string mood, Func<double> next, bool liveOnly)
    {
        var output = new OrderedMap<Layer>();
        foreach (var layer in LookSlots.MAKEUP_LAYERS)
        {
            var (p, lo, hi) = MAKEUP_ODDS[person.WearPref][layer];
            var pool = LookDefaults.Candidates(cat, layer, liveOnly);
            if (pool.Count == 0 || !LookDefaults.Chance(next, p)) continue;
            var item = LookDefaults.Weighted(next, pool, (i) => LookDefaults.MoodWeight(i, mood));
            if (item == null) continue;
            var pal = LookDefaults.DrawPalette(cat, next, "everyday");
            var pick = LookDefaults.DressItem(cat, item, pal, next, liveOnly);
            output[layer] = new Layer { Id = pick.Id, C = pick.C, V = pick.V, Amount = R3(lo + next() * (hi - lo)) };
        }
        return output;
    }

    static OrderedMap<Layer> RandomDetails(Catalogue cat, Func<double> next, bool liveOnly)
    {
        var output = new OrderedMap<Layer>();
        foreach (var slot in LookSlots.DETAIL_SLOTS)
        {
            var pool = LookDefaults.Candidates(cat, slot, liveOnly);
            if (pool.Count == 0 || !LookDefaults.Chance(next, slot == "freckles" ? 0.3 : 0.1)) continue;
            var item = LookDefaults.OneOf(next, pool);
            output[slot] = new Layer { Id = item.Id, Amount = R3(0.4 + next() * 0.6) };
        }
        return output;
    }

    static OrderedMap<Tattoo> RandomTattoos(Catalogue cat, Func<double> next, bool liveOnly)
    {
        var pool = LookDefaults.Candidates(cat, "tattoo", liveOnly);
        var output = new OrderedMap<Tattoo>();
        if (pool.Count == 0 || LookDefaults.Chance(next, 0.8)) return output;
        var count = 1 + Math.Floor(next() * 3);
        var zones = LookSlots.TATTOO_ZONES.ToList();
        for (var i = 0; i < count && i < LookSlots.MAX_TATTOOS && zones.Count > 0; i++)
        {
            var at = (int)(Math.Floor(next() * zones.Count) % zones.Count);
            var zone = zones[at];
            zones.RemoveAt(at);
            var item = LookDefaults.OneOf(next, pool);
            var ink = item.Channels.Any((c) => c.Id == "ink");
            var t = JsJson.WithKeys(new Tattoo
            {
                Id = item.Id, Amount = R3(0.7 + next() * 0.3),
                Scale = R3(0.7 + next() * 0.6), Turn = R3((next() * 2 - 1) * 0.3),
            }, "id", "amount", "scale", "turn");
            if (ink)
            {
                t.C = new OrderedMap<string> { ["ink"] = LookDefaults.OneOf(next, cat.Sets["ink"]).Hex };
                JsJson.NoteKey(t, "c");
            }
            output[zone] = t;
        }
        return output;
    }

    static OrderedMap<Pick> RandomPiercings(Catalogue cat, PersonLook person, string mood, Func<double> next, bool liveOnly)
    {
        var output = new OrderedMap<Pick>();
        var roll = next();
        var count = roll < 0.7 ? 0 : roll < 0.9 ? 1 : 2;
        var slots = LookSlots.PIERCING_SLOTS.Where((s) => LookDefaults.Candidates(cat, s, liveOnly).Count > 0).ToList();
        var metal = LookDefaults.OneOf(next, cat.Sets["metal"]).Hex;
        for (var i = 0; i < count && slots.Count > 0; i++)
        {
            var at = (int)(Math.Floor(next() * slots.Count) % slots.Count);
            var slot = slots[at];
            slots.RemoveAt(at);
            var pick = DrawPersonItem(cat, slot, person, mood, next, liveOnly);
            if (pick == null) continue;
            if (pick.C?.Get("metal") is { Length: > 0 })
            {
                var c = pick.C.Clone((v) => v);
                c["metal"] = metal;
                pick = new Pick { Id = pick.Id, C = c, V = pick.V };
            }
            output[slot] = pick;
        }
        return output;
    }

    static Outfit With(Outfit o, OrderedMap<Pick>? wear = null, OrderedMap<Pick>? acc = null)
    {
        var copy = (Outfit)o.ShallowCopy();
        if (wear != null) copy.Wear = wear;
        if (acc != null) copy.Acc = acc;
        return copy;
    }

    static Outfit RerollGarments(Outfit o, PersonLook person, string occasion, Catalogue cat, string mood, Func<double> next, bool liveOnly)
    {
        var pal = LookDefaults.DrawPalette(cat, next, occasion);
        return With(o, wear: LookDefaults.DrawGarments(person, occasion, cat, next, LookDefaults.OutfitMood(occasion, next, mood), liveOnly, pal));
    }

    static Outfit RerollAccessories(Outfit o, PersonLook person, string occasion, Catalogue cat, string mood, Func<double> next, bool liveOnly)
    {
        var pal = LookDefaults.DrawPalette(cat, next, occasion);
        var anchorId = (o.Wear.Get("full") ?? o.Wear.Get("top"))?.Id ?? "";
        double? anchor = cat.ById.TryGetValue(anchorId, out var a) ? a.Formality : null;
        var m = LookDefaults.OutfitMood(occasion, next, ADORNED.Contains(mood) ? mood : null);
        return With(o, acc: LookDefaults.DrawAccessories(person, occasion, cat, next, m, liveOnly, pal, anchor));
    }

    static readonly IReadOnlySet<string> NO_PARTS = new HashSet<string>();

    static bool SamePerson(PersonLook a, PersonLook b) =>
        a.Frame == b.Frame && a.WearPref == b.WearPref && ReferenceEquals(a.Shape, b.Shape) && ReferenceEquals(a.Skin, b.Skin)
        && ReferenceEquals(a.Eyes, b.Eyes) && ReferenceEquals(a.Hair, b.Hair) && ReferenceEquals(a.HairColor, b.HairColor)
        && ReferenceEquals(a.Brows, b.Brows) && ReferenceEquals(a.FacialHair, b.FacialHair) && ReferenceEquals(a.Makeup, b.Makeup)
        && ReferenceEquals(a.Details, b.Details) && ReferenceEquals(a.Tattoos, b.Tattoos) && ReferenceEquals(a.Piercings, b.Piercings) && a.Head == b.Head;

    /// <summary>
    /// Re-roll `parts` of the look. `keep` names padlocked parts: a kept part survives even where a
    /// wider part would re-roll it.
    /// </summary>
    public static LookV2 Randomize(LookV2 look, IReadOnlySet<string> parts, Wearing at, Catalogue cat, Func<double> next, bool liveOnly = true, IReadOnlySet<string>? keep = null)
    {
        keep ??= NO_PARTS;
        var before = look.Person;
        var mood = PersonMood(before, next);
        var person = (PersonLook)before.ShallowCopy();
        bool Has(string p) => parts.Contains(p) && !keep.Contains(p);

        if (Has("body") || Has("face") || Has("eyeShape"))
        {
            var shape = before.Shape.Clone((v) => v);
            if (Has("body")) RandomBody(shape, person.Frame, next, liveOnly);
            if (Has("face")) RandomFace(shape, person.Frame, next, liveOnly, keep.Contains("eyeShape") ? (k) => !EYE_SHAPE_KEYS.Contains(k) : null);
            else if (Has("eyeShape")) RandomFace(shape, person.Frame, next, liveOnly, (k) => EYE_SHAPE_KEYS.Contains(k));
            person.Shape = shape;
        }
        if (Has("skin"))
        {
            var tone = LookDefaults.OneOf(next, cat.Sets["skin"]).Hex;
            var shadeLive = !liveOnly || Support.LIVE_KEYS.Contains("skinShade");
            person.Skin = new SkinTone { Tone = tone, Shade = shadeLive ? R3(Clamp(0.5 + Gauss(next) * 0.1, 0, 1)) : before.Skin.Shade };
        }
        if (Has("eyes"))
        {
            var iris = LookDefaults.OneOf(next, cat.Sets["eyes"]).Hex;
            var odd = (!liveOnly || Support.LIVE_KEYS.Contains("eyeR")) && LookDefaults.Chance(next, 0.03);
            person.Eyes = odd ? new Eyes { Iris = iris, IrisR = LookDefaults.OneOf(next, cat.Sets["eyes"]).Hex } : new Eyes { Iris = iris };
        }
        if (Has("hair"))
        {
            person.Hair = DrawPersonItem(cat, "hair", person, mood, next, liveOnly) ?? before.Hair;
            person.HairColor = RandomHairColour(cat, next);
        }
        if (Has("brows"))
        {
            var pick = DrawPersonItem(cat, "brows", person, mood, next, liveOnly);
            person.Brows = pick != null ? new FollowPick { Id = pick.Id, C = pick.C, V = pick.V, Follow = LookDefaults.Chance(next, 0.9) } : before.Brows;
            if (!person.Brows.Follow && person.Brows.Id.Length > 0)
            {
                cat.ById.TryGetValue(person.Brows.Id, out var item);
                if (item != null && item.Channels.Any((c) => c.Id == "primary"))
                {
                    var b = person.Brows;
                    person.Brows = new FollowPick { Id = b.Id, C = new OrderedMap<string> { ["primary"] = LookDefaults.OneOf(next, cat.Sets["hair"]).Hex }, V = b.V, Follow = b.Follow };
                }
            }
        }
        if (Has("facialHair"))
        {
            var bearded = person.Frame == "masculine" || person.WearPref == "masculine" ? 0.45 : 0.02;
            var pick = LookDefaults.Chance(next, bearded) ? DrawPersonItem(cat, "facialHair", person, mood, next, liveOnly) : null;
            person.FacialHair = pick != null ? new FollowPick { Id = pick.Id, C = pick.C, V = pick.V, Follow = true } : null;
        }
        if (Has("makeup")) person.Makeup = RandomMakeup(person, cat, mood, next, liveOnly);
        if (Has("details")) person.Details = RandomDetails(cat, next, liveOnly);
        if (Has("tattoos")) person.Tattoos = RandomTattoos(cat, next, liveOnly);
        if (Has("piercings")) person.Piercings = RandomPiercings(cat, person, mood, next, liveOnly);

        var outfits = look.Outfits;
        var garments = Has("outfits");
        var accessories = Has("accessories");
        var kept = keep.Contains("currentOutfit") ? LookProject.OutfitOf(look, at) : null;
        if (garments || accessories)
        {
            outfits = outfits.Clone((v) => v);
            foreach (var occasion in LookSlots.OCCASIONS)
            {
                outfits[occasion] = outfits[occasion].Select((o) =>
                {
                    if (ReferenceEquals(o, kept)) return o;
                    var output = o;
                    if (garments) output = RerollGarments(output, person, occasion, cat, mood, next, liveOnly);
                    if (accessories) output = RerollAccessories(output, person, occasion, cat, mood, next, liveOnly);
                    return output;
                }).ToList();
            }
        }
        if (Has("currentOutfit"))
        {
            var withOutfits = (LookV2)look.ShallowCopy();
            withOutfits.Outfits = outfits;
            var current = LookProject.OutfitOf(withOutfits, at);
            var occasion = LookSlots.OCCASIONS.Contains(at.Occasion) && outfits[at.Occasion].Contains(current)
                ? at.Occasion
                : LookSlots.OCCASIONS.FirstOrDefault((occ) => outfits[occ].Contains(current)) ?? "everyday";
            var fresh = LookDefaults.MakeOutfit(person, occasion, cat, next, current.Id, LookDefaults.OutfitMood(occasion, next, mood), liveOnly);
            var replaced = With(current, wear: fresh.Wear, acc: keep.Contains("accessories") ? current.Acc : fresh.Acc);
            outfits = outfits.Clone((v) => v);
            outfits[occasion] = outfits[occasion].Select((o) => ReferenceEquals(o, current) ? replaced : o).ToList();
        }

        var result = (LookV2)look.ShallowCopy();
        result.Person = SamePerson(person, before) ? before : person;
        result.Outfits = outfits;
        return result;
    }

    static readonly IReadOnlySet<string> ALL_PARTS = new HashSet<string>
    {
        "body", "face", "skin", "eyes", "hair", "brows", "facialHair", "makeup", "details", "tattoos", "piercings", "accessories", "outfits",
    };

    /// <summary>A whole new random person.</summary>
    public static LookV2 RandomLook(Catalogue cat, Func<double> next, string? frame = null)
    {
        var f = frame ?? (next() < 0.5 ? "feminine" : "masculine");
        var person = LookDefaults.DefaultPerson(f);
        if (LookDefaults.Chance(next, 0.08)) person.WearPref = "any";
        var outfits = new OrderedMap<List<Outfit>>();
        foreach (var o in LookSlots.OCCASIONS) outfits[o] = new List<Outfit> { new() { Id = $"{o}-1" } };
        var @base = new LookV2 { V = 2, Person = person, Outfits = outfits, Rotate = "random" };
        return Randomize(@base, ALL_PARTS, new Wearing { Occasion = "everyday", Outfit = "everyday-1" }, cat, next, true);
    }

    /// <summary>One random pick for a slot, suited to the occasion (null when nothing live fits).</summary>
    public static Pick? RandomPick(string slot, PersonLook person, string occasion, Catalogue cat, Func<double> next)
    {
        var mood = LookDefaults.OutfitMood(occasion, next);
        var item = LookDefaults.DrawItem(cat, slot, new LookDefaults.DrawContext { Person = person, Occasion = occasion, Mood = mood, LiveOnly = true }, next);
        if (item == null || !item.Live) return null;
        return LookDefaults.DressItem(cat, item, LookDefaults.DrawPalette(cat, next, occasion), next, true);
    }

    /// <summary>The occasion templates' moods.</summary>
    public static IReadOnlyList<string> OccasionMoods(string occasion) => LookDefaults.OCCASION_TEMPLATE[occasion].Moods;
}
