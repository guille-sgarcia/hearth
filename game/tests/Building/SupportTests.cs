using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.MotionTool;
using Xunit;

namespace Hearth.Core.Tests.Building;

[Collection("Walk field")]
public class SupportTests : IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    [Fact]
    public void EverySmallItemInTheFurnishedLaneHasARealSupportAfterLoading()
    {
        var world = Worlds.CreateFurnishedLane(11);
        foreach (var w in new[] { world, SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)) })
        {
            int count = 0, deskItems = 0;
            foreach (var home in w.Buildings.Values)
            foreach (var item in home.Furniture.Where(p => Catalog.MountOf(p) == "top"))
            {
                count++;
                var top = Catalog.TopUnder(home, item.Position, item.Story ?? 0);
                Assert.True(top > 0, $"{home.ResidencePlaceId} {item.Id} is on the floor");
                if (home.Furniture.Any(p => p.Builtin != null && p.Kind == "desk" &&
                    Edit.InFootprint(item.Position, p.Position, p.Rotation, p.Footprint.Width, p.Footprint.Depth)))
                {
                    Assert.Equal(.7775, top, 4);
                    deskItems++;
                }
            }
            Assert.Equal(7, deskItems);
            Assert.Equal(23, count);
        }
    }

    static string Source(string path, [CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../..", path));

    [Fact]
    public void ShelfTopsMatchTheBroadHorizontalFacesInTheActualModels()
    {
        var errors = new List<string>();
        foreach (var entry in Catalog.BuildShelf(Array.Empty<string>()))
        {
            if (entry.Footprint == null || entry.Kind == null || entry.Mount != null) continue;
            var piece = new FurniturePiece { Id = entry.Id, Kind = entry.Kind, Catalog = entry.Catalog, Footprint = entry.Footprint };
            var top = Catalog.TopOf(piece);
            if (top == 0)
            {
                Assert.DoesNotContain(entry.Use, new[] { "desk", "table", "bookcase" });
                continue;
            }
            var path = piece.Kind == "prop" ? $"public/models/props/{piece.Catalog}.glb" : $"src/building/assets/{piece.Kind}.glb";
            var vertices = Glb.Surfaces(Source(path), null).SelectMany(s => s.Faces).ToList();
            var floor = vertices.Min(v => v.Y);
            double area = 0;
            for (int i = 0; i < vertices.Count; i += 3)
            {
                var a = vertices[i];
                var b = vertices[i + 1];
                var c = vertices[i + 2];
                if (Math.Abs(a.Y - floor - top) > .01 || Math.Abs(b.Y - floor - top) > .01 || Math.Abs(c.Y - floor - top) > .01) continue;
                area += Math.Abs((b - a).Cross(c - a).Y) / 2;
            }
            if (area < .07) errors.Add($"{entry.Id} lacks a work surface at {top} m, area {area:F3}");
        }
        Assert.True(errors.Count == 0, string.Join(" | ", errors));
    }

    [Fact]
    public void DraggingAndTurningTheSurfaceIsOneUndoableEdit()
    {
        var home = Sample.CreateHousehold("test", "lane");
        FurniturePiece Put(string id, double x) => new()
        {
            Id = id, Kind = "prop", Catalog = "home/" + id, Position = new(x, 0),
            Footprint = Catalog.ShelfEntry(id)!.Footprint!,
        };
        var table = Put("table-plain", 0);
        var books = Put("books-stack", -.3);
        var vase = Put("vase-flowers", .3);
        home.Furniture.AddRange(new[] { table, books, vase });
        var session = new BuildingSession("lane", home);
        var move = Revise.TryMoveFurniture(home, table.Id, new Vec2(2, 3), Math.PI / 2);
        Assert.True(move.Ok, move.Issues.FirstOrDefault()?.Message);
        var purse = new PursePort(_ => false, _ => throw new Exception("Unexpected refund"));
        Assert.True(Hearth.Core.Building.Play.ApplyEdit(session, move, purse).Ok);
        FurniturePiece Find(string id) => session.Model.Furniture.Single(p => p.Id == id);
        Assert.Equal(3.3, Find(books.Id).Position.Z, 6);
        Assert.Equal(2.7, Find(vase.Id).Position.Z, 6);
        Assert.Equal(Math.PI / 2, Find(vase.Id).Rotation);
        Assert.True(session.Undo());
        Assert.False(session.CanUndo());
        Assert.Equal(books.Position, Find(books.Id).Position);
        Assert.True(session.Redo());
        Assert.Equal(3.3, Find(books.Id).Position.Z, 6);
        var removed = Validate.TryRemoveFurniture(session.Model, table.Id).Value;
        Assert.Equal(0, Catalog.TopUnder(removed, Find(books.Id).Position, 0));
        Assert.Equal(Find(books.Id).Position, removed.Furniture.Single(p => p.Id == books.Id).Position);
        var alone = Revise.TryMoveFurniture(home, vase.Id, new(2, 2)).Value;
        Assert.Equal(table.Position, alone.Furniture.Single(p => p.Id == table.Id).Position);
        Assert.Equal(books.Position, alone.Furniture.Single(p => p.Id == books.Id).Position);

        // A clear tabletop can move here alone, but its books would hit another small object.
        home.Furniture.Add(vase with { Id = "other", Position = new(1.7, 0) });
        var blocked = Revise.TryMoveFurniture(home, table.Id, new(2, 0));
        Assert.False(blocked.Ok);
        Assert.Equal("furniture-overlap", blocked.Issues.First().Code);
        Assert.Equal(new Vec2(-.3, 0), books.Position);
        Assert.Equal(new Vec2(0, 0), table.Position);
    }
}
