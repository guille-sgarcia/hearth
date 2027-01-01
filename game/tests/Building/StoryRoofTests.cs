using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using V = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Building;

/// <summary>Every closed room has a roof or a floor over it, in new houses and in old saves.</summary>
[Collection("Walk field")]
public class StoryRoofTests
{
    const string Lot = "alder-house";
    static T Ok<T>(BuildingResult<T> made) => made.Ok ? made.Value! : throw new Exception(string.Join("; ", made.Issues.Select(issue => issue.Message)));
    static HouseholdModel Plot() => Sample.CreateHousehold("roofs", "roofs");
    static WallSegment Wall(string id, double ax, double az, double bx, double bz) =>
        new() { Id = id, A = new(ax, az), B = new(bx, bz), Thickness = .22, Height = 2.4, Exterior = "clapboard", Story = 0 };

    static HouseholdModel Winged(HouseholdModel house)
    {
        foreach (var wall in new[] { Wall("wing-west", 0, 6, 0, 12), Wall("wing-north", 0, 12, 6, 12), Wall("wing-east", 6, 12, 6, 6) }) house = Ok(V.TryAddWall(house, wall));
        return Stories.CoverClosedRooms(house);
    }

    static HouseholdModel WithStair(HouseholdModel house, double x, double z, double turn = 0)
    {
        var rise = Stories.FlightRise(0, 1, Stories.GroundWallTop(house));
        return Ok(V.TryAddStair(house, new StairRun { Id = "up", Position = new(x, z), Rotation = turn, Width = 1, Run = 3.2, Rise = rise, Steps = Stories.FlightSteps(rise), Form = "straight", Direction = "up", Story = 0 }));
    }

    /// <summary>The share of each story's rooms with neither a room of a higher story nor a roof of its own story over them.</summary>
    static double Open(HouseholdModel house)
    {
        var rooms = Rooms.StoriesOf(house).SelectMany(story => Rooms.DeriveRooms(house, story)).ToList();
        int spots = 0, open = 0;
        foreach (var room in rooms)
            for (var x = room.Polygon.Min(p => p.X) + .25; x < room.Polygon.Max(p => p.X); x += .25)
                for (var z = room.Polygon.Min(p => p.Z) + .25; z < room.Polygon.Max(p => p.Z); z += .25)
                {
                    var at = new Vec2(x, z);
                    if (!Geom.PointInPolygon(at, room.Polygon)) continue;
                    spots++;
                    if (rooms.Any(one => one.Story > room.Story && Geom.PointInPolygon(at, one.Polygon))) continue;
                    if (!house.Roofs.Any(roof => Stories.StoryOf(roof.Story) == room.Story && Under(roof, at))) open++;
                }
        Assert.True(spots > 0);
        return (double)open / spots;
    }

    static bool Under(RoofSpan roof, Vec2 at)
    {
        double dx = roof.B.X - roof.A.X, dz = roof.B.Z - roof.A.Z, length = Math.Sqrt(dx * dx + dz * dz);
        double along = ((at.X - roof.A.X) * dx + (at.Z - roof.A.Z) * dz) / length, across = Math.Abs((at.X - roof.A.X) * dz - (at.Z - roof.A.Z) * dx) / length;
        return along > -.01 && along < length + .01 && across < roof.Depth / 2 + .01;
    }

    /// <summary>No generated roof stands in a room of a higher story.</summary>
    static void NoneInARoom(HouseholdModel house)
    {
        foreach (var roof in house.Roofs.Where(roof => roof.RoomId != null))
            foreach (var room in Rooms.StoriesOf(house).Where(story => story > Stories.StoryOf(roof.Story)).SelectMany(story => Rooms.DeriveRooms(house, story)))
                Assert.False(Under(roof, Geom.Centroid(room.Polygon)), $"{roof.Id} stands in {room.Id}");
    }

    [Fact]
    public void AWingKeepsItsRoofWhenTheHouseBesideItGrows()
    {
        var house = Winged(Ok(V.TryAddRoom(Plot(), "main", new(0, 0), new(12, 6))));
        Assert.Equal(2, house.Roofs.Count);
        var wing = house.Roofs.MaxBy(roof => roof.A.Z)!;
        house = Ok(V.TrySetRoofForm(Ok(V.TrySetRoofColor(house, wing.Id, "slate")), wing.Id, "hip"));
        var main = house.Roofs.Single(roof => roof.Id != wing.Id);
        house = Ok(V.TrySetRoofCovering(house, main.Id, "tile"));
        wing = house.Roofs.Single(roof => roof.Id == wing.Id);
        var raised = Stories.RaiseForStair(WithStair(house, 6, 3));
        Assert.Equal(0, Open(raised));
        NoneInARoom(raised);
        Assert.Equal(2, raised.Roofs.Count);
        var kept = raised.Roofs.Single(roof => roof.Id == wing.Id);
        Assert.Equal(("hip", "slate", 0d, wing.Eave, wing.Paid), (kept.Form, kept.Color, kept.Story, kept.Eave, kept.Paid));
        // The house's own roof looks as the one it had.
        Assert.Equal(("tile", "tile"), (raised.Roofs.Single(roof => roof.Story == 1).Covering, raised.Roofs.Single(roof => roof.Story == 1).Color));
        // Once more changes nothing.
        Assert.Equal(BuildingIndex.SerializeBuilding(raised), BuildingIndex.SerializeBuilding(Stories.CoverClosedRooms(raised)));
    }

    [Theory]
    [InlineData(0, 0, 6, 8)]   // at one end
    [InlineData(0, 0, 5, 4)]   // in a corner: the rest is an angle
    [InlineData(4, 0, 8, 8)]   // across the middle
    public void TheRestOfARoomUnderASmallerStoryIsRoofed(double x0, double z0, double x1, double z1)
    {
        var house = Stories.CoverClosedRooms(Ok(V.TryAddRoom(Plot(), "main", new(0, 0), new(12, 8))));
        var raised = Stories.CoverClosedRooms(Ok(V.TryAddRoom(house, "tower", new(x0, z0), new(x1, z1), 2.4, 1)));
        Assert.Equal(0, Open(raised));
        NoneInARoom(raised);
        Assert.Equal(raised.Roofs.Count, raised.Roofs.Select(roof => roof.Id).Distinct().Count());
    }

    [Fact]
    public void TakingTheUpperStoryAwayPutsTheRoofBack()
    {
        var house = Stories.CoverClosedRooms(Ok(V.TryAddRoom(Ok(V.TryAddRoom(Plot(), "main", new(0, 0), new(12, 8))), "tower", new(0, 0), new(6, 8), 2.4, 1)));
        foreach (var wall in house.Walls.Where(wall => wall.Story == 1).ToList()) house = Ok(V.TryRemoveWall(house, wall.Id));
        house = Stories.CoverClosedRooms(house);
        Assert.Equal(0, Open(house));
        Assert.All(house.Roofs, roof => Assert.Equal(0, roof.Story));
    }

    static HouseholdModel Cottage()
    {
        var plot = Sample.CreateHousehold("ash", Lot);
        plot.AdoptedStructureId = Lot;
        var house = Ok(StarterHome.Build(plot));
        foreach (var id in new[] { "mat", "dining", "chair" }) house = Ok(V.TryRemoveFurniture(house, id));
        return WithStair(house, 39.4, -17, Math.PI / 2);
    }

    [Fact]
    public void AStairInTheCottageOpensAWholeStory()
    {
        var raised = Stories.RaiseForStair(Cottage());
        var upper = Assert.Single(Rooms.DeriveRooms(raised, 1));
        Assert.Equal(49, upper.Area, 1);
        Assert.Equal(new[] { "cottage-east@1", "cottage-north@1", "cottage-south@1", "cottage-west@1" }, raised.Walls.Where(wall => wall.Story == 1).Select(wall => wall.Id).OrderBy(id => id));
        Assert.All(raised.Walls.Where(wall => wall.Story == 1), wall => Assert.Equal(0, wall.Paid));
        var roof = Assert.Single(raised.Roofs);
        Assert.Equal((1d, "slate", "slate-dark"), (roof.Story, roof.Covering, roof.Color));
        Assert.Equal(0, Open(raised));
    }

    // ---- Old saves ---------------------------------------------------------------------------

    /// <summary>As the game left the cottage when a stair was put in it: the walls that end where its room ends, and no roof at all.</summary>
    static HouseholdModel OldCottage()
    {
        var house = Cottage();
        foreach (var id in new[] { "cottage-north", "cottage-west", "bath", "partition" })
            house = Ok(V.TryAddWall(house, house.Walls.First(wall => wall.Id == id) with { Id = id + "@1", Story = 1, Paid = 0 }));
        house.Roofs.Clear();
        return house;
    }

    static (World World, string Save) Saved(HouseholdModel house)
    {
        var world = Worlds.CreateLane(1);
        BuildLife.RefundPurse(world, 200);
        Assert.True(HomePlots.Buy(world, "birch", Lot).Ok);
        world.Buildings[Lot] = house;
        return (world, SaveFormat.SaveWorld(world, "then"));
    }

    static string Old(string save) => save.Replace("\"closedStories\":1,", "");

    [Fact]
    public void AnOldSavesOpenStoryIsClosedOnceAndForNothing()
    {
        var (world, save) = Saved(OldCottage());
        Assert.NotEqual(save, Old(save));
        var opened = SaveFormat.LoadWorld(Old(save));
        var house = opened.Buildings[Lot];
        Assert.Equal(0, Open(house));
        Assert.Equal(4, house.Walls.Count(wall => wall.Story == 1));
        Assert.Equal(0, Assert.Single(house.Roofs).Paid);
        Assert.Equal(Cost.ChargedTotal(world.Buildings[Lot]), Cost.ChargedTotal(house));
        // What stood there is as it was.
        foreach (var wall in world.Buildings[Lot].Walls.Where(wall => wall.Story == 0)) Assert.Contains(house.Walls, one => one.Id == wall.Id && one.A == wall.A && one.B == wall.B && one.Paid == wall.Paid);
        Assert.Equal(world.Buildings[Lot].Furniture.Select(piece => (piece.Id, piece.Position)), house.Furniture.Select(piece => (piece.Id, piece.Position)));
        // A roof the player takes off after that stays off.
        house.Roofs.Clear();
        Assert.Empty(SaveFormat.LoadWorld(SaveFormat.SaveWorld(opened, "later")).Buildings[Lot].Roofs);
    }

    [Fact]
    public void AnOldWingGetsItsRoofUnlessThePlayerLaidOne()
    {
        HouseholdModel House()
        {
            var house = Winged(Ok(V.TryAddRoom(Plot(), "main", new(0, 0), new(12, 6))));
            house = Stories.RaiseForStair(WithStair(house, 6, 3));
            house.Roofs.RemoveAll(roof => roof.Story == 0);
            return house;
        }
        var bare = House();
        var closed = Stories.CloseOldStories(bare);
        Assert.Equal(0, Open(closed));
        Assert.Equal(bare.Roofs.Count + 1, closed.Roofs.Count);
        var mine = Ok(V.TryAddRoof(House(), new RoofSpan { Id = "mine", A = new(0, 9), B = new(6, 9), Depth = 6, Rise = 1.2, Eave = 2.4, Story = 0, Covering = "tile", Form = "gable", Paid = 3 }));
        Assert.Same(mine, Stories.CloseOldStories(mine));
    }

    [Fact]
    public void AStoryThePlayerWorkedOnIsLeftAlone()
    {
        var house = OldCottage();
        house.Walls.RemoveAll(wall => wall.Id == "partition@1");
        var walls = house.Walls.Select(wall => wall.Id).ToList();
        Assert.Equal(walls, Stories.CloseOldStories(house).Walls.Select(wall => wall.Id));
    }

    [Fact]
    public void TheLanesOwnHousesAreNotTouched()
    {
        foreach (var house in Worlds.CreateFurnishedLane(3).Buildings.Values) Assert.Same(house, Stories.CloseOldStories(house));
    }
}
