namespace Hearth.People.Surfaces;

/// <summary>
/// The planes of a face, for skin too dark to show them by shading alone. On fair skin a brow, a nose and a mouth are told by light and shade; on deep
/// skin at dusk or by a lamp both sides of them are nearly black, and across a road the face had no features. A painter lays the high planes a little
/// lighter and the hollows a little deeper, and so does this: over the brow, down the nose, the cheeks and the chin; about the eyes, beside the nose
/// and under the lip. It is nothing on fair skin, and little near to, where the light itself does it.
/// </summary>
static class FaceForm
{
    // (Heights over the jaw's line, line_a.x, in metres, on a head of the usual size. A few sums on what is there already: no texture is read.)
    public static string Fragment => !PlayLook.On ? "" : @"
	// (Brown skin as well as black: deep_skin is nothing until a skin is nearly black.)
	float brown = 1.0 - smoothstep(0.07, 0.34, dot(pal_skin, vec3(0.333)));
	if (brown > 0.02 && w > 0.0) {
		float much = brown * w * (0.45 + 0.85 * small_face);
		float up = rest.y - line_a.x, across = abs(rest.x);
		float bridge = (1.0 - smoothstep(0.004, 0.013, across)) * smoothstep(0.050, 0.064, up) * (1.0 - smoothstep(0.100, 0.118, up));
		float brow_ = smoothstep(0.122, 0.138, up) * (1.0 - smoothstep(0.158, 0.180, up)) * (1.0 - smoothstep(0.030, 0.058, across));
		vec2 to_cheek = vec2(across - 0.038, up - 0.077) * vec2(1.0, 1.35);
		float cheek_ = 1.0 - smoothstep(0.006, 0.026, length(to_cheek));
		float chin_ = 1.0 - smoothstep(0.004, 0.019, length(vec2(across, up - 0.014)));
		vec2 to_eye = vec2(across - 0.031, up - 0.104) * vec2(0.72, 1.35);
		float socket_ = 1.0 - smoothstep(0.008, 0.024, length(to_eye));
		float beside = (1.0 - smoothstep(0.003, 0.010, abs(across - 0.021))) * smoothstep(0.046, 0.056, up) * (1.0 - smoothstep(0.066, 0.080, up));
		float under = (1.0 - smoothstep(0.0, 0.020, across)) * (1.0 - smoothstep(0.002, 0.007, abs(up - 0.028)));
		float high = clamp(max(max(bridge, brow_ * 0.75), max(cheek_ * 0.85, chin_ * 0.6)), 0.0, 1.0) * (1.0 - lip);
		float low = clamp(max(socket_ * 0.9, max(beside * 0.7, under * 0.7)), 0.0, 1.0) * (1.0 - lip) * (1.0 - high);
		c *= 1.0 + much * (vec3(0.62, 0.56, 0.54) * high - vec3(0.34, 0.38, 0.38) * low);
		// The lips fuller in colour, not darker: darker they were gone.
		c = mix(c, c * vec3(1.42, 0.92, 0.98) + vec3(0.016, 0.003, 0.004), much * smoothstep(0.1, 0.7, lip));
	}
";
}
