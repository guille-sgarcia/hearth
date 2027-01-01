using Godot;

namespace Hearth.Portraits;

/// <summary>
/// How a render becomes a picture drawn for the hoops: one pass that reads folds and outlines off the depth, and one that paints.
/// </summary>
static class ArtShaders
{
    /// <summary>Over the whole view of a second camera: r, where one thing ends in front of another; g, where a surface folds.</summary>
    public const string Lines = """
        shader_type spatial;
        render_mode unshaded, depth_test_disabled, cull_disabled, fog_disabled, shadows_disabled;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
        uniform sampler2D normal_texture : hint_normal_roughness_texture, filter_nearest, repeat_disable;
        void vertex() { POSITION = vec4(VERTEX.xy, 1.0, 1.0); }
        float far(vec2 uv, mat4 inv) { vec4 v = inv * vec4(uv * 2.0 - 1.0, texture(depth_texture, uv).r, 1.0); return min(-v.z / v.w, 9.0); }
        vec3 facing(vec2 uv) { return normalize(texture(normal_texture, uv).xyz * 2.0 - 1.0); }
        void fragment() {
            vec2 px = 1.6 / VIEWPORT_SIZE;
            float d = far(SCREEN_UV, INV_PROJECTION_MATRIX);
            float over = 0.0, fold = 0.0;
            vec3 n = facing(SCREEN_UV);
            for (int i = 0; i < 4; i++) {
                float a = float(i) * 0.7854;
                vec2 o = vec2(cos(a), sin(a)) * px;
                float l = far(SCREEN_UV + o, INV_PROJECTION_MATRIX), r = far(SCREEN_UV - o, INV_PROJECTION_MATRIX);
                over = max(over, smoothstep(0.007, 0.022, abs(l + r - 2.0 * d)));
                fold = max(fold, 1.0 - dot(facing(SCREEN_UV + o), facing(SCREEN_UV - o)));
            }
            float there = step(d, 8.0);
            ALBEDO = vec3(over, smoothstep(0.25, 0.9, fold) * there, there);
        }
        """;

    public const string Paint = """
        shader_type canvas_item;
        render_mode unshaded, blend_disabled;
        uniform sampler2D src : filter_linear, repeat_disable;
        uniform sampler2D lines : filter_linear, repeat_disable;
        // 0 the render itself, 1 gouache, 2 cut paper, 3 ink and wash.
        uniform int mode = 1;
        uniform vec3 wool = vec3(0.6, 0.2, 0.44);
        // The middle between the eyes, and how far the face reaches from there (parts of the picture).
        uniform vec3 face = vec3(0.5, 0.42, 0.16);
        // From where the light comes; how lit the backdrop is (a mood's).
        uniform float side = 1.0;
        uniform float air = 0.0;
        uniform float seed = 0.0;
        const float px = 1.0 / 512.0;
        const vec3 CREAM = vec3(0.949, 0.894, 0.792);
        const vec3 INK = vec3(0.176, 0.094, 0.13);

        float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21) + seed); p += dot(p, p + 45.32); return fract(p.x * p.y); }
        float noise(vec2 p) {
            vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
        }
        float cloud(vec2 p) { return noise(p) * 0.5 + noise(p * 2.03 + 7.1) * 0.3 + noise(p * 4.1 + 3.7) * 0.2; }
        float luma(vec3 c) { return dot(c, vec3(0.3, 0.59, 0.11)); }
        vec4 at(vec2 uv) { vec4 c = texture(src, uv); return vec4(c.a > 0.004 ? min(c.rgb / c.a, vec3(1.0)) : vec3(0.0), c.a); }

        // Kuwahara: every point takes the calmest patch beside it, which leaves flat strokes with clean edges.
        vec3 strokes(vec2 uv, float reach) {
            vec4 own = at(uv);
            vec3 sum = vec3(0.0); float all = 0.0;
            for (int k = 0; k < 8; k++) {
                vec3 m = own.rgb * own.a * 0.6, s = own.rgb * own.rgb * own.a * 0.6; float n = own.a * 0.6 + 0.0001;
                for (int r = 0; r < 6; r++) for (int j = 0; j < 3; j++) {
                    float a = (float(k) + (float(j) - 1.0) * 0.34) * 0.7854, d = (float(r) + 0.6) / 6.0;
                    vec4 c = at(uv + vec2(cos(a), sin(a)) * d * reach * px);
                    float g = c.a * exp(-1.6 * d * d);
                    m += c.rgb * g; s += c.rgb * c.rgb * g; n += g;
                }
                m /= n; s = abs(s / n - m * m);
                float w = min(n, 1.0) / (1.0 + pow((s.r + s.g + s.b) * 900.0, 3.0));
                sum += m * w; all += w;
            }
            return all > 0.00001 ? sum / all : own.rgb;
        }

        vec3 stepped(vec3 c, float count, float soft, float amount) {
            float l = max(luma(c), 0.01), t = l * count, f = fract(t);
            float q = (floor(t) + smoothstep(0.5 - soft, 0.5 + soft, f)) / count;
            return c * mix(1.0, max(q, 0.35 / count) / l, amount);
        }

        // How much somebody reaches out to here from within a ring of so many points.
        float grown(vec2 uv, float reach) {
            float a = texture(src, uv).a;
            for (int i = 0; i < 24; i++) { float t = float(i) * 0.2618; a = max(a, texture(src, uv + vec2(cos(t), sin(t)) * reach * px).a); }
            return a;
        }

        // Dark strokes where it is darker than round about: the lashes, the lips, the brows.
        float drawn(vec2 uv, float s) {
            float a = 0.0, b = 0.0, na = 0.0, nb = 0.0;
            for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) {
                vec2 o = vec2(float(x), float(y)); float d = dot(o, o);
                vec4 c = at(uv + o * s * px); float l = luma(c.rgb) * c.a + (1.0 - c.a);
                float ga = exp(-d / 2.0), gb = exp(-d / 9.0);
                a += l * ga; na += ga; b += l * gb; nb += gb;
            }
            return clamp((b / nb - a / na) * 9.0, 0.0, 1.0);
        }

        // The pen lines, thinner where they crowd (the ends of the hair).
        vec2 pens(vec2 uv) {
            vec2 l = texture(lines, uv).rg; float crowd = 0.0;
            for (int i = 0; i < 8; i++) { float t = float(i) * 0.7854; vec2 o = vec2(cos(t), sin(t)) * px; crowd += texture(lines, uv + o * 4.0).r + texture(lines, uv + o * 7.5).r; }
            return l * (1.0 - smoothstep(0.12, 0.42, crowd / 16.0) * 0.85);
        }

        void fragment() {
            vec2 uv = UV;
            vec4 raw = at(uv);
            vec2 from = uv - face.xy;
            float at_face = 1.0 - smoothstep(face.z * 0.75, face.z * 1.25, length(from * vec2(1.0, 0.82) - vec2(0.0, face.z * 0.25)));
            float paper = cloud(uv * 90.0) * 0.6 + noise(uv * 260.0) * 0.4 - 0.5;
            vec3 light = mix(wool, CREAM, 0.62 + air * 0.12), deep = mix(wool, INK, 0.12 - air * 0.1);
            if (mode == 0) { COLOR = vec4(mix(CREAM, raw.rgb, raw.a), 1.0); }
            else if (mode == 1) {
                // Gouache: flat brushwork, a soft dark contour of each colour's own, a lit disc behind.
                vec2 wob = (vec2(noise(uv * 38.0), noise(uv * 38.0 + 19.0)) - 0.5) * 2.6 * px;
                vec2 here = uv + wob * (1.0 - at_face * 0.8);
                vec3 c = strokes(here, mix(9.0, 3.4, at_face));
                c = stepped(c, 6.0, 0.24, 0.55);
                c = mix(c, mix(at(uv).rgb, c, 0.45), at_face * 0.8);
                float l = luma(c);
                c = mix(c * vec3(1.0, 0.9, 0.96) + vec3(0.03, 0.0, 0.025), c * vec3(1.05, 1.02, 0.95), smoothstep(0.2, 0.62, l));
                c = mix(vec3(luma(c)), c, 1.12);
                float edge = max(pens(here).r * 0.75, pens(here).g * 0.2);
                float a = smoothstep(0.35, 0.65, texture(src, here).a);
                float rim = grown(here, 2.4);
                vec3 line = mix(c * 0.38, INK, 0.35);
                c = mix(c, line, edge * 0.8);
                float disc = length(uv - vec2(0.5 + 0.05 * side, 0.47)) + (cloud(uv * 9.0) - 0.5) * 0.03;
                float brush = (cloud(vec2(uv.x * 5.0 + uv.y * 3.0, uv.y * 26.0)) - 0.5) * 0.10;
                vec3 ground = mix(light, deep, smoothstep(0.375, 0.385, disc)) * (1.0 + brush);
                ground = mix(ground, mix(deep, INK, 0.5), smoothstep(0.5, 1.0, rim) * 0.8);
                c = mix(c, c * 0.42, drawn(uv, 0.5) * at_face * 0.55);
                c = mix(ground, c, a);
                COLOR = vec4(c * (1.0 + paper * 0.07), 1.0);
            }
            else if (mode == 2) {
                // Cut paper: three tones to a colour, an edge of cream card, laid down on felt with a sewn ring.
                vec3 c = strokes(uv, mix(12.0, 3.6, at_face));
                c = mix(stepped(c, 4.5, 0.06, 0.75), mix(at(uv).rgb, stepped(c, 5.0, 0.2, 0.5), 0.55), at_face * 0.85);
                float dusk = 1.0 - smoothstep(0.2, 0.6, luma(c));
                c = mix(c * vec3(1.03, 1.01, 0.96), c * vec3(1.0, 0.9, 0.97) + vec3(0.025, 0.0, 0.02), dusk);
                c = mix(c, c * 0.42, drawn(uv, 0.5) * at_face * 0.6);
                c = mix(vec3(luma(c)), c, 1.2);
                float cut = pens(uv).r;
                float up = pens(uv + vec2(1.5 * side, 1.5) * px).r;
                c = mix(c, c * 0.62, cut * 0.75);
                c = mix(c, vec3(1.0, 0.97, 0.9), up * (1.0 - cut) * 0.28);
                float a = smoothstep(0.4, 0.6, texture(src, uv).a);
                float card = smoothstep(0.45, 0.55, grown(uv, 7.0));
                float shade = 0.0;
                for (int i = 0; i < 12; i++) { float t = float(i) * 0.5236; shade += grown(uv + (vec2(4.0 * side, -7.0) + vec2(cos(t), sin(t)) * 5.0) * px, 7.0) / 12.0; }
                float felt = (noise(uv * vec2(190.0, 60.0)) + noise(uv * vec2(60.0, 190.0)) - 1.0) * 0.10;
                float disc = length(uv - vec2(0.5));
                float turn = atan(uv.y - 0.5, uv.x - 0.5) * 7.0;
                vec3 ground = mix(mix(wool, CREAM, 0.42 + air * 0.12), deep, smoothstep(0.402, 0.406, disc)) * (1.0 + felt);
                float stitch = smoothstep(0.005, 0.003, abs(disc - 0.425)) * smoothstep(0.25, 0.4, abs(fract(turn) - 0.5) * 2.0);
                ground = mix(ground, CREAM, stitch * 0.9);
                ground *= 1.0 - shade * 0.38;
                vec3 board = CREAM * (1.0 + paper * 0.05);
                c = mix(mix(ground, board, card), c * (1.0 + paper * 0.05), a);
                COLOR = vec4(c, 1.0);
            }
            else {
                // Ink and wash: thin colour that pools at its edges, and a pen that presses and lifts.
                vec2 wob = (vec2(noise(uv * 26.0), noise(uv * 26.0 + 11.0)) - 0.5) * 4.0 * px;
                vec3 c = strokes(uv + wob * (1.0 - at_face * 0.7), mix(11.0, 4.0, at_face));
                c = stepped(c, 5.0, 0.12, 0.7);
                float l = luma(c);
                float pool = cloud(uv * 14.0) * 0.6 + cloud(uv * 40.0) * 0.4;
                vec3 wash = mix(CREAM * 1.03, c, clamp(0.80 + (0.5 - l) * 0.3 + (pool - 0.5) * 0.45, 0.0, 1.0));
                float press = 0.55 + 0.75 * noise(uv * 11.0);
                float pen = max(pens(uv + wob).r, pens(uv + wob).g * 0.3);
                float a = smoothstep(0.35, 0.65, texture(src, uv + wob * 0.6).a);
                float outer = smoothstep(0.3, 0.7, grown(uv + wob * 0.6, 1.4 + press)) * (1.0 - a);
                float ink = clamp(max(pen * press, max(drawn(uv, 0.62) * mix(0.55, 1.15, at_face), 0.0)) , 0.0, 1.0);
                float blot = length((uv - vec2(0.5, 0.52)) * vec2(1.0, 0.95)) + (cloud(uv * 6.0) - 0.5) * 0.13;
                float wet = 1.0 - smoothstep(0.40, 0.42, blot);
                vec3 tint = mix(wool, CREAM, 0.45 + air * 0.12 + (pool - 0.5) * 0.5);
                tint = mix(tint, wool * 0.95, smoothstep(0.375, 0.41, blot) * 0.6);
                vec3 ground = mix(CREAM, tint, wet);
                c = mix(ground, wash, a);
                c = mix(c, INK, max(ink * a, outer) * 0.92);
                COLOR = vec4(c * (1.0 + paper * 0.09), 1.0);
            }
        }
        """;
}
