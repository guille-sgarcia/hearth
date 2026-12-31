using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Hearth.Core.Building;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.MotionTool;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class LaneOpeningTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static string Source(string file, [CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, file));

    [Fact]
    public void GablesBelongToTheRoofSoTheyLeaveWithTheCeiling()
    {
        using var file = new BinaryReader(File.OpenRead(Source("../../../public/models/cinder-lane.glb")));
        file.BaseStream.Position = 12; // First GLB chunk follows the header.
        var length = file.ReadInt32();
        Assert.Equal(0x4E4F534A, file.ReadInt32()); // JSON
        using var document = JsonDocument.Parse(file.ReadBytes(length));
        var gables = document.RootElement.GetProperty("nodes").EnumerateArray()
            .Where(node => node.TryGetProperty("name", out var name) && name.GetString()!.Contains("_gable_"))
            .ToArray();
        Assert.NotEmpty(gables);
        Assert.All(gables, node => Assert.True(
            node.GetProperty("extras").GetProperty("hearth_kind").GetString() == "roof",
            node.GetProperty("name").GetString()));
    }

    [Theory]
    [InlineData("birch-house")]
    [InlineData("cedar-house")]
    public void NewStoreyRestsOnTheMeasuredExteriorAndMeetsItsRoof(string lot)
    {
        var home = Worlds.CreateFurnishedLane(11).Buildings[lot];
        var furnishedTop = Stories.GroundWallTop(home);
        home.Furniture.Clear();
        home.Walls.RemoveAll(w => w.Exterior == null || BuildLife.InteriorPartition(w.Id));
        home.Openings.RemoveAll(o => home.Walls.All(w => w.Id != o.WallId));
        var rise = Stories.FlightRise(0, 1, Stories.GroundWallTop(home));
        var stair = new StairRun
        {
            Id = "up", Position = Geom.Centroid(Rooms.DeriveRooms(home, 0).Single().Polygon),
            Story = 0, Direction = "up", Form = "straight", Width = 1, Run = 3.2,
            Rise = rise, Steps = Stories.FlightSteps(rise),
        };
        var added = Validate.TryAddStair(home, stair);
        Assert.True(added.Ok, string.Join(", ", added.Issues.Select(i => i.Message)));
        var raised = Stories.RaiseForStair(added.Value);
        var slab = Stories.StorySurfaceY(raised, 1);
        var eaves = raised.Roofs.Where(r => r.Story == 1).Min(r => r.Eave);
        Assert.Equal(3.05, slab, 4);
        Assert.Equal(5.92, eaves, 4);
        Assert.Equal(2.87, furnishedTop, 4);
        Assert.Equal(slab - Stories.FINISHED_FLOOR, stair.Rise, 4);
    }

    [Fact]
    public void EachHouseKeepsItsActualWindowsDoorAndWallHeights()
    {
        var meshes = Glb.Meshes(Source("../../../public/models/cinder-lane.glb"), name =>
            name.Contains("-house_wall_") || name.EndsWith("_door_head") || name.EndsWith("_frame_head"));
        var world = Worlds.CreateFurnishedLane(77);
        var houses = world.Buildings.Values.Where(m => Hearth.Core.Sim.Layout.StructureById(m.ResidencePlaceId)?.Kind == "house").ToList();
        Assert.Equal(7, houses.Count);
        foreach (var model in houses)
        {
            var lot = model.ResidencePlaceId;
            var sections = meshes.Keys.Where(n => n.StartsWith(lot + "_wall_") && n.EndsWith("_inside")).ToList();
            Assert.Equal(5, sections.Count);
            Assert.Equal(16, model.Openings.Count(o => o.Kind == "window"));
            foreach (var name in sections)
            {
                var section = name[..^"_inside".Length];
                var wall = model.Walls.Single(w => w.Id == $"kept-{lot}-{section.Split('_')[^1]}");
                var horizontal = wall.A.Z == wall.B.Z;
                double Along(Godot.Vector3 v) => Math.Round(horizontal ? v.X : v.Z, 4);
                var start = horizontal ? wall.A.X : wall.A.Z;
                var ends = meshes[name].Select(Along).Distinct().Order().ToArray();
                var glass = meshes[section + "_glass"].Select(Along).Distinct().Order().ToArray();
                var heights = meshes[name].Select(v => Math.Round(v.Y, 4)).Distinct().Order().ToArray();
                var panes = model.Openings.Where(o => o.WallId == wall.Id).OrderBy(o => o.Along).ToArray();
                Assert.Equal(panes.Length * 2 + 2, ends.Length);
                Assert.Equal(panes.Length * 2, glass.Length);
                Assert.Equal(wall.Height, meshes[section + "_solid"].Max(v => v.Y), 4);
                Assert.Equal(horizontal ? wall.A.Z : wall.A.X, meshes[section + "_glass"].Average(v => horizontal ? v.Z : v.X), 4);
                for (var i = 0; i < panes.Length; i++)
                {
                    var pane = panes[i];
                    Assert.Equal(ends[2 * i + 1], start + pane.Along, 4);
                    Assert.Equal(ends[2 * i + 2], start + pane.Along + pane.Width, 4);
                    Assert.Equal((glass[2 * i] + glass[2 * i + 1]) / 2, start + pane.Along + pane.Width / 2, 4);
                    Assert.Equal(heights[1], pane.Sill, 4);
                    Assert.Equal(heights[2], pane.Sill + pane.Height, 4);
                }
            }
            var head = meshes[lot + (lot == AshBath.HOUSE ? "_door_head" : "_frame_head")];
            var door = model.Openings.Single(o => o.Id == $"front-{lot}");
            var entry = model.Walls.Single(w => w.Id == door.WallId);
            Assert.Equal(head.Min(v => v.X), entry.A.X + door.Along, 4);
            Assert.Equal(head.Max(v => v.X), entry.A.X + door.Along + door.Width, 4);
            Assert.Equal(head.Min(v => v.Y), door.Height, 4);
            Assert.Equal((head.Min(v => v.Z) + head.Max(v => v.Z)) / 2, entry.A.Z, 4);
            Assert.Equal(0, door.Sill);
            Assert.True(BuildLife.OriginalShell(model, BuildLife.AshBathOn(world)).Walls, lot);
        }
    }

    [Fact]
    public void OldAshHouseKeepsItsFourteenEditableWindowsAndOriginalFacade()
    {
        // An adopted, furnished house saved by b43df346.
        var old = BuildingIndex.DeserializeBuilding(File.ReadAllText(Source("Fixtures/ash-before-measured-openings.json")));
        var w = NewGames.Begin(77, "ash");
        w.Buildings[AshBath.HOUSE] = old;
        var saved = SaveFormat.SaveWorld(w);
        var loaded = SaveFormat.LoadWorld(saved);
        var opened = BuildLife.OpenHome(loaded).Value;
        Assert.Equal(14, opened.Openings.Count(o => o.Kind == "window"));
        Assert.Equal(BuildingIndex.SerializeBuilding(old), BuildingIndex.SerializeBuilding(opened));
        Assert.True(BuildLife.OriginalShell(opened, BuildLife.AshBathOn(loaded)).Walls);
        opened.Openings.RemoveAt(0);
        Assert.False(BuildLife.OriginalShell(opened, BuildLife.AshBathOn(loaded)).Walls);
    }

    [Fact]
    public void PaintAndRevertOnlyAffectThePaintedRunAndSaveItsChoice()
    {
        var world = NewGames.Begin(77, "maple");
        var home = world.Buildings["maple-house"];
        var painted = Validate.TrySetExterior(home, "kept-maple-house-1", "brick").Value;
        world.Buildings["maple-house"] = painted;
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)).Buildings["maple-house"];
        var change = Assert.Single(BuildLife.ChangedRuns(loaded, false));
        Assert.Equal("kept-maple-house-1", change.Original.Id);
        Assert.True(change.PaintOnly);
        Assert.Equal(2, change.WindowsKept.Length);
        var restored = Validate.TrySetExterior(loaded, change.Original.Id, "clapboard").Value;
        Assert.Empty(BuildLife.ChangedRuns(restored, false));
        Assert.Equal((true, true), BuildLife.OriginalShell(restored, false));
    }

    [Fact]
    public void OnlyUntouchedOldFacadesOptInAndRememberTheirOriginalWindowSpacing()
    {
        var old = BuildingIndex.DeserializeBuilding(File.ReadAllText(Source("Fixtures/ash-before-measured-openings.json")));
        var painted = Validate.TrySetExterior(old, "kept-ash-house-0", "brick").Value;
        var previouslyRedrawn = Model.CloneModel(painted);
        BuildLife.BeginFacadeEdit(painted, previouslyRedrawn, true);
        Assert.Null(previouslyRedrawn.LaneFacade);
        BuildLife.BeginFacadeEdit(old, painted, true);
        Assert.Null(old.LaneFacade);
        Assert.Equal("spaced", painted.LaneFacade);
        painted.Openings.RemoveAll(o => o.Id == "front-ash-house");
        var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(painted));
        var changes = BuildLife.ChangedRuns(loaded, true).ToList();
        Assert.Equal(2, changes.Count);
        Assert.Contains(changes, c => c.Original.Id == "kept-ash-house-0" && c.PaintOnly);
        Assert.Contains(changes, c => c.Original.Id == "entry-ash-house" && !c.PaintOnly);
    }

    [Fact]
    public void MovingAnOriginalPartitionLeavesAllStreetWallsAndRoofStanding()
    {
        var home = Worlds.CreateFurnishedLane(11).Buildings["birch-house"];
        var wall = home.Walls.First(w => w.Id.StartsWith("kept-") && w.Exterior == null);
        wall.A = new(wall.A.X, wall.A.Z + .25);
        wall.B = new(wall.B.X, wall.B.Z + .25);
        Assert.Equal(wall.Id, Assert.Single(BuildLife.ChangedRuns(home, false)).Original.Id);
        Assert.Equal((false, true), BuildLife.OriginalShell(home, false));
    }
}
