using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The painted skin, per welded vertex (linear colour; the material multiplies nothing more).
/// The head subdivision makes the face fine enough (2-3 mm) to carry the lips' red and the dark of
/// the mouth and sockets as vertex colour; the rest of the face's painting is FacePaint's image.
/// Port of skinTone (materials.ts) and lipRings (headplan.ts).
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

        // (The brows, the lids and liner, blush and the face's light and shade are painted into an
        // image laid over this: FacePaint.)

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
