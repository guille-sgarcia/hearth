using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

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
uniform int home_count;
uniform vec4 homes[16];
uniform int awake = -1;
// The Bellows: big panes with a real room behind them.
uniform vec4 club = vec4(1.0, 1.0, 0.0, 0.0);
// The house standing open to the eye (x, z, far x, far z; x > far x for none): its panes are seen from in the room.
uniform vec4 open_plan = vec4(1.0, 1.0, 0.0, 0.0);
varying vec3 at;
varying vec3 face;
varying flat float occupied;
varying vec2 shade;
float hash(vec3 p) { p = fract(p * 0.1031); p += dot(p, p.zyx + 31.32); return fract((p.x + p.y) * p.z); }
void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	face = MODEL_NORMAL_MATRIX * NORMAL;
	// A batch can contain several buildings. Match the glass in world space,
	// once per vertex, reserving -1 for workplaces.
	occupied = -1.0;
	for (int i = 0; i < home_count; i++) {
		vec4 h = homes[i];
		if (all(greaterThan(at.xz, h.xy)) && all(lessThan(at.xz, h.zw))) {
			occupied = float((awake >> i) & 1);
			break;
		}
	}
	if (all(greaterThan(at.xz, club.xy)) && all(lessThan(at.xz, club.zw))) occupied = -2.0;
	// No UVs on these panes. Interpolate the colour and strength across
	// the glass instead of cutting a window in two at a grid boundary.
	shade = 0.5 + 0.5 * sin(vec2(dot(at.xz, vec2(1.71, 1.26)), dot(at.xz, vec2(2.25, -1.81))));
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
	float lit = glow;
	if (open_plan.x < open_plan.z) {
		vec2 here = at.xz;
		vec2 past = at.xz - v.xz / max(length(v.xz), 0.001) * 0.6;
		bool mine = here.x > open_plan.x - 0.4 && here.x < open_plan.z + 0.4 && here.y > open_plan.y - 0.4 && here.y < open_plan.w + 0.4;
		bool out_there = past.x < open_plan.x || past.x > open_plan.z || past.y < open_plan.y || past.y > open_plan.w;
		// Looking out through it: the night, not the lamp behind one's back.
		if (mine && out_there) lit = 0.0;
	}
	float alpha = mix(0.42, 0.9, edge);
	float along = abs(n.x) > abs(n.z) ? at.z : at.x;
	if (occupied == 0.0) {
		// Close the curtains over any lamps still running in an empty room.
		alpha = mix(alpha, 0.96, lit);
	} else if (lit > 0.0 && occupied > 0.0) {
		// The lower sash is in shadow. The folds of the curtain open out
		// towards the sill, with a little of the actual room visible behind.
		float up = smoothstep(0.95, 1.98, at.y);
		float fold = sin(along * 34.0 + 1.5 * up);
		float cloth = smoothstep(0.05, 0.65, sin(along * 5.3 + 0.52 * up) + 0.3 * fold);
		float light = (0.13 + 0.64 * shade.x) * (0.29 + 1.65 * up) * (1.0 - cloth * (0.46 + 0.13 * fold));
		vec3 warm = mix(vec3(1.0, 0.43, 0.085), vec3(1.0, 0.61, 0.21), shade.y);
		EMISSION = warm * light * lit;
		alpha = mix(alpha, max(alpha, 0.66 + 0.14 * cloth), lit);
	} else if (lit > 0.0 && occupied < -1.5) {
		// Near by, the room itself is seen, under a glow that hangs from the ceiling. Further off nothing in it is
		// drawn: then the glass is fuller and has the machines and people on it as soft dark shapes.
		float far = smoothstep(24.0, 36.0, distance(CAMERA_POSITION_WORLD, at));
		float up = smoothstep(0.7, 2.7, at.y);
		float tall = 1.25 + 0.3 * sin(along * 2.3) + 0.22 * sin(along * 5.1 + 1.0);
		float shape = (1.0 - smoothstep(tall - 0.12, tall + 0.12, at.y)) * smoothstep(-0.2, 0.35, sin(along * 3.7 + 0.6));
		vec3 warm = mix(vec3(1.0, 0.50, 0.17), vec3(1.0, 0.70, 0.40), up);
		EMISSION = warm * lit * mix(0.10 + 0.55 * up, (0.35 + 0.75 * up) * (1.0 - 0.7 * shape), far);
		alpha = mix(alpha, max(edge, mix(0.34, 0.86, far)), lit);
	} else if (lit > 0.0) {
		vec3 room = floor(vec3(at.x + 0.35, 0.0, at.z + 0.35) / 2.4);
		float own = hash(room + 5.0);
		float lamp = own < 0.14 ? 0.12 : 0.65 + 0.5 * fract(own * 7.31);
		vec3 warm = mix(vec3(1.0, 0.50, 0.17), vec3(1.0, 0.68, 0.36), fract(own * 13.7));
		float up = clamp((at.y - 0.8) / 1.5, 0.0, 1.0);
		float folds = 0.82 + 0.18 * sin(along * 46.0);
		float light = mix(0.55 + 0.75 * up, 0.75 * folds, step(0.5, fract(own * 3.77)));
		EMISSION = warm * lamp * light * lit * 1.5;
		alpha = min(0.94, alpha + lit * 0.45 * lamp);
	}
	ALPHA = alpha;
}
";
    static readonly Shader Shader = new() { Code = Code };
    readonly List<LaneStructure> _homes = new();
    int _awake = -1;
    readonly ShaderMaterial _pane;

    public WindowGlass(LaneIndex lane)
    {
        _pane = new ShaderMaterial { Shader = Shader, ResourceName = "WindowGlass" };
        var plans = new Vector4[16];
        foreach (var s in lane.Structures.Values)
        {
            if (s.Id == Club.ID && s.Plan.Size != Vector2.Zero)
            {
                var around = s.Plan.Grow(0.4f);
                _pane.SetShaderParameter("club", new Vector4(around.Position.X, around.Position.Y, around.End.X, around.End.Y));
            }
            if (_homes.Count == plans.Length) continue;
            if (s.Kind != StructureKind.House || s.Plan.Size == Vector2.Zero) continue;
            var r = s.Plan.Grow(0.4f);
            plans[_homes.Count] = new Vector4(r.Position.X, r.Position.Y, r.End.X, r.End.Y);
            _homes.Add(s);
        }
        _pane.SetShaderParameter("homes", plans);
        _pane.SetShaderParameter("home_count", _homes.Count);
    }

    // The sim, not the camera's cast or the household roster: visitors count too.
    public void Occupancy(SimSnapshot snap)
    {
        int awake = 0;
        void Mark(double x, double z)
        {
            for (int i = 0; i < _homes.Count; i++)
                if (_homes[i].Contains((float)x, (float)z)) { awake |= 1 << i; return; }
        }
        // Reclining can mean homework or relaxing. The verb tells us it's a nap.
        foreach (var a in snap.Agents)
            if (a.Verb != "sleep" && a.Clip is not ("sleep" or "nap")) Mark(a.X, a.Z);
        foreach (var child in snap.Infants)
        {
            if (child.Asleep || child.HeldBy != null) continue;
            if (!child.Swaddled) Mark(child.X, child.Z);
            else if (child.CotId != null)
                foreach (var obj in snap.Objects)
                    if (obj.Id == child.CotId) { Mark(obj.X, obj.Z); break; }
        }
        if (_awake == awake) return;
        _awake = awake;
        _pane.SetShaderParameter("awake", awake);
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
        _pane.SetShaderParameter("glow", dark);
    }
}
