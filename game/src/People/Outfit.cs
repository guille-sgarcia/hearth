using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Clothes are cut from the body they are worn on (outfit.ts): the body's own field is pushed out
/// by the cloth's thickness and kept only inside the garment's outline, then meshed and its cut
/// edges made crisp. Every top of the web build (tee, tank, sweater, cropped V over a collared layer,
/// open cardigan over a scoop top, shirt with a sewn collar, hoodie with its hood rolled down and
/// cords, dress swaying on hem bones) and bottom (jeans, trousers, shorts, leggings, skirt, mini),
/// belts drawn by the cloth material with a metal buckle. Seams and prints live on the cloth material.
/// </summary>
public static class Outfit
{
    /// <summary>A bath towel wrapped round: from under the arms (a grown man's from the waist) to above the knee. No style of the wardrobe's: worn between the clothes and the water.</summary>
    public const string TOWEL = "towel";
    /// <summary>One piece that hangs from the body like a dress.</summary>
    public static bool Gown(string top) => top is "dress" or TOWEL;

    /// <summary>How far a hoodie's cords hang.</summary>
    const float CordLength = 0.13f;

    /// <summary>The body field's cell (BODY_CELL).</summary>
    public const float BodyCell = 0.008f;

    static float Step(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    delegate float Fn(float x, float y, float z);
    delegate PaintInk Paint(float x, float y, float z);
    internal delegate void WeighFn(float x, float y, float z, int[] bones, float[] weights, int o);

    sealed class CutOf { public required Field Shell; public required Fn Outline; }

    public static void Cut(ShapedPerson person, Dressing d)
    {
        var look = person.Look;
        var m = person.Plan.Marks;
        if (d.SoftField is null) BodyFields.For(person, d);
        var body = d.SoftField!;
        var weigher = d.Weigher!;

        float sin = MathF.Sin(m.ArmAngle), cos = MathF.Cos(m.ArmAngle);
        float sx = m.Shoulder.X, shoulderJointY = m.Shoulder.Y, sz = m.Shoulder.Z;
        float sy = m.ShoulderY;
        float armLength = new Vector2(m.Elbow.X - sx, m.Elbow.Y - shoulderJointY).Length() + new Vector2(m.Wrist.X - m.Elbow.X, m.Wrist.Y - m.Elbow.Y).Length();
        (float along, float radial) Arm(float x, float y, float z)
        {
            float dx = MathF.Abs(x) - sx, dy = y - shoulderJointY, dz = z - sz;
            float along = dx * sin - dy * cos;
            return (along, MathF.Sqrt(MathF.Max(0, dx * dx + dy * dy + dz * dz - along * along)));
        }
        float armGrow = MathF.Max(0, 0.022f * ((float)(look.Slider("upperArmFat") ?? 0.5) - 0.5f) + 0.017f * ((float)(look.Slider("upperArmMuscle") ?? 0.5) - 0.5f));
        float tube = 0.066f + 0.02f * MathF.Max(m.Fat, 0) + armGrow * 1.2f;
        float ArmZone(float x, float y, float z)
        {
            var (along, radial) = Arm(x, y, z);
            return MathF.Max(radial - tube, -(along + 0.004f));
        }

        // (The top and the bottom are cut side by side: these are shared under a lock.)
        var cuts = new System.Collections.Concurrent.ConcurrentDictionary<Field, CutOf>();
        var covers = new List<Fn>();
        void Cover(Fn outline) { lock (covers) covers.Add(outline); }

        Field CutCloth(Fn thick, Fn outline, (Shape shape, float k, bool inside)[] extras, float lo, float hi, float hem = 0.004f, float bridge = 0,
            Func<float, float, float, float, float>? drape = null)
        {
            var f = body.Slice(lo - 0.04f, hi + 0.04f);
            f.Map((dd, x, y, z) => (drape?.Invoke(dd, x, y, z) ?? dd) - thick(x, y, z), 0.08f);
            foreach (var e in extras) if (e.inside) f.Apply(e.shape, "add", e.k);
            if (bridge > 0) BridgeChest(f, bridge, 3);
            var shell = f.Clone();
            f.Map((dd, x, y, z) => Field.Smax(dd, outline(x, y, z), hem), 0.05f);
            foreach (var e in extras) if (!e.inside) f.Apply(e.shape, "add", e.k);
            cuts[f] = new CutOf { Shell = shell, Outline = outline };
            return f;
        }

        // Cloth over the chest is stretched across it: it bridges the hollow between the breasts
        // and falls from the fullest point instead of tucking under it.
        void BridgeChest(Field f, float fall, int passes)
        {
            int nx = f.Nx, ny = f.Ny, nz = f.Nz; float cell = f.Cell, ox = f.Ox, oy = f.Oy, oz = f.Oz; var data = f.Data;
            int sxy = nx * ny;
            float yLo = MathF.Max(m.WaistY - 0.03f, m.RibY - 0.16f), yHi = sy - 0.06f, zLo = -0.01f, xHi = m.ChestHalf * 0.92f;
            int j0 = Math.Max(1, (int)MathF.Ceiling((yLo - oy) / cell)), j1 = Math.Min(ny - 2, (int)MathF.Floor((yHi - oy) / cell));
            int k0 = Math.Max(1, (int)MathF.Ceiling((zLo - oz) / cell)), k1 = nz - 2;
            int i0 = Math.Max(1, (int)MathF.Ceiling((-xHi - ox) / cell)), i1 = Math.Min(nx - 2, (int)MathF.Floor((xHi - ox) / cell));
            if (j0 >= j1 || i0 >= i1) return;
            var tmp = new float[data.Length];
            void Smooth(int n)
            {
                for (int pass = 0; pass < n; pass++)
                {
                    Array.Copy(data, tmp, data.Length);
                    for (int k = k0; k <= k1; k++)
                        for (int j = j0; j <= j1; j++)
                            for (int i = i0; i <= i1; i++)
                            {
                                int at = i + j * nx + k * sxy;
                                float dd = tmp[at];
                                if (dd > 0.03f) continue;
                                float avg = (tmp[at - 1] + tmp[at + 1] + tmp[at - nx] + tmp[at + nx] + tmp[at - sxy] + tmp[at + sxy] + 2 * dd) / 8;
                                float x = ox + i * cell, y = oy + j * cell;
                                float w = Step(xHi, xHi - 0.03f, MathF.Abs(x)) * Step(yLo, yLo + 0.04f, y) * Step(yHi, yHi - 0.04f, y);
                                data[at] = dd + (avg - dd) * w;
                            }
                }
            }
            Smooth(passes);
            float across = 0.4f * cell;
            var downAt = new float[ny];
            for (int j = 0; j < ny; j++) downAt[j] = cell * (fall + (1.4f - fall) * Step(m.WaistY, m.HipY + 0.02f, oy + j * cell));
            int mid = (int)MathF.Round(-ox / cell);
            for (int k = k0; k <= k1; k++)
                for (int j = j0; j <= j1; j++)
                {
                    int row = j * nx + k * sxy;
                    for (int i = i0 + 1; i <= mid; i++) data[row + i] = MathF.Min(data[row + i], data[row + i - 1] + across);
                    for (int i = i1 - 1; i >= mid; i--) data[row + i] = MathF.Min(data[row + i], data[row + i + 1] + across);
                }
            for (int k = k0; k <= k1; k++)
                for (int i = i0; i <= i1; i++)
                    for (int j = j1 - 1; j >= 1; j--)
                    {
                        int at = i + j * nx + k * sxy;
                        data[at] = MathF.Min(data[at], data[at + nx] + downAt[j]);
                    }
            Smooth(4);
        }

        WeighFn skinWeigh = (x, y, z, b, w, o) => weigher.Weigh(x, y, z, b, w, o);
        // (The hood and its cords lie on the shoulders: they ride the chest, not the head turning above.)
        WeighFn chestHeld = (x, y, z, b, w, o) =>
        {
            weigher.Weigh(x, y, z, b, w, o);
            for (int i = 0; i < 4; i++) if (b[o + i] is Bone.Head or Bone.Neck) b[o + i] = Bone.Chest;
        };

        // What hangs loose from the top: laid out before anything is cut, so its bones are always the first of the clothes'.
        Dangles? loose = null;

        // The cloth's colours are a palette on the material (top, bottom, accent): the paint is inks on it.
        var palette = LookPalette.Cloth(look.Top, look.Bottom, look.TopAccent);
        Func<Material> Paletted(Func<Material> material) => () =>
        {
            var mat = material();
            if (mat is ShaderMaterial sm) Materials.SetCloth(sm, palette);
            return mat;
        };
        void Repaint(Material mat, Appearance l)
        {
            if (mat is not ShaderMaterial sm) return;
            Materials.SetCloth(sm, LookPalette.Cloth(l.Top, l.Bottom, l.TopAccent));
            Surfaces.Fabric.Print(sm, l.Print);
        }

        void Piece(string name, Surface surface, Paint paint, Func<Material> material, WeighFn? weights = null)
        {
            using var lap = Prof.Lap("garment paint+weigh");
            d.Add(new SkinnedPiece(name, Mesh(surface, paint, weights ?? skinWeigh), Paletted(material)) { Recolour = Repaint });
        }

        // (No garment here is a glove: a loose part the hands would carry is the outline having caught one.)
        bool OnHand(Vector3 p)
        {
            var b = new int[4]; var w = new float[4];
            weigher.Weigh(p.X, p.Y, p.Z, b, w, 0);
            float hand = 0;
            for (int k = 0; k < 4; k++) if (b[k] is Bone.HandL or Bone.HandR) hand += w[k];
            return hand > 0.5f;
        }

        // What is worn below goes up under the top to the waist, and nobody sees it there. Seated or bent the two fold each their own way, and it
        // came out through the top at the hip: past a finger's breadth over the top's hem it is not drawn. (In an open front, past the hem of the shirt worn under it.)
        Surface UnderTop(Surface s)
        {
            if (look.TopStyle is "croptop" or "dress") return s;
            float from = m.HipY + (look.BottomStyle is "mini" or "skirt" ? 0.08f : look.TopStyle is "tee" or "tank" ? 0.012f : -0.03f) + 0.003f;
            bool open = look.TopStyle == "cardigan"; var P = s.Positions;
            float From(int v) => open && P[v * 3 + 2] > 0 && MathF.Abs(P[v * 3]) < 0.08f ? MathF.Max(from, m.HipY + 0.015f) : from; // (the shirt worn under it ends higher)
            bool Under(int v) => P[v * 3 + 1] > From(v);
            var map = new int[P.Length / 3]; Array.Fill(map, -1); var at = new List<float>(); var way = new List<float>(); var index = new List<int>();
            for (int t = 0; t < s.Indices.Length; t += 3)
            {
                if (Under(s.Indices[t]) && Under(s.Indices[t + 1]) && Under(s.Indices[t + 2])) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = s.Indices[t + k];
                    if (map[v] < 0) { map[v] = at.Count / 3; float tuck = 0.007f * Step(From(v) - 0.006f, From(v) + 0.002f, P[v * 3 + 1]); for (int i = 0; i < 3; i++) { at.Add(P[v * 3 + i] - s.Normals[v * 3 + i] * tuck); way.Add(s.Normals[v * 3 + i]); } } // (what is left of it goes in under the hem)
                    index.Add(map[v]);
                }
            }
            return new Surface { Positions = at.ToArray(), Normals = way.ToArray(), Indices = index.ToArray() };
        }

        void Garment(string name, Field f, Paint paint, float roughness, string weave, WeighFn? weights = null, Materials.Band? band = null, float? openAt = null, TopSpec? top = null)
        {
            var surface = f.Mesh();
            if (cuts.TryGetValue(f, out var cut)) surface = Field.CrispEdges(surface, cut.Shell, (x, y, z) => cut.Outline(x, y, z), f);
            surface = Field.DropCrumbs(surface);
            surface = Field.DropStrays(surface, OnHand);
            if (openAt is { } end) surface = OpenHem(surface, end);
            if (top is null && name is "skirt" or "mini" or "jeans" or "trousers" or "shorts" or "leggings") surface = UnderTop(surface);
            Piece(name, surface, paint, () =>
            {
                var cloth = Materials.Cloth(roughness, weave, openAt is not null, band);
                Surfaces.Seams.Sew((ShaderMaterial)cloth, name, surface.Positions, m);
                Surfaces.Fabric.Cut((ShaderMaterial)cloth, name, m, look.Print, top?.Hem ?? 0, top?.Sleeve ?? 0);
                return cloth;
            }, weights);
            d.AddSolid(f);
        }

        var topC = PaintInk.Slot(LookPalette.TOP);
        var bottomC = PaintInk.Slot(LookPalette.BOTTOM);
        var accent = PaintInk.Slot(LookPalette.ACCENT);
        static PaintInk Shade(PaintInk c, float by) => c * by;

        // ---------------------------------------------------------------- tops
        string style = look.TopStyle;
        bool styled = PlayLook.On;
        bool fem = m.Feminine;
        float collarTop = MathF.Min(sy + 0.07f, m.HeadPivot.Y - 0.075f);
        // Collar flaps and the hood are set from the base of the neck.
        float nyy = m.NeckBase.Y - 0.012f;
        float nzz = m.NeckBase.Z;
        var crew = Field.Ellipsoid(new Vector3(0, sy + 0.058f, nzz + 0.018f), new Vector3(m.NeckRadius + 0.026f, 0.058f, m.NeckRadius + 0.03f));
        var scoop = Field.Ellipsoid(new Vector3(0, sy + 0.04f, nzz + 0.064f), new Vector3(m.NeckRadius + 0.036f, 0.085f, 0.085f));
        var vee = Field.Box(new Vector3(0, sy + 0.05f, nzz + 0.114f), new Vector3(0.062f, 0.062f, 0.1f), 0, new Vector3(0, 0, MathF.PI / 4));
        bool skirted = look.BottomStyle is "mini" or "skirt";
        // (Over a skirt a top ends at the waist, above the crease of the lap: at the hips, the lap rose past its hem in two wedges as she sat.)
        float hemHip = skirted ? m.HipY + 0.08f : m.HipY + 0.012f, hemLow = skirted ? m.HipY + 0.08f : m.HipY - 0.03f, hemCrop = m.WaistY + 0.035f;
        float Armhole(float x, float y, float z)
        {
            float dx = (MathF.Abs(x) - (sx + 0.012f)) / 0.058f, dy = (y - (sy - 0.035f)) / 0.09f, dz = (z - sz) / 0.1f;
            return (MathF.Sqrt(dx * dx + dy * dy + dz * dz) - 1) * 0.058f;
        }

        // Half the opening of an open front: its edges fall apart toward the hem.
        float Apart(float y, float hem) => (styled ? 0.044f : 0.02f) + 0.045f * Step(sy - 0.1f, sy + 0.06f, y) + 0.012f * Step(hem + 0.2f, hem, y);

        Field MakeTop(TopSpec spec, Action<Field>? before = null)
        {
            bool sleeveless = spec.Sleeve <= 0;
            float hem = spec.Hem, sleeve = spec.Sleeve, thickness = spec.Thick;
            var neck = spec.Neck;
            float Outline(float x, float y, float z) => Within(x, y, z, 0);
            // (Over: how far the body's part and the sleeve reach past the seam between them. The skin is hidden under both as one: along the
            // seam it was drawn, and came through at the armpit of a raised arm.)
            float Within(float x, float y, float z, float over)
            {
                float zone = ArmZone(x, y, z);
                // (Under a short sleeve at the armpit only: further down, a bare arm beside the body is no part of it.)
                if (over > 0) over = sleeveless ? 0 : sleeve > 0.3f ? over : over * Step(0.105f, 0.06f, Arm(x, y, z).along);
                float dd = MathF.Max(hem - y, -zone - over);
                if (sleeveless) dd = MathF.Max(dd, -Armhole(x, y, z));
                else dd = MathF.Min(dd, MathF.Max(zone - over, Arm(x, y, z).along - sleeve));
                dd = Field.Smax(dd, y - collarTop, 0.012f);
                dd = Field.Smax(dd, Field.Smin(y - (sy + 0.035f), z - (nzz + m.NeckRadius * 0.8f), 0.012f), 0.012f);
                foreach (var hole in neck) dd = MathF.Max(dd, -hole.Dist(x, y, z));
                // (A shirt worn under an open front is only what shows in the opening and three centimetres under its edges: with the arm raised its
                // sides came out through the cloth over it, at the armpit last.)
                if (spec.Inner) dd = MathF.Max(dd, MathF.Max(-z, MathF.Abs(x) - Apart(y, hemLow) - 0.03f));
                if (spec.OpenFront && z > 0) dd = MathF.Max(dd, Apart(y, hem) - MathF.Abs(x));
                return dd;
            }
            float Thick(float x, float y, float z)
            {
                float zone = ArmZone(x, y, z);
                float t = thickness * (zone < 0 ? 0.8f : 1);
                if (y > sy - 0.16f)
                {
                    float edge = 1;
                    foreach (var hole in neck) edge = MathF.Min(edge, hole.Dist(x, y, z));
                    t *= 0.45f + 0.55f * Step(0, 0.022f, edge);
                    t += 0.0015f * Step(0.0005f, 0.003f, edge) * Step(0.0135f, 0.0105f, edge);
                }
                if (spec.Loose > 0) t += spec.Loose * Step(m.RibY + 0.04f, m.WaistY - 0.02f, y) * (zone > 0 ? 1 : 0);
                bool inArm = zone < 0;
                if (inArm && !sleeveless && sleeve > 0.2f)
                {
                    float along = Arm(x, y, z).along;
                    float bend = MathF.Exp(-MathF.Pow(along - armLength * 0.52f, 2) / (2 * 0.05f * 0.05f));
                    float cuff = MathF.Exp(-MathF.Pow(along - sleeve + 0.05f, 2) / (2 * 0.035f * 0.035f));
                    // (Slack gathers in slanting, uneven folds, not in rings.)
                    float back = Math.Clamp((z - sz) / tube, -1, 1), up = Math.Clamp((MathF.Abs(x) - sx - along * sin) * cos / tube + (y - shoulderJointY + along * cos) * sin / tube, -1, 1);
                    float fold = MathF.Sin(along * 96 + back * 2.8f + up * 1.5f * MathF.Sin(along * 23 + 1)) * (0.6f + 0.4f * MathF.Sin(along * 31 + back * 2 - up * 3));
                    t += thickness * (thickness > 0.012f ? 0.2f : 0.3f) * fold * (bend + cuff * 0.8f);
                    if (styled) t += 0.009f * cuff * (1 + fold * 0.58f) + 0.004f * bend;
                }
                else if (inArm && !sleeveless && sleeve > 0)
                {
                    t += 0.0045f * Step(sleeve - 0.07f, sleeve, Arm(x, y, z).along);
                }
                else if (!inArm && thickness > 0.008f)
                {
                    float settle = MathF.Exp(-MathF.Pow(y - hem - 0.07f, 2) / (2 * 0.045f * 0.045f));
                    t += thickness * 0.3f * MathF.Sin(y * 120 + MathF.Sin(x * 26) * 2.2f + z * 14) * settle;
                    if (styled)
                    {
                        float gather = MathF.Sin((y - hem) * 78 + x * 14 + z * 19);
                        t += settle * (0.006f + 0.005f * gather);
                    }
                }
                if (spec.Band > 0)
                {
                    // Ribbed bands at the hem and the cuffs.
                    t += spec.Band * Step(hem + 0.034f, hem + 0.02f, y) * (zone > 0 ? 1 : 0);
                    if (!sleeveless && zone < 0) t += spec.Band * Step(sleeve - 0.034f, sleeve - 0.02f, Arm(x, y, z).along);
                }
                return t;
            }
            var extras = new List<(Shape, float, bool)>(spec.Extras);
            float drape = spec.Drape;
            if (drape > 0)
            {
                float half = (m.ChestFront + m.ChestBack) / 2 + thickness;
                float centre = (m.ChestFront - m.ChestBack) / 2;
                float wide = m.ChestHalf + thickness, waistWide = m.WaistHalf + thickness;
                (float, float, float, float, float) At(float t, float rx) => (hem + (m.RibY - hem) * t, rx, half * (0.86f + 0.1f * t), 0, centre * (0.7f + 0.3f * t));
                float Fall(float rx) => waistWide + (rx - waistWide) * drape;
                extras.Add((Field.Loft([At(-0.1f, Fall(wide * 0.98f)), At(0.3f, Fall(wide * 0.98f)), At(0.7f, Fall(wide)), At(1.0f, wide * 0.96f),
                    (m.RibY + 0.05f, wide * 0.8f, half * 0.7f, 0, centre * 0.6f)]), 0.02f, true));
            }
            float bridge = spec.Name is not ("tank" or "under") ? 0.34f - 0.22f * drape : 0;
            var field = CutCloth(Thick, Outline, extras.ToArray(), sleeveless ? hem : MathF.Min(hem, m.Wrist.Y - 0.05f), sy + 0.14f, 0.004f, bridge);
            before?.Invoke(field);
            var ribbed = Shade(spec.Color, 0.86f);
            Garment(spec.Name, field, (x, y, z) =>
            {
                var c = spec.Color;
                float zone = ArmZone(x, y, z);
                if (spec.Band > 0 && !styled)
                {
                    bool onHem = zone > 0 && y < hem + 0.03f;
                    bool onCuff = !sleeveless && zone < 0 && Arm(x, y, z).along > sleeve - 0.03f;
                    if (onHem || onCuff) c = ribbed;
                }
                float edge = 1;
                foreach (var hole in neck) edge = MathF.Min(edge, hole.Dist(x, y, z));
                if (edge < (styled ? 0.017f : 0.011f) && y > sy - 0.12f) c = spec.Trim;
                if (spec.Paint is { } paint) c = paint(x, y, z, c);
                // In the shade of a collar lying over it.
                if (spec.Shade is { } shade && y > sy - 0.09f) c = Shade(c, shade(x, y, z));
                return c;
            }, spec.Roughness, spec.Weave, spec.Weights, top: spec);
            Cover((x, y, z) => Within(x, y, z, 0.035f));
            return field;
        }

        /// <summary>
        /// A shirt collar: a stand round the neck and a fall turned down over it, ending in two points
        /// on the chest either side of the opening. Sheets laid round the neck's axis on the body and
        /// the cloth under it (a field at the body's cell is too coarse for cloth this thin). Gives the
        /// contact shade it casts on the cloth under it.
        /// </summary>
        Func<float, float, float, float> AddCollar(PaintInk color, Field[] under, float size, float standHeight = 1, float clear = 0, PaintInk? button = null)
        {
            var nb = m.NeckBase; var pv = m.HeadPivot;
            float ax = pv.X - nb.X, ay = pv.Y - nb.Y, az = pv.Z - nb.Z;
            (float cx, float cz) Centre(float y) => (nb.X + ax * (y - nb.Y) / ay, nb.Z + az * (y - nb.Y) / ay);
            float Reach(float a, float y, float skin, float cloth)
            {
                var (cx, cz) = Centre(y);
                float dx = MathF.Sin(a), dz = -MathF.Cos(a);
                bool Outside(float rr)
                {
                    float x = cx + dx * rr, z = cz + dz * rr;
                    if (body.Sample(x, y, z) < skin) return false;
                    foreach (var f in under)
                        if (y > f.Oy + f.Cell && y < f.Oy + (f.Ny - 2) * f.Cell && f.Sample(x, y, z) < cloth) return false;
                    return true;
                }
                float r = 0.01f;
                while (r < 0.2f && !Outside(r)) r += 0.002f;
                float lo = r - 0.002f, hi = r;
                for (int i = 0; i < 6; i++)
                {
                    float mid = (lo + hi) / 2;
                    if (Outside(mid)) hi = mid; else lo = mid;
                }
                return hi;
            }
            float gap = standHeight < 1 ? 0.1f : 0.035f;
            const int cols = 61;
            float Front(float a) => Step(MathF.PI * 0.5f, MathF.PI, MathF.Abs(a));
            float YBase(float a) => sy + 0.012f + 0.04f * MathF.Pow(1 - Front(a), 1.5f);
            float Stand(float a) => (0.026f - 0.006f * Front(a)) * standHeight;
            float Drop(float a) { float f = Front(a); return (0.012f + 0.016f * f * f + 0.045f * MathF.Pow(f, 12)) * size; }
            Vector3[] Ring(Func<int, (float a, float y, float r)> at)
            {
                var pts = new (float a, float y, float r)[cols];
                for (int i = 0; i < cols; i++) pts[i] = at(i);
                for (int pass = 0; pass < 3; pass++)
                    for (int i = 1; i < cols - 1; i++) pts[i].r = (pts[i - 1].r + 2 * pts[i].r + pts[i + 1].r) / 4;
                var row = new Vector3[cols];
                for (int i = 0; i < cols; i++)
                {
                    var (a, y, r) = pts[i];
                    var (cx, cz) = Centre(y);
                    row[i] = new Vector3(cx + MathF.Sin(a) * r, y, cz - MathF.Cos(a) * r);
                }
                return row;
            }
            float Angle(int i, float end) => -end + 2 * end * i / (cols - 1);
            var rows = new List<Vector3[]>();
            float standEnd = MathF.PI - gap;
            // Where the stand is sewn on: down to where the cloth under it is, a few millimetres into it.
            float Sewn(float a)
            {
                float from = YBase(a);
                if (standHeight < 1) return from;
                for (float y = from; y > from - 0.07f; y -= 0.003f)
                    if (Reach(a, y, 0.0035f, 0.0012f) > Reach(a, y, 0.0035f, -1) + 0.0015f) return MathF.Min(from, y - 0.004f);
                return from;
            }
            var sewnAt = new float[cols];
            System.Threading.Tasks.Parallel.For(0, cols, i => sewnAt[i] = Sewn(Angle(i, standEnd)));
            for (int v = 0; v <= 4; v++)
                rows.Add(Ring(i =>
                {
                    float a = Angle(i, standEnd), y0 = sewnAt[i], y = y0 + (YBase(a) + Stand(a) - y0) * v / 4;
                    return (a, y, Reach(a, y, 0.0035f, 0.0012f) + 0.0012f * (1 - v / 4f));
                }));
            // Over the fold and down: the fall, its front edge running out to the points.
            var top = rows[^1];
            for (int w = 1; w <= 10; w++)
            {
                float t = w / 10f;
                float end = standEnd - 0.16f * size * t;
                rows.Add(Ring(i =>
                {
                    float a = Angle(i, end);
                    float y0 = YBase(a) + Stand(a);
                    float y = y0 - (Stand(a) + Drop(a)) * (t < 0.15f ? t / 0.15f * 0.15f : t);
                    float lift = t < 0.15f ? 0.006f * MathF.Sin(t / 0.15f * MathF.PI * 0.5f) : 0.006f;
                    var (tcx, tcz) = Centre(top[i].Y);
                    float topR = new Vector2(top[i].X - tcx, top[i].Z - tcz).Length();
                    return (a, y, MathF.Max(Reach(a, y, 0.0075f, (standHeight < 1 ? 0.0028f : 0.0036f) + clear), topR + lift) + 0.006f * t * Front(a));
                }));
            }
            // A two-sided sheet: each quad faces out from the neck's axis (three.js winding here; Mesh turns it).
            int nRows = rows.Count;
            var P = new float[nRows * cols * 3];
            for (int r = 0; r < nRows; r++) for (int i = 0; i < cols; i++) { var p = rows[r][i]; int at = (r * cols + i) * 3; P[at] = p.X; P[at + 1] = p.Y; P[at + 2] = p.Z; }
            var index = new List<int>();
            for (int r = 0; r < nRows - 1; r++)
                for (int i = 0; i < cols - 1; i++)
                {
                    int a = r * cols + i, b = a + 1, c = a + cols, dd = c + 1;
                    float ex = P[b * 3] - P[a * 3], ey = P[b * 3 + 1] - P[a * 3 + 1], ez = P[b * 3 + 2] - P[a * 3 + 2];
                    float fx = P[c * 3] - P[a * 3], fy = P[c * 3 + 1] - P[a * 3 + 1], fz = P[c * 3 + 2] - P[a * 3 + 2];
                    float nx = ey * fz - ez * fy, nz = ex * fy - ey * fx;
                    var (cx, cz) = Centre(P[a * 3 + 1]);
                    if (nx * (P[a * 3] - cx) + nz * (P[a * 3 + 2] - cz) > 0) index.AddRange([a, b, c, b, dd, c]);
                    else index.AddRange([a, c, b, b, c, dd]);
                }
            var N = Normals(P, index);
            int fallFrom = 5 * cols, edgeRow = (nRows - 1) * cols;
            float Nearest(float x, float y, float z, int from, int to)
            {
                float best = 1;
                for (int v = from * 3; v < to * 3; v += 3)
                {
                    float dx = P[v] - x, dy = P[v + 1] - y, dz = P[v + 2] - z;
                    float d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 < best) best = d2;
                }
                return MathF.Sqrt(best);
            }
            var stitch = Shade(color, 0.88f);
            float buttonY = sy + 0.012f + Stand(MathF.PI) * 0.45f;
            Piece("collar", new Surface { Positions = P, Normals = N, Indices = index.ToArray() }, (x, y, z) =>
            {
                // A stitched line just in from the fall's edge, and the top button on the stand at the throat.
                if (MathF.Abs(Nearest(x, y, z, edgeRow, edgeRow + cols) - 0.004f) < 0.0012f) return stitch;
                if (button is { } bc && z > 0 && MathF.Abs(x) < 0.0055f && MathF.Abs(y - buttonY) < 0.005f) return bc;
                return color;
            }, () => Materials.Cloth(0.7f, "plain", true));
            // A contact shadow on the cloth round the fall's edge.
            int count = P.Length / 3;
            return (x, y, z) => 0.62f + 0.38f * Step(0.003f, 0.013f, Nearest(x, y, z, fallFrom, count));
        }

        // (Stopping short of the wrist joint, so no cuff is carried off by the hand.)
        float longSleeve = armLength - 0.03f;
        void Tops()
        {
            switch (style)
            {
                case "tee":
                    MakeTop(new TopSpec { Name = "tee", Thick = 0.0085f, Hem = hemHip, Sleeve = 0.125f, Neck = [crew], Color = topC, Trim = Shade(topC, 0.86f), Loose = 0.003f, Drape = fem ? 0.35f : 0.7f, Weave = "plain" });
                    break;
                case "tank":
                    MakeTop(new TopSpec { Name = "tank", Thick = 0.007f, Hem = hemHip, Sleeve = 0, Neck = [scoop], Color = topC, Trim = accent, Roughness = 0.8f });
                    break;
                case "sweater":
                    MakeTop(new TopSpec { Name = "sweater", Thick = 0.0095f, Hem = hemLow, Sleeve = longSleeve, Neck = [crew], Band = 0.003f, Color = topC, Trim = Shade(topC, 0.86f), Loose = 0.004f, Drape = 0.85f, Roughness = 0.95f });
                    break;
                case "croptop":
                {
                    // A cropped V-neck over a collared layer; only the collar's points show, flat over the V.
                    var under = MakeTop(new TopSpec { Name = "under", Thick = 0.0022f, Hem = sy - 0.13f, Sleeve = 0, Color = accent, Trim = accent, Weave = "plain",
                        Neck = [Field.Ellipsoid(new Vector3(0, sy + 0.058f, nzz + 0.018f), new Vector3(m.NeckRadius + 0.04f, 0.066f, m.NeckRadius + 0.044f))] });
                    var crop = new TopSpec { Name = "croptop", Thick = 0.009f, Hem = hemCrop, Sleeve = longSleeve, Neck = [crew, vee], Band = 0.003f, Color = topC, Trim = Shade(topC, 0.86f), Loose = 0.003f, Drape = 0.9f, Roughness = 0.95f };
                    MakeTop(crop, f => crop.Shade = AddCollar(accent, [under, f], styled ? 1.04f : 0.75f, 0.3f, 0.003f));
                    break;
                }
                case "cardigan":
                    MakeTop(new TopSpec { Name = "under", Thick = 0.0065f, Hem = hemHip, Sleeve = 0, Neck = [scoop], Color = accent, Trim = Shade(accent, 0.9f), Weave = "plain", Inner = true });
                    MakeTop(new TopSpec { Name = "cardigan", Thick = 0.0115f, Hem = hemLow, Sleeve = longSleeve, Neck = [crew, vee], Band = 0.003f, Color = topC, Trim = Shade(topC, 0.84f), OpenFront = true, Loose = 0.004f, Drape = 0.9f, Roughness = 0.95f,
                        // Buttons down one front edge.
                        Paint = (x, y, z, c) => !styled && z > 0 && MathF.Abs(x + 0.032f) < 0.0045f && y < sy - 0.11f && y > hemLow + 0.04f && Mod(y - hemLow, 0.075f) < 0.009f ? accent : c });
                    break;
                case "collar":
                {
                    var placket = Shade(topC, 0.9f);
                    var shirt = new TopSpec { Name = "shirt", Thick = 0.0085f, Hem = hemLow, Sleeve = longSleeve, Neck = [crew], Color = topC, Trim = topC, Loose = 0.004f, Drape = 0.7f, Roughness = 0.7f, Weave = "plain",
                        // Placket and buttons down the front.
                        Paint = (x, y, z, c) =>
                        {
                            if (!styled && z > 0 && MathF.Abs(x) < 0.0055f && y < sy + 0.01f && Mod(y - hemLow, 0.07f) < 0.012f) return accent;
                            if (z > 0 && MathF.Abs(x) < 0.011f && y < sy + 0.02f) return placket;
                            return c;
                        } };
                    MakeTop(shirt, f => shirt.Shade = AddCollar(styled ? accent : topC, [f], styled ? 1.18f : 1, 1, 0, accent));
                    break;
                }
                case "hoodie":
                    MakeHoodie();
                    break;
                case "dress" or TOWEL:
                    // (Cut with the bottoms: it hangs and sways like a skirt.)
                    break;
                default:
                    MakeTop(new TopSpec { Name = style, Thick = 0.011f, Hem = hemLow, Sleeve = longSleeve, Neck = [crew], Color = topC, Trim = Shade(topC, 0.86f), Loose = 0.004f, Drape = 0.5f, Roughness = 0.85f });
                    break;
            }
        }

        void MakeHoodie()
        {
            // The hood lies folded down round the back of the neck: one soft roll, thick behind the
            // neck, thinning over the collarbones, its two ends crossing low in a V on the breastbone.
            float ring = m.NeckRadius + 0.03f;
            float Forward(float t) => MathF.Pow((1 - MathF.Cos(t)) / 2, 3);
            Vector3 ArcAt(float t) => new(MathF.Sin(t) * ring * (1.2f - 0.5f * Forward(t)), nyy + 0.004f + 0.012f * MathF.Cos(t) - 0.075f * Forward(t), nzz - MathF.Cos(t) * ring * 0.95f + 0.035f * Forward(t));
            float R(float t) => 0.007f + 0.015f * (0.5f + 0.5f * MathF.Cos(t));
            var roll = new List<Shape>();
            for (int i = 0; i < 20; i++)
            {
                float t0 = -MathF.PI + 2 * MathF.PI * i / 20, t1 = -MathF.PI + 2 * MathF.PI * (i + 1) / 20;
                roll.Add(Field.Cone(ArcAt(t0), ArcAt(t1), R(t0), R(t1)));
            }
            // Below the roll at the back, the rest of the hood lies flat between the shoulder blades.
            roll.Add(Field.Ellipsoid(new Vector3(0, nyy - 0.045f, nzz - ring * 0.95f - 0.006f), new Vector3(0.07f, 0.055f, 0.014f), new Vector3(0.3f, 0, 0)));
            var hood = Field.Union(roll, 0.006f);
            var hoodie = MakeTop(new TopSpec { Name = "hoodie", Thick = 0.014f, Hem = hemLow, Sleeve = longSleeve, Neck = [crew], Band = 0.005f, Color = topC, Trim = Shade(topC, 0.84f), Loose = 0.006f, Drape = 1, Roughness = 0.96f,
                Extras = [(hood, 0.008f, false)], Weights = chestHeld });
            // Drawstrings: two round cords hanging from the hood's front edge down the chest.
            float SurfaceZ(float x, float y)
            {
                float z = 0.3f;
                while (z > 0 && hoodie.Sample(x, y, z) > 0) z -= 0.002f;
                return z;
            }
            const int segs = 16;
            const float r = 0.0032f;
            var tubes = new Tubes();
            foreach (float side in new[] { -1f, 1f })
            {
                var path = new Vector3[segs + 1];
                for (int j = 0; j <= segs; j++)
                {
                    float t = j / (float)segs;
                    float x = side * (0.02f + 0.006f * t), y = nyy - 0.07f - CordLength * t;
                    path[j] = new Vector3(x, y, SurfaceZ(x, y) + r * 0.9f);
                }
                // (Hanging free, a cord bridges the small dips of the cloth under it.)
                for (int pass = 0; pass < 4; pass++)
                    for (int j = 1; j < segs; j++) path[j].Z = MathF.Max(path[j].Z, (path[j - 1].Z + path[j + 1].Z) / 2);
                tubes.Add(path, j => r * (j == segs ? 0.35f : j == segs - 1 ? 0.85f : 1), Vector3.Right, false, 10);
            }
            d.Add(new SkinnedPiece("cords", tubes.Skinned(accent, (x, y, z, b, w, o) => { for (int i = 0; i < 4; i++) { b[o + i] = Bone.Chest; w[o + i] = i == 0 ? 1 : 0; } loose!.Join(x, y, 1, b, w, o); }, weigher), Paletted(() => Materials.Cloth(0.8f, "plain"))) { Recolour = Repaint });
        }

        // ------------------------------------------------------------- bottoms
        string kind = look.BottomStyle;
        float waistTop = m.HipY + (kind is "trousers" or "skirt" or "mini" ? 0.14f : 0.105f);
        float NoHands(float x) => MathF.Abs(x) - (m.HipHalf + 0.13f);
        float ankle = m.Ankle.Y, knee = m.Knee.Y;
        var leatherC = Hex.Linear(look.Belt switch { "brown" => "#6b4226", "black" => "#1c1a1c", "white" => "#f1eee8", _ => "#e889a8" });
        var leather = PaintInk.Const(leatherC.R, leatherC.G, leatherC.B);

        void MakeLegs(string name, float hem, Func<float, float> thick, Paint paint, float roughness, string weave, (Shape, float, bool)[] extras)
        {
            bool tailored = styled && name is "trousers" or "jeans";
            string cut = look.Text("bottomCut");
            bool slim = cut == "skinny", wide = cut == "wide";
            if (tailored) hem = ankle + (look.ShoeStyle == "boots" && slim ? 0.052f : slim ? 0.017f : 0.008f);
            float Outline(float x, float y, float z) => MathF.Max(MathF.Max(y - waistTop, hem - y), MathF.Max(NoHands(x), -ArmZone(x, y, z)));
            Func<float, float> closeIn = hem > knee ? _ => 1 : y => 0.6f + 0.4f * Step(hem, hem + 0.012f, y);
            float kneeZ = m.Knee.Z;
            // Bridge the hollow on either side of the knee. Below the calf
            // hang from the leg axis rather than expanding the foot into a cuff.
            float kneeWidth = Math.Clamp(m.ThighRadius * 0.66f, 0.05f, 0.068f) + (slim ? 0 : wide ? 0.015f : 0.008f);
            float hemWidth = Math.Clamp(m.AnkleRadius, 0.034f, 0.046f) + (slim ? 0.008f : wide ? 0.032f : 0.019f);
            float DrapeLeg(float bodyDistance, float x, float y, float z)
            {
                if (y >= knee + 0.21f) return bodyDistance;
                float t = Math.Clamp((knee - y) / (knee - ankle), 0, 1);
                var axis = y > knee ? m.Knee.Lerp(m.Hip, (y - knee) / (m.HipY - knee)) : m.Knee.Lerp(m.Ankle, t);
                float dx = MathF.Abs(x) - MathF.Abs(axis.X), dz = (z - axis.Z) * 0.94f;
                float radius = kneeWidth + (hemWidth - kneeWidth) * Step(0.15f, 0.94f, t);
                float drop = MathF.Sqrt(dx * dx + dz * dz) - radius;
                float loose = Field.Smin(bodyDistance, drop, 0.017f);
                loose += (drop - loose) * Step(hem + 0.093f, hem + 0.027f, y);
                return bodyDistance + (loose - bodyDistance) * Step(knee + 0.21f, knee + 0.085f, y);
            }
            float Folds(float x, float y, float z)
            {
                if (tailored)
                {
                    float ax = MathF.Abs(x);
                    float ease = (slim ? 0.0045f : 0.006f) + (wide ? 0.007f : slim ? 0.001f : 0.004f)
                        * Step(m.HipY - 0.08f, knee + 0.1f, y);
                    float waistband = 0.003f * Step(waistTop - 0.04f, waistTop - 0.031f, y);
                    float hip = Step(0.10f, 0, MathF.Abs(y - m.CrotchY - 0.038f)) * Step(0, 0.07f, z);
                    float bent = Step(0.085f, 0, MathF.Abs(y - knee)) * Step(kneeZ, kneeZ - 0.036f, z);
                    float breakAt = Step(0.054f, 0, MathF.Abs(y - hem - 0.074f));
                    float fold = 0.0028f * hip * MathF.Sin((y - ax * 0.42f) * 91 + 8 * z)
                        + 0.003f * bent * MathF.Cos((y - knee) * 92 + 25 * ax)
                        + 0.003f * breakAt * MathF.Sin((y - hem) * 78 + 18 * ax - z * 24);
                    return MathF.Max(0.0035f, ease + waistband + fold);
                }
                float b = thick(y) * closeIn(y);
                if (b < 0.005f) return b;
                float atKnee = MathF.Exp(-MathF.Pow(y - knee, 2) / (2 * 0.045f * 0.045f)) * Step(kneeZ + 0.01f, kneeZ - 0.04f, z);
                float atHem = hem > knee ? 0 : MathF.Exp(-MathF.Pow(y - hem - 0.04f, 2) / (2 * 0.03f * 0.03f));
                // (A drawn leg has a few broad folds where it breaks, that read across a room, in place of many small ones.)
                if (Style.Step > 0) return b + 0.0034f * MathF.Sin(y * 74 + x * 34 + z * 20) * atKnee + 0.0036f * MathF.Sin(y * 92 + MathF.Abs(x) * 40 + z * 24) * atHem;
                return b + 0.0014f * MathF.Sin(y * 115 + x * 30 + z * 22) * atKnee + 0.0013f * MathF.Sin(y * 130 + z * 18) * atHem;
            }
            // A belt: a leather strap drawn crisp by the cloth's material, standing out from the cloth
            // only where it shows; its buckle in metal at the front over the strap's doubled end.
            // (Under a top that hangs past the belt the buckle is hidden: made, it pushed through the cloth.)
            bool belted = look.Belt != "none" && name != "leggings";
            float beltTop = waistTop - 0.004f, beltLow = waistTop - 0.032f, beltMid = (beltTop + beltLow) / 2;
            float topHem = style == "croptop" ? hemCrop : style is "tee" or "tank" ? hemHip : hemLow;
            bool buckled = belted && topHem > beltLow;
            float WithBelt(float x, float y, float z) => Folds(x, y, z) + (buckled ? 0.0035f * Step(beltLow - 0.003f, beltLow + 0.002f, y) * Step(beltTop + 0.003f, beltTop - 0.002f, y) : 0);
            var field = CutCloth(WithBelt, Outline, extras, hem, waistTop, drape: tailored ? DrapeLeg : null);
            float buckleZ = 0;
            if (buckled)
            {
                buckleZ = 0.3f;
                while (buckleZ > 0 && field.Sample(0, beltMid, buckleZ) > 0) buckleZ -= 0.002f;
                field.Apply(Field.Box(new Vector3(0, beltMid, buckleZ + 0.0005f), new Vector3(0.017f, 0.0125f, 0.0025f), 0.002f), "add", 0.001f);
                d.Add(Buckle(new Vector3(0, beltMid, buckleZ + 0.003f), 0.031f, 0.024f, look.Belt is "brown" or "pink"));
            }
            var doubled = Shade(leather, 0.85f);
            Paint withPad = !buckled ? paint : (x, y, z) =>
                y >= beltLow && y <= beltTop && z > buckleZ - 0.004f && MathF.Abs(x) < 0.0185f && MathF.Abs(y - beltMid) < 0.015f ? doubled : paint(x, y, z);
            Materials.Band? band = belted ? new Materials.Band(beltLow, beltTop, leatherC, buckled ? 0.0185f : 0, look.Belt == "black" ? 0.4f : 0.55f) : null;
            if (tailored && !belted) band = new Materials.Band(beltLow, waistTop, Hex.Linear(look.Bottom), 0, roughness, LookPalette.BOTTOM);
            Garment(name, field, withPad, roughness, weave, null, band);
            Cover(Outline);
        }

        Paint Seamed(PaintInk b, float fade) => (x, y, z) =>
        {
            float thigh = MathF.Exp(-MathF.Pow(y - (m.HipY - 0.2f), 2) / 0.02f) * (0.4f + 0.6f * Step(-0.03f, 0.06f, z));
            var c = fade > 0 ? b.Lerp(PaintInk.White, fade * thigh) : b;
            return y > waistTop - 0.026f ? Shade(b, 0.72f) : c;
        };

        // Below the hips a skirt or a dress is cloth of its own (SkirtCloth): a grid of bones that hangs,
        // swings and lies on the body. Its mesh ends open at the hem.
        WeighFn Hang(string name, Field f, float side, float deep, float hem)
        {
            float top = m.HipY - 0.02f;
            float Surface(Vector3 from, Vector3 way)
            {
                float r = 0.03f;
                while (r < 0.45f && f.Sample(from.X + way.X * r, MathF.Max(from.Y, hem + 0.006f), from.Z + way.Z * r) < 0) r += 0.004f;
                return r - 0.003f;
            }
            var cloth = new SkirtCloth(person, Bone.Count + d.Bones.Count, SkirtRows(kind, style), side, deep, top, hem, Surface, (p, b, w, o) => weigher.Weigh(p.X, p.Y, p.Z, b, w, o), name == "mini" ? 0.6f : 0.25f);
            if (name == "dress") cloth.Seam = 0.05f;
            d.Bones.AddRange(cloth.Bones(name));
            d.Swings.Add(cloth);
            return (x, y, z, b, w, o) => { if (y > top) { weigher.Weigh(x, y, z, b, w, o); cloth.Join(x, y, z, b, w, o); } else cloth.Weigh(x, y, z, b, w, o); };
        }

        // How far down the skin under a skirt is not drawn: past the crease of the lap, where the tops of the thighs would fold up
        // through the cloth as they sit; never near enough to the hem to be looked in at.
        // (Below the hips the arms are let be: only the hands hang there, further out.)
        float Arms(float x, float y, float z) => y < m.HipY ? NoHands(x) : -ArmZone(x, y, z);
        // (Nearly to a mini's hem: as they sat down its thighs came through the front in two patches.)
        float Bare(float hem) => MathF.Min(m.CrotchY + 0.03f, MathF.Max(m.CrotchY - 0.13f, hem + 0.016f));

        void MakeSkirt(string name, float top, float hem, float flare, Paint paint)
        {
            float deep = MathF.Max(m.HipHalf * 0.66f + 0.02f * MathF.Max(m.Fat, 0) + 0.012f, m.ThighRadius * 1.06f + 0.05f) + 0.018f;
            float side = m.SeatHalf + 0.022f;
            (float, float, float, float, float)[] stations = [
                (hem - 0.02f, side * flare, deep * flare * 1.04f, 0, -0.006f),
                (hem + 0.05f, side * (1 + (flare - 1) * 0.8f), deep * (1 + (flare - 1) * 0.8f), 0, -0.006f),
                (m.HipY - 0.05f, m.SeatHalf + 0.017f, deep, 0, -0.008f),
                (m.HipY + 0.03f, m.HipHalf + 0.001f, m.HipHalf * 0.58f, 0, -0.006f),
                (top + 0.03f, m.WaistHalf, m.WaistHalf * 0.6f, 0, 0),
            ];
            var bell = Field.Loft(stations);
            float Outline(float x, float y, float z) => MathF.Max(MathF.Max(y - top, hem - y), MathF.Max(NoHands(x), -ArmZone(x, y, z)));
            var f = body.Slice(hem - 0.06f, top + 0.06f);
            float crotch = m.CrotchY;
            f.Map((dd, _, y, _) => y > crotch + 0.02f ? dd - 0.003f : dd + 0.5f * Step(crotch + 0.02f, crotch - 0.02f, y) + 0.004f, 0.08f);
            f.Apply(bell, "add", 0.012f);
            cuts[f] = new CutOf { Shell = f.Clone(), Outline = Outline };
            f.Map((dd, x, y, z) => Field.Smax(dd, Outline(x, y, z), 0.0018f), 0.06f);
            Garment(name, f, paint, 0.85f, "plain", Hang(name, f, side * flare, deep * flare, hem), null, hem);
            Cover((x, y, z) => MathF.Max(MathF.Max(y - top, Bare(hem) - y), MathF.Max(NoHands(x), Arms(x, y, z))));
        }

        void MakeDress()
        {
            float hem = m.Knee.Y + 0.07f;
            float deep = MathF.Max(m.HipHalf * 0.66f + 0.02f * MathF.Max(m.Fat, 0) + 0.01f, m.ThighRadius * 1.06f + 0.034f) + 0.02f;
            (float, float, float, float, float)[] stations = [
                (hem - 0.02f, (m.SeatHalf + 0.012f) * 0.98f, deep * 0.98f, 0, -0.006f),
                (m.HipY - 0.1f, m.SeatHalf + 0.014f, deep * 1.02f, 0, -0.008f),
                (m.HipY - 0.04f, m.SeatHalf + 0.012f, deep, 0, -0.006f),
                (m.HipY + 0.04f, m.HipHalf + 0.004f, m.HipHalf * 0.6f, 0, -0.006f),
                (m.HipY + 0.13f, m.WaistHalf * 0.94f, m.WaistHalf * 0.54f, 0, -0.004f),
            ];
            var bell = Field.Loft(stations);
            float strapTop = MathF.Min(collarTop, sy + 0.022f);
            float Outline(float x, float y, float z)
            {
                // (The straps end on the top of the shoulder, square, their corners with the neckline and the armhole rounded.)
                float dd = MathF.Max(hem - y, MathF.Max(-ArmZone(x, y, z), Field.Smax(Field.Smax(y - strapTop, -scoop.Dist(x, y, z), 0.012f), -Armhole(x, y, z), 0.012f)));
                if (y < m.HipY + 0.05f) dd = MathF.Max(dd, NoHands(x));
                return dd;
            }
            var f = body.Slice(hem - 0.06f, sy + 0.12f);
            float crotch = m.CrotchY;
            f.Map((dd, _, y, _) => y > crotch + 0.02f ? dd - 0.0075f : dd + 0.5f * Step(crotch + 0.02f, crotch - 0.02f, y) + 0.004f, 0.08f);
            // (Fitted, but still stretched across the bust rather than tucked under it.)
            BridgeChest(f, 0.3f, 8);
            f.Apply(bell, "add", 0.012f);
            cuts[f] = new CutOf { Shell = f.Clone(), Outline = Outline };
            f.Map((dd, x, y, z) => Field.Smax(dd, Outline(x, y, z), 0.004f), 0.06f);
            var trim = Shade(topC, 0.86f);
            Garment("dress", f, (x, y, z) => scoop.Dist(x, y, z) < 0.01f && y > sy - 0.12f ? trim : topC, 0.78f, "plain",
                Hang("dress", f, m.SeatHalf + 0.012f, deep, hem),
                new Materials.Band(m.WaistY - 0.022f, m.WaistY + 0.012f, Hex.Linear(look.TopAccent), 0, 0.7f, LookPalette.ACCENT), hem);
            Cover((x, y, z) => MathF.Max(MathF.Max(Bare(hem) - y, Arms(x, y, z)), MathF.Max(MathF.Max(-Armhole(x, y, z), y - strapTop), -scoop.Dist(x, y, z))));
        }

        void MakeTowel()
        {
            bool low = !fem && Growth.Youth(look) <= 0;
            float hem = m.Knee.Y + (low ? 0.05f : 0.1f), top = low ? m.WaistY - 0.015f : sy - 0.112f;
            float deep = MathF.Max(m.HipHalf * 0.66f + 0.02f * MathF.Max(m.Fat, 0) + 0.014f, m.ThighRadius * 1.06f + 0.034f) + 0.022f;
            (float, float, float, float, float)[] stations = [
                (hem - 0.02f, (m.SeatHalf + 0.012f) * 0.97f, deep * 0.97f, 0, -0.006f),
                (m.HipY - 0.1f, m.SeatHalf + 0.014f, deep * 1.02f, 0, -0.008f),
                (m.HipY - 0.04f, m.SeatHalf + 0.014f, deep, 0, -0.006f),
                (m.HipY + 0.04f, m.HipHalf + 0.008f, m.HipHalf * 0.62f, 0, -0.006f),
                (m.HipY + 0.13f, m.WaistHalf + 0.006f, m.WaistHalf * 0.62f, 0, -0.004f),
            ];
            var bell = Field.Loft(stations);
            // (Its upper edge falls a little to the side where the end is tucked in.)
            float Edge(float x) => top - 0.02f * Step(-0.02f, 0.14f, x);
            float Outline(float x, float y, float z)
            {
                float dd = MathF.Max(MathF.Max(hem - y, y - Edge(x)), -ArmZone(x, y, z));
                return y < m.HipY + 0.05f ? MathF.Max(dd, NoHands(x)) : dd;
            }
            var f = body.Slice(hem - 0.06f, top + 0.08f);
            float crotch = m.CrotchY;
            // (Terry is thick, its rolled edge thicker, and the end laid over stands out along its border.)
            float Fold(float x, float y, float z) => z > 0 ? Step(-0.004f, 0.004f, x - Lap(y)) : 0;
            float Lap(float y) => 0.045f + 0.16f * (top - y);
            f.Map((dd, x, y, z) => (y > crotch + 0.02f ? dd - 0.011f : dd + 0.5f * Step(crotch + 0.02f, crotch - 0.02f, y) + 0.004f) - 0.006f * Step(Edge(x) - 0.045f, Edge(x) - 0.03f, y) - (y > crotch + 0.02f ? 0.004f * Fold(x, y, z) : 0), 0.08f);
            if (!low) BridgeChest(f, 0.25f, 10);
            f.Apply(bell, "add", 0.012f);
            cuts[f] = new CutOf { Shell = f.Clone(), Outline = Outline };
            f.Map((dd, x, y, z) => Field.Smax(dd, Outline(x, y, z), 0.006f), 0.06f);
            // (Woven in one colour, the border and the lap a tone deeper with soft sides: a hard line in the paint tears when the mesh is made coarser.)
            float Tone(float x, float y, float z) => 1 - 0.2f * Step(hem + 0.03f, hem + 0.05f, y) * Step(hem + 0.1f, hem + 0.08f, y)
                - (z > 0 ? 0.16f * Step(0.014f, 0.002f, MathF.Abs(x - Lap(y))) * Step(Edge(x), Edge(x) - 0.03f, y) : 0);
            Garment(TOWEL, f, (x, y, z) => Shade(topC, Tone(x, y, z)), 0.97f, "knit",
                Hang("dress", f, m.SeatHalf + 0.012f, deep, hem), null, hem);
            Cover((x, y, z) => MathF.Max(MathF.Max(Bare(hem) - y, Arms(x, y, z)), y - Edge(x) + 0.022f));
        }

        void Bottoms()
        {
            if (style == TOWEL) { MakeTowel(); return; }
            if (style == "dress") { MakeDress(); return; }
            switch (kind)
            {
                case "jeans":
                    MakeLegs("jeans", ankle - 0.016f, y => 0.007f + Style.Of(0, 0.005f, 0.007f) * Step(m.HipY - 0.07f, m.HipY - 0.2f, y) + (0.015f + Style.Of(0, 0.010f, 0.014f)) * Step(knee + Style.Of(0.02f, 0.12f, 0.14f), ankle + 0.05f, y), Seamed(bottomC, 0.16f), 0.9f, "denim", []);
                    break;
                case "trousers":
                    MakeLegs("trousers", ankle + 0.004f, y => 0.0075f + Style.Of(0, 0.005f, 0.007f) * Step(m.HipY - 0.07f, m.HipY - 0.2f, y) + 0.013f * Step(m.HipY, knee, y) + Style.Of(0, 0.013f, 0.018f) * Step(m.HipY - 0.07f, knee, y), Seamed(bottomC, 0), 0.8f, "plain", []);
                    break;
                case "leggings":
                    MakeLegs("leggings", ankle + 0.04f, _ => 0.0035f, (_, _, _) => bottomC, 0.6f, "knit", []);
                    break;
                case "skirt":
                {
                    // A check: bands around and pleats down.
                    var dark = Shade(bottomC, 0.62f);
                    var pale = bottomC.Lerp(PaintInk.White, 0.35f);
                    MakeSkirt("skirt", waistTop, knee - 0.02f, 1.18f, (x, y, z) =>
                    {
                        float around = MathF.Atan2(x, z) * 9, down = y * 26;
                        float a = MathF.Abs(around - MathF.Round(around)), b = MathF.Abs(down - MathF.Round(down));
                        return a < 0.16f && b < 0.16f ? pale : a < 0.16f || b < 0.16f ? dark : bottomC;
                    });
                    break;
                }
                case "mini":
                    MakeSkirt("mini", waistTop, m.CrotchY - 0.3f * (m.CrotchY - knee), 1.1f, (_, _, _) => bottomC);
                    break;
                default:
                {
                    float hem = m.CrotchY - 0.36f * (m.CrotchY - knee);
                    var plain = Seamed(bottomC, 0.08f);
                    var opening = Shade(bottomC, 0.7f);
                    var legs = new (Shape, float, bool)[2];
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? 1 : -1;
                        float t = (m.CrotchY - hem) / MathF.Max(0.05f, m.Hip.Y - m.Knee.Y);
                        float x0 = MathF.Abs(m.Hip.X) + 0.006f, x1 = MathF.Abs(m.Hip.X) + (MathF.Abs(m.Knee.X) - MathF.Abs(m.Hip.X)) * t + 0.008f;
                        float ra = MathF.Min(m.ThighRadius + 0.012f, x0 - 0.012f), rb = MathF.Min(m.ThighRadius * 0.9f + 0.016f, ra + 0.004f);
                        float z0 = m.Hip.Z - 0.006f, z1 = m.Hip.Z + (m.Knee.Z - m.Hip.Z) * t;
                        legs[s] = (Field.Cone(new Vector3(side * x0, m.CrotchY + 0.015f, z0), new Vector3(side * x1, hem - 0.01f, z1), ra, rb), 0.02f, true);
                    }
                    MakeLegs("shorts", hem, y => 0.0075f + 0.0035f * Step(m.HipY - 0.04f, m.CrotchY - 0.04f, y) + 0.006f * Step(m.CrotchY, hem, y),
                        (x, y, z) => y < hem + 0.0006f ? opening : plain(x, y, z), 0.88f, "denim", legs);
                    break;
                }
            }
        }

        if (Dangles.On(style))
        {
            float from = nyy - 0.07f, to = from - CordLength, off = 0.017f;
            float Front(float x, float y) { float z = 0.35f; while (z > 0 && body.Sample(x, y, z) > off) z -= 0.002f; return z; }
            var points = new Vector3[Dangles.Strings * (Dangles.Links + 1)];
            for (int i = 0; i < points.Length; i++)
            {
                float side = i <= Dangles.Links ? 1 : -1, t = i % (Dangles.Links + 1) / (float)Dangles.Links;
                float x = side * (0.02f + 0.006f * t), y = from + (to - from) * t;
                points[i] = new Vector3(x, y, Front(x, y));
            }
            // (Cloth hangs from the bust: it does not go in under it.)
            for (int i = 1; i < points.Length; i++) if (i % (Dangles.Links + 1) != 0) points[i].Z = MathF.Max(points[i].Z, points[i - 1].Z - 0.02f);
            loose = new Dangles(person, Bone.Count + d.Bones.Count, Bone.Chest, BodyShell.ForHair(person), points, 0.8f, 0.004f);
            d.Bones.AddRange(loose.Added("cord"));
            d.Swings.Add(loose);
        }
        System.Threading.Tasks.Parallel.Invoke(Tops, Bottoms);
        const float margin = 0.016f;
        d.AddCover((x, y, z) =>
        {
            foreach (var c in covers) if (c(x, y, z) < -margin) return true;
            return false;
        });
    }

    static float Mod(float a, float b) => a - b * MathF.Floor(a / b);

    /// <summary>What a top is cut as (outfit.ts TopSpec).</summary>
    sealed class TopSpec
    {
        public required string Name;
        public float Thick, Hem;
        /// <summary>Sleeve length along the arm; zero or less is sleeveless.</summary>
        public float Sleeve;
        public required Shape[] Neck;
        public float Band;
        public PaintInk Color, Trim;
        public bool OpenFront;
        /// <summary>Worn under an open front: nothing of it at the sides and the back.</summary>
        public bool Inner;
        public float Loose;
        /// <summary>0 clings to the waist; 1 hangs straight from the chest to the hem.</summary>
        public float Drape;
        public (Shape, float, bool)[] Extras = [];
        public float Roughness = 0.82f;
        public string Weave = "knit";
        public WeighFn? Weights;
        public Func<float, float, float, PaintInk, PaintInk>? Paint;
        /// <summary>The shade a collar lying over the top casts on it (set once the collar is laid).</summary>
        public Func<float, float, float, float>? Shade;
    }

    /// <summary>Smooth normals of a triangle list (three.js winding).</summary>
    static float[] Normals(float[] pos, List<int> index)
    {
        var nor = new float[pos.Length];
        for (int t = 0; t < index.Count; t += 3)
        {
            int a = index[t] * 3, b = index[t + 1] * 3, c = index[t + 2] * 3;
            float ex = pos[b] - pos[a], ey = pos[b + 1] - pos[a + 1], ez = pos[b + 2] - pos[a + 2];
            float fx = pos[c] - pos[a], fy = pos[c + 1] - pos[a + 1], fz = pos[c + 2] - pos[a + 2];
            float nx = ey * fz - ez * fy, ny = ez * fx - ex * fz, nz = ex * fy - ey * fx;
            foreach (int v in (ReadOnlySpan<int>)[a, b, c]) { nor[v] += nx; nor[v + 1] += ny; nor[v + 2] += nz; }
        }
        for (int v = 0; v < nor.Length; v += 3)
        {
            float l = MathF.Sqrt(nor[v] * nor[v] + nor[v + 1] * nor[v + 1] + nor[v + 2] * nor[v + 2]);
            if (l < 1e-12f) l = 1;
            nor[v] /= l; nor[v + 1] /= l; nor[v + 2] /= l;
        }
        return nor;
    }

    /// <summary>Round tubes swept along paths (cords, a buckle's frame), wound for Godot.</summary>
    internal sealed class Tubes
    {
        public readonly List<Vector3> Positions = new(), Normals = new();
        public readonly List<int> Indices = new();

        /// <summary>A tube along <paramref name="path"/>; its ring's first axis is <paramref name="up"/> made square to the path.</summary>
        public void Add(IReadOnlyList<Vector3> path, Func<int, float> radius, Vector3 up, bool closed, int sides)
        {
            int start = Positions.Count, n = path.Count;
            for (int j = 0; j < n; j++)
            {
                Vector3 next = closed ? path[(j + 1) % n] : path[Math.Min(n - 1, j + 1)], prev = closed ? path[(j - 1 + n) % n] : path[Math.Max(0, j - 1)];
                var t = (next - prev).Normalized();
                var u = (up - t * t.Dot(up)).Normalized();
                var v = t.Cross(u);
                float r = radius(j);
                for (int k = 0; k < sides; k++)
                {
                    float a = 2 * MathF.PI * k / sides;
                    var nrm = u * MathF.Cos(a) + v * MathF.Sin(a);
                    Positions.Add(path[j] + nrm * r);
                    Normals.Add(nrm);
                }
            }
            int rings = closed ? n : n - 1;
            for (int j = 0; j < rings; j++)
            {
                int j1 = (j + 1) % n;
                for (int k = 0; k < sides; k++)
                {
                    int a = start + j * sides + k, b = start + j * sides + (k + 1) % sides, c = start + j1 * sides + k, dd = start + j1 * sides + (k + 1) % sides;
                    // (With v = t × u, (a, c, b) faces out in Godot's clockwise winding.)
                    Indices.AddRange([a, c, b, b, c, dd]);
                }
            }
        }

        public MeshData Skinned(PaintInk color, WeighFn? weigh, SkinWeigher? weigher, int bone = Bone.Hips)
        {
            int n = Positions.Count;
            var verts = Positions.ToArray(); var normals = Normals.ToArray();
            var inks = new PaintInk[n]; Array.Fill(inks, color);
            var (colors, ink) = BodyMesh.Pack(inks);
            var bones = new int[n * 4]; var weights = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                if (weigh is not null) weigh(verts[v].X, verts[v].Y, verts[v].Z, bones, weights, v * 4);
                else { bones[v * 4] = bone; weights[v * 4] = 1; }
            }
            var index = Indices.ToArray();
            return new MeshData { Verts = verts, Normals = normals, Colors = colors, Index = index, Bones = bones, Weights = weights, Inks = ink };
        }
    }

    /// <summary>
    /// A belt's buckle (wear/buckle.ts): a small metal frame with a bar across its middle and a prong
    /// over the strap, on the strap's doubled end at the front, carried by the hips.
    /// </summary>
    static SkinnedPiece Buckle(Vector3 at, float width, float height, bool gold)
    {
        const float tube = 0.0013f;
        var tubes = new Tubes();
        float w = width - 2 * tube, h = height - 2 * tube, r = 0.0042f;
        var frame = new List<Vector3>();
        (float cx, float cy, float a0)[] corners = [(w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, MathF.PI / 2), (-w / 2 + r, -h / 2 + r, MathF.PI), (w / 2 - r, -h / 2 + r, MathF.PI * 1.5f)];
        foreach (var (cx, cy, a0) in corners)
            for (int i = 0; i <= 6; i++)
            {
                float a = a0 + i / 6f * MathF.PI / 2;
                frame.Add(at + new Vector3(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r, tube));
            }
        tubes.Add(frame, _ => tube, Vector3.Back, true, 10);
        tubes.Add([at + new Vector3(0, -h / 2, tube * 0.8f), at + new Vector3(0, 0, tube * 0.8f), at + new Vector3(0, h / 2, tube * 0.8f)], _ => tube * 0.8f, Vector3.Back, false, 10);
        float reach = width / 2 + tube * 0.6f;
        tubes.Add([at + new Vector3(0, 0, 0.0008f), at + new Vector3(reach / 2, 0, 0.0008f), at + new Vector3(reach, 0, 0.0008f)], j => j == 2 ? 0.0006f : 0.0007f, Vector3.Back, false, 8);
        // (Gold on a brown or a pink belt, silver on black or white.)
        var metal = gold ? new Color(0.69f, 0.47f, 0.15f) : new Color(0.8f, 0.8f, 0.82f);
        return new SkinnedPiece("buckle", tubes.Skinned(PaintInk.White, null, null), () => new StandardMaterial3D { AlbedoColor = metal, Metallic = 1, Roughness = 0.28f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
    }

    /// <summary>A surface as a skinned mesh: painted, weighted, wound for Godot.</summary>
    static MeshData Mesh(Surface s, Paint paint, WeighFn weigh)
    {
        int n = s.Positions.Length / 3;
        var verts = new Vector3[n]; var normals = new Vector3[n]; var inks = new PaintInk[n];
        var bones = new int[n * 4]; var weights = new float[n * 4];
        for (int v = 0; v < n; v++)
        {
            float x = s.Positions[v * 3], y = s.Positions[v * 3 + 1], z = s.Positions[v * 3 + 2];
            verts[v] = new Vector3(x, y, z);
            normals[v] = new Vector3(s.Normals[v * 3], s.Normals[v * 3 + 1], s.Normals[v * 3 + 2]);
            inks[v] = paint(x, y, z);
            weigh(x, y, z, bones, weights, v * 4);
        }
        var (colors, ink) = BodyMesh.Pack(inks);
        var index = new int[s.Indices.Length];
        for (int t = 0; t < index.Length; t += 3) { index[t] = s.Indices[t]; index[t + 1] = s.Indices[t + 2]; index[t + 2] = s.Indices[t + 1]; }
        return new MeshData { Verts = verts, Normals = normals, Colors = colors, Index = index, Bones = bones, Weights = weights, Inks = ink };
    }

    /// <summary>A skirt is cut as a solid: the flat lid across its hem is taken off, so it is open below.</summary>
    static Surface OpenHem(Surface s, float hem)
    {
        var keep = new List<int>(s.Indices.Length);
        var P = s.Positions;
        for (int t = 0; t < s.Indices.Length; t += 3)
        {
            int a = s.Indices[t] * 3, b = s.Indices[t + 1] * 3, c = s.Indices[t + 2] * 3;
            float high = MathF.Max(P[a + 1], MathF.Max(P[b + 1], P[c + 1]));
            if (high < hem + 0.0012f) continue;
            keep.Add(s.Indices[t]); keep.Add(s.Indices[t + 1]); keep.Add(s.Indices[t + 2]);
        }
        return new Surface { Positions = P, Normals = s.Normals, Indices = keep.ToArray() };
    }

    /// <summary>The rows of a skirt's grid: fewer on a short one.</summary>
    static int SkirtRows(string bottom, string top) => !Gown(top) && bottom == "mini" ? 4 : 6;

    /// <summary>How many bones the clothes add for this look (a skirt's grid), known before they are cut.</summary>
    /// <summary>How far out from the skin the outer face of a top is on the chest, the back and the shoulders (body metres): what hair lies on. (Its thickness, its slack, and half its folds.)</summary>
    public static float Worn(Appearance look) => look.TopStyle switch { "tank" => 0.008f, TOWEL => 0.015f, "tee" => 0.012f, "dress" => 0.012f, "croptop" or "collar" or "sweater" => 0.016f, "cardigan" => 0.019f, "hoodie" => 0.023f, _ => 0.016f };

    public static int BoneCount(Appearance look) => HalfJoints.Count + (Dangles.On(look.TopStyle) ? Dangles.Bones : 0) + (Gown(look.TopStyle) || look.BottomStyle is "skirt" or "mini" ? SkirtCloth.Columns * SkirtRows(look.BottomStyle, look.TopStyle) : 0);
}
