using System.Collections.Generic;
using Godot;
using Hearth.Build;
using Hearth.People;

namespace Hearth.View;

/// <summary>Someone riding along the lane: who, where the sim has them, their heading, and whether they are getting in or out (and for how long).</summary>
public readonly record struct Rider(string Id, float X, float Z, float Yaw, CabStage Stage = CabStage.Drives, float Time = 0);

/// <summary>
/// The lane cab (street-ride.ts): one small carriage per person riding, on the carriageway where the
/// sim has them, its wheels turning and a lamp on the front. The people view draws the rider and a driver in it,
/// where this says they sit (<see cref="Seat"/>): only as near as one sees into a car, for from further off its panes are dark.
/// </summary>
public partial class StreetRides : Node3D, ICabs
{
    sealed class Cab
    {
        public required Node3D Root;
        public required bool Police;
        public required SpotLight3D Beam;
        public readonly List<Node3D> Wheels = new();
        public readonly List<(MeshInstance3D Mesh, int Surface, bool Beacon, Material Off, Material On)> Lamps = new();
        public float Spin;
        public bool Placed, Seen;
        public bool? Night, Flash;
        public required Node3D Door;
        public required Vector3 Passenger, Wheel;
        public CabStage Stage;
        public float Time;
        /// <summary>Near enough to see who is in it, and which driver sits in it (-1: none yet).</summary>
        public bool Near;
        public int Driver = -1;
    }

    /// <summary>A car's near model is drawn up to here (HomeCopies), and a little further for a camera above it.</summary>
    const float SeenInside = HomeCopies.Far + 1.5f;

    /// <summary>At most this many drivers are drawn, in the cars nearest first come. They are the same few people every day.</summary>
    public const int Drivers = 3;
    public static readonly string[] DriverIds = { "driver-0", "driver-1", "driver-2" };
    /// <summary>People of the town, in everyday clothes. Their figures come with the game (<see cref="Hearth.Play.BakeFigures"/>).</summary>
    public static Hearth.Core.Sim.Appearance DriverLook(int driver) => Hearth.Core.Sim.Townsfolk.Looks[(2 * driver + 1) % Hearth.Core.Sim.Townsfolk.Looks.Count];
    readonly Cab?[] _driven = new Cab?[Drivers];

    public bool Seat(string id, out CabSeat seat)
    {
        seat = default;
        var driver = System.Array.IndexOf(DriverIds, id);
        var cab = driver >= 0 ? _driven[driver] : _cabs.GetValueOrDefault(id);
        if (cab == null || !CabDoor.Visible(PictureSettings.ShowCabOccupants, cab.Near, driver >= 0, cab.Stage)) return false;
        seat = new CabSeat { Cab = cab.Root.Transform, Hips = driver >= 0 ? cab.Wheel : cab.Passenger, Driver = driver >= 0, Stage = driver >= 0 ? CabStage.Drives : cab.Stage, Time = cab.Time };
        return true;
    }

    /// <summary>A driver for a car one can see into: the one who would be its own if they are free, else another, else one whose car is far off by now.</summary>
    void FindDriver(string id, Cab cab)
    {
        var own = id.Length + id[0] + id[^1];
        for (var round = 0; round < 2; round++)
            for (var i = 0; i < Drivers; i++)
            {
                var slot = (own + i) % Drivers;
                if (_driven[slot] is { } other && (round == 0 || other.Near)) continue;
                if (_driven[slot] is { } had) had.Driver = -1;
                _driven[slot] = cab;
                cab.Driver = slot;
                return;
            }
    }

    void Drop(Cab cab)
    {
        if (cab.Driver >= 0) _driven[cab.Driver] = null;
        cab.Root.QueueFree();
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

    readonly List<Node3D> _warm = new();
    int _warmFor = 30;

    Cab Build(string id, bool police)
    {
        var stem = police ? "town-patrol" : "town-cab";
        var root = BuildKit.Shared.Make(stem) ?? throw new System.InvalidOperationException($"Missing {stem}");
        root.Name = $"ride-{id}";
        HomeCopies.Add(root, stem, null);
        // The shadow map only needs the rolling silhouette. Do not redraw the
        // grille, wipers and hub bolts at furniture inspection detail in each cascade.
        root.GetNode<MeshInstance3D>("Shade").LodBias = .08f;
        var light = new SpotLight3D { Position = new Vector3(0, .67f, 1.45f), LightColor = new Color(1f, .86f, .6f),
            LightEnergy = 1.6f, SpotRange = 9f, SpotAngle = 32f, RotationDegrees = new Vector3(-8, 180, 0) };
        root.AddChild(light);
        Vector3 At(string marker) => ((Node3D)root.FindChild(marker, true, false)).Position;
        var cab = new Cab
        {
            Root = root, Beam = light, Police = police, Door = (Node3D)root.FindChild("DoorFrontR", true, false),
            Passenger = At("SeatFront"), Wheel = At("SeatDriver"),
        };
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
                    // Only the lit copy is on the car when it enters the tree. Give
                    // the unlit copy the same shader before the first daytime ride.
                    MaterialVariants.Normalize(off);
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
    public void Sync(List<Rider> riders, float dt, bool night, Vector3 eye)
    {
        _clock = (_clock + dt) % .5f;
        if (_warm.Count > 0 && --_warmFor < 0)
        {
            foreach (var root in _warm) root.QueueFree();
            _warm.Clear();
        }
        foreach (var (_, cab) in _cabs) cab.Seen = false;
        foreach (var rider in riders)
        {
            var police = _police.TryGetValue(rider.Id, out var flashing);
            if (!_cabs.TryGetValue(rider.Id, out var cab) || cab.Police != police)
            {
                if (cab != null) Drop(cab);
                cab = Build(rider.Id, police);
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
            cab.Placed = cab.Seen = true;
            // (The sim's clock goes in steps. Between them the door's goes on by itself, and never far from it.)
            cab.Time = cab.Stage != rider.Stage ? rider.Time : Mathf.Clamp(cab.Time + dt, rider.Time - .12f, rider.Time + .06f);
            cab.Stage = rider.Stage;
            cab.Door.Rotation = new Vector3(0, CabDoor.Wide * CabDoor.Open(cab.Stage, cab.Time), 0);
            cab.Near = PictureSettings.ShowCabOccupants && eye.DistanceSquaredTo(next) < SeenInside * SeenInside;
            if (cab.Near && cab.Driver < 0) FindDriver(rider.Id, cab);
            var yaw = cab.Root.Rotation.Y;
            float turn = snap ? 0 : Mathf.AngleDifference(yaw, rider.Yaw);
            // (As far behind as its place is: turning later than it moved, it swung over the kerb.)
            cab.Root.Rotation = new Vector3(0, snap ? rider.Yaw : yaw + turn * Mathf.Min(1f, dt * 10f), 0);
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
        _gone.Clear();
        foreach (var (id, cab) in _cabs) if (!cab.Seen) _gone.Add(id);
        foreach (var id in _gone)
        {
            Drop(_cabs[id]);
            _cabs.Remove(id);
            _police.Remove(id);
        }
    }

    readonly List<string> _gone = new();

    public int Count => _cabs.Count;
}
