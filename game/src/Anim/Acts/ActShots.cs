using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>The one-shots: what comes over the doing, and what people do when they talk. They begin and end at nothing.</summary>
public static partial class ActClips
{
    static Clip ReachOut() => Once("reach out", 1.5f).To(Rig.Spine, Ch.RX, 0.12f)
        .Reach(R, Space.Chest, 0.4f, 0.62f, S(0, -0.03f, -0.08f, 0.38f, Steady), S(0.5f, -0.03f, -0.06f, 0.42f, Steady));
    static Clip ReachUp() => Once("reach up", 1.9f).To(Rig.Spine, Ch.RX, -0.05f).To(Rig.Head, Ch.RX, -0.2f)
        .Reach(R, Space.Chest, 0.4f, 0.62f, S(0, -0.02f, 0.2f, 0.32f, Spine), S(0.5f, -0.02f, 0.24f, 0.34f, Spine));
    static Clip OpenDoor() => Once("open door", 2).To(Rig.Spine, Ch.RX, 0.08f).Keys(Rig.Chest, Ch.RY, (0, 0), (0.35f, 0.08f), (0.65f, -0.2f), (1, 0))
        .Reach(R, Space.Chest, 0.3f, 0.7f, S(0.2f, -0.06f, -0.08f, 0.39f, Cup), S(0.35f, -0.06f, -0.08f, 0.39f, Cup), S(0.65f, 0.17f, -0.12f, 0.24f, Cup));

    static readonly Hold Feed = Stick(V(0.6f, -0.2f, 0.75f), V(-0.75f, 0.35f, 0.5f), V(0.8f, -0.9f, 0.1f));
    static readonly Vector3 Tines = V(0, -0.14f, 0), Bowlful = V(0, -0.2f, 0), Rim = V(0, 0.046f, 0);
    static Clip Taste() => Once("taste", 2.6f).To(Rig.Head, Ch.RX, 0.06f, 0.35f, 0.5f).Keys(Rig.Head, Ch.RZ, (0, 0), (0.45f, 0), (0.7f, 0.1f), (1, 0)).To(Rig.Spine, Ch.RX, -0.05f)
        .Reach(R, Space.Lips, 0.36f, 0.6f, With(0, Bowlful, 0.01f, -0.03f, 0.05f, Feed), With(0.4f, Bowlful, 0, 0, 0.004f, Feed), With(0.6f, Bowlful, 0.01f, -0.03f, 0.05f, Feed));
    static Clip ForkBite(string name) => Once(name, 2.1f).To(Rig.Head, Ch.RX, 0.08f, 0.35f, 0.55f).To(Rig.Spine, Ch.RX, 0.05f)
        .Reach(R, Space.Lips, 0.38f, 0.56f, With(0, Tines, 0.01f, -0.03f, 0.04f, Feed), With(0.45f, Tines, 0, 0, 0, Feed), With(0.6f, Tines, 0.01f, -0.03f, 0.04f, Feed));

    static readonly Hold Brow = new(V(-0.9f, 0.4f, -0.15f), V(-0.1f, 0.15f, 0.98f), V(0.9f, -0.2f, 0.4f));
    static Clip WipeBrow() => Once("wipe brow", 2.1f).To(Rig.Head, Ch.RX, -0.08f).To(Rig.Neck, Ch.RX, 0.08f)
        .Reach(R, Space.Lips, 0.32f, 0.66f, S(0.2f, 0.0f, 0.1f, 0.075f, Brow), S(0.65f, 0.1f, 0.1f, 0.055f, Brow));
    static Clip Season() => Once("season", 2)
        .Reach(R, Space.Top, 0.3f, 0.75f, S(0.1f, 0.05f, 0.3f, 0.29f, Steady), S(0.35f, 0.07f, 0.3f, 0.29f, Steady), S(0.45f, 0.03f, 0.3f, 0.3f, Steady), S(0.55f, 0.07f, 0.3f, 0.29f, Steady), S(0.65f, 0.03f, 0.3f, 0.3f, Steady), S(0.8f, 0.05f, 0.3f, 0.29f, Steady));
    static Clip Huff() => Once("huff", 1.3f).Keys(Rig.Chest, Ch.RX, (0, 0), (0.3f, -0.09f), (0.6f, 0.07f), (1, 0)).Keys(Rig.Neck, Ch.RX, (0, 0), (0.3f, -0.08f), (0.6f, 0.08f), (1, 0)).Keys(Rig.Head, Ch.RY, (0, 0), (0.6f, 0.14f), (1, 0));

    static readonly Hold Wag = new(V(-0.5f, 0.7f, 0.5f), V(-0.8f, -0.55f, 0), V(0.8f, -0.6f, -0.2f), Fist.Flat);
    static Clip WaveSmoke() => Once("wave smoke", 1.9f).To(Rig.Head, Ch.RY, 0.25f).To(Rig.Spine, Ch.RX, -0.08f)
        .Reach(R, Space.Chest, 0.25f, 0.78f, S(0.1f, 0.0f, 0.08f, 0.32f, Wag), S(0.3f, 0.08f, 0.09f, 0.32f, Wag), S(0.42f, -0.12f, 0.09f, 0.32f, Wag), S(0.54f, 0.08f, 0.09f, 0.32f, Wag), S(0.66f, -0.12f, 0.09f, 0.32f, Wag), S(0.8f, 0.02f, 0.08f, 0.3f, Wag));

    static Clip SplashFace() => Once("splash face", 2.4f).To(Rig.Spine, Ch.RX, 0.35f, 0.35f, 0.6f).To(Rig.Neck, Ch.RX, 0.16f, 0.35f, 0.6f)
        .Reach(L, Space.Lips, 0.38f, 0.62f, S(0, 0.055f, -0.1f, 0.09f, OverEyes), S(0.5f, 0.055f, -0.07f, 0.075f, OverEyes))
        .Reach(R, Space.Lips, 0.38f, 0.62f, S(0, 0.055f, -0.1f, 0.09f, OverEyes), S(0.5f, 0.055f, -0.07f, 0.075f, OverEyes));
    static Clip ShakeHandsDry() => Once("shake hands dry", 1.6f)
        .Reach(L, Space.Chest, 0.25f, 0.75f, S(0.2f, 0.03f, -0.2f, 0.25f, Keys), S(0.35f, 0.03f, -0.25f, 0.27f, Keys), S(0.5f, 0.03f, -0.19f, 0.25f, Keys), S(0.65f, 0.03f, -0.25f, 0.27f, Keys), S(0.8f, 0.03f, -0.2f, 0.25f, Keys))
        .Reach(R, Space.Chest, 0.25f, 0.75f, S(0.2f, 0.03f, -0.2f, 0.25f, Keys), S(0.35f, 0.03f, -0.25f, 0.27f, Keys), S(0.5f, 0.03f, -0.19f, 0.25f, Keys), S(0.65f, 0.03f, -0.25f, 0.27f, Keys), S(0.8f, 0.03f, -0.2f, 0.25f, Keys));
    static Clip LeanAndSpit() => Once("lean and spit", 2).To(Rig.Spine, Ch.RX, 0.45f, 0.4f, 0.6f).To(Rig.Neck, Ch.RX, 0.2f, 0.4f, 0.6f).To(Rig.Hips, Ch.PZ, -0.04f, 0.4f, 0.6f)
        .Reach(R, Space.Chest, 0.3f, 0.7f, S(0, 0.03f, -0.22f, 0.26f, Spoon));
    static Clip FaceUp() => Once("face up", 3.4f).To(Rig.Head, Ch.RX, -0.32f).To(Rig.Neck, Ch.RX, -0.14f).To(Rig.Spine, Ch.RX, -0.06f)
        .Reach(L, Space.Lips, 0.3f, 0.72f, S(0.2f, 0.075f, -0.06f, 0.07f, OverEyes), S(0.7f, 0.11f, 0.02f, 0.02f, OnHair))
        .Reach(R, Space.Lips, 0.3f, 0.72f, S(0.2f, 0.075f, -0.06f, 0.07f, OverEyes), S(0.7f, 0.11f, 0.02f, 0.02f, OnHair));
    static Clip PressButton() => Once("press button", 1.5f).To(Rig.Head, Ch.RX, 0.05f)
        .Reach(R, Space.Top, 0.35f, 0.65f, S(0.2f, 0.08f, 0.16f, 0.27f, Steady), S(0.5f, 0.08f, 0.13f, 0.31f, Steady), S(0.7f, 0.08f, 0.17f, 0.27f, Steady));
    static Clip ShakeOut() => Once("shake out", 1.8f).Keys(Rig.Spine, Ch.RX, (0, 0), (0.3f, -0.4f), (0.6f, 0.05f), (1, 0))
        .Reach(L, Space.Chest, 0.28f, 0.7f, S(0.25f, 0.06f, 0.1f, 0.36f, OnHandle), S(0.6f, 0.06f, -0.22f, 0.36f, OnHandle))
        .Reach(R, Space.Chest, 0.28f, 0.7f, S(0.25f, 0.06f, 0.1f, 0.36f, OnHandle), S(0.6f, 0.06f, -0.22f, 0.36f, OnHandle));

    static Clip LeanIn() => Once("lean in", 2.2f).To(Rig.Spine, Ch.RX, 0.26f).To(Rig.Neck, Ch.RX, 0.06f).To(Rig.Head, Ch.RX, -0.12f);
    static Clip LookRound() => Once("look round", 3.4f).Keys(Rig.Head, Ch.RY, (0, 0), (0.25f, 0.4f), (0.42f, 0.42f), (0.68f, -0.36f), (0.8f, -0.36f), (1, 0)).Keys(Rig.Neck, Ch.RY, (0, 0), (0.28f, 0.2f), (0.42f, 0.2f), (0.7f, -0.18f), (1, 0)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.3f, 0.09f), (0.7f, -0.08f), (1, 0));

    static readonly Hold Eyes = new(V(-0.6f, 0.75f, -0.3f), V(-0.35f, -0.3f, -0.88f), V(0.7f, -1, 0.2f));
    static Clip RubEyes(string name) => Once(name, 2.3f).To(Rig.Neck, Ch.RX, 0.1f)
        .Reach(R, Space.Lips, 0.32f, 0.7f, S(0.1f, 0.075f, -0.035f, 0.06f, Eyes), S(0.35f, 0.075f, -0.035f, 0.06f, Eyes), S(0.45f, 0.095f, -0.03f, 0.055f, Eyes), S(0.55f, 0.075f, -0.035f, 0.06f, Eyes), S(0.65f, 0.095f, -0.03f, 0.055f, Eyes));
    static Clip ScratchHead() => Once("scratch head", 2.3f).To(Rig.Head, Ch.RZ, 0.12f).To(Rig.Head, Ch.RX, 0.05f)
        .Reach(R, Space.Lips, 0.3f, 0.74f, S(0.2f, 0.16f, 0.09f, -0.03f, OnHair), S(0.36f, 0.16f, 0.085f, -0.03f, OnHair), S(0.46f, 0.155f, 0.115f, -0.035f, OnHair), S(0.56f, 0.16f, 0.085f, -0.03f, OnHair), S(0.66f, 0.155f, 0.115f, -0.035f, OnHair));

    static readonly Hold Raised = Stick(V(-0.35f, 0, -0.95f), V(0, 1, 0), V(1, -0.6f, 0.1f));
    static Clip FistUp() => Once("fist up", 1.7f).To(Rig.Spine, Ch.RX, -0.08f).To(Rig.Head, Ch.RX, -0.1f)
        .Reach(R, Space.Chest, 0.26f, 0.7f, S(0.1f, 0.1f, 0.12f, 0.17f, Raised), S(0.32f, 0.08f, 0.33f, 0.14f, Raised), S(0.48f, 0.1f, 0.18f, 0.17f, Raised), S(0.64f, 0.08f, 0.32f, 0.14f, Raised));

    static readonly Hold Thrown = Hold.Up with { Fingers = V(0.35f, 0.45f, 0.82f), Palm = V(-0.2f, 0.85f, -0.45f), Elbow = V(0.5f, -0.9f, -0.3f) };
    static Clip ThrowHands() => Once("throw hands", 1.7f).To(Rig.Spine, Ch.RX, -0.08f).Keys(Rig.Head, Ch.RY, (0, 0), (0.35f, 0.12f), (0.6f, -0.12f), (1, 0))
        .Reach(L, Space.Chest, 0.28f, 0.66f, S(0.15f, 0.08f, -0.12f, 0.24f, Thrown), S(0.35f, 0.17f, 0.04f, 0.25f, Thrown), S(0.6f, 0.17f, 0.0f, 0.25f, Thrown))
        .Reach(R, Space.Chest, 0.28f, 0.66f, S(0.15f, 0.08f, -0.12f, 0.24f, Thrown), S(0.35f, 0.17f, 0.04f, 0.25f, Thrown), S(0.6f, 0.17f, 0.0f, 0.25f, Thrown));

    static Clip TurnPage() => Once("turn page", 1.6f).To(Rig.Head, Ch.RY, -0.07f)
        .Reach(R, Space.Other, 0.28f, 0.72f, S(0.2f, 0.17f, 0.09f, 0.08f, Steady), S(0.45f, 0.1f, 0.15f, 0.07f, Steady), S(0.7f, 0.0f, 0.1f, 0.06f, Steady));
    static Clip Chuckle() => Once("chuckle", 1.5f).Keys(Rig.Chest, Ch.RX, (0, 0), (0.15f, 0.04f), (0.27f, 0), (0.39f, 0.04f), (0.51f, 0), (0.63f, 0.03f), (1, 0)).To(Rig.Head, Ch.RX, 0.08f).To(Rig.Head, Ch.RZ, 0.07f);

    /// <summary>Laughing with the whole body: doubled up, a hand on the belly, then back up out of it.</summary>
    static Clip BellyLaugh() => Once("belly laugh", 2.8f)
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.14f, -0.12f), (0.4f, 0.3f), (0.62f, 0.26f), (0.85f, -0.04f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0), (0.14f, -0.26f), (0.4f, 0.05f), (0.8f, -0.16f), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.2f, 0.06f), (0.28f, 0), (0.36f, 0.08f), (0.44f, 0.01f), (0.52f, 0.08f), (0.6f, 0.01f), (0.68f, 0.06f), (0.8f, 0), (1, 0))
        .Keys(Rig.Hips, Ch.PY, (0, 0), (0.4f, -0.04f), (0.65f, -0.035f), (1, 0))
        .Reach(L, Space.Chest, 0.26f, 0.74f, S(0, -0.12f, -0.3f, 0.17f, Hold.Across with { Shape = Fist.Flat }))
        .Reach(R, Space.Chest, 0.3f, 0.68f, S(0.2f, 0.06f, -0.1f, 0.26f, Thrown), S(0.5f, 0.05f, -0.16f, 0.27f, Thrown));
    static Clip LaughSeated() => Once("laugh seated", 2.3f)
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.2f, -0.12f), (0.55f, 0.12f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0), (0.2f, -0.24f), (0.6f, 0), (1, 0))
        .Keys(Rig.Chest, Ch.RX, (0, 0), (0.18f, 0.05f), (0.28f, 0), (0.38f, 0.06f), (0.48f, 0), (0.58f, 0.05f), (0.7f, 0), (1, 0))
        .Reach(R, Space.Chest, 0.3f, 0.7f, S(0, -0.12f, -0.27f, 0.18f, Hold.Across with { Shape = Fist.Flat }));

    static readonly Hold OverMouth = new(V(-0.75f, 0.62f, -0.15f), V(-0.15f, -0.1f, -0.98f), V(0.6f, -1, 0.25f), Fist.Flat);
    static Clip Gasp() => Once("gasp", 1.8f).To(Rig.Spine, Ch.RX, -0.1f, 0.18f, 0.6f).To(Rig.Head, Ch.RX, -0.06f, 0.18f, 0.6f)
        .Reach(R, Space.Lips, 0.28f, 0.68f, S(0, 0.088f, -0.09f, 0.062f, OverMouth));
    static Clip Yawn() => Once("yawn", 3).Keys(Rig.Head, Ch.RX, (0, 0), (0.4f, -0.2f), (0.6f, -0.18f), (1, 0)).To(Rig.Chest, Ch.RX, -0.08f)
        .Reach(R, Space.Lips, 0.36f, 0.66f, S(0, 0.088f, -0.095f, 0.07f, OverMouth));

    static readonly Hold Pointing = Hold.Down with { Fingers = V(-0.05f, 0.05f, 1), Elbow = V(0.6f, -0.8f, -0.2f) };
    static Clip PointAtScreen() => Once("point at screen", 1.7f).To(Rig.Spine, Ch.RX, 0.1f)
        .Reach(R, Space.Chest, 0.28f, 0.7f, S(0.2f, 0, -0.04f, 0.38f, Pointing), S(0.45f, 0, -0.02f, 0.41f, Pointing));
    static Clip PhoneHand() => Once("phone hand", 1.8f)
        .Reach(L, Space.Chest, 0.3f, 0.72f, S(0.2f, 0.06f, -0.2f, 0.27f, Hold.Up), S(0.45f, 0.1f, -0.14f, 0.28f, Hold.Up), S(0.65f, 0.07f, -0.19f, 0.28f, Hold.Up));
    static Clip SnapFingers() => Once("snap fingers", 1.6f)
        .Reach(R, Space.Chest, 0.26f, 0.74f, S(0.2f, 0.09f, -0.04f, 0.23f, Loose), S(0.35f, 0.11f, -0.01f, 0.24f, Loose), S(0.48f, 0.09f, -0.06f, 0.24f, Loose), S(0.62f, 0.11f, -0.01f, 0.24f, Loose), S(0.76f, 0.09f, -0.06f, 0.24f, Loose)).To(Rig.Head, Ch.RZ, 0.08f);
    static Clip RubPalms() => Once("rub palms", 2.2f)
        .Reach(L, Space.Chest, 0.24f, 0.78f, S(0.2f, -0.08f, -0.17f, 0.24f, Rub), S(0.35f, -0.085f, -0.16f, 0.28f, Rub), S(0.5f, -0.08f, -0.17f, 0.24f, Rub), S(0.65f, -0.085f, -0.16f, 0.28f, Rub), S(0.8f, -0.08f, -0.17f, 0.24f, Rub))
        .Reach(R, Space.Chest, 0.24f, 0.78f, S(0.2f, -0.085f, -0.16f, 0.28f, Rub), S(0.35f, -0.08f, -0.17f, 0.24f, Rub), S(0.5f, -0.085f, -0.16f, 0.28f, Rub), S(0.65f, -0.08f, -0.17f, 0.24f, Rub), S(0.8f, -0.085f, -0.16f, 0.28f, Rub));
    static Clip ChinOnce() => Once("hand on chin once", 2.8f).To(Rig.Head, Ch.RZ, 0.1f).Reach(R, Space.Lips, 0.28f, 0.74f, S(0, 0.05f, -0.13f, 0.055f, Chin));
    static readonly Hold CupUp = Stick(V(0, 0.88f, -0.45f), V(-0.9f, 0.2f, 0.35f), V(0.8f, -0.8f, 0.2f));
    static Clip Sip() => Once("sip", 2.4f).To(Rig.Head, Ch.RX, -0.12f, 0.4f, 0.6f)
        .Reach(R, Space.Lips, 0.36f, 0.62f, With(0, Rim, 0, -0.012f, 0.046f, CupUp, 0.034f), With(0.5f, Rim, 0, 0.0f, 0.036f, CupUp, 0.034f));

    // ---- Talk ------------------------------------------------------------------------------------

    static Clip LookAtSky() => Once("look at sky", 2.4f).To(Rig.Head, Ch.RX, -0.28f).To(Rig.Neck, Ch.RX, -0.12f).To(Rig.Spine, Ch.RX, -0.05f)
        .Reach(R, Space.Chest, 0.32f, 0.68f, S(0, 0.07f, 0.02f, 0.28f, Thrown));
    static readonly Hold Count = Hold.Up with { Fingers = V(-0.6f, 0.4f, 0.7f) };
    static Clip CountOff() => Once("count off", 2.4f)
        .Reach(L, Space.Chest, 0.24f, 0.78f, S(0, -0.05f, -0.16f, 0.26f, Count))
        .Reach(R, Space.Other, 0.28f, 0.76f, S(0.2f, 0.09f, 0.1f, 0.06f, Steady), S(0.35f, 0.07f, 0.05f, 0.06f, Steady), S(0.45f, 0.08f, 0.1f, 0.06f, Steady), S(0.55f, 0.06f, 0.05f, 0.06f, Steady), S(0.65f, 0.07f, 0.1f, 0.06f, Steady), S(0.76f, 0.05f, 0.05f, 0.06f, Steady));
    static Clip ShowSize() => Once("show size", 2.1f).To(Rig.Spine, Ch.RX, 0.05f)
        .Reach(L, Space.Chest, 0.24f, 0.76f, S(0.2f, -0.06f, -0.12f, 0.29f, Rub), S(0.45f, 0.15f, -0.1f, 0.28f, Rub), S(0.7f, 0.12f, -0.1f, 0.28f, Rub))
        .Reach(R, Space.Chest, 0.24f, 0.76f, S(0.2f, -0.06f, -0.12f, 0.29f, Rub), S(0.45f, 0.15f, -0.1f, 0.28f, Rub), S(0.7f, 0.12f, -0.1f, 0.28f, Rub));
    static Clip PointAside() => Once("point aside", 1.8f).Keys(Rig.Head, Ch.RY, (0, 0), (0.3f, -0.4f), (0.55f, -0.36f), (0.8f, 0), (1, 0))
        .Reach(R, Space.Chest, 0.3f, 0.66f, S(0, 0.27f, -0.02f, 0.2f, Pointing with { Fingers = V(0.75f, 0.1f, 0.62f) }));
    static readonly Hold Cupped = new(V(-0.35f, 0.9f, 0.1f), V(-0.75f, -0.2f, -0.6f), V(0.7f, -1, 0), Fist.Flat);
    static Clip Whisper() => Once("whisper", 2.7f).To(Rig.Spine, Ch.RX, 0.24f, 0.25f, 0.78f).To(Rig.Head, Ch.RY, 0.2f, 0.25f, 0.78f).To(Rig.Head, Ch.RX, -0.08f, 0.25f, 0.78f)
        .Reach(R, Space.Lips, 0.28f, 0.76f, S(0, 0.115f, -0.135f, 0.045f, Cupped));
    static Clip LookBack() => Once("look back", 2.8f).To(Rig.Head, Ch.RX, -0.16f).To(Rig.Head, Ch.RY, 0.28f).To(Rig.Head, Ch.RZ, 0.1f).Keys(Rig.HandL, Ch.Heart, (0, 0), (0.36f, 0.95f), (0.7f, 0.95f), (1, 0));
    static readonly Hold Flick = new(V(-0.4f, 0.6f, -0.7f), V(-0.85f, -0.3f, 0.2f), V(1, -0.3f, 0.3f));
    static Clip HairFlick() => Once("hair flick", 2.1f).Keys(Rig.Head, Ch.RZ, (0, 0), (0.35f, 0.14f), (0.6f, -0.08f), (1, 0)).Keys(Rig.Head, Ch.RY, (0, 0), (0.35f, 0.14f), (0.65f, -0.06f), (1, 0)).To(Rig.Head, Ch.RX, 0.05f)
        .Reach(R, Space.Lips, 0.32f, 0.62f, S(0.25f, 0.15f, 0.03f, 0.0f, Flick), S(0.62f, 0.2f, -0.02f, -0.03f, Flick));
    static Clip Joke() => Once("joke", 2.3f).Keys(Rig.Spine, Ch.RX, (0, 0), (0.25f, 0.1f), (0.55f, -0.08f), (1, 0)).Keys(Rig.Head, Ch.RZ, (0, 0), (0.25f, -0.08f), (0.55f, 0.12f), (0.75f, 0.1f), (1, 0))
        .Reach(L, Space.Chest, 0.26f, 0.76f, S(0.2f, -0.06f, -0.15f, 0.26f, Thrown), S(0.4f, -0.05f, -0.17f, 0.26f, Thrown), S(0.6f, 0.17f, -0.04f, 0.23f, Thrown))
        .Reach(R, Space.Chest, 0.26f, 0.76f, S(0.2f, -0.06f, -0.15f, 0.26f, Thrown), S(0.4f, -0.05f, -0.17f, 0.26f, Thrown), S(0.6f, 0.17f, -0.04f, 0.23f, Thrown));
    static Clip Nudge() => Once("nudge", 1.5f).Keys(Rig.Chest, Ch.RY, (0, 0), (0.25f, -0.1f), (0.45f, 0.26f), (1, 0)).To(Rig.Head, Ch.RZ, 0.1f)
        .Reach(R, Space.Chest, 0.36f, 0.62f, S(0.25f, 0.06f, -0.17f, 0.22f, Knife), S(0.45f, -0.03f, -0.1f, 0.38f, Knife), S(0.6f, 0, -0.12f, 0.33f, Knife));

    static Clip Bashful() => Once("bashful", 2.6f).To(Rig.Head, Ch.RX, 0.2f).To(Rig.Head, Ch.RY, -0.22f).To(Rig.Head, Ch.RZ, 0.12f).To(Rig.Chest, Ch.RY, -0.08f).To(Rig.Hips, Ch.PX, 0.02f)
        .Reach(R, Space.Lips, 0.32f, 0.7f, S(0, 0.1f, -0.06f, 0.045f, Eyes));
    static Clip SlowNod() => Once("slow nod", 2.2f).Keys(Rig.Neck, Ch.RX, (0, 0), (0.3f, 0.14f), (0.55f, 0.02f), (0.78f, 0.1f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0), (0.3f, 0.12f), (0.55f, 0), (0.78f, 0.08f), (1, 0)).To(Rig.Head, Ch.RZ, 0.07f);
    static Clip FidgetHands() => Once("fidget hands", 2.4f).To(Rig.Head, Ch.RX, 0.13f).Keys(Rig.Head, Ch.RY, (0, 0), (0.3f, 0.2f), (0.7f, 0.18f), (1, 0))
        .Reach(L, Space.Chest, 0.26f, 0.76f, S(0, -0.12f, -0.27f, 0.2f, Hold.Across))
        .Reach(R, Space.Other, 0.3f, 0.74f, S(0.2f, 0.03f, 0.035f, 0.035f, Along), S(0.4f, 0, 0.045f, 0.03f, Along), S(0.6f, 0.045f, 0.03f, 0.035f, Along), S(0.8f, 0.01f, 0.045f, 0.03f, Along));
    static Clip Recoil() => Once("recoil", 1.9f).To(Rig.Spine, Ch.RX, -0.17f, 0.2f, 0.62f).To(Rig.Head, Ch.RX, 0.06f, 0.2f, 0.62f).To(Rig.Head, Ch.RY, 0.16f, 0.25f, 0.65f).To(Rig.Hips, Ch.PZ, -0.035f, 0.2f, 0.62f)
        .Reach(L, Space.Chest, 0.24f, 0.62f, S(0, -0.02f, -0.1f, 0.26f, Hold.Out)).Reach(R, Space.Chest, 0.28f, 0.62f, S(0, -0.12f, -0.12f, 0.17f, Hold.Across));
    static Clip BigWave() => Once("big wave", 2.2f).To(Rig.Spine, Ch.RZ, 0.05f).To(Rig.Head, Ch.RX, -0.06f)
        .Reach(R, Space.Chest, 0.22f, 0.78f, S(0.15f, 0.15f, 0.27f, 0.12f, High), S(0.3f, 0.27f, 0.22f, 0.12f, High), S(0.42f, 0.09f, 0.3f, 0.12f, High), S(0.54f, 0.27f, 0.22f, 0.12f, High), S(0.66f, 0.09f, 0.3f, 0.12f, High), S(0.8f, 0.2f, 0.25f, 0.12f, High));
    static Clip Sink() => Once("sink", 3).To(Rig.Spine, Ch.RX, 0.14f, 0.35f, 0.75f).To(Rig.Chest, Ch.RX, 0.1f, 0.35f, 0.75f).To(Rig.Neck, Ch.RX, 0.2f, 0.4f, 0.75f).To(Rig.Head, Ch.RX, 0.16f, 0.4f, 0.75f).To(Rig.Head, Ch.RY, -0.1f, 0.4f, 0.75f);
    static readonly Hold Jab = Hold.Down with { Fingers = V(-0.1f, 0.12f, 1), Palm = V(-0.8f, -0.6f, 0), Elbow = V(0.6f, -0.8f, -0.2f), Shape = Fist.Grip };
    static Clip JabFinger() => Once("jab finger", 1.6f).Keys(Rig.Spine, Ch.RX, (0, 0), (0.25f, 0.08f), (0.36f, 0.15f), (0.48f, 0.08f), (0.6f, 0.15f), (1, 0)).To(Rig.Head, Ch.RX, 0.05f)
        .Reach(R, Space.Chest, 0.24f, 0.72f, S(0.2f, 0.02f, -0.07f, 0.28f, Jab), S(0.36f, -0.01f, -0.1f, 0.38f, Jab), S(0.48f, 0.02f, -0.06f, 0.29f, Jab), S(0.6f, -0.01f, -0.1f, 0.38f, Jab), S(0.72f, 0.02f, -0.07f, 0.29f, Jab));
    static Clip HeadShake() => Once("head shake", 1.6f).Keys(Rig.Head, Ch.RY, (0, 0), (0.2f, 0.2f), (0.4f, -0.2f), (0.6f, 0.18f), (0.8f, -0.12f), (1, 0)).To(Rig.Head, Ch.RX, 0.07f);

    // ---- Alone -----------------------------------------------------------------------------------

    static readonly Hold Belly = Hold.Across with { Shape = Fist.Flat };
    static Clip PatBelly() => Once("pat belly", 2.2f).To(Rig.Head, Ch.RX, 0.18f)
        .Reach(R, Space.Chest, 0.28f, 0.74f, S(0.2f, -0.11f, -0.3f, 0.17f, Belly), S(0.38f, -0.09f, -0.29f, 0.18f, Belly), S(0.5f, -0.13f, -0.31f, 0.17f, Belly), S(0.62f, -0.09f, -0.29f, 0.18f, Belly), S(0.75f, -0.11f, -0.3f, 0.17f, Belly));
    static Clip SniffSelf() => Once("sniff self", 2.2f).Keys(Rig.Neck, Ch.RY, (0, 0), (0.35f, 0.26f), (0.55f, 0.26f), (0.75f, -0.1f), (1, 0)).Keys(Rig.Head, Ch.RY, (0, 0), (0.35f, 0.38f), (0.55f, 0.38f), (0.75f, -0.14f), (1, 0)).To(Rig.Head, Ch.RX, 0.22f, 0.35f, 0.55f)
        .Reach(L, Space.Chest, 0.34f, 0.58f, S(0, 0.03f, -0.04f, 0.24f, Loose));
    static Clip FanSelf() => Once("fan self", 2.4f).To(Rig.Head, Ch.RX, -0.12f).To(Rig.Head, Ch.RZ, -0.06f)
        .Reach(R, Space.Lips, 0.22f, 0.8f, S(0.1f, 0.13f, -0.1f, 0.14f, Wag), S(0.3f, 0.16f, -0.1f, 0.13f, Wag), S(0.4f, 0.09f, -0.1f, 0.15f, Wag), S(0.5f, 0.16f, -0.1f, 0.13f, Wag), S(0.6f, 0.09f, -0.1f, 0.15f, Wag), S(0.7f, 0.16f, -0.1f, 0.13f, Wag), S(0.82f, 0.12f, -0.1f, 0.14f, Wag));
    static Clip StraightenClothes() => Once("straighten clothes", 2.1f).To(Rig.Head, Ch.RX, 0.2f, 0.3f, 0.6f).Keys(Rig.Chest, Ch.RX, (0, 0), (0.4f, 0.04f), (0.75f, -0.05f), (1, 0))
        .Reach(L, Space.Chest, 0.28f, 0.74f, S(0.25f, -0.06f, -0.15f, 0.17f, Belly), S(0.7f, -0.05f, -0.36f, 0.15f, Belly))
        .Reach(R, Space.Chest, 0.28f, 0.74f, S(0.25f, -0.06f, -0.15f, 0.17f, Belly), S(0.7f, -0.05f, -0.36f, 0.15f, Belly));
    static Clip HugSelf() => Once("hug self", 3).To(Rig.Head, Ch.RX, 0.14f).To(Rig.Spine, Ch.RX, 0.08f)
        .Reach(L, Space.Chest, 0.28f, 0.74f, S(0, -0.22f, -0.13f, 0.21f, Under)).Reach(R, Space.Chest, 0.28f, 0.74f, S(0, -0.21f, -0.19f, 0.175f, Under));

    /// <summary>A hand to someone's shoulder, and a squeeze.</summary>
    static Clip ComfortThem() => Once("comfort", 3.4f).To(Rig.Spine, Ch.RX, 0.1f).To(Rig.Head, Ch.RZ, 0.12f).To(Rig.Head, Ch.RX, 0.05f)
        .Reach(R, Space.Chest, 0.26f, 0.76f, S(0.2f, -0.02f, 0.01f, 0.42f, Ahead), S(0.4f, -0.02f, 0.03f, 0.42f, Ahead), S(0.52f, -0.02f, 0, 0.43f, Ahead), S(0.64f, -0.02f, 0.03f, 0.42f, Ahead), S(0.78f, -0.02f, 0.01f, 0.42f, Ahead));

    // ---- By name ---------------------------------------------------------------------------------

    // (Made on first use: the holds are in two files, and which is set first is nobody's promise.)
    static Dictionary<string, Clip>? _named;
    static Dictionary<string, Clip> NAMED => _named ??= Make();

    static Dictionary<string, Clip> Make()
    {
        var all = new List<Clip>
        {
            Stir(), Chop("chop", 1.7f, 0.055f, 0.3f), Chop("chop hard", 1.15f, 0.11f, 0.34f), TurnOver(), Nibble(), PickAtPlate(), ForkAndPlate(),
            RubHands(), BrushTeeth(), WashHair(), ScrubArms("scrub arms"), ScrubArms("scrub arms seated").InTub(-0.06f, 0.01f), WashFront(), WashBack(), Rinse(), SingToTheBottle(),
            Load(), Fold(), SmoothSheet(), ShakeCloth(), Sweep(), Pour(), HoldSwitch(), HandOnChin(), Rock(),
            WaitSeated(), RestSeated(), HoldWheel(), LeanBack(), Soak(), LeanClose(), ChinOnHand(), Weep(),
            Type(), Mouse(), Write("write", 0.2f), Write("write standing", 0.3f), PoreOver(), Read(), Browse(),
            WatchScreen(), PhoneToEar(), Groove(), DanceSwing(), Strum(), Squat(), ArmRaises(),
            Sort(), WarmHands(), LookOver(), Clap(), SipAndStand(), Dig(),
            SquareUp(), ArmsFolded(), HangHead(), SwayClose(), LeanToThem(), StandEasy(), Droop(), Bounce(), Hopscotch(), Plane(), Fidget(), Slouch(), Shiver(), Wilt(), HugArm(), NodOff(), TapKnees(),
            ReachOut(), ReachUp(), OpenDoor(), Taste(), ForkBite("fork bite"), WipeBrow(), Season(), Huff(), WaveSmoke(), SplashFace(), ShakeHandsDry(), LeanAndSpit(), FaceUp(),
            PressButton(), ShakeOut(), LeanIn(), LookRound(), RubEyes("rub eyes"), RubEyes("wipe eyes"), ScratchHead(), FistUp(), ThrowHands(), TurnPage(), Chuckle(), BellyLaugh(), LaughSeated(),
            Gasp(), Yawn(), PointAtScreen(), PhoneHand(), SnapFingers(), RubPalms(), ChinOnce(), Sip(),
            LookAtSky(), CountOff(), ShowSize(), PointAside(), Whisper(), LookBack(), HairFlick(), Joke(), Nudge(), Bashful(), SlowNod(), FidgetHands(), Recoil(), BigWave(), Sink(), JabFinger(), HeadShake(),
            PatBelly(), SniffSelf(), FanSelf(), StraightenClothes(), HugSelf(), ComfortThem(),
            PullDoor(), DrawDoorTo(), TurnTap(), TuckTowel(), RubHairDry(), Whirl(), LowerTrousers(), DrawUpTrousers(), PressFlush(), SitBack(),
        };
        var named = new Dictionary<string, Clip>();
        foreach (var c in all) named.Add(c.Name, c);
        foreach (var c in Chores()) named.Add(c.Name, c);
        foreach (var c in Home()) named.Add(c.Name, c);
        foreach (var c in Crowd()) named.Add(c.Name, c);
        foreach (var c in Leisure()) named.Add(c.Name, c);
        foreach (var c in Washroom()) named.Add(c.Name, c);
        foreach (var c in Gym()) named.Add(c.Name, c);
        foreach (var c in Trades()) named.Add(c.Name, c);
        foreach (var c in Police()) named.Add(c.Name, c);
        // (The library's own, where the table names them.)
        foreach (var c in Clips.All()) named.TryAdd(c.Name, c);
        return named;
    }

    /// <summary>Every clip an act can name.</summary>
    public static IReadOnlyDictionary<string, Clip> All => NAMED;

    public static Clip For(string name) => NAMED[name];
}
