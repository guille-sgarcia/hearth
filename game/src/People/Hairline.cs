using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// Where hair starts on a head: a line round it that arches over the forehead, draws back at the temples, comes down
/// before the ear, passes over it and runs down behind it to the nape. The hair's volume thins to nothing at it, its
/// locks root behind it, and the skin's shader shows the roots through the scalp along it (<see cref="Shader"/>).
/// Heights and the angle round the head are in head space (<see cref="Pivot"/> is its origin; 0 is straight ahead).
/// </summary>
public readonly struct Hairline
{
    /// <summary>The top of the neck (body metres), and how far behind it the middle of the skull is.</summary>
    public readonly Vector3 Pivot;
    public readonly float Cz;
    /// <summary>Heights over the pivot: the forehead's, how much further back the temples go, the sideburn's end, over the ear, the nape.</summary>
    public readonly float Front, Recess, Side, Over, Nape;
    readonly bool _fade;

    public Hairline(ShapedPerson person)
    {
        var look = person.Look; bool fem = look.Feminine;
        var eye = (person.EyeL + person.EyeR) / 2;
        Pivot = new Vector3(0, eye.Y - 0.1f, eye.Z - (fem ? 0.0467f : 0.0448f));
        // The skull's middle, from its front and its back at the forehead's height.
        var P = person.Human.Positions; int n = person.Human.Asset.Welded;
        float front = float.MinValue, back = float.MaxValue;
        for (int v = 0; v < n; v++)
        {
            float y = P[v * 3 + 1] - Pivot.Y;
            if (MathF.Abs(P[v * 3]) > 0.012f || y < 0.118f || y > 0.145f) continue;
            front = MathF.Max(front, P[v * 3 + 2]); back = MathF.Min(back, P[v * 3 + 2]);
        }
        Cz = front > back ? (front + back) / 2 - Pivot.Z : -0.03f;
        float eyeY = 0.1f;
        float big = Style.Head;
        Front = eyeY + (fem ? 0.056f : 0.059f) * big + Style.Of(0, 0.003f, 0.004f);
        Recess = fem ? 0.002f : 0.009f;
        _fade = PlayLook.On && look.Hair == "buzz";
        if (PlayLook.On) Recess = look.Hair switch { "buzz" => 0.004f, "sidepart" => 0.005f, "crop" => 0.003f, _ => Recess };
        Side = eyeY + (fem ? 0.010f : -0.014f);
        if (_fade) Side = eyeY + 0.003f;
        // (Everyone's own: a little higher or lower on the forehead, further back at the temples or hardly. By their face, so always theirs.)
        uint own = 2166136261; foreach (char c in look.Text(Hearth.Core.Sim.Look.Heads.KEY) ?? "") own = (own ^ c) * 16777619;
        own ^= own >> 15; own *= 2246822519; own ^= own >> 13;
        Front += 0.0045f * ((own % 97) / 96f - 0.5f) - 0.0035f;
        Recess *= 0.5f + (own >> 8) % 89 / 88f; if (!fem) Recess += 0.0045f * SkinRelief.Age(look);
        Over = eyeY + 0.008f;
        Nape = eyeY - 0.078f;
    }

    static float Ease(float lo, float hi, float v)
    {
        float t = Math.Clamp((v - lo) / (hi - lo), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The line's height at an angle from straight ahead (either way round).</summary>
    public float Height(float a)
    {
        float bump = (a - 0.62f) / 0.2f;
        float h = Front - 0.004f * a * a + Recess * MathF.Exp(-bump * bump);
        if (PlayLook.On)
        {
            float peak = MathF.Exp(-a * a / 0.045f);
            h -= (0.003f + Recess) * peak + 0.0015f * MathF.Sin(12 * a) * (1 - Ease(0.35f, 0.7f, a));
        }
        // (Round the forehead's corner on a sculpted head: a quick step there was the edge of a helmet.)
        h += (Side - h) * (_fade ? Ease(0.27f, 1.35f, a) : Ease(0.36f, 1.22f, a));
        h += (Over - h) * Ease(1.36f, 1.5f, a);
        return h + (Nape - h) * Ease(1.68f, 2.06f, a);
    }

    /// <summary>How far inside the hair a point near the scalp is, metres (below 0 outside it), in head space.</summary>
    public float Inside(float x, float y, float z)
    {
        float a = MathF.Abs(MathF.Atan2(x, z - Cz));
        float slope = (Height(a + 0.02f) - Height(a - 0.02f)) / 0.04f / 0.085f;
        // (Well above a steep piece of the line the nearest of it is elsewhere: measured across the slope there, the hair behind an ear had a bare notch.)
        float d = y - Height(a), near = MathF.Exp(-d * d / 0.0009f);
        return d / MathF.Sqrt(1 + slope * slope * near);
    }

    /// <summary>The line as the shader takes it: its origin's height and depth, the forehead, the temples; the sideburn, the ear, the nape, how much hair shows.</summary>
    public (Vector4 A, Vector4 B) Packed(float much) => (new Vector4(Pivot.Y, Pivot.Z + Cz, Front, Recess), new Vector4(Side, Over, Nape, much));

    /// <summary>The same line in shader code: <c>hairline(rest)</c> is <see cref="Inside"/> at a body position.</summary>
    public static string Shader => @"
uniform vec4 line_a = vec4(1.5, 0.0, 0.156, 0.004);
uniform vec4 line_b = vec4(0.09, 0.12, 0.02, 0.0);
// Between which angles the line comes down from the forehead to the temple.
uniform vec2 line_turn = vec2(0.82, 1.12);
float hairline_height(float a) {
	float bump = (a - 0.62) / 0.2;
	float h = line_a.z - 0.004 * a * a + line_a.w * exp(-bump * bump);
	vec2 turn = line_turn;
" + (!PlayLook.On ? "" : @"
	float peak = exp(-a * a / 0.045);
	h -= (0.003 + line_a.w) * peak + 0.0015 * sin(12.0 * a) * (1.0 - smoothstep(0.35, 0.7, a));
	if (line_b.w > 0.85) turn = vec2(0.27, 1.35);
") + @"
	h = mix(h, line_b.x, smoothstep(turn.x, turn.y, a));
	h = mix(h, line_b.y, smoothstep(1.36, 1.5, a));
	return mix(h, line_b.z, smoothstep(1.68, 2.06, a));
}
float hairline(vec3 p) {
	float a = abs(atan(p.x, p.z - line_a.y));
	float slope = (hairline_height(a + 0.02) - hairline_height(a - 0.02)) / 0.04 / 0.085;
	float d = p.y - line_a.x - hairline_height(a);
	return d / sqrt(1.0 + slope * slope * exp(-d * d / 0.0009));
}
";

    /// <summary>The roots under the scalp along the line, for the skin's shader (<c>unshaved</c> is the bare skin, <c>stubble</c> its grain).</summary>
    public static string Roots => !PlayLook.On ? "" : @"
			if (line_b.w < 0.3) {
				// Shaved: the hair under the skin shows as a cooler shade, thinner on the crown of the old, with a fine grain near to.
				float shade = smoothstep(-0.004, 0.022, in_hair + (hearth_noise(rest * 90.0) - 0.5) * 0.012);
				vec3 under = mix(scalp_color, vec3(0.30, 0.30, 0.31), max(grey, 0.15));
				c = mix(unshaved, mix(unshaved * vec3(0.80, 0.83, 0.88), under, 0.16), shade * (0.62 + 0.34 * stubble));
				hair = shade * 0.25;
			} else if (line_b.w < 0.85) {
				// (No edge there is a line: it wanders by some millimetres, and the last hairs stand one by one, fine and pale, along the way they are combed.)
				float wander = hearth_noise(rest * vec3(150.0, 80.0, 150.0)) - 0.5, hairs = hearth_noise(rest * vec3(1100.0, 190.0, 420.0));
				float reach_ = in_hair + wander * 0.009 + (hairs - 0.5) * 0.013;
				float roots = smoothstep(-0.007, 0.009, reach_);
				c = mix(unshaved, mix(scalp_color, vec3(0.36), grey) * (0.62 + 0.32 * stubble), roots * mix(0.72, 0.95, smoothstep(0.0, 0.012, in_hair)));
				hair = max(hair, roots);
			} else {
				// Close fade: blend the scalp to the short textured top, not
				// a high-frequency stipple against the skin at the temple.
				float fade = smoothstep(-0.006, 0.030, in_hair + (hearth_noise(rest * vec3(1100.0, 190.0, 420.0)) - 0.5) * 0.012);
				float density = smoothstep(0.035, 0.135, rest.y - line_a.x);
				c = mix(unshaved, mix(scalp_color, vec3(0.35), grey) * (0.86 + stubble * 0.21),
					fade * (0.22 + 0.78 * density));
			}
";
}
