using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// The lane's window panes, all drawn with one material. By day a pane is dark and clear, taking the sky at a slant;
/// at night each is lit from within in its own shade of lamplight, brightest where the lamp hangs, with a curtain
/// drawn across some and a few rooms dark.
/// </summary>
public sealed class WindowGlass
{
    const string Code = @"
shader_type spatial;
// Omit direct lamp discs on the panes. Sky and probe reflections still
// use the smooth glass's SPECULAR and ROUGHNESS below.
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_disabled;
uniform float glow = 0.0;
uniform float wet = 0.0;
// The house standing open to the eye (x, z, far x, far z; x > far x for none): its panes are seen from in the room.
uniform vec4 open_plan = vec4(1.0, 1.0, 0.0, 0.0);
varying vec3 at;
varying vec3 face;
float hash(vec3 p) { p = fract(p * 0.1031); p += dot(p, p.zyx + 31.32); return fract((p.x + p.y) * p.z); }
void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	face = MODEL_NORMAL_MATRIX * NORMAL;
}
void fragment() {
	vec3 n = normalize(face);
	vec3 v = normalize(CAMERA_POSITION_WORLD - at);
	float slant = 1.0 - abs(dot(n, v));
	float edge = pow(slant, 4.0);
	ALBEDO = vec3(0.035, 0.05, 0.06);
	ROUGHNESS = 0.05;
	SPECULAR = 0.75;
	METALLIC = 0.0;
	// Which window of the lane this is: panes a couple of metres apart are different rooms.
	vec3 room = floor(vec3(at.x + 0.35, 0.0, at.z + 0.35) / vec3(2.4, 1.0, 2.4));
	float own = hash(room + 5.0);
	float lamp = own < 0.14 ? 0.12 : 0.65 + 0.5 * fract(own * 7.31);
	vec3 warm = mix(vec3(1.0, 0.50, 0.17), vec3(1.0, 0.68, 0.36), fract(own * 13.7));
	float up = clamp((at.y - 0.8) / 1.5, 0.0, 1.0);
	float along = abs(n.x) > abs(n.z) ? at.z : at.x;
	// A curtain's folds over the sides of some windows, the lamplight through it.
	float folds = 0.82 + 0.18 * sin(along * 46.0);
	float drawn = step(0.5, fract(own * 3.77));
	float light = mix(0.55 + 0.75 * up, 0.75 * folds, drawn);
	float lit = glow;
	if (open_plan.x < open_plan.z) {
		vec2 here = at.xz;
		vec2 past = at.xz - v.xz / max(length(v.xz), 0.001) * 0.6;
		bool mine = here.x > open_plan.x - 0.4 && here.x < open_plan.z + 0.4 && here.y > open_plan.y - 0.4 && here.y < open_plan.w + 0.4;
		bool out_there = past.x < open_plan.x || past.x > open_plan.z || past.y < open_plan.y || past.y > open_plan.w;
		// Looking out through it: the night, not the lamp behind one's back.
		if (mine && out_there) lit = 0.0;
	}
	EMISSION = warm * lamp * light * lit;
	ALPHA = clamp(mix(0.42, 0.9, edge) + lit * 0.3 * lamp, 0.0, 0.94);
}
";
    static readonly Shader Shader = new() { Code = Code };
    readonly List<ShaderMaterial> _made = new();
    readonly ShaderMaterial _pane;

    public WindowGlass()
    {
        _pane = new ShaderMaterial { Shader = Shader, ResourceName = "WindowGlass" };
        _made.Add(_pane);
    }

    public ShaderMaterial Pane => _pane;
    public ShaderMaterial Of(StandardMaterial3D source) => _pane;

    /// <summary>The house the cutaway has open (its plan), or null.</summary>
    public void Open(Rect2? plan)
    {
        if (plan == _open) return;
        _open = plan;
        _pane.SetShaderParameter("open_plan", plan is { } r ? new Vector4(r.Position.X, r.Position.Y, r.End.X, r.End.Y) : new Vector4(1, 1, 0, 0));
    }
    Rect2? _open;

    /// <summary>0 by day, 1 in full night.</summary>
    public void SetGlow(float dark)
    {
        foreach (var mat in _made) mat.SetShaderParameter("glow", dark * 1.5f);
    }
}
