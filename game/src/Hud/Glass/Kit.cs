using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Menu;

namespace Hearth.Hud.Glass;

/// <summary>
/// The interface's colours, words, icons and scale (docs/swarm/hud/KIT.md). Every part draws from here, so nothing else writes a
/// hex value or a font size. What glass looks like is in <see cref="Glaze"/>, how it is drawn in <see cref="Pane"/>.
/// </summary>
public static class Kit
{
    // ---- Colours. Never the only sign of anything: a word or an icon goes with each.
    static Color Hex(string hex) => Color.FromHtml(hex);
    /// <summary>Words, icons, and second words. All of them pass 4.5 to 1 on glass.</summary>
    public static readonly Color Ink = Hex("#17324d"), IconInk = Hex("#1f4a73"), Soft = Hex("#35506a");
    /// <summary>Words on a heading, icons on what is on; and nowhere else.</summary>
    public static readonly Color White = Hex("#ffffff");

    /// <summary>What a pill or a button can be made of (<see cref="GlazeOf"/>): plain glass; green for the main answer and what is chosen; orange for what is low or wrong.</summary>
    public static readonly Color Clear = Hex("#f4f9fe"), Green = Hex("#86dc68"), Low = Hex("#ffa84a");
    /// <summary>The dot of something new.</summary>
    public static readonly Color News = Hex("#f8971d");
    /// <summary>Danger and anger, and nothing else.</summary>
    public static readonly Color Red = Hex("#c5352c");
    /// <summary>Words in green (what fits, a gain), in orange (short of, low) and in red, on glass.</summary>
    public static readonly Color Plus = Hex("#1b5a23"), LowInk = Hex("#96460a"), Bad = Hex("#a52a22");
    /// <summary>What lowers a mood; sadness.</summary>
    public static readonly Color Minus = Hex("#3465a4");
    public static readonly Color Off = Hex("#dbe6ef"), OffInk = Hex(KitRules.OFF_INK);
    /// <summary>A line across a panel; the paper of a row or a field on it.</summary>
    public static readonly Color Line = new(Hex("#17324d"), 0.18f), Paper = new(Hex("#ffffff"), 0.82f);
    /// <summary>The ring round what the keyboard is on.</summary>
    public static readonly Color Focus = Hex("#1667d9");

    /// <summary>The words' colour on this ground: white on green (with <see cref="Lit"/>), else ink.</summary>
    public static Color On(Color ground) => ground == Green ? White : Ink;

    /// <summary>The glass of a pill or a button of this colour.</summary>
    public static Glaze GlazeOf(Color ground) => ground == Green ? Glaze.Answer : ground == Low ? Glaze.Warn : ground == Off ? Glaze.Off : Glaze.Button;

    /// <summary>People have no colour of their own in the interface: their things are plain glass, and their face says who it is.</summary>
    public static Color Wool(string? name) => Clear;

    /// <summary>The two colours of an emotion's ground (<c>Moods.EMOTIONS</c>): behind the portrait, on the small tiles. The word always stands beside it.</summary>
    public static (Color Top, Color Foot) Feeling(string emotion) => emotion switch
    {
        "sad" or "lonely" => (Hex("#a5c9f2"), Hex("#5b8fd3")),
        "angry" => (Hex("#f7a598"), Hex("#de6253")),
        "hungry" or "restless" or "tense" or "uneasy" => (Hex("#ffcf87"), Hex("#ea8a2c")),
        "flirty" => (Hex("#f8b2d1"), Hex("#db6a9f")),
        "tired" or "bored" or "grubby" => (Hex("#bccad8"), Hex("#7a91a8")),
        _ => GoodGround,
    };
    static readonly (Color Top, Color Foot) GoodGround = (Hex("#a9ec86"), Hex("#54b94b"));
    /// <summary>Its ground is the green one.</summary>
    public static bool Good(string emotion) => Feeling(emotion) == GoodGround;

    // ---- Scale: one HUD unit is a pixel at 1080 high, and never less than 0.84 of one.
    public const float Least = 0.84f;

    /// <summary>The HUD's scale in a window of this size: the player's own choice, or by the window's height.</summary>
    public static float ScaleFor(Vector2 window)
    {
        var scale = Mathf.Max(window.Y / 1080f, Least);
        // (The player's choices are against the old measure, 1 at 900 high.)
        if (Prefs.Now.Interface > 0) scale = Mathf.Max(Least, (float)Prefs.Now.Interface * Least);
        // (The person, the clock and the row of panels want 1440 across.)
        return Mathf.Min(scale, Mathf.Max(0.6f, window.X / 1440f));
    }

    /// <summary>Under this the narrow rules hold (design section 11).</summary>
    public static bool Narrow(Vector2 units) => units.X < 1700 || units.Y < 1000;

    // ---- Words: Outfit only, never under 18.
    static FontFile? face;
    static float crisp = 1;
    static readonly Dictionary<(int, bool, int), FontVariation> faces = new();
    static readonly Dictionary<string, int> sizes = new();
    static Theme? theme;
    static double sized = 1;

    /// <summary>The HUD is drawn this many times its units: letters are cut at that size, or a scaled layer would blur them.</summary>
    internal static void Sharpen(float scale)
    {
        crisp = scale;
        if (face != null) face.Oversampling = scale;
    }

    /// <summary>
    /// The weight that is drawn: four of them do for all that are asked for. A weight apart by twenty is not to be told from its neighbour,
    /// and each has every letter cut again in every size.
    /// </summary>
    static int Drawn(int weight) => weight < 600 ? 560 : weight < 650 ? 620 : weight < 710 ? 680 : 750;

    static Font Font(int weight, bool figures, int spacing)
    {
        weight = Drawn(weight);
        if (faces.TryGetValue((weight, figures, spacing), out var had)) return had;
        if (face == null)
        {
            // (A copy of its own: the parts still to be replaced draw theirs at another scale.)
            face = (FontFile)ResourceLoader.Load<FontFile>("res://ui/fonts/Outfit.woff2").Duplicate();
            face.Hinting = TextServer.Hinting.None;
            face.SubpixelPositioning = TextServer.SubpixelPositioning.OneHalf;
            face.Oversampling = crisp;
        }
        // (The sizes were set for a heavier face; Outfit says the same at sixty less.)
        var server = TextServerManager.GetPrimaryInterface();
        var made = new FontVariation { BaseFont = face, SpacingGlyph = spacing, VariationOpentype = new Godot.Collections.Dictionary { { server.NameToTag("wght"), Math.Max(400, weight - 60) } } };
        if (figures) made.OpentypeFeatures = new Godot.Collections.Dictionary { { server.NameToTag("tnum"), 1 } };
        return faces[(weight, figures, spacing)] = made;
    }

    /// <summary>The kit's theme: what fields, scrollbars and plain words look like. Set it on the root of anything built from the kit.</summary>
    public static Theme Theme()
    {
        if (theme == null)
        {
            theme = new Theme { DefaultFont = Font(560, false, 0), DefaultFontSize = 19 };
            theme.SetColor("font_color", "Label", Ink);
            Fields.Dress(theme);
            // (Every style before anything hangs in the theme: a style added to one in use has the whole HUD measured again.)
            foreach (var (size, weight, figures) in Styles) Style(size, weight, figures);
            dressed = true;
        }
        if (sized != Prefs.Now.TextSize)
        {
            sized = Prefs.Now.TextSize;
            theme.DefaultFontSize = Sized(19);
            foreach (var (variation, size) in sizes) theme.SetFontSize("font_size", variation, Sized(size));
        }
        return theme;
    }

    static int Sized(int size) => (int)Math.Round(size * Prefs.Now.TextSize);

    /// <summary>
    /// The sizes and weights the HUD is written in. Add yours here: one that is not in the list still works, but the first use of it
    /// costs a hitch (a debug build says so), and its letters are not cut ahead (<see cref="Warm"/>).
    /// </summary>
    internal static readonly (int Size, int Weight, bool Figures)[] Styles =
    [
        (20, 640, false), (20, 720, false), (20, 730, false), (20, 620, false), (18, 540, false), (18, 700, false), (18, 660, false), (18, 600, false), (18, 600, true), (18, 560, true), (18, 620, false), (18, 640, false),
        (19, 560, false), (19, 600, false), (19, 640, false), (19, 620, false), (19, 680, false), (19, 720, false), (24, 750, false), (28, 760, true), (21, 740, true), (21, 780, true),
        (18, 560, false), (18, 580, false), (20, 600, false), (20, 680, false), (20, 700, false), (20, 740, false), (21, 720, false), (21, 740, false), (22, 700, false), (22, 720, false), (22, 740, false),
        (23, 740, false), (24, 740, false), (24, 720, false), (25, 760, false), (26, 760, false), (27, 760, false), (34, 760, false), (23, 660, false), (25, 720, true), (21, 640, false), (21, 700, false), (21, 600, false), (20, 660, false), (19, 700, false), (19, 660, false), (19, 540, false), (22, 760, true), (22, 760, false), (21, 760, true), (20, 760, true), (19, 720, true), (18, 760, true), (18, 700, true), (18, 680, true), (18, 640, true), (19, 680, true), (21, 660, false), (22, 740, false), (23, 720, true), (23, 710, false), (23, 760, false), (18, 620, false), (38, 780, false), (42, 780, false), (24, 780, false), (30, 760, false), (19, 560, true), (19, 700, true), (18, 540, true), (18, 720, true), (18, 680, false), (18, 660, true), (19, 580, false), (20, 700, true),
    ];

    /// <summary>The styles that are cut apart from each other, the commonest first.</summary>
    internal static readonly (int Size, int Weight, bool Figures)[] Cuts = [.. Styles.Select((s) => (s.Size, Drawn(s.Weight), s.Figures)).Distinct()];

    internal static Font FontOf(int size, int weight, bool figures) => Font(weight, figures, size >= 38 ? -1 : 0);
    internal static int SizeOf(int size) => Sized(size);

    static bool dressed;

    /// <summary>The theme's name for words of a size and weight.</summary>
    internal static string Style(int size, int weight, bool figures = false)
    {
        var name = $"Kit{size}w{weight}{(figures ? "n" : "")}";
        // (The theme first: it brings every style of the list, else the very first word would pass for one that is not in it.)
        if (theme == null) Theme();
        if (sizes.TryAdd(name, size))
        {
            var t = Theme();
            if (dressed && OS.IsDebugBuild()) GD.Print($"Kit: words of {size}/{weight}{(figures ? " in figures" : "")} are not in Kit.Styles");
            t.SetTypeVariation(name, "Label");
            t.SetFont("font", name, Font(weight, figures, size >= 38 ? -1 : 0));
            t.SetFontSize("font_size", name, Sized(size));
        }
        return name;
    }

    /// <summary>
    /// Words. Sizes: 42/780 a day, 38/780 a deed, 27 to 34/760 headings, 28/760 the clock, 24/750 a name, 21 to 24/720 a
    /// section, 20/640 a label, 19/560 body, 18/540 to 660 small. <paramref name="most"/>: no wider, "…" and the whole of it in
    /// the tooltip; <paramref name="wrap"/>: as wide as that, on as many lines as it needs.
    /// </summary>
    public static Label Words(string text, int size = 19, int weight = 560, Color? colour = null, bool figures = false, float most = 0, bool wrap = false, int spacing = 0)
    {
        var label = new Label { Text = text, ThemeTypeVariation = Style(size, weight, figures), MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        if (spacing != 0) label.AddThemeFontOverride("font", Font(weight, figures, spacing));
        if (colour is { } c) label.AddThemeColorOverride("font_color", c);
        if (wrap)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(most, 0);
            label.AddThemeConstantOverride("line_spacing", 0);
        }
        else if (most > 0) Trim(label, most);
        return label;
    }

    /// <summary>White words on green. The dark green line round the letters carries the contrast (7 to 1 against white at 1080 high, 4.7 at 720), the green itself does not.</summary>
    public static void Lit(Label label, bool on)
    {
        if (!on)
        {
            foreach (var colour in new[] { "font_outline_color", "font_shadow_color" }) label.RemoveThemeColorOverride(colour);
            foreach (var by in new[] { "outline_size", "shadow_offset_y", "shadow_offset_x", "shadow_outline_size" }) label.RemoveThemeConstantOverride(by);
            return;
        }
        label.AddThemeColorOverride("font_color", White);
        label.AddThemeColorOverride("font_outline_color", new Color(Hex("#145a1e"), 0.97f));
        label.AddThemeConstantOverride("outline_size", 5);
        label.AddThemeColorOverride("font_shadow_color", new Color(Hex("#0f4a18"), 0.3f));
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.AddThemeConstantOverride("shadow_outline_size", 12);
    }

    /// <summary>A white icon on green: the same dark line round it as round the words.</summary>
    public static void Lit(TextureRect icon, bool on)
    {
        var edge = icon.GetNodeOrNull<Control>("Edge");
        if (edge != null) { edge.Visible = on; return; }
        if (!on) return;
        edge = new Control { Name = "Edge", ShowBehindParent = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        icon.AddChild(edge);
        icon.Draw += edge.QueueRedraw;
        edge.Draw += () =>
        {
            if (icon.Texture is not { } picture) return;
            var side = Mathf.Min(icon.Size.X, icon.Size.Y);
            var at = new Rect2((icon.Size - Vector2.One * side) / 2, new Vector2(icon.FlipH ? -side : side, icon.FlipV ? -side : side));
            var tone = new Color(Hex("#145a1e"), 0.45f);
            for (var i = 0; i < 8; i++) edge.DrawTextureRect(picture, at with { Position = at.Position + Vector2.FromAngle(i * Mathf.Pi / 4) * 1.8f }, false, tone);
        };
    }

    /// <summary>White words on the bare picture, with a dark edge and a shadow that carry them over snow as well: a name over a ring.</summary>
    public static Label Over(string text, int size = 20, int weight = 640, float most = 0)
    {
        var label = Words(text, size, weight, White, most: most);
        label.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.08f, 0.14f, 0.5f));
        label.AddThemeConstantOverride("outline_size", size > 26 ? 4 : 5);
        label.AddThemeColorOverride("font_shadow_color", new Color(0.02f, 0.05f, 0.1f, 0.5f));
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        label.AddThemeConstantOverride("shadow_outline_size", size > 26 ? 14 : 10);
        return label;
    }

    /// <summary>One line no wider than this: its own width, or cut with "…" and the whole of it in the tooltip. Call again after a new text.</summary>
    public static void Trim(Label label, float most)
    {
        var full = WidthOf(label);
        var cut = full > most;
        label.TextOverrunBehavior = cut ? TextServer.OverrunBehavior.TrimEllipsis : TextServer.OverrunBehavior.NoTrimming;
        label.CustomMinimumSize = cut ? new Vector2(most, 0) : Vector2.Zero;
        label.TooltipText = cut ? label.Text : "";
        label.MouseFilter = cut ? Control.MouseFilterEnum.Pass : Control.MouseFilterEnum.Ignore;
    }

    internal static float WidthOf(Label label)
    {
        var t = Theme();
        var style = label.ThemeTypeVariation;
        // (Letters set apart are a font of the label's own.)
        var font = label.HasThemeFontOverride("font") ? label.GetThemeFont("font") : t.GetFont("font", style);
        return font.GetStringSize(label.Text, HorizontalAlignment.Left, -1, t.GetFontSize("font_size", style)).X;
    }

    // ---- Pictures
    static readonly Dictionary<string, Texture2D> pictures = new();

    /// <summary>A picture of the kit: "hoop/hoop" is game/ui/kit/hoop/hoop.png.</summary>
    public static Texture2D Picture(string name)
    {
        if (!pictures.TryGetValue(name, out var had)) pictures[name] = had = ResourceLoader.Load<Texture2D>($"res://ui/kit/{name}.png");
        return had;
    }

    /// <summary>Loaded ahead of its first use (<see cref="Warm"/>).</summary>
    internal static void Hold(string name, Texture2D picture) => pictures.TryAdd(name, picture);
    internal static bool Holds(string name) => pictures.ContainsKey(name);

    // ---- Motion (design section 14). On real time, never the game's pace.
    public static bool Still => Prefs.Now.ReducedMotion;

    static readonly StringName MotionMeta = "kit_motion";

    /// <summary>Starts a change of a part's own look over; the one before it is dropped.</summary>
    internal static Tween Move(Control on)
    {
        if (on.HasMeta(MotionMeta)) (on.GetMeta(MotionMeta).As<Tween>())?.Kill();
        var tween = on.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.SetIgnoreTimeScale();
        on.SetMeta(MotionMeta, tween);
        return tween;
    }

    /// <summary>
    /// This part stands in a corner's block ("left", "right"): the hints of all in the block come above the whole of it, on a thread
    /// to what they speak of, so they cover none of it.
    /// </summary>
    public static void Block(Control part, string side) => part.AddToGroup(BlockOf + side);
    internal const string BlockOf = "hint_block_";
    /// <summary>The group of what stands over a block and may be read at the same time: hints go beside it.</summary>
    internal const string KeepOff = "hint_keep_off";

    /// <summary>Away at once, while nobody sees it: the next <see cref="Show"/> begins from there.</summary>
    public static void Gone(Control part)
    {
        Show(part, false);
        part.Visible = false;
    }

    /// <summary>
    /// Brings a part in (160 ms: it fades and comes <paramref name="from"/> its place) or takes it out (120 ms, then hidden). Its
    /// position is never touched, so it can be laid out meanwhile. <paramref name="delay"/> is for one of a row (24 ms apart).
    /// A panel that a button opened grows out of that button, and goes back into it.
    /// </summary>
    public static void Show(Control part, bool on, Vector2? from = null, float time = 0, float delay = 0)
    {
        if (part.HasMeta(ShownMeta) ? part.GetMeta(ShownMeta).AsBool() == on : part.Visible == on && part.Modulate.A is 0 or 1) return;
        part.SetMeta(ShownMeta, on);
        // On its way out it takes no clicks: they are for what stands under it.
        part.MouseBehaviorRecursive = on || !part.IsInsideTree() ? Control.MouseBehaviorRecursiveEnum.Inherited : Control.MouseBehaviorRecursiveEnum.Disabled;
        if (!part.IsInsideTree())
        {
            part.Visible = on;
            part.Modulate = new Color(1, 1, 1, on ? 1 : 0);
            return;
        }
        var away = Still ? Vector2.Zero : from ?? new Vector2(0, 12);
        part.OffsetTransformEnabled = true;
        part.OffsetTransformVisualOnly = true;
        if (on && !part.Visible)
        {
            part.Visible = true;
            part.Modulate = new Color(1, 1, 1, 0);
            part.OffsetTransformPosition = away;
        }
        var over = Still ? 0.1f : time > 0 ? time : on ? 0.16f : 0.12f;
        var tween = Move(part);
        if (part is GlassPanel && !Still && Grows(part, on))
        {
            away = Vector2.Zero;
            part.OffsetTransformPosition = away;
            if (on) part.OffsetTransformScale = Vector2.One * 0.9f;
            tween.TweenProperty(part, "offset_transform_scale", Vector2.One * (on ? 1 : 0.94f), on ? 0.2f : over).SetTrans(on ? Tween.TransitionType.Back : Tween.TransitionType.Cubic);
        }
        tween.TweenProperty(part, "modulate:a", on ? 1f : 0f, over).SetDelay(delay);
        if (!Still) tween.TweenProperty(part, "offset_transform_position", on ? Vector2.Zero : away, over).SetDelay(delay);
        if (!on) tween.Chain().TweenCallback(Callable.From(() =>
        {
            part.Visible = false;
            part.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Inherited;
        }));
    }

    // Where the button that was pressed last stands on the screen, and when that was.
    static Vector2 pressed;
    static ulong pressedAt;
    static readonly StringName GrownMeta = "kit_grown";
    internal static void Pressed(Control button) => (pressed, pressedAt) = (button.GetGlobalTransform() * (button.Size / 2), Time.GetTicksMsec());

    /// <summary>Whether a button opened it, just now; the place it grows from is then that button's.</summary>
    static bool Grows(Control part, bool on)
    {
        if (!on) return part.HasMeta(GrownMeta);
        part.OffsetTransformScale = Vector2.One;
        part.RemoveMeta(GrownMeta);
        if (pressedAt == 0 || Time.GetTicksMsec() - pressedAt > 300) return false;
        part.SetMeta(GrownMeta, true);
        part.OffsetTransformPivotRatio = Vector2.Zero;
        void Pin() { if (GodotObject.IsInstanceValid(part) && part.IsInsideTree()) part.OffsetTransformPivot = part.GetGlobalTransform().AffineInverse() * pressed; }
        Pin();
        // (It is often laid out only after it was opened.)
        Callable.From(Pin).CallDeferred();
        return true;
    }

    static readonly StringName ShownMeta = "kit_shown";

    /// <summary>It is on show, or on its way in.</summary>
    public static bool Shown(Control part) => part.HasMeta(ShownMeta) ? part.GetMeta(ShownMeta).AsBool()
        // (The old panels' own way of leaving, HudParts.Show, until they are replaced.)
        : part.Visible && !(part.HasMeta("hud_leaving") && part.GetMeta("hud_leaving").AsBool());

    /// <summary>A row of parts, standing in the middle of its height.</summary>
    public static HBoxContainer Row(float gap)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", (int)gap);
        return row;
    }

    /// <summary>A row that goes on in the next line when it is full: pills to choose from.</summary>
    public static HFlowContainer Flow(float gap)
    {
        var flow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        flow.AddThemeConstantOverride("h_separation", (int)gap);
        flow.AddThemeConstantOverride("v_separation", (int)gap);
        return flow;
    }

    public static VBoxContainer Column(float gap)
    {
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", (int)gap);
        return column;
    }

    /// <summary>An icon of game/ui/icons: 18 in a line, 22 in buttons and rows, 24 on labels, 26 on a low need, 30 and 34 on the big ones.</summary>
    public static TextureRect Icon(string name, float size, Color colour) => HudIcons.Icon(name, size, colour);
}
