using System;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.View.Flora;

namespace Hearth.View.Flora;

/// <summary>
/// The plants' two texture sheets, drawn in code: four by four cells of leaf sprays, twigs and blossom for the crowns
/// (<see cref="Leaves"/>), and of grass and flowers for the ground (<see cref="Ground"/>). A texel holds no colour: red is
/// how light it is, green which leaf it belongs to (0 to 1), blue whether it is petal or wood rather than leaf, and alpha
/// the cut-out. The shaders lay the season's colours over that. The smaller levels are made here too, each keeping as
/// much leaf as the full one, or a crown would thin to nothing down the street.
/// </summary>
public sealed class LeafSheet
{
    const int Cells = 4, Cell = 256, Size = Cells * Cell;

    // The cells of the crowns' sheet.
    public const int Linden = 0, Maple = 1, Birch = 2, Oak = 3, Cherry = 4, Fir = 5, Twigs = 6, Blossom = 7, Box = 8, Loose = 9, Ivy = 10, Roses = 11, OneLinden = 12, OneMaple = 13, Solid = 14, Hydrangea = 15;

    readonly float[] _light = new float[Size * Size], _leaf = new float[Size * Size], _own = new float[Size * Size], _alpha = new float[Size * Size];

    LeafSheet() { }

    /// <summary>One cell being drawn: x right and y up, both -1 to 1.</summary>
    readonly struct Pen
    {
        readonly LeafSheet _sheet;
        readonly int _x0, _y0;

        public Pen(LeafSheet sheet, int cell) => (_sheet, _x0, _y0) = (sheet, cell % Cells * Cell, cell / Cells * Cell);

        void Put(int px, int py, float a, float light, float leaf, float own)
        {
            if (a <= 0 || px < 1 || py < 1 || px >= Cell - 1 || py >= Cell - 1) return;
            var i = (_y0 + py) * Size + _x0 + px;
            var s = _sheet;
            var over = a + s._alpha[i] * (1 - a);
            var t = a / Mathf.Max(0.001f, over);
            s._light[i] = Mathf.Lerp(s._light[i], light, t);
            s._leaf[i] = Mathf.Lerp(s._leaf[i], leaf, t);
            s._own[i] = Mathf.Lerp(s._own[i], own, t);
            s._alpha[i] = over;
        }

        static float Px(float v) => (v * 0.5f + 0.5f) * Cell;

        /// <summary>
        /// One leaf or petal, its foot at (x, y), pointing along <paramref name="angle"/> (0 is up). <paramref name="half"/>
        /// gives its half width (as a share of its length) at each share of the way up it.
        /// </summary>
        public void Leaf(float x, float y, float angle, float length, Func<float, float> half, float light, float id, float own = 0, float veins = 5, float bend = 0)
        {
            var (sin, cos) = Mathf.SinCos(angle);
            var reach = length * 1.05f;
            int x0 = (int)Px(x - reach), x1 = (int)Px(x + reach) + 1, y0 = (int)Px(y - reach), y1 = (int)Px(y + reach) + 1;
            var soft = 2f / Cell / length;
            for (var py = Math.Max(y0, 0); py <= Math.Min(y1, Cell - 1); py++)
                for (var px = Math.Max(x0, 0); px <= Math.Min(x1, Cell - 1); px++)
                {
                    float dx = (px + 0.5f) / Cell * 2 - 1 - x, dy = (py + 0.5f) / Cell * 2 - 1 - y;
                    float up = (dx * sin + dy * cos) / length, side = (dx * cos - dy * sin) / length;
                    side -= bend * up * up;
                    if (up < -0.02f || up > 1.02f) continue;
                    var w = half(Mathf.Clamp(up, 0, 1));
                    var a = Mathf.Clamp((w - Mathf.Abs(side)) / soft + 0.5f, 0, 1);
                    if (a <= 0) continue;
                    // The midrib pale, a side of it in its own shade, and the side veins faint.
                    var across = w > 0.001f ? side / w : 0;
                    var rib = Mathf.Exp(-side * side * 1800f) * 0.16f;
                    var vein = veins > 0 ? Mathf.Pow(Mathf.Abs(Mathf.Sin((up - Mathf.Abs(side) * 0.8f) * veins * Mathf.Pi)), 8) * -0.07f : 0;
                    var shade = light * (1 + rib + vein + across * 0.09f - Mathf.Abs(across) * 0.08f + (up - 0.5f) * 0.12f);
                    Put(px, py, a, shade, id, own);
                }
        }

        /// <summary>A leaf given by its outline round its middle: <paramref name="edge"/> is the radius at each angle from its tip.</summary>
        public void Lobed(float x, float y, float angle, float radius, Func<float, float> edge, float light, float id, float own = 0)
        {
            int x0 = (int)Px(x - radius * 1.1f), x1 = (int)Px(x + radius * 1.1f) + 1, y0 = (int)Px(y - radius * 1.1f), y1 = (int)Px(y + radius * 1.1f) + 1;
            var soft = 2f / Cell / radius;
            for (var py = Math.Max(y0, 0); py <= Math.Min(y1, Cell - 1); py++)
                for (var px = Math.Max(x0, 0); px <= Math.Min(x1, Cell - 1); px++)
                {
                    float dx = ((px + 0.5f) / Cell * 2 - 1 - x) / radius, dy = ((py + 0.5f) / Cell * 2 - 1 - y) / radius;
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 1.1f) continue;
                    var th = Mathf.Wrap(Mathf.Atan2(dx, dy) - angle, -Mathf.Pi, Mathf.Pi);
                    var a = Mathf.Clamp((edge(th) - r) / soft + 0.5f, 0, 1);
                    if (a <= 0) continue;
                    // Veins run out from the foot to each lobe.
                    var vein = Mathf.Exp(-Mathf.Pow(Mathf.Sin(th * 2.5f), 2) * 90f * r) * 0.13f;
                    Put(px, py, a, light * (0.93f + vein + 0.12f * r + 0.06f * Mathf.Sin(th)), id, own);
                }
        }

        public void Line(float ax, float ay, float bx, float by, float wide0, float wide1, float light, float id, float own)
        {
            float vx = bx - ax, vy = by - ay, len2 = Mathf.Max(1e-6f, vx * vx + vy * vy), pad = Mathf.Max(wide0, wide1) + 0.02f;
            int x0 = (int)Px(Mathf.Min(ax, bx) - pad), x1 = (int)Px(Mathf.Max(ax, bx) + pad) + 1, y0 = (int)Px(Mathf.Min(ay, by) - pad), y1 = (int)Px(Mathf.Max(ay, by) + pad) + 1;
            for (var py = Math.Max(y0, 0); py <= Math.Min(y1, Cell - 1); py++)
                for (var px = Math.Max(x0, 0); px <= Math.Min(x1, Cell - 1); px++)
                {
                    float dx = (px + 0.5f) / Cell * 2 - 1 - ax, dy = (py + 0.5f) / Cell * 2 - 1 - ay;
                    var t = Mathf.Clamp((dx * vx + dy * vy) / len2, 0, 1);
                    float ox = dx - vx * t, oy = dy - vy * t;
                    var a = Mathf.Clamp((Mathf.Lerp(wide0, wide1, t) - Mathf.Sqrt(ox * ox + oy * oy)) * Cell / 2 + 0.5f, 0, 1);
                    Put(px, py, a, light, id, own);
                }
        }

        public void Dot(float x, float y, float r, float light, float id, float own) => Lobed(x, y, 0, r, (_) => 1, light, id, own);
    }

    // ---- Shapes -------------------------------------------------------------------------------------------------

    static float Oval(float t, float w, float fat = 0.8f) => w * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Pi * Mathf.Pow(t, fat))), 0.8f);
    static Func<float, float> Ovate(float w, float fat = 0.7f) => (t) => Oval(t, w, fat);
    static float Heart(float t) => t < 0.08f ? 0.36f * Mathf.Sqrt(t / 0.08f) : 0.36f + 0.08f * Mathf.Sin((t - 0.08f) * 5) - 0.44f * Mathf.Pow((t - 0.08f) / 0.92f, 1.6f);
    static float OakLeaf(float t) => Oval(t, 0.3f, 1.25f) * (1 + 0.28f * Mathf.Sin(t * 26f)) + 0.012f;
    static float MapleEdge(float th)
    {
        var a = Mathf.Abs(th);
        // Five lobes: the tip, two to the sides and two small ones at the foot, toothed.
        var lobe = 0f;
        foreach (var (at, r, wide) in new[] { (0f, 1f, 0.36f), (1.05f, 0.92f, 0.34f), (2.05f, 0.62f, 0.32f) }) lobe = Mathf.Max(lobe, r * Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(a - at) / (wide * 1.9f), 1.25f)));
        return Mathf.Max(0.36f, lobe + 0.05f * Mathf.Sin(a * 17f) * lobe) * (a > 2.85f ? 0.6f : 1);
    }
    static float IvyEdge(float th)
    {
        var a = Mathf.Abs(th);
        var lobe = 0f;
        foreach (var (at, r, wide) in new[] { (0f, 1f, 0.62f), (1.2f, 0.82f, 0.55f), (2.35f, 0.6f, 0.5f) }) lobe = Mathf.Max(lobe, r * Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(a - at) / (wide * 1.7f), 1.6f)));
        return Mathf.Max(0.45f, lobe);
    }
    static float Petals(float th, int count, float deep) => 1 - deep * Mathf.Pow(Mathf.Abs(Mathf.Sin(th * count / 2f)), 3);

    // ---- The crowns' sheet ----------------------------------------------------------------------------------------

    /// <summary>A spray: a few twigs from the middle out, and leaves all round them, the outer ones first so the inner lie on top.</summary>
    static void Spray(LeafSheet sheet, int cell, int count, float reach, float size, long seed, Action<Pen, float, float, float, float, float, float> leaf)
    {
        var pen = new Pen(sheet, cell);
        var dice = new Dice(seed);
        float R(float a, float b) => (float)dice.Range(a, b);
        for (var i = 0; i < 6; i++)
        {
            var a = i * Mathf.Tau / 6 + R(-0.4f, 0.4f);
            var r = reach * R(0.7f, 1);
            pen.Line(0, 0, Mathf.Sin(a) * r, Mathf.Cos(a) * r, 0.016f, 0.007f, 0.5f, 0.5f, 1);
        }
        for (var i = 0; i < count; i++)
        {
            // (Even round the disc by the golden angle, shaken.)
            var out_ = Mathf.Sqrt((count - i - 0.5f) / count) * reach;
            var a = i * 2.39996f + R(-0.35f, 0.35f);
            var s = size * R(0.78f, 1.18f);
            float x = Mathf.Sin(a) * out_, y = Mathf.Cos(a) * out_;
            leaf(pen, x, y, a + R(-0.9f, 0.9f), s, Mathf.Lerp(0.74f, 1.02f, (float)i / count) * R(0.86f, 1.12f), R(0, 1));
        }
    }

    public static LeafSheet Leaves()
    {
        var sheet = new LeafSheet();
        var jobs = new Action[]
        {
            () => Spray(sheet, Linden, 34, 0.66f, 0.34f, 11, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, Heart, l, id)),
            () => Spray(sheet, Maple, 22, 0.66f, 0.245f, 12, (p, x, y, a, s, l, id) => p.Lobed(x, y, a, s, MapleEdge, l, id)),
            () => Spray(sheet, Birch, 52, 0.72f, 0.22f, 13, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, Ovate(0.36f, 0.62f), l, id)),
            () => Spray(sheet, Oak, 34, 0.64f, 0.38f, 14, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, OakLeaf, l, id)),
            () => Spray(sheet, Cherry, 36, 0.66f, 0.34f, 15, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, Ovate(0.25f, 0.85f), l, id)),
            () => DrawFir(sheet),
            () => DrawTwigs(sheet),
            () => Spray(sheet, Blossom, 44, 0.7f, 0.16f, 16, (p, x, y, a, s, l, id) =>
            {
                if (id > 0.9f) { p.Leaf(x, y, a, s * 1.7f, Ovate(0.26f), l, id); return; }
                p.Lobed(x, y, a, s, (th) => Petals(th, 5, 0.42f), Mathf.Lerp(0.86f, 1.04f, l), id, 1);
                p.Dot(x, y, s * 0.2f, 0.62f, id, 1);
            }),
            () => Spray(sheet, Box, 90, 0.78f, 0.17f, 17, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, Ovate(0.34f), l, id, 0, 0)),
            () => Spray(sheet, Loose, 54, 0.72f, 0.27f, 18, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, Ovate(0.2f, 0.9f), l, id, 0, 3)),
            () => Spray(sheet, Ivy, 30, 0.7f, 0.2f, 19, (p, x, y, a, s, l, id) => p.Lobed(x, y, a, s, IvyEdge, l, id)),
            () => DrawRoses(sheet),
            () => new Pen(sheet, OneLinden).Leaf(0, -0.8f, 0, 1.6f, Heart, 1, 0.5f),
            () => new Pen(sheet, OneMaple).Lobed(0, 0, 0, 0.92f, MapleEdge, 1, 0.5f),
            () => { var p = new Pen(sheet, Solid); for (var i = 0; i < 24; i++) p.Line(-1 + i / 11.5f, -1.1f, -1 + i / 11.5f, 1.1f, 0.06f, 0.06f, 0.8f + 0.3f * (float)FloraPlan.Noise(i * 0.7, 3, 2), 0.5f, 1); },
            () => Spray(sheet, Hydrangea, 46, 0.7f, 0.17f, 20, (p, x, y, a, s, l, id) =>
            {
                p.Lobed(x, y, a, s, (th) => Petals(th, 4, 0.36f), Mathf.Lerp(0.8f, 1.05f, l), id, 1);
                p.Dot(x, y, s * 0.16f, 0.7f, id, 1);
            }),
        };
        Parallel.ForEach(jobs, (job) => job());
        return sheet;
    }

    static void DrawFir(LeafSheet sheet)
    {
        var pen = new Pen(sheet, Fir);
        var dice = new Dice(21);
        float R(float a, float b) => (float)dice.Range(a, b);
        // A flat bough: a stem up the middle, side shoots, and needles along them all.
        void Shoot(float x, float y, float a, float length, float needle)
        {
            float bx = x + Mathf.Sin(a) * length, by = y + Mathf.Cos(a) * length;
            pen.Line(x, y, bx, by, 0.018f, 0.008f, 0.5f, 0.5f, 1);
            var count = (int)(length / 0.022f);
            for (var i = 0; i < count; i++)
            {
                var t = (i + 0.5f) / count;
                float px = Mathf.Lerp(x, bx, t), py = Mathf.Lerp(y, by, t), n = needle * R(0.8f, 1.15f) * (1 - 0.45f * t);
                foreach (var side in new[] { -1f, 1f })
                {
                    var na = a + side * R(0.7f, 1.05f);
                    pen.Line(px, py, px + Mathf.Sin(na) * n, py + Mathf.Cos(na) * n, 0.0125f, 0.006f, R(0.72f, 1.1f) * (0.85f + 0.3f * t), t * 0.6f + R(0, 0.4f), 0);
                }
            }
        }
        for (var i = 9; i >= 0; i--)
        {
            var up = -0.86f + i * 0.155f;
            var length = 0.62f * (1 - i / 12f) + 0.1f;
            foreach (var side in new[] { -1f, 1f }) Shoot(0, up, side * R(0.75f, 1f), length, 0.115f);
        }
        Shoot(0, -0.95f, 0, 1.75f, 0.12f);
    }

    static void DrawTwigs(LeafSheet sheet)
    {
        var pen = new Pen(sheet, Twigs);
        var dice = new Dice(22);
        void Branch(float x, float y, float a, float length, float wide, int depth)
        {
            var parts = 4;
            for (var i = 0; i < parts; i++)
            {
                a += (float)dice.Range(-0.2, 0.2);
                float bx = x + Mathf.Sin(a) * length / parts, by = y + Mathf.Cos(a) * length / parts;
                pen.Line(x, y, bx, by, wide * (1 - i * 0.2f), wide * (0.8f - i * 0.2f), 0.75f + depth * 0.1f, 0.5f, 1);
                (x, y) = (bx, by);
                if (depth < 3 && i > 0) Branch(x, y, a + (dice.Next() < 0.5 ? -1 : 1) * (float)dice.Range(0.4, 0.9), length * (float)dice.Range(0.45, 0.65), wide * 0.6f, depth + 1);
            }
        }
        for (var i = 0; i < 6; i++) Branch(0, 0, i * Mathf.Tau / 6 + (float)dice.Range(-0.3, 0.3), 0.85f, 0.017f, 1);
    }

    static void DrawRoses(LeafSheet sheet)
    {
        Spray(sheet, Roses, 34, 0.7f, 0.24f, 23, (p, x, y, a, s, l, id) => p.Leaf(x, y, a, s, Ovate(0.33f), l, id));
        var pen = new Pen(sheet, Roses);
        var dice = new Dice(24);
        for (var i = 0; i < 7; i++)
        {
            var a = i * 2.4f;
            var r = 0.62f * Mathf.Sqrt((i + 0.4f) / 7);
            Bloom(pen, Mathf.Sin(a) * r, Mathf.Cos(a) * r, 0.13f * (float)dice.Range(0.85, 1.2), (float)dice.Next());
        }
    }

    /// <summary>A full rose seen from the front: rings of petals, darker toward the heart.</summary>
    static void Bloom(Pen pen, float x, float y, float r, float id)
    {
        for (var ring = 0; ring < 4; ring++)
        {
            var k = ring;
            pen.Lobed(x, y, ring * 0.7f + id * 6, r * (1 - ring * 0.23f), (th) => Petals(th, 5, 0.2f) * (1 - 0.03f * k), 1.05f - ring * 0.13f, id, 1);
        }
    }

    // ---- The ground's sheet ----------------------------------------------------------------------------------------

    /// <summary>A flower's cell on the ground's sheet.</summary>
    public static int CellOf(FlowerKind kind) => 4 + (int)kind;

    public static LeafSheet Ground()
    {
        var sheet = new LeafSheet();
        var jobs = new Action[]
        {
            () => Blades(sheet, 0, 40, 0.75f, 1.75f, 0.03f, 0.5f, 31),
            () => Blades(sheet, 1, 30, 0.9f, 1.9f, 0.02f, 0.42f, 32, seeds: true),
            () => DrawFlower(sheet, FlowerKind.Daffodil, 33, 5, 1.35f, 1.6f, true, (p, x, y, a, id) =>
            {
                p.Lobed(x, y, a, 0.2f, (th) => Petals(th, 6, 0.5f), 1.02f, 0.25f, 1);
                p.Dot(x, y, 0.085f, 0.78f, 0.95f, 1);
                p.Dot(x, y, 0.045f, 0.6f, 0.95f, 1);
            }),
            () => DrawFlower(sheet, FlowerKind.Tulip, 34, 5, 1.2f, 1.6f, true, (p, x, y, a, id) =>
            {
                foreach (var (lean, l) in new[] { (-0.24f, 0.82f), (0.24f, 0.9f), (0f, 1.04f) }) p.Leaf(x + lean * 0.12f, y - 0.1f, lean, 0.42f, (t) => Oval(t, 0.3f, 0.62f), l, id, 1, 0);
            }),
            () => DrawFlower(sheet, FlowerKind.Daisy, 35, 11, 0.95f, 1.65f, false, (p, x, y, a, id) =>
            {
                p.Lobed(x, y, a, 0.135f, (th) => Petals(th, 11, 0.45f), 1.04f, 0.2f, 1);
                p.Dot(x, y, 0.05f, 0.95f, 0.95f, 1);
            }),
            () => DrawSpikes(sheet),
            () => DrawFlower(sheet, FlowerKind.Poppy, 37, 6, 1.1f, 1.7f, false, (p, x, y, a, id) =>
            {
                p.Lobed(x, y, a, 0.21f, (th) => Petals(th, 4, 0.16f), 0.92f, id, 1);
                p.Lobed(x, y, a + 0.8f, 0.15f, (th) => Petals(th, 4, 0.2f), 1.06f, id, 1);
                p.Dot(x, y, 0.045f, 0.14f, id, 1);
            }),
            () => DrawFlower(sheet, FlowerKind.Aster, 38, 12, 0.95f, 1.45f, false, (p, x, y, a, id) =>
            {
                p.Lobed(x, y, a, 0.15f, (th) => Petals(th, 13, 0.3f), 0.92f, id, 1);
                p.Lobed(x, y, a + 0.2f, 0.1f, (th) => Petals(th, 11, 0.3f), 1.08f, id, 1);
                p.Dot(x, y, 0.04f, 0.8f, 0.98f, 1);
            }),
            () => DrawFern(sheet),
            () =>
            {
                var pen = new Pen(sheet, CellOf(FlowerKind.Rose));
                var dice = new Dice(40);
                for (var i = 0; i < 70; i++)
                {
                    var a = (float)dice.Range(0, Mathf.Tau);
                    var r = Mathf.Sqrt((float)dice.Next());
                    pen.Leaf(Mathf.Sin(a) * r * 0.62f, -0.18f + Mathf.Cos(a) * r * 0.62f, a + (float)dice.Range(-0.8, 0.8), (float)dice.Range(0.2, 0.28), Ovate(0.34f), (float)dice.Range(0.6, 1.02), (float)dice.Next());
                }
                for (var i = 0; i < 6; i++) pen.Line((float)dice.Range(-0.1, 0.1), -1, (float)dice.Range(-0.5, 0.5), -0.4f, 0.02f, 0.012f, 0.55f, 0.5f, 0);
                for (var i = 0; i < 8; i++) Bloom(pen, (float)dice.Range(-0.6, 0.6), (float)dice.Range(-0.45, 0.6), (float)dice.Range(0.12, 0.17), (float)dice.Next());
            },
        };
        Parallel.ForEach(jobs, (job) => job());
        return sheet;
    }

    /// <summary>A tuft: bent blades from one root, the back ones darker. Light runs from dim at the root to full at the tip.</summary>
    static void Blades(LeafSheet sheet, int cell, int count, float shortest, float longest, float wide, float spread, long seed, bool seeds = false)
    {
        var pen = new Pen(sheet, cell);
        var dice = new Dice(seed);
        float R(float a, float b) => (float)dice.Range(a, b);
        for (var i = 0; i < count; i++)
        {
            float x = R(-1, 1) * spread, a = x * 0.55f + R(-0.28f, 0.28f), length = R(shortest, longest) * (1 - 0.35f * Mathf.Abs(x)), bend = R(-0.22f, 0.22f);
            var w = wide * R(0.8f, 1.3f) / length;
            var back = 0.72f + 0.33f * i / count;
            var id = R(0, 1);
            pen.Leaf(x, -1.02f, a, length, (t) => w * (1 - Mathf.Pow(t, 2.2f)), back, id, 0, 0, bend);
            if (!seeds || i % 3 != 0) continue;
            // A seed head on the longest.
            var (sin, cos) = Mathf.SinCos(a);
            for (var k = 0; k < 12; k++)
            {
                var t = 0.78f + k * 0.018f;
                float side = bend * t * t, sx = x + (sin * t + cos * side) * length, sy = -1.02f + (cos * t - sin * side) * length;
                pen.Leaf(sx, sy, a + (k % 2 == 0 ? 0.5f : -0.5f), 0.075f, Ovate(0.24f), 1.02f, id, 0.75f, 0);
            }
        }
    }

    static void DrawFlower(LeafSheet sheet, FlowerKind kind, long seed, int heads, float low, float high, bool strap, Action<Pen, float, float, float, float> head)
    {
        var pen = new Pen(sheet, CellOf(kind));
        var dice = new Dice(seed);
        float R(float a, float b) => (float)dice.Range(a, b);
        // The leaves at the foot: long straps for bulbs, a low mound for the rest.
        for (var i = 0; i < (strap ? 13 : 34); i++)
        {
            var x = R(-0.4f, 0.4f);
            if (strap) pen.Leaf(x * 0.7f, -1.02f, x * 0.9f + R(-0.15f, 0.15f), R(0.75f, 1.3f), kind == FlowerKind.Tulip ? Ovate(0.12f, 0.6f) : (t) => 0.035f * (1 - t * t * t), R(0.65f, 1), R(0, 1), 0, 0, R(-0.2f, 0.2f));
            else pen.Leaf(x * 1.3f, -1.02f + R(0, 0.35f), x * 1.6f + R(-0.6f, 0.6f), R(0.3f, 0.55f), Ovate(0.16f, 0.9f), R(0.6f, 1), R(0, 1), 0, 2);
        }
        for (var i = 0; i < heads; i++)
        {
            var share = heads == 1 ? 0 : (float)i / (heads - 1) * 2 - 1;
            float x = share * 0.66f + R(-0.08f, 0.08f), y = -1 + R(low, high) * (1 - 0.12f * share * share);
            y = Mathf.Min(y, 0.76f);
            pen.Line(x * 0.25f, -1, x, y, 0.016f, 0.012f, 0.72f, 0.3f, 0);
            head(pen, Mathf.Clamp(x, -0.76f, 0.76f), y, R(-0.4f, 0.4f), R(0, 1));
        }
    }

    static void DrawSpikes(LeafSheet sheet)
    {
        var pen = new Pen(sheet, CellOf(FlowerKind.Lavender));
        var dice = new Dice(36);
        float R(float a, float b) => (float)dice.Range(a, b);
        for (var i = 0; i < 40; i++) { var x = R(-0.5f, 0.5f); pen.Leaf(x, -1.02f, x * 0.9f + R(-0.3f, 0.3f), R(0.4f, 0.85f), (t) => 0.028f * (1 - t * t), R(0.7f, 1.05f), R(0, 1), 0, 0); }
        for (var i = 0; i < 17; i++)
        {
            float x = R(-0.42f, 0.42f), a = x * 0.95f + R(-0.1f, 0.1f), length = R(1.15f, 1.75f);
            var (sin, cos) = Mathf.SinCos(a);
            pen.Line(x, -1, x + sin * length, -1 + cos * length, 0.009f, 0.007f, 0.8f, 0.4f, 0);
            for (var k = 0; k < 16; k++)
            {
                var t = length - 0.42f + k * 0.027f;
                pen.Leaf(x + sin * t, -1 + cos * t, a + (k % 2 == 0 ? 0.75f : -0.75f), 0.07f, Ovate(0.36f), R(0.75f, 1.1f), R(0, 1), 1, 0);
            }
        }
    }

    static void DrawFern(LeafSheet sheet)
    {
        var pen = new Pen(sheet, CellOf(FlowerKind.Fern));
        var dice = new Dice(39);
        for (var i = 0; i < 9; i++)
        {
            float a = (i - 4) * 0.27f + (float)dice.Range(-0.08, 0.08), length = 1.75f - Mathf.Abs(i - 4) * 0.13f, bend = (i - 4) * 0.07f, light = 0.7f + 0.3f * (float)dice.Next();
            var (sin, cos) = Mathf.SinCos(a);
            for (var k = 0; k < 34; k++)
            {
                var t = 0.12f + k / 34f * 0.86f;
                float side = bend * t * t, x = (sin * t + cos * side) * length, y = -1 + (cos * t - sin * side) * length, leaf = 0.3f * Mathf.Sin(Mathf.Pi * Mathf.Pow(1 - t, 0.7f)) + 0.02f;
                foreach (var s in new[] { -1f, 1f }) pen.Leaf(x, y, a + s * 1.15f, leaf, Ovate(0.11f), light * (0.8f + 0.3f * t), (float)dice.Next(), 0, 0);
            }
            pen.Line(0, -1, sin * length * 0.6f, -1 + cos * length * 0.6f, 0.012f, 0.007f, 0.6f, 0.3f, 0);
        }
    }

    // ---- Out ------------------------------------------------------------------------------------------------------

    /// <summary>The sheet with all its levels, as bytes a texture takes. (The picture's rows run down; the cells were drawn up.)</summary>
    byte[] Bytes()
    {
        float[] light = _light, leaf = _leaf, own = _own, alpha = _alpha;
        var total = 0;
        for (var s = Size; s >= 1; s /= 2) total += s * s * 4;
        var bytes = new byte[total];
        // What share of each cell the full level's cut-out covers.
        var cover = new float[Cells * Cells];
        for (var c = 0; c < cover.Length; c++) cover[c] = Cover(alpha, Size, c, 1);
        Fill(light, leaf, own, alpha);
        var at = 0;
        for (var size = Size; size >= 1; size /= 2)
        {
            var scale = new float[Cells * Cells];
            for (var c = 0; c < scale.Length; c++) scale[c] = size == Size ? 1 : size >= Cells * 2 ? Match(alpha, size, c, cover[c]) : 1;
            var span = size;
            var from = at;
            Parallel.For(0, span, (y) =>
            {
                for (var x = 0; x < span; x++)
                {
                    var i = y * span + x;
                    // (Row 0 of the file is each cell's top.)
                    var cellRows = Math.Max(1, span / Cells);
                    var cy = Math.Min(Cells - 1, y / cellRows);
                    var flipped = span >= Cells ? (cy * cellRows + cellRows - 1 - y % cellRows) * span + x : i;
                    var o = from + flipped * 4;
                    var cell = span >= Cells ? cy * Cells + Math.Min(Cells - 1, x / cellRows) : 0;
                    bytes[o] = Byte(light[i] * 0.75f);
                    bytes[o + 1] = Byte(leaf[i]);
                    bytes[o + 2] = Byte(own[i]);
                    bytes[o + 3] = Byte(alpha[i] * scale[cell]);
                }
            });
            at += size * size * 4;
            if (size > 1) (light, leaf, own, alpha) = Halve(light, leaf, own, alpha, size);
        }
        return bytes;
    }

    static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255), 0, 255);

    static float Cover(float[] alpha, int size, int cell, float scale)
    {
        int c = size / Cells, x0 = cell % Cells * c, y0 = cell / Cells * c, n = 0;
        for (var y = y0; y < y0 + c; y++) for (var x = x0; x < x0 + c; x++) if (alpha[y * size + x] * scale > 0.5f) n++;
        return (float)n / (c * c);
    }

    /// <summary>What to multiply a small level's alpha by so its cut-out covers as much as the full one's.</summary>
    static float Match(float[] alpha, int size, int cell, float want)
    {
        float low = 0.5f, high = 6;
        for (var i = 0; i < 10; i++)
        {
            var mid = (low + high) / 2;
            if (Cover(alpha, size, cell, mid) < want) low = mid; else high = mid;
        }
        return (low + high) / 2;
    }

    /// <summary>Under the cut-out's edge, the colour of the leaf beside it (or the edges draw dark).</summary>
    static void Fill(float[] light, float[] leaf, float[] own, float[] alpha)
    {
        var mean = new float[Cells * Cells];
        for (var c = 0; c < mean.Length; c++)
        {
            float sum = 0, n = 0.001f;
            for (var y = 0; y < Cell; y += 3) for (var x = 0; x < Cell; x += 3)
                { var i = (c / Cells * Cell + y) * Size + c % Cells * Cell + x; sum += light[i] * alpha[i]; n += alpha[i]; }
            mean[c] = sum / n;
        }
        for (var i = 0; i < light.Length; i++)
            if (alpha[i] <= 0) (light[i], leaf[i], own[i]) = (mean[i / Size / Cell * Cells + i % Size / Cell], 0.5f, 0);
    }

    static (float[], float[], float[], float[]) Halve(float[] light, float[] leaf, float[] own, float[] alpha, int size)
    {
        var h = size / 2;
        float[] l = new float[h * h], e = new float[h * h], o = new float[h * h], a = new float[h * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < h; x++)
            {
                float sl = 0, se = 0, so = 0, sa = 0, sw = 0;
                for (var k = 0; k < 4; k++)
                {
                    var i = (y * 2 + k / 2) * size + x * 2 + k % 2;
                    var w = alpha[i] + 0.004f;
                    sl += light[i] * w; se += leaf[i] * w; so += own[i] * w; sa += alpha[i]; sw += w;
                }
                (l[y * h + x], e[y * h + x], o[y * h + x], a[y * h + x]) = (sl / sw, se / sw, so / sw, sa / 4);
            }
        return (l, e, o, a);
    }

    public Image Picture() => Image.CreateFromData(Size, Size, true, Image.Format.Rgba8, Bytes());
}
