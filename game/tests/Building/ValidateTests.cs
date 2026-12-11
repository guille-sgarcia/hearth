using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Building;
using Xunit;
using static Hearth.Core.Building.Sample;

namespace Hearth.Core.Tests.Building;

internal static class B
{
    public static Vec2 P(double x, double z) => new(x, z);

    public static WallSegment Wall(string id, double ax, double az, double bx, double bz, double thickness = 0.2, double height = 2.4) =>
        new() { Id = id, A = P(ax, az), B = P(bx, bz), Thickness = thickness, Height = height };

    public static Opening Opening(string id, string wallId, string kind, double along, double width, double height, double sill) =>
        new() { Id = id, WallId = wallId, Kind = kind, Along = along, Width = width, Height = height, Sill = sill };

    public static FurniturePiece Piece(string id, string kind, double x, double z, double width, double depth, double rotation = 0, string? catalog = null) =>
        new()
        {
            Id = id,
            Kind = kind,
            Catalog = catalog,
            Position = P(x, z),
            Rotation = rotation,
            Footprint = new Footprint { Width = width, Depth = depth },
        };

    public static string? Code<T>(BuildingResult<T> result) => result.Issues.FirstOrDefault()?.Code;

    public static T Value<T>(BuildingResult<T> result)
    {
        Assert.True(result.Ok, Code(result));
        return result.Value!;
    }
}

// validate.test.ts: placement validation
public class ValidateTests
{
    [Fact]
    public void RejectsAWallThatCrossesAnotherWall()
    {
        var model = SampleHousehold();
        var result = Validate.TryAddWall(model, B.Wall("slash", 0, -2, 0, 2));
        Assert.False(result.Ok);
        Assert.Equal("wall-crosses", B.Code(result));
    }

    [Fact]
    public void RejectsOverlappingRunsAndAZeroLengthWall()
    {
        var model = SampleHousehold();
        var overlap = Validate.TryAddWall(model, B.Wall("again", -4, -3, 0, -3, 0.22));
        Assert.False(overlap.Ok);
        Assert.Equal("wall-overlaps", B.Code(overlap));

        var stub = Validate.TryAddWall(model, B.Wall("stub", 1, 1, 1.05, 1));
        Assert.False(stub.Ok);
        Assert.Equal("wall-too-short", B.Code(stub));
    }

    [Fact]
    public void RejectsOpeningsThatLeaveTheWallOrOverlap()
    {
        var model = SampleHousehold();
        var past = Validate.TryAddOpening(model, B.Opening("past", "south", "window", 7.2, 1, 1, 1));
        Assert.False(past.Ok);
        Assert.Equal("opening-fit", B.Code(past));

        var tall = Validate.TryAddOpening(model, B.Opening("tall", "north", "window", 5, 0.8, 3.8, 0.5));
        Assert.False(tall.Ok);
        Assert.Equal("opening-fit", B.Code(tall));

        var crowded = Validate.TryAddOpening(model, B.Opening("crowded", "south", "window", 3.4, 0.8, 1, 1));
        Assert.False(crowded.Ok);
        Assert.Equal("opening-overlap", B.Code(crowded));
    }

    [Fact]
    public void RejectsADoorOnTheLowYardFence()
    {
        var model = SampleHousehold();
        var result = Validate.TryAddOpening(model, B.Opening("fence-door", "yard-fence", "door", 0.4, 0.8, 2.05, 0));
        Assert.False(result.Ok);
        Assert.Equal("opening-fit", B.Code(result));
    }

    [Fact]
    public void RejectsFurnitureOutsideTheRoomInADoorwayOrOnAnotherPiece()
    {
        var model = SampleHousehold();
        var outside = Validate.TryAddFurniture(model, B.Piece("curb", "food_storage", 0, -6, 0.8, 0.6));
        Assert.False(outside.Ok);
        Assert.Equal("furniture-outside", B.Code(outside));

        var yardBench = Validate.TryAddFurniture(model, B.Piece("garden-bench", "prop", 0, -6, 1.4, 0.62, catalog: "garden-bench"));
        Assert.True(yardBench.Ok);

        var stacked = Validate.TryAddFurniture(model, B.Piece("second-bed", "bed", -1, 1.7, 2, 1.2));
        Assert.False(stacked.Ok);
        Assert.Equal("furniture-overlap", B.Code(stacked));

        var blocking = Validate.TryAddFurniture(model, B.Piece("in-door", "food_storage", 0, -2.7, 0.8, 0.6));
        Assert.False(blocking.Ok);
        Assert.True(B.Code(blocking) is "furniture-blocks-door" or "furniture-outside");
    }

    [Fact]
    public void RefusesAFootprintThatEntersAWallBetweenTheSamplePointsAndAllowsAFlushFace()
    {
        var model = CreateHousehold("lot", "lot");
        var wall = Validate.TryAddWall(model, B.Wall("stub", 1.3, 0, 1.7, 0));
        model = B.Value(wall);
        var inside = Validate.TryAddFurniture(model, B.Piece("counter", "prop", 1.5, 0.4, 2, 0.7));
        Assert.False(inside.Ok);
        Assert.Equal("furniture-outside", B.Code(inside));

        var flush = Validate.TryAddFurniture(model, B.Piece("bin", "prop", 1.5, 0.4, 0.6, 0.6));
        Assert.True(flush.Ok);
    }
}

// interact.test.ts: bed and pantry
public class InteractTests
{
    [Fact]
    public void LetsOneResidentSleepAndRefusesASecond()
    {
        var model = SampleHousehold();
        Assert.Null(model.Beds.Get("bed")?.OccupantId);
        var slept = B.Value(Interact.SleepInBed(model, "bed", "resident", 30));
        Assert.Equal(120, slept.EnergyRestored);
        Assert.Equal("resident", slept.Model.Beds.Get("bed")?.OccupantId);
        Assert.Null(model.Beds.Get("bed")?.OccupantId);

        var other = Interact.SleepInBed(slept.Model, "bed", "guest", 10);
        Assert.False(other.Ok);
        Assert.Equal("occupied", B.Code(other));

        var more = Interact.SleepInBed(slept.Model, "bed", "resident", 5);
        Assert.Equal(20, B.Value(more).EnergyRestored);

        var woke = Interact.WakeFromBed(slept.Model, "bed", "resident");
        Assert.Null(B.Value(woke).Beds.Get("bed")?.OccupantId);
        var stranger = Interact.WakeFromBed(slept.Model, "bed", "guest");
        Assert.False(stranger.Ok);
    }

    [Fact]
    public void StoresFoodUpToCapacityAndTakesPortionsBackOut()
    {
        var model = SampleHousehold();
        Assert.Equal(7, model.Storage.Get("pantry")!.Items.Sum((item) => item.Portions));
        var stored = B.Value(Interact.StoreFood(model, "pantry", new StoredFood { Id = "loaf", Name = "Oat loaf", Portions = 4 }));
        var loaf = stored.Storage.Get("pantry")!.Items.First((item) => item.Id == "loaf");
        Assert.Equal(8, loaf.Portions);
        Assert.Equal(4, model.Storage.Get("pantry")!.Items.First((item) => item.Id == "loaf").Portions);

        var overflow = Interact.StoreFood(stored, "pantry", new StoredFood { Id = "apples", Name = "Orchard apples", Portions = 5 });
        Assert.False(overflow.Ok);
        Assert.Equal("capacity", B.Code(overflow));

        var taken = B.Value(Interact.TakeFood(stored, "pantry", "apples", 2));
        Assert.Equal(2, taken.Item.Portions);
        Assert.Equal(1, taken.Model.Storage.Get("pantry")!.Items.First((item) => item.Id == "apples").Portions);
        var tooMany = Interact.TakeFood(taken.Model, "pantry", "apples", 4);
        Assert.False(tooMany.Ok);
        Assert.Equal("empty", B.Code(tooMany));
    }

    [Fact]
    public void RoundTripsTheLivedInShellAndRejectsAnotherSchema()
    {
        var slept = B.Value(Interact.SleepInBed(SampleHousehold(), "bed", "resident", 10));
        var raw = BuildingIndex.SerializeBuilding(slept.Model);
        Assert.DoesNotContain("lotScene", raw);
        Assert.DoesNotContain("\"mode\"", raw);
        var back = BuildingIndex.DeserializeBuilding(raw);
        Assert.Equal(1, back.Schema);
        Assert.Equal("cinder-lane-house", back.ResidencePlaceId);
        Assert.Equal(0, back.CityAnchor.X);
        Assert.Equal("resident", back.Beds.Get("bed")?.OccupantId);
        Assert.Equal(12, back.Storage.Get("pantry")?.Capacity);
        Assert.Equal(raw, BuildingIndex.SerializeBuilding(back));
        var error = Assert.ThrowsAny<System.Exception>(() => BuildingIndex.DeserializeBuilding("{\"schema\":2}"));
        Assert.Matches(new Regex("schema", RegexOptions.IgnoreCase), error.Message);
    }

    [Fact]
    public void FindsTheBedOrThePantryFromACityPosition()
    {
        var model = SampleHousehold();
        Assert.Equal("bed", Interact.NearestFurniture(model, B.P(-1, 1.7), 1.6)?.Id);
        Assert.Equal("pantry", Interact.NearestFurniture(model, B.P(-2.5, -1.5), 1.6)?.Id);
        Assert.Null(Interact.NearestFurniture(model, B.P(20, 20), 1.6));
    }
}
