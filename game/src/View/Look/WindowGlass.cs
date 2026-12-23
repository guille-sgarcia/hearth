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
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_schlick_ggx;
uniform float glow = 0.0;
uniform float wet = 0.0;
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
	// Seen from the street; from in the room (the eye within the lane's houses is above them) it is only clear.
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
	EMISSION = warm * lamp * light * glow;
	ALPHA = clamp(mix(0.42, 0.9, edge) + glow * 0.3 * lamp, 0.0, 0.94);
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

    public ShaderMaterial Of(StandardMaterial3D source) => _pane;

    /// <summary>0 by day, 1 in full night.</summary>
    public void SetGlow(float dark)
    {
        foreach (var mat in _made) mat.SetShaderParameter("glow", dark * 1.5f);
    }
}
