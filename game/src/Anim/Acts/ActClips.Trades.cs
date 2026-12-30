using System;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>Work with something that answers the hand: the grill, herbs, a song; and the trades of the lane, each at its own bench.</summary>
public static partial class ActClips
{
    // ---- the grill: the griddle's middle 0.56 ahead of the body, its top 0.03 over the grill's -----------------------------

    static readonly Hold Slid = new(V(-0.12f, -0.30f, 0.95f), V(-0.99f, 0, -0.12f), V(0.45f, -0.6f, -0.8f), Fist.Grip);
    static Hold Rolled(float by)
    {
        // (The blade is flat across the fist: turned over about the fingers.)
        var f = Vector3.Normalize(Slid.Fingers); var n = Vector3.Normalize(Slid.Palm - f * Vector3.Dot(Slid.Palm, f)); var up = Vector3.Cross(f, n);
        return Slid with { Palm = n * MathF.Cos(by) + up * MathF.Sin(by) };
    }

    /// <summary>The turner pushed in under a round, lifted, turned over with the wrist, patted; then the one beside it.</summary>
    static Clip TurnFood()
    {
        var blade = V(0, 0, 0.29f);
        return Loop("turn food", 5.2f).Bent(0.18f)
            .Hand(R, Space.Top, With(0, blade, 0.05f, 0.09f, 0.42f, Slid), With(0.10f, blade, 0.05f, 0.045f, 0.44f, Slid), With(0.19f, blade, 0.05f, 0.045f, 0.53f, Slid), With(0.27f, blade, 0.05f, 0.14f, 0.52f, Rolled(0.2f)),
                With(0.35f, blade, 0.05f, 0.13f, 0.53f, Rolled(1.5f)), With(0.43f, blade, 0.05f, 0.12f, 0.50f, Slid), With(0.50f, blade, 0.05f, 0.06f, 0.50f, Slid), With(0.56f, blade, 0.05f, 0.10f, 0.50f, Slid), With(0.62f, blade, -0.05f, 0.06f, 0.49f, Slid),
                With(0.72f, blade, -0.05f, 0.045f, 0.60f, Slid), With(0.82f, blade, -0.03f, 0.10f, 0.56f, Slid), With(0.92f, blade, 0.03f, 0.12f, 0.45f, Slid))
            .Hand(L, Space.Chest, S(0, 0.09f, -0.29f, 0.17f, Hold.Across))
            .Keys(Rig.Hips, Ch.PX, (0, -0.01f), (0.35f, 0.015f), (0.7f, -0.02f)).Keys(Rig.Chest, Ch.RY, (0, 0.02f), (0.3f, 0.10f), (0.7f, -0.03f)).Keys(Rig.Head, Ch.RX, (0, 0.14f), (0.3f, 0.08f), (0.6f, 0.16f));
    }

    // ---- herbs -----------------------------------------------------------------------------------

    static readonly Hold Bunch = Stick(V(-0.15f, 0.95f, 0.25f), V(-0.75f, -0.05f, 0.65f));
    /// <summary>A stem followed down among the leaves, nipped with a turn of the wrist, looked at and put with the others.</summary>
    static Clip PickLeaf() => Loop("pick a leaf", 4.2f).Bent(0.24f)
        .Hand(L, Space.Chest, S(0, -0.02f, -0.19f, 0.25f, Bunch), S(0.62f, -0.03f, -0.17f, 0.25f, Bunch), S(0.8f, -0.02f, -0.19f, 0.25f, Bunch))
        .Hand(R, Space.Chest, S(0, 0.08f, -0.10f, 0.36f, Steady), S(0.14f, 0.05f, -0.20f, 0.42f, Pinch), S(0.28f, 0.04f, -0.24f, 0.43f, Pinch), S(0.36f, 0.05f, -0.16f, 0.38f, Pinch), S(0.50f, 0.05f, -0.04f, 0.27f, Pinch), S(0.66f, -0.02f, -0.05f, 0.255f, Pinch), S(0.74f, 0.01f, -0.04f, 0.27f, Steady))
        .Keys(Rig.Head, Ch.RX, (0, 0.10f), (0.25f, 0.16f), (0.55f, 0.24f), (0.8f, 0.12f)).Keys(Rig.Head, Ch.RY, (0, -0.10f), (0.25f, -0.06f), (0.6f, 0.08f)).Keys(Rig.Hips, Ch.PX, (0, 0.015f), (0.5f, -0.015f));

    // ---- a song ----------------------------------------------------------------------------------

    static readonly Hold OnHeart = new(V(-0.92f, 0.35f, 0.1f), V(0.05f, 0.05f, -0.99f), V(0.75f, -0.75f, 0.1f), Fist.Flat);
    /// <summary>A long line sung out: one hand on the heart, the other opened to the room, the chest filled before it and the weight given to it.</summary>
    static Clip SingOut() => Loop("sing out", 6)
        .Keys(Rig.Hips, Ch.PX, (0, 0.04f), (0.25f, 0.02f), (0.5f, -0.05f), (0.75f, -0.02f)).Keys(Rig.Hips, Ch.PY, (0, -0.02f), (0.25f, -0.035f), (0.5f, -0.02f), (0.75f, -0.035f)).Keys(Rig.Hips, Ch.RZ, (0, 0.05f), (0.5f, -0.05f))
        .Keys(Rig.Spine, Ch.RX, (0, 0.05f), (0.12f, -0.08f), (0.4f, -0.02f), (0.52f, 0.07f), (0.64f, -0.09f), (0.9f, -0.03f)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.3f, -0.20f), (0.55f, 0), (0.82f, 0.20f))
        .Keys(Rig.Head, Ch.RX, (0, 0.10f), (0.2f, -0.14f), (0.42f, -0.10f), (0.52f, 0.12f), (0.72f, -0.16f), (0.92f, -0.10f)).Keys(Rig.Head, Ch.RZ, (0, 0.05f), (0.3f, -0.08f), (0.8f, 0.08f))
        .Keys(Rig.FootR, Ch.RX, (0, 0.30f), (0.3f, 0.30f), (0.5f, 0), (0.8f, 0)).Keys(Rig.FootL, Ch.RX, (0, 0), (0.3f, 0), (0.5f, 0.30f), (0.8f, 0.30f))
        .Hand(R, Space.Chest, S(0, -0.04f, -0.13f, 0.24f, Loose), S(0.14f, 0.06f, -0.10f, 0.30f, Loose), S(0.32f, 0.30f, 0.02f, 0.26f, Flung), S(0.44f, 0.28f, -0.02f, 0.25f, Flung), S(0.60f, -0.075f, -0.075f, 0.165f, OnHeart), S(0.90f, -0.075f, -0.07f, 0.168f, OnHeart))
        .Hand(L, Space.Chest, S(0.02f, -0.075f, -0.075f, 0.165f, OnHeart), S(0.40f, -0.075f, -0.07f, 0.168f, OnHeart), S(0.60f, 0.06f, -0.12f, 0.29f, Loose), S(0.80f, 0.30f, 0.03f, 0.26f, Flung), S(0.90f, 0.26f, -0.03f, 0.25f, Flung));

    // ---- the trades ------------------------------------------------------------------------------

    static readonly Hold Heels = Hold.Down with { Fingers = V(-0.25f, -0.15f, 0.95f) };
    /// <summary>Both heels of the hands into the dough with the whole body behind them, and it is folded back.</summary>
    static Clip Knead() => Loop("knead", 1.9f).Bent(0.30f)
        .Keys(Rig.Hips, Ch.PZ, (0, -0.035f), (0.42f, 0.03f), (0.6f, 0.02f)).Keys(Rig.Hips, Ch.PY, (0, -0.01f), (0.42f, -0.03f)).Keys(Rig.Chest, Ch.RX, (0, 0.06f), (0.42f, 0.18f)).Keys(Rig.Chest, Ch.RY, (0, 0.05f), (0.5f, -0.05f))
        .Hand(L, Space.Top, S(0, 0.055f, 0.125f, 0.27f, Heels), S(0.18f, 0.05f, 0.105f, 0.28f, Heels), S(0.45f, 0.05f, 0.085f, 0.36f, Heels), S(0.70f, 0.055f, 0.13f, 0.34f, Heels))
        .Hand(R, Space.Top, S(0, 0.055f, 0.125f, 0.27f, Heels), S(0.18f, 0.05f, 0.105f, 0.28f, Heels), S(0.45f, 0.05f, 0.085f, 0.36f, Heels), S(0.70f, 0.055f, 0.13f, 0.34f, Heels))
        .Set(Rig.Head, Ch.RX, 0.10f);

    /// <summary>A hand on each side of a wheel that stands up in front, its hub at the top's height, 0.42 ahead and 0.40 round.</summary>
    static Clip Steer()
    {
        static Stop On(float t, float turn, float back = 0)
        {
            float x = MathF.Sin(turn) * 0.40f, y = MathF.Cos(turn) * 0.40f;
            return With(t, Vector3.Zero, x, y, 0.42f - back, Stick(V(-MathF.Cos(turn), MathF.Sin(turn), 0), V(-0.3f, -0.1f, 0.95f)));
        }
        return Loop("steer", 9)
            .Hand(L, Space.Top, On(0, 1.40f), On(0.62f, 1.40f), On(0.68f, 1.33f, 0.05f), On(0.76f, 1.23f, 0.05f), On(0.82f, 1.20f), On(0.90f, 1.20f), On(0.95f, 1.31f, 0.05f))
            .Hand(R, Space.Top, On(0, 1.26f), On(0.12f, 1.26f), On(0.18f, 1.32f, 0.05f), On(0.26f, 1.46f, 0.05f), On(0.32f, 1.48f), On(0.42f, 1.48f), On(0.50f, 1.36f, 0.05f), On(0.56f, 1.26f))
            .Keys(Rig.Hips, Ch.PX, (0, 0.03f), (0.3f, -0.03f), (0.6f, 0.02f), (0.85f, 0.035f)).Keys(Rig.Chest, Ch.RY, (0, 0.04f), (0.3f, -0.07f), (0.75f, 0.07f)).Keys(Rig.Head, Ch.RY, (0, 0.05f), (0.25f, -0.35f), (0.4f, -0.32f), (0.55f, 0.02f), (0.72f, 0.34f), (0.85f, 0.3f))
            .Set(Rig.Head, Ch.RX, -0.05f);
    }

    /// <summary>A long pole in both hands, its blade 0.8 m under the upper one, taken round a vat whose middle is 0.68 ahead and a little under the top.</summary>
    static Clip StirVat()
    {
        const int stops = 12;
        var upper = new Stop[stops]; var lower = new Stop[stops];
        for (int i = 0; i < stops; i++)
        {
            float t = i / (float)stops, a = t * MathF.Tau;
            var tip = V(0.15f * MathF.Sin(a), -0.30f, 0.68f + 0.13f * MathF.Cos(a));
            var lean = Vector3.Normalize(V(-0.05f + 0.07f * MathF.Sin(a), 0.40f, 0.32f + 0.07f * MathF.Cos(a)) - tip);
            Vector3 high = tip + lean * 0.80f, low = tip + lean * 0.52f;
            // (x is out to a hand's own side: the left hand's is ours, the right's the other way.)
            upper[i] = With(t, Vector3.Zero, -high.X, high.Y, high.Z, Stick(V(-lean.X, lean.Y, lean.Z), V(-0.75f, 0, 0.65f)));
            lower[i] = With(t, Vector3.Zero, low.X, low.Y, low.Z, Stick(V(lean.X, lean.Y, lean.Z), V(-0.6f, 0, 0.8f)));
        }
        return Loop("stir vat", 3.4f).Bent(0.22f).Hand(R, Space.Top, upper).Hand(L, Space.Top, lower)
            .Keys(Rig.Hips, Ch.PX, (0, 0), (0.25f, 0.035f), (0.5f, 0), (0.75f, -0.035f)).Keys(Rig.Hips, Ch.PZ, (0, 0.03f), (0.5f, -0.03f)).Keys(Rig.Chest, Ch.RY, (0, 0), (0.25f, 0.10f), (0.5f, 0), (0.75f, -0.10f));
    }

    static readonly Hold RoundPot = new(V(-0.25f, -0.10f, 0.96f), V(-0.95f, -0.1f, -0.25f), V(0.8f, -0.6f, -0.2f), Fist.Relaxed);
    /// <summary>Both hands round a pot, drawn up its sides from the foot to the lip; a look at it, and again.</summary>
    static Clip ShapePot() => Loop("shape pot", 4.8f).Bent(0.28f)
        .Hand(L, Space.Top, S(0, 0.115f, 0.055f, 0.31f, RoundPot), S(0.15f, 0.108f, 0.055f, 0.31f, RoundPot), S(0.55f, 0.100f, 0.150f, 0.31f, RoundPot), S(0.68f, 0.13f, 0.165f, 0.29f, RoundPot), S(0.85f, 0.14f, 0.09f, 0.28f, RoundPot))
        .Hand(R, Space.Top, S(0, 0.115f, 0.055f, 0.31f, RoundPot), S(0.15f, 0.108f, 0.055f, 0.31f, RoundPot), S(0.55f, 0.100f, 0.150f, 0.31f, RoundPot), S(0.68f, 0.13f, 0.165f, 0.29f, RoundPot), S(0.85f, 0.14f, 0.09f, 0.28f, RoundPot))
        .Keys(Rig.Head, Ch.RX, (0, 0.16f), (0.55f, 0.12f), (0.75f, 0.05f)).Keys(Rig.Head, Ch.RZ, (0, 0.03f), (0.6f, 0.04f), (0.76f, 0.16f)).Keys(Rig.Spine, Ch.RX, (0, 0.18f), (0.6f, 0.15f), (0.76f, 0.09f));

    /// <summary>One fruit after another out of the heap ahead, turned in the light and laid in the row at the side.</summary>
    static Clip GradeFruit() => Loop("grade fruit", 4.4f).Bent(0.22f)
        .Hand(R, Space.Top, S(0, 0.05f, 0.13f, 0.44f, Steady), S(0.10f, 0.05f, 0.09f, 0.46f, Steady), S(0.28f, 0.03f, 0.27f, 0.27f, Bowl), S(0.45f, 0.05f, 0.28f, 0.26f, Hold.Across), S(0.62f, 0.30f, 0.14f, 0.32f, Steady), S(0.70f, 0.31f, 0.09f, 0.33f, Steady), S(0.80f, 0.24f, 0.16f, 0.34f, Steady))
        .Hand(L, Space.Top, S(0, 0.20f, 0.045f, 0.28f, Hold.Flat), S(0.5f, 0.21f, 0.045f, 0.275f, Hold.Flat))
        .Keys(Rig.Chest, Ch.RY, (0, 0.10f), (0.3f, 0), (0.66f, -0.24f), (0.85f, -0.05f)).Keys(Rig.Head, Ch.RX, (0, 0.08f), (0.35f, 0.14f), (0.7f, 0.12f)).Keys(Rig.Head, Ch.RY, (0, 0.02f), (0.35f, -0.02f), (0.66f, -0.22f), (0.85f, 0)).Keys(Rig.Hips, Ch.PX, (0, 0.01f), (0.66f, -0.035f));

    static Clip[] Trades() => [TurnFood(), PickLeaf(), SingOut(), Knead(), Steer(), StirVat(), ShapePot(), GradeFruit()];
}
