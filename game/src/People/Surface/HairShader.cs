namespace Hearth.People.Surfaces;

/// <summary>
/// Hair, strand by strand (<see cref="SurfaceMaps.Strands"/>), and lashes. A hair is a clear, tinted thread, so it
/// lights three ways: a pale glint off its outside, set a little toward the root; a wider, coloured one that has been
/// through it and back, set toward the tip; and a glow through it from behind. Each strand leans its own way, which
/// breaks the glints up along the hair. The pattern carries mipmaps: noise worked out at the pixel, finer than one,
/// was the dark speckle on short pale hair.
/// </summary>
static class HairShader
{
    /// <param name="locks">
    /// A lock is a ribbon with its hairs cut out of it: they thin toward its sides and end one by one, so what lies
    /// under shows between them. The volume under the locks thins the same way toward the hairline.
    /// </param>
    public static string Code(bool locks) => FaceForm.Calmed(Written(locks));
    static string Written(bool locks) => @"shader_type spatial;
render_mode skip_vertex_transform, cull_disabled, alpha_to_coverage;
uniform float roughness_base = 0.72;
uniform float shine = 0.6;
// The hair's colour: COLOR.r carries half the strand's shade of it, so a new colour is this parameter alone. COLOR.g is
// how far across its lock, COLOR.b how thinly a lock's hairs are spread (the volume: how dense they are).
uniform vec3 hair_color = vec3(0.1, 0.06, 0.04);
// The share of the hairs gone grey.
uniform float grey = 0.0;
uniform sampler2D strand_map : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black;
varying vec3 strand_t;
varying float lean;
varying float gloss;
varying float fine;
varying float buried;
varying float inner;
" + ShaderParts.Noise + @"
void vertex() {
	gloss = COLOR.a;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// (Never nothing: a lock's point can end with no direction at all, and one such pixel is black.)
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz + vec3(0.0, 0.0, 1e-5));
	TANGENT = normalize((MODELVIEW_MATRIX * vec4(TANGENT, 0.0)).xyz + vec3(0.0, -1e-5, 0.0));
	strand_t = TANGENT;
}
void fragment() {
	// (Some thirty millimetres of hair to a tile, on the locks and on the volume under them alike.)
	vec4 s = texture(strand_map, vec2(UV.x * " + (locks ? "0.9, UV.y * 0.6" : "6.5, UV.y * 1.8") + @"));
	fine = s.r;
	lean = (s.b - 0.5) * 0.7 + (s.g - 0.5) * 0.6;
	float grain = max(fwidth(UV.x) * " + (locks ? "0.9" : "6.5") + @" * 96.0, 0.01);
" + (locks ? @"	// Which of the lock's hairs are here: fewer toward its sides, at its root and past where each ends.
	float across = abs(COLOR.g * 2.0 - 1.0), along = UV.y * 0.25 + 0.10 * across * across + (s.g - 0.5) * 0.22 * smoothstep(0.3, 0.8, UV.y * 0.25), thinly = COLOR.b;
	float own = s.b, gone = max(smoothstep(0.30 - 0.25 * thinly, 1.0, across), max(smoothstep(0.62 - 0.2 * thinly, 1.0, along), 0.75 - along * 14.0));
	gone = max(gone, 0.38 * thinly);
" + (PlayLook.On ? "	gone = max(gone, 1.0 - smoothstep(0.0, 0.36, UV.y));" : "") + @"
	// (Each hair is as wide as it is round; far off, when several share a pixel, they are so much cover.)
	float hair_ = smoothstep(gone - 0.08, gone + 0.08, own) * smoothstep(0.35 * gone, 0.35 * gone + 0.35, s.r + 0.25);
	// (Hairs too fine for the pixels hold together in wisps, which end and part as one.)
	float wisp = clamp((s.g - 0.22) * 1.8, 0.0, 1.0);
	ALPHA = mix(hair_, smoothstep(gone - 0.16, gone + 0.16, wisp * 0.92 + 0.08), smoothstep(0.55, 1.5, grain));
" : @"	ALPHA = clamp((COLOR.b * 1.6 - 0.75 + (s.b - 0.5) * 0.9 + (s.r - 0.5) * 0.5 + (s.g - 0.5) * 0.7) * 1.8 + 0.5, 0.0, 1.0);
" + (PlayLook.On ? @"
	// Buzz: the scalp underneath carries the fade, and the short hairs over it come in one by one across all of it.
	if (gloss < 0.3) ALPHA = clamp((COLOR.b * 1.5 - 0.78 + (s.b - 0.5) * 0.7 + (s.r - 0.5) * 0.7 + (s.g - 0.5) * 0.5) * 1.6 + 0.5, 0.0, 1.0);
" : "") + @"
") + @"	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ALPHA_ANTIALIASING_EDGE = 0.35;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(256.0, 128.0);
	// (Held above nothing: at a lock's edge a sample beside the triangle reads past its corners, and the root of less than nothing is a black dot.)
	vec3 shade = vec3(max(COLOR.r * 2.0, 0.0));
	vec3 hair = hair_color * (0.9 + 0.2 * s.b) * mix(vec3(1.0), vec3(1.06, 1.0, 0.92), s.g);
	// (Fair hair pales as it greys, no darker for it and still a little warm: in one steel grey, strand by strand between the yellow ones, it was striped.)
	float fair = min(dot(hair_color, vec3(0.333)), 0.37);
	vec3 greyed = mix(vec3(0.36, 0.355, 0.345), mix(vec3(fair) * vec3(1.06, 1.0, 0.90), hair_color, 0.22), smoothstep(0.12, 0.34, fair));
	hair = mix(hair, greyed, smoothstep(-0.45, 0.4, grey * 1.1 - s.b * 0.7 - s.g * 0.3) * smoothstep(0.0, 0.35, grey));
	// Shade between the strands and the tufts; pale hair, which light goes through, keeps less of it.
	float pale = smoothstep(0.05, 0.4, dot(hair, vec3(0.33)));
	float gap = mix(0.60, 0.85, pale) + mix(0.45, 0.17, pale) * s.r;
	float tuft = mix(0.78, 0.89, pale) + mix(0.44, 0.22, pale) * s.g;
	ALBEDO = hair * mix(shade, sqrt(shade), pale * 0.6) * gap * tuft;
	// (Both faces of a ribbon are the same hair: the engine turns the normal over on its back, and that is undone. Lit
	// from the wrong side, locks were black in the sun.)
	if (!FRONT_FACING) NORMAL = -NORMAL;
	// A normal turned away from the eye on a visible face is bent back toward it.
	float away = dot(NORMAL, VIEW);
	// The side of the hair that is turned to the head, seen from in front or below: its own colour, darker; none of the sky is on it.
	inner = smoothstep(0.02, -0.35, away);
	ALBEDO *= mix(1.0, 0.75, inner);
	if (away < 0.0) NORMAL = normalize(NORMAL + VIEW * (-away) * 1.3 + VIEW * 1e-4);
	ROUGHNESS = roughness_base;
	SPECULAR = 0.15 * (1.0 - 0.9 * inner);
	buried = smoothstep(0.35, 0.9, COLOR.r * 2.0);
	AO = (0.35 + 0.4 * s.r) * (0.4 + 0.6 * buried) * mix(0.55, 1.15, smoothstep(-1.0, 0.45, dot(NORMAL, (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz)));
	AO *= mix(1.0, 0.95, inner);
	AO_LIGHT_AFFECT = 0.15;
}
void light() {
	float ndl = dot(NORMAL, LIGHT);
	vec3 light = ATTENUATION * LIGHT_COLOR;
	vec3 t = normalize(strand_t + vec3(0.0, 1e-5, 0.0)), h = normalize(LIGHT + VIEW);
	float tdl = dot(t, LIGHT), across = sqrt(max(0.0, 1.0 - tdl * tdl));
	float wrapped = clamp((ndl + 0.45) / 1.45, 0.0, 1.0);
	DIFFUSE_LIGHT += mix(wrapped, across * wrapped, 0.4) * light / PI;
	vec3 t1 = normalize(t + NORMAL * (0.12 + lean * 0.42)), t2 = normalize(t + NORMAL * (-0.16 + lean * 0.3));
	float d1 = dot(t1, h), d2 = dot(t2, h);
	float s1 = pow(max(0.0, 1.0 - d1 * d1), 55.0), s2 = pow(max(0.0, 1.0 - d2 * d2), 11.0);
	float facing = smoothstep(-0.05, 0.4, ndl), vdl = max(dot(VIEW, -LIGHT), 0.0);
	float rim = 1.0 + 1.5 * pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 4.0);
	vec3 tint = pow(clamp(ALBEDO, 0.0, 1.0), vec3(0.8));
	SPECULAR_LIGHT += (vec3(0.045) * s1 * rim * (0.35 + 1.3 * fine) + tint * s2 * 0.42) * facing * shine * gloss * buried * light * " + (locks ? "1.0" : "0.25") + @";
	SPECULAR_LIGHT += tint * pow(vdl, 5.0) * across * 0.22 * shine * light;
	// Black hair gives nearly nothing of its own back, and by dusk was a hole in the shape of a head. What shows its volume is the sky along its
	// edge and in a broad band over the crown, broken by the strands: laid on dark hair only, by whatever sun or moon there is, in shadow too.
	float black = 1.0 - smoothstep(0.012, 0.11, dot(ALBEDO, vec3(0.333)));
	if (LIGHT_IS_DIRECTIONAL && black > 0.0) {
		vec3 up_ = (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz; float ndv_ = clamp(dot(NORMAL, VIEW), 0.0, 1.0), over = 0.5 + 0.5 * dot(NORMAL, up_);
		float edge_ = pow(1.0 - ndv_, 2.5) * (0.35 + 0.65 * over), band = dot(t, normalize(VIEW + up_ * 0.9)); band = pow(max(0.0, 1.0 - band * band), 9.0) * over;
		float sun_ = dot(LIGHT_COLOR, vec3(0.333));
		// (By day the light itself shows it: a third of this, then.)
		SPECULAR_LIGHT += (vec3(0.0135, 0.0135, 0.0150) + hair_color * 0.10) * black * clamp(gloss * 1.6, 0.45, 1.0) * (edge_ * 1.35 + band * (0.15 + 0.95 * fine) * buried) * (1.0 - inner) * smoothstep(0.0, 0.12, sun_) * mix(1.0, 0.35, smoothstep(0.5, 1.6, sun_));
	}
	// (The sky's return is laid on every surface in one cool tone. Hair gives it back in its own, and its inner side gives none: blue-grey
	// on red hair, it was the lining of another wig.)
	vec3 lit_ = DIFFUSE_LIGHT, shone = SPECULAR_LIGHT, own_ = mix(vec3(1.0), ALBEDO / max(max(ALBEDO.r, max(ALBEDO.g, ALBEDO.b)), 0.004), 0.85);
" + PlayLight.Edge + @"
	DIFFUSE_LIGHT = lit_ + (DIFFUSE_LIGHT - lit_) * mix(1.0, 0.5, inner);
	SPECULAR_LIGHT = shone * (1.0 - 0.8 * inner) + (SPECULAR_LIGHT - shone) * own_ * (1.0 - inner);
}
";

    /// <summary>
    /// Lashes on the strip along the upper lid (<see cref="Parts.Lashes"/>): COLOR carries where along the lid (r), how
    /// far out from it (g), and how full it is there (a). Hairs taper to nothing and lean together in small clumps.
    /// </summary>
    public const string Lashes = @"shader_type spatial;
render_mode cull_disabled, depth_prepass_alpha, shadows_disabled, specular_disabled;
uniform float hairs = 76.0;
uniform vec3 lash_color = vec3(0.012, 0.008, 0.006);
varying vec4 at;
void vertex() { at = COLOR; }
void fragment() {
	float x = at.r * hairs, clump = floor(x / 3.0) * 3.0 + 1.5;
	x = mix(x, clump + (x - clump) * 0.99, at.g) + 0.35 * sin(at.r * 91.0) * at.g + 0.15 * sin(at.r * 57.0);
	float id = floor(x), own = fract(sin(id * 12.9898) * 43758.5453);
	float reach = 0.62 + 0.38 * own;
	float half_ = 0.15 * (1.0 - smoothstep(0.0, reach, at.g)) + 0.012;
	float off = abs(fract(x) - 0.5), blur = max(fwidth(at.r * hairs) * 0.75, 0.02);
	float hair = 1.0 - smoothstep(half_ - blur * 0.5, half_ + blur * 0.5, off);
	// Too small to tell apart, they are the shade they add up to.
	hair = mix(hair, half_ * 2.0, smoothstep(0.35, 0.9, blur));
	hair *= step(at.g, reach);
	// The first of the strip is the lid's own dark edge, from which they grow.
	ALPHA = clamp(mix(hair, 1.0, 1.0 - smoothstep(0.0, 0.10, at.g)) * at.a, 0.0, 1.0);
	ALBEDO = lash_color;
	ROUGHNESS = 0.7;
}
";
}
