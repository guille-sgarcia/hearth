using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// The sizes of a real body over the MakeHuman base. The base is well shaped but about a tenth
/// smaller than life, with a slightly small head and, on the feminine frame, short arms and feet;
/// this brings each to the averages published for grown people (docs/swarm/form.md lists the
/// measures, before and after). A child's body is made from the grown one by its own step, after
/// this one. The drawn enlargement of the head and the eyes is <see cref="Style"/>'s, laid over this.
/// </summary>
public static class Proportion
{
    /// <summary>Life size over the base, before the figure's world scale.</summary>
    public static float Natural(bool feminine) => feminine ? 1.089f : 1.077f;
    /// <summary>The head beside the body: the base's is a few hundredths under the average (stature / 7.5 to 7.7).</summary>
    public static float Head(bool feminine) => feminine ? 1.055f : 1.05f;
    /// <summary>The coloured ring of an eye is close to 11.8 mm across on everyone, whatever the lids do.</summary>
    const float IrisRadius = 0.0059f;

    static float Arm(bool feminine) => feminine ? 1.05f : 1f;
    static float Foot(bool feminine) => feminine ? 1.1f : 1.02f;
    static float Hand(bool feminine) => feminine ? 1.08f : 1f;

    /// <summary>How far the iris reaches round the eyeball, in radians, for the person's own eye.</summary>
    public static float IrisReach(float eyeRadius, float worldScale) => MathF.Asin(Math.Clamp(IrisRadius * Style.Iris / MathF.Max(1e-4f, eyeRadius * worldScale), 0.2f, 0.62f));

    /// <summary>Bring the body to life size, in place: the whole, then arms, hands and feet about their own joints.</summary>
    public static void Apply(MorphedHuman human, float[] gain, bool feminine)
    {
        var asset = human.Asset; var P = human.Positions; var J = human.Joints;
        float size = Natural(feminine);
        for (int i = 0; i < P.Length; i++) P[i] *= size;
        for (int i = 0; i < J.Length; i++) J[i] *= size;
        Array.Fill(gain, size);
        human.Height *= size;
        Plain(human);

        Shoulders(human, feminine);
        float arm = Arm(feminine), hand = Hand(feminine), foot = Foot(feminine);
        foreach (int side in new[] { 1, -1 })
        {
            string s = side > 0 ? "L" : "R";
            int upper = side > 0 ? Bone.ArmL : Bone.ArmR, fore = side > 0 ? Bone.ForeL : Bone.ForeR, palm = side > 0 ? Bone.HandL : Bone.HandR, sole = side > 0 ? Bone.FootL : Bone.FootR;
            Vector3 shoulder = human.Joint("arm" + s), wrist = human.Joint("hand" + s), ankle = human.Joint("foot" + s);
            var along = (wrist - shoulder).Normalized(); float length = (wrist - shoulder).Length();
            var shift = along * (length * (arm - 1));
            Vector3 Reached(Vector3 p)
            {
                // Longer, not thicker: each point moves down the arm by its share of the way to the wrist.
                float t = Math.Clamp((p - shoulder).Dot(along) / length, 0, 1);
                return p + shift * t;
            }
            for (int v = 0; v < asset.Welded; v++)
            {
                int i = v * 3;
                var p = new Vector3(P[i], P[i + 1], P[i + 2]);
                float a = asset.BoneWeight(v, upper) + asset.BoneWeight(v, fore) + asset.BoneWeight(v, palm);
                if (a > 0)
                {
                    float h = asset.BoneWeight(v, palm);
                    var q = p + (p - wrist) * ((hand - 1) * h);
                    q += (Reached(p) - p) * a;
                    gain[v] *= 1 + (hand - 1) * h;
                    P[i] = q.X; P[i + 1] = q.Y; P[i + 2] = q.Z;
                    continue;
                }
                float f = asset.BoneWeight(v, sole);
                if (f <= 0) continue;
                // Longer to the toes and heel, and a little wider; the sole stays on the ground.
                P[i] = p.X + (p.X - ankle.X) * (foot - 1) * 0.5f * f;
                P[i + 2] = p.Z + (p.Z - ankle.Z) * (foot - 1) * f;
            }
            foreach (var (name, at) in asset.Joint)
            {
                if (!name.EndsWith(s)) continue;
                int i = at * 3; var p = new Vector3(J[i], J[i + 1], J[i + 2]);
                if (name.StartsWith("fore") || name.StartsWith("hand"))
                {
                    var q = name.StartsWith("handTip") ? p + (p - wrist) * (hand - 1) : p;
                    q += Reached(p) - p;
                    J[i] = q.X; J[i + 1] = q.Y; J[i + 2] = q.Z;
                }
                else if (name.StartsWith("toe")) { J[i] = p.X + (p.X - ankle.X) * (foot - 1) * 0.5f; J[i + 2] = p.Z + (p.Z - ankle.Z) * (foot - 1); }
            }
        }
    }

    /// <summary>
    /// The base stands in an A-pose with its shoulders square; brought down, its arms carry the deltoids out past them like
    /// pads. A drawn body's arms are set in and down a little, and the cap of the shoulder is drawn in to the joint.
    /// </summary>
    static void Shoulders(MorphedHuman human, bool feminine)
    {
        if (Style.Step == 0) return;
        var asset = human.Asset; var P = human.Positions; var J = human.Joints;
        float within = feminine ? Style.Of(0, 0.004f, 0.012f) : Style.Of(0, 0.016f, 0.02f), down = feminine ? Style.Of(0, 0.007f, 0.010f) : Style.Of(0, 0.010f, 0.014f), cap = feminine ? Style.Of(0, 0.18f, 0.2f) : Style.Of(0, 0.16f, 0.2f);
        foreach (int side in new[] { 1, -1 })
        {
            string s = side > 0 ? "L" : "R";
            int upper = side > 0 ? Bone.ArmL : Bone.ArmR, fore = side > 0 ? Bone.ForeL : Bone.ForeR, palm = side > 0 ? Bone.HandL : Bone.HandR;
            Vector3 shoulder = human.Joint("arm" + s), wrist = human.Joint("hand" + s);
            var along = (wrist - shoulder).Normalized(); var shift = new Vector3(-side * within, -down, 0);
            for (int v = 0; v < asset.Welded; v++)
            {
                float a = asset.BoneWeight(v, upper) + asset.BoneWeight(v, fore) + asset.BoneWeight(v, palm);
                if (a <= 0) continue;
                int i = v * 3; var p = new Vector3(P[i], P[i + 1], P[i + 2]);
                float t = (p - shoulder).Dot(along); var off = p - shoulder - along * t;
                // (The outer, upper side of the arm's root; the armpit is let be.)
                float at = MathF.Exp(-(t - 0.03f) * (t - 0.03f) / (0.06f * 0.06f)) * Math.Clamp(off.Normalized().Dot(new Vector3(side, 1, 0).Normalized()) * 0.6f + 0.6f, 0, 1);
                var q = p - off * (cap * at * a) + shift * a;
                P[i] = q.X; P[i + 1] = q.Y; P[i + 2] = q.Z;
            }
            foreach (var (name, at) in asset.Joint)
                if (name.EndsWith(s) && (name.StartsWith("arm") || name.StartsWith("fore") || name.StartsWith("hand"))) { J[at * 3] += shift.X; J[at * 3 + 1] += shift.Y; }
        }
    }

    /// <summary>
    /// The trunk without anatomical detail: people are always dressed or in plain underwear, and nothing
    /// under it is drawn. The small raised points of the base mesh are smoothed into the form round them.
    /// </summary>
    static void Plain(MorphedHuman human)
    {
        var asset = human.Asset; var P = human.Positions; var (start, list) = asset.Neighbours();
        Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        float chestY = human.Joint("chest").Y, hipY = human.Joint("legL").Y;
        Vector3 left = new(0, 0, -9), right = left, low = left;
        for (int v = 0; v < asset.Welded; v++)
        {
            if (asset.SkinIndex[v * 4] > Bone.Chest) continue;
            var p = At(v); float x = MathF.Abs(p.X);
            if (x > 0.035f && x < 0.17f && MathF.Abs(p.Y - chestY - 0.03f) < 0.13f) { if (p.X > 0 && p.Z > left.Z) left = p; if (p.X < 0 && p.Z > right.Z) right = p; }
            if (x < 0.02f && MathF.Abs(p.Y - hipY + 0.04f) < 0.03f && p.Z > low.Z) low = p;
        }
        foreach (var (c, reach, rounds) in new[] { (left, 0.026f, 16), (right, 0.026f, 16), (low, 0.07f, 14) })
        {
            var on = new System.Collections.Generic.List<(int V, float W)>();
            for (int v = 0; v < asset.Welded; v++)
            {
                if (asset.SkinIndex[v * 4] is >= Bone.ArmL and <= Bone.HandR) continue;
                float d = (At(v) - c).Length() / reach; if (d < 1) on.Add((v, MathF.Min(1, (1 - d) * 3)));
            }
            var next = new Vector3[on.Count];
            for (int round = 0; round < rounds; round++)
            {
                for (int i = 0; i < next.Length; i++)
                {
                    int v = on[i].V; var sum = Vector3.Zero; for (int e = start[v]; e < start[v + 1]; e++) sum += At(list[e]);
                    next[i] = At(v).Lerp(sum / Math.Max(1, start[v + 1] - start[v]), on[i].W * 0.8f);
                }
                for (int i = 0; i < next.Length; i++) { int v = on[i].V * 3; P[v] = next[i].X; P[v + 1] = next[i].Y; P[v + 2] = next[i].Z; }
            }
        }
    }
}
