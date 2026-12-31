using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>One repair the validator made: where, what kind, and the value it replaced.</summary>
public sealed record LookIssue(string Path, string Code, string? Detail = null);

/// <summary>
/// look/validate.ts: the repairing validator for saved looks. It never throws, always returns a
/// complete LookV2 built from fresh objects (no aliasing with the input), and lists what it had
/// to repair. Running it on its own output gives no issues.
///
/// The C# input is already typed (the save was read into LookV2), so the TypeScript's checks for
/// values of the wrong JSON type reduce to null checks here; a key that is missing is told apart
/// from one that is present through the key order the reader kept.
/// </summary>
public static class LookValidate
{
    static double Num01(double? value, double fallback) =>
        value is double v && double.IsFinite(v) ? Math.Min(1, Math.Max(0, v)) : fallback;

    static Func<double> Seeded(uint seed)
    {
        var s = seed;
        return () =>
        {
            s = unchecked(s * 1664525u + 1013904223u);
            return s / 4294967296.0;
        };
    }

    static uint SeedOf(string text)
    {
        var h = 2166136261u;
        foreach (var ch in text) h = unchecked((h ^ ch) * 16777619u);
        return h;
    }

    /// <summary>True when a record read from JSON had this key (a record made in code has every key it set).</summary>
    static bool Has(JsObject value, string key) => value.JsonKeyOrder == null || value.JsonKeyOrder.Contains(key);

    static string Str(double? value) => value is double v ? JsNumber.Format(v) : "undefined";

    sealed class Checker
    {
        public readonly List<LookIssue> Issues = new();
        readonly Catalogue cat;

        public Checker(Catalogue cat) => this.cat = cat;

        public void Flag(string path, string code, string? detail = null) => Issues.Add(new LookIssue(path, code, detail));

        public string Colour(string? value, string fallback, string path)
        {
            if (Appearances.IsColor(value)) return value!;
            Flag(path, "bad-colour", value ?? "undefined");
            return fallback;
        }

        /// <summary>A clean copy of a pick for `slot`, or null when it cannot be kept.</summary>
        public Pick? Pick(Pick? src, string slot, string path)
        {
            if (src == null || src.Id == null)
            {
                Flag(path, "unknown-item", "not a pick");
                return null;
            }
            var item = LookProject.ItemOf(cat, src.Id);
            if (item == null)
            {
                Flag(path, "unknown-item", src.Id);
                return null;
            }
            if (item.Slot != slot)
            {
                Flag(path, "wrong-slot", $"{src.Id} is {item.Slot}");
                return null;
            }
            if (item.Status != "live")
            {
                Flag(path, "planned-item", src.Id);
                return null;
            }
            var output = new Pick { Id = item.Id };
            CopyChoices(src, item, path, output);
            return output;
        }

        void CopyChoices(Pick src, CatalogueItem item, string path, Pick output)
        {
            if (src.C != null)
            {
                var kept = new OrderedMap<string>();
                foreach (var (ch, hex) in src.C)
                {
                    if (!item.Channels.Any((x) => x.Id == ch)) continue; // a channel the item lost: drop quietly
                    if (Appearances.IsColor(hex)) kept[ch] = hex;
                    else Flag($"{path}.c.{ch}", "bad-colour", hex ?? "null");
                }
                if (kept.Count > 0) output.C = kept;
            }
            if (src.V != null)
            {
                var kept = new OrderedMap<string>();
                foreach (var (axisId, option) in src.V)
                {
                    var axis = item.Variants?.FirstOrDefault((a) => a.Id == axisId);
                    var opt = axis?.Options.FirstOrDefault((o) => o.Id == option);
                    if (axis == null || opt == null)
                    {
                        Flag($"{path}.v.{axisId}", "variant-unknown", option ?? "null");
                        continue;
                    }
                    if (opt.Status == "planned")
                    {
                        Flag($"{path}.v.{axisId}", "planned-item", option);
                        continue;
                    }
                    kept[axisId] = opt.Id;
                }
                if (kept.Count > 0) output.V = kept;
            }
        }

        /// <summary>A fresh pick of type T with the clean id, colours and variants of `src`.</summary>
        T? Typed<T>(Pick? src, string slot, string path) where T : Pick, new()
        {
            var pick = Pick(src, slot, path);
            if (pick == null) return null;
            return new T { Id = pick.Id, C = pick.C, V = pick.V };
        }

        public Layer? Layer(Layer? src, string slot, string path) => LayerAs<Layer>(src, slot, path);

        T? LayerAs<T>(Layer? src, string slot, string path) where T : Layer, new()
        {
            var layer = Typed<T>(src, slot, path);
            if (layer == null) return null;
            double? amount = src != null && Has(src, "amount") ? src.Amount : null;
            if (amount is not double a || !double.IsFinite(a) || a < 0 || a > 1) Flag($"{path}.amount", "shape-range", Str(amount));
            layer.Amount = Num01(amount, 0.5);
            return layer;
        }

        public Tattoo? Tattoo(Tattoo? src, string path)
        {
            var t = LayerAs<Tattoo>(src, "tattoo", path);
            if (t == null) return null;
            double Range(string key, double? value, double lo, double hi, double def)
            {
                if (value is double v && double.IsFinite(v) && v >= lo && v <= hi) return v;
                Flag($"{path}.{key}", "shape-range", Str(value));
                return value is double w && double.IsFinite(w) ? Math.Min(hi, Math.Max(lo, w)) : def;
            }
            t.Scale = Range("scale", Has(src!, "scale") ? src!.Scale : null, 0.5, 1.5, 1);
            t.Turn = Range("turn", Has(src!, "turn") ? src!.Turn : null, -1, 1, 0);
            if (src!.Mirror == true) t.Mirror = true;
            return t;
        }

        FollowPick? Follow(FollowPick? src, string slot, string path)
        {
            var pick = Typed<FollowPick>(src, slot, path);
            if (pick == null) return null;
            // `follow !== false`: a missing follow counts as true.
            pick.Follow = !(Has(src!, "follow") && src!.Follow == false);
            return pick;
        }

        public PersonLook Person(PersonLook? src, PersonLook @base)
        {
            if (src == null)
            {
                Flag("person", "not-object");
                return JsJson.Clone(@base);
            }
            var frame = src.Frame == "feminine" || src.Frame == "masculine" ? src.Frame : @base.Frame;
            if (frame != src.Frame) Flag("person.frame", "not-object", src.Frame ?? "undefined");
            var wearPref = src.WearPref == "feminine" || src.WearPref == "masculine" || src.WearPref == "any" ? src.WearPref : frame;
            if (wearPref != src.WearPref) Flag("person.wearPref", "not-object", src.WearPref ?? "undefined");

            var shapeSrc = src.Shape ?? new OrderedMap<double>();
            var shape = new OrderedMap<double>();
            foreach (var (key, def) in LookData.SHAPE_KEYS)
            {
                if (!shapeSrc.TryGetValue(key, out var value) || !double.IsFinite(value))
                {
                    Flag($"person.shape.{key}", "shape-missing");
                    shape[key] = def;
                }
                else if (value < 0 || value > 1)
                {
                    Flag($"person.shape.{key}", "shape-range", JsNumber.Format(value));
                    shape[key] = Math.Min(1, Math.Max(0, value));
                }
                else shape[key] = value;
            }

            var skinSrc = src.Skin;
            double? shade = skinSrc != null && Has(skinSrc, "shade") ? skinSrc.Shade : null;
            if (shade is not double sh || !(sh >= 0 && sh <= 1)) Flag("person.skin.shade", "shape-range", Str(shade));
            var skin = new SkinTone { Tone = Colour(skinSrc?.Tone, @base.Skin.Tone, "person.skin.tone"), Shade = Num01(shade, 0.5) };

            var eyes = new Eyes { Iris = Colour(src.Eyes?.Iris, @base.Eyes.Iris, "person.eyes.iris") };
            if (src.Eyes?.IrisR != null)
            {
                if (Appearances.IsColor(src.Eyes.IrisR)) eyes.IrisR = src.Eyes.IrisR;
                else Flag("person.eyes.irisR", "bad-colour", src.Eyes.IrisR);
            }

            var hair = Pick(src.Hair, "hair", "person.hair") ?? JsJson.Clone(@base.Hair);
            var hairColor = new HairColor { Base = Colour(src.HairColor?.Base, @base.HairColor.Base, "person.hairColor.base") };
            if (src.HairColor?.Tips != null)
            {
                if (Appearances.IsColor(src.HairColor.Tips)) hairColor.Tips = src.HairColor.Tips;
                else Flag("person.hairColor.tips", "bad-colour", src.HairColor.Tips);
            }

            var brows = Follow(src.Brows, "brows", "person.brows") ?? JsJson.Clone(@base.Brows);
            FollowPick? facialHair = src.FacialHair != null ? Follow(src.FacialHair, "facialHair", "person.facialHair") : null;

            var makeup = new OrderedMap<Layer>();
            var mSrc = src.Makeup ?? new OrderedMap<Layer>();
            foreach (var layer in LookSlots.MAKEUP_LAYERS)
            {
                var raw = mSrc.Get(layer);
                if (raw == null) continue;
                var l = Layer(raw, layer, $"person.makeup.{layer}");
                if (l != null) makeup[layer] = l;
            }
            var details = new OrderedMap<Layer>();
            var dSrc = src.Details ?? new OrderedMap<Layer>();
            foreach (var slot in LookSlots.DETAIL_SLOTS)
            {
                var raw = dSrc.Get(slot);
                if (raw == null) continue;
                var l = Layer(raw, slot, $"person.details.{slot}");
                if (l != null) details[slot] = l;
            }
            var tattoos = new OrderedMap<Tattoo>();
            var tSrc = src.Tattoos ?? new OrderedMap<Tattoo>();
            var count = 0;
            foreach (var zone in LookSlots.TATTOO_ZONES)
            {
                var raw = tSrc.Get(zone);
                if (raw == null) continue;
                if (count >= LookSlots.MAX_TATTOOS)
                {
                    Flag($"person.tattoos.{zone}", "too-many-tattoos");
                    continue;
                }
                var t = Tattoo(raw, $"person.tattoos.{zone}");
                if (t != null)
                {
                    tattoos[zone] = t;
                    count += 1;
                }
            }
            var piercings = new OrderedMap<Pick>();
            var pSrc = src.Piercings ?? new OrderedMap<Pick>();
            foreach (var slot in LookSlots.PIERCING_SLOTS)
            {
                var raw = pSrc.Get(slot);
                if (raw == null) continue;
                var p = Pick(raw, slot, $"person.piercings.{slot}");
                if (p != null && !(LookProject.ItemOf(cat, p.Id)?.None ?? false)) piercings[slot] = p;
            }
            return new PersonLook
            {
                Frame = frame,
                WearPref = wearPref,
                Shape = shape,
                Skin = skin,
                Eyes = eyes,
                Hair = hair,
                HairColor = hairColor,
                Brows = brows,
                FacialHair = facialHair,
                Makeup = makeup,
                Details = details,
                Tattoos = tattoos,
                Piercings = piercings,
                Head = Heads.Read(src.Head) != null ? src.Head : null,
            };
        }

        public Outfit? Outfit(Outfit? src, string path, Outfit fill)
        {
            if (src == null)
            {
                Flag(path, "not-object");
                return null;
            }
            // `{ id, wear: {}, acc: {} }`, then name, hair and makeup as they are found.
            var output = new Outfit { Id = !string.IsNullOrEmpty(src.Id) ? src.Id : "" };
            output.JsonKeyOrder = new[] { "id", "wear", "acc" };
            if (src.Name != null && src.Name.Trim().Length > 0)
            {
                var name = src.Name.Trim();
                output.Name = name.Length > 40 ? name[..40] : name;
            }
            var wSrc = src.Wear ?? new OrderedMap<Pick>();
            foreach (var slot in LookSlots.GARMENT_SLOTS)
            {
                var raw = wSrc.Get(slot);
                if (raw == null) continue;
                var p = Pick(raw, slot, $"{path}.wear.{slot}");
                if (p != null && !(LookProject.ItemOf(cat, p.Id)?.None ?? false)) output.Wear[slot] = p;
            }
            if (output.Wear.ContainsKey("full") && (output.Wear.ContainsKey("top") || output.Wear.ContainsKey("bottom")))
            {
                Flag($"{path}.wear", "full-with-separates");
                output.Wear.Remove("top");
                output.Wear.Remove("bottom");
            }
            if (!output.Wear.ContainsKey("full"))
            {
                foreach (var slot in new[] { "top", "bottom" })
                {
                    if (output.Wear.ContainsKey(slot)) continue;
                    Flag($"{path}.wear.{slot}", "required-empty");
                    var from = fill.Wear.Get(slot);
                    if (from != null) output.Wear[slot] = JsJson.Clone(from);
                    else if (fill.Wear.Get("full") is Pick full)
                    {
                        // the filler wears a full piece: take it whole
                        output.Wear.Remove("top");
                        output.Wear.Remove("bottom");
                        output.Wear["full"] = JsJson.Clone(full);
                        break;
                    }
                }
            }
            if (!output.Wear.ContainsKey("shoes"))
            {
                Flag($"{path}.wear.shoes", "required-empty");
                if (fill.Wear.Get("shoes") is Pick shoes) output.Wear["shoes"] = JsJson.Clone(shoes);
            }
            var aSrc = src.Acc ?? new OrderedMap<Pick>();
            foreach (var slot in LookSlots.ACCESSORY_SLOTS)
            {
                var raw = aSrc.Get(slot);
                if (raw == null) continue;
                var p = Pick(raw, slot, $"{path}.acc.{slot}");
                if (p != null && !(LookProject.ItemOf(cat, p.Id)?.None ?? false)) output.Acc[slot] = p;
            }
            if (src.Hair != null)
            {
                var p = Pick(src.Hair, "hair", $"{path}.hair");
                if (p != null) output.Hair = p;
            }
            if (src.Makeup != null)
            {
                var makeup = new OrderedMap<Layer?>();
                foreach (var layer in LookSlots.MAKEUP_LAYERS)
                {
                    if (!src.Makeup.TryGetValue(layer, out var raw)) continue;
                    if (raw == null)
                    {
                        makeup[layer] = null;
                        continue;
                    }
                    var l = Layer(raw, layer, $"{path}.makeup.{layer}");
                    if (l != null) makeup[layer] = l;
                }
                if (makeup.Count > 0) output.Makeup = makeup;
            }
            return output;
        }
    }

    /// <summary>validateLook(raw, cat): never throws, deep-copies.</summary>
    public static (LookV2 Value, List<LookIssue> Issues) ValidateLook(LookV2? raw, Catalogue cat)
    {
        var check = new Checker(cat);
        try
        {
            return (Run(check, raw, cat), check.Issues);
        }
        catch (Exception error)
        {
            // Defensive: anything unexpected becomes a fresh look.
            check.Flag("", "not-object", error.Message);
            return (JsJson.Clone(LookMigrate.PlainLook("feminine", cat)), check.Issues);
        }
    }

    static LookV2 Run(Checker check, LookV2? src, Catalogue cat)
    {
        if (src == null)
        {
            check.Flag("", "not-object");
            return JsJson.Clone(LookMigrate.PlainLook("feminine", cat));
        }
        if (src.V != 2) check.Flag("v", "bad-version", JsNumber.Format(src.V));
        var srcFrame = src.Person?.Frame == "masculine" ? "masculine" : "feminine";
        var @base = LookMigrate.PlainLook(srcFrame, cat);
        var person = check.Person(src.Person, @base.Person);
        var outfitsSrc = src.Outfits ?? new OrderedMap<List<Outfit>>();
        if (src.Outfits == null) check.Flag("outfits", "not-object");

        var outfits = new OrderedMap<List<Outfit>>();
        // everyday first: the other occasions refill from it
        var order = new[] { "everyday" }.Concat(LookSlots.OCCASIONS.Where((o) => o != "everyday"));
        foreach (var occasion in order)
        {
            var given = outfitsSrc.Get(occasion);
            var list = given ?? new List<Outfit>();
            if (given == null) check.Flag($"outfits.{occasion}", "occasion-empty");
            if (list.Count > LookSlots.MAX_OUTFITS) check.Flag($"outfits.{occasion}", "too-many-outfits", list.Count.ToString());
            var fill = occasion == "everyday" ? @base.Outfits["everyday"][0] : outfits["everyday"][0];
            var kept = new List<Outfit>();
            var ids = new HashSet<string>();
            for (var i = 0; i < list.Count && kept.Count < LookSlots.MAX_OUTFITS; i++)
            {
                var o = check.Outfit(list[i], $"outfits.{occasion}.{i}", fill);
                if (o == null) continue;
                if (o.Id.Length == 0 || ids.Contains(o.Id))
                {
                    check.Flag($"outfits.{occasion}.{i}.id", "duplicate-outfit-id", o.Id);
                    var n = kept.Count + 1;
                    while (ids.Contains($"{occasion}-{n}") || list.Any((x) => x?.Id == $"{occasion}-{n}")) n += 1;
                    o.Id = $"{occasion}-{n}";
                }
                ids.Add(o.Id);
                kept.Add(o);
            }
            if (kept.Count == 0)
            {
                if (given != null) check.Flag($"outfits.{occasion}", "occasion-empty");
                kept.Add(occasion == "everyday"
                    ? JsJson.Clone(fill)
                    : LookMigrate.FallbackOutfit(person, occasion, cat, Seeded(SeedOf(occasion)), $"{occasion}-1", outfits["everyday"][0]));
            }
            outfits[occasion] = kept;
        }
        var rotate = src.Rotate == "first" || src.Rotate == "random" ? src.Rotate : "random";
        if (rotate != src.Rotate) check.Flag("rotate", "not-object", src.Rotate ?? "undefined");
        return new LookV2 { V = 2, Person = person, Outfits = outfits, Rotate = rotate };
    }
}
