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
    Cheek, Chest, Waist, Armpit,
    /// <summary>Of one who sits across the arms: under the seat on the side away from who has them, and the top of the thighs at the knee.</summary>
    Seat, Lap,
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

/// <summary>Where the eyes go in a touch: nowhere in particular, to the other's, to the ground between them, or off past them.</summary>
public enum Gaze { None, Them, Down, Past }

/// <summary>From <see cref="At"/> seconds after they came together, this face and these eyes.</summary>
public readonly record struct PairBeat(float At, string Face, Gaze Gaze);

/// <summary>What one of the two does with the body: radians and metres at the height of the touch, eased in and out with it.</summary>
public sealed record PairRole(string Face, params PairHand[] Hands)
{
    /// <summary>The trunk's lean from the hips, the bow of the head, its turn and its tilt (to their own left).</summary>
    public float Lean, Bow, Turn, Tilt;
    /// <summary>The trunk's lean to their own left (side by side).</summary>
    public float Side;
    /// <summary>The eyes stay on the other.</summary>
    public bool Watches;
    /// <summary>Seconds behind the other: one of two leads it, and the other answers.</summary>
    public float Late;
    /// <summary>The face and the eyes as it goes on, each one's own (none: <see cref="Face"/> all through). In a held touch they come round again every <see cref="Round"/> seconds.</summary>
    public PairBeat[] Beats = [];
    public float Round;
    /// <summary>The face and the eyes <paramref name="t"/> seconds from when they came together.</summary>
    public (string Face, Gaze Gaze) At(float t)
    {
        if (Round > 0 && t > Round) t %= Round;
        var now = (Face, Watches ? Gaze.Them : Gaze.None);
        foreach (var beat in Beats) if (t >= beat.At) now = (beat.Face, beat.Gaze);
        return now;
    }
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
    /// <summary>So near that the shoes would be in each other: the feet are set down in the gaps between the other's.</summary>
    public bool Near;
    /// <summary>They go round each other, this far to either side (radians), a foot at a time.</summary>
    public float Turns;
    /// <summary>In each other's arms, cheek to cheek: where they stand is found on the two bodies as they are posed.</summary>
    public bool Cheeks;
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

    // (One hand of each lies higher than the other: laid at one height they were in each other.)
    static PairHand Over(int side, float to, float from = -0.15f) => new(side, On.BackHigh, V(side > 0 ? 0.02f : -0.02f, side > 0 ? 0.0f : -0.115f, 0), V(0.92f, side > 0 ? 0.10f : 0.30f, 0), V(0, 0, 1), V(0.9f, 0.05f, 0.35f), from, to, 0.5f, 0.45f, Fist.Flat);
    static PairHand Under(int side, float to, float from = -0.1f) => new(side, On.BackLow, V(side > 0 ? 0.0f : -0.05f, side > 0 ? 0.06f : -0.04f, 0), V(0.95f, side > 0 ? 0.28f : 0.10f, 0), V(0, 0, 1), V(0.9f, -0.5f, 0.2f), from, to, 0.45f, 0.45f, Fist.Flat);

    static readonly Dictionary<string, PairAct> _all = Make();
    public static IReadOnlyDictionary<string, PairAct> All => _all;
    public static PairAct? For(string? id) => id is not null && _all.TryGetValue(id, out var act) ? act : null;

    static Dictionary<string, PairAct> Make()
    {
        PairAct[] list =
        [
            new("hug", 0.75f, 2.1f, 0.65f, 0.02f,
                new("bliss", Over(1, 2.0f), Over(-1, 2.05f) with { Move = -0.07f, Rate = 0.55f, MoveFrom = 0.35f, Along = V(0, 1, 0) }) { Lean = 0.13f, Turn = 0.06f, Tilt = 0.16f, Bow = 0.08f, Beats = [new(-0.2f, "smile", Gaze.None), new(0.15f, "bliss", Gaze.None), new(1.45f, "smile", Gaze.None)] },
                new("smile", Under(1, 2.0f), Under(-1, 1.9f, 0.1f)) { Lean = 0.12f, Turn = 0.10f, Tilt = 0.20f, Bow = 0.04f, Late = 0.17f, Before = "surprise", After = "smile", Beats = [new(-0.25f, "tender", Gaze.None), new(0.8f, "bliss", Gaze.None), new(2.0f, "tender", Gaze.None)] })
                { Cheeks = true, Level = 0.95f, Let = 0.04f, Near = true },
            new("long hug", 0.85f, 4.6f, 0.75f, -0.01f,
                new("bliss", Over(1, 4.4f), Over(-1, 4.5f) with { Move = -0.10f, Rate = 0.30f, MoveFrom = 0.9f, Along = V(0, 1, 0) }) { Lean = 0.14f, Turn = 0.10f, Tilt = 0.22f, Bow = 0.12f, Before = "tender", After = "tender", Beats = [new(-0.2f, "tender", Gaze.None), new(0.5f, "bliss", Gaze.None), new(3.1f, "tender", Gaze.None)] },
                new("tender", Under(1, 4.4f), Under(-1, 4.25f, 0.25f)) { Lean = 0.13f, Turn = 0.14f, Tilt = 0.26f, Bow = 0.08f, Late = 0.24f, Before = "worry", After = "tender", Beats = [new(-0.2f, "tender", Gaze.None), new(1.9f, "bliss", Gaze.None), new(4.1f, "smile", Gaze.None)] })
                { Cheeks = true, Level = 0.95f, Let = 0.04f, Sway = 0.022f, Near = true },
            // (One comes in with the eyes shut already; the other's fall shut as the lips meet, and are the first to open.)
            // (An arm round the other's waist and a hand at their shoulder, both alike: his right goes under her left, and hers under his.)
            new("kiss", 0.95f, 2.6f, 0.8f, 0.03f,
                new("kiss", new PairHand(-1, On.BackLow, V(-0.02f, -0.08f, 0), V(0.95f, 0.12f, 0), V(0, 0, 1), V(0.8f, -0.8f, 0.1f), -0.10f, 2.5f, 0.6f, 0.45f, Fist.Flat),
                    new PairHand(1, On.BackHigh, V(-0.045f, 0.035f, 0), V(0.92f, -0.18f, 0), V(0, 0, 1), V(0.95f, 0.30f, 0.30f), 0.0f, 2.4f, 0.65f, 0.5f, Fist.Open)) { Tilt = 0.50f, Turn = 0.16f, Lean = 0.05f, Before = "flirt", After = "flirt", Beats = [new(-0.55f, "kiss", Gaze.None), new(2.62f, "tender", Gaze.Them)] },
                new("kissed", new PairHand(1, On.UpperArm, V(0, 0.07f, 0), V(0.12f, 0.35f, -0.92f), V(1, 0, 0), V(0.7f, -0.9f, 0.1f), 0.05f, 2.5f, 0.55f, 0.45f, Fist.Open),
                    new PairHand(-1, On.BackLow, V(-0.02f, -0.03f, 0), V(0.95f, 0.12f, 0), V(0, 0, 1), V(0.8f, -0.8f, 0.1f), 0.10f, 2.3f, 0.6f, 0.45f, Fist.Flat)) { Tilt = 0.48f, Turn = 0.16f, Lean = 0.03f, Late = 0.14f, Before = "tender", After = "smile", Beats = [new(-0.60f, "kissed", Gaze.None), new(2.50f, "smile", Gaze.None)] })
                { Level = 0.8f, Let = 0.02f, Lips = true, Near = true },
            // (The one who is low looks at the ground, and up once at whoever came.)
            new("comfort", 0.7f, 3.8f, 0.6f, 0.26f,
                new("tender", new PairHand(-1, On.UpperArm, V(0, 0, 0), V(0.15f, 0.35f, -0.92f), V(1, 0, 0), V(0.8f, -0.7f, 0.1f), 0.05f, 3.6f, 0.6f) { Move = 0.075f, Rate = 0.7f, MoveFrom = 0.6f, Along = V(0, 1, 0) }) { Lean = 0.09f, Bow = 0.12f, Tilt = 0.14f, Watches = true, Before = "worry", After = "tender" },
                new("sorrow") { Lean = 0.05f, Bow = 0.10f, Late = 0.3f, Before = "sorrow", After = "tender", Beats = [new(-1, "sorrow", Gaze.Down), new(1.9f, "tender", Gaze.Them), new(3.2f, "tender", Gaze.Down)] })
                { Aside = 0.05f, Level = 0.9f, Let = 0.3f },
            new("hold hands", 0.7f, 5.5f, 0.6f, 0.24f,
                new("tender", new PairHand(1, On.Between, V(0.13f, -0.42f, 0), V(-0.2f, 0.05f, 1), V(0, 1, 0), V(0.6f, -0.9f, -0.3f), 0, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) },
                    new PairHand(-1, On.Between, V(0.13f, -0.42f, 0), V(-0.2f, 0.05f, 1), V(0, 1, 0), V(0.6f, -0.9f, -0.3f), 0.1f, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) }) { Watches = true, Tilt = 0.1f, Bow = 0.03f, Before = "flirt", After = "smile", Round = 9, Beats = [new(-1, "tender", Gaze.Them), new(3.4f, "smile", Gaze.Down), new(4.6f, "tender", Gaze.Them)] },
                new("tender", new PairHand(1, On.Between, V(0.13f, -0.395f, 0), V(-0.2f, -0.1f, 1), V(0, -1, 0), V(0.6f, -0.9f, -0.3f), 0.1f, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) },
                    new PairHand(-1, On.Between, V(0.13f, -0.395f, 0), V(-0.2f, -0.1f, 1), V(0, -1, 0), V(0.6f, -0.9f, -0.3f), 0.2f, 5.4f, 0.6f) { Move = 0.02f, Rate = 0.35f, Along = V(0, 1, 0) }) { Watches = true, Tilt = 0.12f, Before = "flirt", After = "smile", Round = 11, Beats = [new(-1, "smile", Gaze.Down), new(1.2f, "flirt", Gaze.Them), new(5.8f, "smile", Gaze.Past), new(7, "tender", Gaze.Them)] })
                { Sway = 0.015f, Held = true },
            // A slow dance: a hand on the back, a hand on the shoulder, the other two joined out to the side; round one way and then the other.
            new("dance", 0.9f, 9, 0.8f, 0.10f,
                new("tender", new PairHand(-1, On.BackLow, V(-0.02f, 0.06f, 0), V(0.92f, 0.25f, 0), V(0, 0, 1), V(0.9f, -0.25f, 0.2f), 0, 8.9f, 0.6f),
                    new PairHand(1, On.Between, V(0.43f, 0.03f, -0.012f), V(0.45f, 0.85f, 0.15f), V(-0.15f, 0, 1), V(0.6f, -0.9f, -0.1f), 0.1f, 8.8f, 0.7f, 0.5f, Fist.Grip)) { Lean = 0.02f, Tilt = 0.06f, Before = "flirt", After = "smile", Round = 12, Beats = [new(-1, "tender", Gaze.Them), new(4.5f, "smile", Gaze.Past), new(7.5f, "tender", Gaze.Them)] },
                new("smile", new PairHand(1, On.Shoulder, V(0.02f, 0, -0.01f), V(0.3f, 0.05f, -0.95f), V(0, -1, 0), V(0.9f, -0.3f, 0.2f), 0.15f, 8.9f, 0.6f),
                    new PairHand(-1, On.Between, V(0.43f, 0.01f, -0.012f), V(0.15f, 0.95f, 0.15f), V(0.1f, 0, 1), V(0.6f, -0.9f, -0.1f), 0.15f, 8.8f, 0.7f, 0.5f, Fist.Grip)) { Lean = 0.03f, Tilt = 0.12f, Late = 0.2f, Before = "smile", After = "smile", Round = 15, Beats = [new(-1, "smile", Gaze.Them), new(2.6f, "bliss", Gaze.None), new(6.2f, "tender", Gaze.Them), new(10, "smile", Gaze.Past)] })
                { Aside = 0.045f, Sway = 0.035f, Turns = 0.9f, Held = true, Near = true, Level = 0.4f, Let = 0.2f },
            // (The elbow under the way the hand goes, not on it: there it might go round either way, and did in a frame.)
            new("cuddle", 0.8f, 8, 0.8f, -0.015f,
                new("tender", new PairHand(1, On.Shoulder, V(0, -0.07f, 0.0f), V(0.15f, -0.75f, 0.6f), V(-0.75f, -0.35f, 0), V(0.75f, -0.45f, -0.6f), 0, 7.7f, 0.8f, 0.75f) { Near = -1, Move = 0.03f, Rate = 0.4f, MoveFrom = 1.5f, Along = V(0, 1, 0) }) { Side = 0.06f, Tilt = 0.2f, Turn = 0.12f, Before = "tender", After = "tender" },
                new("bliss", new PairHand(1, On.Chest, V(-0.02f, -0.06f, 0), V(-0.75f, 0.45f, 0.1f), V(0, 0, -1), V(0.4f, -0.9f, 0.4f), 0.3f, 7.6f, 0.9f, 0.6f, Fist.Flat)) { Side = -0.2f, Tilt = -0.36f, Bow = 0.1f, Before = "tender", After = "tender" })
                { Beside = true, Held = true },
            new("high five", 0.5f, 0.75f, 0.5f, 0.40f,
                new("delight", new PairHand(-1, On.Between, V(-0.0f, 0.27f, -0.012f), V(0, 1, 0.16f), V(0, 0, 1), V(0.55f, -0.85f, 0.1f), 0.2f, 0.27f, 0.5f, 0.45f, Fist.Flat) { Sharp = true }) { Watches = true, Lean = 0.06f, Before = "delight", After = "delight" },
                new("delight", new PairHand(-1, On.Between, V(-0.0f, 0.27f, -0.012f), V(0, 1, 0.16f), V(0, 0, 1), V(0.55f, -0.85f, 0.1f), 0.2f, 0.27f, 0.5f, 0.45f, Fist.Flat) { Sharp = true }) { Watches = true, Lean = 0.06f, Before = "delight", After = "delight" })
                { Level = 0.5f, Let = 0.3f },
            // (Not astride their front: a leg and half a skirt went through the back. The child sits across the arm, one side to them and an arm round
            // their neck; the left hand has them under the seat, the right lies on the knees.)
            new("pick up", 0.8f, 7, 0.9f, 0.10f,
                new("delight", new PairHand(1, On.Seat, V(0, 0, 0), V(1, -0.05f, 0.1f), V(-0.1f, 0.55f, 0.83f), V(0.9f, -0.75f, -0.2f), 0.42f, 6.9f, 0.5f, 0.5f, Fist.Open), new PairHand(-1, On.Lap, V(0, 0, 0), V(-1, -0.1f, 0.1f), V(0, 0, -1), V(0.8f, -0.75f, 0.1f), 0.62f, 6.8f, 0.5f, 0.5f, Fist.Open)) { Watches = true, Tilt = -0.06f, Lean = -0.05f, Before = "delight", After = "smile" },
                new("delight", new PairHand(-1, On.Shoulder, V(0.045f, 0, 0.004f), V(0.25f, 0.05f, -0.97f), V(0, -1, 0), V(0.75f, 0.7f, 0.35f), 0.75f, 6.7f, 0.55f, 0.5f, Fist.Open)) { Watches = true, Tilt = -0.10f, Before = "delight", After = "delight", Beats = [new(0.5f, "delight", Gaze.None), new(3.0f, "smile", Gaze.None)] }) // (up there they look out: turned to who has them, the two noses were in each other)
                { Lifts = true, Held = true, Level = 1, Let = 0.1f },
            // (Two grown people, 0.85 between them. The wrists are offered together at the waist; the officer's hands come to them, close, and go.)
            new("cuff", 0.8f, 2.6f, 0.6f, 0.50f,
                new("focus", new PairHand(1, On.Between, V(0.085f, -0.40f, 0.02f), V(-0.35f, -0.05f, 0.93f), V(-0.85f, 0.35f, 0), V(0.75f, -0.8f, -0.2f), 0.45f, 2.1f, 0.6f, 0.5f, Fist.Grip) { Move = 0.025f, Rate = 0.8f, MoveFrom = 0.9f, Along = V(-1, 0, 0) },
                    new PairHand(-1, On.Between, V(0.085f, -0.40f, 0.02f), V(-0.35f, -0.05f, 0.93f), V(-0.85f, 0.35f, 0), V(0.75f, -0.8f, -0.2f), 0.5f, 2.2f, 0.6f, 0.5f, Fist.Grip) { Move = 0.025f, Rate = 0.8f, MoveFrom = 0.9f, Along = V(-1, 0, 0) }) { Bow = 0.16f, Lean = 0.05f, Before = "stern", After = "stern", Beats = [new(-0.3f, "focus", Gaze.Down), new(2.1f, "stern", Gaze.Them)] },
                new("worry", new PairHand(1, On.Between, V(0.035f, -0.41f, -0.04f), V(-0.1f, -0.05f, 1), V(-0.95f, -0.2f, 0), V(0.6f, -0.9f, -0.3f), -0.1f, 2.6f, 0.7f, 0.5f),
                    new PairHand(-1, On.Between, V(0.035f, -0.41f, -0.04f), V(-0.1f, -0.05f, 1), V(-0.95f, -0.2f, 0), V(0.6f, -0.9f, -0.3f), -0.05f, 2.6f, 0.7f, 0.5f)) { Bow = 0.12f, Before = "worry", After = "sorrow", Beats = [new(-0.5f, "worry", Gaze.Down), new(1.6f, "sorrow", Gaze.Them), new(2.3f, "sorrow", Gaze.Down)] })
                { Level = 0.2f, Let = 0.4f },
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
