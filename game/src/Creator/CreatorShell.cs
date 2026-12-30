using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using Hearth.Hud;

namespace Hearth.Creator;

/// <summary>
/// The creator (Make a Person): ui/shell.ts in Godot. Top bar (members, names, frame, undo/redo,
/// shuffle, saved looks, Cancel, Done), the zone rail, the stage with its camera and pose bars, the
/// drawer (tabs, filters, sections, library) and the outfit strip. The shell owns no look state:
/// every change goes through <see cref="ISession.Dispatch"/>, and everything shown is rebuilt from
/// the session's draft through <see cref="CreatorVM.BuildVM"/>.
/// </summary>
public partial class CreatorShell : Control
{
    static readonly string[] FramingIds = { "full", "upper", "head", "legs", "feet", "hands" };
    static readonly string[] PoseIds = { "stand", "walk", "sit", "lie" };
    const double TurnStep = Math.PI / 6;
    const double EscAgainMs = 1500;
    const double PreviewDelay = 0.25;
    const double ToastSeconds = 2.6;
    const double KeysSeconds = 4.5;

    readonly ISession session;
    readonly Catalogue cat;
    readonly CreatorPresets presets;
    readonly bool dev;
    readonly ILibraryStore? store;
    /// <summary>Done (true) or Cancel (false). Done returns false when the look could not be kept.</summary>
    readonly Func<bool, bool> onExit;

    UiState ui = UiState.Initial();
    string pose = "stand";
    ShellVM? lastVm;
    Draft? renderedDraft;
    bool batching;
    int groupSeq;
    readonly List<Member> start;
    readonly Dictionary<string, LookV2> initialById = new();
    readonly List<LookV2> initialByIndex;
    readonly Action unsubscribe;

    // layout
    readonly VBoxContainer column = new() { Name = "Column" };
    readonly HBoxContainer members = HudParts.Row(4);
    readonly LineEdit first = new() { Name = "First", ThemeTypeVariation = "CrName", MaxLength = 24, CustomMinimumSize = new Vector2(120, 0) };
    readonly LineEdit family = new() { Name = "Family", ThemeTypeVariation = "CrName", MaxLength = 24, CustomMinimumSize = new Vector2(140, 0) };
    readonly HBoxContainer frameSeg = HudParts.Row(2);
    readonly Button undo, redo, looksBtn, shuffleBtn, shuffleCaret;
    readonly VBoxContainer rail = HudParts.Column(4);
    readonly SubViewportContainer stageBox = new() { Name = "StageBox", Stretch = true };
    public readonly CreatorStage Stage = new();
    /// <summary>Draws the picture tiles (hair, makeup, accessories) offscreen.</summary>
    public readonly TilePainter Pictures = new();
    readonly HBoxContainer framingBar = HudParts.Row(2);
    readonly HBoxContainer poseBar = HudParts.Row(2);
    readonly PanelContainer fitting = new() { ThemeTypeVariation = "CrGlass", Visible = false };
    readonly PanelContainer toast = new() { ThemeTypeVariation = "ToastPanel", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
    readonly Label toastText = HudParts.Text("ToastLabel");
    readonly PanelContainer stripPanel = new() { ThemeTypeVariation = "CrStrip", Name = "Strip" };
    readonly Control overlay = new() { Name = "Overlay", MouseFilter = MouseFilterEnum.Ignore };
    readonly Control stageArea = new() { Name = "StageArea", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };

    double toastLeft, previewLeft = -1, fitFor;
    double escAt = -1e9;
    string lastFraming = "";
    Control? menu;
    Control? dialog;
    Action? dialogCancel;
    bool sliderDrag;

    public ShellVM? Vm => lastVm;
    public ISession Session => session;

    /// <summary>The people a backstory can tie to (the household first, then the lane); none in a bare preview.</summary>
    public IReadOnlyList<Hearth.Core.Sim.StoryPerson>? Neighbours { get; set; }

    public CreatorShell(ISession session, Func<bool, bool> onExit, ILibraryStore? store = null, Catalogue? cat = null, CreatorPresets? presets = null, bool dev = false)
    {
        Name = "Creator";
        this.session = session;
        this.onExit = onExit;
        this.store = store;
        this.cat = cat ?? LookData.CATALOGUE;
        this.presets = presets ?? CreatorPresets.Game();
        if (presets == null && cat == null && People.Sculpt.On)
            this.presets = this.presets with { Styled = [.. this.presets.Styled, .. People.PlayWardrobe.Presets(this.cat)] };
        this.dev = dev;
        Theme = CreatorStyle.Get();
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);

        start = session.Draft().Members.ToList();
        foreach (var m in start)
            if (m.AgentId != null) initialById[m.AgentId] = JsJson.CloneExact(m.Look);
        initialByIndex = start.Select((m) => JsJson.CloneExact(m.Look)).ToList();

        undo = IconButton("CrIcon", "undo", "", () => session.Undo());
        redo = IconButton("CrIcon", "redo", "", () => session.Redo());
        shuffleBtn = IconButton("CrSoft", "dice", CreatorText.Shuffle, () => RunShuffle(), $"{CreatorText.Shuffle} (R)");
        shuffleCaret = IconButton("CrSoft", "chevron", "", () => OpenShuffleMenu(), CreatorText.ShuffleTitle);
        looksBtn = IconButton("CrQuiet", "looks", CreatorText.Looks, () =>
        {
            if (lastVm != null) Run(lastVm.GoZone("looks") with { View = new ViewPatch { Zone = "looks", Tab = "library", Framing = "full" } });
        });
        looksBtn.ToggleMode = true;
        Layout();
        unsubscribe = session.Subscribe((d) =>
        {
            if (batching) return;
            if (ReferenceEquals(d, renderedDraft)) SyncStage(true);
            else Render();
        });
    }

    // ── layout ──────────────────────────────────────────────────────────────

    void Layout()
    {
        var backdrop = new ColorRect { Color = new Color(0.86f, 0.82f, 0.77f), MouseFilter = MouseFilterEnum.Ignore };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);
        column.SetAnchorsPreset(LayoutPreset.FullRect);
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);

        // top bar
        var bar = new PanelContainer { ThemeTypeVariation = "CrBar", Name = "Top" };
        var top = HudParts.Row(10);
        top.MouseFilter = MouseFilterEnum.Pass;
        bar.AddChild(top);
        var title = HudParts.Text("CrTitle", CreatorText.Title);
        top.AddChild(title);
        top.AddChild(new VSeparator { Modulate = new Color(1, 1, 1, 0.4f) });
        top.AddChild(members);
        var spacerL = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        top.AddChild(spacerL);
        first.PlaceholderText = CreatorText.FirstName;
        family.PlaceholderText = CreatorText.FamilyName;
        first.TooltipText = CreatorText.FirstName;
        family.TooltipText = CreatorText.FamilyName;
        foreach (var input in new[] { first, family })
        {
            input.FocusExited += CommitName;
            input.TextSubmitted += (_) => input.ReleaseFocus();
            input.GuiInput += (e) =>
            {
                if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && lastVm != null)
                {
                    first.Text = lastVm.Top.First;
                    family.Text = lastVm.Top.Family;
                    input.ReleaseFocus();
                    input.AcceptEvent();
                }
            };
        }
        top.AddChild(first);
        top.AddChild(family);
        top.AddChild(Seg(frameSeg));
        var spacerR = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        top.AddChild(spacerR);
        top.AddChild(undo);
        top.AddChild(redo);
        var split = HudParts.Row(1);
        split.AddChild(shuffleBtn);
        split.AddChild(shuffleCaret);
        top.AddChild(split);
        top.AddChild(looksBtn);
        top.AddChild(new VSeparator { Modulate = new Color(1, 1, 1, 0.4f) });
        top.AddChild(HudParts.Button("CrQuiet", CreatorText.Cancel, Cancel));
        var done = IconButton("CrPrimary", "check", CreatorText.Done, Done);
        done.Name = "Done";
        top.AddChild(done);
        column.AddChild(bar);

        // main: rail, stage, drawer
        var main = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        foreach (var side in new[] { "left", "right", "top", "bottom" }) main.AddThemeConstantOverride($"margin_{side}", 12);
        var mainRow = HudParts.Row(12);
        mainRow.MouseFilter = MouseFilterEnum.Ignore;
        main.AddChild(mainRow);
        var railPanel = new PanelContainer { ThemeTypeVariation = "CrRailPanel", Name = "Rail", SizeFlagsVertical = SizeFlags.ShrinkBegin };
        railPanel.AddChild(rail);
        mainRow.AddChild(railPanel);

        mainRow.AddChild(stageArea);
        stageBox.SetAnchorsPreset(LayoutPreset.FullRect);
        stageBox.MouseFilter = MouseFilterEnum.Stop;
        stageBox.AddChild(Stage);
        stageBox.GuiInput += StageInput;
        stageArea.AddChild(stageBox);
        StageControls();

        mainRow.AddChild(DrawerPanel());
        column.AddChild(main);

        var stripMargin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var side in new[] { "left", "right", "bottom" }) stripMargin.AddThemeConstantOverride($"margin_{side}", 12);
        stripMargin.AddChild(stripPanel);
        column.AddChild(stripMargin);

        overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(overlay);
    }

    void StageControls()
    {
        var topRow = HudParts.Row(8);
        topRow.SetAnchorsPreset(LayoutPreset.CenterTop);
        topRow.GrowHorizontal = GrowDirection.Both;
        topRow.Position = new Vector2(0, 12);
        topRow.AddChild(Glass(framingBar));
        stageArea.AddChild(topRow);
        topRow.Resized += () => topRow.Position = new Vector2((stageArea.Size.X - topRow.Size.X) / 2, 12);
        stageArea.Resized += () => topRow.Position = new Vector2((stageArea.Size.X - topRow.Size.X) / 2, 12);

        var bottom = HudParts.Row(10);
        var turn = HudParts.Row(4);
        turn.AddChild(IconButton("CrGlassIcon", "turnL", "", () => Stage.Turn(-TurnStep), $"{CreatorText.TurnLeft} (←)"));
        turn.AddChild(IconButton("CrGlassIcon", "front", "", FaceFront, $"{CreatorText.Front} (F)"));
        turn.AddChild(IconButton("CrGlassIcon", "turnR", "", () => Stage.Turn(TurnStep), $"{CreatorText.TurnRight} (→)"));
        bottom.AddChild(turn);
        bottom.AddChild(Glass(poseBar));
        SculptControls(stageArea, bottom);
        stageArea.AddChild(bottom);
        void PlaceBottom() => bottom.Position = new Vector2((stageArea.Size.X - bottom.Size.X) / 2, stageArea.Size.Y - bottom.Size.Y - 14);
        bottom.Resized += PlaceBottom;
        stageArea.Resized += PlaceBottom;

        var fitRow = HudParts.Row(6);
        fitRow.AddChild(new Spinner());
        fitRow.AddChild(HudParts.Text("CrValue", CreatorText.Fitting));
        fitting.AddChild(fitRow);
        fitting.MouseFilter = MouseFilterEnum.Ignore;
        stageArea.AddChild(fitting);
        void PlaceFit() => fitting.Position = new Vector2(stageArea.Size.X - fitting.Size.X - 14, 14);
        fitting.Resized += PlaceFit;
        stageArea.Resized += PlaceFit;

        toast.AddChild(toastText);
        stageArea.AddChild(toast);
        // Under the framing bar at the top of the stage, where it covers sky rather than the feet and the
        // turn and pose controls along the bottom.
        void PlaceToast() => toast.Position = new Vector2((stageArea.Size.X - toast.Size.X) / 2, 12 + topRow.Size.Y + 10);
        toast.Resized += PlaceToast;
        stageArea.Resized += PlaceToast;
        topRow.Resized += PlaceToast;
    }

    static PanelContainer Glass(Control inner)
    {
        var p = new PanelContainer { ThemeTypeVariation = "CrGlass" };
        p.AddChild(inner);
        return p;
    }

    static PanelContainer Seg(HBoxContainer row)
    {
        var p = new PanelContainer();
        p.AddThemeStyleboxOverride("panel", CreatorStyle.Box(CreatorStyle.InkA(0.06f), 999, 3, 3));
        p.AddChild(row);
        return p;
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    /// <summary>A themed button; <paramref name="fk"/> names it so focus comes back to it after a render.</summary>
    internal static Button Btn(string variation, string text, Action? pressed, string? fk = null, string? tip = null, bool? on = null)
    {
        var b = HudParts.Button(variation, text, pressed, tip, on != null);
        if (on is { } o) b.SetPressedNoSignal(o);
        if (fk != null) b.SetMeta("fk", fk);
        return b;
    }

    internal static Button IconButton(string variation, string icon, string text, Action? pressed, string? tip = null, string? fk = null)
    {
        var row = HudParts.Row(6);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.AddChild(new Glyph(icon, 16));
        if (text != "") row.AddChild(new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = "Label" });
        var b = HudParts.Composed(variation, row, pressed, tip);
        if (text != "")
        {
            var label = (Label)row.GetChild(1);
            void Colour() => label.AddThemeColorOverride("font_color", b.GetThemeColor(b.Disabled ? "font_disabled_color" : b.ButtonPressed ? "font_pressed_color" : "font_color"));
            b.ThemeChanged += Colour;
            b.Toggled += (_) => Colour();
            b.Draw += Colour;
            label.AddThemeFontOverride("font", b.GetThemeFont("font"));
            label.AddThemeFontSizeOverride("font_size", b.GetThemeFontSize("font_size"));
            b.TreeEntered += () =>
            {
                label.AddThemeFontOverride("font", b.GetThemeFont("font"));
                label.AddThemeFontSizeOverride("font_size", b.GetThemeFontSize("font_size"));
            };
        }
        if (fk != null) b.SetMeta("fk", fk);
        return b;
    }

    static double Seed() => GD.Randi() >> 1;

    string? FocusKey()
    {
        var f = GetViewport()?.GuiGetFocusOwner();
        return f != null && f.HasMeta("fk") ? f.GetMeta("fk").AsString() : null;
    }

    void Refocus(string? fk, Node root, int? caret = null)
    {
        if (fk == null) return;
        if (Find(root, fk) is { } c)
        {
            c.GrabFocus();
            if (caret is { } col && c is LineEdit le) le.CaretColumn = col;
        }
    }

    static Control? Find(Node root, string fk)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is Control c && c.HasMeta("fk") && c.GetMeta("fk").AsString() == fk) return c;
            if (Find(child, fk) is { } hit) return hit;
        }
        return null;
    }

    // ── running actions (shell.ts run) ──────────────────────────────────────

    public void Run(VmAction a, string? group = null)
    {
        batching = true;
        try
        {
            var before = session.Draft();
            var ops = a.Ops ?? Array.Empty<Op>();
            var g = group ?? (ops.Count > 1 ? $"multi:{++groupSeq}" : null);
            HashSet<string>? oldIds = null;
            if (a.SelectNew != null)
            {
                var bm = before.Members[(int)before.View.Member];
                oldIds = bm.Look.Outfits[a.SelectNew].Select((o) => o.Id).ToHashSet();
            }
            foreach (var op in ops) session.Dispatch(op, g);
            if (ops.Count > 1 && group == null) session.EndGroup();
            var view = a.View;
            if (a.SelectNew != null && oldIds != null)
            {
                var after = session.Draft();
                var fresh = after.Members[(int)after.View.Member].Look.Outfits[a.SelectNew].FirstOrDefault((o) => !oldIds.Contains(o.Id));
                if (fresh != null) view = (view ?? new ViewPatch()) with { Occasion = a.SelectNew, Outfit = fresh.Id };
            }
            if (view != null)
            {
                var cur = session.Draft().View;
                var zone = view.Zone ?? cur.Zone;
                if (cur.Sculpt && zone != "body" && zone != "face" && view.Sculpt == null) view = view with { Sculpt = false };
                if ((view.Zone != null && view.Zone != cur.Zone) || (view.Tab != null && view.Tab != cur.Tab)) ui = ui with { Filters = FilterState.EMPTY };
                session.Dispatch(new Op.ViewOp(view));
            }
            if (a.Ui != null) ui = ui.With(a.Ui);
            if (a.Toast != null) Toast(a.Toast);
        }
        finally
        {
            batching = false;
        }
        Render();
    }

    void RunShuffle()
    {
        if (lastVm != null) Run(lastVm.Shuffle.Run(Seed()));
    }

    // ── rendering ───────────────────────────────────────────────────────────

    IReadOnlyList<LookV2?> InitialFor()
    {
        var ms = session.Draft().Members;
        return ms.Select((m, i) => m.AgentId != null
            ? (initialById.TryGetValue(m.AgentId, out var l) ? l : null)
            : ms.Count == start.Count && i < start.Count && start[i].AgentId == null ? initialByIndex[i] : null).ToList();
    }

    public void Render()
    {
        var d = session.Draft();
        renderedDraft = d;
        var vm = CreatorVM.BuildVM(d, SessionFlags.Of(session), ui, new VMContext(cat, dev, presets, InitialFor(), Neighbours));
        lastVm = vm;
        if (sliderDrag) return;
        var fk = FocusKey();
        var caret = GetViewport()?.GuiGetFocusOwner() is LineEdit le && le.HasMeta("fk") ? le.CaretColumn : (int?)null;
        RenderTop(vm);
        RenderRail(vm);
        RenderDrawer(vm);
        RenderStrip(vm.Strip);
        RenderStageBars(d);
        Refocus(fk, this, caret);
        var frameKey = $"{d.View.Framing}:{d.View.Profile}";
        if (frameKey != lastFraming)
        {
            lastFraming = frameKey;
            Stage.Frame(d.View.Framing, d.View.Profile);
        }
        SyncStage(false);
    }

    void SyncStage(bool preview)
    {
        var draft = session.Draft();
        Stage.Who = draft.Members[(int)draft.View.Member].AgentId;
        if (preview)
        {
            // A repaint, a height or one shape key shows at once on the figure in place (a live
            // morph); anything else is built once the drag rests.
            if (Stage.Preview(session.Current().Render)) { previewLeft = -1; return; }
            previewLeft = PreviewDelay;
            return;
        }
        previewLeft = -1;
        Stage.Show(session.Current().Render);
    }

    void RenderTop(ShellVM vm)
    {
        var t = vm.Top;
        HudParts.Clear(members);
        foreach (var m in t.Members)
        {
            var face = HudParts.Row(6);
            face.AddChild(new Avatar(m.Initials, Color.FromHtml(m.Tone), m.Selected));
            face.AddChild(new Label { Text = m.First == "" ? CreatorText.NewPerson : m.First, ThemeTypeVariation = "CrValue", MouseFilter = MouseFilterEnum.Ignore });
            var pick = HudParts.Composed("CrMember", face, () => Run(t.SelectMember(m.Index)), $"{m.First} {m.Family}".Trim());
            pick.ToggleMode = true;
            pick.SetPressedNoSignal(m.Selected);
            pick.SetMeta("fk", $"member:{m.Index}");
            members.AddChild(pick);
            if (m.Selected && t.CanRemove)
            {
                var rm = IconButton("CrIcon", "close", "", () => RemoveMember(m.Index), CreatorText.Fmt(CreatorText.RemovePerson, m.First), $"member-rm:{m.Index}");
                rm.CustomMinimumSize = new Vector2(26, 26);
                members.AddChild(rm);
            }
        }
        var add = IconButton("CrIcon", "plus", "", null, CreatorText.AddPerson, "member-add");
        add.Pressed += () => OpenMenu(add, AddMenu());
        members.AddChild(add);

        if (!first.HasFocus()) first.Text = t.First;
        if (!family.HasFocus()) family.Text = t.Family;
        HudParts.Clear(frameSeg);
        foreach (var (f, label) in new[] { ("feminine", CreatorText.FrameFeminine), ("masculine", CreatorText.FrameMasculine) })
            frameSeg.AddChild(Btn("CrSeg", label, () => Run(t.SetFrame(f)), $"frame:{f}", CreatorText.Frame, t.Frame == f));
        undo.Disabled = !t.CanUndo;
        redo.Disabled = !t.CanRedo;
        undo.TooltipText = $"{t.UndoTitle} (Ctrl+Z)";
        redo.TooltipText = $"{t.RedoTitle} (Ctrl+Shift+Z)";
        looksBtn.SetPressedNoSignal(vm.Drawer.Zone == "looks");
    }

    Control AddMenu()
    {
        var col = HudParts.Column(2);
        var t = lastVm!.Top;
        col.AddChild(IconButton("CardItem", "person", CreatorText.NewPerson, () => { CloseMenu(); Run(t.AddMember(false)); }));
        col.AddChild(IconButton("CardItem", "copy", CreatorText.Fmt(CreatorText.CopyPerson, t.First), () => { CloseMenu(); Run(t.AddMember(true)); }));
        return col;
    }

    void CommitName()
    {
        if (lastVm == null) return;
        if (first.Text == lastVm.Top.First && family.Text == lastVm.Top.Family) return;
        Run(lastVm.Top.SetName(first.Text, family.Text));
    }

    void RenderRail(ShellVM vm)
    {
        HudParts.Clear(rail);
        for (int i = 0; i < vm.Zones.Count; i++)
        {
            var z = vm.Zones[i];
            var face = HudParts.Column(0);
            face.Alignment = BoxContainer.AlignmentMode.Center;
            var label = new Label { Text = z.Label, ThemeTypeVariation = "CrRail", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            var picture = HudIcons.Icon(z.Label switch
            {
                "Body" => "person", "Face" => "smiley", "Hair" => "scissors", "Skin" => "drop", "Makeup" => "paint-brush-broad", "Outfits" => "t-shirt",
                "Accessories" => "sunglasses", "Looks" => "palette", "Story" => "book-open-text", _ => "sparkle",
            }, 22, z.Selected ? CreatorStyle.Cream : CreatorStyle.InkA(0.8f));
            picture.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            if (z.Selected) label.AddThemeColorOverride("font_color", CreatorStyle.Cream);
            face.AddChild(picture);
            face.AddChild(label);
            var zone = z.Id;
            var b = HudParts.Composed("CrZone", face, () => Run(vm.GoZone(zone)), $"{z.Label} ({z.Key})");
            b.ToggleMode = true;
            b.SetPressedNoSignal(z.Selected);
            b.CustomMinimumSize = new Vector2(84, 48);
            b.SetMeta("fk", $"zone:{z.Id}");
            rail.AddChild(b);
        }
    }

    void RenderStageBars(Draft d)
    {
        HudParts.Clear(framingBar);
        foreach (var f in FramingIds)
        {
            var id = f;
            framingBar.AddChild(Btn("CrTab", CreatorText.Framings[f], () => Run(new VmAction { View = new ViewPatch { Framing = id } }), $"framing:{f}", null, d.View.Framing == f));
        }
        HudParts.Clear(poseBar);
        foreach (var p in PoseIds)
        {
            var id = p;
            poseBar.AddChild(Btn("CrTab", CreatorText.PoseNames[p], () =>
            {
                pose = id;
                Stage.SetPose(id);
                RenderStageBars(session.Draft());
            }, $"pose:{p}", null, pose == p));
        }
    }

    void RenderStrip(StripVM? s)
    {
        stripPanel.GetParent<Control>().Visible = s != null;
        HudParts.Clear(stripPanel);
        if (s == null) return;
        var row = HudParts.Row(14);
        stripPanel.AddChild(row);
        var occ = HudParts.Row(6);
        occ.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var o in s.Occasions)
        {
            var group = new PanelContainer();
            group.AddThemeStyleboxOverride("panel", CreatorStyle.Box(o.Selected ? new Color(CreatorStyle.Green, 0.08f) : Colors.Transparent, 14, 6, 4,
                o.Selected ? new Color(CreatorStyle.Green, 0.35f) : null, o.Selected ? 1 : 0));
            var g = HudParts.Column(3);
            group.AddChild(g);
            var occId = o.Id;
            g.AddChild(Btn("CrOcc", o.Label, () => Run(s.Select(occId, null)), $"occ:{o.Id}", null, o.Selected));
            var pips = HudParts.Row(3);
            pips.Alignment = BoxContainer.AlignmentMode.Center;
            foreach (var p in o.Outfits)
            {
                var pid = p.Id;
                var pip = Btn("CrPip", p.Label, () => Run(s.Select(occId, pid)), $"pip:{o.Id}:{p.Id}",
                    p.IsDefault ? $"{p.Name}, {CreatorText.OutfitIsDefault}" : p.Name, p.Selected);
                pip.CustomMinimumSize = new Vector2(28, 26);
                pips.AddChild(pip);
            }
            if (o.Selected && s.CanAdd)
            {
                var add = IconButton("CrPip", "plus", "", () => Run(s.Add("default", Seed())), $"{CreatorText.OutfitAdd}: {CreatorText.OutfitAddFresh}", "strip:add");
                add.CustomMinimumSize = new Vector2(28, 26);
                pips.AddChild(add);
            }
            g.AddChild(pips);
            occ.AddChild(group);
        }
        row.AddChild(occ);
        var cur = s.Current;
        var title = HudParts.Column(0);
        title.AddChild(HudParts.Text("CrSmall", CreatorLabels.OCCASION_LABELS.TryGetValue(cur.Occasion, out var ol) ? ol : cur.Occasion));
        var nameRow = HudParts.Row(6);
        nameRow.AddChild(HudParts.Text("CrStrong", cur.Name));
        if (s.IsDefault && cur.Count > 1) nameRow.AddChild(HudParts.Text("CrSmall", $"· {CreatorText.OutfitIsDefault}"));
        title.AddChild(nameRow);
        title.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(title);
        var actions = HudParts.Row(2);
        void Act(string icon, string tip, Action fn, bool disabled, string fk)
        {
            var b = IconButton("CrIcon", icon, "", fn, tip, fk);
            b.Disabled = disabled;
            actions.AddChild(b);
        }
        Act("copy", CreatorText.OutfitDuplicate, () => Run(s.Add("copy", Seed())), !s.CanAdd, "strip:dup");
        Act("edit", CreatorText.OutfitRename, () => Prompt(CreatorText.OutfitRename, CreatorText.OutfitName, cur.Name, CreatorText.OutfitRename,
            (name) => { if (lastVm?.Strip is { } st) Run(st.Rename(name)); }), false, "strip:rename");
        Act("star", s.IsDefault ? CreatorText.OutfitIsDefault : CreatorText.OutfitDefault, () => Run(s.MakeDefault()), s.IsDefault, "strip:default");
        Act("dice", CreatorText.OutfitReroll, () => Run(s.Reroll(Seed())), false, "strip:reroll");
        Act("save", CreatorText.OutfitSave, () => SaveFlow("outfit"), false, "strip:save");
        Act("trash", CreatorText.OutfitDelete, () =>
        {
            var occLabel = CreatorLabels.OCCASION_LABELS.TryGetValue(cur.Occasion, out var l) ? l : cur.Occasion;
            Confirm(CreatorText.DeleteOutfitQ, CreatorText.Fmt(CreatorText.DeleteOutfitBody, cur.Name, occLabel), CreatorText.ConfirmDelete, true,
                () => { if (lastVm?.Strip is { } st) Run(st.Remove()); });
        }, !s.CanDelete, "strip:delete");
        row.AddChild(actions);
    }

    // ── stage input, timers ────────────────────────────────────────────────

    void StageInput(InputEvent e)
    {
        if (SpotInput(e))
        {
            stageBox.AcceptEvent();
            return;
        }
        switch (e)
        {
            case InputEventMouseMotion m when (m.ButtonMask & MouseButtonMask.Left) != 0:
                Stage.Drag(m.Relative.X);
                stageBox.AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Stage.Zoom(-100);
                stageBox.AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Stage.Zoom(100);
                stageBox.AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }:
                CloseMenu();
                GetViewport().GuiReleaseFocus();
                break;
        }
    }

    public override void _Process(double delta)
    {
        UpdateSpots();
        if (previewLeft >= 0)
        {
            previewLeft -= delta;
            if (previewLeft < 0) Stage.Show(session.Current().Render);
        }
        if (toastLeft > 0)
        {
            toastLeft -= delta;
            if (toastLeft <= 0) HudParts.Show(toast, false);
        }
        fitFor = Stage.Fitting ? fitFor + delta : 0;
        var showFit = fitFor > 0.15;
        if (showFit != fitting.Visible) fitting.Visible = showFit;
    }

    public void Toast(string text, double seconds = ToastSeconds)
    {
        toastText.Text = text;
        toast.ResetSize();
        HudParts.Show(toast, true);
        toastLeft = seconds;
    }

    // ── flows ───────────────────────────────────────────────────────────────

    void FaceFront()
    {
        var v = session.Draft().View;
        lastFraming = "";
        Stage.Front();
        Run(new VmAction { View = new ViewPatch { Profile = false, Framing = v.Framing == "back" ? "full" : v.Framing } });
    }

    void Done()
    {
        CommitName();
        if (!onExit(true)) Toast(CreatorText.DoneFailed);
    }

    public void Cancel()
    {
        if (session.Dirty())
        {
            Confirm(CreatorText.CancelQ, CreatorText.CancelBody, CreatorText.Discard, true, () => onExit(false), CreatorText.KeepEditing);
            return;
        }
        onExit(false);
    }

    void RemoveMember(int i)
    {
        var d = session.Draft();
        if (i >= d.Members.Count || lastVm == null) return;
        var m = d.Members[i];
        Confirm(CreatorText.Fmt(CreatorText.RemovePersonQ, m.First), CreatorText.RemovePersonBody, CreatorText.ConfirmRemove, true,
            () => { if (lastVm != null) Run(lastVm.Top.RemoveMember(i)); });
    }

    // ── menus and dialogs (confirm.ts) ──────────────────────────────────────

    void OpenMenu(Control anchor, Control content)
    {
        CloseMenu();
        var catcher = new Control { Name = "Menu", MouseFilter = MouseFilterEnum.Stop };
        catcher.SetAnchorsPreset(LayoutPreset.FullRect);
        catcher.GuiInput += (e) => { if (e is InputEventMouseButton { Pressed: true }) CloseMenu(); };
        var panel = new PanelContainer { ThemeTypeVariation = "CrMenu" };
        panel.AddChild(content);
        catcher.AddChild(panel);
        overlay.AddChild(catcher);
        menu = catcher;
        var at = anchor.GetGlobalRect();
        var origin = GetGlobalRect().Position;
        panel.Position = at.Position - origin + new Vector2(0, at.Size.Y + 6);
        panel.Resized += () =>
        {
            var x = Math.Min(panel.Position.X, Size.X - panel.Size.X - 8);
            panel.Position = new Vector2(Math.Max(8, x), panel.Position.Y);
        };
        HudParts.Show(panel, true, Vector2.Zero);
        Callable.From(() => HudParts.FirstFocus(content)?.GrabFocus()).CallDeferred();
    }

    bool CloseMenu()
    {
        if (menu == null) return false;
        menu.QueueFree();
        menu = null;
        return true;
    }

    void OpenShuffleMenu()
    {
        if (lastVm == null) return;
        OpenMenu(shuffleCaret, ShuffleMenu());
    }

    Control ShuffleMenu()
    {
        var vm = lastVm!;
        var col = HudParts.Column(8);
        var head = HudParts.Row(10);
        head.AddChild(HudParts.Text("MenuHeading", CreatorText.ShuffleTitle));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        head.AddChild(Btn("CrLink", CreatorText.ShuffleAll, () => SetParts(LookRandom.RANDOM_PARTS.ToList())));
        head.AddChild(Btn("CrLink", CreatorText.ShuffleNone, () => SetParts(new List<string>())));
        col.AddChild(head);
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        foreach (var p in vm.Shuffle.Parts)
        {
            var id = p.Id;
            var cb = new CheckBox { Text = p.Label, ThemeTypeVariation = "CrCheck", ButtonPressed = p.On, Disabled = p.Locked, TooltipText = p.Locked ? CreatorText.ShuffleLocked : "" };
            cb.SetMeta("fk", $"shuffle:{p.Id}");
            cb.Toggled += (on) => SetParts(on ? ui.ShuffleParts.Append(id).ToList() : ui.ShuffleParts.Where((x) => x != id).ToList());
            if (p.Locked)
            {
                var r = HudParts.Row(2);
                r.AddChild(cb);
                r.AddChild(new Glyph("lock", 12, CreatorStyle.InkA(0.45f)));
                grid.AddChild(r);
            }
            else grid.AddChild(cb);
        }
        col.AddChild(grid);
        var now = IconButton("CrPrimary", "dice", CreatorText.ShuffleRun, () => { CloseMenu(); RunShuffle(); });
        col.AddChild(now);
        return col;

        void SetParts(List<string> parts)
        {
            var fk = FocusKey();
            Run(new VmAction { Ui = new UiPatch { ShuffleParts = parts } });
            if (menu != null) OpenShuffleMenu();
            if (menu != null) Refocus(fk, menu);
        }
    }

    void Modal(string title, string? body, Control? field, string ok, bool danger, string cancel, Func<bool> yes)
    {
        CloseDialog();
        var shade = new ColorRect { Color = new Color(0.11f, 0.08f, 0.07f, 0.35f), MouseFilter = MouseFilterEnum.Stop, Name = "Dialog" };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        shade.AddChild(center);
        var panel = new PanelContainer { ThemeTypeVariation = "CrDialog", CustomMinimumSize = new Vector2(380, 0) };
        center.AddChild(panel);
        var col = HudParts.Column(12);
        panel.AddChild(col);
        col.AddChild(HudParts.Text("CardTitle", title));
        if (body != null)
        {
            var b = HudParts.Text("BodyLabel", body, true);
            b.CustomMinimumSize = new Vector2(380, 0);
            col.AddChild(b);
        }
        if (field != null) col.AddChild(field);
        var row = HudParts.Row(8);
        row.Alignment = BoxContainer.AlignmentMode.End;
        row.AddChild(Btn("CrQuiet", cancel, () => CloseDialog()));
        var okBtn = Btn(danger ? "CrDanger" : "CrPrimary", ok, () => { if (yes()) CloseDialog(false); });
        row.AddChild(okBtn);
        col.AddChild(row);
        overlay.AddChild(shade);
        dialog = shade;
        HudParts.Show(panel, true);
        Callable.From(() => (field is LineEdit or TextEdit ? field : okBtn).GrabFocus()).CallDeferred();
    }

    void CloseDialog(bool cancelled = true)
    {
        if (dialog == null) return;
        dialog.QueueFree();
        dialog = null;
        var c = dialogCancel;
        dialogCancel = null;
        if (cancelled) c?.Invoke();
    }

    public bool DialogOpen => dialog != null;

    void Confirm(string title, string body, string ok, bool danger, Action yes, string? cancel = null) =>
        Modal(title, body, null, ok, danger, cancel ?? CreatorText.Cancel, () => { Callable.From(yes).CallDeferred(); return true; });

    void Prompt(string title, string label, string value, string ok, Action<string> done, bool multiline = false)
    {
        Control field;
        Func<string> read;
        if (multiline)
        {
            var area = new TextEdit { Text = value, ThemeTypeVariation = "CrArea", CustomMinimumSize = new Vector2(380, 120), WrapMode = TextEdit.LineWrappingMode.Boundary };
            field = area;
            read = () => area.Text;
        }
        else
        {
            var input = new LineEdit { Text = value, ThemeTypeVariation = "CrInput", PlaceholderText = label, SelectAllOnFocus = true };
            input.TextSubmitted += (t) => { CloseDialog(false); done(t); };
            field = input;
            read = () => input.Text;
        }
        Modal(title, null, field, ok, false, CreatorText.Cancel, () => { var t = read(); Callable.From(() => done(t)).CallDeferred(); return true; });
    }

    // ── keys: everything stops at the creator (shell.ts shortcut) ───────────

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } k)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        GetViewport().SetInputAsHandled();
        var focus = GetViewport().GuiGetFocusOwner();
        bool typing = focus is LineEdit or TextEdit;
        bool mod = k.CtrlPressed || k.MetaPressed;
        if (dialog != null)
        {
            if (k.Keycode == Key.Escape) CloseDialog();
            return;
        }
        if (mod && !k.AltPressed && k.Keycode == Key.Z)
        {
            if (typing) return;
            if (k.ShiftPressed) session.Redo(); else session.Undo();
            return;
        }
        if (mod && k.Keycode == Key.Y)
        {
            if (!typing) session.Redo();
            return;
        }
        if (k.Keycode == Key.Escape)
        {
            if (CloseMenu()) return;
            if (typing) { focus!.ReleaseFocus(); return; }
            if (k.Echo) return;
            var now = Time.GetTicksMsec();
            if (!session.Dirty() && now - escAt > EscAgainMs)
            {
                escAt = now;
                Toast(CreatorText.EscAgain);
                return;
            }
            escAt = -1e9;
            Cancel();
            return;
        }
        if (mod || k.AltPressed || typing || lastVm == null) return;
        if (k.Keycode >= Key.Key1 && k.Keycode <= Key.Key9)
        {
            int i = (int)(k.Keycode - Key.Key1);
            if (i < lastVm.Zones.Count) Run(lastVm.GoZone(lastVm.Zones[i].Id));
            return;
        }
        if (k.Keycode == Key.R && !k.Echo) { RunShuffle(); return; }
        if (k.Keycode == Key.F && !k.Echo) { FaceFront(); return; }
        if (k.Keycode is Key.Left or Key.Right) { Stage.Turn(k.Keycode == Key.Left ? -TurnStep : TurnStep); return; }
        if (k.Keycode is Key.Comma or Key.Period && lastVm.Strip != null) { Run(lastVm.Strip.Step(k.Keycode == Key.Comma ? -1 : 1)); return; }
    }

    /// <summary>Tab with nothing focused starts keyboard use at the rail (and never reaches the game).</summary>
    public override void _ShortcutInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Keycode: Key.Tab }) return;
        if (GetViewport().GuiGetFocusOwner() == null) HudParts.FirstFocus(rail)?.GrabFocus();
        GetViewport().SetInputAsHandled();
    }

    public override void _Ready()
    {
        Pictures.Busy = () => Stage.Fitting;
        AddChild(Pictures);
        Render();
        // The keys, once, for a few seconds; then it fades.
        Toast(CreatorText.KeysHelp, KeysSeconds);
    }

    public override void _ExitTree() => unsubscribe();
}

/// <summary>A member's round initials badge.</summary>
public partial class Avatar : Control
{
    readonly string initials;
    readonly Color tone;
    readonly bool on;

    public Avatar() : this("", Colors.Gray, false) { }

    public Avatar(string initials, Color tone, bool on)
    {
        this.initials = initials;
        this.tone = tone;
        this.on = on;
        CustomMinimumSize = new Vector2(30, 30);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var c = Size / 2;
        float r = Math.Min(Size.X, Size.Y) / 2 - 1;
        DrawCircle(c, r, tone, true, -1, true);
        if (on) DrawArc(c, r + 0.5f, 0, Mathf.Tau, 40, CreatorStyle.Green, 2, true);
        var font = HudTheme.Face(false, 650);
        var size = 12;
        var ink = tone.Luminance > 0.55f ? CreatorStyle.InkDeep : CreatorStyle.Cream;
        var w = font.GetStringSize(initials, HorizontalAlignment.Left, -1, size);
        DrawString(font, new Vector2(c.X - w.X / 2, c.Y + size * 0.36f), initials, HorizontalAlignment.Left, -1, size, ink);
    }
}

/// <summary>The fitting ring.</summary>
public partial class Spinner : Control
{
    float turn;

    public Spinner()
    {
        CustomMinimumSize = new Vector2(16, 16);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        turn += (float)delta * 5;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawArc(Size / 2, 6, 0, Mathf.Tau, 24, CreatorStyle.InkA(0.15f), 2, true);
        DrawArc(Size / 2, 6, turn, turn + 1.8f, 16, CreatorStyle.Green, 2, true);
    }
}
