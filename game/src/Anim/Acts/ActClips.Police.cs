using System;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>An officer's work: notes on a pad, a swab at the bench, a camera, a talk across a table, a board of cards, a salute. All of it calm.</summary>
public static partial class ActClips
{
    static readonly Hold PadUnder = Hold.Up with { Fingers = V(-0.35f, 0.10f, 0.93f) };
    /// <summary>The pad on the palm at 1.15 m, the pen looping along its lines; a look up at whoever talks.</summary>
    static Clip TakeNotes() => Loop("take notes", 5.6f)
        .Hand(L, Space.Chest, S(0, -0.06f, -0.20f, 0.25f, PadUnder), S(0.5f, -0.06f, -0.195f, 0.25f, PadUnder))
        .Hand(R, Space.Other, S(0, 0.005f, 0.105f, -0.015f, Pen), S(0.06f, 0.018f, 0.098f, -0.022f, Pen), S(0.12f, 0.028f, 0.105f, -0.014f, Pen), S(0.18f, 0.041f, 0.098f, -0.022f, Pen), S(0.24f, 0.052f, 0.105f, -0.014f, Pen), S(0.32f, 0.03f, 0.120f, -0.02f, Pen),
            S(0.38f, 0.005f, 0.105f, -0.032f, Pen), S(0.44f, 0.018f, 0.098f, -0.039f, Pen), S(0.50f, 0.028f, 0.105f, -0.031f, Pen), S(0.56f, 0.041f, 0.098f, -0.039f, Pen), S(0.64f, 0.06f, 0.125f, -0.02f, Pen), S(0.90f, 0.05f, 0.125f, -0.015f, Pen))
        .Set(Rig.Spine, Ch.RX, 0.04f).Keys(Rig.Neck, Ch.RX, (0, 0.16f), (0.55f, 0.17f), (0.70f, 0.02f), (0.88f, 0.02f)).Keys(Rig.Head, Ch.RX, (0, 0.20f), (0.55f, 0.21f), (0.70f, -0.02f), (0.88f, 0)).Keys(Rig.Head, Ch.RY, (0, 0.03f), (0.3f, -0.03f), (0.7f, 0.05f))
        .Keys(Rig.Hips, Ch.PX, (0, 0.012f), (0.5f, -0.012f));

    static readonly Hold Bud = Stick(V(0.25f, 0.80f, 0.55f), V(-0.20f, -0.62f, 0.76f));
    /// <summary>One hand keeps the card still, the other dabs the print on it (0.50 ahead), lifts clear and turns the bud to the light.</summary>
    static Clip TakePrints()
    {
        var tip = V(0, 0, 0.10f);
        return Loop("take prints", 5).Bent(0.36f)
            .Hand(L, Space.Top, S(0, 0.105f, 0.045f, 0.37f, Hold.Flat), S(0.5f, 0.105f, 0.045f, 0.372f, Hold.Flat))
            .Hand(R, Space.Top, With(0, tip, 0.02f, 0.06f, 0.48f, Bud), With(0.10f, tip, 0, 0.006f, 0.50f, Bud), With(0.18f, tip, 0.012f, 0.012f, 0.495f, Bud), With(0.26f, tip, -0.008f, 0.006f, 0.485f, Bud), With(0.34f, tip, 0.005f, 0.012f, 0.50f, Bud), With(0.42f, tip, 0.010f, 0.006f, 0.49f, Bud),
                With(0.60f, tip, 0.05f, 0.21f, 0.42f, Bud), With(0.82f, tip, 0.05f, 0.215f, 0.42f, Bud))
            .Keys(Rig.Head, Ch.RX, (0, 0.18f), (0.45f, 0.20f), (0.66f, 0.06f), (0.82f, 0.06f)).Keys(Rig.Head, Ch.RZ, (0, 0), (0.5f, 0), (0.7f, -0.09f));
    }

    static readonly Hold Shoot = Stick(V(0.02f, 1, 0), V(-0.05f, 0, 1), V(0.55f, -0.85f, 0));
    static readonly Hold Lens = new(V(-0.45f, 0.12f, 0.88f), V(0.05f, 0.99f, -0.10f), V(0.35f, -0.95f, 0));
    /// <summary>Up to the right eye, still for the shot, and down again to look at what it took. <paramref name="low"/>: on their hunkers.</summary>
    static Clip Photograph(string name, bool low)
    {
        // (The finder at the back of the camera, 0.07 to the left of the grip.)
        var finder = V(-0.070f, 0.054f, -0.018f);
        var clip = Loop(name, 5.2f)
            .Hand(R, Space.Lips, S(0, 0.10f, -0.25f, 0.17f, Shoot), With(0.20f, finder, 0.034f, 0.070f, 0.022f, Shoot), With(0.62f, finder, 0.034f, 0.070f, 0.022f, Shoot), S(0.78f, 0.10f, -0.25f, 0.17f, Shoot), S(0.95f, 0.10f, -0.25f, 0.17f, Shoot))
            .Hand(L, Space.Other, S(0, 0.115f, -0.062f, 0.075f, Lens), S(0.5f, 0.115f, -0.062f, 0.078f, Lens))
            .Keys(Rig.Head, Ch.RX, (0, 0.22f), (0.20f, 0.02f), (0.40f, 0.02f), (0.62f, 0.02f), (0.80f, 0.24f)).Keys(Rig.Head, Ch.RZ, (0, 0), (0.2f, -0.06f), (0.62f, -0.06f), (0.8f, 0));
        return low
            ? clip.Set(Rig.Hips, Ch.PY, -0.46f).Set(Rig.Hips, Ch.PZ, -0.10f).Set(Rig.Hips, Ch.RX, 0.30f).Set(Rig.Spine, Ch.RX, 0.22f).Set(Rig.Chest, Ch.RX, 0.08f).Set(Rig.Neck, Ch.RX, -0.18f)
                .Set(Rig.FootR, Ch.PZ, -0.12f).Set(Rig.FootR, Ch.RX, 0.55f).Set(Rig.FootR, Ch.PY, 0.045f).Set(Rig.FootL, Ch.PZ, 0.10f)
            : clip.Keys(Rig.Spine, Ch.RX, (0, 0.04f), (0.20f, 0.10f), (0.62f, 0.10f), (0.80f, 0.04f)).Set(Rig.FootL, Ch.PZ, 0.10f).Keys(Rig.Hips, Ch.PZ, (0, 0.02f), (0.2f, 0.06f), (0.62f, 0.06f), (0.8f, 0.02f)).Set(Rig.Hips, Ch.PY, -0.025f);
    }

    static readonly Hold OnTable = Hold.Flat with { Fingers = V(-0.55f, -0.02f, 0.83f), Elbow = V(0.75f, -0.35f, -0.6f) };
    static readonly Hold Offer = new(V(-0.10f, 0.15f, 0.98f), V(-0.35f, 0.93f, -0.10f), V(0.6f, -0.75f, -0.35f), Fist.Open);
    /// <summary>Sat at a table with both forearms on it: a question with an open palm, a nod, and a wait for the answer.</summary>
    static Clip Interview() => Loop("interview", 7).Bent(0.24f)
        .Hand(L, Space.Top, S(0, 0.05f, 0.045f, 0.44f, OnTable), S(0.5f, 0.055f, 0.045f, 0.44f, OnTable))
        .Hand(R, Space.Top, S(0, 0.10f, 0.045f, 0.43f, OnTable), S(0.08f, 0.10f, 0.045f, 0.43f, OnTable), S(0.20f, 0.11f, 0.10f, 0.48f, Offer), S(0.34f, 0.15f, 0.12f, 0.49f, Offer), S(0.50f, 0.10f, 0.045f, 0.43f, OnTable), S(0.90f, 0.10f, 0.045f, 0.432f, OnTable))
        .Keys(Rig.Head, Ch.RX, (0, 0.02f), (0.20f, -0.03f), (0.48f, 0), (0.60f, 0.12f), (0.67f, 0), (0.74f, 0.09f), (0.81f, 0)).Keys(Rig.Head, Ch.RZ, (0, 0), (0.3f, 0.04f), (0.55f, 0), (0.85f, 0.07f));

    /// <summary>The one asked: hands one over the other on the table's edge, eyes down and up again, the thumb never quite still.</summary>
    static Clip BeInterviewed() => Loop("answer questions", 8).Bent(0.16f)
        .Hand(L, Space.Top, S(0, 0.03f, 0.045f, 0.41f, OnTable), S(0.5f, 0.033f, 0.045f, 0.41f, OnTable))
        .Hand(R, Space.Top, S(0, 0.035f, 0.075f, 0.42f, OnTable), S(0.3f, 0.05f, 0.075f, 0.415f, OnTable), S(0.45f, 0.035f, 0.075f, 0.42f, OnTable), S(0.7f, 0.052f, 0.075f, 0.42f, OnTable))
        .Keys(Rig.Head, Ch.RX, (0, 0.16f), (0.35f, 0.18f), (0.5f, 0), (0.75f, -0.01f), (0.9f, 0.13f)).Keys(Rig.Head, Ch.RY, (0, 0.12f), (0.35f, 0.14f), (0.5f, 0), (0.8f, -0.04f)).Keys(Rig.Spine, Ch.RZ, (0, 0.02f), (0.5f, -0.02f));

    static readonly Hold Touching = new(V(-0.10f, 0.22f, 0.97f), V(-0.25f, -0.95f, 0.20f), V(0.7f, -0.7f, -0.2f), Fist.Relaxed);
    /// <summary>A card on the board touched (0.55 ahead, at the top's height), the line from it followed sideways to the next; a step of thought.</summary>
    static Clip ReviewBoard() => Loop("review board", 6.5f)
        .Hand(R, Space.Top, S(0, 0.13f, -0.045f, 0.385f, Touching), S(0.12f, 0.13f, -0.04f, 0.392f, Touching), S(0.45f, -0.07f, -0.04f, 0.392f, Touching), S(0.58f, -0.06f, -0.09f, 0.34f, Touching), S(0.70f, 0.07f, -0.22f, 0.30f, Touching), S(0.86f, 0.10f, -0.20f, 0.31f, Touching))
        .Hand(L, Space.Chest, S(0, -0.12f, -0.27f, 0.19f, Under))
        .Keys(Rig.Head, Ch.RY, (0, -0.14f), (0.12f, -0.16f), (0.45f, 0.10f), (0.7f, 0.02f)).Keys(Rig.Head, Ch.RZ, (0, 0), (0.7f, 0.09f), (0.9f, 0.08f)).Keys(Rig.Hips, Ch.PX, (0, -0.03f), (0.45f, 0.03f), (0.8f, 0));

    static readonly Hold Cuffed = Stick(V(-0.05f, 0.85f, 0.5f), V(-0.12f, -0.45f, 0.85f), V(0.6f, -0.8f, -0.2f)) with { Shape = Fist.Relaxed };
    /// <summary>The wrists together in front at the waist.</summary>
    static Clip InCuffs() => Loop("in cuffs", 6)
        .Hand(L, Space.Mat, S(0, 0.05f, 0.98f, 0.24f, Cuffed), S(0.5f, 0.05f, 0.975f, 0.24f, Cuffed)).Hand(R, Space.Mat, S(0, 0.05f, 0.98f, 0.24f, Cuffed), S(0.5f, 0.05f, 0.975f, 0.24f, Cuffed))
        .Set(Rig.Neck, Ch.RX, 0.08f).Keys(Rig.Head, Ch.RX, (0, 0.10f), (0.5f, 0.05f)).Keys(Rig.Head, Ch.RY, (0, 0.06f), (0.5f, -0.08f));

    static readonly Hold AtElbow = new(V(0.55f, -0.10f, 0.83f), V(0.80f, -0.10f, -0.55f), V(0.3f, -0.9f, -0.3f), Fist.Relaxed);
    /// <summary>The palm by the elbow of whoever walks half a step ahead on the right.</summary>
    static Clip Escorting() => Loop("escorting", 5)
        .Hand(R, Space.Mat, S(0, 0.40f, 1.02f, 0.22f, AtElbow), S(0.5f, 0.40f, 1.015f, 0.22f, AtElbow)).Keys(Rig.Head, Ch.RY, (0, -0.35f), (0.4f, -0.30f), (0.6f, 0), (0.85f, 0)).Set(Rig.Chest, Ch.RY, -0.08f);

    static readonly Hold ToTemple = new(V(-0.76f, 0.52f, 0.38f), V(-0.38f, -0.83f, 0.36f), V(1, -0.15f, 0.1f), Fist.Flat);
    /// <summary>Up straight, the fingertips to the temple, held a beat, and the hand cut down to the side.</summary>
    static Clip Salute() => Once("salute", 2.1f).To(Rig.Spine, Ch.RX, -0.05f, 0.25f, 0.7f).To(Rig.Chest, Ch.RX, -0.05f, 0.25f, 0.7f).To(Rig.Head, Ch.RX, -0.04f, 0.25f, 0.7f)
        .Reach(R, Space.Lips, 0.27f, 0.66f, S(0, 0.195f, -0.002f, -0.055f, ToTemple), S(0.5f, 0.195f, 0, -0.055f, ToTemple));

    static Clip[] Police() => [TakeNotes(), TakePrints(), Photograph("photograph", false), Photograph("photograph low", true), Interview(), BeInterviewed(), ReviewBoard(), InCuffs(), Escorting(), Salute()];
}
