using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>colour.ts: the colour maths the outfit drawer scores swatches with.</summary>
public static partial class LookColour
{
    static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));

    public static (double R, double G, double B) HexToRgb(string h)
    {
        if (!Appearances.IsColor(h)) return (0.5, 0.5, 0.5);
        var n = int.Parse(h.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (((n >> 16) & 255) / 255.0, ((n >> 8) & 255) / 255.0, (n & 255) / 255.0);
    }

    public static (double H, double S, double L) HexToHsl(string h)
    {
        var (r, g, b) = HexToRgb(h);
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        var d = max - min;
        if (d == 0) return (0, 0, l);
        var s = d / (1 - Math.Abs(2 * l - 1));
        double hue;
        if (max == r) hue = ((g - b) / d) % 6;
        else if (max == g) hue = (b - r) / d + 2;
        else hue = (r - g) / d + 4;
        hue *= 60;
        if (hue < 0) hue += 360;
        return (hue, Clamp(s, 0, 1), l);
    }

    static double ToLinear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    public static (double L, double A, double B) HexToOklab(string h)
    {
        var (r0, g0, b0) = HexToRgb(h);
        var r = ToLinear(r0);
        var g = ToLinear(g0);
        var b = ToLinear(b0);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (
            0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s);
    }

    public static double Distance(string a, string b)
    {
        var p = HexToOklab(a);
        var q = HexToOklab(b);
        return JsMath.Hypot(p.L - q.L, p.A - q.A, p.B - q.B);
    }

    public static string FamilyOf(string h)
    {
        var (hue, s, l) = HexToHsl(h);
        if (l < 0.16) return "dark";
        if (l > 0.9) return "light";
        if (s < 0.14 || (s < 0.22 && (l < 0.3 || l > 0.8)))
        {
            if (l < 0.25) return "dark";
            if (l > 0.82) return "light";
            return "neutral";
        }
        if (hue >= 12 && hue < 50 && (l < 0.42 || (s < 0.5 && l < 0.72))) return "brown";
        if (hue < 12 || hue >= 345) return l > 0.72 ? "pink" : "red";
        if (hue < 40) return "orange";
        if (hue < 68) return "yellow";
        if (hue < 160) return "green";
        if (hue < 195) return "teal";
        if (hue < 255) return "blue";
        if (hue < 290) return "purple";
        return "pink";
    }

    public sealed record Scheme(double Anchor, string Harmony, string Neutral);

    static readonly string[] SCHEME_NEUTRALS = { "#f4f1ec", "#1f1d22", "#8a7a66", "#d9cdb8", "#4a5a7a", "#7f8e9c" };

    public static Scheme DrawScheme(Func<double> next)
    {
        var anchor = Math.Floor(next() * 360) % 360;
        var roll = next();
        var harmony = roll < 0.25 ? "mono" : roll < 0.55 ? "analogous" : roll < 0.75 ? "complement" : "neutral-pop";
        var neutral = SCHEME_NEUTRALS[(int)(Math.Floor(next() * SCHEME_NEUTRALS.Length) % SCHEME_NEUTRALS.Length)];
        return new Scheme(anchor, harmony, neutral);
    }

    static double HueGap(double a, double b)
    {
        var d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }

    public static double[] SchemeHues(Scheme s) => s.Harmony switch
    {
        "mono" => new[] { s.Anchor },
        "analogous" => new[] { s.Anchor - 30, s.Anchor, s.Anchor + 30 }.Select(h => (h + 360) % 360).ToArray(),
        "complement" => new[] { s.Anchor, (s.Anchor + 180) % 360 },
        _ => new[] { s.Anchor },
    };

    public static bool IsNeutral(string h)
    {
        var f = FamilyOf(h);
        if (f == "neutral" || f == "dark" || f == "light") return true;
        var (_, s, _) = HexToHsl(h);
        return f == "brown" && s < 0.35;
    }

    public static double ScoreSwatch(string h, Scheme s)
    {
        if (!Appearances.IsColor(h)) return 0;
        var near = Math.Max(0, 1 - Distance(h, s.Neutral) * 3);
        if (IsNeutral(h)) return Math.Max(s.Harmony == "neutral-pop" ? 0.8 : 0.55, near);
        var (hue, _, _) = HexToHsl(h);
        var gap = SchemeHues(s).Select(x => HueGap(hue, x)).Min();
        var fit = Math.Max(0, 1 - gap / 45);
        return Math.Max(0.03, s.Harmony == "neutral-pop" ? fit * 0.7 : fit);
    }
}

/// <summary>defaults.ts: default outfits drawn from the catalogue.</summary>
public static partial class LookDefaults
{
    public sealed record Template(string[] Need, (string Slot, double P)[] Maybe, string[] Moods, double Lo, double Hi);

    public static readonly IReadOnlyDictionary<string, Template> OCCASION_TEMPLATE = new Dictionary<string, Template>
    {
        ["everyday"] = new(new[] { "top", "bottom", "shoes" },
            new[] { ("full", 0.15), ("neck", 0.3), ("earL", 0.35), ("belt", 0.2), ("wristL", 0.25), ("glasses", 0.1), ("hat", 0.08) },
            new[] { "casual", "minimal", "classic", "boho", "utility", "cosy" }, 0, 2),
        ["formal"] = new(new[] { "top", "bottom", "shoes" },
            new[] { ("full", 0.45), ("neck", 0.5), ("earL", 0.5), ("belt", 0.3), ("wristL", 0.35), ("ringL", 0.2) },
            new[] { "smart", "classic", "romantic" }, 2, 3),
        ["active"] = new(new[] { "top", "bottom", "shoes" },
            new[] { ("wristL", 0.3), ("hat", 0.15) },
            new[] { "sporty", "utility", "casual" }, 0, 1),
        ["sleep"] = new(new[] { "top", "bottom", "shoes" },
            new[] { ("full", 0.7) },
            new[] { "cosy", "minimal" }, 0, 1),
        ["party"] = new(new[] { "top", "bottom", "shoes" },
            new[] { ("full", 0.3), ("neck", 0.6), ("earL", 0.6), ("wristL", 0.35), ("ringL", 0.2) },
            new[] { "bold", "romantic", "smart" }, 1, 3),
        ["swim"] = new(new[] { "top", "bottom", "shoes" },
            new[] { ("full", 0.6), ("glasses", 0.2), ("hat", 0.15) },
            new[] { "sporty", "bold", "minimal" }, 0, 1),
    };

    static readonly Dictionary<string, string[]> OPPOSES = new()
    {
        ["casual"] = new[] { "smart" }, ["smart"] = new[] { "casual", "sporty", "cosy" }, ["sporty"] = new[] { "smart", "romantic", "classic" },
        ["cosy"] = new[] { "smart", "bold" }, ["bold"] = new[] { "minimal", "cosy", "classic" }, ["classic"] = new[] { "bold", "sporty" },
        ["boho"] = new[] { "minimal", "smart" }, ["utility"] = new[] { "romantic" }, ["romantic"] = new[] { "utility", "sporty" }, ["minimal"] = new[] { "bold", "boho" },
    };

    static readonly Dictionary<string, double> ACCESSORY_BUDGET = new()
    {
        ["casual"] = 2, ["smart"] = 2, ["sporty"] = 1, ["cosy"] = 1, ["bold"] = 3, ["classic"] = 2, ["boho"] = 3, ["utility"] = 1, ["romantic"] = 3, ["minimal"] = 1,
    };

    public static bool Chance(Func<double> next, double p) => next() < p;

    public static T OneOf<T>(Func<double> next, IReadOnlyList<T> list) => list[(int)(Math.Floor(next() * list.Count) % list.Count)];

    public static T? Weighted<T>(Func<double> next, IReadOnlyList<T> list, Func<T, double> weight) where T : class
    {
        var total = 0.0;
        var ws = new double[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            var w = Math.Max(0, weight(list[i]));
            total += w;
            ws[i] = w;
        }
        if (total <= 0) return null;
        var roll = next() * total;
        for (var i = 0; i < list.Count; i++)
        {
            roll -= ws[i];
            if (roll < 0) return list[i];
        }
        return list[^1];
    }

    public static double LeanWeight(CatalogueItem item, string pref)
    {
        if (pref == "any" || item.Lean == "any") return 1;
        var want = pref == "feminine" ? "fem" : "masc";
        return item.Lean == want ? 2 : 0.15;
    }

    public static double MoodWeight(CatalogueItem item, string? mood)
    {
        if (mood == null) return 1;
        if (item.Moods.Contains(mood)) return 3;
        if (item.Moods.Any(m => OPPOSES[mood].Contains(m))) return 0.3;
        return 1;
    }

    public static bool Suits(CatalogueItem item, string occasion) => item.Occasions == null || item.Occasions.Contains(occasion);

    /// <summary>Slots only ever filled by choice: a figure made up at random wears nothing there.</summary>
    static readonly HashSet<string> CHOSEN = new() { "hat" };

    public static List<CatalogueItem> Candidates(Catalogue cat, string slot, bool liveOnly) =>
        cat.SlotItems(slot).Where(item => !item.None && (item.Weight ?? 1) > 0 && (!liveOnly || (item.Live && !CHOSEN.Contains(slot)))).ToList();

    public sealed class DrawContext
    {
        public PersonLook Person = null!;
        public string Occasion = "";
        public string? Mood;
        public bool LiveOnly;
        public double? Anchor;
        public bool Strict;

        public DrawContext With(bool strict) => new() { Person = Person, Occasion = Occasion, Mood = Mood, LiveOnly = LiveOnly, Anchor = Anchor, Strict = strict };
    }

    public static CatalogueItem? DrawItem(Catalogue cat, string slot, DrawContext ctx, Func<double> next)
    {
        var all = Candidates(cat, slot, ctx.LiveOnly);
        var tpl = OCCASION_TEMPLATE[ctx.Occasion];
        bool InRange(CatalogueItem i) => i.Formality >= tpl.Lo && i.Formality <= tpl.Hi;
        bool NearAnchor(CatalogueItem i) => ctx.Anchor == null || Math.Abs(i.Formality - ctx.Anchor.Value) <= 1;
        var tiers = new List<List<CatalogueItem>>
        {
            all.Where(i => Suits(i, ctx.Occasion) && InRange(i) && NearAnchor(i)).ToList(),
            all.Where(i => Suits(i, ctx.Occasion) && InRange(i)).ToList(),
        };
        if (!ctx.Strict)
        {
            tiers.Add(all.Where(i => Suits(i, ctx.Occasion)).ToList());
            tiers.Add(all);
        }
        var pool = tiers.FirstOrDefault(t => t.Count > 0) ?? new List<CatalogueItem>();
        return Weighted(next, pool, i => (i.Weight ?? 1) * LeanWeight(i, ctx.Person.WearPref) * MoodWeight(i, ctx.Mood));
    }

    public sealed class Palette
    {
        public LookColour.Scheme Scheme = null!;
        public string? Metal;
        public bool PopUsed;
        public bool Soft;
    }

    public static Palette DrawPalette(Catalogue cat, Func<double> next, string occasion)
    {
        var scheme = LookColour.DrawScheme(next);
        var metal = Chance(next, 0.85) ? OneOf(next, cat.Sets["metal"]).Hex : null;
        return new Palette { Scheme = scheme, Metal = metal, PopUsed = false, Soft = occasion == "sleep" };
    }

    sealed class Hex { public string Value = ""; }

    static string DrawColour(IReadOnlyList<string> list, Palette pal, Func<double> next)
    {
        var boxed = list.Select(h => new Hex { Value = h }).ToList();
        var hex = Weighted(next, boxed, h =>
        {
            var score = LookColour.ScoreSwatch(h.Value, pal.Scheme);
            var w = score * score;
            if (pal.Scheme.Harmony == "neutral-pop" && pal.PopUsed && !LookColour.IsNeutral(h.Value)) w *= 0.05;
            return w;
        })?.Value ?? list[0];
        if (!LookColour.IsNeutral(hex)) pal.PopUsed = true;
        return hex;
    }

    public static Pick DressItem(Catalogue cat, CatalogueItem item, Palette pal, Func<double> next, bool liveOnly)
    {
        var pick = new Pick { Id = item.Id };
        if (item.Channels.Count > 0)
        {
            var c = new OrderedMap<string>();
            foreach (var ch in item.Channels)
            {
                if (ch.Id == "metal")
                {
                    c["metal"] = pal.Metal ?? OneOf(next, cat.Sets["metal"]).Hex;
                    continue;
                }
                if (ch.Id == "accent" && Chance(next, 0.5))
                {
                    c["accent"] = ch.Default;
                    continue;
                }
                var soft = pal.Soft && ch.Id == "primary" && ch.SwatchSet != null && ch.SwatchSet.StartsWith("cloth", StringComparison.Ordinal);
                var list = soft ? cat.ChannelSwatches("knit", null) : cat.ChannelSwatches(ch.SwatchSet, ch.SwatchList);
                c[ch.Id] = list.Count > 0 ? DrawColour(list, pal, next) : ch.Default;
            }
            pick.C = c;
        }
        foreach (var axis in item.Variants ?? new List<VariantAxis>())
        {
            var options = axis.Options.Where(o => !liveOnly || o.Live).ToList();
            if (options.Count < 2) continue;
            var stay = axis.Id == "print" ? 0.65 : axis.Id == "under" ? 0.35 : 0.7;
            if (Chance(next, stay)) continue;
            var others = options.Where(o => o.Id != axis.Default).ToList();
            var choice = OneOf(next, others);
            if (choice != null) (pick.V ??= new OrderedMap<string>())[axis.Id] = choice.Id;
        }
        return pick;
    }

    public static OrderedMap<Pick> DrawGarments(PersonLook person, string occasion, Catalogue cat, Func<double> next, string mood, bool liveOnly, Palette pal)
    {
        var tpl = OCCASION_TEMPLATE[occasion];
        var ctx = new DrawContext { Person = person, Occasion = occasion, Mood = mood, LiveOnly = liveOnly };
        var wear = new OrderedMap<Pick>();
        var fullChance = tpl.Maybe.FirstOrDefault(m => m.Slot == "full").P;
        CatalogueItem? full = null;
        if (fullChance > 0 && Chance(next, fullChance))
        {
            var fulls = Candidates(cat, "full", liveOnly).Where(i => Suits(i, occasion)).ToList();
            var best = Math.Max(0, fulls.Count > 0 ? fulls.Max(i => LeanWeight(i, person.WearPref)) : double.NegativeInfinity);
            if (fulls.Count > 0 && Chance(next, Math.Min(1, best))) full = DrawItem(cat, "full", ctx, next);
        }
        if (full != null)
        {
            wear["full"] = DressItem(cat, full, pal, next, liveOnly);
            ctx.Anchor = full.Formality;
        }
        else
        {
            var top = DrawItem(cat, "top", ctx, next);
            if (top != null)
            {
                wear["top"] = DressItem(cat, top, pal, next, liveOnly);
                ctx.Anchor = top.Formality;
            }
            var bottom = DrawItem(cat, "bottom", ctx, next);
            if (bottom != null) wear["bottom"] = DressItem(cat, bottom, pal, next, liveOnly);
        }
        var shoes = DrawItem(cat, "shoes", ctx, next);
        if (shoes != null) wear["shoes"] = DressItem(cat, shoes, pal, next, liveOnly);
        foreach (var slot in new[] { "socks", "tights" })
        {
            var pool = Candidates(cat, slot, liveOnly).Where(i => Suits(i, occasion)).ToList();
            if (pool.Count > 0 && wear.Get("shoes")?.Id != "shoe.bare" && Chance(next, slot == "socks" ? 0.3 : 0.15))
            {
                var it = DrawItem(cat, slot, ctx.With(true), next);
                if (it != null) wear[slot] = DressItem(cat, it, pal, next, liveOnly);
            }
        }
        if (liveOnly && cat == LookData.CATALOGUE && occasion is "everyday" or "party" or "sleep")
            OneOf(next, PlayWardrobe.Collection).Colour(wear, occasion);
        return wear;
    }

    static readonly Dictionary<string, string> PAIRS = new() { ["earL"] = "earR", ["wristL"] = "wristR", ["ringL"] = "ringR" };

    public static OrderedMap<Pick> DrawAccessories(PersonLook person, string occasion, Catalogue cat, Func<double> next, string mood, bool liveOnly, Palette pal, double? anchor)
    {
        var tpl = OCCASION_TEMPLATE[occasion];
        var ctx = new DrawContext { Person = person, Occasion = occasion, Mood = mood, LiveOnly = liveOnly, Anchor = anchor, Strict = true };
        var acc = new OrderedMap<Pick>();
        var budget = Math.Min(3, ACCESSORY_BUDGET[mood]);
        foreach (var (slot, p) in tpl.Maybe)
        {
            if (slot == "full" || budget <= 0) continue;
            var pool = Candidates(cat, slot, liveOnly).Where(i => Suits(i, occasion)).ToList();
            if (pool.Count == 0 || !Chance(next, p)) continue;
            var it = DrawItem(cat, slot, ctx, next);
            if (it == null) continue;
            var pick = DressItem(cat, it, pal, next, liveOnly);
            acc[slot] = pick;
            budget--;
            if (PAIRS.TryGetValue(slot, out var other))
            {
                cat.ById.TryGetValue($"{it.Id}.r", out var twin);
                var matched = slot == "earL" || Chance(next, 0.85);
                if (twin != null && twin.Slot == other && (!liveOnly || twin.Live) && matched) acc[other] = new Pick { Id = twin.Id, C = pick.C, V = pick.V };
            }
        }
        return acc;
    }

    public static string OutfitMood(string occasion, Func<double> next, string? personMood = null)
    {
        var moods = OCCASION_TEMPLATE[occasion].Moods;
        if (personMood != null && moods.Contains(personMood) && Chance(next, 0.5)) return personMood;
        return OneOf(next, moods);
    }

    public static Outfit MakeOutfit(PersonLook person, string occasion, Catalogue cat, Func<double> next, string id, string? mood = null, bool liveOnly = true)
    {
        var chosen = mood ?? OutfitMood(occasion, next);
        var pal = DrawPalette(cat, next, occasion);
        var wear = DrawGarments(person, occasion, cat, next, chosen, liveOnly, pal);
        var anchorId = (wear.Get("full") ?? wear.Get("top"))?.Id ?? "";
        double? anchor = cat.ById.TryGetValue(anchorId, out var anchorItem) ? anchorItem.Formality : null;
        var acc = DrawAccessories(person, occasion, cat, next, chosen, liveOnly, pal, anchor);
        return new Outfit { Id = id, Wear = wear, Acc = acc };
    }

    public static Outfit DefaultOutfit(PersonLook person, string occasion, Catalogue cat, Func<double> next, string id, string? mood = null) =>
        MakeOutfit(person, occasion, cat, next, id, mood);

    public static OrderedMap<List<Outfit>> DefaultOutfits(PersonLook person, Catalogue cat, Func<double> next, IReadOnlyDictionary<string, List<Outfit>>? keep = null)
    {
        var output = new OrderedMap<List<Outfit>>();
        foreach (var occasion in LookSlots.OCCASIONS)
        {
            List<Outfit>? kept = null;
            keep?.TryGetValue(occasion, out kept);
            output[occasion] = kept != null && kept.Count > 0 ? kept.Take(LookSlots.MAX_OUTFITS).ToList() : new List<Outfit> { DefaultOutfit(person, occasion, cat, next, $"{occasion}-1") };
        }
        return output;
    }
}
