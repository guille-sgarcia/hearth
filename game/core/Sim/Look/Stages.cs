using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// stages.ts: which part of the figure a render key changes, so a change can be judged cheap or costly.
/// Stages: "shape" | "head" | "hair" | "cut" | "feet" | "colour" | "jewel" | "facePaint" | "skinPaint" | "eyes".
/// </summary>
public static class Stages
{
    /// <summary>Most expensive first.</summary>
    public static readonly string[] STAGE_ORDER = { "shape", "head", "hair", "cut", "feet", "skinPaint", "facePaint", "eyes", "jewel", "colour" };

    /// <summary>Every render key's stage (generated from the TypeScript table).</summary>
    public static OrderedMap<string> KEY_STAGE => LookData.KEY_STAGE;

    public static IReadOnlySet<string> KeysAt(params string[] stages)
    {
        var want = new HashSet<string>(stages);
        return new HashSet<string>(LookData.DEFAULT_RENDER.Keys.Where((key) => want.Contains(KEY_STAGE[key])));
    }

    /// <summary>The most expensive stage among the changed keys (null = no change).</summary>
    public static string? ChangeStage(IReadOnlyDictionary<string, object> a, IReadOnlyDictionary<string, object> b)
    {
        string? best = null;
        var bestRank = int.MaxValue;
        foreach (var key in LookData.DEFAULT_RENDER.Keys)
        {
            a.TryGetValue(key, out var x);
            b.TryGetValue(key, out var y);
            if (Equals(x, y)) continue;
            var stage = KEY_STAGE[key];
            var rank = Array.IndexOf(STAGE_ORDER, stage);
            if (rank < bestRank)
            {
                best = stage;
                bestRank = rank;
                if (rank == 0) break;
            }
        }
        return best;
    }

    /// <summary>Stages cheap enough for hover previews and live swatch scrubbing.</summary>
    public static readonly IReadOnlySet<string> PREVIEWABLE = new HashSet<string> { "colour", "jewel", "facePaint", "skinPaint", "eyes" };
}

/// <summary>genetics.ts: a possible child of two people.</summary>
public static class Genetics
{
    static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));

    public static LookV2 ChildOf(PersonLook a, PersonLook b, Catalogue cat, Func<double> next, string? frame = null)
    {
        var f = frame ?? (next() < 0.5 ? "feminine" : "masculine");
        var person = LookDefaults.DefaultPerson(f);
        var shape = person.Shape.Clone((v) => v);
        foreach (var key in ShapeKeys.SHAPE_KEYS)
        {
            var t = next();
            var @base = a.Shape.Get(key) * t + b.Shape.Get(key) * (1 - t);
            var spread = (ShapeKeys.SHAPE_DEF.TryGetValue(key, out var def) ? def.Spread : 0.08) * 0.5;
            shape[key] = ShapeKeys.UNIPOLAR.Contains(key) ? Clamp(@base, 0, 1) : Clamp(@base + LookRandom.Gauss(next) * spread, 0.05, 0.95);
        }
        person.Shape = shape;
        person.Skin = new SkinTone { Tone = LookColour.Mix(a.Skin.Tone, b.Skin.Tone, 0.25 + next() * 0.5), Shade = 0.5 };
        person.Eyes = new Eyes { Iris = LookDefaults.OneOf(next, new[] { a.Eyes.Iris, b.Eyes.Iris }) };
        var hairFrom = LookDefaults.Chance(next, 0.5) ? a : b;
        person.HairColor = new HairColor { Base = hairFrom.HairColor.Base };
        var style = LookDefaults.OneOf(next, new[] { a.Hair, b.Hair });
        if (cat.ById.TryGetValue(style.Id, out var item) && item.Slot == "hair") person.Hair = new Pick { Id = style.Id };
        return new LookV2 { V = 2, Person = person, Outfits = LookDefaults.DefaultOutfits(person, cat, next), Rotate = "random" };
    }
}

/// <summary>filter.ts ItemQuery.</summary>
public sealed class ItemQuery
{
    public string Slot = "";
    public string? Occasion;
    /// <summary>Ignores the occasion.</summary>
    public bool Everything;
    public string? Lean;
    public IReadOnlyList<string>? Moods;
    public IReadOnlyList<string>? Facets;
    public string? Family;
    public string? Text;
    public bool LiveOnly;
}

/// <summary>
/// filter.ts: item search and filters for the creator drawers. Groups combine with AND; values
/// inside a group combine with OR. Text matches label, extra words and facets, ignoring case and
/// diacritics, by word prefix. The "none" tile is always kept and always first.
/// </summary>
public static class LookFilter
{
    public static readonly string[] FACETS = { "short", "medium", "long", "straight", "wavy", "curly", "coily", "tied", "hatSafe", "plain", "pattern", "warm", "cool" };
    public static readonly string[] LEANS = { "fem", "masc", "any" };
    public static readonly string[] FAMILIES = { "red", "orange", "yellow", "green", "teal", "blue", "purple", "pink", "brown", "neutral", "dark", "light" };
    public static readonly string[] MOODS = { "casual", "smart", "sporty", "cosy", "bold", "classic", "boho", "utility", "romantic", "minimal" };

    /// <summary>Lower case, no diacritics.</summary>
    public static string Fold(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (ch >= '̀' && ch <= 'ͯ') continue;
            sb.Append(ch);
        }
        return sb.ToString().ToLowerInvariant();
    }

    static List<string> Words(string text)
    {
        var folded = Fold(text);
        var output = new List<string>();
        var sb = new StringBuilder();
        foreach (var ch in folded)
        {
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
            else if (sb.Length > 0)
            {
                output.Add(sb.ToString());
                sb.Clear();
            }
        }
        if (sb.Length > 0) output.Add(sb.ToString());
        return output;
    }

    static List<string> ItemWords(CatalogueItem item)
    {
        var facetWords = (item.Facets ?? new List<string>()).SelectMany((f) => f == "hatSafe" ? new[] { "hat", "safe", "hatsafe" } : new[] { f });
        return Words(item.Label).Concat((item.Words ?? new List<string>()).SelectMany(Words)).Concat(facetWords).ToList();
    }

    static bool TextMatch(CatalogueItem item, string? text)
    {
        var want = Words(text ?? "");
        if (want.Count == 0) return true;
        var have = ItemWords(item);
        return want.All((w) => have.Any((h) => h.StartsWith(w, StringComparison.Ordinal)));
    }

    static bool FamilyMatch(CatalogueItem item, string? family) =>
        family == null || item.Channels.Any((c) => c.Id != "metal" && LookColour.FamilyOf(c.Default) == family);

    static bool OccasionMatch(CatalogueItem item, ItemQuery q) =>
        q.Everything || q.Occasion == null || item.Occasions == null || item.Occasions.Contains(q.Occasion);

    static bool LeanMatch(CatalogueItem item, string? lean) => lean == null || lean == "any" || item.Lean == "any" || item.Lean == lean;

    static bool Matches(CatalogueItem item, ItemQuery q, string? skip = null)
    {
        if (item.Slot != q.Slot) return false;
        if (q.LiveOnly && !item.Live) return false;
        if (item.None) return true;
        if (!OccasionMatch(item, q)) return false;
        if (skip != "lean" && !LeanMatch(item, q.Lean)) return false;
        if (skip != "moods" && q.Moods is { Count: > 0 } && !q.Moods.Any((m) => item.Moods.Contains(m))) return false;
        if (skip != "facets" && q.Facets is { Count: > 0 } && !q.Facets.Any((f) => item.Facets?.Contains(f) == true)) return false;
        if (skip != "family" && !FamilyMatch(item, q.Family)) return false;
        if (skip != "text" && !TextMatch(item, q.Text)) return false;
        return true;
    }

    static double? Centre(string? occasion)
    {
        if (occasion == null) return null;
        var t = LookDefaults.OCCASION_TEMPLATE[occasion];
        return (t.Lo + t.Hi) / 2;
    }

    /// <summary>None first; then items for the current occasion; then closeness of formality; then label.</summary>
    public static List<CatalogueItem> FilterItems(Catalogue cat, ItemQuery q)
    {
        var list = cat.SlotItems(q.Slot).Where((item) => Matches(item, q)).ToList();
        var mid = Centre(q.Occasion);
        int Suits(CatalogueItem i) => q.Occasion == null || i.Occasions == null || i.Occasions.Contains(q.Occasion) ? 0 : 1;
        JsMath.StableSort(list, (a, b) =>
        {
            if (a.None != b.None) return a.None ? -1 : 1;
            var s = Suits(a) - Suits(b);
            if (s != 0) return s;
            if (mid != null)
            {
                var d = Math.Abs(a.Formality - mid.Value) - Math.Abs(b.Formality - mid.Value);
                if (d != 0) return d;
            }
            return JsMath.LocaleCompare(a.Label, b.Label);
        });
        return list;
    }

    /// <summary>For each value of each group, how many items would show if that value were the group's only choice.</summary>
    public static OrderedMap<double> FacetCounts(Catalogue cat, ItemQuery q)
    {
        var items = cat.SlotItems(q.Slot).Where((i) => !i.None).ToList();
        var output = new OrderedMap<double>();
        double Count(string skip, Func<CatalogueItem, bool> test) => items.Count((i) => Matches(i, q, skip) && test(i));
        foreach (var f in FACETS) output[$"facet:{f}"] = Count("facets", (i) => i.Facets?.Contains(f) == true);
        foreach (var m in MOODS) output[$"mood:{m}"] = Count("moods", (i) => i.Moods.Contains(m));
        foreach (var l in LEANS) output[$"lean:{l}"] = Count("lean", (i) => LeanMatch(i, l));
        foreach (var fam in FAMILIES) output[$"family:{fam}"] = Count("family", (i) => FamilyMatch(i, fam));
        output["total"] = items.Count((i) => Matches(i, q));
        return output;
    }
}

public sealed record DecodedTattoo(string Zone, string Design, string Ink, double Amount, double Scale, double Turn, bool Mirror);

public sealed record DecodedMark(string Slot, string Style, string Colour, double Amount);

/// <summary>encode.ts decoders (the encoders are LookProject.EncodeTattoos and EncodeMarks).</summary>
public static class LookEncode
{
    public static string EncodeTattoos(OrderedMap<Tattoo> t, Catalogue cat) => LookProject.EncodeTattoos(t, cat);

    public static string EncodeMarks(OrderedMap<Layer> d, Catalogue cat) => LookProject.EncodeMarks(d, cat);

    static double Number(string? text) =>
        text == null ? double.NaN : text.Trim().Length == 0 ? 0 : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

    public static List<DecodedTattoo> DecodeTattoos(string s)
    {
        var output = new List<DecodedTattoo>();
        if (string.IsNullOrEmpty(s)) return output;
        foreach (var part in s.Split(';'))
        {
            var eq = part.Split('=');
            if (!LookSlots.TATTOO_ZONES.Contains(eq[0]) || eq.Length < 2) continue;
            var f = eq[1].Split(',');
            string? At(int i) => i < f.Length ? f[i] : null;
            output.Add(new DecodedTattoo(eq[0], f[0], At(1) ?? "", Number(At(2)), Number(At(3)), Number(At(4)), At(5) == "1"));
        }
        return output;
    }

    public static List<DecodedMark> DecodeMarks(string s)
    {
        var output = new List<DecodedMark>();
        if (string.IsNullOrEmpty(s)) return output;
        foreach (var part in s.Split(';'))
        {
            var eq = part.Split('=');
            if (eq[0] == "freckles" || !LookSlots.DETAIL_SLOTS.Contains(eq[0]) || eq.Length < 2) continue;
            var f = eq[1].Split(',');
            output.Add(new DecodedMark(eq[0], f[0], f.Length > 1 ? f[1] : "", Number(f.Length > 2 ? f[2] : null)));
        }
        return output;
    }
}
