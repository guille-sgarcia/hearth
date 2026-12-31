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
                // (A parting is a line in the hair, not a cut in the head: what is beside it stands nearly as high on either side.)
                float roll = Ramp(-0.55f, 0.5f, z) * Ramp(0.155f, 0.215f, p.Y) * Ramp(-0.1f, 0.48f, line);
                float part = (1 - Ramp(0, 0.18f, MathF.Abs(line))) * crown * Ramp(-0.6f, 0, z);
                return p + new Vector3(0.034f * roll, -0.015f * roll * (0.5f + x) + 0.006f * (1 - Ramp(-0.5f, -0.05f, line)) * crown - 0.0045f * part, 0.024f * roll);
            case "buzz":
                // (Close to the skin all over: lifted off it, its edge was a cap's.)
                return p;
            case "crop":
                float tuft = MathF.Sin(x * 10 + z * 2) * MathF.Cos(z * 9 - x * 3);
                // (It comes forward little by little from the hairline up. All at once, and down as well, it was a roof over the forehead with a dark rim.)
                float fringe = Ramp(0.1f, 0.75f, z) * Ramp(0.004f, 0.048f, h.Line(p.X, p.Y, p.Z));
                return p + new Vector3(-0.019f * crown, (0.008f * tuft - 0.005f) * crown - 0.003f * fringe,
                    (0.012f + 0.010f * tuft) * fringe);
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

    /// <summary>
    /// The paths of a head of locs. They grow in two rows down either side of a clear parting and one fan over the back of the crown; each lies
    /// on the head down to behind the ear, and from there hangs as a string does over the back of the shoulder.
    /// </summary>
    public static List<HairLocks.Lock> LocPaths(HairLocks.Head h, Func<Vector3, Vector3> onto, Random random)
    {
        var paths = new List<HairLocks.Lock>();
        float R() => (float)random.NextDouble();
        void Path(Vector3 from, Vector3 by, Vector3 to, float layer)
        {
            var path = new HairLocks.Lock { Points = [], Normals = [], Seed = R(), Layer = layer };
            float thick = Radius(path.Seed);
            // (From just inside the hairline, wherever that is on this head.)
            from = from.Normalized(); for (int k = 0; k < 24; k++) { var at = onto(from); if (h.Line(at.X, at.Y, at.Z) > 0.007f) break; from = (from + new Vector3(0, 0.06f, 0)).Normalized(); }
            var centre = new Vector3(0, 0.125f, h.Cz);
            const int Over = 22;
            for (int i = 0; i <= Over; i++)
            {
                float t = i / (float)Over;
                var way = (from.Normalized() * ((1 - t) * (1 - t)) + by.Normalized() * (2 * t * (1 - t)) + to.Normalized() * (t * t)).Normalized();
                var p = onto(way); var n = (p - centre).Normalized();
                // (Out of the scalp over its first centimetre; the upper row over the lower.)
                path.Points.Add(p + n * (thick * (-1.2f + 1.7f * Ramp(0, 0.16f, t)) + layer * thick * 1.3f * Ramp(0.35f, 0.9f, t))); path.Normals.Add(n);
            }
            // The fall: straight down, clear of the neck and the back of the shoulder, settled as one string.
            var top = path.Points[^1]; float end = h.Bottom - 0.03f + 0.045f * R() - 0.012f * layer; int count = Math.Max(6, (int)((top.Y - end) / 0.008f));
            var z = new float[count + 1]; var need = new float[count + 1]; var x = new float[count + 1];
            float side = MathF.Sign(top.X), wide = MathF.Abs(top.X);
            for (int i = 0; i <= count; i++)
            {
                float y = top.Y + (end - top.Y) * i / count; x[i] = side * (wide - 0.10f * wide * Ramp(0, 1, i / (float)count)); z[i] = -top.Z; need[i] = float.NegativeInfinity;
                if (i == 0) continue;
                for (float w = z[0] + 0.14f; w > z[0] - 0.02f; w -= 0.002f) if (h.Body(x[i], y, -w) < thick + 0.003f + layer * thick * 1.2f) { need[i] = w; break; }
            }
            for (int i = 1; i <= count; i++) z[i] = MathF.Max(z[i - 1], need[i]);
            for (int pass = 0; pass < 80; pass++) { for (int i = 1; i < count; i++) z[i] = MathF.Max(need[i], (z[i - 1] + z[i + 1]) * 0.5f); z[count] = MathF.Max(need[count], z[count - 1] - 0.0008f); }
            float stray = (R() - 0.5f) * 0.012f;
            for (int i = 1; i <= count; i++)
            {
                float t = i / (float)count;
                path.Points.Add(new Vector3(x[i] + stray * t * t, top.Y + (end - top.Y) * t, -z[i])); path.Normals.Add(new Vector3(x[i], 0, -z[i] - h.Cz).Normalized());
            }
            paths.Add(path);
        }
        foreach (int s in new[] { 1, -1 })
        {
            const int Along = 13;
            for (int i = 0; i < Along; i++)
            {
                // From the forehead back along the parting: the first go behind the ear, the last down the middle of the back.
                float f = (i + 0.15f * (R() - 0.5f)) / (Along - 1), a = 1.25f - 2.15f * f;
                Path(new Vector3(s * 0.050f, MathF.Cos(a), MathF.Sin(a)), new Vector3(s * (0.95f - 0.42f * f), 0.62f, 0.34f - 1.05f * f), Behind(s, f, 0), 1);
            }
            const int Below = 9;
            for (int i = 0; i < Below; i++)
            {
                float f = (i + 0.15f * (R() - 0.5f)) / (Below - 1), a = 1.22f - 2.0f * f;
                Path(new Vector3(s * 0.62f, MathF.Cos(a) * 0.86f, MathF.Sin(a) * 0.80f), new Vector3(s * (0.99f - 0.45f * f), 0.34f, 0.10f - 0.85f * f), Behind(s, f * 0.96f + 0.02f, -0.02f), 0);
            }
        }
        // The back of the crown, where the parting ends: straight down.
        for (int i = -3; i <= 3; i++) Path(new Vector3(i * 0.11f, 0.78f - 0.03f * MathF.Abs(i), -0.60f), new Vector3(i * 0.17f, 0.36f, -0.93f), new Vector3(i * 0.125f, -0.10f, -1), 1);
        // And a second row under those, a half step on, so that nothing is seen between them.
        for (int i = -7; i < 7; i++) { float at = (i + 0.5f) * 0.085f; Path(new Vector3(at * 0.9f, 0.62f, -0.78f), new Vector3(at * 1.2f, 0.25f, -0.97f), new Vector3(at * 1.15f, -0.12f, -1), 0); }
        return paths;

        // (An angle round the head from straight ahead: the ear is at a right angle.)
        static Vector3 Behind(int s, float f, float low) { float a = 1.98f + 0.80f * f; return new Vector3(s * MathF.Sin(a), -0.10f + low, MathF.Cos(a)); }
    }

    static float Radius(float seed) => 0.0072f + 0.0020f * seed;

    /// <summary>A rope of matted hair along each path: round, a little uneven, its surface wound.</summary>
    public static List<HairLocks.Lock> Locs(List<HairLocks.Lock> paths)
    {
        var ropes = new List<HairLocks.Lock>();
        foreach (var path in paths)
            ropes.Add(new HairLocks.Lock { Points = path.Points, Normals = path.Normals, Seed = path.Seed, Layer = 0.35f + 0.45f * path.Layer, Width = Radius(path.Seed), Rope = true, Mass = 0 });
        return ropes;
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
