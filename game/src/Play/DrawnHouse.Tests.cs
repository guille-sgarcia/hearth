#if DEBUG || HOUSEHOLD_TESTS
// Run the editor build with --new --check-furniture.
// Compare independent shell drawings in the live scene tree, including physics.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.View;
using Hearth.Core.Sim;

namespace Hearth.Play;

public sealed partial class DrawnHouse
{
    static bool _checked;

    public void CheckFurniture()
    {
        if (_checked) return;
        _checked = true;
        var initial = _model!;
        if (HouseFetch.Judge(true, false, false, 1, 2, 1, 2) != FetchResult.Retry)
            throw new Exception("Aborted build open lost the completed fetch");
        if (HouseFetch.Judge(false, true, true, 1, 2, 2, 1) != FetchResult.Retry ||
            HouseFetch.Judge(false, true, false, 1, 2, 1, 3) != FetchResult.Retry ||
            HouseFetch.Judge(false, true, false, 2, 1, 2, 1) != FetchResult.Present ||
            HouseFetch.Judge(false, true, true, 2, 1, 2, 1) != FetchResult.Present ||
            HouseFetch.Judge(false, true, false, 2, 1, 1, 9) != FetchResult.Present)
            throw new Exception("Immediate presentation accepted a stale fetch or rejected its replacement");
        BuildMode.CheckPreview(initial);
        var bookcase = new Card { Kind = "prop", Catalog = "bookcase", Finish = "walnut" };
        PrepareShopPiece(bookcase, false);
        PrepareShopPiece(bookcase, true);
        if (!HomeCopies.Cached("bookcase", "walnut", true) || _shopStem != "bookcase" || _shopShape == null)
            throw new Exception("No matching preview copy or collision shape");
        Node? ancestor = _house;
        while (ancestor != null && ancestor is not Main) ancestor = ancestor.GetParent();
        var game = (Main)ancestor!;
        var lamps = game.Lamps.Count;
        var screens = game.Televisions.Count;
        var state = new LaneState();
        DrawnHouse Full(HouseholdModel model)
        {
            var view = new HouseholdView();
            _house.GetParent().AddChild(view);
            var shell = new DrawnHouse(_view, state, view) { OverLane = true };
            shell.Show(model);
            shell.Step(1);
            return shell;
        }
        // Near enough to see in, whoever the camera stood with: between near and far a house stays as it was, open or closed,
        // and the one drawn anew for the comparison has been neither.
        var stood = _view.Camera.GlobalPosition;
        var centre = Geom.LocalToCity(initial.CityAnchor, new Vec2(7, 12));
        _view.Camera.GlobalPosition = new Vector3((float)centre.X, 4, (float)centre.Z);
        var current = Full(initial);
        void Check(string action, HouseholdModel model)
        {
            if (!current.TryFurniture(model, false)) throw new Exception(action + " rebuilt the shell");
            current.Step(1);
            var reference = Full(model);
            void Registered(DrawnHouse drawing)
            {
                foreach (var lamp in BuildKit.Walk(drawing.House).OfType<LampView>())
                {
                    if (game.Lamps.Count(v => v == lamp) != 1) throw new Exception("Lamp registration");
                    state.LampSwitch = _ => false;
                    lamp.Update(state);
                    state.LampSwitch = _ => true;
                    lamp.Update(state);
                }
                foreach (var screen in BuildKit.Walk(drawing.House).OfType<TelevisionView>())
                {
                    if (game.Televisions.Count(v => v == screen) != 1) throw new Exception("TV registration");
                    var watching = new SimSnapshot();
                    watching.Agents.Add(new AgentSnapshot { Action = "use", ObjectId = $"raised-{model.ObjectPrefix}test-tv", Clip = "watch", Stage = "hold" });
                    screen.Update(watching, 22, .1);
                }
            }
            Registered(reference);
            Registered(current);
            var expected = reference.Description();
            var actual = current.Description();
            if (!actual.SequenceEqual(expected))
                throw new Exception(action + " mismatch: " + actual.Except(expected).FirstOrDefault() +
                    " expected " + expected.Except(actual).FirstOrDefault());
            reference.House.Free();
            if (game.Lamps.Count != lamps + BuildKit.Walk(current.House).OfType<LampView>().Count() ||
                game.Televisions.Count != screens + BuildKit.Walk(current.House).OfType<TelevisionView>().Count())
                throw new Exception(action + " left an old view registered");
            GD.Print("PASS furniture ", action);
        }
        var bed = new FurniturePiece { Id = "test-bed", Kind = "bed", Position = new(7, 12), Catalog = "bed" };
        var cot = bed with { Id = "test-cot", Kind = "prop", Catalog = "bedroom/cot", Position = new(10, 12) };
        var lamp = cot with { Id = "test-lamp", Catalog = "decor/floor-lamp", Story = 1 };
        var couple = initial with { Furniture = [.. initial.Furniture, bed] };
        Check("couple", couple);
        var child = couple with { Furniture = [.. couple.Furniture, cot, bed with { Id = "second", Position = new(8, 10) }] };
        // The sim owns both pieces before the draw. Saving in the gap must
        // capture them. Undo, another edit or a load supersedes that snapshot.
        var saved = Hearth.Core.Building.Model.CloneModel(child);
        if (!PlayHouse.CanPresent(false, 1, 2, 1, 2) || PlayHouse.CanPresent(true, 1, 2, 1, 2) ||
            PlayHouse.CanPresent(false, 1, 2, 2, 2) || PlayHouse.CanPresent(false, 1, 2, 1, 3))
            throw new Exception("Stale drawing accepted or valid drawing dropped");
        Check("undo before presentation", couple);
        Check("load before presentation", saved);
        Check("undo after load", couple);
        Check("child", child);
        var movedIn = child with { Furniture = [.. child.Furniture, bed with { Id = "third", Story = 1 }] };
        Check("move in", movedIn);
        var tv = lamp with { Id = "test-tv", Catalog = "living/television", Position = new(8, 11) };
        var tableLamp = lamp with { Id = "test-table-lamp", Catalog = "home/lamp-plain" };
        var shelf = lamp with { Id = "test-shelf", Catalog = bookcase.Catalog, Finish = bookcase.PlacementFinish };
        var bought = movedIn with { Furniture = [.. movedIn.Furniture, lamp, tv, tableLamp, shelf] };
        Check("buy upstairs", bought);
        if (!BuildKit.Walk(current.House.Pieces[tv.Id]).OfType<TelevisionView>().Any() ||
            !BuildKit.Walk(current.House.Pieces[lamp.Id]).OfType<LampView>().Any() ||
            !BuildKit.Walk(current.House.Pieces[tableLamp.Id]).OfType<LampView>().Any())
            throw new Exception("Missing lamp or TV attachment");
        var moved = bought with { Furniture = [.. movedIn.Furniture,
            lamp with { Story = 0, Finish = "oak", Rotation = 1 },
            tableLamp with { Story = 0, Finish = "oak" },
            tv with { Position = new(7, 11), Finish = "walnut" }] };
        Check("move and finish", moved);
        Check("sell", movedIn);
        Check("undo", moved);
        Check("load", Hearth.Core.Building.Model.CloneModel(moved));
        current.Present(false);
        Check("hidden edit", couple);
        current.Present(true);
        var at = Geom.LocalToCity(initial.CityAnchor, bed.Position);
        state.Player = new Vector3((float)at.X, 4, (float)at.Z);
        Check("other floor", bought);
        state.Player = null;
        Check("return", initial);
        var camera = _view.Camera.GlobalPosition;
        try
        {
            _view.Camera.GlobalPosition = new Vector3(10, 40, 8);
            current.Step(1);
            if (!current.Closed) throw new Exception("Expected closed roof");
            Check("closed roof", initial with { Furniture = [.. initial.Furniture, bed with { Position = new(8.5, 10.5) }] });
            if (current.House.Pieces[bed.Id].Visible) throw new Exception("Bed visible through closed roof");
        }
        finally { _view.Camera.GlobalPosition = camera; }

        var food = Hearth.Core.Building.Model.CloneModel(initial);
        foreach (var id in new[] { "pantry", "larder" })
        {
            food.Furniture.Add(new FurniturePiece { Id = "test-" + id, Kind = "food_storage",
                Catalog = id == "larder" ? id : null, Position = new(id == "larder" ? 7.5 : 9.5, 11) });
            food.Storage["test-" + id] = new FoodStorageState { Capacity = 12 };
        }
        Check("empty cupboards", food);
        var stocked = Hearth.Core.Building.Model.CloneModel(food);
        foreach (var id in new[] { "test-pantry", "test-larder" })
            stocked.Storage[id].Items.Add(new StoredFood { Id = id, Name = "bread", Portions = 2 });
        Check("stocked cupboards", stocked);
        Check("emptied cupboards", food);
        Check("restore", initial);
        if (current.TryFurniture(initial with { Openings = [] }, false) || current.TryFurniture(initial, true))
            throw new Exception("Structural edit skipped the redraw");
        current.House.Free();
        // One vase, well clear of any other prop. Exercise the real placement
        // validator before comparing a carried object with a fresh drawing.
        var empty = initial with { Furniture = [], Beds = new(), Storage = new() };
        current = Full(empty);
        var table = new FurniturePiece { Id = "table", Kind = "table", Position = new(8.5, 11), Footprint = new(1.1, .7) };
        var vase = new FurniturePiece { Id = "vase", Kind = "prop", Catalog = "home/vase-flowers",
            Position = new(8.7, 11), Footprint = new(.4, .4) };
        var floor = empty with { Furniture = [vase] };
        var supported = empty with { Furniture = [vase, table] };
        Check("floor vase", floor);
        Check("table under vase", supported);
        var carried = Revise.TryMoveFurniture(supported, table.Id, new(9.5, 11.5), Math.PI / 2);
        if (!carried.Ok || carried.Value.Furniture.First(p => p.Id == vase.Id).Position == vase.Position)
            throw new Exception("Table did not carry vase: " + string.Join(", ", carried.Issues.Select(i => i.Message)));
        Check("table carrying vase", carried.Value);
        Check("undo table move", supported);
        Check("sell table", floor);
        current.House.Free();
        _view.Camera.GlobalPosition = stood;
        GD.Print("PASS furniture suite");
    }

    /// <summary>What the house hangs over its rooms: its roofs and its upper floors, by the story they belong to.</summary>
    internal IEnumerable<(Node3D Node, string Kind, double Story)> Overhead() =>
        _pieces.Where(p => p.Kind is "roof" or "floor" or "ceiling").Select(p => (p.Node, p.Kind, p.Story));

    string[] Description()
    {
        var rows = _pieces.Select(p => $"{p.Node.Name} {p.Kind} {p.Story} {p.WallId} {p.Indoors} {p.Partition} {p.Mount} {p.Node.Visible} {p.Node.ProcessMode}").ToList();
        foreach (var view in BuildKit.Walk(House).OfType<Node3D>().Where(n => n is LampView or TelevisionView))
            rows.Add($"{view.Name} {view.GetParent().Name} {view.Transform} {view.Visible}");
        foreach (var (id, node) in House.Pieces)
        {
            var use = node.HasMeta("hearth_use") ? node.GetMeta("hearth_use").AsString() : "<missing>";
            rows.Add($"{id} {use} {node.Transform} {House.Rest[id]}");
            foreach (var food in BuildKit.Walk(node).OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("Food_")))
                rows.Add($"{id} {food.Name} {food.Visible}");
            foreach (var mesh in BuildKit.Meshes(node))
                for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); ++i)
                {
                    var material = mesh.GetActiveMaterial(i);
                    rows.Add($"{id} {mesh.Transform} {mesh.Visible} {material?.ResourceName} {(material as BaseMaterial3D)?.AlbedoColor}");
                }
            foreach (var shape in BuildKit.Walk(node).OfType<CollisionShape3D>())
                if (shape.Shape is ConcavePolygonShape3D faces)
                    rows.Add($"{id} {shape.Transform} {((StaticBody3D)shape.GetParent()).CollisionLayer} {GD.Hash(faces.Data)}");
        }
        return rows.OrderBy(x => x, StringComparer.Ordinal).ToArray();
    }
}
#endif
