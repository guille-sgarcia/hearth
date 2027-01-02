using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// The Bellows (docs/swarm/CLUB.md): its building from <c>art/fittings/bellows.py</c>, stood in the city before
/// that is indexed (<see cref="LaneIndex"/>), each part marked as the baked lane's are. So the cutaway, the reflections,
/// the lamps, the collision, the grass and the batches take it for one more building. What stands in it are ordinary
/// pieces from <see cref="ClubPlan"/>, placed with the houses' own (<see cref="FurnishProps"/>).
/// </summary>
public static class ClubShell
{
    public const string Path = "res://models/shells/bellows-club.glb";
    /// <summary>Further off than this its rooms are not drawn while it is closed: glass and roof hide them.</summary>
    public const float RoomsFrom = 38f;
    /// <summary>And whoever minds the desk is there from this far off: a whole figure, small behind the glass.</summary>
    public const float MinderFrom = 16f;

    static readonly Vector3 Middle = new((float)(ClubPlan.MinX + ClubPlan.MaxX) / 2, 0, (float)(ClubPlan.MinZ + ClubPlan.MaxZ) / 2);

    /// <summary>Its pieces as the furnishings are placed; the still ones too.</summary>
    public static readonly IReadOnlyList<Furnish.Piece> Pieces = ClubPlan.PIECES.Concat(ClubPlan.STILL).Where((piece) => piece.Model != "")
        .Select((piece) => new Furnish.Piece(piece.Id, piece.Kind, Club.ID, piece.Label, piece.X, piece.Z, piece.UseX, piece.UseZ, piece.Sx, piece.Sz, piece.Model)).ToList();

    /// <summary>Room lamps (x, z) and whether they burn by day as well. (Every one more is worked out again for each point of the floor.)</summary>
    static readonly (float X, float Z, string Lamp)[] Lamps =
    {
        (45f, 6.4f, ""), (44.8f, 13.4f, "hall"),
    };

    static void Mark(Node node, string kind, string facing = "", bool outside = false)
    {
        var extras = new Godot.Collections.Dictionary { ["hearth_kind"] = kind, ["hearth_structure"] = Club.ID };
        if (facing != "") extras["hearth_facing"] = facing;
        if (outside) extras["hearth_exterior"] = 1;
        node.SetMeta("extras", extras);
    }

    /// <summary>Stand it under <paramref name="city"/>, before the lane view indexes that. False when it was not synced.</summary>
    public static bool Place(Node3D city)
    {
        if (!ResourceLoader.Exists(Path))
        {
            GD.PushWarning($"ClubShell: no {Path}; run tools/sync-models.sh");
            return false;
        }
        var shell = GD.Load<PackedScene>(Path).Instantiate<Node3D>();
        shell.Name = "Shell_" + Club.ID;
        shell.Position = Middle;
        city.AddChild(shell);
        var door = new Node3D { Name = "club_door", Position = new Vector3(-0.75f, 0, (float)ClubPlan.MinZ - Middle.Z) };
        shell.AddChild(door);
        Mark(door, "door");
        foreach (var node in shell.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            var name = mesh.Name.ToString();
            var part = name.Split('_');
            switch (part[0])
            {
                case "w":
                    // (The sign hangs above the street wall and goes at once when it does: shrinking with it, its letters were a white line in the air.)
                    if (part[1] == "s" && part[2] is "sign" or "mark") Mark(mesh, "trim");
                    else Mark(mesh, "wall", part[1], true);
                    // (The plaster, with the same openings, throws the wall's shadow: the boards outside it would only throw it again, in
                    // thousands of corners. And what hangs a hand's breadth off it at most throws none worth drawing.)
                    if (part[2] is "base" or "upper" or "pictures" or "clock" or "towels" or "mirror" or "mirrorframe" or "mark") mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    break;
                case "p": Mark(mesh, "wall"); break;
                case "roof": Mark(mesh, "roof"); break;
                case "ceiling": Mark(mesh, "ceiling"); break;
                case "door":
                    Mark(mesh, "door_panel");
                    var at = mesh.GetParent<Node3D>() == shell ? mesh.Transform : mesh.GetParent<Node3D>().Transform * mesh.Transform;
                    mesh.GetParent().RemoveChild(mesh);
                    mesh.Owner = null;
                    door.AddChild(mesh);
                    mesh.Transform = door.Transform.AffineInverse() * at;
                    break;
                default:
                    Mark(mesh, "floor");
                    // (The index takes a building's plan from the one floor so named.)
                    if (part[1] == "slab") mesh.Name = "club_floor";
                    break;
            }
        }
        foreach (var (x, z, lamp) in Lamps)
        {
            var socket = new Node3D { Name = "club_socket", Position = new Vector3(x, 2.85f, z) - Middle };
            shell.AddChild(socket);
            Mark(socket, "light_socket");
            if (lamp != "")
            {
                var extras = socket.GetMeta("extras").AsGodotDictionary();
                extras["hearth_lamp"] = lamp;
                socket.SetMeta("extras", extras);
            }
        }
        return true;
    }
}
