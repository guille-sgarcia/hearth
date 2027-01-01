using System;
using Godot;
using Hearth.Anim;

namespace Hearth.Play;

/// <summary>A bath in use: the tap runs, the water comes up under a cover of foam, a little steam; and it all goes down again after.</summary>
public sealed partial class BathFitting : Fitting
{
    // (One sheet: domes of foam pushed up by the shader, thinned out to nothing where it meets the enamel. It hides whoever is under it.)
    const string FoamCode = @"shader_type spatial;
render_mode cull_disabled;
uniform float amount = 0.0;
uniform vec2 half_size = vec2(0.7, 0.3);
varying vec2 at;
varying float high;
vec2 grain(vec2 p) { p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3))); return fract(sin(p) * 43758.5); }
float domes(vec2 p) {
	vec2 i = floor(p), f = fract(p); float best = 0.0;
	for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec2 o = vec2(float(x), float(y)); vec2 g = grain(i + o); vec2 d = o + g - f; float r = 0.45 + 0.4 * g.y;
		best = max(best, sqrt(max(0.0, r * r - dot(d, d))));
	}
	return best;
}
float foam(vec2 p) { return 0.045 * domes(p * 9.0 + vec2(TIME * 0.02, 0.0)) + 0.016 * domes(p * 26.0) + 0.008 * sin(p.x * 7.0 + TIME * 0.9); }
void vertex() {
	at = VERTEX.xz * half_size;
	high = foam(at);
	VERTEX = vec3(at.x, VERTEX.y + high * amount, at.y);
	float e = 0.008;
	NORMAL = normalize(vec3(high - foam(at + vec2(e, 0.0)), e, high - foam(at + vec2(0.0, e))));
}
void fragment() {
	float bubble = domes(at * 55.0);
	ALBEDO = mix(vec3(0.80, 0.90, 0.95), vec3(0.97, 0.985, 1.0), clamp(high * 22.0, 0.0, 1.0)) * (0.93 + 0.1 * bubble);
	ROUGHNESS = 0.5; SPECULAR = 0.35;
	EMISSION = ALBEDO * 0.06;
}";
    const string StreamCode = @"shader_type spatial;
render_mode cull_disabled, depth_draw_never, shadows_disabled;
void fragment() {
	float run = sin(UV.y * 9.0 - TIME * 26.0 + sin(UV.x * 12.0)) * 0.5 + 0.5;
	ALBEDO = vec3(0.86, 0.94, 0.98); ROUGHNESS = 0.1; SPECULAR = 0.6;
	EMISSION = vec3(0.10, 0.13, 0.15); ALPHA = 0.62 + 0.3 * run;
}";
    static Shader? _foam, _stream;
    static PlaneMesh? _sheet;
    static PlaneMesh Sheet => _sheet ??= new PlaneMesh { Size = new Vector2(2, 2), SubdivideWidth = 63, SubdivideDepth = 27, CustomAabb = new Aabb(new Vector3(-1, -0.1f, -1), new Vector3(2, 0.3f, 2)) };
    internal static (Mesh, Shader)[] Samples => [(Sheet, _foam ??= new Shader { Code = FoamCode }), (Rod, Stream)];
    static CylinderMesh? _rod;
    static readonly StringName Amount = "amount";

    /// <summary>Running water: the look of it, and the rod it is drawn on (a metre long, stretched to its fall).</summary>
    internal static Shader Stream => _stream ??= new Shader { Code = StreamCode };
    internal static CylinderMesh Rod => _rod ??= new CylinderMesh { TopRadius = 0.011f, BottomRadius = 0.014f, Height = 1, RadialSegments = 8, Rings = 1, CapTop = false, CapBottom = false };

    readonly MeshInstance3D _water, _tap;
    readonly ShaderMaterial _foamIs;
    float _level, _pour, _idle, _shown = -1;
    bool _runs;

    /// <summary><paramref name="yaw"/>: the piece's own x, toward the taps; <paramref name="half"/>: half the inside, along and across.</summary>
    public BathFitting(Vector3 at, float yaw, Vector2 half)
    {
        Name = "Bath in use";
        TopLevel = true;
        Transform = new Transform3D(new Basis(Vector3.Up, yaw), at);
        _foamIs = new ShaderMaterial { Shader = _foam ??= new Shader { Code = FoamCode } };
        _foamIs.SetShaderParameter("half_size", half);
        AddChild(_water = Part("Foam", _sheet, _foamIs));
        AddChild(_tap = Part("Tap water", Rod, new ShaderMaterial { Shader = Stream }));
        _tap.Position = new Vector3(half.X - 0.115f, 0.4f, 0);
    }

    static MeshInstance3D Part(string name, Mesh mesh, Material material) => new() { Name = name, Mesh = mesh, MaterialOverride = material, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled };

    /// <summary>What is wanted this frame by whoever is at it: water in it, or the plug out.</summary>
    public void Want(bool runs) => (_runs, _idle) = (runs, 0);

    public override void CarryOn(Fitting old)
    {
        if (old is BathFitting was) (_level, _pour, _idle, _runs) = (was._level, was._pour, was._idle, was._runs);
    }
    public override string State => $"full {_level:0.00}, tap {_pour:0.00}";

    public override bool Step(float dt)
    {
        if (_idle > 0.1f) _runs = false;
        _idle += dt;
        _level = Mathf.MoveToward(_level, _runs ? 1 : 0, dt / (_runs ? 1.7f : 3.2f));
        _pour = Mathf.MoveToward(_pour, _runs && _level < 0.97f ? 1 : 0, dt / 0.15f);
        _water.Visible = _level > 0.01f;
        if (_water.Visible && _level != _shown)
        {
            _shown = _level;
            // (The tub narrows toward its floor.)
            _water.Position = new Vector3(0, Mathf.Lerp(BathWay.Floor, BathWay.Water, _level), 0);
            float wide = Mathf.Lerp(0.80f, 0.965f, _level);
            _water.Scale = new Vector3(wide, 1, wide);
            _foamIs.SetShaderParameter(Amount, MathF.Min(1, _level * 1.6f));
        }
        _tap.Visible = _pour > 0.05f;
        if (_tap.Visible)
        {
            float low = Mathf.Lerp(BathWay.Floor, BathWay.Water, _level), high = 0.61f;
            _tap.Position = _tap.Position with { Y = (low + high) / 2 };
            _tap.Scale = new Vector3(_pour, high - low, _pour);
        }
        return _idle > 0.5f && _level <= 0 && _pour <= 0;
    }
}

/// <summary>A toilet flushed: the button goes down and the water turns about in the bowl.</summary>
public sealed partial class FlushFitting : Fitting
{
    const string SwirlCode = @"shader_type spatial;
render_mode cull_disabled, depth_draw_never, shadows_disabled;
uniform float amount = 0.0;
void fragment() {
	vec2 p = UV - 0.5; float r = length(p) * 2.0, a = atan(p.y, p.x);
	float arm = 0.5 + 0.5 * sin(a * 3.0 + r * 9.0 - TIME * 13.0);
	ALBEDO = mix(vec3(0.62, 0.82, 0.86), vec3(0.98), arm * smoothstep(0.1, 0.6, r));
	ROUGHNESS = 0.15; ALPHA = amount * smoothstep(1.0, 0.86, r) * (0.55 + 0.45 * arm);
}";
    const float Seconds = 3.2f;
    static Shader? _swirl;
    internal static (Mesh, Shader)[] Samples => [(_disc ??= new PlaneMesh { Size = Vector2.One }, _swirl ??= new Shader { Code = SwirlCode })];
    static PlaneMesh? _disc;
    static readonly StringName Amount = "amount";
    readonly MeshInstance3D _water;
    readonly ShaderMaterial _is;
    float _left;

    public FlushFitting(Node3D piece, Vector3 at, float yaw)
    {
        Name = "Flush";
        TopLevel = true;
        Transform = new Transform3D(new Basis(Vector3.Up, yaw), at);
        _is = new ShaderMaterial { Shader = _swirl ??= new Shader { Code = SwirlCode } };
        _disc ??= new PlaneMesh { Size = Vector2.One };
        AddChild(_water = new MeshInstance3D { Mesh = _disc, MaterialOverride = _is, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled });
    }

    public void Flush() => _left = Seconds;

    public override void CarryOn(Fitting old) { if (old is FlushFitting was) _left = was._left; }
    public override string State => $"flushes for {_left:0.0} s";

    public override bool Step(float dt)
    {
        _left -= dt;
        float round = 1 - _left / Seconds, amount = Math.Clamp(MathF.Min(round / 0.08f, _left / 0.7f), 0, 1);
        _water.Visible = amount > 0.01f;
        // (Up the bowl as it rushes in, and drawn down again.)
        float full = MathF.Sin(MathF.PI * MathF.Pow(Math.Clamp(round, 0, 1), 0.6f));
        _water.Position = new Vector3(0, 0.262f + 0.045f * full, 0.042f);
        _water.Scale = new Vector3(0.135f + 0.085f * full, 1, 0.17f + 0.11f * full);
        if (_water.Visible) _is.SetShaderParameter(Amount, amount);
        return _left <= 0;
    }
}
