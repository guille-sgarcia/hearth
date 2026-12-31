using System;
using System.Collections.Generic;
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
        Check("Front door numbers", NumberBoards);
        Check("Every support surface", () => Supports(w));
        Check("Tabletop heights", () => Table(w.Buildings["willow-house"]));
        Check("Book spines", () => Books(w.Buildings["orchard-house"]));
        Check("Lamp socket", () => Lamp(w.Buildings["ash-house"]));
        Check("One bedside light", () => LightCount(w.Buildings["ash-house"]));
        Check("Dedicated far front", DistanceFront);
        Check("Tall storage at windows", () => TallAtWindows(w));
        Check("Garden wall", () => Garden(w.Buildings["moss-house"]));
        Check("EditedFront", () => EditedFront(Worlds.CreateFurnishedLane(11)));
        Check("NarrowSurfaces", () => NarrowSurfaces(Worlds.CreateFurnishedLane(11)));
        Check("RefusedTurn", () => RefusedTurn(Worlds.CreateFurnishedLane(11)));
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

    static void CheckFrontMount(LaneStructure house, MeshInstance3D wall, MeshInstance3D item)
    {
        var face = LaneIndex.WorldBox(wall);
        var box = LaneIndex.WorldBox(item);
        var south = face.GetCenter().Z < house.Plan.GetCenter().Y;
        var gap = south ? face.Position.Z - box.End.Z : box.Position.Z - face.End.Z;
        Require(Math.Abs(gap) < .001f, $"{house.Id} {item.Name} is {gap} m off the wall");
        // Each front section starts at the door frame and contains two windows.
        // Stay entirely in the strip between that frame and the nearest trim.
        var trimName = wall.Name.ToString().Replace("_solid", "_trim");
        var trim = LaneIndex.WorldBox(house.Walls.Single(w => w.Name.ToString() == trimName));
        var right = face.GetCenter().X > house.Plan.GetCenter().X;
        var leftEdge = right ? face.Position.X : trim.End.X;
        var rightEdge = right ? trim.Position.X : face.End.X;
        Require(box.Position.X > leftEdge && box.End.X < rightEdge,
            $"{house.Id} {item.Name} overlaps the doorway or a window");
    }

    void NumberBoards()
    {
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        AddChild(city);
        var lane = LaneIndex.Build(city);
        HouseNumbers.Mount(lane, city);
        var lights = new LaneLights(lane, city);
        lights.Update(new LaneState(), 1, null);
        var cut = new WallCutaway(lane);
        foreach (var id in HouseNumbers.Numbers.Keys)
        {
            var board = (MeshInstance3D)city.FindChild($"HouseNumber_{id}", true, false);
            var center = lane.Structures[id].Plan.GetCenter();
            var feet = new Vector3(center.X, .34f, center.Y);
            var eye = feet + new Vector3(0, 3, 3);
            Require(board.GetParent().Name.ToString().EndsWith("_solid"), id + " has no backing wall");
            CheckFrontMount(lane.Structures[id], (MeshInstance3D)board.GetParent(), board);
            var lamps = lane.Structures[id].Walls.SelectMany(w => w.GetChildren())
                .OfType<MeshInstance3D>().Where(m => m.HasNode("Sconce")).OrderBy(m => m.GlobalPosition.X).ToArray();
            Require(lamps.Length == 2 && lamps[0].GlobalPosition.X < center.X && lamps[1].GlobalPosition.X > center.X,
                id + " needs one porch lamp on each side");
            foreach (var lamp in lamps)
            {
                CheckFrontMount(lane.Structures[id], (MeshInstance3D)lamp.GetParent(), lamp);
                Require(Math.Abs(lamp.GlobalPosition.Y - 1.9f) < .001f &&
                    LaneIndex.WorldBox(lamp).Position.Y > LaneIndex.WorldBox(board).End.Y, id + " lamp height");
                var fixture = lamp.GetNode<Node3D>("Sconce");
                var glass = fixture.GetChildren().OfType<MeshInstance3D>().Single();
                var light = fixture.GetChildren().OfType<OmniLight3D>().Single();
                var outward = lamp.GlobalPosition.Z < center.Y ? -1 : 1;
                Require(glass.GlobalPosition.IsEqualApprox(lamp.GlobalPosition + new Vector3(0, -.01f, outward * .05f)) &&
                    light.GlobalPosition.IsEqualApprox(lamp.GlobalPosition + new Vector3(0, .02f, outward * .2f)) &&
                    light.IsVisibleInTree(), id + " detached porch glow");
            }
            cut.Update(feet, eye, WallMode.Down, 10);
            Require(!board.IsVisibleInTree(), id + " board floated over the cut wall");
            Require(lamps.All(m => !m.IsVisibleInTree()), id + " lamp floated over the cut wall");
            cut.Update(null, eye, WallMode.Up, 10);
            Require(board.IsVisibleInTree() && lamps.All(m => m.IsVisibleInTree()), id + " lost a front fitting");
        }
        city.Free();
    }

    void EditedFront(World world)
    {
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        AddChild(city);
        var camera = new OrbitCamera();
        AddChild(camera);
        var lane = new LaneView(new LaneState(), city, null!, camera);
        AddChild(lane);
        lane.SetProcess(false);
        var build = new BuildMode();
        AddChild(build);
        foreach (var id in HouseNumbers.Numbers.Keys)
        {
            var model = world.Buildings[id];
            var original = (MeshInstance3D)city.FindChild($"HouseNumber_{id}", true, false);
            var point = original.GlobalPosition;
            var wall = model.Walls.Single(w => (w.Story ?? 0) == 0 && w.Exterior != null &&
                w.A.Z == w.B.Z && Math.Abs(w.A.Z - point.Z) < .2 && w.A.X < point.X && point.X < w.B.X);
            var painted = Validate.TrySetExterior(model, wall.Id, "brick").Value;
            var house = lane.Lane.Structures[id];
            var door = house.Doors.Single();
            var siding = original.GetParent<MeshInstance3D>();
            var adjacent = house.Walls.First(m => m.Name.ToString().EndsWith("_solid") && m != siding);
            void Verify(HouseholdModel home, bool board, int lamps, bool paint = false, bool changedDoor = false)
            {
                build.Enter(world, camera, lane, home);
                build.SetWalls("up");
                build._Process(1.0 / 60);
                var parts = build.Household;
                var label = parts.FindChild($"HouseNumber_{id}", true, false) as MeshInstance3D;
                var copied = label?.IsVisibleInTree() == true;
                Require((original.IsVisibleInTree() ? 1 : 0) + (copied ? 1 : 0) == (board ? 1 : 0),
                    $"{id} expected board={board} after editing");
                Require(door.IsVisibleInTree() != changedDoor && house.Runs[$"entry-{id}"].All(n => n.IsVisibleInTree() != changedDoor),
                    id + " wrong entry assembly");
                Require((parts.FindChild($"Door_front-{id}", true, false) != null) == changedDoor, id + " wrong kit door");
                Require(!home.Walls.Any(w => w.Height < 1 && parts.GetNodeOrNull($"Wall_{w.Id}") != null), id + " drew a wall in a hedge");
                if (paint)
                {
                    Require(original.IsVisibleInTree() && adjacent.IsVisibleInTree() && parts.Replaced.Count == 0, id + " lost original shell");
                    Require(siding.GetChildren().OfType<MeshInstance3D>().Count(m => m.Visible && m.Name.ToString().Contains("OutsidePaint")) == 1,
                        id + " missing brick overlay");
                }
                var bulbs = parts.FindChildren("PorchLight", "OmniLight3D", true, false).OfType<OmniLight3D>()
                    .Concat(house.FrontFittings.Select(f => f.Mesh.GetNodeOrNull<OmniLight3D>("Sconce/PorchLight")).OfType<OmniLight3D>()).ToArray();
                lane.Lights.Update(lane.State, 1, null);
                Require(bulbs.Count(b => b.IsVisibleInTree()) == lamps, id + " missing porch light");
                lane.Lights.Update(lane.State, 0, null);
                Require(!bulbs.Any(b => b.IsVisibleInTree()), id + " porch lit at noon");
                if (copied)
                {
                    Require(label!.GlobalPosition.DistanceTo(point) < .04f, id + " board moved");
                    var support = label.GetParent().GetParent<Node3D>();
                    HouseholdView.CutHeads(support, true);
                    Require(!label.IsVisibleInTree(), id + " board visible on cut wall");
                }
                build.Exit(false);
                Require(original.IsVisibleInTree(), id + " original lost on cancel");
            }
            Verify(painted, true, 2, paint: true);
            var front = Model.CloneModel(model);
            front.Openings.Single(o => o.Id == $"front-{id}").Style = "plank";
            Verify(front, true, 2, changedDoor: true);
            var one = Model.CloneModel(model);
            var pane = one.Openings.First(o => o.WallId == wall.Id);
            pane.Style = "tower";
            Verify(one, true, 2);
            var played = new HouseholdView();
            AddChild(played);
            var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(one));
            var drawn = new DrawnHouse(lane, lane.State, played);
            var keep = played.UseOriginal(lane, loaded, BuildLife.AshBathOn(world), (_, _) => { });
            drawn.OverLane = keep.Roof;
            drawn.Show(loaded);
            Require(keep is (true, true) && played.Replaced.Contains(siding) && !played.Replaced.Contains(adjacent),
                id + " retired an unedited run in play");
            var rebuilt = played.GetNode<Node3D>($"Wall_{wall.Id}");
            var glass = rebuilt.FindChildren("*_glass", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Single();
            var vertices = glass.Mesh.GetFaces().Select(p => (glass.GlobalTransform * p).X).ToList();
            var other = one.Openings.Single(o => o.WallId == wall.Id && o.Id != pane.Id);
            Require(Math.Abs((vertices.Min() + vertices.Max()) / 2 - (wall.A.X + other.Along + other.Width / 2)) < .01, id + " lost the neighbouring pane");
            Require(played.GetNodeOrNull($"Window_{pane.Id}") != null && played.GetNodeOrNull($"Window_{other.Id}") == null,
                id + " wrong window redrawn");
            var fitted = played.GetNode<Node3D>($"Window_{pane.Id}");
            var casing = fitted.GetNode<MeshInstance3D>("LaneCasing");
            var laneTrim = house.Runs[wall.Id].Single(n => n.Name.ToString().EndsWith("_trim"));
            Require(casing.GetActiveMaterial(0) == laneTrim.GetActiveMaterial(0), id + " different casing paint");
            Require(BuildKit.Meshes(fitted).Single(n => n.Name.ToString().Contains("glass")).GetActiveMaterial(0) ==
                lane.Materials.Glass.Pane, id + " pane does not follow the lane lighting");
            played.Free();
            var changed = Model.CloneModel(model);
            changed.Openings.Remove(changed.Openings.First(o => o.Kind == "window" && o.WallId != wall.Id));
            Verify(changed, true, 2);
            var nearest = changed.Openings.Where(o => o.WallId == wall.Id)
                .MinBy(o => Math.Abs(wall.A.X + o.Along + o.Width / 2 - point.X))!;
            nearest.Along = point.X > wall.A.X + 1 ? wall.B.X - wall.A.X - nearest.Width - .1 : .1;
            Verify(changed, false, 1);
            changed.Openings.RemoveAll(o => o.WallId == wall.Id);
            changed.Walls.RemoveAll(w => w.Id == wall.Id);
            Verify(changed, false, 1);
        }
        build.QueueFree();
        lane.Free();
        city.Free();
        camera.Free();
    }

    static void Click(BuildMode build, Vec2 point)
    {
        var target = new Vector3((float)point.X, 0, (float)point.Z);
        build.Camera.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
        build.Camera.LookAtFromPosition(target + Vector3.Up * 10, target, Vector3.Forward);
        build.Camera.ForceUpdateTransform();
        build.Camera.ResetPhysicsInterpolation();
        var at = build.ScreenOf(point);
        foreach (var down in new[] { true, false })
            build._UnhandledInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down });
    }

    void NarrowSurfaces(World world)
    {
        var camera = new Camera3D();
        AddChild(camera);
        var build = new BuildMode();
        AddChild(build);
        var missed = new List<string>();
        foreach (var (name, id) in new[] { ("ash", "home-46-nightstand"), ("birch", "home-22-side-table"),
                     ("maple", "home-21-nightstand"), ("moss", "home-23-side-table") })
        {
            var home = world.Buildings[name + "-house"];
            var table = home.Furniture.Single(p => p.Id == id);
            var item = Catalog.CarriedBy(home, table).Single();
            build.Enter(world, camera, opened: home);
            build.SetLevel((int)(table.Story ?? 0));
            Click(build, item.Position);
            if (build.SelectedPiece?.Id != item.Id) missed.Add(item.Id);
            var edge = new Vec2(table.Position.X + .22, table.Position.Z);
            Require(Edit.FurnitureAt(home, edge, build.Level)?.Id == id, id + " test point misses the table");
            Click(build, edge);
            if (build.SelectedPiece?.Id != id) missed.Add(id);
            build.Exit(false);
        }
        build.QueueFree();
        camera.Free();
        Require(missed.Count == 0, "Could not select " + string.Join(", ", missed));
    }

    void RefusedTurn(World world)
    {
        var home = world.Buildings["ash-house"];
        var desk = home.Furniture.Single(p => p.Catalog == "study/writing-desk");
        Require(!Revise.TryTurnFurniture(home, desk.Id, desk.Rotation + Math.PI / 2).Ok, "Need a blocked desk");
        var camera = new Camera3D();
        AddChild(camera);
        var build = new BuildMode();
        AddChild(build);
        build.Enter(world, camera, opened: home);
        build.SetLevel(1);
        var point = (from x in Enumerable.Range(-4, 9) from z in Enumerable.Range(-4, 9)
                     let p = Edit.Snap(new Vec2(desk.Position.X + x * .25, desk.Position.Z + z * .25))
                     where Edit.FurnitureAt(home, p, 1)?.Id == desk.Id select p).First();
        Click(build, point);
        Require(build.SelectedPiece?.Id == desk.Id, "Desk not selected");
        build.Key(new InputEventKey { Keycode = Key.R, Pressed = true });
        Require(!build.CanUndo && build.SelectedPiece?.Rotation == desk.Rotation, "Refused turn changed the desk");
        foreach (var piece in Catalog.CarriedBy(home, desk).Prepend(desk))
            Require(Math.Abs(build.Household.Pieces[piece.Id].Position.Y - build.Household.Rest[piece.Id]) < .001,
                piece.Id + " bounced on a refused turn");
        build.Exit(false);
        build.QueueFree();
        camera.Free();
    }

    void TallAtWindows(World world)
    {
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        AddChild(city);
        LaneFurniture.Sort(city);
        var lane = LaneIndex.Build(city);
        LaneFurniture.Rest(lane);
        FurnishProps.Place(lane, city, world.Objects.Select(o => o.Id).ToList());
        var blocked = new List<string>();
        int wardrobes = 0;
        static bool Storage(FurniturePiece piece) => piece.Kind == "cupboard" ||
            BuildLife.FixtureOfPiece(piece) == "bookcase" ||
            piece.Catalog?.Split('/').Last() is "wardrobe" or "hutch" or "linen-column" or "dresser";
        foreach (var home in world.Buildings.Values)
        {
            var view = Draw(home);
            BuiltinDrawing.Apply(lane, home);
            foreach (var piece in home.Furniture.Where(p => (p.Story ?? 0) == 0 && Storage(p)))
            {
                var node = view.Pieces.GetValueOrDefault(piece.Id);
                if (node == null && piece.Builtin != null) node = lane.Pieces.GetValueOrDefault(piece.Builtin);
                if (node == null) continue;
                var box = node.GlobalTransform * HouseholdView.LocalBox(node);
                if (box.Size.Y < 1.2) continue;
                if (piece.Catalog == "bedroom/wardrobe") wardrobes++;
                foreach (var pane in home.Openings.Where(o => o.Kind == "window"))
                {
                    var wall = home.Walls.Single(w => w.Id == pane.WallId);
                    var horizontal = wall.A.Z == wall.B.Z;
                    var near = horizontal ? Math.Abs(box.GetCenter().Z - wall.A.Z) - box.Size.Z / 2
                        : Math.Abs(box.GetCenter().X - wall.A.X) - box.Size.X / 2;
                    if (near > .70) continue;
                    var from = horizontal ? box.Position.X - wall.A.X : box.Position.Z - wall.A.Z;
                    var to = from + (horizontal ? box.Size.X : box.Size.Z);
                    var overlap = Math.Min(to, pane.Along + pane.Width) - Math.Max(from, pane.Along);
                    // Glass is recessed about 7 cm inside each jamb.
                    if (overlap > .07) blocked.Add($"{home.ResidencePlaceId} {piece.Id} {pane.Id} overlap {overlap:F2} at {near:F2}");
                }
            }
            view.Free();
        }
        city.Free();
        Require(wardrobes == 3, $"Expected three ground-floor wardrobes, found {wardrobes}");
        Require(blocked.Count == 0, string.Join(" | ", blocked));
    }

    void Supports(World world)
    {
        var city = GD.Load<PackedScene>("res://models/cinder-lane.glb").Instantiate<Node3D>();
        AddChild(city);
        LaneFurniture.Sort(city);
        var lane = LaneIndex.Build(city);
        LaneFurniture.Rest(lane);
        FurnishProps.Place(lane, city, world.Objects.Select(o => o.Id).ToList());
        var errors = new System.Collections.Generic.HashSet<string>();
        int checkedItems = 0;
        foreach (var home in world.Buildings.Values)
        {
            var view = Draw(home);
            void Verify(HouseholdModel model)
            {
                BuiltinDrawing.Apply(lane, model);
                foreach (var surface in model.Furniture.Where(p => Catalog.TopOf(p) > 0))
                {
                    var node = view.Pieces.GetValueOrDefault(surface.Id) ?? lane.Pieces[surface.Builtin!];
                    var floor = HouseholdView.FloorAt(model, (int)(surface.Story ?? 0), surface.Position);
                    var expected = floor + Catalog.TopOf(surface);
                    // Test a broad horizontal plane at the simulated height. A single high
                    // triangle on a rail, book or raised splashback is not a work surface.
                    double area = 0;
                    foreach (var mesh in BuildKit.Meshes(node))
                    {
                        var faces = mesh.Mesh.GetFaces();
                        var t = mesh.GlobalTransform;
                        for (int i = 0; i < faces.Length; i += 3)
                        {
                            var a = t * faces[i];
                            var b = t * faces[i + 1];
                            var c = t * faces[i + 2];
                            if (Math.Abs(a.Y - expected) > .01 || Math.Abs(b.Y - expected) > .01 || Math.Abs(c.Y - expected) > .01) continue;
                            area += Math.Abs((b - a).Cross(c - a).Y) / 2;
                        }
                    }
                    if (area < .07) errors.Add($"{surface.Id} lacks a top at {expected:F4} m, area {area:F3}");
                }
                foreach (var item in model.Furniture.Where(p => Catalog.MountOf(p) == "top"))
                {
                    checkedItems++;
                    var node = view.Pieces[item.Id];
                    var story = (int)(item.Story ?? 0);
                    double top = Catalog.TopUnder(model, item.Position, story);
                    var actual = node.GlobalPosition.Y + HouseholdView.LocalBox(node).Position.Y;
                    var expected = HouseholdView.FloorAt(model, story, item.Position) + top;
                    if (top == 0 || Math.Abs(expected - actual) > .01)
                        errors.Add($"{model.ResidencePlaceId} {item.Id} support {top:F4}, expected {expected:F4}, drawn {actual:F4}");
                }
            }
            Verify(home);
            foreach (var item in home.Furniture.Where(p => Catalog.MountOf(p) == "top"))
            {
                var result = Revise.TryMoveFurniture(home, item.Id, item.Position with { X = item.Position.X + .01 });
                Require(result.Ok, $"Could not slide {item.Id}");
                view.RefreshPiece(result.Value, item.Id);
                Verify(result.Value);
                view.RefreshPiece(home, item.Id);
            }
            var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(home));
            view.Sync(loaded);
            Verify(loaded);
            view.Free();
        }
        GD.Print($"Checked {checkedItems} tabletop placements");
        Require(checkedItems > 0 && errors.Count == 0, string.Join(" | ", errors));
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
        Require(Mathf.IsEqualApprox(start, view.Rest[vase.Id]) &&
            Mathf.IsEqualApprox(view.Pieces[vase.Id].Position.Z, (float)vase.Position.Z + 1), "Vase did not follow its sideboard");
        var deleted = Validate.TryRemoveFurniture(moved.Value, cabinet.Id);
        view.RefreshPiece(deleted.Value, cabinet.Id);
        Require(Mathf.IsEqualApprox(start - view.Rest[vase.Id], .832f), "Vase did not drop to the floor");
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
