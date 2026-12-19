using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// front-steps.ts: each house's front flight where the sim's walker treads it (<c>Steps.FrontFlights</c>),
/// two stone treads from the pavement up to the finished floor, in place of the single stoop the
/// export buries in the ground. Houses with their own entry (Ash's covered stoop, the seated Birch
/// and Cedar paths) keep theirs.
/// </summary>
public static class FrontSteps
{
    static readonly Regex StepName = new("(^|_)step($|_)", RegexOptions.Compiled);

    public static Node3D Mount(Node3D city, Node3D parent)
    {
        var flights = Steps.FrontFlights().Where((flight) => !Steps.OWN_ENTRY.Contains(flight.Id)).ToList();
        var ids = flights.Select((flight) => flight.Id).ToList();
        var drop = new List<Node>();
        Walk(city, (node) =>
        {
            if (!StepName.IsMatch(node.Name)) return;
            if (ids.Any((id) => ((string)node.Name).StartsWith($"{id}_", System.StringComparison.Ordinal))) drop.Add(node);
        });
        foreach (var node in drop)
        {
            if (node is Node3D shown) shown.Visible = false;
            if (node is CollisionObject3D body) body.ProcessMode = Node.ProcessModeEnum.Disabled;
        }
        var stone = new StandardMaterial3D { AlbedoColor = new Color("#8d7b6c"), Roughness = 0.84f };
        var group = new Node3D { Name = "FrontSteps" };
        foreach (var flight in flights)
        {
            Add(group, stone, $"{flight.Id}_step_ground", flight.Ground);
            Add(group, stone, $"{flight.Id}_step_floor", flight.Floor);
        }
        parent.AddChild(group);
        return group;
    }

    static void Walk(Node node, System.Action<Node> visit)
    {
        visit(node);
        foreach (var child in node.GetChildren()) Walk(child, visit);
    }

    static void Add(Node3D group, Material stone, string name, StepBox box)
    {
        var size = new Vector3((float)(box.MaxX - box.MinX), (float)(box.Top - box.Bottom), (float)(box.MaxZ - box.MinZ));
        // The upper tread shares its top with the floor and the sill: a millimetre under, so they draw over it.
        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size - new Vector3(0, 0.002f, 0) },
            MaterialOverride = stone,
            Position = new Vector3((float)(box.MinX + box.MaxX) / 2, (float)(box.Bottom + box.Top) / 2 - 0.001f, (float)(box.MinZ + box.MaxZ) / 2),
        };
        group.AddChild(mesh);
    }
}
