using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.People;

/// <summary>A rounded volume: its bounds and a signed distance (negative inside).</summary>
public sealed class Shape
{
    public Vector3 Min, Max;
    public required Func<float, float, float, float> Dist;
}

/// <summary>A surface meshed from a field: positions, normals and triangles (three.js winding).</summary>
public sealed class Surface
{
    public float[] Positions = [];
    public float[] Normals = [];
    public int[] Indices = [];
}

/// <summary>
/// A signed distance field on a grid (field.ts): sampling, blending volumes in and out, surface
/// nets meshing, crisp cut edges. Plus the runtime body field of person.ts (meshDistanceField,
/// smoothField) and the skin weigher for cloth.
/// </summary>
public sealed class Field
{
    public int Nx, Ny, Nz;
    public float Cell, Ox, Oy, Oz;
    public float[] Data = [];
    public const float Far = 1e3f;

    public static Field Create(Vector3 min, Vector3 max, float cell)
    {
        int nx = (int)MathF.Ceiling((max.X - min.X) / cell) + 1, ny = (int)MathF.Ceiling((max.Y - min.Y) / cell) + 1, nz = (int)MathF.Ceiling((max.Z - min.Z) / cell) + 1;
        var f = new Field { Nx = nx, Ny = ny, Nz = nz, Cell = cell, Ox = min.X, Oy = min.Y, Oz = min.Z, Data = new float[nx * ny * nz] };
        Array.Fill(f.Data, Far);
        return f;
    }

    public Field Clone() => new() { Nx = Nx, Ny = Ny, Nz = Nz, Cell = Cell, Ox = Ox, Oy = Oy, Oz = Oz, Data = (float[])Data.Clone() };

    public bool Inside(float x, float y, float z) =>
        x > Ox && y > Oy && z > Oz && x < Ox + (Nx - 1) * Cell && y < Oy + (Ny - 1) * Cell && z < Oz + (Nz - 1) * Cell;

    public float Sample(float x, float y, float z)
    {
        float gx = Math.Clamp((x - Ox) / Cell, 0, Nx - 1.001f), gy = Math.Clamp((y - Oy) / Cell, 0, Ny - 1.001f), gz = Math.Clamp((z - Oz) / Cell, 0, Nz - 1.001f);
        int i = (int)gx, j = (int)gy, k = (int)gz;
        float tx = gx - i, ty = gy - j, tz = gz - k;
        int sy = Nx, sz = Nx * Ny;
        int at = i + j * sy + k * sz;
        var d = Data;
        float a = d[at] + (d[at + 1] - d[at]) * tx;
        float b = d[at + sy] + (d[at + sy + 1] - d[at + sy]) * tx;
        float c = d[at + sz] + (d[at + sz + 1] - d[at + sz]) * tx;
        float e = d[at + sz + sy] + (d[at + sz + sy + 1] - d[at + sz + sy]) * tx;
        float ab = a + (b - a) * ty, cd = c + (e - c) * ty;
        return ab + (cd - ab) * tz;
    }

    public static float Smin(float a, float b, float k)
    {
        if (k <= 0) return a < b ? a : b;
        float h = MathF.Max(k - MathF.Abs(a - b), 0) / k;
        return (a < b ? a : b) - h * h * k * 0.25f;
    }
    public static float Smax(float a, float b, float k) => -Smin(-a, -b, k);

    /// <summary>Print a fingerprint of each field made from a mesh (<c>--timings</c>).</summary>
    public static bool Check;

    /// <summary>Copy the slab between two heights.</summary>
    public Field Slice(float yMin, float yMax)
    {
        int j0 = Math.Max(0, (int)MathF.Floor((yMin - Oy) / Cell)), j1 = Math.Min(Ny - 1, (int)MathF.Ceiling((yMax - Oy) / Cell));
        int ny = j1 - j0 + 1;
        var data = new float[Nx * ny * Nz];
        for (int k = 0; k < Nz; k++)
            for (int j = 0; j < ny; j++)
                Array.Copy(Data, (j + j0) * Nx + k * Nx * Ny, data, j * Nx + k * Nx * ny, Nx);
        return new Field { Nx = Nx, Ny = ny, Nz = Nz, Cell = Cell, Ox = Ox, Oy = Oy + j0 * Cell, Oz = Oz, Data = data };
    }

    /// <summary>Change every cell nearer than <paramref name="reach"/>.</summary>
    public void Map(Func<float, float, float, float, float> fn, float reach = Far)
    {
        using var lap = Prof.Lap("map");
        // (Each z layer apart, across the cores: fn must be pure.)
        System.Threading.Tasks.Parallel.For(0, Nz, k =>
        {
            float z = Oz + k * Cell;
            int at = k * Nx * Ny;
            for (int j = 0; j < Ny; j++)
            {
                float y = Oy + j * Cell;
                for (int i = 0; i < Nx; i++, at++)
                {
                    float d = Data[at];
                    if (d < reach) Data[at] = fn(d, Ox + i * Cell, y, z);
                }
            }
        });
    }

    (int, int) Span(float lo, float hi, float origin, int count) =>
        (Math.Max(0, (int)MathF.Floor((lo - origin) / Cell)), Math.Min(count - 1, (int)MathF.Ceiling((hi - origin) / Cell)));

    /// <summary>Blend a shape in ("add"), cut it out ("sub"), or keep only inside it ("and").</summary>
    public void Apply(Shape shape, string mode, float k)
    {
        using var lap = Prof.Lap("apply");
        float pad = k + Cell * 2;
        var (i0, i1) = Span(shape.Min.X - pad, shape.Max.X + pad, Ox, Nx);
        var (j0, j1) = Span(shape.Min.Y - pad, shape.Max.Y + pad, Oy, Ny);
        var (k0, k1) = Span(shape.Min.Z - pad, shape.Max.Z + pad, Oz, Nz);
        float reach = k + Cell * 3;
        for (int kk = k0; kk <= k1; kk++)
        {
            float z = Oz + kk * Cell;
            for (int j = j0; j <= j1; j++)
            {
                float y = Oy + j * Cell;
                int at = i0 + j * Nx + kk * Nx * Ny;
                for (int i = i0; i <= i1; i++, at++)
                {
                    float d = Data[at];
                    if (mode == "add") Data[at] = Smin(d, shape.Dist(Ox + i * Cell, y, z), k);
                    else if (d < reach)
                    {
                        float s = shape.Dist(Ox + i * Cell, y, z);
                        Data[at] = mode == "sub" ? Smax(d, -s, k) : Smax(d, s, k);
                    }
                }
            }
        }
    }

    /// <summary>A softened copy (a 1-2-1 blur along each axis, <paramref name="passes"/> times).</summary>
    public Field Smoothed(int passes = 2)
    {
        using var lap = Prof.Lap("smooth");
        int n = Data.Length;
        var src = Data;
        // (Two grids to pass between, one of them the answer: the passes are even or odd, so the last lands in it.)
        var output = new float[n];
        var spare = System.Buffers.ArrayPool<float>.Shared.Rent(n);
        var dst = passes * 3 % 2 == 1 ? output : spare;
        int[] strides = [1, Nx, Nx * Ny];
        int[] counts = [Nx, Ny, Nz];
        for (int p = 0; p < passes; p++)
            for (int axis = 0; axis < 3; axis++)
            {
                int s = strides[axis], c = counts[axis];
                var from = src; var to = dst;
                // (Each z layer apart, across the cores.)
                System.Threading.Tasks.Parallel.For(0, Nz, k =>
                {
                    var src = from; var dst = to;
                    for (int j = 0; j < Ny; j++)
                    {
                        int row = j * Nx + k * Nx * Ny;
                        if (axis == 0)
                        {
                            int end = row + Nx - 1;
                            dst[row] = (3 * src[row] + src[row + 1]) * 0.25f;
                            for (int at = row + 1; at < end; at++) dst[at] = (src[at - 1] + 2 * src[at] + src[at + 1]) * 0.25f;
                            dst[end] = (src[end - 1] + 3 * src[end]) * 0.25f;
                            continue;
                        }
                        int i = axis == 1 ? j : k;
                        int e2 = row + Nx;
                        if (i == 0) for (int at = row; at < e2; at++) dst[at] = (3 * src[at] + src[at + s]) * 0.25f;
                        else if (i == c - 1) for (int at = row; at < e2; at++) dst[at] = (src[at - s] + 3 * src[at]) * 0.25f;
                        else for (int at = row; at < e2; at++) dst[at] = (src[at - s] + 2 * src[at] + src[at + s]) * 0.25f;
                    }
                });
                src = to;
                dst = ReferenceEquals(to, output) ? spare : output;
            }
        System.Buffers.ArrayPool<float>.Shared.Return(spare);
        if (passes == 0) Data.CopyTo(output, 0);
        return new Field { Nx = Nx, Ny = Ny, Nz = Nz, Cell = Cell, Ox = Ox, Oy = Oy, Oz = Oz, Data = output };
    }

    static readonly int[,] Corner = { { 0, 0, 0 }, { 1, 0, 0 }, { 0, 1, 0 }, { 1, 1, 0 }, { 0, 0, 1 }, { 1, 0, 1 }, { 0, 1, 1 }, { 1, 1, 1 } };
    static readonly int[,] Edges = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };

    /// <summary>Surface nets: one vertex per cell the surface crosses, at the mean of its edge crossings (meshField).</summary>
    public Surface Mesh()
    {
        using var lap = Prof.Lap("mesh field");
        int sy = Nx, sz = Nx * Ny;
        var offsets = new int[8];
        for (int c = 0; c < 8; c++) offsets[c] = Corner[c, 0] + Corner[c, 1] * sy + Corner[c, 2] * sz;
        // (Borrowed: a grid of whole numbers is megabytes, and only the crossed cells are ever read. Every cell is written.)
        int cells = Nx * Ny * Nz;
        var cellVertex = System.Buffers.ArrayPool<int>.Shared.Rent(cells);
        // (Each z layer on its own core: its vertices numbered within the layer, then offset.)
        var layerPos = new List<float>[Math.Max(1, Nz - 1)];
        System.Threading.Tasks.Parallel.For(0, Nz - 1, k =>
        {
            var pos = new List<float>();
            Span<float> v = stackalloc float[8];
            for (int j = 0; j < Ny - 1; j++)
            {
                int b = j * sy + k * sz;
                for (int i = 0; i < Nx - 1; i++, b++)
                {
                    int mask = 0;
                    for (int c = 0; c < 8; c++) { float value = Data[b + offsets[c]]; v[c] = value; if (value < 0) mask |= 1 << c; }
                    if (mask == 0 || mask == 255) { cellVertex[b] = -1; continue; }
                    float px = 0, py = 0, pz = 0; int count = 0;
                    for (int e = 0; e < 12; e++)
                    {
                        int a0 = Edges[e, 0], b0 = Edges[e, 1];
                        float va = v[a0], vb = v[b0];
                        if (va < 0 == vb < 0) continue;
                        float t = va / (va - vb);
                        px += Corner[a0, 0] + (Corner[b0, 0] - Corner[a0, 0]) * t;
                        py += Corner[a0, 1] + (Corner[b0, 1] - Corner[a0, 1]) * t;
                        pz += Corner[a0, 2] + (Corner[b0, 2] - Corner[a0, 2]) * t;
                        count++;
                    }
                    cellVertex[b] = pos.Count / 3;
                    pos.Add(Ox + (i + px / count) * Cell); pos.Add(Oy + (j + py / count) * Cell); pos.Add(Oz + (k + pz / count) * Cell);
                }
                cellVertex[j * sy + k * sz + Nx - 1] = -1;
            }
            for (int at = (Ny - 1) * sy + k * sz, e = at + Nx; at < e; at++) cellVertex[at] = -1;
            layerPos[k] = pos;
        });
        for (int at = Math.Max(0, Nz - 1) * sz; at < cells; at++) cellVertex[at] = -1;
        var first = new int[layerPos.Length + 1];
        for (int k = 0; k < Nz - 1; k++) first[k + 1] = first[k] + layerPos[k].Count / 3;
        var positions = new float[first[Math.Max(0, Nz - 1)] * 3];
        System.Threading.Tasks.Parallel.For(0, Nz - 1, k =>
        {
            int add = first[k];
            if (add != 0) for (int at = k * sz, e = at + sz; at < e; at++) if (cellVertex[at] >= 0) cellVertex[at] += add;
            layerPos[k].CopyTo(positions, add * 3);
        });
        var normals = new float[positions.Length];
        float h = Cell;
        System.Threading.Tasks.Parallel.For(0, (positions.Length / 3 + 1023) / 1024, block =>
        {
            for (int n = block * 1024 * 3, e = Math.Min(positions.Length, n + 1024 * 3); n < e; n += 3)
            {
                float x = positions[n], y = positions[n + 1], z = positions[n + 2];
                float gx = Sample(x + h, y, z) - Sample(x - h, y, z), gy = Sample(x, y + h, z) - Sample(x, y - h, z), gz = Sample(x, y, z + h) - Sample(x, y, z - h);
                float len = MathF.Sqrt(gx * gx + gy * gy + gz * gz); if (len == 0) len = 1;
                normals[n] = gx / len; normals[n + 1] = gy / len; normals[n + 2] = gz / len;
            }
        });
        var layerIdx = new List<int>[Math.Max(1, Nz)];
        System.Threading.Tasks.Parallel.For(1, Math.Max(1, Nz - 1), k =>
        {
            var idx = new List<int>();
            void Quad(int a, int b2, int c, int d, bool flip)
            {
                if (a < 0 || b2 < 0 || c < 0 || d < 0) return;
                if (flip) { idx.Add(a); idx.Add(c); idx.Add(b2); idx.Add(a); idx.Add(d); idx.Add(c); }
                else { idx.Add(a); idx.Add(b2); idx.Add(c); idx.Add(a); idx.Add(c); idx.Add(d); }
            }
            for (int j = 1; j < Ny - 1; j++)
            {
                int at = 1 + j * sy + k * sz;
                for (int i = 1; i < Nx - 1; i++, at++)
                {
                    bool inside = Data[at] < 0;
                    if (inside != Data[at + 1] < 0) Quad(cellVertex[at - sy - sz], cellVertex[at - sz], cellVertex[at], cellVertex[at - sy], !inside);
                    if (inside != Data[at + sy] < 0) Quad(cellVertex[at - 1 - sz], cellVertex[at - 1], cellVertex[at], cellVertex[at - sz], !inside);
                    if (inside != Data[at + sz] < 0) Quad(cellVertex[at - 1 - sy], cellVertex[at - sy], cellVertex[at], cellVertex[at - 1], !inside);
                }
            }
            layerIdx[k] = idx;
        });
        System.Buffers.ArrayPool<int>.Shared.Return(cellVertex);
        int total = 0;
        foreach (var l in layerIdx) total += l?.Count ?? 0;
        var indices = new int[total];
        int o = 0;
        foreach (var l in layerIdx) if (l is not null) { l.CopyTo(indices, o); o += l.Count; }
        return new Surface { Positions = positions, Normals = normals, Indices = indices };
    }

    /// <summary>Sharpen the cut edges of a surface meshed from final = smax(shell, cut) (crispEdges).</summary>
    public static Surface CrispEdges(Surface surface, Field shell, Func<float, float, float, float> cut, Field final)
    {
        using var lap = Prof.Lap("crisp");
        var positions = surface.Positions; var normals = surface.Normals;
        float cell = final.Cell, h = cell * 0.25f, near = cell * 1.6f;
        Vector3 Grad(Func<float, float, float, float> fn, float x, float y, float z) =>
            new((fn(x + h, y, z) - fn(x - h, y, z)) / (2 * h), (fn(x, y + h, z) - fn(x, y - h, z)) / (2 * h), (fn(x, y, z + h) - fn(x, y, z - h)) / (2 * h));
        float ShellAt(float x, float y, float z) => shell.Sample(x, y, z);
        float FinalAt(float x, float y, float z) => final.Sample(x, y, z);
        var outP = (float[])positions.Clone();
        var nor = (float[])normals.Clone();
        for (int n = 0; n < positions.Length; n += 3)
        {
            float x = positions[n], y = positions[n + 1], z = positions[n + 2];
            float c0 = cut(x, y, z);
            if (c0 < -near || c0 > near) continue;
            if (MathF.Abs(final.Sample(x, y, z) - MathF.Max(ShellAt(x, y, z), c0)) > cell * 0.5f) continue;
            {
                var g = Grad(cut, x, y, z);
                float l = g.Length();
                float past = cell - c0 / l;
                if (l < 1e-6f || cut(x + g.X / l * past, y + g.Y / l * past, z + g.Z / l * past) < cell * 0.3f) continue;
            }
            float ox = x, oy = y, oz = z;
            bool onShell = false;
            for (int it = 0; it < 4; it++)
            {
                float c = cut(x, y, z);
                var g = Grad(cut, x, y, z);
                float l2 = g.LengthSquared();
                if (l2 > 1e-8f) { x -= c * g.X / l2; y -= c * g.Y / l2; z -= c * g.Z / l2; }
                float s = ShellAt(x, y, z);
                if (s > -near * 0.5f && s < near)
                {
                    onShell = true;
                    g = Grad(ShellAt, x, y, z);
                    l2 = g.LengthSquared();
                    if (l2 > 1e-8f) { x -= s * g.X / l2; y -= s * g.Y / l2; z -= s * g.Z / l2; }
                }
            }
            if (!float.IsFinite(x + y + z) || new Vector3(x - ox, y - oy, z - oz).Length() > cell * 1.5f) continue;
            outP[n] = x; outP[n + 1] = y; outP[n + 2] = z;
            float s2 = ShellAt(x, y, z), c2 = cut(x, y, z);
            var gn = onShell && s2 > -cell * 0.3f && c2 < -cell * 0.05f ? Grad(ShellAt, x, y, z) : Grad(FinalAt, x, y, z);
            float ln = gn.Length(); if (ln == 0) ln = 1;
            nor[n] = gn.X / ln; nor[n + 1] = gn.Y / ln; nor[n + 2] = gn.Z / ln;
        }
        return new Surface { Positions = outP, Normals = nor, Indices = surface.Indices };
    }

    /// <summary>Drop the small loose pieces of a surface (dropCrumbs).</summary>
    public static Surface DropCrumbs(Surface surface, float fraction = 0.015f, int most = 400)
    {
        var indices = surface.Indices;
        int count = surface.Positions.Length / 3;
        var parent = new int[count];
        for (int i = 0; i < count; i++) parent[i] = i;
        int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
        for (int t = 0; t < indices.Length; t += 3)
        {
            int a = Find(indices[t]), b = Find(indices[t + 1]);
            parent[b] = a;
            parent[Find(indices[t + 2])] = a;
        }
        var size = new Dictionary<int, int>();
        for (int t = 0; t < indices.Length; t += 3) { int r = Find(indices[t]); size[r] = (size.TryGetValue(r, out var s) ? s : 0) + 1; }
        float limit = MathF.Min(most, indices.Length / 3 * fraction);
        var kept = new List<int>();
        for (int t = 0; t < indices.Length; t += 3) if (size[Find(indices[t])] >= limit) { kept.Add(indices[t]); kept.Add(indices[t + 1]); kept.Add(indices[t + 2]); }
        return new Surface { Positions = surface.Positions, Normals = surface.Normals, Indices = kept.ToArray() };
    }

    /// <summary>Drop the loose parts of a surface whose points <paramref name="stray"/> mostly claims (a scrap of a wide outline that caught a hand).</summary>
    public static Surface DropStrays(Surface surface, Func<Vector3, bool> stray)
    {
        var indices = surface.Indices; var P = surface.Positions;
        var parent = new int[P.Length / 3];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
        for (int t = 0; t < indices.Length; t += 3)
        {
            int a = Find(indices[t]);
            parent[Find(indices[t + 1])] = a;
            parent[Find(indices[t + 2])] = a;
        }
        var size = new Dictionary<int, int>();
        for (int t = 0; t < indices.Length; t += 3) { int r = Find(indices[t]); size[r] = size.GetValueOrDefault(r) + 1; }
        if (size.Count < 2) return surface;
        // (The garment itself is never in question; of each other part, up to about fifty points are asked.)
        int main = size.MaxBy(s => s.Value).Key;
        var asked = new Dictionary<int, (int Yes, int All, int Seen)>();
        for (int t = 0; t < indices.Length; t += 3)
        {
            int r = Find(indices[t]);
            if (r == main) continue;
            var (yes, all, seen) = asked.GetValueOrDefault(r);
            if (seen % (size[r] / 50 + 1) == 0) { int v = indices[t] * 3; all++; if (stray(new Vector3(P[v], P[v + 1], P[v + 2]))) yes++; }
            asked[r] = (yes, all, seen + 1);
        }
        if (!asked.Values.Any(a => a.Yes * 2 > a.All)) return surface;
        var kept = new List<int>();
        for (int t = 0; t < indices.Length; t += 3)
        {
            int r = Find(indices[t]);
            if (r != main && asked[r] is var a && a.Yes * 2 > a.All) continue;
            kept.Add(indices[t]); kept.Add(indices[t + 1]); kept.Add(indices[t + 2]);
        }
        return new Surface { Positions = surface.Positions, Normals = surface.Normals, Indices = kept.ToArray() };
    }

    // ---------------------------------------------------------------- shapes

    public static Shape Ellipsoid(Vector3 c, Vector3 r) => new()
    {
        Min = c - r, Max = c + r,
        Dist = (x, y, z) =>
        {
            float dx = (x - c.X) / r.X, dy = (y - c.Y) / r.Y, dz = (z - c.Z) / r.Z;
            float k0 = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            float ex = dx / r.X, ey = dy / r.Y, ez = dz / r.Z;
            float k1 = MathF.Sqrt(ex * ex + ey * ey + ez * ez);
            return k1 > 1e-9f ? k0 * (k0 - 1) / k1 : -MathF.Min(r.X, MathF.Min(r.Y, r.Z));
        },
    };

    /// <summary>Rotation by Euler angles (field.ts rotation): Z * Y * X, row-major.</summary>
    static float[] Rotation(Vector3 rot)
    {
        float cx = MathF.Cos(rot.X), sx = MathF.Sin(rot.X), cy = MathF.Cos(rot.Y), sy = MathF.Sin(rot.Y), cz = MathF.Cos(rot.Z), sz = MathF.Sin(rot.Z);
        return [cz * cy, cz * sy * sx - sz * cx, cz * sy * cx + sz * sx, sz * cy, sz * sy * sx + cz * cx, sz * sy * cx - cz * sx, -sy, cy * sx, cy * cx];
    }

    /// <summary>An ellipsoid turned by Euler angles.</summary>
    public static Shape Ellipsoid(Vector3 c, Vector3 r, Vector3 rot)
    {
        var m = Rotation(rot);
        float ex = new Vector3(m[0] * r.X, m[1] * r.Y, m[2] * r.Z).Length();
        float ey = new Vector3(m[3] * r.X, m[4] * r.Y, m[5] * r.Z).Length();
        float ez = new Vector3(m[6] * r.X, m[7] * r.Y, m[8] * r.Z).Length();
        float small = MathF.Min(r.X, MathF.Min(r.Y, r.Z));
        float ix = 1 / r.X, iy = 1 / r.Y, iz = 1 / r.Z;
        return new Shape
        {
            Min = c - new Vector3(ex, ey, ez), Max = c + new Vector3(ex, ey, ez),
            Dist = (x, y, z) =>
            {
                float dx = x - c.X, dy = y - c.Y, dz = z - c.Z;
                float lx = (m[0] * dx + m[3] * dy + m[6] * dz) * ix, ly = (m[1] * dx + m[4] * dy + m[7] * dz) * iy, lz = (m[2] * dx + m[5] * dy + m[8] * dz) * iz;
                float k0 = MathF.Sqrt(lx * lx + ly * ly + lz * lz);
                float k1 = MathF.Sqrt(lx * lx * ix * ix + ly * ly * iy * iy + lz * lz * iz * iz);
                return k1 < 1e-9f ? -small : k0 * (k0 - 1) / k1;
            },
        };
    }

    /// <summary>A rounded box of half sizes <paramref name="half"/>, turned by Euler angles.</summary>
    public static Shape Box(Vector3 c, Vector3 half, float round = 0, Vector3? rot = null)
    {
        var m = rot is { } r ? Rotation(r) : [1, 0, 0, 0, 1, 0, 0, 0, 1];
        float hx = half.X - round, hy = half.Y - round, hz = half.Z - round;
        float reach = half.Length();
        return new Shape
        {
            Min = c - Vector3.One * reach, Max = c + Vector3.One * reach,
            Dist = (x, y, z) =>
            {
                float dx = x - c.X, dy = y - c.Y, dz = z - c.Z;
                float qx = MathF.Abs(m[0] * dx + m[3] * dy + m[6] * dz) - hx;
                float qy = MathF.Abs(m[1] * dx + m[4] * dy + m[7] * dz) - hy;
                float qz = MathF.Abs(m[2] * dx + m[5] * dy + m[8] * dz) - hz;
                float ox = MathF.Max(qx, 0), oy = MathF.Max(qy, 0), oz = MathF.Max(qz, 0);
                return MathF.Sqrt(ox * ox + oy * oy + oz * oz) + MathF.Min(MathF.Max(qx, MathF.Max(qy, qz)), 0) - round;
            },
        };
    }

    /// <summary>Shapes joined smoothly (unionOf).</summary>
    public static Shape Union(IReadOnlyList<Shape> shapes, float k = 0)
    {
        var min = Vector3.One * Far; var max = -Vector3.One * Far;
        foreach (var s in shapes) { min = min.Min(s.Min - Vector3.One * k); max = max.Max(s.Max + Vector3.One * k); }
        var all = new List<Shape>(shapes);
        return new Shape
        {
            Min = min, Max = max,
            Dist = (x, y, z) =>
            {
                float d = Far;
                foreach (var s in all) d = Smin(d, s.Dist(x, y, z), k);
                return d;
            },
        };
    }

    public static Shape Sphere(Vector3 c, float r) => new()
    {
        Min = c - Vector3.One * r, Max = c + Vector3.One * r,
        Dist = (x, y, z) => MathF.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y) + (z - c.Z) * (z - c.Z)) - r,
    };

    /// <summary>A rounded cone from a (radius ra) to b (radius rb).</summary>
    public static Shape Cone(Vector3 a, Vector3 b, float ra, float rb)
    {
        var ab = b - a; float l2 = ab.LengthSquared();
        float r = MathF.Max(ra, rb);
        return new Shape
        {
            Min = a.Min(b) - Vector3.One * r, Max = a.Max(b) + Vector3.One * r,
            Dist = (x, y, z) =>
            {
                var p = new Vector3(x, y, z) - a;
                float t = Math.Clamp(p.Dot(ab) / l2, 0, 1);
                return (p - ab * t).Length() - (ra + (rb - ra) * t);
            },
        };
    }

    /// <summary>A loft's section (radii and centre) at a height: its stations joined by smooth curves.</summary>
    public static Func<float, (float rx, float rz, float cx, float cz)> LoftAt((float y, float rx, float rz, float cx, float cz)[] st) => y =>
    {
        if (y <= st[0].y) return (st[0].rx, st[0].rz, st[0].cx, st[0].cz);
        if (y >= st[^1].y) return (st[^1].rx, st[^1].rz, st[^1].cx, st[^1].cz);
        int i = 0;
        while (i < st.Length - 2 && y > st[i + 1].y) i++;
        float t = (y - st[i].y) / (st[i + 1].y - st[i].y);
        var p0 = st[Math.Max(0, i - 1)]; var p1 = st[i]; var p2 = st[i + 1]; var p3 = st[Math.Min(st.Length - 1, i + 2)];
        float C(float a, float b, float c, float d) => 0.5f * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (-a + 3 * b - 3 * c + d) * t * t * t);
        return (C(p0.rx, p1.rx, p2.rx, p3.rx), C(p0.rz, p1.rz, p2.rz, p3.rz), C(p0.cx, p1.cx, p2.cx, p3.cx), C(p0.cz, p1.cz, p2.cz, p3.cz));
    };

    /// <summary>Rings stacked up the y axis (loft): each an ellipse of radii rx, rz about (cx, cz), blended by Catmull-Rom.</summary>
    public static Shape Loft((float y, float rx, float rz, float cx, float cz)[] st)
    {
        float y0 = st[0].y, y1 = st[^1].y;
        float mx = 0, mz = 0, cxm = 0, czm = 0;
        foreach (var s in st) { mx = MathF.Max(mx, s.rx + MathF.Abs(s.cx)); mz = MathF.Max(mz, s.rz + MathF.Abs(s.cz)); }
        var At = LoftAt(st);
        return new Shape
        {
            Min = new Vector3(-mx, y0, -mz), Max = new Vector3(mx, y1, mz),
            Dist = (x, y, z) =>
            {
                var (rx, rz, cx, cz) = At(y);
                float dx = (x - cx) / rx, dz = (z - cz) / rz;
                float k = MathF.Sqrt(dx * dx + dz * dz);
                float radial = (k - 1) * MathF.Min(rx, rz);
                float cap = MathF.Max(y0 - y, y - y1);
                return MathF.Max(radial, cap);
            },
        };
    }

    // ---------------------------------------------------------------- the body as a field (person.ts)

    static void Closest(float px, float py, float pz, ReadOnlySpan<float> t, Span<float> bary)
    {
        float ax = t[0], ay = t[1], az = t[2];
        float abx = t[3] - ax, aby = t[4] - ay, abz = t[5] - az;
        float acx = t[6] - ax, acy = t[7] - ay, acz = t[8] - az;
        float apx = px - ax, apy = py - ay, apz = pz - az;
        float d1 = abx * apx + aby * apy + abz * apz, d2 = acx * apx + acy * apy + acz * apz;
        if (d1 <= 0 && d2 <= 0) { bary[0] = 1; bary[1] = 0; bary[2] = 0; return; }
        float bpx = px - t[3], bpy = py - t[4], bpz = pz - t[5];
        float d3 = abx * bpx + aby * bpy + abz * bpz, d4 = acx * bpx + acy * bpy + acz * bpz;
        if (d3 >= 0 && d4 <= d3) { bary[0] = 0; bary[1] = 1; bary[2] = 0; return; }
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) { float v = d1 / (d1 - d3); bary[0] = 1 - v; bary[1] = v; bary[2] = 0; return; }
        float cpx = px - t[6], cpy = py - t[7], cpz = pz - t[8];
        float d5 = abx * cpx + aby * cpy + abz * cpz, d6 = acx * cpx + acy * cpy + acz * cpz;
        if (d6 >= 0 && d5 <= d6) { bary[0] = 0; bary[1] = 0; bary[2] = 1; return; }
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) { float w = d2 / (d2 - d6); bary[0] = 1 - w; bary[1] = 0; bary[2] = w; return; }
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { float w = (d4 - d3) / (d4 - d3 + (d5 - d6)); bary[0] = 0; bary[1] = 1 - w; bary[2] = w; return; }
        float denom = 1 / (va + vb + vc);
        float vv = vb * denom, ww = vc * denom;
        bary[0] = 1 - vv - ww; bary[1] = vv; bary[2] = ww;
    }

    /// <summary>
    /// A narrow-band signed distance field of a closed-enough triangle mesh (meshDistanceField): exact
    /// within <paramref name="band"/> cells (signed by the smooth normal at the nearest point), a chamfer
    /// sweep beyond, its sign from a flood in from the box's sides. Closers (balls) seal holes.
    /// </summary>
    public static Field FromMesh(float[] P, float[] N, int[] T, Vector3 min, Vector3 max, float cell, List<Shape> closers, float band = 1.5f)
    {
        var lap = Prof.Lap("field raster");
        var f = Create(min, max, cell);
        int nx = f.Nx, ny = f.Ny, nz = f.Nz;
        int sy = nx, sz = nx * ny;
        var data = f.Data;
        float full = band * cell, reach = full;
        // (The working grids are borrowed: tens of megabytes a figure, made and dropped, were most of a build's garbage.)
        var bytes = System.Buffers.ArrayPool<byte>.Shared;
        var known = bytes.Rent(data.Length);
        known.AsSpan(0, data.Length).Clear();
        // In slabs of z, one per core: each cell is written by one slab only.
        int slabs = Math.Max(1, Math.Min(System.Environment.ProcessorCount * 3, nz / 3));
        // Which triangles reach which slab, in their own order.
        var bins = new List<int>[slabs];
        for (int s = 0; s < slabs; s++) bins[s] = new List<int>(T.Length / 3 / slabs * 2);
        var slabOf = new int[nz];
        for (int s = 0; s < slabs; s++) for (int k = nz * s / slabs; k < nz * (s + 1) / slabs; k++) slabOf[k] = s;
        for (int t = 0; t < T.Length; t += 3)
        {
            float za = P[T[t] * 3 + 2], zb = P[T[t + 1] * 3 + 2], zc = P[T[t + 2] * 3 + 2];
            int k0 = Math.Max(0, (int)MathF.Floor((MathF.Min(za, MathF.Min(zb, zc)) - reach - f.Oz) / cell));
            int k1 = Math.Min(nz - 1, (int)MathF.Ceiling((MathF.Max(za, MathF.Max(zb, zc)) + reach - f.Oz) / cell));
            if (k0 > k1) continue;
            for (int s = slabOf[k0]; s <= slabOf[k1]; s++) bins[s].Add(t);
        }
        using (Prof.Lap("raster tris")) System.Threading.Tasks.Parallel.For(0, slabs, s => Raster(bins[s], nz * s / slabs, nz * (s + 1) / slabs - 1));
        void Raster(List<int> mine, int kLo, int kHi)
        {
        Span<float> tri = stackalloc float[9];
        Span<float> bary = stackalloc float[3];
        foreach (int t in mine)
        {
            int a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3;
            tri[0] = P[a]; tri[1] = P[a + 1]; tri[2] = P[a + 2];
            tri[3] = P[b]; tri[4] = P[b + 1]; tri[5] = P[b + 2];
            tri[6] = P[c]; tri[7] = P[c + 1]; tri[8] = P[c + 2];
            int i0 = Math.Max(0, (int)MathF.Floor((MathF.Min(tri[0], MathF.Min(tri[3], tri[6])) - reach - f.Ox) / cell));
            int i1 = Math.Min(nx - 1, (int)MathF.Ceiling((MathF.Max(tri[0], MathF.Max(tri[3], tri[6])) + reach - f.Ox) / cell));
            int j0 = Math.Max(0, (int)MathF.Floor((MathF.Min(tri[1], MathF.Min(tri[4], tri[7])) - reach - f.Oy) / cell));
            int j1 = Math.Min(ny - 1, (int)MathF.Ceiling((MathF.Max(tri[1], MathF.Max(tri[4], tri[7])) + reach - f.Oy) / cell));
            int k0 = Math.Max(0, (int)MathF.Floor((MathF.Min(tri[2], MathF.Min(tri[5], tri[8])) - reach - f.Oz) / cell));
            int k1 = Math.Min(nz - 1, (int)MathF.Ceiling((MathF.Max(tri[2], MathF.Max(tri[5], tri[8])) + reach - f.Oz) / cell));
            k0 = Math.Max(k0, kLo); k1 = Math.Min(k1, kHi);
            if (k0 > k1) continue;
            float px = (tri[4] - tri[1]) * (tri[8] - tri[2]) - (tri[5] - tri[2]) * (tri[7] - tri[1]);
            float py = (tri[5] - tri[2]) * (tri[6] - tri[0]) - (tri[3] - tri[0]) * (tri[8] - tri[2]);
            float pz = (tri[3] - tri[0]) * (tri[7] - tri[1]) - (tri[4] - tri[1]) * (tri[6] - tri[0]);
            float pl = MathF.Sqrt(px * px + py * py + pz * pz);
            bool flat = pl > 1e-12f;
            if (flat) { px /= pl; py /= pl; pz /= pl; }
            float pd = px * tri[0] + py * tri[1] + pz * tri[2];
            // (A ball round the triangle: cells beyond it by more than the band are passed at once.)
            float ccx = (tri[0] + tri[3] + tri[6]) / 3, ccy = (tri[1] + tri[4] + tri[7]) / 3, ccz = (tri[2] + tri[5] + tri[8]) / 3;
            float rad = 0;
            for (int q = 0; q < 9; q += 3) rad = MathF.Max(rad, (tri[q] - ccx) * (tri[q] - ccx) + (tri[q + 1] - ccy) * (tri[q + 1] - ccy) + (tri[q + 2] - ccz) * (tri[q + 2] - ccz));
            float ball = MathF.Sqrt(rad) + reach;
            ball *= ball;
            for (int k = k0; k <= k1; k++)
            {
                float z = f.Oz + k * cell;
                for (int j = j0; j <= j1; j++)
                {
                    float y = f.Oy + j * cell;
                    int at = i0 + j * sy + k * sz;
                    for (int i = i0; i <= i1; i++, at++)
                    {
                        float x = f.Ox + i * cell;
                        float bx = x - ccx, by = y - ccy, bz = z - ccz;
                        if (bx * bx + by * by + bz * bz > ball) continue;
                        if (flat)
                        {
                            float off = MathF.Abs(px * x + py * y + pz * z - pd);
                            if (off > reach || off >= MathF.Abs(data[at])) continue;
                        }
                        Closest(x, y, z, tri, bary);
                        float u = bary[0], v = bary[1], w = bary[2];
                        float qx = tri[0] * u + tri[3] * v + tri[6] * w, qy = tri[1] * u + tri[4] * v + tri[7] * w, qz = tri[2] * u + tri[5] * v + tri[8] * w;
                        float dx = x - qx, dy = y - qy, dz = z - qz;
                        float d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (!(d <= reach && d < MathF.Abs(data[at]))) continue;
                        float sx = N[a] * u + N[b] * v + N[c] * w, sY = N[a + 1] * u + N[b + 1] * v + N[c + 1] * w, sZ = N[a + 2] * u + N[b + 2] * v + N[c + 2] * w;
                        data[at] = dx * sx + dy * sY + dz * sZ < 0 ? -d : d;
                        known[at] = 1;
                    }
                }
            }
        }
        }
        var lapCl = Prof.Lap("raster closers");
        foreach (var shape in closers)
        {
            int i0 = Math.Max(0, (int)MathF.Floor((shape.Min.X - full - f.Ox) / cell)), i1 = Math.Min(nx - 1, (int)MathF.Ceiling((shape.Max.X + full - f.Ox) / cell));
            int j0 = Math.Max(0, (int)MathF.Floor((shape.Min.Y - full - f.Oy) / cell)), j1 = Math.Min(ny - 1, (int)MathF.Ceiling((shape.Max.Y + full - f.Oy) / cell));
            int k0 = Math.Max(0, (int)MathF.Floor((shape.Min.Z - full - f.Oz) / cell)), k1 = Math.Min(nz - 1, (int)MathF.Ceiling((shape.Max.Z + full - f.Oz) / cell));
            for (int k = k0; k <= k1; k++)
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int at = i + j * sy + k * sz;
                        float d = shape.Dist(f.Ox + i * cell, f.Oy + j * cell, f.Oz + k * cell);
                        if (d > full) continue;
                        if (known[at] == 0 || d < data[at]) { data[at] = known[at] != 0 ? MathF.Min(data[at], d) : d; known[at] = 1; }
                    }
        }
        lap.Dispose();
        using var lap2 = Prof.Lap("field sweep");
        // The sign from a flood in from the box's sides (the body has inner surfaces, the mouth's and
        // the ears', so a band cell's own sign does not say which side of the skin a far cell is on),
        // worked out while the distance is.
        var outside = bytes.Rent(data.Length);
        var flood = System.Threading.Tasks.Task.Run(() => FloodOutside(known, outside, nx, ny, nz));
        NearestBand(data, known, nx, ny, nz, cell);
        flood.Wait();
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            for (int at = k * sz, end = at + sz; at < end; at++)
                if (known[at] == 0 && outside[at] == 0) data[at] = -data[at];
        });
        bytes.Return(known);
        bytes.Return(outside);
        if (Check) GD.Print($"Field: {nx}x{ny}x{nz} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes<float>(data)), 0, 8)}");
        return f;
    }

    /// <summary>
    /// Beyond the band, the distance (unsigned) through the nearest band cell: that cell's own
    /// distance plus the way to it. The nearest is found by three separable passes (the lower
    /// envelope of parabolas, each row on its own core). The web build sweeps a chamfer; this is as
    /// near, and several times faster across the cores.
    /// </summary>
    static void NearestBand(float[] data, byte[] known, int nx, int ny, int nz, float cell)
    {
        using var lap = Prof.Lap("sweep nearest");
        int sy = nx, sz = nx * ny, n = data.Length;
        const float Inf = 1e20f;
        var g = System.Buffers.ArrayPool<float>.Shared.Rent(n);
        var src = System.Buffers.ArrayPool<int>.Shared.Rent(n);
        // Along x: the nearest known cell in the row, from both sides.
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            for (int j = 0; j < ny; j++)
            {
                int row = j * sy + k * sz;
                int last = -1;
                for (int i = 0; i < nx; i++)
                {
                    int at = row + i;
                    if (known[at] != 0) last = i;
                    if (last < 0) { g[at] = Inf; src[at] = -1; }
                    else { float d = i - last; g[at] = d * d; src[at] = row + last; }
                }
                last = -1;
                for (int i = nx - 1; i >= 0; i--)
                {
                    int at = row + i;
                    if (known[at] != 0) last = i;
                    if (last < 0) continue;
                    float d = last - i;
                    if (d * d < g[at]) { g[at] = d * d; src[at] = row + last; }
                }
            }
        });
        // Along y, then z: each cell takes the row's best of (its own squared way) + (the way along).
        void Envelope(int count, int stride, int lines, Func<int, int> start)
        {
            System.Threading.Tasks.Parallel.For(0, lines,
                () => (new float[count], new int[count], new int[count], new float[count + 1]),
                (line, _, buf) =>
                {
                    var (f, fs, v, z) = buf;
                    int s0 = start(line);
                    for (int q = 0; q < count; q++) { f[q] = g[s0 + q * stride]; fs[q] = src[s0 + q * stride]; }
                    int kk = -1;
                    for (int q = 0; q < count; q++)
                    {
                        if (f[q] >= Inf) continue;
                        if (kk < 0) { kk = 0; v[0] = q; z[0] = -Inf; z[1] = Inf; continue; }
                        float cross;
                        while (true)
                        {
                            int p = v[kk];
                            cross = ((f[q] + q * q) - (f[p] + p * p)) / (2f * (q - p));
                            if (cross <= z[kk] && kk > 0) kk--; else break;
                        }
                        if (cross <= z[kk]) { v[0] = q; z[0] = -Inf; z[1] = Inf; kk = 0; continue; }
                        kk++; v[kk] = q; z[kk] = cross; z[kk + 1] = Inf;
                    }
                    if (kk < 0) return buf;
                    int e = 0;
                    for (int q = 0; q < count; q++)
                    {
                        while (z[e + 1] < q) e++;
                        int p = v[e];
                        float d = q - p;
                        g[s0 + q * stride] = d * d + f[p];
                        src[s0 + q * stride] = fs[p];
                    }
                    return buf;
                }, _ => { });
        }
        Envelope(ny, sy, nx * nz, line => line % nx + line / nx * sz);
        Envelope(nz, sz, nx * ny, line => line);
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            for (int at = k * sz, end = at + sz; at < end; at++)
            {
                if (known[at] != 0) continue;
                int p = src[at];
                data[at] = p >= 0 ? MathF.Abs(data[p]) + MathF.Sqrt(g[at]) * cell : Far;
            }
        });
        System.Buffers.ArrayPool<float>.Shared.Return(g);
        System.Buffers.ArrayPool<int>.Shared.Return(src);
    }

    /// <summary>
    /// Which cells off the band can be reached from the box's sides without crossing it. Each row's gaps are taken whole
    /// and joined to the gaps they touch in the rows beside them, so the work goes by gaps, not cells.
    /// </summary>
    static void FloodOutside(byte[] known, byte[] outside, int nx, int ny, int nz)
    {
        using var lap = Prof.Lap("sweep flood");
        int rows = ny * nz;
        var perLayer = new List<(int From, int To)>[nz];
        var first = new int[rows + 1];
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            var gaps = new List<(int, int)>(ny * 3);
            for (int j = 0; j < ny; j++)
            {
                int row = j + k * ny, before = gaps.Count;
                var cells = known.AsSpan(row * nx, nx);
                for (int i = 0; i < nx;)
                {
                    int go = cells[i..].IndexOf((byte)0);
                    if (go < 0) break;
                    i += go;
                    int len = cells[i..].IndexOfAnyExcept((byte)0);
                    int to = len < 0 ? nx : i + len;
                    gaps.Add((i, to));
                    i = to;
                }
                first[row + 1] = gaps.Count - before;
            }
            perLayer[k] = gaps;
        });
        for (int r = 0; r < rows; r++) first[r + 1] += first[r];
        int count = first[rows];
        var all = new (int From, int To)[count];
        for (int k = 0; k < nz; k++) perLayer[k].CopyTo(all, first[k * ny]);
        // Gap 0 stands for the outside.
        var over = new int[count + 1];
        for (int i = 0; i <= count; i++) over[i] = i;
        int Find(int i) { while (over[i] != i) i = over[i] = over[over[i]]; return i; }
        void Join(int p, int q) { p = Find(p); q = Find(q); if (p < q) over[q] = p; else over[p] = q; }
        void Beside(int row, int other)
        {
            int p = first[row], q = first[other], pEnd = first[row + 1], qEnd = first[other + 1];
            while (p < pEnd && q < qEnd)
            {
                if (all[p].From < all[q].To && all[q].From < all[p].To) Join(p + 1, q + 1);
                if (all[p].To < all[q].To) p++; else q++;
            }
        }
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
            {
                int row = j + k * ny;
                bool side = j == 0 || j == ny - 1 || k == 0 || k == nz - 1;
                for (int g = first[row]; g < first[row + 1]; g++) if (side || all[g].From == 0 || all[g].To == nx) Join(0, g + 1);
                if (j > 0) Beside(row, row - 1);
                if (k > 0) Beside(row, row - ny);
            }
        var open = new bool[count];
        for (int g = 0; g < count; g++) open[g] = Find(g + 1) == 0;
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            outside.AsSpan(k * nx * ny, nx * ny).Clear();
            for (int j = 0; j < ny; j++)
            {
                int row = j + k * ny;
                for (int g = first[row]; g < first[row + 1]; g++) if (open[g]) outside.AsSpan(row * nx + all[g].From, all[g].To - all[g].From).Fill(1);
            }
        });
    }

    /// <summary>The body as a field in body metres, eyes and mouth sealed with balls (bodyField).</summary>
    public static Field OfBody(ShapedPerson person, float cell)
    {
        var asset = person.Human.Asset;
        var tris = PersonShape.SkinTriangles(asset, "socketL", "socketR", "mouth");
        float r = person.EyeRadius * 1.12f;
        var closers = new List<Shape> { Sphere(person.EyeL, r), Sphere(person.EyeR, r) };
        var lips = asset.Landmarks["lipLoop"]; var P = person.Human.Positions;
        var m = Vector3.Zero;
        foreach (var v in lips) m += new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) / lips.Length;
        closers.Add(Sphere(m - new Vector3(0, 0, 0.012f), 0.016f));
        return FromMesh(P, person.Human.Normals, tris, person.Plan.Min, person.Plan.Max, cell, closers, 1.5f);
    }
}

/// <summary>Bone weights for a point near the skin, from the nearest few skin vertices (skinWeigher).</summary>
public sealed class SkinWeigher
{
    readonly float[] _p;
    readonly HumanAsset _a;
    readonly Dictionary<long, List<int>> _cells = new();
    const float Size = 0.03f;
    static long Key(int i, int j, int k) => (long)(i + 512) * 1048576 + (long)(j + 512) * 1024 + (k + 512);

    public SkinWeigher(ShapedPerson person)
    {
        _p = person.Human.Positions; _a = person.Human.Asset;
        for (int v = 0; v < _a.Welded; v++)
        {
            long id = Key((int)MathF.Floor(_p[v * 3] / Size), (int)MathF.Floor(_p[v * 3 + 1] / Size), (int)MathF.Floor(_p[v * 3 + 2] / Size));
            if (!_cells.TryGetValue(id, out var list)) _cells[id] = list = new List<int>();
            list.Add(v);
        }
    }


    /// <summary>Write 4 bones and weights for (x, y, z) at <paramref name="o"/> in the arrays.</summary>
    public void Weigh(float x, float y, float z, int[] bones, float[] weights, int o)
    {
        // (Thread-safe: its scratch is on the stack.)
        Span<int> best = stackalloc int[4];
        Span<float> bestD = stackalloc float[4];
        Span<double> per = stackalloc double[Bone.Count];
        bestD.Fill(float.PositiveInfinity);
        best.Fill(-1);
        int ci = (int)MathF.Floor(x / Size), cj = (int)MathF.Floor(y / Size), ck = (int)MathF.Floor(z / Size);
        for (int ring = 1; ring <= 4 && best[0] < 0; ring++)
            for (int k = ck - ring; k <= ck + ring; k++)
                for (int j = cj - ring; j <= cj + ring; j++)
                    for (int i = ci - ring; i <= ci + ring; i++)
                    {
                        if (!_cells.TryGetValue(Key(i, j, k), out var list)) continue;
                        foreach (var v in list)
                        {
                            float dx = _p[v * 3] - x, dy = _p[v * 3 + 1] - y, dz = _p[v * 3 + 2] - z;
                            float d = dx * dx + dy * dy + dz * dz;
                            if (d >= bestD[3]) continue;
                            int s = 3;
                            while (s > 0 && bestD[s - 1] > d) { bestD[s] = bestD[s - 1]; best[s] = best[s - 1]; s--; }
                            bestD[s] = d; best[s] = v;
                        }
                    }
        per.Clear();
        double total = 0;
        for (int s = 0; s < 4; s++)
        {
            int v = best[s];
            if (v < 0) continue;
            double w = 1 / (Math.Sqrt(bestD[s]) + 0.004);
            total += w;
            for (int q = 0; q < 4; q++) per[_a.SkinIndex[v * 4 + q]] += w * _a.SkinWeight[v * 4 + q] / 255;
        }
        if (total == 0) per[0] = 1;
        double sum = 0;
        for (int slot = 0; slot < 4; slot++)
        {
            int b = 0;
            for (int q = 1; q < per.Length; q++) if (per[q] > per[b]) b = q;
            bones[o + slot] = b; weights[o + slot] = (float)per[b]; sum += per[b]; per[b] = 0;
        }
        for (int slot = 0; slot < 4; slot++)
        {
            weights[o + slot] = (float)(weights[o + slot] / (sum == 0 ? 1 : sum));
            if (weights[o + slot] == 0) bones[o + slot] = 0;
        }
        HalfJoints.Share(bones, weights, o);
    }
}
