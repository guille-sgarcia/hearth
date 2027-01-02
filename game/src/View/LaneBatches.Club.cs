using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Aabb = Godot.Aabb;
using Hearth.Build;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// The machines and furniture of the Bellows. They draw themselves (their paint is in their corners), each with a copy for
/// far off (<see cref="HomeCopies"/>). Whatever in a room has no part that moves is joined once more, all copies to one and
/// all shadows to one: from further off than the copies begin it is one draw, and at any distance it throws one shadow.
/// </summary>
public sealed partial class LaneBatches
{
    sealed class Room
    {
        public required string Name;
        public readonly List<Node3D> Pieces = new();
        /// <summary>What the joined copy stands in for, and the shadows the joined one replaces for good.</summary>
        public readonly List<(MeshInstance3D Mesh, uint Layers)> Own = new(), Shades = new();
        public Aabb Box;
        public MeshInstance3D? Copy, Shade;
        public bool Standing;
    }

    static readonly string[] Moving = { "Belt", "Crank", "Bag", "Bar" };
    readonly List<Room> _clubRooms = new();
    /// <summary>Room by room: the pieces still to be read (one a frame), and what was read of them.</summary>
    readonly Queue<(Room Room, Node3D Piece)> _toRead = new();
    readonly Dictionary<Room, (HomeCopies.Gathered Few, HomeCopies.Gathered Whole)> _read = new();
    readonly Queue<(Room Room, ImporterMesh Few, ImporterMesh Whole)> _joined = new();
    bool _clubReady;
    int _clubPieces = -1;
    (bool Seen, bool Open) _rooms = (true, true);

    /// <summary>A piece of the club that has a copy for far off is not batched with the walls: its copy takes over from it.</summary>
    static bool HasCopy(MeshInstance3D mesh, string structure) => structure == Club.ID && !mesh.VisibilityParent.IsEmpty;

    /// <summary>
    /// Open, the Bellows has some walls down, and the batch of its shell steps aside for all of them. Each wall that still stands
    /// whole is then drawn as one: these are batches of the same nodes, a wall each.
    /// </summary>
    void AddClubWalls()
    {
        if (_batches.Find((b) => b.Shell && b.Structure == Club.ID) is not { } shell) return;
        foreach (var wall in shell.Nodes.GroupBy((node) => node.Name.ToString()[..Math.Min(4, node.Name.ToString().Length)]).Where((g) => g.Key is "w_w_" or "w_e_" or "w_n_").ToList())
        {
            var part = new Batch { Name = $"{Club.ID}_{wall.Key}", Structure = Club.ID, Shell = true, Furniture = false, Inside = false, Box = shell.Box, Of = shell };
            part.Nodes.AddRange(wall);
            _batches.Add(part);
        }
    }

    static string RoomOf(Vector3 at) => at.Z < ClubPlan.LoungeZ ? "lounge" : at.X > ClubPlan.ChangeX && at.Z > ClubPlan.ChangeZ ? "change" : "gym";

    void GatherClub()
    {
        _clubPieces = _lane.Pieces.Count;
        foreach (var room in _clubRooms)
        {
            Stand(room, false);
            foreach (var (mesh, layers) in room.Shades) if (GodotObject.IsInstanceValid(mesh)) RenderLayers.Set(mesh, layers);
            room.Copy?.QueueFree();
            room.Shade?.QueueFree();
        }
        _clubRooms.Clear();
        _toRead.Clear();
        _read.Clear();
        _rooms = (true, true);
        if (Off || _compatibility) return;
        foreach (var piece in _lane.Pieces.Values)
        {
            if (!GodotObject.IsInstanceValid(piece) || HearthMeta.Structure(piece) != Club.ID) continue;
            if (piece.GetNodeOrNull("Far") is not MeshInstance3D || Array.Exists(Moving, (part) => piece.FindChild(part, true, false) != null)) continue;
            var name = RoomOf(piece.GlobalPosition);
            var room = _clubRooms.Find((r) => r.Name == name);
            if (room == null) _clubRooms.Add(room = new Room { Name = name });
            room.Pieces.Add(piece);
            _toRead.Enqueue((room, piece));
        }
    }

    /// <summary>One piece's two copies read, in the lane's own frame (the main thread's part).</summary>
    void ReadPiece(Room room, Node3D piece)
    {
        if (!_read.TryGetValue(room, out var into)) _read[room] = into = (new(), new());
        var (far, shade) = (piece.GetNode<MeshInstance3D>("Far"), piece.GetNode<MeshInstance3D>("Shade"));
        foreach (var (from, to) in new[] { (far, into.Few), (shade, into.Whole) })
            for (var i = 0; i < from.Mesh.GetSurfaceCount(); i++)
            {
                using var arrays = from.Mesh.SurfaceGetArrays(i);
                to.Add(arrays, from.GlobalTransform, Colors.White, true, from.Mesh.SurfaceGetMaterial(i) is BaseMaterial3D { VertexColorIsSrgb: false });
            }
        foreach (var mesh in BuildKit.Meshes(piece).Append(far).Append(shade).Distinct())
        {
            if (mesh == shade) room.Shades.Add((mesh, mesh.Layers));
            else room.Own.Add((mesh, mesh.Layers));
            var box = LaneIndex.WorldBox(mesh);
            room.Box = room.Box.Size == Vector3.Zero ? box : room.Box.Merge(box);
        }
        if (_toRead.Any((next) => next.Room == room)) return;
        _read.Remove(room);
        var (few, whole) = into;
        var paint = HomeCopies.Painted;
        People.Quiet.Pool();
        Beside.Run(Task.Run(() =>
        {
            if (WayOut.Closing) return;
            ImporterMesh Joined(HomeCopies.Gathered part)
            {
                var mesh = new ImporterMesh();
                mesh.AddSurface(Mesh.PrimitiveType.Triangles, part.Arrays(), null, null, paint);
                mesh.GenerateLods(60, 25, new Godot.Collections.Array());
                return mesh;
            }
            try
            {
                var made = (room, Joined(few), Joined(whole));
                lock (_lock) _joined.Enqueue(made);
            }
            catch (Exception error) { GD.PushWarning($"Club {room.Name}: {error.Message}"); }
        }));
    }

    void FinishRoom(Room room, ImporterMesh few, ImporterMesh whole)
    {
        // (Read before the club was furnished anew.)
        if (!_clubRooms.Contains(room)) return;
        MeshInstance3D Node(string name, ImporterMesh mesh, GeometryInstance3D.ShadowCastingSetting casts)
        {
            var node = new MeshInstance3D { Name = $"club_{room.Name}_{name}", Mesh = mesh.GetMesh(), CastShadow = casts, GIMode = GeometryInstance3D.GIModeEnum.Disabled, Visible = false };
            AddChild(node);
            return node;
        }
        room.Copy = Node("copy", few, GeometryInstance3D.ShadowCastingSetting.On);
        room.Copy.GIMode = GeometryInstance3D.GIModeEnum.Dynamic;
        room.Shade = Node("shade", whole, GeometryInstance3D.ShadowCastingSetting.ShadowsOnly);
        foreach (var (mesh, _) in room.Shades) if (GodotObject.IsInstanceValid(mesh)) RenderLayers.Set(mesh, 0);
        // (From twelve metres and more, all of it together is asked for finer than each piece by itself would be.)
        room.Copy.LodBias = .3f;
        foreach (var (mesh, _) in room.Own) if (GodotObject.IsInstanceValid(mesh)) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _rooms = (!_rooms.Seen, _rooms.Open);
    }

    /// <summary>How far the eye is from the nearest of it.</summary>
    static float Away(Aabb box, Vector3 eye) => eye.DistanceTo(eye.Clamp(box.Position, box.End));

    static void Stand(Room room, bool standing)
    {
        if (room.Standing == standing) return;
        room.Standing = standing;
        foreach (var (mesh, layers) in room.Own) if (GodotObject.IsInstanceValid(mesh)) RenderLayers.Set(mesh, standing ? 0 : layers);
    }

    /// <summary>From too far away to see into the rooms everything in them is put away, and closed up nobody sees the shadows.</summary>
    void ClubRooms(Vector3 eye, bool open)
    {
        if (!_lane.Structures.TryGetValue(Club.ID, out var club)) return;
        if (_clubPieces != _lane.Pieces.Count) GatherClub();
        if (_toRead.TryDequeue(out var next)) ReadPiece(next.Room, next.Piece);
        (Room Room, ImporterMesh Few, ImporterMesh Whole) made = default;
        lock (_lock) _joined.TryDequeue(out made);
        if (made.Room != null) FinishRoom(made.Room, made.Few, made.Whole);

        var seen = open || club.Plan.Grow(ClubShell.RoomsFrom).HasPoint(new Vector2(eye.X, eye.Z));
        foreach (var room in _clubRooms)
        {
            if (room.Copy == null) continue;
            Stand(room, Away(room.Box, eye) > HomeCopies.Far - (room.Standing ? 1 : .5f));
            if (room.Copy.Visible != (seen && room.Standing)) room.Copy.Visible = seen && room.Standing;
            // (The copy throws its own shadow. In full only on the pieces themselves, close by: a coarser one would lie on them as stripes.)
            var casts = open ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            if (room.Copy.CastShadow != casts) room.Copy.CastShadow = casts;
            if (room.Shade!.Visible != (open && !room.Standing)) room.Shade.Visible = open && !room.Standing;
        }
        if ((seen, open) == _rooms) return;
        _rooms = (seen, open);
        foreach (var piece in _lane.Pieces.Values)
        {
            if (!GodotObject.IsInstanceValid(piece) || HearthMeta.Structure(piece) != Club.ID) continue;
            piece.Visible = seen;
            if (piece.FindChild("Shade", true, false) is not MeshInstance3D shade) continue;
            shade.Visible = open;
            // (Seen from above and never close by, as so many are: a shadow of the shape's own lighter meshes will do.)
            shade.LodBias = 1;
        }
    }
}
