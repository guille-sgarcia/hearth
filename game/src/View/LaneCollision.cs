using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// Static collision for the city, on layers the camera and props can tell apart:
/// everything solid is on <see cref="WorldLayer"/>; exterior walls are also on
/// <see cref="SolidLayer"/>, the only thing that pulls the play camera in (as the
/// web build's <c>solids</c>), and door leaves are on <see cref="DoorLayer"/> with
/// their own moving bodies (<see cref="LaneDoors"/>). Glass and door leaves get no
/// static shape.
/// </summary>
public sealed class LaneCollision
{
    public const uint WorldLayer = 1;
    public const uint SolidLayer = 2;
    public const uint DoorLayer = 4;

    readonly Dictionary<string, List<Rid>> _solidsOf = new();

    public LaneCollision(LaneIndex lane)
    {
        var solids = new HashSet<MeshInstance3D>(lane.Solids);
        foreach (var (mesh, kind) in lane.Meshes)
        {
            if (mesh.Mesh is null || kind is "door_panel" or "goods" || lane.Glass.Contains(mesh)) continue;
            var shape = mesh.Mesh.CreateTrimeshShape();
            if (shape is null) continue;
            var solid = solids.Contains(mesh);
            var body = new StaticBody3D
            {
                Name = "Collision",
                CollisionLayer = WorldLayer | (solid ? SolidLayer : 0),
                CollisionMask = 0,
            };
            body.AddChild(new CollisionShape3D { Shape = shape });
            mesh.AddChild(body);
            if (!solid) continue;
            var structure = HearthMeta.Structure(mesh);
            if (!_solidsOf.TryGetValue(structure, out var list)) _solidsOf[structure] = list = new List<Rid>();
            list.Add(body.GetRid());
        }
    }

    /// <summary>The wall bodies of a structure: the house the person is in or beside never pulls the camera in.</summary>
    public IReadOnlyList<Rid> SolidsOf(string? structure) =>
        structure is not null && _solidsOf.TryGetValue(structure, out var list) ? list : System.Array.Empty<Rid>();
}
