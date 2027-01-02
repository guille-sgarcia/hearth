namespace Hearth.People.Surfaces;

/// <summary>
/// Skin. Its colour is the painted vertex colour under the face's painting (<see cref="FacePaint"/>), varied the way
/// blood and pigment vary it; its relief is pores and fine creases (<see cref="SurfaceMaps.Skin"/>), the lips' upright
/// folds, and the body's own fine form (<see cref="SkinRelief"/>). Light goes a little way in and comes out beside where it went in, red furthest:
/// each colour of light wraps the form by its own reach and sees relief blurred by its own amount. Over it lie two
/// glosses, a broad one from the skin and a tight one from the oil on it, both at the strength skin really has.
/// (No screen-space scattering: that asks the renderer for a pass and buffers of its own over the whole picture.)
/// </summary>
static class SkinShader
{
    // (Less of it than on cloth and hair, or it draws a white line down the side of a nose; and none in the dark of a mouth.)
    static string Edge => PlayLight.Edge.Replace("* edge_light * edge_light\n", "* edge_light * edge_light * 0.45 * smoothstep(0.02, 0.05, dot(ALBEDO, vec3(0.333)))\n");
    public static string Code => FaceForm.Calmed(Written);
    static string Written => @"shader_type spatial;
render_mode skip_vertex_transform;
uniform float roughness_base = 0.52;
uniform float specular_amount = 0.35;
uniform float freckles = 0.0;
// How much of the face's and body's roughness differences show (less on deep skin).
uniform float regions = 1.0;
// How much of the lights' highlight shows (a little less on deep skin).
uniform float sheen = 1.0;
// How far from life it is drawn (Style): 0 as skin is, 1 strongly.
uniform float drawn = 0.0;
// 0 a young adult's skin, 1 an old person's.
uniform float age = 0.0;
// How grey the brows have gone, with the hair.
uniform float grey = 0.0;
// The skin's palette (LookPalette): the paint is COLOR.rgb + CUSTOM1 · (skin, socket, lip); CUSTOM1.w is how thin it is (ears).
uniform vec3 pal_skin = vec3(0.6, 0.4, 0.3);
uniform vec3 pal_socket = vec3(0.2, 0.1, 0.06);
uniform vec3 pal_lip = vec3(0.5, 0.15, 0.15);
uniform float deep_skin = 0.0;
// The face's painting: its tone (a multiplier, halved; A how oily), hair and lines about the eyes, and makeup laid over.
uniform bool face_on = false;
uniform bool face_has_over = false;
uniform vec3 face_rect = vec3(-0.1, 1.7, 0.2);
uniform vec4 fine_rect = vec4(-0.06, 1.6, 0.12, 0.045);
uniform vec3 brow_color = vec3(0.05, 0.03, 0.02);
uniform vec3 line_color = vec3(0.03, 0.015, 0.01);
uniform sampler2D face_base : filter_linear_mipmap, repeat_disable;
uniform sampler2D face_fine : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D face_over : filter_linear_mipmap, repeat_disable;
uniform sampler2D skin_map : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black;
uniform sampler2D strand_map : filter_linear_mipmap, repeat_enable, hint_default_black;
varying vec3 rest;
varying float face_w;
varying vec4 ink;
varying vec3 broad_n;
varying float thin;
varying float furry;
varying float play_distance;
" + ShaderParts.Noise + ShaderParts.Relief + ShaderParts.Gloss + SkinRelief.Uniforms + Hairline.Shader + Beard.Shader + @"
// The hair's colour, for the roots that show through the scalp.
uniform vec3 scalp_color = vec3(0.1, 0.06, 0.04);
// Paint on the face for show, over a rectangle of its own.
uniform bool face_has_art = false;
uniform vec4 art_rect = vec4(-0.078, 1.6, 0.156, 0.068);
uniform vec3 art_color = vec3(0.9);
uniform sampler2D face_art : filter_linear_mipmap_anisotropic, repeat_disable;

void vertex() {
	rest = CUSTOM0.xyz;
	face_w = CUSTOM0.w;
	ink = CUSTOM1;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	vec3 along_x = dFdx(VERTEX), along_y = dFdy(VERTEX), rx = dFdx(rest), ry = dFdy(rest);
	vec3 side = hearth_sides(rx, ry);
	vec4 ink_ = ink;
" + FaceForm.Mouth.Replace("CUSTOM0_w", "face_w") + @"	vec3 c = COLOR.rgb + ink_.x * pal_skin + ink_.y * pal_socket + ink_.z * pal_lip;
	float lip = ink_.z, w = smoothstep(0.0, 0.3, face_w), depth = 1.0 - smoothstep(0.03, 0.3, dot(pal_skin, vec3(0.33)));

	// ---- pores and creases, wrapped on from three sides
	const float tile = 25.0;
	vec4 sx = texture(skin_map, rest.zy * tile), sy = texture(skin_map, rest.xz * tile), sz = texture(skin_map, rest.xy * tile);
	vec4 pores = sx * side.x + sy * side.y + sz * side.z;
	vec3 tilt = vec3(0.0, sx.g - 0.5, sx.r - 0.5) * side.x + vec3(sy.r - 0.5, 0.0, sy.g - 0.5) * side.y + vec3(sz.rg - 0.5, 0.0) * side.z;
	tilt *= 2.0;
	// Blood and pigment, in patches from the size of a hand down to a freckle: what holds more blood is redder, not only darker.
	float broad = hearth_noise(rest * 23.0) * 0.6 + hearth_noise(rest * 61.0) * 0.4;
	float patch_ = (broad - 0.5) * 0.7 + (pores.a - 0.5) * 0.9;
	c *= vec3(1.0) + patch_ * mix(vec3(0.07, 0.21, 0.22), vec3(0.20, 0.24, 0.26), depth) * (1.0 - lip) * (1.0 - 0.7 * drawn) * 0.1;

	float region = 0.05 * (1.0 - w), oil = 0.0, hair = 0.0, pore_deep = mix(0.8, 1.5, w);
" + PlayLight.Skin + FaceForm.Fragment + @"
	if (face_on && face_w > 0.001) {
		vec2 uv = vec2((rest.x - face_rect.x) / face_rect.z, (face_rect.y - rest.y) / face_rect.z);
		vec4 tone = texture(face_base, uv);
		// (The painted warmth of cheeks, nose and ears: by day it is a flush, by a blue night two red patches, so most of its colour is left out and its shade kept.)
		vec3 laid_ = tone.rgb * 2.0; laid_ = mix(vec3(dot(laid_, vec3(0.3, 0.6, 0.1))), laid_, 0.62);
		c *= mix(vec3(1.0), vec3(1.0) + (laid_ - vec3(1.0)) * 1.2, w);
		oil = (tone.a * 2.0 - 1.0) * w;
		region = oil * -0.13;
		pore_deep += oil * 0.5;
		vec2 fuv = vec2((rest.x - fine_rect.x) / fine_rect.z, (fine_rect.y - rest.y) / fine_rect.w);
		vec2 in_ = step(vec2(0.0), fuv) * step(fuv, vec2(1.0));
		vec2 fine = texture(face_fine, fuv).rg * in_.x * in_.y * w;
" + PlayLight.Brows + @"
		if (face_has_over) {
			vec4 o = texture(face_over, fuv);
			c = mix(c, o.rgb, clamp(o.a * 1.15, 0.0, 1.0) * w * in_.x * in_.y);
		}
		c = mix(c, line_color, fine.g);
		// (Grey brows: pale hairs over the same shade on the skin, not a pale patch.)
		float hairs = mix(1.0, smoothstep(0.45, 0.95, fine.r), smoothstep(0.0, 0.3, grey));
		c = mix(c, mix(c * 0.62, mix(brow_color, vec3(0.24, 0.235, 0.23), grey) * (0.75 + 0.5 * pores.a), hairs), fine.r);
		hair = max(fine.r, fine.g);
	}
	// Hair on the face: roots and short hairs, lying down the skin; under a grown beard they are the dark between its tufts.
	if (beard_c.w > 0.5 && w > 0.0 && rest.y < beard_c.x + 0.01 && lip < 0.6) {
		float grown = beard(rest) * w * (1.0 - smoothstep(0.1, 0.5, lip));
		if (grown > 0.0) {
			float prick = hearth_noise(rest * vec3(1300.0, 700.0, 1300.0)), tuft = hearth_noise(rest * vec3(420.0, 260.0, 420.0));
			bool long_ = beard_c.w > 1.5;
			// (A few days' growth has no edge: it thins out, patchily.)
			float here = long_ ? smoothstep(0.15, 0.75, grown + (tuft - 0.5) * 0.5 + (prick - 0.5) * 0.35)
				: smoothstep(0.25, 1.25, grown + (hearth_noise(rest * vec3(130.0, 90.0, 130.0)) - 0.5) * 0.9 + (tuft - 0.5) * 0.6);
			// (Each root a dot from near by; further off the shade they add up to.)
			float px_ = length(fwidth(rest)) * 1100.0, dot_ = mix(smoothstep(0.45, 0.75, prick), 0.25 + 0.5 * tuft, smoothstep(0.35, 1.2, px_));
			float cover = here * (long_ ? 0.72 + 0.2 * prick : 0.22 + 0.36 * dot_);
			vec3 bristle = mix(beard_color, vec3(0.32, 0.315, 0.305), grey);
			if (!long_) bristle = mix(bristle, c * vec3(0.42, 0.44, 0.48), 0.45);
			// (Under the skin a root shows cooler than it is.)
			c = mix(c, bristle * (long_ ? mix(0.6, 0.95, grey) : 0.7) + c * vec3(0.10, 0.12, 0.15), cover);
			hair = max(hair, here * (long_ ? 0.8 : 0.4));
		}
	}
	if (face_has_art && w > 0.0) {
		vec2 auv = vec2((rest.x - art_rect.x) / art_rect.z, (art_rect.y - rest.y) / art_rect.w);
		vec2 on = step(vec2(0.0), auv) * step(auv, vec2(1.0));
		// (Greasepaint: thin over the skin's high points, thick in its pores.)
		float laid = texture(face_art, auv).r * on.x * on.y * w * (1.0 - lip);
		c = mix(c, art_color * (0.94 + 0.08 * pores.b), clamp(laid * (1.08 - 0.25 * pores.b + 0.12 * broad), 0.0, 1.0));
		pore_deep *= 1.0 - 0.5 * laid;
		region += 0.1 * laid;
	}
	// Roots under the scalp, denser away from the hairline; at the line itself they are a hair here and there.
	if (line_b.w > 0.0 && rest.y > line_a.x + line_b.z - 0.012) {
		float in_hair = hairline(rest);
		if (in_hair > -0.016) {
			vec3 unshaved = c;
			float stubble = hearth_noise(rest * vec3(1500.0, 900.0, 1500.0)), dense = smoothstep(-0.005, 0.011, in_hair + (stubble - 0.5) * 0.008);
			hair = max(hair, dense * 0.8 * line_b.w);
			c = mix(c, mix(scalp_color, vec3(0.36, 0.355, 0.345), grey) * (0.55 + 0.6 * stubble) + c * 0.12, dense * line_b.w * (0.55 + 0.45 * smoothstep(0.35, 0.7, stubble)));
			// (Well under a close crop the skin is the hair's colour: from far off, where both are cut coarse, a corner of it may come through.)
			c = mix(c, scalp_color, smoothstep(0.018, 0.03, in_hair) * step(0.85, line_b.w));
" + Hairline.Roots + @"
		}
	}
	if (freckles > 0.0) {
		// Where the sun has been: the nose and the cheeks most, the shoulders and the outsides of the forearms a little, nowhere else.
		float up = rest.y - line_a.x, side = abs(rest.x);
		float sun = smoothstep(-0.005, 0.02, up) * (0.35 + 0.65 * smoothstep(0.075, 0.02, abs(up - 0.075)) * smoothstep(0.075, 0.03, side));
		sun = max(sun, 0.40 * smoothstep(0.075, 0.12, side) * smoothstep(-0.20, -0.13, up) * smoothstep(-0.03, -0.07, up));
		sun = max(sun, 0.36 * smoothstep(0.34, 0.40, side) * smoothstep(0.66, 0.60, side));
		// (Some two millimetres apart, uneven in size and strength, in drifts; soft at the edge, and gone into the skin's tone where a pixel is wider than one.)
		float fade = 1.0 - smoothstep(0.25, 0.9, max(length(dFdx(rest)), length(dFdy(rest))) * 430.0);
		vec3 cell = rest * 430.0, id = floor(cell), at = fract(cell) - 0.5;
		float pick = hearth_hash(id);
		vec3 jitter = vec3(hearth_hash(id + 7.0), hearth_hash(id + 13.0), hearth_hash(id + 29.0)) - 0.5;
		float size = 0.12 + 0.20 * pick * pick, spot = 1.0 - smoothstep(size * 0.25, size + 0.10, length(at - jitter * 0.45));
		float drift = 0.45 + 1.1 * hearth_noise(rest * 75.0);
		float on = step(1.0 - freckles * 0.78 * sun * drift, hearth_hash(id + 3.0));
		float fair = smoothstep(0.08, 0.35, dot(c, vec3(0.33)));
		vec3 fleck = mix(vec3(0.80, 0.72, 0.68), vec3(0.78, 0.60, 0.47), fair);
		float much = mix(0.10 * freckles * sun * drift, spot * on * (0.45 + 0.45 * hearth_hash(id + 19.0)), fade);
		c = mix(c, c * fleck, much * COLOR.a * (1.0 - lip));
	}

	// ---- the lips: soft upright folds, moister than the skin about them (from afar finer than a pixel: only noise)
	float folded = lip * " + FaceForm.Near + @";
	if (folded > 0.02) {
		vec2 at = vec2(rest.x * 9.0 + 0.02 * sin(rest.y * 700.0), rest.y * 7.0);
		float fold = texture(strand_map, at).r, next = texture(strand_map, at + vec2(0.003, 0.0)).r;
		tilt = mix(tilt * 0.5, vec3((next - fold) * 0.55, 0.0, 0.0), folded);
		c *= mix(1.0, 0.86 + 0.2 * fold, folded);
		c *= 1.0 + (broad - 0.5) * 0.18 * folded;
	}

	// ---- age: less even skin, brown spots (its lines are SkinRelief's)
	if (age > 0.0) {
		// Here and there a spot, a few millimetres across, soft at its edge.
		vec3 cell = rest * 115.0, id = floor(cell), at = fract(cell) - 0.5;
		vec3 off = (vec3(hearth_hash(id + 5.0), hearth_hash(id + 17.0), hearth_hash(id + 31.0)) - 0.5) * 0.5;
		float big = 0.10 + 0.14 * hearth_hash(id + 3.0), spot = 1.0 - smoothstep(big * 0.4, big, length(at - off) + (pores.a - 0.5) * 0.12);
		c *= mix(vec3(1.0), vec3(0.76, 0.64, 0.54), spot * step(0.72, hearth_hash(id)) * age * 0.55 * (1.0 - lip));
		float dull = dot(c, vec3(0.3, 0.6, 0.1));
		c = mix(c, vec3(dull) * vec3(1.05, 0.98, 0.93), 0.16 * age);
		pore_deep *= 1.0 + 0.8 * age;
	}

	// ---- drawn skin: warmer and fuller in colour than skin is, and smoother
	if (drawn > 0.0) {
		float grey_ = dot(c, vec3(0.3, 0.6, 0.1));
		c = max(mix(vec3(grey_), c, 1.0 + 0.36 * drawn) * mix(vec3(1.0), vec3(1.05, 0.99, 0.93), drawn), vec3(0.0));
		pore_deep *= (1.0 - 0.75 * drawn) * 0.2;
	}

	// ---- folds, lines and the shape of what is under the skin (SkinRelief)
" + SkinRelief.Fragment + @"	ALBEDO = c;
	broad_n = NORMAL;
	NORMAL = hearth_bend(NORMAL, tilt * pore_deep * (1.0 - hair * 0.7), along_x, along_y, rx, ry);
	thin = ink.w;
	furry = hair;
	ROUGHNESS = clamp(mix(roughness_base - 0.06 + region * regions + (1.0 - pores.b) * 0.1 + 0.06 * age + 0.13, 0.50, lip * 0.8) + hair * 0.12, 0.2, 1.0);
	SPECULAR = specular_amount * mix(1.0, 0.75, hair) * 0.42;
	// (What faces the ground sees little of the sky: without this a face in the shade has no form at all.)
	AO = mix(1.0, pores.b, 0.3) * mix(0.42, 1.0, smoothstep(-1.0, 0.45, dot(NORMAL, (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)));
	AO_LIGHT_AFFECT = 0.2;
}
void light() {
	float ndl = dot(NORMAL, LIGHT), bdl = dot(broad_n, LIGHT), ndv = max(dot(NORMAL, VIEW), 0.001);
	float bright = smoothstep(0.02, 0.35, dot(ALBEDO, vec3(0.33)));
	// How far round the form each colour reaches; and how much of the pores' relief it blurs away.
	vec3 reach = mix(vec3(0.24, 0.12, 0.08), vec3(0.40, 0.17, 0.11), bright);
	reach += vec3(0.30, 0.20, 0.16) * drawn;
	vec3 facing = mix(vec3(ndl), vec3(bdl), vec3(0.8, 0.45, 0.3));
	vec3 lit = pow(clamp((facing + reach) / (1.0 + reach), 0.0, 1.0), vec3(1.0) + reach);
" + PlayLight.Key + Edge + @"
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
