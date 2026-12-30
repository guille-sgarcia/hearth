using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Building;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The furnishings a lane house comes with are pieces of its shell once it is adopted: they move, turn, take a
/// finish and clear like placed ones, the sim follows them, saves keep them, and placed pieces stand in the way.
/// The walk field is process-wide, so these run alone with the other walk-field tests.
/// </summary>
[Collection("Walk field")]
public class BuiltinTests
{
    [Theory]
    [InlineData(5.90)]
    [InlineData(5.95)]
    [InlineData(6.00)]
    [InlineData(6.05)]
    public void DeskClearance(double z)
    {
        try
        {
            var world = Worlds.CreateLane(7);
            var opened = BuildLife.OpenHome(world);
            Assert.True(opened.Ok);
            var session = new BuildingSession("cinder-lane", opened.Value);
            foreach (string id in new[] { "ash-desk", "ash-desk-chair" })
            {
                var piece = session.Model.Furniture.Single(p => p.Builtin == id);
                Apply(world,session,Revise.TryMoveFurniture(session.Model,piece.Id,new Vec2(piece.Position.X,z)));
            }
            var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
            BuildLife.PublishHousehold(copy);
            foreach (string id in new[]{"ash-desk","ash-desk-chair","ash-bed","ash-bedroom-bookcase"})
            {
                var obj = Obj(copy,id);
                if (id.Contains("desk")) Assert.Equal(z,obj.UseZ,3);
                Assert.False(Occupy.LiveBlocked(new Vec2(obj.UseX,obj.UseZ),0,.22),id);
            }
        }
        finally { Done(); }
    }

    static void Done()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    static SimObject Obj(World world, string id) => world.Objects.Single((obj) => obj.Id == id);

    static void Apply(World world, BuildingSession session, BuildingResult<HouseholdModel> result)
    {
        Assert.True(result.Ok, string.Join(",", result.Issues.Select((i) => i.Message)));
        session.Replace(result.Value!);
        BuildPlayTests.Commit(world, session);
    }

    [Fact]
    public void AdoptingAHouseTakesInWhatItCameWithOnce()
    {
        try
        {
            var (_, session) = BuildPlayTests.Adopted();
            var model = session.Model;
            Assert.NotNull(model.Builtins);
            foreach (var id in new[] { "ash-bed", "ash-fridge", "ash-sofa", "ash-table", "ash-desk", "ash-house-rug", "ash-rug", "ash-plant" })
            {
                Assert.Contains(id, model.Builtins!);
                Assert.Single(model.Furniture, (piece) => piece.Builtin == id);
            }
            // Taken in once: a second adoption pass leaves the shell alone, even with a piece cleared.
            var cleared = B.Value(Validate.TryRemoveFurniture(model, Builtins.PieceId("ash-plant")));
            Assert.Same(cleared, Builtins.Adopt(cleared));
            Assert.True(Builtins.Cleared(cleared, "ash-plant"));
        }
        finally { Done(); }
    }

    [Fact]
    public void AMovedBuiltInBedTakesItsSimBedAndUseSpotAlongAndItsSleeperLetsGo()
    {
        try
        {
            var (world, session) = BuildPlayTests.Adopted();
            var bed = Obj(world, "ash-bed");
            var (x0, z0, useX0, useZ0) = (bed.X, bed.Z, bed.UseX, bed.UseZ);
            var sleeper = world.Agents.First();
            bed.OccupantId = sleeper.Id;
            var piece = session.Model.Furniture.Single((p) => p.Builtin == "ash-bed");
            Apply(world, session, Revise.TryMoveFurniture(session.Model, piece.Id, new Vec2(piece.Position.X - 0.3, piece.Position.Z + 1.2)));
            bed = Obj(world, "ash-bed");
            Assert.Equal(x0 - 0.3, bed.X, 3);
            Assert.Equal(z0 + 1.2, bed.Z, 3);
            Assert.Equal(useX0 - 0.3, bed.UseX, 3);
            Assert.Equal(useZ0 + 1.2, bed.UseZ, 3);
            Assert.Null(bed.OccupantId);
            // Turned a quarter: the use spot swings round the bed's centre.
            Apply(world, session, Revise.TryTurnFurniture(session.Model, piece.Id, Math.PI / 2));
            bed = Obj(world, "ash-bed");
            var before = (X: useX0 - x0, Z: useZ0 - z0);
            var after = (X: bed.UseX - bed.X, Z: bed.UseZ - bed.Z);
            Assert.Equal(Math.Sqrt(before.X * before.X + before.Z * before.Z), Math.Sqrt(after.X * after.X + after.Z * after.Z), 3);
            Assert.True(Math.Abs(before.X - after.X) + Math.Abs(before.Z - after.Z) > 0.5);
        }
        finally { Done(); }
    }

    [Fact]
    public void AClearedBuiltInFridgeLeavesPlayAndUndoBringsItBack()
    {
        try
        {
            var (world, session) = BuildPlayTests.Adopted();
            Assert.Contains(world.Objects, (obj) => obj.Id == "ash-fridge");
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-fridge")).Ok);
            BuildPlayTests.Commit(world, session);
            Assert.DoesNotContain(world.Objects, (obj) => obj.Id == "ash-fridge");
            for (var i = 0; i < 200; i++) SimLoop.Simulate(world, Time.SUBSTEP);
            Assert.DoesNotContain(world.Objects, (obj) => obj.Id == "ash-fridge");
            Assert.True(session.Undo());
            BuildPlayTests.Commit(world, session);
            var fridge = Obj(world, "ash-fridge");
            Assert.Equal(Worlds.TemplateObjects().Single((obj) => obj.Id == "ash-fridge").X, fridge.X, 3);
        }
        finally { Done(); }
    }

    [Fact]
    public void AFurnishedPieceClearedStaysClearedWhenTheHouseIsLivedIn()
    {
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(7);
            var session = new BuildingSession("cinder-lane", world.Building);
            session.Replace(BuildLife.AdoptStructure(session.Model, "cedar-house"));
            BuildPlayTests.Commit(world, session);
            Assert.True(session.RemoveFurniture(Builtins.PieceId("cedar-bed")).Ok);
            BuildPlayTests.Commit(world, session);
            // Somebody lives there, so the lane would put the bed in again.
            var home = world.Households.First((h) => h.HomeChunkId != "cedar-house" && h.MemberIds.Count > 0);
            var was = home.HomeChunkId;
            home.HomeChunkId = "cedar-house";
            Furnish.Ensure(world);
            Assert.DoesNotContain(world.Objects, (obj) => obj.Id == "cedar-bed");
            home.HomeChunkId = was;
        }
        finally { Done(); }
    }

    [Fact]
    public void ClearingTheFrontRoomsDecorLowersItsScore()
    {
        try
        {
            var (world, session) = BuildPlayTests.Adopted();
            RoomScore Room() => HomeRooms.Of(world, "ash-house").First((room) => Geom.PointInPolygon(new Vec2(12.4, 7.75), room.Polygon));
            var before = Room().Score;
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-plant")).Ok);
            Assert.True(session.RemoveFurniture(Builtins.PieceId("ash-house-rug")).Ok);
            BuildPlayTests.Commit(world, session);
            Assert.DoesNotContain(Room().Factors, (f) => f.Id == "decor");
            Assert.True(Room().Score < before, $"{Room().Score} !< {before}");
        }
        finally { Done(); }
    }

    [Fact]
    public void ARugCannotLieOnTheRugTheHouseCameWith()
    {
        try
        {
            var (_, session) = BuildPlayTests.Adopted();
            var entry = Catalog.FURNISH_SHELF.Single((e) => e.Id == "rug");
            var rug = new FurniturePiece { Id = "rug-1", Kind = "prop", Catalog = entry.Catalog, Position = new Vec2(10.2, 10.4), Rotation = 0, Footprint = entry.Footprint! };
            Assert.False(Validate.TryAddFurniture(session.Model, rug).Ok);
            // Cleared, the floor is free for it.
            var bare = B.Value(Validate.TryRemoveFurniture(session.Model, Builtins.PieceId("ash-rug")));
            Assert.True(Validate.TryAddFurniture(bare, rug).Ok);
        }
        finally { Done(); }
    }

    [Fact]
    public void AMovedAndAClearedBuiltInSurviveASaveAndAnOldSaveStillLoads()
    {
        try
        {
            var (world, session) = BuildPlayTests.Adopted();
            var piece = session.Model.Furniture.Single((p) => p.Builtin == "ash-sofa");
            Apply(world, session, Revise.TryMoveFurniture(session.Model, piece.Id, new Vec2(piece.Position.X + 0.8, piece.Position.Z)));
            Apply(world, session, Validate.TryRemoveFurniture(session.Model, Builtins.PieceId("ash-desk")));
            var sofaX = Obj(world, "ash-sofa").X;
            var raw = SaveFormat.SaveWorld(world);
            BuildLife.ResetPublished();
            var loaded = SaveFormat.LoadWorld(raw);
            BuildLife.PublishHousehold(loaded);
            Assert.NotNull(loaded.Building!.Builtins);
            Assert.True(Builtins.Cleared(loaded.Building, "ash-desk"));
            Assert.DoesNotContain(loaded.Objects, (obj) => obj.Id == "ash-desk");
            Assert.Equal(sofaX, Obj(loaded, "ash-sofa").X, 3);

            // A save from before: adopted, but with no builtins recorded. It loads with the house as baked, and
            // build mode takes the furnishings in when it opens.
            var old = Model.CloneModel(loaded.Building!);
            old.Builtins = null;
            old.Furniture.RemoveAll((p) => p.Builtin != null);
            loaded.Building = old;
            var oldRaw = SaveFormat.SaveWorld(loaded);
            Assert.DoesNotContain("\"builtins\"", oldRaw);
            BuildLife.ResetPublished();
            var oldWorld = SaveFormat.LoadWorld(oldRaw);
            BuildLife.PublishHousehold(oldWorld);
            Assert.Null(oldWorld.Building!.Builtins);
            var baked = Worlds.TemplateObjects().Single((obj) => obj.Id == "ash-sofa");
            Assert.Equal(baked.X, Obj(oldWorld, "ash-sofa").X, 3);
            Assert.Contains(oldWorld.Objects, (obj) => obj.Id == "ash-desk");
            var migrated = Builtins.Adopt(oldWorld.Building);
            Assert.Contains(migrated.Furniture, (p) => p.Builtin == "ash-desk");
        }
        finally { Done(); }
    }

    [Fact]
    public void PeopleWalkRoundAPlacedPiece()
    {
        try
        {
            var (world, session) = BuildPlayTests.Adopted();
            // Open floor in the back room: a spot with a metre clear all round.
            var at = Enumerable.Range(0, 40).SelectMany((i) => Enumerable.Range(0, 20).Select((j) => new Vec2(5.0 + i * 0.25, 9.0 + j * 0.2)))
                .First((p) => new[] { (0.0, 0.0), (0.0, -1.0), (0.0, 1.0), (-0.7, 0.0), (0.7, 0.0) }.All((d) => !Grid.BodyBlocked(p.X + d.Item1, p.Z + d.Item2)));
            var entry = Catalog.FURNISH_SHELF.Single((e) => e.Id == "dresser");
            Apply(world, session, Validate.TryAddFurniture(session.Model, new FurniturePiece { Id = "dresser-1", Kind = "prop", Catalog = entry.Catalog, Position = at, Rotation = 0, Footprint = entry.Footprint! }));
            Assert.True(Grid.BodyBlocked(at.X, at.Z));
            var path = Grid.FindPath(at.X, at.Z - 1.0, at.X, at.Z + 1.0);
            Assert.NotNull(path);
            foreach (var point in path!)
            {
                Assert.False(Math.Abs(point.X - at.X) < 0.5 && Math.Abs(point.Z - at.Z) < 0.2, $"the path crosses the dresser at {point.X:0.00},{point.Z:0.00}");
            }
            // A rug is walked over.
            var rug = Catalog.FURNISH_SHELF.Single((e) => e.Id == "runner");
            Apply(world, session, Validate.TryAddFurniture(session.Model, new FurniturePiece { Id = "runner-1", Kind = "prop", Catalog = rug.Catalog, Position = new Vec2(6.0, 6.6), Rotation = 0, Footprint = rug.Footprint! }));
            Assert.False(Grid.BodyBlocked(6.0, 6.6));
        }
        finally { Done(); }
    }

    [Fact]
    public void APieceInTheBackRoomDoorwayIsRefused()
    {
        try
        {
            var (_, session) = BuildPlayTests.Adopted();
            // The front and back rooms meet in a two-metre gap at z 8.15: a dresser across it shuts the back room off.
            var entry = Catalog.FURNISH_SHELF.Single((e) => e.Id == "dresser");
            var plug = new FurniturePiece { Id = "dresser-1", Kind = "prop", Catalog = entry.Catalog, Position = new Vec2(10.0, 8.15), Rotation = 0, Footprint = entry.Footprint! };
            var result = Validate.TryAddFurniture(session.Model, plug);
            Assert.False(result.Ok);
            Assert.Contains(B.Code(result), new[] { "furniture-walls-off", "furniture-blocks-use" });
        }
        finally { Done(); }
    }

    /// <summary>A room with a door on its south side and a desk in its north-west corner.</summary>
    static HouseholdModel DeskRoom()
    {
        var model = new HouseholdModel { Id = "test" };
        model.Walls.Add(B.Wall("s", 0, 0, 6, 0));
        model.Walls.Add(B.Wall("e", 6, 0, 6, 4));
        model.Walls.Add(B.Wall("n", 6, 4, 0, 4));
        model.Walls.Add(B.Wall("w", 0, 4, 0, 0));
        model.Openings.Add(B.Opening("door", "s", "door", 2.5, 1, 2.05, 0));
        model.Furniture.Add(B.Piece("desk", "desk", 0.7, 3.6, 1.0, 0.6));
        return model;
    }

    [Fact]
    public void APieceThatBoxesInADeskIsRefusedButOneBesideItIsNot()
    {
        var model = DeskRoom();
        var map = Reach.Of(model)!;
        Assert.True(Reach.Usable(map, model.Furniture[0]));
        // Beside it, on its east: the desk is still used from its front.
        var side = B.Value(Validate.TryAddFurniture(model, B.Piece("cupboard-1", "cupboard", 1.75, 3.2, 0.6, 1.4)));
        Assert.True(Reach.Usable(Reach.Of(side)!, side.Furniture[0]));
        // In front of it too: nobody could get to it.
        var front = Validate.TryAddFurniture(side, B.Piece("cupboard-2", "cupboard", 0.775, 2.2, 1.25, 0.6));
        Assert.False(front.Ok);
        Assert.Equal("furniture-blocks-use", B.Code(front));
        // A piece that cuts a sizeable part of the room off from the door.
        var wall = Validate.TryAddFurniture(DeskRoom(), B.Piece("cupboard-3", "cupboard", 4.6, 2.0, 0.6, 3.7));
        Assert.False(wall.Ok);
        Assert.Equal("furniture-walls-off", B.Code(wall));
    }

    /// <summary>A square house with a loft over it, a stair up its south side and a desk in the loft's far corner.</summary>
    static HouseholdModel LoftHouse()
    {
        var model = new HouseholdModel { Id = "test", CityAnchor = new CityAnchor(300, 300, 0) };
        foreach (var story in new[] { 0.0, 1.0 })
        {
            foreach (var wall in new[] { B.Wall($"s{story}", 0, 0, 8, 0), B.Wall($"e{story}", 8, 0, 8, 6), B.Wall($"n{story}", 8, 6, 0, 6), B.Wall($"w{story}", 0, 6, 0, 0) })
            {
                wall.Story = story;
                model.Walls.Add(wall);
            }
        }
        model.Openings.Add(B.Opening("door", "s0", "door", 6.4, 1, 2.05, 0));
        // Climbs to the east: its foot at x 0.55, its landing at 5.05.
        model.Stairs.Add(new StairRun { Id = "stair", Position = new Vec2(2.8, 0.9), Rotation = 0, Run = 3.6, Width = 1, Steps = 14, Direction = "up", Story = 0 });
        var desk = B.Piece("desk", "desk", 0.8, 5.5, 1.0, 0.6);
        desk.Story = 1;
        model.Furniture.Add(desk);
        return model;
    }

    static FurniturePiece Upstairs(string id, double x, double z, double width, double depth)
    {
        var piece = B.Piece(id, "cupboard", x, z, width, depth);
        piece.Story = 1;
        return piece;
    }

    [Fact]
    public void AnUpperFloorIsReachedByItsStairAndRefusesWhatWallsItOff()
    {
        var model = LoftHouse();
        var loft = Reach.Of(model, 1)!;
        Assert.True(loft.ReachedAt(5.05, 0.9));
        Assert.True(Reach.Usable(loft, model.Furniture[0]));
        // Not over the stair's hole, nor outside the loft.
        Assert.False(loft.Open[loft.Index(2.8, 0.9)]);
        Assert.False(loft.ReachedAt(-0.6, 3));
        // Without the stair nobody gets up there.
        var cut = Model.CloneModel(model);
        cut.Stairs.Clear();
        Assert.False(Reach.Usable(Reach.Of(cut, 1)!, cut.Furniture[0]));
        // A cupboard across the loft shuts its far half off.
        var wall = Validate.TryAddFurniture(model, Upstairs("cupboard-1", 3.2, 3.9, 0.6, 3.95));
        Assert.False(wall.Ok);
        Assert.Equal("furniture-walls-off", B.Code(wall));
        // One against the wall is fine; one that boxes the desk in is not.
        Assert.True(Validate.TryAddFurniture(model, Upstairs("cupboard-2", 7.5, 4, 0.6, 1.4)).Ok);
        var side = B.Value(Validate.TryAddFurniture(model, Upstairs("cupboard-3", 1.85, 5.1, 0.6, 1.4)));
        var front = Validate.TryAddFurniture(side, Upstairs("cupboard-4", 0.85, 4.1, 1.3, 0.6));
        Assert.False(front.Ok);
        Assert.Equal("furniture-blocks-use", B.Code(front));
    }

    [Fact]
    public void AGroundPieceAtTheStairsFootCutsTheLoftOff()
    {
        var model = LoftHouse();
        var foot = B.Piece("cupboard-1", "cupboard", 0.6, 1.0, 0.6, 1.6);
        var result = Validate.TryAddFurniture(model, foot);
        Assert.False(result.Ok);
        Assert.Contains(B.Code(result), new[] { "furniture-walls-off", "furniture-blocks-use" });
    }

    [Fact]
    public void WhatTheShellHasNotTakenInStillStandsInTheWay()
    {
        try
        {
            var (_, session) = BuildPlayTests.Adopted();
            var model = session.Model;
            var washer = Builtins.ById("ash-washer")!;
            // An older shell: the washer is still the lane's.
            var older = Model.CloneModel(model);
            older.Builtins!.Remove("ash-washer");
            older.Furniture.RemoveAll((piece) => piece.Builtin == "ash-washer");
            var map = Reach.Of(older)!;
            Assert.False(map.Open[map.Index(washer.X, washer.Z)]);
            // Cleared for good, its floor is open.
            var gone = Reach.Of(B.Value(Validate.TryRemoveFurniture(model, Builtins.PieceId("ash-washer"))))!;
            Assert.True(gone.Open[gone.Index(washer.X + 0.1, washer.Z)]);
            // A piece where the washer is used from would leave nobody able to get to it, taken in or not.
            var plug = B.Piece("cupboard-1", "cupboard", 5.7, 5.75, 0.7, 1.6);
            Assert.Equal("furniture-blocks-use", B.Code(Validate.TryAddFurniture(older, plug)));
        }
        finally { Done(); }
    }

    [Fact]
    public void AshHousesUndrawnPiecesAndLoftAreItsOwnOnceAdopted()
    {
        try
        {
            BuildLife.ResetPublished();
            var plain = Worlds.CreateLane(7);
            var (world, session) = BuildPlayTests.Adopted();
            var own = Hearth.Core.Sim.Layout.PROP_TEMPLATES.Where((prop) => prop.ChunkId == "ash-house").Select((prop) => prop.Id).ToList();
            Assert.Contains("ash-loft-sofa", own);
            foreach (var id in own)
            {
                var piece = Assert.Single(session.Model.Furniture, (p) => p.Builtin == id);
                // Taking it in changes nothing about it in play.
                var was = Obj(plain, id);
                var now = Obj(world, id);
                Assert.Equal((was.X, was.Z, was.UseX, was.UseZ, was.Kind, was.Story ?? 0), (now.X, now.Z, now.UseX, now.UseZ, now.Kind, now.Story ?? 0));
                Assert.Equal(ObjectActions.FixtureOf(was), BuildLife.FixtureOfPiece(piece));
                Assert.Equal(now.Story ?? 0, piece.Story ?? 0);
            }
            // The loft's sofa moves on its floor, and what it blocked is free.
            var sofa = session.Model.Furniture.Single((p) => p.Builtin == "ash-loft-sofa");
            var (x, z) = (sofa.Position.X, sofa.Position.Z);
            Assert.True(Grid.CellBlocked(Grid.CellOf(x, z).Ix, Grid.CellOf(x, z).Iz, 1));
            Apply(world, session, Revise.TryMoveFurniture(session.Model, sofa.Id, new Vec2(x, z - 1.2)));
            Assert.Equal(z - 1.2, Obj(world, "ash-loft-sofa").Z, 3);
            Assert.False(Grid.CellBlocked(Grid.CellOf(x, z + 0.2).Ix, Grid.CellOf(x, z + 0.2).Iz, 1));
            // So does the washer, and a cleared bookcase leaves play.
            Apply(world, session, Validate.TryRemoveFurniture(session.Model, Builtins.PieceId("ash-loft-bookcase")));
            Assert.DoesNotContain(world.Objects, (obj) => obj.Id == "ash-loft-bookcase");
        }
        finally { Done(); }
    }

    [Fact]
    public void AnOlderAdoptedShellGetsThePiecesItCouldNotHaveTakenIn()
    {
        try
        {
            var (_, session) = BuildPlayTests.Adopted();
            var older = Model.CloneModel(session.Model);
            foreach (var id in new[] { "ash-washer", "ash-loft-sofa" })
            {
                older.Builtins!.Remove(id);
                older.Furniture.RemoveAll((piece) => piece.Builtin == id);
            }
            older = B.Value(Validate.TryRemoveFurniture(older, Builtins.PieceId("ash-bed")));
            var now = Builtins.Adopt(older);
            Assert.Single(now.Furniture, (piece) => piece.Builtin == "ash-washer");
            Assert.Single(now.Furniture, (piece) => piece.Builtin == "ash-loft-sofa");
            // What the player had cleared stays cleared.
            Assert.True(Builtins.Cleared(now, "ash-bed"));
            Assert.Same(now, Builtins.Adopt(now));
        }
        finally { Done(); }
    }

    [Fact]
    public void APieceTakesItsAuthoredColoursBackAndSavesAsItWas()
    {
        try
        {
            var (_, session) = BuildPlayTests.Adopted();
            var model = session.Model;
            var bed = Builtins.PieceId("ash-bed");
            var was = Hearth.Core.Js.JsJson.Stringify(model);
            var painted = B.Value(Revise.TrySetPieceFinish(model, bed, Swatches.ALL[0].Id));
            Assert.Equal(Swatches.ALL[0].Id, painted.Furniture.Single((p) => p.Id == bed).Finish);
            var back = B.Value(Revise.TrySetPieceFinish(painted, bed, Swatches.ORIGINAL));
            Assert.Null(back.Furniture.Single((p) => p.Id == bed).Finish);
            Assert.Equal(was, Hearth.Core.Js.JsJson.Stringify(back));
            // A placed piece too, one saved with a finish.
            var chair = B.Piece("chair-1", "seat", 6.5, 10.2, 0.5, 0.5);
            chair.Finish = Swatches.ALL[1].Id;
            var placed = B.Value(Validate.TryAddFurniture(model, chair));
            placed = B.Value(Revise.TrySetPieceFinish(placed, "chair-1", Swatches.ORIGINAL));
            Assert.Null(placed.Furniture.Single((p) => p.Id == "chair-1").Finish);
            Assert.False(Revise.TrySetPieceFinish(model, bed, "no-such-finish").Ok);
        }
        finally { Done(); }
    }

    [Fact]
    public void WhatStandsOnARugIsPickedBeforeTheRug()
    {
        var model = new HouseholdModel { Id = "test" };
        var rug = Catalog.FURNISH_SHELF.Single((e) => e.Id == "runner");
        model.Furniture.Add(new FurniturePiece { Id = "rug", Kind = "prop", Catalog = rug.Catalog, Position = new Vec2(2, 2), Footprint = new Footprint(3, 3) });
        model.Furniture.Add(B.Piece("chair", "seat", 2, 2, 0.5, 0.5));
        Assert.Equal("chair", Edit.FurnitureAt(model, new Vec2(2, 2))!.Id);
        Assert.Equal("rug", Edit.FurnitureAt(model, new Vec2(3, 3))!.Id);
        Assert.Null(Edit.FurnitureAt(model, new Vec2(2, 2), 1));
    }
}
