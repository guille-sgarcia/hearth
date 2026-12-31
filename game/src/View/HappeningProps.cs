using System.Collections.Generic;
using Godot;
using Hearth.Build;

namespace Hearth.View;

/// <summary>A happening the view dresses: its id, kind ("market", "bonfire"...), where, and how wide.</summary>
public readonly record struct HappeningSpot(string Id, string Kind, float X, float Z, float Radius, bool Covered);

/// <summary>
/// What a happening puts on the Green while it is on: market stalls from the building kit and, from simple in-code
/// geometry, a ringed fire with logs, flames and a flickering light, lantern posts, picnic blankets, planting beds. Built when a happening starts and taken down when it ends.
/// </summary>
public partial class HappeningProps : Node3D
{
    readonly Dictionary<string, Node3D> _up = new();
    readonly List<(OmniLight3D Light, float Base, float Seed)> _flames = new();
    float _time;

    static readonly Dictionary<string, StandardMaterial3D> materials = new();

    static StandardMaterial3D Mat(string hex, float rough = 0.8f, float glow = 0f)
    {
        var key = $"{hex}/{rough}/{glow}";
        if (materials.TryGetValue(key, out var mat)) return mat;
        mat = new StandardMaterial3D { AlbedoColor = new Color(hex), Roughness = rough };
        if (glow > 0)
        {
            mat.EmissionEnabled = true;
            mat.Emission = new Color(hex);
            mat.EmissionEnergyMultiplier = glow;
        }
        materials[key] = mat;
        return mat;
    }

    static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 at, StandardMaterial3D mat, float yaw = 0)
    {
        var mesh = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = at, Rotation = new Vector3(0, yaw, 0) };
        parent.AddChild(mesh);
        return mesh;
    }

    static MeshInstance3D Cylinder(Node3D parent, float radius, float height, Vector3 at, StandardMaterial3D mat, Vector3 rotation = default)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 10 },
            MaterialOverride = mat,
            Position = at,
            Rotation = rotation,
        };
        parent.AddChild(mesh);
        return mesh;
    }

    /// <summary>Put up what is on now and take down what is over.</summary>
    public void Sync(IReadOnlyList<HappeningSpot> on)
    {
        var keep = new HashSet<string>();
        foreach (var spot in on)
        {
            keep.Add(spot.Id);
            if (_up.ContainsKey(spot.Id)) continue;
            var node = Build(spot);
            if (node == null) continue;
            node.Position = new Vector3(spot.X, 0, spot.Z);
            AddChild(node);
            _up[spot.Id] = node;
        }
        foreach (var id in new List<string>(_up.Keys))
        {
            if (keep.Contains(id)) continue;
            var node = _up[id];
            _flames.RemoveAll((f) => f.Light.IsAncestorOf(node) || node.IsAncestorOf(f.Light));
            node.QueueFree();
            _up.Remove(id);
        }
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        foreach (var (light, energy, seed) in _flames)
        {
            var flicker = 0.82f + 0.1f * Mathf.Sin(_time * 7.3f + seed) + 0.08f * Mathf.Sin(_time * 13.1f + seed * 2f);
            light.LightEnergy = energy * flicker;
        }
    }

    Node3D? Build(HappeningSpot spot) => spot.Kind switch
    {
        "market" => Market(spot, spot.Covered ? 2 : 3),
        "cider" => Market(spot, 1),
        "bonfire" => spot.Covered ? Lanterns(spot, 4) : Fire(spot),
        "lanterns" => Lanterns(spot, 6),
        "picnic" => Blankets(spot),
        "planting" => Beds(spot),
        _ => null,
    };

    /// <summary>The Green's stalls (art/fittings/green.py): each has its own stripe and its own goods.</summary>
    static readonly string[] Stalls = { "market-stall", "market-stall-orchard", "market-stall-garden" };

    /// <summary>Read the stalls and make their far copies while the lane loads, not on a Saturday morning in play.</summary>
    public override void _Ready()
    {
        foreach (var stem in Stalls) Stall(stem).Free();
    }

    static Node3D Stall(string stem)
    {
        var stall = BuildKit.Shared.Make(stem) ?? throw new System.InvalidOperationException($"Missing {stem}");
        HomeCopies.Add(stall, stem, null);
        // The shadow needs the frame and the awning's scallops, not each plum.
        stall.GetNode<MeshInstance3D>("Shade").LodBias = .08f;
        return stall;
    }

    /// <summary>Stalls round the spot, each facing its middle. A single one (the cider) sells from the orchard.</summary>
    static Node3D Market(HappeningSpot spot, int stalls)
    {
        var root = new Node3D { Name = $"Market_{spot.Id}" };
        var ring = stalls == 1 ? 0f : Mathf.Min(2.6f, spot.Radius * 0.62f);
        for (var i = 0; i < stalls; i++)
        {
            var angle = stalls == 1 ? Mathf.Pi : i * Mathf.Tau / stalls + 0.17f; // (The blossom tree stands in the gap between two.)
            var stall = Stall(Stalls[stalls == 1 ? 1 : i % Stalls.Length]);
            stall.Position = new Vector3(Mathf.Sin(angle) * ring, 0, Mathf.Cos(angle) * ring);
            stall.Rotation = new Vector3(0, angle + Mathf.Pi, 0);
            root.AddChild(stall);
        }
        return root;
    }

    /// <summary>A ring of stones, crossed logs, flames that lick upward, and a warm flickering light.</summary>
    Node3D Fire(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Fire_{spot.Id}" };
        var stone = Mat("#77706a", 0.95f);
        for (var i = 0; i < 10; i++)
        {
            var a = i * Mathf.Tau / 10;
            Box(root, new Vector3(0.26f, 0.16f, 0.2f), new Vector3(Mathf.Sin(a) * 0.62f, 0.08f, Mathf.Cos(a) * 0.62f), stone, a);
        }
        var log = Mat("#4a3426", 0.95f);
        for (var i = 0; i < 4; i++)
        {
            var a = i * Mathf.Pi / 4;
            Cylinder(root, 0.07f, 0.95f, new Vector3(0, 0.16f + i * 0.04f, 0), log, new Vector3(0, a, Mathf.Pi / 2 - 0.25f));
        }
        Box(root, new Vector3(0.5f, 0.04f, 0.5f), new Vector3(0, 0.06f, 0), Mat("#ff7a2a", 0.6f, 3f));
        var flames = new GpuParticles3D
        {
            Amount = 70,
            Lifetime = 0.9f,
            Position = new Vector3(0, 0.25f, 0),
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.22f,
                Direction = new Vector3(0, 1, 0),
                Spread = 12f,
                InitialVelocityMin = 0.6f,
                InitialVelocityMax = 1.1f,
                Gravity = new Vector3(0, 0.4f, 0),
                ScaleMin = 0.6f,
                ScaleMax = 1.2f,
                ScaleCurve = new CurveTexture { Curve = Shrink() },
                Color = new Color(1f, 0.55f, 0.18f),
            },
            DrawPass1 = new QuadMesh
            {
                Size = new Vector2(0.28f, 0.36f),
                Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                    VertexColorUseAsAlbedo = true,
                    AlbedoTexture = Glow(),
                },
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(flames);
        var light = new OmniLight3D { Position = new Vector3(0, 0.8f, 0), LightColor = new Color(1f, 0.62f, 0.3f), LightEnergy = 2.2f, OmniRange = 7f, ShadowEnabled = false };
        root.AddChild(light);
        _flames.Add((light, 2.2f, spot.X));
        return root;
    }

    /// <summary>Posts round the spot, each hung with a glowing paper lantern.</summary>
    Node3D Lanterns(HappeningSpot spot, int posts)
    {
        var root = new Node3D { Name = $"Lanterns_{spot.Id}" };
        var post = Mat("#3b3430");
        string[] paper = { "#f2b14a", "#e8794a", "#f3d27a" };
        var ring = Mathf.Min(2.4f, spot.Radius * 0.7f);
        for (var i = 0; i < posts; i++)
        {
            var a = i * Mathf.Tau / posts;
            var at = new Vector3(Mathf.Sin(a) * ring, 0, Mathf.Cos(a) * ring);
            Cylinder(root, 0.03f, 1.9f, at + new Vector3(0, 0.95f, 0), post);
            var lamp = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.14f, Height = 0.32f }, MaterialOverride = Mat(paper[i % paper.Length], 0.7f, 2.2f), Position = at + new Vector3(0, 1.72f, 0) };
            root.AddChild(lamp);
        }
        var light = new OmniLight3D { Position = new Vector3(0, 1.6f, 0), LightColor = new Color(1f, 0.75f, 0.45f), LightEnergy = 1.2f, OmniRange = 5.5f };
        root.AddChild(light);
        _flames.Add((light, 1.2f, spot.Z));
        return root;
    }

    /// <summary>A few blankets on the grass with a basket each.</summary>
    Node3D Blankets(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Picnic_{spot.Id}" };
        string[] cloth = { "#c0504a", "#3f6f8f", "#d9b24c", "#5b8a4f" };
        for (var i = 0; i < 4; i++)
        {
            var a = i * Mathf.Tau / 4 + 0.3f;
            var at = new Vector3(Mathf.Sin(a) * 2.4f, 0.015f, Mathf.Cos(a) * 2.4f);
            Box(root, new Vector3(1.3f, 0.02f, 1.0f), at, Mat(cloth[i], 0.95f), a);
            Box(root, new Vector3(0.3f, 0.2f, 0.22f), at + new Vector3(0.3f, 0.1f, 0.1f), Mat("#a3804f"), a);
        }
        return root;
    }

    /// <summary>Raised beds of fresh soil with seedlings, for planting day.</summary>
    Node3D Beds(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Beds_{spot.Id}" };
        for (var i = 0; i < 3; i++)
        {
            var at = new Vector3(-2.2f + i * 2.2f, 0, -1.2f);
            Box(root, new Vector3(1.6f, 0.22f, 0.8f), at + new Vector3(0, 0.11f, 0), Mat("#7a5a3e"));
            Box(root, new Vector3(1.5f, 0.04f, 0.7f), at + new Vector3(0, 0.22f, 0), Mat("#3e2c20", 0.98f));
            for (var s = 0; s < 5; s++)
                Box(root, new Vector3(0.08f, 0.12f, 0.08f), at + new Vector3(-0.6f + s * 0.3f, 0.29f, (s % 2) * 0.2f - 0.1f), Mat("#5d9a3e", 0.7f));
        }
        return root;
    }

    static Curve Shrink()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0, 0.7f));
        curve.AddPoint(new Vector2(0.3f, 1f));
        curve.AddPoint(new Vector2(1, 0f));
        return curve;
    }

    static Texture2D? _glow;

    static Texture2D Glow()
    {
        if (_glow != null) return _glow;
        var image = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        for (var y = 0; y < 32; y++)
        for (var x = 0; x < 32; x++)
        {
            var d = new Vector2((x + 0.5f) / 32f - 0.5f, (y + 0.5f) / 32f - 0.5f).Length() * 2f;
            image.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp(1f - d, 0f, 1f) * Mathf.Clamp(1f - d, 0f, 1f)));
        }
        return _glow = ImageTexture.CreateFromImage(image);
    }
}
