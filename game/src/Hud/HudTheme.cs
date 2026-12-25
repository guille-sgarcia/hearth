using Godot;

namespace Hearth.Hud;

/// <summary>
/// The interface's look as a Godot <see cref="Theme"/>. Two grounds: clear paper for anything opened over the
/// street, and an evening strip (<see cref="Night"/>) for the shelf, where lamp amber marks what is on.
/// Outfit for text, Bricolage Grotesque for names, the clock and titles. <c>res://ui/hearth.theme</c> is
/// this, saved (HudPreview <c>--write-theme</c>); the HUD loads that file and builds it here only if it is missing.
/// </summary>
public static class HudTheme
{
    public const string ThemePath = "res://ui/hearth.theme";

    public static readonly Color Ink = Color.FromHtml("#1d2a31");
    public static readonly Color InkDeep = Color.FromHtml("#13202a");
    public static readonly Color Cream = Color.FromHtml("#fbf8f1");
    public static readonly Color Paper = Color.FromHtml("#fdfcf8");
    public static readonly Color Green = Color.FromHtml("#17795e");
    public static readonly Color DutyGreen = Color.FromHtml("#1c6b55");
    public static readonly Color Low = Color.FromHtml("#d9533a");
    public static readonly Color RentRed = Color.FromHtml("#b23a2a");
    public static readonly Color Coin = Color.FromHtml("#f2b63c");
    /// <summary>The shelf's ground, a step up from it, and the lamp light on it.</summary>
    public static readonly Color Dusk = Color.FromHtml("#1b2b35"), DuskUp = Color.FromHtml("#2b404d"), Lamp = Color.FromHtml("#f9bc52");
    public static Color CreamA(float a) => new(Cream, a);
    /// <summary>A tone made to read on the shelf.</summary>
    public static Color OnDusk(Color tone) => tone.Lerp(Colors.White, 0.38f);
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

    static FontFile? outfit, bricolage;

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

    /// <summary>Outfit, or Bricolage Grotesque for titles, at a weight.</summary>
    public static FontVariation Face(bool serif, int weight, bool tabular = false)
    {
        outfit ??= LoadFont("res://ui/fonts/Outfit.woff2");
        bricolage ??= LoadFont("res://ui/fonts/Bricolage.woff2");
        var face = new FontVariation { BaseFont = serif ? bricolage : outfit };
        var axes = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } };
        face.VariationOpentype = axes;
        if (tabular) face.OpentypeFeatures = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("tnum"), 1 } };
        return face;
    }

    internal static StyleBoxFlat Box(Color bg, float radius, float padX = 0, float padY = 0, Color? border = null, int borderWidth = 0)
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

    internal static StyleBoxFlat Shadowed(StyleBoxFlat box, float alpha, int size, int offsetY)
    {
        box.ShadowColor = new Color(14 / 255f, 24 / 255f, 32 / 255f, alpha);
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
        t.SetColor("icon_disabled_color", type, new Color(text, text.A * 0.38f));
        t.SetConstant("h_separation", type, 6);
        t.SetConstant("icon_max_width", type, size + 4);
    }

    static void Panel(Theme t, string type, StyleBoxFlat box)
    {
        t.SetTypeVariation(type, "PanelContainer");
        t.SetStylebox("panel", type, box);
    }

    public static Theme Build()
    {
        var t = new Theme();
        var text = Face(false, 400);
        var mid = Face(false, 540);
        var bold = Face(false, 640);
        var title = Face(true, 700);
        t.DefaultFont = text;
        t.DefaultFontSize = 13;

        // ---- Labels
        Label(t, "Label", text, 13, Ink);
        Label(t, "PanelTitle", title, 23, InkDeep);
        Label(t, "GameTitle", title, 54, InkDeep);
        Label(t, "PauseTitle", title, 32, InkDeep);
        Label(t, "CardTitle", title, 18, InkDeep);
        Label(t, "MetaLabel", text, 12, InkA(0.7f));
        Label(t, "FaintLabel", text, 12, InkA(0.62f));
        Label(t, "SectionLabel", bold, 12, InkA(0.72f));
        Label(t, "NoteLabel", text, 12, InkA(0.78f));
        Label(t, "BodyLabel", text, 13, Ink);
        Label(t, "ToastLabel", mid, 14, Cream);
        Label(t, "PromptLabel", mid, 13, Cream);
        Label(t, "QueueLabel", mid, 13, Ink);
        Label(t, "QueuePlace", text, 11, InkA(0.7f));
        Label(t, "MenuHeading", title, 14, InkDeep);
        ShelfLabels(t, Ink, 0.72f);

        // ---- Panels
        var edge = InkA(0.1f);
        Panel(t, "Shelf", Shadowed(Box(Dusk, 0, 16, 0), 0.35f, 18, -2));
        Panel(t, "Card", Shadowed(Box(new Color(Paper, 0.97f), 14, 14, 12, edge, 1), 0.2f, 16, 6));
        // A card lying on a sheet: an edge and no shadow, which a scroller would cut into a grey band.
        Panel(t, "FlatCard", Box(InkA(0.025f), 12, 12, 11, edge, 1));
        Panel(t, "MenuPanel", Shadowed(Box(new Color(Paper, 0.985f), 14, 12, 12, edge, 1), 0.26f, 20, 8));
        Panel(t, "Sheet", Shadowed(Box(new Color(Paper, 0.985f), 16, 18, 16, edge, 1), 0.32f, 28, 12));
        Panel(t, "ActionCard", Shadowed(Box(new Color(Paper, 0.985f), 14, 8, 8, edge, 1), 0.32f, 22, 9));
        Panel(t, "ToastPanel", Shadowed(Box(new Color(Dusk, 0.97f), 10, 16, 7), 0.3f, 16, 6));
        Panel(t, "PromptPanel", Box(new Color(Dusk, 0.88f), 8, 13, 6));
        // An arched window, like the ones on the lane: the picture is cut to it and the ring is the mood.
        Panel(t, "PortraitFrame", Arch(Color.FromHtml("#dfe6e4"), null));
        Panel(t, "IconTile", Box(InkA(0.07f), 8, 6, 6));

        // ---- Buttons
        var clear = Colors.Transparent;
        var wash = InkA(0.06f);
        var washed = InkA(0.11f);
        ButtonKind(t, "Button", mid, 13, 8, 10, 6, clear, wash, Green, Ink, InkDeep, Cream);
        // The one thing a panel is for.
        ButtonKind(t, "PrimaryButton", bold, 13, 8, 14, 7, Green, Green.Lightened(0.1f), Green.Darkened(0.15f), Cream, Cream, Cream);
        ButtonKind(t, "ShelfTile", mid, 11, 8, 6, 5, clear, wash, Green, Ink, InkDeep, Cream);
        ButtonKind(t, "PaceButton", bold, 14, 6, 0, 0, clear, wash, Green, InkA(0.7f), Ink, Cream);
        ButtonKind(t, "PurseButton", text, 12, 6, 0, 0, clear, wash, washed, Ink, Ink, Ink);
        ButtonKind(t, "PillButton", mid, 11, 6, 8, 3, clear, wash, Green, Ink, InkDeep, Cream, InkA(0.24f), Green);
        ButtonKind(t, "MenuPill", mid, 12, 8, 10, 5, wash, washed, Green, Ink, InkDeep, Cream);
        ButtonKind(t, "DutyButton", mid, 13, 8, 10, 6, wash, washed, Green, Ink, InkDeep, Cream);
        ButtonKind(t, "NavButton", mid, 13, 7, 4, 4, clear, washed, washed, InkA(0.72f), InkDeep, InkDeep);
        ButtonKind(t, "SheetButton", mid, 13, 8, 12, 6, wash, washed, Green, Ink, InkDeep, Cream);
        ButtonKind(t, "CardItem", mid, 14, 8, 8, 6, clear, new Color(Lamp, 0.3f), new Color(Lamp, 0.5f), Ink, InkDeep, InkDeep);
        t.SetConstant("align_to_largest_stylebox", "CardItem", 0);
        t.SetConstant("h_separation", "CardItem", 10);
        ButtonKind(t, "QueuePill", mid, 13, 10, 10, 6, new Color(Paper, 0.97f), Colors.White, Paper, Ink, InkDeep, Ink, edge, null, 0.2f);
        ButtonKind(t, "QueueStop", mid, 13, 10, 10, 6, Lamp, Lamp.Lightened(0.18f), Lamp.Darkened(0.1f), InkDeep, InkDeep, InkDeep, null, null, 0.26f);
        ButtonKind(t, "TopicPill", mid, 12, 7, 8, 4, wash, new Color(Lamp, 0.35f), Green, Ink, InkDeep, Cream);
        ButtonKind(t, "QueueRaise", mid, 11, 8, 4, 5, new Color(Paper, 0.9f), Colors.White, Paper, InkA(0.7f), InkDeep, Ink, edge);
        Panel(t, "TalkBubble", Shadowed(Box(new Color(Paper, 0.97f), 10, 10, 6, edge, 1), 0.2f, 9, 3));
        Panel(t, "PopLine", Shadowed(Box(new Color(Paper, 0.98f), 10, 10, 5, edge, 1), 0.26f, 10, 3));
        Label(t, "PopText", bold, 13, Ink);
        Label(t, "PopNote", text, 11, InkA(0.74f));
        ButtonKind(t, "AlertPill", mid, 13, 10, 10, 8, new Color(Paper, 0.98f), Colors.White, Paper, Ink, InkDeep, Ink, edge, null, 0.22f);
        ButtonKind(t, "GoalCard", text, 12, 10, 11, 9, wash, new Color(Lamp, 0.26f), new Color(Green, 0.16f), Ink, Ink, InkDeep, null, Green);
        Label(t, "GoalTitle", bold, 14, InkDeep);
        Label(t, "TalkTopic", bold, 11, Green);
        Label(t, "TalkLine", text, 12, Ink);
        Label(t, "TalkReaction", mid, 12, Ink);
        ButtonKind(t, "CloseButton", mid, 13, 8, 7, 7, wash, washed, washed, Ink, InkDeep, InkDeep);

        Bar(t, InkA(0.13f));

        // ---- Sliders and scrollbars
        var track = Box(InkA(0.14f), 99);
        track.ContentMarginTop = track.ContentMarginBottom = 2;
        t.SetStylebox("slider", "HSlider", track);
        var run = Box(Green, 99);
        run.ContentMarginTop = run.ContentMarginBottom = 2;
        t.SetStylebox("grabber_area", "HSlider", run);
        t.SetStylebox("grabber_area_highlight", "HSlider", run);
        var knob = ResourceLoader.Load<Texture2D>("res://ui/icons/knob.svg");
        foreach (var name in new[] { "grabber", "grabber_highlight", "grabber_disabled" }) t.SetIcon(name, "HSlider", knob);

        // ---- Text boxes
        t.SetStylebox("normal", "LineEdit", Box(Colors.White, 8, 10, 6, InkA(0.24f), 1));
        t.SetStylebox("read_only", "LineEdit", Box(InkA(0.05f), 8, 10, 6, InkA(0.12f), 1));
        var typing = Box(Colors.Transparent, 8, 10, 6, Green, 2);
        typing.DrawCenter = false;
        t.SetStylebox("focus", "LineEdit", typing);
        t.SetFont("font", "LineEdit", text);
        t.SetFontSize("font_size", "LineEdit", 14);
        t.SetColor("font_color", "LineEdit", Ink);
        t.SetColor("font_selected_color", "LineEdit", InkDeep);
        t.SetColor("font_placeholder_color", "LineEdit", InkA(0.55f));
        t.SetColor("font_uneditable_color", "LineEdit", InkA(0.6f));
        t.SetColor("caret_color", "LineEdit", Green);
        t.SetColor("selection_color", "LineEdit", new Color(Lamp, 0.55f));
        foreach (var (name, tone) in new[] { ("scroll", 0f), ("scroll_focus", 0f), ("grabber", 0.2f), ("grabber_highlight", 0.34f), ("grabber_pressed", 0.44f) })
        {
            var part = Box(InkA(tone), 99);
            part.ContentMarginLeft = part.ContentMarginRight = 3;
            t.SetStylebox(name, "VScrollBar", part);
        }

        // ---- Tooltips
        t.SetStylebox("panel", "TooltipPanel", Shadowed(Box(new Color(Dusk, 0.97f), 7, 10, 6), 0.26f, 8, 3));
        t.SetColor("font_color", "TooltipLabel", Cream);
        t.SetFont("font", "TooltipLabel", text);
        t.SetFontSize("font_size", "TooltipLabel", 12);

        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = InkA(0.1f), Thickness = 1 });
        t.SetConstant("separation", "HSeparator", 12);
        t.SetStylebox("panel", "ScrollContainer", new StyleBoxEmpty());
        return t;
    }

    /// <summary>What stands on the shelf: names, the clock, needs and bonds.</summary>
    static void ShelfLabels(Theme t, Color ink, float quiet)
    {
        var text = Face(false, 400);
        var mid = Face(false, 540);
        var faint = new Color(ink, quiet);
        Label(t, "NameLabel", Face(true, 700), 17, ink);
        Label(t, "ClockLabel", Face(true, 700, tabular: true), 23, ink);
        Label(t, "PurseLabel", Face(true, 650, tabular: true), 16, ink);
        Label(t, "MoodLabel", Face(false, 640), 11, InkDeep);
        Label(t, "NeedName", mid, 11, faint);
        Label(t, "RentNote", mid, 11, RentRed);
        Label(t, "BondName", mid, 12, ink);
        Label(t, "BondWord", text, 11, faint);
    }

    /// <summary>Bars: a rounded track; the HUD colours each fill.</summary>
    static void Bar(Theme t, Color track)
    {
        t.SetTypeVariation("NeedBar", "ProgressBar");
        t.SetStylebox("background", "NeedBar", Box(track, 99));
        t.SetStylebox("fill", "NeedBar", Box(Green, 99));
        t.SetConstant("outline_size", "NeedBar", 0);
        t.SetFontSize("font_size", "NeedBar", 1);
    }

    static Theme? night;

    /// <summary>The same parts on the shelf's dark ground, with lamp amber for what is on. Set on the shelf, over the main theme.</summary>
    public static Theme Night()
    {
        if (night != null) return night;
        var t = new Theme();
        var mid = Face(false, 540);
        ShelfLabels(t, Cream, 0.78f);
        Label(t, "RentNote", mid, 11, OnDusk(Low));
        Label(t, "MetaLabel", Face(false, 400), 11, CreamA(0.76f));
        Label(t, "FaintLabel", Face(false, 400), 11, CreamA(0.72f));
        var clear = Colors.Transparent;
        ButtonKind(t, "ShelfTile", mid, 11, 8, 6, 5, clear, DuskUp, Lamp, CreamA(0.88f), Cream, InkDeep);
        ButtonKind(t, "PaceButton", mid, 14, 6, 0, 0, clear, DuskUp, Lamp, CreamA(0.76f), Cream, InkDeep);
        ButtonKind(t, "PurseButton", mid, 12, 6, 0, 0, clear, new Color(Lamp, 0.16f), new Color(Lamp, 0.24f), Cream, Cream, Cream);
        ButtonKind(t, "PillButton", mid, 11, 6, 8, 2, DuskUp, DuskUp.Lightened(0.12f), Lamp, Cream, Cream, InkDeep);
        Panel(t, "PaceStrip", Box(new Color(0, 0, 0, 0.22f), 8, 3, 3));
        Bar(t, CreamA(0.17f));
        foreach (var kind in new[] { "ShelfTile", "PaceButton", "PurseButton", "PillButton" })
        {
            var ring = Focus(7);
            ring.BorderColor = Lamp;
            t.SetStylebox("focus", kind, ring);
        }
        return night = t;
    }

    /// <summary>The portrait's window: round-headed, square-footed. With a ring colour, only the ring.</summary>
    public static StyleBoxFlat Arch(Color ground, Color? ring)
    {
        var box = Box(ground, 34, 0, 0, ring, 3);
        box.CornerRadiusBottomLeft = box.CornerRadiusBottomRight = 9;
        box.CornerDetail = 14;
        if (ring != null) box.DrawCenter = false;
        return box;
    }
}
