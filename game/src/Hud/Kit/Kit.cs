using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.Menu;

namespace Hearth.Hud.Cloth;

/// <summary>
/// The Thread's colours, words, pictures and scale (docs/swarm/hud/final/design.md). Every part draws from here, so
/// nothing else writes a hex value or a font size. How to use the parts: docs/swarm/hud/KIT.md.
/// </summary>
public static class Kit
{
    // ---- Colours. Each has one meaning (design section 2).
    static Color Hex(string hex) => Color.FromHtml(hex);
    /// <summary>The way back to a cause, and nothing else: its cloth, and its yarn.</summary>
    public static readonly Color Why = Hex("#c02e1f"), WhyYarn = Hex("#e0402f");
    /// <summary>A low need, or a piece that will not fit; always with the warning icon and words.</summary>
    public static readonly Color Low = Hex("#f0822a");
    /// <summary>The one main action, "on", chosen, the keyboard's place.</summary>
    public static readonly Color Butter = Hex("#f7cf6b");
    /// <summary>Time, weather, town events, rent, the view.</summary>
    public static readonly Color Town = Hex("#2b2f4d");
    /// <summary>Things that belong to nobody: objects, needs, menus.</summary>
    public static readonly Color Undyed = Hex("#ecd9b4");
    public static readonly Color Linen = Hex("#f2e4ca"), Board = Hex("#dcc8a2"), ShelfPaper = Hex("#e9d2a6");
    /// <summary>The ground of a caption over the world.</summary>
    public static readonly Color Night = new(Hex("#2a1820"), 0.94f);
    public static readonly Color Plum = Hex("#4a2438");
    public static readonly Color Ink = Hex("#2e1b24"), Cream = Hex("#fff4e0"), Kicker = Hex("#ffdca6");
    /// <summary>Second words on light cloth; what is short, on paper; stitching on linen.</summary>
    public static readonly Color Soft = Hex("#6f4636"), LowInk = Hex("#8f430a"), Seam = Hex("#b98f62");
    public static readonly Color Plus = Hex("#2f6a45"), Minus = Hex("#4b3a5c");
    public static readonly Color Off = Hex("#b9ab90"), OffInk = Hex("#5c5047");
    /// <summary>The words of a refusal, of what fits and of what does not, on night.</summary>
    public static readonly Color Refusal = Hex("#ffd9a0"), Fits = Hex("#a9dcae"), WontFit = Hex("#ffb36b");
    /// <summary>A round button's cloth, a hoop's ground, a need bar's paper and line.</summary>
    public static readonly Color ButtonCloth = Hex("#e6d2ab"), HoopGround = Hex("#ead9bd"), BarPaper = Hex("#fff6e0"), BarLine = Hex("#5a3e30"), Middling = Hex("#dda63a");
    public static readonly Color UndyedHem = new(Hex("#8a5a3a"), 0.8f), CreamHem = new(Hex("#fff4e0"), 0.8f), UndyedYarn = Hex("#cdb185"), Basting = Hex("#cbb9a8");
    internal static readonly Color Under = new(Hex("#12060c"), 0.53f);

    /// <summary>Ink on pale cloth, cream on dark.</summary>
    public static Color On(Color cloth) => cloth.SrgbToLinear().Luminance > 0.24f ? Ink : Cream;
    internal static Color HemOn(Color cloth) => On(cloth) == Ink ? UndyedHem : CreamHem;

    /// <summary>The cloth of someone's wool ("berry"); undyed for a name that is none.</summary>
    public static Color Wool(string? name) => Wools.Of(name) is { } wool ? Hex(wool.Hex) : Undyed;
    /// <summary>Their yarn over the world: a little paler, so it reads against the street.</summary>
    public static Color WoolYarn(string? name) => Wools.Of(name) is { Pale: false } ? Wool(name).Lerp(Hex("#cfe0ff"), 0.22f) : Wool(name);
    /// <summary>The cloth of something of theirs that waits its turn.</summary>
    public static Color WoolQueued(string? name) => Wool(name).Lerp(Hex("#1c0c14"), Wools.Of(name) is { Pale: false } ? 0.42f : 0.6f);

    // ---- Scale: one HUD unit is a pixel at 1080 high, and never less than 0.84 of one.
    public const float Least = 0.84f;

    /// <summary>The HUD's scale in a window of this size: the player's own choice, or by the window's height.</summary>
    public static float ScaleFor(Vector2 window)
    {
        var scale = Mathf.Max(window.Y / 1080f, Least);
        // (The player's choices are against the old measure, 1 at 900 high.)
        if (Prefs.Now.Interface > 0) scale = Mathf.Max(Least, (float)Prefs.Now.Interface * Least);
        // (Two corner blocks and the air between them want 1180 across.)
        return Mathf.Min(scale, Mathf.Max(0.6f, window.X / 1180f));
    }

    /// <summary>Under this the narrow rules hold (design section 11).</summary>
    public static bool Narrow(Vector2 units) => units.X < 1700 || units.Y < 1000;

    // ---- Words: Bricolage Grotesque only, never under 18.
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

    static Font Font(int weight, bool figures, int spacing)
    {
        if (faces.TryGetValue((weight, figures, spacing), out var had)) return had;
        if (face == null)
        {
            // (A copy of its own: the parts still to be replaced draw theirs at another scale.)
            face = (FontFile)ResourceLoader.Load<FontFile>("res://ui/fonts/Bricolage.woff2").Duplicate();
            face.Hinting = TextServer.Hinting.None;
            face.SubpixelPositioning = TextServer.SubpixelPositioning.OneQuarter;
            face.Oversampling = crisp;
        }
        var server = TextServerManager.GetPrimaryInterface();
        var made = new FontVariation { BaseFont = face, SpacingGlyph = spacing, VariationOpentype = new Godot.Collections.Dictionary { { server.NameToTag("wght"), weight } } };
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
        (20, 640, false), (20, 720, false), (20, 730, false), (20, 620, false), (18, 540, false), (18, 700, false), (18, 660, false), (18, 600, false), (18, 600, true), (18, 620, false), (18, 640, false),
        (19, 560, false), (19, 600, false), (19, 640, false), (19, 620, false), (19, 680, false), (19, 720, false), (24, 750, false), (28, 760, true), (21, 740, true), (21, 780, true),
        (18, 560, false), (18, 580, false), (20, 600, false), (20, 680, false), (20, 700, false), (20, 740, false), (21, 720, false), (21, 740, false), (22, 700, false), (22, 720, false), (22, 740, false),
        (23, 740, false), (24, 740, false), (24, 720, false), (25, 760, false), (26, 760, false), (27, 760, false), (34, 760, false), (38, 780, false), (42, 780, false), (24, 780, false),
    ];

    internal static Font FontOf(int size, int weight, bool figures) => Font(weight, figures, size >= 38 ? -1 : 0);
    internal static int SizeOf(int size) => Sized(size);

    static bool dressed;

    /// <summary>The theme's name for words of a size and weight.</summary>
    internal static string Style(int size, int weight, bool figures = false)
    {
        var name = $"Kit{size}w{weight}{(figures ? "n" : "")}";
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
    public static Label Words(string text, int size = 19, int weight = 560, Color? colour = null, bool figures = false, float most = 0, bool wrap = false)
    {
        var label = new Label { Text = text, ThemeTypeVariation = Style(size, weight, figures), MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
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
        return t.GetFont("font", style).GetStringSize(label.Text, HorizontalAlignment.Left, -1, t.GetFontSize("font_size", style)).X;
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

    static readonly Dictionary<(string, Color), StyleBoxTexture> boxes = new();
    static readonly Queue<(string, Color)> made = new();

    // The pictures' margins in their own pixels, two to a unit: left, top, right, bottom (assets/ASSETS.md).
    static (int L, int T, int R, int B, bool Tile, bool TileDown) Cut(string name) => name switch
    {
        "cloth/label_weave" or "cloth/label_hem" or "cloth/label_warn_hem" => (28, 12, 28, 12, true, true),
        "cloth/cut_edge" => (34, 34, 34, 34, true, true),
        "cloth/linen" or "cloth/linen_seam" => (64, 64, 64, 64, true, true),
        "cloth/shadow_label" => (40, 40, 40, 40, false, false),
        "cloth/shadow_sheet" => (84, 84, 84, 84, false, false),
        "cloth/tape" or "cloth/tape_ticks" => (36, 0, 36, 0, true, false),
        "cloth/focus" => (32, 32, 32, 32, true, true),
        "paper/tag" => (56, 8, 12, 8, false, false),
        "paper/purse" => (64, 8, 16, 8, false, false),
        "paper/journal" => (124, 24, 48, 56, false, false),
        "paper/ribbon" => (8, 8, 8, 24, false, false),
        "paper/shelf" => (0, 76, 0, 20, true, true),
        _ => (0, 0, 0, 0, false, false),
    };

    /// <summary>Draws a stretching picture of the kit into a rectangle in units, tinted.</summary>
    public static void Draw(CanvasItem on, string name, Rect2 at, Color? tint = null)
    {
        var colour = tint ?? Colors.White;
        if (!boxes.TryGetValue((name, colour), out var box))
        {
            var (l, t, r, b, tile, down) = Cut(name);
            box = new StyleBoxTexture
            {
                Texture = Picture(name), ModulateColor = colour,
                TextureMarginLeft = l, TextureMarginTop = t, TextureMarginRight = r, TextureMarginBottom = b,
                AxisStretchHorizontal = tile ? StyleBoxTexture.AxisStretchMode.TileFit : StyleBoxTexture.AxisStretchMode.Stretch,
                AxisStretchVertical = down ? StyleBoxTexture.AxisStretchMode.TileFit : StyleBoxTexture.AxisStretchMode.Stretch,
            };
            // (Someone's cloth in passing shades would fill it: the oldest goes, one for one.)
            if (made.Count >= 400) boxes.Remove(made.Dequeue());
            made.Enqueue((name, colour));
            boxes[(name, colour)] = box;
        }
        // The pictures have two pixels to a unit.
        on.DrawSetTransform(Vector2.Zero, 0, new Vector2(0.5f, 0.5f));
        on.DrawStyleBox(box, new Rect2(at.Position * 2, at.Size * 2));
        on.DrawSetTransform(Vector2.Zero);
    }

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

    /// <summary>
    /// Brings a part in (160 ms: it fades and comes <paramref name="from"/> its place) or takes it out (120 ms, then hidden). Its
    /// position is never touched, so it can be laid out meanwhile. <paramref name="delay"/> is for one of a row (24 ms apart).
    /// </summary>
    public static void Show(Control part, bool on, Vector2? from = null, float time = 0, float delay = 0)
    {
        if (part.HasMeta(ShownMeta) ? part.GetMeta(ShownMeta).AsBool() == on : part.Visible == on && part.Modulate.A is 0 or 1) return;
        part.SetMeta(ShownMeta, on);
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
        tween.TweenProperty(part, "modulate:a", on ? 1f : 0f, over).SetDelay(delay);
        if (!Still) tween.TweenProperty(part, "offset_transform_position", on ? Vector2.Zero : away, over).SetDelay(delay);
        if (!on) tween.Chain().TweenCallback(Callable.From(() => part.Visible = false));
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

    public static VBoxContainer Column(float gap)
    {
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", (int)gap);
        return column;
    }

    /// <summary>An icon of game/ui/icons: 18 in a line, 22 in buttons and rows, 24 on labels, 26 on a low need, 30 and 34 on the big ones.</summary>
    public static TextureRect Icon(string name, float size, Color colour) => HudIcons.Icon(name, size, colour);
}
