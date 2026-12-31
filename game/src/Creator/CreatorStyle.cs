using System;
using Godot;
using Hearth.Hud;
using Hearth.Hud.Glass;

namespace Hearth.Creator;

/// <summary>
/// The creator's look in the light Apple liquid glass palette (Outfit typography, navy ink #17324d,
/// steel-blue icons #1f4a73, frosted white-blue panels, bright Sims-4 green primary accent #4db845).
/// </summary>
public static class CreatorStyle
{
    public static readonly Color Ink = Kit.Ink, InkDeep = Kit.Ink, Cream = Kit.White, Green = Color.FromHtml("#4db845");
    public static readonly Color Paper = Color.FromHtml("#f4f9fe");
    public static readonly Color Warn = Kit.Low;
    public static Color InkA(float a) => new(Kit.Ink, a);

    static Theme? cached;

    public static Theme Get()
    {
        if (cached != null) return cached;
        var t = (Theme)Kit.Theme().Duplicate(true);
        var text = HudTheme.Face(false, 420);
        var mid = HudTheme.Face(false, 580);
        var bold = HudTheme.Face(false, 700);
        var heading = HudTheme.Face(false, 740);

        Label(t, "CrTitle", heading, 23, InkDeep);
        Label(t, "CrCrumb", bold, 12, Kit.Soft);
        Label(t, "CrHead", bold, 13, Kit.IconInk);
        Label(t, "CrNote", text, 13, Kit.Soft);
        Label(t, "CrWarn", mid, 13, Kit.Red);
        Label(t, "CrSmall", text, 12, Kit.Soft);
        Label(t, "CrValue", mid, 13, Ink);
        Label(t, "CrStrong", heading, 16, Ink);
        Label(t, "CrHint", mid, 13, Ink);
        Label(t, "CrRail", mid, 12, Ink);
        Label(t, "CrKey", bold, 11, Kit.Soft);

        var glassFill = new Color(Colors.White, 0.90f);
        var glassRim = new Color(Kit.IconInk, 0.16f);
        Panel(t, "CrBar", Shadowed(Box(glassFill, 0, 16, 10, glassRim, 1), 0.10f, 16, 3));
        Panel(t, "CrRailPanel", Shadowed(Box(glassFill, 20, 8, 10, glassRim, 1), 0.12f, 18, 6));
        Panel(t, "CrDrawer", Shadowed(Box(new Color(Colors.White, 0.93f), 22, 0, 0, glassRim, 1), 0.14f, 22, 8));
        Panel(t, "CrStrip", Shadowed(Box(glassFill, 22, 14, 8, glassRim, 1), 0.12f, 18, 6));
        Panel(t, "CrGlass", Box(new Color(Colors.White, 0.84f), 999, 6, 4, glassRim, 1));
        Panel(t, "CrMenu", Shadowed(Box(new Color(Colors.White, 0.97f), 16, 14, 12, glassRim, 1), 0.18f, 20, 8));
        Panel(t, "CrDialog", Shadowed(Box(new Color(Colors.White, 0.98f), 22, 22, 18, glassRim, 1), 0.25f, 30, 12));
        Panel(t, "CrHintPanel", Box(new Color(Colors.White, 0.90f), 14, 14, 8, new Color(Kit.Ink, 0.14f), 1));
        Panel(t, "CrRow", Box(new Color(Colors.White, 0.82f), 14, 10, 8, new Color(Kit.Ink, 0.12f), 1));
        Panel(t, "CrSection", Box(Colors.Transparent, 0, 18, 6));

        var clear = Colors.Transparent;
        var softHover = new Color(Kit.IconInk, 0.08f);
        var chosenFill = Color.FromHtml("#b3ee97");
        var chosenRim = Color.FromHtml("#359634");
        ButtonKind(t, "CrTab", mid, 13, 14, 12, 6, clear, softHover, chosenFill, Kit.Soft, Ink, Ink, null, chosenRim, 0, 2);
        ButtonKind(t, "CrSeg", mid, 12, 12, 11, 5, clear, softHover, Colors.White, Kit.Soft, Ink, Ink, null, new Color(Kit.IconInk, 0.24f), 0.08f);
        ButtonKind(t, "CrZone", mid, 12, 16, 6, 8, clear, softHover, Green, Ink, Ink, Kit.White);
        ButtonKind(t, "CrTile", mid, 12, 14, 8, 8, new Color(Colors.White, 0.88f), Color.FromHtml("#f2f8ff"), chosenFill, Ink, Ink, InkDeep,
            new Color(Kit.Ink, 0.12f), chosenRim, 0, 2);
        ButtonKind(t, "CrPrimary", bold, 13, 99, 18, 7, Green, Color.FromHtml("#5ec854"), Color.FromHtml("#33983a"), Kit.White, Kit.White, Kit.White, null, null, 0.16f);
        ButtonKind(t, "CrQuiet", mid, 13, 99, 12, 6, clear, softHover, new Color(Kit.IconInk, 0.14f), Ink, Ink, Ink);
        ButtonKind(t, "CrSoft", mid, 12, 99, 12, 5, new Color(Colors.White, 0.88f), Color.FromHtml("#f0f7ff"), chosenFill, Ink, Ink, Ink, new Color(Kit.Ink, 0.15f), chosenRim);
        ButtonKind(t, "CrIcon", mid, 12, 999, 7, 7, clear, softHover, chosenFill, Kit.IconInk, Ink, Ink);
        ButtonKind(t, "CrGlassIcon", mid, 12, 999, 7, 7, new Color(Colors.White, 0.90f), Color.FromHtml("#f0f7ff"), Green, Kit.IconInk, Ink, Kit.White, new Color(Kit.Ink, 0.14f));
        ButtonKind(t, "CrMember", mid, 13, 999, 8, 4, clear, softHover, chosenFill, Ink, Ink, InkDeep, null, chosenRim);
        ButtonKind(t, "CrPip", bold, 12, 999, 10, 4, new Color(Colors.White, 0.88f), Color.FromHtml("#f0f7ff"), chosenFill, Ink, Ink, Ink, new Color(Kit.Ink, 0.15f), chosenRim);
        ButtonKind(t, "CrOcc", mid, 12, 999, 10, 4, clear, softHover, chosenFill, Kit.Soft, Ink, Ink, null, chosenRim);
        ButtonKind(t, "CrDanger", bold, 13, 99, 16, 7, Kit.Red, Kit.Red.Lightened(0.08f), Kit.Red.Darkened(0.1f), Kit.White, Kit.White, Kit.White);
        ButtonKind(t, "CrLink", mid, 12, 8, 4, 2, clear, softHover, clear, Kit.IconInk, Kit.Focus, Kit.IconInk);

        // Sliders: rounded cool glass track, green fill, crisp white knob with navy ring.
        t.SetTypeVariation("CrSlider", "HSlider");
        var track = Box(new Color(Kit.Ink, 0.18f), 99);
        track.ContentMarginTop = track.ContentMarginBottom = 3;
        t.SetStylebox("slider", "CrSlider", track);
        var fill = Box(Green, 99);
        fill.ContentMarginTop = fill.ContentMarginBottom = 3;
        t.SetStylebox("grabber_area", "CrSlider", fill);
        t.SetStylebox("grabber_area_highlight", "CrSlider", fill);
        t.SetIcon("grabber", "CrSlider", Knob(18, Colors.White, Kit.IconInk));
        t.SetIcon("grabber_highlight", "CrSlider", Knob(18, Colors.White, Kit.Focus));
        t.SetIcon("grabber_disabled", "CrSlider", Knob(18, Kit.Off, Kit.OffInk));
        t.SetStylebox("focus", "CrSlider", FocusBox(8));

        t.SetTypeVariation("CrInput", "LineEdit");
        t.SetStylebox("normal", "CrInput", Box(new Color(Colors.White, 0.88f), 12, 10, 6, new Color(Kit.Ink, 0.24f), 1));
        t.SetStylebox("focus", "CrInput", Box(Colors.White, 12, 10, 6, Kit.Focus, 2));
        t.SetFont("font", "CrInput", mid);
        t.SetFontSize("font_size", "CrInput", 14);
        t.SetColor("font_color", "CrInput", Ink);
        t.SetColor("font_placeholder_color", "CrInput", Kit.Soft);
        t.SetColor("caret_color", "CrInput", Kit.Ink);
        t.SetColor("selection_color", "CrInput", new Color(Kit.Green, 0.35f));

        t.SetTypeVariation("CrName", "LineEdit");
        t.SetStylebox("normal", "CrName", Box(Colors.Transparent, 10, 8, 4));
        t.SetStylebox("focus", "CrName", Box(Colors.White, 10, 8, 4, Kit.Focus, 2));
        t.SetFont("font", "CrName", heading);
        t.SetFontSize("font_size", "CrName", 20);
        t.SetColor("font_color", "CrName", InkDeep);
        t.SetColor("caret_color", "CrName", Kit.Ink);

        t.SetTypeVariation("CrArea", "TextEdit");
        t.SetStylebox("normal", "CrArea", Box(new Color(Colors.White, 0.88f), 12, 10, 6, new Color(Kit.Ink, 0.24f), 1));
        t.SetStylebox("focus", "CrArea", Box(Colors.White, 12, 10, 6, Kit.Focus, 2));
        t.SetFont("font", "CrArea", text);
        t.SetFontSize("font_size", "CrArea", 13);
        t.SetColor("font_color", "CrArea", Ink);
        t.SetColor("font_placeholder_color", "CrArea", Kit.Soft);

        t.SetTypeVariation("CrCheck", "CheckBox");
        t.SetFont("font", "CrCheck", mid);
        t.SetFontSize("font_size", "CrCheck", 13);
        t.SetColor("font_color", "CrCheck", Ink);
        t.SetColor("font_hover_color", "CrCheck", Ink);
        t.SetColor("font_pressed_color", "CrCheck", Ink);
        t.SetColor("font_hover_pressed_color", "CrCheck", Ink);
        t.SetColor("font_focus_color", "CrCheck", Ink);
        t.SetColor("font_disabled_color", "CrCheck", Kit.OffInk);
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) t.SetStylebox(s, "CrCheck", Box(Colors.Transparent, 8, 4, 3));
        t.SetStylebox("focus", "CrCheck", FocusBox(8));

        t.SetStylebox("panel", "PopupPanel", Shadowed(Box(new Color(Colors.White, 0.96f), 16, 12, 10, glassRim, 1), 0.18f, 18, 8));
        var grabber = Box(new Color(Kit.Soft, 0.45f), 99);
        grabber.ContentMarginLeft = grabber.ContentMarginRight = 3;
        t.SetStylebox("grabber", "VScrollBar", grabber);
        t.SetStylebox("grabber_highlight", "VScrollBar", Box(new Color(Kit.Soft, 0.7f), 99));
        t.SetStylebox("grabber_pressed", "VScrollBar", Box(Kit.Soft, 99));
        var scrollTrack = Box(Colors.Transparent, 99);
        scrollTrack.ContentMarginLeft = scrollTrack.ContentMarginRight = 3;
        t.SetStylebox("scroll", "VScrollBar", scrollTrack);
        return cached = t;
    }

    static Texture2D Knob(int size, Color fill, Color edge)
    {
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float r = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - r, y + 0.5f - r).Length();
                float a = Math.Clamp(r - 0.5f - d, 0, 1);
                var c = d > r - 2.5f ? edge : fill;
                img.SetPixel(x, y, new Color(c, c.A * a));
            }
        return ImageTexture.CreateFromImage(img);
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

    static StyleBoxFlat Shadowed(StyleBoxFlat box, float alpha, int size, int offsetY)
    {
        box.ShadowColor = new Color(14 / 255f, 24 / 255f, 32 / 255f, alpha);
        box.ShadowSize = size;
        box.ShadowOffset = new Vector2(0, offsetY);
        return box;
    }

    public static StyleBoxFlat FocusBox(float radius)
    {
        var box = Box(Colors.Transparent, radius + 2, 0, 0, Green, 2);
        box.DrawCenter = false;
        box.SetExpandMarginAll(2);
        return box;
    }

    static void Label(Theme t, string type, FontVariation face, int size, Color color)
    {
        t.SetTypeVariation(type, "Label");
        t.SetFont("font", type, face);
        t.SetFontSize("font_size", type, size);
        t.SetColor("font_color", type, color);
    }

    static void Panel(Theme t, string type, StyleBoxFlat box)
    {
        t.SetTypeVariation(type, "PanelContainer");
        t.SetStylebox("panel", type, box);
    }

    static void ButtonKind(Theme t, string type, FontVariation face, int size, float radius, float padX, float padY,
        Color normal, Color hover, Color on, Color text, Color hoverText, Color onText, Color? border = null, Color? onBorder = null, float shadow = 0, int onBorderWidth = 1)
    {
        t.SetTypeVariation(type, "Button");
        t.SetFont("font", type, face);
        t.SetFontSize("font_size", type, size);
        StyleBoxFlat Make(Color bg, Color? edge, int width = 1)
        {
            var box = Box(bg, radius, padX, padY, edge, edge != null ? width : 0);
            if (shadow > 0 && bg.A > 0.5f) Shadowed(box, shadow, 6, 2);
            return box;
        }
        t.SetStylebox("normal", type, Make(normal, border));
        t.SetStylebox("hover", type, Make(hover, border));
        t.SetStylebox("pressed", type, Make(on, onBorder ?? border, onBorderWidth));
        t.SetStylebox("hover_pressed", type, Make(on.A > 0.5f ? on.Lightened(0.06f) : on, onBorder ?? border, onBorderWidth));
        t.SetStylebox("disabled", type, Make(new Color(normal, normal.A * 0.5f), border));
        t.SetStylebox("focus", type, FocusBox(radius));
        t.SetColor("font_color", type, text);
        t.SetColor("font_hover_color", type, hoverText);
        t.SetColor("font_focus_color", type, text);
        t.SetColor("font_pressed_color", type, onText);
        t.SetColor("font_hover_pressed_color", type, onText);
        t.SetColor("font_disabled_color", type, new Color(text, text.A * 0.38f));
        t.SetConstant("h_separation", type, 6);
    }
}

/// <summary>creator icons (icons.ts), drawn as strokes so no glyph font is needed.</summary>
public partial class Glyph : Control
{
    public string Icon = "";
    public Color? Tint;
    public float Px = 16;

    public Glyph() { }

    public Glyph(string icon, float px = 16, Color? tint = null)
    {
        Icon = icon;
        Px = px;
        Tint = tint;
        CustomMinimumSize = new Vector2(px, px);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    Color Ink()
    {
        if (Tint is { } t) return t;
        for (Node? n = GetParent(); n != null; n = n.GetParent())
            if (n is Button b)
            {
                var name = b.Disabled ? "font_disabled_color" : b.ButtonPressed ? "font_pressed_color" : "font_color";
                return b.GetThemeColor(name);
            }
        return CreatorStyle.Ink;
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var c = Ink();
        float s = Math.Min(Size.X, Size.Y) / 16f;
        var o = (Size - new Vector2(16 * s, 16 * s)) / 2;
        Vector2 P(float x, float y) => o + new Vector2(x * s, y * s);
        float w = 1.6f * s;
        void L(float x0, float y0, float x1, float y1) => DrawLine(P(x0, y0), P(x1, y1), c, w, true);
        void Arc(float x, float y, float r, float a0, float a1) => DrawArc(P(x, y), r * s, Mathf.DegToRad(a0), Mathf.DegToRad(a1), 24, c, w, true);
        void Ring(float x, float y, float r) => Arc(x, y, r, 0, 360);
        void Dot(float x, float y, float r = 1.1f) => DrawCircle(P(x, y), r * s, c, true, -1, true);
        void Rect(float x, float y, float rw, float rh) => DrawRect(new Rect2(P(x, y), new Vector2(rw * s, rh * s)), c, false, w, true);
        switch (Icon)
        {
            case "dice":
                Rect(2.5f, 2.5f, 11, 11);
                Dot(5.5f, 5.5f); Dot(10.5f, 10.5f); Dot(8, 8); Dot(10.5f, 5.5f); Dot(5.5f, 10.5f);
                break;
            case "lock":
                Rect(3.5f, 7.5f, 9, 6.5f);
                Arc(8, 7, 3, 180, 360);
                Dot(8, 10.8f, 1);
                break;
            case "unlock":
                Rect(3.5f, 7.5f, 9, 6.5f);
                Arc(8, 5, 3, 180, 340);
                L(5, 5, 5, 7.5f);
                break;
            case "reset":
                Arc(8, 8.5f, 5, -200, 70);
                L(2.6f, 4, 3.3f, 7.6f); L(3.3f, 7.6f, 6.6f, 6.6f);
                break;
            case "undo":
                Arc(9, 9, 4.5f, 180, 450);
                L(4.5f, 9, 2.5f, 6.8f); L(4.5f, 9, 6.8f, 7.2f);
                break;
            case "redo":
                Arc(7, 9, 4.5f, -270, 0);
                L(11.5f, 9, 13.5f, 6.8f); L(11.5f, 9, 9.2f, 7.2f);
                break;
            case "turnL":
                Arc(8, 8, 5, 200, 520);
                L(3.3f, 6.3f, 2.4f, 2.9f); L(3.3f, 6.3f, 6.6f, 5.6f);
                break;
            case "turnR":
                Arc(8, 8, 5, -160, 160);
                L(12.7f, 6.3f, 13.6f, 2.9f); L(12.7f, 6.3f, 9.4f, 5.6f);
                break;
            case "front":
                Ring(8, 5, 2.2f);
                L(4, 14, 4.5f, 10.5f); L(12, 14, 11.5f, 10.5f); Arc(8, 11, 3.6f, 180, 360);
                break;
            case "person":
                Ring(8, 5, 2.6f);
                Arc(8, 14, 5, 180, 360);
                break;
            case "plus":
                L(8, 3, 8, 13); L(3, 8, 13, 8);
                break;
            case "close":
                L(4, 4, 12, 12); L(12, 4, 4, 12);
                break;
            case "check":
                L(3, 8.5f, 6.5f, 12); L(6.5f, 12, 13, 4.5f);
                break;
            case "copy":
                Rect(5.5f, 5.5f, 8, 8);
                L(3, 10.5f, 3, 3); L(3, 3, 10.5f, 3);
                break;
            case "trash":
                L(2.5f, 4.5f, 13.5f, 4.5f); L(6, 4.5f, 6.5f, 2.5f); L(6.5f, 2.5f, 9.5f, 2.5f); L(9.5f, 2.5f, 10, 4.5f);
                L(4, 4.5f, 5, 14); L(5, 14, 11, 14); L(11, 14, 12, 4.5f);
                break;
            case "star":
            {
                var pts = new Vector2[11];
                for (int i = 0; i < 10; i++)
                {
                    float a = Mathf.DegToRad(-90 + i * 36);
                    float r = i % 2 == 0 ? 6 : 2.6f;
                    pts[i] = P(8 + MathF.Cos(a) * r, 8.6f + MathF.Sin(a) * r);
                }
                pts[10] = pts[0];
                DrawPolyline(pts, c, w, true);
                break;
            }
            case "edit":
                L(3, 13, 4, 10); L(4, 10, 11, 3); L(11, 3, 13, 5); L(13, 5, 6, 12); L(6, 12, 3, 13);
                break;
            case "save":
                L(8, 2.5f, 8, 10); L(8, 10, 5, 7); L(8, 10, 11, 7); L(3, 11, 3, 13.5f); L(3, 13.5f, 13, 13.5f); L(13, 13.5f, 13, 11);
                break;
            case "looks":
                Rect(2.5f, 3, 4.5f, 4.5f); Rect(9, 3, 4.5f, 4.5f); Rect(2.5f, 9.5f, 4.5f, 4.5f); Rect(9, 9.5f, 4.5f, 4.5f);
                break;
            case "chevron":
                L(4, 6, 8, 10); L(8, 10, 12, 6);
                break;
            case "left":
                L(10, 3.5f, 5.5f, 8); L(5.5f, 8, 10, 12.5f);
                break;
            case "right":
                L(6, 3.5f, 10.5f, 8); L(10.5f, 8, 6, 12.5f);
                break;
            case "filter":
                L(2.5f, 4, 13.5f, 4); L(4.5f, 8, 11.5f, 8); L(6.5f, 12, 9.5f, 12);
                break;
            case "search":
                Ring(7, 7, 4); L(10, 10, 13.5f, 13.5f);
                break;
            case "sculpt":
                Arc(8, 9, 5, 200, 340); L(8, 3, 8, 8); Dot(8, 8, 1.4f);
                break;
            default:
                Dot(8, 8, 2);
                break;
        }
    }
}
