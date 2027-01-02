using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// The sky dome as a Godot sky shader: a gradient from the horizon's haze to the
/// zenith that burns on the sun's side at dawn and dusk, the sun's disc and glow,
/// heaped cloud lit from the sun and thickening with the weather, high wisps, and
/// stars and a moon at night. Its colours come from <see cref="SkyLight"/>. The same
/// shader lights the scene's ambient and reflections (that pass draws no stars and
/// plainer cloud).
/// </summary>
public sealed class LaneSky
{
    const string Code = """
shader_type sky;
render_mode use_debanding, use_half_res_pass;

// What moves with the hour and the wind is global: the engine takes any change to a sky's own material, or a look at TIME, as
// reason to filter its light and reflections anew, and a frame's worth of that work was done every frame for ever.
global uniform vec3 sky_zenith;
global uniform vec3 sky_horizon;
// The horizon on the sun's side: the band that burns at dawn and dusk.
global uniform vec3 sky_sunward;
global uniform vec3 sky_sun_color;
global uniform vec3 sky_sun_dir;
global uniform vec3 sky_moon_dir;
// The cloud's lit side and its underside.
global uniform vec3 sky_cloud_lit;
global uniform vec3 sky_cloud_shade;
global uniform float sky_night;
global uniform float sky_cloud;
global uniform vec2 sky_drift;
global uniform float sky_clock;
uniform float detail = 2.0;
// Counted up when the light is due again (SkyRefresh).
uniform float sky_turn = 0.0;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}
float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash12(i), hash12(i + vec2(1.0, 0.0)), u.x),
			mix(hash12(i + vec2(0.0, 1.0)), hash12(i + vec2(1.0, 1.0)), u.x), u.y);
}
float fbm(vec2 p, int octaves) {
	float sum = 0.0;
	float amp = 0.5;
	mat2 turn = mat2(vec2(1.6, 1.2), vec2(-1.2, 1.6));
	for (int i = 0; i < octaves; i++) {
		sum += amp * noise(p);
		p = turn * p;
		amp *= 0.5;
	}
	return sum / (1.0 - amp * 2.0 + 0.0001);
}
// How much cloud stands over a place on the layer, before it is cut to its cover.
float heap(vec2 uv, int octaves) {
	float big = noise(uv * 0.55 + 3.7);
	return fbm(uv, octaves) * 0.72 + big * 0.28;
}

// The clouds alone, and how much they hide (alpha). They are soft, so they are drawn at half the width and height of the rest: a
// quarter of the work.
vec4 clouds(vec3 dir, vec3 sun, vec3 low, bool lighting) {
	vec4 over = vec4(low, 0.0);
	float up = dir.y;
	float cosSun = max(dot(dir, sun), 0.0);
	float up_yet = smoothstep(-0.06, 0.03, sun.y);
	// High thin ice cloud, combed by the wind.
	if (detail > 0.5 && !lighting) {
		vec2 uv = dir.xz / (up + 0.12) * vec2(0.9, 2.3) + sky_drift * 0.4;
		float wisp = smoothstep(0.52, 0.95, fbm(uv + noise(uv * 0.7) * 0.9, 4)) * smoothstep(0.02, 0.3, up);
		over = vec4(sky_cloud_lit, wisp * 0.34 * (1.0 - sky_night * 0.8));
	}
	// Heaped cloud, seen in perspective: bright where it faces the sun, blue-grey below.
	if (sky_cloud > 0.001) {
		int octaves = lighting ? 3 : detail > 1.5 ? 6 : detail > 0.5 ? 5 : 4;
		vec2 uv = dir.xz / (up + 0.16) * 1.25 + sky_drift;
		float d = heap(uv, octaves);
		float cover = mix(0.66, 0.24, sky_cloud);
		float amount = smoothstep(cover, cover + mix(0.10, 0.22, sky_cloud), d);
		if (amount > 0.0) {
			float thick = smoothstep(cover, cover + 0.34, d);
			float shade = thick * 0.75;
			if (detail > 0.5 && !lighting) {
				// A step toward the sun: thinner there, and this side of the heap is lit.
				vec2 step_to = (sun.xz * step(0.0, sun.y) + sky_moon_dir.xz * step(sun.y, 0.0)) * 0.16;
				shade = clamp(0.42 + (heap(uv + step_to, max(octaves - 2, 3)) - d) * 3.4 + thick * 0.35, 0.0, 1.0);
			}
			vec3 cl = mix(sky_cloud_lit, sky_cloud_shade, shade);
			cl += sky_sun_color * pow(cosSun, 10.0) * (1.0 - thick) * 0.5 * up_yet * (1.0 - sky_cloud * 0.8);
			// Far cloud goes into the haze with everything else.
			cl = mix(low, cl, smoothstep(-0.04, 0.20, up) * 0.65 + 0.35);
			amount *= smoothstep(0.0, 0.05, up) * mix(0.92, 0.98, sky_cloud);
			float all = amount + over.a * (1.0 - amount);
			over = vec4((cl * amount + over.rgb * over.a * (1.0 - amount)) / max(all, 0.0001), all);
		}
	}
	return over;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	vec3 sun = normalize(sky_sun_dir);
	float up = dir.y;
	float h = clamp(up, 0.0, 1.0);
	float cosSun = max(dot(dir, sun), 0.0);
	vec2 flat_dir = normalize(dir.xz + vec2(0.0001));
	vec2 flat_sun = normalize(sun.xz + vec2(0.0001));
	float toward = 0.5 + 0.5 * dot(flat_dir, flat_sun);

	// The gradient: haze along the horizon, warmer toward the sun, deepening overhead.
	vec3 low = mix(sky_horizon, sky_sunward, toward * toward);
	if (AT_HALF_RES_PASS) {
		vec4 over = up > 0.0 ? clouds(dir, sun, low, AT_CUBEMAP_PASS) : vec4(low, 0.0);
		COLOR = over.rgb;
		ALPHA = over.a;
	} else {
	vec3 col = mix(low, sky_zenith, 1.0 - exp(-h * 3.4));
	if (up < 0.0) col = low * mix(1.0, 0.7, clamp(-up * 2.0, 0.0, 1.0));

	// The sun: a disc, a bright glow round it, and a broad scatter.
	float up_yet = smoothstep(-0.06, 0.03, sun.y);
	float veil = 1.0 - sky_cloud * 0.9;
	float disc = smoothstep(0.99945, 0.99972, cosSun);
	col += sky_sun_color * (disc * 14.0 + pow(cosSun, 700.0) * 1.6 + pow(cosSun, 60.0) * 0.22 + pow(cosSun, 8.0) * 0.10) * veil * up_yet * smoothstep(-0.02, 0.01, up);

	// Night: stars, and a moon with a soft ring.
	if (sky_night > 0.01) {
		vec3 moon = normalize(sky_moon_dir);
		float cosMoon = max(dot(dir, moon), 0.0);
		vec3 pale = vec3(0.80, 0.87, 1.0);
		if (!AT_CUBEMAP_PASS && up > 0.0) {
			vec2 cell = vec2(atan(dir.z, dir.x) * 140.0, asin(clamp(up, -1.0, 1.0)) * 140.0);
			vec2 id = floor(cell);
			float pick = hash12(id);
			vec2 at = fract(cell) - 0.5 - (vec2(hash12(id + 7.1), hash12(id + 3.7)) - 0.5) * 0.6;
			float point = step(0.983, pick) * smoothstep(0.20, 0.0, length(at) * vec2(1.0).x);
			float twinkle = 0.65 + 0.35 * sin(sky_clock * (1.5 + pick * 4.0) + pick * 60.0);
			col += mix(pale, vec3(1.0, 0.86, 0.7), step(0.996, pick)) * point * twinkle * sky_night * smoothstep(0.03, 0.4, up) * 0.9 * (1.0 - sky_cloud);
			// The seas on the moon's face.
			float face = smoothstep(0.99925, 0.9995, cosMoon);
			col += pale * face * (1.1 + 0.5 * noise((dir.xz - moon.xz) * 130.0)) * sky_night * (1.0 - sky_cloud * 0.85);
		}
		col += pale * (pow(cosMoon, 300.0) * 0.10 + pow(cosMoon, 20.0) * 0.012) * sky_night * (1.0 - sky_cloud * 0.6);
	}

	if (up > 0.0) {
		vec4 cover = HALF_RES_COLOR;
		col = mix(col, cover.rgb, cover.a);
	}
	// What the sky lends the shade: near white, for grass and brick throw their own warm light back up. Lit by the full blue, every
	// wall out of the sun, and every room with its roof off, went the colour of ice.
	if (AT_CUBEMAP_PASS) {
		float light = dot(col, vec3(0.25, 0.6, 0.15));
		col = mix(col, light * vec3(1.06, 1.0, 0.92), mix(0.62, 0.35, sky_night));
	}
	COLOR = col;
	}
}
""";

    public ShaderMaterial Material { get; }
    readonly SkyRefresh _refresh = new();
    Vector2 _drift;
    float _cloud = -1, _clock;
    int _turn;

    static readonly StringName Zenith = "sky_zenith", Horizon = "sky_horizon", Sunward = "sky_sunward", SunColour = "sky_sun_color", SunDir = "sky_sun_dir", MoonDir = "sky_moon_dir",
        CloudLit = "sky_cloud_lit", CloudShade = "sky_cloud_shade", Night = "sky_night", Cloud = "sky_cloud", DriftBy = "sky_drift", Clock = "sky_clock", Turn = "sky_turn";
    static bool _known;

    public LaneSky()
    {
        // (Before the shader: it does not compile without them. They are the engine's for as long as it runs.)
        if (!_known)
        {
            foreach (var name in new[] { Zenith, Horizon, Sunward, SunColour, SunDir, MoonDir, CloudLit, CloudShade })
                RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Up);
            foreach (var name in new[] { Night, Cloud, Clock })
                RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Float, 0f);
            RenderingServer.GlobalShaderParameterAdd(DriftBy, RenderingServer.GlobalShaderParameterType.Vec2, Vector2.Zero);
            _known = true;
        }
        Material = FinishShader.Keep(new ShaderMaterial { Shader = Hearth.View.OneShader.Of(Code) });
    }

    static Vector3 V(Color c) => new(c.R, c.G, c.B);

    /// <summary>
    /// Colour the dome for this light (<see cref="SkyLight"/>), and ease its clouds toward the weather's. True when what the sky
    /// lends the scene is done again too.
    /// </summary>
    public bool Update(in SkyLight light, Vector3 sunDir, Vector3 moonDir, WeatherKind kind, float dt)
    {
        var look = WeatherLook.Of(kind);
        _cloud = _cloud < 0 ? look.Cloud : _cloud + (look.Cloud - _cloud) * Mathf.Min(1, Mathf.Clamp(dt, 0, 0.25f) * 0.4f);
        var (zenith, horizon, sunward, sun, lit, shade) = (V(light.Zenith), V(light.Horizon), V(light.Sunward), V(light.Sun), V(light.CloudLit), V(light.CloudShade));
        RenderingServer.GlobalShaderParameterSet(Zenith, zenith);
        RenderingServer.GlobalShaderParameterSet(Horizon, horizon);
        RenderingServer.GlobalShaderParameterSet(Sunward, sunward);
        RenderingServer.GlobalShaderParameterSet(SunColour, sun);
        RenderingServer.GlobalShaderParameterSet(CloudLit, lit);
        RenderingServer.GlobalShaderParameterSet(CloudShade, shade);
        RenderingServer.GlobalShaderParameterSet(SunDir, sunDir);
        RenderingServer.GlobalShaderParameterSet(MoonDir, moonDir);
        RenderingServer.GlobalShaderParameterSet(Night, light.Night);
        RenderingServer.GlobalShaderParameterSet(Cloud, _cloud);
        if (!_refresh.Due(
            [zenith.X, zenith.Y, zenith.Z, horizon.X, horizon.Y, horizon.Z, sunward.X, sunward.Y, sunward.Z, sun.X, sun.Y, sun.Z, lit.X, lit.Y, lit.Z, shade.X, shade.Y, shade.Z],
            [sunDir.X, sunDir.Y, sunDir.Z, moonDir.X, moonDir.Y, moonDir.Z], [light.Night, _cloud], [_drift.X, _drift.Y])) return false;
        _turn = (_turn + 1) % 1024;
        Material.SetShaderParameter(Turn, (float)_turn);
        return true;
    }

    /// <summary>Take on the weather's clouds at once.</summary>
    public void Settle()
    {
        _cloud = -1;
        _refresh.Forget();
    }

    /// <summary>Blow the clouds along and let the stars twinkle (every frame; the light and colours follow a few times a second).</summary>
    public void Drift(Vector3 wind, float dt)
    {
        _clock = (_clock + dt) % 3600;
        RenderingServer.GlobalShaderParameterSet(Clock, _clock);
        if (_cloud <= 0.001f) return;
        // High up the wind is stronger than at the street; in the layer's units a breeze is a slow drift.
        _drift -= new Vector2(wind.X, wind.Z) * Mathf.Clamp(dt, 0, 0.25f) * 0.0035f;
        RenderingServer.GlobalShaderParameterSet(DriftBy, _drift);
    }
}
