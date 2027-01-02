using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// Blades of grass round the eye, on High and Medium: one mesh of a small tuft drawn a few thousand times in one call. The
/// tufts stand on a fixed grid of the world, jittered by where they stand, and the patch slides over it with the camera, so
/// none ever moves; past the patch's rim the painted grass (<see cref="Land"/>) carries on in the same colours. None grows on
/// the road, the pavements, the paths or under a house (<see cref="Bare"/>), and seen from high up the patch is not drawn.
/// </summary>
public sealed partial class Tufts : MultiMeshInstance3D
{
    /// <summary>Between tufts, in metres.</summary>
    const float Cell = 0.24f;
    /// <summary>The plan of the bare ground: its corner, its size in metres, and pixels a metre.</summary>
    static readonly Rect2 Plan = new(-50, -34, 192, 72);
    const int Fine = 8;
    /// <summary>In the plan: ground the lane keeps bare, and the stone under a bench. Beds grow on the first, and nothing on the second.</summary>
    const byte Kept = 200, Stone = 255;

    const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;
" + FinishShader.Common + @"
uniform sampler2D bare : hint_default_black, filter_linear, repeat_disable;
uniform vec4 plan;
uniform vec3 lawn_tint = vec3(1.0);
uniform float snow = 0.0;
uniform float reach = 15.0;
uniform vec2 wind = vec2(0.0);
uniform vec3 middle;
uniform sampler2D elevation : filter_linear, repeat_disable;
uniform vec4 bounds = vec4(0.0);
varying vec3 root;
varying float up;
varying float own;
varying float far;
void vertex() {
	vec3 stand = MODEL_MATRIX[3].xyz;
	vec2 id = floor(stand.xz / 0.24 + 0.5);
	own = hash2(id + 41.0);
	float other = hash2(id.yx + 9.0);
	vec2 at = stand.xz + (vec2(own, other) - 0.5) * 0.24;
	float none = textureLod(bare, (at - plan.xy) / plan.zw, 0.0).r;
	vec4 clumps = textureLod(grain, at * 0.37, 0.0);
	float d = distance(at, middle.xz);
	// Kept lawns are short; clumps grow thicker than the ground between them.
	float tall = mix(0.035, 0.10, clumps.g) * (0.6 + 0.8 * other) * (1.0 - smoothstep(reach * 0.55, reach, d));
	tall *= step(none, 0.35) * (1.0 - smoothstep(0.25, 0.8, snow));
	float turn = own * 6.2832;
	mat2 spin = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn)));
	vec3 v = VERTEX;
	v.xz = spin * v.xz;
	up = VERTEX.y;
	float gust = textureLod(grain, at * 0.02 - wind * TIME * 0.02, 0.0).b - 0.3;
	v.xz += (wind * 0.05 * gust + vec2(sin(TIME * 2.3 + own * 9.0 + at.x), cos(TIME * 1.9 + at.y)) * 0.02) * up * up * 6.0 * (0.3 + length(wind) * 0.12);
	v *= vec3(1.0, 1.0, 1.0) * vec3(0.5 + 5.0 * tall, tall, 0.5 + 5.0 * tall) * step(0.004, tall);
	float ground = 0.0;
	if (bounds.z > 0.0) ground = textureLod(elevation, (at - bounds.xy) * bounds.zw, 0.0).r;
	root = vec3(at.x, ground, at.y);
	VERTEX = v + vec3(at.x - stand.x, ground, at.y - stand.z);
	far = length((VIEW_MATRIX * vec4(root, 1.0)).xyz);
}
void fragment() {
	// (A tuft is one colour from foot to tip but for its shade: read the grass coarsely.)
	vec3 col = grass(root.xz, far, 0.55, lawn_tint, 3.0, textureLod(grain, root.xz * 0.045, 0.0));
	col *= mix(0.62, 1.42, up) * (0.86 + 0.28 * own);
	col = mix(col, col * vec3(1.18, 1.08, 0.72), up * step(0.6, own) * 0.6);
	col = mix(col, vec3(0.8, 0.84, 0.9), smoothstep(0.1, 0.5, snow) * up);
	ALBEDO = col * (1.0 - 0.2 * wet);
	ROUGHNESS = mix(0.8, 0.45, wet);
	SPECULAR = 0.25;
	BACKLIGHT = col * 0.5;
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
}
";

    readonly ShaderMaterial _material;
    /// <summary>The plan of the bare ground as the lane has it, and as the card has it: with what stands on the lawn now.</summary>
    readonly byte[] _plan;
    readonly ImageTexture _bare;
    int _stones;
    float _reach = -1;

    public Tufts(LaneIndex lane)
    {
        Name = "Tufts";
        CastShadow = ShadowCastingSetting.Off;
        GIMode = GIModeEnum.Disabled;
        _material = FinishShader.Keep(new ShaderMaterial { Shader = Hearth.View.OneShader.Of(Code), ResourceName = "Tufts" });
        _plan = Bare(lane);
        _bare = ImageTexture.CreateFromImage(Picture(_plan));
        _material.SetShaderParameter("bare", _bare);
        _material.SetShaderParameter("plan", new Vector4(Plan.Position.X, Plan.Position.Y, Plan.Size.X, Plan.Size.Y));
        MaterialOverride = _material;
        // (The lane stands still while a house is built, and that is when footings are laid.)
        ProcessMode = ProcessModeEnum.Always;
        Reach(0);
    }

    IReadOnlyList<(Vector2 At, Vector2 Half, float Turn)> _laid = Array.Empty<(Vector2, Vector2, float)>();

    public void Lay(IReadOnlyList<(Vector2 At, Vector2 Half, float Turn)> laid)
    {
        _laid = laid;
        RefreshBare();
    }

    /// <summary>The same plan for the flowers, which leave only the stone free.</summary>
    public void Lend(ShaderMaterial flowers)
    {
        flowers.SetShaderParameter("bare", _bare);
        flowers.SetShaderParameter("plan", new Vector4(Plan.Position.X, Plan.Position.Y, Plan.Size.X, Plan.Size.Y));
    }

    static Image Picture(byte[] plan) => Image.CreateFromData((int)Plan.Size.X * Fine, (int)Plan.Size.Y * Fine, false, Image.Format.L8, plan);

    /// <summary>No blades on the stone under a bench on a slope, nor leaning in over it.</summary>
    public override void _Process(double delta)
    {
        if (_stones == Footstone.Changes) return;
        RefreshBare();
    }

    void RefreshBare()
    {
        _stones = Footstone.Changes;
        var plan = (byte[])_plan.Clone();
        int w = (int)Plan.Size.X * Fine, h = (int)Plan.Size.Y * Fine;
        foreach (var stone in Footstone.All)
        {
            var stand = stone.Stand;
            float x = (float)stand.At.X, z = (float)stand.At.Z, halfW = (float)stand.Width / 2 + .1f, halfD = (float)stand.Depth / 2 + .1f;
            float c = Mathf.Cos((float)stand.Yaw), s = Mathf.Sin((float)stand.Yaw), reach = Mathf.Sqrt(halfW * halfW + halfD * halfD);
            int Px(float at, float from, int most) => Mathf.Clamp(Mathf.FloorToInt((at - from) * Fine), 0, most - 1);
            for (int j = Px(z - reach, Plan.Position.Y, h); j <= Px(z + reach, Plan.Position.Y, h); j++)
                for (int i = Px(x - reach, Plan.Position.X, w); i <= Px(x + reach, Plan.Position.X, w); i++)
                {
                    float dx = Plan.Position.X + (i + .5f) / Fine - x, dz = Plan.Position.Y + (j + .5f) / Fine - z;
                    if (Mathf.Abs(dx * c - dz * s) <= halfW && Mathf.Abs(dx * s + dz * c) <= halfD) plan[j * w + i] = Stone;
                }
        }
        foreach (var (at, half, turn) in _laid)
        {
            var (middle, most) = ((at - Plan.Position) * Fine, Mathf.CeilToInt(half.Length() * Fine));
            for (var y = Math.Max(0, (int)middle.Y - most); y <= Math.Min(h - 1, (int)middle.Y + most); y++)
                for (var x = Math.Max(0, (int)middle.X - most); x <= Math.Min(w - 1, (int)middle.X + most); x++)
                {
                    var own = (new Vector2(x + 0.5f, y + 0.5f) - middle).Rotated(turn) / Fine;
                    if (Mathf.Abs(own.X) <= half.X && Mathf.Abs(own.Y) <= half.Y) plan[y * w + x] = 255;
                }
        }
        using var image = Picture(plan);
        _bare.Update(image);
    }

    public void Shape(LawnHeights? lawn)
    {
        ExtraCullMargin = lawn?.Margin ?? 0;
        LawnHeights.Bind(_material, lawn);
    }

    public void SetWetness(float wet) => _material.SetShaderParameter("wet", wet);

    public void SetSeason(Color lawns, float snow)
    {
        _material.SetShaderParameter("lawn_tint", new Vector3(lawns.R, lawns.G, lawns.B));
        _material.SetShaderParameter("snow", snow);
    }

    /// <summary>Lay out the patch, that many metres across from its middle to its rim.</summary>
    void Reach(float reach)
    {
        if (reach == _reach) return;
        _reach = reach;
        if (reach <= 0) { Multimesh = null; return; }
        var spots = new List<Vector3>();
        var n = Mathf.CeilToInt(reach / Cell);
        for (var i = -n; i <= n; i++)
            for (var j = -n; j <= n; j++)
                if (i * i + j * j <= n * n) spots.Add(new Vector3(i * Cell, 0, j * Cell));
        // (Twelve numbers each: the turn's three rows, with the place at their ends.)
        var buffer = new float[spots.Count * 12];
        for (var i = 0; i < spots.Count; i++)
        {
            buffer[i * 12] = buffer[i * 12 + 5] = buffer[i * 12 + 10] = 1;
            (buffer[i * 12 + 3], buffer[i * 12 + 11]) = (spots[i].X, spots[i].Z);
        }
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Tuft(), InstanceCount = spots.Count, Buffer = buffer };
        CustomAabb = new Aabb(new Vector3(-reach, -0.1f, -reach), new Vector3(reach * 2, 0.6f, reach * 2));
        _material.SetShaderParameter("reach", reach);
    }

    /// <summary>Slide the patch to where the camera looks (every frame).</summary>
    public void Follow(Camera3D camera, Vector3 wind)
    {
        Reach(PictureSettings.Applied switch { PictureQuality.High => 15f, PictureQuality.Medium => 8f, _ => 0f });
        var eye = camera.GlobalPosition;
        var shown = _reach > 0 && eye.Y < 11f;
        if (Visible != shown) Visible = shown;
        if (!shown) return;
        var look = -camera.GlobalBasis.Z;
        // Where the gaze meets the ground, but no further than keeps the near grass in the patch.
        var ahead = Mathf.Min(look.Y < -0.05f ? eye.Y / -look.Y : _reach, _reach * 0.75f);
        var at = eye + new Vector3(look.X, 0, look.Z) * ahead;
        GlobalPosition = new Vector3(Mathf.Round(at.X / Cell) * Cell, 0, Mathf.Round(at.Z / Cell) * Cell);
        _material.SetShaderParameter("middle", at with { Y = 0 });
        _material.SetShaderParameter("wind", new Vector2(wind.X, wind.Z));
    }

    /// <summary>Five leaning blades, a metre tall and to be scaled down.</summary>
    static ArrayMesh Tuft()
    {
        var at = new List<Vector3>();
        var random = new Random(5);
        for (var b = 0; b < 5; b++)
        {
            var turn = b * 1.2566f + (float)random.NextDouble() * 0.6f;
            var side = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            var lean = new Vector3(-side.Z, 0, side.X);
            var foot = lean * (0.02f + 0.05f * (float)random.NextDouble()) + side * ((float)random.NextDouble() - 0.5f) * 0.09f;
            var tall = 0.62f + 0.38f * (float)random.NextDouble();
            at.Add(foot - side * 0.011f);
            at.Add(foot + lean * (0.05f + 0.07f * (float)random.NextDouble()) + new Vector3(0, tall, 0));
            at.Add(foot + side * 0.011f);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = at.ConvertAll((_) => Vector3.Up).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Where no grass stands, drawn once from the lane's own floors, slabs and paths.</summary>
    static byte[] Bare(LaneIndex lane)
    {
        var (w, h) = ((int)Plan.Size.X * Fine, (int)Plan.Size.Y * Fine);
        var data = new byte[w * h];
        void Fill(float minX, float minZ, float maxX, float maxZ)
        {
            int Px(float x, float from, int most) => Mathf.Clamp(Mathf.RoundToInt((x - from) * Fine), 0, most);
            var (x0, x1) = (Px(minX, Plan.Position.X, w), Px(maxX, Plan.Position.X, w));
            for (var y = Px(minZ, Plan.Position.Y, h); y < Px(maxZ, Plan.Position.Y, h); y++) if (x1 > x0) Array.Fill(data, Kept, y * w + x0, x1 - x0);
        }
        Fill(-50, -10.6f, 142, -0.95f);
        foreach (var r in Land.Paved) Fill(r.X - 0.06f, r.Y - 0.06f, r.Z + 0.06f, r.W + 0.06f);
        foreach (var s in lane.Structures.Values) if (s.Plan.Size != Vector2.Zero && s.Kind != StructureKind.Street) Fill(s.Plan.Position.X - 0.3f, s.Plan.Position.Y - 0.3f, s.Plan.End.X + 0.3f, s.Plan.End.Y + 0.3f);
        foreach (var site in Hearth.Core.Sim.Workplaces.WORK_SITES) Fill((float)site.MinX - 0.3f, (float)site.MinZ - 0.3f, (float)site.MaxX + 0.3f, (float)site.MaxZ + 0.3f);
        Fill((float)Hearth.Core.Sim.ClubPlan.MinX - 0.3f, (float)Hearth.Core.Sim.ClubPlan.MinZ - 0.3f, (float)Hearth.Core.Sim.ClubPlan.MaxX + 0.3f, (float)Hearth.Core.Sim.ClubPlan.MaxZ + 0.3f);
        foreach (var (mesh, _) in lane.Meshes)
        {
            var name = LaneMaterials.Authored(mesh.Mesh?.GetSurfaceCount() > 0 ? mesh.GetActiveMaterial(0) : null)?.ResourceName ?? "";
            if (!name.Contains("Path") && !name.StartsWith("Stone_") && !name.StartsWith("Doormat")) continue;
            var box = LaneIndex.WorldBox(mesh);
            if (box.Size.X < 20) Fill(box.Position.X, box.Position.Z, box.End.X, box.End.Z);
        }
        return data;
    }
}
