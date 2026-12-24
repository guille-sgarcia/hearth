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

    public void Clear()
    {
        Array.Clear(Rot);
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
    }

    public void Scale(float w)
    {
        for (int i = 0; i < Rot.Length; i++) Rot[i] *= w;
        Hx *= w; Hy *= w; Hz *= w;
        for (int i = 0; i < 2; i++) { Neck[i] *= w; Heart[i] *= w; Mouth[i] *= w; }
    }

    public void CopyFrom(PoseDelta other)
    {
        Array.Copy(other.Rot, Rot, Rot.Length);
        Hx = other.Hx; Hy = other.Hy; Hz = other.Hz;
        for (int i = 0; i < 2; i++) { Neck[i] = other.Neck[i]; Heart[i] = other.Heart[i]; Mouth[i] = other.Mouth[i]; }
    }

    public bool IsZero
    {
        get
        {
            foreach (var r in Rot) if (r != 0) return false;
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
    /// <summary>Upper-body only (gestures): a layer that leaves the legs to the pose under it.</summary>
    public bool Upper;

    /// <summary>Add this clip at time <paramref name="t"/> (0..1) into <paramref name="into"/>, scaled by <paramref name="weight"/>.</summary>
    public void Sample(float t, PoseDelta into, float weight = 1)
    {
        if (weight == 0) return;
        foreach (var tr in Tracks)
        {
            float v = tr.Sample(t, Loop) * weight;
            switch (tr.Ch)
            {
                case Ch.RX: into.Rot[tr.Bone * 3] += v; break;
                case Ch.RY: into.Rot[tr.Bone * 3 + 1] += v; break;
                case Ch.RZ: into.Rot[tr.Bone * 3 + 2] += v; break;
                case Ch.PX: into.Hx += v; break;
                case Ch.PY: into.Hy += v; break;
                case Ch.PZ: into.Hz += v; break;
                case Ch.Neck: into.Neck[tr.Bone < Rig.ArmR ? 0 : 1] += v; break;
                case Ch.Mouth: into.Mouth[tr.Bone < Rig.ArmR ? 0 : 1] += v; break;
                case Ch.Heart: into.Heart[tr.Bone < Rig.ArmR ? 0 : 1] += v; break;
            }
        }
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
        return c;
    }
}
