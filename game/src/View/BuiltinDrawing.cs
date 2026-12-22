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
    const string Use = "hearth_use";

    static HouseholdModel? _model;

    /// <summary>Whether the house last drawn carries this builtin itself (taken in and still standing).</summary>
    public static bool Governs(string builtinId) => Builtins.Governed(_model, builtinId) && !Builtins.Cleared(_model, builtinId);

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

    /// <summary>
    /// A piece the lane drew as decor (the plant, the rugs) has no collision, so a click went through it
    /// to the floor: give it a box the play picker's ray hits (world layer only), once.
    /// </summary>
    static void Pickable(Node3D node)
    {
        if (node.GetNodeOrNull<StaticBody3D>("PickBox") is { } made)
        {
            made.CollisionLayer = LaneCollision.WorldLayer;
            return;
        }
        if (node.FindChildren("*", "CollisionObject3D", true, false).Count > 0) return;
        var toLocal = node.GlobalTransform.AffineInverse();
        Godot.Aabb? box = null;
        var parts = node.FindChildren("*", "VisualInstance3D", true, false).Cast<VisualInstance3D>().ToList();
        if (node is VisualInstance3D self) parts.Add(self);
        foreach (var v in parts)
        {
            var b = toLocal * v.GlobalTransform * v.GetAabb();
            box = box is { } have ? have.Merge(b) : b;
        }
        if (box is not { } bounds) return;
        var size = new Vector3(Mathf.Max(bounds.Size.X, 0.05f), Mathf.Max(bounds.Size.Y, 0.03f), Mathf.Max(bounds.Size.Z, 0.05f));
        var body = new StaticBody3D { Name = "PickBox", CollisionLayer = LaneCollision.WorldLayer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = bounds.GetCenter() });
        node.AddChild(body);
    }

    public static void Apply(LaneIndex lane, HouseholdModel? model)
    {
        _model = model;
        foreach (var (id, rest) in Rest.ToList())
        {
            if (!GodotObject.IsInstanceValid(rest.Node)) { Rest.Remove(id); continue; }
            rest.Node.GlobalTransform = rest.At;
            rest.Node.Visible = rest.Visible;
            if (rest.Node.HasMeta(Use)) rest.Node.RemoveMeta(Use);
            if (rest.Node.GetNodeOrNull<StaticBody3D>("PickBox") is { } box) box.CollisionLayer = 0;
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
                // Play picks it as the sim's piece (raised-ID), not the lane's baked id, which the sim
                // no longer has once the house is adopted: a click on it used to fall through to the floor.
                node.SetMeta(Use, $"raised-{piece.Id}");
                Pickable(node);
            }
        }
    }
}
