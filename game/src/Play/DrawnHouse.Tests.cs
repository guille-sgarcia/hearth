#if HOUSEHOLD_TESTS
// Build with -p:DefineConstants=HOUSEHOLD_TESTS and enter a furnished game.
// Compare independent shell drawings in the live scene tree, including physics.
using System;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.View;

namespace Hearth.Play;

public sealed partial class DrawnHouse
{
    static bool _checked;

    public void CheckFurniture()
    {
        if (_checked) return;
        _checked = true;
        var initial = _model!;
        BuildMode.CheckPreview(initial);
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
        var current = Full(initial);
        void Check(string action, HouseholdModel model)
        {
            if (!current.TryFurniture(model, false)) throw new Exception(action + " rebuilt the shell");
            current.Step(1);
            var reference = Full(model);
            var expected = reference.Description();
            var actual = current.Description();
            if (!actual.SequenceEqual(expected))
                throw new Exception(action + " mismatch: " + actual.Except(expected).FirstOrDefault() +
                    " expected " + expected.Except(actual).FirstOrDefault());
            reference.House.Free();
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
        var bought = movedIn with { Furniture = [.. movedIn.Furniture, lamp] };
        Check("buy upstairs", bought);
        var moved = bought with { Furniture = [.. movedIn.Furniture, lamp with { Story = 0, Finish = "oak", Rotation = 1 }] };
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
        if (current.TryFurniture(initial with { Openings = [] }, false) || current.TryFurniture(initial, true))
            throw new Exception("Structural edit skipped the redraw");
        current.House.Free();
        GD.Print("PASS furniture suite");
    }

    string[] Description()
    {
        var rows = _pieces.Select(p => $"{p.Node.Name} {p.Kind} {p.Story} {p.WallId} {p.Indoors} {p.Partition} {p.Mount} {p.Node.Visible} {p.Node.ProcessMode}").ToList();
        rows.AddRange(_lamps.Select(l => $"lamp {l.Id} {l.Story} {l.Light.Position} {l.Light.Visible}"));
        foreach (var (id, node) in House.Pieces)
        {
            rows.Add($"{id} {node.Transform} {House.Rest[id]}");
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
