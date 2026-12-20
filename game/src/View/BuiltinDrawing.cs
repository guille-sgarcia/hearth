using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Build;

namespace Hearth.View;

/// <summary>
/// The lane's own drawing of the furnishings an adopted house came with (<see cref="Builtins"/>), following the
/// shell: a moved or turned piece's nodes are carried to its new place (turned about the baked centre), a cleared
/// one is hidden, a finish tints it as a prop is tinted. Nothing is copied or generated: these are the lane file's
/// and the prop library's own nodes. Every call first puts back what an earlier call moved, so undo and a
/// different shell come out right.
/// </summary>
public static class BuiltinDrawing
{
    /// <summary>Each node's transform and visibility as the lane had it, by instance id.</summary>
    static readonly Dictionary<ulong, (Node3D Node, Transform3D At, bool Visible)> Rest = new();
    static readonly Dictionary<string, Node3D> ByName = new();
    static Node3D? named;

    static IEnumerable<Node3D> NodesOf(LaneIndex lane, Builtins.Def def)
    {
        if (def.Nodes.Length == 0)
        {
            if (lane.Pieces.TryGetValue(def.Id, out var piece) && GodotObject.IsInstanceValid(piece)) yield return piece;
            yield break;
        }
        if (!ReferenceEquals(named, lane.City))
        {
            ByName.Clear();
            foreach (var node in BuildKit.Walk(lane.City))
                if (node is Node3D n3) ByName.TryAdd(n3.Name.ToString(), n3);
            named = lane.City;
        }
        foreach (var name in def.Nodes)
            if (ByName.TryGetValue(name, out var node) && GodotObject.IsInstanceValid(node)) yield return node;
    }

    public static void Apply(LaneIndex lane, HouseholdModel? model)
    {
        foreach (var (id, rest) in Rest.ToList())
        {
            if (!GodotObject.IsInstanceValid(rest.Node)) { Rest.Remove(id); continue; }
            rest.Node.GlobalTransform = rest.At;
            rest.Node.Visible = rest.Visible;
        }
        if (model?.Builtins == null) return;
        foreach (var def in Builtins.Of(model.AdoptedStructureId))
        {
            if (!Builtins.Governed(model, def.Id)) continue;
            var piece = model.Furniture.FirstOrDefault((item) => item.Builtin == def.Id);
            foreach (var node in NodesOf(lane, def))
            {
                var key = node.GetInstanceId();
                if (!Rest.TryGetValue(key, out var rest)) Rest[key] = rest = (node, node.GlobalTransform, node.Visible);
                if (piece == null)
                {
                    node.Visible = false;
                    continue;
                }
                var (turn, x, z) = Builtins.Pose(model, piece);
                var (nx, nz) = Builtins.Carry(def, turn, x, z, rest.At.Origin.X, rest.At.Origin.Z);
                var basis = new Basis(Vector3.Up, (float)turn) * rest.At.Basis;
                node.GlobalTransform = new Transform3D(basis, new Vector3((float)nx, rest.At.Origin.Y, (float)nz));
                if (piece.Finish != null) HouseholdView.TintProp(node, piece.Finish);
            }
        }
    }
}
