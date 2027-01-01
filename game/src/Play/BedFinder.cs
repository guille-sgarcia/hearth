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
    readonly Dictionary<string, (Node3D? Node, Transform3D At, MadeBed? Bed, ulong When)> _beds = new();

    public MadeBed? Of(string id)
    {
        ulong now = Time.GetTicksMsec();
        if (_beds.TryGetValue(id, out var bed))
        {
            if (bed.Node is { } n ? Stands(n) && !PutAway(n) && n.GlobalTransform == bed.At : now - bed.When < 2000) return bed.Bed;
        }
        var node = Find(id);
        var made = node is null ? null : MadeBed.Of(node);
        _beds[id] = (node, node?.GlobalTransform ?? default, made, now);
        return made;
    }

    readonly Dictionary<string, (Node3D? Node, Vector3? Top, ulong When)> _tops = new();

    /// <summary>The middle of a drawn piece's top, for a label to hang over it; null when it is not drawn. (Looked up again after two seconds.)</summary>
    public Vector3? TopOf(string id)
    {
        ulong now = Time.GetTicksMsec();
        if (_tops.TryGetValue(id, out var had) && now - had.When < 2000) return had.Top;
        var node = Find(id);
        Aabb? box = null;
        void Grow(Node at)
        {
            if (at is MeshInstance3D { Visible: true, Mesh: not null } mesh)
            {
                var part = mesh.GlobalTransform * mesh.GetAabb();
                box = box is { } b ? b.Merge(part) : part;
            }
            foreach (var child in at.GetChildren()) Grow(child);
        }
        if (node is not null) Grow(node);
        Vector3? top = box is { } whole ? new Vector3(whole.GetCenter().X, whole.End.Y, whole.GetCenter().Z) : null;
        _tops[id] = (node, top, now);
        return top;
    }

    /// <summary>The node a piece is drawn with (null: it is not). Asked every frame by whoever works at it.</summary>
    public Node3D? Drawn(string id) => Find(id);

    /// <summary>
    /// Of the build tool's own drawing of the house, which stays, hidden, in the very same places once it is closed. (Whoever grilled after that lifted
    /// the lid of a grill nobody saw.)
    /// </summary>
    static bool PutAway(Node node)
    {
        if (node is not Node3D drawn || drawn.IsVisibleInTree()) return false;
        for (Node? at = node; at != null; at = at.GetParent()) if (at is Hearth.Build.BuildMode { Visible: false }) return true;
        return false;
    }

    static bool Stands(Node node) => GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion() && node.ProcessMode != Node.ProcessModeEnum.Disabled;

    /// <summary>What was found for each piece. (To look through everything there is takes 7 ms and most of a megabyte: once, while it stands.)</summary>
    readonly Dictionary<string, (Node3D? Node, ulong When)> _found = new();

    Node3D? Find(string id)
    {
        // (A house of the player's own puts away the lane's drawing of what it draws itself.)
        if (lane.Pieces.TryGetValue(id, out var piece) && Stands(piece)) return piece;
        ulong now = Time.GetTicksMsec();
        if (_found.TryGetValue(id, out var had) && (had.Node is { } known ? Stands(known) && !PutAway(known) : now - had.When < 500)) return had.Node;
        var found = Search(id);
        _found[id] = (found, now);
        return found;
    }

    Node3D? Search(string id)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is Node3D found && !node.HasMeta(DuvetView.StandIn) && node.HasMeta("hearth_use") && node.GetMeta("hearth_use").AsString() == id && node.ProcessMode != Node.ProcessModeEnum.Disabled) return found;
            if (node is Hearth.Build.BuildMode { Visible: false }) continue;
            foreach (var child in node.GetChildren()) stack.Push(child);
        }
        return null;
    }
}
