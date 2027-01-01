using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.View;

/// <summary>A sketch for two proposals, never merged: Ash House with a true loft, LOFT=a (a full storey) or b (a steeper roof with dormers).</summary>
public static class LoftSketch
{
    const float X0 = 4, X1 = 16, Z0 = 3, Z1 = 13, MID = 8, SLAB = 2.88f, EAVE = 2.61f, EZ = 2.52f;
    static readonly Dictionary<Material, (List<Vector3> P, List<Vector3> N, List<Vector2> U)> _parts = new();
    static Material _m = null!;

    public static void Apply(Node3D city)
    {
        var which = OS.GetEnvironment("LOFT");
        if (which is not ("a" or "b")) return;
        var all = new Dictionary<string, MeshInstance3D>();
        void Walk(Node n) { if (n is MeshInstance3D m && m.Name.ToString().StartsWith("ash-house_")) all[m.Name.ToString()] = m; foreach (var c in n.GetChildren()) Walk(c); }
        Walk(city);
        Material Of(string name) => all[name].Mesh.SurfaceGetMaterial(0);
        Material lap = Of("ash-house_wall_w_3_solid"), trim = Of("ash-house_wall_w_3_trim"), glass = Of("ash-house_wall_w_3_glass"), inside = Of("ash-house_wall_w_3_inside"),
            roof = Of("ash-house_roof"), scales = Of(all.Keys.First((k) => k.StartsWith("ash-house_gable_w") && k != "ash-house_gable_w")), gutter = Of("ash-house_gutter");
        var host = all["ash-house_roof"].GetParent();
        if (which == "a")
        {
            const float D = 2.58f, TOP = 5.28f;
            foreach (var (name, m) in all)
                if (new[] { "roof", "ridge", "eave", "gable", "gutter", "chimney" }.Any((k) => name.StartsWith("ash-house_" + k))) m.Position += new Vector3(0, D, 0);
            // Two windows to a wall, where the walk field and the rooms already have them (ash-upper.ts).
            foreach (var (fixedAt, onX, sign, a0, a1, at) in new[] { (Z0, true, -1, X0, X1, new[] { 2.5f, 9.5f }), (Z1, true, 1, X0, X1, new[] { 2.5f, 9.5f }), (X0, false, -1, Z0, Z1, new[] { 2.5f, 7.5f }), (X1, false, 1, Z0, Z1, new[] { 2.5f, 7.5f }) })
            {
                var holes = at.Select((c) => (a0 + c - .55f, a0 + c + .55f, SLAB + .9f, SLAB + 2f)).ToArray();
                _m = lap; Boards(fixedAt, onX, sign, 2.70f, TOP, (_) => a0, (_) => a1, holes, .15f);
                _m = inside; Liner(fixedAt - sign * .11f, onX, -sign, SLAB, TOP, a0 + .1f, a1 - .1f, holes);
                foreach (var h in holes) Window(fixedAt, onX, sign, h, trim, glass);
                _m = trim; Bar(fixedAt + sign * .1f, onX, a0 - .1f, a1 + .1f, 2.66f, 2.84f, .09f);
            }
            _m = trim;
            foreach (var x in new[] { X0, X1 }) foreach (var z in new[] { Z0, Z1 }) Box(new(x - .14f, 2.7f, z - .14f), new(x + .14f, TOP, z + .14f));
            _m = gutter; Box(new(16.08f, 2.5f, 2.4f), new(16.2f, 5.1f, 2.52f));
            _m = inside; Box(new(X0 + .1f, SLAB - .05f, Z0 + .1f), new(X1 - .1f, SLAB, Z1 - .1f)); Box(new(X0 + .1f, TOP - .02f, Z0 + .1f), new(X1 - .1f, TOP, Z1 - .1f));
        }
        else
        {
            const float K = .608f, RIDGE = EAVE + K * (MID - EZ), OUT0 = 3.52f, OUT1 = 16.48f;
            float Over(float z) => EAVE + K * (MID - EZ - Math.Abs(z - MID));
            float Reach(float y) => MID - EZ - (y - EAVE) / K;
            foreach (var (name, m) in all)
                if (name.StartsWith("ash-house_roof") || name.StartsWith("ash-house_gable") || name.StartsWith("ash-house_eave_e") || name.StartsWith("ash-house_eave_w")) { m.GetParent().RemoveChild(m); m.QueueFree(); }
                else if (name.StartsWith("ash-house_ridge") || name.StartsWith("ash-house_chimney")) m.Position += new Vector3(0, RIDGE - 3.96f, 0);
            _m = roof;
            foreach (var s in new[] { -1, 1 })
            {
                Slab(new(OUT0, EAVE, MID + s * (MID - EZ)), new(OUT1, EAVE, MID + s * (MID - EZ)), new(OUT1, RIDGE, MID), new(OUT0, RIDGE, MID), .09f);
            }
            foreach (var (x, sign) in new[] { (X0, -1), (X1, 1) })
            {
                var hole = new[] { (MID - 1.35f, MID - .25f, SLAB + .9f, SLAB + 2f), (MID + .25f, MID + 1.35f, SLAB + .9f, SLAB + 2f) };
                _m = scales; Boards(x, false, sign, 2.70f, RIDGE - .1f, (y) => MID - Math.Max(0, Reach(y + .1f)), (y) => MID + Math.Max(0, Reach(y + .1f)), hole, .15f, Z0, Z1);
                foreach (var h in hole) Window(x, false, sign, h, trim, glass);
                _m = inside; Bar(x - sign * .3f, false, MID - 1.5f, MID + 1.5f, SLAB + .7f, SLAB + 2.2f, .01f);
                _m = trim; Bar(x + sign * .1f, false, Z0 - .1f, Z1 + .1f, 2.62f, 2.8f, .09f);
                var edge = x + sign * .46f;
                foreach (var s in new[] { -1, 1 })
                    Slab(new(edge - .03f, EAVE - .02f, MID + s * (MID - EZ)), new(edge + .03f, EAVE - .02f, MID + s * (MID - EZ)), new(edge + .03f, RIDGE - .02f, MID), new(edge - .03f, RIDGE - .02f, MID), .2f);
            }
            foreach (var s in new[] { -1, 1 })
                foreach (var (x0, x1) in new[] { (5.2f, 8.4f), (11.0f, 14.2f) })
                {
                    const float FACE = 3.7f, TOP = 5.18f, SLOPE = .12f;
                    var f = MID + s * FACE;
                    float Shed(float d) => TOP + SLOPE * (FACE - d);
                    var meet = (RIDGE - TOP - SLOPE * FACE) / (K - SLOPE);   // how far from the ridge the two roofs meet
                    var c = (x0 + x1) / 2;
                    var holes = new[] { (c - 1.15f, c - .15f, SLAB + .92f, SLAB + 2f), (c + .15f, c + 1.15f, SLAB + .92f, SLAB + 2f) };
                    _m = lap; Boards(f, true, s, Over(f) - .05f, TOP, (_) => x0, (_) => x1, holes, .15f);
                    foreach (var h in holes) Window(f, true, s, h, trim, glass);
                    _m = inside; Bar(f - s * .3f, true, x0 + .1f, x1 - .1f, SLAB + .85f, TOP - .05f, .01f);
                    foreach (var (x, sign) in new[] { (x0, -1), (x1, 1) })
                    {
                        float Near(float y) => Math.Clamp((RIDGE - y) / K, 0, FACE);                          // the big roof, at this height
                        float Far(float y) => y <= TOP ? FACE : Math.Clamp(FACE - (y - TOP) / SLOPE, meet, FACE); // the dormer's own
                        _m = lap;
                        Boards(x, false, sign, Over(f) - .05f, Shed(meet), (y) => s < 0 ? MID - Far(y) : MID + Near(y), (y) => s < 0 ? MID - Near(y) : MID + Far(y), Array.Empty<(float, float, float, float)>(), .15f);
                    }
                    _m = trim;
                    foreach (var x in new[] { x0, x1 }) Box(new(x - .12f, Over(f) - .05f, f - .12f), new(x + .12f, TOP, f + .12f));
                    Bar(f + s * .2f, true, x0 - .22f, x1 + .22f, TOP - .14f, TOP + .0f, .03f);
                    _m = roof;
                    Slab(new(x0 - .25f, Shed(FACE + .28f) + .02f, f + s * .28f), new(x1 + .25f, Shed(FACE + .28f) + .02f, f + s * .28f), new(x1 + .25f, Shed(meet) + .02f, MID + s * meet), new(x0 - .25f, Shed(meet) + .02f, MID + s * meet), .09f);
                }
        }
        var n = 0;
        foreach (var (mat, part) in _parts)
        {
            var arrays = new Godot.Collections.Array(); arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = part.P.ToArray(); arrays[(int)Mesh.ArrayType.Normal] = part.N.ToArray(); arrays[(int)Mesh.ArrayType.TexUV] = part.U.ToArray();
            var mesh = new ArrayMesh(); mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays); mesh.SurfaceSetMaterial(0, mat);
            var node = new MeshInstance3D { Name = "ash-house_sketch" + n++ + (mat == glass ? "_glass" : ""), Mesh = mesh };
            node.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_kind"] = "roof", ["hearth_structure"] = "ash-house" });
            host.AddChild(node);
        }
        GD.Print($"LOFT {which}: {n} meshes, {_parts.Values.Sum((p) => p.P.Count) / 3} triangles");
        _parts.Clear();
    }

    static void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
    {
        if ((b - a).Cross(c - a).LengthSquared() < 1e-10f) return;
        if ((b - a).Cross(c - a).Dot(n) > 0) (b, c) = (c, b);   // Godot's front is clockwise
        if (!_parts.TryGetValue(_m, out var to)) _parts[_m] = to = (new(), new(), new());
        foreach (var p in new[] { a, b, c })
        {
            to.P.Add(p); to.N.Add(n);
            to.U.Add(new Vector2(p.X * .568f, Math.Abs(p.Z - MID) * 1.1f));
        }
    }

    static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n) { Tri(a, b, c, n); Tri(a, c, d, n); }

    static void Box(Vector3 a, Vector3 b)
    {
        Quad(new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, b.Y, a.Z), new(a.X, b.Y, a.Z), Vector3.Forward);
        Quad(new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z), Vector3.Back);
        Quad(new(a.X, a.Y, a.Z), new(a.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(a.X, b.Y, a.Z), Vector3.Left);
        Quad(new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, b.Y, a.Z), Vector3.Right);
        Quad(new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z), Vector3.Up);
        Quad(new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(a.X, a.Y, b.Z), Vector3.Down);
    }

    /// <summary>A sloping sheet with a thickness, hanging below its four corners.</summary>
    static void Slab(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thick)
    {
        var n = (b - a).Cross(d - a).Normalized(); if (n.Y < 0) n = -n;
        var t = new Vector3(0, -thick, 0);
        Quad(a, b, c, d, n); Quad(a + t, b + t, c + t, d + t, -n);
        var mid = (a + c) / 2;
        foreach (var (p, q) in new[] { (a, b), (b, c), (c, d), (d, a) })
        {
            var side = (q - p).Cross(Vector3.Up).Normalized(); if (side.Dot((p + q) / 2 - mid) < 0) side = -side;
            Quad(p, q, q + t, p + t, side);
        }
    }

    static Vector3 On(float at, bool onX, float along, float y) => onX ? new(along, y, at) : new(at, y, along);
    static Vector3 Face(bool onX, int sign) => onX ? new(0, 0, sign) : new(sign, 0, 0);

    static void Bar(float at, bool onX, float a0, float a1, float y0, float y1, float half)
    {
        Vector3 p = On(at - half, onX, a0, y0), q = On(at + half, onX, a1, y1);
        Box(new(Math.Min(p.X, q.X), y0, Math.Min(p.Z, q.Z)), new(Math.Max(p.X, q.X), y1, Math.Max(p.Z, q.Z)));
    }

    static void Boards(float at, bool onX, int sign, float y0, float y1, Func<float, float> lo, Func<float, float> hi, (float A, float B, float Y0, float Y1)[] holes, float course, float min = -99, float max = 99)
    {
        var n = Face(onX, sign);
        for (var row = y0; row < y1 - .001f; row += course)
        {
            var end = Math.Min(y1, row + course);
            var cuts = new List<float> { row, end };
            foreach (var h in holes) foreach (var y in new[] { h.Y0, h.Y1 }) if (y > row + .001f && y < end - .001f) cuts.Add(y);
            cuts.Sort();
            float Out(float y) => at + sign * (.13f - .022f * (y - row) / course);
            for (var i = 0; i + 1 < cuts.Count; i++)
            {
                float b = cuts[i], t = cuts[i + 1], m = (b + t) / 2;
                float lb = Math.Max(min, lo(b)), lt = Math.Max(min, lo(t)), hb = Math.Min(max, hi(b)), ht = Math.Min(max, hi(t));
                var spans = new List<(float, float, float, float)>();
                float fromB = lb, fromT = lt;
                foreach (var h in holes.Where((h) => m > h.Y0 && m < h.Y1).OrderBy((h) => h.A)) { spans.Add((fromB, h.A, fromT, h.A)); fromB = fromT = h.B; }
                spans.Add((fromB, hb, fromT, ht));
                foreach (var (ab, bb, a2, b2) in spans)
                {
                    Quad(On(Out(b), onX, ab, b), On(Out(b), onX, bb, b), On(Out(t), onX, b2, t), On(Out(t), onX, a2, t), n);
                    if (i == 0) Quad(On(at + sign * .108f, onX, ab, b), On(at + sign * .108f, onX, bb, b), On(at + sign * .13f, onX, bb, b), On(at + sign * .13f, onX, ab, b), Vector3.Down);
                }
            }
        }
    }

    static void Liner(float at, bool onX, int sign, float y0, float y1, float a0, float a1, (float A, float B, float Y0, float Y1)[] holes)
    {
        var n = Face(onX, sign);
        void Put(float a, float b, float y, float t) => Quad(On(at, onX, a, y), On(at, onX, b, y), On(at, onX, b, t), On(at, onX, a, t), n);
        Put(a0, a1, y0, holes[0].Y0); Put(a0, a1, holes[0].Y1, y1);
        var from = a0;
        foreach (var h in holes) { Put(from, h.A, h.Y0, h.Y1); from = h.B; }
        Put(from, a1, holes[0].Y0, holes[0].Y1);
    }

    static void Window(float at, bool onX, int sign, (float A, float B, float Y0, float Y1) h, Material trim, Material glass)
    {
        const float W = .1f;
        _m = trim;
        var o = at + sign * .09f;
        Bar(o, onX, h.A - W, h.A, h.Y0 - W, h.Y1 + W, .08f); Bar(o, onX, h.B, h.B + W, h.Y0 - W, h.Y1 + W, .08f);
        Bar(o, onX, h.A, h.B, h.Y1, h.Y1 + W, .08f); Bar(o + sign * .04f, onX, h.A - W - .04f, h.B + W + .04f, h.Y0 - W, h.Y0, .1f);
        var c = (h.A + h.B) / 2; var m = (h.Y0 + h.Y1) / 2;
        Bar(at + sign * .02f, onX, c - .025f, c + .025f, h.Y0, h.Y1, .025f); Bar(at + sign * .02f, onX, h.A, h.B, m - .025f, m + .025f, .025f);
        _m = glass;
        Quad(On(at, onX, h.A, h.Y0), On(at, onX, h.B, h.Y0), On(at, onX, h.B, h.Y1), On(at, onX, h.A, h.Y1), Face(onX, sign));
    }
}
