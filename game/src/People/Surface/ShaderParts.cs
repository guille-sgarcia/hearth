namespace Hearth.People.Surfaces;

/// <summary>Pieces of shader code the people's surfaces share.</summary>
static class ShaderParts
{
    public const string Noise = @"
float hearth_hash(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float hearth_noise(vec3 x) {
	vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hearth_hash(i + vec3(0, 0, 0)), hearth_hash(i + vec3(1, 0, 0)), f.x),
	               mix(hearth_hash(i + vec3(0, 1, 0)), hearth_hash(i + vec3(1, 1, 0)), f.x), f.y),
	           mix(mix(hearth_hash(i + vec3(0, 0, 1)), hearth_hash(i + vec3(1, 0, 1)), f.x),
	               mix(hearth_hash(i + vec3(0, 1, 1)), hearth_hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
// The same noise, and which way it climbs: value in w, slope in xyz.
vec4 hearth_rise(vec3 x) {
	vec3 i = floor(x); vec3 f = fract(x);
	vec3 u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
	float a = hearth_hash(i), b = hearth_hash(i + vec3(1, 0, 0)), c = hearth_hash(i + vec3(0, 1, 0)), d = hearth_hash(i + vec3(1, 1, 0));
	float e = hearth_hash(i + vec3(0, 0, 1)), g = hearth_hash(i + vec3(1, 0, 1)), h = hearth_hash(i + vec3(0, 1, 1)), k = hearth_hash(i + vec3(1, 1, 1));
	float k1 = b - a, k2 = c - a, k3 = e - a, k4 = a - b - c + d, k5 = a - c - e + h, k6 = a - b - e + g, k7 = -a + b + c - d + e - g - h + k;
	return vec4(du * vec3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z, k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x, k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y),
		a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z);
}
";

    /// <summary>
    /// Relief with no tangents: a slope given in the rest pose's own space (so the pattern rides the figure
    /// however it is posed) bends the drawn normal, by how the rest position and the drawn one run across the screen.
    /// </summary>
    public const string Relief = @"
vec3 hearth_bend(vec3 n, vec3 slope, vec3 px, vec3 py, vec3 rx, vec3 ry) {
	vec3 a = cross(py, n), b = cross(n, px);
	float det = dot(px, a);
	return normalize(abs(det) * n - sign(det) * (dot(slope, rx) * a + dot(slope, ry) * b) + n * 1e-12);
}
vec3 hearth_sides(vec3 rx, vec3 ry) {
	vec3 g = abs(cross(rx, ry)); g /= max(g.x + g.y + g.z, 1e-20);
	g *= g; g *= g; g *= g;
	return g / max(g.x + g.y + g.z, 1e-20);
}
";

    /// <summary>The usual gloss of a rough surface (GGX), and how it grows at a glancing look (Schlick).</summary>
    public const string Gloss = @"
float hearth_gloss(float ndh, float ndv, float ndl, float r) {
	float a = max(r * r, 0.002), q = ndh * ndh * (a * a - 1.0) + 1.0;
	return a * a / (PI * q * q) * 0.5 / max(mix(2.0 * ndl * ndv, ndl + ndv, a), 0.02);
}
float hearth_glance(float f0, float vdh) { return f0 + (1.0 - f0) * pow(1.0 - clamp(vdh, 0.0, 1.0), 5.0); }
";
}
