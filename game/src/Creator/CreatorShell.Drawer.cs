using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Sim.Look;
using Hearth.Hud;
using Hearth.Hud.Glass;

namespace Hearth.Creator;

/// <summary>ui/drawer.ts and its section views: the drawer head (crumb, title, dice, padlock, reset), tabs, filters and sections.</summary>
public partial class CreatorShell
{
    readonly GlassPanel drawer = new("") { Name = "Drawer", Stays = true };
    MiniButton dice = null!, lockBtn = null!, resetBtn = null!;
    readonly HFlowContainer tabs = Flow(6);
    readonly VBoxContainer filters = Kit.Column(8);
    /// <summary>The filters themselves, when they are open: above the tiles, and scrolled with them, for they can be longer than the drawer.</summary>
    readonly VBoxContainer choices = Kit.Column(8);
    readonly VBoxContainer body = Kit.Column(18);
    bool filtersOpen;
    string libKind = "person";
    string lastPlace = "";

    static HFlowContainer Flow(int gap)
    {
        var flow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        flow.AddThemeConstantOverride("h_separation", gap);
        flow.AddThemeConstantOverride("v_separation", gap);
        return flow;
    }

    Control DrawerPanel()
    {
        dice = Small("dice-five", CreatorText.SectionShuffle, () => { if (lastVm?.Drawer.Shuffle is { } s) Run(s(Seed())); }, "drawer:dice", Kit.White);
        lockBtn = Small("lock-key-open", CreatorText.SectionLock, () => { if (lastVm?.Drawer.ToggleLock is { } a) Run(a); }, "drawer:lock", Kit.White);
        resetBtn = Small("arrow-counter-clockwise", CreatorText.SectionReset, () => { if (lastVm?.Drawer.Reset is { } a) Run(a); }, "drawer:reset", Kit.White);
        (dice.Name, lockBtn.Name, resetBtn.Name) = ("SectionDice", "SectionLock", "PutBack");
        foreach (var b in new[] { dice, lockBtn, resetBtn }) drawer.OnHeading(b);
        tabs.Name = "Tabs";
        drawer.Top.AddChild(tabs);
        drawer.Top.AddChild(filters);
        drawer.Body.AddChild(choices);
        drawer.Body.AddChild(body);
        foreach (var part in new Control[] { drawer.Top, choices, body }) part.MinimumSizeChanged += ArrangeSoon;
        return drawer;
    }

    void RenderDrawer(ShellVM vm)
    {
        var d = vm.Drawer;
        var place = $"{d.Zone}/{d.Tab}";
        var keep = place == lastPlace ? drawer.Down : 0;
        if (place != lastPlace) filtersOpen = false;
        lastPlace = place;
        // (Which of its pages is open, the green tab says.)
        drawer.Title = vm.Tabs.Count >= 2 || d.Title == "" ? d.Crumb : d.Title;
        dice.Visible = d.Shuffle != null;
        lockBtn.Visible = d.Part != null;
        // (It keeps its place with nothing to put back: the dice beside it must not slide from under the pointer.)
        resetBtn.Visible = d.Part != null;
        Shut(resetBtn, !d.CanReset);
        lockBtn.Tip = d.Locked ? CreatorText.SectionUnlock : CreatorText.SectionLock;
        lockBtn.Icon = d.Locked ? "lock-key" : "lock-key-open";

        HudParts.Clear(tabs);
        foreach (var t in vm.Tabs)
        {
            var id = t.Id;
            tabs.AddChild(Btn(Of.Choice, t.Label, () => Run(vm.GoTab(id)), $"tab:{t.Id}", null, t.Selected));
        }
        tabs.Visible = vm.Tabs.Count >= 2;

        HudParts.Clear(filters);
        HudParts.Clear(choices);
        filters.Visible = d.Filters != null;
        choices.Visible = d.Filters != null && filtersOpen;
        drawer.Top.Visible = tabs.Visible || filters.Visible;
        if (d.Filters != null) FilterBar(d.Filters);

        HudParts.Clear(body);
        // (Pictures waiting for tiles no longer shown are dropped; the drawer asks again for its own.)
        Pictures.Clear();
        foreach (var s in d.Sections)
            if (SectionView(s) is { } c) body.AddChild(c);
        Callable.From(() => drawer.Down = keep).CallDeferred();
    }

    /// <summary>Open the filter panel (for previews).</summary>
    public void OpenFilters()
    {
        filtersOpen = true;
        if (lastVm != null) RenderDrawer(lastVm);
    }

    // ── filters (filters.ts) ────────────────────────────────────────────────

    void FilterBar(FiltersVM vm)
    {
        var state = ui.Filters;
        void Set(FilterState f) => Run(new VmAction { Ui = new UiPatch { Filters = f } });
        var bar = HudParts.Row(8);
        var search = new TextField(CreatorText.Search, null, 200) { Name = "FilterSearch", Text = vm.Text, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        search.Changed += (t) => Set(state with { Text = t });
        search.SetMeta("fk", "filter:search");
        bar.AddChild(search);
        var toggle = Btn(Of.Choice, CreatorText.Filters, () =>
        {
            filtersOpen = !filtersOpen;
            if (lastVm != null) Anew(() => RenderDrawer(lastVm));
            Callable.From(drawer.Rewind).CallDeferred();
        }, "filter:toggle", null, filtersOpen || vm.Active > 0);
        (toggle.Icon, toggle.Name) = ("funnel", "FilterToggle");
        if (vm.Active > 0) toggle.Note = $"{vm.Active}";
        bar.AddChild(toggle);
        filters.AddChild(bar);
        if (!filtersOpen) return;
        var panel = choices;
        if (vm.Everything is { } every)
        {
            var cb = new CheckRow(CreatorText.ShowEverything, every, (on) => Set(state with { Everything = on }));
            cb.SetMeta("fk", "filter:everything");
            panel.AddChild(cb);
        }
        foreach (var g in vm.Groups)
        {
            panel.AddChild(HudParts.Text("CrHead", g.Label));
            var row = Flow(6);
            foreach (var o in g.Options)
            {
                var gid = g.Id;
                var oid = o.Id;
                KitButton b;
                if (g.Id == "family" && o.Hex != null)
                {
                    b = new Swatch(o.Hex, o.On, $"{g.Label}: {o.Label}", () => Set(CreatorVM.ToggleFilter(state, gid, oid)));
                    b.SetMeta("fk", $"filter:{g.Id}:{o.Id}");
                }
                else
                {
                    var one = Btn(Of.Choice, o.Label, () => Set(CreatorVM.ToggleFilter(state, gid, oid)), $"filter:{g.Id}:{o.Id}", null, o.On);
                    if (o.Count is { } n) one.Note = $"{n}";
                    b = one;
                }
                row.AddChild(b);
            }
            panel.AddChild(row);
        }
        var clear = Shut(Btn(Of.Plain, CreatorText.ClearFilters, () => Set(FilterState.EMPTY)), vm.Active == 0 && vm.Text == "");
        clear.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        panel.AddChild(clear);
    }

    // ── sections ────────────────────────────────────────────────────────────

    static Control Head(string text, string? scope = null)
    {
        var row = HudParts.Row(8);
        row.AddChild(HudParts.Text("CrHead", text));
        if (scope != null)
        {
            var s = HudParts.Text("CrSmall", scope);
            s.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            s.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(s);
        }
        return row;
    }

    Control? SectionView(Section s)
    {
        switch (s)
        {
            case Section.Note n:
                return HudParts.Text(n.Tone == "warn" ? "CrWarn" : "CrNote", n.Text, true);
            case Section.Heading h:
                return Head(h.Text, h.Scope);
            case Section.Pad p:
                return PadView(p);
            case Section.Sliders sl:
            {
                var col = Kit.Column(12);
                if (sl.Title != null) col.AddChild(Head(sl.Title));
                foreach (var r in sl.Rows) col.AddChild(SliderRow(r));
                if (sl.Rows.Count == 0) col.AddChild(HudParts.Text("CrNote", CreatorText.NothingYet));
                return col;
            }
            case Section.Tiles t:
                return TileGrid(t);
            case Section.Segmented sg:
            {
                var col = HudParts.Column(6);
                if (sg.Label != "") col.AddChild(Head(sg.Label));
                var row = Flow(6);
                foreach (var o in sg.Options)
                {
                    var id = o.Id;
                    var b = Btn(Of.Choice, o.Planned ? $"{o.Label} · {CreatorText.Soon}" : o.Label, () => Run(sg.Choose(id)), $"seg:{sg.Id}:{o.Id}", null, o.Selected);
                    row.AddChild(Shut(b, o.Disabled || o.Planned));
                }
                col.AddChild(row);
                return col;
            }
            case Section.Swatches sw:
                return SwatchRow(sw);
            case Section.Toggle tg:
            {
                var cb = new CheckRow(tg.Label, tg.On, (on) => Run(tg.Set(on)));
                cb.SetMeta("fk", $"toggle:{tg.Id}");
                return cb;
            }
            case Section.Presets pr:
                return PresetGrid(pr);
            case Section.Layers ly:
                return LayerList(ly);
            case Section.Bodymap bm:
            {
                var col = HudParts.Column(6);
                var grid = Flow(6);
                foreach (var r in bm.Regions)
                {
                    var go = r.Go;
                    grid.AddChild(Btn(Of.Choice, r.Marked ? $"{r.Label} •" : r.Label, () => Run(go), $"map:{bm.Id}:{r.Id}", null, r.Selected));
                }
                col.AddChild(grid);
                return col;
            }
            case Section.Chips ch:
            {
                var col = Kit.Column(8);
                col.AddChild(Head(ch.Title));
                foreach (var c in ch.List)
                {
                    var face = HudParts.Row(10);
                    face.AddChild(new Dot(c.Colour != null ? Color.FromHtml(c.Colour) : CreatorStyle.InkA(0.15f), 18));
                    var text = HudParts.Column(0);
                    text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    text.AddChild(HudParts.Text("CrSmall", c.Label));
                    text.AddChild(HudParts.Text("CrValue", c.Value));
                    face.AddChild(text);
                    face.AddChild(Kit.Icon("caret-right", 18, Kit.IconInk));
                    var go = c.Go;
                    var b = new GlassCard(face, () => Run(go));
                    b.SetMeta("fk", $"chip:{c.Id}");
                    col.AddChild(b);
                }
                return col;
            }
            case Section.Buttons bs:
            {
                var row = Flow(6);
                foreach (var b in bs.List)
                {
                    var act = b.Act;
                    row.AddChild(Shut(Btn(Of.Plain, b.Label, () => Run(act), $"btn:{bs.Id}:{b.Id}"), b.Disabled));
                }
                return row;
            }
            case Section.Library:
                return LibraryPanel();
            case Section.Pick pk:
            {
                var row = HudParts.Row(10);
                var text = HudParts.Column(0);
                text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                text.AddChild(HudParts.Text("CrValue", pk.Label));
                if (!string.IsNullOrEmpty(pk.Detail)) text.AddChild(HudParts.Text("CrSmall", pk.Detail));
                row.AddChild(text);
                var pick = new OptionButton { ThemeTypeVariation = "CrList", FitToLongestItem = false, CustomMinimumSize = new Vector2(210, 46) };
                pick.SetMeta("fk", $"pick:{pk.Id}");
                var ids = new List<string>();
                foreach (var o in pk.Options)
                {
                    pick.AddItem(o.Label);
                    pick.SetItemDisabled(ids.Count, o.Disabled);
                    if (o.Selected) pick.Selected = ids.Count;
                    ids.Add(o.Id);
                }
                var choose = pk.Choose;
                pick.ItemSelected += (i) => Run(choose(ids[(int)i]));
                row.AddChild(pick);
                return row;
            }
            case Section.Words wd:
            {
                var col = HudParts.Column(4);
                col.AddChild(HudParts.Text("CrSmall", wd.Label));
                var line = new LineEdit { Text = wd.Value, PlaceholderText = wd.Placeholder, MaxLength = wd.Max, CustomMinimumSize = new Vector2(0, 46) };
                line.SetMeta("fk", $"words:{wd.Id}");
                var set = wd.Set;
                void Keep()
                {
                    if (line.Text != wd.Value) Run(set(line.Text));
                }
                line.TextSubmitted += (_) => Keep();
                line.FocusExited += Keep;
                col.AddChild(line);
                return col;
            }
        }
        return null;
    }

    Control SliderRow(SliderVM r)
    {
        var col = HudParts.Column(2);
        var head = HudParts.Row(6);
        var label = HudParts.Text("CrValue", r.Planned ? $"{r.Label} · {CreatorText.Soon}" : r.Label);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(label);
        var value = HudParts.Text("CrFigure", Show(r.Value, r));
        head.AddChild(value);
        col.AddChild(head);
        var slider = new HSlider
        {
            MinValue = r.Min, MaxValue = r.Max, Step = r.Step > 0 ? r.Step : 0.01, Value = r.Value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 26), Editable = !r.Planned, TooltipText = r.Label,
            // (The wheel scrolls the drawer, whatever is under the pointer.)
            Scrollable = false,
        };
        slider.SetMeta("fk", $"slider:{r.Key}");
        var group = $"drag:{r.Key}";
        bool dragging = false;
        slider.DragStarted += () => { dragging = true; sliderDrag = true; };
        slider.ValueChanged += (v) =>
        {
            value.Text = Show(v, r);
            if (dragging)
            {
                if (r.Preview(v) is { } look) session.Preview(look);
                return;
            }
            // A click or an arrow-key nudge: one step (nudges in a row merge).
            Run(r.Set(v), group);
            session.EndGroup();
        };
        slider.DragEnded += (changed) =>
        {
            dragging = false;
            sliderDrag = false;
            if (changed)
            {
                Run(r.Set(slider.Value), group);
                session.EndGroup();
            }
            else
            {
                session.Preview(null);
                Render();
            }
        };
        slider.GuiInput += (e) =>
        {
            // Double-click puts it back to its default.
            if (e is InputEventMouseButton { DoubleClick: true, ButtonIndex: MouseButton.Left })
            {
                Run(r.Set(r.Def));
                slider.AcceptEvent();
            }
        };
        col.AddChild(slider);
        return col;
    }

    static string Show(double v, SliderVM r) => r.Max - r.Min > 2 ? Math.Round(v).ToString() : $"{Math.Round(v * 100)}";

    Control PadView(Section.Pad p)
    {
        var col = HudParts.Column(6);
        var pad = new BuildPad(p.X, p.Y);
        pad.SetMeta("fk", $"pad:{p.Id}");
        pad.Moved += (x, y) => { sliderDrag = true; session.Preview(p.Preview(x, y)); };
        pad.Released += (x, y) =>
        {
            sliderDrag = false;
            Run(p.Set(x, y), "drag:pad");
            session.EndGroup();
        };
        pad.Nudged += (x, y) =>
        {
            Run(p.Set(x, y), "drag:pad");
            session.EndGroup();
        };
        col.AddChild(pad);
        col.AddChild(HudParts.Text("CrSmall", CreatorText.PadHint));
        return col;
    }

    Control TileGrid(Section.Tiles t)
    {
        var col = HudParts.Column(8);
        col.AddChild(Head(t.Title, t.Scope));
        if (t.List.Count == 0)
        {
            col.AddChild(HudParts.Text("CrNote", t.Empty, true));
            return col;
        }
        var grid = new GridContainer { Columns = t.Wide ? 2 : 3 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        foreach (var tile in t.List)
        {
            var face = HudParts.Column(2);
            face.Alignment = BoxContainer.AlignmentMode.Center;
            var icon = new TileIcon(tile.Icon, tile.Colours, tile.None);
            face.AddChild(icon);
            Picture(t, tile, icon);
            var name = new Label
            {
                Text = tile.Planned ? $"{tile.Label} · {CreatorText.Soon}" : tile.Label, ThemeTypeVariation = "CrSmall", HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(100, 0), ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            if (tile.Selected) name.AddThemeColorOverride("font_color", CreatorStyle.Ink);
            face.AddChild(name);
            var id = tile.Id;
            var b = Shut(new GlassCard(face, () => Run(t.Choose(id)), tile.Label) { On = tile.Selected }, tile.Disabled || tile.Planned);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.SetMeta("fk", $"tile:{t.Id}:{tile.Id}");
            grid.AddChild(b);
        }
        col.AddChild(grid);
        return col;
    }

    /// <summary>
    /// A tile whose choice the figure draws shows the person wearing it (<see cref="TilePainter"/>): drawn
    /// once, kept, and the drawn glyph meanwhile.
    /// </summary>
    void Picture(Section.Tiles t, TileVM tile, TileIcon icon)
    {
        if (tile.None || tile.Planned || TilePictures.Framing(t.Slot) is not { } framing) return;
        var (look, wearing, render) = session.Current();
        var with = tile.Selected ? render : TilePictures.LookWith(look, wearing, cat, t.Choose(tile.Id));
        if (with != null) Picture(icon, with, t.Slot, framing);
    }

    void Picture(TileIcon icon, Hearth.Core.Sim.Appearance look, string slot, string framing)
    {
        if (TilePictures.Shown(look, slot, framing) is not { } shown) return;
        icon.ShowsAs(TilePainter.On(framing));
        icon.Picture = Pictures.Get(shown, framing, (tex) =>
        {
            if (IsInstanceValid(icon)) icon.Picture = tex;
        });
    }

    /// <summary>A preset's picture: the person with it on.</summary>
    TileIcon PresetIcon(Section.Presets pr, PresetVM p)
    {
        var (look, wearing, render) = session.Current();
        var framing = TilePictures.PresetFraming(pr.Id);
        var icon = new TileIcon(null, Array.Empty<string>(), false);
        icon.ShowsAs(TilePainter.On(framing));
        Picture(icon, (p.Selected ? render : TilePictures.LookWith(look, wearing, cat, pr.Choose(p.Id))) ?? render, "", framing);
        return icon;
    }

    Control SwatchRow(Section.Swatches sw)
    {
        var col = HudParts.Column(6);
        col.AddChild(Head(sw.Label == "" ? CreatorText.ColourLabel : sw.Label, sw.Custom ? CreatorText.Custom : null));
        var row = Flow(4);
        var groupAt = (sw.Groups ?? Array.Empty<SwatchGroup>()).GroupBy((g) => g.From).ToDictionary((g) => g.Key, (g) => g.First().Label);
        for (int i = 0; i < sw.List.Count; i++)
        {
            if (groupAt.TryGetValue(i, out var gl) && gl != "")
            {
                var l = HudParts.Text("CrSmall", gl);
                l.CustomMinimumSize = new Vector2(430, 0);
                row.AddChild(l);
            }
            var s = sw.List[i];
            var hex = s.Hex;
            var b = new Swatch(s.Hex, s.Selected, s.Label, () => Run(sw.Choose(hex)));
            b.SetMeta("fk", $"swatch:{sw.Id}:{s.Hex}");
            row.AddChild(b);
        }
        if (sw.Custom && sw.Value != "")
        {
            row.AddChild(new Swatch(sw.Value, true, $"{CreatorText.Custom} {sw.Value}", null));
        }
        // "+": the free colour picker.
        var picker = new ColorPickerButton
        {
            Color = sw.Value != "" ? Color.FromHtml(sw.Value) : new Color(0.53f, 0.53f, 0.53f), EditAlpha = false, TooltipText = CreatorText.AddColour,
            CustomMinimumSize = new Vector2(40, 40), ThemeTypeVariation = "CrPick",
        };
        picker.SetMeta("fk", $"swatch:{sw.Id}:add");
        picker.PopupClosed += () =>
        {
            var hex = "#" + picker.Color.ToHtml(false).ToLowerInvariant();
            if (hex != sw.Value.ToLowerInvariant()) Run(sw.Choose(hex));
        };
        var plus = Kit.Icon("plus", 18, Kit.IconInk);
        plus.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        picker.AddChild(plus);
        row.AddChild(picker);
        col.AddChild(row);
        return col;
    }

    Control PresetGrid(Section.Presets pr)
    {
        var col = HudParts.Column(8);
        col.AddChild(Head(pr.Title));
        if (pr.List.Count == 0)
        {
            col.AddChild(HudParts.Text("CrNote", pr.Empty, true));
            return col;
        }
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        foreach (var p in pr.List)
        {
            var face = HudParts.Column(2);
            face.Alignment = BoxContainer.AlignmentMode.Center;
            face.AddChild(PresetIcon(pr, p));
            face.AddChild(new Label { Text = p.Label, ThemeTypeVariation = "CrSmall", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(100, 0) });
            var id = p.Id;
            var b = new GlassCard(face, () => Run(pr.Choose(id)), p.Label) { On = p.Selected };
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.SetMeta("fk", $"preset:{pr.Id}:{p.Id}");
            grid.AddChild(b);
        }
        col.AddChild(grid);
        return col;
    }

    Control LayerList(Section.Layers ly)
    {
        var col = HudParts.Column(6);
        col.AddChild(Head(ly.Title));
        if (ly.Rows.Count == 0) col.AddChild(HudParts.Text("CrNote", ly.Empty, true));
        foreach (var r in ly.Rows)
        {
            var panel = new GlassSheet(12) { Glaze = r.Selected ? Glaze.Chosen with { Radius = 18 } : Glaze.Card };
            var c = HudParts.Column(4);
            panel.AddChild(c);
            var top = HudParts.Row(8);
            top.AddChild(new Dot(r.Colour != null ? Color.FromHtml(r.Colour) : CreatorStyle.InkA(0.15f), 18));
            var sel = r.Select;
            var name = Btn(Of.Link, r.Detail != "" ? $"{r.Label} · {r.Detail}" : r.Label, () => Run(sel), $"layer:{ly.Id}:{r.Id}");
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            top.AddChild(name);
            var rem = r.Remove;
            top.AddChild(Small("trash", CreatorText.Remove, () => Run(rem), $"layer-rm:{ly.Id}:{r.Id}"));
            c.AddChild(top);
            c.AddChild(SliderRow(r.Amount));
            col.AddChild(panel);
        }
        return col;
    }
}

/// <summary>A small filled circle.</summary>
public partial class Dot : Control
{
    readonly Color colour;
    public Dot() : this(Colors.Gray, 10) { }
    public Dot(Color colour, float size)
    {
        this.colour = colour;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }
    public override void _Draw()
    {
        DrawCircle(Size / 2, Math.Min(Size.X, Size.Y) / 2, colour, true, -1, true);
        DrawArc(Size / 2, Math.Min(Size.X, Size.Y) / 2, 0, Mathf.Tau, 24, CreatorStyle.InkA(0.18f), 1, true);
    }
}

/// <summary>pad.ts: the build pad, softness across and muscle up, dragged or nudged with the arrows.</summary>
public partial class BuildPad : Control
{
    readonly SliderVM xs, ys;
    double x, y;
    bool down;
    public event Action<double, double>? Moved, Released, Nudged;

    public BuildPad() : this(null!, null!) { }

    public BuildPad(SliderVM x, SliderVM y)
    {
        xs = x;
        ys = y;
        if (x != null)
        {
            this.x = x.Value;
            this.y = y.Value;
        }
        CustomMinimumSize = new Vector2(0, 200);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.Cross;
        TooltipText = CreatorText.PadHint;
    }

    double Nx => (x - xs.Min) / (xs.Max - xs.Min);
    double Ny => (y - ys.Min) / (ys.Max - ys.Min);

    void At(Vector2 p)
    {
        var r = Inner();
        double fx = Math.Clamp((p.X - r.Position.X) / r.Size.X, 0, 1);
        double fy = Math.Clamp(1 - (p.Y - r.Position.Y) / r.Size.Y, 0, 1);
        x = xs.Min + fx * (xs.Max - xs.Min);
        y = ys.Min + fy * (ys.Max - ys.Min);
        QueueRedraw();
    }

    Rect2 Inner() => new(new Vector2(2, 2), Size - new Vector2(4, 4));

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b:
                if (b.Pressed)
                {
                    down = true;
                    GrabFocus();
                    At(b.Position);
                    Moved?.Invoke(x, y);
                }
                else if (down)
                {
                    down = false;
                    Released?.Invoke(x, y);
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion m when down:
                At(m.Position);
                Moved?.Invoke(x, y);
                AcceptEvent();
                break;
            case InputEventKey { Pressed: true } k when k.Keycode is Key.Left or Key.Right or Key.Up or Key.Down:
            {
                double step = k.ShiftPressed ? 0.1 : 0.02;
                if (k.Keycode == Key.Left) x = Math.Max(xs.Min, x - step * (xs.Max - xs.Min));
                if (k.Keycode == Key.Right) x = Math.Min(xs.Max, x + step * (xs.Max - xs.Min));
                if (k.Keycode == Key.Down) y = Math.Max(ys.Min, y - step * (ys.Max - ys.Min));
                if (k.Keycode == Key.Up) y = Math.Min(ys.Max, y + step * (ys.Max - ys.Min));
                QueueRedraw();
                Nudged?.Invoke(x, y);
                AcceptEvent();
                break;
            }
        }
    }

    public override void _Draw()
    {
        var r = Inner();
        DrawStyleBox(CreatorStyle.Box(new Color(1, 1, 1, 0.62f), 18, 0, 0, CreatorStyle.InkA(0.16f), 1), r);
        for (int i = 1; i < 4; i++)
        {
            float gx = r.Position.X + r.Size.X * i / 4, gy = r.Position.Y + r.Size.Y * i / 4;
            DrawLine(new Vector2(gx, r.Position.Y + 4), new Vector2(gx, r.End.Y - 4), CreatorStyle.InkA(0.09f), 1.5f);
            DrawLine(new Vector2(r.Position.X + 4, gy), new Vector2(r.End.X - 4, gy), CreatorStyle.InkA(0.09f), 1.5f);
        }
        var font = GetThemeFont("font", "CrSmall");
        var size = Kit.SizeOf(18);
        // (What is more of it stands at the side where it is more.)
        DrawString(font, new Vector2(r.Position.X, r.End.Y - 12), xs?.Label ?? "", HorizontalAlignment.Right, r.Size.X - 14, size, Kit.Soft);
        DrawString(font, new Vector2(r.Position.X + 14, r.Position.Y + 10 + size * 0.8f), ys?.Label ?? "", HorizontalAlignment.Left, -1, size, Kit.Soft);
        if (xs == null) return;
        var p = new Vector2(r.Position.X + (float)Nx * r.Size.X, r.Position.Y + (1 - (float)Ny) * r.Size.Y);
        DrawCircle(p, 12, Colors.White, true, -1, true);
        DrawArc(p, 11, 0, Mathf.Tau, 40, CreatorStyle.Green, 4, true);
        if (Nav.On && HasFocus()) KitButton.Ring(this, r, 18);
    }
}

/// <summary>tiles.ts fallback drawings: a small item silhouette in its colours.</summary>
public partial class TileIcon : Control
{
    readonly IconSpec? spec;
    readonly Color fill, accent;
    readonly bool none;
    Texture2D? picture;
    bool pictured;

    /// <summary>A picture of the person wearing it, drawn instead of the glyph once it is ready.</summary>
    public Texture2D? Picture
    {
        get => picture;
        set { picture = value; QueueRedraw(); }
    }

    /// <summary>The tile will show a picture: its glyph waits faintly.</summary>
    public bool Pictured => pictured;

    /// <summary>It will show a picture this large.</summary>
    public void ShowsAs(Vector2 size) => (pictured, CustomMinimumSize) = (true, size);

    public TileIcon() : this(null, Array.Empty<string>(), false) { }

    public TileIcon(IconSpec? spec, IReadOnlyList<string> colours, bool none)
    {
        this.spec = spec;
        this.none = none;
        fill = colours.Count > 0 ? Color.FromHtml(colours[0]) : Color.FromHtml("#cbbfae");
        accent = colours.Count > 1 ? Color.FromHtml(colours[1]) : new Color(0, 0, 0, 0.25f);
        CustomMinimumSize = new Vector2(48, 44);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    void Backing(Rect2 box, float alpha)
    {
        float side = Math.Min(box.Size.X, box.Size.Y) * 0.96f;
        if (box.Size.Y > box.Size.X * 1.1f) DrawStyleBox(CreatorStyle.Box(new Color(1, 1, 1, alpha), 20, 0, 0), box);
        else DrawCircle(box.GetCenter(), side / 2, new Color(1, 1, 1, alpha), true, -1, true);
    }

    public override void _Draw()
    {
        if (picture != null)
        {
            var of = picture.GetSize();
            var size = of * Math.Min(Size.X / of.X, Size.Y / of.Y);
            var box = new Rect2((Size - size) / 2, size);
            Backing(box, 0.55f);
            DrawTextureRect(picture, box, false);
            return;
        }
        if (pictured)
        {
            // (Waiting for its picture: a soft placeholder the size of the picture, the glyph small in it.)
            Backing(new Rect2(Vector2.Zero, Size), 0.35f);
            if (spec == null) return;
        }
        float s = Math.Min(Size.X / 48f, Size.Y / 48f) * (pictured ? 0.7f : 1);
        var o = (Size - new Vector2(48 * s, 48 * s)) / 2;
        Vector2 P(float x, float y) => o + new Vector2(x * s, y * s);
        var edge = new Color(0, 0, 0, 0.35f);
        void Poly(params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            DrawColoredPolygon(pts, fill);
            var loop = pts.Append(pts[0]).ToArray();
            DrawPolyline(loop, edge, 1.2f, true);
        }
        if (none)
        {
            DrawArc(P(24, 24), 12 * s, 0, Mathf.Tau, 32, CreatorStyle.InkA(0.35f), 2, true);
            DrawLine(P(15.5f, 32.5f), P(32.5f, 15.5f), CreatorStyle.InkA(0.35f), 2, true);
            return;
        }
        var shape = spec?.Shape ?? "";
        var kind = spec?.Kind ?? "glyph";
        if (kind == "garment")
        {
            float sl = (float)(spec!.Sleeve ?? 0.3);
            switch (shape)
            {
                case "tee": case "knit": case "shirt": case "hood": case "open": case "crop":
                {
                    float bottom = shape == "crop" ? 30 : 40, arm = 6 + sl * 10;
                    Poly(17, 9, 24, 12, 31, 9, 36 + arm * 0.4f, 12, 38 + arm * 0.5f, 14 + arm, 33, 15 + arm * 0.6f, 33, bottom, 15, bottom, 15, 15 + arm * 0.6f, 10 - arm * 0.5f, 14 + arm, 12 - arm * 0.4f, 12);
                    if (shape is "shirt" or "open") DrawLine(P(24, 12), P(24, bottom), accent, 1.6f * s, true);
                    return;
                }
                case "tank":
                    Poly(18, 8, 20, 8, 24, 15, 28, 8, 30, 8, 31, 14, 33, 16, 33, 40, 15, 40, 15, 16, 17, 14);
                    return;
                case "dress":
                    Poly(18, 7, 21, 7, 24, 12, 27, 7, 30, 7, 31, 18, 38, 42, 10, 42, 17, 18);
                    DrawLine(P(17, 18), P(31, 18), accent, 1.6f * s, true);
                    return;
                case "skirt": case "mini":
                {
                    float b = shape == "mini" ? 28 : 40;
                    Poly(16, 12, 32, 12, shape == "mini" ? 36 : 38, b, shape == "mini" ? 12 : 10, b);
                    return;
                }
                case "trousers": case "jeans": case "leggings": case "shorts":
                {
                    float b = shape == "shorts" ? 26 : 42, flare = shape == "leggings" ? 0 : 1.5f;
                    Poly(15, 8, 33, 8, 34 + flare, b, 26, b, 24, 18, 22, b, 14 - flare, b);
                    return;
                }
                case "boot":
                    Poly(16, 10, 26, 10, 26, 28, 36, 30, 39, 34, 39, 38, 12, 38, 13, 30);
                    return;
                case "heel":
                    Poly(8, 32, 20, 24, 30, 28, 40, 30, 40, 34, 30, 34, 14, 33, 12, 40, 10, 40);
                    return;
                case "shoe": case "flat": case "sock":
                    Poly(8, 30, 14, 23, 24, 25, 40, 29, 40, 35, 8, 35);
                    return;
                case "coat": case "jacket":
                    Poly(16, 8, 24, 12, 32, 8, 40, 14, 40, 30, 34, 30, 34, 44, 14, 44, 14, 30, 8, 30, 8, 14);
                    DrawLine(P(24, 12), P(24, 44), accent, 1.6f * s, true);
                    return;
            }
            Poly(14, 10, 34, 10, 36, 38, 12, 38);
            return;
        }
        // Hair, accessories and the rest: a soft disc with a band of the second colour.
        DrawCircle(P(24, 24), 13 * s, fill, true, -1, true);
        DrawArc(P(24, 24), 13 * s, 0, Mathf.Tau, 32, edge, 1.2f, true);
        DrawArc(P(24, 24), 8 * s, Mathf.Pi * 1.1f, Mathf.Pi * 1.9f, 16, accent, 2.2f * s, true);
    }
}
