namespace Hearth.People.Surfaces;

/// <summary>
/// Cloth: its weave in relief and in colour (<see cref="SurfaceMaps.Weaves"/>), a wearer's small rumples, and the way
/// fibres take light: softened by the fuzz standing off them, brightest where the eye skims the cloth, hardly any gloss.
/// Denim shows its white cross threads and fades unevenly. A belt or a sash is drawn between two rest heights, crisp at
/// its edges, clear of a buckle at the front: vertex colour on the cloth's cells stepped along it.
/// </summary>
static class ClothShader
{
    public static string Code(string mode) => FaceForm.Calmed(Written(mode));
    static string Written(string mode) => @"shader_type spatial;
render_mode " + mode + @";
uniform float roughness_base = 0.82;
uniform float band_lo = 0.0;
uniform float band_hi = 0.0;
uniform float band_skip = 0.0;
uniform vec3 band_color = vec3(0.0);
uniform float band_roughness = 0.5;
uniform int weave = 0;
uniform float tile = 60.0;
// How deep the weave stands, how much its threads shade the colour, how fuzzy it is, how rumpled.
uniform float relief = 1.0;
uniform float threads = 0.25;
uniform float fuzz = 0.4;
uniform float rumple = 0.08;
// How much of the white cross threads shows (denim).
uniform float cross_threads = 0.0;
// Seams (Seams.Sew): how much they show, the hem's lowest edge and its turn-up, the side seam's depth as a + b · height.
uniform float sewn = 0.0;
uniform float hem_at = 0.0;
uniform float hem_wide = 0.018;
uniform vec2 side_seam = vec2(0.0);
uniform sampler2DArray weave_map : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black;
// The cloth's palette (LookPalette): the paint is COLOR.rgb + CUSTOM1 · (top, bottom, accent).
uniform vec3 pal_top = vec3(0.8);
uniform vec3 pal_bottom = vec3(0.3);
uniform vec3 pal_accent = vec3(0.8);
varying vec3 rest;
varying vec3 ink;
varying float nap;
" + ShaderParts.Noise + ShaderParts.Relief + ShaderParts.Gloss + Fabric.Uniforms + @"
void vertex() {
	rest = CUSTOM0.xyz;
	ink = CUSTOM1.xyz;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	vec3 px = dFdx(VERTEX), py = dFdy(VERTEX), rx = dFdx(rest), ry = dFdy(rest);
	vec3 side = hearth_sides(rx, ry);
	vec3 paint = COLOR.rgb + ink.x * pal_top + ink.y * pal_bottom + ink.z * pal_accent;
	bool band = band_hi > band_lo && rest.y > band_lo && rest.y < band_hi && !(rest.z > 0.0 && abs(rest.x) < band_skip);
	bool leather = band && band_roughness < 0.6;
	float layer = leather ? 3.0 : float(weave), size = leather ? 50.0 : tile;
	// (A little softer than the sharpest the screen holds: threads two pixels wide beat against the pixels in rings.)
	const float soften = 0.8;
	// Once several threads share a pixel, their mean is the last mip.
	// Keep the larger printed shapes and folds at every distance.
	float detail = " + (PlayLook.On ? "1.0 - smoothstep(0.002, 0.0045, min(length(rx), length(ry)))" : "1.0") + @";
	vec4 thread = vec4(0.0);
	vec3 slope = vec3(0.0);
	float worn = 0.0;
	if (detail > 0.0) {
" + (PlayLook.On ? @"
		float freq = size * exp2(soften);
		vec4 sx = textureGrad(weave_map, vec3(rest.zy * size, layer), rx.zy * freq, ry.zy * freq);
		vec4 sy = textureGrad(weave_map, vec3(rest.xz * size, layer), rx.xz * freq, ry.xz * freq);
		vec4 sz = textureGrad(weave_map, vec3(rest.xy * size, layer), rx.xy * freq, ry.xy * freq);
" : @"
		vec4 sx = texture(weave_map, vec3(rest.zy * size, layer), soften), sy = texture(weave_map, vec3(rest.xz * size, layer), soften), sz = texture(weave_map, vec3(rest.xy * size, layer), soften);
") + @"
		thread = sx * side.x + sy * side.y + sz * side.z;
		slope = vec3(0.0, sx.g - 0.5, sx.r - 0.5) * side.x + vec3(sy.r - 0.5, 0.0, sy.g - 0.5) * side.y + vec3(sz.rg - 0.5, 0.0) * side.z;
		slope *= 2.0 * relief;
		vec4 soft = hearth_rise(rest * vec3(17.0, 26.0, 17.0)), crease = hearth_rise(rest * vec3(38.0, 74.0, 38.0) + 5.0);
		if (!band) slope += (soft.xyz * vec3(0.7, 1.0, 0.7) + crease.xyz * vec3(0.35, 0.7, 0.35)) * rumple;
		slope *= detail;
		worn = ((soft.w - 0.5) * 0.6 + (crease.w - 0.5) * 0.4) * detail;
	}
	if (detail < 1.0) thread = mix(textureLod(weave_map, vec3(0.0, 0.0, layer), 8.0), thread, detail);
	vec3 c = paint;
	float rough = roughness_base;
	nap = fuzz;
	if (band) {
		float edge = min(rest.y - band_lo, band_hi - rest.y);
		c = band_color * (0.82 + 0.18 * smoothstep(0.0, 0.0025, edge)) * (leather ? 0.78 + 0.34 * thread.b : 1.0);
		rough = band_roughness;
		nap = leather ? 0.0 : fuzz;
	} else {
		// (About its mean, so a cloth keeps the colour it was given at any distance.)
		c *= 1.0 + (thread.b - 0.72) * threads + worn * 0.14;
		vec3 pale = mix(paint, vec3(0.62, 0.66, 0.70), 0.55);
		c = mix(c, pale, clamp(thread.a + worn * 0.25, 0.0, 1.0) * cross_threads);
	}
	if (sewn > 0.0 && !band) {
		// How much of a millimetre's line a pixel can still show.
		float px_wide = length(rx) + length(ry), clear_ = sewn * (1.0 - smoothstep(0.0015, 0.005, px_wide));
		if (clear_ > 0.0) {
			float blur = max(px_wide * 0.5, 0.0003);
			// Two edges sewn together: a fine gully, the cloth drawn in toward it. Then the stitches: along the hem, and beside denim's seams.
			float d = rest.z - side_seam.x - side_seam.y * rest.y, on_side = smoothstep(0.25, 0.6, side.x);
			float gully = exp(-d * d / (0.0011 * 0.0011)) * on_side;
			slope.z += d / 0.0011 * gully * 0.5 * clear_;
			c *= 1.0 - 0.32 * gully * clear_;
			float up = rest.y - hem_at - hem_wide, turn = exp(-up * up / (0.0016 * 0.0016));
			slope.y += up / 0.0016 * turn * 0.35 * clear_;
			c *= 1.0 - 0.16 * turn * clear_;
			float along = rest.x + rest.z, every = 0.0032;
			float hem_stitch = (1.0 - smoothstep(0.0004, 0.0004 + blur, abs(up))) * smoothstep(0.25, 0.4, abs(fract(along / every) - 0.5) * 2.0);
			float side_stitch = (1.0 - smoothstep(0.0004, 0.0004 + blur, abs(abs(d) - 0.0042))) * step(0.0, -d) * smoothstep(0.25, 0.4, abs(fract(rest.y / every) - 0.5) * 2.0) * on_side;
			vec3 yarn = mix(c * 0.8, vec3(0.42, 0.22, 0.07), step(0.01, cross_threads) * 0.75);
			c = mix(c, yarn, max(hem_stitch, side_stitch * step(0.01, cross_threads)) * clear_ * 0.85);
		}
	}
" + Fabric.Pattern + @"
	ALBEDO = clamp(c, 0.0, 1.0);
	NORMAL = hearth_bend(NORMAL, slope, px, py, rx, ry);
	ROUGHNESS = rough;
	SPECULAR = leather ? 0.45 : 0.2;
	AO = mix(1.0, thread.b, 0.35 * relief) * mix(0.55, 1.0, smoothstep(-1.0, 0.45, dot(NORMAL, (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)));
	AO_LIGHT_AFFECT = 0.25;
}
void light() {
	float ndl = dot(NORMAL, LIGHT), ndv = clamp(dot(NORMAL, VIEW), 0.001, 1.0), lambert = max(ndl, 0.0);
" + PlayLight.Edge + @"
	float soft = 0.3 * nap, wrapped = clamp((ndl + soft) / (1.0 + soft), 0.0, 1.0);
	vec3 light = ATTENUATION * LIGHT_COLOR;
	DIFFUSE_LIGHT += mix(lambert, wrapped, step(0.01, nap)) * light / PI;
	vec3 h = normalize(LIGHT + VIEW);
	float ndh = clamp(dot(NORMAL, h), 0.0, 1.0);
	if (nap > 0.0) {
		// Fibres standing off the cloth (Charlie's distribution, Neubelt's visibility).
		float a = 0.42, sin2 = max(1.0 - ndh * ndh, 0.008);
		float d = (2.0 + 1.0 / a) * pow(sin2, 0.5 / a) / (2.0 * PI);
		float v = 1.0 / (4.0 * max(lambert + ndv - lambert * ndv, 0.05));
		SPECULAR_LIGHT += mix(vec3(0.05), sqrt(ALBEDO), 0.6) * d * v * lambert * light * nap * 0.45;
	}
	SPECULAR_LIGHT += hearth_glance(0.04, max(dot(VIEW, h), 0.0)) * hearth_gloss(ndh, ndv, lambert, ROUGHNESS) * lambert * light * SPECULAR_AMOUNT * mix(1.0, 0.4, nap);
}
";
}
