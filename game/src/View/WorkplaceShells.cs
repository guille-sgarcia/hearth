using System.Collections.Generic;
using Godot;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// The workplaces that are buildings of their own, from <c>art/fittings/shops.py</c> (and the reading room from
/// <c>art/sculta</c>), stood in the city before that is indexed (<see cref="LaneIndex"/>) with each part marked as the
/// baked lane's are. So the cutaway, the reflections, the lamps, the collision and the batches take them for any other
/// building. What the baked lane had on the site is taken away.
/// </summary>
public static class WorkplaceShells
{
    /// <summary>The sites drawn from a shell rather than the baked lane.</summary>
    public static readonly IReadOnlyList<string> Sites = new[] { "bakery", "clinic", "reading-room" };

    /// <summary>Their lamps, from the middle of the plan: one over the work that burns by day too, one for the room.</summary>
    static readonly Dictionary<string, (Vector3 At, string Lamp)[]> Lamps = new()
    {
        ["bakery"] = new[] { (new Vector3(1.05f, 1.86f, 0.3f), "work"), (new Vector3(-1.1f, 2.1f, -0.7f), ""), (new Vector3(0, 1.1f, 1.35f), "fire") },
        ["clinic"] = new[] { (new Vector3(0.55f, 2.4f, 0.3f), "work"), (new Vector3(-1.5f, 2.4f, -0.3f), "") },
        ["reading-room"] = new[] { (new Vector3(0, 2.4f, 0.3f), "work") },
    };

    public static string PathOf(string siteId) => $"res://models/shells/{siteId}.glb";

    /// <summary>Where a site's shell stands: the centre of its plan, on the street's ground.</summary>
    public static Vector3 PlaceOf(WorkSite site) =>
        new((float)((site.MinX + site.MaxX) / 2), 0, (float)((site.MinZ + site.MaxZ) / 2));

    /// <summary>Stands every shell that was synced in <paramref name="city"/>, before the lane view indexes that; returns how many.</summary>
    public static int Place(Node3D city)
    {
        var placed = 0;
        var sheets = new Dictionary<string, Material>();
        foreach (var id in Sites)
        {
            var site = Workplaces.WorkSiteById(id);
            var path = PathOf(id);
            if (site == null || !ResourceLoader.Exists(path))
            {
                GD.PushWarning($"WorkplaceShells: no {path}; run tools/sync-models.sh");
                continue;
            }
            Clear(city, id);
            var shell = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            shell.Name = $"Shell_{id}";
            shell.Position = PlaceOf(site);
            city.AddChild(shell);
            foreach (var node in shell.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mesh = (MeshInstance3D)node;
                Share(mesh, sheets);
                if (id == "reading-room") MarkRoom(shell, mesh, id);
                else MarkPart(shell, mesh, id);
            }
            foreach (var (at, lamp) in Lamps[id])
            {
                var socket = new Node3D { Name = id + "_socket", Position = at };
                shell.AddChild(socket);
                var extras = Mark(socket, id, "light_socket");
                if (lamp != "") extras["hearth_lamp"] = lamp;
                socket.SetMeta("extras", extras);
            }
            placed += 1;
        }
        return placed;
    }

    /// <summary>What the baked lane has on the site goes, and is not indexed.</summary>
    static void Clear(Node3D city, string id)
    {
        foreach (var node in city.FindChildren("*", "Node3D", true, false))
        {
            if (!GodotObject.IsInstanceValid(node) || node.IsQueuedForDeletion()) continue;
            // (Some of the baked goods say only whose chunk they stand in.)
            if (HearthMeta.Kind(node) is "chunk" or "ground") continue;
            var whose = HearthMeta.Structure(node);
            if (whose != id && !(string.IsNullOrEmpty(whose) && HearthMeta.Kind(node) == "furniture" && node.GetParent() is { } chunk && chunk.Name == "chunk_" + id)) continue;
            node.GetParent().RemoveChild(node);
            node.Free();
        }
    }

    /// <summary>All of them are painted from one sheet: keep one copy of it, and of what draws with it.</summary>
    static void Share(MeshInstance3D mesh, Dictionary<string, Material> sheets)
    {
        for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.Mesh.SurfaceGetMaterial(i) is not { } own || !own.ResourceName.StartsWith("Shop")) continue;
            if (!sheets.TryGetValue(own.ResourceName, out var first)) sheets[own.ResourceName] = own;
            else if (first != own) mesh.Mesh.SurfaceSetMaterial(i, first);
        }
    }

    static Godot.Collections.Dictionary Mark(Node node, string id, string kind, string facing = "", bool outside = false)
    {
        var extras = new Godot.Collections.Dictionary { ["hearth_kind"] = kind, ["hearth_structure"] = id };
        if (facing != "") extras["hearth_facing"] = facing;
        if (outside) extras["hearth_exterior"] = 1;
        node.SetMeta("extras", extras);
        return extras;
    }

    /// <summary>A part's place by its name (art/fittings/shopkit.py).</summary>
    static void MarkPart(Node3D shell, MeshInstance3D mesh, string id)
    {
        var part = mesh.Name.ToString().Split('_');
        switch (part[0])
        {
            case "w": Mark(mesh, id, "wall", part[1], true); break;
            case "roof": Mark(mesh, id, "roof"); break;
            case "ceiling": Mark(mesh, id, "ceiling"); break;
            case "door": Hang(shell, mesh, id, part[1] == "r" ? -1 : 1); break;
            case "front": Mark(mesh, id, part[1] is "awning" or "canopy" ? "awning" : "trim"); break;
            case "path": case "yard": Mark(mesh, id, part[0]); break;
            case "goods": Mark(mesh, id, "goods"); break;
            case "floor":
                Mark(mesh, id, "floor");
                // (The index takes a building's plan from the one floor so named.)
                mesh.Name = id + "_floor";
                break;
            default: Mark(mesh, id, "furniture"); break;
        }
    }

    /// <summary>A leaf and its glass go on a node at the hinge, which is what swings.</summary>
    static void Hang(Node3D shell, MeshInstance3D mesh, string id, int hand)
    {
        var name = $"{id}_door_{(hand < 0 ? "r" : "l")}";
        if (shell.GetNodeOrNull<Node3D>(name) is not { } door)
        {
            door = new Node3D { Name = name, Position = mesh.Position };
            shell.AddChild(door);
            var extras = Mark(door, id, "door");
            extras["hearth_hand"] = hand;
            door.SetMeta("extras", extras);
        }
        Mark(mesh, id, "door_panel");
        var at = door.Transform.AffineInverse() * mesh.Transform;
        mesh.GetParent().RemoveChild(mesh);
        mesh.Owner = null;
        door.AddChild(mesh);
        mesh.Transform = at;
    }

    /// <summary>The reading room's parts have names of their own.</summary>
    static void MarkRoom(Node3D shell, MeshInstance3D mesh, string id)
    {
        var name = mesh.Name.ToString()["room_".Length..];
        var face = name switch { "east" or "glass_e" or "corner_ne" => "e", "west" or "glass_w" or "corner_nw" => "w", "north" or "glass_n" => "n", _ => "s" };
        if (name is "east" or "west" or "north" or "south") Mark(mesh, id, "wall", face, true);
        else if (name.StartsWith("glass") || name.StartsWith("corner") || name.StartsWith("head") || name.StartsWith("sill")) Mark(mesh, id, "wall", face, true);
        else if (name is "roof" or "ceiling") Mark(mesh, id, name);
        else if (name.StartsWith("door") || name.StartsWith("handle") || name.StartsWith("pane") || name.StartsWith("sign") || name.StartsWith("page")) Mark(mesh, id, "trim");
        else if (name == "floor") { Mark(mesh, id, "floor"); mesh.Name = id + "_floor"; }
        else Mark(mesh, id, "furniture");
        // (The index knows a window by its name.)
        if (name.StartsWith("glass") || name.StartsWith("pane")) mesh.Name = $"{id}_{name}_glass";
    }
}
