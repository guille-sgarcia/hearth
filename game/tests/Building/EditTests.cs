using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Xunit;
using static Hearth.Core.Building.Edit;
using static Hearth.Core.Building.Sample;

namespace Hearth.Core.Tests.Building;

// edit.test.ts: in-world construction
public class EditTests
{
    private static StairRun Stair(string id, double x, double z, double width, double run, double rise, double steps, string? form = null) =>
        new() { Id = id, Position = B.P(x, z), Rotation = 0, Width = width, Run = run, Rise = rise, Steps = steps, Form = form };

    [Fact]
    public void SnapsAFreeformWallOntoTheBuildGridAndStillAcceptsADiagonal()
    {
        var start = Snap(B.P(6.08, -2.22));
        var end = Snap(B.P(7.71, -0.41));
        Assert.Equal(B.P(6, -2.25), start);
        Assert.Equal(B.P(7.75, -0.5), end);
        var added = Validate.TryAddWall(SampleHousehold(), new WallSegment { Id = "drawn", A = start, B = end, Thickness = 0.22, Height = 2.4 });
        Assert.True(added.Ok, string.Join("; ", added.Issues.Select((item) => item.Message)));
    }

    [Fact]
    public void PicksTheSouthWallItsDoorAndTheRoomUnderAClick()
    {
        var model = SampleHousehold();
        var floor = RayOnFloor(new Ray(new Vec3(1, 8, -1.5), new Vec3(0, -1, 0)));
        Assert.Equal(B.P(1, -1.5), floor);
        var hit = HitWall(model, new Ray(new Vec3(0, 1.2, -5), new Vec3(0, 0, 1)));
        Assert.Equal("south", hit?.WallId);
        Assert.True(hit != null && Math.Abs(hit.Along - 4) < 0.05);
        Assert.Equal("front-door", OpeningAt(model, "south", 4)?.Id);
        Assert.True((RoomAt(model, B.P(1, -1.5))?.Id.Length ?? 0) > 0);
        Assert.Equal("hall-stair", StairAt(model, B.P(2.15, 1.55))?.Id);
    }

    [Fact]
    public void RejectsAStairThatLeavesTheRoomAndCyclesFloorFinishes()
    {
        var outside = Validate.TryAddStair(SampleHousehold(), Stair("yard-stair", 0, -6, 0.9, 2.2, 1.6, 8));
        Assert.False(outside.Ok);
        Assert.Equal("furniture-outside", B.Code(outside));
        Assert.Equal("tile", CycleFinish("oak"));
        Assert.Equal("brick", CycleFinish("painted"));
        Assert.Equal("oak", CycleFinish("brick"));
        Assert.Equal("tile", CycleFinish(null));
    }

    [Fact]
    public void GivesTheCottageAShingleRoofAndTheNeighborAStoneSlateRoof()
    {
        var cottage = SampleHousehold();
        var main = RoofAt(cottage, B.P(0, 0.2));
        Assert.Equal("main", main?.Id);
        Assert.Equal("shingle", main?.Covering);
        Assert.True(main != null && RidgeDistance(main, B.P(0, 0.2)) < 0.3);
        Assert.Equal("clapboard", cottage.Walls.First((wall) => wall.Id == "south").Exterior);
        var flipped = Validate.TrySetExterior(cottage, "south", OtherExterior("clapboard"));
        Assert.Equal("stone", B.Value(flipped).Walls.First((wall) => wall.Id == "south").Exterior);

        var neighbor = StoneNeighbor();
        Assert.True(neighbor.CityAnchor.X > 8);
        Assert.All(neighbor.Walls, (wall) => Assert.Equal("stone", wall.Exterior));
        Assert.Equal("slate", neighbor.Roofs[0].Covering);
        Assert.True(neighbor.Roofs[0].Chimney);
        Assert.NotEqual(cottage.Roofs[0].Rise, neighbor.Roofs[0].Rise);
    }

    [Fact]
    public void AddsATimberHouseAndABrickRowOnTheSameStreetAndStampsARoom()
    {
        var timber = TimberHouse();
        var brick = BrickHouse();
        Assert.True(timber.CityAnchor.X < -8);
        Assert.True(brick.CityAnchor.X > 18);
        Assert.NotEqual(timber.CityAnchor.X, brick.CityAnchor.X);
        Assert.All(timber.Walls, (wall) => Assert.Equal("timber", wall.Exterior));
        Assert.All(brick.Walls, (wall) => Assert.Equal("brick", wall.Exterior));
        Assert.Equal("shed", brick.Roofs[0].Form);
        Assert.Equal("plank", timber.Openings.First((opening) => opening.Id == "t-door").Style);
        Assert.Equal("casement", timber.Openings.First((opening) => opening.Id == "t-window").Style);

        var empty = CreateHousehold("room-test", "room-test");
        var stamped = B.Value(Validate.TryAddRoom(empty, "sun", B.P(0, 0), B.P(6, 5)));
        Assert.Equal(4, stamped.Walls.Count);
        Assert.True(Rooms.DeriveRooms(stamped).Count >= 1);

        var glazed = Validate.TrySetOpeningStyle(SampleHousehold(), "front-door", "plank");
        Assert.Equal("plank", B.Value(glazed).Openings.First((opening) => opening.Id == "front-door").Style);
        var shed = Validate.TrySetRoofForm(SampleHousehold(), "main", "shed");
        Assert.Equal("shed", B.Value(shed).Roofs.First((roof) => roof.Id == "main").Form);

        var withStair = B.Value(Validate.TryAddStair(stamped, Stair("turn", 3, 2.5, 1.7, 1.8, 1.6, 8, "return")));
        var straight = Validate.TrySetStairForm(withStair, "turn", "straight");
        Assert.Equal("straight", B.Value(straight).Stairs[0].Form);
    }

    [Fact]
    public void ChangesTheHeightOfAStraightWallRunAndLeavesTheCornerAndTheFloor()
    {
        var model = CreateHousehold("run", "run");
        model = B.Value(Validate.TryAddWall(model, B.Wall("south-a", 0, 0, 3, 0, 0.22)));
        model = B.Value(Validate.TryAddWall(model, B.Wall("south-b", 3, 0, 6, 0, 0.22)));
        model = B.Value(Validate.TryAddWall(model, B.Wall("east", 6, 0, 6, 4, 0.22)));
        model = B.Value(Validate.TryAddWall(model, B.Wall("up", 0, 0, 3, 0, 0.22) with { Story = 1 }));
        Assert.Equal(new[] { "south-a", "south-b" }, JsMath.SortStrings(Validate.WallRun(model, "south-a")));
        var raised = B.Value(Validate.TrySetWallRunHeight(model, "south-b", 3.6));
        Assert.Equal(3.6, raised.Walls.First((wall) => wall.Id == "south-a").Height);
        Assert.Equal(3.6, raised.Walls.First((wall) => wall.Id == "south-b").Height);
        Assert.Equal(2.4, raised.Walls.First((wall) => wall.Id == "east").Height);
        Assert.Equal(2.4, raised.Walls.First((wall) => wall.Id == "up").Height);
        Assert.Equal(2.4, model.Walls.First((wall) => wall.Id == "south-a").Height);

        var door = B.Value(Validate.TryAddOpening(model, B.Opening("front", "south-a", "door", 0.4, 0.9, 2.05, 0)));
        var low = Validate.TrySetWallRunHeight(door, "south-a", 1.1);
        Assert.False(low.Ok);
        Assert.Equal("opening-fit", B.Code(low));
    }

    [Fact]
    public void SwitchesRoofMaterialOrShapeOnOneStoryAndLeavesTheOther()
    {
        var model = CreateHousehold("roofs", "roofs");
        BuildingResult<HouseholdModel> Span(string id, double story, string covering, string form) =>
            Validate.TryAddRoof(model, new RoofSpan
            {
                Id = id,
                A = B.P(0, story * 8),
                B = B.P(4, story * 8),
                Depth = 3,
                Rise = 1.2,
                Eave = 2.4 + story * 2.4,
                Covering = covering,
                Form = form,
                Story = story,
            });
        model = B.Value(Span("ground", 0, "shingle", "gable"));
        model = B.Value(Span("upper", 1, "slate", "shed"));
        var tiled = B.Value(Validate.TrySetStoryRoofCovering(model, 1, "tile"));
        Assert.Equal("tile", tiled.Roofs.First((roof) => roof.Id == "upper").Covering);
        Assert.Equal("shingle", tiled.Roofs.First((roof) => roof.Id == "ground").Covering);
        var hip = B.Value(Validate.TrySetStoryRoofForm(tiled, 0, "hip"));
        Assert.Equal("hip", hip.Roofs.First((roof) => roof.Id == "ground").Form);
        Assert.Equal("shed", hip.Roofs.First((roof) => roof.Id == "upper").Form);
        var missing = Validate.TrySetStoryRoofForm(hip, 2, "flat");
        Assert.False(missing.Ok);
    }
}
