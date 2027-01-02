using System;
using System.Collections.Generic;
using Godot;
using Hearth.Build;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>A happening the view dresses: its id, kind ("market", "bonfire"...), where, and how wide.</summary>
public readonly record struct HappeningSpot(string Id, string Kind, float X, float Z, float Radius, bool Covered);

/// <summary>
/// What a happening puts on the Green while it is on: stalls, lanterns, picnic blankets and planting beds from the
/// building kit, and a ringed fire with logs, flames and a flickering light from simple in-code geometry. Built when a
/// happening starts and taken down when it ends.
/// </summary>
public partial class HappeningProps : Node3D
{
    readonly Dictionary<string, Node3D> _up = new();
    readonly List<(OmniLight3D Light, float Base, float Seed)> _flames = new();
    readonly HashSet<string> _picnics = new();
    float _time;

    /// <summary>The lawn's blades, which make way for what is laid on them.</summary>
    public Tufts? Grass { get; init; }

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
        var picnics = false;
        foreach (var spot in on)
        {
            keep.Add(spot.Id);
            if (_up.ContainsKey(spot.Id)) continue;
            var node = Build(spot);
            if (node == null) continue;
            node.Position = new Vector3(spot.X, 0, spot.Z);
            AddChild(node);
            _up[spot.Id] = node;
            if (spot.Kind == "picnic") picnics |= _picnics.Add(spot.Id);
        }
        foreach (var id in new List<string>(_up.Keys))
        {
            if (keep.Contains(id)) continue;
            var node = _up[id];
            _flames.RemoveAll((f) => f.Light.IsAncestorOf(node) || node.IsAncestorOf(f.Light));
            node.QueueFree();
            _up.Remove(id);
            picnics |= _picnics.Remove(id);
        }
        if (picnics) Grass?.Lay(Laid());
    }

    /// <summary>The blankets on the grass now, with room for the blades beside them to lean.</summary>
    List<(Vector2 At, Vector2 Half, float Turn)> Laid()
    {
        var laid = new List<(Vector2, Vector2, float)>();
        foreach (var id in _picnics)
            foreach (var child in _up[id].GetChildren())
                if (child is Node3D blanket) laid.Add((new Vector2(blanket.GlobalPosition.X, blanket.GlobalPosition.Z), new Vector2(0.8f, 0.6f), blanket.Rotation.Y));
        return laid;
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
        "market" or "cider" => Market(spot),
        "bonfire" => spot.Covered ? Lanterns(spot) : Fire(spot),
        "lanterns" => Lanterns(spot),
        "picnic" => Blankets(spot),
        "planting" => Beds(spot),
        _ => null,
    };

    /// <summary>The Green's stalls (art/fittings/green.py): each has its own stripe and its own goods.</summary>
    static readonly string[] Stalls = { "market-stall", "market-stall-orchard", "market-stall-garden" };
    static readonly string[] Blanket = { "picnic-blanket", "picnic-blanket-blue", "picnic-blanket-gold", "picnic-blanket-green" };
    static readonly string[] Paper = { "#f2b14a", "#e8794a", "#f3d27a" };

    /// <summary>Read what the happenings put up and make the far copies while the lane loads, not on a Saturday morning in play.</summary>
    public override void _Ready()
    {
        foreach (var stem in Stalls) Prop(stem).Free();
        foreach (var stem in Blanket) Prop(stem).Free();
        Prop("cider-stall").Free();
        Prop("planting-bed").Free();
        foreach (var paper in Paper) Lantern(paper).Free();
    }

    static Node3D Prop(string stem)
    {
        var prop = BuildKit.Shared.Make(stem) ?? throw new System.InvalidOperationException($"Missing {stem}");
        return Copied(prop, stem, null);
    }

    static Node3D Copied(Node3D prop, string stem, string? finish)
    {
        HomeCopies.Add(prop, stem, finish);
        // The shadow needs the frame and the awning's scallops, not each plum.
        prop.GetNode<MeshInstance3D>("Shade").LodBias = .08f;
        return prop;
    }

    /// <summary>A lantern on its post, its paper lit in this colour.</summary>
    static Node3D Lantern(string paper)
    {
        var lantern = BuildKit.Shared.Make("garden-lantern") ?? throw new System.InvalidOperationException("Missing garden-lantern");
        foreach (var mesh in BuildKit.Meshes(lantern))
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                if (mesh.Mesh.SurfaceGetMaterial(i)?.ResourceName == "Paper") mesh.SetSurfaceOverrideMaterial(i, Mat(paper, 0.7f, 2.2f));
        return Copied(lantern, "garden-lantern", paper);
    }

    /// <summary>Put it where the simulation has it (<see cref="OnTheGreen"/>): people walk round it there.</summary>
    static void Put(Node3D root, Node3D prop, HappeningSpot spot, Standing place)
    {
        prop.Position = new Vector3((float)place.X - spot.X, 0, (float)place.Z - spot.Z);
        prop.Rotation = new Vector3(0, (float)place.Yaw, 0);
        root.AddChild(prop);
    }

    static List<Standing> Stands(HappeningSpot spot) => OnTheGreen.For(spot.Kind, spot.X, spot.Z, spot.Radius, spot.Covered);

    /// <summary>The stalls of a market, each facing its middle; on a cider afternoon the one with the cask.</summary>
    static Node3D Market(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Market_{spot.Id}" };
        var places = Stands(spot);
        for (var i = 0; i < places.Count; i++) Put(root, Prop(spot.Kind == "cider" ? "cider-stall" : Stalls[i % Stalls.Length]), spot, places[i]);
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
    Node3D Lanterns(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Lanterns_{spot.Id}" };
        var posts = Stands(spot);
        for (var i = 0; i < posts.Count; i++) Put(root, Lantern(Paper[i % Paper.Length]), spot, posts[i]);
        var light = new OmniLight3D { Position = new Vector3(0, 1.6f, 0), LightColor = new Color(1f, 0.75f, 0.45f), LightEnergy = 1.2f, OmniRange = 5.5f };
        root.AddChild(light);
        _flames.Add((light, 1.2f, spot.Z));
        return root;
    }

    static readonly Dictionary<(string Kind, float X, float Z, bool Covered), (Vector2 At, float Yaw)[]> _places = new();

    /// <summary>
    /// The places to be at what a happening puts out (<see cref="OnTheGreen"/>), in the city, and the way to face there: two on
    /// each blanket, clear of its hamper and toward the middle; two on either side of each bed, near enough to have the hands in it.
    /// </summary>
    public static (Vector2 At, float Yaw)[] Places(HappeningSpot spot)
    {
        var key = (spot.Kind, spot.X, spot.Z, spot.Covered);
        if (_places.TryGetValue(key, out var known)) return known;
        if (_places.Count > 16) _places.Clear();
        var all = new List<(Vector2, float)>();
        void Put(Standing thing, double x, double z, double turn)
        {
            var at = thing.At(x, z);
            all.Add((new Vector2((float)at.X, (float)at.Z), (float)(thing.Yaw + turn)));
        }
        if (spot.Kind == "picnic")
            foreach (var blanket in OnTheGreen.Blankets(spot.X, spot.Z, spot.Covered))
            {
                Put(blanket, -0.34, 0.12, Math.PI - 0.2);
                // (In front of the hamper, which stands on this side.)
                Put(blanket, 0.36, -0.34, Math.PI + 0.2);
            }
        else if (spot.Kind == "planting")
            foreach (var bed in OnTheGreen.For(spot.Kind, spot.X, spot.Z, spot.Radius, spot.Covered))
                foreach (var x in new[] { -0.4, 0.4 }) { Put(bed, x, 0.68, Math.PI); Put(bed, x, -0.68, 0); }
        return _places[key] = all.ToArray();
    }

    /// <summary>A few blankets on the grass with a basket each.</summary>
    Node3D Blankets(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Picnic_{spot.Id}" };
        var places = OnTheGreen.Blankets(spot.X, spot.Z, spot.Covered);
        for (var i = 0; i < places.Count; i++) Put(root, Prop(Blanket[i % Blanket.Length]), spot, places[i]);
        return root;
    }

    /// <summary>Raised beds of fresh soil with seedlings, for planting day.</summary>
    static Node3D Beds(HappeningSpot spot)
    {
        var root = new Node3D { Name = $"Beds_{spot.Id}" };
        foreach (var place in Stands(spot)) Put(root, Prop("planting-bed"), spot, place);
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
