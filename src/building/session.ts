import { sleepInBed, storeFood, takeFood, wakeFromBed } from './interact.ts';
import type {
  BuildTool,
  BuildingResult,
  Exterior,
  FloorFinish,
  FurniturePiece,
  HouseholdModel,
  Opening,
  RoofCovering,
  RoofSpan,
  StairRun,
  Vec2,
  StoredFood,
  WallSegment,
} from './model.ts';
import {
  tryAddFurniture,
  tryAddOpening,
  tryAddRoof,
  tryAddStair,
  tryAddRoom,
  tryAddWall,
  tryRemoveFurniture,
  tryRemoveOpening,
  tryRemoveRoof,
  tryRemoveStair,
  tryRemoveWall,
  trySetExterior,
  trySetFloor,
  trySetOpeningStyle,
  trySetRoofCovering,
  trySetRoofForm,
  trySetStairForm,
} from './validate.ts';

/**
 * Edits one residence without leaving the city.
 * `worldId` is the city. It does not change when the tool or the shell changes.
 */
export class BuildingSession {
  readonly worldId: string;
  model: HouseholdModel;
  tool: BuildTool;

  constructor(worldId: string, model: HouseholdModel) {
    this.worldId = worldId;
    this.model = model;
    this.tool = 'walk';
  }

  setTool(tool: BuildTool) {
    this.tool = tool;
  }

  addRoom(id: string, a: Vec2, b: Vec2): BuildingResult<HouseholdModel> {
    const result = tryAddRoom(this.model, { id, a, b });
    if (result.ok) this.model = result.value;
    return result;
  }

  addWall(wall: WallSegment): BuildingResult<HouseholdModel> {
    const result = tryAddWall(this.model, wall);
    if (result.ok) this.model = result.value;
    return result;
  }

  removeWall(wallId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveWall(this.model, wallId);
    if (result.ok) this.model = result.value;
    return result;
  }

  addOpening(opening: Opening): BuildingResult<HouseholdModel> {
    const result = tryAddOpening(this.model, opening);
    if (result.ok) this.model = result.value;
    return result;
  }

  removeOpening(openingId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveOpening(this.model, openingId);
    if (result.ok) this.model = result.value;
    return result;
  }

  addStair(stair: StairRun): BuildingResult<HouseholdModel> {
    const result = tryAddStair(this.model, stair);
    if (result.ok) this.model = result.value;
    return result;
  }

  removeStair(stairId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveStair(this.model, stairId);
    if (result.ok) this.model = result.value;
    return result;
  }

  addRoof(roof: RoofSpan): BuildingResult<HouseholdModel> {
    const result = tryAddRoof(this.model, roof);
    if (result.ok) this.model = result.value;
    return result;
  }

  removeRoof(roofId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveRoof(this.model, roofId);
    if (result.ok) this.model = result.value;
    return result;
  }

  setOpeningStyle(openingId: string, style: Opening['style']): BuildingResult<HouseholdModel> {
    const result = trySetOpeningStyle(this.model, openingId, style);
    if (result.ok) this.model = result.value;
    return result;
  }

  setRoofForm(roofId: string, form: RoofSpan['form']): BuildingResult<HouseholdModel> {
    const result = trySetRoofForm(this.model, roofId, form);
    if (result.ok) this.model = result.value;
    return result;
  }

  setStairForm(stairId: string, form: StairRun['form']): BuildingResult<HouseholdModel> {
    const result = trySetStairForm(this.model, stairId, form);
    if (result.ok) this.model = result.value;
    return result;
  }

  setRoofCovering(roofId: string, covering: RoofCovering): BuildingResult<HouseholdModel> {
    const result = trySetRoofCovering(this.model, roofId, covering);
    if (result.ok) this.model = result.value;
    return result;
  }

  setExterior(wallId: string, exterior: Exterior): BuildingResult<HouseholdModel> {
    const result = trySetExterior(this.model, wallId, exterior);
    if (result.ok) this.model = result.value;
    return result;
  }

  setFloor(roomId: string, finish: FloorFinish): BuildingResult<HouseholdModel> {
    const result = trySetFloor(this.model, roomId, finish);
    if (result.ok) this.model = result.value;
    return result;
  }

  addFurniture(piece: FurniturePiece): BuildingResult<HouseholdModel> {
    const result = tryAddFurniture(this.model, piece);
    if (result.ok) this.model = result.value;
    return result;
  }

  removeFurniture(furnitureId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveFurniture(this.model, furnitureId);
    if (result.ok) this.model = result.value;
    return result;
  }

  sleep(bedId: string, actorId: string, minutes: number) {
    const result = sleepInBed(this.model, bedId, actorId, minutes);
    if (result.ok) this.model = result.value.model;
    return result;
  }

  wake(bedId: string, actorId: string) {
    const result = wakeFromBed(this.model, bedId, actorId);
    if (result.ok) this.model = result.value;
    return result;
  }

  store(storageId: string, item: StoredFood) {
    const result = storeFood(this.model, storageId, item);
    if (result.ok) this.model = result.value;
    return result;
  }

  take(storageId: string, itemId: string, portions: number) {
    const result = takeFood(this.model, storageId, itemId, portions);
    if (result.ok) this.model = result.value.model;
    return result;
  }
}
