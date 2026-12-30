using System.IO;
using System.Linq;
using Hearth.Core.Building;
using Xunit;
using static Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Building;

public class BuildVarietyTests
{
    [Fact]
    public void EveryOpeningFitsAStandardWallAndOnlyDoorsOpenTheWalkField()
    {
        var wall = TryAddWall(Sample.CreateHousehold("lot", "lot"), new WallSegment
        {
            Id = "front", A = new(0, 0), B = new(5, 0), Height = 2.4, Thickness = 0.22,
        }).Value;
        Assert.Equal(12, Joinery.All.Count(d => d.Kind == "door"));
        Assert.Equal(16, Joinery.All.Count(d => d.Kind == "window"));
        foreach (var design in Joinery.All)
        {
            Assert.Equal(design.Kind, Catalog.ShelfEntry(design.Id)?.Tool);
            var result = TryAddOpening(wall, design.Make("hole", "front", 2.5));
            Assert.True(result.Ok, design.Style);
            Assert.Equal(design.Kind == "door" ? 2 : 1, Occupy.FieldFromModel(result.Value).Walls.Count);
        }
    }

    [Fact]
    public void TheWholePaletteAppliesToARoom()
    {
        var shell = TryAddRoom(Sample.CreateHousehold("lot", "lot"), "main", new(1, 1), new(9, 8)).Value;
        var room = Rooms.DeriveRooms(shell).Single();
        Assert.Equal(20, WallMaterials.INTERIOR_PAINTS.Count);
        foreach (var paint in WallMaterials.INTERIOR_PAINTS)
        {
            Assert.True(Revise.TrySetInterior(shell, shell.Walls[0].Id, paint).Ok);
            Assert.True(WallMaterials.WALL_LABEL.ContainsKey(paint));
        }
        Assert.Equal(12, FloorFinishes.Count);
        foreach (var name in FloorFinishes.Keys) Assert.True(TrySetFloor(shell, room.Id, name).Ok);
    }

    [Fact]
    public void CatalogSearchCombinesWordsAndPriceAndOnlyOffersRealModels()
    {
        var shelf = Catalog.BuildShelf(new string[0]);
        Assert.True(shelf.Count(e => e.Kind != null) >= 250);
        Assert.Equal(shelf.Count, shelf.Select(e => e.Id).Distinct().Count());
        foreach (var entry in RoomShelf.All)
        {
            Assert.True(File.Exists(Path.Combine(Gltf.RepoRoot(), "public", "models", "props", entry.Catalog + ".glb")), entry.Id);
            Assert.Same(entry, Catalog.EntryOf(entry.Kind!, entry.Catalog));
        }
        var results = Catalog.Search(shelf, "STUDY desk", 4, 9).ToList();
        Assert.Contains(results, e => e.Catalog == "study/writing-desk");
        Assert.All(results, e => Assert.InRange(e.Price, 4, 9));
        Assert.Empty(Catalog.Search(shelf, "study desk", max: 0));
    }

    [Fact]
    public void AnyAngleSurvivesATurnAndUndo()
    {
        var shell = TryAddRoom(Sample.CreateHousehold("lot", "lot"), "main", new(1, 1), new(9, 8)).Value;
        var placed = TryAddFurniture(shell, new FurniturePiece { Id = "seat", Kind = "seat", Footprint = new(.6, .6), Position = new(4, 4) });
        var session = new BuildingSession("test", placed.Value);
        var purse = new PursePort(_ => false, _ => Assert.Fail("A turn is free"));
        Assert.True(Play.ApplyEdit(session, Revise.TryTurnFurniture(session.Model, "seat", .328), purse).Ok);
        Assert.Equal(.328, session.Model.Furniture.Single().Rotation);
        Assert.True(Play.UndoEdit(session, purse));
        Assert.Equal(0, session.Model.Furniture.Single().Rotation);
    }
}
