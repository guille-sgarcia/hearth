using System;

namespace Hearth.Anim;

/// <summary>What a piece does while someone does something at it: how far its door is open, by the move under way and how far on that is.</summary>
public static class Answers
{
    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    /// <summary>How far open the door is wanted (0..1) at <paramref name="round"/> of a move (0..1).</summary>
    public static float Door(string move, float round) => move switch
    {
        "open drum" => Smooth((round - 0.28f) / 0.5f),
        "fill drum" or "empty drum" => 1,
        "shut drum" => 1 - Smooth((round - 0.22f) / 0.62f),
        "open fridge" or "open cupboard" => Smooth((round - 0.25f) / 0.6f),
        "take from fridge" or "take a dish" => 1 - Smooth((round - 0.58f) / 0.38f),
        _ => 0,
    };

    /// <summary>The same for a lid that is lifted: it stays up while they work under it.</summary>
    public static float Lid(string move, float round) => move switch
    {
        "open lid" => Smooth((round - 0.30f) / 0.55f),
        "turn food" => 1,
        "shut lid" => 1 - Smooth((round - 0.25f) / 0.55f),
        _ => 0,
    };
    /// <summary>How far a lid goes back (radians).</summary>
    public const float LidGoes = 1.1f;

    /// <summary>The machine is set going by this move, once it is this far on.</summary>
    public static bool Starts(string move, float round) => move == "set dial" && round > 0.4f;
}
