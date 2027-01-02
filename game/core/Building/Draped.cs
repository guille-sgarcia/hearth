using System;
using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>
/// The shape of what lies on a shaped lawn: paving and planting, cut from squares small enough to follow it, and the cuts that
/// let a rug's own mesh do the same. Only numbers, so that a test can lay one thing over another and look which is on top.
/// </summary>
public sealed class Draped
{
    /// <summary>The side of a square. The lawn itself is drawn from no smaller ones but at a bank's edge.</summary>
    public const double Cell = .125;
    const double Skirt = .09;

    public readonly List<Vec3> At = new(), Normal = new();
    public readonly List<int> Index = new();

    /// <summary>
    /// A rectangle along a to b, <paramref name="width"/> across: its top at the ground's height (<paramref name="ground"/>) and
    /// <paramref name="over"/> more, its sides down into the grass.
    /// </summary>
    public void Add(Vec2 a, Vec2 b, double width, Func<Vec2, double> ground, Func<Vec2, double> over)
    {
        var length = Geom.Dist(a, b);
        if (length < 1e-3) return;
        double ux = (b.X - a.X) / length, uz = (b.Z - a.Z) / length;
        int n = Math.Max(1, (int)Math.Ceiling(length / Cell)), m = Math.Max(1, (int)Math.Ceiling(width / Cell));
        double ds = length / n, dt = width / m;
        Vec2 P(int i, int j) => new(a.X + ux * ds * i - uz * (dt * j - width / 2), a.Z + uz * ds * i + ux * (dt * j - width / 2));
        // (One square more all round: the slope at the edge is the ground's own.)
        var high = new double[(n + 3) * (m + 3)];
        for (int j = -1; j <= m + 1; j++)
            for (int i = -1; i <= n + 1; i++) high[(j + 1) * (n + 3) + i + 1] = ground(P(i, j));
        double H(int i, int j) => high[(j + 1) * (n + 3) + i + 1];
        var first = At.Count;
        for (int j = 0; j <= m; j++)
            for (int i = 0; i <= n; i++)
            {
                var p = P(i, j);
                double along = (H(i + 1, j) - H(i - 1, j)) / (2 * ds), across = (H(i, j + 1) - H(i, j - 1)) / (2 * dt);
                double nx = -ux * along + uz * across, nz = -uz * along - ux * across, size = Math.Sqrt(nx * nx + 1 + nz * nz);
                At.Add(new(p.X, H(i, j) + over(p), p.Z));
                Normal.Add(new(nx / size, 1 / size, nz / size));
            }
        for (int j = 0; j < m; j++)
            for (int i = 0; i < n; i++)
            {
                int p = first + j * (n + 1) + i;
                Face(p, p + 1, p + n + 2, new(0, 1, 0));
                Face(p, p + n + 2, p + n + 1, new(0, 1, 0));
            }
        Vec3 u = new(ux, 0, uz), v = new(-uz, 0, ux);
        static Vec3 Back(Vec3 way) => new(-way.X, 0, -way.Z);
        for (int i = 0; i < n; i++)
        {
            Side(first + i, first + i + 1, Back(v));
            Side(first + m * (n + 1) + i, first + m * (n + 1) + i + 1, v);
        }
        for (int j = 0; j < m; j++)
        {
            Side(first + j * (n + 1), first + (j + 1) * (n + 1), Back(u));
            Side(first + j * (n + 1) + n, first + (j + 1) * (n + 1) + n, u);
        }
    }

    void Side(int p, int q, Vec3 outward)
    {
        int at = At.Count;
        static Vec3 Down(Vec3 corner) => new(corner.X, corner.Y - Skirt, corner.Z);
        foreach (var corner in new[] { At[p], At[q], Down(At[q]), Down(At[p]) })
        {
            At.Add(corner);
            Normal.Add(outward);
        }
        Face(at, at + 1, at + 2, outward);
        Face(at, at + 2, at + 3, outward);
    }

    void Face(int p, int q, int r, Vec3 outward)
    {
        // (The engine's front faces run clockwise.)
        double ax = At[q].X - At[p].X, ay = At[q].Y - At[p].Y, az = At[q].Z - At[p].Z, bx = At[r].X - At[p].X, by = At[r].Y - At[p].Y, bz = At[r].Z - At[p].Z;
        if ((ay * bz - az * by) * outward.X + (az * bx - ax * bz) * outward.Y + (ax * by - ay * bx) * outward.Z > 0) (q, r) = (r, q);
        Index.Add(p); Index.Add(q); Index.Add(r);
    }

    /// <summary>The planting's top at a point (house metres): lower where a path or the plot's own front walk runs over it.</summary>
    public static double PlantingOver(Yard? yard, IReadOnlyList<(Vec2 A, Vec2 B)> walk, Vec2 at) => yard != null && YardGround.OnPath(yard, at, 0) || YardGround.OnWalk(walk, at) ? YardGround.PlantingUnderPath : YardGround.PlantingTop;

    /// <summary>
    /// Cut a mesh's triangles until no edge is longer than <paramref name="most"/>, in x and z. Each new corner is the middle of two
    /// others, given in order (so its colour, texture place and the rest can be worked out the same way), numbered on from the last old one.
    /// An edge two triangles share is cut once, for both.
    /// </summary>
    public static (List<(int A, int B)> Middles, List<int> Index) Cut(IReadOnlyList<Vec2> corners, IReadOnlyList<int> index, double most)
    {
        var at = new List<Vec2>(corners);
        var middles = new List<(int, int)>();
        var known = new Dictionary<(int, int), int>();
        var made = new List<int>(index.Count);
        int Middle(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (known.TryGetValue(key, out var id)) return id;
            known[key] = id = at.Count;
            at.Add(new((at[key.Item1].X + at[key.Item2].X) / 2, (at[key.Item1].Z + at[key.Item2].Z) / 2));
            middles.Add(key);
            return id;
        }
        void Triangle(int a, int b, int c)
        {
            double ab = Geom.Dist(at[a], at[b]), bc = Geom.Dist(at[b], at[c]), ca = Geom.Dist(at[c], at[a]), longest = Math.Max(ab, Math.Max(bc, ca));
            if (longest <= most)
            {
                made.Add(a); made.Add(b); made.Add(c);
                return;
            }
            if (longest == bc) (a, b, c) = (b, c, a);
            else if (longest == ca) (a, b, c) = (c, a, b);
            var mid = Middle(a, b);
            Triangle(a, mid, c);
            Triangle(mid, b, c);
        }
        for (int i = 0; i + 2 < index.Count; i += 3) Triangle(index[i], index[i + 1], index[i + 2]);
        return (middles, made);
    }
}
