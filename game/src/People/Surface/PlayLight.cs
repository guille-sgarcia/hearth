namespace Hearth.People.Surfaces;

/// <summary>Only the person responds differently. The key, sky bounce and edge
/// are all driven by the existing lights, including their colour and attenuation.</summary>
static class PlayLight
{
    public static string Skin => !PlayLook.On ? "" : @"
	// Perspective and resolution both matter: how many mm of the face
	// have to fit into one raster sample? Leave portraits alone.
	float small_face = smoothstep(0.0016, 0.007, length(fwidth(rest.xy))) * w;
	if (small_face > 0.0) {
		vec2 cheek = vec2(abs(rest.x) - 0.041, rest.y - line_a.x - 0.073);
		float blush = 1.0 - smoothstep(0.004, 0.033, length(cheek * vec2(1.0, 1.55)));
		c *= 1.0 + vec3(0.09, -0.27, -0.24) * blush * small_face;
		c *= 1.0 - vec3(0.27, 0.65, 0.55) * small_face * smoothstep(0.04, 0.68, lip);
	}
";

    public static string Brows => !PlayLook.On ? "" : @"
		// Recover the coverage lost when fine hairs share a texel with skin.
		fine = min(vec2(1.0), fine * (1.0 + small_face * vec2(1.15, 1.6)));
";

    public static string Roots => !PlayLook.On ? "" : @"
			if (line_b.w < 0.85) {
				float roots = smoothstep(-0.006, 0.003, in_hair + (stubble - 0.5) * 0.0035);
				c = mix(c, mix(scalp_color, vec3(0.36), grey) * (0.58 + 0.32 * stubble), roots * 0.95);
				hair = max(hair, roots);
			}
";

    public static string Key => !PlayLook.On ? "" : @"
	// Round off hard overhead light. Let a cool return reach the shade
	// side of each plane, strongest where skin faces the observer.
	float facing_eye = clamp(ndv, 0.0, 1.0);
	float sky = LIGHT_IS_DIRECTIONAL ? 1.0 : 0.48;
	lit *= vec3(1.02, 0.96, 0.88) * (1.0 - sky * 0.38 * smoothstep(0.1, 1.0, bdl));
	lit += vec3(0.105, 0.128, 0.17) * facing_eye * (1.0 - max(0.0, bdl)) * sky;
";

    public static string Edge => !PlayLook.On ? "" : @"
	float edge_light = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	edge_light *= edge_light;
	// At twilight borrow a little of the sky even on the shadow side.
	// Saturate the return in daylight; zero incident light gives zero fill.
	float return_ = LIGHT_IS_DIRECTIONAL ? smoothstep(0.0, 0.16, dot(LIGHT_COLOR, vec3(0.333))) : 0.0;
	DIFFUSE_LIGHT += vec3(0.044, 0.047, 0.064) * return_ * (1.0 - edge_light);
	// (None in the dark of a mouth.)
	SPECULAR_LIGHT += vec3(0.052, 0.064, 0.084) * edge_light * edge_light * smoothstep(0.02, 0.05, dot(ALBEDO, vec3(0.333)))
		* (0.13 * return_ + (0.4 + 0.6 * max(dot(NORMAL, LIGHT), 0.0)) * ATTENUATION * LIGHT_COLOR / PI);
";
}
