using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Shoes made as meshes, not cut from a field (shoes.ts, foot.ts): each is lofted over a last fitted
/// to the person's own foot (tipped for a heel). The last is a run of rounded cross-sections from the
/// back of the heel to the toe; the upper is that surface cut along a smooth topline (the collar, a
/// pump's low sides and vamp), so every edge is a clean curve. Soles are the upper's footprint stood
/// up as a wall; toe caps, tongues and eyestays are patches laid a millimetre or two over the upper;
/// laces, collars, straps and seams are tubes; a pump stands on a real stiletto heel. The parts of a
/// shoe are one mesh, each part's colour and finish picked in the shader by the part number in its
/// UV (a mask), so the edges between them are exact.
/// </summary>
public static class Shoes
{
    struct Ring { public float Cx, W, Lo, Hi; }

    static float Smooth(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }
    static float Spow(float v, float p) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), p);
    /// <summary>A quarter superellipse: 1 at t = 0 falling to 0 at t = 1.</summary>
    static float Round(float t, float p) => t <= 0 ? 1 : t >= 1 ? 0 : MathF.Pow(1 - MathF.Pow(t, p), 1 / p);
    const float NX = 2.6f, NXB = 12, NTOP = 2.3f, NBOT = 12;

    /// <summary>The last: cross-sections of the foot, <paramref name="clear"/> out from the skin, from the heel (u = 0) to the toe (u = 1).</summary>
    static (float z0, float z1, Func<float, Ring> ring) FitLast(float[] P, int[] T, int s, float top, float clear, float toeRoom)
    {
        var used = new HashSet<int>(T);
        var verts = used.Where(v => P[v * 3] * s > 0.015f && P[v * 3 + 1] < top).ToArray();
        float zMin = float.PositiveInfinity, zMax = float.NegativeInfinity;
        foreach (var v in verts) { zMin = MathF.Min(zMin, P[v * 3 + 2]); zMax = MathF.Max(zMax, P[v * 3 + 2]); }
        const int bins = 44;
        float span = zMax - zMin;
        var minX = new float[bins]; var maxX = new float[bins]; var minY = new float[bins]; var maxY = new float[bins];
        Array.Fill(minX, float.PositiveInfinity); Array.Fill(minY, float.PositiveInfinity);
        Array.Fill(maxX, float.NegativeInfinity); Array.Fill(maxY, float.NegativeInfinity);
        foreach (var v in verts)
        {
            int b = Math.Clamp((int)MathF.Floor((P[v * 3 + 2] - zMin) / span * bins), 0, bins - 1);
            minX[b] = MathF.Min(minX[b], P[v * 3]); maxX[b] = MathF.Max(maxX[b], P[v * 3]);
            minY[b] = MathF.Min(minY[b], P[v * 3 + 1]); maxY[b] = MathF.Max(maxY[b], P[v * 3 + 1]);
        }
        for (int b = 0; b < bins; b++)
        {
            if (float.IsFinite(minX[b])) continue;
            // (An empty slice takes its nearest neighbour's.)
            for (int dd = 1; dd < bins; dd++)
            {
                int o = b - dd >= 0 && float.IsFinite(minX[b - dd]) ? b - dd : b + dd < bins && float.IsFinite(minX[b + dd]) ? b + dd : -1;
                if (o < 0) continue;
                minX[b] = minX[o]; maxX[b] = maxX[o]; minY[b] = minY[o]; maxY[b] = maxY[o];
                break;
            }
        }
        var cx = new float[bins]; var w = new float[bins];
        for (int b = 0; b < bins; b++) { cx[b] = (minX[b] + maxX[b]) / 2; w[b] = (maxX[b] - minX[b]) / 2; }
        var lo = (float[])minY.Clone(); var hi = (float[])maxY.Clone();
        // (Smoothed along the foot, the toes' knuckles and the ankle's bones go into one clean form;
        // the widths and heights keep the largest of their neighbours first, so the form still holds the foot.)
        void Soften(float[] a, int passes, bool hold)
        {
            for (int p = 0; p < passes; p++)
            {
                var c = (float[])a.Clone();
                for (int b = 0; b < bins; b++)
                {
                    float l = c[Math.Max(0, b - 1)], r = c[Math.Min(bins - 1, b + 1)];
                    a[b] = hold ? MathF.Max(c[b], MathF.Max((l + 2 * c[b] + r) / 4, (l + r) / 2)) : (l + 2 * c[b] + r) / 4;
                }
            }
        }
        Soften(w, 2, true); Soften(hi, 2, true); Soften(w, 7, false); Soften(hi, 5, false); Soften(cx, 8, false); Soften(lo, 3, false);
        // (The shoe stands flat on its sole at the back, where the heel's underside rounds up.)
        int heelLow = 0;
        for (int b = 1; b < bins / 3; b++) if (lo[b] < lo[heelLow]) heelLow = b;
        for (int b = 0; b < heelLow; b++) lo[b] = lo[heelLow];
        float z0 = zMin - clear * 0.8f, z1 = zMax + toeRoom;
        float At(float[] a, float z)
        {
            float f = Math.Clamp((z - zMin) / span * bins - 0.5f, 0, bins - 1);
            int i = Math.Min(bins - 2, (int)MathF.Floor(f));
            return a[i] + (a[i + 1] - a[i]) * (f - i);
        }
        Ring RingAt(float u)
        {
            float z = z0 + u * (z1 - z0);
            float loU = At(lo, z) - 0.0005f, hiU = At(hi, z) + clear, wU = At(w, z) + clear;
            // Rounded in plan at the toe and the heel; at the toe the top comes down to a rounded nose.
            wU *= Round((z - (zMax - 0.03f)) / (z1 - (zMax - 0.03f)), 2.5f) * Round((0.16f - u) / 0.16f, 2.4f);
            float tip = loU + 0.4f * (hiU - loU);
            float fh = Round((z - (zMax - 0.012f)) / (z1 - (zMax - 0.012f)), 2);
            return new Ring { Cx = At(cx, z), W = MathF.Max(0, wU), Lo = tip + (loU - tip) * fh, Hi = tip + (hiU - tip) * fh };
        }
        return (z0, z1, RingAt);
    }

    /// <summary>A point of a cross-section at angle θ (0 the top, π/2 the outside of the foot, ±π the bottom).</summary>
    static Vector2 OnRing(Ring r, int s, float theta)
    {
        float mid = (r.Lo + r.Hi) / 2, hh = (r.Hi - r.Lo) / 2;
        float c = MathF.Cos(theta);
        return new Vector2(r.Cx + s * r.W * Spow(MathF.Sin(theta), 2 / (c >= 0 ? NX : NXB)),
            c >= 0 ? mid + hh * MathF.Pow(c, 2 / NTOP) : mid - hh * MathF.Pow(-c, 2 / NBOT));
    }
    /// <summary>The angle from the top at which a cross-section reaches height y (0 if it never does).</summary>
    static float ThetaAt(Ring r, float y)
    {
        float mid = (r.Lo + r.Hi) / 2, hh = (r.Hi - r.Lo) / 2;
        if (hh <= 1e-6f || y >= r.Hi) return 0;
        if (y >= mid) return MathF.Acos(MathF.Pow((y - mid) / hh, NTOP / 2));
        if (y <= r.Lo) return MathF.PI;
        return MathF.PI - MathF.Acos(MathF.Pow((mid - y) / hh, NBOT / 2));
    }

    /// <summary>A grid of points meshed as a surface (three.js winding); normals from its quads, made to face away from <paramref name="centre"/>.</summary>
    static Surface Grid(List<Vector3[]> points, bool closedRows, bool closedCols, Func<int, Vector3>? centre)
    {
        int rows = points.Count, cols = points[0].Length;
        var pos = new float[rows * cols * 3];
        for (int i = 0; i < rows; i++) for (int j = 0; j < cols; j++) { var p = points[i][j]; int at = (i * cols + j) * 3; pos[at] = p.X; pos[at + 1] = p.Y; pos[at + 2] = p.Z; }
        var idx = new List<int>();
        int ri = closedRows ? rows : rows - 1, cj = closedCols ? cols : cols - 1;
        for (int i = 0; i < ri; i++)
            for (int j = 0; j < cj; j++)
            {
                int a = i * cols + j, b = (i + 1) % rows * cols + j, c = (i + 1) % rows * cols + (j + 1) % cols, d = i * cols + (j + 1) % cols;
                idx.AddRange([a, b, c, a, c, d]);
            }
        var nor = new float[pos.Length];
        for (int t = 0; t < idx.Count; t += 3)
        {
            int a = idx[t], b = idx[t + 1], c = idx[t + 2];
            float ax = pos[a * 3], ay = pos[a * 3 + 1], az = pos[a * 3 + 2];
            float ux = pos[b * 3] - ax, uy = pos[b * 3 + 1] - ay, uz = pos[b * 3 + 2] - az;
            float vx = pos[c * 3] - ax, vy = pos[c * 3 + 1] - ay, vz = pos[c * 3 + 2] - az;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            foreach (int v in (ReadOnlySpan<int>)[a, b, c]) { nor[v * 3] += nx; nor[v * 3 + 1] += ny; nor[v * 3 + 2] += nz; }
        }
        // (Points that coincide, as at a closed seam or a collapsed end, share one normal.)
        var shared = new Dictionary<(int, int, int), Vector3>();
        (int, int, int) Key(int v) => ((int)MathF.Round(pos[v * 3] * 1e5f), (int)MathF.Round(pos[v * 3 + 1] * 1e5f), (int)MathF.Round(pos[v * 3 + 2] * 1e5f));
        for (int v = 0; v < rows * cols; v++)
        {
            var k = Key(v); var n = new Vector3(nor[v * 3], nor[v * 3 + 1], nor[v * 3 + 2]);
            shared[k] = shared.TryGetValue(k, out var sum) ? sum + n : n;
        }
        float outward = 0;
        for (int v = 0; v < rows * cols; v++)
        {
            var n = shared[Key(v)];
            float l = n.Length(); if (l < 1e-20f) l = 1;
            n /= l;
            nor[v * 3] = n.X; nor[v * 3 + 1] = n.Y; nor[v * 3 + 2] = n.Z;
            if (centre is not null)
            {
                var c = centre(v / cols);
                outward += (pos[v * 3] - c.X) * n.X + (pos[v * 3 + 1] - c.Y) * n.Y + (pos[v * 3 + 2] - c.Z) * n.Z;
            }
        }
        if (centre is not null && outward < 0)
        {
            for (int t = 0; t < idx.Count; t += 3) (idx[t + 1], idx[t + 2]) = (idx[t + 2], idx[t + 1]);
            for (int v = 0; v < nor.Length; v++) nor[v] = -nor[v];
        }
        return new Surface { Positions = pos, Normals = nor, Indices = idx.ToArray() };
    }

    /// <summary>A tube of radius r (or a flat band r × rh) along a path, closed into a loop or capped.</summary>
    static Surface Tube(IReadOnlyList<Vector3> path, float r, bool loop, int around = 8, float rh = -1, Vector3? upAxis = null)
    {
        if (rh < 0) rh = r;
        var up = upAxis ?? Vector3.Up;
        int n = path.Count;
        var rows = new List<Vector3[]>();
        for (int i = 0; i < n; i++)
        {
            var a = path[loop ? (i - 1 + n) % n : Math.Max(0, i - 1)]; var b = path[loop ? (i + 1) % n : Math.Min(n - 1, i + 1)];
            var t = (b - a); t = t.LengthSquared() > 0 ? t.Normalized() : Vector3.Forward;
            var side = t.Cross(up); side = side.LengthSquared() > 0 ? side.Normalized() : Vector3.Right;
            var nrm = side.Cross(t);
            var row = new Vector3[around];
            for (int k = 0; k < around; k++)
            {
                float q = k / (float)around * MathF.PI * 2;
                row[k] = path[i] + side * (MathF.Cos(q) * r) + nrm * (MathF.Sin(q) * rh);
            }
            rows.Add(row);
        }
        if (!loop)
        {
            rows.Insert(0, Enumerable.Repeat(path[0], around).ToArray());
            rows.Add(Enumerable.Repeat(path[n - 1], around).ToArray());
        }
        return Grid(rows, loop, true, i => path[Math.Clamp(loop ? i : i - 1, 0, n - 1)]);
    }

    static Surface Merge(IEnumerable<Surface> surfaces)
    {
        var P = new List<float>(); var N = new List<float>(); var I = new List<int>();
        foreach (var s in surfaces)
        {
            int at = P.Count / 3;
            P.AddRange(s.Positions); N.AddRange(s.Normals);
            foreach (var i in s.Indices) I.Add(i + at);
        }
        return new Surface { Positions = P.ToArray(), Normals = N.ToArray(), Indices = I.ToArray() };
    }

    /// <summary>The leg's outline at height y, out from its middle at each of n angles (round y from +x toward +z), plus pad.</summary>
    static (Vector3 c, float[] r) LegRing(float[] P, int[] T, int s, float y, int n, float pad)
    {
        var xs = new List<float>(); var zs = new List<float>();
        for (int t = 0; t < T.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = T[t + e], b = T[t + (e + 1) % 3];
                float ya = P[a * 3 + 1], yb = P[b * 3 + 1];
                if ((ya - y) * (yb - y) > 0 || ya == yb) continue;
                float k = (y - ya) / (yb - ya);
                float x = P[a * 3] + (P[b * 3] - P[a * 3]) * k;
                if (x * s < 0.02f) continue;
                xs.Add(x); zs.Add(P[a * 3 + 2] + (P[b * 3 + 2] - P[a * 3 + 2]) * k);
            }
        float cx = 0, cz = 0;
        for (int i = 0; i < xs.Count; i++) { cx += xs[i]; cz += zs[i]; }
        cx /= Math.Max(1, xs.Count); cz /= Math.Max(1, xs.Count);
        var r = new float[n];
        for (int i = 0; i < xs.Count; i++)
        {
            float dx = xs[i] - cx, dz = zs[i] - cz;
            float turn = MathF.Atan2(dz, dx) / (MathF.PI * 2);
            int b = (int)MathF.Round((turn % 1 + 1) * n) % n;
            r[b] = MathF.Max(r[b], MathF.Sqrt(dx * dx + dz * dz));
        }
        for (int b = 0; b < n; b++) if (r[b] == 0) r[b] = MathF.Max(r[(b + n - 1) % n], r[(b + 1) % n]);
        for (int pass = 0; pass < 2; pass++) { var c = (float[])r.Clone(); for (int b = 0; b < n; b++) r[b] = MathF.Max(c[b], (c[(b + n - 1) % n] + c[(b + 1) % n]) / 2); }
        for (int pass = 0; pass < 3; pass++) { var c = (float[])r.Clone(); for (int b = 0; b < n; b++) r[b] = (c[(b + n - 1) % n] + 2 * c[b] + c[(b + 1) % n]) / 4; }
        for (int b = 0; b < n; b++) r[b] += pad;
        return (new Vector3(cx, y, cz), r);
    }

    sealed record Part(string Name, Surface Surface, Color Color, float Roughness);

    public static void Make(ShapedPerson person, Dressing d)
    {
        var look = person.Look;
        string style = look.ShoeStyle;
        if (style == "barefoot") return;
        var m = person.Plan.Marks;
        if (d.Weigher is null) BodyFields.For(person, d);
        var weigher = d.Weigher!;
        var P = person.Human.Positions;
        var all = PersonShape.SkinTriangles(person.Human.Asset);
        float footTop = style == "boots" ? m.Knee.Y - 0.08f : m.Ankle.Y + 0.13f;
        var feet = new (List<Part> parts, Func<float, float, float, bool> inside, List<Vector3> soles)[2];
        System.Threading.Tasks.Parallel.For(0, 2, k =>
        {
            int s = k == 0 ? 1 : -1;
            var kept = new List<int>();
            for (int t = 0; t < all.Length; t += 3)
            {
                bool keep = true;
                for (int c = 0; c < 3; c++) { int v = all[t + c]; if (P[v * 3 + 1] > footTop || P[v * 3] * s < 0.02f) keep = false; }
                if (keep) kept.AddRange([all[t], all[t + 1], all[t + 2]]);
            }
            feet[k] = MakeOne(look, m, person.Lift, s, P, kept.ToArray());
        });
        var soles = new List<Vector3>(); var soleBones = new List<int>();
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? 1 : -1;
            int footBone = s > 0 ? Bone.FootL : Bone.FootR;
            var (parts, inside, footSoles) = feet[k];
            foreach (var p in footSoles) { soles.Add(p); soleBones.Add(footBone); }
            d.Add(Piece(s > 0 ? "shoeL" : "shoeR", parts, m.Ankle.Y, footBone, weigher));
            float side = s;
            d.AddCover((x, y, z) => x * side > 0 && inside(x, y, z));
        }
        d.Soles = soles.ToArray();
        d.SoleBones = soleBones.ToArray();
    }

    /// <summary>A shoe's parts as one skinned mesh: the part number rides in UV.x, the shader's mask.</summary>
    static SkinnedPiece Piece(string name, List<Part> parts, float ankleY, int footBone, SkinWeigher weigher)
    {
        var verts = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var index = new List<int>();
        for (int p = 0; p < parts.Count; p++)
        {
            var s = parts[p].Surface;
            int at = verts.Count;
            for (int v = 0; v < s.Positions.Length / 3; v++)
            {
                verts.Add(new Vector3(s.Positions[v * 3], s.Positions[v * 3 + 1], s.Positions[v * 3 + 2]));
                normals.Add(new Vector3(s.Normals[v * 3], s.Normals[v * 3 + 1], s.Normals[v * 3 + 2]));
                uvs.Add(new Vector2(p, 0));
            }
            // (Godot's front faces wind the other way.)
            for (int t = 0; t < s.Indices.Length; t += 3) index.AddRange([s.Indices[t] + at, s.Indices[t + 2] + at, s.Indices[t + 1] + at]);
        }
        int n = verts.Count;
        var bones = new int[n * 4]; var weights = new float[n * 4];
        for (int v = 0; v < n; v++)
        {
            var q = verts[v];
            // The foot of the shoe is rigid on the foot; a boot's shaft and a strap follow the skin.
            if (q.Y < ankleY - 0.015f) { bones[v * 4] = footBone; weights[v * 4] = 1; }
            else weigher.Weigh(q.X, q.Y, q.Z, bones, weights, v * 4);
        }
        var colors = parts.Select(p => p.Color).ToArray();
        var rough = parts.Select(p => p.Roughness).ToArray();
        var vs = verts.ToArray(); var ns = normals.ToArray(); var us = uvs.ToArray(); var ix = index.ToArray();
        var names = parts.Select(p => p.Name).ToArray();
        return new SkinnedPiece(name, new MeshData { Verts = vs, Normals = ns, Index = ix, Bones = bones, Weights = weights, Uvs = us }, () => Materials.Shoe(colors, rough))
        {
            Recolour = (mat, look) =>
            {
                var c = LookPalette.Linear(look.Shoes);
                var now = new Color[colors.Length];
                for (int i = 0; i < colors.Length; i++)
                {
                    float tone = names[i] == "laces" ? LookPalette.LACES : colors[i].A >= 2 ? colors[i].A - 2 : -1;
                    var p = LookPalette.ShoePart(c, tone, new Rgb(colors[i].R, colors[i].G, colors[i].B));
                    now[i] = new Color(p.R, p.G, p.B);
                }
                Materials.SetShoe((ShaderMaterial)mat, now);
            },
        };
    }

    static (List<Part>, Func<float, float, float, bool>, List<Vector3>) MakeOne(Appearance look, Landmarks m, float lift, int s, float[] P, int[] T)
    {
        string style = look.ShoeStyle;
        // (The alpha marks how a part takes the shoe's colour, for a recolour: 2 + the tone; 1 is fixed.)
        var shoe = Hex.Linear(look.Shoes); shoe.A = 3;
        Color Tone(float by) => new(shoe.R * by, shoe.G * by, shoe.B * by, 2 + by);
        var white = Hex.Linear("#f3f0ea");
        float ankleY = m.Ankle.Y;
        bool open = style is "heels" or "flats";
        float clear = style == "boots" ? 0.0045f : open ? 0.003f : 0.0035f;
        float toeRoom = style == "heels" ? 0.024f : style == "boots" ? 0.016f : style == "sneakers" ? 0.015f : 0.013f;
        var (z0, z1, ring) = FitLast(P, T, s, ankleY + (style == "boots" ? 0.075f : 0.035f), clear, toeRoom);
        float ZAt(float u) => z0 + u * (z1 - z0);

        float Topline(float u)
        {
            var r = ring(u);
            return style switch
            {
                "sneakers" => ankleY + 0.014f - 0.009f * Smooth(0.1f, 0.24f, u) * (1 - Smooth(0.26f, 0.36f, u)) + 0.2f * Smooth(0.36f, 0.5f, u),
                "boots" => ankleY + 0.045f + 0.2f * Smooth(0.44f, 0.56f, u),
                "flats" => r.Lo + 0.017f + 0.014f * (1 - Smooth(0.02f, 0.24f, u)) + 0.08f * Smooth(0.6f, 0.74f, u),
                // A pump: a high counter round the heel, low over the arch, closed over the toes.
                _ => r.Lo + 0.02f + 0.024f * (1 - Smooth(0.04f, 0.3f, u)) + 0.08f * Smooth(0.58f, 0.72f, u),
            };
        }

        const int NU = 76, NT = 44;
        var rings = new Ring[NU + 1];
        for (int i = 0; i <= NU; i++) rings[i] = ring(i / (float)NU);
        Vector3 Point(int i, float theta) { var q = OnRing(rings[i], s, theta); return new Vector3(q.X, q.Y, ZAt(i / (float)NU)); }
        Vector3 CentreOf(int i) => new(rings[i].Cx, (rings[i].Lo + rings[i].Hi) / 2, ZAt(i / (float)NU));
        Vector3 On(float u, float theta) { var q = OnRing(ring(u), s, theta); return new Vector3(q.X, q.Y, ZAt(u)); }
        // A point of the last at (u, θ), pushed out along the last's own normal by off.
        Vector3 LastAt(float u, float theta, float off)
        {
            const float e = 1e-3f;
            var p = On(u, theta);
            if (off == 0) return p;
            var a = On(MathF.Min(1, u + e), theta) - On(MathF.Max(0, u - e), theta);
            var pt = OnRing(ring(u), s, theta + e) - OnRing(ring(u), s, theta - e);
            var b = new Vector3(pt.X, pt.Y, 0);
            var n = a.Cross(b);
            var r = ring(u);
            var c = new Vector3(r.Cx, (r.Lo + r.Hi) / 2, p.Z);
            if (n.LengthSquared() < 1e-24f) n = new Vector3(p.X - c.X, p.Y - c.Y, 0);
            if ((p - c).Dot(n) < 0) n = -n;
            return p + n.Normalized() * off;
        }

        // ---------------------------------------------------------------- the upper
        var cut = new float[NU + 1];
        for (int i = 0; i <= NU; i++) cut[i] = ThetaAt(rings[i], Topline(i / (float)NU));
        if (open)
        {
            // (Along an open shoe's sides, rows the topline passed over take their open neighbours' cut,
            // and a running median takes out rows that stood up alone.)
            int iEnd = (int)MathF.Round(NU * (style == "heels" ? 0.56f : 0.58f));
            int a = 0;
            while (a < iEnd && cut[a] <= 1e-4f) a++;
            for (int i = a + 1; i < iEnd; i++)
            {
                if (cut[i] > 1e-4f) continue;
                int b = i;
                while (b < iEnd && cut[b] <= 1e-4f) b++;
                float left = cut[i - 1], right = b < iEnd ? cut[b] : left;
                for (int q = i; q < b; q++) cut[q] = left + (right - left) * (q - i + 1) / (b - i + 1);
                i = b;
            }
            var c = (float[])cut.Clone();
            for (int i = a; i < iEnd; i++)
            {
                var win = c[Math.Max(a, i - 5)..Math.Min(iEnd, i + 6)].OrderBy(v => v).ToArray();
                cut[i] = win[win.Length >> 1];
            }
        }
        for (int pass = 0; pass < (style == "boots" ? 0 : 6); pass++)
        {
            var c = (float[])cut.Clone();
            for (int i = 1; i < NU; i++) cut[i] = c[i] > 0 || c[i - 1] > 0 || c[i + 1] > 0 ? (c[i - 1] + 2 * c[i] + c[i + 1]) / 4 : 0;
        }
        if (open)
        {
            // A pump's or a flat's vamp is one round curve across the foot: a quarter ellipse.
            int i0 = (int)MathF.Round(NU * (style == "heels" ? 0.54f : 0.56f)), iv = (int)MathF.Round(NU * (style == "heels" ? 0.71f : 0.73f));
            float c0 = cut[i0];
            for (int i = i0 + 1; i <= NU; i++)
            {
                float t = (i - i0) / (float)(iv - i0);
                cut[i] = t >= 1 ? 0 : c0 * MathF.Sqrt(MathF.Max(0, 1 - t * t));
            }
        }
        var upperRows = new List<Vector3[]>();
        for (int i = 0; i <= NU; i++)
        {
            var row = new Vector3[NT + 1];
            for (int j = 0; j <= NT; j++) row[j] = Point(i, cut[i] + (MathF.PI * 2 - 2 * cut[i]) * j / NT);
            upperRows.Add(row);
        }
        var openRows = Enumerable.Range(0, NU + 1).Where(i => cut[i] > 1e-4f).ToList();
        if (open && openRows.Count > 4)
        {
            // The opening's edge made one smooth line in space; the columns next to it follow, fading.
            foreach (int side in new[] { 0, NT })
            {
                var pts = openRows.Select(i => upperRows[i][side]).ToArray();
                var sm = (Vector3[])pts.Clone();
                for (int pass = 0; pass < 60; pass++)
                {
                    var c = (Vector3[])sm.Clone();
                    for (int q = 1; q < sm.Length - 1; q++)
                    {
                        var avg = (c[q - 1] + 2 * c[q] + c[q + 1]) / 4;
                        sm[q] = pass < 14 ? avg : new Vector3(c[q].X, avg.Y, c[q].Z);
                    }
                }
                for (int q = 0; q < openRows.Count; q++)
                {
                    var dlt = sm[q] - pts[q];
                    for (int jj = 0; jj < 6; jj++) upperRows[openRows[q]][side == 0 ? jj : NT - jj] += dlt * (1 - jj / 6f);
                }
            }
        }
        var upper = Grid(upperRows, false, false, CentreOf);
        if (style == "boots")
        {
            // (The top two centimetres drawn in under where the shaft laps over them; the foot's shading
            // stood up toward the shaft's over the instep.)
            float cutY = ankleY + 0.045f;
            var Pp = upper.Positions; var N = upper.Normals;
            float mx = 0, mz = 0; int cnt = 0;
            for (int v = 0; v < Pp.Length / 3; v++) if (MathF.Abs(Pp[v * 3 + 1] - cutY) <= 0.004f) { mx += Pp[v * 3]; mz += Pp[v * 3 + 2]; cnt++; }
            if (cnt > 0)
            {
                mx /= cnt; mz /= cnt;
                for (int v = 0; v < Pp.Length / 3; v++)
                {
                    float t = Smooth(cutY - 0.03f, cutY - 0.008f, Pp[v * 3 + 1]);
                    if (t <= 0) continue;
                    float dx = Pp[v * 3] - mx, dz = Pp[v * 3 + 2] - mz, l = MathF.Max(1e-9f, MathF.Sqrt(dx * dx + dz * dz));
                    Pp[v * 3] -= dx / l * 0.005f * t; Pp[v * 3 + 2] -= dz / l * 0.005f * t;
                }
            }
            for (int v = 0; v < Pp.Length / 3; v++)
            {
                float q = Smooth(cutY - 0.05f, cutY - 0.004f, Pp[v * 3 + 1]);
                if (q <= 0) continue;
                N[v * 3 + 1] *= 1 - 0.85f * q;
                float l = MathF.Sqrt(N[v * 3] * N[v * 3] + N[v * 3 + 1] * N[v * 3 + 1] + N[v * 3 + 2] * N[v * 3 + 2]);
                if (l > 0) { N[v * 3] /= l; N[v * 3 + 1] /= l; N[v * 3 + 2] /= l; }
            }
        }
        // The opening's edge: down the outside from the heel to the throat, back up the inside.
        var edge = openRows.Select(i => upperRows[i][0]).Concat(Enumerable.Reverse(openRows).Select(i => upperRows[i][NT])).ToList();
        var parts = new List<Part>();

        // ---------------------------------------------------------------- the sole
        float welt = style == "sneakers" ? 0.0035f : style == "boots" ? 0.003f : 0.0012f;
        float[] SideLine(int kk)
        {
            var line = rings.Select(r => r.Cx + kk * s * r.W).ToArray();
            for (int pass = 0; pass < 12; pass++)
            {
                var c = (float[])line.Clone();
                for (int i = 2; i < NU - 1; i++) line[i] = (c[i - 1] + 2 * c[i] + c[i + 1]) / 4;
            }
            return line;
        }
        var outerL = SideLine(1); var innerL = SideLine(-1);
        var fp = new List<(float x, float z, float u)>();
        for (int i = 0; i <= NU; i++) fp.Add((outerL[i], ZAt(i / (float)NU), i / (float)NU));
        for (int i = NU - 1; i >= 1; i--) fp.Add((innerL[i], ZAt(i / (float)NU), i / (float)NU));
        int nf = fp.Count;
        var onx = new float[nf]; var onz = new float[nf];
        for (int q = 0; q < nf; q++)
        {
            var a = fp[(q - 1 + nf) % nf]; var b = fp[(q + 1) % nf];
            float nx = (b.z - a.z) * s, nz = -(b.x - a.x) * s, l = MathF.Max(1e-12f, MathF.Sqrt(nx * nx + nz * nz));
            onx[q] = nx / l; onz[q] = nz / l;
        }
        for (int pass = 0; pass < 3; pass++)
        {
            var cx = (float[])onx.Clone(); var cz = (float[])onz.Clone();
            for (int q = 0; q < nf; q++)
            {
                int a = (q - 1 + nf) % nf, b = (q + 1) % nf;
                float nx = cx[a] + 2 * cx[q] + cx[b], nz = cz[a] + 2 * cz[q] + cz[b], l = MathF.Max(1e-12f, MathF.Sqrt(nx * nx + nz * nz));
                onx[q] = nx / l; onz[q] = nz / l;
            }
        }
        float Spring(float u) => style == "sneakers" ? 0.012f * MathF.Pow(Smooth(0.72f, 1.02f, u), 1.5f) : style == "flats" ? 0.003f * Smooth(0.8f, 1, u) : 0;
        var raw = rings.Select(r => r.Lo).ToArray();
        bool deep = style is "sneakers" or "boots";
        int reach = deep ? 12 : 5;
        var loLine = new float[NU + 1];
        for (int i = 0; i <= NU; i++) { float best = float.NegativeInfinity; for (int q = Math.Max(0, i - reach); q <= Math.Min(NU, i + reach); q++) best = MathF.Max(best, raw[q]); loLine[i] = best; }
        for (int pass = 0; pass < (deep ? 40 : 8); pass++)
        {
            var c = (float[])loLine.Clone();
            for (int i = 0; i <= NU; i++) loLine[i] = MathF.Max(raw[i], (c[Math.Max(0, i - 1)] + 2 * c[i] + c[Math.Min(NU, i + 1)]) / 4);
        }
        float LoAt(float u)
        {
            float f = Math.Clamp(u * NU, 0, NU);
            int i = Math.Min(NU - 1, (int)MathF.Floor(f));
            return loLine[i] + (loLine[i + 1] - loLine[i]) * (f - i);
        }
        float flat = lift;
        for (int i = (int)MathF.Round(NU * 0.05f); i < (int)MathF.Round(NU * 0.82f); i++) flat = MathF.Max(flat, loLine[i]);
        float SoleTop(float u)
        {
            float lo = LoAt(Math.Clamp(u, 0, 1));
            if (style == "sneakers") return flat + 0.007f + 0.005f * Smooth(0.7f, 1.0f, u);
            if (style == "boots") return MathF.Max(lift, lo) + 0.006f + 0.003f * (1 - Smooth(0.25f, 0.32f, u));
            return lo + 0.0045f;
        }
        float SoleBottom(float u) => style == "heels" ? MathF.Max(0, LoAt(Math.Clamp(u, 0, 1)) - 0.0045f) : Spring(u);
        Surface SoleBand(float from, float to, bool cap, bool top)
        {
            var profile = new List<(float inset, float at)>();
            const float bev = 0.0018f;
            if (from == 0) { profile.Add((bev * 0.8f, 0)); profile.Add((0, 0.12f)); } else profile.Add((0, from));
            if (to == 1) { profile.Add((0, 0.88f)); profile.Add((bev * 0.6f, 1)); } else profile.Add((0, to));
            if (top) profile.Add((welt + 0.008f, 1));
            var rows = new List<Vector3[]>();
            foreach (var (inset, at) in profile)
            {
                var row = new Vector3[nf];
                for (int q = 0; q < nf; q++)
                {
                    float b = SoleBottom(fp[q].u), t = SoleTop(fp[q].u);
                    float spanY = MathF.Max(0.002f, t - b);
                    float ins = MathF.Min(inset, spanY * 0.25f + (inset > welt ? inset : 0));
                    row[q] = new Vector3(fp[q].x + onx[q] * (welt - ins), b + MathF.Min(at, 1) * spanY, fp[q].z + onz[q] * (welt - ins));
                }
                rows.Add(row);
            }
            float cx = fp.Average(p => p.x), cz = fp.Average(p => p.z);
            if (cap) rows.Insert(0, fp.Select(p => new Vector3(cx, SoleBottom(p.u), cz)).ToArray());
            var mid = new Vector3(cx, 0.5f * (SoleBottom(0.5f) + SoleTop(0.5f)), cz);
            return Grid(rows, false, true, _ => mid);
        }
        if (style == "sneakers")
        {
            // A dark outsole under a deep white midsole that wraps up round the toe as a bumper.
            parts.Add(new Part("outsole", SoleBand(0, 0.18f, true, false), Tone(0.3f), 0.9f));
            parts.Add(new Part("midsole", SoleBand(0.18f, 1, false, true), white, 0.7f));
        }
        else parts.Add(new Part("sole", SoleBand(0, 1, true, true), style == "boots" ? Tone(0.32f) : style == "heels" ? Tone(0.45f) : Tone(0.55f), style == "boots" ? 0.85f : 0.6f));
        // The points the figure stands on: the sole's underside.
        var soles = new List<Vector3>();
        for (int q = 0; q < nf; q += 6) soles.Add(new Vector3(fp[q].x, SoleBottom(fp[q].u), fp[q].z));

        // ---------------------------------------------------------------- the boot's shaft
        var surfaces = new List<Surface> { upper };
        (float y0, float cuff, List<(Vector3 c, float[] r)> rings)? shaft = null;
        if (style == "boots")
        {
            bool under = look.BottomStyle is "jeans" or "trousers" or "leggings";
            float cuff = under ? ankleY + 0.085f : m.Knee.Y - 0.15f;
            float y0 = ankleY + 0.045f;
            const int N = 48;
            float mx = edge.Average(p => p.X), mz = edge.Average(p => p.Z);
            float RadiusOf(float phi)
            {
                float dx = MathF.Cos(phi), dz = MathF.Sin(phi), best = 0;
                for (int q = 0; q < edge.Count; q++)
                {
                    var a = edge[q]; var b = edge[(q + 1) % edge.Count];
                    float ax = a.X - mx, az = a.Z - mz, bx = b.X - mx, bz = b.Z - mz, ex = bx - ax, ez = bz - az;
                    float den = dx * ez - dz * ex;
                    if (MathF.Abs(den) < 1e-12f) continue;
                    float t = (ax * ez - az * ex) / den, v = (ax * dz - az * dx) / den;
                    if (t > 0 && v >= 0 && v <= 1) best = MathF.Max(best, t);
                }
                return best;
            }
            var bse = Enumerable.Range(0, N).Select(j => RadiusOf(j / (float)N * MathF.PI * 2)).ToArray();
            var heights = new List<float>();
            for (float y = y0; y < cuff; y += 0.008f) heights.Add(y);
            heights.Add(cuff);
            var ringsUp = new List<(Vector3 c, float[] r)>();
            foreach (var y in heights)
            {
                var leg = LegRing(P, T, s, y, N, 0.0045f + 0.002f * Smooth(y0, cuff, y));
                float t = Smooth(y0, y0 + 0.06f, y);
                var c = new Vector3(mx + (leg.c.X - mx) * t, y, mz + (leg.c.Z - mz) * t);
                var r = new float[N];
                for (int j = 0; j < N; j++) r[j] = MathF.Max(bse[j] + (leg.r[j] - bse[j]) * t, leg.r[j]);
                ringsUp.Add((c, r));
            }
            int nr = ringsUp.Count;
            for (int pass = 0; pass < 3; pass++)
                for (int q = 1; q < nr - 1; q++)
                    for (int j = 0; j < N; j++) ringsUp[q].r[j] = MathF.Max(ringsUp[q].r[j], (ringsUp[q - 1].r[j] + ringsUp[q + 1].r[j]) / 2);
            for (int pass = 0; pass < 8; pass++)
            {
                var before = ringsUp.Select(x => x.c).ToArray();
                for (int q = 1; q < nr; q++)
                {
                    var up = before[Math.Min(nr - 1, q + 1)]; var down = before[q - 1];
                    ringsUp[q] = (new Vector3((down.X + 2 * before[q].X + up.X) / 4, before[q].Y, (down.Z + 2 * before[q].Z + up.Z) / 4), ringsUp[q].r);
                }
            }
            for (int pass = 0; pass < 6; pass++)
            {
                var before = ringsUp.Select(x => (float[])x.r.Clone()).ToArray();
                for (int q = 1; q < nr; q++)
                    for (int j = 0; j < N; j++)
                    {
                        float up = before[Math.Min(nr - 1, q + 1)][j], down = before[q - 1][j];
                        float round = (before[q][(j + N - 1) % N] + before[q][(j + 1) % N]) / 2;
                        ringsUp[q].r[j] = (2 * before[q][j] + up + down) / 4 * 0.6f + round * 0.4f;
                    }
            }
            Vector3 At((Vector3 c, float[] r) rg, int j, float add, float y) { float phi = j / (float)N * MathF.PI * 2; return new Vector3(rg.c.X + MathF.Cos(phi) * (rg.r[j] + add), y, rg.c.Z + MathF.Sin(phi) * (rg.r[j] + add)); }
            var rows = ringsUp.Select(rg => Enumerable.Range(0, N).Select(j => At(rg, j, 0, rg.c.Y)).ToArray()).ToList();
            var topRing = ringsUp[^1];
            // A rolled top: out and down over the cuff; the lining inside it.
            foreach (var (outw, down) in new[] { (0.0018f, 0.0012f), (0.003f, 0.004f), (0.0024f, 0.0075f), (0.0006f, 0.009f) })
                rows.Add(Enumerable.Range(0, N).Select(j => At(topRing, j, outw, cuff + 0.002f - down + 0.004f)).ToArray());
            rows.Add(Enumerable.Range(0, N).Select(j => At(topRing, j, -0.002f, cuff - 0.01f)).ToArray());
            // The first ring sits on the foot's opening, lapping well over its edge.
            rows[0] = rows[0].Select(p => new Vector3(mx + (p.X - mx) * 1.07f, p.Y - 0.011f, mz + (p.Z - mz) * 1.07f)).ToArray();
            if (rows.Count > 3) rows[1] = rows[1].Select(p => new Vector3(mx + (p.X - mx) * 1.03f, p.Y - 0.002f, mz + (p.Z - mz) * 1.03f)).ToArray();
            var shaftSurface = Grid(rows, false, true, i => i < nr ? ringsUp[i].c : topRing.c);
            {
                var Nn = shaftSurface.Normals; var Pp = shaftSurface.Positions;
                for (int v = 0; v < Pp.Length / 3; v++)
                {
                    float q = 1 - Smooth(y0, y0 + 0.09f, Pp[v * 3 + 1]);
                    if (q <= 0 || Pp[v * 3 + 1] > cuff - 0.012f) continue;
                    Nn[v * 3 + 1] += 0.4f * q;
                    float l = MathF.Sqrt(Nn[v * 3] * Nn[v * 3] + Nn[v * 3 + 1] * Nn[v * 3 + 1] + Nn[v * 3 + 2] * Nn[v * 3 + 2]);
                    if (l > 0) { Nn[v * 3] /= l; Nn[v * 3 + 1] /= l; Nn[v * 3 + 2] /= l; }
                }
            }
            surfaces.Add(shaftSurface);
            shaft = (y0, cuff, ringsUp);
            // A seam up the back of the shaft.
            int jb = (int)MathF.Round(N * 0.75f) % N;
            var back = ringsUp.Select(rg => At(rg, jb, 0.0006f, rg.c.Y)).ToArray();
            var seam = new List<Vector3>();
            for (int q = 0; q < back.Length; q++)
            {
                if (q + 1 < back.Length) for (int w = 0; w < 3; w++) seam.Add(back[q] + (back[q + 1] - back[q]) * w / 3f);
                else seam.Add(back[q]);
            }
            parts.Add(new Part("seam", Tube(seam, 0.0011f, false, 8, 0.0011f, Vector3.Back), Tone(0.7f), 0.6f));
        }
        parts.Add(new Part(style, Merge(surfaces), shoe, style == "heels" ? 0.32f : style == "flats" ? 0.45f : style == "boots" ? 0.6f : 0.62f));

        // ---------------------------------------------------------------- details
        Surface Patch(Func<float, float> from, Func<float, float> to, float theta0, float theta1, float off, int nu = 24, int nt = 20)
        {
            var rows = new List<Vector3[]>();
            for (int i = 0; i <= nu; i++)
            {
                var row = new Vector3[nt + 1];
                for (int j = 0; j <= nt; j++)
                {
                    float theta = theta0 + (theta1 - theta0) * j / nt;
                    float u = from(theta) + (to(theta) - from(theta)) * i / nu;
                    // (The patch's edges come down onto the upper, so they show as a lip, never a gap.)
                    float edgeIn = Math.Min(Math.Min(i, nu - i), Math.Min(j, nt - j)) == 0 ? 0.35f : 1;
                    row[j] = LastAt(Math.Clamp(u, 0.001f, 0.999f), theta, off * edgeIn);
                }
                rows.Add(row);
            }
            return Grid(rows, false, false, i =>
            {
                float u = Math.Clamp((from(0) + to(0)) / 2 + (i / (float)nu - 0.5f) * 0.01f, 0.001f, 0.999f);
                var r = ring(u);
                return new Vector3(r.Cx, (r.Lo + r.Hi) / 2, ZAt(u));
            });
        }
        Surface EdgeTube(float r, float rh = -1) => Tube(edge, r, true, 8, rh);

        if (style == "sneakers")
        {
            // A toe cap, a tongue up the throat, eyestays either side of it, laces across, a padded collar.
            parts.Add(new Part("toecap", Patch(th => 0.76f + 0.035f * (1 - MathF.Cos(th * 0.55f)), _ => 1.002f, -2.55f, 2.55f, 0.0008f, 22, 40), Tone(0.86f), 0.6f));
            parts.Add(new Part("tongue", Patch(_ => 0.26f, _ => 0.72f, -0.42f, 0.42f, 0.0016f, 26, 10), Tone(0.9f), 0.75f));
            foreach (int side in new[] { 1, -1 })
            {
                float a = side > 0 ? 0.36f : -0.8f, b = side > 0 ? 0.8f : -0.36f;
                parts.Add(new Part("eyestay", Patch(t => 0.37f + 0.02f * MathF.Abs(t), _ => 0.72f, a, b, 0.0011f, 20, 8), Tone(0.7f), 0.6f));
            }
            var lace = shoe.R + shoe.G + shoe.B > 1.5f ? Tone(0.45f) : white;
            var cords = new List<Surface>();
            for (int q = 0; q < 5; q++)
            {
                float u = 0.44f + (0.69f - 0.44f) * q / 4;
                var path = new List<Vector3>();
                for (int w = 0; w <= 12; w++)
                {
                    float theta = -0.62f + 1.24f * w / 12;
                    path.Add(LastAt(u + 0.006f * MathF.Cos(theta * 2.5f), theta, 0.0026f + 0.0008f * MathF.Cos(theta / 0.62f * (MathF.PI / 2))));
                }
                cords.Add(Tube(path, 0.0012f, false, 6));
            }
            parts.Add(new Part("laces", Merge(cords), lace, 0.85f));
            parts.Add(new Part("collar", EdgeTube(0.0035f, 0.0045f), Tone(0.62f), 0.7f));
        }
        else if (open) parts.Add(new Part("edge", EdgeTube(0.0012f), Tone(0.8f), 0.45f));
        else if (style == "boots")
            parts.Add(new Part("welt", Tube(edge.Select(p => p - new Vector3(0, 0.0025f, 0)).ToList(), 0.0009f, true, 8), Tone(0.97f), 0.6f));
        if (style == "flats")
        {
            // A small bow on the vamp.
            var at = LastAt(0.72f, 0, 0.002f);
            var bow = new List<Surface>();
            foreach (int side in new[] { 1, -1 })
            {
                var path = new List<Vector3>();
                for (int q = 0; q < 24; q++)
                {
                    float a = q / 24f * MathF.PI * 2;
                    path.Add(new Vector3(at.X + side * (0.006f + 0.0045f * MathF.Cos(a)), at.Y + 0.0012f + 0.0008f * MathF.Sin(a), at.Z + 0.0035f * MathF.Sin(a)));
                }
                bow.Add(Tube(path, 0.0014f, true, 8));
            }
            bow.Add(Tube([at + new Vector3(-0.002f, 0.0015f, 0), at + new Vector3(0.002f, 0.0015f, 0)], 0.002f, false, 8));
            parts.Add(new Part("bow", Merge(bow), Tone(0.62f), 0.4f));
        }
        if (style == "heels")
        {
            // A stiletto under the back of the heel: wide where it meets the shoe, flaring along the
            // heel's underside, a thin stem down to a small top-piece on the ground.
            const float uHeel = 0.085f;
            var r = ring(uHeel);
            float topY = SoleBottom(uHeel) + 0.001f, backZ = ZAt(0.02f);
            var post = new List<Vector3[]>();
            const int rowsN = 10;
            for (int i = 0; i <= rowsN; i++)
            {
                float t = i / (float)rowsN;
                float y = topY + (0.0005f - topY) * t;
                float half = 0.0042f + (r.W * 0.55f - 0.0042f) * MathF.Pow(1 - t, 3);
                float depth = 0.0045f + 0.012f * MathF.Pow(1 - t, 3);
                float cz = backZ + 0.008f + 0.004f * t + depth * 0.6f;
                var rg = new Vector3[12];
                for (int q = 0; q < 12; q++)
                {
                    float a = q / 12f * MathF.PI * 2;
                    rg[q] = new Vector3(r.Cx + Spow(MathF.Cos(a), 0.7f) * half, y, cz + Spow(MathF.Sin(a), 0.7f) * depth);
                }
                post.Add(rg);
            }
            post.Add(Enumerable.Repeat(new Vector3(r.Cx, 0.0005f, backZ + 0.012f + 0.0045f * 0.6f), 12).ToArray());
            parts.Add(new Part("heel", Grid(post, false, true, i => new Vector3(r.Cx, post[Math.Min(i, rowsN)][0].Y, backZ + 0.014f)), Tone(0.85f), 0.32f));
            soles.Add(new Vector3(r.Cx, 0.0005f, backZ + 0.015f));
            // An ankle strap, and a strip up the back joining it to the counter.
            float strapY = ankleY + 0.018f;
            const int N = 40;
            var legAt = LegRing(P, T, s, strapY, N, 0.0018f);
            var strapPath = Enumerable.Range(0, N).Select(j => new Vector3(legAt.c.X + MathF.Cos(j / (float)N * MathF.PI * 2) * legAt.r[j], strapY, legAt.c.Z + MathF.Sin(j / (float)N * MathF.PI * 2) * legAt.r[j])).ToList();
            parts.Add(new Part("strap", Tube(strapPath, 0.0016f, true, 8, 0.0042f), shoe, 0.32f));
            var backTop = upperRows[0][0];
            int jBack = (int)MathF.Round(N * 0.75f) % N;
            var stay = new List<Vector3>();
            for (int q = 0; q <= 14; q++)
            {
                float y = backTop.Y - 0.003f + (strapY - backTop.Y + 0.003f) * q / 14;
                var ra = LegRing(P, T, s, MathF.Min(y, strapY), N, 0.0016f);
                float phi = jBack / (float)N * MathF.PI * 2;
                stay.Add(new Vector3(ra.c.X + MathF.Cos(phi) * ra.r[jBack], y, ra.c.Z + MathF.Sin(phi) * ra.r[jBack]));
            }
            for (int pass = 0; pass < 6; pass++)
            {
                var c = stay.ToArray();
                for (int q = 1; q < stay.Count - 1; q++) stay[q] = new Vector3((c[q - 1].X + 2 * c[q].X + c[q + 1].X) / 4, c[q].Y, (c[q - 1].Z + 2 * c[q].Z + c[q + 1].Z) / 4);
            }
            parts.Add(new Part("stay", Tube(stay, 0.0055f, false, 12, 0.0014f, Vector3.Back), shoe, 0.32f));
        }

        bool Inside(float x, float y, float z)
        {
            if (shaft is { } sh && y >= sh.y0 - 0.004f)
            {
                if (y > sh.cuff - 0.012f) return false;
                int q = Math.Clamp((int)MathF.Round((y - sh.y0) / 0.008f), 0, sh.rings.Count - 1);
                var (c, rr) = sh.rings[q];
                float phi = MathF.Atan2(z - c.Z, x - c.X);
                int j = (int)MathF.Round((phi / (MathF.PI * 2) % 1 + 1) * rr.Length) % rr.Length;
                return MathF.Sqrt((x - c.X) * (x - c.X) + (z - c.Z) * (z - c.Z)) < rr[j] - 0.0015f;
            }
            float uu = (z - z0) / (z1 - z0), u = MathF.Max(1e-4f, uu);
            if (uu <= -0.1f || u >= 1) return false;
            if (y > Topline(u) - 0.002f) return false;
            var r = ring(u);
            if (r.W <= 0 || r.Hi <= r.Lo) return false;
            float mid = (r.Lo + r.Hi) / 2, hh = (r.Hi - r.Lo) / 2, dy = (y - mid) / hh;
            // (In a closed shoe everything under the topline near the last is shoe: the heel, rounded
            // in plan, and the instep, measured only to the ankle, stand out of the last and broke
            // through the upper in patches.)
            if (!open) return MathF.Abs(x - r.Cx) < r.W + 0.015f && y < r.Hi + 0.02f;
            if (open)
            {
                float f = Math.Clamp(u * NU, 0, NU);
                int i = Math.Min(NU - 1, (int)MathF.Floor(f));
                float c = cut[i] + (cut[i + 1] - cut[i]) * (f - i);
                if (c > 1e-4f && MathF.Atan2(MathF.Abs(x - r.Cx) / r.W, dy) < c + 0.15f) return false;
            }
            float v = MathF.Pow(MathF.Abs(x - r.Cx) / r.W, dy > 0 ? NX : NXB) + MathF.Pow(MathF.Abs(dy), dy > 0 ? NTOP : NBOT);
            return v < (dy < 0.25f ? 8 : 1.3f);
        }
        return (parts, Inside, soles);
    }
}
