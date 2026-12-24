using System;
using Godot;

namespace Hearth.View;

/// <summary>
/// The ground the lane stands on and the country round it, in one mesh and one material: flat under the houses, with the
/// road, the green's paving and the front paths drawn where the lane file paints them, then meadows that climb into wooded
/// hills behind the houses, and past the street's far end a beach and the sea. The road goes on at both ends. The file's own
/// two sheets (<c>ground</c>, <c>field</c>) stay for collision and footsteps, but are not drawn.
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
	vec3 n = normalize(slope);
	vec4 broad = texture(grain, p * 0.045);
	vec4 mid = texture(grain, p * 0.23);
	vec4 fine = detail > 0.5 ? texture(grain, p * 1.35) : vec4(0.5, 0.5, 0.5, 0.0);

	vec2 r = road(p);
	float off = abs(r.x) - ROAD_HALF;
	float paved = 1e3;
	for (int i = 0; i < 8; i++) paved = min(paved, box(p, paths[i]));
	float green = box(p, paths[8]);
	paved = min(paved, green);

	// Grass over everything, less kept away from the houses.
	float kept = 1.0 - smoothstep(0.0, 26.0, max(max(-48.0 - p.x, p.x - 134.0), max(-27.0 - p.y, p.y - 24.0)));
	float height;
	vec3 col = grass(p, far, kept * 0.55, lawn_tint, height);
	float rough = 0.94;
	float spec = 0.22;
	float hold = 1.0;
	// Seen along the blades the tips catch the light.
	float graze = pow(1.0 - clamp(dot(normalize(VIEW), normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz)), 0.0, 1.0), 3.0);
	col *= 1.0 + graze * 0.35;

	// The country beyond: fields in their own greens and golds with hedges between, woods on the slopes.
	float out_there = 1.0 - kept;
	if (out_there > 0.0) {
		vec2 q = mat2(vec2(0.92, 0.39), vec2(-0.39, 0.92)) * p / vec2(62.0, 46.0) + (texture(grain, p * 0.0042).rb - 0.5) * 0.55;
		vec2 id = floor(q);
		float own = hash2(id + 17.0);
		vec3 field = mix(srgb(0.365, 0.45, 0.205), srgb(0.545, 0.545, 0.285), smoothstep(0.45, 1.0, own));
		field = mix(field, srgb(0.30, 0.41, 0.20), step(own, 0.3));
		field *= 0.78 + 0.4 * broad.b + 0.10 * (mid.r - 0.5);
		vec2 e = abs(fract(q) - 0.5);
		float hedge = smoothstep(0.468, 0.488, max(e.x, e.y) + (mid.g - 0.5) * 0.022);
		field = mix(field, srgb(0.17, 0.25, 0.11), hedge * 0.75);
		float crowns = texture(grain, p * 0.055).g;
		float high = smoothstep(11.0, 19.0, at.y + (texture(grain, p * 0.0075).b - 0.5) * 26.0 + (crowns - 0.5) * 9.0);
		vec3 wood = mix(srgb(0.13, 0.215, 0.10), srgb(0.285, 0.385, 0.165), smoothstep(0.15, 0.7, crowns)) * (0.8 + 0.4 * broad.b);
		field = mix(field, wood, high);
		n = normalize(n + vec3(crowns - 0.5, 0.0, mid.g - 0.5) * 0.7 * high);
		col = mix(col, field * mix(vec3(1.0), lawn_tint, 0.8), smoothstep(0.1, 1.0, out_there));
	}
	// Blades and clumps turn the light a little, close to.
	if (detail > 1.5 && near > 0.0) {
		float e = 0.03;
		float hx = texture(grain, (p + vec2(e, 0.0)) * 0.9).g - texture(grain, (p - vec2(e, 0.0)) * 0.9).g;
		float hz = texture(grain, (p + vec2(0.0, e)) * 0.9).g - texture(grain, (p - vec2(0.0, e)) * 0.9).g;
		n = normalize(n - vec3(hx, 0.0, hz) * 1.5 * near);
	}

	// Trodden, dry ground where grass meets paving, in a ragged line.
	float rag = (mid.r - 0.5) * 0.5 + (fine.g - 0.5) * 0.18;
	float worn = 1.0 - smoothstep(0.0, 0.42, min(paved, off) + rag);
	vec3 soil = srgb(0.43, 0.36, 0.26) * (0.75 + 0.5 * fine.r);
	col = mix(col, soil, worn * 0.7);

	// The green's paving and the front paths: flags in a running bond, the grass creeping in at their edges.
	float on = 1.0 - smoothstep(-0.03, 0.03 + foot, paved + rag * 0.12);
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
	}

	// The road: grey stone in old tar, paler where the wheels run, patched, cracked, sanded at its edges.
	float tar = 1.0 - smoothstep(-0.02, 0.03 + foot, off + rag * 0.1 * step(134.0, abs(p.x - 40.0) + 40.0));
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
		vec2 in_it = fract(cut);
		float patched = step(0.86, hash2(where + 31.0)) * step(0.12, in_it.x) * step(in_it.x, 0.18 + 0.5 * hash2(where + 5.0)) * step(0.1, in_it.y) * step(in_it.y, 0.86);
		road_col = mix(road_col, srgb(0.21, 0.21, 0.22) * (0.9 + 0.2 * fine.r), patched * 0.75);
		float crack = smoothstep(0.80, 0.97, texture(grain, p * 0.11).a) * smoothstep(0.48, 0.66, broad.b);
		road_col *= 1.0 - crack * 0.42 * (1.0 - smoothstep(20.0, 60.0, far));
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
			road_col *= 1.0 - 0.45 * wet;
			road_rough = mix(mix(road_rough, 0.34, wet), 0.04, pool);
			road_col *= 1.0 - 0.35 * pool;
			rn = normalize(mix(rn, vec3(0.0, 1.0, 0.0), pool));
		}
		col = mix(col, road_col, tar);
		rough = mix(rough, road_rough, tar);
		spec = mix(spec, 0.5, tar);
		n = normalize(mix(n, normalize(rn + (n - vec3(0.0, 1.0, 0.0))), tar));
		hold = mix(hold, 0.6, tar);
	}
	col *= 1.0 - 0.22 * wet * (1.0 - tar) * (1.0 - on);
	rough = mix(rough, min(rough, 0.6), wet * (1.0 - tar) * (1.0 - on) * 0.6);

	// The shore: sand up to the grass, foam, then the sea.
	if (land < 1.2) {
		float ragged = land + (broad.b - 0.5) * 0.9 + (mid.r - 0.5) * 0.25;
		float sand = (1.0 - smoothstep(-0.55, -0.15, ragged)) * (1.0 - tar);
		vec3 beach = mix(srgb(0.80, 0.72, 0.56), srgb(0.56, 0.49, 0.38), 1.0 - smoothstep(SEA + 0.05, SEA + 0.5, land)) * (0.86 + 0.2 * mid.r);
		col = mix(col, beach, sand);
		float swell = texture(grain, p * 0.021 + vec2(TIME * 0.004, 0.0)).b;
		float deep = SEA - land + (swell - 0.5) * 0.5 + sin(TIME * 0.55 + swell * 9.0) * 0.05;
		float water = smoothstep(0.0, 0.10, deep);
		if (water > 0.0) {
			vec3 sea = mix(srgb(0.26, 0.55, 0.55), srgb(0.075, 0.24, 0.35), smoothstep(0.2, 4.5, deep));
			float foam = (1.0 - smoothstep(0.08, 0.5, deep)) * smoothstep(0.35, 0.6, mid.g + 0.2);
			sea = mix(sea, vec3(0.8), foam * 0.8);
			vec2 a = texture(grain, p * 0.043 + vec2(TIME * 0.011, TIME * 0.006)).rg - 0.5;
			vec2 b = texture(grain, p.yx * 0.097 - vec2(TIME * 0.013, TIME * 0.004)).rg - 0.5;
			float calm = 1.0 - smoothstep(60.0, 420.0, far) * 0.75;
			n = normalize(vec3((a.x + b.x) * 0.22 * calm, 1.0, (a.y + b.y) * 0.22 * calm));
			col = mix(col, sea, water);
			rough = mix(rough, mix(0.13, 0.3, smoothstep(40.0, 300.0, far)) + foam * 0.5, water);
			spec = mix(spec, 0.5, water);
			hold = mix(hold, 0.0, water);
		}
	}

	if (snow > 0.01 && hold > 0.0) {
		// Snow lying: thick on the grass in drifts, worn into grey runs on the road and paths.
		float drift = broad.b * 0.6 + mid.b * 0.4;
		float lie = smoothstep(0.0, 0.35, snow * 1.35 - drift * 0.6 - (1.0 - n.y) * 0.5);
		float tracks = texture(grain, vec2(r.y * 0.03, r.x * 0.42)).r * 0.7 + mid.r * 0.3;
		lie *= 1.0 - (1.0 - hold) * 2.0 * smoothstep(0.42, 0.6, tracks) * step(hold, 0.99);
		lie *= mix(1.0, 0.45, out_there * smoothstep(9.0, 26.0, at.y));
		vec3 fresh = mix(srgb(0.80, 0.85, 0.93), srgb(0.95, 0.96, 0.97), smoothstep(0.35, 0.65, drift)) * (0.95 + 0.07 * fine.r);
		fresh *= mix(0.72, 1.0, smoothstep(0.55, 1.0, hold));
		col = mix(col, fresh, lie * 0.95);
		rough = mix(rough, 0.8, lie);
		vec3 lying = vec3((texture(grain, p * 0.045 + vec2(0.006, 0.0)).b - broad.b) * -5.0, 1.0, (texture(grain, p * 0.045 + vec2(0.0, 0.006)).b - broad.b) * -5.0);
		n = normalize(mix(n, normalize(lying + n - vec3(0.0, 1.0, 0.0)), lie));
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
        Mesh = Build(_material);
        foreach (var (mesh, _) in lane.Meshes)
        {
            if (mesh.Name.ToString() is not ("ground" or "field")) continue;
            mesh.Layers = 0;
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

    static ArrayMesh Build(Material material)
    {
        var xs = Lines(-520, MinX, MaxX, 700);
        var zs = Lines(-520, MinZ, MaxZ, 520);
        var (w, h) = (xs.Length, zs.Length);
        var at = new Vector3[w * h];
        var normal = new Vector3[w * h];
        var uv = new Vector2[w * h];
        for (var j = 0; j < h; j++)
            for (var i = 0; i < w; i++)
            {
                var (x, z) = (xs[i], zs[j]);
                var height = HeightAt(x, z);
                const float e = 1.5f;
                at[j * w + i] = new Vector3(x, Mathf.Max(height, Sea), z);
                uv[j * w + i] = new Vector2(height, 0);
                normal[j * w + i] = new Vector3(HeightAt(x - e, z) - HeightAt(x + e, z), 2 * e, HeightAt(x, z - e) - HeightAt(x, z + e)).Normalized();
            }
        var index = new int[(w - 1) * (h - 1) * 6];
        var n = 0;
        for (var j = 0; j + 1 < h; j++)
            for (var i = 0; i + 1 < w; i++)
            {
                var a = j * w + i;
                foreach (var k in new[] { a, a + 1, a + w + 1, a, a + w + 1, a + w }) index[n++] = k;
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at;
        arrays[(int)Mesh.ArrayType.Normal] = normal;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = index;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
