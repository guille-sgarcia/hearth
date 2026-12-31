using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The painted layer of a face (facepaint.ts), drawn into Godot images looking straight at the face:
/// the complexion's soft zones of colour, blush and contour, the lids, the fold,
/// the lash line and the liner styles, eyeshadow styles, and brows drawn hair by hair.
///
/// <c>Base</c> is a multiplier laid over the skin (stored halved: mid grey leaves skin as it is,
/// darker shades it, lighter lifts it); <c>Over</c>, when the look wears makeup in colours of its
/// own (eyeshadow, liner styles and colours, a blush colour, a brow colour), is laid over the skin
/// with its alpha. The skin shader reads both from the rest position, through the head's front.
/// <c>Fine</c> is what has to be sharp, over the eyes and brows alone: hairs of the brow in one channel, the lashes'
/// line and the lids' edges in the other, each only how much of it there is; the shader holds their colours.
/// The form of the face is the sculpt's: what is painted here is colour, and the shade where skin lies close to skin.
/// The web build's canvas (paths, radial and linear gradients, blur filters) is a small software
/// painter here: coverage masks, a box blur standing in for the canvas's Gaussian, source-over.
/// </summary>
public sealed class FacePainting
{
    /// <summary>Pixels a side of the tone (it is all soft), and of the sharp strip over the eyes (an eighth of a millimetre each).</summary>
    public const int Size = 256, FineWide = 1024, FineHigh = 384;
    /// <summary>The square of the face the painting covers, in body metres: left edge, top edge, side.</summary>
    public float Left, Top, Span;
    public required Image Base;
    /// <summary>Brow hairs (red) and dark lines (green) over <see cref="FineRect"/>.</summary>
    public required Image Fine;
    /// <summary>Makeup in colours of its own, over <see cref="FineRect"/>.</summary>
    public Image? Over;
    /// <summary>The strip the sharp layers cover: left, top, width, height (body metres).</summary>
    public Vector4 FineRect;
    /// <summary>The brows' colour and the dark lines', linear.</summary>
    public Vector3 Brow, Line;
    /// <summary>The hairline (<see cref="Hairline.Packed"/>) and the colour of the hair at its roots.</summary>
    public Vector4 LineA, LineB;
    public Vector3 Scalp;
    /// <summary>Where its beard grows (<see cref="People.Beard.Packed"/>) and the hair's colour.</summary>
    public (Vector4 A, Vector4 B, Vector4 C) Beard;
    public Vector3 BeardColour;
    /// <summary>Paint on the face for show: how much of it there is over a rectangle of its own (left, top, width, height), and its colour.</summary>
    public Image? Art;
    public Vector4 ArtRect;
    public Vector3 ArtColour;
    /// <summary>What it takes on the card, in bytes.</summary>
    public long Bytes => Base.GetData().Length + Fine.GetData().Length + (Over?.GetData().Length ?? 0) + (Art?.GetData().Length ?? 0);
}

public static class FacePaint
{
    readonly record struct Ink(float R, float G, float B, float A);

    /// <summary>A software canvas in face metres (x across, y up), with a multiply layer and an over layer.</summary>
    sealed class Canvas
    {
        readonly int W, H;
        public readonly float Left, Top, Span;
        /// <summary>A multiplier for the skin (the tone), how oily it is, or null on a canvas of coverages or colours.</summary>
        public readonly float[]? Mul;
        public readonly float[]? Oil;
        /// <summary>Colours of their own, made when first painted.</summary>
        public float[]? Over;
        /// <summary>Coverages: the brows' and the lines'; paint goes to the one in hand.</summary>
        public readonly float[]? Brows, Lines;
        public float[]? Into;
        public Canvas(float left, float top, float span, int w, int h, bool tone, bool coverage)
        {
            Left = left; Top = top; Span = span; W = w; H = h;
            if (tone) { Mul = new float[w * h * 3]; Array.Fill(Mul, 1f); Oil = new float[w * h]; Array.Fill(Oil, 0.5f); }
            if (coverage) { Brows = new float[w * h]; Lines = new float[w * h]; Into = Lines; }
        }
        public float Px(float x) => (x - Left) / Span * W;
        public float Py(float y) => (Top - y) / Span * W;
        public float Mm(float m) => m / Span * W;

        void Put(int i, Ink p, float cover)
        {
            float a = p.A * cover;
            if (a <= 0) return;
            if (Into is { } into) into[i] += (1 - into[i]) * a;
            else if (Mul is null)
            {
                Over ??= new float[W * H * 4];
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
            int x0 = Math.Max(0, (int)(cx - reach) - 1), x1 = Math.Min(W - 1, (int)(cx + reach) + 1);
            int y0 = Math.Max(0, (int)(cy - reach) - 1), y1 = Math.Min(H - 1, (int)(cy + reach) + 1);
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
                    if (multiply && Mul is not null)
                    {
                        int k = (i + j * W) * 3; float a = p.A * f;
                        Mul[k] *= 1 - a + a * p.R; Mul[k + 1] *= 1 - a + a * p.G; Mul[k + 2] *= 1 - a + a * p.B;
                    }
                    else Put(i + j * W, p, f);
                }
        }

        /// <summary>Make the skin oilier (or, below 0, drier) in a soft oval.</summary>
        public void Gloss(float x, float y, float rx, float ry, float by)
        {
            if (Oil is null) return;
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    float lx = (i + 0.5f - Px(x)) / Mm(rx), ly = (j + 0.5f - Py(y)) / Mm(ry), r2 = lx * lx + ly * ly;
                    if (r2 < 4) Oil[i + j * W] += by * 0.5f * MathF.Exp(-r2 * 1.6f);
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
            int x0 = Math.Clamp((int)(minX - pad), 0, W - 1), x1 = Math.Clamp((int)(maxX + pad) + 1, 0, W - 1);
            int y0 = Math.Clamp((int)(minY - pad), 0, H - 1), y1 = Math.Clamp((int)(maxY + pad) + 1, 0, H - 1);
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
                    Put(x + y * W, paint(x + 0.5f, y + 0.5f), MathF.Min(1, a));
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
    internal sealed class Face
    {
        public float EyeX, EyeY, EyeZ, OpenY, A;
        public Func<float, float> UpperRim = _ => 0, LowerRim = _ => 0;
        public float NoseY, MouthY, LipLow, CheekX, JawX;
        public Vector2 BrowInner, BrowPeak, BrowTail;
        public float BrowRadius;
    }

    internal static Face Measure(ShapedPerson person)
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
        f.BrowRadius = (fem ? 0.003f : 0.0038f) * browWeight * Style.Of(1, fem ? 1.22f : 1.12f, 1.45f);
        float ex = f.EyeX, ey = f.EyeY;
        float browOut = ex + 0.03f;
        if (asset.Landmarks.TryGetValue("browL", out var bl) && bl.Length > 0) { browOut = 0; foreach (var v in bl) browOut = MathF.Max(browOut, MathF.Abs(P[v * 3])); }
        float lidTop = ey + person.EyeRadius * 0.62f;
        float tailX = MathF.Min(browOut - 0.002f, ex + (fem ? 0.0225f : 0.0215f));
        f.BrowInner = new Vector2(ex - (fem ? 0.0185f : 0.0198f), fem ? lidTop + 0.0123f : ey + 0.0128f);
        f.BrowPeak = new Vector2(ex + (fem ? 0.008f : 0.002f), (fem ? lidTop + 0.0178f : ey + 0.0155f) + arch * 0.7f);
        if (Sculpt.On)
        {
            // (Over the opening as it is sculpted: from above its inner corner, rising to over the iris's outer edge, down to past the outer corner.)
            float top = f.OpenY + f.UpperRim(0), stand = fem ? 0.0108f : 0.0092f;
            f.BrowInner = new Vector2(ex - f.A * 1.02f, top + stand + (fem ? 0.0016f : 0.0010f));
            f.BrowPeak = new Vector2(ex + f.A * (fem ? 0.42f : 0.35f), top + stand + (fem ? 0.0058f : 0.0034f) + arch * 0.7f);
            f.BrowTail = new Vector2(ex + f.A * 1.42f, top + stand - (fem ? 0.0016f : 0.0022f) + arch * 0.3f);
            f.BrowRadius = (fem ? 0.0028f : 0.0036f) * browWeight;
            return f;
        }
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
        var cv = new Canvas(-0.1f, face.EyeY + 0.075f, 0.2f, FacePainting.Size, FacePainting.Size, true, false);
        // The sharp strip, set by where this face's eyes and brows are.
        float stripWide = 2 * MathF.Max(face.EyeX + face.A * 1.62f, face.BrowTail.X + 0.004f);
        float stripHigh = stripWide * FacePainting.FineHigh / FacePainting.FineWide;
        float browTop = MathF.Max(face.BrowPeak.Y + 0.0028f, face.BrowInner.Y) + face.BrowRadius * 2 + 0.0025f, lidLow = face.OpenY + face.LowerRim(0) - 0.0075f;
        float stripTop = (browTop + lidLow + stripHigh) / 2;
        var strip = new Canvas(-stripWide / 2, stripTop, stripWide, FacePainting.FineWide, FacePainting.FineHigh, false, true);
        var makeup = new Canvas(-stripWide / 2, stripTop, stripWide, FacePainting.FineWide / 2, FacePainting.FineHigh / 2, false, false);
        // (Blurs were given in pixels of a painting a fifth of a millimetre to the pixel.)
        float softOf(Canvas c, float blur) => blur * c.Mm(0.2f / 1024);
        static Ink Cover(float a) => new(0, 0, 0, Math.Clamp(a, 0, 1));
        var skinTone = SkinPaint.SkinTone(look.Skin);
        float[] skin = [skinTone.R, skinTone.G, skinTone.B];
        float sum = skin[0] + skin[1] + skin[2];
        bool dark = sum < 0.5f;
        float depth = Math.Clamp((0.45f - sum / 3) / 0.33f, 0, 1);
        float ring = 1 - 0.6f * depth;
        float pale = Math.Clamp((sum / 3 - 0.45f) / 0.2f, 0, 1);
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
        Ink Cool(float a) => dark ? Mult(0.96f, 0.94f, 0.94f, a) : Mult(0.93f, 0.93f, 0.985f, a);
        void Spot(float x, float y, float rx, float ry, Ink p, float turn = 0) => cv.Spot(x, y, rx, ry, p, turn);
        // A soft shape on the tone, its blur in the old painting's pixels.
        void Soft(List<Vector2> shape, Ink p, float blur) => cv.Fill(shape, p, softOf(cv, blur));

        float eyeX = face.EyeX, eyeY = face.EyeY, openY = face.OpenY, a = face.A, noseY = face.NoseY, mouthY = face.MouthY;
        float fw = fem ? 1 : 1.06f;
        float cheekX = face.CheekX, jawX = face.JawX;

        // ---- Tone. The sculpt has the face's planes and the light finds them: what is painted is colour, where blood runs
        // close (the cheeks, the nose, the chin, the brow ridge less) and where hair or a vein shows through, all of it
        // broad and soft, so that in flat light it is a complexion and not a pattern.
        string grown = Beard.StyleOf(look);
        bool own = Sculpt.On;
        float blood = (0.55f + 0.45f * pale - 0.2f * depth) * Style.Of(1, 1.1f, 1.3f);
        if (own)
        {
            // (On a sculpted head the light finds the form by itself: all that is painted is where blood shows, broad and faint.)
            foreach (float s in new[] { 1f, -1f })
            {
                Spot(s * cheekX * 0.60f, eyeY - 0.034f, 0.030f, 0.024f, Mult(1.06f, 0.84f, 0.82f, 0.62f * blood), s * 0.3f);
                Spot(s * 0.012f, noseY + 0.003f, 0.009f, 0.009f, Mult(1.04f, 0.88f, 0.86f, 0.34f * blood));
            }
            Spot(0, noseY + 0.005f, 0.012f, 0.012f, Mult(1.06f, 0.83f, 0.81f, 0.5f * blood));
            Spot(0, mouthY - 0.026f, 0.016f, 0.011f, Mult(1.03f, 0.94f, 0.93f, 0.3f * blood));
        }
        else foreach (float s in new[] { 1f, -1f })
        {
            Spot(s * cheekX * 0.52f, eyeY - 0.031f, 0.034f, 0.030f, Mult(1.05f, 0.91f, 0.90f, 0.55f * blood), s * 0.35f);
            Spot(s * cheekX * 0.62f, eyeY - 0.026f, 0.020f, 0.013f, Mult(1.05f, 0.92f, 0.92f, 0.4f * blood), s * 0.4f);
            Spot(s * (eyeX - 0.004f), eyeY + 0.024f, 0.022f, 0.008f, Mult(1.03f, 0.96f, 0.95f, 0.4f * blood), s * -0.1f);
            // The temples and the jaw's edge, where there is less of it.
            Spot(s * cheekX * 0.92f, eyeY + 0.014f, 0.016f, 0.03f, Cool(0.3f));
            Spot(s * jawX * 0.86f, mouthY - 0.004f, 0.018f, 0.026f, Mult(0.97f, 0.97f, 0.95f, 0.5f), s * -0.3f);
        }
        if (!own) Spot(0, noseY + 0.006f, 0.013f, 0.014f, Mult(1.05f, 0.88f, 0.87f, 0.6f * blood));
        if (!own) Spot(0, mouthY - 0.028f, 0.017f, 0.012f, Mult(1.04f, 0.93f, 0.92f, 0.5f * blood));
        if (!own) Spot(0, (noseY + mouthY) / 2, 0.012f, 0.008f, Mult(1.03f, 0.95f, 0.94f, 0.4f * blood));
        if (!fem && grown == "none")
        {
            // Shaved, the roots still show through as a cool shadow; dark hair's the most.
            var root = Hex.Linear(look.HairColor);
            float shaved = (own ? 0.4f : 1) * (0.16f + 0.34f * Math.Clamp(1 - (root.R + root.G + root.B) / 0.6f, 0, 1));
            var roots = dark ? Mult(0.88f, 0.89f, 0.92f, shaved) : Mult(0.85f, 0.89f, 0.94f, shaved);
            Spot(0, mouthY + 0.0125f, 0.027f, 0.0085f, roots);
            Spot(0, mouthY - 0.028f, 0.034f, 0.024f, roots);
            foreach (float s in new[] { 1f, -1f }) Spot(s * jawX * 0.78f, mouthY - 0.016f, 0.026f, 0.034f, roots, s * -0.3f);
        }

        // ---- Where skin lies so close to skin that little of the sky reaches it: this is shade in any light.
        if (!own) foreach (float s in new[] { 1f, -1f })
        {
            Spot(s * (eyeX - a * 1.05f), openY + 0.0025f, 0.006f, 0.008f, Mult(0.80f, 0.70f, 0.68f, 0.38f * ring));
            Spot(s * (eyeX + 0.001f), openY + 0.0095f, 0.017f, 0.0055f, Mult(0.84f, 0.75f, 0.73f, 0.35f * ring), s * -0.08f);
            Spot(s * 0.0142f, noseY + 0.0005f, 0.0035f, 0.007f, Mult(0.84f, 0.72f, 0.69f, 0.4f), s * 0.35f);
            Spot(s * 0.0068f, noseY - 0.0045f, 0.0045f, 0.0026f, Mult(0.72f, 0.56f, 0.52f, 0.5f), s * 0.25f);
        }
        if (!own) Spot(0, face.LipLow - 0.0015f, 0.013f, 0.005f, Mult(0.87f, 0.78f, 0.76f, 0.35f));

        // The forehead has more yellow in it than the middle of the face; the skin round the eyes is thin and shows violet.
        if (!own) Spot(0, eyeY + 0.045f, 0.05f, 0.028f, Mult(1.01f, 1.0f, 0.94f, 0.5f));
        if (!own) foreach (float s in new[] { 1f, -1f }) Spot(s * (eyeX - 0.003f), openY - 0.0125f, 0.0135f, 0.005f, dark ? Mult(0.88f, 0.84f, 0.88f, 0.42f) : Mult(0.91f, 0.87f, 0.94f, 0.42f), s * 0.15f);
        // Wings of the nose, where fine vessels show.
        if (!own) foreach (float s in new[] { 1f, -1f }) Spot(s * 0.0135f, noseY + 0.002f, 0.0055f, 0.006f, Mult(1.05f, 0.86f, 0.86f, 0.5f));
        // ---- Where the skin is oily: the forehead's middle, the nose, the chin; and where it is dry: the cheeks.
        cv.Gloss(0, eyeY + 0.036f, 0.03f, 0.02f, 0.45f);
        cv.Gloss(0, noseY + 0.012f, 0.0085f, 0.02f, 0.75f);
        foreach (float s in new[] { 1f, -1f })
        {
            cv.Gloss(s * 0.012f, noseY + 0.002f, 0.007f, 0.007f, 0.5f);
            if (!own) cv.Gloss(s * 0.034f, eyeY - 0.017f, 0.014f, 0.007f, 0.3f);
            cv.Gloss(s * 0.045f, mouthY + 0.008f, 0.02f, 0.024f, -0.4f);
            if (!own) cv.Gloss(s * eyeX, openY + 0.009f, 0.014f, 0.006f, 0.35f);
        }
        cv.Gloss(0, mouthY - 0.026f, 0.012f, 0.009f, 0.3f);

        // ---- Blush: in its own colour over the skin, or as a warmth of the skin.
        float blush = (float)look.Blush;
        if (blush > 0.02f && blushColor != "")
        {
            var tone = Hex.Linear(blushColor);
            foreach (float s in new[] { 1f, -1f }) Spot(s * cheekX * 0.6f, eyeY - 0.027f, 0.029f, 0.021f, Toward(tone, 0.05f + blush * 0.30f), s * 0.35f);
            Spot(0, noseY + 0.002f, 0.007f, 0.005f, Toward(tone, blush * 0.15f));
        }
        else if (blush > 0.02f)
        {
            foreach (float s in new[] { 1f, -1f }) Spot(s * cheekX * 0.6f, eyeY - 0.027f, 0.029f, 0.021f, Mult(1.06f, 0.83f, 0.83f, (fem ? 0.08f : 0.03f) + blush * 0.42f), s * 0.35f);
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
                Spot(s * cheekX * 0.62f, eyeY - 0.018f, 0.018f, 0.007f, Mult(1.13f, 1.12f, 1.10f, 0.5f * k), s * 0.3f);
            }
            Spot(0, (eyeY + noseY) / 2 + 0.002f, 0.0036f, (eyeY - noseY) / 2.3f, Mult(1.13f, 1.12f, 1.10f, 0.5f * k));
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
            Soft(lidShape, lidTone with { A = lidTone.A * (own ? 0.35f : 0.6f) }, 5);
            if (!own) Spot(s * (eyeX + a * 0.85f), openY + Rim(a * 0.85f) * 0.6f, 0.007f, 0.0045f, Mult(0.74f, 0.62f, 0.6f, (fem ? 0.25f + 0.3f * linerAmount : 0.2f) * 0.6f), s * 0.3f);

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
                Func<float, float, Ink> AcrossLid(float i0, float m0, float o0) => makeup.Across(At(-edge, 0), At(edge * 1.1f, 0), (0, InkOf(tone, i0 * k)), (0.5f, InkOf(tone, m0 * k)), (1, InkOf(tone, o0 * k)));
                List<Vector2> Line(float from, float to, Func<float, float> ly) => Trace(u => { float lx = from + (to - from) * u; return At(lx, ly(lx) + 0); });
                switch (shadowStyle)
                {
                    case "wash": makeup.Fill(Lid(-0.0004f, 0.0105f, 1.1f), AcrossLid(0.55f, 0.7f, 0.75f), softOf(makeup, 5)); break;
                    case "crease":
                        makeup.Stroke(Trace(u => { float lx = -edge * 0.6f + 1.6f * edge * u; return At(lx, Rim(lx) + 0.0074f + 0.0012f * MathF.Sin(MathF.PI * u)); }), 0.0032f, AcrossLid(0.25f, 0.8f, 0.95f), softOf(makeup, 4));
                        break;
                    case "halo": makeup.Fill(Lid(-0.0004f, 0.0105f, 1.1f), AcrossLid(0.85f, 0.15f, 0.9f), softOf(makeup, 5)); break;
                    case "smoky":
                        makeup.Fill(Lid(-0.0004f, 0.0122f, 1.16f), AcrossLid(0.5f, 0.75f, 0.92f), softOf(makeup, 6));
                        makeup.Stroke(Line(-a * 0.5f, MathF.Min(a, edge), lx => Lower(lx) - 0.0016f), 0.0026f, AcrossLid(0, 0.35f, 0.6f), softOf(makeup, 4));
                        break;
                    case "cut":
                        makeup.Fill(Lid(-0.0004f, 0.0066f), AcrossLid(0.35f, 0.45f, 0.5f), softOf(makeup, 1.6f));
                        makeup.Stroke(Trace(u => { float lx = -edge * 0.75f + 1.85f * edge * u; return At(lx, Rim(lx) + 0.0076f + 0.0014f * MathF.Sin(MathF.PI * u)); }), 0.0016f, AcrossLid(0.4f, 0.9f, 0.95f), softOf(makeup, 0));
                        break;
                }
            }

            // The fold of the lid, a soft line above the lashes; the socket between it and the brow.
            strip.Into = strip.Lines;
            strip.Stroke(Trace(u => { float lx = -edge * 0.7f + 1.45f * edge * u; return At(lx, Rim(lx) + (fem ? 0.0036f : 0.0042f) + 0.0007f * MathF.Sin(MathF.PI * u)); }),
                fem ? 0.0008f : 0.0011f, Cover(fem ? 0.16f : 0.12f), softOf(strip, fem ? 1.8f : 2.4f));
            var socketShape = Trace(u => At(LxAt(u) * 1.05f, Rim(LxAt(u)) + 0.0044f));
            Trace(u => At(LxAt(1 - u) * 1.12f, Rim(LxAt(1 - u)) + 0.0095f + 0.001f * u), socketShape);
            if (!own) Soft(socketShape, fem ? Mult(0.86f, 0.76f, 0.74f, 0.25f * ring) : Mult(0.84f, 0.74f, 0.7f, 0.17f * ring), 6);

            // The upper lash line: hair-fine at the inner half, building over the outer third, a short flick.
            float Weight(float u) => own ? fem ? 0.0004f + 0.0011f * MathF.Pow(u, 1.4f) * (0.8f + 0.4f * liner) : 0.0003f + 0.0005f * u : (fem ? (0.0002f + 0.0019f * MathF.Pow(u, 2.4f)) * (0.8f + 0.3f * liner) : 0.0006f + 0.001f * MathF.Pow(u, 1.2f)) + Style.Of(0, fem ? 0.0010f : 0.0004f, fem ? 0.0018f : 0.0008f);
            float reachOut = fem ? edge : edge * 0.9f, reachIn = fem ? a * 0.72f : a * 0.55f;
            float LinerAt(float u) => -reachIn + (reachOut + reachIn) * u;
            var lash = Trace(u => At(LinerAt(u), Rim(LinerAt(u)) + Weight(u) * MathF.Min(1, 0.25f + u * 3) * MathF.Min(1, 0.25f + (1 - u) / 0.18f)));
            lash.Add(At(fem ? edge * (1.08f + 0.06f * linerAmount) : reachOut * 0.98f, fem ? Rim(edge * 0.97f) + 0.0014f + 0.0006f * linerAmount : Rim(reachOut) + 0.0002f));
            // (A sculpted lid has a margin with some thickness: it is dark down to the ball.)
            Trace(u => At(LinerAt(1 - u), Rim(LinerAt(1 - u)) - (own ? 0.0022f : 0.0004f)), lash);
            // (Bare lids have it too: it is the lashes' roots.)
            float rooted = MathF.Min(0.97f, (fem ? 0.5f + 0.45f * linerAmount : 0.42f) * Style.Of(1, 1.7f, 2));
            strip.Fill(lash, strip.Across(At(-a * 0.72f, 0), At(edge, 0), (0, Cover(0)), (0.35f, Cover(rooted * 0.55f)), (0.7f, Cover(rooted))), softOf(strip, fem ? 1.2f : 1.8f));

            // Liner styles and liner colours, in the liner's own colour over the skin.
            if (linerOver)
            {
                float k = 0.45f + 0.55f * (float)look.Liner;
                List<Vector2> UpperLine(float wide, float wingOut, float wingUp)
                {
                    var o = Trace(u => At(LinerAt(u), Rim(LinerAt(u)) + (0.0002f + (0.0008f + 0.0016f * MathF.Pow(u, 1.6f)) * wide) * MathF.Min(1, 0.3f + u * 3)));
                    o.Add(At(edge * (1 + wingOut), Rim(edge * 0.97f) + 0.0004f + wingUp));
                    return Trace(u => At(LinerAt(1 - u), Rim(LinerAt(1 - u)) - (own ? 0.0020f : 0.0003f)), o);
                }
                var ink = InkOf(linerTone, k);
                switch (linerStyle)
                {
                    case "tight": makeup.Fill(UpperLine(0.55f, 0.02f, 0), ink, softOf(makeup, 0.9f)); break;
                    case "wing": makeup.Fill(UpperLine(1.3f, 0.42f, 0.0052f), ink, softOf(makeup, 0.9f)); break;
                    case "graphic":
                        makeup.Fill(UpperLine(2.1f, 0.55f, 0.0068f), ink, softOf(makeup, 0.9f));
                        makeup.Stroke(Trace(u => { float lx = -edge * 0.3f + 1.55f * edge * u; return At(lx, Rim(lx) + 0.0058f + 0.0012f * MathF.Sin(MathF.PI * u) + 0.0012f * u); }), 0.0009f, ink, softOf(makeup, 0.9f));
                        break;
                    case "lower":
                        makeup.Fill(UpperLine(0.7f, 0.04f, 0), ink, softOf(makeup, 0.9f));
                        makeup.Stroke(Trace(u => { float lx = -a * 0.55f + (MathF.Min(a * 0.98f, edge * 0.97f) + a * 0.55f) * u; return At(lx, Lower(lx) - 0.0009f); }), 0.0011f, InkOf(linerTone, k * 0.9f), softOf(makeup, 0.9f));
                        break;
                    default: makeup.Fill(UpperLine(1, 0.1f, 0.0016f), ink, softOf(makeup, 0.9f)); break;
                }
            }

            // The lower lid: a faint line under its rim, a smudge toward the outer corner, and its own short lashes.
            strip.Stroke(Trace(u => { float lx = -a * 0.35f + (MathF.Min(a * 0.98f, edge * 0.95f) + a * 0.35f) * u; return At(lx, Lower(lx) - 0.0008f - 0.0002f * u); }),
                0.0007f, strip.Across(At(-a * 0.35f, 0), At(a, 0), (0, Cover(0)), (0.5f, Cover(0.14f)), (1, Cover(0.24f + (fem ? 0.2f * linerAmount : 0)))), softOf(strip, 1.6f));
            int lowers = fem ? 30 : 24;
            for (int i = 0; i < lowers; i++)
            {
                float lx = -a * 0.6f + 1.52f * a * (i + 0.7f * random()) / lowers, u = (lx + a) / (2 * a);
                var from = At(lx, Lower(lx) - 0.0005f);
                float length = (0.0011f + 0.0014f * u) * (0.7f + 0.5f * random()) * (fem ? 1 : 0.8f), lean = (u - 0.42f) * 1.1f + (random() - 0.5f) * 0.35f;
                var tip = from + new Vector2(s * MathF.Sin(lean), -MathF.Cos(lean)) * length;
                var mid = (from + tip) / 2 + new Vector2(0, -length * 0.12f);
                strip.Stroke([from, mid], 0.00016f, Cover(0.6f));
                strip.Stroke([mid, tip], 0.0001f, Cover(0.45f));
            }
            // The pink of the inner corner.
            Spot(s * (eyeX - a * 1.0f), openY + (Rim(-edge) + Lower(-edge)) / 2 - 0.0002f, 0.0014f, 0.0011f, Mult(1.08f, 0.8f, 0.8f, 0.6f));
        }

        eyesLap.Dispose();
        var browsLap = Prof.Lap("face: brows");
        // ---- Brows: a soft base, then hairs. Inner hairs stand up; outer hairs lie along the brow.
        var hairC = Hex.Linear(look.HairColor);
        var browC = fem ? new Color(hairC.R * 0.45f + 0.007f, hairC.G * 0.45f + 0.0042f, hairC.B * 0.45f + 0.003f)
                        : new Color(hairC.R * 0.52f + 0.004f, hairC.G * 0.52f + 0.0026f, hairC.B * 0.52f + 0.002f);
        {
            float Lum(Color c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;
            float cap = (fem ? 0.24f : 0.3f) * (Sculpt.On ? 0.8f : Style.Of(1, 0.72f, 0.6f)) * Lum(skinTone), over = Lum(browC);
            if (over > cap) browC *= cap / over;
            browC.A = 1;
        }
        var inner = face.BrowInner; var peak = face.BrowPeak; var tail = face.BrowTail;
        float flat = (inner.Y + tail.Y) / 2;
        if (browShape == "straight") peak.Y = flat + (peak.Y - flat) * 0.25f;
        else if (browShape == "arched") peak.Y += 0.0028f;
        else if (browShape == "angled") { peak.X = inner.X + (tail.X - inner.X) * 0.72f; peak.Y += 0.0008f; }
        float fullness = browShape == "thin" ? 0.55f : browShape == "full" ? 1.35f : 1;
        if (browColorHex != "") browC = Hex.Linear(browColorHex);
        if (browShape != "none")
        {
            strip.Into = strip.Brows;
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
                // Under the hairs, the shade they throw on the skin: lighter at the inner end, where they are sparse.
                strip.Fill(shape, strip.Across(new Vector2(s * inner.X, 0), new Vector2(s * tail.X, 0), (0, Cover(Style.Of(0.16f, 0.4f, 0.75f))), (0.3f, Cover(Style.Of(0.52f, 0.78f, 0.92f))), (1, Cover(Style.Of(0.46f, 0.7f, 0.9f)))), softOf(strip, fem ? 4 : 5.5f));
                int hairs = (int)MathF.Round((fem ? 230 : 290) * MathF.Sqrt(fullness));
                for (int i = 0; i < hairs; i++)
                {
                    float t = MathF.Pow(random(), 0.9f) * 0.97f;
                    var p = Point(t); var p2 = Point(MathF.Min(1, t + 0.04f));
                    float lie = MathF.Atan2(p2.Y - p.Y, p2.X - p.X);
                    // Standing at the inner end, lying along the brow further out; the upper hairs lean down and the lower up, meeting in the middle.
                    float row = random() - 0.5f;
                    float angle = lie + (fem ? 0.95f : 1.15f) * MathF.Pow(1 - t, 2.2f) - row * 1.0f * MathF.Min(1, t * 2.2f) + 0.08f + (random() - 0.5f) * 0.32f;
                    float length = (0.0034f + random() * 0.0034f) * (1 - 0.35f * t) * (t < 0.08f ? 0.75f : 1);
                    float across = row * Thick(t) * 0.95f;
                    float fx = p.X - MathF.Cos(angle) * length * 0.35f, fy = p.Y + across - MathF.Sin(angle) * length * 0.35f;
                    var c1 = new Vector2(fx + MathF.Cos(angle) * length * 0.55f, fy + MathF.Sin(angle) * length * 0.55f + 0.0002f);
                    var e = new Vector2(fx + MathF.Cos(angle - 0.22f) * length, fy + MathF.Sin(angle - 0.22f) * length);
                    var hair = new List<Vector2>();
                    var st = new Vector2(fx, fy);
                    for (int q = 0; q <= 5; q++)
                    {
                        float w = q / 5f;
                        var b = st * (1 - w) * (1 - w) + c1 * 2 * w * (1 - w) + e * w * w;
                        hair.Add(new Vector2(s * b.X, b.Y));
                    }
                    float full = 0.5f + random() * 0.45f, thick = 0.00015f + random() * 0.00011f;
                    strip.Stroke(hair.GetRange(0, 4), thick, Cover(full));
                    strip.Stroke(hair.GetRange(3, 3), thick * 0.55f, Cover(full * 0.8f));
                }
            }
        }

        browsLap.Dispose();
        var restLap = Prof.Lap("face: roll+images");
        const int S = FacePainting.Size;
        if (depth > 0)
        {
            // Deep skin: the face's light planes together are not to lift the face above the neck.
            float cx = cv.Px(0), cy = cv.Py(eyeY - 0.03f), rx = cv.Mm(0.06f), ry = cv.Mm(0.085f);
            Hearth.Core.Sim.Look.FaceBalance.Balance(cv.Mul!, S, (x, y) =>
            {
                float dx = (x - cx) / rx, dy = (y - cy) / ry;
                return dx * dx + dy * dy <= 1 ? 1 : 0;
            }, depth);
        }
        // Into images: the multiplier halved (mid grey is 1), the over layer as it is.
        var bytes = new byte[S * S * 4];
        for (int i = 0; i < S * S; i++)
        {
            bytes[i * 4] = (byte)Math.Clamp(cv.Mul![i * 3] * 127.5f + 0.5f, 0, 255);
            bytes[i * 4 + 1] = (byte)Math.Clamp(cv.Mul![i * 3 + 1] * 127.5f + 0.5f, 0, 255);
            bytes[i * 4 + 2] = (byte)Math.Clamp(cv.Mul![i * 3 + 2] * 127.5f + 0.5f, 0, 255);
            bytes[i * 4 + 3] = (byte)Math.Clamp(cv.Oil![i] * 255 + 0.5f, 0, 255);
        }
        var image = Image.CreateFromData(S, S, false, Image.Format.Rgba8, bytes);
        image.GenerateMipmaps();
        Image? overImage = null;
        if (makeup.Over is { } o)
        {
            const int W = FacePainting.FineWide / 2, H = FacePainting.FineHigh / 2;
            var ob = new byte[W * H * 4];
            for (int i = 0; i < ob.Length; i++) ob[i] = (byte)Math.Clamp(o[i] * 255 + 0.5f, 0, 255);
            // (Bare pixels take the paint's colour, not black: filtered with it, black drew a dark rim round it.)
            float r = 0, g = 0, bl = 0, sumA = 1e-6f;
            for (int i = 0; i < W * H; i++) { float al = o[i * 4 + 3]; r += o[i * 4] * al; g += o[i * 4 + 1] * al; bl += o[i * 4 + 2] * al; sumA += al; }
            for (int i = 0; i < W * H; i++)
                if (o[i * 4 + 3] <= 0.004f) { ob[i * 4] = (byte)(r / sumA * 255); ob[i * 4 + 1] = (byte)(g / sumA * 255); ob[i * 4 + 2] = (byte)(bl / sumA * 255); }
            overImage = Image.CreateFromData(W, H, false, Image.Format.Rgba8, ob);
            overImage.GenerateMipmaps();
        }
        var fine = Surfaces.Blocks.TwoChannels(strip.Brows!, strip.Lines!, FacePainting.FineWide, FacePainting.FineHigh);
        restLap.Dispose();
        var (art, artRect, artColour) = Art(look, face);
        if (System.Environment.GetEnvironmentVariable("HEARTH_FACE_DEBUG") is { Length: > 0 } dir)
        {
            image.SavePng($"{dir}/face-base-{look.Skin.TrimStart('#')}.png");
            overImage?.SavePng($"{dir}/face-over-{look.Skin.TrimStart('#')}.png");
        }
        var lineC = Hex.Linear(fem ? "#1e120c" : "#2c1c13");
        var (lineA, lineB) = new Hairline(person).Packed(look.Hair == "bald" ? 0 : look.Hair == "buzz" ? 0.9f : 0.75f);
        return new FacePainting
        {
            LineA = lineA, LineB = lineB, Scalp = new Vector3(hairC.R, hairC.G, hairC.B) * 0.7f,
            Beard = new Beard(person).Packed, BeardColour = BeardOf(look), Art = art, ArtRect = artRect, ArtColour = artColour,
            Base = image, Fine = fine, Over = overImage, Left = cv.Left, Top = cv.Top, Span = cv.Span,
            FineRect = new Vector4(strip.Left, strip.Top, stripWide, stripHigh),
            Brow = new Vector3(browC.R, browC.G, browC.B), Line = new Vector3(lineC.R, lineC.G, lineC.B),
        };
    }

    static Vector3 BeardOf(Appearance look) { var c = Beard.Colour(look); return new Vector3(c.R, c.G, c.B); }

    /// <summary>Paint for show, in its own colour: stripes, dots along the cheekbones, stars, a band across the eyes, painted freckles.</summary>
    static (Image? Art, Vector4 Rect, Vector3 Colour) Art(Appearance look, Face face)
    {
        string kind = look.Text("faceArt", "none"); float much = (float)(look.Slider("faceArtAmount") ?? 0);
        if (kind == "none" || much <= 0.01f) return (null, default, default);
        const int W = 512, H = 224; const float Wide = 0.156f;
        float eyeX = face.EyeX, eyeY = face.EyeY, openY = face.OpenY, top = eyeY + 0.024f;
        var cv = new Canvas(-Wide / 2, top, Wide, W, H, false, true);
        cv.Into = cv.Lines;
        var random = Seeded((int)MathF.Round(eyeX * 1e6f) + 17);
        static Ink Cover(float a) => new(0, 0, 0, Math.Clamp(a, 0, 1));
        void Oval(float x, float y, float rx, float ry, float turn, float k)
        {
            var o = new List<Vector2>();
            for (int i = 0; i < 28; i++) { float t = i * MathF.Tau / 28; o.Add(new Vector2(MathF.Cos(t) * rx, MathF.Sin(t) * ry).Rotated(turn) + new Vector2(x, y)); }
            cv.Fill(o, Cover(k), 0.8f);
        }
        void Star(float x, float y, float r)
        {
            var o = new List<Vector2>();
            for (int i = 0; i < 10; i++) { float t = i * MathF.Tau / 10 + MathF.PI / 2, rr = i % 2 == 1 ? r * 0.45f : r; o.Add(new Vector2(x + MathF.Cos(t) * rr, y + MathF.Sin(t) * rr)); }
            cv.Fill(o, Cover(1), 0.5f);
        }
        switch (kind)
        {
            case "stripes":
                foreach (float s in new[] { 1f, -1f }) for (int i = 0; i < 2; i++) Oval(s * face.CheekX * 0.62f, eyeY - 0.024f - i * 0.008f, 0.016f, 0.0019f, s * -0.18f, 1);
                break;
            case "dots":
                foreach (float s in new[] { 1f, -1f }) for (int i = 0; i < 4; i++) Oval(s * (eyeX - 0.004f + i * 0.0085f), eyeY - 0.02f - i * 0.002f + i * i * 0.0008f, 0.0017f, 0.0017f, 0, 1);
                break;
            case "stars":
                Star(eyeX + 0.02f, eyeY - 0.004f, 0.0042f); Star(eyeX + 0.025f, eyeY - 0.014f, 0.0027f); Star(eyeX + 0.016f, eyeY - 0.018f, 0.002f);
                break;
            case "band":
                var band = new List<Vector2>();
                for (int i = 0; i <= 24; i++) { float u = i / 12f - 1; band.Add(new Vector2(u * 0.075f, openY + 0.0135f - 0.0025f * u * u)); }
                for (int i = 24; i >= 0; i--) { float u = i / 12f - 1; band.Add(new Vector2(u * 0.075f, openY - 0.0075f - 0.0015f * u * u)); }
                cv.Fill(band, Cover(0.95f), 1.4f);
                break;
            case "freckle-paint":
                for (int i = 0; i < 90; i++)
                {
                    float s = random() < 0.5f ? 1 : -1, x = s * MathF.Pow(random(), 0.8f) * 0.045f, r = 0.0006f + random() * 0.0007f;
                    Oval(x, eyeY - 0.012f - random() * 0.026f + MathF.Abs(x) * 0.15f, r, r, 0, 0.45f + 0.5f * random());
                }
                break;
        }
        var bytes = new byte[W * H];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)Math.Clamp(cv.Lines![i] * much * 255 + 0.5f, 0, 255);
        var image = Image.CreateFromData(W, H, false, Image.Format.R8, bytes);
        image.GenerateMipmaps();
        var c = Hex.Linear(look.Text("faceArtColor", "#f4f1ec"));
        return (image, new Vector4(-Wide / 2, top, Wide, Wide * H / W), new Vector3(c.R, c.G, c.B));
    }
}
