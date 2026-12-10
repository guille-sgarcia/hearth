namespace Hearth.Core.Sim.Deps.Building;

// TODO(merge): ported by the sim agent from src/building/sample.ts (createHousehold only);
// replace with Hearth.Core.Building.Sample.

/// <summary>sample.ts</summary>
public static class Sample
{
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
}
