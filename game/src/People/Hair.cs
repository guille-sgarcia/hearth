using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>An extra bone the hair adds to the skeleton (body metres, rest basis identity).</summary>
public sealed record ExtraBone(string Name, int Parent, Vector3 Rest);

public sealed class HairBuild
{
    public readonly List<SkinnedPiece> Meshes = new();
    public readonly List<ExtraBone> Bones = new();
    public HairSwing? Swing;
}

/// <summary>
/// Hair as a groomed volume round the head (hair.ts' planHair: a dome fitted to the skull, the
/// hairline, the fall of hanging hair), meshed from a field at 4 mm and combed with fine ridges.
/// The web build grows its hair as locks (locks.ts) over this body; the locks are not ported.
/// Styles: long and waves (to the shoulder blades), bob and curls (to the jaw), and the short cuts
/// (crop, sidepart, buzz; pony and tie are drawn back as a close cap, their tail not yet made).
/// Hanging hair is skinned to a chain of bones off the head that <see cref="HairSwing"/> swings.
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
        if (OS.HasFeature("debug") && System.Environment.GetEnvironmentVariable("HEARTH_HAIR_DEBUG") == "1")
            GD.Print($"hair crown: front {front:F3} back {back:F3} rx {rx:F3} ry {ry:F3} cz {cz:F3} centre d {body.Sample(pivot.X, pivot.Y + cy, pivot.Z + cz):F3} pivot {pivot}");
        var dome = Field.Ellipsoid(new Vector3(0, cy, cz), new Vector3(rx * 0.985f, ry - 0.001f, rz * 0.985f));
        float eyeY = (person.EyeL.Y + person.EyeR.Y) / 2 - pivot.Y;
        float faceHalf = MathF.Abs(person.EyeL.X - person.EyeR.X) / 2 + (fem ? 0.03f : 0.034f);
        float chinY = eyeY - (fem ? 0.105f : 0.115f);
        float shoulderY = m.ShoulderY - pivot.Y;

        float thick = kind switch { "long" => 0.014f, "bob" => style == "curls" ? 0.022f : 0.017f, _ => style == "buzz" ? 0.003f : 0.011f };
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
            float dd = dome.Dist(x, y, z) - thick * (kind == "short" ? 0.35f + 0.65f * Smooth(0.1f, 0.18f, y) : 1);
            if (kind != "short")
            {
                // The fall: from the crown down to the ends, a little fuller toward them; long hair
                // follows the back down behind the shoulders.
                float t = Smooth(cy, bottom, y);
                float fx = rx + thick + (kind == "bob" ? 0.012f : 0.004f) * t;
                float fz = rz + thick * 0.8f + 0.004f * t;
                float fcz = cz - (kind == "long" ? 0.05f * Smooth(chinY, chinY - 0.12f, y) : 0.006f * t);
                if (kind == "long") fx -= 0.008f * Smooth(chinY + 0.02f, chinY - 0.06f, y);
                float ex = x / fx, ez = (z - fcz) / fz;
                float fall = (MathF.Sqrt(ex * ex + ez * ez) - 1) * MathF.Min(fx, fz);
                fall = MathF.Max(fall, bottom - y + (kind == "bob" ? 0.012f * Smooth(0.5f, 0, (z - cz) / rz) : 0.02f * MathF.Abs(x) / fx));
                fall = MathF.Max(fall, y - cy);
                // Long hair in front of the shoulders: none; it hangs behind them.
                if (kind == "long") fall = Field.Smax(fall, (z - cz - 0.01f) * Smooth(chinY + 0.01f, chinY - 0.03f, y), 0.01f);
                dd = Field.Smin(dd, fall, 0.03f);
            }
            // Close over the skull where the dome passes inside it (the back of the head, behind the ears).
            float scalp = skin - (kind == "short" ? (style == "buzz" ? 0.003f : 0.0075f) : 0.008f);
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

        var build = new HairBuild();
        // The chain the hanging hair swings on: from the back of the crown down to the ends.
        var chain = new List<int>();
        if (kind != "short")
        {
            int links = kind == "long" ? 3 : 2;
            float top = cy - 0.02f, span = top - bottom;
            for (int l = 0; l < links; l++)
            {
                float y = top - span * l / links;
                var rest = pivot + new Vector3(0, y, cz - rz * 0.5f);
                int first = boneBase;
                build.Bones.Add(new ExtraBone($"hair{l}", l == 0 ? Bone.Head : first + l - 1, rest));
                chain.Add(first + l);
            }
        }

        int n = surface.Positions.Length / 3;
        var verts = new Vector3[n]; var normals = new Vector3[n]; var colors = new Color[n]; var uvs = new Vector2[n];
        var bones = new int[n * 4]; var weights = new float[n * 4];
        var hair = Hex.Linear(look.HairColor);
        var root = hair * 0.6f; root.A = 1;
        for (int v = 0; v < n; v++)
        {
            float x = surface.Positions[v * 3], y = surface.Positions[v * 3 + 1], z = surface.Positions[v * 3 + 2];
            verts[v] = new Vector3(x, y, z);
            normals[v] = new Vector3(surface.Normals[v * 3], surface.Normals[v * 3 + 1], surface.Normals[v * 3 + 2]);
            float ly = y - pivot.Y;
            float around = MathF.Atan2(x - pivot.X - part, z - pivot.Z + 0.012f);
            uvs[v] = new Vector2(around * 0.5f, ly * 4);
            // Darker deep in the hair and at the line, lighter on top.
            float lift = Smooth(0.08f, 0.2f, ly);
            var c = root.Lerp(hair, 0.55f + 0.45f * lift); c.A = 1;
            colors[v] = c;
            bones[v * 4] = Bone.Head; weights[v * 4] = 1;
            if (chain.Count > 0)
            {
                // Down the fall the hair hangs from the chain: the nearer link, blended to the next.
                float top = cy - 0.02f, span = top - bottom;
                float s = Math.Clamp((top - ly) / span * chain.Count, 0, chain.Count);
                float sway = Smooth(0, 0.6f, s) * Smooth(chinY + 0.06f, chinY - 0.02f, ly + (kind == "long" ? 0.06f : 0.04f));
                if (sway > 0)
                {
                    int l0 = Math.Min(chain.Count - 1, (int)s);
                    float t = s - l0;
                    int l1 = Math.Min(chain.Count - 1, l0 + 1);
                    bones[v * 4] = Bone.Head; weights[v * 4] = 1 - sway;
                    bones[v * 4 + 1] = chain[l0]; weights[v * 4 + 1] = sway * (l1 == l0 ? 1 : 1 - t);
                    bones[v * 4 + 2] = chain[l1]; weights[v * 4 + 2] = l1 == l0 ? 0 : sway * t;
                }
            }
        }
        var index = new int[surface.Indices.Length];
        for (int t = 0; t < index.Length; t += 3) { index[t] = surface.Indices[t]; index[t + 1] = surface.Indices[t + 2]; index[t + 2] = surface.Indices[t + 1]; }
        build.Meshes.Add(new SkinnedPiece("hair", () => BodyMesh.Skinned(verts, normals, colors, index, bones, weights, uvs), Materials.Hair));
        if (chain.Count > 0) build.Swing = new HairSwing(chain.ToArray(), kind == "long" ? 0.9f : 0.5f, (cy - 0.02f - bottom) / chain.Count);
        d.AddSolid(f);
        return build;
    }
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
    public const float Stiff = 38, Damp = 4.5f;

    readonly float _lastLen;
    public HairSwing(int[] chain, float give, float lastLen) { _chain = chain; _give = give; _lastLen = lastLen; }

    public void Tick(float dt, Person person)
    {
        var fig = person.Figure;
        var sk = fig?.Skeleton;
        if (sk is null || dt <= 0) return;
        dt = MathF.Min(dt, 1 / 30f);
        if (!_started) { _tip = new Vector3[_chain.Length]; _prev = new Vector3[_chain.Length]; _root = new Vector3[_chain.Length]; }
        var world = sk.GlobalTransform;
        var wind = Wind.Now * person.Shelter;
        for (int l = 0; l < _chain.Length; l++)
        {
            int b = _chain[l];
            sk.SetBonePoseRotation(b, Quaternion.Identity);
            var self = world * sk.GetBoneGlobalPose(b);
            // The link's rest direction: to the next link, or on down for the last.
            Vector3 restLocal = l + 1 < _chain.Length ? sk.GetBoneRest(_chain[l + 1]).Origin : new Vector3(0, -_lastLen, 0);
            float len = restLocal.Length();
            var restDir = restLocal / len;
            var origin = self.Origin;
            var want = origin + self.Basis * restLocal;
            if (!_started) { _tip[l] = _prev[l] = want; _root[l] = origin; continue; }
            var vel = (_tip[l] - _prev[l]) / dt;
            // Damped against the root's own motion (else walking reads as a gale), plus a little air.
            var carried = (origin - _root[l]) / dt;
            _root[l] = origin;
            // Gravity hangs it, the wind blows it (drag grows with the wind's speed), stiffness holds the groom.
            var force = (want - _tip[l]) * Stiff - (vel - carried) * Damp - carried * (0.5f * _give) + new Vector3(0, -2.5f, 0) + wind * (0.35f * _give) + wind * MathF.Abs(Wind.GustNoise(Wind.Time * 3.1f + l)) * 0.25f * _give;
            _prev[l] = _tip[l];
            _tip[l] += vel * dt + force * dt * dt;
            // Kept at its length from the link's root.
            var off = _tip[l] - origin;
            if (off.LengthSquared() < 1e-10f) off = want - origin;
            _tip[l] = origin + off.Normalized() * len * fig!.Scaled.Scale.X;
            // Turned toward the tip, in the link's own frame (at most so far, so it never folds back).
            var localDir = (self.Basis.Inverse() * off).Normalized();
            float angle = restDir.AngleTo(localDir);
            if (angle < 1e-4f) continue;
            var axis = restDir.Cross(localDir);
            if (axis.LengthSquared() < 1e-10f) continue;
            angle = MathF.Min(angle, 0.9f);
            sk.SetBonePoseRotation(b, new Quaternion(axis.Normalized(), angle));
        }
        _started = true;
    }
}
