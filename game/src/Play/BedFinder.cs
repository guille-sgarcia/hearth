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
    readonly Dictionary<string, (Node3D? Node, Transform3D At, Made? Bed, ulong When)> _beds = new();

    /// <summary>A bed as drawn: where to lie on it, and its duvet to lie under (null: none that can be lifted), with the surfaces that has as drawn.</summary>
    public sealed record Made(BedShape Shape, Duvet? Duvet, List<(MeshInstance3D Mesh, int Surface)> Aside);

    public Made? Of(string id)
    {
        ulong now = Time.GetTicksMsec();
        if (_beds.TryGetValue(id, out var bed))
        {
            if (bed.Node is { } n ? GodotObject.IsInstanceValid(n) && n.IsInsideTree() && n.ProcessMode != Node.ProcessModeEnum.Disabled && n.GlobalTransform == bed.At : now - bed.When < 2000) return bed.Bed;
        }
        var node = Find(id);
        var made = node is null ? null : Measure(node);
        _beds[id] = (node, node?.GlobalTransform ?? default, made, now);
        return made;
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
            if (node is Node3D found && !node.HasMeta(DuvetView.StandIn) && node.HasMeta("hearth_use") && node.GetMeta("hearth_use").AsString() == id && node.ProcessMode != Node.ProcessModeEnum.Disabled) return found;
            foreach (var child in node.GetChildren()) stack.Push(child);
        }
        return null;
    }

    static Made? Measure(Node3D bed)
    {
        var surfaces = new List<IReadOnlyList<Vector3>>(); var of = new List<(MeshInstance3D, int)>();
        void Add(Node node)
        {
            if (node is MeshInstance3D { Mesh: { } mesh } drawn && !node.HasMeta(DuvetView.StandIn))
            {
                var at = drawn.GlobalTransform;
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    using var arrays = mesh.SurfaceGetArrays(s);
                    var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(); var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                    var faces = new Vector3[index.Length > 0 ? index.Length : points.Length];
                    for (int k = 0; k < faces.Length; k++) faces[k] = at * points[index.Length > 0 ? index[k] : k];
                    surfaces.Add(faces); of.Add((drawn, s));
                }
            }
            foreach (var child in node.GetChildren()) Add(child);
        }
        Add(bed);
        var x = bed.GlobalTransform.Basis.X;
        float turn = Mathf.Atan2(-x.Z, x.X);
        if (Duvet.Of(surfaces, turn) is { } duvet)
        {
            var aside = new List<(MeshInstance3D, int)>();
            foreach (int s in duvet.Aside) aside.Add(of[s]);
            return new Made(duvet.Bed, duvet, aside);
        }
        var all = new List<Vector3>();
        foreach (var s in surfaces) all.AddRange(s);
        return BedShape.Of(all, turn) is { } shape ? new Made(shape, null, new()) : null;
    }
}
