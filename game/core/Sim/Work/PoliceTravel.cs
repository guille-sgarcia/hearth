using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

internal static class PoliceTravel
{
    // Approach and leave the car on foot. Only the carriageway leg uses the lane ride speed.
    internal static List<Waypoint>? Route(Agent a, Waypoint goal)
    {
        List<Waypoint>? Walk(double x, double z, double u, double v) =>
            Grid.FindPath(x, z, u, v, a.Story ?? 0, lived: true)?.Select(p => new Waypoint(p.X, p.Z)).ToList();
        if ((a.Story ?? 0) == 0 && Math.Abs(goal.X - a.X) >= 24)
        {
            const double lane = StreetMap.LANE_Z;
            if (Walk(a.X, a.Z, a.X, lane) is { } start && Walk(goal.X, lane, goal.X, goal.Z) is { } finish)
            {
                start.Add(new(a.X, lane));
                start.Add(new(goal.X, lane));
                start.AddRange(finish);
                return start;
            }
        }
        return Walk(a.X, a.Z, goal.X, goal.Z);
    }

    internal static bool Clear(Agent a, Waypoint p)
    {
        for (int i = 1; i < 16; i++)
            if (Grid.BodyBlocked(a.X + (p.X-a.X)*i/16, a.Z + (p.Z-a.Z)*i/16, .02, a.Story ?? 0)) return false;
        return true;
    }

    internal static bool Drive(World w, Agent a, Action shift, Waypoint p, double seconds)
    {
        if (shift.PoliceOrder is not { } order) return false;
        var dx = p.X - a.X;
        order.Riding = p.Z == StreetMap.LANE_Z && Math.Abs(a.Z - p.Z) < .16 && (order.Riding || Math.Abs(dx) > 20);
        if (!order.Riding) return false;
        var next = a.X + Math.CopySign(Math.Min(Math.Abs(dx), Actions.RIDE_SPEED * seconds), dx);
        if (Bodies.BlockedByBody(w, a, next, p.Z))
        {
            shift.Stuck = (shift.Stuck ?? 0) + seconds;
            if (shift.Stuck < 3) return true;
            // Get out and walk the rest with a new route around the obstruction.
            order.Riding = false;
            var path = Grid.FindPath(a.X, a.Z, p.X, p.Z, lived: true);
            if (path == null) return false;
            shift.Waypoints!.RemoveAt(0);
            shift.Waypoints.InsertRange(0, path.Select(t => new Waypoint(t.X, t.Z)));
            shift.Stuck = 0;
            return true;
        }
        shift.Stuck = 0;
        a.X = next;
        a.Z = p.Z;
        a.Yaw = Math.CopySign(Math.PI / 2, dx);
        if (Math.Abs(p.X - next) < .15) order.Riding = false;
        return true;
    }
}
