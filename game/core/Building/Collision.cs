using System;
using System.Collections.Generic;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

/// <summary>collision.ts</summary>
public static class Collision
{
    private static bool BlockedByWall(WallSegment wall, IReadOnlyList<Opening> openings, Vec2 point, double radius)
    {
        if (Geom.WallFrame(wall.A, wall.B) is not { } frame) return false;
        var along = (point.X - wall.A.X) * frame.Ux + (point.Z - wall.A.Z) * frame.Uz;
        var across = (point.X - wall.A.X) * -frame.Uz + (point.Z - wall.A.Z) * frame.Ux;
        if (along < -radius || along > frame.Length + radius) return false;
        if (Math.Abs(across) > wall.Thickness / 2 + radius) return false;
        foreach (var opening in openings)
        {
            if (opening.WallId != wall.Id || opening.Kind != "door") continue;
            if (along > opening.Along + radius && along < opening.Along + opening.Width - radius) return false;
        }
        return true;
    }

    /// <summary>
    /// True when a city-space point intersects a wall on `story`.
    /// Door gaps stay walkable. Windows do not. A stair is the climb, not a block.
    /// </summary>
    public static bool PointBlockedInCity(HouseholdModel model, Vec2 point, double radius, double story = 0)
    {
        var local = Geom.CityToLocal(model.CityAnchor, point);
        foreach (var wall in model.Walls)
        {
            if ((wall.Story ?? 0) != story) continue;
            if (BlockedByWall(wall, model.Openings, local, radius)) return true;
        }
        return false;
    }

    /// <summary>
    /// Slide a walker across the city plane. The house is an obstacle in that plane,
    /// not a volume the walker enters through a load.
    /// </summary>
    public static Vec2 SlideInCity(HouseholdModel model, Vec2 pos, Vec2 delta, double radius)
    {
        var distance = JsMath.Hypot(delta.X, delta.Z);
        var steps = Math.Max(1, Math.Ceiling(distance / 0.08));
        var sx = delta.X / steps;
        var sz = delta.Z / steps;
        var x = pos.X;
        var z = pos.Z;
        for (var i = 0; i < steps; i += 1)
        {
            var nx = x + sx;
            var nz = z + sz;
            if (!PointBlockedInCity(model, new Vec2(nx, nz), radius))
            {
                x = nx;
                z = nz;
                continue;
            }
            if (!PointBlockedInCity(model, new Vec2(nx, z), radius)) x = nx;
            else if (!PointBlockedInCity(model, new Vec2(x, nz), radius)) z = nz;
        }
        return new Vec2(x, z);
    }
}
