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

    // Start with half-metre cells. Both faces of a shared edge ask exactly
    // the same question, so they agree on extra vertices at a bank or rim.
    const double Cell = .5;
    // Drawn below the ground there is a gap under a shoe. Drawn above it the
    // sole is in the grass, which hides more: so the foot of a bank, where
    // small triangles crowd (and cost the card most), is let off lighter.
    const double Below = .013, Above = .02;
    static bool Off(double ground) => ground > Below || ground < -Above;

    public static void Surface(IReadOnlyList<FieldTerrain> patches, double left, double top, double right, double bottom,
        Action<Vec3, Vec3, Vec3> face)
    {
        var samples = new Dictionary<Vec2, double>();
        Vec3 Sample(double x, double z)
        {
            var key = new Vec2(x, z);
            if (!samples.TryGetValue(key, out var y)) samples[key] = y = Occupy.TerrainHeight(patches, x, z);
            return new(x, y, z);
        }

        Vec3 Mid(Vec3 a, Vec3 b) => Sample((a.X + b.X) / 2, (a.Z + b.Z) / 2);
        double Split(Vec3 a, Vec3 b)
        {
            double dx = a.X - b.X, dz = a.Z - b.Z;
            double length2 = dx * dx + dz * dz;
            // Never stop by the depth of one face: the neighbour may have
            // reached the same edge by a shorter route. Midpoints must lie on
            // a 1/512 m lattice. Each split halves area, so a half-metre
            // triangle admits at most 16 splits along any branch.
            var x = (a.X + b.X) * 256;
            var z = (a.Z + b.Z) * 256;
            if (x != Math.Truncate(x) || z != Math.Truncate(z)) return 0;
            var mid = Mid(a, b);
            double chord = (a.Y + b.Y) / 2;
            return Off(mid.Y - chord) || Off(Mid(a, mid).Y - (a.Y + chord) / 2) || Off(Mid(mid, b).Y - (chord + b.Y) / 2) ? length2 : 0;
        }
        void Triangle(Vec3 a, Vec3 b, Vec3 c)
        {
            var ab = Split(a, b);
            var bc = Split(b, c);
            var ca = Split(c, a);
            var longest = Math.Max(ab, Math.Max(bc, ca));
            if (longest == 0) { face(a, b, c); return; }
            if (longest == bc) (a, b, c) = (b, c, a);
            else if (longest == ca) (a, b, c) = (c, a, b);
            var mid = Mid(a, b);
            Triangle(a, mid, c);
            Triangle(mid, b, c);
        }
        Visit(patches, left, top, right, bottom, (l, t, r, b) =>
        {
            var a = Sample(l, t);
            var east = Sample(r, t);
            var opposite = Sample(r, b);
            var south = Sample(l, b);
            if (r - l > Cell || b - t > Cell)
            {
                face(a, east, opposite);
                face(a, opposite, south);
                return;
            }
            Triangle(a, east, opposite);
            Triangle(a, opposite, south);
        });
    }

    static void Visit(IReadOnlyList<FieldTerrain> patches, double left, double top, double right, double bottom,
        Action<double, double, double, double> quad)
    {
        var width = right - left;
        var depth = bottom - top;
        if (width > Cell || depth > Cell)
        {
            for (var i = 0; i < patches.Count; i++)
            {
                var p = patches[i];
                var dx = p.X - Math.Clamp(p.X, left, right);
                var dz = p.Z - Math.Clamp(p.Z, top, bottom);
                if (dx * dx + dz * dz >= p.Radius * p.Radius) continue;
                if (width >= depth)
                {
                    var mid = left + Math.Max(Cell, Math.Floor(width / (2 * Cell)) * Cell);
                    Visit(patches, left, top, mid, bottom, quad);
                    Visit(patches, mid, top, right, bottom, quad);
                }
                else
                {
                    var mid = top + Math.Max(Cell, Math.Floor(depth / (2 * Cell)) * Cell);
                    Visit(patches, left, top, right, mid, quad);
                    Visit(patches, left, mid, right, bottom, quad);
                }
                return;
            }
        }
        quad(left, top, right, bottom);
    }
}
