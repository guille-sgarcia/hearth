using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Xunit;

namespace Hearth.Core.Tests.Building;

/// <summary>Rooms scored from their contents and shape (RoomScores), and the furnishing shelf behind them.</summary>
public class RoomScoreTests
{
    static HouseholdModel Room(double w, double d)
    {
        var shell = RoomsTests.Shell();
        var made = Validate.TryAddRoom(shell, "r", B.P(0, 0), B.P(w, d));
        Assert.True(made.Ok);
        return made.Value!;
    }

    static FurniturePiece Piece(string id, string kind, double x, double z, double w, double d, string? catalog = null, string? finish = null) =>
        new() { Id = id, Kind = kind, Catalog = catalog, Position = B.P(x, z), Rotation = 0, Footprint = new Footprint(w, d), Finish = finish };

    static HouseholdModel With(HouseholdModel model, FurniturePiece piece)
    {
        var added = Validate.TryAddFurniture(model, piece);
        Assert.True(added.Ok, string.Join("; ", added.Issues.Select((i) => i.Message)));
        return added.Value!;
    }

    static HouseholdModel Window(HouseholdModel model, string wallId, double along)
    {
        var added = Validate.TryAddOpening(model, new Opening { Id = $"w-{wallId}-{along}", WallId = wallId, Kind = "window", Along = along, Width = 0.8, Height = 1, Sill = 0.9 });
        Assert.True(added.Ok, string.Join("; ", added.Issues.Select((i) => i.Message)));
        return added.Value!;
    }

    static RoomScore Only(HouseholdModel model) => RoomScores.Score(model, RoomScores.ThingsOf(model, Fixture), RoomScores.WindowsOf(model)).Single();

    static string? Fixture(FurniturePiece piece) => piece.Kind switch
    {
        "bed" => "bed",
        "sofa" => "lounge",
        "prop" => Catalog.EntryOf(piece)?.Use,
        _ => null,
    };

    [Fact]
    public void ABedInABoxWithNoWindowIsADarkBareBedroom()
    {
        var model = With(Room(3.2, 3.2), Piece("bed-1", "bed", 1.6, 1.6, 2, 1.2));
        var room = Only(model);
        Assert.Equal("bedroom", room.Kind);
        Assert.Contains(room.Factors, (f) => f.Id == "dark");
        Assert.Contains(room.Factors, (f) => f.Id == "shut");
        Assert.True(room.Score <= -2, $"score {room.Score}");
        Assert.True(room.Felt);
        Assert.Equal("Dark bedroom", room.Title);
    }

    [Fact]
    public void WindowsALampAndDecorMakeTheSameRoomCosy()
    {
        var model = Room(4, 4);
        var walls = model.Walls.Select((w) => w.Id).ToList();
        model = Window(model, walls[0], 1.2);
        model = Window(model, walls[1], 1.2);
        model = With(model, Piece("bed-1", "bed", 2, 2.6, 2, 1.2, finish: "walnut"));
        model = With(model, Piece("plant-1", "prop", 0.6, 0.6, 0.8, 0.8, "decor/floor-plant"));
        model = With(model, Piece("art-1", "prop", 2.4, 3.6, 0.64, 0.4, "decor/wall-art"));
        model = With(model, Piece("rug-1", "prop", 2, 1.8, 2.45, 1.6, "living/rug"));
        model = With(model, Piece("lamp-1", "prop", 3.5, 0.5, 0.4, 0.4, "decor/floor-lamp"));
        var room = Only(model);
        Assert.Equal("bedroom", room.Kind);
        Assert.True(room.Score >= 3, $"score {room.Score}: {RoomScores.FactorLine(room, 6)}");
        Assert.DoesNotContain(room.Factors, (f) => f.Value < 0);
        Assert.Contains(room.Factors, (f) => f.Id == "decor" && f.Value >= 2);
        Assert.Equal("Cosy", room.Mood);
    }

    [Fact]
    public void ATinyLivingRoomIsCramped()
    {
        var model = With(Room(2.6, 2.6), Piece("sofa-1", "sofa", 1.3, 1.3, 1.7, 0.72));
        var room = Only(model);
        Assert.Equal("living room", room.Kind);
        Assert.Contains(room.Factors, (f) => f.Id == "cramped" && f.Value == -2);
    }

    [Fact]
    public void AnEmptyRoomIsAHallAndIsNotFelt()
    {
        var room = Only(Room(3, 3));
        Assert.Equal("hall", room.Kind);
        Assert.False(room.Felt);
    }

    [Fact]
    public void ScoresAreTheSameEachTime()
    {
        var model = With(Room(4, 3), Piece("bed-1", "bed", 2, 1.5, 2, 1.2));
        var a = Only(model);
        var b = Only(Hearth.Core.Building.Model.CloneModel(model));
        Assert.Equal(a.Score, b.Score);
        Assert.Equal(RoomScores.FactorLine(a, 9), RoomScores.FactorLine(b, 9));
    }

    [Fact]
    public void ARugLiesUnderATableAndArtHangsOverASofaButTwoTablesStillClash()
    {
        var model = Room(5, 5);
        model = With(model, Piece("rug-1", "prop", 2.5, 2.5, 2.45, 1.6, "living/rug"));
        model = With(model, Piece("table-1", "table", 2.5, 2.5, 1.1, 0.7));
        model = With(model, Piece("sofa-1", "sofa", 2.5, 4.2, 1.7, 0.72));
        model = With(model, Piece("art-1", "prop", 2.5, 4.4, 0.64, 0.4, "decor/wall-art"));
        var clash = Validate.TryAddFurniture(model, Piece("table-2", "table", 2.7, 2.5, 1.1, 0.7));
        Assert.False(clash.Ok);
        Assert.Equal("furniture-overlap", clash.Issues[0].Code);
    }

    [Fact]
    public void EveryFurnishingHasAPlausibleFootprintAndADecorValue()
    {
        foreach (var entry in Catalog.FURNISH_SHELF)
        {
            Assert.Equal("prop", entry.Kind);
            Assert.NotNull(entry.Footprint);
            Assert.InRange(entry.Footprint!.Width, 0.4, 4);
            Assert.InRange(entry.Footprint.Depth, 0.4, 4);
            Assert.True(entry.Decor > 0, entry.Id);
            Assert.Same(entry, Catalog.EntryOf("prop", entry.Catalog));
            foreach (var swatch in Swatches.InGroups(entry.Swatches)) Assert.True(Swatches.Has(swatch.Id));
        }
        Assert.Equal(Catalog.FURNISH_SHELF.Count, Catalog.FURNISH_SHELF.Select((e) => e.Id).Distinct().Count());
        // A finish adds to a piece's decor.
        var plain = Piece("b", "bed", 0, 0, 2, 1.2, finish: "oak");
        Assert.True(Catalog.DecorOf(plain with { Finish = "walnut" }) > Catalog.DecorOf(plain));
    }

    [Fact]
    public void PiecesTakeEverySwatchOnTheCardAndOldFinishesStillRead()
    {
        var model = With(Room(4, 4), Piece("bed-1", "bed", 2, 2, 2, 1.2, finish: "oak"));
        foreach (var swatch in Swatches.ALL)
        {
            var set = Revise.TrySetPieceFinish(model, "bed-1", swatch.Id);
            Assert.True(set.Ok, swatch.Id);
            Assert.Equal(swatch.Id, set.Value!.Furniture[0].Finish);
        }
        foreach (var old in new[] { "oak", "walnut", "cloth", "paint" }) Assert.True(Swatches.Has(old));
        Assert.False(Revise.TrySetPieceFinish(model, "bed-1", "tartan").Ok);
        // The swatch is saved with the house and read back.
        var navy = Revise.TrySetPieceFinish(model, "bed-1", "navy").Value!;
        var again = BuildingIndex.DeserializeBuilding(Hearth.Core.Js.JsJson.Stringify(navy with { Schema = Hearth.Core.Building.Model.BUILDING_SCHEMA }));
        Assert.Equal("navy", again.Furniture[0].Finish);
    }
}
