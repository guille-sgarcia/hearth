using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The painted layer of a face (facepaint.ts), drawn into Godot images looking straight at the face:
/// the soft light and shade that give the sculpt its planes, blush and contour, the lids, the fold,
/// the lash line and the liner styles, eyeshadow styles, and brows drawn hair by hair.
///
/// <c>Base</c> is a multiplier laid over the skin (stored halved: mid grey leaves skin as it is,
/// darker shades it, lighter lifts it); <c>Over</c>, when the look wears makeup in colours of its
/// own (eyeshadow, liner styles and colours, a blush colour, a brow colour), is laid over the skin
/// with its alpha. The skin shader reads both from the rest position, through the head's front.
/// The web build's canvas (paths, radial and linear gradients, blur filters) is a small software
/// painter here: coverage masks, a box blur standing in for the canvas's Gaussian, source-over.
/// </summary>
public sealed class FacePainting
{
    public const int Size = 1024;
    /// <summary>The square of the face the painting covers, in body metres: left edge, top edge, side.</summary>
    public float Left, Top, Span;
    public required Image Base;
    public Image? Over;
}

public static class FacePaint
{
    readonly record struct Ink(float R, float G, float B, float A);

    /// <summary>A software canvas in face metres (x across, y up), with a multiply layer and an over layer.</summary>
    sealed class Canvas
    {
        const int S = FacePainting.Size;
        public readonly float Left, Top, Span;
        public readonly float[] Mul = new float[S * S * 3];
        public float[]? Over;
        public bool OnOver;
        public Canvas(float left, float top, float span)
        {
            Left = left; Top = top; Span = span;
            Array.Fill(Mul, 1f);
        }
        public float Px(float x) => (x - Left) / Span * S;
        public float Py(float y) => (Top - y) / Span * S;
        public float Mm(float m) => m / Span * S;

        void Put(int i, Ink p, float cover)
        {
            float a = p.A * cover;
            if (a <= 0) return;
            if (OnOver)
            {
                Over ??= new float[S * S * 4];
                var o = Over; int k = i * 4;
                float oa = o[k + 3], na = a + oa * (1 - a);
                if (na <= 0) return;
                o[k] = (p.R * a + o[k] * oa * (1 - a)) / na;
                o[k + 1] = (p.G * a + o[k + 1] * oa * (1 - a)) / na;
                o[k + 2] = (p.B * a + o[k + 2] * oa * (1 - a)) / na;
                o[k + 3] = na;
            }
            else
            {
                int k = i * 3;
                Mul[k] += (p.R - Mul[k]) * a; Mul[k + 1] += (p.G - Mul[k + 1]) * a; Mul[k + 2] += (p.B - Mul[k + 2]) * a;
            }
        }

        /// <summary>A soft oval of paint fading to nothing at its edge, like an airbrush (four stops, as the web build's).</summary>
        public void Spot(float x, float y, float rx, float ry, Ink p, float turn = 0, bool multiply = false)
        {
            float cx = Px(x), cy = Py(y), ax = Mm(rx), ay = Mm(ry);
            float reach = MathF.Max(ax, ay);
            int x0 = Math.Max(0, (int)(cx - reach) - 1), x1 = Math.Min(S - 1, (int)(cx + reach) + 1);
            int y0 = Math.Max(0, (int)(cy - reach) - 1), y1 = Math.Min(S - 1, (int)(cy + reach) + 1);
            float c = MathF.Cos(turn), s = MathF.Sin(turn);
            for (int j = y0; j <= y1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    float dx = i + 0.5f - cx, dy = j + 0.5f - cy;
                    // (Turned as the canvas's rotate(-turn) in pixel space, y down.)
                    float lx = (dx * c - dy * s) / ax, ly = (dx * s + dy * c) / ay;
                    float r = MathF.Sqrt(lx * lx + ly * ly);
                    if (r >= 1) continue;
                    float f = r < 0.35f ? 1 - 0.18f * r / 0.35f : r < 0.65f ? 0.82f - 0.44f * (r - 0.35f) / 0.3f : 0.38f * (1 - (r - 0.65f) / 0.35f);
                    if (multiply)
                    {
                        int k = (i + j * S) * 3; float a = p.A * f;
                        Mul[k] *= 1 - a + a * p.R; Mul[k + 1] *= 1 - a + a * p.G; Mul[k + 2] *= 1 - a + a * p.B;
                    }
                    else Put(i + j * S, p, f);
                }
        }

        /// <summary>A coverage mask over a pixel box.</summary>
        sealed class Mask
        {
            public int X0, Y0, W, H;
            public float[] A = [];
        }

        Mask Box(IEnumerable<Vector2> pts, float pad)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in pts) { minX = MathF.Min(minX, p.X); maxX = MathF.Max(maxX, p.X); minY = MathF.Min(minY, p.Y); maxY = MathF.Max(maxY, p.Y); }
            int x0 = Math.Clamp((int)(minX - pad), 0, S - 1), x1 = Math.Clamp((int)(maxX + pad) + 1, 0, S - 1);
            int y0 = Math.Clamp((int)(minY - pad), 0, S - 1), y1 = Math.Clamp((int)(maxY + pad) + 1, 0, S - 1);
            var m = new Mask { X0 = x0, Y0 = y0, W = x1 - x0 + 1, H = y1 - y0 + 1 };
            m.A = new float[m.W * m.H];
            return m;
        }

        static void Blur(Mask m, float sigma)
        {
            if (sigma < 0.4f) return;
            // Three box passes each way: close to the canvas's Gaussian blur.
            int r = Math.Max(1, (int)MathF.Round((MathF.Sqrt(4 * sigma * sigma + 1) - 1) / 2));
            var tmp = new float[m.A.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int j = 0; j < m.H; j++)
                {
                    float sum = 0; int row = j * m.W;
                    for (int i = -r; i <= r; i++) sum += m.A[row + Math.Clamp(i, 0, m.W - 1)];
                    for (int i = 0; i < m.W; i++)
                    {
                        tmp[row + i] = sum / (2 * r + 1);
                        sum += m.A[row + Math.Min(m.W - 1, i + r + 1)] - m.A[row + Math.Max(0, i - r)];
                    }
                }
                for (int i = 0; i < m.W; i++)
                {
                    float sum = 0;
                    for (int j = -r; j <= r; j++) sum += tmp[Math.Clamp(j, 0, m.H - 1) * m.W + i];
                    for (int j = 0; j < m.H; j++)
                    {
                        m.A[j * m.W + i] = sum / (2 * r + 1);
                        sum += tmp[Math.Min(m.H - 1, j + r + 1) * m.W + i] - tmp[Math.Max(0, j - r) * m.W + i];
                    }
                }
            }
        }

        void Lay(Mask m, Func<float, float, Ink> paint)
        {
            for (int j = 0; j < m.H; j++)
                for (int i = 0; i < m.W; i++)
                {
                    float a = m.A[j * m.W + i];
                    if (a <= 0.002f) continue;
                    int x = m.X0 + i, y = m.Y0 + j;
                    Put(x + y * S, paint(x + 0.5f, y + 0.5f), MathF.Min(1, a));
                }
        }

        List<Vector2> ToPx(IReadOnlyList<Vector2> pts)
        {
            var o = new List<Vector2>(pts.Count);
            foreach (var p in pts) o.Add(new Vector2(Px(p.X), Py(p.Y)));
            return o;
        }

        /// <summary>Fill a closed outline (face metres) under a blur of <paramref name="blur"/> canvas pixels.</summary>
        public void Fill(IReadOnlyList<Vector2> outline, Func<float, float, Ink> paint, float blur = 0)
        {
            var pts = ToPx(outline);
            var m = Box(pts, blur * 3 + 2);
            int n = pts.Count;
            // 2 x 2 samples per pixel, even-odd, by scanlines.
            var xs = new List<float>();
            for (int j = 0; j < m.H; j++)
                for (int sub = 0; sub < 2; sub++)
                {
                    float y = m.Y0 + j + 0.25f + 0.5f * sub;
                    xs.Clear();
                    for (int a = 0, b = n - 1; a < n; b = a++)
                        if ((pts[a].Y > y) != (pts[b].Y > y)) xs.Add((pts[b].X - pts[a].X) * (y - pts[a].Y) / (pts[b].Y - pts[a].Y) + pts[a].X);
                    xs.Sort();
                    for (int q = 0; q + 1 < xs.Count; q += 2)
                    {
                        // Sub-columns at i + 0.25 and i + 0.75 inside [x0, x1).
                        int c0 = (int)MathF.Ceiling((xs[q] - m.X0) * 2 - 0.5f), c1 = (int)MathF.Ceiling((xs[q + 1] - m.X0) * 2 - 0.5f);
                        for (int c = Math.Max(0, c0); c < Math.Min(m.W * 2, c1); c++) m.A[j * m.W + (c >> 1)] += 0.25f;
                    }
                }
            Blur(m, blur);
            Lay(m, paint);
        }
        public void Fill(IReadOnlyList<Vector2> outline, Ink paint, float blur = 0) => Fill(outline, (_, _) => paint, blur);

        /// <summary>Stroke a path (face metres) <paramref name="width"/> metres wide, with round ends.</summary>
        public void Stroke(IReadOnlyList<Vector2> path, float width, Func<float, float, Ink> paint, float blur = 0)
        {
            var pts = ToPx(path);
            float hw = MathF.Max(0.35f, Mm(width) / 2);
            var m = Box(pts, hw + blur * 3 + 2);
            for (int j = 0; j < m.H; j++)
                for (int i = 0; i < m.W; i++)
                {
                    var p = new Vector2(m.X0 + i + 0.5f, m.Y0 + j + 0.5f);
                    float best = float.MaxValue;
                    for (int k = 0; k + 1 < pts.Count; k++)
                    {
                        var a = pts[k]; var ab = pts[k + 1] - a;
                        float t = ab.LengthSquared() > 0 ? Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0, 1) : 0;
                        best = MathF.Min(best, (p - (a + ab * t)).LengthSquared());
                    }
                    float d = MathF.Sqrt(best);
                    // (A line under a pixel wide covers part of it, as a canvas's does.)
                    float cover = Math.Clamp(hw + 0.5f - d, 0, 1) * MathF.Min(1, hw * 2);
                    m.A[j * m.W + i] = cover;
                }
            Blur(m, blur);
            Lay(m, paint);
        }
        public void Stroke(IReadOnlyList<Vector2> path, float width, Ink paint, float blur = 0) => Stroke(path, width, (_, _) => paint, blur);

        /// <summary>Multiply the base by a radial falloff round (x, y): <paramref name="at"/> gives the multiplier at a share of the way out.</summary>
        public void MultiplyRadial(float x, float y, float rx, float ry, Func<float, (float r, float g, float b)> at)
        {
            float cx = Px(x), cy = Py(y), ax = Mm(rx), ay = Mm(ry);
            for (int j = 0; j < S; j++)
                for (int i = 0; i < S; i++)
                {
                    float lx = (i + 0.5f - cx) / ax, ly = (j + 0.5f - cy) / ay;
                    var (r, g, b) = at(MathF.Min(1, MathF.Sqrt(lx * lx + ly * ly)));
                    int k = (i + j * S) * 3;
                    Mul[k] *= r; Mul[k + 1] *= g; Mul[k + 2] *= b;
                }
        }

        /// <summary>A gradient along the line from a to b (face metres), between stops.</summary>
        public Func<float, float, Ink> Across(Vector2 a, Vector2 b, params (float at, Ink ink)[] stops)
        {
            var pa = new Vector2(Px(a.X), Py(a.Y)); var ab = new Vector2(Px(b.X), Py(b.Y)) - pa;
            float l2 = MathF.Max(1e-6f, ab.LengthSquared());
            return (x, y) =>
            {
                float t = Math.Clamp((new Vector2(x, y) - pa).Dot(ab) / l2, 0, 1);
                if (t <= stops[0].at) return stops[0].ink;
                for (int k = 1; k < stops.Length; k++)
                    if (t <= stops[k].at)
                    {
                        float f = (t - stops[k - 1].at) / MathF.Max(1e-6f, stops[k].at - stops[k - 1].at);
                        Ink p = stops[k - 1].ink, q = stops[k].ink;
                        return new Ink(p.R + (q.R - p.R) * f, p.G + (q.G - p.G) * f, p.B + (q.B - p.B) * f, p.A + (q.A - p.A) * f);
                    }
                return stops[^1].ink;
            };
        }
    }

    static float Smooth(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static Func<float> Seeded(int seed)
    {
        uint state = (uint)seed == 0 ? 1 : (uint)seed;
        return () => { state = state * 1664525 + 1013904223; return state / 4294967296f; };
    }

    /// <summary>
    /// The measured face the painting is drawn from (the web build's head plan): the eyes' openings
    /// and their lids' edges, the nose, the mouth, the sides of the face and the brows' path.
    /// </summary>
    sealed class Face
    {
        public float EyeX, EyeY, EyeZ, OpenY, A;
        public Func<float, float> UpperRim = _ => 0, LowerRim = _ => 0;
        public float NoseY, MouthY, LipLow, CheekX, JawX;
        public Vector2 BrowInner, BrowPeak, BrowTail;
        public float BrowRadius;
    }

    static Face Measure(ShapedPerson person)
    {
        var look = person.Look;
        bool fem = look.Feminine;
        var asset = person.Human.Asset; var P = person.Human.Positions;
        var faceW = asset.FaceSkin();
        var f = new Face { EyeX = MathF.Abs(person.EyeL.X), EyeY = person.EyeL.Y, EyeZ = person.EyeL.Z };
        // The opening: its loop of vertices round the left eye, as rims over and under its middle.
        var loop = asset.Landmarks.TryGetValue("eyeLoopL", out var l1) ? l1 : asset.Landmarks["eyeLidL"];
        float lo = float.MaxValue, hi = float.MinValue, ySum = 0;
        foreach (var v in loop) { lo = MathF.Min(lo, MathF.Abs(P[v * 3])); hi = MathF.Max(hi, MathF.Abs(P[v * 3])); ySum += P[v * 3 + 1]; }
        f.OpenY = ySum / loop.Length;
        float mid = (lo + hi) / 2;
        f.A = (hi - lo) / 2;
        var upper = new List<Vector2>(); var lower = new List<Vector2>();
        foreach (var v in loop)
        {
            var q = new Vector2(MathF.Abs(P[v * 3]) - f.EyeX, P[v * 3 + 1] - f.OpenY);
            (q.Y >= 0 ? upper : lower).Add(q);
        }
        Func<float, float> Rim(List<Vector2> pts, float sign)
        {
            pts.Sort((p, q) => p.X.CompareTo(q.X));
            if (pts.Count == 0) return _ => sign * f.A * 0.4f;
            return lx =>
            {
                if (lx <= pts[0].X) return pts[0].Y;
                for (int i = 1; i < pts.Count; i++)
                    if (lx <= pts[i].X) { float t = (lx - pts[i - 1].X) / MathF.Max(1e-6f, pts[i].X - pts[i - 1].X); return pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * t; }
                return pts[^1].Y;
            };
        }
        f.UpperRim = Rim(upper, 1); f.LowerRim = Rim(lower, -1);
        _ = mid;
        // The tip of the nose: the face's front-most point down the middle under the eyes.
        float tipZ = float.MinValue, tipY = f.EyeY - 0.04f;
        for (int v = 0; v < asset.Welded; v++)
        {
            float x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
            if (MathF.Abs(x) < 0.006f && y < f.EyeY - 0.012f && y > f.EyeY - 0.075f && z > tipZ && faceW[v] > 0.2f) { tipZ = z; tipY = y; }
        }
        f.NoseY = tipY - 0.006f;
        var lip = asset.Landmarks["lipLoop"];
        float my = 0, lipLo = float.MaxValue;
        foreach (var v in lip) { my += P[v * 3 + 1] / lip.Length; lipLo = MathF.Min(lipLo, P[v * 3 + 1]); }
        f.MouthY = my;
        f.LipLow = MathF.Min(lipLo, my) - (fem ? 0.009f : 0.007f);
        // The sides of the face, measured on its front half at the cheek and at the jaw.
        float Side(float y0, float y1)
        {
            float best = 0;
            for (int v = 0; v < asset.Welded; v++)
            {
                float y = P[v * 3 + 1];
                if (y < y0 || y > y1 || faceW[v] < 0.3f || P[v * 3 + 2] < f.EyeZ - 0.05f) continue;
                best = MathF.Max(best, MathF.Abs(P[v * 3]));
            }
            return best;
        }
        f.CheekX = MathF.Max(0.04f, Side(f.EyeY - 0.035f, f.EyeY - 0.02f));
        f.JawX = MathF.Max(0.03f, Side(f.MouthY - 0.006f, f.MouthY + 0.004f));
        // The brow's path (headplan's browPath): from the eye, out to the brow's measured reach.
        float browWeight = (float)Bone.Tri(look.BrowWeight, 0.6, 1, 1.5) * (fem ? 1.12f : 1.18f);
        float arch = (float)Bone.Tri(look.BrowArch, -0.003, 0.0015, 0.006);
        f.BrowRadius = (fem ? 0.003f : 0.0038f) * browWeight;
        float ex = f.EyeX, ey = f.EyeY;
        float browOut = ex + 0.03f;
        if (asset.Landmarks.TryGetValue("browL", out var bl) && bl.Length > 0) { browOut = 0; foreach (var v in bl) browOut = MathF.Max(browOut, MathF.Abs(P[v * 3])); }
        float lidTop = ey + person.EyeRadius * 0.62f;
        float tailX = MathF.Min(browOut - 0.002f, ex + (fem ? 0.0225f : 0.0215f));
        f.BrowInner = new Vector2(ex - (fem ? 0.0185f : 0.0198f), fem ? lidTop + 0.0123f : ey + 0.0128f);
        f.BrowPeak = new Vector2(ex + (fem ? 0.008f : 0.002f), (fem ? lidTop + 0.0178f : ey + 0.0155f) + arch * 0.7f);
        f.BrowTail = new Vector2(tailX, (fem ? lidTop + 0.0122f : ey + 0.0132f) + arch * 0.3f);
        return f;
    }

    /// <summary>Paint a person's face.</summary>
    public static FacePainting Paint(ShapedPerson person)
    {
        using var lap = Prof.Lap("face paint");
        var look = person.Look;
        bool fem = look.Feminine;
        var face = Measure(person);
        var cv = new Canvas(-0.1f, face.EyeY + 0.075f, 0.2f);
        var skinTone = SkinPaint.SkinTone(look.Skin);
        float[] skin = [skinTone.R, skinTone.G, skinTone.B];
        float sum = skin[0] + skin[1] + skin[2];
        bool dark = sum < 0.5f;
        float depth = Math.Clamp((0.45f - sum / 3) / 0.33f, 0, 1);
        float ring = 1 - 0.6f * depth;
        float pale = Math.Clamp((sum / 3 - 0.45f) / 0.2f, 0, 1);
        float soft = fem ? 1 - 0.15f * pale : 1;
        // (Seeded by the face alone: a new skin or hair colour repaints the same strokes.)
        var random = Seeded((int)MathF.Round(face.EyeX * 1e6f));

        string linerStyle = look.Text("linerStyle", "classic"), linerColor = look.Text("linerColor");
        string shadowStyle = look.Text("shadowStyle", "none"), shadowColor = look.Text("shadowColor", "#8a6a5a");
        float shadowAmount = (float)(look.Slider("shadowAmount") ?? 0);
        string blushColor = look.Text("blushColor"), browShape = look.Text("browShape", "natural"), browColorHex = look.Text("browColor");
        float contour = (float)(look.Slider("contour") ?? 0);
        float linerAmount = linerStyle == "none" ? 0 : (float)look.Liner;
        bool linerOver = linerStyle != "none" && (linerColor != "" || linerStyle != "classic");
        var linerTone = Hex.Linear(linerColor != "" ? linerColor : fem ? "#1e120c" : "#2e1e15");

        Ink Mult(float r, float g, float b, float a = 1) => new(Math.Clamp(r, 0, 2), Math.Clamp(g, 0, 2), Math.Clamp(b, 0, 2), Math.Clamp(a, 0, 1));
        Ink Toward(Color c, float a = 1, float darken = 1) => Mult(c.R / MathF.Max(skin[0], 0.02f) * darken, c.G / MathF.Max(skin[1], 0.02f) * darken, c.B / MathF.Max(skin[2], 0.02f) * darken, a);
        Ink InkOf(Color c, float a = 1, float darken = 1) => new(c.R * darken, c.G * darken, c.B * darken, Math.Clamp(a, 0, 1));
        float deep = dark ? 1.1f : 1;
        Ink Warm(float a) => Mult(1 + 0.05f * deep, 1 - 0.1f * deep, 1 - 0.1f * deep, a);
        Ink Cool(float a) => dark ? Mult(0.96f, 0.94f, 0.94f, a) : Mult(0.93f, 0.93f, 0.985f, a);
        Ink Lift(float a, float by = 1.09f) => Mult(by + (dark ? 0.03f : 0), by + (dark ? 0.01f : 0), by - (dark ? 0.02f : 0) - 0.01f, a);
        Ink Shade(float a, float by = 0.88f)
        {
            float v = dark ? by - 0.03f : by;
            return dark ? Mult(v * 1.02f, v * 0.92f, v * 0.9f, a) : Mult(v, v * 0.95f, v * 0.95f, a);
        }
        void Spot(float x, float y, float rx, float ry, Ink p, float turn = 0) => cv.Spot(x, y, rx, ry, p, turn);

        float eyeX = face.EyeX, eyeY = face.EyeY, openY = face.OpenY, a = face.A, noseY = face.NoseY, mouthY = face.MouthY;
        float fw = fem ? 1 : 1.06f;
        float cheekX = face.CheekX, jawX = face.JawX;

        // ---- Tone: warm where blood is close, cool and deeper where skin is thin over shadow.
        foreach (float s in new[] { 1f, -1f })
        {
            Spot(s * 0.037f, eyeY - 0.03f, 0.026f, 0.02f, fem ? Warm(0.65f) : Mult(1.07f, 0.97f, 1.0f, 0.6f));
            Spot(s * 0.056f * fw, eyeY + 0.016f, 0.013f, 0.026f, Shade(0.6f, 0.85f));
            Spot(s * (eyeX - 0.001f), openY - 0.0115f, 0.013f, 0.0045f, Cool(0.1f), s * 0.12f);
            Spot(s * (eyeX - 0.01f), openY - 0.0095f, 0.006f, 0.0035f, Shade(0.1f, 0.92f), s * 0.5f);
            if (fem)
            {
                Spot(s * (eyeX + 0.001f), openY - 0.0105f, 0.015f, 0.0065f, Lift((0.4f - 0.2f * depth) * 0.5f, 1.08f), s * 0.1f);
                Spot(s * jawX * 0.92f, mouthY + 0.002f, 0.012f, 0.02f, Cool(0.15f), s * -0.25f);
                Spot(s * cheekX * 0.82f, noseY - 0.004f, 0.013f, 0.017f, Shade(0.12f, 0.9f), s * -0.45f);
            }
            Spot(s * 0.056f * fw, eyeY + 0.02f, 0.012f, 0.022f, Shade(0.35f, 0.9f));
            if (fem) Spot(s * jawX * 0.95f, mouthY - 0.019f, 0.018f, 0.01f, Shade(0.4f * soft, 0.88f), s * 0.5f);
            else Spot(s * jawX * 0.85f, mouthY - 0.036f, 0.03f, 0.01f, Shade(0.25f, 0.88f), s * 0.5f);
        }
        Spot(0, noseY + 0.001f, 0.009f, 0.008f, Warm(0.55f));
        Spot(0, mouthY - 0.027f, 0.013f, 0.008f, Warm(0.35f));
        if (!fem)
        {
            // Where a beard would grow, even shaved, skin is a little grey-blue; under the chin it turns away.
            Spot(0, mouthY + 0.011f, 0.02f, 0.007f, Cool(0.08f));
            Spot(0, mouthY - 0.03f, 0.026f, 0.016f, Cool(0.08f));
            Spot(0, mouthY - 0.05f, 0.034f, 0.008f, Shade(0.75f, 0.8f));
        }

        // ---- Planes: light on the brow, the bridge and tip of the nose, the cheekbones, the chin; shade
        // beside the nose, in the corners of the eyes, under the nose and the lower lip.
        Spot(0, eyeY + 0.04f, 0.03f, 0.026f, Lift(0.75f * soft, 1.1f));
        foreach (float s in new[] { 1f, -1f })
        {
            Spot(s * 0.029f, eyeY + 0.025f, 0.017f, 0.0055f, Lift(0.45f * (1 - 0.5f * depth), 1.07f), s * -0.05f);
            if (fem) Spot(s * 0.035f, eyeY - 0.021f, 0.017f, 0.009f, Lift(dark ? 0.6f : 0.9f, 1.13f), s * 0.25f);
            else Spot(s * 0.04f, eyeY - 0.022f, 0.02f, 0.014f, Lift(dark ? 0.35f : 0.5f, 1.07f), s * 0.2f);
            Spot(s * 0.0105f, eyeY - 0.006f, 0.0065f, 0.016f, Shade(0.2f, 0.93f));
            Spot(s * (eyeX - a * 1.02f), openY + 0.0035f, 0.0055f, 0.0075f, Shade(0.6f * ring, 0.84f));
            Spot(s * (eyeX - 0.006f), openY + 0.0115f, 0.0115f, 0.0045f, Shade(0.45f * ring, 0.88f), s * 0.2f);
            Spot(s * (eyeX + 0.001f), openY + 0.0088f, 0.0175f, 0.0072f, Shade(0.75f * ring, 0.8f), s * -0.08f);
            Spot(s * (eyeX + 0.01f), openY + 0.0015f, 0.007f, 0.009f, Shade(0.3f * ring, 0.88f));
            Spot(s * (eyeX + 0.002f), openY + 0.004f, 0.021f, 0.012f, Shade((fem ? 0.4f : 0.42f) * ring, 0.86f), s * -0.05f);
            Spot(s * (fem ? 0.0112f : 0.0158f), noseY + 0.0016f, fem ? 0.0032f : 0.0038f, fem ? 0.0052f : 0.006f, fem ? Shade(0.3f, 0.9f) : Shade(0.25f, 0.9f), s * 0.4f);
            Spot(s * 0.019f, mouthY + 0.0115f, 0.0032f, 0.0105f, Shade(0.3f, 0.9f), s * 0.45f);
            Spot(s * (fem ? 0.011f : 0.0098f), (eyeY + noseY) / 2 + (fem ? 0 : 0.002f), fem ? 0.007f : 0.0055f, (eyeY - noseY) / (fem ? 2.2f : 1.8f), Shade(fem ? 0.1f : 0.7f, fem ? 0.96f : 0.86f), s * (fem ? 0 : 0.1f));
        }
        if (fem) Spot(0, (eyeY + noseY) / 2 + 0.002f, 0.0035f, (eyeY - noseY) / 2.4f, Lift(dark ? 0.4f : 0.5f, 1.08f));
        else Spot(0, (eyeY + noseY) / 2 + 0.002f, 0.0032f, (eyeY - noseY) / 2.2f, Lift(dark ? 0.45f : 0.7f, 1.12f));
        Spot(0, noseY + 0.004f, fem ? 0.0034f : 0.0045f, fem ? 0.0028f : 0.0036f, Lift(fem ? 0.6f * soft : 0.8f, fem ? 1.14f : 1.26f));
        if (!fem) Spot(0.0006f, noseY + 0.0052f, 0.0022f, 0.0017f, Lift(0.9f, 1.3f));
        Spot(0, noseY - 0.0098f, 0.0085f, 0.003f, Shade(fem ? 0.35f : 0.55f, 0.87f));
        if (!fem)
        {
            Spot(0, noseY - 0.0012f, 0.0085f, 0.0022f, Shade(0.6f, 0.7f));
            foreach (float s in new[] { 1f, -1f })
            {
                Spot(s * 0.0066f, noseY - 0.0004f, 0.0036f, 0.0016f, Shade(0.6f, 0.6f), s * 0.3f);
                // The crease round the back of each wing, curving from its top down to the cheek.
                var crease = new List<Vector2>();
                for (int i = 0; i <= 16; i++)
                {
                    float t = -1.25f + 2.2f * i / 16;
                    crease.Add(new Vector2(s * 0.0146f + s * MathF.Cos(t) * 0.0056f, noseY + 0.003f + MathF.Sin(t) * 0.0056f * 1.05f));
                }
                cv.Stroke(crease, 0.0011f, Shade(0.2f, 0.75f), 1.6f);
            }
        }
        Spot(0, (noseY + mouthY) / 2 + 0.0005f, 0.0105f, (noseY - mouthY) / 2.4f, Shade(dark ? 0.5f : 0.35f, 0.9f));
        if (!fem)
        {
            Spot(0, (noseY + mouthY) / 2 + 0.001f, 0.0022f, (noseY - mouthY) / 2.8f, Shade(0.55f, 0.88f));
            foreach (float s in new[] { 1f, -1f }) Spot(s * 0.0042f, (noseY + mouthY) / 2 + 0.0005f, 0.0013f, (noseY - mouthY) / 2.8f, Lift(0.5f, 1.1f), s * -0.12f);
        }
        Spot(0, face.LipLow - 0.002f, 0.0115f, 0.0055f, Shade(0.45f, 0.88f));
        if (fem)
        {
            Spot(0, mouthY - 0.024f, 0.011f, 0.0075f, Lift(dark ? 0.2f : 0.35f * soft, 1.08f));
            foreach (float s in new[] { 1f, -1f }) Spot(s * 0.03f, eyeY - 0.024f, 0.024f, 0.016f, Warm(0.3f + 0.4f * pale), s * 0.2f);
            Spot(0, noseY + 0.012f, 0.02f, 0.008f, Warm(0.2f + 0.3f * pale));
            Spot(0, noseY + 0.002f, 0.007f, 0.006f, Warm(0.25f + 0.2f * pale));
            foreach (float s in new[] { 1f, -1f }) Spot(s * 0.033f, eyeY - 0.028f, 0.02f, 0.014f, Mult(1.12f, 0.9f, 0.92f, 0.45f + 0.35f * pale - 0.15f * depth), s * 0.2f);
            Spot(0, noseY + 0.003f, 0.0075f, 0.0055f, Mult(1.1f, 0.9f, 0.92f, 0.4f + 0.3f * pale));
        }
        else
        {
            Spot(0, mouthY - 0.032f, 0.014f, 0.01f, Lift(dark ? 0.25f : 0.3f, 1.06f));
            foreach (float s in new[] { 1f, -1f }) Spot(s * 0.034f, eyeY - 0.03f, 0.024f, 0.018f, Mult(1.09f, 0.93f, 0.92f, 0.25f + 0.45f * pale - 0.15f * depth), s * 0.2f);
            Spot(0, noseY + 0.003f, 0.008f, 0.006f, Mult(1.08f, 0.93f, 0.93f, 0.3f + 0.3f * pale));
        }
        if (depth > 0.5f)
        {
            // On the deepest skin the light planes need help to read at all.
            float k = (depth - 0.5f) / 0.5f;
            Ink Glow(float amount, float by) => Mult(by * 1.03f, by, by * 0.94f, amount * k);
            // (Held to a soft lift: stronger, the planes under the eyes read as pale bands, lighter than the neck.)
            Spot(0, eyeY + 0.035f, 0.03f, 0.022f, Glow(1, 1.1f));
            foreach (float s in new[] { 1f, -1f })
            {
                Spot(s * 0.034f, eyeY - 0.02f, 0.022f, 0.013f, Glow(1, 1.1f), s * 0.25f);
                Spot(s * 0.033f, eyeY - 0.03f, 0.024f, 0.017f, Mult(1.08f, 0.96f, 0.93f, 0.5f * k), s * 0.2f);
                Spot(s * cheekX * 1.15f, (eyeY + mouthY) / 2, 0.02f, 0.06f, Mult(0.86f, 0.8f, 0.78f, 0.7f * k));
            }
            Spot(0, (eyeY + noseY) / 2 + 0.002f, 0.0042f, (eyeY - noseY) / 2.3f, Glow(0.9f, 1.1f));
            Spot(0, noseY + 0.004f, 0.005f, 0.0035f, Glow(0.9f, 1.12f));
            Spot(0, mouthY - 0.027f, 0.012f, 0.008f, Glow(0.8f, 1.14f));
        }
        foreach (float s in new[] { 1f, -1f })
        {
            Spot(s * 0.028f, (eyeY + mouthY) / 2 - 0.004f, 0.03f, 0.03f, Mult(1.08f, 0.93f, 0.91f, 0.4f + 0.5f * pale), s * 0.1f);
            Spot(s * 0.055f * fw, eyeY + 0.01f, 0.014f, 0.03f, Shade(0.25f, 0.92f));
        }
        Spot(0, mouthY - 0.002f, 0.018f, 0.012f, Mult(1.04f, 0.96f, 0.95f, 0.3f + 0.3f * pale));
        if (pale > 0) Spot(0, (eyeY + mouthY) / 2, 0.024f, 0.045f, Mult(0.96f, 0.93f, 0.92f, 0.7f * pale));

        // ---- Blush: in its own colour over the skin, or as a warmth of the skin.
        float blush = (float)look.Blush;
        if (blush > 0.02f && blushColor != "")
        {
            var tone = Hex.Linear(blushColor);
            cv.OnOver = true;
            foreach (float s in new[] { 1f, -1f }) Spot(s * 0.036f, eyeY - 0.026f, 0.022f, 0.016f, InkOf(tone, 0.12f + blush * 0.42f), s * 0.25f);
            Spot(0, noseY + 0.002f, 0.007f, 0.005f, InkOf(tone, blush * 0.18f));
            cv.OnOver = false;
        }
        else if (blush > 0.02f)
        {
            foreach (float s in new[] { 1f, -1f }) Spot(s * 0.036f, eyeY - 0.026f, 0.021f, 0.015f, Mult(1.1f, 0.8f, 0.8f, (fem ? 0.22f : 0.08f) + blush * 0.5f), s * 0.25f);
            Spot(0, noseY + 0.002f, 0.007f, 0.005f, Mult(1.06f, 0.84f, 0.86f, blush * 0.3f));
        }

        // ---- Contour.
        if (contour > 0.01f)
        {
            float k = contour;
            Ink Sculpt(float amount) => dark ? Mult(0.84f, 0.76f, 0.72f, amount) : Mult(0.86f, 0.78f, 0.74f, amount);
            foreach (float s in new[] { 1f, -1f })
            {
                Spot(s * cheekX * 0.8f, noseY - 0.006f, 0.02f, 0.006f, Sculpt(0.75f * k), s * -0.45f);
                Spot(s * 0.055f * fw, eyeY + 0.03f, 0.012f, 0.02f, Sculpt(0.5f * k));
                Spot(s * 0.0105f, (eyeY + noseY) / 2, 0.0035f, (eyeY - noseY) / 2.4f, Sculpt(0.45f * k));
                Spot(s * jawX * 0.9f, mouthY - 0.03f, 0.022f, 0.008f, Sculpt(0.5f * k), s * 0.45f);
                Spot(s * 0.036f, eyeY - 0.018f, 0.016f, 0.006f, Lift(0.6f * k, 1.12f), s * 0.3f);
            }
            Spot(0, (eyeY + noseY) / 2 + 0.002f, 0.0032f, (eyeY - noseY) / 2.3f, Lift(0.6f * k, 1.12f));
        }

        var eyesLap = Prof.Lap("face: eyes");
        // ---- Eyes.
        float liner = fem ? 0.55f + 0.45f * linerAmount : 0.4f + 0.3f * linerAmount;
        foreach (float s in new[] { 1f, -1f })
        {
            Vector2 At(float lx, float ly) => new(s * (eyeX + lx), openY + ly);
            float Rim(float lx) => face.UpperRim(lx);
            float Lower(float lx) => face.LowerRim(lx);
            float edge = a * (fem ? 0.95f : 0.9f);
            const int steps = 32;
            List<Vector2> Trace(Func<float, Vector2> fn, List<Vector2>? onto = null)
            {
                var o = onto ?? new List<Vector2>();
                for (int i = 0; i <= steps; i++) o.Add(fn(i / (float)steps));
                return o;
            }
            float LxAt(float u) => -edge + 2 * edge * u;

            // The lid from lashes to fold: a soft warm shadow, deepest at the outer corner.
            var lidTone = fem ? Mult(0.78f, 0.68f, 0.68f, (0.55f + 0.3f * linerAmount) * ring) : Mult(0.78f, 0.7f, 0.67f, 0.3f * ring);
            var lidShape = Trace(u => At(LxAt(u), Rim(LxAt(u))));
            Trace(u => At(LxAt(1 - u) * 1.06f, Rim(LxAt(1 - u)) + 0.0052f + 0.0014f * (1 - u)), lidShape);
            cv.Fill(lidShape, lidTone, 5);
            Spot(s * (eyeX + a * 0.85f), openY + Rim(a * 0.85f) * 0.6f, 0.007f, 0.0045f, Mult(0.74f, 0.62f, 0.6f, fem ? 0.25f + 0.3f * linerAmount : 0.2f), s * 0.3f);

            // Eyeshadow, in its own colour, over the lid from the lashes up into the socket.
            if (shadowStyle != "none" && shadowAmount > 0.01f)
            {
                var tone = Hex.Linear(shadowColor);
                float k = shadowAmount;
                List<Vector2> Lid(float from, float to, float outw = 1.06f)
                {
                    var o = Trace(u => At(LxAt(u), Rim(LxAt(u)) + from));
                    return Trace(u => At(LxAt(1 - u) * outw, Rim(LxAt(1 - u)) + from + (to - from) * MathF.Pow(MathF.Sin(MathF.PI * (0.06f + 0.88f * u)), 0.55f) + 0.0012f * MathF.Sin(MathF.PI * u)), o);
                }
                Func<float, float, Ink> AcrossLid(float i0, float m0, float o0) => cv.Across(At(-edge, 0), At(edge * 1.1f, 0), (0, InkOf(tone, i0 * k)), (0.5f, InkOf(tone, m0 * k)), (1, InkOf(tone, o0 * k)));
                List<Vector2> Line(float from, float to, Func<float, float> ly) => Trace(u => { float lx = from + (to - from) * u; return At(lx, ly(lx) + 0); });
                cv.OnOver = true;
                switch (shadowStyle)
                {
                    case "wash": cv.Fill(Lid(-0.0004f, 0.0105f, 1.1f), AcrossLid(0.55f, 0.7f, 0.75f), 5); break;
                    case "crease":
                        cv.Stroke(Trace(u => { float lx = -edge * 0.6f + 1.6f * edge * u; return At(lx, Rim(lx) + 0.0074f + 0.0012f * MathF.Sin(MathF.PI * u)); }), 0.0032f, AcrossLid(0.25f, 0.8f, 0.95f), 4);
                        break;
                    case "halo": cv.Fill(Lid(-0.0004f, 0.0105f, 1.1f), AcrossLid(0.85f, 0.15f, 0.9f), 5); break;
                    case "smoky":
                        cv.Fill(Lid(-0.0004f, 0.0122f, 1.16f), AcrossLid(0.5f, 0.75f, 0.92f), 6);
                        cv.Stroke(Line(-a * 0.5f, MathF.Min(a, edge), lx => Lower(lx) - 0.0016f), 0.0026f, AcrossLid(0, 0.35f, 0.6f), 4);
                        break;
                    case "cut":
                        cv.Fill(Lid(-0.0004f, 0.0066f), AcrossLid(0.35f, 0.45f, 0.5f), 1.6f);
                        cv.Stroke(Trace(u => { float lx = -edge * 0.75f + 1.85f * edge * u; return At(lx, Rim(lx) + 0.0076f + 0.0014f * MathF.Sin(MathF.PI * u)); }), 0.0016f, AcrossLid(0.4f, 0.9f, 0.95f), 0);
                        break;
                }
                cv.OnOver = false;
            }

            // The fold of the lid, a soft line above the lashes; the socket between it and the brow.
            cv.Stroke(Trace(u => { float lx = -edge * 0.7f + 1.45f * edge * u; return At(lx, Rim(lx) + (fem ? 0.0036f : 0.0042f) + 0.0007f * MathF.Sin(MathF.PI * u)); }),
                fem ? 0.0008f : 0.0011f, fem ? Mult(0.62f, 0.5f, 0.48f, 0.45f) : Mult(0.66f, 0.52f, 0.48f, 0.35f), fem ? 1.8f : 2.4f);
            var socketShape = Trace(u => At(LxAt(u) * 1.05f, Rim(LxAt(u)) + 0.0044f));
            Trace(u => At(LxAt(1 - u) * 1.12f, Rim(LxAt(1 - u)) + 0.0095f + 0.001f * u), socketShape);
            cv.Fill(socketShape, fem ? Mult(0.86f, 0.76f, 0.74f, 0.42f * ring) : Mult(0.84f, 0.74f, 0.7f, 0.28f * ring), 6);

            // The upper lash line: hair-fine at the inner half, building over the outer third, a short flick.
            float Weight(float u) => fem ? (0.0002f + 0.0019f * MathF.Pow(u, 2.4f)) * (0.8f + 0.3f * liner) : 0.0006f + 0.001f * MathF.Pow(u, 1.2f);
            float reachOut = fem ? edge : edge * 0.9f, reachIn = fem ? a * 0.72f : a * 0.55f;
            float LinerAt(float u) => -reachIn + (reachOut + reachIn) * u;
            var lash = Trace(u => At(LinerAt(u), Rim(LinerAt(u)) + Weight(u) * MathF.Min(1, 0.25f + u * 3) * MathF.Min(1, 0.25f + (1 - u) / 0.18f)));
            lash.Add(At(fem ? edge * (1.08f + 0.06f * linerAmount) : reachOut * 0.98f, fem ? Rim(edge * 0.97f) + 0.0014f + 0.0006f * linerAmount : Rim(reachOut) + 0.0002f));
            Trace(u => At(LinerAt(1 - u), Rim(LinerAt(1 - u)) - 0.0004f), lash);
            var brown = Hex.Linear(fem ? "#1e120c" : "#3e281c");
            cv.Fill(lash, fem ? cv.Across(At(-a * 0.72f, 0), At(edge, 0), (0, Toward(brown, 0)), (0.35f, Toward(brown, 0.45f)), (0.7f, Toward(brown, 0.95f))) : (_, _) => Toward(brown, 0.6f), fem ? 1.2f : 1.8f);

            // Liner styles and liner colours, in the liner's own colour over the skin.
            if (linerOver)
            {
                float k = 0.45f + 0.55f * (float)look.Liner;
                List<Vector2> UpperLine(float wide, float wingOut, float wingUp)
                {
                    var o = Trace(u => At(LinerAt(u), Rim(LinerAt(u)) + (0.0002f + (0.0008f + 0.0016f * MathF.Pow(u, 1.6f)) * wide) * MathF.Min(1, 0.3f + u * 3)));
                    o.Add(At(edge * (1 + wingOut), Rim(edge * 0.97f) + 0.0004f + wingUp));
                    return Trace(u => At(LinerAt(1 - u), Rim(LinerAt(1 - u)) - 0.0003f), o);
                }
                var ink = InkOf(linerTone, k);
                cv.OnOver = true;
                switch (linerStyle)
                {
                    case "tight": cv.Fill(UpperLine(0.55f, 0.02f, 0), ink, 0.9f); break;
                    case "wing": cv.Fill(UpperLine(1.3f, 0.42f, 0.0052f), ink, 0.9f); break;
                    case "graphic":
                        cv.Fill(UpperLine(2.1f, 0.55f, 0.0068f), ink, 0.9f);
                        cv.Stroke(Trace(u => { float lx = -edge * 0.3f + 1.55f * edge * u; return At(lx, Rim(lx) + 0.0058f + 0.0012f * MathF.Sin(MathF.PI * u) + 0.0012f * u); }), 0.0009f, ink, 0.9f);
                        break;
                    case "lower":
                        cv.Fill(UpperLine(0.7f, 0.04f, 0), ink, 0.9f);
                        cv.Stroke(Trace(u => { float lx = -a * 0.55f + (MathF.Min(a * 0.98f, edge * 0.97f) + a * 0.55f) * u; return At(lx, Lower(lx) - 0.0009f); }), 0.0011f, InkOf(linerTone, k * 0.9f), 0.9f);
                        break;
                    default: cv.Fill(UpperLine(1, 0.1f, 0.0016f), ink, 0.9f); break;
                }
                cv.OnOver = false;
            }

            // The rim of the lower lid, a fine darker line under it, the lower lashes' smudge.
            cv.Stroke(Trace(u => { float lx = -a * 0.8f + (MathF.Min(a * 0.92f, edge * 0.97f) + a * 0.8f) * u; return At(lx, Lower(lx) - 0.0009f); }),
                0.0012f, dark ? Mult(0.8f, 0.7f, 0.68f, fem ? 0.35f : 0.15f) : Mult(0.78f, 0.66f, 0.64f, fem ? 0.35f : 0.15f), 1.2f);
            cv.Stroke(Trace(u => { float lx = -a * 0.35f + (MathF.Min(a * 0.98f, edge * 0.95f) + a * 0.35f) * u; return At(lx, Lower(lx) - 0.0009f - 0.0003f * u); }),
                0.0005f, Mult(0.42f, 0.32f, 0.3f, (fem ? 0.2f : 0.14f) + 0.2f * linerAmount * (fem ? 1 : 0.3f)), 0.8f);
            cv.Stroke(Trace(u => { float lx = -a * 0.4f + (MathF.Min(a * 0.96f, edge * 0.97f) + a * 0.4f) * u; return At(lx, Lower(lx) - 0.0008f + 0.0003f * u); }),
                fem ? 0.0015f : 0.0008f, cv.Across(At(-a * 0.4f, 0), At(MathF.Min(a, edge), 0), (0, Mult(0.5f, 0.4f, 0.38f, 0)), (0.45f, Mult(0.5f, 0.4f, 0.38f, fem ? 0.22f : 0.18f)), (1, Mult(0.45f, 0.36f, 0.34f, fem ? 0.36f : 0.25f))), 2.2f);
            if (fem)
                cv.Stroke(Trace(u => { float lx = -a * 0.1f + (MathF.Min(a, edge) + a * 0.1f) * u; return At(lx, Lower(lx) - 0.0019f); }), 0.0026f,
                    cv.Across(At(0, 0), At(a * 1.05f, 0), (0, Mult(0.72f, 0.62f, 0.62f, 0)), (0.5f, Mult(0.78f, 0.68f, 0.66f, 0.12f + 0.2f * linerAmount)), (1, Mult(0.74f, 0.64f, 0.62f, 0.2f + 0.25f * linerAmount))), 4);
            // The pink of the inner corner.
            Spot(s * (eyeX - a * 1.0f), openY + (Rim(-edge) + Lower(-edge)) / 2 - 0.0002f, 0.0014f, 0.0011f, Mult(1.08f, 0.8f, 0.8f, 0.6f));
        }

        eyesLap.Dispose();
        var browsLap = Prof.Lap("face: brows");
        // ---- Brows: a soft base, then hairs. Inner hairs stand up; outer hairs lie along the brow.
        var hairC = Hex.Linear(look.HairColor);
        var browC = fem ? new Color(hairC.R * 0.45f + 0.0165f, hairC.G * 0.45f + 0.0099f, hairC.B * 0.45f + 0.0066f)
                        : new Color(hairC.R * 0.58f + 0.0084f, hairC.G * 0.58f + 0.005f, hairC.B * 0.58f + 0.0034f);
        {
            float Lum(Color c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;
            float cap = (fem ? 0.24f : 0.3f) * Lum(skinTone), over = Lum(browC);
            if (over > cap) browC *= cap / over;
            browC.A = 1;
        }
        var inner = face.BrowInner; var peak = face.BrowPeak; var tail = face.BrowTail;
        float flat = (inner.Y + tail.Y) / 2;
        if (browShape == "straight") peak.Y = flat + (peak.Y - flat) * 0.25f;
        else if (browShape == "arched") peak.Y += 0.0028f;
        else if (browShape == "angled") { peak.X = inner.X + (tail.X - inner.X) * 0.72f; peak.Y += 0.0008f; }
        float fullness = browShape == "thin" ? 0.55f : browShape == "full" ? 1.35f : 1;
        Color? browInk = browColorHex != "" ? Hex.Linear(browColorHex) : null;
        Ink BrowPaint(float alpha, float darken = 1) => browInk is { } bi ? InkOf(bi, alpha * 0.8f, darken) : Toward(browC, alpha, darken);
        if (browShape != "none")
        {
            cv.OnOver = browInk is not null;
            float radius = face.BrowRadius;
            foreach (float s in new[] { 1f, -1f })
            {
                Vector2 Point(float t)
                {
                    if (browShape == "angled")
                    {
                        const float k = 0.72f;
                        var a0 = t < k ? inner : peak; var a1 = t < k ? peak : tail;
                        float f = t < k ? t / k : (t - k) / (1 - k);
                        return new Vector2(a0.X + (a1.X - a0.X) * f, a0.Y + (a1.Y - a0.Y) * f + 0.0006f * MathF.Sin(MathF.PI * f));
                    }
                    float uu = 1 - t;
                    return new Vector2(uu * uu * inner.X + 2 * uu * t * peak.X * 0.98f + t * t * tail.X, uu * uu * inner.Y + 2 * uu * t * (peak.Y + 0.0008f) + t * t * tail.Y);
                }
                float Thick(float t) => fullness * (fem
                    ? radius * 2.7f * (t < 0.22f ? 0.6f + 0.4f * MathF.Sin(t / 0.22f * MathF.PI * 0.5f) : 1.0f - MathF.Pow((t - 0.22f) / 0.78f, 1.4f) * 0.78f)
                    : radius * 2.25f * (t < 0.22f ? 0.7f + 0.3f * MathF.Sin(t / 0.22f * MathF.PI * 0.5f) : 1.0f - MathF.Pow((t - 0.22f) / 0.78f, 2.6f) * 0.6f));
                var shape = new List<Vector2>();
                for (int i = 0; i <= 24; i++) { float t = i / 24f; var p = Point(t); shape.Add(new Vector2(s * p.X, p.Y + Thick(t) / 2)); }
                for (int i = 24; i >= 0; i--) { float t = i / 24f; var p = Point(t); shape.Add(new Vector2(s * p.X, p.Y - Thick(t) / 2)); }
                // The base is lighter at the inner end, where the hairs are sparse.
                cv.Fill(shape, cv.Across(new Vector2(s * inner.X, 0), new Vector2(s * tail.X, 0), (0, BrowPaint(0.5f)), (0.3f, BrowPaint(fem ? 0.88f : 0.82f)), (1, BrowPaint(fem ? 0.8f : 0.78f))), fem ? 1.8f : 2.8f);
                int hairs = (int)MathF.Round((fem ? 140 : 160) * fullness);
                for (int i = 0; i < hairs; i++)
                {
                    float t = MathF.Pow(random(), 0.85f) * 0.99f;
                    var p = Point(t); var p2 = Point(MathF.Min(1, t + 0.04f));
                    float along = MathF.Atan2(p2.Y - p.Y, p2.X - p.X);
                    float angle = along + (fem ? 0.75f : 1.1f) * MathF.Pow(1 - t, 2.4f) + 0.1f + (random() - 0.5f) * 0.3f;
                    float length = 0.0022f + random() * 0.0022f;
                    float across = (random() - 0.5f) * Thick(t) * 0.9f;
                    float fx = p.X - MathF.Cos(angle) * length * 0.35f, fy = p.Y + across - MathF.Sin(angle) * length * 0.35f;
                    var c1 = new Vector2(fx + MathF.Cos(angle) * length * 0.55f, fy + MathF.Sin(angle) * length * 0.55f + 0.0002f);
                    var e = new Vector2(fx + MathF.Cos(angle - 0.15f) * length, fy + MathF.Sin(angle - 0.15f) * length);
                    var hair = new List<Vector2>();
                    var st = new Vector2(fx, fy);
                    for (int q = 0; q <= 5; q++)
                    {
                        float w = q / 5f;
                        var b = st * (1 - w) * (1 - w) + c1 * 2 * w * (1 - w) + e * w * w;
                        hair.Add(new Vector2(s * b.X, b.Y));
                    }
                    var pnt = BrowPaint(0.25f + random() * 0.3f, 0.6f + random() * 0.3f);
                    cv.Stroke(hair, 0.00018f + random() * 0.00014f, pnt);
                }
            }
            cv.OnOver = false;
        }

        browsLap.Dispose();
        var restLap = Prof.Lap("face: roll+images");
        if (!fem)
        {
            // A man's face is modelled in deep warm shade, multiplied over what is painted already.
            Ink Deepen(float r, float g, float b, float alpha) => dark ? new Ink(r, g + (r - g) * 0.3f, b + (r - b) * 0.3f, alpha) : new Ink(r, g, b, alpha);
            MultiplySpot(cv, 0, eyeY - 0.03f, 0.08f, 0.12f, Deepen(1, 0.96f, 0.97f, 1));
            foreach (float s in new[] { 1f, -1f }) MultiplySpot(cv, s * 0.016f, noseY + 0.003f, 0.005f, 0.008f, Deepen(0.95f, 0.9f, 0.88f, 0.5f), s * 0.3f);
            MultiplySpot(cv, 0, noseY - 0.0028f, 0.0095f, 0.0038f, Deepen(0.78f, 0.62f, 0.58f, 0.85f));
        }
        // The face rolls away from the light as one rounded form: a single soft radial falloff.
        {
            float rx = cheekX * 1.45f, ry = rx * 1.55f;
            float k = 0.08f * (dark ? 1.15f : 1);
            cv.MultiplyRadial(0, (noseY + mouthY) / 2 + 0.004f, rx, ry, f =>
            {
                float d = k * Smooth(0.4f, 1, f);
                return (1 - d * 0.8f, 1 - d * 1.05f, 1 - d * 1.15f);
            });
        }

        const int S = FacePainting.Size;
        if (depth > 0)
        {
            // Deep skin: the face's light planes together are not to lift the face above the neck.
            float cx = cv.Px(0), cy = cv.Py(eyeY - 0.03f), rx = cv.Mm(0.06f), ry = cv.Mm(0.085f);
            Hearth.Core.Sim.Look.FaceBalance.Balance(cv.Mul, S, (x, y) =>
            {
                float dx = (x - cx) / rx, dy = (y - cy) / ry;
                return dx * dx + dy * dy <= 1 ? 1 : 0;
            }, depth);
        }
        // Into images: the multiplier halved (mid grey is 1), the over layer as it is.
        var bytes = new byte[S * S * 4];
        for (int i = 0; i < S * S; i++)
        {
            bytes[i * 4] = (byte)Math.Clamp(cv.Mul[i * 3] * 127.5f + 0.5f, 0, 255);
            bytes[i * 4 + 1] = (byte)Math.Clamp(cv.Mul[i * 3 + 1] * 127.5f + 0.5f, 0, 255);
            bytes[i * 4 + 2] = (byte)Math.Clamp(cv.Mul[i * 3 + 2] * 127.5f + 0.5f, 0, 255);
            bytes[i * 4 + 3] = 255;
        }
        var image = Image.CreateFromData(S, S, false, Image.Format.Rgba8, bytes);
        image.GenerateMipmaps();
        Image? overImage = null;
        if (cv.Over is { } o)
        {
            var ob = new byte[S * S * 4];
            for (int i = 0; i < S * S * 4; i++) ob[i] = (byte)Math.Clamp(o[i] * 255 + 0.5f, 0, 255);
            overImage = Image.CreateFromData(S, S, false, Image.Format.Rgba8, ob);
            overImage.GenerateMipmaps();
        }
        restLap.Dispose();
        if (System.Environment.GetEnvironmentVariable("HEARTH_FACE_DEBUG") is { Length: > 0 } dir)
        {
            image.SavePng($"{dir}/face-base-{look.Skin.TrimStart('#')}.png");
            overImage?.SavePng($"{dir}/face-over-{look.Skin.TrimStart('#')}.png");
        }
        return new FacePainting { Base = image, Over = overImage, Left = cv.Left, Top = cv.Top, Span = cv.Span };
    }

    /// <summary>A spot laid with the canvas's multiply mode: the base is multiplied by the paint, faded by the spot's falloff.</summary>
    static void MultiplySpot(Canvas cv, float x, float y, float rx, float ry, Ink p, float turn = 0) => cv.Spot(x, y, rx, ry, p, turn, multiply: true);
}
