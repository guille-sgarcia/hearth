using System;
using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>Openings in the seven houses of cinder-lane.glb. LaneOpeningTests checks the
/// reveals in the inside wall meshes, the glass, the door heads and the tops of the walls.</summary>
internal static class LaneOpenings
{
    // Each repeated wall section has the same cuts. Distances run from the lesser X or Z
    // to the near jamb. The visible glass is narrower than the hole in the wall.
    static ReadOnlySpan<double> Jambs(double length) => Math.Round(length, 4) switch
    {
        3.95 => [.7075, 2.3225],
        4.45 => [.8325, 2.6975],
        4.95 => [.9575, 3.0725],
        8 => [.81, 2.63, 4.45, 6.27],
        9 => [.935, 3.005, 5.075, 7.145],
        10 => [1.06, 3.38, 5.7, 8.02],
        11 => [1.185, 3.755, 6.325, 8.895],
        12 => [1.31, 4.13, 6.95, 9.77],
        _ => throw new ArgumentOutOfRangeException(nameof(length)),
    };

    // The Birch and Cedar wall meshes sit under a raised parent. Their door frames
    // and finished floors are siblings of that parent, so they do not share the lift.
    public static double Lift(string lot) => lot is "birch-house" or "cedar-house" ? .17 : 0;

    public static List<Opening> Windows(string wall, double length, double lift)
    {
        var starts = Jambs(length);
        var windows = new List<Opening>(starts.Length);
        for (var i = 0; i < starts.Length; i++)
            windows.Add(new Opening
            {
                Id = $"{wall}-light-{i}", WallId = wall, Kind = "window", Style = "porch",
                Along = starts[i], Width = .92, Sill = .92 + lift, Height = 1.05, Paid = 0,
            });
        return windows;
    }

    // The frame projects 25–32 mm into the original 1.10 m walk gap on each side.
    // Keep that gap only for the original entry. Moving or replacing it changes the path.
    public static (double Along, double Width) Passage(Opening door)
    {
        if (door.Id.StartsWith("front-", StringComparison.Ordinal) && door.WallId == "entry-" + door.Id[6..] &&
            (door.Along, door.Width, door.Height) is (.53, 1.05, 2.435) or (.532, 1.036, 2.36))
            return (.5, 1.1);
        return (door.Along, door.Width);
    }

    public static Opening Front(Opening door, bool ash)
    {
        // Measure the clear span under the head. A door runs to ground in the building
        // model, including the raised threshold below the moving leaf.
        return ash ? door with { Along = .53, Width = 1.05, Height = 2.435 }
                   : door with { Along = .532, Width = 1.036, Height = 2.36 };
    }
}
