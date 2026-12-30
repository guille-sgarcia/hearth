using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>A place on the other's body, found on that body whatever its build, or between the two.</summary>
public enum On
{
    /// <summary>The back at the shoulder blades, and at the ribs.</summary>
    BackHigh, BackLow,
    /// <summary>The top of a shoulder; the outside of an upper arm.</summary>
    Shoulder, UpperArm,
    Cheek, Chest, Waist, Armpit, Seat,
    /// <summary>Not on anyone: from the middle between the two, at the lower pair of shoulders. Both roles find the same point.</summary>
    Between,
}

/// <summary>
/// One hand's part in a touch. <see cref="Side"/> 1 is their own left hand. On a body, <see cref="At"/> is x across it
/// (positive: on past the middle, the way the arm reaches round), y up, z out from the skin; between two, x is along their own left, y up,
/// z toward the other. <see cref="Fingers"/> and <see cref="Palm"/> are read in the same way. Seconds from when the two have
/// come together; the hand sets out <see cref="Lead"/> before <see cref="From"/>.
/// </summary>
public sealed record PairHand(int Side, On Place, Vector3 At, Vector3 Fingers, Vector3 Palm, Vector3 Elbow, float From, float To, float Lead = 0.45f, float Away = 0.4f, Fist Shape = Fist.Relaxed)
{
    /// <summary>1 on the near side of the other's body, where the hand comes to it; -1 on the far side.</summary>
    public int Near { get; init; } = 1;
    /// <summary>A pat or a rub while it is there: how far (metres, along <see cref="Along"/>), how many a second, and from when.</summary>
    public float Move, Rate, MoveFrom;
    public Vector3 Along = new(0, 0, 1);
    /// <summary>A sharp arrival (a clap, a push) rather than a soft one.</summary>
    public bool Sharp;

    // (A sharp one winds up first: the hand is raised, drawn back, and only then goes for it; and springs back before it drops.)
    const float Wind = 0.35f;
    public float Weight(float t) => t < From ? Mixer<int>.Smooth((1 - (From - t) / Lead) / (Sharp ? 1 - Wind : 1)) : t > To ? Mixer<int>.Smooth(Sharp ? 1.5f * (1 - (t - To) / Away) : 1 - (t - To) / Away) : 1;
    /// <summary>How far the hand is still drawn back toward its owner (metres).</summary>
    public float Back(float t)
    {
        if (!Sharp) return 0;
        float u = t < From ? Math.Clamp((From - t) / (Lead * Wind), 0, 1) : t > To ? 0.8f * Mixer<int>.Smooth((t - To) / (Away * 0.5f)) : 0;
        return 0.2f * u;
    }
    public float Shift(float t) => Move == 0 || t < MoveFrom ? 0 : Move * (0.5f - 0.5f * MathF.Cos((t - MoveFrom) * Rate * MathF.Tau)) * Math.Clamp((t - MoveFrom) * 3, 0, 1);
}

/// <summary>What one of the two does with the body: radians and metres at the height of the touch, eased in and out with it.</summary>
public sealed record PairRole(string Face, params PairHand[] Hands)
{
    /// <summary>The trunk's lean from the hips, the bow of the head, its turn and its tilt (to their own left).</summary>
    public float Lean, Bow, Turn, Tilt;
    /// <summary>The trunk's lean to their own left (side by side).</summary>
    public float Side;
    /// <summary>The eyes stay on the other.</summary>
    public bool Watches;
    public string Before = "smile", After = "smile";
}

/// <summary>
/// Something two people do together: two roles on one clock, how near they stand, which way they face, and when.
/// They step in over <see cref="In"/> seconds, are together for <see cref="Seconds"/>, and step back over <see cref="Out"/>.
/// Godot-free; <c>People.Touch</c> plays it on two bodies.
/// </summary>
public sealed record PairAct(string Id, float In, float Seconds, float Out, float Gap, PairRole Lead, PairRole Other)
{
    /// <summary>Stood this far to each one's own right of the line between them, so heads and feet pass.</summary>
    public float Aside;
    /// <summary>Side by side facing the same way (the other on the lead's left) rather than face to face; <see cref="Gap"/> is then between their hips.</summary>
    public bool Beside;
    /// <summary>How much of a difference in height the taller makes up by bending the knees, past what is let be (metres).</summary>
    public float Level, Let = 0.12f;
    /// <summary>They rock together, this far (metres).</summary>
    public float Sway;
    /// <summary>Lips are brought together.</summary>
    public bool Lips;
    /// <summary>It goes on for as long as the sim has them at it.</summary>
    public bool Held;
    /// <summary>The other is lifted off the ground onto the lead's front.</summary>
    public bool Lifts;
    /// <summary>The other is thrown back this far at <see cref="KnockAt"/>.</summary>
    public float Knock, KnockAt;

    public PairRole Role(int i) => i == 0 ? Lead : Other;

    /// <summary>How far together they are at <paramref name="t"/> seconds from the start of the step in; <paramref name="held"/>: past the middle, wait there.</summary>
    public float Close(float t, float seconds) => Mixer<int>.Smooth(t / In) * Mixer<int>.Smooth(1 - (t - In - seconds) / Out);
}

/// <summary>The touches there are.</summary>
public static class PairActs
{
    static Vector3 V(float x, float y, float z) => new(x, y, z);

    static PairHand Over(int side, float to, float from = -0.15f) => new(side, On.BackHigh, V(0.03f, -0.02f, 0), V(0.92f, 0.3f, 0), V(0, 0, 1), V(0.9f, 0.05f, 0.35f), from, to, 0.5f, 0.45f);
    static PairHand Under(int side, float to, float from = -0.1f) => new(side, On.BackLow, V(0.02f, 0.02f, 0), V(0.96f, 0.12f, 0), V(0, 0, 1), V(0.9f, -0.5f, 0.2f), from, to, 0.45f, 0.45f);

    static readonly Dictionary<string, PairAct> _all = Make();
    public static IReadOnlyDictionary<string, PairAct> All => _all;
    public static PairAct? For(string? id) => id is not null && _all.TryGetValue(id, out var act) ? act : null;

    static Dictionary<string, PairAct> Make()
    {
        PairAct[] list =
        [
            new("hug", 0.75f, 2.1f, 0.65f, 0.02f,
                new("bliss", Over(1, 2.0f), Over(-1, 2.05f) with { Move = 0.045f, Rate = 2.6f, MoveFrom = 0.7f, Along = V(0, 0, 1) }) { Lean = 0.10f, Turn = 0.45f, Tilt = 0.12f, Bow = 0.06f },
                new("bliss", Under(1, 2.0f), Under(-1, 2.0f)) { Lean = 0.08f, Turn = 0.45f, Tilt = 0.12f, Bow = 0.04f })
                { Aside = 0.055f, Level = 0.9f },
            new("long hug", 0.85f, 4.6f, 0.75f, -0.01f,
                new("bliss", Over(1, 4.4f), Over(-1, 4.5f) with { Move = 0.07f, Rate = 0.55f, MoveFrom = 1.2f, Along = V(0, 1, 0) }) { Lean = 0.10f, Turn = 0.62f, Tilt = 0.26f, Bow = 0.12f, Before = "tender", After = "tender" },
                new("bliss", Under(1, 4.4f), Under(-1, 4.4f)) { Lean = 0.08f, Turn = 0.6f, Tilt = 0.28f, Bow = 0.1f, Before = "tender", After = "tender" })
                { Aside = 0.06f, Level = 0.9f, Sway = 0.022f },
            new("kiss", 0.95f, 2.6f, 0.8f, 0.015f,
                new("bliss", new PairHand(-1, On.Waist, V(0, 0.02f, 0), V(0.5f, 0.1f, -0.85f), V(1, 0, 0), V(0.9f, -0.5f, 0.1f), -0.25f, 2.5f),
                    new PairHand(1, On.Cheek, V(0, 0, 0), V(0.25f, 0.75f, -0.6f), V(1, 0, 0), V(0.8f, -0.75f, 0.25f), -0.1f, 2.4f)) { Tilt = 0.24f, Lean = 0.05f, Before = "flirt", After = "flirt" },
                new("bliss", new PairHand(1, On.Shoulder, V(0.02f, 0, -0.02f), V(0.35f, 0.1f, -0.93f), V(0, -1, 0), V(0.9f, -0.35f, 0.2f), -0.25f, 2.5f),
                    new PairHand(-1, On.Shoulder, V(0.02f, 0, -0.02f), V(0.35f, 0.1f, -0.93f), V(0, -1, 0), V(0.9f, -0.35f, 0.2f), -0.3f, 2.5f)) { Tilt = 0.24f, Lean = 0.05f, Before = "flirt", After = "flirt" })
                { Level = 0.8f, Let = 0.02f, Lips = true },
            new("comfort", 0.7f, 3.8f, 0.6f, 0.26f,
                new("tender", new PairHand(-1, On.UpperArm, V(0, 0, 0), V(0.15f, 0.35f, -0.92f), V(1, 0, 0), V(0.8f, -0.7f, 0.1f), 0.05f, 3.6f, 0.6f) { Move = 0.075f, Rate = 0.7f, MoveFrom = 0.6f, Along = V(0, 1, 0) }) { Lean = 0.09f, Bow = 0.12f, Tilt = 0.14f, Watches = true, Before = "worry", After = "tender" },
                new("sorrow") { Lean = 0.05f, Bow = 0.32f, Before = "sorrow", After = "tender" })
                { Aside = 0.05f, Level = 0.9f, Let = 0.3f },
            new("hold hands", 0.7f, 5.5f, 0.6f, 0.24f,
                new("tender", new PairHand(1, On.Between, V(0.13f, -0.42f, 0), V(-0.2f, 0.05f, 1), V(0, 1, 0), V(0.6f, -0.9f, -0.3f), 0, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) },
                    new PairHand(-1, On.Between, V(0.13f, -0.42f, 0), V(-0.2f, 0.05f, 1), V(0, 1, 0), V(0.6f, -0.9f, -0.3f), 0.1f, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) }) { Watches = true, Tilt = 0.1f, Bow = 0.03f, Before = "flirt", After = "smile" },
                new("tender", new PairHand(1, On.Between, V(0.13f, -0.395f, 0), V(-0.2f, -0.1f, 1), V(0, -1, 0), V(0.6f, -0.9f, -0.3f), 0.1f, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) },
                    new PairHand(-1, On.Between, V(0.13f, -0.395f, 0), V(-0.2f, -0.1f, 1), V(0, -1, 0), V(0.6f, -0.9f, -0.3f), 0.2f, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) }) { Watches = true, Tilt = 0.12f, Before = "flirt", After = "smile" })
                { Sway = 0.015f, Held = true },
            new("cuddle", 0.8f, 8, 0.8f, -0.015f,
                new("tender", new PairHand(1, On.Shoulder, V(0, -0.07f, 0.0f), V(0.15f, -0.75f, 0.6f), V(-0.75f, -0.35f, 0), V(0.75f, 0.1f, -0.75f), 0, 7.8f, 0.8f) { Near = -1, Move = 0.03f, Rate = 0.4f, MoveFrom = 1.5f, Along = V(0, 1, 0) }) { Side = 0.06f, Tilt = 0.2f, Turn = 0.12f, Before = "tender", After = "tender" },
                new("bliss", new PairHand(1, On.Chest, V(-0.02f, -0.06f, 0), V(-0.75f, 0.45f, 0.1f), V(0, 0, -1), V(0.4f, -0.9f, 0.4f), 0.3f, 7.6f, 0.9f, 0.6f, Fist.Flat)) { Side = -0.2f, Tilt = -0.36f, Bow = 0.1f, Before = "tender", After = "tender" })
                { Beside = true, Held = true },
            new("high five", 0.5f, 0.75f, 0.5f, 0.46f,
                new("delight", new PairHand(-1, On.Between, V(-0.0f, 0.16f, -0.012f), V(0, 1, 0.12f), V(0, 0, 1), V(0.7f, -0.7f, 0.1f), 0.2f, 0.27f, 0.5f, 0.45f, Fist.Flat) { Sharp = true }) { Watches = true, Lean = 0.06f, Before = "delight", After = "delight" },
                new("delight", new PairHand(-1, On.Between, V(-0.0f, 0.16f, -0.012f), V(0, 1, 0.12f), V(0, 0, 1), V(0.7f, -0.7f, 0.1f), 0.2f, 0.27f, 0.5f, 0.45f, Fist.Flat) { Sharp = true }) { Watches = true, Lean = 0.06f, Before = "delight", After = "delight" })
                { Level = 0.5f, Let = 0.3f },
            new("pick up", 0.8f, 7, 0.9f, 0.10f,
                new("delight", new PairHand(1, On.Seat, V(0.02f, 0, 0), V(0.95f, 0, 0.2f), V(0, 1, 0), V(0.7f, -0.8f, -0.2f), 0.9f, 6.9f, 0.4f), new PairHand(-1, On.BackLow, V(0.02f, 0.05f, 0), V(0.8f, 0.5f, 0), V(0, 0, 1), V(0.9f, -0.5f, 0.1f), 0.95f, 6.9f, 0.4f)) { Watches = true, Tilt = 0.12f, Lean = -0.05f, Before = "delight", After = "smile" },
                new("delight", Over(1, 6.8f, 1.0f), Over(-1, 6.8f, 1.05f)) { Turn = 0.3f, Tilt = 0.2f, Before = "delight", After = "delight" })
                { Lifts = true, Held = true, Level = 1, Let = 0.1f },
            new("shove", 0.45f, 0.75f, 0.7f, 0.33f,
                new("affront", new PairHand(1, On.Chest, V(-0.02f, 0.02f, 0), V(0.05f, 0.9f, 0.3f), V(0, 0, -1), V(0.9f, -0.35f, 0), 0.12f, 0.24f, 0.45f, 0.4f, Fist.Flat) { Sharp = true },
                    new PairHand(-1, On.Chest, V(-0.02f, 0.02f, 0), V(0.05f, 0.9f, 0.3f), V(0, 0, -1), V(0.9f, -0.35f, 0), 0.12f, 0.24f, 0.45f, 0.4f, Fist.Flat) { Sharp = true }) { Lean = 0.13f, Bow = -0.05f, Watches = true, Before = "affront", After = "stern" },
                new("affront") { Watches = true, Before = "stern", After = "affront" })
                { Knock = 0.42f, KnockAt = 0.12f },
        ];
        var by = new Dictionary<string, PairAct>();
        foreach (var act in list) by[act.Id] = act;
        return by;
    }
}
