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
                // A swept quiff rolls forward and right, a little valley at the part.
                float roll = Ramp(-0.24f, 0.58f, z) * Ramp(0.16f, 0.212f, p.Y) * Ramp(-0.52f, 0.05f, x);
                return p + new Vector3(0.032f * roll, 0.031f * roll + 0.008f * crown, 0.042f * roll);
            case "buzz":
                // A short, squared brush over faded sides.
                return p + new Vector3(0.009f * x, 0.02f * (1 - crown) + 0.004f, 0.008f * z) * Ramp(0.15f, 0.204f, p.Y);
            case "crop":
                float tuft = MathF.Sin(x * 11 + z * 2) * MathF.Cos(z * 10 - x * 3);
                return p + new Vector3(-0.014f, 0.009f * tuft - 0.004f, 0.013f + 0.009f * tuft) * crown;
            case "waves":
                float wave = MathF.Sin(53 * p.Y + sign * 0.7f + 1.6f * z);
                float body = (0.026f + 0.019f * wave) * down * side;
                return p + new Vector3(sign * (body + 0.008f * side), crown * (0.014f - 0.01f * x), z * body * 0.5f + down * side * 0.018f);
            case "long":
                return p + new Vector3(0.005f * x, 0.009f * crown, 0.012f * down * side * Ramp(-0.1f, 0.55f, z));
            case "bob":
                float bell = Ramp(h.Bottom, h.Bottom + 0.055f, p.Y) * down;
                return p + new Vector3(sign * side * 0.021f * bell, 0.006f * crown, 0.008f * bell * z);
            case "curls":
                // Broad clustered silhouette under the individual helical strands.
                float cluster = MathF.Cos(9 * x + z * 3) * MathF.Sin(z * 10 - p.Y * 54) * MathF.Cos(p.Y * 47 + x);
                float puff = (0.022f + 0.009f * cluster) * Ramp(h.Bottom, h.EyeY, p.Y);
                return p + new Vector3(x + 0.26f * crown, 1.45f * crown, z * 0.88f) * puff;
            default:
                return p;
        }
    }

    // A single soft arc across the brow. The growth solver stops at a
    // discrete step; ease out the last few millimetres of overshoot.
    public static void Fringe(HairLocks.Head h, HairLocks.Lock strand)
    {
        var pts = strand.Points;
        var tip = pts[^1];
        float x = tip.X / h.FaceHalf;
        float end = h.FringeY - 0.004f + 0.009f * x * x + 0.002f * MathF.Sin(x * 7) + strand.Seed * 0.002f;
        float delta = Math.Clamp(end - tip.Y, -0.009f, 0.013f);
        for (int i = 1; i < pts.Count; i++)
            pts[i] += Vector3.Up * delta * Ramp(0.5f, 1, i / (pts.Count - 1f));
        strand.Taper = 0.94f;
        strand.Point = 0.18f;
        strand.Sparse = 0.19f;
        strand.Blunt = 0.92f;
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
