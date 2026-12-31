using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using static Hearth.Core.Creator.CreatorLabels;
using T = Hearth.Core.Creator.CreatorText;

namespace Hearth.Core.Creator;

public static partial class CreatorVM
{
    // ── library and resets ──

    /// <summary>
    /// A saved style, ready for "Apply to": on "here" a style saved from another occasion puts its
    /// outfit on the outfit on show (the look model would otherwise find no outfit for this occasion).
    /// </summary>
    static StyledLook SavedStyled(SavedLook e, Wearing at, string where)
    {
        var styled = JsJson.CloneExact(e.Styled!);
        if (where == "here" && styled.Outfits.Get(at.Occasion) == null && styled.Outfits.Get("everyday") == null)
        {
            var only = LookSlots.OCCASIONS.Select((o) => styled.Outfits.Get(o)).FirstOrDefault((o) => o != null);
            if (only != null) styled.Outfits = new OrderedMap<OutfitPart> { [at.Occasion] = only };
        }
        return styled;
    }

    /// <summary>The op a saved look applies to the current member (`where`: the Looks tab's "Apply to", "all" or "here").</summary>
    public static Op? ApplySavedOp(SavedLook e, LookV2 look, Wearing at, bool asNewMember = false, string where = "all")
    {
        if (e.Kind == "person")
            return asNewMember ? new Op.MemberOp("add", null, JsJson.CloneExact(e.Look!)) : Edit(new LookEdit.Replace(JsJson.CloneExact(e.Look!)));
        if (e.Kind == "outfit")
        {
            var replace = e.Occasion == at.Occasion ? at.Outfit : null;
            return Edit(new LookEdit.OutfitPut(e.Occasion!, JsJson.CloneExact(e.Outfit!), replace));
        }
        return Edit(new LookEdit.Styled(SavedStyled(e, at, where), where == "all" ? null : at));
    }

    /// <summary>
    /// What "Use" on a saved look does: the op, plus where the view goes and what the toast says. A
    /// saved outfit for another occasion is added there and shown; when that occasion already has
    /// the most outfits it is refused, and the toast says so.
    /// </summary>
    public static VmAction ApplySavedAction(SavedLook e, LookV2 look, Wearing at, bool asNewMember = false, string where = "all")
    {
        if (e.Kind == "styled") return StyledAction(SavedStyled(e, at, where), look, at, where);
        if (e.Kind == "outfit" && e.Occasion != at.Occasion)
        {
            if ((look.Outfits.Get(e.Occasion!)?.Count ?? 0) >= LookSlots.MAX_OUTFITS)
                return new VmAction { Toast = T.Fmt(T.LibOutfitsFull, OCCASION_LABELS[e.Occasion!], LookSlots.MAX_OUTFITS) };
            var op = ApplySavedOp(e, look, at);
            return op != null ? new VmAction { Ops = new[] { op }, SelectNew = e.Occasion, Toast = T.Fmt(T.LibOutfitAdded, OCCASION_LABELS[e.Occasion!]) } : VmAction.NONE;
        }
        var o = ApplySavedOp(e, look, at, asNewMember, where);
        return o != null ? new VmAction { Ops = new[] { o } } : VmAction.NONE;
    }

    /// <summary>The current look with one part put back to how it was when the creator opened.</summary>
    public static LookV2 ResetPart(LookV2 cur, LookV2 init, string part, Wearing at)
    {
        var next = JsJson.CloneExact(cur);
        var p = next.Person;
        var q = init.Person;
        T2 Copy<T2>(T2 v) where T2 : class => JsJson.CloneExact(v);
        void Keys(IEnumerable<string> keys)
        {
            foreach (var k in keys) if (q.Shape.TryGetValue(k, out var v)) p.Shape[k] = v;
        }
        switch (part)
        {
            case "body": Keys(ShapeKeys.BODY_KEYS); break;
            case "face": Keys(ShapeKeys.FACE_KEYS); p.Head = q.Head; break;
            case "eyeShape":
                Keys(ShapeKeys.ShapesIn("eyes"));
                if (Heads.Read(p.Head) is { } now && Heads.Read(q.Head) is { } then) { now[Heads.EYES] = then[Heads.EYES]; p.Head = Heads.Write(now); }
                break;
            case "skin": p.Skin = Copy(q.Skin); break;
            case "eyes": p.Eyes = Copy(q.Eyes); break;
            case "hair": p.Hair = Copy(q.Hair); p.HairColor = Copy(q.HairColor); break;
            case "brows": p.Brows = Copy(q.Brows); break;
            case "facialHair": p.FacialHair = q.FacialHair == null ? null : Copy(q.FacialHair); break;
            case "makeup": p.Makeup = Copy(q.Makeup); break;
            case "details": p.Details = Copy(q.Details); break;
            case "tattoos": p.Tattoos = Copy(q.Tattoos); break;
            case "piercings": p.Piercings = Copy(q.Piercings); break;
            case "outfits": next.Outfits = Copy(init.Outfits); break;
            case "accessories":
            case "currentOutfit":
            {
                var list = next.Outfits[at.Occasion];
                var i = list.FindIndex((o) => o.Id == at.Outfit);
                var was = init.Outfits.Get(at.Occasion)?.FirstOrDefault((o) => o.Id == at.Outfit);
                if (i >= 0 && was != null)
                {
                    if (part == "accessories")
                    {
                        var o = (Outfit)list[i].ShallowCopy();
                        o.Acc = Copy(was.Acc);
                        list[i] = o;
                    }
                    else list[i] = Copy(was);
                }
                break;
            }
        }
        return next;
    }

    static bool SameJson<TV>(TV a, TV b) => JsJson.Stringify(a) == JsJson.Stringify(b);

    // ── the whole shell ──
    public static ShellVM BuildVM(Draft draft, SessionFlags flags, UiState ui, VMContext ctx)
    {
        var view = draft.View;
        var at = (int)Math.Min(view.Member, draft.Members.Count - 1);
        var member = draft.Members[at];
        var look = member.Look;
        var wearing = new Wearing { Occasion = view.Occasion, Outfit = view.Outfit };
        var outfit = LookProject.OutfitOf(look, wearing);
        var worn = new Wearing { Occasion = wearing.Occasion, Outfit = outfit.Id };
        var c = new Ctx(look, worn, outfit, view, ctx.Cat, ctx.Dev,
            view.Scope == "outfit" ? new Wearing { Occasion = wearing.Occasion, Outfit = outfit.Id } : null, ui);
        var zone = view.Zone;
        var visibleTabs = TABS[zone].Where((t) => TabVisible(look, ctx.Dev, ctx.Cat, zone, t.Id)).ToList();
        var tab = visibleTabs.Any((t) => t.Id == view.Tab) ? view.Tab : visibleTabs[0].Id;

        List<Section> sections = zone switch
        {
            "body" => BodySections(c, tab, ctx.Presets),
            "face" => FaceSections(c, tab, ctx.Presets),
            "hair" => HairSections(c, tab),
            "skin" => SkinSections(c, tab),
            "makeup" => MakeupSections(c, tab),
            "clothes" => ClothesSections(c, tab),
            "extras" => ExtrasSections(c, tab),
            "story" => StorySections(draft, at, tab, ctx.Neighbours),
            _ => LooksSections(c, tab, ctx.Presets),
        };

        var part = PartFor(zone, tab);
        var parts = PartsFor(zone, tab);
        var locked = parts.Count > 0 && parts.All((p) => ui.Locks.Contains(p));
        var init = at < ctx.Initial.Count ? ctx.Initial[at] : null;
        var resetLook = parts.Count > 0 && init != null ? parts.Aggregate(look, (l, p) => ResetPart(l, init, p, c.Wearing)) : null;
        var canReset = resetLook != null && !SameJson(resetLook, look);
        var firstTiles = sections.OfType<Section.Tiles>().FirstOrDefault((s) => s.Filterable);
        var filters = firstTiles != null ? FiltersOf(c, firstTiles.Slot) : null;
        var tabLabel = visibleTabs.FirstOrDefault((t) => t.Id == tab)?.Label ?? "";

        var drawer = new DrawerVM(zone, tab, tabLabel, T.ZoneNames[zone], part, locked, canReset,
            parts.Count > 0 ? (seed) => new VmAction { Ops = new Op[] { new Op.Randomize(parts, seed, KeepOp(ui.Locks, parts)) } }
                : zone == "story" ? (seed) => Ops(new Op.Story(SuggestStory(draft, at, ctx.Neighbours, seed)))
                : null,
            canReset && resetLook != null ? Ops(Edit(new LookEdit.Replace(resetLook))) : null,
            parts.Count > 0
                ? new VmAction { Ui = new UiPatch { Locks = locked ? ui.Locks.Where((p) => !parts.Contains(p)).ToList() : ui.Locks.Concat(parts.Where((p) => !ui.Locks.Contains(p))).ToList() } }
                : null,
            filters, sections);

        var stripShown = zone == "clothes" || (zone == "extras" && tab != "piercings") || ((zone == "hair" || zone == "makeup") && view.Scope == "outfit");
        var top = TopOf(draft, flags, at, look);

        var outfitColours = new List<string>();
        foreach (var pick in outfit.Wear.Values.Concat(outfit.Acc.Values))
        {
            if (pick == null || !ctx.Cat.ById.TryGetValue(pick.Id, out var it)) continue;
            foreach (var ch in it.Channels)
            {
                var hex = LookProject.PickColour(pick, ch.Id, it);
                if (!string.IsNullOrEmpty(hex) && !outfitColours.Contains(Lower(hex))) outfitColours.Add(Lower(hex));
            }
        }

        return new ShellVM(
            top,
            T.ZoneNames.Keys.Select((z, i) => new ZoneVM(z, T.ZoneNames[z], z == zone, (i + 1).ToString())).ToList(),
            visibleTabs.Select((t) => new TabVM(t.Id, t.Label, t.Id == tab)).ToList(),
            drawer,
            stripShown ? StripOf(c) : null,
            FramingFor(zone, tab),
            outfitColours,
            new ShuffleVM(
                LookRandom.RANDOM_PARTS.Select((p) => new ShufflePartVM(p, PART_LABELS[p], ui.ShuffleParts.Contains(p) && !ui.Locks.Contains(p), ui.Locks.Contains(p))).ToList(),
                (seed) =>
                {
                    var run = ui.ShuffleParts.Where((p) => !ui.Locks.Contains(p)).ToList();
                    return run.Count > 0 ? new VmAction { Ops = new Op[] { new Op.Randomize(run, seed, KeepOp(ui.Locks, run)) } } : VmAction.NONE;
                }),
            (z) =>
            {
                var tabs = TABS[z].Where((t) => TabVisible(look, ctx.Dev, ctx.Cat, z, t.Id)).ToList();
                ui.LastTab.TryGetValue(z, out var want);
                var t = tabs.FirstOrDefault((x) => x.Id == want)?.Id ?? tabs[0].Id;
                return new VmAction { View = new ViewPatch { Zone = z, Tab = t, Framing = FramingFor(z, t) }, Ui = new UiPatch { LastTab = With(ui.LastTab, zone, tab) } };
            },
            (t) => new VmAction { View = new ViewPatch { Tab = t, Framing = FramingFor(zone, t) } });
    }

    static FiltersVM FiltersOf(Ctx c, string slot)
    {
        var f = c.Ui.Filters;
        var owner = SlotRules.SLOT_RULES[slot].Owner;
        var q = new ItemQuery { Slot = slot, LiveOnly = !c.Dev };
        if (owner == "outfit")
        {
            q.Occasion = c.Wearing.Occasion;
            q.Everything = f.Everything;
        }
        var cnt = Counts(c.Cat, q);
        // (The TypeScript looks the counts up by the bare value, which facetCounts never returns, so it
        // shows none; here the group-prefixed key is used, so each option shows how many it would leave.)
        double? Count(string group, string id) => cnt != null && cnt.TryGetValue($"{group}:{id}", out var n) ? n : null;
        var items = c.Cat.SlotItems(slot).Where((it) => !it.None && Shown(it, c.Dev)).ToList();
        var facets = new HashSet<string>(items.SelectMany((it) => it.Facets ?? new List<string>()));
        var moods = items.SelectMany((it) => it.Moods).Distinct().ToList();
        var groups = new List<FilterGroupVM>();
        if (slot == "hair")
        {
            void Add(string label, string[] list)
            {
                var opts = list.Where(facets.Contains).ToList();
                if (opts.Count > 0) groups.Add(new FilterGroupVM("facet", label, opts.Select((x) => new FilterOptionVM(x, FACET_LABELS[x], f.Facets.Contains(x), Count("facet", x))).ToList()));
            }
            Add(T.LengthLabel, new[] { "short", "medium", "long" });
            Add(T.TextureLabel, new[] { "straight", "wavy", "curly", "coily" });
            Add(T.OtherLabel, new[] { "tied", "hatSafe" });
        }
        else
        {
            var opts = new[] { "plain", "pattern", "warm", "cool" }.Where(facets.Contains).ToList();
            if (opts.Count > 0) groups.Add(new FilterGroupVM("facet", T.OtherLabel, opts.Select((x) => new FilterOptionVM(x, FACET_LABELS[x], f.Facets.Contains(x), Count("facet", x))).ToList()));
        }
        groups.Add(new FilterGroupVM("lean", T.LeanLabel, new[] { "fem", "masc" }.Select((l) => new FilterOptionVM(l, l == "fem" ? T.LeanFem : T.LeanMasc, f.Lean == l)).ToList()));
        if (moods.Count > 1) groups.Add(new FilterGroupVM("mood", T.MoodsLabel, moods.Select((m) => new FilterOptionVM(m, MOOD_LABELS[m], f.Moods.Contains(m), Count("mood", m))).ToList()));
        if (slot != "hair")
            groups.Add(new FilterGroupVM("family", T.ColourLabel, FAMILY_LABELS.Keys.Select((x) => new FilterOptionVM(x, FAMILY_LABELS[x], f.Family == x, null, FAMILY_HEX[x])).ToList()));
        var active = (f.Lean != null ? 1 : 0) + f.Moods.Count + f.Facets.Count + (f.Family != null ? 1 : 0) + (f.Everything ? 1 : 0);
        return new FiltersVM(f.Text, active, owner == "outfit" ? f.Everything : null, groups);
    }

    /// <summary>Toggle a filter option in a FilterState (pure; used by the filter popover).</summary>
    public static FilterState ToggleFilter(FilterState f, string group, string id) => group switch
    {
        "lean" => f with { Lean = f.Lean == id ? null : id },
        "family" => f with { Family = f.Family == id ? null : id },
        "mood" => f with { Moods = f.Moods.Contains(id) ? f.Moods.Where((m) => m != id).ToList() : f.Moods.Append(id).ToList() },
        "facet" => f with { Facets = f.Facets.Contains(id) ? f.Facets.Where((m) => m != id).ToList() : f.Facets.Append(id).ToList() },
        _ => f,
    };

    static StripVM StripOf(Ctx c)
    {
        var look = c.Look;
        var occ = c.Wearing.Occasion;
        var list = look.Outfits[occ];
        var index = Math.Max(0, list.FindIndex((o) => o.Id == c.Outfit.Id));
        string NameOf(Outfit o, int i) => !string.IsNullOrWhiteSpace(o.Name) ? o.Name.Trim() : T.Fmt(T.Outfit, i + 1);
        VmAction Select(string occasion, string? id)
        {
            var target = look.Outfits[occasion].FirstOrDefault((o) => o.Id == id) ?? look.Outfits[occasion][0];
            return new VmAction { View = new ViewPatch { Occasion = occasion, Outfit = target.Id } };
        }
        return new StripVM(
            LookSlots.OCCASIONS.Select((o) => new OccasionVM(o, OCCASION_LABELS[o], o == occ,
                look.Outfits[o].Select((x, i) => new OutfitPipVM(x.Id, (i + 1).ToString(), NameOf(x, i), o == occ && x.Id == c.Outfit.Id, i == 0, i)).ToList())).ToList(),
            new StripCurrentVM(occ, c.Outfit.Id, NameOf(c.Outfit, index), index, list.Count),
            list.Count < LookSlots.MAX_OUTFITS, list.Count > LookSlots.MIN_OUTFITS, index == 0, look.Rotate,
            Select,
            (delta) =>
            {
                // walk through every outfit of every occasion in strip order
                var all = LookSlots.OCCASIONS.SelectMany((o) => look.Outfits[o].Select((x) => (O: o, x.Id))).ToList();
                var i = all.FindIndex((x) => x.O == occ && x.Id == c.Outfit.Id);
                var n = all[((i + delta) % all.Count + all.Count) % all.Count];
                return new VmAction { View = new ViewPatch { Occasion = n.O, Outfit = n.Id } };
            },
            (from, seed) => list.Count >= LookSlots.MAX_OUTFITS ? VmAction.NONE : new VmAction
            {
                Ops = new[] { Edit(new LookEdit.OutfitAdd(occ, from, new RngStream(seed).Next, from == "copy" ? c.Outfit.Id : null)) },
                SelectNew = occ,
            },
            () =>
            {
                if (list.Count <= LookSlots.MIN_OUTFITS) return VmAction.NONE;
                var neighbour = index + 1 < list.Count ? list[index + 1] : list[index - 1];
                return new VmAction { Ops = new[] { Edit(new LookEdit.OutfitRemove(occ, c.Outfit.Id)) }, View = new ViewPatch { Outfit = neighbour.Id } };
            },
            (name) => name.Trim() == (c.Outfit.Name ?? "").Trim() ? VmAction.NONE : Ops(Edit(new LookEdit.OutfitRename(occ, c.Outfit.Id, name.Trim()))),
            () => index == 0 ? VmAction.NONE : Ops(Edit(new LookEdit.OutfitMove(occ, c.Outfit.Id, 0))),
            (seed) => new VmAction { Ops = new Op[] { new Op.Randomize(new[] { "currentOutfit" }, seed, KeepOp(c.Ui.Locks, new[] { "currentOutfit" })) } },
            (r) => r == look.Rotate ? VmAction.NONE : Ops(Edit(new LookEdit.Replace(WithRotate(look, r)))));
    }

    static TopVM TopOf(Draft draft, SessionFlags flags, int at, LookV2 look)
    {
        var m = draft.Members[at];
        return new TopVM(
            draft.Members.Select((x, i) => new MemberVM(i, x.First, x.Family, Initials(x.First, x.Family), x.Look.Person.Skin.Tone, i == at, x.AgentId == null)).ToList(),
            m.First, m.Family, look.Person.Frame, look.Person.WearPref,
            flags.CanUndo, flags.CanRedo,
            flags.UndoLabel != null ? T.Fmt(T.UndoNamed, StepLabel(flags.UndoLabel)) : T.Undo,
            flags.RedoLabel != null ? T.Fmt(T.RedoNamed, StepLabel(flags.RedoLabel)) : T.Redo,
            flags.Dirty, draft.Members.Count > 1,
            (i) =>
            {
                if (i < 0 || i >= draft.Members.Count || i == at) return VmAction.NONE;
                var x = draft.Members[i];
                return new VmAction { View = new ViewPatch { Member = i, Occasion = x.Wearing.Occasion, Outfit = x.Wearing.Outfit } };
            },
            (copy) => new VmAction { Ops = new Op[] { new Op.MemberOp(copy ? "duplicate" : "add", copy ? at : null) } },
            (i) => draft.Members.Count > 1 ? new VmAction { Ops = new Op[] { new Op.MemberOp("remove", i) } } : VmAction.NONE,
            (first, family) =>
            {
                var f = first.Trim().Length > 0 ? first.Trim() : m.First;
                var g = family.Trim().Length > 0 ? family.Trim() : m.Family;
                return f == m.First && g == m.Family ? VmAction.NONE : new VmAction { Ops = new Op[] { new Op.Name(f, g) } };
            },
            (frame) => frame == look.Person.Frame ? VmAction.NONE : Ops(Edit(new LookEdit.Frame(frame, flags.Touched))),
            (pref) => pref == look.Person.WearPref ? VmAction.NONE : Ops(Edit(new LookEdit.WearPref(pref))));
    }
}

/// <summary>
/// library-panel.ts libraryEntries / forgetLibrary: the saved looks, read and validated once and kept
/// until the panel saves, deletes or imports (the drawer is rebuilt on every change).
/// </summary>
public static class CreatorLibrary
{
    sealed class Hit
    {
        public Catalogue Cat = null!;
        public List<SavedLook> Entries = null!;
    }

    static readonly ConditionalWeakTable<ILibraryStore, Hit> LOADED = new();

    public static List<SavedLook> Entries(ILibraryStore store, Catalogue cat)
    {
        if (LOADED.TryGetValue(store, out var hit) && ReferenceEquals(hit.Cat, cat)) return hit.Entries;
        List<SavedLook> entries;
        try
        {
            entries = LookLibrary.LoadLibrary(store, cat);
        }
        catch
        {
            entries = new List<SavedLook>();
        }
        LOADED.AddOrUpdate(store, new Hit { Cat = cat, Entries = entries });
        return entries;
    }

    /// <summary>Read the library again on the next call (after a write).</summary>
    public static void Forget(ILibraryStore store) => LOADED.Remove(store);
}
