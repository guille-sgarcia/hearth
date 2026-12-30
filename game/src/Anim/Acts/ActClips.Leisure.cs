using System.Numerics;

namespace Hearth.Anim;

/// <summary>About the house and out on the Green: a dance, a few exercises on the spot, chess, a picnic on a blanket, planting on the knees.</summary>
public static partial class ActClips
{
    // ---- dancing: the weight goes over the foot that stands, the hips and the chest turn against each other ----------------

    static readonly Hold Easy = new(V(-0.3f, -0.1f, 0.95f), V(-0.9f, -0.35f, -0.1f), V(0.7f, -0.6f, -0.5f));
    /// <summary>A step out to the side and the other foot brought to it with a tap, and back; the arms swung low across.</summary>
    static Clip DanceStep() => Loop("dance step", 2)
        .Keys(Rig.Hips, Ch.PX, (0, 0.11f), (0.25f, 0.09f), (0.5f, -0.11f), (0.75f, -0.09f)).Keys(Rig.Hips, Ch.PY, (0, -0.03f), (0.125f, -0.075f), (0.25f, -0.03f), (0.375f, -0.08f), (0.5f, -0.03f), (0.625f, -0.075f), (0.75f, -0.03f), (0.875f, -0.08f))
        .Keys(Rig.Hips, Ch.RY, (0, 0.20f), (0.5f, -0.20f)).Keys(Rig.Chest, Ch.RY, (0, -0.34f), (0.5f, 0.34f)).Keys(Rig.Hips, Ch.RZ, (0, 0.06f), (0.5f, -0.06f)).Keys(Rig.Spine, Ch.RZ, (0, -0.12f), (0.5f, 0.12f))
        .Keys(Rig.FootL, Ch.PX, (0, 0.13f), (0.3f, 0.13f), (0.5f, -0.04f), (0.7f, -0.04f)).Keys(Rig.FootL, Ch.PY, (0, 0), (0.3f, 0), (0.42f, 0.07f), (0.5f, 0.015f), (0.7f, 0.015f), (0.85f, 0.06f))
        .Keys(Rig.FootR, Ch.PX, (0, 0.04f), (0.2f, 0.04f), (0.5f, -0.13f), (0.8f, -0.13f)).Keys(Rig.FootR, Ch.PY, (0, 0.015f), (0.2f, 0.015f), (0.35f, 0.06f), (0.5f, 0), (0.8f, 0), (0.92f, 0.07f))
        .Keys(Rig.FootR, Ch.RX, (0, 0.4f), (0.2f, 0.4f), (0.5f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.RX, (0, 0), (0.3f, 0), (0.5f, 0.4f), (0.7f, 0.4f))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.125f, 0.07f), (0.25f, 0), (0.375f, 0.07f), (0.5f, 0), (0.625f, 0.07f), (0.75f, 0), (0.875f, 0.07f)).Keys(Rig.Head, Ch.RY, (0, 0.18f), (0.5f, -0.18f))
        .Hand(L, Space.Chest, S(0, 0.20f, -0.20f, 0.14f, Easy), S(0.25f, 0.14f, -0.24f, 0.22f, Easy), S(0.5f, -0.10f, -0.15f, 0.27f, Easy), S(0.75f, 0.06f, -0.22f, 0.24f, Easy))
        .Hand(R, Space.Chest, S(0, -0.10f, -0.15f, 0.27f, Easy), S(0.25f, 0.06f, -0.22f, 0.24f, Easy), S(0.5f, 0.20f, -0.20f, 0.14f, Easy), S(0.75f, 0.14f, -0.24f, 0.22f, Easy));

    /// <summary>Down in the knees on both feet, hips one way and elbows the other, sinking and rising over four beats.</summary>
    static Clip DanceTwist() => Loop("dance twist", 2)
        .Keys(Rig.Hips, Ch.PY, (0, -0.06f), (0.25f, -0.10f), (0.5f, -0.17f), (0.75f, -0.11f)).Keys(Rig.Hips, Ch.PZ, (0, -0.02f), (0.5f, -0.07f))
        .Keys(Rig.Hips, Ch.RY, (0, 0.42f), (0.25f, -0.42f), (0.5f, 0.42f), (0.75f, -0.42f)).Keys(Rig.Chest, Ch.RY, (0, -0.62f), (0.25f, 0.62f), (0.5f, -0.62f), (0.75f, 0.62f)).Keys(Rig.Spine, Ch.RX, (0, 0.05f), (0.5f, 0.17f)).Keys(Rig.Head, Ch.RY, (0, 0.16f), (0.25f, -0.16f), (0.5f, 0.16f), (0.75f, -0.16f)).Keys(Rig.Head, Ch.RX, (0, -0.02f), (0.5f, -0.10f))
        .Set(Rig.FootL, Ch.PX, 0.03f).Set(Rig.FootR, Ch.PX, -0.03f).Keys(Rig.FootL, Ch.RX, (0, 0.22f), (0.25f, 0.04f), (0.5f, 0.22f), (0.75f, 0.04f)).Keys(Rig.FootR, Ch.RX, (0, 0.04f), (0.25f, 0.22f), (0.5f, 0.04f), (0.75f, 0.22f))
        .Hand(L, Space.Chest, S(0, 0.08f, -0.18f, 0.25f, Easy), S(0.25f, 0.10f, -0.11f, 0.22f, Easy), S(0.5f, 0.08f, -0.18f, 0.25f, Easy), S(0.75f, 0.10f, -0.11f, 0.22f, Easy))
        .Hand(R, Space.Chest, S(0, 0.10f, -0.11f, 0.22f, Easy), S(0.25f, 0.08f, -0.18f, 0.25f, Easy), S(0.5f, 0.10f, -0.11f, 0.22f, Easy), S(0.75f, 0.08f, -0.18f, 0.25f, Easy));

    /// <summary>One arm up in the air and the hip out under it, the other hand low; then the other side.</summary>
    static Clip DanceSwing() => Loop("dance swing", 4)
        .Keys(Rig.Hips, Ch.PX, (0, 0.08f), (0.125f, 0.05f), (0.25f, 0.09f), (0.375f, 0.05f), (0.5f, -0.08f), (0.625f, -0.05f), (0.75f, -0.09f), (0.875f, -0.05f)).Keys(Rig.Hips, Ch.PY, (0, -0.02f), (0.125f, -0.07f), (0.25f, -0.02f), (0.375f, -0.07f), (0.5f, -0.02f), (0.625f, -0.07f), (0.75f, -0.02f), (0.875f, -0.07f))
        .Keys(Rig.Hips, Ch.RZ, (0, 0.09f), (0.25f, 0.10f), (0.5f, -0.09f), (0.75f, -0.10f)).Keys(Rig.Spine, Ch.RZ, (0, -0.15f), (0.25f, -0.17f), (0.5f, 0.15f), (0.75f, 0.17f)).Keys(Rig.Chest, Ch.RY, (0, 0.14f), (0.25f, 0.18f), (0.5f, -0.14f), (0.75f, -0.18f))
        .Keys(Rig.FootR, Ch.RX, (0, 0.35f), (0.3f, 0.35f), (0.5f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.RX, (0, 0), (0.3f, 0), (0.5f, 0.35f), (0.8f, 0.35f))
        .Hand(L, Space.Chest, S(0, 0.10f, 0.30f, 0.10f, High), S(0.125f, 0.14f, 0.22f, 0.14f, High), S(0.25f, 0.08f, 0.31f, 0.10f, High), S(0.38f, 0.14f, 0.12f, 0.20f, Easy), S(0.55f, 0.14f, -0.24f, 0.18f, Easy), S(0.80f, 0.12f, -0.22f, 0.20f, Easy))
        .Hand(R, Space.Chest, S(0.05f, 0.14f, -0.24f, 0.18f, Easy), S(0.30f, 0.12f, -0.22f, 0.20f, Easy), S(0.5f, 0.10f, 0.30f, 0.10f, High), S(0.625f, 0.14f, 0.22f, 0.14f, High), S(0.75f, 0.08f, 0.31f, 0.10f, High), S(0.88f, 0.14f, 0.12f, 0.20f, Easy))
        .Keys(Rig.Head, Ch.RZ, (0, 0.08f), (0.5f, -0.08f)).Keys(Rig.Head, Ch.RX, (0, -0.10f), (0.125f, 0), (0.25f, -0.10f), (0.5f, -0.10f), (0.625f, 0), (0.75f, -0.10f));

    // ---- on the spot -----------------------------------------------------------------------------

    static readonly Hold ByThigh = Side with { Fingers = V(0.25f, -0.95f, 0.15f), Palm = V(-0.95f, -0.25f, 0) };
    /// <summary>Feet out and arms up over the head, feet in and arms down; the knees take each landing.</summary>
    static Clip StarJumps() => Loop("star jumps", 1.3f)
        .Keys(Rig.Hips, Ch.PY, (0, -0.07f), (0.14f, 0.0f), (0.25f, 0.04f), (0.38f, -0.03f), (0.5f, -0.10f), (0.64f, -0.02f), (0.75f, 0.03f), (0.88f, -0.02f)).Keys(Rig.Spine, Ch.RX, (0, 0.08f), (0.25f, 0), (0.5f, 0.06f), (0.75f, 0))
        .Keys(Rig.FootL, Ch.PX, (0, 0), (0.12f, 0.02f), (0.42f, 0.19f), (0.62f, 0.17f), (0.92f, 0)).Keys(Rig.FootR, Ch.PX, (0, 0), (0.12f, -0.02f), (0.42f, -0.19f), (0.62f, -0.17f), (0.92f, 0))
        .Keys(Rig.FootL, Ch.PY, (0, 0), (0.1f, 0), (0.25f, 0.07f), (0.40f, 0), (0.6f, 0), (0.75f, 0.07f), (0.90f, 0)).Keys(Rig.FootR, Ch.PY, (0, 0), (0.1f, 0), (0.25f, 0.07f), (0.40f, 0), (0.6f, 0), (0.75f, 0.07f), (0.90f, 0))
        .Keys(Rig.FootL, Ch.RX, (0, 0.05f), (0.25f, 0.4f), (0.45f, 0.05f), (0.75f, 0.4f)).Keys(Rig.FootR, Ch.RX, (0, 0.05f), (0.25f, 0.4f), (0.45f, 0.05f), (0.75f, 0.4f))
        .Hand(L, Space.Chest, S(0, 0.10f, -0.40f, 0.06f, ByThigh), S(0.25f, 0.42f, 0.0f, 0.05f, Side), S(0.5f, 0.12f, 0.36f, 0.05f, High), S(0.75f, 0.42f, 0.0f, 0.05f, Side))
        .Hand(R, Space.Chest, S(0, 0.10f, -0.40f, 0.06f, ByThigh), S(0.25f, 0.42f, 0.0f, 0.05f, Side), S(0.5f, 0.12f, 0.36f, 0.05f, High), S(0.75f, 0.42f, 0.0f, 0.05f, Side));

    // ---- chess: the board 0.73 high, its middle 0.52 ahead -----------------------------------------------------------------

    static readonly Hold OnEdge = Hold.Down with { Fingers = V(-0.35f, -0.15f, 0.9f) };
    static Clip PonderBoard() => Loop("ponder board", 7)
        .Keys(Rig.Hips, Ch.PX, (0, 0.02f), (0.5f, -0.02f)).Set(Rig.Hips, Ch.PZ, -0.05f).Set(Rig.Spine, Ch.RX, 0.26f).Set(Rig.Chest, Ch.RX, 0.10f).Keys(Rig.Head, Ch.RX, (0, 0.22f), (0.4f, 0.28f), (0.7f, 0.20f)).Keys(Rig.Head, Ch.RY, (0, 0.14f), (0.3f, -0.12f), (0.6f, 0.02f), (0.8f, 0.14f)).Keys(Rig.Head, Ch.RZ, (0, 0.05f), (0.5f, -0.07f))
        .Hand(L, Space.Top, S(0, 0.24f, 0.075f, 0.24f, OnEdge))
        .Hand(R, Space.Lips, S(0, 0.05f, -0.13f, 0.055f, Chin), S(0.5f, 0.045f, -0.125f, 0.057f, Chin));

    static readonly Hold Pinch = new(V(-0.12f, -0.62f, 0.78f), V(-0.35f, -0.68f, -0.62f), V(0.7f, -0.3f, -0.5f), Fist.Grip);
    /// <summary>A hand out over the board, hovering; a man taken by the head, over in a bow and set down; looked at.</summary>
    static Clip MoveAPiece() => Lent(Loop("move a piece", 4.4f), 0.30f, 0.66f)
        .Set(Rig.Hips, Ch.PZ, -0.05f).Keys(Rig.Spine, Ch.RX, (0, 0.26f), (0.3f, 0.32f), (0.62f, 0.42f), (0.85f, 0.28f)).Set(Rig.Chest, Ch.RX, 0.10f).Keys(Rig.Chest, Ch.RY, (0, 0), (0.6f, 0.14f), (0.9f, 0)).Keys(Rig.Head, Ch.RX, (0, 0.2f), (0.6f, 0.12f), (0.9f, 0.22f))
        .Hand(L, Space.Top, S(0, 0.24f, 0.075f, 0.24f, OnEdge))
        .Hand(R, Space.Top, S(0, 0.13f, 0.26f, 0.22f, Pinch), S(0.14f, 0.05f, 0.24f, 0.27f, Pinch), S(0.28f, 0.09f, 0.155f, 0.27f, Pinch), S(0.33f, 0.09f, 0.155f, 0.27f, Pinch), S(0.48f, 0.05f, 0.26f, 0.34f, Pinch), S(0.62f, 0.03f, 0.155f, 0.42f, Pinch), S(0.67f, 0.03f, 0.155f, 0.42f, Pinch), S(0.82f, 0.10f, 0.25f, 0.30f, Pinch));

    static Clip Lent(Clip clip, float has, float lets) { clip.Has = has; clip.Lets = lets; return clip; }

    // ---- on the Green ----------------------------------------------------------------------------

    static readonly Hold OnGrass = new(V(0.35f, -0.25f, -0.9f), V(0, -0.97f, 0.2f), V(0.7f, -0.2f, -0.5f), Fist.Flat);
    const float Rump = 0.125f;
    /// <summary>Down onto a blanket: a crouch, a hand to the ground behind, the seat down by it and the feet drawn round. (Getting up is this backwards.)</summary>
    static Clip DownOnTheGrass() => Step("down on the grass", 1.5f)
        .Borne(Bear.Limbs, new Put(0, 0, 1, 0), new Put(0.3f, 0, 0.74f, -0.08f, 0.40f), new Put(0.56f, 0, 0.40f, -0.12f, 0.34f), new Put(0.8f, 0.03f, 0.16f, -0.06f, 0.02f), new Put(1, 0, Rump, 0, -0.14f))
        .Foot(L, true, new Put(0, 0.10f, 0, 0.08f), new Put(0.55f, 0.11f, 0, 0.08f, 0.25f), new Put(0.68f, 0.12f, 0.04f, 0.18f, 0.1f), new Put(0.82f, 0.13f, 0.02f, 0.38f), new Put(1, 0.13f, 0, 0.47f))
        .Foot(R, true, new Put(0, 0.10f, 0, 0.08f), new Put(0.66f, 0.11f, 0, 0.08f, 0.35f), new Put(0.80f, 0.12f, 0.04f, 0.20f, 0.1f), new Put(1, 0.12f, 0, 0.40f))
        .Hand(L, Space.Mat, S(0, 0.24f, 0.78f, 0.06f, Easy), S(0.4f, 0.32f, 0.36f, -0.10f, OnGrass), S(0.58f, 0.30f, 0.055f, -0.24f, OnGrass), S(1, 0.27f, 0.055f, -0.26f, OnGrass))
        .Hand(R, Space.Mat, S(0, 0.24f, 0.78f, 0.06f, Easy), S(0.45f, 0.14f, 0.56f, 0.28f, Easy), S(1, 0.12f, 0.46f, 0.26f, Easy))
        .Keys(Rig.Spine, Ch.RX, (0, 0), (0.4f, 0.30f), (0.8f, 0.18f), (1, 0.02f)).Keys(Rig.Head, Ch.RX, (0, 0), (0.4f, -0.1f), (1, 0));

    static Clip OnBlanket(this Clip c, float pitch) => c
        .Borne(Bear.Limbs, new Put(0, 0, Rump, 0, pitch), new Put(0.5f, 0.008f, Rump, 0, pitch + 0.03f))
        .Foot(L, true, new Put(0, 0.13f, 0, 0.47f), new Put(0.5f, 0.13f, 0, 0.47f, -0.12f)).Foot(R, true, new Put(0, 0.12f, 0, 0.40f));

    static Clip PicnicSip() => Loop("picnic sip", 7).OnBlanket(-0.14f)
        .Keys(Rig.Head, Ch.RY, (0, 0.25f), (0.4f, -0.22f), (0.7f, -0.1f)).Keys(Rig.Head, Ch.RX, (0, 0), (0.5f, 0.05f)).Keys(Rig.Spine, Ch.RX, (0, 0.02f), (0.5f, 0.05f)).Keys(Rig.Chest, Ch.RY, (0, 0.06f), (0.5f, -0.06f))
        .Hand(L, Space.Mat, S(0, 0.27f, 0.055f, -0.26f, OnGrass))
        .Hand(R, Space.Chest, S(0, 0.0f, -0.17f, 0.25f, Cup), S(0.5f, 0.0f, -0.155f, 0.26f, Cup));

    /// <summary>The legs out along the blanket, a bowl over the lap.</summary>
    static Clip PicnicEat() => Loop("picnic eat", 5)
        .Borne(Bear.Limbs, new Put(0, 0, Rump, 0, 0.02f), new Put(0.5f, 0.008f, Rump, 0, 0.05f)).Foot(L, true, new Put(0, 0.11f, 0.05f, 0.80f, -0.7f), new Put(0.5f, 0.12f, 0.05f, 0.80f, -0.85f)).Foot(R, true, new Put(0, 0.10f, 0.05f, 0.74f, -0.75f))
        .Set(Rig.Spine, Ch.RX, 0.14f).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.5f, 0.05f)).Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.5f, 0.2f), (0.8f, -0.05f))
        .Hand(L, Space.Chest, S(0, -0.02f, -0.2f, 0.25f, Bowl), S(0.5f, -0.02f, -0.19f, 0.255f, Bowl))
        .Hand(R, Space.Other, S(0, 0.16f, 0.09f, 0.02f, Steady), S(0.3f, 0.15f, 0.06f, 0.035f, Steady), S(0.6f, 0.16f, 0.085f, 0.03f, Steady));

    /// <summary>One foot back and that knee down, then the other beside it, a hand to the edge of the bed.</summary>
    static Clip KneelDown() => Step("kneel down", 1.2f)
        .Borne(Bear.Limbs, new Put(0, 0, 1, 0), new Put(0.3f, 0, 0.86f, -0.10f, 0.12f), new Put(0.62f, 0, 0.60f, -0.04f, 0.14f), new Put(0.85f, 0, 0.53f, 0, 0.12f), new Put(1, 0, 0.525f, 0, 0.16f))
        .Foot(R, true, new Put(0, 0.10f, 0, 0.08f), new Put(0.12f, 0.10f, 0.03f, 0.0f, 0.4f), new Put(0.32f, 0.10f, 0.02f, -0.36f, 1.0f), new Put(0.6f, 0.10f, 0.0f, -0.42f, 1.2f), new Put(1, 0.10f, 0.0f, -0.42f, 1.2f))
        .Foot(L, true, new Put(0, 0.10f, 0, 0.08f), new Put(0.6f, 0.10f, 0, 0.08f, 0.15f), new Put(0.74f, 0.11f, 0.05f, -0.08f, 0.8f), new Put(0.95f, 0.10f, 0, -0.42f, 1.2f), new Put(1, 0.10f, 0, -0.42f, 1.2f))
        .Hand(L, Space.Floor, S(0, 0.24f, 0.80f, 0.08f, Easy), S(0.55f, 0.24f, 0.32f, 0.34f, Hold.Flat), S(1, 0.22f, 0.29f, 0.36f, Hold.Flat))
        .Hand(R, Space.Chest, S(0, 0.04f, -0.26f, 0.16f, Trowel), S(1, 0.02f, -0.24f, 0.26f, Trowel))
        .Keys(Rig.Spine, Ch.RX, (0, 0.05f), (0.6f, 0.26f), (1, 0.28f)).Keys(Rig.Head, Ch.RX, (0, 0.1f), (1, 0.12f));

    static Clip OnKnees(this Clip c, float pitch, float work) => c
        .Borne(Bear.Limbs, new Put(0, 0, 0.525f, 0, pitch), new Put(0.4f, 0, 0.515f, -0.01f, pitch + work))
        .Foot(L, true, new Put(0, 0.10f, 0, -0.42f, 1.2f)).Foot(R, true, new Put(0, 0.10f, 0, -0.42f, 1.2f));

    /// <summary>The trowel into the soil, levered back and the earth turned over beside the hole.</summary>
    static Clip DigKneeling() => Loop("dig kneeling", 2.4f).OnKnees(0.20f, 0.10f)
        .Keys(Rig.Spine, Ch.RX, (0, 0.30f), (0.32f, 0.42f), (0.7f, 0.30f)).Set(Rig.Chest, Ch.RX, 0.12f).Keys(Rig.Chest, Ch.RY, (0, 0), (0.32f, 0.10f), (0.72f, -0.10f)).Keys(Rig.Head, Ch.RX, (0, 0.05f), (0.4f, 0.0f))
        .Hand(R, Space.Top, S(0, 0.10f, 0.37f, 0.40f, Trowel), S(0.26f, 0.05f, 0.255f, 0.46f, Trowel), S(0.36f, 0.05f, 0.235f, 0.47f, Trowel), S(0.52f, 0.06f, 0.29f, 0.40f, Trowel), S(0.72f, 0.18f, 0.31f, 0.38f, Trowel))
        .Hand(L, Space.Top, S(0, 0.20f, 0.07f, 0.36f, Hold.Flat), S(0.5f, 0.20f, 0.07f, 0.365f, Hold.Flat));

    static readonly Hold Firming = new(V(-0.35f, -0.35f, 0.87f), V(-0.55f, -0.8f, -0.2f), V(0.8f, -0.4f, -0.3f), Fist.Flat);
    /// <summary>Both hands about a seedling: the earth drawn in to it and pressed down, a pat or two.</summary>
    static Clip SetSeedling() => Loop("set seedling", 2.8f).OnKnees(0.26f, 0.06f)
        .Keys(Rig.Spine, Ch.RX, (0, 0.36f), (0.4f, 0.44f), (0.6f, 0.38f), (0.75f, 0.44f)).Set(Rig.Chest, Ch.RX, 0.14f).Keys(Rig.Head, Ch.RX, (0, 0.06f), (0.5f, 0.0f)).Keys(Rig.Head, Ch.RZ, (0, 0.06f), (0.5f, -0.05f))
        .Hand(L, Space.Top, S(0, 0.17f, 0.10f, 0.40f, Firming), S(0.3f, 0.075f, 0.075f, 0.42f, Firming), S(0.45f, 0.075f, 0.06f, 0.42f, Firming), S(0.58f, 0.08f, 0.13f, 0.41f, Firming), S(0.72f, 0.075f, 0.06f, 0.42f, Firming), S(0.86f, 0.12f, 0.13f, 0.40f, Firming))
        .Hand(R, Space.Top, S(0, 0.17f, 0.10f, 0.40f, Firming), S(0.3f, 0.075f, 0.075f, 0.42f, Firming), S(0.45f, 0.075f, 0.06f, 0.42f, Firming), S(0.60f, 0.08f, 0.13f, 0.41f, Firming), S(0.75f, 0.075f, 0.06f, 0.42f, Firming), S(0.88f, 0.12f, 0.13f, 0.40f, Firming));

    // ---- a lamp ----------------------------------------------------------------------------------

    static readonly Hold AtSwitch = Stick(V(-0.75f, 0.5f, 0), V(-0.25f, 0.1f, 0.95f));
    /// <summary>A hand to the lamp's switch, at the height it is (<see cref="Space.Top"/>), a quarter turn and back.</summary>
    static Clip SwitchLamp() => Once("switch lamp", 1.25f).To(Rig.Spine, Ch.RX, 0.12f, 0.42f, 0.66f).To(Rig.Chest, Ch.RY, 0.16f, 0.42f, 0.66f).To(Rig.Head, Ch.RX, 0.06f)
        .Reach(R, Space.Top, 0.42f, 0.68f, S(0.2f, 0.04f, 0, 0.36f, AtSwitch), S(0.52f, 0.03f, 0, 0.38f, AtSwitch), S(0.62f, 0.03f, 0, 0.38f, AtSwitch with { Palm = V(-0.6f, -0.7f, 0.1f) }));

    static Clip[] Leisure() => [DanceStep(), DanceTwist(), StarJumps(), PonderBoard(), MoveAPiece(), DownOnTheGrass(), PicnicSip(), PicnicEat(), KneelDown(), DigKneeling(), SetSeedling(), SwitchLamp()];
}
