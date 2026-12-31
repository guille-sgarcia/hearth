using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Hearth.People;

/// <summary>
/// The fine shape of skin that the body mesh is too coarse to carry: the folds, creases, bones and
/// tendons of a real body as heights over the skin, worked out once in code for the average body and
/// laid out on the mesh's own atlas, so a mark follows the flesh it belongs to whatever a person's
/// shape is. One pair of maps serves everyone; how much of each kind a person shows is theirs
/// (<see cref="SkinRelief"/>).
/// </summary>
public static class ReliefMap
{
    /// <summary>What a height belongs to; four to a map.</summary>
    public enum Kind { Fine, Age, Smile, Brow, Bone, Muscle, Frown, Vein }

    /// <summary>The largest height each kind holds, in metres (its map stores a share of it).</summary>
    public static readonly float[] Reach = [0.0006f, 0.0016f, 0.0014f, 0.001f, 0.006f, 0.005f, 0.0014f, 0.0014f];

    /// <summary>A mark: a line over the skin, or (one point) a rounded spot.</summary>
    readonly struct Mark
    {
        public required Kind Kind { get; init; }
        public required Vector3[] Path { get; init; }
        /// <summary>Half width and height (a groove is negative), in metres.</summary>
        public required float Wide { get; init; }
        public required float High { get; init; }
        /// <summary>A groove's raised lips, as a share of its depth.</summary>
        public float Lips { get; init; }
        /// <summary>How far the line wanders, in metres.</summary>
        public float Wander { get; init; }
        /// <summary>0 fades to nothing at both ends, 1 keeps its height.</summary>
        public float Ends { get; init; }
        /// <summary>Only skin facing this way takes the mark (zero: any).</summary>
        public Vector3 Facing { get; init; }
        /// <summary>The skin the mark's lip is raised on: a fold hangs from this side.</summary>
        public Vector3 Hang { get; init; }

        public (Vector3 Lo, Vector3 Hi) Box()
        {
            Vector3 lo = Path[0], hi = Path[0];
            foreach (var p in Path) { lo = lo.Min(p); hi = hi.Max(p); }
            var pad = Vector3.One * (Wide * 3.2f + Wander);
            return (lo - pad, hi + pad);
        }

        public float At(Vector3 p, Vector3 n)
        {
            float face = 1;
            if (Facing != Vector3.Zero) { face = Smooth(0f, 0.45f, n.Dot(Facing)); if (face <= 0) return 0; }
            if (Wander > 0) p += Wobble(p, 95) * Wander;
            float best = float.MaxValue, along = 0, total = 0; Vector3 off = default;
            for (int i = 0; i + 1 < Path.Length; i++) total += (Path[i + 1] - Path[i]).Length();
            if (Path.Length == 1) { off = p - Path[0]; best = off.LengthSquared(); }
            float run = 0;
            for (int i = 0; i + 1 < Path.Length; i++)
            {
                var ab = Path[i + 1] - Path[i]; float l = ab.Length();
                float t = Math.Clamp((p - Path[i]).Dot(ab) / MathF.Max(1e-9f, l * l), 0, 1);
                var o = p - (Path[i] + ab * t); float d2 = o.LengthSquared();
                if (d2 < best) { best = d2; along = (run + t * l) / total; off = o; }
                run += l;
            }
            float d = MathF.Sqrt(best) / Wide;
            if (d > 3.2f) return 0;
            float taper = Path.Length == 1 ? 1 : Ends + (1 - Ends) * MathF.Min(1, 1.35f * MathF.Sin(MathF.PI * Math.Clamp(along, 0, 1)));
            float h = MathF.Exp(-d * d);
            if (Lips > 0)
            {
                float side = Hang == Vector3.Zero ? 1 : 1 + 0.9f * Math.Clamp(off.Dot(Hang) / Wide, -1, 1);
                h -= Lips * side * MathF.Exp(-(d - 1.9f) * (d - 1.9f) * 1.6f);
            }
            return High * h * taper * face;
        }
    }

    static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

    static uint Hash(int x, int y, int z) { uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791); h ^= h >> 13; h *= 0x5bd1e995; return h ^ (h >> 15); }
    static float Value(Vector3 p)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
        float fx = p.X - x, fy = p.Y - y, fz = p.Z - z; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float V(int i, int j, int k) => (Hash(x + i, y + j, z + k) & 0xffff) / 65535f;
        float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(V(0, 0, 0), V(1, 0, 0), fx), L(V(0, 1, 0), V(1, 1, 0), fx), fy), L(L(V(0, 0, 1), V(1, 0, 1), fx), L(V(0, 1, 1), V(1, 1, 1), fx), fy), fz);
    }
    static Vector3 Wobble(Vector3 p, float f) => new(Value(p * f) - 0.5f, Value(p * f + new Vector3(31, 7, 3)) - 0.5f, Value(p * f + new Vector3(5, 41, 17)) - 0.5f);

    /// <summary>The distance to the nearest edge between scattered cells: fine crossed lines, as on the back of a hand.</summary>
    static float Cracks(Vector3 p)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z); float a = 9, b = 9;
        for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
        {
            uint h = Hash(x + i, y + j, z + k);
            var c = new Vector3(x + i + (h & 1023) / 1023f, y + j + ((h >> 10) & 1023) / 1023f, z + k + ((h >> 20) & 1023) / 1023f);
            float d = (c - p).Length(); if (d < a) { b = a; a = d; } else if (d < b) b = d;
        }
        return b - a;
    }

    /// <summary>The average body the marks are placed on, and where its features are.</summary>
    sealed class Body
    {
        public required HumanAsset Asset; public required float[] P, N, J;
        public Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        public Vector3 Normal(int v) => new(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]);
        public Vector3 Joint(string n) { int i = Asset.Joint[n] * 3; return new(J[i], J[i + 1], J[i + 2]); }
        /// <summary>The point of the skin nearest to one, among skin facing <paramref name="facing"/>.</summary>
        public Vector3 On(Vector3 p, Vector3 facing = default)
        {
            float best = float.MaxValue; int at = 0;
            for (int v = 0; v < Asset.Welded; v++)
            {
                float d = (At(v) - p).LengthSquared();
                if (d < best && (facing == default || Normal(v).Dot(facing) > 0.25f)) { best = d; at = v; }
            }
            // (Onto the skin's plane there, not to the vertex itself: a line stays a line.)
            var n = Normal(at); return p - n * (p - At(at)).Dot(n);
        }
        /// <summary>The front of the face at (x, y).</summary>
        public Vector3 Face(float x, float y)
        {
            float best = float.MaxValue; int at = 0;
            for (int v = 0; v < Asset.Welded; v++)
            {
                float dx = P[v * 3] - x, dy = P[v * 3 + 1] - y, dz = MathF.Max(0, 0.2f - P[v * 3 + 2]) * 0.03f, d = dx * dx + dy * dy + dz * dz;
                if (N[v * 3 + 2] > 0.1f && d < best && _skin[v]) { best = d; at = v; }
            }
            var n = Normal(at); var q = At(at);
            return new Vector3(x, y, n.Z > 0.25f ? q.Z - ((x - q.X) * n.X + (y - q.Y) * n.Y) / n.Z : q.Z);
        }
        bool[] _skin = [];
        public void Ready() { var f = Asset.FaceSkin(); _skin = new bool[f.Length]; for (int v = 0; v < f.Length; v++) _skin[v] = f[v] > 0.02f; }
    }

    static Body Average(HumanAsset asset)
    {
        var p = (float[])asset.Positions.Clone(); var j = (float[])asset.JointBase.Clone();
        foreach (var name in new[] { "race-female", "race-male" }) HumanMorph.AddTarget(asset, asset.TargetByName[name], 0.5, p, j);
        var b = new Body { Asset = asset, P = p, J = j, N = HumanMorph.WeldedNormals(asset, p) };
        b.Ready(); return b;
    }

    // ---------------------------------------------------------------- where the marks are

    static List<Mark> Marks(Body b, float[] finger, Vector3[] knuckles)
    {
        var marks = new List<Mark>();
        var L = b.Asset.Landmarks;
        Vector3 Far(ushort[] loop, Func<Vector3, float> by) { Vector3 best = b.At(loop[0]); foreach (var v in loop) if (by(b.At(v)) > by(best)) best = b.At(v); return best; }
        Vector3 outer = Far(L["eyeLidL"], p => p.X), inner = Far(L["eyeLidL"], p => -p.X), under = Far(L["eyeLidL"], p => -p.Y), over = Far(L["eyeLidL"], p => p.Y);
        Vector3 corner = Far(L["mouthCorners"], p => p.X), lipLow = Far(L["lipLoop"], p => -p.Y);
        float eyeY = (outer.Y + inner.Y) / 2, mouthY = corner.Y, eyeX = b.Joint("eyeL").X;
        // The nose: its tip on the middle line, and the wing beside it.
        Vector3 tip = new(0, 0, -9), wing = Vector3.Zero;
        var face = b.Asset.FaceSkin();
        for (int v = 0; v < b.Asset.Welded; v++) { var p = b.At(v); if (face[v] > 0.3f && MathF.Abs(p.X) < 0.004f && p.Y < eyeY - 0.015f && p.Y > mouthY + 0.01f && p.Z > tip.Z) tip = p; }
        wing = b.Face(0.0175f, tip.Y - 0.003f);

        void Line(Kind kind, float wide, float high, float lips, float wander, Vector3[] path, float ends = 0, Vector3 facing = default, Vector3 hang = default) =>
            marks.Add(new Mark { Kind = kind, Wide = wide, High = high, Lips = lips, Wander = wander, Path = path, Ends = ends, Facing = facing, Hang = hang });
        void Spot(Kind kind, float wide, float high, Vector3 at, Vector3 facing = default) => marks.Add(new Mark { Kind = kind, Wide = wide, High = high, Path = [at], Facing = facing });
        // A line down the front of the face through (x, y) points, on either side (each side a little its own).
        void Both(Action<float> draw) { draw(1); draw(-1); }
        Vector3[] Front(float s, params (float x, float y)[] pts)
        {
            var fine = new List<Vector3>();
            for (int i = 0; i + 1 < pts.Length; i++)
                for (int k = 0; k < 4; k++) { float t = k / 4f; fine.Add(b.Face(s * (pts[i].x + (pts[i + 1].x - pts[i].x) * t), pts[i].y + (pts[i + 1].y - pts[i].y) * t)); }
            fine.Add(b.Face(s * pts[^1].x, pts[^1].y));
            return fine.ToArray();
        }

        // Across the forehead, for a raised brow and for age: broken, uneven, bowed over each eye.
        for (int i = 0; i < 5; i++)
        {
            float y = over.Y + 0.031f + i * 0.0082f + (i % 2) * 0.001f, w = 0.041f - MathF.Abs(i - 1.5f) * 0.004f;
            foreach (var (kind, depth) in new[] { (Kind.Brow, 0.0006f), (Kind.Age, 0.00042f) })
                Line(kind, 0.0015f, -depth * (1 - 0.1f * i), 0.22f, 0.0035f, Front(1, (-w, y - 0.003f), (-w * 0.55f, y + 0.002f), (0, y - 0.0015f), (w * 0.5f, y + 0.0025f), (w, y - 0.003f)));
        }
        Both(s =>
        {
            // Between the brows.
            foreach (var (kind, depth) in new[] { (Kind.Frown, 0.001f), (Kind.Age, 0.0003f) })
                Line(kind, 0.0018f, -depth, 0.3f, 0.002f, Front(s, (0.0085f + 0.001f * s, over.Y + 0.004f), (0.0075f, over.Y + 0.016f), (0.0095f, over.Y + 0.026f)));
            // The brow gathered over the inner eye when it is drawn down.
            Line(Kind.Frown, 0.005f, 0.0009f, 0, 0, Front(s, (0.014f, over.Y + 0.012f), (0.026f, over.Y + 0.017f)));
            // From the outer corner of the eye.
            for (int i = 0; i < 4; i++)
            {
                float up = (i - 1.3f) * 0.0062f, len = 0.017f - 0.002f * MathF.Abs(i - 1.5f);
                foreach (var (kind, depth) in new[] { (Kind.Smile, 0.0006f), (Kind.Age, 0.00034f) })
                    Line(kind, 0.0011f, -depth, 0.2f, 0.0025f, Front(s, (outer.X + 0.0045f, outer.Y + up * 0.45f), (outer.X + 0.0045f + len * 0.5f, outer.Y + up * 0.95f - 0.001f), (outer.X + 0.0045f + len, outer.Y + up * 1.6f - 0.003f)), 0.1f);
            }
            // Under the eye: the edge of the socket, the fold beneath the lid, and fine lines between.
            Line(Kind.Age, 0.0028f, -0.0011f, 0.35f, 0.001f, Front(s, (inner.X + 0.0005f, inner.Y - 0.005f), (inner.X + 0.009f, under.Y - 0.0095f), (eyeX + 0.004f, under.Y - 0.0115f), (outer.X - 0.002f, under.Y - 0.008f)), 0, default, Vector3.Up);
            Line(Kind.Fine, 0.0009f, -0.00022f, 0.3f, 0.0015f, Front(s, (inner.X + 0.004f, under.Y - 0.0035f), (eyeX, under.Y - 0.0045f), (outer.X, under.Y - 0.001f)));
            for (int i = 0; i < 3; i++)
                Line(Kind.Age, 0.0008f, -0.00016f, 0.2f, 0.003f, Front(s, (inner.X + 0.005f + i * 0.002f, under.Y - 0.003f - i * 0.0022f), (eyeX + 0.005f, under.Y - 0.0045f - i * 0.0024f), (outer.X + 0.003f, under.Y - 0.001f - i * 0.003f)));
            // The fold from the wing of the nose round the mouth, the cheek hanging over it; then down from the corner.
            var fold = Front(s, (wing.X * 1.02f, wing.Y + 0.006f), (wing.X + 0.007f, wing.Y - 0.004f), (corner.X + 0.0045f, mouthY + 0.011f), (corner.X + 0.0095f, mouthY - 0.001f), (corner.X + 0.0085f, mouthY - 0.011f));
            var outward = new Vector3(s, 0.35f, 0).Normalized();
            Line(Kind.Smile, 0.0036f, -0.0011f, 0.3f, 0.001f, fold, 0.05f, default, outward);
            Line(Kind.Age, 0.0034f, -0.0011f, 0.28f, 0.001f, fold, 0.05f, default, outward);
            Line(Kind.Fine, 0.0045f, -0.0004f, 0.2f, 0, fold[..^3], 0, default, outward);
            Line(Kind.Age, 0.0026f, -0.0008f, 0.25f, 0.0012f, Front(s, (corner.X + 0.0015f, mouthY - 0.003f), (corner.X + 0.004f, mouthY - 0.012f), (corner.X + 0.0035f, mouthY - 0.022f)), 0, default, outward);
            // The corner of the mouth, pressed in.
            Spot(Kind.Fine, 0.0028f, -0.0005f, b.Face(s * (corner.X + 0.0016f), mouthY));
            // The cheek raised by a smile, creasing beside the mouth.
            Line(Kind.Smile, 0.0016f, -0.0005f, 0.3f, 0.001f, Front(s, (corner.X + 0.016f, mouthY + 0.012f), (corner.X + 0.0185f, mouthY), (corner.X + 0.015f, mouthY - 0.012f)));
            // The two ridges from the nose to the lip.
            Line(Kind.Fine, 0.002f, 0.00016f, 0, 0, Front(s, (0.0035f, tip.Y - 0.0155f), (0.0052f, mouthY + 0.0095f)), 0.4f);
        });
        // The hollow between the ridges; the fold over the chin; lines into the lips.
        Line(Kind.Fine, 0.0026f, -0.00014f, 0, 0, Front(1, (0, tip.Y - 0.0155f), (0, mouthY + 0.0105f)), 0.3f);
        Line(Kind.Age, 0.0024f, -0.0007f, 0.3f, 0.001f, Front(1, (-0.014f, lipLow.Y - 0.0125f), (0, lipLow.Y - 0.0095f), (0.014f, lipLow.Y - 0.0125f)));
        for (int i = -11; i <= 11; i++)
        {
            float x = i * 0.00195f + (Value(new Vector3(i * 3.1f, 0.5f, 0.5f)) - 0.5f) * 0.0011f;
            float own = 0.35f + 0.65f * Value(new Vector3(i * 5.7f, 3.5f, 1.5f)), end = 0.55f + 0.45f * Value(new Vector3(i * 2.3f, 8.5f, 4.5f));
            Line(Kind.Fine, 0.00048f, -0.00009f * own, 0.2f, 0.0012f, Front(1, (x, mouthY + 0.0006f), (x * 0.98f, mouthY + 0.0062f * end)));
            Line(Kind.Fine, 0.00052f, -0.00012f * own, 0.2f, 0.0012f, Front(1, (x, mouthY - 0.0012f), (x * 0.96f, mouthY - 0.0085f * end)));
            if (Math.Abs(i) < 9 && i % 2 == 0) Line(Kind.Age, 0.0008f, -0.00026f * (0.5f + own), 0.2f, 0.0015f, Front(1, (x * 1.25f, mouthY + 0.0068f), (x * 1.35f, mouthY + 0.0135f)));
        }

        // The neck: rings round the front, the two long muscles from behind the ear to the breastbone,
        // the windpipe and the notch under it.
        Vector3 neck = b.Joint("neck"), shoulder = b.Joint("armL"), elbow = b.Joint("foreL"), wrist = b.Joint("handL"), knee = b.Joint("shinL"), ankle = b.Joint("footL"), hip = b.Joint("legL");
        Vector3 Neck(float x, float y) => b.On(new Vector3(x, y, 0.08f - x * x * 6), new Vector3(0, 0, 1));
        for (int i = 0; i < 3; i++)
        {
            float y = neck.Y + 0.002f + i * 0.0165f;
            Line(Kind.Age, 0.0021f, -0.0007f, 0.2f, 0.004f, [Neck(-0.045f, y + 0.01f), Neck(-0.022f, y + 0.003f), Neck(0, y), Neck(0.022f, y + 0.003f), Neck(0.045f, y + 0.01f)]);
            Line(Kind.Fine, 0.0014f, -0.0001f, 0.15f, 0.005f, [Neck(-0.04f, y + 0.012f), Neck(-0.02f, y + 0.005f), Neck(0, y + 0.003f), Neck(0.02f, y + 0.005f), Neck(0.04f, y + 0.012f)]);
        }
        var ear = b.At(L["earLobeL"][0]);
        var notch = b.On(new Vector3(0, neck.Y - 0.055f, 0.1f), new Vector3(0, 0, 1));
        Spot(Kind.Bone, 0.0125f, -0.0035f, notch);
        Both(s =>
        {
            var m = new Vector3(s, 1, 1);
            Vector3 mast = b.On(new Vector3(ear.X - 0.004f, ear.Y - 0.012f, ear.Z - 0.012f) * m), end = b.On((notch + new Vector3(0.0135f, 0.002f, 0)) * m, new Vector3(0, 0, 1));
            var cord = new Vector3[7]; for (int i = 0; i < 7; i++) cord[i] = b.On(mast.Lerp(end, i / 6f) + new Vector3(0, 0, 0.02f));
            Line(Kind.Bone, 0.0085f, 0.0026f, 0.25f, 0, cord, 0.1f);
            Line(Kind.Age, 0.0035f, 0.0011f, 0.3f, 0.001f, [Neck(s * 0.012f, neck.Y + 0.045f), Neck(s * 0.016f, neck.Y + 0.02f), Neck(s * 0.02f, neck.Y - 0.01f)]);
            // The collarbone, bowed, with the hollows over and under it.
            var collar = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float t = i / 7f; float bow = 0.006f * MathF.Sin(t * MathF.PI * 2);
                collar[i] = b.On(new Vector3((0.017f + (shoulder.X * 0.93f - 0.017f) * t) * s, notch.Y + 0.002f + (shoulder.Y + 0.024f - notch.Y) * MathF.Pow(t, 1.25f) - bow * 0.5f, 0.08f - 0.075f * t + bow), new Vector3(0, 0.45f, 0.9f).Normalized());
            }
            Line(Kind.Bone, 0.0078f, 0.0042f, 0.35f, 0, collar, 0.25f);
            Spot(Kind.Bone, 0.019f, -0.0045f, b.On(collar[3] + new Vector3(-0.004f * s, 0.021f, -0.016f)));
            Spot(Kind.Bone, 0.021f, -0.0026f, b.On(collar[5] + new Vector3(0, -0.024f, 0.01f)));

            // The arm: shoulder cap and its lower point, the two heads in front, the point of the elbow.
            Vector3 sh = shoulder * m, el = elbow * m, wr = wrist * m; var down = (el - sh).Normalized(); var fore = (wr - el).Normalized();
            var outA = new Vector3(s, 0.6f, 0).Normalized(); var ahead = new Vector3(0, 0, 1);
            Vector3 Arm(float t, Vector3 dir) => b.On(sh + (el - sh) * t + dir * 0.06f, dir);
            Line(Kind.Muscle, 0.009f, -0.0028f, 0.3f, 0, [Arm(0.12f, (ahead + outA * 0.1f).Normalized()), Arm(0.3f, (ahead + outA * 0.7f).Normalized()), Arm(0.45f, outA), Arm(0.32f, (outA - ahead * 0.8f).Normalized()), Arm(0.15f, (-ahead + outA * 0.2f).Normalized())], 0.2f);
            Line(Kind.Muscle, 0.017f, 0.004f, 0.25f, 0, [Arm(0.4f, ahead), Arm(0.65f, ahead), Arm(0.86f, ahead)]);
            Line(Kind.Muscle, 0.015f, 0.0036f, 0.25f, 0, [Arm(0.3f, (-ahead + outA * 0.5f).Normalized()), Arm(0.6f, (-ahead + outA * 0.4f).Normalized())]);
            Vector3 Fore(float t, Vector3 dir) => b.On(el + (wr - el) * t + dir * 0.05f, dir);
            Line(Kind.Muscle, 0.013f, 0.0032f, 0.25f, 0, [Fore(0.0f, (outA + ahead).Normalized()), Fore(0.25f, (outA + ahead * 0.6f).Normalized()), Fore(0.5f, (outA + ahead * 0.4f).Normalized())]);
            var tail = b.On(el - ahead * 0.06f, -ahead);
            Spot(Kind.Bone, 0.012f, 0.0042f, tail, -ahead);
            Spot(Kind.Bone, 0.008f, -0.002f, b.On(tail + outA * 0.017f, -ahead), -ahead);
            for (int i = -2; i <= 2; i++) Line(Kind.Fine, 0.0011f, -0.00042f, 0.45f, 0.004f, [b.On(tail + down * (i * 0.0055f) - outA * 0.014f, -ahead), b.On(tail + down * (i * 0.0065f), -ahead), b.On(tail + down * (i * 0.0055f) + outA * 0.014f, -ahead)]);
            Line(Kind.Fine, 0.0012f, -0.0003f, 0.3f, 0.002f, [Fore(-0.03f, (ahead - outA).Normalized()), Fore(-0.04f, ahead), Fore(-0.03f, (ahead + outA * 0.5f).Normalized())]);

            // The wrist's outer bone, and the lines across its inside.
            Spot(Kind.Bone, 0.0085f, 0.003f, b.On(wr - fore * 0.016f - ahead * 0.03f + outA * 0.018f));
            var palmIn = new Vector3(-s, -0.4f, 0.2f).Normalized();
            for (int i = 0; i < 2; i++) Line(Kind.Fine, 0.0009f, -0.0004f, 0.4f, 0.0015f, [b.On(wr + fore * (0.004f - i * 0.007f) + palmIn * 0.03f + ahead * 0.022f, palmIn), b.On(wr + fore * (0.006f - i * 0.007f) + palmIn * 0.03f, palmIn), b.On(wr + fore * (0.004f - i * 0.007f) + palmIn * 0.03f - ahead * 0.022f, palmIn)]);

            // The leg: kneecap with its hollows, the shin's edge, the long muscles over the knee, the calf's two heads.
            Vector3 kn = knee * m, an = ankle * m, hp = hip * m;
            var cap = b.On(kn + ahead * 0.08f + Vector3.Up * 0.012f, ahead);
            Spot(Kind.Bone, 0.0215f, 0.0042f, cap, ahead);
            foreach (float q in new[] { 1f, -1f }) { Spot(Kind.Bone, 0.0125f, -0.0036f, b.On(cap + new Vector3(q * 0.03f, -0.012f, 0), ahead)); Spot(Kind.Bone, 0.014f, -0.003f, b.On(cap + new Vector3(q * 0.031f, 0.02f, 0), ahead)); }
            Spot(Kind.Bone, 0.0105f, 0.0026f, b.On(cap + Vector3.Down * 0.05f, ahead));
            for (int i = 0; i < 4; i++) Line(Kind.Fine, 0.0013f, -0.0004f, 0.4f, 0.006f, [b.On(cap + new Vector3(-0.022f, 0.016f - i * 0.0095f, 0), ahead), b.On(cap + new Vector3(0, 0.019f - i * 0.0105f, 0), ahead), b.On(cap + new Vector3(0.022f, 0.016f - i * 0.0095f, 0), ahead)]);
            var shin = new Vector3[5]; for (int i = 0; i < 5; i++) shin[i] = b.On((cap + Vector3.Down * 0.06f).Lerp(an + ahead * 0.05f + new Vector3(-0.01f * s, 0.05f, 0), i / 4f), ahead);
            Line(Kind.Bone, 0.0065f, 0.0021f, 0.25f, 0, shin, 0.1f);
            Spot(Kind.Muscle, 0.026f, 0.0045f, b.On(cap + new Vector3(-0.036f * s, 0.055f, 0), ahead), ahead);
            Spot(Kind.Muscle, 0.03f, 0.0036f, b.On(cap + new Vector3(0.036f * s, 0.085f, 0), ahead), ahead);
            Line(Kind.Muscle, 0.02f, 0.0035f, 0.25f, 0, [b.On(cap + new Vector3(0, 0.08f, 0), ahead), b.On(cap.Lerp(hp, 0.6f) + ahead * 0.06f, ahead)]);
            Line(Kind.Muscle, 0.008f, -0.0032f, 0.3f, 0, [b.On(kn.Lerp(an, 0.12f) - ahead * 0.08f, -ahead), b.On(kn.Lerp(an, 0.42f) - ahead * 0.08f, -ahead)]);
            foreach (float q in new[] { 1f, -1f }) Line(Kind.Bone, 0.006f, 0.0026f, 0.25f, 0, [b.On(kn + new Vector3(q * 0.027f, 0.05f, -0.07f), -ahead), b.On(kn + new Vector3(q * 0.03f, -0.012f, -0.07f), -ahead)]);

            // The back of the hand: each knuckle, the cord to it, and the veins between.
            int hand = s > 0 ? 0 : 5;
            var back = -palmIn;
            for (int f = 1; f < 5; f++)
            {
                var top = knuckles[hand + f]; var from = wr + back * 0.012f + (top - wr) * 0.18f;
                Spot(Kind.Bone, 0.0068f, 0.0029f, top);
                Spot(Kind.Bone, 0.0042f, -0.0016f, b.On(top - fore * 0.013f));
                Line(Kind.Bone, 0.0021f, 0.001f, 0.2f, 0.0005f, [b.On(from), b.On(from.Lerp(top, 0.5f)), b.On(from.Lerp(top, 0.95f))], 0.3f);
                if (f < 4)
                {
                    var next = knuckles[hand + f + 1]; var gap = (top + next) / 2 - fore * 0.006f;
                    Line(Kind.Vein, 0.0017f, 0.0011f, 0.1f, 0.009f, [b.On(gap), b.On(gap.Lerp(from, 0.45f)), b.On(gap.Lerp(from, 0.95f))], 0.3f);
                    Spot(Kind.Vein, 0.006f, -0.0012f, b.On(gap));
                }
            }
            for (int k = 0; k < 2; k++) Line(Kind.Vein, 0.0019f, 0.0011f, 0.1f, 0.013f, [Fore(0.3f, (ahead - outA * (0.5f - k)).Normalized()), Fore(0.6f, (ahead - outA * (0.2f - k * 0.5f)).Normalized()), Fore(0.92f, (ahead * 0.6f + outA * k * 0.6f).Normalized())], 0.2f);
        });
        return marks;
    }

    /// <summary>
    /// How far every point of a hand is from the end of its own finger, along the skin (metres; 9 off the
    /// hands), which finger that is, and the knuckle each finger stands on (left hand's thumb to little
    /// finger, then the right's).
    /// </summary>
    static (float[] Far, Vector3[] Knuckles) Fingers(Body b)
    {
        var asset = b.Asset; int n = asset.Welded; var (start, list) = asset.Neighbours();
        var far = new float[n]; Array.Fill(far, 9f);
        var knuckles = new Vector3[10];
        foreach (var (hand, at) in new[] { (Bone.HandL, 0), (Bone.HandR, 5) })
        {
            var wrist = b.Joint(at == 0 ? "handL" : "handR");
            var on = new List<int>(); for (int v = 0; v < n; v++) if (asset.BoneWeight(v, hand) > 0.5f) on.Add(v);
            // The ends of the fingers: the points furthest from the wrist, each well apart from the rest.
            var from = new Dictionary<int, float>(); var queue = new PriorityQueue<int, float>();
            void Walk(int seed, Dictionary<int, float> d, float limit)
            {
                queue.Clear(); d[seed] = 0; queue.Enqueue(seed, 0);
                while (queue.TryDequeue(out int v, out float at_))
                {
                    if (at_ > d[v] + 1e-9f || at_ > limit) continue;
                    for (int e = start[v]; e < start[v + 1]; e++)
                    {
                        int u = list[e]; float w = at_ + (b.At(u) - b.At(v)).Length();
                        if (asset.BoneWeight(u, hand) > 0.2f && (!d.TryGetValue(u, out var o) || w < o)) { d[u] = w; queue.Enqueue(u, w); }
                    }
                }
            }
            int root = on[0]; foreach (var v in on) if ((b.At(v) - wrist).LengthSquared() < (b.At(root) - wrist).LengthSquared()) root = v;
            Walk(root, from, 1);
            var tips = new List<int>(); var walks = new List<Dictionary<int, float>>();
            on.RemoveAll(v => !from.ContainsKey(v)); on.Sort((p, q) => from[q].CompareTo(from[p]));
            foreach (var v in on)
            {
                bool own = true; foreach (var w in walks) if (w.TryGetValue(v, out var d) && d < 0.05f) { own = false; break; }
                if (!own) continue;
                var walk = new Dictionary<int, float>(); Walk(v, walk, 0.2f); tips.Add(v); walks.Add(walk);
                if (tips.Count == 5) break;
            }
            // In order across the hand from the thumb (the one whose end is nearest the wrist and most forward).
            var order = new List<int>(); for (int i = 0; i < tips.Count; i++) order.Add(i);
            order.Sort((p, q) => b.At(tips[q]).Z.CompareTo(b.At(tips[p]).Z));
            foreach (var walk in walks) foreach (var (v, d) in walk) far[v] = MathF.Min(far[v], d);
            for (int f = 0; f < order.Count; f++)
            {
                var tip = b.At(tips[order[f]]); var walk = walks[order[f]];
                float reach = f == 0 ? 0.062f : f == 4 ? 0.072f : f == 2 ? 0.092f : 0.086f;
                // The knuckle: that far back along the finger, on the side away from the palm.
                var back = (at == 0 ? new Vector3(1, 0.4f, -0.2f) : new Vector3(-1, 0.4f, -0.2f)).Normalized();
                float best = float.MinValue; int pick = tips[order[f]];
                foreach (var (v, d) in walk) { float s = -MathF.Abs(d - reach) * 6 + b.Normal(v).Dot(back) * 0.02f; if (s > best) { best = s; pick = v; } }
                knuckles[at + f] = b.At(pick);
            }
        }
        return (far, knuckles);
    }

    // ---------------------------------------------------------------- the maps

    /// <summary>The heights of the average body over the atlas: one array of eight kinds a texel, <paramref name="size"/> square.</summary>
    public static float[][] Heights(HumanAsset asset, int size, bool broad)
    {
        var b = Average(asset);
        var (finger, knuckles) = Fingers(b);
        var marks = Marks(b, finger, knuckles);
        int first = broad ? 4 : 0;
        marks.RemoveAll(m => (int)m.Kind / 4 != first / 4);
        var boxes = new (Vector3 Lo, Vector3 Hi)[marks.Count]; for (int i = 0; i < boxes.Length; i++) boxes[i] = marks[i].Box();
        var maps = new float[4][]; for (int k = 0; k < 4; k++) maps[k] = new float[size * size];
        var held = new bool[size * size];
        var major = new byte[asset.Welded]; for (int v = 0; v < major.Length; v++) major[v] = asset.SkinIndex[v * 4];
        int hands = 1 << asset.RegionId("handL") | 1 << asset.RegionId("handR"), skins = hands | 1 << asset.RegionId("body") | 1 << asset.RegionId("head") | 1 << asset.RegionId("footL") | 1 << asset.RegionId("footR");
        var index = asset.Index; var remap = asset.Remap; var uvs = asset.Uvs;
        // (A strip of the map each, all its triangles in their order: where two meet both reach the texel, and it must be the same one's
        // every time, or the maps made for shipping would be others than the game's own.)
        const int strips = 64;
        Parallel.For(0, strips, strip =>
        {
            int top = size * strip / strips, end = size * (strip + 1) / strips - 1;
            Span<float> h = stackalloc float[4];
            for (int t = 0; t < index.Length / 3; t++)
            {
                int ra = index[t * 3], rb = index[t * 3 + 1], rc = index[t * 3 + 2];
                if ((skins >> asset.Region[ra] & 1) == 0) continue;
                bool hand = (hands >> asset.Region[ra] & 1) != 0;
                int va = remap[ra], vb = remap[rb], vc = remap[rc];
                Vector3 pa = b.At(va), pb = b.At(vb), pc = b.At(vc), na = b.Normal(va), nb = b.Normal(vb), nc = b.Normal(vc);
                Vector3 lo = pa.Min(pb).Min(pc), hi = pa.Max(pb).Max(pc);
                Vector2 U(int r) => new(uvs[r * 2] * size - 0.5f, (1 - uvs[r * 2 + 1]) * size - 0.5f);
                Vector2 a = U(ra), bb = U(rb), c = U(rc);
                float area = (bb.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (bb.Y - a.Y); if (MathF.Abs(area) < 1e-9f) continue;
                int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(bb.X, c.X)))), x1 = Math.Min(size - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(bb.X, c.X))));
                int y0 = Math.Max(top, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(bb.Y, c.Y)))), y1 = Math.Min(end, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(bb.Y, c.Y))));
                if (y0 > y1) continue;
                var near = new List<Mark>();
                for (int i = 0; i < boxes.Length; i++)
                    if (boxes[i].Lo.X <= hi.X && boxes[i].Hi.X >= lo.X && boxes[i].Lo.Y <= hi.Y && boxes[i].Hi.Y >= lo.Y && boxes[i].Lo.Z <= hi.Z && boxes[i].Hi.Z >= lo.Z) near.Add(marks[i]);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float u = ((bb.X - x) * (c.Y - y) - (c.X - x) * (bb.Y - y)) / area, v = ((c.X - x) * (a.Y - y) - (a.X - x) * (c.Y - y)) / area, w = 1 - u - v;
                        const float edge = -0.02f; if (u < edge || v < edge || w < edge) continue;
                        var p = pa * u + pb * v + pc * w; var n = (na * u + nb * v + nc * w).Normalized();
                        h.Clear();
                        foreach (var m in near) h[(int)m.Kind - first] += m.At(p, n);
                        if (!broad)
                        {
                            // Skin's own fine lines: crossed on the hands, finer and shallower elsewhere; crumpled with age.
                            if (hand)
                            {
                                float g = finger[va] * u + finger[vb] * v + finger[vc] * w;
                                float edgeLine = MathF.Max(0, 1 - Cracks(p * 620) * 6);
                                h[0] -= 0.00007f * edgeLine; h[1] -= 0.0001f * edgeLine + 0.00016f * MathF.Max(0, 1 - Cracks(p * 260) * 7);
                                // The creases over (and under) each finger's joints.
                                if (g < 0.09f)
                                    foreach (float joint in new[] { 0.0245f, 0.0475f })
                                        for (int i = -2; i <= 2; i++)
                                        {
                                            float d = (g + (Value(p * 420) - 0.5f) * 0.0028f - joint - i * 0.0019f) / 0.00055f;
                                            if (d * d < 9) h[0] -= 0.00036f * (1 - 0.22f * Math.Abs(i)) * MathF.Exp(-d * d);
                                        }
                            }
                            else
                            {
                                h[0] -= 0.00004f * MathF.Max(0, 1 - Cracks(p * 760) * 5);
                                h[1] -= 0.00005f * MathF.Max(0, 1 - Cracks(p * new Vector3(330, 480, 330)) * 5);
                            }
                        }
                        int o = y * size + x;
                        for (int k = 0; k < 4; k++) maps[k][o] = h[k];
                        held[o] = true;
                    }
            }
        });
        // Spread the edges outward a few texels, so a smaller copy of the map does not bleed in from the empty part.
        for (int pass = 0; pass < 6; pass++)
        {
            var add = new List<(int, int)>();
            for (int y = 1; y < size - 1; y++)
                for (int x = 1; x < size - 1; x++)
                {
                    int o = y * size + x; if (held[o]) continue;
                    int q = held[o - 1] ? o - 1 : held[o + 1] ? o + 1 : held[o - size] ? o - size : held[o + size] ? o + size : -1; if (q >= 0) add.Add((o, q));
                }
            foreach (var (o, q) in add) { held[o] = true; for (int k = 0; k < 4; k++) maps[k][o] = maps[k][q]; }
        }
        return maps;
    }

    /// <summary>Four kinds of height as one image: a byte each round 128 (fine), or half floats of their reach (broad).</summary>
    public static Image Picture(HumanAsset asset, int size, bool broad)
    {
        var maps = Heights(asset, size, broad); int first = broad ? 4 : 0;
        byte[] data;
        if (broad)
        {
            var half = new Half[size * size * 4];
            for (int i = 0; i < size * size; i++) for (int k = 0; k < 4; k++) half[i * 4 + k] = (Half)Math.Clamp(maps[k][i] / Reach[first + k], -1, 1);
            data = System.Runtime.InteropServices.MemoryMarshal.AsBytes(half.AsSpan()).ToArray();
        }
        else
        {
            data = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++)
                for (int k = 0; k < 4; k++)
                {
                    // (Dithered: a slope of a few steps would show them as terraces.)
                    float dither = (Hash(i % size, i / size, k) & 0xff) / 255f - 0.5f;
                    data[i * 4 + k] = (byte)Math.Clamp(MathF.Round(128 + 127 * maps[k][i] / Reach[k] + dither * 0.8f), 0, 255);
                }
        }
        var image = Image.CreateFromData(size, size, false, broad ? Image.Format.Rgbah : Image.Format.Rgba8, data);
        image.GenerateMipmaps();
        return image;
    }
}
