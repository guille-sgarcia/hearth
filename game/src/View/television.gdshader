shader_type spatial;
render_mode specular_schlick_ggx;

instance uniform float tv_power = 0.0;
instance uniform vec4 tv_rect = vec4(0.0, 0.0, 1.0, 1.0);
instance uniform float tv_front = 0.0;
varying vec3 panel;

void vertex() {
    panel = vec3((VERTEX.xy - tv_rect.xy) / max(tv_rect.zw, vec2(0.001)) + 0.5, VERTEX.z - tv_front);
}

void fragment() {
    float rim = pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 3.0);
    ALBEDO = vec3(0.009, 0.018, 0.026) + rim * vec3(0.04, 0.055, 0.07);
    ROUGHNESS = 0.19;
    SPECULAR = 0.32;
    if (tv_power > 0.5 && panel.z > -0.004) {
        // The sun drifts behind two hills and a lake as the sky turns to dusk.
        vec2 p = panel.xy;
        float t = TIME * 0.28;
        float dusk = 0.5 + 0.5 * sin(t);
        vec3 sky = mix(vec3(0.12,0.5,0.75), vec3(0.48,0.17,0.32), dusk);
        vec3 image = mix(vec3(0.98,0.53,0.24), sky, smoothstep(0.24,0.94,p.y));
        float sun = distance((p - vec2(0.64 + 0.13*cos(t),0.69 - 0.22*dusk)) * vec2(1.85,1.0), vec2(0.0));
        image = mix(image, vec3(1.0,0.87,0.52), 1.0-smoothstep(0.105,0.12,sun));
        float ridge = 0.48 + 0.12*sin(6.0*p.x+t*0.25) + 0.04*cos(15.0*p.x);
        image = mix(vec3(0.10,0.25,0.32), image, smoothstep(ridge-0.01,ridge,p.y));
        float shore = 0.29 + 0.08*cos(9.0*p.x-t*0.4);
        image = mix(vec3(0.022,0.09,0.13), image, smoothstep(shore-0.01,shore,p.y));
        if (p.y < 0.2) image = sky * (0.49 + 0.12*sin(p.y* 90.0 + t + p.x*3.0));
        EMISSION = 0.82 * image;
    }
}
