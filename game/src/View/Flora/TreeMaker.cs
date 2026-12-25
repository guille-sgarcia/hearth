using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.View.Flora;

namespace Hearth.View.Flora;

/// <summary>One plant at its three distances: in full, lighter, and far off (the last two one surface, trunk and all).</summary>
public sealed class PlantShape
{
    public readonly FoliageMesh Leaves = new(), Wood = new(), Mid = new(), Far = new();
}

/// <summary>
/// Grows the trees and bushes: a trunk, limbs out to the edge of the kind's own outline, twigs from the limbs to a few dozen
/// sprays, and leaf cards about each spray. A crown is therefore lumpy, with sky between its boughs, and in winter its
/// branches stand bare. The same seed grows the same tree.
/// </summary>
public static class TreeMaker
{
    /// <summary>Kinds past the trees', in the shaders' tables.</summary>
    public const int BoxKind = 6, HydrangeaKind = 7, LooseKind = 8, HedgeKind = 9, IvyKind = 10, RoseKind = 11;

    /// <summary>Half the crown's width at each share of the way up it, 0 to 1.</summary>
    static float Outline(TreeKind kind, float t) => kind switch
    {
        TreeKind.Linden => Hump(t, 0.72f, 0.72f),
        TreeKind.Maple => Hump(t, 0.85f, 0.58f),
        TreeKind.Birch => Hump(t, 0.62f, 0.85f),
        TreeKind.Oak => Hump(t, 0.92f, 0.5f),
        _ => Hump(t, 1.2f, 0.6f),
    };

    static float Hump(float t, float skew, float fat) => Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Pi * Mathf.Pow(Mathf.Clamp(t, 0, 1), skew))), fat);

    /// <summary>Where the crown starts, as a share of the height; how many sprays; how big they are to the crown.</summary>
    static (float Base, int Sprays, float Spray, float Card) Crown(TreeKind kind) => kind switch
    {
        TreeKind.Linden => (0.33f, 44, 0.33f, 0.60f),
        TreeKind.Maple => (0.34f, 42, 0.34f, 0.62f),
        TreeKind.Birch => (0.28f, 46, 0.32f, 0.54f),
        TreeKind.Oak => (0.33f, 46, 0.33f, 0.58f),
        _ => (0.36f, 40, 0.34f, 0.60f),
    };

    static Vector3 Ball(ref Dice dice)
    {
        var y = (float)dice.Range(-1, 1);
        var (sin, cos) = Mathf.SinCos((float)dice.Range(0, Math.Tau));
        var r = Mathf.Sqrt(1 - y * y);
        return new Vector3(cos * r, y, sin * r);
    }

    public static PlantShape Tree(TreeKind kind, long seed)
    {
        if (kind == TreeKind.Fir) return Fir(seed);
        var shape = new PlantShape();
        var dice = new Dice(seed * 97 + (int)kind);
        float R(double a, double b) => (float)dice.Range(a, b);
        var (h, c) = FloraPlan.Habit(kind);
        float height = (float)h, wide = (float)c;
        var (from, sprays, spray, card) = Crown(kind);
        float low = height * from, tall = height - low;
        // How far the wind takes a point: nothing at the foot, more the higher and further out.
        float Flex(Vector3 p) { var up = Mathf.Clamp(p.Y / height, 0, 1); return up * up * 0.8f + new Vector2(p.X, p.Z).Length() / wide * 0.25f * up; }

        // The trunk.
        var lean = new Vector3(R(-0.12, 0.12), 0, R(-0.12, 0.12)) * height * 0.35f;
        var trunk = new List<Vector3>();
        const int parts = 9;
        for (var i = 0; i <= parts; i++)
        {
            var t = i / (float)parts;
            trunk.Add(lean * t * t + new Vector3(R(-1, 1), 0, R(-1, 1)) * 0.035f * (i is 0 ? 0 : 1) + new Vector3(0, height * 0.84f * t, 0));
        }
        var girth = height * (kind switch { TreeKind.Birch => 0.017f, TreeKind.Oak => 0.032f, TreeKind.Cherry => 0.026f, _ => 0.023f });
        float Trunk(float t) => girth * (1 + 0.75f * Mathf.Exp(-t * 26)) * Mathf.Pow(1 - t * 0.93f, 0.85f);
        Vector3 On(float t) { var f = Mathf.Clamp(t, 0, 1) * parts; var i = Mathf.Min(parts - 1, (int)f); return trunk[i].Lerp(trunk[i + 1], f - i); }
        shape.Wood.Limb(trunk, Trunk, 8, (int)kind, Flex, 0);
        shape.Mid.Limb(new[] { trunk[0], trunk[1], trunk[4], trunk[parts] }, (t) => Trunk(t < 0.2f ? 0 : t < 0.5f ? 0.11f : t < 0.9f ? 0.44f : 1), 5, (int)kind, Flex, 0, plain: true);

        // Where the sprays go: round the outline by the golden angle, a few inside it, each shaken.
        var ends = new List<(Vector3 At, float R)>();
        for (var i = 0; i < sprays; i++)
        {
            var t = 0.06f + 0.9f * (i + 0.5f) / sprays;
            var inside = i % 5 == 4;
            var size = wide * spray * R(0.82, 1.2) * (inside ? 1.15f : 1);
            var edge = Mathf.Max(0, Outline(kind, t) * wide - size * 0.72f);
            var a = i * 2.39996f + R(-0.45, 0.45);
            var out_ = edge * (inside ? R(0.15, 0.5) : R(0.8, 1.06));
            var (sin, cos) = Mathf.SinCos(a);
            var p = On(low / (height * 0.84f) + 0.1f) with { Y = 0 };
            ends.Add((new Vector3(p.X + cos * out_, low + tall * t * 0.93f + R(-0.12, 0.12), p.Z + sin * out_), size));
        }

        // The limbs: each takes the sprays of its own quarter, and rises to them from the trunk.
        var limbs = new List<List<Vector3>>();
        var count = kind == TreeKind.Birch ? 11 : 9;
        for (var i = 0; i < count; i++)
        {
            var share = (i + 0.5f) / count;
            var a = i * 2.39996f + R(-0.3, 0.3);
            var start = Mathf.Lerp(from * 0.92f, 0.86f, share * share * 0.55f + share * 0.45f);
            var foot = On(start);
            var up = kind == TreeKind.Birch ? 0.62f : kind == TreeKind.Oak ? 0.34f : 0.5f;
            var t = Mathf.Clamp((start * 0.84f * height - low) / tall + up * 0.45f, 0.12f, 0.95f);
            var reach = Outline(kind, t) * wide * R(0.62, 0.8);
            var (sin, cos) = Mathf.SinCos(a);
            var tip = foot with { Y = low + tall * t } + new Vector3(cos, 0, sin) * reach;
            var elbow = foot.Lerp(tip, 0.45f) + new Vector3(0, kind == TreeKind.Birch ? 0.18f : -0.1f, 0) * tall * 0.3f + new Vector3(R(-1, 1), 0, R(-1, 1)) * 0.1f;
            var points = new List<Vector3>();
            for (var k = 0; k <= 5; k++) { var s = k / 5f; points.Add(foot.Lerp(elbow, s).Lerp(elbow.Lerp(tip, s), s)); }
            limbs.Add(points);
            var thick = Trunk(start) * 0.62f;
            shape.Wood.Limb(points, (s) => Mathf.Lerp(thick, 0.013f, Mathf.Pow(s, 0.7f)), 5, (int)kind, Flex, i / (float)count, i * 0.3f);
            shape.Mid.Limb(new[] { points[0], points[2], points[5] }, (s) => Mathf.Lerp(thick, 0.02f, s), 3, (int)kind, Flex, i / (float)count, i * 0.3f, plain: true);
        }

        var heart = On(0.5f) with { Y = low + tall * 0.42f };
        var n = 0;
        foreach (var (at, size) in ends)
        {
            // A twig from the nearest limb, or the trunk's top.
            var best = trunk[parts];
            var near = best.DistanceSquaredTo(at);
            foreach (var limb in limbs)
                for (var k = 1; k < limb.Count; k++)
                {
                    // (Boughs grow up and out, seldom down.)
                    var d = limb[k].DistanceSquaredTo(at) * (limb[k].Y > at.Y ? 2.2f : 1);
                    if (d < near) (near, best) = (d, limb[k]);
                }
            var phase = R(0, 1);
            var sag = kind == TreeKind.Birch ? 0.14f : 0.02f;
            var mid = best.Lerp(at, 0.55f) + new Vector3(0, sag * size * 3, 0);
            shape.Wood.Limb(new[] { best, mid, at + (at - mid) * 0.35f }, (s) => Mathf.Lerp(0.017f, 0.006f, s), 3, (int)kind, Flex, phase);
            for (var k = 0; k < 2; k++)
            {
                var foot = mid.Lerp(at, 0.3f + 0.4f * k);
                shape.Wood.Limb(new[] { foot, at + (Ball(ref dice) * 0.6f + new Vector3(0, 0.25f, 0)) * size }, (s) => Mathf.Lerp(0.009f, 0.004f, s), 3, (int)kind, Flex, phase);
            }

            var shade = R(0, 1);
            void Cards(FoliageMesh into, int number, float big, float depth)
            {
                for (var i = 0; i < number; i++)
                {
                    var way = Ball(ref dice);
                    way.Y = way.Y * 0.85f + 0.12f;
                    var spot = at + way * size * R(0.35, 1) * depth;
                    if (kind == TreeKind.Birch) spot.Y -= size * 0.25f * R(0, 1);
                    var from_ = (spot - heart) / new Vector3(wide, tall * 0.55f, wide);
                    var out_ = from_.Length();
                    // Little sky inside and below; all of it at the top.
                    var sky = Mathf.Clamp(0.12f + 0.75f * Mathf.SmoothStep(0.25f, 1.0f, out_) + 0.22f * from_.Y + 0.1f * way.Y, 0.06f, 1);
                    var light = (from_.Normalized() * 0.75f + way * 0.55f + new Vector3(0, 0.45f, 0)).Normalized();
                    var face = (way * 0.8f + Ball(ref dice) * 0.9f + new Vector3(0, 0.25f, 0)).Normalized();
                    var up = kind == TreeKind.Birch ? new Vector3(way.X * 0.4f, -1, way.Z * 0.4f) : (way + Ball(ref dice) * 0.6f);
                    into.Card(spot, up, face, card * big * R(0.8, 1.2), light, Flex(spot) + 0.08f, phase, sky, shade, (int)kind, R(0.004, 0.996));
                }
            }
            Cards(shape.Leaves, 15, 1, 1);
            Cards(shape.Mid, 5, 1.62f, 0.82f);
            if (n++ % 2 == 0) Cards(shape.Far, 2, 2.7f, 0.5f);
        }
        FarTrunk(shape.Far, (int)kind, girth * 1.25f, low + tall * 0.3f, heart);
        return shape;
    }

    /// <summary>A far tree's trunk: two crossed strips of the leaf sheet's solid wood, so the tree is one surface.</summary>
    static void FarTrunk(FoliageMesh far, int kind, float girth, float top, Vector3 heart)
    {
        far.Strip(Vector3.Zero, new Vector3(heart.X, top, heart.Z), girth, kind);
    }

    static PlantShape Fir(long seed)
    {
        var shape = new PlantShape();
        var dice = new Dice(seed * 97 + 5);
        float R(double a, double b) => (float)dice.Range(a, b);
        var (h, c) = FloraPlan.Habit(TreeKind.Fir);
        float height = (float)h, wide = (float)c;
        const int kind = (int)TreeKind.Fir;
        float Flex(Vector3 p) { var up = Mathf.Clamp(p.Y / height, 0, 1); return up * up * 0.45f + new Vector2(p.X, p.Z).Length() * 0.1f; }
        var trunk = new List<Vector3> { Vector3.Zero, new(0, height * 0.15f, 0), new(R(-0.04, 0.04), height * 0.5f, R(-0.04, 0.04)), new(0, height * 0.97f, 0) };
        shape.Wood.Limb(trunk, (t) => Mathf.Lerp(0.13f, 0.012f, t), 7, kind, Flex, 0);
        shape.Mid.Limb(trunk, (t) => Mathf.Lerp(0.13f, 0.012f, t), 4, kind, Flex, 0, plain: true);
        const int whorls = 17;
        for (var w = 0; w < whorls; w++)
        {
            var t = w / (float)(whorls - 1);
            var y = height * (0.09f + 0.86f * Mathf.Pow(t, 0.92f));
            var reach = wide * Mathf.Pow(1 - t, 0.82f) * R(0.9, 1.08) + 0.1f;
            var boughs = Math.Max(4, (int)(10 - 6 * t));
            for (var b = 0; b < boughs; b++)
            {
                var a = b * Mathf.Tau / boughs + w * 0.9f + R(-0.2, 0.2);
                var (sin, cos) = Mathf.SinCos(a);
                var out_ = new Vector3(cos, 0, sin);
                var own = reach * R(0.82, 1.1);
                var drop = 0.34f - 0.55f * t;
                // Out and down, the tip turned up a little.
                Vector3 At(float s) => new Vector3(0, y, 0) + out_ * own * s + new Vector3(0, own * (-drop * s + 0.22f * s * s), 0);
                shape.Wood.Limb(new[] { At(0), At(0.5f), At(0.95f) }, (s) => Mathf.Lerp(0.02f, 0.006f, s), 3, kind, Flex, R(0, 1));
                var phase = R(0, 1);
                var shade = R(0, 1);
                void Bough(FoliageMesh into, int pieces, float big)
                {
                    for (var i = 0; i < pieces; i++)
                    {
                        var s = pieces == 1 ? 0.62f : Mathf.Lerp(0.34f, 0.88f, i / (float)(pieces - 1));
                        var along = (At(s + 0.1f) - At(s - 0.1f)).Normalized();
                        var size = Mathf.Clamp(own * 0.62f, 0.3f, 0.8f) * big;
                        var flat = (Vector3.Up + out_ * 0.25f + new Vector3(R(-1, 1), 0, R(-1, 1)) * 0.35f).Normalized();
                        var light = (out_ * 0.75f + new Vector3(0, 0.75f, 0)).Normalized();
                        var sky = Mathf.Clamp(0.2f + 0.75f * s + 0.15f * t, 0, 1);
                        into.Card(At(s) + new Vector3(0, 0.03f, 0), along, flat, size, light, Flex(At(s)), phase, sky, shade, kind, R(0.004, 0.996), 0.3f);
                        // One on its edge, hanging, for the look of it from the side.
                        if (i % 2 == 0) into.Card(At(s) - new Vector3(0, size * 0.16f, 0), along, Vector3.Up.Cross(along) + Ball(ref dice) * 0.3f, size * 0.9f, light, Flex(At(s)), phase, sky * 0.75f, shade, kind, R(0.004, 0.996), 0.3f);
                    }
                }
                Bough(shape.Leaves, 3, 1);
                Bough(shape.Mid, 1, 1.75f);
                if (w % 2 == 0 && (b % 2 == 0 || t > 0.4f)) Bough(shape.Far, 1, t > 0.4f ? 2f : 2.4f);
            }
        }
        shape.Mid.Card(new Vector3(0, height * 0.94f, 0), Vector3.Up, Vector3.Back, 0.5f, Vector3.Up, 0.4f, 0, 1, 0.5f, kind, 0.5f);
        for (var i = 0; i < 3; i++) shape.Leaves.Card(new Vector3(0, height * (0.965f - i * 0.04f), 0), Vector3.Up, new Vector3(Mathf.Cos(i * 1.1f), 0.1f, Mathf.Sin(i * 1.1f)), 0.42f, Vector3.Up, 0.45f, 0, 1, 0.5f, kind, 0.5f);
        FarTrunk(shape.Far, kind, 0.09f, height * 0.4f, Vector3.Zero);
        return shape;
    }

    /// <summary>A bush a metre across (scaled to its place): a dome of sprays over a dark heart.</summary>
    public static PlantShape Shrub(ShrubKind which, long seed)
    {
        var shape = new PlantShape();
        var dice = new Dice(seed * 97 + 40 + (int)which);
        float R(double a, double b) => (float)dice.Range(a, b);
        var kind = which switch { ShrubKind.Box => BoxKind, ShrubKind.Hydrangea => HydrangeaKind, _ => LooseKind };
        var tight = which == ShrubKind.Box;
        var tall = tight ? 1.0f : which == ShrubKind.Loose ? 1.25f : 1.05f;
        void Cards(FoliageMesh into, int number, float size)
        {
            for (var i = 0; i < number; i++)
            {
                var y = 1 - (i + 0.5f) / number * 1.12f;
                var a = i * 2.39996f + R(-0.3, 0.3);
                var r = Mathf.Sqrt(Mathf.Max(0, 1 - y * y));
                var way = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                var lump = tight ? R(0.92, 1.0) : R(0.72, 1.12) * (0.86f + 0.2f * Mathf.Sin(a * 3 + 1) * r);
                var at = new Vector3(way.X * lump, (way.Y * 0.5f + 0.5f) * tall * lump, way.Z * lump) * (1 - size * 0.3f) * new Vector3(1, 1, 1);
                at.Y = Mathf.Max(at.Y, size * 0.3f);
                var face = (way + Ball(ref dice) * (tight ? 0.35f : 0.7f)).Normalized();
                var up = tight ? Ball(ref dice) : way + Vector3.Up * 0.6f;
                into.Card(at, up, face, size * R(0.85, 1.15), (way + Vector3.Up * 0.25f).Normalized(), 0.05f + 0.12f * at.Y, a % 1, Mathf.Clamp(0.42f + 0.5f * way.Y + 0.2f, 0.15f, 1), R(0, 1), kind, R(0.004, 0.996), 0.35f);
            }
        }
        Cards(shape.Leaves, tight ? 84 : 92, tight ? 0.52f : 0.6f);
        Cards(shape.Mid, 26, tight ? 0.92f : 1.0f);
        Cards(shape.Far, 9, 1.5f);
        foreach (var into in new[] { shape.Leaves, shape.Mid }) into.Heart(new Vector3(-0.3f, 0.02f, -0.3f), new Vector3(0.3f, tall * 0.5f, 0.3f), kind, 0f);
        return shape;
    }

    /// <summary>A metre and a half of clipped hedge along x, on the ground, of the plan's height and depth.</summary>
    public const float HedgePiece = 1.5f;
    public static PlantShape Hedge(long seed)
    {
        var shape = new PlantShape();
        var dice = new Dice(seed * 97 + 60);
        float R(double a, double b) => (float)dice.Range(a, b);
        const float high = 0.82f, deep = (float)FloraPlan.HedgeDepth, half = HedgePiece / 2;
        void Cards(FoliageMesh into, float pitch, float size)
        {
            void Face(Vector3 origin, Vector3 u, float lu, Vector3 v, float lv, Vector3 n, float shadeLow)
            {
                int nu = Math.Max(1, Mathf.RoundToInt(lu / pitch)), nv = Math.Max(1, Mathf.RoundToInt(lv / pitch));
                for (var i = 0; i < nu; i++)
                    for (var j = 0; j < nv; j++)
                    {
                        float a = (i + 0.5f + R(-0.3, 0.3)) / nu, b = (j + 0.5f + R(-0.3, 0.3)) / nv;
                        var at = origin + u * lu * a + v * lv * b + n * R(-0.035, 0.015);
                        var sky = Mathf.Lerp(shadeLow, 1, n.Y > 0.5f ? 1 : b * b * 0.8f + 0.15f) * R(0.85, 1);
                        into.Card(at, Ball(ref dice), (n + Ball(ref dice) * 0.42f).Normalized(), size * R(0.85, 1.15), (n + Vector3.Up * 0.3f).Normalized(), 0.03f + 0.06f * at.Y, R(0, 1), sky, R(0, 1), HedgeKind, R(0.004, 0.996), 0.25f);
                    }
            }
            Face(new Vector3(-half, 0.02f, deep / 2), Vector3.Right, HedgePiece, Vector3.Up, high, Vector3.Back, 0.3f);
            Face(new Vector3(-half, 0.02f, -deep / 2), Vector3.Right, HedgePiece, Vector3.Up, high, Vector3.Forward, 0.3f);
            Face(new Vector3(-half, high, -deep / 2), Vector3.Right, HedgePiece, Vector3.Back, deep, Vector3.Up, 1);
            foreach (var end in new[] { -1f, 1f }) Face(new Vector3(end * half, 0.02f, -deep / 2), Vector3.Back, deep, Vector3.Up, high, new Vector3(end, 0, 0), 0.3f);
        }
        Cards(shape.Leaves, 0.17f, 0.3f);
        Cards(shape.Mid, 0.25f, 0.42f);
        Cards(shape.Far, 0.4f, 0.62f);
        foreach (var into in new[] { shape.Leaves, shape.Mid, shape.Far }) into.Heart(new Vector3(-half + 0.03f, 0, -deep / 2 + 0.06f), new Vector3(half - 0.03f, high - 0.06f, deep / 2 - 0.06f), HedgeKind, 0f);
        return shape;
    }
}
