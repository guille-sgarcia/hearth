using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// One material for every plain painted surface of the lane. The city file gives each board, trim and pot its own
/// untextured material, hundreds of them, and every one is a state change and a draw of its own. Here the colour,
/// roughness, metal and what the rain does to it ride on the vertices instead (<see cref="Encode"/>), and one shader
/// reads them, doing what <see cref="LaneMaterials"/> does to the materials themselves: the wet darkens and smooths, the
/// season tints leaves and lawns. The picture is the same; only the number of materials changes.
/// </summary>
public sealed class LanePaint
{
    /// <summary>Which of the few variants a surface needs: what is seen of it, leaves lit from behind, and how much snow it keeps.</summary>
    public readonly record struct Sort(bool TwoSided, bool Leaf, float SnowHold);

    // (COLOR holds the colour as authored, in sRGB: it is tinted there and then made linear, as a material's colour is.)
    // The same shader draws a node by itself, before its batch is made or while it stands aside: there what the vertices
    // carry comes as uniforms (LONE), so the two look alike.
    const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, {CULL}, diffuse_burley, specular_schlick_ggx;
uniform vec3 leaf_tint = vec3(1.0);
uniform vec3 lawn_tint = vec3(1.0);
uniform float snow = 0.0;
#ifdef LONE
uniform vec3 own_paint = vec3(1.0);
uniform vec4 own_a = vec4(0.8, 0.0, 0.5, 0.0);
uniform vec4 own_b = vec4(1.0, 0.0, 0.0, 0.0);
#endif
varying flat vec3 paint;
varying flat vec3 through;
varying flat vec3 surface;
varying flat int v_kind;
varying vec3 v_at;
varying vec3 v_face;
" + FinishShader.Common + FinishShader.Apply + @"
vec3 to_linear(vec3 c) {
	return mix(pow((c + vec3(0.055)) * (1.0 / 1.055), vec3(2.4)), c * (1.0 / 12.92), lessThan(c, vec3(0.04045)));
}
void vertex() {
#ifdef LONE
	vec3 c = own_paint; vec4 a = own_a; vec4 b = own_b;
#else
	vec3 c = COLOR.rgb; vec4 a = CUSTOM0; vec4 b = CUSTOM1;
#endif
	vec3 tint = b.g > 0.75 ? lawn_tint : b.g > 0.25 ? leaf_tint : vec3(1.0);
	paint = to_linear(c * (1.0 - a.a * wet) * tint);
	through = to_linear(c * 0.45);
	surface = a.rgb;
	surface.r = mix(surface.r, min(surface.r, b.r), wet);
	v_kind = int(b.b * 255.0 + 0.5);
	v_at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_face = MODEL_NORMAL_MATRIX * NORMAL;
}
void fragment() {
	vec3 col = paint;
	float rough = surface.r;
	if (v_kind > 0) {
		vec3 n = normalize(v_face);
		n = FRONT_FACING ? n : -n;
		finish(v_kind, v_at, n, length(VERTEX), col, rough);
		NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	}
	// (The snow lies on a lawn slab's top; its edge is under it too, not a dark line round it.)
	if (v_kind == 1 && v_face.y < 0.5) col = mix(col, vec3(0.70, 0.76, 0.85), snow * 0.9);
	{DUST}
	ALBEDO = col;
	ROUGHNESS = rough;
	METALLIC = surface.g;
	SPECULAR = surface.b;
	{LEAF}
}
";

    static readonly Dictionary<(bool, bool, bool), Shader> Shaders = new();
    readonly Dictionary<Sort, ShaderMaterial> _made = new();
    readonly List<ShaderMaterial> _lone = new();
    float _wet, _snow;
    Color _leaf = Colors.White, _lawn = Colors.White;

    /// <summary>The snow-holding variants, with how much they hold (for <see cref="SeasonLook"/>).</summary>
    public IEnumerable<(Material Material, float Hold)> Catchers()
    {
        foreach (var (sort, mat) in _made) if (sort.SnowHold > 0) yield return (mat, sort.SnowHold);
    }

    public ShaderMaterial Of(Sort sort)
    {
        if (_made.TryGetValue(sort, out var mat)) return mat;
        mat = FinishShader.Keep(new ShaderMaterial { Shader = ShaderOf(sort.TwoSided, sort.Leaf, false), ResourceName = $"LanePaint{(sort.Leaf ? ".leaf" : "")}{(sort.TwoSided ? ".thin" : "")}{(sort.SnowHold > 0 ? $".snow{sort.SnowHold:0.0}" : "")}" });
        _made[sort] = mat;
        Set(mat);
        return mat;
    }

    static Shader ShaderOf(bool twoSided, bool leaf, bool lone)
    {
        if (Shaders.TryGetValue((twoSided, leaf, lone), out var shader)) return shader;
        var code = Code.Replace("{CULL}", twoSided ? "cull_disabled" : "cull_back").Replace("{LEAF}", leaf ? "BACKLIGHT = through * (1.0 - snow * 0.6);" : "")
            // Snow caught on what of a tree or a bush faces the sky.
            .Replace("{DUST}", leaf ? "col = mix(col, vec3(0.80, 0.84, 0.90), snow * 0.88 * smoothstep(0.15, 0.75, normalize(v_face).y));" : "");
        if (lone) code = code.Replace("shader_type spatial;", "shader_type spatial;\n#define LONE");
        return Shaders[(twoSided, leaf, lone)] = Hearth.View.OneShader.Of(code);
    }

    /// <summary>The paint on one node's own surface: what <see cref="Encode"/> puts on a batch's vertices, as this material's settings.</summary>
    public ShaderMaterial Lone(LaneMaterials.Look look, string name)
    {
        var (colour, a, b) = Encode(look);
        var mat = FinishShader.Keep(new ShaderMaterial { Shader = ShaderOf(true, false, true), ResourceName = name });
        mat.SetShaderParameter("own_paint", new Vector3(colour.R, colour.G, colour.B));
        mat.SetShaderParameter("own_a", new Vector4(a[0], a[1], a[2], a[3]) / 255f);
        mat.SetShaderParameter("own_b", new Vector4(b[0], b[1], b[2], b[3]) / 255f);
        _lone.Add(mat);
        Set(mat);
        return mat;
    }

    void Set(ShaderMaterial mat)
    {
        mat.SetShaderParameter("wet", _wet);
        mat.SetShaderParameter("snow", _snow);
        mat.SetShaderParameter("leaf_tint", new Vector3(_leaf.R, _leaf.G, _leaf.B));
        mat.SetShaderParameter("lawn_tint", new Vector3(_lawn.R, _lawn.G, _lawn.B));
    }

    /// <summary>The snow lying, 0 to 1: leaves are dusted with it.</summary>
    public void SetSnow(float snow)
    {
        _snow = snow;
        foreach (var mat in _made.Values) Set(mat);
        foreach (var mat in _lone) Set(mat);
    }

    /// <summary>The street's wet and the season's tints, as <see cref="LaneMaterials"/> puts them on its own materials.</summary>
    public void Recolor(float wet, Color leaf, Color lawn)
    {
        (_wet, _leaf, _lawn) = (wet, leaf, lawn);
        foreach (var mat in _made.Values) Set(mat);
        foreach (var mat in _lone) Set(mat);
    }

    /// <summary>
    /// Whether the shader draws this material as it is: plain, opaque, with none of the features it does not have.
    /// (Leaves have the backlight <see cref="LaneMaterials"/> gives them, which it does draw.)
    /// </summary>
    public static bool Plain(StandardMaterial3D m, LaneMaterials.Look look)
    {
        if (look.Finish != Finish.Plain) return true;
        var kind = look.Kind;
        if (kind is LaneMaterials.Surface.Glass or LaneMaterials.Surface.Glow or LaneMaterials.Surface.Water) return false;
        if (m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || m.EmissionEnabled || m.NormalEnabled || m.ClearcoatEnabled || m.RimEnabled) return false;
        if (m.AnisotropyEnabled || m.SubsurfScatterEnabled || m.HeightmapEnabled || m.DetailEnabled || m.RefractionEnabled || m.AOEnabled) return false;
        if (m.VertexColorUseAsAlbedo || m.NoDepthTest || m.Grow || m.BlendMode != BaseMaterial3D.BlendModeEnum.Mix) return false;
        if (m.ShadingMode != BaseMaterial3D.ShadingModeEnum.PerPixel || m.CullMode == BaseMaterial3D.CullModeEnum.Front) return false;
        if (m.SpecularMode != BaseMaterial3D.SpecularModeEnum.SchlickGgx || m.DiffuseMode != BaseMaterial3D.DiffuseModeEnum.Burley) return false;
        if (m.BacklightEnabled != (kind == LaneMaterials.Surface.Foliage)) return false;
        for (var i = 0; i < (int)BaseMaterial3D.TextureParam.Max; i++) if (m.GetTexture((BaseMaterial3D.TextureParam)i) != null) return false;
        return true;
    }

    static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

    /// <summary>A material as the bytes its vertices carry: CUSTOM0 (roughness, metal, specular, wet darkening) and CUSTOM1 (wet roughness, tint, finish).</summary>
    public static (Color Colour, byte[] Custom0, byte[] Custom1) Encode(LaneMaterials.Look look) => (
        look.Albedo,
        new[] { Byte(look.Roughness), Byte(look.Metallic), Byte(look.Specular), Byte(look.Darken) },
        new[] { Byte(look.WetRoughness), look.Kind == LaneMaterials.Surface.Lawn ? (byte)255 : look.Kind == LaneMaterials.Surface.Foliage ? (byte)128 : (byte)0, (byte)look.Finish, (byte)0 });
}
