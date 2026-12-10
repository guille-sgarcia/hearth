using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Xunit;
using static Hearth.Core.Building.Collision;
using static Hearth.Core.Building.Geom;
using static Hearth.Core.Building.Sample;

namespace Hearth.Core.Tests.Building;

// walk.test.ts: walking the same city
public class WalkTests
{
    [Fact]
    public void StopsAtAWallAndPassesTheFrontDoor()
    {
        var model = SampleHousehold();
        Assert.True(PointBlockedInCity(model, B.P(-2, -3), 0.2));
        Assert.False(PointBlockedInCity(model, B.P(0, -3), 0.2));
        Assert.True(PointBlockedInCity(model, B.P(-7.5, 0.6), 0.15));

        var intoWall = SlideInCity(model, B.P(-2, -4.2), B.P(0, 2.4), 0.2);
        Assert.True(intoWall.Z < -3.2, $"z {intoWall.Z}");
        Assert.True(intoWall.Z > -4.3);

        var throughDoor = SlideInCity(model, B.P(0, -4.2), B.P(0, 2.6), 0.2);
        Assert.True(throughDoor.Z > -2.2, $"z {throughDoor.Z}");
    }

    [Fact]
    public void KeepsARotatedShellInCitySpace()
    {
        var model = SampleHousehold() with
        {
            Walls = new List<WallSegment> { B.Wall("only", 0, 0, 2, 0) },
            Openings = new List<Opening>(),
            CityAnchor = new CityAnchor { X = 10, Z = 10, Yaw = Math.PI / 2 },
        };
        var city = LocalToCity(model.CityAnchor, B.P(1, 0));
        Assert.True(Math.Abs(city.X - 10) < 1e-6);
        Assert.True(Math.Abs(city.Z - 9) < 1e-6);
        var back = CityToLocal(model.CityAnchor, city);
        Assert.True(Math.Abs(back.X - 1) < 1e-6);
        Assert.True(Math.Abs(back.Z) < 1e-6);
        Assert.True(PointBlockedInCity(model, city, 0.05));
        Assert.False(PointBlockedInCity(model, B.P(12, 10), 0.05));
    }

    [Fact]
    public void EditsTheYardWithoutChangingTheCityId()
    {
        var session = new BuildingSession("cinder-reach", SampleHousehold());
        var before = session.Model;
        var sceneKey = session.WorldId;
        session.SetTool("wall");
        var added = session.AddWall(B.Wall("extra-yard", 6.4, -2.2, 7.8, -0.4, 0.16, 1));
        Assert.True(added.Ok);
        Assert.Equal(sceneKey, session.WorldId);
        Assert.NotSame(before, session.Model);
        Assert.Equal(0, session.Model.CityAnchor.X);
        Assert.Equal("cinder-lane-house", session.Model.ResidencePlaceId);
        var blocked = session.AddWall(B.Wall("slash", 0, -2, 0, 2));
        Assert.False(blocked.Ok);
        Assert.DoesNotContain(session.Model.Walls, (wall) => wall.Id == "slash");
        Assert.False(Validate.TryAddWall(before, B.Wall("nope", 0, 0, 0, 0.1)).Ok);
    }
}

// wall-clash.test.ts: walls against what already stands
public class WallClashTests
{
    private static HouseholdModel FurnishedRoom()
    {
        var model = RoomsTests.Shell();
        model = B.Value(Validate.TryAddRoom(model, "room-1", B.P(0, 0), B.P(6, 5)));
        // A bed from x 0.5 to 1.5 and z 1.5 to 3.5.
        model = B.Value(Validate.TryAddFurniture(model, B.Piece("bed", "bed", 1, 2.5, 1, 2)));
        model = B.Value(Validate.TryAddOpening(model, B.Opening("door", "room-1-south", "door", 4, 0.9, 2, 0)));
        // A stair from x 2.8 to 5.2 and z 3.05 to 3.95.
        model.Stairs.Add(new StairRun { Id = "stair", Position = B.P(4, 3.5), Rotation = 0, Width = 0.9, Run = 2.4, Rise = 2.88, Steps = 16 });
        return model;
    }

    private static WallSegment Wall(string id, double ax, double az, double bx, double bz) => B.Wall(id, ax, az, bx, bz, 0.12, 2.4);

    [Fact]
    public void RefusesAWallDrawnThroughABed()
    {
        var result = Validate.TryAddWall(FurnishedRoom(), Wall("cut", 0, 2.5, 2.5, 2.5));
        Assert.False(result.Ok);
        Assert.Equal("wall-blocked", B.Code(result));
    }

    [Fact]
    public void RefusesAWallDrawnThroughAStair()
    {
        var result = Validate.TryAddWall(FurnishedRoom(), Wall("cut", 4, 5, 4, 3.2));
        Assert.False(result.Ok);
        Assert.Equal("wall-blocked", B.Code(result));
    }

    [Fact]
    public void RefusesAWallThatEndsInADoorway()
    {
        var result = Validate.TryAddWall(FurnishedRoom(), Wall("cut", 4.45, 0, 4.45, 1.2));
        Assert.False(result.Ok);
        Assert.Equal("wall-blocked", B.Code(result));
    }

    [Fact]
    public void RefusesMovingAWallEndThroughABed()
    {
        var model = B.Value(Validate.TryAddWall(FurnishedRoom(), Wall("cut", 0, 4.2, 2, 4.2)));
        var moved = Revise.TryMoveWallEnd(model, "cut", "b", B.P(2, 2.5));
        Assert.False(moved.Ok);
    }

    [Fact]
    public void AllowsAWallThatClearsThemAndOneOnAnotherStory()
    {
        var model = FurnishedRoom();
        Assert.True(Validate.TryAddWall(model, Wall("clear", 0, 4.2, 2, 4.2)).Ok);
        Assert.True(Validate.TryAddWall(model, Wall("upper", 0, 2.5, 2.5, 2.5) with { Story = 1 }).Ok);
    }
}

// drag.test.ts: drag throttle, and copy room
public class DragTests
{
    private sealed class FakeClock : IThrottleClock
    {
        private sealed record Timer(double At, Action Run, int Id);

        private double _time;
        private readonly List<Timer> _timers = new();
        private int _next = 1;

        public double Now() => _time;

        public object SetTimeout(Action callback, double ms)
        {
            var id = _next++;
            _timers.Add(new Timer(_time + ms, callback, id));
            return id;
        }

        public void ClearTimeout(object handle)
        {
            var at = _timers.FindIndex((timer) => Equals(timer.Id, handle));
            if (at >= 0) _timers.RemoveAt(at);
        }

        public void Advance(double ms)
        {
            _time += ms;
            for (; ; )
            {
                var due = _timers.OrderBy((timer) => timer.At).FirstOrDefault();
                if (due == null || due.At > _time) break;
                _timers.Remove(due);
                due.Run();
            }
        }
    }

    [Fact]
    public void RunsTheFirstMoveAtOnceThenAtMostEvery100msOnTheNewestPoint()
    {
        var clock = new FakeClock();
        var ran = new List<int>();
        var moves = Throttle.LatestThrottle<int>((value) => ran.Add(value), 100, clock);
        moves.Push(1);
        Assert.Equal(new[] { 1 }, ran);
        for (var i = 2; i <= 10; i += 1)
        {
            clock.Advance(10);
            moves.Push(i);
        }
        // 90 ms in: nothing more has run yet, and the newest point is waiting.
        Assert.Equal(new[] { 1 }, ran);
        clock.Advance(10);
        Assert.Equal(new[] { 1, 10 }, ran);
        clock.Advance(500);
        Assert.Equal(new[] { 1, 10 }, ran);
    }

    [Fact]
    public void HandsTheLastPointToTheReleaseSoTheDropLandsWhereThePointerIs()
    {
        var clock = new FakeClock();
        var ran = new List<int>();
        var moves = Throttle.LatestThrottle<int>((value) => ran.Add(value), 100, clock);
        moves.Push(1);
        clock.Advance(20);
        moves.Push(2);
        Assert.Equal((true, 2), moves.Take());
        clock.Advance(200);
        Assert.Equal(new[] { 1 }, ran);
        moves.Cancel();
        moves.Push(3);
        Assert.Equal(new[] { 1, 3 }, ran);
    }

    [Fact]
    public void CopiesTheFurnitureStandingInTheRoomWithTheRoomsWorkedOutOnce()
    {
        var model = B.Value(Validate.TryAddRoom(RoomsTests.Shell(), "room-1", B.P(0, 0), B.P(6, 6)));
        for (var i = 0; i < 4; i += 1)
        {
            model = B.Value(Validate.TryAddFurniture(model, B.Piece($"seat-{i}", "seat", 1 + i * 1.2, 3, 0.6, 0.6)));
        }
        var roomId = Rooms.DeriveRooms(model).FirstOrDefault()?.Id;
        Assert.NotNull(roomId);
        var copied = Revise.TryCopyRoom(model, roomId!);
        Assert.True(copied.Ok, string.Join("; ", copied.Issues.Select((item) => item.Message)));
        Assert.Equal(8, copied.Value!.Furniture.Count);
        Assert.Equal(2, Rooms.DeriveRooms(copied.Value).Count);
    }
}
