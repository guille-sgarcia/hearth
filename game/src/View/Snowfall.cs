using Godot;

namespace Hearth.View;

/// <summary>
/// Falling snow, the way <see cref="Rain"/> falls: GPU particles in a box riding the camera, carried
/// by the wind, stopped by roofs and the ground (a height field round the camera), and never drawn
/// under a building's wall tops. Flakes are soft round billboards that fall slowly and wander.
/// </summary>
public partial class Snowfall : Node3D
{
    const float Half = 14f;
    const float Top = 12f;
    const int Flakes = 5000;
    const int MaxShelters = 48;

    GpuParticles3D _flakes = null!;
    ParticleProcessMaterial _fall = null!;
    ShaderMaterial _flake = null!;

    const string FlakeShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform vec4 tint : source_color;
varying float sheltered;
" + RainShelter.Code + @"
void vertex() {
	// Billboard each flake to the camera.
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
	vec3 at = MODEL_MATRIX[3].xyz;
	sheltered = under_cover(at, CAMERA_POSITION_WORLD, 0.0);
}
void fragment() {
	if (sheltered > 0.5) discard;
	float d = length(UV - vec2(0.5)) * 2.0;
	float a = smoothstep(1.0, 0.25, d);
	ALBEDO = tint.rgb;
	ALPHA = tint.a * a;
}
";

    public override void _Ready()
    {
        _fall = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(Half, 0.5f, Half),
            Direction = new Vector3(0, -1, 0),
            Spread = 12f,
            InitialVelocityMin = 0.7f,
            InitialVelocityMax = 1.2f,
            Gravity = new Vector3(0, -0.15f, 0),
            // The wander: flakes drift and eddy on their way down.
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 1.2f,
            TurbulenceNoiseScale = 3.5f,
            TurbulenceInfluenceMin = 0.04f,
            TurbulenceInfluenceMax = 0.12f,
            CollisionMode = ParticleProcessMaterial.CollisionModeEnum.HideOnContact,
            ScaleMin = 0.6f,
            ScaleMax = 1.4f,
        };
        _flake = new ShaderMaterial { Shader = Hearth.View.OneShader.Of(FlakeShader) };
        _flake.SetShaderParameter("tint", new Color(0.97f, 0.98f, 1f, 0.85f));
        _flake.SetShaderParameter("count", 0);
        _flakes = new GpuParticles3D
        {
            Name = "Flakes",
            Amount = Flakes,
            Lifetime = 12f,
            Preprocess = 12f,
            LocalCoords = false,
            ProcessMaterial = _fall,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.045f, 0.045f), Material = _flake },
            Position = new Vector3(0, Top, 0),
            VisibilityAabb = new Aabb(new Vector3(-Half - 6, -Top - 2, -Half - 6), new Vector3(Half * 2 + 12, Top + 4, Half * 2 + 12)),
            CollisionBaseSize = 0.02f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_flakes);
        AddChild(new GpuParticlesCollisionHeightField3D
        {
            Name = "Ground",
            Size = new Vector3(Half * 2 + 4, 30f, Half * 2 + 4),
            Resolution = GpuParticlesCollisionHeightField3D.ResolutionEnum.Resolution256,
            UpdateMode = GpuParticlesCollisionHeightField3D.UpdateModeEnum.WhenMoved,
            FollowCameraEnabled = true,
        });
        Visible = false;
        _flakes.Emitting = false;
    }

    /// <summary>The buildings' plans up to their wall tops: no flake is drawn inside one.</summary>
    public void Shelter(LaneIndex lane)
    {
        var rects = new Godot.Collections.Array<Vector4>();
        var tops = new Godot.Collections.Array<float>();
        foreach (var s in lane.Structures.Values)
        {
            if (s.Kind is StructureKind.Street || s.Plan.Size == Vector2.Zero || s.Walls.Count == 0 || rects.Count >= MaxShelters) continue;
            var top = s.FloorTop;
            foreach (var wall in s.Walls) top = Mathf.Max(top, LaneIndex.WorldBox(wall).End.Y);
            rects.Add(new Vector4(s.Plan.Position.X, s.Plan.Position.Y, s.Plan.End.X, s.Plan.End.Y));
            tops.Add(top);
        }
        var used = tops.Count;
        while (tops.Count < MaxShelters)
        {
            rects.Add(Vector4.Zero);
            tops.Add(0);
        }
        _lane = lane;
        _flake.SetShaderParameter("count", used);
        _flake.SetShaderParameter("rects", rects);
        _flake.SetShaderParameter("tops", tops);
    }

    LaneIndex? _lane;
    string? _open;

    /// <summary>The house whose roof the cutaway has taken off (or null): no flake is drawn over it or before it (<see cref="RainShelter"/>).</summary>
    public void Open(string? structureId)
    {
        if (structureId == _open || _lane is null) return;
        _open = structureId;
        RainShelter.Open(_flake, structureId != null && _lane.Structures.TryGetValue(structureId, out var house) ? house : null, 2.7f);
    }

    /// <summary>Follow the camera and drift with the wind while it snows (`amount` 0 none to 1 heavy).</summary>
    public void Stir(Vector3 camera, Vector3 wind, float amount)
    {
        var on = amount > 0.01f;
        Visible = on;
        _flakes.Emitting = on;
        if (!on) return;
        GlobalPosition = new Vector3(camera.X, Mathf.Max(0, camera.Y - 4f), camera.Z);
        _fall.Direction = new Vector3(wind.X * 0.5f, -1f, wind.Z * 0.5f).Normalized();
        _flakes.AmountRatio = Mathf.Clamp(amount, 0.1f, 1f);
    }
}
