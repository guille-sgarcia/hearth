using System.Collections.Generic;
using Godot;
using Hearth.Build;

namespace Hearth.View;

/// <summary>Someone riding along the lane: who, where the sim has them, and their heading.</summary>
public readonly record struct Rider(string Id, float X, float Z, float Yaw, bool Police = false);

/// <summary>
/// The lane cab (street-ride.ts): one small carriage per person riding, on the carriageway where the
/// sim has them, its wheels turning and a lamp on the front. The rider is hidden by the people view
/// while they ride; this draws what carries them.
/// </summary>
public partial class StreetRides : Node3D
{
    sealed class Cab
    {
        public required Node3D Root;
        public required bool Police;
        public required SpotLight3D Beam;
        public readonly List<Node3D> Wheels = new();
        public readonly List<(MeshInstance3D Mesh, int Surface, bool Beacon, Material Off, Material On)> Lamps = new();
        public float Spin;
        public bool Placed;
        public bool? Night, Flash;
    }

    /// <summary>As modelled (art/fittings/street.py).</summary>
    const float WheelRadius = .3024f;

    readonly Dictionary<string, Cab> _cabs = new();
    readonly Dictionary<string, bool> _police = new();
    readonly Dictionary<Material, (Material Off, Material On)> _lights = new();
    float _clock;

    // Reserve the livery for this ride. Ordinary traffic never requests a patrol car.
    public void SetPolice(string id, bool police, bool flashing)
    {
        if (police) _police[id] = flashing;
        else _police.Remove(id);
    }

    public override void _Ready()
    {
        // Populate the kit, distance mesh and lamp caches while loading the lane. Both cars then stand under the ground for
        // some frames with their lamps lit, so that the driver has made their shaders before the first ride.
        foreach (var police in new[] { false, true })
        {
            var cab = Build("warm", police);
            cab.Root.Position = new Vector3(0, -40, 0);
            foreach (var lamp in cab.Lamps) lamp.Mesh.SetSurfaceOverrideMaterial(lamp.Surface, lamp.On);
            AddChild(cab.Root);
            _warm.Add(cab.Root);
        }
    }

<<<<<<< HEAD
    static readonly StandardMaterial3D Body = Mat("#c4552a", 0.62f, 0.08f);
    static readonly StandardMaterial3D PoliceBody = Mat("#244561", .56f, .18f);
    static readonly StandardMaterial3D Beacon = Mat("#76c8ff", .32f, 0, "#45adff", 1.35f);
    static readonly StandardMaterial3D Cabin = Mat("#efe6d4", 0.84f, 0.02f);
    static readonly StandardMaterial3D Roof = Mat("#163828", 0.68f);
    static readonly StandardMaterial3D Lamp = Mat("#e6c56a", 0.35f, 0.4f, "#ffcf7a", 1.4f);
    static readonly StandardMaterial3D Pennant = Mat("#f0c94a", 0.55f, 0f, "#8a6a18", 0.25f);
    static readonly StandardMaterial3D Tyre = Mat("#1a1c1e", 0.9f);
    static readonly StandardMaterial3D Glass = new() { AlbedoColor = new Color(0.55f, 0.65f, 0.7f, 0.45f), Roughness = 0.1f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
=======
    readonly List<Node3D> _warm = new();
    int _warmFor = 30;
>>>>>>> origin/swarm/next

    Cab Build(string id, bool police)
    {
<<<<<<< HEAD
        var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = at };
        parent.AddChild(node);
        return node;
    }

    static Cab Build(string id, bool police)
    {
        var root = new Node3D { Name = $"ride-{id}" };
        Piece(root, new BoxMesh { Size = new Vector3(1.15f, 0.48f, 2.55f) }, new Vector3(0, 0.48f, 0), police ? PoliceBody : Body);
        Piece(root, new BoxMesh { Size = new Vector3(0.96f, 0.62f, 1.15f) }, new Vector3(0, 0.92f, -0.12f), Cabin);
        // Windows either side and at the front of the cabin.
        Piece(root, new BoxMesh { Size = new Vector3(0.98f, 0.3f, 0.8f) }, new Vector3(0, 1.0f, -0.12f), Glass);
        Piece(root, new BoxMesh { Size = new Vector3(0.8f, 0.3f, 0.02f) }, new Vector3(0, 1.0f, 0.46f), Glass);
        Piece(root, new BoxMesh { Size = new Vector3(1.08f, 0.06f, 1.28f) }, new Vector3(0, 1.26f, -0.12f), Roof);
        Piece(root, new BoxMesh { Size = new Vector3(0.18f, 0.1f, 0.08f) }, new Vector3(0, 0.72f, 1.29f), Lamp);
        if (police) Piece(root, new BoxMesh { Size = new Vector3(.72f, .13f, .18f) }, new Vector3(0, 1.36f, -.12f), Beacon);
        else Piece(root, new BoxMesh { Size = new Vector3(0.06f, 0.55f, 0.36f) }, new Vector3(0, 1.62f, -0.7f), Pennant);
        var light = new SpotLight3D { Position = new Vector3(0, 0.72f, 1.34f), LightColor = new Color(1f, 0.86f, 0.6f), LightEnergy = 1.6f, SpotRange = 9f, SpotAngle = 32f };
        light.RotationDegrees = new Vector3(-8, 180, 0);
=======
        var stem = police ? "town-patrol" : "town-cab";
        var root = BuildKit.Shared.Make(stem) ?? throw new System.InvalidOperationException($"Missing {stem}");
        root.Name = $"ride-{id}";
        HomeCopies.Add(root, stem, null);
        // The shadow map only needs the rolling silhouette. Do not redraw the
        // grille, wipers and hub bolts at furniture inspection detail in each cascade.
        root.GetNode<MeshInstance3D>("Shade").LodBias = .08f;
        var light = new SpotLight3D { Position = new Vector3(0, .67f, 1.45f), LightColor = new Color(1f, .86f, .6f),
            LightEnergy = 1.6f, SpotRange = 9f, SpotAngle = 32f, RotationDegrees = new Vector3(-8, 180, 0) };
>>>>>>> origin/swarm/next
        root.AddChild(light);
        var cab = new Cab { Root = root, Beam = light, Police = police };
        foreach (var name in new[] { "FrontL", "FrontR", "RearL", "RearR" })
            cab.Wheels.Add((Node3D)root.FindChild(name, true, false));
        foreach (var mesh in BuildKit.Meshes(root))
        {
            if (mesh.Name == "Shade") continue;
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D { EmissionEnabled: true } mat) continue;
                if (!_lights.TryGetValue(mat, out var pair))
                {
                    var off = (BaseMaterial3D)mat.Duplicate();
                    var on = (BaseMaterial3D)mat.Duplicate();
                    off.EmissionEnergyMultiplier = 0;
                    on.EmissionEnergyMultiplier = mat.ResourceName == "Headlamps" ? 1.7f : 1.2f;
                    _lights[mat] = pair = (off, on);
                }
                cab.Lamps.Add((mesh, i, mat.ResourceName == "Beacon", pair.Off, pair.On));
            }
        }
        return cab;
    }

    /// <summary>Put a cab under each rider, eased toward where the sim has them; drop the rest.</summary>
    public void Sync(IReadOnlyList<Rider> riders, float dt, bool night)
    {
        _clock = (_clock + dt) % .5f;
        if (_warm.Count > 0 && --_warmFor < 0)
        {
            foreach (var root in _warm) root.QueueFree();
            _warm.Clear();
        }
        var seen = new HashSet<string>();
        foreach (var rider in riders)
        {
            seen.Add(rider.Id);
            var police = _police.TryGetValue(rider.Id, out var flashing);
            if (!_cabs.TryGetValue(rider.Id, out var cab) || cab.Police != police)
            {
<<<<<<< HEAD
                cab = Build(rider.Id, rider.Police);
=======
                cab?.Root.QueueFree();
                cab = Build(rider.Id, police);
>>>>>>> origin/swarm/next
                AddChild(cab.Root);
                _cabs[rider.Id] = cab;
            }
            var want = new Vector3(rider.X, 0, rider.Z);
            var was = cab.Root.Position;
            // Ease between the sim's substeps; snap a jump (a new ride, a load).
            var snap = !cab.Placed || was.DistanceTo(want) > 3f;
            var next = snap ? want : was.Lerp(want, Mathf.Min(1f, dt * 10f));
            var moved = next.DistanceTo(was);
            cab.Root.Position = next;
            cab.Placed = true;
            var yaw = cab.Root.Rotation.Y;
            float turn = snap ? 0 : Mathf.AngleDifference(yaw, rider.Yaw);
            cab.Root.Rotation = new Vector3(0, snap ? rider.Yaw : yaw + turn * Mathf.Min(1f, dt * 6f), 0);
            if (!snap) cab.Spin = (cab.Spin + moved / WheelRadius) % Mathf.Tau;
            for (int i = 0; i < cab.Wheels.Count; i++)
                cab.Wheels[i].Rotation = new Vector3(cab.Spin, i < 2 ? Mathf.Clamp(turn, -.28f, .28f) : 0, 0);
            bool flash = police ? flashing && _clock < .25f : night;
            if (cab.Night == night && cab.Flash == flash) continue;
            cab.Night = night;
            cab.Flash = flash;
            cab.Beam.Visible = night;
            foreach (var lamp in cab.Lamps)
                lamp.Mesh.SetSurfaceOverrideMaterial(lamp.Surface, (lamp.Beacon ? flash : night) ? lamp.On : lamp.Off);
        }
        foreach (var id in new List<string>(_cabs.Keys))
        {
            if (seen.Contains(id)) continue;
            _cabs[id].Root.QueueFree();
            _cabs.Remove(id);
            _police.Remove(id);
        }
    }

    public int Count => _cabs.Count;
}
