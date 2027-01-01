namespace Hearth.View.Flora;

/// <summary>
/// The plants' shaders. Everything leafy shares one (crowns, shrubs, hedges, climbers), everything woody another, and the
/// flowers a third, so each batch is one draw. A plant's kind rides on its vertices and picks its colours and its time of
/// year out of the uniform tables (<see cref="FloraPalette"/>).
/// </summary>
public static class FloraShaders
{
    const string Lawn = @"
uniform sampler2D elevation : filter_linear, repeat_disable;
uniform vec4 bounds = vec4(0.0);
float lawn_height(vec2 p) {
	if (bounds.z == 0.0) return 0.0;
	vec2 uv = (p - bounds.xy) * bounds.zw;
	if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) return 0.0;
	return textureLod(elevation, uv, 0.0).r;
}
";

    /// <summary>How the wind takes a plant. flex: metres a point gives in a fresh breeze; phase: its own time.</summary>
    const string Sway = Lawn + @"
uniform vec2 wind = vec2(0.0);
uniform float clock = 0.0;
uniform float snow = 0.0;
uniform float wet = 0.0;
vec3 sway(vec3 root, float flex, float phase) {
	float speed = length(wind);
	vec2 to = wind / max(speed, 0.01);
	float swing = sin(clock * 1.1 + root.x * 0.35 + root.z * 0.21) * 0.5 + sin(clock * 1.9 + root.x * 0.6 + phase * 2.0) * 0.3;
	float lean = speed * 0.022 * (1.0 + swing);
	vec3 off = vec3(to.x, -0.12, to.y) * lean;
	float quick = 2.2 + speed * 0.5;
	off += vec3(sin(clock * quick + phase * 23.0), sin(clock * quick * 1.17 + phase * 37.0), cos(clock * quick * 0.91 + phase * 29.0)) * (0.006 + speed * 0.0045);
	return off * flex;
}
float grit(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
";

    /// <summary>
    /// Leaves in front of the one being looked at are thinned out: near the eye itself, and in a tube from the eye to them.
    /// </summary>
    const string Peel = @"
uniform vec3 eye = vec3(0.0, 1000.0, 0.0);
uniform vec3 subject = vec3(0.0, 1000.0, 0.0);
uniform float tube = 0.0;
float peel(vec3 at) {
	float near = smoothstep(0.7, 1.8, distance(at, eye));
	if (tube <= 0.0) return near;
	vec3 way = subject - eye;
	float t = dot(at - eye, way) / max(dot(way, way), 0.01);
	if (t <= 0.0 || t >= 0.97) return near;
	return near * smoothstep(tube * 0.6, tube, distance(at, eye + way * t));
}
";

    public const string Leaf = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx, world_vertex_coords, alpha_to_coverage;
" + Sway + Peel + @"
uniform sampler2D sheet : hint_default_white, filter_linear_mipmap_anisotropic, repeat_disable;
const int KINDS = 12;
// leaves out, turned, fresh, blossom
uniform vec4 year[KINDS];
uniform vec3 green[KINDS];
uniform vec3 turned_to[KINDS];
uniform vec3 petal[KINDS];
uniform vec3 bark[KINDS];
uniform int cells[KINDS];
uniform int blossom_cells[KINDS];
// Metres to which a tree is drawn in full and then in the lighter copy, and the same for bushes and hedges.
uniform vec4 reach = vec4(16.0, 46.0, 22.0, 48.0);
varying flat int cell;
varying flat vec3 leaf_col;
varying flat vec3 other_col;
varying flat vec3 own_col;
varying flat float gone;
varying flat float holds;
varying float shade;
varying vec3 at;
void vertex() {
	int kind = int(UV2.x + 0.5);
	// (Sixteen on: a far tree's trunk. Thirty-two on: a hedge's dark heart.)
	bool heart = kind >= 32;
	if (heart) kind -= 32;
	bool trunk = kind >= 16;
	if (trunk) kind -= 16;
	float own = UV2.y;
	vec4 y = year[kind];
	vec3 root = MODEL_MATRIX[3].xyz;
	// One of many plants in one mesh: 1 and 2 a tree's lighter and plain copy, 3 and 4 a garden's. (A quarter: one of the far wood, seen from anywhere.)
	bool out_of_reach = false;
	if (CUSTOM0.w > 0.5) {
		root = vec3(CUSTOM0.x, 0.0, CUSTOM0.z);
		float far = distance(CUSTOM0.xyz, eye);
		vec2 part = CUSTOM0.w < 1.5 ? reach.xy : CUSTOM0.w < 2.5 ? vec2(reach.y, 9999.0) : CUSTOM0.w < 3.5 ? reach.zw : vec2(reach.w, 130.0);
		out_of_reach = far < part.x - 0.4 || far > part.y;
	}
	float tree = fract(root.x * 0.137 + root.z * 0.271 + COLOR.a * 0.35);
	cell = cells[kind];
	// (Little snow keeps on a climber: its leaves hang.)
	holds = kind >= 10 ? 0.3 : 1.0;
	gone = 0.0;
	own_col = vec3(0.17, 0.125, 0.09);
	float flower = fract(own * 7.31);
	if (flower < y.w) { cell = blossom_cells[kind]; own_col = petal[kind] * (0.9 + 0.2 * tree); }
	if (kind == 11) own_col = petal[kind];
	if (own > y.x) {
		// The leaf has dropped: its twigs are left, and most sprays have none worth drawing.
		cell = 6;
		own_col = kind == 2 ? vec3(0.20, 0.13, 0.11) : vec3(0.135, 0.10, 0.078);
		if (fract(own * 13.7) > 0.62) gone = 1.0;
	}
	if (trunk) { cell = 14; gone = 0.0; own_col = bark[kind]; }
	if (heart) { cell = 14; own_col = mix(green[kind], turned_to[kind], y.y) * 0.45; }
	// Turning goes spray by spray, the outer and upper ones first.
	float turn = smoothstep(0.0, 0.45, y.y * 1.45 - fract(own * 3.77) * 0.6 - (1.0 - COLOR.b) * 0.4);
	vec3 base = green[kind] * mix(vec3(0.84, 0.90, 0.80), vec3(1.16, 1.09, 1.12), tree);
	base = mix(base, base * vec3(1.35, 1.32, 0.95) + vec3(0.02, 0.03, 0.0), y.z);
	vec3 gold = turned_to[kind];
	leaf_col = mix(base, gold * (0.85 + 0.3 * tree), turn);
	other_col = mix(base * vec3(1.28, 1.16, 0.86), gold * vec3(0.72, 0.52, 0.6), turn);
	shade = COLOR.b;
	// A tree goes up and down with its trunk. The bushes and hedges of a whole garden are one mesh (its origin is no plant's), near by
	// as far off: each part goes by the ground under itself, leaves and dark heart alike. A climber hangs on its wall.
	if (kind < 6) VERTEX.y += lawn_height(CUSTOM0.w > 0.0 ? CUSTOM0.xz : root.xz);
	else if (kind < 10) VERTEX.y += lawn_height(VERTEX.xz);
	VERTEX += sway(root, COLOR.r * 2.0, COLOR.g);
	at = VERTEX;
	if (gone > 0.5 || out_of_reach) VERTEX = root;
}
void fragment() {
	vec2 q = clamp(UV, vec2(0.004), vec2(0.996));
	vec4 s = texture(sheet, (vec2(float(cell % 4), float(cell / 4)) + q) * 0.25);
	float light = s.r * 1.333;
	vec3 col = mix(mix(leaf_col, other_col, s.g * 0.7), own_col, s.b) * light;
	// Deep in the crown there is little sky.
	col *= mix(0.62, 1.05, shade);
	vec3 n = normalize(FRONT_FACING ? NORMAL : -NORMAL);
	vec3 up = (INV_VIEW_MATRIX * vec4(n, 0.0)).xyz;
	float lie = holds * smoothstep(0.05, 0.75, up.y + (s.r - 0.6) * 0.8) * smoothstep(0.05, 0.6, snow) * smoothstep(0.35, 0.8, shade);
	col = mix(col, vec3(0.74, 0.79, 0.86), lie * 0.9);
	ALBEDO = col * (1.0 - 0.18 * wet);
	ROUGHNESS = mix(0.68, 0.38, wet);
	SPECULAR = 0.3;
	BACKLIGHT = col * vec3(0.95, 1.05, 0.55) * (1.0 - s.b * 0.8) * (1.0 - lie) * 1.0;
	NORMAL = n;
	AO = mix(0.6, 1.0, shade);
	AO_LIGHT_AFFECT = 0.25;
	float a = s.a * (1.0 - gone);
	if (!IN_SHADOW_PASS) a *= step(grit(FRAGCOORD.xy), peel(at));
	ALPHA = a;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ALPHA_ANTIALIASING_EDGE = 0.3;
	ALPHA_TEXTURE_COORDINATE = UV * 256.0;
}
";

    public const string Bark = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx, world_vertex_coords;
" + Sway + Peel + @"
uniform sampler2D grain : hint_default_white, filter_linear_mipmap, repeat_enable;
uniform vec3 bark[12];
varying flat int kind;
varying vec3 at;
void vertex() {
	kind = int(UV2.x + 0.5);
	VERTEX.y += lawn_height(MODEL_MATRIX[3].xz);
	VERTEX += sway(MODEL_MATRIX[3].xyz, COLOR.r * 2.0, COLOR.g);
	at = VERTEX;
}
void fragment() {
	vec3 col = bark[kind];
	float near = 1.0 - smoothstep(8.0, 24.0, length(VERTEX));
	vec4 g = texture(grain, UV * vec2(0.9, 0.33));
	vec4 f = texture(grain, UV * vec2(2.6, 0.7));
	if (kind == 2) {
		// Birch: white, with dark lenticels across it and a rough black foot.
		float mark = smoothstep(0.60, 0.72, texture(grain, UV * vec2(0.35, 2.4)).r);
		float foot = smoothstep(0.8, 0.1, at.y + g.r * 0.5);
		col = mix(col * (0.85 + 0.25 * f.r), vec3(0.05, 0.045, 0.04), max(mark * 0.8, foot * 0.8));
	} else if (kind == 4) {
		// Cherry: a dull red shine, banded round.
		col *= 0.75 + 0.5 * texture(grain, UV * vec2(0.3, 1.7)).r;
	} else {
		// Ridges up the trunk.
		col *= 0.55 + 0.9 * mix(0.5, g.g * 0.6 + f.r * 0.4, 0.5 + 0.5 * near);
	}
	vec3 n = normalize(NORMAL);
	vec3 up = (INV_VIEW_MATRIX * vec4(n, 0.0)).xyz;
	col *= mix(1.0, 0.7, smoothstep(0.4, 0.0, at.y));
	col = mix(col, vec3(0.25, 0.30, 0.13), smoothstep(0.55, 0.8, g.b + up.z * 0.12) * smoothstep(2.2, 0.3, at.y) * 0.45);
	col = mix(col, vec3(0.76, 0.81, 0.88), smoothstep(0.1, 0.6, up.y + (f.r - 0.5) * 0.5) * smoothstep(0.05, 0.5, snow));
	ALBEDO = col * (1.0 - 0.35 * wet);
	ROUGHNESS = mix(0.92, 0.55, wet);
	SPECULAR = 0.25;
	if (peel(at) < grit(FRAGCOORD.xy)) discard;
}
";

    public const string Flower = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx, world_vertex_coords, alpha_to_coverage;
" + Sway + @"
uniform sampler2D sheet : hint_default_white, filter_linear_mipmap_anisotropic, repeat_disable;
// Where a stone lies under a bench (the plan of the bare ground, at its fullest).
uniform sampler2D bare : hint_default_black, filter_linear, repeat_disable;
uniform vec4 plan = vec4(0.0, 0.0, 1.0, 1.0);
const int KINDS = 9;
uniform float up_now[KINDS];
uniform vec2 size[KINDS];
uniform vec3 petal_a[KINDS];
uniform vec3 petal_b[KINDS];
uniform vec3 heart[KINDS];
uniform vec3 stem[KINDS];
uniform int cells[KINDS];
uniform vec3 lawn_tint = vec3(1.0);
uniform vec3 eye = vec3(0.0);
// How thick, to how far, and where the last is.
uniform vec3 thin = vec3(1.0, 22.0, 65.0);
varying flat int cell;
varying flat vec3 petal;
varying flat vec3 middle;
varying flat vec3 leaf;
varying float height;
void vertex() {
	int kind = int(INSTANCE_CUSTOM.x * 16.0 + 0.5);
	float rank = INSTANCE_CUSTOM.y;
	float tone = INSTANCE_CUSTOM.z;
	vec3 root = MODEL_MATRIX[3].xyz;
	height = 1.0 - UV.y;
	float d = distance(root, eye);
	float most = thin.x * (1.0 - clamp((d - thin.y) / (thin.z - thin.y), 0.0, 1.0));
	float grown = up_now[kind] * smoothstep(0.0, 0.12, most - rank);
	grown *= 1.0 - (size[kind].y > 0.5 ? 0.5 : 1.0) * smoothstep(0.1, 0.7, snow);
	grown *= step(textureLod(bare, (root.xz - plan.xy) / plan.zw, 0.0).r, 0.88);
	vec3 off = VERTEX - root;
	VERTEX = root + off * vec3(size[kind].x, size[kind].y, size[kind].x) * vec3(mix(0.55, 1.0, grown), grown, mix(0.55, 1.0, grown)) * step(0.02, grown);
	VERTEX.y += lawn_height(root.xz);
	VERTEX += sway(root, height * height * 1.3, tone);
	NORMAL = normalize(vec3(0.0, 1.0, 0.0) + NORMAL * 0.3);
	cell = cells[kind];
	petal = mix(petal_a[kind], petal_b[kind], smoothstep(0.35, 0.65, tone)) * (0.88 + 0.24 * fract(tone * 9.0));
	middle = heart[kind];
	leaf = stem[kind] * lawn_tint * (0.82 + 0.36 * fract(tone * 5.0));
}
void fragment() {
	vec4 s = texture(sheet, (vec2(float(cell % 4), float(cell / 4)) + clamp(UV, vec2(0.004), vec2(0.996))) * 0.25);
	float light = s.r * 1.333;
	vec3 col = leaf * (0.6 + 0.8 * s.g) * mix(0.45, 1.15, smoothstep(0.0, 0.7, height));
	col = mix(col, mix(petal, middle, smoothstep(0.85, 0.93, s.g)), s.b) * light;
	col = mix(col, vec3(0.76, 0.81, 0.88), smoothstep(0.1, 0.6, snow) * smoothstep(0.1, 0.8, height));
	ALBEDO = col * (1.0 - 0.15 * wet);
	ROUGHNESS = mix(0.8, 0.5, wet);
	SPECULAR = 0.2;
	BACKLIGHT = col * 0.5;
	NORMAL = normalize(FRONT_FACING ? NORMAL : -NORMAL);
	ALPHA = s.a;
	ALPHA_SCISSOR_THRESHOLD = 0.45;
	ALPHA_ANTIALIASING_EDGE = 0.3;
	ALPHA_TEXTURE_COORDINATE = UV * 256.0;
}
";

    /// <summary>Leaves coming down, and those that lie: a single leaf each, moved wholly here.</summary>
    public const string Fallen = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx, world_vertex_coords;
uniform sampler2D sheet : hint_default_white, filter_linear_mipmap, repeat_disable;
" + Lawn + @"
uniform float falling = 0.0;
uniform float lying = 0.0;
uniform vec2 wind = vec2(0.0);
uniform float clock = 0.0;
uniform float snow = 0.0;
varying flat vec3 col;
varying flat int cell;
mat3 turn(vec3 a, float t) {
	float s = sin(t); float c = cos(t); float o = 1.0 - c;
	return mat3(vec3(o*a.x*a.x+c, o*a.x*a.y+a.z*s, o*a.z*a.x-a.y*s), vec3(o*a.x*a.y-a.z*s, o*a.y*a.y+c, o*a.y*a.z+a.x*s), vec3(o*a.z*a.x+a.y*s, o*a.y*a.z-a.x*s, o*a.z*a.z+c));
}
void vertex() {
	// x: its number, y: how high it falls from (0: it lies), z: its colour, w: its time.
	float own = INSTANCE_CUSTOM.x;
	float drop = INSTANCE_CUSTOM.y * 8.0;
	vec3 root = MODEL_MATRIX[3].xyz;
	vec3 off = VERTEX - root;
	root.y += lawn_height(root.xz);
	if (drop < 0.05) {
		VERTEX = root + off * step(own, lying * (1.0 - smoothstep(0.2, 0.6, snow)));
	} else {
		float t = fract(clock * (0.55 + 0.3 * own) / drop * 0.8 + INSTANCE_CUSTOM.w);
		float spin = clock * (1.6 + own * 2.0) + own * 40.0;
		vec3 axis = normalize(vec3(sin(own * 50.0), 0.6, cos(own * 31.0)));
		off = turn(axis, spin) * off;
		vec3 drift = vec3(wind.x, 0.0, wind.y) * t * (0.35 + 0.5 * own) + vec3(sin(spin * 0.7), 0.0, cos(spin * 0.53)) * 0.28 * t;
		VERTEX = root + vec3(0.0, drop * (1.0 - t), 0.0) + drift + off * step(own, falling) * smoothstep(0.0, 0.06, t) * smoothstep(1.0, 0.97, t);
		NORMAL = normalize(turn(axis, spin) * vec3(0.0, 1.0, 0.0));
	}
	float z = INSTANCE_CUSTOM.z;
	col = mix(mix(vec3(0.62, 0.30, 0.035), vec3(0.50, 0.105, 0.03), smoothstep(0.3, 0.6, z)), vec3(0.24, 0.115, 0.045), smoothstep(0.65, 0.95, z));
	cell = z > 0.35 && z < 0.7 ? 13 : 12;
}
void fragment() {
	vec4 s = texture(sheet, (vec2(float(cell % 4), float(cell / 4)) + UV) * 0.25);
	ALBEDO = col * s.r * 1.333;
	BACKLIGHT = col * 0.4;
	ROUGHNESS = 0.8;
	SPECULAR = 0.2;
	ALPHA = s.a;
	ALPHA_SCISSOR_THRESHOLD = 0.4;
}
";

    public const string Butterfly = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, world_vertex_coords;
uniform float clock = 0.0;
uniform float about = 0.0;
varying flat vec3 col;
varying vec2 wing;
void vertex() {
	float own = INSTANCE_CUSTOM.x;
	float t = clock * (0.35 + 0.2 * own) + own * 70.0;
	vec3 root = MODEL_MATRIX[3].xyz;
	vec3 local = VERTEX - root;
	// Round and about its flowers, with stops.
	vec3 to = vec3(sin(t) + 0.4 * sin(t * 2.7), 0.35 + 0.28 * sin(t * 1.9) + 0.07 * sin(t * 13.0), cos(t * 0.83) + 0.4 * cos(t * 2.3));
	vec3 way = vec3(cos(t) + 1.08 * cos(t * 2.7), 0.0, -0.83 * sin(t * 0.83) - 0.92 * sin(t * 2.3));
	way = normalize(way + vec3(0.001));
	float beat = sin(clock * (17.0 + 6.0 * own) + own * 90.0);
	float a = 0.25 + 1.05 * abs(beat);
	vec3 side = vec3(way.z, 0.0, -way.x);
	vec3 off = side * local.x * cos(a) + vec3(0.0, 1.0, 0.0) * abs(local.x) * sin(a) + way * local.z;
	VERTEX = root + to + off * step(own, about);
	NORMAL = vec3(0.0, 1.0, 0.0);
	wing = UV;
	float z = INSTANCE_CUSTOM.y;
	col = z < 0.35 ? vec3(0.85, 0.83, 0.72) : z < 0.6 ? vec3(0.80, 0.55, 0.05) : z < 0.85 ? vec3(0.72, 0.20, 0.03) : vec3(0.16, 0.30, 0.68);
}
void fragment() {
	// Two rounded lobes to a side, dark at the rim.
	vec2 p = wing;
	float fore = length((p - vec2(0.48, 0.66)) / vec2(0.5, 0.36));
	float hind = length((p - vec2(0.38, 0.26)) / vec2(0.37, 0.27));
	float r = min(fore, hind);
	if (r > 1.0) discard;
	ALBEDO = mix(col, vec3(0.03, 0.02, 0.02), smoothstep(0.72, 0.9, r) * 0.85);
	ROUGHNESS = 0.8;
	BACKLIGHT = col * 0.4;
}
";

    public const string Firefly = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, shadows_disabled, world_vertex_coords, fog_disabled;
uniform float clock = 0.0;
uniform float about = 0.0;
varying flat float glow;
void vertex() {
	float own = INSTANCE_CUSTOM.x;
	float t = clock * 0.22 + own * 60.0;
	vec3 root = MODEL_MATRIX[3].xyz;
	vec3 local = VERTEX - root;
	vec3 to = vec3(sin(t) * 1.3 + 0.5 * sin(t * 3.1), 0.45 + 0.5 * INSTANCE_CUSTOM.y + 0.3 * sin(t * 1.7), cos(t * 0.9) * 1.3 + 0.5 * cos(t * 2.7));
	// A slow lit rise, and a longer dark.
	float cycle = fract(clock * (0.16 + 0.08 * INSTANCE_CUSTOM.y) + own * 17.0);
	glow = smoothstep(0.0, 0.1, cycle) * smoothstep(0.42, 0.2, cycle) * step(own, about);
	vec3 right = INV_VIEW_MATRIX[0].xyz;
	vec3 up = INV_VIEW_MATRIX[1].xyz;
	// (Never under a couple of pixels, or a far one winks.)
	float d = distance(root + to, INV_VIEW_MATRIX[3].xyz);
	VERTEX = root + to + (right * local.x + up * local.y) * step(0.01, glow) * max(1.0, d * 0.045);
}
void fragment() {
	float r = length(UV - vec2(0.5)) * 2.0;
	float a = exp(-r * r * 26.0) * 2.6 + exp(-r * r * 5.0) * 0.28;
	ALBEDO = vec3(0.80, 1.0, 0.25) * a * glow * smoothstep(1.0, 0.7, r);
}
";

    public const string Bird = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
uniform float clock = 0.0;
varying vec3 feather;
void vertex() {
	// x: wings beating 0..1, y: its beat, z: its coat. COLOR.r: how far out along a wing, COLOR.g: which part.
	float flap = INSTANCE_CUSTOM.x;
	float beat = sin(clock * 34.0 + INSTANCE_CUSTOM.y * 40.0) * 1.0;
	float out_ = COLOR.r;
	if (out_ > 0.0) {
		float side = sign(VERTEX.x);
		float span = abs(VERTEX.x);
		float a = beat * 0.95 + 0.15;
		vec3 open = vec3(side * (0.02 + (span - 0.02) * cos(a)), VERTEX.y + (span - 0.02) * sin(a), VERTEX.z);
		// Shut, a wing lies back along the body.
		vec3 shut = vec3(side * (0.032 - 0.016 * out_), VERTEX.y - 0.004 - 0.008 * out_, VERTEX.z * 0.8 - 0.035 * out_);
		VERTEX = mix(shut, open, smoothstep(0.0, 0.3, flap));
	}
	float coat = INSTANCE_CUSTOM.z * 3.0;
	vec3 back = coat < 0.5 ? vec3(0.16, 0.10, 0.06) : coat < 1.5 ? vec3(0.05, 0.05, 0.06) : vec3(0.12, 0.17, 0.24);
	vec3 breast = coat < 0.5 ? vec3(0.42, 0.33, 0.24) : coat < 1.5 ? vec3(0.09, 0.08, 0.08) : vec3(0.62, 0.52, 0.22);
	vec3 beak = coat > 0.5 && coat < 1.5 ? vec3(0.75, 0.38, 0.04) : vec3(0.10, 0.08, 0.06);
	feather = COLOR.g < 0.25 ? back : COLOR.g < 0.6 ? breast : COLOR.g < 0.9 ? back * 0.7 : beak;
}
void fragment() {
	ALBEDO = feather;
	ROUGHNESS = 0.75;
	SPECULAR = 0.25;
	NORMAL = normalize(FRONT_FACING ? NORMAL : -NORMAL);
}
";
}
