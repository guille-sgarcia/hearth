using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The painted skin, per welded vertex (linear colour; the material multiplies nothing more).
/// A compact stand-in for facepaint.ts: the head subdivision makes the face fine enough
/// (2-3 mm) to carry the lips' red, the brows, the liner, blush and the dark of the mouth and
/// sockets as vertex colour. Port of skinTone (materials.ts) and lipRings (headplan.ts).
/// </summary>
public static class SkinPaint
{
    static float Ease(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static (float h, float s, float l) Hsl(Color c)
    {
        float max = MathF.Max(c.R, MathF.Max(c.G, c.B)), min = MathF.Min(c.R, MathF.Min(c.G, c.B));
        float l = (max + min) / 2, h = 0, s = 0;
        if (max != min)
        {
            float d = max - min;
            s = l <= 0.5f ? d / (max + min) : d / (2 - max - min);
            if (max == c.R) h = (c.G - c.B) / d + (c.G < c.B ? 6 : 0);
            else if (max == c.G) h = (c.B - c.R) / d + 2;
            else h = (c.R - c.G) / d + 4;
            h /= 6;
        }
        return (h, s, l);
    }

    static Color FromHsl(float h, float s, float l)
    {
        h = ((h % 1) + 1) % 1; s = Math.Clamp(s, 0, 1); l = Math.Clamp(l, 0, 1);
        if (s == 0) return new Color(l, l, l);
        float p = l <= 0.5f ? l * (1 + s) : l + s - l * s, q = 2 * l - p;
        float Hue(float t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1f / 6) return q + (p - q) * 6 * t;
            if (t < 0.5f) return p;
            if (t < 2f / 3) return q + (p - q) * 6 * (2f / 3 - t);
            return q;
        }
        return new Color(Hue(h + 1f / 3), Hue(h), Hue(h - 1f / 3));
    }

    /// <summary>The skin's colour as drawn (skinTone in materials.ts), linear.</summary>
    public static Color SkinTone(string hex)
    {
        var c = Hex.Linear(hex);
        var (h, s, l) = Hsl(c);
        float fair = Math.Clamp((l - 0.62f) / 0.22f, 0, 1);
        float deep = Math.Clamp((0.3f - l) / 0.25f, 0, 1);
        c = FromHsl(h + 0.006f * deep, MathF.Min(1, s * (1 + 1.2f * fair) * (1 + 0.08f * deep)), l * (1 - 0.07f * fair) * (1 + 0.95f * deep));
        float light = Math.Clamp((l - 0.3f) / 0.3f, 0, 1);
        c.G *= 1 - 0.17f * light;
        c.B *= 1 - 0.3f * light;
        return c;
    }

    static short[]? _rings;
    /// <summary>Edges from the line between the lips, over the skin (lipRings in headplan.ts).</summary>
    public static short[] LipRings(HumanAsset asset)
    {
        if (_rings is not null) return _rings;
        int n = asset.Welded;
        var ring = new short[n];
        Array.Fill(ring, (short)-1);
        var (start, list) = asset.Neighbours();
        var mouth = new HashSet<int>(); foreach (var v in asset.Landmarks["mouthInterior"]) mouth.Add(v);
        var front = new List<int>(); foreach (var v in asset.Landmarks["lipLoop"]) { front.Add(v); ring[v] = 0; }
        for (short d = 1; d < 40 && front.Count > 0; d++)
        {
            var next = new List<int>();
            foreach (var v in front)
                for (int i = start[v]; i < start[v + 1]; i++)
                {
                    int u = list[i];
                    if (ring[u] < 0 && !mouth.Contains(u)) { ring[u] = d; next.Add(u); }
                }
            front = next;
        }
        return _rings = ring;
    }

    /// <summary>Paint every welded vertex of a shaped person.</summary>
    public static Color[] Paint(ShapedPerson person)
    {
        var look = person.Look;
        var m = person.Human; var asset = m.Asset; var P = m.Positions;
        int n = asset.Welded;
        bool fem = look.Feminine;
        var skin = SkinTone(look.Skin);
        var deepSkin = skin * new Color(0.62f, 0.42f, 0.4f);
        var colors = new Color[n];
        Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        for (int v = 0; v < n; v++) colors[v] = skin;
        var face = asset.FaceSkin();

        // ---- lips: the rings from the line between them out to the edge of the red.
        var rings = LipRings(asset);
        var lipLoop = asset.Landmarks["lipLoop"];
        var corners = asset.Landmarks["mouthCorners"];
        float half = 0; var mouthC = Vector3.Zero;
        foreach (var v in lipLoop) mouthC += At(v) / lipLoop.Length;
        foreach (var v in corners) half = MathF.Max(half, MathF.Abs(P[v * 3] - mouthC.X));
        int seamRing = 6; float gap = float.PositiveInfinity;
        for (int k = 3; k <= 12; k++)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity; int c = 0;
            for (int v = 0; v < n; v++) if (rings[v] == k && MathF.Abs(P[v * 3]) < half * 0.25f) { lo = MathF.Min(lo, P[v * 3 + 1]); hi = MathF.Max(hi, P[v * 3 + 1]); c++; }
            if (c < 2) continue;
            if (hi - lo < gap) { gap = hi - lo; seamRing = k; }
        }
        int red = seamRing + (fem ? 8 : 6);
        var natural = skin.Lerp(new Color(0.42f, 0.11f, 0.1f), fem ? 0.28f : 0.18f) * 0.92f;
        var tint = Hex.Linear(look.LipColor);
        var lip = natural.Lerp(tint * 0.95f, (float)(fem ? 0.25 + 0.7 * look.LipTint : 0.6 * look.LipTint));
        for (int v = 0; v < n; v++)
        {
            int r = rings[v];
            if (r < 0 || r > red + 2) continue;
            float w = 1 - Ease(red - 1.5f, red + 1.5f, r);
            // (The corners fade: the red narrows to nothing at each end.)
            float side = MathF.Abs(P[v * 3] - mouthC.X) / MathF.Max(half, 1e-4f);
            w *= 1 - Ease(0.85f, 1.08f, side);
            colors[v] = colors[v].Lerp(lip, w);
            // The line between them, a touch darker.
            if (r <= seamRing) colors[v] = colors[v].Lerp(lip * 0.55f, 0.6f * (1 - (float)r / (seamRing + 1)));
        }

        // ---- the brows, round the vertices the brow target lifts most.
        var browCol = Hex.Linear(look.HairColor).Lerp(new Color(0.02f, 0.015f, 0.012f), 0.35f) * 0.8f;
        float browW = (float)(0.35 + 0.65 * look.BrowWeight) * (fem ? 0.85f : 1f);
        foreach (var name in new[] { "browL", "browR" })
        {
            var brow = asset.Landmarks[name];
            if (brow.Length == 0) continue;
            var pts = new Vector3[brow.Length];
            for (int i = 0; i < brow.Length; i++) pts[i] = At(brow[i]);
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            foreach (var p in pts) { minX = MathF.Min(minX, MathF.Abs(p.X)); maxX = MathF.Max(maxX, MathF.Abs(p.X)); }
            float sign = MathF.Sign(pts[0].X);
            for (int v = 0; v < n; v++)
            {
                if (face[v] < 0.3f || P[v * 3] * sign <= 0) continue;
                var q = At(v);
                float best = float.PositiveInfinity;
                foreach (var p in pts) { float d = (p - q).LengthSquared(); if (d < best) best = d; }
                best = MathF.Sqrt(best);
                // Thicker at the inner end, thinning to the tail.
                float u = Math.Clamp((MathF.Abs(q.X) - minX) / MathF.Max(1e-4f, maxX - minX), 0, 1);
                float thick = (fem ? 0.0034f : 0.0046f) * (1.15f - 0.55f * u);
                float w = (1 - Ease(thick * 0.6f, thick * 1.4f, best)) * browW;
                if (w > 0) colors[v] = colors[v].Lerp(browCol, w);
            }
        }

        // ---- liner along the upper lid margin, and the lid's crease shade.
        var liner = new Color(0.03f, 0.02f, 0.02f);
        foreach (var (name, eyeAt) in new[] { ("eyeLidL", person.EyeL), ("eyeLidR", person.EyeR) })
        {
            var lid = asset.Landmarks[name];
            var upper = new List<Vector3>();
            foreach (var v in lid) if (P[v * 3 + 1] > eyeAt.Y - person.EyeRadius * 0.15f) upper.Add(At(v));
            if (upper.Count == 0) continue;
            float amount = (float)(fem ? 0.35 + 0.6 * look.Liner : 0.45);
            float reach = fem ? 0.0022f + 0.0018f * (float)look.Liner : 0.0016f;
            for (int v = 0; v < n; v++)
            {
                if (face[v] < 0.3f) continue;
                var q = At(v);
                if ((q - eyeAt).LengthSquared() > 0.03f * 0.03f) continue;
                if (q.Y < eyeAt.Y - person.EyeRadius * 0.3f) continue;
                float best = float.PositiveInfinity;
                foreach (var p in upper) best = MathF.Min(best, (p - q).LengthSquared());
                best = MathF.Sqrt(best);
                float w = (1 - Ease(reach * 0.4f, reach, best)) * amount;
                if (w > 0) colors[v] = colors[v].Lerp(liner, w);
            }
        }

        // ---- blush on the cheeks, a warm flush on the nose and ears.
        var blushCol = skin.Lerp(new Color(0.75f, 0.14f, 0.16f), 0.45f);
        float blush = (float)look.Blush * (fem ? 0.55f : 0.25f);
        foreach (var e in new[] { person.EyeL, person.EyeR })
        {
            var c = new Vector3(e.X * 1.08f, e.Y - 0.032f, e.Z - 0.004f);
            for (int v = 0; v < n; v++)
            {
                if (face[v] <= 0) continue;
                var q = At(v);
                float d2 = ((q.X - c.X) * (q.X - c.X) + (q.Y - c.Y) * (q.Y - c.Y) * 1.6f) / (0.022f * 0.022f);
                if (d2 > 9 || q.Z < c.Z - 0.03f) continue;
                colors[v] = colors[v].Lerp(blushCol, blush * MathF.Exp(-d2) * face[v]);
            }
        }

        // ---- the inside of the mouth and the sockets behind the eyes are in shadow.
        var mouthDark = new Color(0.12f, 0.03f, 0.035f);
        var socket = deepSkin * 0.5f;
        int rMouth = asset.RegionId("mouth"), rSL = asset.RegionId("socketL"), rSR = asset.RegionId("socketR");
        for (int r = 0; r < asset.Remap.Length; r++)
        {
            int reg = asset.Region[r];
            int v = asset.Remap[r];
            if (reg == rMouth && rings[v] != 0)
            {
                float d = (At(v) - mouthC).Length();
                colors[v] = mouthDark.Lerp(mouthDark * 0.4f, Ease(0.004f, 0.02f, d));
            }
            else if (reg == rSL || reg == rSR) colors[v] = socket;
        }
        return colors;
    }
}
