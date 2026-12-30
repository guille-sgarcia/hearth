using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>What a thread is made of.</summary>
public enum Strand
{
    /// <summary>One strand: what a label hangs on.</summary>
    Yarn,
    /// <summary>Running stitches: the journal's line, an outline.</summary>
    Stitch,
    /// <summary>Loose tacking: the strand to "Not now".</summary>
    Basting,
    /// <summary>Dots: a bond that is new.</summary>
    Dots,
    /// <summary>Two people's wool wound together: a warm bond (16 wide) or a dear one (22).</summary>
    Twist,
}

/// <summary>
/// A thread between two places, with its shadow. <c>var y = new Yarn(Kit.WoolYarn("lake")); y.Hang(label, person)</c>. It
/// draws again only when an end moves by a unit or more. Nothing on it can be pressed.
/// </summary>
public sealed partial class Yarn : Control
{
    readonly Line2D strand, shadow;
    readonly Line2D? second;
    readonly Strand kind;
    Vector2[] points = Array.Empty<Vector2>();
    float shown = 1;
    /// <summary>How many points are on the lines while it is being drawn on.</summary>
    int laid;
    Tween? motion;

    /// <param name="wide">4 to 4.5 a strand, 6 the queue and low needs, 8 why.</param>
    /// <param name="other">The second person's wool, for a twist.</param>
    public Yarn(Color colour, float wide = 4.5f, Strand kind = Strand.Yarn, Color? other = null)
    {
        this.kind = kind;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureRepeat = TextureRepeatEnum.Enabled;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        AddChild(shadow = Line("thread/yarn_shadow", Colors.White, wide * 1.2f));
        shadow.Position = new Vector2(2, 5);
        shadow.Visible = kind is Strand.Yarn or Strand.Twist;
        var picture = kind switch { Strand.Stitch => "thread/stitch", Strand.Basting => "thread/basting", Strand.Dots => "thread/dots", Strand.Twist => "thread/cord_a", _ => "thread/yarn" };
        AddChild(strand = Line(picture, colour, kind == Strand.Yarn ? wide * 1.2f : wide));
        if (kind == Strand.Twist) AddChild(second = Line("thread/cord_b", other ?? colour, wide));
    }

    public Yarn() : this(Kit.UndyedYarn) { }

    static Line2D Line(string picture, Color colour, float wide) => new()
    {
        Texture = Kit.Picture(picture), TextureMode = Line2D.LineTextureMode.Tile, DefaultColor = colour, Width = wide,
        JointMode = Line2D.LineJointMode.Round, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round,
    };

    public Color Colour { set => strand.DefaultColor = value; }

    /// <summary>The line it follows, in its parent's units from its own corner.</summary>
    public Vector2[] Points
    {
        get => points;
        set
        {
            if (Same(points, value)) return;
            points = value;
            laid = 0;
            Lay();
        }
    }

    static bool Same(Vector2[] a, Vector2[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) if (a[i].DistanceSquaredTo(b[i]) >= 1) return false;
        return true;
    }

    /// <summary>From a label's side to a person: it leaves the label level, sags a little and comes down on them.</summary>
    public void Hang(Vector2 from, Vector2 to, float sag = 0.12f)
    {
        var across = to.X - from.X;
        var far = from.DistanceTo(to);
        var c1 = from + new Vector2(across * 0.45f, far * sag);
        var c2 = to + new Vector2(-across * 0.25f, -Mathf.Min(40, far * 0.2f) + far * sag);
        Points = Bezier(from, c1, c2, to);
    }

    /// <summary>Straight down (or up), as the label on the thing in reach hangs.</summary>
    public void Drop(Vector2 from, Vector2 to) => Points = [from, from.Lerp(to, 0.5f), to];

    /// <summary>A curve through two handles, at 28 points.</summary>
    public static Vector2[] Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int count = 28)
    {
        var line = new Vector2[count];
        for (var i = 0; i < count; i++) line[i] = a.BezierInterpolate(b, c, d, i / (count - 1f));
        return line;
    }

    /// <summary>Draws it on along its length (180 ms), as when a label comes. In still motion it is there at once.</summary>
    public void DrawOn(float time = 0.18f, float delay = 0)
    {
        motion?.Kill();
        if (Kit.Still || !IsInsideTree()) { shown = 1; Lay(); return; }
        shown = 0;
        laid = 0;
        Lay();
        motion = CreateTween();
        motion.TweenMethod(Callable.From<float>((v) => { shown = v; Lay(); }), 0f, 1f, time).SetDelay(delay).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Puts the line down as far as it is drawn. While it grows, only its last piece moves and new points are added to it.</summary>
    void Lay()
    {
        if (shown >= 1 || points.Length < 2)
        {
            strand.Points = points;
            if (second != null) second.Points = points;
            if (shadow.Visible) shadow.Points = points;
            laid = 0;
            return;
        }
        if (laid == 0)
        {
            strand.ClearPoints();
            second?.ClearPoints();
            shadow.ClearPoints();
            if (shown <= 0) return;
            Set(0, points[0]);
        }
        float left = 0;
        for (var i = 1; i < points.Length; i++) left += points[i].DistanceTo(points[i - 1]);
        left *= shown;
        for (var i = 1; i < points.Length && left > 0; i++)
        {
            var step = points[i].DistanceTo(points[i - 1]);
            // (The last of those there was somewhere on its way.)
            if (i >= laid - 1) Set(i, step <= left ? points[i] : points[i - 1].Lerp(points[i], left / step));
            left -= step;
        }
    }

    void Set(int at, Vector2 to)
    {
        Put(strand, at, to);
        if (second != null) Put(second, at, to);
        if (shadow.Visible) Put(shadow, at, to);
        laid = Math.Max(laid, at + 1);
    }

    static void Put(Line2D line, int at, Vector2 to)
    {
        if (at < line.GetPointCount()) line.SetPointPosition(at, to);
        else line.AddPoint(to);
    }

    // ---- What is put on a thread

    /// <summary>The place at a share of its length, and the way it runs there.</summary>
    public (Vector2 At, float Angle) Along(float share)
    {
        float whole = 0;
        for (var i = 1; i < points.Length; i++) whole += points[i].DistanceTo(points[i - 1]);
        var left = whole * share;
        for (var i = 1; i < points.Length; i++)
        {
            var step = points[i].DistanceTo(points[i - 1]);
            if (step >= left && step > 0) return (points[i - 1].Lerp(points[i], left / step), (points[i] - points[i - 1]).Angle());
            left -= step;
        }
        return points.Length > 0 ? (points[^1], 0) : (Vector2.Zero, 0);
    }

    /// <summary>A knot at 68 % of a sore bond, in both wools mixed. Call it once the points are set.</summary>
    public void Knot(Color mixed) => Put("thread/knot", 0.68f, new Vector2(24, 24), mixed, false);

    /// <summary>A guarded bond frays apart from 56 % to 75 %: the two ends, each with both wools. The thread between is taken out.</summary>
    public void Fray(Color one, Color other)
    {
        var (a, b) = (Along(0.56f), Along(0.75f));
        foreach (var (picture, colour) in new[] { ("thread/fray_a", one), ("thread/fray_b", other) })
        {
            Put(picture, 0.56f, new Vector2(4, 22), colour, false);
            Put(picture, 0.75f, new Vector2(4, 22), colour, true);
        }
        // (Two lines now: this one stops at the first end, a second goes on from the other.)
        var all = points;
        Vector2[] To(Vector2 end, float share) { var some = new List<Vector2>(); for (var i = 0; i < all.Length; i++) if (Share(all, i) < share) some.Add(all[i]); some.Add(end); return some.ToArray(); }
        Vector2[] From(Vector2 begin, float share) { var some = new List<Vector2> { begin }; for (var i = 0; i < all.Length; i++) if (Share(all, i) > share) some.Add(all[i]); return some.ToArray(); }
        var rest = new Yarn(one, strand.Width, kind, other) { Name = "Rest" };
        AddChild(rest);
        rest.Points = From(b.At, 0.75f);
        Points = To(a.At, 0.56f);
    }

    static float Share(Vector2[] of, int at)
    {
        float whole = 0, here = 0;
        for (var i = 1; i < of.Length; i++) { whole += of[i].DistanceTo(of[i - 1]); if (i == at) here = whole; }
        return whole > 0 ? here / whole : 0;
    }

    void Put(string picture, float share, Vector2 origin, Color colour, bool turned)
    {
        var (at, angle) = Along(share);
        var full = Kit.Picture(picture).GetSize();
        AddChild(new Sprite2D { Texture = Kit.Picture(picture), Centered = false, Offset = -origin * 2, Scale = new Vector2(0.5f, 0.5f), Position = at, Rotation = turned ? angle + Mathf.Pi : angle, Modulate = colour, TextureRepeat = TextureRepeatEnum.Disabled });
    }
}
