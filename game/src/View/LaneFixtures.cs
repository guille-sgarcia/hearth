using Godot;
using Hearth.Build;
using Hearth.Core.Sim;

namespace Hearth.View;

/// <summary>
/// Sim pieces the city file has no mesh for, drawn from the prop library:
/// the bathroom sinks of Maple House (on the west wall) and Birch House (on
/// the north room's east wall). Each is the basin vanity (origin at the foot,
/// its front along local +Z), backed onto the wall's inner face and tagged with
/// its sim id so the picker finds it. And Ash House's counter, laundry, bathroom, table, television and
/// the rest (<see cref="Builtins.KitDraw"/>), from the kit and the prop library, where the sim has them.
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

    /// <summary>A kit-drawn builtin: a holder at the piece's centre (its floor at y 0), the file under it turned and scaled to its place.</summary>
    public static Node3D? Make(Builtins.KitDraw draw)
    {
        if (BuildKit.Shared.Make(draw.Stem) is not { } model) return null;
        var holder = new Node3D();
        model.Rotation = new Vector3(0, (float)draw.Yaw, 0);
        model.Scale = new Vector3((float)draw.ScaleX, (float)draw.ScaleY, (float)draw.ScaleZ);
        holder.AddChild(model);
        model.Position = new Vector3(0, -HouseholdView.LocalBox(holder).Position.Y, 0);
        return holder;
    }

    /// <summary>
    /// Ash House's kit-drawn pieces while it is not a build-mode shell (which draws them itself). Not the loft's: those
    /// come with the loft's floor, from <see cref="Hearth.Play.AshParts"/>.
    /// </summary>
    static void PlaceKit(LaneIndex lane, Node3D parent)
    {
        foreach (var def in Builtins.Of("ash-house"))
        {
            if (def.Kit == null || def.Story > 0 || lane.Pieces.ContainsKey(def.Id) || Make(def.Kit) is not { } node) continue;
            node.Name = def.Id;
            node.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_id"] = def.Id, ["hearth_kind"] = "prop", ["hearth_structure"] = def.Structure });
            parent.AddChild(node);
            var floor = lane.Inside((float)def.X, (float)def.Z) is { Kind: StructureKind.House } house ? house.FloorTop : 0f;
            node.GlobalPosition = new Vector3((float)def.X, floor, (float)def.Z);
            Collide(node);
            // Keep the cached mesh in model space. Ash also uses a smaller, turned bookcase.
            if (HomeCopies.Has(def.Kit.Stem)) HomeCopies.Add(node.GetChild<Node3D>(0), def.Kit.Stem, null);
            TelevisionView.Attach(node.GetChild<Node3D>(0), def.Kit.Stem, def.ObjectId ?? def.Id);
            lane.Pieces[def.Id] = node;
        }
    }

    /// <summary>Collision for a prop, so a click finds it.</summary>
    public static void Collide(Node3D node)
    {
        foreach (var mesh in node.FindChildren("*", "MeshInstance3D", true, false))
            ((MeshInstance3D)mesh).CreateTrimeshCollision();
    }

    public static void Place(LaneIndex lane, Node3D parent)
    {
        PlaceKit(lane, parent);
        // Replace Ash's plain bedside block and baked lamp under their original roots (after
        // LaneMaterials, so BuildKit's glTF materials keep their authored colour space).
        if (lane.City.FindChild("ash_stand", true, false) is MeshInstance3D standNode && BuildKit.Shared.Make("bedroom/nightstand") is { } standModel)
        {
            standNode.Mesh = null;
            if (lane.City.FindChild("ash_stand_top", true, false) is MeshInstance3D standTop) standTop.Mesh = null;
            HomeCopies.Add(standModel, "bedroom/nightstand", null);
            standModel.Position = new Vector3(0, -0.24f, 0);
            standModel.Scale = new Vector3(0.46f / 0.55f, 0.52f / 0.586f, 0.42f / 0.45f);
            standNode.AddChild(standModel);
        }
        if (lane.City.FindChild("ash_lamp", true, false) is MeshInstance3D lampNode && BuildKit.Shared.Make("bedroom/bedside-lamp") is { } lampModel)
        {
            lampNode.Mesh = null;
            if (lane.City.FindChild("ash_lamp_base", true, false) is MeshInstance3D lampBase) lampBase.Mesh = null;
            if (lane.City.FindChild("ash_lamp_stem", true, false) is MeshInstance3D lampStem) lampStem.Mesh = null;
            HomeCopies.Add(lampModel, "bedroom/bedside-lamp", null);
            lampModel.Position = new Vector3(0, -0.46f, 0);
            lampNode.AddChild(lampModel);
        }
        HouseholdView.DressOpenings(lane);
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
            Collide(sink);
            lane.Pieces[id] = sink;
        }
    }
}
