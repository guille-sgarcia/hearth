using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;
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

    /// <summary>The skin's colour as drawn (skinTone in materials.ts), linear: the core palette's, so a recolour matches a build.</summary>
    public static Color SkinTone(string hex)
    {
        var c = LookPalette.SkinTone(hex);
        return new Color(c.R, c.G, c.B);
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

    /// <summary>Which ring round the mouth is the line between the lips, and which the edge of their red.</summary>
    public static (int Seam, int Edge) Red(ShapedPerson person)
    {
        var asset = person.Human.Asset; var P = person.Human.Positions; int n = asset.Welded;
        var rings = LipRings(asset);
        float mid = 0, half = 0;
        foreach (var v in asset.Landmarks["lipLoop"]) mid += P[v * 3] / asset.Landmarks["lipLoop"].Length;
        foreach (var v in asset.Landmarks["mouthCorners"]) half = MathF.Max(half, MathF.Abs(P[v * 3] - mid));
        int seamRing = 6; float gap = float.PositiveInfinity;
        for (int k = 3; k <= 12; k++)
        {
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity; int c = 0;
            for (int v = 0; v < n; v++) if (rings[v] == k && MathF.Abs(P[v * 3]) < half * 0.25f) { lo = MathF.Min(lo, P[v * 3 + 1]); hi = MathF.Max(hi, P[v * 3 + 1]); c++; }
            if (c < 2) continue;
            if (hi - lo < gap) { gap = hi - lo; seamRing = k; }
        }
        return (seamRing, seamRing + (person.Look.Feminine ? 8 : 6));
    }

    /// <summary>
    /// Paint every welded vertex of a shaped person, as inks on the skin palette (skin, the sockets'
    /// shade, the lips; <see cref="LookPalette"/>): the skin material holds the colours, so a new skin
    /// tone or lip colour is a change of material parameters, not of the mesh.
    /// </summary>
    public static PaintInk[] Paint(ShapedPerson person)
    {
        var look = person.Look;
        var m = person.Human; var asset = m.Asset; var P = m.Positions;
        int n = asset.Welded;
        var skin = PaintInk.Slot(LookPalette.SKIN);
        var lip = PaintInk.Slot(LookPalette.LIP);
        var colors = new PaintInk[n];
        Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        for (int v = 0; v < n; v++) colors[v] = skin;

        // ---- where blood is near the surface, or the skin is rubbed: fingers and their knuckles, elbows, knees, ears.
        var marks = person.Plan.Marks;
        var flush = (skin * 0.86f + lip * 0.17f);
        var lobe = Vector3.Zero;
        if (asset.Landmarks.TryGetValue("earLobeL", out var lobes)) foreach (var v in lobes) lobe += At(v) / lobes.Length;
        for (int v = 0; v < n; v++)
        {
            var p = At(v); p.X = MathF.Abs(p.X);
            float hand = asset.BoneWeight(v, Bone.HandL) + asset.BoneWeight(v, Bone.HandR), much = 0;
            if (hand > 0.4f)
            {
                float down = (p - marks.Wrist).Length();
                much = 0.55f * Ease(0.095f, 0.165f, down) + 0.45f * MathF.Exp(-MathF.Pow((down - 0.092f) / 0.012f, 2));
            }
            else if (hand <= 0)
            {
                much = MathF.Max(0.6f * (1 - Ease(0.03f, 0.065f, (p - marks.Elbow).Length())) * (p.Z < marks.Elbow.Z ? 1 : 0.2f),
                    0.45f * (1 - Ease(0.03f, 0.08f, (p - marks.Knee).Length())) * (p.Z > marks.Knee.Z ? 1 : 0.2f));
            }
            // (An ear: what stands out past the lobe's root, from it up a finger's length.)
            if (lobe != Vector3.Zero && p.Y > lobe.Y - 0.008f && p.Y < lobe.Y + 0.07f && p.Z < lobe.Z + 0.022f && p.Z > lobe.Z - 0.045f)
            {
                float ear = Ease(lobe.X - 0.004f, lobe.X + 0.006f, p.X);
                much = MathF.Max(much, 0.75f * ear);
                colors[v] = colors[v].Lerp(flush, much);
                // How thin it is: light from behind glows through.
                colors[v] = colors[v] + new PaintInk(Rgb.Black, 0, 0, 0, ear);
                continue;
            }
            if (much > 0.01f) colors[v] = colors[v].Lerp(flush, MathF.Min(1, much));
        }

        // ---- lips: the rings from the line between them out to the edge of the red.
        var rings = LipRings(asset);
        var lipLoop = asset.Landmarks["lipLoop"];
        var corners = asset.Landmarks["mouthCorners"];
        float half = 0; var mouthC = Vector3.Zero;
        foreach (var v in lipLoop) mouthC += At(v) / lipLoop.Length;
        foreach (var v in corners) half = MathF.Max(half, MathF.Abs(P[v * 3] - mouthC.X));
        var (seamRing, red) = Red(person);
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
            if (r <= seamRing) colors[v] = colors[v].Lerp(lip * 0.55f, 0.6f * (1 - (float)r / (seamRing + 1)) * (1 - 0.7f * Ease(0.75f, 1, side)));
        }

        // (The brows, the lids and liner, blush and the face's light and shade are painted into an
        // image laid over this: FacePaint.)

        // ---- the inside of the mouth and the sockets behind the eyes are in shadow.
        var mouthDark = new Rgb(0.075f, 0.016f, 0.017f);
        var socket = PaintInk.Slot(LookPalette.SOCKET);
        int rMouth = asset.RegionId("mouth"), rSL = asset.RegionId("socketL"), rSR = asset.RegionId("socketR");
        for (int r = 0; r < asset.Remap.Length; r++)
        {
            int reg = asset.Region[r];
            int v = asset.Remap[r];
            if (reg == rMouth && rings[v] != 0)
            {
                float d = (At(v) - mouthC).Length();
                colors[v] = PaintInk.Const(mouthDark.Lerp(mouthDark * 0.4f, Ease(0.004f, 0.02f, d)));
                // (Far from the middle is not deep in: where the lips end the lining is their own red. Dark as the throat, an open mouth had a black pit at either corner.)
                float end = Ease(0.50f, 0.80f, MathF.Abs(P[v * 3] - mouthC.X) / MathF.Max(half, 1e-4f)) * Ease(mouthC.Z - 0.044f, mouthC.Z - 0.022f, P[v * 3 + 2]);
                colors[v] = colors[v].Lerp(lip * 0.78f, 0.95f * end);
            }
            else if (reg == rSL || reg == rSR) colors[v] = socket;
        }
        return colors;
    }
}
