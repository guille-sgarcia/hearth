using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>
/// Edits one residence without leaving the city (session.ts).
/// `WorldId` is the city. It does not change when the tool or the shell changes.
/// </summary>
public sealed class BuildingSession
{
    public string WorldId { get; }
    public HouseholdModel Model { get; set; }
    /// <summary>A BuildTool: 'walk', 'wall', 'room', ...</summary>
    public string Tool { get; set; }
    private readonly List<HouseholdModel> _past = new();
    private List<HouseholdModel> _future = new();

    public BuildingSession(string worldId, HouseholdModel model)
    {
        WorldId = worldId;
        // A save from before stable room ids: move its floor finishes and roof rooms to the new ids
        // before any edit renumbers the rooms under them.
        Rooms.MigrateRoomIds(model);
        Model = model;
        Tool = "walk";
    }

    private BuildingResult<HouseholdModel> Keep(BuildingResult<HouseholdModel> result)
    {
        if (!result.Ok) return result;
        _past.Add(Building.Model.CloneModel(Model));
        if (_past.Count > 60) _past.RemoveAt(0);
        _future = new List<HouseholdModel>();
        Model = result.Value;
        return result;
    }

    /// <summary>Remember the shell as it is, then swap in a model the caller already priced.</summary>
    public void Remember()
    {
        _past.Add(Building.Model.CloneModel(Model));
        if (_past.Count > 60) _past.RemoveAt(0);
        _future = new List<HouseholdModel>();
    }

    public void Replace(HouseholdModel model) => Model = model;

    public bool CanUndo() => _past.Count > 0;

    public bool CanRedo() => _future.Count > 0;

    public bool Undo()
    {
        if (_past.Count == 0) return false;
        var prev = _past[^1];
        _past.RemoveAt(_past.Count - 1);
        _future.Add(Building.Model.CloneModel(Model));
        Model = prev;
        return true;
    }

    public bool Redo()
    {
        if (_future.Count == 0) return false;
        var next = _future[^1];
        _future.RemoveAt(_future.Count - 1);
        _past.Add(Building.Model.CloneModel(Model));
        Model = next;
        return true;
    }

    public void SetTool(string tool) => Tool = tool;

    public BuildingResult<HouseholdModel> AddRoom(string id, Vec2 a, Vec2 b) => Keep(Validate.TryAddRoom(Model, id, a, b));

    public BuildingResult<HouseholdModel> AddWall(WallSegment wall) => Keep(Validate.TryAddWall(Model, wall));

    public BuildingResult<HouseholdModel> RemoveWall(string wallId) => Keep(Validate.TryRemoveWall(Model, wallId));

    public BuildingResult<HouseholdModel> AddOpening(Opening opening) => Keep(Validate.TryAddOpening(Model, opening));

    public BuildingResult<HouseholdModel> RemoveOpening(string openingId) => Keep(Validate.TryRemoveOpening(Model, openingId));

    public BuildingResult<HouseholdModel> AddStair(StairRun stair) => Keep(Validate.TryAddStair(Model, stair));

    public BuildingResult<HouseholdModel> RemoveStair(string stairId) => Keep(Validate.TryRemoveStair(Model, stairId));

    public BuildingResult<HouseholdModel> AddRoof(RoofSpan roof) => Keep(Validate.TryAddRoof(Model, roof));

    public BuildingResult<HouseholdModel> RemoveRoof(string roofId) => Keep(Validate.TryRemoveRoof(Model, roofId));

    public BuildingResult<HouseholdModel> SetOpeningStyle(string openingId, string? style) => Keep(Validate.TrySetOpeningStyle(Model, openingId, style));

    public BuildingResult<HouseholdModel> SetRoofForm(string roofId, string? form) => Keep(Validate.TrySetRoofForm(Model, roofId, form));

    public BuildingResult<HouseholdModel> SetStairForm(string stairId, string? form) => Keep(Validate.TrySetStairForm(Model, stairId, form));

    public BuildingResult<HouseholdModel> SetRoofCovering(string roofId, string covering) => Keep(Validate.TrySetRoofCovering(Model, roofId, covering));

    public BuildingResult<HouseholdModel> SetExterior(string wallId, string exterior) => Keep(Validate.TrySetExterior(Model, wallId, exterior));

    public BuildingResult<HouseholdModel> SetFloor(string roomId, string finish) => Keep(Validate.TrySetFloor(Model, roomId, finish));

    public BuildingResult<HouseholdModel> AddFurniture(FurniturePiece piece) => Keep(Validate.TryAddFurniture(Model, piece));

    public BuildingResult<HouseholdModel> RemoveFurniture(string furnitureId) => Keep(Validate.TryRemoveFurniture(Model, furnitureId));

    public BuildingResult<SleepValue> Sleep(string bedId, string actorId, double minutes)
    {
        var result = Interact.SleepInBed(Model, bedId, actorId, minutes);
        if (result.Ok) Model = result.Value.Model;
        return result;
    }

    public BuildingResult<HouseholdModel> Wake(string bedId, string actorId) => Keep(Interact.WakeFromBed(Model, bedId, actorId));

    public BuildingResult<HouseholdModel> Store(string storageId, StoredFood item) => Keep(Interact.StoreFood(Model, storageId, item));

    public BuildingResult<TakeValue> Take(string storageId, string itemId, double portions)
    {
        var result = Interact.TakeFood(Model, storageId, itemId, portions);
        if (result.Ok) Model = result.Value.Model;
        return result;
    }
}
