using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>What a structure is: a closed house, the green's open pavilion, a workplace, or the street.</summary>
public enum StructureKind { House, Pavilion, Workplace, Street }

/// <summary>
/// One house, pavilion or workplace of the lane as the city file draws it:
/// its walls, roofs, doors, glass and light sockets, and its plan rectangle
/// (from its floor mesh, which matches <c>STRUCTURES</c> in the sim's layout).
/// </summary>
public sealed class LaneStructure
{
    public required string Id { get; init; }
    public StructureKind Kind { get; init; }
    public Node3D? Chunk { get; set; }
    /// <summary>Plan rectangle on the ground (x, z), from the floor.</summary>
    public Rect2 Plan { get; set; }
    /// <summary>Top of the finished floor.</summary>
    public float FloorTop { get; set; }
    public List<MeshInstance3D> Walls { get; } = new();
    public List<MeshInstance3D> Roofs { get; } = new();
    public List<MeshInstance3D> Floors { get; } = new();
    public List<Node3D> Doors { get; } = new();
    // Names in the imported lane carry the same run numbers as the adopted drawing.
    // Record the full pose before the first cut, even if the edit is made with walls down.
    public Dictionary<string, List<MeshInstance3D>> Runs { get; } = new();
    public Dictionary<MeshInstance3D, Transform3D> Standing { get; } = new();
    public void IndexRun(MeshInstance3D mesh, string name)
    {
        string id;
        if (name.StartsWith(Id + "_frame_") || name.StartsWith(Id + "_jamb_") || name == Id + "_door_head")
            id = $"entry-{Id}";
        else if (name.StartsWith(Id + "_wall_") && name.Split('_') is [_, "wall", _, var number, ..] && int.TryParse(number, out _))
            id = $"kept-{Id}-{number}";
        else return;
        if (!Runs.TryGetValue(id, out var run)) Runs[id] = run = new();
        run.Add(mesh);
        Standing[mesh] = mesh.GlobalTransform;
    }

    public List<MeshInstance3D> Glass { get; } = new();
    // Rest positions survive the original wall being cut to a stub or hidden during a rebuild.
    public List<(MeshInstance3D Mesh, Vector3 At)> FrontFittings { get; } = new();
    public List<Node3D> Sockets { get; } = new();
    /// <summary>Interior door jambs (trim), which stand and fall with the partitions.</summary>
    public List<MeshInstance3D> Jambs { get; } = new();

    /// <summary>True inside the closed rectangle, with the same small margins as <c>insideClosedHouse</c>.</summary>
    public bool Contains(float x, float z) =>
        x > Plan.Position.X + 0.2f && x < Plan.End.X - 0.2f && z > Plan.Position.Y + 0.28f && z < Plan.End.Y - 0.2f;
}

/// <summary>
/// An index of the imported Cinder Lane: every structure, chunk, light socket,
/// street lantern, wall, roof, door and pane, read from the Blender properties
/// (<see cref="HearthMeta"/>). Built once after the city enters the tree, so
/// world boxes are measured at rest.
/// </summary>
public sealed class LaneIndex
{
    public Node3D City { get; }
    public Dictionary<string, LaneStructure> Structures { get; } = new();
    public Dictionary<string, Node3D> Chunks { get; } = new();
    public List<MeshInstance3D> Walls { get; } = new();
    public List<MeshInstance3D> Roofs { get; } = new();
    public List<Node3D> Doors { get; } = new();
    /// <summary>Exterior wall meshes: what pulls the camera in when it is behind them.</summary>
    public List<MeshInstance3D> Solids { get; } = new();
    /// <summary>Light sockets (empties) with their <c>hearth_lamp</c>: "", "bed" or "work".</summary>
    public List<(Node3D Socket, string Lamp, string Structure)> Sockets { get; } = new();
    /// <summary>Street lantern heads and bulbs (<c>hearth_glow = street</c>).</summary>
    public List<MeshInstance3D> StreetGlow { get; } = new();
    /// <summary>Window panes and door glass.</summary>
    public List<MeshInstance3D> Glass { get; } = new();
    /// <summary>Every mesh in the city with its kind, for the material pass.</summary>
    public List<(MeshInstance3D Mesh, string Kind)> Meshes { get; } = new();
    /// <summary>Window boxes, curtains, corner trims and downspouts that go when their wall comes down.</summary>
    public List<MeshInstance3D> Dressings { get; } = new();
    /// <summary>Furniture roots by their sim object id (<c>hearth_id</c>: ash-bed, ash-desk, birch-cupboard, ...).</summary>
    public Dictionary<string, Node3D> Pieces { get; } = new();
    /// <summary>Porch roofs and awnings, put away while they hide the person.</summary>
    public List<MeshInstance3D> Canopies { get; } = new();

    LaneIndex(Node3D city) => City = city;

    public static LaneIndex Build(Node3D city)
    {
        var index = new LaneIndex(city);
        index.Walk(city, null);
        index.Measure();
        return index;
    }

    /// <summary>The structure whose plan holds the point (houses with the closed margins), if any.</summary>
    public LaneStructure? Inside(float x, float z)
    {
        foreach (var s in Structures.Values)
        {
            if (s.Kind == StructureKind.Street || s.Plan.Size == Vector2.Zero) continue;
            if (s.Kind == StructureKind.House ? s.Contains(x, z) : new Rect2(s.Plan.Position, s.Plan.Size).HasPoint(new Vector2(x, z))) return s;
        }
        return null;
    }

    /// <summary>The house whose yard the point is in (within <paramref name="reach"/> metres of its walls).</summary>
    public LaneStructure? HouseBeside(float x, float z, float reach = 4f)
    {
        foreach (var s in Structures.Values)
        {
            if (s.Kind != StructureKind.House) continue;
            if (s.Plan.Grow(reach).HasPoint(new Vector2(x, z))) return s;
        }
        return null;
    }

    static StructureKind KindOf(string id) => id switch
    {
        "cinder-street" => StructureKind.Street,
        "cinder-green" => StructureKind.Pavilion,
        _ when id.EndsWith("-house") => StructureKind.House,
        _ => StructureKind.Workplace,
    };

    LaneStructure StructureOf(string id)
    {
        if (!Structures.TryGetValue(id, out var s))
        {
            s = new LaneStructure { Id = id, Kind = KindOf(id) };
            Structures[id] = s;
        }
        return s;
    }

    void Walk(Node node, string? chunk)
    {
        var kind = HearthMeta.Kind(node);
        var structureId = HearthMeta.Structure(node);
        if (kind == "chunk" && node is Node3D chunkNode)
        {
            chunk = HearthMeta.Str(node, "hearth_chunk");
            if (chunk != "")
            {
                Chunks[chunk] = chunkNode;
                StructureOf(chunk).Chunk = chunkNode;
            }
        }
        var structure = structureId != "" ? StructureOf(structureId) : null;
        var pieceId = HearthMeta.Str(node, "hearth_id");
        if (pieceId != "" && node is Node3D piece) Pieces[pieceId] = piece;
        var name = node.Name.ToString();
        // (The boards over Ash House's two ends, ash-house_gable_w.001 and _e.001, are down as walls, as no other house's are: with the roof off they were
        // cut like one, and a strip was left hanging over the side yard.)
        if (kind == "wall" && structure?.Kind == StructureKind.House && name.Contains("_gable_")) kind = "roof";
        switch (node)
        {
            case MeshInstance3D mesh:
                Meshes.Add((mesh, kind));
                // SDFGI keeps static occluders in its camera-centred cache even
                // after a cut. Inside() includes workplaces, and canopies can hide independently.
                if (kind is "roof" or "ceiling" or "awning" || IsCanopyName(name)
                    || WallCutaway.CapOf(mesh) != null)
                    mesh.GIMode = GeometryInstance3D.GIModeEnum.Dynamic;
                if (structure?.Kind == StructureKind.House && kind is "wall" or "trim") structure.IndexRun(mesh, name);
                if (kind == "wall")
                {
                    Walls.Add(mesh);
                    structure?.Walls.Add(mesh);
                    if (HearthMeta.Num(node, "hearth_exterior") == 1) Solids.Add(mesh);
                }
                if (kind is "roof" or "ceiling" or "awning")
                {
                    Roofs.Add(mesh);
                    structure?.Roofs.Add(mesh);
                }
                if (kind == "awning" || IsCanopyName(name)) Canopies.Add(mesh);
                if (kind == "floor") structure?.Floors.Add(mesh);
                if (kind == "floor" && structure is not null && name.EndsWith("_floor"))
                {
                    var box = WorldBox(mesh);
                    structure.Plan = new Rect2(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z);
                    structure.FloorTop = box.End.Y;
                }
                // A doorway's jambs and the head over it come down with the partitions round them
                // (left standing, the head floated over the cut rooms as a bar).
                if (kind == "trim" && (name.Contains("_jamb_") || name.Contains("_door_head"))) structure?.Jambs.Add(mesh);
                if (HearthMeta.Str(node, "hearth_glow") == "street") StreetGlow.Add(mesh);
                if (name.EndsWith("_glass") || name.EndsWith("_pane") || name.Contains("clerestory"))
                {
                    Glass.Add(mesh);
                    structure?.Glass.Add(mesh);
                }
                if (IsWallDressing(name)) Dressings.Add(mesh);
                break;
            case Node3D n3 when kind == "door":
                Doors.Add(n3);
                structure?.Doors.Add(n3);
                break;
            case Node3D n3 when kind == "light_socket":
                Sockets.Add((n3, HearthMeta.Str(node, "hearth_lamp"), structureId));
                structure?.Sockets.Add(n3);
                break;
        }
        foreach (var child in node.GetChildren()) Walk(child, chunk);
    }

    /// <summary>Houses whose floor mesh was missing get the box of their walls instead.</summary>
    void Measure()
    {
        foreach (var s in Structures.Values)
        {
            if (s.Plan.Size != Vector2.Zero || s.Walls.Count == 0) continue;
            var box = WorldBox(s.Walls[0]);
            foreach (var wall in s.Walls) box = box.Merge(WorldBox(wall));
            s.Plan = new Rect2(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z);
            s.FloorTop = box.Position.Y;
        }
    }

    /// <summary>
    /// What hangs on an exterior wall and must go when the wall comes down: a window box, a
    /// curtain or its rod, a corner trim or a downspout. (Godot turns the dots in names into underscores.)
    /// </summary>
    public static bool IsDoorSurround(string name) =>
        name.Contains("-house_frame_") || name is "ash-house_door_head" or "ash-house_jamb_l" or "ash-house_jamb_r";

    public static bool IsWallDressing(string name) =>
        IsDoorSurround(name) || name.Contains("-house_base_") ||
        name.StartsWith("WindowBox") ||
        System.Text.RegularExpressions.Regex.IsMatch(name, @"_curtain_[a-z]_\d+(_rod)?$|_corner_\d+$|_downspout$");

    /// <summary>A workplace's own sign and what is painted on it ("bakery_sign", "bakery_signloaf").</summary>
    public static bool IsShopSign(string name) => System.Text.RegularExpressions.Regex.IsMatch(name, "_sign(loaf|apple)?$");

    /// <summary>Porch roofs and posts, awnings, canopies and bay caps.</summary>
    public static bool IsCanopyName(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, "porch ?(roof|posts)|awning|canopy|bay ?(cap|roof)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>The mesh's box in world space (the node must be in the tree).</summary>
    public static Aabb WorldBox(VisualInstance3D mesh) => mesh.GlobalTransform * mesh.GetAabb();
}
