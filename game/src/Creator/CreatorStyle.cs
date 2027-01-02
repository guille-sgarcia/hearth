using System;
using Godot;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Hearth.Menu;

namespace Hearth.Creator;

/// <summary>
/// The creator's look is the HUD's: its parts, its letters, its units (one is a pixel at 1080 high). Here is what the kit has no part
/// for: the names of the creator's words, a longer text field, a list to open, a colour to pick.
/// </summary>
public static class CreatorStyle
{
    public static readonly Color Ink = Kit.Ink, Green = Color.FromHtml("#3aa23a");
    public static Color InkA(float a) => new(Kit.Ink, a);

    static Theme? cached;
    static double sized;

    public static Theme Get()
    {
        if (cached != null && sized == Prefs.Now.TextSize) return cached;
        sized = Prefs.Now.TextSize;
        // (Not deep: the letters are the HUD's own, cut already.)
        var t = (Theme)Kit.Theme().Duplicate(false);

        Label(t, "CrHead", 20, 700, Ink);
        Label(t, "CrNote", 18, 560, Kit.Soft);
        Label(t, "CrWarn", 18, 660, Kit.Bad);
        Label(t, "CrSmall", 18, 540, Kit.Soft);
        Label(t, "CrFigure", 18, 600, Kit.Soft, figures: true);
        Label(t, "CrValue", 19, 640, Ink);
        Label(t, "CrStrong", 20, 740, Ink);
        Label(t, "CrHint", 19, 600, Ink);

        t.SetStylebox("focus", "HSlider", FocusBox(8));

        var line = new Color(Kit.Ink, 0.45f);
        t.SetTypeVariation("CrArea", "TextEdit");
        t.SetStylebox("normal", "CrArea", Box(Kit.Paper, 16, 16, 10, line, 2));
        t.SetStylebox("focus", "CrArea", Box(Kit.White, 16, 16, 10, Kit.Focus, 3));
        Letters(t, "CrArea", 19, 560);
        t.SetColor("font_placeholder_color", "CrArea", Kit.Soft);
        t.SetColor("caret_color", "CrArea", Ink);

        // A choice from a long list opens one: it looks like a field, not like a pill.
        t.SetTypeVariation("CrList", "OptionButton");
        t.SetStylebox("normal", "CrList", Box(Kit.Paper, 16, 16, 8, line, 2));
        t.SetStylebox("hover", "CrList", Box(Kit.White, 16, 16, 8, Kit.IconInk, 2));
        t.SetStylebox("pressed", "CrList", Box(Kit.White, 16, 16, 8, Kit.Focus, 3));
        t.SetStylebox("focus", "CrList", FocusBox(16));
        Letters(t, "CrList", 19, 600);
        t.SetStylebox("panel", "PopupMenu", Box(Kit.White, 16, 10, 10, Kit.Line, 1));
        t.SetStylebox("hover", "PopupMenu", Box(Color.FromHtml("#cdf8b6"), 10));
        Letters(t, "PopupMenu", 19, 600);
        t.SetConstant("v_separation", "PopupMenu", 12);
        t.SetStylebox("panel", "PopupPanel", Box(Kit.White, 18, 14, 14, Kit.Line, 1));

        t.SetTypeVariation("CrPick", "ColorPickerButton");
        foreach (var (state, fill) in new[] { ("normal", Kit.Paper), ("hover", Kit.White), ("pressed", Kit.White), ("hover_pressed", Kit.White) })
            t.SetStylebox(state, "CrPick", Box(fill, 99, 6, 6, line, 2));
        t.SetStylebox("focus", "CrPick", FocusBox(99));
        return cached = t;
    }

    static void Letters(Theme t, string type, int size, int weight)
    {
        t.SetFont("font", type, Kit.FontOf(size, weight, false));
        t.SetFontSize("font_size", type, Kit.SizeOf(size));
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) t.SetColor(state, type, Ink);
        t.SetColor("font_disabled_color", type, Kit.OffInk);
    }

    static void Label(Theme t, string type, int size, int weight, Color colour, bool figures = false)
    {
        t.SetTypeVariation(type, "Label");
        t.SetFont("font", type, Kit.FontOf(size, weight, figures));
        t.SetFontSize("font_size", type, Kit.SizeOf(size));
        t.SetColor("font_color", type, colour);
    }

    public static StyleBoxFlat Box(Color bg, float radius, float padX = 0, float padY = 0, Color? border = null, int borderWidth = 0)
    {
        var box = new StyleBoxFlat { BgColor = bg, AntiAliasing = true, AntiAliasingSize = 0.8f, CornerDetail = 10 };
        box.SetCornerRadiusAll((int)radius);
        box.ContentMarginLeft = box.ContentMarginRight = padX;
        box.ContentMarginTop = box.ContentMarginBottom = padY;
        if (border is { } b && borderWidth > 0)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(borderWidth);
        }
        return box;
    }

    public static StyleBoxFlat FocusBox(float radius)
    {
        var box = Box(Colors.Transparent, radius + 4, 0, 0, Kit.Focus, 3);
        box.DrawCenter = false;
        box.SetExpandMarginAll(4);
        return box;
    }
}

/// <summary>What a pill in the creator is for.</summary>
public enum Of
{
    /// <summary>One of a few on a panel: green when it is chosen.</summary>
    Choice,
    /// <summary>One of a few on a bar of their own: only the chosen one has a ground.</summary>
    Tab,
    /// <summary>The main answer.</summary>
    Main,
    Plain,
    /// <summary>Something is lost by it.</summary>
    Danger,
    /// <summary>Words that can be pressed.</summary>
    Link,
    /// <summary>A small number: which outfit.</summary>
    Number,
}

/// <summary>A colour to choose: a round of it, with a green ring when it is the one.</summary>
public sealed partial class Swatch : KitButton
{
    const float Wide = 40;
    readonly Color colour;

    public Swatch(string hex, bool on, string label, Action? pick)
    {
        colour = Color.FromHtml(hex);
        Tip = label;
        On = on;
        if (pick != null) Pressed += pick;
    }

    public Swatch() : this("#888888", false, "", null) { }

    public override Vector2 _GetMinimumSize() => new(Wide, Wide);

    protected override void Paint(CanvasItem on)
    {
        var (c, r) = (Size / 2, Wide / 2 - 4);
        if (On)
        {
            on.DrawCircle(c, r + 4, CreatorStyle.Green, true, -1, true);
            on.DrawCircle(c, r + 1, Kit.White, true, -1, true);
            r -= 1;
        }
        on.DrawCircle(c, r, colour, true, -1, true);
        on.DrawArc(c, r - 0.5f, 0, Mathf.Tau, 40, CreatorStyle.InkA(0.28f), 1.2f, true);
    }
}

/// <summary>Words on the green of a heading, as a panel has it.</summary>
public sealed partial class Banner : GlassSheet
{
    public Banner(string text) : base(0)
    {
        Glaze = Glaze.Heading;
        Pad(18, 0);
        CustomMinimumSize = new Vector2(0, 48);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
        var words = Kit.Words(text, 23, 710, Kit.White);
        Kit.Lit(words, true);
        AddChild(words);
    }

    public Banner() : this("") { }
}
