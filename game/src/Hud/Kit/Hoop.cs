using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Hud.Cloth;

/// <summary>
/// Where the pictures in the hoops come from. The game sets <see cref="Source"/> (Play/FaceStudio); a hoop asks for a person by id
/// and hears of it through <see cref="Ready"/>. Until then, or without a source, it shows the letter.
/// </summary>
public static class Faces
{
    public interface ISource
    {
        /// <summary>The person's picture if there is one now; asking for it also has it made, or made again when their look has changed.</summary>
        Texture2D? Of(string id);
    }

    public static ISource? Source { get; set; }
    /// <summary>A person's picture was made (their id).</summary>
    public static event Action<string>? Ready;
    public static void Tell(string id) => Ready?.Invoke(id);
}

/// <summary>
/// A person in an embroidery hoop. 124 the player, 128 on the board, 86 a bond, 47 and 44 in lists, 318 for why; the
/// screw shows from 100 up. <c>new Hoop(86).Of(id, name, wool)</c>. It asks for the picture itself and shows the first
/// letter of the name in their wool until it comes. <see cref="KitButton.On"/> puts a butter ring round it.
/// </summary>
public sealed partial class Hoop : KitButton
{
    readonly float size, k;
    readonly TextureRect bust;
    readonly Stitched letter;
    readonly Top top;
    string id = "";
    Texture2D? live;

    public Hoop(float size)
    {
        this.size = size;
        k = size / 118;
        // (Wood is drawn at a quarter of its pixels and less.)
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        Face.AddChild(letter = new Stitched(size >= 60) { MouseFilter = MouseFilterEnum.Ignore });
        bust = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore, Material = new ShaderMaterial { Shader = Round() }, Modulate = new Color(1, 1, 1, 0),
        };
        Face.AddChild(bust);
        Face.AddChild(top = new Top(size >= 100 ? "hoop/hoop" : "hoop/hoop_plain", size < 60) { MouseFilter = MouseFilterEnum.Ignore });
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        VisibilityChanged += Ask;
    }

    public Hoop() : this(124) { }

    /// <summary>Only a picture, never pressed.</summary>
    public Hoop Plain()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        return this;
    }

    /// <summary>Pressed twice in a row. (<c>Pressed</c> comes both times as well, so what the first one opened the second one shuts.)</summary>
    public event Action? Twice;

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, DoubleClick: true }) Twice?.Invoke();
    }

    BadgeOf? badge;

    /// <summary>A small round patch at its lower right: how they feel, at a glance. Warned: orange, for a low need. Empty for none.</summary>
    public void Badge(string icon, bool warned = false)
    {
        if (badge == null)
        {
            if (icon.Length == 0) return;
            Face.AddChild(badge = new BadgeOf());
            Settle();
        }
        badge.Set(icon, warned);
    }

    sealed partial class BadgeOf : Control
    {
        readonly TextureRect picture = Kit.Icon("smiley", 18, Kit.Ink);
        string icon = "";
        bool warned;

        public BadgeOf()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            AddChild(picture);
        }

        public void Set(string to, bool warn)
        {
            if (to == icon && warn == warned) return;
            (icon, warned) = (to, warn);
            Visible = to.Length > 0;
            if (Visible) picture.Texture = HudIcons.Get(to);
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what != NotificationResized || picture == null) return;
            picture.Size = Size * 0.7f;
            picture.Position = Size * 0.15f;
        }

        public override void _Draw()
        {
            DrawCircle(Size / 2 + new Vector2(0, 1.5f), Size.X / 2 + 1.5f, Kit.Under, true, -1, true);
            DrawCircle(Size / 2, Size.X / 2 + 1.5f, Kit.Ink, true, -1, true);
            DrawCircle(Size / 2, Size.X / 2, warned ? Kit.Low : Kit.Linen, true, -1, true);
        }
    }

    /// <summary>Whose picture it is.</summary>
    public Hoop Of(string id, string name, string? wool)
    {
        letter.Set(name.Length > 0 ? name[..1].ToUpperInvariant() : "?", Kit.Wool(wool));
        if (this.id != id)
        {
            this.id = id;
            bust.Texture = null;
            bust.Modulate = new Color(1, 1, 1, 0);
            letter.Visible = true;
        }
        top.Wool = Kit.Wool(wool);
        Ask();
        return this;
    }

    /// <summary>A picture that is kept up to date by someone else (the player's own); null goes back to the cached one.</summary>
    public Texture2D? Live
    {
        get => live;
        set { live = value; Ask(); }
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        Faces.Ready += Came;
        Ask();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        Faces.Ready -= Came;
    }

    void Came(string who) { if (who == id) Ask(); }

    void Ask()
    {
        if (id.Length == 0 || !IsInsideTree() || !IsVisibleInTree()) return;
        var picture = live ?? Faces.Source?.Of(id);
        if (picture == null || picture == bust.Texture) return;
        var first = bust.Texture == null;
        bust.Texture = picture;
        if (!first) return;
        var fade = bust.CreateTween();
        fade.TweenProperty(bust, "modulate:a", 1f, Kit.Still ? 0.1 : 0.16);
        fade.TweenCallback(Callable.From(() => letter.Visible = false));
    }

    // (The wood is 118 by 122 units; the opening a circle of 45.5 round 59, 63, and the picture the square of 100 round it.)
    public override Vector2 _GetMinimumSize() => new(size, Mathf.Round(122 * k));

    Rect2 In(float x, float y, float w, float h) => new(new Vector2(x, y) * k, new Vector2(w, h) * k);

    protected override void Settle()
    {
        base.Settle();
        var opening = In(9, 13, 100, 100);
        (bust.Position, bust.Size) = (opening.Position, opening.Size);
        (letter.Position, letter.Size) = (opening.Position, opening.Size);
        (top.Position, top.Size) = (Vector2.Zero, In(0, 0, 118, 122).Size);
        if (badge == null) return;
        badge.Size = Vector2.One * Mathf.Round(Mathf.Max(22, size * 0.3f));
        badge.Position = (Size - badge.Size + new Vector2(3, 1)).Round();
    }

    protected override void Shadow(CanvasItem on) => on.DrawTextureRect(Kit.Picture("hoop/hoop_shadow"), In(-10, -10, 138, 142), false);

    protected override void Ring(CanvasItem on)
    {
        on.DrawTextureRect(Kit.Picture("hoop/hoop_ring_on"), new Rect2(In(-9, -9, 136, 140).Position + new Vector2(0, 1.5f), In(-9, -9, 136, 140).Size), false, Kit.Ink);
        on.DrawTextureRect(Kit.Picture("hoop/hoop_ring_on"), In(-9, -9, 136, 140), false, Kit.Butter);
    }

    protected override void Cloth(CanvasItem on)
    {
        if (On) on.DrawTextureRect(Kit.Picture("hoop/hoop_ring_on"), In(-6, -6, 130, 134), false, Kit.Butter);
        on.DrawTextureRect(Kit.Picture("hoop/hoop_ground"), In(0, 0, 118, 122), false, Kit.HoopGround);
    }

    static Shader? round;
    static Shader Round() => round ??= new Shader
    {
        Code = """
            shader_type canvas_item;
            void fragment() {
                float far = distance(UV, vec2(0.5));
                float edge = fwidth(far);
                COLOR.a *= 1.0 - smoothstep(0.462 - edge, 0.462, far);
            }
            """,
    };

    /// <summary>The wood, bound round with the person's wool: all of it on a small hoop, along the picture on a large one.</summary>
    sealed partial class Top(string picture, bool small) : Control
    {
        public Top() : this("hoop/hoop", false) { }

        Color wool = Kit.Undyed;
        public Color Wool { set { if (wool == value) return; wool = value; QueueRedraw(); } }

        public override void _Draw()
        {
            DrawTextureRect(Kit.Picture(picture), new Rect2(Vector2.Zero, Size), false);
            var k = Size.X / 118;
            var middle = new Vector2(59, 63) * k;
            var (radius, wide) = small ? (52f * k, 13f * k) : (48.5f * k, 6.5f * k);
            DrawArc(middle, radius, 0, Mathf.Tau, 72, Kit.Ink, wide + 2, true);
            DrawArc(middle, radius, 0, Mathf.Tau, 72, wool, wide, true);
            // (The turns of the wool.)
            var turns = small ? 22 : 56;
            var dark = new Color(wool.Darkened(0.35f), 0.75f);
            for (var i = 0; i < turns; i++)
            {
                var at = Mathf.Tau * i / turns;
                DrawLine(middle + Vector2.FromAngle(at) * (radius - wide / 2), middle + Vector2.FromAngle(at + (small ? 0.1f : 0.05f)) * (radius + wide / 2), dark, 1.2f, true);
            }
        }
    }
}

/// <summary>A letter sewn on cloth: its outline in running stitch, or, too small for that, the letter itself.</summary>
sealed partial class Stitched(bool outline) : Control
{
    public Stitched() : this(true) { }

    string letter = "";
    Color wool;
    static readonly Dictionary<string, (List<Vector2[]> Lines, Rect2 Box)> outlines = new();

    public void Set(string text, Color colour)
    {
        if (letter == text && wool == colour) return;
        (letter, wool) = (text, colour);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (letter.Length == 0 || Size.Y < 4) return;
        var font = Kit.Theme().GetFont("font", Kit.Style(24, 780));
        if (!outline)
        {
            var points = (int)(Size.Y * 0.56f);
            var wide = font.GetStringSize(letter, HorizontalAlignment.Left, -1, points).X;
            DrawString(font, new Vector2((Size.X - wide) / 2, Size.Y / 2 + points * 0.35f), letter, HorizontalAlignment.Left, -1, points, wool);
            return;
        }
        if (!outlines.TryGetValue(letter, out var cut)) outlines[letter] = cut = Trace(font, letter);
        if (cut.Lines.Count == 0) return;
        // As high as half the opening, in the middle of it.
        var by = Size.Y * 0.46f / Mathf.Max(1, cut.Box.Size.Y);
        by = Mathf.Min(by, Size.X * 0.56f / Mathf.Max(1, cut.Box.Size.X));
        var move = Size / 2 - cut.Box.GetCenter() * by;
        var thick = Mathf.Max(1.4f, Size.Y * 0.022f);
        foreach (var line in cut.Lines) Dash(line, by, move, thick);
    }

    /// <summary>Stitches of one length round a closed line, whole ones only.</summary>
    void Dash(Vector2[] line, float by, Vector2 move, float thick)
    {
        float whole = 0;
        for (var i = 1; i < line.Length; i++) whole += line[i].DistanceTo(line[i - 1]) * by;
        var pitch = thick * 3.4f;
        pitch = whole / Mathf.Max(3, Mathf.Round(whole / pitch));
        var stitch = pitch * 0.66f;
        var run = new List<Vector2>();
        float at = 0;
        void End()
        {
            if (run.Count > 1)
            {
                DrawPolyline(run.ToArray(), wool, thick, true);
                DrawCircle(run[0], thick / 2, wool, true, -1, true);
                DrawCircle(run[^1], thick / 2, wool, true, -1, true);
            }
            run.Clear();
        }
        for (var i = 1; i < line.Length; i++)
        {
            Vector2 a = line[i - 1] * by + move, b = line[i] * by + move;
            var far = a.DistanceTo(b);
            for (float done = 0; done < far;)
            {
                var into = (at + done) % pitch;
                var sewn = into < stitch;
                var step = Mathf.Min(far - done, Mathf.Max(0.02f, (sewn ? stitch : pitch) - into));
                if (sewn)
                {
                    if (run.Count == 0) run.Add(a.Lerp(b, done / far));
                    run.Add(a.Lerp(b, Mathf.Min(1, (done + step) / far)));
                    if (into + step >= stitch - 0.001f) End();
                }
                done += step;
            }
            at += far;
        }
        End();
    }

    static (List<Vector2[]>, Rect2) Trace(Font font, string letter)
    {
        var server = TextServerManager.GetPrimaryInterface();
        var rid = font.GetRids()[0];
        const int points = 128;
        var glyph = server.FontGetGlyphIndex(rid, points, letter[0], 0);
        var shape = server.FontGetGlyphContours(rid, points, glyph);
        var lines = new List<Vector2[]>();
        if (!shape.TryGetValue("points", out var held)) return (lines, new Rect2());
        var all = held.AsVector3Array();
        var ends = shape["contours"].AsInt32Array();
        var start = 0;
        foreach (var end in ends)
        {
            if (end - start >= 2) lines.Add(Curve(all[start..(end + 1)]));
            start = end + 1;
        }
        lines = Whole(lines);
        var box = new Rect2();
        var first = true;
        foreach (var line in lines)
            foreach (var p in line)
            {
                box = first ? new Rect2(p, Vector2.Zero) : box.Expand(p);
                first = false;
            }
        return (lines, box);
    }

    /// <summary>The font's strokes lie over each other (it is a variable one): their outline as one piece, less the holes.</summary>
    static List<Vector2[]> Whole(List<Vector2[]> lines)
    {
        static float Area(Vector2[] line)
        {
            float sum = 0;
            for (var i = 0; i < line.Length; i++) sum += line[i].Cross(line[(i + 1) % line.Length]);
            return sum / 2;
        }
        if (lines.Count < 2) return lines;
        // (The largest is solid, whichever way this font goes round; holes go the other way.)
        var solid = Mathf.Sign(Area(lines.MaxBy((l) => Mathf.Abs(Area(l)))!));
        var made = new List<Vector2[]>();
        var holes = lines.Where((l) => Mathf.Sign(Area(l)) != solid).ToList();
        foreach (var line in lines.Where((l) => Mathf.Sign(Area(l)) == solid))
        {
            var one = line;
            for (var again = true; again;)
            {
                again = false;
                foreach (var other in made)
                {
                    var both = Geometry2D.MergePolygons(one, other);
                    // (Two that do not meet come back as two; two that enclose something, with that as a hole.)
                    var whole = both.MaxBy((p) => Mathf.Abs(Area(p)));
                    if (whole == null || both.Any((p) => p != whole && !Geometry2D.IsPointInPolygon((p[0] + p[1]) / 2, whole))) continue;
                    holes.AddRange(both.Where((p) => p != whole));
                    made.Remove(other);
                    one = whole;
                    again = true;
                    break;
                }
            }
            made.Add(one);
        }
        return made.Concat(holes).Select((l) => l[0] == l[^1] ? l : l.Append(l[0]).ToArray()).ToList();
    }

    /// <summary>A TrueType outline (points on the line, and quadratic handles off it) or cubic one, as short straight pieces.</summary>
    static Vector2[] Curve(Vector3[] of)
    {
        static Vector2 At(Vector3 p) => new(p.X, p.Y);
        static bool OnLine(Vector3 p) => (int)p.Z == 1;
        static bool Cubic(Vector3 p) => (int)p.Z == 2;
        var n = of.Length;
        var first = Array.FindIndex(of, OnLine);
        var line = new List<Vector2>();
        Vector2 from;
        if (first < 0) { from = (At(of[0]) + At(of[n - 1])) / 2; first = n - 1; }
        else from = At(of[first]);
        var begin = from;
        line.Add(from);
        for (var i = 1; i <= n; i++)
        {
            var p = of[(first + i) % n];
            if (OnLine(p)) { line.Add(from = At(p)); continue; }
            var next = i == n ? of[first] : of[(first + i + 1) % n];
            if (Cubic(p))
            {
                var to = At(of[(first + i + 2) % n]);
                Vector2 c = At(p), d = At(next), a = from;
                for (var t = 1; t <= 8; t++) line.Add(a.BezierInterpolate(c, d, to, t / 8f));
                from = to;
                i += 2;
                continue;
            }
            var mid = OnLine(next) ? At(next) : (At(p) + At(next)) / 2;
            for (var t = 1; t <= 6; t++)
            {
                var s = t / 6f;
                line.Add(from.Lerp(At(p), s).Lerp(At(p).Lerp(mid, s), s));
            }
            from = mid;
            if (OnLine(next)) i++;
        }
        if (line[^1].DistanceTo(begin) > 0.5f) line.Add(begin);
        return line.ToArray();
    }
}
