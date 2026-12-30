using System;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Play;
using Hearth.View;

namespace Hearth;

// Copy this scene and script to the game root before building the test project.
// Run Godot --headless --path game res://HomeCheck.tscn after importing the art.
public partial class HomeCheck : Node
{
    int _failures;

    public override void _Ready()
    {
        var w = Worlds.CreateFurnishedLane(11);
        Check("Tabletop heights", () => Table(w.Buildings["willow-house"]));
        Check("Book spines", () => Books(w.Buildings["orchard-house"]));
        Check("Lamp socket", () => Lamp(w.Buildings["ash-house"]));
        Check("One bedside light", () => LightCount(w.Buildings["ash-house"]));
        Check("Dedicated far front", DistanceFront);
        Check("Garden wall", () => Garden(w.Buildings["moss-house"]));
        GD.Print($"Home checks completed with {_failures} failures");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    void Check(string name, System.Action test)
    {
        try { test(); GD.Print($"PASS {name}"); }
        catch (Exception e) { _failures++; GD.Print($"FAIL {name} {e}"); }
    }

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    HouseholdView Draw(HouseholdModel home)
    {
        var view = new HouseholdView();
        AddChild(view);
        view.Sync(home);
        return view;
    }

    void Table(HouseholdModel home)
    {
        var view = Draw(home);
        var cabinet = home.Furniture.Single(p => p.Catalog == "dining/sideboard");
        var vase = home.Furniture.Single(p => p.Catalog == "decor/vase");
        var other = home.Furniture.Single(p => p.Catalog == "dining/small-table");
        var untouched = view.Pieces[other.Id];
        var start = view.Rest[vase.Id];
        var moved = Revise.TryMoveFurniture(home, cabinet.Id, cabinet.Position with { Z = cabinet.Position.Z + 1 });
        Require(moved.Ok, "Sideboard move refused");
        view.RefreshPiece(moved.Value, cabinet.Id);
        Require(Mathf.IsEqualApprox(start - view.Rest[vase.Id], .9f), "Vase did not drop to the floor");
        Require(Mathf.IsEqualApprox(view.Pieces[vase.Id].Position.Y, view.Rest[vase.Id]), "Wrong resting height");
        view.RefreshPiece(home, cabinet.Id);
        Require(Mathf.IsEqualApprox(start, view.Rest[vase.Id]), "Vase remained inside the sideboard");
        Require(view.Pieces[other.Id] == untouched, "Unrelated table was rebuilt");
    }

    void Books(HouseholdModel home)
    {
        var view = Draw(home);
        var shelves = home.Furniture.Where(p => p.Catalog == "study/bookshelf").ToList();
        Require(shelves.Count == 2, "Missing Orchard bookcases");
        foreach (var shelf in shelves)
        {
            var meshes = BuildKit.Meshes(view.Pieces[shelf.Id]).ToList();
            Require(meshes.Any(m => m.VisibilityRangeEnd == 0 && Enumerable.Range(0, m.Mesh.GetSurfaceCount())
                .Any(i => m.GetActiveMaterial(i) is BaseMaterial3D { AlbedoTexture: not null })), "No textured spines at distance");
        }
    }

    void Lamp(HouseholdModel home)
    {
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        AddChild(city);
        LaneFurniture.Sort(city);
        var lane = LaneIndex.Build(city);
        LaneFurniture.Rest(lane);
        var lights = new LaneLights(lane, city);
        var socket = lane.Sockets.Single(s => s.Lamp == "bed").Socket;
        var light = socket.GetChildren().OfType<OmniLight3D>().Single();
        var state = new LaneState();
        lights.Update(state, 1, "ash-house");
        var at = socket.GlobalPosition;
        var def = Builtins.ById("ash-lamp")!;
        void Verify(HouseholdModel model)
        {
            BuiltinDrawing.Apply(lane, model);
            var lamp = model.Furniture.Single(p => p.Builtin == def.Id);
            var (turn, x, z) = Builtins.Pose(model, lamp);
            var (sx, sz) = Builtins.Carry(def, turn, x, z, at.X, at.Z);
            Require(light.GlobalPosition.IsEqualApprox(new Vector3((float)sx, at.Y, (float)sz)), "Socket stayed behind");
        }
        Verify(home);
        var item = home.Furniture.Single(p => p.Builtin == def.Id);
        var moved = Revise.TryMoveFurniture(home, item.Id, new Vec2(10, 8.5), Math.PI / 2);
        Require(moved.Ok, "Lamp move refused");
        Verify(moved.Value);
        state.LampSwitch = id => id != "ash-lamp";
        lights.Update(state, 1, "ash-house");
        Require(!light.IsVisibleInTree(), "Moved lamp ignored the switch");
        state.LampSwitch = _ => true;
        lights.Update(state, 1, "ash-house");
        Require(light.IsVisibleInTree(), "Moved lamp stayed off");
        Verify(home);
        BuiltinDrawing.Apply(lane, Hearth.Core.Building.Validate.TryRemoveFurniture(home, item.Id).Value);
        Require(!light.IsVisibleInTree(), "Sold lamp still shines");
        BuiltinDrawing.Apply(lane, null);
        Require(light.GlobalPosition.IsEqualApprox(at) && light.IsVisibleInTree(), "Old game did not restore socket");
    }

    void DistanceFront()
    {
        var root = new Node3D();
        AddChild(root);
        foreach (var name in new[] { "Handle", "Cabinet", "Far" })
            root.AddChild(new MeshInstance3D
            {
                Name = name, Mesh = new BoxMesh { Material = new StandardMaterial3D() },
                VisibilityRangeBegin = name == "Far" ? 12 : 0
            });
        HomeCopies.AddIfComplex(root, "fridge", null);
        HomeCopies.Add(root, "fridge", null);
        Require(root.GetChildCount() == 3 && root.GetChild<MeshInstance3D>(0).VisibilityRangeEnd == 0,
            "Generic distance copy replaced the dedicated front");
    }

    void LightCount(HouseholdModel home)
    {
        var house = new HouseholdView();
        AddChild(house);
        var state = new LaneState();
        var view = new LaneView(state, house, null!, null!);
        var play = new DrawnHouse(view, state, house) { OverLane = true };
        play.Show(home);
        int loose = home.Furniture.Count(p => p.Catalog == "decor/floor-lamp" && p.Builtin == null);
        Require(house.GetChildren().OfType<OmniLight3D>().Count() == loose, "Extra bulb for the baked bedside lamp");
        view.Free();
    }

    void Garden(HouseholdModel home)
    {
        var wall = home.Walls.First(w => BuildLife.InteriorPartition(w.Id));
        var outside = Model.CloneModel(home);
        int i = home.Walls.IndexOf(wall);
        outside.Walls[i] = wall with { A = new Vec2(-35, -20), B = new Vec2(-35, -17) };
        var house = new HouseholdView { Draws = id => id == wall.Id };
        AddChild(house);
        var camera = new OrbitCamera { Position = new Vector3(20, 14, 20) };
        AddChild(camera);
        var state = new LaneState();
        var view = new LaneView(state, house, null!, camera);
        var play = new DrawnHouse(view, state, house) { OverLane = true };
        foreach (var model in new[] { home, outside })
        {
            play.Show(model);
            play.Step(.1f);
            var node = house.GetChildren().OfType<Node3D>().Single(n => n.HasMeta("hearth_wall_id") && n.GetMeta("hearth_wall_id").AsString() == wall.Id);
            Require(play.Closed && node.Visible == (model == outside), "Closed roof hid the wrong wall");
        }
        view.Free();
    }
}
