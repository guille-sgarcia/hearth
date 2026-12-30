#[compute]
#version 450
// The picture small and blurred, for all the glass at once (Hud/Glass/Haze.cs): 0 a quarter of it with the colours it will have on
// the screen, 1 and 2 an eighth of that, blurred along and down.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D from;
layout(rgba8, set = 0, binding = 1) uniform restrict writeonly image2D to;

layout(push_constant, std430) uniform Params {
	ivec2 size;
	int pass_;
	float exposure;
	float contrast;
	float toe;
	float slope;
	float wide;
	float brightness;
	float adjust;
	float saturation;
	float none;
} params;

const float MIDDLE = 0.1841865;

// The engine's own AgX with its curve, and its picture adjustments: the glass has to show the colours that lie next to it.
vec3 shown(vec3 light) {
	const mat3 inset = mat3(0.544908137, 0.140440059, 0.088827412, 0.373779460, 0.754109599, 0.178877125, 0.081384977, 0.105433586, 0.732249999);
	const mat3 outset = mat3(1.964550960, -0.299322434, -0.164368338, -0.855858451, 1.326451074, -0.238224641, -0.108867108, -0.027084021, 1.402665347);
	vec3 x = max(inset * (max(light, vec3(0.0)) * params.exposure), vec3(0.0));
	vec3 s = x - MIDDLE;
	vec3 up = params.slope * s;
	s = up * (1.0 + s / params.wide) / (1.0 + up / (1.0 - MIDDLE)) + MIDDLE;
	vec3 t = pow(x, vec3(params.contrast));
	t = t / (t + params.toe);
	vec3 c = clamp(outset * mix(s, t, lessThan(x, vec3(MIDDLE))), vec3(0.0), vec3(1.0));
	c = mix(1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, c * 12.92, lessThan(c, vec3(0.0031308)));
	c = mix(vec3(0.5), c * params.brightness, params.adjust);
	return clamp(mix(vec3(dot(c, vec3(1.0 / 3.0))), c, params.saturation), vec3(0.0), vec3(1.0));
}

void main() {
	ivec2 at = ivec2(gl_GlobalInvocationID.xy);
	if (any(greaterThanEqual(at, params.size))) return;
	vec2 cell = 1.0 / vec2(params.size);
	vec2 uv = (vec2(at) + 0.5) * cell;
	vec3 sum = vec3(0.0);
	if (params.pass_ == 0) {
		for (int i = 0; i < 4; i++) sum += shown(textureLod(from, uv + (vec2(i & 1, i >> 1) - 0.5) * 0.5 * cell, 0.0).rgb);
		sum *= 0.25;
	} else {
		vec2 along = params.pass_ == 1 ? vec2(cell.x, 0.0) : vec2(0.0, cell.y);
		float all = 0.0;
		for (int i = -6; i <= 6; i++) {
			float w = exp(-float(i * i) / 15.0);
			sum += textureLod(from, uv + along * float(i), 0.0).rgb * w;
			all += w;
		}
		sum /= all;
	}
	imageStore(to, at, vec4(sum, 1.0));
}
