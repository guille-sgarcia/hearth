using System.Numerics;

namespace Hearth.Anim;

/// <summary>
/// Work at pieces that have doors: each step gone through once (<see cref="Clip.Stays"/>), the hands where the grips and the
/// openings are (art/fittings/kitchen.py and build.py; metres from where <see cref="Station"/> stands the body), the doors
/// moved with them by <see cref="Answers"/>.
/// </summary>
public static partial class ActClips
{
    static Clip Step(string name, float seconds, float has = 0, float lets = 1) => new() { Name = name, Seconds = seconds, Loop = true, Stays = true, Has = has, Lets = lets };

    // The door of a machine under a top: hung on their left, its grip at 0.107 to the right, 0.44 high, 0.50 ahead.
    static readonly Hold OnGrip = Stick(V(0, 1, 0), V(0.1f, -0.1f, 1), V(0.5f, -0.6f, -0.6f));
    static readonly Hold Pushing = new(V(0.1f, 0.55f, 0.8f), V(-0.35f, -0.4f, 0.85f), V(0.6f, -0.7f, -0.4f), Fist.Flat);
    static Clip Down(this Clip c, params (float T, float V)[] deep)
    {
        (float, float)[] By(float k, float o = 0) { var made = new (float, float)[deep.Length]; for (int i = 0; i < made.Length; i++) made[i] = (deep[i].T, deep[i].V * k + o); return made; }
        return c.Keys(Rig.Hips, Ch.PY, By(-0.34f)).Keys(Rig.Hips, Ch.PZ, By(-0.13f)).Keys(Rig.Hips, Ch.RX, By(0.38f)).Keys(Rig.Spine, Ch.RX, By(0.36f, 0.04f)).Keys(Rig.Chest, Ch.RX, By(0.14f)).Keys(Rig.Neck, Ch.RX, By(-0.2f)).Keys(Rig.Head, Ch.RX, By(-0.14f, 0.08f));
    }

    static Clip OpenDrum() => Step("open drum", 1.0f).Down((0, 0.62f), (0.25f, 0.9f), (0.75f, 0.72f), (1, 0.7f))
        .Hand(R, Space.Floor, With(0, default, 0.107f, 0.45f, 0.48f, OnGrip), With(0.26f, default, 0.107f, 0.45f, 0.49f, OnGrip), With(0.62f, default, -0.02f, 0.47f, 0.24f, OnGrip), S(1, 0.12f, 0.62f, 0.22f, Loose))
        .Hand(L, Space.Chest, S(0, -0.02f, -0.22f, 0.20f, Hold.Across), S(1, -0.02f, -0.24f, 0.21f, Hold.Across));
    static readonly Hold Hugged = new(V(-0.25f, -0.15f, 0.95f), V(-0.95f, 0.15f, -0.2f), V(0.85f, -0.6f, -0.3f));
    static Clip FillDrum() => Step("fill drum", 1.8f, 0, 0.44f).Down((0, 0.62f), (0.32f, 0.98f), (0.42f, 1), (0.56f, 0.86f), (0.70f, 1), (1, 0.75f)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.4f, 0.16f), (0.75f, 0.12f), (1, 0))
        .Hand(L, Space.Floor, S(0, 0.23f, 0.72f, 0.20f, Hugged), S(0.3f, 0.21f, 0.48f, 0.40f, Hugged), S(0.42f, 0.17f, 0.46f, 0.44f, Pushing), S(0.56f, 0.18f, 0.50f, 0.34f, Pushing), S(0.70f, 0.17f, 0.49f, 0.43f, Pushing), S(1, 0.24f, 0.58f, 0.22f, Loose))
        .Hand(R, Space.Floor, S(0, 0.05f, 0.72f, 0.20f, Hugged), S(0.3f, 0.02f, 0.48f, 0.40f, Hugged), S(0.42f, 0.0f, 0.47f, 0.42f, Pushing), S(0.56f, 0.0f, 0.47f, 0.35f, Pushing), S(0.70f, 0.0f, 0.47f, 0.41f, Pushing), S(1, 0.06f, 0.60f, 0.22f, Loose));
    static Clip EmptyDrum() => Step("empty drum", 1.6f, 0.36f).Down((0, 0.8f), (0.3f, 1), (0.42f, 1), (0.8f, 0.45f), (1, 0.4f)).Keys(Rig.Chest, Ch.RY, (0, 0.05f), (0.3f, 0.18f), (0.7f, 0))
        .Hand(L, Space.Floor, S(0, 0.20f, 0.52f, 0.30f, Pushing), S(0.28f, 0.17f, 0.46f, 0.45f, Hugged), S(0.40f, 0.17f, 0.46f, 0.45f, Hugged), S(0.62f, 0.21f, 0.60f, 0.28f, Hugged), S(1, 0.23f, 0.84f, 0.19f, Hugged))
        .Hand(R, Space.Floor, S(0, 0.0f, 0.52f, 0.30f, Pushing), S(0.28f, 0.0f, 0.46f, 0.43f, Hugged), S(0.40f, 0.0f, 0.46f, 0.43f, Hugged), S(0.62f, 0.03f, 0.60f, 0.28f, Hugged), S(1, 0.05f, 0.84f, 0.19f, Hugged));
    static Clip ShutDrum() => Step("shut drum", 0.95f).Down((0, 0.66f), (0.35f, 0.66f), (0.8f, 0.92f), (1, 0.62f)).Keys(Rig.Chest, Ch.RY, (0, 0.25f), (0.4f, 0.0f), (0.85f, -0.38f))
        .Hand(L, Space.Floor, S(0, 0.40f, 0.52f, 0.12f, Pushing), S(0.22f, 0.40f, 0.48f, 0.12f, Pushing), S(0.5f, 0.12f, 0.47f, 0.16f, Pushing), S(0.84f, -0.06f, 0.46f, 0.39f, Pushing), S(1, -0.02f, 0.52f, 0.32f, Pushing))
        .Hand(R, Space.Chest, S(0, 0.0f, -0.24f, 0.2f, Hold.Across), S(1, 0.0f, -0.22f, 0.2f, Hold.Across));
    static readonly Hold Dial = Stick(V(-0.9f, 0.4f, 0), V(-0.1f, 0, 1)), DialTurned = Stick(V(-0.35f, 0.94f, 0), V(-0.1f, 0, 1));
    /// <summary>The middle of the knob on the front panel, ahead of where they stand.</summary>
    const float DialAt = 0.527f;
    static Clip SetDial() => Step("set dial", 1.0f).Keys(Rig.Spine, Ch.RX, (0, 0.16f), (0.3f, 0.32f), (0.66f, 0.32f), (1, 0.1f)).Keys(Rig.Chest, Ch.RY, (0, 0.1f), (0.3f, 0.34f), (0.66f, 0.34f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0.22f), (0.6f, 0.26f), (1, 0.12f)).Keys(Rig.Hips, Ch.PZ, (0, 0.02f), (0.3f, 0.15f), (0.68f, 0.15f), (1, 0))
        .Hand(R, Space.Floor, S(0, 0.02f, 0.80f, 0.34f, Dial), With(0.3f, default, -0.10f, 0.806f, DialAt, Dial), With(0.38f, default, -0.10f, 0.806f, DialAt, Dial), With(0.64f, default, -0.10f, 0.806f, DialAt, DialTurned), S(1, 0.10f, 0.84f, 0.26f, DialTurned));
    static readonly Hold UnderCloth = new(V(-0.5f, 0.05f, 0.87f), V(0, 0.99f, 0.05f), V(0.6f, -0.9f, 0)), OverCloth = new(V(-0.6f, 0, 0.8f), V(0, -0.99f, 0.05f), V(0.8f, -0.6f, 0), Fist.Flat);
    /// <summary>A towel over the left palm and forearm, one half brought over the other and smoothed down.</summary>
    static Clip FoldInHands() => Loop("fold in hands", 1.8f).Set(Rig.Head, Ch.RX, 0.24f).Set(Rig.Neck, Ch.RX, 0.08f).Keys(Rig.Spine, Ch.RX, (0, 0.03f), (0.5f, 0.07f))
        .Hand(L, Space.Chest, S(0, -0.04f, -0.27f, 0.24f, UnderCloth), S(0.5f, -0.05f, -0.26f, 0.25f, UnderCloth))
        .Hand(R, Space.Chest, S(0, 0.05f, -0.22f, 0.26f, OverCloth), S(0.25f, -0.02f, -0.13f, 0.27f, OverCloth), S(0.45f, -0.16f, -0.20f, 0.27f, OverCloth), S(0.65f, -0.02f, -0.205f, 0.27f, OverCloth), S(0.8f, 0.04f, -0.21f, 0.25f, OverCloth));

    // The tall door: hung on their right, its grip at 0.142 to the left, 1.01 high, 0.565 ahead.
    static readonly Hold Hollow = new(V(-0.2f, 0.05f, 0.97f), V(-0.35f, 0.9f, 0), V(0.5f, -0.8f, -0.4f));
    static Clip OpenFridge() => Step("open fridge", 1.0f).Keys(Rig.Spine, Ch.RX, (0, 0.10f), (0.25f, 0.18f), (0.65f, -0.03f), (1, 0.06f)).Keys(Rig.Hips, Ch.PZ, (0, 0), (0.25f, 0.05f), (0.65f, -0.08f), (1, -0.02f)).Keys(Rig.Chest, Ch.RY, (0, -0.12f), (0.25f, -0.16f), (0.65f, 0.22f), (1, 0)).Keys(Rig.Head, Ch.RX, (0, 0.1f), (1, 0.2f))
        .Hand(L, Space.Floor, With(0, default, 0.142f, 1.01f, 0.55f, OnGrip), With(0.24f, default, 0.142f, 1.01f, 0.565f, OnGrip), With(0.6f, default, 0.02f, 1.02f, 0.30f, OnGrip), S(1, 0.16f, 0.98f, 0.26f, Loose));
    static Clip TakeFromFridge() => Step("take from fridge", 1.5f, 0.36f).Keys(Rig.Hips, Ch.PZ, (0, 0), (0.33f, 0.13f), (0.62f, -0.03f), (0.86f, 0.09f), (1, 0.06f)).Keys(Rig.Hips, Ch.PY, (0, 0), (0.33f, -0.07f), (0.62f, 0)).Keys(Rig.Hips, Ch.RX, (0, 0.04f), (0.33f, 0.28f), (0.62f, 0.02f), (1, 0))
        .Keys(Rig.Spine, Ch.RX, (0, 0.08f), (0.33f, 0.40f), (0.62f, 0.04f), (0.86f, 0.20f), (1, 0.16f)).Keys(Rig.Chest, Ch.RX, (0, 0.03f), (0.33f, 0.14f), (0.62f, 0)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.33f, -0.18f), (0.62f, -0.12f), (0.84f, 0.32f), (1, 0.3f)).Keys(Rig.Head, Ch.RX, (0, 0.2f), (0.33f, 0.0f), (0.7f, 0.2f))
        .Hand(L, Space.Floor, S(0, 0.10f, 0.98f, 0.36f, Hollow), S(0.33f, 0.0f, 0.98f, 0.72f, Hollow), S(0.42f, 0.0f, 0.99f, 0.72f, Hollow), S(0.64f, 0.08f, 1.08f, 0.32f, Hollow), S(1, 0.12f, 1.10f, 0.26f, Hollow))
        .Hand(R, Space.Floor, S(0, 0.22f, 0.98f, 0.18f, Loose), S(0.4f, 0.34f, 1.02f, 0.24f, Pushing), S(0.6f, 0.42f, 1.04f, 0.24f, Pushing), S(0.8f, 0.34f, 1.04f, 0.42f, Pushing), S(0.96f, 0.20f, 1.04f, 0.52f, Pushing), S(1, 0.20f, 1.03f, 0.50f, Pushing));

    // The right leaf is half a cupboard wide. Follow its arc with the right hand
    // while the left takes a plate, then push the panel as the plate clears it.
    static Clip OpenCupboard() => Step("open cupboard", 1).Down((0, 0.12f), (0.25f, 0.62f), (0.72f, 0.44f), (1, 0.42f))
        .Hand(R, Space.Floor, S(0, 0.15f, 0.88f, 0.28f, Loose),
            With(0.25f, default, 0.056f, 0.71f, 0.52f, OnGrip), With(0.48f, default, 0.09f, 0.71f, 0.38f, OnGrip),
            With(0.65f, default, 0.27f, 0.71f, 0.25f, OnGrip), S(1, 0.44f, 0.78f, 0.25f, Pushing));
    static Clip TakeDish() => Step("take a dish", 1.5f, 0.36f).Down((0, 0.42f), (0.36f, 0.62f), (0.64f, 0.22f), (0.9f, 0.35f), (1, 0.12f))
        .Hand(L, Space.Floor, S(0, -0.12f, 0.89f, 0.26f, Hollow), S(0.34f, 0.13f, 0.82f, 0.62f, Hollow),
            S(0.43f, 0.13f, 0.86f, 0.60f, Hollow), S(0.64f, -0.08f, 0.94f, 0.30f, Hollow), S(1, -0.12f, 1.10f, 0.26f, Hollow))
        .Hand(R, Space.Floor, S(0, 0.44f, 0.78f, 0.25f, Pushing), S(0.60f, 0.43f, 0.80f, 0.25f, Pushing),
            S(0.8f, 0.26f, 0.80f, 0.30f, Pushing), S(0.96f, 0.14f, 0.82f, 0.51f, Pushing), S(1, 0.15f, 0.86f, 0.45f, Loose));

    static Clip[] Chores() => [OpenDrum(), FillDrum(), EmptyDrum(), ShutDrum(), SetDial(), FoldInHands(), OpenFridge(), TakeFromFridge(), OpenCupboard(), TakeDish()];
}
