using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.People;

/// <summary>
/// Hair from far off. Its volume, its locks and a beard each bring their own coarser cuts (<see cref="MeshData.Lods"/>), worked out
/// on the build's threads with no renderer: the errors are the distances they are drawn from, the sizes how far their shape is off,
/// which is what a shadow goes by. Where the volume comes out of the skin its points stay close together in every cut, or its edge
/// round the temple and the ear is a row of scallops.
/// </summary>
public static class HairFar
{
    /// <summary>
    /// The errors the cuts are drawn by (metres). The third is what stands in at <see cref="FigureCut.Tiers"/>' first distance and the
    /// last at its second, with hair's half as much again.
    /// </summary>
    public static readonly float[] Errors = [0.003f, 0.0048f, 0.0066f, 0.019f];
    /// <summary>How far the shape itself is off in each. (The third is good enough for a shadow close by, the last for one from afar.)</summary>
    public static readonly float[] Sizes = [0.0015f, 0.002f, 0.0024f, 0.01f];

    /// <summary>The side of the cube of points that become one, in each cut of the volume.</summary>
    static readonly float[] Cells = [0.0085f, 0.0128f, 0.028f, 0.052f];
    /// <summary>And along its edge.</summary>
    static readonly float[] EdgeCells = [0.0065f, 0.0085f, 0.014f, 0.030f];

    /// <summary>
    /// The cuts of the volume (and of a hat): all points in a cube of space become the one nearest their middle. It is a smooth shape under a coat of
    /// locks, so this loses less than a millimetre of it, and no hole can open.
    /// </summary>
    public static (float Error, int[] Index)[] Volume(Vector3[] verts, Vector3[] normals, int[] index, Vector3 middle, bool[]? edge = null)
    {
        var cuts = new (float, int[])[Cells.Length];
        System.Threading.Tasks.Parallel.For(0, Cells.Length, l => cuts[l] = (Errors[l], Joined(verts, normals, index, middle, edge, Cells[l], EdgeCells[l])));
        return cuts;
    }

    /// <summary>
    /// A close crop's two coarsest cuts, lifted a little off the head on points of their own (not at the hem): the skin under it is cut coarse
    /// out there too, and its corners came through the hair as spots. Less than a shadow mesh is drawn in by, so it does not shade itself.
    /// </summary>
    public static MeshData Lifted(MeshData d, Vector3[] facing, bool[] hem)
    {
        float[] by = [0, 0, 0.0018f, 0.003f];
        var from = new List<int>(); var verts = new List<Vector3>(d.Verts);
        for (int l = 2; l < d.Lods!.Length; l++)
        {
            var to = new Dictionary<int, int>();
            var index = d.Lods[l].Index;
            for (int i = 0; i < index.Length; i++)
            {
                int v = index[i];
                if (hem[v]) continue;
                if (!to.TryGetValue(v, out int at)) { to[v] = at = verts.Count; verts.Add(d.Verts[v] + facing[v] * by[l]); from.Add(v); }
                index[i] = at;
            }
        }
        T[] More<T>(T[] all, int stride)
        {
            var o = new T[all.Length + from.Count * stride];
            all.CopyTo(o, 0);
            for (int i = 0; i < from.Count; i++) Array.Copy(all, from[i] * stride, o, all.Length + i * stride, stride);
            return o;
        }
        d.Normals = More(d.Normals, 1); d.Colors = More(d.Colors!, 1); d.Uvs = More(d.Uvs!, 1); d.Tangents = More(d.Tangents!, 4);
        d.Bones = More(d.Bones, 4); d.Weights = More(d.Weights, 4); d.Verts = verts.ToArray();
        return d;
    }

    static int[] Joined(Vector3[] verts, Vector3[] normals, int[] index, Vector3 middle, bool[]? edge, float wide, float close)
    {
        var of = new int[verts.Length];
        var cubes = new Dictionary<(int, int, int, bool, bool), int>();
        var sum = new List<Vector3>(); var count = new List<int>();
        for (int v = 0; v < verts.Length; v++)
        {
            var p = verts[v] - middle;
            bool fine = edge is not null && edge[v]; float cell = fine ? close : wide;
            // (The hair's inside and its outside stay apart where it is thin.)
            var key = ((int)MathF.Floor(p.X / cell + 0.5f), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell), p.X * normals[v].X + p.Z * normals[v].Z + MathF.Max(0, p.Y) * normals[v].Y > 0, fine);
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
