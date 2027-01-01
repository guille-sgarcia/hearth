using System;

namespace Hearth.Core.View;

/// <summary>Counts rendered frames even while the simulation is paused.</summary>
public sealed class LightHistory(int firstFrame)
{
    // With ten frames of bounce, the captured Medium and High jumps settled by frame
    // twenty. Keep the full measured window before blending the mist again.
    public const int Frames = 24;
    int _start = firstFrame;

    public void Restart(int frame) => _start = frame;
    public bool Ready(int frame) => frame - _start >= Frames;

    public static bool Jumped(float previous, float hour)
    {
        if (previous < 0) return false;
        var difference = Math.Abs(hour - previous);
        return Math.Min(difference, 24 - difference) > 0.25f;
    }
}
