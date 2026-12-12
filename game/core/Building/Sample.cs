using System;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

/// <summary>
/// sample.ts. The Ellison house on Cinder Lane, at the residence already on the city plane
/// (origin, within the 16 m place radius). Walls include a diagonal sunroom.
/// A fenced side yard sits west of the cottage, with a gate, and does not start another scene.
/// </summary>
public static class Sample
{
    private const double HEIGHT = 2.4;
    private const double STORY = 4.15;
    private const double THICK = 0.22;

    private static WallSegment Wall(string id, double x1, double z1, double x2, double z2, double height = HEIGHT, double thickness = THICK, string exterior = "clapboard") =>
        new() { Id = id, A = new Vec2(x1, z1), B = new Vec2(x2, z2), Thickness = thickness, Height = height, Exterior = exterior };

    private static T Must<T>(BuildingResult<T> result, string step)
    {
        if (!result.Ok) throw new InvalidOperationException($"{step}: {string.Join("; ", result.Issues.Select((item) => item.Message))}");
        return result.Value;
    }

    private static Opening Hole(string id, string wallId, string kind, double along, double width, double height, double sill, string? style = null) =>
        new() { Id = id, WallId = wallId, Kind = kind, Along = along, Width = width, Height = height, Sill = sill, Style = style };

    public static HouseholdModel CreateHousehold(string id, string residencePlaceId) => new()
    {
        Schema = 1,
        Id = id,
        ResidencePlaceId = residencePlaceId,
        CityAnchor = new CityAnchor(0, 0, 0),
        Walls = new(),
        Openings = new(),
        Furniture = new(),
        Stairs = new(),
        Floors = new(),
        Roofs = new(),
        FloorFinishes = new(),
        Storage = new(),
        Beds = new(),
    };

    public static HouseholdModel SampleHousehold()
    {
        var model = CreateHousehold("ellison-house", "cinder-lane-house");
        var walls = new[]
        {
            Wall("south", -4, -3, 4, -3, STORY),
            Wall("north", -4, 3, 4, 3, STORY),
            Wall("west", -4, -3, -4, 3, STORY),
            Wall("east-south", 4, -3, 4, -1, STORY),
            Wall("east-mid", 4, -1, 4, 1, STORY),
            Wall("east-north", 4, 1, 4, 3, STORY),
            Wall("bay-a", 4, -1, 6, 0),
            Wall("bay-b", 6, 0, 4, 1),
            Wall("partition", -4, 0, 4, 0),
            Wall("yard-fence", -7.5, -2.4, -5.7, -2.4, 1.05, 0.1),
            Wall("yard-south", -4.9, -2.4, -4.35, -2.4, 1.05, 0.1),
            Wall("yard-east", -4.35, -2.4, -4.35, 3.55, 1.05, 0.1),
            Wall("yard-north", -7.5, 3.55, -4.35, 3.55, 1.05, 0.1),
            Wall("yard-west", -7.5, -2.4, -7.5, 3.55, 1.05, 0.1),
        };
        foreach (var item in walls) model = Must(Validate.TryAddWall(model, item), item.Id);

        var openings = new[]
        {
            Hole("front-door", "south", "door", 3.5, 1, 2.05, 0),
            Hole("front-window", "south", "window", 0.5, 1.2, 1, 1),
            Hole("north-window", "north", "window", 1, 1.5, 1, 1),
            Hole("upstairs-window", "north", "window", 3.4, 1.4, 1.15, 2.62),
            Hole("west-window", "west", "window", 3.5, 1, 1, 1),
            Hole("bay-door", "east-mid", "door", 0.25, 0.7, 2.05, 0),
            Hole("bay-window-a", "bay-a", "window", 0.5, 1, 1, 1),
            Hole("bay-window-b", "bay-b", "window", 0.5, 1, 1, 1),
            Hole("hall-door", "partition", "door", 3, 1, 2.05, 0),
        };
        foreach (var opening in openings) model = Must(Validate.TryAddOpening(model, opening), opening.Id);

        model = Must(Validate.TryAddFurniture(model, new FurniturePiece
        {
            Id = "bed", Kind = "bed", Position = new Vec2(-1, 1.7), Rotation = Math.PI, Footprint = new Footprint(2, 1.2),
        }), "bed");
        model = Must(Validate.TryAddFurniture(model, new FurniturePiece
        {
            Id = "pantry", Kind = "food_storage", Position = new Vec2(-2.5, -1.5), Rotation = 0, Footprint = new Footprint(0.8, 0.6),
        }), "pantry");
        model = Must(Interact.StoreFood(model, "pantry", new StoredFood { Id = "loaf", Name = "Oat loaf", Portions = 4 }), "loaf");
        model = Must(Interact.StoreFood(model, "pantry", new StoredFood { Id = "apples", Name = "Orchard apples", Portions = 3 }), "apples");
        model = Must(Validate.TryAddFurniture(model, new FurniturePiece
        {
            Id = "kitchen-table", Kind = "table", Position = new Vec2(1.4, -1.7), Rotation = 0, Footprint = new Footprint(1.1, 0.7),
        }), "table");
        model = Must(Validate.TryAddFurniture(model, new FurniturePiece
        {
            Id = "bedroom-seat", Kind = "seat", Position = new Vec2(-2.45, 2.35), Rotation = 0, Footprint = new Footprint(0.48, 0.48),
        }), "seat");
        model = Must(Validate.TryAddStair(model, new StairRun
        {
            Id = "hall-stair", Position = new Vec2(2.15, 1.55), Rotation = 0, Width = 0.9, Run = 2.2, Rise = 2.2, Steps = 10,
        }), "stair");
        model = Must(Validate.TryAddRoof(model, new RoofSpan
        {
            Id = "main", A = new Vec2(-4.75, 0), B = new Vec2(4.75, 0), Depth = 7.7, Rise = 1.35, Eave = 4.15, Covering = "shingle",
        }), "main-roof");
        model = Must(Validate.TryAddRoof(model, new RoofSpan
        {
            Id = "bay", A = new Vec2(4.7, -1.25), B = new Vec2(4.7, 1.25), Depth = 3.7, Rise = 0.85, Eave = 2.4, Covering = "shingle",
        }), "bay-roof");
        foreach (var room in Rooms.DeriveRooms(model))
        {
            var center = Geom.Centroid(room.Polygon);
            model.FloorFinishes[room.Id] = center.X > 4.1 ? "tile" : center.Z > 0.2 ? "oak" : "painted";
        }
        return model;
    }

    /// <summary>
    /// A smaller stone house further east on the same street.
    /// Steeper slate roof and a chimney, so it does not repeat the clapboard cottage.
    /// </summary>
    public static HouseholdModel StoneNeighbor()
    {
        var model = CreateHousehold("masonry-house", "cinder-lane-masonry");
        model.CityAnchor = new CityAnchor(12.5, -1.2, 0);
        var walls = new[]
        {
            Wall("n-south", 0, 0, 5.5, 0, 2.7, 0.26, "stone"),
            Wall("n-north", 0, 4.2, 5.5, 4.2, 2.7, 0.26, "stone"),
            Wall("n-west", 0, 0, 0, 4.2, 2.7, 0.26, "stone"),
            Wall("n-east", 5.5, 0, 5.5, 4.2, 2.7, 0.26, "stone"),
        };
        foreach (var item in walls) model = Must(Validate.TryAddWall(model, item), item.Id);
        var openings = new[]
        {
            Hole("n-door", "n-south", "door", 2.15, 0.9, 2.05, 0),
            Hole("n-window-street", "n-south", "window", 0.35, 0.85, 1.15, 1.05),
            Hole("n-window-west", "n-west", "window", 1.5, 0.9, 1.2, 1.1),
            Hole("n-window-east", "n-east", "window", 1.7, 1.15, 1.05, 1.15),
        };
        foreach (var opening in openings) model = Must(Validate.TryAddOpening(model, opening), opening.Id);
        model = Must(Validate.TryAddRoof(model, new RoofSpan
        {
            Id = "n-main", A = new Vec2(2.75, -0.6), B = new Vec2(2.75, 4.8), Depth = 7.2, Rise = 2.05, Eave = 2.7, Covering = "slate", Chimney = true,
        }), "neighbor-roof");
        return model;
    }

    /// <summary>
    /// A narrow half-timber house west of the cottage. Beams over plaster, a steep gable.
    /// It stands on the same street. It is not a copy of the clapboard or the ashlar.
    /// </summary>
    public static HouseholdModel TimberHouse()
    {
        var model = CreateHousehold("timber-house", "cinder-lane-timber");
        model.CityAnchor = new CityAnchor(-16, 0.8, 0.18);
        var walls = new[]
        {
            Wall("t-south", 0, 0, 6, 0, 3.05, 0.2, "timber"),
            Wall("t-north", 0, 4.2, 6, 4.2, 3.05, 0.2, "timber"),
            Wall("t-west", 0, 0, 0, 4.2, 3.05, 0.2, "timber"),
            Wall("t-east", 6, 0, 6, 4.2, 3.05, 0.2, "timber"),
        };
        foreach (var item in walls) model = Must(Validate.TryAddWall(model, item), item.Id);
        var openings = new[]
        {
            Hole("t-door", "t-south", "door", 2.3, 0.9, 2.05, 0, "plank"),
            Hole("t-window", "t-south", "window", 0.4, 0.9, 1.15, 1.05, "casement"),
            Hole("t-window-north", "t-north", "window", 2.1, 1.1, 1.05, 1.15),
        };
        foreach (var opening in openings) model = Must(Validate.TryAddOpening(model, opening), opening.Id);
        model = Must(Validate.TryAddRoof(model, new RoofSpan
        {
            Id = "t-main", A = new Vec2(0.2, 2.1), B = new Vec2(5.8, 2.1), Depth = 5.0, Rise = 1.9, Eave = 3.05, Covering = "shingle",
        }), "timber-roof");
        return model;
    }

    /// <summary>A low brick row east of the stone house, with a shed roof instead of a gable.</summary>
    public static HouseholdModel BrickHouse()
    {
        var model = CreateHousehold("brick-row", "cinder-lane-brick");
        model.CityAnchor = new CityAnchor(23, -0.4, -0.06);
        var walls = new[]
        {
            Wall("b-south", 0, 0, 7.5, 0, 2.7, 0.24, "brick"),
            Wall("b-north", 0, 4.4, 7.5, 4.4, 2.7, 0.24, "brick"),
            Wall("b-west", 0, 0, 0, 4.4, 2.7, 0.24, "brick"),
            Wall("b-east", 7.5, 0, 7.5, 4.4, 2.7, 0.24, "brick"),
        };
        foreach (var item in walls) model = Must(Validate.TryAddWall(model, item), item.Id);
        var openings = new[]
        {
            Hole("b-door", "b-south", "door", 3.1, 0.95, 2.05, 0),
            Hole("b-window-west", "b-south", "window", 0.45, 1.2, 1.1, 1.0),
            Hole("b-window-east", "b-south", "window", 5.2, 1.2, 1.1, 1.0, "casement"),
        };
        foreach (var opening in openings) model = Must(Validate.TryAddOpening(model, opening), opening.Id);
        model = Must(Validate.TryAddRoof(model, new RoofSpan
        {
            Id = "b-main", A = new Vec2(0.2, 2.2), B = new Vec2(7.3, 2.2), Depth = 5.2, Rise = 0.9, Eave = 2.7, Covering = "slate", Form = "shed",
        }), "brick-roof");
        return model;
    }

    public static string EmptySave(HouseholdModel model) => JsJson.Stringify(Model.CloneModel(model));
}
