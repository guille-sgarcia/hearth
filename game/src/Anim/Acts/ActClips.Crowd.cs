namespace Hearth.Anim;

/// <summary>Out among others and at a pastime: in time to music with the whole body, warm at a fire, at a market's goods, before an easel.</summary>
public static partial class ActClips
{
    /// <summary>The weight from one foot to the other and the free heel off the ground, once a loop (<paramref name="by"/> metres aside).</summary>
    static Clip Shifting(this Clip c, float by, float heel = 0.16f) => c
        .Keys(Rig.Hips, Ch.PX, (0, by), (0.35f, by * 0.8f), (0.5f, -by), (0.85f, -by * 0.8f)).Keys(Rig.Hips, Ch.RZ, (0, by * 1.2f), (0.5f, -by * 1.2f)).Keys(Rig.Spine, Ch.RZ, (0, -by * 1.8f), (0.5f, by * 1.8f))
        .Keys(Rig.FootR, Ch.RX, (0, heel), (0.3f, heel), (0.45f, 0), (0.9f, 0)).Keys(Rig.FootL, Ch.RX, (0, 0), (0.4f, 0), (0.55f, heel), (0.8f, heel), (0.95f, 0));

    /// <summary>In time: a bend of the knees on each beat and the heels up by turns, the head after it.</summary>
    static Clip Groove() => Loop("groove", 2)
        .Keys(Rig.Hips, Ch.PX, (0, 0.05f), (0.5f, -0.05f)).Keys(Rig.Hips, Ch.PY, (0, -0.012f), (0.25f, -0.045f), (0.5f, -0.012f), (0.75f, -0.045f))
        .Keys(Rig.Hips, Ch.RZ, (0, 0.06f), (0.5f, -0.06f)).Keys(Rig.Spine, Ch.RZ, (0, -0.10f), (0.5f, 0.10f)).Keys(Rig.Chest, Ch.RY, (0, 0.10f), (0.5f, -0.10f))
        .Keys(Rig.FootR, Ch.RX, (0, 0.28f), (0.14f, 0.28f), (0.3f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.RX, (0, 0), (0.3f, 0), (0.5f, 0.28f), (0.64f, 0.28f), (0.8f, 0))
        .Keys(Rig.Head, Ch.RX, (0, 0), (0.25f, 0.12f), (0.5f, 0), (0.75f, 0.12f)).Keys(Rig.Head, Ch.RZ, (0, 0.07f), (0.5f, -0.07f))
        .Hand(L, Space.Chest, S(0, 0.03f, -0.17f, 0.24f, Loose), S(0.25f, 0.05f, -0.21f, 0.23f, Loose), S(0.5f, 0.02f, -0.24f, 0.2f, Loose))
        .Hand(R, Space.Chest, S(0, 0.02f, -0.24f, 0.2f, Loose), S(0.5f, 0.03f, -0.17f, 0.24f, Loose), S(0.75f, 0.05f, -0.21f, 0.23f, Loose));

    /// <summary>Clapping along, the knees giving on each clap.</summary>
    static Clip Clap() => Loop("clap", 1.6f)
        .Hand(L, Space.Chest, S(0, -0.13f, -0.1f, 0.28f, Hold.Together), S(0.25f, -0.02f, -0.09f, 0.27f, Hold.Together), S(0.5f, -0.13f, -0.1f, 0.28f, Hold.Together), S(0.75f, -0.02f, -0.11f, 0.27f, Hold.Together))
        .Hand(R, Space.Chest, S(0, -0.13f, -0.09f, 0.28f, Hold.Together), S(0.25f, -0.02f, -0.08f, 0.27f, Hold.Together), S(0.5f, -0.13f, -0.09f, 0.28f, Hold.Together), S(0.75f, -0.02f, -0.10f, 0.27f, Hold.Together))
        .Keys(Rig.Hips, Ch.PX, (0, 0.025f), (0.5f, -0.025f)).Keys(Rig.Hips, Ch.PY, (0, -0.03f), (0.25f, -0.006f), (0.5f, -0.03f), (0.75f, -0.006f)).Keys(Rig.Spine, Ch.RZ, (0, -0.04f), (0.5f, 0.04f))
        .Keys(Rig.Head, Ch.RX, (0, 0.06f), (0.25f, -0.02f), (0.5f, 0.06f), (0.75f, -0.02f)).Keys(Rig.Head, Ch.RZ, (0, 0.05f), (0.5f, -0.05f));

    /// <summary>A guitar, four beats: down and up across the strings, a foot tapping it out, the other hand from one chord to the next.</summary>
    static Clip Strum() => Loop("strum", 2.4f)
        .Hand(L, Space.Chest, S(0, 0.19f, -0.13f, 0.20f, Fret), S(0.44f, 0.19f, -0.132f, 0.202f, Fret), S(0.52f, 0.155f, -0.138f, 0.208f, Fret with { Shape = Fist.Relaxed }), S(0.58f, 0.145f, -0.14f, 0.208f, Fret), S(0.94f, 0.145f, -0.14f, 0.208f, Fret))
        .Hand(R, Space.Chest, S(0, -0.02f, -0.20f, 0.24f, Strings), S(0.13f, 0, -0.31f, 0.235f, Strings), S(0.27f, -0.02f, -0.22f, 0.245f, Strings), S(0.38f, 0, -0.29f, 0.235f, Strings), S(0.5f, -0.02f, -0.20f, 0.245f, Strings), S(0.63f, 0, -0.31f, 0.235f, Strings), S(0.75f, 0, -0.25f, 0.24f, Strings), S(0.85f, 0, -0.30f, 0.235f, Strings))
        .Keys(Rig.Hips, Ch.PX, (0, 0.03f), (0.5f, 0.018f)).Keys(Rig.Hips, Ch.PY, (0, -0.018f), (0.125f, -0.008f), (0.25f, -0.018f), (0.375f, -0.008f), (0.5f, -0.018f), (0.625f, -0.008f), (0.75f, -0.018f), (0.875f, -0.008f)).Keys(Rig.Spine, Ch.RZ, (0, -0.05f), (0.5f, 0.02f))
        .Keys(Rig.FootR, Ch.RX, (0, 0), (0.125f, 0.2f), (0.25f, 0), (0.375f, 0.2f), (0.5f, 0), (0.625f, 0.2f), (0.75f, 0), (0.875f, 0.2f))
        .Set(Rig.Neck, Ch.RX, 0.08f).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.125f, 0.06f), (0.25f, 0.13f), (0.375f, 0.06f), (0.5f, 0.14f), (0.625f, 0.06f), (0.75f, 0.13f), (0.875f, 0.06f)).Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.3f, 0.05f), (0.5f, 0.28f), (0.7f, 0.22f), (0.9f, 0.05f));

    /// <summary>The palms to the fire, turned over, the weight from foot to foot.</summary>
    static Clip WarmHands() => Loop("warm hands", 6).Shifting(0.035f)
        .Hand(L, Space.Chest, S(0, -0.03f, -0.16f, 0.33f, Hold.Out), S(0.4f, -0.02f, -0.15f, 0.34f, Hold.Out), S(0.55f, -0.02f, -0.20f, 0.30f, Hold.Up), S(0.85f, -0.02f, -0.20f, 0.305f, Hold.Up))
        .Hand(R, Space.Chest, S(0, -0.02f, -0.15f, 0.34f, Hold.Out), S(0.45f, -0.03f, -0.16f, 0.33f, Hold.Out), S(0.6f, -0.02f, -0.21f, 0.30f, Hold.Up), S(0.9f, -0.02f, -0.20f, 0.305f, Hold.Up))
        .Keys(Rig.Spine, Ch.RX, (0, 0.12f), (0.5f, 0.06f)).Keys(Rig.Head, Ch.RX, (0, 0.02f), (0.5f, 0.12f)).Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.3f, 0.05f), (0.45f, -0.25f), (0.6f, -0.2f), (0.8f, 0.05f));

    /// <summary>Leant in, nearer to it.</summary>
    static Clip CloseToTheFire() => Loop("close to the fire", 5)
        .Keys(Rig.Hips, Ch.PY, (0, -0.07f), (0.5f, -0.085f)).Set(Rig.Hips, Ch.PZ, -0.06f).Set(Rig.Hips, Ch.RX, 0.20f).Keys(Rig.Hips, Ch.PX, (0, 0.03f), (0.5f, -0.01f)).Keys(Rig.Spine, Ch.RX, (0, 0.20f), (0.5f, 0.25f)).Set(Rig.Head, Ch.RX, -0.16f).Keys(Rig.Head, Ch.RY, (0, 0.06f), (0.5f, -0.10f))
        .Hand(L, Space.Chest, S(0, -0.02f, -0.20f, 0.35f, Hold.Out), S(0.5f, 0.0f, -0.18f, 0.36f, Hold.Out))
        .Hand(R, Space.Chest, S(0, 0.0f, -0.18f, 0.36f, Hold.Out), S(0.5f, -0.02f, -0.20f, 0.35f, Hold.Out));

    /// <summary>Along the goods with the eyes and a lean after them, the hands folded before them.</summary>
    static Clip LookOver() => Loop("look over", 6).Shifting(0.05f)
        .Keys(Rig.Spine, Ch.RX, (0, 0.10f), (0.25f, 0.22f), (0.5f, 0.12f), (0.75f, 0.24f)).Keys(Rig.Head, Ch.RY, (0, 0.26f), (0.3f, 0.2f), (0.5f, -0.26f), (0.8f, -0.2f)).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.25f, 0.2f), (0.5f, 0.14f), (0.75f, 0.2f)).Keys(Rig.Chest, Ch.RY, (0, 0.10f), (0.5f, -0.10f))
        .Hand(L, Space.Chest, S(0, -0.12f, -0.27f, 0.19f, Under)).Hand(R, Space.Other, S(0, 0.01f, 0.03f, 0.03f, Along));

    /// <summary>A fruit bought there: brought up to the eyes, turned over, felt with the other hand, and down again.</summary>
    static Clip WeighFruit() => Lent(Loop("weigh in hand", 5), 0.08f, 0.94f)
        .Keys(Rig.Hips, Ch.PX, (0, -0.02f), (0.4f, 0.035f), (0.8f, 0.0f)).Keys(Rig.Hips, Ch.RZ, (0, -0.02f), (0.4f, 0.04f)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.5f, 0.08f)).Keys(Rig.FootL, Ch.RX, (0, 0), (0.3f, 0.16f), (0.6f, 0.16f), (0.85f, 0))
        .Hand(R, Space.Chest, S(0, 0.14f, -0.36f, 0.12f, Loose), S(0.1f, 0.13f, -0.34f, 0.16f, Loose), S(0.30f, 0.04f, -0.13f, 0.27f, Bowl), S(0.46f, 0.04f, -0.11f, 0.26f, Hold.Across), S(0.62f, 0.04f, -0.14f, 0.27f, Bowl), S(0.9f, 0.13f, -0.34f, 0.16f, Loose))
        .Hand(L, Space.Chest, S(0, 0.06f, -0.34f, 0.12f, Loose), S(0.28f, 0.02f, -0.24f, 0.2f, Loose), S(0.42f, -0.03f, -0.12f, 0.27f, Steady), S(0.56f, -0.03f, -0.13f, 0.27f, Steady), S(0.75f, 0.03f, -0.28f, 0.17f, Loose))
        .Keys(Rig.Head, Ch.RX, (0, 0.05f), (0.3f, 0.2f), (0.6f, 0.2f), (0.9f, 0.05f)).Keys(Rig.Head, Ch.RZ, (0.3f, 0), (0.45f, 0.1f), (0.6f, -0.06f), (0.8f, 0)).Keys(Rig.Head, Ch.RY, (0, 0.18f), (0.3f, 0), (0.7f, 0), (0.9f, 0.18f));

    // ---- the easel: its picture 0.46 to 0.54 ahead of <see cref="Station"/> and 0.75 to 1.2 high, the pots on its ledge at 0.7
    static readonly Hold Brush = Stick(V(0.25f, 0.75f, -0.6f), V(-0.5f, 0.35f, 0.8f));
    /// <summary>Strokes across the picture and down it, and the brush to the pot again.</summary>
    static Clip PaintStrokes() => Loop("paint strokes", 6.4f)
        .Keys(Rig.Hips, Ch.PX, (0, -0.01f), (0.25f, 0.035f), (0.5f, -0.02f), (0.72f, -0.045f), (0.9f, -0.02f)).Keys(Rig.Spine, Ch.RX, (0, 0.04f), (0.5f, 0.08f), (0.74f, 0.20f), (0.9f, 0.05f)).Keys(Rig.Chest, Ch.RY, (0, -0.06f), (0.24f, 0.14f), (0.5f, -0.02f), (0.74f, -0.12f))
        .Hand(R, Space.Floor, S(0, 0.13f, 1.08f, 0.38f, Brush), S(0.06f, 0.13f, 1.08f, 0.42f, Brush), S(0.20f, -0.10f, 1.11f, 0.42f, Brush), S(0.25f, -0.10f, 1.09f, 0.365f, Brush), S(0.31f, 0.11f, 1.03f, 0.42f, Brush), S(0.43f, -0.06f, 1.0f, 0.42f, Brush), S(0.48f, -0.02f, 1.0f, 0.36f, Brush), S(0.52f, 0.06f, 0.99f, 0.42f, Brush), S(0.60f, 0.05f, 0.90f, 0.42f, Brush),
            S(0.68f, 0.17f, 0.88f, 0.34f, Pen), S(0.74f, 0.17f, 0.80f, 0.34f, Pen), S(0.79f, 0.185f, 0.80f, 0.34f, Pen), S(0.86f, 0.17f, 0.92f, 0.32f, Pen))
        .Hand(L, Space.Chest, S(0, 0.06f, -0.34f, 0.10f, Loose), S(0.5f, 0.05f, -0.33f, 0.12f, Loose))
        .Keys(Rig.Head, Ch.RX, (0, 0.08f), (0.5f, 0.14f), (0.74f, 0.3f), (0.88f, 0.1f)).Keys(Rig.Head, Ch.RY, (0, -0.05f), (0.22f, 0.10f), (0.45f, 0.06f), (0.74f, -0.16f)).Keys(Rig.Head, Ch.RZ, (0, 0.04f), (0.3f, -0.05f), (0.6f, 0.03f));

    /// <summary>Back from the picture, the head to one side and then to the other, the brush lowered.</summary>
    static Clip StepBack() => Loop("look at the picture", 4)
        .Keys(Rig.Hips, Ch.PZ, (0, -0.10f), (0.5f, -0.12f)).Keys(Rig.Hips, Ch.PX, (0, 0.04f), (0.5f, -0.03f)).Keys(Rig.FootR, Ch.PZ, (0, -0.17f)).Set(Rig.Spine, Ch.RX, -0.08f)
        .Keys(Rig.Head, Ch.RZ, (0, 0.13f), (0.35f, 0.14f), (0.55f, -0.13f), (0.9f, -0.12f)).Set(Rig.Head, Ch.RX, 0.07f)
        .Hand(R, Space.Chest, S(0, 0.10f, -0.20f, 0.20f, Pen), S(0.5f, 0.11f, -0.21f, 0.20f, Pen)).Hand(L, Space.Lips, S(0, 0.05f, -0.13f, 0.055f, Chin), S(0.5f, 0.045f, -0.125f, 0.057f, Chin));

    static Clip[] Crowd() => [CloseToTheFire(), WeighFruit(), PaintStrokes(), StepBack()];
}
