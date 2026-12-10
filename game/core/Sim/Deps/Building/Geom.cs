using System;
using System.Collections.Generic;
using Hearth.Core.Sim.Deps.Js;

namespace Hearth.Core.Sim.Deps.Building;

/// <summary>A wall's direction: length, unit vector and yaw.</summary>
public readonly record struct WallFrameInfo(double Length, double Ux, double Uz, double Yaw);

/// <summary>geom.ts</summary>
public static class Geom
{
    public static double Dist(Vec2 a, Vec2 b) => JsMath.Hypot(b.X - a.X, b.Z - a.Z);

    public static bool Finite(double value) => double.IsFinite(value);

    public static bool FinitePoint(Vec2 point) => Finite(point.X) && Finite(point.Z);

    public static double ProjectT(Vec2 a, Vec2 b, Vec2 point)
    {
        var abx = b.X - a.X;
        var abz = b.Z - a.Z;
        var len2 = abx * abx + abz * abz;
        if (len2 < 1e-12) return 0;
        return ((point.X - a.X) * abx + (point.Z - a.Z) * abz) / len2;
    }

    public static double DistToSegment(Vec2 a, Vec2 b, Vec2 point)
    {
        var t = Math.Min(1, Math.Max(0, ProjectT(a, b, point)));
        var x = a.X + (b.X - a.X) * t;
        var z = a.Z + (b.Z - a.Z) * t;
        return JsMath.Hypot(point.X - x, point.Z - z);
    }

    public static Vec2 Lerp(Vec2 a, Vec2 b, double t) => new(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);

    /// <summary>Proper crossing. Shared endpoints and T-junctions are not crossings.</summary>
    public static bool SegmentsCross(Vec2 a, Vec2 b, Vec2 c, Vec2 d)
    {
        var abx = b.X - a.X;
        var abz = b.Z - a.Z;
        var c1 = abx * (c.Z - a.Z) - abz * (c.X - a.X);
        var c2 = abx * (d.Z - a.Z) - abz * (d.X - a.X);
        var cdx = d.X - c.X;
        var cdz = d.Z - c.Z;
        var d1 = cdx * (a.Z - c.Z) - cdz * (a.X - c.X);
        var d2 = cdx * (b.Z - c.Z) - cdz * (b.X - c.X);
        const double eps = 1e-8;
        if (Math.Abs(c1) <= eps || Math.Abs(c2) <= eps || Math.Abs(d1) <= eps || Math.Abs(d2) <= eps) return false;
        return c1 * c2 < 0 && d1 * d2 < 0;
    }

    public static bool CollinearOverlap(Vec2 a, Vec2 b, Vec2 c, Vec2 d, double clearance)
    {
        var abx = b.X - a.X;
        var abz = b.Z - a.Z;
        var len = JsMath.Hypot(abx, abz);
        if (len < 1e-8) return false;
        var ux = abx / len;
        var uz = abz / len;
        var px = -uz;
        var pz = ux;
        var distC = Math.Abs((c.X - a.X) * px + (c.Z - a.Z) * pz);
        var distD = Math.Abs((d.X - a.X) * px + (d.Z - a.Z) * pz);
        if (distC > clearance || distD > clearance) return false;
        double Proj(Vec2 point) => (point.X - a.X) * ux + (point.Z - a.Z) * uz;
        var c0 = Proj(c);
        var c1 = Proj(d);
        var lo = Math.Max(0, Math.Min(c0, c1));
        var hi = Math.Min(len, Math.Max(c0, c1));
        return hi - lo > 0.05;
    }

    public static double PolygonArea(IReadOnlyList<Vec2> poly)
    {
        double sum = 0;
        for (var i = 0; i < poly.Count; i += 1)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            sum += a.X * b.Z - b.X * a.Z;
        }
        return sum / 2;
    }

    public static Vec2 Centroid(IReadOnlyList<Vec2> poly)
    {
        if (poly.Count == 0) return new Vec2(0, 0);
        double x = 0;
        double z = 0;
        foreach (var point in poly)
        {
            x += point.X;
            z += point.Z;
        }
        return new Vec2(x / poly.Count, z / poly.Count);
    }

    public static bool PointInPolygon(Vec2 point, IReadOnlyList<Vec2> poly)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i, i += 1)
        {
            var a = poly[j];
            var b = poly[i];
            if (DistToSegment(a, b, point) <= 1e-6) return true;
            var crosses = a.Z > point.Z != b.Z > point.Z;
            if (!crosses) continue;
            var x = ((b.X - a.X) * (point.Z - a.Z)) / (b.Z - a.Z) + a.X;
            if (point.X < x) inside = !inside;
        }
        return inside;
    }

    /// <summary>Local household point to the city plane. Yaw matches Three.js rotation.y.</summary>
    public static Vec2 LocalToCity(CityAnchor anchor, Vec2 point)
    {
        var c = Math.Cos(anchor.Yaw);
        var s = Math.Sin(anchor.Yaw);
        return new Vec2(anchor.X + point.X * c + point.Z * s, anchor.Z - point.X * s + point.Z * c);
    }

    public static Vec2 CityToLocal(CityAnchor anchor, Vec2 point)
    {
        var dx = point.X - anchor.X;
        var dz = point.Z - anchor.Z;
        var c = Math.Cos(anchor.Yaw);
        var s = Math.Sin(anchor.Yaw);
        return new Vec2(dx * c - dz * s, dx * s + dz * c);
    }

    public static WallFrameInfo? WallFrame(Vec2 a, Vec2 b)
    {
        var length = Dist(a, b);
        if (length < 1e-8) return null;
        return new WallFrameInfo(length, (b.X - a.X) / length, (b.Z - a.Z) / length, Math.Atan2(b.X - a.X, b.Z - a.Z));
    }

    public static Vec2? PointAlong(Vec2 a, Vec2 b, double along)
    {
        if (WallFrame(a, b) is not { } frame) return null;
        return new Vec2(a.X + frame.Ux * along, a.Z + frame.Uz * along);
    }
}
