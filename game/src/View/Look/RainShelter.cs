using Godot;

namespace Hearth.View;

/// <summary>
/// Where no drop, splash or flake is drawn: under a building's wall tops, and, while the cutaway has a house open, anywhere
/// between the eye and its rooms. (Drops falling in front of the open house were outdoors, but over a floor seen from
/// above they read as rain in the room.)
/// </summary>
public static class RainShelter
{
    /// <summary>GLSL: <c>under_cover(at, eye, margin)</c> is 1 for a particle not to draw.</summary>
    public const string Code = @"
uniform int count;
uniform vec4 rects[48];
uniform float tops[48];
// The open house's plan (x, z, far x, far z) and the heights its rooms are seen between; x > far x for none.
uniform vec4 open_plan = vec4(1.0, 1.0, 0.0, 0.0);
uniform vec2 open_rooms = vec2(0.0, 2.5);
bool within(vec2 p, vec4 r, float margin) {
	return p.x > r.x - margin && p.x < r.z + margin && p.y > r.y - margin && p.y < r.w + margin;
}
float under_cover(vec3 at, vec3 eye, float margin) {
	for (int i = 0; i < count; i++) {
		if (at.y < tops[i] && within(at.xz, rects[i], margin)) return 1.0;
	}
	if (open_plan.x < open_plan.z) {
		if (within(at.xz, open_plan, margin)) return 1.0;
		// Where the line of sight through it comes to the floor, and to the wall tops.
		vec3 ray = at - eye;
		if (ray.y < -0.01) {
			vec3 low = eye + ray * max((open_rooms.x - eye.y) / ray.y, 1.0);
			vec3 high = eye + ray * max((open_rooms.y - eye.y) / ray.y, 1.0);
			if (within(low.xz, open_plan, 0.0) || within(high.xz, open_plan, 0.0)) return 1.0;
		}
	}
	return 0.0;
}
";

    /// <summary>Tell a particle shader which house stands open (null for none).</summary>
    public static void Open(ShaderMaterial mat, LaneStructure? house, float top)
    {
        var plan = house?.Plan;
        mat.SetShaderParameter("open_plan", plan is { } r ? new Vector4(r.Position.X, r.Position.Y, r.End.X, r.End.Y) : new Vector4(1, 1, 0, 0));
        if (house != null) mat.SetShaderParameter("open_rooms", new Vector2(house.FloorTop, top));
    }
}
