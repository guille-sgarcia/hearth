using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.View;

/// <summary>
/// The painted number boards beside the houses' front doors (a port of
/// <c>house-number.ts</c>): a small wooden board with a cream face and dark
/// raised numerals, on the exterior wall just past the door, below the sconce.
/// </summary>
public static class HouseNumbers
{
    /// <summary>Each house's number on the lane.</summary>
    public static readonly IReadOnlyDictionary<string, string> Numbers = new Dictionary<string, string>
    {
        ["ash-house"] = "12",
        ["birch-house"] = "18",
        ["cedar-house"] = "24",
        ["maple-house"] = "11",
        ["willow-house"] = "17",
        ["moss-house"] = "23",
        ["orchard-house"] = "30",
    };

    /// <summary>Half the thickness of an exterior wall.</summary>
    const float HalfWall = 0.11f;

    /// <summary>Mount one board on each numbered house, beside its door.</summary>
    public static void Mount(LaneIndex lane, Node3D parent)
    {
        var wood = new StandardMaterial3D { AlbedoColor = new Color("#6a4a32"), Roughness = 0.62f };
        var cream = new StandardMaterial3D { AlbedoColor = new Color("#f6f1e6"), Roughness = 0.48f };
        var boardMesh = new BoxMesh { Size = new Vector3(0.38f, 0.24f, 0.028f), Material = wood };
        var faceMesh = new BoxMesh { Size = new Vector3(0.32f, 0.18f, 0.008f), Material = cream };
        foreach (var s in lane.Structures.Values)
        {
            if (!Numbers.TryGetValue(s.Id, out var label) || s.Doors.Count == 0) continue;
            var hinge = s.Doors[0].GlobalPosition;
            var south = hinge.Z < s.Plan.GetCenter().Y;
            var outward = south ? -1f : 1f;
            var at = new Vector3(hinge.X + 1.78f, 1.36f, hinge.Z + outward * (HalfWall + 0.02f));
            var plaque = new MeshInstance3D { Name = $"HouseNumber_{s.Id}", Mesh = boardMesh };
            // The face, wood and numerals disappear together with the wall behind them.
            var wall = s.Walls.FirstOrDefault(w => w.Name.ToString().EndsWith("_solid") &&
                LaneIndex.WorldBox(w).Grow(.25f).HasPoint(at));
            (wall ?? parent).AddChild(plaque);
            plaque.GlobalPosition = at;
            lane.Dressings.Add(plaque);
            // Local -Z is the street face.
            if (!south) plaque.RotationDegrees = new Vector3(0, 180, 0);
            plaque.AddChild(new MeshInstance3D { Name = "Face", Mesh = faceMesh, Position = new Vector3(0, 0, -0.016f) });
            plaque.AddChild(new Label3D
            {
                Name = "Numerals",
                Text = label,
                FontSize = 64,
                PixelSize = 0.0022f,
                Modulate = new Color("#2a2420"),
                OutlineSize = 0,
                Shaded = true,
                DoubleSided = false,
                Position = new Vector3(0, -0.002f, -0.0215f),
                RotationDegrees = new Vector3(0, 180, 0),
            });
        }
    }
}
