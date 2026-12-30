using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>The airbrushed face: a low-frequency normal per welded vertex and how far to turn to it.</summary>
public sealed record Airbrush(float[] Normals, float[] Weight);

/// <summary>One person's morphed MakeHuman mesh (MorphedHuman in human.ts).</summary>
public sealed class MorphedHuman
{
    public required HumanAsset Asset;
    /// <summary>Welded positions in metres, rest A-pose, soles on y = 0.</summary>
    public required float[] Positions;
    public required float[] Normals;
    /// <summary>Joint and landmark points (asset joint order), same frame as positions.</summary>
    public required float[] Joints;
    public float Height;
    public required Dictionary<string, double> Weights;
    /// <summary>Per welded vertex, how much of it is the front of the face (normals softened there).</summary>
    public required float[] FaceMask;
    public Airbrush? Airbrush;

    public Godot.Vector3 Joint(string name)
    {
        int i = Asset.Joint[name] * 3;
        return new Godot.Vector3(Joints[i], Joints[i + 1], Joints[i + 2]);
    }
}

/// <summary>The face moves and the blink, in the order the mesh carries them as blend shapes.</summary>
public enum HumanMove { Jaw, Smile, Frown, BrowUp, BrowDown, Pucker, Blink }

/// <summary>
/// Port of the morphing half of src/view/figure/human.ts: sum the targets, airbrush the face
/// (Taubin smoothing, the under-eye membrane, softened and airbrushed normals), stand on the soles,
/// and the face-move deltas.
/// </summary>
public static class HumanMorph
{
    public static readonly string[] MoveNames = ["jaw", "smile", "frown", "browUp", "browDown", "pucker", "blink"];

    // Each move takes the whole face with it: a smile lifts the cheeks into the lower lids, a drawn brow
    // narrows the eyes, a raised one opens them, a dropped jaw stretches the cheeks. (The folds that come
    // with them are SkinRelief's.)
    static readonly (string, double)[][] MoveUnits =
    [
        [("expr-jaw", 1), ("cheek-volume-decr", 0.35), ("cheek-inner-decr", 0.2)],
        [("expr-smile", 0.4), ("mouth-scale-horiz-incr", 0.6), ("cheek-volume-incr", 0.8), ("cheek-trans-up", 0.95), ("mouth-trans-up", 0.2), ("eye-height3-decr", 0.75), ("eye-height2-decr", 0.2), ("eye-bag-incr", 0.4), ("nose-nostrils-width-incr", 0.3), ("mouth-angles-up", 0.55), ("upperlip-volume-decr", 0.25)],
        [("expr-frown", 1), ("expr-browDown", 0.35), ("eyebrows-angle-up", 0.3), ("eye-height3-decr", 0.3), ("cheek-trans-down", 0.3)],
        [("expr-browUp", 1.15), ("eye-height2-incr", 0.45), ("eye-height1-incr", 0.3), ("eye-eyefold-up", 0.4)],
        [("expr-browDown", 1), ("eyebrows-trans-forward", 0.35), ("eye-height2-decr", 0.45), ("eye-height3-decr", 0.45), ("eye-bag-incr", 0.25), ("cheek-trans-up", 0.2), ("nose-nostrils-width-incr", 0.2)],
        [("expr-pucker", 0.1), ("upperlip-volume-decr", 1), ("lowerlip-volume-decr", 2), ("lowerlip-height-decr", 2), ("mouth-scale-horiz-decr", 1.6), ("expr-jaw", 0.06), ("cheek-inner-decr", 0.4)],
        [("expr-blink", 1), ("eye-height2-decr", 0.35)],
    ];

    /// <summary>A drawn smile: wide, and turned up at its corners, on cheeks that lift without puffing or bagging under the eyes.</summary>
    static readonly (string, double)[] DrawnSmile =
        [("expr-smile", 0.45), ("mouth-scale-horiz-incr", 0.75), ("mouth-angles-up", 0.85), ("cheek-trans-up", 0.6), ("cheek-volume-incr", 0.3), ("mouth-trans-up", 0.1), ("eye-height3-decr", 0.45), ("upperlip-volume-decr", 0.2)];

    /// <summary>FACE_SMOOTH in human.ts.</summary>
    public static class FaceSmooth
    {
        public static int Rounds => Sculpt.On ? 0 : (int)Style.Of(2, 7, 14);
        public const float Keep = 0.6f;
        public static readonly float[] Lips = [0.006f, 0.016f, 0.55f];
        public const int NormalRounds = 1;
        public const float Feminine = 0.85f;
        public static readonly float[] LowLid = [0.012f, 0.0165f];
        public static readonly float[] UnderEye = [0.15f, 0.15f];
        public static readonly float[] UnderEyePatch = [0.02f, 0.021f, 0.016f, 0.0045f, 0.55f, 40, -1];
        public static readonly float[] EyeRing = [0.002f, 0.02f, 2];
    }

    static float Ease(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }
    static float Hyp(float a, float b, float c) => MathF.Sqrt(a * a + b * b + c * c);

    /// <summary>Add <paramref name="amount"/> of target t into welded positions (and joint points).</summary>
    public static void AddTarget(HumanAsset asset, int t, double amount, float[] positions, float[]? joints = null)
    {
        var tg = asset.Targets[t];
        float k = (float)(amount * tg.Scale);
        var index = asset.TargetIndex;
        var delta = asset.TargetDelta;
        int end = tg.Offset + tg.Count;
        for (int e = tg.Offset; e < end; e++)
        {
            int v = index[e] * 3, d = e * 3;
            positions[v] += delta[d] * k;
            positions[v + 1] += delta[d + 1] * k;
            positions[v + 2] += delta[d + 2] * k;
        }
        if (joints is not null)
        {
            int nj = asset.Joints.Length * 3;
            var table = asset.TargetJoints;
            int b = t * nj;
            float a = (float)amount;
            for (int i = 0; i < nj; i++) joints[i] += table[b + i] * a;
        }
    }

    public static MorphedHuman Morph(Appearance look, HumanAsset? asset = null)
    {
        asset ??= HumanAsset.Shared;
        var positions = (float[])asset.Positions.Clone();
        var joints = (float[])asset.JointBase.Clone();
        var weights = HumanLook.Weights(look);
        foreach (var (name, w) in weights)
        {
            if (!asset.TargetByName.TryGetValue(name, out var t)) throw new KeyNotFoundException($"human.bin has no target {name}");
            AddTarget(asset, t, w, positions, joints);
        }
        if (Sculpt.On) Sculpt.Head(look, positions, joints);
        Individual.Uneven(look, asset, positions, joints);
        bool fem = look.Feminine;
        var faceMask = SmoothFace(asset, positions, joints, fem ? FaceSmooth.Feminine : 1);
        float sole = float.PositiveInfinity, crown = float.NegativeInfinity;
        for (int i = 1; i < positions.Length; i += 3)
        {
            if (positions[i] < sole) sole = positions[i];
            if (positions[i] > crown) crown = positions[i];
        }
        for (int i = 1; i < positions.Length; i += 3) positions[i] -= sole;
        for (int i = 1; i < joints.Length; i += 3) joints[i] -= sole;
        return new MorphedHuman
        {
            Asset = asset, Positions = positions, Joints = joints, Height = crown - sole, Weights = weights, FaceMask = faceMask,
            Normals = WeldedNormals(asset, positions, faceMask),
        };
    }

    /// <summary>Taubin smoothing over the face (smoothFace in human.ts); returns the shading mask.</summary>
    static float[] SmoothFace(HumanAsset asset, float[] positions, float[] joints, float strength)
    {
        var (start, list) = asset.Neighbours();
        var skin = asset.FaceSkin();
        int n = asset.Welded;
        float[][] eyes = new[] { "eyeL", "eyeR" }.Select(name => asset.Joint[name] * 3).Select(j => new[] { joints[j], joints[j + 1], joints[j + 2] }).ToArray();
        var mouthAt = new float[3];
        var lip = asset.Landmarks["lipLoop"];
        foreach (var v in lip) for (int k = 0; k < 3; k++) mouthAt[k] += positions[v * 3 + k] / lip.Length;
        var mask = new float[n];
        float[] tip = [0, 0, float.NegativeInfinity];
        for (int v = 0; v < n; v++)
        {
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            if (skin[v] > 0 && MathF.Abs(x - mouthAt[0]) < 0.004f && y < eyes[0][1] - 0.01f && y > mouthAt[1] + 0.008f && z > tip[2]) { tip[0] = x; tip[1] = y; tip[2] = z; }
        }
        var active = new List<int>();
        for (int v = 0; v < n; v++)
        {
            if (skin[v] <= 0) continue;
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            float m = skin[v] * strength;
            m *= Ease(eyes[0][2] - 0.075f, eyes[0][2] - 0.055f, z);
            foreach (var e in eyes)
            {
                float below = Ease(0.002f, 0.008f, e[1] - y) * Ease(0.017f, 0.011f, MathF.Abs(x - e[0]));
                float r0 = 0.0165f + (FaceSmooth.LowLid[0] - 0.0165f) * below, r1 = 0.026f + (FaceSmooth.LowLid[1] - 0.026f) * below;
                m *= Ease(r0, r1, Hyp(x - e[0], (y - e[1]) * 1.2f, z - e[2]));
            }
            m *= 0.35f + 0.65f * Ease(FaceSmooth.Lips[0], FaceSmooth.Lips[1], Hyp((x - mouthAt[0]) * FaceSmooth.Lips[2], y - mouthAt[1], (z - mouthAt[2]) * 0.5f));
            m *= 1 - FaceSmooth.Keep * (1 - Ease(0.011f, 0.02f, Hyp(x - tip[0], (y - tip[1]) * 1.3f, (z - tip[2]) * 0.8f)));
            if (m > 0) { mask[v] = m; active.Add(v); }
        }
        var act = active.ToArray();
        var step = new float[n * 3];
        void Pass(float k)
        {
            foreach (var v in act)
            {
                float sx = 0, sy = 0, sz = 0;
                int a = start[v], b = start[v + 1];
                for (int i = a; i < b; i++) { int u = list[i] * 3; sx += positions[u]; sy += positions[u + 1]; sz += positions[u + 2]; }
                float c = 1f / (b - a), w = k * mask[v];
                step[v * 3] = (sx * c - positions[v * 3]) * w;
                step[v * 3 + 1] = (sy * c - positions[v * 3 + 1]) * w;
                step[v * 3 + 2] = (sz * c - positions[v * 3 + 2]) * w;
            }
            foreach (var v in act) { positions[v * 3] += step[v * 3]; positions[v * 3 + 1] += step[v * 3 + 1]; positions[v * 3 + 2] += step[v * 3 + 2]; }
        }
        for (int i = 0; i < FaceSmooth.Rounds; i++) { Pass(0.5f); Pass(-0.53f); }
        // The skin just outside each corner of the mouth: the base mesh pinches to a thin raised thread there.
        var lips = new HashSet<int>(); foreach (var v in lip) lips.Add(v); foreach (var v in asset.Landmarks["mouthInterior"]) lips.Add(v);
        foreach (var c in asset.Landmarks["mouthCorners"])
        {
            int side = positions[c * 3] > mouthAt[0] ? 1 : -1;
            float cx = positions[c * 3] + side * 0.0045f, cy = positions[c * 3 + 1], cz = positions[c * 3 + 2];
            var near = new List<(int V, float W)>();
            for (int v = 0; v < n; v++)
            {
                if (skin[v] <= 0 || lips.Contains(v)) continue;
                float w = 1 - Ease(0.0035f, 0.0095f, Hyp(positions[v * 3] - cx, positions[v * 3 + 1] - cy, positions[v * 3 + 2] - cz));
                if (w > 0) near.Add((v, w * 0.6f));
            }
            for (int round = 0; round < 10; round++)
            {
                foreach (var (v, w) in near)
                {
                    float sx = 0, sy = 0, sz = 0; int a = start[v], b = start[v + 1];
                    for (int i = a; i < b; i++) { int u = list[i] * 3; sx += positions[u]; sy += positions[u + 1]; sz += positions[u + 2]; }
                    float k = 1f / (b - a);
                    step[v * 3] = (sx * k - positions[v * 3]) * w; step[v * 3 + 1] = (sy * k - positions[v * 3 + 1]) * w; step[v * 3 + 2] = (sz * k - positions[v * 3 + 2]) * w;
                }
                foreach (var (v, _) in near) { positions[v * 3] += step[v * 3]; positions[v * 3 + 1] += step[v * 3 + 1]; positions[v * 3 + 2] += step[v * 3 + 2]; }
            }
        }
        float radius = 0.012f;
        if (asset.Joint.TryGetValue("eyeTopL", out var et)) radius = Hyp(joints[et * 3] - eyes[0][0], joints[et * 3 + 1] - eyes[0][1], joints[et * 3 + 2] - eyes[0][2]);
        float ringIn = FaceSmooth.EyeRing[0], ringOut = FaceSmooth.EyeRing[1];
        var shade = new float[n];
        for (int v = 0; v < n; v++)
        {
            if (skin[v] <= 0) continue;
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            shade[v] = skin[v] * strength * Ease(eyes[0][2] - 0.075f, eyes[0][2] - 0.055f, z);
            float ring = 0;
            foreach (var e in eyes)
            {
                float d = Hyp(x - e[0], (y - e[1]) * 1.1f, z - e[2]) - radius;
                ring = MathF.Max(ring, Ease(ringIn - 0.003f, ringIn + 0.001f, d) * (1 - Ease(ringOut - 0.006f, ringOut, d)));
            }
            shade[v] += ring * skin[v];
        }
        return shade;
    }

    /// <summary>Relax the under-eye toward a membrane (relaxUnderEye); run after the house eye has grown.</summary>
    public static void RelaxUnderEye(MorphedHuman m, float scale, bool feminine)
    {
        float strength = FaceSmooth.UnderEye[feminine ? 1 : 0];
        if (strength <= 0) return;
        var asset = m.Asset;
        var positions = m.Positions;
        var joints = m.Joints;
        var skin = asset.FaceSkin();
        var (start, list) = asset.Neighbours();
        int n = asset.Welded;
        var pp = FaceSmooth.UnderEyePatch;
        float drop = pp[0] * scale, rx = pp[1] * scale, ry = pp[2] * scale, top = pp[3] * scale, soft = pp[4];
        int rounds = (int)pp[5];
        float upright = pp[6];
        var mask = new float[n];
        var pinned = new HashSet<int>();
        foreach (var v in asset.Landmarks["eyeLoopL"]) pinned.Add(v);
        foreach (var v in asset.Landmarks["eyeLoopR"]) pinned.Add(v);
        var active = new List<int>();
        foreach (var (name, side) in new[] { ("eyeL", 1), ("eyeR", -1) })
        {
            int j = asset.Joint[name] * 3;
            float ex = joints[j], ey = joints[j + 1], ez = joints[j + 2];
            for (int v = 0; v < n; v++)
            {
                if (skin[v] <= 0 || pinned.Contains(v)) continue;
                float dx = (positions[v * 3] - ex) * side, dy = positions[v * 3 + 1] - ey, dz = positions[v * 3 + 2] - ez;
                if (dz < -0.004f) continue;
                float q = MathF.Sqrt(((dx - 0.0015f) / rx) * ((dx - 0.0015f) / rx) + ((dy + drop) / ry) * ((dy + drop) / ry));
                float mm = (1 - Ease(soft, 1, q)) * Ease(-top, -top - 0.0035f, dy) * skin[v];
                if (mm > 0) { mask[v] = MathF.Max(mask[v], mm * strength); active.Add(v); }
            }
        }
        var weight = new float[list.Length];
        foreach (var v in active)
            for (int i = start[v]; i < start[v + 1]; i++)
            {
                int u = list[i];
                float dx = positions[u * 3] - positions[v * 3], dy = positions[u * 3 + 1] - positions[v * 3 + 1];
                weight[i] = upright > 0 ? upright * (dy * dy) / (dx * dx + dy * dy + 1e-12f) + (1 - upright) : 1;
            }
        int[] axes = upright < 0 ? [0, 1, 2] : [2];
        foreach (var axis in axes)
        {
            var z = new float[n];
            for (int v = 0; v < n; v++) z[v] = positions[v * 3 + axis];
            var next = (float[])z.Clone();
            for (int round = 0; round < rounds; round++)
            {
                foreach (var v in active)
                {
                    float s = 0, w = 0;
                    for (int i = start[v]; i < start[v + 1]; i++) { s += z[list[i]] * weight[i]; w += weight[i]; }
                    if (w > 1e-6f) next[v] = z[v] + (s / w - z[v]) * mask[v] * 0.9f;
                }
                foreach (var v in active) z[v] = next[v];
            }
            foreach (var v in active) positions[v * 3 + axis] = z[v];
        }
    }

    /// <summary>Area-weighted smooth normals on the welded mesh, softened and airbrushed over the face.</summary>
    public static float[] WeldedNormals(HumanAsset asset, float[] positions, float[]? soften = null, Airbrush? airbrush = null)
    {
        var normals = new float[positions.Length];
        var index = asset.Index;
        var remap = asset.Remap;
        for (int t = 0; t < index.Length; t += 3)
        {
            int a = remap[index[t]] * 3, b = remap[index[t + 1]] * 3, c = remap[index[t + 2]] * 3;
            float ux = positions[b] - positions[a], uy = positions[b + 1] - positions[a + 1], uz = positions[b + 2] - positions[a + 2];
            float vx = positions[c] - positions[a], vy = positions[c + 1] - positions[a + 1], vz = positions[c + 2] - positions[a + 2];
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            normals[a] += nx; normals[a + 1] += ny; normals[a + 2] += nz;
            normals[b] += nx; normals[b + 1] += ny; normals[b + 2] += nz;
            normals[c] += nx; normals[c + 1] += ny; normals[c + 2] += nz;
        }
        Normalize(normals);
        if (soften is not null) SoftenNormals(asset, normals, soften);
        if (airbrush is not null)
        {
            var low = airbrush.Normals;
            var weight = airbrush.Weight;
            for (int v = 0; v < weight.Length; v++)
            {
                float w = weight[v];
                if (w <= 0) continue;
                int i = v * 3;
                float x = normals[i] + (low[i] - normals[i]) * w, y = normals[i + 1] + (low[i + 1] - normals[i + 1]) * w, z = normals[i + 2] + (low[i + 2] - normals[i + 2]) * w;
                float l = Hyp(x, y, z); if (l == 0) l = 1;
                normals[i] = x / l; normals[i + 1] = y / l; normals[i + 2] = z / l;
            }
        }
        return normals;
    }

    static void Normalize(float[] normals)
    {
        for (int i = 0; i < normals.Length; i += 3)
        {
            float l = Hyp(normals[i], normals[i + 1], normals[i + 2]);
            if (l == 0) l = 1;
            normals[i] /= l; normals[i + 1] /= l; normals[i + 2] /= l;
        }
    }

    static void SoftenNormals(HumanAsset asset, float[] normals, float[] mask)
    {
        var (start, list) = asset.Neighbours();
        var next = new float[normals.Length];
        int rounds = FaceSmooth.NormalRounds + (int)FaceSmooth.EyeRing[2];
        // Only the vertices the mask touches take part.
        var active = new List<int>();
        for (int v = 0; v < mask.Length; v++) if (mask[v] > 0) active.Add(v);
        for (int round = 0; round < rounds; round++)
        {
            bool extra = round >= FaceSmooth.NormalRounds;
            foreach (var v in active)
            {
                float w = (extra ? mask[v] - 1 : MathF.Min(1, mask[v])) * 0.8f;
                if (w <= 0) { next[v * 3] = normals[v * 3]; next[v * 3 + 1] = normals[v * 3 + 1]; next[v * 3 + 2] = normals[v * 3 + 2]; continue; }
                float sx = 0, sy = 0, sz = 0;
                for (int i = start[v]; i < start[v + 1]; i++) { int u = list[i] * 3; sx += normals[u]; sy += normals[u + 1]; sz += normals[u + 2]; }
                float c = 1f / Math.Max(1, start[v + 1] - start[v]);
                float x = normals[v * 3] + (sx * c - normals[v * 3]) * w;
                float y = normals[v * 3 + 1] + (sy * c - normals[v * 3 + 1]) * w;
                float z = normals[v * 3 + 2] + (sz * c - normals[v * 3 + 2]) * w;
                float l = Hyp(x, y, z); if (l == 0) l = 1;
                next[v * 3] = x / l; next[v * 3 + 1] = y / l; next[v * 3 + 2] = z / l;
            }
            foreach (var v in active) { normals[v * 3] = next[v * 3]; normals[v * 3 + 1] = next[v * 3 + 1]; normals[v * 3 + 2] = next[v * 3 + 2]; }
        }
    }

    /// <summary>AIRBRUSH in human.ts.</summary>
    public static class AirbrushSettings
    {
        public const float Radius = 0.026f;
        public static float Strength => Sculpt.On ? 0.12f : Style.Of(0.1f, 0.45f, 0.75f);
        public const float Feminine = 1;
        public static readonly float[] Masks = [0.005f, 0.015f, 0.0085f, 0.0105f, 1];
        public static readonly float[] Front = [0.085f, 0.06f];
    }

    /// <summary>The airbrushed face's broad shading normals (airbrushField in human.ts).</summary>
    public static Airbrush AirbrushField(MorphedHuman m, bool feminine)
    {
        var asset = m.Asset;
        var positions = m.Positions;
        var skin = asset.FaceSkin();
        int n = asset.Welded;
        var eye = m.Joint("eyeL");
        var mouth = new float[3];
        var lip = asset.Landmarks["lipLoop"];
        foreach (var v in lip) for (int a = 0; a < 3; a++) mouth[a] += positions[v * 3 + a] / lip.Length;
        var region = new List<int>();
        for (int v = 0; v < n; v++) if (skin[v] > 0.05f) region.Add(v);
        var inside = new byte[n];
        int rHead = asset.RegionId("head"), rBody = asset.RegionId("body");
        for (int r = 0; r < asset.Remap.Length; r++) if (asset.Region[r] != rHead && asset.Region[r] != rBody) inside[asset.Remap[r]] = 1;
        var raw = new float[n * 3];
        {
            var index = asset.Index; var remap = asset.Remap;
            for (int t = 0; t < index.Length; t += 3)
            {
                int a = remap[index[t]], b = remap[index[t + 1]], c = remap[index[t + 2]];
                if (inside[a] != 0 || inside[b] != 0 || inside[c] != 0 || (skin[a] <= 0.05f && skin[b] <= 0.05f && skin[c] <= 0.05f)) continue;
                float ux = positions[b * 3] - positions[a * 3], uy = positions[b * 3 + 1] - positions[a * 3 + 1], uz = positions[b * 3 + 2] - positions[a * 3 + 2];
                float vx = positions[c * 3] - positions[a * 3], vy = positions[c * 3 + 1] - positions[a * 3 + 1], vz = positions[c * 3 + 2] - positions[a * 3 + 2];
                float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                foreach (var v in new[] { a, b, c }) { raw[v * 3] += nx; raw[v * 3 + 1] += ny; raw[v * 3 + 2] += nz; }
            }
        }
        var weight = new float[n];
        var front = new float[n];
        float Near(int v, ushort[] loop)
        {
            float d = float.PositiveInfinity;
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            foreach (var u in loop)
            {
                float dx = positions[u * 3] - x, dy = positions[u * 3 + 1] - y, dz = positions[u * 3 + 2] - z;
                d = MathF.Min(d, dx * dx + dy * dy + dz * dz);
            }
            return MathF.Sqrt(d);
        }
        int tip = -1;
        foreach (var v in region)
        {
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            if (MathF.Abs(x - mouth[0]) < 0.004f && y < eye.Y - 0.01f && y > mouth[1] + 0.008f && (tip < 0 || z > positions[tip * 3 + 2])) tip = v;
        }
        var L = asset.Landmarks;
        var mk = AirbrushSettings.Masks;
        float lidIn = mk[0], lidOut = mk[1], lipUp = mk[2], lipDown = mk[3], noseKeep = mk[4];
        float lipHalf = 0;
        foreach (var v in L["mouthCorners"]) lipHalf = MathF.Max(lipHalf, MathF.Abs(positions[v * 3] - mouth[0]));
        foreach (var v in region)
        {
            float z = positions[v * 3 + 2];
            float w = MathF.Min(1, skin[v] * 1.5f) * Ease(eye.Z - AirbrushSettings.Front[0], eye.Z - AirbrushSettings.Front[1], z) * (feminine ? AirbrushSettings.Feminine : 1);
            front[v] = w;
            if (w <= 0) continue;
            float x = positions[v * 3], y = positions[v * 3 + 1];
            if (MathF.Abs(y - eye.Y) < 0.04f) w *= Ease(lidIn, lidOut, MathF.Min(Near(v, L["eyeLoopL"]), Near(v, L["eyeLoopR"])));
            if (MathF.Abs(y - mouth[1]) < 0.035f && MathF.Abs(x - mouth[0]) < 0.05f)
            {
                float dy = y - mouth[1];
                float qx = (x - mouth[0]) / lipHalf, qy = dy / (dy > 0 ? lipUp : lipDown);
                w *= 0.1f + 0.9f * Ease(0.72f, 1.08f, MathF.Sqrt(qx * qx + qy * qy));
            }
            if (tip >= 0)
            {
                float d = Hyp(positions[v * 3] - positions[tip * 3], (positions[v * 3 + 1] - positions[tip * 3 + 1]) * 1.2f, positions[v * 3 + 2] - positions[tip * 3 + 2]);
                w *= 1 - noseKeep * (1 - Ease(0.012f, 0.026f, d));
            }
            weight[v] = w * AirbrushSettings.Strength;
        }
        float R = AirbrushSettings.Radius, cs = R / 4;
        static long Key(int x, int y, int z) => ((long)(x + 1024) * 4194304L) + (long)(y + 1024) * 2048 + (z + 1024);
        var cells = new Dictionary<long, int>();
        var sums = new List<float>();
        foreach (var v in region)
        {
            if (inside[v] != 0) continue;
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            long k = Key((int)MathF.Floor(x / cs), (int)MathF.Floor(y / cs), (int)MathF.Floor(z / cs));
            if (!cells.TryGetValue(k, out var i)) { i = sums.Count; cells[k] = i; for (int q = 0; q < 8; q++) sums.Add(0); }
            sums[i] += raw[v * 3]; sums[i + 1] += raw[v * 3 + 1]; sums[i + 2] += raw[v * 3 + 2];
            sums[i + 3] += x; sums[i + 4] += y; sums[i + 5] += z; sums[i + 6]++;
        }
        var S = sums.ToArray();
        var buckets = new Dictionary<long, List<int>>();
        for (int i = 0; i < S.Length; i += 8)
        {
            float x = S[i + 3] /= S[i + 6], y = S[i + 4] /= S[i + 6], z = S[i + 5] /= S[i + 6];
            long k = Key((int)MathF.Floor(x / R), (int)MathF.Floor(y / R), (int)MathF.Floor(z / R));
            if (!buckets.TryGetValue(k, out var l)) buckets[k] = l = new List<int>();
            l.Add(i);
        }
        var broad = new float[S.Length / 8 * 3];
        var done = new byte[S.Length / 8];
        float s2 = 1 / (2 * (R / 2) * (R / 2));
        int BroadOf(int p)
        {
            int b = p / 8 * 3;
            if (done[p / 8] != 0) return b;
            done[p / 8] = 1;
            float x = S[p + 3], y = S[p + 4], z = S[p + 5];
            int bx = (int)MathF.Floor(x / R), by = (int)MathF.Floor(y / R), bz = (int)MathF.Floor(z / R);
            float sx = 0, sy = 0, sz = 0;
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    for (int k = -1; k <= 1; k++)
                    {
                        if (!buckets.TryGetValue(Key(bx + i, by + j, bz + k), out var l)) continue;
                        foreach (var q in l)
                        {
                            float dx = S[q + 3] - x, dy = S[q + 4] - y, dz = S[q + 5] - z;
                            float d2 = dx * dx + dy * dy + dz * dz;
                            if (d2 > R * R) continue;
                            float g = MathF.Exp(-d2 * s2);
                            sx += S[q] * g; sy += S[q + 1] * g; sz += S[q + 2] * g;
                        }
                    }
            float len = Hyp(sx, sy, sz); if (len == 0) len = 1;
            broad[b] = sx / len; broad[b + 1] = sy / len; broad[b + 2] = sz / len;
            return b;
        }
        var lowN = new float[n * 3];
        float f2 = 1 / (2 * cs * cs);
        foreach (var v in region)
        {
            if (front[v] <= 0) continue;
            float x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
            int cx = (int)MathF.Floor(x / cs), cy = (int)MathF.Floor(y / cs), cz = (int)MathF.Floor(z / cs);
            float sx = 0, sy = 0, sz = 0;
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    for (int k = -1; k <= 1; k++)
                    {
                        if (!cells.TryGetValue(Key(cx + i, cy + j, cz + k), out var q)) continue;
                        float dx = S[q + 3] - x, dy = S[q + 4] - y, dz = S[q + 5] - z;
                        float g = MathF.Exp(-(dx * dx + dy * dy + dz * dz) * f2) * S[q + 6];
                        int b = BroadOf(q);
                        sx += broad[b] * g; sy += broad[b + 1] * g; sz += broad[b + 2] * g;
                    }
            float l = Hyp(sx, sy, sz);
            if (l > 0) { lowN[v * 3] = sx / l; lowN[v * 3 + 1] = sy / l; lowN[v * 3 + 2] = sz / l; }
        }
        return new Airbrush(lowN, weight);
    }

    /// <summary>Welded deltas of one face move (moveDeltas in human.ts), given the person's target weights.</summary>
    public static float[] MoveDeltas(HumanMove move, HumanAsset asset, Dictionary<string, double>? weights)
    {
        var out_ = new float[asset.Positions.Length];
        if (Sculpt.On && move == HumanMove.Smile) { Sculpt.Add("smile", 1, out_); return out_; }
        foreach (var (name, k) in Style.Step > 0 && move == HumanMove.Smile ? DrawnSmile : MoveUnits[(int)move]) AddTarget(asset, asset.TargetByName[name], k, out_);
        double W(string name) => weights is not null && weights.TryGetValue(name, out var w) ? w : 0;
        double opened = move == HumanMove.Blink ? W("eye-height2-incr") : 0;
        if (opened > 0) AddTarget(asset, asset.TargetByName["eye-height2-incr"], -opened, out_);
        // (A lid the style holds open has that much further to fall.)
        foreach (var lid in new[] { "eye-height1-incr", "eye-height3-incr" }) if (move == HumanMove.Blink && Style.Step > 0 && !Sculpt.On && W(lid) > 0) AddTarget(asset, asset.TargetByName[lid], -W(lid), out_);
        double lowered = move == HumanMove.Blink ? Math.Min(W("eye-height2-decr"), 0.35) : 0;
        if (lowered > 0) AddTarget(asset, asset.TargetByName["eye-height2-decr"], -lowered, out_);
        double male = move == HumanMove.Smile ? W("race-male") : 0;
        if (male > 0) AddTarget(asset, asset.TargetByName["mouth-angles-down"], 0.4 * male, out_);
        double shut = move == HumanMove.Pucker ? W("race-male") : 0;
        if (shut > 0) AddTarget(asset, asset.TargetByName["expr-jaw"], 0.1 * shut, out_);
        if (shut > 0) AddTarget(asset, asset.TargetByName["mouth-scale-horiz-decr"], 0.9 * shut, out_);
        return out_;
    }

    /// <summary>The normals of the face with a move applied (the closed lid shaded as the socket round it).</summary>
    public static float[] MoveNormals(MorphedHuman m, HumanMove move, float[] d, float[] moved)
    {
        var asset = m.Asset;
        var normals = WeldedNormals(asset, moved, m.FaceMask, m.Airbrush);
        if (move != HumanMove.Blink || m.Airbrush is null) return normals;
        var low = m.Airbrush.Normals;
        var lid = new List<int>();
        var still = new List<int>();
        float[] box = [float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity];
        int n = asset.Welded;
        for (int v = 0; v < n; v++)
        {
            if (low[v * 3] == 0 && low[v * 3 + 1] == 0 && low[v * 3 + 2] == 0) continue;
            float len = Hyp(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
            if (len > 0.0005f)
            {
                lid.Add(v);
                for (int k = 0; k < 3; k++) { box[k] = MathF.Min(box[k], moved[v * 3 + k] - 0.012f); box[k + 3] = MathF.Max(box[k + 3], moved[v * 3 + k] + 0.012f); }
            }
        }
        for (int v = 0; v < n; v++)
        {
            if (low[v * 3] == 0 && low[v * 3 + 1] == 0 && low[v * 3 + 2] == 0) continue;
            if (Hyp(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]) > 0.0003f) continue;
            bool ins = true;
            for (int k = 0; k < 3; k++) if (moved[v * 3 + k] < box[k] || moved[v * 3 + k] > box[k + 3]) ins = false;
            if (ins) still.Add(v);
        }
        const float g2 = 1 / (2 * 0.006f * 0.006f);
        foreach (var v in lid)
        {
            float len = Hyp(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
            float w = Math.Clamp((len - 0.0008f) / 0.0017f, 0, 1);
            if (w <= 0) continue;
            float bx = 0, by = 0, bz = 0;
            foreach (var u in still)
            {
                float dx = moved[u * 3] - moved[v * 3], dy = moved[u * 3 + 1] - moved[v * 3 + 1], dz = moved[u * 3 + 2] - moved[v * 3 + 2];
                float g = MathF.Exp(-(dx * dx + dy * dy + dz * dz) * g2);
                bx += low[u * 3] * g; by += low[u * 3 + 1] * g; bz += low[u * 3 + 2] * g;
            }
            float bl = Hyp(bx, by, bz);
            if (bl > 1e-9f) { bx /= bl; by /= bl; bz /= bl; }
            else { bx = low[v * 3]; by = low[v * 3 + 1]; bz = low[v * 3 + 2]; }
            float x = normals[v * 3], y = normals[v * 3 + 1], z = normals[v * 3 + 2];
            x += (bx - x) * w; y += (by - y) * w; z += (bz - z) * w;
            float l = Hyp(x, y, z); if (l == 0) l = 1;
            normals[v * 3] = x / l; normals[v * 3 + 1] = y / l; normals[v * 3 + 2] = z / l;
        }
        return normals;
    }

    /// <summary>The welded delta of a baked hand shape ("open", "flat", "grip") for side "L" or "R".</summary>
    public static float[] HandDeltas(HumanAsset asset, string shape, string side)
    {
        var d = new float[asset.Positions.Length];
        if (asset.TargetByName.TryGetValue($"hand-{shape}{side}", out var t)) AddTarget(asset, t, 1, d);
        return d;
    }

    /// <summary>
    /// The baked "flat" hand still has its fingers bent forward by half a right angle past the first knuckle: a palm held up looked like a
    /// hook. This lays that bend out along the hand (all but a tenth of it: no hand is a board). <paramref name="d"/>: the shape's own deltas.
    /// </summary>
    public static void Straighten(ShapedPerson person, float[] d, int side)
    {
        const float From = 0.094f, Turn = 0.028f, Slope = 0.95f, Rest = 0.017f;
        int bone = side > 0 ? Bone.HandL : Bone.HandR; var P = person.Human.Positions; var j = person.Plan.Joints;
        Godot.Vector3 wrist = j[bone], along = (wrist - j[bone - 1]).Normalized(), palm = new(-side, -0.17f, 0.06f);
        palm = (palm - along * palm.Dot(along)).Normalized();
        var across = palm.Cross(along) * side;
        // How far the middle of the fingers has gone toward the palm at t past the knuckle, how steeply, and how long they are to there.
        static float Bent(float t) { float u = Math.Clamp(t / Turn, 0, 1); return Slope * (Turn * (u * u * u - u * u * u * u / 2) + MathF.Max(0, t - Turn)); }
        static float Steep(float t) { float u = Math.Clamp(t / Turn, 0, 1); return Slope * u * u * (3 - 2 * u); }
        for (int v = 0; v < person.Human.Asset.Welded; v++)
        {
            if (person.Major[v] != bone) continue;
            var p = new Godot.Vector3(P[v * 3] + d[v * 3], P[v * 3 + 1] + d[v * 3 + 1], P[v * 3 + 2] + d[v * 3 + 2]) - wrist;
            float a = p.Dot(along), b = p.Dot(palm), c = p.Dot(across);
            // (The little finger's knuckle is nearer the wrist.)
            float from = From - 0.010f * Math.Clamp((-c - 0.015f) / 0.02f, 0, 1);
            if (a < from - 0.02f) continue;
            float at = a - from;
            for (int i = 0; i < 8; i++) { float k = Steep(at); at += ((a - from - at) + (b - Rest - Bent(at)) * k) / (1 + k * k); }
            if (at <= 0) continue;
            float s = Steep(at), run = 0, one = MathF.Sqrt(1 + s * s);
            for (int i = 0; i < 12; i++) { float k = Steep(at * (i + 0.5f) / 12); run += MathF.Sqrt(1 + k * k) * at / 12; }
            float off = ((b - Rest - Bent(at)) - (a - from - at) * s) / one;
            var move = (along * (from + run - a) + palm * (Rest + off - b)) * 0.9f;
            d[v * 3] += move.X; d[v * 3 + 1] += move.Y; d[v * 3 + 2] += move.Z;
        }
    }
}
