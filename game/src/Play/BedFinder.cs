using System.Collections.Generic;
using Godot;
using Hearth.People;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// The beds as they are drawn, measured for whoever lies in one (<see cref="BedShape"/>): the lane's own, those
/// brought in from the prop library, and those placed in build mode. A bed is measured once, and again if it moves.
/// </summary>
public sealed class BedFinder(LaneIndex lane, Node root)
{
    readonly Dictionary<string, (Node3D? Node, Transform3D At, BedShape? Shape, ulong When)> _beds = new();

    public BedShape? Of(string id)
    {
        ulong now = Time.GetTicksMsec();
        if (_beds.TryGetValue(id, out var bed))
        {
            if (bed.Node is { } n ? GodotObject.IsInstanceValid(n) && n.IsInsideTree() && n.ProcessMode != Node.ProcessModeEnum.Disabled && n.GlobalTransform == bed.At : now - bed.When < 2000) return bed.Shape;
        }
        var node = Find(id);
        var shape = node is null ? null : Measure(node);
        _beds[id] = (node, node?.GlobalTransform ?? default, shape, now);
        return shape;
    }

    Node3D? Find(string id)
    {
        // (A house of the player's own puts away the lane's drawing of what it draws itself.)
        if (lane.Pieces.TryGetValue(id, out var piece) && GodotObject.IsInstanceValid(piece) && piece.IsInsideTree() && piece.ProcessMode != Node.ProcessModeEnum.Disabled) return piece;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is Node3D found && node.HasMeta("hearth_use") && node.GetMeta("hearth_use").AsString() == id && node.ProcessMode != Node.ProcessModeEnum.Disabled) return found;
            foreach (var child in node.GetChildren()) stack.Push(child);
        }
        return null;
    }

    static BedShape? Measure(Node3D bed)
    {
        var faces = new List<Vector3>();
        void Add(Node node)
        {
            if (node is MeshInstance3D { Mesh: { } mesh } drawn)
            {
                var at = drawn.GlobalTransform;
                foreach (var p in mesh.GetFaces()) faces.Add(at * p);
            }
            foreach (var child in node.GetChildren()) Add(child);
        }
        Add(bed);
        var x = bed.GlobalTransform.Basis.X;
        return BedShape.Of(faces, Mathf.Atan2(-x.Z, x.X));
    }
}
