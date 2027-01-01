using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Play;

/// <summary>What runs or rises while someone works at a piece: water from a tap or a can, and the steam off a pan or a grill.</summary>
public sealed partial class WorkFitting : Fitting
{
    // (A few puffs, one draw, moved by the clock alone; each turned to the eye.)
    const string WispCode = @"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform float amount = 0.0;
uniform vec3 tone : source_color = vec3(1.0);
varying float seen;
void vertex() {
	float id = UV2.x * 53.3, t = fract(TIME * 0.42 + fract(id * 0.618) * 5.0);
	vec3 at = VERTEX + vec3(sin(TIME * 0.9 + id) * 0.05 * t, 0.62 * t, cos(TIME * 0.7 + id * 2.0) * 0.05 * t);
	vec4 eye = MODELVIEW_MATRIX * vec4(at, 1.0);
	eye.xy += (UV - 0.5) * (0.07 + 0.22 * t);
	POSITION = PROJECTION_MATRIX * eye;
	seen = smoothstep(0.0, 0.2, t) * smoothstep(1.0, 0.4, t) * amount;
}
void fragment() {
	ALBEDO = tone;
	ALPHA = 0.30 * seen * smoothstep(0.5, 0.05, length(UV - 0.5));
}";
    static Shader? _wisp;
    static ArrayMesh? _puffs;
    static ArrayMesh Puffs => _puffs ??= ShowerFitting.Dots(8, 5, static (r) => new Vector3(r.NextSingle() * 0.16f - 0.08f, 0, r.NextSingle() * 0.16f - 0.08f));
    internal static (Mesh, Shader)[] Samples => [(Puffs, _wisp ??= new Shader { Code = WispCode })];
    static readonly StringName Amount = "amount", Tone = "tone";

    readonly MeshInstance3D _stream, _steam;
    readonly ShaderMaterial _steamIs;
    Vector3 _from, _over;
    float _low, _pour, _rise, _dry = 1, _cold = 1;

    readonly Node3D? _lid;
    float _up, _lifts, _wide, _left = 1;

    public WorkFitting(Node3D piece)
    {
        _lid = piece.FindChild("Lid", true, false) as Node3D;
        Name = "Work under way";
        TopLevel = true;
        AddChild(_stream = Part("Stream", BathFitting.Rod, new ShaderMaterial { Shader = BathFitting.Stream }));
        _steamIs = new ShaderMaterial { Shader = _wisp ??= new Shader { Code = WispCode } };
        AddChild(_steam = Part("Steam", Puffs, _steamIs));
    }

    static MeshInstance3D Part(string name, Mesh mesh, Material material) => new() { Name = name, Mesh = mesh, MaterialOverride = material, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled };

    /// <summary>Water falls from there this frame, down to that height.</summary>
    public void Pour(Vector3 from, float low) => (_from, _low, _dry) = (from, low, 0);

    /// <summary>Steam (or smoke, darker) rises from there this frame.</summary>
    public void Steam(Vector3 over, bool smoke)
    {
        if (_cold > 0.1f) _steamIs.SetShaderParameter(Tone, smoke ? new Color(0.72f, 0.72f, 0.74f) : new Color(0.97f, 0.98f, 1));
        (_over, _cold) = (over, 0);
    }

    /// <summary>How far back its lid is wanted this frame (0..1).</summary>
    public void Lift(float up) => (_wide, _left) = (up, 0);

    public override void _ExitTree()
    {
        Moved(false);
        if (_lid != null && IsInstanceValid(_lid)) _lid.Rotation = Vector3.Zero;
    }

    public override void CarryOn(Fitting old)
    {
        if (old is not WorkFitting was) return;
        (_from, _over, _low, _pour, _rise, _dry, _cold) = (was._from, was._over, was._low, was._pour, was._rise, was._dry, was._cold);
        (_up, _lifts, _wide, _left) = (was._up, was._lifts, was._wide, was._left);
        _steamIs.SetShaderParameter(Tone, was._steamIs.GetShaderParameter(Tone));
    }
    public override string State => $"lid {_up:0.00}, water {_pour:0.00}, steam {_rise:0.00}";

    public override bool Step(float dt)
    {
        if (_lid != null && dt > 0)
        {
            // (Let go of: it falls to.)
            if (_left > 0.1f) _wide = 0;
            _left += dt;
            var spring = new Hearth.Anim.Spring(_up) { Velocity = _lifts };
            _up = Math.Clamp(spring.Step(_wide, _left > 0.2f ? 0.16f : 0.04f, dt), 0, 1);
            _lifts = spring.Velocity;
            _lid.Rotation = new Vector3(-_up * Hearth.Anim.Answers.LidGoes, 0, 0);
            Moved(_up > 0.004f);
        }
        _pour = Mathf.MoveToward(_pour, _dry < 0.1f ? 1 : 0, dt / 0.12f);
        _rise = Mathf.MoveToward(_rise, _cold < 0.1f ? 1 : 0, dt / 0.8f);
        _dry += dt; _cold += dt;
        float tall = _from.Y - _low;
        _stream.Visible = _pour > 0.05f && tall > 0.02f;
        if (_stream.Visible)
        {
            _stream.Position = new Vector3(_from.X, _low + tall / 2, _from.Z);
            _stream.Scale = new Vector3(0.85f * _pour, tall, 0.85f * _pour);
        }
        _steam.Visible = _rise > 0.01f;
        if (_steam.Visible) { _steam.Position = _over; _steamIs.SetShaderParameter(Amount, _rise); }
        return _dry > 0.5f && _cold > 0.5f && _pour <= 0 && _rise <= 0 && _up < 0.004f && _left > 0.5f;
    }

    /// <summary>
    /// Where the water leaves a basin's tap and where it lands (world), found in the drawn piece: the foremost point near its
    /// middle that stands over the front rim. Null: it has none. (Reads the mesh back, so it is asked once for a piece.)
    /// </summary>
    public static (Vector3 Tip, float Low)? Spout(Node3D piece, Vector3 middle, Vector3 way)
    {
        var points = new List<Vector3>();
        Gather(piece, points);
        var side = way.Cross(Vector3.Up);
        float rim = float.MinValue;
        foreach (var p in points) if ((p - middle).Dot(way) > 0.1f) rim = MathF.Max(rim, p.Y);
        float far = float.MinValue;
        foreach (var p in points) if (p.Y > rim + 0.03f && MathF.Abs((p - middle).Dot(side)) < 0.035f) far = MathF.Max(far, (p - middle).Dot(way));
        if (far is < -0.25f or > 0.2f) return null;
        float tip = float.MaxValue, low = float.MinValue;
        foreach (var p in points)
        {
            float along = (p - middle).Dot(way);
            if (MathF.Abs((p - middle).Dot(side)) > 0.05f) continue;
            if (p.Y > rim && along > far - 0.03f) tip = MathF.Min(tip, p.Y);
            if (p.Y < rim - 0.02f && along > far - 0.02f && along < far + 0.12f) low = MathF.Max(low, p.Y);
        }
        if (low < rim - 0.25f) low = rim - 0.12f;
        return (new Vector3(middle.X, tip, middle.Z) + way * (far - 0.012f), low);
    }

    static void Gather(Node node, List<Vector3> into)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } shown)
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                foreach (var v in mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array()) into.Add(shown.GlobalTransform * v);
        foreach (var child in node.GetChildren()) Gather(child, into);
    }
}
