using System;
using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>Refine only the lawn cells touched by a ground edit. Split on the same
/// eighth-metre lattice on both sides of a cell boundary, even for unequal cells.</summary>
public static class TerrainGrid
{
    public const double Step = 0.125;

    /// <summary>
    /// Where a ray (its direction a unit long) first meets ground that is raised or hollowed, and how far along it that is.
    /// Null: it meets none, or level lawn first. It may also look up, as a low camera does at a hill.
    /// </summary>
    public static (Vec3 At, double Far)? Meet(IReadOnlyList<FieldTerrain> patches, Vec3 origin, Vec3 direction, double reach = 120)
    {
        if (patches.Count == 0) return null;
        double high = 0, low = 0, left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (var p in patches)
        {
            if (p.Height > 0) high += p.Height;
            else low += p.Height;
            left = Math.Min(left, p.X - p.Radius); right = Math.Max(right, p.X + p.Radius);
            top = Math.Min(top, p.Z - p.Radius); bottom = Math.Max(bottom, p.Z + p.Radius);
        }
        (high, low) = (high + .01, low - .01);
        double from = 0, to = reach;
        // Only through the box that holds all of it.
        bool Clip(double start, double go, double min, double max)
        {
            if (Math.Abs(go) < 1e-12) return start >= min && start <= max;
            double a = (min - start) / go, b = (max - start) / go;
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
            return from <= to;
        }
        if (!Clip(origin.X, direction.X, left, right) || !Clip(origin.Z, direction.Z, top, bottom) || !Clip(origin.Y, direction.Y, low, high)) return null;
        Vec3 At(double t) => new(origin.X + direction.X * t, origin.Y + direction.Y * t, origin.Z + direction.Z * t);
        bool Above(double t)
        {
            var point = At(t);
            return point.Y > Occupy.TerrainHeight(patches, point.X, point.Z);
        }
        // (In from the side and under the street: it went through level lawn to get there. Or the eye itself is in a hill.)
        if (!Above(from)) return null;
        var before = from;
        var next = from;
        while (Above(next))
        {
            if (next >= to) return null;
            before = next;
            next = Math.Min(to, next + Step / 2);
        }
        for (int i = 0; i < 16; i++)
        {
            var mid = (before + next) / 2;
            if (Above(mid)) before = mid;
            else next = mid;
        }
        var hit = At(next);
        return Math.Abs(Occupy.TerrainHeight(patches, hit.X, hit.Z)) < 1e-4 ? null : (hit, next);
    }

    // Start with half-metre cells. Both faces of a shared edge ask exactly
    // the same question, so they agree on extra vertices at a bank or rim.
    const double Cell = .5;
    const double Error = .011;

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
            if (Math.Abs(mid.Y - chord) > Error ||
                Math.Abs(Mid(a, mid).Y - (a.Y + chord) / 2) > Error ||
                Math.Abs(Mid(mid, b).Y - (chord + b.Y) / 2) > Error) return length2;
            return 0;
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
