using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>What a painted surface is made of, for the shader that draws it (<see cref="FinishShader"/>). The numbers ride on the vertices.</summary>
public enum Finish : byte { Plain, Lawn, Pavement, Flagstone, Clapboard, Batten, ClayTile, Slate, Plaster, Masonry, Room, Boards }

/// <summary>
/// The detail on the lane's surfaces, worked out from where each point is in the world: boards with a shadow under
/// each lap, tiles in courses, slabs with joints, mown grass. No textures but <see cref="Grain"/>, so all of them can share
/// one shader and be drawn in one batch. Every line is drawn as the share of the pixel it covers, so it fades out with
/// distance and never shimmers.
/// </summary>
public static class FinishShader
{
    /// <summary>GLSL shared by the lane's paint and the ground (<see cref="Land"/>).</summary>
    public const string Common = @"
uniform sampler2D grain : hint_default_white, filter_linear_mipmap, repeat_enable;
// What the grain comes to on average: what stands in for it where it is too far off to be read.
uniform vec4 grain_mean = vec4(0.5);
// 0 the plainest (Low), 1 (Medium), 2 all of it (High).
uniform float detail = 2.0;
uniform float wet = 0.0;
float hash1(float p) { p = fract(p * 0.1031); p *= p + 33.33; p *= p + p; return fract(p); }
float hash2(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
// The share of a pixel w wide that lies in the first part of each unit of x.
float band(float x, float part, float w) {
	w = max(w, 0.0001);
	float a = x - w * 0.5;
	float b = x + w * 0.5;
	return clamp((floor(b) * part + min(fract(b), part) - floor(a) * part - min(fract(a), part)) / w, 0.0, 1.0);
}
// The mip of a one-metre grain here, from how the ground lies to the eye; a grain k times finer is log2(k) further up. Worked out once
// and handed to every read, so a read may sit in a branch and those not needed are not made.
float mip_of(vec3 at) {
	float a = length(dFdx(at));
	float b = length(dFdy(at));
	return log2(max(mix(min(a, b), max(a, b), 0.6), 0.00001) * 256.0);
}
vec3 srgb(float r, float g, float b) { return pow(vec3(r, g, b), vec3(2.2)); }
// Grass: broad patches of dry and lush, clumps in them, blades near the eye. mown: the stripes of a kept lawn.
vec3 grass(vec2 p, float far, float mown, vec3 tint, float mip, vec4 patches) {
	vec4 broad = textureLod(grain, p * 0.011 + vec2(0.13, 0.71), mip - 6.5);
	vec4 clumps = textureLod(grain, p * 0.37, mip - 1.4);
	float near = 1.0 - smoothstep(10.0, 34.0, far);
	vec4 blades = vec4(0.5);
	if (near > 0.0 && detail > 0.5) blades = textureLod(grain, vec2(p.x * 1.55 + p.y * 0.45, p.y * 1.35 - p.x * 0.5), mip + 0.7);
	float lush = clamp((broad.b - 0.5) * 1.7 + (patches.b - 0.5) * 1.1 + 0.5, 0.0, 1.0);
	vec3 deep = srgb(0.235, 0.335, 0.125);
	vec3 fresh = srgb(0.385, 0.475, 0.205);
	vec3 straw = srgb(0.60, 0.585, 0.315);
	vec3 col = mix(fresh, deep, lush * 0.75);
	float dry = smoothstep(0.56, 0.86, patches.r * 0.55 + broad.r * 0.45 + (0.5 - lush) * 0.35);
	col = mix(col, straw, dry * mix(0.55, 0.16, mown));
	float stripe = smoothstep(-0.25, 0.25, sin(p.x * 5.2)) * 2.0 - 1.0;
	col *= 1.0 + stripe * 0.075 * mown * (1.0 - smoothstep(30.0, 90.0, far));
	col *= mix(1.0, 0.62 + 0.8 * clumps.g, 0.5);
	col *= mix(1.0, 0.5 + 1.0 * blades.g, 0.6 * near);
	col += (blades.r - 0.5) * near * vec3(0.05, 0.055, 0.01);
	return col * tint;
}
";

    /// <summary>
    /// GLSL that puts a finish on a surface: changes its colour, roughness and normal in place. at: the point, n: its face's
    /// normal, both in the world; far: metres from the eye.
    /// </summary>
    public const string Apply = @"
void finish(int kind, vec3 at, inout vec3 n, float far, inout vec3 col, inout float rough) {
	float mip = mip_of(at);
	vec3 along = abs(n.y) > 0.97 ? vec3(1.0, 0.0, 0.0) : normalize(vec3(n.z, 0.0, -n.x));
	vec3 down = cross(along, n);
	down *= down.y > 0.0 ? -1.0 : 1.0;
	float u = dot(at, along);
	float near = 1.0 - smoothstep(9.0, 26.0, far);
	// A roof's courses lie on its slopes: its gable ends and eaves are painted boards.
	if ((kind == 6 || kind == 7) && abs(n.y) < 0.35) { kind = 4; col = mix(col, srgb(0.84, 0.79, 0.70), 0.86); rough = 0.75; }
	if (kind == 1) {
		vec3 g = grass(at.xz, far, 1.0, vec3(1.0), mip, textureLod(grain, at.xz * 0.045, mip - 4.5));
		col = g * (col / max(dot(col, vec3(0.333)), 0.01)) * 0.25 + g * 0.75;
		rough = 0.95;
		// (The slab's edge is turf too, and takes the light its top does, so no line runs round a lawn.)
		n = vec3(0.0, 1.0, 0.0);
		return;
	}
	if (kind == 2 || kind == 3) {
		vec4 broad = textureLod(grain, at.xz * 0.09, mip - 3.5);
		vec4 fine = near > 0.0 ? textureLod(grain, at.xz * 0.9, mip - 0.2) : grain_mean;
		if (kind == 2) col *= 0.72;
		if (n.y < 0.5) { col *= 0.72 + 0.2 * fine.r; return; }
		vec2 cell = kind == 2 ? vec2(1.35, 1.09) : vec2(0.62, 0.46);
		vec2 q = at.xz / cell;
		if (kind == 3) q.x += 0.5 * mod(floor(q.y), 2.0);
		vec2 w = fwidth(at.xz) / cell;
		vec2 id = floor(q);
		float gap = kind == 2 ? 0.014 : 0.05;
		float joint = max(band(q.x, gap, w.x), band(q.y, gap, w.y));
		float keep = 1.0 - smoothstep(0.25, 0.9, max(w.x, w.y));
		float own = hash2(id + 3.0) - 0.5;
		col *= 1.0 + own * (kind == 2 ? 0.13 : 0.24) * keep;
		col *= 0.80 + 0.34 * broad.b;
		col *= 0.90 + 0.2 * mix(0.5, fine.r, near);
		// Dirt gathers toward the joints, and moss in some of them.
		vec2 edge = abs(fract(q) - 0.5) * 2.0;
		col *= 1.0 - 0.16 * smoothstep(0.75, 1.0, max(edge.x, edge.y)) * keep;
		vec3 fill = mix(col * 0.42, srgb(0.27, 0.33, 0.16), smoothstep(0.5, 0.7, broad.b) * (kind == 3 ? 0.8 : 0.4));
		col = mix(col, fill, joint * (kind == 2 ? 0.8 : 0.9));
		rough = clamp(rough + (fine.r - 0.5) * 0.12, 0.05, 1.0);
		return;
	}
	if (kind == 4) {
		// Lapped boards: each leans out to its lower edge and lies in the shade of the one above.
		if (abs(n.y) > 0.5) return;
		float y = at.y / 0.155;
		float w = fwidth(y);
		float row = floor(y);
		float keep = 1.0 - smoothstep(0.35, 1.0, w);
		float shade = band(y + 0.13, 0.13, w);
		float lip = band(y, 0.07, w);
		float own = hash1(row * 7.3 + floor(u / 3.4 + hash1(row) * 5.0)) - 0.5;
		col *= 1.0 + own * 0.10 * keep;
		col *= 1.0 - shade * 0.46;
		col *= 1.0 + lip * 0.10;
		if (detail > 0.5) {
			float seam = u / 3.4 + hash1(row) * 5.0;
			col *= 1.0 - 0.35 * band(seam, 0.0022, fwidth(seam)) * keep;
			vec4 fibre = near > 0.0 ? textureLod(grain, vec2(u * 0.16, at.y * 2.6 + row * 0.37), mip) : grain_mean;
			col *= 1.0 + (fibre.r - 0.5) * 0.14 * near;
			rough = clamp(rough + (fibre.r - 0.5) * 0.18, 0.05, 1.0);
		}
		n = normalize(n + vec3(0.0, 0.10, 0.0) * keep - vec3(0.0, 0.5, 0.0) * lip * keep);
	} else if (kind == 5) {
		// Boards on end with a batten over each joint.
		if (abs(n.y) > 0.5) return;
		float x = u / 0.32;
		float w = fwidth(x);
		float keep = 1.0 - smoothstep(0.35, 1.0, w);
		float batten = band(x, 0.17, w);
		float shade = band(x + 0.07, 0.07, w) * 0.8 + band(x - 0.17, 0.05, w) * 0.5;
		col *= 1.0 + (hash1(floor(x) * 3.7) - 0.5) * 0.09 * keep;
		col *= 1.0 + batten * 0.05;
		col *= 1.0 - shade * 0.42;
		if (detail > 0.5) {
			vec4 fibre = near > 0.0 ? textureLod(grain, vec2(u * 2.4, at.y * 0.17), mip) : grain_mean;
			col *= 1.0 + (fibre.r - 0.5) * 0.14 * near;
			rough = clamp(rough + (fibre.r - 0.5) * 0.18, 0.05, 1.0);
		}
		float side = band(x + 0.02, 0.04, w) - band(x - 0.15, 0.04, w);
		n = normalize(n - along * side * 0.55 * keep);
	} else if (kind == 6 || kind == 7) {
		float v = dot(at, down) / (kind == 6 ? 0.34 : 0.26);
		float w = fwidth(v);
		float row = floor(v);
		float x = u / (kind == 6 ? 0.25 : 0.30) + (kind == 6 ? 0.0 : 0.5 * mod(row, 2.0));
		float wx = fwidth(x);
		float keep = 1.0 - smoothstep(0.3, 0.9, max(w, wx));
		float own = hash2(vec2(floor(x), row) + 11.0) - 0.5;
		col *= 1.0 + own * (kind == 6 ? 0.42 : 0.34) * keep;
		col = mix(col, col.rrr * vec3(1.0, 0.86, 0.7), clamp(own, 0.0, 0.5) * 0.35 * keep);
		float shade = band(v, 0.15, w);
		if (kind == 6) {
			float roll = 6.28318 * x;
			// (The round of a tile is a wave that catches the light: it is even before it is as fine as the pixels, or it draws rings on a roof far off.
			// Its shade stays, as deep as it is on the whole.)
			float round = 1.0 - smoothstep(0.14, 0.38, wx);
			n = normalize(n + along * sin(roll) * -0.42 * round - down * 0.10 * keep);
			col *= 1.0 - mix(0.5, 0.5 - 0.5 * cos(roll + 3.14159), round) * 0.30;
			col *= 1.0 - shade * 0.42;
		} else {
			col *= 1.0 - band(x, 0.045, wx) * 0.45 * keep;
			col *= 1.0 - shade * 0.36;
			n = normalize(n - down * 0.08 * keep + along * own * 0.08 * keep);
		}
		vec4 broad = textureLod(grain, vec2(u, dot(at, down) * 0.6) * 0.07, mip - 3.8);
		col *= 0.76 + 0.46 * broad.b;
		// A little moss where it stays damp.
		col = mix(col, srgb(0.33, 0.36, 0.2), smoothstep(0.64, 0.84, broad.b + own * 0.16) * (kind == 6 ? 0.26 : 0.13));
		return;
	} else if (kind == 8) {
		vec4 fine = near > 0.0 ? textureLod(grain, vec2(u, at.y) * 0.8, mip - 0.3) : grain_mean;
		vec4 broad = textureLod(grain, vec2(u, at.y) * 0.09, mip - 3.5);
		col *= 0.9 + 0.14 * fine.r * near + 0.12 * broad.b;
	} else if (kind == 9) {
		if (abs(n.y) > 0.5) return;
		float y = at.y / 0.085;
		float row = floor(y);
		float x = u / 0.235 + 0.5 * mod(row, 2.0);
		vec2 w = vec2(fwidth(x), fwidth(y));
		float keep = 1.0 - smoothstep(0.3, 1.0, w.y);
		float own = hash2(vec2(floor(x), row)) - 0.5;
		col *= 1.0 + own * 0.42 * keep;
		float joint = max(band(x, 0.045, w.x), band(y, 0.13, w.y));
		col = mix(col, vec3(dot(col, vec3(0.33))) * 1.15 + 0.03, joint * 0.7);
	} else if (kind == 10) {
		// A painted room: the roller's stipple, broad unevenness, and the wall a shade deeper toward the floor.
		vec2 q = abs(n.y) > 0.5 ? at.xz : vec2(u, at.y);
		vec4 broad = textureLod(grain, q * 0.13, mip - 2.9);
		vec4 fine = near > 0.0 ? textureLod(grain, q * 1.9, mip + 0.9) : grain_mean;
		col *= 0.93 + 0.10 * broad.b + 0.06 * (fine.r - 0.5) * near;
		if (abs(n.y) < 0.5) col *= mix(vec3(0.86, 0.83, 0.80), vec3(1.0), smoothstep(0.2, 1.7, at.y));
		return;
	} else if (kind == 11) {
		// Stagger the ends. A 2 mm joint shades only its share of a pixel.
		vec2 q = at.xz / vec2(1.72, 0.185);
		vec2 w = fwidth(q);
		float row = floor(q.y);
		q.x += hash1(row + 7.0);
		float tone = hash2(floor(q)) - 0.5;
		float gap = max(band(q.y, 0.011, w.y), band(q.x, 0.0012, w.x));
		vec2 uv = at.xz * vec2(0.32, 3.2) + vec2(tone, row);
		float wood = textureLod(grain, uv, mip + 1.2).b - 0.5;
		col *= 1.0 + near * (tone * vec3(0.12, 0.16, 0.19) + wood * 0.12 - gap * 0.32);
		rough = 0.62 + tone * 0.06;
		return;
	} else return;
	// The weather on a wall: splashed at its foot, streaked a little from above.
	if (at.y < 6.0 && kind != 9) {
		vec4 streak = textureLod(grain, vec2(u * 0.23, at.y * 0.035), mip - 2.1);
		float foot = 1.0 - smoothstep(0.15, 1.0, at.y + (streak.r - 0.5) * 0.8);
		col *= 1.0 - foot * 0.24;
		col *= 0.93 + 0.13 * streak.b;
	}
}
";

    static readonly List<System.WeakReference<ShaderMaterial>> Kept = new();
    static float _detail = 2;

    /// <summary>Give a material the shared texture and the picture's detail, now and whenever the preset changes.</summary>
    public static ShaderMaterial Keep(ShaderMaterial mat)
    {
        mat.SetShaderParameter("grain", Grain.Texture);
        mat.SetShaderParameter("grain_mean", Grain.Mean);
        mat.SetShaderParameter("detail", _detail);
        Kept.RemoveAll((k) => !k.TryGetTarget(out _));
        Kept.Add(new System.WeakReference<ShaderMaterial>(mat));
        return mat;
    }

    /// <summary>Every material of the look there is now.</summary>
    public static IEnumerable<ShaderMaterial> All()
    {
        foreach (var kept in Kept) if (kept.TryGetTarget(out var mat) && GodotObject.IsInstanceValid(mat)) yield return mat;
    }

    /// <summary>The picture preset's share of the detail: 0 on Low, 1 on Medium, 2 on High.</summary>
    public static void SetDetail(int detail)
    {
        _detail = detail;
        foreach (var kept in Kept) if (kept.TryGetTarget(out var mat) && GodotObject.IsInstanceValid(mat)) mat.SetShaderParameter("detail", _detail);
    }

    /// <summary>What a lane material is finished in, by what it is and its name.</summary>
    public static Finish Of(string name, LaneMaterials.Surface kind, Color colour)
    {
        bool Has(string part) => name.Contains(part, System.StringComparison.OrdinalIgnoreCase);
        switch (kind)
        {
            case LaneMaterials.Surface.Lawn: return Finish.Lawn;
            case LaneMaterials.Surface.Path: return Has("Curb") ? (name == "Curb" ? Finish.Pavement : Finish.Plain) : Finish.Flagstone;
            case LaneMaterials.Surface.Plaster: return Finish.Plaster;
            case LaneMaterials.Surface.Interior when name.StartsWith("Floor_") && name.EndsWith("-house"): return Finish.Boards;
            case LaneMaterials.Surface.Interior when name.StartsWith("Inside") || name.StartsWith("Ceiling"): return Finish.Room;
            case LaneMaterials.Surface.Siding when Has("Base"): return Finish.Room;
            // Red and orange roofs are clay tile, the dark ones slate.
            case LaneMaterials.Surface.Roof when Has("Roof"): return colour.R > colour.B * 1.9f && colour.R > 0.35f ? Finish.ClayTile : Finish.Slate;
            case LaneMaterials.Surface.Siding when Has("Chimney"): return Finish.Masonry;
            // (The dye works, the harbour and the press are boarded upright.)
            case LaneMaterials.Surface.Siding when Has("Board") || name is "Siding_dye-works" or "Siding_harbor" or "Siding_press": return Finish.Batten;
            case LaneMaterials.Surface.Siding when Has("Siding"): return Finish.Clapboard;
        }
        if (Has("OvenBrick") || name.StartsWith("Stone_")) return Finish.Masonry;
        return Finish.Plain;
    }
}
