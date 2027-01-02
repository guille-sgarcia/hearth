using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;

namespace Hearth.Core.Sim;

/// <summary>
/// Who can see whom: the same floor, near enough, and no wall between. Walls are the lane's own
/// (<see cref="Layout.WALLS"/>, less a house the player has edited), the edited house's, and the Ash
/// loft's; a doorway is a gap in them. Hedges and furniture are low and stop nothing; a window is part
/// of its wall. The wall list is built once and kept until the walk field changes.
/// </summary>
public static class Sight
{
    /// <summary>How far people notice each other, in metres.</summary>
    public const double RANGE = 11;

    sealed class Walls
    {
        public WalkField Field = null!;
        public readonly List<(double Story, Vec2 A, Vec2 B)> Spans = new();
    }

    static Walls? cache;

    static Walls Current()
    {
        var field = Occupy.WalkField();
        var held = cache;
        if (held != null && ReferenceEquals(held.Field, field)) return held;
        var next = new Walls { Field = field };
        foreach (var wall in Layout.WALLS)
        {
            if (wall.Surface == "hedge" || wall.H < 1.5 || field.OmitStructures.Contains(wall.StructureId)) continue;
            var along = wall.Sx >= wall.Sz;
            var hx = along ? wall.Sx / 2 : 0;
            var hz = along ? 0 : wall.Sz / 2;
            next.Spans.Add((0, new Vec2(wall.X - hx, wall.Z - hz), new Vec2(wall.X + hx, wall.Z + hz)));
        }
        foreach (var span in field.Walls) next.Spans.Add((span.Story, span.A, span.B));
        cache = next;
        return next;
    }

    /// <summary>A wall stands between two points on a floor.</summary>
    public static bool Blocked(double ax, double az, double bx, double bz, double story)
    {
        var a = new Vec2(ax, az);
        var b = new Vec2(bx, bz);
        double minX = Math.Min(ax, bx), maxX = Math.Max(ax, bx), minZ = Math.Min(az, bz), maxZ = Math.Max(az, bz);
        var floor = Math.Round(story);
        foreach (var (level, from, to) in Current().Spans)
        {
            if (level != floor) continue;
            if (Math.Max(from.X, to.X) < minX || Math.Min(from.X, to.X) > maxX || Math.Max(from.Z, to.Z) < minZ || Math.Min(from.Z, to.Z) > maxZ) continue;
            if (Geom.SegmentsCross(a, b, from, to)) return true;
        }
        return false;
    }

    public static double Gap(Agent a, Agent b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>Two people could see each other: one floor, within range, no wall between.</summary>
    public static bool Between(Agent a, Agent b, double range = RANGE)
    {
        var story = a.Story ?? 0;
        if (Math.Abs(story - (b.Story ?? 0)) > 0.4) return false;
        if (Gap(a, b) > range) return false;
        return !Blocked(a.X, a.Z, b.X, b.Z, story);
    }

    /// <summary>The other is in front of the viewer (a wide field; anyone within arm's reach counts).</summary>
    public static bool Facing(Agent viewer, Agent other)
    {
        var dx = other.X - viewer.X;
        var dz = other.Z - viewer.Z;
        var far = Math.Sqrt(dx * dx + dz * dz);
        if (far < 1.6) return true;
        return (Math.Sin(viewer.Yaw) * dx + Math.Cos(viewer.Yaw) * dz) / far > -0.1;
    }

    /// <summary>The viewer sees the other now (not asleep, looking roughly their way, nothing between).</summary>
    public static bool Sees(Agent viewer, Agent other, double range = RANGE) =>
        SocialModel.PostureOf(viewer) != "sleep" && Between(viewer, other, range) && Facing(viewer, other);
}
