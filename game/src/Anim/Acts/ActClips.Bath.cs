using System.Linq;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>Washing the whole body: the shower and the bath, and getting in and out of them. (Drawn as in <see cref="ActClips"/>.)</summary>
public static partial class ActClips
{
    static Clip Swayed(this Clip c, float across, float down = 0.012f) => c
        .Keys(Rig.Hips, Ch.PX, (0, across), (0.5f, -across)).Keys(Rig.Hips, Ch.PY, (0, -down), (0.25f, 0), (0.5f, -down), (0.75f, 0))
        .Keys(Rig.Hips, Ch.RZ, (0, across), (0.5f, -across)).Keys(Rig.Spine, Ch.RZ, (0, -across * 1.6f), (0.5f, across * 1.6f));

    /// <summary>Both hands deep in the hair, round and round, from the brow over the crown to the nape; the head goes with them.</summary>
    static Clip WashHair() => Loop("wash hair", 2.4f).Swayed(0.022f)
        .Keys(Rig.Neck, Ch.RX, (0, 0.10f), (0.5f, -0.04f)).Keys(Rig.Head, Ch.RX, (0, 0.12f), (0.5f, -0.12f)).Keys(Rig.Head, Ch.RZ, (0.1f, 0.08f), (0.6f, -0.08f))
        .Hand(L, Space.Lips, S(0, 0.115f, 0.17f, 0.0f, OnHair), S(0.17f, 0.15f, 0.13f, -0.05f, OnHair), S(0.34f, 0.12f, 0.185f, -0.07f, OnHair), S(0.5f, 0.125f, 0.12f, -0.12f, OnHair), S(0.67f, 0.15f, 0.08f, -0.09f, OnHair), S(0.84f, 0.145f, 0.14f, -0.04f, OnHair))
        .Hand(R, Space.Lips, S(0, 0.15f, 0.13f, -0.05f, OnHair), S(0.17f, 0.12f, 0.185f, -0.03f, OnHair), S(0.34f, 0.15f, 0.12f, -0.09f, OnHair), S(0.5f, 0.12f, 0.165f, -0.11f, OnHair), S(0.67f, 0.13f, 0.10f, -0.11f, OnHair), S(0.84f, 0.14f, 0.18f, -0.03f, OnHair));

    static readonly Hold OnArm = new(V(-0.92f, 0.1f, -0.3f), V(-0.2f, -0.5f, -0.85f), V(0.8f, -0.75f, 0.2f));
    /// <summary>One arm held out and rubbed down from the shoulder to the wrist and up again, then the other.</summary>
    static Clip ScrubArms(string name) => Loop(name, 3.6f)
        .Hand(L, Space.Chest, S(0, 0.02f, -0.12f, 0.34f, Hold.Down), S(0.2f, 0.02f, -0.10f, 0.36f, Hold.Down), S(0.4f, 0.0f, -0.13f, 0.33f, Hold.Down), S(0.5f, -0.22f, -0.11f, 0.20f, OnArm), S(0.7f, -0.2f, -0.15f, 0.33f, OnArm), S(0.88f, -0.24f, -0.08f, 0.17f, OnArm))
        .Hand(R, Space.Chest, S(0, -0.24f, -0.08f, 0.17f, OnArm), S(0.2f, -0.2f, -0.15f, 0.33f, OnArm), S(0.38f, -0.24f, -0.08f, 0.17f, OnArm), S(0.5f, 0.02f, -0.12f, 0.34f, Hold.Down), S(0.7f, 0.02f, -0.10f, 0.36f, Hold.Down), S(0.9f, 0.0f, -0.13f, 0.33f, Hold.Down))
        .Keys(Rig.Chest, Ch.RY, (0.05f, -0.10f), (0.4f, -0.10f), (0.55f, 0.10f), (0.9f, 0.10f)).Set(Rig.Head, Ch.RX, 0.14f).Keys(Rig.Head, Ch.RY, (0.05f, 0.14f), (0.4f, 0.14f), (0.55f, -0.14f), (0.9f, -0.14f));

    static readonly Hold OnFront = new(V(-0.9f, -0.2f, 0.1f), V(-0.1f, 0.05f, -1), V(0.9f, -0.6f, 0.1f), Fist.Flat);
    static readonly Hold OnThigh = new(V(-0.3f, -0.9f, 0.2f), V(-0.2f, -0.1f, -0.95f), V(0.9f, -0.3f, -0.2f), Fist.Flat);
    /// <summary>Round over the chest and the belly, then bent down to the thighs and up again.</summary>
    static Clip WashFront() => Loop("wash front", 4).Swayed(0.014f, 0)
        .Keys(Rig.Hips, Ch.PZ, (0.45f, 0), (0.7f, -0.07f), (0.95f, 0)).Keys(Rig.Hips, Ch.RX, (0.45f, 0), (0.7f, 0.22f), (0.95f, 0))
        .Keys(Rig.Spine, Ch.RX, (0, 0.03f), (0.45f, 0.05f), (0.7f, 0.42f), (0.95f, 0.05f)).Keys(Rig.Chest, Ch.RX, (0.45f, 0.02f), (0.7f, 0.18f), (0.95f, 0.02f)).Keys(Rig.Head, Ch.RX, (0, 0.16f), (0.7f, 0.06f))
        .Hand(R, Space.Chest, S(0, -0.12f, -0.10f, 0.19f, OnFront), S(0.12f, -0.22f, -0.17f, 0.19f, OnFront), S(0.24f, -0.12f, -0.26f, 0.19f, OnFront), S(0.36f, -0.05f, -0.17f, 0.18f, OnFront), S(0.55f, -0.04f, -0.36f, 0.18f, OnThigh), S(0.7f, -0.02f, -0.41f, 0.22f, OnThigh), S(0.85f, -0.05f, -0.33f, 0.18f, OnThigh))
        .Hand(L, Space.Chest, S(0, -0.10f, -0.26f, 0.18f, OnFront), S(0.12f, -0.05f, -0.19f, 0.18f, OnFront), S(0.24f, -0.10f, -0.11f, 0.19f, OnFront), S(0.36f, -0.17f, -0.20f, 0.19f, OnFront), S(0.55f, -0.04f, -0.33f, 0.18f, OnThigh), S(0.7f, -0.02f, -0.42f, 0.22f, OnThigh), S(0.85f, -0.05f, -0.36f, 0.18f, OnThigh));

    static readonly Hold Nape = new(V(-0.75f, -0.1f, -0.65f), V(-0.35f, -0.35f, 0.85f), V(0.45f, 0.75f, 0.5f));
    static readonly Hold Small = new(V(-0.95f, 0.15f, -0.2f), V(0, 0.1f, 1), V(0.9f, -0.2f, -0.6f), Fist.Flat);
    /// <summary>One hand over the shoulder to the nape, the other at the small of the back, the body turning between them.</summary>
    static Clip WashBack() => Loop("wash back", 2.6f).Swayed(0.02f)
        .Hand(R, Space.Lips, S(0, 0.10f, -0.03f, -0.13f, Nape), S(0.25f, 0.06f, -0.07f, -0.14f, Nape), S(0.5f, 0.11f, -0.06f, -0.13f, Nape), S(0.75f, 0.07f, -0.02f, -0.135f, Nape))
        .Hand(L, Space.Chest, S(0, -0.02f, -0.30f, -0.13f, Small), S(0.5f, -0.07f, -0.24f, -0.13f, Small))
        .Keys(Rig.Chest, Ch.RY, (0, 0.12f), (0.5f, 0.02f)).Keys(Rig.Neck, Ch.RX, (0, 0.14f), (0.5f, 0.18f)).Keys(Rig.Head, Ch.RZ, (0, 0.10f), (0.5f, 0.02f));

    static readonly Hold OverFace = new(V(-0.25f, 0.95f, -0.15f), V(-0.2f, -0.05f, -0.97f), V(0.7f, -0.9f, 0.3f), Fist.Flat);
    /// <summary>The face up into the water, the hands wiped down it and then pushed back over the wet hair.</summary>
    static Clip Rinse() => Loop("rinse", 3.4f)
        .Keys(Rig.Spine, Ch.RX, (0, -0.04f), (0.4f, -0.12f), (0.8f, -0.03f)).Keys(Rig.Neck, Ch.RX, (0, -0.10f), (0.4f, -0.18f), (0.8f, 0)).Keys(Rig.Head, Ch.RX, (0, -0.22f), (0.4f, -0.34f), (0.8f, -0.04f)).Keys(Rig.Head, Ch.RZ, (0.2f, 0.05f), (0.7f, -0.05f))
        .Keys(Rig.Hips, Ch.PX, (0, 0.018f), (0.5f, -0.018f))
        .Hand(L, Space.Lips, S(0, 0.06f, 0.07f, 0.075f, OverFace), S(0.16f, 0.06f, 0.0f, 0.08f, OverFace), S(0.3f, 0.07f, 0.08f, 0.07f, OverFace), S(0.46f, 0.10f, 0.19f, 0.0f, OnHair), S(0.62f, 0.10f, 0.19f, -0.10f, OnHair), S(0.76f, 0.11f, 0.08f, -0.13f, OnHair), S(0.9f, 0.14f, 0.05f, 0.01f, OnHair))
        .Hand(R, Space.Lips, S(0, 0.06f, 0.07f, 0.075f, OverFace), S(0.16f, 0.06f, 0.0f, 0.08f, OverFace), S(0.3f, 0.07f, 0.08f, 0.07f, OverFace), S(0.46f, 0.10f, 0.19f, 0.0f, OnHair), S(0.62f, 0.10f, 0.19f, -0.10f, OnHair), S(0.76f, 0.11f, 0.08f, -0.13f, OnHair), S(0.9f, 0.14f, 0.05f, 0.01f, OnHair));

    static readonly Hold Bottle = Stick(V(0.05f, 0.95f, 0.3f), V(-0.8f, 0.1f, -0.5f), V(0.8f, -0.8f, 0));
    static readonly Hold Flung = new(V(0.75f, 0.55f, 0.35f), V(-0.15f, 0.5f, 0.85f), V(0.5f, -0.8f, -0.3f), Fist.Open);
    /// <summary>A song into the shampoo, the free arm thrown out on the long notes.</summary>
    static Clip SingToTheBottle() => Loop("sing to the bottle", 2.8f).Swayed(0.035f, 0.02f)
        .Hand(R, Space.Lips, S(0, 0.035f, -0.12f, 0.085f, Bottle), S(0.5f, 0.03f, -0.115f, 0.08f, Bottle))
        .Hand(L, Space.Chest, S(0, 0.02f, -0.2f, 0.26f, Loose), S(0.3f, 0.2f, 0.02f, 0.27f, Flung), S(0.55f, 0.22f, 0.05f, 0.25f, Flung), S(0.8f, 0.0f, -0.16f, 0.27f, Loose))
        .Keys(Rig.Head, Ch.RX, (0, 0.05f), (0.45f, -0.18f), (0.8f, 0.03f)).Keys(Rig.Head, Ch.RZ, (0, 0.08f), (0.5f, -0.08f)).Keys(Rig.Chest, Ch.RY, (0, -0.06f), (0.45f, 0.12f));

    // ---- in and out ------------------------------------------------------------------------------

    static readonly Hold Grip = Stick(V(0, 1, 0.05f), V(-0.45f, 0, 0.9f));
    /// <summary>The left hand to a door's grip a little in from it, and the door brought round past the body.</summary>
    static Clip PullDoor() => Once("pull door", 0.95f).Keys(Rig.Spine, Ch.RX, (0, 0), (0.3f, 0.14f), (0.7f, 0), (1, 0)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.3f, -0.12f), (0.75f, 0.2f), (1, 0))
        .Reach(L, Space.Chest, 0.34f, 0.74f, S(0.2f, -0.05f, -0.34f, 0.40f, Grip), S(0.36f, -0.05f, -0.34f, 0.40f, Grip), S(0.74f, 0.24f, -0.31f, 0.24f, Grip));
    /// <summary>The door drawn to behind the body with the left hand.</summary>
    static Clip DrawDoorTo() => Once("draw door to", 0.95f).Keys(Rig.Chest, Ch.RY, (0, 0), (0.4f, 0.34f), (0.7f, 0.2f), (1, 0)).Keys(Rig.Head, Ch.RY, (0, 0), (0.4f, 0.4f), (0.7f, 0.2f), (1, 0))
        .Reach(L, Space.Chest, 0.36f, 0.7f, S(0.2f, 0.33f, -0.28f, 0.12f, Grip), S(0.4f, 0.33f, -0.28f, 0.10f, Grip), S(0.7f, 0.16f, -0.3f, 0.22f, Grip));
    /// <summary>The right hand to the mixer in the wall ahead, and a turn of the wrist.</summary>
    static Clip TurnTap() => Once("turn tap", 0.95f).To(Rig.Spine, Ch.RX, 0.12f).To(Rig.Head, Ch.RX, 0.14f)
        .Reach(R, Space.Chest, 0.34f, 0.7f, S(0.25f, -0.15f, -0.36f, 0.30f, Knife), S(0.45f, -0.15f, -0.36f, 0.30f, Knife), S(0.65f, -0.15f, -0.35f, 0.30f, Stick(V(-0.7f, 0.7f, 0), V(-0.12f, -0.05f, 1))));
    static readonly Hold Tuck = new(V(-0.85f, -0.35f, -0.1f), V(-0.1f, 0.1f, -0.98f), V(0.9f, -0.3f, 0.1f), Fist.Grip);
    /// <summary>The towel's end drawn across the chest and tucked in.</summary>
    static Clip TuckTowel() => Once("tuck towel", 1.2f).To(Rig.Head, Ch.RX, 0.18f).To(Rig.Neck, Ch.RX, 0.06f).Keys(Rig.Chest, Ch.RY, (0, 0), (0.3f, 0.1f), (0.65f, -0.04f), (1, 0))
        .Reach(R, Space.Chest, 0.3f, 0.74f, S(0.1f, 0.04f, -0.13f, 0.17f, Tuck), S(0.55f, -0.2f, -0.12f, 0.19f, Tuck), S(0.75f, -0.21f, -0.135f, 0.18f, Tuck))
        .Reach(L, Space.Chest, 0.3f, 0.74f, S(0.1f, -0.06f, -0.14f, 0.18f, Tuck), S(0.75f, -0.1f, -0.15f, 0.185f, Tuck));
    /// <summary>Head bent and to one side, both hands rubbing the wet hair quickly, over to the other side and shaken out.</summary>
    static Clip RubHairDry()
    {
        Stop[] Rub(float o) => Enumerable.Range(0, 7).Select(i => S(0.16f + i * 0.1f, 0.125f + 0.022f * ((i + o) % 2), 0.10f + 0.055f * ((i + o) % 2), -0.02f - 0.07f * ((i + o) % 2), OnHair)).ToArray();
        return Once("rub hair dry", 1.9f)
            .Keys(Rig.Neck, Ch.RX, (0, 0), (0.18f, 0.22f), (0.7f, 0.18f), (0.85f, -0.06f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0), (0.18f, 0.20f), (0.7f, 0.16f), (0.85f, -0.12f), (1, 0))
            .Keys(Rig.Head, Ch.RZ, (0, 0), (0.22f, 0.22f), (0.42f, 0.2f), (0.62f, -0.22f), (0.76f, -0.1f), (1, 0)).Keys(Rig.Head, Ch.RY, (0, 0), (0.7f, 0), (0.79f, 0.14f), (0.88f, -0.12f), (1, 0))
            .Keys(Rig.Spine, Ch.RX, (0, 0), (0.2f, 0.10f), (0.7f, 0.08f), (1, 0)).Keys(Rig.Hips, Ch.PX, (0, 0), (0.3f, 0.022f), (0.62f, -0.022f), (1, 0))
            .Reach(L, Space.Lips, 0.18f, 0.74f, Rub(0)).Reach(R, Space.Lips, 0.18f, 0.74f, Rub(1));
    }
    /// <summary>Arms drawn in and up for a quick turn on the spot: clothes changed.</summary>
    static Clip Whirl() => Once("whirl", 0.8f).Keys(Rig.Hips, Ch.PY, (0, 0), (0.2f, -0.05f), (0.5f, 0.0f), (0.8f, -0.03f), (1, 0)).To(Rig.Head, Ch.RX, -0.06f, 0.3f, 0.6f)
        .Reach(L, Space.Chest, 0.34f, 0.6f, S(0, -0.14f, -0.12f, 0.2f, Hold.Across)).Reach(R, Space.Chest, 0.34f, 0.6f, S(0, -0.12f, -0.16f, 0.18f, Hold.Across));
}
