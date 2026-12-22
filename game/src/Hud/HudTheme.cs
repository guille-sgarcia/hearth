using Godot;

namespace Hearth.Hud;

/// <summary>
/// The web build's look (src/style.css) as a Godot <see cref="Theme"/>: Outfit for text, Fraunces for
/// names, the clock and titles, warm paper panels with rounded corners, ink at a few strengths and the
/// deep green for what is on. <c>res://ui/hearth.theme</c> is this, saved (HudPreview <c>--write-theme</c>);
/// the HUD loads that file and builds it here only if it is missing.
/// </summary>
public static class HudTheme
{
    public const string ThemePath = "res://ui/hearth.theme";

    // Colours from style.css.
    public static readonly Color Ink = Color.FromHtml("#2a211c");
    public static readonly Color InkDeep = Color.FromHtml("#241910");
    public static readonly Color Cream = Color.FromHtml("#f6efe4");
    public static readonly Color Green = Color.FromHtml("#1f6b45");
    public static readonly Color DutyGreen = Color.FromHtml("#2f5c49");
    public static readonly Color Low = Color.FromHtml("#c4543a");
    public static readonly Color RentRed = Color.FromHtml("#9a3d2f");
    public static readonly Color Coin = Color.FromHtml("#e2b23a");
    public static Color InkA(float a) => new(Ink, a);

    /// <summary>hud.ts NEED_ROWS tones.</summary>
    public static Color NeedTone(string id) => Color.FromHtml(id switch
    {
        "hunger" => "#3c9a62",
        "energy" => "#c4922a",
        "fun" => "#d36b8a",
        "hygiene" => "#4c86c8",
        "social" => "#c47a3a",
        "purpose" => "#6a8f3a",
        "comfort" => "#8a6a4a",
        _ => "#8a7344",
    });

    /// <summary>hud.ts moodTone.</summary>
    public static Color MoodTone(string mood) => Color.FromHtml(mood switch
    {
        "Content" => "#2f8a52",
        "Steady" => "#8a7344",
        _ => "#b5523a",
    });

    static Theme? cached;

    /// <summary>The saved theme, or a fresh build.</summary>
    public static Theme Get()
    {
        if (cached != null) return cached;
        if (ResourceLoader.Exists(ThemePath))
        {
            cached = ResourceLoader.Load<Theme>(ThemePath);
        }
        return cached ??= Build();
    }

    static FontFile? outfit, fraunces;

    static FontFile LoadFont(string path)
    {
        var font = ResourceLoader.Exists(path) ? ResourceLoader.Load<FontFile>(path) : null;
        if (font == null)
        {
            font = new FontFile();
            font.LoadDynamicFont(ProjectSettings.GlobalizePath(path));
        }
        font.Hinting = TextServer.Hinting.Light;
        font.SubpixelPositioning = TextServer.SubpixelPositioning.Auto;
        return font;
    }

    /// <summary>Outfit or Fraunces at a weight (the CSS used 380, 560 and 650).</summary>
    public static FontVariation Face(bool serif, int weight, bool tabular = false)
    {
        outfit ??= LoadFont("res://ui/fonts/Outfit.woff2");
        fraunces ??= LoadFont("res://ui/fonts/Fraunces.woff2");
        var face = new FontVariation { BaseFont = serif ? fraunces : outfit };
        var axes = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } };
        if (serif) axes[TextServerManager.GetPrimaryInterface().NameToTag("opsz")] = 18;
        face.VariationOpentype = axes;
        if (tabular) face.OpentypeFeatures = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("tnum"), 1 } };
        return face;
    }

    static StyleBoxFlat Box(Color bg, float radius, float padX = 0, float padY = 0, Color? border = null, int borderWidth = 0)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            AntiAliasing = true,
            AntiAliasingSize = 0.8f,
            CornerDetail = 10,
        };
        box.SetCornerRadiusAll((int)radius);
        box.ContentMarginLeft = box.ContentMarginRight = padX;
        box.ContentMarginTop = box.ContentMarginBottom = padY;
        if (border is { } b)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(borderWidth);
        }
        return box;
    }

    static StyleBoxFlat Shadowed(StyleBoxFlat box, float alpha, int size, int offsetY)
    {
        box.ShadowColor = new Color(28 / 255f, 22 / 255f, 18 / 255f, alpha);
        box.ShadowSize = size;
        box.ShadowOffset = new Vector2(0, offsetY);
        return box;
    }

    static StyleBoxFlat Focus(float radius)
    {
        var box = Box(Colors.Transparent, radius + 2, 0, 0, Green, 2);
        box.DrawCenter = false;
        box.SetExpandMarginAll(2);
        return box;
    }

    static void Label(Theme t, string type, FontVariation face, int size, Color color)
    {
        if (type != "Label") t.SetTypeVariation(type, "Label");
        t.SetFont("font", type, face);
        t.SetFontSize("font_size", type, size);
        t.SetColor("font_color", type, color);
    }

    /// <summary>A button kind: background for normal, hover, pressed (on) and disabled, and its text colours.</summary>
    static void ButtonKind(Theme t, string type, FontVariation face, int size, float radius, float padX, float padY,
        Color normal, Color hover, Color on, Color text, Color hoverText, Color onText, Color? border = null, Color? onBorder = null, float shadow = 0)
    {
        if (type != "Button") t.SetTypeVariation(type, "Button");
        t.SetFont("font", type, face);
        t.SetFontSize("font_size", type, size);
        StyleBoxFlat Make(Color bg, Color? edge)
        {
            var box = Box(bg, radius, padX, padY, edge, edge != null ? 1 : 0);
            if (shadow > 0) Shadowed(box, shadow, 9, 4);
            return box;
        }
        var off = Make(normal, border);
        var hov = Make(hover, border);
        var pressed = Make(on, onBorder ?? border);
        var hoverOn = Make(on.Lightened(0.08f), onBorder ?? border);
        var disabled = Make(new Color(normal, normal.A * 0.6f), border);
        t.SetStylebox("normal", type, off);
        t.SetStylebox("hover", type, hov);
        t.SetStylebox("pressed", type, pressed);
        t.SetStylebox("hover_pressed", type, hoverOn);
        t.SetStylebox("disabled", type, disabled);
        t.SetStylebox("focus", type, Focus(radius));
        t.SetColor("font_color", type, text);
        t.SetColor("font_hover_color", type, hoverText);
        t.SetColor("font_focus_color", type, text);
        t.SetColor("font_pressed_color", type, onText);
        t.SetColor("font_hover_pressed_color", type, onText);
        t.SetColor("font_disabled_color", type, new Color(text, text.A * 0.38f));
        t.SetColor("icon_normal_color", type, text);
        t.SetColor("icon_hover_color", type, hoverText);
        t.SetColor("icon_pressed_color", type, onText);
        t.SetColor("icon_hover_pressed_color", type, onText);
        t.SetColor("icon_focus_color", type, text);
        t.SetConstant("h_separation", type, 6);
    }

    static void Panel(Theme t, string type, StyleBoxFlat box)
    {
        t.SetTypeVariation(type, "PanelContainer");
        t.SetStylebox("panel", type, box);
    }

    public static Theme Build()
    {
        var t = new Theme();
        var text = Face(false, 380);
        var mid = Face(false, 560);
        var bold = Face(false, 650);
        var serif = Face(true, 560);
        var serifNum = Face(true, 560, tabular: true);
        t.DefaultFont = text;
        t.DefaultFontSize = 12;

        // ---- Labels
        Label(t, "Label", text, 12, Ink);
        Label(t, "NameLabel", serif, 17, Ink);
        Label(t, "ClockLabel", serifNum, 18, Ink);
        Label(t, "PurseLabel", serifNum, 17, Ink);
        Label(t, "PanelTitle", serif, 24, InkDeep);
        Label(t, "CardTitle", serif, 18, Ink);
        Label(t, "MetaLabel", text, 11, InkA(0.62f));
        Label(t, "FaintLabel", text, 11, InkA(0.55f));
        Label(t, "SectionLabel", bold, 11, InkA(0.7f));
        Label(t, "NoteLabel", text, 12, InkA(0.72f));
        Label(t, "BodyLabel", text, 13, Ink);
        Label(t, "MoodLabel", bold, 10, Ink);
        Label(t, "NeedName", text, 10, InkA(0.72f));
        Label(t, "RentNote", text, 11, RentRed);
        Label(t, "ToastLabel", mid, 14, InkDeep);
        Label(t, "PromptLabel", text, 13, Cream);
        Label(t, "BondName", mid, 12, Ink);
        Label(t, "BondWord", text, 10, InkA(0.55f));
        Label(t, "QueueLabel", mid, 13, Ink);
        Label(t, "QueuePlace", text, 11, InkA(0.66f));
        Label(t, "MenuHeading", bold, 12, Ink);

        // ---- Panels
        var shelf = Box(new Color(1f, 250 / 255f, 244 / 255f, 0.93f), 0, 16, 0);
        shelf.BorderWidthTop = 1;
        shelf.BorderColor = InkA(0.06f);
        Shadowed(shelf, 0.10f, 18, -2);
        Panel(t, "Shelf", shelf);
        Panel(t, "Card", Shadowed(Box(new Color(1f, 250 / 255f, 244 / 255f, 0.95f), 16, 12, 12, InkA(0.08f), 1), 0.13f, 18, 8));
        Panel(t, "MenuPanel", Shadowed(Box(new Color(250 / 255f, 246 / 255f, 240 / 255f, 0.97f), 14, 14, 12), 0.18f, 18, 8));
        Panel(t, "Sheet", Shadowed(Box(new Color(250 / 255f, 245 / 255f, 237 / 255f, 0.96f), 18, 16, 14), 0.22f, 24, 12));
        Panel(t, "ActionCard", Shadowed(Box(new Color(246 / 255f, 239 / 255f, 228 / 255f, 0.97f), 16, 8, 8), 0.22f, 20, 10));
        Panel(t, "ToastPanel", Shadowed(Box(Cream, 999, 16, 9), 0.2f, 14, 6));
        Panel(t, "PromptPanel", Box(new Color(28 / 255f, 22 / 255f, 18 / 255f, 0.74f), 999, 13, 6, new Color(Cream, 0.12f), 1));
        Panel(t, "PortraitFrame", Shadowed(Box(Color.FromHtml("#efe4d6"), 10), 0.14f, 10, 5));

        // ---- Buttons
        var clear = Colors.Transparent;
        // .journal / .glance: quiet text buttons that go green when on.
        ButtonKind(t, "Button", bold, 12, 999, 9, 5, clear, InkA(0.07f), Green, InkA(0.72f), Ink, Cream);
        // .paces: round, Fraunces numerals.
        ButtonKind(t, "PaceButton", serif, 14, 999, 0, 0, clear, InkA(0.07f), Green, InkA(0.55f), Ink, Cream);
        // Over the coin and the marks: a press opens the purse.
        ButtonKind(t, "PurseButton", text, 12, 999, 0, 0, clear, InkA(0.07f), InkA(0.12f), Ink, Ink, Ink, InkA(0.14f));
        // .home-row: small outlined pills.
        ButtonKind(t, "PillButton", text, 10, 999, 8, 2, new Color(1f, 250 / 255f, 243 / 255f, 0.75f), Color.FromHtml("#fffaf3"), Ink,
            Ink, Ink, Cream, InkA(0.18f));
        // The People and Homes menus' pills.
        ButtonKind(t, "MenuPill", text, 12, 999, 10, 4, Color.FromHtml("#fffaf3"), Colors.White, Ink, Ink, Ink, Cream, InkA(0.18f));
        // .duty buttons.
        ButtonKind(t, "DutyButton", bold, 12, 999, 10, 5, InkA(0.06f), InkA(0.11f), DutyGreen, Ink, Ink, Cream);
        ButtonKind(t, "NavButton", serif, 20, 999, 0, 0, clear, InkA(0.07f), Ink, Ink, Ink, Cream);
        // .picture buttons.
        ButtonKind(t, "SheetButton", text, 13, 999, 12, 6, new Color(1, 1, 1, 0.45f), new Color(1, 1, 1, 0.8f), Ink, InkDeep, InkDeep, Cream,
            InkA(0.12f), Ink);
        // .action-menu buttons: full-width rows.
        ButtonKind(t, "CardItem", mid, 14, 10, 8, 7, clear, InkA(0.07f), InkA(0.12f), Ink, Ink, Ink);
        t.SetConstant("align_to_largest_stylebox", "CardItem", 0);
        // .action-queue pills (the Stop pill is dark).
        ButtonKind(t, "QueuePill", mid, 13, 999, 12, 6, new Color(246 / 255f, 239 / 255f, 228 / 255f, 0.95f), Colors.White, Ink, Ink, Ink, Cream, null, null, 0.16f);
        ButtonKind(t, "QueueStop", mid, 13, 999, 12, 6, Ink, Ink.Lightened(0.12f), Ink, Cream, Cream, Cream, null, null, 0.16f);
        // Live mode: topic pills on a person's card, the queue's move-up arrow, and talk bubbles over heads.
        ButtonKind(t, "TopicPill", text, 11, 999, 8, 3, new Color(1f, 250 / 255f, 243 / 255f, 0.8f), Colors.White, Green, Ink, Ink, Cream, InkA(0.16f));
        ButtonKind(t, "QueueRaise", bold, 14, 999, 7, 2, new Color(246 / 255f, 239 / 255f, 228 / 255f, 0.85f), Colors.White, Ink, InkA(0.7f), Ink, Cream, null, null, 0.12f);
        Panel(t, "TalkBubble", Shadowed(Box(new Color(1f, 250 / 255f, 244 / 255f, 0.94f), 10, 8, 4, InkA(0.08f), 1), 0.14f, 8, 3));
        // Lines over people when something changes, alerts, and the goals panel.
        Panel(t, "PopLine", Shadowed(Box(new Color(1f, 250 / 255f, 244 / 255f, 0.96f), 10, 9, 4, InkA(0.08f), 1), 0.2f, 9, 3));
        Label(t, "PopText", bold, 13, Ink);
        Label(t, "PopNote", text, 11, InkA(0.7f));
        ButtonKind(t, "AlertPill", mid, 13, 14, 12, 8, new Color(246 / 255f, 239 / 255f, 228 / 255f, 0.97f), Colors.White, Ink, Ink, Ink, Cream, InkA(0.1f), null, 0.18f);
        ButtonKind(t, "GoalCard", text, 12, 12, 11, 9, new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0.85f), Ink, Ink, Ink, Cream, InkA(0.12f), Ink);
        Label(t, "GoalTitle", mid, 14, Ink);
        Label(t, "TalkTopic", bold, 9, InkA(0.5f));
        Label(t, "TalkLine", text, 11, Ink);
        Label(t, "TalkReaction", mid, 11, Ink);
        ButtonKind(t, "CloseButton", bold, 12, 999, 10, 5, InkA(0.06f), InkA(0.12f), Ink, Ink, Ink, Cream);

        // ---- Need bars: a rounded track; the HUD colours each fill.
        t.SetTypeVariation("NeedBar", "ProgressBar");
        t.SetStylebox("background", "NeedBar", Box(InkA(0.12f), 99));
        t.SetStylebox("fill", "NeedBar", Box(Green, 99));
        t.SetConstant("outline_size", "NeedBar", 0);
        t.SetFontSize("font_size", "NeedBar", 1);

        // ---- Tooltips, like the title attribute's.
        t.SetStylebox("panel", "TooltipPanel", Shadowed(Box(new Color(28 / 255f, 22 / 255f, 18 / 255f, 0.92f), 8, 9, 5), 0.2f, 8, 3));
        t.SetColor("font_color", "TooltipLabel", Cream);
        t.SetFont("font", "TooltipLabel", text);
        t.SetFontSize("font_size", "TooltipLabel", 12);

        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = InkA(0.08f), Thickness = 1 });
        t.SetConstant("separation", "HSeparator", 12);
        t.SetStylebox("panel", "ScrollContainer", new StyleBoxEmpty());
        return t;
    }
}
