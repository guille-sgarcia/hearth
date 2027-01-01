using System;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// Keeps a posed figure's arms out of its own body. The poses and clips are drawn for one build: on
/// a broader one, or where two of them cross over, a forearm went through the belly and hands sank in
/// the thighs. After the pose, each arm is looked at against capsules fitted to this person's trunk and
/// thighs, and turned out by the least that clears them: at the shoulder for the elbow, at the
/// elbow for the forearm, at the wrist for the hand. Touching the body begins and ends at once, so what it
/// turns the arm by is followed by a quick spring: a hand slides onto the hip rather than knocking on it.
/// </summary>
public sealed class ArmRoom
{
    readonly BodyShell _shell;
    internal BodyShell Shell => _shell;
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

    readonly Quaternion[] _raw = new Quaternion[6];
    readonly Vector3[] _by = new Vector3[6], _going = new Vector3[6];
    bool _begun;
    /// <summary>The arms are held off the body as another's were (<see cref="Puppet.TakeFrom"/>), and ease from there to what this one needs.</summary>
    public void TakeFrom(ArmRoom old) { Array.Copy(old._by, _by, 6); Array.Copy(old._going, _going, 6); _begun = old._begun; }

    /// <summary>One frame: <see cref="Solve"/>, its turns eased over time. With no time gone by they are what they are.</summary>
    public void Clear(Posing pose, float dt = 0)
    {
        for (int i = 0; i < 6; i++) _raw[i] = pose.R[Bone.ArmL + i].Q;
        Solve(pose);
        for (int i = 0; i < 6; i++)
        {
            var turn = (pose.R[Bone.ArmL + i].Q * _raw[i].Inverse()).Normalized();
            if (turn.W < 0) turn = -turn;
            var v = new Vector3(turn.X, turn.Y, turn.Z);
            float s = v.Length();
            var want = s < 1e-6f ? Vector3.Zero : v * (2 * MathF.Atan2(s, turn.W) / s);
            if (dt <= 0 || !_begun) { _by[i] = want; _going[i] = Vector3.Zero; continue; }
            Spring x = new(_by[i].X) { Velocity = _going[i].X }, y = new(_by[i].Y) { Velocity = _going[i].Y }, z = new(_by[i].Z) { Velocity = _going[i].Z };
            float half = want.LengthSquared() > _by[i].LengthSquared() ? Off : Back;
            var by = new Vector3(x.Step(want.X, half, dt), y.Step(want.Y, half, dt), z.Step(want.Z, half, dt));
            _by[i] = by; _going[i] = new Vector3(x.Velocity, y.Velocity, z.Velocity);
            float a = by.Length();
            if (a > 1e-6f) pose.R[Bone.ArmL + i].Q = (new Quaternion(by / a, a) * _raw[i]).Normalized();
            else pose.R[Bone.ArmL + i].Q = _raw[i];
        }
        _begun = true;
    }

    /// <summary>Half the way to a new turn, in seconds: out of the body quickly, back again at leisure.</summary>
    const float Off = 0.02f, Back = 0.05f;

    void Solve(Posing pose)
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
