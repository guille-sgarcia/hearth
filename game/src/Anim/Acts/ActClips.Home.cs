using System.Numerics;

namespace Hearth.Anim;

/// <summary>
/// What is done about the house with things that answer: the telephone's handset off its stand and back, a cover thrown out over
/// a bed, a book held one way and another, and sitting back from a desk. (The telephone and the bed: metres from where
/// <see cref="Station"/> stands the body, or over the top worked at.)
/// </summary>
public static partial class ActClips
{
    /// <summary>The middle of the handset on its stand: its height, and how far ahead of whoever telephones.</summary>
    public const float HandsetHigh = 0.865f, HandsetAhead = 0.47f;
    /// <summary>The height of its own middle in the model of the telephone (its node's place there).</summary>
    public const float HandsetCentre = 0.86f;
    static readonly Hold OnHandset = Stick(V(0.05f, 0.9f, 0.1f), V(-0.45f, -0.25f, 0.9f), V(0.6f, -0.7f, -0.5f));

    /// <summary>The hand goes to the handset and brings it to the ear; it is in the hand from <see cref="Clip.Has"/> on.</summary>
    static Clip LiftReceiver() => Step("lift receiver", 1.1f, 0.34f).Keys(Rig.Spine, Ch.RX, (0, 0.04f), (0.3f, 0.2f), (0.7f, 0.02f), (1, 0)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.3f, 0.16f), (0.75f, 0)).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.3f, 0.2f), (0.75f, 0.02f)).Keys(Rig.Head, Ch.RZ, (0.5f, 0), (1, 0.06f))
        .Hand(R, Space.Floor, S(0, 0.16f, 0.90f, 0.24f, Loose), With(0.28f, default, 0, HandsetHigh, HandsetAhead, OnHandset), With(0.38f, default, 0, HandsetHigh + 0.01f, HandsetAhead, OnHandset), With(0.55f, default, 0.08f, HandsetHigh + 0.22f, 0.36f, OnHandset), S(1, 0.15f, HandsetHigh + 0.32f, 0.22f, OnHandset))
        .Hand(L, Space.Chest, S(0, 0.03f, -0.36f, 0.1f, Hold.Across), S(1, -0.12f, -0.25f, 0.2f, Under));

    /// <summary>And back onto the stand, until <see cref="Clip.Lets"/>.</summary>
    static Clip HangUp() => Step("hang up", 1.0f, 0, 0.66f).Keys(Rig.Spine, Ch.RX, (0, 0), (0.62f, 0.2f), (1, 0.03f)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.62f, 0.16f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0.03f), (0.6f, 0.2f), (1, 0.08f))
        .Hand(R, Space.Floor, S(0, 0.15f, HandsetHigh + 0.32f, 0.22f, OnHandset), With(0.36f, default, 0.06f, HandsetHigh + 0.17f, 0.38f, OnHandset), With(0.62f, default, 0, HandsetHigh, HandsetAhead, OnHandset), With(0.7f, default, 0, HandsetHigh, HandsetAhead, OnHandset), S(1, 0.16f, 0.92f, 0.22f, Loose))
        .Hand(L, Space.Chest, S(0, -0.12f, -0.25f, 0.2f, Under), S(1, 0.03f, -0.36f, 0.1f, Hold.Across));

    static readonly Hold Edge = new(V(-0.1f, -0.25f, 0.95f), V(0, -0.95f, -0.25f), V(0.7f, -0.5f, -0.5f), Fist.Grip);
    /// <summary>When in a throw the cover's edge is taken up, is at its highest and is let down (0..1).</summary>
    public const float Takes = 0.18f, Tops = 0.46f, Lands = 0.78f;
    /// <summary>How high the hands throw it (metres over the bed).</summary>
    public const float Throws = 0.46f;
    /// <summary>The cover's edge taken up in both hands, thrown up so that air goes under it, and let down.</summary>
    static Clip ThrowCover() => Step("throw cover", 1.3f)
        .Keys(Rig.Hips, Ch.PY, (0, -0.10f), (Takes, -0.16f), (Tops, 0.0f), (Lands, -0.10f), (1, -0.13f)).Keys(Rig.Hips, Ch.PZ, (0, -0.06f), (Takes, -0.11f), (Tops, -0.02f), (Lands, -0.07f), (1, -0.1f)).Keys(Rig.Hips, Ch.RX, (0, 0.3f), (Takes, 0.48f), (Tops, 0.02f), (Lands, 0.3f), (1, 0.42f))
        .Keys(Rig.Spine, Ch.RX, (0, 0.3f), (Takes, 0.45f), (Tops, -0.05f), (Lands, 0.3f), (1, 0.42f)).Keys(Rig.Chest, Ch.RX, (0, 0.1f), (Takes, 0.2f), (Tops, -0.06f), (1, 0.18f)).Keys(Rig.Head, Ch.RX, (0, 0), (Takes, -0.1f), (Tops, 0.12f), (1, -0.12f))
        .Hand(L, Space.Top, S(0, 0.22f, 0.12f, 0.40f, Edge), S(Takes, 0.23f, 0.04f, 0.47f, Edge), S(Tops, 0.27f, Throws, 0.40f, Edge), S(Lands, 0.28f, 0.10f, 0.50f, Edge), S(1, 0.12f, 0.085f, 0.49f, Hold.Flat))
        .Hand(R, Space.Top, S(0, 0.22f, 0.12f, 0.40f, Edge), S(Takes, 0.23f, 0.04f, 0.47f, Edge), S(Tops, 0.27f, Throws, 0.40f, Edge), S(Lands, 0.28f, 0.10f, 0.50f, Edge), S(1, 0.12f, 0.085f, 0.49f, Hold.Flat));

    /// <summary>The other way to stand with a book: lower, in both hands, the weight on the other leg.</summary>
    static Clip ReadLow() => Loop("read low", 7)
        .Hand(L, Space.Chest, S(0, -0.04f, -0.31f, 0.21f, Hold.Up), S(0.5f, -0.04f, -0.305f, 0.21f, Hold.Up))
        .Hand(R, Space.Other, S(0, 0.17f, -0.02f, 0.02f, Hold.Up with { Fingers = V(-0.6f, 0.12f, 0.78f) }))
        .Keys(Rig.Hips, Ch.PX, (0, 0.022f), (0.5f, 0.028f)).Set(Rig.Hips, Ch.RZ, 0.03f).Set(Rig.Spine, Ch.RZ, -0.04f)
        .Set(Rig.Neck, Ch.RX, 0.26f).Keys(Rig.Head, Ch.RX, (0, 0.30f), (0.45f, 0.34f), (0.9f, 0.31f)).Set(Rig.Head, Ch.RZ, 0.05f)
        .Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.2f, -0.05f), (0.25f, 0.05f), (0.45f, -0.05f), (0.5f, 0.05f), (0.7f, -0.05f), (0.75f, 0.05f), (0.95f, -0.05f));

    static readonly Hold BehindHead = new(V(-0.75f, 0.5f, -0.4f), V(-0.3f, 0.1f, 0.95f), V(1, 0.2f, 0.1f), Fist.Relaxed);
    /// <summary>Back in the chair, the hands behind the head.</summary>
    static Clip SitBack() => Once("sit back", 3.2f).To(Rig.Spine, Ch.RX, -0.34f, 0.28f, 0.74f).To(Rig.Chest, Ch.RX, -0.12f, 0.28f, 0.74f).To(Rig.Head, Ch.RX, -0.1f, 0.3f, 0.74f).Keys(Rig.Head, Ch.RY, (0, 0), (0.4f, 0.1f), (0.7f, -0.08f), (1, 0))
        .Reach(L, Space.Lips, 0.3f, 0.72f, S(0.2f, 0.15f, 0.07f, -0.13f, BehindHead), S(0.6f, 0.15f, 0.075f, -0.13f, BehindHead))
        .Reach(R, Space.Lips, 0.3f, 0.72f, S(0.2f, 0.15f, 0.07f, -0.13f, BehindHead), S(0.6f, 0.15f, 0.075f, -0.13f, BehindHead));

    static Clip[] Home() => [LiftReceiver(), HangUp(), ThrowCover(), ReadLow()];
}
