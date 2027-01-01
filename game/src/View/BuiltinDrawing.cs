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
/// and the prop library's own nodes. The kit-drawn ones (<see cref="Builtins.KitDraw"/>) the household view draws like a
/// placed piece: here the lane's own is only put away. Every call first puts back what an earlier call moved, so undo and a
/// different shell come out right.
/// </summary>
public static class BuiltinDrawing
{
    /// <summary>Each node's transform and visibility as the lane had it, by instance id.</summary>
    static readonly Dictionary<ulong, (Node3D Node, Transform3D At, bool Visible)> Rest = new();
    static readonly Dictionary<string, Node3D> ByName = new();
    /// <summary>The surface materials a tint replaced, so taking the finish off (or undo) gives the authored ones back.</summary>
    static readonly List<(MeshInstance3D Mesh, int Surface, Material? Was)> Tinted = new();
    /// <summary>The meshes a tint replaced (its corners gone grey, or the copy drawn from afar).</summary>
    static readonly List<(MeshInstance3D Mesh, Mesh Was)> Greyed = new();
    /// <summary>The nodes that were tinted.</summary>
    static readonly List<Node3D> Dyed = new();
    /// <summary>The lane nodes drawing each build piece now, with the height each rests at.</summary>
    static readonly Dictionary<string, List<(Node3D Node, float Height)>> Placed = new();
    /// <summary>The bodies a bent rug's own shape stands in for, with the layer each was on.</summary>
    static readonly List<(CollisionObject3D Body, uint Layer)> PutAway = new();
    static Node3D? named;
    const string Use = "hearth_use";

    static List<HouseholdModel> _models = new();

    /// <summary>The lane was redrawn after a shell: the structure whose own nodes may have moved, or null for none.</summary>
    public static event System.Action<HashSet<string>>? Drawn;

    /// <summary>The lane's nodes that draw this build piece (none for one the household view draws).</summary>
    public static IReadOnlyList<(Node3D Node, float Height)> NodesOf(string pieceId) =>
        Placed.TryGetValue(pieceId, out var nodes) ? nodes : System.Array.Empty<(Node3D, float)>();

    public static event System.Action? Reapplied;

    /// <summary>Draw the last house again: for lane pieces made after it was first drawn.</summary>
    public static void Reapply(LaneIndex lane)
    {
        if (_models.Count == 0) return;
        ApplyAll(lane, _models);
        Reapplied?.Invoke();
    }

    static void Tint(Node3D node, string finish)
    {
        LampView.Redress(node, () => Dye(node, finish));
        Dyed.Add(node);
    }

    static void Dye(Node3D node, string finish)
    {
        var before = BuildKit.Meshes(node).Where((mesh) => mesh.Mesh != null)
            .SelectMany((mesh) => Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Select((i) => (mesh, i, mesh.GetSurfaceOverrideMaterial(i)))).ToList();
        var meshes = before.Select((b) => b.mesh).Distinct().Select((mesh) => (mesh, mesh.Mesh)).ToList();
        HouseholdView.TintProp(node, finish);
        foreach (var (mesh, i, was) in before)
            if (i < mesh.Mesh.GetSurfaceCount() && mesh.GetSurfaceOverrideMaterial(i) != was) Tinted.Add((mesh, i, was));
        foreach (var (mesh, was) in meshes)
            if (mesh.Mesh != was) Greyed.Add((mesh, was));
    }

    static void Undye(Node3D node)
    {
        foreach (var (mesh, was) in Greyed)
            if (GodotObject.IsInstanceValid(mesh) && (mesh == node || node.IsAncestorOf(mesh))) HomeCopies.Change(mesh, was);
        foreach (var (mesh, surface, was) in Tinted)
            if (GodotObject.IsInstanceValid(mesh) && (mesh == node || node.IsAncestorOf(mesh))) mesh.SetSurfaceOverrideMaterial(surface, was);
    }

    /// <summary>Whether the house last drawn carries this builtin itself (taken in and still standing).</summary>
    public static bool Governs(string builtinId) => _models.Any(m => Builtins.Governed(m, builtinId) && !Builtins.Cleared(m, builtinId));

    // Includes loose props supplied by the lane as well as named nodes baked into the city.
    internal static IEnumerable<Node3D> Furniture(LaneIndex lane) =>
        lane.Structures.Keys.SelectMany(id => Builtins.Of(id)).SelectMany(def => NodesOf(lane, def));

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
        var parts = node.FindChildren("*", "GeometryInstance3D", true, false).Cast<VisualInstance3D>().ToList();
        if (node is GeometryInstance3D self) parts.Add(self);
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

    /// <summary>A rug bent to the ground is picked by the shape it has there, not by the flat one it came with.</summary>
    static void PickableBent(Node3D node)
    {
        foreach (var other in node.FindChildren("*", "CollisionObject3D", true, false).Cast<CollisionObject3D>())
        {
            if (other.CollisionLayer == 0) continue;
            PutAway.Add((other, other.CollisionLayer));
            other.CollisionLayer = 0;
        }
        var toLocal = node.GlobalTransform.AffineInverse();
        var body = new StaticBody3D { Name = "PickBent", CollisionLayer = LaneCollision.WorldLayer, CollisionMask = 0 };
        foreach (var part in BuildKit.Meshes(node).ToList())
            if (part.Mesh?.CreateTrimeshShape() is { } shape) body.AddChild(new CollisionShape3D { Shape = shape, Transform = toLocal * part.GlobalTransform });
        node.AddChild(body);
    }

    public static void Apply(LaneIndex lane, HouseholdModel? model) =>
        ApplyAll(lane, model == null ? System.Array.Empty<HouseholdModel>() : new[] { model });

    public static void ApplyAll(LaneIndex lane, IEnumerable<HouseholdModel> models)
    {
        _models = models.Where(m => m.Builtins != null).ToList();
        Drawn?.Invoke(_models.Select(m => m.AdoptedStructureId).OfType<string>().ToHashSet());
        Placed.Clear();
        foreach (var node in Dyed) if (GodotObject.IsInstanceValid(node)) LampView.Redress(node, () => Undye(node));
        Dyed.Clear();
        Greyed.Clear();
        Tinted.Clear();
        foreach (var (id, rest) in Rest.ToList())
        {
            if (!GodotObject.IsInstanceValid(rest.Node)) { Rest.Remove(id); continue; }
            rest.Node.GlobalTransform = rest.At;
            HouseholdView.Settle(rest.Node, null, null, 0);
            rest.Node.Visible = rest.Visible;
            rest.Node.ProcessMode = Node.ProcessModeEnum.Inherit;
            if (rest.Node.HasMeta(Use)) rest.Node.RemoveMeta(Use);
            if (rest.Node.GetNodeOrNull<StaticBody3D>("PickBox") is { } box) box.CollisionLayer = 0;
            if (rest.Node.GetNodeOrNull("PickBent") is { } bent) bent.Free();
        }
        foreach (var (body, layer) in PutAway)
            if (GodotObject.IsInstanceValid(body)) body.CollisionLayer = layer;
        PutAway.Clear();
        IReadOnlyList<FieldTerrain> lawn = FieldTerrain.All(models as IReadOnlyCollection<HouseholdModel> ?? models.ToList());
        foreach (var model in _models)
        foreach (var def in Builtins.Of(model.AdoptedStructureId))
        {
            if (!Builtins.Governed(model, def.Id)) continue;
            var piece = model.Furniture.FirstOrDefault((item) => item.Builtin == def.Id);
            // Carried out into the yard it stands on the grass, not at the height of the floor it came from.
            var outside = piece != null && Stories.StoryOf(piece.Story) == 0 && !Stories.OnWalkableFloor(model, 0, piece.Position);
            var stand = outside ? YardGround.Of(model, piece!, lawn) : null;
            foreach (var node in NodesOf(lane, def))
            {
                var key = node.GetInstanceId();
                if (!Rest.TryGetValue(key, out var rest)) Rest[key] = rest = (node, node.GlobalTransform, node.Visible);
                if (piece == null || def.Kit != null)
                {
                    node.Visible = false;
                    // (Out of physics too.)
                    node.ProcessMode = Node.ProcessModeEnum.Disabled;
                    continue;
                }
                var (turn, x, z) = Builtins.Pose(model, piece);
                var (nx, nz) = Builtins.Carry(def, turn, x, z, rest.At.Origin.X, rest.At.Origin.Z);
                var height = !outside ? model.Foundation?.Height ?? 0 : (stand?.Rise ?? 0) - Stories.FINISHED_FLOOR + HouseholdView.RugLift(model, piece, stand);
                var basis = new Basis(Vector3.Up, (float)turn) * rest.At.Basis;
                node.GlobalTransform = new Transform3D(basis, new Vector3((float)nx, rest.At.Origin.Y + (float)height, (float)nz));
                if (stand is { Lies: true } under) HouseholdView.Bend(node, node.GlobalTransform, under, lawn);
                else if (stand is { HasFooting: true } level && !Placed.ContainsKey(piece.Id))
                {
                    // (One for all its nodes, at the piece's own place and not at the node's, which the lane file puts anywhere.)
                    var footing = HouseholdView.FootingOf(level, (float)level.Rise);
                    footing.TopLevel = true;
                    node.AddChild(footing);
                    footing.GlobalTransform = new Transform3D(new Basis(Vector3.Up, (float)level.Yaw), new Vector3((float)level.At.X, 0, (float)level.At.Z));
                }
                if (piece.Finish != null && def.Painted?.Contains(node.Name.ToString()) != false) Tint(node, piece.Finish);
                if (!Placed.TryGetValue(piece.Id, out var drawn)) Placed[piece.Id] = drawn = new();
                drawn.Add((node, node.GlobalPosition.Y));
                // Play picks it as the sim's piece: the layout's own id for what the sim has (ash-bed), raised-ID
                // for decor it only has once the house is adopted (the plant, a rug).
                node.SetMeta(Use, Builtins.SimId(piece, model));
                if (HouseholdView.Shaped(node)) PickableBent(node);
                else Pickable(node);
            }
        }
    }
}
