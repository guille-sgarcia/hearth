using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Hud.Cloth;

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
        StyleBoxFlat Field(Color line)
        {
            var box = Flat(Color.FromHtml("#fbf0d8"), 14, 8);
            box.BorderColor = line;
            box.BorderWidthBottom = 3;
            return box;
        }
        t.SetStylebox("normal", "LineEdit", Field(Color.FromHtml("#8a5a3a")));
        t.SetStylebox("focus", "LineEdit", Field(Kit.Ink));
        t.SetStylebox("read_only", "LineEdit", Field(Kit.Off));
        t.SetColor("font_color", "LineEdit", Kit.Ink);
        t.SetColor("caret_color", "LineEdit", Kit.Ink);
        t.SetColor("font_placeholder_color", "LineEdit", Kit.Soft);
        t.SetColor("font_uneditable_color", "LineEdit", Kit.OffInk);
        t.SetColor("selection_color", "LineEdit", Kit.Butter);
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

        // Sliders (Sound volumes, Camera speed): stitched bar matching NeedMark's paper and line.
        var rail = Flat(Kit.BarPaper);
        rail.BorderColor = Kit.BarLine;
        rail.SetBorderWidthAll(2);
        rail.SetCornerRadiusAll(4);
        rail.ContentMarginTop = rail.ContentMarginBottom = 5;
        var fill = Flat(Kit.BarLine);
        fill.SetCornerRadiusAll(3);
        var focusFill = Flat(Kit.Butter);
        focusFill.SetCornerRadiusAll(3);
        t.SetStylebox("slider", "HSlider", rail);
        t.SetStylebox("grabber_area", "HSlider", fill);
        t.SetStylebox("grabber_area_highlight", "HSlider", focusFill);
        var knob = KnobTexture(Kit.ButtonCloth, Kit.Ink);
        var knobOn = KnobTexture(Kit.Butter, Kit.Ink);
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
                else if (d <= 19f) img.SetPixel(x, y, ring);
            }
        img.Resize(24, 24, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>
    /// A place that scrolls down when what is in it is longer. It follows the focus, leaves the bar its room, and the bar is always
    /// there when there is more.
    /// </summary>
    public static ScrollContainer Scroll(Control inside, float high)
    {
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, high), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, ScrollDeadzone = 6 };
        var room = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        room.AddThemeConstantOverride("margin_right", 6);
        room.AddChild(inside);
        inside.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(room);
        return scroll;
    }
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
        clear.Pressed += () => { Text = ""; Told(""); GrabFocus(); };
        if (changed != null) Changed += changed;
        TextChanged += Told;
        Resized += () => clear.Position = new Vector2(Size.X - 45, 0);
    }

    public TextField() : this("") { }

    /// <summary>What it holds now, after each letter and after the x.</summary>
    public event Action<string>? Changed;

    void Told(string text)
    {
        clear.Visible = text.Length > 0;
        Changed?.Invoke(text);
    }

    public override void _Ready() => clear.Visible = Text.Length > 0;

    public override void _Draw()
    {
        // (The engine's own ring is the line under it; the keyboard gets the kit's as well.)
        if (!Nav.On || !HasFocus()) return;
        var at = new Rect2(Vector2.Zero, Size).Grow(8);
        TextureFilter = TextureFilterEnum.Linear;
        Kit.Draw(this, "cloth/focus", at, Kit.Butter);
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

    public override Vector2 _GetMinimumSize() => new(words.GetCombinedMinimumSize().X + 40, 46);

    protected override void Settle()
    {
        base.Settle();
        words.Position = new Vector2(32, 0);
        words.Size = new Vector2(Size.X - 36, Size.Y);
    }

    protected override void Restyle() => words?.AddThemeColorOverride("font_color", Disabled ? Kit.OffInk : Kit.Ink);
    protected override void Shadow(CanvasItem on) { }

    static readonly StyleBoxFlat Empty = Box(Kit.BarPaper), Full = Box(Kit.Ink), Grey = Box(Kit.Off);

    static StyleBoxFlat Box(Color ground)
    {
        var box = new StyleBoxFlat { BgColor = ground, BorderColor = Kit.Ink, AntiAliasingSize = 0.7f };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(3);
        return box;
    }

    protected override void Cloth(CanvasItem on)
    {
        var at = new Rect2(2, (Size.Y - 22) / 2, 22, 22);
        on.DrawStyleBox(Disabled ? Grey : On ? Full : Empty, at);
        if (!On) return;
        var p = at.Position;
        on.DrawPolyline([p + new Vector2(5.5f, 11.5f), p + new Vector2(9.5f, 15.5f), p + new Vector2(16.5f, 7)], Disabled ? Kit.OffInk : Kit.Butter, 2.8f, true);
    }
}

/// <summary>One of a few, side by side and 44 high: "Full, Low, Off". The chosen one has an ink ground.</summary>
public sealed partial class Segments : HBoxContainer
{
    readonly List<Part> parts = new();

    public Segments(IReadOnlyList<string> names, string chosen, Action<string>? picked = null)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 0);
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
        protected override void Restyle() => words?.AddThemeColorOverride("font_color", Disabled ? Kit.OffInk : On ? Kit.Cream : Kit.Ink);
        protected override void Shadow(CanvasItem on) { }
        protected override void Cloth(CanvasItem on)
        {
            if (On) on.DrawStyleBox(Chosen, new Rect2(Vector2.Zero, Size));
        }

        static readonly StyleBoxFlat Chosen = Fields.Rounded(Kit.Ink, 4);
    }
}

/// <summary>A pressable card on a linen sheet (offers, choices, save slots, person picks), in the kit's paper and seam.</summary>
public sealed partial class ClothCard : KitButton
{
    readonly MarginContainer box;

    public ClothCard(Control inside, Action? pressed = null, string tip = "")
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

    public ClothCard() : this(new Control()) { }

    public override Vector2 _GetMinimumSize()
    {
        var min = box.GetCombinedMinimumSize();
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
        box.Modulate = new Color(1, 1, 1, Disabled ? 0.62f : 1f);
    }

    protected override void Shadow(CanvasItem on)
    {
        on.DrawStyleBox(ShadowBox, new Rect2(new Vector2(0, 2), Size));
    }

    protected override void Cloth(CanvasItem on)
    {
        var style = Disabled ? DisabledBox : On ? OnBox : NormalBox;
        on.DrawStyleBox(style, new Rect2(Vector2.Zero, Size));
    }

    static StyleBoxFlat MakeBox(Color bg, Color border, int borderW = 2)
    {
        var b = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasingSize = 0.7f };
        b.SetBorderWidthAll(borderW);
        b.SetCornerRadiusAll(5);
        return b;
    }

    static readonly StyleBoxFlat NormalBox = MakeBox(Kit.BarPaper, new Color(Kit.Seam, 0.85f), 2);
    static readonly StyleBoxFlat OnBox = MakeBox(new Color(Kit.Butter, 0.45f), Kit.Ink, 2);
    static readonly StyleBoxFlat DisabledBox = MakeBox(new Color(Kit.Off, 0.45f), new Color(Kit.Off, 0.8f), 1);
    static readonly StyleBoxFlat ShadowBox = Fields.Rounded(new Color(Kit.Under, 0.25f), 5);
}
