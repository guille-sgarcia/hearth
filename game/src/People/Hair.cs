using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>An extra bone the hair adds to the skeleton (body metres, rest basis identity).</summary>
public sealed record ExtraBone(string Name, int Parent, Vector3 Rest);

public sealed class HairBuild
{
    public readonly List<SkinnedPiece> Meshes = new();
    public readonly List<ExtraBone> Bones = new();
    public readonly List<HairSwing> Swings = new();
}

/// <summary>
/// Hair: a groomed volume round the head (hair.ts' planHair: a dome fitted to the skull, the
/// hairline, the fall of hanging hair), meshed from a field at 4 mm, with clumped locks grown over
/// it (<see cref="HairLocks"/>, locks.ts). Styles: long and waves (to the shoulder blades), bob
/// and curls (to the jaw), the short cuts (crop, sidepart; buzz is the close volume alone), and
/// the tied styles: pony (tied high at the crown) and tie (tied low at the nape), each with a tail.
/// Rigged as hairrig.ts does it: hanging hair on a fan of chains round the head, each vertex skinned
/// between its two nearest chains at the link at its height; a tail on its own chain. Each chain is
/// a <see cref="HairSwing"/>.
/// </summary>
public static class HairBuilder
{
    const float Cell = 0.004f;

    static float Smooth(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static HairBuild? Build(ShapedPerson person, Dressing d, int boneBase)
    {
        var look = person.Look;
        string style = look.Hair;
        if (style == "bald") return null;
        string kind = style is "long" or "waves" ? "long" : style is "bob" or "curls" ? "bob" : "short";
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
        float chinY = eyeY - (fem ? 0.105f : 0.115f);
        float shoulderY = m.ShoulderY - pivot.Y;

        // (A buzz is a close, even cap: thick enough to be a solid shell at the field's 4 mm cells, never shredded.)
        float thick = kind switch { "long" => 0.014f, "bob" => style == "curls" ? 0.022f : 0.017f, _ => style == "buzz" ? 0.0085f : 0.011f };
        float fringeY = kind == "bob" && style != "curls" ? eyeY + 0.03f : eyeY + (fem ? 0.058f : 0.064f);
        float part = style == "sidepart" ? -0.028f : kind == "long" ? 0.016f : 0;
        float bottom = kind switch { "long" => shoulderY - (style == "waves" ? 0.14f : 0.17f), "bob" => chinY - 0.012f, _ => 0 };

        // Where the short cuts stop: the hairline round the head, low at the nape, over the ears at the sides.
        float ShortLine(float x, float z)
        {
            float a = MathF.Abs(MathF.Atan2(x, z - cz)); // 0 at the front, pi at the back
            float side = eyeY + 0.02f, nape = eyeY - 0.07f;
            return a < 1.2f ? fringeY + (side - fringeY) * Smooth(0.7f, 1.2f, a) : side + (nape - side) * Smooth(1.6f, 2.2f, a);
        }

        float Dist(float x, float y, float z, float skin)
        {
            // The dome, grown by the hair's depth: fuller on top, close over the sides of a short cut.
            float dd = dome.Dist(x, y, z) - thick * (style == "buzz" ? 1 : kind == "short" ? 0.35f + 0.65f * Smooth(0.1f, 0.18f, y) : 1);
            if (kind != "short")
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
                fall = MathF.Max(fall, bottom - y + (kind == "bob" ? 0.012f * Smooth(0.5f, 0, (z - cz) / rz) : 0.02f * MathF.Abs(x) / fx));
                fall = MathF.Max(fall, y - cy - ry * 0.85f);
                // Long hair in front of the shoulders: none; it hangs behind them. (Brought in from well
                // inside the hair: scaled up from nothing, the cut took the whole fall away above the chin
                // and left the nape bare.)
                if (kind == "long") fall = Field.Smax(fall, z - cz - 0.01f - 0.12f * (1 - Smooth(chinY + 0.075f, chinY + 0.005f, y)), 0.01f);
                dd = Field.Smin(dd, fall, 0.03f - 0.026f * Smooth(cy - 0.05f, cy + 0.03f, y));
            }
            // Close over the skull where the dome passes inside it (the back of the head, behind the ears).
            float scalp = skin - (kind == "short" ? (style == "buzz" ? 0.0095f : 0.0075f) : 0.008f);
            scalp = MathF.Max(scalp, (kind == "short" ? eyeY - 0.08f : eyeY - 0.02f) - y);
            dd = Field.Smin(dd, scalp, 0.008f);
            // The face is left bare: in front, under the fringe, between the temples.
            float faceCut = MathF.Max(MathF.Max(MathF.Abs(x) - faceHalf, y - fringeY), cz + rz * 0.35f - z);
            dd = Field.Smax(dd, -faceCut, 0.008f);
            if (kind == "short") dd = Field.Smax(dd, ShortLine(x, z) - y, 0.006f);
            // Combed: fine ridges running down from the part.
            float around = MathF.Atan2(x - part, z + 0.012f);
            float ridge = MathF.Sin(around * 60 + MathF.Sin(y * 23 + around * 3) * 0.5f) * 0.5f + MathF.Sin(around * 23 + 1.7f) * 0.5f;
            dd -= ridge * (kind == "short" ? 0.0004f : 0.0007f + 0.0016f * Smooth(0.12f, 0.0f, y));
            if (style == "waves" && y < 0.1f) dd += MathF.Sin(y * 46 + MathF.Atan2(x, z) * 2) * 0.004f * MathF.Min(1, (0.1f - y) * 12);
            if (style == "curls") dd -= 0.003f * MathF.Sin(x * 380 + y * 120) * MathF.Sin(y * 360 + z * 130) * MathF.Sin(z * 390 + x * 110);
            return dd;
        }

        float low = kind == "short" ? eyeY - 0.09f : bottom - 0.02f;
        var min = pivot + new Vector3(-0.16f, low, -0.24f);
        var max = pivot + new Vector3(0.16f, cy + ry + 0.04f, 0.16f);
        var f = Field.Create(min, max, Cell);
        System.Threading.Tasks.Parallel.For(0, f.Nz, k =>
        {
            int at = k * f.Nx * f.Ny;
            for (int j = 0; j < f.Ny; j++)
                for (int i = 0; i < f.Nx; i++, at++)
                {
                    float x = f.Ox + i * Cell, y = f.Oy + j * Cell, z = f.Oz + k * Cell;
                    // Never inside the head, neck or back.
                    float skin = body.Sample(x, y, z);
                    float dd = Dist(x - pivot.X, y - pivot.Y, z - pivot.Z, skin);
                    f.Data[at] = Field.Smax(dd, -(skin - 0.002f), 0.004f);
                }
        });
        var surface = Field.DropCrumbs(f.Mesh());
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
        var knot = tied ? Hit(new Vector3(0, style == "pony" ? 0.32f : -0.3f, -1).Normalized()) : Vector3.Zero;
        float tailLength = style == "pony" ? 0.28f : 0.24f;
        var tailStart = knot + new Vector3(0, 0, -0.01f);
        Vector3 TailAt(float t) => new(
            tailStart.X + 0.002f * MathF.Sin(t * 5),
            tailStart.Y - t * tailLength * 0.95f + 0.012f * MathF.Sin(t * MathF.PI) * (style == "pony" ? 1 : 0.3f),
            tailStart.Z - 0.03f * MathF.Sin(MathF.Min(1, t * 1.6f) * MathF.PI * 0.5f) * (style == "pony" ? 1 : 0.5f) - 0.012f * MathF.Sin(t * MathF.PI) + 0.012f * t * t);
        if (tied && System.Environment.GetEnvironmentVariable("HEARTH_HAIR_DEBUG") == "1") GD.Print($"knot {knot} tail end {TailAt(1)} eyeY {eyeY} cy {cy} cz {cz} rz {rz}");
        var head = new HairLocks.Head
        {
            Style = style, Feminine = fem, Cy = cy, Cz = cz, Rx = rx, Ry = ry, Rz = rz,
            EyeY = eyeY, ChinY = chinY, FaceHalf = faceHalf, FringeY = fringeY, Part = part, Bottom = bottom, ShoulderY = shoulderY,
            Under = (x, y, z) => MathF.Min(f.Sample(x + pivot.X, y + pivot.Y, z + pivot.Z), body.Sample(x + pivot.X, y + pivot.Y, z + pivot.Z)),
            Body = (x, y, z) => body.Sample(x + pivot.X, y + pivot.Y, z + pivot.Z),
            Line = (x, y, z) => y - ShortLine(x, z),
            Knot = knot, Tail = tied ? TailAt : null, TailLength = tailLength,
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
        int links = kind == "long" ? 3 : 2;
        if (hangs)
        {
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
                build.Swings.Add(new HairSwing(chain, kind == "long" ? 0.9f : 0.45f, span / links, kind == "long" ? 46 : 60, 7) { Collide = true, MostBend = kind == "long" ? 0.4f : 0.9f });
            }
        }
        int[]? tail = null;
        const int TailLinks = 4;
        if (tied)
        {
            tail = new int[TailLinks];
            for (int l = 0; l < TailLinks; l++)
            {
                int id = boneBase + build.Bones.Count;
                build.Bones.Add(new ExtraBone($"tail{l}", l == 0 ? Bone.Head : id - 1, pivot + TailAt(l / (float)TailLinks)));
                tail[l] = id;
            }
            // A tail is freer to swing than hair on the head (RIG_STYLES.tail).
            var last = TailAt(1) - TailAt((TailLinks - 1f) / TailLinks);
            build.Swings.Add(new HairSwing(tail, 1.3f, last.Length(), 30, 3.6f) { Collide = true });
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
            // (Long hair in front lies on the chest, which holds it: it swings less than what hangs free behind.)
            if (kind == "long") sway *= 1 - 0.65f * Smooth(cz, cz + 0.04f, lp.Z);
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
        {
            int n = surface.Positions.Length / 3;
            var verts = new Vector3[n]; var normals = new Vector3[n]; var colors = new Color[n]; var uvs = new Vector2[n];
            var bones = new int[n * 4]; var weights = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                float x = surface.Positions[v * 3], y = surface.Positions[v * 3 + 1], z = surface.Positions[v * 3 + 2];
                verts[v] = new Vector3(x, y, z);
                normals[v] = new Vector3(surface.Normals[v * 3], surface.Normals[v * 3 + 1], surface.Normals[v * 3 + 2]);
                float ly = y - pivot.Y;
                float around = MathF.Atan2(x - pivot.X - part, z - pivot.Z + 0.012f);
                uvs[v] = new Vector2(around * 0.5f, ly * 4);
                // The volume is the hair under the locks: darker, lighter on top where it shows.
                float lift = Smooth(0.08f, 0.2f, ly);
                var c = root.Lerp(hair, (locks is null ? 0.55f : 0.35f) + 0.45f * lift); c.A = 1;
                colors[v] = c;
                Weigh(verts[v] - pivot, false, 0, bones, weights, v * 4);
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
            build.Meshes.Add(new SkinnedPiece("hair", new MeshData { Verts = verts, Normals = normals, Colors = colors, Index = index, Bones = bones, Weights = weights, Uvs = uvs, Tangents = tangents }, () => Materials.Hair(hairColor)) { Recolour = (m, l) => Materials.SetHair((ShaderMaterial)m, LookPalette.Hair(l.HairColor)) });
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
                verts[v] = lp + pivot;
                float along = swept.Along[v];
                var lk = locks[swept.LockOf[v]];
                var c = root.Lerp(hair, 0.55f + 0.45f * Smooth(0, 0.35f, along)).Lerp(tip, Smooth(0.6f, 1, along) * 0.6f) * swept.Shade[v];
                // (How much of the shine it takes: hair lying flat on the chest and shoulders catches the
                // whole highlight at once, and went grey beside the rest.)
                c.A = kind == "long" ? 1 - 0.7f * Smooth(chinY + 0.02f, chinY - 0.05f, lp.Y) : 1;
                colors[v] = c;
                Weigh(lp, lk.Free, along, bones, weights, v * 4);
            });
            var index = swept.Indices.ToArray();
            var tangents = new float[n * 4];
            for (int v = 0; v < n; v++) { var tv = swept.Tangents[v]; tangents[v * 4] = tv.X; tangents[v * 4 + 1] = tv.Y; tangents[v * 4 + 2] = tv.Z; tangents[v * 4 + 3] = 1; }
            build.Meshes.Add(new SkinnedPiece("locks", new MeshData { Verts = verts, Normals = normals, Colors = colors, Index = index, Bones = bones, Weights = weights, Uvs = uvs, Tangents = tangents }, () => Materials.Locks(hairColor)) { Recolour = (m, l) => Materials.SetHair((ShaderMaterial)m, LookPalette.Hair(l.HairColor)) });
        }
        return build;
    }
}

/// <summary>The bones the clothes and hair add, posed over the body's own (skeleton space, body metres).</summary>
public sealed class ExtraPose
{
    readonly Transform3D[] _body = new Transform3D[Bone.Count];
    readonly int[] _parent;
    readonly Vector3[] _rest;
    public readonly Quaternion[] Rot;

    public ExtraPose(List<ExtraBone> bones, Vector3[] joints)
    {
        _parent = new int[bones.Count]; _rest = new Vector3[bones.Count]; Rot = new Quaternion[bones.Count];
        for (int i = 0; i < bones.Count; i++)
        {
            _parent[i] = bones[i].Parent;
            _rest[i] = bones[i].Rest - (bones[i].Parent < Bone.Count ? joints[bones[i].Parent] : bones[bones[i].Parent - Bone.Count].Rest);
            Rot[i] = Quaternion.Identity;
        }
    }

    public int Count => _rest.Length;
    public void Body(Transform3D[] frames) => Array.Copy(frames, _body, Bone.Count);
    public Vector3 Rest(int bone) => _rest[bone - Bone.Count];
    public void Turn(int bone, Quaternion q) => Rot[bone - Bone.Count] = q;
    public Transform3D Global(int bone) => bone < Bone.Count ? _body[bone] : Global(_parent[bone - Bone.Count]) * new Transform3D(new Basis(Rot[bone - Bone.Count]), _rest[bone - Bone.Count]);
}

/// <summary>
/// Swings the hair's bone chain (and could swing a hem's): each link is a damped point mass
/// at its tip, pulled back toward where the head carries it, pushed by gravity and the wind
/// (a light port of swing.ts). Runs after the pose each frame.
/// </summary>
public sealed class HairSwing
{
    readonly int[] _chain;
    readonly float _give;
    Vector3[] _tip = [], _prev = [], _root = [];
    bool _started;
    readonly float _stiff, _damp;
    /// <summary>The most one link turns, radians (the links of a chain add up: long hair, let go this far at each, whipped level when someone set off).</summary>
    public float MostBend = 0.9f;
    /// <summary>Kept out of the body's proxies (the head, neck and upper back).</summary>
    public bool Collide;

    static Vector3 Closest(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a;
        float t = Math.Clamp((p - a).Dot(ab) / MathF.Max(1e-9f, ab.LengthSquared()), 0, 1);
        return a + ab * t;
    }

    /// <summary>Out of the proxies, but never further than where the link hangs at rest (<paramref name="rest"/>) is: hair that lies on the head at rest stays.</summary>
    static Vector3 KeepOut(Vector3 p, Vector3 rest, ExtraPose sk, Transform3D world, float scale)
    {
        var head = world * sk.Global(Bone.Head);
        var neck = (world * sk.Global(Bone.Neck)).Origin;
        var chest = (world * sk.Global(Bone.Chest)).Origin;
        var up = head.Basis.Y.Normalized();
        var back = -head.Basis.Z.Normalized();
        Vector3 Out(Vector3 q, Vector3 c, Vector3 cRest, float r)
        {
            r = MathF.Min(r, (rest - cRest).Length() - 0.002f * scale);
            var d = q - c;
            float l = d.Length();
            return l < r && l > 1e-6f ? c + d / l * r : q;
        }
        var skull = head.Origin + up * (0.1f * scale) + back * (0.01f * scale);
        p = Out(p, skull, skull, 0.1f * scale);
        p = Out(p, Closest(neck, head.Origin, p), Closest(neck, head.Origin, rest), 0.062f * scale);
        Vector3 b0 = chest + back * (0.01f * scale), b1 = neck + back * (0.01f * scale);
        p = Out(p, Closest(b0, b1, p), Closest(b0, b1, rest), 0.115f * scale);
        return p;
    }

    readonly float _lastLen;
    public HairSwing(int[] chain, float give, float lastLen, float stiff = 38, float damp = 4.5f) { _chain = chain; _give = give; _lastLen = lastLen; _stiff = stiff; _damp = damp; }

    public void Tick(float dt, ExtraPose sk, Transform3D world, float scale, Vector3 wind)
    {
        if (dt <= 0) return;
        dt = MathF.Min(dt, 1 / 30f);
        if (!_started) { _tip = new Vector3[_chain.Length]; _prev = new Vector3[_chain.Length]; _root = new Vector3[_chain.Length]; }
        for (int l = 0; l < _chain.Length; l++)
        {
            int b = _chain[l];
            sk.Turn(b, Quaternion.Identity);
            var self = world * sk.Global(b);
            // The link's rest direction: to the next link, or on down for the last.
            Vector3 restLocal = l + 1 < _chain.Length ? sk.Rest(_chain[l + 1]) : new Vector3(0, -_lastLen, 0);
            float len = restLocal.Length();
            var restDir = restLocal / len;
            var origin = self.Origin;
            var want = origin + self.Basis * restLocal;
            // (Put somewhere else at once, as when a figure is placed: it starts again from rest there, not thrown.)
            if (!_started || (origin - _root[l]).LengthSquared() > 0.09f || (origin - _root[l]).Length() / dt > 6) { _tip[l] = _prev[l] = want; _root[l] = origin; continue; }
            var vel = (_tip[l] - _prev[l]) / dt;
            // Damped against the root's own motion (else walking reads as a gale), plus a little air.
            var carried = (origin - _root[l]) / dt;
            _root[l] = origin;
            // Gravity hangs it, the wind blows it (drag grows with the wind's speed), stiffness holds the groom.
            var force = (want - _tip[l]) * _stiff - (vel - carried) * _damp - carried * (0.5f * _give) + new Vector3(0, -2.5f, 0) + wind * (0.35f * _give) + wind * MathF.Abs(Wind.GustNoise(Wind.Time * 3.1f + l)) * 0.25f * _give;
            _prev[l] = _tip[l];
            _tip[l] += vel * dt + force * dt * dt;
            // Kept out of the head, the neck and the upper back (capsules on the bones, as hairrig.ts's proxies).
            if (Collide) _tip[l] = KeepOut(_tip[l], want, sk, world, scale);
            // Kept at its length from the link's root.
            var off = _tip[l] - origin;
            if (off.LengthSquared() < 1e-10f) off = want - origin;
            _tip[l] = origin + off.Normalized() * len * scale;
            // Turned toward the tip, in the link's own frame (at most so far, so it never folds back).
            var localDir = (self.Basis.Inverse() * off).Normalized();
            float angle = restDir.AngleTo(localDir);
            if (angle < 1e-4f) continue;
            var axis = restDir.Cross(localDir);
            if (axis.LengthSquared() < 1e-10f) continue;
            angle = MathF.Min(angle, MostBend);
            sk.Turn(b, new Quaternion(axis.Normalized(), angle));
        }
        _started = true;
    }
}
