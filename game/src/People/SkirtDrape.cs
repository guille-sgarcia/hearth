using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// A skirt or dress lying down. Standing, the cloth is a bell; carried stiffly by the hips and the
/// thighs it stood off the bed like a tube. So the cut carries one blend shape, "lie": the same cloth
/// laid over the lying legs and the bed (<see cref="ClothFall"/>, slice by slice), worked out on the
/// body posed asleep and taken back through the skinning, so it lands exactly there when the figure lies.
/// The figure blends it in with the lying pose; standing, walking and sitting never see it.
/// </summary>
public sealed class SkirtDrape
{
    public const string ShapeName = "lie";

    readonly ShapedPerson _person;
    readonly Func<float, (float rx, float rz, float cx, float cz)> _bell;
    readonly float _hem;
    Transform3D[]? _frames;
    float _bed;

    /// <summary><paramref name="bell"/> is the standing cut's section at a height, <paramref name="hem"/> its lower edge.</summary>
    public SkirtDrape(ShapedPerson person, Func<float, (float rx, float rz, float cx, float cz)> bell, float hem)
    {
        _person = person;
        _bell = bell;
        _hem = hem;
    }

    /// <summary>The bones as the figure sleeps, and the seat's lowest point: what the cloth is laid on.</summary>
    public void LieOn(Transform3D[] frames, PointSet seat)
    {
        _frames = (Transform3D[])frames.Clone();
        var hips = frames[Bone.Hips].AffineInverse();
        _bed = (hips * seat.Lowest(frames, _person.Plan.Joints)).Z + _person.Plan.Joints[Bone.Hips].Z;
    }

    const float RowStep = 0.01f, Cell = 0.005f;
    const int Around = 97;
    /// <summary>How far the cloth stands off the skin: the cut's mesh is coarse, and its flat facets must clear the curve of a thigh.</summary>
    const float Clear = 0.012f;

    static float Step(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The shape's offsets and normals for the cut's mesh, or null when the figure never lies (no frames given).</summary>
    public (Vector3[] Offsets, Vector3[] Normals)? Shape(Vector3[] verts, Vector3[] normals, int[] index, int[] bones, float[] weights)
    {
        if (_frames is not { } g) return null;
        using var lap = Prof.Lap("skirt: lie");
        var j = _person.Plan.Joints;
        var m = _person.Plan.Marks;
        // Each bone's rest to the hips' own frame as the figure lies: there the bed is a plane of constant z, up is +z.
        var toHips = new Transform3D[Bone.Count];
        var back = new Transform3D(Basis.Identity, j[Bone.Hips]) * g[Bone.Hips].AffineInverse();
        for (int b = 0; b < Bone.Count; b++) toHips[b] = back * g[b] * new Transform3D(Basis.Identity, -j[b]);

        float from = m.HipY + 0.06f, full = m.HipY - 0.05f;
        float y0 = _hem - 0.03f;
        int rows = (int)((from + 0.02f - y0) / RowStep) + 2;
        var curves = Curves(toHips, y0, rows);

        int n = verts.Length;
        var laid = new Vector3[n]; var stood = new Vector3[n];
        var inverse = new Transform3D[n];
        Parallel.For(0, (n + 1023) / 1024, chunk =>
        {
            for (int v = chunk * 1024; v < Math.Min(n, (chunk + 1) * 1024); v++)
            {
                var skin = new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), Vector3.Zero);
                for (int k = 0; k < 4; k++)
                {
                    float w = weights[v * 4 + k];
                    if (w <= 0) continue;
                    // (The hem's own bones hang from the hips and rest with them.)
                    var t = bones[v * 4 + k] < Bone.Count ? toHips[bones[v * 4 + k]] : toHips[Bone.Hips];
                    skin = new Transform3D(new Basis(skin.Basis.X + t.Basis.X * w, skin.Basis.Y + t.Basis.Y * w, skin.Basis.Z + t.Basis.Z * w), skin.Origin + t.Origin * w);
                }
                inverse[v] = skin.AffineInverse();
                var at = skin * verts[v];
                stood[v] = at;
                laid[v] = at.Lerp(Lay(verts[v], at), 1 - Step(full, from, verts[v].Y));
            }
        });
        Vector3 Lay(Vector3 rest, Vector3 at)
        {
            var (rx, rz, cx, cz) = _bell(rest.Y);
            float a = (rest.X - cx) / rx, b = (rest.Z - cz) / rz;
            float out01 = MathF.Sqrt(a * a + b * b);
            float turn = MathF.Atan2(MathF.Abs(a), b);
            float side = MathF.Sign(rest.X);
            // The cut is one solid with a flat end at the hem: lying, that end would close the skirt like
            // a lid. It is drawn up inside, so the hem opens onto the legs.
            float inside = rest.Y < _hem + 0.006f ? Step(0.96f, 0.8f, out01) : 0;
            float y = at.Y + inside * 0.13f;
            var (x, z, nx, nz) = Sample(curves, (y - y0) / RowStep, Along(turn, rx, rz) * (Around - 1));
            // Shallow folds running to the hem, over the legs and out on the bed.
            float loose = 1 - Step(_hem, m.HipY - 0.1f, rest.Y);
            float over = Step(_bed + 0.004f, _bed + 0.03f, z);
            float s = Along(turn, rx, rz);
            float fold = 0.0032f * loose * over * MathF.Sin(s * 47 + side * 0.8f) * Step(0.08f, 0.2f, s);
            x += nx * fold; z += nz * fold;
            if (inside > 0)
            {
                float mid = (_bed + Sample(curves, (y - y0) / RowStep, 0).Z) / 2;
                float share = out01 > 0.8f ? 1 - 0.05f * inside : 0.95f * out01 / 0.8f;
                x *= share; z = mid + (z - mid) * share;
            }
            return new Vector3(x * side, y, z);
        }

        // The normals turn as the surface turns under them (so the cut's own smooth normals stay smooth).
        var before = Facing(stood, index); var after = Facing(laid, index);
        var offsets = new Vector3[n]; var turned = new Vector3[n];
        Parallel.For(0, n, v =>
        {
            offsets[v] = inverse[v] * laid[v] - verts[v];
            var want = normals[v];
            var (p, q) = (before[v], after[v]);
            if (p.LengthSquared() > 0.5f && q.LengthSquared() > 0.5f)
            {
                var skin = inverse[v].Basis;
                p = (skin * p).Normalized(); q = (skin * q).Normalized();
                want = p.Dot(q) > -0.98f ? new Quaternion(p, q) * want : q;
            }
            var r = ClothFall.RelativeNormal((normals[v].X, normals[v].Y, normals[v].Z), (want.X, want.Y, want.Z));
            turned[v] = new Vector3(r.X, r.Y, r.Z).Normalized();
        });
        return (offsets, turned);
    }

    /// <summary>Area-weighted vertex normals (Godot's winding).</summary>
    static Vector3[] Facing(Vector3[] p, int[] index)
    {
        var o = new Vector3[p.Length];
        for (int t = 0; t < index.Length; t += 3)
        {
            var f = (p[index[t + 2]] - p[index[t]]).Cross(p[index[t + 1]] - p[index[t]]);
            o[index[t]] += f; o[index[t + 1]] += f; o[index[t + 2]] += f;
        }
        for (int v = 0; v < o.Length; v++) o[v] = o[v].LengthSquared() > 1e-20f ? o[v].Normalized() : Vector3.Zero;
        return o;
    }

    /// <summary>How far round the standing section (0 the middle of the front, 1 the middle of the back) a point at this turn is, by length.</summary>
    static float Along(float turn, float rx, float rz)
    {
        const int steps = 24;
        float all = 0, part = 0;
        for (int i = 0; i < steps; i++)
        {
            float a = (i + 0.5f) / steps * MathF.PI;
            float l = MathF.Sqrt(rx * rx * MathF.Cos(a) * MathF.Cos(a) + rz * rz * MathF.Sin(a) * MathF.Sin(a));
            all += l;
            part += l * Math.Clamp(turn / MathF.PI * steps - i, 0, 1);
        }
        return part / all;
    }

    static float HalfLength(float rx, float rz)
    {
        float h = (rx - rz) * (rx - rz) / ((rx + rz) * (rx + rz));
        return MathF.PI * (rx + rz) * (1 + 3 * h / (10 + MathF.Sqrt(4 - 3 * h))) / 2;
    }

    /// <summary>The laid cloth, a slice a centimetre, each <see cref="Around"/> points from the front round to the back.</summary>
    (float X, float Z)[][] Curves(Transform3D[] toHips, float y0, int rows)
    {
        var body = Heights(toHips, y0, rows, out int cols);
        var curves = new (float X, float Z)[rows][];
        Parallel.For(0, rows, r =>
        {
            float y = y0 + r * RowStep;
            var (rx, rz, _, _) = _bell(y);
            curves[r] = ClothFall.Slice(body.AsSpan(r * cols, cols), Cell, _bed, HalfLength(rx, rz), Clear, Around);
        });
        // Smoothed from slice to slice: cloth has no steps down the leg.
        for (int pass = 0; pass < 6; pass++)
        {
            var was = curves;
            curves = new (float, float)[rows][];
            for (int r = 0; r < rows; r++)
            {
                var (a, b, c) = (was[Math.Max(0, r - 1)], was[r], was[Math.Min(rows - 1, r + 1)]);
                var o = new (float, float)[Around];
                for (int k = 0; k < Around; k++) o[k] = ((a[k].X + 2 * b[k].X + c[k].X) / 4, (a[k].Z + 2 * b[k].Z + c[k].Z) / 4);
                curves[r] = o;
            }
        }
        return curves;
    }

    /// <summary>The lying body's height (the higher of its two sides) over the bed, rows down the legs by cells out from the middle.</summary>
    float[] Heights(Transform3D[] toHips, float y0, int rows, out int cols)
    {
        cols = 80;
        var output = new float[rows * cols];
        Array.Fill(output, _bed);
        var asset = _person.Human.Asset;
        var P = _person.Human.Positions;
        float y1 = y0 + rows * RowStep;
        var at = new Vector3[asset.Welded];
        var use = new bool[asset.Welded];
        for (int v = 0; v < asset.Welded; v++)
        {
            if (_person.Major[v] is not (Bone.Hips or Bone.Spine or Bone.LegL or Bone.LegR or Bone.ShinL or Bone.ShinR)) continue;
            var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            if (p.Y < y0 - 0.05f || p.Y > y1 + 0.05f) continue;
            use[v] = true;
            var q = Vector3.Zero;
            for (int k = 0; k < 4; k++)
            {
                float w = asset.SkinWeight[v * 4 + k] / 255f;
                if (w > 0) q += toHips[asset.SkinIndex[v * 4 + k]] * p * w;
            }
            at[v] = q;
        }
        for (int t = 0; t < asset.Index.Length; t += 3)
        {
            int ia = asset.Remap[asset.Index[t]], ib = asset.Remap[asset.Index[t + 1]], ic = asset.Remap[asset.Index[t + 2]];
            if (!use[ia] || !use[ib] || !use[ic]) continue;
            var (a, b, c) = (at[ia], at[ib], at[ic]);
            float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            if (MathF.Abs(area) < 1e-10f) continue;
            int r0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) - y0) / RowStep)), r1 = Math.Min(rows - 1, (int)MathF.Floor((MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) - y0) / RowStep));
            int c0 = (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, c.X)) / Cell), c1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / Cell);
            for (int r = r0; r <= r1; r++)
                for (int k = c0; k <= c1; k++)
                {
                    if (Math.Abs(k) >= cols) continue;
                    float x = k * Cell, y = y0 + r * RowStep;
                    float u = ((b.X - x) * (c.Y - y) - (c.X - x) * (b.Y - y)) / area, w = ((c.X - x) * (a.Y - y) - (a.X - x) * (c.Y - y)) / area;
                    if (u < -1e-3f || w < -1e-3f || u + w > 1.001f) continue;
                    ref float h = ref output[r * cols + Math.Abs(k)];
                    h = MathF.Max(h, u * a.Z + w * b.Z + (1 - u - w) * c.Z);
                }
        }
        return output;
    }

    static (float X, float Z, float Nx, float Nz) Sample((float X, float Z)[][] curves, float row, float along)
    {
        row = Math.Clamp(row, 0, curves.Length - 1.001f);
        along = Math.Clamp(along, 0, Around - 1.001f);
        int r = (int)row, k = (int)along;
        float tr = row - r, tk = along - k;
        (float X, float Z) At(int rr, int kk) => curves[rr][Math.Clamp(kk, 0, Around - 1)];
        (float, float) Mix((float X, float Z) a, (float X, float Z) b, float t) => (a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
        (float X, float Z) On(int kk) => Mix(At(r, kk), At(r + 1, kk), tr);
        var (x, z) = Mix(On(k), On(k + 1), tk);
        var p = On(k - 1); var q = On(k + 2);
        float dx = q.X - p.X, dz = q.Z - p.Z, l = MathF.Sqrt(dx * dx + dz * dz);
        // (Out of the cloth: left of the way round from the front, over the leg, to the back.)
        return l > 1e-6f ? (x, z, -dz / l, dx / l) : (x, z, 0, 1);
    }
}
