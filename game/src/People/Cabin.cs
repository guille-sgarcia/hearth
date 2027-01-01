using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// A cabin somebody stands in (a shower): its middle, the way out of it, how far a joint may be from the middle, and whether it
/// is shut on that side.
/// </summary>
public readonly record struct Cabin(Vector2 At, Vector2 Way, float Half, bool Shut)
{
    /// <summary>How far this is out through a side (metres; less than nothing: inside).</summary>
    public float Out(Vector3 world)
    {
        var off = new Vector2(world.X, world.Z) - At;
        float across = MathF.Abs(off.Dot(new Vector2(Way.Y, -Way.X))), along = off.Dot(Way);
        return MathF.Max(across, Shut ? MathF.Abs(along) : -along) - Half;
    }
}

public sealed partial class Posing
{
    readonly float[] _drawnIn = new float[2];
    /// <summary>The left arm drawn in and the right one, once somebody needed them. (No <c>?</c> on what an array holds: a figure is written to disk with its Posing, and <see cref="Freezer"/> cannot write that.)</summary>
    (Quaternion Arm, Quaternion Fore)[]? _tucked;

    /// <summary>The arm as small as it goes: the elbow at the ribs, the hand up before the breastbone.</summary>
    (Quaternion, Quaternion) Tucked(int side)
    {
        int arm = side > 0 ? Bone.ArmL : Bone.ArmR;
        Quaternion a = R[arm].Q, f = R[arm + 1].Q, h = R[arm + 2].Q;
        PlaceArm(side, new Vector3(0.07f, _j[Bone.ArmL].Y - 0.13f, _j[Bone.ArmL].Z + 0.17f), new Vector3(0.25f, -1, -0.1f), new Vector3(-0.5f, 0.85f, 0.1f), new Vector3(-0.2f, 0, -1));
        var to = (R[arm].Q, R[arm + 1].Q);
        (R[arm].Q, R[arm + 1].Q, R[arm + 2].Q) = (a, f, h);
        return to;
    }

    /// <summary>
    /// Arms that would go out through a cabin's side are drawn in, the elbow to the ribs and the hand up before the chest, just as far as it
    /// takes: from one thing to the next the arms go by the shortest way, and that may be through the glass. After everything else that moves them.
    /// </summary>
    public void KeepIn(in Cabin? cabin, in Transform3D world, float dt)
    {
        for (int i = 0; i < 2; i++)
        {
            float was = MathF.Max(0, _drawnIn[i] - dt / 0.35f);
            if (cabin is null && was <= 0) { _drawnIn[i] = 0; continue; }
            int s = i == 0 ? 1 : -1, arm = s > 0 ? Bone.ArmL : Bone.ArmR;
            Quaternion a = R[arm].Q, f = R[arm + 1].Q;
            var (ribs, before) = (_tucked ??= [Tucked(1), Tucked(-1)])[i];
            float w = was;
            if (cabin is { } walls && !Inside(walls, world, w))
            {
                float inside = 1;
                for (int k = 0; k < 7; k++) { float mid = (w + inside) / 2; if (Inside(walls, world, mid)) inside = mid; else w = mid; }
                w = inside;
            }
            Draw(w);
            _drawnIn[i] = w;

            void Draw(float by) { R[arm].Q = a.Slerp(ribs, by); R[arm + 1].Q = f.Slerp(before, by); }
            bool Inside(in Cabin c, in Transform3D to, float by)
            {
                Draw(by);
                var g = Frames(); var hand = g[arm + 2];
                var tip = hand * ((_j[arm + 2] - _j[arm + 1]).Normalized() * 0.09f);
                return c.Out(to * g[arm + 1].Origin) <= 0 && c.Out(to * hand.Origin) <= 0 && c.Out(to * tip) <= 0.02f;
            }
        }
    }
}
