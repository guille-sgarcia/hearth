using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Num = System.Numerics;

namespace Hearth.People;

/// <summary>
/// The cover of one bed, laid over whoever sleeps in it. The bed's own duvet is found in the bed as it is drawn
/// (<see cref="Of"/>: the surface that most of the middle of the bed is topped by); while someone lies there it is put
/// aside, they lie on the sheet under it, and this one of the same size, height and hang is shaped over the body
/// (<see cref="Lay"/>): over it a duvet's thickness off, sloping down to the bed beside it, its top edge turned back below
/// the shoulders. Points in the world; no engine calls.
/// </summary>
public sealed class Duvet
{
    /// <summary>The bed without its duvet: what is lain on.</summary>
    public readonly BedShape Bed;
    /// <summary>The surfaces to put aside: the duvet first, then what lies on it (a cushion).</summary>
    public readonly int[] Aside;
    /// <summary>Of the surfaces that stay, the triangles that are the duvet's own edges and go with it.</summary>
    public List<(int Surface, int[] Triangles)> Strips { get; private init; } = new();
    /// <summary>The duvet as drawn: its height and the bed's under it, its lower edge, its sides (across the bed from the sleeper's line) and its length.</summary>
    public readonly float Top, Low, Left, Right, Long;
    /// <summary>Where it starts as drawn, from the headboard.</summary>
    public readonly float Start;

    /// <summary>Across and along the cover.</summary>
    public const int Across = 33, Along = 41;
    /// <summary>The rounded rim: three rings round the top, and a hem's width of the underside.</summary>
    const int Rim = 4;
    /// <summary>How far over the body the cover's upper face is; how much thicker it is at the turned-back edge.</summary>
    const float Over = 0.042f, Fold = 0.012f;
    /// <summary>The steepest the cover comes down beside a body.</summary>
    const float Slope = 1.15f;
    /// <summary>The fastest it falls, and is lifted while it is drawn over someone (m/s).</summary>
    const float Falling = 3, Rising = 4;
    /// <summary>How far whoever makes the bed has it off the bed.</summary>
    readonly float[] _lift = new float[Across * Along];
    readonly float[] _last = new float[Across * Along];
    float _x0, _z0, _dx, _dz, _lastX, _lastZ, _lastDx, _lastDz;
    /// <summary>No higher than this over the sheet, whatever is under it (someone still getting in).</summary>
    const float Most = 0.62f;

    const float Cell = 0.03f;
    readonly float[] _under;
    readonly int _w, _l;
    readonly Vector2 _way, _side;

    public readonly Vector3[] At, Normal;
    public readonly int[] Index;
    readonly float[] _h = new float[Across * Along], _b = new float[Across * Along], _t = new float[Across * Along];
    /// <summary>Where the cover's top edge is, from the headboard (metres), as last laid; and where it ends.</summary>
    public float Edge { get; private set; }
    public float Foot { get; private set; }

    /// <summary>Find the duvet among a bed's surfaces (world, three points a triangle). Null when it has none that can be told from the rest.</summary>
    public static Duvet? Of(IReadOnlyList<IReadOnlyList<Vector3>> surfaces, float turn)
    {
        var all = new List<Vector3>();
        foreach (var s in surfaces) all.AddRange(s);
        if (BedShape.Of(all, turn) is not { } whole) return null;
        var way = new Vector2(MathF.Sin(whole.Yaw), MathF.Cos(whole.Yaw)); var side = new Vector2(way.Y, -way.X);
        Vector3 In(Vector3 p) { var q = new Vector2(p.X, p.Z) - whole.Head; return new Vector3(q.Dot(side), p.Y, q.Dot(way)); }
        var lo = new Vector3[surfaces.Count]; var hi = new Vector3[surfaces.Count];
        float left = 9, right = -9;
        for (int s = 0; s < surfaces.Count; s++)
        {
            lo[s] = Vector3.One * 99; hi[s] = -lo[s];
            foreach (var p in surfaces[s]) { var q = In(p); lo[s] = lo[s].Min(q); hi[s] = hi[s].Max(q); }
            if (surfaces[s].Count > 0) { left = MathF.Min(left, lo[s].X); right = MathF.Max(right, hi[s].X); }
        }
        // Who tops the middle of the bed?
        const int n = 24;
        float x0 = left + (right - left) * 0.2f, x1 = right - (right - left) * 0.2f, z0 = whole.Length * 0.4f, z1 = whole.Length * 0.75f;
        var high = new float[n * n]; var owner = new int[n * n];
        Array.Fill(high, -99); Array.Fill(owner, -1);
        for (int s = 0; s < surfaces.Count; s++)
            Raster(surfaces[s], In, x0, z0, (x1 - x0) / n, (z1 - z0) / n, n, n, (i, y) => { if (y > high[i]) { high[i] = y; owner[i] = s; } });
        int most = 0, duvet = -1;
        for (int s = 0; s < surfaces.Count; s++) { int c = 0; foreach (int o in owner) if (o == s) c++; if (c > most) (most, duvet) = (c, s); }
        if (duvet < 0 || most < n * n / 2) return null;
        var tops = new List<float>();
        for (int i = 0; i < owner.Length; i++) if (owner[i] == duvet) tops.Add(high[i]);
        tops.Sort();
        float top = tops[tops.Count / 2];
        // (A mattress, or a bed all of one piece, is no cover to lift.)
        if (lo[duvet].Y < top - 0.25f) return null;
        List<Vector3> Rest(List<int> aside) { var rest = new List<Vector3>(); for (int s = 0; s < surfaces.Count; s++) if (!aside.Contains(s)) rest.AddRange(surfaces[s]); return rest; }
        var put = new List<int> { duvet };
        if (BedShape.Of(Rest(put), turn) is not { } bare || top - bare.Top is < 0.01f or > 0.25f) return null;
        for (int s = 0; s < surfaces.Count; s++)
            if (s != duvet && surfaces[s].Count > 0 && lo[s].Y > bare.Top + (top - bare.Top) * 0.4f && lo[s].Z > lo[duvet].Z - 0.02f && hi[s].Z < hi[duvet].Z && lo[s].X > lo[duvet].X && hi[s].X < hi[duvet].X) put.Add(s);
        // (Edges of the duvet painted as something else, in one surface with the bed's frame, go with it too.)
        var box = (Lo: lo[duvet] - Vector3.One * 0.003f, Hi: hi[duvet] + Vector3.One * 0.003f);
        var strips = new List<(int, int[])>();
        var left_ = new List<Vector3>();
        for (int s = 0; s < surfaces.Count; s++)
        {
            if (put.Contains(s)) continue;
            var gone = Within(surfaces[s], In, box.Lo, box.Hi);
            if (gone.Length > 0) strips.Add((s, gone));
            for (int t = 0; t * 3 + 2 < surfaces[s].Count; t++)
                if (Array.BinarySearch(gone, t) < 0) for (int k = 0; k < 3; k++) left_.Add(surfaces[s][t * 3 + k]);
        }
        if (BedShape.Of(left_, turn) is not { } bed) return null;
        return new Duvet(bed, put.ToArray(), surfaces[duvet], left_, top) { Strips = strips };
    }

    /// <summary>The triangles (in order) of the loose pieces of a surface that lie wholly in a box.</summary>
    static int[] Within(IReadOnlyList<Vector3> faces, Func<Vector3, Vector3> place, Vector3 lo, Vector3 hi)
    {
        var ids = new Dictionary<(int, int, int), int>();
        var root = new List<int>(); var inside = new List<bool>();
        int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        var at = new int[faces.Count];
        for (int i = 0; i < faces.Count; i++)
        {
            var p = place(faces[i]);
            var key = ((int)MathF.Round(p.X * 5000), (int)MathF.Round(p.Y * 5000), (int)MathF.Round(p.Z * 5000));
            if (!ids.TryGetValue(key, out int id))
            {
                ids[key] = id = root.Count; root.Add(id);
                inside.Add(p.X >= lo.X && p.Y >= lo.Y && p.Z >= lo.Z && p.X <= hi.X && p.Y <= hi.Y && p.Z <= hi.Z);
            }
            at[i] = id;
        }
        for (int i = 0; i + 2 < at.Length; i += 3) { root[Root(at[i + 1])] = Root(at[i]); root[Root(at[i + 2])] = Root(at[i]); }
        for (int i = 0; i < inside.Count; i++) if (!inside[i]) inside[Root(i)] = false;
        var found = new List<int>();
        for (int t = 0; t * 3 + 2 < at.Length; t++) if (inside[Root(at[t * 3])]) found.Add(t);
        return found.ToArray();
    }

    Duvet(BedShape bed, int[] aside, IReadOnlyList<Vector3> own, IReadOnlyList<Vector3> rest, float top)
    {
        Bed = bed; Aside = aside; Top = top;
        _way = new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw)); _side = new Vector2(_way.Y, -_way.X);
        float low = 99, left = 99, right = -99, near = 99, far = -99;
        foreach (var p in own) { var q = In(p); low = MathF.Min(low, q.Y); left = MathF.Min(left, q.X); right = MathF.Max(right, q.X); near = MathF.Min(near, q.Z); far = MathF.Max(far, q.Z); }
        Low = low; Left = left; Right = right; Long = far - near; Start = near;
        _w = (int)MathF.Ceiling((right - left) / Cell); _l = (int)MathF.Ceiling(bed.Length / Cell);
        _under = new float[_w * _l];
        Array.Fill(_under, bed.Top);
        Raster(rest, In, left, 0, Cell, Cell, _w, _l, (i, y) => { if (y > _under[i]) _under[i] = y; });
        // (What is broad or long lifts the cover, a throw or a sheet turned down; a post it goes by.)
        var broad = new float[_under.Length];
        for (int z = 0; z < _l; z++)
            for (int x = 0; x < _w; x++)
            {
                float across = 99, along = 99;
                for (int d = -2; d <= 2; d++)
                {
                    if ((uint)(x + d) < _w) across = MathF.Min(across, _under[z * _w + x + d]);
                    if ((uint)(z + d) < _l) along = MathF.Min(along, _under[(z + d) * _w + x]);
                }
                broad[z * _w + x] = MathF.Max(across, along);
            }
        Array.Copy(broad, _under, broad.Length);
        int top1 = Across * Along, around = 2 * (Across + Along) - 4;
        At = new Vector3[top1 + around * Rim]; Normal = new Vector3[At.Length];
        Index = Triangles(top1, around);
    }

    /// <summary>A point of the world in the bed's own frame: across from the sleeper's line, the height, along from the headboard.</summary>
    public Vector3 In(Vector3 p) { var q = new Vector2(p.X, p.Z) - Bed.Head; return new Vector3(q.Dot(_side), p.Y, q.Dot(_way)); }
    /// <summary>And back: a point of the bed's frame in the world.</summary>
    public Vector3 Out(float x, float y, float z) { var q = Bed.Head + _side * x + _way * z; return new Vector3(q.X, y, q.Y); }

    static void Raster(IReadOnlyList<Vector3> faces, Func<Vector3, Vector3> into, float x0, float z0, float dx, float dz, int w, int l, Action<int, float> put)
    {
        for (int t = 0; t + 2 < faces.Count; t += 3)
        {
            Vector3 a = into(faces[t]), b = into(faces[t + 1]), c = into(faces[t + 2]);
            float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            if (MathF.Abs(area) < 1e-9f) continue;
            int xa = Math.Max(0, (int)((MathF.Min(a.X, MathF.Min(b.X, c.X)) - x0) / dx - 0.5f)), xb = Math.Min(w - 1, (int)((MathF.Max(a.X, MathF.Max(b.X, c.X)) - x0) / dx));
            int za = Math.Max(0, (int)((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - z0) / dz - 0.5f)), zb = Math.Min(l - 1, (int)((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - z0) / dz));
            for (int z = za; z <= zb; z++)
                for (int x = xa; x <= xb; x++)
                {
                    float px = x0 + (x + 0.5f) * dx, pz = z0 + (z + 0.5f) * dz;
                    float u = ((px - a.X) * (c.Z - a.Z) - (c.X - a.X) * (pz - a.Z)) / area, v = ((b.X - a.X) * (pz - a.Z) - (px - a.X) * (b.Z - a.Z)) / area;
                    if (u < 0 || v < 0 || u + v > 1) continue;
                    put(z * w + x, a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y));
                }
        }
    }

    /// <summary>The bed under the cover at a place.</summary>
    float Under(float x, float z)
    {
        int i = Math.Clamp((int)((x - Left) / Cell), 0, _w - 1), k = Math.Clamp((int)(z / Cell), 0, _l - 1);
        // (The highest near by: the cover's own points are as far apart.)
        float h = 0;
        for (int b = Math.Max(0, k - 1); b <= Math.Min(_l - 1, k + 1); b++) for (int a = Math.Max(0, i - 1); a <= Math.Min(_w - 1, i + 1); a++) h = MathF.Max(h, _under[b * _w + a]);
        return MathF.Min(h, Bed.Top + 0.2f);
    }

    /// <summary>
    /// Shape the cover over a body. <paramref name="shoulders"/>: how far from the headboard the shoulders are;
    /// <paramref name="up"/>: 0 turned down to the foot of the bed, 1 drawn up.
    /// </summary>
    public void Lay(ReadOnlySpan<Capsule> body, float shoulders, float up, float moving = 0, float dt = 0, Airing? air = null)
    {
        (_lastX, _lastZ, _lastDx, _lastDz) = (_x0, _z0, _dx, _dz);
        float end = Bed.Length - 0.02f;
        float edge = MathF.Min(shoulders + 0.085f, end - 0.6f);
        float toes = 0;
        foreach (ref readonly var c in body) toes = MathF.Max(toes, In(new Vector3(c.B.X, c.B.Y, c.B.Z)).Z + c.Rb);
        float foot = Math.Clamp(MathF.Max(edge + Long, toes + 0.08f), edge + 0.6f, end);
        // (Turned down it lies in folds over the last of the bed.)
        float down = 1 - up;
        edge += (foot - 0.42f - edge) * down;
        Edge = edge; Foot = foot;
        const float inset = 0.03f;
        // (Drawn over to whoever lies near a side of the bed.)
        float reach0 = 0, reach1 = 0;
        foreach (ref readonly var c in body)
        {
            var a = In(new Vector3(c.A.X, c.A.Y, c.A.Z)); var b = In(new Vector3(c.B.X, c.B.Y, c.B.Z));
            reach1 = MathF.Max(reach1, MathF.Max(a.X + c.Ra, b.X + c.Rb)); reach0 = MathF.Min(reach0, MathF.Min(a.X - c.Ra, b.X - c.Rb));
        }
        float over = Math.Clamp(reach1 + 0.05f - Right, 0, 0.14f) - Math.Clamp(Left - reach0 + 0.05f, 0, 0.14f);
        float x0 = Left + over + inset, z0 = edge + inset * 0.6f, dx = (Right - Left - 2 * inset) / (Across - 1), dz = (foot - inset - z0) / (Along - 1);
        (_x0, _z0, _dx, _dz) = (x0, z0, dx, dz);

        Array.Fill(_b, -99f);
        float wide = 0.8f * MathF.Max(dx, dz);
        // (While it is drawn up or down, its edge is held clear of what it is about to go over or has just come off.)
        float held = Math.Clamp(3 * MathF.Max(moving, MathF.Min(up, down)), 0, 1);
        foreach (ref readonly var c in body)
        {
            var a = In(new Vector3(c.A.X, c.A.Y, c.A.Z)); var b = In(new Vector3(c.B.X, c.B.Y, c.B.Z));
            int beads = Math.Clamp((int)(a.DistanceTo(b) / 0.02f), 1, 16);
            for (int s = 0; s <= beads; s++)
            {
                float t = s / (float)beads, r = c.Ra + (c.Rb - c.Ra) * t + Over * 0.35f;
                var p = a.Lerp(b, t);
                if (held > 0 && p.Z < z0)
                    for (int x = 0; x < Across; x++)
                    {
                        float ex = x0 + x * dx - p.X, off = MathF.Sqrt(ex * ex + (z0 - p.Z) * (z0 - p.Z));
                        _b[x] = MathF.Max(_b[x], p.Y + r + Over * 0.65f - off * Slope * 0.8f - 0.5f * (1 - held));
                    }
                // (Wide enough to be met by the cover's points, at its own height.)
                if (r < wide) { p.Y += r - wide; r = wide; }
                int xa = Math.Max(0, (int)MathF.Ceiling((p.X - r - x0) / dx)), xb = Math.Min(Across - 1, (int)MathF.Floor((p.X + r - x0) / dx));
                int za = Math.Max(0, (int)MathF.Ceiling((p.Z - r - z0) / dz)), zb = Math.Min(Along - 1, (int)MathF.Floor((p.Z + r - z0) / dz));
                for (int z = za; z <= zb; z++)
                    for (int x = xa; x <= xb; x++)
                    {
                        float ex = x0 + x * dx - p.X, ez = z0 + z * dz - p.Z, h = r * r - ex * ex - ez * ez;
                        if (h > 0) _b[z * Across + x] = MathF.Max(_b[z * Across + x], p.Y + MathF.Sqrt(h) + Over * 0.65f);
                    }
            }
        }
        for (int z = 0; z < Along; z++)
            for (int x = 0; x < Across; x++)
            {
                int i = z * Across + x;
                float px = x0 + x * dx, pz = z0 + z * dz;
                // Flat, it lies as the bed's own does (or over what stands higher there: a throw at the foot).
                float flat = MathF.Max(Top, Under(px, pz) + Over * 0.6f);
                // (Its fill is thickest away from the seams, and it sinks a little toward its sides.)
                float rim = MathF.Min(MathF.Min(x, Across - 1 - x) * dx, MathF.Min(z, Along - 1 - z) * dz + 0.03f);
                flat -= 0.014f * MathF.Exp(-rim / 0.05f);
                if (air != null) flat += _lift[i] = air.At(px, pz);
                if (down > 0) flat += down * (0.05f + 0.022f * MathF.Sin(z * 1.1f + MathF.Sin(x * 0.3f)));
                _b[i] = MathF.Max(flat, MathF.Min(_b[i], Bed.Top + Most));
            }
        // Down beside the body as steeply as a duvet goes and no more, then soft: never into what is under it.
        Array.Copy(_b, _h, _h.Length);
        float gx = dx * Slope, gz = dz * Slope, gd = MathF.Sqrt(dx * dx + dz * dz) * Slope;
        for (int round = 0; round < 2; round++)
        {
            for (int z = 0; z < Along; z++) for (int x = 0; x < Across; x++) Fall(x, z, -1);
            for (int z = Along - 1; z >= 0; z--) for (int x = Across - 1; x >= 0; x--) Fall(x, z, 1);
        }
        void Fall(int x, int z, int d)
        {
            int i = z * Across + x;
            float h = _h[i];
            bool left = (uint)(x + d) < Across, back = (uint)(z + d) < Along;
            if (left) h = MathF.Max(h, _h[i + d] - gx);
            if (back)
            {
                h = MathF.Max(h, _h[i + d * Across] - gz);
                if (left) h = MathF.Max(h, _h[i + d * Across + d] - gd);
                if ((uint)(x - d) < Across) h = MathF.Max(h, _h[i + d * Across - d] - gd);
            }
            _h[i] = h;
        }
        for (int round = 0; round < 6; round++)
        {
            for (int z = 0; z < Along; z++)
                for (int x = 0; x < Across; x++)
                {
                    int i = z * Across + x;
                    float l = _h[x > 0 ? i - 1 : i], r = _h[x < Across - 1 ? i + 1 : i], b = _h[z > 0 ? i - Across : i], f = _h[z < Along - 1 ? i + Across : i];
                    _t[i] = MathF.Max(_b[i], _h[i] * 0.4f + (l + r + b + f) * 0.15f);
                }
            Array.Copy(_t, _h, _h.Length);
        }
        // It falls no faster than cloth does where a knee is drawn from under it.
        if (dt > 0 && _lastDz > 0)
            for (int z = 0; z < Along; z++)
                for (int x = 0; x < Across; x++)
                {
                    float u = Math.Clamp((x0 + x * dx - _lastX) / _lastDx, 0, Across - 1.001f), v = Math.Clamp((z0 + z * dz - _lastZ) / _lastDz, 0, Along - 1.001f);
                    int a = (int)v * Across + (int)u;
                    float fu = u - (int)u, fv = v - (int)v;
                    float was = (_last[a] * (1 - fu) + _last[a + 1] * fu) * (1 - fv) + (_last[a + Across] * (1 - fu) + _last[a + Across + 1] * fu) * fv;
                    int i = z * Across + x;
                    _h[i] = Math.Clamp(_h[i], was - Falling * dt, held > 0 ? was + Rising * dt : float.MaxValue);
                }
        Array.Copy(_h, _last, _last.Length);
        // Creases where it is drawn down from the body, along the fall; and the edge turned back double.
        for (int z = 0; z < Along; z++)
            for (int x = 0; x < Across; x++)
            {
                int i = z * Across + x;
                float px = x0 + x * dx, pz = z0 + z * dz;
                float hang = Math.Clamp((_h[i] - _b[i]) / 0.05f, 0, 1);
                float crease = MathF.Sin(pz * 38 + 2.4f * MathF.Sin(px * 7 + pz * 5) + px * 9) * MathF.Sin(pz * 13 + px * 4 + 1);
                _t[i] = _h[i] + hang * 0.007f * crease + 0.0025f * MathF.Sin(px * 21 + pz * 8) * MathF.Sin(pz * 17 - px * 6)
                    + Fold * Math.Clamp((0.13f - (pz - edge)) / 0.012f, 0, 1);
            }
        for (int z = 0; z < Along; z++)
            for (int x = 0; x < Across; x++)
            {
                int i = z * Across + x;
                At[i] = Out(x0 + x * dx, _t[i], z0 + z * dz);
                float sx = (_t[x < Across - 1 ? i + 1 : i] - _t[x > 0 ? i - 1 : i]) / (dx * (x is 0 or Across - 1 ? 1 : 2));
                float sz = (_t[z < Along - 1 ? i + Across : i] - _t[z > 0 ? i - Across : i]) / (dz * (z is 0 or Along - 1 ? 1 : 2));
                Normal[i] = Turn(new Vector3(-sx, 1, -sz).Normalized());
            }
        // The rim: round and over the edge, down to where the bed's own hangs to (over a body, a duvet's thickness), and back under.
        int around = 2 * (Across + Along) - 4, at = Across * Along;
        for (int k = 0; k < around; k++)
        {
            var (x, z, ox, oz) = Round(k);
            int i = z * Across + x;
            float px = x0 + x * dx, pz = z0 + z * dz, h = _t[i];
            bool head = oz < 0;
            float thick = MathF.Min(Top - Low, 0.075f) + (head ? Fold : 0), low = head ? MathF.Max(h - thick, Low) : air != null ? Low + MathF.Max(0, _lift[i] - 0.03f) : Low;
            var o = new Vector3(ox, 0, oz).Normalized();
            float lip = head ? inset * 0.6f : inset;
            Put(at + k, px + ox * lip * 0.72f, h - MathF.Min(0.012f, (h - low) * 0.2f), pz + oz * lip * 0.72f, (o + new Vector3(0, 0.9f, 0)).Normalized());
            Put(at + around + k, px + ox * lip, (h + low) / 2, pz + oz * lip, o);
            Put(at + around * 2 + k, px + ox * lip * 0.72f, low + 0.004f, pz + oz * lip * 0.72f, (o - new Vector3(0, 0.9f, 0)).Normalized());
            float inX = Math.Clamp(px, x0 + 0.1f, x0 + (Across - 1) * dx - 0.1f), inZ = Math.Clamp(pz, z0 + 0.1f, z0 + (Along - 1) * dz - 0.1f);
            int xi = Math.Clamp((int)MathF.Round((inX - x0) / dx), 0, Across - 1), zi = Math.Clamp((int)MathF.Round((inZ - z0) / dz), 0, Along - 1);
            Put(at + around * 3 + k, inX, MathF.Max(Bed.Top, _t[zi * Across + xi] - thick), inZ, new Vector3(0, -1, 0));
        }
        void Put(int v, float x, float y, float z, Vector3 n) { At[v] = Out(x, y, z); Normal[v] = Turn(n); }
    }

    Vector3 Turn(Vector3 n) { var q = _side * n.X + _way * n.Z; return new Vector3(q.X, n.Y, q.Y); }

    /// <summary>The cover's upper face at a place of the bed's frame (NaN: not under it).</summary>
    public float Height(float x, float z)
    {
        var a = In(At[0]); var b = In(At[Across * Along - 1]);
        float u = (x - a.X) / (b.X - a.X) * (Across - 1), v = (z - a.Z) / (b.Z - a.Z) * (Along - 1);
        if (!(u >= 0 && v >= 0 && u <= Across - 1 && v <= Along - 1)) return float.NaN;
        int i = Math.Min(Across - 2, (int)u), k = Math.Min(Along - 2, (int)v);
        u -= i; v -= k;
        float H(int p, int q) => At[(k + q) * Across + i + p].Y;
        return (H(0, 0) * (1 - u) + H(1, 0) * u) * (1 - v) + (H(0, 1) * (1 - u) + H(1, 1) * u) * v;
    }

    /// <summary>The border of the grid in order, with which way is out.</summary>
    static (int X, int Z, float Ox, float Oz) Round(int k)
    {
        const float d = 0.7071f;
        const int w = Across - 1, l = Along - 1;
        if (k < w) return (k, 0, k == 0 ? -d : 0, k == 0 ? -d : -1);
        k -= w;
        if (k < l) return (w, k, k == 0 ? d : 1, k == 0 ? -d : 0);
        k -= l;
        if (k < w) return (w - k, l, k == 0 ? d : 0, k == 0 ? d : 1);
        k -= w;
        return (0, l - k, k == 0 ? -d : -1, k == 0 ? d : 0);
    }

    static int[] Triangles(int top, int around)
    {
        var index = new List<int>();
        for (int z = 0; z + 1 < Along; z++)
            for (int x = 0; x + 1 < Across; x++)
            {
                int a = z * Across + x, b = a + 1, c = a + Across, d = c + 1;
                index.AddRange(new[] { a, b, d, a, d, c });
            }
        for (int ring = 0; ring < Rim; ring++)
            for (int k = 0; k < around; k++)
            {
                int n = (k + 1) % around;
                int Of(int r, int q) { if (r > 0) return top + (r - 1) * around + q; var (x, z, _, _) = Round(q); return z * Across + x; }
                int a = Of(ring, k), b = Of(ring, n), c = Of(ring + 1, k), d = Of(ring + 1, n);
                index.AddRange(new[] { a, c, d, a, d, b });
            }
        return index.ToArray();
    }
}

/// <summary>One sleeper's cover in motion: drawn up over them once they lie, turned down as they rise.</summary>
public sealed class Covers
{
    /// <summary>Seconds after lying down begins that it starts up, and how long it takes; how long to turn it down.</summary>
    const float Wait = 0.45f, Draw = 1.1f, Rise = 0.3f;
    readonly BodyShell _shell;
    readonly Capsule[] _body, _was;
    readonly Transform3D[] _bones = new Transform3D[Bone.Count];
    float _t, _since, _shoulders;
    int _n;
    bool _down;
    Duvet? _on;

    public Covers(ShapedPerson person)
    {
        _shell = BodyShell.ForCover(person);
        _body = new Capsule[_shell.Count + SkirtCloth.Columns * 6]; _was = new Capsule[_body.Length];
    }

    /// <summary>Start again: turned down (or, with <paramref name="settled"/>, already over someone found asleep).</summary>
    public void Restart(bool settled) { _t = settled ? Wait + Draw : 0; _on = null; _down = false; }

    /// <summary>The sleeper is getting up: it goes down again, faster than it came.</summary>
    public void TurnDown() { if (!_down) _since = 0; _down = true; }

    /// <summary>
    /// Another <paramref name="dt"/> seconds of someone lying in <paramref name="duvet"/>'s bed. True when the cover changed: a
    /// sleeper at rest lies under it as it is, breath and all.
    /// </summary>
    public bool Lay(Duvet duvet, Puppet puppet, float dt, SkirtCloth? skirt = null)
    {
        // (Getting up they first sit up out of it, and then it is turned down.)
        if (_down) { _since += dt; if (_since > Rise) _t = MathF.Max(Wait, MathF.Min(_t, Wait + Draw) - dt * Draw / 0.6f); }
        else _t += dt;
        var frames = puppet.Posing.Frames(); var world = puppet.Skeleton;
        for (int b = 0; b < _bones.Length; b++) _bones[b] = world * frames[b];
        _shell.Pose(_body, _bones, puppet.Plan.Marks.Scale);
        // (A skirt gathers in the lap: its cloth lifts the cover too.)
        int n = _shell.Count;
        if (skirt is not null) foreach (var p in skirt.Solver.Out) _body[n++] = new Capsule(p, p, 0.012f, 0.012f);
        if (n != _n) _on = null;
        _n = n;
        bool rest = _on == duvet && !_down && _t > Wait + Draw + 0.1f;
        for (int i = 0; rest && i < _n; i++) rest = Num.Vector3.DistanceSquared(_body[i].A, _was[i].A) < 25e-6f && Num.Vector3.DistanceSquared(_body[i].B, _was[i].B) < 25e-6f;
        if (rest) return false;
        bool same = _on == duvet;
        _on = duvet;
        Array.Copy(_body, _was, _n);
        float up = Math.Clamp((_t - Wait) / Draw, 0, 1);
        up = up * up * (3 - 2 * up);
        float shoulders = (duvet.In(_bones[Bone.ArmL].Origin).Z + duvet.In(_bones[Bone.ArmR].Origin).Z) / 2;
        // Sitting up they come out from under it: it stays over the lap, and is not held up by the back and the arms.
        float upright = Math.Clamp((_bones[Bone.Chest].Basis.Y.Normalized().Y - 0.08f) / 0.7f, 0, 1);
        if (upright > 0)
        {
            upright = upright * upright * (3 - 2 * upright);
            shoulders += (MathF.Max(shoulders, duvet.In(_bones[Bone.Hips].Origin).Z + 0.1f) - shoulders) * upright;
            float most = duvet.Bed.Top + 0.85f - 0.8f * upright;
            for (int i = 0; i < _shell.Count; i++)
                if (_shell.BoneOf(i) is not (Bone.Hips or Bone.LegL or Bone.LegR or Bone.ShinL or Bone.ShinR or Bone.FootL or Bone.FootR))
                {
                    ref var c = ref _body[i];
                    c.A.Y = MathF.Min(c.A.Y, most - c.Ra); c.B.Y = MathF.Min(c.B.Y, most - c.Rb);
                }
        }
        // (It is not whisked off them.)
        if (same && dt > 0) shoulders = Math.Clamp(shoulders, _shoulders - 3 * dt, _shoulders + 3 * dt);
        _shoulders = shoulders;
        duvet.Lay(_body.AsSpan(0, _n), shoulders, up, MathF.Min(upright, 1 - upright), same ? dt : 0);
        return true;
    }
}
