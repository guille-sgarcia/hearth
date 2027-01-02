using Godot;

namespace Hearth.People.Surfaces;

/// <summary>Large motifs, laid on the cloth before it bends. Their dimensions
/// are relative to the cut, so children inherit the same pattern repeat.</summary>
internal static class Fabric
{
    public static void Cut(ShaderMaterial cloth, string name, Landmarks marks, string print, float hem, float sleeve)
    {
        if (!PlayLook.On) return;
        int panel = name switch
        {
            "tee" or "tank" => 1, "sweater" => 2, "hoodie" => 3, "dress" => 4,
            "shirt" => 5, "cardigan" => 6, "croptop" => 7, _ => 0
        };
        if (panel == 0) return;
        cloth.SetShaderParameter("panel", new Vector3(panel, marks.ShoulderY, marks.ChestHalf));
        cloth.SetShaderParameter("cuff", new Vector4(marks.Shoulder.X, marks.Shoulder.Y, marks.ArmAngle, sleeve));
        cloth.SetShaderParameter("trim", new Vector3(hem, marks.NeckBase.Z, marks.NeckRadius));
        Print(cloth, print);
    }

    public static void Print(ShaderMaterial cloth, string print)
    {
        if (PlayLook.On)
            cloth.SetShaderParameter("motif", print switch { "stripes" => 1, "dots" => 2, "heart" => 3, "star" => 4, _ => 0 });
    }

    public static string Uniforms => !PlayLook.On ? "" : @"
uniform vec3 panel = vec3(0.0);
uniform vec4 cuff = vec4(0.0);
uniform vec3 trim = vec3(0.0);
uniform int motif = 0;
";

    public static string Pattern => !PlayLook.On ? "" : @"
	if (panel.x > 0.0 && !band) {
		vec2 p = vec2(rest.x, panel.y - rest.y);
		float aa = clamp(length(fwidth(p)), 0.001, 0.025);
		float x = abs(p.x), y = p.y + 0.008 * sin(p.x * 19.0 + rest.z * 14.0);
		float mask = 0.0;
		vec3 accent = pal_accent;
		if (motif == 1) {
			float stripe = abs(fract(y / 0.075) - 0.5);
			mask = (1.0 - smoothstep(0.18 - aa*6.0, 0.18 + aa*6.0, stripe)) * smoothstep(0.07, 0.09, y);
		} else if (motif == 2) {
			// Wrap a whole number of repeats around the dress so a dot
			// stays round at the sides and closes across the back seam.
			vec2 dot_at = vec2(atan(p.x, rest.z) * 16.0 / TAU, y / 0.058);
			dot_at.x += 0.5 * mod(floor(dot_at.y), 2.0);
			mask = 1.0 - smoothstep(0.009 - aa*0.45, 0.009 + aa*0.45, length(fract(dot_at) - 0.5) * 0.058);
		} else if (motif >= 3 && rest.z > 0.0 && x < 0.16) {
			vec2 q = vec2(p.x, 0.16 - p.y) / 0.085;
			// Keep the badge on one side of a placket or open front.
			if (panel.x == 5.0 || panel.x == 6.0)
				q = vec2(p.x - 0.103, 0.125 - p.y) / 0.036;
			q.y -= 0.1;
			float d;
			if (motif == 3) {
				q.y -= 0.67 * sqrt(abs(q.x));
				d = length(q) - 0.85;
			} else {
				float a = mod(atan(q.x, q.y) + PI / 5.0, 2.0 * PI / 5.0) - PI / 5.0;
				d = length(q) * (cos(a) + 2.1 * abs(sin(a))) - 1.0;
			}
			mask = 1.0 - smoothstep(-aa*6.0, aa*6.0, d);
		} else if (panel.x == 2.0 && motif == 0) {
			// A stranded yoke: diamonds between two narrow rows of stitches.
			float v = y - 0.098 + 0.044 * smoothstep(0.0, panel.z, x);
			float u = abs(fract((p.x + rest.z * 0.48) / 0.064) - 0.5);
			float d = min(abs(abs(v) - 0.046) - 0.006, abs(v) + u * 0.075 - 0.031);
			mask = 1.0 - smoothstep(-aa*0.55, aa*0.55, d);
		} else if (panel.x == 3.0 && motif == 0) {
			mask = smoothstep(0.08, 0.088, y - 0.28*x) * (1.0 - smoothstep(0.168, 0.176, y - 0.28*x));
		}
		c = mix(c, accent, mask * 0.88 * smoothstep(0.2, 0.85, ink.x));
		// Keep high-contrast binding out of the vertex palette. Otherwise
		// the paint error keeps even a distant sleeve at portrait density.
		if (trim.x > 0.0) {
			float arm = dot(vec2(x - cuff.x, cuff.y - rest.y), vec2(sin(cuff.z), cos(cuff.z)));
			float sleeve = cuff.w > 0.0 ? smoothstep(panel.z, panel.z + 0.05, x) : 0.0;
			float hem = 1.0 - smoothstep(0.019 - aa, 0.019 + aa, rest.y - trim.x);
			// (No sleeve goes on past its cuff: a wide hip further down was dyed as one.)
			float wrist = smoothstep(cuff.w - 0.028 - aa, cuff.w - 0.028 + aa, arm) * (1.0 - smoothstep(cuff.w + 0.03, cuff.w + 0.05, arm));
			vec3 knit = pal_top * 0.57 + accent * 0.22;
			c = mix(c, pal_top * 0.62, hem * (1.0 - sleeve));
			c = mix(c, panel.x == 1.0 || panel.x == 5.0 ? accent : knit, wrist * sleeve);
			if (panel.x == 1.0 && cuff.w > 0.0) {
				vec3 neck = vec3(p.x, p.y + 0.058, rest.z - trim.y - 0.018);
				float d = length(neck / vec3(trim.z + 0.026, 0.058, trim.z + 0.030));
				c = mix(c, accent, 1.0 - smoothstep(1.24 - aa*9.0, 1.24 + aa*9.0, d));
			}
		}
		if ((panel.x == 5.0 || panel.x == 6.0) && rest.z > 0.0) {
			bool open = panel.x == 6.0;
			float offset = open ? 0.059 : 0.0;
			float edge = abs(x - offset);
			float band_w = open ? 0.013 : 0.009;
			c *= 0.74 + 0.26 * smoothstep(band_w - aa, band_w + aa, edge);
			float d = length(vec2(p.x + offset, mod(p.y + 0.023, 0.074) - 0.037));
			float button = 1.0 - smoothstep(0.009 - aa*0.5, 0.009 + aa*0.5, d);
			c = mix(c, accent, button * smoothstep(open ? 0.11 : 0.02, 0.135, p.y));
		}
		// Purl valleys are visible even when the individual fibres disappear.
		if (panel.x == 2.0 || panel.x >= 6.0) {
			float rib = (p.x + rest.z * 0.56) * 440.0 + sin(y * 620.0);
			c *= 1.0 + 0.10 * cos(rib) * (1.0 - smoothstep(0.002, 0.012, aa));
		}
	}
";
}
