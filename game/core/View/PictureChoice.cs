using System;
using System.Collections.Generic;

namespace Hearth.Core.View;

/// <summary>
/// The picture a new player starts with, 0 plainest to 2 finest: from what the middle one cost their graphics card when it
/// was tried on the lane, or, where a card cannot be timed, from what kind of card it is.
/// </summary>
public static class PictureChoice
{
    public const int Low = 0, Medium = 1, High = 2;
    /// <summary>The fine picture costs about this many times the middle one (docs/speed.md), and more where the street is busiest than where it was timed.</summary>
    public const double HighOverMedium = 2.4, Worst = 1.25;
    /// <summary>The frames looked at, and those let by before them.</summary>
    public const int Frames = 45, Skip = 15;

    /// <summary>What the test was made on: the card, the window it drew in, and whether the machine ran on its battery.</summary>
    public readonly record struct Trial(string Card, int Width, int Height, bool Battery)
    {
        public double Pixels => (double)Width * Height;
    }

    /// <summary>
    /// The start's own choice has to be made again: another card, a window of quite another size, or it was made on battery and
    /// there is mains now. What the player chose (no trial kept with it) stands whatever changes.
    /// </summary>
    public static bool Again(Trial? then, Trial now)
    {
        if (then is not { } was) return false;
        if (was.Card != now.Card || (was.Battery && !now.Battery)) return true;
        return was.Pixels <= 0 || Fair(true, now.Width, now.Height) && (now.Pixels / was.Pixels is > 1.5 or < 1 / 1.5);
    }

    /// <summary>A window worth timing: in sight, and more than a stamp.</summary>
    public static bool Fair(bool seen, int width, int height) => seen && width >= 640 && height >= 360;

    /// <param name="costs">Milliseconds the card took for each frame of the middle picture; none, or noughts, where it cannot say.</param>
    /// <param name="fps">The frame rate to hold.</param>
    /// <param name="strong">A card of its own, or one known to be good: what is gone by when there are no times.</param>
    public static int Of(IReadOnlyList<double> costs, double fps, bool strong)
    {
        var known = new List<double>();
        foreach (var cost in costs) if (cost > 0 && double.IsFinite(cost)) known.Add(cost);
        if (known.Count < Frames / 2) return strong ? Medium : Low;
        known.Sort();
        var cost_ = known[known.Count / 2] * Worst;
        var budget = 1000 / Math.Max(1, fps);
        // (A little over is still the middle one: the render scale comes down to fit, which looks better than going without its light.)
        return cost_ * HighOverMedium <= budget ? High : cost_ <= budget * 1.4 ? Medium : Low;
    }
}
