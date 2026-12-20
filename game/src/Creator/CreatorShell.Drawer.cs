using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Sim.Look;
using Hearth.Hud;

namespace Hearth.Creator;

/// <summary>ui/drawer.ts and its section views: the drawer head (crumb, title, dice, padlock, reset), tabs, filters and sections.</summary>
public partial class CreatorShell
{
    readonly Label crumb = HudParts.Text("CrCrumb");
    readonly Label drawerTitle = HudParts.Text("CrTitle");
    Button dice = null!, lockBtn = null!, resetBtn = null!;
    readonly HFlowContainer tabs = new() { Name = "Tabs" };
    readonly VBoxContainer filters = HudParts.Column(6);
    readonly ScrollContainer scroll = new() { Name = "Scroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
    readonly VBoxContainer body = HudParts.Column(14);
    bool filtersOpen;
    string libKind = "person";
    string lastPlace = "";

    public const float DrawerWidth = 440;

    Control DrawerPanel()
    {
        var panel = new PanelContainer { ThemeTypeVariation = "CrDrawer", Name = "Drawer", CustomMinimumSize = new Vector2(DrawerWidth, 0) };
        var col = HudParts.Column(10);
        panel.AddChild(col);
        var headPad = new MarginContainer();
        foreach (var (side, v) in new[] { ("left", 18), ("right", 12), ("top", 14) }) headPad.AddThemeConstantOverride($"margin_{side}", v);
        var head = HudParts.Row(6);
        var where = HudParts.Column(0);
        where.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        where.AddChild(crumb);
        where.AddChild(drawerTitle);
        head.AddChild(where);
        dice = IconButton("CrIcon", "dice", "", () => { if (lastVm?.Drawer.Shuffle is { } s) Run(s(Seed())); }, CreatorText.SectionShuffle, "drawer:dice");
        lockBtn = IconButton("CrIcon", "unlock", "", () => { if (lastVm?.Drawer.ToggleLock is { } a) Run(a); }, CreatorText.SectionLock, "drawer:lock");
        lockBtn.ToggleMode = true;
        resetBtn = IconButton("CrIcon", "reset", "", () => { if (lastVm?.Drawer.Reset is { } a) Run(a); }, CreatorText.SectionReset, "drawer:reset");
        head.AddChild(dice);
        head.AddChild(lockBtn);
        head.AddChild(resetBtn);
        headPad.AddChild(head);
        col.AddChild(headPad);
        var tabPad = new MarginContainer();
        foreach (var side in new[] { "left", "right" }) tabPad.AddThemeConstantOverride($"margin_{side}", 14);
        tabs.AddThemeConstantOverride("h_separation", 2);
        tabs.AddThemeConstantOverride("v_separation", 2);
        tabPad.AddChild(tabs);
        col.AddChild(tabPad);
        var filterPad = new MarginContainer();
        foreach (var side in new[] { "left", "right" }) filterPad.AddThemeConstantOverride($"margin_{side}", 16);
        filterPad.AddChild(filters);
        col.AddChild(filterPad);
        col.AddChild(new HSeparator());
        var bodyPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var (side, v) in new[] { ("left", 18), ("right", 16), ("bottom", 18), ("top", 2) }) bodyPad.AddThemeConstantOverride($"margin_{side}", v);
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bodyPad.AddChild(body);
        scroll.AddChild(bodyPad);
        col.AddChild(scroll);
        return panel;
    }

    void RenderDrawer(ShellVM vm)
    {
        var d = vm.Drawer;
        var place = $"{d.Zone}/{d.Tab}";
        var keep = place == lastPlace ? scroll.ScrollVertical : 0;
        if (place != lastPlace) filtersOpen = false;
        lastPlace = place;
        crumb.Text = d.Crumb.ToUpperInvariant();
        drawerTitle.Text = d.Title;
        dice.Visible = d.Shuffle != null;
        lockBtn.Visible = d.Part != null;
        resetBtn.Visible = d.Part != null;
        resetBtn.Disabled = !d.CanReset;
        lockBtn.SetPressedNoSignal(d.Locked);
        lockBtn.TooltipText = d.Locked ? CreatorText.SectionUnlock : CreatorText.SectionLock;
        if (lockBtn.GetChild(0).GetChild(0).GetChild(0) is Glyph g) g.Icon = d.Locked ? "lock" : "unlock";

        HudParts.Clear(tabs);
        foreach (var t in vm.Tabs)
        {
            var id = t.Id;
            tabs.AddChild(Btn("CrTab", t.Label, () => Run(vm.GoTab(id)), $"tab:{t.Id}", null, t.Selected));
        }
        tabs.GetParent<Control>().Visible = vm.Tabs.Count >= 2;

        HudParts.Clear(filters);
        filters.GetParent<Control>().Visible = d.Filters != null;
        if (d.Filters != null) FilterBar(d.Filters);

        HudParts.Clear(body);
        // (Pictures waiting for tiles no longer shown are dropped; the drawer asks again for its own.)
        Pictures.Clear();
        foreach (var s in d.Sections)
            if (SectionView(s) is { } c) body.AddChild(c);
        Callable.From(() => scroll.ScrollVertical = keep).CallDeferred();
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
        var search = new LineEdit { Text = vm.Text, PlaceholderText = CreatorText.Search, ThemeTypeVariation = "CrInput", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true };
        search.SetMeta("fk", "filter:search");
        search.TextChanged += (t) => Set(state with { Text = t });
        bar.AddChild(search);
        var toggle = IconButton("CrSoft", "filter", vm.Active > 0 ? $"{CreatorText.Filters} {vm.Active}" : CreatorText.Filters, () =>
        {
            filtersOpen = !filtersOpen;
            if (lastVm != null) RenderDrawer(lastVm);
        }, null, "filter:toggle");
        toggle.ToggleMode = true;
        toggle.SetPressedNoSignal(filtersOpen || vm.Active > 0);
        bar.AddChild(toggle);
        filters.AddChild(bar);
        if (!filtersOpen) return;
        var panel = HudParts.Column(8);
        if (vm.Everything is { } every)
        {
            var cb = new CheckBox { Text = CreatorText.ShowEverything, ButtonPressed = every, ThemeTypeVariation = "CrCheck" };
            cb.SetMeta("fk", "filter:everything");
            cb.Toggled += (on) => Set(state with { Everything = on });
            panel.AddChild(cb);
        }
        foreach (var g in vm.Groups)
        {
            panel.AddChild(HudParts.Text("CrHead", g.Label.ToUpperInvariant()));
            var row = new HFlowContainer();
            row.AddThemeConstantOverride("h_separation", 4);
            row.AddThemeConstantOverride("v_separation", 4);
            foreach (var o in g.Options)
            {
                var gid = g.Id;
                var oid = o.Id;
                Button b;
                if (g.Id == "family" && o.Hex != null)
                {
                    b = SwatchButton(o.Hex, o.On, $"{g.Label}: {o.Label}", () => Set(CreatorVM.ToggleFilter(state, gid, oid)));
                    b.SetMeta("fk", $"filter:{g.Id}:{o.Id}");
                }
                else
                {
                    b = Btn("CrSeg", o.Count is { } n ? $"{o.Label}  {n}" : o.Label, () => Set(CreatorVM.ToggleFilter(state, gid, oid)), $"filter:{g.Id}:{o.Id}", null, o.On);
                }
                row.AddChild(b);
            }
            panel.AddChild(row);
        }
        var clear = Btn("CrLink", CreatorText.ClearFilters, () => Set(FilterState.EMPTY));
        clear.Disabled = vm.Active == 0 && vm.Text == "";
        clear.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        panel.AddChild(clear);
        filters.AddChild(panel);
    }

    // ── sections ────────────────────────────────────────────────────────────

    static Control Head(string text, string? scope = null)
    {
        var row = HudParts.Row(8);
        row.AddChild(HudParts.Text("CrHead", text.ToUpperInvariant()));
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
                var col = HudParts.Column(10);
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
                var row = new HFlowContainer();
                row.AddThemeConstantOverride("h_separation", 3);
                row.AddThemeConstantOverride("v_separation", 3);
                foreach (var o in sg.Options)
                {
                    var id = o.Id;
                    var b = Btn("CrSeg", o.Planned ? $"{o.Label} · {CreatorText.Soon}" : o.Label, () => Run(sg.Choose(id)), $"seg:{sg.Id}:{o.Id}", null, o.Selected);
                    b.Disabled = o.Disabled || o.Planned;
                    row.AddChild(b);
                }
                col.AddChild(row);
                return col;
            }
            case Section.Swatches sw:
                return SwatchRow(sw);
            case Section.Toggle tg:
            {
                var cb = new CheckButton { Text = tg.Label, ButtonPressed = tg.On, ThemeTypeVariation = "CrCheck" };
                cb.SetMeta("fk", $"toggle:{tg.Id}");
                cb.Toggled += (on) => Run(tg.Set(on));
                return cb;
            }
            case Section.Presets pr:
                return PresetGrid(pr);
            case Section.Layers ly:
                return LayerList(ly);
            case Section.Bodymap bm:
            {
                var col = HudParts.Column(6);
                var grid = new HFlowContainer();
                grid.AddThemeConstantOverride("h_separation", 4);
                grid.AddThemeConstantOverride("v_separation", 4);
                foreach (var r in bm.Regions)
                {
                    var go = r.Go;
                    grid.AddChild(Btn("CrSeg", r.Marked ? $"{r.Label} •" : r.Label, () => Run(go), $"map:{bm.Id}:{r.Id}", null, r.Selected));
                }
                col.AddChild(grid);
                return col;
            }
            case Section.Chips ch:
            {
                var col = HudParts.Column(4);
                col.AddChild(Head(ch.Title));
                foreach (var c in ch.List)
                {
                    var face = HudParts.Row(10);
                    face.AddChild(new Dot(c.Colour != null ? Color.FromHtml(c.Colour) : CreatorStyle.InkA(0.15f), 12));
                    var text = HudParts.Column(0);
                    text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    text.AddChild(HudParts.Text("CrSmall", c.Label));
                    text.AddChild(HudParts.Text("CrValue", c.Value));
                    face.AddChild(text);
                    face.AddChild(new Glyph("right", 14, CreatorStyle.InkA(0.4f)));
                    var go = c.Go;
                    var b = HudParts.Composed("CrTile", face, () => Run(go));
                    b.SetMeta("fk", $"chip:{c.Id}");
                    col.AddChild(b);
                }
                return col;
            }
            case Section.Buttons bs:
            {
                var row = new HFlowContainer();
                row.AddThemeConstantOverride("h_separation", 4);
                foreach (var b in bs.List)
                {
                    var act = b.Act;
                    var btn = Btn("CrSoft", b.Label, () => Run(act), $"btn:{bs.Id}:{b.Id}");
                    btn.Disabled = b.Disabled;
                    row.AddChild(btn);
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
                var pick = new OptionButton { ThemeTypeVariation = "CrSoft", FitToLongestItem = false, CustomMinimumSize = new Vector2(176, 0) };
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
                var line = new LineEdit { Text = wd.Value, PlaceholderText = wd.Placeholder, MaxLength = wd.Max, ThemeTypeVariation = "CrInput" };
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
        var value = HudParts.Text("CrSmall", Show(r.Value, r));
        head.AddChild(value);
        col.AddChild(head);
        var slider = new HSlider
        {
            ThemeTypeVariation = "CrSlider", MinValue = r.Min, MaxValue = r.Max, Step = r.Step > 0 ? r.Step : 0.01, Value = r.Value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 20), Editable = !r.Planned, TooltipText = r.Label,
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
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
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
            if (tile.Selected) name.AddThemeColorOverride("font_color", CreatorStyle.InkDeep);
            face.AddChild(name);
            var id = tile.Id;
            var b = HudParts.Composed("CrTile", face, () => Run(t.Choose(id)), tile.Label);
            b.ToggleMode = true;
            b.SetPressedNoSignal(tile.Selected);
            b.Disabled = tile.Disabled || tile.Planned;
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.SetMeta("fk", $"tile:{t.Id}:{tile.Id}");
            grid.AddChild(b);
        }
        col.AddChild(grid);
        return col;
    }

    /// <summary>
    /// A hair, makeup or accessory tile shows the person wearing it (<see cref="TilePainter"/>): drawn
    /// once, kept, and the drawn glyph meanwhile.
    /// </summary>
    void Picture(Section.Tiles t, TileVM tile, TileIcon icon)
    {
        if (tile.None || tile.Planned || TilePictures.Framing(t.Slot) is not { } framing) return;
        var (look, wearing, render) = session.Current();
        var with = tile.Selected ? render : TilePictures.LookWith(look, wearing, cat, t.Choose(tile.Id));
        if (with == null) return;
        icon.Pictured = true;
        icon.Picture = Pictures.Get(with, framing, (tex) =>
        {
            if (IsInstanceValid(icon)) icon.Picture = tex;
        });
    }

    static Button SwatchButton(string hex, bool on, string label, Action pick, float size = 28)
    {
        var b = new Button { TooltipText = label, CustomMinimumSize = new Vector2(size, size), ToggleMode = true, FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand };
        b.SetPressedNoSignal(on);
        var c = Color.FromHtml(hex);
        StyleBoxFlat Face(bool sel, bool hover)
        {
            var box = CreatorStyle.Box(c, 999, 0, 0, sel ? CreatorStyle.Green : hover ? CreatorStyle.InkA(0.4f) : CreatorStyle.InkA(0.14f), sel ? 3 : 1);
            if (sel) box.SetExpandMarginAll(2);
            return box;
        }
        b.AddThemeStyleboxOverride("normal", Face(on, false));
        b.AddThemeStyleboxOverride("hover", Face(on, true));
        b.AddThemeStyleboxOverride("pressed", Face(true, false));
        b.AddThemeStyleboxOverride("hover_pressed", Face(true, true));
        b.AddThemeStyleboxOverride("focus", CreatorStyle.FocusBox(999));
        b.Pressed += pick;
        HudParts.Juice(b);
        return b;
    }

    Control SwatchRow(Section.Swatches sw)
    {
        var col = HudParts.Column(6);
        col.AddChild(Head(sw.Label == "" ? CreatorText.ColourLabel : sw.Label, sw.Custom ? CreatorText.Custom : null));
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 6);
        row.AddThemeConstantOverride("v_separation", 6);
        var groupAt = (sw.Groups ?? Array.Empty<SwatchGroup>()).GroupBy((g) => g.From).ToDictionary((g) => g.Key, (g) => g.First().Label);
        for (int i = 0; i < sw.List.Count; i++)
        {
            if (groupAt.TryGetValue(i, out var gl) && gl != "")
            {
                var l = HudParts.Text("CrSmall", gl);
                l.CustomMinimumSize = new Vector2(380, 0);
                row.AddChild(l);
            }
            var s = sw.List[i];
            var hex = s.Hex;
            var b = SwatchButton(s.Hex, s.Selected, s.Label, () => Run(sw.Choose(hex)));
            b.SetMeta("fk", $"swatch:{sw.Id}:{s.Hex}");
            row.AddChild(b);
        }
        if (sw.Custom && sw.Value != "")
        {
            var b = SwatchButton(sw.Value, true, $"{CreatorText.Custom} {sw.Value}", () => { });
            row.AddChild(b);
        }
        // "+": the free colour picker.
        var picker = new ColorPickerButton
        {
            Color = sw.Value != "" ? Color.FromHtml(sw.Value) : new Color(0.53f, 0.53f, 0.53f), EditAlpha = false, TooltipText = CreatorText.AddColour,
            CustomMinimumSize = new Vector2(28, 28), Text = "+", ThemeTypeVariation = "CrPip",
        };
        picker.SetMeta("fk", $"swatch:{sw.Id}:add");
        picker.PopupClosed += () =>
        {
            var hex = "#" + picker.Color.ToHtml(false).ToLowerInvariant();
            if (hex != sw.Value.ToLowerInvariant()) Run(sw.Choose(hex));
        };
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
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (var p in pr.List)
        {
            var face = HudParts.Column(2);
            face.Alignment = BoxContainer.AlignmentMode.Center;
            if (pr.Body) face.AddChild(new BodyIcon(p.Patch, p.Frame));
            face.AddChild(new Label { Text = p.Label, ThemeTypeVariation = "CrSmall", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new Vector2(100, 0) });
            var id = p.Id;
            var b = HudParts.Composed("CrTile", face, () => Run(pr.Choose(id)), p.Label);
            b.ToggleMode = true;
            b.SetPressedNoSignal(p.Selected);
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
            var panel = new PanelContainer { ThemeTypeVariation = "CrRow" };
            if (r.Selected) panel.AddThemeStyleboxOverride("panel", CreatorStyle.Box(new Color(CreatorStyle.Green, 0.08f), 12, 10, 8, CreatorStyle.Green, 1));
            var c = HudParts.Column(4);
            panel.AddChild(c);
            var top = HudParts.Row(8);
            top.AddChild(new Dot(r.Colour != null ? Color.FromHtml(r.Colour) : CreatorStyle.InkA(0.15f), 12));
            var sel = r.Select;
            var name = Btn("CrLink", r.Detail != "" ? $"{r.Label} · {r.Detail}" : r.Label, () => Run(sel), $"layer:{ly.Id}:{r.Id}");
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.Alignment = HorizontalAlignment.Left;
            top.AddChild(name);
            var rem = r.Remove;
            top.AddChild(IconButton("CrIcon", "trash", "", () => Run(rem), CreatorText.Remove, $"layer-rm:{ly.Id}:{r.Id}"));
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
        CustomMinimumSize = new Vector2(0, 170);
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

    Rect2 Inner() => new(new Vector2(14, 10), Size - new Vector2(28, 28));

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
        DrawStyleBox(CreatorStyle.Box(new Color(1, 1, 1, 0.6f), 12, 0, 0, CreatorStyle.InkA(0.12f), 1), r);
        for (int i = 1; i < 4; i++)
        {
            float gx = r.Position.X + r.Size.X * i / 4, gy = r.Position.Y + r.Size.Y * i / 4;
            DrawLine(new Vector2(gx, r.Position.Y + 4), new Vector2(gx, r.End.Y - 4), CreatorStyle.InkA(0.06f), 1);
            DrawLine(new Vector2(r.Position.X + 4, gy), new Vector2(r.End.X - 4, gy), CreatorStyle.InkA(0.06f), 1);
        }
        var font = GetThemeFont("font", "Label");
        DrawString(font, new Vector2(r.Position.X, r.End.Y + 14), xs?.Label ?? "", HorizontalAlignment.Left, -1, 10, CreatorStyle.InkA(0.55f));
        DrawString(font, new Vector2(r.Position.X + 6, r.Position.Y + 14), ys?.Label ?? "", HorizontalAlignment.Left, -1, 10, CreatorStyle.InkA(0.55f));
        if (xs == null) return;
        var p = new Vector2(r.Position.X + (float)Nx * r.Size.X, r.Position.Y + (1 - (float)Ny) * r.Size.Y);
        DrawCircle(p, 10, Colors.White, true, -1, true);
        DrawArc(p, 10, 0, Mathf.Tau, 32, CreatorStyle.Green, 3, true);
        if (HasFocus()) DrawArc(p, 14, 0, Mathf.Tau, 32, new Color(CreatorStyle.Green, 0.4f), 2, true);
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

    /// <summary>The tile will show a picture: it is drawn larger, and its glyph waits faintly.</summary>
    public bool Pictured
    {
        get => pictured;
        set { pictured = value; CustomMinimumSize = value ? new Vector2(TilePainter.Pixels * 0.7f, TilePainter.Pixels * 0.7f) : new Vector2(48, 44); }
    }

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

    public override void _Draw()
    {
        if (picture != null)
        {
            float side = Math.Min(Size.X, Size.Y);
            var box = new Rect2((Size - new Vector2(side, side)) / 2, new Vector2(side, side));
            DrawCircle(box.GetCenter(), side * 0.48f, new Color(1, 1, 1, 0.55f), true, -1, true);
            DrawTextureRect(picture, box, false);
            return;
        }
        if (pictured)
        {
            // (Waiting for its picture: a soft placeholder the size of the picture, the glyph small in it.)
            float side = Math.Min(Size.X, Size.Y);
            DrawCircle(Size / 2, side * 0.48f, new Color(1, 1, 1, 0.35f), true, -1, true);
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

/// <summary>tiles.ts bodySvg: a body outline for body presets.</summary>
public partial class BodyIcon : Control
{
    readonly Hearth.Core.Js.OrderedMap<double>? patch;
    readonly string frame;

    public BodyIcon() : this(null, "feminine") { }

    public BodyIcon(Hearth.Core.Js.OrderedMap<double>? patch, string frame)
    {
        this.patch = patch;
        this.frame = frame;
        CustomMinimumSize = new Vector2(40, 52);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    double V(string k) => patch != null && patch.TryGetValue(k, out var v) ? v : 0.5;

    public override void _Draw()
    {
        float s = Math.Min(Size.X / 64f, Size.Y / 80f);
        var o = (Size - new Vector2(64 * s, 80 * s)) / 2;
        Vector2 P(double x, double y) => o + new Vector2((float)x * s, (float)y * s);
        double w = V("weight"), m = V("muscle"), sh = V("shoulders"), hip = V("hips"), waist = V("waist");
        bool fem = frame == "feminine";
        double sw = 7 + sh * 4 + m * 2 + (fem ? 0 : 2);
        double wa = 4.5 + w * 4 + waist * 2 - (fem ? 1 : 0);
        double hp = 6 + w * 4 + hip * 3 + (fem ? 2 : 0);
        double legs = 3 + w * 2 + m;
        var c = CreatorStyle.InkA(0.62f);
        DrawCircle(P(32, 11), 6 * s, c, true, -1, true);
        var pts = new[]
        {
            P(32 - sw, 22), P(32 + sw, 22), P(32 + wa + 1, 38), P(32 + hp - 1, 50), P(32 + legs + 2, 76), P(34, 76), P(32, 54),
            P(30, 76), P(32 - legs - 2, 76), P(32 - hp + 1, 50), P(32 - wa - 1, 38),
        };
        DrawColoredPolygon(pts, c);
    }
}
