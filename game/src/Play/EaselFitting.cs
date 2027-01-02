using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Play;

/// <summary>
/// The picture on an easel, painted while someone is at it: the canvas is whited over, and what the piece has for a picture comes
/// out of it stroke by stroke, the far things first. Left half done it stays so, and the next to paint goes on with it.
/// </summary>
public sealed partial class EaselFitting : Fitting
{
    // (Each stroke is a cell of a loose brickwork with its own turn to come, drawn along from one side; nothing is sent to the card but how far on it is.)
    const string PaintCode = @"shader_type spatial;
uniform sampler2D picture : source_color, filter_linear_mipmap, repeat_disable, hint_default_white;
uniform vec3 tone : source_color = vec3(1.0);
uniform vec4 canvas = vec4(0.0, 0.0, 1.0, 1.0);
uniform float later = 0.0;
varying vec2 spot;
uniform vec3 bare : source_color = vec3(0.957, 0.937, 0.902);
uniform float white = 1.0;
uniform float done = 0.0;
void vertex() { spot = (VERTEX.xy - canvas.xy) / canvas.zw; }
float dice(vec2 at) { return fract(sin(dot(at, vec2(12.9898, 78.233))) * 43758.5453); }
bool there(vec2 uv, vec2 cells, float salt, float far) {
	uv.y += 0.012 * sin(uv.x * 19.0 + salt) + 0.006 * sin(uv.x * 47.0);
	float row = floor(uv.y * cells.y);
	float x = uv.x * cells.x + dice(vec2(row, salt));
	vec2 cell = vec2(floor(x), row);
	float turn = 0.62 * clamp(uv.y, 0.0, 1.0) + 0.30 * dice(cell + salt), along = fract(x);
	if (dice(cell.yx + salt) > 0.5) along = 1.0 - along;
	return along < (far - turn) / 0.08;
}
void fragment() {
	// (From the top down; what hangs below the canvas is a pot on the ledge, and keeps its colour.)
	vec2 at = vec2(spot.x, 1.0 - spot.y);
	float far = done - later;
	bool painted = there(at, vec2(2.3, 17.0), 3.0, far) || there(at, vec2(3.1, 11.0), 8.0, far - 0.05);
	bool old = !there(at, vec2(1.2, 8.0), 5.0, white) || spot.y < -0.01;
	ALBEDO = painted || old ? texture(picture, UV).rgb * tone : bare;
	ROUGHNESS = 0.7;
}";
    static Shader? _paint;
    static Shader Paint => _paint ??= new Shader { Code = PaintCode };
    internal static (Mesh, Shader)[] Samples => [(new QuadMesh(), Paint)];
    static readonly StringName Picture = "picture", Tone = "tone", Canvas = "canvas", Later = "later", White = "white", Painted = "done";

    /// <summary>The surfaces a picture is made of, by their material: one with the whole of it on it, or one for each thing in it; and how much later than by its height each is painted.</summary>
    static readonly Dictionary<string, float> Parts = new() { ["easel_painting"] = 0, ["art_sky"] = 0, ["art_hill"] = 0.04f, ["art_field"] = 0.05f, ["art_sun"] = 0.5f };

    readonly List<(MeshInstance3D On, int Surface, Material? Was, ShaderMaterial Is)> _parts = new();
    float _white, _done, _want, _from, _idle = 9;

    public EaselFitting(Node3D piece)
    {
        Name = "Picture under way";
        Aabb? canvas = null;
        foreach (var node in piece.FindChildren("*", "MeshInstance3D", true, false))
            if (node is MeshInstance3D { Mesh: { } mesh } shown)
                for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    if (mesh.SurfaceGetMaterial(i) is not { } made || !Parts.TryGetValue(made.ResourceName, out float later) || shown.GetActiveMaterial(i) is not BaseMaterial3D was) continue;
                    var paint = new ShaderMaterial { Shader = Paint };
                    if (was.AlbedoTexture is { } picture) paint.SetShaderParameter(Picture, picture);
                    paint.SetShaderParameter(Tone, was.AlbedoColor);
                    paint.SetShaderParameter(Later, later);
                    _parts.Add((shown, i, shown.GetSurfaceOverrideMaterial(i), paint));
                    // (A dab of the sun's colour stands in a pot too.)
                    if (made.ResourceName == "art_sun") continue;
                    foreach (var point in mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array()) canvas = canvas?.Expand(point) ?? new Aabb(point, Vector3.Zero);
                }
        if (canvas is not { } all) return;
        foreach (var (on, surface, _, paint) in _parts)
        {
            paint.SetShaderParameter(Canvas, new Vector4(all.Position.X, all.Position.Y, MathF.Max(0.01f, all.Size.X), MathF.Max(0.01f, all.Size.Y)));
            on.SetSurfaceOverrideMaterial(surface, paint);
        }
        Show();
    }

    /// <summary>This frame of someone at it: how much of their time for it has gone (0..1), and whether the brush is on the canvas.</summary>
    public void Drive(float gone, bool strokes)
    {
        if (_idle > 0.5f)
        {
            // (Come upon in the middle of it: it is that far on.)
            if (_white <= 0 && gone > 0.15f) (_white, _done) = (1, gone);
            _from = _done;
        }
        _idle = 0;
        float dt = (float)GetProcessDeltaTime();
        if (_white < 1) { _white = MathF.Min(1, _white + dt / 1.6f); Show(); return; }
        _want = MathF.Min(1, _from + (1 - _from) * gone / 0.9f);
        if (!strokes && gone < 0.9f || _want <= _done) return;
        _done = MathF.Min(_want, _done + 0.3f * dt);
        Show();
    }

    void Show()
    {
        foreach (var (_, _, _, paint) in _parts)
        {
            paint.SetShaderParameter(White, _white);
            paint.SetShaderParameter(Painted, _done * 1.08f);
        }
    }

    public override bool Step(float dt)
    {
        _idle += dt;
        Moved(_parts.Count > 0);
        // (Their time for it was up: it is finished, whatever they had yet to touch.)
        if (_idle > 0.1f && _want >= 1 && _done < 1) { _done = MathF.Min(1, _done + 0.3f * dt); Show(); }
        return _idle > 0.5f && (_parts.Count == 0 || _done >= 1);
    }

    public override void CarryOn(Fitting old)
    {
        if (old is not EaselFitting was) return;
        (_white, _done, _want, _from, _idle) = (was._white, was._done, was._want, was._from, was._idle);
        Show();
    }

    public override string State => $"picture {_done:0.00}, whited {_white:0.00}";

    public override void _ExitTree()
    {
        Moved(false);
        foreach (var (on, surface, was, _) in _parts) if (IsInstanceValid(on)) on.SetSurfaceOverrideMaterial(surface, was);
    }
}
