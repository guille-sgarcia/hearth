using System;
using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Hair on the face: where each style grows, worked out from the person's own mouth, nose, chin and ears; the short hairs
/// and roots the skin's shader draws there (<see cref="Shader"/>); and, for every style longer than stubble, tufts grown
/// out of the skin, combed as a beard lies (off the middle of the lip, down the cheeks, forward under the jaw). A tuft
/// moves with the point of skin it grows from, so a beard opens with the mouth.
/// </summary>
public readonly struct Beard
{
    static readonly string[] Styles = ["none", "stubble", "moustache", "goatee", "strap", "sideburns", "short", "full"];

    /// <summary>The style's number in <see cref="Styles"/>.</summary>
    public readonly int Style;
    readonly float _eyeY, _mouthY, _mouthZ, _half, _lipTop, _lipLow, _noseY, _tipZ, _chin, _ear, _lobe, _cz;

    public Beard(ShapedPerson person)
    {
        Style = Math.Max(0, Array.IndexOf(Styles, StyleOf(person.Look)));
        if (Style == 0) { this = default; return; }
        var f = new FaceSpots(person);
        var line = new Hairline(person);
        _cz = line.Pivot.Z + line.Cz;
        _eyeY = f.EyeY; _mouthY = f.MouthY; _mouthZ = f.MouthZ; _half = f.Half; _lipTop = f.LipTop; _lipLow = f.LipLow;
        _noseY = MathF.Max(f.NoseBase, f.LipTop + 0.008f); _tipZ = f.Tip.Z; _chin = f.Chin; _lobe = f.Lobe.Y;
        _ear = Math.Clamp(MathF.Atan2(f.Lobe.X, f.Lobe.Z - _cz) - 0.12f, 1.1f, 1.45f);
    }

    public static string StyleOf(Appearance look) => look.Text("facialHair", "none");
    /// <summary>The style as the figure's cut knows it: stubble is only paint, so it needs no new figure.</summary>
    public static string Grown(Appearance look) => StyleOf(look) is var s && s == "stubble" ? "none" : s;

    /// <summary>Its own colour, or the hair's.</summary>
    public static Rgb Colour(Appearance look)
    {
        var own = look.Text("beardColor");
        var c = LookPalette.Hair(own != "" ? own : look.HairColor);
        // (Unless chosen, it grows in the hair's own tone and a little darker: never in a dye.)
        if (own == "") c = Individual.Undyed(c) * 0.78f;
        // (Light goes through short hair: black drawn as black was a hole in the face.)
        return new Rgb(MathF.Max(c.R, 0.017f), MathF.Max(c.G, 0.012f), MathF.Max(c.B, 0.010f));
    }

    static float Ease(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>How fully the style covers the skin at a point of it (body metres), 0 to 1.</summary>
    public float Cover(Vector3 p)
    {
        if (Style == 0) return 0;
        float x = MathF.Abs(p.X), a = MathF.Atan2(x, p.Z - _cz), y = p.Y;
        float corner = MathF.Atan2(_half * 1.25f, _mouthZ - 0.012f - _cz), fwd = Math.Clamp((_ear - a) / (_ear - corner), 0, 1);
        // The red is never covered.
        float u = MathF.Min(1, x / _half), arch = 1 - u * u;
        float top = Mathf.Lerp(_mouthY, _lipTop, arch), low = Mathf.Lerp(_mouthY, _lipLow, arch);
        float bare = 1 - (1 - Ease(_half, _half + 0.003f, x)) * Ease(low - 0.0025f, low - 0.0008f, y) * (1 - Ease(top + 0.0004f, top + 0.0018f, y)) * Ease(Before, Before + 0.01f, p.Z);
        float over = y + 0.007f * Ease(_half * 0.7f, _half * 1.2f, x);
        float lip = (1 - Ease(_half * 0.86f, _half * 1.14f, x)) * Ease(top - 0.001f, top + 0.0012f, over)
            * (1 - Ease(_noseY - 0.0025f, _noseY + 0.001f, y + 0.006f * Ease(0.006f, 0.024f, x))) * (1 - Ease(_tipZ - 0.013f, _tipZ - 0.008f, p.Z)) * Ease(Before, Before + 0.01f, p.Z);
        float cheekTop = Mathf.Lerp(_eyeY - 0.012f, _mouthY + 0.010f, Ease(0.08f, 0.85f, fwd));
        float cheek = 1 - Ease(cheekTop - 0.004f, cheekTop + 0.003f, y), front = 1 - Ease(_ear - 0.01f, _ear + 0.05f, a);
        float neckLow = Mathf.Lerp(_lobe - 0.012f, _chin - 0.010f, Ease(0, 0.6f, fwd)), neck = Ease(neckLow - 0.004f, neckLow + 0.004f, y);
        float jaw = Mathf.Lerp(_lobe - 0.008f, _chin + 0.004f, Ease(0, 0.9f, fwd));
        float grown = 0;
        switch (Style)
        {
            case 1: case 6: case 7: grown = MathF.Max(lip, cheek * neck * front); break;
            case 2: grown = lip; break;
            case 3:
                float wide = _half * (0.95f - 0.3f * Ease(_lipLow - 0.012f, _chin, y));
                float chin = (1 - Ease(wide - 0.009f, wide + 0.003f, x + 0.35f * MathF.Max(0, _chin + 0.012f - y))) * (1 - Ease(_lipLow - 0.011f, _lipLow - 0.002f, y + 0.25f * x)) * Ease(_chin - 0.008f, _chin - 0.003f, y) * Ease(Before - 0.01f, Before, p.Z);
                grown = MathF.Max(lip, chin); break;
            case 4:
                float band = (1 - Ease(jaw + 0.010f, jaw + 0.015f, y)) * Ease(jaw - 0.014f, jaw - 0.009f, y);
                grown = cheek * front * MathF.Max(band * neck, (1 - Ease(0.12f, 0.24f, fwd)) * Ease(jaw - 0.006f, jaw, y)); break;
            case 5: grown = front * (1 - Ease(0.2f, 0.34f, fwd)) * Ease(_lobe + 0.004f, _lobe + 0.012f, y) * (1 - Ease(_eyeY - 0.004f, _eyeY + 0.004f, y)); break;
        }
        // (Toward the ear it thins out into the sideburn.)
        return grown * bare * Ease(_mouthZ - 0.119f, _mouthZ - 0.101f, p.Z);
    }

    /// <summary>In front of this depth is the front of the face.</summary>
    float Before => _mouthZ - 0.03f;

    /// <summary>The same, as the shader takes it.</summary>
    public (Vector4 A, Vector4 B, Vector4 C) Packed => (new(_mouthY, _half, _lipTop, _lipLow), new(_noseY, _tipZ, _chin, _ear), new(_eyeY, _lobe, _mouthZ, Style));

    /// <summary><c>beard(rest)</c> is <see cref="Cover"/>; it goes after <see cref="Hairline.Shader"/>, whose middle of the skull it shares.</summary>
    public const string Shader = @"
uniform vec4 beard_a = vec4(0.0);
uniform vec4 beard_b = vec4(0.0);
uniform vec4 beard_c = vec4(0.0);
uniform vec3 beard_color = vec3(0.1, 0.06, 0.04);
float beard(vec3 p) {
	float x = abs(p.x), a = atan(x, p.z - line_a.y), y = p.y, hw = beard_a.y, before = beard_c.z - 0.03;
	float corner = atan(hw * 1.25, beard_c.z - 0.012 - line_a.y), ear = beard_b.w, fwd = clamp((ear - a) / (ear - corner), 0.0, 1.0);
	float u = min(1.0, x / hw), arch = 1.0 - u * u, top = mix(beard_a.x, beard_a.z, arch), low = mix(beard_a.x, beard_a.w, arch);
	float ahead = smoothstep(before, before + 0.01, p.z);
	float bare = 1.0 - (1.0 - smoothstep(hw, hw + 0.003, x)) * smoothstep(low - 0.0025, low - 0.0008, y) * (1.0 - smoothstep(top + 0.0004, top + 0.0018, y)) * ahead;
	float lip = (1.0 - smoothstep(hw * 0.86, hw * 1.14, x)) * smoothstep(top - 0.001, top + 0.0012, y + 0.007 * smoothstep(hw * 0.7, hw * 1.2, x))
		* (1.0 - smoothstep(beard_b.x - 0.0025, beard_b.x + 0.001, y + 0.006 * smoothstep(0.006, 0.024, x))) * (1.0 - smoothstep(beard_b.y - 0.013, beard_b.y - 0.008, p.z)) * ahead;
	float cheek_top = mix(beard_c.x - 0.012, beard_a.x + 0.010, smoothstep(0.08, 0.85, fwd));
	float cheek = 1.0 - smoothstep(cheek_top - 0.004, cheek_top + 0.003, y), front = 1.0 - smoothstep(ear - 0.01, ear + 0.05, a);
	float neck_low = mix(beard_c.y - 0.012, beard_b.z - 0.010, smoothstep(0.0, 0.6, fwd)), neck = smoothstep(neck_low - 0.004, neck_low + 0.004, y);
	float jaw = mix(beard_c.y - 0.008, beard_b.z + 0.004, smoothstep(0.0, 0.9, fwd));
	int style = int(beard_c.w + 0.5);
	float grown = max(lip, cheek * neck * front);
	if (style == 2) grown = lip;
	else if (style == 3) {
		float wide = hw * (0.95 - 0.3 * smoothstep(beard_a.w - 0.012, beard_b.z, y));
		grown = max(lip, (1.0 - smoothstep(wide - 0.009, wide + 0.003, x + 0.35 * max(0.0, beard_b.z + 0.012 - y))) * (1.0 - smoothstep(beard_a.w - 0.011, beard_a.w - 0.002, y + 0.25 * x)) * smoothstep(beard_b.z - 0.008, beard_b.z - 0.003, y) * smoothstep(before - 0.01, before, p.z));
	}
	else if (style == 4) {
		float band = (1.0 - smoothstep(jaw + 0.010, jaw + 0.015, y)) * smoothstep(jaw - 0.014, jaw - 0.009, y);
		grown = cheek * front * max(band * neck, (1.0 - smoothstep(0.12, 0.24, fwd)) * smoothstep(jaw - 0.006, jaw, y));
	}
	else if (style == 5) grown = front * (1.0 - smoothstep(0.2, 0.34, fwd)) * smoothstep(beard_c.y + 0.004, beard_c.y + 0.012, y) * (1.0 - smoothstep(beard_c.x - 0.004, beard_c.x + 0.004, y));
	return grown * bare * smoothstep(beard_c.z - 0.119, beard_c.z - 0.101, p.z);
}
";

    /// <summary>Grow the tufts, if the style has any, and give them to the figure.</summary>
    public static void Grow(ShapedPerson person, Dressing d)
    {
        var look = person.Look;
        if (Grown(look) == "none") return;
        using var lap = Prof.Lap("beard");
        var beard = new Beard(person);
        var asset = person.Human.Asset; var P = person.Human.Positions; var N = person.Human.Normals;
        var face = asset.FaceSkin();
        Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        Vector3 Nm(int v) => new(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]);
        // Every triangle that has any beard on it, with how much there is of it.
        var tris = new List<(int A, int B, int C, float Area)>(); float all = 0;
        for (int t = 0; t < asset.Index.Length; t += 3)
        {
            int a = asset.Remap[asset.Index[t]], b = asset.Remap[asset.Index[t + 1]], c = asset.Remap[asset.Index[t + 2]];
            if (face[a] <= 0 || face[b] <= 0 || face[c] <= 0 || P[a * 3 + 2] < beard._cz || P[a * 3 + 1] > beard._eyeY + 0.01f || P[a * 3 + 1] < beard._chin - 0.03f) continue;
            var pa = At(a); var pb = At(b); var pc = At(c);
            if (beard.Cover((pa + pb + pc) / 3) < 0.05f) continue;
            float area = (pb - pa).Cross(pc - pa).Length() / 2;
            tris.Add((a, b, c, area)); all += area;
        }
        if (tris.Count == 0) return;
        bool full = beard.Style == 7, upper = beard.Style == 2;
        float dense = beard.Style switch { 7 => 150000, 6 => 190000, 2 or 3 => 1100000, _ => 420000 };
        var random = new Random(7919 + beard.Style);
        float R() => (float)random.NextDouble();
        const int Wide = 2, Long = 3;
        var verts = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<float>(); var colors = new List<Color>(); var uvs = new List<Vector2>();
        var bones = new List<int>(); var weights = new List<float>(); var follow = new List<int>(); var index = new List<int>();
        var bone = new int[4]; var weight = new float[4];
        float owed = 0;
        foreach (var (a, b, c, area) in tris)
        {
            owed += area * dense;
            while (owed > 0)
            {
                owed -= 1;
                float u = R(), w = R(); if (u + w > 1) { u = 1 - u; w = 1 - w; }
                var root = At(a) + (At(b) - At(a)) * u + (At(c) - At(a)) * w;
                var n = (Nm(a) * (1 - u - w) + Nm(b) * u + Nm(c) * w).Normalized();
                float cover = beard.Cover(root);
                if (cover < 0.10f + 0.75f * R()) continue; // (thinning out hair by hair)
                float x = MathF.Abs(root.X), sign = MathF.Sign(root.X == 0 ? R() - 0.5f : root.X);
                bool lip = root.Y > beard._mouthY && x < beard._half * 1.25f && root.Z > beard._mouthZ - 0.03f;
                float chin = (1 - Ease(beard._half * 0.6f, beard._half * 1.5f, x)) * (1 - Ease(beard._lipLow - 0.012f, beard._lipLow - 0.002f, root.Y)) * (lip ? 0 : 1);
                // How it is combed: a moustache off the middle, the rest down, a little forward along the jaw.
                var way = lip ? new Vector3(sign * (0.35f + 0.9f * Ease(0, beard._half, x)), -0.75f, 0.1f) : new Vector3(sign * -0.12f * (1 - chin), -1, 0.22f);
                way += new Vector3(R() - 0.5f, (R() - 0.5f) * 0.5f, 0) * (full ? 0.55f : 0.32f);
                var along = way - n * way.Dot(n); along = along.LengthSquared() > 1e-6f ? along.Normalized() : Vector3.Down;
                float length = lip ? MathF.Min(full || upper ? 0.0085f : 0.0065f, MathF.Max(0.0035f, (root.Y - beard._mouthY) * 1.05f) + 0.004f * Ease(beard._half * 0.6f, beard._half, x))
                    : full ? 0.0085f + 0.011f * chin + 0.003f * Ease(beard._mouthY, beard._chin, root.Y) : beard.Style == 3 ? 0.0095f : beard.Style == 6 ? 0.0055f + 0.002f * chin : 0.005f;
                length *= (full ? 0.75f + 0.5f * R() : 0.88f + 0.24f * R()) * (0.6f + 0.4f * cover);
                float lift = (full && !lip ? 0.62f : 0.4f) * (0.7f + 0.6f * R()), width = (full ? 0.0017f : 0.00062f) * (0.8f + 0.5f * R());
                var side = along.Cross(n).Normalized();
                float seed = R(), shade = 0.5f * (0.78f + 0.3f * R());
                int at = verts.Count, near = a; foreach (int one_ in new[] { b, c }) if (At(one_).DistanceSquaredTo(root) < At(near).DistanceSquaredTo(root)) near = one_;
                if (At(near).DistanceTo(root) > 0.0042f) continue; // (it could not follow so far a point of the skin)
                Array.Clear(bone); Array.Clear(weight);
                d.Weigher!.Weigh(root.X, root.Y, root.Z, bone, weight, 0);
                Vector3 Along(float s)
                {
                    var q = root - n * 0.0006f + along * (length * s) + n * (length * lift * s * (1.15f - 0.55f * s));
                    // (Long hair gives to its own weight.)
                    q.Y -= length * 0.25f * s * s * (full ? 1 : 0.3f);
                    return q;
                }
                for (int i = 0; i < Long; i++)
                {
                    float s = i / (Long - 1f), taper = 1 - (full ? 0.35f : 0.85f) * s * s;
                    var q = Along(s); var t = (Along(MathF.Min(1, s + 0.05f)) - Along(MathF.Max(0, s - 0.05f))).Normalized();
                    var up = side.Cross(t).Normalized(); if (up.Dot(n) < 0) up = -up;
                    for (int k = 0; k < Wide; k++)
                    {
                        float across = k * 2 - 1;
                        verts.Add(q + side * (across * width * taper));
                        var nm = (up * 0.3f + n * 0.8f + side * across * 0.25f).Normalized();
                        normals.Add(nm);
                        var tan = (t - nm * t.Dot(nm)).Normalized();
                        tangents.Add(tan.X); tangents.Add(tan.Y); tangents.Add(tan.Z); tangents.Add(1);
                        colors.Add(new Color(shade * (0.6f + 0.5f * s), across * 0.5f + 0.5f, full ? 0.35f : 0, 0.12f));
                        uvs.Add(new Vector2(seed * 3 + across * width * 40, full ? 0.25f + s * 3.4f : 0.62f + s * 1.6f)); // (a single hair is not cut into others)
                        for (int m = 0; m < 4; m++) { bones.Add(bone[m]); weights.Add(weight[m]); }
                        follow.Add(near);
                    }
                }
                for (int i = 0; i + 1 < Long; i++)
                    for (int k = 0; k + 1 < Wide; k++)
                    {
                        int p = at + i * Wide + k;
                        index.AddRange([p, p + Wide, p + 1, p + 1, p + Wide, p + Wide + 1]);
                    }
            }
        }
        if (index.Count == 0) return;
        // From farther off: each tuft one flat piece; then a few broad ones in place of them all, over the skin's own paint.
        const int Tuft = Wide * Long;
        int tufts = verts.Count / Tuft, one = Math.Max(2, tufts / 420);
        var far = new List<int>[] { new(), new(), new() };
        void Flat(List<int> to, int at) => to.AddRange([at, at + Tuft - Wide, at + 1, at + 1, at + Tuft - Wide, at + Tuft - 1]);
        for (int t = 0; t < tufts; t++)
        {
            Flat(far[0], t * Tuft);
            if (t % one != 0) continue;
            int from = t * Tuft, at = verts.Count;
            float grown = MathF.Min(3.6f, 0.5f + 0.6f * one);
            for (int v = from; v < from + Tuft; v++)
            {
                // (Broad at its end: at its root it stays with the skin it grows from.)
                var mid = (verts[v] + verts[v ^ 1]) / 2;
                verts.Add(mid + (verts[v] - mid) * (v < from + Wide ? MathF.Min(grown, 1.5f) : grown)); normals.Add(normals[v]); colors.Add(colors[v]); uvs.Add(uvs[v]); follow.Add(follow[v]);
                for (int m = 0; m < 4; m++) { tangents.Add(tangents[v * 4 + m]); bones.Add(bones[v * 4 + m]); weights.Add(weights[v * 4 + m]); }
            }
            Flat(far[1], at);
            if (t % (one * 2) == 0) Flat(far[2], at);
        }
        var colour = Colour(look);
        d.Add(new SkinnedPiece("beard", new MeshData
        {
            Verts = verts.ToArray(), Normals = normals.ToArray(), Index = index.ToArray(), Bones = bones.ToArray(), Weights = weights.ToArray(),
            Colors = colors.ToArray(), Uvs = uvs.ToArray(), Tangents = tangents.ToArray(), Follow = follow.ToArray(),
            Lods = [(HairFar.Errors[0], far[0].ToArray()), (HairFar.Errors[2], far[1].ToArray()), (HairFar.Errors[3], far[2].ToArray())], NoShade = true,
        }, () => Materials.Locks(colour)) { Recolour = (m, l) => Materials.SetHair((ShaderMaterial)m, Colour(l)) });
    }
}
