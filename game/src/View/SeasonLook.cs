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
varying vec3 world_pos;
varying vec3 world_normal;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}
void vertex() {
	// Sit a hair above the surface so the pass never fights it.
	VERTEX += NORMAL * 0.004;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	float up = smoothstep(0.35, 0.8, world_normal.y);
	float drift = noise(world_pos.xz * 0.45) * 0.65 + noise(world_pos.xz * 2.3) * 0.35;
	float lie = smoothstep(0.0, 0.35, cover * 1.35 - drift * 0.6 - (1.0 - up) * 0.4);
	ALPHA = up * lie * 0.94;
	// Fresh snow is not paint: a faint blue in the hollows and a fine sparkle grain.
	float grain = noise(world_pos.xz * 18.0);
	ALBEDO = mix(vec3(0.82, 0.86, 0.93), vec3(0.96, 0.97, 0.99), drift) * (0.95 + 0.05 * grain);
	ROUGHNESS = 0.6 + 0.3 * grain;
	SPECULAR = 0.35;
}
";

    readonly LaneMaterials _materials;
    readonly ShaderMaterial _snow;
    float _cover = -1;
    readonly System.Collections.Generic.List<StandardMaterial3D> _catchers = new();

    public SeasonLook(LaneMaterials materials)
    {
        _materials = materials;
        _snow = new ShaderMaterial { Shader = new Shader { Code = SnowShader }, RenderPriority = 1 };
        _snow.SetShaderParameter("cover", 0f);
        foreach (var mat in materials.SnowCatchers()) if (mat.NextPass == null) _catchers.Add(mat);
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
        if ((snow > 0.01f) != (_cover > 0.01f)) foreach (var mat in _catchers) mat.NextPass = snow > 0.01f ? _snow : null;
        _cover = snow;
        _snow.SetShaderParameter("cover", snow);
    }
}
