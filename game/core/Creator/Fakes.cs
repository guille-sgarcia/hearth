using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Action = System.Action;

namespace Hearth.Core.Creator;

/// <summary>fakes.ts: a hand-built look (no catalogue needed), and fakes of the Session and Stage for UI work and its tests.</summary>
public static class Fakes
{
    static Outfit FakeOutfit(string occasion, string frame)
    {
        var barefoot = occasion == "sleep" || occasion == "swim";
        var dressy = occasion == "formal" || occasion == "party";
        var wear = new OrderedMap<Pick>
        {
            ["top"] = new Pick { Id = dressy ? "top.collar" : occasion == "swim" ? "top.tank" : "top.tee" },
            ["bottom"] = new Pick { Id = occasion is "sleep" or "swim" or "active" ? "bottom.shorts" : dressy ? "bottom.trousers" : "bottom.jeans" },
            ["shoes"] = new Pick { Id = barefoot ? "shoe.bare" : dressy && frame == "feminine" ? "shoe.heels" : "shoe.sneakers" },
        };
        return new Outfit { Id = $"{occasion}-1", Wear = wear, Acc = new() };
    }

    /// <summary>A complete, plausible LookV2 built by hand. Item ids follow the plan's v1 ids.</summary>
    public static LookV2 FakeLook(string frame = "feminine")
    {
        var d = Appearances.DEFAULT_APPEARANCE;
        var shape = new OrderedMap<double>();
        foreach (var key in ShapeKeys.SHAPE_KEYS) shape[key] = ShapeKeys.ShapeDefault(key);
        shape["weight"] = d.Weight;
        shape["muscle"] = d.Muscle;
        var outfits = new OrderedMap<List<Outfit>>();
        foreach (var o in LookSlots.OCCASIONS) outfits[o] = new List<Outfit> { FakeOutfit(o, frame) };
        var person = new PersonLook
        {
            Frame = frame,
            WearPref = frame,
            Shape = shape,
            Skin = new SkinTone { Tone = d.Skin, Shade = 0.5 },
            Eyes = new Eyes { Iris = d.Eye },
            Hair = new Pick { Id = frame == "feminine" ? "hair.long" : "hair.crop" },
            HairColor = new HairColor { Base = d.HairColor },
            Brows = new FollowPick { Id = "brow.natural", Follow = true },
            FacialHair = null,
            Makeup = new OrderedMap<Layer>
            {
                ["blush"] = new Layer { Id = "makeup.blush", Amount = d.Blush },
                ["liner"] = new Layer { Id = "makeup.liner", Amount = d.Liner },
                ["lips"] = new Layer { Id = "makeup.lips", Amount = d.LipTint, C = new OrderedMap<string> { ["primary"] = d.LipColor } },
            },
        };
        return new LookV2 { V = 2, Person = person, Outfits = outfits, Rotate = "first" };
    }

    public static Member FakeMember(string first = "Ada", string family = "Marsh", string frame = "feminine") =>
        new() { AgentId = null, First = first, Family = family, Look = FakeLook(frame), Wearing = new Wearing { Occasion = "everyday", Outfit = "everyday-1" } };

    /// <summary>A stand-in for wornLook: shape, frame, skin, eyes, hair colour and v1 hair style only.</summary>
    public static Appearance FakeRender(LookV2 look, Wearing? wearing = null)
    {
        var output = Appearance.FromRender(LookData.DEFAULT_RENDER.Clone((v) => v));
        var p = look.Person;
        output.Frame = p.Frame;
        foreach (var key in ShapeKeys.SHAPE_KEYS) if (p.Shape.TryGetValue(key, out var v)) output.Set(key, v);
        output.Skin = p.Skin.Tone;
        output.Set("skinShade", p.Skin.Shade);
        output.Eye = p.Eyes.Iris;
        output.HairColor = p.HairColor.Base;
        var style = p.Hair.Id.StartsWith("hair.", System.StringComparison.Ordinal) ? p.Hair.Id[5..] : p.Hair.Id;
        if (Appearances.HAIR_STYLES.Contains(style)) output.Hair = style;
        return output;
    }

    static double Clamp01(double v) => Math.Min(1, Math.Max(0, v));

    /// <summary>The few edits the fake can do itself when editLook refuses.</summary>
    static LookV2 FallbackEdit(LookV2 look, LookEdit e)
    {
        var next = JsJson.CloneExact(look);
        var p = next.Person;
        switch (e)
        {
            case LookEdit.Shape s: p.Shape[s.Key] = Clamp01(s.Value); break;
            case LookEdit.Shapes s:
                if (s.Reset != null)
                {
                    var keys = s.Reset == "body" ? ShapeKeys.BODY_KEYS : s.Reset == "face" ? ShapeKeys.FACE_KEYS
                        : ShapeKeys.SHAPE_KEYS.Where((k) => ShapeKeys.SHAPE_DEF.TryGetValue(k, out var def) && def.Group == s.Reset).ToArray();
                    foreach (var key in keys) p.Shape[key] = ShapeKeys.ShapeDefault(key);
                }
                foreach (var (key, value) in s.Patch) p.Shape[key] = Clamp01(value);
                break;
            case LookEdit.Frame f: p.Frame = f.Value; break;
            case LookEdit.WearPref w: p.WearPref = w.Pref; break;
            case LookEdit.Replace r: return JsJson.CloneExact(r.Look);
        }
        return next;
    }

    static LookV2 ApplyEdit(LookV2 look, LookEdit e)
    {
        try
        {
            return LookEdits.EditLook(look, e, LookData.CATALOGUE);
        }
        catch
        {
            return FallbackEdit(look, e);
        }
    }

    public static IEnumerable<string> FakeTouchedBy(LookEdit e) => e switch
    {
        LookEdit.Shape s => new[] { s.Key },
        LookEdit.Shapes s => s.Patch.Keys,
        LookEdit.Wear w => new[] { $"{w.At.Occasion}/{w.At.Outfit}/{w.Slot}", $"occasion:{w.At.Occasion}" },
        LookEdit.Acc a => new[] { $"{a.At.Occasion}/{a.At.Outfit}/{a.Slot}", $"occasion:{a.At.Occasion}" },
        LookEdit.Hair h => new[] { h.Scope == null ? "hair" : $"{h.Scope.Occasion}/{h.Scope.Outfit}/hair" },
        LookEdit.Makeup m => new[] { m.Scope == null ? "makeup" : $"{m.Scope.Occasion}/{m.Scope.Outfit}/makeup" },
        _ => new[] { CreatorSession.KindOf(e) },
    };

    /// <summary>An in-memory Session with real undo/redo, grouping, touched and dirty tracking; it records every op.</summary>
    public sealed class FakeSession : ISession
    {
        sealed class Step { public string Label = ""; public string? Group; public Draft Before = null!; public Draft After = null!; }

        static readonly View DEFAULT_VIEW = new(0, "body", "build", "everyday", "everyday-1", "person", false, "full", false);

        public readonly List<(Op Op, string? Group)> Ops = new();
        Draft state;
        readonly int limit;
        readonly List<Step> past = new(), future = new();
        string? openGroup;
        LookV2? preview;
        readonly HashSet<string> touched = new();
        readonly List<Action<Draft>> subs = new();
        int changes;

        public FakeSession(IReadOnlyList<Member>? members = null, int focus = 0, int limit = 200)
        {
            this.limit = limit;
            var list = (members ?? new[] { FakeMember() }).Select((m) => m.DeepCopy()).ToList();
            var view = DEFAULT_VIEW with { Member = focus };
            if (focus < list.Count) view = view with { Occasion = list[focus].Wearing.Occasion, Outfit = list[focus].Wearing.Outfit };
            state = new Draft(list, view);
        }

        void Emit() { foreach (var fn in subs.ToList()) fn(state); }
        static Member MemberAt(Draft d) => d.Members[(int)Math.Min(d.View.Member, d.Members.Count - 1)];

        Draft Apply(Draft d, Op op)
        {
            var members = d.Members.ToList();
            var view = d.View;
            var at = (int)Math.Min(view.Member, members.Count - 1);
            switch (op)
            {
                case Op.Edit e:
                    members[at] = members[at] with { Look = ApplyEdit(members[at].Look, e.Value) };
                    foreach (var key in FakeTouchedBy(e.Value)) touched.Add(key);
                    break;
                case Op.Randomize r:
                {
                    var look = JsJson.CloneExact(members[at].Look);
                    var rng = new RngStream(r.Seed);
                    foreach (var key in ShapeKeys.SHAPE_KEYS)
                    {
                        var isBody = ShapeKeys.BODY_KEYS.Contains(key);
                        if ((isBody && r.Parts.Contains("body")) || (!isBody && r.Parts.Contains("face")))
                            look.Person.Shape[key] = Clamp01(0.5 + (rng.Next() + rng.Next() - 1) * 0.4);
                    }
                    members[at] = members[at] with { Look = look };
                    break;
                }
                case Op.MemberOp m:
                    if (m.Kind == "add")
                    {
                        members.Add(FakeMember("New", MemberAt(d).Family) with { Look = m.Look != null ? JsJson.CloneExact(m.Look) : FakeLook() });
                        view = view with { Member = members.Count - 1 };
                    }
                    else if (m.Kind == "remove" && members.Count > 1)
                    {
                        members.RemoveAt(m.Index ?? at);
                        view = view with { Member = Math.Min(view.Member, members.Count - 1) };
                    }
                    else if (m.Kind == "duplicate")
                    {
                        members.Add(members[m.Index ?? at].DeepCopy() with { AgentId = null });
                        view = view with { Member = members.Count - 1 };
                    }
                    break;
                case Op.Name n:
                    members[at] = members[at] with { First = n.First ?? members[at].First, Family = n.Family ?? members[at].Family };
                    break;
                case Op.Story st:
                    members[at] = members[at] with { Story = st.Value == null || st.Value.IsEmpty ? null : st.Value };
                    break;
                case Op.ViewOp v:
                {
                    var p = v.View;
                    view = view with
                    {
                        Member = p.Member ?? view.Member, Zone = p.Zone ?? view.Zone, Tab = p.Tab ?? view.Tab, Occasion = p.Occasion ?? view.Occasion,
                        Outfit = p.Outfit ?? view.Outfit, Scope = p.Scope ?? view.Scope, Sculpt = p.Sculpt ?? view.Sculpt, Framing = p.Framing ?? view.Framing,
                        Profile = p.Profile ?? view.Profile,
                    };
                    break;
                }
            }
            return new Draft(members, view);
        }

        static string LabelOf(Op op) => op switch
        {
            Op.Edit e => CreatorSession.KindOf(e.Value),
            Op.MemberOp m => $"member {m.Kind}",
            Op.Randomize => "randomize",
            Op.Name => "name",
            Op.Story => "story",
            _ => "view",
        };

        public Draft Draft() => state;

        public void Dispatch(Op op, string? group = null)
        {
            Ops.Add((op, group));
            if (op is Op.ViewOp)
            {
                state = Apply(state, op);
                Emit();
                return;
            }
            preview = null;
            var after = Apply(state, op);
            var last = past.Count > 0 ? past[^1] : null;
            if (!string.IsNullOrEmpty(group) && openGroup == group && last != null && last.Group == group) last.After = after;
            else
            {
                past.Add(new Step { Label = LabelOf(op), Group = group, Before = state, After = after });
                if (past.Count > limit) past.RemoveAt(0);
            }
            openGroup = group;
            future.Clear();
            state = after;
            changes++;
            Emit();
        }

        public void EndGroup() => openGroup = null;

        public void Preview(LookV2? look)
        {
            preview = look;
            Emit();
        }

        public void Undo()
        {
            if (past.Count == 0) return;
            var step = past[^1];
            past.RemoveAt(past.Count - 1);
            future.Add(step);
            state = step.Before;
            openGroup = null;
            changes++;
            Emit();
        }

        public void Redo()
        {
            if (future.Count == 0) return;
            var step = future[^1];
            future.RemoveAt(future.Count - 1);
            past.Add(step);
            state = step.After;
            openGroup = null;
            changes++;
            Emit();
        }

        public bool CanUndo() => past.Count > 0;
        public bool CanRedo() => future.Count > 0;
        public string? UndoLabel() => past.Count > 0 ? past[^1].Label : null;
        public string? RedoLabel() => future.Count > 0 ? future[^1].Label : null;
        public bool Dirty() => changes > 0 && past.Count > 0;
        public IReadOnlySet<string> Touched() => touched;

        public (LookV2 Look, Wearing Wearing, Appearance Render) Current()
        {
            var look = preview ?? MemberAt(state).Look;
            var wearing = new Wearing { Occasion = state.View.Occasion, Outfit = state.View.Outfit };
            return (look, wearing, FakeRender(look, wearing));
        }

        public Action Subscribe(Action<Draft> fn)
        {
            subs.Add(fn);
            return () => subs.Remove(fn);
        }

        public List<Member> Commit() => state.Members.Select((m) => m.DeepCopy()).ToList();
    }

    /// <summary>A stage that draws nothing and records its calls: [method, ...args].</summary>
    public sealed class FakeStage
    {
        public readonly List<object?[]> Calls = new();
        public Appearance? Shown;
        public bool Disposed;

        public void Show(Appearance render, string? hint = null) { Calls.Add(new object?[] { "show", render, hint }); Shown = render; }
        public void PreviewShape(Appearance? render) => Calls.Add(new object?[] { "previewShape", render });
        public void Frame(string framing, bool? profile = null) => Calls.Add(new object?[] { "frame", framing, profile });
        public void Turn(double deltaYaw) => Calls.Add(new object?[] { "turn", deltaYaw });
        public void Pose(string pose) => Calls.Add(new object?[] { "pose", pose });
        public bool Fitting() => false;
        public void SetSculpt(bool on, string scope) => Calls.Add(new object?[] { "setSculpt", on, scope });
        public void Dispose() { Calls.Add(new object?[] { "dispose" }); Disposed = true; }
    }
}
