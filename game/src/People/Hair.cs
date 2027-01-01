using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>An extra bone the hair adds to the skeleton (body metres, rest basis identity).</summary>
public sealed record ExtraBone(string Name, int Parent, Vector3 Rest);

public sealed class HairBuild
{
    public readonly List<SkinnedPiece> Meshes = new();
    public readonly List<ExtraBone> Bones = new();
    public readonly List<Swing> Swings = new();
}

/// <summary>
/// Hair: a groomed volume round the head (hair.ts' planHair: a dome fitted to the skull, the
/// hairline, the fall of hanging hair), meshed from a field at 4 mm, with clumped locks grown over
/// it (<see cref="HairLocks"/>, locks.ts). Styles: long and waves (to the shoulder blades), bob
/// and curls (to the jaw), the short cuts (crop, sidepart; buzz is the close volume alone), and
/// the tied styles: pony (tied high at the crown) and tie (tied low at the nape), each with a tail.
/// Rigged as hairrig.ts does it: hanging hair on a fan of chains round the head, each vertex skinned
/// between its two nearest chains at the link at its height; a tail on its own chain. Each chain is
/// moved by a <see cref="HairStrings"/>.
/// </summary>
public static class HairBuilder
{
    const float Cell = 0.004f;

    static float Smooth(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>A surface without the triangles that lie well under the skin, which nothing shows.</summary>
    static Surface Outside(Surface s, Func<float, float, float, float> body)
    {
        int n = s.Positions.Length / 3;
        var map = new int[n]; var deep = new bool[n];
        for (int v = 0; v < n; v++) deep[v] = body(s.Positions[v * 3], s.Positions[v * 3 + 1], s.Positions[v * 3 + 2]) < -0.0035f;
        var index = new List<int>(s.Indices.Length); Array.Fill(map, -1);
        var positions = new List<float>(); var normals = new List<float>();
        for (int t = 0; t < s.Indices.Length; t += 3)
        {
            if (deep[s.Indices[t]] && deep[s.Indices[t + 1]] && deep[s.Indices[t + 2]]) continue;
            for (int k = 0; k < 3; k++)
            {
                int v = s.Indices[t + k];
                if (map[v] < 0)
                {
                    map[v] = positions.Count / 3;
                    for (int c = 0; c < 3; c++) { positions.Add(s.Positions[v * 3 + c]); normals.Add(s.Normals[v * 3 + c]); }
                }
                index.Add(map[v]);
            }
        }
        return new Surface { Positions = positions.ToArray(), Normals = normals.ToArray(), Indices = index.ToArray() };
    }

    public static HairBuild? Build(ShapedPerson person, Dressing d, int boneBase)
    {
        var look = person.Look;
        string style = look.Hair;
        if (style == "bald") return null;
        bool styled = PlayLook.On;
        string kind = style is "long" or "waves" or "locs" ? "long" : style is "bob" or "curls" ? "bob" : "short";
        if (d.BodyField is null) BodyFields.For(person, d);
        var body = d.BodyField!;
        var plan = person.Plan;
        var m = plan.Marks;
        // Head space (headplan.ts): origin at the top of the neck, the eyes 0.1 up and 0.047 behind the front.
        var eyeMid = (person.EyeL + person.EyeR) / 2;
        var pivot = new Vector3(0, eyeMid.Y - 0.1f, eyeMid.Z - (look.Feminine ? 0.0467f : 0.0448f));
        bool fem = look.Feminine;

        // The dome over the skull (crownFit): reach out from a point in the middle of the head.
        float cy = 0.13f;
        float Reach(Vector3 from, Vector3 dir)
        {
            float lo = 0, hi = 0.2f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) / 2;
                var p = pivot + from + dir * mid;
                if (body.Sample(p.X, p.Y, p.Z) < 0) lo = mid; else hi = mid;
            }
            return lo;
        }
        float front = Reach(new Vector3(0, cy, -0.014f), Vector3.Forward * -1), back = Reach(new Vector3(0, cy, -0.014f), Vector3.Back * -1);
        float cz = -0.014f + (front - back) / 2;
        float rx = Reach(new Vector3(0, cy, cz), Vector3.Right), ry = Reach(new Vector3(0, cy, cz), Vector3.Up), rz = (front + back) / 2;
        if (System.Environment.GetEnvironmentVariable("HEARTH_HAIR_DEBUG") == "1")
        {
            GD.Print($"hair crown: front {front:F3} back {back:F3} rx {rx:F3} ry {ry:F3} cz {cz:F3} centre d {body.Sample(pivot.X, pivot.Y + cy, pivot.Z + cz):F3} pivot {pivot}");
        }
        var dome = Field.Ellipsoid(new Vector3(0, cy, cz), new Vector3(rx * 0.985f, ry - 0.001f, rz * 0.985f));
        float eyeY = (person.EyeL.Y + person.EyeR.Y) / 2 - pivot.Y;
        float faceHalf = MathF.Abs(person.EyeL.X - person.EyeR.X) / 2 + (fem ? 0.03f : 0.034f);
        float chinY = eyeY - (fem ? 0.105f : 0.115f) * Style.Head;
        float shoulderY = m.ShoulderY - pivot.Y;

        // (A buzz is a close, even cap: thick enough to be a solid shell at the field's 4 mm cells, never shredded.)
        float thick = kind switch { "long" => 0.014f, "bob" => style == "curls" ? 0.022f : 0.017f, _ => style == "buzz" ? 0.0085f : 0.011f };
        thick += kind switch { "long" => Style.Of(0, 0.005f, 0.009f), "bob" => Style.Of(0, 0.005f, 0.009f), _ => style == "buzz" ? 0 : Style.Of(0, 0.007f, 0.012f) };
        // (Under locs the hair is close to the scalp, parted between them: a cap of it, and nothing that hangs but the ropes.)
        bool cap = style == "locs"; if (cap) thick = 0.0045f;
        float fringeY = kind == "bob" && style != "curls" ? eyeY + 0.03f : eyeY + (fem ? 0.058f : 0.064f);
        float part = style == "sidepart" ? -0.028f : kind == "long" ? 0.016f : 0;
        float bottom = kind switch { "long" => shoulderY - (style == "waves" ? 0.14f : 0.17f), "bob" => chinY - 0.012f, _ => 0 };
        if (style == "locs") bottom = shoulderY - 0.075f;
        if (styled && style == "curls") bottom += 0.029f;

        // (The volume ends well above the locks' ends: its foot faces down, and showed between them as a black fringe.)
        float foot = bottom + (kind == "long" ? 0.055f : style == "bob" ? 0.016f : 0);
        if (styled && style == "bob") foot += 0.022f;
        if (style == "locs") foot = chinY + 0.015f;
        // (Behind the neck a bob's goes on down: past the cheek one looked under it and out the other side, between shreds.)
        float Foot(float z) => styled && style == "bob" ? foot - 0.034f * Smooth(cz + 0.012f, cz - 0.02f, z) : foot;

        // Where hair stops on the head: the hairline, all round for the short cuts and before the ears for hanging hair.
        var line = new Hairline(person);
        float Dist(float x, float y, float z, float skin)
        {
            // The dome, grown by the hair's depth: fuller on top, close over the sides of a short cut.
            float dd = dome.Dist(x, y, z) - thick * (style == "buzz" ? 1 : kind == "short" ? Style.Of(0.35f, 0.5f, 0.55f) + Style.Of(0.65f, 0.5f, 0.45f) * Smooth(0.1f, 0.18f, y) : 1);
            // Drawn hair has a shape of its own: a short cut stands up off the forehead, hanging hair lifts from the part.
            if (Style.Step > 0 && style is not ("buzz" or "pony" or "tie" or "locs")) dd -= Style.Of(0, kind == "short" ? 0.011f : 0.006f, kind == "short" ? 0.016f : 0.010f) * Smooth(cy + 0.02f, cy + ry * 0.85f, y) * (kind == "short" ? 0.35f + 0.65f * Smooth(0.95f, 0.35f, (z - cz) / rz) + 0.65f * Smooth(-0.3f, 0.6f, (z - cz) / rz) : 1);
            if (kind != "short" && !cap)
            {
                // The fall: from the crown down to the ends, a little fuller toward them; long hair
                // follows the back down behind the shoulders.
                float t = Smooth(cy, bottom, y);
                float fx = rx + thick + (kind == "bob" ? 0.012f : 0.004f) * t;
                float fz = rz + thick * 0.8f + 0.004f * t;
                float fcz = cz - (kind == "long" ? 0.05f * Smooth(chinY, chinY - 0.12f, y) : 0.006f * t);
                if (kind == "long") fx -= 0.008f * Smooth(chinY + 0.02f, chinY - 0.06f, y);
                // (Over the crown the fall draws in with the dome: ended flat at the dome's widest, it left a ledge round the head.)
                float over = Math.Clamp((y - cy) / ry, 0, 0.95f), draw = MathF.Sqrt(1 - over * over);
                fx *= draw; fz *= draw;
                float ex = x / fx, ez = (z - fcz) / fz;
                float fall = (MathF.Sqrt(ex * ex + ez * ez) - 1) * MathF.Min(fx, fz);
                fall = MathF.Max(fall, Foot(z) - y + (kind == "bob" ? 0.012f * Smooth(0.5f, 0, (z - cz) / rz) : 0.02f * MathF.Abs(x) / fx));
                fall = MathF.Max(fall, y - cy - ry * 0.85f);
                // Long hair in front of the shoulders: none; it hangs behind them. (Brought in from well
                // inside the hair: scaled up from nothing, the cut took the whole fall away above the chin
                // and left the nape bare.)
                if (kind == "long") fall = Field.Smax(fall, z - cz + 0.012f - 0.142f * (1 - Smooth(chinY + 0.075f, chinY + 0.005f, y)), 0.01f);
                dd = Field.Smin(dd, fall, 0.03f - 0.026f * Smooth(cy - 0.05f, cy + 0.03f, y));
            }
            // Hanging hair's volume is what the locks lie over: it ends beside the face, and they come forward of it.
            if (kind != "short" && !cap) dd = Field.Smax(dd, MathF.Min(z - cz - rz * 0.42f, cy + 0.01f - y), 0.012f);
            // Close over the skull where the dome passes inside it (the back of the head, behind the ears).
            float scalp = skin - (cap ? 0.0045f : kind == "short" ? (style == "buzz" ? 0.0095f : 0.0075f) : 0.008f);
            scalp = MathF.Max(scalp, (kind == "short" || cap ? eyeY - 0.08f : eyeY - 0.02f) - y);
            dd = Field.Smin(dd, scalp, 0.008f);
            // It thins to nothing at the hairline: there it goes under the skin, and the roots show through instead.
            float inside = line.Inside(x, y, z);
            if (kind == "short" || cap || z > cz + rz * 0.2f)
            {
                // (It rises slowly: a quick step was a shelf behind the hairline, like a band worn round the head.)
                float deep = Smooth(0, (kind == "short" ? 0.05f : 0.058f) * 1.5f, inside);
                float high = -0.0035f + (style == "buzz" ? 0.0048f * Smooth(-0.002f, 0.016f, inside) + 0.0025f * Smooth(0.012f, 0.05f, inside) : 0.0042f * Smooth(-0.002f, 0.008f, inside) + 0.02f * deep);
                dd = Field.Smax(dd, skin - high, 0.002f);
            }
            // Combed: fine ridges running down from the part.
            float around = MathF.Atan2(x - part, z + 0.012f);
            float ridge = MathF.Sin(around * 60 + MathF.Sin(y * 23 + around * 3) * 0.5f) * 0.5f + MathF.Sin(around * 23 + 1.7f) * 0.5f;
            dd -= ridge * (kind == "short" ? 0.0004f : 0.0007f + 0.0016f * Smooth(0.12f, 0.0f, y));
            if (style == "waves" && y < 0.1f) dd += MathF.Sin(y * 46 + MathF.Atan2(x, z) * 2) * 0.004f * MathF.Min(1, (0.1f - y) * 12);
            if (style is "curls" or "coils") dd -= 0.003f * MathF.Sin(x * 380 + y * 120) * MathF.Sin(y * 360 + z * 130) * MathF.Sin(z * 390 + x * 110);
            return dd;
        }

        float low = kind == "short" ? eyeY - 0.09f : bottom - 0.02f;
        // (Room for a large head, or the hair would end at the box's sides: a child's is a good deal larger beside its body.)
        float wide = MathF.Max(0.16f, rx + thick + 0.034f), ahead = MathF.Max(0.16f, cz + rz + thick + 0.034f), behind = MathF.Max(0.24f, rz - cz + thick + 0.09f);
        var min = pivot + new Vector3(-wide, low, -behind);
        var max = pivot + new Vector3(wide, cy + ry + 0.04f + Style.Of(0, 0.012f, 0.018f), ahead);
        // (Hanging hair's volume is all but covered by its locks: a coarser one does.)
        // (A drawn head and its hair are larger by about this much: the same number of cells round it.)
        float cell = (kind == "short" ? Cell : 0.0056f) * Style.Of(1, 1.17f, 1.25f);
        if (styled) cell *= PlayLook.Head;
        var f = Field.Create(min, max, cell);
        float over = Outfit.Worn(look);
        // Over the shoulders, the chest and the back it is groomed onto what is worn there.
        float Clad(float x, float y, float z) => body.Sample(x, y, z) - over * Smooth(m.ShoulderY + 0.07f, m.ShoulderY - 0.05f, y);
        System.Threading.Tasks.Parallel.For(0, f.Nz, k =>
        {
            int at = k * f.Nx * f.Ny;
            for (int j = 0; j < f.Ny; j++)
                for (int i = 0; i < f.Nx; i++, at++)
                {
                    float x = f.Ox + i * cell, y = f.Oy + j * cell, z = f.Oz + k * cell;
                    // (A shell that reaches a little way under the skin, or what is worn over it, so the edge you see is where it comes out of it.)
                    float skin = Clad(x, y, z);
                    float dd = Dist(x - pivot.X, y - pivot.Y, z - pivot.Z, skin);
                    f.Data[at] = Field.Smax(dd, -(skin + 0.007f), 0.003f);
                }
        });
        var surface = Outside(Field.DropCrumbs(f.Mesh()), Clad);
        d.AddSolid(f);

        // ------------------------------------------------------------- the locks over the volume
        Vector3 Hit(Vector3 dir)
        {
            var c = new Vector3(0, 0.125f, cz);
            float lo = 0.02f, hi = 0.25f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) / 2;
                var p = pivot + c + dir * mid;
                if (MathF.Min(f.Sample(p.X, p.Y, p.Z), body.Sample(p.X, p.Y, p.Z)) < 0) lo = mid; else hi = mid;
            }
            return c + dir * lo;
        }
        bool tied = style is "pony" or "tie";
        // A pony is tied high at the back of the crown; a tie low at the nape. Both hang a tail.
        bool bun = styled && style == "tie";
        var knot = tied ? Hit(new Vector3(0, bun ? 1.55f : style == "pony" ? styled ? 0.81f : 0.32f : -0.3f, -1).Normalized()) : Vector3.Zero;
        float tailLength = style == "pony" ? 0.28f : 0.24f;
        var tailStart = knot + new Vector3(0, 0, -0.01f);
        Vector3 TailAt(float t) => new(
            tailStart.X + (styled ? 0.054f * Smooth(0, 1, t) : 0.002f * MathF.Sin(t * 5)),
            tailStart.Y - t * tailLength * 0.95f + (styled ? 0.056f : 0.012f) * MathF.Sin(t * MathF.PI) * (style == "pony" ? 1 : 0.3f),
            tailStart.Z - (styled ? 0.078f : 0.03f) * MathF.Sin(MathF.Min(1, t * 1.6f) * MathF.PI * 0.5f) * (style == "pony" ? 1 : 0.5f) - 0.012f * MathF.Sin(t * MathF.PI) + 0.012f * t * t);
        if (tied && System.Environment.GetEnvironmentVariable("HEARTH_HAIR_DEBUG") == "1") GD.Print($"knot {knot} tail end {TailAt(1)} eyeY {eyeY} cy {cy} cz {cz} rz {rz}");
        var head = new HairLocks.Head
        {
            Style = style, Feminine = fem, Cy = cy, Cz = cz, Rx = rx, Ry = ry, Rz = rz,
            EyeY = eyeY, ChinY = chinY, FaceHalf = faceHalf, FringeY = fringeY, Part = part, Bottom = bottom, ShoulderY = shoulderY,
            Under = (x, y, z) => MathF.Min(f.Sample(x + pivot.X, y + pivot.Y, z + pivot.Z), Clad(x + pivot.X, y + pivot.Y, z + pivot.Z)),
            Body = (x, y, z) => Clad(x + pivot.X, y + pivot.Y, z + pivot.Z),
            Line = line.Inside,
            Knot = knot, Tail = tied && !bun ? TailAt : null, TailLength = tailLength,
        };
        int seed = style.GetHashCode() & 0x7fffffff;
        // (string.GetHashCode is randomised per run: a fixed hash keeps a person's hair the same.)
        seed = 0;
        foreach (char ch in style) seed = seed * 31 + ch;
        List<HairLocks.Lock>? locks;
        HairLocks.Swept? swept = null;
        using (Prof.Lap("hair: locks"))
        {
            locks = HairLocks.Plan(head, seed & 0x7fffffff);
            if (locks is not null) swept = HairLocks.Mesh(head, locks);
        }

        // ------------------------------------------------------------- the rig: chains the hanging hair and tails swing on
        var build = new HairBuild();
        var chains = new List<int[]>();
        float top = cy - 0.02f, span = top - bottom;
        bool hangs = kind != "short";
        float[] angles = kind == "long" ? [-2.1f, -1.05f, 0, 1.05f, 2.1f] : [-1.9f, -0.95f, 0, 0.95f, 1.9f];
        int links = kind == "long" ? 4 : 2;
        if (hangs)
        {
            var fan = new List<Vector3>();
            for (int c = 0; c < angles.Length; c++)
            {
                var chain = new int[links];
                for (int l = 0; l < links; l++)
                {
                    float y = top - span * l / links;
                    var rest = pivot + new Vector3(MathF.Sin(angles[c]) * rx * 0.9f, y, cz - MathF.Cos(angles[c]) * rz * 0.9f);
                    int id = boneBase + build.Bones.Count;
                    build.Bones.Add(new ExtraBone($"hair{c}_{l}", l == 0 ? Bone.Head : id - 1, rest));
                    chain[l] = id;
                }
                chains.Add(chain);
                for (int l = 0; l <= links; l++) fan.Add(l < links ? build.Bones[chain[l] - boneBase].Rest : build.Bones[chain[^1] - boneBase].Rest + new Vector3(0, -span / links, 0));
            }
            build.Swings.Add(new HairStrings(person, chains.ToArray(), fan.ToArray(), kind == "long" ? 0.12f : 0.2f, kind == "long" ? 0.02f : 0.08f, true));
        }
        int[]? tail = null;
        const int TailLinks = 5;
        if (tied && !bun)
        {
            tail = new int[TailLinks];
            for (int l = 0; l < TailLinks; l++)
            {
                int id = boneBase + build.Bones.Count;
                build.Bones.Add(new ExtraBone($"tail{l}", l == 0 ? Bone.Head : id - 1, pivot + TailAt(l / (float)TailLinks)));
                tail[l] = id;
            }
            // A tail is freer to swing than hair on the head.
            var points = new Vector3[TailLinks + 1];
            for (int l = 0; l <= TailLinks; l++) points[l] = pivot + TailAt(l / (float)TailLinks);
            build.Swings.Add(new HairStrings(person, [tail], points, 0.12f, 0.012f, false));
        }

        // Skinning: on the head; down the fall, between the two nearest chains at the link at that height; a tail along its chain.
        void Weigh(Vector3 lp, bool free, float along, int[] bones, float[] weights, int o)
        {
            bones[o] = Bone.Head; weights[o] = 1;
            for (int k = 1; k < 4; k++) { bones[o + k] = 0; weights[o + k] = 0; }
            if (free && tail is not null)
            {
                float s = Math.Clamp(along * TailLinks, 0, TailLinks - 0.001f);
                int l0 = (int)s;
                float hold = Smooth(0.06f, 0, along);
                bones[o] = Bone.Head; weights[o] = hold;
                bones[o + 1] = tail[l0]; weights[o + 1] = 1 - hold;
                return;
            }
            if (!hangs) return;
            float ss = Math.Clamp((top - lp.Y) / span * links, 0, links);
            float sway = Smooth(0, 0.6f, ss) * Smooth(chinY + 0.06f, chinY - 0.02f, lp.Y + (kind == "long" ? 0.06f : 0.04f));
            if (sway <= 0) return;
            int li = Math.Min(links - 1, (int)ss);
            float a = MathF.Atan2(lp.X, -(lp.Z - cz));
            int c0 = 0; float u = 0;
            if (a <= angles[0]) { c0 = 0; u = 0; }
            else if (a >= angles[^1]) { c0 = angles.Length - 2; u = 1; }
            else
            {
                while (c0 < angles.Length - 2 && a > angles[c0 + 1]) c0++;
                u = (a - angles[c0]) / (angles[c0 + 1] - angles[c0]);
            }
            bones[o] = Bone.Head; weights[o] = 1 - sway;
            bones[o + 1] = chains[c0][li]; weights[o + 1] = sway * (1 - u);
            bones[o + 2] = chains[c0 + 1][li]; weights[o + 2] = sway * u;
        }

        // The strands carry half their shade of the hair's colour (grey); the material multiplies the
        // colour in (Materials.SetHair), so a new hair colour needs no new mesh.
        var hair = new Color(0.5f, 0.5f, 0.5f);
        var root = hair * 0.6f; root.A = 1;
        var hairColor = LookPalette.Hair(look.HairColor);
        // Under a hat it lies pressed to the head.
        var hat = Hat.Of(person, d);
        {
            int n = surface.Positions.Length / 3;
            var verts = new Vector3[n]; var normals = new Vector3[n]; var colors = new Color[n]; var uvs = new Vector2[n]; var hem = new bool[n]; var inner = new float[n]; var facing = new Vector3[n];
            var bones = new int[n * 4]; var weights = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                float x = surface.Positions[v * 3], y = surface.Positions[v * 3 + 1], z = surface.Positions[v * 3 + 2];
                verts[v] = new Vector3(x, y, z);
                normals[v] = new Vector3(surface.Normals[v * 3], surface.Normals[v * 3 + 1], surface.Normals[v * 3 + 2]);
                // (Short tufts are lit as the head's round mass. Lit by its own surface, which turns down where it runs out at the
                // temple and over the ear, the volume between them was dark patches with a scalloped edge under a high sun.)
                facing[v] = normals[v];
                if (kind == "short" && locks is not null) normals[v] = normals[v].Lerp(HairLocks.Mass(head, verts[v] - pivot), 0.9f).Normalized();
                float ly = y - pivot.Y;
                float around = MathF.Atan2(x - pivot.X - part, z - pivot.Z + 0.012f);
                // (Cropped to the skin, its hairs are short: the pattern runs across it fine and never far.)
                uvs[v] = style == "buzz" ? new Vector2(around * 0.8f, ly * 34) : new Vector2(around * 0.5f, ly * 4);
                // The volume is the hair under the locks: darker, lighter on top where it shows. (Red: its shade; blue: how
                // dense it is, thinning out over the last centimetre before the hairline.)
                float lift = Smooth(0.08f, 0.2f, ly);
                var c = root.Lerp(hair, (locks is null ? 0.55f : kind == "short" ? 0.62f : 0) + 0.3f * lift);
                bool edge = kind == "short" || cap || z - pivot.Z > cz + rz * 0.2f;
                float dense = edge ? Smooth(0.0005f, style == "buzz" ? 0.050f : 0.017f, line.Inside(x - pivot.X, ly, z - pivot.Z)) : 1;
                if (styled && style == "buzz")
                    dense *= Smooth(0.082f, 0.185f, ly);
                if (styled && style == "sidepart")
                    c *= 1 - 0.38f * Smooth(0.007f, 0, MathF.Abs(x - pivot.X - part)) * lift;
                if (hangs && !cap)
                {
                    // Hanging, it stops short of the locks' ends (its foot faces down and is black in the shade), and thins down its front edge beside the neck.
                    float down = Smooth(eyeY, eyeY - 0.05f, ly);
                    float ends = Foot(z - pivot.Z), whole = (foot - ends) / 0.034f;
                    dense = MathF.Min(dense, Smooth(ends + 0.012f - 0.018f * whole, ends + (kind == "long" ? 0.075f : 0.06f - 0.052f * whole), ly));
                    float edgeZ = cz + rz * 0.42f;
                    if (kind == "long") edgeZ = MathF.Min(edgeZ, cz - 0.012f + 0.142f * (1 - Smooth(chinY + 0.115f, chinY + 0.045f, ly)));
                    dense = MathF.Min(dense, 1 - down * Smooth(edgeZ - 0.032f, edgeZ - 0.018f, z - pivot.Z));
                    c *= 1 - (style == "bob" ? 0.10f : 0.3f) * down;
                    // (What is seen of it behind the cheek is a mass of hair in the shade; lit as the underside it is, it was a black hole.)
                    inner[v] = 0.85f * down * Smooth(-0.5f, 0.6f, whole) * Smooth(0.7f, 0.1f, normals[v].Y);
                }
                hem[v] = edge && line.Inside(x - pivot.X, ly, z - pivot.Z) is > -0.002f and < 0.009f;
                colors[v] = new Color(c.R, 0.5f, dense, style == "buzz" ? 0.2f : styled ? 0.52f : 1);
                Weigh(verts[v] - pivot, false, 0, bones, weights, v * 4);
                if (styled) { var at = verts[v] - pivot; normals[v] = Groom.Turned(head, at, normals[v]); facing[v] = Groom.Turned(head, at, facing[v]); verts[v] = pivot + Groom.Shape(head, at); }
                if (inner[v] > 0) normals[v] = normals[v].Lerp(new Vector3(0, 0.8f, 0.6f), inner[v]).Normalized();
                if (hat is not null) verts[v] = hat.Press(verts[v]);
            }
            var index = new int[surface.Indices.Length];
            for (int t = 0; t < index.Length; t += 3) { index[t] = surface.Indices[t]; index[t + 1] = surface.Indices[t + 2]; index[t + 2] = surface.Indices[t + 1]; }
            // (The strands' grain runs down the hair: the tangent is down, laid on the surface.)
            var tangents = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                var nv = normals[v];
                var tv = (Vector3.Down - nv * Vector3.Down.Dot(nv));
                tv = tv.LengthSquared() > 1e-8f ? tv.Normalized() : Vector3.Back;
                tangents[v * 4] = tv.X; tangents[v * 4 + 1] = tv.Y; tangents[v * 4 + 2] = tv.Z; tangents[v * 4 + 3] = 1;
            }
            var volume = new MeshData { Verts = verts, Normals = normals, Colors = colors, Index = index, Bones = bones, Weights = weights, Uvs = uvs, Tangents = tangents, Lods = HairFar.Volume(verts, facing, index, pivot + new Vector3(0, 0.1f, cz), hem), LodSizes = HairFar.Sizes };
            if (style == "buzz") volume = HairFar.Lifted(volume, facing, hem);
            build.Meshes.Add(new SkinnedPiece("hair", volume, () => Materials.Hair(hairColor)) { Recolour = (m, l) => Materials.SetHair((ShaderMaterial)m, LookPalette.Hair(l.HairColor)) });
        }
        if (swept is not null && locks is not null && swept.Indices.Count > 0)
        {
            int n = swept.Positions.Count;
            var verts = new Vector3[n]; var normals = swept.Normals.ToArray(); var colors = new Color[n]; var uvs = swept.Uvs.ToArray();
            var bones = new int[n * 4]; var weights = new float[n * 4];
            var tip = hair * 1.25f;
            System.Threading.Tasks.Parallel.For(0, n, v =>
            {
                var lp = swept.Positions[v];
                verts[v] = (styled ? Groom.Shape(head, lp) : lp) + pivot;
                if (styled) normals[v] = Groom.Turned(head, lp, normals[v]);
                float along = swept.Along[v];
                var lk = locks[swept.LockOf[v]];
                var c = root.Lerp(hair, 0.45f + 0.55f * Smooth(0, 0.25f, along)).Lerp(tip, Smooth(0.6f, 1, along) * (kind == "short" ? 0.25f : 0.6f)) * swept.Shade[v];
                // (How much of the shine it takes: hair lying flat on the chest and shoulders catches the
                // whole highlight at once, and went grey beside the rest.)
                float shine = kind == "long" ? 1 - 0.7f * Smooth(chinY + 0.02f, chinY - 0.05f, lp.Y) : 1;
                if (styled) shine *= style == "bob" && lp.Z > cz + 0.046f ? 0.13f : style == "locs" ? 0.04f : style is "curls" or "coils" ? 0.19f : 0.42f;
                // (Red: its shade; green: how far across the lock; blue: how thinly its hairs are spread.)
                colors[v] = new Color(c.R, swept.Across[v] * 0.5f + 0.5f, lk.Sparse, shine);
                Weigh(lp, lk.Free, along, bones, weights, v * 4);
                if (hat is not null) verts[v] = hat.Press(verts[v]);
            });
            var index = swept.Indices.ToArray();
            var lods = new (float, int[])[swept.Far.Length];
            for (int l = 0; l < lods.Length; l++) lods[l] = (HairFar.Errors[l], swept.Far[l].ToArray());
            var tangents = new float[n * 4];
            for (int v = 0; v < n; v++) { var tv = swept.Tangents[v]; tangents[v * 4] = tv.X; tangents[v * 4 + 1] = tv.Y; tangents[v * 4 + 2] = tv.Z; tangents[v * 4 + 3] = 1; }
            build.Meshes.Add(new SkinnedPiece("locks", new MeshData { Verts = verts, Normals = normals, Colors = colors, Index = index, Bones = bones, Weights = weights, Uvs = uvs, Tangents = tangents, Lods = lods, LodSizes = HairFar.Sizes,
                // (Short tufts lie on the volume, which throws the same shadow.)
                NoShade = kind == "short" && !tied }, () => Materials.Locks(hairColor)) { Recolour = (m, l) => Materials.SetHair((ShaderMaterial)m, LookPalette.Hair(l.HairColor)) });
        }
        return build;
    }
}

/// <summary>
/// Hanging hair in motion: strings of points down the hair (each chain's joints and its tip), tied along
/// themselves and to the next chain, drawn back softly to how they are groomed and kept out of the head,
/// the neck, the shoulders, the chest and the upper arms (<see cref="ClothSolver"/>). Each link of a
/// chain is a bone turned from its joint toward the next.
/// </summary>
public sealed class HairStrings : Swing
{
    readonly int[][] _chains;
    readonly Vector3[] _rest;
    readonly Vector3 _head;
    readonly Vector3[] _joints;
    readonly int _links;
    readonly ClothSolver _hair;
    readonly BodyShell _shell;
    readonly Transform3D[] _world = new Transform3D[Bone.Count];

    /// <param name="chains">Each chain's bones, from the head down.</param>
    /// <param name="points">Each chain's joints and its tip at rest (body metres), chain after chain.</param>
    /// <param name="hold">How strongly the groom draws a point back at the root and at the tip (a share a step).</param>
    public HairStrings(ShapedPerson person, int[][] chains, Vector3[] points, float hold, float tipHold, bool fan)
    {
        _chains = chains; _rest = points; _joints = person.Plan.Joints; _head = _joints[Bone.Head];
        _links = chains[0].Length;
        int per = _links + 1;
        _shell = BodyShell.ForHair(person);
        _hair = new ClothSolver(points.Length, _shell.Count) { Skin = 0.022f, Gravity = 6, Carry = 0.75f, Drag = 1.2f, Damping = 4, Friction = 0.05f, Passes = 4, Lost = 0.42f };
        for (int c = 0; c < chains.Length; c++)
        {
            float hang = 0;
            for (int l = 0; l < per; l++)
            {
                int i = c * per + l;
                if (l == 0) { _hair.Pin(i); continue; }
                float along = l / (float)_links, length = (points[i] - points[i - 1]).Length();
                _hair.Tie(i - 1, i, length);
                // (From the root, which is held: hung from the point above, only the lower one moved, and a tail kept itself swinging.)
                hang += length;
                _hair.Hang(i, c * per, hang);
                if (l > 1) _hair.Tie(i - 2, i, (points[i] - points[i - 2]).Length(), 0, 0.3f);
                if (fan && c > 0) _hair.Tie(i, i - per, (points[i] - points[i - per]).Length(), 0.5f, 0.4f);
                _hair.Rule(i, 0.6f * along * per * length, hold + (tipHold - hold) * along);
            }
        }
        for (int b = 0; b < Bone.Count; b++) _world[b] = new Transform3D(Basis.Identity, _joints[b]);
        _shell.Pose(_hair.Body, _world, 1);
        for (int i = 0; i < points.Length; i++) _hair.Target[i] = _hair.Ride[i] = BodyShell.Num(points[i]);
        _hair.Cut();
    }

    /// <summary>
    /// Where the groom draws each point: with the head at the root, and the further down the more as it hangs from there.
    /// (Carried round with the head alone, long hair stood out level behind whoever bent over their work.) Not on a pillow,
    /// nor for a head laid back, where it lies as it was combed.
    /// </summary>
    void Groom(Transform3D head, bool lies)
    {
        var up = head.Basis.Y.Normalized();
        float lean = MathF.Acos(Math.Clamp(up.Y, -1, 1)), ahead = head.Basis.Z.Normalized().Y;
        // (Bent forward their face looks down; laid back it looks up.)
        float hangs = lies || lean < 1e-3f ? 0 : 1 - Math.Clamp((ahead - 0.35f) / 0.4f, 0, 1);
        hangs *= 1 - Math.Clamp((lean - 1.9f) / 0.6f, 0, 1);
        var axis = up.Cross(Vector3.Up);
        bool turns = hangs > 0 && axis.LengthSquared() > 1e-8f;
        if (turns) axis = axis.Normalized();
        int per = _links + 1;
        for (int c = 0; c < _chains.Length; c++)
        {
            var root = head * (_rest[c * per] - _head);
            for (int l = 0; l < per; l++)
            {
                int i = c * per + l;
                var from = head.Basis * (_rest[i] - _rest[c * per]);
                if (turns && l > 0) from = from.Rotated(axis, lean * hangs * 0.85f * MathF.Sqrt(l / (float)_links));
                _hair.Target[i] = _hair.Ride[i] = BodyShell.Num(root + from);
            }
        }
    }

    public ClothSolver Solver => _hair;
    public override void Restart() => _hair.Restart();

    public override void Tick(float dt, ExtraPose pose, in Around at)
    {
        for (int b = 0; b < Bone.Count; b++) _world[b] = at.World * pose.Global(b);
        Groom(_world[Bone.Head], at.Seat.On && at.Seat.Edge >= Ledge.Endless);
        if (at.Near > 0)
        {
            _shell.Pose(_hair.Body, _world, at.Scale);
            _hair.Size(at.Scale);
            _hair.Seat = at.Seat.Edge >= Ledge.Endless ? at.Seat : default;
            _hair.Wind = BodyShell.Num(at.Wind);
            _hair.Advance(dt);
        }
        else _hair.Restart();
        // Each link turned from its own joint toward the next point, in its parent's frame.
        var toHead = pose.Global(Bone.Head).AffineInverse() * at.World.AffineInverse();
        int per = _links + 1;
        for (int c = 0; c < _chains.Length; c++)
        {
            var turned = Quaternion.Identity;
            for (int l = 0; l < _links; l++)
            {
                int i = c * per + l;
                var from = System.Numerics.Vector3.Lerp(_hair.Target[i], _hair.Out[i], at.Near);
                var to = System.Numerics.Vector3.Lerp(_hair.Target[i + 1], _hair.Out[i + 1], at.Near);
                var way = toHead.Basis * new Vector3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
                var was = _rest[i + 1] - _rest[i];
                var full = way.LengthSquared() > 1e-10f ? new Quaternion(was.Normalized(), way.Normalized()) : turned;
                pose.Turn(_chains[c][l], turned.Inverse() * full);
                turned = full;
            }
        }
    }
}
