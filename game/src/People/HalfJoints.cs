using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// Elbows and knees that keep their width. Skin shared half and half between two bones is pulled in
/// to the joint when it bends far (an elbow at 120° kept 40% of its width). A bone in between, turned half the
/// way, carries that shared skin instead: two bends of half the angle, each pulling in little.
/// The four bones come first of the added ones (from <see cref="Bone.Count"/>), before the skirt's
/// and the hair's; the body and all clothes take their weights through <see cref="Share"/>.
/// </summary>
public sealed class HalfJoints : Swing
{
    /// <summary>The joint's lower bone, per half bone (its parent is the upper).</summary>
    static readonly int[] Lower = [Bone.ForeL, Bone.ForeR, Bone.ShinL, Bone.ShinR];
    static readonly string[] Names = ["elbowL", "elbowR", "kneeL", "kneeR"];
    public const int Count = 4;

    readonly Posing _pose;
    public HalfJoints(Posing pose) => _pose = pose;

    public static IEnumerable<ExtraBone> Bones(Vector3[] joints)
    {
        for (int i = 0; i < Count; i++) yield return new ExtraBone(Names[i], Bone.Parent[Lower[i]], joints[Lower[i]]);
    }

    /// <summary>Move what the upper and the lower bone share at a point to the half bone between them. The four weights at <paramref name="o"/> keep their sum.</summary>
    public static void Share(int[] bones, float[] weights, int o)
    {
        for (int i = 0; i < Count; i++)
        {
            int lower = Lower[i], upper = Bone.Parent[lower], a = -1, b = -1;
            for (int k = o; k < o + 4; k++)
            {
                if (weights[k] <= 0) continue;
                if (bones[k] == upper) a = k; else if (bones[k] == lower) b = k;
            }
            if (a < 0 || b < 0) continue;
            float m = MathF.Min(weights[a], weights[b]);
            int less = weights[a] <= weights[b] ? a : b, more = less == a ? b : a;
            weights[more] -= m;
            bones[less] = Bone.Count + i; weights[less] = 2 * m;
        }
    }

    public override void Tick(float dt, ExtraPose pose, in Around at)
    {
        for (int i = 0; i < Count; i++) pose.Turn(Bone.Count + i, Quaternion.Identity.Slerp(_pose.R[Lower[i]].Q, 0.5f));
    }
}
