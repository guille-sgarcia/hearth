using System.Collections.Generic;
using Godot;
using Hearth.People;
using Hearth.View;
using Builtins = Hearth.Core.Sim.Builtins;

namespace Hearth.Play;

/// <summary>
/// The beds as they are drawn, measured for whoever lies in one (<see cref="BedShape"/>): the lane's own, those
/// brought in from the prop library, and those placed in build mode. A bed is measured once, and again if it moves.
/// </summary>
public sealed class BedFinder(LaneIndex lane)
{
    readonly Dictionary<string, (Node3D Node, Vector3? Top)> _pieces = new();
    readonly Dictionary<string, MadeBed?> _beds = new();

    // Rebuild with the drawings, never while projecting a label or opening a panel.
    // Only these three indexes supply usable furniture; a missing id needs no scene search.
    internal void Refresh(IReadOnlyList<DrawnHouse> houses, DrawnHouse ash)
    {
        _pieces.Clear();
        _beds.Clear();
        // (A lane piece out of physics is put away: the house draws that one itself. A house's own is out of it only while nobody is on that floor.)
        foreach (var (id, node) in lane.Pieces) if (GodotObject.IsInstanceValid(node) && node.ProcessMode != Node.ProcessModeEnum.Disabled) Add(id, node);
        foreach (var house in houses) Include(house);
        Include(ash);

        void Include(DrawnHouse house)
        {
            if (house.Model is not { } model || house.House.ProcessMode == Node.ProcessModeEnum.Disabled) return;
            foreach (var piece in model.Furniture)
            {
                var id = Builtins.SimId(piece, model);
                if (house.House.Pieces.TryGetValue(piece.Id, out var node)) Add(id, node);
                else if (BuiltinDrawing.NodesOf(piece.Id) is { Count: > 0 } parts) Add(id, parts[0].Node);
            }
        }

        void Add(string id, Node3D node)
        {
            if (_pieces.ContainsKey(id) || !Stands(node)) return;
            _pieces[id] = (node, Measure(node));
        }
    }

    public MadeBed? Of(string id)
    {
        if (_beds.TryGetValue(id, out var bed)) return bed;
        if (!_pieces.TryGetValue(id, out var piece) || !GodotObject.IsInstanceValid(piece.Node)) return null;
        return _beds[id] = MadeBed.Of(piece.Node);
    }

    /// <summary>The node a piece is drawn with (null: it is not). Asked every frame by whoever works at it.</summary>
    public Node3D? Drawn(string id) => _pieces.TryGetValue(id, out var piece) && Stands(piece.Node) ? piece.Node : null;

    static bool Stands(Node node) => GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion();

    public Vector3? TopOf(string id) => _pieces.TryGetValue(id, out var piece) ? piece.Top : null;

    static Vector3? Measure(Node3D node)
    {
        Aabb? box = null;
        void Grow(Node at)
        {
            if (at is MeshInstance3D { Visible: true, Mesh: not null } mesh)
            {
                var part = mesh.GlobalTransform * mesh.GetAabb();
                box = box is { } b ? b.Merge(part) : part;
            }
            int count = at.GetChildCount();
            for (int i = 0; i < count; i++) Grow(at.GetChild(i));
        }
        Grow(node);
        return box is { } whole ? new Vector3(whole.GetCenter().X, whole.End.Y, whole.GetCenter().Z) : null;
    }
}
