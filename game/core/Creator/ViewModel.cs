using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using static Hearth.Core.Creator.CreatorLabels;
using T = Hearth.Core.Creator.CreatorText;

namespace Hearth.Core.Creator;

/// <summary>
/// viewmodel.ts: the creator's view model: everything the UI shows, computed from the session's
/// draft, the shell's local UI state and the catalogue. Pure (no Godot): every control the drawer
/// renders is a plain record here, and every click it can make is a <see cref="VmAction"/> built
/// here, so the tests can check what is shown and what each control would dispatch.
/// </summary>
public static partial class CreatorVM
{
    // ── tabs ──
    static IReadOnlyList<TabDef> Tabs(params (string, string)[] t) => t.Select((x) => new TabDef(x.Item1, x.Item2)).ToList();

    public static readonly OrderedMap<IReadOnlyList<TabDef>> TABS = new()
    {
        ["body"] = Tabs(("build", "Shape"), ("presets", "Presets"), ("neck", "Neck"), ("torso", "Torso"), ("bust", "Bust"), ("arms", "Arms"), ("legs", "Legs"), ("hands-feet", "Hands and feet")),
        ["face"] = Tabs(("presets", "Presets"), ("head", "Head"), ("brow", "Brow"), ("eyes", "Eyes"), ("nose", "Nose"), ("mouth", "Mouth"), ("cheeks", "Cheeks"), ("jaw", "Jaw and chin"), ("ears", "Ears")),
        ["hair"] = Tabs(("hair", "Hairstyle"), ("brows", "Brows"), ("facialHair", "Facial hair")),
        ["skin"] = Tabs(("tone", "Tone"), ("details", "Details"), ("tattoo", "Tattoos")),
        ["makeup"] = Tabs(("eyes", "Eyes"), ("cheeks", "Cheeks"), ("lips", "Lips"), ("paint", "Face art"), ("nails", "Nails")),
        ["clothes"] = Tabs(("overview", "Overview"), ("top", "Tops"), ("bottom", "Bottoms"), ("full", "Full-body"), ("shoes", "Shoes"), ("legwear", "Legwear")),
        ["extras"] = Tabs(("ears", "Ears"), ("piercings", "Face piercings"), ("neck", "Neck"), ("wrists", "Wrists"), ("rings", "Rings"), ("glasses", "Glasses"), ("hat", "Hats"), ("belt", "Belt")),
        ["looks"] = Tabs(("styled", "Styled looks"), ("library", "My library")),
        ["story"] = Tabs(("self", StoryText.Self), ("ties", StoryText.Ties), ("past", StoryText.Past)),
    };

    /// <summary>Face tabs gather these shape groups.</summary>
    static readonly OrderedMap<string[]> FACE_TAB_GROUPS = new()
    {
        ["head"] = new[] { "head", "forehead" }, ["brow"] = new[] { "brow" }, ["eyes"] = new[] { "eyes" }, ["nose"] = new[] { "nose" },
        ["mouth"] = new[] { "mouth" }, ["cheeks"] = new[] { "cheeks" }, ["jaw"] = new[] { "jaw", "chin" }, ["ears"] = new[] { "ears" },
    };

    static readonly OrderedMap<string> GROUP_FRAMING = CreatorText.Map(
        ("build", "full"), ("neck", "upper"), ("torso", "upper"), ("bust", "upper"), ("arms", "upper"), ("legs", "legs"), ("hands-feet", "hands"),
        ("head", "head"), ("forehead", "head"), ("brow", "head"), ("eyes", "head"), ("nose", "head"), ("mouth", "head"), ("cheeks", "head"), ("jaw", "head"),
        ("chin", "head"), ("ears", "head"));

    /// <summary>Extras tabs: each row is one slot (or a left/right pair).</summary>
    static readonly OrderedMap<(string Left, string? Right)[]> EXTRA_TABS = new()
    {
        ["ears"] = new (string, string?)[] { ("earL", "earR"), ("earUpL", "earUpR") },
        ["piercings"] = new (string, string?)[] { ("noseL", "noseR"), ("septum", null), ("browL", "browR"), ("lip", null) },
        ["neck"] = new (string, string?)[] { ("neck", null) }, ["wrists"] = new (string, string?)[] { ("wristL", "wristR") },
        ["rings"] = new (string, string?)[] { ("ringL", "ringR") }, ["glasses"] = new (string, string?)[] { ("glasses", null) },
        ["hat"] = new (string, string?)[] { ("hat", null) }, ["belt"] = new (string, string?)[] { ("belt", null) },
    };

    static readonly OrderedMap<string[]> MAKEUP_TABS = new()
    {
        ["eyes"] = new[] { "shadow", "liner" }, ["cheeks"] = new[] { "blush", "contour" }, ["lips"] = new[] { "lips" }, ["paint"] = new[] { "paint" }, ["nails"] = new[] { "nails" },
    };

    /// <summary>Where the camera goes for a zone and tab.</summary>
    public static string FramingFor(string zone, string tab) => zone switch
    {
        "body" => GROUP_FRAMING.TryGetValue(tab, out var f) ? f : "full",
        "face" => "head",
        "hair" => tab == "hair" ? "upper" : "head",
        "skin" => tab == "details" ? "head" : tab == "tattoo" ? "full" : "upper",
        "makeup" => tab == "nails" ? "hands" : "head",
        "clothes" => tab is "overview" or "full" ? "full" : tab == "top" ? "upper" : tab == "shoes" ? "feet" : "legs",
        "extras" => EXTRA_TABS.TryGetValue(tab, out var rows) ? SlotRules.SLOT_RULES[rows[0].Left].Framing : "head",
        "story" => "upper",
        _ => "full",
    };

    /// <summary>The part a section's dice re-rolls and its padlock keeps.</summary>
    public static string? PartFor(string zone, string tab) => zone switch
    {
        "body" => "body",
        "face" => tab == "eyes" ? "eyes" : "face",
        "hair" => tab == "brows" ? "brows" : tab == "facialHair" ? "facialHair" : "hair",
        "skin" => tab == "details" ? "details" : tab == "tattoo" ? "tattoos" : "skin",
        "makeup" => "makeup",
        "clothes" => "currentOutfit",
        "extras" => tab == "piercings" ? "piercings" : "accessories",
        _ => null,
    };

    /// <summary>Every part a section's dice re-rolls, its padlock keeps and its reset puts back. The Eyes tab has the eye shape and the eye colour.</summary>
    public static IReadOnlyList<string> PartsFor(string zone, string tab)
    {
        if (zone == "face" && tab == "eyes") return new[] { "eyeShape", "eyes" };
        var part = PartFor(zone, tab);
        return part != null ? new[] { part } : Array.Empty<string>();
    }

    /// <summary>The padlocked parts to keep in a shuffle of `parts` (a part being re-rolled is not kept).</summary>
    static IReadOnlyList<string>? KeepOp(IReadOnlyList<string> locks, IReadOnlyList<string> parts)
    {
        var keep = locks.Where((p) => !parts.Contains(p)).ToList();
        return keep.Count > 0 ? keep : null;
    }

    // ── helpers ──
    static string Lower(string? h) => (h ?? "").ToLowerInvariant();
    static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));
    static Op Edit(LookEdit e) => new Op.Edit(e);
    static VmAction Ops(params Op[] list) => new() { Ops = list };

    /// <summary>Fallback palettes for swatch sets the catalogue has not filled yet.</summary>
    static readonly string[] METAL_FALLBACK = { "#d4b26a", "#e2c98f", "#c9ccd2", "#b88a6e", "#8a8f99", "#2a2a2e" };
    static readonly OrderedMap<string[]> SET_FALLBACK = new()
    {
        ["cloth"] = Appearances.CLOTH_COLORS, ["clothBright"] = Appearances.CLOTH_COLORS, ["knit"] = Appearances.CLOTH_COLORS, ["denim"] = Appearances.CLOTH_COLORS,
        ["leather"] = Appearances.CLOTH_COLORS, ["hair"] = Appearances.HAIR_COLORS, ["eyes"] = Appearances.EYE_COLORS, ["skin"] = Appearances.SKIN_TONES,
        ["lip"] = Appearances.LIP_COLORS, ["blush"] = Appearances.LIP_COLORS, ["nail"] = Appearances.LIP_COLORS, ["metal"] = METAL_FALLBACK,
    };

    public sealed record SwatchEntry(string Hex, string Label);

    /// <summary>A named swatch set, else an inline list of hexes.</summary>
    public static List<SwatchEntry> SwatchesOf(Catalogue cat, string? set, IReadOnlyList<string>? list = null)
    {
        if (set == null) return (list ?? Array.Empty<string>()).Select((hex, i) => new SwatchEntry(hex, $"Colour {i + 1}")).ToList();
        var found = cat.Sets.Get(set) ?? new List<Swatch>();
        if (found.Count > 0) return found.Select((s) => new SwatchEntry(s.Hex, $"{(FAMILY_LABELS.TryGetValue(s.Family, out var f) ? f : "Colour")} {s.Key}")).ToList();
        return (SET_FALLBACK.TryGetValue(set, out var fb) ? fb : Appearances.CLOTH_COLORS).Select((hex, i) => new SwatchEntry(hex, $"Colour {i + 1}")).ToList();
    }

    static List<SwatchEntry> SwatchesOf(Catalogue cat, Channel ch) => SwatchesOf(cat, ch.SwatchSet, ch.SwatchList);

    static Section.Swatches SwatchRow(string id, string label, IReadOnlyList<SwatchEntry> list, string value, Func<string, VmAction> choose)
    {
        var v = Lower(value);
        var swatches = list.Select((s) => new SwatchVM(s.Hex, s.Label, Lower(s.Hex) == v)).ToList();
        var custom = !string.IsNullOrEmpty(value) && !swatches.Any((s) => s.Selected);
        return new Section.Swatches(id, label, swatches, value, custom, choose);
    }

    static string Norm(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d) if (ch < '̀' || ch > 'ͯ') sb.Append(ch);
        return sb.ToString().ToLowerInvariant();
    }

    /// <summary>The local search used until the catalogue's filterItems lands (and if it ever throws).</summary>
    public static List<CatalogueItem> FallbackFilter(Catalogue cat, ItemQuery q)
    {
        var words = Norm(q.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var list = cat.SlotItems(q.Slot).Where((it) =>
        {
            if (q.LiveOnly && !it.None && !Support.ItemLive(it)) return false;
            if (it.None) return true;
            if (!q.Everything && q.Occasion != null && it.Occasions != null && !it.Occasions.Contains(q.Occasion)) return false;
            if (q.Lean != null && q.Lean != "any" && it.Lean != "any" && it.Lean != q.Lean) return false;
            if (q.Moods is { Count: > 0 } && !q.Moods.Any((m) => it.Moods.Contains(m))) return false;
            if (q.Facets is { Count: > 0 } && !q.Facets.Any((f) => it.Facets?.Contains(f) == true)) return false;
            if (words.Length > 0)
            {
                var hay = Norm(string.Join(" ", new[] { it.Label }.Concat(it.Words ?? new List<string>()).Concat(it.Facets ?? new List<string>())))
                    .Split(new[] { ' ', '\t', '\n', '\r', '-' }, StringSplitOptions.None);
                if (!words.All((w) => hay.Any((h) => h.StartsWith(w, StringComparison.Ordinal)))) return false;
            }
            return true;
        }).ToList();
        return list.Select((it, i) => (it, i)).OrderBy((x) => x.it.None ? 0 : 1).ThenBy((x) => x.i).Select((x) => x.it).ToList();
    }

    public static List<CatalogueItem> ListItems(Catalogue cat, ItemQuery q)
    {
        try
        {
            return LookFilter.FilterItems(cat, q);
        }
        catch
        {
            return FallbackFilter(cat, q);
        }
    }

    static OrderedMap<double>? Counts(Catalogue cat, ItemQuery q)
    {
        try
        {
            return LookFilter.FacetCounts(cat, q);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Is an item shown at all (planned items only in dev mode)?</summary>
    static bool Shown(CatalogueItem it, bool dev) => dev || it.None || Support.ItemLive(it);

    /// <summary>The right-side twin of a left-side item ("pierce.nose-stud" → "pierce.nose-stud.r").</summary>
    public static CatalogueItem? MirrorItem(Catalogue cat, string id, string slot)
    {
        if (cat.ById.TryGetValue(id, out var here) && here.None) return cat.None(slot);
        var stripped = id.EndsWith(".r", StringComparison.Ordinal) ? id[..^2] : id;
        foreach (var cand in new[] { $"{id}.r", stripped, id })
        {
            if (cat.ById.TryGetValue(cand, out var it) && it.Slot == slot) return it;
        }
        return null;
    }

    static List<string> ItemColours(CatalogueItem it, Pick? pick) =>
        it.Channels.Select((ch) => pick != null && pick.Id == it.Id ? LookProject.PickColour(pick, ch.Id, it) : ch.Default).Where((s) => !string.IsNullOrEmpty(s)).ToList();

    static string Initials(string first, string family)
    {
        var f = first.Trim();
        var g = family.Trim();
        var s = ((f.Length > 0 ? f[..1] : "") + (g.Length > 0 ? g[..1] : "")).ToUpperInvariant();
        return s.Length > 0 ? s : "?";
    }

    /// <summary>Keep the colours the new item shares with the old pick (same channel ids).</summary>
    static Pick Carry(Pick? prev, CatalogueItem it)
    {
        var pick = new Pick { Id = it.Id };
        if (prev?.C != null)
        {
            var c = new OrderedMap<string>();
            foreach (var ch in it.Channels)
            {
                var hex = prev.C.Get(ch.Id);
                if (!string.IsNullOrEmpty(hex)) c[ch.Id] = hex;
            }
            if (c.Count > 0) pick.C = c;
        }
        return pick;
    }

    // ── reading a slot ──
    sealed record Ctx(LookV2 Look, Wearing Wearing, Outfit Outfit, View View, Catalogue Cat, bool Dev, Wearing? Scope, UiState Ui);

    static readonly HashSet<string> GARMENTS = new(LookSlots.GARMENT_SLOTS);
    static readonly HashSet<string> ACCESSORIES = new(LookSlots.ACCESSORY_SLOTS);
    static readonly HashSet<string> PIERCINGS = new(LookSlots.PIERCING_SLOTS);
    static readonly HashSet<string> MAKEUP = new(LookSlots.MAKEUP_LAYERS);
    static readonly HashSet<string> DETAILS = new(LookSlots.DETAIL_SLOTS);

    /// <summary>What is chosen in a slot now (null = nothing / the none item). Scope "person" or "outfit".</summary>
    public static Pick? SlotPick(LookV2 look, Wearing wearing, string slot, string scope = "person")
    {
        var outfit = LookProject.OutfitOf(look, wearing);
        var p = look.Person;
        if (GARMENTS.Contains(slot)) return outfit.Wear.Get(slot);
        if (ACCESSORIES.Contains(slot)) return outfit.Acc.Get(slot);
        if (PIERCINGS.Contains(slot)) return p.Piercings.Get(slot);
        if (slot == "hair") return scope == "outfit" ? outfit.Hair ?? p.Hair : p.Hair;
        if (slot == "brows") return p.Brows;
        if (slot == "facialHair") return p.FacialHair;
        if (MAKEUP.Contains(slot))
        {
            if (scope == "outfit" && outfit.Makeup != null && outfit.Makeup.ContainsKey(slot)) return outfit.Makeup[slot];
            return p.Makeup.Get(slot);
        }
        if (DETAILS.Contains(slot)) return p.Details.Get(slot);
        return null;
    }

    static Layer LayerOf(Pick pick, double amount) => new() { Id = pick.Id, C = pick.C, V = pick.V, Amount = amount };

    /// <summary>The edit that puts `pick` (or nothing) into a slot.</summary>
    static LookEdit? PickEdit(Ctx c, string slot, Pick? pick, Pick? prev)
    {
        var at = c.Wearing;
        if (GARMENTS.Contains(slot)) return new LookEdit.Wear(at, slot, pick);
        if (ACCESSORIES.Contains(slot)) return new LookEdit.Acc(at, slot, pick);
        if (PIERCINGS.Contains(slot)) return new LookEdit.Piercing(slot, pick);
        if (slot == "hair") return pick != null ? new LookEdit.Hair(c.Scope, pick) : null;
        if (slot == "brows") return pick != null ? new LookEdit.Brows(pick) : null;
        if (slot == "facialHair") return new LookEdit.FacialHair(pick, c.Look.Person.FacialHair?.Follow ?? true);
        if (MAKEUP.Contains(slot))
        {
            var amount = (prev as Layer)?.Amount ?? 0.5;
            return new LookEdit.Makeup(c.Scope, slot, pick != null ? LayerOf(pick, amount) : null);
        }
        if (DETAILS.Contains(slot))
        {
            var amount = (prev as Layer)?.Amount ?? 0.6;
            return new LookEdit.Detail(slot, pick != null ? LayerOf(pick, amount) : null);
        }
        return null;
    }

    static SlotAddress AddressOf(Ctx c, string slot)
    {
        var owner = SlotRules.SLOT_RULES[slot].Owner;
        if (owner == "outfit") return new SlotAddress(slot, c.Wearing);
        if (owner == "person") return new SlotAddress(slot, null);
        return new SlotAddress(slot, c.Scope);
    }

    // ── sliders ──
    static SliderVM ShapeSlider(Ctx c, string key)
    {
        var def = ShapeKeys.SHAPE_DEF[key];
        var value = c.Look.Person.Shape.TryGetValue(key, out var v) ? v : ShapeKeys.ShapeDefault(key);
        return new SliderVM(key, def.Label, value, 0, 1, 0.01, ShapeKeys.ShapeDefault(key), !Support.ShapeLive(key), ShapeKeys.UNIPOLAR.Contains(key),
            (x) => Ops(Edit(new LookEdit.Shape(key, Clamp(x, 0, 1)))),
            (x) => WithShape(c.Look, (key, Clamp(x, 0, 1))));
    }

    static LookV2 WithShape(LookV2 look, params (string Key, double Value)[] patch)
    {
        var next = (LookV2)look.ShallowCopy();
        next.Person = (PersonLook)look.Person.ShallowCopy();
        var shape = look.Person.Shape.Clone((x) => x);
        foreach (var (k, v) in patch) shape[k] = v;
        next.Person.Shape = shape;
        return next;
    }

    /// <summary>Shape keys shown for a frame: live ones (all in dev), bust keys only on the feminine frame.</summary>
    public static List<string> VisibleShapes(IEnumerable<string> keys, string frame, bool dev) => keys.Where((key) =>
    {
        var def = ShapeKeys.SHAPE_DEF[key];
        if (def.Frames != null && !def.Frames.Contains(frame)) return false;
        return dev || Support.ShapeLive(key);
    }).ToList();

    static List<string> GroupKeys(IReadOnlyCollection<string> groups)
    {
        var keys = ShapeKeys.SHAPE_DEFS.Where((d) => groups.Contains(d.Group)).ToList();
        return keys.Where((d) => d.Simple).Concat(keys.Where((d) => !d.Simple)).Select((d) => d.Key).ToList();
    }

    static SliderVM AmountSlider(string key, string label, double value, Func<double, VmAction> set, double min = 0, double max = 1, double def = 0.5) =>
        new(key, label, value, min, max, 0.01, def, false, false, set, (_) => null);

    // ── item controls (tiles + variants + channels + amount) ──
    static Section.Tiles TilesFor(Ctx c, string slot, string title, bool filterable, IReadOnlyList<string>? pickSlots = null)
    {
        var pick = SlotPick(c.Look, c.Wearing, slot, c.View.Scope);
        var owner = SlotRules.SLOT_RULES[slot].Owner;
        var f = c.Ui.Filters;
        var q = new ItemQuery { Slot = slot, LiveOnly = !c.Dev };
        if (owner == "outfit")
        {
            q.Occasion = c.Wearing.Occasion;
            q.Everything = f.Everything;
        }
        if (filterable)
        {
            q.Text = f.Text.Length > 0 ? f.Text : null;
            q.Lean = f.Lean;
            q.Moods = f.Moods.Count > 0 ? f.Moods : null;
            q.Facets = f.Facets.Count > 0 ? f.Facets : null;
            q.Family = f.Family;
        }
        var items = ListItems(c.Cat, q).Where((it) => Shown(it, c.Dev)).ToList();
        var noneItem = c.Cat.None(slot);
        if (noneItem != null && !items.Contains(noneItem)) items.Insert(0, noneItem);
        var selId = pick?.Id ?? noneItem?.Id;
        var tiles = items.Select((it) => new TileVM(it.Id, it.Label, it.Id == selId, !it.None && !Support.ItemLive(it), it.None, it.Icon, ItemColours(it, pick))).ToList();
        var slots = pickSlots ?? new[] { slot };
        var scopeWord = owner == "outfit" ? T.ThisOutfit : owner == "person" ? T.EveryOutfit : c.View.Scope == "outfit" ? T.ThisOutfit : T.EveryOutfit;
        var realItems = tiles.Count((t) => !t.None);
        var empty = realItems == 0 && !filterable ? T.NothingYet : realItems == 0 && f.Text.Length == 0 && f.Facets.Count == 0 ? T.NothingYet : T.NoItems;
        return new Section.Tiles($"tiles:{slot}", title, scopeWord, slot, tiles, empty, (id) =>
        {
            if (!c.Cat.ById.TryGetValue(id, out var it)) return VmAction.NONE;
            // (In "Both", the tile may match the left ear and still be news to the right: only a slot that
            // already wears it is left alone.)
            if (id == selId && slots.Count == 1) return VmAction.NONE;
            var list = new List<Op>();
            foreach (var s in slots)
            {
                var target = s == slot ? it : MirrorItem(c.Cat, id, s);
                if (target == null) continue;
                var prev = SlotPick(c.Look, c.Wearing, s, c.View.Scope);
                if (prev?.Id == target.Id) continue;
                var next = target.None ? null : Carry(prev, target);
                var e = PickEdit(c, s, next, prev);
                if (e != null) list.Add(Edit(e));
            }
            return new VmAction { Ops = list };
        }, filterable);
    }

    /// <summary>Variant segments, channel switcher, swatches and (for layers) the amount, for the item in a slot.</summary>
    static List<Section> ItemControls(Ctx c, string slot, IReadOnlyList<string>? slotsOpt = null, bool amount = false)
    {
        var output = new List<Section>();
        var pick = SlotPick(c.Look, c.Wearing, slot, c.View.Scope);
        if (pick == null) return output;
        if (!c.Cat.ById.TryGetValue(pick.Id, out var it) || it.None) return output;
        var slots = slotsOpt ?? new[] { slot };
        foreach (var axis in it.Variants ?? new List<VariantAxis>())
        {
            var options = axis.Options.Where((o) => c.Dev || Support.OptionLive(o)).ToList();
            if (options.Count < 2) continue;
            var cur = pick.V?.Get(axis.Id) ?? axis.Default;
            output.Add(new Section.Segmented($"variant:{slot}:{axis.Id}", axis.Label,
                options.Select((o) => new OptionVM(o.Id, o.Label, o.Id == cur, !Support.OptionLive(o))).ToList(),
                (option) => new VmAction { Ops = slots.Select((s) => Edit(new LookEdit.Variant(AddressOf(c, s), axis.Id, option))).ToList() }));
        }
        var channels = it.Channels.Where((ch) => c.Dev || Support.ChannelLive(ch)).ToList();
        if (channels.Count > 0)
        {
            c.Ui.Channel.TryGetValue(slot, out var want);
            var ch = channels.FirstOrDefault((x) => x.Id == want) ?? channels[0];
            if (channels.Count > 1)
            {
                output.Add(new Section.Segmented($"channel:{slot}", T.ColourLabel,
                    channels.Select((x) => new OptionVM(x.Id, x.Label, x.Id == ch.Id)).ToList(),
                    (id) => new VmAction { Ui = new UiPatch { Channel = With(c.Ui.Channel, slot, id) } }));
            }
            output.Add(SwatchRow($"swatch:{slot}:{ch.Id}", channels.Count > 1 ? ch.Label : T.ColourLabel, SwatchesOf(c.Cat, ch), LookProject.PickColour(pick, ch.Id, it),
                (hex) => new VmAction { Ops = slots.Select((s) => Edit(new LookEdit.Colour(AddressOf(c, s), ch.Id, hex))).ToList() }));
        }
        if (amount && pick is Layer layer)
        {
            output.Add(new Section.Sliders($"amount:{slot}", new[]
            {
                AmountSlider($"amount:{slot}", T.Amount, layer.Amount, (v) => Ops(Edit(new LookEdit.Amount(AddressOf(c, slot), Clamp(v, 0, 1))))),
            }));
        }
        return output;
    }

    static OrderedMap<string> With(IReadOnlyDictionary<string, string> map, string key, string value)
    {
        var next = new OrderedMap<string>(map);
        next[key] = value;
        return next;
    }

    // ── zones ──
    static Section.Presets PresetSection(Ctx c, string id, string title, IReadOnlyList<ShapePreset> list, bool body, string reset)
    {
        var frame = c.Look.Person.Frame;
        var presets = list.Where((p) => p.Frames == null || p.Frames.Contains(frame)).ToList();
        var shape = c.Look.Person.Shape;
        IReadOnlyList<string> scopeKeys = reset == "body" ? ShapeKeys.BODY_KEYS : reset == "face" ? ShapeKeys.FACE_KEYS
            : ShapeKeys.SHAPE_DEFS.Where((d) => d.Group == reset).Select((d) => d.Key).ToList();
        OrderedMap<double> Target(ShapePreset p)
        {
            var full = new OrderedMap<double>();
            if (p.Scope != "feature") foreach (var k in scopeKeys) full[k] = ShapeKeys.ShapeDefault(k);
            foreach (var (k, v) in p.Patch) full[k] = v;
            return full;
        }
        return new Section.Presets(id, title, presets.Select((p) => new PresetVM(p.Id, p.Label,
            Target(p).All((kv) => Math.Abs((shape.TryGetValue(kv.Key, out var s) ? s : 0) - kv.Value) < 0.006), p.Patch, frame)).ToList(), body, (pid) =>
        {
            var p = presets.FirstOrDefault((x) => x.Id == pid);
            if (p == null) return VmAction.NONE;
            return Ops(Edit(new LookEdit.Shapes(p.Patch.Clone((x) => x), p.Scope == "feature" ? p.Group ?? reset : reset)));
        }, T.PresetsNone);
    }

    public sealed record BodyRegion(string Id, string Label, string Tab);

    public static readonly IReadOnlyList<BodyRegion> BODY_REGIONS = new BodyRegion[]
    {
        new("neck", "Neck", "neck"), new("torso", "Torso", "torso"), new("bust", "Bust", "bust"),
        new("arms", "Arms", "arms"), new("legs", "Legs", "legs"), new("hands-feet", "Hands and feet", "hands-feet"),
    };

    static List<Section> BodySections(Ctx c, string tab, CreatorPresets presets)
    {
        var p = c.Look.Person;
        if (tab == "presets") return new() { PresetSection(c, "presets:body", TABS["body"][1].Label, presets.Body, true, "body") };
        if (tab == "build")
        {
            var x = ShapeSlider(c, "weight");
            var y = ShapeSlider(c, "muscle");
            var output = new List<Section>
            {
                new Section.Heading("h:pad", T.Pad),
                new Section.Pad("pad", x with { Label = T.PadX }, y with { Label = T.PadY },
                    (vx, vy) => WithShape(c.Look, ("weight", Clamp(vx, 0, 1)), ("muscle", Clamp(vy, 0, 1))),
                    (vx, vy) => Ops(Edit(new LookEdit.Shapes(new OrderedMap<double> { ["weight"] = Clamp(vx, 0, 1), ["muscle"] = Clamp(vy, 0, 1) })))),
                new Section.Sliders("sl:weight-muscle", new[] { x, y }),
                new Section.Sliders("sl:stature", new[] { ShapeSlider(c, "height") }, T.Stature),
                new Section.Sliders("sl:proportions", VisibleShapes(new[] { "shoulders", "chest", "waist", "hips", "legs" }, p.Frame, c.Dev).Select((k) => ShapeSlider(c, k)).ToList(), T.Proportions),
            };
            var regions = BODY_REGIONS.Where((r) => TabVisible(c.Look, c.Dev, c.Cat, "body", r.Tab)).ToList();
            if (regions.Count > 0)
            {
                output.Add(new Section.Heading("h:regions", T.Regions));
                output.Add(new Section.Bodymap("map:body", "regions", regions.Select((r) => new MapRegionVM(r.Id, r.Label, false, false, new VmAction { View = new ViewPatch { Tab = r.Tab } })).ToList()));
            }
            return output;
        }
        var keys = VisibleShapes(GroupKeys(new[] { tab }), p.Frame, c.Dev);
        return new() { new Section.Sliders($"sl:{tab}", keys.Select((k) => ShapeSlider(c, k)).ToList()) };
    }

    static List<Section> FaceSections(Ctx c, string tab, CreatorPresets presets)
    {
        var p = c.Look.Person;
        if (tab == "presets") return new() { PresetSection(c, "presets:face", TABS["face"][0].Label, presets.Face, false, "face") };
        var groups = FACE_TAB_GROUPS.TryGetValue(tab, out var g) ? g : Array.Empty<string>();
        var output = new List<Section>();
        var feat = presets.Features.Where((f) => f.Group != null && groups.Contains(f.Group)).ToList();
        if (feat.Count > 0) output.Add(PresetSection(c, $"presets:{tab}", GROUP_LABELS[groups[0]], feat, false, groups[0]));
        var keys = VisibleShapes(GroupKeys(groups), p.Frame, c.Dev);
        output.Add(new Section.Sliders($"sl:{tab}", keys.Select((k) => ShapeSlider(c, k)).ToList()));
        if (tab == "eyes")
        {
            output.Add(SwatchRow("swatch:iris", "Iris", SwatchesOf(c.Cat, "eyes"), p.Eyes.Iris, (hex) => Ops(Edit(new LookEdit.Eyes(Iris: hex)))));
            if (c.Dev || Support.LIVE_KEYS.Contains("eyeR"))
            {
                output.Add(new Section.Toggle("toggle:odd", T.OddEyes, !string.IsNullOrEmpty(p.Eyes.IrisR),
                    (on) => Ops(Edit(on ? new LookEdit.Eyes(IrisR: p.Eyes.Iris) : new LookEdit.Eyes(ClearIrisR: true)))));
                if (!string.IsNullOrEmpty(p.Eyes.IrisR))
                    output.Add(SwatchRow("swatch:irisR", T.RightEye, SwatchesOf(c.Cat, "eyes"), p.Eyes.IrisR, (hex) => Ops(Edit(new LookEdit.Eyes(IrisR: hex)))));
            }
        }
        return output;
    }

    static Section ScopeSection(Ctx c) => new Section.Segmented("scope", T.Scope, new[]
    {
        new OptionVM("person", T.ScopePerson, c.View.Scope == "person"), new OptionVM("outfit", T.ScopeOutfit, c.View.Scope == "outfit"),
    }, (id) => new VmAction { View = new ViewPatch { Scope = id } });

    static List<Section> HairSections(Ctx c, string tab)
    {
        var p = c.Look.Person;
        if (tab == "brows")
        {
            var output = new List<Section> { TilesFor(c, "brows", SlotRules.SLOT_RULES["brows"].Label, false) };
            output.Add(new Section.Toggle("toggle:brow-follow", T.MatchHair, p.Brows.Follow, (on) => Ops(Edit(new LookEdit.Brows(Follow: on)))));
            if (!p.Brows.Follow) output.AddRange(ItemControls(c, "brows"));
            return output;
        }
        if (tab == "facialHair")
        {
            var output = new List<Section> { TilesFor(c, "facialHair", SlotRules.SLOT_RULES["facialHair"].Label, false) };
            if (p.FacialHair != null)
            {
                var fh = p.FacialHair;
                output.Add(new Section.Toggle("toggle:beard-follow", T.MatchHair, fh.Follow, (on) => Ops(Edit(new LookEdit.FacialHair(new Pick { Id = fh.Id, C = fh.C, V = fh.V }, on)))));
                if (!fh.Follow) output.AddRange(ItemControls(c, "facialHair"));
            }
            return output;
        }
        var list = new List<Section> { ScopeSection(c), TilesFor(c, "hair", SlotRules.SLOT_RULES["hair"].Label, true) };
        if (c.View.Scope == "outfit" && c.Outfit.Hair != null)
        {
            var label = c.Cat.ById.TryGetValue(p.Hair.Id, out var h) ? h.Label : p.Hair.Id;
            list.Add(new Section.Buttons("btn:hair-clear", new[] { new ButtonVM("clear", $"{T.ScopePerson}: {label}", Ops(Edit(new LookEdit.Hair(c.Wearing, null)))) }));
        }
        list.Add(SwatchRow("swatch:hair", T.ColourLabel, SwatchesOf(c.Cat, "hair"), p.HairColor.Base, (hex) => Ops(Edit(new LookEdit.HairColor(Base: hex)))));
        return list;
    }

    static (int R, int G, int B) Rgb(string hex)
    {
        var n = int.Parse(hex[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (n >> 16, (n >> 8) & 255, n & 255);
    }

    /// <summary>Light-to-dark skin rows, grouped by undertone.</summary>
    static (List<SwatchEntry> List, List<SwatchGroup> Groups) SkinGroups(List<SwatchEntry> list)
    {
        double Tone(string hex)
        {
            var (r, g, b) = Rgb(hex);
            return (double)(r - b) / Math.Max(1, r + g + b) - (double)(g - b) / Math.Max(1, r + g + b) * 0.5;
        }
        double Lum(string hex)
        {
            var (r, g, b) = Rgb(hex);
            return 0.3 * r + 0.59 * g + 0.11 * b;
        }
        var named = new (string Label, Func<double, bool> Test)[]
        {
            ("Rosy", (t) => t > 0.19), ("Golden", (t) => t > 0.13 && t <= 0.19), ("Olive and neutral", (t) => t <= 0.13),
        };
        var buckets = named.Select((g) => (g.Label, Items: list.Where((s) => g.Test(Tone(s.Hex))).OrderByDescending((s) => Lum(s.Hex)).ToList())).ToList();
        var used = buckets.Where((b) => b.Items.Count > 0).ToList();
        if (used.Count < 2) return (list.OrderByDescending((s) => Lum(s.Hex)).ToList(), new List<SwatchGroup>());
        var groups = new List<SwatchGroup>();
        var output = new List<SwatchEntry>();
        foreach (var b in used)
        {
            groups.Add(new SwatchGroup(b.Label, output.Count));
            output.AddRange(b.Items);
        }
        return (output, groups);
    }

    static List<Section> SkinSections(Ctx c, string tab)
    {
        var p = c.Look.Person;
        if (tab == "tone")
        {
            var (list, groups) = SkinGroups(SwatchesOf(c.Cat, "skin"));
            var row = SwatchRow("swatch:skin", TABS["skin"][0].Label, list, p.Skin.Tone, (hex) => Ops(Edit(new LookEdit.Skin(Tone: hex))));
            if (groups.Count > 0) row = row with { Groups = groups };
            var output = new List<Section> { row };
            if (c.Dev || Support.LIVE_KEYS.Contains("skinShade"))
            {
                output.Add(new Section.Sliders("sl:shade", new[]
                {
                    AmountSlider("skinShade", T.Shade, p.Skin.Shade, (v) => Ops(Edit(new LookEdit.Skin(Shade: Clamp(v, 0, 1))))) with { Planned = !Support.LIVE_KEYS.Contains("skinShade") },
                }));
            }
            return output;
        }
        if (tab == "details")
        {
            var rows = LookSlots.DETAIL_SLOTS.Where((s) => p.Details.Get(s) != null).Select((s) =>
            {
                var layer = p.Details[s];
                c.Cat.ById.TryGetValue(layer.Id, out var it);
                return new LayerRowVM(s, SlotRules.SLOT_RULES[s].Label, it?.Label ?? layer.Id,
                    it != null && it.Channels.Count > 0 ? LookProject.PickColour(layer, it.Channels[0].Id, it) : null, c.Ui.DetailSlot == s,
                    AmountSlider($"detail:{s}", T.Amount, layer.Amount, (v) => Ops(Edit(new LookEdit.Amount(new SlotAddress(s, null), Clamp(v, 0, 1))))),
                    new VmAction { Ui = new UiPatch { DetailSlot = s } },
                    Ops(Edit(new LookEdit.Detail(s, null))));
            }).ToList();
            var slots = LookSlots.DETAIL_SLOTS.Where((s) => c.Dev || c.Cat.SlotItems(s).Any((it) => !it.None && Support.ItemLive(it)) || p.Details.Get(s) != null).ToList();
            var output = new List<Section> { new Section.Layers("layers:details", T.DetailsPlaced, rows, T.NothingYet) };
            if (slots.Count > 0)
            {
                var cur = slots.Contains(c.Ui.DetailSlot) ? c.Ui.DetailSlot : slots[0];
                output.Add(new Section.Heading("h:add-detail", T.AddDetail, T.EveryOutfit));
                output.Add(new Section.Segmented("detail-slot", "", slots.Select((s) => new OptionVM(s, SlotRules.SLOT_RULES[s].Label, s == cur)).ToList(),
                    (id) => new VmAction { Ui = new UiPatch { DetailSlot = id } }));
                output.Add(TilesFor(c, cur, SlotRules.SLOT_RULES[cur].Label, false));
                output.AddRange(ItemControls(c, cur));
            }
            else output.Add(new Section.Note("note:details", T.NothingYet, "muted"));
            return output;
        }
        return TattooSections(c);
    }

    static Tattoo TattooWith(Tattoo t, Action<Tattoo> patch)
    {
        var next = (Tattoo)t.ShallowCopy();
        patch(next);
        return next;
    }

    static List<Section> TattooSections(Ctx c)
    {
        var p = c.Look.Person;
        var zone = c.Ui.TattooZone;
        var placed = p.Tattoos.Keys.ToList();
        var full = placed.Count >= LookSlots.MAX_TATTOOS && p.Tattoos.Get(zone) == null;
        var cur = p.Tattoos.Get(zone);
        var output = new List<Section>
        {
            new Section.Bodymap("map:tattoo", "tattoo", TATTOO_ZONE_LABELS.Keys.Select((z) =>
                new MapRegionVM(z, TATTOO_ZONE_LABELS[z], z == zone, p.Tattoos.Get(z) != null, new VmAction { Ui = new UiPatch { TattooZone = z } })).ToList()),
            new Section.Note("note:tattoo-count", full ? T.Fmt(T.TattooFull, LookSlots.MAX_TATTOOS) : T.Fmt(T.TattooCount, placed.Count, LookSlots.MAX_TATTOOS), full ? "warn" : "muted"),
        };
        var designs = ListItems(c.Cat, new ItemQuery { Slot = "tattoo", LiveOnly = !c.Dev }).Where((it) => !it.None && Shown(it, c.Dev)).ToList();
        var tiles = new List<TileVM> { new("none", T.NoTattoo, cur == null, false, true, new IconSpec { Kind = "glyph", Glyph = "none" }, Array.Empty<string>()) };
        tiles.AddRange(designs.Select((it) => new TileVM(it.Id, it.Label, cur?.Id == it.Id, !Support.ItemLive(it), false, it.Icon, ItemColours(it, cur), full)));
        output.Add(new Section.Tiles("tiles:tattoo", TATTOO_ZONE_LABELS[zone], T.EveryOutfit, "tattoo", tiles, T.NothingYet, (id) =>
        {
            if (id == "none") return cur != null ? Ops(Edit(new LookEdit.TattooAt(zone, null))) : VmAction.NONE;
            if (full || cur?.Id == id) return VmAction.NONE;
            if (!c.Cat.ById.TryGetValue(id, out var it)) return VmAction.NONE;
            var carried = Carry(cur, it);
            var value = new Tattoo { Id = carried.Id, C = carried.C, Amount = cur?.Amount ?? 0.85, Scale = cur?.Scale ?? 1, Turn = cur?.Turn ?? 0 };
            if (cur?.Mirror == true) value.Mirror = true;
            return Ops(Edit(new LookEdit.TattooAt(zone, value)));
        }, false));
        if (cur != null)
        {
            c.Cat.ById.TryGetValue(cur.Id, out var it);
            VmAction Set(Action<Tattoo> patch) => Ops(Edit(new LookEdit.TattooAt(zone, TattooWith(cur, patch))));
            var ink = it?.Channels.FirstOrDefault((ch) => ch.Id == "ink") ?? it?.Channels.FirstOrDefault();
            if (it != null && ink != null)
            {
                output.Add(SwatchRow($"swatch:tattoo:{zone}", ink.Label, SwatchesOf(c.Cat, ink), LookProject.PickColour(cur, ink.Id, it),
                    (hex) => Set((t) => t.C = With(cur.C ?? new OrderedMap<string>(), ink.Id, hex))));
            }
            output.Add(new Section.Sliders($"sl:tattoo:{zone}", new[]
            {
                AmountSlider($"tattoo:{zone}:amount", T.Amount, cur.Amount, (v) => Set((t) => t.Amount = Clamp(v, 0, 1)), 0, 1, 0.85),
                AmountSlider($"tattoo:{zone}:scale", T.Size, cur.Scale, (v) => Set((t) => t.Scale = Clamp(v, 0.5, 1.5)), 0.5, 1.5, 1),
                AmountSlider($"tattoo:{zone}:turn", T.Turn, cur.Turn, (v) => Set((t) => t.Turn = Clamp(v, -1, 1)), -1, 1, 0),
            }));
            output.Add(new Section.Toggle($"toggle:tattoo-mirror:{zone}", T.Mirror, cur.Mirror == true, (on) => Set((t) => t.Mirror = on)));
        }
        var rows = placed.Select((z) =>
        {
            var t = p.Tattoos[z];
            c.Cat.ById.TryGetValue(t.Id, out var it);
            return new LayerRowVM(z, TATTOO_ZONE_LABELS[z], it?.Label ?? t.Id, it != null && it.Channels.Count > 0 ? LookProject.PickColour(t, it.Channels[0].Id, it) : null,
                z == zone,
                AmountSlider($"tattoo-row:{z}", T.Amount, t.Amount, (v) => Ops(Edit(new LookEdit.TattooAt(z, TattooWith(t, (x) => x.Amount = Clamp(v, 0, 1)))))),
                new VmAction { Ui = new UiPatch { TattooZone = z } }, Ops(Edit(new LookEdit.TattooAt(z, null))));
        }).ToList();
        output.Add(new Section.Layers("layers:tattoos", T.Placed, rows, T.NothingYet));
        return output;
    }

    static List<Section> MakeupSections(Ctx c, string tab)
    {
        var output = new List<Section> { ScopeSection(c) };
        foreach (var layer in MAKEUP_TABS.TryGetValue(tab, out var layers) ? layers : Array.Empty<string>())
        {
            var items = c.Cat.SlotItems(layer).Where((it) => !it.None && Shown(it, c.Dev)).ToList();
            if (items.Count == 0 && SlotPick(c.Look, c.Wearing, layer, c.View.Scope) == null)
            {
                if (!c.Dev) continue;
                output.Add(new Section.Heading($"h:{layer}", SlotRules.SLOT_RULES[layer].Label));
                output.Add(new Section.Note($"note:{layer}", T.NothingYet, "muted"));
                continue;
            }
            output.Add(TilesFor(c, layer, SlotRules.SLOT_RULES[layer].Label, false));
            output.AddRange(ItemControls(c, layer, amount: true));
        }
        return output;
    }

    /// <summary>What a left/right pair is called when both sides are worn.</summary>
    static readonly OrderedMap<string> PAIR_LABELS = CreatorText.Map(("earL", "Earrings"), ("earUpL", "Upper ear"), ("wristL", "Wrists"), ("ringL", "Rings"));

    static List<Section> ClothesSections(Ctx c, string tab)
    {
        var o = c.Outfit;
        if (tab == "overview")
        {
            var chips = new List<ChipVM>();
            (Pick Pick, CatalogueItem It)? Worn(string slot)
            {
                var pick = SlotPick(c.Look, c.Wearing, slot);
                return pick != null && c.Cat.ById.TryGetValue(pick.Id, out var it) && !it.None ? (pick, it) : null;
            }
            void Add(string slot, string go, string zone = "clothes", string? label = null)
            {
                if (Worn(slot) is not { } w) return;
                var ch = w.It.Channels.FirstOrDefault();
                chips.Add(new ChipVM(slot, label ?? SlotRules.SLOT_RULES[slot].Label, w.It.Label, ch != null ? LookProject.PickColour(w.Pick, ch.Id, w.It) : null,
                    new VmAction { View = new ViewPatch { Zone = zone, Tab = go } }));
            }
            Add("full", "full"); Add("top", "top"); Add("bottom", "bottom"); Add("shoes", "shoes"); Add("socks", "legwear"); Add("tights", "legwear");
            foreach (var (tabId, rows) in EXTRA_TABS)
            {
                foreach (var (slot, pair) in rows)
                {
                    if (SlotRules.SLOT_RULES[slot].Owner != "outfit") continue;
                    if (pair != null && Worn(slot) != null && Worn(pair) != null)
                        Add(slot, tabId, "extras", T.Fmt(T.BothSides, PAIR_LABELS.TryGetValue(slot, out var pl) ? pl : SlotRules.SLOT_RULES[slot].Label));
                    else
                    {
                        Add(slot, tabId, "extras");
                        if (pair != null) Add(pair, tabId, "extras");
                    }
                }
            }
            var fullOn = o.Wear.Get("full") != null;
            var regions = new (string Id, string Label, ViewPatch Go)[]
            {
                ("head", "Head: hair and hats", new ViewPatch { Zone = "hair", Tab = "hair" }),
                ("ears", "Ears", new ViewPatch { Zone = "extras", Tab = "ears" }),
                ("torso", "Top", new ViewPatch { Tab = fullOn ? "full" : "top" }),
                ("wrists", "Wrists", new ViewPatch { Zone = "extras", Tab = "wrists" }),
                ("legs", "Bottom", new ViewPatch { Tab = fullOn ? "full" : "bottom" }),
                ("feet", "Shoes", new ViewPatch { Tab = "shoes" }),
            }.Select((r) => new MapRegionVM(r.Id, r.Label, false, false, new VmAction { View = r.Go })).ToList();
            return new()
            {
                new Section.Chips("chips:outfit", T.OverviewPieces, chips),
                new Section.Segmented("rotate", T.Rotate, new[]
                {
                    new OptionVM("first", T.RotateFirst, c.Look.Rotate == "first"), new OptionVM("random", T.RotateRandom, c.Look.Rotate == "random"),
                }, (id) => id == c.Look.Rotate ? VmAction.NONE : Ops(Edit(new LookEdit.Replace(WithRotate(c.Look, id))))),
                new Section.Heading("h:map", T.OverviewPick),
                new Section.Bodymap("map:outfit", "regions", regions),
            };
        }
        if (tab == "legwear")
        {
            var output = new List<Section> { TilesFor(c, "socks", SlotRules.SLOT_RULES["socks"].Label, false) };
            output.AddRange(ItemControls(c, "socks"));
            output.Add(TilesFor(c, "tights", SlotRules.SLOT_RULES["tights"].Label, false));
            output.AddRange(ItemControls(c, "tights"));
            return output;
        }
        var garment = tab;
        var list = new List<Section>();
        if ((garment == "top" || garment == "bottom") && o.Wear.Get("full") != null) list.Add(new Section.Note("note:full", T.ReplacedByFull, "warn"));
        list.Add(TilesFor(c, garment, SlotRules.SLOT_RULES[garment].Label, true));
        list.AddRange(ItemControls(c, garment));
        return list;
    }

    static LookV2 WithRotate(LookV2 look, string rotate)
    {
        var next = (LookV2)look.ShallowCopy();
        next.Rotate = rotate;
        return next;
    }

    static string PairTitle(string label)
    {
        var s = label.StartsWith("Left ", StringComparison.Ordinal) ? label[5..] : label;
        if (s.EndsWith(", left", StringComparison.Ordinal)) s = s[..^6];
        return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;
    }

    static List<Section> ExtrasSections(Ctx c, string tab)
    {
        var output = new List<Section>();
        foreach (var (left, right) in EXTRA_TABS.TryGetValue(tab, out var rows) ? rows : Array.Empty<(string, string?)>())
        {
            var rule = SlotRules.SLOT_RULES[left];
            var slot = left;
            IReadOnlyList<string> slots = new[] { left };
            var title = rule.Label;
            if (right != null)
            {
                var side = c.Ui.Sides.TryGetValue(left, out var sd) ? sd : "both";
                slot = side == "right" ? right : left;
                slots = side == "both" ? new[] { left, right } : new[] { slot };
                title = side == "both" ? PairTitle(rule.Label) : SlotRules.SLOT_RULES[slot].Label;
                var hasItems = c.Cat.SlotItems(left).Any((it) => !it.None && Shown(it, c.Dev));
                if (hasItems)
                {
                    output.Add(new Section.Segmented($"sides:{left}", T.Sides, new[] { "both", "left", "right" }.Select((s) =>
                        new OptionVM(s, s == "both" ? T.SideBoth : s == "left" ? T.SideLeft : T.SideRight, s == side)).ToList(),
                        (id) => new VmAction { Ui = new UiPatch { Sides = With(c.Ui.Sides, left, id) } }));
                }
            }
            var tiles = TilesFor(c, slot, title, false, slots);
            if (!tiles.List.Any((t) => !t.None))
            {
                if (!c.Dev) continue;
                output.Add(new Section.Heading($"h:{left}", title));
                output.Add(new Section.Note($"note:{left}", T.NothingYet, "muted"));
                continue;
            }
            output.Add(tiles);
            output.AddRange(ItemControls(c, slot, slots));
            if (rule.Owner == "outfit")
            {
                var pick = SlotPick(c.Look, c.Wearing, slot);
                output.Add(new Section.Buttons($"everywhere:{slot}", new[]
                {
                    new ButtonVM("wear", T.WearEverywhere, pick != null
                        ? new VmAction { Ops = slots.Select((s) => Edit(new LookEdit.Acc(c.Wearing, s, SlotPick(c.Look, c.Wearing, s), true))).ToList() }
                        : VmAction.NONE, pick == null),
                    new ButtonVM("off", T.TakeOffEverywhere, new VmAction { Ops = slots.Select((s) => Edit(new LookEdit.Acc(c.Wearing, s, null, true))).ToList() }),
                }));
            }
        }
        return output;
    }

    static List<Section> LooksSections(Ctx c, string tab, CreatorPresets presets)
    {
        if (tab == "library") return new() { new Section.Library("library") };
        var frame = c.Look.Person.Frame;
        var list = presets.Styled.Where((s) => s.Frames == null || s.Frames.Contains(frame)).ToList();
        var where = c.Ui.StyledWhere;
        return new()
        {
            new Section.Segmented("styled-where", T.StyledApplyTo, new[] { new OptionVM("all", T.StyledAll, where == "all"), new OptionVM("here", T.StyledHere, where == "here") },
                (id) => new VmAction { Ui = new UiPatch { StyledWhere = id } }),
            new Section.Presets("presets:styled", TABS["looks"][0].Label, list.Select((s) => new PresetVM(s.Id, s.Label, s.Id == c.Ui.StyledLast, new OrderedMap<double>(), frame)).ToList(),
                false, (id) =>
                {
                    var styled = list.FirstOrDefault((s) => s.Id == id);
                    if (styled == null) return VmAction.NONE;
                    return StyledAction(styled, c.Look, c.Wearing, where) with { Ui = new UiPatch { StyledLast = styled.Id } };
                }, T.PresetsNone),
        };
    }

    /// <summary>Put a styled look on (everywhere it has an outfit for, or on the outfit on show), and say where it went.</summary>
    static VmAction StyledAction(StyledLook styled, LookV2 look, Wearing at, string where)
    {
        var output = Ops(Edit(new LookEdit.Styled(styled, where == "all" ? null : at)));
        if (where != "all") return output with { Toast = T.Fmt(T.StyledAppliedHere, OCCASION_LABELS[at.Occasion]) };
        var covered = LookSlots.OCCASIONS.Where((o) => styled.Outfits.Get(o) != null).ToList();
        if (covered.Count == 0) return output with { Toast = T.StyledAppliedHair };
        // (A look made for Dressy and Going out changes nothing on Everyday but the hair: show where it went.)
        var go = covered.Contains(at.Occasion) ? at.Occasion : covered[0];
        var first = look.Outfits.Get(go)?.FirstOrDefault();
        return output with
        {
            View = go != at.Occasion && first != null ? new ViewPatch { Occasion = go, Outfit = first.Id } : null,
            Toast = T.Fmt(T.StyledApplied, string.Join(", ", covered.Select((o) => OCCASION_LABELS[o]))),
        };
    }

    /// <summary>Does a slot have anything to choose (besides "none") for this player?</summary>
    static bool SlotHasItems(Catalogue? cat, string slot, bool dev) => cat == null || cat.SlotItems(slot).Any((it) => !it.None && Shown(it, dev));

    /// <summary>
    /// Is a tab shown for this person (live content, frame)? A tab whose every slot is still empty
    /// (nothing live to choose) is hidden outside dev mode.
    /// </summary>
    public static bool TabVisible(LookV2 look, bool dev, Catalogue? cat, string zone, string tab)
    {
        if (!dev)
        {
            IReadOnlyList<string>? slots =
                zone == "extras" ? (EXTRA_TABS.TryGetValue(tab, out var rows) ? rows.SelectMany((r) => r.Right != null ? new[] { r.Left, r.Right } : new[] { r.Left }).ToList() : null)
                : zone == "makeup" ? (MAKEUP_TABS.TryGetValue(tab, out var layers) ? layers : null)
                : zone == "skin" && tab == "tattoo" ? new[] { "tattoo" }
                : zone == "clothes" && tab == "legwear" ? new[] { "socks", "tights" }
                : null;
            if (slots != null && !slots.Any((s) => SlotHasItems(cat, s, dev))) return false;
        }
        if (zone == "body")
        {
            if (tab is "build" or "presets") return true;
            return VisibleShapes(GroupKeys(new[] { tab }), look.Person.Frame, dev).Count > 0;
        }
        if (zone == "face" && tab != "presets" && tab != "eyes")
            return VisibleShapes(GroupKeys(FACE_TAB_GROUPS.TryGetValue(tab, out var g) ? g : Array.Empty<string>()), look.Person.Frame, dev).Count > 0;
        return true;
    }
}
