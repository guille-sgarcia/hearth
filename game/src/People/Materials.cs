using System;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The skin, cloth and hair surfaces (materials.ts). The skin is a ShaderMaterial: the painted
/// vertex colour, a faint mottle and pores drawn from the rest position, freckles over the nose and
/// cheeks, subsurface scattering, a warm wrap of light round the turn of a form, and a warm, low
/// specular. Cloth gets a weave from its rest position; hair a strand grain along its length.
/// </summary>
public static class Materials
{
    const string Noise = @"
float hearth_hash(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float hearth_noise(vec3 x) {
	vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hearth_hash(i + vec3(0, 0, 0)), hearth_hash(i + vec3(1, 0, 0)), f.x),
	               mix(hearth_hash(i + vec3(0, 1, 0)), hearth_hash(i + vec3(1, 1, 0)), f.x), f.y),
	           mix(mix(hearth_hash(i + vec3(0, 0, 1)), hearth_hash(i + vec3(1, 0, 1)), f.x),
	               mix(hearth_hash(i + vec3(0, 1, 1)), hearth_hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
";

    static Shader? _skin;
    static Shader SkinShader => _skin ??= new Shader
    {
        Code = @"shader_type spatial;
render_mode skip_vertex_transform;
uniform float roughness_base = 0.62;
uniform float specular_amount = 0.35;
uniform float freckles = 0.0;
// How much of the face's and body's roughness differences show (less on deep skin).
uniform float regions = 1.0;
// How much of the lights' highlight shows (less on deep skin, which it would whiten).
uniform float sheen = 1.0;
// The skin's palette (LookPalette): the paint is COLOR.rgb + CUSTOM1 · (skin, socket, lip).
uniform vec3 pal_skin = vec3(0.6, 0.4, 0.3);
uniform vec3 pal_socket = vec3(0.2, 0.1, 0.06);
uniform vec3 pal_lip = vec3(0.5, 0.15, 0.15);
uniform float sss = 0.35;
uniform vec3 wrap_tint = vec3(0.55, 0.26, 0.16);
// The face's painting (FacePaint): a multiplier (halved) and makeup laid over, through the head's front.
uniform bool face_on = false;
uniform bool face_has_over = false;
uniform vec3 face_rect = vec3(-0.1, 1.7, 0.2);
uniform sampler2D face_base : filter_linear_mipmap, repeat_disable;
uniform sampler2D face_over : filter_linear_mipmap, repeat_disable;
varying vec3 rest;
varying float face_w;
varying vec3 ink;
" + Noise + SkinRelief.Uniforms + @"
void vertex() {
	rest = CUSTOM0.xyz;
	face_w = CUSTOM0.w;
	ink = CUSTOM1.xyz;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	vec3 c = COLOR.rgb + ink.x * pal_skin + ink.y * pal_socket + ink.z * pal_lip;
	// Body skin is a little rougher than the face.
	float region = 0.04 * (1.0 - smoothstep(0.0, 0.3, face_w));
	if (face_on && face_w > 0.001) {
		vec2 uv = vec2((rest.x - face_rect.x) / face_rect.z, (face_rect.y - rest.y) / face_rect.z);
		float w = smoothstep(0.0, 0.3, face_w);
		// (The painted layers a touch stronger than painted: at play distance they read faint.)
		c *= mix(vec3(1.0), vec3(1.0) + (texture(face_base, uv).rgb * 2.0 - vec3(1.0)) * 1.2, w);
		if (face_has_over) {
			vec4 o = texture(face_over, uv);
			c = mix(c, o.rgb, clamp(o.a * 1.3, 0.0, 1.0) * w);
		}
		// The T of the forehead and the nose is a little oilier; the cheeks a little drier.
		float mid = 1.0 - smoothstep(0.08, 0.16, abs(uv.x - 0.5));
		float tz = mid * smoothstep(0.08, 0.2, uv.y) * (1.0 - smoothstep(0.6, 0.72, uv.y));
		region = (tz * -0.07 + (1.0 - mid) * 0.03) * w;
	}
	float mottle = hearth_noise(rest * 420.0) * 0.6 + hearth_noise(rest * 1300.0) * 0.4;
	float pores = hearth_noise(rest * 3800.0);
	c *= 1.0 + (mottle - 0.5) * 0.05 + (pores - 0.5) * 0.015;
	if (freckles > 0.0) {
		vec3 cell = rest * 470.0;
		vec3 id = floor(cell);
		vec3 at = fract(cell) - 0.5;
		float pick = hearth_hash(id);
		vec3 jitter = vec3(hearth_hash(id + 7.0), hearth_hash(id + 13.0), hearth_hash(id + 29.0)) - 0.5;
		float spot = 1.0 - smoothstep(0.1 + pick * 0.14, 0.22 + pick * 0.14, length(at - jitter * 0.5));
		float on = step(1.0 - freckles * 0.75, hearth_hash(id + 3.0));
		float fair = smoothstep(0.08, 0.35, dot(c, vec3(0.33)));
		vec3 fleck = mix(vec3(0.72, 0.64, 0.6), vec3(0.62, 0.42, 0.3), fair);
		c = mix(c, c * fleck, spot * on * COLOR.a * mix(0.45, 0.75, fair));
	}
" + SkinRelief.Fragment + @"	ALBEDO = c;
	ROUGHNESS = roughness_base + region * regions + (pores - 0.5) * 0.08;
	SPECULAR = specular_amount;
	SSS_STRENGTH = sss;
	BACKLIGHT = vec3(0.12, 0.03, 0.02);
}
void light() {
	float ndl = dot(NORMAL, LIGHT);
	float lambert = max(ndl, 0.0);
	float wrapped = max(0.0, (ndl + 0.55) / 1.55);
	// Light bleeding round the turn of a form, reddened by the skin it passes through (deep skin gets a deep warm, not an orange glow).
	vec3 tint = mix(wrap_tint, clamp(ALBEDO * vec3(2.2, 1.0, 0.7), 0.0, 1.0), 0.5);
	vec3 wrap = tint * max(0.0, wrapped * wrapped - lambert * 0.82);
	DIFFUSE_LIGHT += (lambert + wrap) * ATTENUATION * LIGHT_COLOR / PI;
	vec3 h = normalize(LIGHT + VIEW);
	float r = max(ROUGHNESS, 0.05);
	float a = r * r;
	float ndh = max(dot(NORMAL, h), 0.0);
	float d = a * a / (PI * pow(ndh * ndh * (a * a - 1.0) + 1.0, 2.0));
	SPECULAR_LIGHT += vec3(1.0, 0.85, 0.77) * d * lambert * ATTENUATION * LIGHT_COLOR * specular_amount * sheen * 0.25;
}
",
    };

    public static Material Skin(Appearance look, FacePainting? face)
    {
        var m = (ShaderMaterial)Skin(look);
        if (face is not null) SetFace(m, face);
        return m;
    }

    /// <summary>Lay a face painting on a skin material (a new one replaces the last).</summary>
    public static void SetFace(ShaderMaterial sm, FacePainting face)
    {
        sm.SetShaderParameter("face_on", true);
        sm.SetShaderParameter("face_rect", new Vector3(face.Left, face.Top, face.Span));
        sm.SetShaderParameter("face_base", ImageTexture.CreateFromImage(face.Base));
        sm.SetShaderParameter("face_has_over", face.Over is not null);
        if (face.Over is { } o) sm.SetShaderParameter("face_over", ImageTexture.CreateFromImage(o));
    }

    public static Material Skin(Appearance look)
    {
        var m = new ShaderMaterial { Shader = SkinShader };
        SetSkin(m, SkinParams(look));
        SkinRelief.Lay(m, look);
        return m;
    }

    public static SkinParams SkinParams(Appearance look) => LookPalette.Skin(look.Skin, look.LipColor, look.LipTint, look.Feminine, look.Freckles);

    static Vector3 V(Rgb c) => new(c.R, c.G, c.B);

    /// <summary>The skin's palette and finish: all a new skin tone, lip colour, lip tint or freckles needs.</summary>
    public static void SetSkin(ShaderMaterial m, SkinParams p)
    {
        m.SetShaderParameter("pal_skin", V(p.Skin));
        m.SetShaderParameter("pal_socket", V(p.Socket));
        m.SetShaderParameter("pal_lip", V(p.Lip));
        m.SetShaderParameter("roughness_base", p.Roughness);
        m.SetShaderParameter("specular_amount", p.Specular);
        m.SetShaderParameter("freckles", p.Freckles);
        m.SetShaderParameter("regions", p.Regions);
        m.SetShaderParameter("sheen", p.Sheen);
    }

    /// <summary>The cloth's palette: top, bottom, accent (<see cref="LookPalette.Cloth(string, string, string)"/>).</summary>
    public static void SetCloth(ShaderMaterial m, Rgb[] palette)
    {
        m.SetShaderParameter("pal_top", V(palette[LookPalette.TOP]));
        m.SetShaderParameter("pal_bottom", V(palette[LookPalette.BOTTOM]));
        m.SetShaderParameter("pal_accent", V(palette[LookPalette.ACCENT]));
        if (m.GetMeta("band_slot", -1).AsInt32() is int slot and >= 0) m.SetShaderParameter("band_color", V(palette[slot]));
    }

    public static void SetHair(ShaderMaterial m, Rgb hair) => m.SetShaderParameter("hair_color", V(hair));

    public static Material Lashes() => new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Roughness = 0.8f, RenderPriority = 3,
    };

    static Shader? _cloth, _clothTwo;
    static Shader ClothShader => _cloth ??= new Shader { Code = ClothCode("skip_vertex_transform") };
    static Shader ClothTwoSided => _clothTwo ??= new Shader { Code = ClothCode("skip_vertex_transform, cull_disabled") };
    // (A belt or a sash is drawn here between two rest heights, crisp at its edges, clear of a
    // buckle at the front: vertex colour on the cloth's cells stepped along it.)
    static string ClothCode(string mode) => @"shader_type spatial;
render_mode " + mode + @";
uniform float roughness_base = 0.82;
uniform float band_lo = 0.0;
uniform float band_hi = 0.0;
uniform float band_skip = 0.0;
uniform vec3 band_color = vec3(0.0);
uniform float band_roughness = 0.5;
uniform float weave_scale = 900.0;
uniform float weave_amount = 0.06;
uniform float sheen = 0.2;
// The cloth's palette (LookPalette): the paint is COLOR.rgb + CUSTOM1 · (top, bottom, accent).
uniform vec3 pal_top = vec3(0.8);
uniform vec3 pal_bottom = vec3(0.3);
uniform vec3 pal_accent = vec3(0.8);
varying vec3 rest;
varying vec3 ink;
" + Noise + @"
void vertex() {
	rest = CUSTOM0.xyz;
	ink = CUSTOM1.xyz;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	float wx = sin(rest.x * weave_scale + rest.z * weave_scale * 0.7) * 0.5 + 0.5;
	float wy = sin(rest.y * weave_scale) * 0.5 + 0.5;
	float grain = hearth_noise(rest * 300.0);
	float weave = mix(wx, wy, step(0.5, fract(rest.y * weave_scale / 6.2832 * 0.5)));
	vec3 paint = COLOR.rgb + ink.x * pal_top + ink.y * pal_bottom + ink.z * pal_accent;
	ALBEDO = paint * (1.0 + (weave - 0.5) * weave_amount + (grain - 0.5) * 0.05);
	ROUGHNESS = roughness_base;
	RIM = sheen;
	if (band_hi > band_lo && rest.y > band_lo && rest.y < band_hi && !(rest.z > 0.0 && abs(rest.x) < band_skip)) {
		float edge = min(rest.y - band_lo, band_hi - rest.y);
		ALBEDO = band_color * (0.82 + 0.18 * smoothstep(0.0, 0.0025, edge)) * (1.0 + (grain - 0.5) * 0.08);
		ROUGHNESS = band_roughness;
		RIM = 0.05;
	}
	SPECULAR = 0.3;
	RIM_TINT = 0.6;
}
";

    /// <summary>A band drawn round the cloth: between two rest heights, clear of <c>Skip</c> either side of the front. <c>Slot</c> ≥ 0 takes its colour from the cloth palette.</summary>
    public readonly record struct Band(float Lo, float Hi, Color Color, float Skip = 0, float Roughness = 0.5f, int Slot = -1);

    public static Material Cloth(float roughness, string weave = "plain", bool twoSided = false, Band? band = null, Rgb[]? palette = null)
    {
        var m = new ShaderMaterial { Shader = twoSided ? ClothTwoSided : ClothShader };
        if (band is { } b)
        {
            if (b.Slot >= 0) m.SetMeta("band_slot", b.Slot);
            m.SetShaderParameter("band_lo", b.Lo);
            m.SetShaderParameter("band_hi", b.Hi);
            m.SetShaderParameter("band_skip", b.Skip);
            m.SetShaderParameter("band_color", new Vector3(b.Color.R, b.Color.G, b.Color.B));
            m.SetShaderParameter("band_roughness", b.Roughness);
        }
        m.SetShaderParameter("roughness_base", roughness);
        m.SetShaderParameter("weave_scale", weave == "denim" ? 1400f : weave == "knit" ? 700f : 1800f);
        m.SetShaderParameter("weave_amount", weave == "denim" ? 0.12f : weave == "knit" ? 0.1f : 0.04f);
        m.SetShaderParameter("sheen", weave == "knit" ? 0.35f : 0.15f);
        if (palette is not null) SetCloth(m, palette);
        return m;
    }

    static Shader? _shoe;
    // A shoe's parts are one mesh: each part's number rides in UV.x and picks its colour and finish
    // here, so the line between a sole and an upper is exact, not stepped across a vertex.
    static Shader ShoeShader => _shoe ??= new Shader
    {
        Code = @"shader_type spatial;
render_mode skip_vertex_transform, cull_disabled;
uniform vec3 part_color[16];
uniform float part_rough[16];
varying vec3 rest;
" + Noise + @"
void vertex() {
	rest = CUSTOM0.xyz;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	int id = clamp(int(UV.x + 0.5), 0, 15);
	float grain = hearth_noise(rest * 900.0);
	ALBEDO = part_color[id] * (0.97 + 0.06 * grain);
	ROUGHNESS = part_rough[id];
	SPECULAR = 0.4;
}
",
    };

    public static Material Shoe(Color[] colors, float[] roughness)
    {
        var m = new ShaderMaterial { Shader = ShoeShader };
        var r = new float[16];
        for (int i = 0; i < 16; i++) r[i] = roughness[Math.Min(i, roughness.Length - 1)];
        SetShoe(m, colors);
        m.SetShaderParameter("part_rough", r);
        return m;
    }

    /// <summary>The shoe parts' colours (a recolour sets them again).</summary>
    public static void SetShoe(ShaderMaterial m, Color[] colors)
    {
        var c = new Vector3[16];
        for (int i = 0; i < 16; i++)
        {
            var k = colors[Math.Min(i, colors.Length - 1)];
            c[i] = new Vector3(k.R, k.G, k.B);
        }
        m.SetShaderParameter("part_color", c);
    }

    static Shader? _hair, _locks;
    static Shader HairShader => _hair ??= new Shader { Code = HairCode(false) };
    static Shader LocksShader => _locks ??= new Shader { Code = HairCode(true) };

    /// <summary>
    /// Hair: a strand grain along the hair; light wrapped through it (hair is never black on its shadow
    /// side); two highlights along the strands, Kajiya-Kay style: a white one shifted toward the tip
    /// and a coloured one toward the root; normals that face away bent back toward the eye. Locks end in
    /// strand tips: the very end of a lock is cut strand by strand, not square.
    /// </summary>
    static string HairCode(bool locks) => @"shader_type spatial;
render_mode skip_vertex_transform, cull_disabled;
uniform float roughness_base = 0.72;
uniform float shine = 0.4;
// The hair's colour: COLOR carries half the strand's shade of it, so a new colour is this parameter alone.
uniform vec3 hair_color = vec3(0.1, 0.06, 0.04);
varying vec3 rest;
varying vec3 strand_t;
varying float strand_n;
varying float gloss;
" + Noise + @"
void vertex() {
	rest = CUSTOM0.xyz;
	gloss = COLOR.a;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	TANGENT = normalize((MODELVIEW_MATRIX * vec4(TANGENT, 0.0)).xyz);
	strand_t = TANGENT;
}
void fragment() {
	// Strands run along the mesh's v; their grain is fine across it.
	float strand = hearth_noise(vec3(UV.x * 160.0, UV.y * 6.0, 0.0)) * 0.6 + hearth_noise(vec3(UV.x * 520.0, UV.y * 14.0, 3.0)) * 0.4;
	// (The highlight's jitter and grain vary strand to strand, across the hair, not along it: varied
	// along it too, the sharp highlight broke into blocks that read as dark jagged patches.)
	strand_n = hearth_noise(vec3(UV.x * 160.0, 0.5, 9.0)) * 0.6 + hearth_noise(vec3(UV.x * 520.0, 0.5, 11.0)) * 0.4;
" + (locks ? @"	// The tip: the lock is drawn to its point by its shape; only the last of it is cut strand by strand.
	// (Cut over a fifth of its length it read as a dithered, ragged edge from any distance.)
	float along = UV.y * 0.25;
	if (along > 0.95 + 0.07 * hearth_noise(vec3(UV.x * 30.0, 0.0, 7.0))) discard;
" : "") + @"	vec3 hair = COLOR.rgb * 2.0 * hair_color;
	ALBEDO = hair * (0.78 + 0.44 * strand);
	// A normal turned away from the eye on a visible face is bent back toward it.
	float away = dot(NORMAL, VIEW);
	if (away < 0.0) NORMAL = normalize(NORMAL + VIEW * (-away) * 1.3);
	ROUGHNESS = roughness_base;
	SPECULAR = 0.2;
	BACKLIGHT = hair * 0.3;
}
void light() {
	float ndl = dot(NORMAL, LIGHT);
	float wrapped = max(0.0, (ndl + 0.5) / 1.5);
	DIFFUSE_LIGHT += wrapped * ATTENUATION * LIGHT_COLOR / PI;
	vec3 t = normalize(strand_t);
	vec3 h = normalize(LIGHT + VIEW);
	float jitter = (strand_n - 0.5) * 0.18;
	vec3 t1 = normalize(t + NORMAL * (0.1 + jitter));
	vec3 t2 = normalize(t + NORMAL * (-0.12 + jitter));
	float d1 = dot(t1, h), d2 = dot(t2, h);
	float s1 = pow(sqrt(max(0.0, 1.0 - d1 * d1)), 90.0);
	float s2 = pow(sqrt(max(0.0, 1.0 - d2 * d2)), 30.0);
	float lit = smoothstep(-0.1, 0.35, ndl);
	// Broken up strand by strand, so the highlight reads as hair rather than as a sheen.
	float grain = 0.35 + 1.3 * strand_n * strand_n;
	SPECULAR_LIGHT += (vec3(1.0, 0.97, 0.92) * s1 * 0.16 + ALBEDO * s2 * 0.3) * grain * shine * gloss * lit * ATTENUATION * LIGHT_COLOR;
}
";

    public static Material Hair(Rgb color)
    {
        var m = new ShaderMaterial { Shader = HairShader };
        SetHair(m, color);
        return m;
    }

    /// <summary>The locks over the hair's volume: the hair's surface, with strand-cut tips.</summary>
    public static Material Locks(Rgb color)
    {
        var m = new ShaderMaterial { Shader = LocksShader };
        SetHair(m, color);
        return m;
    }
}
