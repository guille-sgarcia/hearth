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
    const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, {CULL}, diffuse_burley, specular_schlick_ggx;
uniform float wet = 0.0;
uniform vec3 leaf_tint = vec3(1.0);
uniform vec3 lawn_tint = vec3(1.0);
varying flat vec3 paint;
varying flat vec3 through;
varying flat vec3 surface;
vec3 to_linear(vec3 c) {
	return mix(pow((c + vec3(0.055)) * (1.0 / 1.055), vec3(2.4)), c * (1.0 / 12.92), lessThan(c, vec3(0.04045)));
}
void vertex() {
	vec3 tint = CUSTOM1.g > 0.75 ? lawn_tint : CUSTOM1.g > 0.25 ? leaf_tint : vec3(1.0);
	paint = to_linear(COLOR.rgb * (1.0 - CUSTOM0.a * wet) * tint);
	through = to_linear(COLOR.rgb * 0.45);
	surface = vec3(CUSTOM0.r, CUSTOM0.g, CUSTOM0.b);
	surface.r = mix(surface.r, min(surface.r, CUSTOM1.r), wet);
}
void fragment() {
	ALBEDO = paint;
	ROUGHNESS = surface.r;
	METALLIC = surface.g;
	SPECULAR = surface.b;
	{LEAF}
}
";

    static readonly Dictionary<(bool, bool), Shader> Shaders = new();
    readonly Dictionary<Sort, ShaderMaterial> _made = new();
    float _wet;
    Color _leaf = Colors.White, _lawn = Colors.White;

    /// <summary>The snow-holding variants, with how much they hold (for <see cref="SeasonLook"/>).</summary>
    public IEnumerable<(Material Material, float Hold)> Catchers()
    {
        foreach (var (sort, mat) in _made) if (sort.SnowHold > 0) yield return (mat, sort.SnowHold);
    }

    public ShaderMaterial Of(Sort sort)
    {
        if (_made.TryGetValue(sort, out var mat)) return mat;
        if (!Shaders.TryGetValue((sort.TwoSided, sort.Leaf), out var shader))
        {
            shader = new Shader { Code = Code.Replace("{CULL}", sort.TwoSided ? "cull_disabled" : "cull_back").Replace("{LEAF}", sort.Leaf ? "BACKLIGHT = through;" : "") };
            Shaders[(sort.TwoSided, sort.Leaf)] = shader;
        }
        mat = new ShaderMaterial { Shader = shader, ResourceName = $"LanePaint{(sort.Leaf ? ".leaf" : "")}{(sort.TwoSided ? ".thin" : "")}{(sort.SnowHold > 0 ? $".snow{sort.SnowHold:0.0}" : "")}" };
        _made[sort] = mat;
        Set(mat);
        return mat;
    }

    void Set(ShaderMaterial mat)
    {
        mat.SetShaderParameter("wet", _wet);
        mat.SetShaderParameter("leaf_tint", new Vector3(_leaf.R, _leaf.G, _leaf.B));
        mat.SetShaderParameter("lawn_tint", new Vector3(_lawn.R, _lawn.G, _lawn.B));
    }

    /// <summary>The street's wet and the season's tints, as <see cref="LaneMaterials"/> puts them on its own materials.</summary>
    public void Recolor(float wet, Color leaf, Color lawn)
    {
        (_wet, _leaf, _lawn) = (wet, leaf, lawn);
        foreach (var mat in _made.Values) Set(mat);
    }

    /// <summary>
    /// Whether the shader draws this material as it is: plain, opaque, with none of the features it does not have.
    /// (Leaves have the backlight <see cref="LaneMaterials"/> gives them, which it does draw.)
    /// </summary>
    public static bool Plain(StandardMaterial3D m, LaneMaterials.Surface kind)
    {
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

    /// <summary>A material as the bytes its vertices carry: CUSTOM0 (roughness, metal, specular, wet darkening) and CUSTOM1 (wet roughness, tint).</summary>
    public static (Color Colour, byte[] Custom0, byte[] Custom1) Encode(LaneMaterials.Look look) => (
        look.Albedo,
        new[] { Byte(look.Roughness), Byte(look.Metallic), Byte(look.Specular), Byte(look.Darken) },
        new[] { Byte(look.WetRoughness), look.Kind == LaneMaterials.Surface.Lawn ? (byte)255 : look.Kind == LaneMaterials.Surface.Foliage ? (byte)128 : (byte)0, (byte)0, (byte)0 });
}
