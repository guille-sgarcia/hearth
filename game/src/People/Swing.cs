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
    /// <summary>Who stands against this body, at a touch or just let go of (null: nobody).</summary>
    public Puppet? Other;
    /// <summary>How much of the motion is worth working out: 1 near, falling to 0 where the skinned pose alone is drawn.</summary>
    public float Near;
}

/// <summary>
/// How much of the cloth's and hair's own motion a person gets (<see cref="Around.Near"/>): all of it near
/// the eye, none far off or out of sight, where the skinned pose alone is drawn. It moves between
/// the two over a third of a second, so neither shows as a step.
/// </summary>
public struct Nearness
{
    /// <summary>Within this distance of the eye (metres) the motion is worked out; from there on it fades, and past the second it is not.</summary>
    public const float Full = 12, None = 16;
    const float Fade = 0.35f;
    public float Value;

    /// <param name="distance">From the eye (metres, for a lens of 50 degrees: a longer lens sees further).</param>
    public float Step(float distance, bool seen, float dt)
    {
        float want = !seen || distance >= None ? 0 : distance <= Full ? 1 : (None - distance) / (None - Full);
        Value = want > Value ? MathF.Min(want, Value + dt / Fade) : MathF.Max(want, Value - dt / Fade);
        return Value;
    }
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
    /// <summary>The bone a capsule's first end is on.</summary>
    public int BoneOf(int capsule) => _parts[capsule].BoneA;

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

    /// <summary>A round bar across the trunk at a height, as deep and as wide as the body is there.</summary>
    void Bar(int bone, float y, Func<int, bool> own, float under, float most = 1, float wider = 0)
    {
        float front = -1, back = 1, side = 0;
        var P = _p.Human.Positions;
        for (int v = 0; v < _p.Human.Asset.Welded; v++)
        {
            if (!own(_p.Major[v]) || MathF.Abs(P[v * 3 + 1] - y) > 0.015f) continue;
            front = MathF.Max(front, P[v * 3 + 2]); back = MathF.Min(back, P[v * 3 + 2]); side = MathF.Max(side, MathF.Abs(P[v * 3]));
        }
        if (front < back) return;
        float r = MathF.Min(most, (front - back) / 2 - under), half = MathF.Max(0.005f, side - r - under + wider), z = (front + back) / 2;
        Add(bone, new Vector3(half, y, z), r, bone, new Vector3(-half, y, z), r);
    }

    /// <summary>The neck and the head.</summary>
    void Skull(float share)
    {
        var m = _p.Plan.Marks;
        Add(Bone.Neck, m.NeckBase, m.NeckRadius * share, Bone.Head, m.HeadPivot, m.NeckRadius * share);
        float eyeY = (_p.EyeL.Y + _p.EyeR.Y) / 2, back = (_p.EyeL.Z + _p.EyeR.Z) / 2 - 0.075f;
        Add(Bone.Head, new Vector3(0, eyeY + 0.03f, back + 0.005f), 0.075f * share, Bone.Head, new Vector3(0, eyeY - 0.03f, back + 0.01f), 0.066f * share);
    }

    /// <summary>What hair meets: the head, the neck, the shoulders and the chest, and the upper arms.</summary>
    public static BodyShell ForHair(ShapedPerson person)
    {
        var s = new BodyShell(person);
        var m = person.Plan.Marks; var j = s._j;
        bool Trunk(int b) => b is Bone.Chest or Bone.Spine or Bone.Neck;
        // (Hair lies on what is worn there, not on the skin under it.)
        float worn = Outfit.Worn(person.Look), sleeve = person.Look.TopStyle is "tank" or "dress" or Outfit.TOWEL ? 0 : worn;
        foreach (float down in new[] { 0.045f, 0.1f, 0.16f, 0.225f }) s.Bar(Bone.Chest, m.ShoulderY - down, Trunk, 0.002f - worn);
        s.Add(Bone.Chest, new Vector3(m.Shoulder.X, m.Shoulder.Y, m.Shoulder.Z), m.ArmRadius + sleeve, Bone.Chest, new Vector3(-m.Shoulder.X, m.Shoulder.Y, m.Shoulder.Z), m.ArmRadius + sleeve);
        foreach (var (arm, fore) in new[] { (Bone.ArmL, Bone.ForeL), (Bone.ArmR, Bone.ForeR) })
        {
            var up = s.Slice(j[arm], j[fore], 0.3f, 0.02f, b => b == arm, 0.8f);
            var low = s.Slice(j[arm], j[fore], 0.85f, 0.02f, b => b == arm || b == fore, 0.8f);
            s.Add(arm, up.C, up.R + sleeve, arm, low.C, low.R + sleeve);
        }
        s.Skull(1);
        return s;
    }

    /// <summary>What an arm meets: the chest, the belly, the hips, and the thighs.</summary>
    public static BodyShell ForArms(ShapedPerson person)
    {
        var s = new BodyShell(person);
        var m = person.Plan.Marks; var j = s._j;
        bool Trunk(int b) => b is Bone.Chest or Bone.Spine or Bone.Hips or Bone.LegL or Bone.LegR;
        // (Clothes add their own thickness over it: cloth is a part of the arms' room, see ArmRoom.)
        foreach (var (bone, y) in new[] { (Bone.Chest, m.ShoulderY - 0.13f), (Bone.Chest, m.RibY), (Bone.Spine, m.WaistY), (Bone.Hips, (m.WaistY + m.HipY) / 2), (Bone.Hips, m.HipY), (Bone.Hips, (m.HipY + m.CrotchY) / 2), (Bone.Hips, m.CrotchY + 0.02f) })
            s.Bar(bone, y, Trunk, -0.006f);
        foreach (var (leg, shin) in new[] { (Bone.LegL, Bone.ShinL), (Bone.LegR, Bone.ShinR) })
        {
            var top = s.Slice(j[leg], j[shin], 0.14f, 0.025f, b => b == leg, 1f);
            var mid = s.Slice(j[leg], j[shin], 0.62f, 0.02f, b => b == leg, 1f);
            var knee = s.Slice(j[leg], j[shin], 1f, 0.025f, b => b == leg || b == shin, 1f);
            s.Add(leg, top.C, top.R, leg, mid.C, mid.R);
            s.Add(leg, mid.C, mid.R, leg, knee.C, knee.R);
        }
        s.Skull(1);
        return s;
    }

    /// <summary>What a bed's cover lies on: the whole body below the neck.</summary>
    public static BodyShell ForCover(ShapedPerson person)
    {
        var s = new BodyShell(person);
        var m = person.Plan.Marks; var j = s._j;
        bool Trunk(int b) => b is Bone.Chest or Bone.Spine or Bone.Hips or Bone.LegL or Bone.LegR;
        foreach (var (bone, y) in new[] { (Bone.Chest, m.ShoulderY - 0.06f), (Bone.Chest, m.ShoulderY - 0.13f), (Bone.Chest, (m.ShoulderY - 0.13f + m.RibY) / 2), (Bone.Chest, m.RibY), (Bone.Spine, (m.RibY + m.WaistY) / 2), (Bone.Spine, m.WaistY), (Bone.Hips, (m.WaistY + m.HipY) / 2), (Bone.Hips, m.HipY), (Bone.Hips, (m.HipY + m.CrotchY) / 2), (Bone.Hips, m.CrotchY + 0.02f) })
            s.Bar(bone, y, Trunk, -0.006f, 1, 0.016f);
        foreach (var (arm, fore, hand) in new[] { (Bone.ArmL, Bone.ForeL, Bone.HandL), (Bone.ArmR, Bone.ForeR, Bone.HandR) })
        {
            var up = s.Slice(j[arm], j[fore], 0.2f, 0.02f, b => b == arm, 0.95f);
            var elbow = s.Slice(j[arm], j[fore], 1f, 0.02f, b => b == arm || b == fore, 0.95f);
            var wrist = s.Slice(j[fore], j[hand], 0.95f, 0.02f, b => b == fore || b == hand, 0.95f);
            var tips = j[hand] + (j[hand] - j[fore]).Normalized() * 0.15f;
            // (The shoulder, in its sleeve: uppermost in who lies on their side.)
            s.Add(Bone.Chest, j[arm], m.ArmRadius + 0.02f, arm, up.C, up.R + 0.006f);
            // (In a sleeve; and a bent elbow's point is on beyond the joint.)
            s.Add(arm, up.C, up.R + 0.006f, arm, elbow.C + (j[fore] - j[arm]).Normalized() * 0.028f, elbow.R + 0.018f);
            s.Add(fore, elbow.C, elbow.R + 0.012f, fore, wrist.C, wrist.R);
            s.Add(hand, wrist.C, 0.036f, hand, tips, 0.026f);
        }
        foreach (var (leg, shin, foot) in new[] { (Bone.LegL, Bone.ShinL, Bone.FootL), (Bone.LegR, Bone.ShinR, Bone.FootR) })
        {
            var top = s.Slice(j[leg], j[shin], 0.14f, 0.025f, b => b == leg, 1f);
            var mid = s.Slice(j[leg], j[shin], 0.62f, 0.02f, b => b == leg, 1f);
            var knee = s.Slice(j[leg], j[shin], 1f, 0.025f, b => b == leg || b == shin, 1f);
            var calf = s.Slice(j[shin], j[foot], 0.3f, 0.02f, b => b == shin, 1f);
            var ankle = s.Slice(j[shin], j[foot], 0.9f, 0.02f, b => b == shin || b == foot, 1f);
            s.Add(leg, top.C, top.R, leg, mid.C, mid.R);
            s.Add(leg, mid.C, mid.R, leg, knee.C, knee.R);
            s.Add(shin, knee.C, knee.R, shin, calf.C, calf.R);
            s.Add(shin, calf.C, calf.R, shin, ankle.C, ankle.R);
            // (The shoe, heel to toe, as long as the foot in it.)
            float size = (m.Toe.Z - m.Heel.Z) / 0.195f;
            s.Add(foot, j[foot] + new Vector3(0, -0.02f, -0.02f) * size, 0.05f * size, foot, j[foot] + new Vector3(0, -0.045f, 0.16f) * size, 0.042f * size);
        }
        return s;
    }

    /// <summary>How many of <see cref="ForSkirt"/>'s capsules, the first ones, are bars across the hips; the rest are the legs'.</summary>
    public const int SkirtBars = 2;

    /// <summary>What a skirt meets: the seat and hips, the thighs, the knees and the shins.</summary>
    public static BodyShell ForSkirt(ShapedPerson person)
    {
        var s = new BodyShell(person);
        var m = person.Plan.Marks; var j = s._j;
        // (Not the hands: a hand hanging in the cloth's own line would hook it up. The poses keep hands out of it.)
        // (The seat and the belly are each a round bar across the hips.)
        foreach (float y in new[] { m.HipY - 0.02f, m.CrotchY + 0.035f }) s.Bar(Bone.Hips, y, b => b is Bone.Hips or Bone.LegL or Bone.LegR, 0.004f);
        foreach (var (leg, shin, foot) in new[] { (Bone.LegL, Bone.ShinL, Bone.FootL), (Bone.LegR, Bone.ShinR, Bone.FootR) })
        {
            bool Thigh(int b) => b == leg;
            bool Lower(int b) => b == shin;
            // (From just under the hip's joint: started lower, a raised thigh's outer side came through at the hip.)
            var top = s.Slice(j[leg], j[shin], 0.14f, 0.025f, Thigh, 0.93f);
            var mid = s.Slice(j[leg], j[shin], 0.62f, 0.02f, Thigh, 0.96f);
            var knee = s.Slice(j[leg], j[shin], 1f, 0.025f, b => b == leg || b == shin, 0.96f);
            var calf = s.Slice(j[shin], j[foot], 0.3f, 0.02f, Lower, 1f);
            var ankle = s.Slice(j[shin], j[foot], 0.85f, 0.02f, Lower, 0.9f);
            // (A finger fuller than the leg is: a heavy hem swinging down past it, as somebody gets up, let the calf through between two of its points.)
            s.Add(shin, knee.C, knee.R + 0.010f, shin, calf.C, calf.R + 0.010f);
            s.Add(shin, calf.C, calf.R, shin, ankle.C, ankle.R);
            s.Add(leg, mid.C, mid.R, leg, knee.C, knee.R);
            s.Add(leg, top.C, top.R, leg, mid.C, mid.R);
        }
        return s;
    }

    /// <summary>How many capsules <see cref="Legs"/> is.</summary>
    public const int LegBars = 6;
    /// <summary>Somebody else's legs as they are posed, in the world, for this one's skirt: the thighs as they were measured for keeping the arms out of them, and the shins.</summary>
    public static void Legs(Puppet who, Span<Capsule> into)
    {
        var g = who.Posing.Frames(); var at = who.Skeleton; var m = who.Plan.Marks; float s = m.Scale;
        var shell = who.Posing.Room?.Shell; int thighs = shell is null ? 0 : shell._parts.FindIndex(p => p.BoneA == Bone.LegL);
        for (int k = 0; k < 4; k++)
        {
            int leg = k < 2 ? Bone.LegL : Bone.LegR;
            if (shell is not null && thighs >= 0) { var p = shell._parts[thighs + k]; into[k] = new Capsule(Num(at * (g[p.BoneA] * p.A)), Num(at * (g[p.BoneB] * p.B)), (p.Ra + 0.004f) * s, (p.Rb + 0.004f) * s); }
            else { var hip = at * g[leg].Origin; into[k] = new Capsule(Num(hip), Num(at * g[k < 2 ? Bone.ShinL : Bone.ShinR].Origin), m.ThighRadius * s, m.ThighRadius * 0.7f * s); }
        }
        for (int k = 0; k < 2; k++)
            into[4 + k] = new Capsule(Num(at * g[k == 0 ? Bone.ShinL : Bone.ShinR].Origin), Num(at * g[k == 0 ? Bone.FootL : Bone.FootR].Origin), (m.ThighRadius * 0.72f + 0.006f) * s, (m.ThighRadius * 0.5f + 0.006f) * s);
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
