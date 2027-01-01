using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Menu;

/// <summary>
/// The title screen, the pause menu and what opens from them: a new game, the saved games, the settings.
/// Built entirely in The Thread's cloth-and-thread language (<see cref="GlassSheet"/>, <see cref="Pill"/>,
/// <see cref="GlassCard"/>, <see cref="Dimmer"/>), over the live Cinder Lane street. All of it goes by mouse,
/// keyboard (arrows, Tab, Enter, Escape) and gamepad (stick/D-pad, A, B, shoulders between settings tabs).
/// </summary>
public sealed partial class MenuLayer : CanvasLayer
{
    const float ColumnWidth = 390, SheetWidth = 920, Edge = 34, Gap = 20;

    readonly IMenuHost host = null!;
    Control root = null!, stage = null!, asks = null!;
    Dimmer shade = null!;
    Dimmer askShade = null!;
    GlassSheet column = null!, sheet = null!, ask = null!;
    VBoxContainer choices = null!, body = null!, askBody = null!, sheetFoot = null!;
    HeadingBar titleBar = null!, pauseBar = null!, sheetBar = null!, askBar = null!;
    Label status = null!;
    /// <summary>A day is being opened, and how far it is. It lies over the foot of the menu, so that nothing in the menu moves for it.</summary>
    GlassSheet opening = null!;
    Label openingWords = null!;
    Bar openingBar = null!;
    ScrollContainer scroll = null!, columnScroll = null!;
    bool title, busy;
    string page = "";
    Action? askAway;
    Control? before;

    public MenuLayer() { }
    public MenuLayer(IMenuHost host)
    {
        this.host = host;
        Name = "Menu";
        Layer = 30;
        ProcessMode = ProcessModeEnum.Always;
    }

    public bool Active => root.Visible;
    /// <summary>It is in the middle of something: opening a day, saving one, or on the way out.</summary>
    public bool Busy => busy || parting;
    /// <summary>The title screen is up (there is no day behind it to go back to).</summary>
    public bool OnTitle => Active && title;

    public override void _Ready()
    {
        root = new Control { Name = "Root", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Kit.Theme() };
        AddChild(root);

        shade = new Dimmer { MouseFilter = Control.MouseFilterEnum.Stop, MouseForcePassScrollEvents = false };
        root.AddChild(shade);

        stage = new Control { Name = "Stage", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(stage);

        // (The same rim round the heading as a panel of the HUD has.)
        column = new GlassSheet(14) { Name = "Choices" };
        stage.AddChild(column);
        var lines = Kit.Column(6);
        column.AddChild(lines);
        lines.AddChild(titleBar = new HeadingBar("Hearth", "house-line", large: true));
        lines.AddChild(pauseBar = new HeadingBar("Paused"));
        titleBar.Close.Visible = pauseBar.Close.Visible = false;
        choices = Kit.Column(10);
        columnScroll = Fields.Scroll(choices, 0, 8);
        // (The bar's room is kept whether it is there or not: nothing gets narrower when it comes.)
        columnScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Reserve;
        lines.AddChild(columnScroll);

        sheet = new GlassSheet(14) { Name = "Page", Visible = false };
        stage.AddChild(sheet);
        var inner = Kit.Column(12);
        sheet.AddChild(inner);
        sheetBar = new HeadingBar("");
        sheetBar.Close.Tip = "Close (Esc)";
        sheetBar.Close.Pressed += CloseSheet;
        inner.AddChild(sheetBar);
        tabs = Kit.Row(8);
        inner.AddChild(tabs);
        body = Kit.Column(10);
        scroll = Fields.Scroll(body, 0);
        scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.VerticalScrollMode = ScrollContainer.ScrollMode.Reserve;
        inner.AddChild(scroll);
        status = Kit.Words("", 18, 560, Kit.Soft, wrap: true, most: 760);
        inner.AddChild(status);
        sheetFoot = Kit.Column(10);
        inner.AddChild(sheetFoot);

        askShade = new Dimmer { Name = "AskShade", MouseFilter = Control.MouseFilterEnum.Stop, MouseForcePassScrollEvents = false, Visible = false };
        root.AddChild(askShade);
        asks = new Control { Name = "Asks", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(asks);
        ask = new GlassSheet(14) { Name = "Question" };
        asks.AddChild(ask);
        var asking = Kit.Column(12);
        ask.AddChild(asking);
        asking.AddChild(askBar = new HeadingBar(""));
        askBar.Close.Visible = false;
        askBody = Kit.Column(12);
        asking.AddChild(askBody);

        opening = new GlassSheet(18) { Name = "Opening", Visible = false };
        root.AddChild(opening);
        var coming = Kit.Column(12);
        opening.AddChild(coming);
        coming.AddChild(openingWords = Kit.Words("", 20, 640, Kit.Ink));
        coming.AddChild(openingBar = new Bar { CustomMinimumSize = new Vector2(340, 17) });

        PadActions();
        // (A wrapped line's height is known only once it has its width, a frame or two after it is written.)
        foreach (var part in new Control[] { choices, body, sheetFoot, status, askBody }) part.MinimumSizeChanged += Settle;
        GetViewport().SizeChanged += Anew;
        Prefs.Changed += OnPrefsChanged;
        Relayout();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Anew;
        Prefs.Changed -= OnPrefsChanged;
    }

    void OnPrefsChanged()
    {
        Kit.Theme();
        Anew();
    }

    static void PadActions()
    {
        foreach (var (action, button) in new[] { ("ui_accept", JoyButton.A), ("ui_cancel", JoyButton.B), ("ui_up", JoyButton.DpadUp), ("ui_down", JoyButton.DpadDown), ("ui_left", JoyButton.DpadLeft), ("ui_right", JoyButton.DpadRight) })
        {
            if (InputMap.ActionGetEvents(action).Any((e) => e is InputEventJoypadButton b && b.ButtonIndex == button)) continue;
            InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });
        }
    }

    // ---- Opening and shutting

    public void OpenTitle()
    {
        title = true;
        (shelf, last, wished) = (null, null, null);
        Look();
        Begin(TitleChoices);
    }

    public void OpenPause(string open = "")
    {
        title = false;
        (shelf, last, wished) = (null, null, null);
        Look();
        Begin(PauseChoices);
        if (open.Length > 0) Open(open);
    }

    static void SnapHide(Control c)
    {
        if (c.HasMeta("kit_shown")) c.RemoveMeta("kit_shown");
        c.Visible = false;
        c.Modulate = new Color(1, 1, 1, 1);
    }

    /// <summary>Only a question, over whatever is open; the asker follows with it.</summary>
    public void OpenQuestion()
    {
        title = false;
        // (What it stands over does not hear the keys: no sheet, no invitation, no tool.)
        Nav.Alone = this;
        GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
        before = null;
        Begin(() => { });
        SnapHide(column);
    }

    void Begin(Action fill)
    {
        busy = parting = false;
        page = "";
        SnapHide(sheet);
        ShutAsk();
        HudParts.Clear(choices);
        top = null;
        (titleBar.Visible, pauseBar.Visible) = (title, !title);
        fill();
        Relayout();
        root.Visible = true;
        shade.Dim(title ? 0f : 0.42f);
        SnapHide(column);
        Kit.Show(column, true, new Vector2(-18, 0));
        FocusFirst(choices);
    }

    public void Shut()
    {
        GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
        ShutAsk();
        SnapHide(sheet);
        SnapHide(column);
        page = "";
        root.Visible = false;
        Nav.Leave(this);
    }

    /// <summary>Open a page beside the choices: "new" (or "new:fresh", "new:own"), "load", "save", "settings" (or "settings:controls").</summary>
    public void Open(string what)
    {
        var parts = what.Split(':');
        before = GetViewport().GuiGetFocusOwner();
        page = parts[0];
        status.Text = "";
        capturing = null;
        fillSaves = null;
        HudParts.Clear(tabs);
        HudParts.Clear(body);
        HudParts.Clear(sheetFoot);
        switch (page)
        {
            case "new": NewPage(parts.Length > 1 ? parts[1] : ""); break;
            case "load": LoadPage(); break;
            case "save": SavePage(); break;
            case "settings": SettingsPage(parts.Length > 1 ? parts[1] : "picture"); break;
            default: page = ""; return;
        }
        tabs.Visible = tabs.GetChildCount() > 0;
        MarkPageButtons();
        shade.Dim(title && page == "new" ? 0.06f : title ? 0.24f : 0.42f);
        Relayout();
        scroll.ScrollVertical = 0;
        SnapHide(sheet);
        Kit.Show(sheet, true, new Vector2(18, 0));
        // (By keys one begins on the way to begin that is open, not on the first.)
        FocusFirst(tabs.Visible ? tabs.GetChildren().OfType<Pill>().FirstOrDefault((one) => page == "new" && one.On) ?? (Control)tabs : body);
    }

    void MarkPageButtons()
    {
        foreach (var child in choices.GetChildren())
            if (child is Pill btn && btn.HasMeta("page"))
                btn.On = btn.GetMeta("page").AsString() == page;
            else if (child is GlassCard card && card.HasMeta("page"))
                card.On = card.GetMeta("page").AsString() == page || title && page == "" && Starts;
    }

    void Head(string name) => sheetBar.Title.Text = name;

    void CloseSheet()
    {
        if (page.Length == 0) return;
        var was = page;
        page = "";
        capturing = null;
        fillSaves = null;
        Kit.Show(sheet, false, new Vector2(18, 0));
        shade.Dim(title ? 0f : 0.42f);
        MarkPageButtons();
        if (title && was == "new") host.FocusHome("", null);
        if (Nav.On) (choices.GetChildren().OfType<Control>().FirstOrDefault((c) => c.FocusMode == Control.FocusModeEnum.All && c.HasMeta("page") && c.GetMeta("page").AsString() == was) ?? First(choices))?.GrabFocus();
    }

    void FocusFirst(Control inside)
    {
        if (Nav.On) Callable.From(() => { if (IsInstanceValid(inside)) First(inside)?.GrabFocus(); }).CallDeferred();
    }

    /// <summary>Where keys and pad begin in there. On the title that is Continue, also as long as the saves are read and it is not known whether there is anything to go on with.</summary>
    Control? First(Control inside) => inside == choices && title && !Offered("Continue").Disabled ? Offered("Continue") : HudParts.FirstFocus(inside);

    void Say(string line)
    {
        status.Text = line;
        Relayout();
    }

    /// <summary>Run something that takes a moment; the menu waits, and says what went wrong.</summary>
    async void Do(string doing, Func<System.Threading.Tasks.Task<string?>> work, Action? done = null, Action? failed = null, bool day = false)
    {
        if (busy) return;
        busy = true;
        if (day) Coming(doing);
        else Say(doing);
        string? wrong;
        try { wrong = await work(); }
        catch (Exception error) { wrong = error.Message; }
        busy = false;
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        opening.Visible = false;
        if (wrong != null) failed?.Invoke();
        if (wrong == null) { Say(""); done?.Invoke(); }
        else if (page.Length > 0) Say(wrong);
        else Ask("That did not work", wrong, ("Close", null));
    }

    /// <summary>A day that is opened in play, without a menu: only the sheet that says so.</summary>
    public async System.Threading.Tasks.Task<string?> Cover(string doing, Func<System.Threading.Tasks.Task<string?>> work)
    {
        OpenQuestion();
        busy = true;
        Coming(doing);
        try { return await work(); }
        catch (Exception error) { return error.Message; }
        finally
        {
            busy = false;
            if (IsInstanceValid(this)) opening.Visible = false;
        }
    }

    /// <summary>The window was told to close while a day opens: it is heard, and done as soon as that is through.</summary>
    public void WillClose()
    {
        if (opening.Visible) { openingWords.Text = "The game closes as soon as this is done…"; Relayout(); }
    }

    void Coming(string words)
    {
        openingWords.Text = words;
        openingBar.Share = 0;
        opening.Visible = true;
        Relayout();
    }

    public override void _Process(double delta)
    {
        if (opening.Visible && host.Opening is { } share) openingBar.Share = share;
    }

    // ---- Confirmation modal over everything

    void Ask(string heading, string text, params (string Label, Action? Press)[] answers) => Ask(heading, text, null, answers);

    void Ask(string heading, string text, string? edit, params (string Label, Action? Press)[] answers)
    {
        if (!asks.Visible) before = GetViewport().GuiGetFocusOwner();
        HudParts.Clear(askBody);
        var askW = Mathf.Min(480, Mathf.Max(340, root.Size.X - Edge * 2)) - 56;
        askBar.Title.Text = heading;
        if (text.Length > 0) askBody.AddChild(Kit.Words(text, 19, 560, Kit.Ink, wrap: true, most: askW));
        typed = null;
        if (edit != null)
        {
            typed = Line(edit);
            typed.TextSubmitted += (_) => { var press = answers[0].Press; ShutAsk(); press?.Invoke(); };
            askBody.AddChild(typed);
        }
        var row = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("h_separation", 10);
        row.AddThemeConstantOverride("v_separation", 8);
        for (var i = 0; i < answers.Length; i++)
        {
            var (label, press) = answers[i];
            var btn = new Pill(label, i == 0 ? Kit.Green : Kit.Clear, 19, i == 0 ? 700 : 640) { High = 46, Pad = 18 };
            btn.Pressed += () => { ShutAsk(); press?.Invoke(); };
            row.AddChild(btn);
        }
        if (answers.Length > 0) askBody.AddChild(row);
        else row.QueueFree();
        askAway = ShutAsk;
        askShade.Visible = true;
        askShade.Dim(0.52f);
        asks.Visible = true;
        Relayout();
        SnapHide(ask);
        Kit.Show(ask, true);
        if (typed is { } field) HudParts.Later(field, () => { field.GrabFocus(); field.SelectAll(); });
        else if (answers.Length == 0) return;
        else FocusFirst(row);
    }

    TextField? typed;
    string Typed { get; set; } = "";

    static TextField Line(string text)
    {
        var line = new TextField("") { Text = text, MaxLength = 40, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Name = "Naming" };
        return line;
    }

    void ShutAsk()
    {
        if (!asks.Visible) return;
        Typed = typed?.Text ?? "";
        typed = null;
        askAway = null;
        SnapHide(ask);
        asks.Visible = askShade.Visible = false;
        askShade.Dim(0);
        if (Nav.On && before != null && IsInstanceValid(before) && before.IsVisibleInTree() && before.FocusMode == Control.FocusModeEnum.All) before.GrabFocus();
        else GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
    }

    public void Back()
    {
        if (busy) return;
        if (askAway != null) askAway();
        else if (page.Length > 0) CloseSheet();
        else if (!title) host.Resume();
    }

    // ---- Keyboard & gamepad

    public override void _Input(InputEvent e)
    {
        if (!Active) return;
        Nav.See(e, GetViewport(), open: true);
        if (capturing != null)
        {
            if (Capture(e)) GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventMouseButton { Pressed: true }) HudParts.KeyboardNav = false;
        var pad = e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f };
        var ways = e is InputEventKey { Pressed: true, Keycode: Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right } || pad;
        if (ways)
        {
            HudParts.KeyboardNav = true;
            Nav.On = true;
            var held = GetViewport().GuiGetFocusOwner();
            if (held == null || !held.IsVisibleInTree() || !root.IsAncestorOf(held))
            {
                (asks.Visible ? HudParts.FirstFocus(askBody) : !column.Visible ? null : page.Length > 0 ? HudParts.FirstFocus(body) ?? HudParts.FirstFocus(sheet) : First(choices))?.GrabFocus();
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder or JoyButton.RightShoulder } shoulder && page == "settings" && !asks.Visible)
        {
            NextTab(shoulder.ButtonIndex == JoyButton.LeftShoulder ? -1 : 1);
            GetViewport().SetInputAsHandled();
        }
        else if (e.IsActionPressed("ui_cancel"))
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start } && !title && !busy)
        {
            host.Resume();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _ShortcutInput(InputEvent e)
    {
        if (Active) GetViewport().SetInputAsHandled();
    }

    // ---- Layout (native 1080p Kit scale)

    void Relayout()
    {
        if (root == null) return;
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        Kit.Sharpen(scale);
        Scale = new Vector2(scale, scale);
        root.Theme = Kit.Theme();
        var size = window / scale;
        foreach (var part in new Control[] { root, shade, stage, askShade, asks })
        {
            part.AnchorLeft = part.AnchorTop = part.AnchorRight = part.AnchorBottom = 0;
            (part.Position, part.Size) = (Vector2.Zero, size);
        }
        status.Visible = status.Text.Length > 0;
        sheetFoot.Visible = sheetFoot.GetChildCount() > 0;
        Place(size);
        Settle();
    }

    bool placing;

    void Settle()
    {
        if (placing) return;
        placing = true;
        Callable.From(() => { placing = false; if (IsInstanceValid(root)) Place(root.Size); }).CallDeferred();
    }

    /// <summary>Where the column's top stays, once something has come late: what is added then goes under what is there. Null: it stands in the middle.</summary>
    float? top;

    void Stay() { if (Active) top ??= column.Position.Y; }

    /// <summary>Another window, or other sizes: everything finds its place again.</summary>
    void Anew()
    {
        top = null;
        Relayout();
    }

    void Place(Vector2 size)
    {
        var tall = size.Y - Edge * 2;
        var wide = Mathf.Min(ColumnWidth * (float)Math.Sqrt(Prefs.Now.TextSize), size.X * 0.34f);
        var held = top is { } stays ? Mathf.Clamp(stays, Edge, size.Y / 2) : Edge;
        Room(columnScroll, column, size.Y - Edge - held);
        column.Size = new Vector2(wide, column.GetCombinedMinimumSize().Y);
        column.Position = new Vector2(Edge, top == null ? (size.Y - column.Size.Y) / 2 : held).Round();

        var x = Edge + wide + Gap;
        var baseSheetW = page == "new" ? 640f : SheetWidth;
        var w = Mathf.Min(baseSheetW * (float)Math.Sqrt(Prefs.Now.TextSize), size.X - x - Edge);
        var most = Mathf.Min(tall, 860);
        Room(scroll, sheet, most);
        sheet.Size = new Vector2(w, sheet.GetCombinedMinimumSize().Y);
        // (Its top is the same for every page, so that the row of tabs does not move under the pointer.)
        sheet.Position = new Vector2(x, (size.Y - most) / 2).Round();

        var askWide = Mathf.Min(500, size.X - Edge * 2);
        ask.Size = new Vector2(askWide, 0);
        ask.Size = new Vector2(askWide, ask.GetCombinedMinimumSize().Y);
        ask.Position = ((size - ask.Size) / 2).Round();

        opening.Size = opening.GetCombinedMinimumSize();
        opening.Position = new Vector2((size.X - opening.Size.X) / 2, size.Y - Edge - opening.Size.Y).Round();
    }

    /// <summary>A sheet's list is as high as what is in it, and scrolls when that is more than there is room for.</summary>
    static void Room(ScrollContainer list, Control on, float most)
    {
        list.CustomMinimumSize = Vector2.Zero;
        var around = on.GetCombinedMinimumSize().Y;
        list.CustomMinimumSize = new Vector2(0, KitRules.ScrollHigh(list.GetChild<Control>(0).GetCombinedMinimumSize().Y, around, most));
    }

    internal List<string> Fit() => !Active ? new() : HudFit.Check(asks.Visible ? asks : stage);

    internal void Preview(string what, bool asking)
    {
        var from = what.EndsWith("+title");
        if (from) what = what[..^6];
        if (what == "title" || from) OpenTitle(); else OpenPause();
        if (what == "new:own:many") own = HouseholdPlan.Fresh(4).Add(5, 31).Add(6, 66).Add(7, 9).Add(8, 2).Relate(0, 1, "partners").Relate(2, 0, "parent").Relate(0, 3, "parent").Relate(0, 4, "parent");
        if (what is not ("title" or "pause")) Open(what);
        if (asking) Ask("Save over this one?", "Before the move across the lane: Mara Venn, Tuesday, 14:20.", "Before the move", ("Save here", null), ("Cancel", null));
    }

    // ---- Shared pieces

    /// <summary>A menu choice button: bold woven label (or warm hero card when <paramref name="note"/> is present).</summary>
    static Control Choice(string label, string icon, string note, Action press, string opens = "", bool first = false, bool plum = false)
    {
        var nodeName = label.Replace(" ", "");
        if (note.Length > 0)
        {
            var words = Kit.Column(2);
            words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            words.AddChild(Kit.Words(label, 22, 760, Kit.Ink));
            words.AddChild(Kit.Words(note, 18, 540, Kit.Soft, wrap: true, most: 260));
            var face = Kit.Row(12);
            face.AddChild(Kit.Icon(icon, 24, Kit.Ink));
            face.AddChild(words);
            var card = new GlassCard(face, press) { Name = nodeName, On = first, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (opens.Length > 0) card.SetMeta("page", opens);
            return card;
        }
        var ground = first ? Kit.Green : plum ? Kit.Clear : Kit.Clear;
        var btn = new Pill(label, ground, first ? 21 : 20, first ? 740 : 660)
        {
            Name = nodeName,
            Icon = icon,
            High = first ? 52 : 48,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        btn.Pressed += press;
        if (opens.Length > 0) btn.SetMeta("page", opens);
        return btn;
    }

    /// <summary>A picture kept in a file, or null when it is not there or does not read.</summary>
    static Image? Picture(string? path)
    {
        if (path == null) return null;
        try
        {
            var image = new Image();
            return image.LoadPngFromBuffer(System.IO.File.ReadAllBytes(path)) == Error.Ok && !image.IsEmpty() ? image : null;
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { return null; }
    }
}
