using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using Hearth.Hud;
using Hearth.Hud.Glass;

namespace Hearth.Creator;

/// <summary>
/// The creator (Make a Person): ui/shell.ts in Godot. Top bar (members, names, frame, undo/redo,
/// shuffle, saved looks, Cancel, Done), the zone rail, the stage with its camera and pose bars, the
/// drawer (tabs, filters, sections, library) and the outfit strip. The shell owns no look state:
/// every change goes through <see cref="ISession.Dispatch"/>, and everything shown is rebuilt from
/// the session's draft through <see cref="CreatorVM.BuildVM"/>. It is made of the HUD's glass (<see cref="Kit"/>) and laid out by
/// hand (<see cref="Arrange"/>): the stage fills the window and the glass lies on it.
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
    readonly GlassSheet top = new(0) { Name = "Top", Glaze = Glaze.Panel with { Radius = 35 } };
    readonly HBoxContainer topRow = Kit.Row(10);
    readonly Banner title = new(CreatorText.Title);
    readonly HBoxContainer members = Kit.Row(6);
    /// <summary>A household too large for the bar moves sideways in this.</summary>
    readonly ScrollContainer crowd = new() { Name = "Household", HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever, VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, SizeFlagsVertical = SizeFlags.ShrinkCenter };
    readonly LineEdit first = new() { Name = "First", MaxLength = 24 };
    readonly LineEdit family = new() { Name = "Family", MaxLength = 24 };
    readonly HBoxContainer frameSeg = Kit.Row(4);
    readonly RoundButton undo, redo;
    readonly Pill looksBtn, shuffleBtn;
    readonly Control shuffleCaret;
    readonly GlassSheet railSheet = new(0) { Name = "Rail", Glaze = Glaze.Panel with { Radius = 35 } };
    readonly VBoxContainer rail = Kit.Column(4);
    readonly TextureRect stageBox = new() { Name = "StageBox", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Stop };
    public readonly CreatorStage Stage = new();
    /// <summary>Draws the picture tiles (hair, makeup, accessories) offscreen.</summary>
    public readonly TilePainter Pictures = new();
    readonly HBoxContainer framingBar = Kit.Row(2);
    readonly HBoxContainer poseBar = Kit.Row(2);
    readonly Caption fitting = new(18, 10) { Visible = false };
    readonly Caption toast = new() { Visible = false };
    readonly Label toastText = HudParts.Text("CrHint");
    readonly GlassSheet strip = new(14) { Name = "Strip" };
    readonly Control overlay = new() { Name = "Overlay", MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>What the glass round it leaves of the stage.</summary>
    readonly Control stageArea = new() { Name = "StageArea", MouseFilter = MouseFilterEnum.Ignore };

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
        if (presets == null && cat == null)
            this.presets = this.presets with { Styled = [.. this.presets.Styled, .. PlayWardrobe.Presets(this.cat)] };
        this.dev = dev;
        Theme = CreatorStyle.Get();
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);

        start = session.Draft().Members.ToList();
        foreach (var m in start)
            if (m.AgentId != null) initialById[m.AgentId] = JsJson.CloneExact(m.Look);
        initialByIndex = start.Select((m) => JsJson.CloneExact(m.Look)).ToList();

        undo = new RoundButton("arrow-u-up-left", 46, "", () => session.Undo());
        redo = new RoundButton("arrow-u-up-right", 46, "", () => session.Redo());
        shuffleBtn = new Pill(CreatorText.Shuffle, Kit.Clear, 19, 660) { Icon = "dice-five", High = 46, Pad = 16, Tip = $"{CreatorText.Shuffle} (R)", Name = "ShufflePill" };
        shuffleBtn.Pressed += RunShuffle;
        shuffleCaret = shuffleBtn.Add("caret-down", CreatorText.ShuffleTitle, OpenShuffleMenu);
        looksBtn = new Pill(CreatorText.Looks, Kit.Clear, 19, 660) { Icon = "folder-open", High = 46, Pad = 16, Tip = CreatorText.Looks };
        looksBtn.Pressed += () =>
        {
            if (lastVm != null) Run(lastVm.GoZone("looks") with { View = new ViewPatch { Zone = "looks", Tab = "library", Framing = "full" } });
        };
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
        stageBox.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(Stage);
        stageBox.Texture = Stage.GetTexture();
        stageBox.GuiInput += StageInput;
        AddChild(stageBox);
        AddChild(spots);
        AddChild(stageArea);
        StageControls();

        top.Pad(12, 10);
        top.AddChild(topRow);
        topRow.AddChild(title);
        crowd.AddChild(members);
        topRow.AddChild(crowd);
        Control Space() => new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        topRow.AddChild(Space());
        foreach (var (input, hint) in new[] { (first, CreatorText.FirstName), (family, CreatorText.FamilyName) })
        {
            input.PlaceholderText = input.TooltipText = hint;
            input.SizeFlagsVertical = SizeFlags.ShrinkCenter;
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
            topRow.AddChild(input);
        }
        topRow.AddChild(frameSeg);
        topRow.AddChild(Space());
        topRow.AddChild(undo);
        topRow.AddChild(redo);
        topRow.AddChild(shuffleBtn);
        topRow.AddChild(looksBtn);
        cancel = High(Btn(Of.Plain, CreatorText.Cancel, Cancel));
        cancel.Name = "Cancel";
        cancel.Tip = CreatorText.Cancel;
        topRow.AddChild(cancel);
        var done = High(Btn(Of.Main, CreatorText.Done, Done));
        done.Icon = "check";
        done.Name = "Done";
        topRow.AddChild(done);
        AddChild(top);

        railSheet.Pad(10, 12);
        railSheet.AddChild(rail);
        AddChild(railSheet);
        AddChild(DrawerPanel());
        strip.Pad(16, 12);
        AddChild(strip);

        nameTag.AddChild(nameWords);
        AddChild(nameTag);
        overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(overlay);
        Resized += Arrange;
        foreach (var part in new Control[] { topRow, members, rail, strip }) part.MinimumSizeChanged += ArrangeSoon;

        static Pill High(Pill pill) { pill.High = 46; return pill; }
    }

    Pill cancel = null!;
    const float Edge = 22, Rim = 20, Gap = 12;
    bool arranging;
    int again;
    float round = 58;

    void ArrangeSoon()
    {
        if (arranging) return;
        arranging = true;
        HudParts.Later(this, Arrange);
    }

    /// <summary>The bar along the top, the rail at the left, the drawer at the right and the outfits along the foot; the figure has what is left.</summary>
    void Arrange()
    {
        arranging = false;
        if (Size.X < 100 || lastVm == null) return;
        arranging = true;
        FitTop(Size.X - Edge * 2);
        top.Position = new Vector2(Edge, Rim);
        top.Size = new Vector2(Size.X - Edge * 2, 0);
        float under = Rim + top.Size.Y + Gap, foot = Size.Y - Rim;

        // (Nine rounds with their names under them: as large as the height allows.)
        var fits = Mathf.Clamp(Mathf.Floor((foot - under - 24 - 8 * 4) / Math.Max(1, lastVm.Zones.Count)) - 28, 40, 58);
        if (fits != round) { round = fits; Anew(() => RenderRail(lastVm)); }
        railSheet.Position = new Vector2(Edge, under);
        railSheet.Size = Vector2.Zero;
        float left = Edge + railSheet.GetCombinedMinimumSize().X + Gap;
        if (strip.Visible)
        {
            FitStrip(Size.X - Edge - left);
            strip.Size = new Vector2(Size.X - Edge - left, 0);
            strip.Position = new Vector2(left, foot - strip.GetCombinedMinimumSize().Y);
            foot = strip.Position.Y - Gap;
        }
        drawer.Fit(Vector2.Zero, foot - under);
        drawer.Position = new Vector2(Size.X - Edge - drawer.Size.X, under);
        stageArea.Position = new Vector2(left, under);
        stageArea.Size = new Vector2(drawer.Position.X - Gap - left, foot - under);
        Stage.Free = new Rect2(stageArea.Position / Size, stageArea.Size / Size);
        // (What changed its size while this was being done, letters just set for one, is heard of here: once more, until nothing does.)
        Vector2 Asked() => new(top.GetCombinedMinimumSize().X, strip.Visible ? strip.GetCombinedMinimumSize().X : 0);
        var asked = Asked();
        HudParts.Later(this, () =>
        {
            arranging = false;
            if (Asked() != asked && again++ < 4) ArrangeSoon(); else again = 0;
        });
    }

    /// <summary>In a narrow window, or with larger letters, the bar says less: first two buttons go by their icons, then the heading goes, then the names are shorter, then Cancel is an x and all stands closer.</summary>
    void FitTop(float most)
    {
        crowd.CustomMinimumSize = new Vector2(members.GetCombinedMinimumSize().X, 0);
        for (var step = 0; step < 5; step++)
        {
            cancel.Text = step > 3 ? "" : CreatorText.Cancel;
            cancel.Icon = step > 3 ? "x" : "";
            topRow.AddThemeConstantOverride("separation", step > 3 ? 5 : 10);
            shuffleBtn.Text = step > 0 ? "" : CreatorText.Shuffle;
            looksBtn.Text = step > 0 ? "" : CreatorText.Looks;
            title.Visible = step < 2;
            foreach (var name in new[] { first, family }) name.CustomMinimumSize = new Vector2(step < 3 ? 156 : 112, 46);
            if (top.GetCombinedMinimumSize().X <= most) break;
        }
        // Still too wide: that many people move sideways, and Done stays in the window.
        var over = top.GetCombinedMinimumSize().X - most;
        crowd.ClipContents = over > 0;
        if (over > 0)
        {
            crowd.CustomMinimumSize = new Vector2(Math.Max(110, crowd.CustomMinimumSize.X - over), 0);
            HudParts.Later(this, () =>
            {
                foreach (var one in members.GetChildren()) if (one is HeadRound { On: true } chosen) crowd.EnsureControlVisible(chosen);
            });
        }
        // (Words tried and taken away again within one frame: the row does not notice by itself that its buttons are narrower.)
        topRow.QueueSort();
        top.QueueSort();
    }

    Label? outfitName;
    readonly List<Control> otherPips = new();

    /// <summary>With large letters, a long name or many outfits the strip gives way: the name is cut, then only the chosen occasion shows its numbers.</summary>
    void FitStrip(float most)
    {
        if (outfitName == null) return;
        foreach (var pips in otherPips) pips.Visible = true;
        Kit.Trim(outfitName, 320);
        float Over() => strip.GetCombinedMinimumSize().X - most;
        if (Over() is > 0 and var first) Kit.Trim(outfitName, Math.Max(130, Math.Min(320, outfitName.GetCombinedMinimumSize().X) - first));
        if (Over() <= 0) return;
        foreach (var pips in otherPips) pips.Visible = false;
        Kit.Trim(outfitName, 320);
        if (Over() is > 0 and var still) Kit.Trim(outfitName, Math.Max(90, Math.Min(320, outfitName.GetCombinedMinimumSize().X) - still));
    }

    /// <summary>The stage has the window's own pixels.</summary>
    public void Pixels(Vector2 window) => Stage.Size = new Vector2I(Math.Max(8, (int)window.X), Math.Max(8, (int)window.Y));

    void StageControls()
    {
        var above = OnGlass(framingBar);
        stageArea.AddChild(above);
        void PlaceAbove() => above.Position = new Vector2((stageArea.Size.X - above.Size.X) / 2, 0);
        above.Resized += PlaceAbove;
        stageArea.Resized += PlaceAbove;

        var bottom = Kit.Row(10);
        var turn = Kit.Row(6);
        turn.AddChild(new RoundButton("arrow-counter-clockwise", 54, $"{CreatorText.TurnLeft} (←)", () => Stage.Turn(-TurnStep)) { Name = "TurnLeft" });
        turn.AddChild(new RoundButton("person", 54, $"{CreatorText.Front} (F)", FaceFront) { Name = "Front" });
        turn.AddChild(new RoundButton("arrow-clockwise", 54, $"{CreatorText.TurnRight} (→)", () => Stage.Turn(TurnStep)) { Name = "TurnRight" });
        bottom.AddChild(turn);
        bottom.AddChild(OnGlass(poseBar));
        SculptControls(bottom);
        stageArea.AddChild(bottom);
        void PlaceBottom()
        {
            // (A narrow window, large letters: closer together, and not onto the rail and the drawer.)
            foreach (var (row, wide, close) in new[] { (bottom, 10, 4), (turn, 6, 1) }) row.AddThemeConstantOverride("separation", wide);
            if (bottom.GetCombinedMinimumSize().X > stageArea.Size.X)
                foreach (var (row, wide, close) in new[] { (bottom, 10, 4), (turn, 6, 1) }) row.AddThemeConstantOverride("separation", close);
            bottom.ResetSize();
            bottom.Position = new Vector2((stageArea.Size.X - bottom.Size.X) / 2, stageArea.Size.Y - bottom.Size.Y);
        }
        var placing = false;
        void Again()
        {
            if (placing) return;
            placing = true;
            PlaceBottom();
            placing = false;
        }
        bottom.Resized += Again;
        bottom.MinimumSizeChanged += Again;
        stageArea.Resized += Again;

        var fitRow = Kit.Row(10);
        fitRow.AddChild(new Spinner());
        fitRow.AddChild(HudParts.Text("CrValue", CreatorText.Fitting));
        fitting.AddChild(fitRow);
        stageArea.AddChild(fitting);
        void PlaceFit() => fitting.Position = new Vector2((stageArea.Size.X - fitting.Size.X) / 2, stageArea.Size.Y - bottom.Size.Y - fitting.Size.Y - 14);
        fitting.Resized += PlaceFit;
        stageArea.Resized += PlaceFit;

        toastText.HorizontalAlignment = HorizontalAlignment.Center;
        toast.AddChild(toastText);
        stageArea.AddChild(toast);
        // Under the framing bar at the top of the stage, where it covers sky rather than the feet and the
        // turn and pose controls along the bottom.
        void PlaceToast() => toast.Position = new Vector2((stageArea.Size.X - toast.Size.X) / 2, above.Size.Y + 10);
        toast.Resized += PlaceToast;
        stageArea.Resized += PlaceToast;
        above.Resized += PlaceToast;
    }

    /// <summary>A bar of its own for a few pills in a row.</summary>
    static GlassSheet OnGlass(Control inner)
    {
        var bar = new GlassSheet(0) { Glaze = Glaze.Panel with { Radius = 28 } };
        bar.Pad(6, 6);
        bar.AddChild(inner);
        return bar;
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    /// <summary>A pill; <paramref name="fk"/> names it so focus comes back to it after a render, <paramref name="on"/> makes it one of a choice.</summary>
    internal static Pill Btn(Of kind, string text, Action? pressed, string? fk = null, string? tip = null, bool? on = null)
    {
        var pill = new Pill(text, kind == Of.Main ? Kit.Green : Kit.Clear, kind == Of.Main ? 20 : 19, kind == Of.Main ? 700 : 660)
        {
            Bare = kind == Of.Link || kind == Of.Tab && on != true,
            Warn = kind == Of.Danger,
            High = kind == Of.Number ? 38 : 44,
            Pad = kind switch { Of.Main or Of.Danger => 20, Of.Link => 10, Of.Number => 13, _ => 16 },
            On = on == true,
            Tip = tip ?? "",
        };
        if (pressed != null) pill.Pressed += pressed;
        if (fk != null) pill.SetMeta("fk", fk);
        return pill;
    }

    /// <summary>A small button on a panel that is only an icon.</summary>
    internal static MiniButton Small(string icon, string tip, Action pressed, string? fk = null, Color? colour = null)
    {
        var b = new MiniButton(icon, colour ?? Kit.Ink) { Tip = tip };
        b.Pressed += pressed;
        if (fk != null) b.SetMeta("fk", fk);
        return b;
    }

    /// <summary>Greyed out or not; what it says under the pointer stays.</summary>
    static T Shut<T>(T button, bool shut) where T : KitButton
    {
        if (button.Disabled != shut) button.Refuse(shut ? "" : null);
        return button;
    }

    static double Seed() => GD.Randi() >> 1;

    string? FocusKey()
    {
        var f = GetViewport()?.GuiGetFocusOwner();
        return f != null && f.HasMeta("fk") ? f.GetMeta("fk").AsString() : null;
    }

    /// <summary>Around every rebuilding of a part: the keyboard is afterwards where it was, on the same thing made anew, or by what stands in its place.</summary>
    void Anew(Action build)
    {
        var fk = FocusKey();
        var caret = GetViewport()?.GuiGetFocusOwner() is LineEdit le && le.HasMeta("fk") ? le.CaretColumn : (int?)null;
        using (Nav.Keep(this)) build();
        Refocus(fk, this, caret);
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
            if (child.IsQueuedForDeletion() || child is Control { Visible: false }) continue;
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
        Anew(() =>
        {
            RenderTop(vm);
            RenderRail(vm);
            RenderDrawer(vm);
            RenderStrip(vm.Strip);
            RenderStageBars(d);
        });
        ArrangeSoon();
        spotsStale = true;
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
        var people = session.Draft().Members;
        // (Somebody came or went: the new ones' places have moved.)
        if (people.Count != seated)
        {
            sat.Clear();
            Studio?.DropDrafts("new:");
        }
        seated = people.Count;
        foreach (var m in t.Members)
        {
            // (Their name stands beside, in its field.)
            var pick = new HeadRound(50) { On = m.Selected, Tip = m.First == "" ? CreatorText.NewPerson : $"{m.First} {m.Family}".Trim(), Name = $"Member{m.Index}" };
            pick.Of(FaceOf(people[m.Index], m.Index, m.Selected));
            pick.Pressed += () => Run(t.SelectMember(m.Index));
            pick.SetMeta("fk", $"member:{m.Index}");
            var called = pick.Tip;
            pick.FocusEntered += () => TagWith(pick, called);
            pick.FocusExited += () => TagWith(null, "");
            members.AddChild(pick);
            if (m.Selected && t.CanRemove) members.AddChild(Small("x", CreatorText.Fmt(CreatorText.RemovePerson, m.First), () => RemoveMember(m.Index), $"member-rm:{m.Index}"));
        }
        var add = new RoundButton("plus", 46, CreatorText.AddPerson) { Name = "AddPerson" };
        add.SetMeta("fk", "member-add");
        add.Pressed += () => OpenMenu(add, AddMenu());
        members.AddChild(add);

        if (!first.HasFocus()) first.Text = t.First;
        if (!family.HasFocus()) family.Text = t.Family;
        HudParts.Clear(frameSeg);
        foreach (var (f, label) in new[] { ("feminine", CreatorText.FrameFeminine), ("masculine", CreatorText.FrameMasculine) })
            frameSeg.AddChild(Btn(Of.Choice, label, () => Run(t.SetFrame(f)), $"frame:{f}", CreatorText.Frame, t.Frame == f));
        Shut(undo, !t.CanUndo);
        Shut(redo, !t.CanRedo);
        undo.Tip = $"{t.UndoTitle} (Ctrl+Z)";
        redo.Tip = $"{t.RedoTitle} (Ctrl+Shift+Z)";
        looksBtn.On = vm.Drawer.Zone == "looks";
    }

    static Hearth.Play.FaceStudio? Studio => Faces.Source as Hearth.Play.FaceStudio;
    readonly Dictionary<string, (LookV2 Look, Wearing Worn)> sat = new();
    int seated;

    /// <summary>
    /// Whose picture stands in a member's round. Somebody changed or new here has it made from the draft. The one being worked on stands large
    /// beside it, so theirs is made when another is chosen, not at every step.
    /// </summary>
    string FaceOf(Member m, int index, bool selected)
    {
        var id = m.AgentId ?? $"new:{index}";
        if (Studio is not { } studio) return id;
        if (selected && (m.AgentId != null || sat.ContainsKey(id))) return id;
        if (sat.TryGetValue(id, out var had) && ReferenceEquals(had.Look, m.Look) && had.Worn == m.Wearing) return id;
        var asTheyWere = m.AgentId != null && start.Any((s) => s.AgentId == m.AgentId && ReferenceEquals(s.Look, m.Look) && s.Wearing == m.Wearing);
        studio.Draft(id, asTheyWere ? null : CreatorDraft.Project(m.Look, m.Wearing, cat));
        sat[id] = (m.Look, m.Wearing);
        return id;
    }

    readonly Caption nameTag = new(16, 8) { Visible = false };
    readonly Label nameWords = HudParts.Text("CrHint");

    /// <summary>Whose round the keyboard is on, under it: the pointer has its tooltip for that.</summary>
    void TagWith(Control? round, string name)
    {
        nameTag.Visible = round != null && Nav.On;
        if (!nameTag.Visible) return;
        nameWords.Text = name;
        HudParts.Later(nameTag, () =>
        {
            if (!IsInstanceValid(round)) return;
            nameTag.ResetSize();
            var at = round!.GetGlobalRect();
            nameTag.Position = new Vector2(Math.Max(Edge, at.GetCenter().X - nameTag.Size.X / 2), at.End.Y + 14);
        });
    }

    Control AddMenu()
    {
        var col = HudParts.Column(2);
        var t = lastVm!.Top;
        foreach (var (icon, words, copy) in new[] { ("person", CreatorText.NewPerson, false), ("copy", CreatorText.Fmt(CreatorText.CopyPerson, t.First), true) })
        {
            var item = Btn(Of.Link, words, () => { CloseMenu(); Run(t.AddMember(copy)); });
            item.Icon = icon;
            col.AddChild(item);
        }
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
            var zone = z.Id;
            var b = new RoundButton(z.Label switch
            {
                "Body" => "person", "Face" => "smiley", "Hair" => "scissors", "Skin" => "drop", "Makeup" => "paint-brush-broad", "Outfits" => "t-shirt",
                "Accessories" => "sunglasses", "Looks" => "palette", "Story" => "book-open-text", _ => "sparkle",
            }, round, $"{z.Label} ({z.Key})", () => Run(vm.GoZone(zone)), z.Label) { On = z.Selected, Name = z.Label };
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
            framingBar.AddChild(Btn(Of.Tab, CreatorText.Framings[f], () => Run(new VmAction { View = new ViewPatch { Framing = id } }), $"framing:{f}", null, d.View.Framing == f));
        }
        HudParts.Clear(poseBar);
        foreach (var p in PoseIds)
        {
            var id = p;
            poseBar.AddChild(Btn(Of.Tab, CreatorText.PoseNames[p], () =>
            {
                pose = id;
                Stage.SetPose(id);
                Anew(() => RenderStageBars(session.Draft()));
            }, $"pose:{p}", null, pose == p));
        }
    }

    void RenderStrip(StripVM? s)
    {
        if (strip.Visible != (s != null)) { strip.Visible = s != null; ArrangeSoon(); }
        HudParts.Clear(strip);
        otherPips.Clear();
        outfitName = null;
        if (s == null) return;
        var row = Kit.Row(14);
        strip.AddChild(row);
        var occ = Kit.Row(4);
        occ.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var o in s.Occasions)
        {
            var g = Kit.Column(6);
            var occId = o.Id;
            g.AddChild(Btn(Of.Choice, o.Label, () => Run(s.Select(occId, null)), $"occ:{o.Id}", null, o.Selected));
            var pips = Kit.Row(2);
            pips.Alignment = BoxContainer.AlignmentMode.Center;
            foreach (var p in o.Outfits)
            {
                var pid = p.Id;
                pips.AddChild(Btn(Of.Number, p.Label, () => Run(s.Select(occId, pid)), $"pip:{o.Id}:{p.Id}",
                    p.IsDefault ? $"{p.Name}, {CreatorText.OutfitIsDefault}" : p.Name, p.Selected));
            }
            if (o.Selected && s.CanAdd)
            {
                var add = new RoundButton("plus", 38, $"{CreatorText.OutfitAdd}: {CreatorText.OutfitAddFresh}", () => Run(s.Add("default", Seed())));
                add.SetMeta("fk", "strip:add");
                pips.AddChild(add);
            }
            g.AddChild(pips);
            if (!o.Selected) otherPips.Add(pips);
            occ.AddChild(g);
        }
        row.AddChild(occ);
        var cur = s.Current;
        var title = HudParts.Column(0);
        title.AddChild(HudParts.Text("CrSmall", CreatorLabels.OCCASION_LABELS.TryGetValue(cur.Occasion, out var ol) ? ol : cur.Occasion));
        var nameRow = HudParts.Row(6);
        nameRow.AddChild(outfitName = HudParts.Text("CrStrong", cur.Name));
        if (s.IsDefault && cur.Count > 1) nameRow.AddChild(HudParts.Text("CrSmall", $"· {CreatorText.OutfitIsDefault}"));
        title.AddChild(nameRow);
        title.CustomMinimumSize = new Vector2(150, 0);
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(title);
        var actions = HudParts.Row(2);
        void Act(string icon, string tip, Action fn, bool disabled, string fk) => actions.AddChild(Shut(Small(icon, tip, fn, fk), disabled));
        Act("copy", CreatorText.OutfitDuplicate, () => Run(s.Add("copy", Seed())), !s.CanAdd, "strip:dup");
        Act("pencil-simple", CreatorText.OutfitRename, () => Prompt(CreatorText.OutfitRename, CreatorText.OutfitName, cur.Name, CreatorText.OutfitRename,
            (name) => { if (lastVm?.Strip is { } st) Run(st.Rename(name)); }), false, "strip:rename");
        Act("star", s.IsDefault ? CreatorText.OutfitIsDefault : CreatorText.OutfitDefault, () => Run(s.MakeDefault()), s.IsDefault, "strip:default");
        Act("dice-five", CreatorText.OutfitReroll, () => Run(s.Reroll(Seed())), false, "strip:reroll");
        Act("floppy-disk", CreatorText.OutfitSave, () => SaveFlow("outfit"), false, "strip:save");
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
            if (toastLeft <= 0) Kit.Show(toast, false);
        }
        fitFor = Stage.Fitting ? fitFor + delta : 0;
        var showFit = fitFor > 0.15;
        if (showFit != fitting.Visible) fitting.Visible = showFit;
    }

    public void Toast(string text, double seconds = ToastSeconds)
    {
        toastText.Text = text;
        // (One line if there is room for it.)
        toastText.AutowrapMode = TextServer.AutowrapMode.Off;
        toastText.CustomMinimumSize = Vector2.Zero;
        var most = Math.Min(860, Math.Max(300, stageArea.Size.X - 60));
        if (toastText.GetCombinedMinimumSize().X > most)
        {
            toastText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            toastText.CustomMinimumSize = new Vector2(most, 0);
            // (How high it is follows from how wide it is now, not from how wide it will be.)
            toastText.Size = new Vector2(most, 0);
        }
        toast.ResetSize();
        HudParts.Later(toast, () => toast.ResetSize());
        Kit.Show(toast, true);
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

    Control? cameFrom;
    string? cameKey;
    bool fenced;

    /// <summary>While a menu or a question is open, the keyboard goes round in it and not behind it.</summary>
    void Fence()
    {
        if (fenced) return;
        fenced = true;
        (cameFrom, cameKey) = (GetViewport()?.GuiGetFocusOwner(), FocusKey());
        foreach (var child in GetChildren()) if (child is Control part && part != overlay) part.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
    }

    /// <summary>The last of them is closed: the keyboard is back where it came from.</summary>
    void Unfence()
    {
        if (!fenced || menu != null || dialog != null) return;
        fenced = false;
        foreach (var child in GetChildren()) if (child is Control part && part != overlay) part.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Inherited;
        if (IsInstanceValid(cameFrom) && cameFrom!.IsInsideTree() && cameFrom.IsVisibleInTree()) cameFrom.GrabFocus();
        else Refocus(cameKey, this);
        cameFrom = null;
    }

    void OpenMenu(Control anchor, Control content, string? at = null)
    {
        CloseMenu();
        Fence();
        var catcher = new Control { Name = "Menu", MouseFilter = MouseFilterEnum.Stop };
        catcher.SetAnchorsPreset(LayoutPreset.FullRect);
        catcher.GuiInput += (e) => { if (e is InputEventMouseButton { Pressed: true }) CloseMenu(); };
        var panel = new GlassSheet(16);
        panel.AddChild(content);
        catcher.AddChild(panel);
        overlay.AddChild(catcher);
        menu = catcher;
        var under = anchor.GetGlobalRect();
        var origin = GetGlobalRect().Position;
        panel.Position = under.Position - origin + new Vector2(0, under.Size.Y + 6);
        panel.Resized += () =>
        {
            var x = Math.Min(panel.Position.X, Size.X - panel.Size.X - 8);
            panel.Position = new Vector2(Math.Max(8, x), panel.Position.Y);
        };
        Kit.Show(panel, true, new Vector2(0, -8));
        HudParts.Later(content, () => ((at == null ? null : Find(content, at)) ?? HudParts.FirstFocus(content))?.GrabFocus());
    }

    /// <summary>Opens a menu or the question on leaving (for previews).</summary>
    public void OpenUp(string what) => HudParts.Later(this, () =>
    {
        if (what == "shuffle") OpenShuffleMenu();
        else if (what == "add") OpenMenu(members.GetChild<Control>(-1), AddMenu());
        else Confirm(CreatorText.CancelQ, CreatorText.CancelBody, CreatorText.Discard, true, () => { }, CreatorText.KeepEditing);
    });

    bool CloseMenu()
    {
        if (menu == null) return false;
        menu.QueueFree();
        menu = null;
        Unfence();
        return true;
    }

    void OpenShuffleMenu() => OpenShuffleMenu(null);

    void OpenShuffleMenu(string? at)
    {
        if (lastVm == null) return;
        OpenMenu(shuffleCaret, ShuffleMenu(), at);
    }

    Control ShuffleMenu()
    {
        var vm = lastVm!;
        var col = HudParts.Column(8);
        var head = HudParts.Row(10);
        head.AddChild(HudParts.Text("CrStrong", CreatorText.ShuffleTitle));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        head.AddChild(Btn(Of.Link, CreatorText.ShuffleAll, () => SetParts(LookRandom.RANDOM_PARTS.ToList()), "shuffle:*"));
        head.AddChild(Btn(Of.Link, CreatorText.ShuffleNone, () => SetParts(new List<string>()), "shuffle:-"));
        col.AddChild(head);
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        foreach (var p in vm.Shuffle.Parts)
        {
            var id = p.Id;
            var tick = new CheckRow(p.Label, p.On, (on) => SetParts(on ? ui.ShuffleParts.Append(id).ToList() : ui.ShuffleParts.Where((x) => x != id).ToList()));
            tick.SetMeta("fk", $"shuffle:{p.Id}");
            if (p.Locked) tick.Refuse(CreatorText.ShuffleLocked);
            grid.AddChild(tick);
        }
        col.AddChild(grid);
        var now = Btn(Of.Main, CreatorText.ShuffleRun, () => { CloseMenu(); RunShuffle(); });
        now.Icon = "dice-five";
        now.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        col.AddChild(now);
        return col;

        void SetParts(List<string> parts)
        {
            var fk = FocusKey();
            Run(new VmAction { Ui = new UiPatch { ShuffleParts = parts } });
            if (menu != null) OpenShuffleMenu(fk);
        }
    }

    void Modal(string title, string? body, Control? field, string ok, bool danger, string cancel, Func<bool> yes)
    {
        CloseDialog();
        Fence();
        var shade = new ColorRect { Color = new Color(0.03f, 0.08f, 0.14f, 0.34f), MouseFilter = MouseFilterEnum.Stop, Name = "Dialog" };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        var panel = new GlassPanel(title, 460);
        panel.Closed += () => CloseDialog();
        shade.AddChild(panel);
        if (body != null) panel.Body.AddChild(Kit.Words(body, 19, 560, wrap: true, most: panel.Inner));
        if (field != null) panel.Body.AddChild(field);
        var row = Kit.Row(8);
        row.Alignment = BoxContainer.AlignmentMode.End;
        row.AddChild(Btn(Of.Plain, cancel, () => CloseDialog()));
        var okBtn = Btn(danger ? Of.Danger : Of.Main, ok, () => { if (yes()) CloseDialog(false); });
        row.AddChild(okBtn);
        panel.Foot.AddChild(row);
        void Centre()
        {
            panel.Fit(Vector2.Zero, Size.Y - 120);
            panel.Position = ((Size - panel.Size) / 2).Round();
        }
        overlay.AddChild(shade);
        dialog = shade;
        Centre();
        HudParts.Later(panel, Centre);
        Kit.Show(panel, true);
        HudParts.Later(panel, () => (field is LineEdit or TextEdit ? field : okBtn).GrabFocus());
    }

    void CloseDialog(bool cancelled = true)
    {
        if (dialog == null) return;
        dialog.QueueFree();
        dialog = null;
        Unfence();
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
            var area = new TextEdit { Text = value, ThemeTypeVariation = "CrArea", CustomMinimumSize = new Vector2(400, 130), WrapMode = TextEdit.LineWrappingMode.Boundary };
            field = area;
            read = () => area.Text;
        }
        else
        {
            var input = new LineEdit { Text = value, PlaceholderText = label, SelectAllOnFocus = true };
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
        // (A line that Escape has ended the typing in still has the focus: the next Escape is the creator's.)
        bool typing = focus is TextEdit || focus is LineEdit line && line.IsEditing();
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
            // (Asked for by a key, the question shows which answer the next key gives.)
            Nav.On = true;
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

    /// <summary>The HUD is asleep meanwhile: the kit hears of the keyboard and the mouse from here.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Tab })
        {
            Nav.On = true;
            // (With nothing focused it begins at the rail, or in what is open. Here, before the game hears of it: there Tab is the next person.)
            if (GetViewport().GuiGetFocusOwner() == null && HudParts.FirstFocus(dialog ?? menu ?? (Node)rail) is { } begin)
            {
                begin.GrabFocus();
                GetViewport().SetInputAsHandled();
            }
        }
        // (Keys only: what the mouse left the focus on does not get Enter or Space unseen. The mouse moves the focus itself.)
        else Nav.See(e, e is InputEventMouse ? null : GetViewport(), open: true);
        if (nameTag.Visible && !Nav.On) nameTag.Visible = false;
    }

    public override void _Ready()
    {
        Pictures.Busy = () => Stage.Fitting;
        if (Studio is { } studio) studio.Hold = () => Stage.Fitting;
        AddChild(Pictures);
        Render();
        // The keys, once, for a few seconds; then it fades.
        HudParts.Later(this, () => { Arrange(); Toast(CreatorText.KeysHelp, KeysSeconds); });
    }

    public override void _ExitTree()
    {
        unsubscribe();
        Studio?.DropDrafts();
    }
}

/// <summary>The fitting ring.</summary>
public partial class Spinner : Control
{
    float turn;

    public Spinner()
    {
        CustomMinimumSize = new Vector2(22, 22);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        turn += (float)delta * 5;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawArc(Size / 2, 9, 0, Mathf.Tau, 32, CreatorStyle.InkA(0.18f), 3, true);
        DrawArc(Size / 2, 9, turn, turn + 1.8f, 16, CreatorStyle.Green, 3, true);
    }
}
