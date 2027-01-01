using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>
/// Where a hand's place is measured from. Everything is drawn for the left hand (x out to the left, y up, z ahead)
/// and mirrored for the right.
/// </summary>
public enum Space
{
    /// <summary>From that arm's own shoulder joint, turning with the chest; a length is a share of a grown arm (0.47 from shoulder to wrist).</summary>
    Chest,
    /// <summary>From the middle of the body on the floor: y over the top being worked at (<c>Posing.Top</c>: a counter, a table, a bed), in metres of the world. Keeps still while the body leans and breathes.</summary>
    Top,
    /// <summary>From the middle of where the body stands, up from the floor there, in metres of the world: a rail, a bar, a pedal's place on a machine.</summary>
    Floor,
    /// <summary>The same, but lengths go with the body's size: the hands on a mat.</summary>
    Mat,
    /// <summary>From that side's knee joint, in the body's upright frame (body metres).</summary>
    Knee,
    /// <summary>From the lips, turning with the head (body metres).</summary>
    Lips,
    /// <summary>From the other wrist, in the body's upright frame, x still outward from the middle (body metres).</summary>
    Other,
}

/// <summary>How a hand is held at a place: the way the fingers point, the way the palm faces, and the way the elbow hangs (left hand).</summary>
public readonly record struct Hold(Vector3 Fingers, Vector3 Palm, Vector3 Elbow, Fist Shape = Fist.Grip)
{
    static Vector3 V(float x, float y, float z) => new(x, y, z);
    /// <summary>Fingers ahead, palm in: a fist round something upright (a spoon in a pan, a glass).</summary>
    public static readonly Hold Upright = new(V(-0.35f, -0.1f, 0.93f), V(-0.93f, -0.05f, -0.35f), V(0.6f, -0.7f, -0.5f));
    /// <summary>Palm down over a top, fingers ahead: typing, smoothing, steadying a board.</summary>
    public static readonly Hold Down = new(V(-0.25f, -0.12f, 0.96f), V(-0.05f, -0.99f, -0.12f), V(0.7f, -0.6f, -0.4f), Fist.Relaxed);
    public static readonly Hold Flat = Down with { Shape = Fist.Flat };
    /// <summary>A fist round something level that points in and ahead: a knife's handle, a broom.</summary>
    public static readonly Hold Over = new(V(-0.45f, -0.35f, 0.82f), V(-0.35f, -0.85f, -0.4f), V(0.75f, -0.5f, -0.45f));
    /// <summary>Palm up, fingers ahead and in: offering, holding under.</summary>
    public static readonly Hold Up = new(V(-0.2f, 0.12f, 0.97f), V(-0.15f, 0.97f, -0.12f), V(0.4f, -0.8f, -0.45f), Fist.Open);
    /// <summary>Palms toward each other, fingers up and ahead: a clap, a prayer.</summary>
    public static readonly Hold Together = new(V(-0.12f, 0.62f, 0.78f), V(-1, -0.05f, -0.05f), V(0.7f, -0.7f, -0.1f), Fist.Flat);
    /// <summary>Palm ahead, fingers up: stop, a wave, warming hands.</summary>
    public static readonly Hold Out = new(V(0.05f, 0.9f, 0.42f), V(-0.1f, -0.42f, 0.9f), V(0.6f, -0.8f, -0.2f), Fist.Open);
    /// <summary>The hand at the face or the head, palm to it, from the side and below.</summary>
    public static readonly Hold Face = new(V(-0.45f, 0.85f, -0.2f), V(-0.5f, -0.2f, -0.85f), V(0.6f, -1, 0.15f), Fist.Relaxed);
    /// <summary>Across the front of the body, palm to it.</summary>
    public static readonly Hold Across = new(V(-0.96f, 0.1f, 0.15f), V(-0.15f, -0.15f, -0.97f), V(0.8f, -0.75f, 0.2f), Fist.Relaxed);
}

/// <summary>The shape a hand takes at a place (the same names as the poses' hand shapes).</summary>
public enum Fist { Relaxed, Open, Flat, Grip }

/// <summary>A hand brought to a place, <see cref="W"/> of the way (0..1), this frame.</summary>
public struct HandAim
{
    public float W;
    /// <summary>1 the left hand, -1 the right.</summary>
    public int Side;
    public Space Space;
    public Vector3 At, Fingers, Palm, Elbow;
    public Fist Shape;
}

/// <summary>One stop on a hand's way: the time (0..1), the place and how it is held there.</summary>
public readonly record struct Stop(float T, float X, float Y, float Z, Hold Hold);

/// <summary>
/// A hand's way through a clip, as places rather than turns: each body's own arm is worked out to it, so a hand
/// is on the pan or the page whatever the arm's length. A one-shot goes to its first stop, along them, and back to
/// whatever the pose had.
/// </summary>
public sealed class HandTrack
{
    public required int Side;
    public required Space Space;
    public required Stop[] Stops;
    /// <summary>A one-shot: there by <see cref="In"/> and on the way back from <see cref="Out"/> (0..1).</summary>
    public float In = 0.3f, Out = 0.7f;
    Track[]? _curves;

    static float Part(in Stop s, int i) => i switch
    {
        0 => s.X, 1 => s.Y, 2 => s.Z,
        3 => s.Hold.Fingers.X, 4 => s.Hold.Fingers.Y, 5 => s.Hold.Fingers.Z,
        6 => s.Hold.Palm.X, 7 => s.Hold.Palm.Y, 8 => s.Hold.Palm.Z,
        9 => s.Hold.Elbow.X, 10 => s.Hold.Elbow.Y, _ => s.Hold.Elbow.Z,
    };

    /// <summary>One curve a number: of the twelve, only what changes has more than a key.</summary>
    Track[] Curves()
    {
        var made = new Track[12];
        for (int i = 0; i < 12; i++)
        {
            bool same = true;
            foreach (var s in Stops) same &= Part(s, i) == Part(Stops[0], i);
            var keys = new Key[same ? 1 : Stops.Length];
            for (int k = 0; k < keys.Length; k++) keys[k] = new Key(Stops[k].T, Part(Stops[k], i));
            made[i] = new Track { Bone = 0, Ch = Ch.PX, Keys = keys };
        }
        return made;
    }

    /// <summary>How far the hand has gone to its place at <paramref name="t"/>.</summary>
    public float Weight(float t, bool loop) => loop ? 1 : MathF.Min(Mixer<int>.Smooth(t / MathF.Max(1e-3f, In)), Mixer<int>.Smooth((1 - t) / MathF.Max(1e-3f, 1 - Out)));

    public HandAim At(float t, bool loop, float weight, bool held)
    {
        var c = _curves ??= Curves();
        Vector3 Three(int i) => new(c[i].Sample(t, loop), c[i + 1].Sample(t, loop), c[i + 2].Sample(t, loop));
        // (The shape of the stop last passed.)
        float u = loop ? t - MathF.Floor(t) : t;
        var shape = Stops[loop ? ^1 : 0].Hold.Shape;
        foreach (var s in Stops) if (s.T <= u) shape = s.Hold.Shape;
        return new HandAim
        {
            W = Weight(t, held) * weight, Side = Side, Space = Space, Shape = shape,
            At = Three(0), Fingers = Vector3.Normalize(Three(3)), Palm = Vector3.Normalize(Three(6)), Elbow = Three(9),
        };
    }
}
