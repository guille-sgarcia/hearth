using Godot;

namespace Hearth.View;

/// <summary>
/// Rain on the GPU: streaks that fall in a box riding the camera, slanted by
/// the wind, stopped by roofs and the ground (a height field that follows the
/// camera), and breaking into a few splashes where they land. A storm falls
/// harder and thicker. The web build's line-segment rain, done by the GPU.
/// </summary>
public partial class Rain : Node3D
{
    /// <summary>Half the side of the box of rain round the camera (m), and its height.</summary>
    const float Half = 15f;
    const float Top = 16f;
    const int Drops = 9000;

    GpuParticles3D _drops = null!;
    GpuParticles3D _splash = null!;
    ParticleProcessMaterial _fall = null!;
    GpuParticlesCollisionHeightField3D _ground = null!;
    ulong _refreshGround;
    ShaderMaterial _streak = null!;
    /// <summary>Most shelters the streak shader tests a drop against.</summary>
    const int MaxShelters = 48;

    /// <summary>
    /// The streak: the soft texture, tinted. A drop under a building's wall tops is not drawn, so rain
    /// never shows inside a house however the particles' collision fared (fast drops can step through a
    /// shelter box between two frames, and the height field sees the floor while the roof is cut away).
    /// </summary>
    const string StreakShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform sampler2D streak : source_color, filter_linear, repeat_disable;
uniform vec4 tint : source_color;
uniform sampler2D depth_texture : hint_depth_texture, filter_linear;
varying float sheltered;
" + RainShelter.Code + @"
void vertex() {
	vec3 at = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	sheltered = under_cover(at, CAMERA_POSITION_WORLD, 0.0);
}
void fragment() {
	if (sheltered > 0.5) discard;
	vec4 t = texture(streak, UV);
	// Proximity fade where a streak meets the ground (as the standard material's).
	float depth = texture(depth_texture, SCREEN_UV).r;
	vec4 world = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	world.xyz /= world.w;
	float fade = clamp((VERTEX.z - world.z) / 0.3, 0.0, 1.0);
	ALBEDO = tint.rgb;
	ALPHA = tint.a * t.a * fade;
}
";

    /// <summary>
    /// A splash: a dot turned to the eye, under the same rule. (The shelter box over a house stops the drops at its wall
    /// tops; with the roof cut away they splashed there in mid-air, white dots all over the room.)
    /// </summary>
    const string SplashShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
varying float sheltered;
" + RainShelter.Code + @"
void vertex() {
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
	// (The box stands a third of a metre out past the walls.)
	sheltered = under_cover(MODEL_MATRIX[3].xyz, CAMERA_POSITION_WORLD, 0.4);
}
void fragment() {
	if (sheltered > 0.5) discard;
	ALBEDO = vec3(0.69, 0.79, 0.89);
	ALPHA = 0.45 * smoothstep(1.0, 0.4, length(UV - vec2(0.5)) * 2.0);
}
";
    ShaderMaterial _drip = null!;

    public override void _Ready()
    {
        _fall = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(Half, 0.5f, Half),
            Direction = new Vector3(0, -1, 0),
            Spread = 0f,
            InitialVelocityMin = 8f,
            InitialVelocityMax = 11f,
            Gravity = new Vector3(0, -2f, 0),
            CollisionMode = ParticleProcessMaterial.CollisionModeEnum.HideOnContact,
            SubEmitterMode = ParticleProcessMaterial.SubEmitterModeEnum.AtCollision,
            SubEmitterAmountAtCollision = 2,
            ScaleMin = 0.8f,
            ScaleMax = 1.2f,
        };
        _streak = new ShaderMaterial { Shader = new Shader { Code = StreakShader } };
        _streak.SetShaderParameter("streak", StreakTexture());
        _streak.SetShaderParameter("tint", new Color(0.8f, 0.85f, 0.92f, 0.32f));
        _streak.SetShaderParameter("count", 0);
        var mesh = new QuadMesh { Size = new Vector2(0.018f, 0.55f), Material = _streak };

        _drip = new ShaderMaterial { Shader = new Shader { Code = SplashShader } };
        _splash = new GpuParticles3D
        {
            Name = "Splash",
            Amount = 2400,
            Lifetime = 0.28f,
            Emitting = false,
            LocalCoords = false,
            ProcessMaterial = new ParticleProcessMaterial
            {
                Direction = new Vector3(0, 1, 0),
                Spread = 70f,
                InitialVelocityMin = 0.6f,
                InitialVelocityMax = 1.4f,
                Gravity = new Vector3(0, -9.8f, 0),
                ScaleMin = 0.5f,
                ScaleMax = 1f,
            },
            DrawPass1 = new QuadMesh
            {
                Size = new Vector2(0.02f, 0.02f),
                Material = _drip,
            },
            VisibilityAabb = new Aabb(new Vector3(-Half, -Top, -Half), new Vector3(Half * 2, Top * 2, Half * 2)),
        };
        AddChild(_splash);

        _drops = new GpuParticles3D
        {
            Name = "Drops",
            Amount = Drops,
            Lifetime = 2.2f,
            Preprocess = 2.2f,
            LocalCoords = false,
            ProcessMaterial = _fall,
            DrawPass1 = mesh,
            TransformAlign = GpuParticles3D.TransformAlignEnum.ZBillboardYToVelocity,
            Position = new Vector3(0, Top, 0),
            VisibilityAabb = new Aabb(new Vector3(-Half - 6, -Top - 2, -Half - 6), new Vector3(Half * 2 + 12, Top + 4, Half * 2 + 12)),
            CollisionBaseSize = 0.02f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_drops);
        _drops.SubEmitter = _drops.GetPathTo(_splash);

        // Roofs, canopies and the ground stop the rain: a height map of what is under the sky round the camera.
        _ground = new GpuParticlesCollisionHeightField3D
        {
            Name = "Ground",
            Size = new Vector3(Half * 2 + 4, 40f, Half * 2 + 4),
            Resolution = GpuParticlesCollisionHeightField3D.ResolutionEnum.Resolution512,
            UpdateMode = GpuParticlesCollisionHeightField3D.UpdateModeEnum.WhenMoved,
            TopLevel = true,
        };
        AddChild(_ground);
        Visible = false;
    }

    /// <summary>
    /// A box over each closed building up to its wall tops, so rain stops where the roof is even
    /// while the cutaway has the roof hidden (the height field only sees what is drawn).
    /// </summary>
    public void Shelter(LaneIndex lane)
    {
        var rects = new Godot.Collections.Array<Vector4>();
        var tops = new Godot.Collections.Array<float>();
        foreach (var s in lane.Structures.Values)
        {
            if (s.Kind is StructureKind.Street || s.Plan.Size == Vector2.Zero || s.Walls.Count == 0) continue;
            var top = s.FloorTop;
            foreach (var wall in s.Walls) top = Mathf.Max(top, LaneIndex.WorldBox(wall).End.Y);
            var box = new GpuParticlesCollisionBox3D { Name = $"Shelter_{s.Id}", Size = new Vector3(s.Plan.Size.X + 0.6f, top, s.Plan.Size.Y + 0.6f) };
            AddChild(box);
            box.TopLevel = true;
            box.GlobalPosition = new Vector3(s.Plan.GetCenter().X, top / 2, s.Plan.GetCenter().Y);
            if (rects.Count >= MaxShelters) continue;
            rects.Add(new Vector4(s.Plan.Position.X, s.Plan.Position.Y, s.Plan.End.X, s.Plan.End.Y));
            tops.Add(top);
        }
        var used = tops.Count;
        _lane = lane;
        _open = null;
        while (tops.Count < MaxShelters)
        {
            rects.Add(Vector4.Zero);
            tops.Add(0);
        }
        foreach (var mat in new[] { _streak, _drip })
        {
            mat.SetShaderParameter("count", used);
            mat.SetShaderParameter("rects", rects);
            mat.SetShaderParameter("tops", tops);
        }
    }

    LaneIndex? _lane;
    string? _open;

    /// <summary>
    /// The house whose roof the cutaway has taken off (or null): no rain is drawn over it at any height, nor between it and
    /// the eye (<see cref="RainShelter"/>).
    /// </summary>
    public void Open(string? structureId)
    {
        if (structureId == _open || _lane is null) return;
        _open = structureId;
        var house = structureId != null && _lane.Structures.TryGetValue(structureId, out var found) ? found : null;
        RainShelter.Open(_streak, house, Roofless);
        RainShelter.Open(_drip, house, Roofless);
    }

    /// <summary>The wall tops of the lane's houses (m).</summary>
    const float Roofless = 2.7f;

    /// <summary>A soft vertical streak: bright head, fading tail, feathered sides.</summary>
    static Texture2D StreakTexture()
    {
        var image = Image.CreateEmpty(8, 64, false, Image.Format.Rgba8);
        for (var y = 0; y < 64; y++)
        for (var x = 0; x < 8; x++)
        {
            var along = y / 63f;
            var across = 1f - Mathf.Abs((x + 0.5f) / 8f - 0.5f) * 2f;
            image.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(along, 1.6f) * across));
        }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Follow the camera, fall with the wind, and turn on for wet weather.</summary>
    public void Stir(Vector3 camera, Vector3 wind, bool wet, bool storm)
    {
        Visible = wet;
        _drops.Emitting = wet;
        if (!wet) return;
        GlobalPosition = new Vector3(camera.X, Mathf.Max(0, camera.Y - 6f), camera.Z);
        // The height field has two metres to spare on every side. Follow a pan before
        // drops can leave it, but don't redraw the lane on every emitter transform.
        // Refresh moving surfaces even at rest (umbrellas, doors and the cutaway).
        var now = Time.GetTicksMsec();
        var offset = GlobalPosition - _ground.GlobalPosition;
        if (now >= _refreshGround || offset.LengthSquared() >= 1f)
        {
            _ground.GlobalPosition = GlobalPosition;
            _refreshGround = now + 200;
        }
        // Rain is carried by most of the wind's speed.
        var fall = storm ? 11f : 8f;
        _fall.Direction = new Vector3(wind.X * 0.85f, -fall, wind.Z * 0.85f).Normalized();
        _fall.InitialVelocityMin = fall * 0.85f;
        _fall.InitialVelocityMax = fall * 1.15f;
        _drops.AmountRatio = storm ? 1f : 0.55f;
        _streak.SetShaderParameter("tint", new Color(0.8f, 0.85f, 0.92f, storm ? 0.5f : 0.38f));
    }
}
