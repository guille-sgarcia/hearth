using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud;
using static Hearth.Hud.HudParts;

namespace Hearth.Menu;

/// <summary>
/// The title screen, the pause menu and what opens from them: a new game, the saved games, the settings. A column of
/// choices on the left and one sheet beside it, over the live street. All of it goes by mouse, by keys (arrows, Enter,
/// Escape) and by gamepad (stick or pad, A, B, the shoulder buttons between the settings' pages). While it is open nothing
/// reaches the game: a full shade takes the mouse and every other key stops here.
///
/// <para>It is built from the HUD's own parts (<see cref="HudParts"/>, the variations of <see cref="HudTheme"/>), so it
/// looks as they do. The game behind it is <see cref="IMenuHost"/>.</para>
/// </summary>
public sealed partial class MenuLayer : CanvasLayer
{
    const float ColumnWidth = 330, SheetWidth = 760, Edge = 28, Gap = 16;

    readonly IMenuHost host = null!;
    Control root = null!, stage = null!, asks = null!;
    ColorRect shade = null!, askShade = null!;
    PanelContainer column = null!, sheet = null!, ask = null!;
    VBoxContainer choices = null!, body = null!, askBody = null!, sheetFoot = null!;
    VBoxContainer sheetHead = null!;
    Label status = null!;
    ScrollContainer scroll = null!, columnScroll = null!;
    bool title, busy;
    string page = "";
    /// <summary>What Escape does in the question that is open.</summary>
    Action? askAway;
    /// <summary>What had the keyboard before a question or a sheet opened.</summary>
    Control? before;

    public MenuLayer() { }
    public MenuLayer(IMenuHost host)
    {
        this.host = host;
        Name = "Menu";
        Layer = 30;
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>The title screen or the pause menu is up.</summary>
    public bool Active => root.Visible;
    /// <summary>It is in the middle of something: opening a day, saving one, or on the way out.</summary>
    public bool Busy => busy || parting;
    /// <summary>The title screen is up (there is no day behind it to go back to).</summary>
    public bool OnTitle => Active && title;

    public override void _Ready()
    {
        root = new Control { Name = "Root", TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        shade = Shade(0.24f);
        root.AddChild(shade);
        stage = new Control { Name = "Stage", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(stage);
        column = Make<PanelContainer>("Sheet", "Choices");
        stage.AddChild(column);
        columnScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.Reserve, FollowFocus = true };
        column.AddChild(columnScroll);
        choices = Column(8);
        choices.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columnScroll.AddChild(Inset(choices));

        sheet = Make<PanelContainer>("Sheet", "Page");
        sheet.Visible = false;
        stage.AddChild(sheet);
        var inner = Column(12);
        sheet.AddChild(inner);
        sheetHead = Column(0);
        inner.AddChild(sheetHead);
        tabs = Row(6);
        inner.AddChild(tabs);
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.Reserve, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true };
        body = Column(10);
        body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(Inset(body));
        inner.AddChild(scroll);
        status = Text("NoteLabel", "", wrap: true);
        inner.AddChild(status);
        sheetFoot = Column(0);
        inner.AddChild(sheetFoot);

        asks = new Control { Name = "Asks", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        askShade = Shade(0.4f);
        askShade.Visible = false;
        root.AddChild(askShade);
        root.AddChild(asks);
        ask = Make<PanelContainer>("Sheet", "Question");
        asks.AddChild(ask);
        askBody = Column(12);
        ask.AddChild(askBody);

        PadActions();
        // (A wrapped line's height is known only once it has its width, a frame or two after it is written.)
        foreach (var part in new Control[] { choices, askBody }) part.MinimumSizeChanged += Settle;
        GetViewport().SizeChanged += Anew;
        Prefs.Changed += Anew;
        Relayout();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Anew;
        Prefs.Changed -= Anew;
    }

    static ColorRect Shade(float strength) => new() { Color = new Color(HudTheme.InkDeep, strength), MouseFilter = Control.MouseFilterEnum.Stop };

    /// <summary>Room on the right of what scrolls, between it and the bar. (The bar's own room is kept whether it is there or not: nothing gets narrower when it comes.)</summary>
    static MarginContainer Inset(Control inside)
    {
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_right", 6);
        // (A focus ring or a button that grows under the pointer is not cut by the scroller's edge.)
        margin.AddThemeConstantOverride("margin_left", 5);
        margin.AddThemeConstantOverride("margin_top", 5);
        margin.AddThemeConstantOverride("margin_bottom", 5);
        margin.AddChild(inside);
        return margin;
    }

    /// <summary>The gamepad's own buttons for yes, no and the way about, where the project has none.</summary>
    static void PadActions()
    {
        foreach (var (action, button) in new[] { ("ui_accept", JoyButton.A), ("ui_cancel", JoyButton.B), ("ui_up", JoyButton.DpadUp), ("ui_down", JoyButton.DpadDown), ("ui_left", JoyButton.DpadLeft), ("ui_right", JoyButton.DpadRight) })
        {
            if (InputMap.ActionGetEvents(action).Any((e) => e is InputEventJoypadButton b && b.ButtonIndex == button)) continue;
            InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });
        }
    }

    // ---- Opening and shutting

    /// <summary>The title screen.</summary>
    public void OpenTitle()
    {
        title = true;
        Look();
        Begin(TitleChoices);
    }

    /// <summary>The pause menu, over the day it holds; with a page of it open at once ("settings", "load", "save").</summary>
    public void OpenPause(string open = "")
    {
        title = false;
        Look();
        Begin(PauseChoices);
        if (open.Length > 0) Open(open);
    }

    /// <summary>Only a question, over whatever is open; the asker follows with it.</summary>
    public void OpenQuestion()
    {
        title = false;
        Begin(() => { });
        column.Visible = false;
    }

    void Begin(Action fill)
    {
        busy = parting = false;
        page = "";
        sheet.Visible = false;
        ShutAsk();
        Clear(choices);
        top = null;
        fill();
        Relayout();
        root.Visible = true;
        HudParts.Show(column, true, new Vector2(0, column.Size.Y / 2));
        column.Modulate = new Color(1, 1, 1, Prefs.Now.ReducedMotion ? 1 : 0);
        shade.Modulate = column.Modulate;
        shade.CreateTween().TweenProperty(shade, "modulate:a", 1f, Prefs.Now.ReducedMotion ? 0.001f : Ease);
        FocusFirst(choices);
    }

    public void Shut()
    {
        GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
        ShutAsk();
        page = "";
        root.Visible = false;
    }

    /// <summary>Open a page beside the choices: "new", "load", "save", "settings" (or "settings:controls").</summary>
    public void Open(string what)
    {
        var parts = what.Split(':');
        before = GetViewport().GuiGetFocusOwner();
        page = parts[0];
        status.Text = "";
        capturing = null;
        fillSaves = null;
        Clear(tabs);
        Clear(body);
        Clear(sheetFoot);
        switch (page)
        {
            case "new": NewPage(); break;
            case "load": LoadPage(); break;
            case "save": SavePage(); break;
            case "settings": SettingsPage(parts.Length > 1 ? parts[1] : "picture"); break;
            default: page = ""; return;
        }
        tabs.Visible = tabs.GetChildCount() > 0;
        foreach (var button in choices.GetChildren().OfType<BaseButton>()) button.SetPressedNoSignal(button.GetMeta("page", "").AsString() == page);
        Relayout();
        scroll.ScrollVertical = 0;
        if (Prefs.Now.ReducedMotion) (sheet.Visible, sheet.Modulate, sheet.Scale) = (true, Colors.White, Vector2.One);
        else HudParts.Show(sheet, true, new Vector2(0, sheet.Size.Y / 2));
        FocusFirst(tabs.Visible ? tabs : body);
    }

    void Head(string icon, string name)
    {
        Clear(sheetHead);
        sheetHead.AddChild(Header(icon, Text("PanelTitle", name), CloseSheet));
    }

    void CloseSheet()
    {
        if (page.Length == 0) return;
        var was = page;
        page = "";
        capturing = null;
        fillSaves = null;
        HudParts.Show(sheet, false, new Vector2(0, sheet.Size.Y / 2));
        foreach (var button in choices.GetChildren().OfType<BaseButton>()) button.SetPressedNoSignal(false);
        if (KeyboardNav) (choices.GetChildren().OfType<Control>().FirstOrDefault((c) => c.GetMeta("page", "").AsString() == was && c.FocusMode == Control.FocusModeEnum.All) ?? First(choices))?.GrabFocus();
    }

    void FocusFirst(Control inside)
    {
        if (KeyboardNav) Callable.From(() => { if (IsInstanceValid(inside)) First(inside)?.GrabFocus(); }).CallDeferred();
    }

    /// <summary>Where keys and pad begin in there. On the title that is Continue, also as long as the saves are read and it is not known whether there is anything to go on with.</summary>
    Control? First(Control inside) => inside == choices && title && Reading ? Offered("Continue") : FirstFocus(inside);

    /// <summary>Say how something went, under the page (or as the only line of the column).</summary>
    void Say(string line)
    {
        status.Text = line;
        Relayout();
    }

    /// <summary>Run something that takes a moment; the menu waits, and says what went wrong.</summary>
    async void Do(string doing, Func<System.Threading.Tasks.Task<string?>> work, Action? done = null, Action? failed = null)
    {
        if (busy) return;
        busy = true;
        Say(doing);
        string? wrong;
        try { wrong = await work(); }
        catch (Exception error) { wrong = error.Message; }
        busy = false;
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        if (wrong != null) failed?.Invoke();
        if (wrong == null) { Say(""); done?.Invoke(); }
        else if (page.Length > 0) Say(wrong);
        else Ask("That did not work", wrong, ("Close", null));
    }

    // ---- A question over it all

    void Ask(string heading, string text, params (string Label, Action? Press)[] answers) => Ask(heading, text, null, answers);

    /// <param name="edit">The words in a line to type in, or null for none. The answers read it from <see cref="Typed"/>.</param>
    void Ask(string heading, string text, string? edit, params (string Label, Action? Press)[] answers)
    {
        if (!asks.Visible) before = GetViewport().GuiGetFocusOwner();
        Clear(askBody);
        askBody.AddChild(Text("CardTitle", heading, wrap: true));
        if (text.Length > 0) askBody.AddChild(Text("BodyLabel", text, wrap: true));
        typed = null;
        if (edit != null)
        {
            typed = Line(edit);
            typed.TextSubmitted += (_) => { var press = answers[0].Press; ShutAsk(); press?.Invoke(); };
            askBody.AddChild(typed);
        }
        var row = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("h_separation", 8);
        row.AddThemeConstantOverride("v_separation", 8);
        foreach (var (label, press) in answers) row.AddChild(Button("SheetButton", label, () => { ShutAsk(); press?.Invoke(); }));
        if (answers.Length > 0) askBody.AddChild(row);
        else row.QueueFree();
        askAway = ShutAsk;
        askShade.Visible = true;
        asks.Visible = true;
        Relayout();
        HudParts.Show(ask, true);
        if (typed is { } field) Later(field, () => { field.GrabFocus(); field.SelectAll(); });
        else FocusFirst(row);
    }

    LineEdit? typed;
    string Typed { get; set; } = "";

    static LineEdit Line(string text)
    {
        var line = new LineEdit { Text = text, MaxLength = 40, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34), Name = "Naming" };
        return line;
    }

    void ShutAsk()
    {
        if (!asks.Visible) return;
        Typed = typed?.Text ?? "";
        typed = null;
        askAway = null;
        asks.Visible = askShade.Visible = false;
        if (KeyboardNav && before != null && IsInstanceValid(before) && before.IsVisibleInTree() && before.FocusMode == Control.FocusModeEnum.All) before.GrabFocus();
        else GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
    }

    /// <summary>One step back: the question, the page, then the menu itself (a day goes on; the title stays).</summary>
    public void Back()
    {
        if (busy) return;
        if (askAway != null) askAway();
        else if (page.Length > 0) CloseSheet();
        else if (!title) host.Resume();
    }

    // ---- Keys and the pad

    public override void _Input(InputEvent e)
    {
        if (!Active) return;
        if (capturing != null)
        {
            if (Capture(e)) GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventMouseButton { Pressed: true }) KeyboardNav = false;
        var pad = e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f };
        var ways = e is InputEventKey { Pressed: true, Keycode: Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right } || pad;
        if (ways)
        {
            KeyboardNav = true;
            // (Nothing has the keyboard yet: the first press only takes it.)
            var held = GetViewport().GuiGetFocusOwner();
            if (held == null || !held.IsVisibleInTree())
            {
                (asks.Visible ? FirstFocus(askBody) : !column.Visible ? null : page.Length > 0 ? FirstFocus(body) ?? FirstFocus(sheet) : First(choices))?.GrabFocus();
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

    /// <summary>What the menu's own controls did not want goes no further.</summary>
    public override void _ShortcutInput(InputEvent e)
    {
        if (Active) GetViewport().SetInputAsHandled();
    }

    // ---- Where it all goes

    void Relayout()
    {
        if (root == null) return;
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Prefs.ScaleFor(window);
        Scale = new Vector2(scale, scale);
        root.Theme = Prefs.Theme();
        var size = window / scale;
        foreach (var part in new Control[] { root, shade, stage, askShade, asks }) (part.Position, part.Size) = (Vector2.Zero, size);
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
        var wide = Mathf.Min(ColumnWidth * (float)Math.Sqrt(Prefs.Now.TextSize), size.X * 0.36f);
        columnScroll.CustomMinimumSize = Vector2.Zero;
        column.Size = new Vector2(wide, 0);
        var frame = column.GetCombinedMinimumSize().Y;
        var high = Mathf.Min(tall, frame + ((Control)columnScroll.GetChild(0)).GetCombinedMinimumSize().Y);
        var from = top is { } held ? Mathf.Clamp(held, Edge, size.Y / 2) : (size.Y - high) / 2;
        column.Size = new Vector2(wide, Mathf.Min(high, size.Y - Edge - from));
        column.Position = new Vector2(Edge, from);
        var x = Edge + wide + Gap;
        var w = Mathf.Min(SheetWidth * (float)Math.Sqrt(Prefs.Now.TextSize), size.X - x - Edge);
        sheet.Size = new Vector2(w, Mathf.Min(tall, 760));
        sheet.Position = new Vector2(x, (size.Y - sheet.Size.Y) / 2);
        var askWide = Mathf.Min(420, size.X - Edge * 2);
        ask.Size = new Vector2(askWide, 0);
        ask.Size = new Vector2(askWide, ask.GetCombinedMinimumSize().Y);
        ask.Position = (size - ask.Size) / 2;
    }

    /// <summary>What does not fit just now (<see cref="HudFit"/>), for the preview's <c>--fit</c>.</summary>
    internal List<string> Fit() => !Active ? new() : HudFit.Check(asks.Visible ? asks : stage);

    /// <summary>The preview's <c>--menu</c>: "title", "pause", or a page ("settings:controls", "load"; "+title" on the end opens it from the title screen).</summary>
    internal void Preview(string what, bool asking)
    {
        var from = what.EndsWith("+title");
        if (from) what = what[..^6];
        if (what == "title" || from) OpenTitle(); else OpenPause();
        if (what is not ("title" or "pause")) Open(what);
        if (asking) Ask("Save over this one?", "Before the move across the lane: Mara Venn, Tuesday, 14:20.", "Before the move", ("Save here", null), ("Cancel", null));
    }

    // ---- Pieces the pages share

    /// <summary>A wide row to press, with a line under its name when there is more to say; the first of a menu stands out as a card.</summary>
    static Button Choice(string label, string icon, string note, Action press, string opens = "", bool first = false)
    {
        var words = Column(1);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        words.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        words.AddChild(Text("GoalTitle", label));
        if (note.Length > 0) words.AddChild(Text("NoteLabel", note, wrap: true));
        var face = Row(10);
        face.AddChild(HudIcons.Icon(icon, 20, HudTheme.Green));
        face.AddChild(words);
        // (A plain row's pressed look keeps its words dark; a card's turns the ground dark and would hide them.)
        var button = Composed(first ? "GoalCard" : "CardItem", face, press);
        button.Name = label.Replace(" ", "");
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.ToggleMode = opens.Length > 0;
        if (opens.Length > 0) button.SetMeta("page", opens);
        return button;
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
