using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>edit.ts SlotAddress: a slot, on the person or in one outfit (Scope null = "person").</summary>
public sealed record SlotAddress(string Slot, Wearing? Scope)
{
    public bool OnPerson => Scope == null;
}

/// <summary>edit.ts LookEdit: one record per edit kind (`k`).</summary>
public abstract record LookEdit
{
    public sealed record Shape(string Key, double Value) : LookEdit;
    /// <summary>Reset: null, "body", "face" or a shape group.</summary>
    public sealed record Shapes(OrderedMap<double> Patch, string? Reset = null) : LookEdit;
    /// <summary>Touched: "occasion:&lt;o&gt;", "outfits.&lt;o&gt;" or any "outfits.&lt;o&gt;.…" path keeps that occasion's outfits.</summary>
    public sealed record Frame(string Value, IReadOnlySet<string> Touched) : LookEdit;
    public sealed record WearPref(string Pref) : LookEdit;
    public sealed record Skin(string? Tone = null, double? Shade = null) : LookEdit;
    /// <summary>ClearIrisR stands for `irisR: null`.</summary>
    public sealed record Eyes(string? Iris = null, string? IrisR = null, bool ClearIrisR = false) : LookEdit;
    /// <summary>Scope null = the person; a null pick clears an outfit override.</summary>
    public sealed record Hair(Wearing? Scope, Pick? Pick) : LookEdit;
    public sealed record HairColor(string? Base = null, string? Tips = null, bool ClearTips = false) : LookEdit;
    public sealed record Brows(Pick? Pick = null, bool? Follow = null) : LookEdit;
    /// <summary>`{ k: "facialHair", pick: (Pick &amp; { follow }) | null }`; Follow false only when the pick says so.</summary>
    public sealed record FacialHair(Pick? Pick, bool Follow = true) : LookEdit;
    public sealed record Makeup(Wearing? Scope, string Layer, Look.Layer? Value) : LookEdit;
    public sealed record Detail(string Slot, Look.Layer? Value) : LookEdit;
    public sealed record TattooAt(string Zone, Tattoo? Value) : LookEdit;
    public sealed record Piercing(string Slot, Pick? Pick) : LookEdit;
    public sealed record Wear(Wearing At, string Slot, Pick? Pick, IReadOnlyDictionary<string, Pick>? Remembered = null) : LookEdit;
    public sealed record Acc(Wearing At, string Slot, Pick? Pick, bool Everywhere = false) : LookEdit;
    public sealed record Colour(SlotAddress At, string Channel, string Hex) : LookEdit;
    public sealed record Variant(SlotAddress At, string Axis, string Option) : LookEdit;
    public sealed record Amount(SlotAddress At, double Value) : LookEdit;
    /// <summary>From "copy" or "default".</summary>
    public sealed record OutfitAdd(string Occasion, string From, Func<double> Next, string? Source = null) : LookEdit;
    public sealed record OutfitRemove(string Occasion, string Id) : LookEdit;
    public sealed record OutfitMove(string Occasion, string Id, double To) : LookEdit;
    public sealed record OutfitRename(string Occasion, string Id, string Name) : LookEdit;
    /// <summary>The outfit's id is ignored; Replace names the outfit to overwrite (else a new one is added).</summary>
    public sealed record OutfitPut(string Occasion, OutfitPart Outfit, string? ReplaceId = null) : LookEdit;
    /// <summary>Where null = "all".</summary>
    public sealed record Styled(StyledLook Value, Wearing? Where) : LookEdit;
    public sealed record Replace(LookV2 Look) : LookEdit;
}

/// <summary>
/// edit.ts: immutable look edits with structural sharing. An edit returns a new LookV2 that shares
/// every untouched branch with the old one, or the very same object when the edit changes nothing
/// or is refused. Inputs are never written.
/// </summary>
public static class LookEdits
{
    static double Clamp01(double v) => double.IsFinite(v) ? Math.Min(1, Math.Max(0, v)) : 0;

    static readonly HashSet<string> GARMENTS = new(LookSlots.GARMENT_SLOTS);
    static readonly HashSet<string> ACCESSORIES = new(LookSlots.ACCESSORY_SLOTS);
    static readonly HashSet<string> PIERCINGS = new(LookSlots.PIERCING_SLOTS);
    static readonly HashSet<string> MAKEUP = new(LookSlots.MAKEUP_LAYERS);
    static readonly HashSet<string> DETAILS = new(LookSlots.DETAIL_SLOTS);

    static T Copy<T>(T value) where T : JsObject => (T)value.ShallowCopy();

    static OrderedMap<T> CopyMap<T>(OrderedMap<T> map) => map.Clone((v) => v);

    static LookV2 PersonWith(LookV2 look, Action<PersonLook> patch)
    {
        var next = Copy(look);
        next.Person = Copy(look.Person);
        patch(next.Person);
        return next;
    }

    static bool IsOccasion(string? value) => value != null && LookSlots.OCCASIONS.Contains(value);

    /// <summary>Replace one outfit (by address). `fn` returning the same outfit means no change.</summary>
    static LookV2 MapOutfit(LookV2 look, Wearing? at, Func<Outfit, Outfit> fn)
    {
        if (at == null || !IsOccasion(at.Occasion)) return look;
        var list = look.Outfits[at.Occasion];
        var i = list.FindIndex((o) => o.Id == at.Outfit);
        if (i < 0) return look;
        var next = fn(list[i]);
        if (ReferenceEquals(next, list[i])) return look;
        var copy = list.ToList();
        copy[i] = next;
        return SetList(look, at.Occasion, copy);
    }

    static LookV2 SetList(LookV2 look, string occasion, List<Outfit> list)
    {
        var next = Copy(look);
        next.Outfits = CopyMap(look.Outfits);
        next.Outfits[occasion] = list;
        return next;
    }

    /// <summary>A valid item for `slot`, or null.</summary>
    static CatalogueItem? ItemIn(Catalogue cat, Pick? pick, string slot)
    {
        if (pick == null) return null;
        var item = LookProject.ItemOf(cat, pick.Id);
        return item != null && item.Slot == slot ? item : null;
    }

    static string FreshId(List<Outfit> list, string occasion)
    {
        var used = new HashSet<string>(list.Select((o) => o.Id));
        var n = 1;
        while (used.Contains($"{occasion}-{n}")) n += 1;
        return $"{occasion}-{n}";
    }

    static Func<double> Seeded(string text)
    {
        var s = 2166136261u;
        foreach (var ch in text) s = unchecked((s ^ ch) * 16777619u);
        return () =>
        {
            s = unchecked(s * 1664525u + 1013904223u);
            return s / 4294967296.0;
        };
    }

    /// <summary>The catalogue's default outfit for an occasion, else the v1-piece fallback.</summary>
    static Outfit DefaultFor(PersonLook p, string occasion, Catalogue cat, Func<double> next, string id, Outfit? everyday)
    {
        try
        {
            var made = LookDefaults.DefaultOutfit(p, occasion, cat, next, id);
            if (made.Wear.Get("shoes") != null)
            {
                made.Id = id;
                return made;
            }
        }
        catch (Exception)
        {
            // fall through to the fallback, as the TypeScript does
        }
        return LookMigrate.FallbackOutfit(p, occasion, cat, next, id, everyday);
    }

    /// <summary>Separates to put back when a full piece comes off: remembered, else the person's plain default.</summary>
    static (Pick Top, Pick Bottom) Separates(LookV2 look, Catalogue cat, IReadOnlyDictionary<string, Pick>? remembered)
    {
        var plain = LookMigrate.PlainLook(look.Person.Frame, cat).Outfits["everyday"][0].Wear;
        Pick? Mem(string slot) => remembered != null && remembered.TryGetValue(slot, out var p) ? p : null;
        var top = ItemIn(cat, Mem("top"), "top") != null ? Mem("top")! : plain["top"];
        var bottom = ItemIn(cat, Mem("bottom"), "bottom") != null ? Mem("bottom")! : plain["bottom"];
        return (JsJson.CloneExact(top), JsJson.CloneExact(bottom));
    }

    // ── garment and accessory rules ──

    static Outfit WearEdit(LookV2 look, Outfit o, string slot, Pick? pick, Catalogue cat, IReadOnlyDictionary<string, Pick>? remembered)
    {
        CatalogueItem? item = null;
        if (pick != null)
        {
            item = ItemIn(cat, pick, slot);
            if (item == null) return o;
            if (item.None) pick = null;
        }
        var wear = CopyMap(o.Wear);
        if (pick == null)
        {
            if (wear.Get(slot) == null) return o;
            if (slot == "shoes") return o;
            if ((slot == "top" || slot == "bottom") && wear.Get("full") == null) return o;
            wear.Remove(slot);
            if (slot == "full")
            {
                var (top, bottom) = Separates(look, cat, remembered);
                wear["top"] = top;
                wear["bottom"] = bottom;
            }
            var off = Copy(o);
            off.Wear = wear;
            return off;
        }
        wear[slot] = JsJson.CloneExact(pick);
        if (slot == "full")
        {
            wear.Remove("top");
            wear.Remove("bottom");
        }
        else if ((slot == "top" || slot == "bottom") && wear.Get("full") != null)
        {
            wear.Remove("full");
            var other = slot == "top" ? "bottom" : "top";
            if (wear.Get(other) == null)
            {
                var s = Separates(look, cat, remembered);
                wear[other] = other == "top" ? s.Top : s.Bottom;
            }
        }
        var acc = CopyMap(o.Acc);
        var accChanged = false;
        foreach (var clear in item!.Clears ?? new List<string>())
        {
            if (clear == slot) continue;
            if (GARMENTS.Contains(clear))
            {
                if (clear == "shoes") continue;
                if ((clear == "top" || clear == "bottom") && wear.Get("full") == null) continue;
                wear.Remove(clear);
                if (clear == "full" && !(wear.Get("top") != null && wear.Get("bottom") != null))
                {
                    var s = Separates(look, cat, remembered);
                    var top = wear.Get("top") ?? s.Top;
                    var bottom = wear.Get("bottom") ?? s.Bottom;
                    wear["top"] = top;
                    wear["bottom"] = bottom;
                }
            }
            else if (ACCESSORIES.Contains(clear) && acc.Get(clear) != null)
            {
                acc.Remove(clear);
                accChanged = true;
            }
        }
        var next = Copy(o);
        next.Wear = wear;
        if (accChanged) next.Acc = acc;
        return next;
    }

    static Outfit AccEdit(Outfit o, string slot, Pick? pick)
    {
        var next = Copy(o);
        if (pick == null)
        {
            if (o.Acc.Get(slot) == null) return o;
            next.Acc = CopyMap(o.Acc);
            next.Acc.Remove(slot);
            return next;
        }
        next.Acc = CopyMap(o.Acc);
        next.Acc[slot] = JsJson.CloneExact(pick);
        return next;
    }

    // ── addressed picks (colour, variant, amount) ──

    static LookV2 AtAddress(LookV2 look, SlotAddress at, Catalogue cat, Func<Pick, CatalogueItem, Pick?> fn)
    {
        var slot = at.Slot;
        var p = look.Person;
        T? Apply<T>(T? pick) where T : Pick
        {
            if (pick == null) return null;
            var item = ItemIn(cat, pick, slot);
            if (item == null) return null;
            return fn(pick, item) as T;
        }
        if (GARMENTS.Contains(slot) || ACCESSORIES.Contains(slot))
        {
            if (at.OnPerson) return look;
            return MapOutfit(look, at.Scope, (o) =>
            {
                var garment = GARMENTS.Contains(slot);
                var map = garment ? o.Wear : o.Acc;
                var next = Apply(map.Get(slot));
                if (next == null) return o;
                var copy = Copy(o);
                var m = CopyMap(map);
                m[slot] = next;
                if (garment) copy.Wear = m;
                else copy.Acc = m;
                return copy;
            });
        }
        if (PIERCINGS.Contains(slot))
        {
            var next = Apply(p.Piercings.Get(slot));
            return next == null ? look : PersonWith(look, (q) => { q.Piercings = CopyMap(p.Piercings); q.Piercings[slot] = next; });
        }
        if (DETAILS.Contains(slot))
        {
            var next = Apply(p.Details.Get(slot));
            return next == null ? look : PersonWith(look, (q) => { q.Details = CopyMap(p.Details); q.Details[slot] = next; });
        }
        if (slot == "brows")
        {
            var next = Apply(p.Brows);
            return next == null ? look : PersonWith(look, (q) => q.Brows = next);
        }
        if (slot == "facialHair")
        {
            var next = Apply(p.FacialHair);
            return next == null ? look : PersonWith(look, (q) => q.FacialHair = next);
        }
        if (slot == "hair")
        {
            if (at.OnPerson)
            {
                var next = Apply(p.Hair);
                return next == null ? look : PersonWith(look, (q) => q.Hair = next);
            }
            return MapOutfit(look, at.Scope, (o) =>
            {
                var next = Apply(o.Hair ?? p.Hair);
                if (next == null) return o;
                var copy = Copy(o);
                if (copy.Hair == null) JsJson.NoteKey(copy, "hair");
                copy.Hair = next;
                return copy;
            });
        }
        if (MAKEUP.Contains(slot))
        {
            if (at.OnPerson)
            {
                var next = Apply(p.Makeup.Get(slot));
                return next == null ? look : PersonWith(look, (q) => { q.Makeup = CopyMap(p.Makeup); q.Makeup[slot] = next; });
            }
            return MapOutfit(look, at.Scope, (o) =>
            {
                var hasOwn = o.Makeup != null && o.Makeup.ContainsKey(slot);
                var next = Apply(hasOwn ? o.Makeup!.Get(slot) : p.Makeup.Get(slot));
                if (next == null) return o;
                var copy = Copy(o);
                if (copy.Makeup == null) JsJson.NoteKey(copy, "makeup");
                copy.Makeup = o.Makeup != null ? CopyMap(o.Makeup) : new OrderedMap<Layer?>();
                copy.Makeup[slot] = next;
                return copy;
            });
        }
        return look;
    }

    static T WithColour<T>(T pick, string channel, string hex) where T : Pick
    {
        var next = Copy(pick);
        if (next.C == null) JsJson.NoteKey(next, "c");
        next.C = pick.C != null ? CopyMap(pick.C) : new OrderedMap<string>();
        next.C[channel] = hex;
        return next;
    }

    // ── the edit ──

    /// <summary>Pure; enforces every invariant.</summary>
    public static LookV2 EditLook(LookV2 look, LookEdit e, Catalogue cat)
    {
        var p = look.Person;
        switch (e)
        {
            case LookEdit.Shape s:
            {
                if (!ShapeKeys.IsShapeKey(s.Key)) return look;
                var value = Clamp01(s.Value);
                if (p.Shape.TryGetValue(s.Key, out var was) && was == value) return look;
                return PersonWith(look, (q) => { q.Shape = CopyMap(p.Shape); q.Shape[s.Key] = value; });
            }
            case LookEdit.Shapes s:
            {
                var @base = s.Reset != null ? ResetScope(look, s.Reset) : look;
                var shape = CopyMap(@base.Person.Shape);
                foreach (var (key, value) in s.Patch)
                {
                    if (ShapeKeys.IsShapeKey(key)) shape[key] = Clamp01(value);
                }
                return PersonWith(@base, (q) => q.Shape = shape);
            }
            case LookEdit.Frame f:
            {
                if (f.Value != "feminine" && f.Value != "masculine") return look;
                if (p.Frame == f.Value) return look;
                var wearPref = p.WearPref == p.Frame ? f.Value : p.WearPref;
                var next = PersonWith(look, (q) => { q.Frame = f.Value; q.WearPref = wearPref; });
                bool Touched(string occasion) => f.Touched.Any((t) =>
                    t == $"occasion:{occasion}" || t == $"outfits.{occasion}" || t.StartsWith($"outfits.{occasion}.", StringComparison.Ordinal));
                var outfits = CopyMap(next.Outfits);
                foreach (var occasion in LookSlots.OCCASIONS)
                {
                    if (Touched(occasion)) continue;
                    var rng = Seeded($"{f.Value}:{occasion}");
                    outfits[occasion] = outfits[occasion].Select((o) =>
                    {
                        var made = DefaultFor(next.Person, occasion, cat, rng, o.Id, outfits["everyday"][0]);
                        if (string.IsNullOrEmpty(o.Name)) return made;
                        made.Name = o.Name;
                        JsJson.NoteKey(made, "name");
                        return made;
                    }).ToList();
                }
                next.Outfits = outfits;
                return next;
            }
            case LookEdit.WearPref w:
                if (w.Pref != "feminine" && w.Pref != "masculine" && w.Pref != "any") return look;
                return p.WearPref == w.Pref ? look : PersonWith(look, (q) => q.WearPref = w.Pref);
            case LookEdit.Skin s:
            {
                var skin = Copy(p.Skin);
                if (s.Tone != null && Appearances.IsColor(s.Tone)) skin.Tone = s.Tone;
                if (s.Shade != null) skin.Shade = Clamp01(s.Shade.Value);
                return skin.Tone == p.Skin.Tone && skin.Shade == p.Skin.Shade ? look : PersonWith(look, (q) => q.Skin = skin);
            }
            case LookEdit.Eyes s:
            {
                var eyes = Copy(p.Eyes);
                if (s.Iris != null && Appearances.IsColor(s.Iris)) eyes.Iris = s.Iris;
                if (s.ClearIrisR)
                {
                    eyes.IrisR = null;
                    JsJson.DeleteKey(eyes, "irisR");
                }
                else if (s.IrisR != null && Appearances.IsColor(s.IrisR))
                {
                    eyes.IrisR = s.IrisR;
                    JsJson.NoteKey(eyes, "irisR");
                }
                return PersonWith(look, (q) => q.Eyes = eyes);
            }
            case LookEdit.Hair h:
            {
                if (h.Scope == null)
                {
                    if (h.Pick == null || ItemIn(cat, h.Pick, "hair") == null) return look;
                    return PersonWith(look, (q) => q.Hair = JsJson.CloneExact(h.Pick));
                }
                if (h.Pick != null && ItemIn(cat, h.Pick, "hair") == null) return look;
                return MapOutfit(look, h.Scope, (o) =>
                {
                    var copy = Copy(o);
                    if (h.Pick == null)
                    {
                        if (o.Hair == null) return o;
                        copy.Hair = null;
                        JsJson.DeleteKey(copy, "hair");
                        return copy;
                    }
                    if (copy.Hair == null) JsJson.NoteKey(copy, "hair");
                    copy.Hair = JsJson.CloneExact(h.Pick);
                    return copy;
                });
            }
            case LookEdit.HairColor h:
            {
                var hairColor = Copy(p.HairColor);
                if (h.Base != null && Appearances.IsColor(h.Base)) hairColor.Base = h.Base;
                if (h.ClearTips)
                {
                    hairColor.Tips = null;
                    JsJson.DeleteKey(hairColor, "tips");
                }
                else if (h.Tips != null && Appearances.IsColor(h.Tips))
                {
                    hairColor.Tips = h.Tips;
                    JsJson.NoteKey(hairColor, "tips");
                }
                return PersonWith(look, (q) => q.HairColor = hairColor);
            }
            case LookEdit.Brows b:
            {
                if (b.Pick != null && ItemIn(cat, b.Pick, "brows") == null) return look;
                var src = b.Pick != null ? JsJson.CloneExact(b.Pick) : p.Brows;
                var brows = new FollowPick { Id = src.Id, C = src.C, V = src.V, Follow = b.Follow ?? p.Brows.Follow };
                return PersonWith(look, (q) => q.Brows = brows);
            }
            case LookEdit.FacialHair fh:
            {
                if (fh.Pick == null) return p.FacialHair != null ? PersonWith(look, (q) => q.FacialHair = null) : look;
                var item = ItemIn(cat, fh.Pick, "facialHair");
                if (item == null) return look;
                var src = JsJson.CloneExact(fh.Pick);
                return PersonWith(look, (q) => q.FacialHair = item.None ? null : new FollowPick { Id = src.Id, C = src.C, V = src.V, Follow = fh.Follow });
            }
            case LookEdit.Makeup m:
            {
                if (m.Value != null && ItemIn(cat, m.Value, m.Layer) == null) return look;
                Layer? value = null;
                if (m.Value != null)
                {
                    value = JsJson.CloneExact(m.Value);
                    value.Amount = Clamp01(m.Value.Amount);
                }
                if (m.Scope == null)
                {
                    var makeup = CopyMap(p.Makeup);
                    if (value != null) makeup[m.Layer] = value;
                    else makeup.Remove(m.Layer);
                    return PersonWith(look, (q) => q.Makeup = makeup);
                }
                return MapOutfit(look, m.Scope, (o) =>
                {
                    var copy = Copy(o);
                    if (copy.Makeup == null) JsJson.NoteKey(copy, "makeup");
                    copy.Makeup = o.Makeup != null ? CopyMap(o.Makeup) : new OrderedMap<Layer?>();
                    copy.Makeup[m.Layer] = value;
                    return copy;
                });
            }
            case LookEdit.Detail d:
            {
                var details = CopyMap(p.Details);
                if (d.Value != null)
                {
                    var item = ItemIn(cat, d.Value, d.Slot);
                    if (item == null) return look;
                    if (item.None) details.Remove(d.Slot);
                    else
                    {
                        var layer = JsJson.CloneExact(d.Value);
                        layer.Amount = Clamp01(d.Value.Amount);
                        details[d.Slot] = layer;
                    }
                }
                else details.Remove(d.Slot);
                return PersonWith(look, (q) => q.Details = details);
            }
            case LookEdit.TattooAt t:
            {
                var tattoos = CopyMap(p.Tattoos);
                if (t.Value != null)
                {
                    if (ItemIn(cat, t.Value, "tattoo") == null) return look;
                    if (tattoos.Get(t.Zone) == null && tattoos.Count >= LookSlots.MAX_TATTOOS) return look;
                    var tat = JsJson.CloneExact(t.Value);
                    tat.Amount = Clamp01(tat.Amount);
                    tat.Scale = double.IsFinite(tat.Scale) ? Math.Min(1.5, Math.Max(0.5, tat.Scale)) : 1;
                    tat.Turn = double.IsFinite(tat.Turn) ? Math.Min(1, Math.Max(-1, tat.Turn)) : 0;
                    tattoos[t.Zone] = tat;
                }
                else tattoos.Remove(t.Zone);
                return PersonWith(look, (q) => q.Tattoos = tattoos);
            }
            case LookEdit.Piercing pc:
            {
                var piercings = CopyMap(p.Piercings);
                if (pc.Pick != null)
                {
                    var item = ItemIn(cat, pc.Pick, pc.Slot);
                    if (item == null) return look;
                    if (item.None) piercings.Remove(pc.Slot);
                    else piercings[pc.Slot] = JsJson.CloneExact(pc.Pick);
                }
                else piercings.Remove(pc.Slot);
                return PersonWith(look, (q) => q.Piercings = piercings);
            }
            case LookEdit.Wear w:
                return MapOutfit(look, w.At, (o) => WearEdit(look, o, w.Slot, w.Pick, cat, w.Remembered));
            case LookEdit.Acc a:
            {
                var pick = a.Pick;
                if (pick != null)
                {
                    var item = ItemIn(cat, pick, a.Slot);
                    if (item == null) return look;
                    if (item.None) pick = null;
                }
                if (!a.Everywhere) return MapOutfit(look, a.At, (o) => AccEdit(o, a.Slot, pick));
                var next = Copy(look);
                next.Outfits = CopyMap(look.Outfits);
                foreach (var occasion in LookSlots.OCCASIONS) next.Outfits[occasion] = next.Outfits[occasion].Select((o) => AccEdit(o, a.Slot, pick)).ToList();
                return next;
            }
            case LookEdit.Colour c:
                if (!Appearances.IsColor(c.Hex)) return look;
                return AtAddress(look, c.At, cat, (pick, item) =>
                    item.Channels.Any((ch) => ch.Id == c.Channel) ? WithColour(pick, c.Channel, c.Hex) : null);
            case LookEdit.Variant v:
                return AtAddress(look, v.At, cat, (pick, item) =>
                {
                    var axis = item.Variants?.FirstOrDefault((a) => a.Id == v.Axis);
                    if (axis == null || !axis.Options.Any((o) => o.Id == v.Option)) return null;
                    var next = Copy(pick);
                    if (next.V == null) JsJson.NoteKey(next, "v");
                    next.V = pick.V != null ? CopyMap(pick.V) : new OrderedMap<string>();
                    next.V[v.Axis] = v.Option;
                    return next;
                });
            case LookEdit.Amount am:
                return AtAddress(look, am.At, cat, (pick, _) =>
                {
                    if (pick is not Layer layer) return null;
                    var next = Copy(layer);
                    next.Amount = Clamp01(am.Value);
                    return next;
                });
            case LookEdit.OutfitAdd add:
            {
                if (!IsOccasion(add.Occasion)) return look;
                var list = look.Outfits[add.Occasion];
                if (list.Count >= LookSlots.MAX_OUTFITS) return look;
                var id = FreshId(list, add.Occasion);
                Outfit made;
                if (add.From == "copy")
                {
                    var src = list.FirstOrDefault((o) => o.Id == add.Source) ?? list[0];
                    made = JsJson.CloneExact(src);
                    made.Id = id;
                    made.Name = null;
                    JsJson.DeleteKey(made, "name");
                }
                else made = DefaultFor(p, add.Occasion, cat, add.Next, id, look.Outfits["everyday"][0]);
                return SetList(look, add.Occasion, list.Append(made).ToList());
            }
            case LookEdit.OutfitRemove rm:
            {
                if (!IsOccasion(rm.Occasion)) return look;
                var list = look.Outfits[rm.Occasion];
                if (list.Count <= LookSlots.MIN_OUTFITS || !list.Any((o) => o.Id == rm.Id)) return look;
                return SetList(look, rm.Occasion, list.Where((o) => o.Id != rm.Id).ToList());
            }
            case LookEdit.OutfitMove mv:
            {
                if (!IsOccasion(mv.Occasion)) return look;
                var list = look.Outfits[mv.Occasion];
                var from = list.FindIndex((o) => o.Id == mv.Id);
                if (from < 0) return look;
                var to = (int)Math.Min(list.Count - 1, Math.Max(0, JsMath.Round(mv.To)));
                if (to == from) return look;
                var copy = list.ToList();
                var moved = copy[from];
                copy.RemoveAt(from);
                copy.Insert(to, moved);
                return SetList(look, mv.Occasion, copy);
            }
            case LookEdit.OutfitRename rn:
            {
                var name = rn.Name?.Trim() ?? "";
                if (name.Length > 40) name = name.Substring(0, 40);
                return MapOutfit(look, new Wearing { Occasion = rn.Occasion, Outfit = rn.Id }, (o) =>
                {
                    if ((o.Name ?? "") == name) return o;
                    var copy = Copy(o);
                    if (name.Length > 0)
                    {
                        copy.Name = name;
                        JsJson.NoteKey(copy, "name");
                    }
                    else
                    {
                        copy.Name = null;
                        JsJson.DeleteKey(copy, "name");
                    }
                    return copy;
                });
            }
            case LookEdit.OutfitPut put:
            {
                if (!IsOccasion(put.Occasion)) return look;
                var list = look.Outfits[put.Occasion];
                var i = put.ReplaceId == null ? -1 : list.FindIndex((o) => o.Id == put.ReplaceId);
                if (put.ReplaceId != null && i < 0) return look;
                if (i < 0 && list.Count >= LookSlots.MAX_OUTFITS) return look;
                var copy = list.ToList();
                if (i >= 0) copy[i] = put.Outfit.ToOutfit(list[i].Id);
                else copy.Add(put.Outfit.ToOutfit(FreshId(list, put.Occasion)));
                return Repaired(SetList(look, put.Occasion, copy), cat);
            }
            case LookEdit.Styled st:
            {
                var s = st.Value;
                var person = Copy(p);
                if (s.Hair != null) person.Hair = JsJson.CloneExact(s.Hair);
                if (s.HairColor != null) person.HairColor = JsJson.CloneExact(s.HairColor);
                if (s.HasFacialHair) person.FacialHair = s.FacialHair != null ? JsJson.CloneExact(s.FacialHair) : null;
                if (s.Makeup != null) person.Makeup = JsJson.CloneExact(s.Makeup);
                var outfits = CopyMap(look.Outfits);
                if (st.Where == null)
                {
                    foreach (var occasion in LookSlots.OCCASIONS)
                    {
                        var o = s.Outfits.Get(occasion);
                        if (o == null) continue;
                        var copy = outfits[occasion].ToList();
                        copy[0] = o.ToOutfit(copy[0].Id);
                        outfits[occasion] = copy;
                    }
                }
                else
                {
                    var at = st.Where;
                    var o = s.Outfits.Get(at.Occasion) ?? s.Outfits.Get("everyday");
                    if (o != null && IsOccasion(at.Occasion))
                    {
                        var list = outfits[at.Occasion];
                        var i = Math.Max(0, list.FindIndex((x) => x.Id == at.Outfit));
                        var copy = list.ToList();
                        copy[i] = o.ToOutfit(list[i].Id);
                        outfits[at.Occasion] = copy;
                    }
                }
                var next = Copy(look);
                next.Person = person;
                next.Outfits = outfits;
                return Repaired(next, cat);
            }
            case LookEdit.Replace r:
            {
                // (Someone kept before faces were: theirs stays the one they have here.)
                var next = Repaired(r.Look, cat);
                next.Person.Head ??= look.Person.Head;
                return next;
            }
        }
        return look;
    }

    /// <summary>Data from outside (library, styled looks, randomize) goes through the repairing validator.</summary>
    static LookV2 Repaired(LookV2 look, Catalogue cat) => LookValidate.ValidateLook(look, cat).Value;

    /// <summary>Put a scope ("body", "face" or a shape group) back to its defaults.</summary>
    public static LookV2 ResetScope(LookV2 look, string scope)
    {
        IEnumerable<string> keys = scope == "body" ? ShapeKeys.BODY_KEYS
            : scope == "face" ? ShapeKeys.FACE_KEYS
            : ShapeKeys.SHAPE_KEYS.Where((k) => ShapeKeys.SHAPE_DEF[k].Group == scope);
        var shape = CopyMap(look.Person.Shape);
        var changed = false;
        foreach (var key in keys)
        {
            var def = ShapeKeys.ShapeDefault(key);
            if (!shape.TryGetValue(key, out var v) || v != def)
            {
                shape[key] = def;
                changed = true;
            }
        }
        return changed ? PersonWith(look, (q) => q.Shape = shape) : look;
    }
}
