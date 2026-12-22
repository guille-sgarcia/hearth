using Godot;

namespace Hearth.View;

/// <summary>
/// The sky dome as a Godot sky shader (a port of the web build's
/// <c>atmosphere.ts</c> sky): a gradient from the horizon's haze to the zenith,
/// the sun's disc and glow, one layer of drifting cloud that thickens and
/// darkens with the weather, and stars and a pale moon at night. The colours
/// follow <c>skyLook</c> in <c>src/sim/weather.ts</c>. The same shader lights the
/// scene's ambient and reflections (the radiance pass skips the stars).
/// </summary>
public sealed class LaneSky
{
    const string Code = """
shader_type sky;
render_mode use_debanding;

uniform vec3 zenith : source_color = vec3(0.47, 0.72, 0.9);
uniform vec3 horizon : source_color = vec3(0.95, 0.84, 0.75);
uniform vec3 sun_color : source_color = vec3(1.0, 0.96, 0.89);
uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform float brightness = 1.0;
uniform float night = 0.0;
uniform float cloud = 0.25;
uniform float cloud_dark = 0.0;
uniform vec2 drift = vec2(0.0);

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
float fbm(vec2 p) {
	float sum = 0.0;
	float amp = 0.5;
	mat2 turn = mat2(vec2(1.6, 1.2), vec2(-1.2, 1.6));
	for (int i = 0; i < 5; i++) {
		sum += amp * noise(p);
		p = turn * p;
		amp *= 0.5;
	}
	return sum;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	vec3 sun = normalize(sun_dir);
	vec3 moon = normalize(vec3(-sun.x, abs(sun.y) + 0.25, -sun.z));
	float up = dir.y;

	// The gradient: a soft bright band of haze along the horizon, the zenith colour overhead.
	float h = clamp(up, 0.0, 1.0);
	vec3 col = mix(horizon, zenith, pow(h, 0.5));
	float haze = exp(-max(up, 0.0) * 9.0);
	col = mix(col, horizon * 1.08, haze * 0.55);
	if (up < 0.0) col = mix(horizon, horizon * 0.78, clamp(-up * 3.0, 0.0, 1.0));

	// The sun: a disc, a tight bright glow, and a broad warm scatter round it (stronger low down).
	float cosSun = max(dot(dir, sun), 0.0);
	float sunUp = smoothstep(-0.08, 0.05, sun.y);
	float disc = smoothstep(0.99955, 0.99975, cosSun);
	float glow = pow(cosSun, 180.0) * 0.6 + pow(cosSun, 12.0) * 0.16;
	float low = 1.0 - smoothstep(0.0, 0.45, sun.y);
	float veil = 1.0 - cloud * 0.85;
	col += sun_color * (disc * 6.0 * veil + glow * (1.0 + low * 1.5)) * sunUp;
	col += sun_color * pow(cosSun, 3.0) * 0.08 * low * sunUp * (1.0 - h);

	// Night: stars over the dome, faded toward the horizon's glow, and a pale moon.
	if (!AT_CUBEMAP_PASS && night > 0.01 && up > 0.0) {
		vec2 cell = vec2(atan(dir.z, dir.x) * 140.0, asin(clamp(up, -1.0, 1.0)) * 140.0);
		vec2 id = floor(cell);
		float pick = hash12(id);
		float star = step(0.985, pick);
		vec2 at = fract(cell) - 0.5 - (vec2(hash12(id + 7.1), hash12(id + 3.7)) - 0.5) * 0.6;
		float point = smoothstep(0.22, 0.0, length(at));
		float twinkle = 0.65 + 0.35 * sin(TIME * (1.5 + pick * 4.0) + pick * 60.0);
		col += vec3(0.85, 0.9, 1.0) * star * point * twinkle * night * smoothstep(0.02, 0.35, up) * 1.6 * (1.0 - cloud);
	}
	float cosMoon = max(dot(dir, moon), 0.0);
	float moonDisc = smoothstep(0.99935, 0.9996, cosMoon);
	col += vec3(0.82, 0.86, 0.95) * (moonDisc * 1.6 * (1.0 - cloud * 0.8) + pow(cosMoon, 400.0) * 0.25 + pow(cosMoon, 24.0) * 0.04) * night;

	// Clouds: one layer overhead, seen in perspective, thinning to the horizon.
	if (cloud > 0.001 && up > 0.0) {
		vec2 uv = dir.xz / (up + 0.18) * 1.4 + drift;
		float shape = fbm(uv);
		float detail = fbm(uv * 3.1 - drift * 0.6);
		float d = shape * 0.75 + detail * 0.25;
		float cover = mix(0.72, 0.28, cloud);
		float amount = smoothstep(cover, cover + 0.22, d);
		float thick = smoothstep(cover, cover + 0.45, d);
		vec3 lit = mix(vec3(1.0), sun_color, 0.35) * (0.95 + 0.6 * pow(cosSun, 6.0) * sunUp);
		vec3 shade = mix(horizon, zenith, 0.35) * (0.82 - cloud_dark * 0.42);
		vec3 cl = mix(lit, shade, clamp(thick * (0.55 + cloud_dark * 0.6), 0.0, 1.0));
		cl = mix(cl, vec3(0.06, 0.07, 0.1) + horizon * 0.35, night);
		float fade = smoothstep(0.0, 0.2, up);
		col = mix(col, cl, amount * fade * mix(0.85, 0.97, cloud));
	}
	COLOR = col * brightness;
}
""";

    public ShaderMaterial Material { get; }
    Vector2 _drift;
    float _cloud = -1;
    float _cloudDark;

    public LaneSky()
    {
        Material = new ShaderMaterial { Shader = new Shader { Code = Code } };
    }

    static Color Hex(string hex) => new(hex);

    /// <summary>
    /// Colour the dome for this light and weather (the web build's <c>skyLook</c> colours),
    /// ease its clouds toward the weather and blow them along with the wind.
    /// </summary>
    /// <param name="sunDir">Toward the sun.</param>
    /// <param name="dark">0 by day, 1 in full night (<see cref="LampClock.Darkness"/>).</param>
    public void Update(Vector3 sunDir, float dark, WeatherKind kind, Color sunColor, Vector3 wind, float dt, float brightness)
    {
        var wet = kind is WeatherKind.Rain or WeatherKind.Storm;
        Color zenith, horizon;
        if (dark > 0.75f)
        {
            zenith = Hex(wet ? "#070b16" : kind == WeatherKind.Fog ? "#1c2636" : "#10182c");
            horizon = Hex(wet ? "#141822" : kind == WeatherKind.Fog ? "#3a4454" : "#243044");
        }
        else if (sunDir.Y < 0.15f)
        {
            zenith = Hex(wet ? "#3a4258" : kind == WeatherKind.Fog ? "#6d7c90" : "#5d7198");
            horizon = Hex(wet ? "#8a5a48" : kind == WeatherKind.Cloudy ? "#c4a090" : "#e48962");
        }
        else if (kind == WeatherKind.Storm) { zenith = Hex("#3e5168"); horizon = Hex("#8d847c"); }
        else if (wet) { zenith = Hex("#5d7288"); horizon = Hex("#b0a090"); }
        else if (kind == WeatherKind.Cloudy) { zenith = Hex("#7f96ab"); horizon = Hex("#d5dbe2"); }
        else if (kind == WeatherKind.Fog) { zenith = Hex("#c5d0d8"); horizon = Hex("#e7e4dc"); }
        else if (kind == WeatherKind.Snow) { zenith = Hex("#9aa8b6"); horizon = Hex("#e2e5e8"); }
        else
        {
            zenith = Hex("#79b7e6");
            horizon = Hex("#f2d7be").Lerp(Hex("#d5e6f4"), Mathf.Clamp(sunDir.Y, 0, 1));
        }
        var look = WeatherLook.Of(kind);
        var step = Mathf.Clamp(dt, 0, 0.25f);
        if (_cloud < 0)
        {
            _cloud = look.Cloud;
            _cloudDark = look.CloudDark;
        }
        var k = Mathf.Min(1, step * 0.4f);
        _cloud += (look.Cloud - _cloud) * k;
        _cloudDark += (look.CloudDark - _cloudDark) * k;
        Material.SetShaderParameter("zenith", zenith);
        Material.SetShaderParameter("horizon", horizon);
        Material.SetShaderParameter("sun_color", sunColor);
        Material.SetShaderParameter("sun_dir", sunDir);
        Material.SetShaderParameter("night", Mathf.SmoothStep(0.6f, 0.95f, dark));
        Material.SetShaderParameter("cloud", _cloud);
        Material.SetShaderParameter("cloud_dark", _cloudDark);
        Material.SetShaderParameter("brightness", brightness);
    }

    static readonly StringName DriftParam = "drift";

    /// <summary>Blow the clouds along (every frame; the light and colours follow a few times a second).</summary>
    public void Drift(Vector3 wind, float dt)
    {
        if (_cloud <= 0.001f) return;
        // High up the wind is stronger than at the street; in the layer's units a breeze is a slow drift.
        _drift -= new Vector2(wind.X, wind.Z) * Mathf.Clamp(dt, 0, 0.25f) * 0.0035f;
        Material.SetShaderParameter(DriftParam, _drift);
    }

    /// <summary>The horizon's colour right now, for the distance fog.</summary>
    public Color Horizon => (Color)Material.GetShaderParameter("horizon");
}
