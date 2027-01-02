using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Hats: a knit beanie with a turned-up cuff, a peaked cap, a wide brim. Each is fitted over the person's own head, with
/// room for hair under it, and stands on a band that is lower at the back than over the forehead. What hair there is
/// under the band is pressed in under the crown (<see cref="Press"/>), and below the band it opens out again.
/// </summary>
public sealed class Hat
{
    const int Around = 64, Up = 20;
    readonly string _style;
    /// <summary>The middle the hat is measured from, body metres.</summary>
    readonly Vector3 _c;
    /// <summary>The inside of the crown: how far out from the middle, by the turn round the head and the angle down from the top.</summary>
    readonly float[,] _in = new float[Around, Up + 1];
    const float Lowest = 2.3f;
    /// <summary>The band: its height at the middle's depth, and how much higher it is a metre further forward.</summary>
    readonly float _band, _tilt;

    public static string StyleOf(Appearance look) => look.Text("hat", "none");
    public static Hat? Of(ShapedPerson person, Dressing d) => StyleOf(person.Look) == "none" || d.BodyField is null ? null : new Hat(person, d.BodyField);

    Hat(ShapedPerson person, Field body)
    {
        _style = StyleOf(person.Look);
        var line = new Hairline(person);
        float eye = (person.EyeL.Y + person.EyeR.Y) / 2;
        _c = new Vector3(0, eye + 0.03f, line.Pivot.Z + line.Cz);
        string hair = person.Look.Hair;
        // (Hair takes room: a thumb's width of it under a full head, next to nothing under a crop.)
        float room = hair switch { "bald" => 0.0025f, "buzz" => 0.004f, "crop" => 0.0065f, _ => 0.009f };
        float fore = eye + (_style == "knit" ? 0.040f : 0.046f), back = eye + (_style == "knit" ? -0.022f : 0.004f), deep = 0.09f;
        if (_style == "police") (fore, back) = (eye + .077f, eye + .048f);
        _tilt = (fore - back) / (2 * deep); _band = (fore + back) / 2;
        for (int i = 0; i < Around; i++)
            for (int j = 0; j <= Up; j++)
            {
                var dir = Dir(i / (float)Around * MathF.Tau, j / (float)Up * Lowest);
                float lo = 0.02f, hi = 0.2f;
                // (From outside in, so the hollow behind an ear is spanned, not followed.)
                for (float r = hi; r > lo; r -= 0.004f) { var p = _c + dir * r; if (body.Sample(p.X, p.Y, p.Z) < 0) { lo = r; hi = r + 0.004f; break; } }
                for (int k = 0; k < 6; k++) { float m = (lo + hi) / 2; var p = _c + dir * m; if (body.Sample(p.X, p.Y, p.Z) < 0) lo = m; else hi = m; }
                _in[i, j] = lo + room;
            }
        // (Smoothed, never inward: cloth spans what stands out.)
        for (int pass = 0; pass < 10; pass++)
        {
            var was = (float[,])_in.Clone();
            for (int i = 0; i < Around; i++)
                for (int j = 0; j <= Up; j++)
                    _in[i, j] = MathF.Max(was[i, j], (was[(i + 1) % Around, j] + was[(i + Around - 1) % Around, j] + was[i, Math.Min(Up, j + 1)] + was[i, Math.Max(0, j - 1)]) / 4);
        }
        float top = 0; for (int i = 0; i < Around; i++) top += _in[i, 0] / Around;
        for (int i = 0; i < Around; i++) _in[i, 0] = top;
    }

    static Vector3 Dir(float around, float down) => new(MathF.Sin(down) * MathF.Sin(around), MathF.Cos(down), MathF.Sin(down) * MathF.Cos(around));

    float Inside(float around, float down)
    {
        float u = (around / MathF.Tau % 1 + 1) % 1 * Around, v = Math.Clamp(down / Lowest, 0, 1) * Up;
        int i = Math.Min(Around - 1, (int)u), j = Math.Min(Up - 1, (int)v); float fu = u - i, fv = v - j; int i1 = (i + 1) % Around;
        return Mathf.Lerp(Mathf.Lerp(_in[i, j], _in[i1, j], fu), Mathf.Lerp(_in[i, j + 1], _in[i1, j + 1], fu), fv);
    }

    /// <summary>How far above the band a point is.</summary>
    float Over(Vector3 p) => p.Y - _band - _tilt * (p.Z - _c.Z);

    /// <summary>Hair (body metres) brought in under the hat: held inside the crown above its band, opening out again below it.</summary>
    public Vector3 Press(Vector3 p)
    {
        if (_style == "police") p.Y = MathF.Min(p.Y, _c.Y + Inside(0, 0) - .009f);
        var way = p - _c; float r = way.Length();
        if (r < 1e-4f) return p;
        float over = Over(p), most = Inside(MathF.Atan2(way.X, way.Z), MathF.Acos(Math.Clamp(way.Y / r, -1, 1))) - 0.001f;
        if (over < 0) most += 0.75f * -over + 6 * over * over;
        if (r <= most) return p;
        // (Kept in the order it lay in, in the last two millimetres.)
        float past = r - most;
        return _c + way * ((most - 0.002f * MathF.Exp(-past / 0.01f)) / r);
    }

    /// <summary>The angle down from the top at which the band is met, <paramref name="lift"/> above it.</summary>
    float BandAt(float around, float lift = 0)
    {
        float lo = 0.3f, hi = Lowest;
        for (int k = 0; k < 20; k++)
        {
            float m = (lo + hi) / 2;
            if (Over(_c + Dir(around, m) * Inside(around, m)) > lift) lo = m; else hi = m;
        }
        return lo;
    }

    sealed class Sheet
    {
        public readonly List<Vector3> P = new(), N = new(); public readonly List<PaintInk> Ink = new(); public readonly List<int> I = new();

        /// <summary>A sheet of <paramref name="rows"/> by <paramref name="cols"/> points, both of its sides seen; closed round when <paramref name="round"/>.</summary>
        public void Add(int rows, int cols, bool round, Func<int, float, Vector3> at, PaintInk ink)
        {
            int start = P.Count, wide = cols + 1;
            for (int r = 0; r < rows; r++) for (int c = 0; c <= cols; c++) { P.Add(at(r, c / (float)cols)); Ink.Add(ink); N.Add(Vector3.Zero); }
            for (int r = 0; r + 1 < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int a = start + r * wide + c, b = a + 1, e = a + wide, f = e + 1;
                    foreach (var (x, y, z) in new[] { (a, b, e), (b, f, e) })
                    {
                        // (Godot's front faces are clockwise.)
                        var n = (P[z] - P[x]).Cross(P[y] - P[x]);
                        if (n.LengthSquared() < 1e-16f) continue;
                        N[x] += n; N[y] += n; N[z] += n; I.AddRange([x, y, z]);
                    }
                }
            if (round) for (int r = 0; r < rows; r++) { int a = start + r * wide, b = a + cols; N[a] = N[b] = N[a] + N[b]; }
            for (int v = start; v < P.Count; v++) N[v] = N[v].LengthSquared() > 0 ? N[v].Normalized() : Vector3.Up;
        }
    }

    static Rgb[] Palette(Appearance look) => StyleOf(look) == "police"
        ? LookPalette.Cloth(look.Text("hatColor", "#15283f"), "#0d1725", "#f9c75c")
        : LookPalette.Cloth(look.Text("hatColor", "#4a5a7a"), look.Text("hatColor", "#4a5a7a"), look.Text("hatAccent", "#f4f1ec"));

    /// <summary>Make the hat a look wears, if it wears one, and give it to the figure.</summary>
    public static void Make(ShapedPerson person, Dressing d)
    {
        if (Of(person, d) is not { } hat) return;
        using var lap = Prof.Lap("hat");
        var look = person.Look;
        var s = new Sheet();
        var main = PaintInk.Slot(LookPalette.TOP); var accent = PaintInk.Slot(LookPalette.ACCENT);
        switch (hat._style)
        {
            case "knit": hat.Knit(s, main, accent); break;
            case "police": hat.Service(s, main, PaintInk.Slot(LookPalette.BOTTOM), accent); break;
            case "cap": hat.Cap(s, main, accent); break;
            default: hat.Brim(s, main, accent); break;
        }
        int n = s.P.Count;
        var (colors, inks) = BodyMesh.Pack(s.Ink.ToArray());
        var bones = new int[n * 4]; var weights = new float[n * 4];
        for (int v = 0; v < n; v++) { bones[v * 4] = Bone.Head; weights[v * 4] = 1; }
        bool wool = hat._style == "knit";
        var verts = s.P.ToArray(); var normals = s.N.ToArray(); var index = s.I.ToArray();
        var cuts = HairFar.Volume(verts, normals, index, hat._c);
        // The cloth, cord and badge are only millimetres apart. Merging them
        // into the same hair voxels breaks the badge into flecks at desk range.
        if (hat._style == "police")
            for (int i = 0; i < cuts.Length - 1; i++) cuts[i] = (cuts[i].Error, index);
        d.Add(new SkinnedPiece("hat", new MeshData { Verts = verts, Normals = normals, Index = index, Bones = bones, Weights = weights, Colors = colors, Inks = inks,
                Lods = cuts, LodSizes = HairFar.Sizes },
            () => Materials.Cloth(wool ? 0.95f : 0.82f, wool ? "knit" : "plain", true, palette: Palette(look)))
        { Recolour = (m, l) => Materials.SetCloth((ShaderMaterial)m, Palette(l)) });
    }

    static float Ease(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The crown from its top down to the band: <paramref name="shape"/> says how far off the head it stands (angle round, share of the way down).</summary>
    void Crown(Sheet s, PaintInk ink, Func<float, float, float> shape, Func<float, float, Vector3>? move = null, int rows = 22, int cols = 96)
    {
        var foot = new float[cols + 1];
        for (int c = 0; c <= cols; c++) foot[c] = BandAt(c / (float)cols * MathF.Tau);
        s.Add(rows + 1, cols, true, (r, u) =>
        {
            float a = u * MathF.Tau, t = Math.Min(1, r / (rows - 1f)), down = t * foot[(int)MathF.Round(u * cols)];
            // (The last row turns in under the edge.)
            float off = r == rows ? 0.0002f : shape(a, t);
            var p = _c + Dir(a, down) * (Inside(a, down) + off);
            if (r == rows) p.Y += 0.004f;
            return move is null ? p : p + move(a, t);
        }, ink);
    }

    void Knit(Sheet s, PaintInk main, PaintInk accent)
    {
        // Ribbed wool, a little loose at the crown, drawn together at its top.
        float Rib(float a, float t) => 0.0009f * MathF.Cos(a * 40) * Ease(0.06f, 0.3f, t);
        Crown(s, main, (a, t) => 0.0035f + 0.005f * (1 - Ease(0.1f, 0.8f, t)) + Rib(a, t) + 0.0012f * MathF.Sin(a * 3 + t * 5) * (1 - t), (a, t) => new Vector3(0, 0.006f, -0.008f) * (1 - Ease(0, 0.6f, t)), 26, 200);
        // The cuff: folded up over it, thick, its two edges rounded.
        const int rows = 9, cols = 200; const float high = 0.042f;
        var foot = new float[cols + 1]; var head = new float[cols + 1];
        for (int c = 0; c <= cols; c++) { float a = c / (float)cols * MathF.Tau; foot[c] = BandAt(a, -0.002f); head[c] = BandAt(a, high); }
        s.Add(rows, cols, true, (r, u) =>
        {
            int c = (int)MathF.Round(u * cols); float a = u * MathF.Tau, t = r / (rows - 1f), down = Mathf.Lerp(head[c], foot[c], t);
            float round = MathF.Sqrt(MathF.Max(0, 1 - MathF.Pow(MathF.Abs(2 * t - 1), 6)));
            return _c + Dir(a, down) * (Inside(a, down) + 0.0025f + round * (0.0062f + 0.0011f * MathF.Cos(a * 40)));
        }, accent);
    }

    void Service(Sheet s, PaintInk main, PaintInk leather, PaintInk brass)
    {
        // Trace the pressed hair at the band. Flare the sides into a flat
        // oval crown, a little higher over the badge than at the back.
        Vector3 Band(float a)
        {
            var down = BandAt(a);
            return _c + Dir(a, down) * (Inside(a, down) + .005f);
        }
        float top = _c.Y + Inside(0, 0) - .007f;
        Vector3 Edge(float a)
        {
            var p = Band(a);
            float rise = .012f * Ease(-.4f, 1, MathF.Cos(a));
            return new(p.X * 1.14f, MathF.Max(top + rise, p.Y + .045f), _c.Z + (p.Z - _c.Z) * 1.15f);
        }
        s.Add(7, 64, true, (r, u) =>
        {
            var edge = Edge(u * MathF.Tau);
            return r switch
            {
                0 => new(0, top + .003f, _c.Z),
                1 => edge.Lerp(new(0, top, _c.Z), .12f) + Vector3.Up * .002f,
                2 => edge + Vector3.Down * .003f,
                3 => edge + Vector3.Down * .009f,
                4 => edge.Lerp(Band(u * MathF.Tau), .24f) + Vector3.Down * .004f,
                5 => Band(u * MathF.Tau) + Vector3.Up * .024f,
                _ => Band(u * MathF.Tau)
            };
        }, main);
        s.Add(3, 64, true, (r, u) =>
        {
            var p = Band(u * MathF.Tau);
            return p + new Vector3(p.X, 0, p.Z - _c.Z).Normalized() * .002f + Vector3.Up * (.022f - r * .011f);
        }, leather);
        s.Add(5, 32, false, (r, u) =>
        {
            float side = 2 * u - 1, run = .048f * MathF.Sqrt(1 - side * side) * r / 4;
            return Band(side * .97f) + new Vector3(0, .003f - run * .14f, run);
        }, leather);
        // Shield and narrow gold cord share the existing cloth palette.
        s.Add(2, 32, false, (r, u) => Band((2 * u - 1) * 1.2f) + new Vector3(0, .010f - r * .003f, .006f), brass);
        s.Add(4, 8, false, (r, u) =>
        {
            var p = Band(0);
            float x = (2 * u - 1) * (r == 3 ? .002f : .014f);
            return p + new Vector3(x, .040f - r * .010f, .017f - .2f * MathF.Abs(x) - .003f * r);
        }, brass);
    }

    void Cap(Sheet s, PaintInk main, PaintInk accent)
    {
        // Six panels: a shallow gully where two meet, the front pair standing up straighter.
        Crown(s, main, (a, t) =>
        {
            float seam = MathF.Abs(MathF.Sin(a * 3)), gully = MathF.Exp(-seam * seam / 0.006f) * 0.0011f * Ease(0.03f, 0.2f, t);
            return 0.003f + 0.004f * MathF.Max(0, MathF.Cos(a)) * MathF.Sin(t * MathF.PI) + 0.003f * (1 - t) - gully;
        }, null, 24, 144);
        // The button on top.
        float top = Inside(0, 0) + 0.0058f;
        s.Add(5, 14, true, (r, u) => { float t = r / 4f * 1.5f, a = u * MathF.Tau; return _c + new Vector3(MathF.Sin(t) * MathF.Sin(a) * 0.0065f, top + MathF.Cos(t) * 0.0035f, MathF.Sin(t) * MathF.Cos(a) * 0.0065f); }, accent);
        // The peak: out from the band over the brow, bowed across and dipping to its edge; two faces and the edge between.
        const float half = 0.95f, reach = 0.066f; const int rows = 10, cols = 40;
        foreach (bool under in new[] { false, true })
            s.Add(rows + 1, cols, false, (r, u) =>
            {
                float side = u * 2 - 1, a = side * half, down = BandAt(a, 0.001f);
                var root = _c + Dir(a, down) * (Inside(a, down) + 0.0022f);
                float t = MathF.Min(1, r / (float)rows), run = reach * MathF.Pow(MathF.Max(0, 1 - side * side), 0.42f) * t;
                var way = new Vector3(MathF.Sin(a) * 0.32f, 0, 1).Normalized();
                var p = root + way * run;
                p.Y -= 0.17f * run + 1.4f * run * run + 0.012f * side * side * t;
                float thick = 0.0011f * MathF.Sqrt(MathF.Max(0, 1 - t * t * 0.98f));
                p.Y += under ? -thick : thick;
                return p;
            }, accent);
    }

    void Brim(Sheet s, PaintInk main, PaintInk accent)
    {
        // A felt crown, its top flatter than a head and pressed in a little along the middle, over a wide soft brim.
        Crown(s, main, (a, t) => 0.0035f + 0.012f * Ease(0, 0.35f, t) * (1 - Ease(0.5f, 0.95f, t)) + 0.006f * (1 - t), (a, t) =>
        {
            float high = 1 - Ease(0, 0.55f, t);
            return new Vector3(0, 0.018f * high - 0.010f * MathF.Exp(-MathF.Pow(MathF.Sin(a) * t * 5, 2)) * (1 - Ease(0.0f, 0.42f, t)), 0);
        }, 28, 96);
        const int cols = 96, ring = 5, rows = 12;
        var foot = new float[cols + 1]; var head = new float[cols + 1];
        for (int c = 0; c <= cols; c++) { float a = c / (float)cols * MathF.Tau; foot[c] = BandAt(a, 0.001f); head[c] = BandAt(a, 0.026f); }
        // The ribbon.
        s.Add(ring, cols, true, (r, u) =>
        {
            int c = (int)MathF.Round(u * cols); float a = u * MathF.Tau, t = r / (ring - 1f), down = Mathf.Lerp(head[c], foot[c], t), share = down / foot[c];
            return _c + Dir(a, down) * (Inside(a, down) + 0.0052f + 0.012f * (1 - Ease(0.5f, 0.95f, share)) + 0.006f * (1 - share) - (r is 0 ? 0.0016f : 0));
        }, accent);
        const float reach = 0.078f;
        foreach (bool under in new[] { false, true })
            s.Add(rows + 1, cols, true, (r, u) =>
            {
                int c = (int)MathF.Round(u * cols); float a = u * MathF.Tau, t = r / (float)rows, run = reach * t;
                var root = _c + Dir(a, foot[c]) * (Inside(a, foot[c]) + 0.0015f);
                var p = root + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * run;
                p.Y += -0.10f * run - 1.1f * run * run + 0.007f * MathF.Sin(a * 2 + 0.6f) * t * t + 0.004f * MathF.Sin(a * 3 + 2) * t * t;
                p.Y += (under ? -1 : 1) * 0.0012f * MathF.Sqrt(MathF.Max(0, 1 - t * t * 0.98f));
                return p;
            }, main);
    }
}
