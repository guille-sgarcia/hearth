using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.Play;

/// <summary>What the people need to know of the pieces as they are drawn, read off the models once.</summary>
public partial class PeopleView
{
    /// <summary>What each person is using, as it was when they began.</summary>
    readonly Dictionary<string, ObjectSnapshot> _startedAt = new();

    /// <summary>
    /// A thing set down beside a piece can give it another side to be used from. Whoever is at it already goes on where they are, and leaves it
    /// the way they came: they turned about in the shower when a plant was put before it.
    /// </summary>
    void KeepSides(SimSnapshot snap)
    {
        foreach (var agent in snap.Agents)
        {
            if (agent.Action != "use" || agent.ObjectId is not { } id || !_objects.TryGetValue(id, out var piece)) { _startedAt.Remove(agent.Id); continue; }
            if (!_startedAt.TryGetValue(agent.Id, out var was) || was.Id != id || was.X != piece.X || was.Z != piece.Z || was.Yaw != piece.Yaw || was.Story != piece.Story) { _startedAt[agent.Id] = piece; continue; }
            if (was.UseX != piece.UseX || was.UseZ != piece.UseZ) _objects[id] = piece with { UseX = was.UseX, UseZ = was.UseZ, Front = was.Front };
        }
    }

    /// <summary>What a piece in use is at, and which way whoever is at it has it (for a script).</summary>
    public string AtWork(string id) => $"{_fittings?.Say(id) ?? "nothing at work"}; used from {(_objects.TryGetValue(id, out var piece) ? $"{piece.UseX:0.00},{piece.UseZ:0.00}" : "nowhere")}";

    readonly Dictionary<string, (ulong Node, bool Lid, bool Door, Vector3? Screen)> _drawnAs = new();

    (ulong Node, bool Lid, bool Door, Vector3? Screen) DrawnAs(string id)
    {
        if (Beds?.Drawn(id) is not { } node) return default;
        if (_drawnAs.TryGetValue(id, out var had) && had.Node == node.GetInstanceId()) return had;
        return _drawnAs[id] = (node.GetInstanceId(),
            node.FindChild("Lid", true, false) != null,
            node.FindChild("DoorLow", true, false) is Node3D || node.FindChild("Door", true, false) is Node3D,
            node.FindChild("TelevisionView", true, false) is Node3D view ? node.GlobalTransform.AffineInverse() * view.GlobalPosition : null);
    }

    /// <summary>A grill with a lid to lift (one of brick has none).</summary>
    bool Lidded(string id) => DrawnAs(id).Lid;

    /// <summary>The act for a use of that piece, as its model lets it be done: a grill of brick has no lid to lift, and not every cupboard a door.</summary>
    Act ForPiece(string id, string clip, in ObjectSnapshot piece, in AgentSnapshot agent, double roll)
    {
        var act = Acts.ForUse(clip, piece.Fixture, agent.UseLabel, roll);
        if (act.Id == "grill" && !Lidded(id)) return Acts.ById("grill, open");
        return act.Id == "eat standing" && Doored(id, clip) ? Acts.ById("dish from the cupboard") : act;
    }

    /// <summary>Only cupboards with a hinged door use the reach-and-open sequence.</summary>
    bool Doored(string id, string? clip) => clip == "dish" && DrawnAs(id).Door;

    /// <summary>Work at a piece with doors: stood at as a machine is, in whatever they have on.</summary>
    bool AtDoors(string? id, string? clip) => clip is "snack" or "wash" or "dry" || id != null && Doored(id, clip);

    /// <summary>The middle of a television's picture (world): where its model has it, as <see cref="View.TelevisionView"/> found it.</summary>
    Vector3? ScreenOf(string id) => DrawnAs(id).Screen is { } at && Beds?.Drawn(id) is { } node ? node.GlobalTransform * at : null;
}
