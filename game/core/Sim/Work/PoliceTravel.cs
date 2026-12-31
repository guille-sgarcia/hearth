using System;
using System.Collections.Generic;
using System.Linq;

using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

internal static class PoliceTravel
{
    // Approach and leave the car on foot. Only the carriageway leg uses the lane ride speed.
    internal static List<Waypoint>? Route(Agent a, Waypoint goal)
    {
        var (x, z, floor) = (a.X, a.Z, a.Story ?? 0);
        var to = goal.Story ?? 0;
        var route = new List<Waypoint>();
        for (var climbs = 0; floor != to; climbs++)
        {
            // By the stairs of the house they are in, or are going to: the nearest to where one comes out.
            bool up = to > floor;
            var stair = Occupy.WalkField().Stairs.Where(s => (up ? s.FromStory : s.ToStory) == floor)
                .OrderBy(s => double.Hypot(s.Position.X - (up ? goal.X : x), s.Position.Z - (up ? goal.Z : z))).FirstOrDefault();
            if (stair == null || climbs > 3) return null;
            var enter = Actions.StairEnd(stair, up ? stair.Foot : stair.Land, floor);
            if (Leg(x, z, enter.X, enter.Z, floor) is not { } walk) return null;
            route.AddRange(walk);
            floor = up ? stair.ToStory : stair.FromStory;
            var leave = Actions.StairEnd(stair, up ? stair.Land : stair.Foot, floor);
            route.Add(new(leave.X, leave.Z, floor));
            (x, z) = (leave.X, leave.Z);
        }
        if (Leg(x, z, goal.X, goal.Z, floor) is not { } last) return null;
        route.AddRange(last);
        return route;
    }

    static List<Waypoint>? Leg(double x, double z, double u, double v, double story)
    {
        if (story == 0 && Math.Abs(u - x) >= 24)
        {
            const double lane = StreetMap.LANE_Z;
            if (Actions.DutyPath(x, z, x, lane, 0) is { } start && Actions.DutyPath(u, lane, u, v, 0) is { } finish)
            {
                start.Add(new(x, lane));
                start.Add(new(u, lane));
                start.AddRange(finish);
                return start;
            }
        }
        return Actions.DutyPath(x, z, u, v, story);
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
        if (shift.Stuck >= 1 && MakeWay(w, a, shift)) { shift.Stuck = 0; return; }
        if (shift.Stuck >= 2 && (shift.Replans ?? 0) < 2)
        {
            var tail = shift.Waypoints!.Skip(1).ToList();
            if (distance < 3 && RoundCorner(w, a, shift, p)) shift.Waypoints!.AddRange(tail);
            else ReplanAround(w, a, shift);
        }
    }

    /// <summary>
    /// The room behind the front desk is a body and a half deep. A colleague who stands there with nothing to do takes a step to the
    /// side for an officer who has somewhere to be, or neither would ever get past.
    /// </summary>
    static bool MakeWay(World w, Agent a, Action shift)
    {
        if (shift.PoliceOrder == null || Workplaces.InsideWorkplace(a.X, a.Z)?.Id != Station.Id) return false;
        foreach (var other in w.Agents)
        {
            if (other.Id == a.Id || StoryOf(other) != StoryOf(a) || other.Action is not { Type: "shift", WorkplaceId: Station.Id, PoliceOrder: null, Waypoints: null } desk) continue;
            if (double.Hypot(other.X - a.X, other.Z - a.Z) > 1.1) continue;
            Waypoint? best = null;
            var far = double.Hypot(other.X - a.X, other.Z - a.Z);
            for (var turn = 0; turn < 12; turn++)
            {
                var (x, z) = (other.X + Math.Cos(turn * Math.PI / 6) * 0.55, other.Z + Math.Sin(turn * Math.PI / 6) * 0.55);
                var away = double.Hypot(x - a.X, z - a.Z);
                if (away <= far || !GapFits(x, z, StoryOf(other)) || HitsBody(w, other, x, z)) continue;
                (best, far) = (new Waypoint(x, z, StoryOf(other)), away);
            }
            if (best == null) continue;
            (desk.Stage, desk.Waypoints, desk.Stuck) = ("return", new List<Waypoint> { best }, 0);
            return true;
        }
        return false;
    }
}
