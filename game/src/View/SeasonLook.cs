using Godot;

namespace Hearth.View;

/// <summary>
/// The season on the lane: leaves and lawns shade through the year (fresh in spring, full in summer,
/// rust and gold in autumn, dull in winter), and snow settles on what faces the sky (lawns, the
/// road, paths and roofs) as a soft white pass over their own material, thickest on the flat and in
/// drifts, thin on slopes. It only draws: the sim says the date and how much snow lies
/// (<c>Seasons.SnowCover</c>).
/// </summary>
public sealed class SeasonLook
{
    const string SnowShader = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_lambert, specular_schlick_ggx;
uniform float cover = 0.0;
// How much of the cover a surface keeps: 1 on lawns and roofs, less on paths and the road, which are
// walked and driven into grey slush with the dark showing through.
uniform float hold = 1.0;
// The street's own texture: the lane's ground is one painted sheet, road and grass, and only the road is driven on.
uniform sampler2D ground : source_color, hint_default_black, filter_linear_mipmap, repeat_enable;
uniform bool painted = false;
uniform vec2 ground_scale = vec2(1.0);
uniform vec2 ground_offset = vec2(0.0);
varying vec3 world_pos;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}
// The lie of the snow in metres: long low drifts, a lumpier skin on them, and a fine crust near the eye.
float lay(vec2 p, float near) {
	return noise(p * 0.42) * 0.6 + noise(p * 1.25 + 7.0) * 0.13 + noise(p * 5.5) * 0.014 * near;
}
void vertex() {
	// Sit a hair above the surface so the pass never fights it.
	VERTEX += NORMAL * 0.004;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
	// Pitched roofs hold a thinner coat than the flat, so their courses still show through.
	// The face's own lie, not its vertices': the yards' lawn slabs share their corners with their sides, so
	// their normals lean 55 degrees and the lawns in front of the houses stayed green under a white lane.
	vec3 face = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
	face *= dot(face, VIEW) < 0.0 ? -1.0 : 1.0;
	vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(face, 0.0)).xyz);
	float kept = hold;
	if (painted) {
		vec3 under = texture(ground, UV * ground_scale + ground_offset).rgb;
		kept = mix(hold, 1.0, smoothstep(0.02, 0.07, under.g - max(under.r, under.b)));
	}
	// (The steepest hip on the lane is 57 degrees; it keeps a thin coat, and only upright faces keep none.)
	float up = smoothstep(0.1, 0.8, world_normal.y);
	float drift = noise(world_pos.xz * 0.45) * 0.65 + noise(world_pos.xz * 2.3) * 0.35;
	float lie = smoothstep(0.0, 0.35, cover * 1.35 - drift * 0.6 - (1.0 - up) * 0.4);
	// The road and paths are worn into long grey runs (wheels and feet, along the lane) with the
	// ground showing between; lawns and roofs keep the whole cover.
	float tracks = noise(vec2(world_pos.x * 0.12, world_pos.z * 1.7)) * 0.7 + noise(world_pos.xz * 1.1) * 0.3;
	lie *= 1.0 - (1.0 - kept) * 2.0 * smoothstep(0.3, 0.62, tracks);
	ALPHA = mix(0.3, 1.0, up * up) * lie * 0.94 * smoothstep(0.05, 0.3, world_normal.y);
	// Fresh snow is not paint: blue in the hollows, a fine sparkle grain, and no brighter than paper
	// (pure white under a clear noon sun blew the whole street out). Trodden snow is greyer.
	float grain = noise(world_pos.xz * 18.0);
	vec3 fresh = mix(vec3(0.72, 0.77, 0.86), vec3(0.88, 0.9, 0.92), drift) * (0.94 + 0.06 * grain);
	ALBEDO = mix(fresh * vec3(0.74, 0.74, 0.76), fresh, kept);
	// Shade it as the drifts it is. The mesh under it is flat and took the sun evenly, so a snowed lawn was one
	// unbroken sheet at the top of the tonemap. (The crust fades with distance, where it would only shimmer.)
	float near = 1.0 - smoothstep(8.0, 26.0, length(VERTEX));
	float e = 0.12;
	float h = lay(world_pos.xz, near);
	vec2 slope = vec2(lay(world_pos.xz + vec2(e, 0.0), near) - h, lay(world_pos.xz + vec2(0.0, e), near) - h) / e;
	vec3 lying = normalize(world_normal + vec3(-slope.x, 0.0, -slope.y) * up * kept);
	NORMAL = normalize((VIEW_MATRIX * vec4(lying, 0.0)).xyz);
	// The hollows between drifts see less sky: bluer and darker.
	float hollow = 1.0 - smoothstep(0.16, 0.56, h);
	ALBEDO *= mix(vec3(0.92), vec3(0.6, 0.68, 0.83), hollow * kept);
	ROUGHNESS = 0.6 + 0.3 * grain;
	SPECULAR = 0.35;
}
";

    readonly LaneMaterials _materials;
    readonly Shader _shader = new() { Code = SnowShader };
    readonly System.Collections.Generic.Dictionary<float, ShaderMaterial> _passes = new();
    readonly System.Collections.Generic.List<ShaderMaterial> _painted = new();
    float _cover = -1;
    readonly System.Collections.Generic.List<(Material Mat, ShaderMaterial Pass)> _catchers = new();

    public SeasonLook(LaneMaterials materials)
    {
        _materials = materials;
        foreach (var (mat, hold) in materials.SnowCatchers())
        {
            if (mat.NextPass != null) continue;
            if (hold < 1f && mat is StandardMaterial3D { AlbedoTexture: { } sheet, Uv1Triplanar: false } street)
            {
                var own = new ShaderMaterial { Shader = _shader, RenderPriority = 1 };
                own.SetShaderParameter("cover", 0f);
                own.SetShaderParameter("hold", hold);
                own.SetShaderParameter("painted", true);
                own.SetShaderParameter("ground", sheet);
                own.SetShaderParameter("ground_scale", new Vector2(street.Uv1Scale.X, street.Uv1Scale.Y));
                own.SetShaderParameter("ground_offset", new Vector2(street.Uv1Offset.X, street.Uv1Offset.Y));
                _painted.Add(own);
                _catchers.Add((mat, own));
                continue;
            }
            if (!_passes.TryGetValue(hold, out var pass))
            {
                pass = new ShaderMaterial { Shader = _shader, RenderPriority = 1 };
                pass.SetShaderParameter("cover", 0f);
                pass.SetShaderParameter("hold", hold);
                _passes[hold] = pass;
            }
            _catchers.Add((mat, pass));
        }
    }

    /// <summary>Leaf and lawn tints by the share of the year gone (0 the first of spring), smoothly round the year.</summary>
    public static (Color Leaves, Color Lawns) TintsAt(float year)
    {
        // Spring, summer, autumn, winter, keyed at the middle of each season.
        Color[] leaves = { new(0.95f, 1.06f, 0.88f), new(0.98f, 1f, 0.95f), new(1.45f, 0.78f, 0.38f), new(0.78f, 0.78f, 0.7f) };
        Color[] lawns = { new(0.98f, 1.05f, 0.92f), new(1.04f, 1f, 0.84f), new(1.06f, 0.94f, 0.72f), new(0.86f, 0.86f, 0.8f) };
        var at = Mathf.PosMod(year * 4f - 0.5f, 4f);
        var from = (int)Mathf.Floor(at);
        var t = at - from;
        t = t * t * (3f - 2f * t);
        var to = (from + 1) % 4;
        return (leaves[from].Lerp(leaves[to], t), lawns[from].Lerp(lawns[to], t));
    }

    /// <summary>The year's share gone and the snow lying, 0 none to 1 white over.</summary>
    public void Apply(float year, float snow)
    {
        var (leaves, lawns) = TintsAt(year);
        // Under snow the lawns read paler and the leaves duller.
        leaves = leaves.Lerp(new Color(0.85f, 0.87f, 0.86f), snow * 0.4f);
        _materials.SetSeasonTint(leaves, lawns);
        if (Mathf.Abs(snow - _cover) < 0.002f) return;
        // No pass at all on a bare street: it costs nothing until snow lies.
        if ((snow > 0.01f) != (_cover > 0.01f)) foreach (var (mat, pass) in _catchers) mat.NextPass = snow > 0.01f ? pass : null;
        _cover = snow;
        foreach (var pass in _passes.Values) pass.SetShaderParameter("cover", snow);
        foreach (var pass in _painted) pass.SetShaderParameter("cover", snow);
    }
}
