using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

public sealed record LayoutRoom(string Id, List<Vec2> Polygon);

/// <summary>Layout handed to Blender. Blender builds the meshes; this file does not.</summary>
public sealed record HouseholdLayoutData
{
    public string Id { get; init; } = "";
    public string ResidencePlaceId { get; init; } = "";
    public CityAnchor CityAnchor { get; init; } = new();
    public List<WallSegment> Walls { get; init; } = new();
    public List<Opening> Openings { get; init; } = new();
    public List<LayoutRoom> Rooms { get; init; } = new();
    public List<FurniturePiece> Furniture { get; init; } = new();
    public List<StairRun> Stairs { get; init; } = new();
    public List<FloorSpan> Floors { get; init; } = new();
    public List<RoofSpan> Roofs { get; init; } = new();
    public Js.OrderedMap<string> FloorFinishes { get; init; } = new();
    public Js.OrderedMap<FoodStorageState> Storage { get; init; } = new();
    public Js.OrderedMap<BedState> Beds { get; init; } = new();
}

/// <summary>layout.ts</summary>
public static class Layout
{
    public static HouseholdLayoutData HouseholdLayout(HouseholdModel model) => new()
    {
        Id = model.Id,
        ResidencePlaceId = model.ResidencePlaceId,
        CityAnchor = model.CityAnchor,
        Walls = model.Walls,
        Openings = model.Openings,
        Rooms = Building.Rooms.DeriveRooms(model).Select((room) => new LayoutRoom(room.Id, room.Polygon)).ToList(),
        Furniture = model.Furniture,
        Stairs = model.Stairs,
        Floors = model.Floors ?? new List<FloorSpan>(),
        Roofs = model.Roofs,
        FloorFinishes = model.FloorFinishes,
        Storage = model.Storage,
        Beds = model.Beds,
    };
}
