using System;
using System.Collections.Generic;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People.Surfaces;

/// <summary>
/// An eye in one mesh and one material: a ball whose front swells into a clear cornea. Under the cornea the iris lies
/// where a look bent by it lands, so it sits deep and shifts as the head turns; round it runs a dark ring that softens
/// into the white. The white is not white: pinker and darker toward the corners, veined, and shaded by the lids that
/// stand over it, whose edges are measured on this person's own face. A film of tears brightens the lower lid's edge.
/// </summary>
public static class EyeBall
{
    /// <summary>How far the cornea stands off the ball at its middle, as a share of its radius.</summary>
    const float Swell = 0.04f;

    static readonly Hearth.View.OneShader.Kept _shader = new(() => Hearth.View.OneShader.Of(Code));
    static Shader Shader => _shader.Value;

    /// <summary>One eye at the origin looking down +z: a node "Eye" with the turning "Ball" in it, its mesh "Iris".</summary>
    public static Node3D Make(Appearance look, ShapedPerson person, int side)
    {
        float r = person.EyeRadius;
        var eye = new Node3D { Name = "Eye" };
        var ball = new Node3D { Name = "Ball" };
        eye.AddChild(ball);
        var m = new ShaderMaterial { Shader = Shader };
        float reach = person.IrisReach;
        m.SetShaderParameter("radius", r);
        m.SetShaderParameter("iris", MathF.Sin(reach));
        m.SetShaderParameter("eye_map", SurfaceMaps.Iris);
        var (upper, lower, inner, outer) = Lids(person, side);
        m.SetShaderParameter("upper", upper);
        m.SetShaderParameter("lower", lower);
        m.SetShaderParameter("corners", new Vector2(inner, outer));
        m.SetShaderParameter("side", (float)side);
        // (Each eye its own turn of the pattern: two alike are a doll's.)
        m.SetShaderParameter("turn", side * 0.9f + person.EyeL.X * 700);
        SetIris(m, look.Eye);
        m.SetShaderParameter("drawn", Style.Of(0, 0.6f, 1));
        var skin = Hearth.Core.Sim.Look.LookPalette.Skin(look.Skin, look.LipColor, 0, look.Feminine, 0).Skin; m.SetShaderParameter("about", (skin.R + skin.G + skin.B) / 3);
        ball.AddChild(new MeshInstance3D { Name = "Iris", Mesh = Ball(r, reach), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return eye;
    }

    /// <summary>An eye colour: linear, a little less saturated than a swatch (an iris is threads over a dark ground).</summary>
    public static void SetIris(ShaderMaterial m, string hex)
    {
        var c = Hex.Linear(hex);
        float grey = c.R * 0.3f + c.G * 0.6f + c.B * 0.1f;
        m.SetShaderParameter("iris_color", new Vector3(c.R + (grey - c.R) * 0.12f, c.G + (grey - c.G) * 0.12f, c.B + (grey - c.B) * 0.12f));
    }

    /// <summary>Tell the eye which way it is turned (<see cref="Figure.Gaze"/>): the lids over it stay where they are.</summary>
    public static void Turn(Node3D ball, float x, float y)
    {
        if (ball.GetChildCount() > 0 && ball.GetChild(0) is MeshInstance3D { MaterialOverride: ShaderMaterial m }) m.SetShaderParameter("gaze", new Vector2(x, y));
    }

    /// <summary>
    /// The lids' edges as curves over this eye (metres from its middle, x outward): height = a + b x + c x². Fitted to the
    /// loop of vertices round the opening.
    /// </summary>
    static (Vector3 Upper, Vector3 Lower, float Inner, float Outer) Lids(ShapedPerson person, int side)
    {
        var P = person.Human.Positions; var marks = person.Human.Asset.Landmarks;
        var loop = marks.TryGetValue(side == 1 ? "eyeLoopL" : "eyeLoopR", out var l) ? l : marks[side == 1 ? "eyeLidL" : "eyeLidR"];
        var c = side == 1 ? person.EyeL : person.EyeR;
        var pts = new List<Vector2>();
        foreach (var v in loop) pts.Add(new Vector2((P[v * 3] - c.X) * side, P[v * 3 + 1] - c.Y));
        Vector2 inner = pts[0], outer = pts[0];
        foreach (var p in pts) { if (p.X < inner.X) inner = p; if (p.X > outer.X) outer = p; }
        float Line(float x) => inner.Y + (outer.Y - inner.Y) * (x - inner.X) / MathF.Max(1e-5f, outer.X - inner.X);
        Vector3 Fit(bool top)
        {
            // Least squares on 1, x, x².
            double n = 0, x1 = 0, x2 = 0, x3 = 0, x4 = 0, y0 = 0, y1 = 0, y2 = 0;
            foreach (var p in pts)
            {
                if ((p.Y >= Line(p.X)) != top && p != inner && p != outer) continue;
                double x = p.X * 1000, y = p.Y * 1000;
                n++; x1 += x; x2 += x * x; x3 += x * x * x; x4 += x * x * x * x; y0 += y; y1 += x * y; y2 += x * x * y;
            }
            double det = n * (x2 * x4 - x3 * x3) - x1 * (x1 * x4 - x3 * x2) + x2 * (x1 * x3 - x2 * x2);
            if (n < 3 || Math.Abs(det) < 1e-6) return new Vector3(top ? 0.004f : -0.004f, 0, 0);
            double a = (y0 * (x2 * x4 - x3 * x3) - x1 * (y1 * x4 - x3 * y2) + x2 * (y1 * x3 - x2 * y2)) / det;
            double b = (n * (y1 * x4 - y2 * x3) - y0 * (x1 * x4 - x3 * x2) + x2 * (x1 * y2 - y1 * x2)) / det;
            double q = (n * (x2 * y2 - x3 * y1) - x1 * (x1 * y2 - y1 * x2) + y0 * (x1 * x3 - x2 * x2)) / det;
            return new Vector3((float)(a / 1000), (float)b, (float)(q * 1000));
        }
        return (Fit(true), Fit(false), inner.X, outer.X);
    }

    static ArrayMesh Ball(float r, float reach)
    {
        const int around = 40;
        // Rings close together over the cornea and at its edge, further apart behind.
        float[] at = [0, 0.12f, 0.24f, 0.34f, 0.43f, 0.5f, 0.56f, 0.64f, 0.76f, 0.92f, 1.1f, 1.35f, 1.65f, 2.1f, 2.6f, MathF.PI];
        var v = new List<Vector3>(); var n = new List<Vector3>(); var index = new List<int>();
        float share = reach / 0.52f;
        foreach (float ring in at)
        {
            float a = ring < 0.6f ? ring * share : ring < 0.8f ? ring * (1 + share) / 2 : ring;
            float f = Math.Clamp(1 - a / (0.62f * share), 0, 1), stand = 1 + Swell * f * (2 - f);
            for (int i = 0; i <= around; i++)
            {
                float t = MathF.Tau * i / around;
                var d = new Vector3(MathF.Sin(a) * MathF.Cos(t), MathF.Sin(a) * MathF.Sin(t), MathF.Cos(a));
                v.Add(d * r * stand); n.Add(d);
            }
        }
        int w = around + 1;
        for (int j = 0; j + 1 < at.Length; j++)
            for (int i = 0; i < around; i++)
            {
                int a = j * w + i, b = a + w;
                index.Add(a); index.Add(a + 1); index.Add(b);
                index.Add(b); index.Add(a + 1); index.Add(b + 1);
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        arrays.Dispose();
        return mesh;
    }

    static string Code => FaceForm.Calmed(Written);
    const string Written = @"shader_type spatial;
uniform float radius = 0.012;
uniform vec3 iris_color = vec3(0.1, 0.06, 0.03);
// (A wide pupil: a small one in an even ring is a doll's stare.)
uniform float pupil = 0.43;
// How far from life it is drawn (Style): a clearer white, a brighter iris, a bigger glint.
uniform float drawn = 0.0;
// How light the skin about it is: the white beside it is no lamp.
uniform float about = 0.4;
uniform float turn = 0.0;
// 1 the person's left eye, -1 the right.
uniform float side = 1.0;
// Turned across and up (radians), under lids that do not turn: their edges as a + b x + c x², x outward from the eye's middle.
uniform vec2 gaze = vec2(0.0);
uniform vec3 upper = vec3(0.004, 0.0, 0.0);
uniform vec3 lower = vec3(-0.004, 0.0, 0.0);
uniform vec2 corners = vec2(-0.014, 0.014);
uniform sampler2D eye_map : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black;
// The iris's radius as a share of the ball's (a real one: about 6 of 12 mm).
uniform float iris = 0.5;
varying vec3 at;
varying vec3 look;
varying vec3 iris_n;
varying float clear_;
varying float wet;
" + ShaderParts.Gloss + @"
void vertex() {
	at = VERTEX / radius;
	look = (inverse(MODELVIEW_MATRIX) * vec4(0.0, 0.0, 0.0, 1.0)).xyz / radius - at;
}
void fragment() {
	vec3 d = normalize(at), v = normalize(look);
	float rho = d.z > 0.0 ? length(d.xy) : 1.0;
	// The cornea is a tighter ball than the eye: its sides turn away sooner.
	float dome = 1.0 - smoothstep(iris * 0.75, iris * 1.2, rho);
	vec3 n = normalize(vec3(d.xy * (1.0 + 0.55 * dome), d.z));

	// ---- where a look through the cornea lands on the iris, a disc behind it
	vec3 into = refract(-v, n, 1.0 / 1.336);
	float back = sqrt(1.0 - iris * iris) - 0.05, deep = max(at.z - back, 0.0) / max(-into.z, 0.25);
	vec2 q = (at.xy + into.xy * deep) / iris;
	float r = length(q);
	float ct = cos(turn), st = sin(turn);
	vec2 uv = mat2(vec2(ct, st), vec2(-st, ct)) * q;
	vec4 map = texture(eye_map, uv * 0.5 + 0.5);
	vec3 c = iris_color * (0.20 + 0.95 * map.r) * (1.0 - 0.6 * map.g);
	// Paler and warmer about the pupil, out to the ragged ring; darker again toward the edge.
	float inner = 1.0 - smoothstep(0.42, 0.58, r + (map.r - 0.5) * 0.08);
	c = mix(c, c * vec3(1.35, 1.08, 0.72) + vec3(0.018, 0.010, 0.002), inner * 0.75);
	c += iris_color * map.a * 0.35;
	// (The dark ring is what tells an iris from the white across a room: it is drawn as wide as a pixel sees it.)
	float far_ = smoothstep(0.02, 0.16, length(fwidth(q)));
	c *= mix(1.0, 0.07, smoothstep(0.80 - 0.16 * drawn - 0.14 * far_, 0.95, r));
	c *= smoothstep(pupil - 0.025, pupil + 0.035, r + (map.r - 0.5) * 0.02);
	c = c * (1.0 + 0.10 * drawn) * mix(1.35, 0.42, smoothstep(-0.75, 0.75, q.y)) + vec3(0.0015);

	// ---- the white: warm, pinker toward the corners, its veins gathered there
	float outward = smoothstep(0.55, 0.98, rho);
	vec3 white = mix(vec3(0.60, 0.545, 0.50), vec3(0.48, 0.30, 0.26), outward * 0.6);
	white = mix(white, mix(vec3(0.44, 0.395, 0.35), vec3(0.56, 0.515, 0.47), smoothstep(0.03, 0.35, about)), 0.8 * drawn); // (no lighter than that: beside a skin in the shade it glowed)
	float veins = texture(eye_map, d.xy * vec2(0.8, 0.55) + 0.31).b;
	white = mix(white, vec3(0.46, 0.10, 0.08), veins * (0.05 + 0.4 * outward) * (1.0 - drawn));
	// (The ring: iris and white run into each other over half a millimetre.)
	float edge = smoothstep(0.93, 1.05, r) * step(0.0, d.z);
	edge = d.z > 0.0 ? max(edge, smoothstep(iris * 1.02, iris * 1.14, rho)) : 1.0;
	white *= mix(vec3(0.55, 0.60, 0.68), vec3(1.0), smoothstep(iris * 0.98, iris * 1.32, rho));
	c = mix(c, white, edge);
	clear_ = 1.0 - edge;

	// ---- the lids over it
	vec3 p = at * radius;
	float cy = cos(-gaze.y), sy = sin(-gaze.y), cx = cos(gaze.x), sx = sin(gaze.x);
	p = vec3(p.x, cy * p.y - sy * p.z, sy * p.y + cy * p.z);
	p = vec3(cx * p.x + sx * p.z, p.y, cx * p.z - sx * p.x);
	float x = p.x * side, up = upper.x + upper.y * x + upper.z * x * x - p.y, down = p.y - lower.x - lower.y * x - lower.z * x * x;
	float s = radius / 0.012;
	float shade = mix(0.16, 1.0, smoothstep(-0.0006 * s, 0.0044 * s, up)) * mix(0.55, 1.0, smoothstep(-0.0004 * s, 0.0016 * s, down));
	shade *= smoothstep(-0.001, 0.0045 * s, x - corners.x) * 0.45 + 0.55;
	shade *= smoothstep(-0.001, 0.0055 * s, corners.y - x) * 0.5 + 0.5;
	shade = mix(shade, 1.0, 0.15 * drawn);
	c *= pow(vec3(shade), vec3(0.86, 1.0, 1.06));
	// Tears stand along the lower lid.
	float tear = (1.0 - smoothstep(0.0, 0.0007 * s, abs(down - 0.0004 * s))) * (1.0 - 0.9 * drawn);
	wet = smoothstep(0.0, 0.0012 * s, up);
	ALBEDO = c;
	vec3 lean = normalize(n + vec3(0.0, 0.9, 0.35) * tear * 0.8);
	mat3 turned = MODEL_NORMAL_MATRIX;
	NORMAL = normalize((VIEW_MATRIX * vec4(turned * lean, 0.0)).xyz);
	// The iris is a shallow bowl: light from one side gathers on the other.
	iris_n = normalize((VIEW_MATRIX * vec4(turned * normalize(vec3(-q * 0.55, 1.0)), 0.0)).xyz);
	ROUGHNESS = mix(0.07, 0.22, edge * (1.0 - tear));
	// (Little of the sky is on it: it lies in, under a brow. By a blue night that was all the light there was, and whites and brown eyes alike shone blue.)
	SPECULAR = 0.42 * mix(0.3, 1.0, wet) * shade;
	AO = shade * mix(0.8, 0.42, drawn);
	AO_LIGHT_AFFECT = 0.30;
}
void light() {
	float ndl = dot(NORMAL, LIGHT), open_ = mix(ATTENUATION, 1.0, LIGHT_IS_DIRECTIONAL ? 0.45 * drawn : 0.0);
	float white = pow(clamp((ndl + 0.35) / 1.35, 0.0, 1.0), 1.3), bowl = clamp((dot(iris_n, LIGHT) + 0.2) / 1.2, 0.0, 1.0);
	// (Of a coloured light the eye next to it keeps more of its own colour than its measure would.)
	vec3 own_light = mix(LIGHT_COLOR, vec3(dot(LIGHT_COLOR, vec3(0.333))) * vec3(1.06, 1.0, 0.92), 0.65 * drawn);
	DIFFUSE_LIGHT += mix(white, bowl * 1.25, clear_) * open_ * own_light / PI;
	vec3 h = normalize(LIGHT + VIEW);
	float ndh = max(dot(NORMAL, h), 0.0), ndv = max(dot(NORMAL, VIEW), 0.001), lit = max(ndl, 0.0);
	// The light mirrored in the wet: a small soft disc, as a lamp or a window has a size.
	// (A high sun would mirror behind the upper lid and leave the eye dull: its image is drawn down toward the middle.)
	vec3 low = normalize(normalize(LIGHT + VIEW * 0.7) + VIEW);
	float disc = smoothstep(0.9935 - 0.004 * drawn, 0.9962 - 0.002 * drawn, max(dot(NORMAL, low), 0.0)) * smoothstep(0.0, 0.1, ndl) * (0.55 + 0.5 * drawn) + hearth_glance(0.025, dot(VIEW, h)) * hearth_gloss(ndh, ndv, lit, 0.24) * lit * 0.7;
	SPECULAR_LIGHT += disc * open_ * LIGHT_COLOR * SPECULAR_AMOUNT * mix(0.15, 1.0, wet) * mix(0.35, 1.0, clear_);
}
";
}
