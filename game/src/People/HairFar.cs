using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.People;

/// <summary>
/// Hair from far off. Its volume, its locks and a beard each bring their own coarser cuts (<see cref="MeshData.Lods"/>), worked out
/// on the build's threads with no renderer: the errors are the distances they are drawn from, the sizes how far their shape is off,
/// which is what a shadow goes by.
/// </summary>
public static class HairFar
{
    /// <summary>
    /// The errors the cuts are drawn by (metres). The third is what stands in at <see cref="FigureCut.Tiers"/>' first distance and the
    /// last at its second, with hair's half as much again.
    /// </summary>
    public static readonly float[] Errors = [0.003f, 0.0048f, 0.0066f, 0.019f];
    /// <summary>How far the shape itself is off in each. (The third is good enough for a shadow at any distance.)</summary>
    public static readonly float[] Sizes = [0.0015f, 0.002f, 0.0024f, 0.01f];

    /// <summary>The side of the cube of points that become one, in each cut of the volume.</summary>
    static readonly float[] Cells = [0.008f, 0.012f, 0.022f, 0.034f];

    /// <summary>
    /// The cuts of the volume (and of a hat): all points in a cube of space become the one nearest their middle. It is a smooth shape under a coat of
    /// locks, so this loses less than a millimetre of it, and no hole can open.
    /// </summary>
    public static (float Error, int[] Index)[] Volume(Vector3[] verts, Vector3[] normals, int[] index, Vector3 middle)
    {
        var cuts = new (float, int[])[Cells.Length];
        System.Threading.Tasks.Parallel.For(0, Cells.Length, l => cuts[l] = (Errors[l], Joined(verts, normals, index, middle, Cells[l])));
        return cuts;
    }

    static int[] Joined(Vector3[] verts, Vector3[] normals, int[] index, Vector3 middle, float cell)
    {
        var of = new int[verts.Length];
        var cubes = new Dictionary<(int, int, int, bool), int>();
        var sum = new List<Vector3>(); var count = new List<int>();
        for (int v = 0; v < verts.Length; v++)
        {
            var p = verts[v] - middle;
            // (The hair's inside and its outside stay apart where it is thin.)
            var key = ((int)MathF.Floor(p.X / cell + 0.5f), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell), p.X * normals[v].X + p.Z * normals[v].Z + MathF.Max(0, p.Y) * normals[v].Y > 0);
            if (!cubes.TryGetValue(key, out int c)) { cubes[key] = c = sum.Count; sum.Add(Vector3.Zero); count.Add(0); }
            of[v] = c; sum[c] += verts[v]; count[c]++;
        }
        var best = new int[sum.Count]; var near = new float[sum.Count];
        Array.Fill(near, float.MaxValue);
        for (int v = 0; v < verts.Length; v++)
        {
            int c = of[v];
            float d = verts[v].DistanceSquaredTo(sum[c] / count[c]);
            if (d < near[c]) { near[c] = d; best[c] = v; }
        }
        var output = new List<int>(); var had = new HashSet<(int, int, int)>();
        for (int i = 0; i < index.Length; i += 3)
        {
            int a = of[index[i]], b = of[index[i + 1]], c = of[index[i + 2]];
            if (a == b || b == c || c == a) continue;
            // (Turned so its least corner is first: the same triangle is made by many.)
            var key = a < b && a < c ? (a, b, c) : b < c ? (b, c, a) : (c, a, b);
            if (had.Add(key)) output.AddRange([best[a], best[b], best[c]]);
        }
        return output.ToArray();
    }
}
