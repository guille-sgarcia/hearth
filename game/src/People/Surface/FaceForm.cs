namespace Hearth.People.Surfaces;

/// <summary>
/// What a face needs to be read where light and distance do not show it. The planes: on fair skin a brow, a nose and a mouth are told by light and
/// shade; on brown and black skin at dusk or by a lamp both sides of them are nearly as dark, and across a road the face had no features. A painter lays
/// the high planes a little lighter and the hollows a little deeper, and so does this. And the mouth: from the play camera a lip is a pixel or two high,
/// and painted by the points of a coarse mesh it broke into red ones; there it is drawn by its own outline instead, as soft as a pixel is wide.
/// Everything is placed by this person's own landmarks (<see cref="Beard.Packed"/>), a child's too. No texture is read.
/// </summary>
static class FaceForm
{
    /// <summary>The mouth's outline takes over from the paint as the face grows small: before the paint is mixed.</summary>
    public static string Mouth => !PlayLook.On ? "" : @"
	float px_face = length(fwidth(rest.xy));
	float far_face = smoothstep(0.0011, 0.0024, px_face) * smoothstep(0.0, 0.3, CUSTOM0_w) * step(0.001, beard_a.y);
	if (far_face > 0.0) {
		float mu = clamp(abs(rest.x) / beard_a.y, 0.0, 1.0), arch_ = 1.0 - mu * mu, soft_ = max(0.0010, px_face * 0.75);
		float top_ = mix(beard_a.x, beard_a.z, arch_), low_ = mix(beard_a.x, beard_a.w, arch_);
		float mouth_ = smoothstep(low_ - soft_, low_ + soft_ * 0.5, rest.y) * (1.0 - smoothstep(top_ - soft_ * 0.5, top_ + soft_, rest.y))
			* (1.0 - smoothstep(beard_a.y - soft_, beard_a.y + soft_, abs(rest.x))) * smoothstep(beard_c.z - 0.034, beard_c.z - 0.020, rest.z);
		ink_.xz = mix(ink_.xz, mix(vec2(ink_.x + ink_.z, 0.0), vec2(0.0, ink_.x + ink_.z), mouth_), far_face);
	}
";

    /// <summary>How much of the lips' own fine folds is left at this distance (after <see cref="Mouth"/>).</summary>
    public static string Near => PlayLook.On ? "(1.0 - far_face)" : "1.0";

    public static string Fragment => !PlayLook.On ? "" : @"
	// (Brown skin as well as black: deep_skin is nothing until a skin is nearly black.)
	float brown = 1.0 - smoothstep(0.07, 0.34, dot(pal_skin, vec3(0.333)));
	if (brown > 0.02 && w > 0.0 && beard_a.y > 0.001) {
		float much = brown * w * (0.40 + 0.75 * small_face);
		// (In shares of this face: from the mouth up to the eyes is one.)
		float unit = max(beard_c.x - beard_a.x, 0.02), up = (rest.y - beard_a.x) / unit, across = abs(rest.x) / unit, nose_ = (beard_b.x - beard_a.x) / unit;
		float bridge = (1.0 - smoothstep(0.07, 0.20, across)) * smoothstep(nose_ + 0.02, nose_ + 0.22, up) * (1.0 - smoothstep(1.02, 1.30, up));
		float brow_ = smoothstep(1.32, 1.55, up) * (1.0 - smoothstep(1.85, 2.2, up)) * (1.0 - smoothstep(0.45, 0.90, across));
		float cheek_ = 1.0 - smoothstep(0.08, 0.38, length(vec2(across - 0.62, (up - 0.56) * 1.35)));
		float chin_ = 1.0 - smoothstep(0.05, 0.27, length(vec2(across, (rest.y - beard_b.z) / unit - 0.10)));
		float socket_ = 1.0 - smoothstep(0.14, 0.40, length(vec2((across - 0.50) * 0.72, (up - 1.04) * 1.3)));
		float beside = (1.0 - smoothstep(0.03, 0.14, abs(across - 0.33 - 0.25 * (nose_ + 0.1 - up)))) * smoothstep(0.06, 0.22, up) * (1.0 - smoothstep(nose_ + 0.05, nose_ + 0.25, up));
		float under = (1.0 - smoothstep(0.0, 0.32, across)) * (1.0 - smoothstep(0.02, 0.11, abs((rest.y - beard_a.w) / unit + 0.07)));
		float high = clamp(max(max(bridge, brow_ * 0.7), max(cheek_ * 0.8, chin_ * 0.5)), 0.0, 1.0) * (1.0 - lip);
		float low = clamp(max(socket_ * 0.9, max(beside * 0.6, under * 0.7)), 0.0, 1.0) * (1.0 - lip) * (1.0 - high);
		c *= 1.0 + much * (vec3(0.50, 0.46, 0.44) * high - vec3(0.32, 0.36, 0.36) * low);
		// The lips fuller in colour, not darker: darker they were gone.
		c = mix(c, c * vec3(1.34, 0.94, 0.98) + vec3(0.012, 0.003, 0.004), much * smoothstep(0.1, 0.7, lip));
	}
";

    /// <summary>
    /// The light's own reach at this pixel, evened out with its three neighbours. The engine softens a shadow with a few reads of its map, turned
    /// another way at each pixel; where they are few (the moon's, on Low) that is a grid of dots on cheeks and shirts. Four pixels together have read
    /// four times as many. (Written over ATTENUATION's uses in the people's light functions; a street's own shadow is not touched.)
    /// The sun and the moon only: every pixel goes through those in step. Lamps are gone through by the cell of the picture a pixel is in, so the one beside
    /// it may be at another lamp, and what differs between the two is then anything at all.
    /// </summary>
    public const string Calm = @"
	float calm = ATTENUATION;
	if (LIGHT_IS_DIRECTIONAL) {
		vec2 odd = mod(floor(FRAGCOORD.xy), 2.0) * 2.0 - vec2(1.0);
		calm -= 0.5 * dFdxFine(calm) * odd.x;
		calm -= 0.5 * dFdyFine(calm) * odd.y;
		calm = clamp(calm, 0.0, max(ATTENUATION, 1.0));
	}
";
    /// <summary>A light function that uses the evened light.</summary>
    public static string Calmed(string code)
    {
        int at = code.IndexOf("void light() {", System.StringComparison.Ordinal); if (at < 0) return code;
        int body = at + "void light() {".Length;
        return code[..body] + Calm + code[body..].Replace("ATTENUATION", "calm");
    }
}
