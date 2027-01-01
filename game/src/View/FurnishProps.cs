using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// The beds and sinks <c>Furnish</c> gave the newcomers' houses, and what a new game's houses have to enjoy, drawn from the prop library as
/// <see cref="LaneFixtures"/> draws the lane's own sinks: origin at the foot, the front (local +Z)
/// turned to where the piece is used from, tagged with the sim id so the picker finds it.
/// </summary>
public static class FurnishProps
{
    internal static string Stem(string file) => file.Replace("../building/", "").Replace(".glb", "");

    /// <summary>
    /// Stand every such piece the world has where it goes. Call it again when the world's pieces change (someone moved
    /// in): what is there already is left alone. <paramref name="replaced"/>: this is another world, so what it does not
    /// have goes.
    /// </summary>
    public static void Place(LaneIndex lane, Node3D parent, ICollection<string> inWorld, bool replaced = false)
    {
        var changed = replaced;
        foreach (var piece in Furnish.Every.Concat(ClubShell.Pieces))
        {
            // (What nobody uses in the club is no piece of the sim's: it is there when the club is.)
            var there = inWorld.Contains(piece.Id) || piece.Kind == "still" && inWorld.Contains("club-desk");
            if (replaced && !there && lane.Pieces.TryGetValue(piece.Id, out var gone))
            {
                lane.Pieces.Remove(piece.Id);
                gone.QueueFree();
                continue;
            }
            if (!there || lane.Pieces.ContainsKey(piece.Id)) continue;
            var path = $"res://models/props/{piece.Model}".SimplifyPath();
            if (!ResourceLoader.Exists(path)) continue;
            var node = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            PlacePiece(lane, parent, piece, node);
            changed = true;
        }
        // A loaded house that had moved or cleared one was drawn before these stood here.
        if (changed) BuiltinDrawing.Reapply(lane);
    }

    internal static void PlacePiece(LaneIndex lane, Node3D parent, Furnish.Piece piece, Node3D node)
    {
        node.Name = piece.Id;
        node.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_id"] = piece.Id, ["hearth_kind"] = "prop", ["hearth_structure"] = piece.ChunkId });
        parent.AddChild(node);
        var floor = lane.Structures.TryGetValue(piece.ChunkId, out var s) && s.FloorTop > 0.05f ? s.FloorTop : (float)Steps.HOUSE_FLOOR;
        // (The Bellows' boards lie a finger over its slab: a rug would be under them.)
        if (piece.ChunkId == Club.ID && piece.Kind == "still" && piece.Sx == 0) floor += 0.016f;
        node.GlobalPosition = new Vector3((float)piece.X, floor, (float)piece.Z);
        node.Rotation = new Vector3(0, (float)piece.Yaw, 0);
        if (piece.Kind == "desk") DrawUp(node);
        LaneFixtures.Collide(node);
        PlacedModel.Attach(node, Stem(piece.Model), piece.Id);
        lane.Pieces[piece.Id] = node;
    }

    /// <summary>The chair whoever works at a desk sits on (0.62 m back from its middle, as <c>Placing</c> seats them): it goes where the desk goes.</summary>
    static void DrawUp(Node3D desk)
    {
        const string path = "res://models/props/bedroom/desk-chair.glb";
        if (!ResourceLoader.Exists(path)) return;
        var chair = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        chair.Name = "DeskChair";
        // (Its own id would be picked before the desk's.)
        foreach (var node in chair.FindChildren("*", "Node3D", true, false)) node.RemoveMeta("extras");
        chair.RemoveMeta("extras");
        desk.AddChild(chair);
        chair.Position = new Vector3(0, 0, 0.62f);
        chair.Rotation = new Vector3(0, Mathf.Pi, 0);
    }
}
