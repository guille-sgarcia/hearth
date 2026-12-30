using System;
using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>
/// Hearth's 17 bones as the animation layer names them (the same order as <c>People.Bone</c>), and
/// which bone is each one's mirror. Godot-free, so clips are sampled and tested under <c>dotnet test</c>.
/// </summary>
public static class Rig
{
    public const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Head = 4;
    public const int ArmL = 5, ForeL = 6, HandL = 7, ArmR = 8, ForeR = 9, HandR = 10;
    public const int LegL = 11, ShinL = 12, FootL = 13, LegR = 14, ShinR = 15, FootR = 16;
    public const int Count = 17;

    /// <summary>The bone on the other side (a centre bone is its own mirror).</summary>
    public static int Mirror(int bone) => bone switch
    {
        >= ArmL and <= HandL => bone + 3,
        >= ArmR and <= HandR => bone - 3,
        >= LegL and <= FootL => bone + 3,
        >= LegR and <= FootR => bone - 3,
        _ => bone,
    };

    public static bool IsLeg(int bone) => bone >= LegL;
    public static bool IsArm(int bone) => bone >= ArmL && bone <= HandR;
}

/// <summary>What a track drives: a turn about the bone's x, y or z (radians, added to the base pose), the hips' offset (body metres), or
/// how far (0..1) a hand has gone to a place on the body itself: the side of the neck, the breastbone, the mouth. Each body finds its own arm for that.</summary>
/// <para>PX, PY and PZ on a foot bone lift or move that foot from where it stands (body metres); everywhere else they are the hips'.</para>
public enum Ch { RX, RY, RZ, PX, PY, PZ, Neck, Heart, Mouth }

/// <summary>One key: a time through the clip (0..1) and a value.</summary>
public readonly record struct Key(float T, float V);

/// <summary>One curve of a clip: keys on one channel of one bone, eased through by Catmull-Rom.</summary>
public sealed class Track
{
    public required int Bone;
    public required Ch Ch;
    public required Key[] Keys;

    /// <summary>The curve at <paramref name="t"/> (0..1). A loop wraps from the last key to the first; a one-shot eases into its first and last keys.</summary>
    public float Sample(float t, bool loop)
    {
        var k = Keys;
        int n = k.Length;
        if (n == 0) return 0;
        if (n == 1) return k[0].V;
        if (!loop)
        {
            if (t <= k[0].T) return k[0].V;
            if (t >= k[n - 1].T) return k[n - 1].V;
            int i = 0;
            while (i < n - 2 && t >= k[i + 1].T) i++;
            Key a = k[i], b = k[i + 1];
            // (A hand's way to a place on the body stops at every key: carried through one it would go past the place.)
            if (Ch is Ch.Neck or Ch.Heart or Ch.Mouth) return Hermite(t, a.T, a.V, b.T, b.V, null, null, null, null);
            float? pT = i > 0 ? k[i - 1].T : null, pV = i > 0 ? k[i - 1].V : null;
            float? qT = i + 2 < n ? k[i + 2].T : null, qV = i + 2 < n ? k[i + 2].V : null;
            return Hermite(t, a.T, a.V, b.T, b.V, pT, pV, qT, qV);
        }
        t -= MathF.Floor(t);
        // The keys laid out round the loop: E(j) is key j mod n, a whole cycle on per wrap.
        Key E(int j)
        {
            int w = (int)MathF.Floor(j / (float)n);
            var key = k[j - w * n];
            return new Key(key.T + w, key.V);
        }
        int s = -1;
        while (s < n - 1 && t >= E(s + 1).T) s++;
        Key a0 = E(s), b0 = E(s + 1), p0 = E(s - 1), q0 = E(s + 2);
        return Hermite(t, a0.T, a0.V, b0.T, b0.V, p0.T, p0.V, q0.T, q0.V);
    }

    static float Hermite(float t, float t0, float v0, float t1, float v1, float? pT, float? pV, float? qT, float? qV)
    {
        float span = t1 - t0;
        if (span <= 1e-6f) return v1;
        float u = (t - t0) / span;
        // Catmull-Rom tangents for uneven key spacing, scaled into this span; flat at a one-shot's ends.
        float m0 = pT is { } pt && pV is { } pv && t1 - pt > 1e-6f ? (v1 - pv) / (t1 - pt) * span : 0;
        float m1 = qT is { } qt && qV is { } qv && qt - t0 > 1e-6f ? (qv - v0) / (qt - t0) * span : 0;
        float u2 = u * u, u3 = u2 * u;
        return (2 * u3 - 3 * u2 + 1) * v0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * v1 + (u3 - u2) * m1;
    }
}

/// <summary>
/// A pose as offsets from a base pose: a turn (x, y, z radians, applied in YXZ order) per bone and the
/// hips' offset. Clips write into it; layers add and blend it.
/// </summary>
public sealed class PoseDelta
{
    public readonly float[] Rot = new float[Rig.Count * 3];
    public float Hx, Hy, Hz;
    /// <summary>How far each hand (left, right) is brought to the neck, the breastbone and the mouth: see <see cref="Ch.Neck"/>.</summary>
    public readonly float[] Neck = new float[2], Heart = new float[2], Mouth = new float[2];

    /// <summary>Hands brought to places, the later over the earlier (see <see cref="HandTrack"/>).</summary>
    public readonly List<HandAim> Aims = new(6);
    /// <summary>What carries the body, and feet brought to places, the later over the earlier (see <see cref="BodyTrack"/>).</summary>
    public readonly List<BodyAim> Bodies = new(3);
    public readonly List<FootAim> Feet = new(6);
    /// <summary>How far each foot (left, right) is moved from where it stands: x, y, z of the left, then of the right.</summary>
    public readonly float[] Step = new float[6];

    public void Clear()
    {
        Array.Clear(Rot);
        Aims.Clear(); Bodies.Clear(); Feet.Clear(); Array.Clear(Step);
        Array.Clear(Neck); Array.Clear(Heart); Array.Clear(Mouth);
        Hx = Hy = Hz = 0;
    }

    public float this[int bone, int axis]
    {
        get => Rot[bone * 3 + axis];
        set => Rot[bone * 3 + axis] = value;
    }

    /// <summary>this += other * w.</summary>
    public void Add(PoseDelta other, float w)
    {
        for (int i = 0; i < Rot.Length; i++) Rot[i] += other.Rot[i] * w;
        Hx += other.Hx * w; Hy += other.Hy * w; Hz += other.Hz * w;
        for (int i = 0; i < 2; i++) { Neck[i] += other.Neck[i] * w; Heart[i] += other.Heart[i] * w; Mouth[i] += other.Mouth[i] * w; }
        for (int i = 0; i < Step.Length; i++) Step[i] += other.Step[i] * w;
        foreach (var aim in other.Aims) { var a = aim; a.W *= w; Aims.Add(a); }
        foreach (var body in other.Bodies) { var b = body; b.W *= w; Bodies.Add(b); }
        foreach (var foot in other.Feet) { var f = foot; f.W *= w; Feet.Add(f); }
    }

    public void Scale(float w)
    {
        for (int i = 0; i < Rot.Length; i++) Rot[i] *= w;
        Hx *= w; Hy *= w; Hz *= w;
        for (int i = 0; i < 2; i++) { Neck[i] *= w; Heart[i] *= w; Mouth[i] *= w; }
        for (int i = 0; i < Step.Length; i++) Step[i] *= w;
        for (int i = 0; i < Aims.Count; i++) { var a = Aims[i]; a.W *= w; Aims[i] = a; }
        for (int i = 0; i < Bodies.Count; i++) { var b = Bodies[i]; b.W *= w; Bodies[i] = b; }
        for (int i = 0; i < Feet.Count; i++) { var f = Feet[i]; f.W *= w; Feet[i] = f; }
    }

    public void CopyFrom(PoseDelta other)
    {
        Array.Copy(other.Rot, Rot, Rot.Length);
        Hx = other.Hx; Hy = other.Hy; Hz = other.Hz;
        for (int i = 0; i < 2; i++) { Neck[i] = other.Neck[i]; Heart[i] = other.Heart[i]; Mouth[i] = other.Mouth[i]; }
        Array.Copy(other.Step, Step, Step.Length);
        Aims.Clear(); Aims.AddRange(other.Aims);
        Bodies.Clear(); Bodies.AddRange(other.Bodies); Feet.Clear(); Feet.AddRange(other.Feet);
    }

    public bool IsZero
    {
        get
        {
            foreach (var r in Rot) if (r != 0) return false;
            foreach (var f in Step) if (f != 0) return false;
            foreach (var a in Aims) if (a.W > 0) return false;
            foreach (var b in Bodies) if (b.W > 0) return false;
            foreach (var f in Feet) if (f.W > 0) return false;
            return Hx == 0 && Hy == 0 && Hz == 0 && Neck[0] == 0 && Neck[1] == 0 && Heart[0] == 0 && Heart[1] == 0 && Mouth[0] == 0 && Mouth[1] == 0;
        }
    }
}

/// <summary>
/// An animation clip authored in code: tracks of keys over a normalised time (0..1) that lasts
/// <see cref="Seconds"/>. Sampled values are offsets added to a body's base pose, so one clip fits
/// every body (the base pose carries the body's own arm hang, stance and seat).
/// </summary>
public sealed class Clip
{
    public required string Name;
    public float Seconds = 1;
    public bool Loop;
    public readonly List<Track> Tracks = new();
    /// <summary>The hands that go somewhere in it.</summary>
    public readonly List<HandTrack> Hands = new();
    /// <summary>What carries the body in it, where that is not its feet; and feet that go to places.</summary>
    public BodyTrack? Body;
    public readonly List<FootTrack> Feet = new();
    /// <summary>Done walking or running on a belt: how fast that goes under the feet (m/s; 0: none).</summary>
    public float Belt;
    /// <summary>A held clip that is a step of a job: gone through once in the time the step has, and kept at its end.</summary>
    public bool Stays;
    /// <summary>The part of the clip in which what it is done with is in the hands (0..1).</summary>
    public float Has = 0, Lets = 1;
    /// <summary>Upper-body only (gestures): a layer that leaves the legs to the pose under it.</summary>
    public bool Upper;

    /// <summary>Add this clip at time <paramref name="t"/> (0..1) into <paramref name="into"/>, scaled by <paramref name="weight"/>.</summary>
    public void Sample(float t, PoseDelta into, float weight = 1)
    {
        if (weight == 0) return;
        bool round = Loop && !Stays;
        if (Stays) t = Math.Clamp(t, 0, 1);
        foreach (var tr in Tracks)
        {
            float v = tr.Sample(t, round) * weight;
            switch (tr.Ch)
            {
                case Ch.RX: into.Rot[tr.Bone * 3] += v; break;
                case Ch.RY: into.Rot[tr.Bone * 3 + 1] += v; break;
                case Ch.RZ: into.Rot[tr.Bone * 3 + 2] += v; break;
                case Ch.PX when tr.Bone is Rig.FootL or Rig.FootR: into.Step[tr.Bone == Rig.FootL ? 0 : 3] += v; break;
                case Ch.PY when tr.Bone is Rig.FootL or Rig.FootR: into.Step[tr.Bone == Rig.FootL ? 1 : 4] += v; break;
                case Ch.PZ when tr.Bone is Rig.FootL or Rig.FootR: into.Step[tr.Bone == Rig.FootL ? 2 : 5] += v; break;
                case Ch.PX: into.Hx += v; break;
                case Ch.PY: into.Hy += v; break;
                case Ch.PZ: into.Hz += v; break;
                case Ch.Neck: into.Neck[tr.Bone < Rig.ArmR ? 0 : 1] += v; break;
                case Ch.Mouth: into.Mouth[tr.Bone < Rig.ArmR ? 0 : 1] += v; break;
                case Ch.Heart: into.Heart[tr.Bone < Rig.ArmR ? 0 : 1] += v; break;
            }
        }
        foreach (var hand in Hands) into.Aims.Add(hand.At(t, round, weight, Loop));
        if (Body is { } body) into.Bodies.Add(body.At(t, round, weight));
        foreach (var foot in Feet) into.Feet.Add(foot.At(t, round, weight));
    }

    /// <summary>One channel at a time (tests and the gait's leg sampling).</summary>
    public float Value(int bone, Ch ch, float t)
    {
        float v = 0;
        foreach (var tr in Tracks) if (tr.Bone == bone && tr.Ch == ch) v += tr.Sample(t, Loop);
        return v;
    }

    public Clip Keys(int bone, Ch ch, params (float t, float v)[] keys)
    {
        var k = new Key[keys.Length];
        for (int i = 0; i < keys.Length; i++) k[i] = new Key(keys[i].t, keys[i].v);
        Array.Sort(k, (a, b) => a.T.CompareTo(b.T));
        Tracks.Add(new Track { Bone = bone, Ch = ch, Keys = k });
        return this;
    }

    /// <summary>A hand's way through a loop: the places it goes round by.</summary>
    public Clip Hand(int side, Space space, params Stop[] stops)
    {
        Array.Sort(stops, (a, b) => a.T.CompareTo(b.T));
        Hands.Add(new HandTrack { Side = side, Space = space, Stops = stops });
        return this;
    }

    /// <summary>The body carried through a clip by something other than its feet.</summary>
    public Clip Borne(Bear by, float bar, params Put[] spots) { Body = new BodyTrack { Bear = by, Bar = bar, Spots = spots }; return this; }
    public Clip Borne(Bear by, params Put[] spots) => Borne(by, 0, spots);
    /// <summary>A foot's way through places (<paramref name="sized"/>: lengths go with the body's size).</summary>
    public Clip Foot(int side, bool sized, params Put[] spots) { Feet.Add(new FootTrack { Side = side, Sized = sized, Spots = spots }); return this; }

    /// <summary>A hand's way in a one-shot: at the first place by <paramref name="from"/>, let go of the last at <paramref name="until"/>.</summary>
    public Clip Reach(int side, Space space, float from, float until, params Stop[] stops)
    {
        Hand(side, space, stops);
        Hands[^1].In = from; Hands[^1].Out = until;
        return this;
    }

    /// <summary>
    /// Copy every left-side and centre track to the other side, half a cycle later for a loop
    /// (<paramref name="shift"/>): left limbs go to the right with y and z turned the other way;
    /// centre bones are already drawn for both sides and stay.
    /// </summary>
    public Clip MirrorLimbs(float shift = 0.5f)
    {
        var add = new List<Track>();
        foreach (var tr in Tracks)
        {
            int m = Rig.Mirror(tr.Bone);
            if (m == tr.Bone || !(tr.Bone is >= Rig.ArmL and <= Rig.HandL || tr.Bone is >= Rig.LegL and <= Rig.FootL)) continue;
            float sign = tr.Ch is Ch.RY or Ch.RZ ? -1 : 1;
            var keys = new Key[tr.Keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                float t = tr.Keys[i].T + shift;
                if (Loop) t -= MathF.Floor(t);
                keys[i] = new Key(t, tr.Keys[i].V * sign);
            }
            Array.Sort(keys, (a, b) => a.T.CompareTo(b.T));
            add.Add(new Track { Bone = m, Ch = tr.Ch, Keys = keys });
        }
        Tracks.AddRange(add);
        return this;
    }

    /// <summary>The whole clip mirrored left for right (a gesture made with the other hand).</summary>
    public Clip Mirrored(string name)
    {
        var c = new Clip { Name = name, Seconds = Seconds, Loop = Loop, Upper = Upper };
        foreach (var tr in Tracks)
        {
            float sign = tr.Ch is Ch.RY or Ch.RZ or Ch.PX ? -1 : 1;
            var keys = new Key[tr.Keys.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Key(tr.Keys[i].T, tr.Keys[i].V * sign);
            c.Tracks.Add(new Track { Bone = Rig.Mirror(tr.Bone), Ch = tr.Ch, Keys = keys });
        }
        foreach (var h in Hands) c.Hands.Add(new HandTrack { Side = -h.Side, Space = h.Space, Stops = h.Stops, In = h.In, Out = h.Out });
        return c;
    }
}
