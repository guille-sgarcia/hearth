using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Action = System.Action;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>
/// session.ts: a draft of the household's members (deep copies; the world is untouched until Done),
/// every change an undo step, hover/drag previews outside history, and the validated members on commit.
/// </summary>
public sealed class CreatorSession : ISession
{
    public static readonly View DEFAULT_VIEW = new(0, "body", "shape", "everyday", "everyday-1", "person", false, "full", false);

    static readonly IReadOnlyDictionary<string, string> EDIT_LABELS = new Dictionary<string, string>
    {
        ["shape"] = "Shape", ["shapes"] = "Shape", ["frame"] = "Frame", ["wearPref"] = "Clothing pool", ["skin"] = "Skin", ["eyes"] = "Eyes",
        ["hair"] = "Hair", ["hairColor"] = "Hair colour", ["brows"] = "Brows", ["facialHair"] = "Facial hair", ["makeup"] = "Makeup",
        ["detail"] = "Skin detail", ["tattoo"] = "Tattoo", ["piercing"] = "Piercing", ["wear"] = "Clothes", ["acc"] = "Accessory",
        ["colour"] = "Colour", ["variant"] = "Style", ["amount"] = "Amount", ["outfitAdd"] = "Add outfit", ["outfitRemove"] = "Remove outfit",
        ["outfitMove"] = "Move outfit", ["outfitRename"] = "Rename outfit", ["outfitPut"] = "Outfit", ["styled"] = "Styled look", ["replace"] = "Whole look",
    };

    /// <summary>The edit's `k` in the TypeScript union.</summary>
    public static string KindOf(LookEdit e) => e is LookEdit.TattooAt ? "tattoo" : char.ToLowerInvariant(e.GetType().Name[0]) + e.GetType().Name[1..];

    public static string OpLabel(Op op) => op switch
    {
        Op.Edit edit => EDIT_LABELS[KindOf(edit.Value)],
        Op.Randomize => "Shuffle",
        Op.MemberOp m => m.Kind == "add" ? "Add person" : m.Kind == "remove" ? "Remove person" : "Copy person",
        Op.Name => "Name",
        Op.Story => "Story",
        _ => "View",
    };

    static string[] Occ(Wearing? scope) => scope == null ? Array.Empty<string>() : new[] { $"occasion:{scope.Occasion}" };

    /// <summary>Keys an edit touches: shape keys, `occasion:&lt;o&gt;` for outfit-owned changes, slot paths.</summary>
    public static List<string> TouchedBy(LookEdit e) => e switch
    {
        LookEdit.Shape s => new() { s.Key },
        LookEdit.Shapes s => s.Patch.Keys.ToList(),
        LookEdit.Wear w => new() { $"{w.At.Occasion}/{w.At.Outfit}/{w.Slot}", $"occasion:{w.At.Occasion}" },
        LookEdit.Acc a => new() { $"{a.At.Occasion}/{a.At.Outfit}/{a.Slot}", $"occasion:{a.At.Occasion}" },
        LookEdit.Hair h => h.Scope == null ? new() { "hair" } : new List<string> { $"{h.Scope.Occasion}/{h.Scope.Outfit}/hair" }.Concat(Occ(h.Scope)).ToList(),
        LookEdit.Makeup m => m.Scope == null ? new() { "makeup" } : new List<string> { $"{m.Scope.Occasion}/{m.Scope.Outfit}/makeup" }.Concat(Occ(m.Scope)).ToList(),
        LookEdit.Colour c => AtKeys(c.At),
        LookEdit.Variant v => AtKeys(v.At),
        LookEdit.Amount a => AtKeys(a.At),
        LookEdit.OutfitAdd o => new() { $"occasion:{o.Occasion}" },
        LookEdit.OutfitRemove o => new() { $"occasion:{o.Occasion}" },
        LookEdit.OutfitMove o => new() { $"occasion:{o.Occasion}" },
        LookEdit.OutfitRename o => new() { $"occasion:{o.Occasion}" },
        LookEdit.OutfitPut o => new() { $"occasion:{o.Occasion}" },
        LookEdit.Styled s => s.Where == null
            ? new List<string> { "styled" }.Concat(s.Value.Outfits.Keys.Select((o) => $"occasion:{o}")).ToList()
            : new() { "styled", $"occasion:{s.Where.Occasion}" },
        _ => new() { KindOf(e) },
    };

    static List<string> AtKeys(SlotAddress at) =>
        at.Scope == null ? new() { at.Slot } : new List<string> { $"{at.Scope.Occasion}/{at.Scope.Outfit}/{at.Slot}" }.Concat(Occ(at.Scope)).ToList();

    /// <summary>Is a hover preview from a to b cheap enough now (a previewable stage the figure has a fast path for)?</summary>
    public static bool PreviewAllowed(Appearance a, Appearance b)
    {
        var stage = Stages.ChangeStage(a.ToRender(), b.ToRender());
        return stage == null || (Stages.PREVIEWABLE.Contains(stage) && Support.LIVE_FAST.Contains(stage));
    }

    static readonly IReadOnlyList<string> NO_MARKS = Array.Empty<string>();

    static IReadOnlyList<string> Marked(Member m, IReadOnlyList<string> keys)
    {
        var have = m.Touched ?? NO_MARKS;
        var fresh = keys.Where((k, i) => !have.Contains(k) && keys.ToList().IndexOf(k) == i).ToList();
        return fresh.Count > 0 ? have.Concat(fresh).ToList() : have;
    }

    static int At(Draft d) => (int)Math.Max(0, Math.Min(d.View.Member, d.Members.Count - 1));

    static List<Outfit> OutfitsAt(LookV2 look, string occasion) => look.Outfits.Get(occasion) ?? new List<Outfit>();

    /// <summary>Point the view's outfit at one the member has.</summary>
    static Draft SettleView(Draft d)
    {
        if (d.Members.Count == 0) return d;
        var m = d.Members[At(d)];
        var list = OutfitsAt(m.Look, d.View.Occasion);
        if (list.Any((o) => o.Id == d.View.Outfit)) return d;
        var everyday = OutfitsAt(m.Look, "everyday");
        var outfit = list.Count > 0 ? list[0].Id : everyday.Count > 0 ? everyday[0].Id : d.View.Outfit;
        return d with { View = d.View with { Outfit = outfit } };
    }

    readonly History<Draft> history;
    readonly List<Action<Draft>> subs = new();
    LookV2? preview;
    double addSeed;
    (IReadOnlyList<string> List, IReadOnlySet<string> Set)? touchedCache;
    (LookV2 Look, string Occasion, string Outfit, Appearance Render)? cache;
    readonly Catalogue? cat;

    public CreatorSession(IReadOnlyList<Member> members, int? focus = null, int? limit = null, Catalogue? cat = null)
    {
        if (members.Count == 0) throw new InvalidOperationException("A session needs at least one member");
        this.cat = cat;
        var f = Math.Max(0, Math.Min(focus ?? 0, members.Count - 1));
        var first = members[f];
        var start = new Draft(members.Select((m) => m.DeepCopy()).ToList(),
            DEFAULT_VIEW with { Member = f, Occasion = first.Wearing.Occasion, Outfit = first.Wearing.Outfit });
        history = new History<Draft>(SettleView(start), limit ?? History<Draft>.HISTORY_LIMIT);
        addSeed = 0x5eed + members.Count * 7919;
    }

    void Emit()
    {
        var d = history.Present();
        foreach (var fn in subs.ToList()) fn(d);
    }

    Draft Apply(Draft d, Op op)
    {
        var i = At(d);
        var m = d.Members[i];
        switch (op)
        {
            case Op.Edit edit:
            {
                var look = CreatorDraft.Edit(m.Look, edit.Value, cat);
                // An edit that changes nothing is no step.
                if (ReferenceEquals(look, m.Look) || JsJson.Stringify(look) == JsJson.Stringify(m.Look)) return d;
                var members = d.Members.ToList();
                members[i] = m with { Look = look, Touched = Marked(m, TouchedBy(edit.Value)) };
                return SettleView(new Draft(members, d.View));
            }
            case Op.Randomize r:
            {
                var wearing = new Wearing { Occasion = d.View.Occasion, Outfit = d.View.Outfit };
                var keep = new HashSet<string>(r.Keep ?? Array.Empty<string>());
                var look = CreatorDraft.Shuffle(m.Look, new HashSet<string>(r.Parts), wearing, r.Seed, cat, keep);
                var keys = r.Parts.Select((part) => $"random:{part}").ToList();
                if (r.Parts.Contains("outfits")) keys.AddRange(m.Look.Outfits.Keys.Select((o) => $"occasion:{o}"));
                if (r.Parts.Contains("currentOutfit") && !keep.Contains("currentOutfit")) keys.Add($"occasion:{d.View.Occasion}");
                var members = d.Members.ToList();
                members[i] = m with { Look = look, Touched = Marked(m, keys) };
                return SettleView(new Draft(members, d.View));
            }
            case Op.MemberOp mo:
            {
                var members = d.Members.ToList();
                if (mo.Kind == "remove")
                {
                    var index = mo.Index ?? i;
                    // A person already living in the world is not removed here; only new ones can be.
                    if (members.Count <= 1 || index < 0 || index >= members.Count || members[index].AgentId != null) return d;
                    members.RemoveAt(index);
                    var member = Math.Min(index <= d.View.Member ? Math.Max(0, d.View.Member - 1) : d.View.Member, members.Count - 1);
                    var w = members[(int)member].Wearing;
                    return SettleView(new Draft(members, d.View with { Member = member, Occasion = w.Occasion, Outfit = w.Outfit }));
                }
                Member added;
                if (mo.Kind == "duplicate")
                {
                    var srcIndex = mo.Index ?? i;
                    var src = srcIndex >= 0 && srcIndex < members.Count ? members[srcIndex] : m;
                    added = src.DeepCopy() with { AgentId = null, First = src.First };
                }
                else
                {
                    var look = mo.Look != null ? JsJson.CloneExact(mo.Look) : CreatorDraft.FreshLook(m.Look.Person.Frame, addSeed++, cat, string.Join(",", members.Select((one) => one.AgentId ?? one.First)));
                    var everyday = OutfitsAt(look, "everyday");
                    added = new Member { AgentId = null, First = "", Family = m.Family, Look = look, Wearing = new Wearing { Occasion = "everyday", Outfit = everyday.Count > 0 ? everyday[0].Id : "everyday-1" } };
                }
                added.Look.Person.Head ??= Heads.New(FormattableString.Invariant($"made-{addSeed}-{members.Count}"), added.Look.Person.Frame);
                members.Add(added);
                return SettleView(new Draft(members, d.View with { Member = members.Count - 1, Occasion = added.Wearing.Occasion, Outfit = added.Wearing.Outfit }));
            }
            case Op.Name n:
            {
                var members = d.Members.ToList();
                members[i] = m with { First = n.First ?? m.First, Family = n.Family ?? m.Family };
                return new Draft(members, d.View);
            }
            case Op.Story st:
            {
                var story = st.Value == null || st.Value.IsEmpty ? null : st.Value;
                if (Equals(story, m.Story) || (story != null && m.Story != null && SameStory(story, m.Story))) return d;
                var members = d.Members.ToList();
                members[i] = m with { Story = story };
                return new Draft(members, d.View);
            }
            case Op.ViewOp vo:
            {
                var p = vo.View;
                var view = d.View with
                {
                    Member = p.Member ?? d.View.Member, Zone = p.Zone ?? d.View.Zone, Tab = p.Tab ?? d.View.Tab, Occasion = p.Occasion ?? d.View.Occasion,
                    Outfit = p.Outfit ?? d.View.Outfit, Scope = p.Scope ?? d.View.Scope, Sculpt = p.Sculpt ?? d.View.Sculpt,
                    Framing = p.Framing ?? d.View.Framing, Profile = p.Profile ?? d.View.Profile,
                };
                view = view with { Member = Math.Max(0, Math.Min(view.Member, d.Members.Count - 1)) };
                if (p.Member != null && p.Member != d.View.Member && p.Occasion == null)
                {
                    var w = d.Members[(int)view.Member].Wearing;
                    view = view with { Occasion = w.Occasion, Outfit = w.Outfit };
                }
                if (p.Occasion != null && p.Outfit == null && p.Occasion != d.View.Occasion)
                {
                    var list = OutfitsAt(d.Members[(int)view.Member].Look, view.Occasion);
                    view = view with { Outfit = list.Count > 0 ? list[0].Id : view.Outfit };
                }
                if ((p.Zone != null || p.Tab != null) && p.Framing == null) view = view with { Framing = Framings.FramingFor(view.Zone, view.Tab) };
                return SettleView(new Draft(d.Members, view));
            }
        }
        throw new ArgumentException("unknown op");
    }

    static bool SameStory(Backstory a, Backstory b) =>
        a.Want == b.Want && a.WantTarget == b.WantTarget && a.Traits.SequenceEqual(b.Traits) && a.Fears.SequenceEqual(b.Fears) &&
        a.Ties.SequenceEqual(b.Ties) && a.Memories.SequenceEqual(b.Memories);

    public Draft Draft() => history.Present();

    public void Dispatch(Op op, string? group = null)
    {
        var before = history.Present();
        if (op is Op.ViewOp)
        {
            var next = Apply(before, op);
            if (next.View.Member != before.View.Member)
            {
                preview = null;
                // Nudges of one member never merge into the same undo step as nudges of another.
                history.EndGroup();
            }
            history.Set(next);
            Emit();
            return;
        }
        preview = null;
        var after = Apply(before, op);
        if (ReferenceEquals(after, before))
        {
            Emit();
            return;
        }
        history.Push(OpLabel(op), after, group);
        Emit();
    }

    public void EndGroup() => history.EndGroup();

    public void Preview(LookV2? look)
    {
        if (ReferenceEquals(look, preview)) return;
        preview = look;
        Emit();
    }

    public void Undo()
    {
        preview = null;
        if (history.Undo()) Emit();
    }

    public void Redo()
    {
        preview = null;
        if (history.Redo()) Emit();
    }

    public bool CanUndo() => history.CanUndo();
    public bool CanRedo() => history.CanRedo();
    public string? UndoLabel() => history.UndoLabel();
    public string? RedoLabel() => history.RedoLabel();
    public bool Dirty() => history.Depth() > 0 || history.Trimmed();

    public IReadOnlySet<string> Touched()
    {
        var d = history.Present();
        var list = d.Members[At(d)].Touched ?? NO_MARKS;
        if (touchedCache == null || !ReferenceEquals(touchedCache.Value.List, list)) touchedCache = (list, new HashSet<string>(list));
        return touchedCache.Value.Set;
    }

    public (LookV2 Look, Wearing Wearing, Appearance Render) Current()
    {
        var d = history.Present();
        var m = d.Members[At(d)];
        var look = preview ?? m.Look;
        var wearing = new Wearing { Occasion = d.View.Occasion, Outfit = d.View.Outfit };
        if (cache == null || !ReferenceEquals(cache.Value.Look, look) || cache.Value.Occasion != wearing.Occasion || cache.Value.Outfit != wearing.Outfit)
            cache = (look, wearing.Occasion, wearing.Outfit, CreatorDraft.Project(look, wearing, cat));
        return (look, wearing, cache.Value.Render);
    }

    public Action Subscribe(Action<Draft> fn)
    {
        subs.Add(fn);
        return () => subs.Remove(fn);
    }

    public List<Member> Commit() => history.Present().Members.Select((m) => CreatorDraft.Validated(m.DeepCopy(), cat)).ToList();
}
