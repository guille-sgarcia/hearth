using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Clothes are cut from the body they are worn on (outfit.ts): the body's own field is pushed out
/// by the cloth's thickness and kept only inside the garment's outline, then meshed and its cut
/// edges made crisp. Ported: tee, tank, croptop (and the other tops as a long-sleeved tee), jeans,
/// trousers, shorts, leggings, skirt and mini. Not yet: dress, shirt collars, hoodies, buttons,
/// belts and buckles, prints, the jeans' seams (ClothDetail).
/// </summary>
public static class Outfit
{
    /// <summary>The body field's cell (BODY_CELL).</summary>
    public const float BodyCell = 0.008f;

    static float Step(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    delegate float Fn(float x, float y, float z);
    delegate Color Paint(float x, float y, float z);
    delegate void WeighFn(float x, float y, float z, int[] bones, float[] weights, int o);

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

        Field CutCloth(Fn thick, Fn outline, (Shape shape, float k, bool inside)[] extras, float lo, float hi, float hem = 0.004f, float bridge = 0)
        {
            var f = body.Slice(lo - 0.04f, hi + 0.04f);
            f.Map((dd, x, y, z) => dd - thick(x, y, z), 0.08f);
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

        void Garment(string name, Field f, Paint paint, float roughness, string weave, WeighFn? weights = null)
        {
            var surface = f.Mesh();
            if (cuts.TryGetValue(f, out var cut)) surface = Field.CrispEdges(surface, cut.Shell, (x, y, z) => cut.Outline(x, y, z), f);
            surface = Field.DropCrumbs(surface);
            using var lap = Prof.Lap("garment paint+weigh");
            var mesh = Mesh(surface, paint, weights ?? ((x, y, z, b, w, o) => weigher.Weigh(x, y, z, b, w, o)));
            d.Add(new SkinnedPiece(name, mesh, () => Materials.Cloth(roughness, weave)));
            d.AddSolid(f);
        }

        var topC = Hex.Linear(look.Top);
        var bottomC = Hex.Linear(look.Bottom);
        static Color Shade(Color c, float by) => new(c.R * by, c.G * by, c.B * by);

        // ---------------------------------------------------------------- tops
        string style = look.TopStyle;
        bool fem = m.Feminine;
        float collarTop = MathF.Min(sy + 0.07f, m.HeadPivot.Y - 0.075f);
        float nzz = m.NeckBase.Z;
        var crew = Field.Ellipsoid(new Vector3(0, sy + 0.058f, nzz + 0.018f), new Vector3(m.NeckRadius + 0.026f, 0.058f, m.NeckRadius + 0.03f));
        var scoop = Field.Ellipsoid(new Vector3(0, sy + 0.04f, nzz + 0.064f), new Vector3(m.NeckRadius + 0.036f, 0.085f, 0.085f));
        bool skirted = look.BottomStyle is "mini" or "skirt";
        float hemHip = m.HipY + 0.012f, hemLow = skirted ? m.HipY + 0.022f : m.HipY - 0.03f, hemCrop = m.WaistY + 0.035f;
        float Armhole(float x, float y, float z)
        {
            float dx = (MathF.Abs(x) - (sx + 0.012f)) / 0.058f, dy = (y - (sy - 0.035f)) / 0.09f, dz = (z - sz) / 0.1f;
            return (MathF.Sqrt(dx * dx + dy * dy + dz * dz) - 1) * 0.058f;
        }

        void MakeTop(string name, float thickness, float hem, float sleeve, Shape[] neck, float loose, float drape, float roughness, string weave)
        {
            bool sleeveless = sleeve <= 0;
            float Outline(float x, float y, float z)
            {
                float zone = ArmZone(x, y, z);
                float dd = MathF.Max(hem - y, -zone);
                if (sleeveless) dd = MathF.Max(dd, -Armhole(x, y, z));
                else dd = MathF.Min(dd, MathF.Max(zone, Arm(x, y, z).along - sleeve));
                dd = Field.Smax(dd, y - collarTop, 0.012f);
                dd = Field.Smax(dd, Field.Smin(y - (sy + 0.035f), z - (nzz + m.NeckRadius * 0.8f), 0.012f), 0.012f);
                foreach (var hole in neck) dd = MathF.Max(dd, -hole.Dist(x, y, z));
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
                if (loose > 0) t += loose * Step(m.RibY + 0.04f, m.WaistY - 0.02f, y) * (zone > 0 ? 1 : 0);
                bool inArm = zone < 0;
                if (inArm && !sleeveless && sleeve > 0.2f)
                {
                    float along = Arm(x, y, z).along;
                    float bend = MathF.Exp(-MathF.Pow(along - armLength * 0.52f, 2) / (2 * 0.05f * 0.05f));
                    float cuff = MathF.Exp(-MathF.Pow(along - sleeve + 0.05f, 2) / (2 * 0.035f * 0.035f));
                    t += thickness * (thickness > 0.012f ? 0.23f : 0.38f) * MathF.Sin(along * 110 + z * 30) * (bend + cuff * 0.8f);
                }
                else if (inArm && !sleeveless && sleeve > 0)
                {
                    t += 0.0045f * Step(sleeve - 0.07f, sleeve, Arm(x, y, z).along);
                }
                else if (!inArm && thickness > 0.008f)
                {
                    float settle = MathF.Exp(-MathF.Pow(y - hem - 0.07f, 2) / (2 * 0.045f * 0.045f));
                    t += thickness * 0.3f * MathF.Sin(y * 120 + MathF.Sin(x * 26) * 2.2f + z * 14) * settle;
                }
                return t;
            }
            var extras = new List<(Shape, float, bool)>();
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
            float bridge = name != "tank" ? 0.34f - 0.22f * drape : 0;
            var field = CutCloth(Thick, Outline, extras.ToArray(), sleeveless ? hem : MathF.Min(hem, m.Wrist.Y - 0.05f), sy + 0.14f, 0.004f, bridge);
            var trim = Shade(topC, 0.86f);
            Garment(name, field, (x, y, z) =>
            {
                float edge = 1;
                foreach (var hole in neck) edge = MathF.Min(edge, hole.Dist(x, y, z));
                return edge < 0.011f && y > sy - 0.12f ? trim : topC;
            }, roughness, weave);
            Cover(Outline);
        }

        void Tops()
        {
        switch (style)
        {
            case "tank":
                MakeTop("tank", 0.006f, hemHip, 0, [scoop], 0, 0, 0.8f, "knit");
                break;
            case "croptop":
                MakeTop("croptop", 0.006f, hemCrop, 0.09f, [crew], 0, 0, 0.8f, "knit");
                break;
            case "tee":
                MakeTop("tee", 0.0085f, hemHip, 0.125f, [crew], 0.003f, fem ? 0.35f : 0.7f, 0.82f, "plain");
                break;
            default:
                // (Not yet ported: shirt, blouse, sweater, hoodie, jacket, dress. A long-sleeved top stands in.)
                MakeTop(style, 0.011f, hemLow, armLength - 0.02f, [crew], 0.004f, 0.5f, 0.85f, "knit");
                break;
        }

        }

        // ------------------------------------------------------------- bottoms
        string kind = look.BottomStyle;
        float waistTop = m.HipY + (kind is "trousers" or "skirt" ? 0.14f : 0.105f);
        float NoHands(float x) => MathF.Abs(x) - (m.HipHalf + 0.13f);
        float ankle = m.Ankle.Y, knee = m.Knee.Y;

        void MakeLegs(string name, float hem, Func<float, float> thick, Paint paint, float roughness, string weave, (Shape, float, bool)[] extras)
        {
            float Outline(float x, float y, float z) => MathF.Max(MathF.Max(y - waistTop, hem - y), MathF.Max(NoHands(x), -ArmZone(x, y, z)));
            Func<float, float> closeIn = hem > knee ? _ => 1 : y => 0.6f + 0.4f * Step(hem, hem + 0.012f, y);
            float kneeZ = m.Knee.Z;
            float Folds(float x, float y, float z)
            {
                float b = thick(y) * closeIn(y);
                if (b < 0.005f) return b;
                float atKnee = MathF.Exp(-MathF.Pow(y - knee, 2) / (2 * 0.045f * 0.045f)) * Step(kneeZ + 0.01f, kneeZ - 0.04f, z);
                float atHem = hem > knee ? 0 : MathF.Exp(-MathF.Pow(y - hem - 0.04f, 2) / (2 * 0.03f * 0.03f));
                return b + 0.0014f * MathF.Sin(y * 115 + x * 30 + z * 22) * atKnee + 0.0013f * MathF.Sin(y * 130 + z * 18) * atHem;
            }
            var field = CutCloth(Folds, Outline, extras, hem, waistTop);
            Garment(name, field, paint, roughness, weave);
            Cover(Outline);
        }

        Paint Seamed(Color b, float fade) => (x, y, z) =>
        {
            float thigh = MathF.Exp(-MathF.Pow(y - (m.HipY - 0.2f), 2) / 0.02f) * (0.4f + 0.6f * Step(-0.03f, 0.06f, z));
            var c = fade > 0 ? b.Lerp(Colors.White, fade * thigh) : b;
            return y > waistTop - 0.026f ? Shade(b, 0.72f) : c;
        };

        void MakeSkirt(string name, float top, float hem, float flare)
        {
            float deep = MathF.Max(m.HipHalf * 0.66f + 0.02f * MathF.Max(m.Fat, 0) + 0.012f, m.ThighRadius * 1.06f + 0.05f) + 0.018f;
            float side = m.SeatHalf + 0.022f;
            var bell = Field.Loft([
                (hem - 0.02f, side * flare, deep * flare * 1.04f, 0, -0.006f),
                (hem + 0.05f, side * (1 + (flare - 1) * 0.8f), deep * (1 + (flare - 1) * 0.8f), 0, -0.006f),
                (m.HipY - 0.05f, m.SeatHalf + 0.017f, deep, 0, -0.008f),
                (m.HipY + 0.03f, m.HipHalf + 0.001f, m.HipHalf * 0.58f, 0, -0.006f),
                (top + 0.03f, m.WaistHalf, m.WaistHalf * 0.6f, 0, 0),
            ]);
            float Outline(float x, float y, float z) => MathF.Max(MathF.Max(y - top, hem - y), MathF.Max(NoHands(x), -ArmZone(x, y, z)));
            var f = body.Slice(hem - 0.06f, top + 0.06f);
            float crotch = m.CrotchY;
            f.Map((dd, _, y, _) => y > crotch + 0.02f ? dd - 0.003f : dd + 0.5f * Step(crotch + 0.02f, crotch - 0.02f, y) + 0.004f, 0.08f);
            f.Apply(bell, "add", 0.012f);
            cuts[f] = new CutOf { Shell = f.Clone(), Outline = Outline };
            f.Map((dd, x, y, z) => Field.Smax(dd, Outline(x, y, z), 0.0018f), 0.06f);
            // The skirt hangs from the hips: the legs do not drag it. Its hem swings on four short
            // bones round the hips (front, left, back, right), each a pendulum (HairSwing).
            float swayFrom = m.HipY - 0.04f;
            int first = Bone.Count + d.Bones.Count;
            for (int q = 0; q < 4; q++)
            {
                float a = q * MathF.PI / 2;
                var rest = new Vector3(MathF.Sin(a) * side * 0.5f, swayFrom, -0.006f + MathF.Cos(a) * deep * 0.5f);
                d.Bones.Add(new ExtraBone($"{name}{q}", Bone.Hips, rest));
                d.Swings.Add(new HairSwing([first + q], 0.6f, MathF.Max(0.08f, swayFrom - hem)));
            }
            Garment(name, f, (_, _, _) => bottomC, 0.85f, "plain", (x, y, z, b, w, o) =>
            {
                float sway = Step(swayFrom, hem, y);
                float around = MathF.Atan2(x / side, (z + 0.006f) / deep);
                if (around < 0) around += 2 * MathF.PI;
                float slot = around / (MathF.PI / 2);
                int q0 = (int)slot % 4, q1 = (q0 + 1) % 4;
                float t = slot - MathF.Floor(slot);
                // (A share of the hem goes with the thigh on its side, so a stride carries the cloth
                // forward instead of the knee coming through it; the web build turns the hem in its shader.)
                float leg = 0.35f * sway * Step(0.01f, 0.06f, MathF.Abs(x));
                b[o] = Bone.Hips; w[o] = 1 - sway;
                b[o + 1] = first + q0; w[o + 1] = (sway - leg) * (1 - t);
                b[o + 2] = first + q1; w[o + 2] = (sway - leg) * t;
                b[o + 3] = x * m.Hip.X > 0 ? Bone.LegL : Bone.LegR; w[o + 3] = leg;
            });
            Cover((x, y, z) => MathF.Max(MathF.Max(y - top, crotch + 0.03f - y), MathF.Max(NoHands(x), -ArmZone(x, y, z))));
        }

        void Bottoms()
        {
        switch (kind)
        {
            case "jeans":
                MakeLegs("jeans", ankle - 0.016f, y => 0.007f + 0.015f * Step(knee + 0.02f, ankle + 0.05f, y), Seamed(bottomC, 0.16f), 0.9f, "denim", []);
                break;
            case "trousers":
                MakeLegs("trousers", ankle + 0.004f, y => 0.0075f + 0.013f * Step(m.HipY, knee, y), Seamed(bottomC, 0), 0.8f, "plain", []);
                break;
            case "leggings":
                MakeLegs("leggings", ankle + 0.04f, _ => 0.0035f, (_, _, _) => bottomC, 0.6f, "knit", []);
                break;
            case "skirt":
                MakeSkirt("skirt", waistTop, knee - 0.02f, 1.18f);
                break;
            case "mini":
                MakeSkirt("mini", waistTop, m.CrotchY - 0.3f * (m.CrotchY - knee), 1.1f);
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

        System.Threading.Tasks.Parallel.Invoke(Tops, Bottoms);
        const float margin = 0.016f;
        d.AddCover((x, y, z) =>
        {
            foreach (var c in covers) if (c(x, y, z) < -margin) return true;
            return false;
        });
    }

    /// <summary>A surface as a skinned mesh: painted, weighted, wound for Godot.</summary>
    static Func<ArrayMesh> Mesh(Surface s, Paint paint, WeighFn weigh)
    {
        int n = s.Positions.Length / 3;
        var verts = new Vector3[n]; var normals = new Vector3[n]; var colors = new Color[n];
        var bones = new int[n * 4]; var weights = new float[n * 4];
        for (int v = 0; v < n; v++)
        {
            float x = s.Positions[v * 3], y = s.Positions[v * 3 + 1], z = s.Positions[v * 3 + 2];
            verts[v] = new Vector3(x, y, z);
            normals[v] = new Vector3(s.Normals[v * 3], s.Normals[v * 3 + 1], s.Normals[v * 3 + 2]);
            colors[v] = paint(x, y, z);
            weigh(x, y, z, bones, weights, v * 4);
        }
        var index = new int[s.Indices.Length];
        for (int t = 0; t < index.Length; t += 3) { index[t] = s.Indices[t]; index[t + 1] = s.Indices[t + 2]; index[t + 2] = s.Indices[t + 1]; }
        return () => BodyMesh.Skinned(verts, normals, colors, index, bones, weights);
    }

    /// <summary>How many bones the clothes add for this look (a skirt's four hem bones), known before they are cut.</summary>
    public static int BoneCount(Appearance look) => look.BottomStyle is "skirt" or "mini" ? 4 : 0;
}
