using System;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// Keeps a posed figure's arms out of its own body. The poses and clips are drawn for one build: on
/// a broader one, or where two of them cross over, a forearm went through the belly and hands sank in
/// the thighs. After the pose, each arm is looked at against capsules fitted to this person's trunk and
/// thighs, and turned out by the least that clears them: at the shoulder for the elbow, at the
/// elbow for the forearm, at the wrist for the hand. It only depends on the pose, so what moves smoothly stays so.
/// </summary>
public sealed class ArmRoom
{
    readonly BodyShell _shell;
    readonly Capsule[] _body;
    readonly Vector3[] _j;
    readonly float _fore, _wrist;
    /// <summary>Points of a hand (down it from the wrist, across it, how thick there).</summary>
    static readonly (float Down, float Across, float R)[] Palm = [(0.015f, -0.026f, 0.016f), (0.015f, 0.024f, 0.016f), (0.07f, 0, 0.02f), (0.06f, 0.034f, 0.014f), (0.06f, -0.034f, 0.014f), (0.15f, 0, 0.013f), (0.14f, -0.03f, 0.011f)];

    public ArmRoom(ShapedPerson person)
    {
        _j = person.Plan.Joints;
        _shell = BodyShell.ForArms(person);
        _body = new Capsule[_shell.Count];
        var m = person.Plan.Marks;
        _fore = m.ArmRadius * 0.8f; _wrist = m.WristRadius;
    }

    /// <summary>The way out of the body for a ball at <paramref name="p"/> (nothing when it is clear).</summary>
    Vector3 Out(Vector3 p, float radius, Vector3 toward)
    {
        var at = BodyShell.Num(p);
        float most = 0; var way = Vector3.Zero;
        foreach (var c in _body)
        {
            var ab = c.B - c.A;
            float t = Math.Clamp(System.Numerics.Vector3.Dot(at - c.A, ab) / MathF.Max(1e-9f, ab.LengthSquared()), 0, 1);
            var off = at - (c.A + ab * t);
            float d = off.Length(), deep = c.Ra + (c.Rb - c.Ra) * t + radius - d;
            if (deep <= most) continue;
            most = deep;
            // (Near the middle of the body the way out is ill-defined: lean on the arm's own side.)
            var dir = new Vector3(off.X, off.Y, off.Z) + toward * MathF.Max(0, 0.03f - d);
            way = dir.Normalized();
        }
        return way * most;
    }

    /// <summary>Turn a bone about its joint so that a point on it moves by <paramref name="by"/>.</summary>
    static void Swing(Posing pose, Transform3D[] g, int bone, Vector3 point, Vector3 by, float most)
    {
        Vector3 at = g[bone].Origin, from = point - at, to = from + by;
        float l = from.Length();
        if (l < 1e-4f || to.LengthSquared() < 1e-8f) return;
        var axis = from.Cross(to);
        float s = axis.Length();
        if (s < 1e-9f) return;
        float angle = MathF.Min(most, MathF.Atan2(s, from.Dot(to)));
        var parent = g[Bone.Parent[bone]].Basis.GetRotationQuaternion();
        pose.R[bone].Q = (parent.Inverse() * new Quaternion(axis / s, angle) * parent * pose.R[bone].Q).Normalized();
    }

    public void Clear(Posing pose)
    {
        var g = pose.Frames();
        _shell.Pose(_body, g, 1);
        var side = g[Bone.Chest].Basis.X;
        for (int k = 0; k < 2; k++)
        {
            int arm = k == 0 ? Bone.ArmL : Bone.ArmR, fore = arm + (Bone.ForeL - Bone.ArmL), hand = fore + (Bone.HandL - Bone.ForeL);
            var toward = k == 0 ? side : -side;
            Vector3 wristRest = _j[hand] - _j[fore], along = wristRest.Normalized();
            for (int pass = 0; pass < 4; pass++)
            {
                bool moved = false;
                var by = Out(g[fore].Origin, _fore, toward);
                if (by != Vector3.Zero) { Swing(pose, g, arm, g[fore].Origin, by, 0.5f); g = pose.Frames(); moved = true; }
                for (int i = 1; i <= 3; i++)
                {
                    // Down the forearm to the wrist, then the palm: half from the elbow, half from the shoulder where it is deep.
                    float t = i / 3f;
                    var p = g[fore] * (wristRest * t);
                    by = Out(p, _fore + (_wrist - _fore) * t, toward);
                    if (by == Vector3.Zero) continue;
                    Swing(pose, g, fore, p, by, 0.6f);
                    g = pose.Frames(); moved = true;
                }
                // The hand: across the palm and at the fingertips (a palm is wide, and as often edge on).
                for (int i = 0; i < Palm.Length; i++)
                {
                    var (far, across, r) = Palm[i];
                    var local = along * far + new Vector3(0, 0, across);
                    by = Out(g[hand] * local, r, toward);
                    if (by == Vector3.Zero) continue;
                    // (A hand gives at the wrist a little; the arm lifts for the rest.)
                    Swing(pose, g, hand, g[hand] * local, by * 0.5f, 0.35f);
                    g = pose.Frames();
                    by = Out(g[hand] * local, r, toward);
                    if (by != Vector3.Zero) { Swing(pose, g, fore, g[hand] * local, by, 0.6f); g = pose.Frames(); }
                    moved = true;
                }
                if (!moved) break;
            }
        }
    }
}
