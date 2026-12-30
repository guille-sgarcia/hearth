using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.People;

/// <summary>Large shapes first. Warp the shell and its ribbons in the same
/// head space before pressing hats or simplifying, keeping the hair rig.</summary>
internal static class Groom
{
    static float Ramp(float start, float end, float t) => Mathf.SmoothStep(start, end, t);

    public static Vector3 Shape(HairLocks.Head h, Vector3 p)
    {
        float x = p.X / h.Rx, z = (p.Z - h.Cz) / h.Rz;
        float crown = Ramp(0.015f, h.Ry, p.Y - h.Cy);
        float side = Ramp(0.62f, 1.1f, MathF.Abs(x));
        float down = 1 - Ramp(h.EyeY - 0.01f, h.EyeY + 0.08f, p.Y);
        float sign = MathF.Sign(x);
        switch (h.Style)
        {
            case "sidepart":
                // Split the top diagonally and lay its weight across the right temple.
                float line = x + 0.38f - z * 0.12f;
                float roll = Ramp(-0.55f, 0.5f, z) * Ramp(0.155f, 0.215f, p.Y) * Ramp(-0.1f, 0.48f, line);
                float part = (1 - Ramp(0, 0.18f, MathF.Abs(line))) * crown * Ramp(-0.6f, 0, z);
                return p + new Vector3(0.034f * roll, -0.015f * roll * (0.5f + x) - 0.013f * part, 0.024f * roll);
            case "buzz":
                // (Close to the skin all over: lifted off it, its edge was a cap's.)
                return p;
            case "crop":
                float tuft = MathF.Sin(x * 10 + z * 2) * MathF.Cos(z * 9 - x * 3);
                float fringe = Ramp(0.1f, 0.75f, z) * Ramp(0.16f, 0.202f, p.Y);
                return p + new Vector3(-0.019f * crown, (0.008f * tuft - 0.005f) * crown - 0.018f * fringe,
                    (0.024f + 0.012f * tuft) * fringe);
            case "waves":
                float wave = MathF.Sin(42 * p.Y + sign * 0.7f + 3.1f * z);
                float body = (0.023f + 0.017f * wave) * down * side;
                return p + new Vector3(sign * (body + 0.005f * side), crown * (0.014f - 0.01f * x),
                    down * side * (0.014f + 0.011f * MathF.Cos(42 * p.Y + x * 3)));
            case "long":
                return p + new Vector3(0.005f * x, 0.009f * crown, 0.012f * down * side * Ramp(-0.1f, 0.55f, z));
            case "bob":
                float bell = Ramp(h.Bottom, h.Bottom + 0.065f, p.Y) * down;
                return p + new Vector3(0.008f * crown + sign * side * (0.009f * bell - 0.012f * down * (1 - bell)),
                    0.013f * down * (0.6f * x - z), 0.011f * bell * z);
            case "coils":
                float curl = MathF.Cos(13 * x + 6 * z) * MathF.Sin(12 * z - 61 * p.Y);
                return p + new Vector3(x, crown, z) * (0.015f + 0.0035f * curl) * Ramp(0.12f, 0.18f, p.Y);
            case "curls":
                // Broad clustered silhouette under the individual helical strands.
                float cluster = MathF.Cos(9 * x + z * 3) * MathF.Sin(z * 10 - p.Y * 54) * MathF.Cos(p.Y * 47 + x);
                float puff = (0.022f + 0.009f * cluster) * Ramp(h.Bottom, h.EyeY, p.Y);
                return p + new Vector3(x + 0.26f * crown, 1.25f * crown, z * 0.88f) * puff
                    + Vector3.Up * (0.026f * down * (1 - Ramp(h.Bottom, h.EyeY, p.Y)));
            default:
                return p;
        }
    }

    /// <summary>Which way a surface faces once it is shaped: carried along by two short steps laid on it, so the light finds the new form and not the old.</summary>
    public static Vector3 Turned(HairLocks.Head h, Vector3 p, Vector3 n)
    {
        const float e = 0.004f;
        var a = n.Cross(MathF.Abs(n.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized(); var b = n.Cross(a);
        var q = Shape(h, p); var turned = (Shape(h, p + a * e) - q).Cross(Shape(h, p + b * e) - q);
        return turned.LengthSquared() < 1e-14f ? n : turned.Normalized();
    }

    // A single soft arc across the brow. The growth solver stops at a
    // discrete step; ease out the last few millimetres of overshoot.
    public static void Fringe(HairLocks.Head h, HairLocks.Lock strand)
    {
        var pts = strand.Points;
        var tip = pts[^1];
        float x = tip.X / h.FaceHalf;
        float end = h.FringeY + 0.001f + 0.003f * x + 0.014f * MathF.Exp(-MathF.Pow((x - 0.46f) * 4, 2)) + (strand.Seed - 0.6f) * 0.013f;
        float delta = Math.Clamp(end - tip.Y, -0.009f, 0.022f);
        for (int i = 1; i < pts.Count; i++)
            pts[i] += new Vector3(x < 0.46f ? -0.007f : 0.004f, delta, 0.001f) * Ramp(0.4f, 1, i / (pts.Count - 1f));
        strand.Taper = 0.70f;
        strand.Point = 0.75f;
        strand.Sparse = 0.42f;
        strand.Blunt = 0.15f;
    }

    // Each section has a continuous core and two close wraps with opposite
    // phases. The core survives alone in the broad ribbon LOD.
    public static List<HairLocks.Lock> Locs(List<HairLocks.Lock> paths)
    {
        var sections = new List<HairLocks.Lock>();
        for (int i = 0; i < paths.Count; i += 5)
        {
            var path = paths[i];
            var pts = path.Points;
            if (pts.Count < 9) continue;
            float radius = 0.005f + 0.003f * path.Seed;
            int count = Math.Max(8, pts.Count - (int)(path.Seed * 7));
            for (int wrap = 0; wrap < 3; wrap++)
            {
                var loc = new HairLocks.Lock
                {
                    Points = [], Normals = [], Layer = path.Layer, Seed = (path.Seed + wrap * 0.27f) % 1,
                    Width = wrap == 0 ? radius : radius * 0.65f, Flat = 0.76f, Taper = 0.94f,
                    Point = 0.28f, Root = 0.8f, Blunt = 0.94f, Mass = 0.23f, Relief = 0.88f
                };
                for (int j = 0; j < count; j++)
                {
                    var along = (pts[Math.Min(j + 1, count - 1)] - pts[Math.Max(0, j - 1)]).Normalized();
                    var n = path.Normals[j];
                    float angle = path.Seed * 6 + j * 0.58f + wrap * MathF.PI;
                    var outwards = n * MathF.Cos(angle) + along.Cross(n) * MathF.Sin(angle);
                    // Separate the hanging lengths instead of letting them fall
                    // back onto the same smooth curtain as straight hair.
                    float loose = Ramp(0.15f, 0.85f, j / (count - 1f));
                    var drift = n * (0.003f + 0.024f * path.Seed * loose)
                        + along.Cross(n) * (0.012f * loose * MathF.Sin(path.Seed * 31 + j * 0.11f));
                    loc.Points.Add(pts[j] + drift + (wrap == 0 ? Vector3.Zero : outwards * (0.64f * radius)));
                    loc.Normals.Add(wrap == 0 ? n : (n + outwards * 0.58f).Normalized());
                }
                sections.Add(loc);
            }
        }
        return sections;
    }

    // A coil pinned to the crown. Overlapping wraps run from the tie to
    // the tucked centre. These are ordinary locks with the same four LODs.
    public static void Chignon(Vector3 tie, List<HairLocks.Lock> locks)
    {
        var axis = new Vector3(0, 0.83f, -0.56f).Normalized();
        var forward = Vector3.Right.Cross(axis);
        for (int i = 0; i < 32; i++)
        {
            float phase = i * MathF.Tau / 32, seed = i * 0.618034f % 1;
            var wrap = new HairLocks.Lock
            {
                Points = [], Normals = [], Width = 0.014f, Seed = seed, Root = 0.8f, Flat = 0.25f,
                Taper = 0.82f, Mass = 0, Layer = 0.5f + 0.45f * seed, Relief = 0.32f,
            };
            for (int j = 0; j <= 22; j++)
            {
                float t = j / 22f, angle = phase + 1.9f * t;
                var radial = Vector3.Right * MathF.Cos(angle) + forward * MathF.Sin(angle);
                float a = -1.3f + t * 3.2f;
                wrap.Points.Add(tie + radial * (0.051f + 0.005f * seed) * MathF.Cos(a) + axis * (0.022f + 0.041f * MathF.Sin(a)));
                wrap.Normals.Add(radial * MathF.Cos(a) + axis * MathF.Sin(a));
            }
            locks.Add(wrap);
        }
    }
}
