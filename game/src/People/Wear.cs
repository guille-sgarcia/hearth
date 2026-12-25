using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Things worn on the body that are not cloth (wear/): glasses on the face, earrings at the lobes and
/// a necklace round the base of the neck. Made as metal (or pearl, or tinted glass) round the
/// person's own measurements: glasses sit on the bridge in front of the eyes with their temples back
/// to the ears; a lobe is found from its landmark and the ear's lowest point; a necklace lies on the
/// skin round the neck (searched out from the neck's axis), lower at the front. Glasses and
/// earrings ride the head; a necklace the skin under it.
/// </summary>
public static partial class Wear
{
    /// <summary>A small mesh being built (Godot winding).</summary>
    sealed class Build
    {
        public readonly List<Vector3> P = new(), N = new();
        public readonly List<int> I = new();

        public void Sphere(Vector3 c, Vector3 r, int rings = 8, int sides = 12)
        {
            int start = P.Count;
            for (int i = 0; i <= rings; i++)
            {
                float v = MathF.PI * i / rings;
                for (int j = 0; j <= sides; j++)
                {
                    float u = 2 * MathF.PI * j / sides;
                    var n = new Vector3(MathF.Sin(v) * MathF.Cos(u), MathF.Cos(v), MathF.Sin(v) * MathF.Sin(u));
                    P.Add(c + n * r);
                    N.Add(new Vector3(n.X / r.X, n.Y / r.Y, n.Z / r.Z).Normalized());
                }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * (sides + 1) + j, b = a + 1, cc = a + sides + 1, d = cc + 1;
                    // (Outward in Godot's clockwise winding.)
                    I.AddRange([a, cc, b, b, cc, d]);
                }
        }

        /// <summary>A flat disc filling a closed outline (a lens), facing +z, two-sided by its material.</summary>
        public void Disc(IReadOnlyList<Vector3> outline)
        {
            var c = Vector3.Zero;
            foreach (var p in outline) c += p / outline.Count;
            int start = P.Count;
            P.Add(c); N.Add(Vector3.Back);
            foreach (var p in outline) { P.Add(p); N.Add(Vector3.Back); }
            for (int k = 0; k < outline.Count; k++) I.AddRange([start, start + 1 + (k + 1) % outline.Count, start + 1 + k]);
        }

        public void Take(Outfit.Tubes t)
        {
            int at = P.Count;
            P.AddRange(t.Positions); N.AddRange(t.Normals);
            foreach (var i in t.Indices) I.Add(i + at);
        }

        /// <summary>Which point of the skin the vertices up to a count go with, for a piece that rides the face.</summary>
        readonly List<(int Upto, int V)> _with = new();
        /// <summary>What was added since the last call moves with this point of the skin.</summary>
        public void With(int v) => _with.Add((P.Count, v));

        /// <summary>A round wire: its middle, two square directions in its plane, its radius and the wire's; <paramref name="from"/>..<paramref name="to"/> of a turn from the first direction.</summary>
        public void Ring(Vector3 c, Vector3 u, Vector3 w, float r, float wire, float from = 0, float to = 1)
        {
            bool closed = to - from >= 1;
            int n = Math.Max(8, (int)((to - from) * 28));
            var path = new List<Vector3>();
            for (int k = 0; k < (closed ? n : n + 1); k++)
            {
                float a = MathF.Tau * (from + (to - from) * k / n);
                path.Add(c + (u * MathF.Cos(a) + w * MathF.Sin(a)) * r);
            }
            var t = new Outfit.Tubes();
            t.Add(path, _ => wire, u.Cross(w).Normalized(), closed, 8);
            Take(t);
        }

        public SkinnedPiece Piece(string name, Func<Material> material, int bone, SkinWeigher? weigher = null)
        {
            int n = P.Count;
            var verts = P.ToArray(); var normals = N.ToArray(); var index = I.ToArray();
            var bones = new int[n * 4]; var weights = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                if (weigher is not null) weigher.Weigh(verts[v].X, verts[v].Y, verts[v].Z, bones, weights, v * 4);
                else { bones[v * 4] = bone; weights[v * 4] = 1; }
            }
            int[]? follow = null;
            if (_with.Count > 0)
            {
                follow = new int[n];
                int at = 0;
                foreach (var (upto, v) in _with) while (at < upto) follow[at++] = v;
                while (at < n) follow[at++] = _with[^1].V;
            }
            return new SkinnedPiece(name, new MeshData { Verts = verts, Normals = normals, Index = index, Bones = bones, Weights = weights, Follow = follow }, material);
        }
    }

    // (Not all metal: with little round it to reflect, indoors or on a creator tile, pure metal is black.)
    static Func<Material> Metal(Color c, float roughness = 0.3f) => () => new StandardMaterial3D { AlbedoColor = c, Metallic = 0.6f, Roughness = roughness };

    public static void Make(ShapedPerson person, Dressing d)
    {
        var look = person.Look;
        Glasses(person, d, look);
        Earrings(person, d, look);
        Piercings(person, d, look);
        Necklace(person, d, look);
    }

    // ---------------------------------------------------------------- glasses

    static void Glasses(ShapedPerson person, Dressing d, Appearance look)
    {
        string style = look.Text("glasses", "none");
        if (style == "none") return;
        var asset = person.Human.Asset; var P = person.Human.Positions;
        var eye = person.EyeL;
        float r = person.EyeRadius;
        // The frame's plane: in front of the eyes, clear of the brow and the lashes.
        float front = eye.Z + r + 0.011f;
        // The head's side at the eyes, and how far back the ears are.
        float side = 0, earZ = eye.Z - 0.08f;
        for (int v = 0; v < asset.Welded; v++)
        {
            float y = P[v * 3 + 1];
            if (MathF.Abs(y - eye.Y) < 0.01f && P[v * 3 + 2] > eye.Z - 0.06f && P[v * 3 + 2] < eye.Z) side = MathF.Max(side, MathF.Abs(P[v * 3]));
        }
        if (asset.Landmarks.TryGetValue("earLobeL", out var lobe) && lobe.Length > 0)
        {
            float z = 0; foreach (var v in lobe) z += P[v * 3 + 2] / lobe.Length;
            earZ = z + 0.012f;
        }
        side = MathF.Max(side + 0.004f, MathF.Abs(eye.X) + 0.035f);
        // Each lens's outline about its centre (x outward), by style.
        float w = style == "aviator" ? 0.026f : style == "round" ? 0.0215f : 0.025f, h = style == "rect" ? 0.0175f : style == "round" ? 0.0215f : 0.02f;
        Vector2 Outline(float t)
        {
            float a = t * 2 * MathF.PI;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            switch (style)
            {
                case "round": return new Vector2(c * w, s * h);
                case "rect":
                {
                    // A rounded rectangle (a superellipse).
                    float p = 0.3f;
                    return new Vector2(MathF.Sign(c) * MathF.Pow(MathF.Abs(c), p) * w, MathF.Sign(s) * MathF.Pow(MathF.Abs(s), p) * h);
                }
                case "cat":
                {
                    // Lifted to a point at the outer top corner.
                    float p = 0.55f;
                    var q = new Vector2(MathF.Sign(c) * MathF.Pow(MathF.Abs(c), p) * w, MathF.Sign(s) * MathF.Pow(MathF.Abs(s), p) * h * (s < 0 ? 0.85f : 1));
                    float lift = MathF.Max(0, c) * MathF.Max(0, s);
                    return q + new Vector2(0.004f, 0.007f) * lift * lift;
                }
                default:
                {
                    // Aviator: a teardrop, straight across the top, deepest toward the inner bottom.
                    float p = 0.6f;
                    var q = new Vector2(MathF.Sign(c) * MathF.Pow(MathF.Abs(c), p) * w, MathF.Sign(s) * MathF.Pow(MathF.Abs(s), p) * h);
                    if (s < 0) q.Y *= 1.15f + 0.25f * (-c);
                    else q.Y *= 0.85f;
                    return q;
                }
            }
        }
        var frameColor = Hex.Linear(look.Text("glassesColor", "#1f1d22"));
        var tint = Hex.Linear(look.Text("lensTint", "#a8b8c8"));
        float shade = (float)(look.Slider("lensShade") ?? 0);
        var frame = new Outfit.Tubes();
        var lenses = new Build();
        float thick = style == "aviator" ? 0.0011f : 0.0019f;
        foreach (float s in new[] { 1f, -1f })
        {
            var c = new Vector3(s * MathF.Abs(eye.X), eye.Y - 0.002f, front);
            var rim = new List<Vector3>();
            const int n = 40;
            for (int k = 0; k < n; k++)
            {
                var q = Outline(k / (float)n);
                // (Curved a little round the face: the outer side sits further back.)
                rim.Add(c + new Vector3(s * q.X, q.Y, -0.006f * MathF.Max(0, q.X / w) * MathF.Max(0, q.X / w)));
            }
            frame.Add(rim, _ => thick, Vector3.Back, true, 8);
            var glass = new List<Vector3>();
            foreach (var p in rim) glass.Add(c + (p - c) * 0.97f + new Vector3(0, 0, -0.0006f));
            lenses.Disc(glass);
            // The temple: from the frame's outer edge back along the side of the head to over the ear.
            var hinge = c + new Vector3(s * w, h * 0.45f, -0.004f);
            var temple = new List<Vector3> { hinge };
            for (int k = 1; k <= 8; k++)
            {
                float t = k / 8f;
                temple.Add(new Vector3(s * (MathF.Abs(hinge.X) + (side - MathF.Abs(hinge.X)) * MathF.Min(1, t * 2.5f)), hinge.Y - 0.004f * t, hinge.Z + (earZ - hinge.Z) * t));
            }
            temple.Add(temple[^1] + new Vector3(0, -0.012f, -0.008f));
            frame.Add(temple, _ => thick * 0.8f, Vector3.Up, false, 6);
        }
        // The bridge over the nose.
        float inner = MathF.Abs(eye.X) - w;
        var bridge = new List<Vector3>();
        for (int k = 0; k <= 8; k++)
        {
            float t = k / 8f;
            bridge.Add(new Vector3(-inner + 2 * inner * t, eye.Y + h * 0.2f + 0.003f * MathF.Sin(MathF.PI * t), front + 0.001f));
        }
        frame.Add(bridge, _ => thick, Vector3.Back, false, 6);
        if (style == "aviator")
        {
            // A second bar across the brow.
            var bar = new List<Vector3>();
            for (int k = 0; k <= 12; k++) { float t = k / 12f; bar.Add(new Vector3(-(inner + w * 1.4f) + 2 * (inner + w * 1.4f) * t, eye.Y + h * 0.75f, front + 0.0005f)); }
            frame.Add(bar, _ => thick, Vector3.Back, false, 6);
        }
        var fb = new Build(); fb.Take(frame);
        bool metal = style == "aviator";
        d.Add(fb.Piece("glasses", metal ? Metal(Hex.Linear("#c9ccd2"), 0.2f) : () => new StandardMaterial3D { AlbedoColor = frameColor, Roughness = 0.3f, Metallic = 0 }, Bone.Head));
        var lensColor = new Color(tint.R, tint.G, tint.B, 0.12f + 0.7f * shade);
        d.Add(lenses.Piece("lenses", () => new StandardMaterial3D
        {
            AlbedoColor = lensColor, Roughness = 0.05f, Metallic = 0.2f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel, MetallicSpecular = 0.9f,
        }, Bone.Head));
    }

    // ---------------------------------------------------------------- earrings

    /// <summary>Where a lobe is pierced (earrings.ts lobeSpot): about 6.5 mm above the lobe's lowest point, halfway through it.</summary>
    static (Vector3 hole, float outer)? Lobe(ShapedPerson person, int side)
    {
        var asset = person.Human.Asset; var P = person.Human.Positions;
        if (!asset.Landmarks.TryGetValue(side > 0 ? "earLobeL" : "earLobeR", out var lm) || lm.Length == 0) return null;
        var c = Vector3.Zero;
        foreach (var v in lm) c += new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) / lm.Length;
        float bottom = c.Y;
        for (int v = 0; v < asset.Welded; v++)
        {
            float x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
            if (x * side <= 0 || MathF.Abs(z - c.Z) > 0.012f || MathF.Abs(MathF.Abs(x) - MathF.Abs(c.X)) > 0.012f || MathF.Abs(y - c.Y) > 0.01f) continue; // (No lower: the hip is under the ear too.)
            bottom = MathF.Min(bottom, y);
        }
        float holeY = bottom + 0.0065f;
        float outer = float.MinValue, innerX = float.MaxValue, zs = 0; int n = 0;
        for (int v = 0; v < asset.Welded; v++)
        {
            float x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
            if (x * side <= 0 || MathF.Abs(y - holeY) > 0.0025f || MathF.Abs(z - c.Z) > 0.006f || MathF.Abs(MathF.Abs(x) - MathF.Abs(c.X)) > 0.012f) continue;
            outer = MathF.Max(outer, MathF.Abs(x)); innerX = MathF.Min(innerX, MathF.Abs(x)); zs += z; n++;
        }
        if (n == 0) return (new Vector3(c.X, holeY, c.Z), MathF.Abs(c.X));
        float z0 = (zs / n + c.Z) / 2;
        float mid = MathF.Max(innerX, outer - 0.003f);
        return (new Vector3(side * (outer + mid) / 2, holeY, z0), outer);
    }

    // ---------------------------------------------------------------- necklace

    static void Necklace(ShapedPerson person, Dressing d, Appearance look)
    {
        string item = look.Necklace;
        if (item == "none" || d.BodyField is null) return;
        var m = person.Plan.Marks;
        var body = d.BodyField;
        var colorHex = look.Text("necklaceColor");
        var gold = Hex.Linear(colorHex != "" ? colorHex : "#d4b26a");
        // The path: round the base of the neck, dropping to a low point at the front, laid on the skin.
        var nb = m.NeckBase;
        const int n = 72;
        var path = new List<Vector3>();
        float drop = item == "pearls" ? 0.035f : 0.05f;
        for (int k = 0; k < n; k++)
        {
            float a = 2 * MathF.PI * k / n;
            float frontness = MathF.Pow(MathF.Max(0, MathF.Cos(a)), 2);
            float y = nb.Y + 0.008f - drop * frontness - 0.012f * (1 - MathF.Abs(MathF.Cos(a)));
            var dir = new Vector3(MathF.Sin(a), 0, MathF.Cos(a));
            float r = 0.02f;
            // Out from the neck's axis to the skin, then a little over it.
            while (r < 0.25f && body.Sample(nb.X + dir.X * r, y, nb.Z + dir.Z * r) < 0) r += 0.001f;
            path.Add(new Vector3(nb.X + dir.X * (r + 0.0015f), y, nb.Z + dir.Z * (r + 0.0015f)));
        }
        // (Smoothed round, so it lies as one curve over the collarbones.)
        for (int pass = 0; pass < 6; pass++)
        {
            var c = path.ToArray();
            for (int k = 0; k < n; k++) path[k] = (c[(k + n - 1) % n] + 2 * c[k] + c[(k + 1) % n]) / 4;
        }
        if (item == "pearls")
        {
            var pb = new Build();
            for (int k = 0; k < n; k += 1) pb.Sphere(path[k], Vector3.One * 0.0034f, 6, 8);
            d.Add(pb.Piece("necklace", () => new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.83f, 0.78f), Roughness = 0.18f, Metallic = 0, ClearcoatEnabled = true, Clearcoat = 0.6f }, Bone.Chest, d.Weigher));
            return;
        }
        var t = new Outfit.Tubes();
        t.Add(path, _ => 0.0008f, Vector3.Up, true, 6);
        var b = new Build();
        b.Take(t);
        if (item == "pendant")
        {
            // A small drop hanging at the front from the chain's low point.
            var low = path[0];
            b.Sphere(low + new Vector3(0, -0.009f, 0.0025f), new Vector3(0.0045f, 0.0065f, 0.002f));
            var bail = new Outfit.Tubes();
            bail.Add([low, low + new Vector3(0, -0.003f, 0.0015f)], _ => 0.0009f, Vector3.Back, false, 6);
            b.Take(bail);
        }
        d.Add(b.Piece("necklace", Metal(gold), Bone.Chest, d.Weigher));
    }
}
