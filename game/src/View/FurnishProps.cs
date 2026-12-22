using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// The beds and sinks <c>Furnish</c> gave the newcomers' houses, drawn from the prop library as
/// <see cref="LaneFixtures"/> draws the lane's own sinks: origin at the foot, the front (local +Z)
/// turned to where the piece is used from, tagged with the sim id so the picker finds it.
/// </summary>
public static class FurnishProps
{
    /// <summary>
    /// Stand every such piece the world has where it goes. Call it again when the world's pieces change (someone moved
    /// in): what is there already is left alone. <paramref name="replaced"/>: this is another world, so what it does not
    /// have goes.
    /// </summary>
    public static void Place(LaneIndex lane, Node3D parent, ICollection<string> inWorld, bool replaced = false)
    {
        foreach (var piece in Furnish.Every)
        {
            if (replaced && !inWorld.Contains(piece.Id) && lane.Pieces.TryGetValue(piece.Id, out var gone))
            {
                lane.Pieces.Remove(piece.Id);
                gone.QueueFree();
                continue;
            }
            if (!inWorld.Contains(piece.Id) || lane.Pieces.ContainsKey(piece.Id)) continue;
            var path = $"res://models/props/{piece.Model}";
            if (!ResourceLoader.Exists(path)) continue;
            var node = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            node.Name = piece.Id;
            node.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_id"] = piece.Id, ["hearth_kind"] = "prop", ["hearth_structure"] = piece.ChunkId });
            parent.AddChild(node);
            var floor = lane.Structures.TryGetValue(piece.ChunkId, out var s) && s.FloorTop > 0.05f ? s.FloorTop : (float)Steps.HOUSE_FLOOR;
            node.GlobalPosition = new Vector3((float)piece.X, floor, (float)piece.Z);
            node.Rotation = new Vector3(0, (float)piece.Yaw, 0);
            LaneFixtures.Collide(node);
            lane.Pieces[piece.Id] = node;
        }
        // A loaded house that had moved or cleared one was drawn before these stood here.
        BuiltinDrawing.Reapply(lane);
    }
}
