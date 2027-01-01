using System;
using System.Threading.Tasks;
using Godot;
using Hearth.Play;

namespace Hearth.Menu;

/// <summary>
/// What is seen while there is nothing to play yet: a pale sky, and on it one sheet with the game's name, a bar and what is being done. It looks like the interface's glass and is
/// none: flat shapes only, because nothing behind it is drawn, and a shader of its own would have to wait in one line with all the others.
/// The engine's own first picture (<c>ui/boot/hearth.png</c>) is a still of it, so that the game's first page follows without a step.
/// <para>
/// Use: <see cref="Up"/>, then <see cref="Far"/> and <see cref="Say"/> as the work goes on, and <see cref="Lift"/> at the end, which waits until what is behind it can be looked at.
/// Between two pictures it moves by itself. Work that holds the main thread for long calls <see cref="Between"/> between its pieces: that draws the page and listens to the window.
/// The start uses it through <see cref="Preparing"/>; it knows nothing of the start, and serves for any other long work as well.
/// </para>
/// Everything on it is handed to the card at once and placed by hand, never by containers and labels: the engine lays those out only at the end of its picture, and in the middle of
/// long work there is none.
/// </summary>
public sealed partial class LoadingPage : CanvasLayer
{
    // (The colours of Hud/Glass: Kit's Ink, Soft, Clear and White, and its Bar's.)
    static readonly Color Ink = Color.FromHtml("#17324d"), Soft = Color.FromHtml("#35506a"), Clear = Color.FromHtml("#f4f9fe"), White = Color.FromHtml("#ffffff"),
        Green = Color.FromHtml("#62c553"), Groove = Color.FromHtml("#c4cbd3"), SkyTop = Color.FromHtml("#b9daf4"), SkyFoot = Color.FromHtml("#eef6fc");
    /// <summary>The sheet, and the bar on it.</summary>
    const float Wide = 640, High = 264, Track = 520, Thick = 16;
    /// <summary>The window its measures are for; the engine's first picture has this size.</summary>
    static readonly Vector2 Full = new(1920, 1080);

    /// <summary>The page's own layer: as long as nothing behind it is ready only this is drawn, and no menu back there waits for a shader of its own.</summary>
    const uint PAGE = 1u << 19;

    /// <summary>How far the work is, 0 to 1. Only what is done: the bar never goes back, and runs after this.</summary>
    public Func<double> Far { get; set; } = static () => 0;
    /// <summary>The longest time between two pictures of the page so far, in milliseconds, and how far the bar was then.</summary>
    public (ulong For, double At) Still { get; private set; }

    readonly Node2D _all = new();
    readonly Piece _sky, _sheet, _words, _bar;
    string _say, _note;
    double _shown, _clock;
    ulong _up, _drawn;
    bool _lifting, _deaf;

    /// <summary>A part of the page. Drawn when the engine gets to it, and at once on <see cref="Now"/>.</summary>
    sealed partial class Piece : Node2D
    {
        readonly Action<Rid>? _paint;
        public Piece() { }
        public Piece(Action<Rid> paint) => _paint = paint;
        public override void _Draw()
        {
            // (The engine clears only what it knows of: what was drawn by Now it would leave, and draw this on top.)
            RenderingServer.CanvasItemClear(GetCanvasItem());
            _paint?.Invoke(GetCanvasItem());
        }
        public void Now()
        {
            if (IsInsideTree()) _Draw();
        }
    }

    public LoadingPage() : this("", "") { }

    LoadingPage(string words, string note)
    {
        (_say, _note) = (words, note);
        Name = "LoadingPage";
        Layer = 120;
        ProcessMode = ProcessModeEnum.Always;
        (_sky, _sheet, _words, _bar) = (new(Sky), new(Sheet), new(Words), new(Bar));
    }

    /// <summary>Put it up and show it at once.</summary>
    /// <param name="words">What is being done: "Building Cinder Lane".</param>
    /// <param name="note">What the player should know of it, in place of the line under the name; about sixty letters fit.</param>
    public static LoadingPage Up(Node under, string words, string note = "")
    {
        var page = new LoadingPage(words, note);
        under.AddChild(page);
        page.Between(0);
        return page;
    }

    public override void _Ready()
    {
        AddChild(_all);
        foreach (var piece in new[] { _sky, _sheet, _words, _bar })
        {
            piece.VisibilityLayer = PAGE;
            _all.AddChild(piece);
        }
        _all.VisibilityLayer = PAGE;
        _up = _drawn = Time.GetTicksMsec();
        Alone(true);
        // (Nothing pressed here is for what is behind it.)
        (_deaf, GetWindow().GuiDisableInput) = (GetWindow().GuiDisableInput, true);
        GetWindow().SizeChanged += Lay;
        Lay();
    }

    public override void _ExitTree()
    {
        GetWindow().SizeChanged -= Lay;
        if (!_lifting) Open(false);
    }

    /// <summary>What is being done now.</summary>
    public void Say(string words)
    {
        if (_say == words) return;
        _say = words;
        _words.Now();
    }

    /// <summary>In the middle of work that holds the main thread: draw the page and listen to the window, if that is so many milliseconds ago.</summary>
    public void Between(ulong least = 100)
    {
        var now = Time.GetTicksMsec();
        if (_lifting || now - _drawn < least) return;
        // (After a long piece the bar catches up at once.)
        Move(Math.Clamp((now - _drawn) / 1000.0, 0.05, 1.5));
        StillOpening.Hear();
        RenderingServer.ForceDraw();
    }

    /// <summary>
    /// Take it away, once what is behind it can be looked at: five pictures in a row that took no longer than a fifth of a second each, and <paramref name="ready"/>.
    /// Done when it begins to go.
    /// </summary>
    /// <param name="most">After so many seconds it goes in any case.</param>
    public async Task Lift(Func<bool>? ready = null, double most = 20)
    {
        Alone(false);
        var (began, last, good) = (Time.GetTicksMsec(), Time.GetTicksMsec(), 0);
        while (good < 5 || ready?.Invoke() == false)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!IsInsideTree()) return;
            var now = Time.GetTicksMsec();
            (last, good) = (now, now - last > 200 ? 0 : good + 1);
            if (now - began > most * 1000) break;
        }
        GD.Print(FormattableString.Invariant($"Start: the page was up {(Time.GetTicksMsec() - _up) / 1000.0:0.0} s, {(Time.GetTicksMsec() - began) / 1000.0:0.0} s of them for the first pictures behind it; it stood still for {Still.For / 1000.0:0.0} s at the most, at {Still.At:P0}"));
        _lifting = true;
        Open(_deaf);
        var motion = CreateTween();
        motion.TweenProperty(_all, "modulate:a", 0f, Hud.Cloth.Kit.Still ? 0.1 : 0.3);
        motion.TweenCallback(Callable.From(QueueFree));
    }

    /// <summary>Draw what is behind the page too, or only the page.</summary>
    public void Alone(bool alone)
    {
        GetViewport().CanvasCullMask = alone ? PAGE : uint.MaxValue;
        GetViewport().Disable3D = alone;
    }

    void Open(bool deaf)
    {
        Alone(false);
        GetWindow().GuiDisableInput = deaf;
    }

    public override void _Process(double delta)
    {
        if (!_lifting) Move(delta);
    }

    void Move(double delta)
    {
        var now = Time.GetTicksMsec();
        if (now - _drawn > Still.For) Still = (now - _drawn, _shown);
        _drawn = now;
        _clock += delta;
        _shown = Math.Max(_shown, Mathf.Lerp(_shown, Math.Clamp(Far(), 0, 1), 1 - Math.Exp(-delta * 1.8)));
        _bar.Now();
    }

    /// <summary>As the engine lays its first picture: covering the window, whatever its shape. The sheet always fits.</summary>
    void Lay()
    {
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Math.Min(Math.Max(window.X / Full.X, window.Y / Full.Y), window.X / (Wide + 60));
        (Scale, Offset) = (new Vector2(scale, scale), window / 2);
        Letters.Sharpen(scale);
        foreach (var piece in new[] { _sky, _sheet, _words, _bar }) piece.Now();
    }

    // ---- What is on it, around the middle of the window

    void Sky(Rid on)
    {
        var half = GetViewport().GetVisibleRect().Size / Scale / 2;
        // (The corners each have their colour: no texture, which would be there a picture later.)
        RenderingServer.CanvasItemAddPolygon(on, [new(-half.X, -half.Y), new(half.X, -half.Y), new(half.X, half.Y), new(-half.X, half.Y)], [SkyTop, SkyTop, SkyFoot, SkyFoot]);
    }

    static StyleBoxFlat Box(Color ground, float round)
    {
        var box = new StyleBoxFlat { BgColor = ground, CornerDetail = 12 };
        box.SetCornerRadiusAll((int)round);
        return box;
    }

    void Sheet(Rid on)
    {
        var box = Box(Clear, 26);
        (box.BorderColor, box.ShadowColor, box.ShadowSize, box.ShadowOffset) = (White, new Color(Ink, 0.16f), 26, new Vector2(0, 8));
        box.SetBorderWidthAll(2);
        box.Draw(on, new Rect2(-Wide / 2, -High / 2, Wide, High));
        Line(on, "Hearth", -42, 58, 690, Ink);
        Line(on, _note.Length > 0 ? _note : "A life on Cinder Lane", 4, 21, 560, Soft);
        Box(Groove, Thick / 2).Draw(on, new Rect2(-Track / 2, Bar0, Track, Thick));
    }

    /// <summary>The top of the bar.</summary>
    const float Bar0 = 36;

    void Words(Rid on) => Line(on, _say, 88, 21, 560, Ink);

    readonly StyleBoxFlat _fill = Box(Green, Thick / 2), _light = Box(new Color(White, 0.5f), Thick / 2 - 4);
    void Bar(Rid on)
    {
        // (Round at both ends from the start.)
        var end = Thick + (Track - Thick) * (float)_shown;
        if (_shown > 0) _fill.Draw(on, new Rect2(-Track / 2, Bar0, end, Thick));
        // (A light runs along what is filled: something moves also while a long piece is being made.)
        if (end < 90 || Hud.Cloth.Kit.Still) return;
        const float Long = 46;
        _light.Draw(on, new Rect2(-Track / 2 + 4 + (float)(_clock % 1.6 / 1.6) * (end - Long - 8), Bar0 + 4, Long, Thick - 8));
    }

    static void Line(Rid on, string text, float foot, int size, int weight, Color colour) =>
        Letters.Of(weight, size >= 38 ? -1 : 0).DrawString(on, new Vector2(-Wide / 2, foot), text, HorizontalAlignment.Center, Wide, size, colour);

    /// <summary>Outfit, cut at the size it is seen in.</summary>
    static class Letters
    {
        static FontFile? _face;
        static float _sharp = 1;
        static readonly System.Collections.Generic.Dictionary<(int, int), FontVariation> _had = new();

        public static void Sharpen(float scale)
        {
            _sharp = scale;
            if (_face != null) _face.Oversampling = scale;
        }

        public static FontVariation Of(int weight, int apart)
        {
            if (_had.TryGetValue((weight, apart), out var had)) return had;
            if (_face == null)
            {
                _face = (FontFile)ResourceLoader.Load<FontFile>("res://ui/fonts/Outfit.woff2").Duplicate();
                (_face.Hinting, _face.SubpixelPositioning, _face.Oversampling) = (TextServer.Hinting.None, TextServer.SubpixelPositioning.OneHalf, _sharp);
            }
            return _had[(weight, apart)] = new FontVariation { BaseFont = _face, SpacingGlyph = apart, VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } } };
        }
    }
}
