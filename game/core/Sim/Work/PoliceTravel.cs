using System;
using System.Collections.Generic;
using System.Linq;

using Hearth.Core.Js;

namespace Hearth.Core.Sim;

internal static class PoliceTravel
{
    // Approach and leave the car on foot. Only the carriageway leg uses the lane ride speed.
    internal static List<Waypoint>? Route(Agent a, Waypoint goal)
    {
        List<Waypoint>? Walk(double x, double z, double u, double v) =>
            Actions.DutyPath(x, z, u, v, a.Story ?? 0);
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

public static partial class Actions
{
    // Keep the lane ride separate so smoothing cannot turn it into a diagonal.
    internal static List<Waypoint>? DutyPath(double x, double z, double u, double v, double story)
    {
        var path = Roomy(Grid.FindPath(x, z, u, v, story, lived: true), story, true);
        return path is { Count: > 0 } ? SmoothWaypoints(path.Select(p => new Waypoint(p.X, p.Z, story)).ToList()) : null;
    }

    internal static void DutyStep(World w, Agent a, Action shift, Waypoint p, double distance, double seconds)
    {
        var nx = (p.X - a.X) / distance;
        var nz = (p.Z - a.Z) / distance;
        Slide(w, a, nx, nz, Math.Min(WALK_SPEED * seconds, distance), true);
        Settle(w, a);
        a.Yaw = JsTrig.Atan2(nx, nz);
        shift.Stuck = double.Hypot(p.X - a.X, p.Z - a.Z) < distance - .00001 ? 0 : (shift.Stuck ?? 0) + seconds;
        if (shift.Stuck >= 2 && (shift.Replans ?? 0) < 2)
        {
            var tail = shift.Waypoints!.Skip(1).ToList();
            if (distance < 3 && RoundCorner(w, a, shift, p)) shift.Waypoints!.AddRange(tail);
            else ReplanAround(w, a, shift);
        }
    }
}
