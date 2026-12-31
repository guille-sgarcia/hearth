using System;
using System.Collections.Generic;
using Hearth.Core.Building;
using Godot;

namespace Hearth.View;

/// <summary>
/// The ground the lane stands on and the country round it, in one mesh and one material: flat under the houses, with the
/// road, the green's paving and the front paths drawn where the lane file paints them, then meadows that climb into wooded
/// hills behind the houses, and past the street's far end a beach and the sea. The road goes on at both ends. The file's own
/// sheets (<c>ground</c>, <c>field</c> and the lawns of three houses) stay for collision and footsteps, but are not drawn.
/// </summary>
public sealed partial class Land : MeshInstance3D
{
    /// <summary>The sea's height. The street is at 0.</summary>
    const float Sea = -1.6f;
    /// <summary>The flat part: the lane's houses and yards and a margin round them.</summary>
    const float MinX = -54, MaxX = 146, MinZ = -42, MaxZ = 48;

    /// <summary>What the lane file paints as paving: each front path, and the green's flags last (min x, min z, max x, max z).</summary>
    public static readonly Vector4[] Paved =
    {
        new(-29.75f, -0.95f, -28.25f, 4.15f), new(-13.2f, -0.95f, -11.8f, 3.05f), new(9.3f, -0.95f, 10.7f, 3.05f), new(24.9f, -0.95f, 26.3f, 6.1f),
        new(-29.75f, -12.15f, -28.25f, -10.5f), new(-13.2f, -12.15f, -11.8f, -10.5f), new(9.3f, -12.15f, 10.7f, -10.5f), new(25.3f, -12.15f, 26.7f, -10.5f),
        new(18f, 2.95f, 36f, 18.05f),
    };

    const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
" + FinishShader.Common + @"
uniform vec3 lawn_tint = vec3(1.0);
uniform float snow = 0.0;
uniform sampler2D grain_slope : hint_default_black, filter_linear_mipmap, repeat_enable;
varying vec3 at;
varying float land;
varying vec3 slope;
const float SEA = -1.6;
const float ROAD_Z = -6.34;
const float ROAD_HALF = 3.12;
uniform vec4 paths[9];

float box(vec2 p, vec4 r) {
	vec2 d = abs(p - (r.xy + r.zw) * 0.5) - (r.zw - r.xy) * 0.5;
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
}
// How far off the road's middle a point is (signed), and how far along it. Past the houses it bends: up behind the shore at one
// end, away into the hills at the other.
vec2 road(vec2 p) {
	if (p.x > 136.0) {
		vec2 c = vec2(136.0, ROAD_Z + 30.0);
		if (p.y > c.y) return vec2(166.0 - p.x, 136.0 + 47.0 + p.y - c.y);
		vec2 d = p - c;
		return vec2(30.0 - length(d), 136.0 + 30.0 * atan(d.x, -d.y));
	}
	if (p.x < -58.0) {
		vec2 c = vec2(-58.0, ROAD_Z - 80.0);
		if (p.y < c.y) return vec2(-138.0 - p.x, -58.0 - 126.0 + p.y - c.y);
		vec2 d = p - c;
		return vec2(length(d) - 80.0, -58.0 - 80.0 * atan(-d.x, d.y));
	}
	return vec2(p.y - ROAD_Z, p.x);
}
void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	land = UV.x;
	slope = NORMAL;
}
void fragment() {
	vec2 p = at.xz;
	float far = length(VERTEX);
	float near = 1.0 - smoothstep(9.0, 30.0, far);
	float foot = max(length(dFdx(p)), length(dFdy(p)));
	float mip = mip_of(at);
	vec3 n = normalize(slope);
	vec4 broad = textureLod(grain, p * 0.045, mip - 4.5);
	vec4 mid = textureLod(grain, p * 0.23, mip - 2.1);
	vec4 fine = grain_mean;
	float close = 1.0 - smoothstep(18.0, 36.0, far);
	if (close > 0.0 && detail > 0.5) fine = mix(grain_mean, textureLod(grain, p * 1.35, mip + 0.4), close);

	// What lies here: road, paving or neither. Each is worked out only where it shows.
	vec2 r = road(p);
	float off = abs(r.x) - ROAD_HALF;
	float paved = 1e3;
	float green = 1e3;
	if (p.x > -32.0 && p.x < 38.0 && p.y > -14.5 && p.y < 20.0) {
		for (int i = 0; i < 8; i++) paved = min(paved, box(p, paths[i]));
		green = box(p, paths[8]);
		paved = min(paved, green);
	}
	float rag = (mid.r - 0.5) * 0.5 + (fine.g - 0.5) * 0.18;
	float on = 1.0 - smoothstep(-0.03, 0.03 + foot, paved + rag * 0.12);
	float tar = 1.0 - smoothstep(-0.02, 0.03 + foot, off + rag * 0.1 * step(134.0, abs(p.x - 40.0) + 40.0));
	// How far the ground is under the sea whatever the swell does.
	bool sunk = land < SEA - 0.45;

	float kept = 1.0 - smoothstep(0.0, 26.0, max(max(-48.0 - p.x, p.x - 134.0), max(-27.0 - p.y, p.y - 24.0)));
	float out_there = 1.0 - kept;
	vec3 col = vec3(0.0);
	float rough = 0.94;
	float spec = 0.22;
	float hold = 1.0;
	float trod = 0.0;
	if (on < 1.0 && tar < 1.0 && !sunk) {
		// Grass over everything, less kept away from the houses.
		if (kept > 0.0) {
			col = grass(p, far, kept * 0.55, lawn_tint, mip, broad);
			// Seen along the blades the tips catch the light.
			float graze = 1.0 - clamp(dot(normalize(VIEW), normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz)), 0.0, 1.0);
			col *= 1.0 + graze * graze * graze * 0.35;
		}
		// The country beyond: fields in their own greens and golds with hedges between, woods on the slopes.
		if (out_there > 0.0) {
			vec2 q = mat2(vec2(0.92, 0.39), vec2(-0.39, 0.92)) * p / vec2(62.0, 46.0) + (textureLod(grain, p * 0.0042, mip - 7.9).rb - 0.5) * 0.55;
			vec2 id = floor(q);
			float own = hash2(id + 17.0);
			vec3 field = mix(srgb(0.365, 0.45, 0.205), srgb(0.545, 0.545, 0.285), smoothstep(0.45, 1.0, own));
			field = mix(field, srgb(0.30, 0.41, 0.20), step(own, 0.3));
			field *= 0.78 + 0.4 * broad.b + 0.10 * (mid.r - 0.5);
			vec2 e = abs(fract(q) - 0.5);
			float hedge = smoothstep(0.468, 0.488, max(e.x, e.y) + (mid.g - 0.5) * 0.022);
			field = mix(field, srgb(0.17, 0.25, 0.11), hedge * 0.75);
			// (The woods begin some way up, and nothing below that need ask after them.)
			if (at.y > 1.0) {
				float crowns = textureLod(grain, p * 0.055, mip - 4.2).g;
				float high = smoothstep(11.0, 19.0, at.y + (textureLod(grain, p * 0.0075, mip - 7.1).b - 0.5) * 26.0 + (crowns - 0.5) * 9.0);
				vec3 wood = mix(srgb(0.13, 0.215, 0.10), srgb(0.285, 0.385, 0.165), smoothstep(0.15, 0.7, crowns)) * (0.8 + 0.4 * broad.b);
				field = mix(field, wood, high);
				n = normalize(n + vec3(crowns - 0.5, 0.0, mid.g - 0.5) * 0.7 * high);
			}
			col = mix(col, field * mix(vec3(1.0), lawn_tint, 0.8), kept > 0.0 ? smoothstep(0.1, 1.0, out_there) : 1.0);
		}
		// Blades and clumps turn the light a little, close to.
		if (detail > 1.5 && near > 0.0) {
			vec2 lean = textureLod(grain_slope, p * 0.9, mip - 0.2).rg - 0.5;
			n = normalize(n - vec3(lean.x, 0.0, lean.y) * 3.0 * near);
		}
		// Trodden, dry ground where grass meets paving, in a ragged line.
		float brink = min(paved, off) + rag;
		if (brink < 0.42) {
			float worn = 1.0 - smoothstep(0.0, 0.42, brink);
			col = mix(col, srgb(0.43, 0.36, 0.26) * (0.75 + 0.5 * fine.r), worn * 0.7);
		}
		col *= 1.0 - 0.22 * wet;
		rough = mix(rough, min(rough, 0.6), wet * 0.6);
	}

	// The green's paving and the front paths: flags in a running bond, the grass creeping in at their edges.
	if (on > 0.0) {
		vec2 cell = green < 0.0 ? vec2(1.0, 0.66) : vec2(0.72, 0.5);
		vec2 q = p / cell;
		q.x += 0.5 * mod(floor(q.y), 2.0);
		vec2 w = vec2(foot) / cell;
		float keep = 1.0 - smoothstep(0.25, 0.9, max(w.x, w.y));
		float own = hash2(floor(q)) - 0.5;
		vec3 flag = mix(srgb(0.70, 0.64, 0.55), srgb(0.60, 0.565, 0.51), smoothstep(-0.2, 0.4, own));
		flag *= (1.0 + own * 0.2 * keep) * (0.78 + 0.34 * broad.b) * (0.9 + 0.2 * mix(0.5, fine.r, near));
		vec2 e = abs(fract(q) - 0.5) * 2.0;
		flag *= 1.0 - 0.18 * smoothstep(0.7, 1.0, max(e.x, e.y)) * keep;
		float joint = max(band(q.x, 0.03, w.x), band(q.y, 0.045, w.y));
		flag = mix(flag, mix(flag * 0.4, srgb(0.29, 0.36, 0.17), smoothstep(0.42, 0.62, broad.b)), joint * 0.9);
		flag *= 1.0 - 0.3 * wet;
		col = mix(col, flag, on);
		rough = mix(rough, mix(0.82, 0.3, wet), on);
		spec = mix(spec, 0.45, on);
		n = normalize(mix(n, vec3(0.0, 1.0, 0.0), on));
		hold = mix(hold, 0.8, on);
		// Feet keep to the middle of a path, and wander over the green.
		trod = on * (green < 0.0 ? 0.35 * smoothstep(0.35, 0.7, broad.r) : 0.75 * smoothstep(0.12, 0.55, -paved + rag * 0.4));
	}

	// The road: grey stone in old tar, paler where the wheels run, patched, cracked, sanded at its edges.
	if (tar > 0.0) {
		vec3 road_col = srgb(0.285, 0.283, 0.288);
		road_col *= 0.80 + 0.42 * broad.b;
		road_col *= 0.92 + 0.16 * mid.r;
		road_col *= 1.0 + (fine.r - 0.5) * 0.5 * near + (fine.g - 0.5) * 0.25 * near;
		float lane = abs(abs(r.x) - 1.56);
		float wheels = 1.0 - smoothstep(0.12, 0.42, abs(lane - 0.74));
		road_col *= 1.0 + wheels * 0.13;
		road_col *= 1.0 - 0.14 * (1.0 - smoothstep(0.0, 0.55, lane)) * (0.4 + broad.r);
		// Squares cut out and tarred again.
		vec2 cut = vec2(r.y / 9.0, r.x / 1.56);
		vec2 where = floor(cut);
		float patched = 0.0;
		if (hash2(where + 31.0) > 0.86) {
			vec2 in_it = fract(cut);
			patched = step(0.12, in_it.x) * step(in_it.x, 0.18 + 0.5 * hash2(where + 5.0)) * step(0.1, in_it.y) * step(in_it.y, 0.86);
			road_col = mix(road_col, srgb(0.21, 0.21, 0.22) * (0.9 + 0.2 * fine.r), patched * 0.75);
		}
		if (far < 60.0 && broad.b > 0.48 && detail > 0.5) {
			float crack = smoothstep(0.80, 0.97, textureLod(grain, p * 0.11, mip - 3.2).a) * smoothstep(0.48, 0.66, broad.b);
			road_col *= 1.0 - crack * 0.42 * (1.0 - smoothstep(20.0, 60.0, far));
		}
		// The middle dashes, worn thin in places.
		float dash = band((r.y + 40.0) / 4.0 - 0.5, 0.5, foot / 4.0) * clamp(0.5 + (0.075 - abs(r.x)) / max(foot, 0.012), 0.0, 1.0);
		dash *= 0.92 - 0.6 * smoothstep(0.5, 0.75, mid.r * 0.6 + fine.g * 0.4);
		road_col = mix(road_col, srgb(0.83, 0.80, 0.70), dash);
		// Sand and leaf dust in the gutters.
		float gutter = 1.0 - smoothstep(0.0, 0.5, -off + (mid.r - 0.5) * 0.5);
		road_col = mix(road_col, srgb(0.47, 0.42, 0.34) * (0.8 + 0.4 * fine.r), gutter * 0.5);
		float road_rough = 0.9 - patched * 0.12 - wheels * 0.05;
		vec3 rn = vec3(0.0, 1.0, 0.0);
		if (detail > 1.5) rn = normalize(vec3((fine.r - 0.5) * 0.25 * near, 1.0, (fine.g - 0.5) * 0.25 * near));
		if (wet > 0.0) {
			// Wet through it darkens, and the low places fill: along the gutters, and in the wheel runs.
			float low = broad.b * 0.75 + mid.b * 0.25 + gutter * 0.12 + wheels * 0.035;
			float pool = smoothstep(0.60, 0.68, low) * wet;
			road_col *= 1.0 - 0.28 * wet;
			road_rough = mix(mix(road_rough, 0.34, wet), 0.04, pool);
			road_col *= 1.0 - 0.35 * pool;
			rn = normalize(mix(rn, vec3(0.0, 1.0, 0.0), pool));
		}
		col = mix(col, road_col, tar);
		rough = mix(rough, road_rough, tar);
		spec = mix(spec, 0.5, tar);
		n = normalize(mix(n, normalize(rn + (n - vec3(0.0, 1.0, 0.0))), tar));
		hold = mix(hold, 0.6, tar);
		// Snow is pressed grey under the wheels, thinner all over than on the grass, and left lying at the gutters.
		trod = mix(trod, (0.30 + 0.70 * (1.0 - smoothstep(0.10, 0.62, abs(lane - 0.74)))) * (1.0 - gutter * 0.7), tar);
	}

	// The shore: sand up to the grass, foam, then the sea.
	if (land < 1.2) {
		float ragged = land + (broad.b - 0.5) * 0.9 + (mid.r - 0.5) * 0.25;
		float sand = sunk ? 1.0 : (1.0 - smoothstep(-0.55, -0.15, ragged)) * (1.0 - tar);
		vec3 beach = mix(srgb(0.80, 0.72, 0.56), srgb(0.56, 0.49, 0.38), 1.0 - smoothstep(SEA + 0.05, SEA + 0.5, land)) * (0.86 + 0.2 * mid.r);
		col = mix(col, beach, sand);
		if (land < SEA + 0.35) {
			float swell = textureLod(grain, p * 0.021 + vec2(TIME * 0.004, 0.0), mip - 5.6).b;
			float deep = SEA - land + (swell - 0.5) * 0.5 + sin(TIME * 0.55 + swell * 9.0) * 0.05;
			float water = smoothstep(0.0, 0.10, deep);
			vec3 sea = mix(srgb(0.26, 0.55, 0.55), srgb(0.075, 0.24, 0.35), smoothstep(0.2, 4.5, deep));
			float foam = (1.0 - smoothstep(0.08, 0.5, deep)) * smoothstep(0.35, 0.6, mid.g + 0.2);
			sea = mix(sea, vec3(0.8), foam * 0.8);
			vec2 a = textureLod(grain, p * 0.043 + vec2(TIME * 0.011, TIME * 0.006), mip - 4.5).rg - 0.5;
			vec2 b = textureLod(grain, p.yx * 0.097 - vec2(TIME * 0.013, TIME * 0.004), mip - 3.4).rg - 0.5;
			float calm = 1.0 - smoothstep(60.0, 420.0, far) * 0.75;
			n = normalize(vec3((a.x + b.x) * 0.22 * calm, 1.0, (a.y + b.y) * 0.22 * calm));
			col = mix(col, sea, water);
			rough = mix(rough, mix(0.13, 0.3, smoothstep(40.0, 300.0, far)) + foam * 0.5, water);
			spec = mix(spec, 0.5, water);
			hold = mix(hold, 0.0, water);
		}
	}

	if (snow > 0.01 && hold > 0.0) {
		// Snow lying: thick on the grass in drifts. Close to, the drifts are a few metres long; further off that would show as one
		// blotch over and over, so there they are broad ones, crossed at a slant that never comes round to the same place.
		vec4 wide = textureLod(grain, mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * p * 0.0067, mip - 7.2);
		float drift = mix(broad.b * 0.6 + mid.b * 0.4, wide.b * 0.75 + 0.12, 0.35 + 0.65 * smoothstep(25.0, 110.0, far));
		float lie = smoothstep(0.0, 0.35, snow * 1.35 - drift * 0.6 - (1.0 - n.y) * 0.5);
		// Where it is trodden or driven on it is thin and grey, with the ground showing dark through it: no hard edge anywhere.
		float thin = clamp(trod * (0.85 + (mid.r - 0.5) * 0.9 + (broad.r - 0.5) * 0.5), 0.0, 1.0);
		thin *= 1.0 - smoothstep(110.0, 260.0, far);
		lie *= 1.0 - 0.62 * thin;
		lie *= mix(1.0, 0.45, out_there * smoothstep(9.0, 26.0, at.y));
		vec3 fresh = mix(srgb(0.80, 0.85, 0.93), srgb(0.95, 0.96, 0.97), smoothstep(0.35, 0.65, drift)) * (0.95 + 0.07 * fine.r);
		fresh = mix(fresh, srgb(0.70, 0.71, 0.73), thin * 0.75);
		col = mix(col, fresh, lie * 0.95);
		rough = mix(rough, mix(0.8, 0.6, thin), lie);
		// Lit as the drifts it is, near enough to see them.
		if (close > 0.0 && detail > 0.5) {
			vec2 lean = (vec2(textureLod(grain, p * 0.045 + vec2(0.006, 0.0), mip - 4.5).b, textureLod(grain, p * 0.045 + vec2(0.0, 0.006), mip - 4.5).b) - broad.b) * -5.0 * close * (1.0 - thin);
			n = normalize(mix(n, normalize(vec3(lean.x, 1.0, lean.y) + n - vec3(0.0, 1.0, 0.0)), lie));
		}
	}
	ALBEDO = col;
	ROUGHNESS = clamp(rough, 0.04, 1.0);
	SPECULAR = spec;
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
}
";

    readonly ShaderMaterial _material;

    public Land(LaneIndex lane)
    {
        Name = "Land";
        CastShadow = ShadowCastingSetting.Off;
        _material = FinishShader.Keep(new ShaderMaterial { Shader = new Shader { Code = Code }, ResourceName = "Land" });
        _material.SetShaderParameter("paths", Paved);
        _material.SetShaderParameter("grain_slope", Grain.Slope);
        Mesh = _level = Build(_material);
        foreach (var (mesh, _) in lane.Meshes)
        {
            // (And the lawns it lays round three houses: pale slabs with straight edges, now that there is grass everywhere.)
            var name = mesh.Name.ToString();
            if (name is not ("ground" or "field") && !name.Contains("_lawn")) continue;
            RenderLayers.Set(mesh, 0);
            mesh.CastShadow = ShadowCastingSetting.Off;
            mesh.GIMode = GIModeEnum.Disabled;
        }
    }

    public void SetWetness(float wet) => _material.SetShaderParameter("wet", wet);
    public void SetSeason(Color lawns, float snow)
    {
        _material.SetShaderParameter("lawn_tint", new Vector3(lawns.R, lawns.G, lawns.B));
        _material.SetShaderParameter("snow", snow);
    }

    static float Smooth(float a, float b, float x)
    {
        var t = Mathf.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    static readonly FastNoiseLite Hills = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.0052f, Seed = 41, FractalOctaves = 3, FractalGain = 0.38f };
    static readonly FastNoiseLite Coast = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.012f, Seed = 5, FractalOctaves = 2 };

    /// <summary>The land's height: 0 where the lane is, hills behind it, a bay past its end with a headland either side.</summary>
    public static float HeightAt(float x, float z)
    {
        var dx = Mathf.Max(Mathf.Max(MinX - x, x - MaxX), 0f);
        var dz = Mathf.Max(Mathf.Max(MinZ - z, z - MaxZ), 0f);
        var away = Mathf.Sqrt(dx * dx + dz * dz);
        if (away <= 0) return 0;
        var roll = Hills.GetNoise2D(x, z) * 0.5f + 0.5f;
        var rise = Smooth(0, 190, away) * (5f + 25f * roll) + Smooth(130, 420, away) * (12f + 58f * roll * roll);
        var shore = Smooth(176, 236, x + Coast.GetNoise2D(x, z) * 16f - Mathf.Max(0f, Mathf.Abs(z) - 60f) * 0.42f);
        return Mathf.Lerp(rise, -7f, shore);
    }

    static float[] Lines(float from, float a, float b, float to)
    {
        // Two metres of flat need no corners; the hills want them every nine metres near by, and fewer further off.
        var lines = new System.Collections.Generic.List<float>();
        void Out(float start, float end)
        {
            var sign = Mathf.Sign(end - start);
            var at = start;
            var step = 8f;
            while ((end - at) * sign > 0) { lines.Add(at); at += step * sign; step = Mathf.Min(step * 1.045f, 22f); }
            lines.Add(end);
        }
        Out(a, from);
        lines.Reverse();
        for (var x = a + 25f; x < b - 5f; x += 25f) lines.Add(x);
        Out(b, to);
        return lines.ToArray();
    }

    readonly ArrayMesh _level;
    // The countryside and coastline never move. Keep their vertices and
    // triangles so shaping the yard never asks the hill noise again.
    readonly List<Vector3> _country = new(), _normals = new();
    readonly List<Vector2> _uv = new();
    readonly List<int> _indices = new();

    // Cache the tessellation by square. An edit only resamples
    // squares it touches. Pack the cached triangles into the one lawn draw.
    sealed class Tile
    {
        public readonly List<FieldTerrain> Patches = new();
        public readonly List<Vec3> Corners = new();

        public bool Matches(List<FieldTerrain> next)
        {
            if (Patches.Count != next.Count) return false;
            for (int i = 0; i < next.Count; i++) if (!Patches[i].SameShape(next[i])) return false;
            return true;
        }
    }

    readonly Dictionary<(float, float), Tile> _tiles = new();
    LawnHeights? _heights;
    IReadOnlyList<FieldTerrain> _terrain = System.Array.Empty<FieldTerrain>();

    public void Shape(IReadOnlyList<FieldTerrain> patches, Tufts? tufts, Flora.FloraView? flora = null)
    {
        if (ReferenceEquals(patches, _terrain)) return;
        var changed = _terrain.Count != patches.Count;
        for (int i = 0; !changed && i < patches.Count; i++) changed = !_terrain[i].SameShape(patches[i]);
        _terrain = patches;
        if (!changed) return;
        if (patches.Count == 0) _tiles.Clear();
        var lawn = _heights = patches.Count == 0 ? null : new LawnHeights(patches, _heights);
        Mesh = lawn == null ? _level : Build(_material, lawn);
        tufts?.Shape(lawn);
        flora?.Shape(lawn);
    }

    ArrayMesh Build(Material material, LawnHeights? lawn = null)
    {
        var xs = Lines(-520, MinX, MaxX, 700);
        var zs = Lines(-520, MinZ, MaxZ, 520);
        var at = new List<Vector3>();
        var normal = new List<Vector3>();
        var uv = new List<Vector2>();
        var index = new List<int>();
        var vertices = new Dictionary<(float, float), int>();
        float Lift(float x, float z) => lawn?.At(x, z) ?? 0;
        int Vertex(float x, float z, float lift = 0)
        {
            if (vertices.TryGetValue((x, z), out int id)) return id;
            vertices[(x, z)] = id = at.Count;
            var height = HeightAt(x, z);
            at.Add(new Vector3(x, Mathf.Max(height, Sea) + lift, z));
            // UV carries the coastline. A hollow in the lawn is still grass.
            uv.Add(new Vector2(height, 0));
            const float e = 1.5f, step = (float)TerrainGrid.Step;
            var n = new Vector3(HeightAt(x - e, z) - HeightAt(x + e, z), 2 * e, HeightAt(x, z - e) - HeightAt(x, z + e));
            n.X += (Lift(x - step, z) - Lift(x + step, z)) * e / step;
            n.Z += (Lift(x, z - step) - Lift(x, z + step)) * e / step;
            normal.Add(n.Normalized());
            return id;
        }
        void Quad(double left, double top, double right, double bottom)
        {
            int a = Vertex((float)left, (float)top), b = Vertex((float)right, (float)top);
            int c = Vertex((float)right, (float)bottom), d = Vertex((float)left, (float)bottom);
            index.Add(a); index.Add(b); index.Add(c);
            index.Add(a); index.Add(c); index.Add(d);
        }
        bool Lawn(int i, int j) => xs[i - 1] >= MinX && xs[i] <= MaxX && zs[j - 1] >= MinZ && zs[j] <= MaxZ;
        if (lawn == null)
        {
            for (int j = 1; j < zs.Length; j++)
                for (int i = 1; i < xs.Length; i++)
                    if (!Lawn(i, j)) Quad(xs[i - 1], zs[j - 1], xs[i], zs[j]);
            _country.AddRange(at); _normals.AddRange(normal); _uv.AddRange(uv); _indices.AddRange(index);
        }
        else
        {
            at.AddRange(_country); normal.AddRange(_normals); uv.AddRange(_uv); index.AddRange(_indices);
        }
        if (lawn == null)
        {
            for (int j = 1; j < zs.Length; j++)
                for (int i = 1; i < xs.Length; i++)
                    if (Lawn(i, j)) Quad(xs[i - 1], zs[j - 1], xs[i], zs[j]);
        }
        else
        {
            // The same squares as the level lawn has where nothing is shaped, quarters of them where something is.
            const float side = 12.5f;
            var local = new List<FieldTerrain>();
            bool Touched(float x, float z, float right, float bottom)
            {
                local.Clear();
                foreach (var p in lawn.Patches)
                    if (p.X + p.Radius > x && p.X - p.Radius < right && p.Z + p.Radius > z && p.Z - p.Radius < bottom) local.Add(p);
                return local.Count > 0;
            }
            for (int j = 1; j < zs.Length; j++)
                for (int i = 1; i < xs.Length; i++)
                {
                    if (!Lawn(i, j)) continue;
                    var whole = !Touched(xs[i - 1], zs[j - 1], xs[i], zs[j]);
                    float wide = whole ? xs[i] - xs[i - 1] : side, deep = whole ? zs[j] - zs[j - 1] : side;
                    for (var x = xs[i - 1]; x < xs[i]; x += wide)
                        for (var z = zs[j - 1]; z < zs[j]; z += deep)
                        {
                            float right = Mathf.Min(x + wide, xs[i]), bottom = Mathf.Min(z + deep, zs[j]);
                            if (whole || !Touched(x, z, right, bottom))
                            {
                                _tiles.Remove((x, z));
                                Quad(x, z, right, bottom);
                                continue;
                            }
                            if (!_tiles.TryGetValue((x, z), out var tile) || !tile.Matches(local))
                            {
                                _tiles[(x, z)] = tile = new Tile();
                                tile.Patches.AddRange(local);
                                TerrainGrid.Surface(local, x, z, right, bottom, (a, b, c) =>
                                {
                                    tile.Corners.Add(a);
                                    tile.Corners.Add(b);
                                    tile.Corners.Add(c);
                                });
                            }
                            foreach (var point in tile.Corners) index.Add(Vertex((float)point.X, (float)point.Z, (float)point.Y));
                        }
                }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normal.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
