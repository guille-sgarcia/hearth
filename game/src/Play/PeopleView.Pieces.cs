using System.Collections.Generic;
using Godot;

namespace Hearth.Play;

/// <summary>What the people need to know of the pieces as they are drawn, read off the models once.</summary>
public partial class PeopleView
{
    readonly Dictionary<string, (ulong Node, bool Lid, Vector3? Screen)> _drawnAs = new();

    (ulong Node, bool Lid, Vector3? Screen) DrawnAs(string id)
    {
        if (Beds?.Drawn(id) is not { } node) return default;
        if (_drawnAs.TryGetValue(id, out var had) && had.Node == node.GetInstanceId()) return had;
        return _drawnAs[id] = (node.GetInstanceId(), node.FindChild("Lid", true, false) != null, node.FindChild("TelevisionView", true, false) is Node3D view ? node.GlobalTransform.AffineInverse() * view.GlobalPosition : null);
    }

    /// <summary>A grill with a lid to lift (one of brick has none).</summary>
    bool Lidded(string id) => DrawnAs(id).Lid;

    /// <summary>The middle of a television's picture (world): where its model has it, as <see cref="View.TelevisionView"/> found it.</summary>
    Vector3? ScreenOf(string id) => DrawnAs(id).Screen is { } at && Beds?.Drawn(id) is { } node ? node.GlobalTransform * at : null;
}
