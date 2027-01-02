using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// The lane's electric light. Each <c>light_socket</c> empty in the city gets a
/// lamp: a room light under each ceiling (an omni with its own shadow only in the
/// house in view, where it is worth the cost), Ash's bedside lamp (short and warm,
/// on whenever its switch is, day or night), the workplaces' work lights, and a
/// spot under each street lantern. A pair of porch sconces is hung beside every
/// front door. The lanterns' glass and the sconces glow with the night.
/// </summary>
public sealed class LaneLights
{
    sealed class Lamp
    {
        public required Light3D Light;
        public required string Kind; // "", "bed", "work", "hall", "street", "porch"
        public required string Structure;
        public string Switch = "";
        public float Full;
        /// <summary>People come right up to it: after dark it falls off gently, and gives what it did this far off (0: left as it is). See <see cref="LampView.Soft"/>.</summary>
        public float Same;
        public float Falloff = 1, Gentlest = LampView.Beside;
    }

    readonly List<Lamp> _lamps = new();
    readonly List<StandardMaterial3D> _streetGlass = new();
    readonly StandardMaterial3D _sconceGlass;

    public LaneLights(LaneIndex lane, Node3D parent)
    {
        foreach (var (socket, lampKind, structure) in lane.Sockets)
        {
            var street = structure == "cinder-street";
            Light3D light;
            Lamp lamp;
            if (street)
            {
                // (No lamp has a LightSize: shadows that widen take many more reads of the map, and so few of them near the edge that it stood in steps.)
                // A lantern lights the pavement under it: a wide spot, its shadow cheap enough to keep.
                light = new SpotLight3D
                {
                    Name = "StreetLight",
                    LightColor = new Color("#ffbd74"),
                    SpotRange = 14f,
                    SpotAngle = 62f,
                    SpotAngleAttenuation = 0.8f,
                    SpotAttenuation = 1.0f,
                    LightVolumetricFogEnergy = 2.2f,
                    ShadowEnabled = true,
                    ShadowBlur = 1.5f,
                    ShadowBias = 0.04f,
                    ShadowNormalBias = 1.2f,
                    DistanceFadeEnabled = true,
                    DistanceFadeBegin = 45f,
                    DistanceFadeLength = 15f,
                    DistanceFadeShadow = 30f,
                };
                light.RotationDegrees = new Vector3(-90, 0, 0);
                light.Position = new Vector3(0, -0.12f, 0);
                lamp = new Lamp { Light = light, Kind = "street", Structure = structure, Full = 11f };
            }
            else
            {
                var omni = new OmniLight3D { Name = "RoomLight", ShadowEnabled = false, OmniAttenuation = 1.4f, ShadowBlur = 1.4f, ShadowBias = 0.2f, ShadowNormalBias = 3f };
                switch (lampKind)
                {
                    case "bed":
                        omni.LightColor = new Color("#ffb060");
                        omni.OmniRange = 3.6f;
                        omni.OmniAttenuation = 1.2f;
                        lamp = new Lamp { Light = omni, Kind = "bed", Structure = structure, Switch = "ash-lamp", Full = 1.6f, Same = 1.5f, Falloff = 1.2f };
                        break;
                    case "work":
                        omni.LightColor = new Color("#ffe6c4");
                        omni.OmniRange = 7.5f;
                        lamp = new Lamp { Light = omni, Kind = "work", Structure = structure, Full = 1.2f, Same = 2.5f, Falloff = 1.4f, Gentlest = LampView.Overhead };
                        break;
                    case "fire":
                        // An oven's or a stove's mouth: near, low, without a shadow.
                        omni.LightColor = new Color("#ff8a3c");
                        omni.OmniRange = 2.6f;
                        lamp = new Lamp { Light = omni, Kind = "fire", Structure = structure, Full = 1.5f };
                        break;
                    case "hall":
                        // One for a long room, wide and without a shadow: several with one each cost more and left the middle dark.
                        omni.LightColor = new Color("#ffdcb8");
                        omni.OmniRange = 9f;
                        omni.OmniAttenuation = 0.8f;
                        lamp = new Lamp { Light = omni, Kind = "hall", Structure = structure, Full = 2.3f };
                        break;
                    default:
                        omni.LightColor = new Color("#ffd2a8");
                        omni.OmniRange = 9f;
                        lamp = new Lamp { Light = omni, Kind = "", Structure = structure, Full = 2.2f, Same = 3f, Falloff = 1.4f, Gentlest = LampView.Overhead };
                        break;
                }
                light = omni;
                omni.DistanceFadeEnabled = true;
                omni.DistanceFadeBegin = 40f;
                omni.DistanceFadeLength = 12f;
            }
            // (Many still pieces stand around this one: its shadow is drawn in two halves instead of six sides, and its light ends at the walls.)
            if (structure == Hearth.Core.Sim.Club.ID && lampKind == "" && light is OmniLight3D lounge)
            {
                lounge.OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid;
                lounge.OmniRange = 7.5f;
            }
            light.LightEnergy = 0;
            socket.AddChild(light);
            _lamps.Add(lamp);
        }

        foreach (var mesh in lane.StreetGlow)
        {
            for (var i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++)
            {
                if (mesh.GetActiveMaterial(i) is not StandardMaterial3D source) continue;
                var mat = _streetGlass.Find(m => m.ResourceName == source.ResourceName + ".glow");
                if (mat is null)
                {
                    mat = (StandardMaterial3D)source.Duplicate();
                    mat.ResourceName = source.ResourceName + ".glow";
                    mat.EmissionEnabled = true;
                    mat.Emission = new Color("#ffb15a");
                    _streetGlass.Add(mat);
                }
                mesh.SetSurfaceOverrideMaterial(i, mat);
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }

        _sconceGlass = new StandardMaterial3D
        {
            ResourceName = "SconceGlass",
            AlbedoColor = new Color("#fff1dc"),
            Roughness = 0.25f,
            EmissionEnabled = true,
            Emission = new Color("#ffcf96"),
        };
        HangPorchSconces(lane, parent);
    }

    /// <summary>By workplace, the lamps on its street wall: they go with it (<see cref="WallCutaway.FrontDown"/>) and are batched with it.</summary>
    public IReadOnlyDictionary<string, Node3D> Fronts => _fronts;
    readonly Dictionary<string, Node3D> _fronts = new();

    /// <summary>Two sconces beside each house's and workplace's front door, as the web build's porch lights.</summary>
    void HangPorchSconces(LaneIndex lane, Node3D parent)
    {
        var group = new Node3D { Name = "PorchLights" };
        parent.AddChild(group);
        var metal = new StandardMaterial3D { AlbedoColor = new Color("#2b2724"), Metallic = 0.6f, Roughness = 0.4f };
        var body = new BoxMesh { Size = new Vector3(0.14f, 0.26f, 0.1f), Material = metal };
        var glass = new BoxMesh { Size = new Vector3(0.11f, 0.17f, 0.08f), Material = _sconceGlass };
        foreach (var structure in lane.Structures.Values)
        {
            if (structure.Kind is not (StructureKind.House or StructureKind.Workplace)) continue;
            var hung = group;
            if (structure.Kind == StructureKind.Workplace)
            {
                hung = _fronts[structure.Id] = new Node3D { Name = "Front_" + structure.Id };
                hung.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_kind"] = "front", ["hearth_structure"] = structure.Id });
                parent.AddChild(hung);
            }
            foreach (var door in structure.Doors)
            {
                if (structure.Plan.Size == Vector2.Zero) continue;
                // (A pair of doors has one pair of lamps.)
                var pair = structure.Doors.Count == 2;
                if (pair && door != structure.Doors[0]) continue;
                // The door's own frame: it stands in the wall on the street side; out is away from the plan's centre.
                var at = door.GlobalPosition;
                var north = Mathf.Abs(at.Z - structure.Plan.Position.Y) > Mathf.Abs(at.Z - structure.Plan.End.Y);
                var outZ = north ? 1f : -1f;
                // The door node sits at the hinge; the opening's middle is about half a leaf along +x.
                var middle = pair ? (at.X + structure.Doors[1].GlobalPosition.X) / 2 : (at + door.GlobalBasis.X.Normalized() * 0.52f).X;
                foreach (var side in new[] { -1.18f, 1.18f })
                {
                    var fixture = new Node3D { Name = "Sconce" };
                    var housing = new MeshInstance3D { Mesh = body };
                    var offset = new Vector3(0, 0, outZ * 0.05f);
                    if (HouseNumbers.Numbers.ContainsKey(structure.Id))
                    {
                        // The housing carries the glowing glass and the light through the cutaway.
                        var (wall, mount) = HouseNumbers.FrontMount(structure, group, Mathf.Sign(side), 1.9f);
                        wall.AddChild(housing);
                        housing.GlobalPosition = mount + offset;
                        lane.Dressings.Add(housing);
                        structure.FrontFittings.Add((housing, housing.GlobalPosition));
                        housing.AddChild(fixture);
                        fixture.Position = -offset;
                    }
                    else
                    {
                        hung.AddChild(fixture);
                        fixture.GlobalPosition = new Vector3(middle + side, structure.FloorTop + 1.72f, at.Z + outZ * 0.08f);
                        fixture.AddChild(housing);
                        housing.Position = offset;
                    }
                    fixture.AddChild(new MeshInstance3D { Mesh = glass, Position = new Vector3(0, -0.01f, outZ * 0.1f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                    var light = new OmniLight3D
                    {
                        Name = "PorchLight",
                        LightColor = new Color("#ffbf80"),
                        OmniRange = 6.5f,
                        OmniAttenuation = 1.1f,
                        Position = new Vector3(0, 0.02f, outZ * 0.25f),
                        ShadowEnabled = false,
                        LightEnergy = 0,
                        DistanceFadeEnabled = true,
                        DistanceFadeBegin = 35f,
                        DistanceFadeLength = 10f,
                    };
                    fixture.AddChild(light);
                    RegisterPorch(light, structure.Id);
                }
            }
        }
    }

    // An edited facade can be rebuilt or discarded while the lane stays alive.
    public void RegisterPorch(OmniLight3D light, string house)
    {
        var lamp = new Lamp { Light = light, Kind = "porch", Structure = house, Full = 1.9f };
        _lamps.Add(lamp);
        light.TreeExiting += () => _lamps.Remove(lamp);
    }

    /// <summary>
    /// Set every lamp for this hour. Room, street and porch lights follow the dark; the work
    /// lights burn through the day; a switched lamp is off whenever the sim says so. The
    /// rooms of the house in view (<paramref name="viewed"/>) cast shadows.
    /// </summary>
    public void Update(LaneState state, float dark, string? viewed)
    {
        foreach (var lamp in _lamps)
        {
            var on = lamp.Switch == "" || state.LampSwitch(lamp.Switch);
            var level = lamp.Kind switch
            {
                "bed" => 1f,
                "work" => 0.55f + dark * 0.45f,
                "fire" => 0.25f + dark * 0.75f,
                "hall" => 0.3f + dark * 0.7f,
                // The web build's 0.6 + dark * 11: a faint glow by day, full at night. (By day it lights little and costs every pixel in the room.)
                "" => 0.05f * (PictureSettings.Recipe.DayLamps ? 1 : Mathf.Clamp(dark * 20, 0, 1)) + dark * 0.95f,
                _ => Mathf.Clamp((dark - 0.15f) / 0.6f, 0f, 1f),
            };
            var energy = on ? lamp.Full * level : 0f;
            if (lamp.Same > 0)
            {
                (energy, float falloff) = LampView.Soft(energy, lamp.Falloff, lamp.Same, dark, lamp.Gentlest);
                if (lamp.Light is OmniLight3D omni && omni.OmniAttenuation != falloff) omni.OmniAttenuation = falloff;
            }
            lamp.Light.LightEnergy = energy;
            lamp.Light.Visible = energy > 0.01f;
            if (lamp.Kind is "" or "bed")
            {
                // Godot 4.7 invalidates the shadow map even when the setter receives the current value.
                bool shadows = viewed is not null && lamp.Structure == viewed && energy > 0.2f;
                if (lamp.Light.ShadowEnabled != shadows) lamp.Light.ShadowEnabled = shadows;
            }
        }
        var glow = 0.08f + dark * 7f;
        foreach (var mat in _streetGlass) mat.EmissionEnergyMultiplier = glow;
        _sconceGlass.EmissionEnergyMultiplier = dark * 4.5f;
    }
}
