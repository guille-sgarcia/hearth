using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>What is round a body this frame, for what swings on it.</summary>
public struct Around
{
    /// <summary>The skeleton's space (body metres) in the world, and its scale.</summary>
    public Transform3D World;
    public float Scale;
    /// <summary>The air (m/s).</summary>
    public Vector3 Wind;
    /// <summary>The seat or the bed the body is on, if any (world).</summary>
    public Ledge Seat;
    /// <summary>How much of the motion is worth working out: 1 near, falling to 0 where the skinned pose alone is drawn.</summary>
    public float Near;
}

/// <summary>Something on a body with a motion of its own (a skirt, hair), moved after the pose each frame by its own bones.</summary>
public abstract class Swing
{
    /// <summary>One frame: set this swing's bones in <paramref name="pose"/>.</summary>
    public abstract void Tick(float dt, ExtraPose pose, in Around at);
    /// <summary>Forget all motion: rest on the body again at the next frame.</summary>
    public virtual void Restart() { }
}

/// <summary>
/// The bones the clothes and hair add, posed over the body's own (skeleton space, body metres).
/// A bone with a parent turns about its rest joint; one without (parent -1: a point of cloth) is
/// placed freely in skeleton space.
/// </summary>
public sealed class ExtraPose
{
    readonly Transform3D[] _body = new Transform3D[Bone.Count];
    readonly int[] _parent;
    readonly Vector3[] _rest;
    public readonly Vector3[] Pos;
    public readonly Quaternion[] Rot;

    public ExtraPose(List<ExtraBone> bones, Vector3[] joints)
    {
        int n = bones.Count;
        _parent = new int[n]; _rest = new Vector3[n]; Pos = new Vector3[n]; Rot = new Quaternion[n];
        for (int i = 0; i < n; i++)
        {
            int p = bones[i].Parent;
            _parent[i] = p;
            Pos[i] = _rest[i] = bones[i].Rest - (p < 0 ? Vector3.Zero : p < Bone.Count ? joints[p] : bones[p - Bone.Count].Rest);
            Rot[i] = Quaternion.Identity;
        }
    }

    public int Count => _rest.Length;
    public void Body(Transform3D[] frames) => Array.Copy(frames, _body, Bone.Count);
    public bool Loose(int extra) => _parent[extra] < 0;
    public Vector3 Rest(int bone) => _rest[bone - Bone.Count];
    public void Turn(int bone, Quaternion q) => Rot[bone - Bone.Count] = q;
    public void Place(int bone, Vector3 at, Quaternion q) { Pos[bone - Bone.Count] = at; Rot[bone - Bone.Count] = q; }

    public Transform3D Global(int bone)
    {
        if (bone < Bone.Count) return _body[bone];
        int i = bone - Bone.Count;
        var own = new Transform3D(new Basis(Rot[i]), Pos[i]);
        return _parent[i] < 0 ? own : Global(_parent[i]) * own;
    }
}

/// <summary>Capsules fitted to one person's own body, each carried by two bones: what cloth and hair are kept out of.</summary>
public sealed class BodyShell
{
    struct Part { public int BoneA, BoneB; public Vector3 A, B; public float Ra, Rb; }
    readonly List<Part> _parts = new();
    readonly ShapedPerson _p;
    readonly Vector3[] _j;

    public BodyShell(ShapedPerson person) { _p = person; _j = person.Plan.Joints; }

    public int Count => _parts.Count;

    /// <summary>A round slice of the body across the line from <paramref name="a"/> to <paramref name="b"/> at <paramref name="t"/>: its middle and radius, over the points the given bones move.</summary>
    (Vector3 C, float R) Slice(Vector3 a, Vector3 b, float t, float half, Func<int, bool> own, float share)
    {
        var P = _p.Human.Positions;
        var dir = (b - a).Normalized(); var c = a.Lerp(b, t);
        var near = new List<Vector3>();
        for (int v = 0; v < _p.Human.Asset.Welded; v++)
        {
            if (!own(_p.Major[v])) continue;
            var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) - c;
            float along = p.Dot(dir);
            if (MathF.Abs(along) < half) near.Add(p - dir * along);
        }
        if (near.Count < 8) return (c, 0.03f);
        Vector3 lo = near[0], hi = near[0];
        foreach (var p in near) { lo = lo.Min(p); hi = hi.Max(p); }
        var mid = (lo + hi) / 2;
        var far = near.ConvertAll(p => (p - mid).Length());
        far.Sort();
        return (c + mid, far[(int)((far.Count - 1) * share)]);
    }

    void Add(int boneA, Vector3 a, float ra, int boneB, Vector3 b, float rb) =>
        _parts.Add(new Part { BoneA = boneA, BoneB = boneB, A = a - _j[boneA], B = b - _j[boneB], Ra = ra, Rb = rb });

    /// <summary>What a skirt meets: the seat and hips, the thighs, the knees and the shins.</summary>
    public static BodyShell ForSkirt(ShapedPerson person)
    {
        var s = new BodyShell(person);
        var m = person.Plan.Marks; var j = s._j;
        // (Not the hands: a hand hanging in the cloth's own line would hook it up. The poses keep hands out of it.)
        // (The seat and the belly are each a round bar across the hips.)
        foreach (float y in new[] { m.HipY - 0.02f, m.CrotchY + 0.035f })
        {
            float front = 0, back = 0, side = 0;
            var P = person.Human.Positions;
            for (int v = 0; v < person.Human.Asset.Welded; v++)
            {
                if (person.Major[v] is not (Bone.Hips or Bone.LegL or Bone.LegR) || MathF.Abs(P[v * 3 + 1] - y) > 0.015f) continue;
                front = MathF.Max(front, P[v * 3 + 2]); back = MathF.Min(back, P[v * 3 + 2]); side = MathF.Max(side, MathF.Abs(P[v * 3]));
            }
            float r = (front - back) / 2 - 0.004f, half = MathF.Max(0.01f, side - r - 0.004f), z = (front + back) / 2;
            s.Add(Bone.Hips, new Vector3(half, y, z), r, Bone.Hips, new Vector3(-half, y, z), r);
        }
        foreach (var (leg, shin, foot) in new[] { (Bone.LegL, Bone.ShinL, Bone.FootL), (Bone.LegR, Bone.ShinR, Bone.FootR) })
        {
            bool Thigh(int b) => b == leg;
            bool Lower(int b) => b == shin;
            var top = s.Slice(j[leg], j[shin], 0.3f, 0.02f, Thigh, 0.8f);
            var mid = s.Slice(j[leg], j[shin], 0.62f, 0.02f, Thigh, 0.9f);
            var knee = s.Slice(j[leg], j[shin], 1f, 0.025f, b => b == leg || b == shin, 0.9f);
            var calf = s.Slice(j[shin], j[foot], 0.3f, 0.02f, Lower, 0.9f);
            var ankle = s.Slice(j[shin], j[foot], 0.85f, 0.02f, Lower, 0.9f);
            s.Add(shin, knee.C, knee.R, shin, calf.C, calf.R);
            s.Add(shin, calf.C, calf.R, shin, ankle.C, ankle.R);
            s.Add(leg, mid.C, mid.R, leg, knee.C, knee.R);
            s.Add(leg, top.C, top.R, leg, mid.C, mid.R);
        }
        return s;
    }

    /// <summary>The capsules on the posed body, in the world.</summary>
    public void Pose(Capsule[] into, Span<Transform3D> bones, float scale)
    {
        for (int i = 0; i < _parts.Count; i++)
        {
            var p = _parts[i];
            into[i] = new Capsule(Num(bones[p.BoneA] * p.A), Num(bones[p.BoneB] * p.B), p.Ra * scale, p.Rb * scale);
        }
    }

    public static System.Numerics.Vector3 Num(Vector3 v) => new(v.X, v.Y, v.Z);
}
