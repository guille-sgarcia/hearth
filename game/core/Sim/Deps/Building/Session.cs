using System.Collections.Generic;
using static Hearth.Core.Sim.Deps.Building.Validate;

namespace Hearth.Core.Sim.Deps.Building;

// TODO(merge): ported by the sim agent from src/building/session.ts (the edits the sim calls);
// replace with Hearth.Core.Building.BuildingSession.

/// <summary>session.ts: edits one residence without leaving the city.</summary>
public sealed class BuildingSession
{
    public string WorldId { get; }
    public HouseholdModel Model { get; private set; }
    public string Tool { get; private set; }
    private readonly List<HouseholdModel> past = new();
    private List<HouseholdModel> future = new();

    public BuildingSession(string worldId, HouseholdModel model)
    {
        WorldId = worldId;
        Rooms.MigrateRoomIds(model);
        Model = model;
        Tool = "walk";
    }

    private BuildingResult<HouseholdModel> Keep(BuildingResult<HouseholdModel> result)
    {
        if (!result.Ok) return result;
        past.Add(Building.Model.CloneModel(Model));
        if (past.Count > 60) past.RemoveAt(0);
        future = new();
        Model = result.Value;
        return result;
    }

    public void Remember()
    {
        past.Add(Building.Model.CloneModel(Model));
        if (past.Count > 60) past.RemoveAt(0);
        future = new();
    }

    public void Replace(HouseholdModel model) => Model = model;
    public bool CanUndo() => past.Count > 0;
    public bool CanRedo() => future.Count > 0;

    public bool Undo()
    {
        if (past.Count == 0) return false;
        var prev = past[^1];
        past.RemoveAt(past.Count - 1);
        future.Add(Building.Model.CloneModel(Model));
        Model = prev;
        return true;
    }

    public bool Redo()
    {
        if (future.Count == 0) return false;
        var next = future[^1];
        future.RemoveAt(future.Count - 1);
        past.Add(Building.Model.CloneModel(Model));
        Model = next;
        return true;
    }

    public void SetTool(string tool) => Tool = tool;
    public BuildingResult<HouseholdModel> AddWall(WallSegment wall) => Keep(TryAddWall(Model, wall));
    public BuildingResult<HouseholdModel> RemoveWall(string wallId) => Keep(TryRemoveWall(Model, wallId));
    public BuildingResult<HouseholdModel> AddOpening(Opening opening) => Keep(TryAddOpening(Model, opening));
    public BuildingResult<HouseholdModel> SetFloor(string roomId, string finish) => Keep(TrySetFloor(Model, roomId, finish));
    public BuildingResult<HouseholdModel> AddFurniture(FurniturePiece piece) => Keep(TryAddFurniture(Model, piece));
    public BuildingResult<HouseholdModel> RemoveFurniture(string furnitureId) => Keep(TryRemoveFurniture(Model, furnitureId));
    public BuildingResult<HouseholdModel> AddStair(StairRun stair) => Keep(TryAddStair(Model, stair));
}
