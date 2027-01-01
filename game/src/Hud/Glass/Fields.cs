using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>What is typed, ticked, chosen and scrolled.</summary>
public static class Fields
{
    static StyleBoxFlat Flat(Color colour, float x = 0, float y = 0) => new() { BgColor = colour, ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y, AntiAliasingSize = 0.7f };

    internal static StyleBoxFlat Rounded(Color colour, int by)
    {
        var box = Flat(colour);
        box.SetCornerRadiusAll(by);
        return box;
    }

    /// <summary>The looks of the engine's own controls, in the kit's theme.</summary>
    internal static void Dress(Theme t)
    {
        StyleBoxFlat Field(Color ground, Color line, int wide)
        {
            var box = Flat(ground, 18, 8);
            box.BorderColor = line;
            box.SetBorderWidthAll(wide);
            box.SetCornerRadiusAll(16);
            box.CornerDetail = 10;
            return box;
        }
        t.SetStylebox("normal", "LineEdit", Field(Kit.Paper, new Color(Kit.Ink, 0.45f), 2));
        t.SetStylebox("focus", "LineEdit", Field(Kit.White, Kit.Focus, 3));
        t.SetStylebox("read_only", "LineEdit", Field(Kit.Off, Kit.Line, 2));
        t.SetColor("font_color", "LineEdit", Kit.Ink);
        t.SetColor("caret_color", "LineEdit", Kit.Ink);
        t.SetColor("font_placeholder_color", "LineEdit", Kit.Soft);
        t.SetColor("font_uneditable_color", "LineEdit", Kit.OffInk);
        t.SetColor("selection_color", "LineEdit", Kit.Green);
        t.SetColor("font_selected_color", "LineEdit", Kit.Ink);
        t.SetConstant("caret_width", "LineEdit", 2);
        // The bar is 12 wide to the pointer, and 6 to the eye until it is there.
        foreach (var (type, down) in new[] { ("VScrollBar", true), ("HScrollBar", false) })
        {
            StyleBoxFlat Grip(Color colour, int clear)
            {
                var box = Flat(colour);
                box.BorderColor = Colors.Transparent;
                if (down) { box.BorderWidthLeft = clear; box.ContentMarginLeft = box.ContentMarginRight = 6; }
                else { box.BorderWidthTop = clear; box.ContentMarginTop = box.ContentMarginBottom = 6; }
                box.SetCornerRadiusAll(3);
                return box;
            }
            // (The bar is as wide as its track asks for: without margins there it was no width at all, and never seen.)
            t.SetStylebox("scroll", type, Grip(new Color(Kit.Soft, 0.16f), 6));
            t.SetStylebox("scroll_focus", type, Grip(new Color(Kit.Soft, 0.16f), 6));
            t.SetStylebox("grabber", type, Grip(new Color(Kit.Soft, 0.55f), 6));
            t.SetStylebox("grabber_highlight", type, Grip(new Color(Kit.Soft, 0.75f), 0));
            t.SetStylebox("grabber_pressed", type, Grip(Kit.Soft, 0));
        }
        t.SetStylebox("panel", "ScrollContainer", new StyleBoxEmpty());
        t.SetStylebox("focus", "ScrollContainer", new StyleBoxEmpty());

        // Sliders (volumes, the camera's speed).
        StyleBoxFlat Run(Color colour)
        {
            var box = Flat(colour);
            box.SetCornerRadiusAll(6);
            box.ContentMarginTop = box.ContentMarginBottom = 6;
            return box;
        }
        t.SetStylebox("slider", "HSlider", Run(new Color(Kit.Ink, 0.22f)));
        t.SetStylebox("grabber_area", "HSlider", Run(Color.FromHtml("#4db845")));
        t.SetStylebox("grabber_area_highlight", "HSlider", Run(Color.FromHtml("#3aa23a")));
        var knob = KnobTexture(Kit.White, Kit.IconInk);
        var knobOn = KnobTexture(Kit.White, Kit.Focus);
        t.SetIcon("grabber", "HSlider", knob);
        t.SetIcon("grabber_highlight", "HSlider", knobOn);
        t.SetIcon("grabber_disabled", "HSlider", KnobTexture(Kit.Off, Kit.OffInk));
    }

    static Texture2D KnobTexture(Color fill, Color ring)
    {
        const int S = 44;
        var img = Image.CreateEmpty(S, S, false, Image.Format.Rgba8);
        img.Fill(new Color(0, 0, 0, 0));
        var c = new Vector2(S / 2f, S / 2f);
        for (var y = 0; y < S; y++)
            for (var x = 0; x < S; x++)
            {
                var d = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(c);
                if (d <= 15f) img.SetPixel(x, y, fill);
                else if (d <= 18.5f) img.SetPixel(x, y, ring);
            }
        img.Resize(24, 24, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>
    /// A place that scrolls down when what is in it is longer. It follows the focus, leaves the bar its room, and the bar is always
    /// there when there is more.
    /// </summary>
    /// <param name="round">Room round what is in it, for the ring and the shadows of buttons that reach its edges.</param>
    public static ScrollContainer Scroll(Control inside, float high, int round = 0)
    {
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, high), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, ScrollDeadzone = 6 };
        var room = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var side in new[] { "margin_left", "margin_top", "margin_bottom" }) room.AddThemeConstantOverride(side, round);
        room.AddThemeConstantOverride("margin_right", Math.Max(6, round));
        room.AddChild(inside);
        inside.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(room);
        Airy(scroll);
        return scroll;
    }

    /// <summary>
    /// What scrolls is cut a ring's width outside its place, not at its very edge: the ring of the keyboard round the first row is whole.
    /// (The engine tells its own edge at each drawing, just before this.)
    /// </summary>
    public static void Airy(ScrollContainer scroll) =>
        scroll.Draw += () => RenderingServer.CanvasItemSetCustomRect(scroll.GetCanvasItem(), true, new Rect2(Vector2.Zero, scroll.Size).Grow(KitButton.Out));
}

/// <summary>A line to type in, 46 high, with an x once there is something in it.</summary>
public sealed partial class TextField : LineEdit
{
    readonly MiniButton clear;

    public TextField(string hint, Action<string>? changed = null, float wide = 260)
    {
        PlaceholderText = hint;
        CustomMinimumSize = new Vector2(wide, 46);
        ContextMenuEnabled = false;
        CaretBlink = true;
        clear = new MiniButton("x", Kit.Ink) { Tip = "Clear", Visible = false, FocusMode = FocusModeEnum.None };
        AddChild(clear);
        // (The focus first: whoever hears of the change may make this field anew, and gives the new one what this one had.)
        clear.Pressed += () => { GrabFocus(); Wipe(); };
        if (changed != null) Changed += changed;
        TextChanged += Told;
        Resized += () => clear.Position = new Vector2(Size.X - 45, 0);
    }

    public TextField() : this("") { }

    /// <summary>What it holds now, after each letter and after the x.</summary>
    public event Action<string>? Changed;

    /// <summary>It has an x once there is something in it; not so a number, which is typed over.</summary>
    public bool Clears { get; init; } = true;

    /// <summary>Empties it, and says so as the x does.</summary>
    public void Wipe() { Text = ""; Told(""); }

    void Told(string text)
    {
        clear.Visible = Clears && text.Length > 0;
        Changed?.Invoke(text);
    }

    public override void _Ready() => clear.Visible = Clears && Text.Length > 0;

    public override void _Draw()
    {
        if (Nav.On && HasFocus()) KitButton.Ring(this, new Rect2(Vector2.Zero, Size), 16);
    }
}

/// <summary>A row that is ticked or not, 46 high; all of it can be pressed.</summary>
public sealed partial class CheckRow : KitButton
{
    readonly Label words;

    public CheckRow(string text, bool ticked, Action<bool>? changed = null)
    {
        words = Kit.Words(text, 19, 560, Kit.Ink);
        Face.AddChild(words);
        On = ticked;
        Pressed += () => { On = !On; changed?.Invoke(On); };
    }

    public CheckRow() : this("", false) { }

    public override Vector2 _GetMinimumSize() => new(words.GetCombinedMinimumSize().X + 46, 46);

    protected override void Settle()
    {
        base.Settle();
        words.Position = new Vector2(38, 0);
        words.Size = new Vector2(Size.X - 40, Size.Y);
    }

    protected override void Restyle() => words?.AddThemeColorOverride("font_color", Disabled ? Kit.OffInk : Kit.Ink);

    static readonly StyleBoxFlat Empty = Box(Kit.White, Kit.IconInk), Full = Box(Kit.Plus, Kit.Plus), Grey = Box(Kit.Off, Kit.OffInk);

    static StyleBoxFlat Box(Color ground, Color line)
    {
        var box = new StyleBoxFlat { BgColor = ground, BorderColor = line, AntiAliasingSize = 0.7f };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(8);
        return box;
    }

    protected override void Paint(CanvasItem on)
    {
        var at = new Rect2(1, (Size.Y - 26) / 2, 26, 26);
        on.DrawStyleBox(Disabled ? Grey : On ? Full : Empty, at);
        if (!On) return;
        var p = at.Position;
        on.DrawPolyline([p + new Vector2(7, 13.5f), p + new Vector2(11.5f, 18), p + new Vector2(19.5f, 8.5f)], Disabled ? Kit.OffInk : Kit.White, 3f, true);
    }
}

/// <summary>One of a few, side by side and 44 high: "Full, Low, Off". The chosen one is green.</summary>
public sealed partial class Segments : HBoxContainer
{
    readonly List<Part> parts = new();

    public Segments(IReadOnlyList<string> names, string chosen, Action<string>? picked = null)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);
        foreach (var name in names)
        {
            var part = new Part(name) { Name = name };
            part.Pressed += () => { Chosen = name; picked?.Invoke(name); };
            parts.Add(part);
            AddChild(part);
        }
        Chosen = chosen;
    }

    public Segments() : this(["Full", "Low", "Off"], "Full") { }

    public string Chosen
    {
        get => parts.Find((p) => p.On)?.Text ?? "";
        set { foreach (var p in parts) p.On = p.Text == value; }
    }

    sealed partial class Part : KitButton
    {
        readonly Label words;
        public string Text => words.Text;

        public Part(string text)
        {
            words = Kit.Words(text, 19, 640, Kit.Ink);
            words.HorizontalAlignment = HorizontalAlignment.Center;
            Face.AddChild(words);
        }

        public Part() : this("") { }

        public override Vector2 _GetMinimumSize() => new(words.GetCombinedMinimumSize().X + 32, 44);
        protected override void Settle() { base.Settle(); words.Size = Size; }
        protected override void Restyle() => words?.AddThemeColorOverride("font_color", Disabled ? Kit.OffInk : Kit.Ink);
        static readonly Glaze Rest = Glaze.Card with { Radius = 22 }, Chosen = Glaze.Chosen with { Radius = 22 };
        protected override Glaze? Look() => Disabled ? Glaze.Off : On ? Chosen : Rest;
    }
}

/// <summary>A card on a panel that is pressed as a whole: an offer, a choice, a saved game, a person. Chosen (<c>On</c>) it is green.</summary>
public sealed partial class GlassCard : KitButton
{
    readonly MarginContainer box;

    public GlassCard(Control inside, Action? pressed = null, string tip = "")
    {
        Tip = tip;
        box = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var (side, by) in new[] { ("margin_left", 14), ("margin_right", 14), ("margin_top", 10), ("margin_bottom", 10) })
            box.AddThemeConstantOverride(side, by);
        box.AddChild(inside);
        Face.AddChild(box);
        box.MinimumSizeChanged += () => { UpdateMinimumSize(); Settle(); };
        if (pressed != null) Pressed += pressed;
    }

    public GlassCard() : this(new Control()) { }

    public override Vector2 _GetMinimumSize()
    {
        var min = Least(box);
        return new Vector2(min.X, Mathf.Max(46, min.Y));
    }

    protected override void Settle()
    {
        base.Settle();
        box.Position = Vector2.Zero;
        box.Size = Size;
    }

    protected override void Restyle()
    {
        // (Greyed out by its glass more than by its words: they give the reason, and are read.)
        box.Modulate = new Color(1, 1, 1, Disabled && !On ? KitRules.OFF_CARD : 1f);
    }

    static readonly Glaze Chosen = Glaze.Chosen with { Radius = 18 }, Shut = Glaze.Off with { Radius = 18 };
    // (What is so already cannot be pressed, and is green all the same.)
    protected override Glaze? Look() => On ? Chosen : Disabled ? Shut : Glaze.Card;
}
