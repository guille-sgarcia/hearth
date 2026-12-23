namespace Hearth.People.Surfaces;

/// <summary>
/// Skin. Its colour is the painted vertex colour under the face's painting (<see cref="FacePaint"/>), varied the way
/// blood and pigment vary it; its relief is pores and fine creases (<see cref="SurfaceMaps.Skin"/>), the lips' upright
/// folds, and the lines age draws. Light goes a little way in and comes out beside where it went in, red furthest:
/// each colour of light wraps the form by its own reach and sees relief blurred by its own amount. Over it lie two
/// glosses, a broad one from the skin and a tight one from the oil on it, both at the strength skin really has.
/// (No screen-space scattering: that asks the renderer for a pass and buffers of its own over the whole picture.)
/// </summary>
static class SkinShader
{
    public const string Code = @"shader_type spatial;
render_mode skip_vertex_transform;
uniform float roughness_base = 0.52;
uniform float specular_amount = 0.35;
uniform float freckles = 0.0;
// How much of the face's and body's roughness differences show (less on deep skin).
uniform float regions = 1.0;
// How much of the lights' highlight shows (a little less on deep skin).
uniform float sheen = 1.0;
// 0 a young adult's skin, 1 an old person's.
uniform float age = 0.0;
// The skin's palette (LookPalette): the paint is COLOR.rgb + CUSTOM1 · (skin, socket, lip); CUSTOM1.w is how thin it is (ears).
uniform vec3 pal_skin = vec3(0.6, 0.4, 0.3);
uniform vec3 pal_socket = vec3(0.2, 0.1, 0.06);
uniform vec3 pal_lip = vec3(0.5, 0.15, 0.15);
// The face's painting: its tone (a multiplier, halved; A how oily), hair and lines about the eyes, and makeup laid over.
uniform bool face_on = false;
uniform bool face_has_over = false;
uniform vec3 face_rect = vec3(-0.1, 1.7, 0.2);
uniform vec4 fine_rect = vec4(-0.06, 1.6, 0.12, 0.045);
uniform vec4 face_marks = vec4(0.032, 1.6, 1.56, 1.53);
uniform vec3 brow_color = vec3(0.05, 0.03, 0.02);
uniform vec3 line_color = vec3(0.03, 0.015, 0.01);
uniform sampler2D face_base : filter_linear_mipmap, repeat_disable;
uniform sampler2D face_fine : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D face_over : filter_linear_mipmap, repeat_disable;
uniform sampler2D skin_map : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black;
uniform sampler2D strand_map : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform sampler2D line_map : filter_linear_mipmap, repeat_disable, hint_default_black;
varying vec3 rest;
varying float face_w;
varying vec4 ink;
varying vec3 broad_n;
varying float thin;
varying float furry;
" + ShaderParts.Noise + ShaderParts.Relief + ShaderParts.Gloss + @"
void vertex() {
	rest = CUSTOM0.xyz;
	face_w = CUSTOM0.w;
	ink = CUSTOM1;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
float hearth_line(vec2 at) {
	float up = at.y > face_marks.y ? 0.40 - (at.y - face_marks.y) / face_marks.x * 0.17
		: at.y > face_marks.z ? mix(0.40, 0.60, (face_marks.y - at.y) / max(face_marks.y - face_marks.z, 0.001))
		: 0.60 + 0.12 * (face_marks.z - at.y) / max(face_marks.z - face_marks.w, 0.001);
	return textureLod(line_map, vec2(0.5 + at.x / face_marks.x * 0.17, up), 0.0).r;
}
void fragment() {
	vec3 px = dFdx(VERTEX), py = dFdy(VERTEX), rx = dFdx(rest), ry = dFdy(rest);
	vec3 side = hearth_sides(rx, ry);
	vec3 c = COLOR.rgb + ink.x * pal_skin + ink.y * pal_socket + ink.z * pal_lip;
	float lip = ink.z, w = smoothstep(0.0, 0.3, face_w), deep = 1.0 - smoothstep(0.03, 0.3, dot(pal_skin, vec3(0.33)));

	// ---- pores and creases, wrapped on from three sides
	const float tile = 25.0;
	vec4 sx = texture(skin_map, rest.zy * tile), sy = texture(skin_map, rest.xz * tile), sz = texture(skin_map, rest.xy * tile);
	vec4 pores = sx * side.x + sy * side.y + sz * side.z;
	vec3 slope = vec3(0.0, sx.g - 0.5, sx.r - 0.5) * side.x + vec3(sy.r - 0.5, 0.0, sy.g - 0.5) * side.y + vec3(sz.rg - 0.5, 0.0) * side.z;
	slope *= 2.0;
	// Blood and pigment, in patches from the size of a hand down to a freckle: what holds more blood is redder, not only darker.
	float broad = hearth_noise(rest * 23.0) * 0.6 + hearth_noise(rest * 61.0) * 0.4;
	float patch_ = (broad - 0.5) * 0.7 + (pores.a - 0.5) * 0.9;
	c *= vec3(1.0) + patch_ * mix(vec3(0.07, 0.21, 0.22), vec3(0.20, 0.24, 0.26), deep) * (1.0 - lip);
	c *= mix(1.0, pores.b, 0.3);

	float region = 0.05 * (1.0 - w), oil = 0.0, hair = 0.0, pore_deep = mix(0.8, 1.5, w);
	if (face_on && face_w > 0.001) {
		vec2 uv = vec2((rest.x - face_rect.x) / face_rect.z, (face_rect.y - rest.y) / face_rect.z);
		vec4 tone = texture(face_base, uv);
		c *= mix(vec3(1.0), vec3(1.0) + (tone.rgb * 2.0 - vec3(1.0)) * 1.2, w);
		oil = (tone.a * 2.0 - 1.0) * w;
		region = oil * -0.13;
		pore_deep += oil * 0.5;
		vec2 fuv = vec2((rest.x - fine_rect.x) / fine_rect.z, (fine_rect.y - rest.y) / fine_rect.w);
		vec2 in_ = step(vec2(0.0), fuv) * step(fuv, vec2(1.0));
		vec2 fine = texture(face_fine, fuv).rg * in_.x * in_.y * w;
		if (face_has_over) {
			vec4 o = texture(face_over, fuv);
			c = mix(c, o.rgb, clamp(o.a * 1.15, 0.0, 1.0) * w * in_.x * in_.y);
		}
		c = mix(c, line_color, fine.g);
		c = mix(c, mix(brow_color, vec3(0.30, 0.29, 0.28), 0.55 * smoothstep(0.3, 1.0, age) * smoothstep(0.35, 0.65, pores.a)) * (0.75 + 0.5 * pores.a), fine.r);
		hair = max(fine.r, fine.g);
	}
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
		c = mix(c, c * fleck, spot * on * COLOR.a * mix(0.45, 0.75, fair) * (1.0 - lip));
	}

	// ---- the lips: soft upright folds, moister than the skin about them
	if (lip > 0.02) {
		vec2 at = vec2(rest.x * 9.0 + 0.02 * sin(rest.y * 700.0), rest.y * 7.0);
		float fold = texture(strand_map, at).r, next = texture(strand_map, at + vec2(0.003, 0.0)).r;
		slope = mix(slope * 0.5, vec3((next - fold) * 0.55, 0.0, 0.0), lip);
		c *= mix(1.0, 0.86 + 0.2 * fold, lip);
		c *= 1.0 + (broad - 0.5) * 0.18 * lip;
	}

	// ---- age: lines, thinner and less even skin, brown spots
	if (age > 0.0) {
		if (face_w > 0.001) {
			float e = 0.0006, h = hearth_line(rest.xy);
			vec2 climb = vec2(hearth_line(rest.xy + vec2(e, 0.0)) - h, hearth_line(rest.xy + vec2(0.0, e)) - h) / e;
			slope.xy += climb * 0.0013 * age * w * (1.0 - lip);
			c *= mix(vec3(1.0), vec3(0.72, 0.60, 0.56), clamp((0.6 - h) * 2.4, 0.0, 1.0) * age * w * (1.0 - lip) * 0.4);
		}
		// Here and there a spot, a few millimetres across, soft at its edge.
		vec3 cell = rest * 115.0, id = floor(cell), at = fract(cell) - 0.5;
		vec3 off = (vec3(hearth_hash(id + 5.0), hearth_hash(id + 17.0), hearth_hash(id + 31.0)) - 0.5) * 0.5;
		float big = 0.10 + 0.14 * hearth_hash(id + 3.0), spot = 1.0 - smoothstep(big * 0.4, big, length(at - off) + (pores.a - 0.5) * 0.12);
		c *= mix(vec3(1.0), vec3(0.76, 0.64, 0.54), spot * step(0.72, hearth_hash(id)) * age * 0.55 * (1.0 - lip));
		float grey = dot(c, vec3(0.3, 0.6, 0.1));
		c = mix(c, vec3(grey) * vec3(1.05, 0.98, 0.93), 0.16 * age);
		pore_deep *= 1.0 + 0.8 * age;
	}

	ALBEDO = c;
	broad_n = NORMAL;
	NORMAL = hearth_bend(NORMAL, slope * pore_deep * (1.0 - hair * 0.7), px, py, rx, ry);
	thin = ink.w;
	furry = hair;
	ROUGHNESS = clamp(mix(roughness_base - 0.06 + region * regions + (1.0 - pores.b) * 0.1 + 0.06 * age, 0.41, lip * 0.8) + hair * 0.12, 0.2, 1.0);
	SPECULAR = specular_amount * mix(1.0, 0.75, hair);
	AO = mix(1.0, pores.b, 0.3);
	AO_LIGHT_AFFECT = 0.2;
}
void light() {
	float ndl = dot(NORMAL, LIGHT), bdl = dot(broad_n, LIGHT), ndv = max(dot(NORMAL, VIEW), 0.001);
	float bright = smoothstep(0.02, 0.35, dot(ALBEDO, vec3(0.33)));
	// How far round the form each colour reaches; and how much of the pores' relief it blurs away.
	vec3 reach = mix(vec3(0.24, 0.12, 0.08), vec3(0.40, 0.17, 0.11), bright);
	vec3 facing = mix(vec3(ndl), vec3(bdl), vec3(0.8, 0.45, 0.3));
	vec3 lit = pow(clamp((facing + reach) / (1.0 + reach), 0.0, 1.0), vec3(1.0) + reach);
	// A shadow's edge is soft the same way: red reaches a little into it.
	vec3 through = LIGHT_IS_DIRECTIONAL ? pow(vec3(ATTENUATION), vec3(0.72, 1.0, 1.12)) : vec3(ATTENUATION);
	DIFFUSE_LIGHT += lit * through * LIGHT_COLOR / PI;
	// Light from behind glows through an ear.
	float behind = pow(clamp(dot(VIEW, -normalize(LIGHT + broad_n * 0.35)), 0.0, 1.0), 2.5) + 0.35 * clamp(-bdl, 0.0, 1.0);
	DIFFUSE_LIGHT += thin * behind * vec3(0.85, 0.20, 0.09) * mix(0.35, 1.0, bright) * LIGHT_COLOR * (LIGHT_IS_DIRECTIONAL ? 1.0 : ATTENUATION) / PI;
	// The down on the skin catches light at a glancing look.
	float down = (1.0 - furry) * pow(1.0 - ndv, 4.0) * clamp((bdl + 0.3) / 1.3, 0.0, 1.0) * 0.18;
	DIFFUSE_LIGHT += down * ATTENUATION * LIGHT_COLOR / PI;
	if (ndl > 0.0) {
		vec3 h = normalize(LIGHT + VIEW);
		float ndh = max(dot(NORMAL, h), 0.0), vdh = max(dot(VIEW, h), 0.0);
		float gloss = hearth_gloss(ndh, ndv, ndl, ROUGHNESS) * 0.66 + hearth_gloss(ndh, ndv, ndl, ROUGHNESS * 0.6) * 0.16;
		SPECULAR_LIGHT += hearth_glance(0.028, vdh) * (1.0 - 0.75 * furry) * gloss * ndl * ATTENUATION * LIGHT_COLOR * SPECULAR_AMOUNT * mix(0.65, 1.0, sheen);
	}
}
";
}
