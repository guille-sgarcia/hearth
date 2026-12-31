namespace Hearth.People.Surfaces;

/// <summary>Only the person responds differently. The key, sky bounce and edge
/// are all driven by the existing lights, including their colour and attenuation.</summary>
static class PlayLight
{
    public static string Skin => !PlayLook.On ? "" : @"
	// Perspective and resolution both matter: how many mm of the face
	// have to fit into one raster sample? Leave portraits alone.
	play_distance = smoothstep(3.5, 5.8, length(VERTEX));
	float small_face = smoothstep(0.0016, 0.007, length(fwidth(rest.xy))) * w;
	if (small_face > 0.0) {
		vec2 cheek = vec2(abs(rest.x) - 0.041, rest.y - line_a.x - 0.073);
		float blush = 1.0 - smoothstep(0.004, 0.033, length(cheek * vec2(1.0, 1.55)));
		// (A breath of it: with the painted flush under it, it made two red patches at night. On darker skin less of it shows still.)
		c *= 1.0 + vec3(0.02, -0.055, -0.045) * blush * small_face * smoothstep(0.04, 0.40, dot(pal_skin, vec3(0.333)));
		c *= 1.0 - vec3(0.12, 0.34, 0.27) * small_face * smoothstep(0.04, 0.68, lip) * (1.0 - 0.9 * (1.0 - smoothstep(0.07, 0.34, dot(pal_skin, vec3(0.333)))));
	}
";

    public static string Brows => !PlayLook.On ? "" : @"
		// Recover the coverage lost when fine hairs share a texel with skin.
		float distant = small_face * smoothstep(3.5, 6.0, length(VERTEX));
		fine = min(vec2(1.0), fine * (1.0 + distant * vec2(0.58, 0.78)));
";

    public static string Roots => !PlayLook.On ? "" : @"
			if (line_b.w < 0.85) {
				float roots = smoothstep(-0.006, 0.003, in_hair + (stubble - 0.5) * 0.0035);
				c = mix(c, mix(scalp_color, vec3(0.36), grey) * (0.58 + 0.32 * stubble), roots * 0.95);
				hair = max(hair, roots);
			} else {
				// Close fade: blend the scalp to the short textured top, not
				// a high-frequency stipple against the skin at the temple.
				float fade = smoothstep(-0.004, 0.014, in_hair);
				float density = smoothstep(0.088, 0.158, rest.y - line_a.x);
				c = mix(unshaved, mix(scalp_color, vec3(0.35), grey) * (0.86 + stubble * 0.21),
					fade * (0.22 + 0.78 * density));
			}
";

    public static string Key => !PlayLook.On ? "" : @"
	// Round off hard overhead light. Let a cool return reach the shade
	// side of each plane, strongest where skin faces the observer.
	float facing_eye = clamp(ndv, 0.0, 1.0);
	float sky = LIGHT_IS_DIRECTIONAL ? 1.0 : 0.48;
	lit *= vec3(1.02, 0.96, 0.88) * (1.0 - sky * 0.38 * smoothstep(0.1, 1.0, bdl));
	lit += vec3(0.105, 0.128, 0.17) * facing_eye * (1.0 - max(0.0, bdl)) * sky;
	float deep = deep_skin;
	// Broad reflection from the cheek plane, not another diffuse term
	// multiplied by skin albedo. Let the actual light shape and limit it.
	float cheek = deep * play_distance * (1.0 - furry) * facing_eye * smoothstep(-0.72, 0.6, bdl);
	if (LIGHT_IS_DIRECTIONAL) {
		// The moon and an overcast sun are weak even outside a cast shadow.
		float energy = dot(LIGHT_COLOR, vec3(0.333));
		float dim = 1.0 - smoothstep(1.45, 2.55, energy);
		float bounce = smoothstep(0.0, 0.10, energy) * (1.0 - ATTENUATION * (0.94 - dim * (0.34 + 0.60 * deep)));
		DIFFUSE_LIGHT += vec3(0.26, 0.29, 0.38) * bounce * (0.42 + 0.58 * facing_eye)
			* (mix(1.2, 0.44, bright) + (5.8 + 3.2 * dim * play_distance) * deep * mix(0.06, 1.0, smoothstep(0.7, 2.4, energy))) * (1.0 - furry); // (By the moon it was given as much as by the sun, and the darkest face in the street was the lightest.)
		SPECULAR_LIGHT += vec3(0.071, 0.053, 0.042) * cheek * dim * smoothstep(0.14, 0.85, energy);
	} else {
		// Against a warm floor the cheeks disappear first. Wrap some of
		// the lamp round the near side, still falling off with the light.
		lit += vec3(0.36, 0.47, 0.61) * deep * play_distance * facing_eye * (1.0 - furry);
		// Only the painted face gets the stronger reflection, not arms or hands.
		cheek *= 1.0 + 5.0 * face_w;
		SPECULAR_LIGHT += vec3(0.060, 0.053, 0.046) * cheek * min(vec3(1.5), ATTENUATION * LIGHT_COLOR / PI);
	}
";

    public static string Edge => !PlayLook.On ? "" : @"
	// Reciprocal clip w gives the perspective depth here in light().
	float distant_edge = smoothstep(3.5, 5.6, 1.0 / max(FRAGCOORD.w, 0.0001));
	vec3 edge_tint = distant_edge * sqrt(clamp(ALBEDO * 4.0, vec3(0.0), vec3(1.0)));
	float edge_light = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	edge_light *= edge_light;
	// At twilight borrow a little of the sky even on the shadow side.
	// Saturate the return in daylight; zero incident light gives zero fill.
	float return_ = LIGHT_IS_DIRECTIONAL ? smoothstep(0.0, 0.16, dot(LIGHT_COLOR, vec3(0.333))) : 0.0;
	DIFFUSE_LIGHT += edge_tint * 0.048 * return_ * (1.0 - edge_light);
	float cool = smoothstep(0.0, 0.18, LIGHT_COLOR.b - LIGHT_COLOR.r);
	SPECULAR_LIGHT += edge_tint * 0.039 * return_ * (1.0 - ATTENUATION * (1.0 - cool)) * edge_light;
	SPECULAR_LIGHT += edge_tint * 0.064 * edge_light * edge_light
		* (0.13 * return_ + (0.4 + 0.6 * max(dot(NORMAL, LIGHT), 0.0)) * ATTENUATION * LIGHT_COLOR / PI);
";
}
