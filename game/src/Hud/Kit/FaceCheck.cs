using System;

namespace Hearth.Hud.Cloth;

/// <summary>
/// Whether a picture for a hoop is a head and shoulders at all: a picture is looked at before it is shown, so a camera that
/// was somewhere else can never put an eye, a wall or nothing in the hoop. No engine needed (tests: game/tests/Hud/FaceCheckTests.cs).
/// </summary>
public static class FaceCheck
{
    /// <summary>Where the top of the hair belongs, as a part of the height, and how far off it may be.</summary>
    public const float HairTop = 0.14f, HairOff = 0.04f;

    static bool There(byte[] rgba, int side, int x, int y) => rgba[(y * side + x) * 4 + 3] > 100;

    /// <summary>The first row with anything of the person in it, or -1.</summary>
    public static int FirstRow(byte[] rgba, int side)
    {
        for (var y = 0; y < side; y++)
        {
            var seen = 0;
            for (var x = 0; x < side; x++) if (There(rgba, side, x, y) && ++seen >= 6) return y;
        }
        return -1;
    }

    /// <summary>What is wrong with a square picture (four bytes a pixel), in words; null when it is a face.</summary>
    public static string? Fault(byte[] rgba, int side)
    {
        var hair = FirstRow(rgba, side);
        if (hair < 0) return "nobody in it";
        int there = 0, left = 0, right = 0, eyes = 0;
        double sum = 0, square = 0;
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                if (!There(rgba, side, x, y)) continue;
                var at = (y * side + x) * 4;
                var light = (0.3 * rgba[at] + 0.59 * rgba[at + 1] + 0.11 * rgba[at + 2]) / 255;
                (sum, square) = (sum + light, square + light * light);
                there++;
                // The band the eyes are in: past the sides of the head there is nothing.
                if (y < side * 0.35 || y > side * 0.5) continue;
                eyes++;
                if (x < side * 0.02) left++;
                if (x >= side * 0.98) right++;
            }
        var band = side * 0.15 * side * 0.02;
        if (left > band / 2 && right > band / 2) return "it is far too close: the head fills the width";
        if (eyes < side * 0.15 * side * 0.3) return "it is far too small: the head is a third of it";
        var part = there / (double)(side * side);
        if (part < 0.18) return $"only {part:0%} of it is somebody";
        if (part > 0.85) return $"{part:0%} of it is filled";
        var off = hair / (float)side - HairTop;
        if (Math.Abs(off) > HairOff) return $"the hair starts at {hair / (float)side:0%} of the height, not at {HairTop:0%}";
        var spread = Math.Sqrt(Math.Max(0, square / there - sum / there * (sum / there)));
        return spread < 0.02 ? "it is all one colour" : null;
    }
}
