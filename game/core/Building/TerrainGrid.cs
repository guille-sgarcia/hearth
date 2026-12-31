using System;
using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>Refine only the lawn cells touched by a ground edit. Split on the same
/// eighth-metre lattice on both sides of a cell boundary, even for unequal cells.</summary>
public static class TerrainGrid
{
    public const double Step = 0.125;

    /// <summary>First crossing of the edited lawn along a descending unit ray.
    /// March only between the highest possible crest and deepest hollow.</summary>
    public static Vec3 Pick(IReadOnlyList<FieldTerrain> patches, Vec3 origin, Vec3 direction)
    {
        if (direction.Y >= -0.001) throw new ArgumentOutOfRangeException(nameof(direction));
        Vec3 At(double t) => new(origin.X + direction.X * t, origin.Y + direction.Y * t, origin.Z + direction.Z * t);
        double high = 0, low = 0;
        foreach (var p in patches)
        {
            if (p.Height > 0) high += p.Height;
            else low += p.Height;
        }
        // A ground pick cannot be farther away than the diagonal of the
        // playable lane. Bound the march even with a near-horizontal camera.
        var from = Math.Max(0, (high - origin.Y) / direction.Y);
        var flat = -origin.Y / direction.Y;
        if (flat > 256 || from > 256) return At(flat);
        var end = Math.Min(256, (low - origin.Y) / direction.Y);
        bool Above(double t)
        {
            var point = At(t);
            return point.Y > Occupy.TerrainHeight(patches, point.X, point.Z);
        }
        while (from < end && Above(from)) from += Step / 2;
        var before = Math.Max(0, from - Step / 2);
        for (int i = 0; i < 12; i++)
        {
            var mid = (before + from) / 2;
            if (Above(mid)) before = mid;
            else from = mid;
        }
        return At(from);
    }

    public static void Visit(IReadOnlyList<FieldTerrain> patches, double left, double top, double right, double bottom,
        Action<double, double, double, double> quad)
    {
        var width = right - left;
        var depth = bottom - top;
        if (width > Step || depth > Step)
        {
            for (var i = 0; i < patches.Count; i++)
            {
                var p = patches[i];
                var dx = p.X - Math.Clamp(p.X, left, right);
                var dz = p.Z - Math.Clamp(p.Z, top, bottom);
                if (dx * dx + dz * dz >= p.Radius * p.Radius) continue;
                if (width >= depth)
                {
                    var mid = left + Math.Max(Step, Math.Floor(width / (2 * Step)) * Step);
                    Visit(patches, left, top, mid, bottom, quad);
                    Visit(patches, mid, top, right, bottom, quad);
                }
                else
                {
                    var mid = top + Math.Max(Step, Math.Floor(depth / (2 * Step)) * Step);
                    Visit(patches, left, top, right, mid, quad);
                    Visit(patches, left, mid, right, bottom, quad);
                }
                return;
            }
        }
        quad(left, top, right, bottom);
    }
}
