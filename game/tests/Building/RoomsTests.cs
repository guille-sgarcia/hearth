using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Xunit;
using static Hearth.Core.Building.Geom;
using static Hearth.Core.Building.Rooms;

namespace Hearth.Core.Tests.Building;

// rooms.test.ts
public class RoomsTests
{
    internal static HouseholdModel Shell() => new()
    {
        Schema = 1,
        Id = "test",
        ResidencePlaceId = "cinder-lane-house",
        CityAnchor = new CityAnchor { X = 0, Z = 0, Yaw = 0 },
    };

    internal static HouseholdModel Add(HouseholdModel model, string id, double x1, double z1, double x2, double z2)
    {
        var result = Validate.TryAddWall(model, B.Wall(id, x1, z1, x2, z2));
        Assert.True(result.Ok, string.Join("; ", result.Issues.Select((item) => item.Message)));
        return result.Value!;
    }

    private static HouseholdModel AddRoom(HouseholdModel model, string id, double x0, double z0, double x1, double z1)
    {
        var result = Validate.TryAddRoom(model, id, B.P(x0, z0), B.P(x1, z1));
        Assert.True(result.Ok, string.Join("; ", result.Issues.Select((item) => item.Message)));
        return Stories.CoverClosedRooms(result.Value!);
    }

    private static Room RoomContaining(HouseholdModel model, double x, double z)
    {
        var found = DeriveRooms(model).FirstOrDefault((item) => PointInPolygon(B.P(x, z), item.Polygon));
        Assert.True(found != null, $"no room at {x}, {z}");
        return found!;
    }

    // freeform rooms

    [Fact]
    public void ClosesARoomAcrossADoorwayGapBetweenTwoWallsOnOneLine()
    {
        var model = Shell();
        model = Add(model, "s1", 0, 0, 1.5, 0);
        model = Add(model, "s2", 2.4, 0, 4, 0);
        model = Add(model, "e", 4, 0, 4, 3);
        model = Add(model, "n", 4, 3, 0, 3);
        model = Add(model, "w", 0, 3, 0, 0);
        var rooms = DeriveRooms(model);
        Assert.Single(rooms);
        Assert.True(Math.Abs(rooms[0].Area - 12) < 0.05);
    }

    [Fact]
    public void LeavesASideOpenPastADoorwayWidth()
    {
        var model = Shell();
        model = Add(model, "s1", 0, 0, 0.6, 0);
        model = Add(model, "s2", 3.2, 0, 4, 0);
        model = Add(model, "e", 4, 0, 4, 3);
        model = Add(model, "n", 4, 3, 0, 3);
        model = Add(model, "w", 0, 3, 0, 0);
        Assert.Empty(DeriveRooms(model));
    }

    [Fact]
    public void ClosesARectangleIntoOneRoom()
    {
        var model = Shell();
        model = Add(model, "s", 0, 0, 4, 0);
        model = Add(model, "e", 4, 0, 4, 3);
        model = Add(model, "n", 4, 3, 0, 3);
        model = Add(model, "w", 0, 3, 0, 0);
        var rooms = DeriveRooms(model);
        Assert.Single(rooms);
        Assert.True(Math.Abs(rooms[0].Area - 12) < 0.05);
        Assert.True(PointInPolygon(B.P(2, 1.5), rooms[0].Polygon));
        Assert.False(PointInPolygon(B.P(6, 1.5), rooms[0].Polygon));
    }

    [Fact]
    public void SplitsARectangleWhenAWallJoinsBothSides()
    {
        var model = Shell();
        model = Add(model, "s", 0, 0, 4, 0);
        model = Add(model, "e", 4, 0, 4, 3);
        model = Add(model, "n", 4, 3, 0, 3);
        model = Add(model, "w", 0, 3, 0, 0);
        model = Add(model, "mid", 0, 1, 4, 1);
        var rooms = DeriveRooms(model);
        Assert.Equal(2, rooms.Count);
        var areas = rooms.Select((room) => room.Area).OrderBy((area) => area).ToList();
        Assert.True(Math.Abs(areas[0] - 4) < 0.05);
        Assert.True(Math.Abs(areas[1] - 8) < 0.05);
    }

    [Fact]
    public void KeepsADiagonalTriangleAsOneRoom()
    {
        var model = Shell();
        model = Add(model, "a", 0, 0, 4, 0);
        model = Add(model, "b", 4, 0, 1, 3);
        model = Add(model, "c", 1, 3, 0, 0);
        var rooms = DeriveRooms(model);
        Assert.Single(rooms);
        Assert.True(Math.Abs(rooms[0].Area - 6) < 0.08);
    }

    [Fact]
    public void ReadsTheCinderLaneCottageAsThreeRoomsIncludingTheSunroom()
    {
        var rooms = DeriveRooms(Sample.SampleHousehold());
        Assert.Equal(3, rooms.Count);
        var sum = rooms.Sum((room) => room.Area);
        Assert.True(Math.Abs(sum - 50) < 0.6, $"area {sum}");
        var bay = rooms.FirstOrDefault((room) => Centroid(room.Polygon).X > 4.2);
        Assert.NotNull(bay);
        Assert.True(PointInPolygon(B.P(5.2, 0), bay!.Polygon));
    }

    // stable room ids

    [Fact]
    public void KeepsAFinishedFloorAndGivesBothRoomsARoofWhenARoomIsAddedToTheSouth()
    {
        var model = AddRoom(Shell(), "room-1", 0, 0, 4, 4);
        var first = RoomContaining(model, 2, 2);
        var floored = Validate.TrySetFloor(model, first.Id, "tile");
        model = AddRoom(B.Value(floored), "room-2", 0, -6, 4, -2);

        var rooms = DeriveRooms(model);
        Assert.Equal(2, rooms.Count);
        var north = RoomContaining(model, 2, 2);
        var south = RoomContaining(model, 2, -4);
        Assert.Equal(first.Id, north.Id);
        Assert.Equal("tile", model.FloorFinishes.Get(north.Id));
        Assert.Null(model.FloorFinishes.Get(south.Id));
        var roofed = model.Roofs.Where((roof) => !string.IsNullOrEmpty(roof.RoomId)).ToList();
        Assert.Equal(2, roofed.Count);
        Assert.Equal(
            JsMath.SortStrings(new[] { north.Id, south.Id }),
            JsMath.SortStrings(roofed.Select((roof) => roof.RoomId!)));
        Assert.Equal(model.Roofs.Count, model.Roofs.Select((roof) => roof.Id).Distinct().Count());
    }

    [Fact]
    public void KeepsTheIdWhenAWallPokesIntoTheRoomFromOneSide()
    {
        var model = AddRoom(Shell(), "room-1", 0, 0, 4, 4);
        var before = RoomContaining(model, 2, 2).Id;
        model = Add(model, "stub", 0, 2, 1.5, 2);
        Assert.Equal(before, RoomContaining(model, 3, 3).Id);
    }

    [Fact]
    public void MovesASavesPositionalFloorKeysAndRoofRoomsToTheStableIdsOnLoad()
    {
        var model = AddRoom(Shell(), "room-1", 0, 0, 4, 4);
        model = AddRoom(model, "room-2", 0, -6, 4, -2);
        var south = RoomContaining(model, 2, -4);
        var north = RoomContaining(model, 2, 2);
        // As the old code wrote it: rooms numbered by centroid z, south first.
        Assert.Equal("room-0", south.LegacyId);
        Assert.Equal("room-1", north.LegacyId);
        var old = JsJson.Clone(model);
        old.FloorFinishes = new OrderedMap<string> { ["room-0"] = "brick", ["room-1"] = "tile" };
        foreach (var roof in old.Roofs) roof.RoomId = roof.RoomId == south.Id ? "room-0" : "room-1";

        var loaded = BuildingIndex.DeserializeBuilding(BuildingIndex.SerializeBuilding(old));
        Assert.Equal(
            new[] { (south.Id, "brick"), (north.Id, "tile") },
            loaded.FloorFinishes.Select((pair) => (pair.Key, pair.Value)));
        Assert.Equal(
            JsMath.SortStrings(new[] { north.Id, south.Id }),
            JsMath.SortStrings(loaded.Roofs.Select((roof) => roof.RoomId!)));

        // A save handed straight to a session (as the world holds it) is moved too.
        var session = new BuildingSession("test", JsJson.Clone(old));
        Assert.Equal("tile", session.Model.FloorFinishes.Get(north.Id));
        Assert.Null(session.Model.FloorFinishes.Get("room-1"));
    }

    // doorway spans between buildings

    [Fact]
    public void DoesNotReadTheGapBetweenTwoSeparateRooms2mApartAsAThirdRoom()
    {
        var model = Shell();
        model = Add(model, "a-s", 0, 0, 4, 0);
        model = Add(model, "a-e", 4, 0, 4, 4);
        model = Add(model, "a-n", 4, 4, 0, 4);
        model = Add(model, "a-w", 0, 4, 0, 0);
        model = Add(model, "b-s", 0, 6, 4, 6);
        model = Add(model, "b-e", 4, 6, 4, 10);
        model = Add(model, "b-n", 4, 10, 0, 10);
        model = Add(model, "b-w", 0, 10, 0, 6);
        var rooms = DeriveRooms(model);
        Assert.Equal(2, rooms.Count);
        Assert.DoesNotContain(rooms, (item) => PointInPolygon(B.P(2, 5), item.Polygon));
        model = Stories.CoverClosedRooms(model);
        Assert.Equal(2, model.Roofs.Count);
    }

    [Fact]
    public void StillClosesARoomWhoseWallsAreCutApartByTwoDoorways()
    {
        var model = Shell();
        // Two L-shaped runs that never touch: a doorway in the south wall and one in the north.
        model = Add(model, "l1-s", 0, 0, 1.5, 0);
        model = Add(model, "l1-w", 0, 0, 0, 3);
        model = Add(model, "l1-n", 0, 3, 1.5, 3);
        model = Add(model, "l2-s", 2.4, 0, 4, 0);
        model = Add(model, "l2-e", 4, 0, 4, 3);
        model = Add(model, "l2-n", 4, 3, 2.4, 3);
        var rooms = DeriveRooms(model);
        Assert.Single(rooms);
        Assert.True(Math.Abs(rooms[0].Area - 12) < 0.05);
    }
}
