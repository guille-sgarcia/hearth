using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>Someone riding along the lane: who, where the sim has them, and their heading.</summary>
public readonly record struct Rider(string Id, float X, float Z, float Yaw, bool Police = false);

/// <summary>
/// The lane cab (street-ride.ts): one small carriage per person riding, on the carriageway where the
/// sim has them, its wheels turning and a lamp on the front. The rider is hidden by the people view
/// while they ride; this draws what carries them. In-code geometry, no model.
/// </summary>
public partial class StreetRides : Node3D
{
    sealed class Cab
    {
        public required Node3D Root;
        public required List<Node3D> Wheels;
        public float Spin;
        public bool Placed;
    }

    readonly Dictionary<string, Cab> _cabs = new();

    static StandardMaterial3D Mat(string hex, float rough, float metal = 0f, string? glow = null, float glowEnergy = 0f)
    {
        var mat = new StandardMaterial3D { AlbedoColor = new Color(hex), Roughness = rough, Metallic = metal };
        if (glow != null)
        {
            mat.EmissionEnabled = true;
            mat.Emission = new Color(glow);
            mat.EmissionEnergyMultiplier = glowEnergy;
        }
        return mat;
    }

    static readonly StandardMaterial3D Body = Mat("#c4552a", 0.62f, 0.08f);
    static readonly StandardMaterial3D PoliceBody = Mat("#244561", .56f, .18f);
    static readonly StandardMaterial3D Beacon = Mat("#76c8ff", .32f, 0, "#45adff", 1.35f);
    static readonly StandardMaterial3D Cabin = Mat("#efe6d4", 0.84f, 0.02f);
    static readonly StandardMaterial3D Roof = Mat("#163828", 0.68f);
    static readonly StandardMaterial3D Lamp = Mat("#e6c56a", 0.35f, 0.4f, "#ffcf7a", 1.4f);
    static readonly StandardMaterial3D Pennant = Mat("#f0c94a", 0.55f, 0f, "#8a6a18", 0.25f);
    static readonly StandardMaterial3D Tyre = Mat("#1a1c1e", 0.9f);
    static readonly StandardMaterial3D Glass = new() { AlbedoColor = new Color(0.55f, 0.65f, 0.7f, 0.45f), Roughness = 0.1f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };

    static MeshInstance3D Piece(Node3D parent, Mesh mesh, Vector3 at, StandardMaterial3D mat)
    {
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
        root.AddChild(light);
        var wheels = new List<Node3D>();
        var wheel = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.28f, Height = 0.12f, RadialSegments = 14 };
        foreach (var (x, z) in new[] { (0.52f, 0.72f), (-0.52f, 0.72f), (0.52f, -0.72f), (-0.52f, -0.72f) })
        {
            var hub = new Node3D { Position = new Vector3(x, 0.28f, z) };
            root.AddChild(hub);
            var tyre = Piece(hub, wheel, Vector3.Zero, Tyre);
            tyre.Rotation = new Vector3(0, 0, Mathf.Pi / 2);
            wheels.Add(hub);
        }
        return new Cab { Root = root, Wheels = wheels };
    }

    /// <summary>Put a cab under each rider, eased toward where the sim has them; drop the rest.</summary>
    public void Sync(IReadOnlyList<Rider> riders, float dt, bool night)
    {
        var seen = new HashSet<string>();
        foreach (var rider in riders)
        {
            seen.Add(rider.Id);
            if (!_cabs.TryGetValue(rider.Id, out var cab))
            {
                cab = Build(rider.Id, rider.Police);
                AddChild(cab.Root);
                _cabs[rider.Id] = cab;
            }
            var want = new Vector3(rider.X, 0, rider.Z);
            var was = cab.Root.Position;
            // Ease between the sim's substeps; snap a jump (a new ride, a load).
            var next = !cab.Placed || was.DistanceTo(want) > 3f ? want : was.Lerp(want, Mathf.Min(1f, dt * 10f));
            var moved = next.DistanceTo(was);
            cab.Root.Position = next;
            cab.Placed = true;
            var yaw = cab.Root.Rotation.Y;
            cab.Root.Rotation = new Vector3(0, Mathf.LerpAngle(yaw, rider.Yaw, Mathf.Min(1f, dt * 6f)), 0);
            cab.Spin += moved / 0.28f;
            foreach (var hub in cab.Wheels) hub.Rotation = new Vector3(cab.Spin, 0, 0);
            foreach (var child in cab.Root.GetChildren()) if (child is SpotLight3D lamp) lamp.Visible = night;
        }
        foreach (var id in new List<string>(_cabs.Keys))
        {
            if (seen.Contains(id)) continue;
            _cabs[id].Root.QueueFree();
            _cabs.Remove(id);
        }
    }

    public int Count => _cabs.Count;
}
