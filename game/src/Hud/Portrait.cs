using System;
using System.Collections.Generic;
using Godot;
using Appearance = Hearth.Core.Sim.Appearance;

namespace Hearth.Hud;

/// <summary>
/// The shelf's portrait. A live view of the person once the game hands one in (<see cref="Live"/>, as
/// main.ts renderPortrait), otherwise the flat painted face of hud.ts drawPortrait.
/// </summary>
public partial class Portrait : Control
{
    Texture2D? live;
    Appearance? look;
    string lookKey = "";

    /// <summary>A rendered portrait (a SubViewport's texture). Null goes back to the painted one.</summary>
    public Texture2D? Live
    {
        get => live;
        set { live = value; QueueRedraw(); }
    }

    public void SetLook(Appearance? next)
    {
        var key = next == null ? "" : $"{next.Top}|{next.Skin}|{next.HairColor}|{next.Hair}|{next.Jaw}|{next.Eye}";
        if (key == lookKey) return;
        lookKey = key;
        look = next;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var w = Size.X;
        var h = Size.Y;
        const float r = 10;
        if (live != null)
        {
            // (The picture is square and the window is tall: its middle, not the whole of it squeezed.)
            var full = live.GetSize();
            var wide = Mathf.Min(full.X, full.Y * w / h);
            DrawTextureRectRegion(live, new Rect2(Vector2.Zero, Size), new Rect2((full.X - wide) / 2, 0, wide, full.Y));
            return;
        }
        var wash = new[] { Color.FromHtml("#f7f1e8"), Color.FromHtml("#e6d5c2") };
        var card = RoundRect(w, h, r);
        DrawPolygon(card, Gradient(card, h, wash));
        if (look == null) return;
        var cx = w / 2;
        var faceY = h * 0.4f;
        var jaw = (float)look.Jaw;
        var faceRx = w * (0.21f + 0.07f * jaw);
        var faceRy = h * (0.215f - 0.02f * jaw);

        Fill(Ellipse(cx, h * 1.05f, w * 0.72f, h * 0.42f, 0, Mathf.Pi, Mathf.Tau), Hex(look.Top));
        Fill(new[] { new Vector2(cx - w * 0.07f, faceY + faceRy * 0.75f), new Vector2(cx + w * 0.07f, faceY + faceRy * 0.75f), new Vector2(cx + w * 0.11f, h * 0.78f), new Vector2(cx - w * 0.11f, h * 0.78f) }, Hex(look.Skin));
        var hair = Hex(look.HairColor);
        HairMass(cx, faceY, faceRx, faceRy, look.Hair, hair);
        Fill(Ellipse(cx, faceY, faceRx, faceRy, 0, 0, Mathf.Tau), Hex(look.Skin));
        Fringe(cx, faceY, faceRx, faceRy, look.Hair, hair);

        var eyeY = faceY + faceRy * 0.02f;
        var eyeDx = faceRx * 0.38f;
        var white = Color.FromHtml("#fffaf6");
        Fill(Ellipse(cx - eyeDx, eyeY, w * 0.045f, h * 0.022f, 0, 0, Mathf.Tau), white);
        Fill(Ellipse(cx + eyeDx, eyeY, w * 0.045f, h * 0.022f, 0, 0, Mathf.Tau), white);
        DrawCircle(new Vector2(cx - eyeDx, eyeY), w * 0.022f, Hex(look.Eye), true, -1, true);
        DrawCircle(new Vector2(cx + eyeDx, eyeY), w * 0.022f, Hex(look.Eye), true, -1, true);

        var line = new Color(42 / 255f, 28 / 255f, 22 / 255f, 0.5f);
        var width = Math.Max(1.6f, w * 0.018f);
        var nose = new List<Vector2>();
        for (var i = 0; i <= 8; i++)
        {
            var t = i / 8f;
            var a = new Vector2(cx, eyeY + h * 0.03f);
            var c = new Vector2(cx - w * 0.012f, faceY + faceRy * 0.32f);
            var b = new Vector2(cx - w * 0.02f, faceY + faceRy * 0.4f);
            nose.Add(a.Lerp(c, t).Lerp(c.Lerp(b, t), t));
        }
        DrawPolyline(nose.ToArray(), line, width, true);
        DrawArc(new Vector2(cx, faceY + faceRy * 0.52f), faceRx * 0.34f, 0.15f * Mathf.Pi, 0.85f * Mathf.Pi, 16, line, width, true);
        DrawPolyline(new[] { new Vector2(cx - w * 0.1f, h * 0.8f), new Vector2(cx, h * 0.9f), new Vector2(cx + w * 0.1f, h * 0.8f) },
            new Color(20 / 255f, 12 / 255f, 8 / 255f, 0.22f), Math.Max(2, w * 0.025f), true);
    }

    void HairMass(float cx, float faceY, float rx, float ry, string hair, Color color)
    {
        if (hair == "bald") return;
        var big = hair == "curls" ? 1.2f : hair == "buzz" ? 0.86f : 1f;
        Fill(Ellipse(cx, faceY - ry * 0.05f, rx * 1.38f * big, ry * 1.2f * big, 0, 0, Mathf.Tau), color);
        if (hair is "waves" or "bob" or "long")
        {
            var drop = hair == "bob" ? 0.72f : 1.3f;
            Fill(Ellipse(cx - rx * 1.05f, faceY + ry * drop * 0.9f, rx * 0.48f, ry * (0.4f + drop * 0.55f), 0.1f, 0, Mathf.Tau), color);
            Fill(Ellipse(cx + rx * 1.05f, faceY + ry * drop * 0.9f, rx * 0.48f, ry * (0.4f + drop * 0.55f), -0.1f, 0, Mathf.Tau), color);
        }
        if (hair is "tie" or "pony") DrawCircle(new Vector2(cx, faceY - ry * 1.2f), rx * 0.4f, color, true, -1, true);
    }

    void Fringe(float cx, float faceY, float rx, float ry, string hair, Color color)
    {
        if (hair == "bald") return;
        var lift = hair is "crop" or "buzz" ? 0.62f : 0.8f;
        Fill(Ellipse(cx, faceY - ry * lift, rx * 1.12f, ry * 0.4f, 0, Mathf.Pi, Mathf.Tau), color);
        if (hair is "waves" or "sidepart") Fill(Ellipse(cx + rx * 0.2f, faceY - ry * 0.48f, rx * 0.62f, ry * 0.16f, -0.35f, 0, Mathf.Tau), color);
    }

    void Fill(Vector2[] points, Color color)
    {
        var list = new List<Vector2>(points.Length);
        foreach (var p in points)
        {
            if (list.Count == 0 || list[^1].DistanceSquaredTo(p) > 1e-4f) list.Add(p);
        }
        if (list.Count > 2 && list[0].DistanceSquaredTo(list[^1]) < 1e-4f) list.RemoveAt(list.Count - 1);
        if (list.Count < 3) return;
        // Keep the shape inside the card.
        var card = new[] { Vector2.Zero, new Vector2(Size.X, 0), Size, new Vector2(0, Size.Y) };
        foreach (var piece in Geometry2D.IntersectPolygons(list.ToArray(), card))
        {
            if (piece.Length < 3 || Geometry2D.IsPolygonClockwise(piece) && Geometry2D.TriangulatePolygon(piece).Length == 0) continue;
            DrawColoredPolygon(piece, color);
            var closed = new Vector2[piece.Length + 1];
            piece.CopyTo(closed, 0);
            closed[^1] = piece[0];
            DrawPolyline(closed, color, 1f, true);
        }
    }

    static Color Hex(string hex)
    {
        try { return Color.FromHtml(hex); }
        catch (Exception) { return Colors.Gray; }
    }

    /// <summary>Canvas ellipse from <paramref name="from"/> to <paramref name="to"/> (clockwise in screen space, as canvas arcs).</summary>
    static Vector2[] Ellipse(float cx, float cy, float rx, float ry, float rot, float from, float to)
    {
        const int steps = 40;
        var points = new Vector2[steps + 1];
        var (s, c) = MathF.SinCos(rot);
        for (var i = 0; i <= steps; i++)
        {
            var a = from + (to - from) * i / steps;
            var x = rx * MathF.Cos(a);
            var y = ry * MathF.Sin(a);
            points[i] = new Vector2(cx + x * c - y * s, cy + x * s + y * c);
        }
        return points;
    }

    static Vector2[] RoundRect(float w, float h, float r)
    {
        var points = new List<Vector2>();
        void Corner(float cx, float cy, float start)
        {
            for (var i = 0; i <= 6; i++)
            {
                var a = start + Mathf.Pi / 2 * i / 6;
                points.Add(new Vector2(cx + r * MathF.Cos(a), cy + r * MathF.Sin(a)));
            }
        }
        Corner(w - r, r, -Mathf.Pi / 2);
        Corner(w - r, h - r, 0);
        Corner(r, h - r, Mathf.Pi / 2);
        Corner(r, r, Mathf.Pi);
        return points.ToArray();
    }

    static Color[] Gradient(Vector2[] points, float h, Color[] stops)
    {
        var colors = new Color[points.Length];
        for (var i = 0; i < points.Length; i++) colors[i] = stops[0].Lerp(stops[1], points[i].Y / h);
        return colors;
    }
}
