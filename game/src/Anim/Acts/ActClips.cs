using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>
/// The clips of what people do (<c>Acts</c> in the core says when): loops for the doing, one-shots for what comes over it.
/// The body is drawn as in <see cref="Clips"/>; the hands by the places they go (<see cref="HandTrack"/>), so a spoon is in the
/// pan and a palm on the page on every build. L is the left hand, R the right; x is out to that hand's own side.
/// Work at a top is drawn about 0.36 m ahead of the body's middle, where <see cref="Tools"/> puts the pan, the board and the plate.
/// </summary>
public static partial class ActClips
{
    const int L = 1, R = -1;
    static Vector3 V(float x, float y, float z) => new(x, y, z);
    static Stop S(float t, float x, float y, float z, Hold hold) => new(t, x, y, z, hold);

    /// <summary>A fist round something long: <paramref name="up"/> is the way its thumb end points.</summary>
    static Hold Stick(Vector3 up, Vector3 fingers, Vector3? elbow = null)
    {
        var t = Vector3.Normalize(up);
        var f = Vector3.Normalize(fingers - t * Vector3.Dot(fingers, t));
        return new Hold(f, Vector3.Cross(f, t), elbow ?? V(0.6f, -0.7f, -0.5f), Fist.Grip);
    }

    /// <summary>The stop that puts the end of a thing in the fist at a place: <paramref name="end"/> is that end in the thing's own space, <paramref name="off"/> how far off the palm it is held.</summary>
    static Stop With(float t, Vector3 end, float x, float y, float z, Hold hold, float off = 0)
    {
        var f = Vector3.Normalize(hold.Fingers); var n = Vector3.Normalize(hold.Palm - f * Vector3.Dot(hold.Palm, f));
        var up = Vector3.Cross(n, f);
        var at = V(x, y, z) - (n * (0.027f + off - end.X) + up * end.Y + f * (0.075f + end.Z));
        return new(t, at.X, at.Y, at.Z, hold);
    }

    static Clip Loop(string name, float seconds) => new() { Name = name, Seconds = seconds, Loop = true };
    static Clip Once(string name, float seconds) => new() { Name = name, Seconds = seconds, Upper = true };
    /// <summary>A turn a loop keeps all through.</summary>
    static Clip Set(this Clip c, int bone, Ch ch, float v) => c.Keys(bone, ch, (0, v));
    /// <summary>A turn a one-shot goes to, keeps and comes back from.</summary>
    static Clip To(this Clip c, int bone, Ch ch, float v, float from = 0.3f, float until = 0.7f) => c.Keys(bone, ch, (0, 0), (from, v), (until, v), (1, 0));
    /// <summary>Bent over a top: the spine and chest forward, the face kept to the work.</summary>
    static Clip Bent(this Clip c, float by) => c.Set(Rig.Spine, Ch.RX, by * 0.6f).Set(Rig.Chest, Ch.RX, by * 0.4f).Set(Rig.Neck, Ch.RX, -by * 0.15f);

    // ---- The kitchen -----------------------------------------------------------------------------

    static readonly Hold Spoon = Stick(V(0.12f, 1, -0.25f), V(-0.45f, 0, 0.9f));
    static readonly Hold OnHandle = Hold.Down with { Shape = Fist.Grip };
    static readonly Hold Knife = Stick(V(0, 1, 0.05f), V(-0.12f, -0.05f, 1), V(0.45f, -0.6f, -0.8f));
    static readonly Hold Steady = new(V(-0.55f, -0.45f, 0.7f), V(-0.2f, -0.85f, -0.45f), V(0.8f, -0.5f, -0.3f));

    static Clip Stir() => Loop("stir", 2.4f).Bent(0.2f)
        .Hand(R, Space.Top, S(0, 0.11f, 0.236f, 0.33f, Spoon), S(0.125f, 0.145f, 0.236f, 0.315f, Spoon), S(0.25f, 0.16f, 0.236f, 0.28f, Spoon), S(0.375f, 0.145f, 0.236f, 0.245f, Spoon),
            S(0.5f, 0.11f, 0.236f, 0.23f, Spoon), S(0.625f, 0.075f, 0.236f, 0.245f, Spoon), S(0.75f, 0.06f, 0.236f, 0.28f, Spoon), S(0.875f, 0.075f, 0.236f, 0.315f, Spoon))
        .Hand(L, Space.Top, S(0, 0.2f, 0.145f, 0.3f, OnHandle), S(0.5f, 0.203f, 0.145f, 0.303f, OnHandle))
        .Keys(Rig.Chest, Ch.RY, (0, 0.02f), (0.25f, 0.05f), (0.5f, 0.02f), (0.75f, -0.01f))
        .Keys(Rig.Head, Ch.RZ, (0, 0.02f), (0.5f, 0.05f));

    static Clip Chop(string name, float seconds, float high, float bent)
    {
        // (Down on the board, up, and a little along the carrot each time; then back.)
        const float low = 0.066f;
        return Loop(name, seconds).Bent(bent)
            .Hand(R, Space.Top, S(0, 0.16f, low + high, 0.15f, Knife), S(0.12f, 0.16f, low, 0.18f, Knife), S(0.25f, 0.155f, low + high, 0.15f, Knife), S(0.37f, 0.15f, low, 0.18f, Knife),
                S(0.5f, 0.145f, low + high, 0.15f, Knife), S(0.62f, 0.14f, low, 0.18f, Knife), S(0.75f, 0.145f, low + high * 0.9f, 0.155f, Knife), S(0.88f, 0.155f, low + high * 0.95f, 0.15f, Knife))
            .Hand(L, Space.Top, S(0, 0.055f, 0.115f, 0.255f, Steady), S(0.62f, 0.07f, 0.115f, 0.255f, Steady), S(0.85f, 0.06f, 0.12f, 0.255f, Steady))
            .Keys(Rig.Chest, Ch.RX, (0, 0), (0.12f, high * 0.2f), (0.25f, 0), (0.37f, high * 0.2f), (0.5f, 0), (0.62f, high * 0.2f), (0.75f, 0));
    }

    static Clip TurnOver() => Loop("turn over", 3).Bent(0.16f)
        .Hand(R, Space.Top, S(0, 0.04f, 0.2f, 0.2f, Knife), S(0.2f, 0.02f, 0.12f, 0.27f, Knife), S(0.35f, 0.02f, 0.2f, 0.25f, Stick(V(-0.7f, 0.7f, 0), V(-0.12f, -0.05f, 1))), S(0.5f, 0.02f, 0.13f, 0.26f, Stick(V(-0.9f, 0.3f, 0), V(-0.12f, -0.05f, 1))), S(0.7f, 0.08f, 0.2f, 0.2f, Knife))
        .Hand(L, Space.Chest, S(0, 0.09f, -0.29f, 0.17f, Hold.Across));

    static readonly Hold Bowl = Hold.Up with { Fingers = V(-0.55f, 0.05f, 0.83f) };
    static Clip Nibble() => Loop("nibble", 4)
        .Hand(L, Space.Chest, S(0, -0.02f, -0.2f, 0.25f, Bowl), S(0.5f, -0.02f, -0.19f, 0.255f, Bowl))
        .Hand(R, Space.Other, S(0, 0.16f, 0.09f, 0.02f, Steady), S(0.3f, 0.15f, 0.06f, 0.035f, Steady), S(0.6f, 0.16f, 0.085f, 0.03f, Steady))
        .Set(Rig.Neck, Ch.RX, 0.08f).Keys(Rig.Head, Ch.RX, (0, 0.12f), (0.5f, 0.06f));

    static readonly Hold ForkDown = Stick(V(0.1f, 0.75f, -0.5f), V(-0.4f, -0.1f, 0.8f));
    static Clip PickAtPlate() => Loop("pick at plate", 3.2f)
        .Hand(L, Space.Chest, S(0, -0.02f, -0.2f, 0.25f, Bowl), S(0.5f, -0.02f, -0.195f, 0.25f, Bowl))
        .Hand(R, Space.Other, S(0, 0.17f, 0.17f, 0, ForkDown), S(0.25f, 0.15f, 0.14f, 0.015f, ForkDown), S(0.45f, 0.17f, 0.15f, 0.01f, ForkDown), S(0.7f, 0.155f, 0.135f, 0.02f, ForkDown))
        .Set(Rig.Neck, Ch.RX, 0.08f).Set(Rig.Head, Ch.RX, 0.1f);

    static Clip ForkAndPlate() => Loop("fork and plate", 3).Bent(0.16f)
        .Hand(R, Space.Top, S(0, 0.08f, 0.138f, 0.24f, ForkDown), S(0.2f, 0.055f, 0.103f, 0.255f, ForkDown), S(0.4f, 0.075f, 0.128f, 0.235f, ForkDown), S(0.6f, 0.045f, 0.103f, 0.25f, ForkDown), S(0.8f, 0.07f, 0.108f, 0.23f, ForkDown))
        .Hand(L, Space.Top, S(0, 0.2f, 0.045f, 0.22f, Hold.Flat))
        .Keys(Rig.Head, Ch.RX, (0, 0.16f), (0.5f, 0.12f));

    // ---- Washing ---------------------------------------------------------------------------------

    static readonly Hold Rub = new(V(-0.4f, -0.25f, 0.88f), V(-0.88f, -0.3f, -0.36f), V(0.7f, -0.6f, -0.3f), Fist.Flat);
    static Clip RubHands() => Loop("rub hands", 1.3f).Bent(0.26f)
        .Hand(L, Space.Top, S(0, 0.055f, 0.14f, 0.24f, Rub), S(0.5f, 0.05f, 0.155f, 0.275f, Rub))
        .Hand(R, Space.Top, S(0, 0.05f, 0.155f, 0.275f, Rub), S(0.5f, 0.055f, 0.14f, 0.24f, Rub))
        .Set(Rig.Head, Ch.RX, 0.08f);

    static readonly Hold ToMouth = Stick(V(0.35f, 0.75f, 0.5f), V(-0.8f, 0.42f, -0.42f), V(0.8f, -0.6f, 0.1f));
    static Clip BrushTeeth() => Loop("brush teeth", 0.9f)
        .Set(Rig.Spine, Ch.RX, 0.12f).Set(Rig.Head, Ch.RX, -0.02f)
        .Hand(R, Space.Lips, S(0, 0.165f, -0.109f, 0.101f, ToMouth), S(0.25f, 0.145f, -0.102f, 0.096f, ToMouth), S(0.5f, 0.165f, -0.099f, 0.101f, ToMouth), S(0.75f, 0.145f, -0.109f, 0.096f, ToMouth))
        .Hand(L, Space.Top, S(0, 0.17f, 0.12f, 0.2f, Hold.Flat))
        .Keys(Rig.Head, Ch.RZ, (0, 0.03f), (0.5f, 0.045f));

    static readonly Hold OnHair = new(V(-0.5f, 0.75f, -0.4f), V(-0.8f, -0.5f, -0.1f), V(1, -0.1f, 0.35f));
    static Clip WashHair() => Loop("wash hair", 1.6f)
        .Set(Rig.Head, Ch.RX, 0.08f).Set(Rig.Neck, Ch.RX, 0.06f)
        .Hand(L, Space.Lips, S(0, 0.155f, 0.1f, -0.03f, OnHair), S(0.25f, 0.15f, 0.125f, -0.055f, OnHair), S(0.5f, 0.15f, 0.12f, -0.08f, OnHair), S(0.75f, 0.155f, 0.095f, -0.055f, OnHair))
        .Hand(R, Space.Lips, S(0, 0.15f, 0.12f, -0.08f, OnHair), S(0.25f, 0.155f, 0.095f, -0.055f, OnHair), S(0.5f, 0.155f, 0.1f, -0.03f, OnHair), S(0.75f, 0.15f, 0.125f, -0.055f, OnHair));

    static readonly Hold Along = Hold.Across with { Palm = V(-0.1f, -0.8f, -0.5f), Shape = Fist.Grip };
    static Clip ScrubArms(string name) => Loop(name, 2)
        .Hand(L, Space.Chest, S(0, -0.12f, -0.17f, 0.27f, Hold.Across), S(0.5f, -0.12f, -0.16f, 0.27f, Hold.Across))
        .Hand(R, Space.Other, S(0, 0.01f, 0.05f, 0.03f, Along), S(0.5f, -0.11f, 0.045f, 0.01f, Along))
        .Set(Rig.Head, Ch.RX, 0.14f).Keys(Rig.Head, Ch.RY, (0, 0), (0.5f, 0.12f));

    // ---- About the house -------------------------------------------------------------------------

    static Clip Load() => Loop("load", 3.4f)
        .Keys(Rig.Spine, Ch.RX, (0, 0.12f), (0.45f, 0.36f), (0.6f, 0.36f)).Keys(Rig.Chest, Ch.RX, (0, 0.05f), (0.5f, 0.18f))
        .Hand(L, Space.Top, S(0, 0.11f, 0.15f, 0.2f, Steady), S(0.5f, 0.09f, 0.03f, 0.32f, Steady), S(0.7f, 0.12f, 0.06f, 0.28f, Steady))
        .Hand(R, Space.Top, S(0, 0.11f, 0.15f, 0.2f, Steady), S(0.5f, 0.09f, 0.04f, 0.33f, Steady), S(0.7f, 0.12f, 0.06f, 0.28f, Steady));

    static Clip Fold() => Loop("fold", 3.6f).Bent(0.24f)
        .Hand(L, Space.Top, S(0, 0.2f, 0.09f, 0.27f, Steady), S(0.3f, 0.05f, 0.17f, 0.27f, Steady), S(0.45f, 0.07f, 0.08f, 0.28f, Hold.Flat), S(0.75f, 0.15f, 0.08f, 0.28f, Hold.Flat))
        .Hand(R, Space.Top, S(0, 0.2f, 0.09f, 0.27f, Steady), S(0.45f, 0.18f, 0.08f, 0.28f, Hold.Flat), S(0.6f, 0.05f, 0.16f, 0.27f, Steady), S(0.78f, 0.08f, 0.08f, 0.28f, Hold.Flat));

    static Clip SmoothSheet() => Loop("smooth sheet", 2.8f)
        .Set(Rig.Hips, Ch.PY, -0.13f).Set(Rig.Hips, Ch.PZ, -0.1f).Set(Rig.Hips, Ch.RX, 0.45f)
        .Set(Rig.Spine, Ch.RX, 0.45f).Set(Rig.Chest, Ch.RX, 0.2f).Set(Rig.Neck, Ch.RX, -0.2f).Set(Rig.Head, Ch.RX, -0.15f)
        .Hand(L, Space.Top, S(0, 0.08f, 0.09f, 0.49f, Hold.Flat), S(0.5f, 0.3f, 0.09f, 0.46f, Hold.Flat))
        .Hand(R, Space.Top, S(0, 0.08f, 0.09f, 0.49f, Hold.Flat), S(0.5f, 0.3f, 0.09f, 0.46f, Hold.Flat));

    static Clip ShakeCloth() => Loop("shake cloth", 1.2f)
        .Hand(L, Space.Chest, S(0, 0.05f, -0.06f, 0.36f, OnHandle), S(0.4f, 0.05f, -0.24f, 0.34f, OnHandle))
        .Hand(R, Space.Chest, S(0, 0.05f, -0.06f, 0.36f, OnHandle), S(0.4f, 0.05f, -0.24f, 0.34f, OnHandle))
        .Keys(Rig.Spine, Ch.RX, (0, -0.04f), (0.45f, 0.1f));

    // The broom goes from the upper (right) hand down to the floor ahead, and is drawn across the feet.
    static readonly Hold BroomIn = Stick(V(-0.1f, 0.9f, -0.32f), V(-0.8f, -0.05f, 0.6f)), BroomOut = Stick(V(0.28f, 0.9f, -0.32f), V(-0.8f, 0.2f, 0.6f));
    static readonly Hold LowerIn = Stick(V(0.1f, 0.9f, -0.32f), V(-0.7f, -0.05f, 0.7f)), LowerOut = Stick(V(-0.28f, 0.9f, -0.32f), V(-0.7f, -0.25f, 0.7f));
    static Clip Sweep() => Loop("sweep", 2.1f).Bent(0.2f)
        .Keys(Rig.Chest, Ch.RY, (0, 0.12f), (0.45f, -0.14f))
        .Set(Rig.Hips, Ch.PY, -0.016f).Keys(Rig.Hips, Ch.PX, (0, 0.016f), (0.45f, -0.018f))
        .Hand(R, Space.Chest, S(0, -0.02f, -0.12f, 0.25f, BroomIn), S(0.45f, 0.03f, -0.13f, 0.24f, BroomOut))
        .Hand(L, Space.Other, S(0, 0.073f, -0.2f, 0.064f, LowerIn), S(0.45f, 0.172f, -0.2f, 0.06f, LowerOut))
        .Set(Rig.Head, Ch.RX, 0.14f);

    static readonly Hold CanLevel = Stick(V(0, 1, 0.1f), V(-0.2f, 0, 1)), CanTipped = Stick(V(0, 0.75f, 0.68f), V(-0.2f, -0.65f, 0.75f), V(1, -0.1f, -0.5f));
    static Clip Pour() => Loop("pour", 4.6f)
        .Set(Rig.Spine, Ch.RX, 0.1f).Set(Rig.Head, Ch.RX, 0.12f)
        .Hand(R, Space.Chest, S(0, -0.02f, -0.12f, 0.27f, CanLevel), S(0.2f, -0.05f, -0.06f, 0.3f, CanTipped), S(0.5f, 0.01f, -0.055f, 0.3f, CanTipped), S(0.75f, -0.05f, -0.06f, 0.3f, CanTipped), S(0.9f, -0.02f, -0.12f, 0.27f, CanLevel))
        .Hand(L, Space.Chest, S(0, 0.05f, -0.36f, 0.12f, Hold.Across with { Fingers = V(-0.7f, -0.5f, 0.4f) }))
        .Keys(Rig.Chest, Ch.RY, (0, 0), (0.5f, 0.05f));

    static Clip HoldSwitch() => Loop("hold switch", 3)
        .Hand(R, Space.Chest, S(0, -0.02f, -0.06f, 0.36f, Steady), S(0.5f, -0.02f, -0.07f, 0.37f, Steady));

    static readonly Hold Chin = new(V(-0.5f, 0.84f, -0.1f), V(-0.4f, -0.2f, -0.9f), V(0.35f, -1, 0.3f), Fist.Grip);
    static readonly Hold Under = Hold.Across with { Elbow = V(0.7f, -0.8f, -0.1f) };
    static Clip HandOnChin() => Loop("hand on chin", 5)
        .Hand(L, Space.Chest, S(0, -0.13f, -0.25f, 0.2f, Under))
        .Hand(R, Space.Lips, S(0, 0.05f, -0.13f, 0.055f, Chin), S(0.5f, 0.045f, -0.125f, 0.057f, Chin))
        .Keys(Rig.Head, Ch.RZ, (0, 0.05f), (0.5f, 0.1f)).Set(Rig.Head, Ch.RX, 0.03f);

    static Clip Rock() => Loop("rock", 3.2f)
        .Keys(Rig.Hips, Ch.PX, (0, 0.035f), (0.5f, -0.035f)).Keys(Rig.Hips, Ch.RZ, (0, 0.03f), (0.5f, -0.03f)).Keys(Rig.Chest, Ch.RY, (0, 0.1f), (0.5f, -0.1f))
        .Set(Rig.Neck, Ch.RX, 0.12f).Set(Rig.Head, Ch.RX, 0.14f).Keys(Rig.Head, Ch.RZ, (0, 0.08f), (0.5f, 0.04f));

    // ---- Sitting about ---------------------------------------------------------------------------

    static readonly Hold OnKnee = new(V(-0.25f, -0.35f, 0.9f), V(-0.1f, -0.93f, -0.36f), V(0.9f, -0.2f, -0.4f), Fist.Relaxed);
    static Clip WaitSeated() => Loop("wait seated", 6)
        .Set(Rig.Spine, Ch.RX, 0.3f).Set(Rig.Chest, Ch.RX, 0.12f).Set(Rig.Neck, Ch.RX, -0.1f)
        .Hand(L, Space.Knee, S(0, -0.03f, 0.1f, -0.09f, OnKnee)).Hand(R, Space.Knee, S(0, -0.03f, 0.1f, -0.09f, OnKnee))
        .Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.4f, -0.06f));

    static Clip RestSeated() => Loop("rest seated", 8).Keys(Rig.Spine, Ch.RX, (0, 0), (0.5f, 0.02f)).Keys(Rig.Chest, Ch.RY, (0, 0.02f), (0.5f, -0.02f));

    /// <summary>At a car's wheel, whose middle is the top they work at: a hand at either side of it, and a little to and fro.</summary>
    static Clip HoldWheel() => Loop("hold wheel", 5)
        .Hand(L, Space.Top, S(0, 0.115f, 0.025f, 0.165f, Hold.Upright), S(0.3f, 0.113f, 0.045f, 0.16f, Hold.Upright), S(0.65f, 0.115f, 0.01f, 0.168f, Hold.Upright))
        .Hand(R, Space.Top, S(0, 0.115f, 0.025f, 0.165f, Hold.Upright), S(0.3f, 0.115f, 0.005f, 0.168f, Hold.Upright), S(0.65f, 0.113f, 0.04f, 0.16f, Hold.Upright))
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.3f, 0.06f), (0.65f, -0.05f));

    static Clip LeanBack() => Loop("lean back", 9)
        .Keys(Rig.Spine, Ch.RX, (0, -0.2f), (0.5f, -0.18f)).Set(Rig.Chest, Ch.RX, -0.06f).Set(Rig.Neck, Ch.RX, 0.1f)
        .Hand(L, Space.Chest, S(0, 0.17f, -0.32f, 0.12f, Hold.Flat), S(0.5f, 0.17f, -0.315f, 0.13f, Hold.Flat))
        .Hand(R, Space.Chest, S(0, -0.1f, -0.33f, 0.17f, Hold.Across), S(0.5f, -0.1f, -0.325f, 0.17f, Hold.Across));

    static Clip Soak() => Loop("soak", 9)
        .Keys(Rig.Spine, Ch.RX, (0, -0.24f), (0.5f, -0.21f)).Set(Rig.Neck, Ch.RX, -0.05f).Keys(Rig.Head, Ch.RX, (0, -0.1f), (0.5f, -0.05f))
        .Hand(L, Space.Chest, S(0, 0.2f, -0.24f, 0.17f, Hold.Flat), S(0.5f, 0.2f, -0.235f, 0.175f, Hold.Flat))
        .Hand(R, Space.Chest, S(0, 0.2f, -0.24f, 0.17f, Hold.Flat), S(0.5f, 0.2f, -0.235f, 0.175f, Hold.Flat));

    static Clip LeanClose() => Loop("lean close", 7)
        .Keys(Rig.Spine, Ch.RZ, (0, -0.1f), (0.5f, -0.08f)).Set(Rig.Head, Ch.RZ, -0.16f).Set(Rig.Spine, Ch.RX, -0.08f)
        .Hand(L, Space.Chest, S(0, -0.1f, -0.29f, 0.19f, Hold.Across), S(0.5f, -0.1f, -0.285f, 0.195f, Hold.Across));

    static Clip ChinOnHand() => Loop("chin on hand", 8)
        .Set(Rig.Spine, Ch.RX, 0.42f).Set(Rig.Chest, Ch.RX, 0.2f).Set(Rig.Neck, Ch.RX, -0.12f).Set(Rig.Head, Ch.RZ, -0.1f)
        .Hand(L, Space.Knee, S(0, -0.12f, 0.1f, -0.1f, Hold.Across with { Palm = V(-0.1f, -0.95f, -0.2f) }))
        .Hand(R, Space.Lips, S(0, 0.055f, -0.125f, 0.05f, Chin), S(0.5f, 0.055f, -0.122f, 0.05f, Chin))
        .Keys(Rig.Head, Ch.RX, (0, 0.02f), (0.5f, 0.06f));

    static readonly Hold OverEyes = new(V(-0.3f, 0.95f, -0.1f), V(-0.25f, -0.1f, -0.95f), V(0.6f, -1, 0.2f), Fist.Flat);
    static Clip Weep() => Loop("weep", 2.2f)
        .Set(Rig.Spine, Ch.RX, 0.32f).Set(Rig.Neck, Ch.RX, 0.18f).Set(Rig.Head, Ch.RX, 0.2f)
        .Keys(Rig.Chest, Ch.RX, (0, 0.14f), (0.12f, 0.18f), (0.24f, 0.13f), (0.36f, 0.18f), (0.48f, 0.13f), (0.6f, 0.17f), (0.8f, 0.1f))
        .Hand(L, Space.Lips, S(0, 0.055f, -0.07f, 0.065f, OverEyes)).Hand(R, Space.Lips, S(0, 0.055f, -0.07f, 0.065f, OverEyes));

    // ---- The desk and the shelf ------------------------------------------------------------------

    static readonly Hold Keys = Hold.Down with { Fingers = V(-0.3f, -0.3f, 0.9f), Palm = V(-0.05f, -0.95f, -0.3f) };
    static Clip Type() => Loop("type", 1.7f).Bent(0.16f)
        .Hand(L, Space.Top, S(0, 0.1f, 0.075f, 0.27f, Keys), S(0.12f, 0.105f, 0.085f, 0.272f, Keys), S(0.25f, 0.095f, 0.074f, 0.275f, Keys), S(0.4f, 0.1f, 0.086f, 0.268f, Keys), S(0.55f, 0.11f, 0.075f, 0.275f, Keys), S(0.8f, 0.1f, 0.086f, 0.27f, Keys))
        .Hand(R, Space.Top, S(0.05f, 0.1f, 0.086f, 0.27f, Keys), S(0.18f, 0.095f, 0.074f, 0.275f, Keys), S(0.33f, 0.105f, 0.086f, 0.27f, Keys), S(0.47f, 0.11f, 0.075f, 0.275f, Keys), S(0.65f, 0.1f, 0.086f, 0.268f, Keys), S(0.88f, 0.095f, 0.075f, 0.272f, Keys))
        .Keys(Rig.Head, Ch.RX, (0, 0.06f), (0.5f, 0.1f));

    static Clip Mouse() => Loop("mouse", 3.4f).Bent(0.12f)
        .Hand(R, Space.Top, S(0, 0.2f, 0.06f, 0.27f, Keys), S(0.2f, 0.17f, 0.06f, 0.295f, Keys), S(0.45f, 0.21f, 0.06f, 0.29f, Keys), S(0.7f, 0.23f, 0.06f, 0.265f, Keys))
        .Hand(L, Space.Top, S(0, 0.09f, 0.075f, 0.27f, Keys))
        .Keys(Rig.Head, Ch.RY, (0, 0), (0.4f, -0.06f), (0.7f, 0.05f));

    static readonly Hold Pen = Stick(V(0.25f, 0.9f, 0.15f), V(-0.6f, -0.1f, 0.75f));
    static Clip Write(string name, float bent) => Loop(name, 3.2f).Bent(bent)
        .Hand(R, Space.Top, S(0, 0.03f, 0.07f, 0.27f, Pen), S(0.12f, 0.045f, 0.065f, 0.265f, Pen), S(0.24f, 0.055f, 0.071f, 0.273f, Pen), S(0.36f, 0.07f, 0.065f, 0.265f, Pen), S(0.48f, 0.08f, 0.071f, 0.273f, Pen), S(0.6f, 0.095f, 0.065f, 0.265f, Pen), S(0.72f, 0.105f, 0.075f, 0.27f, Pen), S(0.88f, 0.05f, 0.085f, 0.26f, Pen))
        .Hand(L, Space.Top, S(0, 0.13f, 0.05f, 0.27f, Hold.Flat))
        .Set(Rig.Head, Ch.RX, 0.12f).Keys(Rig.Head, Ch.RY, (0, 0.03f), (0.7f, -0.04f));

    static Clip PoreOver() => Loop("pore over", 5).Bent(0.34f)
        .Hand(R, Space.Top, S(0, -0.02f, 0.05f, 0.26f, Hold.Flat), S(0.4f, 0.09f, 0.05f, 0.26f, Hold.Flat), S(0.5f, 0.0f, 0.055f, 0.235f, Hold.Flat), S(0.9f, 0.09f, 0.05f, 0.235f, Hold.Flat))
        .Hand(L, Space.Lips, S(0, 0.06f, -0.125f, 0.045f, Chin))
        .Set(Rig.Head, Ch.RX, 0.1f).Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.4f, -0.06f), (0.5f, 0.04f), (0.9f, -0.05f));

    static readonly Hold Page = new(V(-0.75f, 0.05f, 0.65f), V(-0.35f, 0.8f, -0.45f), V(0.5f, -0.8f, -0.4f));
    static Clip Read() => Loop("read", 6)
        .Hand(L, Space.Chest, S(0, -0.02f, -0.25f, 0.23f, Hold.Up), S(0.5f, -0.02f, -0.245f, 0.23f, Hold.Up))
        .Hand(R, Space.Other, S(0, 0.2f, 0.0f, 0.03f, Page))
        .Set(Rig.Neck, Ch.RX, 0.2f).Keys(Rig.Head, Ch.RX, (0, 0.24f), (0.45f, 0.29f), (0.9f, 0.25f))
        .Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.2f, -0.05f), (0.25f, 0.05f), (0.45f, -0.05f), (0.5f, 0.05f), (0.7f, -0.05f), (0.75f, 0.05f), (0.95f, -0.05f));

    static readonly Hold Spine = new(V(-0.2f, 0.55f, 0.8f), V(-0.3f, -0.8f, 0.5f), V(0.8f, -0.6f, -0.2f));
    static Clip Browse() => Loop("browse", 5.5f)
        .Hand(R, Space.Chest, S(0, -0.12f, -0.02f, 0.36f, Spine), S(0.35f, 0.08f, 0, 0.35f, Spine), S(0.55f, 0.1f, -0.1f, 0.35f, Spine), S(0.85f, -0.08f, -0.11f, 0.36f, Spine))
        .Keys(Rig.Head, Ch.RY, (0, 0.12f), (0.4f, -0.15f), (0.55f, -0.17f), (0.85f, 0.1f)).Keys(Rig.Head, Ch.RZ, (0, 0.1f), (0.5f, 0.14f))
        .Set(Rig.Spine, Ch.RX, 0.05f);

    // ---- Screens, sound, the telephone -----------------------------------------------------------

    static Clip WatchScreen() => Loop("watch screen", 9)
        .Keys(Rig.Spine, Ch.RX, (0, -0.1f), (0.5f, -0.06f)).Set(Rig.Neck, Ch.RX, 0.05f)
        .Hand(L, Space.Chest, S(0, -0.1f, -0.31f, 0.2f, Hold.Across), S(0.5f, -0.1f, -0.305f, 0.2f, Hold.Across))
        .Keys(Rig.Head, Ch.RZ, (0, 0.03f), (0.5f, -0.04f));

    static readonly Hold Ear = Stick(V(-0.05f, 0.95f, -0.3f), V(-0.35f, 0.25f, -0.9f), V(0.9f, -0.7f, 0.2f));
    static Clip PhoneToEar() => Loop("phone to ear", 5)
        .Hand(R, Space.Lips, S(0, 0.155f, 0.0f, 0.02f, Ear), S(0.5f, 0.155f, 0.002f, 0.018f, Ear))
        .Hand(L, Space.Chest, S(0, -0.12f, -0.25f, 0.2f, Under))
        .Keys(Rig.Head, Ch.RZ, (0, 0.06f), (0.5f, 0.1f)).Keys(Rig.Hips, Ch.PX, (0, 0), (0.5f, 0.02f)).Keys(Rig.Chest, Ch.RY, (0, 0.04f), (0.5f, -0.06f));

    static readonly Hold Loose = new(V(-0.35f, 0.45f, 0.82f), V(-0.85f, -0.4f, -0.1f), V(0.6f, -0.8f, -0.4f));
    static Clip Groove() => Loop("groove", 2)
        .Keys(Rig.Hips, Ch.PX, (0, 0.035f), (0.5f, -0.035f)).Keys(Rig.Hips, Ch.PY, (0, -0.015f), (0.25f, -0.035f), (0.5f, -0.015f), (0.75f, -0.035f))
        .Keys(Rig.Hips, Ch.RZ, (0, 0.05f), (0.5f, -0.05f)).Keys(Rig.Spine, Ch.RZ, (0, -0.08f), (0.5f, 0.08f))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.25f, 0.1f), (0.5f, 0), (0.75f, 0.1f)).Keys(Rig.Head, Ch.RZ, (0, 0.07f), (0.5f, -0.07f))
        .Hand(L, Space.Chest, S(0, 0.03f, -0.17f, 0.24f, Loose), S(0.5f, 0.02f, -0.24f, 0.2f, Loose))
        .Hand(R, Space.Chest, S(0, 0.02f, -0.24f, 0.2f, Loose), S(0.5f, 0.03f, -0.17f, 0.24f, Loose));

    /// <summary>Side to side, a foot picked up and set down on each beat, the arms swinging across.</summary>
    static Clip DanceStep() => Loop("dance step", 2)
        .Keys(Rig.Hips, Ch.PX, (0, 0.07f), (0.5f, -0.07f)).Keys(Rig.Hips, Ch.PY, (0, -0.03f), (0.25f, -0.07f), (0.5f, -0.03f), (0.75f, -0.07f))
        .Keys(Rig.Hips, Ch.RY, (0, 0.16f), (0.5f, -0.16f)).Keys(Rig.Chest, Ch.RY, (0, -0.22f), (0.5f, 0.22f)).Keys(Rig.Spine, Ch.RZ, (0, -0.09f), (0.5f, 0.09f))
        .Keys(Rig.FootR, Ch.PY, (0, 0.09f), (0.17f, 0), (0.83f, 0)).Keys(Rig.FootL, Ch.PY, (0.33f, 0), (0.5f, 0.09f), (0.67f, 0))
        .Keys(Rig.FootR, Ch.PX, (0, 0.03f), (0.17f, 0), (0.83f, 0)).Keys(Rig.FootL, Ch.PX, (0.33f, 0), (0.5f, -0.03f), (0.67f, 0))
        .Keys(Rig.FootR, Ch.RX, (0, 0.35f), (0.17f, 0), (0.83f, 0)).Keys(Rig.FootL, Ch.RX, (0.33f, 0), (0.5f, 0.35f), (0.67f, 0))
        .Hand(L, Space.Chest, S(0, 0.17f, -0.08f, 0.22f, Loose), S(0.5f, -0.06f, -0.2f, 0.27f, Loose))
        .Hand(R, Space.Chest, S(0, -0.06f, -0.2f, 0.27f, Loose), S(0.5f, 0.17f, -0.08f, 0.22f, Loose))
        .Keys(Rig.Head, Ch.RZ, (0, 0.08f), (0.5f, -0.08f));

    static readonly Hold High = new(V(0.05f, 0.95f, 0.2f), V(-0.4f, -0.1f, 0.9f), V(1, -0.2f, 0.1f), Fist.Open);
    static Clip DanceSwing() => Loop("dance swing", 2)
        .Keys(Rig.Hips, Ch.PX, (0, 0.05f), (0.5f, -0.05f)).Keys(Rig.Hips, Ch.PY, (0, -0.02f), (0.25f, -0.06f), (0.5f, -0.02f), (0.75f, -0.06f))
        .Keys(Rig.Hips, Ch.RZ, (0, 0.07f), (0.5f, -0.07f)).Keys(Rig.Spine, Ch.RZ, (0, -0.12f), (0.5f, 0.12f))
        .Keys(Rig.FootR, Ch.RX, (0, 0.3f), (0.2f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.RX, (0.3f, 0), (0.5f, 0.3f), (0.7f, 0))
        .Keys(Rig.FootR, Ch.PY, (0, 0.035f), (0.2f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.PY, (0.3f, 0), (0.5f, 0.035f), (0.7f, 0))
        .Hand(L, Space.Chest, S(0, 0.16f, 0.24f, 0.12f, High), S(0.5f, 0.02f, 0.27f, 0.17f, High))
        .Hand(R, Space.Chest, S(0, 0.02f, 0.27f, 0.17f, High), S(0.5f, 0.16f, 0.24f, 0.12f, High))
        .Keys(Rig.Head, Ch.RZ, (0, 0.06f), (0.5f, -0.06f)).Set(Rig.Head, Ch.RX, -0.06f);

    static readonly Hold Fret = new(V(-0.5f, 0.35f, 0.8f), V(-0.75f, 0.3f, -0.55f), V(0.8f, -0.8f, -0.2f), Fist.Grip);
    static readonly Hold Strings = new(V(-0.95f, -0.25f, 0.1f), V(0.05f, -0.2f, -0.97f), V(1, -0.5f, 0.1f));
    static Clip Strum() => Loop("strum", 1.2f)
        .Hand(L, Space.Chest, S(0, 0.19f, -0.13f, 0.2f, Fret), S(0.5f, 0.17f, -0.135f, 0.205f, Fret))
        .Hand(R, Space.Chest, S(0, -0.02f, -0.21f, 0.24f, Strings), S(0.3f, 0, -0.31f, 0.235f, Strings), S(0.65f, -0.02f, -0.22f, 0.245f, Strings))
        .Set(Rig.Neck, Ch.RX, 0.08f).Keys(Rig.Head, Ch.RX, (0, 0.08f), (0.5f, 0.14f)).Set(Rig.Head, Ch.RY, 0.2f);

    static readonly Hold Ahead = Hold.Down with { Fingers = V(-0.1f, 0, 1), Shape = Fist.Flat };
    static Clip Squat() => Loop("squat", 2.6f)
        .Keys(Rig.Hips, Ch.PY, (0, 0), (0.42f, -0.24f), (0.52f, -0.24f), (0.9f, 0)).Keys(Rig.Hips, Ch.PZ, (0, 0), (0.45f, -0.12f), (0.9f, 0))
        .Keys(Rig.Hips, Ch.RX, (0, 0), (0.45f, 0.25f), (0.9f, 0)).Keys(Rig.Spine, Ch.RX, (0, 0), (0.45f, 0.2f), (0.9f, 0)).Keys(Rig.Head, Ch.RX, (0, 0), (0.45f, -0.3f), (0.9f, 0))
        .Hand(L, Space.Chest, S(0, 0, -0.36f, 0.12f, Ahead), S(0.45f, -0.02f, 0, 0.42f, Ahead), S(0.9f, 0, -0.36f, 0.12f, Ahead))
        .Hand(R, Space.Chest, S(0, 0, -0.36f, 0.12f, Ahead), S(0.45f, -0.02f, 0, 0.42f, Ahead), S(0.9f, 0, -0.36f, 0.12f, Ahead));

    static readonly Hold Side = new(V(0.98f, 0.1f, 0.15f), V(0, -0.98f, 0.1f), V(0.2f, -0.8f, -0.6f), Fist.Flat);
    static Clip ArmRaises() => Loop("arm raises", 2.4f)
        .Hand(L, Space.Chest, S(0, 0.2f, -0.33f, 0.1f, Side with { Fingers = V(0.4f, -0.9f, 0.15f), Palm = V(-0.9f, -0.4f, 0) }), S(0.45f, 0.42f, 0.06f, 0.04f, Side))
        .Hand(R, Space.Chest, S(0, 0.2f, -0.33f, 0.1f, Side with { Fingers = V(0.4f, -0.9f, 0.15f), Palm = V(-0.9f, -0.4f, 0) }), S(0.45f, 0.42f, 0.06f, 0.04f, Side))
        .Keys(Rig.Hips, Ch.PY, (0, -0.02f), (0.45f, 0));

    // ---- At work and in the lane -----------------------------------------------------------------

    static Clip Sort() => Loop("sort", 3.2f).Bent(0.2f)
        .Hand(L, Space.Top, S(0, 0.18f, 0.11f, 0.28f, Steady), S(0.3f, 0.06f, 0.1f, 0.3f, Steady), S(0.55f, 0.1f, 0.17f, 0.25f, Steady), S(0.8f, 0.2f, 0.1f, 0.26f, Steady))
        .Hand(R, Space.Top, S(0, 0.07f, 0.1f, 0.29f, Steady), S(0.25f, 0.12f, 0.17f, 0.25f, Steady), S(0.5f, 0.21f, 0.1f, 0.27f, Steady), S(0.8f, 0.1f, 0.11f, 0.3f, Steady))
        .Keys(Rig.Chest, Ch.RY, (0, 0.05f), (0.5f, -0.07f)).Keys(Rig.Head, Ch.RY, (0, 0.06f), (0.5f, -0.08f));

    static Clip WarmHands() => Loop("warm hands", 3)
        .Hand(L, Space.Chest, S(0, -0.03f, -0.16f, 0.33f, Hold.Out), S(0.5f, -0.02f, -0.15f, 0.34f, Hold.Out))
        .Hand(R, Space.Chest, S(0, -0.02f, -0.15f, 0.34f, Hold.Out), S(0.5f, -0.03f, -0.16f, 0.33f, Hold.Out))
        .Set(Rig.Spine, Ch.RX, 0.08f);

    static Clip LookOver() => Loop("look over", 6)
        .Set(Rig.Spine, Ch.RX, 0.14f).Keys(Rig.Head, Ch.RY, (0, 0.2f), (0.45f, -0.22f), (0.6f, -0.2f)).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.5f, 0.2f)).Keys(Rig.Chest, Ch.RY, (0, 0.08f), (0.5f, -0.08f))
        .Hand(L, Space.Chest, S(0, -0.12f, -0.27f, 0.19f, Under)).Hand(R, Space.Other, S(0, 0.01f, 0.03f, 0.03f, Along));

    static Clip Clap() => Loop("clap", 0.8f)
        .Hand(L, Space.Chest, S(0, -0.13f, -0.1f, 0.28f, Hold.Together), S(0.5f, -0.03f, -0.1f, 0.27f, Hold.Together))
        .Hand(R, Space.Chest, S(0, -0.13f, -0.09f, 0.28f, Hold.Together), S(0.5f, -0.03f, -0.09f, 0.27f, Hold.Together))
        .Keys(Rig.Head, Ch.RX, (0, 0.03f), (0.5f, -0.02f));

    static readonly Hold Cup = Stick(V(0, 1, 0), V(-0.55f, 0, 0.84f));
    static Clip SipAndStand() => Loop("sip and stand", 6)
        .Hand(R, Space.Chest, S(0, -0.02f, -0.17f, 0.25f, Cup), S(0.5f, -0.02f, -0.165f, 0.25f, Cup))
        .Keys(Rig.Hips, Ch.PX, (0, 0), (0.5f, 0.02f)).Keys(Rig.Head, Ch.RY, (0, 0.06f), (0.5f, -0.06f));

    static readonly Hold Trowel = Stick(V(0.1f, 0.85f, -0.5f), V(-0.3f, -0.4f, 0.85f));
    static Clip Dig() => Loop("dig", 1.9f)
        .Set(Rig.Hips, Ch.PY, -0.5f).Set(Rig.Hips, Ch.PZ, -0.12f).Set(Rig.Hips, Ch.RX, 0.42f)
        .Keys(Rig.Spine, Ch.RX, (0, 0.5f), (0.4f, 0.58f)).Set(Rig.Chest, Ch.RX, 0.32f).Set(Rig.Neck, Ch.RX, -0.3f).Set(Rig.Head, Ch.RX, -0.15f)
        .Hand(R, Space.Top, S(0, 0.1f, 0.38f, 0.5f, Trowel), S(0.35f, 0.08f, 0.285f, 0.54f, Trowel), S(0.6f, 0.08f, 0.305f, 0.48f, Trowel))
        .Hand(L, Space.Top, S(0, 0.15f, 0.34f, 0.46f, Steady), S(0.5f, 0.13f, 0.32f, 0.48f, Steady));

    // ---- How people stand ------------------------------------------------------------------------

    static readonly Hold Fists = Stick(V(0, 0.35f, 1), V(-0.05f, -1, 0.35f), V(0.8f, 0, -0.6f));
    static Clip SquareUp() => Loop("square up", 2.6f)
        .Set(Rig.Spine, Ch.RX, 0.1f).Set(Rig.Neck, Ch.RX, 0.05f).Keys(Rig.Chest, Ch.RX, (0, -0.02f), (0.5f, 0.03f)).Set(Rig.Head, Ch.RX, -0.06f)
        .Hand(L, Space.Chest, S(0, 0.12f, -0.38f, 0.05f, Fists), S(0.5f, 0.125f, -0.37f, 0.055f, Fists))
        .Hand(R, Space.Chest, S(0, 0.12f, -0.38f, 0.05f, Fists), S(0.5f, 0.125f, -0.37f, 0.055f, Fists));

    static Clip ArmsFolded() => Loop("arms folded", 5)
        .Hand(L, Space.Chest, S(0, -0.21f, -0.17f, 0.21f, Under), S(0.5f, -0.21f, -0.165f, 0.215f, Under))
        .Hand(R, Space.Chest, S(0, -0.19f, -0.225f, 0.175f, Under), S(0.5f, -0.19f, -0.22f, 0.18f, Under))
        .Set(Rig.Spine, Ch.RX, -0.05f).Keys(Rig.Head, Ch.RY, (0, 0.1f), (0.5f, 0.05f)).Set(Rig.Head, Ch.RZ, 0.05f);

    static readonly Hold Clasp = new(V(-0.7f, -0.7f, 0.15f), V(-0.2f, 0.05f, -0.97f), V(0.9f, -0.2f, -0.3f));
    static Clip HangHead() => Loop("hang head", 6)
        .Keys(Rig.Neck, Ch.RX, (0, 0.09f), (0.5f, 0.12f)).Set(Rig.Head, Ch.RX, 0.07f).Set(Rig.Spine, Ch.RX, 0.09f).Set(Rig.Chest, Ch.RX, 0.09f)
        .Hand(L, Space.Chest, S(0, -0.09f, -0.37f, 0.15f, Clasp)).Hand(R, Space.Chest, S(0, -0.07f, -0.35f, 0.18f, Clasp));

    static Clip SwayClose() => Loop("sway close", 4.4f)
        .Keys(Rig.Hips, Ch.PX, (0, 0.03f), (0.5f, -0.03f)).Keys(Rig.Hips, Ch.RZ, (0, 0.04f), (0.5f, -0.04f)).Keys(Rig.Chest, Ch.RY, (0, 0.09f), (0.5f, -0.09f))
        .Keys(Rig.Head, Ch.RZ, (0, 0.13f), (0.5f, 0.05f)).Set(Rig.Head, Ch.RX, 0.06f)
        .Hand(L, Space.Chest, S(0, -0.09f, -0.36f, 0.14f, Clasp)).Hand(R, Space.Chest, S(0, -0.07f, -0.34f, 0.17f, Clasp));

    static Clip LeanToThem() => Loop("lean to them", 5).Keys(Rig.Spine, Ch.RX, (0, 0.13f), (0.5f, 0.16f)).Set(Rig.Neck, Ch.RX, 0.06f).Keys(Rig.Head, Ch.RZ, (0, 0.1f), (0.5f, 0.13f));
    static Clip StandEasy() => Loop("stand easy", 8).Keys(Rig.Chest, Ch.RY, (0, 0.03f), (0.5f, -0.03f)).Keys(Rig.Head, Ch.RY, (0, -0.05f), (0.5f, 0.07f));

    /// <summary>Asleep on their feet: the weight on one leg, the arms dead from the shoulders, the head sinking and caught again. (Sorrow is the one bent over its hands.)</summary>
    static Clip Droop() => Loop("droop", 5.5f)
        .Set(Rig.Spine, Ch.RX, -0.03f).Set(Rig.Chest, Ch.RX, 0.13f).Keys(Rig.Neck, Ch.RX, (0, 0.02f), (0.75f, 0.13f), (0.84f, 0)).Keys(Rig.Head, Ch.RX, (0, -0.02f), (0.75f, 0.13f), (0.83f, -0.08f), (0.92f, -0.02f))
        .Keys(Rig.Head, Ch.RZ, (0, 0.06f), (0.75f, 0.17f), (0.84f, 0.03f)).Keys(Rig.Hips, Ch.PX, (0, 0.025f), (0.5f, 0.04f)).Set(Rig.Hips, Ch.PY, -0.02f).Keys(Rig.Hips, Ch.RZ, (0, 0.04f), (0.5f, 0.06f)).Set(Rig.Spine, Ch.RZ, -0.05f)
        .Set(Rig.ArmL, Ch.RX, -0.06f).Set(Rig.ArmR, Ch.RX, -0.16f).Set(Rig.ForeL, Ch.RX, 0.12f).Set(Rig.ForeR, Ch.RX, 0.12f);

    static Clip Bounce() => Loop("bounce", 1.1f)
        .Keys(Rig.Hips, Ch.PY, (0, 0.012f), (0.5f, -0.024f)).Keys(Rig.FootL, Ch.RX, (0, 0.16f), (0.5f, 0)).Keys(Rig.FootR, Ch.RX, (0, 0.16f), (0.5f, 0))
        .Keys(Rig.FootL, Ch.PY, (0, 0.018f), (0.5f, 0)).Keys(Rig.FootR, Ch.PY, (0, 0.018f), (0.5f, 0))
        .Set(Rig.Spine, Ch.RX, -0.04f).Keys(Rig.ArmL, Ch.RX, (0.1f, -0.06f), (0.6f, 0.05f)).Keys(Rig.ArmR, Ch.RX, (0.1f, 0.05f), (0.6f, -0.06f)).Keys(Rig.Head, Ch.RZ, (0, 0.04f), (0.5f, -0.02f));

    // A child with nothing on is never still: from foot to foot along a line only they can see, and off the runway.
    static Clip Hopscotch() => Loop("hopscotch", 1.5f)
        .Keys(Rig.Hips, Ch.PX, (0, 0.05f), (0.5f, -0.05f)).Keys(Rig.Hips, Ch.PY, (0, 0.02f), (0.25f, -0.045f), (0.5f, 0.02f), (0.75f, -0.045f))
        .Keys(Rig.FootR, Ch.PY, (0, 0.20f), (0.2f, 0), (0.3f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.PY, (0.3f, 0), (0.5f, 0.20f), (0.7f, 0), (0.8f, 0))
        .Keys(Rig.FootR, Ch.PZ, (0, -0.06f), (0.2f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.PZ, (0.3f, 0), (0.5f, -0.06f), (0.7f, 0))
        .Keys(Rig.FootR, Ch.RX, (0, 0.5f), (0.2f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.RX, (0.3f, 0), (0.5f, 0.5f), (0.7f, 0))
        .Keys(Rig.Spine, Ch.RZ, (0, -0.10f), (0.5f, 0.10f)).Keys(Rig.Head, Ch.RZ, (0, 0.10f), (0.5f, -0.10f)).Keys(Rig.Head, Ch.RX, (0, -0.04f), (0.25f, 0.08f), (0.5f, -0.04f), (0.75f, 0.08f))
        .Hand(L, Space.Chest, S(0, 0.30f, -0.08f, 0.10f, Loose), S(0.5f, 0.24f, -0.20f, 0.16f, Loose))
        .Hand(R, Space.Chest, S(0, 0.24f, -0.20f, 0.16f, Loose), S(0.5f, 0.30f, -0.08f, 0.10f, Loose));

    static readonly Hold Wing = new(V(0.97f, 0.05f, -0.2f), V(0, -1, 0), V(0.1f, -0.7f, -0.7f), Fist.Flat);
    static Clip Plane() => Loop("aeroplane", 3.6f)
        .Keys(Rig.Hips, Ch.PX, (0, 0.05f), (0.5f, -0.05f)).Keys(Rig.Hips, Ch.PY, (0, -0.05f), (0.25f, -0.01f), (0.5f, -0.05f), (0.75f, -0.01f)).Keys(Rig.Hips, Ch.RY, (0.1f, 0.3f), (0.6f, -0.3f))
        .Keys(Rig.Spine, Ch.RZ, (0, 0.24f), (0.5f, -0.24f)).Set(Rig.Spine, Ch.RX, 0.18f).Set(Rig.Head, Ch.RX, -0.16f).Keys(Rig.Head, Ch.RZ, (0, -0.1f), (0.5f, 0.1f)).Keys(Rig.Head, Ch.RY, (0.1f, 0.2f), (0.6f, -0.2f))
        .Hand(L, Space.Chest, S(0, 0.43f, -0.02f, -0.02f, Wing), S(0.5f, 0.43f, 0.05f, 0.0f, Wing))
        .Hand(R, Space.Chest, S(0, 0.43f, 0.05f, 0.0f, Wing), S(0.5f, 0.43f, -0.02f, -0.02f, Wing));

    static Clip Fidget() => Loop("fidget", 2.6f)
        .Hand(L, Space.Chest, S(0, -0.12f, -0.26f, 0.21f, Hold.Across), S(0.5f, -0.12f, -0.255f, 0.215f, Hold.Across))
        .Hand(R, Space.Other, S(0, 0.03f, 0.035f, 0.035f, Along), S(0.25f, 0.0f, 0.045f, 0.03f, Along), S(0.5f, 0.045f, 0.03f, 0.035f, Along), S(0.75f, 0.01f, 0.045f, 0.03f, Along))
        .Keys(Rig.Hips, Ch.PX, (0, 0.015f), (0.5f, -0.015f)).Keys(Rig.Head, Ch.RY, (0, 0.1f), (0.4f, 0.12f), (0.55f, -0.12f), (0.9f, -0.1f)).Set(Rig.Chest, Ch.RX, 0.06f);

    static Clip Slouch() => Loop("slouch", 7)
        .Set(Rig.Hips, Ch.PZ, 0.03f).Set(Rig.Hips, Ch.RZ, 0.05f).Set(Rig.Spine, Ch.RX, 0.05f).Set(Rig.Chest, Ch.RX, 0.13f).Set(Rig.Neck, Ch.RX, 0.02f)
        .Keys(Rig.Head, Ch.RZ, (0, 0.15f), (0.5f, 0.08f)).Keys(Rig.Head, Ch.RY, (0, 0.1f), (0.5f, -0.14f));

    static Clip Shiver() => Loop("shiver", 1)
        .Hand(L, Space.Chest, S(0, -0.22f, -0.13f, 0.21f, Under), S(0.5f, -0.22f, -0.115f, 0.21f, Under))
        .Hand(R, Space.Chest, S(0, -0.21f, -0.185f, 0.175f, Under), S(0.5f, -0.21f, -0.2f, 0.175f, Under))
        .Set(Rig.Spine, Ch.RX, 0.13f).Set(Rig.Chest, Ch.RX, 0.1f).Set(Rig.Neck, Ch.RX, 0.05f).Set(Rig.Hips, Ch.PY, -0.03f)
        .Keys(Rig.Chest, Ch.RY, (0, 0.022f), (0.125f, -0.022f), (0.25f, 0.022f), (0.375f, -0.022f), (0.5f, 0.022f), (0.625f, -0.022f), (0.75f, 0.022f), (0.875f, -0.022f));

    static Clip Wilt() => Loop("wilt", 5)
        .Keys(Rig.Spine, Ch.RX, (0, 0.12f), (0.5f, 0.17f)).Set(Rig.Chest, Ch.RX, 0.08f).Keys(Rig.Neck, Ch.RX, (0, -0.02f), (0.5f, 0.1f)).Set(Rig.ArmL, Ch.RZ, -0.14f).Set(Rig.ArmR, Ch.RZ, 0.14f).Set(Rig.Hips, Ch.PY, -0.015f);

    static Clip HugArm() => Loop("hug arm", 6)
        .Hand(R, Space.Chest, S(0, -0.27f, -0.24f, 0.16f, Under), S(0.5f, -0.27f, -0.235f, 0.16f, Under))
        .Set(Rig.Head, Ch.RX, 0.1f).Keys(Rig.Head, Ch.RY, (0, 0.12f), (0.5f, 0.05f)).Set(Rig.Chest, Ch.RX, 0.06f);

    static Clip NodOff() => Loop("nod off", 7)
        .Set(Rig.Spine, Ch.RX, 0.14f).Set(Rig.Chest, Ch.RX, 0.1f)
        .Keys(Rig.Neck, Ch.RX, (0, 0.05f), (0.6f, 0.26f), (0.7f, 0.28f), (0.78f, 0.02f)).Keys(Rig.Head, Ch.RX, (0, 0.05f), (0.6f, 0.24f), (0.7f, 0.25f), (0.78f, -0.02f));

    static Clip TapKnees() => Loop("tap knees", 0.9f)
        .Hand(L, Space.Knee, S(0, -0.02f, 0.1f, -0.1f, OnKnee), S(0.5f, -0.02f, 0.13f, -0.105f, OnKnee))
        .Hand(R, Space.Knee, S(0, -0.02f, 0.13f, -0.105f, OnKnee), S(0.5f, -0.02f, 0.1f, -0.1f, OnKnee))
        .Set(Rig.Spine, Ch.RX, 0.1f).Keys(Rig.Head, Ch.RX, (0, 0), (0.5f, 0.05f));
}
