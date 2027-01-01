using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Build;
using Aabb = Godot.Aabb;

namespace Hearth.View;

/// <summary>
/// Stands the lane file's furniture on the floors. Every house's bed, desk, sofa, fridge, cupboard and bench was
/// authored with its feet on the ground (y 0), but the houses' floors are at 0.34 m, so each was sunk a third of a
/// metre (and Ash House's plant pot, 0.28 m tall, was under the boards altogether). The web build lifted them when it
/// loaded the file (<c>restFeet</c> in neighborhood.ts); this is that step. Only the scene's transforms change, never the
/// file, and it runs before the lane's collision is built so what is clicked is where it is drawn.
/// </summary>
public static class LaneFurniture
{
    /// <summary>
    /// The lane file's loose plant, table and chair (a bare ball with its pot under the floor; slabs; a chair with no
    /// legs), drawn from the kit instead (<see cref="Builtins.KitDraw"/>).
    /// </summary>
    static readonly string[] Replaced = { "ash_plant", "ash_plant_pot", "ash_table_top", "ash_table_leg_0", "ash_table_leg_1", "ash_table_leg_2", "ash_table_leg_3", "ash_table_chair", "ash_table_chair_back" };

    /// <summary>Each house's rug in the lane file, and the weave it has.</summary>
    static readonly (string Name, string Weave)[] Rugs =
    {
        ("ash-house_rug", "brick"), ("birch-house_rug", "indigo"), ("cedar-house_rug", "moss"), ("maple-house_rug", "indigo"),
        ("willow-house_rug", "brick"), ("moss-house_rug", "moss"), ("orchard-house_rug", "brick"), ("ash_rug", "great"),
    };

    /// <summary>Before the lane is indexed: take out what is replaced, and part the desk's chair from the desk (the sim has it as its own piece).</summary>
    public static void Sort(Node3D city)
    {
        foreach (var name in Replaced)
        {
            if (city.FindChild(name, true, false) is not { } node) continue;
            node.GetParent().RemoveChild(node);
            node.Free();
        }
        // Keep the baked roots. BuiltinDrawing still moves, hides and restores each by id.
        Replace("ash-fridge", "fridge", "fridge_");
        Replace("ash-sofa", "sofa", "sofa_");
        foreach (var house in new[] { "ash", "birch", "maple", "willow", "moss", "orchard" }) Replace($"{house}-bed", "bed", "bed_");
        foreach (var house in new[] { "birch", "cedar", "maple", "willow", "moss", "orchard" }) Replace($"{house}-cupboard", "home/house-cupboard", "cup_");
        // The rugs were slabs in three flat colours, the same in every house.
        foreach (var (name, weave) in Rugs)
            if (city.FindChild(name, true, false) is MeshInstance3D slab && Instead(slab, $"home/house-rug-{weave}", name) is { } rug)
                rug.Position = new Vector3(0, -.0115f, 0);
        // Out of doors: the two public benches, and Ash's letterbox and wheeled bin.
        Replace("green-bench", "bench", "bench_");
        Replace("cedar-bench", "bench", "bench_");
        Replace("AshFront_mailbox", "mailbox", "Mailbox");
        Replace("AshFront_curb-bin", "curb-bin", "CurbBin");
        // The pots at either side of the front doors (a clay cone with three balls) are meshes of their own.
        foreach (var pot in city.FindChildren("*-house_planter_?", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList())
        {
            // (Turned, so that the two of a door are not the same bunch.)
            var turn = pot.Position.X * 1.7f;
            Instead(pot, "planter", pot.Name)?.RotateY(turn);
        }

        // A mesh of its own gives way to a model under a node of the same name, place and tags.
        static Node3D? Instead(MeshInstance3D old, string stem, string name)
        {
            if (BuildKit.Shared.Make(stem) is not { } model) return null;
            var root = new Node3D { Transform = old.Transform };
            if (old.HasMeta("extras")) root.SetMeta("extras", old.GetMeta("extras"));
            var parent = old.GetParent();
            parent.RemoveChild(old);
            old.Free();
            root.Name = name;
            parent.AddChild(root);
            root.AddChild(model);
            PlacedModel.Attach(model, stem, name);
            return model;
        }

        void Replace(string id, string stem, string parts)
        {
            if (city.FindChild(id, true, false) is not Node3D root ||
                BuildKit.Shared.Make(stem) is not { } model) return;
            foreach (var old in root.GetChildren().OfType<MeshInstance3D>().Where(m => m.Name.ToString().StartsWith(parts)).ToList())
            {
                root.RemoveChild(old);
                old.Free();
            }
            root.AddChild(model);
            PlacedModel.Attach(model, stem, id);
        }

        if (city.FindChild("ash-desk", true, false) is not Node3D desk) return;
        var parts = desk.GetChildren().OfType<Node3D>().Where((part) => part.Name.ToString().StartsWith("chair_")).ToList();
        if (parts.Count == 0) return;
        var chair = new Node3D { Name = "ash-desk-chair" };
        chair.SetMeta("extras", new Godot.Collections.Dictionary { ["hearth_id"] = "ash-desk-chair", ["hearth_kind"] = "furniture", ["hearth_structure"] = "ash-house" });
        desk.GetParent().AddChild(chair);
        var def = Builtins.ById("ash-desk-chair");
        if (def != null) chair.GlobalPosition = new Vector3((float)def.X, 0, (float)def.Z);
        foreach (var part in parts) part.Reparent(chair, true);
    }

    /// <summary>After the lane is indexed (its floors measured), before its collision: every piece indoors onto its floor.</summary>
    public static void Rest(LaneIndex lane)
    {
        var pieces = lane.Pieces.Values.Where((node) => GodotObject.IsInstanceValid(node)).ToHashSet();
        var lifted = 0;
        foreach (var piece in pieces)
        {
            // (A piece inside another rides on it.)
            if (Ancestor(piece, pieces)) continue;
            if (Lift(lane, new List<Node3D> { piece })) lifted++;
            LegsToFloor(lane, piece);
        }
        var bedside = Builtins.ById("ash-lamp")!.Nodes.Select((name) => lane.City.FindChild(name, true, false)).OfType<Node3D>().ToList();
        if (bedside.Count > 0 && Lift(lane, bedside)) lifted++;
        GD.Print($"Lane furniture: {lifted} pieces stood on their floors");
    }

    static bool Ancestor(Node node, HashSet<Node3D> set)
    {
        for (var at = node.GetParent(); at != null; at = at.GetParent())
            if (at is Node3D n3 && set.Contains(n3)) return true;
        return false;
    }

    /// <summary>The box of every mesh of the nodes, in the world.</summary>
    static Aabb? Bounds(IEnumerable<Node3D> nodes)
    {
        Aabb? box = null;
        foreach (var node in nodes)
        {
            foreach (var mesh in Hearth.Build.BuildKit.Meshes(node))
            {
                if (mesh.Mesh == null) continue;
                var b = LaneIndex.WorldBox(mesh);
                box = box is { } have ? have.Merge(b) : b;
            }
        }
        return box;
    }

    static float? FloorUnder(LaneIndex lane, Aabb box)
    {
        var at = box.GetCenter();
        return lane.Inside(at.X, at.Z) is { Kind: StructureKind.House } house && house.FloorTop > 0.05f ? house.FloorTop : null;
    }

    static bool Lift(LaneIndex lane, List<Node3D> nodes)
    {
        if (Bounds(nodes) is not { } box || FloorUnder(lane, box) is not { } floor) return false;
        var up = floor - box.Position.Y;
        // (Only what is sunk: a piece that stands or hangs above the floor is left.)
        if (up is < 0.01f or > 0.6f) return false;
        foreach (var node in nodes) node.GlobalPosition += new Vector3(0, up, 0);
        return true;
    }

    /// <summary>
    /// The writing desk's legs were authored short at both ends (they stop 11 cm under its top and 11 cm above its
    /// chair's feet): each is drawn out to reach from the floor to the top.
    /// </summary>
    static void LegsToFloor(LaneIndex lane, Node3D piece)
    {
        if (piece.GetNodeOrNull<MeshInstance3D>("desk_top") is not { } top) return;
        var under = LaneIndex.WorldBox(top).Position.Y;
        foreach (var child in piece.GetChildren())
        {
            if (child is not MeshInstance3D leg || !leg.Name.ToString().StartsWith("desk_leg")) continue;
            var box = LaneIndex.WorldBox(leg);
            if (FloorUnder(lane, box) is not { } floor || box.Size.Y < 0.05f) continue;
            var grow = (under - floor) / box.Size.Y;
            if (grow is < 1f or > 2f) continue;
            leg.GlobalTransform = new Transform3D(Basis.FromScale(new Vector3(1, grow, 1)), new Vector3(0, floor - box.Position.Y * grow, 0)) * leg.GlobalTransform;
        }
    }
}
