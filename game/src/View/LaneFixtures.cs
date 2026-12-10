using Godot;

namespace Hearth.View;

/// <summary>
/// Sim pieces the city file has no mesh for, drawn from the prop library:
/// the bathroom sinks of Maple House (on the west wall) and Birch House (on
/// the north room's east wall). Each is the basin vanity (origin at the foot,
/// its front along local +Z), backed onto the wall's inner face and tagged with
/// its sim id so the picker finds it.
/// </summary>
public static class LaneFixtures
{
    const string Vanity = "res://models/props/bathroom/basin-vanity.glb";
    /// <summary>Half the vanity's depth: its centre stands this far off the wall's inner face.</summary>
    const float HalfDepth = 0.3f;
    /// <summary>Half an interior wall's thickness.</summary>
    const float HalfWall = 0.11f;

    /// <summary>(sim id, structure, wall line x, z along the wall, which way the front faces in x)</summary>
    static readonly (string Id, string Structure, float WallX, float Z, float Facing)[] Sinks =
    {
        ("maple-sink", "maple-house", 4f, -17.4f, 1f),
        ("birch-sink", "birch-house", -7f, 11.2f, -1f),
    };

    public static void Place(LaneIndex lane, Node3D parent)
    {
        if (!ResourceLoader.Exists(Vanity)) return;
        var scene = GD.Load<PackedScene>(Vanity);
        foreach (var (id, structureId, wallX, z, facing) in Sinks)
        {
            if (lane.Pieces.ContainsKey(id)) continue;
            var floor = lane.Structures.TryGetValue(structureId, out var s) && s.FloorTop > 0.05f ? s.FloorTop : 0.34f;
            var sink = scene.Instantiate<Node3D>();
            sink.Name = id;
            sink.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_id"] = id, ["hearth_kind"] = "prop", ["hearth_structure"] = structureId });
            parent.AddChild(sink);
            sink.GlobalPosition = new Vector3(wallX + facing * (HalfWall + HalfDepth), floor, z);
            // Local +Z (the front) turned to face +x or -x, into the room.
            sink.Rotation = new Vector3(0, facing * Mathf.Pi / 2, 0);
            foreach (var mesh in sink.FindChildren("*", "MeshInstance3D", true, false))
                ((MeshInstance3D)mesh).CreateTrimeshCollision();
            lane.Pieces[id] = sink;
        }
    }
}
